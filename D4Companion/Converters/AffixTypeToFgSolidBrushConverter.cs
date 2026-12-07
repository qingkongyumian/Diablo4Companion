using D4Companion.Entities;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace D4Companion.Converters
{
    public class AffixTypeToFgSolidBrushConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            bool isGreater = value is ItemAffix ? ((ItemAffix)value).IsGreater : ((ItemAffixTradeVM)value).IsGreater;
            return Application.Current.FindResource(isGreater ? "UiBronze" : "UiInk");
        }

        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
