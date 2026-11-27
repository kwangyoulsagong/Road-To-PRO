using RoadToPro.Core.Hashing;
using RoadToPro.Core.Math;
using RoadToPro.Core.Random;
using RoadToPro.Core.Serialization;
using RoadToPro.Core.Time;
using RoadToPro.MatchEngine.Match.Events;
using RoadToPro.MatchEngine.Match.Pipeline;

namespace RoadToPro.MatchEngine.Match.Celebration
{
    /// <summary>
    /// 경기 하나의 세리머니 상태 (specs/060 FR-60~64): 경기 기억(<see cref="AssistTracker"/>), 현재 골 계획, 경유점 통과 표시.
    /// 골 틱에 계획을 만들어 <see cref="SimEventKind.CelebrationAssign"/>로 남기고, 세리머니 단계 동안 이동 명령을 낸다.
    /// 선택 난수는 <see cref="RngStreamId.Celebration"/>(하위 id = 골 순번)만 쓴다 — 경기 진행 흐름에서 뽑지 않는다.
    /// 흐름 스냅샷에 들어가 체크포인트·재시뮬(019)에서 같은 상태가 된다. 버퍼는 생성 때 할당 — 골당·틱당 할당 0.
    /// </summary>
    public sealed class CelebrationRuntime : Kinematics.ISeparationGroups
    {
        readonly MatchContext _ctx;
        readonly CelebrationPlanner _planner;
        readonly CelebrationWorld _world = new CelebrationWorld();
        readonly SeedRng _rng = new SeedRng(1UL);
        readonly bool[] _viaDone = new bool[Squad.Slots];
        /// <summary>합류자가 득점자 곁에 닿았다 — 단계 끝까지 서 있는다 (경계에서 섰다 움직였다 반복 방지).</summary>
        readonly bool[] _joined = new bool[Squad.Slots];

        public readonly CelebrationCatalog Catalog;
        public readonly AssistTracker Memory = new AssistTracker();
        public readonly CelebrationPlan Plan = new CelebrationPlan();

        /// <summary>테스트·진단: 세리머니 선택이 뽑은 난수 흐름 id (항상 Celebration).</summary>
        public const RngStreamId Stream = RngStreamId.Celebration;

        internal CelebrationRuntime(MatchContext ctx, CelebrationCatalog catalog)
        {
            _ctx = ctx;
            Catalog = catalog;
            _planner = new CelebrationPlanner(catalog);
            Plan.Clear();
        }

        /// <summary>
        /// 이벤트 관찰 (어시스트 기억). <see cref="MatchContext.EmitAs"/>가 부른다 — 방출 순서 기준이다(로그는 Substep 우선으로 다시 정렬된다,
        /// 결정론 리뷰 L1). 015가 로그로 어시스트를 다시 셀 때는 정렬 순서와 다를 수 있다 — 015 연결 때 맞춘다.
        /// </summary>
        internal void Observe(in SimEvent e) => Memory.Observe(in e);

        internal void OnRestart() => Memory.OnRestart();

