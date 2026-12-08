# 093 — 검증 시간 줄이기 · 플랜

상태: 완료 (2026-12-08): farm.py verify --spec 093 통과 — art 54/54 1170.6 s(이전 ≈ 65분), 선수 생성 382 s(이전 759 s, 출력 36파일 바이트 동일), 생성 3회, 실패 즉시 멈춤 0.66 s, farm 셀프 테스트 310/310. AC-03·04(EditMode 공유)는 T09 측정(1.2분 < 2분)으로 제외. 리포트 https://claude.ai/artifact/4TYW7dFvGqTx7VeowegRmq (이전: 승인됨 (2026-12-08 사용자 "네" — FR-11 시간 예산 경고 · FR-12 farm verify 포함))
스펙: ./spec.md

## 측정 (2026-12-08)
- 091 검증 하루 ≈ 19시간 중 ≈ 18시간이 art: ① 미리보기 실패 뒤 테스트마다 재생성 ≈ 3시간 47분(13:16~17:03), ② 맥 잠자기 ≈ 13시간(17:03 → 06:12), ③ 정상 1회 65분(생성 5회 × 12~13분). 로직 14분 × 2, shot 수 분.
- 선수 생성 1회: 709~750 s(생성 로그 `[player] 완료`). 단계별 시간은 기록되지 않는다 → 프로파일(아래 "생성기").
- EditMode match 범위 815 s: 약 50개 클래스가 각자 90분 경기를 시뮬(상위 30개 = 74 %). 같은 인자 묶음 예: `MatchTestKit.Sim(ReferenceSeed)` 기본 옵션 7곳, `ShapeTestKit` 시드 7400~7403 묶음 여러 곳(`scratchpad` 분석: `RunToEnd` 94곳 / 50파일).

## 접근
1. **art 생성 횟수 5 → 3** (`Art/Blender/tests/test_player.py`): 결정론 검사 두 개(`SameArgs_SameBytes`·`Determinism088_Hash`)를 "default vs default2(미리보기 포함) 전체 파일 바이트 비교" 하나로 합친다(088 검사 대상 glb·png는 그 부분집합). 생성 시간 판정은 default 생성 로그의 "미리보기 제외 시간" 줄(생성기 FR-09)로, 시드 비교는 default(미리보기 포함) vs seed7(미리보기 제외)의 glb·clips·skin 텍스처로 — 미리보기는 glb·JSON·텍스처에 영향 없음(T02에서 default-nopreview와 바이트 비교로 한 번 확인 뒤 nopreview 생성 제거). 생성: default · default2 · seed7.
2. **실패 즉시 멈춤**: `generated()` 캐시에 실패도 저장(`_failed[key]` = 로그 끝). 같은 키 재요청은 생성 없이 바로 같은 실패. 결정론 비교 생성(default2) 실패는 그 테스트만 실패.
3. **잠자기 방지**: `farm` CLI `main` 시작 때 macOS면 `caffeinate -dis -w <farm pid>`를 띄운다 — farm 프로세스가 끝나면(정상·예외·Ctrl+C·kill) caffeinate가 스스로 끝난다(별도 정리 불필요). 다른 OS·caffeinate 없음이면 아무 일도 안 함.
4. **생성기 단계 시간·줄이기** (아래 "생성기" 절): 단계 시간 로그 + 관통 검사 두 개의 중복 스키닝·BVH 제거(출력 바이트 동일) + 시드 비교 생성은 무거운 관통 검사 생략(기본 생성이 전부 검사).
6. **다시 느려지지 않게** (스펙 FR-11 추가 제안): farm 각 실행(logic·art·shot·bench)과 생성 1회의 시간 예산을 `Data/e2e/time-budgets.json`에 두고, 넘으면 결과 맨 위에 경고 + `.farm/timing-history.jsonl`에 실행마다 한 줄 기록. `farm.py timing`으로 최근 추이 표.
7. **마지막 검증 한 번에** (스펙 FR-12 추가 제안): `farm.py verify --spec NNN` — main 이후 바뀐 파일로 logic 범위(--scope auto)·bench(틱 경로 파일)·art(Art/Blender 변경)·shot(스펙 E2E 시나리오)을 정해 잠자기 방지 아래 순서대로 각 1회, 앞 단계가 실패하면 뒤 단계를 돌리지 않고 멈춤, 예상 시간을 먼저 출력.
5. **EditMode 같은 경기 공유**: 테스트 어셈블리에 `SharedMatches`(키 = 키트·시드·옵션 서명 문자열, 값 = 끝난 `MatchSim`) — 한 실행 안 정적 캐시, 병렬 첫 요청은 lock + Lazy. 공유 시뮬은 읽기만(로그·리플레이·`ExtractClip`). `ExtractClip`은 체크포인트에서 재시뮬해 원본을 바꾸지 않는다(T05에서 확인). 결정론 테스트는 두 번째 시뮬을 새로 만들어 공유본과 비교(AC-04: 공유본을 일부러 바꾸는 테스트 훅 `SharedMatches.CorruptForTest`). 옮길 곳은 T05 측정(같은 서명 사용 횟수 × 시간) 상위부터, 결과가 바뀌면(FR-05) 그 클래스는 되돌림.

