# 092 결정론 리뷰 (determinism-reviewer)

- 날짜: 2026-12-08
- 범위: 커밋 안 된 변경 중 `Assets/_Project/MatchEngine`, `Data/tuning` (`git diff -- Assets/_Project/MatchEngine Data/tuning`)
- 대상: FR-14 느슨한 공 잠금 (`ActionSystem._lockUntil`·`_lockOwner`, `Lock()`, `act.touch.lockTime`)
- 결론: **결정론 위반 없음. 반드시 고쳐야 할 것 없음.** 권장 1건(스냅샷 형식 버전), 동작 메모 2건.

## 점검 항목

| 항목 | 결과 |
|---|---|
| Unity 참조 (`UnityEngine`·`Mathf`·`Vector3`·`Time`·`Debug`) | 없음 |
| 시드 없는 난수·전역/static RNG·시간·환경 값 | 없음. `Lock`은 RNG를 쓰지 않는다 |
| `Dictionary`/`HashSet` 순회 | 새 순회 없음. `Resolve`는 기존 `for s = 0..Slots` 고정 순서 |
| 스레드·Task·병렬 | 없음 |
| 부동소수점 | `(long)(P.LockTime / ctx.BallParams.Dt + 0.5f)` — 누적 아님, float 단일 연산 후 반올림. 기존 `_touchCooldown`·`DuelSystem.Ticks`와 같은 패턴. 0.2f/0.01f ≈ 20.0 → 20 서브스텝 (오차가 ±0.5를 넘을 수 없음). float↔double 혼용 없음 |
| 상태 직렬화 | `AddTo`·`Write`·`Read` 세 곳 모두 `_attempted/_touchCooldown` 루프 바로 뒤, `Details` 앞에 `_lockUntil`(long) → `_lockOwner`(int) 같은 순서·같은 타입(`ReadLong`/`ReadInt`). 대칭 |
| RNG 소비 순서 | `Resolve`의 잠금 검사(ActionSystem.cs:572)는 `Rng.NextFloat()`(:590)·`PressureOn`보다 앞. 잠긴 선수는 RNG를 쓰지 않고 건너뛴다 → RNG 순서 변화는 "잠긴 선수가 판정을 안 굴림"이라는 의도된 동작 변경뿐. `Claim` 안의 `Lock`은 `FirstTouchModel.Sample` RNG 전에 호출되지만 RNG를 안 쓰므로 영향 없음 |
| static/전역 상태 | 없음. 두 필드 모두 인스턴스 필드 |
| 밸런스 상수 | `LockTime` 기본값은 `ActionParams` 기본값 + `Data/tuning/action.json`(`act.touch.lockTime` 0.2, [제안], 출처 specs/092 FR-14). 코드 하드코딩 없음 |
| 이벤트 로그 | 잠금 자체는 이벤트를 남기지 않지만 체크포인트 상태·해시에 들어가고 같은 시드 재시뮬로 재현된다. 리플레이 재현 문제 없음 |

## `abs` 의미 (호출 지점별)

| 호출 | 파일:줄 | `abs` 값 | 판정 |
|---|---|---|---|
| `Claim` | ActionSystem.cs:609 | `Resolve`의 물리 서브스텝 | 정상 |
| `Execute` 해제 | ActionSystem.cs:399-400 | 킥 접촉 서브스텝 | 정상 |
| `KeeperClaim` | DuelSystem.cs:273 | `OnDribble(abs)` 물리 서브스텝 | 정상 |
| `Steal` | DuelSystem.cs:356 | `OnDribble(abs)` 물리 서브스텝 | 정상 |
| `OnTackles` WinKeep | DuelSystem.cs:616 | `PhysicsStage`의 `abs = k.Substep` | 정상 |
| `Loose` | DuelSystem.cs:476 | 호출자 abs (TakeOn·Shield) | 아래 참고 |
| `TakeOn` Steal | DuelSystem.cs:438 | `ctx.Kinematics.Substep` (DuelSystem.cs:411) | 정상 — 아래 |

`TakeOn`은 결정 단계에서 불린다. 이때 `ctx.Kinematics.Substep`은 "다음에 실행될 물리 서브스텝"(KinematicsSystem.cs:46, `Step()`이 올림)이고, 같은 함수가 이미 `_lostAbs[att] = abs`, `SetImmobile(def, abs + Ticks(...))`에 같은 값을 쓰고 있다. 그 값으로 `Lock`하면 잠금 구간은 [다음 물리 블록 첫 서브스텝, +20) — 의미 있는 서브스텝 값이고, 결정 단계는 한 경기 안에서 항상 같은 위치에서 불리므로 결정적이다. 문제 없음.

## 발견

