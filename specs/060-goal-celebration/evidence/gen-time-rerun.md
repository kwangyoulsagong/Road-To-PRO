# 생성 시간 단독 재측정 (T24, 2026-12-04)

`farm.py art --spec 060`(17:46 종료)에서 `GenerationTime.test_time`·`Determinism088_Hash.test_gen_time` 2건이 4,479.9 s > 765 s(062 기준선 585 s + 180 s)로 실패.
같은 실행의 미리보기 포함 생성은 약 13분, 직전 실행(Unity 검증과 겹침)은 811 s로 시간이 크게 흔들려 환경 영향으로 보고 단독 재측정.

- 명령: `cd Art/Blender/tests && caffeinate -i python3 -m unittest -v test_player.GenerationTime` (다른 Blender·Unity 프로세스 없음, AC 전원)
- 결과: **708.9 s ≤ 765 s, 통과** (로그 `.farm/060-gentime.log`)
- 결론: 생성 시간 실패는 실행 환경(부하·전원 상태) 영향. 060의 키 줄이기 단계는 0.4 s.
