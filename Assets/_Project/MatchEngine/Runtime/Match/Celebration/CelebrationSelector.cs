using RoadToPro.Core.Random;

namespace RoadToPro.MatchEngine.Match.Celebration
{
    /// <summary>득점자 세리머니 선택 결과.</summary>
    public struct CelebrationChoice
    {
        public GoalSituationKind Situation;
        public CelebrationIntensity Intensity;
        /// <summary>마무리 동작 순번 (<see cref="CelebrationCatalog.Actions"/>).</summary>
        public int Action;
        public CelebrationDestination Destination;
        /// <summary>내 선수 개인 세리머니를 그대로 썼다 (FR-31).</summary>
        public bool PersonalUsed;
        /// <summary>개인 세리머니를 할 수 없어 같은 강도 대체 동작을 골랐다 (FR-32 진단).</summary>
        public bool PersonalFallback;
    }

    /// <summary>
    /// 강도 안 동작·목적지 가중 추첨 (specs/060 FR-14·21~23·30~33). 순서 고정: 강도 → 동작 → 목적지.
    /// 동작 가중치 = 1 × Π(켜진 개성 배수) × (같은 경기 직전 동작이면 반복 배수). 어시스트 없는 골은 어시스트 관련 0 (FR-22),
    /// 원정팀은 관중석 0 (FR-23 — 원정 응원석 위치는 044·045가 줄 때까지 없음). 버퍼는 미리 할당해 골당 할당 0.
    /// </summary>
    public sealed class CelebrationSelector
    {
        readonly CelebrationCatalog _c;
        readonly float[] _aw;
        readonly float[] _dw = new float[CelebrationCatalog.DestinationCount];

        public CelebrationSelector(CelebrationCatalog c)
        {
            _c = c;
            _aw = new float[c.Actions.Count];
        }

        public CelebrationCatalog Catalog => _c;

        /// <summary>상황·강도 (난수: 6·7순위일 때만 소비).</summary>
        public CelebrationChoice Situation(in GoalFacts f, in CelebrationPersona p, SeedRng rng)
        {
            var kind = GoalSituation.Classify(f, _c);
            return new CelebrationChoice { Situation = kind, Intensity = GoalSituation.Intensity(kind, f, p, _c, rng), Action = -1 };
        }

        /// <summary>
        /// 동작·목적지 (FR-21~23·30~33). <paramref name="excluded"/>는 동선 쪽이 불가능하다고 본 동작 비트(슬라이드 공간 없음 등).
        /// <paramref name="personal"/>은 내 선수일 때만 넘긴다(AI 선수는 null, FR-33).
        /// </summary>
        public CelebrationChoice Finish(CelebrationChoice s, in GoalFacts f, in CelebrationPersona p, PersonalCelebration personal,
            int previousAction, ulong excluded, SeedRng rng)
        {
            s.PersonalUsed = false;
            s.PersonalFallback = false;
            bool usePersonal = personal != null && !personal.IsAuto && s.Intensity >= CelebrationIntensity.Normal;
            int forced = -1;
            if (usePersonal)
            {
                int idx = _c.IndexOf(personal.ActionId);
                if (idx >= 0 && _c.Actions[idx].Personal && (excluded & (1UL << idx)) == 0 && (!_c.Actions[idx].NeedsAssist || f.HasAssist)) forced = idx;
                else s.PersonalFallback = true;
            }

            if (forced >= 0)
            {
                s.Action = forced;
                s.PersonalUsed = true;
            }
            else
            {
                s.Action = PickAction(s.Intensity, f, p, previousAction, excluded, rng);
            }

            var a = _c.Actions[s.Action];
            if (usePersonal && personal.Destination.HasValue && s.PersonalUsed && DestinationAllowed(personal.Destination.Value, f))
                s.Destination = personal.Destination.Value;
            else if (a.NeedsAssist) s.Destination = CelebrationDestination.Assister;
            else if (s.Intensity <= CelebrationIntensity.Restrained && a.Running) s.Destination = CelebrationDestination.Spot; // 박수 복귀: 자기 진영 쪽 걷기 (동선이 처리)
            else s.Destination = PickDestination(s.Intensity, f, p, rng);
            return s;
        }

        int PickAction(CelebrationIntensity intensity, in GoalFacts f, in CelebrationPersona p, int previousAction, ulong excluded, SeedRng rng)
        {
            float sum = 0f;
            for (int i = 0; i < _aw.Length; i++)
            {
                var a = _c.Actions[i];
                float w = 0f;
                if (a.Has(intensity) && (excluded & (1UL << i)) == 0 && (!a.NeedsAssist || f.HasAssist))
                {
                    w = 1f;
                    for (int k = 0; k < CelebrationCatalog.PersonalityCount; k++)
                        if (p.Has((PersonalityInput)k)) w *= _c.Personality[k].Action[i];
                    if (i == previousAction) w *= _c.RepeatFactor;
                    if (intensity == CelebrationIntensity.Restrained && _c.BigDeficitPreferred == i && f.ScoringAfter - f.ConcedingAfter <= -_c.BigDeficit) w *= _c.BigDeficitPreferredFactor;
                }
                _aw[i] = w;
                sum += w;
            }
            if (sum > 0f) return rng.PickWeighted(_aw);
            // 가중치가 전부 0 (제외·배수 0): 강도 안 첫 동작, 없으면 아무 제외 안 된 동작 — 데이터가 강도마다 동작을 보장한다(로드 검사)
            for (int i = 0; i < _aw.Length; i++)
                if (_c.Actions[i].Has(intensity) && (excluded & (1UL << i)) == 0 && (!_c.Actions[i].NeedsAssist || f.HasAssist)) return i;
            for (int i = 0; i < _aw.Length; i++)
                if (_c.Actions[i].Has(intensity)) return i;
            return 0;
        }

        bool DestinationAllowed(CelebrationDestination d, in GoalFacts f)
        {
            if (d == CelebrationDestination.Assister && !f.HasAssist) return false;
            if (d == CelebrationDestination.Stand && f.Away) return false;
            return true;
        }

        CelebrationDestination PickDestination(CelebrationIntensity intensity, in GoalFacts f, in CelebrationPersona p, SeedRng rng)
        {
            float sum = 0f;
            for (int k = 0; k < _dw.Length; k++)
            {
                float w = DestinationAllowed((CelebrationDestination)k, f) ? _c.DestinationWeights[(int)intensity][k] : 0f;
                for (int m = 0; m < CelebrationCatalog.PersonalityCount && w > 0f; m++)
                    if (p.Has((PersonalityInput)m)) w *= _c.Personality[m].Destination[k];
                _dw[k] = w;
                sum += w;
            }
            if (sum > 0f) return (CelebrationDestination)rng.PickWeighted(_dw);
            return intensity >= CelebrationIntensity.Normal ? CelebrationDestination.Corner : CelebrationDestination.Spot;
        }
    }
}
