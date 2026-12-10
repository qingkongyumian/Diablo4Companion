using D4Companion.Constants;
using D4Companion.Entities;
using System;
using System.Collections.Generic;
using System.Linq;

namespace D4Companion.Services
{
    public sealed record EnchantAffixEntry(
        string IdName,
        string Description,
        bool IsTempering,
        string ExclusionGroup,
        bool IsClassSpecific);

    public sealed record EnchantPoolResult(
        string SlotKey,
        int ClassIndex,
        IReadOnlyList<EnchantAffixEntry> EnchantableAffixes,
        IReadOnlyList<EnchantAffixEntry> TemperingAffixes)
    {
        /// <summary>
        /// Approximate chance (%) of seeing a specific target affix in 1 Occultist reroll
        /// (2 new random options drawn without replacement from N-2 remaining pool candidates).
        /// </summary>
        public double ApproximatePerRollChancePercent
        {
            get
            {
                int n = EnchantableAffixes.Count;
                if (n <= 0) return 0;
                int effectivePool = Math.Max(2, n - 2);
                return Math.Min(100.0, (2.0 / effectivePool) * 100.0);
            }
        }
    }

    /// <summary>
    /// Queries the Diablo IV Occultist enchantable &amp; tempering affix pools per equipment slot and class
    /// directly from the local Affixes.{lang}.json game database (P2-2).
    /// </summary>
    public static class EnchantPoolService
    {
        // Verified AllowedItemLabels IDs from Diablo IV Affixes JSON data
        private static readonly Dictionary<string, HashSet<int>> SlotLabelMap = new(StringComparer.OrdinalIgnoreCase)
        {
            [ItemTypeConstants.Helm] = [16],
            [ItemTypeConstants.Chest] = [17],
            [ItemTypeConstants.Gloves] = [28],
            [ItemTypeConstants.Pants] = [30],
            [ItemTypeConstants.Boots] = [29],
            [ItemTypeConstants.Amulet] = [26],
            [ItemTypeConstants.Ring] = [19],
            [ItemTypeConstants.Weapon] = [0, 1, 2, 3, 6, 7, 9, 10, 11, 12, 13, 14, 18, 46],
            [ItemTypeConstants.Ranged] = [0, 1, 2, 3, 6, 7, 9, 10, 11, 12, 13, 14, 18, 46],
            [ItemTypeConstants.Offhand] = [15, 23, 71]
        };

