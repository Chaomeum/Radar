"""Sources served by this worker, by catalog code (`radar.sources.code`)."""

from __future__ import annotations

from .scraper import Scraper


class SourceRegistry:
    def __init__(self, scrapers: list[Scraper]) -> None:
        self._by_code: dict[str, Scraper] = {}
        for scraper in scrapers:
            key = scraper.source_code.upper()
            if key in self._by_code:
                raise ValueError(f"Two scrapers for the source {scraper.source_code}.")
            self._by_code[key] = scraper

    def get(self, code: str) -> Scraper | None:
        return self._by_code.get(code.upper())

    @property
    def codes(self) -> list[str]:
        return sorted(self._by_code)


def default_registry() -> SourceRegistry:
    from .sources.interpol import InterpolScraper

    return SourceRegistry([InterpolScraper()])
