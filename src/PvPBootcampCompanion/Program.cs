namespace PvPBootcampCompanion;

internal static class Program
{
    /// <summary>
    /// PvP Bootcamp Companion. Options: --server http://localhost:5014 (another server, for testing; it's remembered, and
    /// the link starts over).
    /// </summary>
    private const string OneAtATime = "PvPBootcampCompanion-one-at-a-time";

    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Contains(Updater.FinishArg))
        {
            FinishUpdate();
            return;
        }
        using var mutex = new Mutex(true, OneAtATime, out var first);
        var updated = args.Contains(Updater.RestartArg);
        if (!first && updated)
        {
            // Just updated (0.1.4): give the copy that finished the update a moment to let go.
            try { first = mutex.WaitOne(TimeSpan.FromSeconds(30)); }
            catch (AbandonedMutexException) { first = true; }
        }
        if (!first)
        {
            MessageBox.Show("PvP Bootcamp Companion is already running: look for its icon next to the clock.", "PvP Bootcamp Companion");
            return;
        }
        ApplicationConfiguration.Initialize();
#if DEBUG
        // A local test feed for the one-click update: --update-feed http://localhost:8765/ serves releases/latest and the exe.
        if (Array.IndexOf(args, "--update-feed") is var f and >= 0 && f + 1 < args.Length)
        {
            UpdateCheck.LatestUrl = args[f + 1] + "releases/latest";
            UpdateCheck.DownloadPrefix = args[f + 1];
            TrayApp.InstallAtOnce = args.Contains("--update-now"); // the test installs without a click on the note
        }
#endif
        var settings = Settings.LoadAtStart();
        var server = ServerFrom(args);
        if (server is not null && !string.Equals(server, settings.Server, StringComparison.OrdinalIgnoreCase))
        {
            settings.Server = server;
            settings.Key = null; // a key belongs to one server
            settings.Save();
        }
        AppLog.Write($"started, version {typeof(Program).Assembly.GetName().Version?.ToString(3)}, server {settings.Server}{(updated ? ", just updated" : "")}");
        Updater.CleanUp(Application.ExecutablePath);
        Application.Run(new TrayApp(settings, updated));
    }

    /// <summary>
    /// The downloaded version, started by the old one as "….exe.new" (0.1.4): wait until the old one has quit, copy this
    /// file over the exe, start it, and exit.
    /// </summary>
    private static void FinishUpdate()
    {
        using (var wait = new Mutex(false, OneAtATime))
        {
            bool gone;
            try { gone = wait.WaitOne(TimeSpan.FromSeconds(60)); }
            catch (AbandonedMutexException) { gone = true; }
            if (!gone) { AppLog.Write("update: the old version didn't quit within a minute"); return; }
            wait.ReleaseMutex();
        }
        var exe = Updater.Finish(Environment.ProcessPath!);
        try { Updater.Restart(exe); }
        catch (Exception e) { AppLog.Write("update: couldn't start " + exe + ": " + e.Message); }
    }

    private static string? ServerFrom(string[] args)
    {
        var i = Array.IndexOf(args, "--server");
        if (i < 0 || i + 1 >= args.Length) return null;
        return Uri.TryCreate(args[i + 1], UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"
            ? uri.GetLeftPart(UriPartial.Authority)
            : null;
    }
}
