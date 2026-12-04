# 060 골 세리머니 — 결정론·순수 C# 리뷰

- 리뷰 대상: `git diff main` (커밋 전) + 새 파일 `MatchEngine/Runtime/Match/Celebration/*.cs`
- 기준: `.claude/rules/20-match-engine.md`, `.claude/rules/10-csharp.md`
- 리뷰어: determinism-reviewer (2026-11-26)
- 코드는 수정하지 않았다.

## 결론

**H(비결정) 발견 없음.** 금지 API(Unity·`System.Random`·시간·`Parallel`/`Task`)는 없고, 선택 난수는 `RngStreams.DeriveSeed(seed, Celebration, goalIndex)`로 Reseed한 전용 `SeedRng`만 쓴다. 진행 흐름(`DecisionRng`·`RefereeRng`·`FlowRng`·GK·Action)에서 뽑는 곳은 없다. 세리머니 상태(`AssistTracker`·`CelebrationPlan`·`_viaDone`)는 Write/Read/AddTo 세 곳이 필드 순서까지 맞는다. 틱·골당 경로에서 GC 할당은 찾지 못했다. 정합성(M)과 테스트 공백, 하드코딩 상수는 아래에 있다.

## 요청 항목별 답

1. **스냅샷·해시 누락**: 없음.
   - `CelebrationRuntime`: `Memory`·`Plan`·`_viaDone` 전부 직렬화·해시. `_rng`는 골마다 `(Seed, GoalIndex)`로 Reseed하고 `BeginGoal` 안에서만 쓰니 스냅샷이 필요 없다(GoalIndex는 들어간다). `_world`·`_planner._order/_key`·`_sel._aw/_dw`는 골 틱 안 스크래치라 빠져도 된다.
   - `AssistTracker`: `_lastPasser`·`_trailed`·`_goalsFor`·`GoalIndex`·`_prevCount`·`_prevPlayer/_prevAction`(카운트까지) 모두 들어간다.
   - `CelebrationPlan`: Clear/AddTo/Write/Read 필드 목록이 같다. 슬롯 22개도 전부 들어간다.
   - 해시에 들어가면 안 되는 것: 없음. Catalog는 불변이고 `MatchTuning.Hash`에 들어간다. `_goalsFor`는 읽는 곳이 없는 죽은 상태라 해시가 결과와 무관한 값을 품는다(L5).
2. **순회·동률·float 누적**: 문제 없음. 모든 루프가 슬롯·인덱스 오름차순 고정 배열이고, `SortByKey`는 안정 삽입 정렬 + (키, 슬롯) 동률 처리라 전순서다. 가중 합(`PickAction`·`PickDestination`·`PickOther`·`PickReaction`·`PickWeighted`)은 인덱스 순서 고정이다. `Dictionary`/`HashSet` 순회는 로드 때 중복 검사(`ids`)뿐이고 결과에 영향이 없다. `ReadMultipliers`의 `mo.Members` 순회는 키별 대입만 하므로 순서와 무관하다.
3. **GC 할당**: 틱 경로(`Observe`·`TryDecide`)와 골당 경로(`BeginGoal`→`Plan`→`Emit`) 모두 할당 0으로 본다. LINQ·람다·boxing·문자열 연결 없음. `PickOther`는 `stackalloc`, `PickWeighted(float[])`는 Span 변환이라 할당이 없다. `Catalog.Actions`가 `IReadOnlyList` 인터페이스 인덱서라 가상 호출만 있다. 문자열 연결은 로드 때 예외 메시지에만 있다.
4. **EmitAs의 Observe 위치**: 결정론적이다. 경기 하나는 단일 스레드이고, 방출 순서는 단계 순서와 상태로 정해지니 두 실행에서 같다. 단, 관찰 순서는 **방출 순서**이고 로그는 `CompareKey`(Tick→Substep→Stage→Order)로 **다시 정렬**된다. 두 순서는 다를 수 있다(L1). 체크포인트는 틱 경계(대기열 빈 상태)에서만 찍고, `Restore`는 로그를 다시 방출하지 않고 스냅샷의 `Memory`를 쓰므로 재시뮬도 같다. `Fail`의 `Publisher.Clear()`는 이미 관찰한 이벤트를 버리지만, 경기가 거기서 끝나니 영향이 없다.
5. **진행 난수·금지 API**: 없음. `File.ReadAllText`(`CelebrationCatalog.LoadFile`)는 로드 때만 쓰고, 기존 `TuningLoader`와 같은 방식이다.
6. **FormatVersion 9**: 충분하다. Flow 섹션 안 DeadBall 레이아웃이 바뀌었으니(bool + 페이로드) 올리는 게 맞다. 주석도 갱신됐다. 세리머니 데이터 유무가 다르면 `DeadBallFlow.Read`가 예외를 던진다(좋음). 카탈로그 내용이 다를 때(Hash 불일치)는 `Restore`가 검사하지 않는다. 다만 이건 다른 튜닝에도 있던 기존 공백이다(L10).

