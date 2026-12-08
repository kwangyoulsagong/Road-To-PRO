using System.Collections.Generic;
using NUnit.Framework;
using RoadToPro.Core.Math;
using RoadToPro.Core.Pitch;
using RoadToPro.MatchEngine.Match;
using RoadToPro.MatchEngine.Match.Diagnostics;
using RoadToPro.MatchEngine.Match.Events;
using RoadToPro.MatchEngine.Match.Replay;
using RoadToPro.Presentation.Highlight.Logic;
using RoadToPro.Tests.EditMode.MatchEngine.Tactics;
using static RoadToPro.Tests.EditMode.MatchEngine.Match.MatchTestKit;

namespace RoadToPro.Tests.EditMode.Presentation.Highlight
{
    /// <summary>
    /// specs/092 T01 (AC-02, FR-07): 액션 이벤트의 공 위치(SimEvent X·Y·Z)가 서브스텝 시작 공인지 끝 공인지.
    /// 시뮬 물리 단계는 킥·태클 예약 → 선수 이동 → 드리블 → 공 적분 → 공중볼·GK·수신 판정 순서라(PhysicsStage), 공 적분 뒤에 판정하는
    /// 이벤트의 공은 서브스텝 끝 위치다. 재생 변환은 이 표로 접촉 시각을 정한다(<see cref="EventBallTiming"/>).
    /// 실경기 시드 7400~7403(010 경로)을 100 Hz 원시 궤적과 비교한다.
    /// </summary>
    public class EventBallTimingTests
    {
        /// <summary>같은 위치로 보는 거리 (m). float 정규화 왕복 오차보다 크고 느린 공 한 서브스텝 이동(≥ 1 m/s × 10 ms)과 같다.</summary>
        const float Match = 0.01f;

        /// <summary>100 Hz 원시 공 궤적 (서브스텝 시작·끝). 092 ContactBallSpeedMeterTests도 쓴다.</summary>
        internal sealed class BallTrack : IRawTrajectorySink
        {
            public readonly List<float> Pre = new List<float>(), Post = new List<float>();
            public long First = -1;
            public void OnRawSubstep(long s, ReplayFrame pre, ReplayFrame post)
            {
                if (First < 0) First = s;
                int bo = ReplayFrame.BallEntity * ReplayFrame.Stride;
                Pre.Add(pre.Values[bo]); Pre.Add(pre.Values[bo + 1]); Pre.Add(pre.Values[bo + 2]);
                Post.Add(post.Values[bo]); Post.Add(post.Values[bo + 1]); Post.Add(post.Values[bo + 2]);
            }

            public bool TryGet(long s, out Vec3 pre, out Vec3 post)
            {
                long i = (s - First) * 3;
                pre = post = default;
                if (First < 0 || i < 0 || i + 2 >= Pre.Count) return false;
                pre = new Vec3(Pre[(int)i], Pre[(int)i + 1], Pre[(int)i + 2]);
                post = new Vec3(Post[(int)i], Post[(int)i + 1], Post[(int)i + 2]);
                return true;
            }

            /// <summary>[t0, t1]과 겹치는 서브스텝 중 원시 공 속력 최대 (m/s) — 시뮬이 그 구간에서 실제로 낸 가장 빠른 움직임(운반 공 킥 위치 맞춤 등 포함).</summary>
            public float MaxSpeed(double t0, double t1)
            {
                float best = 0f;
                for (long s = (long)System.Math.Floor(t0 * 100d); s * 0.01d < t1; s++)
                    if (TryGet(s, out var a, out var b)) best = System.Math.Max(best, (b - a).Length() / 0.01f);
                return best;
            }

            /// <summary>[t0, t1] (경기 시각 s) 동안 원시 공 이동 거리 / 시간 — 서브스텝마다 겹친 비율만큼 그 서브스텝 이동을 더한다.</summary>
            public float MeanSpeed(double t0, double t1)
            {
                double len = 0d;
                for (long s = (long)System.Math.Floor(t0 * 100d); s * 0.01d < t1; s++)
                {
                    if (!TryGet(s, out var a, out var b)) continue;
                    double lo = System.Math.Max(t0, s * 0.01d), hi = System.Math.Min(t1, (s + 1) * 0.01d);
                    if (hi > lo) len += (b - a).Length() * (hi - lo) / 0.01d;
                }
                return (float)(len / (t1 - t0));
            }
        }

        public struct Row
        {
            public int Pre, Post, Both, Neither;
            public float WorstNeither;
            public string Sample;
        }

        static Dictionary<(SimEventKind, BodyPart), Row> _table;

