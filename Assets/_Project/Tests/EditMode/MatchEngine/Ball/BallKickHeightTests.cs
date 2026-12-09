using NUnit.Framework;
using RoadToPro.Core.Math;
using RoadToPro.MatchEngine.Ball;

namespace RoadToPro.Tests.EditMode.MatchEngine.Ball
{
    /// <summary>
    /// specs/094 AC-10 (FR-11): 바닥보다 높은 공을 차면(수직 속도 ≤ 0 포함) 높이를 지우지 않고 날아가는 공으로 내보낸다.
    /// T01 측정: 높은 공 받기의 첫 터치 이격(땅 킥)이 공을 한 서브스텝에 0.56~2.31 m → 0.11 m로 내렸다.
    /// </summary>
    public class BallKickHeightTests
    {
        static BallState HeldAt(Vec3 pos)
        {
            var s = BallState.InAir(pos, Vec3.Zero, Vec3.Zero);
            BallCommands.TakeControl(ref s, 5, pos, new BallEventBuffer());
            return s;
        }

        [TestCase(0f)]
        [TestCase(-2f)]
        public void Kick_FromChestHeight_KeepsHeightAndFalls(float vz)
        {
            var p = BallTestKit.Params();
            var s = HeldAt(new Vec3(52.5f, 34f, 1.4f));
            BallCommands.Kick(ref s, new Vec3(3f, 0f, vz), Vec3.Zero, p, new BallEventBuffer());
            Assert.That(s.Phase, Is.EqualTo(BallPhase.Air));
            Assert.That(s.Position.Z, Is.EqualTo(1.4f).Within(1e-5f), "킥 순간 높이 유지");
            var prevZ = s.Position.Z;
            var ev = new BallEventBuffer();
            var landed = false;
            for (int i = 0; i < 400 && s.Phase != BallPhase.Rest; i++)
            {
                ev.Clear();
                BallStepper.Step(ref s, p, ev, out _);
                var maxDrop = (-vz + 9.81f * (i + 1) * 0.01f) * 0.01f + 0.01f; // 이번 서브스텝 낙하 + 1 cm
                Assert.That(prevZ - s.Position.Z, Is.LessThanOrEqualTo(maxDrop), $"서브스텝 {i} 낙차");
                if (s.Phase == BallPhase.Rolling) { landed = true; break; }
                if (i == 0) Assert.That(1.4f - s.Position.Z, Is.LessThanOrEqualTo(0.01f + -vz * 0.01f), "첫 서브스텝 높이 변화 ≤ 1 cm + 아래 속도 몫");
                prevZ = s.Position.Z;
            }
            Assert.That(landed, Is.True, "떨어져 튄 뒤 구르는 공이 된다");
        }

        [Test]
        public void Kick_GroundBall_RollsImmediately()
        {
            var p = BallTestKit.Params();
            var s = HeldAt(new Vec3(52.5f, 34f, p.Radius));
            BallCommands.Kick(ref s, new Vec3(8f, 0f, 0f), Vec3.Zero, p, new BallEventBuffer());
            Assert.That(s.Phase, Is.EqualTo(BallPhase.Rolling));
            Assert.That(s.Position.Z, Is.EqualTo(p.Radius));
        }

        [Test]
        public void Kick_Lofted_Unchanged()
        {
            var p = BallTestKit.Params();
            var s = HeldAt(new Vec3(52.5f, 34f, p.Radius));
            BallCommands.Kick(ref s, new Vec3(15f, 0f, 8f), Vec3.Zero, p, new BallEventBuffer());
            Assert.That(s.Phase, Is.EqualTo(BallPhase.Air));
        }
    }
}
