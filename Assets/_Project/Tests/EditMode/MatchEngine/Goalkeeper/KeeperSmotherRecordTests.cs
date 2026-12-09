using System.Collections.Generic;
using NUnit.Framework;
using RoadToPro.Core.Tuning;
using RoadToPro.MatchEngine.Match;
using RoadToPro.MatchEngine.Match.Events;
using RoadToPro.Tests.EditMode.MatchEngine.Match;
using RoadToPro.Tests.EditMode.MatchEngine.Tactics;

namespace RoadToPro.Tests.EditMode.MatchEngine.Goalkeeper
{
    /// <summary>
    /// specs/091: 1v1 덮치기 중 높은 공(≥ gk.oneOnOne.smotherMaxHeight) 손 받기는 Smother 이벤트를 내지 않는다 — 기록만 바뀌고 경기 흐름은 그대로.
    /// 비교 기준 = 같은 코드에서 smotherMaxHeight 10 m(옛 동작: 높이 무관 항상 Smother).
    /// </summary>
    [Category("Determinism")]
    public class KeeperSmotherRecordTests
    {
        const float Old = 10f;
        /// <summary>기본값 경기의 기준 높이 (goalkeeper.json 기본값 — 결정론 리뷰 L1).</summary>
        static readonly float H = RoadToPro.MatchEngine.Goalkeeper.GoalkeeperParams.Defaults.OneOnOneSmotherMaxHeight;

