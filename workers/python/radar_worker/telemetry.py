"""Observability of the worker without extra dependencies: W3C trace context pass-through, counters, consumer lag and a small
HTTP endpoint (`/health/live`, `/health/ready`, `/metrics`) that the platform probes and scrapes."""

from __future__ import annotations

import json
import logging
import re
import secrets
import threading
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

log = logging.getLogger("radar.telemetry")

TRACEPARENT_HEADER = "traceparent"
_TRACEPARENT = re.compile(r"^00-(?P<trace>[0-9a-f]{32})-(?P<span>[0-9a-f]{16})-(?P<flags>[0-9a-f]{2})$")


def child_traceparent(parent: str | None) -> str | None:
    """A `traceparent` in the same trace as `parent` with a new span id (this worker's hop), or None if `parent` is missing or invalid."""
    match = _TRACEPARENT.match(parent or "")
    if match is None or set(match["trace"]) == {"0"} or set(match["span"]) == {"0"}:
        return None
    return f"00-{match['trace']}-{secrets.token_hex(8)}-{match['flags']}"


class WorkerStats:
    """Thread-safe counters and gauges of the consumers; the health endpoint reads them."""

    def __init__(self, max_idle_seconds: int = 120) -> None:
        self._lock = threading.Lock()
        self._max_idle = max_idle_seconds
        self._polled_at: dict[int, float] = {}
        self._lag: dict[int, int] = {}
        self._counts = {"processed": 0, "failed": 0, "dead_lettered": 0}
        self._queue_wait = 0.0

    def polled(self, consumer: int) -> None:
        with self._lock:
            self._polled_at[consumer] = time.monotonic()

    def set_lag(self, consumer: int, lag: int) -> None:
        with self._lock:
            self._lag[consumer] = lag

    def count(self, name: str) -> None:
        with self._lock:
            self._counts[name] += 1

    def queue_wait(self, seconds: float) -> None:
        with self._lock:
            self._queue_wait = max(0.0, seconds)

    def ready(self) -> bool:
        """Ready while every consumer has polled recently; a consumer stuck in a hung scrape or a dead thread turns it false."""
        with self._lock:
            now = time.monotonic()
            return bool(self._polled_at) and all(now - at <= self._max_idle for at in self._polled_at.values())

    def snapshot(self) -> dict[str, float]:
        with self._lock:
            return {**self._counts, "consumer_lag": sum(self._lag.values()), "queue_wait_seconds": self._queue_wait}

    def metrics_text(self) -> str:
        values = self.snapshot()
        return "".join(
            [
                "# TYPE radar_worker_searches_processed_total counter\n",
                f"radar_worker_searches_processed_total {values['processed']}\n",
                "# TYPE radar_worker_searches_failed_total counter\n",
                f"radar_worker_searches_failed_total {values['failed']}\n",
                "# TYPE radar_worker_dead_lettered_total counter\n",
                f"radar_worker_dead_lettered_total {values['dead_lettered']}\n",
                "# TYPE radar_worker_consumer_lag gauge\n",
                f"radar_worker_consumer_lag {values['consumer_lag']}\n",
                "# TYPE radar_worker_queue_wait_seconds gauge\n",
                f"radar_worker_queue_wait_seconds {values['queue_wait_seconds']:.3f}\n",
            ]
        )


def start_health_server(stats: WorkerStats, host: str, port: int) -> ThreadingHTTPServer:
    """Starts the endpoint on a daemon thread; `port` 0 picks a free one (read it from `server_port`)."""

    class Handler(BaseHTTPRequestHandler):
        def do_GET(self) -> None:  # noqa: N802 - the name http.server expects
            if self.path == "/health/live":
                self._send(200, "application/json", json.dumps({"status": "live"}))
            elif self.path == "/health/ready":
                ready = stats.ready()
                self._send(200 if ready else 503, "application/json", json.dumps({"status": "ready" if ready else "not-ready"}))
            elif self.path == "/metrics":
                self._send(200, "text/plain; version=0.0.4", stats.metrics_text())
            else:
                self._send(404, "application/json", json.dumps({"status": "not-found"}))

        def _send(self, status: int, content_type: str, body: str) -> None:
            data = body.encode()
            self.send_response(status)
            self.send_header("Content-Type", content_type)
            self.send_header("Content-Length", str(len(data)))
            self.end_headers()
            self.wfile.write(data)

        def log_message(self, format: str, *args) -> None:  # noqa: A002 - signature of the base class
            log.debug(format, *args)

    server = ThreadingHTTPServer((host, port), Handler)
    threading.Thread(target=server.serve_forever, name="health", daemon=True).start()
    return server