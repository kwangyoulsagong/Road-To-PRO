using NUnit.Framework;
using RoadToPro.Core.Random;
using RoadToPro.MatchEngine.Match.Celebration;

namespace RoadToPro.Tests.EditMode.MatchEngine.Celebration
{
    /// <summary>specs/060 AC-02(개성 방향·개성 없음 기대값·반복), AC-03(개인 세리머니), FR-23(원정 관중석).</summary>
    public sealed class CelebrationSelectorTests
    {
        const int N = 10000;
        /// <summary>자유도 1, p = 0.01 카이제곱 임계값.</summary>
        const double Chi2Df1P01 = 6.635;

        static CelebrationCatalog C => CelebrationCatalogTests.Default();

        static GoalFacts Normal() => new GoalFacts { ScoringAfter = 2, ConcedingAfter = 0, Minute = 40, HasAssist = true };
        static GoalFacts Explosive() => new GoalFacts { ScoringAfter = 1, ConcedingAfter = 1, Minute = 85, HasAssist = true };

        static CelebrationPersona P(PersonalityInput i) => new CelebrationPersona { Mask = 1 << (int)i };

        /// <summary>강도를 고정하고 동작·목적지만 N번 뽑아 개수를 센다.</summary>
        static (int[] actions, int[] dests) Sample(CelebrationIntensity intensity, CelebrationPersona p, GoalFacts f, ulong seed)
        {
            var sel = new CelebrationSelector(C);
            var rng = new SeedRng(seed);
            var a = new int[C.Actions.Count];
            var d = new int[CelebrationCatalog.DestinationCount];
            for (int i = 0; i < N; i++)
            {
                var s = new CelebrationChoice { Intensity = intensity, Action = -1 };
                var ch = sel.Finish(s, f, p, null, -1, 0, rng);
                a[ch.Action]++;
                d[(int)ch.Destination]++;
            }
            return (a, d);
        }

        /// <summary>2×2 카이제곱 (켜짐/꺼짐 × 해당/아님).</summary>
        static double Chi2(int onHit, int offHit)
        {
            double a = onHit, b = N - onHit, c = offHit, d = N - offHit, n = 2.0 * N;
            double den = (a + b) * (c + d) * (a + c) * (b + d);
            return den <= 0 ? 0 : n * System.Math.Pow(a * d - b * c, 2) / den;
        }

        static void MoreLess(PersonalityInput input, CelebrationIntensity intensity, string[] moreActions, string[] lessActions,
            CelebrationDestination[] moreDest, CelebrationDestination[] lessDest)
        {
            var on = Sample(intensity, P(input), Normal(), 101);
            var off = Sample(intensity, CelebrationPersona.None, Normal(), 202);
            foreach (var id in moreActions) Check(id, on.actions[C.IndexOf(id)], off.actions[C.IndexOf(id)], true);
            foreach (var id in lessActions) Check(id, on.actions[C.IndexOf(id)], off.actions[C.IndexOf(id)], false);
            foreach (var k in moreDest) Check(k.ToString(), on.dests[(int)k], off.dests[(int)k], true);
            foreach (var k in lessDest) Check(k.ToString(), on.dests[(int)k], off.dests[(int)k], false);

            void Check(string what, int onHit, int offHit, bool more)
            {
                Assert.That(more ? onHit > offHit : onHit < offHit, Is.True, $"{input} {what}: 켜짐 {onHit} / 꺼짐 {offHit}");
                Assert.That(Chi2(onHit, offHit), Is.GreaterThan(Chi2Df1P01), $"{input} {what} p < 0.01");
            }
        }

        [Test]
        public void Personality_Showman_MoreSlideAirplaneStand()
        {
            MoreLess(PersonalityInput.Showman, CelebrationIntensity.Explosive, new[] { "knee_slide", "airplane" }, new string[0],
                new[] { CelebrationDestination.Stand }, new CelebrationDestination[0]);
            MoreLess(PersonalityInput.Showman, CelebrationIntensity.Normal, new string[0], new string[0],
                new CelebrationDestination[0], new[] { CelebrationDestination.Spot });
        }

        [Test]
        public void Personality_Temperament_MoreFists_LessFingerSky()
        {
            MoreLess(PersonalityInput.Temperament, CelebrationIntensity.Explosive, new[] { "jump_fist", "roar_fist" }, new string[0], new CelebrationDestination[0], new CelebrationDestination[0]);
            MoreLess(PersonalityInput.Temperament, CelebrationIntensity.Normal, new[] { "roar_fist" }, new[] { "finger_sky" }, new CelebrationDestination[0], new CelebrationDestination[0]);
        }

