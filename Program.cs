using System;
using System.IO;
using System.Windows;

namespace GameVault;

public static class Program
{
    private static readonly string LogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "GameVault", "startup.log");

    [STAThread]
    public static void Main()
    {
        // Ensure log directory exists
        Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
        Log("=== GameVault starting ===");

        try
        {
            Log("Creating App...");
            var app = new App();
            Log("App created, calling Run()...");
            app.Run();
            Log("App.Run() returned normally.");
        }
        catch (Exception ex)
        {
            Log($"FATAL: {ex}");
            try
            {
                MessageBox.Show(ex.ToString(), "Fatal Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
            catch (Exception mex)
            {
                Log($"MessageBox also failed: {mex}");
            }
        }
    }

    public static void Log(string msg)
    {
        try
        {
            File.AppendAllText(LogPath,
                $"[{DateTime.Now:HH:mm:ss.fff}] {msg}{Environment.NewLine}");
        }
        catch { /* ignore log errors */ }
    }
}
