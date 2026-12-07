# 091 — 1v1 덮치기 중 높은 공 받기는 스마더가 아니다 · 태스크

상태: 승인됨 — 범위 확대 개정 승인 (2026-12-07 사용자 "네", 개정 사유 "091에서 같이 고치기"; T05a~T05d 추가, T09 art 추가). 처음 승인 2026-12-07 사용자 "네"
플랜: ./plan.md

규칙: 위에서부터 순서대로. 한 태스크 = 한 커밋 크기. 테스트 태스크를 구현보다 먼저 둔다(실행은 묶어도 됨 — 결과 줄에 적는다).
중간 검증: EditMode는 `.claude/scripts/unity-test.sh EditMode <필터>`, 장면은 `farm.py shot --scenario <장면>` 1개. `farm.py logic --scope auto`·`bench`·장면은 마지막 T09에서만 1회 (05-sdd).

경로 접두: `GK/` = `Assets/_Project/MatchEngine/Runtime/Goalkeeper/`, `PL/` = `Assets/_Project/Presentation/Runtime/Players/Logic/`, `PD/` = `Assets/_Project/Presentation/Players/Data/`, `TE/` = `Assets/_Project/Tests/EditMode/`, `VS/` = `Assets/_Project/Verification/Runtime/Samples/Highlight/`

## A. 기반
- [x] T01 튜닝 · 벤치 준비 — 파일: `Data/tuning/goalkeeper.json`(`gk.oneOnOne.smotherMaxHeight` 0.6 m, min 0, max 10, `[제안]`, source 091 FR-01), `GK/GoalkeeperTuningIds.cs`·`GK/GoalkeeperParams.cs`(`OneOnOneSmotherMaxHeight`), `Data/perf/091-aerial-catch-not-smother.json`(073 IL2CPP 예산 사본, AC-05), `Assets/_Project/Verification/Runtime/Bench/SimBench.cs`("091" = 073 워크로드) — 검증: 컴파일 + 튜닝 로더 테스트(`TuningLoader` 관련 필터) (AC-05 준비) — 결과: 튜닝 `gk.oneOnOne.smotherMaxHeight`(0.6, `[제안]`), `OneOnOneSmotherMaxHeight`, `Data/perf/091-…json`(073 IL2CPP 예산 사본, AC-05), SimBench "091" = 073 워크로드. 컴파일 OK(T03 실행으로 확인), 기본값 일치는 기존 `KeeperMappingTests`가 잡음(결정론 리뷰)

## B. 시뮬 기록
- [x] T02 [테스트] 스마더 기록 — 파일: `TE/MatchEngine/Goalkeeper/KeeperSmotherRecordTests.cs`(`SmotherEvent_OnlyBelowMaxHeight`(덮치기 중 손 잡기 공 0.59·0.60·1.5 m → Smother 1·0·0, 손 받기 1·1·1), `HighCatchRecord_DoesNotChangeMatch`(시드 7400~7403 병렬, h 기본 vs 10 m: 틱별 선수·공 위치·득점·결과 같음, 이벤트는 높은 공 Smother 제외·Seq/RelatedSeq 무시하고 같음, 같은 시드 2회 로그 해시 같음 — `Determinism` 카테고리), `RecordChange_Logged`(사라진 Smother 수·`smothers`·GK 수비 행동 수 출력)) — 검증: 필터 실행 → 고치기 전 `SmotherEvent_OnlyBelowMaxHeight` 실패 확인 (AC-01·02·06) — 결과: 고치기 전 `HighCatchRecord_DoesNotChangeMatch` 실패 확인(7401 30953·7403 43585 Smother만 다르고 위치는 매 틱 같음). 플랜과 달라진 점: AC-01 단위는 경기 상태를 만들기 어려워 판정을 정적 함수 `GoalkeeperSystem.EmitsSmother`로 빼고 경계 테스트(T03에서 같이 추가), 실경기 짝 검사 `HighCatch_HandReceiveRemains`(같은 틱·서브스텝 ±1)는 두 경기 비교 루프 안에서
- [x] T03 `OnKeeperClaim` 높이 조건 — 파일: `GK/GoalkeeperSystem.cs` — 검증: `KeeperSmotherRecordTests` + Goalkeeper 테스트 폴더(`RoadToPro.Tests.EditMode.MatchEngine.Goalkeeper`) + `determinism-reviewer` 리뷰(`evidence/determinism-review.md`) (AC-01·02·06) — 결과: `EmitsSmother`(mode == Smother && hands && Z < maxHeight). Goalkeeper 폴더 122 중 121 통과 — 실패 1 = `SweeperRole_MeetsClassification_Traditional_DoesNot`(`Explicit`, 네임스페이스 필터로 같이 돎, README D28 기존 보류 — 무관). 기록 변화: 4경기 높은 공 Smother 2건(30953·43585) 사라짐, smothers 1.25 → 0.75/경기, GK 수비 행동 −0.50/경기. 결정론 리뷰 H0·M0·L5(`evidence/determinism-review.md`) — L1 기준 높이 하드코딩·L4 8경기 중복 실행·서브스텝 미확인·L5 튜닝 문구 반영

