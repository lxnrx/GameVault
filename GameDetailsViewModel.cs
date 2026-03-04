using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameVault.Data;
using GameVault.Models;
using GameVault.Services;
using Microsoft.EntityFrameworkCore;
using System.Collections.ObjectModel;

namespace GameVault.ViewModels;

public sealed partial class GameDetailsViewModel : BaseViewModel
{
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly MetadataService _metadata;

    [ObservableProperty] private Game?   _game;
    [ObservableProperty] private string  _newNoteContent = string.Empty;
    [ObservableProperty] private string  _newTagValue    = string.Empty;
    [ObservableProperty] private bool    _isEditingRating;

    public ObservableCollection<Session>     Sessions     { get; } = [];
    public ObservableCollection<Achievement> Achievements { get; } = [];
    public ObservableCollection<GameTag>     Tags         { get; } = [];
    public ObservableCollection<GameNote>    Notes        { get; } = [];

    public string TotalPlayTimeFormatted =>
        Game is null ? "" : FormatPlayTime(Game.TotalPlayTime);

    public string LastPlayedFormatted =>
        Game?.LastPlayed is { } d
            ? d.ToLocalTime().ToString("MMMM dd, yyyy")
            : "Never played";

    public int SessionCount => Sessions.Count;
    public double AverageSessionHours =>
        Sessions.Count == 0 ? 0
            : Math.Round(Sessions.Average(s => s.Duration.TotalHours), 1);

    public GameDetailsViewModel(
        IDbContextFactory<AppDbContext> dbFactory,
        MetadataService metadata)
    {
        _dbFactory = dbFactory;
        _metadata  = metadata;
    }

    public async Task LoadGameAsync(int gameId, CancellationToken ct = default)
    {
        await RunSafeAsync(async () =>
        {
            await using var db = await _dbFactory.CreateDbContextAsync(ct);

            Game = await db.Games
                .Include(g => g.Platform)
                .Include(g => g.Tags)
                .Include(g => g.Notes)
                .Include(g => g.Sessions)
                .Include(g => g.Achievements)
                .AsNoTracking()
                .FirstOrDefaultAsync(g => g.Id == gameId, ct);

            if (Game is null) return;

            Sessions.Clear();
            foreach (var s in Game.Sessions.OrderByDescending(s => s.StartedAt).Take(50))
                Sessions.Add(s);

            Tags.Clear();
            foreach (var t in Game.Tags.OrderBy(t => t.Value))
                Tags.Add(t);

            Notes.Clear();
            foreach (var n in Game.Notes.OrderByDescending(n => n.CreatedAt))
                Notes.Add(n);

            Achievements.Clear();
            foreach (var a in Game.Achievements.OrderByDescending(a => a.Unlocked))
                Achievements.Add(a);

            OnPropertyChanged(nameof(TotalPlayTimeFormatted));
            OnPropertyChanged(nameof(LastPlayedFormatted));
            OnPropertyChanged(nameof(SessionCount));
            OnPropertyChanged(nameof(AverageSessionHours));
        });
    }

    [RelayCommand]
    private async Task AddNoteAsync()
    {
        if (Game is null || string.IsNullOrWhiteSpace(NewNoteContent)) return;

        await using var db = await _dbFactory.CreateDbContextAsync();
        var note = new GameNote
        {
            GameId    = Game.Id,
            Content   = NewNoteContent.Trim(),
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        db.GameNotes.Add(note);
        await db.SaveChangesAsync();

        Notes.Insert(0, note);
        NewNoteContent = string.Empty;
    }

    [RelayCommand]
    private async Task DeleteNoteAsync(GameNote note)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        db.GameNotes.Remove(note);
        await db.SaveChangesAsync();
        Notes.Remove(note);
    }

    [RelayCommand]
    private async Task AddTagAsync()
    {
        if (Game is null || string.IsNullOrWhiteSpace(NewTagValue)) return;
        var value = NewTagValue.Trim().ToLowerInvariant();
        if (Tags.Any(t => t.Value == value)) return;

        await using var db = await _dbFactory.CreateDbContextAsync();
        var tag = new GameTag { GameId = Game.Id, Value = value };
        db.GameTags.Add(tag);
        await db.SaveChangesAsync();

        Tags.Add(tag);
        NewTagValue = string.Empty;
    }

    [RelayCommand]
    private async Task RemoveTagAsync(GameTag tag)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        db.GameTags.Remove(tag);
        await db.SaveChangesAsync();
        Tags.Remove(tag);
    }

    [RelayCommand]
    private async Task LoadAchievementsAsync()
    {
        if (Game?.Platform.Type != PlatformType.Steam) return;

        await RunSafeAsync(async () =>
        {
            var achs = await _metadata.GetSteamAchievementsAsync(
                Game.ExternalId, null, Game.Id);

            await using var db = await _dbFactory.CreateDbContextAsync();

            // Replace existing achievements
            var existing = db.Achievements.Where(a => a.GameId == Game.Id);
            db.Achievements.RemoveRange(existing);
            db.Achievements.AddRange(achs);
            await db.SaveChangesAsync();

            Achievements.Clear();
            foreach (var a in achs.OrderByDescending(a => a.Unlocked))
                Achievements.Add(a);
        });
    }

    private static string FormatPlayTime(TimeSpan ts)
    {
        if (ts.TotalHours < 1)   return $"{(int)ts.TotalMinutes} min";
        if (ts.TotalHours < 100) return $"{ts.TotalHours:F1} hrs";
        return $"{(int)ts.TotalHours} hrs";
    }
}
