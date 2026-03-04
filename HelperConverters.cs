using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace GameVault.Converters;

public sealed class BoolToStyleConverter : IValueConverter
{
    public static readonly BoolToStyleConverter Instance = new();
    public object? Convert(object value, Type t, object p, CultureInfo c)
    {
        if (p is not string param) return null;
        var parts = param.Split('|');
        if (parts.Length != 2) return null;
        return Application.Current.TryFindResource(value is true ? parts[0] : parts[1]);
    }
    public object ConvertBack(object v, Type t, object p, CultureInfo c)
        => throw new NotSupportedException();
}

[ValueConversion(typeof(DateTime?), typeof(string))]
public sealed class DateTimeToStringConverter : IValueConverter
{
    public object Convert(object v, Type t, object p, CultureInfo c)
        => v is DateTime dt ? dt.ToLocalTime().ToString("dd MMM yyyy · HH:mm") : "—";
    public object ConvertBack(object v, Type t, object p, CultureInfo c)
        => throw new NotSupportedException();
}

public sealed class EqualToVisibilityConverter : IValueConverter
{
    public object Convert(object v, Type t, object p, CultureInfo c)
        => Equals(v?.ToString(), p?.ToString()) ? Visibility.Visible : Visibility.Collapsed;
    public object ConvertBack(object v, Type t, object p, CultureInfo c)
        => throw new NotSupportedException();
}

public sealed class MultiplyConverter : IValueConverter
{
    public object Convert(object v, Type t, object p, CultureInfo c)
        => v is double d && double.TryParse(p?.ToString(), out var f) ? d * f : v;
    public object ConvertBack(object v, Type t, object p, CultureInfo c)
        => throw new NotSupportedException();
}
