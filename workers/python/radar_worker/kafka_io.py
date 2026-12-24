"""Kafka: consumes `radar.search.requested.python` and publishes to `radar.search.completed` / `radar.search.failed` keyed by searchId.
The offset is committed after the result is published. An unreadable message, or one that cannot be published after
`max_delivery_attempts` deliveries, goes to the `<topic>.dlt` topic and only then is committed, as the C# chassis does."""

from __future__ import annotations

import json
import logging
import threading
import time
from typing import Any

from confluent_kafka import Consumer, KafkaError, Producer, TopicPartition

from .contracts import (
    EVENT_ID_HEADER,
    EVENT_SEARCH_COMPLETED,
    EVENT_SEARCH_FAILED,
    EVENT_TYPE_HEADER,
    PROFILE,
    SEARCH_COMPLETED,
    SEARCH_FAILED,
    SEARCH_REQUESTED_PREFIX,
    MalformedMessage,
    parse_request,
)
from .executor import SearchExecutor
from .settings import Settings
from .telemetry import TRACEPARENT_HEADER, WorkerStats, child_traceparent

log = logging.getLogger("radar.kafka")

DEAD_LETTER_SUFFIX = ".dlt"
REASON_HEADER = "dead-letter-reason"
COMMIT = "commit"
RETRY = "retry"
LAG_INTERVAL_SECONDS = 15
OFFSET_INVALID = -1001


class ResultPublisher:
    def __init__(self, settings: Settings) -> None:
        self._producer = Producer({"bootstrap.servers": settings.kafka_bootstrap_servers, "enable.idempotence": True, "acks": "all"})

    def publish(self, kind: str, message: dict, traceparent: str | None = None) -> None:
        topic, event = (SEARCH_COMPLETED, EVENT_SEARCH_COMPLETED) if kind == "completed" else (SEARCH_FAILED, EVENT_SEARCH_FAILED)
        headers = [(EVENT_ID_HEADER, message["messageId"].encode()), (EVENT_TYPE_HEADER, event.encode())]
        if traceparent is not None:
            headers.append((TRACEPARENT_HEADER, traceparent.encode()))
        self._send(topic, message["searchId"].encode(), json.dumps(message, ensure_ascii=False, separators=(",", ":")).encode(), headers)

    def dead_letter(self, source_topic: str, key: bytes | None, value: bytes | None, reason: str) -> None:
        """Parks the original record in `<source_topic>.dlt`; raises if it could not be written."""
        self._send(source_topic + DEAD_LETTER_SUFFIX, key, value, [(REASON_HEADER, reason[:500].encode())])

    def _send(self, topic: str, key: bytes | None, value: bytes | None, headers: list[tuple[str, bytes]]) -> None:
        errors: list[object] = []

        def done(error, _msg) -> None:
            if error is not None:
                errors.append(error)

        self._producer.produce(topic, key=key, value=value, headers=headers, on_delivery=done)
        self._producer.flush(30)
        if errors:
            raise RuntimeError(f"Could not publish to {topic}: {errors[0]}")


def handle_record(
    msg: Any,
    executor: SearchExecutor,
    publisher: ResultPublisher,
    attempts: dict[tuple[str, int, int], int],
    max_delivery_attempts: int,
    stats: WorkerStats | None = None,
) -> str:
    """Processes one record and says what to do with its offset: `COMMIT` (done or parked) or `RETRY` (deliver it again)."""
    position = (msg.topic(), msg.partition(), msg.offset())
    try:
        request = parse_request(msg.value(), _event_type(msg))
    except MalformedMessage as error:
        log.error("Unreadable message at %s[%s]@%s goes to the dead letters: %s", *position, error)
        return _park(publisher, msg, f"malformed: {error}", attempts, position, stats)

    traceparent = child_traceparent(_header(msg, TRACEPARENT_HEADER))
    try:
        kind, message = executor.execute(request)
        publisher.publish(kind, message, traceparent)
    except Exception as error:  # noqa: BLE001 - not committed, so it is delivered again
        if stats is not None:
            stats.count("failed")
        count = attempts.get(position, 0) + 1
        if count >= max_delivery_attempts:
            log.exception("Search %s failed %d times; it goes to the dead letters", request.search_id, count)
            return _park(publisher, msg, f"unprocessable after {count} attempts: {type(error).__name__}", attempts, position, stats)
        attempts[position] = count
        log.exception("Could not process search %s (attempt %d of %d); it will be redelivered", request.search_id, count, max_delivery_attempts)
        return RETRY

    attempts.pop(position, None)
    if stats is not None:
        stats.count("processed")
    log.info("Search %s %s (trace %s)", request.search_id, kind, traceparent.split("-")[1] if traceparent else "none")
    return COMMIT


