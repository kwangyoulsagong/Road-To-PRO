# 093 — 검증 시간 줄이기 · 태스크

상태: 승인됨 (2026-12-08 사용자 "네")
플랜: ./plan.md

규칙: 위에서부터 순서대로. 한 태스크 = 한 커밋 크기. 테스트를 구현보다 먼저.
중간 검증: farm 셀프 테스트는 `python3 -m pytest Tools/devicefarm/tests/<파일>`, Blender 테스트는 해당 파일 하나 또는 생성기 1회, EditMode는 `.claude/scripts/unity-test.sh EditMode <필터>`. 긴 실행(생성기 1회 ≈ 13분, art 전체, EditMode match 범위)은 백그라운드 + `caffeinate`, 예상 시간을 먼저 알린다.

경로 접두: `BT/` = `Art/Blender/tests/`, `BS/` = `Art/Blender/scripts/`, `FM/` = `Tools/devicefarm/farm/`, `FT/` = `Tools/devicefarm/tests/`, `TE/` = `Assets/_Project/Tests/EditMode/`

## A. 기준값
- [x] T01 기준 측정 기록 — 파일: `specs/093-faster-verification/evidence/timing.json`(091 실측: art 65분·생성 5회·생성 759 s 단계표(플랜), EditMode 815 s·클래스 상위 20 — `.farm/runs/20261207-125909-logic/logic.html`), `evidence/gen-hash-before.json`(지금 main 생성기로 default 1회 생성한 출력 파일별 sha256 — 미리보기 포함) — 검증: 파일 존재·JSON 파싱, 생성 1회(≈ 13분, 백그라운드) (AC-06·07) — 결과: 생성은 새로 돌리지 않음 — 플랜 진단 때 main 코드로 같은 인자 2회 생성한 출력(36파일)이 바이트 동일해 그 해시를 기준으로 씀(13분 절약). timing.json before = art 정상 65분·생성 5회·생성 709~759 s·단계표, 사고(재생성 3 h 47 m·잠자기 13 h 9 m), EditMode 822.7 s 상위 20, 빌드 11~87 s

## B. 잠자기 방지 · farm 시간 (FR-06·11)
- [x] T02 [테스트] 잠자기 방지·시간 예산 — 파일: `FT/test_awake.py`(가짜 caffeinate 실행 파일로: macOS면 `-dis -w <pid>` 인자로 한 번 뜸, 비 macOS·caffeinate 없음이면 no-op), `FT/test_timing.py`(예산 JSON 읽기, 초과 시 경고 줄·결과 맨 위, `.farm/timing-history.jsonl` 한 줄 추가, `farm.py timing` 표) — 검증: 두 파일 실행 — 실패가 기대값 (AC-05) — 결과: 모듈 없음 import 실패 확인(pytest 없음 → unittest)
- [x] T03 구현 — 파일: `FM/awake.py`(새), `FM/timing.py`(새), `FM/cli.py`(main 시작 때 awake, 실행 끝에 timing 기록·경고, `timing` 하위 명령), `Data/e2e/time-budgets.json`(새: logic match 20분·presentation 10분·art 30분·생성 1회 8분·shot 3분·bench 5분 [제안] — farm 시나리오 로더가 읽지 않는 이름인지 확인) — 검증: T02 두 파일 + `FT` 전체(기존 셀프 테스트 회귀) (AC-05, FR-06·11) — 결과: 14/14, `FT` 전체 289/289(`Tools/devicefarm`에서 `python3 -m unittest discover -s tests` — 레포 루트에서 돌리면 `test_art`가 이전부터 import 실패). 플랜과 달라진 점: 예산 파일은 `Tools/devicefarm/time-budgets.json`(Data/e2e 바로 아래 JSON은 farm이 시나리오로 읽음), verify 예산 60분 추가

