using System.Text;
using NUnit.Framework;
using RoadToPro.Core.Math;
using RoadToPro.MatchEngine.Match;
using RoadToPro.MatchEngine.Match.Celebration;

namespace RoadToPro.Tests.EditMode.MatchEngine.Celebration
{
    /// <summary>진단: 실경기 골 30개의 세리머니 여유(첫 합류 시각·합류 직전 속도·득점자 정점 속도) 표 (명시 실행, T10b 조정용).</summary>
    public sealed class CelebrationSweepTests
    {
        static CelebrationCatalog C => CelebrationCatalogTests.Default();

        [Test, Explicit("진단")]
        public void Sweep()
        {
            var sb = new StringBuilder("seed goal | joiner ord feasible first limit margin | v@contact | scorerStop | dist0\n");
            foreach (var g in CelebrationLive.Goals())
            {
                int scorer = g.SlotOfRole(CelebrationRole.Scorer);
                if (scorer < 0) continue;
                float k = g.Stage / C.StageBase;
                float limit = (C.NetContactMax + C.NetHold + C.Closeup) * k + C.FirstJoinAfterShot * k + 0.2f;
                float stop = ScorerStop(g, scorer);
                for (int s = 0; s < Squad.Slots; s++)
                {
                    if (g.Role(s) != CelebrationRole.Joiner || g.Order(s) != 0) continue;
                    float contact = CelebrationTimingTests.FirstContact(g, s, scorer);
                    float d0 = Vec2.Distance(CelebrationLive.Goal.Pos(g.At(0f), s), g.Target(scorer));
                    float tf = C.ReactMax * k + d0 / C.RunSpeed + C.RunSpeed / (2f * C.PlanAccel) + C.RunSpeed / (2f * C.PlanDecel);
                    bool feas = tf <= limit - 0.2f;
                    float v = Speed(g, s, contact);
                    sb.AppendLine($"{g.Seed} {g.Tick} | s{s} feas {(feas ? 1 : 0)} first {contact:F2} limit {limit:F2} margin {limit - contact:F2} | v {v:F1} | scorerStop {stop:F2} | d0 {d0:F1} tf {tf:F2}");
                }
            }
            System.IO.File.WriteAllText(".farm/060-sweep.txt", sb.ToString());
        }

        static float Speed(CelebrationLive.Goal g, int s, float t)
        {
            if (float.IsInfinity(t)) return -1f;
            var a = CelebrationLive.Goal.Pos(g.At(t - 0.1f), s);
            var b = CelebrationLive.Goal.Pos(g.At(t), s);
            return Vec2.Distance(a, b) / 0.1f;
        }

        /// <summary>득점자가 처음 0.5 m/s 아래로 멈춘 시각 (골 뒤 1 s부터).</summary>
        static float ScorerStop(CelebrationLive.Goal g, int s)
        {
            for (float t = 1f; t < g.Stage; t += 0.1f)
                if (Speed(g, s, t) < 0.5f) return t;
            return float.PositiveInfinity;
        }
    }
}
