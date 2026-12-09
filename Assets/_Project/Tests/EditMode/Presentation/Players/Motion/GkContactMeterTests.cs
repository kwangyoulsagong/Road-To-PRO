using System.Collections.Generic;
using NUnit.Framework;
using RoadToPro.Core.Pitch;
using RoadToPro.MatchEngine.Match;
using RoadToPro.MatchEngine.Match.Events;
using RoadToPro.MatchEngine.Match.Replay;
using RoadToPro.Presentation.Highlight.Logic;
using RoadToPro.Presentation.Players.Motion;
using RoadToPro.Verification.Samples.Motion;
using RoadToPro.Presentation.Players.Logic;
using RoadToPro.Tests.EditMode.MatchEngine.Tactics;
using static RoadToPro.Tests.EditMode.MatchEngine.Match.MatchTestKit;

namespace RoadToPro.Tests.EditMode.Presentation.Players.Motion
{
    /// <summary>
    /// specs/011 AC-24 (3D 쪽): 실제 경기(011 선방 모델) GK 접촉 장면을 054 측정기에 넣어 손–공 거리 ≤ 10 cm, 시각 차 ±33 ms,
    /// 결과와 동작 모순 0건을 본다. 장면은 기준 경기의 GK 접촉 이벤트 앞뒤 3 s 클립.
    /// </summary>
    public class GkContactMeterTests
    {
        static List<MotionReport> _reports;

        static List<MotionReport> Reports()
        {
            if (_reports != null) return _reports;
            _reports = new List<MotionReport>();
            var sim = Sim(20261103UL, WithCheckpoints(CheckpointMode.All));
            sim.RunUntilTick(36_000);
            int scenes = 0;
            for (int i = 0; i < sim.Log.Count && scenes < 6; i++)
            {
                var e = sim.Log[i];
                if (e.Kind != SimEventKind.Catch && e.Kind != SimEventKind.Parry && e.Kind != SimEventKind.Punch) continue;
                var clip = sim.ExtractClip(System.Math.Max(0, e.Tick - 30), e.Tick + 30);
                var data = ClipConverter.ToHighlight(clip, PitchSpec.Default);
                var keeper = Squad.TeamOfSlot(sim.Context.Squad.SlotOf(e.PlayerId)) * Squad.SlotsPerTeam;
                var scene = new MotionScene { Id = $"gk-{e.Kind}-{e.Tick}", Data = data, Actors = new[] { keeper } };
                Scenes[scene.Id] = scene;
                _reports.Add(MotionRun.Measure(scene));
                scenes++;
            }
            return _reports;
        }

        /// <summary>시각 차 ±33 ms · 결과와 동작 모순 0 (부위·놓침 일치). 손–공 거리는 아래 보류 테스트.</summary>
        [Test]
        public void GkContacts_Timing33ms_NoContradiction()
        {
            var fails = new System.Text.StringBuilder();
            int measured = Check(fails, distance: false);
            Assert.Greater(measured, 0, "측정된 GK 접촉");
            Assert.IsEmpty(fails.ToString());
        }

        /// <summary>
        /// 011 AC-24 손–공 ≤ 10 cm (080 AC-02로 보류 해제, 2026-11-20): GK 클립 33개(높이 3구간 · 도달 2변형 · 땅볼 · 쳐내기 …)·
        /// 동작 종류 후보 · 선방 화면 방향(공이 오는 쪽) · 손 IK(≤ 30 cm). 080 T01 기준선 134~162 cm.
        /// </summary>
        [Test]
        public void GkContacts_HandBallWithin10cm()
        {
            var fails = new System.Text.StringBuilder();
            Check(fails, distance: true);
            Assert.IsEmpty(fails.ToString());
        }

        static List<MotionReport> _missed;

