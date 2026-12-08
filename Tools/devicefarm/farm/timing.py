"""farm 실행 시간 예산 · 기록 (specs/093 FR-11).

실행이 끝나면 `.farm/timing-history.jsonl`에 한 줄을 남기고, `Tools/devicefarm/time-budgets.json` 예산을 넘으면 경고한다.
`farm.py timing`으로 최근 실행 표를 본다 — 다시 느려지면 바로 보이게.
"""
import json
import os
import sys
import time

from . import paths

BUDGETS = os.path.join(paths.REPO, "Tools", "devicefarm", "time-budgets.json")
HISTORY = os.path.join(paths.REPO, ".farm", "timing-history.jsonl")
# 범위가 여럿이면 가장 무거운 범위의 예산을 쓴다
_SCOPE_ORDER = ("all", "match", "presentation", "verification", "core")


def load_budgets(path=None):
    with open(path or BUDGETS, encoding="utf-8") as f:
        return json.load(f)["minutes"]


def key(kind, scope):
    if kind != "logic":
        return kind
    names = [n.strip() for n in (scope or "all").split(",") if n.strip()]
    for n in _SCOPE_ORDER:
        if n in names:
            return "logic:" + n
    return "logic:" + (names[0] if names else "all")


def record(kind, scope, seconds, ok, spec, history=None, budgets_path=None):
    k = key(kind, scope)
    try:
        budget = load_budgets(budgets_path).get(k)
    except (OSError, ValueError, KeyError) as e:
        print(f"[farm] 시간 예산 파일 경고: {e}", file=sys.stderr)
        budget = None
    over = budget is not None and seconds > budget * 60
    rec = {"time": time.strftime("%Y-%m-%d %H:%M:%S"), "kind": kind, "scope": scope, "key": k, "spec": spec,
           "seconds": round(seconds, 1), "budget_min": budget, "over": over, "ok": ok}
    path = history or HISTORY
    try:
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "a", encoding="utf-8") as f:
            f.write(json.dumps(rec, ensure_ascii=False) + "\n")
    except OSError as e:
        print(f"[farm] 시간 기록 경고: {e}", file=sys.stderr)
    if over:
        print(f"[farm] ⚠ 시간 예산 초과: {k} {seconds / 60:.1f}분 > {budget}분 — `farm.py timing`으로 추이 확인", file=sys.stderr)
    return rec


def table(history=None, last=20):
    path = history or HISTORY
    if not os.path.exists(path):
        return "(기록 없음)"
    with open(path, encoding="utf-8") as f:
        rows = [json.loads(x) for x in f if x.strip()][-last:]
    out = [f"{'시각':19s}  {'종류':20s} {'스펙':5s} {'시간':>8s} {'예산':>6s}  결과"]
    for r in rows:
        b = f"{r['budget_min']}분" if r.get("budget_min") is not None else "-"
        mark = "⚠ 초과" if r.get("over") else ("통과" if r.get("ok") else "실패")
        out.append(f"{r['time']:19s}  {r['key']:20s} {str(r.get('spec') or '-'):5s} {r['seconds'] / 60:7.1f}분 {b:>6s}  {mark}")
    return "\n".join(out)
