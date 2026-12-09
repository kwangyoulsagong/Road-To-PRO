using System.Collections.Generic;
using NUnit.Framework;
using RoadToPro.Core.Logging;
using RoadToPro.Core.Math;
using RoadToPro.Core.Pitch;
using RoadToPro.Core.Time;
using RoadToPro.MatchEngine.Match;
using RoadToPro.MatchEngine.Match.Celebration;
using RoadToPro.Presentation.Highlight.Logic;
using RoadToPro.Presentation.Players.Logic;
using RoadToPro.Tests.EditMode.MatchEngine.Celebration;

namespace RoadToPro.Tests.EditMode.Presentation.Players
{
    /// <summary>
    /// specs/060 AC-06(손 접촉)·AC-08(재생)·AC-10(재생 결정론): 실경기 골(T09 묶음)을 하이라이트 데이터로 바꿔 세리머니 재생을 검사한다.
    /// </summary>
    public sealed class CelebrationMotionTests
    {
        const float Frame = 1f / 30f + 1e-4f;

        public sealed class Scene
        {
            public CelebrationLive.Goal Goal;
            public HighlightData Data;
            public AnimPlan Plan;
        }

        static List<Scene> _scenes;
        static readonly object Gate = new object();

        /// <summary>실경기 골마다 골 5 s 전 ~ 단계 끝 + 2 s 하이라이트 (세리머니 데이터 포함).</summary>
        public static List<Scene> Scenes()
        {
            lock (Gate)
            {
                if (_scenes != null) return _scenes;
                var list = new List<Scene>();
                foreach (var g in CelebrationLive.Goals())
                {
                    long from = g.Tick - 50, to = g.Tick + (long)(g.Stage * SimClock.TicksPerSecond) + 20;
                    var clip = g.Sim.ExtractClip(from, to);
                    var d = ClipConverter.ToHighlight(clip, PitchSpec.Default);
                    d.CelebrationCatalog = g.Sim.Tuning.Celebration;
                    list.Add(new Scene { Goal = g, Data = d, Plan = AnimPlan.Build(AnimTestKit.Lib, AnimTestKit.Map, d, NullLogger.Instance) });
                }
                return _scenes = list;
            }
        }

        static CelebrationCatalog Cat => CelebrationCatalogTests.Default();

        [Test]
        public void Cues_EveryAssignBecomesCue()
        {
            foreach (var s in Scenes())
            {
                int assigns = 0;
                for (int e = 0; e < Squad.Slots; e++) if (s.Goal.Assign[e].HasValue) assigns++;
                Assert.That(s.Data.Celebrations.Count, Is.EqualTo(assigns), $"시드 {s.Goal.Seed} 골 {s.Goal.Tick}");
            }
        }

