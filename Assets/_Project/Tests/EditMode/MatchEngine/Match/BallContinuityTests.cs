using System.Collections.Generic;
using NUnit.Framework;
using RoadToPro.MatchEngine.Actions;
using RoadToPro.MatchEngine.Match;
using RoadToPro.MatchEngine.Match.Replay;
using RoadToPro.Tests.EditMode.MatchEngine.Tactics;
using static RoadToPro.Tests.EditMode.MatchEngine.Match.MatchTestKit;

namespace RoadToPro.Tests.EditMode.MatchEngine.Match
{
    /// <summary>
    /// specs/094 (AC-01·02, FR-01~03): 측정 시드 7400~7403 실경기(010 경로, 092 측정과 같음)에서 시뮬 공이 순간 이동하지 않는다.
    /// </summary>
    public class BallContinuityTests
    {
        /// <summary>FR-03 v_phys (m/s), FR-02 ε_traj (m) — 튜닝 `act.ball.vPhys`·`act.ball.trajEps` (FR-06).</summary>
        public static float VPhys => ActionParams.Defaults.BallVPhys;
        public static float TrajEps => ActionParams.Defaults.BallTrajEps;

        static List<(ulong seed, BallContinuityMeter m, List<BallContinuityMeter.OffSegment> off, int offChecked)> _runs;

        internal static List<(ulong seed, BallContinuityMeter m, List<BallContinuityMeter.OffSegment> off, int offChecked)> Runs()
        {
            if (_runs != null) return _runs;
            var arr = new (ulong, BallContinuityMeter, List<BallContinuityMeter.OffSegment>, int)[4];
            System.Threading.Tasks.Parallel.For(0, arr.Length, i =>
            {
                var seed = 7400UL + (ulong)i;
                var sim = ShapeTestKit.Sim(WithCheckpoints(CheckpointMode.All), ShapeTestKit.Setup(seed: seed));
                var m = new BallContinuityMeter(sim, VPhys);
                sim.RunToEnd();
                var off = m.EventsOffSegment(TrajEps, out var n);
                arr[i] = (seed, m, off, n);
            });
            return _runs = new List<(ulong, BallContinuityMeter, List<BallContinuityMeter.OffSegment>, int)>(arr);
        }

        /// <summary>094 T01·T06 진단: 분포·분류 → .farm/094-measure.json (evidence/measure-before|after.json으로 옮긴다).</summary>
        [Test, Explicit("094 진단")]
        public void Diagnose_LiveSeeds()
        {
            var runs = Runs();
            var json = BallContinuityMeter.Json("094", runs, VPhys);
            System.IO.Directory.CreateDirectory(".farm");
            System.IO.File.WriteAllText(".farm/094-measure.json", json);
            TestContext.WriteLine(json);
        }

        [Test]
        public void Live_MaxSubstepSpeed_WithinVPhys()
        {
            var bad = new List<string>();
            foreach (var r in Runs())
                foreach (var j in r.m.InPlayJumps())
                    if (bad.Count < 30) bad.Add($"시드 {r.seed} {j}");
            Assert.That(bad, Is.Empty, string.Join("\n", bad));
        }

        [Test]
        public void Live_TransitionEvents_OnSegment()
        {
            var bad = new List<string>();
            int n = 0;
            foreach (var r in Runs())
            {
                n += r.offChecked;
                foreach (var o in r.off)
                    if (bad.Count < 30) bad.Add($"시드 {r.seed} {o}");
            }
            Assert.That(n, Is.GreaterThan(1000), "검사한 접촉 이벤트가 너무 적다");
            Assert.That(bad, Is.Empty, string.Join("\n", bad));
        }

        [Test]
        public void Live_NoHeightDrop()
        {
            var bad = new List<string>();
            foreach (var r in Runs())
                foreach (var j in r.m.HeightDrops)
                    if (bad.Count < 30) bad.Add($"시드 {r.seed} {j}");
            Assert.That(bad, Is.Empty, string.Join("\n", bad));
        }
    }
}