        static MatchSim Sim(ulong seed, float maxHeight)
        {
            var reg = MatchTestKit.Goalkeeper().Registry;
            var gk = TuningLoader.ParseBundle(reg, "{\"version\":1,\"values\":[{\"id\":\"gk.oneOnOne.smotherMaxHeight\",\"value\":" + maxHeight.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}]}");
            return new MatchSim(ShapeTestKit.Setup(seed: seed), ShapeTestKit.TuningWithShape(gk));
        }

        static bool HighSmother(in SimEvent e, float h) => e.Kind == SimEventKind.Smother && e.Z >= h;

        /// <summary>순번(Seq·RelatedSeq·Order)을 뺀 이벤트 내용이 같은지.</summary>
        static bool SameContent(in SimEvent a, in SimEvent b) =>
            a.Kind == b.Kind && a.Tick == b.Tick && a.Substep == b.Substep && a.Stage == b.Stage && a.Period == b.Period && a.Clock == b.Clock
            && a.Team == b.Team && a.PlayerId == b.PlayerId && a.OtherId == b.OtherId && a.X == b.X && a.Y == b.Y && a.Z == b.Z
            && a.BallPhase == b.BallPhase && a.ScenarioId == b.ScenarioId && a.Part == b.Part && a.A == b.A && a.B == b.B && a.F0 == b.F0 && a.F1 == b.F1;

        struct Pair
        {
            public string Fail;
            public int Removed, LowSmothers, HighSmothersOld, Goals, ReceiveMissing;
            public ulong HashA, HashA2, Seed;
        }

        static Pair[] _pairs;

        /// <summary>
        /// 시드 7400~7403(090 측정 시드) 경기를 새 동작(기본값)·옛 동작(10 m)으로 같이 돌려 매 틱 비교. 경기 4개 병렬, 한 번만.
        /// 094 T07: 시뮬이 바뀌어 4경기에 높은 공 Smother가 없으면 다음 4경기(최대 7411까지)를 더 돈다 — 장면 이름이 아니라 "표본이 나올 때까지" 규칙.
        /// </summary>
        static Pair[] Pairs()
        {
            if (_pairs != null) return _pairs;
            var all = new List<Pair>();
            for (ulong first = 7400UL; first < 7412UL; first += 4)
            {
                var batch = Batch(first);
                all.AddRange(batch);
                int removed = 0;
                foreach (var x in all) removed += x.Removed;
                if (removed > 0) break;
            }
            var again = Sim(7400UL, H);
            again.RunToEnd();
            var arr = all.ToArray();
            arr[0].HashA2 = again.Log.Hash;
            return _pairs = arr;
        }

        static Pair[] Batch(ulong first)
        {
            var o = new Pair[4];
            System.Threading.Tasks.Parallel.For(0, o.Length, m =>
            {
                ulong seed = first + (ulong)m;
                var cur = Sim(seed, H);
                var old = Sim(seed, Old);
                var p = new Pair { Seed = seed };
                float h = H;
                while (!cur.IsFinished || !old.IsFinished)
                {
                    bool a = cur.StepTick(), b = old.StepTick();
                    if (a != b) { p.Fail = $"시드 {seed} 끝나는 틱이 다름 (틱 {cur.Context.Tick})"; break; }
                    if (!a) break;
                    for (int s = 0; s < 22 && p.Fail == null; s++)
                        if (!cur.Context.SlotState(s).Position.Equals(old.Context.SlotState(s).Position))
                            p.Fail = $"시드 {seed} 틱 {cur.Context.Tick} 슬롯 {s} 위치 다름";
                    if (p.Fail == null && !cur.Context.Ball.Position.Equals(old.Context.Ball.Position)) p.Fail = $"시드 {seed} 틱 {cur.Context.Tick} 공 위치 다름";
                    if (p.Fail != null) break;
                }
                if (p.Fail == null)
                {
                    int i = 0, j = 0;
                    while (p.Fail == null && (i < cur.Log.Count || j < old.Log.Count))
                    {
                        if (j < old.Log.Count && HighSmother(old.Log[j], h))
                        {
                            // AC-01 실경기: 빠진 Smother 자리에 같은 순간(같은 틱·서브스텝 ±1) 같은 GK 손 받기가 남아 있다 (리뷰 L4)
                            var sm = old.Log[j];
                            bool rec = false;
                            for (int q = System.Math.Max(0, i - 8); q < cur.Log.Count && q <= i + 8 && !rec; q++)
                            {
                                var r = cur.Log[q];
                                rec = r.Tick == sm.Tick && r.PlayerId == sm.PlayerId && r.Part == BodyPart.Hand && System.Math.Abs(r.Substep - sm.Substep) <= 1
                                      && (r.Kind == SimEventKind.BallRecovered || r.Kind == SimEventKind.Interception || r.Kind == SimEventKind.PassReceived);
                            }
                            if (!rec) p.ReceiveMissing++;
                            p.Removed++; p.HighSmothersOld++; j++; continue;
                        }
                        if (i >= cur.Log.Count || j >= old.Log.Count) { p.Fail = $"시드 {seed} 이벤트 수 다름 (새 {cur.Log.Count}, 옛 {old.Log.Count}, 뺀 {p.Removed})"; break; }
                        if (!SameContent(cur.Log[i], old.Log[j])) { p.Fail = $"시드 {seed} 이벤트 다름: 새 {cur.Log[i]} / 옛 {old.Log[j]}"; break; }
                        if (cur.Log[i].Kind == SimEventKind.Smother) p.LowSmothers++;
                        if (cur.Log[i].Kind == SimEventKind.Goal) p.Goals++;
                        i++; j++;
                    }
                    for (int k = 0; k < cur.Log.Count && p.Fail == null; k++)
                        if (HighSmother(cur.Log[k], h)) p.Fail = $"시드 {seed} 새 동작에 높은 공 Smother 남음: {cur.Log[k]}";
                    p.HashA = cur.Log.Hash;
                }
                o[m] = p;
            });
            return o;
        }

        /// <summary>091 AC-01 (FR-01): 덮치기 중 손 잡기 — 공 0.59 m는 Smother, 0.60·1.5 m는 아님. 덮치기 아님·발은 늘 아님. 기본값 = 0.6 m.</summary>
        [Test]
        public void SmotherEvent_OnlyBelowMaxHeight()
        {
            float h = H;
            Assert.AreEqual(0.6f, h, "091 [제안] 기본값");
            Assert.IsTrue(RoadToPro.MatchEngine.Goalkeeper.GoalkeeperSystem.EmitsSmother(RoadToPro.MatchEngine.Goalkeeper.OneOnOneMode.Smother, true, 0.59f, h));
            Assert.IsFalse(RoadToPro.MatchEngine.Goalkeeper.GoalkeeperSystem.EmitsSmother(RoadToPro.MatchEngine.Goalkeeper.OneOnOneMode.Smother, true, 0.60f, h));
            Assert.IsFalse(RoadToPro.MatchEngine.Goalkeeper.GoalkeeperSystem.EmitsSmother(RoadToPro.MatchEngine.Goalkeeper.OneOnOneMode.Smother, true, 1.5f, h));
            Assert.IsFalse(RoadToPro.MatchEngine.Goalkeeper.GoalkeeperSystem.EmitsSmother(RoadToPro.MatchEngine.Goalkeeper.OneOnOneMode.Smother, false, 0.2f, h));
            Assert.IsFalse(RoadToPro.MatchEngine.Goalkeeper.GoalkeeperSystem.EmitsSmother(RoadToPro.MatchEngine.Goalkeeper.OneOnOneMode.Set, true, 0.2f, h));
            Assert.IsTrue(RoadToPro.MatchEngine.Goalkeeper.GoalkeeperSystem.EmitsSmother(RoadToPro.MatchEngine.Goalkeeper.OneOnOneMode.Smother, true, 1.5f, Old), "옛 동작(10 m)");
        }

        /// <summary>091 AC-01 (실경기): 측정 시드에서 높은 공 Smother가 빠진 자리에 같은 순간 GK 손 받기 기록은 남아 있다.</summary>
        [Test]
        public void HighCatch_HandReceiveRemains()
        {
            int removed = 0, missing = 0;
            foreach (var x in Pairs()) { removed += x.Removed; missing += x.ReceiveMissing; }
            Assert.Greater(removed, 0, "높은 공 Smother 표본 없음");
            Assert.AreEqual(0, missing, "손 받기 기록이 없는 높은 공 Smother");
        }

        /// <summary>091 AC-02 (FR-02): 위치·득점·끝 틱 같음, 이벤트는 높은 공 Smother만 빠짐, 같은 시드 2회 로그 해시 같음.</summary>
        [Test]
        public void HighCatchRecord_DoesNotChangeMatch()
        {
            var p = Pairs();
            var fails = new System.Text.StringBuilder();
            foreach (var x in p) if (x.Fail != null) fails.AppendLine(x.Fail);
            Assert.IsEmpty(fails.ToString());
            Assert.AreEqual(p[0].HashA, p[0].HashA2, "같은 시드 2회 이벤트 기록 해시");
        }

        /// <summary>091 AC-06 (FR-07): 사라진 Smother 수와 남은 땅볼 Smother 수를 기록한다 (GK 수비 행동 수는 Smother 1건마다 1 줄어든다 — 같은 순간 손 받기와 중복).</summary>
        [Test]
        public void RecordChange_Logged()
        {
            int removed = 0, low = 0, goals = 0;
            for (int m = 0; m < Pairs().Length; m++)
            {
                var x = Pairs()[m];
                TestContext.WriteLine($"시드 {x.Seed}: 사라진 높은 공 Smother {x.Removed} · 남은 땅볼 Smother {x.LowSmothers} · 골 {x.Goals}");
                removed += x.Removed; low += x.LowSmothers; goals += x.Goals;
            }
            int n = Pairs().Length;
            TestContext.WriteLine($"합계 {n}경기: 사라진 Smother {removed} (smothers 지표 {(removed + low) / (double)n:0.00} → {low / (double)n:0.00}/경기, GK 수비 행동 −{removed / (double)n:0.00}/경기) · 골 {goals}");
            Assert.Greater(removed, 0, "측정 시드에 높은 공 Smother가 있어야 기록 변화를 볼 수 있다 (090: 30953·43585)");
        }
    }
}
