using System.Net.Http.Headers;
using System.Text.Json;

namespace PvPBootcampCompanion;

/// <summary>A release on GitHub: its version and, when it has one, the Companion app's exe with its size and SHA-256.</summary>
public sealed record Release(Version Version, string? ExeUrl, long Size, string? Sha256);

/// <summary>
/// Is there a newer release on GitHub? Asks GitHub's public API for the latest release of this repository (no account,
/// nothing about you is sent beyond what any web request carries) at start and twice a day.
/// </summary>
public static class UpdateCheck
{
    public const string Repository = "nedimm/pvpbootcamp-companion";
    public const string ReleasesPage = "https://github.com/" + Repository + "/releases/latest";
    public const string ExeName = "PvPBootcampCompanion.exe";

    /// <summary>Where the latest release is asked for; a Debug build can point it at a local test feed (--update-feed).</summary>
    public static string LatestUrl { get; set; } = $"https://api.github.com/repos/{Repository}/releases/latest";

    /// <summary>The only place an update is downloaded from: this repository's releases.</summary>
    public static string DownloadPrefix { get; set; } = "https://github.com/" + Repository + "/releases/download/";

    public static Version Current => typeof(UpdateCheck).Assembly.GetName().Version is { } v ? new Version(v.Major, v.Minor, Math.Max(0, v.Build)) : new Version(0, 0, 0);

    /// <summary>The newer release, or null (none, or GitHub didn't answer).</summary>
    public static async Task<Release?> NewerAsync(HttpMessageHandler? handler = null, CancellationToken ct = default)
    {
        try
        {
            using var http = handler is null ? new HttpClient() : new HttpClient(handler);
            http.Timeout = TimeSpan.FromSeconds(20);
            http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("PvPBootcampCompanion", Current.ToString(3)));
            http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            using var response = await http.GetAsync(LatestUrl, ct);
            if (!response.IsSuccessStatusCode) return null;
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            var root = doc.RootElement;
            if (Parse(root.GetProperty("tag_name").GetString()) is not { } latest || latest <= Current) return null;
            string? url = null, sha = null;
            long size = 0;
            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
                foreach (var asset in assets.EnumerateArray())
                {
                    if (!string.Equals(asset.GetProperty("name").GetString(), ExeName, StringComparison.OrdinalIgnoreCase)) continue;
                    url = asset.GetProperty("browser_download_url").GetString();
                    size = asset.TryGetProperty("size", out var s) && s.TryGetInt64(out var n) ? n : 0;
                    // GitHub gives each asset's SHA-256 as "sha256:<hex>".
                    sha = asset.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String && d.GetString() is { } digest
                        && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? digest["sha256:".Length..].ToLowerInvariant() : null;
                }
            return new Release(latest, url, size, sha);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>"v0.2.0" or "0.2.0" as a version; null for anything else.</summary>
    public static Version? Parse(string? tag)
    {
        var text = (tag ?? "").Trim().TrimStart('v', 'V');
        return Version.TryParse(text, out var v) ? new Version(v.Major, v.Minor, Math.Max(0, v.Build)) : null;
    }
}
