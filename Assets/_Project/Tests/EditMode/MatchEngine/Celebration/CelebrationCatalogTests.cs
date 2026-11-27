using System.IO;
using NUnit.Framework;
using RoadToPro.MatchEngine.Match.Celebration;

namespace RoadToPro.Tests.EditMode.MatchEngine.Celebration
{
    /// <summary>specs/060 AC-09 데이터 부분: 레퍼토리 로드·검토 표시·금지 동작·중복·가중치 합.</summary>
    public sealed class CelebrationCatalogTests
    {
        public static string DataPath => Path.Combine(Directory.GetCurrentDirectory(), "Data", "celebration", "060-celebrations.json");
        static string Raw() => File.ReadAllText(DataPath);

        static CelebrationCatalog _default;
        public static CelebrationCatalog Default() => _default ??= CelebrationCatalog.LoadFile(DataPath);

        [Test]
        public void Default_Loads()
        {
            var c = Default();
            Assert.That(c.Actions.Count, Is.EqualTo(12), "FR-12 최소 목록 12종");
            Assert.That(c.StageBase, Is.EqualTo(7f));
            Assert.That(c.RunCap, Is.EqualTo(25f));
            Assert.That(c.RepeatFactor, Is.EqualTo(0.3f).Within(1e-6));
            Assert.That(c.Hash, Is.EqualTo(CelebrationCatalog.Parse(Raw()).Hash), "같은 입력 → 같은 해시");
        }

        [Test]
        public void MissingReviewedGeneric_Fails()
        {
            var json = Raw().Replace("\"id\": \"finger_sky\", \"intensities\": [\"normal\"], \"clip\": \"cel_finger_sky\", \"personal\": true, \"reviewedGeneric\": true",
                                     "\"id\": \"finger_sky\", \"intensities\": [\"normal\"], \"clip\": \"cel_finger_sky\", \"personal\": true");
            Assert.That(json, Is.Not.EqualTo(Raw()));
            Assert.Throws<CelebrationDataException>(() => CelebrationCatalog.Parse(json));
        }

        [Test]
        public void ShirtOff_NotPresent_Fails()
        {
            var c = Default();
            Assert.That(c.IndexOf("shirt_off"), Is.LessThan(0), "FR-71: 셔츠 벗기는 레퍼토리에 없다");
            var json = Raw().Replace("{ \"id\": \"humble\",", "{ \"id\": \"shirt_off\", \"intensities\": [\"explosive\"], \"clip\": \"cel_x\", \"reviewedGeneric\": true },\n    { \"id\": \"humble\",");
            Assert.That(json, Is.Not.EqualTo(Raw()));
            Assert.Throws<CelebrationDataException>(() => CelebrationCatalog.Parse(json));
        }

        [Test]
        public void DuplicateId_Fails()
        {
            var json = Raw().Replace("\"id\": \"jump_fist\"", "\"id\": \"airplane\"");
            Assert.Throws<CelebrationDataException>(() => CelebrationCatalog.Parse(json));
        }

        [Test]
        public void ZeroWeightSum_Fails()
        {
            var json = Raw().Replace("\"humble\": { \"corner\": 0.0, \"stand\": 0.0, \"bench\": 0.0, \"assister\": 0.0, \"spot\": 1.0 }",
                                     "\"humble\": { \"corner\": 0.0, \"stand\": 0.0, \"bench\": 0.0, \"assister\": 0.0, \"spot\": 0.0 }");
            Assert.That(json, Is.Not.EqualTo(Raw()));
            Assert.Throws<CelebrationDataException>(() => CelebrationCatalog.Parse(json));
        }

        /// <summary>클립 이름이 비면 로드 실패. 클립이 실제로 있는지는 3D 매핑 쪽(T15 AnimationMapTests)이 검사한다.</summary>
        [Test]
        public void MissingClip_Fails()
        {
            var json = Raw().Replace("\"clip\": \"cel_humble\"", "\"clip\": \"\"");
            Assert.Throws<CelebrationDataException>(() => CelebrationCatalog.Parse(json));
        }

        [Test]
        public void PersonalOnRestrained_Fails()
        {
            var json = Raw().Replace("\"clip\": \"cel_small_fist\", \"reviewedGeneric\": true", "\"clip\": \"cel_small_fist\", \"personal\": true, \"reviewedGeneric\": true");
            Assert.Throws<CelebrationDataException>(() => CelebrationCatalog.Parse(json));
        }

        [TestCase("knee_slide", CelebrationIntensity.Explosive)]
        [TestCase("airplane", CelebrationIntensity.Explosive)]
        [TestCase("jump_fist", CelebrationIntensity.Explosive)]
        [TestCase("roar_fist", CelebrationIntensity.Normal)]
        [TestCase("roar_fist", CelebrationIntensity.Explosive)]
        [TestCase("arms_wide", CelebrationIntensity.Normal)]
        [TestCase("finger_sky", CelebrationIntensity.Normal)]
        [TestCase("chest_beat", CelebrationIntensity.Normal)]
        [TestCase("point_teammate", CelebrationIntensity.Normal)]
        [TestCase("small_fist", CelebrationIntensity.Restrained)]
        [TestCase("high_five", CelebrationIntensity.Restrained)]
        [TestCase("clap_return", CelebrationIntensity.Restrained)]
        [TestCase("humble", CelebrationIntensity.Humble)]
        public void IntensityTable_MatchesFR12(string id, CelebrationIntensity intensity)
        {
            var c = Default();
            int i = c.IndexOf(id);
            Assert.That(i, Is.GreaterThanOrEqualTo(0), id);
            Assert.That(c.Actions[i].Has(intensity), Is.True, id + " ∈ " + intensity);
        }

        [Test]
        public void Slide_And_AssistFlags()
        {
            var c = Default();
            var slide = c.Actions[c.IndexOf("knee_slide")];
            Assert.That(slide.IsSlide && slide.SlideMin == 2f && slide.SlideMax == 4f, Is.True, "FR-12 슬라이드 2~4 m");
            Assert.That(c.Actions[c.IndexOf("point_teammate")].NeedsAssist, Is.True, "FR-22");
            Assert.That(c.Actions[c.IndexOf("airplane")].Running, Is.True, "FR-83");
        }
    }
}
