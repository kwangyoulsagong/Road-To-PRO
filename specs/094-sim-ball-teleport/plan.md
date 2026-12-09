# 094 — 시뮬 공 순간 이동 없애기 · 플랜

상태: 완료 (2026-12-09): farm 검증 통과 — 로직 2246(통과 2210, 실패 0, 결정론 111/111), IL2CPP 벤치 9/9(결정 틱 5.34 µs, GC 0), art 54/54(새 GK 동작 gk_lunge_high·gk_lunge_waist_far), 장면 18장 육안 승인(2026-12-09 "네"). D35 해결 — 시뮬 공 v_phys 초과 29 → 0, 궤적 밖 이벤트 265 → 0, 092 D35 측정 예외 삭제, 경기 지표 보호 범위 안(relSpeed 5). 후속 D36~D38 규칙 예외. 리포트 https://claude.ai/artifact/SbPS78Rx6aNXe12avYiiiM (이전: 승인됨 — 개정 1 (2026-12-09 T01 뒤 사용자 선택 "공 차기 함수에서 고침"). 처음 승인 2026-12-09 사용자 "네" — attachDist 5 cm 포함)
스펙: ./spec.md

## 현재 코드에서 공 위치를 직접 놓는 곳 (2026-12-09 읽기)
서브스텝 순서(`PhysicsStage.Execute`): `CapturePre` → 킥·태클 예약 접촉 → 선수 이동(`k.Step`) → 드리블 터치(`Duels.OnDribble`) → **소유 공 위치 갱신** → 공 적분 → 슛 블록 · 공중볼 · GK 선방 · 수신(`Actions.Resolve`) · 몸싸움 → `AfterSubstep`.

| # | 곳 | 지금 | 스펙 |
|---|---|---|---|
| ① | `PhysicsStage` 소유 공 갱신 (일반) | 운반 위치(몸 + 방향 × 0.45 m)로 **바로** 놓는다. 몸 방향이 바뀌면 공이 몸 둘레로 순간 이동한다 | FR-04 |
| ② | 같은 곳, `DuelSystem.ControlledBallPosition` 되돌아가기(`_d.Reglue`) | 소유가 바뀐 뒤나 이격이 닫힌 뒤 서브스텝당 0.15 m(**15 m/s 상대 속력**) | FR-04 (v_carry_rel 3 m/s) |
| ③ | 같은 곳, GK 손 보유(다이빙 아님) | GK 몸 위치로 바로 놓는다(081 T12a) | FR-03·05 |
| ④ | 같은 곳, GK 다이빙 중 | `KeeperHoldStep` 0.15 m/서브스텝(15 m/s) | FR-05 (45 m/s 안 — 그대로) |
| ⑤ | `DuelSystem.KeeperClaim`·`Steal` | 공을 `at`(그 순간 굴림 공 위치)에 놓는다 | FR-02 확인 |
| ⑥ | `ShotSystem.Block`·`AerialSystem`·`ShotWatcher` 선방 | `TakeControl(at/from/pos)` 뒤 바로 `Kick` — 블록 `at`은 서브스텝 선분 위 점, 나머지는 적분 뒤 공 | FR-02 확인 |
| ⑦ | 데드볼 키커 공 = 재시작 지점(086) | 경기 멈춤 중 | 스펙 경계 — 측정에서 뺌 |

기존 `TeleportAudit`(058)은 공 한 번 이동 **3 m**까지 "잡기로 발 앞에 붙는 것"으로 허용한다. 1.3~1.5 m 순간 이동이 지금까지 안 걸린 이유다. 어느 줄이 7402:4176.97·7400:249.87을 만드는지는 T01에서 확정한다(①·③이 유력 — 받은 공이 다음 서브스텝에 운반 위치·GK 몸으로 붙는다).

