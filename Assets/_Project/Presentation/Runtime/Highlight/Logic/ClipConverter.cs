using System;
using System.Collections.Generic;
using RoadToPro.Core.Math;
using RoadToPro.Core.Pitch;
using RoadToPro.MatchEngine.Match.Events;
using HeaderOutcome = RoadToPro.MatchEngine.Actions.HeaderOutcome;
using RoadToPro.MatchEngine.Match;
using RoadToPro.MatchEngine.Match.Replay;
using RoadToPro.MatchEngine.Match.Stages;
using RoadToPro.Presentation.Players.Logic;

namespace RoadToPro.Presentation.Highlight.Logic
{
    /// <summary>
    /// 006 재구성 클립을 재생 입력으로 옮긴다 (specs/041 FR-02·03). 좌표는 044 FR-01 (X = x − L/2, Y = 높이, Z = y − W/2).
    /// 정면 각은 시뮬 atan2(fy, fx)에서 애니메이션 규약 atan2(fx, fy)로 바꾸고 프레임 사이 연속이 되게 푼다.
    /// </summary>
    public static class ClipConverter
    {
        const int FirstActionKind = 200, EndActionKind = 600;
        const double HalfPi = Math.PI * 0.5d, TwoPi = Math.PI * 2d;

        /// <summary>시뮬 이벤트의 재생 시각. 서브스텝이 없는 이벤트(틱 시작)는 틱 시작 시각이다.</summary>
        /// <summary>
        /// 092 FR-01·02: 접촉 이벤트 시각 = 그 이벤트 공 위치(SimEvent X·Y·Z)가 속한 시각. 공 적분 뒤에 판정하는 이벤트(받기·캐치 등)의 공은
        /// 서브스텝 끝 위치라 <see cref="EventTime"/>(서브스텝 시작)에 한 서브스텝을 더한다(<see cref="EventBallTiming"/>, 092 T01 실측).
        /// 그래야 화면 공 접촉 키가 기록 궤적 위에 놓여 접촉 직전에 공이 따라잡지 않는다. 클립 마지막 프레임은 넘지 않는다.
        /// </summary>
        public static double ContactTime(ReplayClip clip, in SimEvent e)
        {
            double t = EventTime(e), c = t + EventBallTiming.Offset(e.Kind, e.Part);
            double last = clip.Frames[clip.Frames.Length - 1].Index / (double)HighlightData.FrameRate;
            return c > last && t <= last ? last : c;
        }

        /// <summary>재생이 동작으로 옮기는 액션 이벤트 종류 범위 (092: 이벤트 공 시각 실측 대상과 같게).</summary>
        public static bool IsActionKind(SimEventKind k) => (int)k >= FirstActionKind && (int)k < EndActionKind;

        public static double EventTime(in SimEvent e) =>
            e.Tick * 0.1d + Math.Max((int)e.Substep, 0) * 0.01d;

