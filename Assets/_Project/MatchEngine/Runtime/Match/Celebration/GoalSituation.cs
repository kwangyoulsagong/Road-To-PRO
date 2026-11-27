using RoadToPro.Core.Random;

namespace RoadToPro.MatchEngine.Match.Celebration
{
    /// <summary>FR-20 상황 우선순위 (값 = 우선 순위, 작을수록 이긴다).</summary>
    public enum GoalSituationKind : byte
    {
        OwnGoal = 1,
        FormerClub = 2,
        BigLeadExtra = 3,
        BigDeficitConsolation = 4,
        LateLeveler = 5,
        Leveler = 6,
        Other = 7,
    }

    /// <summary>
    /// 골 상황 → 강도 (specs/060 FR-20, 빅매치 FR-21). 판정은 골 직후 스코어·경기 시각으로 한다.
    /// 우선순위 1~4는 상황이 강도를 고정하고, 5~7은 빅매치 체질 + 중요 경기이면 한 단계 위(최대 폭발).
    /// 6(동점·역전)의 폭발/보통과 7(그 밖)의 강도는 세리머니 난수 흐름에서 뽑는다.
    /// </summary>
    public static class GoalSituation
    {
        public static GoalSituationKind Classify(in GoalFacts f, CelebrationCatalog c)
        {
            if (f.OwnGoal) return GoalSituationKind.OwnGoal;
            if (f.FormerClub) return GoalSituationKind.FormerClub;
            int d = f.ScoringAfter - f.ConcedingAfter;
            if (d >= c.BigLead) return GoalSituationKind.BigLeadExtra;
            if (-d >= c.BigDeficit) return GoalSituationKind.BigDeficitConsolation;
            bool levelOrLead = d == 0 || d == 1;
            if (levelOrLead && f.Minute >= c.LateMinute) return GoalSituationKind.LateLeveler;
            if (d == 0 || (d == 1 && f.TrailedEarlier)) return GoalSituationKind.Leveler;
            return GoalSituationKind.Other;
        }

        public static CelebrationIntensity Intensity(GoalSituationKind kind, in GoalFacts f, in CelebrationPersona persona, CelebrationCatalog c, SeedRng rng)
        {
            CelebrationIntensity i;
            switch (kind)
            {
                case GoalSituationKind.OwnGoal: return CelebrationIntensity.Restrained;
                case GoalSituationKind.FormerClub: return CelebrationIntensity.Humble;
                case GoalSituationKind.BigLeadExtra: return CelebrationIntensity.Restrained;
                case GoalSituationKind.BigDeficitConsolation: return CelebrationIntensity.Restrained;
                case GoalSituationKind.LateLeveler: i = CelebrationIntensity.Explosive; break;
                case GoalSituationKind.Leveler: i = rng.Bernoulli(c.LevelerExplosiveShare) ? CelebrationIntensity.Explosive : CelebrationIntensity.Normal; break;
                default: i = PickOther(persona, c, rng); break;
            }
            if (persona.BigMatch && f.ImportantMatch && i < CelebrationIntensity.Explosive) i = i + 1;
            return i;
        }

        static CelebrationIntensity PickOther(in CelebrationPersona persona, CelebrationCatalog c, SeedRng rng)
        {
            System.Span<float> w = stackalloc float[CelebrationCatalog.IntensityCount];
            for (int i = 0; i < w.Length; i++)
            {
                float v = c.OtherIntensityWeights[i];
                for (int k = 0; k < CelebrationCatalog.PersonalityCount; k++)
                    if (persona.Has((PersonalityInput)k)) v *= c.Personality[k].Intensity[i];
                w[i] = v;
            }
            float sum = 0f;
            for (int i = 0; i < w.Length; i++) sum += w[i];
            if (!(sum > 0f)) return CelebrationIntensity.Normal;
            return (CelebrationIntensity)rng.PickWeighted(w);
        }
    }
}
