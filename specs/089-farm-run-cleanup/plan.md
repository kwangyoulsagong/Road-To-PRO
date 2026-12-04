# 089 — farm 실행 결과 · 캐시 자동 정리 · 플랜

상태: 승인됨 (2026-12-04)
스펙: ./spec.md

## 접근
정리 로직은 새 모듈 `farm/cleanup.py` 한 곳에 순수 함수로 둔다 (경로·보존 값·현재 시각을 인자로 받아 임시 폴더로 테스트 가능). 자동 정리는 각 명령 처리 함수 안이 아니라 `cli.main`에서 처리 함수가 끝난 뒤(통과·실패·예외 모두) 한 번 부른다 — logic·shot·bench·art 네 곳을 각각 고치지 않고, 종료 코드 결정과 분리해 FR-09를 한 자리에서 지킨다. 실행 폴더는 이름의 시각(`YYYYMMDD-HHMMSS`)으로 정렬해 최근 N개를 남긴다 (폴더 mtime은 복사·열람으로 바뀔 수 있어 쓰지 않는다). groom 캐시는 파일 mtime을 "마지막 사용"으로 보고, `bake.py`가 캐시 적중 때 mtime을 갱신하게 한 줄 고친다 (FR-05). 대안으로 크기 상한(예: 10GB)도 봤지만 스펙이 개수·일수 기준이라 따르지 않는다.

## 모듈 · 파일
| 모듈 | 파일 | 역할 |
|---|---|---|
| devicefarm | `Tools/devicefarm/farm/cleanup.py` (새) | `plan_runs(runs_dir, keep, protect)`, `plan_groom(cache_dir, max_age_days, now)` → 지울 목록 · `apply(targets, roots, dry_run)` → 지운 수·바이트·실패 경고 · `protected_runs()` · `auto_clean()` · `format_summary()` |
| devicefarm | `Tools/devicefarm/farm/paths.py` | `GROOM_CACHE_DIR = .farm/cache/groom` 추가 |
| devicefarm | `Tools/devicefarm/farm/cli.py` | logic·shot·bench·art에 `--no-clean`, 새 `clean` 명령(`--dry-run`, `--keep N`, `--cache-days D`), `main`에서 처리 함수 뒤 자동 정리 호출 |
| Blender | `Art/Blender/scripts/player/groom/bake.py` | `_summary` 캐시 적중 시 `os.utime(path)` 한 줄 (출력 형상 무관) |
| 테스트 | `Tools/devicefarm/tests/test_cleanup.py` (새) | AC-01~08 |

Unity 코드·asmdef 변경 없음 → `.claude/rules/10-csharp.md` 의존 방향 해당 없음.

## 데이터 · 스키마
- 기본값 상수 (`cleanup.py`): `KEEP_RUNS = 10` `[제안]`(스펙 FR-02), `GROOM_MAX_AGE_DAYS = 14` `[제안]`(FR-05).
- 실행 폴더 이름 정규식: `^\d{8}-\d{6}-[A-Za-z0-9_-]+$` (`commands.new_run_dir` 형식: `<시각>-<kind>`, kind 예: `logic`, `shot`, `full`, `art`, `bench-il2cpp`).
- 보호 목록: `.farm/runs/latest.json`의 `runDir`. `latest-logic.json`·`latest-bench.json`은 실행 폴더 경로를 담지 않는다(측정값만) — 읽되 경로 키가 없으면 보호할 것 없음.
- 대상 groom 항목: `GROOM_CACHE_DIR` 바로 아래 `*.npz` 파일만.
- 새 저장 파일·스키마 없음.

## 결정론 · 성능
- 결정론: 해당 없음 (시뮬 코어 무관). 테스트는 `now`를 주입해 시각 의존을 없앤다.
- 성능: 폴더 수백 개 `os.scandir` + `shutil.rmtree`. 크기 합계는 지우기 전에 `os.walk`로 잰다 — 실행 폴더 400개(38GB)에서도 수 초 수준 예상, 테스트에서 소요 시간만 출력(스펙 성능 예산 `[미정]`).

