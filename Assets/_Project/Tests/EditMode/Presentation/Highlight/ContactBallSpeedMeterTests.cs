using System.Collections.Generic;
using NUnit.Framework;
using RoadToPro.Core.Math;
using RoadToPro.Core.Pitch;
using RoadToPro.MatchEngine.Match;
using RoadToPro.MatchEngine.Match.Events;
using RoadToPro.MatchEngine.Match.Replay;
using RoadToPro.Presentation.Highlight.Logic;
using RoadToPro.Presentation.Players.Logic;
using RoadToPro.Presentation.Players.Logic.Motion;
using RoadToPro.Tests.EditMode.MatchEngine.Tactics;
using RoadToPro.Tests.EditMode.Presentation.Players;
using static RoadToPro.Tests.EditMode.MatchEngine.Match.MatchTestKit;

namespace RoadToPro.Tests.EditMode.Presentation.Highlight
{
    /// <summary>
    /// specs/092 AC-02 · FR-07: 실경기(시드 7400~7403, 010 경로) 하이라이트 공 접촉 전부에서 접촉 직전 한 기록 프레임 구간의
    /// 화면 공(AnimPlan.BallVisual — 접촉 키 + 054 FR-35 보정) 순간 속력 최대 vs 같은 구간 시뮬 공 서브스텝 속력 최대(100 Hz 원시 궤적).
    /// 위반 = 화면 > 시뮬 × 1.5 이고 차 > 2 m/s (092 FR-01 [제안]). 경기는 32 s 구간(30 s 간격)으로 잘라 구간 안쪽 1 s 여유 밖 접촉만 잰다.
    /// </summary>
    public class ContactBallSpeedMeterTests
    {
        const long ChunkTicks = 320, StepTicks = 300, MarginTicks = 10;

        public struct Sample
        {
            public string Id;
            public SimEventKind Kind;
            public BodyPart Part;
            public float Screen, Keys, Sim, Lead, Gap, Snap;
            public int Match, Entity, PrevEntity;
            public long Seq, PrevSeq, Tick;
        }

        static List<Sample> _samples;

        /// <summary>
        /// 092 FR-20 예외 — 장면 이름이 아니라 규칙으로 고른다(시뮬이 바뀌어도 같은 종류만 빠지게, 2026-12-08 사용자 결정 "후속으로 넘기고 마무리").
        /// 같은 선수 50 ms 안 연속 접촉(D36): 두 동작의 보정 차 중 높이 성분(가슴·허벅지 받기 ↔ 발 터치)은 루트로 옮길 수 없다(FR-12는 수평만).
        /// (094 FR-07: D35 시뮬 공 순간 이동 예외 — 시뮬 공 서브스텝 속력 > 50 m/s — 는 094에서 시뮬을 고쳐 지웠다.)
        /// </summary>
        /// <summary>
        /// D36 후속(094 개정 2, 2026-12-09 사용자 결정 "⑤ 후속"): 부위 없는 볼 회수(070 드리블 이격 중 탈취·GK 회수)는 발·손 접촉 없이 소유만 넘어가
        /// 앞 사건(드리블 터치·테이크온 판정)과 짧은 간격에 054 보정이 걸리면 화면 공이 빨라진다(094 측정 7402:1952.32 · 7400:1461.88) — 규칙으로 기록만.
        /// </summary>
        static bool NoContactTransfer(in Sample s) => s.Kind == SimEventKind.BallRecovered && s.Part == BodyPart.None;

        static bool Excepted(in Sample s, out string why)
        {
            why = s.PrevEntity == s.Entity && s.Gap <= ShortGap.Window + 1e-3f ? "D36 같은 선수 연속 접촉"
                : NoContactTransfer(s) ? "D36 접촉 동작 없는 소유 이전" : null;
            return why != null;
        }

        static MatchSim[] _sims;

