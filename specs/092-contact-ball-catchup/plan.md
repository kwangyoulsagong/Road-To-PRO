# 092 — 접촉 직전 화면 공 따라잡기 없애기 · 플랜

상태: 완료 (2026-12-08): farm 검증 통과 — 로직 2226(통과 2192, 건너뜀 33, 실패 0), IL2CPP 벤치 9/9(결정 틱 5.19 µs, GC 0), art 54/54(새 GK 동작 gk_lunge_mid_far), 장면 6장 육안 승인(2026-12-08 "네"). D34 해결(55537 12.2 → 2.8 cm 예외 없음), 접촉 순간 되돌림 3754 → 0(규칙 예외 D35), 다른 선수 짧은 간격 쌍 48 → 0, 경기 지표 보호 범위 안. 후속 D35~D38. 리포트 https://claude.ai/artifact/2Xr3q4GydQUpU9nSo8jBgU (이전: 승인됨 — 개정 4 (2026-12-08 사용자 선택). 이전: 승인됨 — 개정 3 승인 2026-12-08 사용자 "네" (2026-12-08 스펙 FR-14~16). 이전: 승인됨 — 개정 2 승인 2026-12-08 사용자 "네"…)
스펙: ./spec.md

## 진단 (2026-12-08, `GkContactMeterTests.Diagnose_LiveKeeperDetail`)
접촉 앞뒤 화면 공·기록 프레임 공·이벤트 공 위치(높은 손 받기 3장면):

| 장면 | 공 속력 (접촉 직전) | 접촉 시각 기록 프레임 공 ↔ 이벤트 공 | 속력 × 10 ms |
|---|---|---|---|
| 55537 (`gk_lunge_waist`) | ≈ 27 m/s | 0.33 m | 0.27 m |
| 14383 (`gk_catch_body`) | ≈ 11 m/s | 0.11 m | 0.11 m |
| 12493 (`gk_catch_head`) | ≈ 7 m/s | 0.07 m | 0.07 m |

차이가 언제나 **공 속력 × 서브스텝 하나(10 ms)**다. 30 Hz 기록 보간 오차가 아니다. 원인은 시뮬 물리 단계의 서브스텝 안 순서다(`PhysicsStage.Execute`).

```
CapturePre(서브스텝 시작) → 킥·태클 예약 접촉(공 = 시작 위치) → 선수 이동 → 드리블 터치
→ 공 적분(공 = 서브스텝 끝 위치) → 슛 블록 · 공중볼·헤더 · GK 선방·캐치 · 수신·가로채기 · 몸싸움 → AfterSubstep(끝)
```

재생 변환(`ClipConverter.EventTime`)은 모든 이벤트 시각을 `tick × 0.1 + substep × 0.01`, 곧 **서브스텝 시작**으로 찍는다. 그런데 공 적분 뒤에 판정하는 이벤트(받기·캐치·가로채기·선방 등)의 공 위치(`SimEvent` X·Y·Z)는 **서브스텝 끝** 위치다. 그래서 화면 공 키(`ContactKeys`)가 "10 ms 뒤 위치"를 "지금 시각"에 놓는다. 그 결과 보간 공이 키에 닿으려고 접촉 직전에 순간 가속한다. 공이 빠를수록 크다.