        public static HighlightData ToHighlight(ReplayClip clip, PitchSpec pitch)
        {
            if (clip == null) throw new ArgumentNullException(nameof(clip));
            if (clip.Frames.Length < 2) throw new ArgumentException("프레임 2개 이상이 필요하다");

            float halfL = pitch.LengthM * 0.5f, halfW = pitch.WidthM * 0.5f;
            var data = new HighlightData(clip.Frames[0].Index / HighlightData.FrameRate, clip.Frames.Length);
            var lastYaw = new float[HighlightData.Entities];
            var hasYaw = new bool[HighlightData.Entities];

            for (int f = 0; f < clip.Frames.Length; f++)
            {
                var src = clip.Frames[f];
                for (int e = 0; e < HighlightData.Entities; e++)
                {
                    int r = e < HighlightData.Players ? e : ReplayFrame.FirstOfficial + (e - HighlightData.Players);
                    bool present = src.Hints[r] != MotionHint.Absent;
                    float yaw = lastYaw[e];
                    if (present)
                    {
                        yaw = (float)(HalfPi - src.Yaw(r));
                        if (hasYaw[e]) yaw += (float)(TwoPi * Math.Round((lastYaw[e] - yaw) / TwoPi));
                        lastYaw[e] = yaw;
                        hasYaw[e] = true;
                    }
                    data.Set(f, e, src.X(r) - halfL, src.Y(r) - halfW, yaw, present);
                }
                data.Ball[f] = new Vec3(
                    src.X(ReplayFrame.BallEntity) - halfL,
                    src.Z(ReplayFrame.BallEntity),
                    src.Y(ReplayFrame.BallEntity) - halfW);
                data.BallOwner[f] = (short)src.BallOwnerSlot;
                if (f > 0) MarkBreaks(data, clip.Frames[f - 1], src, f);
            }
            MarkPlacementEvents(data, clip);

            foreach (var ev in clip.Events)
            {
                if ((int)ev.Kind < FirstActionKind || (int)ev.Kind >= EndActionKind) continue;
                if (ev.Kind == SimEventKind.DiveStart)
                {
                    // 011 FR-91: 접촉 이벤트가 있는 다이빙은 접촉 이벤트가 동작을 정한다. 없으면(실점) 예정 접촉 시각·지점에 닿지 않는 다이빙
                    if (HasKeeperContact(clip, ev)) continue;
                    double dt = EventTime(ev) + ev.F0;
                    int df = FrameIndex(clip, dt);
                    int de = SlotOf(clip.Frames[df], ev.PlayerId);
                    if (de < 0) continue;
                    // 080 T02: 방향·높이(A)를 재생으로 넘긴다 — 높이 구간별 다이빙 클립 (080 FR-01·03).
                    // 080 FR-05: 이어진 골이 손끝 플래그(Goal B)를 가지면 DiveStart B에 옮긴다 — 손끝이 공에 닿아 보이게
                    var dive = ev;
                    if (FingertipGoalAfter(clip, ev)) dive.B |= EventCodes.Fingertip;
                    data.Events.Add(new AnimEvent((float)dt, ev.Seq, ev.Kind, de, -1, BodyPart.Hand, ActionOutcome.Fail,
                        EventBall(ev, data.Ball[df], pitch), BallVelocityAfter(data, df), KeeperMotion.PackFlags(dive)));
                    continue;
                }
                double time = ContactTime(clip, ev); // 092 FR-01·02: 이벤트 공 위치가 속한 시각 (공 적분 뒤 판정 = 서브스텝 끝)
                int frame = FrameIndex(clip, time);
                int entity = SlotOf(clip.Frames[frame], ev.PlayerId);
                if (entity < 0) continue;
                // 070: 태클은 공을 따냈으면 Win, 빗나갔으면 Fail(공에 닿지 않는 동작, 054 FR-36) — A 비트
                // 092 FR-18: 이겼지만 공에 닿지 않은 태클(캐리어가 공을 놓침)은 공에 맞추지 않는 동작 — 빗나간 태클과 같이 재생
                var outcome = ev.Kind == SimEventKind.Tackle ? ((ev.A & EventCodes.TackleWon) != 0 && (ev.A & EventCodes.TackleNoBall) == 0 ? ActionOutcome.Win : ActionOutcome.Fail) : ActionOutcome.Success;
                data.Events.Add(new AnimEvent((float)time, ev.Seq, ev.Kind, entity, SlotOf(clip.Frames[frame], ev.OtherId), ev.Part,
                    // 092 T03a: 접촉 공 위치가 아닌 이벤트(판정 단계 테이크온·탈취 = 선수 위치, 부위 없는 볼 회수)는 공 키로 쓰면 화면 공이 튄다 — 그 시각 기록 공
                    outcome, EventBallTiming.BallPosIsContact(ev.Kind, ev.Part, ev.Substep) ? EventBall(ev, data.Ball[frame], pitch) : data.BallAt((float)time),
                    BallVelocityAfter(data, frame), KeeperMotion.PackFlags(ev)));
            }
            AddMissedJumps(clip, data, (float)halfL, pitch);
            AddCelebrations(clip, data, pitch);
            return data;
        }

