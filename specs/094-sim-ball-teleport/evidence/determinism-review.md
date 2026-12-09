# 094 결정론 리뷰 (determinism-reviewer)

- 대상: `git diff main -- Assets/_Project/MatchEngine Data/tuning` (브랜치 `feat/094-sim-ball-teleport`, 커밋 전 작업 트리, 2026-12-09)
- 기준: `.claude/rules/20-match-engine.md`
- 파일: `Ball/CarryFollow.cs`(새), `Ball/BallCommands.cs`, `Match/Stages/PhysicsStage.cs`, `Actions/DuelSystem.cs`, `Actions/DribbleState.cs`, `Actions/ActionSystem.cs`, `Actions/ActionParams.cs`, `Actions/ActionTuningIds.cs`, `Data/tuning/action.json`
- 참고로 본 테스트: `Tests/EditMode/MatchEngine/Ball/CarryFollowTests.cs`, `BallKickHeightTests.cs`, `Match/BallContinuityMeter.cs`, `BallContinuityTests.cs`

## 결론

**결정론 위반 없음.** 금지 API(Unity 참조, 시드 없는 난수, 시간·환경 값, Dictionary/HashSet 순회, 경기 내부 병렬) 없음.
`Reglue`를 지운 뒤 소유 공 위치 갱신은 체크포인트에 들어 있는 값(공 위치, 선수 위치·속도·방향, GK 다이빙 여부, 흐름 상태)과 튜닝만의 함수라
체크포인트 왕복에서 빠지는 상태가 없다. 새 할당 없음(값 타입만).

다만 **결정론과 별개로 서브스텝 순서 때문에 생기는 기능 회귀 1건(높음)**이 있다 — 아래 H1. 같은 시드에서 두 실행은 똑같이 틀리므로 Determinism 113/113은 이걸 잡지 못한다.

## 높음

### H1. 드리블 새 터치가 운반 속력 약 5 m/s 이상에서 나오지 않음 (서브스텝 순서 — 확신)
- `Actions/DuelSystem.cs:174-176` (새 터치 조건), 순서는 `Match/Stages/PhysicsStage.cs:44-46`(`k.Step()` → `OnDribble`) 와 `:75-81`(CarryFollow).
- 원인: 공은 PhysicsStage에서 **이번 서브스텝 선수 위치 기준** 운반 위치(`glue_n`)에 붙는다. 다음 서브스텝 `OnDribble`은 `k.Step()` **뒤**에 돌므로
  `glue`를 이미 한 서브스텝 전진한 선수 위치(`glue_{n+1}`)로 계산하고, 공은 아직 `glue_n`에 있다. 직선 운반이면 거리 = |v|·dt = |v| × 0.01 s.
  `act.carry.attachDist` = 0.05 m이므로 |v| > 5 m/s면 조건이 항상 거짓이다(방향 전환 중이면 더 낮은 속력에서도). 이전 `Reglue`는 PhysicsStage 안에서
  같은 서브스텝 `glue`와 비교해 풀렸기 때문에 이 지연이 없었다.
- 영향: 드리블 최고속도 `vmax × lerp(0.78, 0.92, a_Dribbling)`는 보통 5 m/s를 넘으므로, 전속력 드리블은 이격(터치)이 열리지 않고 공이 발 앞에 계속 붙는다
  → 070 FR-02·03(터치 거리·이격 중 탈취) 경로가 빠른 운반에서 사라진다. plan.md "위험: 드리블 터치가 멈춤"이 실제로 생기는 형태.
- 재현: 소유 선수가 직선으로 6 m/s 운반, `DribMinSpeed`(2) 초과, 예약 킥 없음 → `StartTouch`가 한 번도 호출되지 않는다. 4 m/s에서는 호출된다.
  (실행으로 확인하지는 않았다 — 위 식과 적분 순서 `KinematicsSystem.cs:436` `Position += Velocity * Dt`로 판단.) 측정: 092 대비 `DribbleTouches`/이격 수를 속력 구간별로 비교하면 드러난다.
- 수정안(택1, 코드는 고치지 않았다):
  1. 비교 기준을 "공이 따라가야 할 위치"로 맞춘다: `glue - o.Velocity * dt`(선수 이동분을 뺀 직전 운반 위치)와 비교하거나, 판정을 `CarryFollow.Step(...)` 결과가 `target`과 같은지(= `len ≤ relSpeed·dt`)로 바꾼다.
  2. 판정을 PhysicsStage의 CarryFollow 직후로 옮기는 대신, 그 결과 "붙음" 여부만 `OnDribble`이 읽게 한다 — 이 경우 상태가 생기므로 체크포인트·해시에 넣어야 한다(1안이 상태 없음을 유지해 더 낫다).
  3. 최소한 `attachDist`를 `vmax·dt` 이상으로 — 근본 해결 아님.
