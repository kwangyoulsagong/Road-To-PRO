using System.Collections.Generic;
using NUnit.Framework;
using RoadToPro.Core.Hashing;
using RoadToPro.MatchEngine.Match;
using RoadToPro.MatchEngine.Match.Celebration;
using RoadToPro.MatchEngine.Match.Events;
using RoadToPro.Tests.EditMode.Presentation.Highlight;

namespace RoadToPro.Tests.EditMode.MatchEngine.Celebration
{
    /// <summary>specs/060 AC-10 시뮬 부분: 같은 시드 2회 계획 해시, 스냅샷 복원 재시뮬, 선택 난수 흐름 분리.</summary>
    [Category("Determinism")]
    public sealed class CelebrationDeterminismTests
    {
        static ulong Seed => LiveContactAuditTests.FixedSeeds()[0];

        static ulong AssignHash(SimEventLog log, long fromTick = 0)
        {
            var h = StableHasher.Create();
            int n = 0;
            for (int i = 0; i < log.Count; i++)
            {
                var e = log[i];
                if (e.Tick < fromTick || (e.Kind != SimEventKind.CelebrationAssign && e.Kind != SimEventKind.CelebrationFallback)) continue;
                e.AddTo(ref h);
                n++;
            }
            h.Add(n);
            return h.Value;
        }

        [Test]
        public void SameSeed_TwiceSamePlans()
        {
            var a = LiveContactAudit.Played90(Seed);
            var b = LiveContactAudit.NewSim(Seed);
            b.RunToEnd();
            Assert.That(AssignHash(b.Log), Is.EqualTo(AssignHash(a.Log)), "계획 이벤트 해시");
            Assert.That(b.Log.Hash, Is.EqualTo(a.Log.Hash), "이벤트 로그 해시");
            Assert.That(b.StateHash(), Is.EqualTo(a.StateHash()));
            int plans = 0;
            for (int i = 0; i < a.Log.Count; i++) if (a.Log[i].Kind == SimEventKind.CelebrationAssign) plans++;
            Assert.That(plans, Is.GreaterThan(0), "계획이 실제로 나왔다");
        }

        /// <summary>키 모먼트 재시뮬(019)처럼 골 전 스냅샷에서 다시 돌리면 같은 골 → 같은 세리머니.</summary>
        [Test]
        public void ResumeFromSnapshot_SameGoalSamePlan()
        {
            var full = LiveContactAudit.Played90(Seed);
            long goalTick = -1;
            for (int i = 0; i < full.Log.Count; i++)
                if (full.Log[i].Kind == SimEventKind.Goal && full.Log[i].Tick > 3000) { goalTick = full.Log[i].Tick; break; }
            Assume.That(goalTick, Is.GreaterThan(0), "3000틱 뒤 골");
            var snap = full.NearestSnapshot(goalTick - 50);
            Assert.That(snap, Is.Not.Null, "골 전 스냅샷");
            var resumed = LiveContactAudit.NewSim(Seed);
            resumed.Restore(snap, full.Log, full.Checkpoints);
            resumed.RunToEnd();
            Assert.That(AssignHash(resumed.Log, snap.Tick), Is.EqualTo(AssignHash(full.Log, snap.Tick)), "스냅샷 뒤 계획 이벤트");
            Assert.That(resumed.Log.Hash, Is.EqualTo(full.Log.Hash));
        }

