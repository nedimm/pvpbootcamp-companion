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

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath)) return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), Json) ?? new();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            AppLog.Write("settings unreadable, starting fresh: " + e.Message);
        }
        return new();
    }

    public void Save()
    {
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
        catch (IOException)
        {
            // never stop the app over its own log
        }
    }
}
