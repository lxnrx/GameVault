using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameVault.Data;
using GameVault.Models;
using GameVault.Services;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Win32;
using SkiaSharp;
using System.Collections.ObjectModel;
using System.Text.Json;

namespace GameVault.ViewModels;

// ─── StatisticsViewModel ─────────────────────────────────────────────────────

public sealed partial class StatisticsViewModel : BaseViewModel
{
    private readonly IDbContextFactory<AppDbContext> _dbFactory;

    [ObservableProperty] private int    _totalGames;
    [ObservableProperty] private double _totalHours;
    [ObservableProperty] private int    _completedGames;
    [ObservableProperty] private double _avgSessionHours;

    [ObservableProperty] private ISeries[] _playTimeSeries = [];
    [ObservableProperty] private ISeries[] _platformSeries = [];
    [ObservableProperty] private ISeries[] _weekdaySeries  = [];
    [ObservableProperty] private Axis[]    _playTimeXAxes  = [];
    [ObservableProperty] private Axis[]    _playTimeYAxes  = [];
    [ObservableProperty] private Axis[]    _weekdayXAxes   = [];

    public ObservableCollection<TopGameEntry> TopGames { get; } = [];

    public StatisticsViewModel(IDbContextFactory<AppDbContext> dbFactory)
        => _dbFactory = dbFactory;

    [RelayCommand]
    public async Task LoadAsync(CancellationToken ct = default)
    {
        await RunSafeAsync(async () =>
        {
            await using var db = await _dbFactory.CreateDbContextAsync(ct);
            var games    = await db.Games.Include(g => g.Platform).AsNoTracking().ToListAsync(ct);
            var sessions = await db.Sessions.AsNoTracking().ToListAsync(ct);

            BuildSummary(games, sessions);
            BuildTopGames(games);
            BuildPlayTimeSeries(sessions);
            BuildPlatformSeries(games);
            BuildWeekdaySeries(sessions);
        });
    }

    private void BuildSummary(List<Game> games, List<Session> sessions)
    {
        TotalGames      = games.Count;
        TotalHours      = Math.Round(games.Sum(g => g.TotalPlayTime.TotalHours), 1);
        CompletedGames  = games.Count(g => g.Status == GameStatus.Completed);
        AvgSessionHours = sessions.Count > 0
            ? Math.Round(sessions.Average(s => s.Duration.TotalHours), 2) : 0;
    }

    private void BuildTopGames(List<Game> games)
    {
        TopGames.Clear();
        int rank = 1;
        foreach (var g in games.OrderByDescending(g => g.TotalPlayTimeTicks).Take(10))
            TopGames.Add(new TopGameEntry(rank++, g.Name, g.TotalPlayTime, g.CoverImagePath));
    }

    private void BuildPlayTimeSeries(List<Session> sessions)
    {
        var last30 = Enumerable.Range(0, 30)
            .Select(i => DateTime.Today.AddDays(-29 + i))
            .ToDictionary(d => d, _ => 0.0);

        foreach (var s in sessions.Where(s => s.EndedAt.HasValue
                                           && s.StartedAt >= DateTime.Today.AddDays(-29)))
        {
            var day = s.StartedAt.Date;
            if (last30.ContainsKey(day)) last30[day] += s.Duration.TotalHours;
        }

        var accent = SKColor.Parse("#4EE1FF");
        PlayTimeSeries =
        [
            new LineSeries<DateTimePoint>
            {
                Values       = last30.Select(kv => new DateTimePoint(kv.Key, Math.Round(kv.Value, 2))).ToList(),
                Fill         = new SolidColorPaint(accent.WithAlpha(25)),
                Stroke       = new SolidColorPaint(accent, 2),
                GeometrySize = 4,
                GeometryFill = new SolidColorPaint(accent),
                Name         = "Часов сыграно"
            }
        ];

        PlayTimeXAxes = [new DateTimeAxis(TimeSpan.FromDays(1), d => d.ToString("dd.MM"))
        {
            LabelsPaint     = new SolidColorPaint(SKColor.Parse("#A8B0BD")),
            SeparatorsPaint = new SolidColorPaint(SKColor.Parse("#1AFFFFFF"))
        }];
        PlayTimeYAxes = [new Axis
        {
            LabelsPaint     = new SolidColorPaint(SKColor.Parse("#A8B0BD")),
            SeparatorsPaint = new SolidColorPaint(SKColor.Parse("#1AFFFFFF")),
            Labeler         = v => $"{v:F1}ч"
        }];
    }

