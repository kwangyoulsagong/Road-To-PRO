# 090 — 공중 스마더 손 받기 · 태스크

상태: 완료 (2026-12-07) — 승인 2026-12-07 사용자 "네"
플랜: ./plan.md

규칙: 위에서부터 순서대로. 한 태스크 = 한 커밋 크기. 테스트 태스크를 구현보다 먼저 둔다(실행은 묶어도 됨 — 결과 줄에 적는다).
중간 검증: EditMode는 `.claude/scripts/unity-test.sh EditMode <필터>`, 장면은 `farm.py shot --scenario <장면>` 1개. `farm.py logic --scope auto`·장면은 마지막 T08에서만 1회 (05-sdd). 시뮬 틱 경로 변경 없음 → IL2CPP 벤치 안 돌림.

경로 접두: `PL/` = `Assets/_Project/Presentation/Runtime/Players/Logic/`, `PD/` = `Assets/_Project/Presentation/Players/Data/`, `TE/` = `Assets/_Project/Tests/EditMode/`, `VS/` = `Assets/_Project/Verification/Runtime/Samples/Highlight/`

## A. 진단 · 테스트
- [x] T01 [테스트] 공중 스마더 측정 대상 — 파일: `TE/Presentation/Players/Motion/GkContactMeterTests.cs`(`LiveKeeperScenes`: smother 종류 개수 제한 해제(FR-03), 새 대상 `aerial-smother` = 손 받기 + 같은 순간 ±1/60 s 같은 GK 스마더 + 공 ≥ `KeeperMotion.BandLowMax`; `SmotherClaimDistribution_HandBallWithin10cm`에 aerial-smother 1건 이상 · 손–공 ≤ 10 cm · ±33 ms, 장면별 공 높이·앞 거리·클립·손–공 출력) — 검증: 필터 `GkContactMeterTests` 실행 → **고치기 전 실패 확인**(43585 `gk_catch_high` 38.6 cm 재현), 1.48 m 장면 결과 기록 (AC-01) — 결과: 고치기 전 실패 재현 `gk-smother-43585 gk_catch_high 손–공 38.6 cm`(공 높이 1.55·앞 1.17 m). 공중 스마더 2건: 30953(1.48 m·앞 1.26) `gk_lunge_mid` 7.8 cm 이미 통과. 스마더 4장면 → 제한 해제 뒤에도 4장면(이 시드 스마더가 4건)
- [x] T02 [테스트] 후보 단위 — 파일: `TE/Presentation/Players/KeeperMotionTests.cs`(`AerialSmother_AddsForwardLunge`(공 0.60·1.49·1.50·1.80 m → 높이 구간 후보 + `SmotherAerial` 후보, 순서 고정·중복 없음), `GroundSmother_Unchanged`(0.59 m → 스마더 + 땅볼 잡기 그대로), `HandReceive_NoSmother_Unchanged`(짝 없음·다른 GK·1/60 s 초과 → 높이 구간 후보만), `AerialSmother_SameInput_SameCandidates`, `SmotherAerialKeyMissing_FallsBack`(키 없으면 지금 동작)) — 검증: 컴파일 (AC-01·02·03) — 결과: 5개 추가(`Interception`·Hand 합성 이벤트, 키 제거 지도는 정규식으로 `SmotherAerial` 줄 삭제 후 `AnimationMap.Parse`)

