using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace GameVault.Models;

public enum GameStatus
{
    None = 0, Playing = 1, Completed = 2,
    Dropped = 3, Planned = 4, Platinum = 5
}

public class Game
{
    [Key] public int Id { get; set; }

    [Required, MaxLength(512)] public string  Name               { get; set; } = string.Empty;
    public string? Description { get; set; }

    [MaxLength(512)] public string? CoverImageUrl        { get; set; }
    [MaxLength(512)] public string? CoverImagePath       { get; set; }
    [MaxLength(512)] public string? BackgroundImageUrl   { get; set; }
    [MaxLength(512)] public string? BackgroundImagePath  { get; set; }

    // Increased to 512 — Epic CatalogItemId can be very long
    [Required, MaxLength(512)] public string ExternalId  { get; set; } = string.Empty;

    [MaxLength(1024)] public string? ExecutablePath { get; set; }
    [MaxLength(1024)] public string? LaunchUri      { get; set; }
    [MaxLength(256)]  public string? ProcessName    { get; set; }

    public GameStatus Status     { get; set; } = GameStatus.None;
    [Range(1, 10)] public int? UserRating { get; set; }

    public DateTime  DateAdded      { get; set; } = DateTime.UtcNow;
    public DateTime? LastPlayed     { get; set; }

    public long TotalPlayTimeTicks { get; set; }
    [NotMapped]
    public TimeSpan TotalPlayTime
    {
        get => TimeSpan.FromTicks(TotalPlayTimeTicks);
        set => TotalPlayTimeTicks = value.Ticks;
    }

    public bool IsInstalled { get; set; } = true;
    public bool IsFavorite  { get; set; }
    public bool IsNew       { get; set; } = true;

    [MaxLength(1024)] public string? GenresRaw { get; set; }
    [NotMapped]
    public IReadOnlyList<string> Genres =>
        GenresRaw?.Split(',',
            StringSplitOptions.RemoveEmptyEntries |
            StringSplitOptions.TrimEntries) ?? [];

    public int      PlatformId { get; set; }
    public Platform Platform   { get; set; } = null!;

    public ICollection<Session>     Sessions     { get; set; } = new List<Session>();
    public ICollection<GameTag>     Tags         { get; set; } = new List<GameTag>();
    public ICollection<GameNote>    Notes        { get; set; } = new List<GameNote>();
    public ICollection<Achievement> Achievements { get; set; } = new List<Achievement>();
}
