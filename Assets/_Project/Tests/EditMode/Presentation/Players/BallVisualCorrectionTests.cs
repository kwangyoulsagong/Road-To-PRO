using System.Collections.Generic;
using NUnit.Framework;
using RoadToPro.Core.Math;
using RoadToPro.Core.Pitch;
using RoadToPro.MatchEngine.Match.Events;
using RoadToPro.MatchEngine.Match.Replay;
using RoadToPro.Presentation.Highlight.Logic;
using RoadToPro.Presentation.Players.Logic;
using RoadToPro.Presentation.Players.Logic.Motion;

namespace RoadToPro.Tests.EditMode.Presentation.Players
{
    /// <summary>
    /// specs/082 FR-02·05 · AC-04: 화면 공 보정은 접촉 직전에만 들어가고 접촉 프레임에서는 0(화면 공 = 시뮬 공, 043 접촉 정확도).
    /// 그래서 082 실경기 진단의 접촉 프레임 거리(DistanceAtContact)는 시뮬 공 거리(DistanceRaw)와 같아야 하고, FR-02는 그 값으로 판정한다.
    /// (플랜의 "접촉 프레임까지 연속 보정"은 043 ContactAccuracyTests 기준 ±5 cm와 충돌해 취소 — tasks T07 결과 줄)
    /// </summary>
    public class BallVisualCorrectionTests
    {
        const float C = 5f;
        static readonly Vec3 R = new Vec3(0f, 0.1f, 0f);

        static BallPullTrack Track(params (float t, Vec3 p)[] nodes) => new BallPullTrack(nodes);

        /// <summary>092 FR-08 (054 FR-35 개정): 접촉 순간에도 보정 유지 — 접촉 1 ms 전·순간·1 ms 뒤가 모두 보정값 근처(되돌림 ≤ 1 cm).</summary>
        [Test]
        public void AtContact_KeepsPull()
        {
            var tr = Track((C, R));
            Assert.AreEqual(0f, (tr.Offset(C) - R).Length(), 1e-5f, "접촉 순간 = 보정");
            Assert.Greater(tr.Offset(C - 0.01f).Y, 0.09f, "접촉 직전에는 거의 최대");
            Assert.AreEqual(Vec3.Zero, tr.Offset(C - BallVisualCorrection.BallPullTime), "끌기 창 시작");
            Assert.AreEqual(Vec3.Zero, tr.Offset(C + BallVisualCorrection.BallReleaseTime), "풀린 뒤 = 시뮬 공");
        }

        /// <summary>092 AC-06: 보정 15 cm 접촉 — 접촉 순간 되돌림(1 ms 이동) ≤ 1 cm, 접촉 + 풀림 시간 뒤 0, 그 사이 속도 연속(1 ms 이동 ≤ 1 cm).</summary>
        [Test]
        public void PullTrack_NoSnapAtContact()
        {
            var p = new Vec3(0.15f, 0f, 0f);
            var tr = Track((C, p));
            for (float t = C - 0.2f; t <= C + 0.2f; t += 0.001f)
                Assert.LessOrEqual((tr.Offset(t + 0.001f) - tr.Offset(t)).Length(), 0.01f, $"t {t - C:+0.000;-0.000}");
            Assert.AreEqual(0f, tr.Offset(C + BallVisualCorrection.BallReleaseTime + 0.001f).Length(), 1e-6f);
        }

        /// <summary>092 FR-09: 연속 접촉(10 ms·100 ms 간격, 서로 다른 보정)은 0으로 돌아가지 않고 앞 보정 → 다음 보정으로 잇는다. 마디 값 = 각 보정.</summary>
        [Test]
        public void PullTrack_BackToBack_Bridges()
        {
            var a = new Vec3(0.10f, 0f, 0f);
            var b = new Vec3(0.12f, 0f, 0f);
            foreach (var gap in new[] { 0.01f, 0.1f })
            {
                var tr = Track((C, a), (C + gap, b));
                Assert.AreEqual(0f, (tr.Offset(C) - a).Length(), 1e-5f, $"간격 {gap}: 앞 마디");
                Assert.AreEqual(0f, (tr.Offset(C + gap) - b).Length(), 1e-5f, $"간격 {gap}: 다음 마디");
                for (float t = C; t <= C + gap; t += 0.001f)
                    Assert.GreaterOrEqual(tr.Offset(t).X, 0.0999f, $"간격 {gap}: 0으로 돌아가지 않음 t {t - C:0.000}");
            }
        }

