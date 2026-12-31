"""Offline T23 scoring. Only aggregated output, no credentials, external calls or raw payloads."""
import argparse
import csv
import json
import math
import statistics
from collections import defaultdict
from decimal import Decimal
from pathlib import Path

MODES = ("Recommended", "Exhaustive", "Custom")
OUTSIDE = {"NotSelected", "Excluded"}
FAILED = {"Failed", "Expired"}
LABELS = {"positive", "negative", "warning", "homonym"}


def require(condition, message):
    if not condition:
        raise ValueError(message)


def indexed(items):
    result = {item["source"]: item for item in items}
    require(len(result) == len(items), "Duplicate source")
    return result


def api_rows(runs):
    """Each run bundles the two final GET responses with independent source labels."""
    seen = set()
    identities = {}
    for run in runs:
        detail, results = run["detail"], run["results"]
        key = detail["id"]
        require(key and key == results["screeningId"] and key not in seen, "Duplicate or mismatched screening")
        seen.add(key)
        require(detail["status"] == results["status"] and detail["status"] in
                ("Completed", "CompletedWithErrors"), "Screening not final")
        require(detail["scope"] == results["scope"] and detail["coverage"] == results["coverage"]
                and detail["coverage"]["reconciled"] is True, "Unverified coverage")
        subject, = results["subjects"]
        identity = (detail["tenant"], detail["application"], subject["subjectId"])
        require(subject["subjectId"] == detail["subject"]["id"] and
                identities.setdefault(run["caseId"], identity) == identity, "Subject or tenant mismatch")
        searches = indexed(detail["searches"])
        outcomes = indexed(subject["sources"])
        excluded = indexed(detail["notApplicable"])
        require(searches.keys() == outcomes.keys() and not searches.keys() & excluded.keys()
                and excluded == indexed(results["notApplicable"]), "Source list mismatch")
        require(len(searches) + len(excluded) == detail["selectedCount"] == results["selectedCount"],
                "Selection mismatch")
        require(run["expected"] and (searches.keys() | excluded.keys()) <= run["expected"].keys(), "Missing labels")
        require(run.get("costs", {}).keys() <= searches.keys(), "Unexpected cost")
        for source, label in run["expected"].items():
            row = dict(caseId=run["caseId"], scope=detail["scope"], source=source, expected=label,
                       status="Excluded" if source in excluded else "NotSelected", matches=None)
            if source in searches:
                search, outcome = searches[source], outcomes[source]
                require(search["status"] == outcome["status"] and search["fromCache"] == outcome["fromCache"],
                        "Execution mismatch")
                result = outcome.get("result")
                status = search["status"]
                require((status == "Completed") == (result is not None), "Missing or unexpected result")
                if result:
                    require(result["hasMatches"] == (result["matchCount"] > 0), "Inconsistent match flag")
                row.update(status=status, matches=result["matchCount"] if result else None,
                           review=outcome.get("reviewCode"), partial=bool(result and result["isPartial"]),
                           cached=search["fromCache"], durationMs=search.get("durationMs"),
                           cost=run.get("costs", {}).get(source))
            yield row


def validate(rows):
    require(rows, "No data")
    groups = defaultdict(dict)
    for r in rows:
        case, source, mode = r["caseId"], r["source"], r["scope"]
        require(case and source and mode in MODES and r["expected"] in LABELS, "Unknown case, mode or label")
        require(source.isascii() and source.isalnum(), "Invalid source code")
        group = groups[case, source]
        require(mode not in group, "Duplicate case/source/mode")
        group[mode] = r["expected"]
        status, count = r["status"], r["matches"]
        require(status in OUTSIDE | FAILED | {"Skipped", "Completed"}, "Invalid status")
        require((type(count) is int and count >= 0) if status == "Completed" else count is None,
                "Invalid match count")
        require(not r.get("cached") or status == "Completed", "Invalid cache state")
        require(status != "NotSelected" or mode == "Custom", "Missing source outside Custom")
        for name in ("durationMs", "cost"):
            value = r.get(name)
            require(value is None or (type(value) in (int, float) and math.isfinite(value) and value >= 0),
                    "Invalid duration or cost")
    for group in groups.values():
        require(set(group) == set(MODES) and len(set(group.values())) == 1, "Unpaired or inconsistent labels")


