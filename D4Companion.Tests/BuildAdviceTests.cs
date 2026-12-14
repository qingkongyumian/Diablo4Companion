using D4Companion.Entities;
using D4Companion.Services;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace D4Companion.Tests;

[TestFixture]
public class BuildAdviceTests
{
    [Test]
    public void ImportsOnlyTheSelectedBuildFieldsAndKeepsTreeIdsScoped()
    {
        var variant = System.Text.Json.JsonSerializer.Deserialize<D2CoreBuildDataVariantJson>("""
            {"charms":[{"key":"Seal","itemPower":900,"mods":[{"name":"Bonus","value":0.1}]},null],
             "equipSkills":[{"key":"druid_rabies","rank":15}],"skill":{"123":5,"124":0},
             "warplan":{"A":{"562":3},"B":{"562":1}},"owner":"private"}
            """)!;
        var parts = BuildSections.FromVariant(variant);
        Assert.That(parts.Charms, Does.Contain("Seal 900").And.Contain("Bonus 0.1"));
        Assert.That(parts.Skills, Does.Contain("druid_rabies").And.Contain("123 ×5").And.Not.Contain("124"));
        Assert.That(parts.WarPlans, Does.Contain("A · 562 ×3").And.Contain("B · 562 ×1"));
        Assert.That(parts.ToString(), Does.Not.Contain("private"));
        Assert.That(BuildSections.FromVariant(new()), Is.EqualTo(new BuildSections()));
    }

    [Test]
    public void PromptSeparatesMissingAndPartialGearAndIncludesEachTree()
    {
        var manager = new AffixManager(NullLogger<AffixManager>.Instance,
            new SettingsManager { Settings = new SettingsD4 { SelectedAffixLanguage = "zhCN" } });
        var snapshot = new CharacterSnapshot();
        var empty = BuildAdvicePrompt.Create(null, snapshot, manager);
        Assert.That(empty, Does.Contain("尚无装备快照"));
        snapshot.Slots["pants"] = new EquippedItemSnapshot
        {
            ItemPower = 791, IsPartial = true,
            Affixes = [new() { DisplayName = "生命上限", RawText = "+504生命上限", Value = 504, IsLowConfidence = true }]
        };
        snapshot.ManualSections = new(Skills: "玩家实际技能");
        var summary = BuildAdvicePrompt.Create(null, snapshot, manager, detail: AdviceDetail.Summary);
        Assert.That(summary, Does.Not.Contain("504").And.Not.Contain("玩家实际技能"));
        var comparison = BuildAdvicePrompt.Create(null, snapshot, manager);
        Assert.That(comparison, Does.Contain("玩家实际技能").And.Not.Contain("+504生命上限"));
        var prompt = BuildAdvicePrompt.Create(null, snapshot, manager, "深坑剩余 3 点", AdviceDetail.Evidence);
        Assert.That(prompt, Does.Contain("深坑剩余 3 点").And.Contain("791").And.Contain("仅录到部分"));
        Assert.That(prompt, Does.Contain("504（待核对）").And.Contain("+504生命上限"));
        Assert.That(prompt, Does.Contain("DPS").And.Contain("互斥"));
        Assert.That(WarPlanGuide.Trees.Select(t => t.Url).Distinct().Count(), Is.EqualTo(9));
        foreach (var tree in WarPlanGuide.Trees)
            Assert.That(prompt, Does.Contain(tree.Url));

        // Progressive disclosure focus + WarPlan formatting + multi-turn follow-up
        Assert.That(BuildSectionFormatter.FormatWarPlans("Warplans_Pit · 729 ×1"), Does.Contain("深坑").And.Contain("Choron's Haste"));
        Assert.That(BuildSectionFormatter.FormatSkills("druid_rabies ×15"), Does.Contain("[德鲁伊]"));
        var preset = new AffixPreset
        {
            Name = "S16 测试",
            TargetSections = new(WarPlans: "Warplans_Pit · 729 ×1")
        };
        snapshot.WarPlanProgress["Warplans_Pit"] = [729];
        var wpOnly = BuildAdvicePrompt.Create(preset, snapshot, manager, "深坑下一点",
            AdviceDetail.Comparison, AdviceFocus.WarPlansOnly, null,
            [new("我该冲层吗？", "先练雕文到46。")]);
        Assert.That(wpOnly, Does.Contain("Choron's Haste").And.Contain("剩 6 点").And.Contain("先练雕文到46").And.Not.Contain("尚无装备快照"));
    }
}
