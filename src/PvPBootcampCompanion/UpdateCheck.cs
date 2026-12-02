using System.Net.Http.Headers;
using System.Text.Json;

namespace PvPBootcampCompanion;

/// <summary>
/// Is there a newer release on GitHub? Asks GitHub's public API for the latest release of this repository (no account,
/// nothing about you is sent beyond what any web request carries) at start and twice a day.
/// </summary>
public static class UpdateCheck
{
    public const string Repository = "nedimm/pvpbootcamp-companion";
    public const string ReleasesPage = "https://github.com/" + Repository + "/releases/latest";

    public static Version Current => typeof(UpdateCheck).Assembly.GetName().Version is { } v ? new Version(v.Major, v.Minor, Math.Max(0, v.Build)) : new Version(0, 0, 0);

    /// <summary>The newer version, or null (none, or GitHub didn't answer).</summary>
    public static async Task<Version?> NewerAsync(HttpMessageHandler? handler = null, CancellationToken ct = default)
    {
        try
        {
            using var http = handler is null ? new HttpClient() : new HttpClient(handler);
            http.Timeout = TimeSpan.FromSeconds(20);
            http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("PvPBootcampCompanion", Current.ToString(3)));
            http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            using var response = await http.GetAsync($"https://api.github.com/repos/{Repository}/releases/latest", ct);
            if (!response.IsSuccessStatusCode) return null;
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            return Parse(doc.RootElement.GetProperty("tag_name").GetString()) is { } latest && latest > Current ? latest : null;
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
