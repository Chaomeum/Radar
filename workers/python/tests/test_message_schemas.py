"""Message contract: what the worker publishes must satisfy the JSON Schemas in contracts/messages, generated from C#."""

import json
from pathlib import Path

import pytest
from jsonschema import Draft202012Validator

from radar_worker.contracts import (
    EVENT_SEARCH_REQUESTED,
    Finding,
    MalformedMessage,
    ScrapeResult,
    StoredEvidence,
    accepts_version,
    call_event,
    completed_message,
    failed_message,
    parse_request,
)
from test_worker import request_json

SCHEMAS = Path(__file__).resolve().parents[3] / "contracts" / "messages"


def validator(name: str) -> Draft202012Validator:
    return Draft202012Validator(json.loads((SCHEMAS / name).read_text(encoding="utf-8")))


def request():
    return parse_request(request_json(), EVENT_SEARCH_REQUESTED)


def test_completed_message_matches_the_schema():
    finding = Finding(
        finding_type="AdverseMedia",
        description="Note",
        risk_category="CORRUPTION",
        severity="High",
        criterion="7(c)",
        involvement="Investigated",
        classifier_version="taxonomy-v1",
        amount=1500.5,
        relevance=0.9,
        event_date="2024-05-01",
        url="https://example.com/note",
    )
    result = ScrapeResult(True, 1, "A finding", 1, {"k": "v"}, [finding])
    message = completed_message(request(), result, [StoredEvidence("Html", "a/b.html", "abc", "https://example.com")], 120, 1)
    errors = list(validator("search-completed.v1.schema.json").iter_errors(message))
    assert not errors, [error.message for error in errors]
    assert message["isPartial"] is False


def test_a_partial_result_is_published_as_partial():
    result = ScrapeResult(False, 0, "Partial", 1, {}, is_partial=True)
    message = completed_message(request(), result, [], 10, 1)
    errors = list(validator("search-completed.v1.schema.json").iter_errors(message))
    assert not errors, [error.message for error in errors]
    assert message["isPartial"] is True


def test_failed_message_matches_the_schema():
    message = failed_message(request(), "Timeout", "Took too long", True, 50, 2)
    errors = list(validator("search-failed.v1.schema.json").iter_errors(message))
    assert not errors, [error.message for error in errors]


def test_the_request_json_fixture_matches_the_schema():
    errors = list(validator("search-requested.v1.schema.json").iter_errors(json.loads(request_json())))
    assert not errors, [error.message for error in errors]


def test_a_request_without_previous_has_none():
    assert request().previous is None


def test_a_request_with_previous_matches_the_schema_and_is_read():
    data = json.loads(request_json())
    data["previous"] = {
        "retrievedAt": "2026-01-02T03:04:05+00:00",
        "payloadSchemaVersion": 1,
        "payload": {"findings": []},
        "mode": "Shadow",
    }
    errors = list(validator("search-requested.v1.schema.json").iter_errors(data))
    assert not errors, [error.message for error in errors]

    previous = parse_request(json.dumps(data), EVENT_SEARCH_REQUESTED).previous

    assert previous is not None
    assert previous.mode == "Shadow"
    assert previous.payload_schema_version == 1
    assert previous.payload == {"findings": []}


def test_version_window_is_n_and_n_minus_one():
    assert accepts_version(1, 1)
    assert accepts_version(1, 2)
    assert not accepts_version(3, 2)
    assert not accepts_version(0, 1)


@pytest.mark.parametrize("event_type", [None, "", "radar.search.completed.v1", "radar.search.requested", "radar.search.requested.v2"])
def test_wrong_or_missing_event_type_is_rejected(event_type):
    with pytest.raises(MalformedMessage):
        parse_request(request_json(), event_type)


def test_missing_schema_version_is_rejected():
    data = json.loads(request_json())
    del data["schemaVersion"]
    with pytest.raises(MalformedMessage):
        parse_request(json.dumps(data), EVENT_SEARCH_REQUESTED)


def test_messages_with_calls_match_the_schemas():
    calls = [call_event(1, 12, "Timeout", True, "api.example.org", 504, 5000, "slow"), call_event(2, 9)]
    result = ScrapeResult(True, 1, "A finding", 1, {"k": "v"})
    completed = completed_message(request(), result, [], 120, 2, calls)
    failed = failed_message(request(), "Timeout", "slow", True, 50, 2, calls)
    assert not list(validator("search-completed.v1.schema.json").iter_errors(completed))
    assert not list(validator("search-failed.v1.schema.json").iter_errors(failed))