## 접근
시뮬은 그대로 두고(스펙 범위: 시뮬·이벤트 기록 변경 제외), **재생 변환에서 이벤트 시각을 그 이벤트의 공 위치가 속한 시각으로 바로잡는다.** 공 적분 뒤에 판정되는 이벤트는 `EventTime + 0.01 s`(서브스텝 끝)로 둔다. 그러면 이벤트 공 위치가 기록 프레임 보간 궤적 위에 오고, 화면 공 키는 시뮬 공 속도 그대로 이어진다(FR-01). 접촉 순간 화면 공 = 이벤트 위치(FR-02), 동작 접촉 시각도 같은 이벤트 시각을 쓰므로 함께 10 ms 늦춰진다(054 FR-30 ±33 ms 기준은 "이벤트 시각 ↔ 클립 접촉"이라 그대로 맞는다).
- 이벤트가 "서브스텝 시작 공"인지 "끝 공"인지는 이벤트 종류·부위(`Kind`, `Part`)로 정한다. 같은 종류가 두 단계에서 나올 수 있다(예: 발 클리어 = 킥 예약, 머리 클리어 = 공중볼 단계). 분류표는 **T01 실측**(실경기 시드 7400~7403, `IRawTrajectorySink`로 서브스텝 시작·끝 공과 이벤트 공을 비교)으로 확정하고, 같은 측정을 회귀 테스트로 고정한다. 실측에서 종류·부위로 갈리지 않는 경우가 나오면 멈추고 보고한다(그때는 시뮬 기록에 표시를 더하는 스펙 개정이 필요하다).
- **대안 (안 고름)**: ⓐ 화면 공을 접촉 앞 구간에서 이벤트 위치로 미리 끌기 — 시각이 틀린 채 공을 더 옮기는 것이라 55537은 0.33 m 이동이 필요하고 054 FR-35 15 cm를 넘긴다. ⓑ 시뮬이 이벤트 서브스텝 표시를 바꾸기 — 이벤트 기록 해시가 바뀐다. 스펙 제외 범위다.
- **스펙 Q2 (d_lead)**: 이 접근은 접촉 전 화면 공을 기록 궤적에서 더 옮기지 않는다. 그래서 **d_lead = 추가 이동 없음, 054 FR-35 15 cm를 그대로 둔다**고 제안한다(054 개정 불필요).
- **스펙 Q1 (k_jump 1.5배 · v_floor 2 m/s)**: T01에서 고치기 전후 분포(중앙값·p95·최대)를 재고, 고친 뒤 p95·최대가 기준 안이면 제안값을 그대로 쓴다. 기준을 넘는 접촉이 남으면 원인을 분류해 보고한다(곡선 궤적의 30 Hz 직선 보간 오차 등).
- DiveStart(실점 다이빙, `EventTime + F0` 예정 접촉)는 공 위치를 쓰지 않는 예정 시각이라 바꾸지 않는다. `LiveSceneSelector`의 장면 선택 시각은 0.01 s 차이가 장면 경계에 영향이 없어 그대로 쓴다. 같은 함수를 쓰므로 장면이 바뀌지 않음을 T05에서 확인한다.

## 개정 (2026-12-08): T03 실측과 054 보정 이음
### T03 실측 (고치기 전 → 접촉 시각 바로잡기 + 비접촉 공 위치 → 기준 개정)
| 단계 | 위반 / 4263 | 화면/시뮬 비 중앙값 · p95 |
|---|---|---|
| 고치기 전 (평균 속력 기준) | 1537 | 1.80 · 4.06 |
| 서브스텝 끝 이벤트 +10 ms, 테이크온·탈취·부위 없는 회수 = 기록 공 | 488 | 1.26 · 2.07 |
| 기준 = 걸친 기록 프레임 구간의 시뮬 서브스텝 최대 (스펙 FR-01 개정) | 14 (접촉 키만 3) | 0.29 · 1.01 |
남은 14 = 054 보정 짧은 창 11 + 시뮬 이벤트 공이 원시 궤적 밖 3(FR-11 예외). 접촉 순간 054 보정 되돌림 > 5 cm 3754건(p95 15 cm, 최대 30 cm).