### R1 (낮음, 권장 — 필수 아님) 스냅샷 형식 버전 미증가
- `MatchEngine/Runtime/Match/Replay/StateCheckpoints.cs:24` `MatchSnapshot.FormatVersion = 10` 그대로.
- `ActionSystem.Write/Read`에 12바이트가 추가돼 스냅샷 레이아웃이 바뀌었다. 기존 관례(4·5·6·7·8·9·10 모두 레이아웃 변경 때 증가)와 어긋난다.
- 재현: 092 이전 빌드가 만든 `MatchSnapshot` 바이트를 092 빌드에서 `Restore`하면 버전 검사(MatchSim.cs:414)를 통과한 뒤 `Details` 이후가 12바이트 밀려 읽혀 오류 또는 잘못된 상태가 된다.
- 영향: 주석대로 스냅샷은 메모리 안 재시뮬용이고 세이브 파일에 안 들어가므로 실제로 빌드 간 섞일 일은 거의 없다. 결정론 결과에는 영향 없음.
- 수정안: `FormatVersion = 11` + 주석 `11: 092 느슨한 공 잠금`. 스냅샷 버전을 단언하는 테스트가 있으면 같이 갱신.

### R2 (메모, 수정 불필요 — 스펙 의도 확인용) `Loose` 경로에서 잠금 주인 예외가 사실상 무효
- DuelSystem.cs:476에서 `Lock(toucher)` 후 :485-486에서 `LastKickSlot = toucher`, `LastKickSubstep = abs`.
- `Resolve`(ActionSystem.cs:570)는 `LastKickSlot`을 25 서브스텝 동안 잡기 제외하므로, 잠금 주인인 toucher는 잠금 20 서브스텝 동안에도 못 잡는다. 결과: Loose(테이크온 Out/FailLoose, 몸싸움 패배) 뒤 0.2 s 동안은 **아무도** 공을 못 잡는다.
- 결정론 문제는 아니다. FR-14 의도("건드린 선수 말고는 못 잡음")와 결과("모두 못 잡음")가 다를 수 있으니 의도된 것인지만 확인.

### R3 (메모, 수정 불필요) 잠긴 선수는 `_attempted[s]` 리셋도 건너뜀
- ActionSystem.cs:572의 `continue`가 :580 `if (d > radius) { _attempted[s] = false; ... }`보다 앞이다.
- 시나리오: 선수 X가 직전 판정을 써서 `_attempted[X] = true`인 상태에서 잠금 중 공이 반경을 벗어났다가 잠금이 끝나기 전에 다시 들어오면, 리셋이 안 돼 빠른 공(`speed >= CtrlFreeSpeed`)에 대해 판정 기회를 잃는다. 느린 공은 예외 처리돼 영향 없음.
- 기존 `_touchCooldown` 검사(:571)도 같은 위치라 일관된 동작이고 결정적이다. 잠금 0.2 s가 짧아 실제 영향은 작다.

## 확인한 테스트
- `Tests/EditMode/MatchEngine/Actions/LooseBallLockTests.cs` `SameSeed_Hash_Checkpoint` [Determinism]: 같은 시드 2회 해시 동일 + 30,000 틱 체크포인트 복원 뒤 재시뮬 해시 동일 — 새 상태의 Write/Read 대칭을 직접 검증한다. (이 리뷰에서 실행하지는 않았다. 판정은 `farm.py logic` 결과로.)
- `AddTo`에 필드가 추가돼 모든 상태 해시가 바뀐다. 고정 해시 상수를 단언하는 MatchEngine 테스트는 찾지 못했다.

## 반영 (2026-12-08)
- R1 반영: `MatchSnapshot.FormatVersion` 10 → 11 (`StateCheckpoints.cs`).
- R2 기록: `Loose` 경로는 건드린 선수가 기존 킥 쿨다운(25 서브스텝)으로, 다른 선수는 잠금(20 서브스텝)으로 못 잡아 0.2 s 동안 아무도 못 잡는다. FR-14 문구("다른 선수는 t_lock 동안 못 잡음")와 기존 규칙이 겹친 결과로 스펙과 어긋나지 않는다 — 경기 지표 측정(T04h)에서 확인.
- R3: 수정 없음(기존 쿨다운과 같은 위치·같은 동작).

## 개정 4 리뷰 (2026-12-08, FR-17·18)

대상: 커밋 안 된 MatchEngine 변경 중 개정 4 부분 — `ActionSystem.Resolve` 최소 간격 건너뛰기(FR-17), `DuelSystem.OnTackles` 서서 태클 도달 거리 판정(FR-18), 튜닝 `act.touch.minGap`. Unity 참조·시드 없는 난수·시간 API·`Dictionary` 순회·병렬·새 static 상태는 없다.

### 확인 결과

