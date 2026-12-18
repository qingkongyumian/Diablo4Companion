using D4Companion.Constants;
using D4Companion.Entities;
using D4Companion.Interfaces;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace D4Companion.Services
{
    public enum SlotUpgradeStatus
    {
        Missing,
        CriticalGap,
        NeedsUniqueOrAspect,
        NeedsEnchant,
        Solid
    }

    public sealed record BossFarmSuggestion(
        string BossName,
        string Location,
        string Materials,
        IReadOnlyList<string> MissingUniqueNames);

    public sealed record SlotDiagnosticReport(
        string SlotKey,
        string SlotDisplayName,
        string BaseItemType,
        EquippedItemSnapshot? EquippedItem,
        SlotUpgradeStatus Status,
        string StatusLabel,
        int PriorityScore,
        int MatchedAffixCount,
        int TargetAffixCount,
        IReadOnlyList<string> MatchedAffixNames,
        IReadOnlyList<string> MissingAffixNames,
        IReadOnlyList<string> DisposableAffixNames,
        string ExpectedAspectOrUniqueName,
        bool AspectOrUniqueMatched,
        string TargetBossName,
        string TargetBossLocation,
        string TargetBossMaterials,
        double? EnchantPerRollChancePercent,
        int EnchantPoolSize,
        string RecommendedAction)
    {
        public string MatchFractionText => TargetAffixCount > 0
            ? $"{MatchedAffixCount}/{TargetAffixCount}"
            : (EquippedItem != null ? $"{EquippedItem.Affixes.Count}" : "0");

        public string PowerBadgeText => EquippedItem != null && EquippedItem.ItemPower > 0
            ? $"IP {EquippedItem.ItemPower}"
            : (EquippedItem != null ? "已录入" : "--");
    }

    public sealed record CharacterDiagnosticReport(
        string PresetName,
        int OverallReadinessPercent,
        int CapturedSlotCount,
        int ActiveSlotCount,
        SlotDiagnosticReport? WorstGapSlot,
        SlotDiagnosticReport? BestEnchantSlot,
        BossFarmSuggestion? PriorityBoss,
        IReadOnlyList<SlotDiagnosticReport> Slots)
    {
        public string FormatTextReport(bool isChinese)
        {
            var sb = new StringBuilder();
            if (isChinese)
            {
                sb.AppendLine($"【暗黑4 角色装备离线诊断报告】目标 BD：{PresetName}");
                sb.AppendLine($"整体成型度：{OverallReadinessPercent}%（已采集 {CapturedSlotCount}/{ActiveSlotCount} 个部位）");
                if (WorstGapSlot != null)
                    sb.AppendLine($"1. 最大短板（优先换件）：{WorstGapSlot.SlotDisplayName} — {WorstGapSlot.RecommendedAction}");
                if (BestEnchantSlot != null)
                    sb.AppendLine($"2. 秘术师洗词缀优先：{BestEnchantSlot.SlotDisplayName} — {BestEnchantSlot.RecommendedAction}");
                if (PriorityBoss != null)
                    sb.AppendLine($"3. 优先刷首领：{PriorityBoss.BossName}（{PriorityBoss.Location} · 门票：{PriorityBoss.Materials}）→ 缺：{string.Join("、", PriorityBoss.MissingUniqueNames)}");

                sb.AppendLine();
                sb.AppendLine("--- 各部位诊断明细（按紧急度排序） ---");
                foreach (var s in Slots)
                {
                    sb.AppendLine($"- [{s.StatusLabel}] {s.SlotDisplayName}（词缀 {s.MatchFractionText}）: {s.RecommendedAction}");
                }
            }
            else
            {
                sb.AppendLine($"[Diablo IV Offline Gear Diagnostic] Target Build: {PresetName}");
                sb.AppendLine($"Overall Readiness: {OverallReadinessPercent}% ({CapturedSlotCount}/{ActiveSlotCount} slots captured)");
                if (WorstGapSlot != null)
                    sb.AppendLine($"1. Biggest Gap: {WorstGapSlot.SlotDisplayName} — {WorstGapSlot.RecommendedAction}");
                if (BestEnchantSlot != null)
                    sb.AppendLine($"2. Top Occultist Reroll: {BestEnchantSlot.SlotDisplayName} — {BestEnchantSlot.RecommendedAction}");
                if (PriorityBoss != null)
                    sb.AppendLine($"3. Priority Boss Farm: {PriorityBoss.BossName} ({PriorityBoss.Location} · {PriorityBoss.Materials}) -> Missing: {string.Join(", ", PriorityBoss.MissingUniqueNames)}");

                sb.AppendLine();
                sb.AppendLine("--- Per-Slot Breakdown ---");
                foreach (var s in Slots)
                {
                    sb.AppendLine($"- [{s.StatusLabel}] {s.SlotDisplayName} ({s.MatchFractionText}): {s.RecommendedAction}");
                }
            }

            return sb.ToString().TrimEnd();
        }
    }

    /// <summary>
    /// Compares a local CharacterSnapshot against any target AffixPreset 100% offline,
    /// producing prioritized upgrade, Occultist enchant, and Boss farming recommendations.
    /// </summary>
    public static class CharacterUpgradeDiagnostics
    {
        private sealed record BossTableDoc(List<BossTableEntry>? Bosses);
        private sealed record BossTableEntry(
            string? English,
            string? Chinese,
            string? LocationEnglish,
            string? LocationChinese,
            string? MaterialsEnglish,
            string? MaterialsChinese,
            List<string>? Items);

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        public static CharacterDiagnosticReport Analyze(
            CharacterSnapshot snapshot,
            AffixPreset? targetPreset,
            IAffixManager? affixManager,
            bool isChinese,
            string? dataDirectory = null)
        {
            ArgumentNullException.ThrowIfNull(snapshot);

            string presetName = targetPreset?.Name ?? (isChinese ? "未选择目标 BD" : "No Target Build");
            var bossMap = LoadBossDropMap(dataDirectory ?? Path.Combine(AppContext.BaseDirectory, "Data"));

            // Determine all relevant gear slots (union of preset-targeted slots and captured slots)
            var activeSlots = BuildActiveSlotList(snapshot, targetPreset);

            var allAffixes = affixManager?.Affixes ?? new List<AffixInfo>();
            var alreadyEquippedUniques = new HashSet<string>(
                snapshot.Slots.Values
                    .Where(v => v.IsUnique && !string.IsNullOrWhiteSpace(v.AspectOrUniqueId))
                    .Select(v => v.AspectOrUniqueId),
                StringComparer.OrdinalIgnoreCase);

            var reports = new List<SlotDiagnosticReport>();
            var bossMissingUniques = new Dictionary<string, (BossTableEntry Boss, List<string> Items)>(StringComparer.OrdinalIgnoreCase);

            foreach (string slotKey in activeSlots)
            {
                string baseType = CharacterSnapshotService.BaseItemTypeForSlot(slotKey);
                string slotLabel = CharacterSnapshotService.GetSlotDisplayName(slotKey, isChinese);
                snapshot.Slots.TryGetValue(slotKey, out var equipped);

                var slotReport = EvaluateSlot(
                    slotKey,
                    slotLabel,
                    baseType,
                    equipped,
                    targetPreset,
                    affixManager,
                    allAffixes,
                    alreadyEquippedUniques,
                    bossMap,
                    bossMissingUniques,
                    isChinese);

                reports.Add(slotReport);
            }

            // Sort by PriorityScore descending (most urgent upgrade first), then canonical paperdoll order
            var ordered = reports
                .OrderByDescending(r => r.PriorityScore)
                .ThenBy(r => Array.IndexOf(CharacterSnapshotService.CanonicalSlotOrder, r.SlotKey))
                .ToList();

            int capturedCount = activeSlots.Count(s => snapshot.Slots.ContainsKey(s));
            int readiness = capturedCount == 0 || ordered.Count == 0
                ? 0
                : (int)Math.Round(ordered.Average(r => r.Status switch
                {
                    SlotUpgradeStatus.Solid => 100.0,
                    SlotUpgradeStatus.NeedsEnchant => 72.0,
                    SlotUpgradeStatus.NeedsUniqueOrAspect => 35.0,
                    SlotUpgradeStatus.CriticalGap => 20.0,
                    _ => 0.0
                }));

            var worstGap = ordered.FirstOrDefault(r => r.Status != SlotUpgradeStatus.Solid);
            var bestEnchant = ordered
                .Where(r => r.Status == SlotUpgradeStatus.NeedsEnchant)
                .OrderByDescending(r => r.EnchantPerRollChancePercent ?? 0)
                .ThenByDescending(r => r.PriorityScore)
                .FirstOrDefault();

            BossFarmSuggestion? priorityBoss = null;
            if (bossMissingUniques.Count > 0)
            {
                var top = bossMissingUniques.Values
                    .OrderByDescending(v => v.Items.Count)
                    .First();
                priorityBoss = new BossFarmSuggestion(
                    isChinese ? (top.Boss.Chinese ?? top.Boss.English ?? "") : (top.Boss.English ?? top.Boss.Chinese ?? ""),
                    isChinese ? (top.Boss.LocationChinese ?? top.Boss.LocationEnglish ?? "") : (top.Boss.LocationEnglish ?? top.Boss.LocationChinese ?? ""),
                    isChinese ? (top.Boss.MaterialsChinese ?? top.Boss.MaterialsEnglish ?? "") : (top.Boss.MaterialsEnglish ?? top.Boss.MaterialsChinese ?? ""),
                    top.Items.Distinct(StringComparer.OrdinalIgnoreCase).ToList());
            }

            return new CharacterDiagnosticReport(
                presetName,
                Math.Clamp(readiness, 0, 100),
                capturedCount,
                activeSlots.Count,
                worstGap,
                bestEnchant,
                priorityBoss,
                ordered);
        }

        private static List<string> BuildActiveSlotList(CharacterSnapshot snapshot, AffixPreset? preset)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (preset?.ImportedEquipment is { Count: > 0 } equipment)
                return equipment.Keys.Union(snapshot.Slots.Keys, StringComparer.OrdinalIgnoreCase).ToList();

            // Standard 8 core armor/jewelry slots always visible for paperdoll clarity
            foreach (var core in new[] { "helm", "chest", "gloves", "pants", "boots", "amulet", "ring1", "ring2", "weapon" })
            {
                set.Add(core);
            }

            if (preset != null)
            {
                foreach (var a in preset.ItemAffixes)
                {
                    AddSlotFromType(set, a.Type);
                }
                foreach (var a in preset.ItemAspects)
                {
                    AddSlotFromType(set, a.Type);
                }
                foreach (var u in preset.ItemUniques)
                {
                    string inferred = InferSlotFromUniqueId(u.Id);
                    if (!string.IsNullOrEmpty(inferred)) AddSlotFromType(set, inferred);
                }
            }

            foreach (var capturedSlot in snapshot.Slots.Keys)
            {
                set.Add(capturedSlot);
            }

            return CharacterSnapshotService.CanonicalSlotOrder
                .Where(s => set.Contains(s))
                .Concat(set.Where(s => !CharacterSnapshotService.CanonicalSlotOrder.Contains(s, StringComparer.OrdinalIgnoreCase)))
                .ToList();
        }

        private static void AddSlotFromType(HashSet<string> set, string? rawType)
        {
            if (string.IsNullOrWhiteSpace(rawType)) return;
            string t = CharacterSnapshotService.NormalizeItemType(rawType);
            if (t == ItemTypeConstants.Ring)
            {
                set.Add("ring1");
                set.Add("ring2");
            }
            else if (t is ItemTypeConstants.Helm or ItemTypeConstants.Chest or ItemTypeConstants.Gloves
                or ItemTypeConstants.Pants or ItemTypeConstants.Boots or ItemTypeConstants.Amulet
                or ItemTypeConstants.Weapon or ItemTypeConstants.Offhand or ItemTypeConstants.Ranged)
            {
                set.Add(t);
            }
        }

        private static SlotDiagnosticReport EvaluateSlot(
            string slotKey,
            string slotLabel,
            string baseType,
            EquippedItemSnapshot? equipped,
            AffixPreset? preset,
            IAffixManager? affixManager,
            List<AffixInfo> allAffixes,
            HashSet<string> alreadyEquippedUniques,
            Dictionary<string, BossTableEntry> bossMap,
            Dictionary<string, (BossTableEntry Boss, List<string> Items)> bossMissingUniques,
            bool isChinese)
        {
            // Target affixes for this slot from preset (excluding implicit/tempered for Occultist reroll comparison)
            var imported = preset?.ImportedEquipment?.GetValueOrDefault(slotKey);
            var targetAffixes = preset?.ItemAffixes
                .Where(a => !string.IsNullOrWhiteSpace(a.Id)
                    && (a.IsAnyType || string.Equals(a.Type, baseType, StringComparison.OrdinalIgnoreCase))
                    && !a.IsImplicit
                    && (imported == null || imported.Modifiers.Any(m => m.Id == a.Id)))
                .GroupBy(a => a.Id, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .ToList() ?? new List<ItemAffix>();

            // Target unique or aspect for this slot.
            // For twin slots (ring1/ring2), exclude uniques already worn on the sibling ring slot.
            var targetUniques = preset?.ItemUniques
                .Where(u => !string.IsNullOrWhiteSpace(u.Id) && (imported != null
                    ? imported.Unique && imported.Id == u.Id : MatchesUniqueSlot(u.Id, baseType)))
                .Where(u => !alreadyEquippedUniques.Contains(u.Id)
                    || string.Equals(equipped?.AspectOrUniqueId, u.Id, StringComparison.OrdinalIgnoreCase))
                .ToList() ?? new List<ItemAffix>();

            var targetAspects = preset?.ItemAspects
                .Where(a => imported == null || (!imported.Unique && imported.Id == a.Id))
                .Where(a => !string.IsNullOrWhiteSpace(a.Id)
                    && (a.IsAnyType || string.Equals(a.Type, baseType, StringComparison.OrdinalIgnoreCase)))
                .ToList() ?? new List<ItemAffix>();

            // Resolve expected Unique/Aspect name & boss info
            string expectedUniqueOrAspectId = targetUniques.FirstOrDefault()?.Id ?? targetAspects.FirstOrDefault()?.Id ?? string.Empty;
            bool expectsUnique = targetUniques.Count > 0;
            string expectedName = string.Empty;
            if (!string.IsNullOrWhiteSpace(expectedUniqueOrAspectId))
            {
                expectedName = expectsUnique
                    ? ResolveUniqueName(affixManager, expectedUniqueOrAspectId)
                    : ResolveAspectName(affixManager, expectedUniqueOrAspectId);
            }

            string bossName = string.Empty;
            string bossLocation = string.Empty;
            string bossMaterials = string.Empty;
            BossTableEntry? matchedBoss = null;

            foreach (var u in targetUniques)
            {
                if (bossMap.TryGetValue(u.Id, out var boss))
                {
                    matchedBoss = boss;
                    bossName = isChinese ? (boss.Chinese ?? boss.English ?? "") : (boss.English ?? boss.Chinese ?? "");
                    bossLocation = isChinese ? (boss.LocationChinese ?? boss.LocationEnglish ?? "") : (boss.LocationEnglish ?? boss.LocationChinese ?? "");
                    bossMaterials = isChinese ? (boss.MaterialsChinese ?? boss.MaterialsEnglish ?? "") : (boss.MaterialsEnglish ?? boss.MaterialsChinese ?? "");
                    break;
                }
            }

            // Case 1: Slot not yet captured in snapshot
            if (equipped == null)
            {
                bool hasTarget = targetAffixes.Count > 0 || expectsUnique || targetAspects.Count > 0;
                if (expectsUnique && matchedBoss != null)
                {
                    TrackBossMissing(bossMissingUniques, matchedBoss, expectedName);
                }

                string rec = !hasTarget
                    ? (isChinese ? "尚未录入该部位；当前 BD 未对此部位设限" : "Not captured yet; no strict targets in build")
                    : expectsUnique && !string.IsNullOrEmpty(bossName)
                        ? (isChinese
                            ? $"未录入 · 核心暗金【{expectedName}】可定向刷【{bossName}】（{bossLocation}，{bossMaterials}）"
                            : $"Not captured · Farm {bossName} ({bossLocation}, {bossMaterials}) for {expectedName}")
                        : (isChinese
                            ? $"未录入 · 请开启快照录制后在游戏内按 C 悬停此部位（目标 {targetAffixes.Count} 条词缀）"
                            : $"Not captured · Hover this slot in-game while recording ({targetAffixes.Count} target affixes)");

                return new SlotDiagnosticReport(
                    slotKey, slotLabel, baseType, null,
                    SlotUpgradeStatus.Missing,
                    isChinese ? "未录入" : "Missing",
                    hasTarget ? 60 : 10,
                    0, targetAffixes.Count,
                    Array.Empty<string>(),
                    targetAffixes.Select(a => ResolveAffixName(affixManager, a.Id)).ToList(),
                    Array.Empty<string>(),
                    expectedName, false,
                    bossName, bossLocation, bossMaterials,
                    null, 0, rec);
            }

            // Case 2: Slot is captured — evaluate aspect/unique and affixes
            bool aspectOrUniqueMatched = true;
            if (expectsUnique)
            {
                aspectOrUniqueMatched = targetUniques.Any(u =>
                    string.Equals(u.Id, equipped.AspectOrUniqueId, StringComparison.OrdinalIgnoreCase));
            }
            else if (targetAspects.Count > 0)
            {
                aspectOrUniqueMatched = targetAspects.Any(a =>
                    string.Equals(a.Id, equipped.AspectOrUniqueId, StringComparison.OrdinalIgnoreCase));
            }

            var equippedIds = new HashSet<string>(
                equipped.Affixes.Where(a => !string.IsNullOrWhiteSpace(a.Id)).Select(a => a.Id),
                StringComparer.OrdinalIgnoreCase);

            var matchedNames = new List<string>();
            var missingNormalAffixes = new List<ItemAffix>();
            var missingNames = new List<string>();

            foreach (var target in targetAffixes)
            {
                string name = ResolveAffixName(affixManager, target.Id);
                if (equippedIds.Contains(target.Id))
                {
                    matchedNames.Add(name);
                }
                else
                {
                    missingNames.Add(name);
                    if (!target.IsTempered)
                    {
                        missingNormalAffixes.Add(target);
                    }
                }
            }

            var targetIdSet = new HashSet<string>(targetAffixes.Select(a => a.Id), StringComparer.OrdinalIgnoreCase);
            var disposableNames = equipped.Affixes
                .Where(a => !a.IsImplicit && !a.IsTempered && !targetIdSet.Contains(a.Id))
                .Select(a => string.IsNullOrWhiteSpace(a.DisplayName) ? a.RawText : a.DisplayName)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .ToList();

            // Determine status, priority score, enchant odds, and actionable recommendation
            SlotUpgradeStatus status;
            string statusLabel;
            int priorityScore;
            double? enchantChance = null;
            int enchantPoolSize = 0;
            string recommendation;

            if (expectsUnique && !aspectOrUniqueMatched)
            {
                status = SlotUpgradeStatus.NeedsUniqueOrAspect;
                statusLabel = isChinese ? "缺核心暗金" : "Missing Unique";
                priorityScore = 95;
                if (matchedBoss != null)
                {
                    TrackBossMissing(bossMissingUniques, matchedBoss, expectedName);
                    recommendation = isChinese
                        ? $"优先换件：缺少核心暗金【{expectedName}】，推荐定向刷【{bossName}】（{bossLocation} · 门票：{bossMaterials}）"
                        : $"Priority replacement: Missing Unique [{expectedName}] — Farm {bossName} ({bossLocation} · {bossMaterials})";
                }
                else
                {
                    recommendation = isChinese
                        ? $"优先换件：缺少核心暗金【{expectedName}】，建议优先通过首领/世界掉落补齐"
                        : $"Priority replacement: Missing Unique [{expectedName}]";
                }
            }
            else if (targetAffixes.Count > 0 && missingNormalAffixes.Count == 1 && disposableNames.Count > 0 && !equipped.IsUnique)
            {
                status = SlotUpgradeStatus.NeedsEnchant;
                statusLabel = isChinese ? "可洗词缀" : "Enchant Ready";
                priorityScore = aspectOrUniqueMatched ? 55 : 70;

                if (allAffixes.Count > 0)
                {
                    var pool = EnchantPoolService.QueryPool(allAffixes, baseType, -1, null, isChinese);
                    enchantPoolSize = pool.EnchantableAffixes.Count;
                    if (enchantPoolSize > 0)
                        enchantChance = pool.ApproximatePerRollChancePercent;
                }

                string targetName = ResolveAffixName(affixManager, missingNormalAffixes[0].Id);
                string dropName = disposableNames[0];
                string oddsHint = enchantChance.HasValue
                    ? (isChinese ? $"（该部位附魔池 {enchantPoolSize} 选 1，单洗参考 {enchantChance.Value:F1}%）"
                                 : $" (Pool {enchantPoolSize}, ~{enchantChance.Value:F1}%/roll)")
                    : string.Empty;
                string aspectNote = !aspectOrUniqueMatched && !string.IsNullOrEmpty(expectedName)
                    ? (isChinese ? $"；并铭印威能【{expectedName}】" : $"; also imprint [{expectedName}]")
                    : string.Empty;

                recommendation = isChinese
                    ? $"去秘术师洗掉【{dropName}】，优先洗出【{targetName}】{oddsHint}{aspectNote}"
                    : $"At Occultist: reroll [{dropName}] -> [{targetName}]{oddsHint}{aspectNote}";
            }
            else if (targetAffixes.Count > 0 && matchedNames.Count < Math.Min(2, targetAffixes.Count))
            {
                status = SlotUpgradeStatus.CriticalGap;
                statusLabel = isChinese ? "最大短板" : "Major Gap";
                double missRatio = (double)missingNames.Count / Math.Max(1, targetAffixes.Count);
                priorityScore = (int)Math.Clamp(72 + missRatio * 20, 72, 92);
                string topMissing = string.Join(isChinese ? "、" : ", ", missingNames.Take(2));
                recommendation = isChinese
                    ? $"词缀严重不足（仅命中 {matchedNames.Count}/{targetAffixes.Count}），建议直接更换新胚子，重点找【{topMissing}】"
                    : $"Low affix match ({matchedNames.Count}/{targetAffixes.Count}) — replace base item looking for [{topMissing}]";
            }
            else if (!aspectOrUniqueMatched && !string.IsNullOrEmpty(expectedName))
            {
                status = SlotUpgradeStatus.NeedsUniqueOrAspect;
                statusLabel = isChinese ? "缺核心威能" : "Missing Aspect";
                priorityScore = 65;
                recommendation = isChinese
                    ? $"胚子可用（词缀 {matchedNames.Count}/{targetAffixes.Count}），请在秘术师力量法典铭印威能【{expectedName}】"
                    : $"Good base ({matchedNames.Count}/{targetAffixes.Count}) — imprint Aspect [{expectedName}] at Occultist";
            }
            else
            {
                status = SlotUpgradeStatus.Solid;
                statusLabel = isChinese ? "已成型" : "Solid";
                int gaCount = equipped.Affixes.Count(a => a.IsGreater);
                priorityScore = missingNames.Count == 0 ? Math.Max(0, 15 - gaCount * 5) : 30;
                recommendation = missingNames.Count == 0
                    ? (isChinese
                        ? $"核心属性齐备（命中 {matchedNames.Count}/{targetAffixes.Count}，太古 {gaCount} 条），可保留并精造强化"
                        : $"Core build targets met ({matchedNames.Count}/{targetAffixes.Count}, {gaCount} GA) — keep & masterwork")
                    : (isChinese
                        ? $"基本成型（命中 {matchedNames.Count}/{targetAffixes.Count}），后续留意带【{missingNames[0]}】的太古升级件"
                        : $"Mostly solid ({matchedNames.Count}/{targetAffixes.Count}) — watch for GA upgrade with [{missingNames[0]}]");
            }

            return new SlotDiagnosticReport(
                slotKey, slotLabel, baseType, equipped,
                status, statusLabel, priorityScore,
                matchedNames.Count, targetAffixes.Count,
                matchedNames, missingNames, disposableNames,
                expectedName, aspectOrUniqueMatched,
                bossName, bossLocation, bossMaterials,
                enchantChance, enchantPoolSize, recommendation);
        }

        private static void TrackBossMissing(
            Dictionary<string, (BossTableEntry Boss, List<string> Items)> map,
            BossTableEntry boss,
            string itemName)
        {
            string key = boss.English ?? boss.Chinese ?? string.Empty;
            if (string.IsNullOrWhiteSpace(key)) return;
            if (!map.TryGetValue(key, out var entry))
            {
                entry = (boss, new List<string>());
                map[key] = entry;
            }
            entry.Items.Add(itemName);
        }

        private static bool MatchesUniqueSlot(string uniqueId, string baseType)
        {
            string inferred = InferSlotFromUniqueId(uniqueId);
            return string.Equals(inferred, baseType, StringComparison.OrdinalIgnoreCase);
        }

        public static string InferSlotFromUniqueId(string uniqueId)
        {
            string id = (uniqueId ?? string.Empty).ToLowerInvariant();
            if (id.StartsWith("helm_") || id.Contains("_helm_")) return ItemTypeConstants.Helm;
            if (id.StartsWith("chest_") || id.Contains("_chest_")) return ItemTypeConstants.Chest;
            if (id.StartsWith("gloves_") || id.Contains("_gloves_")) return ItemTypeConstants.Gloves;
            if (id.StartsWith("pants_") || id.Contains("_pants_")) return ItemTypeConstants.Pants;
            if (id.StartsWith("boots_") || id.Contains("_boots_")) return ItemTypeConstants.Boots;
            if (id.StartsWith("amulet_") || id.Contains("_amulet_")) return ItemTypeConstants.Amulet;
            if (id.StartsWith("ring_") || id.Contains("_ring_")) return ItemTypeConstants.Ring;
            if (id.StartsWith("1hfocus_") || id.StartsWith("1hshield_") || id.StartsWith("1htotem_") || id.Contains("offhand"))
                return ItemTypeConstants.Offhand;
            if (id.StartsWith("2hbow_") || id.StartsWith("2hcrossbow_"))
                return ItemTypeConstants.Ranged;
            if (id.StartsWith("1h") || id.StartsWith("2h") || id.StartsWith("quarterstaff_") || id.StartsWith("glaive_"))
                return ItemTypeConstants.Weapon;
            return string.Empty;
        }

        private static string ResolveAffixName(IAffixManager? manager, string id)
        {
            if (manager != null)
            {
                string desc = manager.GetAffixDescription(id);
                if (!string.IsNullOrWhiteSpace(desc)) return desc;
                foreach (var part in id.Split(';', StringSplitOptions.RemoveEmptyEntries))
                {
                    var info = manager.GetAffixInfoByIdName(part);
                    if (!string.IsNullOrWhiteSpace(info?.Description)) return info.Description;
                }
            }
            return id;
        }

        private static string ResolveAspectName(IAffixManager? manager, string id)
        {
            if (manager != null)
            {
                string name = manager.GetAspectName(id);
                if (!string.IsNullOrWhiteSpace(name)) return name;
            }
            return id;
        }

        private static string ResolveUniqueName(IAffixManager? manager, string id)
        {
            if (manager != null)
            {
                string name = manager.GetUniqueName(id);
                if (!string.IsNullOrWhiteSpace(name)) return name;
            }
            return id;
        }

        private static Dictionary<string, BossTableEntry> LoadBossDropMap(string dataDirectory)
        {
            var result = new Dictionary<string, BossTableEntry>(StringComparer.OrdinalIgnoreCase);
            string path = Path.Combine(dataDirectory, "BossLootTables.json");
            if (!File.Exists(path))
            {
                // Also try relative Data/ path
                string rel = Path.Combine("Data", "BossLootTables.json");
                if (File.Exists(rel)) path = rel;
                else return result;
            }

            try
            {
                using var stream = File.OpenRead(path);
                var doc = JsonSerializer.Deserialize<BossTableDoc>(stream, JsonOptions);
                if (doc?.Bosses == null) return result;

                foreach (var boss in doc.Bosses)
                {
                    if (boss.Items == null) continue;
                    foreach (var itemId in boss.Items)
                    {
                        if (!string.IsNullOrWhiteSpace(itemId))
                        {
                            result[itemId] = boss;
                        }
                    }
                }
            }
            catch
            {
                // Ignore malformed optional table
            }

            return result;
        }
    }
}
