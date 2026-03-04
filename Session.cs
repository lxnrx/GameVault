using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace GameVault.Models;

public class Session
{
    [Key]
    public int Id { get; set; }

    public int GameId { get; set; }
    public Game Game { get; set; } = null!;

    public DateTime StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }

    [NotMapped]
    public TimeSpan Duration =>
        EndedAt.HasValue ? EndedAt.Value - StartedAt : DateTime.UtcNow - StartedAt;

    [MaxLength(256)]
    public string? Note { get; set; }

    [NotMapped]
    public bool IsActive => !EndedAt.HasValue;
}
