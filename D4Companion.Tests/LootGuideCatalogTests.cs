using D4Companion.Services;

namespace D4Companion.Tests
{
    public class LootGuideCatalogTests
    {
        [TestCase(true)]
        [TestCase(false)]
        public void ChineseAndEnglishSearchFindTheSameBossDrop(bool chineseFirst)
        {
            var entries = LoadCatalog(chineseFirst);
            var chinese = LootGuideCatalog.Search(entries, "风暴利角之击", null).Single();
            var english = LootGuideCatalog.Search(entries, "strike of stormhorn", null).Single();

            Assert.Multiple(() =>
            {
                Assert.That(chinese.Id, Is.EqualTo(english.Id));
                Assert.That(chinese.Boss?.English, Is.EqualTo("Grigoire"));
                Assert.That(LootGuideCatalog.Search(entries, "格里戈利", null), Does.Contain(chinese));
            });
        }

        [Test]
        public void OlderDungeonAspectsHaveNoFixedBossSource()
        {
            var entries = LoadCatalog(true);
            var item = LootGuideCatalog.Search(entries, "优势大师的威能", null).Single();

            Assert.Multiple(() =>
            {
                Assert.That(item.IsAspect, Is.True);
                Assert.That(item.Boss, Is.Null);
            });
        }

        [Test]
        public void ChinesePatchNamesAndCommonNamesFindTheSameItems()
        {
            var entries = LoadCatalog(true);
            var official = LootGuideCatalog.Search(entries, "冰中野兽", null).ToArray();

            Assert.Multiple(() =>
            {
                Assert.That(official, Is.Not.Empty);
                Assert.That(official.Select(item => item.Boss?.Chinese), Is.All.EqualTo("冰中野兽"));
                Assert.That(LootGuideCatalog.Search(entries, "冰中巨兽", null), Is.EqualTo(official));
                Assert.That(LootGuideCatalog.Search(entries, "分裂能量威能", null).Single().DisplayName,
                    Is.EqualTo("分裂能量之威能"));
            });
        }

        [Test]
        public void SavedTargetsCanBeFilteredWithoutChangingTheCatalog()
        {
            var entries = LoadCatalog(true);
            var item = LootGuideCatalog.Search(entries, "流电石青", null).Single();
            var saved = new HashSet<string> { item.Id };

            Assert.Multiple(() =>
            {
                Assert.That(item.Boss?.English, Is.EqualTo("Duriel"));
                Assert.That(LootGuideCatalog.Search(entries, "", saved), Is.EqualTo(new[] { item }));
                Assert.That(LootGuideCatalog.Search(entries, "风暴利角之击", saved), Is.Empty);
            });
        }

        private static List<LootGuideEntry> LoadCatalog(bool chineseFirst) =>
            LootGuideCatalog.Load(Path.Combine(AppContext.BaseDirectory, "Data"), chineseFirst).ToList();
    }
}
