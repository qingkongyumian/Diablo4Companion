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
    /// Hardened against false positives: skips items already matching player's active BD, skips low-IP/tempered/implicit
    /// lines, matches exact semicolon-split sub-IDs (never substring "Life"/"Block" inside unrelated affixes),
    /// and properly classifies offhand/totem/2H slots before gloves.
    /// </summary>
    public sealed class CrossClassValueRadar : IDisposable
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

        public CrossClassValueHit? Evaluate(ItemTooltipDescriptor? tooltip, bool isChinese, int minActiveBuildMatches = 2)
        {
            if (tooltip == null || string.IsNullOrWhiteSpace(tooltip.ItemType))
                return null;
            if (tooltip.IsUniqueItem || tooltip.OcrResultAffixes == null || tooltip.OcrResultAffixes.Count < 2)
                return null;

            // Only trade-worthy endgame items (IP >= 750 when IP is recognized)
            if (tooltip.ItemPower > 0 && tooltip.ItemPower < 750)
                return null;

            // Never fire "Cross-Class" badge on an item that ALREADY matches the player's own active build
            if (tooltip.TrackedAffixIndices.Count >= Math.Max(2, minActiveBuildMatches))
                return null;
            if (!string.IsNullOrWhiteSpace(tooltip.ItemAspect.Id))
                return null;

            string itemType = tooltip.ItemType.ToLowerInvariant();
            if (itemType.Contains("sigil") || itemType.Contains("rune"))
                return null;

            List<CrossClassValueRule> rules;
            lock (_sync) rules = _doc.Rules.ToList();

            string normalizedSlot = NormalizeSlot(itemType);
            int gaCount = 0;
            for (int i = 0; i < tooltip.OcrResultAffixes.Count; i++)
            {
                if (!EnchantDecisionEvaluator.IsTemperedAffix(tooltip, i) &&
                    !EnchantDecisionEvaluator.IsImplicitAffix(tooltip, i) &&
                    EnchantDecisionEvaluator.IsGreaterAffix(tooltip, i))
                {
                    gaCount++;
                }
            }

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
                    // Skip Tempered and Implicit lines — only tradeable base affixes count!
                    if (EnchantDecisionEvaluator.IsTemperedAffix(tooltip, i) ||
                        EnchantDecisionEvaluator.IsImplicitAffix(tooltip, i))
                        continue;

                    var ocr = tooltip.OcrResultAffixes[i].OcrResult;
                    if (MatchesRuleAffix(ocr.AffixId, ocr.TextClean, ocr.Text, rule))
                    {
                        matchedIndices.Add(i);
                    }
                }

                // Relax 3-affix rules to 2 matches when item has >= 2 Greater Affixes (guaranteed multi-GA trade value)
                int needed = gaCount >= 2 ? Math.Min(Math.Max(2, rule.MinMatches), 2) : Math.Max(2, rule.MinMatches);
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
            // 1. Exact semicolon-split sub-ID matching (eliminates substring false positives like "Life" inside "LifeRegen" or "CoreStats_All")
            if (!string.IsNullOrWhiteSpace(affixId))
            {
                var subIds = affixId.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                foreach (string token in rule.RequiredAffixTokens)
                {
                    if (token.EndsWith("_", StringComparison.Ordinal))
                    {
                        if (subIds.Any(id => id.StartsWith(token, StringComparison.OrdinalIgnoreCase)))
                            return true;
                    }
                    else
                    {
                        if (subIds.Any(id => id.Equals(token, StringComparison.OrdinalIgnoreCase)))
                            return true;
                    }
                }
                // AffixId was mapped cleanly by OCR — do NOT fall through to fuzzy keyword hints (prevents false positives!)
                return false;
            }

            // 2. Keyword fallback ONLY when OCR failed to map a structured AffixId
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
            // Check offhand / totem / 2H weapons BEFORE "手" so "副手" & "双手" are never misclassified as "gloves"!
            if (itemType.Contains("offhand") || itemType.Contains("focus") || itemType.Contains("shield") ||
                itemType.Contains("totem") || itemType.Contains("副手") || itemType.Contains("盾") || itemType.Contains("图腾"))
                return "offhand";
            if (itemType.Contains("twohanded") || itemType.Contains("双手") || itemType.Contains("单手"))
                return "weapon";
            if (itemType.Contains("glove") || itemType.Contains("手套") || itemType.Contains("护手")) return "gloves";
            if (itemType.Contains("helm") || itemType.Contains("头")) return "helm";
            if (itemType.Contains("boot") || itemType.Contains("鞋") || itemType.Contains("靴")) return "boots";
            if (itemType.Contains("chest") || itemType.Contains("胸")) return "chest";
            if (itemType.Contains("pant") || itemType.Contains("腿") || itemType.Contains("裤")) return "pants";
            return "weapon";
        }

        public void Dispose()
        {
            WeakReferenceMessenger.Default.UnregisterAll(this);
        }
    }
}
