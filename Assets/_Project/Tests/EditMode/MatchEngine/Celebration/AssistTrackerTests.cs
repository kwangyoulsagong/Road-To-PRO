using NUnit.Framework;
using RoadToPro.MatchEngine.Match.Celebration;
using RoadToPro.MatchEngine.Match.Events;

namespace RoadToPro.Tests.EditMode.MatchEngine.Celebration
{
    /// <summary>specs/060 FR-22 어시스트 판정 · 역전 기억 · 골 순번 · 직전 동작 (T05).</summary>
    public sealed class AssistTrackerTests
    {
        static SimEvent Ev(SimEventKind k, int team, int player, int a = 0)
        {
            var e = SimEvent.Make(k, team, player);
            e.A = a;
            return e;
        }

        [Test]
        public void LastTeammatePass_IsAssist()
        {
            var t = new AssistTracker();
            t.Observe(Ev(SimEventKind.Pass, 0, 7));
            t.Observe(Ev(SimEventKind.Pass, 0, 8));
            Assert.That(t.OnGoal(0, 9, 1, 0), Is.EqualTo(8));
        }

        [Test]
        public void Cross_And_HeaderPass_AreAssists()
        {
            var t = new AssistTracker();
            t.Observe(Ev(SimEventKind.Cross, 1, 105));
            Assert.That(t.OnGoal(1, 109, 1, 0), Is.EqualTo(105));
            t.Observe(Ev(SimEventKind.Header, 1, 106, a: 1));
            Assert.That(t.OnGoal(1, 109, 2, 0), Is.EqualTo(106));
        }

        [Test]
        public void SoloRun_SetPieceDirect_Rebound_NoAssist()
        {
            var t = new AssistTracker();
            t.Observe(Ev(SimEventKind.Pass, 0, 9));
            Assert.That(t.OnGoal(0, 9, 1, 0), Is.EqualTo(AssistTracker.NoPlayer), "자기 패스 뒤 단독");

            t.Observe(Ev(SimEventKind.Pass, 0, 4));
            t.OnRestart();
            Assert.That(t.OnGoal(0, 10, 2, 0), Is.EqualTo(AssistTracker.NoPlayer), "직접 프리킥");

            t.Observe(Ev(SimEventKind.Pass, 0, 4));
            t.Observe(Ev(SimEventKind.Shot, 0, 8));
            Assert.That(t.OnGoal(0, 9, 3, 0), Is.EqualTo(AssistTracker.NoPlayer), "동료 슈팅 리바운드");

            t.Observe(Ev(SimEventKind.Pass, 0, 4));
            t.Observe(Ev(SimEventKind.Interception, 1, 102));
            Assert.That(t.OnGoal(0, 9, 4, 0), Is.EqualTo(AssistTracker.NoPlayer), "상대 끊음");
        }

        [Test]
        public void OwnGoal_NoAssist()
        {
            var t = new AssistTracker();
            t.Observe(Ev(SimEventKind.Pass, 0, 4));
            Assert.That(t.OnGoal(0, -1, 1, 0), Is.EqualTo(AssistTracker.NoPlayer));
        }

        [Test]
        public void TrailedEarlier_GoalIndex_PreviousAction()
        {
            var t = new AssistTracker();
            t.OnGoal(1, 101, 1, 0);
            Assert.That(t.TrailedEarlier(0), Is.True);
            Assert.That(t.TrailedEarlier(1), Is.False);
            Assert.That(t.GoalIndex, Is.EqualTo(1));
            t.RememberAction(9, 3);
            Assert.That(t.PreviousAction(9), Is.EqualTo(3));
            Assert.That(t.PreviousAction(10), Is.EqualTo(-1));
        }
    }
}