## 발견

### M1 — VAR로 취소된 골이 경기 기억에 남는다 (정합성, 결정론은 유지)
- `MatchEngine/Runtime/Match/Celebration/AssistTracker.cs:80-83`, `CelebrationRuntime.cs:54-55, 113`, `Flow/MatchFlow.cs:179-184`(`DisallowGoal`)
- 이유: `OnGoal`이 `_trailed[1-scoringTeam] = true`, `_goalsFor`, `RememberAction`을 골 틱에 반영한다. `DisallowGoal`은 점수만 되돌리고 기억은 되돌리지 않는다.
- 재현: 0-0에서 A팀 골(VAR 취소) → `_trailed[B] = true`. 나중에 B팀이 1-0 골을 넣으면 `Classify`에서 d=1, `TrailedEarlier`=true가 되어 `Leveler`(역전골)로 분류된다. 한 번도 뒤진 적 없는데 폭발 확률이 붙는다. 두 실행은 같지만 스펙 FR-20 의미와 다르다. 취소된 골의 동작도 다음 골의 반복 배수(FR-14)에 들어간다. 이건 의도일 수도 있다.
- 고칠 방향: `CelebrationRuntime`에 골 취소 훅을 둔다(`DisallowGoal`에서 호출). 직전 골의 `_trailed` 변경을 되돌리거나, `_trailed`를 "인정된 스코어 이력"으로만 갱신한다. 반복 배수에 취소 골을 넣을지는 스펙에서 정한다. GoalIndex 소비는 지금 그대로 둔다(재시뮬 안정성).

### M2 — 테스트 공백: 세리머니 도중 스냅샷 복원, `Reseed` 등가
- `Tests/EditMode/MatchEngine/Celebration/CelebrationDeterminismTests.cs:48-62`, `Core/Runtime/Random/SeedRng.cs:31-40`
- 이유: `ResumeFromSnapshot_SameGoalSamePlan`은 **골 전** 스냅샷(`goalTick - 50`)에서만 복원한다. 그래서 `Plan`(Active)·`_viaDone`·`Memory`(골 뒤)의 Write/Read 왕복이 검증되지 않는다. `Restore` 안의 StateHash 대조가 있어도, 세리머니 단계 중 스냅샷을 실제로 복원하는 경로가 테스트에 없다. Core의 `Reseed`도 `new SeedRng(seed)`와 같은 상태인지 확인하는 테스트가 없다(Core 변경).
- 고칠 방향: (a) `goalTick < snap.Tick < goalTick + CelebrationTicks`인 스냅샷에서 복원해 로그 해시·StateHash를 대조하는 테스트를 넣는다(경유점 있는 골이면 더 좋다). (b) `SeedRng_Reseed_EqualsNewInstance`처럼 여러 시드로 `SaveState()` 동일을 보는 테스트를 넣는다. (c) `SelectionRng_NeverDrawsFromProgressStreams`에 GK(`Keepers`)·Action 흐름 상태 비교도 추가한다(지금은 판단·심판·진행 3개만 본다).