        /// <summary>골 순간 (<see cref="Flow.DeadBallFlow.BeginGoal"/>). lastTouchSlot은 골 직전 마지막 접촉 선수.</summary>
        internal void BeginGoal(int lastTouchSlot, int scoringTeam, long stageTicks)
        {
            var ctx = _ctx;
            int conceding = 1 - scoringTeam;
            bool own = lastTouchSlot >= 0 && Squad.TeamOfSlot(lastTouchSlot) != scoringTeam;
            int scorerSlot = !own && lastTouchSlot >= 0 ? lastTouchSlot : -1;
            int scorerId = scorerSlot >= 0 ? ctx.PlayerAtSlot(scorerSlot) : -1;
            int scoringAfter = ctx.Flow.Goals(scoringTeam), concedingAfter = ctx.Flow.Goals(conceding);
            Memory.NoteScoreBefore(scoringTeam, scoringAfter - 1, concedingAfter);
            int assistId = Memory.OnGoal(scoringTeam, scorerId, scoringAfter, concedingAfter);
            int goalIndex = Memory.GoalIndex;

            var w = _world;
            w.Reset();
            w.Length = ctx.Pitch.LengthM;
            w.Width = ctx.Pitch.WidthM;
            w.StageSeconds = stageTicks / (float)SimClock.TicksPerSecond;
            w.ScoringTeam = scoringTeam;
            w.ScorerSlot = scorerSlot;
            w.OwnGoalSlot = own ? lastTouchSlot : -1;
            w.AssistSlot = SlotOnPitch(ctx, assistId);
            if (w.AssistSlot >= 0 && Squad.TeamOfSlot(w.AssistSlot) != scoringTeam) w.AssistSlot = -1;
            w.LastAttackSlot = ctx.LastKickSlot >= 0 && Squad.TeamOfSlot(ctx.LastKickSlot) == scoringTeam ? ctx.LastKickSlot : -1;
            w.Ball = ctx.Ball.Position.XY;
            w.GoalX = ctx.OpponentGoal(scoringTeam).X;
            for (int s = 0; s < Squad.Slots; s++)
            {
                w.Active[s] = ctx.IsSlotControllable(s);
                w.Excluded[s] = !w.Active[s];
                if (!ctx.Squad.IsSlotFilled(s)) continue;
                w.Pos[s] = ctx.SlotState(s).Position;
                w.Vel[s] = ctx.SlotState(s).Velocity;
                var mind = PlayerOf(ctx.PlayerAtSlot(s)).Mind;
                w.Leadership[s] = mind.IsSet ? mind.Leadership : Catalog.DefaultLeadership;
            }
            for (int t = 0; t < 2; t++)
            {
                w.CaptainSlot[t] = SlotOnPitch(ctx, ctx.Setup.Team(t).CaptainId);
            }
            // FR-91 넘어짐·FR-92 부상: 시뮬에 넘어짐·부상 순간 상태가 아직 없다 (054·071·027 연결 때) — 계획기는 입력을 받는다

            var facts = new GoalFacts
            {
                OwnGoal = own,
                FormerClub = scorerId >= 0 && Contains(ctx.Setup.FormerClubPlayerIds, scorerId),
                ImportantMatch = ctx.Setup.ImportantMatch,
                ScoringAfter = scoringAfter,
                ConcedingAfter = concedingAfter,
                Minute = Minute(ctx),
                TrailedEarlier = Memory.TrailedEarlier(scoringTeam),
                HasAssist = w.AssistSlot >= 0,
                Away = scoringTeam == 1,
            };
            CelebrationPersona persona = CelebrationPersona.None;
            PersonalCelebration personal = null;
            int previous = -1;
            if (scorerId >= 0)
            {
                var pl = PlayerOf(scorerId);
                persona = CelebrationPersona.Of(pl.Mind, pl.Style, Catalog);
                if (scorerId == ctx.Setup.MyPlayerId) personal = ctx.Setup.PersonalCelebration;
                previous = Memory.PreviousAction(scorerId);
            }

            _rng.Reseed(RngStreams.DeriveSeed(ctx.Setup.Seed, RngStreamId.Celebration, (ulong)goalIndex));
            _planner.Plan(w, facts, persona, personal, previous, goalIndex, _rng, Plan);
            for (int s = 0; s < Squad.Slots; s++) { _viaDone[s] = false; _joined[s] = false; }
            if (scorerId >= 0) Memory.RememberAction(scorerId, Plan.Action);
            else Memory.NoActionThisGoal();
            Emit(personal);
        }

        /// <summary>
        /// 골 취소 (VAR·058 FR-06, 결정론 리뷰 M1): 그 골이 경기 기억에 남긴 변경(뒤진 적 있음·직전 동작)을 되돌린다.
        /// 골 순번은 되돌리지 않는다 — 재시뮬에서 다음 골의 난수 하위 id가 흔들리지 않게.
        /// </summary>
        internal void OnGoalDisallowed()
        {
            Memory.UndoLastGoal();
            Cancel();
        }

        /// <summary>골 취소·끊기 (FR-96): 계획을 멈춘다.</summary>
        internal void Cancel()
        {
            if (Plan.Active) Plan.Cancelled = true;
            Plan.Active = false;
        }