        internal static List<Sample> Samples()
        {
            if (_samples != null) return _samples;
            var sims = _sims = new MatchSim[4];
            var tracks = new EventBallTimingTests.BallTrack[4];
            System.Threading.Tasks.Parallel.For(0, sims.Length, m =>
            {
                var s = ShapeTestKit.Sim(WithCheckpoints(CheckpointMode.All), ShapeTestKit.Setup(seed: 7400UL + (ulong)m));
                var t = new EventBallTimingTests.BallTrack();
                s.Context.RawSink = t;
                s.RunToEnd();
                sims[m] = s;
                tracks[m] = t;
            });
            var o = new List<Sample>();
            for (int m = 0; m < sims.Length; m++)
            {
                var sim = sims[m];
                long end = sim.Log[sim.Log.Count - 1].Tick;
                for (long a = 0; a < end; a += StepTicks)
                {
                    var clip = sim.ExtractClip(a, a + ChunkTicks);
                    var data = ClipConverter.ToHighlight(clip, PitchSpec.Default);
                    var plan = AnimPlan.Build(AnimTestKit.Lib, AnimTestKit.Map, data, RoadToPro.Core.Logging.NullLogger.Instance);
                    var keys = new ContactKeys(data);
                    float lo = (a + MarginTicks) * 0.1f, hi = (a + StepTicks + MarginTicks) * 0.1f;
                    AnimEvent prev = default;
                    bool hasPrev = false;
                    foreach (var ev in data.Events)
                    {
                        if (!ContactKeys.IsBallTouch(ev.Kind) || AnimPlan.MissesBall(ev)) continue;
                        var pv = prev;
                        bool hp = hasPrev;
                        prev = ev;
                        hasPrev = true;
                        if (ev.Time < lo || ev.Time >= hi) continue;
                        // 기준: 시뮬 공 서브스텝 속력 최대 — 100 Hz 원시 궤적 (092 T03: 평균은 시뮬 자체의 순간 이동을 위반으로 잡음)
                        // 화면 공은 30 Hz 기록 프레임 사이를 보간하므로 측정 구간이 걸친 기록 프레임 구간 전체(앞뒤 프레임 경계까지)를 본다
                        double w0 = System.Math.Floor((ev.Time - 1d / 30d) * 30d) / 30d, w1 = System.Math.Ceiling(ev.Time * 30d) / 30d;
                        float sim0 = tracks[m].MaxSpeed(w0, w1);
                        float screen = BallVisualCorrectionTests.MaxSpeedThrough(plan.BallVisual, ev.Time);
                        // 접촉 직전 화면 공이 기록 프레임 공에서 벗어난 최대 거리 (화면 공 이동량, FR-07)
                        float lead = 0f;
                        for (float t = ev.Time - 1f / 30f; t < ev.Time; t += 0.001f) lead = System.Math.Max(lead, (plan.BallVisual(t) - data.BallAt(t)).Length());
                        o.Add(new Sample { Id = $"{7400 + m}:{ev.Time:0.00}", Kind = ev.Kind, Part = ev.Part, Screen = screen,
                            Keys = BallVisualCorrectionTests.MaxSpeedThrough(keys.Ball, ev.Time), Sim = sim0, Lead = lead, Gap = ev.Time - keys.PrevKeyBefore(ev.Time), Snap = BallVisualCorrectionTests.ContactSnap(plan.BallVisual, ev.Time, sim0),
                            Match = m, Entity = ev.Entity, Seq = ev.Seq, Tick = (long)(ev.Time * 10f),
                            PrevEntity = hp ? pv.Entity : -1, PrevSeq = hp ? pv.Seq : -1 });
                    }
                }
            }
            return _samples = o;
        }

        static float Pct(List<float> v, float p)
        {
            if (v.Count == 0) return 0f;
            v.Sort();
            return v[System.Math.Min(v.Count - 1, (int)System.Math.Ceiling(p / 100f * v.Count) - 1)];
        }

