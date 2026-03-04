using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameVault.Services;

namespace GameVault.ViewModels;

public sealed partial class MainViewModel : BaseViewModel
{
    private readonly LibraryViewModel    _libraryVm;
    private readonly StatisticsViewModel _statisticsVm;
    private readonly BackgroundScanner   _scanner;
    private readonly SessionTracker      _sessionTracker;

    // Exposed so MainWindow can access tray/autostart settings
    public SettingsViewModel SettingsVm { get; }

    [ObservableProperty] private BaseViewModel _currentView  = null!;
    [ObservableProperty] private bool   _isLibraryActive    = true;
    [ObservableProperty] private bool   _isStatisticsActive;
    [ObservableProperty] private bool   _isSettingsActive;
    [ObservableProperty] private string _statusMessage      = "Готов";
    [ObservableProperty] private bool   _isScanning;
    [ObservableProperty] private int    _newGamesBadge;

    public MainViewModel(
        LibraryViewModel    libraryVm,
        StatisticsViewModel statisticsVm,
        SettingsViewModel   settingsVm,
        BackgroundScanner   scanner,
        SessionTracker      sessionTracker)
    {
        _libraryVm      = libraryVm;
        _statisticsVm   = statisticsVm;
        SettingsVm       = settingsVm;
        _scanner        = scanner;
        _sessionTracker = sessionTracker;

        CurrentView = libraryVm;

        _scanner.ScanCompleted += async (_, e) =>
        {
            NewGamesBadge += e.NewGames;
            StatusMessage = e.Error is not null
                ? $"Ошибка скана: {e.Error}"
                : e.NewGames > 0 ? $"Авто-скан: +{e.NewGames} игр" : "Готов";

            // Перезагружаем библиотеку после каждого скана.
            // На первом запуске LoadAsync отрабатывает до того, как сканер добавил игры в БД.
            await _libraryVm.LoadAsync();
        };

        _sessionTracker.SessionStarted += (_, e) =>
            StatusMessage = $"▶ Отслеживается: {e.GameName}";
        _sessionTracker.SessionEnded += (_, _) =>
            StatusMessage = "Готов";
    }

    public async Task InitializeAsync()
    {
        try
        {
            // 1. Загружаем то что уже есть в БД
            StatusMessage = "Загрузка библиотеки…";
            await _libraryVm.LoadAsync();
            StatusMessage = "Готов";

            if (SettingsVm.EnableSessionTracking)
                _sessionTracker.Start();

            // 2. Сразу запускаем первый скан в фоне (не ждём 8 секунд).
            //    ScanCompleted автоматически перезагрузит библиотеку.
            IsScanning    = true;
            StatusMessage = "Сканирование библиотек…";
            _ = Task.Run(async () =>
            {
                try
                {
                    await _scanner.ScanAllAsync();
                }
                finally
                {
                    IsScanning = false;
                    // После первого скана запускаем периодический таймер
                    _scanner.Start(TimeSpan.FromMinutes(
                        Math.Max(5, SettingsVm.AutoScanIntervalMinutes)));
                }
            });
        }
        catch (Exception ex)
        {
            StatusMessage = $"Ошибка: {ex.Message}";
        }
    }

    [RelayCommand]
    private void Navigate(string viewStr)
    {
        var view = Enum.TryParse<ViewType>(viewStr, out var v) ? v : ViewType.Library;
        IsLibraryActive    = view == ViewType.Library;
        IsStatisticsActive = view == ViewType.Statistics;
        IsSettingsActive   = view == ViewType.Settings;

        CurrentView = view switch
        {
            ViewType.Statistics => _statisticsVm,
            ViewType.Settings   => SettingsVm,
            _                   => _libraryVm
        };

        // Перезагружаем данные при каждом переключении вкладки
        if (view == ViewType.Statistics)
            _ = _statisticsVm.LoadAsync();
        else if (view == ViewType.Library)
            _ = _libraryVm.LoadAsync();
    }

    [RelayCommand]
    private async Task ScanNowAsync()
    {
        IsScanning    = true;
        StatusMessage = "Сканирование библиотек…";
        try
        {
            var result = await _scanner.ScanAllAsync();
            if (result.Error is not null)
                StatusMessage = $"Ошибка: {result.Error}";
            else if (result.NewGames > 0)
                StatusMessage = $"Найдено {result.NewGames} новых игр";
            else
                StatusMessage = "Скан завершён — новых игр нет";

            if (result.NewGames > 0)
                await _libraryVm.LoadAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Ошибка скана: {ex.Message}";
        }
        finally
        {
            IsScanning = false;
        }
    }

    public void Shutdown()
    {
        _scanner.Stop();
        _sessionTracker.Stop();
    }
}
