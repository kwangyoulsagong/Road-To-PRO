using System.Collections.Generic;
using NUnit.Framework;
using RoadToPro.MatchEngine.Match.Celebration;
using RoadToPro.Presentation.Players.Logic;
using RoadToPro.Presentation.Players.Motion;
using RoadToPro.Tests.EditMode.Presentation.Players.Motion;
using RoadToPro.Verification.Samples.Motion;
using RoadToPro.Tests.EditMode.MatchEngine.Celebration;

namespace RoadToPro.Tests.EditMode.Presentation.Players
{
    /// <summary>
    /// specs/060 AC-08·AC-06(몸): 실경기 세리머니 구간을 실제 리그로 재생해 054·055 기준을 그대로 잰다 —
    /// 루트–기록 오차 p95 ≤ 15 cm·최대 ≤ 30 cm, 발 미끄러짐 p95 ≤ 2 cm, 렌더 프레임당 골반 yaw > 20° 0건, 몸통 겹침 ≤ 3 cm, 팔다리 관통 ≤ 5 cm.
    /// 배우 = 득점자 + 합류자 + 실점 팀 GK·가까운 수비 (장면당 최대 6명).
    /// </summary>
    public sealed class CelebrationMotionRegressionTests
    {
        const int Goals = 6;
        static List<(MotionReport r, float t0, float t1, HashSet<int> who)> _reports;
        static readonly Dictionary<MotionReport, AnimPlan> Plans = new Dictionary<MotionReport, AnimPlan>();

        /// <summary>FR-83: 무릎 지지 구간(무릎 슬라이드·무릎 꿇기, 클립 kneeSupport)은 발 지지 측정에서 뺀다.</summary>
        static bool KneeSupported(AnimPlan plan, int e, float t)
        {
            var tl = plan.Timeline(e);
            for (int i = 0; i < tl.Count; i++)
            {
                var a = tl.Get(i);
                var c = plan.Library.Get(a.Clip);
                if (c.CelKneeFrom < 0) continue;
                if (t >= a.Start + c.CelKneeFrom / 30f && t <= a.End) return true;
            }
            return false;
        }

        /// <summary>세리머니 구간(골 순간 ~ 단계 끝)·배우만의 백분위 (장면 앞쪽 실경기 플레이는 054·055 테스트 몫).</summary>
        static float Stat((MotionReport r, float t0, float t1, HashSet<int> who) x, string metric, float pct)
        {
            if (!x.r.Metrics.TryGetValue(metric, out var list)) return 0f;
            var v = new List<float>();
            Plans.TryGetValue(x.r, out var plan);
            foreach (var m in list)
            {
                if (m.Time < x.t0 || m.Time > x.t1 || !x.who.Contains(m.Entity)) continue;
                if (metric == "slide" && plan != null && KneeSupported(plan, m.Entity, m.Time)) continue;
                v.Add(m.Value);
            }
            if (v.Count == 0) return 0f;
            v.Sort();
            int i = (int)System.Math.Ceiling(pct / 100f * v.Count) - 1;
            return v[System.Math.Max(0, System.Math.Min(v.Count - 1, i))];
        }

        static List<(MotionReport r, float t0, float t1, HashSet<int> who)> Reports()
        {
            if (_reports != null) return _reports;
            var list = new List<(MotionReport, float, float, HashSet<int>)>();
            var scenes = CelebrationMotionTests.Scenes();
            for (int i = 0; i < scenes.Count && list.Count < Goals; i++)
            {
                var s = scenes[i];
                var actors = new List<int>();
                foreach (var q in s.Data.Celebrations)
                {
                    bool want = q.Role == CelebrationRole.Scorer || q.Role == CelebrationRole.Joiner || q.Role == CelebrationRole.ConcedingKeeper || q.Role == CelebrationRole.ConcedingNear;
                    if (want && actors.Count < 6 && !actors.Contains(q.Entity)) actors.Add(q.Entity);
                }
                if (actors.Count == 0) continue;
                var m = new MotionScene { Id = $"060-live-{s.Goal.Seed}-{s.Goal.Tick}", Data = s.Data, Actors = actors.ToArray() };
                // 판정 창 = 세리머니 반응 시작(골 + 0.6 s) ~ 단계 끝. 그 전(슈팅·충돌 장면)은 054·058 실경기 테스트 몫
                float t0 = s.Goal.T0 + CelebrationCatalogTests.Default().ReactMax * s.Goal.Stage / CelebrationCatalogTests.Default().StageBase, t1 = s.Goal.T0 + s.Goal.Stage;
                var rep = MotionRun.Measure(m, 1.5f, 60f);
                Plans[rep] = s.Plan;
                list.Add((rep, t0, t1, new HashSet<int>(actors)));
            }
            return _reports = list;
        }

