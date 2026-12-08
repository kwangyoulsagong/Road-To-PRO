# 091 — 1v1 덮치기 중 높은 공 받기는 스마더가 아니다 · 플랜

상태: 완료 (2026-12-08): AC-01~07 통과 — 로직 2198(통과 2172, 건너뜀 25, 실패 0, 결정론 110/110), IL2CPP 벤치 9/9(결정 틱 5.36 µs, GC 0), art 49/49, 높은 공 손 받기 13건 ≤ 10 cm(55537 D34 예외), 기록 변화 4경기 높은 공 Smother 2건 제거, AC-04 육안 승인(2026-12-08 "네"). 리포트 https://claude.ai/artifact/XPdnPsvs2N85hNqhXnJziu (이전: 승인됨 — 범위 확대 개정 승인 (2026-12-07 사용자 "네", 개정 사유 "091에서 같이 고치기"). 처음 승인 2026-12-07 사용자 "네")
스펙: ./spec.md

## 접근
고칠 곳은 스마더 이벤트를 내는 한 곳(`GoalkeeperSystem.OnKeeperClaim`)뿐이다. 1v1 덮치기 중 손으로 잡았을 때, 잡는 순간 공 높이(`at.Z`, `ActionSystem.Claim`이 넘기는 `ball.Position`)가 `gk.oneOnOne.smotherMaxHeight`(h_smother, [제안] 0.6 m) 이상이면 Smother 이벤트를 내지 않는다. 덮치기 계획 해제(`ClearOneOnOne`)와 손 보유 시계(074)는 지금처럼 그대로 돈다. 그래서 GK 상태·난수·위치가 바뀌지 않는다. 손 받기 이벤트(BallRecovered·Interception·PassReceived, Part = Hand)는 `Claim`이 먼저 내므로 그대로 남는다. 시뮬 안에서 Smother 이벤트를 읽는 곳은 없다(확인: MatchEngine·Career에서 읽는 곳 0). 테스트 지표 `MatchFeelMetrics`와 3D·검증 코드만 읽는다.

3D: 스마더 짝이 없어지면 1.55 m 공(43585)은 `ClaimJump` 후보(`gk_claim_jump`·`gk_catch_high`)로만 가서 38.6 cm로 돌아간다. 그래서 매핑 표 `keeper.ClaimJump`에 `gk_lunge_mid`(앞으로 내디디며 가슴~머리 높이 받기, 높이 범위 0.6~1.8 m)를 넣는다. `CatchChest`에는 이미 들어 있다. 고르는 건 지금처럼 접촉 오차 최소(080 FR-03)다. 그러면 090의 `SmotherAerial` 키와 `Candidates`의 "짝 스마더 + 높은 공" 분기는 생길 수 없는 경우가 되므로 지운다(FR-04).

다른 방법도 검토했다. `SmotherAerial`을 남겨 두는 방법은 죽은 데이터·경로라 버렸다. 시뮬이 손 받기 이벤트에 "덮치기 중" 비트를 붙이는 방법은 기록 형식 추가라 이번 범위("스마더를 빼기만")보다 넓어 버렸다. 장면 찾기는 다른 방법(아래 Verification)으로 한다.

**FR-02 검증 방법**: 같은 코드로 h_smother를 아주 크게(튜닝 최대 10 m — 옛 동작: 높이 무관 항상 Smother) 둔 경기와 기본값 경기를 같은 시드로 돌려 비교한다. 매 틱 선수 22명·공 위치(체크포인트 리플레이 클립), 득점·결과가 같아야 한다. 이벤트 목록은 옛 쪽에서 높은 공 Smother를 빼고 Seq·RelatedSeq를 빼고 비교하면 같아야 한다. 090 커밋 코드를 따로 돌리지 않아도 된다.

## 개정: 높은 손 받기 동작 보강 (FR-08·09, AC-07)
2026-12-07 T04 측정(13건 중 7건 > 10 cm) 원인과 대응. 접촉점은 GK 기준 (옆, 높이, 앞) m이고, 고르는 규칙은 080 FR-03 접촉 오차 최소, 보정은 루트 10 cm + 손 IK 그대로.

