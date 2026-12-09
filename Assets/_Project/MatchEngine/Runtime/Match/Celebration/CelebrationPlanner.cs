using RoadToPro.Core.Math;
using RoadToPro.Core.Random;

namespace RoadToPro.MatchEngine.Match.Celebration
{
    /// <summary>
    /// 골 순간 경기 상태 (계획 입력). 시뮬 연결(<c>DeadBallFlow</c>)이 채우고, 테스트는 직접 채운다. 재사용 버퍼.
    /// 좌표는 시뮬 미터 (x 0~L, y 0~W).
    /// </summary>
    public sealed class CelebrationWorld
    {
        public float Length = 105f, Width = 68f;
        /// <summary>058 세리머니 단계 길이 (s).</summary>
        public float StageSeconds = 7f;
        public readonly Vec2[] Pos = new Vec2[Squad.Slots];
        /// <summary>골 순간 속도 (관성으로 더 가는 거리 추정).</summary>
        public readonly Vec2[] Vel = new Vec2[Squad.Slots];
        /// <summary>경기장에 있고 움직일 수 있다.</summary>
        public readonly bool[] Active = new bool[Squad.Slots];
        /// <summary>합류 후보에서 뺀다 (교체 대기·교체 진행, FR-98).</summary>
        public readonly bool[] Excluded = new bool[Squad.Slots];
        /// <summary>리더십 (주장 없을 때 대체, FR-52). 0~100.</summary>
        public readonly float[] Leadership = new float[Squad.Slots];
        public readonly int[] CaptainSlot = { -1, -1 };
        public int ScoringTeam;
        /// <summary>득점자 슬롯 (자책골이면 −1).</summary>
        public int ScorerSlot = -1;
        /// <summary>자책골을 넣은 실점 팀 선수 슬롯 (아니면 −1).</summary>
        public int OwnGoalSlot = -1;
        public int AssistSlot = -1;
        /// <summary>그 공격의 마지막 슈팅·크로스 선수 (자책골 대표, FR-20 우선 1).</summary>
        public int LastAttackSlot = -1;
        public Vec2 Ball;
        /// <summary>골이 들어간 골문의 x (0 또는 L).</summary>
        public float GoalX;
        /// <summary>득점자가 넘어져 있어 일어나는 데 남은 시간 (s, FR-91).</summary>
        public float ScorerDownTime;
        public bool ScorerInjured;

        public void Reset()
        {
            for (int i = 0; i < Squad.Slots; i++) { Pos[i] = Vec2.Zero; Vel[i] = Vec2.Zero; Active[i] = false; Excluded[i] = false; Leadership[i] = 0f; }
            CaptainSlot[0] = CaptainSlot[1] = -1;
            ScoringTeam = 0; ScorerSlot = OwnGoalSlot = AssistSlot = LastAttackSlot = -1;
            Ball = Vec2.Zero; GoalX = 0f; ScorerDownTime = 0f; ScorerInjured = false;
            StageSeconds = 7f;
        }
    }

    /// <summary>
    /// 세리머니 계획 (specs/060 FR-01~05·10·11·40~54·90~98). 골 틱에 한 번, 세리머니 난수 흐름만 쓴다.
    /// 순회는 슬롯 오름차순, 거리 동률은 슬롯 번호. 버퍼는 생성 때 할당 — 골당 할당 0.
    /// 시각(초)은 단계 비례(<see cref="CelebrationPlan.Scale"/>)를 곱한 값이다.
    /// </summary>
    public sealed class CelebrationPlanner
    {
        /// <summary>합류자 원 위 자리 각도 (도, 데이터 motion.ringAngles): 먼저 온 선수가 정면, 다음은 옆·등 (FR-41).</summary>
        float Angle(int i) => _c.RingAngles[i % _c.RingAngles.Length] * 0.017453292f;

        readonly CelebrationCatalog _c;
        readonly CelebrationSelector _sel;
        readonly int[] _order = new int[Squad.Slots];
        readonly float[] _key = new float[Squad.Slots];

        public CelebrationPlanner(CelebrationCatalog c)
        {
            _c = c;
            _sel = new CelebrationSelector(c);
        }

        public CelebrationCatalog Catalog => _c;
        public CelebrationSelector Selector => _sel;

