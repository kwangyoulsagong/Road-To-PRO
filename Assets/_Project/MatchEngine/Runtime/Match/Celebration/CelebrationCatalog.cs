using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using RoadToPro.Core.Hashing;
using RoadToPro.Core.Serialization;

namespace RoadToPro.MatchEngine.Match.Celebration
{
    /// <summary>세리머니 강도 (specs/060 FR-20). 값이 클수록 큰 반응. 순서가 가중 추첨 순서다.</summary>
    public enum CelebrationIntensity : byte
    {
        Humble = 0,
        Restrained = 1,
        Normal = 2,
        Explosive = 3,
    }

    /// <summary>득점자 달려가기 목적지 종류 (FR-10).</summary>
    public enum CelebrationDestination : byte
    {
        Corner = 0,
        Stand = 1,
        Bench = 2,
        Assister = 3,
        Spot = 4,
    }

    /// <summary>실점 팀 필드 선수 반응 (FR-51).</summary>
    public enum ConcedingReaction : byte
    {
        Dejected = 0,
        HandsHips = 1,
        Kneel = 2,
        HeadHands = 3,
    }

    /// <summary>개성 입력 (FR-21 표의 행).</summary>
    public enum PersonalityInput : byte
    {
        Showman = 0,
        Temperament = 1,
        Composed = 2,
        Leader = 3,
        Altruist = 4,
        Egoist = 5,
    }

    /// <summary>세리머니 데이터 오류 — 로드 실패 (FR-70·71, AC-09).</summary>
    public sealed class CelebrationDataException : Exception
    {
        public CelebrationDataException(string message) : base(message) { }
    }

    /// <summary>득점자 마무리 동작 1개 (FR-12).</summary>
    public sealed class CelebrationAction
    {
        public readonly string Id;
        public readonly int Index;
        /// <summary>강도 비트 (1 &lt;&lt; <see cref="CelebrationIntensity"/>).</summary>
        public readonly int IntensityMask;
        public readonly string Clip;
        /// <summary>무릎 슬라이드 미끄럼 길이 (m). 0이면 슬라이드 아님.</summary>
        public readonly float SlideMin, SlideMax;
        /// <summary>달리며 하는 동작 (하체는 055 보법, FR-83).</summary>
        public readonly bool Running;
        /// <summary>어시스트가 있어야 고를 수 있다 (FR-22).</summary>
        public readonly bool NeedsAssist;
        /// <summary>내 선수 개인 세리머니로 지정할 수 있다 (FR-30: 보통·폭발).</summary>
        public readonly bool Personal;

        internal CelebrationAction(string id, int index, int mask, string clip, float slideMin, float slideMax, bool running, bool needsAssist, bool personal)
        {
            Id = id; Index = index; IntensityMask = mask; Clip = clip; SlideMin = slideMin; SlideMax = slideMax;
            Running = running; NeedsAssist = needsAssist; Personal = personal;
        }

        public bool Has(CelebrationIntensity i) => (IntensityMask & (1 << (int)i)) != 0;
        public bool IsSlide => SlideMax > 0f;
    }

    /// <summary>개성 입력 하나의 배수 (FR-21). 인덱스는 동작·목적지·강도 순번.</summary>
    public sealed class PersonalityModifier
    {
        public readonly PersonalityInput Input;
        public readonly float[] Action;
        public readonly float[] Destination = new float[CelebrationCatalog.DestinationCount];
        public readonly float[] Intensity = new float[CelebrationCatalog.IntensityCount];

        internal PersonalityModifier(PersonalityInput input, int actions)
        {
            Input = input;
            Action = new float[actions];
            for (int i = 0; i < Action.Length; i++) Action[i] = 1f;
            for (int i = 0; i < Destination.Length; i++) Destination[i] = 1f;
            for (int i = 0; i < Intensity.Length; i++) Intensity[i] = 1f;
        }
    }

    /// <summary>
    /// 세리머니 데이터 (specs/060, <c>Data/celebration/060-celebrations.json</c>). 레퍼토리·강도표·가중치·합류자 수·시각 값을 한 곳에서 읽는다.
    /// 검토 표시(<c>reviewedGeneric</c>) 없는 동작, 금지 id(셔츠 벗기), 중복 id, 강도별 동작 0개, 가중치 합 0은 로드 실패다 (FR-70·71, AC-09).
    /// 불변 객체 — 경기 여러 개가 공유한다.
    /// </summary>
    public sealed class CelebrationCatalog
    {
        public const int IntensityCount = 4, DestinationCount = 5, ReactionCount = 4, PersonalityCount = 6;

