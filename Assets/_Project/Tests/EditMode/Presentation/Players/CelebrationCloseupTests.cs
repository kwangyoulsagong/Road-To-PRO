using System;
using NUnit.Framework;
using RoadToPro.MatchEngine.Match.Celebration;
using RoadToPro.Presentation.Players.Logic;

namespace RoadToPro.Tests.EditMode.Presentation.Players
{
    /// <summary>specs/060 FR-84: 세리머니 구간 클로즈업 고해상도 머리는 동시에 최대 2명, 득점자 → 첫 합류자 우선.</summary>
    public sealed class CelebrationCloseupTests
    {
        [Test]
        public void Selector_PriorityFirst_EvenIfSmaller()
        {
            Span<float> r = stackalloc float[] { 0.6f, 0.5f, 0.32f, 0.31f };
            Span<bool> cur = stackalloc bool[4];
            Span<bool> next = stackalloc bool[4];
            int on = CloseupSelector.Select(r, cur, next, 3, 2);
            Assert.That(on, Is.EqualTo(2));
            Assert.That(next[3] && next[2] && !next[0] && !next[1], Is.True, "우선 선수 둘이 큰 선수보다 먼저");
        }

        [Test]
        public void Selector_PriorityBelowThreshold_Ignored_NoPriority_SameAsBefore()
        {
            Span<float> r = stackalloc float[] { 0.6f, 0.5f, 0.1f };
            Span<bool> cur = stackalloc bool[3];
            Span<bool> a = stackalloc bool[3];
            Span<bool> b = stackalloc bool[3];
            CloseupSelector.Select(r, cur, a, 2, -1);
            Assert.That(a[0] && a[1] && !a[2], Is.True, "문턱 아래 우선 선수는 고르지 않는다");
            CloseupSelector.Select(r, cur, b);
            for (int i = 0; i < 3; i++) Assert.That(a[i], Is.EqualTo(b[i]));
        }

        [Test]
        public void Policy_TopTierWithPriority_CloseupsToPriority_MaxTwo()
        {
            Span<float> r = stackalloc float[] { 0.7f, 0.6f, 0.4f, 0.35f };
            Span<int> top = stackalloc int[] { 0, 1, 2 };
            Span<bool> cc = stackalloc bool[4], cp = stackalloc bool[4], nc = stackalloc bool[4], np = stackalloc bool[4];
            QualityTierPolicy.Select(r, top, cc, cp, nc, np, 3, 2);
            int heads = 0;
            for (int i = 0; i < 4; i++) if (nc[i]) heads++;
            Assert.That(heads, Is.EqualTo(2), "클로즈업 머리 최대 2명 (056 FR-61)");
            Assert.That(nc[3] && nc[2], Is.True, "득점자·첫 합류자");
        }

        /// <summary>실경기 세리머니: 단계 안 시각에 우선 = 득점자·첫 합류자, 단계 밖이면 없음.</summary>
        [Test]
        public void Plan_CelebrationFocus_ScorerThenFirstJoiner()
        {
            int checkedN = 0;
            foreach (var s in CelebrationMotionTests.Scenes())
            {
                int scorer = -1, first = -1;
                float g = 0f, end = 0f;
                foreach (var q in s.Data.Celebrations)
                {
                    if (q.Role == CelebrationRole.Scorer) { scorer = q.Entity; g = q.GoalTime; end = q.StageEnd; }
                    if (q.Role == CelebrationRole.Joiner && q.Order == 0) first = q.Entity;
                }
                if (scorer < 0) continue;
                s.Plan.CelebrationFocus((g + end) * 0.5f, out var a, out var b);
                Assert.That(a, Is.EqualTo(scorer));
                Assert.That(b, Is.EqualTo(first));
                s.Plan.CelebrationFocus(g - 1f, out a, out b);
                Assert.That(a, Is.EqualTo(-1));
                checkedN++;
            }
            Assert.That(checkedN, Is.GreaterThan(0));
        }
    }
}
