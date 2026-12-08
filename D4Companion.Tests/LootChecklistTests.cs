using D4Companion.Constants;
using D4Companion.Entities;
using D4Companion.Services;
using System.Text.Json;

namespace D4Companion.Tests
{
    public class LootChecklistTests
    {
        [Test]
        public void LinksPresetTargetsByIdAndKeepsTargetsWithoutASource()
        {
            const string uniqueId = "1HFocus_Unique_Sorc_100";
            const string aspectId = "legendary_sorc_121_x2";
            var guide = LootGuideCatalog.Load(Path.Combine(AppContext.BaseDirectory, "Data"), true)
                .ToDictionary(entry => entry.Id, StringComparer.OrdinalIgnoreCase);
            var preset = new AffixPreset
            {
                ItemAspects =
                [
                    new() { Id = aspectId, Type = ItemTypeConstants.Amulet },
                    new() { Id = aspectId.ToUpperInvariant(), Type = ItemTypeConstants.Ring }
                ],
                ItemUniques = [new() { Id = uniqueId.ToUpperInvariant() }],
                ItemRunes = [new() { Id = "Item_Rune_Condition_StandStill", Type = ItemTypeConstants.Rune }]
            };

            var targets = LootChecklist.GetTargets(preset, guide).ToDictionary(target => target.Category);

            Assert.Multiple(() =>
            {
                Assert.That(targets[LootTargetCategory.Aspect].ItemTypes,
                    Is.EquivalentTo(new[] { ItemTypeConstants.Amulet, ItemTypeConstants.Ring }));
                Assert.That(targets[LootTargetCategory.Unique].GuideEntry?.Id, Is.EqualTo($"Uniques:{uniqueId}"));
                Assert.That(targets[LootTargetCategory.Unique].GuideEntry?.Boss?.Chinese, Is.EqualTo("格里戈利"));
                Assert.That(targets[LootTargetCategory.Unique].ItemTypes, Is.EqualTo(new[] { ItemTypeConstants.Offhand }));
                Assert.That(targets[LootTargetCategory.Rune].GuideEntry, Is.Null);
                Assert.That(targets[LootTargetCategory.Rune].ItemTypes, Is.Empty);
            });
        }

        [Test]
        public void ProgressPersistsPerPresetAfterRenameAndCanBeCleared()
        {
            const string key = "Uniques:1HFocus_Unique_Sorc_100";
            const string oldPresets = """
                [
                  { "Name": "Leveling", "ItemUniques": [{ "Id": "1HFocus_Unique_Sorc_100" }] },
                  { "Name": "Endgame", "ItemUniques": [{ "Id": "1HFocus_Unique_Sorc_100" }] }
                ]
                """;
            var presets = JsonSerializer.Deserialize<AffixPreset[]>(oldPresets)!;
            presets[0].AcquiredLootTargets = LootChecklist.WithAcquired(presets[0].AcquiredLootTargets, key, true);
            presets[0].Name = "Leveling renamed";

            var reloaded = JsonSerializer.Deserialize<AffixPreset[]>(JsonSerializer.Serialize(presets))!;

            Assert.Multiple(() =>
            {
                Assert.That(reloaded[0].Name, Is.EqualTo("Leveling renamed"));
                Assert.That(reloaded[0].AcquiredLootTargets, Is.EqualTo(new[] { key }));
                Assert.That(reloaded[1].AcquiredLootTargets, Is.Null);
                Assert.That(LootChecklist.WithAcquired(reloaded[0].AcquiredLootTargets, key.ToUpperInvariant(), false),
                    Is.Null);
            });
        }

        [Test]
        public void GroupsFarmingTargetsByBossWithEntranceAndMaterialsAndPersistsPinned()
        {
            var guide = LootGuideCatalog.Load(Path.Combine(AppContext.BaseDirectory, "Data"), true)
                .ToDictionary(entry => entry.Id, StringComparer.OrdinalIgnoreCase);

            var preset = new AffixPreset
            {
                Name = "S16 巫师",
                ItemUniques =
                [
                    new() { Id = "Ring_Unique_Sorc_100" },      // Duriel
                    new() { Id = "Ring_Unique_Sorc_102" },      // Duriel
                    new() { Id = "1HFocus_Unique_Sorc_100" }    // Grigoire
                ],
                ItemAspects =
                [
                    new() { Id = "legendary_sorc_121_x2", Type = ItemTypeConstants.Amulet } // Codex
                ]
            };

            preset.PinnedFarmingTargets = LootChecklist.WithPinned(preset.PinnedFarmingTargets, "Uniques:Ring_Unique_Sorc_100", true);
            preset.PinnedFarmingTargets = LootChecklist.WithPinned(preset.PinnedFarmingTargets, "Uniques:Ring_Unique_Sorc_102", true);
            preset.PinnedFarmingTargets = LootChecklist.WithPinned(preset.PinnedFarmingTargets, "Uniques:1HFocus_Unique_Sorc_100", true);

            var targets = LootChecklist.GetTargets(preset, guide)
                .Select(t => new FarmingTargetItem(t, t.GuideEntry?.DisplayName ?? t.ItemId, t.Category.ToString()))
                .ToList();

            var groups = LootChecklist.GroupFarmingTargets(targets, isChinese: true, "力量法典", "世界掉落 / 其他来源");

            Assert.Multiple(() =>
            {
                Assert.That(preset.PinnedFarmingTargets, Has.Count.EqualTo(3));
                // Duriel has 2 targets -> should appear first
                Assert.That(groups[0].BossName, Is.EqualTo("督瑞尔"));
                Assert.That(groups[0].RemainingCount, Is.EqualTo(2));
                Assert.That(groups[0].HasLocation, Is.True);
                Assert.That(groups[0].HasMaterials, Is.True);
                // Grigoire has 1 target -> second
                Assert.That(groups[1].BossName, Is.EqualTo("格里戈利"));
                Assert.That(groups[1].RemainingCount, Is.EqualTo(1));
                // Codex aspect -> last (non-boss group)
                Assert.That(groups[2].BossName, Is.EqualTo("力量法典"));
                Assert.That(groups[2].IsNamedBoss, Is.False);
            });
        }
    }
}
