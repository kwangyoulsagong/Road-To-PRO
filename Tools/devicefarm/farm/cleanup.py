"""farm 실행 결과 · groom 캐시 자동 정리 (specs/089).

- `.farm/runs/<YYYYMMDD-HHMMSS>-<종류>/`: 이름 시각 기준 최근 KEEP_RUNS개 + latest.json이 가리키는 실행만 남긴다.
- `.farm/cache/groom/*.npz`: 마지막 사용(mtime, bake.py가 적중 때 갱신)이 GROOM_MAX_AGE_DAYS일보다 오래되면 지운다.
- 증거(specs/*/evidence)는 실행 폴더에서 복사돼 있으므로 건드리지 않는다. 대상 루트 바로 아래 항목만 지운다.
"""
import json
import os
import re
import shutil
import sys
import time
from dataclasses import dataclass, field

from . import paths, preflight

KEEP_RUNS = 10  # [제안] specs/089 FR-02
GROOM_MAX_AGE_DAYS = 14  # [제안] specs/089 FR-05
AUTO_COMMANDS = ("logic", "shot", "bench", "art")  # FR-01

RUN_NAME = re.compile(r"^\d{8}-\d{6}-[A-Za-z0-9_-]+$")
_DAY = 86400


@dataclass
class Result:
    removed: int = 0
    bytes: int = 0
    items: list = field(default_factory=list)
    warnings: list = field(default_factory=list)


def protected_runs(runs_dir):
    """latest.json의 runDir (approve-perf가 읽는 최근 실행). 없거나 깨졌으면 빈 집합."""
    try:
        with open(os.path.join(runs_dir, "latest.json"), encoding="utf-8") as f:
            run_dir = json.load(f).get("runDir")
    except (OSError, ValueError, AttributeError):
        return set()
    return {os.path.realpath(run_dir)} if isinstance(run_dir, str) and run_dir else set()


def plan_runs(runs_dir, keep=KEEP_RUNS, protect=()):
    """지울 실행 폴더 목록 (오래된 것부터)."""
    if not os.path.isdir(runs_dir):
        return []
    runs = sorted(e.path for e in os.scandir(runs_dir) if RUN_NAME.match(e.name) and e.is_dir())
    old = runs[:-keep] if keep > 0 else runs
    protect = {os.path.realpath(p) for p in protect}
    return [p for p in old if os.path.realpath(p) not in protect]


def plan_groom(cache_dir, max_age_days=GROOM_MAX_AGE_DAYS, now=None):
    """마지막 사용이 max_age_days일보다 오래된 groom 캐시 항목 (오래된 것부터)."""
    if not os.path.isdir(cache_dir):
        return []
    cutoff = (time.time() if now is None else now) - max_age_days * _DAY
    old = []
    for e in os.scandir(cache_dir):
        if e.name.endswith(".npz") and e.is_file(follow_symlinks=False):
            m = e.stat(follow_symlinks=False).st_mtime
            if m < cutoff:
                old.append((m, e.path))
    return [p for _, p in sorted(old)]


def _size(path):
    if os.path.islink(path) or not os.path.isdir(path):
        return os.lstat(path).st_size
    total = 0
    for root, _dirs, files in os.walk(path):
        for name in files:
            try:
                total += os.lstat(os.path.join(root, name)).st_size
            except OSError:
                pass
    return total


def apply(targets, roots, dry_run=False):
    """targets를 지운다. 각 항목은 roots 중 하나의 바로 아래여야 한다 (밖이면 경고만). 심볼릭 링크는 링크만 지운다."""
    real_roots = {os.path.realpath(r) for r in roots}
    res = Result()
    for t in targets:
        t = os.path.abspath(t)
        if os.path.realpath(os.path.dirname(t)) not in real_roots:
            res.warnings.append(f"정리 대상 밖이라 건너뜀: {t}")
            continue
        try:
            size = _size(t)
            if not dry_run:
                if os.path.islink(t) or not os.path.isdir(t):
                    os.unlink(t)
                else:
                    shutil.rmtree(t)
        except OSError as e:
            res.warnings.append(f"지우지 못함: {t} ({e})")
            continue
        res.removed += 1
        res.bytes += size
        res.items.append(t)
    return res


def other_run_active(lock_file=None):
    """다른 살아 있는 프로세스가 farm.lock을 잡고 있나 (T07). 자동 정리는 잠금 밖에서 돌기 때문에 진행 중인 실행을 건드리지 않게 한다."""
    try:
        with open(lock_file or paths.LOCK_FILE) as f:
            pid = int((f.read().split() or ["0"])[0])
    except (OSError, ValueError):
        return False
    return bool(pid) and pid != os.getpid() and preflight._pid_alive(pid)


def run(keep=KEEP_RUNS, cache_days=GROOM_MAX_AGE_DAYS, dry_run=False, now=None):
    runs_dir, cache_dir = paths.RUNS_DIR, paths.GROOM_CACHE_DIR
    if other_run_active():
        r = Result(warnings=["다른 검증이 실행 중이라 실행 기록 정리를 건너뜀 (farm.lock)"])
    else:
        r = apply(plan_runs(runs_dir, keep, protected_runs(runs_dir)), [runs_dir], dry_run)
    g = apply(plan_groom(cache_dir, cache_days, now), [cache_dir], dry_run)
    return r, g


def human(n):
    for unit in ("B", "KB", "MB", "GB"):
        if n < 1024 or unit == "GB":
            return f"{n:.0f} {unit}" if unit == "B" else f"{n:.1f} {unit}"
        n /= 1024


def summary(r, g, dry_run=False):
    head = "[farm] 정리 미리보기 (지우지 않음)" if dry_run else "[farm] 정리"
    return f"{head}: 실행 {r.removed}개 · groom 캐시 {g.removed}개 · {human(r.bytes + g.bytes)}"


def _warn(msgs):
    for m in msgs:
        print(f"[farm] 정리 경고: {m}", file=sys.stderr)


def auto_clean():
    """farm 명령 뒤 자동 정리 (FR-01·FR-08). 어떤 오류도 밖으로 내지 않는다 (FR-09)."""
    try:
        r, g = run()
    except Exception as e:  # noqa: BLE001 — 정리 실패가 검증 판정을 바꾸면 안 된다
        _warn([str(e)])
        return
    _warn(r.warnings + g.warnings)
    if r.removed or g.removed:
        print(summary(r, g))


def cmd_clean(args):
    """`farm.py clean` (FR-06)."""
    r, g = run(keep=args.keep, cache_days=args.cache_days, dry_run=args.dry_run)
    for p in r.items + g.items:
        print(("  지울 항목: " if args.dry_run else "  지움: ") + os.path.relpath(p, paths.REPO))
    _warn(r.warnings + g.warnings)
    print(summary(r, g, args.dry_run))