        /// <summary>계획을 만든다. <paramref name="personal"/>은 득점자가 내 선수일 때만.</summary>
        public void Plan(CelebrationWorld w, in GoalFacts facts, in CelebrationPersona persona, PersonalCelebration personal, int previousAction,
            int goalIndex, SeedRng rng, CelebrationPlan plan)
        {
            plan.Clear();
            plan.Active = true;
            plan.GoalIndex = goalIndex;
            plan.ScoringTeam = w.ScoringTeam;
            plan.OwnGoal = facts.OwnGoal;
            plan.OwnGoalSlot = facts.OwnGoal ? w.OwnGoalSlot : -1;
            plan.AssistSlot = facts.HasAssist ? w.AssistSlot : -1;
            plan.Stage = w.StageSeconds;
            float k = plan.Scale = w.StageSeconds > 0f ? w.StageSeconds / _c.StageBase : 0f;
            plan.CutTime = (_c.NetContactMax + _c.NetHold) * k;
            plan.ShotStart = plan.CutTime + _c.Closeup * k;
            float end = w.StageSeconds;

            int scorer = facts.OwnGoal ? Representative(w) : w.ScorerSlot;
            plan.ScorerSlot = scorer;

            // 상황 → 강도 → 동작 → 목적지 (선택 난수 순서 고정)
            var choice = _sel.Situation(facts, persona, rng);
            ulong excluded = 0;
            if (scorer >= 0) choice = _sel.Finish(choice, facts, persona, personal, previousAction, excluded, rng);
            else choice.Action = FirstOf(choice.Intensity);

            if (scorer >= 0 && w.ScorerInjured)
            {
                PlanInjury(w, plan, scorer, rng);
                FillRest(w, plan, rng);
                FitToStage(w, plan);
                return;
            }

            // 슬라이드 공간 검사 (FR-93): 달려갈 거리가 모자라면 같은 강도 대체 (FR-32)
            if (scorer >= 0 && _c.Actions[choice.Action].IsSlide && !SlideFits(w, scorer, choice.Destination, plan))
            {
                excluded |= 1UL << choice.Action;
                var again = _sel.Finish(new CelebrationChoice { Situation = choice.Situation, Intensity = choice.Intensity, Action = -1 },
                    facts, persona, personal, previousAction, excluded, rng);
                again.PersonalFallback = again.PersonalFallback || choice.PersonalUsed;
                choice = again;
            }

            plan.Situation = choice.Situation;
            plan.Intensity = choice.Intensity;
            plan.Action = choice.Action;
            plan.Destination = choice.Destination;
            plan.PersonalUsed = choice.PersonalUsed;
            plan.PersonalFallback = choice.PersonalFallback;

            Vec2 finish = scorer >= 0 ? PlanScorer(w, plan, scorer, k, end, rng, _c.RunCap) : w.Ball;
            // FR-04·11·40: 합류할 동료가 첫 합류 시각 안에 닿을 때까지 득점자 달리기를 줄인다 (상한까지만 달리고 그 자리에서 마무리).
            // 멀리 달려가 버려 아무도 못 오는(= 합류 0명) 일을 막는다. 슬라이드는 도움닫기 거리 아래로 줄이지 않는다
            if (scorer >= 0 && _c.JoinersMax[(int)plan.Intensity] > 0 && plan.Destination != CelebrationDestination.Spot)
            {
                float firstLimit = plan.ShotStart + _c.FirstJoinAfterShot * k;
                float run = Vec2.Distance(ExitPoint(w, scorer, out _), finish);
                var act = _c.Actions[plan.Action];
                float floor = act.IsSlide ? _c.SlideRunUp + act.SlideMax : 0f;
                float full = run;
                var fullSlot = plan.Slots[scorer];
                var fullFinish = finish;
                // 092 T08: 득점자 마무리 정점이 첫 동료 도착보다 늦지 않아야 한다 — 득점자가 멀리(23 m) 달려가 정점이 늦으면(골 6.5 s 뒤) 동료가 먼저 와 달리는
                // 득점자를 붙잡아 득점자가 끝까지 멈추지 못하고 마무리 동작·포옹이 빠졌다(시드 20261143 골 55122)
                float join = BestJoinArrival(w, scorer, finish, k);
                bool ok = join <= firstLimit && plan.Slots[scorer].Apex <= join;
                while (!ok && run - ShortenStep >= floor)
                {
                    run -= ShortenStep;
                    plan.Slots[scorer] = new CelebrationAssignment { Order = -1, Partner = -1 };
                    finish = PlanScorer(w, plan, scorer, k, end, rng, run);
                    join = BestJoinArrival(w, scorer, finish, k);
                    ok = join <= firstLimit && plan.Slots[scorer].Apex <= join;
                }
                if (!ok && run < full) { plan.Slots[scorer] = fullSlot; finish = fullFinish; } // 줄여도 못 오면 원래 거리 (합류는 늦게라도 한다)
            }
            PlanJoiners(w, plan, scorer, finish, k, end, rng);
            if (facts.OwnGoal && w.OwnGoalSlot >= 0) PlanOwnGoal(w, plan, k);
            FillRest(w, plan, rng);
            KeepConcedingAway(w, plan, finish);
            FitToStage(w, plan);
        }

        // ── 득점자 ──