### M3 — 코드에 박힌 밸런스·동선 상수 (규칙 "밸런스 상수는 Data/ 또는 Tuning 한 곳")
- `CelebrationRuntime.cs`: 79 (리더십 기본 50f), 223 (+0.2 s 정지 여유), 240 (`RingMax + 0.3f`), 245 (속도² 4f 예측 임계), 246 (예측 상한 1.5 s), 258·271 (남은 시간 하한 0.3 s), 285 (`ViaRadius 0.6`·`ArriveRadius 0.25`), 311 (`r + 1f`), 315 (`KeepOutBuffer 0.5`)
- `CelebrationPlanner.cs`: 58 (`RingAngles`), 59-60 (골문 반폭·페널티 박스 치수. 피치 정의와 중복), 191 (만남 지점 0.5), 227·230·231 (골망 판정 1.0/1.5/0.5 m), 389 (합류 간격 0.3 s × k), 425 (위로 거리 0.8 m), 458 (부상 도우미 거리 1.2 m), 490 (GK 조깅 전환 3 m), 502 (`RingMax + 1.5f`), 602 (`+0.3f`)
- 이유: 결정론 문제는 아니다. 튜닝 해시(`Catalog.Hash`)에 안 들어가 튜닝 변경 추적 밖에 있다. 골문·박스 치수는 `Pitch`와 따로 놀 수 있다.
- 고칠 방향: 동선 수치는 `060-celebrations.json`(movement/teammates/bounds)으로 옮겨 Hash에 넣는다. 골문·박스 치수는 기존 피치 정의를 쓴다. 물리 상수에 가까운 것(도→라디안, 0.70710678)은 그대로 둬도 된다.

### L1 — 어시스트 기억은 방출 순서, 로그는 정렬 순서
- `MatchContext.cs:116` (`Celebration?.Observe(in e)`), `Events/EventPublisher.cs:45-57`, `Events/SimEvent.cs:59-66`
- 이유: 로그는 Substep이 Stage보다 먼저 오게 정렬된다. 늦은 단계가 이른 Substep 이벤트(예: 소유 변경·가로채기)를 내면, `Observe`가 본 순서와 로그 순서가 바뀔 수 있다. 결정론은 유지된다. 하지만 로그만으로 어시스트를 다시 계산하는 쪽(015 스탯, 하이라이트 라벨)과 결과가 갈릴 수 있다.
- 고칠 방향: 지금은 그대로 두되 주석에 "방출 순서 기준"이라고 명시한다. 015 연결 때 Flush 이후(정렬 순서) 관찰로 옮길지 정한다. 그때 골 틱 같은 틱 이벤트의 반영 시점도 같이 정해야 한다.

### L2 — 합류자가 읽는 득점자 `_viaDone`이 슬롯 순서에 따라 한 틱 늦다
- `CelebrationRuntime.cs:234, 263`
- 이유: 판단 단계는 슬롯 오름차순이다. 득점자 슬롯 < 합류자 슬롯이면 이번 틱 값을, 반대면 지난 틱 값을 본다(결정 LOD로 득점자가 이번 틱 판단 대상이 아니면 더 오래된 값). 결정론은 유지되지만, 홈·원정이나 슬롯 배치에 따라 합류 시작이 1틱 달라진다.
- 고칠 방향: `_viaDone` 갱신을 판단 단계 앞(틱 시작 한 번, 전 슬롯)으로 분리하거나 "지난 틱 값만 읽는다"로 통일한다.

### L3 — 동작 수 64개 초과 시 제외 비트가 겹친다
- `CelebrationSelector.cs:63, 93, 105-106`, `CelebrationPlanner.cs:113`
- 이유: C#의 `1UL << i`는 i를 6비트로 마스크한다. 동작이 65개가 되면 64번과 0번이 같은 비트가 된다. 현재 데이터는 12개다.
- 고칠 방향: `CelebrationCatalog.Validate`에 `actions.Count <= 64` 검사를 넣는다.

