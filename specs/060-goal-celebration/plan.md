# 060 — 골 세리머니 · 플랜

상태: 완료 (2026-12-04) — 승인 2026-11-26 사용자 "네"
스펙: ./spec.md

## 접근
세리머니는 **시뮬이 정하고 3D는 따라간다**(FR-63, Q1 (A)). 골 순간(`DeadBallFlow.BeginGoal`)에 매치 엔진이 상황을 분류(FR-20)하고, 별도 난수 흐름(`RngStreamId.Celebration`, 하위 id = 골 순번)으로 강도·목적지·마무리 동작·합류자·슬롯·실점 팀 반응을 한 번에 골라 `CelebrationPlan`(값 타입)으로 고정한다. 세리머니 단계 동안 판단 단계는 이 계획의 목표 지점·속도·도착 시각을 이동 명령으로 바꾸기만 하고, 계획은 선수별 `CelebrationAssign` SimEvent로 이벤트 로그에 남는다. 3D(`AnimPlan`)는 이 이벤트를 읽어 클립·정점 시각을 맞추고, 루트 위치는 지금처럼 시뮬 기록을 따른다(054 FR-01·02).
대안: 3D 쪽에서 세리머니를 고르는 방식은 재시뮬·리플레이 일치(FR-62)와 복귀 시각 영향(FR-64)을 시뮬이 모르게 되므로 버렸다(스펙 Q1에서 결정).
레퍼토리·가중치·시각 값은 `Data/celebration/060-celebrations.json` 한 곳에 두고(비기능 "데이터 주도"), 클립 약 21개는 새 bpy 모듈 `clips/celebrations.py`로 만든다.

