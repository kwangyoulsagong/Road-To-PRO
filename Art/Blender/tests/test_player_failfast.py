"""093 FR-03 · AC-02: 선수 생성이 실패하면 같은 생성을 다시 돌리지 않고 바로 같은 실패로 끝난다.
MPFB 모듈 이름을 없는 것으로 바꿔 생성기를 빨리 실패시킨다(종료 4 — test_missing_mpfb_exit4와 같은 방법)."""
import os
import time
import unittest

import _path  # noqa: F401
import test_player as TP


class FailFast(unittest.TestCase):
    def test_second_request_does_not_regenerate(self):
        env = dict(os.environ, PLAYER_MPFB_MODULE="bl_ext.nowhere.mpfb_missing")
        n0 = len(TP.GEN_CALLS)
        t0 = time.time()
        with self.assertRaises(AssertionError) as e1:
            TP.generated("failfast-probe", preview=False, env=env)
        first = time.time() - t0
        t1 = time.time()
        with self.assertRaises(AssertionError) as e2:
            TP.generated("failfast-probe", preview=False, env=env)
        second = time.time() - t1
        self.assertEqual(len(TP.GEN_CALLS) - n0, 1, TP.GEN_CALLS)
        self.assertEqual(str(e1.exception), str(e2.exception))
        self.assertIn("생성 실패", str(e1.exception))
        self.assertLess(second, 1.0, f"두 번째 요청 {second:.2f}s — 다시 생성했다")
        self.assertLess(first, 120.0 + 60.0, f"첫 실패 {first:.1f}s")
        TP.GEN_CALLS.remove("failfast-probe")   # 생성 횟수 판정(zz_GenCount)은 실제 생성만


if __name__ == "__main__":
    unittest.main()