        int Representative(CelebrationWorld w)
        {
            if (w.LastAttackSlot >= 0 && Squad.TeamOfSlot(w.LastAttackSlot) == w.ScoringTeam && w.Active[w.LastAttackSlot]) return w.LastAttackSlot;
            int best = -1;
            float bd = float.MaxValue;
            int s0 = w.ScoringTeam * Squad.SlotsPerTeam;
            for (int s = s0; s < s0 + Squad.SlotsPerTeam; s++)
            {
                if (!w.Active[s] || Squad.IsKeeperSlot(s)) continue;
                float d = Vec2.DistanceSq(w.Pos[s], w.Ball);
                if (d < bd) { bd = d; best = s; }
            }
            return best;
        }

        int FirstOf(CelebrationIntensity i)
        {
            for (int a = 0; a < _c.Actions.Count; a++) if (_c.Actions[a].Has(i)) return a;
            return 0;
        }

        /// <summary>목적지 좌표 (FR-10). 달리기 상한 전.</summary>
        public Vec2 DestinationPoint(CelebrationWorld w, int scorer, CelebrationDestination d, int assist)
        {
            var p = w.Pos[scorer];
            float L = w.Length, W = w.Width;
            switch (d)
            {
                case CelebrationDestination.Corner:
                {
                    float off = _c.DestinationInset[(int)CelebrationDestination.Corner] * 0.70710678f;
                    float x = p.X < L * 0.5f ? off : L - off;
                    float y = p.Y < W * 0.5f ? off : W - off;
                    return new Vec2(x, y);
                }
                case CelebrationDestination.Stand:
                {
                    float inset = _c.DestinationInset[(int)CelebrationDestination.Stand];
                    float dl = p.X, dr = L - p.X, db = p.Y, dt = W - p.Y;
                    float m = DMath.Min(DMath.Min(dl, dr), DMath.Min(db, dt));
                    float cx = Clamp(p.X, inset, L - inset), cy = Clamp(p.Y, inset, W - inset);
                    if (m == db) return new Vec2(cx, inset);
                    if (m == dt) return new Vec2(cx, W - inset);
                    if (m == dl) return new Vec2(inset, cy);
                    return new Vec2(L - inset, cy);
                }
                case CelebrationDestination.Bench:
                {
                    float inset = _c.DestinationInset[(int)CelebrationDestination.Bench];
                    int team = Squad.TeamOfSlot(scorer);
                    float y = _c.BenchSideY <= W * 0.5f ? inset : W - inset;
                    return new Vec2(L * 0.5f + _c.BenchCenterX[team], y);
                }
                case CelebrationDestination.Assister:
                    if (assist >= 0 && w.Active[assist]) return p + (w.Pos[assist] - p) * _c.AssisterMeet; // 중간에서 만남
                    return p;
                default:
                    return p;
            }
        }

        bool SlideFits(CelebrationWorld w, int scorer, CelebrationDestination d, CelebrationPlan plan)
        {
            var start = ExitPoint(w, scorer, out bool inGoal);
            if (inGoal) return false; // 골망 안: 경유점이 하나라 입구 탈출이 우선 — 슬라이드는 고르지 않는다
            var target = Cap(start, DestinationPoint(w, scorer, d, plan.AssistSlot));
            var a = _c.Actions[0];
            for (int i = 0; i < _c.Actions.Count; i++) if (_c.Actions[i].IsSlide) { a = _c.Actions[i]; break; }
            return Vec2.Distance(start, target) >= _c.SlideRunUp + a.SlideMax && InBounds(w, target);
        }

        /// <summary>지금 속도로 감속해 멈추는 지점 (관성, 계획 감속 기준).</summary>
        Vec2 StopPoint(CelebrationWorld w, int s)
        {
            var v = w.Vel[s];
            float sp = v.Length();
            return sp > 1e-3f ? w.Pos[s] + v * (sp / (2f * _c.PlanDecel)) : w.Pos[s];
        }

        /// <summary>감속에 걸리는 시간 (s).</summary>
        float StopTime(CelebrationWorld w, int s) => w.Vel[s].Length() / _c.PlanDecel;

        /// <summary>거리 d를 정지 상태에서 최고 속도 v로 갈 때 걸리는 시간 (가속 여유 v/2a 포함).</summary>
        float RunTime(float d, float v) => RunTime(d, v, 0f);

        /// <summary>
        /// 처음 속도 v0(목표 쪽 성분)에서 가속 a로 v까지 올려 거리 d를 가는 시간. v0 &lt; 0(목표 반대쪽으로 달리는 중)이면 계획 감속으로 먼저 멈추고
        /// (시간 |v0|/감속, 그동안 멀어지는 거리 v0²/(2·감속)) 거기서 다시 출발한다 — 095 T06c: 0으로 자르면 골 순간 반대로 8 m/s 달리던 합류자의
        /// 도착을 1.5 s 일찍 잡아 마지막 합류 시한을 넘겼다(시드 20261142 골 44210 슬롯 3: 계획 5.43 · 실제 6.93 s).
        /// </summary>
        float RunTime(float d, float v, float v0)
        {
            if (d <= 0f) return 0f;
            if (v0 < 0f)
            {
                float back = -v0, dec = _c.PlanDecel;
                return back / dec + RunTime(d + back * back / (2f * dec), v, 0f);
            }
            if (v0 >= v) return d / v;
            float a = _c.PlanAccel;
            float dAcc = (v * v - v0 * v0) / (2f * a);
            if (d <= dAcc) return (DMath.Sqrt(v0 * v0 + 2f * a * d) - v0) / a;
            return (v - v0) / a + (d - dAcc) / v;
        }