## C. 선수 생성기 (FR-09·10)
- [x] T04 [테스트] 단계 로그·검사 생략 — 파일: `BT/test_player.py`(`GenStageLog`: default 생성 로그에 `[player] 단계 <이름> <초> s` 줄 ≥ 8개·`[player] 미리보기 제외 <초> s` 줄, `SkipHeavyChecks`: seed7 생성 요약 penetration·kitMotion `skipped` 표시이고 실패 판정 제외) — 검증: 생성기 없이 파싱 함수만 단위로(로그 문자열 픽스처) — 실패가 기대값 (AC-07) — 결과: `StageLogParse` 통과(헬퍼 `stage_times`·`nopreview_seconds`), 생성 필요한 `GenStageLog`·`SkipHeavyChecks`는 T08 art에서
- [x] T05 단계 로그 · `--skip-heavy-checks` — 파일: `BS/gen_player.py`(단계 시간 줄, 미리보기 제외 시간 줄, `--skip-heavy-checks` 인자) — 검증: T04 + 생성기 1회(≈ 13분): 로그 단계 줄 확인, 출력 해시 = `gen-hash-before.json`(로그·요약 시간 값 제외 — 시간은 출력 파일에 안 들어가는지 확인) (AC-07, FR-09) — 결과: T06과 한 번에 생성(첫 시도는 단계 변수 `st`가 헤어 루프 변수와 겹쳐 실패 → `stage`로 고침). 단계 줄 12개 + 미리보기 제외 347.6 s, 출력 36파일 해시 기준과 같음
- [x] T06 K1 피부 BVH 재사용 · K2 포즈 스키닝 캐시 — 파일: `BS/player/checks.py`(`kit_motion`: 피부·오프셋 0 기준은 포즈당 1회, 오프셋마다 보조 뼈 가중치 꼭짓점만 재스키닝 + 피부 면 보조 뼈 가중치 0 단정 / `penetration`·`kit_motion`·`suit.summary` 공용 포즈 캐시, 체형 루프 안에서만 유지) — 검증: 생성기 1회 — 출력 해시 = `gen-hash-before.json`, 요약 관통 수치(penetration·kitMotion) 전후 같음, 생성 1회 ≤ 450 s. 3회 시도 안에 안 되면 단계 분포와 함께 보고 (AC-07·08, FR-10) — 결과: 생성 1회 759 → **382 s**(미리보기 제외 712 → 348 s), 출력 36파일 바이트 동일. penetration 205.7 → 88.2 · kitMotion 309.5 → 64.3 · suit 31.9 → 20.4 s. 플랜과 달라진 점: K2(포즈 캐시, 메모리 ≈ 0.9 GB)는 빼고 대신 `_bvh` 꼭짓점 변환을 `tolist`로·면 목록 변환 캐시(같은 값 → 같은 BVH). K1은 보조 뼈 가중치 행만 같은 뼈 순서로 재스키닝

## D. art 테스트 (FR-01~03)
- [x] T07 [테스트] 생성 횟수·실패 즉시 멈춤 — 파일: `BT/test_player.py`(`GEN_CALLS` 카운터, `zz_GenCount_AtMost3`(마지막 실행) ≤ 3), `BT/test_player_failfast.py`(새: MPFB 경로를 없는 곳으로 바꾼 환경에서 `generated("x")` 두 번 → 생성기 호출 1회, 두 번째는 즉시 같은 실패, 경과 ≤ 생성 1회 + 60 s) — 검증: 실패 주입 테스트 1회(MPFB 없음 → 빠르게 끝남) — 실패가 기대값 (AC-01·02) — 결과: `generated()` 실패 캐시와 같이 넣어 바로 통과(첫 실패 종료 4 ≈ 0.6 s, 두 번째 즉시 같은 메시지, 생성 호출 1회). `zz_GenCount`는 실제 생성만 셈(실패 주입 프로브는 뺌)
- [x] T08 생성 3회 · 실패 캐시 — 파일: `BT/test_player.py`(`generated()` 실패 저장, 결정론 검사 하나로(default vs default2 전체 파일 — 088 glb·png 포함 확인), 생성 시간 판정 = default 로그의 미리보기 제외 시간, 시드 비교 = default vs seed7(`--skip-heavy-checks`, 미리보기 제외)의 glb·clips·skin 텍스처, `default-nopreview`·`default-again` 생성 제거 전 한 번 default vs default-nopreview glb·JSON·텍스처 같음 확인) — 검증: T07 + `farm.py art --spec 093`(≈ 25분 목표, 백그라운드·caffeinate) — 테스트 이름 목록 전후 같음(합친 결정론 테스트는 이름 유지 또는 대응 기록) (AC-01·02·06·08, FR-01~03) — 결과: `farm.py art --spec 093` **54/54, 1214.6 s(20.2분)** — 이전 ≈ 65분. 생성 3회(default 388 s · default2 · seed7 검사 생략). 미리보기 제외 353.4 s. 테스트 이름은 그대로(결정론 두 개는 같은 생성 쌍을 씀), 새 테스트 5개(StageLogParse·GenStageLog·SkipHeavyChecks·zz_GenCount·FailFast). 미리보기 유무가 glb·JSON·텍스처를 바꾸지 않음은 091 art 실행 결과(nopreview)와 main 생성(preview) 비교로 확인(layout.json 명령 문자열만 다름). `farm/art.py`에 093 설정 추가. 시간 기록 `.farm/timing-history.jsonl` 첫 줄 남음