| 안 닿은 경우 | 원인 | 대응 |
|---|---|---|
| 허리 높이 0.64~0.78 m · 앞 0~0.6 m (31601·31604·42475·44135) | 0.6~1.0 m 높이 받기 동작 없음 — 가슴 받기(접촉 높이 ≈ 1.1~1.3)·땅볼 받기(0.12)로 대신 | 새 `gk_catch_waist`: 무릎 굽혀 허리 앞에서 두 손 받기, 목표 (0, 0.78, 0.35), 높이 범위 0.5~1.0 |
| 허리 높이 · 앞 0.9~1.4 m (37693·55537) | 앞 덮치기 중간(`gk_lunge_mid`, 1.30/1.00)·낮음(`gk_lunge_low`, 0.12/1.65) 사이가 빔 | 새 `gk_lunge_waist`: 앞으로 크게 내디디며 허리 높이 받기, 목표 (0, 0.72, 1.25), 높이 범위 0.4~1.0 |
| 가슴 1.26 m · 몸 가까이 (14383) | `gk_catch_chest` 맞춤 오차 0.22 m — 팔이 목표 (0, 1.10, 0.45)에 못 미친 채 만들어짐 | `gk_catch_chest` 몸 자세·목표를 고쳐 맞춤 오차 ≤ 0.10 m(다른 받기 동작 수준 0.085~0.09) |
| 머리 1.52 m · 몸 가까이 (51494) | 머리 위 받기(`gk_catch_high`, 2.05/0.30, 점프)만 있음 | 새 `gk_catch_head`: 서서 얼굴 앞 받기, 목표 (0, 1.55, 0.30), 높이 범위 1.3~1.8 |

- 매핑: `CatchChest` += `gk_catch_waist`·`gk_lunge_waist`·`gk_catch_head`, `ClaimJump` += `gk_catch_head`. `CatchGround`는 그대로(0.6 m 미만).
- 생성: `Art/Blender/scripts/player/clips/keeper.py`에 3개 + `gk_catch_chest` 수정 → `keeper_fits.json` 갱신, `gen_player.py`로 플레이어 에셋 재생성(≈ 12분), 무대 씬 재생성(`PlayerSceneSetup.Generate`·`HighlightSceneSetup.Generate`, 060 절차). `Art/LICENSES.csv` 변경 없음(자체 제작).
- 검증: `GkContactMeterTests` high-receive 전부 ≤ 10 cm(AC-07), 080 `GkContacts_HandBallWithin10cm`·`SmotherClaimDistribution_…`, 054 미끄러짐·순간 회전(`GkContactMeterTests` GK 구간 미끄러짐·`KeeperMotionTests` 동작 회귀), Blender 테스트(`Art/Blender/tests` GK 클립)·`farm.py art --spec 091`, `080-gk-contact` 장면 재촬영.
- 접촉점 값은 첫 생성 뒤 측정으로 조정한다(3회 안에 안 닿는 장면이 남으면 멈추고 보고).

