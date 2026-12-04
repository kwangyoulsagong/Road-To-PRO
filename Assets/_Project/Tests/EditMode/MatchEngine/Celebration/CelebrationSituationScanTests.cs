using System.Text;
using NUnit.Framework;
using RoadToPro.Core.Time;
using RoadToPro.MatchEngine.Match;
using RoadToPro.MatchEngine.Match.Celebration;
using RoadToPro.MatchEngine.Match.Events;
using RoadToPro.Tests.EditMode.Presentation.Highlight;

namespace RoadToPro.Tests.EditMode.MatchEngine.Celebration
{
    /// <summary>
    /// 진단 (specs/060 T23): 실경기 픽스처 시드들의 골을 상황별로 나열한다 — `e2e/060-situations` 장면(AC-13)의 시드·골 고르기용.
    /// 출력 `.farm/060-situations-scan.txt`: 시드·틱·분·팀·골 전후 점수·자책·득점자 id·강도·포옹 합류 수. 명시 실행.
    /// </summary>
    public sealed class CelebrationSituationScanTests
    {
        [Test, Explicit("진단")]
        public void Scan()
        {
            var fixedSeeds = LiveContactAuditTests.FixedSeeds();
            var seeds = new ulong[fixedSeeds.Length + 30];
            fixedSeeds.CopyTo(seeds, 0);
            for (int i = 0; i < 30; i++) seeds[fixedSeeds.Length + i] = 20261300UL + (ulong)i;
            // CEL_SCAN_SEEDS="a,b": 그 시드만 병렬 없이 새로 돌린다 (플레이어 경기와 대조용)
            var only = System.Environment.GetEnvironmentVariable("CEL_SCAN_SEEDS");
            bool fresh = !string.IsNullOrEmpty(only);
            if (fresh) seeds = System.Array.ConvertAll(only.Split(','), ulong.Parse);
            else LiveContactAudit.Prewarm(seeds);
            var sb = new StringBuilder();
            sb.AppendLine("seed tick min team before after own scorer intensity hugs var");
            foreach (var seed in seeds)
            {
                MatchSim sim;
                if (fresh) { sim = LiveContactAudit.NewSim(seed); sim.RunToEnd(); }
                else sim = LiveContactAudit.Played90(seed);
                var log = sim.Log;
                int[] goals = new int[2];
                for (int i = 0; i < log.Count; i++)
                {
                    if (log[i].Kind != SimEventKind.Goal) continue;
                    long tick = log[i].Tick;
                    int team = log[i].Team;
                    bool overturned = false, own = false;
                    int intensity = -1, hugs = 0;
                    for (int j = i + 1; j < log.Count && log[j].Tick <= tick + 8 * SimClock.TicksPerSecond; j++)
                    {
                        if (log[j].Kind == SimEventKind.VarOverturn) overturned = true;
                        if (log[j].Kind != SimEventKind.CelebrationAssign || log[j].Tick != tick) continue;
                        var role = (CelebrationRole)(log[j].A & 0xFF);
                        int code = (log[j].A >> 8) & 0xFFFF;
                        if (role == CelebrationRole.OwnGoalPlayer) own = true;
                        if (role == CelebrationRole.Joiner && code == 1) hugs++;
                        if (intensity < 0) intensity = log[j].B & 0xF;
                    }
                    string before = $"{goals[team]}-{goals[1 - team]}";
                    if (!overturned) goals[team]++;
                    string after = $"{goals[team]}-{goals[1 - team]}";
                    sb.AppendLine($"{seed} {tick} {tick / SimClock.TicksPerMinute} {team} {before} {after} {(own ? 1 : 0)} {log[i].PlayerId} {intensity} {hugs} {(overturned ? 1 : 0)}");
                }
            }
            System.IO.File.WriteAllText(".farm/060-situations-scan.txt", sb.ToString());
        }
    }
}
