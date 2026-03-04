using GameVault.ViewModels;
using System.Windows;
using System.Windows.Forms;
using System.Drawing;

namespace GameVault.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel? _vm;
    private NotifyIcon?              _trayIcon;
    private bool                     _forceClose;

    public MainWindow(MainViewModel vm)
    {
        Program.Log("MainWindow ctor start");
        InitializeComponent();
        Program.Log("MainWindow InitializeComponent OK");
        _vm         = vm;
        DataContext = vm;
        Program.Log("MainWindow ctor done");
    }

    // Tray is initialized AFTER window is shown to avoid WinForms handle issues
    private void InitTray()
    {
        try
        {
            Program.Log("InitTray start");
            _trayIcon = new NotifyIcon
            {
                Text    = "GameVault",
                Visible = true,
                Icon    = SystemIcons.Application
            };
            _trayIcon.DoubleClick += (_, _) => ShowFromTray();

            var menu = new ContextMenuStrip();
            menu.Items.Add("Открыть GameVault",  null, (_, _) => ShowFromTray());
            menu.Items.Add("Сканировать сейчас", null, (_, _) =>
                Dispatcher.Invoke(() => _vm?.ScanNowCommand.Execute(null)));
            menu.Items.Add("-");
            menu.Items.Add("Выйти", null, (_, _) =>
                Dispatcher.Invoke(ForceClose));
            _trayIcon.ContextMenuStrip   = menu;
            _trayIcon.BalloonTipTitle    = "GameVault";
            _trayIcon.BalloonTipText     = "Работает в фоне. Дважды кликните для открытия.";
            Program.Log("InitTray done");
        }
        catch (Exception ex)
        {
            Program.Log($"InitTray FAILED: {ex.Message}");
            // Tray is optional - continue without it
        }
    }

    private void ShowFromTray()
    {
        Dispatcher.Invoke(() =>
        {
            Show();
            WindowState = WindowState.Normal;
            Activate();
        });
    }

    private void ForceClose()
    {
        _forceClose = true;
        Close();
    }

    protected override async void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        Program.Log("OnContentRendered - initializing tray and viewmodel");

        // Initialize tray AFTER window is shown and WinForms pump is ready
        InitTray();

        if (_vm is not null)
        {
            try
            {
                await _vm.InitializeAsync();
                Program.Log("InitializeAsync done");
            }
            catch (Exception ex)
            {
                Program.Log($"InitializeAsync FAILED: {ex}");
            }
        }
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!_forceClose && _vm?.SettingsVm.MinimizeToTray == true)
        {
            e.Cancel = true;
            Hide();
            _trayIcon?.ShowBalloonTip(1500);
            return;
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        Program.Log("OnClosed - shutting down");
        _vm?.Shutdown();
        _trayIcon?.Dispose();
        base.OnClosed(e);
        System.Windows.Application.Current.Shutdown();
    }

    private void TitleBar_MouseLeftButtonDown(object sender,
        System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
            WindowState = WindowState == WindowState.Maximized
                ? WindowState.Normal : WindowState.Maximized;
        else
            DragMove();
    }

    private void Window_StateChanged(object sender, EventArgs e)
    {
        if (WindowState == WindowState.Minimized &&
            _vm?.SettingsVm.MinimizeToTray == true)
        {
            Hide();
            _trayIcon?.ShowBalloonTip(1500);
        }
    }

    private void MinimizeToTray_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        _trayIcon?.ShowBalloonTip(1500);
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e)
        => WindowState = WindowState.Minimized;

    private void MaximizeButton_Click(object sender, RoutedEventArgs e)
        => WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal : WindowState.Maximized;

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        if (_vm?.SettingsVm.MinimizeToTray == true)
            MinimizeToTray_Click(sender, e);
        else
            ForceClose();
    }
}