        /// <summary>092 FR-09: 간격이 끌기 창 + 풀림 시간보다 길면 사이에서 0(시뮬 공)으로 돌아간다.</summary>
        [Test]
        public void PullTrack_FarApart_ReleasesToZero()
        {
            var tr = Track((C, R), (C + 1f, R));
            Assert.AreEqual(Vec3.Zero, tr.Offset(C + 0.5f));
            Assert.AreEqual(Vec3.Zero, tr.Offset(C + BallVisualCorrection.BallReleaseTime));
            Assert.Greater(tr.Offset(C + 0.05f).Y, 0f, "풀리는 중");
        }

        /// <summary>보정이 없는 접촉 마디(0)는 그 접촉 순간 화면 공 = 접촉 키(082 T07b: 다음 터치 보정이 앞 접촉 프레임을 끌지 않음).</summary>
        [Test]
        public void WindowStartsAfterPreviousContact()
        {
            const float prev = C - 0.05f;
            var tr = Track((prev, Vec3.Zero), (C, R));
            Assert.AreEqual(Vec3.Zero, tr.Offset(prev), "앞 접촉 프레임");
            Assert.Greater(tr.Offset(C - 0.01f).Y, 0.05f, "접촉 직전에는 들어간다");
        }

        [Test]
        public void ClampedTo15cm()
        {
            var big = Track((C, new Vec3(0, 0.5f, 0))).Offset(C);
            Assert.LessOrEqual(big.Length(), BallVisualCorrection.BallPullMax + 1e-5f);
            Assert.Greater(big.Length(), BallVisualCorrection.BallPullMax * 0.99f);
        }

        /// <summary>같은 시각 마디 여럿(두 선수 같은 접촉)은 합한다 — 지금 접촉마다 보정을 더하던 것과 같다.</summary>
        [Test]
        public void PullTrack_SameTime_Sums()
        {
            var tr = Track((C, new Vec3(0.05f, 0, 0)), (C, new Vec3(0, 0.05f, 0)));
            Assert.AreEqual(0f, (tr.Offset(C) - new Vec3(0.05f, 0.05f, 0)).Length(), 1e-5f);
        }

        /// <summary>082 T07b: 접촉 시각이 30 Hz 프레임 경계와 같아도(긴 경기 시각의 float 오차) 접촉 키 = 이벤트 공 위치.</summary>
        [Test]
        public void ContactKeys_EventOnFrameBoundary_ReturnsEventBall()
        {
            for (int k = 0; k < 600; k++)
            {
                var d = new HighlightData(300f + k * 0.1f, 61);
                for (int f = 0; f < d.Frames; f++) d.Ball[f] = new Vec3(0f, 2f - f * 0.05f, 0f);
                float t = (float)(d.StartTime + 42 / 30.0); // ClipConverter처럼 double → float
                var ev = new Vec3(0.1f, 1.7f, 0.2f);
                d.Events.Add(new AnimEvent(t, 1, RoadToPro.MatchEngine.Match.Events.SimEventKind.Clearance, 0, -1,
                    RoadToPro.MatchEngine.Match.Events.BodyPart.Head, ActionOutcome.Success, ev, Vec3.Zero, AnimEvent.FromSim));
                var keys = new ContactKeys(d);
                Assert.AreEqual(0f, (keys.Ball(t) - ev).Length(), 1e-5f, $"start {d.StartTime}");
            }
        }

        // ───── 092 AC-01·04: 접촉 직전 화면 공 따라잡기 (서브스텝 끝 공 이벤트) ─────

        /// <summary>092 FR-01 [제안]: 접촉 직전 화면 공 순간 속력 ≤ 들어오는 공 속력 × 1.5 또는 차 ≤ 2 m/s.</summary>
        internal const float KJump = 1.5f, VFloor = 2f;
        const float V = 27f, X0 = 10f, Y0 = 34f, H = 1f;

