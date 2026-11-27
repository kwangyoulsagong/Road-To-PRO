using NUnit.Framework;
using RoadToPro.Core.Math;
using RoadToPro.Core.Random;
using RoadToPro.MatchEngine.Match;
using RoadToPro.MatchEngine.Match.Celebration;

namespace RoadToPro.Tests.EditMode.MatchEngine.Celebration
{
    /// <summary>specs/060 AC-04(경로)·AC-06·07(배정 부분)·경계 상황 — 고정 배치에서 계획만 검사한다 (시뮬 연결은 T09).</summary>
    public sealed class CelebrationPlannerTests
    {
        static CelebrationCatalog C => CelebrationCatalogTests.Default();
        const float L = 105f, W = 68f;

        /// <summary>홈(0)이 +x로 공격해 x = L 골문에 넣은 장면. 득점자 슬롯 9, 어시스트 슬롯 8.</summary>
        public static CelebrationWorld World(Vec2? scorerPos = null)
        {
            var w = new CelebrationWorld();
            w.Reset();
            var home = new[]
            {
                new Vec2(8, 34), new Vec2(40, 10), new Vec2(38, 28), new Vec2(38, 40), new Vec2(40, 58),
                new Vec2(70, 12), new Vec2(68, 30), new Vec2(70, 46), new Vec2(88, 40), new Vec2(96, 30), new Vec2(92, 50),
            };
            var away = new[]
            {
                new Vec2(103, 34), new Vec2(97, 14), new Vec2(98, 28), new Vec2(98, 40), new Vec2(96, 54),
                new Vec2(85, 20), new Vec2(84, 34), new Vec2(84, 48), new Vec2(70, 34), new Vec2(60, 20), new Vec2(60, 48),
            };
            for (int i = 0; i < 11; i++) { w.Pos[i] = home[i]; w.Pos[11 + i] = away[i]; w.Active[i] = w.Active[11 + i] = true; }
            if (scorerPos.HasValue) w.Pos[9] = scorerPos.Value;
            w.ScoringTeam = 0;
            w.ScorerSlot = 9;
            w.AssistSlot = 8;
            w.LastAttackSlot = 9;
            w.Ball = new Vec2(L + 0.5f, 33f);
            w.GoalX = L;
            w.CaptainSlot[1] = 16;
            return w;
        }

        public static GoalFacts Late() => new GoalFacts { ScoringAfter = 1, ConcedingAfter = 1, Minute = 85, HasAssist = true };
        public static GoalFacts BigLead() => new GoalFacts { ScoringAfter = 4, ConcedingAfter = 0, Minute = 60, HasAssist = true };
        public static GoalFacts Former() => new GoalFacts { ScoringAfter = 1, ConcedingAfter = 0, Minute = 60, FormerClub = true, HasAssist = true };

        static CelebrationPlan Plan(CelebrationWorld w, GoalFacts f, ulong seed, PersonalCelebration personal = null, int previous = -1)
        {
            var plan = new CelebrationPlan();
            new CelebrationPlanner(C).Plan(w, f, CelebrationPersona.None, personal, previous, 1, new SeedRng(seed), plan);
            return plan;
        }

        // ── 경로 (AC-04) ──

        [Test]
        public void Path_CornerDestination_NearestCorner_WithinCap()
        {
            var w = World();
            var pl = new CelebrationPlanner(C);
            var corner = pl.DestinationPoint(w, 9, CelebrationDestination.Corner, 8);
            Assert.That(corner.X, Is.GreaterThan(L - 3f));
            Assert.That(corner.Y, Is.LessThan(3f), "득점자 (96, 30) → 가까운 쪽 (L, 0) 코너");
            var stand = pl.DestinationPoint(w, 9, CelebrationDestination.Stand, 8);
            Assert.That(stand.X, Is.EqualTo(L - 2f).Within(1e-4), "가장 가까운 선 = 골라인, 안쪽 2 m");
            var bench = pl.DestinationPoint(w, 9, CelebrationDestination.Bench, 8);
            Assert.That(bench.X, Is.EqualTo(L * 0.5f - 11f).Within(1e-4));
            var mid = pl.DestinationPoint(w, 9, CelebrationDestination.Assister, 8);
            Assert.That(Vec2.Distance(mid, (w.Pos[9] + w.Pos[8]) * 0.5f), Is.LessThan(1e-4f), "중간에서 만남");
        }