## C. 3D · 측정
- [x] T04 [테스트] 높은 손 받기 측정 · 후보 — 파일: `TE/Presentation/Players/Motion/GkContactMeterTests.cs`(`aerial-smother` → `high-receive`: GK 손 받기 공 ≥ 0.6 m, 스마더 짝 무관, claim 4개 제한에서 제외, 1건 이상 · ≤ 10 cm · ±33 ms), `TE/Presentation/Players/KeeperMotionTests.cs`(090 공중 스마더 5개 → `HighReceive_IncludesForwardLunge`(0.60·1.49·1.50·1.80 m, 짝 유무 같은 후보) · `GroundSmother_Unchanged` · `HandReceive_NoSmother_Unchanged` 개정, `SmotherAerialKeyMissing_FallsBack` 삭제) — 검증: 필터 실행 → T03 뒤 43585가 `gk_catch_high`로 돌아가 실패하는지 확인 (AC-03) — 결과: T03 뒤 43585 `gk_catch_high` 38.6 cm·`HighReceive_IncludesForwardLunge` 실패 확인. **추가 발견**: 손 받기 4개 제한을 풀자 공 ≥ 0.6 m 손 받기 13건 중 7건 > 10 cm(스마더 무관, 091 전에도 같은 값 — 31601·31604·42475·44135·14383·51494·55537·37693) → 사용자 "091에서 같이 고치기"로 스펙 FR-08·09·AC-07 추가
- [x] T05 매핑 · 분기 정리 — 파일: `PD/043-anim-map.json`(`ClaimJump`에 `gk_lunge_mid`, `SmotherAerial` 삭제, `_doc` 091), `PL/KeeperMotion.cs`(090 공중 스마더 분기 삭제), `PL/AnimationMap.cs`(`KeeperSmotherAerial` 삭제) — 검증: `KeeperMotionTests`·`AnimationMapTests`·`GkContactMeterTests` 전체(claim·smother·roll·다이빙 그대로, 43585·30953 ≤ 10 cm) (AC-03) — 결과: 43585 38.6 → **7.1 cm**(`gk_lunge_mid`), 30953 7.8 cm, KeeperMotion·AnimationMap 통과. high-receive 7건은 T05a~T05d로

