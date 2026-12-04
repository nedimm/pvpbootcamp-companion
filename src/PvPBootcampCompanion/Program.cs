namespace PvPBootcampCompanion;

internal static class Program
{
    /// <summary>
    /// PvP Bootcamp Companion. Options: --server http://localhost:5014 (another server, for testing; it's remembered, and
    /// the link starts over).
    /// </summary>
    [STAThread]
    private static void Main(string[] args)
    {
        using var mutex = new Mutex(true, "PvPBootcampCompanion-one-at-a-time", out var first);
        if (!first)
        {
            MessageBox.Show("PvP Bootcamp Companion is already running: look for its icon next to the clock.", "PvP Bootcamp Companion");
            return;
        }
        ApplicationConfiguration.Initialize();
        var settings = Settings.LoadAtStart();
        var server = ServerFrom(args);
        if (server is not null && !string.Equals(server, settings.Server, StringComparison.OrdinalIgnoreCase))
        {
            settings.Server = server;
            settings.Key = null; // a key belongs to one server
            settings.Save();
        }
        AppLog.Write($"started, version {typeof(Program).Assembly.GetName().Version?.ToString(3)}, server {settings.Server}");
        Application.Run(new TrayApp(settings));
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
