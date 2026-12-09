using System.IO;
using NUnit.Framework;
using RoadToPro.Core.Tuning;

namespace RoadToPro.Tests.EditMode.MatchEngine
{
    /// <summary>
    /// specs/081 AC-03·12 (FR-11·12): 보정은 [대체] 계수만 바꾸고, 바꾼 계수는 출처 칸에 081 기록(이전 → 새·근거)이 있다. [설계] 값은 main과 같다.
    /// 084(2026-11-18): 출처에 "084:" 기록이 있는 계수는 081 비교에서 뺀다([설계] 개정 스펙 — `Tuning084_ChangedIds_HaveSource`).
    /// 087(2026-11-18): "087:" 기록이 있는 계수도 081·084 비교에서 뺀다(`Tuning087_ChangedIds_HaveSource`).
    /// 007(2026-11-18): "007:" 기록이 있는 계수도 081·084·087 비교에서 뺀다(`Tuning007_ChangedIds_HaveSource`).
    /// 기준 = `specs/081-match-feel-calibration/evidence/tuning-main.json` (main 60f53c7 `Data/tuning/*.json` 합본). 081에서 새로 만든 계수는 비교 대상이 아니다.
    /// </summary>
    public class TuningProvenanceTests
    {
        static string Root => Directory.GetCurrentDirectory();

        static TuningRegistry Baseline() =>
            TuningLoader.LoadDefinitionsFile(Path.Combine(Root, "specs", "081-match-feel-calibration", "evidence", "tuning-main.json"));

        /// <summary>
        /// 스펙이 승인해 없앤 계수 (사라져도 되는 목록). specs/059 FR-41: 004 감속 영역 `ball.net.damping` → 그물 면 접촉
        /// (`ball.net.restitution`·`ball.net.tangentKeep`, Q1 (a) 2026-11-11 사용자 결정).
        /// specs/094 FR-04: 070 되돌아가기 서브스텝 이동 `act.drib.reglueStep` → 소유 공 따라가기 상대 속력 `act.carry.relSpeed` (플랜 승인 2026-12-09).
        /// </summary>
        static readonly string[] RetiredIds = { "ball.net.damping", "act.drib.reglueStep" };

        /// <summary>기준에 있었지만 승인으로 없앤 계수 수 (지금 파일에 없을 때만 센다).</summary>
        static int Retired(TuningRegistry baseline)
        {
            var n = 0;
            foreach (var id in RetiredIds)
            {
                if (!baseline.TryGetIndex(id, out _)) continue;
                var stillThere = false;
                foreach (var f in Files())
                    foreach (var d in TuningLoader.LoadDefinitionsFile(f).Definitions)
                        if (d.Id == id) stillThere = true;
                if (!stillThere) n++;
            }
            return n;
        }

        static string[] Files() => Directory.GetFiles(Path.Combine(Root, "Data", "tuning"), "*.json");

        [Test]
        public void TuningProvenance_ChangedIdsAreStandIn_WithSource()
        {
            var main = Baseline();
            var changed = 0;
            var seen = 0;
            foreach (var f in Files())
                foreach (var d in TuningLoader.LoadDefinitionsFile(f).Definitions)
                {
                    if (!main.TryGetIndex(d.Id, out var i)) continue; // 081 신규 계수
                    seen++;
                    if (Revised084(d.Source) || Revised087(d.Source) || Revised007(d.Source) || Revised074(d.Source) || Revised095(d.Source)) continue; // 084·087·007·074·095 개정 — 각 스펙 테스트가 본다
                    var m = main.Definitions[i];
                    Assert.AreEqual(m.Tag, d.Tag, $"{d.Id}: 태그가 바뀌면 안 된다");
                    if (System.Math.Abs(m.Default - d.Default) <= 1e-6f) continue;
                    changed++;
                    Assert.AreEqual("[대체]", d.Tag, $"{d.Id}: [대체]만 보정할 수 있다 (FR-11) — main {m.Default} → {d.Default}");
                    StringAssert.Contains("081", d.Source, $"{d.Id}: 출처 칸에 081 보정 기록(이전 → 새·근거)이 있어야 한다 (FR-12)");
                }
            Assert.AreEqual(main.Count, seen + Retired(main), "main의 계수가 사라지지 않았다");
            TestContext.WriteLine($"main 대비 바뀐 계수 {changed}개");
        }