        /// <summary>092 AC-02: 위반 0건. 분포(화면/시뮬 비 중앙값·p95·최대, 화면 공 이동량 최대)와 종류별 위반을 출력한다.</summary>
        [Test]
        public void LiveContacts_NoSpeedJump()
        {
            var ratio = new List<float>();
            var lead = new List<float>();
            var snap = new List<float>();
            var fails = new List<Sample>();
            var byKind = new SortedDictionary<string, int>();
            foreach (var s in Samples())
            {
                ratio.Add(s.Screen / System.Math.Max(0.5f, s.Sim));
                lead.Add(s.Lead);
                snap.Add(s.Snap);
                if (!BallVisualCorrectionTests.Jumps(s.Screen, s.Sim)) continue;
                if (Excepted(s, out var why)) { TestContext.WriteLine($"  (예외 {why}) {s.Id} {s.Kind} {s.Part} 화면 {s.Screen:0.0} · 시뮬 {s.Sim:0.0} m/s"); continue; }
                fails.Add(s);
                var k = s.Kind + " " + s.Part;
                byKind.TryGetValue(k, out var n);
                byKind[k] = n + 1;
            }
            int keyFails = 0;
            var keyByKind = new SortedDictionary<string, int>();
            foreach (var s in Samples())
                if (BallVisualCorrectionTests.Jumps(s.Keys, s.Sim))
                {
                    keyFails++;
                    var k = s.Kind + " " + s.Part;
                    keyByKind.TryGetValue(k, out var n);
                    keyByKind[k] = n + 1;
                    if (keyFails <= 15) TestContext.WriteLine($"  [키] {s.Id} {k} 키 {s.Keys:0.0} · 시뮬 {s.Sim:0.0} m/s · 앞 키 {s.Gap * 1000:0} ms");
                }
            TestContext.WriteLine($"접촉 키만(054 보정 제외) 위반 {keyFails}건");
            foreach (var kv in keyByKind) TestContext.WriteLine($"  [키] 위반 {kv.Key}: {kv.Value}");
            TestContext.WriteLine($"접촉 {Samples().Count}건 · 위반 {fails.Count}건");
            TestContext.WriteLine($"화면/시뮬 속력 비 중앙값 {Pct(ratio, 50):0.00} · p95 {Pct(ratio, 95):0.00} · 최대 {Pct(ratio, 100):0.00}");
            TestContext.WriteLine($"화면 공 이동량(기록 프레임 공 대비) p95 {Pct(lead, 95) * 100:0.0} cm · 최대 {Pct(lead, 100) * 100:0.0} cm");
            int snaps = 0;
            foreach (var v in snap) if (v > 0.05f) snaps++;
            TestContext.WriteLine($"(기록) 접촉 순간 화면 공 되돌림(054 FR-35 보정 해제) > 5 cm {snaps}건 · p95 {Pct(snap, 95) * 100:0.0} cm · 최대 {Pct(snap, 100) * 100:0.0} cm");
            foreach (var kv in byKind) TestContext.WriteLine($"  위반 {kv.Key}: {kv.Value}");
            int kicks = 0;
            foreach (var f in fails)
                if ((f.Kind == SimEventKind.Pass || f.Kind == SimEventKind.Shot) && kicks++ < 8)
                    TestContext.WriteLine($"  [킥] {f.Id} {f.Kind} {f.Part} 화면 {f.Screen:0.0} · 키 {f.Keys:0.0} · 시뮬 {f.Sim:0.0} m/s · 이동량 {f.Lead * 100:0.0} cm · 앞 키 {f.Gap * 1000:0} ms");
            fails.Sort((x, y) => (y.Screen - y.Sim).CompareTo(x.Screen - x.Sim));
            for (int i = 0; i < System.Math.Min(25, fails.Count); i++)
                TestContext.WriteLine($"  {fails[i].Id} {fails[i].Kind} {fails[i].Part} 화면 {fails[i].Screen:0.0} · 시뮬 {fails[i].Sim:0.0} m/s · 이동량 {fails[i].Lead * 100:0.0} cm · 앞 키 {fails[i].Gap * 1000:0} ms");
            Assert.AreEqual(0, fails.Count, "접촉 직전 화면 공 따라잡기");
        }
            /// <summary>092 AC-06: 접촉 순간 화면 공 되돌림 ≤ 1 cm (054 FR-35 보정을 접촉 순간 풀지 않음, 092 FR-08).</summary>
        [Test]
        public void LiveContacts_NoContactSnap()
        {
            var bad = new List<Sample>();
            foreach (var s in Samples())
            {
                if (s.Snap <= 0.01f) continue;
                if (Excepted(s, out var why)) { TestContext.WriteLine($"  (예외 {why}) {s.Id} {s.Kind} 되돌림 {s.Snap * 100:0.0} cm"); continue; }
                bad.Add(s);
            }
            bad.Sort((x, y) => y.Snap.CompareTo(x.Snap));
            for (int i = 0; i < System.Math.Min(15, bad.Count); i++)
                TestContext.WriteLine($"  {bad[i].Id} {bad[i].Kind} {bad[i].Part} 되돌림 {bad[i].Snap * 100:0.0} cm · 앞 키 {bad[i].Gap * 1000:0} ms");
            Assert.AreEqual(0, bad.Count, $"접촉 순간 되돌림 > 1 cm (전체 {Samples().Count})");
        }