### L4 — 부상 도우미 각도 배열 범위 초과 가능
- `CelebrationPlanner.cs:457` (`RingAngles[i]`, 합류자 쪽 383은 `% Length`가 있다)
- 이유: `injury.helpers` 최대가 6을 넘으면 `IndexOutOfRangeException`이 나서 경기가 Fail된다. 현재 데이터는 [1, 2]이고, `ScorerInjured`는 아직 연결 전이라 항상 false다.
- 고칠 방향: `% RingAngles.Length`를 쓰거나 로드 검사로 상한을 둔다.

### L5 — `_goalsFor`는 쓰기만 하고 읽지 않는다
- `AssistTracker.cs:20, 80-81, 114/122/130`
- 이유: 결과에 영향 없는 상태가 스냅샷·해시에 들어간다. 해롭지는 않다.
- 고칠 방향: 지우거나 M1 수정(취소 골 되돌리기)에 쓴다.

### L6 — 쓰지 않는 상수 `FollowRadius`
- `CelebrationRuntime.cs:285` — 지운다.

### L7 — `Reseed`가 생성자 코드를 복제한다
- `Core/Runtime/Random/SeedRng.cs:19-27, 31-40`
- 이유: 둘 중 하나만 고치면 `Reseed`가 `new SeedRng`와 달라진다.
- 고칠 방향: 생성자가 `Reseed(seed)`를 부르게 하고, M2(b) 테스트를 붙인다.

### L8 — 해시에 세리머니 유무 표시가 없다
- `Flow/DeadBallFlow.cs:285-289` (Write는 bool을 쓰지만 AddTo는 안 쓴다)
- 이유: Read가 유무 불일치에 예외를 던지니 실제 위험은 없다. 대칭을 위해 `h.Add(_ctx.Celebration != null)`를 넣을지 정한다. 넣으면 세리머니 없는 경기의 기존 StateHash가 바뀐다는 점을 고려한다.

### L9 — `AssistTracker.Read`에 `_prevCount` 범위 검사가 없다
- `AssistTracker.cs:124-125` — 손상된 스냅샷이면 `IndexOutOfRange`가 난다. `0 <= n <= MaxRemembered` 검사 뒤 `FormatException`으로 바꾼다.

### L10 — 새 경기 입력이 재현 식별에 들어가는지
- `MatchSetup.cs:125-130` (`PersonalCelebration`·`FormerClubPlayerIds`·`ImportantMatch`), `Replay/StateCheckpoints.cs`
- 이유: 이 값들은 이벤트 로그를 바꾼다. 지금은 setup 해시·직렬화가 없어서(`MyPlayerId`·`Importance`와 같은 상태) 문제가 드러나지 않는다. 세이브·리플레이 헤더가 생기면(022) 빠지기 쉽다. `Restore`는 카탈로그 Hash 일치도 확인하지 않는다(기존 튜닝과 같은 공백).
- 고칠 방향: 022 스펙에 "경기 입력 직렬화에 060 필드 3개 포함"을 남긴다. 필요하면 스냅샷 헤더에 `MatchTuning.Hash`를 넣는다.

### 참고 (결정론 외, 의심)
- `CelebrationPlanner.cs:364-370`: 두 번째 정렬(도착 시각)에서 키가 같으면 슬롯 번호로 정해진다. 첫 정렬의 "어시스트 우선" 순위는 동률에서 유지되지 않는다. 의도 확인이 필요하다.
- 스냅샷마다 `Plan` 22슬롯(약 1.1 KB)이 늘 기록된다. `CheckpointMode.All`이면 체크포인트 수만큼 늘어난다. 기록만 해 둔다.

