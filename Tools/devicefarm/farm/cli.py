"""farm 명령 해석과 실행 (specs/000 FR-80·FR-81).

각 명령의 실제 동작은 이후 태스크에서 `handlers`에 연결한다. 연결되지 않은 명령은 실행기 오류로 끝난다.
"""
import argparse
import sys
import time

from . import cleanup
from .errors import (
    EXIT_OK,
    EXIT_RUNNER_ERROR,
    EXIT_USAGE,
    EXIT_VERIFY_FAILED,
    RunnerError,
    VerificationFailed,
)

SELF_TEST_CASES = [
    "logic-fail",
    "compile-error",
    "stability",
    "diff",
    "clip",
    "black",
    "perf",
    "determinism",
    "logs",
    "crash",
    "all",
]


def _default_handlers():
    from . import art, cleanup, commands, selftest

    return {
        "logic": lambda a: commands.cmd_logic(a, a._argv),
        "shot": lambda a: commands.cmd_shot(a, a._argv),
        "build": lambda a: commands.cmd_build(a, a._argv),
        "approve-perf": lambda a: commands.cmd_approve_perf(a, a._argv),
        "bench": lambda a: commands.cmd_bench(a, a._argv),
        "verify": lambda a: __import__("farm.verify", fromlist=["cmd_verify"]).cmd_verify(a, a._argv),
        "art": lambda a: art.cmd_art(a, a._argv),
        "self-test": lambda a: selftest.main(a.case, a._argv),
        "clean": cleanup.cmd_clean,
    }


# 명령 이름 → 처리 함수(args) -> None 또는 "deferred"(보류 AC 남음). 실패는 예외로 알린다. None이면 실제 처리 함수를 쓴다.
HANDLERS = None

# 자동 정리 함수 () -> None (specs/089). None이면 실제 처리 함수(HANDLERS·handlers 미지정)일 때만 cleanup.auto_clean을 쓴다 — 가짜 handler 테스트가 실제 .farm을 지우지 않게.
AUTO_CLEAN = None
# specs/093: 잠자기 방지·시간 기록 훅 (테스트가 바꾼다). None이면 실제 실행에서만 켠다
AWAKE = None
TIMING = None
LONG_COMMANDS = ("logic", "shot", "bench", "art", "verify")


def _add_target_options(p):
    p.add_argument("--spec", help="스펙 번호 (예: 012). 해당 스펙의 테스트·시나리오만")
    p.add_argument("--scenario", help="E2E 시나리오 id (예: 000-sample-cards)")
    p.add_argument(
        "--profile",
        action="append",
        help="이 프로필만 실행 (여러 번 지정 가능)",
    )


def _positive_int(v):
    n = int(v)
    if n < 1:
        raise argparse.ArgumentTypeError("1 이상이어야 한다")
    return n


def _add_no_clean(p):
    p.add_argument("--no-clean", action="store_true", help="끝난 뒤 오래된 실행 결과·groom 캐시 자동 정리를 하지 않는다 (specs/089)")
    return p


def build_parser():
    p = argparse.ArgumentParser(prog="farm", description="Road To PRO 디바이스팜")
    sub = p.add_subparsers(dest="command", required=True, metavar="<명령>")

    lg = _add_no_clean(sub.add_parser("logic", help="로직 테스트만 (EditMode)"))
    _add_target_options(lg)
    lg.add_argument("--filter", help="테스트 이름 필터 (Unity -testFilter, 세미콜론 구분)")
    lg.add_argument("--category", default="!Slow", help="테스트 카테고리 (기본 !Slow)")
    lg.add_argument("--scope", help="테스트 범위: auto(main 이후 바뀐 파일의 의존 범위, 권장) · core · match · presentation · verification · all (쉼표 구분, 2026-11-12)")
    lg.add_argument("--skip-bench", metavar="사유", help="IL2CPP 벤치를 생략한다 (시뮬 틱 경로 변경 없음 등). 사유가 AC 증거에 남는다 (2026-11-12)")
    lg.add_argument("--png", action="store_true", help="로직 리포트 PNG도 만든다 (기본 끔, 2026-11-12)")
    # 프로필 매트릭스(smoke·full)·기준 이미지 비교는 2026-11-11 폐지 (2026-11-11 사용자 결정). 장면 스크린샷 1프로필 + 육안 승인
    _add_target_options(_add_no_clean(sub.add_parser("shot", help="E2E 장면 스크린샷 (기본 mac-m1-1600p 1프로필, 기준 비교 없음 — 육안 승인)")))

    b = sub.add_parser("build", help="검증용 플레이어 빌드 (캐시 적중 시 건너뜀)")
    b.add_argument("--force", action="store_true", help="캐시를 무시하고 다시 빌드")

    ap = sub.add_parser("approve-perf", help="이번 성능 측정을 기준 측정으로 채택")
    _add_target_options(ap)
    ap.add_argument("--bench", action="store_true", help="최근 시뮬 벤치(farm.py bench) 측정을 기준으로")

    bn = _add_no_clean(sub.add_parser("bench", help="시뮬 벤치 (스크립팅 백엔드별 릴리스 플레이어, specs/006)"))
    bn.add_argument("--spec", required=True, help="스펙 번호 (Data/perf의 il2cpp 예산)")
    bn.add_argument("--backend", choices=["il2cpp", "mono"], default="il2cpp", help="판정은 il2cpp만 (D17)")
    bn.add_argument("--force-build", action="store_true", help="캐시를 무시하고 다시 빌드")

    ar = _add_no_clean(sub.add_parser("art", help="Blender 생성 스크립트 테스트 (specs/043·044)"))
    ar.add_argument("--spec", help="스펙 번호 (증거 폴더)")

    vf = _add_no_clean(sub.add_parser("verify", help="스펙 마지막 검증 한 번에 — 바뀐 파일로 logic·bench·art·shot 중 필요한 것만 각 1회 (specs/093)"))
    vf.add_argument("--spec", required=True, help="스펙 번호")

    tm = sub.add_parser("timing", help="최근 farm 실행 시간 · 예산 초과 표 (specs/093)")
    tm.add_argument("--last", type=_positive_int, default=20, help="보여 줄 최근 실행 수 (기본 20)")

    cl = sub.add_parser("clean", help="오래된 실행 결과(.farm/runs)·groom 캐시 정리 (specs/089)")
    cl.add_argument("--dry-run", action="store_true", help="지울 목록과 합계 크기만 보여 주고 지우지 않는다")
    cl.add_argument("--keep", type=_positive_int, default=cleanup.KEEP_RUNS, help=f"남길 최근 실행 수 (기본 {cleanup.KEEP_RUNS})")
    cl.add_argument("--cache-days", type=_positive_int, default=cleanup.GROOM_MAX_AGE_DAYS, help=f"이 일수 동안 안 쓴 groom 캐시를 지운다 (기본 {cleanup.GROOM_MAX_AGE_DAYS})")

    st = sub.add_parser("self-test", help="하네스 셀프테스트")
    st.add_argument("case", choices=SELF_TEST_CASES)
    return p


