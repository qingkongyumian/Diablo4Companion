using D4Companion.Entities;
using D4Companion.Helpers;
using D4Companion.Services;
using System.Text.Json;

namespace D4Companion.Tests
{
    public class BuildsHubTests
    {
        [TestCase("https://www.d2core.com/d4/planner?bd=1a2B&lang=zhCN", CommunityBuildSource.D2Core, "1a2B")]
        [TestCase("https://d4builds.gg/builds/660881f7-cb6a-4162-be62-29f0afeb37bf/?var=0", CommunityBuildSource.D4Builds, "660881f7-cb6a-4162-be62-29f0afeb37bf")]
        [TestCase("https://infinitybuilds.gg/en/builds/pestilent-swarmskuna-spiritborn-vAB2c3aMt2", CommunityBuildSource.InfinityBuilds, "https://infinitybuilds.gg/en/builds/pestilent-swarmskuna-spiritborn-vAB2c3aMt2")]
        [TestCase("https://maxroll.gg/d4/planner/t3jx0916#2", CommunityBuildSource.Maxroll, "t3jx0916")]
        [TestCase("https://mobalytics.gg/diablo-4/builds/sorcerer/lightning-spear?q=1", CommunityBuildSource.Mobalytics, "https://mobalytics.gg/diablo-4/builds/sorcerer/lightning-spear")]
        public void DetectsAllFiveCommunityBuildSitesFromUrls(string url, CommunityBuildSource expectedSource, string expectedTarget)
        {
            var detected = CommunityBuildUrlParser.TryDetect(url);

            Assert.Multiple(() =>
            {
                Assert.That(detected, Is.Not.Null);
                Assert.That(detected!.Source, Is.EqualTo(expectedSource));
                Assert.That(detected.ImportTarget, Is.EqualTo(expectedTarget));
            });
        }

        [TestCase("https://www.d2core.com/d4/builds")]
        [TestCase("https://d4builds.gg/")]
        [TestCase("https://maxroll.gg/d4/build-guides")]
        [TestCase("https://mobalytics.gg/diablo-4/builds")]
        [TestCase("https://infinitybuilds.gg/en/builds")]
        public void DoesNotTriggerImportOnSiteHomepages(string url)
        {
            Assert.That(CommunityBuildUrlParser.TryDetect(url), Is.Null);
        }

        [Test]
        public void CuratedBuildsCoverAllEightClassesWithValidZhCnItemIds()
        {
            string dataDir = Path.Combine(AppContext.BaseDirectory, "Data");
            var builds = CuratedBuildsCatalog.Load(dataDir);

            using var uStream = File.OpenRead(Path.Combine(dataDir, "Uniques.zhCN.json"));
            var uniques = JsonSerializer.Deserialize<List<UniqueInfo>>(uStream)!
                .Select(u => u.IdName)
                .ToHashSet(StringComparer.Ordinal);

            using var aStream = File.OpenRead(Path.Combine(dataDir, "Aspects.zhCN.json"));
            var aspects = JsonSerializer.Deserialize<List<AspectInfo>>(aStream)!
                .Select(a => a.IdName)
                .ToHashSet(StringComparer.Ordinal);

            var expectedClasses = new[] { "sorc", "barb", "druid", "necro", "rogue", "spiritborn", "paladin", "warlock" };
            var coveredClasses = builds.Select(b => b.ClassId).ToHashSet(StringComparer.OrdinalIgnoreCase);

            Assert.Multiple(() =>
            {
                Assert.That(builds.Count, Is.GreaterThanOrEqualTo(8));
                foreach (string cls in expectedClasses)
                {
                    Assert.That(coveredClasses, Does.Contain(cls), $"Missing curated build for class: {cls}");
                }

                foreach (var build in builds)
                {
                    Assert.That(build.CoreUniques, Is.Not.Empty, $"Build {build.Id} has no core uniques");
                    foreach (string uniqueId in build.CoreUniques)
                    {
                        Assert.That(uniques, Does.Contain(uniqueId), $"Unknown unique ID '{uniqueId}' in build '{build.Id}'");
                    }

                    Assert.That(build.CoreAspects, Is.Not.Empty, $"Build {build.Id} has no core aspects");
                    foreach (var aspect in build.CoreAspects)
                    {
                        Assert.That(aspects, Does.Contain(aspect.Id), $"Unknown aspect ID '{aspect.Id}' in build '{build.Id}'");
                    }
                }
            });
        }
    }
}