### 054 보정 이음 (스펙 FR-08·09)
지금은 접촉마다 `BallVisualCorrection.Offset(pull, contactAt, t, from)`을 더한다: 접촉 앞 0.15 s(앞 접촉 키가 더 가까우면 그 뒤부터) smoothstep으로 0 → pull, **접촉 순간 0**. 이걸 **보정 마디 트랙** 하나로 바꾼다.
- 마디 = 모든 화면 공 접촉 키 시각(`ContactKeys`)과 그 접촉의 보정(없으면 0). AnimPlan.Build에서 시각순으로 한 번 만든다(재생 중 할당 없음).
- 마디 i → i+1 간격 ≤ `BallPullTime + BallReleaseTime`(0.15 + 0.15 s [제안]): smoothstep으로 p_i → p_{i+1} (0으로 안 돌아감, FR-09).
- 간격이 더 길면: 마디 i 뒤 `BallReleaseTime` 동안 p_i → 0, 마디 i+1 앞 `BallPullTime` 동안 0 → p_{i+1}.
- smoothstep은 양 끝 기울기 0이라 마디에서 보정 속도가 0 → 화면 공 속도 = 접촉 키 보간 속도(연속). 접촉 순간 화면 공 = 키 + p_i(FR-08, 되돌림 없음).
- 접촉 순간 화면 공 − 시뮬 공 = |p_i| ≤ 15 cm(상한 그대로), 마지막 마디 + 0.15 s 뒤 = 시뮬 궤적(FR-02·10).
- 짧은 간격에서 |p_{i+1} − p_i|가 크면 속력이 남을 수 있다(10 ms에 15 cm면 최고 ≈ 22 m/s). T03d 측정에서 남으면 보고한다(보정 크기는 루트·손 IK가 정함 — 이번에 바꾸지 않음).
- **대안 (안 고름)**: 보정을 몸(루트·IK)으로 모두 옮겨 공은 늘 시뮬 공 — 054 FR-02 루트 상한 10 cm를 넘어 발 미끄러짐이 생긴다.

### 개정 2: 다른 선수 짧은 간격 연속 접촉 (스펙 FR-12·13)
T03c 뒤 남은 19건(`Diagnose_ShortGapPairs`): 예) 7402:4145.30 패스 e15 보정 (0.10, 0, 0.11) → 10 ms 뒤 받기 e21 보정 (−0.12, −0.01, −0.08). 보정은 거의 수평 = 루트 상한 10 cm를 넘은 몫.
- `AnimPlan.BuildActions` 뒤에 한 번 도는 **짧은 간격 재배분** 단계를 둔다: 보정 마디(시각순)에서 이웃 두 마디가 다른 선수 · 간격 ≤ g_short(0.05 s)이고 `|Δp| · 1.5 / 간격`이 허용 여유(FR-01: max(0.5 · 그 구간 키 속력, 2 m/s))를 넘으면, 두 마디의 수평 보정을 각 선수 액션의 `RootOffset`으로 옮긴다 — 액션 루트 상한을 `ShortGapRootMax` 25 cm로 올리고(`WithRootCap`과 같은 경로), 화면 공 보정에서는 옮긴 만큼 뺀다. 손 IK(GK)는 루트 뒤에 다시 푼다.
- 루트 보정 적용(`RootCorrection.Ramp`)은 그대로 054 FR-03 변화율로 나눠 들인다. 짧은 간격이라 램프 시작이 앞 접촉 뒤로 밀리면(082 T07b ③) 변화율을 넘을 수 있다 → T05c 측정에서 미끄러짐·변화율이 넘으면 멈추고 보고.
- 재배분 뒤 마디 트랙을 다시 만든다(같은 `BuildPullTrack`). 결정론: 시각·Seq 순 고정 순회.
- **대안 (안 고름)**: 두 보정을 평균 쪽으로 당기기 — 접촉 부위–공 거리(FR-31 5 cm)가 깨진다.