        [Test]
        public void Personality_Composed_MoreCalmGestures_LessSlide()
        {
            MoreLess(PersonalityInput.Composed, CelebrationIntensity.Normal, new[] { "finger_sky", "arms_wide" }, new string[0], new CelebrationDestination[0], new CelebrationDestination[0]);
            MoreLess(PersonalityInput.Composed, CelebrationIntensity.Restrained, new[] { "high_five" }, new string[0], new CelebrationDestination[0], new CelebrationDestination[0]);
            MoreLess(PersonalityInput.Composed, CelebrationIntensity.Explosive, new string[0], new[] { "knee_slide" }, new CelebrationDestination[0], new CelebrationDestination[0]);
        }

        [Test]
        public void Personality_Leader_MoreChestBeatBench()
        {
            MoreLess(PersonalityInput.Leader, CelebrationIntensity.Normal, new[] { "chest_beat" }, new string[0], new[] { CelebrationDestination.Bench }, new CelebrationDestination[0]);
        }

        [Test]
        public void Personality_Altruist_MorePointAssister_LessStand()
        {
            MoreLess(PersonalityInput.Altruist, CelebrationIntensity.Normal, new[] { "point_teammate" }, new string[0],
                new[] { CelebrationDestination.Assister }, new[] { CelebrationDestination.Stand });
        }

        [Test]
        public void Personality_Egoist_MoreStandArms_LessAssister()
        {
            MoreLess(PersonalityInput.Egoist, CelebrationIntensity.Normal, new[] { "arms_wide" }, new string[0],
                new[] { CelebrationDestination.Stand }, new[] { CelebrationDestination.Assister });
        }

        [Test]
        public void Personality_None_MatchesUniformExpectation()
        {
            foreach (CelebrationIntensity intensity in new[] { CelebrationIntensity.Explosive, CelebrationIntensity.Normal, CelebrationIntensity.Restrained })
            {
                var r = Sample(intensity, CelebrationPersona.None, Normal(), 303 + (ulong)intensity);
                int k = 0;
                foreach (var a in C.Actions) if (a.Has(intensity)) k++;
                double expected = (double)N / k;
                double chi2 = 0;
                foreach (var a in C.Actions)
                {
                    if (!a.Has(intensity)) { Assert.That(r.actions[a.Index], Is.Zero, a.Id + " 강도 밖"); continue; }
                    chi2 += System.Math.Pow(r.actions[a.Index] - expected, 2) / expected;
                }
                // 자유도 k−1, p = 0.001 임계값 (k ≤ 6: 20.5) — 균등 기대값과 맞다
                Assert.That(chi2, Is.LessThan(20.5), intensity + " 균등 가중치 기대값");
            }
        }

        [Test]
        public void Repeat_SameScorerSecondGoal_LowerSameAction()
        {
            var sel = new CelebrationSelector(C);
            var rng = new SeedRng(404);
            int same = 0, total = 0;
            for (int i = 0; i < N; i++)
            {
                var s = new CelebrationChoice { Intensity = CelebrationIntensity.Normal, Action = -1 };
                var first = sel.Finish(s, Normal(), CelebrationPersona.None, null, -1, 0, rng);
                var second = sel.Finish(s, Normal(), CelebrationPersona.None, null, first.Action, 0, rng);
                total++;
                if (second.Action == first.Action) same++;
            }
            int k = 0;
            foreach (var a in C.Actions) if (a.Has(CelebrationIntensity.Normal)) k++;
            double expected = 0.3 / (k - 1 + 0.3);
            Assert.That((double)same / total, Is.EqualTo(expected).Within(0.015), "반복 × 0.3");
            Assert.That((double)same / total, Is.LessThan(1.0 / k), "균등보다 낮다");
        }

        [Test]
        public void Away_NeverHomeStand()
        {
            var sel = new CelebrationSelector(C);
            var rng = new SeedRng(505);
            var f = Normal();
            f.Away = true;
            var p = P(PersonalityInput.Egoist);
            for (int i = 0; i < N; i++)
            {
                var s = new CelebrationChoice { Intensity = CelebrationIntensity.Explosive, Action = -1 };
                Assert.That(sel.Finish(s, f, p, null, -1, 0, rng).Destination, Is.Not.EqualTo(CelebrationDestination.Stand));
            }
        }