        [Test]
        public void Path_AllSeeds_RunCap_Bounds_Timing()
        {
            for (ulong seed = 1; seed <= 400; seed++)
            {
                var w = World(new Vec2(60f + seed % 40, 5f + seed % 58));
                var f = seed % 3 == 0 ? Late() : seed % 3 == 1 ? BigLead() : new GoalFacts { ScoringAfter = 2, ConcedingAfter = 0, Minute = 30, HasAssist = true };
                var plan = Plan(w, f, seed);
                var a = plan.Slots[9];
                var start = a.HasVia && !C.Actions[plan.Action].IsSlide ? a.Via : w.Pos[9];
                Assert.That(Vec2.Distance(start, a.Target), Is.LessThanOrEqualTo(C.RunCap + 1e-3f), $"seed {seed} 25 m");
                var pl = new CelebrationPlanner(C);
                Assert.That(pl.InBounds(w, a.Target) && (!a.HasVia || pl.InBounds(w, a.Via)), Is.True, $"seed {seed} 경계");
                Assert.That(a.Speed, Is.LessThanOrEqualTo(C.RunSpeed + 1e-4f));
                Assert.That(a.Apex, Is.LessThanOrEqualTo(plan.Stage - C.ApexEndMargin + 1e-4f), $"seed {seed} 정점 ≤ 단계 끝 − 0.5");
                Assert.That(a.Apex, Is.GreaterThanOrEqualTo(plan.ShotStart - 1e-4f), $"seed {seed} 정점 ≥ 세리머니 샷 시작");
                Assert.That(a.Start, Is.LessThanOrEqualTo(C.ReactMax + 1e-4f), "반응 ≤ 0.6 s");
                for (int s = 0; s < Squad.Slots; s++)
                    if (plan.Slots[s].Role != CelebrationRole.None) Assert.That(pl.InBounds(w, plan.Slots[s].Target), Is.True, $"seed {seed} 슬롯 {s} 경계");
            }
        }

        [Test]
        public void Path_KneeSlide_EndInBounds_LengthInRange_OrReplaced()
        {
            int slides = 0;
            int ks = C.IndexOf("knee_slide");
            for (ulong seed = 1; seed <= 300; seed++)
            {
                var plan = Plan(World(), Late(), seed, new PersonalCelebration { ActionId = "knee_slide", Destination = CelebrationDestination.Corner });
                var a = plan.Slots[9];
                if (plan.Action != ks) continue;
                slides++;
                float len = Vec2.Distance(a.Via, a.Target);
                Assert.That(len, Is.InRange(2f - 1e-3f, 4f + 1e-3f), "슬라이드 2~4 m");
                Assert.That(new CelebrationPlanner(C).InBounds(World(), a.Target), Is.True);
            }
            Assert.That(slides, Is.EqualTo(300), "공간 충분한 배치 → 지정한 슬라이드 그대로");

            // 코너 바로 앞 득점자: 달려갈 거리가 없어 슬라이드 불가 → 같은 강도 대체 + 진단 표시
            var near = World(new Vec2(L - 3f, 3f));
            var p2 = Plan(near, Late(), 7, new PersonalCelebration { ActionId = "knee_slide", Destination = CelebrationDestination.Corner });
            Assert.That(p2.Action, Is.Not.EqualTo(ks));
            Assert.That(C.Actions[p2.Action].Has(CelebrationIntensity.Explosive), Is.True);
            Assert.That(p2.PersonalFallback, Is.True);
        }

