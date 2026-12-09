using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace D4Companion.Services
{
    /// <summary>
    /// Formats clean valuation summaries and builds Diablo.trade / D2Core Market search URLs (P1-4).
    /// </summary>
    public static class TradeMarketHelper
    {
        public static string FormatItemSummary(string? itemType, string? itemPower, string? affixesText, bool isChinese)
        {
            string type = string.IsNullOrWhiteSpace(itemType) ? (isChinese ? "未识别部位" : "Unknown Item") : itemType.Trim();
            string power = string.IsNullOrWhiteSpace(itemPower) ? string.Empty : itemPower.Trim();
            var lines = (affixesText ?? string.Empty)
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Trim())
                .Where(l => l.Length > 0)
                .ToList();

            var sb = new StringBuilder();
            if (isChinese)
            {
                sb.Append($"【{type}】");
                if (!string.IsNullOrEmpty(power))
                    sb.Append($" 装等 {power}");
                sb.AppendLine();
            }
            else
            {
                sb.Append($"[{type}]");
                if (!string.IsNullOrEmpty(power))
                    sb.Append($" IP {power}");
                sb.AppendLine();
            }

            foreach (string line in lines)
            {
                sb.AppendLine($"- {line}");
            }

            return sb.ToString().TrimEnd();
        }

        public static string BuildDiabloTradeUrl(string? itemType)
        {
            string slug = NormalizeDiabloTradeType(itemType);
            return string.IsNullOrEmpty(slug)
                ? "https://diablo.trade/listings/items"
                : $"https://diablo.trade/listings/items?itemType={Uri.EscapeDataString(slug)}";
        }

        public static string BuildD2CoreMarketUrl(string? keyword)
        {
            string q = (keyword ?? string.Empty).Trim();
            return string.IsNullOrEmpty(q)
                ? "https://www.d2core.com/d4/market"
                : $"https://www.d2core.com/d4/market?search={Uri.EscapeDataString(q)}";
        }

        private static string NormalizeDiabloTradeType(string? itemType) => (itemType ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "helm" or "头盔" => "helm",
            "chest" or "胸甲" => "chest armor",
            "gloves" or "手套" => "gloves",
            "pants" or "护腿" => "pants",
            "boots" or "靴子" => "boots",
            "amulet" or "项链" => "amulet",
            "ring" or "戒指" => "ring",
            "weapon" or "武器" => "weapon",
            "offhand" or "副手" => "offhand",
            _ => string.Empty
        };
    }
}
