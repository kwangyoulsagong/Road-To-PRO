using System.Collections.Generic;
using System.Text;
using RoadToPro.MatchEngine.Ball;
using RoadToPro.MatchEngine.Match;
using RoadToPro.MatchEngine.Match.Diagnostics;
using RoadToPro.MatchEngine.Match.Events;
using RoadToPro.MatchEngine.Match.Replay;

namespace RoadToPro.Tests.EditMode.MatchEngine.Actions
{
    /// <summary>
    /// specs/095 FR-01·06 측정: 손 보유 GK(074 손 보유 시계가 켜져 있고 공이 GK 소유)가 대상인 태클 예약·태클 판정·탈취·태클 파울을 센다.
    /// 서브스텝마다(<see cref="IRawTrajectorySink"/>, 서브스텝 끝) 팀별 손 보유 여부를 기록하고, 경기 뒤 이벤트 로그와 맞춘다 —
    /// 서브스텝 s 이벤트는 s 시작(= s − 1 끝)의 손 보유로 판정한다(태클 판정은 서브스텝 앞쪽, 캐치는 뒤쪽). 틱 끝 이벤트는 그 틱 마지막 서브스텝 끝.
    /// 예약은 서브스텝 끝마다 진행 중 예약 태클 중 대상이 지금 손 보유 GK인 것을 예약(Due)마다 한 번 센다.
    /// </summary>
    public sealed class KeeperHeldBallTackleMeter : IRawTrajectorySink
    {
        public struct Hit
        {
            public long Substep;
            public string What;
            public int Keeper;
            public override string ToString() => $"{Substep * 0.01:0.00} s (틱 {Substep / 10} 서브 {Substep % 10}) {What} GK 슬롯 {Keeper}";
        }

        readonly MatchSim _sim;
        /// <summary>서브스텝 끝 손 보유 비트 (bit0 = 팀 0, bit1 = 팀 1), 인덱스 = 절대 서브스텝.</summary>
        readonly List<byte> _heldEnd = new List<byte>();
        readonly HashSet<long> _countedSchedules = new HashSet<long>();
        /// <summary>팀별 GK 슬롯에 있었던 선수 id (교체 대비).</summary>
        readonly HashSet<int>[] _keeperIds = { new HashSet<int>(), new HashSet<int>() };
        public readonly List<Hit> Schedules = new List<Hit>();
        public int TackleEvents, Steals, Fouls;
        public readonly List<Hit> Hits = new List<Hit>();

        public KeeperHeldBallTackleMeter(MatchSim sim)
        {
            _sim = sim;
            sim.Context.RawSink = this;
        }

        static bool Held(MatchContext ctx, int team)
        {
            ref readonly var ball = ref ctx.Ball;
            return ctx.Keepers.Hold(team).Active && ball.Phase == BallPhase.Controlled && ball.OwnerId == team * Squad.SlotsPerTeam;
        }

        public void OnRawSubstep(long s, ReplayFrame pre, ReplayFrame post)
        {
            var ctx = _sim.Context;
            byte bits = 0;
            for (int t = 0; t < 2; t++) if (Held(ctx, t)) bits |= (byte)(1 << t);
            while (_heldEnd.Count < s) _heldEnd.Add(0);
            if (_heldEnd.Count == s) _heldEnd.Add(bits); else _heldEnd[(int)s] = bits;
            if (bits == 0) return;
            for (int t = 0; t < 2; t++) if ((bits & (1 << t)) != 0) _keeperIds[t].Add(ctx.PlayerAtSlot(t * Squad.SlotsPerTeam));
            var duels = ctx.Actions.Duels;
            for (int slot = 0; slot < Squad.Slots; slot++)
            {
                ref readonly var tk = ref duels.TackleOf(slot);
                if (!tk.Active || tk.Target < 0 || !Squad.IsKeeperSlot(tk.Target)) continue;
                if ((bits & (1 << Squad.TeamOfSlot(tk.Target))) == 0) continue;
                var key = tk.Due * Squad.Slots + slot;
                if (!_countedSchedules.Add(key)) continue;
                Schedules.Add(new Hit { Substep = s, What = $"예약 태클(슬롯 {slot}, 판정 {tk.Due})", Keeper = tk.Target });
            }
        }