| 항목 | 파일:줄 | 판정 |
|---|---|---|
| 최소 간격 건너뛰기 위치 | MatchEngine/Runtime/Actions/ActionSystem.cs:573 | `continue`가 `IsImmobile`·거리·`BallControl` RNG보다 앞 → 건너뛴 선수는 RNG를 쓰지 않는다. 슬롯 0..21 고정 순서 순회라 결정적. 정상 |
| 임계값 계산 | ActionSystem.cs:573 | `(long)(P.MinGap / ctx.BallParams.Dt + 0.5f)` — 모두 `float`, `Dt = SimClock.PhysicsDt = 0.01f`(Core/Runtime/Time/SimClock.cs:13). 0.1f/0.01f ≈ 10.0 → +0.5 → 10 서브스텝, 반올림 경계(x.5)에서 멀어 Mono·IL2CPP 중간 정밀도 차이로 갈리지 않는다. `Lock`의 `LockTime` 환산과 같은 방식. `MinGap = 0`이면 임계 0 → 조건이 항상 거짓(차이 ≥ 0)이라 기능 꺼짐. 정상 |
| 의존 상태 직렬화 | MatchEngine/Runtime/Match/MatchContext.cs:65-66, 167, 177, 187 | `LastKickSlot`(int)·`LastKickSubstep`(long) 둘 다 `AddTo`·`Write`·`Read`에 같은 순서로 들어 있다. 새 상태 추가 없음 → 스냅샷 레이아웃·`FormatVersion`(11) 변경 불필요 |
| 초기값 | MatchContext.cs:65-66 | `LastKickSlot = -1`, `LastKickSubstep = -1` |
| 짝 설정 | ActionSystem.cs:397-398(킥), AerialSystem.cs:601-602(헤더), ShotSystem.cs:269-270(슛 블록), DuelSystem.cs:486-487(`Loose`), DuelSystem.cs:634-635(`WinPoke`), Goalkeeper/ShotWatcher.cs:324-325(GK 쳐내기) | 모든 설정 지점이 슬롯과 서브스텝을 같이 쓴다 |
| 슬롯만 바꾸는 곳 | Goalkeeper/GoalkeeperSystem.cs:918 | GK 퇴장 대체 때 `MoveSlot(best, k)`에 맞춰 슬롯 번호만 옮긴다(같은 선수). 서브스텝은 그대로 두는 게 맞다. 문제 없음 |
| FR-18 서서 태클 | MatchEngine/Runtime/Actions/DuelSystem.cs:594 | `TackleModel.Resolve`(RNG 2, :587)를 이미 쓴 뒤 결과만 `Miss`로 바꾼다 → RNG 소비 수·순서는 결과와 무관하게 같다. 083 슬라이딩 판정(:592)과 같은 구조. `ballDist`·`reach`는 같은 서브스텝 상태에서 계산된 값. 정상 |
| `StandFarMiss` 카운터 | DuelSystem.cs:49, 594 | `AddTo`(:708-)·`Write`(:717-)에 없음 → 해시·스냅샷 밖. `SlideFarMiss`와 같은 진단 관례. 체크포인트 복원 뒤 누계가 이어지지 않지만 진단용이라 결과에 영향 없음. 정상 |
| 튜닝 | Data/tuning/action.json:67, ActionTuningIds.cs:72, ActionParams.cs:79·345 | 기본값이 코드 기본값(0.1)과 JSON(0.1) 일치, `t.Get`로 로드. 밸런스 상수 하드코딩 없음 |

### 발견

필수 수정 없음.

#### R4 (메모, 수정 불필요) 첫 킥 전 `LastKickSubstep = -1`이면 abs 0~8 동안 모든 선수가 잡기 제외
- ActionSystem.cs:573: `abs - (-1) < 10` → abs ≤ 8이면 `LastKickSlot = -1`과 다른 모든 슬롯이 건너뛰어진다.
- 재현 조건: 킥 없이 `Flow.InPlay`이고 공이 느슨한 상태로 abs 0~8을 지나는 경우뿐. 실제 경기는 킥오프가 `Execute` 킥이라 그 전에 `LastKickSubstep`이 설정되므로 해당 없음. 합성 테스트 픽스처가 abs 0부터 느슨한 공을 놓고 잡기를 기대하면 결과가 달라질 수 있다(결정적이긴 하다).
- 수정안(선택): 초기값을 `_lockUntil`처럼 `long.MinValue / 4`로 두거나, 조건에 `ctx.LastKickSlot >= 0`을 더한다. 바꾸면 해시가 바뀌므로 지금은 그대로 둬도 된다.

#### R5 (메모, 수정 불필요) 같은 팀 패스·GK 쳐내기에도 적용
- 결정론 문제는 아니다. FR-17 문구("다른 선수")대로 같은 팀 짧은 패스 수신자와, ShotWatcher.cs:324에서 GK가 쳐낸 공을 바로 앞 선수가 받는 경우도 10 서브스텝 동안 막힌다. 스펙 의도와 맞으면 그대로.

#### R6 (메모) 임계값을 루프 안에서 매 슬롯 다시 계산
- ActionSystem.cs:573. 결과는 같고(같은 식, 같은 입력) 비용도 작다. 성능을 다듬을 때 루프 밖으로 빼면 된다. 결정론 영향 없음.

### 결론
개정 4 변경은 결정론·순수 C# 규칙을 지킨다. 새 상태가 없어 해시·스냅샷 대칭은 기존 필드로 이미 보장되고, RNG는 건너뛰기 뒤(FR-17) 또는 결과 덮어쓰기 앞(FR-18)에서 소비 순서가 바뀌지 않는다. 판정은 `farm.py logic --scope auto`의 `Determinism` 테스트(같은 시드 2회·체크포인트 복원)로 확인한다 — 이 리뷰에서는 실행하지 않았다.