        /// <summary>specs/084 FR-06: 084가 개정한 계수는 출처 칸에 "084:" 기록(이전 → 새·근거)이 있다.</summary>
        static bool Revised084(string source) => source != null && source.Contains("084:");

        static TuningRegistry Baseline084() =>
            TuningLoader.LoadDefinitionsFile(Path.Combine(Root, "specs", "084-match-feel-calibration-2", "evidence", "tuning-before.json"));

        /// <summary>
        /// specs/084 FR-06 (플랜 해석 6): 084 시작 main 합본(`evidence/tuning-before.json`) 대비 바뀐 계수는 출처 칸에 "084:" 기록이 있고,
        /// 태그는 그대로([설계] 개정 허용)이며 값은 튜닝 min·max 안이다(경계 규칙: 밖이면 원 스펙 개정 제안). 계수가 사라지지 않는다.
        /// </summary>
        [Test]
        public void Tuning084_ChangedIds_HaveSource()
        {
            var before = Baseline084();
            var changed = 0;
            var seen = 0;
            foreach (var f in Files())
                foreach (var d in TuningLoader.LoadDefinitionsFile(f).Definitions)
                {
                    if (!before.TryGetIndex(d.Id, out var i)) continue;
                    seen++;
                    if (Revised087(d.Source) || Revised007(d.Source) || Revised074(d.Source) || Revised095(d.Source)) continue; // 087·007·074·095 개정 — 각 스펙 테스트가 본다
                    var b = before.Definitions[i];
                    Assert.AreEqual(b.Tag, d.Tag, $"{d.Id}: 태그가 바뀌면 안 된다");
                    if (System.Math.Abs(b.Default - d.Default) <= 1e-6f) continue;
                    changed++;
                    Assert.IsTrue(Revised084(d.Source), $"{d.Id}: 출처 칸에 '084:' 개정 기록이 있어야 한다 (FR-06) — {b.Default} → {d.Default}");
                    Assert.That(d.Default, Is.InRange(b.Min, b.Max), $"{d.Id}: 원 스펙 min·max 안이어야 한다");
                }
            Assert.AreEqual(before.Count, seen + Retired(before), "084 시작 계수가 사라지지 않았다");
            TestContext.WriteLine($"084 시작 대비 바뀐 계수 {changed}개");
        }

        /// <summary>specs/087 FR-08: 087이 개정한 계수는 출처 칸에 "087:" 기록(이전 → 새·근거)이 있다.</summary>
        static bool Revised087(string source) => source != null && source.Contains("087:");

        static TuningRegistry Baseline087() =>
            TuningLoader.LoadDefinitionsFile(Path.Combine(Root, "specs", "087-match-feel-calibration-3", "evidence", "tuning-before.json"));

        /// <summary>
        /// specs/087 FR-08 (플랜 해석 6): 087 시작 main 합본 대비 값 또는 범위(min·max)가 바뀐 계수는 출처 칸에 "087:" 기록이 있고, 태그는 그대로이며
        /// 값은 새 min·max 안이다. 범위를 넓힌 경우(FR-03 여유 상한 1.0 → 2.0 [제안])도 같은 기록을 요구한다. 계수가 사라지지 않는다. 087 신규 계수는 비교 대상이 아니다.
        /// </summary>
        [Test]
        public void Tuning087_ChangedIds_HaveSource()
        {
            var before = Baseline087();
            var changed = 0;
            var seen = 0;
            foreach (var f in Files())
                foreach (var d in TuningLoader.LoadDefinitionsFile(f).Definitions)
                {
                    if (!before.TryGetIndex(d.Id, out var i)) continue;
                    seen++;
                    var b = before.Definitions[i];
                    Assert.AreEqual(b.Tag, d.Tag, $"{d.Id}: 태그가 바뀌면 안 된다");
                    var same = System.Math.Abs(b.Default - d.Default) <= 1e-6f && System.Math.Abs(b.Min - d.Min) <= 1e-6f && System.Math.Abs(b.Max - d.Max) <= 1e-6f;
                    if (same) continue;
                    if (Revised007(d.Source) || Revised074(d.Source) || Revised095(d.Source)) continue; // 007·074·095 개정 — 각 스펙 테스트가 본다
                    changed++;
                    Assert.IsTrue(Revised087(d.Source), $"{d.Id}: 출처 칸에 '087:' 개정 기록이 있어야 한다 (FR-08) — {b.Default} [{b.Min}, {b.Max}] → {d.Default} [{d.Min}, {d.Max}]");
                    Assert.That(d.Default, Is.InRange(d.Min, d.Max), $"{d.Id}: min·max 안이어야 한다");
                }
            Assert.AreEqual(before.Count, seen + Retired(before), "087 시작 계수가 사라지지 않았다");
            TestContext.WriteLine($"087 시작 대비 바뀐 계수 {changed}개");
        }

