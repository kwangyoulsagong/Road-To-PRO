using System.Text;
using NUnit.Framework;
using RoadToPro.MatchEngine.Match;
using RoadToPro.MatchEngine.Match.Celebration;
using RoadToPro.MatchEngine.Match.Events;
using RoadToPro.Tests.EditMode.Presentation.Highlight;

namespace RoadToPro.Tests.EditMode.MatchEngine.Celebration
{
    /// <summary>진단: E2E 고정 경기(058 시드 20261109) 골들의 세리머니 계획 (명시 실행).</summary>
    public sealed class CelebrationFixtureDumpTests
    {
        /// <summary>고정 시드 묶음: 시드별 포옹 합류 2명 이상인 골 수.</summary>
        [Test, Explicit("진단")]
        public void HugGoalsPerSeed()
        {
            var sb = new StringBuilder();
            var seeds = RoadToPro.Tests.EditMode.Presentation.Highlight.LiveContactAuditTests.FixedSeeds();
            LiveContactAudit.Prewarm(seeds);
            foreach (var seed in seeds)
            {
                var log = LiveContactAudit.Played90(seed).Log;
                int goals = 0, hugGoals = 0, hugs = 0;
                long tick = -1;
                for (int i = 0; i < log.Count; i++)
                {
                    var e = log[i];
                    if (e.Kind == SimEventKind.Goal) { if (hugs >= 2) hugGoals++; goals++; hugs = 0; tick = e.Tick; }
                    if (e.Kind == SimEventKind.CelebrationAssign && (CelebrationRole)(e.A & 0xFF) == CelebrationRole.Joiner && (e.A >> 8) == 1) hugs++;
                }
                if (hugs >= 2) hugGoals++;
                sb.AppendLine($"{seed} goals {goals} hug2+ {hugGoals}");
            }
            System.IO.File.WriteAllText(".farm/060-hug-seeds.txt", sb.ToString());
        }

        [Test, Explicit("진단")]
        public void Dump()
        {
            var sim = LiveContactAudit.Played90(20261109UL);
            var sb = new StringBuilder();
            var log = sim.Log;
            for (int i = 0; i < log.Count; i++)
            {
                var e = log[i];
                if (e.Kind == SimEventKind.Goal) sb.AppendLine($"GOAL t{e.Tick} team {e.Team} p{e.PlayerId} own {e.A} score?");
                if (e.Kind == SimEventKind.CelebrationAssign)
                    sb.AppendLine($"  p{e.PlayerId} {(CelebrationRole)(e.A & 0xFF)} code {e.A >> 8} int {(CelebrationIntensity)(e.B & 0xF)} dest {(CelebrationDestination)((e.B >> 4) & 0xF)} ord {((e.B >> 8) & 0xFF) - 1} apex {e.F0:F2} arr {e.F1:F2} other {e.OtherId}");
            }
            System.IO.File.WriteAllText(".farm/060-fixture-dump.txt", sb.ToString());
        }
    }
}
