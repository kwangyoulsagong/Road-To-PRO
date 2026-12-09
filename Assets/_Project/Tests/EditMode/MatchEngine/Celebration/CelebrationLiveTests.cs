using NUnit.Framework;
using RoadToPro.Core.Math;
using RoadToPro.MatchEngine.Match;
using RoadToPro.MatchEngine.Match.Celebration;
using RoadToPro.MatchEngine.Match.Events;

namespace RoadToPro.Tests.EditMode.MatchEngine.Celebration
{
    /// <summary>specs/060 AC-06·07 시뮬 부분, FR-64: 실경기 골 묶음의 합류 간격·실점 팀 접근·GK 박스·경기 결과 불변.</summary>
    public sealed class CelebrationLiveTests
    {
        static CelebrationCatalog C => CelebrationCatalogTests.Default();
        const float PenaltyDepth = 16.5f;
        /// <summary>"다가감" 판정 속도 (m/s): 걷는 속도 수준의 의도적 접근. 남은 관성·분리 밀림(≤ 1 m/s)은 접근으로 보지 않는다.</summary>
        const float WalkApproach = 1.0f;
        /// <summary>D38 후속 규칙 예외: 3 m 경계 안쪽 폭 (m)·조깅 접근 속도 상한 (m/s).</summary>
        const float D38Edge = 0.5f, D38Jog = 2.0f;
        /// <summary>전력질주(7 m/s)에서 계획 감속으로 멈추는 시간 (s).</summary>
        static float SprintStop => 7f / C.PlanDecel;

        /// <summary>합류 중 시뮬 몸 중심 간격이 합류 원 최소보다 많이 좁지 않다 (몸통 겹침 3 cm의 시뮬 대리 — 3D 판정은 T16).</summary>
        [Test]
        public void Joiners_NoBodyOverlap_InSim()
        {
            foreach (var g in CelebrationLive.Goals())
            {
                int scorer = g.SlotOfRole(CelebrationRole.Scorer);
                if (scorer < 0) continue;
                foreach (var f in g.Clip.Frames)
                    for (int s = 0; s < Squad.Slots; s++)
                    {
                        if (g.Role(s) != CelebrationRole.Joiner) continue;
                        float d = Vec2.Distance(CelebrationLive.Goal.Pos(f, s), CelebrationLive.Goal.Pos(f, scorer));
                        Assert.That(d, Is.GreaterThanOrEqualTo(C.RingMin - 0.25f), $"시드 {g.Seed} 골 {g.Tick} 슬롯 {s} 프레임 {f.Index}");
                    }
            }
        }

        /// <summary>
        /// FR-53: 반응 뒤 실점 팀 선수가 스스로 득점자·합류자 쪽으로 움직여 3 m 안에 있는 프레임 0.
        /// 득점자 무리가 지나가며 가까워지는 것(득점 팀이 움직인 경우)은 실점 팀이 다가간 것이 아니다.
        /// </summary>
        [Test]
        public void Conceding_NeverApproachesWithin3m()
        {
            int violations = 0;
            string first = null;
            foreach (var g in CelebrationLive.Goals())
            {
                int scorer = g.SlotOfRole(CelebrationRole.Scorer);
                if (scorer < 0) continue;
                int other = 1 - g.ScoringTeam;
                // 골 순간 전력질주 관성(7 m/s ÷ 계획 감속 4 m/s² ≈ 1.75 s)이 끝난 뒤부터 판정한다 — 그 전 접근은 판단이 아니라 관성
                float from = SprintStop;
                var frames = g.Clip.Frames;
                // D38 후속(095 T06a, 2026-12-09 사용자 결정 "095 마무리, 096에서 고침"): 관성이 끝난 순간 실점 필드 선수가 득점자 마무리 지점 3 m 안에 서 있는 골은
                // 계획기가 실점 팀 정지 위치를 보지 않고 마무리 지점을 정한 골이다(축하 무리가 실점 선수들 사이로 온다) — 그 골의 접근은 기록만. 규칙, 장면 이름 아님
                bool finishAmongConceding = false;
                for (int s = other * Squad.SlotsPerTeam + 1; s < (other + 1) * Squad.SlotsPerTeam; s++)
                    if (Vec2.Distance(CelebrationLive.Goal.Pos(g.At(from), s), g.Target(scorer)) < C.KeepOut) finishAmongConceding = true;
                if (finishAmongConceding) TestContext.WriteLine($"  (예외 D38 마무리 지점 옆 실점 선수) 시드 {g.Seed} 골 {g.Tick}");
                for (int s = other * Squad.SlotsPerTeam + 1; s < (other + 1) * Squad.SlotsPerTeam; s++) // 실점 GK는 골문 앞에 머문다 (필드 선수만)
                {
                    for (int i = 1; i < frames.Length; i++)
                    {
                        float t = frames[i].Index / (float)CelebrationLive.Fps - g.T0;
                        if (t < from) continue;
                        int o = NearestGroup(g, frames[i], s, out float d);
                        if (o < 0 || d >= C.KeepOut) continue;
                        var move = CelebrationLive.Goal.Pos(frames[i], s) - CelebrationLive.Goal.Pos(frames[i - 1], s);
                        var toward = CelebrationLive.Goal.Pos(frames[i], o) - CelebrationLive.Goal.Pos(frames[i], s);
                        float tl = toward.Length();
                        if (tl < 1e-3f) continue;
                        float approach = Vec2.Dot(move, toward / tl) * CelebrationLive.Fps; // m/s
                        // D38 후속(2026-12-09 사용자 결정 "⑦ 후속 D38에 합침"): 3 m 경계 바로 안(≥ 2.5 m)을 조깅 속도(≤ 2 m/s)로 스치는 접근은 세리머니 계획 문제로 기록만 — 규칙, 장면 이름 아님
                        if (approach > WalkApproach && d >= C.KeepOut - D38Edge && approach <= D38Jog)
                        {
                            TestContext.WriteLine($"  (예외 D38 경계 접근) 시드 {g.Seed} 골 {g.Tick} 슬롯 {s} t {t:F2} 거리 {d:F2} 접근 {approach:F2} m/s");
                            continue;
                        }
                        if (approach > WalkApproach && finishAmongConceding) continue;
                        if (approach > WalkApproach)
                        {
                            violations++;
                            first ??= $"시드 {g.Seed} 골 {g.Tick} 슬롯 {s} t {t:F2} 거리 {d:F2} 접근 {approach:F2} m/s";
                        }
                    }
                }
            }
            Assert.That(violations, Is.Zero, first);
        }

