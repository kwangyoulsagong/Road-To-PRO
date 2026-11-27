using RoadToPro.Core.Hashing;
using RoadToPro.Core.Serialization;
using RoadToPro.MatchEngine.Match.Events;

namespace RoadToPro.MatchEngine.Match.Celebration
{
    /// <summary>
    /// 세리머니용 경기 기억 (specs/060): 어시스트 후보(FR-22), 득점 팀이 한 번이라도 뒤졌는지(역전골, FR-20), 골 순번(난수 하위 id, FR-60),
    /// 선수별 직전 마무리 동작(FR-14). 이벤트가 나올 때(<see cref="MatchContext.EmitAs"/>) 갱신하고 흐름 스냅샷에 들어간다 — 체크포인트·재시뮬(019)에서 같은 상태.
    /// 어시스트 = 그 팀의 마지막 패스·크로스(키커 ≠ 득점자). 소유 변경·상대 접촉·같은 팀 다른 선수 슈팅·재시작 시작·골에서 지운다.
    /// 015 경기 스탯 연결 때 어시스트 정의를 재확인한다.
    /// </summary>
    public sealed class AssistTracker
    {
        public const int NoPlayer = -1;
        const int MaxRemembered = 64;

        readonly int[] _lastPasser = { NoPlayer, NoPlayer };
        readonly bool[] _trailed = new bool[2];
        // 직전 골이 바꾼 기억 (골 취소 때 되돌림, 결정론 리뷰 M1)
        readonly bool[] _trailedBefore = new bool[2];
        int _undoPlayer = -1, _undoAction = -1;
        bool _undoHad, _undoReady;
        /// <summary>인정 골 순번 (취소된 골도 번호를 소비한다 — 재시뮬에서 순번이 흔들리지 않게).</summary>
        public int GoalIndex { get; private set; }

        // 선수 id → 직전 동작 (작은 고정 배열, 선형 검색 — 경기당 득점자 수는 적다)
        readonly int[] _prevPlayer = new int[MaxRemembered];
        readonly int[] _prevAction = new int[MaxRemembered];
        int _prevCount;

        public int LastPasser(int team) => _lastPasser[team];
        public bool TrailedEarlier(int team) => _trailed[team];

        /// <summary>이벤트 한 건 반영 (틱 경로, 할당 없음).</summary>
        public void Observe(in SimEvent e)
        {
            switch (e.Kind)
            {
                case SimEventKind.Pass:
                case SimEventKind.Cross:
                    if (e.Team == 0 || e.Team == 1)
                    {
                        _lastPasser[e.Team] = e.PlayerId;
                        _lastPasser[1 - e.Team] = NoPlayer;
                    }
                    break;
                case SimEventKind.Header:
                    // 071: A = 1 헤딩 패스는 패스처럼, 0 헤딩슛은 슈팅처럼
                    if ((e.Team == 0 || e.Team == 1) && e.A == 1) { _lastPasser[e.Team] = e.PlayerId; _lastPasser[1 - e.Team] = NoPlayer; }
                    else if ((e.Team == 0 || e.Team == 1) && e.A == 0) _lastPasser[e.Team] = NoPlayer;
                    break;
                case SimEventKind.Shot:
                    // 같은 팀 다른 선수의 슈팅 → 리바운드 골은 어시스트 없음
                    if (e.Team == 0 || e.Team == 1) _lastPasser[e.Team] = NoPlayer;
                    break;
                case SimEventKind.PossessionChange:
                case SimEventKind.Interception:
                case SimEventKind.Clearance:
                case SimEventKind.Block:
                    if (e.Team == 0 || e.Team == 1) _lastPasser[1 - e.Team] = NoPlayer;
                    break;
            }
        }

        /// <summary>재시작 데드볼 시작: 직접 프리킥 골에 이전 패스가 어시스트로 남지 않게 지운다.</summary>
        public void OnRestart()
        {
            _lastPasser[0] = NoPlayer;
            _lastPasser[1] = NoPlayer;
        }

        /// <summary>
        /// 골 반영: 어시스트(없으면 <see cref="NoPlayer"/>)를 돌려주고 기억을 갱신한다. scorerId는 득점 팀 선수(자책골이면 −1).
        /// </summary>
        public int OnGoal(int scoringTeam, int scorerId, int scoringAfter, int concedingAfter)
        {
            int assist = _lastPasser[scoringTeam];
            if (assist == scorerId || scorerId < 0) assist = NoPlayer;
            _lastPasser[0] = NoPlayer;
            _lastPasser[1] = NoPlayer;
            GoalIndex++;
            if (concedingAfter > scoringAfter) _trailed[scoringTeam] = true;
            if (scoringAfter > concedingAfter) _trailed[1 - scoringTeam] = true;
            return assist;
        }

