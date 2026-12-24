"""Stores evidences in Blob Storage (Azurite locally) using the same path as the C# worker: {tenant}/{yyyy}/{MM}/{resultId}-{n}.{ext}."""

from __future__ import annotations

import hashlib
import re
from datetime import datetime, timezone
from typing import Protocol

from .contracts import Evidence, StoredEvidence
from .settings import Settings

_EXTENSIONS = {"Screenshot": "png", "Pdf": "pdf", "Html": "html"}
_CONTENT_TYPES = {"Screenshot": "image/png", "Pdf": "application/pdf", "Html": "text/html; charset=utf-8"}


class EvidenceStore(Protocol):
    def save(self, tenant_code: str, result_id: str, index: int, captured_at: datetime, evidence: Evidence) -> StoredEvidence: ...


def tenant_folder(tenant_code: str) -> str:
    """The tenant code as a safe folder name, as `EvidenceFolders.Of` does."""
    folder = re.sub(r"[^a-z0-9]", "-", tenant_code.strip().lower()).strip("-")
    return folder or "unknown"


def blob_path(tenant_code: str, result_id: str, index: int, captured_at: datetime, kind: str) -> str:
    at = captured_at.astimezone(timezone.utc)
    return f"{tenant_folder(tenant_code)}/{at:%Y}/{at:%m}/{result_id}-{index}.{_EXTENSIONS.get(kind, 'bin')}"


class BlobEvidenceStore:
    def __init__(self, settings: Settings) -> None:
        from azure.storage.blob import BlobServiceClient

        if settings.evidences_service_uri:
            from azure.identity import DefaultAzureCredential

            service = BlobServiceClient(settings.evidences_service_uri, credential=DefaultAzureCredential())
        else:
            service = BlobServiceClient.from_connection_string(settings.evidences_connection_string)
        self._container = service.get_container_client(settings.evidences_container)
        self._created = False

    def save(self, tenant_code: str, result_id: str, index: int, captured_at: datetime, evidence: Evidence) -> StoredEvidence:
        from azure.storage.blob import ContentSettings

        if not self._created:
            from azure.core.exceptions import ResourceExistsError

            try:
                self._container.create_container()
            except ResourceExistsError:
                pass  # the C# worker may have created it at the same time
            self._created = True
        path = blob_path(tenant_code, result_id, index, captured_at, evidence.kind)
        digest = hashlib.sha256(evidence.content).hexdigest()
        self._container.upload_blob(
            path,
            evidence.content,
            overwrite=True,
            content_settings=ContentSettings(content_type=_CONTENT_TYPES.get(evidence.kind, "application/octet-stream")),
            metadata={"sha256": digest, "kind": evidence.kind},
        )
        return StoredEvidence(kind=evidence.kind, blob_path=path, content_hash=digest, source_url=evidence.source_url)