## 개정 1 (2026-12-09): T01 실측
`evidence/measure-before.json`(시드 7400~7403):
| 분류 | 서브스텝 수 | 중앙값 · p95 · 최대 (m/s) | v_phys 초과 |
|---|---|---|---|
| 자유 공 | 663,517 | 7.0 · 20.4 · **219.9** | **28** |
| 운반 (소유 뒤 1~10 서브스텝) | 17,838 | 15 · 15 · 15 | 0 |
| 운반 (평상시) | 454,255 | 6.0 · 11.1 · 15.3 | 0 |
| GK 손 보유 | 8,487 | 2 · 15 · **47.9** | 1 |
| GK 다이빙 보유 | 2,480 | 0 · 15 · 15 | 0 |
| 받기 · 킥 · 소유 이전 전이 | 3,927 | — · — · 38.5 | 0 |

자유 공 28건은 전부 **Air → Rolling 한 서브스텝에 높이 0.56~2.31 m → 0.11 m**(수평 4~28 cm)였다. 높은 공을 받은 서브스텝(가슴·허벅지·머리)에 첫 터치가 이격되면 `ActionSystem.Claim`이 `BallCommands.Kick(수직 0)`으로 굴려 보내고, `Kick`은 vz ≤ 0이면 Rolling으로 바꾸면서 **높이를 반지름으로 바로 내린다**(⑧, 표에 없던 원인). 선방 굴절(`ShotWatcher` 리바운드)·블록이 아래로 튈 때도 같은 경로다. 운반 공 ①②는 순간 이동이 아니었다(최대 15 m/s). FR-04(상대 속력 ≤ 3 m/s)는 스펙 요구라 그대로 한다.
- **⑧ 고침 (FR-11)**: `Kick`에서 `lofted = velocity.Z > 0 || pos.Z > Radius + GroundEps`로 바꾼다. 공이 바닥보다 높으면 Air로 내보내고 높이를 지우지 않는다. 그 뒤로는 004 적분(중력·튐·구름 전환)이 맡는다. `GroundEps`는 1 mm 수치 허용 오차다(밸런스 값이 아니라 float 비교 여유 — 바닥 공 z = 반지름). 바닥 공 땅 킥은 그대로 Rolling이다.
- 전이 이벤트 선분 밖 265/4441 — 부위 없는 볼 회수 221건(중앙값 4.3 · 최대 13.1 cm, `DuelSystem` 탈취·GK 회수 `at` 배치 ⑤) + 받기·선방 등 44건(중앙값 7.4 · 최대 72.4 cm) → T05에서 다룬다(조건 충족).

## 접근
**소유 공 위치 갱신을 하나의 "따라가기" 규칙으로 통일한다.** 매 서브스텝 소유 공은 ⓐ 운반 선수가 이번 서브스텝에 움직인 만큼(선수 속도 × dt) 같이 움직이고, ⓑ 남은 거리만큼 목표(운반 위치 · GK 손 보유 위치)로 최대 `v_carry_rel × dt`씩 다가간다. 그래서 공의 상대 속력은 늘 ≤ v_carry_rel이다(FR-04). ①·②·③을 이 규칙 하나로 바꾼다. ④(다이빙 중 GK)는 기존 15 m/s 제한을 유지한다. 다이빙 손이 빠르게 움직이므로 3 m/s로 늦추면 공이 손에서 떨어져 보인다. 45 m/s 안이라 FR-03·05를 지킨다.
- 이 규칙은 **상태를 쓰지 않는다**(공 위치 · 목표 · 선수 속도만의 함수). 그래서 `DribbleState.Reglue` 플래그가 필요 없어 지운다. 드리블 터치 시작 조건의 `_d.Reglue`는 "공이 운반 위치에서 `act.carry.attachDist` 안"이라는 위치 조건으로 바꾼다. 값은 [제안: 5 cm]이고, 지금 되돌아가기가 끝나는 조건과 같은 뜻이다.
- 킥은 이미 `BallCommands.Kick`이 그 순간 실제 공 위치(`s.Position`)에서 나간다. 공이 아직 붙지 않았을 때 차도 공은 순간 이동하지 않는다(FR-04 끝 문장, 스펙 Q2).
- **FR-02(스펙 Q1 ⓐ)**: 상태 전이 순간 이벤트 공 위치를 **그 서브스텝 공 선분(적분 전 → 적분 뒤) 위로 투영**하는 공용 함수(`BallSegment.Closest`)를 둔다. T01에서 선분 밖으로 찍히는 전이 지점(⑤·⑥ 중)이 나오면 그 지점에만 쓴다. 나오지 않으면 코드를 바꾸지 않고 측정 테스트만 회귀로 고정한다.
- **대안 (안 고름)**: ⓐ 재생에서 화면 공을 더 끌어 숨기기 — 스펙 제외(재생 우회 금지). ⓑ 받는 순간 선수 루트를 공 쪽으로 옮기기 — 선수가 순간 이동한다(058 감사 위반). ⓒ 서브스텝 공 이동에 45 m/s 상한을 걸어 자르기 — 원인을 숨기고 공 물리(004)를 바꾼다. v_phys는 **측정 기준**으로만 쓴다.