        // 시각 (s) — FR-01~05
        public float StageBase { get; private set; }
        public float ReactMax { get; private set; }
        public float PreCutMoveMax { get; private set; }
        public float NetHold { get; private set; }
        public float NoNetCut { get; private set; }
        public float Closeup { get; private set; }
        public float ApexEndMargin { get; private set; }
        public float FirstJoinAfterShot { get; private set; }
        public float LastJoinEndMargin { get; private set; }
        public float BlendOut { get; private set; }
        /// <summary>그물 첫 접촉 최대 지연 — 클로즈업 컷 추정 (059 FR-30: 첫 접촉 t_g + 0.1~0.3 s).</summary>
        public float NetContactMax { get; private set; }
        /// <summary>정점 목표 = 세리머니 샷 시작 + 이 값.</summary>
        public float ApexAfterShot { get; private set; }
        /// <summary>넘어진 득점자가 일어나는 시간 (FR-91).</summary>
        public float GetUp { get; private set; }
        /// <summary>첫 합류 목표를 상한(샷 시작 + 1 s)보다 이만큼 앞당긴다 — 시뮬 도착 지연 여유.</summary>
        public float JoinLead { get; private set; }
        public float SlideRunUp { get; private set; }
        /// <summary>계획용 가속·감속 (m/s², 도착 시각 추정 — 005 운동학 평균보다 보수적으로).</summary>
        public float PlanAccel { get; private set; }
        public float PlanDecel { get; private set; }
        /// <summary>계획 속도 여유 배수 (도착 시각에 필요한 속도 × 이 값, 달리기 상한까지).</summary>
        public float SpeedMargin { get; private set; }
        /// <summary>벤치 쪽 터치라인 (시뮬 y), 팀별 벤치 중심 x (중앙선 기준).</summary>
        public float BenchSideY { get; private set; }
        public readonly float[] BenchCenterX = new float[2];
        /// <summary>골문 반폭·페널티 박스 깊이·반폭 (m, 044·규칙 치수 — 피치 정의에 없어 여기 둔다).</summary>
        public float GoalHalfWidth { get; private set; }
        public float PenaltyDepth { get; private set; }
        public float PenaltyHalfWidth { get; private set; }

        // 시뮬 동선 보조 값 (결정론 리뷰 M3: 코드 상수를 데이터로)
        public float[] RingAngles { get; private set; }
        public float DefaultLeadership { get; private set; }
        public float StopMargin { get; private set; }
        public float JoinStandExtra { get; private set; }
        /// <summary>합류자가 곁에 서는 득점자 속도 상한 (m/s). 이보다 빠르면 나란히 따라간다 — 서 있는 합류자를 득점자가 밀고 가지 않게.</summary>
        public float JoinPartnerStill { get; private set; }
        /// <summary>득점자가 달리는 동안 따라가는 합류자와 득점자 사이 최소 간격 (m) — 달리기 팔 흔들기가 서로 몸에 들어가지 않게 (T10b).</summary>
        public float FollowGap { get; private set; }
        /// <summary>합류자 감속 상한에 쓰는 선수 감속 한계 비율 (운동학 Arrive와 같은 여유, T10b).</summary>
        public float BrakeShare { get; private set; }
        public float InterceptMinSpeed { get; private set; }
        public float InterceptMaxLead { get; private set; }
        public float MinTimeLeft { get; private set; }
        public float ViaRadius { get; private set; }
        public float ArriveRadius { get; private set; }
        public float AwayStep { get; private set; }
        public float KeepOutBuffer { get; private set; }
        public float KeepOutRingExtra { get; private set; }
        public float AssisterMeet { get; private set; }
        public float InGoalDepth { get; private set; }
        public float GoalExit { get; private set; }
        public float PostMargin { get; private set; }
        public float JoinGap { get; private set; }
        public float ConsoleDistance { get; private set; }
        public float HelperDistance { get; private set; }
        public float KeeperJogDistance { get; private set; }
        public float ApplaudStopExtra { get; private set; }
        /// <summary>FR-41: 포옹 무리(득점자·합류자) 최소 중심 간격 (m) — 005 몸 분리(0.84 m) 대신.</summary>
        public float EmbraceContact { get; private set; }
        /// <summary>T10b ③: 곁에 선 합류자끼리 무리 간격보다 좁으면 득점자 둘레로 비키는 반걸음 (m).</summary>
        public float BesideStep { get; private set; }

        // 이동 — FR-11·40
        public float RunCap { get; private set; }
        public float RunSpeed { get; private set; }
        public float JogSpeed { get; private set; }
        public float WalkSpeed { get; private set; }
        public float FinishEntry { get; private set; }