        /// <summary>기준 경기 실점 장면(골 앞 3 s) 중 실점 다이빙(DiveStart, 닿지 않음)이 있는 것 — 최대 6개.</summary>
        static List<MotionReport> MissedDives()
        {
            if (_missed != null) return _missed;
            _missed = new List<MotionReport>();
            // 094 T07: 시뮬이 바뀌면 기준 경기 앞 60분에 실점 다이빙이 없을 수 있다 — 경기 끝까지, 그래도 없으면 다음 시드(최대 4경기)
            for (ulong seed = 20261103UL; seed < 20261107UL && _missed.Count == 0; seed++)
            {
            var sim = Sim(seed, WithCheckpoints(CheckpointMode.All));
            sim.RunToEnd();
            for (int i = 0; i < sim.Log.Count && _missed.Count < 6; i++)
            {
                var e = sim.Log[i];
                if (e.Kind != SimEventKind.DiveStart) continue;
                var clip = sim.ExtractClip(System.Math.Max(0, e.Tick - 20), e.Tick + 40);
                var data = ClipConverter.ToHighlight(clip, PitchSpec.Default);
                int keeper = -1;
                foreach (var ev in data.Events)
                    if (ev.Kind == SimEventKind.DiveStart && ev.Seq == e.Seq) keeper = ev.Entity;
                if (keeper < 0) continue; // 접촉 이벤트가 동작을 정한 다이빙 (변환기가 뺌)
                _missed.Add(MotionRun.Measure(new MotionScene { Id = $"gk-miss-{seed}-{e.Tick}", Data = data, Actors = new[] { keeper } }));
            }
            }
            return _missed;
        }

        /// <summary>080 AC-03: 실점 다이빙은 예정 접촉 시각 손–공 ≥ 15 cm (손끝 플래그면 ≤ 10 cm — 단위는 KeeperMotionTests).</summary>
        [Test]
        public void MissedDive_HandClearOfBall15cm()
        {
            int n = 0;
            var fails = new System.Text.StringBuilder();
            foreach (var r in MissedDives())
                foreach (var c in r.Contacts)
                {
                    if (c.Kind != SimEventKind.DiveStart) continue;
                    n++;
                    TestContext.WriteLine($"{r.Scene} {c.Clip} 손–공 {c.Distance * 100:0.0} cm");
                    if (c.Distance < KeeperMotion.MissClear - 0.005f) fails.AppendLine($"{r.Scene} {c.Clip} 손–공 {c.Distance * 100:0.0} cm");
                }
            Assert.Greater(n, 0, "실점 다이빙 장면");
            Assert.IsEmpty(fails.ToString());
        }

        /// <summary>
        /// 092 개정 4 마무리 예외 (2026-12-08 사용자 결정 "후속으로"): 092 시뮬 개정으로 기준 경기에 새로 생긴 쳐내기 장면 — 이동 → 다이빙 전환 순간·저속 걸음의
        /// 디딤 구간 경계(FootPlantPlan 30 Hz)라 1.5x 이상에서 p95 2.4~3.1 cm(1x 1.6 cm). 디딤 계획 개선은 후속 README D37.
        /// </summary>
        /// <summary>
        /// D37 후속(GK 장면 이동·다이빙 전환 디딤 구간 미끄러짐, 2026-12-09 사용자 결정 "④⑤⑥ 후속"): 장면 이름이 아니라 규칙으로 뺀다(094 FR-09) —
        /// GK 클립 구간 미끄러짐이 054 기준(2 cm)을 넘되 이 값 이하면 기록만. 넘으면 실패. (이전: 092 이름 예외 gk-Parry-4922 — p95 2.4~3.1 cm)
        /// </summary>
        public const float D37SlideMax = 0.05f;