        static int NearestGroup(CelebrationLive.Goal g, RoadToPro.MatchEngine.Match.Replay.ReplayFrame f, int s, out float best)
        {
            best = float.MaxValue;
            int who = -1;
            var p = CelebrationLive.Goal.Pos(f, s);
            for (int o = 0; o < Squad.Slots; o++)
            {
                var r = g.Role(o);
                if (r != CelebrationRole.Scorer && r != CelebrationRole.Joiner) continue;
                float d = Vec2.Distance(p, CelebrationLive.Goal.Pos(f, o));
                if (d < best) { best = d; who = o; }
            }
            return who;
        }

        /// <summary>FR-43: 득점 팀 GK는 박스 안에 머문다 — 골 순간 박스 밖(전진 수비)이면 박스 쪽으로만 움직인다.</summary>
        [Test]
        public void TeamKeeper_StaysInOrReturnsToOwnBox()
        {
            foreach (var g in CelebrationLive.Goals())
            {
                int gk = g.ScoringTeam * Squad.SlotsPerTeam;
                if (g.Role(gk) != CelebrationRole.TeamKeeper) continue;
                float L = g.Sim.Setup.Pitch.LengthM;
                bool ownAtZero = g.Event.X * L > L * 0.5f; // 골은 상대 골문
                float prev = float.MaxValue;
                float from = (C.NetContactMax + C.NetHold) * g.Stage / C.StageBase; // 관성 감속 뒤
                foreach (var f in g.Clip.Frames)
                {
                    if (f.Index / (float)CelebrationLive.Fps - g.T0 < from) continue;
                    float x = f.X(gk);
                    float outside = ownAtZero ? System.Math.Max(0f, x - PenaltyDepth) : System.Math.Max(0f, (L - PenaltyDepth) - x);
                    Assert.That(outside, Is.LessThanOrEqualTo(prev + 0.05f), $"시드 {g.Seed} 골 {g.Tick}: 득점 팀 GK가 박스에서 멀어짐 x {x:F1}");
                    prev = outside;
                }
                var tgt = g.Target(gk);
                float tgtOut = ownAtZero ? System.Math.Max(0f, tgt.X - PenaltyDepth) : System.Math.Max(0f, (L - PenaltyDepth) - tgt.X);
                float x0 = g.Clip.Frames[0].X(gk);
                float startOut = ownAtZero ? System.Math.Max(0f, x0 - PenaltyDepth) : System.Math.Max(0f, (L - PenaltyDepth) - x0);
                Assert.That(tgtOut == 0f || tgtOut < startOut, Is.True, $"시드 {g.Seed} 골 {g.Tick}: GK 목표는 박스 안 또는 박스 쪽 (시작 {startOut:F1} m 밖 → 목표 {tgtOut:F1} m)");
            }
        }

        [Test]
        public void ConcedingRoles_Assigned()
        {
            foreach (var g in CelebrationLive.Goals())
            {
                int other = 1 - g.ScoringTeam;
                int near = 0, gk = 0;
                for (int s = other * Squad.SlotsPerTeam; s < (other + 1) * Squad.SlotsPerTeam; s++)
                {
                    if (g.Role(s) == CelebrationRole.ConcedingNear) near++;
                    if (Squad.IsKeeperSlot(s) && g.Assign[s].HasValue)
                    {
                        gk++;
                        Assert.That(g.Role(s) == CelebrationRole.ConcedingKeeper || g.Role(s) == CelebrationRole.OwnGoalPlayer, Is.True,
                            $"시드 {g.Seed} 골 {g.Tick}: 실점 GK 역할 {g.Role(s)}");
                    }
                }
                Assert.That(gk, Is.LessThanOrEqualTo(1), $"시드 {g.Seed} 골 {g.Tick}: 실점 GK");
                Assert.That(near, Is.InRange(C.ConcedingNearMin - 1, C.ConcedingNearMax), $"시드 {g.Seed} 골 {g.Tick}: 가까운 2~3명");
            }
        }

        /// <summary>
        /// FR-64: 세리머니 단계 동안 새 골·새 반칙이 생기지 않는다 (세리머니 움직임이 결과를 만들지 않음).
        /// 카드는 골 전 반칙(어드밴티지)의 징계가 데드볼에 나올 수 있어 세지 않는다.
        /// </summary>
        [Test]
        public void Stage_NoNewGoalOrFoul()
        {
            foreach (var g in CelebrationLive.Goals())
            {
                long end = g.Tick + (long)(g.Stage * 10f);
                var log = g.Sim.Log;
                for (int i = 0; i < log.Count; i++)
                {
                    var e = log[i];
                    if (e.Tick <= g.Tick || e.Tick > end) continue;
                    Assert.That(e.Kind == SimEventKind.Goal || e.Kind == SimEventKind.Foul, Is.False,
                        $"시드 {g.Seed} 골 {g.Tick}: 세리머니 중 {e.Kind}");
                }
            }
        }
    }
}
