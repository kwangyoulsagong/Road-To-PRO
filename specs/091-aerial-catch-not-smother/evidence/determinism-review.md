# 091 결정론 리뷰 (determinism-reviewer)

대상: 커밋 안 된 작업 트리 변경 (2026-12-07)
- `Assets/_Project/MatchEngine/Runtime/Goalkeeper/GoalkeeperSystem.cs` (`OnKeeperClaim`, 새 `EmitsSmother`)
- `Assets/_Project/MatchEngine/Runtime/Goalkeeper/GoalkeeperParams.cs`, `GoalkeeperTuningIds.cs`
- `Data/tuning/goalkeeper.json` (`gk.oneOnOne.smotherMaxHeight`)
- `Assets/_Project/Tests/EditMode/MatchEngine/Goalkeeper/KeeperSmotherRecordTests.cs` (새)
- 참고: `Assets/_Project/Verification/Runtime/Bench/SimBench.cs` (코어 아님, 091 등록만)

규칙 원문: `.claude/rules/20-match-engine.md`, `.claude/rules/60-tests.md`

## 결론
**결정론 위반 없음 (H 0 · M 0 · L 5).** Smother 이벤트와 그 Seq/Order를 시뮬 흐름 안에서 읽는 곳이 없어, 바뀌는 것은 이벤트 기록·로그 해시·체크포인트 StateHash뿐이고 위치·RNG·판단은 그대로다.

## 1. 금지 API · 순수 C#
- 변경 코드에 `UnityEngine`·`Mathf`·`Vector3`·`Time`·`Debug`, `System.Random`·`Guid`, `DateTime`·`Stopwatch`, `Dictionary`/`HashSet` 순회, 병렬 처리 없음.
- `EmitsSmother`는 `static` 순수 함수(상태·RNG 없음). 추가 연산은 float 비교 1회, 할당 0.

## 2. Smother 이벤트 · Seq/Order/RelatedSeq를 시뮬 안에서 읽는 곳 (확인 결과: 없음)
| 소비자 | 위치 | Smother/Seq 영향 |
|---|---|---|
| 심판 단계 (대기 이벤트 순회) | `MatchEngine/Runtime/Match/Stages/RefereeStage.cs:64-104` `OnEvent`(143)·`PenaltyKeeperTouch`(918) | `Smother` case 없음 → 무시. 같은 순간의 손 받기(`BallRecovered`/`Interception`/`PassReceived`)는 `ActionSystem.Claim`이 먼저 내므로 오프사이드 터치·PK 재차기 판정은 그대로 |
| 세리머니 기억 `AssistTracker.Observe` | `MatchEngine/Runtime/Match/Celebration/AssistTracker.cs:36` (`MatchContext.EmitAs`에서 호출) | `Smother` case 없음 → 상태 불변 |
| 대기열 정렬 `SimEvent.CompareKey` | `MatchEngine/Runtime/Match/Events/SimEvent.cs:59` | 키 = Tick·Substep·Stage·Order. Smother가 빠지면 같은 틱·단계 뒤 이벤트의 Order가 1씩 당겨지지만 상대 순서는 보존 |
| `ActionSystem.AfterPublish` → `Details.Bind(…, e.Seq)` | `MatchEngine/Runtime/Actions/ActionSystem.cs:683-691` | 상세 기록에 붙는 Seq 값은 당겨지지만 `EventSeq()`를 읽는 곳은 테스트 2곳뿐(`DuelStageTests`·`ActionDetailLogTests`, 링크 일치만 검사) → 흐름 영향 없음 |
| `MatchSim.StateHash` (`h.Add(_log.LastSeq)`, `Actions.AddTo`) · 체크포인트 · `Capture`/`Restore` (`HashOfPrefix`) | `MatchEngine/Runtime/Match/MatchSim.cs:363-410` | 해시 값만 바뀜(091 vs 090). 같은 빌드 안에서 결정론 유지. 세이브는 경기 전·후뿐이라 091 이전 스냅샷과 섞일 일 없음 |
| `MatchSim` 결과 요약 (`GoalRecord.Seq` 등) | `MatchSim.cs:572-590` | 골 Seq 값만 당겨짐. Smother 읽지 않음 |
| `MatchResult` 검증 "Seq 연속" | `MatchResult.cs:152` | `SimEventLog.Append`가 Seq를 연속 부여하므로 통과 |
| 이벤트 구독자 (`ISimEventSubscriber`) | `MatchSim.Subscribe` | MatchEngine·Core·Career·WorldGen 안 구독자 0 (테스트만) |
| Career · WorldGen · Core | — | `SimEvent`/`SimEventKind` 참조 0 |
| 하이라이트 선택 `LiveSceneSelector` (Presentation, 시뮬 밖) | `Presentation/Runtime/Highlight/Selection/LiveSceneSelector.cs:128-300·423-447` | Smother는 후보 종류가 아님(Filler 점수 0 → 후보 미추가). Seq는 동점 정렬 키·`IndexOfSeq` 이진 탐색에만 쓰이고 단조 증가가 유지되므로 결과 동일. 뒤로 훑기는 모두 시간 창 기준이라 이벤트 1건 제거로 창이 바뀌지 않음 |