        /// <summary>슬롯 s가 지점 to 쪽으로 가진 골 순간 속도 성분.</summary>
        static float Toward(CelebrationWorld w, int s, Vec2 to)
        {
            var d = to - w.Pos[s];
            float l = d.Length();
            return l > 1e-3f ? Vec2.Dot(w.Vel[s], d / l) : 0f;
        }

        /// <summary>골망 안·골대 바로 앞이면 입구 앞 경유점 (FR-90). 관성으로 멈출 지점 기준.</summary>
        Vec2 ExitPoint(CelebrationWorld w, int scorer, out bool via)
        {
            var p = StopPoint(w, scorer);
            float cy = w.Width * 0.5f;
            float gh = _c.GoalHalfWidth, pm = _c.PostMargin;
            bool inGoal = (w.GoalX <= 0f ? p.X < _c.InGoalDepth : p.X > w.Length - _c.InGoalDepth) && DMath.Abs(p.Y - cy) < gh + pm;
            via = inGoal;
            if (!inGoal) return ClampBounds(w, p);
            float x = w.GoalX <= 0f ? _c.GoalExit : w.Length - _c.GoalExit;
            float y = Clamp(p.Y, cy - gh + pm, cy + gh - pm);
            return new Vec2(x, y);
        }

        static Vec2 CapTo(Vec2 from, Vec2 to, float cap)
        {
            var d = to - from;
            float len = d.Length();
            return len > cap && len > 1e-6f ? from + d * (cap / len) : to;
        }

        Vec2 Cap(Vec2 from, Vec2 to)
        {
            var d = to - from;
            float len = d.Length();
            return len > _c.RunCap ? from + d * (_c.RunCap / len) : to;
        }

        public bool InBounds(CelebrationWorld w, Vec2 p)
        {
            float o = _c.BoundsOutside;
            return p.X >= -o && p.Y >= -o && p.X <= w.Length + o && p.Y <= w.Width + o;
        }

        Vec2 ClampBounds(CelebrationWorld w, Vec2 p)
        {
            float o = _c.BoundsOutside;
            return new Vec2(Clamp(p.X, -o, w.Length + o), Clamp(p.Y, -o, w.Width + o));
        }

        /// <summary>득점자 달리기를 줄이는 단위 (m).</summary>
        const float ShortenStep = 2f;

        /// <summary>득점 팀 합류 후보 중 마무리 지점에 가장 먼저 닿는 시각 (없으면 +∞).</summary>
        float BestJoinArrival(CelebrationWorld w, int scorer, Vec2 finish, float k)
        {
            float best = float.PositiveInfinity;
            int s0 = w.ScoringTeam * Squad.SlotsPerTeam;
            for (int s = s0; s < s0 + Squad.SlotsPerTeam; s++)
            {
                if (s == scorer || !w.Active[s] || w.Excluded[s] || Squad.IsKeeperSlot(s)) continue;
                float d = Vec2.Distance(w.Pos[s], finish);
                if (d > _c.Reach) continue;
                float t = _c.ReactMax * k + RunTime(d, _c.RunSpeed, Toward(w, s, finish));
                if (t < best) best = t;
            }
            return best;
        }

