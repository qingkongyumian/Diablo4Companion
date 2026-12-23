using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace D4Companion.Helpers;

public sealed record CatalogSkillModInfo(
    string Id,
    string EngName,
    string Name,
    string Desc,
    bool IsMajorVariant = false);

public sealed record CatalogSkillInfo(
    string Id,
    string Key,
    string Icon,
    string Name,
    string EngName,
    bool IsActive,
    string CharKey,
    string BaseDesc,
    IReadOnlyList<string> Val1ByRank,
    IReadOnlyList<CatalogSkillModInfo> Mods,
    IReadOnlyDictionary<string, CatalogSkillModInfo> ModsByIdOrEngName,
    string PrimaryCategory = "")
{
    public IReadOnlyList<string> Val2ByRank { get; init; } = [];
    public string EnchantmentDescription { get; init; } = string.Empty;

    public string GetRankedDescription(int rank)
    {
        static string AtRank(IReadOnlyList<string> values, int rank) =>
            values.Count == 0 || string.IsNullOrWhiteSpace(values[Math.Clamp(rank - 1, 0, values.Count - 1)])
                ? "（数值未提供）" : values[Math.Clamp(rank - 1, 0, values.Count - 1)];

        return BaseDesc.Replace("{val1}", AtRank(Val1ByRank, rank), StringComparison.OrdinalIgnoreCase)
            .Replace("{val2}", AtRank(Val2ByRank, rank), StringComparison.OrdinalIgnoreCase);
    }
}

public sealed record CatalogCharmBonusInfo(
    int Required,
    IReadOnlyList<string> AffixDescs);

public sealed record CatalogCharmSetInfo(
    string Key,
    string Name,
    IReadOnlyList<CatalogCharmBonusInfo> Bonuses);

public sealed record CatalogCharmInfo(
    string Key,
    string Name,
    string EngName,
    string Quality,
    string SetKey,
    IReadOnlyList<string> AffixDescs);

public sealed record CatalogCharmAffixInfo(
    string Key,
    string Desc,
    string DescTpl);

public sealed record CatalogHoradricSlotInfo(
    int AttributeIndex,
    double Multiplier,
    int Precision,
    string Suffix);

public sealed record CatalogHoradricRangeRow(
    int ItemPower,
    double Min1H,
    double Max1H,
    double Min2H,
    double Max2H);

public sealed record CatalogHoradricAffixInfo(
    string Key,
    string Kind,
    string SetKey,
    string DescTpl,
    IReadOnlyList<CatalogHoradricSlotInfo> Slots,
    IReadOnlyList<IReadOnlyList<CatalogHoradricRangeRow>> AttributeRanges);

public sealed record CatalogParagonBoardDef(
    string Key,
    string Name,
    IReadOnlyList<string[]> Rows);

public sealed record CatalogParagonNodeDef(
    string Key,
    string Name,
    int Rarity,
    string Desc,
    int IconIndex = -1);

public sealed record CatalogParagonGlyphDef(
    string Key,
    string Name,
    string Icon,
    int MaxRank,
    string DescTemplate,
    double BaseValue,
    double PerLevel,
    string BonusDesc,
    string LegendaryBonusDesc)
{
    public string FormatEffectDesc(int rank)
    {
        if (string.IsNullOrWhiteSpace(DescTemplate))
            return string.Empty;

        int clampedRank = rank > 0 ? Math.Clamp(rank, 1, Math.Max(1, MaxRank)) : 1;
        double val = BaseValue + PerLevel * (clampedRank - 1);
        string formatted = val >= 100
            ? val.ToString("0.#", CultureInfo.InvariantCulture)
            : val.ToString("0.#", CultureInfo.InvariantCulture);
        return DescTemplate.Replace("{val1}", formatted, StringComparison.OrdinalIgnoreCase);
    }
}

public sealed record CatalogWarPlanNodeInfo(
    int Index,
    int Id,
    double X,
    double Y,
    bool IsRoot,
    string Icon,
    string Name,
    int MaxRanks,
    IReadOnlyList<string> DescByRank,
    bool IsJoint = false);

public sealed record CatalogWarPlanEdge(int Node1Index, int Node2Index);

public sealed record CatalogWarPlanTreeInfo(
    string Key,
    string Name,
    string Icon,
    string RootIcon,
    int MaxPoints,
    IReadOnlyList<CatalogWarPlanNodeInfo> Nodes,
    IReadOnlyList<CatalogWarPlanEdge> Connections,
    IReadOnlyDictionary<int, CatalogWarPlanNodeInfo> NodesById);

/// <summary>
/// Loads and disk-caches D2Core S16 zhCN static JSON catalogs (skills, talisman, paragon, warplan)
/// from Config/Cache/D4Catalog/ (downloading silently in background if missing) and notifies listeners once ready.
/// </summary>
public static partial class D2CoreCatalogCache
{
    private const string CatalogBaseUrl = "https://cloudstorage.d2core.com/data/d4/74415";

    private static readonly string[] CatalogNames = ["skills", "talisman", "paragon", "warplan", "affix", "aspect", "uniqueItem"];

    private static readonly HttpClient Http = CreateHttpClient();
    private static readonly object Sync = new();

    private static volatile bool _loadedFromDisk;

