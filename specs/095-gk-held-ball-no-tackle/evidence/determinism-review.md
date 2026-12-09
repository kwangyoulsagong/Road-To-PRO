# 095 결정론 리뷰 (determinism-reviewer)

- 대상: `git diff main -- Assets/_Project/MatchEngine` (작업 트리 포함). 고친 파일은 `DuelSystem.cs`, `GoalkeeperSystem.cs`, `StepExecutor.cs`. `Verification/.../SimBench.cs`는 벤치 스펙 목록에 095를 넣은 것뿐이라 코어 밖이다.
- 기준: `.claude/rules/20-match-engine.md`, specs/095 spec·plan(「결정론 · 성능」 절, 위험 「RNG 소비 위치」).
- 리뷰 날짜: 2026-12-09. 리뷰하면서 코드는 고치지 않았다.

## 결론

**H 0 · M 0 · L 5.** 결정론을 깨는 문제는 없다. 막히는 경로 네 곳 모두 RNG를 하나도 쓰지 않는다. 술어 `HoldsInHands`가 읽는 상태(`_hold[2]`, `ctx.Ball`)는 이미 스냅샷 Write/Read와 해시 AddTo 안에 있고, 새로 생긴 상태는 없다. OnTackles에서 태클을 취소해도 같은 서브스텝 안 처리 순서에는 영향이 없다. 취소 조건이 루프를 도는 동안 바뀌지 않기 때문이다. 다만 main과 해시가 달라지는 건 의도한 결과다(plan 「결정론 · 성능」). AC-07(같은 빌드 2회, 체크포인트 왕복)으로 확인한다.

## 확인 항목

### ① 검사가 RNG 소비보다 앞에 있는가 — 통과
| 경로 | 위치 | RNG | 판정 |
|---|---|---|---|
| 010 압박 태클 시도 | `DuelSystem.cs:498` | 결정 RNG `Bernoulli`(517), `ChooseSliding`(519) | 검사가 앞에 있다. 막히면 결정 RNG 0 |
| 공통 입구 | `DuelSystem.cs:529` | 없음 | RNG가 없다. `_tk`, `_lastAttempt`, `MarkAction`보다 앞이라 막혀도 상태를 쓰지 않는다 |
| 예약 태클 판정 | `DuelSystem.cs:562-568` | 결투 RNG 2 `TackleModel.Resolve`(589) | 검사가 앞에 있다. 막히면 RNG 0, 이벤트·접촉·파울 0 |
| 시나리오 Engage | `StepExecutor.cs:217` | 시나리오 RNG `Bernoulli`(221), `ChooseSliding`(224) | 검사가 앞에 있다. 막히면 시나리오 RNG 0. 레거시 `TryTackle`(199, Duels 꺼짐)은 검사하지 않지만 `StartHold`가 `Duels.Enabled`일 때만 시계를 켜므로(`GoalkeeperSystem.cs:508`) 막을 대상이 원래 없다 |

`UtilityDecisionStage.cs:287`의 `_decider.Decide`가 쓰는 결정 RNG는 095 전후가 같다. 압박(Chase) 결정은 스펙 Q1 ⓐ대로 그대로 남긴다.

### ② 술어가 읽는 상태의 순서·스냅샷 — 통과
- `HoldsInHands`(`GoalkeeperSystem.cs:546-551`)는 읽기만 한다. 읽는 것은 `Squad.IsKeeperSlot`, `_hold[team].Active`, `ctx.Ball.Phase/OwnerId`이고 할당은 없다.
- `_hold`를 바꾸는 곳은 모두 단일 스레드이고 순서가 정해져 있다. 시작은 `OnKeeperClaim`(493, 수신 경로)과 `ShotWatcher.cs:239`(캐치)다. 끝은 `EndLostHolds`(서브스텝 훅 `OnSubstep` 670, PhysicsStage 123), `OnDistributed`, `ClearHold`(심판 8초 판정, 바로 재시작이라 InPlay가 거짓), `OnRemoved`, GK 교대(934)다.
- 서브스텝 순서는 PhysicsStage 44 `Actions.OnSubstep`, 45 `OnTackles`, `k.Step`, `OnDribble`, ..., 123 `Keepers.OnSubstep`(EndLostHolds) 차례다. 그래서 `OnTackles`는 앞 서브스텝 끝의 시계 상태를 본다. GK가 박스를 나간 경우에도 `EndLostHolds`가 같은 서브스텝 이동 뒤에 시계를 끄므로 낡은 시계가 남는 창이 없다.
- 결정 단계 안에서 `_hold`가 바뀔 수 있는 곳은 `TryDistribute`의 `StartHold`(587) 하나다. 그런데 `StandInOnBall.cs:349`가 `Hold(team).Active`일 때만 Hands를 넘기므로 실제로는 실행되지 않는다. 그래서 슬롯 순서에 따라 술어 값이 결정 단계 중간에 뒤집히는 일은 없다.
- 스냅샷과 해시: `_hold[t].Write/Read/AddTo`(960, 976, 994)와 `Ball` 둘 다 이미 들어 있다. 095에서 새로 생긴 상태는 없다.

