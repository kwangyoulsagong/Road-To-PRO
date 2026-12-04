using System.Collections.Generic;
using NUnit.Framework;
using RoadToPro.MatchEngine.Match;
using RoadToPro.Presentation.Highlight.Broadcast.Logic;
using RoadToPro.Presentation.Highlight.Logic;
using RoadToPro.Presentation.Highlight.Selection;
using static RoadToPro.Tests.EditMode.MatchEngine.Match.MatchTestKit;

namespace RoadToPro.Tests.EditMode.Presentation.Highlight.Broadcast
{
    /// <summary>specs/058 AC-05·06·10(표현), FR-22·60·62: 실경기 골 시퀀스 카메라 순서, 샷 안 연속성, 장면·카메라 결정론.</summary>
    public class LiveGoalSequenceTests
    {
        static LiveHighlightKit.Built _built;
        static readonly object Gate = new object();

        static LiveHighlightKit.Built Built()
        {
            lock (Gate)
            {
                if (_built != null) return _built;
                var (seed, sim) = BothTeamsScore();
                GoalSeed = seed;
                _goalSim = sim;
                return _built = LiveHighlightKit.Build(sim);
            }
        }

        /// <summary>
        /// 양 팀이 모두 골을 넣는 첫 시드 (참조 시드부터 고정 순서로 찾는다 — 결정론). 060 세리머니 동선이 골 뒤 전개를 바꾸면서
        /// 참조 시드 경기에 한 팀 골만 남을 수 있다 (060 Q2: 세리머니 끝 위치가 이후 경기에 주는 영향 허용).
        /// </summary>
        static ulong GoalSeed;
        static MatchSim _goalSim;

        static (ulong, MatchSim) BothTeamsScore()
        {
            for (ulong k = 0; k < 20; k++)
            {
                var sim = k == 0 ? Reference() : Sim(ReferenceSeed + k, WithCheckpoints(RoadToPro.MatchEngine.Match.Replay.CheckpointMode.All));
                if (k > 0) sim.RunToEnd();
                if (sim.Context.Flow.Goals(0) > 0 && sim.Context.Flow.Goals(1) > 0) return (ReferenceSeed + k, sim);
            }
            Assert.Fail("양 팀 골 경기를 20개 시드 안에서 못 찾음");
            return (0, null);
        }

        static List<ShotKind> Order(CameraTrack t)
        {
            var l = new List<ShotKind>();
            for (int f = 0; f < t.Frames; f++) if (l.Count == 0 || l[l.Count - 1] != t.Shots[f]) l.Add(t.Shots[f]);
            return l;
        }

        [Test]
        public void GoalAndConceded_CameraOrder()
        {
            var b = Built();
            int groups = 0;
            var teams = new HashSet<int>();
            for (int i = 0; i < b.Tracks.Count; i++)
            {
                var (scene, brief, data, track) = b.Tracks[i];
                if (brief.Role != SceneRole.GoalMain) continue;
                groups++;
                teams.Add(b.Briefs.InfoOf(scene.Id).Team);
                var main = Order(track);
                Assert.That(main, Is.EqualTo(new[] { ShotKind.Main, ShotKind.Closeup, ShotKind.Celebration }), $"골 장면 {scene.Id} 메인 순서");
                // 059 메인 샷 유지: 클로즈업은 골 + 0.5 s 이후 (그물 접촉이 있으면 접촉 + 1.0 s, 상한 1.5 s)
                int closeup = track.Shots.Length;
                for (int f = 0; f < track.Frames; f++) if (track.Shots[f] == ShotKind.Closeup) { closeup = f; break; }
                double closeupAt = track.StartTime + closeup / 30d;
                Assert.That(closeupAt, Is.GreaterThanOrEqualTo(brief.EventTime + 0.5d - 0.05d), "그물 출렁임 전에 클로즈업");
                Assert.That(closeupAt, Is.LessThanOrEqualTo(brief.EventTime + 1.5d + 0.05d));
                var kinds = new List<ShotKind>();
                bool tail = false;
                for (int j = i + 1; j < b.Tracks.Count && b.Tracks[j].scene.GroupId == scene.Id; j++)
                {
                    var r = b.Tracks[j];
                    if (r.brief.Role == SceneRole.ReplayAngle) kinds.Add(Order(r.track)[0]);
                    if (r.brief.Role == SceneRole.GoalTail)
                    {
                        tail = true;
                        var o = Order(r.track);
                        Assert.That(o[0], Is.EqualTo(ShotKind.ReactionWide));
                        if (!r.brief.EndWide) Assert.That(o[o.Count - 1], Is.EqualTo(ShotKind.KickoffWide));
                    }
                }
                Assert.That(kinds, Is.EqualTo(new[] { ShotKind.ReplayHigh, ShotKind.ReplayShooter, ShotKind.ReplayReverse }), $"골 {scene.Id} 리플레이 3개");
                if (!tail) Assert.That(TailSkipAllowed(b.Briefs.InfoOf(scene.Id).EventTick), Is.True, $"골 {scene.Id} 꼬리(반응 → 킥오프 와이드) 없음");
            }
            Assert.That(groups, Is.GreaterThan(0));
            Assert.That(teams.Count, Is.EqualTo(2), "참조 경기에 양 팀 골(실점 장면)이 있어야 한다");
        }

