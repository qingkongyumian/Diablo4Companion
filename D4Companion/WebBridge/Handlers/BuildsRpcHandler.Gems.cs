using System;
using System.Globalization;

namespace D4Companion.WebBridge.Handlers;

public sealed partial class BuildsRpcHandler
{
    // Lord of Hatred replaced weapon gem effects with multiplicative damage.
    // Gem_XX_02 begins at Crude and Gem_XX_09 is Flawless Horadric.
    private static readonly string[] GemTiers = ["粗糙的", "碎裂的", "", "无瑕的", "皇家", "巨型", "赫拉迪姆", "无瑕的赫拉迪姆"];
    private static readonly int[] ElementalWeapon = [14, 16, 18, 20, 22, 24, 28, 32];
    private static readonly int[] ElementalResistance = [50, 250, 450, 900, 1750, 2625, 3500, 4375];
    private static readonly int[] ArmorAttribute = [10, 20, 30, 40, 60, 90, 120, 150];
    private static readonly int[] DiamondWeapon = [10, 12, 14, 16, 18, 20, 24, 28];
    private static readonly int[] DiamondAttribute = [4, 7, 10, 13, 20, 30, 40, 50];
    private static readonly int[] DiamondResistance = [7, 35, 65, 125, 250, 375, 500, 625];
    private static readonly int[] AmethystBarrier = [2, 4, 6, 8, 12, 18, 25, 30];
    private static readonly decimal[] SkullHealing = [4, 6, 8, 10, 15, 22.5m, 30, 38];

    internal static (string Name, string Effect) DescribeGemSocket(string key, string slotKey)
    {
        const string prefix = "Item_Gem_";
        const string unavailable = "当前目录未提供此镶嵌效果";
        if (!key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return (key, unavailable);

        var parts = key[prefix.Length..].Split('_');
        if (parts.Length != 2 || parts[1].Length != 2 ||
            !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int tier) ||
            tier < 2 || tier > GemTiers.Length + 1)
            return (key, unavailable);

        var (name, damage, armorAttribute, resistance) = parts[0].ToLowerInvariant() switch
        {
            "topaz" => ("黄宝石", "闪电", "智力", "闪电"),
            "ruby" => ("红宝石", "火焰与神圣", "力量", "火焰"),
            "emerald" => ("绿宝石", "毒素", "敏捷", "毒素"),
            "sapphire" => ("蓝宝石", "冰霜", "意力", "冰霜"),
            "amethyst" => ("紫宝石", "暗影", "", "暗影"),
            "diamond" => ("钻石", "全", "全属性", "全元素"),
            "skull" => ("头骨宝石", "物理", "", "物理"),
            _ => ("", "", "", "")
        };
        if (name.Length == 0)
            return (key, unavailable);

        int index = tier - 2;
        bool diamond = name == "钻石";
        string effect = slotKey.ToLowerInvariant() switch
        {
            "weapon" or "weapon2" or "ranged" or "offhand" =>
                $"x{(diamond ? DiamondWeapon : ElementalWeapon)[index]}% {damage}伤害增倍",
            "amulet" or "ring1" or "ring2" =>
                $"+{((diamond ? DiamondResistance : ElementalResistance)[index]).ToString("N0", CultureInfo.InvariantCulture)} 点{resistance}抗性",
            "helm" or "chest" or "gloves" or "pants" or "boots" => name switch
            {
                "紫宝石" => $"+{AmethystBarrier[index]}% 屏障生成",
                "头骨宝石" => $"+{SkullHealing[index].ToString("0.#", CultureInfo.InvariantCulture)}% 受到的治疗",
                _ => $"+{(diamond ? DiamondAttribute : ArmorAttribute)[index]} 点{armorAttribute}"
            },
            _ => unavailable
        };
        return (GemTiers[index] + name, effect);
    }
}
