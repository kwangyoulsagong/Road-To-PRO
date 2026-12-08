"""farm 실행 시간 예산 · 기록 (specs/093 FR-11)."""
import io
import json
import os
import shutil
import sys
import tempfile
import unittest
from contextlib import redirect_stderr, redirect_stdout

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))

from farm import cli, timing  # noqa: E402


class _Tmp(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.mkdtemp(prefix="farm093-")
        self.hist = os.path.join(self.tmp, "timing-history.jsonl")
        self.budgets = os.path.join(self.tmp, "budgets.json")
        with open(self.budgets, "w", encoding="utf-8") as f:
            json.dump({"minutes": {"art": 30, "logic:match": 20, "logic:all": 25, "shot": 3}}, f)

    def tearDown(self):
        shutil.rmtree(self.tmp, ignore_errors=True)

    def lines(self):
        with open(self.hist, encoding="utf-8") as f:
            return [json.loads(x) for x in f if x.strip()]


class BudgetTests(_Tmp):
    def test_repo_budget_file_parses_and_has_kinds(self):
        b = timing.load_budgets()
        for k in ("art", "shot", "bench", "logic:match", "logic:presentation", "logic:all", "verify"):
            self.assertIn(k, b, k)

    def test_key_for_logic_uses_heaviest_scope(self):
        self.assertEqual(timing.key("logic", "match,presentation"), "logic:match")
        self.assertEqual(timing.key("logic", "presentation"), "logic:presentation")
        self.assertEqual(timing.key("logic", "all"), "logic:all")
        self.assertEqual(timing.key("art", None), "art")

    def test_over_budget_warns_and_records(self):
        err = io.StringIO()
        with redirect_stderr(err):
            rec = timing.record("art", None, 31 * 60, ok=True, spec="093", history=self.hist, budgets_path=self.budgets)
        self.assertTrue(rec["over"])
        self.assertIn("시간 예산 초과", err.getvalue())
        self.assertIn("art", err.getvalue())
        self.assertEqual(self.lines()[-1]["key"], "art")

    def test_within_budget_silent(self):
        err = io.StringIO()
        with redirect_stderr(err):
            rec = timing.record("shot", None, 60, ok=True, spec=None, history=self.hist, budgets_path=self.budgets)
        self.assertFalse(rec["over"])
        self.assertEqual(err.getvalue(), "")
        self.assertEqual(len(self.lines()), 1)

    def test_unknown_key_records_without_budget(self):
        rec = timing.record("logic", "filter", 9999, ok=True, spec=None, history=self.hist, budgets_path=self.budgets)
        self.assertIsNone(rec["budget_min"])
        self.assertFalse(rec["over"])

    def test_table_lists_recent(self):
        for s in (60, 120):
            timing.record("shot", None, s, ok=True, spec=None, history=self.hist, budgets_path=self.budgets)
        out = timing.table(history=self.hist, last=1)
        self.assertIn("shot", out)
        self.assertIn("2.0분", out)
        self.assertNotIn("1.0분", out)


class CliTests(_Tmp):
    def test_cli_records_each_long_run(self):
        cli.TIMING = lambda kind, scope, sec, ok, spec: timing.record(kind, scope, sec, ok, spec, history=self.hist, budgets_path=self.budgets)
        try:
            with redirect_stdout(io.StringIO()), redirect_stderr(io.StringIO()):
                cli.main(["art", "--no-clean", "--spec", "093"], handlers={"art": lambda a: None})
        finally:
            cli.TIMING = None
        ln = self.lines()
        self.assertEqual(len(ln), 1)
        self.assertEqual(ln[0]["spec"], "093")
        self.assertTrue(ln[0]["ok"])

    def test_timing_command_prints_table(self):
        timing.record("shot", None, 60, ok=True, spec=None, history=self.hist, budgets_path=self.budgets)
        out = io.StringIO()
        old = timing.HISTORY
        timing.HISTORY = self.hist
        try:
            with redirect_stdout(out):
                code = cli.main(["timing", "--last", "5"])
        finally:
            timing.HISTORY = old
        self.assertEqual(code, 0)
        self.assertIn("shot", out.getvalue())


if __name__ == "__main__":
    unittest.main()
