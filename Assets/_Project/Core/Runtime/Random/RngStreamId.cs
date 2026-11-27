namespace RoadToPro.Core.Random
{
    /// <summary>
    /// 서브시스템별 RNG 스트림 id (specs/001 FR-30·35). **번호는 세이브·리플레이 재현에 들어가므로 절대 바꾸지 않는다.**
    /// 새 스트림은 빈 번호를 새로 쓴다. 1~99 경기, 100~ 커리어·월드.
    /// </summary>
    public enum RngStreamId : ulong
    {
        PhysicsNoise = 1,
        PlayerDecision = 2,
        Referee = 3,
        Injury = 4,
        ScenarioSelect = 5,
        Highlight = 6,
        MatchForm = 7,
        /// <summary>경기 진행: 동전 던지기, 대체 단계 무작위 (specs/006).</summary>
        MatchFlow = 8,
        /// <summary>팀 형태: 슬롯 추종·라인 일체성 오차 (specs/009).</summary>
        TeamShape = 9,
        /// <summary>골키퍼: 위치 오차 재추첨·선방 처리·GK 행동 선택 (specs/011).</summary>
        Goalkeeper = 10,
        /// <summary>액션 실행: 킥 오차·수신 컨트롤 판정·첫 터치 (specs/008 FR-61).</summary>
        Action = 11,
        /// <summary>골 세리머니 선택: 하위 id = 경기 내 골 순번 (specs/060 FR-60). 경기 진행 흐름과 분리.</summary>
        Celebration = 12,

        CareerWeek = 101,
        CareerEvents = 102,
        WorldGen = 103,
    }
}