        /// <summary>specs/007 FR-25: 007이 개정한 계수는 출처 칸에 "007:" 기록(이전 → 새·근거)이 있다.</summary>
        static bool Revised007(string source) => source != null && source.Contains("007:");
        /// <summary>specs/074: 074 개정(act.pen.power FR-02) — <see cref="Tuning074_PenaltyDistributionIds_HaveSource"/>가 본다.</summary>
        static bool Revised074(string source) => source != null && source.Contains("074:");

        /// <summary>specs/095 FR-09: 095가 개정한 계수는 출처 칸에 "095:" 기록(이전 → 새·근거)이 있다.</summary>
        static bool Revised095(string source) => source != null && source.Contains("095:");

        /// <summary>specs/095 FR-09 (AC-09): 유효 슈팅 여유 보정은 081 FR-21이 허용한 [대체] 슈팅·조준 계수만 바꾼다(`act.shot.powerBase`·`powerDistK`·`act.aim.*`), 값은 min·max 안.</summary>
        [Test]
        public void Tuning095_ChangedIds_StandInShotAim_WithSource()
        {
            var n = 0;
            foreach (var f in Files())
                foreach (var d in TuningLoader.LoadDefinitionsFile(f).Definitions)
                {
                    if (!Revised095(d.Source)) continue;
                    n++;
                    Assert.AreEqual("[대체]", d.Tag, $"{d.Id}: [대체]만 보정할 수 있다 (081 FR-11)");
                    Assert.IsTrue(d.Id == "act.shot.powerBase" || d.Id == "act.shot.powerDistK" || d.Id.StartsWith("act.aim."), $"{d.Id}: 095 FR-09 손잡이가 아니다");
                    StringAssert.Contains("→", d.Source, $"{d.Id}: 이전 → 새 값 기록");
                    Assert.That(d.Default, Is.InRange(d.Min, d.Max), $"{d.Id}: min·max 안이어야 한다");
                }
            Assert.Greater(n, 0, "095 개정 계수가 없다");
        }

        static TuningRegistry Baseline007() =>
            TuningLoader.LoadDefinitionsFile(Path.Combine(Root, "specs", "007-pitch-control-xt", "evidence", "tuning-before.json"));

        /// <summary>
        /// specs/007 FR-25 (087 방식): 007 시작 main 합본 대비 값 또는 범위가 바뀐 계수는 출처 칸에 "007:" 기록이 있고, 태그는 그대로이며 값은 min·max 안이다.
        /// 계수가 사라지지 않는다. 007 신규 계수(`pcm.*`)는 비교 대상이 아니다.
        /// </summary>
        [Test]
        public void Tuning007_ChangedIds_HaveSource()
        {
            var before = Baseline007();
            var changed = 0;
            var seen = 0;
            foreach (var f in Files())
                foreach (var d in TuningLoader.LoadDefinitionsFile(f).Definitions)
                {
                    if (!before.TryGetIndex(d.Id, out var i)) continue;
                    seen++;
                    var b = before.Definitions[i];
                    Assert.AreEqual(b.Tag, d.Tag, $"{d.Id}: 태그가 바뀌면 안 된다");
                    var same = System.Math.Abs(b.Default - d.Default) <= 1e-6f && System.Math.Abs(b.Min - d.Min) <= 1e-6f && System.Math.Abs(b.Max - d.Max) <= 1e-6f;
                    if (same || Revised074(d.Source) || Revised095(d.Source)) continue; // 074·095 개정은 각 스펙 테스트가 본다
                    changed++;
                    Assert.IsTrue(Revised007(d.Source), $"{d.Id}: 출처 칸에 '007:' 개정 기록이 있어야 한다 (FR-25) — {b.Default} [{b.Min}, {b.Max}] → {d.Default} [{d.Min}, {d.Max}]");
                    Assert.That(d.Default, Is.InRange(d.Min, d.Max), $"{d.Id}: min·max 안이어야 한다");
                }
            Assert.AreEqual(before.Count, seen + Retired(before), "007 시작 계수가 사라지지 않았다");
            TestContext.WriteLine($"007 시작 대비 바뀐 계수 {changed}개");
        }