## 모듈 · 파일
| 모듈(asmdef) | 파일 | 역할 |
|---|---|---|
| 데이터 | `Data/tuning/goalkeeper.json` | `gk.oneOnOne.smotherMaxHeight` default 0.6, min 0, max 10, unit m, tag `[제안]`, source 091 FR-01(080 높이 구간 "낮음" 경계와 같음) |
| RoadToPro.MatchEngine | `MatchEngine/Runtime/Goalkeeper/GoalkeeperTuningIds.cs`·`GoalkeeperParams.cs` | `OneOnOneSmotherMaxHeight` 읽기 |
| RoadToPro.MatchEngine | `MatchEngine/Runtime/Goalkeeper/GoalkeeperSystem.cs` | `OnKeeperClaim`: `hands && plan.OneOnOne == Smother && at.Z < OneOnOneSmotherMaxHeight`일 때만 Smother 이벤트 |
| 데이터 | `Assets/_Project/Presentation/Players/Data/043-anim-map.json` | `keeper.ClaimJump`에 `gk_lunge_mid` 추가, `SmotherAerial` 키 삭제, `_doc` 091 한 줄 |
| RoadToPro.Presentation | `Presentation/Runtime/Players/Logic/KeeperMotion.cs`·`AnimationMap.cs` | 090 공중 스마더 분기·`KeeperSmotherAerial` 삭제 |
| Tests | `Tests/EditMode/MatchEngine/Goalkeeper/KeeperSmotherRecordTests.cs`(새) | AC-01 단위(덮치기 중 손 잡기, 공 높이 0.59/0.60/1.5 m → Smother 1/0/0건, 손 받기 1건), AC-02 두 경기 비교(7400~7403, 병렬, 결정론 카테고리), AC-06 기록 변화(사라진 Smother 수·`smothers`·GK 수비 행동 수 출력) |
| Tests | `Tests/EditMode/Presentation/Players/Motion/GkContactMeterTests.cs` | 090 `aerial-smother` 대상 → `high-receive`(GK 손 받기, 공 ≥ 0.6 m, 스마더 짝 무관). 이런 장면을 모두 뽑기 위해 손 받기 중 공 ≥ 0.6 m는 claim 4개 제한에서 뺀다(FR-05). 1건 이상 + ≤ 10 cm·±33 ms |
| Tests | `Tests/EditMode/Presentation/Players/KeeperMotionTests.cs` | 090 공중 스마더 테스트 5개 → `HighReceive_IncludesForwardLunge`(0.60·1.49·1.50·1.80 m, 짝 스마더 있든 없든 같은 후보), `GroundSmother_Unchanged` 유지, `SmotherAerialKeyMissing_FallsBack` 삭제 |
| Verification | `Verification/Runtime/Samples/Highlight/FeelSceneCoverage.cs` | `IsAerialSmother` → `IsOneOnOneHighCatch(log, k)`: 높은 GK 손 받기(Z ≥ 0.6) + 같은 GK의 직전 1v1 단서. 시뮬 기록에 덮치기 상태가 없으므로 "같은 GK의 KeeperRush 이벤트 뒤 N s 안" 같은 근사를 쓴다. 근사 규칙은 T06에서 측정 시드로 맞추고, 090 시드 20261191 같은 접촉을 찾는지 확인. 마스크 이름 `KeeperHighCatch1v1` |
| Verification | `Verification/Runtime/Samples/Highlight/HighlightScreen.cs` | `FreezeAerialSmother` → 새 판정, 090 화면(`livePlay090`·`live.freeze090*`) 유지, 091 화면은 같은 화면 재사용 |
| 데이터 | `Data/e2e/091-high-catch.json` | 시드 20261191, 접촉 순간·0.3 s 전, AC-04 |
| 아트 (개정) | `Art/Blender/scripts/player/clips/keeper.py`·`keeper_fits.json`·`Art/Blender/scripts/player/preview.py`(미리보기 목록), 생성 결과 `Assets/_Project/Presentation/Players/Generated/*`, 무대 씬 | 위 "개정" 표 |
| 데이터 (개정) | `Assets/_Project/Presentation/Players/Data/043-anim-map.json` | 위 매핑 |
| 성능 | `Data/perf/091-aerial-catch-not-smother.json`·`Verification/Runtime/Bench/SimBench.cs` | 073과 같은 워크로드(`ShotAerial` + `OnBall` + `KeeperLeave`) "091" 등록. IL2CPP 예산은 073 사본(결정 틱 ≤ 12 µs, 온볼 ≤ 90 µs, 실경기 틱 GC 0 B) |

의존 방향 확인: `.claude/rules/10-csharp.md` 위반 없음. MatchEngine은 Presentation 기준값을 참조하지 않고, 같은 0.6 m를 튜닝 데이터로 따로 둔다.

## 데이터 · 스키마
- 튜닝 1개 추가(위). 이벤트 종류·필드 변경 없음. 세이브 영향 없음.
- 매핑 표: `ClaimJump` 배열 1개 추가, `SmotherAerial` 삭제.

