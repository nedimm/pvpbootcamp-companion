namespace PvPBootcampCompanion.Tests;

/// <summary>
/// 0.1.3: the settings are waited for when Windows can't give them right after a sign-in, never saved over when they
/// couldn't be read, and the app starts with Windows through a Startup-folder shortcut. Everything in a temp folder;
/// the real settings, Startup folder and registry are never touched.
/// </summary>
[Collection("app folder")]
public class StartupTests : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("pbc-start-");
    private readonly string oldFolder = Settings.Folder;
    private readonly string oldStartup = Autostart.StartupFolder;
    private readonly bool oldRegistry = Autostart.UseRegistry;
    private readonly TimeSpan oldFor = Settings.RetryFor, oldEvery = Settings.RetryEvery;

    public StartupTests()
    {
        Settings.Folder = Path.Combine(root.FullName, "appdata");
        Directory.CreateDirectory(Settings.Folder);
        Autostart.StartupFolder = Path.Combine(root.FullName, "Startup");
        Autostart.UseRegistry = false;
        Settings.RetryEvery = TimeSpan.FromMilliseconds(100);
    }

    public void Dispose()
    {
        Settings.Folder = oldFolder;
        Autostart.StartupFolder = oldStartup;
        Autostart.UseRegistry = oldRegistry;
        Settings.RetryFor = oldFor;
        Settings.RetryEvery = oldEvery;
        root.Delete(recursive: true);
    }

    private string SettingsFile => Path.Combine(Settings.Folder, "settings.json");

    private void WriteSaved() => new Settings { LinkedAs = "REIHAX-LEGION", WowFolder = @"C:\WoW\_forever_" }.Save();

    [Fact]
    public async Task Settings_that_are_locked_at_start_are_waited_for_and_read()
    {
        WriteSaved();
        Settings.RetryFor = TimeSpan.FromSeconds(10);
        var locked = new FileStream(SettingsFile, FileMode.Open, FileAccess.Read, FileShare.None);
        var release = Task.Delay(500).ContinueWith(_ => locked.Dispose());

        var settings = Settings.Load();
        await release;

        Assert.False(settings.ReadFailed);
        Assert.Equal("REIHAX-LEGION", settings.LinkedAs);
        Assert.Contains("settings were readable after", File.ReadAllText(Path.Combine(Settings.Folder, "companion.log")));
    }

    [Fact]
    public void Settings_that_stay_unreadable_are_never_saved_over()
    {
        WriteSaved();
        var before = File.ReadAllText(SettingsFile);
        Settings.RetryFor = TimeSpan.FromMilliseconds(300);
        Settings settings;
        using (new FileStream(SettingsFile, FileMode.Open, FileAccess.Read, FileShare.None))
            settings = Settings.Load();

        Assert.True(settings.ReadFailed);
        Assert.False(settings.Linked);
        settings.WowFolder = @"D:\somewhere";
        settings.Save();
        Assert.Equal(before, File.ReadAllText(SettingsFile));
    }

    [Fact]
    public void Damaged_settings_start_fresh_and_keep_a_copy()
    {
        File.WriteAllText(SettingsFile, "{ not json");

        var settings = Settings.Load();

        Assert.False(settings.ReadFailed);
        Assert.Null(settings.LinkedAs);
        Assert.Equal("{ not json", File.ReadAllText(SettingsFile + ".bad"));
    }

    [Fact]
    public void Start_with_Windows_is_a_Startup_folder_shortcut_to_the_running_version()
    {
        var old = @"C:\Apps\0.1.2\PvPBootcampCompanion.exe";
        var now = @"C:\Apps\0.1.3\PvPBootcampCompanion.exe";
        Assert.False(Autostart.IsOn());

        Autostart.Set(true, old);
        Assert.True(Autostart.IsOn());
        Assert.Equal(old, Autostart.ShortcutTarget(), ignoreCase: true);

        Autostart.Refresh(now); // a new version started: the shortcut follows it
        Assert.Equal(now, Autostart.ShortcutTarget(), ignoreCase: true);

        Autostart.Set(false, now);
        Assert.False(Autostart.IsOn());
        Assert.False(File.Exists(Autostart.ShortcutPath));
    }

    [Fact]
    public void Off_stays_off_when_a_new_version_starts()
    {
        Autostart.Refresh(@"C:\Apps\0.1.3\PvPBootcampCompanion.exe");
        Assert.False(Autostart.IsOn());
    }
}
