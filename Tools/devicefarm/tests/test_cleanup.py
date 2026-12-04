"""farm 실행 결과 · groom 캐시 자동 정리 테스트 (specs/089 AC-01~08)."""
import io
import json
import os
import shutil
import sys
import tempfile
import time
import unittest
from contextlib import redirect_stderr, redirect_stdout
from unittest import mock

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))

from farm import cleanup, cli, paths  # noqa: E402
from farm.errors import EXIT_OK, EXIT_USAGE, EXIT_VERIFY_FAILED, VerificationFailed  # noqa: E402

DAY = 86400


def run_name(i, kind="shot"):
    # i가 클수록 최근: 2026-11-01 00:00:00 + i분
    return f"202611{1 + i // 1440:02d}-{(i // 60) % 24:02d}{i % 60:02d}00-{kind}"


class _Tmp(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.mkdtemp(prefix="farm089-")
        self.runs = os.path.join(self.tmp, "runs")
        self.cache = os.path.join(self.tmp, "cache", "groom")
        os.makedirs(self.runs)
        os.makedirs(self.cache)

    def tearDown(self):
        shutil.rmtree(self.tmp, ignore_errors=True)

    def make_run(self, name, size=100):
        d = os.path.join(self.runs, name)
        os.makedirs(os.path.join(d, "sub"))
        with open(os.path.join(d, "sub", "a.bin"), "wb") as f:
            f.write(b"x" * size)
        return d

    def make_npz(self, name, age_days, now):
        p = os.path.join(self.cache, name)
        with open(p, "wb") as f:
            f.write(b"z" * 10)
        t = now - age_days * DAY
        os.utime(p, (t, t))
        return p

    def remaining_runs(self):
        return sorted(os.listdir(self.runs))


class RunsTests(_Tmp):
    def test_keeps_newest_n(self):  # AC-01
        n = 10
        names = [run_name(i) for i in range(n + 5)]
        for name in reversed(names):  # 생성 순서와 무관하게 이름 시각으로 판단
            self.make_run(name)
        targets = cleanup.plan_runs(self.runs, keep=n)
        cleanup.apply(targets, [self.runs])
        self.assertEqual(self.remaining_runs(), sorted(names[-n:]))

    def test_fewer_than_keep_removes_nothing(self):
        for i in range(3):
            self.make_run(run_name(i))
        self.assertEqual(cleanup.plan_runs(self.runs, keep=10), [])

    def test_latest_run_protected(self):  # AC-02
        names = [run_name(i) for i in range(15)]
        for name in names:
            self.make_run(name)
        oldest = os.path.join(self.runs, names[0])
        with open(os.path.join(self.runs, "latest.json"), "w", encoding="utf-8") as f:
            json.dump({"runDir": oldest + "/", "runs": []}, f)
        protect = cleanup.protected_runs(self.runs)
        targets = cleanup.plan_runs(self.runs, keep=10, protect=protect)
        cleanup.apply(targets, [self.runs])
        left = self.remaining_runs()
        self.assertIn(names[0], left)
        self.assertEqual(len([x for x in left if x != "latest.json"]), 11)

    def test_broken_latest_json_is_ignored(self):
        with open(os.path.join(self.runs, "latest.json"), "w") as f:
            f.write("{not json")
        self.assertEqual(cleanup.protected_runs(self.runs), set())
        os.remove(os.path.join(self.runs, "latest.json"))
        self.assertEqual(cleanup.protected_runs(self.runs), set())

    def test_ignores_non_run_entries(self):  # AC-03
        for i in range(12):
            self.make_run(run_name(i))
        with open(os.path.join(self.runs, "latest.json"), "w") as f:
            f.write("{}")
        os.makedirs(os.path.join(self.runs, "notes"))
        os.makedirs(os.path.join(self.runs, "2026-x-shot"))
        with open(os.path.join(self.runs, "20261101-000000-shot.txt"), "w") as f:
            f.write("file, not dir")
        targets = cleanup.plan_runs(self.runs, keep=1)
        names = {os.path.basename(t) for t in targets}
        self.assertEqual(len(names), 11)
        for keep in ("latest.json", "notes", "2026-x-shot", "20261101-000000-shot.txt"):
            self.assertNotIn(keep, names)


class GroomTests(_Tmp):
    def test_age_cutoff(self):  # AC-04
        now = time.time()
        old = self.make_npz("Hair_Afro-old.npz", 15, now)
        fresh = self.make_npz("Hair_Afro-new.npz", 13, now)
        other = self.make_npz("notes.txt", 30, now)
        targets = cleanup.plan_groom(self.cache, max_age_days=14, now=now)
        self.assertEqual(targets, [old])
        cleanup.apply(targets, [self.cache])
        self.assertFalse(os.path.exists(old))
        self.assertTrue(os.path.exists(fresh))
        self.assertTrue(os.path.exists(other))

    def test_missing_cache_dir(self):
        self.assertEqual(cleanup.plan_groom(os.path.join(self.tmp, "none"), 14, time.time()), [])


class SafetyTests(_Tmp):
    def test_symlink_outside_root(self):  # AC-08
        outside = os.path.join(self.tmp, "outside")
        os.makedirs(outside)
        with open(os.path.join(outside, "keep.txt"), "w") as f:
            f.write("keep")
        link = os.path.join(self.runs, run_name(0))
        os.symlink(outside, link)
        for i in range(1, 3):
            self.make_run(run_name(i))
        res = cleanup.apply(cleanup.plan_runs(self.runs, keep=2), [self.runs])
        self.assertTrue(os.path.exists(os.path.join(outside, "keep.txt")))
        self.assertFalse(os.path.lexists(link))
        self.assertEqual(res.removed, 1)

    def test_rejects_target_outside_roots(self):  # AC-08
        outside = os.path.join(self.tmp, "outside")
        os.makedirs(outside)
        res = cleanup.apply([outside, os.path.join(self.runs, "..", "outside")], [self.runs])
        self.assertTrue(os.path.isdir(outside))
        self.assertEqual(res.removed, 0)
        self.assertEqual(len(res.warnings), 2)

    def test_dry_run_deletes_nothing(self):
        for i in range(3):
            self.make_run(run_name(i), size=1000)
        res = cleanup.apply(cleanup.plan_runs(self.runs, keep=1), [self.runs], dry_run=True)
        self.assertEqual(len(self.remaining_runs()), 3)
        self.assertEqual(res.removed, 2)
        self.assertGreaterEqual(res.bytes, 2000)

    def test_delete_failure_is_warning(self):
        for i in range(2):
            self.make_run(run_name(i))
        with mock.patch("farm.cleanup.shutil.rmtree", side_effect=PermissionError("busy")):
            res = cleanup.apply(cleanup.plan_runs(self.runs, keep=1), [self.runs])
        self.assertEqual(res.removed, 0)
        self.assertEqual(res.bytes, 0)
        self.assertEqual(len(res.warnings), 1)


class CliTests(_Tmp):
    def setUp(self):
        super().setUp()
        p1 = mock.patch.object(paths, "RUNS_DIR", self.runs)
        p2 = mock.patch.object(paths, "GROOM_CACHE_DIR", self.cache)
        p1.start()
        p2.start()
        self.addCleanup(p1.stop)
        self.addCleanup(p2.stop)
        self.calls = []
        p3 = mock.patch.object(cli, "AUTO_CLEAN", lambda: self.calls.append(1))
        p3.start()
        self.addCleanup(p3.stop)

    def main(self, argv, handlers):
        out, err = io.StringIO(), io.StringIO()
        with redirect_stdout(out), redirect_stderr(err):
            code = cli.main(argv, handlers=handlers)
        return code, out.getvalue(), err.getvalue()

    def test_clean_dry_run(self):  # AC-05
        now = time.time()
        for i in range(4):
            self.make_run(run_name(i), size=2048)
        self.make_npz("Hair_X-old.npz", 30, now)
        code, out, _ = self.main(["clean", "--dry-run", "--keep", "2"], {"clean": cleanup.cmd_clean})
        self.assertEqual(code, EXIT_OK)
        self.assertEqual(len(self.remaining_runs()), 4)
        self.assertTrue(os.path.exists(os.path.join(self.cache, "Hair_X-old.npz")))
        self.assertIn(run_name(0), out)
        self.assertIn("Hair_X-old.npz", out)
        self.assertIn("미리보기", out)
        self.assertEqual(self.calls, [])  # clean 자신은 자동 정리를 또 부르지 않는다

    def test_clean_applies(self):
        for i in range(4):
            self.make_run(run_name(i))
        code, out, _ = self.main(["clean", "--keep", "2"], {"clean": cleanup.cmd_clean})
        self.assertEqual(code, EXIT_OK)
        self.assertEqual(self.remaining_runs(), [run_name(2), run_name(3)])

    def test_clean_keep_zero_rejected(self):
        code, _, _ = self.main(["clean", "--keep", "0"], {"clean": cleanup.cmd_clean})
        self.assertEqual(code, EXIT_USAGE)

    def test_auto_clean_runs(self):  # AC-06
        for cmd in ("logic", "shot", "bench", "art"):
            argv = [cmd, "--spec", "089"] if cmd == "bench" else [cmd]
            self.main(argv, {cmd: lambda a: None})
        self.assertEqual(len(self.calls), 4)

    def test_no_clean_flag(self):  # AC-06
        for cmd in ("logic", "shot", "bench", "art"):
            argv = [cmd, "--no-clean"] + (["--spec", "089"] if cmd == "bench" else [])
            self.main(argv, {cmd: lambda a: None})
        self.assertEqual(self.calls, [])

    def test_other_commands_do_not_clean(self):
        self.main(["build"], {"build": lambda a: None})
        self.assertEqual(self.calls, [])

    def test_clean_failure_keeps_exit_code(self):  # AC-07
        def boom():
            raise OSError("disk busy")

        def fail(a):
            raise VerificationFailed("x")

        with mock.patch.object(cli, "AUTO_CLEAN", boom):
            code, _, err = self.main(["shot"], {"shot": lambda a: None})
            self.assertEqual(code, EXIT_OK)
            self.assertIn("정리", err)
            code, _, _ = self.main(["shot"], {"shot": fail})
            self.assertEqual(code, EXIT_VERIFY_FAILED)

    def test_auto_clean_runs_after_failure(self):  # FR-01: 통과·실패 무관
        def fail(a):
            raise VerificationFailed("x")

        self.main(["shot"], {"shot": fail})
        self.assertEqual(len(self.calls), 1)

    def test_skips_runs_while_other_run_holds_lock(self):  # T07
        import subprocess
        for i in range(12):
            self.make_run(run_name(i))
        lock = os.path.join(self.tmp, "farm.lock")
        other = subprocess.Popen([sys.executable, "-c", "import time; time.sleep(30)"])
        self.addCleanup(other.kill)
        with open(lock, "w") as f:
            f.write(f"{other.pid}\n")
        with mock.patch.object(paths, "LOCK_FILE", lock):
            r, _ = cleanup.run()
            self.assertEqual(len(self.remaining_runs()), 12)
            self.assertEqual(r.removed, 0)
            self.assertIn("farm.lock", r.warnings[0])
            with open(lock, "w") as f:  # 자기 자신의 잠금은 막지 않는다
                f.write(f"{os.getpid()}\n")
            cleanup.run()
            self.assertEqual(len(self.remaining_runs()), 10)
        other.kill()
        other.wait()
        with mock.patch.object(paths, "LOCK_FILE", lock):  # 죽은 PID 잠금도 막지 않는다
            with open(lock, "w") as f:
                f.write(f"{other.pid}\n")
            self.assertFalse(cleanup.other_run_active())

    def test_auto_clean_summary(self):  # FR-08 · FR-09
        for i in range(12):
            self.make_run(run_name(i))
        out = io.StringIO()
        with redirect_stdout(out):
            cleanup.auto_clean()
        self.assertEqual(len(self.remaining_runs()), cleanup.KEEP_RUNS)
        self.assertIn("실행 2개", out.getvalue())
        with mock.patch("farm.cleanup.plan_runs", side_effect=OSError("x")):
            err = io.StringIO()
            with redirect_stderr(err):
                cleanup.auto_clean()  # 예외를 밖으로 내지 않는다
            self.assertIn("정리", err.getvalue())


if __name__ == "__main__":
    unittest.main()
