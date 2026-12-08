"""스펙 마지막 검증 한 번에 (specs/093 FR-12): 바뀐 파일 → 필요한 단계만, 앞 단계 실패 시 멈춤, 예상 시간 먼저."""
import io
import os
import sys
import unittest
from contextlib import redirect_stdout, redirect_stderr

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))

from farm import cli, verify  # noqa: E402


def kinds(steps):
    return [s[0] for s in steps]


class PlanTests(unittest.TestCase):
    def plan(self, changed, scenarios=(), bench=False):
        return verify.plan(changed, spec="099", scenarios=list(scenarios), has_bench=bench)

    def test_docs_only_nothing(self):
        self.assertEqual(self.plan(["specs/099-x/spec.md", "docs/index.html"]), [])

    def test_match_engine_logic_and_bench(self):
        st = self.plan(["Assets/_Project/MatchEngine/Runtime/Actions/ActionSystem.cs"], bench=True)
        self.assertEqual(kinds(st), ["logic", "bench"])

    def test_match_engine_without_bench_config_no_bench(self):
        self.assertEqual(kinds(self.plan(["Assets/_Project/MatchEngine/Runtime/A.cs"], bench=False)), ["logic"])

    def test_tuning_counts_as_tick_path(self):
        self.assertEqual(kinds(self.plan(["Data/tuning/action.json"], bench=True)), ["logic", "bench"])

    def test_presentation_logic_and_shot_per_scenario(self):
        st = self.plan(["Assets/_Project/Presentation/Runtime/Players/Logic/AnimPlan.cs"], scenarios=["099-a", "099-b"])
        self.assertEqual(kinds(st), ["logic", "shot", "shot"])
        self.assertEqual([s[1].get("scenario") for s in st if s[0] == "shot"], ["099-a", "099-b"])

    def test_presentation_without_scenarios_no_shot(self):
        self.assertEqual(kinds(self.plan(["Assets/_Project/Presentation/Runtime/A.cs"])), ["logic"])

    def test_blender_art_only(self):
        self.assertEqual(kinds(self.plan(["Art/Blender/scripts/gen_player.py"])), ["art"])

    def test_farm_tool_only_selftest(self):
        self.assertEqual(kinds(self.plan(["Tools/devicefarm/farm/cli.py"])), ["farm-selftest"])

    def test_order_fixed(self):
        st = self.plan(["Art/Blender/tests/test_player.py", "Assets/_Project/MatchEngine/Runtime/A.cs",
                        "Assets/_Project/Presentation/Runtime/B.cs"], scenarios=["099-a"], bench=True)
        self.assertEqual(kinds(st), ["logic", "bench", "art", "shot"])


class RunTests(unittest.TestCase):
    def test_stops_after_first_failure(self):
        ran = []

        def runner(step):
            ran.append(step[0])
            return 1 if step[0] == "bench" else 0

        steps = [("logic", {}), ("bench", {}), ("art", {}), ("shot", {"scenario": "x"})]
        with redirect_stdout(io.StringIO()), redirect_stderr(io.StringIO()):
            code = verify.run(steps, runner, budgets={"logic:all": 25, "bench": 5, "art": 30, "shot": 3})
        self.assertNotEqual(code, 0)
        self.assertEqual(ran, ["logic", "bench"])

    def test_prints_estimate_first(self):
        out = io.StringIO()
        with redirect_stdout(out), redirect_stderr(io.StringIO()):
            verify.run([("art", {}), ("shot", {"scenario": "x"})], lambda s: 0, budgets={"art": 30, "shot": 3})
        first = out.getvalue().splitlines()[0]
        self.assertIn("예상", first)
        self.assertIn("33", first)

    def test_nothing_to_run_ok(self):
        out = io.StringIO()
        with redirect_stdout(out):
            self.assertEqual(verify.run([], lambda s: 0, budgets={}), 0)
        self.assertIn("검증할 코드 변경 없음", out.getvalue())


class PartialEnvTests(unittest.TestCase):
    """중간 단계는 FARM_VERIFY_PARTIAL=1, 마지막 단계는 없음 (뒤 단계가 채울 증거 없는 AC로 멈추지 않게)."""

    def test_env_only_before_last(self):
        steps = [("logic", {"scope": "auto"}), ("shot", {"scenario": "x"})]
        seen = []
        orig = verify.subprocess.call
        verify.subprocess.call = lambda cmd, cwd=None, env=None: seen.append(env.get("FARM_VERIFY_PARTIAL")) or 0
        try:
            r = verify._subprocess_runner("099", [], steps)
            for st in steps:
                r(st)
        finally:
            verify.subprocess.call = orig
        self.assertEqual(seen, ["1", None])


class CliTests(unittest.TestCase):
    def test_verify_command_wired(self):
        seen = []
        code = cli.main(["verify", "--spec", "099", "--no-clean"], handlers={"verify": lambda a: seen.append(a.spec)})
        self.assertEqual(seen, ["099"])
        self.assertEqual(code, 0)


if __name__ == "__main__":
    unittest.main()