        // 목적지 — FR-10
        public readonly float[] DestinationInset = new float[DestinationCount];
        public float SpotMaxMove { get; private set; }
        /// <summary>[강도][목적지] 기본 가중치.</summary>
        public readonly float[][] DestinationWeights = NewGrid(IntensityCount, DestinationCount);

        // 동작 — FR-12
        public IReadOnlyList<CelebrationAction> Actions => _actions;
        readonly List<CelebrationAction> _actions = new List<CelebrationAction>();

        // 상황 — FR-20
        public int BigLead { get; private set; }
        public int BigDeficit { get; private set; }
        public int LateMinute { get; private set; }
        public float LevelerExplosiveShare { get; private set; }
        /// <summary>"그 밖의 골" 강도 가중치 [강도] (FR-20 우선순위 7).</summary>
        public readonly float[] OtherIntensityWeights = new float[IntensityCount];
        public int BigDeficitPreferred { get; private set; } = -1;
        /// <summary>큰 점수 차 만회골에서 선호 동작(박수 복귀) 가중 배수 (FR-20 우선순위 4).</summary>
        public float BigDeficitPreferredFactor { get; private set; } = 1f;

        // 개성 — FR-21
        public float HighAttribute { get; private set; }
        public float LowAttribute { get; private set; }
        public readonly PersonalityModifier[] Personality = new PersonalityModifier[PersonalityCount];
        public float RepeatFactor { get; private set; }

        // 동료 — FR-40~44
        /// <summary>[강도] 합류자 수 최소·최대.</summary>
        public readonly int[] JoinersMin = new int[IntensityCount], JoinersMax = new int[IntensityCount];
        public float Reach { get; private set; }
        public float RingMin { get; private set; }
        public float RingMax { get; private set; }
        /// <summary>합류 원 반지름 — 계획 자리(계획기)와 실행 중 자리(T10b)가 같은 값을 쓴다 (결정론 리뷰 T10b L3).</summary>
        public float JoinRing => 0.5f * (RingMin + RingMax);
        public float HandContact { get; private set; }
        public float ApproachWalkMin { get; private set; }
        public float ApproachWalkMax { get; private set; }
        public float DeepDefenderX { get; private set; }

        // 실점 팀 — FR-50~54
        public int ConcedingNearMin { get; private set; }
        public int ConcedingNearMax { get; private set; }
        public float CaptainCheer { get; private set; }
        public float KeepOut { get; private set; }
        /// <summary>[강도][반응] 가중치.</summary>
        public readonly float[][] ReactionWeights = NewGrid(IntensityCount, ReactionCount);
        public float KeeperKneel { get; private set; }
        public float KeeperHandsHips { get; private set; }
        public int OwnGoalConsolers { get; private set; }

        // 부상·경계 — FR-92·93·90
        public int InjuryHelpersMin { get; private set; }
        public int InjuryHelpersMax { get; private set; }
        public float BoundsOutside { get; private set; }
        public float BoundsStructure { get; private set; }
        public float PostClearance { get; private set; }

        // 보조 클립 이름 (3D 매핑용, FR-81)
        public string ClipJoinerHug { get; private set; }
        public string ClipScorerHug { get; private set; }
        public string ClipHighFive { get; private set; }
        public string ClipWalkClap { get; private set; }
        public string ClipTeamKeeper { get; private set; }
        public string ClipEncourage { get; private set; }
        public string ClipKeeperRetrieve { get; private set; }
        public readonly string[] ReactionClips = new string[ReactionCount];

        public ulong Hash { get; private set; }

        CelebrationCatalog() { }

        public int IndexOf(string actionId)
        {
            for (int i = 0; i < _actions.Count; i++) if (_actions[i].Id == actionId) return i;
            return -1;
        }

        public static CelebrationCatalog LoadFile(string path) => Parse(File.ReadAllText(path));

        public static CelebrationCatalog Parse(string json)
        {
            object root;
            try { root = JsonReader.Parse(json); }
            catch (JsonException e) { throw new CelebrationDataException("JSON 오류: " + e.Message); }
            var o = Obj(root, "최상위");
            var c = new CelebrationCatalog();
            c.Read(o);
            c.Validate();
            c.Hash = c.ComputeHash();
            return c;
        }

