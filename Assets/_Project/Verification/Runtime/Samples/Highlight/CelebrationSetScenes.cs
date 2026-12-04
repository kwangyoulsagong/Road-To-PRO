using System;
using System.Collections.Generic;
using RoadToPro.Core.Math;
using RoadToPro.MatchEngine.Ball;
using RoadToPro.MatchEngine.Match;
using RoadToPro.MatchEngine.Match.Celebration;
using RoadToPro.MatchEngine.Match.Events;
using RoadToPro.MatchEngine.Match.Flow;
using RoadToPro.MatchEngine.Match.Replay;
using RoadToPro.Presentation.Highlight.Broadcast.Logic;
using RoadToPro.Presentation.Highlight.Logic;

namespace RoadToPro.Verification.Samples.Highlight
{
    /// <summary>
    /// specs/060 AC-11 `e2e/060-celebration-set`: 합성 골 장면 12개 — 장면 k는 마무리 동작 k(060-celebrations.json 순서) 하나.
    /// 득점자(슬롯 9)가 골 0.6 s 뒤 마무리 지점으로 달려가 정점(골 + <see cref="ApexAfter"/>)에 동작 정점 — 실경기와 같은 세리머니 계획 이벤트 형식.
    /// 나머지 선수는 서 있다. 카메라는 골 시퀀스 규칙 그대로(정점은 세리머니 샷 구간).
    /// </summary>
    public static class CelebrationSetScenes
    {
        public const int Scorer = 9;
        public const double First = 100d, Gap = 20d;
        public const float ApexAfter = 4.4f, ArriveAfter = 3.4f, Stage = 7f;
        const float HalfL = 52.5f, HalfW = 34f;
        static readonly Vec3 Start = new Vec3(36f, 0f, -4f), Finish = new Vec3(42f, 0f, -10f);

        public static int Count(CelebrationCatalog c) => c.Actions.Count;

        public static double GoalTime(int k) => First + k * Gap;

        public static HighlightScene[] Scenes(CelebrationCatalog c)
        {
            var s = new HighlightScene[Count(c)];
            for (int k = 0; k < s.Length; k++) s[k] = new HighlightScene(k + 1, GoalTime(k) - 2d, GoalTime(k) + Stage + 1d, groupId: k + 1);
            return s;
        }

        public static SceneBrief Brief(int id)
        {
            int k = id - 1;
            var at = new Vec3(Start.X, 0f, Start.Z);
            return new SceneBrief
            {
                SceneId = id, Role = SceneRole.GoalMain, EventTime = GoalTime(k), EventPos = at, Shooter = Scorer, Scorer = Scorer, MyPlayer = Scorer,
                MyPlayerInvolved = true,
            };
        }

        public static Func<long, long, ReplayClip> Extractor(CelebrationCatalog c) => (from, to) => Extract(c, from, to);

        static ReplayClip Extract(CelebrationCatalog c, long fromTick, long toTick)
        {
            if (toTick <= fromTick) throw new ArgumentException("빈 구간");
            long from = fromTick * 3, to = toTick * 3;
            var frames = new ReplayFrame[to - from];
            for (long i = from; i < to; i++) frames[i - from] = Frame(c, i);
            var events = new List<SimEvent>();
            long seq = 1;
            for (int k = 0; k < Count(c); k++)
            {
                long g = Tick(GoalTime(k));
                if (g < fromTick || g >= toTick) continue;
                events.Add(new SimEvent { Seq = seq++, Tick = g, Substep = SimEvent.TickStart, Kind = SimEventKind.Goal, Team = 0, PlayerId = Scorer + 1, OtherId = -1, Part = BodyPart.RightFoot });
                var a = c.Actions[k];
                int intensity = 0;
                for (int i = CelebrationCatalog.IntensityCount - 1; i >= 0; i--) if (a.Has((CelebrationIntensity)i)) { intensity = i; break; }
                var e = new SimEvent
                {
                    Seq = seq++, Tick = g, Substep = SimEvent.TickEnd, Kind = SimEventKind.CelebrationAssign, Team = 0, PlayerId = Scorer + 1, OtherId = -1,
                    A = (int)CelebrationRole.Scorer | k << 8,
                    B = intensity | (int)CelebrationDestination.Corner << 4 | 0 << 8 | (k + 1) << 16,
                    F0 = ApexAfter, F1 = a.Running ? ApexAfter + 0.5f : ArriveAfter,
                    X = (Finish.X + HalfL) / (2f * HalfL), Y = (Finish.Z + HalfW) / (2f * HalfW),
                };
                events.Add(e);
                long r = Tick(GoalTime(k) + Stage);
                if (r < toTick) events.Add(new SimEvent { Seq = seq++, Tick = r, Substep = SimEvent.TickEnd, Kind = SimEventKind.DeadBallPhase, A = (int)DeadBallPhase.Return, PlayerId = -1, OtherId = -1 });
            }
            return new ReplayClip(fromTick, toTick, frames, events.ToArray());
        }

