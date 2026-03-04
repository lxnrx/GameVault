using GameVault.Models;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;

namespace GameVault.Services;

public sealed class MetadataService : IDisposable
{
    private readonly HttpClient _http;
    private string? _steamApiKey;

    private static readonly string CacheDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "GameVault", "covers");

    public MetadataService()
    {
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        _http.DefaultRequestHeaders.Add("User-Agent", "GameVault/1.0");
        Directory.CreateDirectory(CacheDir);
    }

    public void SetSteamApiKey(string key) => _steamApiKey = key;

    // ── Steam ─────────────────────────────────────────────────────────────

    public async Task<SteamDetails?> GetSteamDetailsAsync(
        string appId, CancellationToken ct = default)
    {
        try
        {
            var url  = $"https://store.steampowered.com/api/appdetails?appids={appId}&l=russian";
            var json = await _http.GetStringAsync(url, ct);
            using var doc  = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (!root.TryGetProperty(appId, out var section)) return null;
            if (!section.TryGetProperty("success", out var success) || !success.GetBoolean()) return null;
            if (!section.TryGetProperty("data", out var data)) return null;

            var name  = data.TryGetProperty("name",  out var n) ? n.GetString() : null;
            var desc  = data.TryGetProperty("short_description", out var d) ? d.GetString() : null;
            var cover = $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}/library_600x900.jpg";
            var bg    = data.TryGetProperty("background_raw", out var bgp) ? bgp.GetString()
                : $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}/page_bg_generated_v6b.jpg";

            var genres = new List<string>();
            if (data.TryGetProperty("genres", out var genresArr))
                foreach (var g in genresArr.EnumerateArray())
                    if (g.TryGetProperty("description", out var gd) && gd.GetString() is { } gs)
                        genres.Add(gs);

            return new SteamDetails(name ?? "", desc, cover, bg, genres);
        }
        catch { return null; }
    }

    // ── RAWG (non-Steam games) ────────────────────────────────────────────

    public async Task<RawgDetails?> GetRawgDetailsAsync(
        string gameName, CancellationToken ct = default)
    {
        try
        {
            var q   = Uri.EscapeDataString(gameName);
            var url = $"https://api.rawg.io/api/games?search={q}&page_size=1&key=free";
            var json = await _http.GetStringAsync(url, ct);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("results", out var results)) return null;
            var arr = results.EnumerateArray().ToArray();
            if (arr.Length == 0) return null;

            var item  = arr[0];
            var cover = item.TryGetProperty("background_image", out var ci) ? ci.GetString() : null;
            var genres = new List<string>();
            if (item.TryGetProperty("genres", out var ga))
                foreach (var g in ga.EnumerateArray())
                    if (g.TryGetProperty("name", out var gn) && gn.GetString() is { } gs)
                        genres.Add(gs);

            return new RawgDetails(cover, genres);
        }
        catch { return null; }
    }

    // ── Image caching ─────────────────────────────────────────────────────

    public async Task<string?> CacheImageAsync(
        string url, string fileName, CancellationToken ct = default)
    {
        var path = Path.Combine(CacheDir, fileName);
        if (File.Exists(path)) return path;
        try
        {
            var bytes = await _http.GetByteArrayAsync(url, ct);
            await File.WriteAllBytesAsync(path, bytes, ct);
            return path;
        }
        catch { return null; }
    }

    // ── Steam Achievements ────────────────────────────────────────────────
    public async Task<List<Achievement>> GetSteamAchievementsAsync(
        string appId, string? steamId, int gameId, CancellationToken ct = default)
    {
        var result = new List<Achievement>();
        try
        {
            var schemaUrl = $"https://api.steampowered.com/ISteamUserStats/GetSchemaForGame/v2/?appid={appId}&l=russian";
            if (!string.IsNullOrEmpty(_steamApiKey)) schemaUrl += $"&key={_steamApiKey}";
            var schemaJson = await _http.GetStringAsync(schemaUrl, ct);
            using var schemaDoc = JsonDocument.Parse(schemaJson);
            if (!schemaDoc.RootElement.TryGetProperty("game", out var game)) return result;
            if (!game.TryGetProperty("availableGameStats", out var stats)) return result;
            if (!stats.TryGetProperty("achievements", out var achList)) return result;
            var pctMap = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            try {
                var pctUrl = $"https://api.steampowered.com/ISteamUserStats/GetGlobalAchievementPercentagesForApp/v2/?gameid={appId}";
                var pctJson = await _http.GetStringAsync(pctUrl, ct);
                using var pctDoc = JsonDocument.Parse(pctJson);
                if (pctDoc.RootElement.TryGetProperty("achievementpercentages", out var ap) && ap.TryGetProperty("achievements", out var pctArr))
                    foreach (var p in pctArr.EnumerateArray())
                        if (p.TryGetProperty("name", out var pn) && p.TryGetProperty("percent", out var pv))
                            pctMap[pn.GetString()!] = pv.GetDouble();
            } catch { }
            foreach (var ach in achList.EnumerateArray()) {
                var apiName = ach.TryGetProperty("name", out var an) ? an.GetString() ?? "" : "";
                result.Add(new Achievement {
                    GameId = gameId, ApiName = apiName,
                    DisplayName = ach.TryGetProperty("displayName", out var dn) ? dn.GetString() ?? "" : "",
                    Description = ach.TryGetProperty("description", out var dd) ? dd.GetString() : null,
                    IconUrl = ach.TryGetProperty("icon", out var ic) ? ic.GetString() : null,
                    IconGrayUrl = ach.TryGetProperty("icongray", out var ig) ? ig.GetString() : null,
                    GlobalPercentage = pctMap.TryGetValue(apiName, out var pct) ? pct : 0
                });
            }
        } catch { }
        return result;
    }

    public void Dispose() => _http.Dispose();
}

public sealed record SteamDetails(
    string Name,
    string? Description,
    string? CoverUrl,
    string? BackgroundUrl,
    IReadOnlyList<string> Genres);

public sealed record RawgDetails(
    string? CoverUrl,
    IReadOnlyList<string> Genres);
