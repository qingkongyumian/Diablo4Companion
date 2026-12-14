namespace D4Companion.Services;

// S16 reference targets, not a traversal order. Prerequisites and available points vary.
public sealed record WarPlanGuide(string Key, string Name, string Slug, string Target)
{
    public string Url => "https://d4guides.gg/en/database/war-plans/" + Slug;

    public static IReadOnlyList<WarPlanGuide> Trees { get; } =
    [
        new("Warplans_General", "战争计划战术", "war-plan-tactics", "先提高瓶颈活动的出现率。缺雕文等级选 The Pit，缺首领掉落选 Lair Bosses。先投 1 点，需要时升至 3 点，再补对应奖励。"),
        new("Warplans_Whispers", "低语之树", "tree-of-whispers", "通用选 Tree of Plenty，增加一个宝箱选项。专刷材料才考虑 Material Wealth，它会把选择限制在材料箱。"),
        new("Warplans_NightmareDungeons", "梦魇地下城", "nightmare-dungeons", "能稳定通关就优先走 Waking Spoils 拿结算额外宝箱。想追特殊徽记再考虑 Goblinfall。"),
        new("Warplans_Helltide", "地狱狂潮", "helltides", "容易死先走 Undying Embers 保住余烬。能稳定攒够 666 余烬再考虑 Hell's Prize。"),
        new("Warplans_Undercity", "库拉斯特地下城", "kurast-undercity", "缺贡品走 Trials and Tributes，优先击杀传送门捣蛋鬼。能稳定满调谐且扛得住怪物强化再考虑 Finely Tuned。"),
        new("Warplans_BossLair", "巢穴首领", "lair-bosses", "能承受怪物强度 +1 才走 Lair of Plenty 增加初阶或高阶首领宝箱。追特定符文再考虑 Lair of Runes。"),
        new("Warplans_InfernalHordes", "炼狱大军", "infernal-hordes", "缺精造材料走 Forged in Flame，会替换宝石碎片掉落。缺护符箱则关注 Council Coffers。"),
        new("Warplans_Pit", "深坑", "pit-of-artificers", "练雕文优先 Choron's Haste，击杀守卫时每剩 5 分钟多一次升级机会。先找能稳定留足时间的层数。"),
        new("Warplans_Seasonal_General", "泰瑞尔的恩赐", "tyraels-boons", "冲等级关注 Lessons in Victory。缺精造材料关注 Eye for Obducite，先核对互斥项再投入。")
    ];
}
