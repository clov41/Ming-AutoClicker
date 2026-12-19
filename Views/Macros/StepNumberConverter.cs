using System;
using System.Globalization;
using System.Windows.Data;

namespace Ming_AutoClicker.Views.Macros;

/// <summary>Converts a zero-based item alternation index into a one-based step number.</summary>
public sealed class StepNumberConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        (value is int index ? index + 1 : 1).ToString(culture);

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}