### ③ OnTackles 취소와 같은 서브스텝 다른 태클 — 통과 (규칙 충돌 없음)
- 기존 규칙 「먼저 성공한 태클 뒤 무효 태클도 RNG를 같게 쓴다」는 같은 서브스텝 안에서 **앞 RNG 결과가 뒤 RNG 횟수를 바꾸지 않게** 하려는 것이다.
- 새 취소 조건 `owns && HoldsInHands(target)`은 루프를 시작할 때의 상태만으로 정해지고 루프 안에서 바뀌지 않는다.
  - GK가 손에 들고 있는 동안 GK를 노린 태클은 전부 취소되고, 다른 대상을 노린 태클은 `owns`가 거짓이라 결과가 Miss로 고정된다(591). 그래서 루프 안에서 공 소유가 바뀌는 분기(WinKeep, WinPoke, noBall)에 닿을 수 없다.
  - GK가 루프 안에서 공을 새로 얻을 수도 없다. GK 슬롯은 태클을 예약하지 못한다(529 앞 `IsKeeperSlot(s)`).
  - 루프 안의 `EmitContact`는 `_hold`를 건드리지 않는다.
- 그래서 RNG 2 소비 횟수는 앞 태클의 RNG 결과와 상관이 없고, 슬롯 오름차순 처리도 그대로다. 취소된 태클이 RNG 2를 쓰지 않는 것은 결정론적인 상태 조건에 따른 것이라, 「무효 태클」(앞 결과에 따라 정해지는 무효)과는 다른 범주다. 기존의 「태클러 다운이나 태클러 소유면 취소, RNG 0」(결정론 리뷰 M1, 557)과 같은 범주다.
- 행동 변화 하나(L2 참고): 손 보유 GK를 노린 태클은 이제 `won`을 세우지 않는다.

### ④ HeldKeeperTackleSkips가 해시·스냅샷 밖인가 — 통과
`DuelSystem.AddTo/Write/Read`(730-755)에는 `_d`, `_tk`, `_lastAttempt`, `_lostAbs`, `_shieldNext`, `_to*`만 있다. 이 카운터는 다른 진단 누계와 같이 밖에 있고, 분기 조건으로도 읽히지 않는다.

### ⑤ 금지 API·할당 — 통과
`UnityEngine`, `Mathf`, `System.Random`, `DateTime`, `Stopwatch`, LINQ, 컬렉션 순회, 스레드는 하나도 없다. 새 코드는 `ref readonly`로 읽고 bool·long만 다룬다. 할당은 0이다. float↔double 혼용도 없다. 새 밸런스 상수도 없다.

## 발견

### H
없음.

### M
없음.

