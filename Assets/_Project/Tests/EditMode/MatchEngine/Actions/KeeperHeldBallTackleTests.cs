using System.Reflection;
using NUnit.Framework;
using RoadToPro.Core.Math;
using RoadToPro.Core.Random;
using RoadToPro.MatchEngine.Ball;
using RoadToPro.MatchEngine.Match;
using RoadToPro.MatchEngine.Match.Events;
using RoadToPro.MatchEngine.Scenarios;
using RoadToPro.Tests.EditMode.MatchEngine.Scenarios;

namespace RoadToPro.Tests.EditMode.MatchEngine.Actions
{
    /// <summary>
    /// specs/095 (AC-01·02·03·04, FR-02~05): 손 보유 GK(074 손 보유 시계)는 태클·탈취 대상이 아니다. 발로 가진 GK·박스 밖 GK는 지금처럼 대상이다.
    /// 고정 상황(<see cref="DuelFixture"/>): 팀 0 GK(슬롯 0)를 자기 박스 안에 두고 공을 준다. 상대(슬롯 13)가 0.8 m 앞에서 압박한다.
    /// </summary>
    public class KeeperHeldBallTackleTests
    {
        const string SureWin = "{\"act.tackle.b0\": 3}"; // 판정 확률 상한에 가깝게 (DuelEdgeCaseTests와 같음)
        const int Gk = 0, Opp = 13;

        static DuelFixture Setup(bool held, float boxDepth = 6f)
        {
            var f = new DuelFixture(7095UL, SureWin);
            var goal = f.Ctx.OwnGoal(0);
            var dir = f.Ctx.AttackDir(0);
            var gp = new Vec2(goal.X + dir * boxDepth, goal.Y);
            f.Put(Gk, gp, new Vec2(dir, 0f));
            f.Put(Opp, gp + new Vec2(dir * 0.8f, 0f), new Vec2(-dir, 0f));
            f.Own(Gk);
            if (held) f.Ctx.Keepers.StartHold(f.Ctx, 0, f.Ctx.Kinematics.Substep);
            return f;
        }

        static bool Held(DuelFixture f) => f.Ctx.Keepers.HoldSubsteps(f.Ctx, 0, f.Ctx.Kinematics.Substep) >= 0;

        static int TackleLike(DuelFixture f)
        {
            int n = 0;
            foreach (var e in f.Events)
                if (e.Kind == SimEventKind.Tackle || e.Kind == SimEventKind.BallRecovered || e.Kind == SimEventKind.Contact || e.Kind == SimEventKind.Foul) n++;
            return n;
        }

        [Test]
        public void Press_HeldKeeper_NoTackleScheduled()
        {
            var f = Setup(held: true);
            Assert.IsTrue(Held(f), "준비: 손 보유");
            Assert.IsFalse(f.Duels.TryTackleAttempt(f.Ctx, Opp, Gk, 1f, f.Ctx.DecisionRng), "압박 태클 굴림 없음");
            Assert.IsFalse(f.Duels.ScheduleTackle(f.Ctx, Opp, Gk, false), "예약 입구도 막음");
            Assert.IsFalse(f.Duels.TackleOf(Opp).Active);
        }

        [Test]
        public void Press_HeldKeeper_ConsumesNoDecisionRng()
        {
            var f = Setup(held: true);
            var before = f.Ctx.DecisionRng.SaveState();
            f.Duels.TryTackleAttempt(f.Ctx, Opp, Gk, 1f, f.Ctx.DecisionRng);
            Assert.AreEqual(before, f.Ctx.DecisionRng.SaveState(), "결정 RNG 소비 없음 (검사가 굴림 앞)");
        }

        [Test]
        public void Press_KeeperBallAtFeet_TackleScheduled()
        {
            var f = Setup(held: false);
            Assert.IsFalse(Held(f), "준비: 발로 가진 공");
            Assert.IsTrue(f.Duels.TryTackleAttempt(f.Ctx, Opp, Gk, 1f, f.Ctx.DecisionRng), "발로 가진 GK는 태클 대상");
            Assert.IsTrue(f.Duels.TackleOf(Opp).Active);
        }