        void Read(JsonObject o)
        {
            var t = Obj(Req(o, "timing"), "timing");
            StageBase = Pos(t, "stageBase"); ReactMax = NonNeg(t, "reactMax"); PreCutMoveMax = NonNeg(t, "preCutMoveMax");
            NetHold = NonNeg(t, "netHold"); NoNetCut = NonNeg(t, "noNetCut"); Closeup = NonNeg(t, "closeup");
            ApexEndMargin = NonNeg(t, "apexEndMargin"); FirstJoinAfterShot = NonNeg(t, "firstJoinAfterShot");
            LastJoinEndMargin = NonNeg(t, "lastJoinEndMargin"); BlendOut = NonNeg(t, "blendOut");
            NetContactMax = NonNeg(t, "netContactMax"); ApexAfterShot = NonNeg(t, "apexAfterShot"); GetUp = NonNeg(t, "getUp"); JoinLead = NonNeg(t, "joinLead");

            var m = Obj(Req(o, "movement"), "movement");
            RunCap = Pos(m, "runCap"); RunSpeed = Pos(m, "runSpeed"); JogSpeed = Pos(m, "jogSpeed"); WalkSpeed = Pos(m, "walkSpeed");
            FinishEntry = NonNeg(m, "finishEntry"); SlideRunUp = NonNeg(m, "slideRunUp");
            PlanAccel = Pos(m, "planAccel"); PlanDecel = Pos(m, "planDecel"); SpeedMargin = Pos(m, "speedMargin");

            var g = Obj(Req(o, "geometry"), "geometry");
            BenchSideY = NonNeg(g, "benchSideY");
            var bc = Arr(Req(g, "benchCenterX"), "geometry.benchCenterX");
            if (bc.Count != 2) throw new CelebrationDataException("benchCenterX는 [홈, 원정]");
            BenchCenterX[0] = Num(bc[0], "benchCenterX"); BenchCenterX[1] = Num(bc[1], "benchCenterX");
            GoalHalfWidth = Pos(g, "goalHalfWidth"); PenaltyDepth = Pos(g, "penaltyDepth"); PenaltyHalfWidth = Pos(g, "penaltyHalfWidth");

            var mo = Obj(Req(o, "motion"), "motion");
            var ra = Arr(Req(mo, "ringAngles"), "motion.ringAngles");
            if (ra.Count == 0) throw new CelebrationDataException("ringAngles 비어 있음");
            RingAngles = new float[ra.Count];
            for (int i = 0; i < ra.Count; i++) RingAngles[i] = Num(ra[i], "ringAngles");
            DefaultLeadership = NonNeg(mo, "defaultLeadership"); StopMargin = NonNeg(mo, "stopMargin"); JoinStandExtra = NonNeg(mo, "joinStandExtra"); JoinPartnerStill = NonNeg(mo, "joinPartnerStill"); FollowGap = NonNeg(mo, "followGap"); BrakeShare = Pos(mo, "brakeShare");
            InterceptMinSpeed = NonNeg(mo, "interceptMinSpeed"); InterceptMaxLead = NonNeg(mo, "interceptMaxLead"); MinTimeLeft = Pos(mo, "minTimeLeft");
            ViaRadius = Pos(mo, "viaRadius"); ArriveRadius = Pos(mo, "arriveRadius"); AwayStep = Pos(mo, "awayStep");
            KeepOutBuffer = NonNeg(mo, "keepOutBuffer"); KeepOutRingExtra = NonNeg(mo, "keepOutRingExtra"); AssisterMeet = Unit(mo, "assisterMeet");
            InGoalDepth = NonNeg(mo, "inGoalDepth"); GoalExit = Pos(mo, "goalExit"); PostMargin = NonNeg(mo, "postMargin");
            JoinGap = NonNeg(mo, "joinGap"); ConsoleDistance = Pos(mo, "consoleDistance"); HelperDistance = Pos(mo, "helperDistance");
            KeeperJogDistance = NonNeg(mo, "keeperJogDistance"); ApplaudStopExtra = NonNeg(mo, "applaudStopExtra");
            EmbraceContact = Pos(mo, "embraceContact"); BesideStep = Pos(mo, "besideStep");

            var dests = Arr(Req(o, "destinations"), "destinations");
            var seen = new bool[DestinationCount];
            foreach (var d in dests)
            {
                var dj = Obj(d, "destinations[]");
                int k = DestinationIndex(Str(dj, "id"));
                if (seen[k]) throw new CelebrationDataException("목적지 id 중복: " + Str(dj, "id"));
                seen[k] = true;
                if (dj.TryGet("inset", out _)) DestinationInset[k] = NonNeg(dj, "inset");
                if (k == (int)CelebrationDestination.Spot) SpotMaxMove = NonNeg(dj, "maxMove");
            }
            for (int k = 0; k < DestinationCount; k++)
                if (!seen[k]) throw new CelebrationDataException("목적지 없음: " + ((CelebrationDestination)k).ToString());

            var dw = Obj(Req(o, "destinationWeights"), "destinationWeights");
            for (int i = 0; i < IntensityCount; i++)
            {
                var row = Obj(Req(dw, IntensityName(i)), "destinationWeights." + IntensityName(i));
                for (int k = 0; k < DestinationCount; k++) DestinationWeights[i][k] = NonNeg(row, DestinationName(k));
            }

            var acts = Arr(Req(o, "actions"), "actions");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var a in acts)
            {
                var aj = Obj(a, "actions[]");
                var id = Str(aj, "id");
                if (!ids.Add(id)) throw new CelebrationDataException("동작 id 중복: " + id);
                if (!Bool(aj, "reviewedGeneric", false)) throw new CelebrationDataException("일반 동작 검토 표시 없음 (FR-70): " + id);
                int mask = 0;
                foreach (var iv in Arr(Req(aj, "intensities"), id + ".intensities")) mask |= 1 << IntensityIndex(StrValue(iv, id + ".intensities"));
                if (mask == 0) throw new CelebrationDataException("강도 없음: " + id);
                var clip = Str(aj, "clip");
                if (clip.Length == 0) throw new CelebrationDataException("클립 없음: " + id);
                float s0 = 0f, s1 = 0f;
                if (aj.TryGet("slide", out var sv))
                {
                    var sa = Arr(sv, id + ".slide");
                    if (sa.Count != 2) throw new CelebrationDataException("slide는 [최소, 최대]: " + id);
                    s0 = Num(sa[0], id + ".slide"); s1 = Num(sa[1], id + ".slide");
                    if (s0 <= 0f || s1 < s0) throw new CelebrationDataException("slide 범위 오류: " + id);
                }
                bool personal = Bool(aj, "personal", false);
                if (personal && (mask & ((1 << (int)CelebrationIntensity.Normal) | (1 << (int)CelebrationIntensity.Explosive))) == 0)
                    throw new CelebrationDataException("개인 세리머니는 보통·폭발 동작만 (FR-30): " + id);
                _actions.Add(new CelebrationAction(id, _actions.Count, mask, clip, s0, s1, Bool(aj, "running", false), Bool(aj, "needsAssist", false), personal));
            }
            if (o.TryGet("forbiddenIds", out var fv))
                foreach (var f in Arr(fv, "forbiddenIds"))
                {
                    var fid = StrValue(f, "forbiddenIds");
                    if (ids.Contains(fid)) throw new CelebrationDataException("금지 동작이 레퍼토리에 있음 (FR-71): " + fid);
                }

