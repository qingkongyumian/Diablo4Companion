using D4Companion.Constants;
using D4Companion.Entities;
using D4Companion.Interfaces;
using D4Companion.Services;
using Microsoft.Extensions.Logging.Abstractions;
using System.Text.Json;
using System.Windows.Media;

namespace D4Companion.Tests
{
    public class Phase4FeaturesTests
    {
        [Test]
        public void EvaluatesMultiBuildHitSummariesAndProtectsMatchingGearFromJunkFlag()
        {
            var tooltip = new ItemTooltipDescriptor
            {
                ItemType = ItemTypeConstants.Gloves,
                ItemAffixLocations =
                [
                    new ItemAffixLocationDescriptor(),
                    new ItemAffixLocationDescriptor(),
                    new ItemAffixLocationDescriptor()
                ],
                ItemAffixesBuildList =
                [
                    [
                        Tuple.Create(0, new ItemAffix { Id = "A1", Color = Colors.Green }),
                        Tuple.Create(1, new ItemAffix { Id = "A2", Color = Colors.Green }),
                        Tuple.Create(2, new ItemAffix { Id = "A3", Color = Colors.Green })
                    ],
                    [
                        Tuple.Create(0, new ItemAffix { Id = "A1", Color = Colors.Gold }),
                        Tuple.Create(1, new ItemAffix { Id = "A2", Color = Colors.Gold }),
                        Tuple.Create(2, new ItemAffix { Id = "A3", Color = Colors.Red })
                    ]
                ],
                ItemAspectBuildList =
                [
                    new ItemAffix { Id = "Asp1", Color = Colors.Green },
                    new ItemAffix { Id = "Asp1", Color = Colors.Red }
                ]
            };

            var multiBuilds = new List<MultiBuild>
            {
                new() { Index = 0, Name = "速刷巫师", Color = Colors.Green },
                new() { Index = 1, Name = "冲层巫师", Color = Colors.Gold }
            };

            var hits = ItemScreeningEvaluator.EvaluateMultiBuildHits(tooltip, multiBuilds);
            var junk = ItemScreeningEvaluator.EvaluateJunkScreening(tooltip, isMultiBuildMode: true, minAffixMatches: 2);

            Assert.Multiple(() =>
            {
                Assert.That(hits, Has.Count.EqualTo(2));
                Assert.That(hits[0].FormatBadge(true), Is.EqualTo("速刷巫师 3/3+威能"));
                Assert.That(hits[1].FormatBadge(true), Is.EqualTo("冲层巫师 2/3"));
                Assert.That(junk.IsJunk, Is.False);
            });
        }

        [Test]
        public void JunkScreeningFlagsUnmatchedGearButProtectsSigilsAndTrackedAspects()
        {
            var junkTooltip = new ItemTooltipDescriptor
            {
                ItemType = ItemTypeConstants.Ring,
                ItemAffixLocations = [new(), new(), new()],
                TrackedAffixIndices = [0],
                ItemAffixes =
                [
                    Tuple.Create(0, new ItemAffix { Id = "A1", Color = Colors.Green }),
                    Tuple.Create(1, new ItemAffix { Id = "A2", Color = Colors.Red }),
                    Tuple.Create(2, new ItemAffix { Id = "A3", Color = Colors.Red })
                ],
                ItemAspect = new ItemAffix { Id = "Asp", Color = Colors.Red }
            };

            var junkResult = ItemScreeningEvaluator.EvaluateJunkScreening(junkTooltip, isMultiBuildMode: false, minAffixMatches: 2);

            junkTooltip.ItemAspect.Color = Colors.Green;
            var protectedByAspect = ItemScreeningEvaluator.EvaluateJunkScreening(junkTooltip, isMultiBuildMode: false, minAffixMatches: 2);

            Assert.Multiple(() =>
            {
                Assert.That(junkResult.IsJunk, Is.True);
                Assert.That(junkResult.BestMatchedAffixes, Is.EqualTo(1));
                Assert.That(protectedByAspect.IsJunk, Is.False);
            });
        }

        [Test]
        public void PartialTextRecognitionCannotClassifyGearAsJunk()
        {
            var tooltip = new ItemTooltipDescriptor
            {
                ItemType = ItemTypeConstants.Ring,
                HasUnclassifiedAffixes = true,
                ItemAffixLocations = [new(), new()],
                TrackedAffixIndices = [0]
            };

            var result = ItemScreeningEvaluator.EvaluateJunkScreening(tooltip, isMultiBuildMode: false, minAffixMatches: 2);

            Assert.That(result.IsJunk, Is.False);
            Assert.That(result.BestMatchedAffixes, Is.EqualTo(1));
        }

