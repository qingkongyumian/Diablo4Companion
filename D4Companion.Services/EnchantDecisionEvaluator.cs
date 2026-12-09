using D4Companion.Entities;
using D4Companion.Interfaces;
using System;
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
    /// Computes exact slot pool size, single-reroll hit probability, and which non-target affix line to roll
    /// right on the hovered tooltip overlay without switching away from the game.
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
                tooltip.IsUniqueItem || string.IsNullOrWhiteSpace(tooltip.ItemType))
            {
                return new EnchantDecisionAdvice(false, false, -1, 0, 0, string.Empty);
            }

            string lowerType = tooltip.ItemType.ToLowerInvariant();
            if (lowerType.Contains("sigil") || lowerType.Contains("rune"))
                return new EnchantDecisionAdvice(false, false, -1, 0, 0, string.Empty);

            int totalAffixes = tooltip.OcrResultAffixes.Count;
            if (totalAffixes < 2)
                return new EnchantDecisionAdvice(false, false, -1, 0, 0, string.Empty);

            var matchedIndices = tooltip.ItemAffixes.Select(t => t.Item1).ToHashSet();
            int nonTemperedCount = 0;
            int nonTemperedHits = 0;
            int firstMissLine = -1;

            for (int i = 0; i < totalAffixes; i++)
            {
                bool isTempered = i < tooltip.ItemAffixLocations.Count &&
                                  tooltip.ItemAffixLocations[i].Name.Contains("tempered", StringComparison.OrdinalIgnoreCase);
                if (isTempered) continue;

                nonTemperedCount++;
                if (matchedIndices.Contains(i))
                    nonTemperedHits++;
                else if (firstMissLine < 0)
                    firstMissLine = i;
            }

            if (nonTemperedCount < 2)
                return new EnchantDecisionAdvice(false, false, -1, 0, 0, string.Empty);

            // Only surface live Occultist decision hint when item is either BiS-ready (all base lines hit)
            // OR 1 reroll away from completing the base lines (the exact moment players stand at the Occultist!)
            if (nonTemperedHits == nonTemperedCount)
            {
                string readyText = isChinese
                    ? "🔥 词缀已齐（基础全中）· 建议直接回火防砖后再精造！"
                    : "🔥 Base affixes complete — Temper first before Masterworking!";
                return new EnchantDecisionAdvice(true, true, -1, 0, 100.0, readyText);
            }

            if (nonTemperedHits == nonTemperedCount - 1 && firstMissLine >= 0)
            {
                var pool = EnchantPoolService.QueryPool(affixManager.Affixes, tooltip.ItemType, -1, string.Empty, isChinese);
                int poolSize = Math.Max(1, pool.EnchantableAffixes.Count);
                double chance = pool.EnchantableAffixes.Count > 0
                    ? Math.Round(pool.ApproximatePerRollChancePercent, 1)
                    : 2.5;
                string tip = isChinese
                    ? $"🔥 差 1 条毕业：去秘术师洗第 {firstMissLine + 1} 条（池 {poolSize} 条 · 单洗出目标约 {chance:F1}%）"
                    : $"🔥 1 roll from BiS: Enchant line #{firstMissLine + 1} (Pool {poolSize} · ~{chance:F1}%/roll)";
                return new EnchantDecisionAdvice(true, false, firstMissLine, poolSize, chance, tip);
            }

            return new EnchantDecisionAdvice(false, false, -1, 0, 0, string.Empty);
        }
    }
}
