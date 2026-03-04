using CsvHelper;
using CsvHelper.Configuration;
using GameVault.Data;
using GameVault.Models;
using GameVault.Services.Interfaces;
using Microsoft.EntityFrameworkCore;
using System.Globalization;
using System.IO;
using System.Text.Json;

namespace GameVault.Services;

public sealed class BackgroundScanner : IDisposable
{
    private readonly IReadOnlyList<IGameDetector>    _detectors;
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly MetadataService                 _metadata;
    private PeriodicTimer?         _timer;
    private CancellationTokenSource? _cts;

    public event EventHandler<ScanCompletedArgs>? ScanCompleted;
    public bool IsScanning { get; private set; }
    // Last error message for UI display
    public string? LastError { get; private set; }

    public BackgroundScanner(
        IEnumerable<IGameDetector>       detectors,
        IDbContextFactory<AppDbContext>  dbFactory,
        MetadataService                  metadata)
    {
        _detectors = detectors.ToList();
        _dbFactory = dbFactory;
        _metadata  = metadata;
    }

    public void Start(TimeSpan interval)
    {
        _cts   = new CancellationTokenSource();
        _timer = new PeriodicTimer(interval);
        _ = RunAsync(_cts.Token);
    }

    public void Stop() { _cts?.Cancel(); _timer?.Dispose(); }

    private async Task RunAsync(CancellationToken ct)
    {
        await ScanAllAsync(ct);
        while (_timer is not null && await _timer.WaitForNextTickAsync(ct))
            await ScanAllAsync(ct);
    }

    public async Task<ScanCompletedArgs> ScanAllAsync(CancellationToken ct = default)
    {
        IsScanning = true;
        LastError  = null;
        int newCount = 0, updatedCount = 0;

        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(ct);
            var platformMap = await db.Platforms.ToDictionaryAsync(p => p.Type, ct);

            // Load existing games once to avoid N+1 queries
            var existingKeys = await db.Games
                .Select(g => new { g.PlatformId, g.ExternalId })
                .ToListAsync(ct);
            var existingSet = existingKeys
                .Select(x => $"{x.PlatformId}|{x.ExternalId}")
                .ToHashSet();

            foreach (var detector in _detectors)
            {
                ct.ThrowIfCancellationRequested();

                if (!detector.IsAvailable()) continue;
                if (!platformMap.TryGetValue(detector.PlatformType, out var platform)) continue;

                IReadOnlyList<DetectedGame> detected;
                try { detected = await detector.DetectGamesAsync(ct); }
                catch (Exception ex)
                {
                    LastError = $"{detector.PlatformType}: {ex.Message}";
                    continue;
                }

                foreach (var det in detected)
                {
                    ct.ThrowIfCancellationRequested();

                    // Truncate ExternalId just in case
                    var externalId = det.ExternalId.Length > 500
                        ? det.ExternalId[..500] : det.ExternalId;

                    var key = $"{platform.Id}|{externalId}";
                    if (existingSet.Contains(key))
                    {
                        // Update path if changed
                        var existing = await db.Games.FirstOrDefaultAsync(
                            g => g.PlatformId == platform.Id && g.ExternalId == externalId, ct);
                        if (existing is not null && det.ExecutablePath is not null
                            && existing.ExecutablePath != det.ExecutablePath)
                        {
                            existing.ExecutablePath = det.ExecutablePath;
                            updatedCount++;
                        }
                    }
                    else
                    {
                        try
                        {
                            var game = await CreateGameAsync(det, platform, externalId, ct);
                            db.Games.Add(game);
                            existingSet.Add(key);

                            // Save one at a time to isolate failures
                            await db.SaveChangesAsync(ct);
                            newCount++;
                        }
                        catch (Exception ex)
                        {
                            // Skip this game, log error, continue scanning
                            LastError = $"Skip '{det.Name}': {GetInnerMessage(ex)}";
                            // Detach failed entity
                            foreach (var entry in db.ChangeTracker.Entries()
                                .Where(e => e.State == EntityState.Added).ToList())
                                entry.State = EntityState.Detached;
                        }
                    }
                }
            }

            // Save any remaining updates
            try { await db.SaveChangesAsync(ct); }
            catch { /* ignore update failures */ }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            LastError = GetInnerMessage(ex);
        }
        finally { IsScanning = false; }