        [Test]
        public void EnchantPoolServiceQueriesRealZhCnAffixesForAmuletAndGloves()
        {
            string path = Path.Combine(AppContext.BaseDirectory, "Data", "Affixes.zhCN.json");
            using var stream = File.OpenRead(path);
            var options = new JsonSerializerOptions();
            options.Converters.Add(new D4Companion.Helpers.BoolConverter());
            options.Converters.Add(new D4Companion.Helpers.IntConverter());
            var affixes = JsonSerializer.Deserialize<List<AffixInfo>>(stream, options)!;

            var amuletPool = EnchantPoolService.QueryPool(affixes, ItemTypeConstants.Amulet, classIndex: 0, searchQuery: null, isChinese: true);
            var glovesCrit = EnchantPoolService.QueryPool(affixes, ItemTypeConstants.Gloves, classIndex: -1, searchQuery: "暴击", isChinese: true);

            Assert.Multiple(() =>
            {
                Assert.That(amuletPool.EnchantableAffixes.Count, Is.GreaterThan(10));
                Assert.That(amuletPool.ApproximatePerRollChancePercent, Is.GreaterThan(0).And.LessThanOrEqualTo(100));
                Assert.That(glovesCrit.EnchantableAffixes.Any(a => a.Description.Contains("暴击")), Is.True);
                Assert.That(glovesCrit.EnchantableAffixes[0].ExclusionGroup, Is.EqualTo("暴击属性组"));
            });
        }

        [Test]
        public void TradeMarketHelperFormatsSummaryAndBuildsMarketUrls()
        {
            string summary = TradeMarketHelper.FormatItemSummary("项链", "800", "+12% 暴击几率\n+8% 冷却时间缩减", isChinese: true);
            string dtUrl = TradeMarketHelper.BuildDiabloTradeUrl("项链");
            string d2cUrl = TradeMarketHelper.BuildD2CoreMarketUrl("项链");

            Assert.Multiple(() =>
            {
                Assert.That(summary, Does.Contain("【项链】 装等 800"));
                Assert.That(summary, Does.Contain("- +12% 暴击几率"));
                Assert.That(dtUrl, Is.EqualTo("https://diablo.trade/listings/items?itemType=amulet"));
                Assert.That(d2cUrl, Does.StartWith("https://www.d2core.com/d4/market?search="));
            });
        }

        [Test]
        public void NativeLootFilterExporterGeneratesValidStructuredJson()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $"d4c-filter-{Guid.NewGuid():N}");
            string previousCwd = Directory.GetCurrentDirectory();
            try
            {
                Directory.CreateDirectory(tempDir);
                string dataSource = Path.Combine(AppContext.BaseDirectory, "Data");
                string dataDest = Path.Combine(tempDir, "Data");
                Directory.CreateDirectory(dataDest);
                foreach (string file in Directory.EnumerateFiles(dataSource, "*.zhCN.json"))
                    File.Copy(file, Path.Combine(dataDest, Path.GetFileName(file)), overwrite: true);

                Directory.SetCurrentDirectory(tempDir);
                var settings = new DummySettingsManager();
                settings.Settings.SelectedAffixLanguage = "zhCN";
                settings.Settings.SelectedAppLanguage = "zh-CN";
                var manager = new AffixManager(NullLogger<AffixManager>.Instance, settings);

                var preset = new AffixPreset
                {
                    Name = "S16 闪电矛",
                    ItemAffixes = [new ItemAffix { Id = manager.Affixes[0].IdName, Type = ItemTypeConstants.Gloves, IsGreater = true }],
                    ItemUniques = [new ItemAffix { Id = "1HFocus_Unique_Sorc_100" }],
                    ItemAspects = [new ItemAffix { Id = "legendary_sorc_121_x2", Type = ItemTypeConstants.Amulet }]
                };

                string json = NativeLootFilterExporter.ExportJson(preset, manager, minAffixMatches: 2);
                using var doc = JsonDocument.Parse(json);

                Assert.Multiple(() =>
                {
                    Assert.That(doc.RootElement.GetProperty("Schema").GetString(), Is.EqualTo("d4-loot-filter-v1"));
                    Assert.That(doc.RootElement.GetProperty("PresetName").GetString(), Is.EqualTo("S16 闪电矛"));
                    Assert.That(doc.RootElement.GetProperty("SlotRules").GetArrayLength(), Is.EqualTo(1));
                    Assert.That(doc.RootElement.GetProperty("Uniques")[0].GetProperty("Name").GetString(), Is.EqualTo("风暴利角之击"));
                });
            }
            finally
            {
                Directory.SetCurrentDirectory(previousCwd);
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        }

        private sealed class DummySettingsManager : ISettingsManager
        {
            public SettingsD4 Settings { get; set; } = new SettingsD4();
            public void LoadSettings() { }
            public void SaveSettings() { }
        }
    }
}
