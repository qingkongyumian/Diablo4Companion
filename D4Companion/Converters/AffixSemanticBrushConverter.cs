using D4Companion.Entities;
using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace D4Companion.Converters
{
    /// <summary>
    /// Maps an AffixInfo to its Diablo IV semantic stat color palette (Defense, Offense, Life, Utility).
    /// Parameter: "Background", "Border", or "Foreground" (default).
    /// </summary>
    public sealed class AffixSemanticBrushConverter : IValueConverter
    {
        private static readonly SolidColorBrush DefenseFg = Freeze("#74C0F2");
        private static readonly SolidColorBrush DefenseBg = Freeze("#1B2938");
        private static readonly SolidColorBrush DefenseBd = Freeze("#406A91");

        private static readonly SolidColorBrush OffenseFg = Freeze("#F47A6C");
        private static readonly SolidColorBrush OffenseBg = Freeze("#331A1D");
        private static readonly SolidColorBrush OffenseBd = Freeze("#943C40");

        private static readonly SolidColorBrush LifeFg = Freeze("#F06B7D");
        private static readonly SolidColorBrush LifeBg = Freeze("#32171E");
        private static readonly SolidColorBrush LifeBd = Freeze("#8F3648");

        private static readonly SolidColorBrush UtilityFg = Freeze("#F2CA74");
        private static readonly SolidColorBrush UtilityBg = Freeze("#2B2317");
        private static readonly SolidColorBrush UtilityBd = Freeze("#7D6337");

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var category = Classify(value as AffixInfo);
            var role = parameter as string ?? "Foreground";

            return (category, role) switch
            {
                (StatCategory.Defense, "Background") => DefenseBg,
                (StatCategory.Defense, "Border") => DefenseBd,
                (StatCategory.Defense, _) => DefenseFg,

                (StatCategory.Offense, "Background") => OffenseBg,
                (StatCategory.Offense, "Border") => OffenseBd,
                (StatCategory.Offense, _) => OffenseFg,

                (StatCategory.Life, "Background") => LifeBg,
                (StatCategory.Life, "Border") => LifeBd,
                (StatCategory.Life, _) => LifeFg,

                (_, "Background") => UtilityBg,
                (_, "Border") => UtilityBd,
                _ => UtilityFg
            };
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();

        private enum StatCategory { Utility, Defense, Offense, Life }

        private static StatCategory Classify(AffixInfo? affix)
        {
            if (affix == null)
                return StatCategory.Utility;

            foreach (var attr in affix.AffixAttributes)
            {
                var id = attr.LocalisationId.ToUpperInvariant();
                if (id.Contains("DAMAGE_REDUCTION", StringComparison.Ordinal)
                    || id.Contains("DAMAGE_PERCENT_REDUCTION", StringComparison.Ordinal)
                    || id.StartsWith("RESIST", StringComparison.Ordinal)
                    || id.StartsWith("ARMOR", StringComparison.Ordinal)
                    || id.StartsWith("BLOCK", StringComparison.Ordinal)
                    || id.StartsWith("BARRIER", StringComparison.Ordinal)
                    || id.StartsWith("FORTIF", StringComparison.Ordinal)
                    || id.StartsWith("DODGE", StringComparison.Ordinal))
                    return StatCategory.Defense;

                if (id.Contains("MAX_HEALTH", StringComparison.Ordinal)
                    || id.Contains("HEALING", StringComparison.Ordinal)
                    || id.StartsWith("HITPOINTS", StringComparison.Ordinal)
                    || id.StartsWith("HEALTH_", StringComparison.Ordinal))
                    return StatCategory.Life;

                if (id.Contains("DAMAGE", StringComparison.Ordinal)
                    || id.Contains("CRIT_", StringComparison.Ordinal)
                    || id.Contains("ATTACK_SPEED", StringComparison.Ordinal)
                    || id.Contains("OVERPOWER", StringComparison.Ordinal)
                    || id.StartsWith("STRENGTH", StringComparison.Ordinal))
                    return StatCategory.Offense;
            }

            return StatCategory.Utility;
        }

        private static SolidColorBrush Freeze(string hex)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }
    }
}