        /// <summary>
        /// 100 Hz 시뮬처럼 만든 합성 클립: 공은 x = X0 + V·(t − kickAt) (kickAt 전엔 정지), 받은 서브스텝 끝부터 정지.
        /// 30 Hz 프레임은 그 궤적의 같은 시각 값(기록기의 서브스텝 보간과 같음). 받기 이벤트 공 = 받은 서브스텝 끝 공(092 T01 실측).
        /// </summary>
        static HighlightData Synthetic(long recvSub, long kickSub = -1)
        {
            float kickAt = kickSub >= 0 ? kickSub * 0.01f : -10f, stopAt = (recvSub + 1) * 0.01f;
            float X(float t) => t <= kickAt ? X0 + V * 0f : X0 + V * ((t < stopAt ? t : stopAt) - (kickSub >= 0 ? kickAt : 0f));
            var frames = new ReplayFrame[61];
            for (int k = 0; k < frames.Length; k++)
            {
                var f = new ReplayFrame { Index = k };
                for (int i = 0; i < f.PlayerIds.Length; i++) f.PlayerIds[i] = i + 1;
                int o = ReplayFrame.BallEntity * ReplayFrame.Stride;
                f.Values[o] = X(k / 30f); f.Values[o + 1] = Y0; f.Values[o + 2] = H;
                frames[k] = f;
            }
            var pitch = PitchSpec.Default;
            SimEvent Ev(long seq, SimEventKind kind, BodyPart part, long sub, float x) => new SimEvent
            {
                Seq = seq, Tick = sub / 10, Substep = (sbyte)(sub % 10), Kind = kind, PlayerId = 1, OtherId = -1, Part = part,
                X = x / pitch.LengthM, Y = Y0 / pitch.WidthM, Z = H,
            };
            var evs = new List<SimEvent>();
            if (kickSub >= 0) evs.Add(Ev(1, SimEventKind.Pass, BodyPart.RightFoot, kickSub, X(kickAt)));   // 킥 = 서브스텝 시작 공
            evs.Add(Ev(2, SimEventKind.Interception, BodyPart.RightFoot, recvSub, X(stopAt)));              // 받기 = 서브스텝 끝 공
            return ClipConverter.ToHighlight(new ReplayClip(0, 21, frames, evs.ToArray()), pitch);
        }

        /// <summary>접촉 키 직전 한 기록 프레임 구간(≤ 33 ms)부터 접촉 순간까지 화면 공 순간 속력 최대 (1 ms 표본, 092 FR-01 개정 — 접촉 순간·앞 접촉 순간 포함).</summary>
        internal static float MaxSpeedThrough(System.Func<float, Vec3> ball, float contactAt)
        {
            float best = 0f;
            const float dt = 0.001f;
            for (float t = contactAt - 1f / 30f; t + dt <= contactAt + 1e-6f; t += dt)
                best = System.Math.Max(best, (ball(t + dt) - ball(t)).Length() / dt);
            return best;
        }

        /// <summary>접촉 순간 화면 공 되돌림 (m): 접촉 1 ms 전 → 접촉 순간 이동에서 시뮬 공 1 ms 이동을 뺀 값 (054 FR-35 보정 해제, 기록용).</summary>
        internal static float ContactSnap(System.Func<float, Vec3> ball, float contactAt, float simSpeed) =>
            System.Math.Max(0f, (ball(contactAt) - ball(contactAt - 0.001f)).Length() - simSpeed * 0.001f);

        internal static bool Jumps(float screen, float sim) => screen > sim * KJump && screen - sim > VFloor;

        static AnimEvent Receive(HighlightData d)
        {
            foreach (var e in d.Events) if (e.Kind == SimEventKind.Interception) return e;
            throw new System.InvalidOperationException("받기 이벤트 없음");
        }