        /// <summary>
        /// 080 AC-06: GK 접촉 장면을 모든 배속(1·1.5·2·3x)에서 재생해 GK 클립 구간(동작 시작 − 0.3 s ~ 끝 + 0.3 s, 전환 포함)의
        /// 발 미끄러짐(054 FR-10: 표본 최대 slideMax · p95 slideP95)·순간 회전(FR-25: yawDelta, 장면 전체) 위반 0.
        /// 구간 밖 달리기 미끄러짐은 054·055 범위 (T13a: 장면 전체 p95는 표본 16개 안팎이라 다이빙 뒤 달리기 2표본으로 넘나든다).
        /// </summary>
        [Test]
        public void KeeperClips_NoSlideNoSnap_AllRates()
        {
            var std = MotionStandardsTests.Load();
            var fails = new System.Text.StringBuilder();
            foreach (var r0 in Reports())
            {
                var sc = SceneOf(r0.Scene);
                var plan = AnimPlan.Build(AnimTestKit.Lib, AnimTestKit.Map, sc.Data, RoadToPro.Core.Logging.NullLogger.Instance);
                var tl = plan.Timeline(sc.Actors[0]);
                bool InKeeperClip(float t)
                {
                    for (int k = 0; k < tl.Count; k++)
                    {
                        var a = tl.Get(k);
                        if (AnimTestKit.Lib.Get(a.Clip).Id.StartsWith("gk_", System.StringComparison.Ordinal) && t >= a.Start - 0.3f && t <= a.End + 0.3f) return true;
                    }
                    return false;
                }
                foreach (var rate in new[] { 1f, 1.5f, 2f, 3f })
                {
                    var r = MotionRun.Measure(sc, rate);
                    foreach (var v in r.Violations(std))
                        if (v.Metric == "yawDelta") fails.AppendLine($"{sc.Id} x{rate} yawDelta {v.Value:0.000} > {v.Limit:0.000} t {v.Time:0.00}");
                    if (!r.Metrics.TryGetValue("slide", out var l)) continue;
                    var vals = new List<float>();
                    foreach (var x in l) if (InKeeperClip(x.Time)) vals.Add(x.Value);
                    if (vals.Count == 0) continue;
                    vals.Sort();
                    float max = vals[vals.Count - 1], p95 = vals[System.Math.Min(vals.Count - 1, (int)System.Math.Ceiling(0.95 * vals.Count) - 1)];
                    TestContext.WriteLine($"{sc.Id} x{rate} GK 구간 미끄러짐 n {vals.Count} max {max:0.000} p95 {p95:0.000}");
                    if ((max > std.Max("slideMax") || p95 > std.Max("slideP95")) && max <= D37SlideMax) { TestContext.WriteLine($"  (예외 D37 GK 디딤 미끄러짐 ≤ {D37SlideMax * 100:0} cm) {sc.Id} x{rate}"); continue; }
                    if (max > std.Max("slideMax")) fails.AppendLine($"{sc.Id} x{rate} slide max {max:0.000} > {std.Max("slideMax"):0.000}");
                    if (p95 > std.Max("slideP95")) fails.AppendLine($"{sc.Id} x{rate} slide p95 {p95:0.000} > {std.Max("slideP95"):0.000}");
                }
            }
            Assert.IsEmpty(fails.ToString());
        }

        static List<(string kind, MotionReport report)> _live;

        /// <summary>
        /// 080 T13: 010 실경기(시드 7400~7403, 4-3-3 vs 4-4-2) GK 장면 — 073 스마더, GK 손 받기(크로스 클레임·느슨한 공), 074 굴리기·던지기.
        /// 종류마다 최대 4장면(090 FR-03: 스마더, 091 FR-05: 공 ≥ 0.6 m 손 받기는 개수 제한 없이 전부), 이벤트 앞뒤 1 s(30 틱) 클립. 경기 4개는 병렬로 한 번만.
        /// </summary>
        static List<(string, MotionReport)> LiveKeeperScenes()
        {
            if (_live != null) return _live;
            var sims = new MatchSim[4];
            System.Threading.Tasks.Parallel.For(0, sims.Length, m =>
            {
                var s = ShapeTestKit.Sim(WithCheckpoints(CheckpointMode.All), ShapeTestKit.Setup(seed: 7400UL + (ulong)m));
                s.RunToEnd();
                sims[m] = s;
            });
            var count = new Dictionary<string, int>();
            var o = new List<(string, MotionReport)>();
            foreach (var sim in sims)
                for (int i = 0; i < sim.Log.Count; i++)
                {
                    var e = sim.Log[i];
                    if (e.PlayerId < 0) continue;
                    int slot = sim.Context.Squad.SlotOf(e.PlayerId);
                    if (slot < 0 || !Squad.IsKeeperSlot(slot)) continue;
                    string kind = e.Kind == SimEventKind.Smother ? "smother"
                        : e.Part == BodyPart.Hand && (e.Kind == SimEventKind.BallRecovered || e.Kind == SimEventKind.Interception || e.Kind == SimEventKind.PassReceived) ? "claim"
                        : e.Kind == SimEventKind.Distribution && e.A == (int)RoadToPro.MatchEngine.Goalkeeper.DistributionKind.Roll ? "roll"
                        : e.Kind == SimEventKind.Distribution && e.A == (int)RoadToPro.MatchEngine.Goalkeeper.DistributionKind.Throw ? "throw" : null;
                    if (kind == null) continue;
                    count.TryGetValue(kind, out var n);
                    bool high = kind == "claim" && e.Z >= KeeperMotion.BandLowMax; // 091 FR-05
                    if (n >= 4 && kind != "smother" && !high) continue;
                    count[kind] = n + 1;
                    var clip = sim.ExtractClip(System.Math.Max(0, e.Tick - 30), e.Tick + 30);
                    var data = ClipConverter.ToHighlight(clip, PitchSpec.Default);
                    var keeper = Squad.TeamOfSlot(slot) * Squad.SlotsPerTeam;
                    var ms = new MotionScene { Id = $"gk-{kind}-{e.Tick}", Data = data, Actors = new[] { keeper } };
                    LiveScenes[ms.Id] = ms;
                    o.Add((kind, MotionRun.Measure(ms)));
                }
            return _live = o;
        }

