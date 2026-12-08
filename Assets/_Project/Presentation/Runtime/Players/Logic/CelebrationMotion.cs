using System;
using System.Collections.Generic;
using RoadToPro.Core.Math;
using RoadToPro.MatchEngine.Match.Celebration;

namespace RoadToPro.Presentation.Players.Logic
{
    /// <summary>
    /// 골 세리머니 재생 규칙 (specs/060 FR-03~05·41·63·83). 시뮬 계획(<see cref="CelebrationCue"/>)의 역할·코드 → 클립,
    /// 정점 프레임을 계획 정점 시각에 맞춘 시작 시각, 포옹 방향·손 맞춤. 루트 위치는 시뮬 기록 그대로(054 FR-01·02).
    /// </summary>
    public static class CelebrationMotion
    {
        /// <summary>포옹 상대 몸 반두께(m, 기준 키) — 손바닥이 닿는 등 표면.</summary>
        public const float BackDepth = 0.12f;
        /// <summary>손 맞춤 이동 상한 (m) — 넘으면 맞추지 않는다(팔이 꺾여 보이지 않게).</summary>
        public const float ReachMax = 0.45f;
        /// <summary>손 유지 구간 들어가기·풀기 (s).</summary>
        public const float HoldBlend = 0.2f;
        /// <summary>달리며 하는 동작을 도착 전 몇 초부터 쓰나 (s).</summary>
        public const float RunLead = 2.0f;
        /// <summary>포옹 방향 맞추기: 도착 이만큼 전부터 (s).</summary>
        public const float FaceLead = 0.4f;
        /// <summary>포옹 방향 고정을 단계 끝 뒤 이만큼 더 둔다 — 서 있는 채 풀리면 회전 상한(프레임당 20°)으로 빨리 돌아 발이 미끄러진다. 복귀 걸음이 시작된 뒤 풀린다.</summary>
        public const float FaceTail = 0.8f;
        /// <summary>제자리 동작은 시뮬 속도가 이 값 이하일 때 시작하고, 이 값을 넘으면 끝난다(걷기가 이어받음) — 몸이 움직이는데 발이 서 있는 동작을 하면 미끄러진다 (FR-83).</summary>
        public const float StillStart = 0.3f, StillEnd = 0.5f;
        /// <summary>포옹 접촉 시각으로 보는 합류자 속도 상한 (m/s).</summary>
        public const float MeetSpeed = 1.0f;

        /// <summary>역할·코드 → 클립 인덱스 (없으면 −1: 동작 없음 = 로코모션·서기).</summary>
        public static int ClipFor(ClipLibrary lib, CelebrationCatalog c, in CelebrationCue q)
        {
            if (c == null) return -1;
            string id;
            switch (q.Role)
            {
                case CelebrationRole.Scorer: id = q.Code >= 0 && q.Code < c.Actions.Count ? c.Actions[q.Code].Clip : null; break;
                case CelebrationRole.Joiner: id = q.Code == 1 ? c.ClipJoinerHug : c.ClipHighFive; break;
                case CelebrationRole.Applauder: id = c.ClipWalkClap; break;
                case CelebrationRole.TeamKeeper: id = c.ClipTeamKeeper; break;
                case CelebrationRole.ConcedingKeeper: id = c.ReactionClips[q.Code == 0 ? (int)ConcedingReaction.Kneel : (int)ConcedingReaction.HandsHips]; break;
                case CelebrationRole.ConcedingNear:
                case CelebrationRole.OwnGoalPlayer: id = q.Code >= 0 && q.Code < c.ReactionClips.Length ? c.ReactionClips[q.Code] : null; break;
                case CelebrationRole.ConcedingCaptain: id = c.ClipEncourage; break;
                case CelebrationRole.ConcedingOther: id = c.ReactionClips[(int)ConcedingReaction.HandsHips]; break;
                case CelebrationRole.Consoler: id = c.ClipJoinerHug; break;
                default: id = null; break; // 부상 도우미·부상 득점자: 서기
            }
            return id == null ? -1 : lib.IndexOf(id);
        }

        /// <summary>득점자가 포옹을 받나 (합류자 중 포옹 코드가 있음) — 첫 포옹 합류자의 도착 시각, 없으면 +∞.</summary>
        public static float FirstHugArrive(HighlightData d, int scorer, int goalIndex)
        {
            float best = float.PositiveInfinity;
            foreach (var q in d.Celebrations)
                if (q.GoalIndex == goalIndex && q.Role == CelebrationRole.Joiner && q.Partner == scorer && q.Code == 1 && q.Arrive < best) best = q.Arrive;
            return best;
        }

