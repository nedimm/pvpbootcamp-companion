using System.Globalization;
using System.Text.RegularExpressions;

namespace PvPBootcampCompanion;

/// <summary>Your focus as Focus.lua holds it: the mistake, your goal, your last battle and your streak.</summary>
public sealed record FocusInfo(string Title, double? Goal, double? Last, int? Streak)
{
    /// <summary>Reads the addon's Focus.lua (written by this app); null when there's no focus in it yet.</summary>
    public static FocusInfo? Read(string? path)
    {
        if (path is null || !File.Exists(path)) return null;
        string text;
        try { text = File.ReadAllText(path); }
        catch (IOException) { return null; }
        string? Str(string key) => Regex.Match(text, $@"\b{key}\s*=\s*""((?:[^""\\]|\\.)*)""") is { Success: true } m ? m.Groups[1].Value : null;
        double? Num(string key) => Regex.Match(text, $@"\b{key}\s*=\s*(-?\d+(?:\.\d+)?)") is { Success: true } m
            && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
        return Str("title") is { Length: > 0 } title ? new FocusInfo(title, Num("goal"), Num("last"), (int?)Num("streak")) : null;
    }
}

/// <summary>What the status window shows, taken from the app when it opens.</summary>
public sealed record StatusView(bool Linked, string? PcName, string? WowFolder, bool FolderFound, DateTimeOffset? LastUpload,
    bool Paused, string Status, FocusInfo? Focus, string Version, string? NewVersion = null, bool Updating = false,
    string? UploadNote = null);

/// <summary>
/// The app's own window (0.1.2, your test 2026-12-02: a click on the icon opened a web page instead of the app):
/// connected or not, the WoW folder, the last upload, your focus, and the buttons for what you'd do next.
/// </summary>
public sealed class StatusForm : Form
{
    private static readonly Color Green = Color.FromArgb(22, 163, 74), Grey = Color.FromArgb(100, 110, 125);
    private readonly TableLayoutPanel layout = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Dock = DockStyle.Fill };
    private readonly Action update, link, upload, chooseFolder, openPage;
    private StatusView? shown;

    public StatusForm(Action update, Action link, Action upload, Action chooseFolder, Action openPage)
    {
        (this.update, this.link, this.upload, this.chooseFolder, this.openPage) = (update, link, upload, chooseFolder, openPage);
        Text = "PvP Bootcamp Companion";
        Icon = TrayApp.AppIcon;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Padding = new Padding(20);
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        Controls.Add(layout);
    }

    /// <summary>Shows this snapshot (again, when the app's state changes while the window is open).</summary>
    public void ShowStatus(StatusView v)
    {
        if (v == shown) return; // the app refreshes every few seconds: redraw only when something changed
        shown = v;
        layout.SuspendLayout();
        layout.Controls.Clear();
        layout.RowStyles.Clear();
        Add(Line("PvP Bootcamp Companion " + v.Version, 9, Grey));
        if (v.Updating) Add(Line("Updating: the Companion app restarts in a moment.", 10, Green, bold: true, top: 4));
        else if (v.NewVersion is { } nv)
        {
            Add(Line("Version " + nv + " is out", 10, Green, bold: true, top: 4));
            Add(Button("Update to " + nv, update, top: 4));
        }
        if (v.Linked)
        {
            Add(Line("● Connected" + (v.PcName is { Length: > 0 } pc ? " as " + pc : ""), 14, Green, bold: true, top: 6));
            Add(Line(v.Paused ? "Uploads are paused (right-click the icon to go on)." :
                "Every battleground, duel and world PvP fight goes to pvpbootcamp.com by itself, and your focus comes back into the addon.", 10, top: 2));
        }
        else
        {
            Add(Line("Not connected yet", 14, bold: true, top: 6));
            Add(Line("Link this PC to your pvpbootcamp.com account: the app shows a code, you confirm it on the site, done.", 10, top: 2));
        }
        Add(Line(v.FolderFound ? "WoW: Forever: " + v.WowFolder : "Your WoW: Forever folder isn't chosen yet.", 9, Grey, top: 10));
        if (v.Linked)
            Add(Line(v.LastUpload is { } last ? "Last upload: " + When(last) : "No fights uploaded yet: play a battleground, a duel or a world PvP fight.", 9, Grey));
        if (v.Focus is { } f)
        {
            Add(Line("Your focus: " + f.Title, 12, bold: true, top: 14));
            if (f.Last is { } lastBattle && f.Goal is { } goal)
                Add(Line("Last battle " + Fmt(lastBattle) + ", goal " + Fmt(goal) + (lastBattle <= goal ? ": goal beaten" : "") +
                    (f.Streak is > 0 ? " · streak " + f.Streak : ""), 10, lastBattle <= goal ? Green : null));
            Add(Line("It waits for you in the addon at the next gates (/reload).", 9, Grey));
        }
        var buttons = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0, 16, 0, 0), WrapContents = false };
        if (!v.FolderFound) buttons.Controls.Add(Button("Choose your WoW folder", chooseFolder));
        if (!v.Linked) buttons.Controls.Add(Button("Link this PC", () => { Close(); link(); }));
        else
        {
            buttons.Controls.Add(Button("Upload now", upload));
            buttons.Controls.Add(Button("Open my page", openPage));
        }
        Add(buttons);
        // The answer to "Upload now" (0.1.7), right under the button.
        if (v.Linked && v.UploadNote is { } note)
            Add(Line(note, 10, note.StartsWith("Sent", StringComparison.Ordinal) ? Green : null, bold: note.StartsWith("Sent", StringComparison.Ordinal), top: 8));
        layout.ResumeLayout();
    }

    private void Add(Control c)
    {
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(c);
    }

    private Label Line(string text, float size, Color? color = null, bool bold = false, int top = 0) => new()
    {
        Text = text,
        AutoSize = true,
        Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
        ForeColor = color ?? SystemColors.ControlText,
        MaximumSize = new Size(LogicalToDeviceUnits(420), 0), // wraps at about 420 px, scaled for the screen
        Margin = new Padding(0, top, 0, 2),
    };

    private static Button Button(string text, Action click, int top = 0)
    {
        var b = new Button { Text = text, AutoSize = true, Padding = new Padding(12, 4, 12, 4), Font = new Font("Segoe UI", 10), Margin = new Padding(0, top, 8, 0) };
        b.Click += (_, _) => click();
        return b;
    }

    private static string Fmt(double v) => v.ToString(v % 1 == 0 ? "0" : "0.##", CultureInfo.InvariantCulture);

    private static string When(DateTimeOffset at)
    {
        var local = at.ToLocalTime();
        return local.Date == DateTime.Today ? "today " + local.ToString("HH:mm", CultureInfo.InvariantCulture)
            : local.Date == DateTime.Today.AddDays(-1) ? "yesterday " + local.ToString("HH:mm", CultureInfo.InvariantCulture)
            : local.ToString("d MMM, HH:mm", CultureInfo.InvariantCulture);
    }
}