        [Test]
        public void Path_InsideGoal_ExitsThroughMouth_NoPost()
        {
            var w = World(new Vec2(L + 1.2f, 35.5f));
            var plan = Plan(w, Late(), 3);
            var a = plan.Slots[9];
            Assert.That(a.HasVia, Is.True, "골망 안 → 경유점");
            Assert.That(C.Actions[plan.Action].IsSlide, Is.False, "골망 안에서는 슬라이드 안 고름");
            // 득점자 → 경유점 직선이 기둥(y = 34 ± 3.66, x = L)에서 5 cm 밖
            Vec2 p0 = w.Pos[9], p1 = a.Via;
            foreach (float py in new[] { W * 0.5f - 3.66f, W * 0.5f + 3.66f })
                Assert.That(SegmentPointDistance(p0, p1, new Vec2(L, py)), Is.GreaterThan(0.05f + 0.06f), "기둥 관통 없음 (기둥 반지름 포함)");
            Assert.That(a.Target.X, Is.LessThanOrEqualTo(L), "마무리는 골망 밖");
        }

        [Test]
        public void Path_Downed_LaterReact_StillInWindow()
        {
            var w = World();
            w.ScorerDownTime = C.GetUp;
            var plan = Plan(w, Late(), 11);
            var a = plan.Slots[9];
            Assert.That(a.Start, Is.EqualTo(C.ReactMax + C.GetUp).Within(1e-4));
            Assert.That(a.Apex, Is.LessThanOrEqualTo(plan.Stage - C.ApexEndMargin + 1e-4f));
        }

        [Test]
        public void Path_Injured_NoCelebration_Helpers()
        {
            var w = World();
            w.ScorerInjured = true;
            var plan = Plan(w, Late(), 5);
            Assert.That(plan.Slots[9].Role, Is.EqualTo(CelebrationRole.InjuredScorer));
            int helpers = 0, joiners = 0;
            for (int s = 0; s < Squad.Slots; s++)
            {
                if (plan.Slots[s].Role == CelebrationRole.InjuryHelper) helpers++;
                if (plan.Slots[s].Role == CelebrationRole.Joiner) joiners++;
            }
            Assert.That(helpers, Is.InRange(1, 2));
            Assert.That(joiners, Is.Zero);
        }

        // ── 동료 (AC-06 배정) ──

        [Test]
        public void Joiners_CountRange_Reachable_AssisterIncluded_SlotsApart()
        {
            for (ulong seed = 1; seed <= 300; seed++)
            {
                var f = seed % 2 == 0 ? Late() : BigLead();
                var w = World();
                var plan = Plan(w, f, seed);
                int i = (int)plan.Intensity;
                int count = 0, first = -1;
                bool assister = false;
                var finish = plan.Slots[9].Target;
                for (int s = 0; s < Squad.Slots; s++)
                {
                    var a = plan.Slots[s];
                    if (a.Role != CelebrationRole.Joiner) continue;
                    count++;
                    Assert.That(Squad.TeamOfSlot(s), Is.EqualTo(0));
                    Assert.That(Squad.IsKeeperSlot(s), Is.False);
                    Assert.That(Vec2.Distance(w.Pos[s], finish), Is.LessThanOrEqualTo(C.Reach), "도달 가능 후보만");
                    Assert.That(Vec2.Distance(a.Target, finish), Is.InRange(C.RingMin - 1e-3f, C.RingMax + 1e-3f), "합류 원");
                    if (a.Order == 0) first = s;
                    if (s == 8) assister = true;
                    Assert.That(a.Arrive, Is.LessThanOrEqualTo(plan.Stage - C.LastJoinEndMargin + 1e-4f), "마지막 합류 ≤ 6.5 s");
                    for (int t = s + 1; t < Squad.Slots; t++)
                        if (plan.Slots[t].Role == CelebrationRole.Joiner)
                            Assert.That(Vec2.Distance(a.Target, plan.Slots[t].Target), Is.GreaterThan(0.5f), "같은 자리 겹침 없음 (FR-44)");
                }
                Assert.That(count, Is.EqualTo(plan.JoinerCount));
                Assert.That(count, Is.LessThanOrEqualTo(C.JoinersMax[i]), $"seed {seed} {plan.Intensity}");
                if (Vec2.Distance(w.Pos[8], finish) <= C.Reach && count > 0) Assert.That(assister, Is.True, "도달 가능한 어시스트 동료는 항상 포함");
                // 정면 자리(순서 0)는 가장 먼저 도착하는 합류자
                if (first >= 0)
                    for (int s = 0; s < Squad.Slots; s++)
                        if (plan.Slots[s].Role == CelebrationRole.Joiner && s != first)
                            Assert.That(plan.Slots[first].Arrive, Is.LessThanOrEqualTo(plan.Slots[s].Arrive + 1e-4f), "첫 합류자가 가장 먼저 도착");
            }
        }