### 개정 2 결과 · 개정 3: 시뮬 느슨한 공 핑퐁 (스펙 FR-14~16)
개정 2 재배분 결과: 속력 위반 19 → 13, 짧은 간격 쌍 48쌍의 발–공 거리 일부 개선(예 35 → 20 cm). 그러나 이 쌍들은 092 전부터 발–공 20 cm~4 m — `Diagnose_PingPongSim`: `ActionSystem.Resolve`에서 첫 터치 이격(공 Rolling) 뒤 바로 옆 상대가 다음 서브스텝에 반경 1 m 안 공을 잡고(`BallRecovered`), 그 첫 터치도 이격되면 되돌아가는 핑퐁(예 7400:2480.51 p10 → .55 p102 → .56 p10).
- `ActionSystem`에 `_lockUntil`(long 서브스텝)·`_lockOwner`(슬롯) 상태: `Claim` 때(이격 여부와 무관, 손 받기 포함) `_lockUntil = abs + round(t_lock / dt)`, `_lockOwner = s`. `Resolve` 루프에서 `s != _lockOwner && abs < _lockUntil`이면 건너뜀. 킥(`Schedule` 실행 — 패스·슈팅 등)은 `_lockUntil`을 지운다(킥한 공은 대상 아님, FR-14).
- DuelSystem 탈취(`TransferPossession`)도 같은 잠금을 건다 — `ActionSystem.Lock(s, abs)` 공개 메서드. 탈취 판정 자체(070)는 그대로.
- 상태는 해시(`h.Add`)·스냅샷 쓰기/읽기에 넣는다(체크포인트 왕복, AC-10). 순회 순서·RNG 사용 변화 없음(건너뛰는 선수는 RNG를 쓰기 전).
- 튜닝: `Data/tuning/action.json` `act.touch.lockTime` 0.2 s [제안] (min 0, max 1), `ActionTuningIds`·`ActionParams`.
- 경기 지표: 081 측정 픽스처 100경기 × 시드 7400·8400(087 방식), `evidence/measure-after.json`. 범위 밖이면 t_lock 0.2 → 0.15 → 0.1 순(FR-15).
- **위험**: 경기 결과가 바뀌어 시드 탐색 E2E 장면(080-gk-contact·090·091·060 등)이 다른 순간을 고를 수 있다 — 탐색은 규칙 기반이라 테스트는 장면을 다시 찾는다. 092 E2E 외 장면은 shot 1회로 에러 없음만 확인하고, 그림이 크게 바뀌면 보고.
- 개정 2 재배분은 유지(핑퐁이 줄어도 진짜 짧은 경합은 남을 수 있다). AC-08은 남는 쌍에 적용.

### 개정 4: 최소 간격 · 태클 거리 · GK (스펙 FR-17~19)
잠금 뒤 측정: 다른 선수 50 ms 안 쌍 48 → 21. `Diagnose_ShortGapSim` 분류: 패스·헤더·GK 배급 직후 1 m 안 선수가 10~50 ms 만에 받기 ≈ 14, 서서 태클한 선수가 공에서 2.3~6 m(태클 성립은 태클러–캐리어 거리만 봄, 공 거리는 슬라이딩만) ≈ 7.
- FR-17: `ActionSystem.Resolve`에 `s != ctx.LastKickSlot && abs − ctx.LastKickSubstep < round(t_min / dt)`면 건너뜀(RNG 전). 킥·헤더(`AerialSystem`)·슛 블록(`ShotSystem`)·몸싸움 흘린 공·포크(`DuelSystem`)가 이미 이 두 값을 기록한다 — **새 상태 없음**(이미 스냅샷에 있는 값). 튜닝 `act.touch.minGap` 0.1 s [제안].
- FR-18: `DuelSystem.OnTackles`의 슬라이딩 전용 공 거리 검사(`ballDist > reach → Miss`, RNG 소비 뒤)를 서서 태클에도 적용. 카운터 `StandFarMiss`.
- FR-19 GK: 새로 걸린 장면을 `GkContactMeterTests` 진단으로 보고 091처럼 ① 동작 후보(`043-anim-map.json` — 바닥 공 앞 1.3 m는 `gk_lunge_low` 후보 추가) ② 접촉점·맞춤 오차 ③ 필요하면 Blender 동작(art 1회 ≈ 20분). 미끄러짐은 루트 보정 변화율·동작 맞춤 순으로 본다. 조정은 항목당 3회 안, 안 되면 멈추고 보고.
- 경기 지표: FR-15(개정 3)처럼 100경기 × 2묶음을 다시 재고 잠금 전(`measure-before-*`) 대비 범위를 본다.

