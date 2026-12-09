using System.Collections.Generic;
using NUnit.Framework;
using RoadToPro.MatchEngine.Match;
using RoadToPro.Tests.EditMode.MatchEngine.Tactics;

namespace RoadToPro.Tests.EditMode.MatchEngine.Actions
{
    /// <summary>
    /// specs/095 (AC-01·05, FR-01·06): 손 보유 GK가 대상인 태클 예약·판정·탈취·태클 파울이 없다.
    /// 회귀는 측정 시드 7400~7403·7410(D39 장면 시드) 5경기. 100경기(시드 7400·8400)는 Explicit 진단으로 증거에 남긴다(경기 지표 측정과 같은 픽스처 — `MatchFeelReportTests.RunOne` 설정).
    /// </summary>
    public class KeeperHeldBallTackleMeterTests
    {
        public static readonly ulong[] MeasureSeeds = { 7400UL, 7401UL, 7402UL, 7403UL, 7410UL };

        static KeeperHeldBallTackleMeter[] _seedRuns;

        static KeeperHeldBallTackleMeter RunOne(ulong seed)
        {
            var sim = new MatchSim(ShapeTestKit.Setup(seed: seed), ShapeTestKit.TuningWithShape());
            var m = new KeeperHeldBallTackleMeter(sim);
            sim.RunToEnd();
            m.Finish();
            return m;
        }

        static KeeperHeldBallTackleMeter[] RunMany(IReadOnlyList<ulong> seeds)
        {
            ShapeTestKit.Setup(seed: 1UL); // 공유 데이터 캐시를 먼저 채운다 (MatchFeelReportTests와 같음)
            var res = new KeeperHeldBallTackleMeter[seeds.Count];
            System.Threading.Tasks.Parallel.For(0, seeds.Count, i => res[i] = RunOne(seeds[i]));
            return res;
        }

        static KeeperHeldBallTackleMeter[] SeedRuns() => _seedRuns ??= RunMany(MeasureSeeds);

        static ulong[] Range(ulong first, int n)
        {
            var r = new ulong[n];
            for (int i = 0; i < n; i++) r[i] = first + (ulong)i;
            return r;
        }

        static List<string> Bad(KeeperHeldBallTackleMeter[] runs, IReadOnlyList<ulong> seeds, bool foulsOnly)
        {
            var bad = new List<string>();
            for (int i = 0; i < runs.Length; i++)
            {
                if (!foulsOnly)
                    foreach (var h in runs[i].Schedules) if (bad.Count < 30) bad.Add($"시드 {seeds[i]} {h}");
                foreach (var h in runs[i].Hits)
                    if ((!foulsOnly || h.What == "태클 파울") && bad.Count < 30) bad.Add($"시드 {seeds[i]} {h}");
            }
            return bad;
        }

        /// <summary>095 T02·T05 진단: 측정 시드 + 100경기 × 2 → .farm/095-measure.json (evidence/measure-before|after.json으로 옮긴다).</summary>
        [Test, Explicit("095 진단"), Category("Slow"), Timeout(7_200_000)]
        public void Diagnose_Seeds()
        {
            var a = Range(7400UL, 100);
            var b = Range(8400UL, 100);
            var groups = new List<(string, ulong[], KeeperHeldBallTackleMeter[])>
            {
                ("measure-seeds 7400~7403·7410", MeasureSeeds, SeedRuns()),
                ("100경기 7400", a, RunMany(a)),
                ("100경기 8400", b, RunMany(b)),
            };
            var label = System.IO.File.Exists(".farm/095-label.txt") ? System.IO.File.ReadAllText(".farm/095-label.txt").Trim() : "measure";
            var json = KeeperHeldBallTackleMeter.Json(label, groups);
            System.IO.Directory.CreateDirectory(".farm");
            System.IO.File.WriteAllText(".farm/095-measure.json", json);
            TestContext.WriteLine(json);
        }

        [Test]
        public void MeasureSeeds_NoHeldKeeperTackle()
        {
            var bad = Bad(SeedRuns(), MeasureSeeds, false);
            Assert.That(bad, Is.Empty, string.Join("\n", bad));
        }

        [Test]
        public void Seed7410_NoHeldKeeperFoul()
        {
            var bad = Bad(SeedRuns(), MeasureSeeds, true);
            Assert.That(bad, Is.Empty, string.Join("\n", bad));
        }
    }
}