def main(argv=None, handlers=None):
    raw = list(sys.argv[1:] if argv is None else argv)
    try:
        args = build_parser().parse_args(raw)
    except SystemExit as e:
        return EXIT_OK if e.code == 0 else EXIT_USAGE
    args._argv = raw
    real = handlers is None and HANDLERS is None
    if handlers is None:
        handlers = HANDLERS if HANDLERS is not None else _default_handlers()
    cleaner = AUTO_CLEAN if AUTO_CLEAN is not None else (cleanup.auto_clean if real else None)
    if args.command == "timing":
        from . import timing
        print(timing.table(last=args.last))
        return EXIT_OK
    long_run = args.command in LONG_COMMANDS
    if long_run:
        waker = AWAKE if AWAKE is not None else (_awake if real else None)
        if waker is not None:
            waker()
    t0 = time.time()
    code = EXIT_RUNNER_ERROR
    try:
        code = _dispatch(args, handlers)
        return code
    finally:
        recorder = TIMING if TIMING is not None else (_record_timing if real else None)
        if long_run and recorder is not None:
            try:
                recorder(args.command, _timing_scope(args), time.time() - t0, code == EXIT_OK, getattr(args, "spec", None))
            except Exception as e:  # noqa: BLE001
                print(f"[farm] 시간 기록 경고: {e}", file=sys.stderr)
        # 통과·실패·예외 무관하게 끝난 뒤 정리하고, 정리 오류는 종료 코드를 바꾸지 않는다 (specs/089 FR-01·FR-09)
        if cleaner is not None and args.command in cleanup.AUTO_COMMANDS and not getattr(args, "no_clean", False):
            try:
                cleaner()
            except Exception as e:  # noqa: BLE001
                print(f"[farm] 정리 경고: {e}", file=sys.stderr)


def _awake():
    from . import awake
    awake.start()


def _record_timing(kind, scope, seconds, ok, spec):
    from . import timing
    timing.record(kind, scope, seconds, ok, spec)


def _timing_scope(args):
    """logic 시간 예산 키용 범위: --filter면 filter, auto면 바뀐 파일로 계산한 범위."""
    if args.command != "logic":
        return None
    if getattr(args, "filter", None):
        return "filter"
    scope = getattr(args, "scope", None) or "all"
    if scope.strip() == "auto":
        from . import logic
        try:
            scope = logic.auto_scope(logic.changed_since()) or "all"
        except Exception:  # noqa: BLE001
            scope = "all"
    return scope


def _dispatch(args, handlers):
    handler = handlers.get(args.command)
    try:
        if handler is None:
            raise RunnerError(f"'{args.command}' 명령은 아직 구현되지 않았다")
        result = handler(args)
    except RunnerError as e:
        print(f"[farm] 실행기 오류: {e}", file=sys.stderr)
        return EXIT_RUNNER_ERROR
    except VerificationFailed as e:
        print(f"[farm] 검증 실패: {e}", file=sys.stderr)
        return EXIT_VERIFY_FAILED
    # 보류 AC가 남은 검증은 실행은 성공(종료 0)이지만 통과가 아니다 (specs/004 T19a)
    print("[farm] 보류 — 나머지는 통과, 완료 판정 아님" if result == "deferred" else "[farm] 통과")
    return EXIT_OK