### L
- **L1 진단 누계의 의미가 경로마다 다르다** (`DuelSystem.cs:498`, `529`, `StepExecutor.cs:217`). `TryTackleAttempt`는 태클러 유효성 검사(`_tk[s].Active`, `Immobile`, GK 태클러, 시도 간격, 거리)보다 **앞**에서 카운트한다. 그래서 원래 시도도 못 했을 압박 결정까지 센다. 시나리오 Engage(217)와 `ScheduleTackle`(529)은 세지 않는다. 결정론에는 영향이 없다. 테스트나 측정(`KeeperHeldBallTackleMeter`)이 이 값을 「막힌 태클 수」로 읽는다면 정의를 문서화하거나 위치를 맞춘다. 수정안 예: 카운트를 시도 간격·거리 검사 뒤로 옮기거나(RNG 앞은 유지) 이름을 「손 보유 GK 대상 압박 결정 수」로 바꾼다.
- **L2 같은 서브스텝의 늦은 태클이 더는 무효가 되지 않는다** (`DuelSystem.cs:562-568`, `576`). 전에는 낮은 슬롯이 손 보유 GK 태클을 이겨 `won=true`가 되면 같은 서브스텝 뒤쪽의 늦은 태클(예: 슈팅 직후 슈터를 노린 예약 태클)이 무효였다. 이제는 실제 늦은 태클(lateness, 접촉, 파울 판정)이 된다. 결정론적이고 규칙상 맞는 방향이지만 해시나 파울 분포가 조금 달라질 수 있다. 재현 예: GK 캐치 서브스텝 직후, 수비 슬롯 2가 GK를, 슬롯 5가 슈터를 노린 예약이 같은 서브스텝에 만기될 때. 그리고 거리 밖 대상도 만기(`Expire`)까지 기다리지 않고 바로 취소된다. 수정은 필요 없다. 측정 리포트에 「의도한 변화」로 적어 둘 것을 권한다.
- **L3 취소가 이벤트 로그에 남지 않는다** (`DuelSystem.cs:562-568`, `ScheduleTackle` 535 `MarkAction`). 예약할 때 `MotionHint.Tackle`이 이미 기록됐는데 판정 전에 취소되면 Tackle 이벤트가 없다. `_tk`는 해시·스냅샷 안에 있어 리플레이 재현에는 문제가 없다. 기존 취소 경로(만기, 다운)와 같은 패턴이라 새 위험은 아니다. 하이라이트에서 「태클 모션 뒤 아무 일 없음」이 보이면 그때 다룬다.
- **L4 ActionWorld 캐시를 채우는 시점이 바뀐다** (`DuelSystem.cs:498` 이후 `_a.Refresh`, `ActionSystem.cs:124-149`). 막힌 경우 `TryTackleAttempt`의 `Refresh`(510, 518)를 건너뛴다. 그러면 그 틱의 첫 Refresh가 더 뒤(서브스텝 중)에 일어날 수 있다. `Refresh`는 틱 키 캐시이고 입력이 전부 결정론적이라 같은 빌드에서 재현된다. 체크포인트는 틱 경계에서 찍고 `_worldTick`는 복원 뒤 다시 채워진다. 기존 조건부 Refresh와 같은 패턴이다. 정보 제공용 항목이다.
- **L5 `ScheduleTackle` 검사(529)는 두 호출자에 대해 중복 방어다.** 두 호출자가 이미 앞에서 막고 있고, 그 사이 상태 변화도 없다. 결정론에는 영향이 없다. 앞으로 새 호출자가 생길 때를 대비한 공통 입구로 두는 것은 괜찮다.

## 권장 검증
- AC-07: `Determinism` 카테고리(같은 시드 2회, 체크포인트 왕복)가 `--scope auto`(MatchEngine → match) 범위 안에서 통과하는지 확인한다.
- main 대비 해시가 바뀌므로, 시드에 기대는 기존 테스트는 다시 탐색해야 할 수 있다(092 교훈).

## 2차 (계획기 RunTime · AimGkReach)

대상(작업 트리 `git diff`): `CelebrationPlanner.cs:245-263` `RunTime(d, v, v0)`의 v0 < 0 분기, `ActionParams.cs:212` `AimGkReach` 코드 기본값 1.0 → 2.0.

### ① 재귀 종료 — 통과
- v0 < 0이면 `RunTime(d + back²/(2·dec), v, 0f)`를 한 번 부른다. 두 번째 호출은 v0 = 0이라 `v0 < 0f`가 거짓이고 재귀 분기에 들어가지 않는다. 깊이는 최대 1이다.
- 두 번째 호출의 d는 원래 d(> 0, 첫 줄 검사 통과) + 0 이상의 값이라 `d <= 0f` 조기 반환도 원래와 같다.
- `-0f`는 `< 0f`가 거짓이라 기존 경로로 간다. NaN v0도 비교가 모두 거짓이라 재귀하지 않는다(기존과 같은 결과). `Toward`는 유한한 `w.Vel`·`w.Pos`에서 나오므로 실제로 ±∞는 들어오지 않는다.
- v0 → 0⁻ 극한에서 추가 시간·거리가 0으로 가서 v0 = 0 결과와 이어진다(불연속 없음).

### ② 0 나눗셈 — 통과
- `PlanDecel`은 `CelebrationCatalog.cs:287` `Pos(m, "planDecel")`로 읽고, `Pos()`(584-589)는 `f <= 0f`이면 `CelebrationDataException`을 던진다. 그래서 0·음수는 로드 단계에서 막힌다. `PlanAccel`, `RunSpeed`(`d / v`)도 같은 로더 계열이다.
- `PlanDecel`은 이미 `StopPoint`(236)·`StopTime`(240)·`CelebrationRuntime.cs:275`에서 나누는 값으로 쓰이고 있어 새 전제가 아니다. 카탈로그 해시(`CelebrationCatalog.cs:475`)에도 이미 들어 있다.

