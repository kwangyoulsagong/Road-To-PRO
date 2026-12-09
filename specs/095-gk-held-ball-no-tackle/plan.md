# 095 — GK가 손에 든 공에는 태클하지 않기 · 플랜

상태: 완료 (2026-12-09): farm 검증 통과(커밋 30ce888) — 로직 1489(통과 1461, 실패 0, 결정론 100/100), IL2CPP 벤치 9/9(결정 틱 5.58 µs, GC 0), AC-01~09 통과. D39 해결 — 손 보유 GK 대상 태클 판정 71 · 탈취 27 · 파울 19(100경기 × 2) → 0. 개정 1 유효 슈팅 49.2·51.1·50.9 → 46.8·46.8·46.3 %(act.aim.gkReach 2.0). 세리머니 계획기 돌아서기 수정, D38·D36 남은 것은 096. 리포트 https://claude.ai/artifact/WnGHiAhZDQa7HQizUj4kAa (이전: 승인됨 (2026-12-09 사용자 "네"))
스펙: ./spec.md

## 현재 코드 (2026-12-09 읽기)
| # | 곳 | 지금 | 스펙 |
|---|---|---|---|
| ① | `DuelSystem.TryTackleAttempt` (010 압박 → 태클 굴림, `UtilityDecisionStage` 287행) | 대상 = 공 소유 상대면 GK도 굴린다. 태클러가 GK인 경우만 뺀다 | FR-02 |
| ② | `StepExecutor.TryDuelTackle` (시나리오 Engage) | 거리 안이면 시나리오 RNG로 시도·스타일을 굴린 뒤 `ScheduleTackle` | FR-03 |
| ③ | `DuelSystem.ScheduleTackle` | 대상 조건 없음 (①·② 공통 입구) | FR-02·03 |
| ④ | `DuelSystem.OnTackles` (예약 태클 판정) | 대상이 공을 가졌으면 판정(RNG 2) → 이벤트·접촉 → 012 파울 판정 | FR-04 |
| ⑤ | `DuelSystem.OnDribble` 새 터치 | `Squad.IsKeeperSlot(owner)`면 터치를 시작하지 않는다 → GK 소유 공에 이격이 없어 탈취 판정 경로가 없다 | FR-05 (확인만) |
| ⑥ | `DuelSystem.OnShield` 몸싸움 | 소유자가 GK면 이미 뺀다 | 변경 없음 |
| ⑦ | `StandInOnBall.TryTackle`·`ActionSystem.Schedule` 대체 태클(006) | 006 대체 파이프라인 | 스펙 제외 (해시 불변) |

손 보유 여부: `GoalkeeperSystem.HoldSubsteps(ctx, team, abs)`가 손 보유 시계가 켜져 있고 공이 GK 소유일 때 ≥ 0이다(074 FR-14). 시계는 캐치(`ShotWatcher`)·손 잡기(`GoalkeeperSystem` 493행)·손 배급 대기에서 켜지고, 공을 놓치거나 박스 밖으로 나가거나(발로 가진 공) 경기가 멈추면 꺼진다. 스펙 "손 보유 GK" 정의와 같다. 다이빙 중 잡은 공도 캐치 경로라 켜진다.

## 접근
`GoalkeeperSystem`에 읽기 전용 술어 `HoldsInHands(ctx, slot)` = `IsKeeperSlot(slot) && HoldSubsteps(ctx, team, 지금 서브스텝) ≥ 0`을 둔다. 새 상태는 없다. 이 술어로 세 곳을 막는다.
- ① `TryTackleAttempt`: 소유자 확인 바로 뒤, **RNG를 굴리기 전에** `HoldsInHands(target)`이면 false. 결정 RNG를 소비하지 않는다.
- ② `TryDuelTackle`: 거리 확인 앞에서 같은 검사 → 시나리오 RNG를 소비하지 않는다. Chase 결정(압박)은 그대로 둔다(스펙 Q1 ⓐ).
- ③ `ScheduleTackle`: 같은 검사를 입구에도 둔다(다른 호출자가 생겨도 막히게).
- ④ `OnTackles`: 대상이 공을 가졌고(`owns`) `HoldsInHands(target)`이면 판정 전에 `t = default; continue;` — RNG 2·이벤트·접촉·파울이 없다. 공이 손을 떠난 뒤(`owns` 거짓) 늦은 태클 경로는 070 규칙 그대로(FR-04 끝 문장).
- 같은 서브스텝에서 태클 판정(서브스텝 앞쪽)은 캐치(수신·GK 선방 단계, 뒤쪽)보다 먼저 돈다. 판정 순간 이미 손에 있는 공만 막는다(스펙 경계). 서브스텝 순서는 바꾸지 않는다.
- **대안 (안 고름)**: ⓐ 압박 결정 단계에서 손 보유 GK를 대상 후보에서 빼기 — Q1 ⓑ, 범위 밖. ⓑ 012 파울 판정에서 손 보유 GK 접촉을 무시 — 태클 동작·접촉 이벤트가 남아 하이라이트에 그대로 보인다.

