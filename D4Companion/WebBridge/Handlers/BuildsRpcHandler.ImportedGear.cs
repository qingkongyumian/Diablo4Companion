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

    // Historical SNOs in the pre-3.0 catalogs (390835f6^). Their _x2
    // replacements have different powers. Do not substitute current rolls or rules.
    internal static string? LegacyAspectName(string sno, bool chinese) => sno switch
    {
        "578784" => chinese ? "惩戒之威能（旧版）" : "Aspect of Retribution (legacy)",
        "578858" => chinese ? "寒冰炼金师的威能（旧版）" : "Icy Alchemist's Aspect (legacy)",
        _ => null
    };

    private static string ChineseAffixLabel(AffixInfo entry)
    {
        // Without a roll, omit the unit or multiplier left by the numeric placeholder.
        var label = entry.DescriptionClean;
        if ((entry.Description.StartsWith("# 点") || entry.Description.StartsWith("+# 点")) && label.StartsWith("点")) return label[1..];
        if (entry.Description.StartsWith("+# 至") && label.StartsWith("至")) return label[1..] + "等级";
        if (entry.Description.StartsWith("x#") && label.StartsWith("x ")) return label[2..];
        return label;
    }

    internal static string? FormatImportedValue(string? value, string? template)
    {
        // Only a single unambiguous numeric placeholder can supply the unit.
        if (string.IsNullOrWhiteSpace(value) || string.IsNullOrEmpty(template) ||
            value.EndsWith('%') || template.Count(c => c == '#') != 1) return value;
        return template.Contains("#%") ? value + "%" : value;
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

    internal static string ResolveImportedIcon(ImportedGear gear, string icon)
    {
        // Retain the offline cache. Only accept the item's own CDN path from imported JSON.
        if (!gear.Unique || icon.StartsWith("https://assets.d4c.local/", StringComparison.Ordinal) ||
            string.IsNullOrEmpty(gear.SourceIconUrl) || !Regex.IsMatch(gear.SourceItemId, @"\A[a-z0-9-]+\z"))
            return icon;

        var expected = $"https://cdn.mobalytics.gg/assets/diablo-4/icons/uniqueitems/{gear.SourceItemId}.webp";
        return gear.SourceIconUrl == expected || gear.SourceIconUrl == expected + "?v1" ? gear.SourceIconUrl : icon;
    }

    internal static string FormatImportedEffect(string template, string catalogEffect, bool chinese)
    {
        // A catalog range describes the item, never an actual roll on the author's gear.
        var effect = chinese && !string.IsNullOrWhiteSpace(catalogEffect) &&
            (template.Length == 0 || template.Contains('#')) ? catalogEffect : template;
        // The catalog's dynamic "current bonus" needs live character stats.
        if (chinese)
            effect = Regex.Replace(effect, @"(当前加成[：:])\s*-\[[\d.]+ - [\d.]+\]%", "$1 数值未提供");
        return effect.Replace("#", chinese ? "（数值未提供）" : "(value unavailable)");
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
        if (!gear.Unique && aspect == null)
            name = LegacyAspectName(gear.SourceAspectId, chinese) ?? name;
        var originalUnique = chinese ? gear.OriginalName switch
        {
            "Raiment of the Infinite" => "无限法衣",
            "Esu's Heirloom" => "艾苏的传家宝",
            _ => null
        } : null;
        if (originalUnique != null) name = originalUnique;
        var itemIds = unique?.IdNameItem?.Split(';', StringSplitOptions.RemoveEmptyEntries) ?? [];
        var sourceIds = gear.Id.Split(';', StringSplitOptions.RemoveEmptyEntries);
        var iconId = sourceIds.FirstOrDefault(id => itemIds.Contains(id) &&
            !id.StartsWith("Talisman_", StringComparison.OrdinalIgnoreCase)) ??
            itemIds.FirstOrDefault(id => !id.StartsWith("Talisman_", StringComparison.OrdinalIgnoreCase));
        string icon = iconId == null ? string.Empty :
            D2CoreAssetCache.ResolveWebAssetUrl("uniqueItem", iconId, D2CoreAssetCache.GetUniqueItemUrl(iconId));
        icon = ResolveImportedIcon(gear, icon);
        var rows = gear.Modifiers.Select(mod =>
        {
            // InfinityBuilds preserves the exact affix in the slug. A combined English
            // ID can cover both a flat value and a percentage in the Chinese catalog.
            var sourceId = mod.OriginalText.StartsWith("affix-", StringComparison.OrdinalIgnoreCase)
                ? mod.OriginalText[6..].Replace('-', '_') : null;
            var entry = sourceId == null ? null :
                affixes.FirstOrDefault(a => a.IdNameList.Contains(sourceId, StringComparer.OrdinalIgnoreCase));
            entry ??= affixes.FirstOrDefault(a => a.IdName == mod.Id);
            // Catalogs group equivalent IDs differently in different locales.
            foreach (var id in mod.Id.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                if (entry != null) break;
                entry = affixes.FirstOrDefault(a => a.IdNameList.Contains(id));
            }
            var label = string.IsNullOrWhiteSpace(entry?.DescriptionClean) ? mod.OriginalText : entry.DescriptionClean;
            if (chinese) label = string.IsNullOrWhiteSpace(entry?.DescriptionClean)
                ? TranslateExtra(mod.OriginalText) : ChineseAffixLabel(entry);
            // Older Maxroll profiles include the unique power in explicits.
            if (unique != null && mod.Id.Length == 0 && unique.IdSnoList.Contains(mod.OriginalText) &&
                unique.IdNameItemList.Contains(gear.SourceItemId))
                label = chinese ? $"暗金效果 · {unique.Name}" : $"Unique power · {unique.Name}";
            bool matched = mod.Id.Length > 0 && diag?.EquippedItem?.Affixes.Any(a => a.Id == mod.Id) == true;
            return (object)new
            {
                label, value = FormatImportedValue(mod.Value, entry?.Description), greater = mod.Greater, tempered = mod.Tempered,
                masterworkTier = 0, matched, missing = diag?.EquippedItem != null && !matched
            };
        }).ToList();
        var template = originalUnique != null ? string.Empty : unique?.Description ?? aspect?.Description ?? string.Empty;
        var catalogEffect = string.Empty;
        if (chinese && (template.Length == 0 || template.Contains('#')))
        {
            foreach (var id in sourceIds)
            {
                var key = gear.Unique || id.StartsWith("Affix_", StringComparison.OrdinalIgnoreCase) ? id : "Affix_" + id;
                catalogEffect = D2CoreCatalogCache.ItemEffect(key, gear.Unique, false).Effect;
                if (catalogEffect.Length > 0) break;
            }
        }
        var description = FormatImportedEffect(template, catalogEffect, chinese);
        return (name, description, icon,
            unique?.MagicType == 4 ? "mythic" : gear.Unique ? "unique" : "legendary", rows);

        static bool Matches(string key, List<string> aliases, string id) =>
            id.Length > 0 && (key == id || id.Split(';').Any(aliases.Contains));
    }
}