        /// <summary>합류자·위로하는 선수는 도착 직전부터 단계 끝까지 상대를 본다. 득점자는 첫 포옹부터 첫 합류자를 본다 (FR-41).</summary>
        public static List<(int e, float t0, float t1, float yaw)> FacingOverrides(HighlightData d)
        {
            var o = new List<(int, float, float, float)>();
            foreach (var q in d.Celebrations)
            {
                if ((q.Role != CelebrationRole.Joiner && q.Role != CelebrationRole.Consoler) || q.Partner < 0) continue;
                float t0 = Math.Max(d.StartTime, q.Arrive - FaceLead), t1 = Math.Min(d.EndTime, q.StageEnd + FaceTail);
                if (q.Role == CelebrationRole.Joiner && q.Code != 1) continue; // 하이파이브는 방향 고정 없음
                if (t1 <= t0) continue;
                var me = d.Pos(q.Entity, q.Arrive);
                var them = d.Pos(q.Partner, q.Arrive);
                var at = them - me;
                if (at.X * at.X + at.Z * at.Z < 1e-4f) continue;
                o.Add((q.Entity, t0, t1, (float)Math.Atan2(at.X, at.Z)));
                if (q.Order == 0 && q.Role == CelebrationRole.Joiner && q.Code == 1)
                    o.Add((q.Partner, Math.Max(t0, q.Arrive), t1, (float)Math.Atan2(-at.X, -at.Z)));
            }
            return o;
        }
    }

    /// <summary>선수 한 명의 손 유지 구간 (060 포옹·위로): 구간 동안 손 이동량 고정, 앞뒤 <see cref="CelebrationMotion.HoldBlend"/> 평활.</summary>
    public sealed class HandHoldTrack
    {
        readonly List<(float t0, float t1, Vec3 reach, int hands)> _spans = new List<(float, float, Vec3, int)>();

        public int Count => _spans.Count;
        public (float t0, float t1, Vec3 reach, int hands) Get(int i) => _spans[i];

        public void Add(float t0, float t1, Vec3 reach, int hands)
        {
            if (t1 <= t0 || hands == 0) return;
            _spans.Add((t0, t1, reach, hands));
        }

        public void Sample(float t, out Vec3 reach, out int hands, out float weight)
        {
            reach = Vec3.Zero;
            hands = 0;
            weight = 0f;
            for (int i = 0; i < _spans.Count; i++)
            {
                var s = _spans[i];
                if (t <= s.t0 - CelebrationMotion.HoldBlend || t >= s.t1) continue;
                float w = Smooth((t - (s.t0 - CelebrationMotion.HoldBlend)) / CelebrationMotion.HoldBlend) * Smooth((s.t1 - t) / CelebrationMotion.HoldBlend);
                if (w <= weight) continue;
                weight = w;
                reach = s.reach * w;
                hands = s.hands;
            }
        }

        static float Smooth(float x)
        {
            x = x < 0f ? 0f : x > 1f ? 1f : x;
            return x * x * (3f - 2f * x);
        }
    }

    public sealed partial class AnimPlan
    {
        readonly HandHoldTrack[] _hold = NewHold();

        static HandHoldTrack[] NewHold()
        {
            var a = new HandHoldTrack[HighlightData.Entities];
            for (int i = 0; i < a.Length; i++) a[i] = new HandHoldTrack();
            return a;
        }

        public HandHoldTrack HoldTrack(int e) => _hold[e];

        /// <summary>
        /// 060 FR-84: 시각 t가 세리머니 단계 안이면 클로즈업 머리 우선 = 득점자, 첫 합류자(순서 0). 아니면 −1. 할당 없음.
        /// </summary>
        public void CelebrationFocus(float t, out int first, out int second)
        {
            first = -1;
            second = -1;
            var list = _d.Celebrations;
            for (int i = 0; i < list.Count; i++)
            {
                var q = list[i];
                if (t < q.GoalTime || t > q.StageEnd) continue;
                if (q.Role == MatchEngine.Match.Celebration.CelebrationRole.Scorer) first = q.Entity;
                else if (q.Role == MatchEngine.Match.Celebration.CelebrationRole.Joiner && q.Order == 0) second = q.Entity;
            }
        }

