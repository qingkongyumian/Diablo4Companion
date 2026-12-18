using D4Companion.Entities;
using D4Companion.Helpers;
using D4Companion.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Text.Json;

namespace D4Companion.WebBridge.Handlers;

public sealed partial class BuildsRpcHandler
{
    // The OCR language can differ from the desktop language. Keep the original
    // filter IDs and resolve display strings independently when rendering a build.
    private static readonly Lazy<(List<UniqueInfo> Uniques, List<AspectInfo> Aspects, List<AffixInfo> Affixes)> ChineseGear = new(() =>
        (ReadCatalog<UniqueInfo>("Uniques"), ReadCatalog<AspectInfo>("Aspects"), ReadCatalog<AffixInfo>("Affixes")));

    private static List<T> ReadCatalog<T>(string name, string locale = "zhCN")
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", $"{name}.{locale}.json");
        if (!File.Exists(path)) return [];
        using var stream = File.OpenRead(path);
        return JsonSerializer.Deserialize<List<T>>(stream,
            new JsonSerializerOptions { Converters = { new IntConverter(), new BoolConverter() } }) ?? [];
    }

    private static readonly Lazy<List<AspectInfo>> EnglishAspects = new(() => ReadCatalog<AspectInfo>("Aspects", "enUS"));

    private static string ChineseAffixLabel(AffixInfo entry)
    {
        // Without a roll, omit the unit or multiplier left by the numeric placeholder.
        var label = entry.DescriptionClean;
        if (entry.Description.StartsWith("# 点") && label.StartsWith("点")) return label[1..];
        if (entry.Description.StartsWith("+# 至") && label.StartsWith("至")) return label[1..] + "等级";
        if (entry.Description.StartsWith("x#") && label.StartsWith("x ")) return label[2..];
        return label;
    }

    private static string TranslateExtra(string text)
    {
        const string prefix = "Set Count To ";
        if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
            D2CoreCatalogCache.TryGetCharmSet(text[prefix.Length..]) is { } set)
            return $"{set.Name} · 套装件数 +1";
        if (text.StartsWith("Aspect ", StringComparison.OrdinalIgnoreCase))
        {
            static string Key(string name) => Regex.Replace(name, @"[^a-zA-Z]", "");
            var key = Key(text[7..]);
            var source = EnglishAspects.Value.FirstOrDefault(a => Key(a.Name).Equals(key, StringComparison.OrdinalIgnoreCase));
            if (source != null && ChineseGear.Value.Aspects.FirstOrDefault(a =>
                a.IdName == source.IdName || a.IdNameList.Intersect(source.IdNameList).Any()) is { } aspect)
                return aspect.Name.EndsWith("威能") ? aspect.Name : aspect.Name + "威能";
        }
        return text switch
        {
            "Primary Core Stat" => "主要属性",
            "Wand" => "魔杖",
            "Tal Rasha's Threefold Way: Mana When A Mastery Skill Is Triggered" => "塔·拉夏的三重道法 · 触发精通技能时恢复法力",
            _ => text
        };
    }

    private (string Name, string Description, string Icon, string Rarity, List<object> Affixes)
        DescribeGear(ImportedGear gear, string slotDisplay, SlotDiagnosticReport? diag)
    {
        bool chinese = _settingsManager.Settings.SelectedAppLanguage.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
        var uniques = chinese ? ChineseGear.Value.Uniques : _affixManager.Uniques;
        var aspects = chinese ? ChineseGear.Value.Aspects : _affixManager.Aspects;
        var affixes = chinese ? ChineseGear.Value.Affixes : _affixManager.Affixes;
        var unique = gear.Unique ? uniques.FirstOrDefault(u => Matches(u.IdName, u.IdNameList, gear.Id)) : null;
        var aspect = !gear.Unique ? aspects.FirstOrDefault(a => Matches(a.IdName, a.IdNameList, gear.Id)) : null;
        string name = unique?.Name ?? aspect?.Name ?? string.Empty;
        if (string.IsNullOrWhiteSpace(name)) name = string.IsNullOrWhiteSpace(gear.OriginalName) ? slotDisplay : gear.OriginalName;
        else if (chinese && aspect != null && !name.EndsWith("威能")) name += "威能";
        var originalUnique = chinese ? gear.OriginalName switch
        {
            "Raiment of the Infinite" => "无限法衣",
            "Esu's Heirloom" => "艾苏的传家宝",
            _ => null
        } : null;
        if (originalUnique != null) name = originalUnique;
        var itemIds = unique?.IdNameItem?.Split(';', StringSplitOptions.RemoveEmptyEntries) ?? [];
        var iconId = itemIds.FirstOrDefault(id => id == gear.Id) ??
            itemIds.FirstOrDefault(id => !id.StartsWith("Talisman_", StringComparison.OrdinalIgnoreCase));
        string icon = iconId == null ? string.Empty :
            D2CoreAssetCache.ResolveWebAssetUrl("uniqueItem", iconId, D2CoreAssetCache.GetUniqueItemUrl(iconId));
        var rows = gear.Modifiers.Select(mod =>
        {
            var entry = affixes.FirstOrDefault(a => a.IdName == mod.Id);
            // Catalogs group equivalent IDs differently in different locales.
            foreach (var id in mod.Id.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                if (entry != null) break;
                entry = affixes.FirstOrDefault(a => a.IdNameList.Contains(id));
            }
            var label = string.IsNullOrWhiteSpace(entry?.DescriptionClean) ? mod.OriginalText : entry.DescriptionClean;
            if (chinese) label = string.IsNullOrWhiteSpace(entry?.DescriptionClean)
                ? TranslateExtra(mod.OriginalText) : ChineseAffixLabel(entry);
            bool matched = mod.Id.Length > 0 && diag?.EquippedItem?.Affixes.Any(a => a.Id == mod.Id) == true;
            return (object)new
            {
                label, value = (string?)null, greater = mod.Greater, tempered = mod.Tempered,
                masterworkTier = 0, matched, missing = diag?.EquippedItem != null && !matched
            };
        }).ToList();
        var description = originalUnique != null
            ? D2CoreCatalogCache.ItemEffect(gear.Id, true, false).Effect
            : unique?.Description ?? aspect?.Description ?? string.Empty;
        return (name, description, icon,
            unique?.MagicType == 4 ? "mythic" : gear.Unique ? "unique" : "legendary", rows);

        static bool Matches(string key, List<string> aliases, string id) =>
            id.Length > 0 && (key == id || id.Split(';').Any(aliases.Contains));
    }
}
