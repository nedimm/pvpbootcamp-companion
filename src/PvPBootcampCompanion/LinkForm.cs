using System.Diagnostics;

namespace PvPBootcampCompanion;

/// <summary>
/// Linking this PC to your PvP Bootcamp account, like signing in on a TV: the app shows a code, you confirm it on
/// pvpbootcamp.com/link while signed in, and the app gets its own key. No password ever goes through the app.
/// </summary>
public sealed class LinkForm : Form
{
    private readonly ApiClient api;
    private readonly Label codeLabel = new() { AutoSize = false, Height = 64, Dock = DockStyle.Top, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 28, FontStyle.Bold) };
    private readonly Label info = new() { AutoSize = false, Height = 70, Dock = DockStyle.Top, TextAlign = ContentAlignment.MiddleCenter };
    private readonly Button openButton = new() { Text = "Open pvpbootcamp.com/link", Height = 36, Dock = DockStyle.Top };
    private readonly Button againButton = new() { Text = "Start again", Height = 32, Dock = DockStyle.Top, Visible = false };
    private readonly System.Windows.Forms.Timer poll = new();
    private LinkStart? start;
    private DateTime expires;
    private bool polling;

    /// <summary>The key, once you confirmed the code.</summary>
    public string? Key { get; private set; }

    public LinkForm(ApiClient api)
    {
        this.api = api;
        Text = "Link PvP Bootcamp Companion";
        Icon = TrayApp.AppIcon;
        ClientSize = new Size(420, 250);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Padding = new Padding(16);
        var title = new Label
        {
            Text = "Your code for pvpbootcamp.com/link:", AutoSize = false, Height = 28, Dock = DockStyle.Top,
            TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 11),
        };
        Controls.Add(againButton);
        Controls.Add(openButton);
        Controls.Add(info);
        Controls.Add(codeLabel);
        Controls.Add(title);
        openButton.Click += (_, _) => { if (start is not null) OpenUrl(start.VerifyUrl); };
        againButton.Click += async (_, _) => await BeginAsync();
        poll.Tick += async (_, _) => await PollAsync();
        Shown += async (_, _) => await BeginAsync();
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

    public static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { AppLog.Write("couldn't open the browser: " + e.Message); }
    }
}