- 테스트 제안: 6 m/s·8 m/s 직선 운반 합성 장면에서 일정 시간 안에 터치가 열리는지(AC로 추가할지는 사용자 결정).

## 중간

없음.

## 낮음

### L1. 체크포인트 형식이 바뀌었는데 `MatchSnapshot.FormatVersion`(11)을 올리지 않음
- `Actions/DribbleState.cs:37-48` (`Write`/`Read`에서 bool 1바이트 제거), `Match/Replay/StateCheckpoints.cs:24`.
- 스냅샷은 메모리 전용(세이브에 안 들어감)이라 실제 오독 경로는 없다. 다만 이전 스펙들(4~11)은 섹션 형식이 바뀔 때마다 올렸고,
  빌드 간 스냅샷 바이트를 비교·캐시하는 도구가 생기면 버전 검사(`MatchSim.cs:414`)가 형식 차이를 못 잡는다. 수정안: 12로 올리고 주석에 "094 DribbleState.Reglue 제거".

### L2. 측정 전용 튜닝이 시뮬 튜닝 묶음에 들어감 (정보)
- `act.ball.vPhys`·`act.ball.trajEps`는 시뮬이 읽지 않는데 `ActionParams`·`action.json`에 있어 튜닝 해시(`TuningBundle`)에 포함된다. 값만 바꿔도 경기 결과는 같지만 튜닝 해시가 바뀐다.
  결정론 문제는 아니다. 스펙 FR-06이 이렇게 정했으면 그대로 두면 된다.

## 확인한 항목 (문제 없음)

- **체크포인트 왕복**: 소유 공 갱신 입력 = `ball.Position`(BallState), 선수 `Position·Velocity·Facing`(운동학 섹션), `Keepers.IsBusySlot`(GK 섹션), `Flow` 상태·`RestartTaker`, `InOwnBox`(위치 함수), 튜닝 `CarryRelSpeed`.
  모두 체크포인트·튜닝에 있다. `DribbleState`는 `Owner·Open`+열린 동안 필드만 남고, 붙음 여부는 공 위치에서 다시 계산된다. 해시(`AddTo`)와 직렬화 필드 목록이 일치한다.
- **`ControlledBallPosition`이 순수해짐**: 이전에는 조회 함수가 `_d.Reglue`를 바꿨다(호출 순서 의존). 이제 `_d`를 읽기만 한다 — 개선.
- **CarryFollow 수치**: `len ≤ max`면 목표를 그대로 반환하므로 붙은 뒤 Z = 반지름이 정확히 유지되고(`BallCommands.Kick`의 `GroundEps` 비교가 흔들리지 않음), `len > max > 0`일 때만 나눗셈 — 0 나눗셈 없음. `relSpeed` 하한 0.5(튜닝 min). float만 쓰고 double 혼용 없음. 누적 합산 없음.
- **Kick 높이 판정** (`BallCommands.cs:46-48`): 지면 아래 보정 뒤의 `pos`로 판정, `GroundEps`(1 mm)는 float 비교 허용치로 밸런스 상수가 아님 — 코드 상수로 둔 것 타당. Air/Rolling 분기에 따라 이벤트 위치(`s.Position`)가 기록되므로 리플레이 재현 가능.
- **TransferPossession 높이 유지** (`ActionSystem.cs:677-679`): 현재 공 높이·반지름 중 큰 값, 결정적. `TakeControl`이 전이 이벤트를 남긴다.
- **GK 손 보유**: 골라인 제한을 따라가기 결과에도 다시 적용(`PhysicsStage.cs:79`) — 순서 고정, 결정적. 다이빙 GK(`KeeperHoldStep`)·데드볼 키커(재시작 지점) 분기는 변경 없음.
- **이벤트 로그**: 소유 공의 서브스텝 위치 변화는 원래도 이벤트가 아니라 30 Hz 기록·체크포인트로 재현되는 연속 상태다. 새로 생긴 "기록 안 되는 이산 상태"는 없다(오히려 `Reglue` 이산 상태가 사라짐).
- **밸런스 상수**: 새 값 4개는 `action.json`(출처·[제안] 태그)에 있다. `BallCarryOffset`(0.45)·`KeeperHoldStep`(0.15)은 기존 코드 상수로 이번 변경 범위 밖.
- **테스트 코드**: `BallContinuityTests.Runs()`의 `Parallel.For`는 시드가 다른 경기 4개를 나눠 돌리는 것(규칙상 허용), 각 경기가 자기 `sim`·`meter`를 갖고 결과는 인덱스 슬롯에 쓴다. 공유 정적 상태는 `ActionParams.Defaults`(읽기 전용)뿐. `BallContinuityMeter.Segments`(Dictionary)는 `TryGetValue` 조회만 하고 순회하지 않는다.