        /// <summary>
        /// 092 AC-08 (개정 2): 다른 선수 짧은 간격(≤ 0.05 s) 연속 접촉 쌍 전부 — 두 접촉의 접촉 부위–화면 공 ≤ 054 FR-31, 루트 오차 ≤ 25 cm,
        /// 그 두 선수 발 미끄러짐 p95·최대가 054 FR-10(MotionStandards) 안. 장면 = 접촉 앞뒤 2 s.
        /// </summary>
        [Test]
        public void LiveShortGap_RootAndSlide()
        {
            var std = RoadToPro.Tests.EditMode.Presentation.Players.Motion.MotionStandardsTests.Load();
            var fails = new System.Text.StringBuilder();
            int pairs = 0;
            foreach (var s in Samples())
            {
                if (s.PrevEntity < 0 || s.PrevEntity == s.Entity || s.Gap > ShortGap.Window) continue;
                if (NoContactTransfer(s)) { TestContext.WriteLine($"  (예외 D36 접촉 동작 없는 소유 이전) {s.Id}"); continue; }
                pairs++;
                var clip = _sims[s.Match].ExtractClip(s.Tick - 20, s.Tick + 20);
                var data = ClipConverter.ToHighlight(clip, PitchSpec.Default);
                var ms = new RoadToPro.Verification.Samples.Motion.MotionScene { Id = $"short-{s.Id}", Data = data, Actors = new[] { s.PrevEntity, s.Entity } };
                var r = RoadToPro.Tests.EditMode.Presentation.Players.Motion.MotionRun.Measure(ms);
                foreach (var c in r.Contacts)
                {
                    if (c.Seq != s.Seq && c.Seq != s.PrevSeq || c.Missed) continue;
                    if (c.Distance > c.DistanceLimit + 1e-4f) fails.AppendLine($"{s.Id} e{c.Entity} {c.Clip} 접촉 {c.Distance * 100:0.0} > {c.DistanceLimit * 100:0} cm");
                    if (c.RootError > ShortGap.RootMax + 1e-3f) fails.AppendLine($"{s.Id} e{c.Entity} 루트 {c.RootError * 100:0.0} cm");
                }
                // D37 후속(2026-12-09 사용자 결정): 뒤 접촉이 GK 손 접촉(슛 직후 선방 — 다른 선수 짧은 간격이 정상인 경우)이면 미끄러짐은 GK 장면 디딤 문제로 기록만 (규칙, 장면 이름 아님)
                var gkHand = s.Kind == SimEventKind.Catch || s.Kind == SimEventKind.Parry || s.Kind == SimEventKind.Punch || s.Kind == SimEventKind.Save;
                if (gkHand && r.Metrics.ContainsKey("slide")) TestContext.WriteLine($"  (예외 D37) {s.Id} {s.Kind} 미끄러짐 p95 {r.Stat("slide", 95) * 100:0.0} · 최대 {r.Max("slide") * 100:0.0} cm");
                else if (r.Metrics.ContainsKey("slide"))
                {
                    if (r.Stat("slide", 95) > std.Max("slideP95")) fails.AppendLine($"{s.Id} 미끄러짐 p95 {r.Stat("slide", 95) * 100:0.0} cm");
                    if (r.Max("slide") > std.Max("slideMax")) fails.AppendLine($"{s.Id} 미끄러짐 최대 {r.Max("slide") * 100:0.0} cm");
                }
            }
            TestContext.WriteLine($"다른 선수 짧은 간격 연속 접촉 {pairs}쌍");
            Assert.IsEmpty(fails.ToString());
        }

