using RoadToPro.MatchEngine.UtilityAI;

namespace RoadToPro.MatchEngine.Match.Celebration
{
    /// <summary>
    /// 내 선수 개인 세리머니 설정 (specs/060 FR-30). 목적지 1개 + 마무리 동작 1개, 또는 자동(null/빈 값).
    /// 커리어 세이브(022)·선택 화면(037·038)은 범위 밖 — 경기 입력(<see cref="MatchSetup.PersonalCelebration"/>)으로만 받는다.
    /// </summary>
    public sealed class PersonalCelebration
    {
        /// <summary>동작 id (<c>060-celebrations.json</c> actions[].id). null 또는 빈 값이면 자동.</summary>
        public string ActionId { get; set; }
        /// <summary>목적지 종류. null이면 가중치 규칙.</summary>
        public CelebrationDestination? Destination { get; set; }

        public bool IsAuto => string.IsNullOrEmpty(ActionId);

        public PersonalCelebration Clone() => new PersonalCelebration { ActionId = ActionId, Destination = Destination };
    }

    /// <summary>
    /// 득점자 개성 입력 (FR-21). 002·003 연결 전 대체 입력: 성격은 <see cref="DecisionAttributes"/>(다혈질·침착성·리더십),
    /// 쇼맨십·이타·이기·빅매치는 버릇(<see cref="Habit"/>) 단계 &gt; 0. 능력치가 없으면(IsSet false) 모든 입력 꺼짐 → 가중치 1.0.
    /// </summary>
    public struct CelebrationPersona
    {
        /// <summary>켜진 <see cref="PersonalityInput"/> 비트.</summary>
        public int Mask;
        /// <summary>빅매치 체질 (중요 경기에서 강도 +1).</summary>
        public bool BigMatch;

        public bool Has(PersonalityInput i) => (Mask & (1 << (int)i)) != 0;

        public static readonly CelebrationPersona None = default;

        public static CelebrationPersona Of(in DecisionAttributes mind, PlayStyle style, CelebrationCatalog c)
        {
            var p = new CelebrationPersona();
            bool showman = style != null && style.HabitLevels[(int)Habit.Showman] > 0;
            if (showman) p.Mask |= 1 << (int)PersonalityInput.Showman;
            if (style != null && style.HabitLevels[(int)Habit.Altruist] > 0) p.Mask |= 1 << (int)PersonalityInput.Altruist;
            if (style != null && style.HabitLevels[(int)Habit.Egoist] > 0) p.Mask |= 1 << (int)PersonalityInput.Egoist;
            p.BigMatch = style != null && style.HabitLevels[(int)Habit.BigMatch] > 0;
            if (mind.IsSet)
            {
                if (mind.Temperament >= c.HighAttribute) p.Mask |= 1 << (int)PersonalityInput.Temperament;
                if (mind.Composure >= c.HighAttribute && !showman) p.Mask |= 1 << (int)PersonalityInput.Composed;
                if (mind.Leadership >= c.HighAttribute) p.Mask |= 1 << (int)PersonalityInput.Leader;
            }
            return p;
        }
    }

    /// <summary>골 하나의 상황 입력 (FR-20). 스코어는 골 반영 뒤 값.</summary>
    public struct GoalFacts
    {
        public bool OwnGoal;
        /// <summary>득점자의 이전 소속 클럽 = 상대 팀 (024·029 연결 전 플래그).</summary>
        public bool FormerClub;
        /// <summary>중요 경기 (024·025 연결 전 플래그).</summary>
        public bool ImportantMatch;
        public int ScoringAfter, ConcedingAfter;
        /// <summary>경기 시각 (분, 정수 내림).</summary>
        public int Minute;
        /// <summary>이 경기에서 득점 팀이 한 번이라도 뒤졌다 (역전골 판정).</summary>
        public bool TrailedEarlier;
        public bool HasAssist;
        /// <summary>득점 팀이 원정 (FR-23).</summary>
        public bool Away;
    }
}
