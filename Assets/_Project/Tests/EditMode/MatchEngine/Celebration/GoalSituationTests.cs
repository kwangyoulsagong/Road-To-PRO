using NUnit.Framework;
using RoadToPro.Core.Random;
using RoadToPro.MatchEngine.Match.Celebration;
using RoadToPro.MatchEngine.UtilityAI;

namespace RoadToPro.Tests.EditMode.MatchEngine.Celebration
{
    /// <summary>specs/060 AC-01: 상황 매트릭스 → 강도 (FR-20), 우선순위 겹침, 빅매치 +1 (FR-21), 어시스트 없는 골.</summary>
    public sealed class GoalSituationTests
    {
        static CelebrationCatalog C => CelebrationCatalogTests.Default();

        static GoalFacts F(int after, int against, int minute = 30, bool own = false, bool former = false, bool trailed = false, bool important = false, bool assist = true) =>
            new GoalFacts { ScoringAfter = after, ConcedingAfter = against, Minute = minute, OwnGoal = own, FormerClub = former, TrailedEarlier = trailed, ImportantMatch = important, HasAssist = assist };

        [TestCase(1, 0, 30, true, false, GoalSituationKind.OwnGoal, CelebrationIntensity.Restrained)]
        [TestCase(1, 0, 30, false, true, GoalSituationKind.FormerClub, CelebrationIntensity.Humble)]
        [TestCase(5, 0, 60, false, false, GoalSituationKind.BigLeadExtra, CelebrationIntensity.Restrained)]
        [TestCase(1, 3, 60, false, false, GoalSituationKind.BigDeficitConsolation, CelebrationIntensity.Restrained)]
        [TestCase(1, 1, 85, false, false, GoalSituationKind.LateLeveler, CelebrationIntensity.Explosive)]
        [TestCase(2, 1, 80, false, false, GoalSituationKind.LateLeveler, CelebrationIntensity.Explosive)]
        public void Classify_FixedSituations_MatchFR20(int after, int against, int minute, bool own, bool former, GoalSituationKind kind, CelebrationIntensity intensity)
        {
            var f = F(after, against, minute, own, former);
            Assert.That(GoalSituation.Classify(f, C), Is.EqualTo(kind));
            Assert.That(GoalSituation.Intensity(kind, f, CelebrationPersona.None, C, new SeedRng(1)), Is.EqualTo(intensity));
        }

        [Test]
        public void Classify_EarlyLeveler_ExplosiveOrNormal()
        {
            var f = F(1, 1, 30);
            Assert.That(GoalSituation.Classify(f, C), Is.EqualTo(GoalSituationKind.Leveler));
            var rng = new SeedRng(7);
            int explosive = 0, normal = 0;
            for (int i = 0; i < 2000; i++)
            {
                var it = GoalSituation.Intensity(GoalSituationKind.Leveler, f, CelebrationPersona.None, C, rng);
                if (it == CelebrationIntensity.Explosive) explosive++;
                else if (it == CelebrationIntensity.Normal) normal++;
                else Assert.Fail("동점골은 폭발·보통만: " + it);
            }
            Assert.That(explosive, Is.InRange(900, 1100), "levelerExplosiveShare 0.5");
            Assert.That(normal, Is.EqualTo(2000 - explosive));
        }

        [Test]
        public void Classify_ComebackLead_IsLeveler_FirstLead_IsOther()
        {
            Assert.That(GoalSituation.Classify(F(2, 1, 50, trailed: true), C), Is.EqualTo(GoalSituationKind.Leveler), "역전골");
            Assert.That(GoalSituation.Classify(F(1, 0, 50), C), Is.EqualTo(GoalSituationKind.Other), "그 전 시각 첫 리드 골은 그 밖");
            Assert.That(GoalSituation.Classify(F(3, 1, 50), C), Is.EqualTo(GoalSituationKind.Other));
        }

        [Test]
        public void Classify_Overlaps_HigherPriorityWins()
        {
            Assert.That(GoalSituation.Classify(F(1, 1, 85, former: true), C), Is.EqualTo(GoalSituationKind.FormerClub), "85분 동점골 + 전 소속팀");
            Assert.That(GoalSituation.Classify(F(1, 1, 85, own: true, former: true), C), Is.EqualTo(GoalSituationKind.OwnGoal));
            Assert.That(GoalSituation.Classify(F(4, 0, 88), C), Is.EqualTo(GoalSituationKind.BigLeadExtra), "늦은 골이라도 큰 리드 추가골");
            Assert.That(GoalSituation.Classify(F(1, 3, 89), C), Is.EqualTo(GoalSituationKind.BigDeficitConsolation));
        }

        [Test]
        public void Intensity_BigMatchImportant_OneStepUp_CappedAtExplosive()
        {
            var bigMatch = new CelebrationPersona { BigMatch = true };
            var f = F(1, 1, 85, important: true);
            Assert.That(GoalSituation.Intensity(GoalSituationKind.LateLeveler, f, bigMatch, C, new SeedRng(3)), Is.EqualTo(CelebrationIntensity.Explosive));
            var other = F(3, 1, 50, important: true);
            var rng = new SeedRng(11);
            for (int i = 0; i < 500; i++)
                Assert.That(GoalSituation.Intensity(GoalSituationKind.Other, other, bigMatch, C, rng), Is.GreaterThanOrEqualTo(CelebrationIntensity.Normal), "절제 → 보통 이상");
            Assert.That(GoalSituation.Intensity(GoalSituationKind.BigLeadExtra, F(5, 0, important: true), bigMatch, C, new SeedRng(3)), Is.EqualTo(CelebrationIntensity.Restrained), "1~4순위는 고정");
        }

        [Test]
        public void Select_NoAssist_NeverAssistChoices()
        {
            var sel = new CelebrationSelector(C);
            var rng = new SeedRng(5);
            int point = C.IndexOf("point_teammate");
            var altruist = new CelebrationPersona { Mask = 1 << (int)PersonalityInput.Altruist };
            for (int i = 0; i < 5000; i++)
            {
                var f = F(1 + i % 3, i % 2, 20 + i % 70, assist: false);
                var s = sel.Situation(f, altruist, rng);
                var ch = sel.Finish(s, f, altruist, null, -1, 0, rng);
                Assert.That(ch.Action, Is.Not.EqualTo(point));
                Assert.That(ch.Destination, Is.Not.EqualTo(CelebrationDestination.Assister));
            }
        }

        [Test]
        public void Persona_FromAttributesAndHabits()
        {
            var mind = DecisionAttributes.Average.With(temperament: 85f, composure: 90f, leadership: 75f);
            var p = CelebrationPersona.Of(mind, PlayStyle.Neutral(), C);
            Assert.That(p.Has(PersonalityInput.Temperament) && p.Has(PersonalityInput.Composed) && p.Has(PersonalityInput.Leader), Is.True);
            var show = CelebrationPersona.Of(mind, PlayStyle.Neutral().WithHabit(Habit.Showman, 1).WithHabit(Habit.BigMatch, 2), C);
            Assert.That(show.Has(PersonalityInput.Showman) && !show.Has(PersonalityInput.Composed) && show.BigMatch, Is.True, "침착 + 쇼맨십 낮음만 Composed");
            Assert.That(CelebrationPersona.Of(default, null, C).Mask, Is.EqualTo(0), "개성 없음 → 가중치 1.0");
        }
    }
}