        Vec2 PlanScorer(CelebrationWorld w, CelebrationPlan plan, int s, float k, float end, SeedRng rng, float runCap)
        {
            ref var a = ref plan.Slots[s];
            a.Role = CelebrationRole.Scorer;
            a.Code = plan.Action;
            var act = _c.Actions[plan.Action];
            float react = _c.ReactMax * k + w.ScorerDownTime;
            a.Start = react;

            var stop = StopPoint(w, s);
            var start = ExitPoint(w, s, out bool via);
            float moveFrom = DMath.Max(react, StopTime(w, s));
            float viaDist = via ? Vec2.Distance(stop, start) : 0f;
            Vec2 target;
            if (plan.Destination == CelebrationDestination.Spot)
            {
                // 제자리: 이동 ≤ maxMove. 박수 복귀는 자기 진영(센터) 쪽
                var toward = act.Running ? new Vec2(w.Length * 0.5f, w.Width * 0.5f) - start : Vec2.Zero;
                float len = toward.Length();
                target = len > 1e-3f ? start + toward * (DMath.Min(_c.SpotMaxMove, len) / len) : start;
            }
            else target = CapTo(start, DestinationPoint(w, s, plan.Destination, plan.AssistSlot), runCap);

            // 단계 안에 닿는 거리로 줄인다 (FR-11·91): 컷 전 조깅, 컷 뒤 달리기(가속 여유), 비달리기 동작은 진입 시간
            float apexLatest = end - _c.ApexEndMargin * k;
            float entry = act.Running || act.IsSlide ? 0f : _c.FinishEntry * k;
            float runStart = DMath.Max(moveFrom, plan.CutTime);
            float preDistMax = DMath.Min(_c.PreCutMoveMax, DMath.Max(0f, plan.CutTime - moveFrom) * _c.JogSpeed);
            float runBudget = apexLatest - entry - runStart - _c.RunSpeed / (2f * _c.PlanAccel);
            float maxDist = preDistMax + DMath.Max(0f, runBudget) * _c.RunSpeed;
            float dist = Vec2.Distance(start, target) + viaDist;
            if (dist > maxDist)
            {
                float keep = DMath.Max(0f, maxDist - viaDist);
                var d = target - start;
                float l = d.Length();
                target = l > 1e-3f ? start + d * (DMath.Min(keep, l) / l) : start;
                dist = Vec2.Distance(start, target) + viaDist;
            }
            target = ClampBounds(w, target);

            if (act.IsSlide)
            {
                // 경유점 = 슬라이드 시작, 목표 = 슬라이드 끝 (멈춘 자리)
                float slide = rng.Range(act.SlideMin, act.SlideMax);
                var d = target - start;
                float l = d.Length();
                var slideStart = l > slide ? target - d * (slide / l) : start;
                a.HasVia = true;
                a.Via = slideStart;
            }
            else if (via)
            {
                a.HasVia = true;
                a.Via = start;
            }
            a.Target = target;

            // 시각: 정점 = max(샷 시작 + 여유, 도착 + 진입), ≤ 단계 끝 − 여유
            float preDist = DMath.Min(dist, preDistMax);
            float earliestArrive = preDist >= dist ? moveFrom + dist / _c.JogSpeed : runStart + RunTime(dist - preDist, _c.RunSpeed);
            float apexWant = plan.ShotStart + _c.ApexAfterShot * k;
            float apex = DMath.Max(apexWant, earliestArrive + entry);
            if (apex > apexLatest) apex = apexLatest;
            float arrive = act.Running || act.IsSlide ? apex : DMath.Max(DMath.Min(earliestArrive, apex), apex - entry);
            a.Arrive = arrive;
            a.Apex = apex;
            // 속도: 도착 시각에 맞추되 가속 여유를 둔 달리기 상한 — 늦게 닿느니 일찍 닿고 기다린다
            float moveTime = arrive - moveFrom;
            float need = moveTime > 0f ? dist / moveTime : _c.RunSpeed;
            a.Speed = dist < 1e-3f ? 0f : Clamp(need * _c.SpeedMargin, _c.WalkSpeed, _c.RunSpeed);
            return target;
        }

        // ── 동료 ──

        void PlanJoiners(CelebrationWorld w, CelebrationPlan plan, int scorer, Vec2 finish, float k, float end, SeedRng rng)
        {
            int team = w.ScoringTeam;
            int iIdx = (int)plan.Intensity;
            int want = rng.Range(_c.JoinersMin[iIdx], _c.JoinersMax[iIdx]);
            if (scorer < 0 || want <= 0) return;

            float react = _c.ReactMax * k;
            float lastJoin = end - _c.LastJoinEndMargin * k;
            int n = 0;
            int s0 = team * Squad.SlotsPerTeam;
            for (int s = s0; s < s0 + Squad.SlotsPerTeam; s++)
            {
                if (s == scorer || !w.Active[s] || w.Excluded[s] || Squad.IsKeeperSlot(s)) continue;
                float d = Vec2.Distance(w.Pos[s], finish);
                if (d > _c.Reach) continue;
                if (react + RunTime(d, _c.RunSpeed, Toward(w, s, finish)) > lastJoin) continue;
                _order[n] = s;
                _key[n] = s == plan.AssistSlot ? -1f : d;
                n++;
            }
            SortByKey(n);
            int count = DMath.Min(want, n);
            plan.JoinerCount = count;

            ref var sc = ref plan.Slots[scorer];
            var facing = sc.Target - (sc.HasVia ? sc.Via : w.Pos[scorer]);
            float fl = facing.Length();
            facing = fl > 1e-3f ? facing / fl : new Vec2(w.GoalX <= 0f ? 1f : -1f, 0f);
            bool hug = plan.Intensity >= CelebrationIntensity.Normal;
            float ring = _c.JoinRing;
            float firstBy = plan.ShotStart + (_c.FirstJoinAfterShot - _c.JoinLead) * k;

            // 고른 합류자(어시스트 우선 + 가까운 순)를 도착 가능 시각 순으로 다시 세운다: 먼저 닿는 선수가 정면 자리 (FR-04·41)
            for (int i = 0; i < count; i++)
            {
                int s = _order[i];
                var slotGuess = finish + facing * ring;
                _key[i] = react + RunTime(Vec2.Distance(w.Pos[s], slotGuess), _c.RunSpeed, Toward(w, s, slotGuess));
            }
            SortByKey(count);
            plan.JoinerCount = count;

            for (int i = 0; i < count; i++)
            {
                int s = _order[i];
                ref var a = ref plan.Slots[s];
                a.Role = CelebrationRole.Joiner;
                a.Order = i;
                a.Partner = scorer;
                a.Code = hug ? 1 : 0; // 1 포옹 · 0 하이파이브
                var dir = facing.Rotate(Angle(i));
                a.Target = ClampBounds(w, finish + dir * ring);
                a.Start = react;
                float d = Vec2.Distance(w.Pos[s], a.Target);
                float earliest = react + RunTime(d, _c.RunSpeed, Toward(w, s, a.Target));
                // 득점자가 자리 잡은 뒤 도착: 첫 합류는 샷 시작 + 1 s 안, 나머지는 0.3 s 간격, 마지막 ≤ 단계 끝 − 여유
                float want_ = i == 0 ? DMath.Min(firstBy, DMath.Max(sc.Arrive, plan.ShotStart)) : plan.Slots[_order[i - 1]].Arrive + _c.JoinGap * k;
                float arrive = DMath.Min(lastJoin, DMath.Max(earliest, want_));
                a.Arrive = arrive;
                a.Apex = arrive;
                a.Speed = d < 1e-3f ? 0f : Clamp(_c.SpeedMargin * d / DMath.Max(1e-3f, arrive - react), _c.WalkSpeed, _c.RunSpeed);
            }
        }

