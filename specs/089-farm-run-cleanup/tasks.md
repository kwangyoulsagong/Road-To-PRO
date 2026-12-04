# 089 — farm 실행 결과 · 캐시 자동 정리 · 태스크

상태: 완료 (2026-12-04) — 승인 2026-12-04, 사용자 "베스트케이스로 ㄱㄱ" — 플랜 승인 + farm.py art 생략 + 구현까지 진행
플랜: ./plan.md

규칙: 위에서부터 순서대로. 테스트 실행 위치는 `Tools/devicefarm` (`cd Tools/devicefarm && python3 -m unittest discover -s tests`; 레포 루트에서 돌리면 `test_art`가 import 실패 — 기존 동작). 착수 전 기준선 257개 통과.

- [x] T01 `test_cleanup.py` 작성 (AC-01~08, 처음엔 실패) — 파일: `Tools/devicefarm/tests/test_cleanup.py` — 검증: `python3 -m unittest tests.test_cleanup` 실패 확인
- [x] T02 정리 모듈 — 파일: `Tools/devicefarm/farm/cleanup.py`(새), `farm/paths.py`(`GROOM_CACHE_DIR`) — 검증: `test_cleanup`의 Runs·Groom·Safety 테스트 통과 (AC-01~04, AC-08)
- [x] T03 CLI 연결: logic·shot·bench·art `--no-clean`, `clean` 명령(`--dry-run`·`--keep`·`--cache-days`), `main`에서 자동 정리 — 파일: `farm/cli.py` — 검증: `test_cleanup.CliTests`·`test_cli` 통과 (AC-05~07)
- [x] T04 groom 캐시 적중 시 사용 시각 갱신 — 파일: `Art/Blender/scripts/player/groom/bake.py` (`_summary`에 `os.utime`) — 검증: 코드 리뷰(출력 무관), `farm.py art` 생략(사유: 생성 결과 동일, 사용자 승인 2026-12-04)
- [x] T05 검증: farm 테스트 전체(`discover -s tests`) 실패 0 + `farm.py clean --dry-run` 실제 실행 확인 → `evidence/report.html` 작성·아티팩트 발행. EditMode·shot·bench·art·결정론은 해당 없음(Unity 코드·장면·틱 경로·생성 결과 변경 없음)
- [x] T06 리포트 재작성 때 원본이 정리된 복사 자산 보존 (2026-12-04 리뷰에서 발견, 사용자 승인: `logic --png` PNG 원본이 실행 폴더에 있어, 그 실행이 정리된 뒤 같은 스펙 리포트를 다시 쓰면 로직 PNG가 조용히 빠짐) — 파일: `farm/report.py`(`write`가 이전 `assets`를 잠시 보관, `_Assets.copy`가 원본 없으면 이전 복사본 사용), `tests/test_report.py` — 검증: 새 회귀 테스트 + farm 테스트 전체
- [x] T07 다른 검증이 farm.lock을 잡고 있으면 실행 기록 정리를 건너뜀 (2026-12-04 사용자 "다 확인해봐야" — 자동 정리는 잠금 밖에서 돌아 진행 중인 다른 실행과 겹칠 수 있음) — 파일: `farm/cleanup.py`, `tests/test_cleanup.py` — 검증: 새 테스트 + farm 테스트 전체
- [x] T08 실제 확인: Blender에서 bake 캐시 적중 시 mtime 갱신, 실제 `farm.py logic`(Unity 배치) 끝의 자동 정리 — 검증: 실행 출력

증거: `evidence/report.html` — https://claude.ai/artifact/4AtVXFiBBZzE1Tb7NvmoNA