        /// <summary>
        /// 060 FR-41 (T10a·T10b): 세리머니 단계 동안 득점자·합류자 쌍은 포옹 무리 — 서로 밀어내지 않고 간격 <see cref="CelebrationCatalog.EmbraceContact"/>.
        /// 단 둘 다 조깅보다 빠르게(> jogSpeed) 달리는 쌍은 보통 몸 분리를 받는다 — 나란히 달리며 팔 흔들기가 서로 몸에 들어가지 않게 (R1 달리기 간격과 같은 기준).
        /// 서 있는 득점자에게 다가오는 합류자, 서 있는 합류자 곁의 득점자는 무리(밀지 않음). 계획과 현재 운동 상태만으로 정해 새 상태가 없다.
        /// </summary>
        public bool Together(int i, int j)
        {
            var p = Plan;
            if (!p.Active || i < 0 || j < 0 || i >= Squad.Slots || j >= Squad.Slots) return false;
            if (!InGroup(p.Slots[i].Role) || !InGroup(p.Slots[j].Role)) return false;
            float v = Catalog.JogSpeed;
            return _ctx.SlotState(i).Velocity.LengthSq() <= v * v || _ctx.SlotState(j).Velocity.LengthSq() <= v * v;
        }

        static bool InGroup(CelebrationRole r) => r == CelebrationRole.Scorer || r == CelebrationRole.Joiner;

        /// <summary>T10b: 무리 쌍 겹침 보정 몫 — 서 있는(≤ joinPartnerStill) 쪽은 0, 다가온 쪽이 전부. 둘 다 서 있거나 둘 다 움직이면 반반.</summary>
        public float ShareOf(int i, int j)
        {
            float v = Catalog.JoinPartnerStill;
            bool si = _ctx.SlotState(i).Velocity.LengthSq() <= v * v;
            bool sj = _ctx.SlotState(j).Velocity.LengthSq() <= v * v;
            return si == sj ? 0.5f : si ? 0f : 1f;
        }

        public float Contact => Catalog.EmbraceContact;

        /// <summary>세리머니 단계가 끝났다.</summary>
        internal void End() => Plan.Active = false;

        MatchPlayer PlayerOf(int id)
        {
            for (int t = 0; t < 2; t++)
            {
                var ps = _ctx.Setup.Team(t).Players;
                for (int i = 0; i < ps.Length; i++) if (ps[i].Id == id) return ps[i];
            }
            return default;
        }

        /// <summary>경기장에서 뛰는 선수의 슬롯 (없거나 나갔으면 −1).</summary>
        static int SlotOnPitch(MatchContext ctx, int id)
        {
            if (id < 0 || !ctx.Squad.Has(id)) return -1;
            int slot = ctx.Squad.SlotOf(id);
            return slot >= 0 && slot < Squad.Slots && ctx.PlayerAtSlot(slot) == id && ctx.IsSlotActive(slot) ? slot : -1;
        }

