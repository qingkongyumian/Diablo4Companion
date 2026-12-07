using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace D4Companion.Services
{
    internal sealed record LootBoss(string English, string Chinese, string SearchAlias = "");

    internal sealed record LootGuideEntry(
        string Id, string DisplayName, string SearchAlias, string Effect, bool IsAspect, LootBoss? Boss, string PatchName);

    internal static class LootGuideCatalog
    {
        // Chinese boss names: https://d4.blizzard.cn/news/24316980/index.html
        // S16 dedicated pools: https://mobalytics.gg/diablo-4/guides/diablo-4-boss-loot-tables
        // See also https://d4guides.gg/en/loot-table for the distinction between Raiment of the Sea and Raiment of the Infinite.
        private static readonly (LootBoss Boss, string[] Items)[] BossDrops =
        {
            (new("Grigoire", "格里戈利"), new[] { "1HFocus_Unique_Sorc_100" }),
            (new("Duriel", "督瑞尔"), new[] { "Ring_Unique_Sorc_100", "Ring_Unique_Sorc_102", "2HStaff_Unique_Sorc_002" }),
            (new("Echo of Varshan", "瓦尔申", "瓦尔申的回响"), new[] { "Chest_Unique_Sorc_100_x2" }),
            (new("Astaroth", "阿斯塔洛斯"), new[] { "Amulet_Unique_Sorc_101", "Helm_Unique_Sorc_101" }),
            (new("Bartuc", "巴图克"), new[] { "Pants_Unique_Sorc_101", "Amulet_Unique_Sorc_102" }),
            (new("The Beast in the Ice", "冰中野兽", "冰中巨兽"), new[] { "Boots_Unique_Sorc_101_x2", "Helm_Unique_Sorc_100" }),
            (new("Lord Zir", "齐尔领主"), new[] { "1HDagger_Unique_Sorc_100_x2", "Gloves_Unique_Sorc_103_x2", "2HStaff_Unique_Sorc_100" })
        };

        private static readonly Dictionary<string, LootBoss> BossByItem = BossDrops
            .SelectMany(pool => pool.Items.Select(id => (Id: id, pool.Boss)))
            .ToDictionary(drop => drop.Id, drop => drop.Boss, StringComparer.OrdinalIgnoreCase);

        // The Chinese patch notes can use a shorter name than the in-game tooltip.
        private static readonly Dictionary<string, string> PatchNames = new(StringComparer.OrdinalIgnoreCase)
        {
            ["legendary_sorc_121_x2"] = "分裂能量威能" // https://d4.blizzard.cn/news/24271857/index.html
        };

        private static readonly HashSet<string> StarterItems = new(StringComparer.OrdinalIgnoreCase)
        {
            "legendary_sorc_121_x2", "legendary_sorc_124_x2", "S05_BSK_Sorcerer_002_x2",
            "legendary_generic_063", "legendary_sorc_125", "1HFocus_Unique_Sorc_100",
            "Ring_Unique_Sorc_102", "Chest_Unique_Sorc_100_x2"
        };

        public static IEnumerable<LootGuideEntry> Load(string dataDirectory, bool chineseFirst)
        {
            foreach (string kind in new[] { "Aspects", "Uniques" })
            {
                bool isAspect = kind == "Aspects";
                var english = LoadLanguage(dataDirectory, kind, "enUS", isAspect);
                var chinese = LoadLanguage(dataDirectory, kind, "zhCN", isAspect);
                foreach (string id in english.Keys.Union(chinese.Keys, StringComparer.OrdinalIgnoreCase))
                {
                    english.TryGetValue(id, out var en);
                    chinese.TryGetValue(id, out var zh);
                    var preferred = chineseFirst ? zh ?? en! : en ?? zh!;
                    string enName = en == null ? string.Empty : FormatName(en.Name, isAspect, false);
                    string zhName = zh == null ? string.Empty : FormatName(zh.Name, isAspect, true);
                    string displayName = chineseFirst && zh != null || en == null ? zhName : enName;
                    string alias = displayName == zhName ? enName : zhName;
                    BossByItem.TryGetValue(id, out var boss);
                    PatchNames.TryGetValue(id, out var patchName);

                    yield return new LootGuideEntry(kind + ":" + id, displayName,
                        alias == displayName ? string.Empty : alias, preferred.Description.Replace("\\n", "\n").Replace("\\r", ""),
                        isAspect, boss, patchName ?? string.Empty);
                }
            }
        }

        public static IEnumerable<LootGuideEntry> Search(
            IEnumerable<LootGuideEntry> entries, string query, IReadOnlySet<string>? saved)
        {
            var terms = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Select(Normalize).Where(term => term.Length > 0).ToArray();

            return entries
                .Where(entry => saved == null || saved.Contains(entry.Id))
                .Where(entry =>
                {
                    if (terms.Length == 0)
                        return true;

                    string searchable = Normalize(entry.DisplayName + entry.SearchAlias + entry.PatchName
                        + entry.Boss?.Chinese + entry.Boss?.English + entry.Boss?.SearchAlias);
                    return terms.All(term => searchable.Contains(term, StringComparison.Ordinal));
                })
                .OrderByDescending(entry => terms.Length == 0 && StarterItems.Contains(entry.Id[(entry.Id.IndexOf(':') + 1)..]))
                .ThenBy(entry => entry.DisplayName, StringComparer.CurrentCultureIgnoreCase);
        }

        private static Dictionary<string, ItemData> LoadLanguage(string directory, string kind, string language, bool isAspect)
        {
            using var stream = File.OpenRead(Path.Combine(directory, $"{kind}.{language}.json"));
            return (JsonSerializer.Deserialize<List<ItemData>>(stream) ?? new List<ItemData>())
                .Where(item => !string.IsNullOrWhiteSpace(item.IdName) && !string.IsNullOrWhiteSpace(item.Name)
                    && (isAspect ? item.MagicType == 1 : item.MagicType is 2 or 4))
                .GroupBy(item => item.IdName, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        }

        private static string FormatName(string name, bool isAspect, bool chinese)
        {
            if (!isAspect)
                return name;

            if (chinese)
                return name.Contains("威能", StringComparison.Ordinal) ? name : name + "威能";

            return name.StartsWith("of ", StringComparison.OrdinalIgnoreCase) ? "Aspect " + name : name + " Aspect";
        }

        private static string Normalize(string text) =>
            string.Concat(text.Where(char.IsLetterOrDigit)).ToLowerInvariant();

        private sealed record ItemData(string IdName, string Name, string Description, int MagicType);
    }
}
