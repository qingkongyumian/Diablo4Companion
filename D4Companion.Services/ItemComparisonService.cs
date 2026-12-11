using CommunityToolkit.Mvvm.Messaging;
using D4Companion.Entities;
using D4Companion.Messages;
using System;
using System.Collections.Generic;
using System.Linq;

namespace D4Companion.Services
{
    public enum CompareCaptureMode
    {
        Idle,
        CaptureA,
        CaptureB,
        AutoAlternate
    }

    public sealed record ComparedAffixLine(
        string AffixId,
        string DisplayText,
        double Value,
        bool IsTargetMatch,
        bool IsGreater,
        bool IsTempered,
        bool IsImplicit = false);

    public sealed record ComparedItemSlot(
        string ItemType,
        int ItemPower,
        bool IsUnique,
        List<ComparedAffixLine> Affixes,
        DateTimeOffset CapturedAt);

    public sealed record ItemComparisonVerdict(
        double ScoreA,
        double ScoreB,
        double DeltaPercent,
        string WinnerKey,
        string Headline,
        string DetailReason,
        string EnchantTip);

    /// <summary>
    /// Phase 4.10 #2: Side-by-Side Item Comparison (Keep A vs Keep B) weighted against active BD preset.
    /// Hardened: dynamically re-evaluates against active preset (including IsAnyType), detects real tempered
    /// lines (dot-affixes_temper* / AffixTypeConstants.Tempered), prefers rolling non-GA misses over GA misses,
    /// suppresses enchant tips on Uniques, and synchronizes all slot reads under _sync.
    /// </summary>
    public sealed class ItemComparisonService : IDisposable
    {
        private readonly object _sync = new();
        private CompareCaptureMode _mode = CompareCaptureMode.Idle;
        private bool _nextAutoIsA = true;
        private string _lastSig = string.Empty;
        private ComparedItemSlot? _slotA;
        private ComparedItemSlot? _slotB;

        public ComparedItemSlot? SlotA { get { lock (_sync) return _slotA; } }
        public ComparedItemSlot? SlotB { get { lock (_sync) return _slotB; } }
        public CompareCaptureMode CaptureMode { get { lock (_sync) return _mode; } }

        public event EventHandler? ComparisonUpdated;

        public ItemComparisonService()
        {
            WeakReferenceMessenger.Default.Register<TooltipDataReadyMessage>(this, OnTooltipReady);
        }

        public void SetCaptureMode(CompareCaptureMode mode)
        {
            lock (_sync)
            {
                if (_mode != mode)
                    _lastSig = string.Empty;
                _mode = mode;
                if (mode == CompareCaptureMode.AutoAlternate)
                    _nextAutoIsA = _slotA == null;
            }
            ComparisonUpdated?.Invoke(this, EventArgs.Empty);
        }

        public void SwapSlots()
        {
            lock (_sync) (_slotA, _slotB) = (_slotB, _slotA);
            ComparisonUpdated?.Invoke(this, EventArgs.Empty);
        }

        public void Clear()
        {
            lock (_sync)
            {
                _slotA = null;
                _slotB = null;
                _lastSig = string.Empty;
                _nextAutoIsA = true;
            }
            ComparisonUpdated?.Invoke(this, EventArgs.Empty);
        }

        public void SetSlotForTest(bool isSlotA, ComparedItemSlot slot)
        {
            lock (_sync)
            {
                if (isSlotA) _slotA = slot;
                else _slotB = slot;
            }
            ComparisonUpdated?.Invoke(this, EventArgs.Empty);
        }

        public static bool IsAffixMatchingPreset(ComparedAffixLine af, string itemType, AffixPreset? preset)
        {
            if (preset == null) return af.IsTargetMatch;
            if (string.IsNullOrWhiteSpace(af.AffixId)) return af.IsTargetMatch;

            return preset.ItemAffixes.Any(a =>
                string.Equals(a.Id, af.AffixId, StringComparison.OrdinalIgnoreCase) &&
                (a.IsAnyType || string.IsNullOrWhiteSpace(itemType) || string.Equals(a.Type, itemType, StringComparison.OrdinalIgnoreCase)) &&
                a.IsImplicit == af.IsImplicit &&
                (a.IsTempered == af.IsTempered || (a.IsTempered && af.IsGreater)));
        }

