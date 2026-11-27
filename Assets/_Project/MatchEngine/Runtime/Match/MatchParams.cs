using System;
using RoadToPro.Core.Time;
using RoadToPro.Core.Tuning;
using RoadToPro.MatchEngine.Match.Events;
using T = RoadToPro.MatchEngine.Match.MatchTuningIds;

namespace RoadToPro.MatchEngine.Match
{
    /// <summary>
    /// 경기 루프 파라미터 (specs/006). 정지 가산 계수(FR-20, 기본 0)와 대체 단계 값([대체], 디자인 값 아님).
    /// 시간 값은 결정 틱으로 바꿔 둔다.
    /// </summary>
    public sealed class MatchParams
    {
        /// <summary>요인별 가산 (틱). 인덱스는 <see cref="EventCodes"/>.Stop*.</summary>
        public readonly long[] StoppageCoefTicks = new long[EventCodes.StopKinds];

        public readonly long GoalCelebrationTicks, SubDelayTicks, RestartDelayTicks, KickoffDelayTicks, HoldTicks;
        public readonly float ShotRange, ShotProb, ShotSpeed, PassRange, PassExtraSpeed;
        public readonly float ClaimRadius, ClaimMaxZ, ClaimMaxSpeed, TackleRange, TackleProb;
        /// <summary>specs/086 FR-01 (Q1 ①): 재시작·킥오프 키커가 공을 잡을 수 있는 최고 속도 (m/s). 058 FR-08 공 멈춤 기준과 같은 값.</summary>
        public readonly float RestartTakeMaxSpeed;
        public readonly float ShapeShiftX, ShapeShiftY, PenaltyScoreProb, CarrySpeedRatio;
        /// <summary>specs/058 데드볼 이동: 세리머니 단계·재시작 대기 상한·재배치 대기 상한 (틱).</summary>
        public readonly long CelebrationTicks, RestartWaitMaxTicks, RelocateMaxWaitTicks;
        public readonly float ArriveRadius, ReturnSpeedMin, ReturnSpeedMax, RestartArriveRadius, RestartArriveShare, BallOutRelocate, WalkOffMargin;
        public readonly ulong Hash;

        MatchParams(TuningBundle t)
        {
            if (t == null) throw new ArgumentNullException(nameof(t));
            StoppageCoefTicks[EventCodes.StopGoal] = Ticks(t.Get(T.CoefGoal));
            StoppageCoefTicks[EventCodes.StopSubstitution] = Ticks(t.Get(T.CoefSubstitution));
            StoppageCoefTicks[EventCodes.StopInjury] = Ticks(t.Get(T.CoefInjury));
            StoppageCoefTicks[EventCodes.StopVar] = Ticks(t.Get(T.CoefVar));
            StoppageCoefTicks[EventCodes.StopCard] = Ticks(t.Get(T.CoefCard));
            StoppageCoefTicks[EventCodes.StopDissent] = Ticks(t.Get(T.CoefDissent));
            GoalCelebrationTicks = Ticks(t.Get(T.GoalCelebration));
            SubDelayTicks = Ticks(t.Get(T.SubDelay));
            RestartDelayTicks = Ticks(t.Get(T.RestartDelay));
            KickoffDelayTicks = Ticks(t.Get(T.KickoffDelay));
            HoldTicks = Ticks(t.Get(T.HoldTime));
            ShotRange = t.Get(T.ShotRange);
            ShotProb = t.Get(T.ShotProb);
            ShotSpeed = t.Get(T.ShotSpeed);
            PassRange = t.Get(T.PassRange);
            PassExtraSpeed = t.Get(T.PassExtraSpeed);
            ClaimRadius = t.Get(T.ClaimRadius);
            RestartTakeMaxSpeed = t.Get(T.RestartTakeMaxSpeed);
            ClaimMaxZ = t.Get(T.ClaimMaxZ);
            ClaimMaxSpeed = t.Get(T.ClaimMaxSpeed);
            TackleRange = t.Get(T.TackleRange);
            TackleProb = t.Get(T.TackleProb);
            ShapeShiftX = t.Get(T.ShapeShiftX);
            ShapeShiftY = t.Get(T.ShapeShiftY);
            PenaltyScoreProb = t.Get(T.PenaltyScoreProb);
            CarrySpeedRatio = t.Get(T.CarrySpeedRatio);
            RestartWaitMaxTicks = Ticks(t.Get(T.RestartWaitMax));
            CelebrationTicks = Ticks(t.Get(T.DbGoalCelebration));
            ArriveRadius = t.Get(T.DbArriveRadius);
            ReturnSpeedMin = t.Get(T.DbReturnSpeedMin);
            ReturnSpeedMax = t.Get(T.DbReturnSpeedMax);
            RestartArriveRadius = t.Get(T.DbRestartArriveRadius);
            RestartArriveShare = t.Get(T.DbRestartArriveShare);
            BallOutRelocate = t.Get(T.DbBallOutRelocate);
            RelocateMaxWaitTicks = Ticks(t.Get(T.DbRelocateMaxWait));
            WalkOffMargin = t.Get(T.DbWalkOffMargin);
            Hash = t.Hash;
        }