        /// <summary>
        /// 060 FR-63: 세리머니 계획 이벤트(<see cref="SimEventKind.CelebrationAssign"/>) → 재생 지시. 단계 끝 = 이어지는 복귀 단계 전환 시각
        /// (없으면 골 + 7 s). 선수 슬롯은 골 순간 프레임의 선수 id로 찾는다.
        /// </summary>
        static void AddCelebrations(ReplayClip clip, HighlightData data, PitchSpec pitch)
        {
            const float DefaultStage = 7f;
            foreach (var ev in clip.Events)
            {
                if (ev.Kind != SimEventKind.CelebrationAssign) continue;
                double t0 = EventTime(ev);
                int frame = FrameIndex(clip, t0);
                int entity = SlotOf(clip.Frames[frame], ev.PlayerId);
                if (entity < 0) continue;
                int partner = ev.OtherId >= 0 ? SlotOf(clip.Frames[frame], ev.OtherId) : -1;
                float stageEnd = (float)t0 + DefaultStage;
                foreach (var e2 in clip.Events)
                    if (e2.Kind == SimEventKind.DeadBallPhase && e2.A == (int)RoadToPro.MatchEngine.Match.Flow.DeadBallPhase.Return && EventTime(e2) > t0)
                    {
                        stageEnd = (float)EventTime(e2);
                        break;
                    }
                var target = new Vec3(ev.X * pitch.LengthM - pitch.LengthM * 0.5f, 0f, ev.Y * pitch.WidthM - pitch.WidthM * 0.5f);
                data.Celebrations.Add(new CelebrationCue(entity, partner, (RoadToPro.MatchEngine.Match.Celebration.CelebrationRole)(ev.A & 0xFF), ev.A >> 8,
                    ((ev.B >> 8) & 0xFF) - 1, ev.B >> 16, (RoadToPro.MatchEngine.Match.Celebration.CelebrationIntensity)(ev.B & 0xF),
                    (float)t0, (float)t0 + ev.F0, (float)t0 + ev.F1, stageEnd, target));
            }
        }

        /// <summary>
        /// 083 FR-01: Missed 결과 Header 이벤트(B = 기록 첫 번호 + 1)마다 승자·가장 가까운 상대 참여자의 경합 기록을 재생 시각으로 옮긴다.
        /// GK가 자기 박스 안이면(011 손 처리) 동작 없음 사유로, 기록이 클립에 없으면(넘침·창 밖) 기록 없음 사유로 남긴다.
        /// </summary>
        static void AddMissedJumps(ReplayClip clip, HighlightData data, float halfL, PitchSpec pitch)
        {
            const double dt = 0.01d; // 서브스텝 (EventTime과 같은 축)
            foreach (var ev in clip.Events)
            {
                if (ev.Kind != SimEventKind.Header || ev.A != (int)HeaderOutcome.Missed || ev.B <= 0) continue;
                int frame = FrameIndex(clip, EventTime(ev));
                int win = SlotOf(clip.Frames[frame], ev.PlayerId);
                int opp = ev.OtherId >= 0 ? SlotOf(clip.Frames[frame], ev.OtherId) : -1;
                bool wf = win < 0, of = opp < 0;
                foreach (var r in clip.Aerials)
                {
                    if (r.GroupFirst != ev.B - 1 || (r.Slot != win && r.Slot != opp)) continue;
                    if (r.Slot == win) wf = true; else of = true;
                    float apex = (float)(r.ApexSubstep * dt);
                    string skip = Squad.IsKeeperSlot(r.Slot) && InPenaltyBox(data, r.Slot, apex, halfL) ? MissedJumpMotion.ReasonKeeperBox : null;
                    data.AerialJumps.Add(new AerialJump(r.Slot, ev.Seq, (float)(r.JumpSubstep * dt), apex, (float)(r.LandSubstep * dt), r.ApexHeight, r.Won, skip));
                }
                float t = (float)EventTime(ev);
                if (!wf) data.AerialJumps.Add(new AerialJump(win, ev.Seq, t, t, t, 0f, true, MissedJumpMotion.ReasonNoRecord));
                if (!of) data.AerialJumps.Add(new AerialJump(opp, ev.Seq, t, t, t, 0f, false, MissedJumpMotion.ReasonNoRecord));
            }
        }