## 결정론 · 성능
- 추가 연산은 손 잡기 순간 float 비교 1회. 난수 소비·순회 순서·할당 변화 없음.
- 이벤트 기록이 바뀌므로 Seq가 뒤로 밀린다. Seq를 쓰는 곳(RelatedSeq·로그 prefix 해시·하이라이트 선택)이 Smother에 의존하지 않는지 결정론 리뷰에서 본다.
- 벤치: 틱 경로(물리 단계 → `Claim` → `OnKeeperClaim`)라 마지막에 `farm.py bench --spec 091` 1회.

## 테스트 전략
| AC | 테스트 / E2E 시나리오 | 종류 | 프로필 |
|---|---|---|---|
| AC-01 | `KeeperSmotherRecordTests.SmotherEvent_OnlyBelowMaxHeight`(0.59·0.60·1.5 m) | 로직 | — |
| AC-02 | `KeeperSmotherRecordTests.HighCatchRecord_DoesNotChangeMatch`(7400~7403, h 기본 vs 10 m) · 기존 Determinism 카테고리 | 결정론 | — |
| AC-03 | `GkContactMeterTests.SmotherClaimDistribution_HandBallWithin10cm`(high-receive) · `GkContacts_HandBallWithin10cm` · `KeeperMotionTests.HighReceive_IncludesForwardLunge`·`GroundSmother_Unchanged` | 로직 | — |
| AC-04 | `e2e/091-high-catch` | E2E | mac-m1-1600p |
| AC-05 | `farm.py bench --spec 091`(`Data/perf/091-…json`) | 성능 | mac-m1 |
| AC-06 | `KeeperSmotherRecordTests.RecordChange_Logged`(출력 + 리포트 메모) | 로직 | — |
| AC-07 | `GkContactMeterTests.SmotherClaimDistribution_HandBallWithin10cm`(high-receive 전부) · `GkContacts_HandBallWithin10cm` · GK 구간 미끄러짐 테스트 · Blender GK 클립 테스트 · `farm.py art --spec 091` · `e2e/080-gk-contact` 재촬영 | 로직 | mac-m1-1600p(장면) |

## 버그 방지
- **경계**: `at.Z == h`는 높은 공(이벤트 없음). 090 3D 분기 `≥ BandLowMax`와 같은 방향이다. 단위 테스트로 0.59·0.60을 확인한다.
- **덮치기 계획 해제는 그대로**: 높은 공이라도 `ClearOneOnOne`·`StartHold`는 지금처럼 돈다. 바뀌는 건 Emit뿐임을 AC-02가 잡는다.
- **3D 회귀**: `ClaimJump` 후보가 늘어 일반 크로스 클레임 장면이 다른 클립을 고를 수 있다. 접촉 오차가 더 작을 때만 바뀌므로 손–공은 나빠지지 않지만, claim 측정·080 AC-05 장면은 T04 측정으로 확인한다.
- **E2E 근사 판정 오탐**: 1v1이 아닌 높은 손 받기를 장면으로 고를 수 있다. 090 시드 같은 접촉(틱 52840 부근)을 찾는지 로그로 확인한다.
- **지표 변화**: `smothers`가 줄고 GK 수비 행동 수에서 Smother 중복 1건이 빠질 수 있다. 판정 아닌 기록이며, 이 지표를 하한으로 쓰는 테스트가 있으면 T03에서 드러난다.

## 위험 · 미정
- (개정) 새 동작 3개 + 수정 1개로 클립 메모리가 늘어난다(기록만, Q3). 에셋 재생성 ≈ 12분·art ≈ 7분이 접촉점 조정마다 반복될 수 있다 — 조정은 생성기 단독 1회씩, art는 마지막 1회.
- (개정) 받기 후보가 늘어 다른 장면(클레임·080 GK 3장면)이 다른 동작을 고를 수 있다 — 접촉 오차가 더 작을 때만 바뀌지만 장면 재촬영으로 확인.
- 근사 장면 판정(KeeperRush 뒤 N s)이 090 접촉을 못 찾으면 → 플레이어 탐색에서 높은 GK 손 받기 + 상대 캐리어가 직전에 찬 공으로 다시 정의하고, 그래도 안 되면 사용자에게 묻는다.
- Q1 h_smother 0.6 m [제안] — 사용자 확인(스펙 승인으로 받음, 값 이견 없음).