        static bool Contains(int[] a, int v)
        {
            if (a == null) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] == v) return true;
            return false;
        }

        static int Minute(MatchContext ctx)
        {
            var into = ctx.Tick - ctx.Flow.PeriodStartTick;
            if (into < 0) into = 0;
            return MatchTime.StartMinute((MatchPeriod)ctx.Flow.Period) + (int)(into / SimClock.TicksPerMinute);
        }

        void Emit(PersonalCelebration personal)
        {
            var ctx = _ctx;
            var p = Plan;
            for (int s = 0; s < Squad.Slots; s++)
            {
                ref readonly var a = ref p.Slots[s];
                if (a.Role == CelebrationRole.None) continue;
                var e = SimEvent.Make(SimEventKind.CelebrationAssign, Squad.TeamOfSlot(s), ctx.PlayerAtSlot(s), a.Partner >= 0 ? ctx.PlayerAtSlot(a.Partner) : -1);
                e.Substep = SimEvent.TickEnd;
                e.A = (int)a.Role | (a.Code & 0xFFFF) << 8;
                e.B = (int)p.Intensity | (int)p.Destination << 4 | (a.Order + 1) << 8 | (p.GoalIndex & 0x7FFF) << 16;
                e.F0 = a.Apex;
                e.F1 = a.Arrive;
                ctx.SetPosition(ref e, a.Target);
                ctx.Emit(e);
            }
            if (p.PersonalFallback && p.ScorerSlot >= 0)
            {
                var e = SimEvent.Make(SimEventKind.CelebrationFallback, p.ScoringTeam, ctx.PlayerAtSlot(p.ScorerSlot));
                e.Substep = SimEvent.TickEnd;
                e.A = personal != null ? Catalog.IndexOf(personal.ActionId) : -1;
                e.B = p.Action;
                ctx.Emit(e);
            }
        }

        // ── 이동 명령 (세리머니 단계) ──

        /// <summary>
        /// 세리머니 단계 이동 (FR-63). 출발 전·역할 없음·속도 0은 서기, 경유점 → 목표 순서로 MoveTo(계획 속도).
        /// 실점 팀은 득점자·합류자 3 m 안에 들어가면 바깥으로 비켜 간다 (FR-53). 계획이 없으면 false(058 대체 동작).
        /// </summary>
        internal bool TryDecide(int s, long goalTick, out Decision d)
        {
            d = default;
            var p = Plan;
            if (!p.Active) return false;
            ref readonly var a = ref p.Slots[s];
            var ctx = _ctx;
            float t = (ctx.Tick - goalTick) / (float)SimClock.TicksPerSecond;
            var me = ctx.SlotState(s).Position;

            // FR-53: 실점 팀 필드 선수는 무리에서 비켜 간다. 실점 GK는 골문 앞에 머문다 — 득점자가 지나가는 것은 GK가 다가간 것이 아니다
            if (Squad.TeamOfSlot(s) != p.ScoringTeam && p.ScorerSlot >= 0 && !Squad.IsKeeperSlot(s) && TooClose(s, me, out var away))
            {
                d = new Decision { Kind = DecisionKind.MoveTo, Point = away, TargetSlot = -1, MaxSpeed = Catalog.JogSpeed };
                return true;
            }
            if (a.Role == CelebrationRole.None || t < a.Start || a.Speed <= 0f)
            {
                d = new Decision { Kind = DecisionKind.Stand, TargetSlot = -1 };
                return true;
            }
            // FR-53: 실점 팀은 목표가 득점자 무리에 지금보다 가까워지는 쪽이면 가지 않는다 (밀려난 뒤 되돌아가 다가가지 않게)
            if (Squad.TeamOfSlot(s) != p.ScoringTeam && p.ScorerSlot >= 0 && !Squad.IsKeeperSlot(s) && GroupDistance(a.Target) < GroupDistance(me))
            {
                d = new Decision { Kind = DecisionKind.Stand, TargetSlot = -1 };
                return true;
            }
            // T10b R3: 득점자는 골망을 벗어난 뒤 맞으러 와 서 있는 자기 합류자가 곁에 오면 그 자리에서 멈춰 안긴다 —
            // 제 목표로 마저 걸어가면 서 있는 합류자를 밀어내 포옹이 끊긴다
            if (a.Role == CelebrationRole.Scorer && t >= p.CutTime && (!a.HasVia || _viaDone[s]) && StandingJoinerBeside(s, me))
            {
                d = new Decision { Kind = DecisionKind.Stand, TargetSlot = -1 };
                return true;
            }
            // 제자리 마무리 동작: 정점 − max(진입 시간, 감속 시간 + 0.2 s)부터는 그 자리에서 멈춘다 (늦게 닿아도 정점엔 서 있다, FR-03)
            if (a.Role == CelebrationRole.Scorer && a.Code >= 0 && a.Code < Catalog.Actions.Count)
            {
                var act = Catalog.Actions[a.Code];
                float sp = ctx.SlotState(s).Velocity.Length();
                float stopLead = sp / Catalog.PlanDecel + Catalog.StopMargin;
                if (stopLead < Catalog.FinishEntry * p.Scale) stopLead = Catalog.FinishEntry * p.Scale;
                if (!act.Running && !act.IsSlide && t >= a.Apex - stopLead)
                {
                    d = new Decision { Kind = DecisionKind.Stand, TargetSlot = -1 };
                    return true;
                }
            }
            var target = a.Target;
            float speed = a.Speed;
            if (a.Role == CelebrationRole.Joiner && a.Partner >= 0 && ctx.IsSlotActive(a.Partner) && t >= p.CutTime
                && (!p.Slots[a.Partner].HasVia || _viaDone[a.Partner] || Catalog.Actions[p.Action].IsSlide))
            {
                // 득점자가 골망을 벗어난 뒤에는 득점자가 갈 곳(속도 × 도달 시간, ≤ 1.5 s)을 예측해 같은 각도 자리로 맞으러 간다 —
                // 득점자가 계획보다 늦거나 비켜 서도 모이고, 멀리 달려가는 득점자를 뒤쫓기만 하지 않는다 (FR-04·41·44)
                ref readonly var ps = ref ctx.SlotState(a.Partner);
                // 득점자 곁에 닿았으면 그 자리에 선다 — 계속 자리를 다시 잡으면 몸 분리로 무리 전체가 밀려 간다
                float stand = Catalog.RingMax + Catalog.JoinStandExtra;
                bool beside = Vec2.DistanceSq(me, ps.Position) <= stand * stand;
                float partnerSpeed = ps.Velocity.Length();
                // 득점자가 아직 달리면 서지 않고 나란히 따라간다 — 서 있는 합류자를 득점자가 무리 간격으로 밀고 가면 3D에서 발이 미끄러진다 (AC-08)
                if (_joined[s] || (beside && partnerSpeed <= Catalog.JoinPartnerStill))
                {
                    _joined[s] = true;
                    d = new Decision { Kind = DecisionKind.Stand, TargetSlot = -1 };
                    return true;
                }
                if (beside)
                {
                    var along = ps.Position + FollowOffset(a.Target - p.Slots[a.Partner].Target, partnerSpeed);
                    float follow = partnerSpeed + Catalog.JoinStandExtra;
                    d = new Decision { Kind = DecisionKind.MoveTo, Point = along + ps.Velocity * (1f / SimClock.DecisionHz), TargetSlot = -1, MaxSpeed = follow };
                    return true;
                }
                // T10b: 멈춘 득점자 바로 곁(설 거리의 2배 안)이면 둘레를 돌아 제 각도 자리를 찾지 않고 지금 방향 그대로 다가간다 —
                // 반지름 1 m 원을 달려 돌면 3D 몸이 안쪽으로 기울어 득점자 몸에 들어간다
                if (partnerSpeed <= Catalog.JoinPartnerStill && Vec2.DistanceSq(me, ps.Position) <= 4f * stand * stand)
                    target = ps.Position + (me - ps.Position).Normalized() * Catalog.RingMax;
                else
                {
                    float lead = ps.Velocity.LengthSq() > Catalog.InterceptMinSpeed * Catalog.InterceptMinSpeed ? Vec2.Distance(me, ps.Position) / Catalog.RunSpeed : 0f; // 거의 멈췄으면 예측하지 않는다
                    if (lead > Catalog.InterceptMaxLead) lead = Catalog.InterceptMaxLead;
                    var ahead = ps.Position + ps.Velocity * lead;
                    // 득점자의 남은 길을 넘어 예측하지 않는다
                    var toFinish = p.Slots[a.Partner].Target - ps.Position;
                    var proj = ahead - ps.Position;
                    if (proj.LengthSq() > toFinish.LengthSq()) ahead = p.Slots[a.Partner].Target;
                    target = ahead + FollowOffset(a.Target - p.Slots[a.Partner].Target, partnerSpeed);
                }
            }
            if (a.Role == CelebrationRole.Joiner)
            {
                // 늦으면 달리기 상한까지 따라잡는다
                float left = a.Arrive - t;
                float need = Vec2.Distance(me, target) / (left > Catalog.MinTimeLeft ? left : Catalog.MinTimeLeft);
                if (need > speed) speed = need < Catalog.RunSpeed ? need : Catalog.RunSpeed;
                // T10b: 합류 자리에는 득점자 속도로 닿게 감속하며 다가간다 (판단 주기 0.1 s 지연만큼 덜 남은 것으로 본다) —
                // 늦게 서면 위치 보정에 한 번에 멈춰지거나 자리를 지나쳐 득점자 둘레를 돌고, 3D 몸이 득점자 몸에 들어간다
                if (a.Partner >= 0 && ctx.IsSlotActive(a.Partner))
                {
                    float vMe = ctx.SlotState(s).Velocity.Length();
                    float lag = vMe / SimClock.DecisionHz;
                    float brake = Catalog.BrakeShare * ctx.Kinematics.Profile(s).MaxDecel; // 이 선수의 실제 감속 한계 기준 (계획 감속보다 늦게, 그러나 멈출 수 있게)
                    ref readonly var pst = ref ctx.SlotState(a.Partner);
                    float vP = pst.Velocity.Length();
                    // 목표 자리까지는 득점자 속도로 닿게
                    float gap = Vec2.Distance(me, target) - lag;
                    float cap = vP + DMath.Sqrt(2f * brake * (gap > 0f ? gap : 0f)) + Catalog.JoinPartnerStill;
                    // 득점자 몸(설 거리)까지는 나에게서 멀어지는 득점자 속도 성분만 더한다 — 감속하는 득점자 곁에서 빠르게 꺾거나 둘레를 돌지 않게
                    var toP = pst.Position - me;
                    float dP = toP.Length();
                    float recede = dP > 1e-3f ? Vec2.Dot(pst.Velocity, toP / dP) : 0f;
                    float body = dP - (Catalog.RingMax + Catalog.JoinStandExtra) - lag;
                    float capBody = (recede > 0f ? recede : 0f) + DMath.Sqrt(2f * brake * (body > 0f ? body : 0f)) + Catalog.JoinPartnerStill;
                    if (capBody < cap) cap = capBody;
                    if (speed > cap) speed = cap;
                }
            }
            if (a.HasVia && !_viaDone[s])
            {
                if (Vec2.DistanceSq(me, a.Via) <= Catalog.ViaRadius * Catalog.ViaRadius) _viaDone[s] = true;
                else target = a.Via;
            }
            if (a.Role == CelebrationRole.Scorer)
            {
                // 계획보다 늦으면 달리기 상한까지 따라잡는다 (관성·분리로 늦어진 만큼)
                float rest = Vec2.Distance(me, target) + (a.HasVia && !_viaDone[s] ? Vec2.Distance(a.Via, a.Target) : 0f);
                float left = a.Arrive - t;
                float need = rest / (left > Catalog.MinTimeLeft ? left : Catalog.MinTimeLeft);
                if (need > speed) speed = need < Catalog.RunSpeed ? need : Catalog.RunSpeed;
                // FR-02: 클로즈업 컷 전에는 조깅 상한 (컷 전 이동 ≤ 4 m)
                if (t < p.CutTime && speed > Catalog.JogSpeed) speed = Catalog.JogSpeed;
            }
            if (Vec2.DistanceSq(me, target) <= Catalog.ArriveRadius * Catalog.ArriveRadius && (!a.HasVia || _viaDone[s]))
            {
                d = new Decision { Kind = DecisionKind.Stand, TargetSlot = -1 };
                return true;
            }
            d = new Decision { Kind = DecisionKind.MoveTo, Point = target, TargetSlot = -1, MaxSpeed = speed };
            return true;
        }


        /// <summary>
        /// FR-53: 득점자·합류자 중 하나라도 3 m + 여유 안이면 득점자 무리가 모일 마무리 지점에서 바깥쪽으로 비켜 간다.
        /// 움직이는 선수 하나하나를 피하면 다른 선수 쪽으로 밀리므로 무리의 중심(마무리 지점) 기준으로 피한다.
        /// </summary>
        bool TooClose(int s, Vec2 me, out Vec2 away)
        {
            away = default;
            var p = Plan;
            float r = Catalog.KeepOut + Catalog.KeepOutBuffer;
            int s0 = p.ScoringTeam * Squad.SlotsPerTeam;
            int near = -1;
            for (int o = s0; o < s0 + Squad.SlotsPerTeam && near < 0; o++)
            {
                var role = p.Slots[o].Role;
                if (role != CelebrationRole.Scorer && role != CelebrationRole.Joiner) continue;
                if (!_ctx.IsSlotActive(o)) continue;
                if (Vec2.DistanceSq(me, _ctx.SlotState(o).Position) < r * r) near = o;
            }
            if (near < 0) return false;
            var center = p.Slots[p.ScorerSlot].Target;
            var dv = me - center;
            float l = dv.Length();
            var fromNear = (me - _ctx.SlotState(near).Position).Normalized();
            var dir = l > 0.5f ? dv / l : fromNear;
            // 무리 중심에서 멀어지는 쪽이 가까운 선수(마무리 지점으로 달려오는 득점자 등) 쪽이면 그 선수에게서 멀어진다 —
            // 단 무리 중심 쪽 성분은 빼서 옆으로 비킨다
            if (Vec2.Dot(dir, fromNear) < 0f && fromNear.LengthSq() > 0.5f)
            {
                dir = fromNear;
                if (l > 0.5f)
                {
                    var toCenter = -dv / l;
                    float c = Vec2.Dot(dir, toCenter);
                    if (c > 0f) dir = (dir - toCenter * c).Normalized();
                }
            }
            if (dir.LengthSq() < 0.5f) dir = new Vec2(s % 2 == 0 ? 1f : -1f, 0f);
            away = me + dir * (r + Catalog.AwayStep);
            return true;
        }


        /// <summary>T10b R1: 득점자가 조깅보다 빠르게 달리는 동안에는 합류 자리 오프셋을 달리기 간격 이상으로 벌린다 (감속 중에는 붙어 들어간다).</summary>
        Vec2 FollowOffset(Vec2 offset, float partnerSpeed)
        {
            if (partnerSpeed <= Catalog.JogSpeed) return offset;
            float l = offset.Length();
            if (l >= Catalog.FollowGap) return offset;
            return l > 1e-3f ? offset * (Catalog.FollowGap / l) : new Vec2(Catalog.FollowGap, 0f);
        }

        /// <summary>T10b R3: 득점자 s 곁(합류 원 최대 + 여유 안)에 서 있는(≤ joinPartnerStill) 자기 합류자가 있다.</summary>
        bool StandingJoinerBeside(int s, Vec2 me)
        {
            var p = Plan;
            float r = Catalog.RingMax + Catalog.JoinStandExtra;
            float v = Catalog.JoinPartnerStill;
            int s0 = p.ScoringTeam * Squad.SlotsPerTeam;
            for (int o = s0; o < s0 + Squad.SlotsPerTeam; o++)
            {
                if (o == s || p.Slots[o].Role != CelebrationRole.Joiner || p.Slots[o].Partner != s || !_ctx.IsSlotActive(o)) continue;
                ref readonly var st = ref _ctx.SlotState(o);
                if (Vec2.DistanceSq(me, st.Position) <= r * r && st.Velocity.LengthSq() <= v * v) return true;
            }
            return false;
        }

        /// <summary>득점자·합류자 중 가장 가까운 선수까지 거리.</summary>
        float GroupDistance(Vec2 at)
        {
            var p = Plan;
            float best = float.MaxValue;
            int s0 = p.ScoringTeam * Squad.SlotsPerTeam;
            for (int o = s0; o < s0 + Squad.SlotsPerTeam; o++)
            {
                var role = p.Slots[o].Role;
                if ((role != CelebrationRole.Scorer && role != CelebrationRole.Joiner) || !_ctx.IsSlotActive(o)) continue;
                float d2 = Vec2.DistanceSq(at, _ctx.SlotState(o).Position);
                if (d2 < best) best = d2;
            }
            return best;
        }

        // ── 직렬화 ──

        internal void Write(StateWriter w)
        {
            Memory.Write(w);
            Plan.Write(w);
            for (int s = 0; s < Squad.Slots; s++) { w.Write(_viaDone[s]); w.Write(_joined[s]); }
        }

        internal void Read(StateReader r)
        {
            Memory.Read(r);
            Plan.Read(r);
            for (int s = 0; s < Squad.Slots; s++) { _viaDone[s] = r.ReadBool(); _joined[s] = r.ReadBool(); }
        }

        internal void AddTo(ref StableHasher h)
        {
            Memory.AddTo(ref h);
            Plan.AddTo(ref h);
            for (int s = 0; s < Squad.Slots; s++) { h.Add(_viaDone[s]); h.Add(_joined[s]); }
        }
    }
}