## 모듈 · 파일
| 모듈(asmdef) | 파일 | 역할 |
|---|---|---|
| RoadToPro.Core | `Core/Runtime/Random/RngStreamId.cs` | `Celebration = 12` 추가 (FR-60). 다른 흐름 번호는 바꾸지 않는다 |
| RoadToPro.MatchEngine | `MatchEngine/Runtime/Match/Celebration/CelebrationCatalog.cs` | JSON 텍스트 파싱: 목적지·동작(강도·금지 검사 표시·슬라이드 길이·달리며 여부)·강도표·가중치표·합류자 수·시각 값. 검토 표시 없는 동작·셔츠 벗기 id → 로드 실패 (FR-70·71) |
| 〃 | `…/Celebration/GoalSituation.cs` | 골 직후 스코어·시각·자책·전 소속팀·중요 경기 → 상황 우선순위·강도 (FR-20, 빅매치 +1 FR-21) |
| 〃 | `…/Celebration/CelebrationSelector.cs` | 강도 안 동작·목적지 가중 추첨: 개성 가중치(FR-21), 어시스트 없음 제외(FR-22), 원정 홈 관중석 제외(FR-23), 같은 경기 반복 × 0.3(FR-14), 개인 세리머니(FR-30~33) |
| 〃 | `…/Celebration/CelebrationPlanner.cs` | 목적지 좌표(FR-10), 25 m 상한(FR-11), 피치 밖 3 m·구조물 1.5 m·슬라이드 끝 검사(FR-93), 골망 안·기둥 우회(FR-90), 넘어짐(FR-91)·부상(FR-92), 정점·도착 시각(FR-02~04), 합류자·슬롯(FR-40·41·44), 비합류(FR-42)·GK(FR-43), 실점 팀(FR-50~54), 단계 길이 비례(FR-01) |
| 〃 | `…/Celebration/CelebrationPlan.cs` | 계획 값(골 순번·강도·득점자 행·선수별 역할·동작·목표·출발/도착/정점 틱·속도) + 안정 해시 (AC-10) |
| 〃 | `…/Celebration/AssistTracker.cs` | 같은 소유 안에서 득점자에게 공을 준 마지막 동료 패스(Pass→PassReceived)를 추적. 세트피스 직접·단독이면 없음 (FR-22). 015 연결 때 재확인 |
| 〃 | `…/Celebration/CelebrationInputs.cs` | 대체 입력: 득점자 개성(`DecisionAttributes`의 성격·성향 값, 없으면 가중치 1.0), 전 소속팀·중요 경기 플래그, 내 선수 id·개인 세리머니 설정 — `MatchSetup`에 필드 추가 (스펙 "재확인") |
| 〃 | `Match/Flow/DeadBallFlow.cs` | `BeginGoal`에서 계획 생성, `CelebrationTarget` 대체, 골 취소(FR-96)·경기 종료 골(FR-95) 처리 |
| 〃 | `Match/Stages/StandIn/StandInOnBall.cs` (+ 실판단 단계의 골 데드볼 분기) | 세리머니 단계 이동 명령 = 계획의 목표·속도. 실점 팀 3 m 접근 금지는 목표 보정 + 005 분리 (FR-53) |
| 〃 | `Match/Events/SimEventKind.cs` | `CelebrationAssign`(선수당 1개: A = 역할·동작 id, B = 목적지 종류·슬롯, F0·F1 = 정점·도착 시각, 위치 = 목표), `CelebrationFallback`(FR-32 진단) |
| 〃 | `Match/Replay/ReplayFrame.cs` | `MotionHint.Celebrate` 유지(기존). 새 힌트는 추가하지 않는다 — 동작 종류는 이벤트로 전달 |
| RoadToPro.Presentation | `Presentation/Runtime/Players/Logic/CelebrationMotion.cs` | `CelebrationAssign` → 클립·시작 시각(정점 프레임을 F0에 맞춤)·상체 전용 레이어(달리며 하는 동작은 하체 055 보법)·포옹/하이파이브 접촉 손 맞춤(손–몸 ≤ 5 cm)·단계 끝 0.5 s 페이드 (FR-05) |
| 〃 | `…/Logic/AnimPlan.cs` | 골 이벤트 + `CelebrateDelay` 한 클립 방식 제거, `CelebrationMotion` 호출. 슬라이드·무릎 자세 구간 발 지지 측정 제외 표시 (FR-83) |
| 〃 | `…/Logic/CloseupSelector.cs` | 세리머니 구간 고해상도 머리 우선순위: 득점자 → 첫 합류자 (FR-84) |
| 〃 | `Presentation/Runtime/Highlight/Broadcast/Logic/GoalSequenceDirector.cs` | 카메라 입력으로 득점자·합류 그룹 중심을 넘긴다(카메라 규칙은 그대로, 범위 제외 조항) |
| 〃 | `Presentation/Players/Data/043-anim-map.json` | 세리머니 항목 추가, 기존 `celebrate_arms`·`celebrate_knee`·`dejected` 매핑을 새 클립으로 교체 (FR-13·82) |
| Art | `Art/Blender/scripts/player/clips/celebrations.py` (신규), `clips/reactions.py` | FR-81 클립 21개 + 태그(강도·정점·루트 이동·접촉 프레임/부위·상체 전용·금지 검사). 기존 3개는 이 모듈로 옮겨 재작업, `celebrate_knee`는 슬라이드 멈춤 자세로 흡수 |
| Data | `Data/celebration/060-celebrations.json` (신규), `Data/tuning/match.json` | 레퍼토리·가중치·시각 값. 세리머니 단계 길이는 기존 `deadball.goalCelebration` 하나만 읽는다 |
| RoadToPro.Verification | `Verification/Runtime/Samples/Highlight/BroadcastScenes.cs`, `Data/e2e/060-celebration-set.json`, `Data/e2e/060-teammates-gather.json`, `Data/e2e/060-situations.json` | AC-11·12 장면, AC-13 육안용 6개 상황 골 |

의존 방향 확인: `.claude/rules/10-csharp.md` 위반 없음. 세리머니 결정은 MatchEngine(→ Core)에만 있고, Presentation이 이벤트를 읽는다. JSON 파싱은 기존 튜닝 로더와 같은 방식(텍스트를 주입받아 MatchEngine 안에서 파싱)을 쓴다 — T01에서 기존 로더 경로를 확인하고 맞춘다.

