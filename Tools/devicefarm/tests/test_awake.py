"""farm 실행 동안 잠자기 방지 (specs/093 FR-06, AC-05)."""
import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))

from farm import awake, cli  # noqa: E402


class _FakePopen:
    calls = []

    def __init__(self, cmd, **kw):
        _FakePopen.calls.append(cmd)


class StartTests(unittest.TestCase):
    def setUp(self):
        _FakePopen.calls = []

    def test_macos_spawns_caffeinate_bound_to_pid(self):
        p = awake.start(pid=4242, platform="darwin", which=lambda n: "/usr/bin/caffeinate", popen=_FakePopen)
        self.assertIsNotNone(p)
        self.assertEqual(_FakePopen.calls, [["/usr/bin/caffeinate", "-dis", "-w", "4242"]])

    def test_other_os_noop(self):
        self.assertIsNone(awake.start(pid=1, platform="linux", which=lambda n: "/usr/bin/caffeinate", popen=_FakePopen))
        self.assertEqual(_FakePopen.calls, [])

    def test_missing_caffeinate_noop(self):
        self.assertIsNone(awake.start(pid=1, platform="darwin", which=lambda n: None, popen=_FakePopen))
        self.assertEqual(_FakePopen.calls, [])

    def test_spawn_error_is_warning_only(self):
        def boom(*a, **k):
            raise OSError("no")
        self.assertIsNone(awake.start(pid=1, platform="darwin", which=lambda n: "/x", popen=boom))


class CliTests(unittest.TestCase):
    """긴 명령(logic·shot·bench·art·verify)만 잠자기 방지를 켠다 — 정리·도움말 같은 짧은 명령은 켜지 않는다."""

    def run_cli(self, argv):
        started = []
        cli.AWAKE = lambda: started.append(True)
        try:
            cli.main(argv, handlers={"art": lambda a: None, "clean": lambda a: None})
        finally:
            cli.AWAKE = None
        return started

    def test_long_command_starts(self):
        self.assertEqual(self.run_cli(["art", "--no-clean"]), [True])

    def test_short_command_does_not(self):
        self.assertEqual(self.run_cli(["clean", "--dry-run"]), [])


if __name__ == "__main__":
    unittest.main()