## 조치 (2026-11-26, T11)
- **M1** 고침: `MatchFlow.DisallowGoal` → `CelebrationRuntime.OnGoalDisallowed` → `AssistTracker.UndoLastGoal`(직전 골이 바꾼 "뒤진 적 있음"·직전 동작을 되돌림, 골 순번은 그대로 — 재시뮬 안정). 되돌림 상태(`_trailedBefore`·`_undo*`)도 스냅샷·해시에 넣었다.
- **M2** 고침: `ResumeFromMidCelebrationSnapshot_SameLogAndState`(세리머니 단계 안 스냅샷 복원 → 계획 활성 확인 + 로그·상태 해시 동일), `SeedRng_Reseed_EqualsNewInstance`, 진행 난수 분리 테스트에 액션 난수 추가. GK 난수(`GoalkeeperSystem.Rng`)는 internal이라 직접 비교 못 함 — 같은 시드 2회·스냅샷 복원 해시가 간접으로 덮는다.
- **M3** 고침: 동선 보조 값 21개를 `060-celebrations.json` `motion`으로, 골문·박스 치수를 `geometry`로 옮겨 `Catalog.Hash`에 넣었다(피치 정의에는 길이·폭만 있음). 도→라디안·대각 0.7071은 그대로.
- **L3** 고침: 동작 64개 초과 로드 실패. **L4** 고침: 각도 인덱스 나머지 연산(`Angle(i)`). **L5** 고침: `_goalsFor` 삭제. **L6** 고침: 상수 삭제. **L7** 고침: 생성자가 `Reseed` 호출. **L9** 고침: `_prevCount` 범위 검사 → `FormatException`.
- **L1** 주석만(방출 순서 기준 명시, 015 연결 때 결정). **L2**·**L8** 그대로(결정론 유지, 1틱 차이·대칭 문제). **L10** → 022 스펙 메모로 남긴다(T21).
- 참고 항목(도착 시각 재정렬 동률): 의도대로 둔다 — 어시스트 동료는 "포함" 우선, 정면 자리는 먼저 닿는 선수.
- 확인: Celebration 테스트 + `LiveGoalSequenceTests`·`GoalNetSequenceTests` 94/94 통과.

## T10b 재리뷰 (2026-12-04)

- 리뷰 대상: 커밋 안 된 작업 트리 `git diff` — `CelebrationRuntime.cs`(합류자 상태 `_phase`, `SideOf`·`FreeSide`·`CrowdedBeside`·`StandingJoinerAheadCap`, `TooClose` 합산), `CelebrationCatalog.cs`(`BesideStep`), `StateCheckpoints.cs`(FormatVersion 10), `Data/celebration/060-celebrations.json`(`motion.besideStep`)
- 기준: `.claude/rules/20-match-engine.md`, `.claude/rules/10-csharp.md`, plan.md "개정 — 합류 배치 단순화"
- 리뷰어: determinism-reviewer. 코드는 수정하지 않았다.

### 결론

**H(비결정) 발견 없음.** 금지 API(Unity·`System.Random`·시간·`Parallel`/`Task`·`Dictionary` 순회)는 새 코드에 없다. `_phase`는 Write/Read/AddTo 세 곳에 같은 순서로 들어가고, FormatVersion 10 검사(`MatchSim.cs:414`)가 옛 스냅샷을 막는다. 같은 틱 안에서 다른 슬롯의 `_phase`를 읽는 순서 의존은 있지만 순서 자체가 고정(슬롯 오름차순 + 결정 LOD 스케줄)이라 두 실행은 같다. 틱 경로 새 할당 없음. 아래는 정합성(L)과 보완 항목이다.

### 요청 항목별 답

