import unittest
from decimal import Decimal

from scope_pilot import MODES, api_rows, metrics, report


def capture(mode):
    search = dict(source="OFAC", status="Completed", fromCache=False, durationMs=30)
    response = dict(search, result=dict(hasMatches=True, matchCount=1, isPartial=False))
    common = dict(scope=mode, status="Completed", coverage=dict(reconciled=True), selectedCount=1, notApplicable=[])
    detail = dict(common, id=mode, subject=dict(id="test"), application="app", tenant="qa", searches=[search])
    results = dict(common, screeningId=mode, subjects=[dict(subjectId="test", sources=[response])])
    return dict(caseId="one", expected={"OFAC": "positive"}, detail=detail, results=results, costs={"OFAC": 0.15})


class PilotTests(unittest.TestCase):
    def test_paired_api_captures(self):
        summary = list(report(list(api_rows([capture(mode) for mode in MODES]))))
        self.assertEqual(len(summary), 6)
        for row in summary:
            self.assertEqual(row["precision_candidatos"], 1)
            self.assertEqual(row["p95_ms"], 30)
            self.assertEqual(row["costo_total"], Decimal("0.15"))

    def test_rejects_missing_modes_duplicate_screenings_and_different_subjects(self):
        runs = [capture(mode) for mode in MODES]
        with self.assertRaises(ValueError):
            list(report(list(api_rows(runs[:2]))))
        with self.assertRaises(ValueError):
            list(api_rows(runs + runs))
        runs[2]["detail"]["subject"]["id"] = "other"
        runs[2]["results"]["subjects"][0]["subjectId"] = "other"
        with self.assertRaises(ValueError):
            list(api_rows(runs))

    def test_homonym_is_not_a_true_positive(self):
        row = metrics([dict(status="Completed", matches=1, expected="homonym")])
        self.assertEqual(row["precision_candidatos"], 0)
        self.assertEqual(row["homonimos_devueltos"], 1)
        self.assertIsNone(row["sensibilidad_global"])
        self.assertEqual(row["homonimos_sin_aviso_identidad"], 1)
        flagged = metrics([dict(status="Completed", matches=1, expected="homonym", review="VerifyIdentity")])
        self.assertEqual(flagged["precision_candidatos"], 0)
        self.assertEqual(flagged["homonimos_sin_aviso_identidad"], 0)
        self.assertEqual(flagged["candidatos_revision_identidad"], 1)

    def test_absence_of_response_is_not_a_negative(self):
        rows = [dict(expected="positive", matches=None, status=status)
                for status in ("Failed", "Expired", "Skipped", "NotSelected", "Excluded")]
        rows.append(dict(expected="positive", matches=0, status="Completed", partial=True))
        row = metrics(rows)
        self.assertEqual(row["positivos_sin_recuperar"], 6)
        self.assertEqual(row["falsos_negativos_concluyentes"], 0)
        self.assertEqual(row["fallidas"], 2)
        self.assertIsNone(row["precision_candidatos"])
        self.assertIsNone(row["p95_ms"])
        self.assertIsNone(row["costo_total"])

    def test_percentiles_ignore_cache_and_cost_requires_all_executions(self):
        rows = [dict(status="Completed", matches=0, expected="negative", durationMs=i, cost=0.1)
                for i in range(1, 21)]
        rows.append(dict(rows[0], cached=True, durationMs=999))
        row = metrics(rows)
        self.assertEqual(row["p95_ms"], 19)
        self.assertEqual(row["mediana_ms"], 10.5)
        self.assertEqual(row["costo_total"], Decimal("2.0"))
        del rows[1]["cost"]
        self.assertIsNone(metrics(rows)["costo_total"])

    def test_nonzero_matches_with_negative_flag_is_invalid(self):
        run = capture("Recommended")
        run["results"]["subjects"][0]["sources"][0]["result"]["hasMatches"] = False
        with self.assertRaises(ValueError):
            list(api_rows([run]))