### 측정·기존 테스트 정의 바꾸기 (스펙 FR-10)
- `MotionMeter` 공 측정: 접촉 앞 `BallPullTime` ~ 접촉 뒤 `BallReleaseTime` = `ballPull`(≤ 15 cm), 그 밖 = `ballAfterContact`(≤ 2 cm).
- `ContactAccuracyTests`(043 AC-07 ②): 접촉 순간 화면 공 − 시뮬 공 ≤ 15 cm(보정 상한). ③ 접촉점–화면 공 ≤ 10 cm 그대로.
- `RootCorrectionTests.BallVisual_EqualsSim_AtAndAfterContact` → 접촉 + `BallReleaseTime` 뒤부터 같음, 접촉 순간 되돌림 ≤ 1 cm.
- `BallVisualCorrectionTests`: `AtContact_EqualsSimBall`·`WindowStartsAfterPreviousContact`를 새 트랙 정의(접촉 순간 = pull, 앞 마디에서 이음)로, `ClampedTo15cm` 유지.
- `ContactBallSpeedMeterTests`: 측정 구간에서 접촉 순간·앞 접촉 순간 제외를 없앤다(되돌림이 없어졌으므로 포함해서 판정). 되돌림(AC-06)은 판정으로 바꾼다.
- 043·054 스펙 문서: 043 AC-07 ②, 054 FR-35·AC-06 문장 개정(근거 092 FR-10).

## 모듈 · 파일
| 모듈(asmdef) | 파일 | 역할 |
|---|---|---|
| RoadToPro.Presentation | `Assets/_Project/Presentation/Runtime/Highlight/Logic/ClipConverter.cs` | 접촉 이벤트 시각 = 그 이벤트 공 위치의 시각(`ContactTime`: 공 적분 뒤 판정 종류는 +0.01 s). `EventTime`은 서브스텝 시작 시각으로 남긴다(장면 선택·다이빙 예정 시각용) |
| RoadToPro.Presentation | `Assets/_Project/Presentation/Runtime/Highlight/Logic/EventBallTiming.cs` (새) | 종류·부위 → 서브스텝 시작/끝 분류표 (T01 실측 결과, 근거 주석에 `PhysicsStage` 순서) |
| RoadToPro.Tests.EditMode | `Tests/EditMode/Presentation/Highlight/EventBallTimingTests.cs` (새) | 실경기 시드 7400~7403 전 이벤트: 분류된 시각의 서브스텝 공(raw)과 이벤트 공 차 ≤ 1 cm (분류표 회귀) |
| RoadToPro.Tests.EditMode | `Tests/EditMode/Presentation/Players/BallVisualCorrectionTests.cs` | 합성 기록: 빠른 공 서브스텝 접촉·프레임 경계 접촉·연속 접촉 — 접촉 직전 화면 공 속력 · 접촉 순간 위치 (AC-01) |
| RoadToPro.Tests.EditMode | `Tests/EditMode/Presentation/Highlight/ContactBallSpeedMeterTests.cs` (새) | 실경기 하이라이트 접촉 전부: 접촉 직전 한 프레임 구간 화면 공 순간 속력 / 시뮬 평균 속력 분포, FR-01 위반 수, 고치기 전후 기록 (AC-02, FR-07) |
| RoadToPro.Tests.EditMode | `Tests/EditMode/Presentation/Players/Motion/GkContactMeterTests.cs` | `D34Scenes` 예외 제거 — 054 정의(1 ms 전 화면 공) 하나로 판정 (AC-03) |
| RoadToPro.Tests.EditMode | `Tests/EditMode/Presentation/Players/BallVisualCorrectionTests.cs` | 같은 재생 시각 화면 공이 fps·배속과 무관 (AC-04) |
| RoadToPro.Verification | 화면 등록(`livePlay090`이 있는 곳) + `Data/e2e/092-contact-catchup.json` | 091 장면(시드 20261191 틱 52840)과 55537 접촉 경기를 접촉 −50·−33·−17·−5·0 ms 정지 화면으로 (AC-05) |
| RoadToPro.Presentation | `PL/AnimPlan.cs`(`BallVisualCorrection` → 보정 마디 트랙 `BallPullTrack`: 마디 만들기·`Offset(t)`, `BallReleaseTime` 0.15 [제안]) | 054 보정 이음 (FR-08·09) |
| RoadToPro.Presentation | `Assets/_Project/Presentation/Runtime/Players/Motion/MotionMeter.cs` | `ballPull` 구간에 접촉 뒤 `BallReleaseTime` 포함 (FR-10) |
| RoadToPro.Tests.EditMode | `ContactAccuracyTests`·`RootCorrectionTests`·`BallVisualCorrectionTests`·`ContactSyncTests` | 개정 정의 (AC-06·07) |
| RoadToPro.Presentation | `PL/AnimPlan.cs`(짧은 간격 재배분 `RebalanceShortGaps`, `ShortGapWindow` 0.05 · `ShortGapRootMax` 0.25 [제안]) | FR-12 |
| 문서 | `specs/054-*/spec.md` FR-02 예외 문장 | FR-13 |
| RoadToPro.MatchEngine | `Assets/_Project/MatchEngine/Runtime/Actions/ActionSystem.cs`(`_lockUntil`·`_lockOwner`, `Lock`, 해시·스냅샷), `ActionParams.cs`·`ActionTuningIds`(`LockTime`), `DuelSystem.cs`(탈취 때 `Lock`), `Data/tuning/action.json` | FR-14 |
| RoadToPro.Verification | `Data/perf/092-contact-ball-catchup.json`(IL2CPP 예산, 091 사본), `Verification/Runtime/Bench/SimBench.cs`("092") | AC-12 |
| 문서 | `specs/043-*/spec.md` AC-07 ②, `specs/054-*/spec.md` FR-35·AC-06 | 092 FR-10 개정 문장 |
| 문서 | `specs/README.md` D34, `specs/091-…/spec.md` AC-07 한 줄 | D34 → 092 해결, 091 예외가 092에서 풀렸다는 메모 |