    public ObservableCollection<PlatformLegendEntry> PlatformLegend { get; } = [];

    private void BuildPlatformSeries(List<Game> games)
    {
        var byPlatform = games
            .GroupBy(g => g.Platform.Name)
            .Select(g => (Name: g.Key, Hours: g.Sum(x => x.TotalPlayTime.TotalHours)))
            .OrderByDescending(x => x.Hours)
            .ToList();

        var palette = new[] { "#4EE1FF", "#FF5CA8", "#A78BFA", "#34D399", "#FBBF24", "#F87171", "#60A5FA" };

        PlatformSeries = byPlatform
            .Select((item, i) => (ISeries)new PieSeries<double>
            {
                Values = [Math.Round(item.Hours, 1)],
                Name   = item.Name,
                Fill   = new SolidColorPaint(SKColor.Parse(palette[i % palette.Length]))
            })
            .ToArray();

        // Manual legend (LiveCharts built-in legend crashes in WPF rc2)
        PlatformLegend.Clear();
        for (int i = 0; i < byPlatform.Count; i++)
        {
            var item = byPlatform[i];
            PlatformLegend.Add(new PlatformLegendEntry(
                item.Name,
                palette[i % palette.Length],
                item.Hours));
        }
    }

    private void BuildWeekdaySeries(List<Session> sessions)
    {
        var days  = Enum.GetValues<DayOfWeek>().OrderBy(d => (int)d).ToArray();
        var byDay = days.ToDictionary(d => d, _ => 0.0);
        foreach (var s in sessions.Where(s => s.EndedAt.HasValue))
            byDay[s.StartedAt.DayOfWeek] += s.Duration.TotalHours;

        WeekdaySeries =
        [
            new ColumnSeries<double>
            {
                Values = days.Select(d => Math.Round(byDay[d], 1)).ToList(),
                Fill   = new SolidColorPaint(SKColor.Parse("#FF5CA8")),
                Name   = "Часов по дням"
            }
        ];

        var dayNames = new[] { "Вс", "Пн", "Вт", "Ср", "Чт", "Пт", "Сб" };
        WeekdayXAxes = [new Axis
        {
            Labels          = days.Select(d => dayNames[(int)d]).ToList(),
            LabelsPaint     = new SolidColorPaint(SKColor.Parse("#A8B0BD")),
            SeparatorsPaint = new SolidColorPaint(SKColor.Parse("#1AFFFFFF"))
        }];
    }
}

public sealed record TopGameEntry(int Rank, string Name, TimeSpan PlayTime, string? CoverPath)
{
    public string PlayTimeFormatted =>
        PlayTime.TotalHours < 1 ? $"{(int)PlayTime.TotalMinutes}м"
            : $"{PlayTime.TotalHours:F0}ч";
}

// ─── SettingsViewModel ────────────────────────────────────────────────────────

public sealed partial class SettingsViewModel : BaseViewModel
{
    private readonly ExportService   _export;
    private readonly MetadataService _metadata;

    [ObservableProperty] private string _steamApiKey            = string.Empty;
    [ObservableProperty] private bool   _isDarkTheme            = true;
    [ObservableProperty] private string _accentColor            = "#4EE1FF";
    [ObservableProperty] private int    _autoScanIntervalMinutes = 30;
    [ObservableProperty] private bool   _enableSessionTracking  = true;

