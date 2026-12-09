using System.Collections.Generic;
using System.Text;
using RoadToPro.Core.Math;
using RoadToPro.Core.Pitch;
using RoadToPro.MatchEngine.Ball;
using RoadToPro.MatchEngine.Match;
using RoadToPro.MatchEngine.Match.Diagnostics;
using RoadToPro.MatchEngine.Match.Events;
using RoadToPro.MatchEngine.Match.Replay;

namespace RoadToPro.Tests.EditMode.MatchEngine.Match
{
    /// <summary>
    /// specs/094 FR-01 측정: 100 Hz 원시 공 궤적의 서브스텝 이동 속력을 소유 상태·순간별로 나누고, v_phys를 넘는 이동을 원인별로 분류한다.
    /// 서브스텝 안(pre → post)과 서브스텝 사이(앞 post → 이번 pre)를 모두 본다. 서브스텝 사이 이동은 틱 사이 배치(데드볼 재시작)에서만 생긴다.
    /// FR-02: 액션 이벤트 공 위치와 그 서브스텝 공 선분(pre → post) 사이 거리.
    /// </summary>
    public sealed class BallContinuityMeter : IRawTrajectorySink
    {
        public const float Dt = 0.01f;

        /// <summary>분류 (플랜 표 ①~⑦에 대응 — 원시 궤적만으로 ①·②는 가를 수 없어 "운반"으로 묶고 소유 뒤 서브스텝 수로 나눈다).</summary>
        public enum Cat
        {
            Free,           // 자유 공 (Air·Rolling·Rest → 같은 상태)
            Claim,          // 전이: 자유 → 소유 (받기·캐치·회수)
            Release,        // 전이: 소유 → 자유 (킥·굴절·이격)
            OwnerSwap,      // 소유 중 소유자 바뀜 (탈취·태클)
            CarryEarly,     // 운반: 소유 시작 뒤 1~10 서브스텝 (붙기·되돌아가기 ①②)
            CarryLate,      // 운반: 그 뒤 평상시 (몸 방향 전환·킥 직전 ①)
            KeeperHold,     // GK 손 보유, 다이빙 아님 (③)
            KeeperDive,     // GK 다이빙 중 보유 (④)
            DeadBall,       // 경기 멈춤 (⑦, FR-03 측정 제외)
            Between,        // 서브스텝 사이 배치
            Count,
        }

        public struct Jump
        {
            public long Substep;
            public Cat Cat;
            public int Owner;
            public float Speed;
            public string Note;
            public override string ToString() => $"{Substep * 0.01:0.00} s (틱 {Substep / 10} 서브 {Substep % 10}) {Cat} 소유 {Owner} {Speed:0.0} m/s {Note}";
        }

        readonly MatchSim _sim;
        readonly float _vPhys;
        readonly ReplayFrame _last = new ReplayFrame();
        bool _hasLast;
        int _owner = -1;
        long _ownerSince = -1;
        public readonly List<float>[] Speeds = new List<float>[(int)Cat.Count];
        public readonly List<Jump> Jumps = new List<Jump>();
        /// <summary>AC-10 (FR-11): Air → Rolling 한 서브스텝 높이 낙차 > <see cref="HeightDropLimit"/> (경기 진행 중).</summary>
        public readonly List<Jump> HeightDrops = new List<Jump>();
        public const float HeightDropLimit = 0.05f;
        public readonly Dictionary<long, (Vec3 pre, Vec3 post)> Segments = new Dictionary<long, (Vec3, Vec3)>();

        public BallContinuityMeter(MatchSim sim, float vPhys)
        {
            _sim = sim;
            _vPhys = vPhys;
            for (int i = 0; i < Speeds.Length; i++) Speeds[i] = new List<float>();
            sim.Context.RawSink = this;
        }

        static Vec3 Ball(ReplayFrame f) => new Vec3(f.X(ReplayFrame.BallEntity), f.Y(ReplayFrame.BallEntity), f.Z(ReplayFrame.BallEntity));

