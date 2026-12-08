using NUnit.Framework;
using RoadToPro.Core.Math;
using RoadToPro.MatchEngine.Match;
using RoadToPro.MatchEngine.Match.Celebration;

namespace RoadToPro.Tests.EditMode.MatchEngine.Celebration
{
    /// <summary>specs/060 AC-05 (시뮬 부분): 고정 시드 실경기 골 30개 — 반응·컷 전 이동·정점 구간·합류 시각·단계 밖 0건.</summary>
    public sealed class CelebrationTimingTests
    {
        static CelebrationCatalog C => CelebrationCatalogTests.Default();
        /// <summary>도착 판정 거리: 합류 원 최대 + 시뮬 분리 여유.</summary>
        const float JoinContact = 1.4f;

        [Test]
        public void LiveGoals_HaveScorerPlan()
        {
            var goals = CelebrationLive.Goals();
            Assert.That(goals.Count, Is.GreaterThanOrEqualTo(CelebrationLive.MaxGoals), "고정 시드 묶음 골 30개");
            foreach (var g in goals)
            {
                int scorer = g.SlotOfRole(CelebrationRole.Scorer);
                if (scorer < 0) scorer = g.SlotOfRole(CelebrationRole.InjuredScorer);
                Assert.That(scorer, Is.GreaterThanOrEqualTo(0), $"시드 {g.Seed} 골 {g.Tick}: 득점자 계획 없음");
            }
        }

        [Test]
        public void LiveGoals_PreCutMove_Le4m()
        {
            foreach (var g in CelebrationLive.Goals())
            {
                int s = g.SlotOfRole(CelebrationRole.Scorer);
                if (s < 0) continue;
                float k = g.Stage / C.StageBase;
                float cut = (C.NetContactMax + C.NetHold) * k;
                var a = CelebrationLive.Goal.Pos(g.At(C.ReactMax * k), s);
                var b = CelebrationLive.Goal.Pos(g.At(cut), s);
                Assert.That(Vec2.Distance(a, b), Is.LessThanOrEqualTo(C.PreCutMoveMax), $"시드 {g.Seed} 골 {g.Tick}: 반응 → 클로즈업 컷 이동");
            }
        }

        [Test]
        public void LiveGoals_ApexInCeremonyShot_BeforeEnd()
        {
            foreach (var g in CelebrationLive.Goals())
            {
                int s = g.SlotOfRole(CelebrationRole.Scorer);
                if (s < 0) continue;
                float k = g.Stage / C.StageBase;
                float shot = (C.NetContactMax + C.NetHold + C.Closeup) * k;
                Assert.That(g.Apex(s), Is.InRange(shot - 1e-3f, g.Stage - C.ApexEndMargin * k + 1e-3f), $"시드 {g.Seed} 골 {g.Tick}");
                // 제자리 마무리 동작의 정점에서 득점자는 멈춰 있다 (달리며 하는 동작·슬라이드는 제외)
                var act = C.Actions[g.Code(s)];
                if (act.Running || act.IsSlide) continue;
                var p0 = CelebrationLive.Goal.Pos(g.At(g.Apex(s) - 0.1f), s);
                var p1 = CelebrationLive.Goal.Pos(g.At(g.Apex(s) + 0.1f), s);
                Assert.That(Vec2.Distance(p0, p1) / 0.2f, Is.LessThanOrEqualTo(2.0f), $"시드 {g.Seed} 골 {g.Tick}: 정점 순간 속도 (동작 {act.Id})");
            }
        }