## C2. 높은 손 받기 동작 보강 (개정, FR-08·09, AC-07)
- [ ] T05a Blender GK 받기 동작 — 파일: `Art/Blender/scripts/player/clips/keeper.py`(새 `gk_catch_waist`(0, 0.78, 0.35)·`gk_lunge_waist`(0, 0.72, 1.25)·`gk_catch_head`(0, 1.55, 0.30), `gk_catch_chest` 맞춤 오차 0.22 → ≤ 0.10 m), `keeper_fits.json`, `Art/Blender/scripts/player/preview.py`(목록) — 검증: Blender GK 클립 테스트(`Art/Blender/tests` 해당 파일 하나) + 생성기 1회(`gen_player.py -- --out Assets/_Project/Presentation/Players/Generated --no-preview`), 맞춤 오차 출력 (AC-07)
- [ ] T05b 무대 씬 · 매핑 — 파일: 무대 씬 재생성(`PlayerSceneSetup.Generate`·`HighlightSceneSetup.Generate`), `Assets/_Project/Presentation/Players/Data/043-anim-map.json`(`CatchChest` += 3개, `ClaimJump` += `gk_catch_head`), `TE/Presentation/Players/KeeperMotionTests.cs`(새 동작 후보 포함 확인) — 검증: `AnimationMapTests`·`KeeperMotionTests` (AC-07)
- [ ] T05c 측정 · 조정 — 파일: (필요 시) `keeper.py` 접촉점 조정 — 검증: `GkContactMeterTests` 전체(high-receive 13건 ≤ 10 cm, 다이빙·클레임·굴리기·땅볼 스마더·GK 구간 미끄러짐 그대로), 조정 3회 안에 안 닿으면 멈추고 보고 (AC-03·07)
- [ ] T05d 080 GK 장면 재확인 — 검증: `farm.py shot --scenario 080-gk-contact` 1회, 스크린샷 직접 확인(손이 공 근처·실점 장면은 닿지 않음) (AC-07, FR-09)

## D. E2E
- [ ] T06 장면 판정 바꾸기 — 파일: `VS/FeelSceneCoverage.cs`(`IsAerialSmother` → `IsOneOnOneHighCatch`: 높은 GK 손 받기 Z ≥ 0.6 + 같은 GK 1v1 근사 단서 — 측정 시드로 규칙 확정, 마스크 `KeeperHighCatch1v1`, 설명 "1v1 높은 공 받기"), `VS/HighlightScreen.cs`(`FreezeAerialSmother` → 새 판정, 090 화면 유지, 탐색 로그 "091 탐색") — 검증: 에디터에서 7400~7403·20261191 판정 결과 로그(090 접촉 t≈5284.08 포함), 근사 규칙이 못 찾으면 멈추고 사용자에게 묻기 (FR-06)
- [ ] T07 E2E 시나리오 — 파일: `Data/e2e/091-high-catch.json`(시드 20261191, `livePlay090` 재사용 + `live.freeze090.pre`·`live.freeze090`, AC-04) — 검증: `farm.py shot --scenario 091-high-catch` 1회 + `farm.py shot --scenario 090-aerial-smother` 1회(090 장면이 에러 없이 같은 접촉), 스크린샷 직접 확인 (AC-04, FR-06)

## E. 마무리
- [ ] T08 문서 — 파일: `specs/README.md`(091 행), `specs/090-aerial-smother-hand/spec.md`(Q1 → "091에서 기록 바로잡음" 한 줄) — 검증: `spec-lint.py 090 091`
- [ ] T09 `/verify 091` — 커밋 후 1회씩: `farm.py logic --spec 091 --scope auto`(MatchEngine 변경 → match 범위 + Presentation·Verification), `farm.py bench --spec 091`(틱 경로), `farm.py art --spec 091`(≈ 7분, 개정 — Blender 변경), `farm.py shot --spec 091 --scenario 091-high-catch`·`080-gk-contact`(mac-m1-1600p) + 캡처 아티팩트로 사용자 육안 승인. 콘솔 에러·경고 0, 결정론 리뷰 첨부, 기록 변화(AC-06) 리포트 메모. 리포트 아티팩트 발행 → 증거 커밋 1번, spec·plan·tasks 상태 `완료` (AC 전체)
