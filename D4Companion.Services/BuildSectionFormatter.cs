using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace D4Companion.Services;

/// <summary>
/// Formats raw D2Core BuildSections (Charms, Skills, WarPlans) into readable Chinese descriptions
/// while keeping raw data untouched for exact validation and serialization.
/// </summary>
public static partial class BuildSectionFormatter
{
    private static readonly Dictionary<string, string> ClassLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["barb"] = "野蛮人",
        ["barbarian"] = "野蛮人",
        ["druid"] = "德鲁伊",
        ["necro"] = "死灵",
        ["necromancer"] = "死灵",
        ["paladin"] = "圣骑士",
        ["rogue"] = "游侠",
        ["sorc"] = "巫师",
        ["sorcerer"] = "巫师",
        ["spiritborn"] = "灵巫",
        ["warlock"] = "术士"
    };

    [GeneratedRegex(@"^(?<id>\d+)\s*×\s*(?<rank>\d+)$")]
    private static partial Regex NodeRankRegex();

    public static string FormatSection(int pageIndex, string? raw) => pageIndex switch
    {
        0 => FormatCharms(raw),
        1 => FormatSkills(raw),
        3 => FormatWarPlans(raw),
        _ => raw ?? string.Empty
    };

    public static string FormatCharms(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        var lines = raw.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var formatted = new List<string>(lines.Length);
        foreach (string line in lines)
        {
            string s = line
                .Replace("Talisman_Seal_Unique", "暗金封印", StringComparison.OrdinalIgnoreCase)
                .Replace("Talisman_Seal_Legendary", "传奇封印", StringComparison.OrdinalIgnoreCase)
                .Replace("Talisman_Seal_Rare", "稀有封印", StringComparison.OrdinalIgnoreCase)
                .Replace("Talisman_Seal_Magic", "魔法封印", StringComparison.OrdinalIgnoreCase)
                .Replace("Talisman_Charm_Unique", "暗金护身符", StringComparison.OrdinalIgnoreCase)
                .Replace("Talisman_Charm_Legendary", "传奇护身符", StringComparison.OrdinalIgnoreCase)
                .Replace("Talisman_Charm_Rare", "稀有护身符", StringComparison.OrdinalIgnoreCase)
                .Replace("Talisman_Charm_Magic", "魔法护身符", StringComparison.OrdinalIgnoreCase);

            s = Regex.Replace(s, @"Talisman_(?:Seal|Charm)Affix_(?:Set_)?(?:PreTorment_|Torment_)?(?:Generic_\d+_|[A-Za-z]+_)?", string.Empty);
            s = Regex.Replace(s, @"(?<=[a-z0-9])([A-Z])", " $1");
            s = Regex.Replace(s, @"\b0\.(?<dec>\d+)\b", match =>
            {
                if (double.TryParse("0." + match.Groups["dec"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double v)
                    && v is > 0 and < 1)
                    return $"{v * 100:0.#}%";
                return match.Value;
            });
            formatted.Add(s.Replace('_', ' ').Trim());
        }
        return string.Join("\n", formatted);
    }

    public static string FormatSkills(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        var lines = raw.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var formatted = new List<string>(lines.Length);
        foreach (string line in lines)
        {
            if (line.Contains(" · ", StringComparison.Ordinal))
            {
                var parts = line.Split(" · ", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                    .Select(FormatSkillToken);
                formatted.Add("被动/分支：" + string.Join(" · ", parts));
            }
            else
            {
                formatted.Add(FormatSkillToken(line));
            }
        }
        return string.Join("\n", formatted);
    }

    public static string FormatWarPlans(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        var lines = raw.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var formatted = new List<string>(lines.Length);
        foreach (string line in lines)
        {
            var segments = line.Split(" · ", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length == 0) continue;

            string treeKey = segments[0];
            var guide = WarPlanGuide.Trees.FirstOrDefault(t => string.Equals(t.Key, treeKey, StringComparison.Ordinal));
            string treeLabel = guide?.Name ?? treeKey;

            if (segments.Length == 1)
            {
                formatted.Add(treeLabel);
                continue;
            }

            var nodeLabels = new List<string>(segments.Length - 1);
            foreach (string seg in segments.Skip(1))
            {
                var match = NodeRankRegex().Match(seg);
                if (match.Success && int.TryParse(match.Groups["id"].Value, out int nodeId))
                {
                    string display = WarPlanPath.GetNodeDisplayName(treeKey, nodeId);
                    nodeLabels.Add($"{display} ×{match.Groups["rank"].Value}");
                }
                else
                {
                    nodeLabels.Add(seg);
                }
            }
            formatted.Add($"{treeLabel}：{string.Join(" · ", nodeLabels)}");
        }
        return string.Join("\n", formatted);
    }

    private static string FormatSkillToken(string token)
    {
        string result = token.Trim();
        foreach (var (prefix, label) in ClassLabels)
        {
            if (result.StartsWith(prefix + "_", StringComparison.OrdinalIgnoreCase))
            {
                result = $"[{label}] " + result[(prefix.Length + 1)..];
                break;
            }
        }
        return result.Replace('_', ' ');
    }
}