        /// <summary>
        /// 080 AC-04: 스마더·클레임·굴리기 손–공 ≤ 10 cm, 시각 차 ±33 ms. 던지기는 클립·시각 차만, 손–공 기록(FR-06, D31).
        /// 091 AC-03: 높은 GK 손 받기(공 ≥ 0.6 m, 스마더 짝 무관 — 090 "공중 스마더"였던 접촉 포함)도 같은 기준 — 1건 이상.
        /// </summary>
        [Test]
        public void SmotherClaimDistribution_HandBallWithin10cm()
        {
            var fails = new System.Text.StringBuilder();
            var seen = new Dictionary<string, int>();
            foreach (var (kind, r) in LiveKeeperScenes())
                foreach (var c in r.Contacts)
                {
                    if (c.SimPart != BodyPart.Hand || c.Missed) continue;
                    bool receive = c.Kind == SimEventKind.BallRecovered || c.Kind == SimEventKind.Interception || c.Kind == SimEventKind.PassReceived;
                    // 060 T24d: 땅볼 스마더 받기는 059 T20a부터 땅볼 잡기 클립도 후보라 클립 이름이 아니라 짝 이벤트(같은 순간 Smother · 공 낮음)로 고른다
                    var pair = receive ? SmotherPair(LiveScenes[r.Scene], c) : (paired: false, ballY: 0f, forward: 0f);
                    bool high = receive && pair.ballY >= KeeperMotion.BandLowMax; // 091 FR-05: 높은 손 받기
                    bool target = high || (kind == "smother" ? c.Kind == SimEventKind.Smother || pair.paired
                        : kind == "claim" ? receive
                        : c.Kind == SimEventKind.Pass);
                    string tag = high ? "high-receive" : kind;
                    TestContext.WriteLine($"{(target ? "" : "  (참고) ")}{tag} {r.Scene} {c.Kind} {c.Clip} 손–공 {c.Distance * 100:0.0} cm(접촉 {c.DistanceAtContact * 100:0.0} · 시뮬 공 {c.DistanceRaw * 100:0.0} · 루트 {c.RootError * 100:0.0}) 시각 {c.TimeError * 1000:0} ms"
                                          + (receive ? $" 공 높이 {pair.ballY:0.00} 앞 {pair.forward:0.00} m{(pair.paired ? " (스마더 짝)" : "")}" : ""));
                    if (!target) continue;
                    seen.TryGetValue(tag, out var n);
                    seen[tag] = n + 1;
                    if (!c.Clip.StartsWith("gk_", System.StringComparison.Ordinal)) fails.AppendLine($"{r.Scene} GK 클립 아님 {c.Clip}");
                    if (c.TimeError > 0.0335f) fails.AppendLine($"{r.Scene} {c.Clip} 시각 차 {c.TimeError * 1000:0} ms");
                    // 054 정의(1 ms 전 화면 공) 하나로 판정 — 091 D34 예외(55537)는 092에서 접촉 시각을 서브스텝 끝으로 바로잡아 없앰
                    if (kind != "throw" && c.Distance > 0.10f) fails.AppendLine($"{r.Scene} {c.Clip} 손–공 {c.Distance * 100:0.0} cm");
                }
            foreach (var k in new[] { "smother", "claim", "roll", "high-receive" })
                Assert.IsTrue(seen.ContainsKey(k), k + " 장면 없음");
            Assert.IsEmpty(fails.ToString());
        }

        /// <summary>
        /// 손 받기 접촉이 같은 순간(±1/60 s) 같은 GK의 Smother 이벤트와 짝인지와 그 순간 공 높이·GK 앞 수평 거리(m).
        /// 공 &lt; KeeperMotion.BandLowMax면 땅볼 스마더(060 T24d), 이상이면 공중 스마더(090).
        /// </summary>
        static (bool paired, float ballY, float forward) SmotherPair(MotionScene sc, ContactRecord c)
        {
            bool paired = false;
            float y = 0f, fwd = 0f;
            foreach (var ev in sc.Data.Events)
            {
                if (ev.Entity != c.Entity) continue;
                if (ev.Seq == c.Seq && ev.Kind == c.Kind)
                {
                    y = ev.BallPos.Y;
                    var gk = sc.Data.Pos(c.Entity, ev.Time);
                    float dx = ev.BallPos.X - gk.X, dz = ev.BallPos.Z - gk.Z;
                    fwd = (float)System.Math.Sqrt(dx * dx + dz * dz);
                }
                if (ev.Kind == SimEventKind.Smother && System.Math.Abs(ev.Time - c.Time) <= 1f / 60f) paired = true;
            }
            return (paired, y, fwd);
        }

