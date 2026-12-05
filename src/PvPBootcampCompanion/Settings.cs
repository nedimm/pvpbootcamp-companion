using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PvPBootcampCompanion;

/// <summary>
/// What the app remembers, in %APPDATA%\PvPBootcampCompanion\settings.json. The key that links this PC to your account
/// is stored encrypted with Windows (DPAPI, your Windows user only); it never leaves this PC except to pvpbootcamp.com.
/// </summary>
public sealed class Settings
{
    public const string DefaultServer = "https://pvpbootcamp.com";

    public string Server { get; set; } = DefaultServer;
    public string? WowFolder { get; set; }
    public string? ProtectedKey { get; set; }
    public string? LinkedAs { get; set; }

    /// <summary>How far each combat log file has been uploaded (bytes), by file name.</summary>
    public Dictionary<string, long> Offsets { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The addon's battle counts up to this time have been sent.</summary>
    public DateTimeOffset? ResultsSentUntil { get; set; }

    /// <summary>A fingerprint of the builds last sent: they go again only when they changed.</summary>
    public string? BuildsSent { get; set; }

    public bool Paused { get; set; }
    public DateTimeOffset? LastUpload { get; set; }
    public string? FocusTitle { get; set; }

    [JsonIgnore]
    public string? Key
    {
        get
        {
            if (string.IsNullOrEmpty(ProtectedKey)) return null;
            try
            {
                var bytes = ProtectedData.Unprotect(Convert.FromBase64String(ProtectedKey), Entropy, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(bytes);
            }
            catch (Exception e) when (e is CryptographicException or FormatException)
            {
                return null; // another Windows user's file, or damaged: link again
            }
        }
        set => ProtectedKey = value is null
            ? null
            : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value), Entropy, DataProtectionScope.CurrentUser));
    }

    [JsonIgnore] public bool Linked => Key is not null;

    private static readonly byte[] Entropy = "PvPBootcampCompanion"u8.ToArray();
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string Folder { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PvPBootcampCompanion");

    private static string FilePath => Path.Combine(Folder, "settings.json");

    /// <summary>
    /// True when settings.json was there but couldn't be read, even after waiting: the app then never saves over it
    /// (it would lose your link and how far each log was uploaded).
    /// </summary>
    [JsonIgnore] public bool ReadFailed { get; private set; }

    /// <summary>How long the start waits for settings or the key that can't be read yet, and how often it tries; tests shorten it.</summary>
    public static TimeSpan RetryFor { get; set; } = TimeSpan.FromSeconds(60);
    public static TimeSpan RetryEvery { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// At start (0.1.3): read the settings and the key, and wait up to a minute when Windows can't give them yet. Added
    /// for a "link this PC again" after a sign-in on 2026-12-04; the real cause, found 2026-12-05, was on the developer's
    /// PC only: the app had been started from inside the Claude desktop app (an MSIX package), whose %APPDATA% is a
    /// private copy, so the link was saved there, and the app Windows starts read the real, unlinked folder. The wait
    /// stays as a harmless guard.
    /// </summary>
    public static Settings LoadAtStart()
    {
        var settings = Load();
        if (settings.ReadFailed || string.IsNullOrEmpty(settings.ProtectedKey) || settings.Key is not null) return settings;
        var until = DateTime.UtcNow + RetryFor;
        var tries = 0;
        while (settings.Key is null && DateTime.UtcNow < until)
        {
            Thread.Sleep(RetryEvery);
            tries++;
        }
        AppLog.Write(settings.Key is null
            ? $"the link key couldn't be read after {tries} tries: link this PC again"
            : $"the link key was readable after {tries} tries");
        return settings;
    }

    public static Settings Load()
    {
        var until = DateTime.UtcNow + RetryFor;
        for (var tries = 0; ; tries++)
        {
            try
            {
                if (!File.Exists(FilePath)) return new();
                var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), Json) ?? new();
                if (tries > 0) AppLog.Write($"settings were readable after {tries} tries");
                return settings;
            }
            catch (JsonException e)
            {
                // Damaged: keep a copy, then start fresh.
                AppLog.Write("settings damaged, starting fresh (copy in settings.json.bad): " + e.Message);
                try { File.Copy(FilePath, FilePath + ".bad", overwrite: true); } catch (Exception) { /* the copy is only a help */ }
                return new();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (DateTime.UtcNow >= until)
                {
                    AppLog.Write($"settings unreadable after {tries + 1} tries, not touching them: " + e.Message);
                    return new() { ReadFailed = true };
                }
                Thread.Sleep(RetryEvery);
            }
        }
    }

    public void Save()
    {
        if (ReadFailed)
        {
            AppLog.Write("settings not saved: they couldn't be read at start");
            return;
        }
        Directory.CreateDirectory(Folder);
        var temp = FilePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, Json));
        File.Move(temp, FilePath, overwrite: true);
    }
}

/// <summary>A short log of what the app did (no log contents, no keys), for when something doesn't work.</summary>
public static class AppLog
{
    private static readonly object Gate = new();

    public static void Write(string line)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Settings.Folder);
                var path = Path.Combine(Settings.Folder, "companion.log");
                if (File.Exists(path) && new FileInfo(path).Length > 1_000_000) File.Move(path, path + ".old", overwrite: true);
                File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}{Environment.NewLine}");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // never stop the app over its own log
        }
    }
}
