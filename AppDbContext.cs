using GameVault.Models;
using Microsoft.EntityFrameworkCore;
using System.Data.Common;
using System.IO;

namespace GameVault.Data;

public sealed class AppDbContext : DbContext
{
    public DbSet<Game>        Games        => Set<Game>();
    public DbSet<Platform>    Platforms    => Set<Platform>();
    public DbSet<Session>     Sessions     => Set<Session>();
    public DbSet<Achievement> Achievements => Set<Achievement>();
    public DbSet<GameTag>     GameTags     => Set<GameTag>();
    public DbSet<GameNote>    GameNotes    => Set<GameNote>();

    private static readonly string DbPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "GameVault", "gamevault.db");

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(DbPath)!);
        options.UseSqlite($"Data Source={DbPath}");
        // Log EF errors to debug output
        options.EnableDetailedErrors();
        options.EnableSensitiveDataLogging();
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Game>()
            .HasOne(g => g.Platform).WithMany(p => p.Games)
            .HasForeignKey(g => g.PlatformId).OnDelete(DeleteBehavior.Restrict);

        model.Entity<Session>()
            .HasOne(s => s.Game).WithMany(g => g.Sessions)
            .HasForeignKey(s => s.GameId).OnDelete(DeleteBehavior.Cascade);

        model.Entity<Achievement>()
            .HasOne(a => a.Game).WithMany(g => g.Achievements)
            .HasForeignKey(a => a.GameId).OnDelete(DeleteBehavior.Cascade);

        model.Entity<GameTag>()
            .HasOne(t => t.Game).WithMany(g => g.Tags)
            .HasForeignKey(t => t.GameId).OnDelete(DeleteBehavior.Cascade);

        model.Entity<GameNote>()
            .HasOne(n => n.Game).WithMany(g => g.Notes)
            .HasForeignKey(n => n.GameId).OnDelete(DeleteBehavior.Cascade);

        model.Entity<Game>().HasIndex(g => g.Name);
        // Unique index on platform + externalId to prevent duplicates
        model.Entity<Game>()
            .HasIndex(g => new { g.PlatformId, g.ExternalId })
            .IsUnique();

        model.Entity<Platform>().HasData(Platform.Defaults);
    }

    /// <summary>
    /// Initializes the database. Uses EnsureCreated for first run,
    /// then applies manual column migrations for SQLite (no EF Migrations).
    /// </summary>
    public void Initialize()
    {
        try
        {
            Database.EnsureCreated();
            _ = Games.Count(); // smoke-test: catches fully corrupt DB
        }
        catch
        {
            Database.EnsureDeleted();
            Database.EnsureCreated();
        }

        // Manual schema migrations — SQLite ALTER TABLE only supports ADD COLUMN.
        // We check each column that was added after initial release and add it if missing.
        ApplyColumnMigrations();
    }

    private void ApplyColumnMigrations()
    {
        // All columns that may be missing from databases created before they were added.
        var columnMigrations = new (string Table, string Column, string Definition)[]
        {
            ("Games", "CoverImageUrl",       "TEXT"),
            ("Games", "BackgroundImageUrl",   "TEXT"),
            ("Games", "CoverImagePath",       "TEXT"),
            ("Games", "BackgroundImagePath",  "TEXT"),
            ("Games", "Description",          "TEXT"),
            ("Games", "GenresRaw",            "TEXT"),
            ("Games", "ProcessName",          "TEXT"),
        };

        var conn = Database.GetDbConnection();
        conn.Open();
        try
        {
            foreach (var (table, column, def) in columnMigrations)
            {
                // Check if column already exists
                using var checkCmd = conn.CreateCommand();
                checkCmd.CommandText = $"PRAGMA table_info({table})";
                bool exists = false;
                using (var reader = checkCmd.ExecuteReader())
                    while (reader.Read())
                        if (reader.GetString(1).Equals(column, StringComparison.OrdinalIgnoreCase))
                        { exists = true; break; }

                if (!exists)
                {
                    using var alterCmd = conn.CreateCommand();
                    alterCmd.CommandText = $"ALTER TABLE {table} ADD COLUMN {column} {def}";
                    alterCmd.ExecuteNonQuery();
                }
            }
        }
        finally
        {
            conn.Close();
        }
    }
}