        /// <summary>080 T13 진단: 실경기 GK 장면의 대상 접촉 세부 (공·화면 방향·클립·루트·손 IK).</summary>
        [Test, Explicit("080 진단")]
        public void Diagnose_LiveKeeperDetail()
        {
            foreach (var (kind, r) in LiveKeeperScenes())
            {
                var sc = LiveScenes[r.Scene];
                var plan = AnimPlan.Build(AnimTestKit.Lib, AnimTestKit.Map, sc.Data, RoadToPro.Core.Logging.NullLogger.Instance);
                foreach (var ev in sc.Data.Events)
                {
                    if (ev.Entity != sc.Actors[0] || ev.Part != BodyPart.Hand) continue;
                    var tl = plan.Timeline(ev.Entity);
                    for (int k = 0; k < tl.Count; k++)
                    {
                        if (tl.SeqOf(k) != ev.Seq) continue;
                        var a = tl.Get(k);
                        var c = AnimTestKit.Lib.Get(a.Clip);
                        var p = sc.Data.Pos(ev.Entity, ev.Time);
                        var d = ev.BallPos - p;
                        float fy = plan.ScreenYaw(ev.Entity, a.ContactAt);
                        float fs = (float)System.Math.Sin(fy), fc = (float)System.Math.Cos(fy);
                        plan.HandReachAt(ev.Entity, a.ContactAt, out var reach, out _, out var w);
                        var v = sc.Data.Pos(ev.Entity, ev.Time + 0.05f) - sc.Data.Pos(ev.Entity, ev.Time - 0.05f);
                        if (ev.BallPos.Y >= KeeperMotion.BandLowMax)
                            foreach (var dt in new[] { -0.050f, -0.034f, -0.017f, -0.005f, -0.001f, 0f, 0.001f, 0.017f })
                            {
                                var bv = plan.BallVisual(ev.Time + dt); var br = sc.Data.BallAt(ev.Time + dt);
                                TestContext.WriteLine($"   {r.Scene} 공 t{dt * 1000:+0;-0} ms 화면 ({bv.X:0.000},{bv.Y:0.000},{bv.Z:0.000}) 프레임 ({br.X:0.000},{br.Y:0.000},{br.Z:0.000}) 이벤트 ({ev.BallPos.X:0.000},{ev.BallPos.Y:0.000},{ev.BallPos.Z:0.000})");
                            }
                        TestContext.WriteLine($"{kind} {r.Scene} {ev.Kind} t {ev.Time:0.00} 공 옆 {d.X * fc - d.Z * fs:+0.00;-0.00} 높이 {ev.BallPos.Y:0.00} 앞 {d.X * fs + d.Z * fc:+0.00;-0.00} GK 속도 {v.Length() * 10:0.0} | {c.Id} cp ({c.ContactPoint.X:0.00},{c.ContactPoint.Y:0.00},{c.ContactPoint.Z:0.00}) start {a.Start:0.00} rate {a.Rate:0.00} root ({a.RootOffset.X:0.00},{a.RootOffset.Z:0.00}) snap {a.Snap} reach |{reach.Length():0.00}| w {w:0.00}");
                    }
                }
            }
        }