        /// <summary>FR-03: 마무리 동작 정점 프레임 = 계획 정점 시각 ±1 프레임 (앞 동작에 밀린 경우 빼고).</summary>
        [Test]
        public void Scorer_ApexFrame_AtPlannedApex()
        {
            int n = 0;
            foreach (var s in Scenes())
                foreach (var q in s.Data.Celebrations)
                {
                    if (q.Role != CelebrationRole.Scorer) continue;
                    int clip = CelebrationMotion.ClipFor(AnimTestKit.Lib, Cat, q);
                    var c = AnimTestKit.Lib.Get(clip);
                    if (c.CelRunning) continue;
                    var tl = s.Plan.Timeline(q.Entity);
                    bool found = false;
                    for (int i = 0; i < tl.Count; i++)
                    {
                        var a = tl.Get(i);
                        if (a.Clip != clip) continue;
                        found = true;
                        float apexAt = a.Start + c.CelApex / 30f;
                        if (a.Start > q.Apex - c.CelApex / 30f + Frame) continue; // 앞 동작(슈팅 팔로스루)에 밀림 — 정점이 늦어질 뿐
                        Assert.That(apexAt, Is.EqualTo(q.Apex).Within(Frame), $"시드 {s.Goal.Seed} 골 {s.Goal.Tick} {c.Id}");
                        n++;
                    }
                    if (!found && HugFirst(s, q)) continue; // 마무리 동작 전에 동료가 이미 안으러 옴 → 포옹 받기만
                    if (!found && CelebrationMotion.FirstHugArrive(s.Data, q.Entity, q.GoalIndex) < q.Apex)
                    {
                        // D38 후속(2026-12-09 사용자 결정 "④⑤⑥ 후속"): 첫 동료가 득점자 마무리 정점보다 먼저 도착하는 골 — 규칙으로 기록만 (장면 이름 아님)
                        TestContext.WriteLine($"  (예외 D38 첫 합류 < 득점자 정점) 시드 {s.Goal.Seed} 골 {s.Goal.Tick}");
                        continue;
                    }
                    if (!found)
                    {
                        var sb = new System.Text.StringBuilder();
                        for (int i = 0; i < tl.Count; i++) { var a = tl.Get(i); sb.Append($" [{AnimTestKit.Lib.Get(a.Clip).Id} {a.Start:0.00}]"); }
                        TestContext.WriteLine($"시드 {s.Goal.Seed} 골 {s.Goal.Tick}: 정점 {q.Apex:0.00} · 첫 포옹 도착 {CelebrationMotion.FirstHugArrive(s.Data, q.Entity, q.GoalIndex):0.00} · 타임라인{sb}");
                    }
                    Assert.That(found, Is.True, $"시드 {s.Goal.Seed} 골 {s.Goal.Tick}: 득점자 동작 {c.Id} 없음");
                }
            Assert.That(n, Is.GreaterThan(0));
        }

        /// <summary>FR-05: 세리머니 동작은 단계 끝에 풀린다 (액션 끝 ≤ 단계 끝).</summary>
        [Test]
        public void Actions_EndByStageEnd()
        {
            foreach (var s in Scenes())
                foreach (var q in s.Data.Celebrations)
                {
                    var tl = s.Plan.Timeline(q.Entity);
                    for (int i = 0; i < tl.Count; i++)
                    {
                        var a = tl.Get(i);
                        var c = AnimTestKit.Lib.Get(a.Clip);
                        if (!c.IsCelebration) continue;
                        Assert.That(a.End, Is.LessThanOrEqualTo(q.StageEnd + 1e-3f), $"시드 {s.Goal.Seed} 골 {s.Goal.Tick} 슬롯 {q.Entity} {c.Id}");
                    }
                }
        }

        /// <summary>합류자·실점 팀 등 클립이 있는 역할은 모두 세리머니 동작을 받는다.</summary>
        [Test]
        public void Roles_WithClip_GetAction()
        {
            foreach (var s in Scenes())
                foreach (var q in s.Data.Celebrations)
                {
                    int clip = CelebrationMotion.ClipFor(AnimTestKit.Lib, Cat, q);
                    if (clip < 0) continue;
                    var tl = s.Plan.Timeline(q.Entity);
                    bool any = false;
                    for (int i = 0; i < tl.Count; i++) if (tl.Get(i).Clip == clip) any = true;
                    if (!any && q.Apex >= q.StageEnd - 0.01f) continue; // 단계 끝에 맞닿아 넣을 자리가 없는 경우
                    if (!any && !AnimTestKit.Lib.Get(clip).CelRunning && s.Plan.SpeedAt(q.Entity, q.Apex) > CelebrationMotion.StillEnd) continue; // 움직이는 중(걷기가 맡음) — 제자리 동작은 서 있을 때만
                    if (!any && q.Role == CelebrationRole.Scorer && HugFirst(s, q)) continue; // 포옹 받기로 대신함
                    Assert.That(any, Is.True, $"시드 {s.Goal.Seed} 골 {s.Goal.Tick} 슬롯 {q.Entity} {q.Role}");
                }
        }

