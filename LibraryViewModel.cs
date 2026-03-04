using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameVault.Data;
using GameVault.Models;
using GameVault.Services;
using Microsoft.EntityFrameworkCore;
using System.Collections.ObjectModel;
using System.Diagnostics;

namespace GameVault.ViewModels;

public sealed partial class LibraryViewModel : BaseViewModel
{
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly SessionTracker _sessionTracker;
    private List<Game> _allGames = [];

    [ObservableProperty] private ObservableCollection<Game> _games = [];
    [ObservableProperty] private Game?   _selectedGame;
    [ObservableProperty] private bool    _isDetailOpen;
    [ObservableProperty] private string  _searchQuery       = string.Empty;
    [ObservableProperty] private string  _viewMode          = "Grid";
    [ObservableProperty] private int     _totalGames;
    [ObservableProperty] private double  _totalHours;
    [ObservableProperty] private bool    _showFavoritesOnly;
    [ObservableProperty] private string  _newNoteContent    = string.Empty;
    [ObservableProperty] private string  _newTagValue       = string.Empty;
    [ObservableProperty] private int     _detailRating      = 5;

    [ObservableProperty] private PlatformType? _platformFilter;
    [ObservableProperty] private GameStatus?   _statusFilter;
    [ObservableProperty] private string?       _genreFilter;

    public bool IsEmpty => Games.Count == 0;

    public ObservableCollection<string>       AvailableGenres    { get; } = [];
    public ObservableCollection<PlatformType> AvailablePlatforms { get; } = [];

    public ObservableCollection<Session>     DetailSessions     { get; } = [];
    public ObservableCollection<GameTag>     DetailTags         { get; } = [];
    public ObservableCollection<GameNote>    DetailNotes        { get; } = [];
    public ObservableCollection<Achievement> DetailAchievements { get; } = [];

    public double AverageSessionHours => DetailSessions.Count == 0
        ? 0 : Math.Round(DetailSessions.Average(s => s.Duration.TotalHours), 1);

    public LibraryViewModel(
        IDbContextFactory<AppDbContext> dbFactory,
        SessionTracker sessionTracker)
    {
        _dbFactory      = dbFactory;
        _sessionTracker = sessionTracker;
    }

    // ── Data loading ──────────────────────────────────────────────────────

    public async Task LoadAsync(CancellationToken ct = default)
    {
        await RunSafeAsync(async () =>
        {
            await using var db = await _dbFactory.CreateDbContextAsync(ct);

            // One-time fix: patch Steam games that are missing cover URLs in DB
            var steamGamesWithoutCovers = await db.Games
                .Include(g => g.Platform)
                .Where(g => g.Platform.Type == Models.PlatformType.Steam
                         && g.CoverImageUrl  == null
                         && g.CoverImagePath == null)
                .ToListAsync(ct);

            if (steamGamesWithoutCovers.Count > 0)
            {
                foreach (var g in steamGamesWithoutCovers)
                {
                    g.CoverImageUrl      = $"https://cdn.cloudflare.steamstatic.com/steam/apps/{g.ExternalId}/library_600x900.jpg";
                    g.BackgroundImageUrl = $"https://cdn.cloudflare.steamstatic.com/steam/apps/{g.ExternalId}/page_bg_generated_v6b.jpg";
                }
                await db.SaveChangesAsync(ct);
            }

            _allGames = await db.Games
                .Include(g => g.Platform)
                .Include(g => g.Tags)
                .OrderBy(g => g.Name)
                .AsNoTracking()
                .ToListAsync(ct);

            RefreshFilters();
            ApplyFilters();
            UpdateStats();
        });
    }

    private void RefreshFilters()
    {
        AvailablePlatforms.Clear();
        AvailableGenres.Clear();
        foreach (var pt in _allGames.Select(g => g.Platform.Type).Distinct().OrderBy(x => x))
            AvailablePlatforms.Add(pt);
        foreach (var genre in _allGames.SelectMany(g => g.Genres).Distinct().OrderBy(g => g))
            AvailableGenres.Add(genre);
    }

