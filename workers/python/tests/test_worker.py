from datetime import datetime, timezone

from radar_worker.contracts import (
    ErrorCodes,
    Evidence,
    ScrapeResult,
    EVENT_SEARCH_REQUESTED,
    parse_request,
    MalformedMessage,
)
from radar_worker.evidence import blob_path, tenant_folder
from radar_worker.executor import SearchExecutor
from radar_worker.matching import NormalizedName, score
from radar_worker.registry import SourceRegistry
from radar_worker.scraper import Scraper, SourceError
from radar_worker.settings import Settings

import json
import pytest


def request_json(code="FAKE", name="Juan Perez"):
    return json.dumps(
        {
            "schemaVersion": 1,
            "messageId": "m1",
            "searchId": "s1",
            "resultId": "r1",
            "screeningRequestId": "q1",
            "tenantCode": "Acme S.A.",
            "requestedAt": "2026-01-02T03:04:05+00:00",
            "source": {"code": code, "timeoutSeconds": 5, "maxConcurrency": 1, "payloadSchemaVersion": 1, "settings": {}},
            "subject": {"id": "x", "type": "Person", "name": name, "country": "PE"},
        }
    )


class FakeStore:
    def __init__(self):
        self.saved = []

    def save(self, tenant_code, result_id, index, captured_at, evidence):
        from radar_worker.contracts import StoredEvidence

        self.saved.append(evidence)
        return StoredEvidence(evidence.kind, blob_path(tenant_code, result_id, index, captured_at, evidence.kind), "h")


class Flaky(Scraper):
    source_code = "FAKE"

    def __init__(self, failures, error):
        self.calls = 0
        self.failures = failures
        self.error = error

    def search(self, request, deadline):
        self.calls += 1
        if self.calls <= self.failures:
            raise self.error
        return ScrapeResult(True, 1, "ok", 1, {"a": 1}, [], [Evidence("Html", b"<p/>")])


def executor(scraper):
    settings = Settings(retry_delay_seconds=0)
    return SearchExecutor(SourceRegistry([scraper]), FakeStore(), settings, sleep=lambda _: None)


def test_name_score_matches_csharp_rules():
    a = NormalizedName.of("Perez Garcia, Juan", "Person")
    b = NormalizedName.of("JUAN PEREZ GARCIA", "Person")
    assert score(a, b) == 100
    assert score(NormalizedName.of("Acme S.A.C.", "Company"), NormalizedName.of("ACME", "Company")) == 100
    assert score(NormalizedName.of("Juan Perez", "Person"), NormalizedName.of("Maria Lopez", "Person")) < 50


def test_blob_path_and_tenant_folder():
    assert tenant_folder("Acme S.A.") == "acme-s-a"
    assert tenant_folder("###") == "unknown"
    at = datetime(2026, 3, 4, tzinfo=timezone.utc)
    assert blob_path("Acme", "r1", 2, at, "Html") == "acme/2026/03/r1-2.html"


def test_parse_request_and_malformed():
    request = parse_request(request_json(), EVENT_SEARCH_REQUESTED)
    assert request.subject.name == "Juan Perez" and request.source_code == "FAKE"
    with pytest.raises(MalformedMessage):
        parse_request("{not json")
    with pytest.raises(MalformedMessage):
        parse_request(None)


def test_completed_message_shape():
    kind, message = executor(Flaky(0, None)).execute(parse_request(request_json(), EVENT_SEARCH_REQUESTED))
    assert kind == "completed"
    assert message["sourceCode"] == "FAKE" and message["evidences"][0]["blobPath"].startswith("acme-s-a/")
    assert message["attempts"] == 1


def test_retryable_error_is_retried():
    scraper = Flaky(1, SourceError(ErrorCodes.SOURCE_UNAVAILABLE, "down", True))
    kind, message = executor(scraper).execute(parse_request(request_json(), EVENT_SEARCH_REQUESTED))
    assert kind == "completed" and message["attempts"] == 2


def test_non_retryable_error_fails_once():
    scraper = Flaky(5, SourceError(ErrorCodes.CONSULTANT_IDENTITY_REQUIRED, "need id", False))
    kind, message = executor(scraper).execute(parse_request(request_json(), EVENT_SEARCH_REQUESTED))
    assert kind == "failed" and message["errorCode"] == "ConsultantIdentityRequired" and scraper.calls == 1


def test_unknown_source_and_unexpected_error():
    kind, message = executor(Flaky(0, None)).execute(parse_request(request_json(code="NOPE"), EVENT_SEARCH_REQUESTED))
    assert kind == "failed" and message["errorCode"] == "UnsupportedSource"
    kind, message = executor(Flaky(5, RuntimeError("boom"))).execute(parse_request(request_json(), EVENT_SEARCH_REQUESTED))
    assert kind == "failed" and message["errorCode"] == "WorkerError"


def capturing_executor(scraper):
    settings = Settings(retry_delay_seconds=0, capture_calls=True)
    return SearchExecutor(SourceRegistry([scraper]), FakeStore(), settings, sleep=lambda _: None)


def test_calls_are_not_sent_unless_capture_is_on():
    _, message = executor(Flaky(1, SourceError(ErrorCodes.SOURCE_UNAVAILABLE, "down", True))).execute(parse_request(request_json(), EVENT_SEARCH_REQUESTED))
    assert "calls" not in message


def test_retried_search_records_one_event_per_attempt():
    error = SourceError(ErrorCodes.SOURCE_UNAVAILABLE, "HTTP 503 at https://api.example.org/a/20123456789?q=x", True, http_status=503, host="api.example.org")
    _, message = capturing_executor(Flaky(1, error)).execute(parse_request(request_json(), EVENT_SEARCH_REQUESTED))
    first, second = message["calls"]
    assert first["outcome"] == "Failed" and first["errorCode"] == "SourceUnavailable" and first["retryable"] is True
    assert first["httpStatus"] == 503 and first["host"] == "api.example.org" and first["backoffMs"] == 0
    assert first["detail"] == "HTTP 503 at api.example.org"
    assert second["outcome"] == "Succeeded" and "backoffMs" not in second and second["attempt"] == 2


def test_failed_search_records_its_last_attempt_without_backoff():
    _, message = capturing_executor(Flaky(5, SourceError(ErrorCodes.CONSULTANT_IDENTITY_REQUIRED, "need id", False))).execute(
        parse_request(request_json(), EVENT_SEARCH_REQUESTED)
    )
    (call,) = message["calls"]
    assert call["errorCode"] == "ConsultantIdentityRequired" and "backoffMs" not in call


def test_call_detail_is_redacted_and_cut():
    from radar_worker.contracts import redact_detail

    assert redact_detail("ana@example.org 20123456789 https://Example.org/x?y=1") == "[email] [number] example.org"
    assert len(redact_detail("x" * 1000)) == 300
    assert redact_detail("  ") is None

