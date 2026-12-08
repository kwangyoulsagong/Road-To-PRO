---
name: verify
description: 스펙 NNN의 완료 증거를 만든다 — 로직 테스트 리포트, 결정론, IL2CPP 벤치, E2E 장면 스크린샷(1프로필) 육안 승인. 구현 후 "검증", "증거", "/verify NNN".
---
# /verify — 증거 리포트

도구: `python3 Tools/devicefarm/farm.py` (설계 `specs/000-verification-harness/`). 종료 코드 0 통과 · 1 검증 실패 · 2 사용법 · 3 실행기 오류(도구 없음·에디터 열림·빌드 실패 — 검증 결과가 아님).

1. `specs/NNN-*/spec.md`의 AC 목록·검증 종류·성능 예산·E2E 시나리오 id·대상 프로필을 읽는다. Unity 에디터가 이 프로젝트를 열고 있으면 닫아 달라고 한다(배치모드 불가, 강제 종료 금지).
2. **한 번에 (2026-12-08 093)**: `farm.py verify --spec NNN` — main 이후 바뀐 파일로 logic(`--scope auto`)·bench(틱 경로·튜닝 변경 + `Data/perf/NNN-*.json`)·art(`Art/Blender/` 변경)·shot(`Data/e2e/NNN-*.json`, 화면 코드 변경)·farm 셀프 테스트(`Tools/devicefarm/` 변경) 중 필요한 것만 순서대로 각 1회, 앞 단계 실패 시 멈춤, 시작 때 예상 시간 출력. 잠자기 방지는 farm이 켠다. 시간 예산(`Tools/devicefarm/time-budgets.json`)을 넘으면 경고 — `farm.py timing`으로 추이. 아래 3~4는 단계를 따로 돌릴 때의 설명이다.
3. 로직: `farm.py logic --spec NNN --scope auto` → `evidence/report.html` (바뀐 모듈 + 그걸 쓰는 테스트만, `.claude/rules/05-sdd.md` "검증 범위"). 로직 PNG는 만들지 않는다(필요하면 `--png`). 스펙에 IL2CPP 예산이 있는데 시뮬 틱 경로를 안 바꿨으면 `--skip-bench "틱 경로 변경 없음"`으로 벤치를 생략한다.
4. E2E: `farm.py shot --spec NNN` (기본 `mac-m1-1600p` 1프로필, light·ko). 빌드는 캐시가 있으면 건너뛴다. 시나리오는 `Data/e2e/<id>.json`, 시나리오의 `acs`가 AC 연결표에 들어간다. 프로필 매트릭스(smoke·full)·기준 이미지 비교는 2026-11-11 사용자 결정으로 폐지. 성능 CPU 판정은 시뮬 틱 경로를 바꾼 스펙만 `farm.py bench --spec NNN`(IL2CPP), 프레임은 shot 측정값을 기록만. `farm.py art`는 Blender 스크립트를 바꾼 스펙만.
5. 스크린샷은 모두 육안 확인 대상이다. Read로 직접 열어 확인하고, 사용자에게 보여 **육안 승인**을 받아 `evidence/`에 승인 기록(날짜·장면·승인 문구)을 남긴다. 성능 기준 갱신(`approve-perf`)은 승인 후에만.
6. 스펙 000 자체는 `farm.py self-test all`이 AC-01~16 증거를 만든다.
7. 리포트 발행: `specs/NNN-*/evidence/report.html`을 Artifact로 발행한다. `files`에 `evidence/assets/` 아래 파일을 같은 상대 경로로 넣는다. 처음 발행하면 링크를 `evidence/artifact-url.txt`에 저장하고, 다음부터는 그 URL로 같은 아티팩트를 갱신한다. 링크를 사용자에게 알린다.
8. 하나라도 실패하면 `완료`로 바꾸지 않는다. 실패 항목·스크린샷·수치를 그대로 보고한다. 리포트 상단에 "작업 트리 변경 있음"이 뜨면 코드·데이터를 커밋한 뒤 그 범위만 다시 돌린다. 증거·문서(`specs/`·`docs/`·`reports/`)만 바뀐 건 변경으로 치지 않으니 다시 돌리지 않는다. 증거 커밋은 마지막에 1번.
9. 생성된 스크린샷은 Read로 직접 열어 눈으로 확인한다. 깨진 레이아웃·빈 화면·잘린 텍스트가 보이면 차이 임계값과 무관하게 실패.