        void PlanOwnGoal(CelebrationWorld w, CelebrationPlan plan, float k)
        {
            int og = w.OwnGoalSlot;
            ref var a = ref plan.Slots[og];
            a.Role = CelebrationRole.OwnGoalPlayer;
            a.Code = (int)ConcedingReaction.HeadHands;
            a.Target = w.Pos[og];
            a.Start = _c.ReactMax * k;
            a.Apex = a.Start + _c.FinishEntry * k;
            int team = Squad.TeamOfSlot(og);
            int s0 = team * Squad.SlotsPerTeam;
            int n = 0;
            for (int s = s0; s < s0 + Squad.SlotsPerTeam; s++)
            {
                if (s == og || !w.Active[s] || Squad.IsKeeperSlot(s) || plan.Slots[s].Role != CelebrationRole.None) continue;
                _order[n] = s;
                _key[n] = Vec2.Distance(w.Pos[s], w.Pos[og]);
                n++;
            }
            SortByKey(n);
            for (int i = 0; i < DMath.Min(_c.OwnGoalConsolers, n); i++)
            {
                int s = _order[i];
                ref var b = ref plan.Slots[s];
                b.Role = CelebrationRole.Consoler;
                b.Partner = og;
                var d = w.Pos[s] - w.Pos[og];
                float l = d.Length();
                b.Target = l > 1e-3f ? w.Pos[og] + d * (_c.ConsoleDistance / l) : w.Pos[og] + new Vec2(_c.ConsoleDistance, 0f);
                b.Start = _c.ReactMax * k;
                b.Speed = _c.JogSpeed;
                b.Arrive = b.Start + Vec2.Distance(w.Pos[s], b.Target) / _c.JogSpeed;
                b.Apex = b.Arrive;
            }
        }

        void PlanInjury(CelebrationWorld w, CelebrationPlan plan, int scorer, SeedRng rng)
        {
            ref var a = ref plan.Slots[scorer];
            a.Role = CelebrationRole.InjuredScorer;
            a.Target = w.Pos[scorer];
            int team = Squad.TeamOfSlot(scorer);
            int s0 = team * Squad.SlotsPerTeam;
            int n = 0;
            for (int s = s0; s < s0 + Squad.SlotsPerTeam; s++)
            {
                if (s == scorer || !w.Active[s] || w.Excluded[s] || Squad.IsKeeperSlot(s)) continue;
                _order[n] = s;
                _key[n] = Vec2.Distance(w.Pos[s], w.Pos[scorer]);
                n++;
            }
            SortByKey(n);
            int want = DMath.Min(n, rng.Range(_c.InjuryHelpersMin, _c.InjuryHelpersMax));
            for (int i = 0; i < want; i++)
            {
                int s = _order[i];
                ref var b = ref plan.Slots[s];
                b.Role = CelebrationRole.InjuryHelper;
                b.Partner = scorer;
                b.Order = i;
                var dir = new Vec2(1f, 0f).Rotate(Angle(i));
                b.Target = w.Pos[scorer] + dir * _c.HelperDistance;
                b.Start = _c.ReactMax * plan.Scale;
                b.Speed = _c.JogSpeed;
                b.Arrive = b.Start + Vec2.Distance(w.Pos[s], b.Target) / _c.JogSpeed;
                b.Apex = b.Arrive;
            }
        }