## 데이터 · 스키마
`Data/celebration/060-celebrations.json` (예시 구조):
```json
{
  "version": 1,
  "timing": { "reactMax": 0.6, "preCutMoveMax": 4.0, "apexEndMargin": 0.5, "firstJoinAfterShot": 1.0,
              "lastJoinEndMargin": 0.5, "blendOut": 0.5, "runCap": 25, "netHold": 1.0, "closeup": 2.5, "noNetCut": 0.5 },
  "destinations": [ { "id": "corner", "inset": 3.0 }, { "id": "stand", "inset": 2.0 }, { "id": "bench", "inset": 2.0 },
                    { "id": "assister" }, { "id": "spot", "maxMove": 3.0 } ],
  "actions": [ { "id": "knee_slide", "intensity": "explosive", "clip": "cel_knee_slide", "slide": [2, 4],
                 "running": false, "reviewedGeneric": true } ],
  "situations": { "bigLead": 3, "bigDeficit": 2, "lateMinute": 80 },
  "weights": { "showman": { "knee_slide": 2.0, "airplane": 2.0, "stand": 2.0, "small_fist": 0.5, "spot": 0.5 } },
  "repeatFactor": 0.3,
  "joiners": { "explosive": [3, 4], "normal": [2, 3], "restrained": [1, 2], "humble": [0, 1], "reach": 25, "ring": [0.6, 0.9] },
  "conceding": { "near": [2, 3], "captainCheer": 0.5, "keepOut": 3.0 },
  "bounds": { "outside": 3.0, "structure": 1.5 }
}
```
- 가중치 크기는 [제안] 값이고 방향만 고정(FR-21). 수치는 스펙 `[제안]` 목록 그대로 옮긴다.
- 세이브 스키마(022)는 바꾸지 않는다(범위 제외). 개인 세리머니 설정은 `MatchSetup`의 입력 필드(없으면 "자동")로만 받는다.
- `MatchSetup` 추가 필드(대체 입력): `MyPlayerId`, `PersonalCelebration`(목적지 id + 동작 id | 자동), 팀별 `FormerClubPlayerIds`(전 소속팀 판정 플래그), `ImportantMatch`. 024·029·025 연결 때 실제 값으로 바꾼다.

## 결정론 · 성능
- RNG: `RngStreams.Create(matchSeed, RngStreamId.Celebration, goalIndex)` — 골마다 새로 만든다. 경기 진행 흐름(`PlayerDecision`·`MatchFlow` 등)에서는 한 번도 뽑지 않는다(AC-10에서 흐름별 호출 수 카운터로 검사).
- 순회 순서: 후보·합류자·실점 팀 선수는 슬롯 오름차순, 거리 동률은 슬롯 번호로 깬다. Dictionary 순회 없음. 가중 추첨은 고정 순서 배열 누적합.
- 계획은 골 틱에 한 번 만든다(틱마다 다시 계산하지 않음). 세리머니 단계 틱 경로는 계획 배열 조회만 → 틱 GC 0 B. 계획 버퍼는 `MatchContext`에 미리 할당해 재사용.
- 재생 속도·fps·카메라는 시뮬에 들어가지 않으므로 FR-61은 구조로 보장, AC-10에서 확인.
- 성능 측정: IL2CPP 벤치(D17)에 `Bench_CelebrationPlan`(골당 계산 ≤ 0.2 ms), 헤드리스 경기 시간(058 측정 대비 ≤ +1%), 세리머니 구간 25명 애니 갱신 p95 ≤ 2 ms·GC 0 B. E2E 프레임 샘플·동기 로드 로그·클립 메모리는 mac-m1-1600p에서 기록.
- 틱 경로(골 데드볼 판단)를 바꾸므로 벤치 실행 대상이다(05-sdd 검증 범위). Blender 스크립트를 바꾸므로 `farm.py art`도 대상.

