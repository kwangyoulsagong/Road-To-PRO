using System.Text;
using NUnit.Framework;
using RoadToPro.Presentation.Players.Logic;

namespace RoadToPro.Tests.EditMode.Presentation.Players
{
    /// <summary>진단: 실경기 세리머니 장면 한 선수의 포즈 구성 (명시 실행).</summary>
    public sealed class CelebrationPoseDumpTests
    {
        [Test, Explicit("진단")]
        public void Dump()
        {
            var sb = new StringBuilder();
            foreach (var s in CelebrationMotionTests.Scenes())
            {
                if (s.Goal.Seed != 20261247UL || s.Goal.Tick != 15224) continue;
                foreach (int e in new[] { 14, 0 })
                    for (float dt = 0.6f; dt <= 7.3f; dt += 0.05f)
                    {
                        float t = s.Goal.T0 + dt;
                        var p = default(PoseSample);
                        s.Plan.Evaluate(e, t, ref p);
                        sb.Append($"e{e} +{dt:F2} root ({p.Root.X:F3},{p.Root.Z:F3}) yaw {p.Yaw:F3} |");
                        for (int i = 0; i < p.Count; i++) sb.Append($" {AnimTestKit.Lib.Get(p.Clip(i)).Id}@{p.Time(i):F2}x{p.Weight(i):F2}");
                        sb.AppendLine();
                    }
            }
            System.IO.File.WriteAllText(".farm/060-pose-dump.txt", sb.ToString());
        }
    }
}