        /// <summary>092 개정 3 진단: 핑퐁 장면 시뮬 이벤트 순서.</summary>
        [Test, Explicit("092 진단")]
        public void Diagnose_PingPongSim()
        {
            foreach (var (seed, at) in new[] { (7400UL, 2480.56f), (7400UL, 1834.00f), (7401UL, 1724.36f), (7401UL, 787.16f), (7400UL, 2869.17f) })
            {
                var sim = ShapeTestKit.Sim(WithCheckpoints(CheckpointMode.All), ShapeTestKit.Setup(seed: seed));
                sim.RunUntilTick((long)(at * 10) + 10);
                TestContext.WriteLine($"== {seed}:{at:0.00}");
                for (int i = 0; i < sim.Log.Count; i++)
                {
                    var e = sim.Log[i];
                    double t = e.Tick * 0.1 + System.Math.Max((int)e.Substep, 0) * 0.01;
                    if (t < at - 0.4 || t > at + 0.2) continue;
                    TestContext.WriteLine($"  {t:0.00} {e.Kind} {e.Part} p{e.PlayerId} o{e.OtherId} sub {e.Substep} stage {e.Stage} phase {e.BallPhase} A {e.A} B {e.B} F0 {e.F0:0.00} F1 {e.F1:0.00} z {e.Z:0.00}");
                }
            }
        }

        /// <summary>092 개정 4 진단: 다른 선수 짧은 간격 쌍마다 앞뒤 이벤트 — 종류·부위·서브스텝·시뮬 선수–공(기록 프레임 공) 거리.</summary>
        [Test, Explicit("092 진단")]
        public void Diagnose_ShortGapSim()
        {
            foreach (var s in Samples())
            {
                if (s.PrevEntity < 0 || s.PrevEntity == s.Entity || s.Gap > ShortGap.Window) continue;
                var sim = _sims[s.Match];
                var clip = sim.ExtractClip(s.Tick - 5, s.Tick + 5);
                var data = ClipConverter.ToHighlight(clip, PitchSpec.Default);
                var sb = new System.Text.StringBuilder($"== {s.Id} 앞 e{s.PrevEntity} → e{s.Entity} 간격 {s.Gap * 1000:0} ms\n");
                foreach (var ce in clip.Events)
                {
                    double t = ClipConverter.EventTime(ce);
                    if (System.Math.Abs(t - (s.Tick * 0.1 + (s.Gap > 0 ? 0 : 0))) > 0.6) continue;
                    if (!ClipConverter.IsActionKind(ce.Kind)) continue;
                    int f = (int)System.Math.Round(t * 30) - (int)clip.Frames[0].Index;
                    if (f < 0 || f >= clip.Frames.Length) continue;
                    int slot = -1;
                    var fr = clip.Frames[f];
                    for (int i = 0; i < fr.PlayerIds.Length; i++) if (fr.PlayerIds[i] == ce.PlayerId) slot = i;
                    float dist = -1f;
                    if (slot >= 0)
                    {
                        int o = slot * ReplayFrame.Stride, b = ReplayFrame.BallEntity * ReplayFrame.Stride;
                        float dx = fr.Values[o] - fr.Values[b], dy = fr.Values[o + 1] - fr.Values[b + 1];
                        dist = (float)System.Math.Sqrt(dx * dx + dy * dy);
                    }
                    sb.Append($"   {t:0.000} {ce.Kind} {ce.Part} 슬롯 {slot} 서브 {ce.Substep} 단계 {ce.Stage} 선수–공 {dist:0.00} m 공상태 {ce.BallPhase}\n");
                }
                TestContext.WriteLine(sb.ToString());
            }
        }