## 테스트 전략
| AC | 테스트 | 종류 | 프로필 |
|---|---|---|---|
| AC-01 | `test_cleanup.RunsTests.test_keeps_newest_n` (N+5개 → 최근 N개) | 로직 | — |
| AC-02 | `RunsTests.test_latest_run_protected` (latest.json이 가리키는 가장 오래된 폴더 남음) | 로직 | — |
| AC-03 | `RunsTests.test_ignores_non_run_entries` (`latest.json`, `notes/`, `20261301-x` 같은 어긋난 이름 남음) | 로직 | — |
| AC-04 | `GroomTests.test_age_cutoff` (mtime 15일 전 삭제, 13일 전 유지, `.npz` 아닌 파일 유지) | 로직 | — |
| AC-05 | `CliTests.test_clean_dry_run` (`main(["clean","--dry-run"])` 뒤 파일 그대로, 출력에 목록·합계) | 로직 | — |
| AC-06 | `CliTests.test_no_clean_flag` (가짜 handler + `--no-clean` → 정리 함수 호출 안 됨) / `test_auto_clean_runs` (기본은 호출) | 로직 | — |
| AC-07 | `CliTests.test_clean_failure_keeps_exit_code` (정리 함수가 예외·삭제 실패 → 통과 0·검증 실패 코드 그대로) | 로직 | — |
| AC-08 | `SafetyTests.test_symlink_outside_root` (runs 안 실행 이름 심볼릭 링크 → 대상 밖 폴더 남음, 링크만 처리) · `test_rejects_target_outside_roots` | 로직 | — |

실행: `python3 -m unittest discover -s Tools/devicefarm/tests` (기존 farm 테스트 포함, 회귀 확인). Unity EditMode·shot·bench는 해당 없음. `farm.py art`: `bake.py` 변경이 캐시 적중 시 mtime 갱신 한 줄이라 생성 결과가 같다 — 규칙상 "Blender 스크립트 변경"이므로 실행 여부는 아래 위험 · 미정 참고.

## 버그 방지
- 보호 목록 경로 비교는 `os.path.realpath`로 정규화 (상대·후행 슬래시 차이).
- `latest.json`이 없거나 깨진 JSON이면 보호 없음으로 진행하되 예외로 멈추지 않는다.
- N보다 적게 있으면 아무것도 안 지움, `--keep 0`은 거부(사용 오류) — 방금 실행한 결과까지 지우는 실수 방지.
- 심볼릭 링크는 따라가지 않는다: 링크 자체만 `os.unlink`, `rmtree`는 실제 폴더에만. 삭제 직전 `realpath`가 대상 루트 안인지 재확인.
- 삭제 중 일부 실패(권한·사용 중) → 해당 항목 경고, 나머지 계속, 합계는 실제 지운 것만.
- 같은 초 이름 충돌 없음(`new_run_dir`가 `exist_ok`로 같은 폴더 재사용) — 정렬 안정성만 확인.
- 자동 정리는 `self-test`·`build`·`approve-perf`·`clean` 자신에는 붙이지 않는다 (스펙 FR-01 대상 4개만).

## 위험 · 미정
- `farm.py art` 실행 여부: 규칙(05-sdd "Blender 스크립트를 바꿨을 때만")에 걸리지만 변경이 출력과 무관하다. 제안: 생략하고 증거에 사유 기록. 원하면 스펙 끝에 1회(≈ 7분).
- 동시에 farm을 두 개 돌리는 경우: 다른 실행이 진행 중인 폴더는 가장 최근이라 N개 안에 든다. N개 넘게 동시에 돌 일은 없다고 본다 (`farm.lock`도 있음).
- 2026-12-04 수동 정리 때 `.farm/runs/latest.json`도 함께 지워져 `approve-perf`(shot 기준)는 다음 shot 전까지 "최근 실행 기록이 없다"로 끝난다 — 이번 스펙 범위 밖, shot 1회로 복구.