## B. 구현
- [x] T03 매핑 데이터 · 읽기 — 파일: `PD/043-anim-map.json`(`keeper.SmotherAerial: ["gk_lunge_mid"]`, `_doc` 090 한 줄), `PL/AnimationMap.cs`(enum 아닌 키 `SmotherAerial` 파싱 → `KeeperSmotherAerial` 목록, 없으면 빈 목록; 기존 키 파싱에서 모르는 키로 실패하지 않게) — 검증: `AnimationMapTests` + 컴파일 (FR-01 데이터) — 결과: `SmotherAerial`은 `Smother` 바로 뒤, 파서는 enum 파싱 전에 이 키를 따로 읽음 → `KeeperSmotherAerial`(int[])
- [x] T04 `KeeperMotion.Candidates` 공중 스마더 분기 — 파일: `PL/KeeperMotion.cs`(손 받기 분기: `HasSmotherAt` && 공 ≥ `BandLowMax` → 높이 구간 후보(CatchChest/ClaimJump) + `KeeperSmotherAerial` 합침, 중복 제외) — 검증: `KeeperMotionTests` + `GkContactMeterTests` 전체(T01 aerial-smother 통과 · smother·claim·roll·다이빙 그대로) + 080 포즈 해시 테스트 (AC-01·02·03) — 결과: KeeperMotionTests·AnimationMapTests·GkContactMeterTests 40/40 통과. 43585 38.6 → **7.1 cm**(`gk_lunge_mid`, 루트 보정 −0.08·0.05, 손 IK 0.23 m), 30953 7.8 cm, 땅볼 스마더 4.2·5.2·5.5 cm 그대로
- [x] T05 (조건부 — T04에서 aerial-smother 손–공 > 10 cm일 때만) 앞으로 뛰며 높은 공 받기 동작 — 파일: `Art/Blender/scripts/player/clips/keeper.py`(`gk_lunge_high`, 접촉점 공 높이·앞 거리 측정값 기준)·`keeper_fits.json`·`PD/043-anim-map.json`(`SmotherAerial`에 추가), 생성 결과 + 무대 씬 재생성 — 검증: 생성기 1회 + 054 미끄러짐·순간 회전 테스트(모든 배속) + `GkContactMeterTests`, 클립 메모리 증가 기록(Q3) — 건너뛰면 결과 줄에 "해당 없음(T04 통과)" (AC-04) — 결과: **해당 없음(T04 통과)** — 새 동작·Blender 변경 없음, art 안 돌림

## C. E2E
- [x] T06 공중 스마더 장면 찾기 — 파일: `VS/FeelSceneCoverage.cs`(`IsAerialSmother` 판정(손 받기 + 같은 순간 스마더 + 공 ≥ 0.6 m) · 마스크 비트 · 플레이어 시드 탐색 포함), `VS/HighlightScreen.cs`(플레이어 빌드 `tool-feel-search` 결과 `Seed090AerialSmother`, 화면 `livePlay090`(`PlayFresh`)·`live.freeze090`(접촉 순간 정지)) — 검증: 플레이어 빌드 768시드 탐색 1회(player.log), 0건이면 멈추고 사용자에게 묻기 (AC-05 준비) — 결과: 플레이어 768시드 중 공중 스마더 **52시드**, 첫 시드 20261191 → `Seed090AerialSmother`(player.log "090 탐색"). 판정 = 손 받기 + 같은 선수 Smother 같은 틱 서브스텝 ±1 + 공 Z ≥ 0.6 m. 정지 화면은 접촉 순간(`live.freeze090`)과 0.3 s 전(`live.freeze090.pre`) 2개. farm 판정 timeout은 탐색 도구 설계(끝없는 대기)라 정상
- [x] T07 E2E 시나리오 — 파일: `Data/e2e/090-aerial-smother.json`(접촉 순간 정지 + 중계 화면, `mac-m1-1600p`, AC-05) — 검증: `farm.py shot --scenario 090-aerial-smother` 1회, 스크린샷 직접 확인 (AC-05) — 결과: candidate 2장(장면 39 t=5284.08), 직접 확인 — 접촉 순간 GK 두 손이 가슴 높이에서 공을 잡음(화면 공 (50.4, 1.3, 3.9) · GK (51.1, 4.1)). 콘솔 에러 0

## D. 마무리
- [x] T08 `/verify 090` — 커밋 후 1회씩: `farm.py logic --spec 090 --scope auto`(Presentation·Verification 변경 → presentation·verification 범위 예상), `farm.py shot --scenario 090-aerial-smother`(mac-m1-1600p) + 캡처 아티팩트로 사용자 육안 승인, T05를 했으면 `farm.py art --spec 090`(≈ 7분). 벤치는 "틱 경로 변경 없음"으로 기록. 콘솔 에러·경고 0. 리포트 아티팩트 발행 → 증거 커밋 1번, spec·plan·tasks 상태 `완료`, README 090 행·D33 갱신 (AC 전체) — 결과: `farm.py logic --spec 090 --scope auto` → Architecture·Presentation·Verification 범위 975, 통과 964·Explicit 11·실패 0·컴파일 에러 0(결정론 16/16 포함 — 시뮬 코드 무변경: main 대비 diff에 MatchEngine·Core 없음). `farm.py shot --spec 090 --scenario 090-aerial-smother`(로직 뒤 리포트 합치기, 승인본과 같은 자세 — 화소 차이 1.2 %는 잔디 노이즈) · AC-05 육안 승인 사용자 "확인 완"(`evidence/approval.md`). art·벤치 해당 없음(Blender·틱 경로 변경 없음). 콘솔 에러 0. 리포트 https://claude.ai/artifact/D4yVfGNUrXGhwppqri6U6U