        var result = new ScanCompletedArgs(newCount, updatedCount, LastError);
        ScanCompleted?.Invoke(this, result);
        return result;
    }

    private async Task<Game> CreateGameAsync(
        DetectedGame det, Platform platform, string externalId, CancellationToken ct)
    {
        var name = det.Name.Length > 500 ? det.Name[..500] : det.Name;

        var game = new Game
        {
            ExternalId     = externalId,
            Name           = name,
            ExecutablePath = det.ExecutablePath,
            LaunchUri      = det.LaunchUri,
            ProcessName    = det.ProcessName,
            PlatformId     = platform.Id,
            IsNew          = true,
            DateAdded      = DateTime.UtcNow
        };

        // Fetch metadata (failures are non-fatal)
        try
        {
            if (platform.Type == PlatformType.Steam)
            {
                // Always set direct CDN URL as fallback — works even without API key
                var steamCoverUrl = $"https://cdn.cloudflare.steamstatic.com/steam/apps/{externalId}/library_600x900.jpg";
                var steamBgUrl    = $"https://cdn.cloudflare.steamstatic.com/steam/apps/{externalId}/page_bg_generated_v6b.jpg";
                game.CoverImageUrl      = steamCoverUrl;
                game.BackgroundImageUrl = steamBgUrl;

                // Try to get richer metadata and cache locally
                var details = await _metadata.GetSteamDetailsAsync(externalId, ct);
                if (details is not null)
                {
                    game.Description = details.Description;
                    game.GenresRaw   = string.Join(", ", details.Genres);

                    // Try to cache cover locally; on failure the CDN URL is still available
                    var cachedCover = await _metadata.CacheImageAsync(steamCoverUrl, $"s_{externalId}_cover.jpg", ct);
                    if (cachedCover is not null) game.CoverImagePath = cachedCover;

                    var cachedBg = await _metadata.CacheImageAsync(steamBgUrl, $"s_{externalId}_bg.jpg", ct);
                    if (cachedBg is not null) game.BackgroundImagePath = cachedBg;
                }
            }
            else
            {
                var rawg = await _metadata.GetRawgDetailsAsync(det.Name, ct);
                if (rawg is not null)
                {
                    game.GenresRaw     = string.Join(", ", rawg.Genres);
                    game.CoverImageUrl = rawg.CoverUrl; // direct URL fallback

                    if (rawg.CoverUrl is not null)
                    {
                        var safeName = string.Concat(det.Name.Take(40))
                            .Replace(" ", "_")
                            .Replace(":", "")
                            .Replace("/", "");
                        var cached = await _metadata.CacheImageAsync(
                            rawg.CoverUrl, $"r_{safeName}_cover.jpg", ct);
                        if (cached is not null) game.CoverImagePath = cached;
                    }
                }
            }
        }
        catch { /* metadata is optional */ }

        return game;
    }

    private static string GetInnerMessage(Exception ex)
    {
        var inner = ex;
        while (inner.InnerException is not null) inner = inner.InnerException;
        return inner.Message;
    }

    public void Dispose() { _cts?.Cancel(); _cts?.Dispose(); _timer?.Dispose(); }
}

public sealed record ScanCompletedArgs(int NewGames, int UpdatedGames, string? Error = null);

// ─── ExportService ────────────────────────────────────────────────────────────

public sealed class ExportService
{
    private readonly IDbContextFactory<AppDbContext> _dbFactory;

    public ExportService(IDbContextFactory<AppDbContext> dbFactory)
        => _dbFactory = dbFactory;

    public async Task ExportLibraryCsvAsync(string filePath, CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct);
        var games = await db.Games.Include(g => g.Platform)
            .OrderBy(g => g.Name).AsNoTracking().ToListAsync(ct);

        var rows = games.Select(g => new GameCsvRow
        {
            Name       = g.Name,
            Platform   = g.Platform.Name,
            Status     = g.Status.ToString(),
            Rating     = g.UserRating?.ToString() ?? "",
            TotalHours = Math.Round(g.TotalPlayTime.TotalHours, 2),
            LastPlayed = g.LastPlayed?.ToString("yyyy-MM-dd") ?? "",
            DateAdded  = g.DateAdded.ToString("yyyy-MM-dd"),
            Genres     = g.GenresRaw ?? ""
        });

        var config = new CsvConfiguration(CultureInfo.InvariantCulture);
        await using var writer = new StreamWriter(filePath);
        await using var csv    = new CsvWriter(writer, config);
        await csv.WriteRecordsAsync(rows, ct);
    }

    public async Task BackupDatabaseAsync(string filePath, CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct);
        var backup = new
        {
            ExportedAt = DateTime.UtcNow,
            Games    = await db.Games.Include(g => g.Tags).Include(g => g.Notes)
                           .AsNoTracking().ToListAsync(ct),
            Sessions = await db.Sessions.AsNoTracking().ToListAsync(ct)
        };
        var json = JsonSerializer.Serialize(backup,
            new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(filePath, json, ct);
    }

    private sealed class GameCsvRow
    {
        public string Name       { get; set; } = "";
        public string Platform   { get; set; } = "";
        public string Status     { get; set; } = "";
        public string Rating     { get; set; } = "";
        public double TotalHours { get; set; }
        public string LastPlayed { get; set; } = "";
        public string DateAdded  { get; set; } = "";
        public string Genres     { get; set; } = "";
    }
}
