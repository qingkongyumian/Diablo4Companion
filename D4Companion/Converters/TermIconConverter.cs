using D4Companion.Constants;
using D4Companion.Entities;
using D4Companion.Interfaces;
using D4Companion.Services;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Globalization;
using System.Linq;
using System.Windows.Data;
using Icon = MahApps.Metro.IconPacks.PackIconMaterialKind;

namespace D4Companion.Converters
{
    public sealed class TermIconConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value is ItemAffix tracked ? GetIcon(ResolveTrackedItem(tracked, parameter)) : GetIcon(value);

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();

        private static object? ResolveTrackedItem(ItemAffix tracked, object category)
        {
            var catalog = App.Current.Services.GetRequiredService<IAffixManager>();
            return category switch
            {
                "Affix" => catalog.Affixes.FirstOrDefault(item => item.IdName == tracked.Id),
                "Aspect" => catalog.Aspects.FirstOrDefault(item => item.IdName == tracked.Id),
                "Sigil" => catalog.Sigils.FirstOrDefault(item => item.IdName == tracked.Id),
                "Unique" => catalog.Uniques.FirstOrDefault(item => item.IdName == tracked.Id),
                "Rune" => catalog.Runes.FirstOrDefault(item => item.IdName == tracked.Id),
                _ => null
            };
        }

        internal static Icon GetIcon(object? value) => value switch
        {
            AffixInfo affix => GetAffixIcon(affix),
            AspectInfo aspect => aspect.Category switch
            {
                "FILTER_Legendary_Offensive" => Icon.SwordCross,
                "FILTER_Legendary_Defensive" => Icon.ShieldOutline,
                "FILTER_Legendary_Resource" => Icon.FlaskOutline,
                "FILTER_Legendary_Movement" => Icon.WeatherWindy,
                "FILTER_Legendary_Utility" => Icon.PuzzleOutline,
                _ => Icon.CreationOutline
            },
            UniqueInfo unique => LootChecklist.GetUniqueItemType(unique.IdName) switch
            {
                ItemTypeConstants.Helm => Icon.WizardHat,
                ItemTypeConstants.Chest => Icon.TshirtCrewOutline,
                ItemTypeConstants.Gloves => Icon.HandBackRightOutline,
                ItemTypeConstants.Pants => Icon.ShieldHalfFull,
                ItemTypeConstants.Boots => Icon.ShoePrint,
                ItemTypeConstants.Amulet => Icon.MedalOutline,
                ItemTypeConstants.Ring => Icon.Ring,
                ItemTypeConstants.Offhand => Icon.ShieldSwordOutline,
                ItemTypeConstants.Ranged => Icon.BowArrow,
                ItemTypeConstants.Weapon => Icon.SwordCross,
                _ => Icon.DiamondStone
            },
            SigilInfo sigil => sigil.Type switch
            {
                "Dungeon" => Icon.MapMarkerOutline,
                "Positive" => Icon.ShieldPlusOutline,
                "Major" => Icon.SkullCrossbonesOutline,
                "Minor" => Icon.SkullOutline,
                _ => Icon.BookOpenVariant
            },
            RuneInfo rune => rune.RuneType switch
            {
                "condition" => Icon.LinkVariant,
                "effect" => Icon.LightningBoltCircle,
                _ => Icon.HexagonOutline
            },
            _ => Icon.CardsDiamondOutline
        };

        private static Icon GetAffixIcon(AffixInfo affix)
        {
            foreach (var attribute in affix.AffixAttributes)
            {
                var icon = GetAttributeIcon(attribute.LocalisationId);
                if (icon != Icon.CardsDiamondOutline)
                {
                    return icon;
                }
            }

            return Icon.CardsDiamondOutline;
        }

        private static Icon GetAttributeIcon(string id)
        {
            // Use game attribute IDs so search language and description formatting never change the glyph.
            id = id.ToUpperInvariant();
            return id switch
            {
                "PLUS_ALL_STATS" => Icon.ScaleBalance,
                var key when key.StartsWith("STRENGTH", StringComparison.Ordinal) => Icon.Dumbbell,
                var key when key.StartsWith("DEXTERITY", StringComparison.Ordinal) => Icon.HandBackRightOutline,
                var key when key.StartsWith("INTELLIGENCE", StringComparison.Ordinal) => Icon.Brain,
                var key when key.StartsWith("WILLPOWER", StringComparison.Ordinal) => Icon.StarFourPointsCircleOutline,
                var key when key.Contains("COOLDOWN", StringComparison.Ordinal) => Icon.TimerOutline,
                var key when key.Contains("DAMAGE_REDUCTION", StringComparison.Ordinal)
                    || key.Contains("DAMAGE_PERCENT_REDUCTION", StringComparison.Ordinal)
                    || key.StartsWith("RESIST", StringComparison.Ordinal) => Icon.ShieldOutline,
                var key when key.StartsWith("ARMOR", StringComparison.Ordinal) => Icon.ShieldHalfFull,
                var key when key.StartsWith("BLOCK", StringComparison.Ordinal) => Icon.ShieldSwordOutline,
                var key when key.StartsWith("BARRIER", StringComparison.Ordinal)
                    || key.StartsWith("FORTIF", StringComparison.Ordinal) => Icon.ShieldPlusOutline,
                var key when key.Contains("MAX_HEALTH", StringComparison.Ordinal)
                    || key.Contains("HEALING", StringComparison.Ordinal)
                    || key.StartsWith("HITPOINTS", StringComparison.Ordinal)
                    || key.StartsWith("HEALTH_", StringComparison.Ordinal) => Icon.HeartPulse,
                var key when key.Contains("MOVEMENT_SPEED", StringComparison.Ordinal)
                    || key.Contains("RUN_SPEED", StringComparison.Ordinal) => Icon.WeatherWindy,
                var key when key.Contains("ATTACK_SPEED", StringComparison.Ordinal) => Icon.LightningBoltCircle,
                var key when key.Contains("CRIT_DAMAGE", StringComparison.Ordinal) => Icon.StarShootingOutline,
                var key when key.Contains("CRIT_PERCENT", StringComparison.Ordinal)
                    || key.Contains("CRIT_CHANCE", StringComparison.Ordinal) => Icon.Target,
                var key when key.Contains("LUCKY_HIT", StringComparison.Ordinal)
                    || key.Contains("EFFECT_CHANCE_BONUS", StringComparison.Ordinal) => Icon.Clover,
                var key when key.Contains("RESOURCE", StringComparison.Ordinal) => Icon.FlaskOutline,
                var key when key.StartsWith("SKILL_RANK", StringComparison.Ordinal) => Icon.BookOpenVariant,
                var key when key.StartsWith("GOLD", StringComparison.Ordinal) => Icon.HandCoinOutline,
                var key when key.Contains("DAMAGE", StringComparison.Ordinal) => Icon.SwordCross,
                _ => Icon.CardsDiamondOutline
            };
        }
    }
}