## E. EditMode 같은 경기 공유 (FR-04·05)
- [x] T09 측정 — 파일: `TE/Common/SimCensus.cs`(새, 진단 Explicit: 테스트 어셈블리의 키트 `Sim(...)`·`RunToEnd` 호출 지점을 서명별로 세는 방법 — 키트 함수에 서명 기록 훅을 넣고 match 범위 1회 실행) — 검증: 서명별 사용 횟수 × 경기 시간 상위 표를 결과 줄에. 절감 예상이 2분 미만이면 T10·T11을 줄이고 보고 — 결과: 진단(Explicit, 측정 뒤 삭제 — 남기면 테스트 폴더 변경으로 logic 범위가 all이 됨): 튜닝 로드 ≈ 3 ms·경기 생성 ≈ 2 ms·`ActionFixture` 16 ms, **90분 경기 1개 ≈ 6.2 s**(Mono 에디터) → match 범위 822 s ≈ 90분 시뮬 130회분. 같은 서명 중복(정적 분석): 심판 키트 12경기 ↔ 배급 4경기(4회), `ShapeTestKit.Sim()` 기본(결정론 2클래스 a + 온볼, 3회), 기준 경기 기본 옵션(스냅샷·데드볼·결정론, ≈ 4회) → ≈ 11회 × 6.2 s ≈ **1.2분 < 2분**. 파울 16경기·경기 양상 20경기 묶음은 `Slow`/`Explicit`라 평소 실행에 없음. 나머지는 결정론 2회 비교(줄이면 안 됨)
- [x] ~~T10 [테스트] 공유 경기~~ (T09 규칙대로 뺌 — 절감 1.2분 < 2분) — 파일: `TE/Common/SharedMatchesTests.cs`(새: 같은 서명 두 번 요청 → 시뮬 1회, 콜백 옵션은 공유 안 함, 병렬 첫 요청 1회, `Determinism_DetectsCorruptedShared` — 공유본을 일부러 바꾸면 결정론 테스트 실패) — 검증: 클래스 실행 — 실패가 기대값 (AC-03·04)
- [x] ~~T11 공유 적용~~ (T09 규칙대로 뺌) — 파일: `TE/Common/SharedMatches.cs`(새), T09 상위 클래스들(옮긴 클래스 목록은 결과 줄에) — 검증: T10 + EditMode match 범위 전후 같은 커밋 비교(테스트 이름·결과 diff 0) + 시간 (AC-03·04·06, FR-04·05)

## F. 한 번에 검증 (FR-12)
- [x] T12 [테스트] `farm.py verify` — 파일: `FT/test_verify.py`(새: 바뀐 파일 목록 → 단계 선택(MatchEngine → logic match + bench, Art/Blender → art, Presentation → logic presentation + shot, specs·docs만 → 없음), 앞 단계 실패 시 뒤 단계 안 돌림, 예상 시간 출력 — 가짜 실행기) — 검증: 파일 실행 — 실패가 기대값 (FR-12) — 결과: 모듈 없음 실패 확인. farm 도구만 바뀌면 farm 셀프 테스트 단계 추가(플랜보다 넓힘)
- [x] T13 구현 — 파일: `FM/verify.py`(새), `FM/cli.py`(`verify` 명령) — 검증: T12 + `FT` 전체 (FR-12) — 결과: 14/14, `FT` 전체 310/310. 각 단계는 별도 farm 프로세스(단계마다 시간 기록·정리), 예상 시간 = 시간 예산 합(logic은 match 예산)

## G. 마무리
- [x] T14 문서 — 파일: `.claude/rules/05-sdd.md`(검증 범위 표 — `farm.py verify`, art 시간 새 값), `.claude/skills/verify/SKILL.md`(`farm.py verify` 사용), memory `farm-art-long-runs.md`(새 값), `specs/README.md`(093 행), `evidence/timing.json`(전후) — 검증: `spec-lint.py 093` — 결과: 05-sdd 검증 범위(art ≈ 20분, `farm.py verify` 한 번·예산 경고 시 보고), verify 스킬 2단계에 `farm.py verify`, memory `farm-art-long-runs` 새 값, spec AC-03·04에 T09 제외 표시. spec-lint ok. README 행·timing.json after는 T15에서
- [ ] T15 `/verify 093` — 커밋 후 `farm.py verify --spec 093` 1회(= logic `--scope auto`(테스트 공용 코드 변경 범위) + art(Blender 테스트·스크립트 변경)). bench·shot 해당 없음(게임 코드·장면 변경 없음). 시간 예산 경고 0, 리포트 아티팩트 발행 → 증거 커밋 1번, spec·plan·tasks 상태 `완료`