        /// <summary>결정론 리뷰 M2(a): 세리머니 단계 도중 스냅샷(계획 활성·경유점 통과 상태)에서 복원해도 로그·상태가 같다.</summary>
        [Test]
        public void ResumeFromMidCelebrationSnapshot_SameLogAndState()
        {
            CelebrationLive.Goal hit = null;
            RoadToPro.MatchEngine.Match.Replay.MatchSnapshot snap = null;
            foreach (var g in CelebrationLive.Goals())
            {
                var s = g.Sim.NearestSnapshot(g.Tick + (long)(g.Stage * 10f) - 1);
                if (s != null && s.Tick > g.Tick) { hit = g; snap = s; break; }
            }
            Assume.That(hit, Is.Not.Null, "세리머니 단계 안에 스냅샷이 있는 골");
            var resumed = LiveContactAudit.NewSim(hit.Seed);
            resumed.Restore(snap, hit.Sim.Log, hit.Sim.Checkpoints);
            Assert.That(resumed.Context.Celebration.Plan.Active, Is.True, "복원 직후 계획 활성");
            resumed.RunToEnd();
            Assert.That(resumed.Log.Hash, Is.EqualTo(hit.Sim.Log.Hash), "로그 해시");
            Assert.That(resumed.StateHash(), Is.EqualTo(hit.Sim.StateHash()), "상태 해시");
        }

        /// <summary>결정론 리뷰 M2(b): Reseed = new SeedRng(seed).</summary>
        [Test]
        public void SeedRng_Reseed_EqualsNewInstance()
        {
            var r = new RoadToPro.Core.Random.SeedRng(1UL);
            foreach (var seed in new ulong[] { 0UL, 1UL, 42UL, 0xDEADBEEFUL, ulong.MaxValue, RoadToPro.Core.Random.RngStreams.DeriveSeed(7UL, RoadToPro.Core.Random.RngStreamId.Celebration, 3UL) })
            {
                r.NextU64();
                r.Reseed(seed);
                Assert.That(r.SaveState(), Is.EqualTo(new RoadToPro.Core.Random.SeedRng(seed).SaveState()), seed.ToString());
            }
        }

        /// <summary>
        /// FR-60: 선택 난수는 세리머니 흐름(골 순번 하위 id)에서만 — 같은 시드에서 첫 골 이전 경기 진행이 세리머니 데이터 유무와 무관하게 같고,
        /// 첫 골 틱의 진행 난수(판단·심판·진행) 상태도 같다(세리머니가 진행 흐름에서 뽑지 않음).
        /// </summary>
        [Test]
        public void SelectionRng_NeverDrawsFromProgressStreams()
        {
            var with = LiveContactAudit.NewSim(Seed);
            var tu = with.Tuning;
            var without = new MatchSim(with.Setup.Clone(), new MatchTuning(tu.Ball, tu.Kinematics, tu.Match, tu.Shape, tu.Scenario, tu.Goalkeeper, tu.Decision, tu.Action), with.Options);
            long goal = -1;
            while (!with.IsFinished && goal < 0)
            {
                with.StepTick();
                without.StepTick();
                for (int i = with.Log.Count - 1; i >= 0 && with.Log[i].Tick == with.NextTick - 1; i--)
                    if (with.Log[i].Kind == SimEventKind.Goal) goal = with.Log[i].Tick;
            }
            Assume.That(goal, Is.GreaterThan(0));
            var c1 = with.Context; var c2 = without.Context;
            Assert.That(c1.DecisionRng.SaveState(), Is.EqualTo(c2.DecisionRng.SaveState()), "판단 난수");
            Assert.That(c1.RefereeRng.SaveState(), Is.EqualTo(c2.RefereeRng.SaveState()), "심판 난수");
            Assert.That(c1.FlowRng.SaveState(), Is.EqualTo(c2.FlowRng.SaveState()), "진행 난수");
            Assert.That(c1.Actions.Rng.SaveState(), Is.EqualTo(c2.Actions.Rng.SaveState()), "액션 난수 (리뷰 M2(c))");
            // GK 난수(GoalkeeperSystem.Rng)는 internal이라 여기서 못 본다 — 같은 시드 2회·스냅샷 복원 해시 테스트가 간접으로 덮는다
            Assert.That(c1.Celebration.Plan.Active, Is.True, "골 틱에 계획");
            Assert.That(c2.Celebration, Is.Null);
        }
    }
}
