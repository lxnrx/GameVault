using GameVault.Data;
using GameVault.Models;
using Microsoft.EntityFrameworkCore;
using System.Diagnostics;

namespace GameVault.Services;

/// <summary>
/// Monitors running processes and automatically records game sessions.
/// Polls every 5 seconds to detect game start/stop events.
/// </summary>
public sealed class SessionTracker : IDisposable
{
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly PeriodicTimer _timer = new(TimeSpan.FromSeconds(5));
    private readonly Dictionary<int, ActiveSession> _activeSessions = new();
    private CancellationTokenSource? _cts;

    public event EventHandler<SessionEventArgs>? SessionStarted;
    public event EventHandler<SessionEventArgs>? SessionEnded;

    public SessionTracker(IDbContextFactory<AppDbContext> dbFactory)
    {
        _dbFactory = dbFactory;
    }

    public void Start()
    {
        _cts = new CancellationTokenSource();
        _ = RunAsync(_cts.Token);
    }

    public void Stop() => _cts?.Cancel();

    private async Task RunAsync(CancellationToken ct)
    {
        while (await _timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await PollAsync(ct);
            }
            catch (OperationCanceledException) { break; }
            catch { /* swallow - poll errors should never crash the tracker */ }
        }
    }

    private async Task PollAsync(CancellationToken ct)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct);
        var trackedGames = await db.Games
            .AsNoTracking()
            .Where(g => g.ProcessName != null)
            .Select(g => new { g.Id, g.Name, g.ProcessName })
            .ToListAsync(ct);

        var runningProcessNames = Process.GetProcesses()
            .Select(p => p.ProcessName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var game in trackedGames)
        {
            var isRunning = runningProcessNames.Contains(game.ProcessName!);
            var isTracked = _activeSessions.ContainsKey(game.Id);

            if (isRunning && !isTracked)
                await BeginSessionAsync(db, game.Id, game.Name, ct);
            else if (!isRunning && isTracked)
                await EndSessionAsync(db, game.Id, ct);
        }
    }

    private async Task BeginSessionAsync(AppDbContext db, int gameId, string gameName, CancellationToken ct)
    {
        var session = new Session { GameId = gameId, StartedAt = DateTime.UtcNow };
        db.Sessions.Add(session);
        await db.SaveChangesAsync(ct);

        _activeSessions[gameId] = new ActiveSession(session.Id, DateTime.UtcNow);
        SessionStarted?.Invoke(this, new SessionEventArgs(gameId, gameName));
    }

    private async Task EndSessionAsync(AppDbContext db, int gameId, CancellationToken ct)
    {
        if (!_activeSessions.TryGetValue(gameId, out var active)) return;

        var session = await db.Sessions.FindAsync([active.SessionId], ct);
        if (session is not null)
        {
            session.EndedAt = DateTime.UtcNow;

            // Update the game's total play time and last played
            var game = await db.Games.FindAsync([gameId], ct);
            if (game is not null)
            {
                game.TotalPlayTime += session.Duration;
                game.LastPlayed     = DateTime.UtcNow;
            }

            await db.SaveChangesAsync(ct);
        }

        _activeSessions.Remove(gameId);
        SessionEnded?.Invoke(this, new SessionEventArgs(gameId, ""));
    }

    /// <summary>Manually starts tracking a game session (e.g. when launched from the app).</summary>
    public async Task ManualStartAsync(int gameId, CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct);
        var game = await db.Games.FindAsync([gameId], ct);
        if (game is not null)
            await BeginSessionAsync(db, gameId, game.Name, ct);
    }

    /// <summary>Manually ends a tracking session.</summary>
    public async Task ManualEndAsync(int gameId, CancellationToken ct = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct);
        await EndSessionAsync(db, gameId, ct);
    }

    public bool IsGameRunning(int gameId) => _activeSessions.ContainsKey(gameId);

    public void Dispose()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _timer.Dispose();
    }

    private sealed record ActiveSession(int SessionId, DateTime StartedAt);
}

public sealed class SessionEventArgs(int gameId, string gameName) : EventArgs
{
    public int    GameId   { get; } = gameId;
    public string GameName { get; } = gameName;
}