    // Skills indexes
    private static Dictionary<string, CatalogSkillInfo> _skillsById = new(StringComparer.OrdinalIgnoreCase);
    private static Dictionary<string, CatalogSkillInfo> _skillsByKey = new(StringComparer.OrdinalIgnoreCase);
    private static Dictionary<string, CatalogSkillInfo> _skillsByIcon = new(StringComparer.OrdinalIgnoreCase);

    // Talisman & Horadric indexes
    private static Dictionary<string, CatalogCharmInfo> _charmsByKey = new(StringComparer.OrdinalIgnoreCase);
    private static Dictionary<string, CatalogCharmSetInfo> _charmSetsByKey = new(StringComparer.OrdinalIgnoreCase);
    private static Dictionary<string, CatalogCharmAffixInfo> _charmAffixesByKey = new(StringComparer.OrdinalIgnoreCase);
    private static Dictionary<string, CatalogHoradricAffixInfo> _horadricAffixesByKey = new(StringComparer.OrdinalIgnoreCase);

    // Paragon indexes: classKey -> board / node / glyph
    private static Dictionary<string, Dictionary<string, CatalogParagonBoardDef>> _paragonBoards = new(StringComparer.OrdinalIgnoreCase);
    private static Dictionary<string, Dictionary<string, CatalogParagonNodeDef>> _paragonNodes = new(StringComparer.OrdinalIgnoreCase);
    private static Dictionary<string, Dictionary<string, CatalogParagonGlyphDef>> _paragonGlyphs = new(StringComparer.OrdinalIgnoreCase);

    // WarPlan indexes
    private static Dictionary<string, CatalogWarPlanTreeInfo> _warPlanTrees = new(StringComparer.OrdinalIgnoreCase);
    private static List<CatalogWarPlanTreeInfo> _warPlanTreeOrder = [];

