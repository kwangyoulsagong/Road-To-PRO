# 060 — AC-13 육안 승인

- 승인: 2026-12-04, 사용자 "봤고 승인" (캡처 아티팩트를 직접 열어 본 뒤)
- 대상: `e2e/060-situations` — 상황이 다른 골 6개(일반·늦은 동점·큰 점수 차 추가골·만회골·자책골·전 소속팀), 골 2 s 전 ~ 골 메인 장면 끝 16장 + 실점 팀 반응 와이드 4장, 1.5x 재생 간격 근사 연속 프레임(애니메이션 WebP)
- 촬영: `farm.py shot --spec 060 --scenario 060-situations`, mac-m1-1600p, `.farm/runs/20261204-114435-shot` (120장, 통과)
- 시드: 플레이어 빌드 안 768시드 탐색(`tool-feel-search`, `FeelSceneCoverage.CelebrationGoal`) 첫 시드 — 일반 20261182 · 늦은 동점 20261203 · 큰 점수 차·만회골·자책골·전 소속팀 20261181 (전 소속팀은 `MatchSetup.FormerClubPlayerIds` = 내 선수, 내 선수의 첫 골)
- 아티팩트: https://claude.ai/artifact/H427Bs7w64YXK6arQXgojp (버전 1796352735-e956)
- 함께 본 장면: AC-12 `060-teammates-gather` 6장(.farm/runs/20261204-113740-shot), AC-11 `060-celebration-set` 12장(.farm/runs/20261204-112107-shot)

## 알고 승인한 점 (그대로 둠)
- 자책골 장면은 클로즈업이 자책 선수에 머물러 득점 팀 반응이 거의 안 보인다.
- 늦은 동점골은 모이는 인원이 적다.
- 동료 합류 장면의 클로즈업 프레임은 상대 GK가 앞을 크게 가린다.

## T24 최종 — GK 접촉 장면 (2026-12-04 사용자 "봤고 승인")
- T24d(GK 옆 다이빙 화면 방향 앞뒤 0.25 m 상한) 뒤 `080-gk-contact` 장면(mac-m1-1600p): 다이빙 선방 접촉·펀칭(고정 경기에 펀칭이 없어 다이빙과 같은 장면)·실점. 확인 페이지 https://claude.ai/artifact/37dBzi5fCsdvMu168xJJP5
- 060 장면 3개 재촬영: 상황 120장은 T23 승인본과 픽셀 차이 ≤ 0.09%, 동료 합류 6장 동일, 세리머니 세트 12장 직접 확인.
- 최종 리포트 https://claude.ai/artifact/CJSijDxaFCfcPM9uptyTvK — 로직 2256 실패 0, IL2CPP 벤치 6/6, art 49/49, AC 14개 증거.