## 모듈 · 파일
| 모듈 | 파일 | 역할 |
|---|---|---|
| Art 테스트 | `Art/Blender/tests/test_player.py` | 생성 3회, 실패 캐시, 결정론 하나로 |
| Art 스크립트 | `Art/Blender/scripts/gen_player.py`(+ 프로파일에서 나온 단계 모듈) | 단계별 시간 로그(FR-09), 단계 줄이기(FR-10) |
| farm | `Tools/devicefarm/farm/cli.py`(+ 새 `Tools/devicefarm/farm/awake.py`) | 잠자기 방지(FR-06) |
| farm 테스트 | `Tools/devicefarm/tests/test_awake.py`(새) | AC-05 |
| EditMode 테스트 | `Assets/_Project/Tests/EditMode/Common/SharedMatches.cs`(새), 측정 상위 클래스들 | FR-04 |
| Art 스크립트 | `Art/Blender/scripts/player/checks.py`(K1·K2), `Art/Blender/scripts/gen_player.py`(`--skip-heavy-checks`, 단계 로그) | FR-09·10 |
| farm | `Tools/devicefarm/farm/timing.py`(새, 예산·기록), `Tools/devicefarm/farm/verify.py`(새), `Data/e2e/time-budgets.json`(새 — farm이 시나리오로 읽지 않게 이름 확인) | FR-11·12 |
| 문서 | `.claude/rules/05-sdd.md` 검증 범위 표, memory `farm-art-long-runs.md`, `specs/README.md` | FR-08 |