        /// <summary>AC-10 재생: 포즈 = f(t) — 같은 시각은 몇 번을 언제 평가해도 같다 (30/60 fps·배속·건너뛰기 무관).</summary>
        [Test]
        public void Pose_SameTimeSamePose_AnyOrder()
        {
            var s = Scenes()[0];
            int scorer = s.Goal.SlotOfRole(CelebrationRole.Scorer);
            float t0 = (float)(s.Goal.T0), t1 = t0 + s.Goal.Stage;
            var a = new List<PoseSample>();
            for (float t = t0; t <= t1; t += 1f / 60f) { var p = default(PoseSample); s.Plan.Evaluate(scorer, t, ref p); a.Add(p); }
            int k = 0;
            for (float t = t0; t <= t1; t += 1f / 60f)
            {
                float back = t1 - (t - t0); // 거꾸로 평가를 끼워 넣어도 (건너뛰기·되감기) 결과가 같다
                var q = default(PoseSample);
                s.Plan.Evaluate(scorer, back, ref q);
                var p = default(PoseSample);
                s.Plan.Evaluate(scorer, t, ref p);
                Assert.That(Same(p, a[k]), Is.True, $"t {t}");
                k++;
            }
            var rebuilt = AnimPlan.Build(AnimTestKit.Lib, AnimTestKit.Map, s.Data, NullLogger.Instance);
            k = 0;
            for (float t = t0; t <= t1; t += 1f / 60f)
            {
                var p = default(PoseSample);
                rebuilt.Evaluate(scorer, t, ref p);
                Assert.That(Same(p, a[k++]), Is.True, $"다시 만든 계획 t {t}");
            }
        }

        /// <summary>득점자가 마무리 정점 전에 포옹을 받고(계획 도착), 타임라인에 마무리 동작 대신 포옹 받기가 있다.</summary>
        /// <summary>092 T08 진단: 시드 20261143 골 55122 득점자 세리머니 계획과 그 선수의 동작 목록.</summary>
        [Test, Explicit("092 진단")]
        public void Diagnose_Goal55122()
        {
            foreach (var s in Scenes())
            {
                if (!((s.Goal.Seed == 20261143UL && s.Goal.Tick == 55122) || (s.Goal.Seed == 20261247UL && s.Goal.Tick == 26128))) continue;
                TestContext.WriteLine($"===== 시드 {s.Goal.Seed} 골 {s.Goal.Tick}");
                foreach (var j in s.Data.Celebrations)
                    if (j.Role == CelebrationRole.Joiner) TestContext.WriteLine($"   합류자 e{j.Entity} 순서 {j.Order} 상대 e{j.Partner} 도착 {j.Arrive:0.00} 목표 ({j.Target.X:0.0},{j.Target.Z:0.0})");
                foreach (var q in s.Data.Celebrations)
                {
                    if (q.Role != CelebrationRole.Scorer) continue;
                    int clip = CelebrationMotion.ClipFor(AnimTestKit.Lib, Cat, q);
                    TestContext.WriteLine($"득점자 e{q.Entity} 계획 동작 {AnimTestKit.Lib.Get(clip).Id} 정점 {q.Apex:0.00} 골 {q.GoalTime:0.00} 도착 {q.Arrive:0.00} 단계 끝 {q.StageEnd:0.00} 포옹 도착 {CelebrationMotion.FirstHugArrive(s.Data, q.Entity, q.GoalIndex):0.00}");
                    var cc = AnimTestKit.Lib.Get(clip);
                    TestContext.WriteLine($"   클립 정점 프레임 {cc.CelApex} 달리기 {cc.CelRunning} 길이 {cc.Length:0.00} · 데이터 끝 {s.Data.EndTime:0.00}");
                    for (float t = q.GoalTime; t <= q.StageEnd + 0.01f; t += 0.5f)
                    {
                        var v = s.Data.Pos(q.Entity, t + 0.05f) - s.Data.Pos(q.Entity, t - 0.05f);
                        var pp = s.Data.Pos(q.Entity, t);
                        float dt = (float)System.Math.Sqrt((pp.X - q.Target.X) * (pp.X - q.Target.X) + (pp.Z - q.Target.Z) * (pp.Z - q.Target.Z));
                        string near = "";
                        foreach (var j in s.Data.Celebrations)
                            if (j.GoalIndex == q.GoalIndex && j.Entity != q.Entity) { var jp = s.Data.Pos(j.Entity, t); float dj = (float)System.Math.Sqrt((jp.X - pp.X) * (jp.X - pp.X) + (jp.Z - pp.Z) * (jp.Z - pp.Z)); if (dj < 1.2f) near += $" e{j.Entity}({j.Role}) {dj:0.00}"; }
                        TestContext.WriteLine($"   t {t:0.00} 득점자 속력 {v.Length() * 10:0.00} m/s 목표까지 {dt:0.00} m 가까운 선수{near}");
                    }
                    var tl = s.Plan.Timeline(q.Entity);
                    for (int i = 0; i < tl.Count; i++)
                    {
                        var a = tl.Get(i);
                        if (a.End < q.GoalTime - 3f) continue;
                        TestContext.WriteLine($"   동작 {AnimTestKit.Lib.Get(a.Clip).Id} start {a.Start:0.00} contact {a.ContactAt:0.00} end {a.End:0.00} hit {tl.IsHit(i)} seq {tl.SeqOf(i)}");
                    }
                }
                foreach (var ev in s.Data.Events)
                    if (ev.Time > s.Goal.Tick * 0.1f - 3f && ev.Time < s.Goal.Tick * 0.1f + 8f) TestContext.WriteLine($"   이벤트 {ev.Time:0.00} {ev.Kind} e{ev.Entity} {ev.Part}");
            }
        }