        // Class indices in AllowedForPlayerClass:
        // [0]=Sorc, [1]=Druid, [2]=Barb, [3]=Rogue, [4]=Necro, [5]=Spiritborn, [6]=Paladin, [7]=Warlock
        public static EnchantPoolResult QueryPool(
            IEnumerable<AffixInfo> allAffixes,
            string slotKey,
            int classIndex,
            string? searchQuery,
            bool isChinese)
        {
            ArgumentNullException.ThrowIfNull(allAffixes);

            SlotLabelMap.TryGetValue(slotKey ?? string.Empty, out var slotLabels);
            string query = (searchQuery ?? string.Empty).Trim();

            var enchantable = new List<EnchantAffixEntry>();
            var tempering = new List<EnchantAffixEntry>();

            foreach (var affix in allAffixes)
            {
                if (string.IsNullOrWhiteSpace(affix.Description))
                    continue;

                // Filter by class
                if (classIndex >= 0 && affix.AllowedForPlayerClass.Count > classIndex && affix.AllowedForPlayerClass[classIndex] != 1)
                    continue;

                // Filter by gear slot via AllowedItemLabels
                if (slotLabels != null && slotLabels.Count > 0)
                {
                    if (affix.AllowedItemLabels.Count == 0 || !affix.AllowedItemLabels.Any(lbl => slotLabels.Contains(lbl)))
                        continue;
                }

                // Filter by search query
                if (!string.IsNullOrEmpty(query) &&
                    !affix.Description.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                    !affix.IdName.Contains(query, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                bool isClassSpecific = affix.AllowedForPlayerClass.Count > 0 && !affix.AllowedForPlayerClass.All(c => c == 1);
                string group = ClassifyExclusionGroup(affix.IdName, affix.Description, isChinese);
                // Merged entries join several sub-IDs with ';' (normal + Tempered_* + UNIQUE_* ...). An entry is
                // enchantable at the Occultist if ANY sub-ID is a plain (non tempered / unique / seasonal) affix.
                var subIds = affix.IdName.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                bool hasPlainSubId = subIds.Any(id =>
                    !id.StartsWith("Tempered_", StringComparison.OrdinalIgnoreCase) &&
                    !id.StartsWith("UNIQUE_", StringComparison.OrdinalIgnoreCase) &&
                    !id.StartsWith("UBERUNIQUE_", StringComparison.OrdinalIgnoreCase) &&
                    !id.StartsWith("INHERENT_", StringComparison.OrdinalIgnoreCase) &&
                    !id.StartsWith("RuneWord_", StringComparison.OrdinalIgnoreCase) &&
                    !id.StartsWith("Runeword_", StringComparison.OrdinalIgnoreCase) &&
                    !id.StartsWith("X2_", StringComparison.OrdinalIgnoreCase) &&
                    !id.StartsWith("Talisman_", StringComparison.OrdinalIgnoreCase) &&
                    !id.StartsWith("S12_KillStreak_", StringComparison.OrdinalIgnoreCase) &&
                    !id.StartsWith("S14_Mythic_", StringComparison.OrdinalIgnoreCase));

                if (hasPlainSubId)
                    enchantable.Add(new EnchantAffixEntry(affix.IdName, affix.Description, false, group, isClassSpecific));
                if (affix.IsTemperingAvailable)
                    tempering.Add(new EnchantAffixEntry(affix.IdName, affix.Description, true, group, isClassSpecific));
            }

            enchantable.Sort((a, b) => string.Compare(a.Description, b.Description, StringComparison.CurrentCultureIgnoreCase));
            tempering.Sort((a, b) => string.Compare(a.Description, b.Description, StringComparison.CurrentCultureIgnoreCase));

            return new EnchantPoolResult(slotKey ?? string.Empty, classIndex, enchantable, tempering);
        }

        public static string ClassifyExclusionGroup(string idName, string description, bool isChinese)
        {
            string combined = (idName + " " + description).ToLowerInvariant();

            if (combined.Contains("strength") || combined.Contains("intelligence") || combined.Contains("dexterity") || combined.Contains("willpower")
                || combined.Contains("力量") || combined.Contains("智力") || combined.Contains("敏捷") || combined.Contains("意力") || combined.Contains("全属性"))
                return isChinese ? "主属性组（同类互斥）" : "Core Stat Group";

            if (combined.Contains("crit") || combined.Contains("暴击"))
                return isChinese ? "暴击属性组" : "Critical Group";

            if (combined.Contains("attackspeed") || combined.Contains("攻击速度"))
                return isChinese ? "攻速组" : "Attack Speed Group";

            if (combined.Contains("cooldown") || combined.Contains("冷却"))
                return isChinese ? "冷却缩减组" : "Cooldown Group";

            if (combined.Contains("resist") || combined.Contains("抗性"))
                return isChinese ? "元素抗性组（单抗/全抗互斥）" : "Resistance Group";

            if (combined.Contains("armor") || combined.Contains("damagereduction") || combined.Contains("护甲") || combined.Contains("伤害减免") || combined.Contains("躲闪"))
                return isChinese ? "防御减伤组" : "Defense & DR Group";

            if (combined.Contains("life") || combined.Contains("heal") || combined.Contains("生命") || combined.Contains("治疗"))
                return isChinese ? "生命与回复组" : "Life & Healing Group";

            if (combined.Contains("skill") || combined.Contains("rank") || combined.Contains("技能") || combined.Contains("等级"))
                return isChinese ? "技能等级组" : "Skill Ranks Group";

            if (combined.Contains("movement") || combined.Contains("移动速度"))
                return isChinese ? "移动与机动组" : "Mobility Group";

            if (combined.Contains("resource") || combined.Contains("mana") || combined.Contains("fury") || combined.Contains("energy") || combined.Contains("资源") || combined.Contains("怒气") || combined.Contains("法力"))
                return isChinese ? "资源循环组" : "Resource Group";

            return isChinese ? "通用进攻 / 机制" : "General Offense / Utility";
        }
    }
}
