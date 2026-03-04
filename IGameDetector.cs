using GameVault.Models;

namespace GameVault.Services.Interfaces;

/// <summary>
/// Contract for platform-specific game detectors.
/// Each implementation scans a specific launcher and returns discovered games.
/// </summary>
public interface IGameDetector
{
    PlatformType PlatformType { get; }

    /// <summary>Returns true when the platform is installed on the current machine.</summary>
    bool IsAvailable();

    /// <summary>Scans and returns all detected games for this platform.</summary>
    Task<IReadOnlyList<DetectedGame>> DetectGamesAsync(CancellationToken ct = default);
}

/// <summary>Raw detection result before DB persistence.</summary>
public sealed record DetectedGame(
    string ExternalId,
    string Name,
    string? ExecutablePath,
    string? LaunchUri,
    string? ProcessName,
    PlatformType Platform);