## 모듈 · 파일
| 모듈(asmdef) | 파일 | 역할 |
|---|---|---|
| RoadToPro.MatchEngine | `Runtime/Ball/BallCommands.cs` | (개정 1) FR-11 — 바닥보다 높은 공 킥은 Air, 높이 유지 |
| RoadToPro.Tests.EditMode | `MatchEngine/Ball/BallKickHeightTests.cs` (새) | (개정 1) AC-10 합성 |
| RoadToPro.MatchEngine | `Runtime/Ball/CarryFollow.cs` (새) | FR-04 따라가기: `Step(ballXY, targetXY, carrierVel, dt, relSpeed)` → 새 공 XY. 순수 함수, 할당 없음 |
| RoadToPro.MatchEngine | `Runtime/Ball/BallSegment.cs` (새, T01 결과에 따라) | FR-02 서브스텝 공 선분 위 가장 가까운 점 |
| RoadToPro.MatchEngine | `Runtime/Match/Stages/PhysicsStage.cs` | 소유 공 갱신을 `CarryFollow`로(①·③). 데드볼 키커(⑦)·다이빙 GK(④)는 그대로 |
| RoadToPro.MatchEngine | `Runtime/Actions/DuelSystem.cs`, `DribbleState.cs` | `ControlledBallPosition` 되돌아가기 분기·`Reglue` 필드 제거, 터치 시작 조건을 위치 조건으로. 이격 굴림(`RollPos`)은 그대로 |
| RoadToPro.MatchEngine | `Runtime/Actions/ActionParams.cs`, `ActionTuningIds.cs` | `act.drib.reglueStep` → `act.carry.relSpeed`·`act.carry.attachDist`. 측정 기준 `act.ball.vPhys`·`act.ball.trajEps` |
| (데이터) | `Data/tuning/action.json` | 위 4개 튜닝 값([제안] 3 m/s · 5 cm · 45 m/s · 1 cm, 출처 specs/094) |
| RoadToPro.Tests.EditMode | `MatchEngine/Match/BallContinuityMeter.cs` (새) + `BallContinuityTests.cs` (새) | FR-01 측정(`IRawTrajectorySink` + 이벤트 로그): 서브스텝 공 속력 분포를 소유 상태(자유·운반·GK 손·GK 다이빙)와 순간(전이 서브스텝·그 뒤 1~10·평상시)별로 나누고, 큰 이동은 원인(① ~ ⑦)별로 분류. 전이 이벤트 공 ↔ 선분 거리(FR-02). 결과를 `evidence/measure-*.json`으로 남김 |
| RoadToPro.Tests.EditMode | `MatchEngine/Ball/CarryFollowTests.cs` (새) | AC-03 합성 |
| RoadToPro.Tests.EditMode | `MatchEngine/Flow/TeleportAuditTests.cs` | 공 허용 3 m → 경기 진행 중 `vPhys × dt`(데드볼 배치는 기존 예외) |
| RoadToPro.Tests.EditMode | `Presentation/Highlight/ContactBallSpeedMeterTests.cs` | D35 예외 규칙(`SimTeleportSpeed` 50 m/s) 제거(FR-07) |
| RoadToPro.Tests.EditMode | 시드 의존 테스트 (T06에서 목록 확정: 083 슬라이딩 시드, 090·091 고정 틱, 092 장면, 060 세리머니 골) | FR-09 규칙으로 다시 찾기 |
| RoadToPro.Verification | `Data/e2e/094-ball-continuity.json` (새) + 092 장면 빌더 재사용 | AC-09 장면 |

