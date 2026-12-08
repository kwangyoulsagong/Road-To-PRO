using NUnit.Framework;
using RoadToPro.Core.Math;
using RoadToPro.MatchEngine.Ball;
using RoadToPro.MatchEngine.Match;
using RoadToPro.MatchEngine.Match.Events;
using RoadToPro.MatchEngine.Match.Pipeline;
using RoadToPro.MatchEngine.Match.Replay;
using RoadToPro.Tests.EditMode.MatchEngine.Tactics;
using static RoadToPro.Tests.EditMode.MatchEngine.Match.MatchTestKit;

namespace RoadToPro.Tests.EditMode.MatchEngine.Actions
{
    /// <summary>
    /// specs/092 FR-14 · AC-09·10 (개정 3): 선수가 공을 건드린 뒤 t_lock(0.2 s) 안에는 다른 선수가 느슨한 공을 잡지 못한다 — 첫 터치 이격 뒤
    /// 바로 옆 상대가 다음 서브스텝에 잡고 되돌아가는 핑퐁 방지. 건드린 선수 자신·킥으로 나간 공은 대상이 아니다.
    /// </summary>
    public class LooseBallLockTests
    {
        const int Lock = 20; // 0.2 s / 0.01 s

        static ActionFixture LooseBetween(out int toucher, out int other)
        {
            var f = new ActionFixture();
            toucher = 0;
            other = 11;
            f.Put(toucher, new Vec2(40f, 34f), new Vec2(1f, 0f));   // 건드린 선수는 반경 밖
            f.Put(other, new Vec2(50f, 34f), new Vec2(-1f, 0f));
            f.Loose(new Vec2(49.6f, 34f), new Vec2(0.3f, 0f), lastTeam: 0, lastKick: BallActionKind.None, lastKicker: -1);
            return f;
        }

        [Test]
        public void OtherPlayer_CannotClaim_WithinLock_ThenClaims()
        {
            var f = LooseBetween(out var toucher, out var other);
            f.Ctx.Actions.Lock(f.Ctx, toucher, f.Abs + 1);
            f.RunReception(Lock - 1);
            Assert.AreNotEqual(BallPhase.Controlled, f.Ctx.Ball.Phase, "잠금 안에 잡음");
            f.RunReception(10);
            Assert.AreEqual(BallPhase.Controlled, f.Ctx.Ball.Phase, "잠금 뒤에도 못 잡음");
            Assert.AreEqual(other, f.Ctx.Ball.OwnerId);
        }

        [Test]
        public void Toucher_NotBlocked()
        {
            var f = LooseBetween(out _, out var other);
            f.Ctx.Actions.Lock(f.Ctx, other, f.Abs + 1);   // 잠금 주인 = 공 옆 선수 → 바로 잡을 수 있다
            f.RunReception(3);
            Assert.AreEqual(BallPhase.Controlled, f.Ctx.Ball.Phase);
            Assert.AreEqual(other, f.Ctx.Ball.OwnerId);
        }

        [Test]
        public void Kick_ClearsLock()
        {
            var f = new ActionFixture();
            const int kicker = 3, other = 14;
            f.Put(kicker, new Vec2(50f, 34f), new Vec2(1f, 0f));
            f.Put(other, new Vec2(51.6f, 34f), new Vec2(-1f, 0f));
            f.Own(kicker);
            f.Ctx.Actions.Lock(f.Ctx, kicker, f.Abs + 1);
            f.Kick(new BallAction { Kind = BallActionKind.Clearance, KickerSlot = kicker, TargetSlot = -1, Velocity = new Vec3(1.5f, 0f, 0f) }, 30);
            f.RunReception(Lock - 5);   // 잠금 시간 안 — 킥한 공이라 잡을 수 있어야 한다
            Assert.AreEqual(BallPhase.Controlled, f.Ctx.Ball.Phase, "킥한 공을 잠금 때문에 못 잡음");
            Assert.AreEqual(other, f.Ctx.Ball.OwnerId);
        }

        /// <summary>092 FR-17 (개정 4): 다른 선수가 공을 찬 뒤 t_min(0.1 s) 안에는 바로 옆 선수도 잡지 못한다 — 그 뒤에는 잡는다.</summary>
        [Test]
        public void MinGap_AfterKick_BlocksOthers_ThenClaims()
        {
            var f = new ActionFixture();
            const int kicker = 3, other = 14;
            f.Put(kicker, new Vec2(50f, 34f), new Vec2(1f, 0f));
            f.Put(other, new Vec2(50.9f, 34f), new Vec2(-1f, 0f));   // 1 m 안 — 공이 나가자마자 반경 안
            f.Own(kicker);
            f.Kick(new BallAction { Kind = BallActionKind.Clearance, KickerSlot = kicker, TargetSlot = -1, Velocity = new Vec3(0.8f, 0f, 0f) }, 30);
            Assert.AreNotEqual(BallPhase.Controlled, f.Ctx.Ball.Phase, "킥 실행");
            f.RunReception(MinGap - 2);
            Assert.AreNotEqual(BallPhase.Controlled, f.Ctx.Ball.Phase, "최소 간격 안에 잡음");
            f.RunReception(30);
            Assert.AreEqual(BallPhase.Controlled, f.Ctx.Ball.Phase, "최소 간격 뒤에도 못 잡음");
            Assert.AreEqual(other, f.Ctx.Ball.OwnerId);
        }

        const int MinGap = 10; // 0.1 s / 0.01 s

        /// <summary>AC-10: 같은 시드 2회 이벤트 로그 해시 같음, 중간 체크포인트에서 복원해 끝까지 = 처음부터.</summary>
        [Test, Category("Determinism")]
        public void SameSeed_Hash_Checkpoint()
        {
            var a = ShapeTestKit.Sim(WithCheckpoints(CheckpointMode.All), ShapeTestKit.Setup(seed: 7400UL));
            var ra = a.RunToEnd();
            var rb = ShapeTestKit.Sim(null, ShapeTestKit.Setup(seed: 7400UL)).RunToEnd();
            Assert.AreEqual(ra.EventLogHash, rb.EventLogHash, "같은 시드 2회");
            var snap = a.NearestSnapshot(30_000);
            Assert.Greater(snap.Tick, 0L);
            var c = a.Fork();
            c.Restore(snap, a.Log, a.Checkpoints);
            Assert.AreEqual(ra.EventLogHash, c.RunToEnd().EventLogHash, "체크포인트 복원 뒤 재시뮬");
        }
    }
}
