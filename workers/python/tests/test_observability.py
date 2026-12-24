import json
import urllib.error
import urllib.request

from radar_worker.kafka_io import COMMIT, handle_record, measure_lag
from radar_worker.telemetry import WorkerStats, child_traceparent, start_health_server
from test_kafka_io import FakePublisher, Record, handle
from test_worker import Flaky, executor, request_json

PARENT = "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01"


class TracedRecord(Record):
    def __init__(self, value, traceparent):
        super().__init__(value)
        self._headers.append(("traceparent", traceparent.encode()))


def get(url):
    try:
        with urllib.request.urlopen(url, timeout=5) as response:
            return response.status, response.read().decode()
    except urllib.error.HTTPError as error:
        return error.code, error.read().decode()


def test_the_result_continues_the_trace_of_the_request():
    publisher = FakePublisher()
    handle(TracedRecord(request_json().encode(), PARENT), publisher, {})
    sent = publisher.traceparents[0]
    assert sent != PARENT
    assert sent.split("-")[1] == PARENT.split("-")[1]
    assert sent.split("-")[2] != PARENT.split("-")[2]


def test_a_request_without_a_valid_trace_context_starts_no_trace():
    publisher = FakePublisher()
    handle(Record(request_json().encode()), publisher, {})
    handle(TracedRecord(request_json().encode(), "not-a-traceparent"), publisher, {})
    assert publisher.traceparents == [None, None]
    assert child_traceparent("00-" + "0" * 32 + "-" + "0" * 16 + "-01") is None


def test_the_stats_count_what_the_worker_does():
    stats = WorkerStats()
    publisher = FakePublisher()
    record = Record(request_json().encode())
    assert handle_record(record, executor(Flaky(0, None)), publisher, {}, 3, stats) == COMMIT
    handle_record(Record(b"{not json"), executor(Flaky(0, None)), publisher, {}, 3, stats)
    snapshot = stats.snapshot()
    assert snapshot["processed"] == 1 and snapshot["dead_lettered"] == 1 and snapshot["failed"] == 0


def test_the_lag_is_the_distance_between_the_end_of_the_partition_and_the_position():
    class Position:
        def __init__(self, partition, offset):
            self.partition, self.offset = partition, offset

    class FakeConsumer:
        def assignment(self):
            return [Position(0, 0), Position(1, 0)]

        def position(self, partitions):
            return [Position(0, 40), Position(1, -1001)]

        def committed(self, partitions, timeout):
            return [Position(0, 40), Position(1, 5)]

        def get_watermark_offsets(self, partition, timeout=None, cached=False):
            return 0, 50 if partition.partition == 0 else 9

    assert measure_lag(FakeConsumer()) == 14


def test_the_health_endpoint_is_live_ready_only_while_polling_and_exposes_metrics():
    stats = WorkerStats(max_idle_seconds=60)
    server = start_health_server(stats, "127.0.0.1", 0)
    try:
        base = f"http://127.0.0.1:{server.server_port}"
        assert get(base + "/health/live")[0] == 200
        assert get(base + "/health/ready")[0] == 503
        stats.polled(0)
        stats.set_lag(0, 3)
        assert get(base + "/health/ready")[0] == 200
        status, body = get(base + "/metrics")
        assert status == 200
        assert "radar_worker_consumer_lag 3" in body
        assert "radar_worker_searches_processed_total 0" in body
        assert get(base + "/nope")[0] == 404
        assert json.loads(get(base + "/health/ready")[1])["status"] == "ready"
    finally:
        server.shutdown()
        server.server_close()