## 테스트 전략
| AC | 테스트 / E2E 시나리오 | 종류 | 프로필 |
|---|---|---|---|
| AC-01 | `GoalSituationTests` (상황 매트릭스 7종 + 우선순위 겹침 + 어시스트 없음 0건) | 로직 | — |
| AC-02 | `CelebrationSelectorTests.Personality_*` (쌍둥이 10,000개 카이제곱 p < 0.01, 개성 없음 기대값, 반복 × 0.3) | 로직 | — |
| AC-03 | `CelebrationSelectorTests.Personal_*` (보통·폭발 100%, 절제·자제 0%, 불가능 경계 → 대체 + `CelebrationFallback` 1건, 설정 없음 = 자동) | 로직 | — |
| AC-04 | `CelebrationPlannerTests.Path_*` (목적지 규칙·원정 제외, 25 m, 005 한계, 피치 밖 3 m·구조물 1.5 m·슬라이드 끝, 기둥 관통 ≤ 5 cm) | 로직 | — |
| AC-05 | `CelebrationTimingTests` (고정 시드 골 30개 실경기: 반응·컷 전 4 m·정점 구간·합류 시각·단계 밖 0건·전환 튐 0건) | 로직 | — |
| AC-06 | `CelebrationTeammatesTests` (합류 수 범위·도달 가능·어시스트 포함, 몸통 3 cm·팔다리 5 cm·손 접촉 5 cm, 비합류·GK 박스) | 로직 | — |
| AC-07 | `CelebrationConcedingTests` (GK·가까운 2~3명·주장 배정, 3 m 접근 0프레임, 공 꺼내기는 기록 있을 때만 + 손–공 ≤ 10 cm, 자책골 선수) | 로직 | — |
| AC-08 | `CelebrationMotionRegressionTests` (루트 오차 p95 15 cm·최대 30 cm, 발 미끄러짐 p95 2 cm(슬라이드 제외), 골반 yaw 20°, 걸음 빈도 055 표) | 로직 | — |
| AC-09 | `CelebrationCatalogTests` (클립 존재·Humanoid·043 매핑 누락 0·태그 필수·표시 없는 동작 로드 실패·셔츠 벗기 0건) + `farm.py art` 클립 2회 생성 해시 동일 | 로직 | — |
| AC-10 | `CelebrationDeterminismTests` (2회 시뮬 계획 해시, 30/60 fps·1x/1.5x/3x 상태 동일, 리플레이·건너뛰기 후 동일, 재시뮬 동일, 진행 흐름 호출 0) | 결정론 | — |
| AC-11 | `e2e/060-celebration-set` (마무리 동작 12종 정점 프레임, 득점자 여백 ≥ 5%, 직접 열어 형태 확인) | E2E | mac-m1-1600p |
| AC-12 | `e2e/060-teammates-gather` (그물 큐 직후·클로즈업 중간·세리머니 정점(합류 2명 이상 접촉)·실점 팀 와이드, 2회 재생 동일) | E2E | mac-m1-1600p |
| AC-13 | `e2e/060-situations` 6개 골 1.5x 연속 프레임 → 아티팩트 → 사용자 육안 승인 `evidence/approval.md` | E2E | mac-m1-1600p |
| AC-14 | `Bench_CelebrationPlan`, `Bench_HeadlessMatch`(058 대비), `Bench_CelebrationAnim`(25명 p95·GC) + E2E 프레임 샘플·동기 로드 로그·클립 메모리 | 성능 | mac-m1 IL2CPP, mac-m1-1600p |

- 스펙 AC-11의 "기준 이미지 비교·프로필 smoke", AC-12의 "프로필 전체", 증거 `logic.png`는 2026-11-11·11-12 결정(05-sdd)대로 **mac-m1-1600p 1프로필, 기준 비교 없음, `report.html`**로 읽는다. low-igpu-1080p 항목은 기록만 하고 판정은 실기기 확보 후.
- 회귀: 042 `042-goal-sequence`·058 `058-live-goal-sequence`·059 그물 장면은 `--scope auto` 로직 범위와 장면 1회 캡처로 확인. 058 AC-15 평균 득점은 058에서 보류 중이라 이 스펙 완료 조건에 넣지 않는다(비기능 "시뮬 불변"은 계획이 스코어·통계를 안 바꾸는 로직 테스트로 확인).

## 버그 방지
- 단계 길이 0 s·매우 짧은 값(튜닝 min 0): 시각 비례 계산에서 0 나눗셈 → 단계 < 반응 시간이면 "제자리 + 동작 없음"으로 떨어지는 테스트.
- 합류 후보 0명(퇴장·전부 멀리, FR-94), 실점 팀 인원 부족, 주장 퇴장(리더십 최고로 대체), 득점자 −1(자책·모름) → 공격 팀 대표 규칙.
- 골 직후 같은 단계 안 골 취소(FR-96)·경기 종료 골(FR-95)·연속 골(FR-97)·교체 대기(FR-98) 각각 고정 시드 테스트.
- 코너 근처 득점자: 목적지가 현재 위치와 거의 같을 때 방향 계산(길이 0 벡터) 방지.
- 슬라이드 끝이 광고판에 걸리는 코너 배치 → 슬라이드 불가 → 같은 강도 대체(FR-32와 같은 경로).
- 원정팀 + 관중석만 남은 경우(가중치 전부 0) → 코너 기본값으로 떨어지는지.
- 가중치 합 0, 데이터에 없는 clip id, 중복 id → 로드 실패 테스트.
- 같은 틱 두 슬롯 같은 슬롯 자리 배정 금지(FR-44) — 슬롯 예약 테이블 테스트.
- 키 모먼트 재시뮬에서 골 순번이 달라지지 않도록 골 순번 = 경기 내 인정 골 수(취소 골 제외 여부 고정: 취소 골도 번호를 소비한다)로 정의하고 테스트.

