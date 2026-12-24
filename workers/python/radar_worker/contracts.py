"""Radar message contract (mirror of src/Radar.Contracts). Radar and this worker talk only through Kafka, using these JSON messages."""

from __future__ import annotations

import re
import uuid
from dataclasses import dataclass, field
from datetime import datetime, timezone
from typing import Any
from urllib.parse import urlsplit

SEARCH_REQUESTED_PREFIX = "radar.search.requested."
SEARCH_COMPLETED = "radar.search.completed"
SEARCH_FAILED = "radar.search.failed"

EVENT_SEARCH_REQUESTED = "radar.search.requested.v1"
EVENT_SEARCH_COMPLETED = "radar.search.completed.v1"
EVENT_SEARCH_FAILED = "radar.search.failed.v1"
EVENT_ID_HEADER = "event-id"
EVENT_TYPE_HEADER = "event-type"

SCHEMA_VERSION = 1
PROFILE = "python"


class ErrorCodes:
    TIMEOUT = "Timeout"
    SOURCE_UNAVAILABLE = "SourceUnavailable"
    ANTI_BOT_CHALLENGE = "AntiBotChallenge"
    CAPTCHA_REQUIRED = "CaptchaRequired"
    CONSULTANT_IDENTITY_REQUIRED = "ConsultantIdentityRequired"
    RATE_LIMITED = "RateLimited"
    PARSE_ERROR = "ParseError"
    UNSUPPORTED_SOURCE = "UnsupportedSource"
    WORKER_ERROR = "WorkerError"
    EXPIRED = "Expired"


class MalformedMessage(Exception):
    """The request cannot be read; it is never retried."""


@dataclass(frozen=True)
class Subject:
    id: str
    type: str
    name: str
    country: str | None = None
    tax_id: str | None = None


@dataclass(frozen=True)
class PreviousResult:
    """The last complete result of the subject in the source (ADR 0012); read, but no Python source uses it yet."""

    retrieved_at: datetime
    payload_schema_version: int
    payload: Any
    mode: str


@dataclass(frozen=True)
class SearchRequest:
    message_id: str
    search_id: str
    result_id: str
    tenant_code: str
    requested_at: datetime
    source_code: str
    timeout_seconds: int
    max_concurrency: int
    payload_schema_version: int
    settings: dict[str, Any]
    subject: Subject
    expires_at: datetime | None = None
    previous: PreviousResult | None = None


def accepts_version(version: int, current: int = SCHEMA_VERSION) -> bool:
    """A consumer reads its own schema version (N) and the previous one (N-1), never lower than 1."""
    return max(1, current - 1) <= version <= current


def check_event_type(event_type: str | None, expected: str = EVENT_SEARCH_REQUESTED, current: int = SCHEMA_VERSION) -> None:
    """The event-type header must name the expected message in a supported version; a missing one is rejected."""
    name, _, _version = expected.rpartition(".v")
    if not event_type:
        raise MalformedMessage(f"The event-type header is missing; expected {expected}.")
    actual_name, _, actual_version = event_type.rpartition(".v")
    if actual_name != name or not actual_version.isdigit():
        raise MalformedMessage(f"Unexpected event-type '{event_type}'; expected {expected}.")
    if not accepts_version(int(actual_version), current):
        raise MalformedMessage(f"Unsupported event-type version '{event_type}'.")


def parse_request(raw: str | bytes | None, event_type: str | None = None) -> SearchRequest:
    import json

    if not raw:
        raise MalformedMessage("The search request is empty.")
    try:
        data = json.loads(raw)
        check_event_type(event_type)
        if not accepts_version(int(data["schemaVersion"])):
            raise MalformedMessage(f"Unsupported search request schema version {data.get('schemaVersion')}.")
        source = data["source"]
        subject = data["subject"]
        return SearchRequest(
            message_id=str(data["messageId"]),
            search_id=str(data["searchId"]),
            result_id=str(data["resultId"]),
            tenant_code=str(data["tenantCode"]),
            requested_at=datetime.fromisoformat(str(data["requestedAt"]).replace("Z", "+00:00")),
            source_code=str(source["code"]),
            timeout_seconds=int(source.get("timeoutSeconds", 120)),
            max_concurrency=int(source.get("maxConcurrency", 1)),
            payload_schema_version=int(source.get("payloadSchemaVersion", 1)),
            settings=source.get("settings") or {},
            subject=Subject(
                id=str(subject["id"]),
                type=str(subject["type"]),
                name=str(subject["name"]),
                country=subject.get("country"),
                tax_id=subject.get("taxId"),
            ),
            expires_at=datetime.fromisoformat(str(data["expiresAt"]).replace("Z", "+00:00")) if data.get("expiresAt") else None,
            previous=_parse_previous(data.get("previous")),
        )
    except MalformedMessage:
        raise
    except (ValueError, KeyError, TypeError, AttributeError) as error:
        raise MalformedMessage(f"The search request is not valid: {error}") from error


def _parse_previous(previous: dict[str, Any] | None) -> PreviousResult | None:
    if not previous:
        return None
    return PreviousResult(
        retrieved_at=datetime.fromisoformat(str(previous["retrievedAt"]).replace("Z", "+00:00")),
        payload_schema_version=int(previous["payloadSchemaVersion"]),
        payload=previous["payload"],
        mode=str(previous["mode"]),
    )


@dataclass
class Evidence:
    kind: str
    content: bytes
    source_url: str | None = None


