using GameVault.Models;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GameVault.Converters;

[ValueConversion(typeof(bool), typeof(Visibility))]
public sealed class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object v, Type t, object p, CultureInfo c)
        => v is true ? Visibility.Visible : Visibility.Collapsed;
    public object ConvertBack(object v, Type t, object p, CultureInfo c)
        => v is Visibility.Visible;
}

[ValueConversion(typeof(bool), typeof(Visibility))]
public sealed class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object v, Type t, object p, CultureInfo c)
        => v is true ? Visibility.Collapsed : Visibility.Visible;
    public object ConvertBack(object v, Type t, object p, CultureInfo c)
        => v is not Visibility.Visible;
}

/// <summary>
/// Collapsed when value is null, empty string, OR integer 0.
/// Visible otherwise.
/// </summary>
[ValueConversion(typeof(object), typeof(Visibility))]
public sealed class NullToVisibilityConverter : IValueConverter
{
    public object Convert(object v, Type t, object p, CultureInfo c)
        => IsNullOrEmpty(v) ? Visibility.Collapsed : Visibility.Visible;
    public object ConvertBack(object v, Type t, object p, CultureInfo c)
        => throw new NotSupportedException();

    internal static bool IsNullOrEmpty(object v) =>
        v is null
        || (v is string s && string.IsNullOrEmpty(s))
        || (v is int i && i == 0);
}

/// <summary>
/// Visible when value is null, empty string, OR integer 0.
/// Collapsed otherwise.
/// </summary>
[ValueConversion(typeof(object), typeof(Visibility))]
public sealed class NotNullToVisibilityConverter : IValueConverter
{
    public object Convert(object v, Type t, object p, CultureInfo c)
        => NullToVisibilityConverter.IsNullOrEmpty(v) ? Visibility.Visible : Visibility.Collapsed;
    public object ConvertBack(object v, Type t, object p, CultureInfo c)
        => throw new NotSupportedException();
}

[ValueConversion(typeof(TimeSpan), typeof(string))]
public sealed class TimeSpanToStringConverter : IValueConverter
{
    public object Convert(object v, Type t, object p, CultureInfo c)
    {
        if (v is not TimeSpan ts) return "0 мин";
        if (ts.TotalHours >= 100) return $"{(int)ts.TotalHours}ч";
        if (ts.TotalHours >= 1)   return $"{ts.TotalHours:F1}ч";
        return $"{(int)ts.TotalMinutes}м";
    }
    public object ConvertBack(object v, Type t, object p, CultureInfo c)
        => throw new NotSupportedException();
}

[ValueConversion(typeof(GameStatus), typeof(string))]
public sealed class GameStatusToLabelConverter : IValueConverter
{
    public object Convert(object v, Type t, object p, CultureInfo c)
        => v is GameStatus s ? s switch
        {
            GameStatus.Playing   => "▶ Играю",
            GameStatus.Completed => "✓ Пройдено",
            GameStatus.Dropped   => "✗ Брошено",
            GameStatus.Planned   => "◉ Запланировано",
            GameStatus.Platinum  => "🏆 Платина",
            _                    => "—"
        } : "—";
    public object ConvertBack(object v, Type t, object p, CultureInfo c)
        => throw new NotSupportedException();
}

[ValueConversion(typeof(GameStatus), typeof(Brush))]
public sealed class GameStatusToColorConverter : IValueConverter
{
    public object Convert(object v, Type t, object p, CultureInfo c)
        => v is GameStatus s ? s switch
        {
            GameStatus.Playing   => new SolidColorBrush(Color.FromRgb(0x4E, 0xE1, 0xFF)),
            GameStatus.Completed => new SolidColorBrush(Color.FromRgb(0x34, 0xD3, 0x99)),
            GameStatus.Dropped   => new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71)),
            GameStatus.Planned   => new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24)),
            GameStatus.Platinum  => new SolidColorBrush(Color.FromRgb(0xFF, 0x5C, 0xA8)),
            _                    => new SolidColorBrush(Color.FromRgb(0xA8, 0xB0, 0xBD))
        } : new SolidColorBrush(Colors.Transparent);
    public object ConvertBack(object v, Type t, object p, CultureInfo c)
        => throw new NotSupportedException();
}