의존 방향 확인: Presentation이 MatchEngine 이벤트 종류·부위를 읽기만 한다. `.claude/rules/10-csharp.md` 위반 없음. MatchEngine·Core는 바꾸지 않는다.

## 데이터 · 스키마
- 새 데이터 파일 없음. 분류표는 시뮬 단계 순서에서 나오는 사실이라 튜닝 값이 아니다. 코드 상수로 두고 근거와 회귀 테스트를 붙인다.
- k_jump 1.5 · v_floor 2 m/s는 측정 테스트의 판정 상수(재생 동작을 바꾸지 않음)로 테스트 코드에 둔다.
- 세이브·리플레이 형식 변경 없음.

## 결정론 · 성능
- 시뮬 코드 변경 없음 → 이벤트·리플레이 해시 그대로. 재생 변환은 같은 클립이면 같은 결과(순수 함수, 정렬 순서 변화 없음 — `ContactKeys`는 시각·Seq로 정렬).
- 시각 보정은 클립 변환 때 한 번(이벤트당 분류 1회). 재생 프레임 경로에는 추가 계산이 없다. GC 0 B/프레임 그대로.
- (개정 3) 틱 경로 변경(수신 판정 비교 1회) → IL2CPP 벤치 1회(AC-12).

## 테스트 전략
| AC | 테스트 / E2E 시나리오 | 종류 | 프로필 |
|---|---|---|---|
| AC-01 | `BallVisualCorrectionTests.FastSubstepContact_NoCatchUp`, `…FrameBoundaryContact_NoCatchUp`, `…BackToBackContacts_NoCatchUp` | 로직 | — |
| AC-02 | `ContactBallSpeedMeterTests.LiveContacts_NoSpeedJump`(분포 출력) + `EventBallTimingTests.LiveEvents_BallMatchesSubstep` | 로직 | — |
| AC-03 | `GkContactMeterTests.SmotherClaimDistribution_HandBallWithin10cm`(예외 없음) + 기존 054·080 접촉 측정(presentation 범위) | 로직 | — |
| AC-04 | `BallVisualCorrectionTests.BallVisual_IndependentOfFpsAndRate` | 로직 | — |
| AC-05 | `e2e/092-contact-catchup` | E2E | mac-m1-1600p |
| AC-06 | `ContactBallSpeedMeterTests.LiveContacts_NoContactSnap` + `BallVisualCorrectionTests.PullTrack_*`(되돌림·풀림·연속 접촉 합성) + `ContactSyncTests.BallAfterContact_2cm_PullCap_15cm` | 로직 | — |
| AC-08 | `ContactBallSpeedMeterTests.LiveContacts_NoSpeedJump`(19건 포함) + `ShortGapRootTests`(새: 합성 10 ms 다른 선수 연속 접촉 — 루트 ≤ 25 cm, 발–화면 공 ≤ 5 cm, 화면 공 FR-01, 미끄러짐) + `LiveShortGap_RootAndSlide`(실경기 대상 접촉 루트·미끄러짐) | 로직 | — |
| AC-09 | `TE/MatchEngine/Actions/LooseBallLockTests.cs`(새: 합성 — 잠금 안 0, 뒤 잡음, 킥 공 예외, 자기 재접촉 쿨다운 그대로) | 로직 | — |
| AC-10 | `LooseBallLockTests.SameSeed_Hash_Checkpoint` (`Determinism`) + `determinism-reviewer` | 결정론 | — |
| AC-11 | 100경기 측정(087 방식) + `ContactBallSpeedMeterTests`(짧은 간격 쌍 수 출력) | 로직 | — |
| AC-12 | `farm.py bench --spec 092` | 성능 | mac-m1 |
| AC-07 | `ContactAccuracyTests.ThirtyScenes_ContactFrameAndBall`(개정) + presentation 범위 접촉·보정 테스트 | 로직 | — |