            var s = Obj(Req(o, "situations"), "situations");
            BigLead = Int(s, "bigLead"); BigDeficit = Int(s, "bigDeficit"); LateMinute = Int(s, "lateMinute");
            LevelerExplosiveShare = Unit(s, "levelerExplosiveShare");
            var ow = Obj(Req(s, "otherIntensityWeights"), "otherIntensityWeights");
            for (int i = 0; i < IntensityCount; i++) OtherIntensityWeights[i] = ow.TryGet(IntensityName(i), out _) ? NonNeg(ow, IntensityName(i)) : 0f;
            if (s.TryGet("bigDeficitPreferred", out var bp))
            {
                BigDeficitPreferred = IndexOf(StrValue(bp, "bigDeficitPreferred"));
                if (BigDeficitPreferred < 0) throw new CelebrationDataException("bigDeficitPreferred 동작 없음");
                BigDeficitPreferredFactor = Pos(s, "bigDeficitPreferredFactor");
            }

            var p = Obj(Req(o, "personality"), "personality");
            HighAttribute = NonNeg(p, "highAttribute"); LowAttribute = NonNeg(p, "lowAttribute");
            for (int i = 0; i < PersonalityCount; i++) Personality[i] = new PersonalityModifier((PersonalityInput)i, _actions.Count);
            foreach (var pi in Arr(Req(p, "inputs"), "personality.inputs"))
            {
                var pj = Obj(pi, "personality.inputs[]");
                var mod = Personality[PersonalityIndex(Str(pj, "id"))];
                ReadMultipliers(pj, "more", mod);
                ReadMultipliers(pj, "less", mod);
            }
            RepeatFactor = Unit(o, "repeatFactor");

