using System.Diagnostics;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace PvPBootcampCompanion;

/// <summary>
/// One-click update (0.1.4). The new exe is downloaded next to the running one as "….exe.new" and checked (size,
/// GitHub's SHA-256, a Windows program of the promised version). The running version then starts it with
/// <see cref="FinishArg"/> and quits; the new one waits for it to be gone, copies itself over the exe (same name, so the
/// Startup shortcut and pinned shortcuts keep working), starts that with <see cref="RestartArg"/> and exits.
/// Nothing that runs is ever renamed: a single-file app reads parts of itself from its own file while it runs (the first
/// try on 2026-12-04 renamed the running exe, which then couldn't load what it needed to start the new version).
/// </summary>
public static class Updater
{
    public const string FinishArg = "--finish-update";
    public const string RestartArg = "--updated";
    public const string NewSuffix = ".new";

    /// <summary>Downloads and checks the new version as "….exe.new"; null when it's ready, otherwise why not.</summary>
    public static async Task<string?> DownloadAsync(Release release, string exePath, HttpMessageHandler? handler = null, CancellationToken ct = default)
    {
        if (release.ExeUrl is not { } url || !url.StartsWith(UpdateCheck.DownloadPrefix, StringComparison.OrdinalIgnoreCase))
            return "the release has no Companion app file";
        var fresh = exePath + NewSuffix;
        try
        {
            using (var http = handler is null ? new HttpClient() : new HttpClient(handler))
            {
                http.Timeout = TimeSpan.FromMinutes(10);
                http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("PvPBootcampCompanion", UpdateCheck.Current.ToString(3)));
                using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
                if (!response.IsSuccessStatusCode) return $"the download answered {(int)response.StatusCode}";
                await using var source = await response.Content.ReadAsStreamAsync(ct);
                await using var target = new FileStream(fresh, FileMode.Create, FileAccess.Write, FileShare.None);
                await source.CopyToAsync(target, ct);
            }

            if (release.Size > 0 && new FileInfo(fresh).Length != release.Size) return Fail(fresh, "the download was incomplete");
            if (release.Sha256 is { } want)
            {
                string got;
                await using (var read = File.OpenRead(fresh)) got = Convert.ToHexStringLower(await SHA256.HashDataAsync(read, ct));
                if (!string.Equals(got, want, StringComparison.OrdinalIgnoreCase)) return Fail(fresh, "the download was damaged");
            }
            if (!IsProgram(fresh)) return Fail(fresh, "the download isn't a Windows program");
            if (VersionOf(fresh) != release.Version) return Fail(fresh, "the download isn't version " + release.Version.ToString(3));
            AppLog.Write($"downloaded {release.Version.ToString(3)} and checked it: {fresh}");
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or HttpRequestException or TaskCanceledException)
        {
            AppLog.Write("update failed: " + e.Message);
            return Fail(fresh, e is UnauthorizedAccessException ? "Windows doesn't let it write to its own folder" : "the download stopped");
        }
    }

    /// <summary>The running version: start the downloaded one to finish the update (then quit at once).</summary>
    public static void StartFinisher(string exePath) =>
        Process.Start(new ProcessStartInfo(exePath + NewSuffix, FinishArg) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exePath) });

    /// <summary>
    /// The downloaded version (run as "….exe.new", after the old one has quit): copy itself over the exe. Retries while
    /// Windows still holds the old file for a moment. Returns the exe to start: the new one, or the old one when the copy
    /// never worked (so you're never left without the app).
    /// </summary>
    public static string Finish(string newPath, TimeSpan? retryFor = null)
    {
        var exe = newPath.EndsWith(NewSuffix, StringComparison.OrdinalIgnoreCase) ? newPath[..^NewSuffix.Length] : newPath;
        var until = DateTime.UtcNow + (retryFor ?? TimeSpan.FromSeconds(20));
        for (var tries = 1; ; tries++)
        {
            try
            {
                File.Copy(newPath, exe, overwrite: true);
                AppLog.Write($"update finished: {exe} is version {VersionOf(exe)?.ToString(3)}" + (tries > 1 ? $" (after {tries} tries)" : ""));
                return exe;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (DateTime.UtcNow >= until)
                {
                    AppLog.Write($"update couldn't replace {exe} after {tries} tries ({e.Message}): starting the old version");
                    return exe;
                }
                Thread.Sleep(250);
            }
        }
    }

    /// <summary>Starts the exe after an update; it shows that it was updated.</summary>
    public static void Restart(string exePath) =>
        Process.Start(new ProcessStartInfo(exePath, RestartArg) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exePath) });

    /// <summary>At start: remove the "….exe.new" an update left (the finisher may still be closing: a few tries).</summary>
    public static void CleanUp(string exePath)
    {
        var leftover = exePath + NewSuffix;
        if (!File.Exists(leftover)) return;
        Task.Run(async () =>
        {
            for (var i = 0; i < 40 && File.Exists(leftover) && !TryDelete(leftover); i++) await Task.Delay(500);
        });
    }

    /// <summary>The version a Windows program says it is (its file version, as 0.1.4).</summary>
    public static Version? VersionOf(string path) =>
        FileVersionInfo.GetVersionInfo(path) is { FileMajorPart: var a, FileMinorPart: var b, FileBuildPart: var c } && (a | b | c) != 0
            ? new Version(a, b, c) : null;

    private static bool IsProgram(string path)
    {
        Span<byte> head = stackalloc byte[2];
        using var f = File.OpenRead(path);
        return f.Read(head) == 2 && head[0] == (byte)'M' && head[1] == (byte)'Z';
    }

    private static string Fail(string fresh, string reason)
    {
        TryDelete(fresh);
        AppLog.Write("update not installed: " + reason);
        return reason;
    }

    private static bool TryDelete(string path)
    {
        try { File.Delete(path); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