        [Test]
        public void Joiners_Explosive_AtLeastMinWhenCandidates_Humble_AtMostOne()
        {
            for (ulong seed = 1; seed <= 200; seed++)
            {
                var plan = Plan(World(), Late(), seed);
                Assert.That(plan.Intensity, Is.EqualTo(CelebrationIntensity.Explosive));
                var w0 = World();
                var finish = plan.Slots[9].Target;
                float firstBy = plan.ShotStart + C.FirstJoinAfterShot;
                int reachable = 0, inTimeFirst = 0;
                for (int s = 1; s < 11; s++)
                {
                    if (s == 9) continue;
                    float d = Vec2.Distance(w0.Pos[s], finish);
                    float earliest = C.ReactMax + d / C.RunSpeed + C.RunSpeed / (2f * C.PlanAccel);
                    if (d <= C.Reach && earliest <= plan.Stage - C.LastJoinEndMargin) reachable++;
                    if (d <= C.Reach && earliest <= firstBy) inTimeFirst++;
                }
                Assert.That(plan.JoinerCount, Is.GreaterThanOrEqualTo(System.Math.Min(C.JoinersMin[3], reachable)), $"seed {seed} 폭발 3~4명 (마지막 합류 시각 안 도달 가능 후보 {reachable}명 안에서)");
                Assert.That(plan.JoinerCount, Is.LessThanOrEqualTo(reachable));
                var h = Plan(World(), Former(), seed);
                Assert.That(h.Intensity, Is.EqualTo(CelebrationIntensity.Humble));
                Assert.That(h.JoinerCount, Is.LessThanOrEqualTo(1));
            }
        }

        [Test]
        public void Joiners_None_WhenAllFarOrExcluded()
        {
            var w = World();
            for (int s = 1; s < 11; s++) if (s != 9) w.Excluded[s] = true;
            var plan = Plan(w, Late(), 9);
            Assert.That(plan.JoinerCount, Is.Zero, "후보 0명 → 혼자 (FR-94)");
            for (int s = 0; s < 11; s++) Assert.That(plan.Slots[s].Role, Is.Not.EqualTo(CelebrationRole.Joiner));
        }

        [Test]
        public void Teammates_Applauders_And_KeeperInBox()
        {
            var w = World();
            var plan = Plan(w, Late(), 21);
            Assert.That(plan.Slots[0].Role, Is.EqualTo(CelebrationRole.TeamKeeper));
            Assert.That(plan.Slots[0].Target.X, Is.LessThan(16.5f), "득점 팀 GK 박스 안");
            for (int s = 1; s < 11; s++)
            {
                var a = plan.Slots[s];
                Assert.That(a.Role == CelebrationRole.Scorer || a.Role == CelebrationRole.Joiner || a.Role == CelebrationRole.Applauder, Is.True, $"슬롯 {s} {a.Role}");
                if (a.Role == CelebrationRole.Applauder)
                    Assert.That(Vec2.Distance(w.Pos[s], a.Target), Is.LessThanOrEqualTo(C.ApproachWalkMax + 1e-3f), "걸어가며 박수 3~8 m");
            }
        }

        // ── 실점 팀 (AC-07 배정) ──