            var tm = Obj(Req(o, "teammates"), "teammates");
            var jn = Obj(Req(tm, "joiners"), "teammates.joiners");
            for (int i = 0; i < IntensityCount; i++)
            {
                var r = Arr(Req(jn, IntensityName(i)), "joiners." + IntensityName(i));
                if (r.Count != 2) throw new CelebrationDataException("joiners는 [최소, 최대]");
                JoinersMin[i] = (int)Num(r[0], "joiners"); JoinersMax[i] = (int)Num(r[1], "joiners");
                if (JoinersMin[i] < 0 || JoinersMax[i] < JoinersMin[i]) throw new CelebrationDataException("joiners 범위 오류: " + IntensityName(i));
            }
            Reach = Pos(tm, "reach");
            Pair(tm, "ring", out var r0, out var r1); RingMin = r0; RingMax = r1;
            HandContact = Pos(tm, "handContact");
            Pair(tm, "approachWalk", out var a0, out var a1); ApproachWalkMin = a0; ApproachWalkMax = a1;
            DeepDefenderX = Unit(tm, "deepDefenderX");

            var cj = Obj(Req(o, "conceding"), "conceding");
            Pair(cj, "near", out var n0, out var n1); ConcedingNearMin = (int)n0; ConcedingNearMax = (int)n1;
            CaptainCheer = Unit(cj, "captainCheer"); KeepOut = NonNeg(cj, "keepOut");
            var rw = Obj(Req(cj, "reactions"), "conceding.reactions");
            for (int i = 0; i < IntensityCount; i++)
            {
                var row = Obj(Req(rw, IntensityName(i)), "reactions." + IntensityName(i));
                for (int k = 0; k < ReactionCount; k++) ReactionWeights[i][k] = NonNeg(row, ReactionName(k));
            }
            var kj = Obj(Req(cj, "keeper"), "conceding.keeper");
            KeeperKneel = NonNeg(kj, "kneel"); KeeperHandsHips = NonNeg(kj, "hands_hips");
            OwnGoalConsolers = Int(cj, "ownGoalConsolers");

            var ij = Obj(Req(o, "injury"), "injury");
            Pair(ij, "helpers", out var h0, out var h1); InjuryHelpersMin = (int)h0; InjuryHelpersMax = (int)h1;

            var bj = Obj(Req(o, "bounds"), "bounds");
            BoundsOutside = NonNeg(bj, "outside"); BoundsStructure = NonNeg(bj, "structure"); PostClearance = NonNeg(bj, "postClearance");

            var cl = Obj(Req(o, "clips"), "clips");
            ClipJoinerHug = Str(cl, "joinerHug"); ClipScorerHug = Str(cl, "scorerHug"); ClipHighFive = Str(cl, "highFive");
            ClipWalkClap = Str(cl, "walkClap"); ClipTeamKeeper = Str(cl, "teamKeeper"); ClipEncourage = Str(cl, "encourage");
            ClipKeeperRetrieve = Str(cl, "keeperRetrieve");
            for (int k = 0; k < ReactionCount; k++) ReactionClips[k] = Str(cl, ReactionName(k));
        }

        void ReadMultipliers(JsonObject pj, string key, PersonalityModifier mod)
        {
            if (!pj.TryGet(key, out var v)) return;
            var mo = Obj(v, key);
            foreach (var kv in mo.Members)
            {
                float f = Num(kv.Value, key + "." + kv.Key);
                if (f < 0f) throw new CelebrationDataException("배수는 0 이상: " + kv.Key);
                int ai = IndexOf(kv.Key);
                if (ai >= 0) { mod.Action[ai] = f; continue; }
                int di = DestinationIndexOrNeg(kv.Key);
                if (di >= 0) { mod.Destination[di] = f; continue; }
                int ii = IntensityIndexOrNeg(kv.Key);
                if (ii >= 0) { mod.Intensity[ii] = f; continue; }
                throw new CelebrationDataException("개성 배수 대상 없음: " + kv.Key);
            }
        }