        /// <summary>FR-62(킥오프 뒤 60 s 안 다음 골) 또는 FR-60(종료 와이드 2.5 s 미만)이면 꼬리 생략이 맞다.</summary>
        static bool TailSkipAllowed(long goalTick)
        {
            Built();
            var log = _goalSim.Log;
            long kickoff = -1;
            for (int i = 0; i < log.Count; i++)
            {
                var e = log[i];
                if (e.Tick <= goalTick) continue;
                if (kickoff < 0 && e.Kind == RoadToPro.MatchEngine.Match.Events.SimEventKind.PeriodEnd) return true;
                if (kickoff < 0 && e.Kind == RoadToPro.MatchEngine.Match.Events.SimEventKind.Kickoff) kickoff = e.Tick;
                else if (kickoff >= 0 && e.Kind == RoadToPro.MatchEngine.Match.Events.SimEventKind.Goal) return (e.Tick - kickoff) * 0.1d <= new SceneScoreTable().ConsecutiveGoalSeconds;
            }
            return false;
        }

        [Test]
        public void KickoffWide_PlayersInOwnHalf_BallAtCentre()
        {
            var b = Built();
            foreach (var (scene, brief, data, track) in b.Tracks)
            {
                if (brief.Role != SceneRole.GoalTail || brief.EndWide) continue;
                int f = data.Frames - 2;
                var ball = data.Ball[f];
                Assert.That(System.Math.Abs(ball.X) < 1f && System.Math.Abs(ball.Z) < 1f, Is.True, $"꼬리 {scene.Id}: 공이 센터 스폿에 없다 {ball}");
            }
        }

        [Test]
        public void FullMatch_CameraWithinLimits()
        {
            var b = Built();
            var report = new ContinuityReport();
            var t = new CameraTuning();
            int offscreen = 0;
            foreach (var (_, _, _, track) in b.Tracks)
            {
                CameraContinuity.Measure(track, t.ReplayBlendSeconds * PlaybackSettings.ReplayRate, t.MaxAngularSpeed + 0.5f, t.MaxAngularAccel + 2f, t.MaxFovSpeed + 0.1f, report);
                offscreen += track.BallOffscreenDiagnostics;
            }
            TestContext.WriteLine($"공 화면 밖 0.5 s 초과 진단 {offscreen}건 (FR-33)");
            TestContext.WriteLine($"최대 {report.MaxAngularSpeed:0}°/s, {report.MaxAngularAccel:0}°/s², 화각 {report.MaxFovSpeed:0.0}°/s, 프레임 {report.Frames}");
            Assert.That(report.Violations, Is.EqualTo(0), string.Join("\n", report.Samples));
        }

        /// <summary>진단 (060 T24c): 카메라 한도 위반 프레임 앞뒤의 샷·공 위치·시선 각속도·이벤트 → `.farm/060-camera-dump.txt`. 명시 실행.</summary>
        [Test, Explicit("진단")]
        public void Dump_CameraViolation()
        {
            var b = Built();
            var t = new CameraTuning();
            var sb = new System.Text.StringBuilder($"seed {GoalSeed}\n");
            foreach (var (scene, brief, data, track) in b.Tracks)
            {
                var r = CameraContinuity.Measure(track, t.ReplayBlendSeconds * PlaybackSettings.ReplayRate, t.MaxAngularSpeed + 0.5f, t.MaxAngularAccel + 2f, t.MaxFovSpeed + 0.1f);
                if (r.Violations == 0) continue;
                sb.AppendLine($"scene {scene.Id} [{scene.Start:0.00}-{scene.End:0.00}] replay {scene.IsReplay} event {brief.EventTime:0.00} net {brief.NetContactTime:0.00}");
                foreach (var s in r.Samples) sb.AppendLine("  " + s);
                float dt = 1f / RoadToPro.Presentation.Players.Logic.HighlightData.FrameRate;
                for (int f = 1; f < track.Frames; f++)
                {
                    double tt = track.StartTime + f * dt;
                    if (System.Math.Abs(tt - 2880.07) > 0.4) continue;
                    var a = track.Poses[f - 1].Forward; var c = track.Poses[f].Forward;
                    float dot = System.Math.Min(1f, RoadToPro.Core.Math.Vec3.Dot(a, c));
                    float sp = (float)(System.Math.Acos(dot) * 57.29578 / dt);
                    var ball = data.BallAt((float)tt);
                    sb.AppendLine($"  f{f} t {tt:0.000} shot {track.Shots[f]} cut {track.CutAt[f]} speed {sp:0.0} ball ({ball.X:0.00},{ball.Y:0.00},{ball.Z:0.00})");
                }
            }
            var sim = _goalSim;
            for (int i = 0; i < sim.Log.Count; i++)
                if (System.Math.Abs(sim.Log[i].Tick * 0.1 - 2880.07) < 3.0) sb.AppendLine($"ev {sim.Log[i].Tick * 0.1:0.0} {sim.Log[i].Kind} p{sim.Log[i].PlayerId}");
            System.IO.File.WriteAllText(".farm/060-camera-dump.txt", sb.ToString());
        }

        [Test, Category("Determinism")]
        public void SameSeed_SceneListAndCameraHash_Equal()
        {
            var a = Built();
            var s2 = Sim(GoalSeed, WithCheckpoints(RoadToPro.MatchEngine.Match.Replay.CheckpointMode.All));
            s2.RunToEnd();
            var c = LiveHighlightKit.Build(s2);
            Assert.That(c.Tracks.Count, Is.EqualTo(a.Tracks.Count));
            for (int i = 0; i < a.Tracks.Count; i++)
            {
                Assert.That(c.Tracks[i].scene.Start, Is.EqualTo(a.Tracks[i].scene.Start));
                Assert.That(BroadcastTestKit.Hash(c.Tracks[i].track), Is.EqualTo(BroadcastTestKit.Hash(a.Tracks[i].track)), $"장면 {a.Tracks[i].scene.Id} 카메라");
            }
        }
    }
}