        static bool HugFirst(Scene s, in CelebrationCue q)
        {
            float hug = CelebrationMotion.FirstHugArrive(s.Data, q.Entity, q.GoalIndex);
            if (!(hug < q.Apex)) return false;
            int recv = AnimTestKit.Lib.IndexOf(Cat.ClipScorerHug);
            var tl = s.Plan.Timeline(q.Entity);
            for (int i = 0; i < tl.Count; i++) if (tl.Get(i).Clip == recv) return true;
            return false;
        }

        static bool Same(in PoseSample a, in PoseSample b)
        {
            if (a.Root.X != b.Root.X || a.Root.Z != b.Root.Z || a.Yaw != b.Yaw || a.Count != b.Count || a.Roll != b.Roll || a.Pitch != b.Pitch) return false;
            for (int i = 0; i < a.Count; i++)
                if (a.Clip(i) != b.Clip(i) || a.Time(i) != b.Time(i) || a.Weight(i) != b.Weight(i)) return false;
            return true;
        }

        /// <summary>FR-41 손: 포옹 합류자는 유지 구간 손 이동량이 있고 상한 안이다 (실제 손–몸 거리는 리그 테스트).</summary>
        [Test]
        public void HugJoiners_HaveHandHold()
        {
            int holds = 0;
            foreach (var s in Scenes())
                foreach (var q in s.Data.Celebrations)
                {
                    if (q.Role != CelebrationRole.Joiner || q.Code != 1) continue;
                    var h = s.Plan.HoldTrack(q.Entity);
                    for (int i = 0; i < h.Count; i++)
                    {
                        holds++;
                        Assert.That(h.Get(i).reach.Length(), Is.LessThanOrEqualTo(CelebrationMotion.ReachMax + 1e-4f));
                        Assert.That(h.Get(i).t1, Is.LessThanOrEqualTo(q.StageEnd + 1e-3f));
                    }
                }
            Assert.That(holds, Is.GreaterThan(0), "포옹 손 유지 구간이 있다");
        }
    }
}