        void Validate()
        {
            for (int i = 0; i < IntensityCount; i++)
            {
                bool any = false;
                foreach (var a in _actions) if (a.Has((CelebrationIntensity)i)) { any = true; break; }
                if (!any) throw new CelebrationDataException("강도에 동작 없음: " + IntensityName(i));
                float sum = 0f;
                for (int k = 0; k < DestinationCount; k++) sum += DestinationWeights[i][k];
                if (sum <= 0f) throw new CelebrationDataException("목적지 가중치 합 0: " + IntensityName(i));
                float rs = 0f;
                for (int k = 0; k < ReactionCount; k++) rs += ReactionWeights[i][k];
                if (rs <= 0f) throw new CelebrationDataException("실점 반응 가중치 합 0: " + IntensityName(i));
            }
            if (_actions.Count > 64) throw new CelebrationDataException("동작은 64개까지 (제외 비트 ulong, 결정론 리뷰 L3)");
            float ow = 0f;
            for (int i = 0; i < IntensityCount; i++) ow += OtherIntensityWeights[i];
            if (ow <= 0f) throw new CelebrationDataException("otherIntensityWeights 합 0");
            if (KeeperKneel + KeeperHandsHips <= 0f) throw new CelebrationDataException("conceding.keeper 가중치 합 0");
            if (RingMax < RingMin || ApproachWalkMax < ApproachWalkMin || ConcedingNearMax < ConcedingNearMin || InjuryHelpersMax < InjuryHelpersMin)
                throw new CelebrationDataException("범위 [최소, 최대] 오류");
        }

        ulong ComputeHash()
        {
            var h = StableHasher.Create();
            h.Add(StageBase); h.Add(ReactMax); h.Add(PreCutMoveMax); h.Add(NetHold); h.Add(NoNetCut); h.Add(Closeup);
            h.Add(ApexEndMargin); h.Add(FirstJoinAfterShot); h.Add(LastJoinEndMargin); h.Add(BlendOut);
            h.Add(NetContactMax); h.Add(ApexAfterShot); h.Add(GetUp); h.Add(JoinLead); h.Add(SlideRunUp); h.Add(PlanAccel); h.Add(PlanDecel); h.Add(SpeedMargin); h.Add(BenchSideY); h.Add(BenchCenterX[0]); h.Add(BenchCenterX[1]);
            h.Add(GoalHalfWidth); h.Add(PenaltyDepth); h.Add(PenaltyHalfWidth);
            foreach (var a in RingAngles) h.Add(a);
            h.Add(DefaultLeadership); h.Add(StopMargin); h.Add(JoinStandExtra); h.Add(JoinPartnerStill); h.Add(FollowGap); h.Add(BrakeShare); h.Add(InterceptMinSpeed); h.Add(InterceptMaxLead); h.Add(MinTimeLeft);
            h.Add(ViaRadius); h.Add(ArriveRadius); h.Add(AwayStep); h.Add(KeepOutBuffer); h.Add(KeepOutRingExtra); h.Add(AssisterMeet);
            h.Add(InGoalDepth); h.Add(GoalExit); h.Add(PostMargin); h.Add(JoinGap); h.Add(ConsoleDistance); h.Add(HelperDistance);
            h.Add(KeeperJogDistance); h.Add(ApplaudStopExtra); h.Add(EmbraceContact); h.Add(BesideStep);
            h.Add(RunCap); h.Add(RunSpeed); h.Add(JogSpeed); h.Add(WalkSpeed); h.Add(FinishEntry);
            for (int k = 0; k < DestinationCount; k++) h.Add(DestinationInset[k]);
            h.Add(SpotMaxMove);
            for (int i = 0; i < IntensityCount; i++) for (int k = 0; k < DestinationCount; k++) h.Add(DestinationWeights[i][k]);
            foreach (var a in _actions)
            {
                h.Add(a.Id); h.Add(a.IntensityMask); h.Add(a.Clip); h.Add(a.SlideMin); h.Add(a.SlideMax);
                h.Add(a.Running); h.Add(a.NeedsAssist); h.Add(a.Personal);
            }
            h.Add(BigLead); h.Add(BigDeficit); h.Add(LateMinute); h.Add(LevelerExplosiveShare); h.Add(BigDeficitPreferred); h.Add(BigDeficitPreferredFactor);
            for (int i = 0; i < IntensityCount; i++) h.Add(OtherIntensityWeights[i]);
            h.Add(HighAttribute); h.Add(LowAttribute);
            foreach (var p in Personality)
            {
                foreach (var f in p.Action) h.Add(f);
                foreach (var f in p.Destination) h.Add(f);
                foreach (var f in p.Intensity) h.Add(f);
            }
            h.Add(RepeatFactor);
            for (int i = 0; i < IntensityCount; i++) { h.Add(JoinersMin[i]); h.Add(JoinersMax[i]); }
            h.Add(Reach); h.Add(RingMin); h.Add(RingMax); h.Add(HandContact); h.Add(ApproachWalkMin); h.Add(ApproachWalkMax); h.Add(DeepDefenderX);
            h.Add(ConcedingNearMin); h.Add(ConcedingNearMax); h.Add(CaptainCheer); h.Add(KeepOut);
            for (int i = 0; i < IntensityCount; i++) for (int k = 0; k < ReactionCount; k++) h.Add(ReactionWeights[i][k]);
            h.Add(KeeperKneel); h.Add(KeeperHandsHips); h.Add(OwnGoalConsolers);
            h.Add(InjuryHelpersMin); h.Add(InjuryHelpersMax); h.Add(BoundsOutside); h.Add(BoundsStructure); h.Add(PostClearance);
            return h.Value;
        }

