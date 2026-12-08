using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace D4Companion.Services
{
    internal sealed record LootBoss(
        string English,
        string Chinese,
        string SearchAlias = "",
        string LocationEnglish = "",
        string LocationChinese = "",
        string MaterialsEnglish = "",
        string MaterialsChinese = "")
    {
        public string GetName(bool isChinese) => isChinese ? Chinese : English;
        public string GetLocation(bool isChinese) => isChinese ? LocationChinese : LocationEnglish;
        public string GetMaterials(bool isChinese) => isChinese ? MaterialsChinese : MaterialsEnglish;
    }

    internal sealed record LootGuideEntry(
        string Id,
        string DisplayName,
        string SearchAlias,
        string Effect,
        bool IsAspect,
        LootBoss? Boss,
        string PatchName,
        bool IsMythic = false);

    internal static class LootGuideCatalog
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        // Fallback built-in boss drops when BossLootTables.json is absent in a custom test data directory.
        private static readonly (LootBoss Boss, string[] Items)[] FallbackBossDrops =
        {
            (new("Grigoire", "格里戈利", "格里高利",
                "Dry Steppes · Hall of the Penitent", "干燥平原 · 忏悔大厅",
                "12× Living Steel", "12× 活体钢铁"),
                new[] { "1HFocus_Unique_Sorc_100" }),
            (new("Duriel", "督瑞尔", "",
                "Kehjistan · Gaping Crevasse", "凯基斯坦 · 裂隙洞穴",
                "3× Shard of Agony", "3× 苦痛碎片"),
                new[] { "Ring_Unique_Sorc_100", "Ring_Unique_Sorc_102", "2HStaff_Unique_Sorc_002" }),
            (new("Andariel", "安达莉尔", "",
                "Kehjistan · Hanged Man's Hall", "凯基斯坦 · 倒吊者大厅",
                "3× Pincushioned Doll", "3× 焦沙枷锁"),
                Array.Empty<string>()),
            (new("Echo of Varshan", "瓦尔申", "瓦尔申的回响",
                "Hawezar · Malignant Burrow", "哈维泽 · 恶念地穴",
                "12× Malignant Heart", "12× 恶念之心"),
                new[] { "Chest_Unique_Sorc_100_x2" }),
            (new("Astaroth", "阿斯塔洛斯", "",
                "Escalating Nightmares · Final Boss", "升级噩梦地下城 · 终局首领",
                "Escalation Sigil", "升级地下城徽记"),
                new[] { "Amulet_Unique_Sorc_101", "Helm_Unique_Sorc_101" }),
            (new("Bartuc", "巴图克", "",
                "Infernal Hordes · Chaos Boss", "炼狱魔潮 · 混沌首领",
                "Infernal Compass", "炼狱罗盘"),
                new[] { "Pants_Unique_Sorc_101", "Amulet_Unique_Sorc_102" }),
            (new("The Beast in the Ice", "冰中野兽", "冰中巨兽",
                "Fractured Peaks · Glacial Fissure", "破碎群峰 · 冰川裂隙",
                "12× Distilled Fear", "12× 提纯恐惧"),
                new[] { "Boots_Unique_Sorc_101_x2", "Helm_Unique_Sorc_100" }),
            (new("Lord Zir", "齐尔领主", "",
                "Fractured Peaks · Darkened Way", "破碎群峰 · 暗黑之路",
                "12× Exquisite Blood", "12× 卓越之血"),
                new[] { "1HDagger_Unique_Sorc_100_x2", "Gloves_Unique_Sorc_103_x2", "2HStaff_Unique_Sorc_100" })
        };

        private static readonly Dictionary<string, string> FallbackPatchNames = new(StringComparer.OrdinalIgnoreCase)
        {
            ["legendary_sorc_121_x2"] = "分裂能量威能"
        };

        private static readonly HashSet<string> FallbackStarterItems = new(StringComparer.OrdinalIgnoreCase)
        {
            "legendary_sorc_121_x2", "legendary_sorc_124_x2", "S05_BSK_Sorcerer_002_x2",
            "legendary_generic_063", "legendary_sorc_125", "1HFocus_Unique_Sorc_100",
            "Ring_Unique_Sorc_102", "Chest_Unique_Sorc_100_x2"
        };

        private static HashSet<string> _activeStarterItems = FallbackStarterItems;

        public static IEnumerable<LootGuideEntry> Load(string dataDirectory, bool chineseFirst)
        {
            var (bossByItem, patchNames, starterItems) = LoadBossLootTables(dataDirectory);
            _activeStarterItems = starterItems;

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
                    bossByItem.TryGetValue(id, out var boss);
                    patchNames.TryGetValue(id, out var patchName);
                    bool isMythic = !isAspect && preferred.MagicType == 4;

                    yield return new LootGuideEntry(
                        kind + ":" + id,
                        displayName,
                        alias == displayName ? string.Empty : alias,
                        preferred.Description.Replace("\\n", "\n").Replace("\\r", ""),
                        isAspect,
                        boss,
                        patchName ?? string.Empty,
                        isMythic);
                }
            }
        }

        private static (Dictionary<string, LootBoss> BossByItem, Dictionary<string, string> PatchNames, HashSet<string> StarterItems)
            LoadBossLootTables(string dataDirectory)
        {
            string tablePath = Path.Combine(dataDirectory, "BossLootTables.json");
            if (File.Exists(tablePath))
            {
                try
                {
                    using var stream = File.OpenRead(tablePath);
                    var doc = JsonSerializer.Deserialize<BossLootTablesDocument>(stream, JsonOptions);
                    if (doc?.Bosses is { Count: > 0 })
                    {
                        var bossByItem = new Dictionary<string, LootBoss>(StringComparer.OrdinalIgnoreCase);
                        foreach (var b in doc.Bosses)
                        {
                            var boss = new LootBoss(
                                b.English ?? string.Empty,
                                b.Chinese ?? string.Empty,
                                b.SearchAlias ?? string.Empty,
                                b.LocationEnglish ?? string.Empty,
                                b.LocationChinese ?? string.Empty,
                                b.MaterialsEnglish ?? string.Empty,
                                b.MaterialsChinese ?? string.Empty);

                            if (b.Items == null) continue;
                            foreach (var itemId in b.Items)
                            {
                                if (!string.IsNullOrWhiteSpace(itemId))
                                {
                                    bossByItem[itemId] = boss;
                                }
                            }
                        }

                        var patchNames = doc.PatchNames != null
                            ? new Dictionary<string, string>(doc.PatchNames, StringComparer.OrdinalIgnoreCase)
                            : new Dictionary<string, string>(FallbackPatchNames, StringComparer.OrdinalIgnoreCase);

                        var starterItems = doc.StarterItems is { Count: > 0 }
                            ? new HashSet<string>(doc.StarterItems, StringComparer.OrdinalIgnoreCase)
                            : new HashSet<string>(FallbackStarterItems, StringComparer.OrdinalIgnoreCase);

                        return (bossByItem, patchNames, starterItems);
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
                {
                    // Fall back to built-in boss tables if JSON cannot be read.
                }
            }

            var fallbackBossByItem = FallbackBossDrops
                .SelectMany(pool => pool.Items.Select(id => (Id: id, pool.Boss)))
                .ToDictionary(drop => drop.Id, drop => drop.Boss, StringComparer.OrdinalIgnoreCase);

            return (fallbackBossByItem, FallbackPatchNames, FallbackStarterItems);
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

                    string mythicTag = entry.IsMythic ? "神话暗金mythic" : string.Empty;
                    string searchable = Normalize(entry.DisplayName + entry.SearchAlias + entry.PatchName + mythicTag
                        + entry.Boss?.Chinese + entry.Boss?.English + entry.Boss?.SearchAlias);
                    return terms.All(term => searchable.Contains(term, StringComparison.Ordinal));
                })
                .OrderByDescending(entry => terms.Length == 0 && _activeStarterItems.Contains(entry.Id[(entry.Id.IndexOf(':') + 1)..]))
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

        private sealed record BossLootTablesDocument(
            string? Version,
            List<BossLootEntry>? Bosses,
            Dictionary<string, string>? PatchNames,
            List<string>? StarterItems);

        private sealed record BossLootEntry(
            string? English,
            string? Chinese,
            string? SearchAlias,
            string? LocationEnglish,
            string? LocationChinese,
            string? MaterialsEnglish,
            string? MaterialsChinese,
            List<string>? Items);
    }
}