@dataclass
class Finding:
    finding_type: str
    description: str
    risk_category: str | None = None
    severity: str | None = None
    criterion: str | None = None
    involvement: str | None = None
    classifier_version: str | None = None
    amount: float | None = None
    relevance: float | None = None
    matched_name: str | None = None
    matched_document: str | None = None
    score: float | None = None
    event_date: str | None = None
    url: str | None = None

    def to_json(self) -> dict[str, Any]:
        mapping = {
            "findingType": self.finding_type,
            "riskCategory": self.risk_category,
            "severity": self.severity,
            "criterion": self.criterion,
            "involvement": self.involvement,
            "classifierVersion": self.classifier_version,
            "amount": self.amount,
            "relevance": self.relevance,
            "matchedName": self.matched_name,
            "matchedDocument": self.matched_document,
            "score": self.score,
            "description": self.description,
            "eventDate": self.event_date,
            "url": self.url,
        }
        return {key: value for key, value in mapping.items() if value is not None}


@dataclass
class ScrapeResult:
    has_matches: bool
    match_count: int
    summary: str
    payload_schema_version: int
    payload: dict[str, Any]
    findings: list[Finding] = field(default_factory=list)
    evidences: list[Evidence] = field(default_factory=list)
    # The source answered only in part (some of its queries failed); the API never reuses it (ADR 0012).
    is_partial: bool = False


@dataclass(frozen=True)
class StoredEvidence:
    kind: str
    blob_path: str
    content_hash: str
    source_url: str | None = None

    def to_json(self) -> dict[str, Any]:
        data = {"kind": self.kind, "blobPath": self.blob_path, "contentHash": self.content_hash, "sourceUrl": self.source_url}
        return {key: value for key, value in data.items() if value is not None}


def _now() -> str:
    return datetime.now(timezone.utc).isoformat()


def new_message_id() -> str:
    return str(uuid.uuid4())


# Call log of the execution history (mirror of Radar.Contracts.SourceCallEvent and SourceCallRedactor).
MAX_CALL_DETAIL_LENGTH = 300
MAX_CALLS_PER_SEARCH = 50
CALL_SUCCEEDED = "Succeeded"
CALL_FAILED = "Failed"
_URL = re.compile(r"https?://[^\s'\"<>)\]]+", re.IGNORECASE)
_EMAIL = re.compile(r"[^\s@<>]+@[^\s@<>]+\.[^\s@<>]+")
_DIGITS = re.compile(r"\d{6,}")


def host_of(url: str | None) -> str | None:
    """The host of an absolute http(s) URL in lower case; None for anything else."""
    if not url:
        return None
    try:
        parts = urlsplit(url)
        return parts.hostname if parts.scheme in ("http", "https") and parts.hostname else None
    except ValueError:
        return None


def redact_detail(text: str | None) -> str | None:
    """URLs reduced to their host, e-mails and long digit runs masked, cut to 300 characters."""
    if not text or not text.strip():
        return None
    redacted = _URL.sub(lambda match: host_of(match.group(0)) or "[url]", text)
    redacted = _EMAIL.sub("[email]", redacted)
    redacted = _DIGITS.sub("[number]", redacted)
    redacted = " ".join(redacted.split())
    if len(redacted) <= MAX_CALL_DETAIL_LENGTH:
        return redacted
    return redacted[: MAX_CALL_DETAIL_LENGTH - 3] + "..."


def call_event(
    attempt: int,
    duration_ms: int,
    error_code: str | None = None,
    retryable: bool = False,
    host: str | None = None,
    http_status: int | None = None,
    backoff_ms: int | None = None,
    detail: str | None = None,
    fault: Any = None,
) -> dict[str, Any]:
    event: dict[str, Any] = {
        "attempt": attempt,
        "outcome": CALL_FAILED if error_code else CALL_SUCCEEDED,
        "errorCode": error_code,
        "retryable": retryable,
        "host": host,
        "httpStatus": http_status,
        "durationMs": duration_ms,
        "backoffMs": backoff_ms,
        "detail": redact_detail(detail),
        # `fault` is a fault.Fault: whose fault it was, the step and the exception type; never a message.
        "faultKind": fault.kind if fault else None,
        "phase": fault.phase if fault else None,
        "exceptionType": fault.exception_type if fault else None,
    }
    return {key: value for key, value in event.items() if value is not None}


def completed_message(
    request: SearchRequest, result: ScrapeResult, evidences: list[StoredEvidence], duration_ms: int, attempts: int, calls: list[dict[str, Any]] | None = None
) -> dict[str, Any]:
    message: dict[str, Any] = {
        "schemaVersion": SCHEMA_VERSION,
        "messageId": new_message_id(),
        "searchId": request.search_id,
        "resultId": request.result_id,
        "sourceCode": request.source_code,
        "hasMatches": result.has_matches,
        "matchCount": result.match_count,
        "payloadSchemaVersion": result.payload_schema_version,
        "payload": result.payload,
        "findings": [finding.to_json() for finding in result.findings],
        "evidences": [evidence.to_json() for evidence in evidences],
        "isPartial": result.is_partial,
        "durationMs": duration_ms,
        "attempts": attempts,
        "completedAt": _now(),
    }
    if result.summary:
        message["summary"] = result.summary
    if calls:
        message["calls"] = calls[:MAX_CALLS_PER_SEARCH]
    return message


def failed_message(
    request: SearchRequest,
    error_code: str,
    error_message: str,
    retryable: bool,
    duration_ms: int,
    attempts: int,
    calls: list[dict[str, Any]] | None = None,
) -> dict[str, Any]:
    message: dict[str, Any] = {
        "schemaVersion": SCHEMA_VERSION,
        "messageId": new_message_id(),
        "searchId": request.search_id,
        "sourceCode": request.source_code,
        "errorCode": error_code,
        "errorMessage": error_message,
        "retryable": retryable,
        "durationMs": duration_ms,
        "attempts": attempts,
        "failedAt": _now(),
    }
    if calls:
        message["calls"] = calls[:MAX_CALLS_PER_SEARCH]
    return message