의존: 게임 런타임 코드(Assets/_Project/*/Runtime)는 바꾸지 않는다. 테스트·도구·Blender 스크립트만.

## 데이터 · 스키마
- `specs/093-*/evidence/timing.json`: `{art: {before_s, after_s, gens_before, gens_after}, gen_stages: {before: {...}, after: {...}}, editmode: {before_s, after_s, top20: [...]}}`.
- 생성기 로그 줄 형식: `[player] 단계 <이름> <초> s` (한 단계 한 줄), `[player] 미리보기 제외 <초> s`.

## 결정론 · 성능
- 생성기: 같은 인자 → 같은 바이트(기존 결정론 검사 + AC-07 전후 비교: 줄이기 전 출력 해시를 `evidence/gen-hash-before.json`로 저장해 비교).
- EditMode: 시뮬 코드 불변. 공유는 읽기 전용, 결정론 테스트는 실제 2회.
- 성능 측정: art·EditMode 전후 시간(FR-07).

## 테스트 전략
| AC | 테스트 / 방법 | 종류 | 프로필 |
|---|---|---|---|
| AC-01 | `test_player.py` 생성 호출 횟수 기록(`GEN_CALLS`) — 실행 끝 ≤ 3 단정 테스트 `GenCount_AtMost3`(마지막 실행되게 이름 정렬) + 테스트 이름 목록 전후 비교 | 로직 | — |
| AC-02 | `test_player_failfast.py`(새): 존재하지 않는 MPFB 경로 환경변수로 실패 주입 → `generated()` 두 번 불러 호출 1회·두 번째 즉시 실패, 경과 ≤ 생성 1회 + 60 s | 로직 | — |
| AC-03 | EditMode match 범위 전후 결과 비교 스크립트(`farm.py logic` 리포트 두 개의 이름·결과 diff) + `SharedMatchesTests.SimCount_OncePerSignature` | 로직 | — |
| AC-04 | `SharedMatchesTests.Determinism_DetectsCorruptedShared` | 로직 | — |
| AC-05 | `Tools/devicefarm/tests/test_awake.py`(가짜 caffeinate로 인자·`-w pid` 확인, 비 macOS no-op) | 로직 | — |
| AC-06 | `evidence/timing.json` (art·EditMode 전후) | 성능 | mac-m1 |
| AC-07 | 생성 출력 해시 전후 비교(`gen-hash-before.json` vs 줄인 뒤) + 로그 단계 줄 존재 | 로직 | — |
| AC-08 | 생성 1회 시간(로그) ≤ 450 s, seed7(검사 생략) ≤ 250 s | 성능 | mac-m1 |
| (FR-11) | `Tools/devicefarm/tests/test_timing.py`(예산 초과 경고·기록 줄) | 로직 | — |
| (FR-12) | `Tools/devicefarm/tests/test_verify.py`(바뀐 파일 → 단계 선택, 앞 실패 시 멈춤, 가짜 실행기) | 로직 | — |

## 버그 방지
- 결정론 검사 합치기: 088 검사 대상(glb·png)이 새 검사 파일 집합에 포함되는지 테스트에서 확인.
- 시드 비교에서 미리보기 유무: 미리보기가 glb·JSON·텍스처를 바꾸지 않음을 T02에서 한 번 실측(바뀌면 nopreview 생성을 남기고 보고).
- 공유 캐시 키 충돌: 서명에 키트 이름·시드·옵션(체크포인트·진단·입력·튜닝 오버라이드) 모두 넣고, 옵션에 콜백(진단 recorder)이 있으면 공유하지 않음.
- 병렬 테스트(`Parallel.For`) 안에서 첫 요청 경쟁 → `Lazy<T>(ExecutionAndPublication)`.
- caffeinate 남음: `-w pid`라 farm이 죽으면 같이 끝남. 테스트로 인자 확인.

## 위험 · 미정
- 생성 1회 목표·줄일 단계: 프로파일 결과로 정한다(아래 절).
- EditMode 절감 폭: 같은 서명 재사용이 생각보다 적으면(옵션이 조금씩 다름) 절감이 작다 — T05 측정 뒤 상위만 옮기고, 목표 시간은 그때 제안.

## 생성기 (프로파일, 2026-12-08)
함수별 시간 래퍼(레포 수정 없음, `scratchpad/prof/time_gen.py`)로 1회 생성 759 s 측정:

| 단계 | s | 비율 |
|---|---|---|
| `checks.kit_motion` (키트 보조 뼈 이동 관통, 극단 4 × 대상 클립 × 4프레임 × 꼭짓점 8 × 비율) | 309.5 | 41 % |
| `checks.penetration` (056 관통, 극단 4 × 클립 177 × 4프레임 = 1,312포즈 + 헤어) | 205.7 | 27 % |
| `suit.summary` 안 `checks.penetration` | 30.2 | 4 % |
| `rig.build` 39.6 · `textures.write_all` 31.1 · `export.write_glb` 28.1 · `visual_metrics.hair062` 18.9 · `body.reference` 18.0 · 미리보기 ≈ 31 · 기타 | ≈ 214 | 28 % |

줄이는 방법 (출력 바이트 동일 — AC-07로 확인):
- **K1 피부 BVH 재사용** (`kit_motion`): 보조 뼈 오프셋은 보조 뼈 가중치가 있는 꼭짓점만 움직인다. 피부 면(`skin`)과 오프셋 0 기준 교차는 포즈당 한 번만 스키닝·BVH를 짓고, 오프셋마다는 밑단 띠·셔츠 밑단만 다시 스키닝(보조 뼈 가중치 꼭짓점만)한다. 피부 면에 보조 뼈 가중치가 0인지 검사에서 단정하고, 아니면 지금 방식으로 돌아간다.
- **K2 포즈 스키닝 캐시**: `penetration`·`kit_motion`·`suit.summary`가 같은 (체형, 클립, 프레임) 포즈를 각자 `PO.fk` + `_skin` 한다 → 생성 1회 안 메모리 캐시(키 = 체형·클립·프레임·손 포즈). 메모리는 포즈당 LOD0 꼭짓점 × 12 B ≈ 수백 KB × 1,312 → 상한을 두고 같은 체형 루프 안에서만 유지.
- **K3 시드 비교 생성 검사 생략**: `gen_player.py --skip-heavy-checks`(관통·키트 이동만 생략, 요약에 `skipped` 표시, 실패 판정에서 제외). `test_player.py` 시드 비교 생성(seed7)만 이 옵션을 쓴다 — 기본 생성(default·default2)은 전부 검사. 검사 기준 변경이 아니라 같은 생성에서 이미 본 검사를 다른 시드로 다시 보지 않는 것.
- 목표 (제안): 생성 1회 759 → ≤ 450 s(K1·K2), seed7 생성 ≤ 250 s(K3), art 전체 65 → ≤ 25분(생성 450 + 450 + 250 s + 나머지 테스트).
- 측정은 FR-09 단계 로그로 전후 비교. K1·K2가 목표에 못 미치면 다음 큰 단계(rig.build·텍스처·glb)를 분포와 함께 보고.
