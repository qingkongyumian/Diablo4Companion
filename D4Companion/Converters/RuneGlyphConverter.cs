using D4Companion.Entities;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace D4Companion.Converters
{
    /// <summary>
    /// Maps each Diablo IV Rune (by stable IdName) to a distinct, carved angular runic sigil Geometry.
    /// </summary>
    public sealed class RuneGlyphConverter : IValueConverter
    {
        private static readonly Dictionary<string, Geometry> RuneGlyphs = new(StringComparer.OrdinalIgnoreCase)
        {
            // Ritual (Condition) Runes
            ["Item_Rune_Condition_HitHealthierEnemy"] = Create("M 6,20 L 12,3 L 18,20 M 8,14 H 16 M 12,8 V 21"), // Ahu
            ["Item_Rune_Condition_OnMove"] = Create("M 6,3 V 21 M 6,4 L 16,8 L 6,12 L 17,16 L 6,20"), // Bac
            ["Item_Rune_Condition_OnEvade"] = Create("M 17,4 L 7,12 L 17,20 M 11,9 L 17,4 M 11,15 L 17,20"), // Cem
            ["Item_Rune_Condition_CastRepeatSkill"] = Create("M 16,5 L 8,8 L 6,12 L 8,16 L 16,19 M 12,3 V 21"), // Cir
            ["Item_Rune_Condition_OnCCdOrInjured"] = Create("M 7,21 V 3 L 18,8 M 7,10 L 16,14"), // Feo
            ["Item_Rune_Condition_Bomb"] = Create("M 12,3 V 21 M 6,7 L 12,11 L 18,7 M 7,17 L 12,13 L 17,17"), // Igni
            ["Item_Rune_Condition_OnTakeDamage"] = Create("M 7,3 V 21 M 17,4 L 7,12 L 17,20 M 13,12 H 19"), // Kaa
            ["Item_Rune_Condition_StandStill"] = Create("M 8,3 V 20 H 17 M 8,9 L 15,5 M 5,20 H 19"), // Lith
            ["Item_Rune_Condition_OnStutterStep"] = Create("M 5,20 V 4 L 12,12 L 19,4 V 20 M 5,13 H 19"), // Moni
            ["Item_Rune_Condition_Summons"] = Create("M 6,20 V 4 L 18,20 V 4 M 6,10 L 18,14"), // Nagu
            ["Item_Rune_Condition_OnAvoidDamage"] = Create("M 12,3 V 21 M 6,8 L 18,16 M 7,4 H 17"), // Neo
            ["Item_Rune_Condition_OnCCEnemy"] = Create("M 6,12 L 12,4 L 18,12 L 12,20 Z M 4,6 L 20,18"), // Noc
            ["Item_Rune_Condition_OnSpendResource"] = Create("M 7,21 V 3 L 17,7 L 17,13 L 7,13 M 13,13 L 18,20"), // Poc
            ["Item_Rune_Condition_OnCastCoreSkill"] = Create("M 5,5 H 19 M 12,5 V 21 M 7,11 L 12,5 L 17,11"), // Tam
            ["Item_Rune_Condition_OnPetKillOrDie"] = Create("M 6,20 V 8 L 12,3 L 18,8 V 20 M 10,12 L 14,16"), // Ur
            ["Item_Rune_Condition_OnCastCrossClassSkill"] = Create("M 5,4 L 19,20 M 19,4 L 5,20 M 12,3 V 21"), // Xol
            ["Item_Rune_Condition_OnPotion"] = Create("M 6,4 L 12,12 L 18,4 M 12,12 V 21 M 8,17 H 16"), // Yax
            ["Item_Rune_Condition_AllSkillsOnCD"] = Create("M 6,5 L 12,11 L 18,5 M 12,3 V 21 M 7,19 L 12,15 L 17,19"), // Yul
            ["Item_Rune_Condition_OnCastUltimateSkill"] = Create("M 6,5 H 18 L 6,19 H 18 M 12,3 V 21"), // Zan

            // Invocation (Effect) Runes
            ["Item_Rune_Effect_SummonSpiritWolf"] = Create("M 17,5 L 8,12 L 17,19 M 6,4 V 20 M 12,8 L 18,12 L 12,16"), // Ceh
            ["Item_Rune_Effect_Subpower_LightningBolt"] = Create("M 15,3 L 7,12 H 14 L 9,21 M 5,6 L 10,9"), // Chac
            ["Item_Rune_Effect_FlatCDR"] = Create("M 17,4 H 7 V 20 H 17 M 7,12 H 15 M 12,4 V 20"), // Eom
            ["Item_Rune_Effect_CritBuff"] = Create("M 12,2 L 19,9 L 12,16 L 5,9 Z M 12,16 V 22 M 8,19 H 16"), // Gar
            ["Item_Rune_Effect_Sorcerer_Teleport"] = Create("M 14,3 V 16 L 9,21 L 5,17 M 9,7 L 18,7 M 14,11 L 19,15"), // Jah
            ["Item_Rune_Effect_Paladin_Rally"] = Create("M 8,3 V 21 M 17,4 L 8,11 L 18,19 M 8,6 H 15"), // Kel
            ["Item_Rune_Effect_Spiritborn_Vortex"] = Create("M 6,4 L 18,9 L 14,19 L 5,15 L 12,11 L 17,14"), // Kry
            ["Item_Rune_Effect_Barbarian_ChallengingShout"] = Create("M 8,3 V 20 L 18,16 M 8,8 L 16,12 M 5,15 L 12,15"), // Lac
            ["Item_Rune_Effect_GainResource"] = Create("M 7,3 V 20 H 17 M 7,3 L 15,9 M 12,12 V 20"), // Lum
            ["Item_Rune_Effect_Subpower_DesecratedGround"] = Create("M 5,20 V 5 L 12,11 L 19,5 V 20 M 12,11 V 21"), // Met
            ["Item_Rune_Effect_Rogue_DarkShroud"] = Create("M 5,19 L 9,5 L 12,13 L 15,5 L 19,19 M 8,14 H 16"), // Mot
            ["Item_Rune_Effect_Rogue_Concealment"] = Create("M 7,20 V 4 L 17,16 V 4 M 7,12 L 17,8"), // Ner
            ["Item_Rune_Effect_Subpower_Brimstone"] = Create("M 12,3 L 19,10 L 12,17 L 5,10 Z M 8,17 L 12,21 L 16,17"), // Obr
            ["Item_Rune_Effect_Barbarian_WarCry"] = Create("M 12,3 L 18,8 V 16 L 12,21 L 6,16 V 8 Z M 12,7 V 17"), // Ohm
            ["Item_Rune_Effect_Subpower_DancingBolts"] = Create("M 6,12 L 12,4 L 18,12 L 12,20 Z M 6,12 H 18 M 12,4 V 20"), // Ono
            ["Item_Rune_Effect_Warlock_ChainPrison"] = Create("M 7,3 V 21 M 7,4 L 17,7 L 17,12 L 7,15 M 12,14 L 18,21"), // Prid
            ["Item_Rune_Effect_ResourceToDamage"] = Create("M 12,3 L 18,11 L 12,18 L 6,11 Z M 12,14 L 19,21"), // Qax
            ["Item_Rune_Effect_MobilityBuff"] = Create("M 6,12 L 12,3 L 18,12 M 9,10 L 12,21 L 15,10 M 5,17 H 19"), // Qua
            ["Item_Rune_Effect_Druid_EarthenBulwark"] = Create("M 6,5 H 18 V 15 L 12,21 L 6,15 Z M 9,10 H 15 M 12,5 V 21"), // Que
            ["Item_Rune_Effect_Subpower_Swarm"] = Create("M 4,6 H 20 M 12,6 V 21 M 7,14 L 12,10 L 17,14"), // Tal
            ["Item_Rune_Effect_Necromancer_IronMaiden"] = Create("M 6,4 H 18 M 12,4 V 20 M 7,9 L 17,15 M 17,9 L 7,15"), // Teb
            ["Item_Rune_Effect_Subpower_Earthquake"] = Create("M 5,5 H 19 M 12,5 V 13 L 7,20 M 12,13 L 17,20 M 6,12 H 18"), // Tec
            ["Item_Rune_Effect_Sorcerer_FrostNova"] = Create("M 8,3 V 21 M 8,7 L 18,12 L 8,17 M 4,12 H 18"), // Thul
            ["Item_Rune_Effect_Subpower_Meteorites"] = Create("M 6,4 H 18 M 12,4 V 21 M 6,10 L 12,15 L 18,10"), // Ton
            ["Item_Rune_Effect_Subpower_Grenades"] = Create("M 6,4 L 12,8 L 18,4 M 12,8 V 21 M 7,15 L 12,19 L 17,15"), // Tun
            ["Item_Rune_Effect_Spiritborn_ConcussiveStomp"] = Create("M 5,4 H 19 L 12,12 L 19,20 H 5 M 12,4 V 20"), // Tzic
            ["Item_Rune_Effect_BonusToAllSkills"] = Create("M 5,4 L 12,20 L 19,4 M 9,10 H 15 M 12,3 V 12"), // Vex
            ["Item_Rune_Effect_Necromancer_Decrepify"] = Create("M 4,5 L 8,19 L 12,9 L 16,19 L 20,5 M 7,13 H 17"), // Wat
            ["Item_Rune_Effect_MaxHPIncrease"] = Create("M 6,4 L 18,20 M 18,4 L 6,20 M 6,12 H 18"), // Xal
            ["Item_Rune_Effect_CriticalOverpower"] = Create("M 5,4 L 19,20 M 19,4 L 5,20 M 12,2 L 16,6 L 12,10 L 8,6 Z"), // Xan
            ["Item_Rune_Effect_Druid_Petrify"] = Create("M 5,5 L 12,12 L 19,5 M 12,12 V 21 M 6,16 L 12,21 L 18,16"), // Yom
            ["Item_Rune_Effect_ReduceUltimateCD"] = Create("M 6,4 H 18 L 6,20 H 18 M 8,12 H 16"), // Zec
            ["Item_Rune_Effect_Subpower_Spear"] = Create("M 12,2 V 22 M 7,7 L 12,2 L 17,7 M 7,14 H 17"), // Zid
        };

        private static readonly Geometry FallbackGlyph = Create("M 12,2 L 19,7 V 17 L 12,22 L 5,17 V 7 Z M 12,6 V 18 M 8,12 H 16");

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var id = value switch
            {
                RuneInfo rune => rune.IdName,
                string key => key,
                _ => null
            };

            if (!string.IsNullOrWhiteSpace(id) && RuneGlyphs.TryGetValue(id, out var glyph))
            {
                return glyph;
            }

            return FallbackGlyph;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();

        private static Geometry Create(string path)
        {
            var geometry = Geometry.Parse(path);
            geometry.Freeze();
            return geometry;
        }
    }
}
