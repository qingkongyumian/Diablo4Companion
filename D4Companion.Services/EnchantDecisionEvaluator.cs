using D4Companion.Constants;
using D4Companion.Entities;
using D4Companion.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;

namespace D4Companion.Services
{
    public sealed record EnchantDecisionAdvice(
        bool ShouldShow,
        bool IsReadyKeep,
        int TargetLineIndex,
        int PoolSize,
        double PerRerollChancePercent,
        string OverlayBanner);

    /// <summary>
    /// Phase 4.11 #6: Live Occultist Enchant / Tempering On-Screen Decision Hint.
    /// Correctly excludes tempered lines (both via ItemAffixAreas.AffixType and dot-affixes_temper* names)
    /// and infers player class index from active preset to report accurate slot enchant odds.
    /// </summary>
    public static class EnchantDecisionEvaluator
    {
        public static EnchantDecisionAdvice Evaluate(
            ItemTooltipDescriptor? tooltip,
            IAffixManager? affixManager,
            AffixPreset? activePreset,
            bool isChinese)
        {
            if (tooltip == null || affixManager == null || activePreset == null ||
                tooltip.IsUniqueItem || tooltip.HasUnclassifiedAffixes || string.IsNullOrWhiteSpace(tooltip.ItemType))
            {
                return new EnchantDecisionAdvice(false, false, -1, 0, 0, string.Empty);
            }

            string lowerType = tooltip.ItemType.ToLowerInvariant();
            if (lowerType.Contains("sigil") || lowerType.Contains("rune"))
                return new EnchantDecisionAdvice(false, false, -1, 0, 0, string.Empty);

            int totalAffixes = tooltip.OcrResultAffixes.Count;
            if (totalAffixes < 2)
                return new EnchantDecisionAdvice(false, false, -1, 0, 0, string.Empty);

            var matchedIndices = tooltip.TrackedAffixIndices;
            int nonTemperedCount = 0;
            int nonTemperedHits = 0;
            bool hasTemperedLines = false;
            int firstMissLine = -1;

            for (int i = 0; i < totalAffixes; i++)
            {
                int areaIndex = tooltip.OcrResultAffixes[i].AreaIndex;
                if (IsImplicitAffix(tooltip, areaIndex))
                    continue;
                bool isTempered = IsTemperedAffix(tooltip, areaIndex);
                if (isTempered)
                {
                    hasTemperedLines = true;
                    continue;
                }

                nonTemperedCount++;
                if (matchedIndices.Contains(areaIndex))
                    nonTemperedHits++;
                else if (firstMissLine < 0)
                    firstMissLine = areaIndex;
            }

            if (nonTemperedCount < 2)
                return new EnchantDecisionAdvice(false, false, -1, 0, 0, string.Empty);

            if (nonTemperedHits == nonTemperedCount)
            {
                string readyText = hasTemperedLines
                    ? (isChinese ? "🔥 基础词缀已全中 · 直接精造拉满即可！" : "🔥 Base affixes complete — ready to Masterwork!")
                    : (isChinese ? "🔥 词缀已齐（基础全中）· 建议先回火防砖后再精造！" : "🔥 Base affixes complete — Temper first before Masterworking!");
                return new EnchantDecisionAdvice(true, true, -1, 0, 100.0, readyText);
            }

            if (nonTemperedHits == nonTemperedCount - 1 && firstMissLine >= 0)
            {
                var allAffixes = affixManager.Affixes?.ToList() ?? new List<AffixInfo>();
                int classIndex = InferClassIndex(activePreset, allAffixes);
                var pool = EnchantPoolService.QueryPool(allAffixes, tooltip.ItemType, classIndex, string.Empty, isChinese);
                int poolSize = pool.EnchantableAffixes.Count;
                double chance = poolSize > 0 ? Math.Round(pool.ApproximatePerRollChancePercent, 1) : 0;

                string tip = poolSize > 0
                    ? (isChinese
                        ? $"🔥 差 1 条毕业：去秘术师洗第 {firstMissLine + 1} 条（池 {poolSize} 条 · 单洗出目标约 {chance:F1}%）"
                        : $"🔥 1 roll from BiS: Enchant line #{firstMissLine + 1} (Pool {poolSize} · ~{chance:F1}%/roll)")
                    : (isChinese
                        ? $"🔥 差 1 条毕业：去秘术师洗第 {firstMissLine + 1} 条"
                        : $"🔥 1 roll from BiS: Enchant line #{firstMissLine + 1}");

                return new EnchantDecisionAdvice(true, false, firstMissLine, poolSize, chance, tip);
            }

            return new EnchantDecisionAdvice(false, false, -1, 0, 0, string.Empty);
        }

        internal static bool IsTemperedAffix(ItemTooltipDescriptor tooltip, int index)
        {
            if (index >= 0 && index < tooltip.ItemAffixAreas.Count &&
                string.Equals(tooltip.ItemAffixAreas[index].AffixType, AffixTypeConstants.Tempered, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            if (index >= 0 && index < tooltip.ItemAffixLocations.Count)
            {
                string name = tooltip.ItemAffixLocations[index].Name ?? string.Empty;
                if (name.Contains("_temper", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("tempered", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        internal static bool IsGreaterAffix(ItemTooltipDescriptor tooltip, int index)
        {
            if (index >= 0 && index < tooltip.ItemAffixAreas.Count &&
                string.Equals(tooltip.ItemAffixAreas[index].AffixType, AffixTypeConstants.Greater, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            if (index >= 0 && index < tooltip.ItemAffixLocations.Count)
            {
                string name = tooltip.ItemAffixLocations[index].Name ?? string.Empty;
                if (name.Contains("greater", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        internal static bool IsImplicitAffix(ItemTooltipDescriptor tooltip, int index)
        {
            if (index >= 0 && index < tooltip.ItemAffixAreas.Count &&
                string.Equals(tooltip.ItemAffixAreas[index].AffixType, AffixTypeConstants.Implicit, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            return false;
        }

        private static int InferClassIndex(AffixPreset preset, List<AffixInfo> allAffixes)
        {
            if (preset.ItemAffixes.Count == 0 || allAffixes.Count == 0)
                return -1;

            // Count class-specific affix hits across the 8 class indices [0..7]
            int[] scores = new int[8];
            var byId = new Dictionary<string, AffixInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in allAffixes)
            {
                if (!string.IsNullOrWhiteSpace(a.IdName) && !byId.ContainsKey(a.IdName))
                    byId[a.IdName] = a;
            }

            foreach (var ia in preset.ItemAffixes)
            {
                if (string.IsNullOrWhiteSpace(ia.Id) || !byId.TryGetValue(ia.Id, out var info))
                    continue;
                if (info.AllowedForPlayerClass.Count < 8 || info.AllowedForPlayerClass.All(v => v == 1))
                    continue; // Skip universal affixes
                for (int c = 0; c < 8; c++)
                {
                    if (info.AllowedForPlayerClass[c] == 1) scores[c]++;
                }
            }

            int bestIdx = -1;
            int bestScore = 0;
            for (int c = 0; c < 8; c++)
            {
                if (scores[c] > bestScore) { bestScore = scores[c]; bestIdx = c; }
            }
            return bestScore > 0 ? bestIdx : -1;
        }
    }
}