def _header(msg: Any, name: str) -> str | None:
    for key, value in msg.headers() or []:
        if key == name and value is not None:
            return value.decode() if isinstance(value, bytes) else str(value)
    return None


def _event_type(msg: Any) -> str | None:
    return _header(msg, EVENT_TYPE_HEADER)


def measure_lag(consumer: Any) -> int:
    """Messages between the end of each assigned partition and the consumer position (the committed offset before the first poll)."""
    partitions = consumer.assignment()
    if not partitions:
        return 0
    positions = {p.partition: p.offset for p in consumer.position(partitions)}
    committed = {p.partition: p.offset for p in consumer.committed(partitions, timeout=5)}
    total = 0
    for partition in partitions:
        _, high = consumer.get_watermark_offsets(partition, timeout=5, cached=True)
        current = positions.get(partition.partition, OFFSET_INVALID)
        if current < 0:
            current = committed.get(partition.partition, OFFSET_INVALID)
        total += max(0, high - max(current, 0))
    return total


def _park(
    publisher: ResultPublisher,
    msg: Any,
    reason: str,
    attempts: dict[tuple[str, int, int], int],
    position: tuple[str, int, int],
    stats: WorkerStats | None = None,
) -> str:
    try:
        publisher.dead_letter(msg.topic(), msg.key(), msg.value(), reason)
    except Exception:  # noqa: BLE001 - never drop a message that could not be parked
        log.exception("Could not write %s[%s]@%s to the dead letters; it will be redelivered", *position)
        return RETRY
    attempts.pop(position, None)
    if stats is not None:
        stats.count("dead_lettered")
    return COMMIT


def run_consumer(
    index: int,
    settings: Settings,
    executor: SearchExecutor,
    publisher: ResultPublisher,
    stop: threading.Event,
    stats: WorkerStats | None = None,
) -> None:
    consumer = Consumer(
        {
            "bootstrap.servers": settings.kafka_bootstrap_servers,
            "group.id": settings.consumer_group,
            "enable.auto.commit": False,
            "auto.offset.reset": "earliest",
            "max.poll.interval.ms": (settings.max_processing_seconds + 120) * 1000,
        }
    )
    consumer.subscribe([SEARCH_REQUESTED_PREFIX + PROFILE])
    log.info("Consumer %d subscribed to %s%s", index, SEARCH_REQUESTED_PREFIX, PROFILE)
    attempts: dict[tuple[str, int, int], int] = {}
    next_lag = 0.0
    try:
        while not stop.is_set():
            msg = consumer.poll(1.0)
            if stats is not None:
                stats.polled(index)
                if time.monotonic() >= next_lag:
                    next_lag = time.monotonic() + LAG_INTERVAL_SECONDS
                    _report_lag(consumer, index, stats)
            if msg is None:
                continue
            if msg.error():
                if msg.error().code() != KafkaError._PARTITION_EOF:
                    log.warning("Kafka error: %s", msg.error())
                continue
            if stats is not None and msg.timestamp()[1] > 0:
                stats.queue_wait(time.time() - msg.timestamp()[1] / 1000)
            if handle_record(msg, executor, publisher, attempts, settings.max_delivery_attempts, stats) == COMMIT:
                consumer.commit(msg, asynchronous=False)
            else:
                stop.wait(5)
                consumer.seek(TopicPartition(msg.topic(), msg.partition(), msg.offset()))
    finally:
        consumer.close()


def _report_lag(consumer: Consumer, index: int, stats: WorkerStats) -> None:
    try:
        stats.set_lag(index, measure_lag(consumer))
    except Exception:  # noqa: BLE001 - a metric must never stop the consumer
        log.debug("Could not measure the consumer lag", exc_info=True)
