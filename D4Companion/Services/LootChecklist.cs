using D4Companion.Constants;
using D4Companion.Entities;
using System;
using System.Collections.Generic;
using System.Linq;

namespace D4Companion.Services
{
    internal enum LootTargetCategory { Aspect, Unique, Rune }

    internal sealed record LootChecklistTarget(
        string Key, string ItemId, LootTargetCategory Category, IReadOnlyList<string> ItemTypes, LootGuideEntry? GuideEntry);

    internal sealed record FarmingTargetItem(
        LootChecklistTarget Target,
        string DisplayName,
        string Summary);

    internal sealed record FarmingBossGroup(
        string GroupKey,
        string BossName,
        string Location,
        string Materials,
        bool IsNamedBoss,
        IReadOnlyList<FarmingTargetItem> Items)
    {
        public int RemainingCount => Items.Count;
        public bool HasLocation => !string.IsNullOrWhiteSpace(Location);
        public bool HasMaterials => !string.IsNullOrWhiteSpace(Materials);
    }

    internal static class LootChecklist
    {
        public static List<string>? WithAcquired(IEnumerable<string>? current, string key, bool acquired)
        {
            var targets = new HashSet<string>(current ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            if (acquired)
                targets.Add(key);
            else
                targets.Remove(key);

            return targets.Count == 0 ? null : targets.Order(StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static List<string>? WithPinned(IEnumerable<string>? current, string key, bool pinned)
        {
            var targets = new HashSet<string>(current ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            if (pinned)
                targets.Add(key);
            else
                targets.Remove(key);

            return targets.Count == 0 ? null : targets.Order(StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static IReadOnlyList<FarmingBossGroup> GroupFarmingTargets(
            IEnumerable<FarmingTargetItem> items,
            bool isChinese,
            string codexGroupName,
            string generalGroupName)
        {
            return items
                .GroupBy(item =>
                {
                    var entry = item.Target.GuideEntry;
                    if (entry?.Boss != null)
                        return (Key: "boss:" + entry.Boss.English, Boss: entry.Boss, IsCodex: false);
                    if (entry?.IsAspect == true || item.Target.Category == LootTargetCategory.Aspect)
                        return (Key: "codex", Boss: (LootBoss?)null, IsCodex: true);
                    return (Key: "general", Boss: (LootBoss?)null, IsCodex: false);
                })
                .Select(group =>
                {
                    var orderedItems = group
                        .OrderBy(item => item.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                        .ToList();
                    var boss = group.Key.Boss;
                    if (boss != null)
                    {
                        return new FarmingBossGroup(
                            group.Key.Key,
                            boss.GetName(isChinese),
                            boss.GetLocation(isChinese),
                            boss.GetMaterials(isChinese),
                            IsNamedBoss: true,
                            orderedItems);
                    }

                    return new FarmingBossGroup(
                        group.Key.Key,
                        group.Key.IsCodex ? codexGroupName : generalGroupName,
                        Location: string.Empty,
                        Materials: string.Empty,
                        IsNamedBoss: false,
                        orderedItems);
                })
                .OrderByDescending(group => group.IsNamedBoss)
                .ThenByDescending(group => group.RemainingCount)
                .ThenBy(group => group.BossName, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        public static IEnumerable<LootChecklistTarget> GetTargets(
            AffixPreset preset, IReadOnlyDictionary<string, LootGuideEntry> guide)
        {
            var categories = new[]
            {
                (Kind: "Aspects", Category: LootTargetCategory.Aspect, Items: preset.ItemAspects),
                (Kind: "Uniques", Category: LootTargetCategory.Unique, Items: preset.ItemUniques),
                (Kind: "Runes", Category: LootTargetCategory.Rune, Items: preset.ItemRunes)
            };

            foreach (var category in categories)
            {
                var targets = category.Items.Where(item => !string.IsNullOrWhiteSpace(item.Id))
                    .GroupBy(item => item.Id, StringComparer.OrdinalIgnoreCase);
                foreach (var target in targets)
                {
                    string key = $"{category.Kind}:{target.Key}";
                    var types = target.Where(item => !item.IsAnyType && !string.IsNullOrWhiteSpace(item.Type)
                            && !string.Equals(item.Type, ItemTypeConstants.Rune, StringComparison.OrdinalIgnoreCase))
                        .Select(item => item.Type.ToLowerInvariant()).Distinct().Order().ToArray();

                    if (types.Length == 0 && category.Category == LootTargetCategory.Unique && GetUniqueItemType(target.Key) is string inferredType)
                        types = new[] { inferredType };

                    guide.TryGetValue(key, out var entry);
                    yield return new LootChecklistTarget(key, target.Key, category.Category, types, entry);
                }
            }
        }

        internal static string? GetUniqueItemType(string id)
        {
            // Unique presets typically omit Type. Item IDs for gear retain the inventory type.
            var parts = id.Split('_', 3);
            string prefix = parts.Length > 1 && string.Equals(parts[0], "x1", StringComparison.OrdinalIgnoreCase)
                ? parts[1]
                : parts[0];

            return prefix.ToLowerInvariant() switch
            {
                "helm" => ItemTypeConstants.Helm,
                "chest" => ItemTypeConstants.Chest,
                "gloves" => ItemTypeConstants.Gloves,
                "pants" => ItemTypeConstants.Pants,
                "boots" => ItemTypeConstants.Boots,
                "amulet" => ItemTypeConstants.Amulet,
                "ring" => ItemTypeConstants.Ring,
                "1hfocus" or "1hshield" or "1htotem" => ItemTypeConstants.Offhand,
                "2hbow" or "2hcrossbow" => ItemTypeConstants.Ranged,
                "quarterstaff" or "glaive" => ItemTypeConstants.Weapon,
                var weapon when weapon.StartsWith("1h", StringComparison.Ordinal)
                    || weapon.StartsWith("2h", StringComparison.Ordinal) => ItemTypeConstants.Weapon,
                _ => null
            };
        }
    }
}