## 개정 — 합류 배치 단순화 (T10b, 2026-11-27 초안, 2026-12-04 사용자 "네" 승인)

배경: 실행 중 합류 이동을 "계획 각도 자리 + 예측 지점 맞으러 가기 + 따라가기 + 곁에 서기"로 잇고 예외를 더해 왔는데, 실경기 30골에서 서로 부딪혀(둘레 돌기·서 있는 선수 밀어내기·나란히 달리며 팔 관통·예측 지점에서 기다리다 늦은 합류) 고칠 때마다 다른 골에서 새 경계 사례가 나왔다. 계획(`CelebrationPlanner`)은 그대로 두고 **실행 중 합류자 이동 규칙만** 아래 상태 3개로 바꾼다.

| 상태 | 합류자 이동 | 끝나는 조건 |
|---|---|---|
| ① 다가가기 | 목표 = 득점자가 멈출 곳(남은 경로 끝, 이미 멈췄으면 현재 위치)을 향하되 득점자가 달리는 중이면 경로 위 예측 지점(지금 규칙의 lead)으로 맞으러 간다. 자리 오프셋은 **계획 각도가 아니라 지금 내가 있는 쪽**(득점자에서 나를 향한 방향 × 합류 원 반지름). 속도 상한 = 득점자 몸까지 남은 거리로 걷는 속도에 닿게 감속(선수 감속 × brakeShare, 판단 0.1 s 지연 반영) | 득점자 곁(설 거리) 또는 달리기 간격 안 |
| ② 나란히 | 득점자가 조깅보다 빠르면 지금 쪽 옆 `followGap`에서 득점자 속도로 같이 간다(목표 = 득점자 위치 + 지금 쪽 방향 × followGap + 득점자 속도 × 0.1 s) | 득점자 ≤ joinPartnerStill이면 ③ |
| ③ 곁에 섬 | 선다(고정). 이미 선 다른 합류자와 간격이 무리 간격보다 좁으면 득점자 둘레로 가까운 빈 쪽으로 반걸음 비킨다(각도 순서·슬롯 번호로 결정) | 득점자가 다시 달리면(> jogSpeed) ② |

