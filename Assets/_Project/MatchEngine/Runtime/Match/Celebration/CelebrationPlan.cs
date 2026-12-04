using RoadToPro.Core.Hashing;
using RoadToPro.Core.Math;
using RoadToPro.Core.Serialization;

namespace RoadToPro.MatchEngine.Match.Celebration
{
    /// <summary>세리머니 단계에서 선수가 맡는 역할 (specs/060 FR-10~54·92).</summary>
    public enum CelebrationRole : byte
    {
        None = 0,
        Scorer = 1,
        Joiner = 2,
        /// <summary>합류하지 않는 득점 팀 필드 선수: 걸어가며 박수 (FR-42).</summary>
        Applauder = 3,
        /// <summary>득점 팀 GK: 박스 안 주먹 (FR-43).</summary>
        TeamKeeper = 4,
        ConcedingKeeper = 5,
        ConcedingNear = 6,
        ConcedingCaptain = 7,
        ConcedingOther = 8,
        OwnGoalPlayer = 9,
        Consoler = 10,
        InjuryHelper = 11,
        /// <summary>부상 득점자 (FR-92): 세리머니 없음.</summary>
        InjuredScorer = 12,
    }

    /// <summary>선수 1명의 세리머니 지시. 시각은 골 순간 기준 초(시뮬 시각).</summary>
    public struct CelebrationAssignment
    {
        public CelebrationRole Role;
        /// <summary>득점자: 동작 순번, 실점 필드: <see cref="ConcedingReaction"/>, GK: 0 무릎·1 손 허리, 그 밖 0.</summary>
        public int Code;
        public bool HasVia;
        /// <summary>경유점 (골망 안 탈출·슬라이드 시작).</summary>
        public Vec2 Via;
        public Vec2 Target;
        /// <summary>이동 최고 속도 (m/s). 0이면 제자리.</summary>
        public float Speed;
        public float Start, Arrive, Apex;
        /// <summary>합류 순서 (0 = 첫 합류자), 그 밖 −1.</summary>
        public int Order;
        /// <summary>상호작용 상대 슬롯 (합류자 → 득점자, 위로 → 자책골 선수), 없으면 −1.</summary>
        public int Partner;

        public void AddTo(ref StableHasher h)
        {
            h.Add((byte)Role); h.Add(Code); h.Add(HasVia); h.Add(Via.X); h.Add(Via.Y); h.Add(Target.X); h.Add(Target.Y);
            h.Add(Speed); h.Add(Start); h.Add(Arrive); h.Add(Apex); h.Add(Order); h.Add(Partner);
        }

        public void Write(StateWriter w)
        {
            w.Write((byte)Role); w.Write(Code); w.Write(HasVia); w.Write(Via); w.Write(Target);
            w.Write(Speed); w.Write(Start); w.Write(Arrive); w.Write(Apex); w.Write(Order); w.Write(Partner);
        }

        public static CelebrationAssignment Read(StateReader r) => new CelebrationAssignment
        {
            Role = (CelebrationRole)r.ReadByte(), Code = r.ReadInt(), HasVia = r.ReadBool(), Via = r.ReadVec2(), Target = r.ReadVec2(),
            Speed = r.ReadFloat(), Start = r.ReadFloat(), Arrive = r.ReadFloat(), Apex = r.ReadFloat(), Order = r.ReadInt(), Partner = r.ReadInt(),
        };
    }

    /// <summary>
    /// 골 하나의 세리머니 계획 (specs/060 FR-63). 골 틱에 한 번 정해지고 단계 동안 바뀌지 않는다(골 취소 FR-96은 <see cref="Cancelled"/>).
    /// 재사용 버퍼 — 경기마다 하나.
    /// </summary>
    public sealed class CelebrationPlan
    {
        public bool Active;
        public bool Cancelled;
        public int GoalIndex;
        public int ScoringTeam;
        public int ScorerSlot;
        public int AssistSlot;
        public int OwnGoalSlot;
        public bool OwnGoal;
        public GoalSituationKind Situation;
        public CelebrationIntensity Intensity;
        public int Action;
        public CelebrationDestination Destination;
        public bool PersonalUsed, PersonalFallback;
        /// <summary>세리머니 단계 길이 (s)와 시각 비례 (FR-01: 단계 / 기준 7 s).</summary>
        public float Stage, Scale;
        /// <summary>추정 클로즈업 컷·세리머니 샷 시작 (s).</summary>
        public float CutTime, ShotStart;
        public int JoinerCount;
        public readonly CelebrationAssignment[] Slots = new CelebrationAssignment[Squad.Slots];

        public void Clear()
        {
            Active = false; Cancelled = false; GoalIndex = 0; ScoringTeam = -1; ScorerSlot = -1; AssistSlot = -1; OwnGoalSlot = -1; OwnGoal = false;
            Situation = 0; Intensity = 0; Action = -1; Destination = 0; PersonalUsed = false; PersonalFallback = false;
            Stage = 0f; Scale = 1f; CutTime = 0f; ShotStart = 0f; JoinerCount = 0;
            for (int i = 0; i < Slots.Length; i++) Slots[i] = new CelebrationAssignment { Order = -1, Partner = -1 };
        }

        public ulong Hash()
        {
            var h = StableHasher.Create();
            AddTo(ref h);
            return h.Value;
        }

        public void AddTo(ref StableHasher h)
        {
            h.Add(Active); h.Add(Cancelled); h.Add(GoalIndex); h.Add(ScoringTeam); h.Add(ScorerSlot); h.Add(AssistSlot); h.Add(OwnGoalSlot); h.Add(OwnGoal);
            h.Add((byte)Situation); h.Add((byte)Intensity); h.Add(Action); h.Add((byte)Destination); h.Add(PersonalUsed); h.Add(PersonalFallback);
            h.Add(Stage); h.Add(Scale); h.Add(CutTime); h.Add(ShotStart); h.Add(JoinerCount);
            for (int i = 0; i < Slots.Length; i++) Slots[i].AddTo(ref h);
        }

        public void Write(StateWriter w)
        {
            w.Write(Active); w.Write(Cancelled); w.Write(GoalIndex); w.Write(ScoringTeam); w.Write(ScorerSlot); w.Write(AssistSlot); w.Write(OwnGoalSlot); w.Write(OwnGoal);
            w.Write((byte)Situation); w.Write((byte)Intensity); w.Write(Action); w.Write((byte)Destination); w.Write(PersonalUsed); w.Write(PersonalFallback);
            w.Write(Stage); w.Write(Scale); w.Write(CutTime); w.Write(ShotStart); w.Write(JoinerCount);
            for (int i = 0; i < Slots.Length; i++) Slots[i].Write(w);
        }

        public void Read(StateReader r)
        {
            Active = r.ReadBool(); Cancelled = r.ReadBool(); GoalIndex = r.ReadInt(); ScoringTeam = r.ReadInt(); ScorerSlot = r.ReadInt(); AssistSlot = r.ReadInt(); OwnGoalSlot = r.ReadInt(); OwnGoal = r.ReadBool();
            Situation = (GoalSituationKind)r.ReadByte(); Intensity = (CelebrationIntensity)r.ReadByte(); Action = r.ReadInt(); Destination = (CelebrationDestination)r.ReadByte();
            PersonalUsed = r.ReadBool(); PersonalFallback = r.ReadBool();
            Stage = r.ReadFloat(); Scale = r.ReadFloat(); CutTime = r.ReadFloat(); ShotStart = r.ReadFloat(); JoinerCount = r.ReadInt();
            for (int i = 0; i < Slots.Length; i++) Slots[i] = CelebrationAssignment.Read(r);
        }
    }
}
