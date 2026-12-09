using NUnit.Framework;
using RoadToPro.Core.Math;
using RoadToPro.MatchEngine.Ball;

namespace RoadToPro.Tests.EditMode.MatchEngine.Ball
{
    /// <summary>specs/094 AC-03 (FR-04): 소유 공은 운반 선수와 같이 움직이고, 운반 위치로는 상대 속력 ≤ relSpeed로만 다가간다.</summary>
    public class CarryFollowTests
    {
        const float Dt = 0.01f, Offset = 0.45f;
        /// <summary>튜닝 `act.carry.relSpeed` (094 FR-08 조정 뒤 5 m/s — 결정론 리뷰 L3: 실제 값으로 검증).</summary>
        static float Rel => RoadToPro.MatchEngine.Actions.ActionParams.Defaults.CarryRelSpeed;

        /// <summary>한 서브스텝 공 이동에서 선수 이동을 뺀 상대 속력 (m/s).</summary>
        static float RelSpeed(Vec2 before, Vec2 after, Vec2 carrierVel) => ((after - before) - carrierVel * Dt).Length() / Dt;

        [Test]
        public void Step_FarBall_ApproachesAtRelSpeed()
        {
            // 서 있는 선수가 운반 위치에서 1.5 m 떨어진 곳에서 공을 받는다
            var body = new Vec2(50f, 34f);
            var target = body + new Vec2(Offset, 0f);
            var ball = target + new Vec2(0f, 1.5f);
            int steps = 0;
            while ((ball - target).Length() > 1e-4f && steps < 1000)
            {
                var next = CarryFollow.Step(ball, target, Vec2.Zero, Dt, Rel);
                Assert.That(RelSpeed(ball, next, Vec2.Zero), Is.LessThanOrEqualTo(Rel + 1e-3f), $"서브스텝 {steps}");
                ball = next;
                steps++;
            }
            Assert.That((ball - target).Length(), Is.LessThanOrEqualTo(1e-4f));
            Assert.That(steps, Is.EqualTo((int)System.Math.Ceiling(1.5f / (Rel * Dt))).Within(1), "1.5 m ÷ relSpeed ÷ dt 서브스텝");
        }

        [Test]
        public void Step_AttachedBall_MovesWithCarrier()
        {
            var vel = new Vec2(7f, 0f);
            var body = new Vec2(50f, 34f);
            var ball = body + new Vec2(Offset, 0f);
            for (int i = 0; i < 100; i++)
            {
                body += vel * Dt;
                var target = body + new Vec2(Offset, 0f);
                var next = CarryFollow.Step(ball, target, vel, Dt, Rel);
                Assert.That((next - target).Length(), Is.LessThanOrEqualTo(1e-4f), $"서브스텝 {i}: 붙은 공은 그대로 붙어 있다");
                ball = next;
            }
        }

        [Test]
        public void Step_TurnAround_RelSpeedBounded()
        {
            // 달리던 선수가 0.3 s 동안 몸 방향을 180° 바꾼다 — 운반 위치는 몸 둘레로 0.9 m 돈다
            var vel = new Vec2(5f, 0f);
            var body = new Vec2(50f, 34f);
            var ball = body + new Vec2(Offset, 0f);
            float worst = 0f;
            for (int i = 0; i < 60; i++)
            {
                body += vel * Dt;
                var a = i < 30 ? System.MathF.PI * i / 30f : System.MathF.PI;
                var target = body + new Vec2(System.MathF.Cos(a), System.MathF.Sin(a)) * Offset;
                var next = CarryFollow.Step(ball, target, vel, Dt, Rel);
                worst = System.Math.Max(worst, RelSpeed(ball, next, vel));
                ball = next;
            }
            Assert.That(worst, Is.LessThanOrEqualTo(Rel + 1e-3f));
        }

        [Test]
        public void Step_ChestHeightBall_DescendsAtRelSpeed()
        {
            // 가슴(1.3 m)으로 받은 공이 발 앞 바닥 운반 높이로 내려온다 — 높이 포함 상대 속력 ≤ relSpeed
            var target = new Vec3(50.45f, 34f, 0.11f);
            var ball = new Vec3(50.2f, 34f, 1.3f);
            int steps = 0;
            while ((ball - target).Length() > 1e-4f && steps < 1000)
            {
                var next = CarryFollow.Step(ball, target, Vec2.Zero, Dt, Rel);
                Assert.That((next - ball).Length() / Dt, Is.LessThanOrEqualTo(Rel + 1e-3f), $"서브스텝 {steps}");
                ball = next;
                steps++;
            }
            Assert.That(ball.Z, Is.EqualTo(0.11f).Within(1e-4f));
        }

        [TestCase(3f)]
        [TestCase(5f)]
        [TestCase(6f)]
        [TestCase(8f)]
        public void IsAttached_FastStraightCarry_True(float speed)
        {
            // 결정론 리뷰 H1: 빠른 직선 드리블에서도 붙은 공은 붙었다고 본다 (드리블 터치 시작 조건)
            var vel = new Vec2(speed, 0f);
            var body = new Vec2(50f, 34f);
            var ball = new Vec3(body.X + Offset, body.Y, 0.11f);
            for (int i = 0; i < 20; i++)
            {
                body += vel * Dt; // 선수가 먼저 움직인다 (PhysicsStage: k.Step → OnDribble → 소유 공 갱신)
                var glue = body + new Vec2(Offset, 0f);
                Assert.That(CarryFollow.IsAttached(ball, glue, 0.11f, vel, Dt, 0.05f), Is.True, $"서브스텝 {i}");
                ball = CarryFollow.Step(ball, new Vec3(glue.X, glue.Y, 0.11f), vel, Dt, Rel);
            }
        }

        [Test]
        public void IsAttached_HighOrFarBall_False()
        {
            var glue = new Vec2(50.45f, 34f);
            Assert.That(CarryFollow.IsAttached(new Vec3(50.45f, 34f, 1.2f), glue, 0.11f, Vec2.Zero, Dt, 0.05f), Is.False, "가슴 높이");
            Assert.That(CarryFollow.IsAttached(new Vec3(50.45f, 34.5f, 0.11f), glue, 0.11f, Vec2.Zero, Dt, 0.05f), Is.False, "옆 50 cm");
        }

        [Test]
        public void Step_SamePoint_NoNaN()
        {
            var p = new Vec2(10f, 10f);
            var next = CarryFollow.Step(p, p, Vec2.Zero, Dt, Rel);
            Assert.That(next.X, Is.EqualTo(10f));
            Assert.That(next.Y, Is.EqualTo(10f));
        }

        [Test]
        public void Kick_BeforeAttached_LeavesFromActualBall()
        {
            // 붙기 전에 차도 공은 그 순간 실제 위치에서 나간다 (FR-04 끝 문장)
            var p = BallTestKit.Params();
            var target = new Vec2(50.45f, 34f);
            var at = CarryFollow.Step(new Vec2(50.45f, 35.2f), target, Vec2.Zero, Dt, Rel);
            var s = BallState.RollingAt(at, Vec2.Zero, p.Radius);
            var ev = new BallEventBuffer();
            BallCommands.TakeControl(ref s, 3, s.Position, ev);
            var before = s.Position;
            BallCommands.Kick(ref s, new Vec3(12f, 0f, 0f), Vec3.Zero, p, ev);
            Assert.That((s.Position - before).Length(), Is.LessThanOrEqualTo(1e-3f));
        }
    }
}
