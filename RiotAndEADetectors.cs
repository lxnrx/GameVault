using GameVault.Models;
using GameVault.Services.Interfaces;
using Microsoft.Win32;
using System.IO;

namespace GameVault.Services.Detectors;

/// <summary>
/// Detects Riot Games titles (League of Legends, Valorant, TFT, etc.)
/// by inspecting the Windows registry and known install paths.
/// </summary>
public sealed class RiotDetector : IGameDetector
{
    public PlatformType PlatformType => PlatformType.Riot;

    private static readonly IReadOnlyDictionary<string, (string Name, string Process)> KnownGames =
        new Dictionary<string, (string, string)>
        {
            ["valorant"]         = ("VALORANT",           "VALORANT-Win64-Shipping"),
            ["league_of_legends"]= ("League of Legends",  "LeagueClient"),
            ["teamfight_tactics"]= ("Teamfight Tactics",  "LeagueClient"),
            ["wild_rift"]        = ("Wild Rift",          "WildRift"),
        };

    public bool IsAvailable()
    {
        using var key = Registry.LocalMachine.OpenSubKey(
            @"SOFTWARE\WOW6432Node\Riot Games\Riot Client");
        return key is not null;
    }

    public Task<IReadOnlyList<DetectedGame>> DetectGamesAsync(CancellationToken ct = default)
    {
        var games = new List<DetectedGame>();

        using var key = Registry.LocalMachine.OpenSubKey(
            @"SOFTWARE\WOW6432Node\Riot Games");

        if (key is null) return Task.FromResult<IReadOnlyList<DetectedGame>>(games);

        foreach (var subKeyName in key.GetSubKeyNames())
        {
            ct.ThrowIfCancellationRequested();
            if (subKeyName.Equals("Riot Client", StringComparison.OrdinalIgnoreCase)) continue;

            using var subKey = key.OpenSubKey(subKeyName);
            var installPath = subKey?.GetValue("Location") as string;
            if (installPath is null || !Directory.Exists(installPath)) continue;

            var id = subKeyName.ToLowerInvariant().Replace(" ", "_");
            var (name, process) = KnownGames.TryGetValue(id, out var info) ? info : (subKeyName, subKeyName);

            games.Add(new DetectedGame(
                ExternalId:    id,
                Name:          name,
                ExecutablePath: installPath,
                LaunchUri:     $"riot-client://launch-product?product={id}&platform=windows",
                ProcessName:   process,
                Platform:      PlatformType.Riot));
        }

        return Task.FromResult<IReadOnlyList<DetectedGame>>(games);
    }
}

/// <summary>
/// Detects EA App (formerly Origin) titles by scanning the EA manifest directory.
/// </summary>
public sealed class EADetector : IGameDetector
{
    public PlatformType PlatformType => PlatformType.EA;

    private static readonly string[] ManifestPaths =
    [
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "EA", "EADesktop", "Catalogs"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Origin", "LocalContent"),
    ];

    public bool IsAvailable()
    {
        using var key = Registry.LocalMachine.OpenSubKey(
            @"SOFTWARE\WOW6432Node\Electronic Arts\EA Desktop");
        return key is not null;
    }

    public async Task<IReadOnlyList<DetectedGame>> DetectGamesAsync(CancellationToken ct = default)
    {
        var games = new List<DetectedGame>();

        foreach (var basePath in ManifestPaths)
        {
            if (!Directory.Exists(basePath)) continue;

            foreach (var dir in Directory.EnumerateDirectories(basePath))
            {
                ct.ThrowIfCancellationRequested();
                var mfxFile = Directory.EnumerateFiles(dir, "*.mfx").FirstOrDefault()
                           ?? Directory.EnumerateFiles(dir, "*.mft").FirstOrDefault();

                if (mfxFile is null) continue;

                try
                {
                    var game = await ParseMfxAsync(mfxFile, ct);
                    if (game is not null) games.Add(game);
                }
                catch { /* skip malformed */ }
            }
        }

        return games;
    }

    private static async Task<DetectedGame?> ParseMfxAsync(string path, CancellationToken ct)
    {
        var content = await File.ReadAllTextAsync(path, ct);

        // Simple XML-like extraction from EA manifest
        var name     = ExtractValue(content, "gameTitle") ?? ExtractValue(content, "softwareName");
        var id       = ExtractValue(content, "contentID") ?? ExtractValue(content, "id");
        var exe      = ExtractValue(content, "executeEXE") ?? ExtractValue(content, "executable");
        var basePath = ExtractValue(content, "baseInstallPath");

        if (name is null || id is null) return null;

        var fullExe = (basePath is not null && exe is not null)
            ? Path.Combine(basePath, exe)
            : exe;

        return new DetectedGame(
            ExternalId:    id,
            Name:          name,
            ExecutablePath: fullExe,
            LaunchUri:     $"origin2://game/launch?offerIds={id}",
            ProcessName:   Path.GetFileNameWithoutExtension(exe ?? ""),
            Platform:      PlatformType.EA);
    }

    private static string? ExtractValue(string xml, string tag)
    {
        var start = xml.IndexOf($"<{tag}>", StringComparison.OrdinalIgnoreCase);
        if (start < 0) return null;
        start += tag.Length + 2;
        var end = xml.IndexOf($"</{tag}>", start, StringComparison.OrdinalIgnoreCase);
        return end > start ? xml[start..end].Trim() : null;
    }
}