1. **같은 틱 판정 순서 의존**: 결정론적이다. `_phase`를 바꾸는 곳은 `TryDecide`(`CelebrationRuntime.cs:298-309`), `BeginGoal`(118), `Read`(602)뿐이다. `TryDecide`의 호출 경로는 `UtilityDecisionStage.cs:186` 슬롯 0→21 루프 → `StandInOnBall.cs:139/242` 하나뿐이다(평가기·프레젠테이션에서 미리보기 호출 없음). 그래서 한 틱 안에서 슬롯 o의 `_phase`는 "o < s이고 이번 틱 판단 대상(`_due`)이면 이번 틱 값, 아니면 마지막으로 판단한 틱의 값"으로 언제나 같은 규칙으로 정해진다. 위치·속도는 판단 단계 중에 바뀌지 않는 지난 틱 상태(`SlotState`)를 읽는다. 순서 비대칭은 L1에 적었다.
2. **스냅샷·해시**: 빠진 것 없음. `_phase`(22바이트)가 `_viaDone`과 짝으로 직렬화·해시된다(595/602/609). `BesideStep`은 `Pos()` 필수 로드 + `ComputeHash`에 들어간다(Catalog 304·479). 새 함수들은 상태를 갖지 않는다(지역 변수만). `Add(bool)`과 `Add(byte)`는 같은 바이트(0/1)를 넣으므로 골 없는 경기의 StateHash는 그대로고, 세리머니가 있는 경기만 바뀐다(Beside=2, 의미 변경). 버전 상향이 맞다 — 바이트 길이는 같아서 버전을 안 올렸으면 v9 스냅샷이 오류 없이 다른 의미로 읽혔을 것이다.
3. **틱당 할당**: 없음. `Vec2`·`Decision`은 값 타입, `ref readonly` 접근, LINQ·람다·boxing·문자열 없음. `Kinematics.Profile(s)`도 기존 경로와 같다.
4. **부동소수 합산 순서**: `TooClose`의 `push` 합(416-426)은 고정 배열 슬롯 오름차순 단일 스레드 합이라 순서가 고정이다. `FreeSide`의 회전 반복(474-489)도 반복 횟수·순서가 고정이다. `float`만 쓰고 `double` 섞임 없음(`DMath.Sqrt`·`DMath.Abs`는 기존 래퍼).
5. **금지 API**: 런타임 코드에는 없음. `CelebrationDumpTests.cs`의 `Environment.GetEnvironmentVariable`은 `[Explicit("진단")]` 테스트 안이라 규칙 대상이 아니다.

### 발견

#### L1 — `FreeSide`는 앞 슬롯은 이번 틱, 뒤 슬롯은 지난 판단 값을 본다 (결정론 유지)
- `CelebrationRuntime.cs:480`(`FreeSide`, 모든 슬롯의 `_phase` 조회), `505`(`CrowdedBeside`, `o < s`만)
- 이유: 같은 득점자의 합류자 A(슬롯 3)·B(슬롯 7)가 같은 틱에 득점자 곁에 닿으면, A가 Beside로 바뀐 것을 B의 `FreeSide`는 바로 보지만 반대 경우(A가 B를 피할 때)는 한 결정 주기 늦게 본다. 결정 LOD로 o가 이번 틱 판단 대상이 아니면 더 오래된 값이다. 재현: 홈/원정만 바꾼 같은 상황에서 합류 자리가 1틱(0.1 s) 늦게 비켜진다. 같은 입력 두 실행은 같다. 기존 L2(`_viaDone`)와 같은 종류다.
- `CrowdedBeside`는 "슬롯 큰 쪽이 비킨다"로 의도적으로 `o < s`만 보므로 이번 틱 값과 섞이지 않고 일관된다(좋음). 다만 o가 이번 틱에 Approach/Alongside→Beside로 막 바뀌었으면 s가 같은 틱에 바로 비키고, o가 이번 틱 판단 대상이 아니면 다음 판단까지 기다린다 — 역시 결정론적.
- 고칠 방향: 지금 그대로 두어도 된다. 대칭이 필요하면 판단 루프 전에 `_phase` 사본(지난 틱 값)을 한 번 찍어 `FreeSide`·`CrowdedBeside`가 사본만 읽게 한다(사본은 틱 시작에 다시 만들 수 있어 스냅샷 불필요).

#### L2 — `Read`가 `_phase` 값 범위를 검사하지 않는다
- `CelebrationRuntime.cs:602`
- 이유: 손상된 스냅샷에서 3 이상이 들어오면 `switch`(298)에 해당 case가 없어 영원히 전이하지 않고, ①의 목표 계산으로 떨어진다. 예외 없이 다른 궤적이 나온다. 정상 경로에서는 생기지 않는다.
- 고칠 방향: `> Beside`이면 `FormatException`(기존 L9 `_prevCount` 검사와 같은 방식).