        /// <summary>(종류, 부위)별 이벤트 공 = 서브스텝 시작 / 끝 / 둘 다(정지 공) / 어느 것도 아님 개수. 경기 4개는 병렬로 한 번만.</summary>
        internal static Dictionary<(SimEventKind, BodyPart), Row> Table()
        {
            if (_table != null) return _table;
            var sims = new MatchSim[4];
            var tracks = new BallTrack[4];
            System.Threading.Tasks.Parallel.For(0, sims.Length, m =>
            {
                var s = ShapeTestKit.Sim(WithCheckpoints(CheckpointMode.All), ShapeTestKit.Setup(seed: 7400UL + (ulong)m));
                var t = new BallTrack();
                s.Context.RawSink = t;
                s.RunToEnd();
                sims[m] = s;
                tracks[m] = t;
            });
            var pitch = PitchSpec.Default;
            var o = new Dictionary<(SimEventKind, BodyPart), Row>();
            for (int m = 0; m < sims.Length; m++)
                for (int i = 0; i < sims[m].Log.Count; i++)
                {
                    var e = sims[m].Log[i];
                    if (!ClipConverter.IsActionKind(e.Kind)) continue;
                    if (e.X == 0f && e.Y == 0f && e.Z == 0f) continue;       // 공 위치 없는 이벤트 (재생은 프레임 공을 쓴다)
                    if (e.Substep < 0 || e.Substep >= SimEvent.TickEnd) continue; // 틱 단위 이벤트 (서브스텝 없음)
                    long s = e.Tick * 10 + e.Substep;
                    if (!tracks[m].TryGet(s, out var pre, out var post)) continue;
                    var ev = new Vec3(e.X * pitch.LengthM, e.Y * pitch.WidthM, e.Z);
                    float dPre = (ev - pre).Length(), dPost = (ev - post).Length();
                    var key = (e.Kind, e.Part);
                    o.TryGetValue(key, out var r);
                    bool a = dPre <= Match, b = dPost <= Match;
                    if (a && b) r.Both++;
                    else if (a) r.Pre++;
                    else if (b) r.Post++;
                    else
                    {
                        r.Neither++;
                        float w = System.Math.Min(dPre, dPost);
                        if (w > r.WorstNeither) { r.WorstNeither = w; r.Sample = $"시드 {7400 + m} 틱 {e.Tick} 서브 {e.Substep} 시작 {dPre * 100:0.0} · 끝 {dPost * 100:0.0} cm"; }
                    }
                    o[key] = r;
                }
            return _table = o;
        }

        /// <summary>092 T01 진단: 표 출력 (결과는 tasks.md T01 결과 줄에 옮긴다).</summary>
        [Test, Explicit("092 진단")]
        public void Diagnose_EventBallSubstep()
        {
            var keys = new List<(SimEventKind, BodyPart)>(Table().Keys);
            keys.Sort((x, y) => x.Item1 != y.Item1 ? x.Item1.CompareTo(y.Item1) : x.Item2.CompareTo(y.Item2));
            foreach (var k in keys)
            {
                var r = _table[k];
                TestContext.WriteLine($"{k.Item1} {k.Item2}: 시작 {r.Pre} · 끝 {r.Post} · 둘 다 {r.Both} · 아님 {r.Neither}"
                                      + (r.Neither > 0 ? $" (최악 {r.Sample})" : "") + $" → 표 {EventBallTiming.Of(k.Item1, k.Item2)}");
            }
        }

        /// <summary>
        /// 092 AC-02 회귀: 분류된 (종류, 부위)는 반대쪽 서브스텝 공과 맞는 경우가 0건이고, 한쪽으로만 맞는 조합(공 접촉)은 표에 빠짐없이 있다.
        /// 어느 서브스텝 공과도 맞지 않는 이벤트(공 위치가 접촉 공이 아닌 이벤트·서브스텝 중간 접촉)는 개수만 출력한다.
        /// </summary>
        [Test]
        public void LiveEvents_BallMatchesSubstep()
        {
            var fails = new System.Text.StringBuilder();
            foreach (var kv in Table())
            {
                var (kind, part) = kv.Key;
                var r = kv.Value;
                var at = EventBallTiming.Of(kind, part);
                if (r.Neither > 0) TestContext.WriteLine($"(참고) {kind} {part}: 어느 서브스텝 공과도 > 1 cm {r.Neither}건 / {r.Pre + r.Post + r.Both + r.Neither} (최악 {r.Sample})");
                if (at == EventBallTiming.At.Unknown)
                {
                    // 한쪽으로만 맞고 그게 다수면 공 접촉인데 표에 없다
                    bool oneSided = (r.Pre == 0) != (r.Post == 0);
                    if (oneSided && r.Pre + r.Post > r.Neither) fails.AppendLine($"{kind} {part}: 분류표에 없음 (시작 {r.Pre} · 끝 {r.Post} · 아님 {r.Neither})");
                    continue;
                }
                int wrong = at == EventBallTiming.At.SubstepEnd ? r.Pre : r.Post;
                if (wrong > 0) fails.AppendLine($"{kind} {part}: 표 {at}인데 반대 {wrong}건");
            }
            Assert.IsEmpty(fails.ToString());
        }
    }
}
