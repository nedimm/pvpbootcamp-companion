namespace PvPBootcampCompanion;

/// <summary>The icon next to the clock: what the app is doing, and a menu. It does its work every 15 seconds.</summary>
public sealed class TrayApp : ApplicationContext
{
    public static readonly Icon AppIcon = LoadIcon();

    private readonly Settings settings;
    private ApiClient api;
    private Worker worker;
    private readonly NotifyIcon tray;
    private readonly ToolStripMenuItem statusItem = new() { Enabled = false };
    private readonly ToolStripMenuItem linkItem = new("Link to your PvP Bootcamp account…");
    private readonly ToolStripMenuItem uploadItem = new("Upload now");
    private readonly ToolStripMenuItem pauseItem = new("Pause uploads") { CheckOnClick = true };
    private readonly ToolStripMenuItem startItem = new("Start with Windows") { CheckOnClick = true };
    private readonly ToolStripMenuItem folderItem = new();
    private readonly ToolStripMenuItem unlinkItem = new("Unlink this PC");
    private readonly ToolStripMenuItem updateItem = new() { Visible = false };
    private readonly System.Windows.Forms.Timer updateTimer = new() { Interval = 12 * 60 * 60 * 1000 };
    private Version? told;
    private Release? available; // a newer release on GitHub (0.1.4: one click installs it)
    private bool updating;
    /// <summary>Debug test feed only: install a found update without waiting for a click.</summary>
    public static bool InstallAtOnce { get; set; }
    private bool balloonIsUpdate; // the note on screen offers the update: clicking it installs
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 15_000 };
    private bool busy;
    private LinkForm? linking; // the open link window: a second click brings it to the front instead of opening another
    private StatusForm? statusForm; // the app's own window, opened by a click on the icon (0.1.2)
    private string? uploadNote; // the answer to the last "Upload now" (0.1.7), shown in the window for a few minutes
    private DateTimeOffset uploadNoteAt;

    public TrayApp(Settings settings, bool justUpdated = false)
    {
        this.settings = settings;
        api = new ApiClient(settings.Server);
        worker = new Worker(settings, api);
        var menu = new ContextMenuStrip();
        menu.Items.AddRange([
            statusItem, updateItem, new ToolStripSeparator(), linkItem, uploadItem,
            new ToolStripMenuItem("Open pvpbootcamp.com", null, (_, _) => LinkForm.OpenUrl(settings.Server)),
            new ToolStripSeparator(), pauseItem, startItem, folderItem, unlinkItem,
            new ToolStripSeparator(), new ToolStripMenuItem("Quit", null, (_, _) => Quit()),
        ]);
        tray = new NotifyIcon { Icon = AppIcon, ContextMenuStrip = menu, Visible = true, Text = "PvP Bootcamp Companion" };
        // A click on the icon opens the app's own window (0.1.2; it used to open the account page on the site).
        tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowStatus(); };
        tray.BalloonTipClicked += async (_, _) => { if (balloonIsUpdate) await UpdateSafelyAsync(); };
        linkItem.Click += (_, _) => Link();
        uploadItem.Click += async (_, _) => await UploadNowAsync();
        pauseItem.CheckedChanged += (_, _) => { settings.Paused = pauseItem.Checked; settings.Save(); Refresh(); };
        startItem.CheckedChanged += (_, _) => Autostart.Set(startItem.Checked, Application.ExecutablePath);
        folderItem.Click += (_, _) => ChooseFolder();
        unlinkItem.Click += (_, _) => Unlink();
        timer.Tick += async (_, _) => await TickAsync();

        pauseItem.Checked = settings.Paused;
        Autostart.Refresh(Application.ExecutablePath); // 0.1.3: the old Run entry becomes a Startup-folder shortcut to this version
        startItem.Checked = Autostart.IsOn();
        if (!WowFolder.IsValid(settings.WowFolder))
        {
            settings.WowFolder = WowFolder.Find();
            settings.Save();
        }
        Refresh();
        timer.Start();
        updateItem.Click += async (_, _) => await UpdateSafelyAsync();
        updateTimer.Tick += async (_, _) => await CheckForUpdateAsync();
        updateTimer.Start();
        _ = CheckForUpdateAsync();
        if (!WowFolder.IsValid(settings.WowFolder) && !settings.ReadFailed) ChooseFolder();
        if (justUpdated && !settings.ReadFailed) Notify($"Updated to {UpdateCheck.Current.ToString(3)}. It goes on uploading your fights.");
        if (settings.ReadFailed) Notify("Couldn't read the app's settings. Quit it (right-click the icon) and start it again.");
        else if (!settings.Linked) Link();
        else _ = StartAsync();
    }

    private async Task StartAsync()
    {
        if (await worker.RefreshFocusAsync(CancellationToken.None)) Notify("Your focus is in the addon: /reload in the game.");
        Refresh();
        await TickAsync();
    }

    private async Task TickAsync(bool force = false)
    {
        if (busy || settings.Paused || !settings.Linked) return;
        busy = true;
        try
        {
            if (await worker.RunOnceAsync(CancellationToken.None, force))
                Notify($"New focus{(settings.FocusTitle is { } t ? ": " + t : "")}. In the game: /reload at the gates.");
            if (worker.Unlinked)
            {
                settings.Key = null;
                settings.Save();
                Notify("This PC was removed from your account: link it again to keep uploading.");
            }
        }
        catch (Exception e)
        {
            AppLog.Write("error: " + e);
        }
        finally
        {
            busy = false;
            Refresh();
        }
    }

    /// <summary>
    /// "Upload now" (0.1.7): "Checking your log…" at once, then what happened (fights sent, nothing new since …, or why
    /// not), in the window and as a note next to the clock, so the answer shows with the window closed too.
    /// </summary>
    private async Task UploadNowAsync()
    {
        if (!settings.Linked || settings.Paused || updating) return;
        SetNote("Checking your log…");
        while (busy) await Task.Delay(200); // a round already running: wait, then check once more
        await TickAsync(force: true);
        var text = Worker.Describe(worker.LastCheck, settings.LastUpload, DateTimeOffset.Now);
        AppLog.Write("upload now: " + text);
        SetNote(text);
        Notify(text);
    }

    private void SetNote(string text)
    {
        uploadNote = text;
        uploadNoteAt = DateTimeOffset.Now;
        Refresh();
    }

    /// <summary>A newer release on GitHub: a menu line and a button in the window to install it, and one note per version.</summary>
    private async Task CheckForUpdateAsync()
    {
        try { await FindUpdateAsync(); }
        catch (Exception e) { AppLog.Write("update error: " + e); } // it runs on its own: nothing else would see the error
    }

    private async Task FindUpdateAsync()
    {
        if (updating || await UpdateCheck.NewerAsync() is not { } release) return;
        available = release;
        var version = release.Version.ToString(3);
        updateItem.Text = $"Update to {version}";
        updateItem.Visible = true;
        Refresh();
        if (release.Version != told)
        {
            told = release.Version;
            Notify($"Version {version} is out: click here to update. It takes a few seconds.", update: true);
        }
        if (InstallAtOnce) await UpdateSafelyAsync();
    }

    /// <summary>
    /// One click (0.1.4): wait for an upload in progress, download and swap the exe, start the new version and quit.
    /// When it can't (no exe in the release, a folder Windows protects), the download page opens as before; whatever
    /// goes wrong, uploads go on.
    /// </summary>
    private async Task UpdateSafelyAsync()
    {
        if (updating || available is not { } release) return;
        updating = true;
        var version = release.Version.ToString(3);
        updateItem.Enabled = false;
        updateItem.Text = $"Updating to {version}…";
        timer.Stop();
        Notify($"Updating to {version}: the Companion app restarts in a moment.");
        Refresh();
        string? reason;
        var exe = Application.ExecutablePath;
        try
        {
            while (busy) await Task.Delay(500);
            reason = await Updater.DownloadAsync(release, exe);
            if (reason is null)
            {
                AppLog.Write("restarting as " + version);
                Updater.StartFinisher(exe); // the new version waits for this one to quit, takes its place and starts
                Quit();
                return;
            }
        }
        catch (Exception e)
        {
            AppLog.Write("update error: " + e);
            reason = "something went wrong";
        }
        GoOn(version);
        Notify($"Couldn't update by itself ({reason}). The download page opens: replace the file there.");
        LinkForm.OpenUrl(UpdateCheck.ReleasesPage);
    }

    private void GoOn(string version)
    {
        updating = false;
        updateItem.Enabled = true;
        updateItem.Text = $"Update to {version}";
        timer.Start();
        Refresh();
    }

    private void Refresh()
    {
        var status = updating ? "Updating…"
            : settings.ReadFailed ? "Couldn't read its settings: quit and start again"
            : !WowFolder.IsValid(settings.WowFolder) ? "Choose your WoW: Forever folder"
            : !settings.Linked ? "Not linked yet"
            : settings.Paused ? "Paused"
            : worker.Status;
        if (settings.LastUpload is { } last && settings.Linked) status += $" · last upload {last.ToLocalTime():HH:mm}";
        statusItem.Text = status;
        var tip = "PvP Bootcamp Companion: " + status;
        tray.Text = tip.Length > 127 ? tip[..127] : tip;
        linkItem.Visible = !settings.Linked;
        if (statusForm is { IsDisposed: false, Visible: true }) statusForm.ShowStatus(View());
        unlinkItem.Visible = settings.Linked;
        uploadItem.Enabled = settings.Linked && !settings.Paused;
        folderItem.Text = "WoW folder: " + (settings.WowFolder ?? "not found") + "…";
    }

    /// <summary>The status window: one at a time; a second click brings it to the front.</summary>
    private void ShowStatus()
    {
        if (linking is { IsDisposed: false }) { linking.Activate(); return; }
        if (statusForm is not { IsDisposed: false })
        {
            statusForm = new StatusForm(
                update: async () => await UpdateSafelyAsync(),
                link: Link,
                upload: async () => await UploadNowAsync(),
                chooseFolder: ChooseFolder,
                openPage: () => LinkForm.OpenUrl(settings.Server.TrimEnd('/') + "/account"));
            statusForm.FormClosed += (_, _) => statusForm = null;
        }
        statusForm.ShowStatus(View());
        statusForm.Show();
        statusForm.WindowState = FormWindowState.Normal;
        statusForm.Activate();
    }

    private StatusView View()
    {
        var folderOk = WowFolder.IsValid(settings.WowFolder);
        var addon = folderOk ? WowFolder.AddonFolder(settings.WowFolder!) : null;
        return new StatusView(settings.Linked, settings.LinkedAs, settings.WowFolder, folderOk, settings.LastUpload, settings.Paused,
            worker.Status, FocusInfo.Read(addon is null ? null : Path.Combine(addon, "Focus.lua")),
            typeof(TrayApp).Assembly.GetName().Version?.ToString(3) ?? "",
            updating ? null : available?.Version.ToString(3), updating,
            DateTimeOffset.Now - uploadNoteAt < TimeSpan.FromMinutes(5) ? uploadNote : null);
    }

    private void Link()
    {
        // One link window at a time (0.1.1, your test 2026-12-02: a double-click on the icon while linking opened a second
        // window, which said "The code ran out" ten minutes after the first one had linked the PC).
        if (linking is { IsDisposed: false })
        {
            linking.WindowState = FormWindowState.Normal;
            linking.Activate();
            return;
        }
        if (settings.Linked) return;
        using var form = new LinkForm(api);
        linking = form;
        DialogResult result;
        try { result = form.ShowDialog(); }
        finally { linking = null; }
        if (result == DialogResult.OK && form.Key is { } key)
        {
            settings.Key = key;
            settings.LinkedAs = Environment.MachineName;
            // Linked: the app starts with Windows from now on, so no battleground is missed (off again in the menu).
            if (!Autostart.IsOn())
            {
                Autostart.Set(true, Application.ExecutablePath);
                startItem.Checked = true;
            }
            settings.Save();
            Notify("Linked. From your next fight on, your fights go to pvpbootcamp.com by themselves. The app starts with Windows.");
            _ = StartAsync();
        }
        Refresh();
    }

    private void Unlink()
    {
        if (MessageBox.Show("Unlink this PC? The app stops uploading. To remove it from your account too, use Connected PCs on your account page (it opens next).",
                "PvP Bootcamp Companion", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
        settings.Key = null;
        settings.Save();
        LinkForm.OpenUrl(settings.Server.TrimEnd('/') + "/account#companion");
        Refresh();
    }

    private void ChooseFolder()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Choose your World of Warcraft \"_forever_\" folder (it holds Interface, Logs and WTF).",
            UseDescriptionForTitle = true,
            InitialDirectory = settings.WowFolder ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
        };
        while (dialog.ShowDialog() == DialogResult.OK)
        {
            if (WowFolder.IsValid(dialog.SelectedPath))
            {
                settings.WowFolder = dialog.SelectedPath;
                settings.Save();
                break;
            }
            MessageBox.Show("That folder doesn't look like WoW: Forever. Choose the \"_forever_\" folder inside your World of Warcraft folder.",
                "PvP Bootcamp Companion", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        Refresh();
    }

    private void Notify(string text, bool update = false)
    {
        balloonIsUpdate = update;
        tray.BalloonTipTitle = "PvP Bootcamp Companion";
        tray.BalloonTipText = text;
        tray.ShowBalloonTip(5000);
    }

    private void Quit()
    {
        timer.Stop();
        updateTimer.Stop();
        tray.Visible = false;
        api.Dispose();
        ExitThread();
    }

    private static Icon LoadIcon()
    {
        using var stream = typeof(TrayApp).Assembly.GetManifestResourceStream("PvPBootcampCompanion.app.ico");
        return stream is null ? SystemIcons.Application : new Icon(stream);
    }
}