        /// <summary>092 T04l 진단: 지정 GK 장면의 동작 종류·화면 방향 덮어쓰기·접촉 시각 화면 방향·공 위치.</summary>
        [Test, Explicit("092 진단")]
        public void Diagnose_KeeperFacing()
        {
            foreach (var (kind, r) in LiveKeeperScenes())
            {
                if (!(r.Scene.Contains("29133") || r.Scene.Contains("28052"))) continue;
                var sc = LiveScenes[r.Scene];
                var plan = AnimPlan.Build(AnimTestKit.Lib, AnimTestKit.Map, sc.Data, RoadToPro.Core.Logging.NullLogger.Instance);
                foreach (var ov in KeeperMotion.FacingOverrides(sc.Data))
                    if (ov.e == sc.Actors[0]) TestContext.WriteLine($"{r.Scene} 덮어쓰기 [{ov.t0:0.00}, {ov.t1:0.00}] yaw {ov.yaw * 57.3:0}°");
                foreach (var ev in sc.Data.Events)
                {
                    if (ev.Entity != sc.Actors[0] || ev.Part != BodyPart.Hand) continue;
                    var gk = sc.Data.Pos(ev.Entity, ev.Time);
                    var at = ev.BallPos - gk;
                    TestContext.WriteLine($"{r.Scene} {ev.Kind} t {ev.Time:0.00} 종류 {KeeperMotion.Decode(ev).Kind} 공 방향 {System.Math.Atan2(at.X, at.Z) * 57.3:0}° 거리 {System.Math.Sqrt(at.X * at.X + at.Z * at.Z):0.00} 화면 yaw(접촉) {plan.ScreenYaw(ev.Entity, ev.Time) * 57.3:0}° (−0.3 s) {plan.ScreenYaw(ev.Entity, ev.Time - 0.3f) * 57.3:0}°");
                }
            }
        }

        /// <summary>092 T04l 진단: 쳐내기 4922 장면 1.5x GK 구간 미끄러짐 표본 전부 (시각·값·동작·GK 속력).</summary>
        [Test, Explicit("092 진단")]
        public void Diagnose_ParrySlide()
        {
            Reports();
            foreach (var kv in Scenes)
            {
                if (!kv.Key.Contains("4922")) continue;
                var sc = kv.Value;
                var plan = AnimPlan.Build(AnimTestKit.Lib, AnimTestKit.Map, sc.Data, RoadToPro.Core.Logging.NullLogger.Instance);
                var tl = plan.Timeline(sc.Actors[0]);
                for (int k = 0; k < tl.Count; k++)
                {
                    var a = tl.Get(k);
                    TestContext.WriteLine($"동작 {AnimTestKit.Lib.Get(a.Clip).Id} start {a.Start:0.00} contact {a.ContactAt:0.00} end {a.End:0.00} rate {a.Rate:0.00} root ({a.RootOffset.X:0.00},{a.RootOffset.Z:0.00}) snap {a.Snap}");
                }
                foreach (var rate in new[] { 1f, 1.5f })
                {
                    var r = MotionRun.Measure(sc, rate);
                    if (!r.Metrics.TryGetValue("slide", out var l)) continue;
                    foreach (var x in l)
                    {
                        int k = tl.ActiveAt(x.Time);
                        var v = sc.Data.Pos(sc.Actors[0], x.Time + 0.05f) - sc.Data.Pos(sc.Actors[0], x.Time - 0.05f);
                        TestContext.WriteLine($"x{rate} t {x.Time:0.000} slide {x.Value:0.000} 동작 {(k >= 0 ? AnimTestKit.Lib.Get(tl.Get(k).Clip).Id : "loco")} GK 속력 {v.Length() * 10:0.0}");
                    }
                }
            }
        }

        /// <summary>080 T13a 진단: GK 장면 발 미끄러짐 표본 상위 (시각·값·그 순간 동작).</summary>
        [Test, Explicit("080 진단")]
        public void Diagnose_KeeperSlide()
        {
            Reports();
            foreach (var kv in Scenes)
            {
                var r = MotionRun.Measure(kv.Value, 1f);
                if (!r.Metrics.TryGetValue("slide", out var l)) continue;
                var plan = AnimPlan.Build(AnimTestKit.Lib, AnimTestKit.Map, kv.Value.Data, RoadToPro.Core.Logging.NullLogger.Instance);
                var tl = plan.Timeline(kv.Value.Actors[0]);
                var top = new List<(float t, float v)>();
                foreach (var x in l) if (x.Value > 0.015f) top.Add((x.Time, x.Value));
                TestContext.WriteLine($"{kv.Key} p95 {r.Stat("slide", 95):0.000} n {l.Count} >1.5cm {top.Count}");
                foreach (var (t, v) in top)
                {
                    int k = tl.ActiveAt(t);
                    TestContext.WriteLine($"   t {t:0.00} slide {v:0.000} 동작 {(k >= 0 ? AnimTestKit.Lib.Get(tl.Get(k).Clip).Id : "loco")}");
                }
            }
        }

        static readonly Dictionary<string, MotionScene> LiveScenes = new Dictionary<string, MotionScene>();

