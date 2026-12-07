using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace D4Companion.Converters
{
    public sealed class EquipmentGlyphConverter : IValueConverter
    {
        private static readonly Dictionary<string, Geometry> Glyphs = new(StringComparer.OrdinalIgnoreCase)
        {
            ["/Images/head_icon.png"] = Create("M 5,20 L 4,10 Q 5,4 12,2 Q 19,4 20,10 L 19,20 L 15,22 L 15,15 L 9,15 L 9,22 Z M 5,11 L 10,13 M 19,11 L 14,13"),
            ["/Images/torso_icon.png"] = Create("M 2,7 L 7,3 L 10,6 L 14,6 L 17,3 L 22,7 L 19,12 L 17,11 L 17,21 L 7,21 L 7,11 L 5,12 Z M 8,9 L 12,11 L 16,9"),
            ["/Images/hands_icon.png"] = Create("M 7,21 L 4,13 Q 3,10 5,10 Q 7,10 8,13 L 8,5 Q 8,3 10,3 Q 11,3 11,6 L 11,11 L 11,4 Q 13,1 14,4 L 14,11 L 14,5 Q 16,3 17,5 L 17,12 L 17,8 Q 20,6 20,9 L 20,15 L 17,21 Z"),
            ["/Images/legs_icon.png"] = Create("M 5,3 H 19 L 21,21 H 15 L 12,12 L 9,21 H 3 Z M 5,7 H 19"),
            ["/Images/feet_icon.png"] = Create("M 5,3 H 14 L 14,13 L 20,16 Q 22,17 22,20 L 22,21 H 4 L 5,14 Z M 5,17 H 15 M 6,7 H 13"),
            ["/Images/neck_icon.png"] = Create("M 4,3 L 12,13 L 20,3 M 12,12 L 16,17 L 12,22 L 8,17 Z"),
            ["/Images/ring_icon.png"] = Create("M 7,9 Q 3,13 6,19 Q 9,23 14,22 Q 21,20 19,13 Q 18,10 16,9 M 9,3 H 15 L 18,7 L 12,12 L 6,7 Z"),
            ["/Images/mainhand_icon.png"] = Create("M 10,15 L 17,5 L 22,2 L 21,8 L 12,17 M 7,13 L 14,19 M 9,16 L 3,22 L 1,20 L 7,14"),
            ["/Images/ranged_icon.png"] = Create("M 4,3 Q 12,1 19,13 L 20,21 M 4,3 L 20,21 M 4,20 L 19,5 M 14,5 H 19 V 10"),
            ["/Images/offhand_icon.png"] = Create("M 12,2 Q 16,5 21,6 L 20,13 Q 18,19 12,22 Q 6,19 4,13 L 3,6 Q 8,5 12,2 Z M 12,7 V 17 M 8,12 H 16"),
            ["/Images/aspect_icon.png"] = Create("M 12,2 L 14,9 L 22,12 L 14,15 L 12,22 L 9,15 L 2,12 L 9,9 Z M 12,8 V 16 M 8,12 H 16"),
            ["/Images/sigil_icon.png"] = Create("M 12,2 L 21,7 V 17 L 12,22 L 3,17 V 7 Z M 8,15 L 12,7 L 16,15 Z"),
            ["/Images/unique_icon.png"] = Create("M 5,3 H 19 L 22,9 L 12,22 L 2,9 Z M 2,9 H 22 M 8,9 L 12,22 L 16,9 L 14,3 M 10,3 L 8,9"),
            ["/Images/rune_icon.png"] = Create("M 12,2 L 21,7 V 17 L 12,22 L 3,17 V 7 Z M 9,17 V 7 L 16,12 L 9,13 L 16,17")
        };

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value is string asset && Glyphs.TryGetValue(asset, out var glyph) ? glyph : Geometry.Empty;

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
