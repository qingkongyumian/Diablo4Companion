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
    }
}