        static readonly Dictionary<string, MotionScene> Scenes = new Dictionary<string, MotionScene>();
        static MotionScene SceneOf(string id) => Scenes[id];

        /// <summary>
        /// 080 T01 진단: 실경기(010 경로, 시드 7400~7403 + 011 기준 경기) GK 동작 이벤트의 GK 기준 공 위치(옆·높이·앞, m) 분포.
        /// 클립 접촉점·높이 범위 설계용. 결과는 specs/080 evidence/baseline.md에 옮긴다.
        /// </summary>
        [Test, Explicit("080 진단")]
        public void Diagnose_KeeperContactGeometry()
        {
            var sims = new MatchSim[5];
            System.Threading.Tasks.Parallel.For(0, sims.Length, m =>
            {
                var sim = m == 4 ? Sim(20261103UL, WithCheckpoints(CheckpointMode.All))
                                 : ShapeTestKit.Sim(WithCheckpoints(CheckpointMode.All), ShapeTestKit.Setup(seed: 7400UL + (ulong)m));
                sim.RunToEnd();
                sims[m] = sim;
            });
            var rows = new SortedDictionary<string, List<string>>();
            for (int m = 0; m < sims.Length; m++)
            {
                var sim = sims[m];
                for (int i = 0; i < sim.Log.Count; i++)
                {
                    var e = sim.Log[i];
                    bool gk = e.Kind == SimEventKind.Catch || e.Kind == SimEventKind.Parry || e.Kind == SimEventKind.Punch || e.Kind == SimEventKind.Smother
                              || e.Kind == SimEventKind.ClaimFail || e.Kind == SimEventKind.DiveStart || e.Part == BodyPart.Hand;
                    if (!gk || e.PlayerId < 0) continue;
                    int slot = sim.Context.Squad.SlotOf(e.PlayerId);
                    if (slot < 0 || !Squad.IsKeeperSlot(slot)) continue;
                    var clip = sim.ExtractClip(System.Math.Max(0, e.Tick - 30), e.Tick + 30);
                    var data = ClipConverter.ToHighlight(clip, PitchSpec.Default);
                    foreach (var ev in data.Events)
                    {
                        if (ev.Seq != e.Seq) continue;
                        var info = KeeperMotion.Decode(ev);
                        var p = data.Pos(ev.Entity, ev.Time);
                        float yaw = data.YawAt(ev.Entity, ev.Time);
                        float sy = (float)System.Math.Sin(yaw), cy = (float)System.Math.Cos(yaw);
                        var d = ev.BallPos - p;
                        float side = d.X * cy - d.Z * sy, fwd = d.X * sy + d.Z * cy;
                        string key = $"{ev.Kind}/{(info.Valid ? info.Kind.ToString() : "-")}/{(info.HasBand ? info.Band.ToString() : "-")}/{ev.Outcome}";
                        if (!rows.TryGetValue(key, out var l)) rows[key] = l = new List<string>();
                        l.Add($"side {side:+0.00;-0.00} up {ev.BallPos.Y:0.00} fwd {fwd:+0.00;-0.00} v {ev.BallVelOut.Length():0.0} dir {info.Direction}");
                    }
                }
            }
            foreach (var kv in rows)
            {
                TestContext.WriteLine($"## {kv.Key} ({kv.Value.Count})");
                foreach (var r in kv.Value) TestContext.WriteLine("  " + r);
            }
        }