        static long Tick(double t) => (long)Math.Round(t * 10d);

        /// <summary>득점자: 골 + 0.6 s부터 도착까지 마무리 지점으로 (도착 뒤 정지). 나머지: 서 있음.</summary>
        static ReplayFrame Frame(CelebrationCatalog c, long index)
        {
            double t = index / 30d;
            var f = new ReplayFrame { Index = index, BallPhase = BallPhase.Rolling, BallOwnerSlot = -1 };
            int k = (int)Math.Floor((t - First + 2d) / Gap);
            k = Math.Max(0, Math.Min(Count(c) - 1, k));
            double g = GoalTime(k);
            // 달리며 하는 동작은 정점 뒤 0.5 s까지 달린다 (정점 캡처에서 달리는 중)
            double arrive = c.Actions[k].Running ? ApexAfter + 0.5d : ArriveAfter;
            for (int e = 0; e < Squad.Slots; e++)
            {
                Vec3 p;
                float yaw = e < 11 ? 0f : MathF.PI;
                if (e == Scorer)
                {
                    double u = (t - g - 0.6d) / (arrive - 0.6d);
                    u = u < 0 ? 0 : u > 1 ? 1 : u;
                    u = u * u * (3d - 2d * u); // 출발·정지를 부드럽게 (속도 점프 경고 없게)
                    p = Start + (Finish - Start) * (float)u;
                    var dir = Finish - Start;
                    yaw = MathF.Atan2(dir.Z, dir.X);
                }
                else p = Rest(e);
                Write(f, e, p.X, p.Z, yaw);
                f.Hints[e] = MotionHint.Idle;
                f.PlayerIds[e] = e + 1;
            }
            Write(f, ReplayFrame.BallEntity, 52.9f, 1.5f, 0f);
            f.Values[ReplayFrame.BallEntity * ReplayFrame.Stride + 2] = 0.11f;
            for (int o = 0; o < 3; o++) Write(f, ReplayFrame.FirstOfficial + o, o == 0 ? 0f : o == 1 ? -20f : 20f, o == 0 ? 10f : o == 1 ? -35f : 35f, 0f);
            return f;
        }

        static Vec3 Rest(int e)
        {
            int team = e / 11, i = e % 11;
            float side = team == 0 ? 1f : -1f;
            if (i == 0) return new Vec3(-48f * side, 0f, 0f);
            float x = (i <= 4 ? -30f : i <= 8 ? -5f : 15f) * side;
            float z = ((i - 1) % 4 - 1.5f) * 14f;
            return new Vec3(x, 0f, z);
        }

        static void Write(ReplayFrame f, int e, float x, float z, float yaw)
        {
            int i = e * ReplayFrame.Stride;
            f.Values[i] = x + HalfL;
            f.Values[i + 1] = z + HalfW;
            f.Values[i + 2] = 0f;
            f.Values[i + 3] = yaw;
        }
    }
}