---

## 2차 (2026-12-09, 1차 뒤 추가 변경분)

- 대상: 같은 `git diff main -- Assets/_Project/MatchEngine Data/tuning`. 1차 뒤 바뀐 것: `CarryFollow.IsAttached`, `MatchSnapshot.FormatVersion` 12, `TransferPossession` 높이 유지, `DuelSystem` 이격 중 GK 회수·탈취 위치·태클 이벤트 높이, `ActionSystem.IsLockedFor` + 이격 탈취 잠금, `UtilityDecisionStage.IsAerialChaser`, 튜닝 `act.carry.relSpeed` 3 → 5.

### 결론 (2차)

**결정론 위반 없음. 1차 H1·L1은 해소됐다.** 새 금지 API·할당·상태 없음. 새 상태 필드가 없으므로 체크포인트 형식은 12 그대로 충분하다.
RNG 소비 순서는 바뀌지 않는다(아래 2-5). 경기 결과가 바뀌는 행동 변경은 있지만 모두 체크포인트·해시에 있는 값만의 함수라 같은 시드에서 같다.
남은 것은 낮음 2건(테스트 상수와 튜닝 불일치, 감지·배치 위치 불일치)과 정보 1건(틱 캐시 시점 이동)이다.

### 반영 확인

- **H1 해소** — `Ball/CarryFollow.cs` `IsAttached`, `Actions/DuelSystem.cs:174-176`. 비교 위치 = `glueNow − v·dt`. 운동학 적분은 속도를 먼저 갱신하고 `Position += Velocity·Dt`(`KinematicsSystem.cs:436`, `MotionSolver.cs:145`, 오류 보정 `:526`도 같은 형태)이므로,
  직선 운반에서 직전 운반 위치를 정확히 되돌린다(float 반올림 수준 차이만). 속력과 무관하게 붙은 공을 붙었다고 본다. `o.Velocity`는 PhysicsStage `CarryFollow.Step`이 쓰는 값과 같다(같은 서브스텝 `k.Step()` 뒤 상태).
  남는 한계(결정론 문제 아님): 방향 전환분(`0.45 m × Δfacing`)과 접촉 밀어내기(`ApplyContact`·분리)는 빼지 않으므로, 서브스텝당 약 0.11 rad(≈ 11 rad/s) 넘게 도는 순간이나 밀린 서브스텝에서는 그 서브스텝만 "안 붙음"이 된다. 일시적이라 터치가 영영 안 나오지는 않는다.
- **L1 해소** — `StateCheckpoints.cs:24` 12, 주석에 094 사유.

### 낮음 (2차)

#### L3. `CarryFollowTests`가 튜닝 기본값과 다른 relSpeed(3)를 하드코딩 (확신)
- `Tests/EditMode/MatchEngine/Ball/CarryFollowTests.cs:10` `Rel = 3f` (`:87` `[TestCase(3f)]` 포함). 튜닝은 이제 `act.carry.relSpeed` = 5(`ActionParams.cs`·`action.json` 서로 일치).
- `CarryFollow.Step`은 `relSpeed`를 인자로 받는 순수 함수라 테스트는 계속 통과하지만, AC-03 "≤ v_carry_rel"을 **실제 튜닝 값**으로 검증하지 않는다. spec.md FR-04·AC-03 본문의 [제안: 3 m/s]도 5로 바뀐 근거(FR-08 지표 보호)를 반영해야 스펙·플랜·코드가 일치한다.
- 수정안: 테스트 상수를 `ActionParams.Defaults.CarryRelSpeed`로 읽고, spec.md·plan.md·tasks.md의 3 m/s 표기를 5 m/s(출처·날짜)로 갱신.

