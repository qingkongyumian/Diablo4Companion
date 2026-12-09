using CommunityToolkit.Mvvm.Messaging;
using D4Companion.Entities;
using D4Companion.Messages;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace D4Companion.Services
{
    public sealed class CrossClassRadarDocument
    {
        public string Version { get; set; } = "local";
        public List<CrossClassValueRule> Rules { get; set; } = new();
    }

    public sealed class CrossClassValueRule
    {
        public string Id { get; set; } = string.Empty;
        public string Slot { get; set; } = "any";
        public string HotClassesZh { get; set; } = string.Empty;
        public string HotClassesEn { get; set; } = string.Empty;
        public string TitleZh { get; set; } = string.Empty;
        public string TitleEn { get; set; } = string.Empty;
        public List<string> RequiredAffixTokens { get; set; } = new();
        public List<string> KeywordHints { get; set; } = new();
        public int MinMatches { get; set; } = 2;
        public string MarketTierZh { get; set; } = string.Empty;
        public string MarketTierEn { get; set; } = string.Empty;
    }

    public sealed record CrossClassValueHit(
        string RuleId,
        string Title,
        string HotClasses,
        string MarketTier,
        int MatchedAffixCount,
        int GreaterAffixCount,
        string OverlayBadge);

    /// <summary>
    /// Phase 4.10 #1: Cross-Class High-Value Trade Base Radar.
    /// Prevents players from salvaging multi-GA / BiS gear rolled for OTHER classes.
    /// Cloud-syncable via Data/ValuableCrossClassAffixes.json.
    /// </summary>
    public sealed class CrossClassValueRadar
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly object _sync = new();
        private readonly string _dataDir;
        private CrossClassRadarDocument _doc = new();

        public string Version { get { lock (_sync) return _doc.Version; } }
        public int RuleCount { get { lock (_sync) return _doc.Rules.Count; } }

        public CrossClassValueRadar(string? dataDirectory = null)
        {
            _dataDir = string.IsNullOrWhiteSpace(dataDirectory)
                ? Path.Combine(AppContext.BaseDirectory, "Data")
                : dataDirectory;
            Reload();

            WeakReferenceMessenger.Default.Register<RemoteDataSyncedMessage>(this, (_, m) =>
            {
                if (m.AnyFileUpdated) Reload();
            });
        }

        public void Reload()
        {
            string path = Path.Combine(_dataDir, "ValuableCrossClassAffixes.json");
            if (!File.Exists(path))
            {
                string rel = Path.Combine("Data", "ValuableCrossClassAffixes.json");
                if (File.Exists(rel)) path = rel;
            }

            if (!File.Exists(path))
            {
                lock (_sync) _doc = new CrossClassRadarDocument();
                return;
            }

            try
            {
                var loaded = JsonSerializer.Deserialize<CrossClassRadarDocument>(File.ReadAllText(path), JsonOptions);
                lock (_sync) _doc = loaded ?? new CrossClassRadarDocument();
            }
            catch
            {
                lock (_sync) _doc = new CrossClassRadarDocument();
            }
        }

        public CrossClassValueHit? Evaluate(ItemTooltipDescriptor? tooltip, bool isChinese)
        {
            if (tooltip == null || string.IsNullOrWhiteSpace(tooltip.ItemType))
                return null;
            if (tooltip.IsUniqueItem || tooltip.OcrResultAffixes == null || tooltip.OcrResultAffixes.Count < 2)
                return null;

            // Skip Sigils / Runes
            string itemType = tooltip.ItemType.ToLowerInvariant();
            if (itemType.Contains("sigil") || itemType.Contains("rune"))
                return null;

            List<CrossClassValueRule> rules;
            lock (_sync) rules = _doc.Rules.ToList();

            string normalizedSlot = NormalizeSlot(itemType);
            int gaCount = tooltip.ItemAffixLocations.Count(a =>
                a.Name.Contains("greater", StringComparison.OrdinalIgnoreCase));

            CrossClassValueHit? best = null;
            int bestScore = 0;

            foreach (var rule in rules)
            {
                if (!string.Equals(rule.Slot, "any", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(rule.Slot, normalizedSlot, StringComparison.OrdinalIgnoreCase))
                    continue;

                var matchedIndices = new HashSet<int>();
                for (int i = 0; i < tooltip.OcrResultAffixes.Count; i++)
                {
                    var ocr = tooltip.OcrResultAffixes[i].OcrResult;
                    if (MatchesRuleAffix(ocr.AffixId, ocr.TextClean, ocr.Text, rule))
                    {
                        matchedIndices.Add(i);
                    }
                }

                // Require either >= MinMatches high-value affixes, OR (>= 2 GA with at least 2 matches)
                int needed = Math.Max(2, rule.MinMatches);
                if (matchedIndices.Count < needed)
                    continue;

                int score = matchedIndices.Count * 20 + gaCount * 15 + (rule.Slot == "any" ? 0 : 10);
                if (score > bestScore)
                {
                    bestScore = score;
                    string hot = isChinese ? rule.HotClassesZh : rule.HotClassesEn;
                    string title = isChinese ? rule.TitleZh : rule.TitleEn;
                    string tier = isChinese ? rule.MarketTierZh : rule.MarketTierEn;
                    string gaTag = gaCount > 0 ? (isChinese ? $"[{gaCount}太古] " : $"[{gaCount}GA] ") : string.Empty;
                    string badge = isChinese
                        ? $"💰 {gaTag}跨职业值钱胚子 · {hot}（别拆！）"
                        : $"💰 {gaTag}Valuable Trade Base · {hot} (Keep!)";
                    best = new CrossClassValueHit(rule.Id, title, hot, tier, matchedIndices.Count, gaCount, badge);
                }
            }

            return best;
        }

        private static bool MatchesRuleAffix(string affixId, string textClean, string rawText, CrossClassValueRule rule)
        {
            if (!string.IsNullOrWhiteSpace(affixId))
            {
                foreach (string token in rule.RequiredAffixTokens)
                {
                    if (affixId.Contains(token, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }

            string combined = (textClean ?? string.Empty) + " " + (rawText ?? string.Empty);
            if (!string.IsNullOrWhiteSpace(combined))
            {
                foreach (string kw in rule.KeywordHints)
                {
                    if (combined.Contains(kw, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }

            return false;
        }

        private static string NormalizeSlot(string itemType)
        {
            if (itemType.Contains("amulet") || itemType.Contains("护符")) return "amulet";
            if (itemType.Contains("ring") || itemType.Contains("戒指")) return "ring";
            if (itemType.Contains("glove") || itemType.Contains("手")) return "gloves";
            if (itemType.Contains("helm") || itemType.Contains("头")) return "helm";
            if (itemType.Contains("boot") || itemType.Contains("鞋") || itemType.Contains("靴")) return "boots";
            if (itemType.Contains("offhand") || itemType.Contains("focus") || itemType.Contains("shield") || itemType.Contains("副手") || itemType.Contains("盾")) return "offhand";
            if (itemType.Contains("chest") || itemType.Contains("胸")) return "chest";
            if (itemType.Contains("pant") || itemType.Contains("腿") || itemType.Contains("裤")) return "pants";
            return "weapon";
        }
    }
}