    public static event Action? CatalogLoaded;

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0");
        return client;
    }

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex D4TagRegex();

    [GeneratedRegex(@"\[(?<range>\{VALUE\d*\}(?:\*100)?)(?:\|(?<format>[0-9x%]*)\|)?\]")]
    private static partial Regex TalismanTplTokenRegex();

    public static void EnsureInitialized()
    {
        if (!_loadedFromDisk)
        {
            lock (Sync)
            {
                if (!_loadedFromDisk)
                {
                    LoadAvailableFilesFromDisk();
                    // Check for missing files once, not on every skill, node or affix lookup.
                    if (!AllCatalogFilesExist())
                        _ = Task.Run(DownloadMissingCatalogsAsync);
                    _loadedFromDisk = true;
                }
            }
        }
    }

    public static bool IsReady => _skillsById.Count > 0 && _paragonBoards.Count > 0;

    private static bool AllCatalogFilesExist()
    {
        foreach (string name in CatalogNames)
        {
            var fi = new FileInfo(GetCatalogPath(name));
            if (!fi.Exists || fi.Length < 1024)
                return false;
        }
        return true;
    }

    private static void LoadAvailableFilesFromDisk()
    {
        TryLoadOneFromDisk("skills", ParseSkillsJson);
        TryLoadOneFromDisk("talisman", ParseTalismanJson);
        TryLoadOneFromDisk("paragon", ParseParagonJson);
        TryLoadOneFromDisk("warplan", ParseWarPlanJson);
        TryLoadOneFromDisk("uniqueItem", json => ParseItemEffects(json, true));
        TryLoadOneFromDisk("aspect", json => ParseItemEffects(json, false));
        TryLoadOneFromDisk("affix", ParseRolls);
    }

    private static void TryLoadOneFromDisk(string name, Action<string> parser)
    {
        try
        {
            string path = GetCatalogPath(name);
            var fi = new FileInfo(path);
            if (fi.Exists && fi.Length > 512)
                parser(File.ReadAllText(path));
        }
        catch
        {
            // Keep resilient on corrupted local cache
        }
    }

    private static async Task DownloadMissingCatalogsAsync()
    {
        bool anyLoaded = false;
        foreach (string name in CatalogNames)
        {
            string path = GetCatalogPath(name);
            var fi = new FileInfo(path);
            if (fi.Exists && fi.Length > 1024)
                continue;

            try
            {
                string url = $"{CatalogBaseUrl}/{name}_zhCN.json";
                string json = await Http.GetStringAsync(url).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(json) || json.Length < 512)
                    continue;

                string? dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                string tmp = $"{path}.{Guid.NewGuid():N}.tmp";
                await File.WriteAllTextAsync(tmp, json).ConfigureAwait(false);
                File.Move(tmp, path, overwrite: true);

                lock (Sync)
                {
                    switch (name)
                    {
                        case "skills": ParseSkillsJson(json); break;
                        case "talisman": ParseTalismanJson(json); break;
                        case "paragon": ParseParagonJson(json); break;
                        case "warplan": ParseWarPlanJson(json); break;
                        case "uniqueItem": ParseItemEffects(json, true); break;
                        case "aspect": ParseItemEffects(json, false); break;
                        case "affix": ParseRolls(json); break;
                    }
                }
                anyLoaded = true;
            }
            catch
            {
                // Offline or transient CDN timeout
            }
        }

        if (anyLoaded)
        {
            try { CatalogLoaded?.Invoke(); } catch { }
        }
    }

    private static string GetCatalogPath(string name) =>
        Path.Combine(AppContext.BaseDirectory, "Config", "Cache", "D4Catalog", $"{name}_zhCN.json");

    public static string StripD4Tags(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        string text = raw
            .Replace("{br}", "\n", StringComparison.OrdinalIgnoreCase)
            .Replace("\\n", "\n", StringComparison.Ordinal);

        // Keep catalog value markers while removing presentation tags.
        text = text.Replace("{val1}", "__VAL1_PLACEHOLDER__", StringComparison.Ordinal);
        text = text.Replace("{val2}", "__VAL2_PLACEHOLDER__", StringComparison.Ordinal);
        text = text.Replace("{h0}", "__H0_PLACEHOLDER__", StringComparison.Ordinal);
        text = text.Replace("{h1}", "__H1_PLACEHOLDER__", StringComparison.Ordinal);
        text = D4TagRegex().Replace(text, string.Empty);
        text = text.Replace("__VAL1_PLACEHOLDER__", "{val1}", StringComparison.Ordinal);
        text = text.Replace("__VAL2_PLACEHOLDER__", "{val2}", StringComparison.Ordinal);
        text = text.Replace("__H0_PLACEHOLDER__", "{h0}", StringComparison.Ordinal);
        text = text.Replace("__H1_PLACEHOLDER__", "{h1}", StringComparison.Ordinal);
        text = Regex.Replace(text, @"\(\s*\)|（\s*）", string.Empty);

        return Regex.Replace(text, @"[ \t]+", " ").Trim();
    }

    public static string NormalizeClassKey(string? raw) => (raw ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "sorc" or "sorcerer" => "Sorcerer",
        "barb" or "barbarian" => "Barbarian",
        "druid" => "Druid",
        "necro" or "necromancer" => "Necromancer",
        "rogue" => "Rogue",
        "spiritborn" => "Spiritborn",
        "paladin" or "paladin2" => "Paladin",
        "warlock" => "Warlock",
        _ => "Generic"
    };

    private static string NormalizeSkillKey(string? raw)
    {
        string k = (raw ?? string.Empty).Trim();
        if (k.StartsWith("sorc_", StringComparison.OrdinalIgnoreCase))
            return "sorcerer_" + k["sorc_".Length..];
        if (k.StartsWith("barb_", StringComparison.OrdinalIgnoreCase))
            return "barbarian_" + k["barb_".Length..];
        if (k.StartsWith("necro_", StringComparison.OrdinalIgnoreCase))
            return "necromancer_" + k["necro_".Length..];
        return k;
    }

    public static CatalogSkillInfo? TryGetSkillById(string? id)
    {
        EnsureInitialized();
        if (string.IsNullOrWhiteSpace(id)) return null;
        return _skillsById.TryGetValue(id.Trim(), out var info) ? info : null;
    }

    public static CatalogSkillInfo? TryGetSkillByKeyOrIcon(string? key, string? iconId = null)
    {
        EnsureInitialized();
        if (!string.IsNullOrWhiteSpace(key))
        {
            if (_skillsByKey.TryGetValue(key.Trim(), out var direct))
                return direct;
            string norm = NormalizeSkillKey(key);
            if (_skillsByKey.TryGetValue(norm, out var normalized))
                return normalized;
        }
        if (!string.IsNullOrWhiteSpace(iconId) && _skillsByIcon.TryGetValue(iconId.Trim(), out var byIcon))
            return byIcon;
        return null;
    }

    public static CatalogCharmInfo? TryGetCharmOrSeal(string? key)
    {
        EnsureInitialized();
        if (string.IsNullOrWhiteSpace(key)) return null;
        return _charmsByKey.TryGetValue(key.Trim(), out var info) ? info : null;
    }

    public static CatalogCharmSetInfo? TryGetCharmSet(string? setKey)
    {
        EnsureInitialized();
        if (string.IsNullOrWhiteSpace(setKey)) return null;
        return _charmSetsByKey.TryGetValue(setKey.Trim(), out var info) ? info : null;
    }

    public static CatalogHoradricAffixInfo? TryGetHoradricAffix(string? key)
    {
        EnsureInitialized();
        if (string.IsNullOrWhiteSpace(key)) return null;
        return _horadricAffixesByKey.TryGetValue(key.Trim(), out var info) ? info : null;
    }

    public static string FormatCharmAffix(string? affixKey, double? value)
    {
        EnsureInitialized();
        if (string.IsNullOrWhiteSpace(affixKey))
            return string.Empty;

        if (!_charmAffixesByKey.TryGetValue(affixKey.Trim(), out var info))
            return string.Empty;

        if (!string.IsNullOrWhiteSpace(info.DescTpl))
        {
            string formatted = TalismanTplTokenRegex().Replace(info.DescTpl, match =>
            {
                string expr = match.Groups["range"].Value;
                bool times100 = expr.Contains("*100", StringComparison.Ordinal);
                string format = match.Groups["format"].Value;
                if (!value.HasValue) return "（数值未提供）";

                double number = times100 ? value.Value * 100.0 : value.Value;
                int digits = format.Length > 0 && char.IsAsciiDigit(format[0]) ? format[0] - '0' : 2;
                string pattern = digits == 0 ? "0" : "0." + new string('#', digits);
                string text = number.ToString(pattern, CultureInfo.InvariantCulture);
                if (format.Contains('%')) text += "%";
                if (format.Contains('x')) text += "[x]";
                return text;
            });
            return formatted.Replace("{br}", "\n", StringComparison.OrdinalIgnoreCase).Trim();
        }

        return info.Desc.Replace("{br}", "\n", StringComparison.OrdinalIgnoreCase).Trim();
    }

    public static string FormatHoradricAffix(
        string? key,
        IReadOnlyList<double>? rolls = null,
        int itemPower = 900,
        bool isTwoHanded = false)
    {
        EnsureInitialized();
        if (string.IsNullOrWhiteSpace(key))
            return string.Empty;

        string trimmed = key.Trim();
        if (!_horadricAffixesByKey.TryGetValue(trimmed, out var info))
        {
            string fallback = FormatCharmAffix(trimmed, rolls is { Count: > 0 } ? rolls[0] : null);
            return !string.IsNullOrWhiteSpace(fallback) ? fallback : trimmed;
        }

        string text = StripD4Tags(info.DescTpl)
            .Replace("\r\n", " ", StringComparison.Ordinal)
            .Replace("\n", " ", StringComparison.Ordinal);

        for (int i = 0; i < info.Slots.Count; i++)
        {
            var slot = info.Slots[i];
            if (slot.AttributeIndex < 0 || slot.AttributeIndex >= info.AttributeRanges.Count)
                continue;

            var rows = info.AttributeRanges[slot.AttributeIndex];
            if (rows.Count == 0)
                continue;

            CatalogHoradricRangeRow chosen = rows[0];
            foreach (var row in rows)
            {
                if (itemPower >= row.ItemPower)
                    chosen = row;
            }

            double minVal = isTwoHanded ? chosen.Min2H : chosen.Min1H;
            double maxVal = isTwoHanded ? chosen.Max2H : chosen.Max1H;
            double roll = rolls != null && i < rolls.Count ? rolls[i] : 1.0;
            double rawVal = roll is >= 0.0 and <= 1.0
                ? minVal + (maxVal - minVal) * roll
                : roll;

            double scaled = rawVal * (slot.Multiplier == 0 ? 1.0 : slot.Multiplier);
            string fmt = slot.Precision <= 0 ? "0" : $"0.{new string('#', Math.Min(3, slot.Precision))}";
            string numText = scaled.ToString(fmt, CultureInfo.InvariantCulture) + slot.Suffix;
            text = text.Replace($"{{h{i}}}", numText, StringComparison.OrdinalIgnoreCase);
        }

        text = Regex.Replace(text, @"\{h\d+\}", string.Empty);
        return Regex.Replace(text, @"\s{2,}", " ").Trim();
    }

    public static CatalogParagonBoardDef? TryGetParagonBoard(string? classKey, string? boardKey)
    {
        EnsureInitialized();
        if (string.IsNullOrWhiteSpace(boardKey)) return null;

        string cls = NormalizeClassKey(classKey);
        if (_paragonBoards.TryGetValue(cls, out var classMap) && classMap.TryGetValue(boardKey, out var b1))
            return b1;
        foreach (var map in _paragonBoards.Values)
            if (map.TryGetValue(boardKey, out var b2))
                return b2;
        return null;
    }

    public static CatalogParagonNodeDef? TryGetParagonNode(string? classKey, string? nodeKey)
    {
        EnsureInitialized();
        if (string.IsNullOrWhiteSpace(nodeKey)) return null;

        string cls = NormalizeClassKey(classKey);
        if (_paragonNodes.TryGetValue(cls, out var classMap) && classMap.TryGetValue(nodeKey, out var n1))
            return n1;
        if (_paragonNodes.TryGetValue("Generic", out var genMap) && genMap.TryGetValue(nodeKey, out var n2))
            return n2;
        return null;
    }

    public static CatalogParagonGlyphDef? TryGetParagonGlyph(string? classKey, string? glyphKey)
    {
        EnsureInitialized();
        if (string.IsNullOrWhiteSpace(glyphKey)) return null;

        string cls = NormalizeClassKey(classKey);
        if (_paragonGlyphs.TryGetValue(cls, out var classMap) && classMap.TryGetValue(glyphKey, out var g1))
            return g1;
        if (_paragonGlyphs.TryGetValue("Generic", out var genMap) && genMap.TryGetValue(glyphKey, out var g2))
            return g2;
        return null;
    }

    public static CatalogWarPlanTreeInfo? TryGetWarPlanTree(string? treeKey)
    {
        EnsureInitialized();
        if (string.IsNullOrWhiteSpace(treeKey)) return null;
        return _warPlanTrees.TryGetValue(treeKey.Trim(), out var info) ? info : null;
    }

    public static IReadOnlyList<CatalogWarPlanTreeInfo> GetAllWarPlanTrees()
    {
        EnsureInitialized();
        return _warPlanTreeOrder;
    }

    private static void ParseSkillsJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            return;

        var byId = new Dictionary<string, CatalogSkillInfo>(StringComparer.OrdinalIgnoreCase);
        var byKey = new Dictionary<string, CatalogSkillInfo>(StringComparer.OrdinalIgnoreCase);
        var byIcon = new Dictionary<string, CatalogSkillInfo>(StringComparer.OrdinalIgnoreCase);

        foreach (var el in doc.RootElement.EnumerateArray())
        {
            if (el.ValueKind != JsonValueKind.Object) continue;
            string id = ReadStringOrNumber(el, "id");
            string key = ReadString(el, "key");
            string name = ReadString(el, "name");
            if (string.IsNullOrWhiteSpace(id) && string.IsNullOrWhiteSpace(key))
                continue;

            string engName = ReadString(el, "engName");
            string icon = ReadStringOrNumber(el, "icon");
            string charKey = ReadString(el, "char");
            bool isActive = el.TryGetProperty("active", out var actEl) && actEl.ValueKind == JsonValueKind.True;

            var descLines = new List<string>();
            if (el.TryGetProperty("desc", out var descEl) && descEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var d in descEl.EnumerateArray())
                {
                    if (d.ValueKind == JsonValueKind.String)
                    {
                        string cleaned = StripD4Tags(d.GetString());
                        if (!string.IsNullOrWhiteSpace(cleaned))
                            descLines.Add(cleaned);
                    }
                }
            }

            static string[] RankValues(JsonElement skill, string name) =>
                skill.TryGetProperty(name, out var values) && values.ValueKind == JsonValueKind.Array
                    ? values.EnumerateArray().Select(ReadStringOrNumber).ToArray()
                    : [];

            var mods = new List<CatalogSkillModInfo>();
            var modsByIdOrEng = new Dictionary<string, CatalogSkillModInfo>(StringComparer.OrdinalIgnoreCase);
            if (el.TryGetProperty("mods", out var modsEl) && modsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var m in modsEl.EnumerateArray())
                {
                    if (m.ValueKind != JsonValueKind.Object) continue;
                    string mId = ReadStringOrNumber(m, "id");
                    string mName = ReadString(m, "name");
                    string mEng = ReadString(m, "engName");
                    var mDescParts = new List<string>();
                    if (m.TryGetProperty("desc", out var md) && md.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var line in md.EnumerateArray())
                            if (line.ValueKind == JsonValueKind.String)
                            {
                                string c = StripD4Tags(line.GetString());
                                if (!string.IsNullOrWhiteSpace(c)) mDescParts.Add(c);
                            }
                    }

                    bool isMajorVariant = m.TryGetProperty("border", out var borderEl) &&
                                          borderEl.ValueKind is JsonValueKind.Number or JsonValueKind.String;

                    var modInfo = new CatalogSkillModInfo(mId, mEng, mName, string.Join("\n", mDescParts), isMajorVariant);
                    mods.Add(modInfo);
                    if (!string.IsNullOrWhiteSpace(mId)) modsByIdOrEng.TryAdd(mId, modInfo);
                    if (!string.IsNullOrWhiteSpace(mEng)) modsByIdOrEng.TryAdd(mEng, modInfo);
                    if (!string.IsNullOrWhiteSpace(mName)) modsByIdOrEng.TryAdd(mName, modInfo);
                }
            }

            string primaryCat = string.Empty;
            if (el.TryGetProperty("tagNames", out var tnEl) && tnEl.ValueKind == JsonValueKind.Object)
            {
                foreach (var tp in tnEl.EnumerateObject())
                {
                    if (tp.Name.Contains("Primary", StringComparison.OrdinalIgnoreCase) && tp.Value.ValueKind == JsonValueKind.String)
                    {
                        primaryCat = tp.Value.GetString() ?? string.Empty;
                        break;
                    }
                }
                if (string.IsNullOrWhiteSpace(primaryCat))
                {
                    foreach (var tp in tnEl.EnumerateObject())
                    {
                        if (tp.Value.ValueKind == JsonValueKind.String)
                        {
                            primaryCat = tp.Value.GetString() ?? string.Empty;
                            break;
                        }
                    }
                }
            }

            var info = new CatalogSkillInfo(
                id, key, icon, name, engName, isActive, charKey,
                string.Join("\n", descLines), RankValues(el, "val1"), mods, modsByIdOrEng, primaryCat)
            {
                Val2ByRank = RankValues(el, "val2"),
                EnchantmentDescription = StripD4Tags(ReadString(el, "enchantment"))
            };

            if (!string.IsNullOrWhiteSpace(id)) byId.TryAdd(id, info);
            if (!string.IsNullOrWhiteSpace(key))
            {
                byKey.TryAdd(key, info);
                byKey.TryAdd(NormalizeSkillKey(key), info);
            }
            if (!string.IsNullOrWhiteSpace(icon)) byIcon.TryAdd(icon, info);
        }

        _skillsById = byId;
        _skillsByKey = byKey;
        _skillsByIcon = byIcon;
    }

    private static void ParseTalismanJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            return;

        var charms = new Dictionary<string, CatalogCharmInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (string arrayProp in new[] { "charm", "seal" })
        {
            if (!root.TryGetProperty(arrayProp, out var arr) || arr.ValueKind != JsonValueKind.Array)
                continue;

            foreach (var el in arr.EnumerateArray())
            {
                if (el.ValueKind != JsonValueKind.Object) continue;
                string key = ReadString(el, "key");
                if (string.IsNullOrWhiteSpace(key)) continue;

                var descs = new List<string>();
                if (el.TryGetProperty("affixesDesc", out var ad) && ad.ValueKind == JsonValueKind.Array)
                {
                    foreach (var d in ad.EnumerateArray())
                        if (d.ValueKind == JsonValueKind.String)
                        {
                            string c = StripD4Tags(d.GetString());
                            if (!string.IsNullOrWhiteSpace(c)) descs.Add(c);
                        }
                }

                charms.TryAdd(key, new CatalogCharmInfo(
                    key,
                    ReadString(el, "name"),
                    ReadString(el, "engName"),
                    ReadString(el, "quality"),
                    ReadString(el, "set"),
                    descs));
            }
        }

        var sets = new Dictionary<string, CatalogCharmSetInfo>(StringComparer.OrdinalIgnoreCase);
        if (root.TryGetProperty("itemSets", out var setsEl) && setsEl.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in setsEl.EnumerateObject())
            {
                if (prop.Value.ValueKind != JsonValueKind.Object) continue;
                string setName = ReadString(prop.Value, "name");
                var bonuses = new List<CatalogCharmBonusInfo>();
                if (prop.Value.TryGetProperty("bonuses", out var bArr) && bArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var b in bArr.EnumerateArray())
                    {
                        int req = b.TryGetProperty("required", out var rp) && rp.ValueKind == JsonValueKind.Number ? rp.GetInt32() : 0;
                        var bDescs = new List<string>();
                        if (b.TryGetProperty("affixesDesc", out var bad) && bad.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var line in bad.EnumerateArray())
                                if (line.ValueKind == JsonValueKind.String)
                                {
                                    string c = StripD4Tags(line.GetString());
                                    if (!string.IsNullOrWhiteSpace(c)) bDescs.Add(c);
                                }
                        }
                        bonuses.Add(new CatalogCharmBonusInfo(req, bDescs));
                    }
                }
                var set = new CatalogCharmSetInfo(prop.Name, setName, bonuses);
                sets.TryAdd(prop.Name, set);
                var english = ReadString(prop.Value, "engName");
                if (english.Length > 0) sets.TryAdd(english, set);
            }
        }

        var affixes = new Dictionary<string, CatalogCharmAffixInfo>(StringComparer.OrdinalIgnoreCase);
        if (root.TryGetProperty("affixes", out var affRoot) && affRoot.ValueKind == JsonValueKind.Object)
        {
            foreach (string listProp in new[] { "charm", "seal" })
            {
                if (!affRoot.TryGetProperty(listProp, out var arr) || arr.ValueKind != JsonValueKind.Array)
                    continue;
                foreach (var a in arr.EnumerateArray())
                {
                    string key = ReadString(a, "key");
                    if (string.IsNullOrWhiteSpace(key)) continue;
                    affixes.TryAdd(key, new CatalogCharmAffixInfo(
                        key,
                        StripD4Tags(ReadString(a, "desc")),
                        Regex.Replace(StripD4Tags(Regex.Replace(ReadString(a, "descTpl"), @"\{(VALUE\d*)\}", "%%$1%%")),
                            @"%%(VALUE\d*)%%", "{$1}")));
                }
            }
        }

        _charmsByKey = charms;
        _charmSetsByKey = sets;
        _charmAffixesByKey = affixes;

        var horadricMap = new Dictionary<string, CatalogHoradricAffixInfo>(StringComparer.OrdinalIgnoreCase);
        if (root.TryGetProperty("horadric", out var horEl) &&
            horEl.ValueKind == JsonValueKind.Object &&
            horEl.TryGetProperty("affixes", out var hAffArr) &&
            hAffArr.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in hAffArr.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                string hKey = ReadString(item, "key");
                if (string.IsNullOrWhiteSpace(hKey)) continue;

                string hKind = ReadString(item, "kind");
                string hSetKey = ReadString(item, "setKey");
                string hTpl = ReadString(item, "descTpl");

                var slots = new List<CatalogHoradricSlotInfo>();
                if (item.TryGetProperty("slots", out var slArr) && slArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var s in slArr.EnumerateArray())
                    {
                        if (s.ValueKind != JsonValueKind.Object) continue;
                        int attrIdx = s.TryGetProperty("attribute", out var ae) && ae.ValueKind == JsonValueKind.Number ? ae.GetInt32() : 0;
                        double mult = s.TryGetProperty("multiplier", out var me) && me.ValueKind == JsonValueKind.Number ? me.GetDouble() : 1.0;
                        int prec = s.TryGetProperty("precision", out var pe) && pe.ValueKind == JsonValueKind.Number ? pe.GetInt32() : 0;
                        string suf = ReadString(s, "suffix");
                        slots.Add(new CatalogHoradricSlotInfo(attrIdx, mult, prec, suf));
                    }
                }

                var attrRanges = new List<IReadOnlyList<CatalogHoradricRangeRow>>();
                if (item.TryGetProperty("attributes", out var attrArr) && attrArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var attr in attrArr.EnumerateArray())
                    {
                        var rList = new List<CatalogHoradricRangeRow>();
                        if (attr.ValueKind == JsonValueKind.Object &&
                            attr.TryGetProperty("ranges", out var rangesEl) &&
                            rangesEl.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var row in rangesEl.EnumerateArray())
                            {
                                if (row.ValueKind != JsonValueKind.Array || row.GetArrayLength() < 5) continue;
                                int ip = row[0].ValueKind == JsonValueKind.Number ? row[0].GetInt32() : 1;
                                double min1 = row[1].ValueKind == JsonValueKind.Number ? row[1].GetDouble() : 0;
                                double max1 = row[2].ValueKind == JsonValueKind.Number ? row[2].GetDouble() : min1;
                                double min2 = row[3].ValueKind == JsonValueKind.Number ? row[3].GetDouble() : min1;
                                double max2 = row[4].ValueKind == JsonValueKind.Number ? row[4].GetDouble() : max1;
                                rList.Add(new CatalogHoradricRangeRow(ip, min1, max1, min2, max2));
                            }
                        }
                        attrRanges.Add(rList);
                    }
                }

                horadricMap.TryAdd(hKey, new CatalogHoradricAffixInfo(hKey, hKind, hSetKey, hTpl, slots, attrRanges));
            }
        }
        _horadricAffixesByKey = horadricMap;
    }

    private static void ParseParagonJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object)
            return;

        var spriteIndexByMask = new Dictionary<long, int>();
        if (doc.RootElement.TryGetProperty("SpriteAtlas", out var saEl) && saEl.ValueKind == JsonValueKind.Array)
        {
            int idx = 0;
            foreach (var item in saEl.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Number && item.TryGetInt64(out long mask))
                    spriteIndexByMask.TryAdd(mask, idx);
                idx++;
            }
        }

        var boardsByClass = new Dictionary<string, Dictionary<string, CatalogParagonBoardDef>>(StringComparer.OrdinalIgnoreCase);
        var nodesByClass = new Dictionary<string, Dictionary<string, CatalogParagonNodeDef>>(StringComparer.OrdinalIgnoreCase);
        var glyphsByClass = new Dictionary<string, Dictionary<string, CatalogParagonGlyphDef>>(StringComparer.OrdinalIgnoreCase);

        foreach (var classProp in doc.RootElement.EnumerateObject())
        {
            if (classProp.Value.ValueKind != JsonValueKind.Object) continue;
            string cls = classProp.Name;
            if (cls is "TplMap" or "TagMap" or "SpriteAtlas")
                continue;

            var cBoards = new Dictionary<string, CatalogParagonBoardDef>(StringComparer.OrdinalIgnoreCase);
            if (classProp.Value.TryGetProperty("board", out var bObj) && bObj.ValueKind == JsonValueKind.Object)
            {
                foreach (var bp in bObj.EnumerateObject())
                {
                    if (bp.Value.ValueKind != JsonValueKind.Object) continue;
                    var rows = new List<string[]>();
                    if (bp.Value.TryGetProperty("data", out var dataArr) && dataArr.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var r in dataArr.EnumerateArray())
                        {
                            string line = r.ValueKind == JsonValueKind.String ? (r.GetString() ?? string.Empty) : string.Empty;
                            rows.Add(line.Split(','));
                        }
                    }
                    cBoards[bp.Name] = new CatalogParagonBoardDef(bp.Name, ReadString(bp.Value, "name"), rows);
                }
            }
            boardsByClass[cls] = cBoards;

            var cNodes = new Dictionary<string, CatalogParagonNodeDef>(StringComparer.OrdinalIgnoreCase);
            if (classProp.Value.TryGetProperty("node", out var nObj) && nObj.ValueKind == JsonValueKind.Object)
            {
                foreach (var np in nObj.EnumerateObject())
                {
                    if (np.Value.ValueKind != JsonValueKind.Object) continue;
                    int rarity = np.Value.TryGetProperty("rarity", out var rp) && rp.ValueKind == JsonValueKind.Number
                        ? rp.GetInt32() : 0;
                    long iconMask = np.Value.TryGetProperty("iconMask", out var imEl) && imEl.ValueKind == JsonValueKind.Number && imEl.TryGetInt64(out long parsedMask)
                        ? parsedMask : -1L;
                    int iconIndex = iconMask >= 0 && spriteIndexByMask.TryGetValue(iconMask, out int sIdx) ? sIdx : -1;
                    cNodes[np.Name] = new CatalogParagonNodeDef(
                        np.Name,
                        ReadString(np.Value, "name"),
                        rarity,
                        StripD4Tags(ReadString(np.Value, "desc")),
                        iconIndex);
                }
            }
            nodesByClass[cls] = cNodes;

            var cGlyphs = new Dictionary<string, CatalogParagonGlyphDef>(StringComparer.OrdinalIgnoreCase);
            if (classProp.Value.TryGetProperty("glyph", out var gObj) && gObj.ValueKind == JsonValueKind.Object)
            {
                foreach (var gp in gObj.EnumerateObject())
                {
                    if (gp.Value.ValueKind != JsonValueKind.Object) continue;
                    int maxRank = gp.Value.TryGetProperty("ranks", out var rk) && rk.ValueKind == JsonValueKind.Number ? rk.GetInt32() : 150;
                    double baseVal = gp.Value.TryGetProperty("base", out var bv) && bv.ValueKind == JsonValueKind.Number ? bv.GetDouble() : 0;
                    double perLvl = gp.Value.TryGetProperty("perLevel", out var pl) && pl.ValueKind == JsonValueKind.Number ? pl.GetDouble() : 0;
                    cGlyphs[gp.Name] = new CatalogParagonGlyphDef(
                        gp.Name,
                        ReadString(gp.Value, "name"),
                        ReadStringOrNumber(gp.Value, "icon"),
                        maxRank,
                        StripD4Tags(ReadString(gp.Value, "desc")),
                        baseVal,
                        perLvl,
                        StripD4Tags(ReadString(gp.Value, "bonus")),
                        StripD4Tags(ReadString(gp.Value, "legendaryBonus")));
                }
            }
            glyphsByClass[cls] = cGlyphs;
        }

        _paragonBoards = boardsByClass;
        _paragonNodes = nodesByClass;
        _paragonGlyphs = glyphsByClass;
    }

    private static void ParseWarPlanJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            return;

        var trees = new Dictionary<string, CatalogWarPlanTreeInfo>(StringComparer.OrdinalIgnoreCase);
        var ordered = new List<CatalogWarPlanTreeInfo>();
        foreach (var el in doc.RootElement.EnumerateArray())
        {
            if (el.ValueKind != JsonValueKind.Object) continue;
            string key = ReadString(el, "key");
            string name = ReadString(el, "name");
            if (string.IsNullOrWhiteSpace(key)) continue;

            string treeIcon = ReadStringOrNumber(el, "icon");
            string rootIcon = ReadStringOrNumber(el, "rootIcon");
            int maxPoints = el.TryGetProperty("maxPoints", out var mpEl) && mpEl.ValueKind == JsonValueKind.Number
                ? mpEl.GetInt32() : 0;

            var nodeList = new List<CatalogWarPlanNodeInfo>();
            var nodesById = new Dictionary<int, CatalogWarPlanNodeInfo>();
            if (el.TryGetProperty("nodes", out var nArr) && nArr.ValueKind == JsonValueKind.Array)
            {
                int idx = 0;
                foreach (var n in nArr.EnumerateArray())
                {
                    if (n.ValueKind != JsonValueKind.Object)
                    {
                        idx++;
                        continue;
                    }
                    int id = n.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.Number
                        ? idEl.GetInt32() : -1;
                    double x = 0, y = 0;
                    if (n.TryGetProperty("pos", out var posEl) && posEl.ValueKind == JsonValueKind.Object)
                    {
                        if (posEl.TryGetProperty("x", out var xe) && xe.ValueKind == JsonValueKind.Number) x = xe.GetDouble();
                        if (posEl.TryGetProperty("y", out var ye) && ye.ValueKind == JsonValueKind.Number) y = ye.GetDouble();
                    }

                    bool isRoot = string.Equals(ReadString(n, "type"), "root", StringComparison.OrdinalIgnoreCase)
                        || (n.TryGetProperty("root", out var rtEl) && rtEl.ValueKind == JsonValueKind.Number && rtEl.GetInt32() == 1);
                    bool isJoint = string.Equals(ReadString(n, "type"), "joint", StringComparison.OrdinalIgnoreCase);

                    string nIcon = ReadStringOrNumber(n, "icon");
                    if (string.IsNullOrWhiteSpace(nIcon) && isRoot)
                        nIcon = rootIcon;

                    string nName = ReadString(n, "name");
                    if (string.IsNullOrWhiteSpace(nName) && isRoot)
                        nName = name;

                    int ranks = n.TryGetProperty("ranks", out var rEl) && rEl.ValueKind == JsonValueKind.Number ? rEl.GetInt32() : 1;

                    var descList = new List<string>();
                    if (n.TryGetProperty("descByRank", out var dr) && dr.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var line in dr.EnumerateArray())
                            if (line.ValueKind == JsonValueKind.String)
                                descList.Add(StripD4Tags(line.GetString()));
                    }
                    else
                    {
                        string single = StripD4Tags(ReadString(n, "desc"));
                        if (!string.IsNullOrWhiteSpace(single))
                            descList.Add(single);
                    }

                    var nodeInfo = new CatalogWarPlanNodeInfo(idx, id, x, y, isRoot, nIcon, nName, ranks, descList, isJoint);
                    nodeList.Add(nodeInfo);
                    if (id >= 0 && (!isRoot || !nodesById.ContainsKey(id)))
                        nodesById[id] = nodeInfo;
                    idx++;
                }
            }

            var edges = new List<CatalogWarPlanEdge>();
            if (el.TryGetProperty("connections", out var connArr) && connArr.ValueKind == JsonValueKind.Array)
            {
                foreach (var c in connArr.EnumerateArray())
                {
                    if (c.ValueKind != JsonValueKind.Object) continue;
                    int n1 = c.TryGetProperty("node1", out var e1) && e1.ValueKind == JsonValueKind.Number ? e1.GetInt32() : -1;
                    int n2 = c.TryGetProperty("node2", out var e2) && e2.ValueKind == JsonValueKind.Number ? e2.GetInt32() : -1;
                    if (n1 >= 0 && n2 >= 0 && n1 < nodeList.Count && n2 < nodeList.Count)
                        edges.Add(new CatalogWarPlanEdge(n1, n2));
                }
            }

            var treeInfo = new CatalogWarPlanTreeInfo(key, name, treeIcon, rootIcon, maxPoints, nodeList, edges, nodesById);
            trees[key] = treeInfo;
            ordered.Add(treeInfo);
        }

        _warPlanTrees = trees;
        _warPlanTreeOrder = ordered;
    }

    private static string ReadString(JsonElement el, string prop) =>
        el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String
            ? (v.GetString() ?? string.Empty)
            : string.Empty;

    private static string ReadStringOrNumber(JsonElement el, string prop) =>
        el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out var v)
            ? ReadStringOrNumber(v)
            : string.Empty;

    private static string ReadStringOrNumber(JsonElement val) => val.ValueKind switch
    {
        JsonValueKind.String => val.GetString() ?? string.Empty,
        JsonValueKind.Number => val.GetRawText(),
        _ => string.Empty
    };
}
