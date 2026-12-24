"""Fault attribution: whose fault a failed attempt was, and that the call log carries it without any message."""

import json
from pathlib import Path

import pytest
from jsonschema import Draft202012Validator

from radar_worker.contracts import EVENT_SEARCH_REQUESTED, ErrorCodes, call_event, parse_request
from radar_worker.executor import SearchExecutor
from radar_worker.fault import Fault, for_error_code, from_exception, from_http_status
from radar_worker.registry import SourceRegistry
from radar_worker.scraper import Scraper, SourceError
from radar_worker.settings import Settings
from test_worker import FakeStore, request_json

SCHEMAS = Path(__file__).resolve().parents[3] / "contracts" / "messages"


class CurlError(Exception):
    def __init__(self, code):
        super().__init__("curl failed for https://example.org/secret")
        self.code = code


class Failing(Scraper):
    source_code = "FAKE"

    def __init__(self, error):
        self.error = error

    def search(self, request, deadline):
        raise self.error


def failed_calls(error):
    settings = Settings(retry_delay_seconds=0, capture_calls=True, max_attempts=1)
    executor = SearchExecutor(SourceRegistry([Failing(error)]), FakeStore(), settings, sleep=lambda _: None)
    kind, message = executor.execute(parse_request(request_json(), EVENT_SEARCH_REQUESTED))
    assert kind == "failed"
    return message, message["calls"]


@pytest.mark.parametrize(
    "code,kind,phase",
    [(6, "Network", "Dns"), (7, "SourceDown", "Connect"), (28, "Network", "Connect"), (35, "Tls", "Tls"), (60, "Tls", "Tls")],
)
def test_curl_errors_are_classified_by_their_code(code, kind, phase):
    fault = from_exception(CurlError(code))
    assert (fault.kind, fault.phase) == (kind, phase)
    assert "example.org" not in fault.exception_type


def test_the_cause_of_a_wrapper_is_classified():
    try:
        try:
            raise CurlError(6)
        except CurlError as inner:
            raise RuntimeError("wrapped") from inner
    except RuntimeError as outer:
        assert from_exception(outer).kind == "Network"
    assert from_exception(ValueError("nothing")) is None


@pytest.mark.parametrize("status,kind", [(401, "Blocked"), (403, "Blocked"), (429, "Blocked"), (404, "Changed"), (500, "SourceDown"), (503, "SourceDown")])
def test_http_status_is_classified_by_what_the_source_answered(status, kind):
    assert from_http_status(status) == Fault(kind, "Response", f"HttpStatus:{status}")


def test_error_codes_have_a_default_fault():
    assert for_error_code(ErrorCodes.PARSE_ERROR).kind == "Changed"
    assert for_error_code(ErrorCodes.RATE_LIMITED).kind == "Blocked"
    assert for_error_code(ErrorCodes.WORKER_ERROR).kind == "Ours"


def test_a_source_error_with_a_fault_reports_it_in_the_call_log_and_matches_the_schema():
    error = SourceError(ErrorCodes.SOURCE_UNAVAILABLE, "down", False, 503, "api.example.org", from_http_status(503))
    message, calls = failed_calls(error)
    assert calls[0]["faultKind"] == "SourceDown" and calls[0]["phase"] == "Response" and calls[0]["exceptionType"] == "HttpStatus:503"
    Draft202012Validator(json.loads((SCHEMAS / "search-failed.v1.schema.json").read_text(encoding="utf-8"))).validate(message)


def test_a_source_error_without_a_fault_falls_back_to_its_code():
    _, calls = failed_calls(SourceError(ErrorCodes.PARSE_ERROR, "bad page"))
    assert calls[0]["faultKind"] == "Changed" and calls[0]["phase"] == "Parse"


def test_an_unexpected_exception_is_our_fault_and_its_message_is_not_stored():
    _, calls = failed_calls(RuntimeError("boom at https://example.org/secret"))
    assert calls[0]["faultKind"] == "Ours" and calls[0]["exceptionType"] == "RuntimeError"
    assert "secret" not in json.dumps(calls)


def test_a_call_without_a_fault_omits_the_fields():
    event = call_event(1, 5)
    assert "faultKind" not in event and "phase" not in event and "exceptionType" not in event