        static string Sum((MotionReport r, float t0, float t1, HashSet<int> who) x) =>
            $"{x.r.Scene} 세리머니 [{x.t0:F1}, {x.t1:F1}] rootError p95 {Stat(x, "rootError", 95):F3} max {Stat(x, "rootError", 100):F3} slide p95 {Stat(x, "slide", 95):F3} " +
            $"yawDelta max {Stat(x, "yawDelta", 100):F1} torso max {Stat(x, "torsoOverlap", 100):F3} limb max {Stat(x, "limbPenetration", 100):F3}" + PerEntity(x);

        static string PerEntity((MotionReport r, float t0, float t1, HashSet<int> who) x)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var k in new[] { "slide", "torsoOverlap", "limbPenetration" })
            {
                if (!x.r.Metrics.TryGetValue(k, out var list)) continue;
                var worst = new Dictionary<int, (float v, float t)>();
                foreach (var m in list)
                    if (m.Time >= x.t0 && m.Time <= x.t1 && x.who.Contains(m.Entity) && (!worst.TryGetValue(m.Entity, out var w) || m.Value > w.v)) worst[m.Entity] = (m.Value, m.Time);
                foreach (var kv in worst) if (kv.Value.v > 0.02f) sb.Append($"\n  {k} e{kv.Key} max {kv.Value.v:F3} t {kv.Value.t - x.t0:F2}");
            }
            return sb.ToString();
        }

        [Test]
        public void RootError_WithinBudget()
        {
            foreach (var r in Reports())
            {
                Assert.That(Stat(r, "rootError", 95), Is.LessThanOrEqualTo(0.15f), Sum(r));
                Assert.That(Stat(r, "rootError", 100), Is.LessThanOrEqualTo(0.30f), Sum(r));
            }
        }

        /// <summary>AC-08: 세리머니 구간 전체(6장면 세리머니 구간·배우 샘플을 모아서) 발 지지 미끄러짐 p95 ≤ 2 cm. 장면별 값은 메시지로.</summary>
        [Test]
        public void FootSlide_P95_Le2cm()
        {
            var all = new List<float>();
            var sb = new System.Text.StringBuilder();
            foreach (var r in Reports())
            {
                all.AddRange(Values(r, "slide"));
                sb.Append(Sum(r)).Append('\n');
            }
            all.Sort();
            float p95 = all.Count == 0 ? 0f : all[System.Math.Max(0, (int)System.Math.Ceiling(0.95 * all.Count) - 1)];
            // 비교 기준: 같은 장면·배우의 골 직전 일반 플레이 (골 − 4.5 s ~ 골 − 0.5 s)
            var pre = new List<float>();
            foreach (var r in Reports())
            {
                float g = r.t0 - CelebrationCatalogTests.Default().ReactMax;
                pre.AddRange(Values((r.r, g - 4.5f, g - 0.5f, r.who), "slide"));
            }
            pre.Sort();
            float p95Pre = pre.Count == 0 ? 0f : pre[System.Math.Max(0, (int)System.Math.Ceiling(0.95 * pre.Count) - 1)];
            Assert.That(p95, Is.LessThanOrEqualTo(0.02f), $"전체 p95 {p95:F4} (샘플 {all.Count}), 골 직전 일반 플레이 p95 {p95Pre:F4} (샘플 {pre.Count})\n" + sb);
        }

        static List<float> Values((MotionReport r, float t0, float t1, HashSet<int> who) x, string metric)
        {
            var v = new List<float>();
            if (!x.r.Metrics.TryGetValue(metric, out var list)) return v;
            Plans.TryGetValue(x.r, out var plan);
            foreach (var m in list)
            {
                if (m.Time < x.t0 || m.Time > x.t1 || !x.who.Contains(m.Entity)) continue;
                if (metric == "slide" && plan != null && KneeSupported(plan, m.Entity, m.Time)) continue;
                v.Add(m.Value);
            }
            return v;
        }

        [Test]
        public void PelvisYaw_NoJumpOver20Deg()
        {
            foreach (var r in Reports())
                Assert.That(Stat(r, "yawDelta", 100), Is.LessThanOrEqualTo(20f + 1e-3f), Sum(r)); // 054 FR-25: 상한 20°에서 자른다(= 20 허용)
        }

        [Test]
        public void TorsoOverlap_Le3cm_LimbPenetration_Le5cm()
        {
            // 장면 하나에서 멈추지 않고 넘는 장면을 전부 모아 보여 준다
            var bad = new System.Text.StringBuilder();
            foreach (var r in Reports())
                if (Stat(r, "torsoOverlap", 100) > 0.03f || Stat(r, "limbPenetration", 100) > 0.05f) bad.Append(Sum(r)).Append('\n');
            Assert.That(bad.Length, Is.Zero, bad.ToString());
        }
    }
}