    partial void OnSearchQueryChanged(string value)           => ApplyFilters();
    partial void OnPlatformFilterChanged(PlatformType? value) => ApplyFilters();
    partial void OnStatusFilterChanged(GameStatus? value)     => ApplyFilters();
    partial void OnGenreFilterChanged(string? value)          => ApplyFilters();
    partial void OnShowFavoritesOnlyChanged(bool value)       => ApplyFilters();

    partial void OnDetailRatingChanged(int value)
    {
        if (SelectedGame is not null)
            _ = SaveRatingAsync(value);
    }

    private async Task SaveRatingAsync(int rating)
    {
        if (SelectedGame is null) return;
        await using var db = await _dbFactory.CreateDbContextAsync();
        var entity = await db.Games.FindAsync(SelectedGame.Id);
        if (entity is null) return;
        entity.UserRating = rating;
        await db.SaveChangesAsync();
        SelectedGame.UserRating = rating;
        OnPropertyChanged(nameof(SelectedGame));
    }

    private void ApplyFilters()
    {
        var filtered = _allGames.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(SearchQuery))
            filtered = filtered.Where(g =>
                g.Name.Contains(SearchQuery, StringComparison.OrdinalIgnoreCase));
        if (PlatformFilter.HasValue)
            filtered = filtered.Where(g => g.Platform.Type == PlatformFilter.Value);
        if (StatusFilter.HasValue)
            filtered = filtered.Where(g => g.Status == StatusFilter.Value);
        if (!string.IsNullOrWhiteSpace(GenreFilter))
            filtered = filtered.Where(g =>
                g.Genres.Any(genre => genre.Equals(GenreFilter, StringComparison.OrdinalIgnoreCase)));
        if (ShowFavoritesOnly)
            filtered = filtered.Where(g => g.IsFavorite);
        Games = new ObservableCollection<Game>(filtered);
        OnPropertyChanged(nameof(IsEmpty));
    }

    private void UpdateStats()
    {
        TotalGames = _allGames.Count;
        TotalHours = Math.Round(_allGames.Sum(g => g.TotalPlayTime.TotalHours), 1);
    }

    // ── Detail loading ────────────────────────────────────────────────────

    partial void OnSelectedGameChanged(Game? value)
    {
        if (value is not null)
        {
            DetailRating = value.UserRating ?? 5;
            _ = LoadDetailAsync(value.Id);
        }
        else
        {
            DetailSessions.Clear();
            DetailTags.Clear();
            DetailNotes.Clear();
            DetailAchievements.Clear();
        }
    }

    private async Task LoadDetailAsync(int gameId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var game = await db.Games
            .Include(g => g.Platform)
            .Include(g => g.Tags)
            .Include(g => g.Notes)
            .Include(g => g.Sessions)
            .Include(g => g.Achievements)
            .AsNoTracking()
            .FirstOrDefaultAsync(g => g.Id == gameId);

        if (game is null) return;

        DetailSessions.Clear();
        foreach (var s in game.Sessions.OrderByDescending(s => s.StartedAt).Take(50))
            DetailSessions.Add(s);

        DetailTags.Clear();
        foreach (var t in game.Tags.OrderBy(t => t.Value))
            DetailTags.Add(t);

        DetailNotes.Clear();
        foreach (var n in game.Notes.OrderByDescending(n => n.CreatedAt))
            DetailNotes.Add(n);

        DetailAchievements.Clear();
        foreach (var a in game.Achievements.OrderByDescending(a => a.Unlocked))
            DetailAchievements.Add(a);

        OnPropertyChanged(nameof(AverageSessionHours));
    }

    // ── Commands ──────────────────────────────────────────────────────────

    [RelayCommand]
    private void SelectGame(Game game)
    {
        SelectedGame = game;
        IsDetailOpen = true;
        if (game.IsNew) _ = MarkSeenAsync(game.Id);
    }

    [RelayCommand]
    private void CloseDetail()
    {
        IsDetailOpen = false;
        SelectedGame = null;
    }

    [RelayCommand]
    private async Task LaunchGameAsync(Game? game)
    {
        if (game?.LaunchUri is null) return;
        try
        {
            Process.Start(new ProcessStartInfo(game.LaunchUri) { UseShellExecute = true });
            await _sessionTracker.ManualStartAsync(game.Id);
        }
        catch (Exception ex) { ErrorMessage = $"Не удалось запустить {game.Name}: {ex.Message}"; }
    }

    [RelayCommand]
    private async Task ToggleFavoriteAsync(Game game)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var entity = await db.Games.FindAsync(game.Id);
        if (entity is null) return;
        entity.IsFavorite = !entity.IsFavorite;
        await db.SaveChangesAsync();
        game.IsFavorite = entity.IsFavorite;
        OnPropertyChanged(nameof(Games));
    }

    [RelayCommand]
    private async Task SetStatusAsync(string statusStr)
    {
        if (SelectedGame is null) return;
        if (!Enum.TryParse<GameStatus>(statusStr, out var status)) return;

        await using var db = await _dbFactory.CreateDbContextAsync();
        var entity = await db.Games.FindAsync(SelectedGame.Id);
        if (entity is null) return;
        entity.Status = status;
        await db.SaveChangesAsync();
        SelectedGame.Status = status;
        OnPropertyChanged(nameof(SelectedGame));
    }

    [RelayCommand] private void SetViewMode(string mode) => ViewMode = mode;
    [RelayCommand] private void ToggleFavorites() => ShowFavoritesOnly = !ShowFavoritesOnly;
    [RelayCommand] private void ClearFilters()
    {
        SearchQuery = string.Empty; PlatformFilter = null;
        StatusFilter = null; GenreFilter = null; ShowFavoritesOnly = false;
    }

    private async Task MarkSeenAsync(int gameId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var entity = await db.Games.FindAsync(gameId);
        if (entity is null) return;
        entity.IsNew = false;
        await db.SaveChangesAsync();
        var local = _allGames.FirstOrDefault(g => g.Id == gameId);
        if (local is not null) local.IsNew = false;
    }

    [RelayCommand]
    private async Task AddNoteAsync()
    {
        if (SelectedGame is null || string.IsNullOrWhiteSpace(NewNoteContent)) return;
        await using var db = await _dbFactory.CreateDbContextAsync();
        var note = new GameNote
        {
            GameId = SelectedGame.Id, Content = NewNoteContent.Trim(),
            CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
        };
        db.GameNotes.Add(note);
        await db.SaveChangesAsync();
        DetailNotes.Insert(0, note);
        NewNoteContent = string.Empty;
    }

    [RelayCommand]
    private async Task DeleteNoteAsync(GameNote note)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        db.GameNotes.Remove(note);
        await db.SaveChangesAsync();
        DetailNotes.Remove(note);
    }

    [RelayCommand]
    private async Task AddTagAsync()
    {
        if (SelectedGame is null || string.IsNullOrWhiteSpace(NewTagValue)) return;
        var value = NewTagValue.Trim().ToLowerInvariant();
        if (DetailTags.Any(t => t.Value == value)) return;
        await using var db = await _dbFactory.CreateDbContextAsync();
        var tag = new GameTag { GameId = SelectedGame.Id, Value = value };
        db.GameTags.Add(tag);
        await db.SaveChangesAsync();
        DetailTags.Add(tag);
        NewTagValue = string.Empty;
    }

    [RelayCommand]
    private async Task RemoveTagAsync(GameTag tag)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        db.GameTags.Remove(tag);
        await db.SaveChangesAsync();
        DetailTags.Remove(tag);
    }
}