        bool HeldBefore(long tick, int substep, int team)
        {
            long idx = substep >= 0 && substep < SimEvent.TickEnd ? tick * 10 + substep - 1 : tick * 10 + 9;
            if (idx < 0 || idx >= _heldEnd.Count) return false;
            return (_heldEnd[(int)idx] & (1 << team)) != 0;
        }

        /// <summary>경기 뒤 이벤트 로그와 맞춘다 (한 번만 부른다).</summary>
        public void Finish()
        {
            var log = _sim.Log;
            for (int i = 0; i < log.Count; i++)
            {
                var e = log[i];
                if (e.Kind != SimEventKind.Tackle && e.Kind != SimEventKind.BallRecovered && e.Kind != SimEventKind.Foul) continue;
                if (e.OtherId < 0) continue;
                int keeperTeam = -1;
                for (int t = 0; t < 2; t++) if (_keeperIds[t].Contains(e.OtherId)) keeperTeam = t;
                if (keeperTeam < 0 || !HeldBefore(e.Tick, e.Substep, keeperTeam)) continue;
                long s = e.Substep >= 0 && e.Substep < SimEvent.TickEnd ? e.Tick * 10 + e.Substep : e.Tick * 10 + 9;
                var gk = keeperTeam * Squad.SlotsPerTeam;
                if (e.Kind == SimEventKind.Foul) { Fouls++; Hits.Add(new Hit { Substep = s, What = "태클 파울", Keeper = gk }); }
                else if (e.Kind == SimEventKind.BallRecovered) { Steals++; Hits.Add(new Hit { Substep = s, What = "탈취(볼 회수)", Keeper = gk }); }
                else
                {
                    TackleEvents++;
                    var won = (e.A & EventCodes.TackleWon) != 0;
                    if (won) Steals++;
                    Hits.Add(new Hit { Substep = s, What = won ? "태클 판정(성공 — 탈취)" : "태클 판정(빗나감)", Keeper = gk });
                }
            }
        }

        public int Total => Schedules.Count + TackleEvents + Steals + Fouls;

        public static string Json(string label, IReadOnlyList<(string name, ulong[] seeds, KeeperHeldBallTackleMeter[] meters)> groups)
        {
            var sb = new StringBuilder();
            sb.Append("{\n  \"spec\": \"095\",\n  \"label\": \"").Append(label).Append("\",\n  \"groups\": [\n");
            for (int g = 0; g < groups.Count; g++)
            {
                var (name, seeds, meters) = groups[g];
                int sch = 0, tk = 0, st = 0, fo = 0;
                foreach (var m in meters) { sch += m.Schedules.Count; tk += m.TackleEvents; st += m.Steals; fo += m.Fouls; }
                sb.Append("    {\"name\": \"").Append(name).Append("\", \"firstSeed\": ").Append(seeds[0]).Append(", \"matches\": ").Append(seeds.Length)
                  .Append(", \"schedules\": ").Append(sch).Append(", \"tackleEvents\": ").Append(tk).Append(", \"steals\": ").Append(st).Append(", \"fouls\": ").Append(fo)
                  .Append(", \"examples\": [");
                int n = 0;
                for (int i = 0; i < meters.Length && n < 20; i++)
                {
                    foreach (var h in meters[i].Schedules) { if (n >= 20) break; sb.Append(n++ > 0 ? ", " : "").Append('"').Append(seeds[i]).Append(' ').Append(h).Append('"'); }
                    foreach (var h in meters[i].Hits) { if (n >= 20) break; sb.Append(n++ > 0 ? ", " : "").Append('"').Append(seeds[i]).Append(' ').Append(h).Append('"'); }
                }
                sb.Append("]}").Append(g + 1 < groups.Count ? ",\n" : "\n");
            }
            sb.Append("  ]\n}\n");
            return sb.ToString();
        }
    }
}
