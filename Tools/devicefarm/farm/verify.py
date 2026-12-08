"""스펙 마지막 검증 한 번에 (specs/093 FR-12). `farm.py verify --spec NNN`.

main 이후 바뀐 파일로 필요한 단계만 골라(05-sdd "검증 범위" 표) 순서대로 각 1회 돌린다:
logic(--scope auto) → bench(틱 경로·튜닝 변경 + 스펙 IL2CPP 예산 있음) → art(Art/Blender 변경) → shot(스펙 E2E 시나리오, 화면 코드 변경).
farm 도구만 바뀌면 farm 셀프 테스트. 앞 단계가 실패하면 뒤 단계를 돌리지 않는다. 시작 전에 예상 시간(시간 예산 합)을 출력한다.
각 단계는 별도 farm 프로세스로 돌려 단계마다 시간 기록·정리가 그대로 일어난다.
"""
import glob
import os
import subprocess
import sys

from . import logic, paths, timing

TICK_PATH = ("Assets/_Project/MatchEngine/", "Assets/_Project/Core/", "Data/tuning/")
SCREEN = ("Assets/_Project/Presentation/", "Assets/_Project/UI/", "Assets/_Project/Verification/", "Assets/_Project/MatchEngine/",
          "Assets/_Project/Core/", "Data/e2e/", "Data/tuning/")
ART = ("Art/Blender/",)
FARM = ("Tools/devicefarm/",)
ORDER = ("logic", "bench", "art", "shot", "farm-selftest")


def plan(changed, spec, scenarios, has_bench):
    """바뀐 경로 → [(단계, 인자 dict)]. 문서·증거만 바뀌면 []."""
    code = [p for p in changed if not p.startswith(logic.DOC_ONLY_PREFIXES)]
    steps = []
    scope = logic.auto_scope(code)
    if scope:
        steps.append(("logic", {"scope": "auto"}))
    if has_bench and any(p.startswith(TICK_PATH) for p in code):
        steps.append(("bench", {}))
    if any(p.startswith(ART) for p in code):
        steps.append(("art", {}))
    if scenarios and any(p.startswith(SCREEN) for p in code):
        steps += [("shot", {"scenario": s}) for s in scenarios]
    if any(p.startswith(FARM) for p in code):
        steps.append(("farm-selftest", {}))
    steps.sort(key=lambda s: ORDER.index(s[0]))
    return steps


def _estimate(steps, budgets):
    total = 0
    for kind, _ in steps:
        key = "logic:all" if kind == "logic" else kind
        total += budgets.get(key, 0) if kind != "logic" else budgets.get("logic:match", budgets.get(key, 0))
    return total


def run(steps, runner, budgets=None):
    if not steps:
        print("[farm] verify: 검증할 코드 변경 없음 (문서·증거만 바뀜) — 돌릴 단계 없음")
        return 0
    b = budgets if budgets is not None else timing.load_budgets()
    names = ", ".join(k + (f"({a['scenario']})" if a.get("scenario") else "") for k, a in steps)
    print(f"[farm] verify 예상 ≈ {_estimate(steps, b)}분 (시간 예산 합) — {names}", flush=True)
    for step in steps:
        print(f"[farm] verify ▶ {step[0]}" + (f" {step[1]['scenario']}" if step[1].get("scenario") else ""), flush=True)
        code = runner(step)
        if code != 0:
            print(f"[farm] verify: {step[0]} 실패(종료 {code}) — 뒤 단계를 돌리지 않는다", file=sys.stderr)
            return code
    return 0


def _spec_scenarios(spec):
    out = []
    for p in sorted(glob.glob(os.path.join(paths.REPO, "Data", "e2e", f"{spec}-*.json"))):
        out.append(os.path.splitext(os.path.basename(p))[0])
    return out


def _has_bench(spec):
    return bool(glob.glob(os.path.join(paths.REPO, "Data", "perf", f"{spec}-*.json")))


def _subprocess_runner(spec, extra, steps=()):
    farm_py = os.path.join(paths.REPO, "Tools", "devicefarm", "farm.py")
    last = steps[-1] if steps else None

    def runner(step):
        kind, a = step
        # 마지막 단계가 아니면 증거 없는 AC(뒤 단계가 채움)로 멈추지 않게 (실패한 AC는 그대로 멈춘다)
        env = dict(os.environ)
        if step is not last:
            env["FARM_VERIFY_PARTIAL"] = "1"
        else:
            env.pop("FARM_VERIFY_PARTIAL", None)
        if kind == "farm-selftest":
            cmd = [sys.executable, "-m", "unittest", "discover", "-s", "tests"]
            return subprocess.call(cmd, cwd=os.path.join(paths.REPO, "Tools", "devicefarm"), env=env)
        cmd = [sys.executable, farm_py, kind, "--spec", spec]
        if kind == "logic":
            cmd += ["--scope", a["scope"]]
        if kind == "shot":
            cmd += ["--scenario", a["scenario"]]
        return subprocess.call(cmd + list(extra), cwd=paths.REPO, env=env)
    return runner


def cmd_verify(args, argv):
    from .errors import VerificationFailed
    steps = plan(logic.changed_since(), args.spec, _spec_scenarios(args.spec), _has_bench(args.spec))
    code = run(steps, _subprocess_runner(args.spec, ["--no-clean"] if getattr(args, "no_clean", False) else [], steps))
    if code != 0:
        raise VerificationFailed(f"verify 단계 실패 (종료 {code})")
    return None
