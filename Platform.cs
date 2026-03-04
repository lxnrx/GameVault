using System.ComponentModel.DataAnnotations;

namespace GameVault.Models;

public enum PlatformType
{
    Steam = 0,
    EpicGames = 1,
    Riot = 2,
    EA = 3,
    BattleNet = 4,
    GOG = 5,
    Xbox = 6,
    Unknown = 99
}

public class Platform
{
    [Key]
    public int Id { get; set; }

    [Required, MaxLength(64)]
    public string Name { get; set; } = string.Empty;

    public PlatformType Type { get; set; }

    [MaxLength(64)]
    public string? IconKey { get; set; }

    [MaxLength(7)]
    public string AccentColor { get; set; } = "#4EE1FF";

    public ICollection<Game> Games { get; set; } = new List<Game>();

    public static readonly IReadOnlyList<Platform> Defaults =
    [
        new() { Id = 1, Name = "Steam",      Type = PlatformType.Steam,     AccentColor = "#1B9EDB", IconKey = "steam"      },
        new() { Id = 2, Name = "Epic Games", Type = PlatformType.EpicGames, AccentColor = "#2E3F52", IconKey = "epic"       },
        new() { Id = 3, Name = "Riot Games", Type = PlatformType.Riot,      AccentColor = "#D0393B", IconKey = "riot"       },
        new() { Id = 4, Name = "EA App",     Type = PlatformType.EA,        AccentColor = "#F07020", IconKey = "ea"         },
        new() { Id = 5, Name = "Battle.net", Type = PlatformType.BattleNet, AccentColor = "#00AEEF", IconKey = "battlenet"  },
        new() { Id = 6, Name = "GOG",        Type = PlatformType.GOG,       AccentColor = "#7B2FBE", IconKey = "gog"        },
        new() { Id = 7, Name = "Xbox",       Type = PlatformType.Xbox,      AccentColor = "#107C10", IconKey = "xbox"       },
    ];
}