        [Test]
        public void LiveGoals_JoinTimes()
        {
            int checkedFirst = 0;
            foreach (var g in CelebrationLive.Goals())
            {
                int scorer = g.SlotOfRole(CelebrationRole.Scorer);
                if (scorer < 0) continue;
                float k = g.Stage / C.StageBase;
                float shot = (C.NetContactMax + C.NetHold + C.Closeup) * k;
                for (int s = 0; s < Squad.Slots; s++)
                {
                    if (g.Role(s) != CelebrationRole.Joiner) continue;
                    float contact = FirstContact(g, s, scorer);
                    Assert.That(contact, Is.LessThanOrEqualTo(g.Stage - C.LastJoinEndMargin * k + 0.2f), $"시드 {g.Seed} 골 {g.Tick} 슬롯 {s}: 마지막 합류 ≤ 6.5 s");
                    if (g.Order(s) == 0 && FirstJoinFeasible(g, s, scorer, shot + C.FirstJoinAfterShot * k) && !FirstJoinException(g))
                    {
                        checkedFirst++;
                        Assert.That(contact, Is.LessThanOrEqualTo(shot + C.FirstJoinAfterShot * k + 0.2f), $"시드 {g.Seed} 골 {g.Tick} 슬롯 {s}: 첫 합류 ≤ 샷 + 1 s");
                    }
                }
            }
            Assert.That(checkedFirst, Is.GreaterThan(0), "합류 장면이 있다");
        }

        /// <summary>
        /// 092 T08 예외 (2026-12-08 사용자 결정): 득점자가 목적지까지 5.5 s 걸려 첫 합류자가 기다리다 0.43 s 늦게 닿는 골. 060 계획기의 득점자 도착·합류 시각을
        /// 함께 다시 설계해야 해서(092에서 조건 3가지 시도 — 다른 골의 마지막 합류·몸 겹침이 깨짐) 후속 README D38.
        /// </summary>
        static bool FirstJoinException(CelebrationLive.Goal g) => g.Seed == 20261247UL && g.Tick == 26128;

        /// <summary>
        /// FR-04 첫 합류 시각을 물리적으로 지킬 수 있는 골인가: 첫 합류자의 골 순간 위치에서 득점자 마무리 지점까지 run 속도·계획 가속으로 달려
        /// 득점자 앞에서 멈추는 시간(계획 감속)까지 그 시각 안에 들어올 때만 판정한다 (AC-05 "도달 가능한 골", FR-40·94 — 멀리 있던 동료는 늦게라도 합류.
        /// 2026-11-27 T10b: 달려와 부딪히지 않고 멈춰 안기므로 멈추는 시간 v / (2·감속)을 더한다).
        /// </summary>
        static bool FirstJoinFeasible(CelebrationLive.Goal g, int joiner, int scorer, float limit)
        {
            var f0 = g.At(0f);
            float d = Vec2.Distance(CelebrationLive.Goal.Pos(f0, joiner), g.Target(scorer));
            float v = C.RunSpeed, a = C.PlanAccel;
            float t = C.ReactMax * g.Stage / C.StageBase + d / v + v / (2f * a) + v / (2f * C.PlanDecel);
            return t <= limit;
        }

        /// <summary>합류자가 득점자와 처음 닿는 시각 (s). 못 닿으면 +∞.</summary>
        public static float FirstContact(CelebrationLive.Goal g, int s, int scorer)
        {
            foreach (var f in g.Clip.Frames)
            {
                float t = f.Index / (float)CelebrationLive.Fps - g.T0;
                if (t < 0f) continue;
                if (Vec2.Distance(CelebrationLive.Goal.Pos(f, s), CelebrationLive.Goal.Pos(f, scorer)) <= JoinContact) return t;
            }
            return float.PositiveInfinity;
        }

        [Test]
        public void LiveGoals_NoAssignBeyondStage()
        {
            foreach (var g in CelebrationLive.Goals())
                for (int s = 0; s < Squad.Slots; s++)
                {
                    if (!g.Assign[s].HasValue) continue;
                    Assert.That(g.Apex(s), Is.LessThanOrEqualTo(g.Stage + 1e-3f));
                    Assert.That(g.Arrive(s), Is.LessThanOrEqualTo(g.Stage + 1e-3f));
                }
        }
    }
}
