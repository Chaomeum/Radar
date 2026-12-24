"""Runs a search: the source scraper with its deadline and the retries worth making, then uploads its evidences.
A source problem is never raised: it comes back as a `failed` message."""

from __future__ import annotations

import logging
import threading
import time
from datetime import datetime, timezone
from typing import Any, Callable

from .contracts import ErrorCodes, SearchRequest, StoredEvidence, call_event, completed_message, failed_message
from .evidence import EvidenceStore
from .fault import OURS, Fault, for_error_code, from_exception
from .registry import SourceRegistry
from .scraper import Deadline, SourceError
from .settings import Settings

log = logging.getLogger("radar.executor")


class SearchExecutor:
    def __init__(
        self,
        registry: SourceRegistry,
        store: EvidenceStore,
        settings: Settings,
        sleep: Callable[[float], None] = time.sleep,
    ) -> None:
        self._registry = registry
        self._store = store
        self._settings = settings
        self._sleep = sleep
        self._limits: dict[str, threading.BoundedSemaphore] = {}
        self._lock = threading.Lock()

    def execute(self, request: SearchRequest) -> tuple[str, dict[str, Any]]:
        """Returns the topic kind (`completed` or `failed`) and the message to publish."""
        start = time.monotonic()
        code = request.source_code
        scraper = self._registry.get(code)
        if scraper is None:
            return "failed", failed_message(request, ErrorCodes.UNSUPPORTED_SOURCE, f"This worker does not have the source {code}.", False, 0, 0)

        if request.expires_at is not None and request.expires_at <= datetime.now(timezone.utc):
            log.warning("%s search %s reached the worker after its deadline (%s); it is not run", code, request.search_id, request.expires_at)
            return "failed", failed_message(request, ErrorCodes.EXPIRED, "The search reached the worker after its deadline and was not run.", False, 0, 0)

        timeout = max(1, request.timeout_seconds)
        budget = self._settings.max_processing_seconds
        limit = self._limit_for(code, request.max_concurrency)
        calls: list[dict[str, Any]] | None = [] if self._settings.capture_calls else None
        attempt = 0
        while True:
            attempt += 1
            http_status = host = fault = None
            try:
                with limit:
                    attempt_start = time.monotonic()
                    result = scraper.search(request, Deadline.after(timeout))
            except SourceError as error:
                code_, message, retryable = error.code, str(error), error.retryable
                http_status, host = error.http_status, error.host
                fault = error.fault or from_exception(error.__cause__) or for_error_code(code_)
            except Exception as error:  # noqa: BLE001 - a scraper bug must come back as a failed search, not kill the worker
                log.exception("Unexpected error in %s for search %s", code, request.search_id)
                code_, message, retryable = ErrorCodes.WORKER_ERROR, f"Unexpected error while querying the source: {error}", False
                fault = from_exception(error) or Fault(OURS, None, type(error).__name__)
            else:
                if calls is not None:
                    calls.append(call_event(attempt, _ms(attempt_start)))
                return self._complete(request, result, attempt, start, calls)

            delay = self._settings.retry_delay_seconds * attempt
            elapsed = time.monotonic() - start
            give_up = not retryable or attempt >= self._settings.max_attempts or elapsed + delay + timeout > budget
            if calls is not None:
                calls.append(call_event(attempt, _ms(attempt_start), code_, retryable, host, http_status, None if give_up else int(delay * 1000), message, fault))
            if give_up:
                log.warning("%s search %s failed with %s after %d attempt(s): %s", code, request.search_id, code_, attempt, message)
                return "failed", failed_message(request, code_, message, retryable, _ms(start), attempt, calls)
            log.info("%s search %s failed with %s on attempt %d; retrying in %s s", code, request.search_id, code_, attempt, delay)
            self._sleep(delay)

    def _complete(self, request: SearchRequest, result, attempts: int, start: float, calls: list[dict[str, Any]] | None) -> tuple[str, dict[str, Any]]:
        captured_at = datetime.now(timezone.utc)
        stored: list[StoredEvidence] = []
        try:
            for index, evidence in enumerate(result.evidences, start=1):
                stored.append(self._store.save(request.tenant_code, request.result_id, index, captured_at, evidence))
        except Exception as error:  # noqa: BLE001
            log.exception("Could not store the evidences of %s search %s", request.source_code, request.search_id)
            return "failed", failed_message(
                request, ErrorCodes.WORKER_ERROR, f"The search finished but its evidence could not be stored: {error}", True, _ms(start), attempts, calls
            )
        log.info("%s search %s completed with %d match(es) after %d attempt(s)", request.source_code, request.search_id, result.match_count, attempts)
        return "completed", completed_message(request, result, stored, _ms(start), attempts, calls)

    def _limit_for(self, code: str, concurrency: int) -> threading.BoundedSemaphore:
        with self._lock:
            if code not in self._limits:
                self._limits[code] = threading.BoundedSemaphore(max(1, concurrency))
            return self._limits[code]


def _ms(start: float) -> int:
    return int((time.monotonic() - start) * 1000)