def ratio(n, d):
    return round(n / d, 4) if d else None


def metrics(rows):
    completed = [r for r in rows if r["status"] == "Completed"]
    candidates = [r for r in completed if r["matches"]]
    positives = [r for r in rows if r["expected"] == "positive"]
    tp = sum(r["expected"] == "positive" for r in candidates)
    negative = [r for r in completed if not r["matches"] and not r.get("review") and not r.get("partial")]
    attempts = [r for r in rows if r["status"] in FAILED | {"Completed"} and not r.get("cached")]
    times = sorted(r["durationMs"] for r in attempts if r.get("durationMs") is not None)
    costs = [Decimal(str(r["cost"])) for r in attempts if r.get("cost") is not None]
    return dict(
        pares=len(rows), positivos_conocidos=len(positives), positivos_recuperados=tp,
        positivos_fuera=sum(r["status"] in OUTSIDE for r in positives),
        positivos_sin_recuperar=len(positives) - tp,
        falsos_negativos_concluyentes=sum(r["expected"] == "positive" for r in negative),
        candidatos=len(candidates), candidatos_falsos=len(candidates)-tp,
        homonimos_devueltos=sum(r["expected"] == "homonym" for r in candidates),
        precision_candidatos=ratio(tp, len(candidates)), sensibilidad_global=ratio(tp, len(positives)),
        candidatos_revision_identidad=sum(r.get("review") == "VerifyIdentity" for r in candidates),
        homonimos_sin_aviso_identidad=sum(r["expected"] == "homonym" and
                                         r.get("review") != "VerifyIdentity" for r in candidates),
        avisos_tipo_correctos=sum(r["expected"] == "warning" and r.get("review") == "VerifySubjectType"
                                  and not r["matches"] for r in completed),
        fallos_tipo=sum(r["expected"] == "warning" and (bool(r["matches"]) or
                         r.get("review") != "VerifySubjectType") for r in completed),
        excluidas=sum(r["status"] == "Excluded" for r in rows),
        no_elegidas=sum(r["status"] == "NotSelected" for r in rows),
        omitidas=sum(r["status"] == "Skipped" for r in rows),
        fallidas=sum(r["status"] in FAILED for r in rows),
        completas=sum(not r.get("partial") for r in completed),
        parciales=sum(bool(r.get("partial")) for r in completed),
        limitadas=sum(r.get("review") == "ProcessingLimit" for r in completed),
        revision=sum(bool(r.get("review") or r.get("partial")) for r in completed),
        cache=sum(bool(r.get("cached")) for r in completed),
        ejecuciones_sin_cache=len(attempts), muestras_tiempo=len(times),
        mediana_ms=statistics.median(times) if times else None,
        p95_ms=times[math.ceil(len(times)*0.95)-1] if times else None,
        costo_total=sum(costs) if costs and len(costs) == len(attempts) else None)


def report(rows):
    validate(rows)
    for mode in MODES:
        subset = [r for r in rows if r["scope"] == mode]
        yield dict(modo=mode, fuente="TOTAL", **metrics(subset))
        for source in sorted({r["source"] for r in subset}):
            yield dict(modo=mode, fuente=source, **metrics([r for r in subset if r["source"] == source]))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("input", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--api", action="store_true", help="Read paired API captures instead of test rows")
    args = parser.parse_args()
    require(args.input.resolve() != args.output.resolve(), "Choose a separate output")
    data = json.loads(args.input.read_text(encoding="utf-8-sig"))
    summary = list(report(list(api_rows(data)) if args.api else data))
    with args.output.open("w", encoding="utf-8-sig", newline="") as out:
        writer = csv.DictWriter(out, fieldnames=list(summary[0]))
        writer.writeheader()
        writer.writerows(summary)