        // ── 나머지: 득점 팀 박수·GK, 실점 팀 ──

        void FillRest(CelebrationWorld w, CelebrationPlan plan, SeedRng rng)
        {
            float k = plan.Scale;
            int team = w.ScoringTeam;
            int other = 1 - team;
            int scorer = plan.ScorerSlot;
            Vec2 group = scorer >= 0 ? plan.Slots[scorer].Target : w.Ball;
            float react = _c.ReactMax * k;

            // 득점 팀
            int s0 = team * Squad.SlotsPerTeam;
            for (int s = s0; s < s0 + Squad.SlotsPerTeam; s++)
            {
                if (!w.Active[s] || plan.Slots[s].Role != CelebrationRole.None) continue;
                ref var a = ref plan.Slots[s];
                a.Start = react;
                if (Squad.IsKeeperSlot(s))
                {
                    a.Role = CelebrationRole.TeamKeeper;
                    a.Target = InOwnBox(w, team, w.Pos[s]);
                    // 박스 밖(전진 수비)이면 조깅으로 돌아온다 (FR-43)
                    float gd = Vec2.Distance(w.Pos[s], a.Target);
                    float gs = gd > _c.KeeperJogDistance ? _c.JogSpeed : _c.WalkSpeed;
                    a.Speed = gd < 1e-3f ? 0f : gs;
                    a.Apex = react + _c.FinishEntry * k;
                    a.Arrive = react + gd / gs;
                    continue;
                }
                a.Role = CelebrationRole.Applauder;
                float ownGoalX = w.GoalX <= 0f ? w.Length : 0f;
                bool deep = DMath.Abs(w.Pos[s].X - ownGoalX) < _c.DeepDefenderX * w.Length;
                var to = group - w.Pos[s];
                float l = to.Length();
                float walk = deep ? 0f : rng.Range(_c.ApproachWalkMin, _c.ApproachWalkMax);
                float stopShort = _c.RingMax + _c.ApplaudStopExtra;
                walk = DMath.Min(walk, DMath.Max(0f, l - stopShort));
                a.Target = l > 1e-3f ? w.Pos[s] + to * (walk / l) : w.Pos[s];
                a.Speed = walk > 0f ? _c.WalkSpeed : 0f;
                a.Arrive = react + walk / _c.WalkSpeed;
                a.Apex = a.Arrive;
            }

            // 실점 팀: GK, 골에 가까운 2~3명, 주장 독려, 나머지
            int c0 = other * Squad.SlotsPerTeam;
            var goal = new Vec2(w.GoalX, w.Width * 0.5f);
            int n = 0;
            for (int s = c0; s < c0 + Squad.SlotsPerTeam; s++)
            {
                if (!w.Active[s] || plan.Slots[s].Role != CelebrationRole.None || Squad.IsKeeperSlot(s)) continue;
                _order[n] = s;
                _key[n] = Vec2.Distance(w.Pos[s], goal);
                n++;
            }
            SortByKey(n);
            int near = DMath.Min(n, rng.Range(_c.ConcedingNearMin, _c.ConcedingNearMax));
            int captain = CaptainOf(w, other);
            bool cheer = rng.Bernoulli(_c.CaptainCheer);
            int iIdx = (int)plan.Intensity;

            for (int s = c0; s < c0 + Squad.SlotsPerTeam; s++)
            {
                if (!w.Active[s] || plan.Slots[s].Role != CelebrationRole.None || !Squad.IsKeeperSlot(s)) continue;
                ref var g = ref plan.Slots[s];
                g.Role = CelebrationRole.ConcedingKeeper;
                g.Code = rng.Bernoulli(_c.KeeperKneel / (_c.KeeperKneel + _c.KeeperHandsHips)) ? 0 : 1;
                g.Target = w.Pos[s];
                g.Start = react;
                g.Apex = react + _c.FinishEntry * k;
            }
            for (int i = 0; i < n; i++)
            {
                int s = _order[i];
                ref var a = ref plan.Slots[s];
                a.Start = react;
                a.Target = w.Pos[s];
                if (s == captain && cheer)
                {
                    a.Role = CelebrationRole.ConcedingCaptain;
                    a.Apex = react + _c.FinishEntry * k;
                    continue;
                }
                if (i < near)
                {
                    a.Role = CelebrationRole.ConcedingNear;
                    a.Code = PickReaction(iIdx, rng);
                    a.Apex = react + _c.FinishEntry * k;
                    continue;
                }
                a.Role = CelebrationRole.ConcedingOther;
                a.Code = (int)ConcedingReaction.HandsHips;
                a.Apex = react + _c.FinishEntry * k;
            }
        }