        public void OnRawSubstep(long s, ReplayFrame pre, ReplayFrame post)
        {
            var ctx = _sim.Context;
            Vec3 a = Ball(pre), b = Ball(post);
            Segments[s] = (a, b);
            if (_hasLast)
            {
                var gap = (a - Ball(_last)).Length() / Dt;
                if (gap > 1e-3f) Add(s, Cat.Between, pre.BallOwnerSlot, gap, "");
            }
            bool preCtl = pre.BallPhase == BallPhase.Controlled, postCtl = post.BallPhase == BallPhase.Controlled;
            int owner = postCtl ? post.BallOwnerSlot : -1;
            if (owner != _owner) { _owner = owner; _ownerSince = s; }
            var v = (b - a).Length() / Dt;
            Cat c;
            if (!ctx.Flow.InPlay) c = Cat.DeadBall;
            else if (!preCtl && !postCtl) c = Cat.Free;
            else if (!preCtl) c = Cat.Claim;
            else if (!postCtl) c = Cat.Release;
            else if (pre.BallOwnerSlot != post.BallOwnerSlot) c = Cat.OwnerSwap;
            else if (Squad.IsKeeperSlot(owner)) c = ctx.Keepers.IsBusySlot(owner) ? Cat.KeeperDive : Cat.KeeperHold;
            else c = s - _ownerSince <= 10 ? Cat.CarryEarly : Cat.CarryLate;
            if (ctx.Flow.InPlay && pre.BallPhase == BallPhase.Air && post.BallPhase == BallPhase.Rolling && a.Z - b.Z > HeightDropLimit)
                HeightDrops.Add(new Jump { Substep = s, Cat = c, Owner = pre.BallOwnerSlot, Speed = v, Note = $"높이 {a.Z:0.00}→{b.Z:0.00}" });
            Add(s, c, owner >= 0 ? owner : pre.BallOwnerSlot, v, $"{pre.BallPhase}→{post.BallPhase} 높이 {a.Z:0.00}→{b.Z:0.00} 수평 {(b.XY - a.XY).Length() * 100f:0.0} cm");
            _last.CopyFrom(post);
            _hasLast = true;
        }

        void Add(long s, Cat c, int owner, float v, string note)
        {
            Speeds[(int)c].Add(v);
            if (v > _vPhys) Jumps.Add(new Jump { Substep = s, Cat = c, Owner = owner, Speed = v, Note = note });
        }

        /// <summary>FR-03 위반: 경기 진행 중(데드볼·서브스텝 사이 배치 제외) v_phys를 넘는 이동.</summary>
        public List<Jump> InPlayJumps()
        {
            var r = new List<Jump>();
            foreach (var j in Jumps) if (j.Cat != Cat.DeadBall && j.Cat != Cat.Between) r.Add(j);
            return r;
        }

        public struct OffSegment
        {
            public long Substep;
            public SimEventKind Kind;
            public BodyPart Part;
            public float Distance;
            public override string ToString() => $"{Substep * 0.01:0.00} s {Kind} {Part} 선분 밖 {Distance * 100:0.0} cm";
        }

        /// <summary>FR-02: 공 위치가 있는 서브스텝 이벤트마다 이벤트 공 ↔ 그 서브스텝 선분 거리. eps를 넘는 것만.</summary>
        public List<OffSegment> EventsOffSegment(float eps, out int checkedCount)
        {
            var pitch = PitchSpec.Default;
            var r = new List<OffSegment>();
            checkedCount = 0;
            var log = _sim.Log;
            for (int i = 0; i < log.Count; i++)
            {
                var e = log[i];
                if (!IsBallContact(e.Kind)) continue;
                // 공에 닿지 않은 태클(빗나감·늦은 태클 = 대상 선수 위치, 092 FR-18 캐리어가 놓친 공)은 공 상태 전이가 아니다
                if (e.Kind == SimEventKind.Tackle && ((e.A & EventCodes.TackleWon) == 0 || (e.A & (EventCodes.TackleLate | EventCodes.TackleNoBall)) != 0)) continue;
                if (e.X == 0f && e.Y == 0f && e.Z == 0f) continue;
                if (e.Substep < 0 || e.Substep >= SimEvent.TickEnd) continue;
                long s = e.Tick * 10 + e.Substep;
                if (!Segments.TryGetValue(s, out var seg)) continue;
                checkedCount++;
                var p = new Vec3(e.X * pitch.LengthM, e.Y * pitch.WidthM, e.Z);
                var d = DistToSegment(p, seg.pre, seg.post);
                if (d > eps) r.Add(new OffSegment { Substep = s, Kind = e.Kind, Part = e.Part, Distance = d });
            }
            return r;
        }