        /// <summary>080 T12 진단: 기준 경기 GK 접촉마다 공(GK 루트 기준)·고른 클립 접촉점·루트 보정·손 IK·측정 거리.</summary>
        [Test, Explicit("080 진단")]
        public void Diagnose_GkContactsDetail()
        {
            var sim = Sim(20261103UL, WithCheckpoints(CheckpointMode.All));
            sim.RunUntilTick(36_000);
            for (int i = 0; i < sim.Log.Count; i++)
            {
                var e = sim.Log[i];
                if (e.Kind != SimEventKind.Catch && e.Kind != SimEventKind.Parry && e.Kind != SimEventKind.Punch) continue;
                var clip = sim.ExtractClip(System.Math.Max(0, e.Tick - 30), e.Tick + 30);
                var data = ClipConverter.ToHighlight(clip, PitchSpec.Default);
                var plan = AnimPlan.Build(AnimTestKit.Lib, AnimTestKit.Map, data, RoadToPro.Core.Logging.NullLogger.Instance);
                foreach (var ev in data.Events)
                {
                    if (ev.Seq != e.Seq) continue;
                    var tl = plan.Timeline(ev.Entity);
                    for (int k = 0; k < tl.Count; k++)
                    {
                        if (tl.SeqOf(k) != ev.Seq) continue;
                        var a = tl.Get(k);
                        var c = AnimTestKit.Lib.Get(a.Clip);
                        var p = data.Pos(ev.Entity, ev.Time);
                        float yaw = data.YawAt(ev.Entity, ev.Time);
                        float sy = (float)System.Math.Sin(yaw), cy = (float)System.Math.Cos(yaw);
                        var d = ev.BallPos - p;
                        plan.HandReachAt(ev.Entity, a.ContactAt, out var reach, out var hands, out var w);
                        var info = KeeperMotion.Decode(ev);
                        var sb = new System.Text.StringBuilder("  yaw°");
                        for (float dt = -1.0f; dt <= 0.61f; dt += 0.2f)
                        {
                            float tt = System.Math.Max(data.StartTime, System.Math.Min(data.EndTime, ev.Time + dt));
                            var v = data.Pos(ev.Entity, System.Math.Min(data.EndTime, tt + 0.05f)) - data.Pos(ev.Entity, tt);
                            sb.Append($" {dt:+0.0;-0.0}:{data.YawAt(ev.Entity, tt) * 57.3f:0}/v{System.Math.Atan2(v.X, v.Z) * 57.3f:0}");
                        }
                        var shot = data.BallAt(System.Math.Max(data.StartTime, ev.Time - 0.4f)) - p;
                        sb.Append($" | 공 0.4 s 전 방향 {System.Math.Atan2(shot.X, shot.Z) * 57.3f:0}");
                        float fy = plan.ScreenYaw(ev.Entity, a.ContactAt);
                        float fs = (float)System.Math.Sin(fy), fc = (float)System.Math.Cos(fy);
                        sb.Append($" | 화면 방향 {fy * 57.3f:0} 기준 공 옆 {d.X * fc - d.Z * fs:+0.00;-0.00} 앞 {d.X * fs + d.Z * fc:+0.00;-0.00}");
                        TestContext.WriteLine(sb.ToString());
                        TestContext.WriteLine($"{ev.Kind} {info.Kind}/{info.Band} t {ev.Time:0.00} ball side {d.X * cy - d.Z * sy:+0.00;-0.00} up {ev.BallPos.Y:0.00} fwd {d.X * sy + d.Z * cy:+0.00;-0.00} | clip {c.Id} cp ({c.ContactPoint.X:0.00},{c.ContactPoint.Y:0.00},{c.ContactPoint.Z:0.00}) rate {a.Rate:0.00} root ({a.RootOffset.X:0.00},{a.RootOffset.Z:0.00}) reach ({reach.X:0.00},{reach.Y:0.00},{reach.Z:0.00}) w {w:0.00} hands {hands} contactAt {a.ContactAt:0.00}");
                    }
                }
            }
            foreach (var r in Reports())
                foreach (var c in r.Contacts)
                    if (c.Kind == SimEventKind.Catch || c.Kind == SimEventKind.Parry || c.Kind == SimEventKind.Punch)
                        TestContext.WriteLine($"meter {r.Scene} {c.Clip} dist {c.Distance * 100:0.0} atContact {c.DistanceAtContact * 100:0.0} raw {c.DistanceRaw * 100:0.0} timeErr {c.TimeError * 1000:0} root {c.RootError * 100:0.0}");
        }

        static int Check(System.Text.StringBuilder fails, bool distance)
        {
            int measured = 0;
            foreach (var r in Reports())
            {
                TestContext.WriteLine(MotionRun.Summary(r));
                foreach (var c in r.Contacts)
                {
                    if (c.Kind != SimEventKind.Catch && c.Kind != SimEventKind.Parry && c.Kind != SimEventKind.Punch) continue;
                    if (c.Missed) continue;
                    measured++;
                    if (c.SimPart != BodyPart.Hand || c.ClipPart != BodyPart.Hand) fails.AppendLine($"{r.Scene} 부위 {c.ClipPart}/{c.SimPart}");
                    if (c.TimeError > 0.0335f) fails.AppendLine($"{r.Scene} {c.Clip} 시각 차 {c.TimeError * 1000:0} ms");
                    if (distance && c.Distance > 0.10f) fails.AppendLine($"{r.Scene} {c.Clip} 손–공 {c.Distance * 100:0.0} cm");
                }
            }
            return measured;
        }
    }
}
