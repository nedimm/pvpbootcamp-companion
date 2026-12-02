using System.Diagnostics;

namespace PvPBootcampCompanion;

/// <summary>
/// Linking this PC to your PvP Bootcamp account, like signing in on a TV: the app shows a code, you confirm it on
/// pvpbootcamp.com/link while signed in, and the app gets its own key. No password ever goes through the app.
/// </summary>
public sealed class LinkForm : Form
{
    private readonly ApiClient api;
    // Every part sizes itself to its text (2026-12-02: fixed pixel heights cut the code off on a scaled screen).
    private readonly Label codeLabel = new() { AutoSize = true, Anchor = AnchorStyles.None, Font = new Font("Segoe UI", 26, FontStyle.Bold), Margin = new Padding(0, 4, 0, 8) };
    private readonly Label info = new() { AutoSize = true, Anchor = AnchorStyles.None, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 10), Margin = new Padding(0, 0, 0, 12) };
    private readonly Button openButton = new() { Text = "Open pvpbootcamp.com/link", AutoSize = true, Anchor = AnchorStyles.None, Padding = new Padding(12, 4, 12, 4), Font = new Font("Segoe UI", 10) };
    private readonly Button againButton = new() { Text = "Start again", AutoSize = true, Anchor = AnchorStyles.None, Padding = new Padding(12, 4, 12, 4), Font = new Font("Segoe UI", 10), Visible = false };
    private readonly System.Windows.Forms.Timer poll = new();
    private LinkStart? start;
    private DateTime expires;
    private bool polling;
    private bool previewing;

    /// <summary>The key, once you confirmed the code.</summary>
    public string? Key { get; private set; }

    public LinkForm(ApiClient api)
    {
        this.api = api;
        Text = "Link PvP Bootcamp Companion";
        Icon = TrayApp.AppIcon;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Padding = new Padding(20);
        var title = new Label { Text = "Your code for pvpbootcamp.com/link:", AutoSize = true, Anchor = AnchorStyles.None, Font = new Font("Segoe UI", 11) };
        info.MaximumSize = new Size(LogicalToDeviceUnits(380), 0); // wraps at about 380 px, scaled for the screen
        var layout = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Dock = DockStyle.Fill };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        foreach (var c in new Control[] { title, codeLabel, info, openButton, againButton })
        {
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(c);
        }
        Controls.Add(layout);
        openButton.Click += (_, _) => { if (start is not null) OpenUrl(start.VerifyUrl); };
        againButton.Click += async (_, _) => await BeginAsync();
        poll.Tick += async (_, _) => await PollAsync();
        Shown += async (_, _) => { if (!previewing) await BeginAsync(); };
        FormClosed += (_, _) => poll.Stop();
    }

    private async Task BeginAsync()
    {
        againButton.Visible = false;
        openButton.Enabled = false;
        codeLabel.Text = "…";
        info.Text = "Asking pvpbootcamp.com for a code.";
        try
        {
            start = await api.StartLinkAsync(Environment.MachineName, CancellationToken.None);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            info.Text = "Couldn't reach pvpbootcamp.com. Check your internet connection, then start again.";
            againButton.Visible = true;
            return;
        }
        expires = DateTime.UtcNow.AddSeconds(start.ExpiresIn);
        codeLabel.Text = start.UserCode;
        info.Text = "Sign in on pvpbootcamp.com and enter this code there (the button opens the page with the code filled in). " +
                    "This window closes by itself once you confirmed it.";
        openButton.Enabled = true;
        poll.Interval = Math.Max(2, start.Interval) * 1000;
        poll.Start();
        OpenUrl(start.VerifyUrl);
    }

    private async Task PollAsync()
    {
        if (start is null || polling) return;
        polling = true;
        try
        {
            if (DateTime.UtcNow > expires) { Expired(); return; }
            var (state, key) = await api.PollLinkAsync(start.DeviceCode, CancellationToken.None);
            switch (state)
            {
                case LinkState.Linked:
                    poll.Stop();
                    Key = key;
                    DialogResult = DialogResult.OK;
                    Close();
                    break;
                case LinkState.Expired:
                case LinkState.Unknown:
                    Expired();
                    break;
            }
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            // keep trying while the code is valid
        }
        finally
        {
            polling = false;
        }
    }

    private void Expired()
    {
        poll.Stop();
        codeLabel.Text = "—";
        info.Text = "The code ran out (it works for 10 minutes). Start again for a new one.";
        openButton.Enabled = false;
        againButton.Visible = true;
    }

    /// <summary>For a look at the window in a test: the texts it shows while waiting, without asking the server.</summary>
    internal void ShowForPreview(string code)
    {
        previewing = true;
        codeLabel.Text = code;
        info.Text = "Sign in on pvpbootcamp.com and enter this code there (the button opens the page with the code filled in). " +
                    "This window closes by itself once you confirmed it.";
    }

    public static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { AppLog.Write("couldn't open the browser: " + e.Message); }
    }
}
