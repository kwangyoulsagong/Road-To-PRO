using System.Collections.Generic;
using RoadToPro.Core.Math;
using RoadToPro.Core.Time;
using RoadToPro.MatchEngine.Match;
using RoadToPro.MatchEngine.Match.Celebration;
using RoadToPro.MatchEngine.Match.Events;
using RoadToPro.MatchEngine.Match.Replay;
using RoadToPro.Tests.EditMode.Presentation.Highlight;

namespace RoadToPro.Tests.EditMode.MatchEngine.Celebration
{
    /// <summary>
    /// specs/060 실경기 골 묶음 (T09): 하이라이트와 같은 실경기 픽스처(<see cref="LiveContactAudit.Played90"/>, 고정 시드 10경기 병렬·공유)의
    /// 골마다 계획 이벤트(<see cref="SimEventKind.CelebrationAssign"/>)와 세리머니 단계 30 Hz 기록. 읽기 전용.
    /// </summary>
    public static class CelebrationLive
    {
        public const int Fps = ReplayRecorder.FramesPerSecond;
        public const int MaxGoals = 30;

        public sealed class Goal
        {
            public ulong Seed;
            public MatchSim Sim;
            public SimEvent Event;
            public long Tick;
            public float Stage;
            public readonly SimEvent?[] Assign = new SimEvent?[Squad.Slots];
            public ReplayClip Clip;
            public float T0 => Tick / (float)SimClock.TicksPerSecond;

            public CelebrationRole Role(int s) => Assign[s].HasValue ? (CelebrationRole)(Assign[s].Value.A & 0xFF) : CelebrationRole.None;
            public int Code(int s) => Assign[s].HasValue ? Assign[s].Value.A >> 8 : -1;
            public int Order(int s) => Assign[s].HasValue ? ((Assign[s].Value.B >> 8) & 0xFF) - 1 : -1;
            public float Apex(int s) => Assign[s]?.F0 ?? 0f;
            public float Arrive(int s) => Assign[s]?.F1 ?? 0f;
            public CelebrationIntensity Intensity => (CelebrationIntensity)(FirstAssign().B & 0xF);
            public int ScoringTeam => Event.Team;

            SimEvent FirstAssign()
            {
                foreach (var a in Assign) if (a.HasValue) return a.Value;
                return default;
            }

            public int SlotOfRole(CelebrationRole r)
            {
                for (int s = 0; s < Squad.Slots; s++) if (Role(s) == r) return s;
                return -1;
            }

            /// <summary>골 기준 시각 t(s)의 기록 프레임 (가장 가까운 것).</summary>
            public ReplayFrame At(float t)
            {
                long want = (long)System.Math.Round((T0 + t) * Fps);
                ReplayFrame best = null;
                long bd = long.MaxValue;
                foreach (var f in Clip.Frames)
                {
                    long d = System.Math.Abs(f.Index - want);
                    if (d < bd) { bd = d; best = f; }
                }
                return best;
            }

            public static Vec2 Pos(ReplayFrame f, int s) => new Vec2(f.X(s), f.Y(s));

            /// <summary>계획 이벤트의 목표 (정규화 좌표 → 미터).</summary>
            public Vec2 Target(int s) => new Vec2(Assign[s].Value.X * Sim.Setup.Pitch.LengthM, Assign[s].Value.Y * Sim.Setup.Pitch.WidthM);
        }

        static List<Goal> _goals;
        static readonly object Gate = new object();

        public static List<Goal> Goals()
        {
            lock (Gate)
            {
                if (_goals != null) return _goals;
                var seeds = LiveContactAuditTests.FixedSeeds();
                LiveContactAudit.Prewarm(seeds);
                var list = new List<Goal>();
                foreach (var seed in seeds)
                {
                    var sim = LiveContactAudit.Played90(seed);
                    float stage = MatchParams.Create(sim.Tuning.Match).CelebrationTicks / (float)SimClock.TicksPerSecond;
                    var log = sim.Log;
                    for (int i = 0; i < log.Count && list.Count < MaxGoals; i++)
                    {
                        if (log[i].Kind != SimEventKind.Goal) continue;
                        // VAR로 취소된 골은 세리머니가 끊긴다 (FR-96) — 세리머니 판정 표본에서 뺀다 (끊기 자체는 CelebrationLiveTests가 따로 본다)
                        if (Overturned(log, i, (long)(stage * SimClock.TicksPerSecond))) continue;
                        var g = new Goal { Seed = seed, Sim = sim, Event = log[i], Tick = log[i].Tick, Stage = stage };
                        g.Clip = sim.ExtractClip(g.Tick, g.Tick + (long)(stage * SimClock.TicksPerSecond) + 2);
                        // 슬롯은 골 순간 기록 프레임의 선수 id로 맞춘다 (경기 끝 슬롯은 뒤 교체로 다를 수 있다)
                        var f0 = g.Clip.Frames[0];
                        for (int j = i + 1; j < log.Count && log[j].Tick <= g.Tick; j++)
                        {
                            if (log[j].Kind != SimEventKind.CelebrationAssign) continue;
                            for (int k = 0; k < Squad.Slots; k++) if (f0.PlayerIds[k] == log[j].PlayerId) g.Assign[k] = log[j];
                        }
                        list.Add(g);
                    }
                    if (list.Count >= MaxGoals) break;
                }
                return _goals = list;
            }
        }

        static bool Overturned(SimEventLog log, int goal, long stageTicks)
        {
            long t0 = log[goal].Tick;
            for (int j = goal + 1; j < log.Count && log[j].Tick <= t0 + stageTicks; j++)
                if (log[j].Kind == SimEventKind.VarOverturn) return true;
            return false;
        }

    }
}