        /// <summary>
        /// 060: 세리머니 지시 → 액션 타임라인. 정점 프레임을 계획 정점 시각에 맞추고(FR-03), 단계 끝에서 풀린다(FR-05, 액션 페이드).
        /// 득점자는 마무리 동작 뒤 포옹을 받으면 포옹 받기로 잇는다. 합류자·위로는 접촉 프레임을 도착 시각에 맞추고 손을 상대 등에 붙인다(FR-41).
        /// </summary>
        void BuildCelebrations()
        {
            var cat = _d.CelebrationCatalog;
            if (cat == null || _d.Celebrations.Count == 0) return;
            foreach (var q in _d.Celebrations)
            {
                int e = q.Entity;
                if (e < 0 || e >= HighlightData.Players) continue;
                int clip = CelebrationMotion.ClipFor(_lib, cat, q);
                if (clip < 0) continue;
                var c = _lib.Get(clip);
                var tl = _tl[e];
                float end = Math.Min(q.StageEnd, _d.EndTime);
                float start;
                float anchor; // 접촉(정점) 시각
                if (c.CelRunning)
                {
                    start = Math.Max(q.GoalTime + cat.ReactMax, q.Arrive - RunLeadOf(q));
                    anchor = start;
                    if (q.Role != CelebrationRole.Applauder) end = Math.Min(end, q.Arrive + 0.5f);
                }
                else if (c.CelTouchFrame >= 0 && (q.Role == CelebrationRole.Joiner || q.Role == CelebrationRole.Consoler))
                {
                    anchor = MeetTime(q, cat); // 계획 도착이 아니라 기록에서 실제로 만난 시각 (늦거나 빨라도 접촉 프레임이 맞는다)
                    start = anchor - c.CelTouchFrame / ClipInfo.Fps;
                }
                else
                {
                    anchor = q.Apex;
                    start = anchor - Math.Max(0, c.CelApex) / ClipInfo.Fps;
                }
                start = Math.Max(start, tl.EarliestStart(Math.Max(_d.StartTime, start), false));
                // 제자리 동작(달리지 않는 클립)은 서 있을 때만 — 득점자·합류자는 계획상 멈춘 뒤라 영향이 작다
                if (!c.CelRunning)
                {
                    float s0 = StillFrom(e, start, end);
                    if (s0 > start + 0.5f && q.Role != CelebrationRole.Scorer) start = s0;
                    float stageEnd = end;
                    // 092 T08: 득점자는 정점 시각이 고정이고 계획상 그 순간 도착한다 — 정점 0.2 s 전부터 서 있기를 요구하면 늦게 도착하는 득점자(골 6.5 s 뒤 도착,
                    // 시드 20261143 골 55122)의 마무리 동작이 통째로 빠진다. 득점자는 정점부터만 본다(달려오며 하는 무릎 슬라이드 등)
                    end = Math.Min(end, MovingFrom(e, Math.Max(start, q.Role == CelebrationRole.Scorer ? anchor : anchor - 0.2f), end));
                    // 잠깐 멈췄다 다시 움직인 경우(감속 중 한순간 정지) — 다음에 서 있는 구간으로 옮긴다 (득점자는 정점 시각 고정이라 제외)
                    float lead = anchor - start;
                    while (start >= end - ActionFadeOut && q.Role != CelebrationRole.Scorer && end < stageEnd - ActionFadeOut)
                    {
                        float s1 = StillFrom(e, end, stageEnd);
                        if (s1 >= stageEnd - ActionFadeOut) break;
                        start = s1;
                        anchor = s1 + lead;
                        end = Math.Min(stageEnd, MovingFrom(e, s1, stageEnd));
                    }
                }
                if (start >= end - ActionFadeOut) continue;

                // 득점자: 포옹을 받으면 마무리 동작 정점 뒤 포옹 받기로 잇는다
                if (q.Role == CelebrationRole.Scorer)
                {
                    float hug = FirstHugMeet(e, q.GoalIndex, cat); // 계획 도착이 아니라 기록에서 실제로 만난 시각 — 달려오는 동료에게 먼저 숙여 안지 않게
                    int recv = _lib.IndexOf(cat.ClipScorerHug);
                    // 마무리 동작을 시작하기 전에 이미 동료가 안으러 와 있으면 혼자 하는 동작(팔 벌리기 등)은 건너뛰고 포옹 받기만 —
                    // 곁에 선 동료 몸으로 팔을 뻗지 않는다 (FR-41 접촉, AC-06). 포옹 받기도 서 있는 구간에서만
                    if (recv >= 0 && hug <= start)
                    {
                        var rc = _lib.Get(recv);
                        float stageEnd = Math.Min(q.StageEnd, _d.EndTime);
                        float rs = StillFrom(e, Math.Max(start, hug - Math.Max(0, rc.CelTouchFrame) / ClipInfo.Fps), stageEnd);
                        float re = Math.Min(stageEnd, MovingFrom(e, rs, stageEnd));
                        if (rs < re - ActionFadeOut) tl.Add(new ActionChoice(recv, rs, 1f, Math.Max(rs, hug), re, 1f, Vec3.Zero, false), false, -1);
                        continue;
                    }
                    if (recv >= 0 && hug < end)
                    {
                        var rc = _lib.Get(recv);
                        float rs = Math.Max(hug - Math.Max(0, rc.CelTouchFrame) / ClipInfo.Fps, anchor + 0.3f);
                        if (rs < end)
                        {
                            tl.Add(new ActionChoice(clip, start, 1f, anchor, Math.Min(end, rs + ActionFadeOut), 1f, Vec3.Zero, false), false, -1);
                            tl.Add(new ActionChoice(recv, rs, 1f, Math.Max(rs, hug), end, 1f, Vec3.Zero, false), false, -1);
                            continue;
                        }
                    }
                }
                tl.Add(new ActionChoice(clip, start, 1f, anchor, end, 1f, Vec3.Zero, false), false, -1);

                // 포옹·위로 손: 상대 등 표면으로 (손–몸 ≤ 5 cm, FR-41)
                if (c.CelTouchFrame >= 0 && q.Partner >= 0 && (q.Role == CelebrationRole.Joiner || q.Role == CelebrationRole.Consoler) && q.Code != 0)
                    AddHugHold(e, q, c, anchor, end);
            }
        }