        [Test]
        public void Conceding_KeeperNearCaptain_KeepOut()
        {
            int captainCheers = 0;
            for (ulong seed = 1; seed <= 200; seed++)
            {
                var w = World();
                var plan = Plan(w, Late(), seed);
                Assert.That(plan.Slots[11].Role, Is.EqualTo(CelebrationRole.ConcedingKeeper));
                int near = 0;
                var finish = plan.Slots[9].Target;
                for (int s = 12; s < 22; s++)
                {
                    var a = plan.Slots[s];
                    if (a.Role == CelebrationRole.ConcedingNear) near++;
                    if (a.Role == CelebrationRole.ConcedingCaptain) { captainCheers++; Assert.That(s, Is.EqualTo(16)); }
                    Assert.That(new[] { CelebrationRole.ConcedingNear, CelebrationRole.ConcedingCaptain, CelebrationRole.ConcedingOther }, Does.Contain(a.Role));
                    Assert.That(Vec2.Distance(a.Target, finish), Is.GreaterThanOrEqualTo(C.KeepOut), $"seed {seed} 슬롯 {s} 3 m 밖");
                }
                Assert.That(near, Is.InRange(C.ConcedingNearMin - 1, C.ConcedingNearMax), "가까운 2~3명 (주장이 그 안이면 하나 줄어든다)");
            }
            Assert.That(captainCheers, Is.InRange(60, 140), "주장 독려 50 %");
        }

        [Test]
        public void OwnGoal_PlayerAndConsoler_RepresentativeRestrained()
        {
            var w = World();
            w.ScorerSlot = -1;
            w.OwnGoalSlot = 13;
            w.LastAttackSlot = 10;
            var f = new GoalFacts { ScoringAfter = 1, ConcedingAfter = 0, Minute = 50, OwnGoal = true };
            var plan = Plan(w, f, 31);
            Assert.That(plan.ScorerSlot, Is.EqualTo(10), "공격 팀 대표 = 마지막 슈팅·크로스 선수");
            Assert.That(plan.Intensity, Is.EqualTo(CelebrationIntensity.Restrained));
            Assert.That(plan.Slots[13].Role, Is.EqualTo(CelebrationRole.OwnGoalPlayer));
            Assert.That(new[] { (int)ConcedingReaction.HeadHands, (int)ConcedingReaction.Kneel }, Does.Contain(plan.Slots[13].Code));
            int consolers = 0;
            for (int s = 11; s < 22; s++) if (plan.Slots[s].Role == CelebrationRole.Consoler) { consolers++; Assert.That(plan.Slots[s].Partner, Is.EqualTo(13)); }
            Assert.That(consolers, Is.EqualTo(1));
        }

        // ── 경계 ──

        [TestCase(0f)]
        [TestCase(0.5f)]
        [TestCase(3.5f)]
        [TestCase(14f)]
        public void Edge_StageLength_TimesScale(float stage)
        {
            var w = World();
            w.StageSeconds = stage;
            var plan = Plan(w, Late(), 41);
            Assert.That(plan.Scale, Is.EqualTo(stage / C.StageBase).Within(1e-5));
            for (int s = 0; s < Squad.Slots; s++)
            {
                var a = plan.Slots[s];
                if (a.Role == CelebrationRole.None) continue;
                Assert.That(a.Apex, Is.LessThanOrEqualTo(stage + 1e-4f), $"{stage} s 단계: 슬롯 {s} 정점이 단계 안");
                Assert.That(float.IsNaN(a.Speed) || float.IsNaN(a.Target.X), Is.False);
            }
        }

        [Test]
        public void Edge_ExcludedSub_NeverJoiner()
        {
            var w = World();
            w.Excluded[8] = true;
            for (ulong seed = 1; seed <= 100; seed++)
                Assert.That(Plan(w, Late(), seed).Slots[8].Role, Is.Not.EqualTo(CelebrationRole.Joiner));
        }

        [Test]
        public void SameInputs_SameHash()
        {
            Assert.That(Plan(World(), Late(), 77).Hash(), Is.EqualTo(Plan(World(), Late(), 77).Hash()));
            Assert.That(Plan(World(), Late(), 77).Hash(), Is.Not.EqualTo(Plan(World(), Late(), 78).Hash()));
        }

        static float SegmentPointDistance(Vec2 a, Vec2 b, Vec2 p)
        {
            var ab = b - a;
            float t = ab.LengthSq() > 0f ? Vec2.Dot(p - a, ab) / ab.LengthSq() : 0f;
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            return Vec2.Distance(a + ab * t, p);
        }
    }
}
