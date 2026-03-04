using GameVault.Data;
using GameVault.Services;
using GameVault.Services.Detectors;
using GameVault.Services.Interfaces;
using GameVault.ViewModels;
using GameVault.Views;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.IO;
using System.Windows;

namespace GameVault;

public partial class App : Application
{
    private IServiceProvider? _services;

    public App()
    {
        Program.Log("App() constructor start");
        InitializeComponent();
        Program.Log("App() constructor end - InitializeComponent OK");
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        Program.Log("OnStartup begin");
        base.OnStartup(e);

        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        DispatcherUnhandledException += (_, ex) =>
        {
            Program.Log($"DispatcherUnhandledException: {ex.Exception}");
            MessageBox.Show(ex.Exception.ToString(), "Unhandled Error",
                MessageBoxButton.OK, MessageBoxImage.Error);
            ex.Handled = true;
        };

        try
        {
            Program.Log("Building service provider...");
            _services = BuildServiceProvider();
            Program.Log("Service provider built OK");

            Program.Log("Initializing database...");
            var factory = _services.GetRequiredService<IDbContextFactory<AppDbContext>>();
            using var db = factory.CreateDbContext();
            db.Initialize();
            Program.Log("Database initialized OK");

            Program.Log("Creating MainWindow...");
            var win = _services.GetRequiredService<MainWindow>();
            Program.Log("MainWindow created OK, calling Show()...");
            win.Show();
            Program.Log("MainWindow.Show() called OK");
        }
        catch (Exception ex)
        {
            Program.Log($"OnStartup EXCEPTION: {ex}");
            MessageBox.Show(ex.ToString(), "Startup Error",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private static IServiceProvider BuildServiceProvider()
    {
        var services = new ServiceCollection();

        services.AddDbContextFactory<AppDbContext>(lifetime: ServiceLifetime.Singleton);

        services.AddSingleton<IGameDetector, SteamDetector>();
        services.AddSingleton<IGameDetector, EpicDetector>();
        services.AddSingleton<IGameDetector, RiotDetector>();
        services.AddSingleton<IGameDetector, EADetector>();

        services.AddSingleton<MetadataService>();
        services.AddSingleton<SessionTracker>();
        services.AddSingleton<ExportService>();
        services.AddSingleton<BackgroundScanner>();

        services.AddSingleton<LibraryViewModel>();
        services.AddSingleton<StatisticsViewModel>();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<MainViewModel>();
        services.AddSingleton<MainWindow>();

        return services.BuildServiceProvider();
    }
}