의존 방향 확인: 새 코드는 MatchEngine 안(Core만 참조)과 테스트·검증 데이터뿐이다. `.claude/rules/10-csharp.md` 위반 없음.

## 데이터 · 스키마
- 튜닝 `act.carry.relSpeed` (3 m/s → T08 FR-08 조정 5 m/s, min 0.5, max 15), `act.carry.attachDist` (0.05 m), `act.ball.vPhys` (45 m/s, 측정 기준), `act.ball.trajEps` (0.01 m, 측정 기준). `act.drib.reglueStep`는 지운다.
- 체크포인트: `DribbleState`에서 `Reglue` 한 바이트가 빠진다. 경기 중 저장이 없으므로(확정 결정) 세이브 호환에는 영향이 없다. 체크포인트 왕복 테스트로 형식이 맞는지 확인한다.
- 시뮬이 바뀌므로 이벤트 로그 해시가 main과 달라진다.

## 결정론 · 성능
- `CarryFollow`는 float 사칙·제곱근만 쓰고 RNG를 쓰지 않는다. 순회도 없다. 호출 위치(서브스텝 순서)는 지금 소유 공 갱신 자리 그대로다.
- 상태를 없애는 방향이라 체크포인트 누락 위험이 줄어든다. `determinism-reviewer`에 바뀐 파일을 넘긴다.
- 틱 비용: 서브스텝당 제곱근 1회 정도(지금 되돌아가기와 같다) → 벤치 +10 % 안으로 예상. `farm.py bench --spec 094`로 판정. 할당 없음(값 타입).

## 테스트 전략
| AC | 테스트 / E2E 시나리오 | 종류 | 프로필 |
|---|---|---|---|
| AC-01 | `BallContinuityTests.Measure_LiveSeeds_7400_7403` (바꾸기 전 T01 · 바꾼 뒤 T05, 분포·분류 JSON, 최대 ≤ vPhys) + `TeleportAuditTests`(허용 vPhys × dt) | 로직 | — |
| AC-02 | `BallContinuityTests.TransitionEvents_OnSubstepSegment` (실경기) + `BallSegmentTests` 합성(받기·가로채기·캐치·굴절·블록·탈취) | 로직 | — |
| AC-03 | `CarryFollowTests` (1.5 m 받기 · 180° 방향 전환 · 붙기 전 킥 시작 위치 ≤ 1 mm) | 로직 | — |
| AC-04 | `ContactBallSpeedMeterTests` (D35 예외 없음, D36 유지) | 로직 | — |
| AC-05 | `MatchFeelReportTests` 100경기 시드 7400·8400 → 092 `measure-after4-*.json`과 비교 | 로직 | — |
| AC-06 | 바뀐 범위 EditMode(`--scope auto` → match) — 054·043·080·091·092 접촉 측정 + 다시 찾은 시드 의존 테스트, 장면 이름 예외 0 (`grep`으로 확인) | 로직 | — |
| AC-07 | Determinism 카테고리(같은 시드 2회 · 체크포인트 왕복) + `determinism-reviewer` | 결정론 | — |
| AC-08 | `farm.py bench --spec 094` | 성능 | mac-m1 |
| AC-10 | `BallKickHeightTests` + `BallContinuityMeter` Air → Rolling 낙차 집계(실경기 0건) | 로직 | — |
| AC-09 | `e2e/094-ball-continuity` (받기·가로채기 · 킥 직전 운반, 0.5x, −50 ~ +50 ms) | E2E | mac-m1-1600p |

