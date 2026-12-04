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
            // 대상 골: 환경 변수 CEL_DUMP="시드:틱" (없으면 20261142:21274), 덤프할 슬롯 CEL_DUMP_SLOT(역할 없어도, 기본 9)
            var sel = (System.Environment.GetEnvironmentVariable("CEL_DUMP") ?? "20261142:21274").Split(':');
            ulong seed = ulong.Parse(sel[0]); long tick = long.Parse(sel[1]);
            int extra = int.Parse(System.Environment.GetEnvironmentVariable("CEL_DUMP_SLOT") ?? "9");
            var sb = new StringBuilder();
            foreach (var g in CelebrationLive.Goals())
            {
                if (g.Seed != seed || g.Tick != tick) continue;
                sb.AppendLine($"goal team {g.ScoringTeam} intensity {g.Intensity} evX {g.Event.X * 105:F1} evY {g.Event.Y * 68:F1}");
                long endTick = g.Tick + (long)(g.Stage * RoadToPro.Core.Time.SimClock.TicksPerSecond) + 2;
                var log = g.Sim.Log;
                for (int i = 0; i < log.Count; i++)
                    if (log[i].Tick >= g.Tick - 5 && log[i].Tick <= endTick && log[i].Kind != RoadToPro.MatchEngine.Match.Events.SimEventKind.CelebrationAssign)
                        sb.AppendLine($"ev t {(log[i].Tick - g.Tick) / (float)RoadToPro.Core.Time.SimClock.TicksPerSecond:F2} {log[i].Kind} p{log[i].PlayerId} team {log[i].Team}");
                sb.AppendLine($"stage {g.Stage:F2}");
                for (int s = 0; s < Squad.Slots; s++)
                {
                    if (!g.Assign[s].HasValue && s != extra) continue;
                    if (!g.Assign[s].HasValue) { sb.Append($"s{s} none |"); for (float t = 0f; t <= 6.01f; t += 0.25f) sb.Append($" {t:F1}:{CelebrationLive.Goal.Pos(g.At(t), s)}"); sb.AppendLine(); continue; }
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