[ValueConversion(typeof(bool), typeof(string))]
public sealed class BoolToFavoriteIconConverter : IValueConverter
{
    public object Convert(object v, Type t, object p, CultureInfo c)
        => v is true ? "★" : "☆";
    public object ConvertBack(object v, Type t, object p, CultureInfo c)
        => throw new NotSupportedException();
}

/// <summary>
/// Loads an ImageSource from a local file path or http(s) URL.
/// Used for single-value Binding (PathToImage converter key).
/// </summary>
[ValueConversion(typeof(string), typeof(ImageSource))]
public sealed class PathToImageSourceConverter : IValueConverter
{
    public object? Convert(object value, Type t, object p, CultureInfo c)
        => LoadImage(value as string);

    public object ConvertBack(object v, Type t, object p, CultureInfo c)
        => throw new NotSupportedException();

    internal static BitmapImage? LoadImage(string? path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        try
        {
            if (path.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                // Remote URL: let WPF download asynchronously.
                // Do NOT set CacheOption=OnLoad (that would try to sync-download on UI thread).
                // Do NOT call Freeze() — the image is still downloading when we return.
                // WPF will update the Image control automatically via its own download mechanism.
                var bmp = new BitmapImage(new Uri(path));
                return bmp;
            }
            else
            {
                // Local file: load synchronously into memory so the file handle is released.
                if (!System.IO.File.Exists(path)) return null;
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption   = BitmapCacheOption.OnLoad;
                bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                bmp.UriSource     = new Uri(path, UriKind.Absolute);
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
        }
        catch { return null; }
    }
}

/// <summary>
/// MultiBinding converter: picks the first non-null/non-empty string from
/// the bound values, then converts it to a BitmapImage.
///
/// WHY: MultiBinding results bypass WPF's automatic type-converter pipeline,
/// so returning a raw string to Image.Source produces nothing.
/// We must return the fully constructed ImageSource here.
/// </summary>
public sealed class FirstNonNullConverter : IMultiValueConverter
{
    public object? Convert(object[] values, Type t, object p, CultureInfo c)
    {
        foreach (var v in values)
            if (v is string s && !string.IsNullOrEmpty(s))
                return PathToImageSourceConverter.LoadImage(s);
        return null;
    }

    public object[] ConvertBack(object v, Type[] t, object p, CultureInfo c)
        => throw new NotSupportedException();
}

[ValueConversion(typeof(PlatformType), typeof(string))]
public sealed class PlatformTypeToIconConverter : IValueConverter
{
    public object Convert(object v, Type t, object p, CultureInfo c)
        => v is PlatformType pt ? pt switch
        {
            PlatformType.Steam     => "🎮",
            PlatformType.EpicGames => "⚡",
            PlatformType.Riot      => "⚔",
            PlatformType.EA        => "🔶",
            PlatformType.BattleNet => "💙",
            PlatformType.GOG       => "🌌",
            PlatformType.Xbox      => "💚",
            _                      => "🎯"
        } : "🎯";
    public object ConvertBack(object v, Type t, object p, CultureInfo c)
        => throw new NotSupportedException();
}

[ValueConversion(typeof(bool), typeof(Brush))]
public sealed class ActiveSessionBrushConverter : IValueConverter
{
    private static readonly Brush Active   = new SolidColorBrush(Color.FromRgb(0x4E, 0xE1, 0xFF));
    private static readonly Brush Inactive = Brushes.Transparent;
    public object Convert(object v, Type t, object p, CultureInfo c)
        => v is true ? Active : Inactive;
    public object ConvertBack(object v, Type t, object p, CultureInfo c)
        => throw new NotSupportedException();
}
