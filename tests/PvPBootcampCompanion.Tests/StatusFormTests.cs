namespace PvPBootcampCompanion.Tests;

public class StatusFormTests
{
    /// <summary>Focus.lua as the app writes it: the window reads the title, the goal, the last battle and the streak.</summary>
    [Fact]
    public void Reads_the_focus_from_Focus_lua()
    {
        var path = Path.Combine(Path.GetTempPath(), "pbc-focus-" + Guid.NewGuid().ToString("N") + ".lua");
        File.WriteAllText(path, "PvPBootcampFocus = {\n  version = 1,\n  title = \"Life-saver not used\",\n  baseline = 2,\n  goal = 1.98,\n  last = 0,\n  battles = 8,\n  streak = 1,\n}\n");
        try
        {
            var f = FocusInfo.Read(path)!;
            Assert.Equal("Life-saver not used", f.Title);
            Assert.Equal(1.98, f.Goal);
            Assert.Equal(0, f.Last);
            Assert.Equal(1, f.Streak);
        }
        finally { File.Delete(path); }
        Assert.Null(FocusInfo.Read(null));
    }

    /// <summary>The window fits its text, connected with a focus and not connected (0.1.2).</summary>
    [Theory]
    [InlineData(true, null)]
    [InlineData(false, null)]
    [InlineData(true, "0.1.5")]
    public void The_window_fits_its_text(bool linked, string? newVersion)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var form = new StatusForm(() => { }, () => { }, () => { }, () => { }, () => { });
                form.ShowStatus(new StatusView(linked, linked ? "REIHAX-LEGION" : null,
                    @"C:\Program Files (x86)\Battle.net\World of Warcraft\_forever_", true, linked ? DateTimeOffset.Now.AddMinutes(-20) : null,
                    false, "Linked", linked ? new FocusInfo("Life-saver not used", 1.98, 0, 1) : null, "0.1.2", newVersion));
                form.StartPosition = FormStartPosition.Manual;
                form.Location = new Point(-4000, -4000);
                form.ShowInTaskbar = false;
                form.Show();
                Application.DoEvents();
                var path = Environment.GetEnvironmentVariable("COMPANION_PREVIEW_PNG");
                if (!string.IsNullOrEmpty(path))
                {
                    using var bitmap = new Bitmap(form.Width, form.Height);
                    form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
                    bitmap.Save(path.Replace(".png", (linked ? "-linked" : "-not-linked") + (newVersion is null ? "" : "-update") + ".png"));
                }
                var layout = form.Controls.OfType<TableLayoutPanel>().Single();
                Assert.True(layout.Right <= form.ClientSize.Width && layout.Bottom <= form.ClientSize.Height, $"the content {layout.Bounds} is bigger than the window {form.ClientSize}");
                foreach (Control c in layout.Controls)
                {
                    var wanted = c.GetPreferredSize(new Size(c.MaximumSize.Width > 0 ? c.MaximumSize.Width : int.MaxValue, 0));
                    Assert.True(c.Width >= wanted.Width && c.Height >= wanted.Height, $"\"{c.Text}\" is cut off: {c.Size} for {wanted}");
                }
            }
            catch (Exception e) { failure = e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) throw failure;
    }
}