        public ItemComparisonVerdict Compare(AffixPreset? activePreset, bool isChinese)
        {
            ComparedItemSlot? a;
            ComparedItemSlot? b;
            lock (_sync) { a = _slotA; b = _slotB; }

            if (a == null && b == null)
            {
                return new ItemComparisonVerdict(0, 0, 0, "None",
                    isChinese ? "等待采集装备 A 与装备 B" : "Waiting for Item A and Item B",
                    isChinese ? "点击「开始悬停对比采集」，在游戏里依次把鼠标移到两件装备上即可自动锁定并算分。" : "Click Start Capture and hover Item A then Item B in-game.",
                    string.Empty);
            }
            if (a == null || b == null)
            {
                return new ItemComparisonVerdict(
                    a != null ? ScoreItem(a, activePreset).Score : 0,
                    b != null ? ScoreItem(b, activePreset).Score : 0,
                    0, "Pending",
                    isChinese ? (a != null ? "已锁定装备 A，请悬停装备 B" : "已锁定装备 B，请悬停装备 A")
                              : (a != null ? "Item A locked — hover Item B" : "Item B locked — hover Item A"),
                    isChinese ? "两件都采集完毕后会自动计算 BD 权重差值与洗词缀建议。" : "Hover the second item to compute the full diff.",
                    string.Empty);
            }

            var evalA = ScoreItem(a, activePreset);
            var evalB = ScoreItem(b, activePreset);

            double baseMax = Math.Max(1.0, Math.Max(evalA.Score, evalB.Score));
            double diff = evalA.Score - evalB.Score;
            double deltaPct = Math.Round(Math.Abs(diff) * 100.0 / baseMax, 1);

            string winner = Math.Abs(diff) < 1.5 ? "Tie" : (diff > 0 ? "A" : "B");
            bool pickB = winner == "B" || (winner == "Tie" && evalB.Score > evalA.Score);
            var winnerSlot = pickB ? b : a;
            var winnerEval = pickB ? evalB : evalA;
            string winnerLabel = pickB ? "B" : "A";

            string headline = winner switch
            {
                "A" => isChinese ? $"推荐留【装备 A】（综合领先 +{deltaPct:F1}%）" : $"Keep Item A (+{deltaPct:F1}% higher)",
                "B" => isChinese ? $"推荐留【装备 B】（综合领先 +{deltaPct:F1}%）" : $"Keep Item B (+{deltaPct:F1}% higher)",
                _ => isChinese ? "两件综合评分非常接近（差距 < 1.5%）" : "Near tie (< 1.5% difference)"
            };

            string detail = isChinese
                ? $"装备 A：{evalA.Score:F1} 分（命中 {evalA.TargetHits} 条 · {evalA.GaCount} 太古 · 装等 {a.ItemPower}）  vs  装备 B：{evalB.Score:F1} 分（命中 {evalB.TargetHits} 条 · {evalB.GaCount} 太古 · 装等 {b.ItemPower}）"
                : $"Item A: {evalA.Score:F1} ({evalA.TargetHits} hits, {evalA.GaCount} GA, IP {a.ItemPower}) vs Item B: {evalB.Score:F1} ({evalB.TargetHits} hits, {evalB.GaCount} GA, IP {b.ItemPower})";

            string enchantTip;
            if (winnerSlot.IsUnique)
            {
                enchantTip = isChinese
                    ? $"提示：【装备 {winnerLabel}】为暗金装备（不可附魔/回火），直接按太古与特效数值择优精造即可。"
                    : $"Note: Item {winnerLabel} is a Unique (cannot enchant/temper) — masterwork the higher-roll unique power.";
            }
            else if (winnerEval.WeakestNonTargetIndex >= 0)
            {
                enchantTip = isChinese
                    ? $"洗词缀建议：留【装备 {winnerLabel}】，去秘术师洗掉第 {winnerEval.WeakestNonTargetIndex + 1} 条非目标词缀「{winnerEval.WeakestNonTargetLabel}」。"
                    : $"Reroll tip: Keep Item {winnerLabel} and enchant line #{winnerEval.WeakestNonTargetIndex + 1} ({winnerEval.WeakestNonTargetLabel}).";
            }
            else
            {
                enchantTip = isChinese
                    ? "基础词缀已全部命中目标 BD，直接回火防砖后精造即可！"
                    : "All base affixes already match target BD — ready to temper & masterwork!";
            }

            return new ItemComparisonVerdict(evalA.Score, evalB.Score, deltaPct, winner, headline, detail, enchantTip);
        }

        private sealed record ItemEval(double Score, int TargetHits, int GaCount, int WeakestNonTargetIndex, string WeakestNonTargetLabel);