#### L3 — 코드에 박힌 수치 2개
- `CelebrationRuntime.cs:474` — `FreeSide` 최대 회전 횟수 `6`. 합류자 수 상한과 묶인 값인데 데이터 밖이다. 합류자가 7명 이상 한 득점자에 붙으면 빈자리를 못 찾고 마지막 방향을 그대로 쓴다(결정론은 유지).
- `CelebrationRuntime.cs:291` — 합류 원 반지름 `0.5f * (RingMin + RingMax)`가 `CelebrationPlanner.cs:426`과 같은 식을 따로 계산한다. 한쪽만 고치면 계획 자리와 런타임 자리가 어긋난다.
- epsilon(`1e-3f`·`1e-4f`)과 기존 `0.5f`(432·438, 무리 중심 거리 임계)는 수치 안정용이라 그대로 둬도 된다.
- 고칠 방향: 반지름은 Catalog에 계산 속성(예: `JoinRing`) 하나로 두고 양쪽이 쓴다. 회전 상한은 `teammates` 합류자 최대 수에서 파생하거나 JSON으로 옮긴다.

#### L4 — T10b 상태 전이를 덮는 결정론 테스트가 명시되지 않았다
- `Tests/EditMode/MatchEngine/Celebration/CelebrationDeterminismTests.cs`(변경 없음)
- 이유: 기존 `ResumeFromMidCelebrationSnapshot_SameLogAndState`가 세리머니 중 스냅샷 복원을 보지만, 그 스냅샷 시점에 `_phase`가 Alongside/Beside인 합류자가 있는지는 보장되지 않는다. `_phase` Write/Read 왕복 누락이 생기면 이 테스트로 잡힌다는 보장이 없다.
- 고칠 방향: 복원 시점을 "어떤 합류자가 Beside인 틱"으로 고르거나(테스트에서 `Plan`·상태를 보고 선택), 여러 시점(cut 이후 0.5 s 간격)에서 복원해 StateHash·로그 해시를 대조한다.

### 참고 (결정론 외, 의심)
- `CelebrationRuntime.cs:308`: Beside → Alongside는 득점자 속도가 `JogSpeed`를 넘을 때만이다. 득점자가 `JoinPartnerStill`~`JogSpeed` 사이로 걸어서 멀어지면 Beside 합류자는 계속 서 있고 Approach로 돌아가지 않는다(옛 `_joined`도 같은 고정 동작). 의도 확인이 필요하다.
- `CelebrationRuntime.cs:314-315` ↔ `524-541`: `CrowdedBeside`로 반걸음 걷는 합류자는 속도가 `JoinPartnerStill`을 넘을 수 있어, 그동안 득점자의 `StandingJoinerBeside`·`StandingJoinerAheadCap` 대상에서 빠진다. 득점자가 그 틱에 다시 걸어갈 수 있다. 판정 결과는 결정론적이지만 플랜 의도(득점자 정지)와 어긋나는지 확인할 것.
- 이벤트 로그: `_phase` 전이는 이벤트로 남지 않는다. 스냅샷에 있고 결과 이동은 리플레이 프레임에 남으므로 재현에는 문제없다. 디버깅 편의만의 문제다.

### T10b 재리뷰 조치 (2026-12-04)
- L1 유지: `FreeSide`가 앞 슬롯의 이번 틱 상태와 뒤 슬롯의 지난 판단 상태를 섞어 읽는다 — 같은 입력이면 같은 결과(기존 L2와 같은 종류). 슬롯 배치 대칭은 요구 사항이 아니다.
- L2 고침: `Read`에서 `_phase` > Beside이면 `FormatException`.
- L3 고침: 합류 원 반지름은 `CelebrationCatalog.JoinRing` 한 곳(계획기·실행 공용). `FreeSide` 회전 횟수 상한은 `motion.ringAngles` 길이.
- L4 보류: 세리머니 중 여러 시점 복원 해시 대조 테스트는 T24 전에 필요한지 판단 — 지금은 `CelebrationDeterminismTests`(재시뮬 같은 골 같은 계획)와 Replay·Flow 회귀 29/29로 확인.
- 확인 후 재실행: Celebration·Kinematics·세리머니 모션 필터 185/185.