        /// <summary>엔티티가 시각 t에 어느 쪽이든 페널티 박스 안인가 (GK는 상대 박스에 가지 않으므로 = 자기 박스). 좌표는 중앙 원점.</summary>
        static bool InPenaltyBox(HighlightData d, int e, float t, float halfL)
        {
            var p = d.Pos(e, Math.Max(d.StartTime, Math.Min(d.EndTime, t)));
            return Math.Abs(p.X) >= halfL - PhysicsStage.BoxDepth && Math.Abs(p.Z) <= PhysicsStage.BoxHalfWidth;
        }

        /// <summary>다이빙 시작 뒤 예정 접촉 시각(+2 서브스텝)까지 같은 GK의 접촉 이벤트(잡기·쳐내기·펀칭)가 있는가.</summary>
        /// <summary>080: 다이빙 뒤 3 s(30 틱) 안 골 이벤트에 손끝 플래그(011 FR-92)가 있는가.</summary>
        static bool FingertipGoalAfter(ReplayClip clip, in SimEvent dive)
        {
            foreach (var g in clip.Events)
                if (g.Kind == SimEventKind.Goal && g.Tick >= dive.Tick && g.Tick <= dive.Tick + 30 && (g.B & EventCodes.Fingertip) != 0) return true;
            return false;
        }

        static bool HasKeeperContact(ReplayClip clip, in SimEvent dive)
        {
            long start = dive.Tick * 10 + Math.Max((int)dive.Substep, 0);
            long end = start + (long)Math.Round(dive.F0 * 100d) + 2;
            foreach (var e in clip.Events)
            {
                if (e.PlayerId != dive.PlayerId) continue;
                if (e.Kind != SimEventKind.Catch && e.Kind != SimEventKind.Parry && e.Kind != SimEventKind.Punch) continue;
                long t = e.Tick * 10 + Math.Max((int)e.Substep, 0);
                if (t >= start && t <= end) return true;
            }
            return false;
        }

        /// <summary>058 FR-12: 프레임 번호 건너뜀 = 기록 원인, 슬롯 선수 id 변경(교대)·등장 = 배치 원인.</summary>
        static void MarkBreaks(HighlightData data, ReplayFrame prev, ReplayFrame cur, int f)
        {
            const int E = HighlightData.Entities;
            bool gap = cur.Index != prev.Index + 1;
            for (int e = 0; e < E; e++)
            {
                int i = f * E + e;
                if (gap) { data.Break[i] = (byte)JumpCause.Record; continue; }
                if (e < HighlightData.Players && cur.PlayerIds[e] != prev.PlayerIds[e]) { data.Break[i] = (byte)JumpCause.Placement; data.Swap[i] = true; }
            }
        }

        /// <summary>058 FR-12: 기간 시작 배치(FR-10) 프레임은 선수 전원 배치 원인. 공 재배치는 선수를 옮기지 않으므로 선수에 표시하지 않는다.</summary>
        static void MarkPlacementEvents(HighlightData data, ReplayClip clip)
        {
            const int E = HighlightData.Entities;
            foreach (var ev in clip.Events)
            {
                if (ev.Kind != SimEventKind.PeriodStart) continue;
                double t = ev.Tick * 0.1d;
                int f = (int)Math.Ceiling(t * HighlightData.FrameRate - 1e-6) - (int)clip.Frames[0].Index;
                if (f <= 0 || f >= data.Frames) continue;
                for (int e = 0; e < E; e++)
                    if (data.Break[f * E + e] == 0) data.Break[f * E + e] = (byte)JumpCause.Placement;
            }
        }