        /// <summary>092 T03c 진단: 짧은 간격 연속 접촉 쌍의 이벤트·선수·동작.</summary>
        [Test, Explicit("092 진단")]
        public void Diagnose_ShortGapPairs()
        {
            foreach (var (seed, at) in new[] { (7402UL, 1952.32f) }) // 094 T07 진단
            {
                var sim = ShapeTestKit.Sim(WithCheckpoints(CheckpointMode.All), ShapeTestKit.Setup(seed: seed));
                sim.RunUntilTick((long)(at * 10) + 40);
                var clip = sim.ExtractClip((long)(at * 10) - 30, (long)(at * 10) + 30);
                var data = ClipConverter.ToHighlight(clip, PitchSpec.Default);
                var plan = AnimPlan.Build(AnimTestKit.Lib, AnimTestKit.Map, data, RoadToPro.Core.Logging.NullLogger.Instance);
                TestContext.WriteLine($"== {seed}:{at:0.00}");
                foreach (var ev in data.Events)
                {
                    if (System.Math.Abs(ev.Time - at) > 0.12f) continue;
                    string clipId = "-";
                    var tl = plan.Timeline(ev.Entity);
                    for (int k = 0; k < tl.Count; k++) if (tl.SeqOf(k) == ev.Seq) clipId = AnimTestKit.Lib.Get(tl.Get(k).Clip).Id + $" @{tl.Get(k).ContactAt:0.000}";
                    var off = plan.BallVisual(ev.Time) - plan.BallKeyed(ev.Time);
                    TestContext.WriteLine($"  {ev.Time:0.000} {ev.Kind} {ev.Part} e{ev.Entity} seq {ev.Seq} clip {clipId} 보정 {off.Length() * 100:0.0} cm ({off.X:0.00},{off.Y:0.00},{off.Z:0.00})");
                }
            }
        }

        /// <summary>092 T03 진단: 시드 7400 한 킥(57.01 s) 앞뒤 원시 공·기록 프레임 공·접촉 키.</summary>
        [Test, Explicit("092 진단")]
        public void Diagnose_KickKey()
        {
            var sim = ShapeTestKit.Sim(WithCheckpoints(CheckpointMode.All), ShapeTestKit.Setup(seed: 7400UL));
            var t = new EventBallTimingTests.BallTrack();
            sim.Context.RawSink = t;
            sim.RunToEnd();
            var clip = sim.ExtractClip(560, 580);
            var data = ClipConverter.ToHighlight(clip, PitchSpec.Default);
            var keys = new ContactKeys(data);
            float hx = PitchSpec.Default.LengthM * 0.5f, hw = PitchSpec.Default.WidthM * 0.5f;
            foreach (var ev in clip.Events)
                if (ev.Tick >= 569 && ev.Tick <= 571) TestContext.WriteLine($"sim ev {ev.Kind} {ev.Part} tick {ev.Tick} sub {ev.Substep} pos ({ev.X * PitchSpec.Default.LengthM - hx:0.000},{ev.Z:0.000},{ev.Y * PitchSpec.Default.WidthM - hw:0.000})");
            foreach (var ev in data.Events)
                if (ev.Time > 56.9f && ev.Time < 57.1f) TestContext.WriteLine($"anim ev {ev.Kind} {ev.Part} t {ev.Time:0.0000} ball ({ev.BallPos.X:0.000},{ev.BallPos.Y:0.000},{ev.BallPos.Z:0.000})");
            for (long s = 5695; s <= 5705; s++)
            {
                t.TryGet(s, out var a, out var b);
                TestContext.WriteLine($"raw s {s} pre ({a.X - hx:0.000},{a.Z:0.000},{a.Y - hw:0.000}) post ({b.X - hx:0.000},{b.Z:0.000},{b.Y - hw:0.000})");
            }
            for (float tt = 56.96f; tt <= 57.04f; tt += 0.005f)
            {
                data.FrameAt(tt, out var f, out var al);
                var k = keys.Ball(tt); var fb = data.BallAt(tt);
                TestContext.WriteLine($"t {tt:0.000} frame {f}+{al:0.00} keys ({k.X:0.000},{k.Y:0.000},{k.Z:0.000}) frameBall ({fb.X:0.000},{fb.Y:0.000},{fb.Z:0.000})");
            }
        }
    }
}
