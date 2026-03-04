using GameVault.Models;
using GameVault.Services.Interfaces;
using System.IO;
using System.Text.Json;

namespace GameVault.Services.Detectors;

/// <summary>
/// Detects Epic Games titles by scanning the EpicGamesLauncher manifests directory.
/// Each installed game has a .item JSON file in the manifests folder.
/// </summary>
public sealed class EpicDetector : IGameDetector
{
    public PlatformType PlatformType => PlatformType.EpicGames;

    private static readonly string ManifestPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "Epic", "EpicGamesLauncher", "Data", "Manifests");

    public bool IsAvailable() => Directory.Exists(ManifestPath);

    public async Task<IReadOnlyList<DetectedGame>> DetectGamesAsync(CancellationToken ct = default)
    {
        if (!IsAvailable()) return [];

        var games = new List<DetectedGame>();

        foreach (var file in Directory.EnumerateFiles(ManifestPath, "*.item"))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var game = await ParseManifestAsync(file, ct);
                if (game is not null) games.Add(game);
            }
            catch { /* skip malformed manifests */ }
        }

        return games;
    }

    private static async Task<DetectedGame?> ParseManifestAsync(string path, CancellationToken ct)
    {
        await using var stream = File.OpenRead(path);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        var root = doc.RootElement;

        if (!root.TryGetProperty("DisplayName", out var nameProp)) return null;
        if (!root.TryGetProperty("CatalogItemId", out var idProp)) return null;

        var name = nameProp.GetString();
        var id   = idProp.GetString();
        if (name is null || id is null) return null;

        root.TryGetProperty("LaunchExecutable", out var execProp);
        root.TryGetProperty("InstallLocation", out var installProp);

        string? exe = null;
        if (execProp.ValueKind == JsonValueKind.String &&
            installProp.ValueKind == JsonValueKind.String)
        {
            exe = Path.Combine(installProp.GetString()!, execProp.GetString()!);
        }

        return new DetectedGame(
            ExternalId:    id,
            Name:          name,
            ExecutablePath: exe,
            LaunchUri:     $"com.epicgames.launcher://apps/{id}?action=launch&silent=true",
            ProcessName:   Path.GetFileNameWithoutExtension(execProp.GetString() ?? ""),
            Platform:      PlatformType.EpicGames);
    }
}
