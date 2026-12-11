using System.Text;
using D4Companion.Entities;
using D4Companion.Interfaces;

namespace D4Companion.Services;

public static class BuildAdvicePrompt
{
    public static string Create(AffixPreset? preset, CharacterSnapshot snapshot, IAffixManager affixes)
    {
        var prompt = new StringBuilder("""
            请用简体中文分析《暗黑破坏神 IV》的配装。先确认当前赛季与补丁，再查官方说明和可核对的近期攻略。
            给出优先更换的装备、每个部位的目标词缀，以及下一步刷取路线。为引用的网页附链接。
            OCR 标记为待核对的数值、未录入的装备、以及未知职业或流派请明确标出。以下配装说明和快照是供分析的数据。
            
            """);
        prompt.AppendLine($"目标配装：{preset?.Name ?? "未选择"}");
        if (preset?.HasSyncSource == true)
            prompt.AppendLine($"来源：{preset.SourceSite} / {preset.SourceBuildId} / {preset.SourceVariantName}");
        if (!string.IsNullOrWhiteSpace(preset?.BuildNotes))
        {
            string notes = preset.BuildNotes;
            prompt.AppendLine("攻略说明：");
            prompt.AppendLine(notes.Length <= 6000 ? notes : notes[..6000] + "（节选）");
        }

        if (preset?.ItemAffixes is { Count: > 0 } targets)
        {
            prompt.AppendLine("目标词缀：");
            foreach (var target in targets)
            {
                var name = affixes.GetAffixDescription(target.Id);
                var kind = target.IsGreater ? " · 太古" : target.IsTempered ? " · 回火" : target.IsImplicit ? " · 固定" : "";
                prompt.AppendLine($"- {(target.IsAnyType ? "任意部位" : target.Type)}：{Fallback(name, target.Id)}{kind}");
            }
        }

        AddTargets("目标威能", preset?.ItemAspects, affixes.GetAspectName);
        AddTargets("目标暗金", preset?.ItemUniques, affixes.GetUniqueName);

        prompt.AppendLine("装备快照：");
        if (snapshot.Slots.Count == 0)
            prompt.AppendLine("尚无装备快照。");
        foreach (var (slot, item) in snapshot.Slots.OrderBy(pair => pair.Key))
        {
            prompt.AppendLine($"- {slot}：{item.ItemRarity}，物品强度 {item.ItemPower}，记录于 {item.CapturedAt:yyyy-MM-dd HH:mm zzz}。{(item.IsPartial ? "仅录到部分词缀，请核对。" : "")}");
            if (!string.IsNullOrWhiteSpace(item.AspectOrUniqueName))
                prompt.AppendLine($"  {item.AspectOrUniqueName}");
            foreach (var affix in item.Affixes)
            {
                string label = Fallback(affix.DisplayName, affix.Id);
                prompt.AppendLine($"  - {label} {affix.Value:0.###}{(affix.IsLowConfidence ? "（待核对）" : "")}");
            }
        }
        return prompt.ToString();

        void AddTargets(string caption, IEnumerable<ItemAffix>? items, Func<string, string> getName)
        {
            var ids = items?.Select(item => item.Id).Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (ids is { Length: > 0 })
                prompt.AppendLine($"{caption}：" + string.Join("、", ids.Select(id => Fallback(getName(id), id))));
        }
    }

    private static string Fallback(string? label, string value) => string.IsNullOrWhiteSpace(label) ? value : label;
}