        /// <summary>
        /// specs/012 (플랜 P1~P10): 012가 새로 만든 심판 계수(`ref.*`)는 출처 칸에 "012" 기록이 있고 값은 min·max 안이다.
        /// 012는 기존 계수를 바꾸지 않는다(경계 규칙 — 플랜 위험 1). 보정(T29)으로 바꾼 값은 "012:" 기록을 덧붙인다.
        /// </summary>
        [Test]
        public void Tuning012_RefereeIds_HaveSource()
        {
            var n = 0;
            foreach (var f in Files())
                foreach (var d in TuningLoader.LoadDefinitionsFile(f).Definitions)
                {
                    if (!d.Id.StartsWith("ref.")) continue;
                    n++;
                    StringAssert.Contains("012", d.Source, $"{d.Id}: 출처 칸에 012 기록이 있어야 한다");
                    Assert.That(d.Default, Is.InRange(d.Min, d.Max), $"{d.Id}: min·max 안이어야 한다");
                }
            TestContext.WriteLine($"012 심판 계수 {n}개");
        }

        /// <summary>
        /// specs/073 (플랜 데이터 표): 073이 새로 만든 GK 이탈 계수(`gk.sweep.*`·`gk.cross.*`·`gk.oneOnOne.*`)는 출처 칸에 "073" 기록이 있고
        /// 값은 min·max 안이다. 073은 기존 계수를 바꾸지 않는다(기존 테스트가 main 기준으로 본다).
        /// </summary>
        [Test]
        public void Tuning073_KeeperLeaveIds_HaveSource()
        {
            var n = 0;
            foreach (var f in Files())
                foreach (var d in TuningLoader.LoadDefinitionsFile(f).Definitions)
                {
                    if (!d.Id.StartsWith("gk.sweep.") && !d.Id.StartsWith("gk.cross.") && !d.Id.StartsWith("gk.oneOnOne.")) continue;
                    n++;
                    StringAssert.Contains("073", d.Source, $"{d.Id}: 출처 칸에 073 기록이 있어야 한다");
                    Assert.That(d.Default, Is.InRange(d.Min, d.Max), $"{d.Id}: min·max 안이어야 한다");
                }
            Assert.Greater(n, 0, "073 계수가 없다");
            TestContext.WriteLine($"073 GK 이탈 계수 {n}개");
        }

        [Test]
        public void Tuning074_PenaltyDistributionIds_HaveSource()
        {
            var n = 0;
            foreach (var f in Files())
                foreach (var d in TuningLoader.LoadDefinitionsFile(f).Definitions)
                {
                    if (!d.Id.StartsWith("gk.pk.") && !d.Id.StartsWith("gk.dist.") && !d.Id.StartsWith("gk.hold.") && d.Id != "act.pen.runUp" && d.Id != "act.pen.power") continue;
                    n++;
                    StringAssert.Contains("074", d.Source, $"{d.Id}: 출처 칸에 074 기록이 있어야 한다");
                    Assert.That(d.Default, Is.InRange(d.Min, d.Max), $"{d.Id}: min·max 안이어야 한다");
                }
            Assert.AreEqual(43, n, "074 계수 수 (gk.pk 10 · gk.dist 25 · gk.hold 6 · act.pen.runUp · act.pen.power)");
            TestContext.WriteLine($"074 계수 {n}개");
        }

        [Test]
        public void ShotAimDesignCoefficients_Unchanged()
        {
            // 071 FR-14 σ_aim·act.cross.*·act.takeon.*·act.aerial.* 등 [설계] 값 전부 = main (AC-12, FR-21)
            var main = Baseline();
            var n = 0;
            foreach (var f in Files())
                foreach (var d in TuningLoader.LoadDefinitionsFile(f).Definitions)
                {
                    if (!main.TryGetIndex(d.Id, out var i) || main.Definitions[i].Tag != "[설계]" || Revised084(d.Source) || Revised087(d.Source) || Revised074(d.Source)) continue;
                    n++;
                    Assert.AreEqual(main.Definitions[i].Default, d.Default, 1e-6f, $"{d.Id}: [설계] 값은 바꾸지 않는다");
                }
            Assert.Greater(n, 0);
        }
    }
}