        /// <summary>골 반영 전 상태로 득점 팀이 뒤져 있었나 (역전 판정용 — 골 직전 스코어로 기록).</summary>
        public void NoteScoreBefore(int scoringTeam, int scoringBefore, int concedingBefore)
        {
            _trailedBefore[0] = _trailed[0];
            _trailedBefore[1] = _trailed[1];
            _undoReady = true;
            if (scoringBefore < concedingBefore) _trailed[scoringTeam] = true;
        }

        public int PreviousAction(int playerId)
        {
            for (int i = 0; i < _prevCount; i++) if (_prevPlayer[i] == playerId) return _prevAction[i];
            return -1;
        }

        /// <summary>자책골 등 득점자 동작이 없는 골 (되돌릴 동작 없음).</summary>
        public void NoActionThisGoal()
        {
            _undoPlayer = -1;
            _undoHad = false;
        }

        /// <summary>직전 골의 기억 변경을 되돌린다 (골 취소). 두 번 부르거나 골 전이면 아무것도 하지 않는다.</summary>
        public void UndoLastGoal()
        {
            if (!_undoReady) return;
            _undoReady = false;
            _trailed[0] = _trailedBefore[0];
            _trailed[1] = _trailedBefore[1];
            if (_undoPlayer < 0) return;
            for (int i = 0; i < _prevCount; i++)
            {
                if (_prevPlayer[i] != _undoPlayer) continue;
                if (_undoHad) _prevAction[i] = _undoAction;
                else
                {
                    for (int j = i; j < _prevCount - 1; j++) { _prevPlayer[j] = _prevPlayer[j + 1]; _prevAction[j] = _prevAction[j + 1]; }
                    _prevCount--;
                }
                break;
            }
            _undoPlayer = -1;
        }

        public void RememberAction(int playerId, int action)
        {
            _undoPlayer = playerId;
            _undoHad = false;
            _undoAction = -1;
            if (playerId < 0) return;
            for (int i = 0; i < _prevCount; i++)
                if (_prevPlayer[i] == playerId) { _undoHad = true; _undoAction = _prevAction[i]; break; }
            for (int i = 0; i < _prevCount; i++)
                if (_prevPlayer[i] == playerId) { _prevAction[i] = action; return; }
            if (_prevCount == MaxRemembered) return; // 경기당 64명 넘는 득점자는 없다 — 넘으면 반복 배수만 빠진다
            _prevPlayer[_prevCount] = playerId;
            _prevAction[_prevCount] = action;
            _prevCount++;
        }

        // ── 직렬화 ──

        internal void Write(StateWriter w)
        {
            for (int t = 0; t < 2; t++) { w.Write(_lastPasser[t]); w.Write(_trailed[t]); w.Write(_trailedBefore[t]); }
            w.Write(_undoPlayer); w.Write(_undoAction); w.Write(_undoHad); w.Write(_undoReady);
            w.Write(GoalIndex);
            w.Write(_prevCount);
            for (int i = 0; i < _prevCount; i++) { w.Write(_prevPlayer[i]); w.Write(_prevAction[i]); }
        }

        internal void Read(StateReader r)
        {
            for (int t = 0; t < 2; t++) { _lastPasser[t] = r.ReadInt(); _trailed[t] = r.ReadBool(); _trailedBefore[t] = r.ReadBool(); }
            _undoPlayer = r.ReadInt(); _undoAction = r.ReadInt(); _undoHad = r.ReadBool(); _undoReady = r.ReadBool();
            GoalIndex = r.ReadInt();
            _prevCount = r.ReadInt();
            if (_prevCount < 0 || _prevCount > MaxRemembered) throw new System.FormatException("세리머니 기억 개수 범위 밖: " + _prevCount); // 리뷰 L9
            for (int i = 0; i < _prevCount; i++) { _prevPlayer[i] = r.ReadInt(); _prevAction[i] = r.ReadInt(); }
        }

        internal void AddTo(ref StableHasher h)
        {
            for (int t = 0; t < 2; t++) { h.Add(_lastPasser[t]); h.Add(_trailed[t]); h.Add(_trailedBefore[t]); }
            h.Add(_undoPlayer); h.Add(_undoAction); h.Add(_undoHad); h.Add(_undoReady);
            h.Add(GoalIndex);
            h.Add(_prevCount);
            for (int i = 0; i < _prevCount; i++) { h.Add(_prevPlayer[i]); h.Add(_prevAction[i]); }
        }
    }
}