## 버그 방지
- **킥 접촉 거리**: 공이 운반 위치보다 늦게 따라오면, 킥 순간 발–공 거리가 054 FR-31(5 cm)를 넘을 수 있다. 화면은 루트·IK 보정으로 맞추고, AC-06 접촉 측정이 잡는다. 넘는 장면이 많으면 멈추고 보고한다(위험 1).
- **드리블 터치가 멈춤**: `Reglue`를 위치 조건으로 바꿀 때 공이 계속 붙지 않으면(빠르게 방향을 바꾸는 선수) 터치가 영영 안 나올 수 있다. 측정에서 드리블 터치 수 · 이격 수를 092와 비교한다(AC-05 보호 목록에 드리블 탈취 포함).
- **GK 손 보유 자책골(081 T12a)**: 따라가는 공도 골라인 안쪽 제한을 그대로 적용한다(목표뿐 아니라 결과 위치에도). 기존 자책골 회귀 테스트가 잡는다.
- **데드볼 직전·직후**: 재시작 지점 공(⑦)은 따라가기 대상이 아니다. 재시작 킥 뒤 첫 소유자부터 적용한다. `TeleportAudit` 데드볼 예외를 그대로 둔다.
- **이격 중 굴림 공**: `_d.Open` 동안은 `RollPos` 그대로 두고, 닫힌 뒤부터 따라가기를 적용한다. 측정에서 굴림 공도 vPhys 안인지 본다.
- **0 길이**: 목표와 공이 같으면 정규화하지 않는다(거리 ≤ 1e-6 → 목표 그대로).

## 태스크 개요 (tasks.md에서 쪼갬)
T01 측정 도구 + 바꾸기 전 측정·원인 분류 → T02 `CarryFollow` + 합성 테스트 → T03 PhysicsStage·DuelSystem 적용, `Reglue` 제거, 튜닝 → T04 FR-02(T01에서 선분 밖 전이가 나오면) → T05 바꾼 뒤 측정 · TeleportAudit · D35 예외 제거 → T06 시드 의존 테스트 다시 찾기 → T07 경기 지표 100경기 → T08 E2E 장면 → T09 `farm.py verify --spec 094`(logic match · bench · shot) · 증거 · 문서.

## 위험 · 미정
- 위험 1: v_carry_rel 3 m/s가 너무 느리면, 받기 직후 원터치 킥과 빠른 방향 전환에서 공이 발에서 떨어져 보이거나 경기 지표(드리블·패스)가 바뀐다. FR-08대로 최대 3회 조정하고(예: 3 → 5 → 8 m/s), 그래도 안 되면 멈추고 보고한다.
- 위험 2: T01에서 1.3~1.5 m 순간 이동의 원인이 ①~⑦ 밖(예: 판단·킥 예약 쪽)으로 나오면, 스펙 Q3대로 기록하고 후속으로 넘긴다. 시뮬 공 경로 안의 원인이면 이 스펙에서 고친다.
- 위험 3: 시뮬이 바뀌면 092 때처럼 고정 시드 장면이 줄줄이 깨진다. T06을 미리 태스크로 둔다. 다시 찾는 규칙은 092의 "장면 이름이 아니라 규칙" 방식을 따른다.
- 미정 없음. 수치는 스펙 Q2 승인값(45 m/s · 3 m/s · 1 cm)을 쓰고, `attachDist` 5 cm만 새 [제안]이다.