### ③ float 순서·혼용 — 통과
- 새 식 `back / dec + RunTime(d + back * back / (2f * dec), v, 0f)`는 모두 `float`이고 피연산자 순서가 소스에 고정돼 있다. 컬렉션 순회 누적이 없고 `double` 혼용도 없다. 제곱근은 기존 `DMath.Sqrt`다.
- 결과는 `_key`로 들어가 `SortByKey`(726, 안정 삽입 정렬, 동률은 슬롯 번호)로 정렬된다. 동률 처리 규칙은 그대로라 키 값이 바뀌어도 순서는 결정론적이다.

### ④ 할당·금지 API — 통과
값 타입 지역 변수만 쓴다. `UnityEngine`, `Mathf`, `System.Random`, `DateTime`, LINQ, 스레드, 컬렉션은 없다. 새 밸런스 상수도 없다(감속은 카탈로그 `planDecel`, `2f`는 운동학 공식 계수).

### ⑤ 계획 결과의 스냅샷·해시 — 통과
- 바뀌는 것은 계획 출력값(합류자 선정 `lastJoin` 필터 424, 정면 자리 순서 446, `Arrive`·`Apex`·`Speed` 463-468, `BestJoinArrival` 326)뿐이다. 새 상태 필드는 없다.
- `CelebrationPlan` 슬롯의 `Speed/Start/Arrive/Apex/Order/Partner`는 `CelebrationPlan.cs:49/55/61`에서 이미 해시·Write·Read에 들어 있다. 체크포인트 복원 때는 다시 계산하지 않고 저장값을 읽으므로 왕복이 같다.
- 결과: 득점 순간 목표 반대쪽으로 달리던 선수가 있는 골에서 계획·해시가 main과 달라진다(의도한 변화). 같은 빌드에서는 재현된다.

### ⑥ AimGkReach 2.0 — 통과
- 실경기 경로는 `ActionParams(TuningBundle)` 480 `t.Get(Ids.AimGkReach)`로 파일 값(`action.json` 2.0)을 읽는다. 코드 기본값은 `ActionParams.Defaults`(튜닝 없음 경로, `MatchParams.cs:90`, `StandInOnBallEval.cs:20`)에서만 쓰인다. 이번 변경으로 두 경로가 다시 같아졌고, `ActionParamsTests.cs:22`(코드 기본값 = 파일 기본값 반사 비교)가 이것을 지킨다.
- 쓰는 곳은 `StandInKeeperBeat.cs:23` 하나(`gap = 거리 − AimGkReach`)이고, 순수 float 연산이다. 값은 튜닝 범위 [0, 3] 안이며 출처 칸에 `095:` 개정 기록이 있다.

### 발견

#### H
없음.

#### M
없음.

#### L
- **L6 `ActionParams.Defaults`의 `Hash`는 값과 무관한 상수다** (`ActionParams.cs:283` `0x6163_745F_6465_6661`). 튜닝 없이(`Tuning == null`) 돈 경기는 AimGkReach 1.0 → 2.0으로 결과가 달라지는데 파라미터 해시는 그대로다. 그래서 그 경로의 리플레이나 기준 해시가 「같은 파라미터」로 보이면서도 결과가 달라질 수 있다. 원래 있던 설계라 095가 새로 만든 위험은 아니다. 실경기는 파일 번들 해시(`t.Hash`)를 쓴다. 수정안(선택): 코드 기본값 해시를 필드 값으로 계산하거나, 기본값을 바꿀 때 상수를 함께 올리는 규칙을 둔다.
- **L7 v0는 목표 방향 성분만 본다** (`Toward` 266-271). 옆 방향 속도를 멈추는 시간은 계산하지 않아서, 옆으로 빠르게 달리던 선수는 도착을 여전히 조금 이르게 잡는다. 결정론과는 상관이 없다. 계획 정확도 문제라 D38 후속(096)에서 볼 거리다.
- **L8 v0 < 0 분기를 직접 고정하는 단위 테스트가 없다.** 현재는 실경기 픽스처(시드 20261142 골 44210 슬롯 3)와 `CelebrationTimingTests`·`CelebrationLiveTests` 예외 규칙으로만 덮인다. 결정론에는 영향이 없다. `RunTime`이 private이라 필요하면 계획 결과 수준의 작은 픽스처로 덮는다.

### 결론
2차 변경은 결정론·순수 C# 관점에서 문제가 없다(H0 M0 L3, 누적 H0 M0 L8). 재귀 깊이는 최대 1이고, 0 나눗셈은 로더가 막는다. 새 상태 필드는 없고 계획 출력은 이미 해시·스냅샷에 들어 있다. main 대비 해시가 바뀌므로 `Determinism` 카테고리(같은 시드 2회·체크포인트 왕복) 통과를 `--scope auto` 결과로 확인하고, 시드에 기대는 테스트는 다시 탐색할 수 있다.
