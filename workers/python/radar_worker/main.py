"""Python worker startup: `python -m radar_worker`."""

from __future__ import annotations

import logging
import signal
import threading

from .evidence import BlobEvidenceStore
from .executor import SearchExecutor
from .kafka_io import ResultPublisher, run_consumer
from .registry import default_registry
from .settings import Settings
from .telemetry import WorkerStats, start_health_server


def main() -> None:
    settings = Settings.from_environment()
    logging.basicConfig(level=settings.log_level, format="%(asctime)s %(levelname)s %(name)s: %(message)s")
    log = logging.getLogger("radar.worker")
    registry = default_registry()
    executor = SearchExecutor(registry, BlobEvidenceStore(settings), settings)
    publisher = ResultPublisher(settings)
    stats = WorkerStats(max_idle_seconds=settings.max_processing_seconds + 120)
    health = start_health_server(stats, settings.health_host, settings.health_port) if settings.health_port else None
    if health is not None:
        log.info("Health and metrics on %s:%d", settings.health_host, health.server_port)
    stop = threading.Event()
    signal.signal(signal.SIGINT, lambda *_: stop.set())
    signal.signal(signal.SIGTERM, lambda *_: stop.set())
    log.info("Radar Python worker: sources %s, %d consumer(s)", ", ".join(registry.codes), settings.consumers)
    threads = [
        threading.Thread(target=run_consumer, args=(i, settings, executor, publisher, stop, stats), name=f"consumer-{i}")
        for i in range(settings.consumers)
    ]
    for thread in threads:
        thread.start()
    while not stop.is_set() and any(t.is_alive() for t in threads):
        stop.wait(1)
    stop.set()
    for thread in threads:
        thread.join(timeout=15)
    if health is not None:
        health.shutdown()
    log.info("Radar Python worker stopped")
