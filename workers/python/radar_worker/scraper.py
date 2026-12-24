"""Base of the worker sources: each one implements `Scraper` and is registered in `registry.py`."""

from __future__ import annotations

import time
from abc import ABC, abstractmethod
from dataclasses import dataclass

from .contracts import ScrapeResult, SearchRequest
from .fault import Fault


class SourceError(Exception):
    """A problem of the source; it becomes a failed message with this code."""

    def __init__(self, code: str, message: str, retryable: bool = False, http_status: int | None = None, host: str | None = None, fault: Fault | None = None) -> None:
        super().__init__(message)
        self.code = code
        self.retryable = retryable
        # For the call log: the HTTP status the source answered with and the host asked (never a path or query).
        self.http_status = http_status
        self.host = host
        # Whose fault it was, when the scraper can tell; otherwise the executor derives it from the error code.
        self.fault = fault


@dataclass(frozen=True)
class Deadline:
    """Time the scraper has left; it checks it between calls and uses `remaining()` as the timeout of each call."""

    expires_at: float

    @staticmethod
    def after(seconds: float) -> "Deadline":
        return Deadline(time.monotonic() + seconds)

    def remaining(self, minimum: float = 1.0) -> float:
        return max(minimum, self.expires_at - time.monotonic())

    def expired(self) -> bool:
        return time.monotonic() >= self.expires_at


class Scraper(ABC):
    source_code: str

    @abstractmethod
    def search(self, request: SearchRequest, deadline: Deadline) -> ScrapeResult:
        """Runs the search. Raises `SourceError` when the source fails; never returns `None`."""
