using System.Text;
using NUnit.Framework;
using RoadToPro.MatchEngine.Match;
using RoadToPro.MatchEngine.Match.Celebration;
using RoadToPro.Tests.EditMode.Presentation.Highlight;

namespace RoadToPro.Tests.EditMode.MatchEngine.Celebration
{
    /// <summary>진단: 실경기 골 하나의 계획·위치 덤프 (명시 실행).</summary>
    public sealed class CelebrationDumpTests
    {
        [Test, Explicit("진단")]
        public void Dump()
        {
            var sb = new StringBuilder();
            foreach (var g in CelebrationLive.Goals())
            {
                if (g.Seed != 20261142UL || g.Tick != 21274) continue;
                sb.AppendLine($"goal team {g.ScoringTeam} intensity {g.Intensity} evX {g.Event.X * 105:F1} evY {g.Event.Y * 68:F1}");
                for (int s = 0; s < Squad.Slots; s++)
                {
                    if (!g.Assign[s].HasValue && s != 9) continue;
                    if (!g.Assign[s].HasValue) { sb.Append($"s{s} none |"); for (float t = 0f; t <= 4.01f; t += 0.2f) sb.Append($" {t:F1}:{CelebrationLive.Goal.Pos(g.At(t), s)}"); sb.AppendLine(); continue; }
                    var a = g.Assign[s].Value;
                    sb.Append($"s{s} id{a.PlayerId} {g.Role(s)} code {g.Code(s)} ord {g.Order(s)} apex {g.Apex(s):F2} arr {g.Arrive(s):F2} tgt {g.Target(s)} |");
                    for (float t = 0.5f; t <= 6.01f; t += 0.25f)
                        sb.Append($" {t:F1}:{CelebrationLive.Goal.Pos(g.At(t), s)}");
                    sb.AppendLine();
                }
            }
            System.IO.File.WriteAllText(".farm/060-dump.txt", sb.ToString());
        }
    }
}