Smother를 읽는 나머지는 Presentation(`KeeperMotion`)·Verification(`FeelSceneCoverage`, `HighlightScreen`)·테스트 지표(`MatchFeelMetrics`)뿐이며 모두 시뮬 출력 소비자다.

## 3. float 비교 · 튜닝 로딩 · 해시
- 비교 `ballHeight < maxHeight`: 둘 다 `float`. `at`은 `ActionSystem.Claim`의 `pos`(공 위치, float)이고 `double` 혼용 없음. 경계(`== 0.6f`)는 "높은 공"으로 명시돼 있고 단위 테스트가 0.59/0.60을 확인한다.
- 튜닝 값: `TuningLoader`가 JSON 숫자를 `double`로 읽어 `(float)` 캐스트(`TuningLoader.cs:113-114`) → 코드 기본값 `0.6f`와 비트 동일. 코드 기본값 ↔ 파일 기본값 일치는 기존 `KeeperMappingTests`(리플렉션으로 모든 필드 비교, 25행)가 새 필드도 자동으로 잡는다.
- `TuningRegistry`: 정의를 Id 서수 정렬(`DeterministicOrder.StableSort`), `Dictionary`는 조회 전용 → 새 id가 들어가도 `TuningBundle.Hash` 순서 결정적. Hash 값 자체는 바뀜(정상, 결과에 기록되는 튜닝 추적용). 고정 기준 해시(golden)를 박아 둔 테스트·데이터 없음(확인).
- `GoalkeeperParams.Hash`는 번들 Hash를 그대로 씀(383행) → 별도 필드 나열 없음, 누락 위험 없음.

## 4. 테스트 (`KeeperSmotherRecordTests`)
- 시드 고정(7400~7403), 비교 기준은 같은 코드 + `smotherMaxHeight = 10 m`. 랜덤 시드 없음.
- `Parallel.For`는 경기 4개를 나눠 도는 용도(규칙 허용). 경기마다 `MatchSim`·튜닝 번들을 새로 만들고 결과는 인덱스별 배열 칸에만 쓴다. 공유 캐시(`MatchTestKit.Tuning()`, `ShapeTestKit.Data()`)는 `lock`으로 보호됨. 루프 안 `Assert` 없음(예외는 `AggregateException`으로 전파).
- 같은 시드 2회 해시: 병렬 실행분과 단독 순차 실행분(`again`)을 비교 → 스레드 영향까지 잡는다.
- 이벤트 비교 `SameContent`가 Seq·RelatedSeq·Order를 빼고 나머지 필드 전부(X/Y/Z·A/B·F0/F1 비트 비교)를 본다 — FR-02 의도와 일치.

## 지적 사항
| # | 심각도 | 위치 | 내용 | 제안 |
|---|---|---|---|---|
| 1 | L | `KeeperSmotherRecordTests.cs:52·55·113-116` | 기준 높이 `0.6f`를 테스트에 세 번 박았다. 기본값이 바뀌면 `Sim(seed, 0.6f)`는 옛 값으로 돌아 "기본값 경기"를 검증하지 못한다. | `GoalkeeperParams.Create(MatchTestKit.Goalkeeper()).OneOnOneSmotherMaxHeight`로 한 번 읽어 쓰기 |
| 2 | L | `KeeperSmotherRecordTests.cs:44·105` | `_pairs`·`_missing` 정적 캐시는 lock 없음. NUnit 병렬(`[Parallelizable]`)을 켜지 않았으니 지금은 문제 없음. 에디터 도메인이 유지된 채 데이터(json)만 바꾸면 이전 결과가 남는다. | 현행 유지 가능. 필요하면 `[OneTimeSetUp]`으로 계산 |
| 3 | L | `KeeperSmotherRecordTests.cs:56-64` | 매 틱 비교가 선수 22명·공 위치뿐이라, 위치에 아직 안 드러난 RNG/GK 계획 상태 차이는 경기 끝 이벤트 비교에서야 잡힌다(끝까지 돌므로 결국 잡히지만 실패 틱이 늦게 찍힘). | 선택: `StateHash()`에서 `LastSeq`를 뺀 비교는 불가하므로 `Keepers`·`Actions.Rng` 상태 비교를 추가하거나 현행 유지 |
| 4 | L | `KeeperSmotherRecordTests.cs:126-131` | 손 받기 짝 검사가 Tick·PlayerId·Part만 보고 Substep은 안 본다(같은 틱 다른 서브스텝 이벤트와 오인 가능성 낮음). 또 `HighCatch_HandReceiveRemains`가 `Pairs()`와 같은 8경기를 순차로 한 번 더 돌린다(결정론 문제 아님, 시간만). | Substep 일치 추가, `Pairs()` 결과 재사용 |
| 5 | L | `Data/tuning/goalkeeper.json` `smotherMaxHeight` source | "10 = 옛 동작(높이 무관)"은 손 잡기 공 높이가 10 m 미만이라는 가정에 기댄다(GK 도달 높이상 사실상 참). | 문구에 "GK 손 잡기 높이 범위에서" 정도로 한정하거나 현행 유지 |

H·M 없음. 코드 수정 없이 진행 가능.
