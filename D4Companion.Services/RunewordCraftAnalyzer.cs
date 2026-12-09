using D4Companion.Entities;
using D4Companion.Interfaces;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace D4Companion.Services
{
    public enum RuneDisposition
    {
        KeepForActiveBuild,
        KeepMetaRuneword,
        MissingTarget,
        SafeForThreeToOneCraft
    }

    public sealed record RuneCraftEntry(
        string RuneId,
        string DisplayName,
        string RoleTag,
        int OwnedCount,
        RuneDisposition Disposition,
        string DispositionLabel,
        string AdviceText);

    public sealed record RunewordCraftReport(
        int TotalTrackedRunes,
        int OwnedTrackedRunes,
        int MissingTrackedRunes,
        int SafeCraftableCopies,
        int ThreeToOneBatches,
        IReadOnlyList<RuneCraftEntry> Entries);

    /// <summary>
    /// Phase 4.11 #8: Runeword Gap & Jeweler 3-to-1 Craft Scanner.
    /// Compares active BD tracked runes + curated meta runewords against user-owned rune counts
    /// and flags which surplus runes are safe to transmute 3-to-1 at the Jeweler for Legendary runes.
    /// </summary>
    public sealed class RunewordCraftAnalyzer
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        // Top universal meta runes players should avoid accidentally burning in 3-to-1 crafts
        private static readonly HashSet<string> MetaRuneTokens = new(StringComparer.OrdinalIgnoreCase)
        {
            "Bac", "Kry", "Lith", "Tec", "Poc", "Que", "Cir", "Ceh",
            "Igni", "Xan", "Ohm", "Eom", "Tam", "Yul", "Jah", "Vex", "Xol", "Ahu", "Qax", "Nagu"
        };

        private readonly object _sync = new();
        private readonly string _inventoryPath;
        private Dictionary<string, int> _ownedCounts = new(StringComparer.OrdinalIgnoreCase);

        public RunewordCraftAnalyzer(string? inventoryPath = null)
        {
            _inventoryPath = string.IsNullOrWhiteSpace(inventoryPath)
                ? Path.Combine("Config", "RuneInventory.json")
                : inventoryPath;
            Load();
        }

        public int GetOwnedCount(string runeId)
        {
            lock (_sync) return _ownedCounts.TryGetValue(runeId, out int c) ? c : 0;
        }

        public void SetOwnedCount(string runeId, int count)
        {
            lock (_sync)
            {
                if (count <= 0) _ownedCounts.Remove(runeId);
                else _ownedCounts[runeId] = count;
            }
            Save();
        }

        public RunewordCraftReport Analyze(IAffixManager affixManager, AffixPreset? activePreset, bool isChinese)
        {
            Dictionary<string, int> owned;
            lock (_sync) owned = new Dictionary<string, int>(_ownedCounts, StringComparer.OrdinalIgnoreCase);

            var trackedIds = activePreset?.ItemRunes
                .Select(r => r.Id)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .ToHashSet(StringComparer.OrdinalIgnoreCase) ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var catalog = affixManager.Runes ?? new List<RuneInfo>();
            var entries = new List<RuneCraftEntry>();

            int ownedTracked = 0;
            int missingTracked = 0;
            int safeCopies = 0;

            foreach (var rune in catalog)
            {
                if (string.IsNullOrWhiteSpace(rune.IdName)) continue;

                int count = owned.TryGetValue(rune.IdName, out int c) ? c : 0;
                bool isTracked = trackedIds.Contains(rune.IdName);
                bool isMeta = MetaRuneTokens.Any(tok =>
                    rune.IdName.Contains("_" + tok, StringComparison.OrdinalIgnoreCase) ||
                    rune.Name.Equals(tok, StringComparison.OrdinalIgnoreCase) ||
                    rune.IdName.EndsWith(tok, StringComparison.OrdinalIgnoreCase));

                bool isCondition = rune.RuneType.Equals("condition", StringComparison.OrdinalIgnoreCase);
                string role = isCondition
                    ? (isChinese ? "仪祭（触发条件）" : "Ritual")
                    : (isChinese ? "祈愿（触发效果）" : "Invocation");

                RuneDisposition disp;
                string label;
                string advice;

                if (isTracked)
                {
                    if (count > 0)
                    {
                        ownedTracked++;
                        disp = RuneDisposition.KeepForActiveBuild;
                        label = isChinese ? "核心留用（当前 BD）" : "Keep (Active BD)";
                        advice = count > 2
                            ? (isChinese ? $"留 1–2 颗自用，多出 {count - 2} 颗可交易或合橙" : $"Keep 1-2, {count - 2} surplus")
                            : (isChinese ? "当前流派必带符文，请锁仓勿合" : "Required by active build — do NOT transmute");
                    }
                    else
                    {
                        missingTracked++;
                        disp = RuneDisposition.MissingTarget;
                        label = isChinese ? "缺口待刷（当前 BD）" : "Missing Target";
                        advice = isChinese ? "建议刷地底城（符文贡品）或用多余蓝/黄符文去珠宝匠 3 合 1 赌出" : "Farm Kurast Undercity or 3-to-1 craft";
                    }
                }
                else if (isMeta)
                {
                    disp = RuneDisposition.KeepMetaRuneword;
                    label = isChinese ? "全职业热门（建议留/卖）" : "Meta Rune (Keep/Sell)";
                    advice = isChinese ? "热门符文之语刚需，市场高价，不要随便 3 合 1 销毁" : "High trade value across meta builds";
                }
                else
                {
                    disp = RuneDisposition.SafeForThreeToOneCraft;
                    label = isChinese ? "可 3 合 1 消耗" : "Safe for 3-to-1";
                    advice = count >= 3
                        ? (isChinese ? $"已有 {count} 颗，可立刻合 {count / 3} 次冲击高阶符文！" : $"Have {count} — craft {count / 3}x now!")
                        : (isChinese ? "非核心符文，攒满 3 颗直接去珠宝匠 3 合 1" : "Surplus — save 3 for Jeweler 3-to-1");
                    safeCopies += count;
                }

                string display = string.IsNullOrWhiteSpace(rune.Name) ? rune.IdName : rune.Name;
                entries.Add(new RuneCraftEntry(rune.IdName, display, role, count, disp, label, advice));
            }

            var ordered = entries
                .OrderBy(e => e.Disposition switch
                {
                    RuneDisposition.MissingTarget => 0,
                    RuneDisposition.KeepForActiveBuild => 1,
                    RuneDisposition.SafeForThreeToOneCraft when e.OwnedCount >= 3 => 2,
                    RuneDisposition.KeepMetaRuneword => 3,
                    _ => 4
                })
                .ThenByDescending(e => e.OwnedCount)
                .ThenBy(e => e.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return new RunewordCraftReport(
                trackedIds.Count,
                ownedTracked,
                missingTracked,
                safeCopies,
                safeCopies / 3,
                ordered);
        }

        private void Load()
        {
            lock (_sync)
            {
                if (!File.Exists(_inventoryPath)) { _ownedCounts = new(StringComparer.OrdinalIgnoreCase); return; }
                try
                {
                    var loaded = JsonSerializer.Deserialize<Dictionary<string, int>>(File.ReadAllText(_inventoryPath), JsonOptions);
                    _ownedCounts = loaded != null
                        ? new Dictionary<string, int>(loaded, StringComparer.OrdinalIgnoreCase)
                        : new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                }
                catch
                {
                    _ownedCounts = new(StringComparer.OrdinalIgnoreCase);
                }
            }
        }

        private void Save()
        {
            string json;
            lock (_sync) json = JsonSerializer.Serialize(_ownedCounts, JsonOptions);
            try
            {
                string full = Path.GetFullPath(_inventoryPath);
                string? dir = Path.GetDirectoryName(full);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string tmp = $"{full}.{Guid.NewGuid():N}.tmp";
                File.WriteAllText(tmp, json);
                File.Move(tmp, full, overwrite: true);
            }
            catch { }
        }
    }
}