        public static MatchParams Create(TuningBundle t) => new MatchParams(t);

        static long Ticks(float seconds) => (long)Math.Round(seconds * SimClock.TicksPerSecond, MidpointRounding.AwayFromZero);
    }

    /// <summary>경기 엔진 튜닝 묶음: 공(004)·운동(005)·경기(006). 피치 크기·표면은 경기 설정에서 온다.</summary>
    public sealed class MatchTuning
    {
        public readonly TuningBundle Ball;
        public readonly TuningBundle Kinematics;
        public readonly TuningBundle Match;
        /// <summary>팀 형태 데이터 (specs/009). 전술을 쓰는 경기에만 필요하다.</summary>
        public readonly Tactics.ShapeData Shape;
        /// <summary>시나리오 데이터 (specs/013). 전술을 쓰는 경기에서만 쓰고, 없으면 대체 단계 그대로다.</summary>
        public readonly Scenarios.ScenarioData Scenario;
        /// <summary>골키퍼 튜닝 (specs/011, Data/tuning/goalkeeper.json). 없으면 코드 기본값(<see cref="RoadToPro.MatchEngine.Goalkeeper.GoalkeeperParams.Defaults"/>, 파일 기본값과 같음).</summary>
        public readonly TuningBundle Goalkeeper;
        /// <summary>판단 AI 튜닝 (specs/010, Data/tuning/decision.json). 없으면 코드 기본값(<see cref="RoadToPro.MatchEngine.UtilityAI.DecisionParams.Defaults"/>).</summary>
        public readonly TuningBundle Decision;
        /// <summary>액션 모델 튜닝 (specs/008, Data/tuning/action.json). 없으면 코드 기본값(<see cref="RoadToPro.MatchEngine.Actions.ActionParams.Defaults"/>).</summary>
        public readonly TuningBundle Action;
        /// <summary>골 세리머니 데이터 (specs/060, Data/celebration/060-celebrations.json). 없으면 058 대체 동작(득점자만 코너로 조깅).</summary>
        public readonly Celebration.CelebrationCatalog Celebration;

        public MatchTuning(TuningBundle ball, TuningBundle kinematics, TuningBundle match, Tactics.ShapeData shape = null, Scenarios.ScenarioData scenario = null,
            TuningBundle goalkeeper = null, TuningBundle decision = null, TuningBundle action = null, Celebration.CelebrationCatalog celebration = null)
        {
            Celebration = celebration;
            Decision = decision;
            Action = action;
            Shape = shape;
            Scenario = scenario;
            Goalkeeper = goalkeeper;
            Ball = ball ?? throw new ArgumentNullException(nameof(ball));
            Kinematics = kinematics ?? throw new ArgumentNullException(nameof(kinematics));
            Match = match ?? throw new ArgumentNullException(nameof(match));
        }

        /// <summary>세 묶음 해시를 합친 튜닝 해시 (FR-10·40, 001 FR-81).</summary>
        public ulong Hash
        {
            get
            {
                var h = Core.Hashing.StableHasher.Create();
                h.Add(Ball.Hash);
                h.Add(Kinematics.Hash);
                h.Add(Match.Hash);
                if (Shape != null) { h.Add(Shape.Tuning.Hash); h.Add(Shape.Formations.Hash); }
                if (Scenario != null) { h.Add(Scenario.Tuning.Hash); h.Add(Scenario.Library.Hash); }
                if (Goalkeeper != null) h.Add(Goalkeeper.Hash);
                if (Decision != null) h.Add(Decision.Hash);
                if (Action != null) h.Add(Action.Hash);
                if (Celebration != null) h.Add(Celebration.Hash);
                return h.Value;
            }
        }
    }
}