    // ── New system settings ──
    [ObservableProperty] private bool _autostartWithWindows;
    [ObservableProperty] private bool _minimizeToTray         = true;
    [ObservableProperty] private bool _startMinimized;

    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "GameVault", "settings.json");

    private const string RegistryRunKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string AppName        = "GameVault";

    public SettingsViewModel(ExportService export, MetadataService metadata)
    {
        _export   = export;
        _metadata = metadata;
        Load();
    }

    partial void OnSteamApiKeyChanged(string value) => _metadata.SetSteamApiKey(value);

    partial void OnAutostartWithWindowsChanged(bool value) => ApplyAutostart(value);

    private void ApplyAutostart(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RegistryRunKey, writable: true);
            if (key is null) return;
            if (enable)
                key.SetValue(AppName, $"\"{Environment.ProcessPath}\"");
            else
                key.DeleteValue(AppName, throwOnMissingValue: false);
        }
        catch { /* ignore registry errors */ }
    }

    private void Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json  = File.ReadAllText(SettingsPath);
                var saved = JsonSerializer.Deserialize<SavedSettings>(json);
                if (saved is not null)
                {
                    SteamApiKey             = saved.SteamApiKey ?? "";
                    IsDarkTheme             = saved.IsDarkTheme;
                    AccentColor             = saved.AccentColor ?? "#4EE1FF";
                    AutoScanIntervalMinutes = saved.AutoScanIntervalMinutes;
                    EnableSessionTracking   = saved.EnableSessionTracking;
                    MinimizeToTray          = saved.MinimizeToTray;
                    StartMinimized          = saved.StartMinimized;
                }
            }

            // Sync autostart from registry
            using var key = Registry.CurrentUser.OpenSubKey(RegistryRunKey);
            AutostartWithWindows = key?.GetValue(AppName) is not null;
        }
        catch { /* use defaults */ }
    }

    [RelayCommand]
    private void Save()
    {
        try
        {
            _metadata.SetSteamApiKey(SteamApiKey);
            ApplyAutostart(AutostartWithWindows);

            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            var json = JsonSerializer.Serialize(new SavedSettings
            {
                SteamApiKey             = SteamApiKey,
                IsDarkTheme             = IsDarkTheme,
                AccentColor             = AccentColor,
                AutoScanIntervalMinutes = AutoScanIntervalMinutes,
                EnableSessionTracking   = EnableSessionTracking,
                MinimizeToTray          = MinimizeToTray,
                StartMinimized          = StartMinimized
            }, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(SettingsPath, json);
            ErrorMessage = null;
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Ошибка сохранения: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task ExportCsvAsync()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title    = "Экспорт библиотеки",
            Filter   = "CSV файлы (*.csv)|*.csv",
            FileName = $"GameVault_{DateTime.Now:yyyyMMdd}.csv"
        };
        if (dlg.ShowDialog() != true) return;
        await RunSafeAsync(() => _export.ExportLibraryCsvAsync(dlg.FileName));
    }

    [RelayCommand]
    private async Task BackupDatabaseAsync()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title    = "Резервная копия",
            Filter   = "JSON файлы (*.json)|*.json",
            FileName = $"GameVault_Backup_{DateTime.Now:yyyyMMdd}.json"
        };
        if (dlg.ShowDialog() != true) return;
        await RunSafeAsync(() => _export.BackupDatabaseAsync(dlg.FileName));
    }

    private sealed class SavedSettings
    {
        public string? SteamApiKey            { get; set; }
        public bool    IsDarkTheme            { get; set; } = true;
        public string? AccentColor            { get; set; }
        public int     AutoScanIntervalMinutes { get; set; } = 30;
        public bool    EnableSessionTracking  { get; set; } = true;
        public bool    MinimizeToTray         { get; set; } = true;
        public bool    StartMinimized         { get; set; }
    }
}

public sealed record PlatformLegendEntry(string Name, string Color, double Hours);
