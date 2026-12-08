# 090 — 공중 스마더 손 받기 · 플랜

상태: 완료 (2026-12-07) — 승인 2026-12-07 사용자 "네"
스펙: ./spec.md

## 접근
원인은 동작 후보다. 공중 스마더 손 받기는 지금 공 높이만 보고 가슴 받기(< 1.5 m: `gk_catch_chest`·`gk_lunge_mid`) 또는 클레임(≥ 1.5 m: `gk_claim_jump`·`gk_catch_high`)으로 나뉜다. 그래서 1.55 m 공은 앞으로 뻗는 동작 없이 제자리 머리 위 받기(`gk_catch_high`, 접촉점 앞 0.39 m)만 후보로 받는다. 이미 있는 `gk_lunge_mid`는 "앞으로 크게 내디디며 가슴~머리 높이 공 잡기"(접촉점 높이 1.30·앞 1.00 m, 높이 범위 0.6~1.8 m)다. 장면 43585(공 높이 1.55·앞 1.17 m)와의 차이는 약 0.30 m이고, 루트 보정 10 cm와 손 IK 30 cm(080) 안에 든다.

그래서 **시뮬은 그대로 두고** `KeeperMotion.Candidates`의 손 받기 분기만 고친다. 같은 순간 스마더와 짝이고 공 높이가 0.6 m 이상이면, 높이 구간 후보(가슴 받기 또는 클레임)에 앞 덮치기(`gk_lunge_mid`)를 합친다. 그다음 080 FR-03의 접촉 오차 최소 선택(`ActionClipSelector`)이 고른다. 땅볼 스마더에 땅볼 잡기 후보를 합친 059 T20a와 같은 방식이다.

새 동작(앞으로 뛰며 높은 공 받기)은 **측정 결과 10 cm를 넘을 때만** 만든다. 이 경우는 조건부 태스크로 두고(스펙 Q2), 만들지 않으면 AC-04는 "해당 없음"이다.

다른 방법도 검토했다. 매핑 표에 공중 스마더용 새 종류(`KeeperMotionKind`)를 추가하는 방법은 시뮬 enum(MatchEngine)을 건드려 FR-04와 충돌하므로 고르지 않았다. 앞 덮치기 클립 이름은 코드에 직접 쓰지 않고, 매핑 표의 `CatchChest` 후보 중 앞 덮치기를 가져오는 대신 **매핑 표 `keeper`에 데이터 키 `SmotherAerial`을 추가**하고 Candidates가 그 키를 읽는다(`AnimationMap`이 enum 아닌 키를 따로 읽음).

## 모듈 · 파일
| 모듈(asmdef) | 파일 | 역할 |
|---|---|---|
| RoadToPro.Presentation | `Assets/_Project/Presentation/Runtime/Players/Logic/KeeperMotion.cs` | 손 받기 분기: 공중 스마더(짝 스마더 + 공 ≥ `BandLowMax`)면 높이 구간 후보 + `SmotherAerial` 후보를 합친다(중복 제외, 순서 고정) |
| RoadToPro.Presentation | `Assets/_Project/Presentation/Runtime/Players/Logic/AnimationMap.cs` | 지금 `KeeperCandidates`는 `(KeeperMotionKind, DiveHeight)` 키만 읽는다 → `keeper` 섹션의 enum 아닌 키 `SmotherAerial`을 파싱해 `KeeperSmotherAerial` 목록으로 둔다(없으면 빈 목록) |
| 데이터 | `Assets/_Project/Presentation/Players/Data/043-anim-map.json` | `keeper.SmotherAerial: ["gk_lunge_mid"]` + `_doc`에 090 한 줄 |
| Tests | `Assets/_Project/Tests/EditMode/Presentation/Players/Motion/GkContactMeterTests.cs` | `LiveKeeperScenes`: smother 종류는 개수 제한 없이 전부 뽑는다(FR-03). 새 대상 `aerial-smother` = 손 받기 + 짝 스마더 + 공 ≥ 0.6 m. `SmotherClaimDistribution_HandBallWithin10cm`에서 1건 이상 + 손–공 ≤ 10 cm·±33 ms(AC-01) |
| Tests | `Assets/_Project/Tests/EditMode/Presentation/Players/KeeperMotionTests.cs` | 합성 이벤트로 후보 단위 테스트: 공중 스마더 → 앞 덮치기 포함, 땅볼 스마더·짝 없는 손 받기 → 지금과 같음, 같은 입력 2회 같은 후보 |
| Verification | `Assets/_Project/Verification/Runtime/Samples/Highlight/FeelSceneCoverage.cs` | `IsAerialSmother`(손 받기 + 같은 순간 스마더 + 공 ≥ 0.6 m) 마스크 비트, 플레이어 시드 탐색(`tool-feel-search`)에 포함 |
| Verification | `Assets/_Project/Verification/Runtime/Samples/Highlight/HighlightScreen.cs` | `Seed090AerialSmother`(플레이어 빌드 탐색 결과), 화면 `livePlay090`(`PlayFresh`)·`live.freeze090`(접촉 순간 정지) |
| 데이터 | `Data/e2e/090-aerial-smother.json` | 접촉 순간 정지 화면 + 중계 화면 캡처, AC-05 |
| (조건부) 아트 | `Art/Blender/scripts/player/clips/keeper.py`·`keeper_fits.json`, 생성 결과 | T 조건부: `gk_lunge_high`(앞으로 뛰며 높은 공 받기) — AC-01이 기존 후보로 실패할 때만 |

