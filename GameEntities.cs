using System.ComponentModel.DataAnnotations;

namespace GameVault.Models;

public class Achievement
{
    [Key] public int Id { get; set; }
    public int GameId { get; set; }
    public Game Game { get; set; } = null!;
    [Required, MaxLength(512)] public string ApiName      { get; set; } = string.Empty;
    [MaxLength(512)]           public string DisplayName  { get; set; } = string.Empty;
    [MaxLength(1024)]          public string? Description  { get; set; }
    [MaxLength(512)]           public string? IconUrl      { get; set; }
    [MaxLength(512)]           public string? IconGrayUrl  { get; set; }
    public bool      Unlocked          { get; set; }
    public DateTime? UnlockTime        { get; set; }
    public double    GlobalPercentage  { get; set; }
}

public class GameTag
{
    [Key] public int Id { get; set; }
    public int GameId { get; set; }
    public Game Game { get; set; } = null!;
    [Required, MaxLength(128)] public string Value { get; set; } = string.Empty;
}

public class GameNote
{
    [Key] public int Id { get; set; }
    public int GameId { get; set; }
    public Game Game { get; set; } = null!;
    [Required] public string   Content   { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
