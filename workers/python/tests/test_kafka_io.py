import pytest

from radar_worker.contracts import SEARCH_REQUESTED_PREFIX
from radar_worker.kafka_io import COMMIT, DEAD_LETTER_SUFFIX, RETRY, handle_record
from radar_worker.settings import ALLOW_DEV_STORAGE_VARIABLE, AZURITE_CONNECTION_STRING, ConfigurationError, Settings
from test_worker import Flaky, executor, request_json

TOPIC = SEARCH_REQUESTED_PREFIX + "python"


class Record:
    def __init__(self, value, offset=7, event_type="radar.search.requested.v1"):
        self._value, self._offset = value, offset
        self._headers = [("event-type", event_type.encode())] if event_type else []

    def headers(self):
        return self._headers

    def topic(self):
        return TOPIC

    def partition(self):
        return 0

    def offset(self):
        return self._offset

    def key(self):
        return b"k"

    def value(self):
        return self._value


class FakePublisher:
    def __init__(self, fail_publish=False, fail_dead_letter=False):
        self.fail_publish, self.fail_dead_letter = fail_publish, fail_dead_letter
        self.published, self.dead, self.traceparents = [], [], []

    def publish(self, kind, message, traceparent=None):
        if self.fail_publish:
            raise RuntimeError("broker down")
        self.published.append(kind)
        self.traceparents.append(traceparent)

    def dead_letter(self, source_topic, key, value, reason):
        if self.fail_dead_letter:
            raise RuntimeError("broker down")
        self.dead.append((source_topic + DEAD_LETTER_SUFFIX, value, reason))


def handle(record, publisher, attempts, limit=3):
    return handle_record(record, executor(Flaky(0, None)), publisher, attempts, limit)


def test_a_valid_request_is_published_and_committed():
    publisher = FakePublisher()
    assert handle(Record(request_json().encode()), publisher, {}) == COMMIT
    assert publisher.published == ["completed"] and publisher.dead == []


def test_a_malformed_message_goes_to_the_dead_letters_and_the_offset_advances():
    publisher = FakePublisher()
    assert handle(Record(b"{not json"), publisher, {}) == COMMIT
    assert publisher.dead[0][0] == TOPIC + ".dlt" and publisher.dead[0][1] == b"{not json"
    assert publisher.dead[0][2].startswith("malformed")


def test_an_unpublishable_result_is_retried_until_the_cap_and_then_parked():
    publisher = FakePublisher(fail_publish=True)
    attempts: dict = {}
    record = Record(request_json().encode())
    assert handle(record, publisher, attempts) == RETRY
    assert handle(record, publisher, attempts) == RETRY
    assert publisher.dead == []
    assert handle(record, publisher, attempts) == COMMIT
    assert len(publisher.dead) == 1 and publisher.dead[0][1] == record.value()
    assert attempts == {}


def test_a_message_is_never_dropped_if_the_dead_letter_cannot_be_written():
    publisher = FakePublisher(fail_dead_letter=True)
    assert handle(Record(b"{not json"), publisher, {}) == RETRY


def test_storage_is_required_unless_the_dev_flag_is_set(monkeypatch):
    for name in ("RADAR_EVIDENCES_CONNECTION_STRING", "RADAR_EVIDENCES_SERVICE_URI", ALLOW_DEV_STORAGE_VARIABLE):
        monkeypatch.delenv(name, raising=False)
    with pytest.raises(ConfigurationError):
        Settings.from_environment()

    monkeypatch.setenv(ALLOW_DEV_STORAGE_VARIABLE, "true")
    assert Settings.from_environment().evidences_connection_string == AZURITE_CONNECTION_STRING

    monkeypatch.delenv(ALLOW_DEV_STORAGE_VARIABLE)
    monkeypatch.setenv("RADAR_EVIDENCES_SERVICE_URI", "https://account.blob.example.net")
    assert Settings.from_environment().evidences_connection_string is None