#### L4. 이격 중 GK 회수·탈취: 감지는 굴림 예정 위치(`bp`), 배치·이벤트는 실제 공 위치(`ball.Position.XY`) (확신, 영향 작음)
- `Actions/DuelSystem.cs:111-116`(`KeeperAt(ctx, owner, bp)` → `KeeperClaim(..., ball.Position.XY)`), `:120-147`(`NearestOpponentAt(ctx, owner, bp)`·TTI `bp` → `Steal(..., ball.Position.XY)`).
- `OnDribble` 시점의 `ball.Position`은 직전 서브스텝 굴림 위치이고 `bp`는 이번 서브스텝 굴림 위치라 둘은 굴림 속력 × 0.01 s(10 m/s면 0.1 m)만큼 다르다. 컨트롤 반경 경계에서 "이번 위치로는 반경 안이라 판정했는데, 공을 놓는 곳은 반경 밖" 같은 사소한 불일치가 생긴다. 결정적이며 기능상 문제는 아니다(바뀐 의도 = 궤적 위 위치에 이벤트를 남김, FR-02).
- 수정안(선택): 일관성을 원하면 감지도 `ball.Position.XY`로 하거나, 그대로 두고 주석에 "감지는 다음 위치, 배치는 현재 위치"라고 적는다.

### 정보 (2차)

#### I1. 잠금으로 탈취 판정을 건너뛰면 틱 캐시(`_a.Refresh`) 스냅샷 시점이 늦어질 수 있다
- `ActionSystem.cs:124-127` `Refresh`는 틱마다 **처음 호출된 서브스텝**의 선수 위치·속도·TTI를 `World`에 담는다. `DuelSystem.cs:124`의 `_a.Refresh(ctx)`는 잠금일 때 호출되지 않으므로, 같은 틱 뒤쪽 소비자(StartTouch·태클·몸싸움 등)가 더 늦은 서브스텝 상태로 캐시를 만든다.
- 결정론에는 문제없다: 같은 입력이면 같은 서브스텝에서 처음 호출되고, `_worldTick`은 복원 때 `long.MinValue`로 초기화(`:759`)되며 체크포인트는 틱 시작 시점이라 복원 실행도 같은 서브스텝에서 다시 만든다. 다만 "잠금 여부가 같은 틱 다른 판정의 입력 시점을 바꾼다"는 숨은 결합이 생겼다(원래 있던 구조 — 이번 변경으로 조건이 하나 늘었을 뿐).

### 확인한 항목 (2차, 문제 없음)

- **2-5 RNG 소비 순서 변화 없음**: 이격 탈취 판정은 RNG를 그 자리에서 뽑지 않는다. `_d.StealU`는 `StartTouch`에서 판정 유무와 무관하게 터치마다 1회 뽑는다(`DuelSystem.cs:205` "판정이 없어도 소비"). 잠금으로 `ch = -1`이 돼도 액션 RNG 호출 수·순서는 같다. 잠금 값(`_lockUntil`·`_lockOwner`)은 092부터 해시(`ActionSystem.cs:724`)·직렬화(`:739`·`:754`)에 있다. `_d.Contested`를 세우지 않아 다음 서브스텝에 다시 보는 것도 `_d` 체크포인트 필드만으로 재현된다.
  잠금은 `_lockOwner`가 아닌 **모든** 슬롯에 같게 걸리므로 "가장 가까운 후보만 잠금 검사, 두 번째 후보는 안 봄"이 결과를 비대칭으로 만들지 않는다(소유자가 잠금 주인인 일반 경우). `IsLockedFor`는 읽기 전용, 기존 `Resolve`의 검사(`:572`)와 같은 식.
  진단 카운터(`StealChecks`·`StealProbSum` 등)는 덜 늘어나지만 측정용이고 해시 대상이 아니다.
- **2-3 TransferPossession 높이**: 1차에서 확인한 그대로. `max(현재 높이, 반지름)`, `TakeControl`이 전이 이벤트에 위치를 남긴다.
- **2-4 태클 이벤트 높이** (`DuelSystem.cs:594`): `owns`일 때 실제 공 높이. 이벤트 위치 Z가 바뀌므로 이벤트 로그 해시 값은 main과 달라지지만 같은 시드 두 실행은 같다. 이벤트에 남으므로 리플레이 재현 가능.
- **2-6 `IsAerialChaser`**: `_aerialChase.IsChaser(s)`를 그대로 돌려주는 읽기 전용 접근자. 시뮬 경로에서 호출하지 않으면 영향 없음.
- **2-7 `act.carry.relSpeed` = 5**: 값은 JSON(출처·[제안] 태그)에 있고 `ActionParams` 기본값도 5로 일치. `min 0.5`라 `CarryFollow.Step`의 `max > 0` 전제 유지.
- **금지 API·할당**: 추가 변경분에 Unity 참조·시간·난수·컬렉션 순회·병렬 없음. `IsAttached`·`IsLockedFor`는 값 타입 연산만.
