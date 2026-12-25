using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace Calcium.Converters;

public class InvertBoolConverter : IValueConverter
{
    public object Convert(object? value, Type t, object? p, CultureInfo c) => !(value is true);
    public object ConvertBack(object? value, Type t, object? p, CultureInfo c) => !(value is true);
}

public class BoolToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object? value, Type t, object? p, CultureInfo c)
    {
        var b = value is true;
        if (Invert) b = !b;
        return b ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type t, object? p, CultureInfo c) => throw new NotSupportedException();
}

/// <summary>Visible when the value is a non-zero number.</summary>
public class PositiveToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type t, object? p, CultureInfo c)
        => value is int i && i > 0 ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object? value, Type t, object? p, CultureInfo c) => throw new NotSupportedException();
}

public class RiskToBrushConverter : IValueConverter
{
    public bool IsBackground { get; set; }

    public object Convert(object? value, Type t, object? p, CultureInfo c)
    {
        var hex = (value?.ToString()) switch
        {
            "Moderate" or "Medium" => IsBackground ? "#FAEFD9" : "#A86A12",
            "Advanced" or "High" => IsBackground ? "#F8E3E0" : "#B3473B",
            _ => IsBackground ? "#E5EEE8" : "#4E7D67"
        };
        return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    }

    public object ConvertBack(object? value, Type t, object? p, CultureInfo c) => throw new NotSupportedException();
}

public class LogLevelToBrushConverter : IValueConverter
{
    public object Convert(object? value, Type t, object? p, CultureInfo c)
    {
        var hex = (value?.ToString()) switch
        {
            "Success" => "#4E7D67",
            "DryRun" => "#3F6FA8",
            "Error" => "#B3473B",
            _ => "#6A665E"
        };
        return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    }

    public object ConvertBack(object? value, Type t, object? p, CultureInfo c) => throw new NotSupportedException();
}

public class HexToBrushConverter : IValueConverter
{
    public object Convert(object? value, Type t, object? p, CultureInfo c)
    {
        try { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(value?.ToString() ?? "#4E7D67")); }
        catch { return new SolidColorBrush(Color.FromRgb(0x4E, 0x7D, 0x67)); }
    }

    public object ConvertBack(object? value, Type t, object? p, CultureInfo c) => throw new NotSupportedException();
}
