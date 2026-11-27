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
