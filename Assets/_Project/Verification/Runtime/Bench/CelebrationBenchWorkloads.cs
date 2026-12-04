using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using RoadToPro.Core.Math;
using RoadToPro.Core.Random;
using RoadToPro.MatchEngine.Match;
using RoadToPro.MatchEngine.Match.Celebration;

namespace RoadToPro.Verification.Bench
{
    /// <summary>
    /// specs/060 AC-14 골당 세리머니 선택·경로 계산 (T24a). 시계 API는 코어 밖에만.
    /// 상황 64개(고정 시드 무작위 배치 · 득점 팀·골문·상황 입력 교대)를 돌려 계획 1회 시간의 p95(10건 묶음 200개) · 골당 할당.
    /// </summary>
    public sealed class CelebrationBenchWorkloads
    {
        const int Batch = 10, Batches = 200, States = 64;
        readonly CelebrationPlanner _planner;
        readonly CelebrationWorld[] _w = new CelebrationWorld[States];
        readonly GoalFacts[] _f = new GoalFacts[States];
        readonly CelebrationPlan _plan = new CelebrationPlan();
        readonly SeedRng _rng = new SeedRng(1UL);
        readonly long[] _samples = new long[Batches];
        float _sink;

        public CelebrationBenchWorkloads(string dataDir)
        {
            _planner = new CelebrationPlanner(CelebrationCatalog.LoadFile(Path.Combine(dataDir, "celebration", "060-celebrations.json")));
            var rng = new SeedRng(6014UL);
            for (int i = 0; i < States; i++)
            {
                var w = new CelebrationWorld();
                w.Reset();
                int team = i & 1;
                float goalX = team == 0 ? w.Length : 0f;
                float dir = team == 0 ? 1f : -1f;
                for (int s = 0; s < Squad.Slots; s++)
                {
                    // 득점 팀은 상대 진영, 실점 팀은 자기 진영 쪽에 몰린 골 순간 배치
                    float depth = rng.Range(2f, 45f);
                    w.Pos[s] = new Vec2(goalX - dir * depth, rng.Range(4f, 64f));
                    w.Vel[s] = new Vec2(rng.Range(-6f, 6f), rng.Range(-4f, 4f));
                    w.Active[s] = true;
                    w.Leadership[s] = rng.Range(20f, 90f);
                }
                int t0 = team * Squad.SlotsPerTeam;
                w.ScoringTeam = team;
                w.ScorerSlot = t0 + 9;
                w.Pos[w.ScorerSlot] = new Vec2(goalX - dir * rng.Range(6f, 18f), rng.Range(24f, 44f));
                w.AssistSlot = (i % 3) == 0 ? -1 : t0 + 8;
                w.LastAttackSlot = w.ScorerSlot;
                w.Ball = new Vec2(goalX + dir * 0.5f, rng.Range(31f, 37f));
                w.GoalX = goalX;
                w.CaptainSlot[1 - team] = (1 - team) * Squad.SlotsPerTeam + 6;
                _w[i] = w;
                int scoring = 1 + (i % 4), conceding = i % 3;
                _f[i] = new GoalFacts { ScoringAfter = scoring, ConcedingAfter = conceding, Minute = 10 + (i * 7) % 85, HasAssist = w.AssistSlot >= 0, Away = team == 1, FormerClub = i % 16 == 5 };
            }
        }

        void PlanOne(int i)
        {
            int s = i % States;
            _rng.Reseed(RngStreams.DeriveSeed(20261204UL, RngStreamId.Celebration, (ulong)i));
            _planner.Plan(_w[s], _f[s], CelebrationPersona.None, null, -1, i + 1, _rng, _plan);
            _sink += _plan.Slots[_w[s].ScorerSlot].Apex;
        }

        static double Us(long ticks, double div) => ticks * 1e6 / Stopwatch.Frequency / div;

        public double PlanP95Us()
        {
            for (int i = 0; i < Batch * 20; i++) PlanOne(i); // 워밍업
            var sw = new Stopwatch();
            for (int b = 0; b < Batches; b++)
            {
                sw.Restart();
                for (int i = 0; i < Batch; i++) PlanOne(b * Batch + i);
                _samples[b] = sw.ElapsedTicks;
            }
            Array.Sort(_samples);
            return Us(_samples[(int)Math.Ceiling(Batches * 0.95) - 1], Batch);
        }

        public long GcBytesPerGoal()
        {
            for (int i = 0; i < 100; i++) PlanOne(i);
            const int n = 1000;
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < n; i++) PlanOne(i);
            return (GC.GetAllocatedBytesForCurrentThread() - before) / n;
        }

        public Dictionary<string, double> RunAll()
        {
            var m = new Dictionary<string, double>
            {
                ["celebration_plan_us"] = PlanP95Us(),
                ["celebration_plan_gc_bytes"] = GcBytesPerGoal(),
            };
            if (_sink == float.MinValue) m["sink"] = 0; // 최적화로 계산이 지워지지 않게
            // 진단: 상황마다 계획이 실제로 역할을 배정했는가 (상황 64개 평균 역할 수 — 0이면 측정이 빈 계획)
            int roles = 0;
            for (int i = 0; i < States; i++)
            {
                PlanOne(i);
                for (int s = 0; s < Squad.Slots; s++) if (_plan.Slots[s].Role != CelebrationRole.None) roles++;
            }
            m["celebration_plan_roles_avg"] = roles / (double)States;
            return m;
        }
    }
}