## 모듈 · 파일
| 모듈(asmdef) | 파일 | 역할 |
|---|---|---|
| RoadToPro.MatchEngine | `Runtime/Goalkeeper/GoalkeeperSystem.cs` | `HoldsInHands(ctx, slot)` 술어 (할당 없음) |
| RoadToPro.MatchEngine | `Runtime/Actions/DuelSystem.cs` | ①·③·④ 검사. 진단 누계 `HeldKeeperTackleSkips`(해시 밖, ①·④에서 막힌 수) |
| RoadToPro.MatchEngine | `Runtime/Scenarios/StepExecutor.cs` | ② 검사 |
| RoadToPro.Tests.EditMode | `MatchEngine/Actions/KeeperHeldBallTackleTests.cs` (새) | AC-02·03·04 합성 + FR-05 확인 (`DuelFixture` 재사용) |
| RoadToPro.Tests.EditMode | `MatchEngine/Actions/KeeperHeldBallTackleMeter.cs` (새) + 측정 테스트 | FR-01·06: 실경기를 서브스텝마다 돌리며 손 보유 GK가 대상인 태클 예약·판정·탈취·파울(이벤트 대상 = GK, 직전 서브스텝 손 보유)을 센다. 측정 시드 7400~7403·7410, 100경기(081 픽스처, 7400·8400). 결과 `evidence/measure-before.json`·`measure-after.json` |
| RoadToPro.Tests.EditMode | 시드 의존 테스트 (T05에서 목록 확정) | FR-08 규칙으로 다시 찾기 |

의존 방향 확인: `DuelSystem`·`StepExecutor` → `ctx.Keepers`(같은 MatchEngine 모듈, 기존에도 `IsBusySlot`을 부름). `.claude/rules/10-csharp.md` 위반 없음.

## 데이터 · 스키마
- 튜닝 값 추가 없음(규칙이라 수치가 없다).
- 체크포인트·세이브 형식 변경 없음 — 손 보유 시계는 이미 스냅샷에 있다(`_hold[t].Write`).

## 결정론 · 성능
- 막힌 경우 RNG를 아예 소비하지 않는다(① 결정 RNG, ② 시나리오 RNG, ④ 결투 RNG 2). 그래서 main과 해시가 달라진다. 같은 빌드 2회·체크포인트 왕복이 같은지만 본다(AC-07).
- 술어는 기존 값(시계·공 소유자)만 읽는다. 순회 없음, 할당 없음, 분기 1~2개 추가 — 결정 틱 영향은 측정 오차 수준으로 예상. 시뮬 틱 경로라 `farm.py bench --spec 095`로 판정.
- 진단 누계는 해시·스냅샷 밖(기존 `Steals` 등과 같은 방식).
- `determinism-reviewer` 리뷰.

## 테스트 전략
| AC | 테스트 / E2E 시나리오 | 종류 | 프로필 |
|---|---|---|---|
| AC-01 | `KeeperHeldBallTackleMeterTests.MeasureSeeds_NoHeldKeeperTackle` (전후 json 기록, 바꾼 뒤 예약·판정·탈취 0) · `KeeperHeldBallTackleTests.HeldKeeper_NeverStealOwner` (FR-05) | 로직 | — |
| AC-02 | `KeeperHeldBallTackleTests.Press_HeldKeeper_NoTackleScheduled` · `Press_KeeperBallAtFeet_TackleScheduled` | 로직 | — |
| AC-03 | `KeeperHeldBallTackleTests.ScenarioEngage_HeldKeeper_NoTackle` | 로직 | — |
| AC-04 | `KeeperHeldBallTackleTests.PendingTackle_KeeperPicksUp_CancelledNoContact` | 로직 | — |
| AC-05 | `KeeperHeldBallTackleMeterTests.Seed7410_And100Matches_NoHeldKeeperFoul` | 로직 | — |
| AC-06 | `MatchFeelReportTests` 100경기 시드 7400·8400 → 094 완료 측정과 비교 · T05 다시 찾은 시드 의존 테스트 · 하드코딩 예외 grep 0 | 로직 | — |
| AC-07 | `DuelDeterminismTests`·체크포인트 왕복 (Determinism 카테고리) | 결정론 | — |
| AC-08 | `farm.py bench --spec 095` 결정 틱 · GC | 성능 | mac-m1 |

## 버그 방지
- **발로 가진 GK는 막히면 안 된다**: AC-02 대조 테스트(같은 배치, 손 보유만 다름). 백패스 공을 발로 다루는 GK는 시계가 꺼져 있다.
- **박스 밖으로 나간 GK**: 시계가 꺼지므로 태클 대상이 된다(규칙상 박스 밖은 손을 못 씀) — 테스트 1건.
- **같은 서브스텝 캐치**: 태클 판정이 캐치보다 먼저 돌아 대상이 아직 소유자가 아니면 기존 규칙(늦은 태클·만료)대로 — 순서를 바꾸지 않았음을 AC-04 변형 1건으로 확인.
- **RNG 소비 위치**: 검사가 RNG 소비 **앞**에 있어야 한다. 결정론 리뷰 항목으로 명시.
- **시드 의존 테스트 깨짐**: 092·094 경험상 시뮬이 바뀌면 고정 틱 장면이 사라진다. T05에서 match 범위 전체를 돌려 목록을 만든 뒤 규칙으로 다시 찾는다.

## 위험 · 미정
- D39 장면(7410 틱 1828)은 094 뒤 기준 시뮬에서 측정된 것이다. 이번 변경으로 경기 흐름이 바뀌면 그 장면 자체가 사라질 수 있다 — AC-05는 "그 시드 전체에서 0건"으로 판정하므로 영향 없음.
- 손 보유 GK 대상 태클이 실제로 아주 드물면(측정 0~수 건) 경기 지표 변화도 작을 것. 반대로 많으면(파울·데드볼이 줄어) 경기 지표가 움직일 수 있다 → FR-07 범위 밖이면 멈추고 보고.