        // ── 이름 ↔ 번호 ──

        static readonly string[] IntensityNames = { "humble", "restrained", "normal", "explosive" };
        static readonly string[] DestinationNames = { "corner", "stand", "bench", "assister", "spot" };
        static readonly string[] ReactionNames = { "dejected", "hands_hips", "kneel", "head_hands" };
        static readonly string[] PersonalityNames = { "showman", "temperament", "composed", "leader", "altruist", "egoist" };

        public static string IntensityName(int i) => IntensityNames[i];
        public static string DestinationName(int k) => DestinationNames[k];
        public static string ReactionName(int k) => ReactionNames[k];

        static int Find(string[] names, string s)
        {
            for (int i = 0; i < names.Length; i++) if (names[i] == s) return i;
            return -1;
        }

        static int IntensityIndexOrNeg(string s) => Find(IntensityNames, s);
        static int DestinationIndexOrNeg(string s) => Find(DestinationNames, s);

        static int IntensityIndex(string s)
        {
            int i = Find(IntensityNames, s);
            if (i < 0) throw new CelebrationDataException("강도 이름 오류: " + s);
            return i;
        }

        static int DestinationIndex(string s)
        {
            int i = Find(DestinationNames, s);
            if (i < 0) throw new CelebrationDataException("목적지 이름 오류: " + s);
            return i;
        }

        static int PersonalityIndex(string s)
        {
            int i = Find(PersonalityNames, s);
            if (i < 0) throw new CelebrationDataException("개성 입력 이름 오류: " + s);
            return i;
        }

        // ── JSON 도우미 ──

        static float[][] NewGrid(int a, int b)
        {
            var g = new float[a][];
            for (int i = 0; i < a; i++) g[i] = new float[b];
            return g;
        }

        static object Req(JsonObject o, string key)
        {
            if (!o.TryGet(key, out var v) || v == null) throw new CelebrationDataException("필수 항목 없음: " + key + " (줄 " + o.LineOf(key).ToString(CultureInfo.InvariantCulture) + ")");
            return v;
        }

        static JsonObject Obj(object v, string what) => v as JsonObject ?? throw new CelebrationDataException(what + "는 객체여야 한다");
        static List<object> Arr(object v, string what) => v as List<object> ?? throw new CelebrationDataException(what + "는 배열이어야 한다");
        static string StrValue(object v, string what) => v as string ?? throw new CelebrationDataException(what + "는 문자열이어야 한다");
        static string Str(JsonObject o, string key) => StrValue(Req(o, key), key);

        static float Num(object v, string what)
        {
            if (v is double d && !double.IsNaN(d)) return (float)d;
            throw new CelebrationDataException(what + "는 숫자여야 한다");
        }

        static float NonNeg(JsonObject o, string key)
        {
            float f = Num(Req(o, key), key);
            if (f < 0f) throw new CelebrationDataException(key + "는 0 이상");
            return f;
        }

        static float Pos(JsonObject o, string key)
        {
            float f = Num(Req(o, key), key);
            if (f <= 0f) throw new CelebrationDataException(key + "는 0보다 커야 한다");
            return f;
        }

        static float Unit(JsonObject o, string key)
        {
            float f = Num(Req(o, key), key);
            if (f < 0f || f > 1f) throw new CelebrationDataException(key + "는 0~1");
            return f;
        }

        static int Int(JsonObject o, string key)
        {
            float f = Num(Req(o, key), key);
            if (f < 0f || f != (int)f) throw new CelebrationDataException(key + "는 0 이상 정수");
            return (int)f;
        }

        static bool Bool(JsonObject o, string key, bool fallback)
        {
            if (!o.TryGet(key, out var v)) return fallback;
            return v is bool b ? b : throw new CelebrationDataException(key + "는 true/false");
        }

        static void Pair(JsonObject o, string key, out float a, out float b)
        {
            var r = Arr(Req(o, key), key);
            if (r.Count != 2) throw new CelebrationDataException(key + "는 [최소, 최대]");
            a = Num(r[0], key); b = Num(r[1], key);
            if (a < 0f) throw new CelebrationDataException(key + "는 0 이상");
        }
    }
}
