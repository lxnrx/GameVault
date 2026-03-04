using GameVault.Models;
using GameVault.Services.Interfaces;
using Microsoft.Win32;
using System.IO;
using System.Text.RegularExpressions;

namespace GameVault.Services.Detectors;

public sealed partial class SteamDetector : IGameDetector
{
    public PlatformType PlatformType => PlatformType.Steam;

    private static string? GetSteamPath()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Valve\Steam");
        return key?.GetValue("SteamPath") as string;
    }

    public bool IsAvailable() => GetSteamPath() is not null;

    public async Task<IReadOnlyList<DetectedGame>> DetectGamesAsync(CancellationToken ct = default)
    {
        var steamPath = GetSteamPath();
        if (steamPath is null) return [];

        var libraries = await GetLibraryPathsAsync(steamPath, ct);
        var games     = new List<DetectedGame>();

        foreach (var library in libraries)
        {
            ct.ThrowIfCancellationRequested();
            var steamapps = Path.Combine(library, "steamapps");
            if (!Directory.Exists(steamapps)) continue;

            foreach (var manifest in Directory.EnumerateFiles(steamapps, "appmanifest_*.acf"))
            {
                var game = await ParseManifestAsync(manifest, ct);
                if (game is not null) games.Add(game);
            }
        }

        return games;
    }

    private static async Task<List<string>> GetLibraryPathsAsync(
        string steamPath, CancellationToken ct)
    {
        var paths   = new List<string> { steamPath };
        var vdfPath = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(vdfPath)) return paths;

        var content = await File.ReadAllTextAsync(vdfPath, ct);
        foreach (Match m in PathRegex().Matches(content))
            paths.Add(m.Groups[1].Value.Replace(@"\\", @"\"));

        return paths;
    }

    private static async Task<DetectedGame?> ParseManifestAsync(
        string path, CancellationToken ct)
    {
        try
        {
            var content = await File.ReadAllTextAsync(path, ct);
            var appId   = Extract(content, "appid");
            var name    = Extract(content, "name");
            if (appId is null || name is null) return null;

            // StateFlags == 4 means fully installed — skip anything else
            var stateFlags = int.TryParse(Extract(content, "StateFlags"), out var sf) ? sf : 0;
            if (stateFlags != 4) return null;

            return new DetectedGame(
                ExternalId:    appId,
                Name:          name,
                ExecutablePath: null,
                LaunchUri:     $"steam://rungameid/{appId}",
                ProcessName:   null,
                Platform:      PlatformType.Steam);
        }
        catch { return null; }
    }

    private static string? Extract(string content, string key)
    {
        var m = Regex.Match(content,
            $"\"{key}\"\\s+\"([^\"]+)\"",
            RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : null;
    }

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"")]
    private static partial Regex PathRegex();
}