의존 방향 확인: `.claude/rules/10-csharp.md` 위반 없음. Presentation과 Verification만 바꾸고 MatchEngine·Core는 건드리지 않는다.

## 데이터 · 스키마
- `043-anim-map.json` `keeper.SmotherAerial`: 클립 이름 배열. 키가 없거나 비어 있으면 높이 구간 후보만 쓴다(지금 동작).
- 세이브·시뮬 스키마 변경 없음.

## 결정론 · 성능
- 시뮬 무변경이라 시뮬 해시는 main과 같다. AC-03은 기존 결정론 테스트(시드 해시)와 080 포즈 해시 테스트로 확인한다.
- 후보 합치기는 이벤트당 1회, 리스트 순서는 높이 구간 후보 다음 `SmotherAerial` 후보로 고정한다. 재생 준비 시점에만 돌고 프레임 경로가 아니다. 080 AC-07 손 IK·선택 시간은 기록만 한다.
- 틱 경로 변경이 없으므로 IL2CPP 벤치는 돌리지 않는다. Core 변경이 없으므로 `--scope auto`는 `presentation` 범위로 정해질 예정이다(Verification도 바뀌므로 `verification` 포함).

## 테스트 전략
| AC | 테스트 / E2E 시나리오 | 종류 | 프로필 |
|---|---|---|---|
| AC-01 | `GkContactMeterTests.SmotherClaimDistribution_HandBallWithin10cm`(aerial-smother 대상, 1건 이상, 43585 포함) · `KeeperMotionTests.AerialSmother_AddsForwardLunge` | 로직 | — |
| AC-02 | `GkContactMeterTests.GkContacts_HandBallWithin10cm`·`SmotherClaimDistribution_…`(smother·claim·roll)·`KeeperMotionTests.GroundSmother_Unchanged`·`HandReceive_NoSmother_Unchanged` | 로직 | — |
| AC-03 | `GoalkeeperDeterminismTests`(시드 해시, 무변경 확인) · 080 포즈 해시 테스트 · `KeeperMotionTests.AerialSmother_SameInput_SameCandidates` | 결정론 | — |
| AC-04 | (조건부) 새 동작 추가 시 054 미끄러짐·순간 회전 테스트 + `farm.py art --spec 090`. 추가 안 하면 리포트에 "해당 없음" | 로직 | — |
| AC-05 | `e2e/090-aerial-smother`(`livePlay090`·`live.freeze090`) | E2E | mac-m1-1600p |

## 버그 방지
- **경계값**: 공 높이가 정확히 0.6 m면 공중 스마더로 본다(지금 `< BandLowMax`가 땅볼이라 ≥ 0.6은 공중). 1.5 m 경계는 높이 구간 후보만 바꾸고 `SmotherAerial`은 양쪽 모두 합친다. 단위 테스트로 0.59·0.60·1.49·1.50을 확인한다.
- **짝 판정**: 스마더 이벤트가 다른 GK이거나 1/60 s를 넘으면 공중 스마더가 아니다. 기존 `HasSmotherAt`를 재사용하고 단위 테스트로 확인한다.
- **스마더 이벤트 자체 건너뛰기**(`SupersededSmother`)는 그대로다. 받기 이벤트가 동작을 맡는다.
- **측정 개수 제한 해제의 부작용**: smother 장면만 해제하고 claim·roll·throw는 4개 그대로 둔다. 테스트 시간 증가는 실행 결과에 기록한다.
- **표본 흔들림**: 시뮬 무변경이라 7400~7403 장면은 그대로다. 다만 E2E 시드는 에디터와 플레이어가 다르므로(060 교훈) 플레이어 빌드 탐색으로 고른다.
- **잡은 결과 모순**: `gk_lunge_mid`가 공중 스마더의 "덮치기"로 보이는지는 AC-05 육안으로 확인한다.

## 위험 · 미정
- `gk_lunge_mid`로 10 cm에 못 들면(앞 1.17 m는 접촉점보다 0.17 m 더 멀다) 조건부 새 동작 태스크로 간다. 그러면 `farm.py art`(≈ 7분)와 클립 메모리 기록(Q3)이 추가된다.
- 1.48 m 장면(`gk_lunge_mid` 이미 후보)은 지금도 통과하는지 첫 태스크 진단에서 확인한다.
- 플레이어 768시드 탐색에서 보이는 공중 스마더가 0건일 수 있다. 그때는 E2E 장면을 정하는 방법을 사용자에게 묻는다.