        static float RunLeadOf(in CelebrationCue q) => CelebrationMotion.RunLead;

        /// <summary>[from, to]에서 시뮬 속도가 처음 StillStart 이하인 시각 (없으면 to).</summary>
        float StillFrom(int e, float from, float to)
        {
            for (float t = from; t <= to; t += 1f / HighlightData.FrameRate)
                if (SpeedAt(e, t) <= CelebrationMotion.StillStart) return t;
            return to;
        }

        /// <summary>[from, to]에서 시뮬 속도가 처음 StillEnd를 넘는 시각 (없으면 to).</summary>
        float MovingFrom(int e, float from, float to)
        {
            for (float t = from; t <= to; t += 1f / HighlightData.FrameRate)
                if (SpeedAt(e, t) > CelebrationMotion.StillEnd) return t;
            return to;
        }

        /// <summary>득점자 e에게 포옹하러 온 합류자 중 기록에서 처음 실제로 만난 시각 (<see cref="MeetTime"/>). 없으면 +∞.</summary>
        float FirstHugMeet(int e, int goalIndex, CelebrationCatalog cat)
        {
            float best = float.PositiveInfinity;
            foreach (var j in _d.Celebrations)
                if (j.GoalIndex == goalIndex && j.Role == CelebrationRole.Joiner && j.Partner == e && j.Code == 1)
                {
                    float m = MeetTime(j, cat);
                    if (m < best) best = m;
                }
            return best;
        }

        /// <summary>합류자가 상대 곁(합류 원 최대 + 0.1 m)에 들어와 걷는 속도 이하(≤ <see cref="CelebrationMotion.MeetSpeed"/>)가 된 첫 기록 시각 —
        /// 아직 달려오는 중에 포옹 자세(앞으로 숙여 안기)를 시작하면 몸통이 상대 몸에 들어간다 (2026-11-27). 끝까지 못 오면 계획 도착 시각.</summary>
        float MeetTime(in CelebrationCue q, CelebrationCatalog cat)
        {
            if (q.Partner < 0) return q.Arrive;
            float r = cat.RingMax + 0.1f;
            float from = Math.Max(_d.StartTime, q.Arrive - 1.5f), to = Math.Min(_d.EndTime, q.StageEnd);
            for (float t = from; t <= to; t += 1f / HighlightData.FrameRate)
            {
                var a = _d.Pos(q.Entity, t);
                var b = _d.Pos(q.Partner, t);
                float dx = a.X - b.X, dz = a.Z - b.Z;
                if (dx * dx + dz * dz <= r * r && SpeedAt(q.Entity, t) <= CelebrationMotion.MeetSpeed) return t;
            }
            return q.Arrive;
        }

        void AddHugHold(int e, in CelebrationCue q, ClipInfo c, float at, float end)
        {
            float sc = ScaleOf(e);
            float yaw = _yaw.At(e, at);
            var me = _d.Pos(e, at);
            var them = _d.Pos(q.Partner, at);
            var palm = (c.CelPalmL + c.CelPalmR) * 0.5f;
            var palmW = me + RotY(palm * sc, yaw);
            var n = them - me;
            n = new Vec3(n.X, 0f, n.Z);
            float l = n.Length();
            if (l < 1e-3f) return;
            n = n / l;
            // 상대 등 = 상대 중심 + (나 → 상대 방향) × 반두께, 높이는 클립 손바닥 높이 그대로
            var target = new Vec3(them.X + n.X * CelebrationMotion.BackDepth * ScaleOf(q.Partner), palmW.Y, them.Z + n.Z * CelebrationMotion.BackDepth * ScaleOf(q.Partner));
            var reach = target - palmW;
            if (reach.Length() > CelebrationMotion.ReachMax) return;
            _hold[e].Add(at, end, reach, 3);
        }
    }
}