        private static ItemEval ScoreItem(ComparedItemSlot item, AffixPreset? preset)
        {
            double score = 0;
            int hits = 0;
            int gaCount = 0;
            int weakestNonGaIdx = -1;
            string weakestNonGaLabel = string.Empty;
            int weakestGaIdx = -1;
            string weakestGaLabel = string.Empty;

            score += Math.Clamp(item.ItemPower / 800.0, 0, 1.1) * 15.0;

            for (int i = 0; i < item.Affixes.Count; i++)
            {
                var af = item.Affixes[i];
                bool isHit = IsAffixMatchingPreset(af, item.ItemType, preset);
                if (af.IsGreater) gaCount++;

                if (isHit)
                {
                    hits++;
                    score += af.IsGreater ? 32.0 : (af.IsTempered ? 18.0 : 22.0);
                    // Subtle normalized numeric tie-breaker (bounded so flat +1000 Life doesn't drown out +8% CDR)
                    if (af.Value > 0)
                        score += Math.Min(3.0, Math.Log10(af.Value + 1) * 1.1);
                }
                else
                {
                    score += af.IsGreater ? 4.0 : 1.0;
                    if (!af.IsTempered)
                    {
                        if (!af.IsGreater && weakestNonGaIdx < 0)
                        {
                            weakestNonGaIdx = i;
                            weakestNonGaLabel = af.DisplayText;
                        }
                        else if (af.IsGreater && weakestGaIdx < 0)
                        {
                            weakestGaIdx = i;
                            weakestGaLabel = af.DisplayText;
                        }
                    }
                }
            }

            // Always prefer rolling away a non-GA miss over a GA miss
            int weakestIdx = weakestNonGaIdx >= 0 ? weakestNonGaIdx : weakestGaIdx;
            string weakestLabel = weakestNonGaIdx >= 0 ? weakestNonGaLabel : weakestGaLabel;
            return new ItemEval(Math.Round(score, 1), hits, gaCount, weakestIdx, weakestLabel);
        }

        private void OnTooltipReady(object recipient, TooltipDataReadyMessage message)
        {
            var tooltip = message.Value?.Tooltip;
            if (tooltip == null || tooltip.HasUnclassifiedAffixes || string.IsNullOrWhiteSpace(tooltip.ItemType) || tooltip.OcrResultAffixes.Count == 0)
                return;

            CompareCaptureMode mode;
            lock (_sync) mode = _mode;
            if (mode == CompareCaptureMode.Idle) return;

            string sig = $"{tooltip.ItemType}|{tooltip.ItemPower}|{string.Join(",", tooltip.OcrResultAffixes.Select(a => $"{a.OcrResult.AffixId}:{a.OcrResult.TextValue}"))}";
            lock (_sync)
            {
                if (_mode == CompareCaptureMode.Idle || sig == _lastSig) return;
                _lastSig = sig;
            }

            var matchedIndices = tooltip.TrackedAffixIndices;
            var lines = new List<ComparedAffixLine>();
            for (int i = 0; i < tooltip.OcrResultAffixes.Count; i++)
            {
                var ocr = tooltip.OcrResultAffixes[i].OcrResult;
                int areaIndex = tooltip.OcrResultAffixes[i].AreaIndex;
                bool isGa = EnchantDecisionEvaluator.IsGreaterAffix(tooltip, areaIndex);
                bool isTempered = EnchantDecisionEvaluator.IsTemperedAffix(tooltip, areaIndex);
                bool isImplicit = EnchantDecisionEvaluator.IsImplicitAffix(tooltip, areaIndex);
                lines.Add(new ComparedAffixLine(
                    ocr.AffixId,
                    string.IsNullOrWhiteSpace(ocr.TextClean) ? ocr.Text : ocr.TextClean,
                    ocr.TextValue,
                    matchedIndices.Contains(areaIndex),
                    isGa,
                    isTempered,
                    isImplicit));
            }

            var slot = new ComparedItemSlot(tooltip.ItemType, tooltip.ItemPower, tooltip.IsUniqueItem, lines, DateTimeOffset.Now);

            lock (_sync)
            {
                if (_mode == CompareCaptureMode.CaptureA)
                {
                    _slotA = slot;
                    _mode = CompareCaptureMode.Idle;
                }
                else if (_mode == CompareCaptureMode.CaptureB)
                {
                    _slotB = slot;
                    _mode = CompareCaptureMode.Idle;
                }
                else if (_mode == CompareCaptureMode.AutoAlternate)
                {
                    if (_nextAutoIsA) _slotA = slot;
                    else _slotB = slot;
                    _nextAutoIsA = !_nextAutoIsA;
                }
            }

            ComparisonUpdated?.Invoke(this, EventArgs.Empty);
        }

        public void Dispose()
        {
            WeakReferenceMessenger.Default.UnregisterAll(this);
        }
    }
}
