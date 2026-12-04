using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace PvPBootcampCompanion;

public sealed record LinkStart(string DeviceCode, string UserCode, string VerifyUrl, int ExpiresIn, int Interval);

public enum LinkState { Pending, Linked, Expired, Unknown, Failed }

public enum AnswerStatus { Ok, Unlinked, TooBig, Refused, Busy, Failed }

/// <summary>What pvpbootcamp.com answered: the two addon files and your focus's title.</summary>
public sealed record Answer(AnswerStatus Status, string? FocusLua = null, string? SyncedLua = null, string? FocusTitle = null, int? Fights = null, string? Error = null);

/// <summary>The calls to pvpbootcamp.com: link this PC, upload a log part, get the focus, send the addon's counts.</summary>
public sealed class ApiClient(string server, HttpMessageHandler? handler = null) : IDisposable
{
    private readonly HttpClient http = CreateClient(server, handler);

    private static HttpClient CreateClient(string server, HttpMessageHandler? handler)
    {
        var client = handler is null ? new HttpClient() : new HttpClient(handler);
        client.BaseAddress = new Uri(server.TrimEnd('/') + "/");
        client.Timeout = TimeSpan.FromMinutes(3);
        var version = typeof(ApiClient).Assembly.GetName().Version?.ToString(3) ?? "0";
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("PvPBootcampCompanion", version));
        return client;
    }

    public async Task<LinkStart> StartLinkAsync(string deviceName, CancellationToken ct)
    {
        using var response = await http.PostAsync("api/companion/link/start", Json(new { name = deviceName }), ct);
        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var r = doc.RootElement;
        return new LinkStart(r.GetProperty("deviceCode").GetString()!, r.GetProperty("userCode").GetString()!,
            r.GetProperty("verifyUrl").GetString()!, r.GetProperty("expiresIn").GetInt32(), r.GetProperty("interval").GetInt32());
    }

    public async Task<(LinkState State, string? Key)> PollLinkAsync(string deviceCode, CancellationToken ct)
    {
        using var response = await http.PostAsync("api/companion/link/token", Json(new { deviceCode }), ct);
        switch (response.StatusCode)
        {
            case HttpStatusCode.Accepted: return (LinkState.Pending, null);
            case HttpStatusCode.Gone: return (LinkState.Expired, null);
            case HttpStatusCode.NotFound: return (LinkState.Unknown, null);
            case HttpStatusCode.OK:
                using (var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct)))
                    return (LinkState.Linked, doc.RootElement.GetProperty("key").GetString());
            default: return (LinkState.Failed, null);
        }
    }

    public Task<Answer> UploadAsync(string key, byte[] gzipped, string levels, CancellationToken ct)
    {
        var content = new ByteArrayContent(gzipped);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/gzip");
        return SendAsync(HttpMethod.Post, "api/companion/logs", key, levels, content, ct);
    }

    public Task<Answer> FocusAsync(string key, string levels, CancellationToken ct) =>
        SendAsync(HttpMethod.Get, "api/companion/focus", key, levels, null, ct);

    public Task<Answer> ResultsAsync(string key, IEnumerable<AddonBattle> battles, string levels, CancellationToken ct) =>
        SendAsync(HttpMethod.Post, "api/companion/results", key, levels,
            Json(battles.Select(b => new { ended = b.Ended, kind = b.Kind, count = b.Count, minutes = b.Minutes })), ct);

    /// <summary>Your characters' newest builds, for the arena on pvpbootcamp.com (your own character, talents, bars and keys).</summary>
    public Task<Answer> BuildsAsync(string key, IEnumerable<AddonBuild> builds, CancellationToken ct) =>
        SendAsync(HttpMethod.Post, "api/companion/builds", key, "", Json(builds), ct);

    private async Task<Answer> SendAsync(HttpMethod method, string path, string key, string levels, HttpContent? content, CancellationToken ct)
    {
        var url = path + (string.IsNullOrEmpty(levels) ? "" : "?levels=" + Uri.EscapeDataString(levels));
        using var request = new HttpRequestMessage(method, url) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        try
        {
            using var response = await http.SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            switch (response.StatusCode)
            {
                case HttpStatusCode.OK:
                    using (var doc = JsonDocument.Parse(body))
                    {
                        var r = doc.RootElement;
                        return new Answer(AnswerStatus.Ok,
                            r.TryGetProperty("lua", out var lua) ? lua.GetString() : null,
                            r.TryGetProperty("synced", out var synced) ? synced.GetString() : null,
                            r.TryGetProperty("focus", out var focus) && focus.TryGetProperty("title", out var title) ? title.GetString() : null,
                            r.TryGetProperty("fights", out var fights) && fights.ValueKind == JsonValueKind.Number ? fights.GetInt32() : null);
                    }
                case HttpStatusCode.Unauthorized: return new Answer(AnswerStatus.Unlinked, Error: "This PC isn't linked any more.");
                case HttpStatusCode.RequestEntityTooLarge: return new Answer(AnswerStatus.TooBig, Error: "Too big for one upload.");
                case HttpStatusCode.TooManyRequests: return new Answer(AnswerStatus.Busy, Error: "Too many uploads: trying again later.");
                case HttpStatusCode.BadRequest: return new Answer(AnswerStatus.Refused, Error: ErrorOf(body));
                default: return new Answer(AnswerStatus.Failed, Error: $"pvpbootcamp.com answered {(int)response.StatusCode}.");
            }
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            return new Answer(AnswerStatus.Failed, Error: "Couldn't reach pvpbootcamp.com: " + e.Message);
        }
    }

    private static string? ErrorOf(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.TryGetProperty("error", out var e) ? e.GetString() : body;
        }
        catch (JsonException) { return body.Length > 200 ? body[..200] : body; }
    }

    private static StringContent Json(object value) =>
        new(JsonSerializer.Serialize(value, new JsonSerializerOptions(JsonSerializerDefaults.Web)), Encoding.UTF8, "application/json");

    public void Dispose() => http.Dispose();
}