        /// <summary>공 상태를 바꾸는 접촉 이벤트 (받기·가로채기·회수·킥·선방·블록·탈취·태클).</summary>
        public static bool IsBallContact(SimEventKind k)
        {
            switch (k)
            {
                case SimEventKind.PassReceived:
                case SimEventKind.Save:
                case SimEventKind.Interception:
                case SimEventKind.BallRecovered:
                case SimEventKind.Pass:
                case SimEventKind.Shot:
                case SimEventKind.Cross:
                case SimEventKind.Clearance:
                case SimEventKind.Catch:
                case SimEventKind.Parry:
                case SimEventKind.Punch:
                case SimEventKind.Block:
                case SimEventKind.Tackle:
                case SimEventKind.Header:
                    return true;
                default:
                    return false;
            }
        }

        public static float DistToSegment(Vec3 p, Vec3 a, Vec3 b)
        {
            var ab = b - a;
            var l2 = Vec3.Dot(ab, ab);
            var t = l2 > 1e-12f ? Vec3.Dot(p - a, ab) / l2 : 0f;
            t = t < 0f ? 0f : (t > 1f ? 1f : t);
            return (p - (a + ab * t)).Length();
        }

        public static float Pct(List<float> v, float p)
        {
            if (v.Count == 0) return 0f;
            var c = new List<float>(v);
            c.Sort();
            var i = (int)System.Math.Ceiling(p / 100f * c.Count) - 1;
            return c[i < 0 ? 0 : (i >= c.Count ? c.Count - 1 : i)];
        }

        /// <summary>여러 경기 측정을 JSON 하나로 (evidence/measure-*.json).</summary>
        public static string Json(string label, IReadOnlyList<(ulong seed, BallContinuityMeter m, List<OffSegment> off, int offChecked)> runs, float vPhys)
        {
            var sb = new StringBuilder();
            sb.Append("{\n  \"label\": \"").Append(label).Append("\",\n  \"vPhys\": ").Append(vPhys).Append(",\n  \"categories\": {\n");
            for (int c = 0; c < (int)Cat.Count; c++)
            {
                var all = new List<float>();
                int over = 0;
                foreach (var r in runs) { all.AddRange(r.m.Speeds[c]); foreach (var j in r.m.Jumps) if ((int)j.Cat == c) over++; }
                sb.Append("    \"").Append((Cat)c).Append("\": {\"n\": ").Append(all.Count)
                  .Append(", \"median\": ").Append(Pct(all, 50).ToString("0.###")).Append(", \"p95\": ").Append(Pct(all, 95).ToString("0.###"))
                  .Append(", \"max\": ").Append(Pct(all, 100).ToString("0.###")).Append(", \"overVPhys\": ").Append(over).Append('}')
                  .Append(c < (int)Cat.Count - 1 ? ",\n" : "\n");
            }
            int drops = 0;
            foreach (var r in runs) drops += r.m.HeightDrops.Count;
            sb.Append("  },\n  \"heightDrops\": ").Append(drops).Append(",\n  \"inPlayJumps\": [\n");
            var first = true;
            foreach (var r in runs)
                foreach (var j in r.m.InPlayJumps())
                {
                    sb.Append(first ? "" : ",\n").Append("    \"").Append(r.seed).Append(' ').Append(j.ToString()).Append('"');
                    first = false;
                }
            sb.Append("\n  ],\n  \"eventsOffSegment\": [\n");
            first = true;
            int total = 0;
            foreach (var r in runs)
            {
                total += r.offChecked;
                foreach (var o in r.off)
                {
                    sb.Append(first ? "" : ",\n").Append("    \"").Append(r.seed).Append(' ').Append(o.ToString()).Append('"');
                    first = false;
                }
            }
            sb.Append("\n  ],\n  \"eventsChecked\": ").Append(total).Append("\n}\n");
            return sb.ToString();
        }
    }
}