        /// <summary>
        /// 표현 큐 + 그물 접촉마다 큐 1개 (specs/059 FR-34, 058 FR-22 "골마다 첫 접촉"에서 확장): 종류 <see cref="NetContactDetector.CueKind"/>,
        /// 일련번호 = 접촉 직전 골 이벤트(없으면 −1), 엔티티 = 접촉 번호(<paramref name="contacts"/> 안 위치 — 출렁임·소리가 면·세기를 찾는다).
        /// 시뮬 시각 순(<see cref="CueDispatcher.Compare"/>). 046 그물 소리 = 첫 접촉 큐 시각.
        /// </summary>
        /// <param name="contacts">찾은 접촉을 받을 목록 (출렁임 입력, 059 T15). 없으면 내부 목록.</param>
        public static PlaybackCue[] ToCues(ReplayClip clip, HighlightData data, in GoalBox box, List<NetContact> contacts = null)
        {
            var baseCues = ToCues(clip);
            contacts ??= new List<NetContact>();
            NetContactDetector.Find(data, box, NetContactSettings.Default, contacts);
            if (contacts.Count == 0) return baseCues;
            var all = new PlaybackCue[baseCues.Length + contacts.Count];
            Array.Copy(baseCues, all, baseCues.Length);
            for (int i = 0; i < contacts.Count; i++)
            {
                long seq = -1;
                foreach (var ev in clip.Events)
                    if (ev.Kind == SimEventKind.Goal && EventTime(ev) <= contacts[i].Time && ev.Seq > seq) seq = ev.Seq;
                all[baseCues.Length + i] = new PlaybackCue(contacts[i].Time, seq, NetContactDetector.CueKind, i);
            }
            CueDispatcher.Sort(all);
            return all;
        }

        public static PlaybackCue[] ToCues(ReplayClip clip)
        {
            if (clip == null) throw new ArgumentNullException(nameof(clip));
            var cues = new PlaybackCue[clip.Events.Length];
            for (int i = 0; i < cues.Length; i++)
            {
                var ev = clip.Events[i];
                cues[i] = new PlaybackCue(EventTime(ev), ev.Seq, (int)ev.Kind, ev.PlayerId);
            }
            CueDispatcher.Sort(cues);
            return cues;
        }

        static int FrameIndex(ReplayClip clip, double time)
        {
            int f = (int)Math.Round(time * HighlightData.FrameRate) - (int)clip.Frames[0].Index;
            return f < 0 ? 0 : f >= clip.Frames.Length ? clip.Frames.Length - 1 : f;
        }

        static int SlotOf(ReplayFrame frame, int playerId)
        {
            if (playerId < 0) return -1;
            for (int i = 0; i < frame.PlayerIds.Length; i++)
                if (frame.PlayerIds[i] == playerId) return i;
            return -1;
        }

        /// <summary>이벤트 위치는 정규화 x·y + 미터 z다. 위치를 쓰지 않은 이벤트는 그 프레임의 공 위치를 쓴다.</summary>
        static Vec3 EventBall(in SimEvent ev, Vec3 frameBall, PitchSpec pitch)
        {
            if (ev.X == 0f && ev.Y == 0f && ev.Z == 0f) return frameBall;
            return new Vec3((ev.X - 0.5f) * pitch.LengthM, ev.Z, (ev.Y - 0.5f) * pitch.WidthM);
        }

        static Vec3 BallVelocityAfter(HighlightData d, int frame)
        {
            int a = Math.Min(frame, d.Frames - 2), b = Math.Min(a + 2, d.Frames - 1);
            return (d.Ball[b] - d.Ball[a]) * (HighlightData.FrameRate / (b - a));
        }
    }
}