- 득점자: 골망을 벗어난 뒤 서 있는 자기 합류자가 곁에 오면 그 자리에서 멈춘다(R3 유지). 마무리 정점은 멈춘 자리에서.
- 몸 분리: 득점자–합류자 쌍은 둘 중 하나라도 ≤ jogSpeed면 무리(밀지 않음, 간격 = embraceContact), 겹침 보정은 서 있는 쪽 0·움직이는 쪽 전부(T10b `Together`·`ShareOf` 유지).
- 없애는 것: 실행 중 계획 각도 자리 추종(`a.Target − 득점자 Target` 오프셋), "멈춘 득점자 곁이면 지금 방향으로" 예외, `FollowOffset`의 각도 자리 확대(②가 대신함). 계획 이벤트의 `Target`은 기록·3D 시선용으로 그대로 남는다.
- 상태는 슬롯별 바이트 1개(①②③)로 스냅샷에 넣는다(지금 `_joined` 자리, 스냅샷 형식 +1). 판정은 슬롯 오름차순.
- 구현 중 상태 표 보완 (2026-12-04, 실경기 30골 측정): "지금 쪽"은 득점자가 움직이면(> joinPartnerStill) **진행 방향의 왼쪽·오른쪽 중 내가 있는 쪽**(경로 옆), 서 있으면 득점자에서 나를 향한 방향 — 경로 위에서 맞으면 정면 충돌(20261247 골 15224 몸통 28 cm). ①의 옆 간격은 득점자가 조깅보다 빠르면 `followGap`, 아니면 합류 원 반지름(계획기와 같은 (ringMin + ringMax)/2) — 0.75 m 옆을 달려 지나가면 팔 관통 16 cm. 득점자가 느릴 때 ① 자리에 이미 ③인 동료가 무리 간격 안이면 둘레의 가까운 빈 쪽으로 돌린다(③ 비키기와 같은 기준 — 같은 쪽에서 온 두 번째 합류자가 막혀 6.87 s). R3 득점자는 앞쪽 경로 옆(설 거리 안)에 서 있는 자기 합류자 곁에서 멈추게 감속(선수 감속 × brakeShare). 실점 팀 비키기(FR-53)는 3 m + 여유 안 득점자·합류자 전부에게서 멀어지는 방향의 합 — 한 명만 피하면 반대쪽에서 오는 합류자 쪽으로 비킨다.
- T24 검증 중 보완 (2026-12-04, T24c·T24d): 060 세리머니가 골 뒤 경기 흐름을 바꿔(Q2 허용) 표본 장면이 달라지며 드러난 기존 표현 문제를 고침 — 리플레이 카메라 제동 끝 프레임(`CameraTrackBuilder.LimitWithinShots`), GK 옆 다이빙 화면 방향의 접촉 지점 앞뒤 상한 0.25 m(`KeeperMotion.LimitSideForward`), GK 접촉 테스트의 땅볼 스마더 대상 선택.
- 테스트 표본: VAR로 취소된 골은 세리머니가 끊기므로(FR-96) `CelebrationLive` 판정 표본에서 뺀다.
- ③의 반걸음 = `motion.besideStep` [제안] 0.35 m, 무리 간격 = `embraceContact`. 비키는 쪽은 쌍 중 슬롯 번호가 큰 선수, 방향은 득점자 둘레에서 상대와 반대쪽(같은 각이면 슬롯 짝·홀).
- 3D: `MeetTime`(곁 + ≤ 1 m/s)·`FirstHugMeet` 유지.
- 테스트: 기존 Celebration·Kinematics·세리머니 모션 필터 그대로 판정. 첫 합류 "도달 가능"은 멈추는 시간 포함(T10b 진행 2). 실패가 나오면 상태 표를 고치고 예외를 덧대지 않는다.

## 위험 · 미정
- **상체 전용 레이어**: 지금 `AnimPlan`이 하체 보법 + 상체 동작 합성을 지원하는지 확인 필요. 없으면 비행기 팔·동료 가리키기·걸으며 박수는 "전신 클립(055 jog 보법 내장)"으로 만들고 FR-83 하체 측정을 그 클립에 적용한다 — T 단계에서 먼저 확인하고, 플랜과 다르면 결과 줄에 적는다.
- **포옹 접촉 맞춤**: 두 선수 손–몸 거리 ≤ 5 cm는 080 손 IK(`HandReachTrack`)를 재사용할 계획. 몸통 겹침 3 cm 판정은 054 캡슐 검사 재사용.
- **GK 공 꺼내기**: 058은 공 재배치를 화면 밖 순간이동(`BallRelocated`)으로 하고 "꺼내는 순간"을 기록하지 않는다 → 이번에는 FR-50 대체 동작(무릎 꿇기·손 허리)만 나온다. 클립은 만들되 058이 기록을 추가할 때 연결(스펙 "재확인"과 같음).
- **개성 입력**: 002(초안)·003(승인, 미구현) 연결 전이라 실경기 가중치는 1.0. AC-02는 테스트 픽스처 값으로 판정(스펙 "재확인").
- **세리머니 단계 시뮬 이동이 복귀·킥오프 시각을 바꾼다**(Q2 (A) 허용): 기존 058 결정론 해시 고정 테스트가 있으면 값이 바뀐다 → 해시 갱신이 필요하면 이유를 결과 줄에 남긴다.
- 클립 21개 제작은 이 스펙에서 가장 큰 작업. 형태 육안 확인은 AC-11 캡처로.
- [미정] 스펙의 미정 항목(셔츠 벗기 후속, AI 개인 세리머니, 가중치 크기)은 그대로 둔다.
