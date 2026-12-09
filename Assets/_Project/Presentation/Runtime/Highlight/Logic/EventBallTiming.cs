using RoadToPro.MatchEngine.Match.Events;

namespace RoadToPro.Presentation.Highlight.Logic
{
    /// <summary>
    /// specs/092 FR-01·02: 액션 이벤트의 공 위치(SimEvent X·Y·Z)가 서브스텝 시작 공인지 끝 공인지 — 접촉 시각을 공 위치에 맞춘다.
    /// 시뮬 물리 단계 순서(PhysicsStage.Execute): 서브스텝 시작 → 킥·태클 예약 접촉 → 선수 이동 → 드리블 터치 → 공 적분
    /// → 슛 블록 · 공중볼·헤더 · GK 선방·캐치 · 수신·가로채기 · 몸싸움 → 서브스텝 끝. 표는 실측(EventBallTimingTests, 092 T01)으로 정했다.
    /// </summary>
    public static class EventBallTiming
    {
        public enum At : byte { Unknown, SubstepStart, SubstepEnd }

        /// <summary>
        /// 실측(시드 7400~7403, 092 T01): 킥 예약 접촉(발·손 패스·크로스·슈팅·클리어, 배급, 태클)은 시작 공,
        /// 공 적분 뒤 판정(받기·가로채기·볼 회수·헤더·GK 선방·캐치·펀칭·쳐내기·스마더·슛 블록·몸싸움)은 끝 공. 머리 접촉은 공중볼 단계라 종류와 무관하게 끝.
        /// 공 접촉이 아니거나 출처 단계가 여럿인 종류(골·파울·재시작·선수 접촉 등)는 Unknown — 시각을 바꾸지 않는다.
        /// </summary>
        public static At Of(SimEventKind kind, BodyPart part)
        {
            if (part == BodyPart.Head) return At.SubstepEnd;
            switch (kind)
            {
                case SimEventKind.Pass:
                case SimEventKind.Cross:
                case SimEventKind.Shot:
                case SimEventKind.Clearance:
                case SimEventKind.Tackle:
                case SimEventKind.Distribution:
                    return At.SubstepStart;
                case SimEventKind.PassReceived:
                case SimEventKind.Interception:
                case SimEventKind.Header:
                case SimEventKind.Save:
                case SimEventKind.Catch:
                case SimEventKind.Punch:
                case SimEventKind.Parry:
                case SimEventKind.Smother:
                case SimEventKind.Block:
                case SimEventKind.Duel:
                    return At.SubstepEnd;
                case SimEventKind.BallRecovered:
                    // 부위 없는 회수(070 드리블 이격 중 탈취·GK 회수)는 서브스텝 시작 공에서 잡는다(094 T05 — 전에는 굴림 예정 위치에 놓고 같은 서브스텝에 다시 옮겨 기록 공과 어긋났다)
                    return part == BodyPart.None ? At.SubstepStart : At.SubstepEnd;
                default:
                    return At.Unknown;
            }
        }

        /// <summary>
        /// 092 T03a: 이벤트 X·Y·Z가 접촉 공 위치가 아닌 액션 이벤트 — 재생은 그 시각 기록 공을 쓴다.
        /// ① 판정 단계 이벤트(서브스텝 없음, TickStart): 테이크온(Dribble — 선수 위치 m, 010 ResolveTakeOn)·테이크온 탈취 태클/볼 회수(수비수 위치, 070 DuelSystem).
        /// ② 부위 없는 볼 회수(BallRecovered None, 070 드리블 이격 중 탈취·GK 회수): 발·손 접촉 동작이 없는 소유 이전이라 화면 공은 그 시각 기록 공을 따른다
        /// (094 T05부터 이벤트 공 = 서브스텝 시작 공으로 궤적 위지만, 접촉 키로 쓰면 앞 드리블 터치와 짧은 간격 보정 차가 생긴다 — 094 T07 측정 1건).
        /// </summary>
        public static bool BallPosIsContact(SimEventKind kind, BodyPart part, sbyte substep) =>
            substep >= 0 && substep < SimEvent.TickEnd && kind != SimEventKind.Dribble && !(kind == SimEventKind.BallRecovered && part == BodyPart.None);

        /// <summary>이벤트 공 위치가 속한 시각의 서브스텝 시작 대비 오프셋 (s). 끝이면 서브스텝 하나(0.01 s).</summary>
        public static double Offset(SimEventKind kind, BodyPart part) => Of(kind, part) == At.SubstepEnd ? 0.01d : 0d;
    }
}
