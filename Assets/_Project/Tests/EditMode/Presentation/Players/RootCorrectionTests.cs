using System;
using NUnit.Framework;
using RoadToPro.Core.Logging;
using RoadToPro.Core.Math;
using RoadToPro.MatchEngine.Match.Events;
using RoadToPro.Presentation.Players.Logic;

namespace RoadToPro.Tests.EditMode.Presentation.Players
{
    /// <summary>화면 루트·공 보정 (specs/043 FR-44·46, AC-10).</summary>
    public class RootCorrectionTests
    {
        [Test]
        public void Ramp_Shape()
        {
            var a = new ActionChoice(0, 2f, 1f, 2.4f, 2.8f, 1f, new Vec3(0.2f, 0, 0), false);
            float a0 = 2f - ActionClipSelector.ApproachWindow;
            Assert.AreEqual(0f, RootCorrection.Ramp(a, a0 - 0.01f));
            Assert.AreEqual(1f, RootCorrection.Ramp(a, 2.4f), 1e-5f);
            Assert.AreEqual(0f, RootCorrection.Ramp(a, 2.8f + RootCorrection.Release + 0.01f));
            float prev = 0f;
            for (float t = a0; t <= 2.4f; t += 0.01f)
            {
                float r = RootCorrection.Ramp(a, t);
                Assert.GreaterOrEqual(r, prev - 1e-6f, "들어올 때 단조 증가");
                prev = r;
            }
        }

        /// <summary>086 T07b: 다음 접촉(until)이 있으면 앞 액션 보정은 그 시각에 0 — 접촉 뒤 단조 감소, until 전에는 기존보다 빨리 빠진다.</summary>
        [Test]
        public void Ramp_EndsBeforeNextContact()
        {
            var a = new ActionChoice(0, 2f, 1f, 2.4f, 2.8f, 1f, new Vec3(0.2f, 0, 0), false);
            const float next = 2.56f;
            Assert.AreEqual(1f, RootCorrection.Ramp(a, 2.4f, float.NegativeInfinity, next), 1e-5f);
            Assert.AreEqual(0f, RootCorrection.Ramp(a, next, float.NegativeInfinity, next));
            Assert.Greater(RootCorrection.Ramp(a, next), 0f, "until 없으면 꼬리가 남는다 (기존)");
            float prev = 1f;
            for (float t = 2.4f; t <= next; t += 0.01f)
            {
                float r = RootCorrection.Ramp(a, t, float.NegativeInfinity, next);
                Assert.LessOrEqual(r, prev + 1e-6f, "빠질 때 단조 감소");
                prev = r;
            }
            Assert.AreEqual(RootCorrection.Ramp(a, 2.6f), RootCorrection.Ramp(a, 2.6f, float.NegativeInfinity, 2.3f), 1e-6f, "접촉 전 until은 무시");
        }

        [Test]
        public void Clamp_Max03()
        {
            Assert.That(RootCorrection.Clamp(new Vec3(1, 0, 1)).Length(), Is.EqualTo(0.3f).Within(1e-5f));
            Assert.AreEqual(new Vec3(0.1f, 0, 0), RootCorrection.Clamp(new Vec3(0.1f, 0, 0)));
        }

        [Test]
        public void SyntheticHighlight_NoFrameOver03m()
        {
            var lib = AnimTestKit.Lib;
            var kinds = new[] { SimEventKind.Pass, SimEventKind.Shot, SimEventKind.Cross };
            var s = new PoseSample();
            for (int i = 0; i < 30; i++)
            {
                var d = SyntheticScenes.Kick(100 + i, kinds[i % 3], out _);
                var plan = AnimPlan.Build(lib, AnimTestKit.Map, d, NullLogger.Instance);
                for (int e = 0; e < HighlightData.Entities; e++)
                {
                    Vec3 prev = default;
                    for (int k = 0; k <= (int)(SyntheticScenes.Length * 60); k++)
                    {
                        float t = SyntheticScenes.Start + k / 60f;
                        plan.Evaluate(e, t, ref s);
                        float err = (s.Root - d.Pos(e, t)).Length();
                        Assert.That(err, Is.LessThanOrEqualTo(RootCorrection.MaxOffset + 1e-4f), $"장면 {i} 엔티티 {e} t {t}");
                        if (k > 0) Assert.That((s.RootOffset - prev).Length(), Is.LessThanOrEqualTo(0.03f), "보정은 프레임마다 조금씩(순간 이동 없음)");
                        prev = s.RootOffset;
                    }
                }
            }
        }

        /// <summary>092 FR-08·10 (054 FR-35·AC-06 개정): 보정은 접촉 순간 풀리지 않고(되돌림 ≤ 1 cm) 접촉 + 풀림 시간 뒤부터 화면 공 = 시뮬 공.</summary>
        [Test]
        public void BallVisual_EqualsSim_AfterRelease_NoSnapAtContact()
        {
            var d = SyntheticScenes.Kick(7, SimEventKind.Shot, out var contact);
            var plan = AnimPlan.Build(AnimTestKit.Lib, AnimTestKit.Map, d, NullLogger.Instance);
            for (float t = contact + BallVisualCorrection.BallReleaseTime; t < d.EndTime; t += 1f / 60f)
                Assert.That((plan.BallVisual(t) - plan.BallKeyed(t)).Length(), Is.LessThanOrEqualTo(1e-5f));
            float snap = (plan.BallVisual(contact) - plan.BallVisual(contact - 1e-3f)).Length() - (plan.BallKeyed(contact) - plan.BallKeyed(contact - 1e-3f)).Length();
            Assert.That(snap, Is.LessThanOrEqualTo(0.01f), "접촉 순간 되돌림");
            var off = new BallPullTrack(new[] { (1f, new Vec3(0.5f, 0, 0)) }).Offset(0.99f);
            Assert.That(off.Length(), Is.LessThanOrEqualTo(BallVisualCorrection.BallPullMax + 1e-6f));
        }
    }
}
