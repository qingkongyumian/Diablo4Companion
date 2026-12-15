using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Text.Json;

namespace D4Companion.Helpers;

public static partial class D2CoreCatalogCache
{
    private sealed record RollBand(int Power, double Min, double Max, bool Decimal, bool IgnoreModifiers, bool ScaleFirst, bool Skill, bool Floor);
    private static volatile Dictionary<string, RollBand[]> _rolls = new();
    private static volatile Dictionary<string, (string Effect, string Flavor)> _aspects = new();
    private static volatile Dictionary<string, (string Effect, string Flavor)> _uniques = new();

    private static void ParseRolls(string json)
    {
        using var doc = JsonDocument.Parse(json);
        doc.RootElement.TryGetProperty("attributeFormulas", out var formulas);
        var rolls = new Dictionary<string, RollBand[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in doc.RootElement.GetProperty("affix").EnumerateArray())
        {
            if (!entry.TryGetProperty("effectList", out var list) || list.ValueKind != JsonValueKind.Array) continue;
            bool decimals = ReadString(entry, "descTpl").Contains("|1%", StringComparison.Ordinal);
            bool ignore = false, first = false;
            if (entry.TryGetProperty("attributes", out var attributes) && attributes.ValueKind == JsonValueKind.Array)
            {
                foreach (var attr in attributes.EnumerateArray())
                    ignore |= attr.TryGetProperty("ignoreModifiers", out var flag) && flag.ValueKind == JsonValueKind.True;
                if (attributes.GetArrayLength() > 0 && formulas.ValueKind == JsonValueKind.Object &&
                    formulas.TryGetProperty(ReadString(attributes[0], "formula"), out var rows) && rows.ValueKind == JsonValueKind.Array)
                    first = rows.EnumerateArray().Any(row => ReadString(row, "formula").Contains("GetTotalAffixBonus", StringComparison.Ordinal));
            }
            bool skill = entry.TryGetProperty("skill", out var sk) && sk.ValueKind == JsonValueKind.True;
            bool floor = entry.TryGetProperty("int", out var integer) && integer.ValueKind == JsonValueKind.True;
            var bands = new List<RollBand>();
            foreach (var row in list.EnumerateArray())
            {
                if (row.TryGetProperty("ipower", out var ip) && ip.ValueKind == JsonValueKind.Number && ip.TryGetInt32(out int power)
                    && row.TryGetProperty("min", out var lo) && lo.ValueKind == JsonValueKind.Number
                    && row.TryGetProperty("max", out var hi) && hi.ValueKind == JsonValueKind.Number)
                    bands.Add(new(power, lo.GetDouble(), hi.GetDouble(), decimals, ignore, first, skill, floor));
            }
            rolls[ReadString(entry, "key")] = bands.OrderByDescending(b => b.Power).ToArray();
        }
        _rolls = rolls;
    }

    internal static double AffixMultiplier(double quality, bool greater, int tier) =>
        1 + Math.Max(0, quality) / 100 + (greater ? 0.25 : 0) + Math.Clamp(tier, 0, 3) * 0.5;

    private static string ToFixed(double value, int digits)
    {
        // JS rounds ties away from zero. A binary float is exactly halfway
        // between decimal steps only when value * 2^(digits+1) is an odd integer.
        if (double.IsOddInteger(Math.ScaleB(value, digits + 1)))
            value = Math.Round(value, digits, MidpointRounding.AwayFromZero);
        return value.ToString($"F{digits}", CultureInfo.InvariantCulture);
    }

    internal static string FormatRollNumber(double raw, bool modified, bool range, bool floor, bool percent, bool decimals)
    {
        // D2Core normalizes only the modified item value before applying display units.
        if (modified && !range)
            raw = double.Parse(ToFixed(raw, 5), CultureInfo.InvariantCulture);
        if (floor) raw = Math.Floor(raw);
        if (percent) raw *= 100;
        if (!decimals)
            return Math.Round(raw, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture);

        string text = ToFixed(raw, 1);
        return !range && text.EndsWith(".0", StringComparison.Ordinal) ? text[..^2] : text;
    }

    internal static (string Value, string Range) FormatRoll(string key, int power, double value,
        double multiplier, bool percent, bool useMaximum, bool twoHanded)
    {
        EnsureInitialized();
        _rolls.TryGetValue(key, out var bands);
        var band = bands?.FirstOrDefault(b => b.Power <= power);
        double factor = twoHanded ? 2 : 1;
        bool decimals = band?.Decimal ?? percent;
        string Format(double raw, bool range)
        {
            if (band?.ScaleFirst == true && multiplier != 1) raw = Math.Floor(raw * multiplier + 0.5);
            if (band?.IgnoreModifiers != true) raw *= multiplier;
            if (band?.Skill == true) raw = Math.Floor(raw + 0.5);
            return FormatRollNumber(raw, multiplier != 1, range, band?.Floor == true, percent, decimals);
        }
        string number = Format(useMaximum && band != null ? band.Max * factor : value, false);
        if (band == null || band.Min >= band.Max) return (number, "");
        return (number, $"[{Format(band.Min * factor, true)} - {Format(band.Max * factor, true)}]" + (percent ? "%" : ""));
    }

    internal static string FormatItemEffect(string raw, bool mythic)
    {
        // Upgrade random rolls on converted uniques only. Durations, stack caps
        // and native mythic effects are already final in the catalog.
        if (mythic && raw.Contains("{c_unique}", StringComparison.Ordinal))
            raw = Regex.Replace(raw, @"\{c_random\}\[?([\d.,]+)(?:\s*-\s*([\d.,]+))?\]?", match =>
            {
                string high = match.Groups[2].Success ? match.Groups[2].Value : match.Groups[1].Value;
                return decimal.TryParse(high, NumberStyles.Number, CultureInfo.InvariantCulture, out var max)
                    ? Math.Round(max * 1.3m, 1, MidpointRounding.AwayFromZero).ToString("0.#", CultureInfo.InvariantCulture)
                    : match.Value;
            });
        return D4TagRegex().Replace(raw, "").Trim();
    }

    private static void ParseItemEffects(string json, bool unique)
    {
        using var doc = JsonDocument.Parse(json);
        var map = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            if (!item.TryGetProperty("affixesDesc", out var desc)) continue;
            if (desc.ValueKind == JsonValueKind.Array) desc = desc.EnumerateArray().LastOrDefault();
            if (desc.ValueKind != JsonValueKind.String) continue;
            string effect = desc.GetString() ?? "";
            string flavor = D4TagRegex().Replace(ReadString(item, "flavor"), "").Trim();
            map[ReadString(item, "key")] = (effect, flavor);
            string oldKey = ReadString(item, "oldKey");
            if (oldKey.Length > 0) map.TryAdd(oldKey, (effect, flavor));
        }
        if (unique) _uniques = map;
        else _aspects = map;
    }

    internal static (string Effect, string Flavor) ItemEffect(string? key, bool unique, bool mythic)
    {
        EnsureInitialized();
        return key != null && (unique ? _uniques : _aspects).TryGetValue(key, out var item)
            ? (FormatItemEffect(item.Effect, mythic), item.Flavor) : (string.Empty, string.Empty);
    }
}