        // ── AC-03 개인 세리머니 ──

        static readonly PersonalCelebration FingerSky = new PersonalCelebration { ActionId = "finger_sky", Destination = CelebrationDestination.Corner };

        [Test]
        public void Personal_NormalAndExplosive_Always()
        {
            var sel = new CelebrationSelector(C);
            var rng = new SeedRng(606);
            int fs = C.IndexOf("finger_sky");
            foreach (var f in new[] { Normal(), Explosive() })
                for (int i = 0; i < 1000; i++)
                {
                    var s = sel.Situation(f, CelebrationPersona.None, rng);
                    if (s.Intensity < CelebrationIntensity.Normal) continue; // 그 밖의 골에서 절제가 나온 경우는 Personal_RestrainedAndHumble_Ignored가 본다
                    var ch = sel.Finish(s, f, CelebrationPersona.None, FingerSky, -1, 0, rng);
                    Assert.That(ch.Action, Is.EqualTo(fs));
                    Assert.That(ch.Destination, Is.EqualTo(CelebrationDestination.Corner));
                    Assert.That(ch.PersonalUsed && !ch.PersonalFallback, Is.True);
                }
        }

        [Test]
        public void Personal_RestrainedAndHumble_Ignored()
        {
            var sel = new CelebrationSelector(C);
            var rng = new SeedRng(707);
            int fs = C.IndexOf("finger_sky");
            var cases = new[]
            {
                new GoalFacts { ScoringAfter = 5, ConcedingAfter = 0, Minute = 70, HasAssist = true },
                new GoalFacts { ScoringAfter = 1, ConcedingAfter = 3, Minute = 70, HasAssist = true },
                new GoalFacts { ScoringAfter = 1, ConcedingAfter = 0, Minute = 70, FormerClub = true, HasAssist = true },
                new GoalFacts { ScoringAfter = 1, ConcedingAfter = 0, Minute = 70, OwnGoal = true },
            };
            foreach (var f in cases)
                for (int i = 0; i < 500; i++)
                {
                    var s = sel.Situation(f, CelebrationPersona.None, rng);
                    Assert.That(s.Intensity, Is.LessThanOrEqualTo(CelebrationIntensity.Restrained));
                    var ch = sel.Finish(s, f, CelebrationPersona.None, FingerSky, -1, 0, rng);
                    Assert.That(ch.Action, Is.Not.EqualTo(fs));
                    Assert.That(ch.PersonalUsed || ch.PersonalFallback, Is.False);
                }
        }

        [Test]
        public void Personal_Impossible_FallbackSameIntensity_Flagged()
        {
            var sel = new CelebrationSelector(C);
            var rng = new SeedRng(808);
            int slide = C.IndexOf("knee_slide");
            var personal = new PersonalCelebration { ActionId = "knee_slide" };
            var s = new CelebrationChoice { Intensity = CelebrationIntensity.Explosive, Action = -1 };
            var ch = sel.Finish(s, Explosive(), CelebrationPersona.None, personal, -1, 1UL << slide, rng);
            Assert.That(ch.Action, Is.Not.EqualTo(slide));
            Assert.That(C.Actions[ch.Action].Has(CelebrationIntensity.Explosive), Is.True, "같은 강도 대체");
            Assert.That(ch.PersonalFallback && !ch.PersonalUsed, Is.True, "진단 표시");
        }

        [Test]
        public void Personal_NullOrAuto_SameAsAutomatic()
        {
            var sel = new CelebrationSelector(C);
            foreach (var personal in new[] { null, new PersonalCelebration() })
            {
                var r1 = new SeedRng(909);
                var r2 = new SeedRng(909);
                for (int i = 0; i < 500; i++)
                {
                    var f = i % 2 == 0 ? Normal() : Explosive();
                    var a = sel.Finish(sel.Situation(f, CelebrationPersona.None, r1), f, CelebrationPersona.None, personal, -1, 0, r1);
                    var b = sel.Finish(sel.Situation(f, CelebrationPersona.None, r2), f, CelebrationPersona.None, null, -1, 0, r2);
                    Assert.That(a.Action == b.Action && a.Destination == b.Destination && a.Intensity == b.Intensity, Is.True);
                }
            }
        }
    }
}