## 버그 방지
- **같은 종류, 다른 단계**: 클리어·패스·슈팅의 머리/발, 블록(슛 블록 단계)·태클(예약 접촉)·드리블 터치(공 적분 앞) — T01 실측표가 모든 (종류, 부위) 조합을 덮는지 검사한다. 표에 없는 조합이 실측에 나오면 테스트가 실패한다.
- **시각 순서 뒤집힘**: 같은 서브스텝에서 킥(시작) 뒤 받기(끝)가 나오면 +0.01 s로 순서가 유지된다. 반대로 끝 이벤트 뒤 같은 서브스텝 시작 이벤트는 없다(단계 순서). 정렬은 여전히 시각 → Seq. 연속 접촉 합성 테스트로 확인한다.
- **프레임 경계·장면 끝**: +0.01 s가 클립 마지막 프레임을 넘으면 `FrameIndex`가 범위를 넘지 않게 자른다(경계 테스트).
- **082 T07b 보정 창**: 앞 접촉 키 시각이 바뀌므로 `PrevKeyBefore`를 쓰는 보정 창이 계속 앞 접촉 프레임 화면 공을 끌지 않는지 확인한다(기존 082 테스트가 presentation 범위에 있음).
- **다른 장면 영향**: 모든 받기 동작 접촉 시각이 10 ms 늦어진다. 054·080·082~091 접촉 측정과 E2E 시드 탐색 테스트가 presentation 범위에서 그대로 통과하는지 본다. 깨지면 원인을 보고하고 멈춘다.

## 위험 · 미정
- 분류가 종류·부위로 갈리지 않으면(T01) 시뮬 기록 표시가 필요하다. 그때는 스펙 개정(시뮬 이벤트 기록 변경 허용 여부)을 묻는다.
- 30 Hz 직선 보간은 곡선(낙하) 궤적에서 작은 속력 차를 남긴다. 기준(k_jump·v_floor)을 넘는 접촉이 남으면 T01 분포와 함께 보고한다. 이번에는 보정을 더하지 않는다.
- E2E 55537 장면: 이 접촉이 있는 실경기 시드·틱을 하이라이트 화면으로 부르는 방법(기존 `livePlay` 화면 재사용)은 태스크에서 정한다.