        [Test]
        public void Press_KeeperOutsideBox_TackleScheduled()
        {
            var f = Setup(held: true, boxDepth: 22f); // 박스(16.5 m) 밖
            f.Tick(); // 074: 박스 밖이면 손 보유 시계가 꺼진다 (발로 가진 공)
            Assert.IsFalse(Held(f), "박스 밖은 손 보유 아님");
            Assert.IsTrue(f.Duels.ScheduleTackle(f.Ctx, Opp, Gk, false), "박스 밖 GK는 태클 대상");
        }

        [Test]
        public void ScenarioEngage_HeldKeeper_NoTackle()
        {
            var f = Setup(held: true);
            var rng = new SeedRng(95UL);
            var before = rng.SaveState();
            var exec = new StepExecutor(ScenarioTestKit.Samples(), null, rng);
            var m = typeof(StepExecutor).GetMethod("TryDuelTackle", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(m, "StepExecutor.TryDuelTackle");
            var ok = (bool)m.Invoke(exec, new object[] { f.Ctx, Opp, Gk });
            Assert.IsFalse(ok, "Engage 태클 예약 없음");
            Assert.IsFalse(f.Duels.TackleOf(Opp).Active);
            Assert.AreEqual(before, rng.SaveState(), "시나리오 RNG 소비 없음");
        }

        [Test]
        public void PendingTackle_KeeperPicksUp_CancelledNoContact()
        {
            var f = Setup(held: false);
            Assert.IsTrue(f.Duels.ScheduleTackle(f.Ctx, Opp, Gk, false), "발로 가진 GK에 예약");
            f.Ctx.Keepers.StartHold(f.Ctx, 0, f.Ctx.Kinematics.Substep); // 판정 전에 손으로 집음
            Assert.IsTrue(Held(f));
            var resolved = f.Duels.TacklesResolved;
            var contacts = f.Duels.Contacts;
            f.Ticks(5);
            Assert.IsFalse(f.Duels.TackleOf(Opp).Active, "예약 취소");
            Assert.AreEqual(resolved, f.Duels.TacklesResolved, "판정 없음");
            Assert.AreEqual(contacts, f.Duels.Contacts, "접촉 없음");
            Assert.AreEqual(0, TackleLike(f), "태클·회수·접촉·파울 이벤트 없음");
            Assert.AreEqual(BallPhase.Controlled, f.Ctx.Ball.Phase);
            Assert.AreEqual(Gk, f.Ctx.Ball.OwnerId, "GK가 계속 가짐");
        }

        [Test]
        public void PendingTackle_KeeperBallAtFeet_Resolves()
        {
            var f = Setup(held: false);
            Assert.IsTrue(f.Duels.ScheduleTackle(f.Ctx, Opp, Gk, false));
            var resolved = f.Duels.TacklesResolved;
            f.Ticks(5);
            Assert.AreEqual(resolved + 1, f.Duels.TacklesResolved, "대조: 발로 가진 GK는 판정");
        }

        [Test]
        public void HeldKeeper_NeverStealOwner()
        {
            var f = Setup(held: true);
            var dir = f.Ctx.AttackDir(0);
            var goal = f.Ctx.OwnGoal(0);
            f.Seek(Gk, new Vec2(goal.X + dir * 15f, goal.Y)); // 박스 선 쪽으로 걸어 나감 (074 손 배급 대기)
            f.Seek(Opp, f.Ctx.SlotState(Gk).Position);
            var touches = f.Duels.Touches;
            for (int i = 0; i < 40 && Held(f); i++) f.Tick();
            Assert.AreEqual(touches, f.Duels.Touches, "GK 소유 공에는 드리블 터치(이격)가 없다");
            foreach (var e in f.Events)
                Assert.IsFalse(e.Kind == SimEventKind.BallRecovered || e.Kind == SimEventKind.Tackle, $"탈취·태클 없음: {e.Kind} 틱 {e.Tick}");
            Assert.AreEqual(Gk, f.Ctx.Ball.OwnerId);
        }
    }
}
