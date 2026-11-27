using NUnit.Framework;
using RoadToPro.Core.Logging;
using RoadToPro.Core.Pitch;
using RoadToPro.Presentation.Highlight.Logic;
using RoadToPro.Presentation.Players.Logic;
using RoadToPro.Tests.EditMode.MatchEngine.Celebration;
using RoadToPro.Verification.Samples.Highlight;

namespace RoadToPro.Tests.EditMode.Presentation.Players
{
    /// <summary>specs/060 AC-11 장면 준비: 합성 장면 12개 각각 정점 시각에 득점자 포즈가 그 마무리 동작이다.</summary>
    public sealed class CelebrationSetSceneTests
    {
        [Test]
        public void EachScene_ApexPose_IsThatAction()
        {
            var cat = CelebrationCatalogTests.Default();
            var scenes = CelebrationSetScenes.Scenes(cat);
            var ex = CelebrationSetScenes.Extractor(cat);
            var sb = new System.Text.StringBuilder();
            for (int k = 0; k < scenes.Length; k++)
            {
                var sc = scenes[k];
                var clip = ex((long)System.Math.Floor(sc.Start * 10d), (long)System.Math.Ceiling(sc.End * 10d) + 1);
                var d = ClipConverter.ToHighlight(clip, PitchSpec.Default);
                d.CelebrationCatalog = cat;
                Assert.That(d.Celebrations.Count, Is.EqualTo(1), $"장면 {k} 지시");
                var plan = AnimPlan.Build(AnimTestKit.Lib, AnimTestKit.Map, d, NullLogger.Instance);
                var p = default(PoseSample);
                float t = (float)CelebrationSetScenes.GoalTime(k) + CelebrationSetScenes.ApexAfter;
                plan.Evaluate(CelebrationSetScenes.Scorer, t, ref p);
                string want = cat.Actions[k].Clip;
                float w = 0f;
                for (int i = 0; i < p.Count; i++) if (AnimTestKit.Lib.Get(p.Clip(i)).Id == want) w += p.Weight(i);
                sb.Append($"{k} {want} w {w:F2} |");
                for (int i = 0; i < p.Count; i++) sb.Append($" {AnimTestKit.Lib.Get(p.Clip(i)).Id}x{p.Weight(i):F2}");
                sb.AppendLine();
                Assert.That(w, Is.GreaterThan(0.9f), sb.ToString());
            }
        }
    }
}
