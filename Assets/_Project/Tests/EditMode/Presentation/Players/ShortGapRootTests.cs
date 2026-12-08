using NUnit.Framework;
using RoadToPro.Core.Math;
using RoadToPro.Presentation.Players.Logic;

namespace RoadToPro.Tests.EditMode.Presentation.Players
{
    /// <summary>specs/092 FR-12 · AC-08 (개정 2): 다른 선수 짧은 간격 연속 접촉의 보정 재배분 규칙.</summary>
    public class ShortGapRootTests
    {
        /// <summary>10 ms에 반대 방향 15 cm 보정 두 개(차 30 cm)는 15 m/s 키 속력에서 FR-01 여유를 넘는다. 2 cm 차는 넘지 않는다.</summary>
        [Test]
        public void Exceeds_OppositePulls10ms_True_SmallDiff_False()
        {
            Assert.IsTrue(ShortGap.Exceeds(new Vec3(0.3f, 0, 0), 0.01f, 15f));
            Assert.IsFalse(ShortGap.Exceeds(new Vec3(0.02f, 0, 0), 0.01f, 15f));
            Assert.IsFalse(ShortGap.Exceeds(new Vec3(0.3f, 0, 0), 0.5f, 15f), "간격이 길면 여유 안");
        }

        /// <summary>루트 보정 전체 25 cm까지는 루트가 다 맡고(화면 공 수평 보정 0), 넘는 몫만 화면 공 쪽(부호 반대).</summary>
        [Test]
        public void Split_RootUpTo25cm_RestToBall()
        {
            var (root, pull) = ShortGap.Split(new Vec3(0.2f, 0, 0));
            Assert.AreEqual(0.2f, root.X, 1e-5f);
            Assert.AreEqual(0f, pull.Length(), 1e-5f);
            (root, pull) = ShortGap.Split(new Vec3(0.4f, 0.3f, 0f));   // 높이 성분은 옮기지 않는다
            Assert.AreEqual(ShortGap.RootMax, root.Length(), 1e-5f);
            Assert.AreEqual(0f, root.Y, 1e-6f);
            Assert.AreEqual(-0.15f, pull.X, 1e-5f);
        }
    }
}
