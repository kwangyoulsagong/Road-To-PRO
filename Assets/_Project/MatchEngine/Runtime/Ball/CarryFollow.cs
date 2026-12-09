using RoadToPro.Core.Math;

namespace RoadToPro.MatchEngine.Ball
{
    /// <summary>
    /// specs/094 FR-04: 소유 공(운반·드리블·GK 손 보유)의 서브스텝 위치. 공은 운반 선수가 이번 서브스텝에 움직인 만큼 같이 움직이고,
    /// 남은 거리만큼 목표(운반 위치)로 최대 relSpeed × dt씩 다가간다 — 상대 속력이 늘 relSpeed 이하라 받기·탈취·몸 방향 전환 뒤
    /// 공이 발 앞으로 순간 이동하지 않는다. 상태를 쓰지 않는다(공 위치·목표·선수 속도만의 함수).
    /// </summary>
    public static class CarryFollow
    {
        public static Vec2 Step(Vec2 ball, Vec2 target, Vec2 carrierVelocity, float dt, float relSpeed)
        {
            var moved = ball + carrierVelocity * dt;
            var d = target - moved;
            var len = d.Length();
            var max = relSpeed * dt;
            if (len <= max) return target;
            return moved + d * (max / len);
        }

        /// <summary>
        /// 공이 운반 위치에 붙어 있나: 공은 직전 서브스텝 운반 위치 근처에 있고 선수는 이미 이번 서브스텝을 움직였으므로,
        /// 이번 운반 위치에서 선수 이동(속도 × dt)을 뺀 곳과 비교한다(빠른 드리블에서도 붙은 공을 붙었다고 본다, 094 결정론 리뷰 H1). 높이 포함.
        /// </summary>
        public static bool IsAttached(Vec3 ball, Vec2 glueNow, float groundZ, Vec2 carrierVelocity, float dt, float attachDist)
        {
            var prev = glueNow - carrierVelocity * dt;
            var dx = ball.X - prev.X;
            var dy = ball.Y - prev.Y;
            var dz = ball.Z - groundZ;
            return dx * dx + dy * dy + dz * dz <= attachDist * attachDist;
        }

        /// <summary>높이 포함 — 높은 공을 받은 뒤(가슴·허벅지) 공이 바닥 운반 높이로 내려오는 것도 상대 속력 ≤ relSpeed (선수 속도는 수평만).</summary>
        public static Vec3 Step(Vec3 ball, Vec3 target, Vec2 carrierVelocity, float dt, float relSpeed)
        {
            var moved = ball + new Vec3(carrierVelocity.X * dt, carrierVelocity.Y * dt, 0f);
            var d = target - moved;
            var len = d.Length();
            var max = relSpeed * dt;
            if (len <= max) return target;
            return moved + d * (max / len);
        }
    }
}
