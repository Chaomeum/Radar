"""INTERPOL: red notices (wanted persons). The public service rejects clients without a browser fingerprint (403),
so it runs in Python with curl_cffi impersonating Chrome."""

from __future__ import annotations

import html
from datetime import datetime, timezone

from ..contracts import ErrorCodes, Evidence, Finding, ScrapeResult, SearchRequest
from ..fault import CHANGED, PARSE, UNKNOWN, Fault, from_exception, from_http_status
from ..matching import NormalizedName, may_match, score
from ..scraper import Deadline, Scraper, SourceError

API = "https://ws-public.interpol.int/notices/v1/red"
HOST = "ws-public.interpol.int"
PAGE_URL = "https://www.interpol.int/en/How-we-work/Notices/Red-Notices/View-Red-Notices"
CLASSIFIER_VERSION = "name-match-v2"
PAYLOAD_VERSION = 1


class InterpolScraper(Scraper):
    source_code = "INTERPOL"

    def search(self, request: SearchRequest, deadline: Deadline) -> ScrapeResult:
        subject = request.subject
        settings = request.settings
        min_score = float(settings.get("minScore", 85))
        max_matches = int(settings.get("maxMatches", 25))
        page_size = int(settings.get("pageSize", 160))
        retrieved = datetime.now(timezone.utc)
        query = NormalizedName.of(subject.name, subject.type)

        notices: list[dict] = []
        total = 0
        if subject.type == "Person":
            total, notices = self._fetch(subject.name, page_size, deadline)

        matches = []
        for notice in notices:
            full = f"{notice.get('forename') or ''} {notice.get('name') or ''}".strip()
            candidate = NormalizedName.of(full, "Person")
            if not may_match(query, candidate):
                continue
            value = score(query, candidate)
            if value < min_score:
                continue
            matches.append((value, full, notice))
        matches.sort(key=lambda m: -m[0])
        matches = matches[:max_matches]

        payload = {
            "list": "INTERPOL Red Notices",
            "listUrl": PAGE_URL,
            "retrievedAt": retrieved.isoformat(),
            "entriesScreened": len(notices),
            "totalReported": total,
            "minScore": min_score,
            "query": {"name": subject.name, "normalizedName": query.value, "type": subject.type, "taxId": subject.tax_id},
            "matches": [
                {
                    "entryId": m[2].get("entity_id"),
                    "name": m[1],
                    "matchedName": m[1],
                    "kind": "Person",
                    "matchType": "Name",
                    "score": m[0],
                    "nameScore": m[0],
                    "dateOfBirth": m[2].get("date_of_birth"),
                    "nationalities": m[2].get("nationalities") or [],
                    "detailsUrl": (m[2].get("_links", {}).get("self", {}) or {}).get("href"),
                }
                for m in matches
            ],
        }
        findings = [
            Finding(
                finding_type="Sanction",
                risk_category="SanctionsLists",
                severity="High" if m[0] >= 95 else "Low",
                classifier_version=CLASSIFIER_VERSION,
                relevance=round(m[0] / 100, 3),
                matched_name=m[1],
                score=m[0],
                description=f"Possible match in INTERPOL (red notice): {m[1]}"
                + (f", born {m[2]['date_of_birth']}" if m[2].get("date_of_birth") else "")
                + ("" if m[0] >= 95 else " (possible namesake)"),
                url=(m[2].get("_links", {}).get("self", {}) or {}).get("href"),
            )
            for m in matches
        ]
        n = len(matches)
        summary = (
            f"{n} possible match(es) in INTERPOL red notices."
            if n
            else ("No matches in INTERPOL red notices." if subject.type == "Person" else "INTERPOL only publishes persons; it does not apply to companies.")
        )
        evidences = [Evidence("Html", _report(subject.name, retrieved, total, matches).encode("utf-8"), PAGE_URL)]
        return ScrapeResult(n > 0, n, summary, PAYLOAD_VERSION, payload, findings, evidences)

    def _fetch(self, name: str, page_size: int, deadline: Deadline) -> tuple[int, list[dict]]:
        from curl_cffi import requests

        notices: dict[str, dict] = {}
        total = 0
        tokens = name.split()
        queries = [{"name": name}]
        if len(tokens) > 1:
            queries.append({"forename": tokens[0], "name": " ".join(tokens[1:])})
            queries.append({"name": tokens[-1]})
        for params in queries:
            if deadline.expired():
                raise SourceError(ErrorCodes.TIMEOUT, "Timed out while querying INTERPOL.", True)
            try:
                response = requests.get(
                    API,
                    params={**params, "resultPerPage": page_size},
                    impersonate="chrome",
                    timeout=deadline.remaining(),
                )
            except Exception as error:  # noqa: BLE001
                raise SourceError(
                    ErrorCodes.SOURCE_UNAVAILABLE, f"Could not query INTERPOL: {error}", True, host=HOST,
                    fault=from_exception(error) or Fault(UNKNOWN, None, type(error).__name__),
                ) from error
            status = response.status_code
            if status == 403:
                raise SourceError(ErrorCodes.ANTI_BOT_CHALLENGE, "INTERPOL blocked the query (403).", True, status, HOST, from_http_status(status))
            if status == 429:
                raise SourceError(ErrorCodes.RATE_LIMITED, "INTERPOL rate-limited the queries (429).", True, status, HOST, from_http_status(status))
            if status >= 500:
                raise SourceError(ErrorCodes.SOURCE_UNAVAILABLE, f"INTERPOL responded {status}.", True, status, HOST, from_http_status(status))
            if status != 200:
                raise SourceError(ErrorCodes.SOURCE_UNAVAILABLE, f"INTERPOL responded {status}.", False, status, HOST, from_http_status(status))
            try:
                data = response.json()
                total = max(total, int(data.get("total", 0)))
                for notice in data.get("_embedded", {}).get("notices", []):
                    notices[str(notice.get("entity_id"))] = notice
            except (ValueError, AttributeError, TypeError) as error:
                raise SourceError(ErrorCodes.PARSE_ERROR, "Unrecognized INTERPOL response.", False, 200, HOST, Fault(CHANGED, PARSE, type(error).__name__)) from error
        return total, list(notices.values())


def _report(name: str, retrieved: datetime, total: int, matches: list) -> str:
    rows = "".join(
        f"<tr><td>{html.escape(m[1])}</td><td>{html.escape(str(m[2].get('date_of_birth') or ''))}</td>"
        f"<td>{html.escape(', '.join(m[2].get('nationalities') or []))}</td><td>{m[0]}</td><td>{html.escape(str(m[2].get('entity_id')))}</td></tr>"
        for m in matches
    )
    return (
        "<!doctype html><html><head><meta charset='utf-8'><title>INTERPOL query record</title></head><body>"
        f"<h2>Query record - INTERPOL (red notices)</h2><p>Name queried: {html.escape(name)}</p>"
        f"<p>Date: {retrieved:%Y-%m-%d %H:%M} UTC. Records returned by the source: {total}.</p>"
        f"<table border='1' cellpadding='4'><tr><th>Name</th><th>Date of birth</th><th>Nationality</th><th>Score</th><th>Id</th></tr>{rows}</table>"
        "</body></html>"
    )