        int PickReaction(int intensity, SeedRng rng)
        {
            var row = _c.ReactionWeights[intensity];
            float sum = 0f;
            for (int i = 0; i < row.Length; i++) sum += row[i];
            float r = rng.NextFloat() * sum, cum = 0f;
            for (int i = 0; i < row.Length; i++)
            {
                cum += row[i];
                if (r < cum && row[i] > 0f) return i;
            }
            return row.Length - 1;
        }

        int CaptainOf(CelebrationWorld w, int team)
        {
            int c = w.CaptainSlot[team];
            if (c >= 0 && w.Active[c]) return c;
            int best = -1;
            float bl = -1f;
            int s0 = team * Squad.SlotsPerTeam;
            for (int s = s0; s < s0 + Squad.SlotsPerTeam; s++)
                if (w.Active[s] && !Squad.IsKeeperSlot(s) && w.Leadership[s] > bl) { bl = w.Leadership[s]; best = s; }
            return best;
        }

        Vec2 InOwnBox(CelebrationWorld w, int team, Vec2 p)
        {
            float ownGoalX = w.GoalX <= 0f ? w.Length : 0f;
            float cy = w.Width * 0.5f;
            float m = _c.PostMargin, pd = _c.PenaltyDepth, ph = _c.PenaltyHalfWidth;
            float x0 = ownGoalX <= 0f ? m : w.Length - pd + m;
            float x1 = ownGoalX <= 0f ? pd - m : w.Length - m;
            return new Vec2(Clamp(p.X, x0, x1), Clamp(p.Y, cy - ph + m, cy + ph - m));
        }

        /// <summary>FR-53: 실점 팀 목표가 득점자 그룹(마무리 지점) 3 m + 합류 원 안이면 밖으로 민다.</summary>
        void KeepConcedingAway(CelebrationWorld w, CelebrationPlan plan, Vec2 finish)
        {
            if (plan.ScorerSlot < 0) return;
            int other = 1 - w.ScoringTeam;
            float r = _c.KeepOut + _c.RingMax + _c.KeepOutRingExtra;
            int c0 = other * Squad.SlotsPerTeam;
            for (int s = c0; s < c0 + Squad.SlotsPerTeam; s++)
            {
                ref var a = ref plan.Slots[s];
                if (a.Role == CelebrationRole.None) continue;
                var d = a.Target - finish;
                float l = d.Length();
                if (l >= r) continue;
                var dir = l > 1e-3f ? d / l : new Vec2(w.GoalX <= 0f ? 1f : -1f, 0f);
                a.Target = ClampBounds(w, finish + dir * r);
                a.Speed = a.Speed > 0f ? a.Speed : _c.WalkSpeed;
            }
        }

        /// <summary>
        /// FR-01·05: 모든 동작은 단계 안에서 끝난다 — 정점 ≤ 단계 끝 − 여유, 도착이 늦으면 같은 속도로 닿는 거리까지 목표를 당긴다.
        /// 단계가 반응 시간보다 짧으면 제자리(속도 0).
        /// </summary>
        void FitToStage(CelebrationWorld w, CelebrationPlan plan)
        {
            float limit = DMath.Max(0f, plan.Stage - _c.ApexEndMargin * plan.Scale);
            for (int s = 0; s < Squad.Slots; s++)
            {
                ref var a = ref plan.Slots[s];
                if (a.Role == CelebrationRole.None) continue;
                if (a.Start > limit) a.Start = limit;
                if (a.Apex > limit) a.Apex = limit;
                if (a.Arrive <= limit) continue;
                var from = a.HasVia ? a.Via : w.Pos[s];
                float avail = DMath.Max(0f, limit - a.Start) * a.Speed;
                if (a.HasVia)
                {
                    // 경유점 뒤 구간만 줄인다 (경유점까지는 그대로 — 골망 탈출·슬라이드 시작)
                    avail -= Vec2.Distance(w.Pos[s], a.Via);
                    if (avail < 0f) { a.Target = a.Via; avail = 0f; }
                }
                var d = a.Target - from;
                float l = d.Length();
                if (l > avail && l > 1e-3f) a.Target = from + d * (avail / l);
                a.Arrive = limit;
                if (avail <= 0f && !a.HasVia) a.Speed = 0f;
            }
        }

        // ── 도우미 ──

        void SortByKey(int n)
        {
            // 삽입 정렬 (안정): 키 오름차순, 동률은 슬롯 번호 (입력이 슬롯 오름차순이라 안정 정렬로 충분)
            for (int i = 1; i < n; i++)
            {
                int o = _order[i];
                float kk = _key[i];
                int j = i - 1;
                while (j >= 0 && (_key[j] > kk || (_key[j] == kk && _order[j] > o)))
                {
                    _order[j + 1] = _order[j];
                    _key[j + 1] = _key[j];
                    j--;
                }
                _order[j + 1] = o;
                _key[j + 1] = kk;
            }
        }

        static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
    }
}
