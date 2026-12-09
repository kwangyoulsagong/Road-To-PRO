using System.Collections.Generic;
using NUnit.Framework;
using RoadToPro.Core.Pitch;
using RoadToPro.MatchEngine.Match.Events;
using RoadToPro.Presentation.Highlight.Logic;
using RoadToPro.Presentation.Highlight.Selection;
using RoadToPro.Verification.Samples.Highlight;

namespace RoadToPro.Tests.EditMode.Presentation.Highlight
{
    /// <summary>
    /// specs/094 T09 (AC-09): E2E 장면 시드 찾기 — 플레이어 실경기 하이라이트(<see cref="LiveContactAudit.Played90"/>, 장면 선택은 플레이어와 같음)에서
    /// ① 높은 공(가슴·허벅지·머리) 받기의 첫 터치 이격(FR-11 — 공이 떠서 떨어짐) ② GK 머리 높이 손 받기(≥ 1.6 m, FR-12 ③ gk_lunge_high)
    /// ③ 오픈 플레이 슈팅(운반 공에서 킥)이 같은 경기의 본 장면(리플레이 제외)에 다 있는 첫 시드. EditMode 경기는 플레이어 빌드 경기와 흐름이 달라(2026-12-09: 20261257이 플레이어에선 장면 없음) 참고용이고, E2E 시드는 플레이어 빌드 `tool-feel-search`의 094 줄로 고른다.
    /// </summary>
    public class BallContinuitySceneSearchTests
    {
        static bool IsHighLooseTouch(in SimEvent e) => FeelSceneCoverage.IsHighLooseTouch(e);
        static bool IsKeeperHeadHighReceive(in SimEvent e) => FeelSceneCoverage.IsKeeperHeadHighReceive(e);
        static bool IsOpenPlayShot(in SimEvent e) => FeelSceneCoverage.IsOpenPlayShot(e);

        [Test, Explicit("094 E2E 시드 찾기")]
        public void Search094Seeds()
        {
            var seeds = new List<ulong>();
            for (ulong s = 20261100UL; s < 20261260UL; s++) seeds.Add(s);
            LiveContactAudit.Prewarm(seeds);
            var hl = RoadToPro.Core.Tuning.TuningBundle.Defaults(RoadToPro.Core.Tuning.TuningLoader.LoadDefinitionsFile(System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), "Data", "tuning", "highlight.json")));
            var table = SceneScoreTable.From(hl);
            foreach (var seed in seeds)
            {
                var sim = LiveContactAudit.Played90(seed);
                var log = sim.Result.EventLog;
                var list = LiveSceneSelector.Select(log, sim.Result.EndTick, PitchSpec.Default, LiveMatchFixture.MyPlayerId, table); // 플레이어(HighlightScreen.Play)와 같은 점수표 — 기본 점수표면 장면이 다르다(첫 farm shot 실패)
                double a = -1, b = -1, c = -1;
                foreach (var e in log)
                {
                    var t = e.Tick * 0.1d + System.Math.Max((int)e.Substep, 0) * 0.01d;
                    bool inScene = false;
                    foreach (var sc in list.Scenes) if (!sc.IsReplay && t >= sc.Start && t <= sc.End) inScene = true;
                    if (!inScene) continue;
                    if (a < 0 && IsHighLooseTouch(e)) a = t;
                    if (b < 0 && IsKeeperHeadHighReceive(e)) b = t;
                    if (c < 0 && IsOpenPlayShot(e)) c = t;
                }
                if (a >= 0 || b >= 0) TestContext.WriteLine($"시드 {seed}: 높은 첫 터치 이격 {a:0.00} · GK 머리 높이 받기 {b:0.00} · 슈팅 {c:0.00}");
                if (a >= 0 && b >= 0 && c >= 0) { TestContext.WriteLine($"→ 첫 시드 {seed}"); return; }
            }
            Assert.Fail("세 장면이 다 있는 시드 없음 (위 목록에서 고른다)");
        }
    }
}
