using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PvPBootcampCompanion;

/// <summary>What one round did with the logs (0.1.7): parts and fights sent, or why it couldn't.</summary>
public sealed record UploadCheck(int Parts, int Fights, string? Error, bool NoLogs);

/// <summary>
/// The app's work, without any window: upload the new parts of your combat logs, send the addon's counts, and write
/// Focus.lua and Synced.lua into the addon's folder. The tray app runs it every few seconds.
/// </summary>
public sealed class Worker(Settings settings, ApiClient api, TimeProvider? clock = null)
{
    private readonly TimeProvider time = clock ?? TimeProvider.System;

    /// <summary>A log is uploaded once WoW hasn't written to it for this long (the addon stops logging after a battleground).</summary>
    public static TimeSpan Quiet { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>A log that keeps growing (logging stayed on in a city) is still uploaded this often.</summary>
    public static TimeSpan AtLeastEvery { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>Logs older than this when the app first sees them aren't uploaded (old fights: not this week's kaizen).</summary>
    public static TimeSpan OldLog { get; set; } = TimeSpan.FromDays(7);

    public string Status { get; private set; } = "Starting";

    /// <summary>Set when pvpbootcamp.com doesn't know this PC's key any more (removed on the account page).</summary>
    public bool Unlinked { get; private set; }

    private readonly Dictionary<string, DateTime> savedSeen = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Dictionary<string, int>> levelsByFile = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<AddonBattle>> battlesByFile = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<AddonBuild>> buildsByFile = new(StringComparer.OrdinalIgnoreCase);
    private DateTimeOffset buildsRetryAt = DateTimeOffset.MinValue;

    /// <summary>After a failed send of the builds, the next try waits this long.</summary>
    public static TimeSpan BuildsRetry { get; set; } = TimeSpan.FromMinutes(10);
    private DateTimeOffset lastUploadTry = DateTimeOffset.MinValue;

    public string Levels => SavedVariables.LevelsText(levelsByFile.Values);

    /// <summary>What the last round did with the logs; null when it didn't get to them (not linked, no folder, an error).</summary>
    public UploadCheck? LastCheck { get; private set; }

    /// <summary>
    /// The answer to "Upload now" (0.1.7, your idea 2026-12-10: after a click nothing showed whether it had even looked):
    /// fights sent, nothing new since the last upload, or why it couldn't.
    /// </summary>
    public static string Describe(UploadCheck? check, DateTimeOffset? lastUpload, DateTimeOffset now)
    {
        if (check is null) return "Couldn't check your log just now. The Companion app tries again by itself.";
        if (check.Error == UnlinkedMark) return "This PC isn't linked to your account any more: link it again to keep uploading.";
        if (check.Error is { } reach && reach.StartsWith("Couldn't reach", StringComparison.Ordinal) && check.Fights == 0)
            return "Couldn't reach pvpbootcamp.com just now. The Companion app tries again by itself in a minute.";
        if (check.Error is { } error)
            return (check.Fights > 0 ? $"Sent {Fights(check.Fights)}, then stopped" : "Couldn't upload just now") + " (" + error.TrimEnd('.') +
                "). The Companion app tries again by itself in a minute.";
        if (check.NoLogs) return "No combat log yet: play a battleground, a duel or a world PvP fight with the addon on.";
        if (check.Fights > 0) return $"Sent {Fights(check.Fights)} just now.";
        if (check.Parts > 0) return "Sent the new part of your log just now: no fights in it.";
        if (lastUpload is not { } last) return "Checked just now: no fights in your log yet.";
        var local = last.ToLocalTime();
        var when = local.Date == now.ToLocalTime().Date ? local.ToString("HH:mm") : local.ToString("ddd d MMM, HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        return $"Checked just now: no new fights since {when}.";
    }

    private const string UnlinkedMark = "unlinked";

    private static string Fights(int n) => n == 1 ? "1 fight" : $"{n} fights";

    /// <summary>One round: the addon's saved file, then the logs. Returns true when the addon files were written.</summary>
    public async Task<bool> RunOnceAsync(CancellationToken ct, bool force = false)
    {
        LastCheck = null;
        var key = settings.Key;
        if (key is null || string.IsNullOrEmpty(settings.WowFolder)) return false;
        var wrote = false;
        wrote |= await SendResultsAsync(key, ct);
        await SendBuildsAsync(key, ct);
        wrote |= await UploadLogsAsync(key, force, ct);
        return wrote;
    }

    /// <summary>The focus and synced files now (after linking, at start).</summary>
    public async Task<bool> RefreshFocusAsync(CancellationToken ct)
    {
        var key = settings.Key;
        if (key is null || string.IsNullOrEmpty(settings.WowFolder)) return false;
        ReadSavedFiles(out _);
        return Handle(await api.FocusAsync(key, Levels, ct));
    }

    private async Task<bool> SendResultsAsync(string key, CancellationToken ct)
    {
        ReadSavedFiles(out var battles);
        var since = settings.ResultsSentUntil ?? DateTimeOffset.MinValue;
        var fresh = battles.Where(b => b.Ended > since).OrderBy(b => b.Ended).Take(50).ToList();
        if (fresh.Count == 0) return false;
        var answer = await api.ResultsAsync(key, fresh, Levels, ct);
        if (answer.Status == AnswerStatus.Ok || answer.Status == AnswerStatus.Refused)
        {
            settings.ResultsSentUntil = fresh[^1].Ended;
            settings.Save();
        }
        return Handle(answer);
    }

    /// <summary>
    /// Your characters' newest builds, when they changed since the last send (the game writes the saved file when you log
    /// out or reload, so this follows your login and each battleground).
    /// </summary>
    private async Task SendBuildsAsync(string key, CancellationToken ct)
    {
        var builds = SavedVariables.Newest(buildsByFile.Values);
        if (builds.Count == 0 || time.GetUtcNow() < buildsRetryAt) return;
        // With the key: linked to another account, the builds go there too.
        var print = Convert.ToHexString(SHA256.HashData([.. Encoding.UTF8.GetBytes(key), .. JsonSerializer.SerializeToUtf8Bytes(builds)]));
        if (print == settings.BuildsSent) return;
        var answer = await api.BuildsAsync(key, builds, ct);
        switch (answer.Status)
        {
            case AnswerStatus.Ok or AnswerStatus.Refused:
                settings.BuildsSent = print;
                settings.Save();
                AppLog.Write(answer.Status == AnswerStatus.Ok ? $"builds sent: {builds.Count} characters" : $"builds refused: {answer.Error}");
                break;
            case AnswerStatus.Unlinked:
                Handle(answer);
                break;
            default:
                buildsRetryAt = time.GetUtcNow() + BuildsRetry; // not this round's status: the focus stays on screen
                AppLog.Write($"builds not sent: {answer.Error}");
                break;
        }
    }

    /// <summary>The battles in all the addon's saved files (each file read again only when the game wrote it).</summary>
    private void ReadSavedFiles(out List<AddonBattle> battles)
    {
        battles = [];
        foreach (var file in WowFolder.SavedVariables(settings.WowFolder!))
        {
            try
            {
                var written = File.GetLastWriteTimeUtc(file);
                if (!savedSeen.TryGetValue(file, out var seen) || seen != written)
                {
                    var text = File.ReadAllText(file, Encoding.UTF8);
                    var (list, levels) = SavedVariables.Read(text);
                    savedSeen[file] = written;
                    battlesByFile[file] = list;
                    levelsByFile[file] = levels;
                    buildsByFile[file] = SavedVariables.Builds(text);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException)
            {
                AppLog.Write($"couldn't read the addon's saved file: {e.Message}");
            }
        }
        foreach (var list in battlesByFile.Values) battles.AddRange(list);
    }

    private async Task<bool> UploadLogsAsync(string key, bool force, CancellationToken ct)
    {
        var logs = WowFolder.Logs(settings.WowFolder!);
        if (!Directory.Exists(logs)) { Status = "Waiting for your first combat log"; LastCheck = new UploadCheck(0, 0, null, true); return false; }
        var now = time.GetUtcNow();
        var wrote = false;
        int sentParts = 0, sentFights = 0, files = 0;
        foreach (var file in new DirectoryInfo(logs).EnumerateFiles("WoWCombatLog*.txt").OrderBy(f => f.LastWriteTimeUtc))
        {
            files++;
            if (!settings.Offsets.TryGetValue(file.Name, out var offset))
            {
                // First look at this file: an old one is skipped, a recent one is uploaded from its start.
                offset = now - file.LastWriteTimeUtc > OldLog ? file.Length : 0;
                settings.Offsets[file.Name] = offset;
                settings.Save();
            }
            if (file.Length <= offset) continue;
            var quiet = now - file.LastWriteTimeUtc >= Quiet;
            var overdue = now - lastUploadTry >= AtLeastEvery;
            if (!quiet && !overdue && !force) { Status = "A fight is being logged: uploading when it's over"; continue; }
            lastUploadTry = now;
            List<LogPart> parts;
            try { parts = LogParts.Read(file.FullName, offset); }
            catch (IOException e) { AppLog.Write($"couldn't read {file.Name}: {e.Message}"); continue; }
            foreach (var part in parts)
            {
                var answer = await api.UploadAsync(key, LogParts.Gzip(part.Text), Levels, ct);
                if (answer.Status is AnswerStatus.Unlinked or AnswerStatus.Busy or AnswerStatus.Failed)
                {
                    Handle(answer);
                    LastCheck = new UploadCheck(sentParts, sentFights, answer.Status == AnswerStatus.Unlinked
                        ? UnlinkedMark : answer.Error ?? "something went wrong", false);
                    return wrote; // try again later from the same place
                }
                if (answer.Status != AnswerStatus.Ok) AppLog.Write($"{file.Name}: a part was refused ({answer.Error}), skipped");
                settings.Offsets[file.Name] = part.End;
                if (answer.Status == AnswerStatus.Ok)
                {
                    settings.LastUpload = now;
                    sentParts++;
                    sentFights += answer.Fights ?? 0;
                    AppLog.Write($"{file.Name}: uploaded up to {part.End:N0} bytes, {answer.Fights} fights");
                }
                settings.Save();
                wrote |= Handle(answer);
            }
        }
        LastCheck = new UploadCheck(sentParts, sentFights, null, files == 0);
        return wrote;
    }

    /// <summary>Writes the addon files from an answer; notes a lost link or an error.</summary>
    private bool Handle(Answer answer)
    {
        switch (answer.Status)
        {
            case AnswerStatus.Unlinked:
                Unlinked = true;
                Status = "This PC isn't linked any more: link it again";
                return false;
            case AnswerStatus.Ok:
                break;
            default:
                Status = answer.Error ?? "Something went wrong";
                if (answer.Error is not null) AppLog.Write(answer.Error);
                return false;
        }
        if (answer.FocusTitle is not null) settings.FocusTitle = answer.FocusTitle;
        var addon = WowFolder.AddonFolder(settings.WowFolder!);
        if (addon is null)
        {
            Status = "Install the PvP Bootcamp addon to see your focus in the game";
            return false;
        }
        var wrote = false;
        if (answer.FocusLua is not null) wrote |= WriteIfChanged(Path.Combine(addon, "Focus.lua"), answer.FocusLua);
        if (answer.SyncedLua is not null) wrote |= WriteIfChanged(Path.Combine(addon, "Synced.lua"), answer.SyncedLua);
        Status = settings.FocusTitle is { } title ? $"Your focus: {title}" : "Linked";
        settings.Save();
        return wrote;
    }

    /// <summary>Writes the file (through a temporary file) when its content, apart from the "updated" line, changed.</summary>
    public static bool WriteIfChanged(string path, string content)
    {
        static string Core(string s) => string.Join("\n", s.Replace("\r\n", "\n").Split('\n').Where(l => !l.TrimStart().StartsWith("updated =", StringComparison.Ordinal)));
        try
        {
            if (File.Exists(path) && Core(File.ReadAllText(path)) == Core(content)) return false;
            var temp = path + ".tmp";
            File.WriteAllText(temp, content.Replace("\r\n", "\n").Replace("\n", "\r\n"), new UTF8Encoding(false));
            File.Move(temp, path, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            AppLog.Write($"couldn't write {Path.GetFileName(path)}: {e.Message}");
            return false;
        }
    }
}