        /// <summary>092 AC-01: 27 m/s 공을 프레임 사이 서브스텝(끝)에서 받아도 접촉 직전 화면 공이 따라잡지 않고, 접촉 순간 = 이벤트 공.</summary>
        [Test]
        public void FastSubstepContact_NoCatchUp()
        {
            for (long s = 100; s <= 103; s++)
            {
                var d = Synthetic(s);
                var keys = new ContactKeys(d);
                var ev = Receive(d);
                float v = MaxSpeedThrough(keys.Ball, ev.Time);
                Assert.IsFalse(Jumps(v, V), $"서브스텝 {s}: 화면 공 {v:0.0} m/s vs 시뮬 {V}");
                Assert.AreEqual(0f, (keys.Ball(ev.Time) - ev.BallPos).Length(), 1e-3f, $"서브스텝 {s}: 접촉 순간");
                Assert.AreEqual((s + 1) * 0.01f, ev.Time, 1e-4f, $"서브스텝 {s}: 접촉 시각 = 서브스텝 끝");
            }
        }

        /// <summary>092 AC-01: 받은 서브스텝 끝이 30 Hz 프레임 경계(1.00 s = 프레임 30)와 같아도 따라잡기 없음.</summary>
        [Test]
        public void FrameBoundaryContact_NoCatchUp()
        {
            var d = Synthetic(99);
            var keys = new ContactKeys(d);
            var ev = Receive(d);
            float v = MaxSpeedThrough(keys.Ball, ev.Time);
            Assert.IsFalse(Jumps(v, V), $"화면 공 {v:0.0} m/s");
            Assert.AreEqual(0f, (keys.Ball(ev.Time) - ev.BallPos).Length(), 1e-3f);
        }

        /// <summary>092 AC-01 · FR-04: 한 프레임 안 킥(시작 공) → 받기(끝 공) 연속 접촉 — 두 키 모두 이벤트 공, 받기 직전 따라잡기 없음, 킥 시각 그대로.</summary>
        [Test]
        public void BackToBackContacts_NoCatchUp()
        {
            var d = Synthetic(102, kickSub: 100);
            var keys = new ContactKeys(d);
            AnimEvent kick = default;
            foreach (var e in d.Events) if (e.Kind == SimEventKind.Pass) kick = e;
            var recv = Receive(d);
            Assert.AreEqual(1.00f, kick.Time, 1e-4f, "킥 = 서브스텝 시작");
            Assert.AreEqual(0f, (keys.Ball(kick.Time) - kick.BallPos).Length(), 1e-3f);
            Assert.AreEqual(0f, (keys.Ball(recv.Time) - recv.BallPos).Length(), 1e-3f);
            float v = 0f;
            for (float t = kick.Time; t + 0.001f <= recv.Time + 1e-6f; t += 0.001f)
                v = System.Math.Max(v, (keys.Ball(t + 0.001f) - keys.Ball(t)).Length() / 0.001f);
            Assert.IsFalse(Jumps(v, V), $"킥 → 받기 사이 화면 공 {v:0.0} m/s");
        }

        /// <summary>
        /// 092 AC-04: 화면 공은 재생 시각만의 함수 — 렌더 fps(30·60·144) × 배속(0.5·1·1.5·2·3) 격자로 접촉 앞 0.1 s를 훑어도
        /// 같은 시각 값이 따로 만든 키와 ≤ 1 mm이고, 렌더 프레임 사이 공 이동(시뮬 시각 기준 속력)이 튀지 않는다.
        /// </summary>
        [Test]
        public void BallVisual_IndependentOfFpsAndRate()
        {
            var d = Synthetic(101);
            var keys = new ContactKeys(d);
            var fresh = new ContactKeys(Synthetic(101));
            var ev = Receive(d);
            foreach (var fps in new[] { 30, 60, 144 })
                foreach (var rate in new[] { 0.5f, 1f, 1.5f, 2f, 3f })
                {
                    double step = rate / (double)fps, from = ev.Time - 0.1d;
                    var prev = keys.Ball((float)from);
                    for (int n = 1; from + n * step <= ev.Time + 1e-6; n++)
                    {
                        float t = (float)(from + n * step);
                        var b = keys.Ball(t);
                        Assert.AreEqual(0f, (b - fresh.Ball(t)).Length(), 1e-3f, $"fps {fps} 배속 {rate} t {t}");
                        float v = (b - prev).Length() / (float)step;
                        Assert.IsFalse(Jumps(v, V), $"fps {fps} 배속 {rate}: 렌더 프레임 사이 {v:0.0} m/s");
                        prev = b;
                    }
                }
        }
    }
}
