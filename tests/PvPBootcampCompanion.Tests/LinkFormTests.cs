namespace PvPBootcampCompanion.Tests;

public class LinkFormTests
{
    /// <summary>The link window fits its text: the whole code and the whole explanation show (2026-12-02: they were cut off).</summary>
    [Fact]
    public void The_window_fits_the_code_and_the_text()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var api = new ApiClient("http://localhost:1");
                using var form = new LinkForm(api);
                form.ShowForPreview("XQU2-HQ8D");
                form.StartPosition = FormStartPosition.Manual;
                form.Location = new Point(-4000, -4000); // off the screen
                form.ShowInTaskbar = false;
                form.Show();
                Application.DoEvents();
                var path = Environment.GetEnvironmentVariable("COMPANION_PREVIEW_PNG");
                if (!string.IsNullOrEmpty(path))
                {
                    using var bitmap = new Bitmap(form.Width, form.Height);
                    form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
                    bitmap.Save(path);
                }
                var layout = form.Controls.OfType<TableLayoutPanel>().Single();
                Assert.True(layout.Right <= form.ClientSize.Width && layout.Bottom <= form.ClientSize.Height, $"the content {layout.Bounds} is bigger than the window {form.ClientSize}");
                foreach (Control c in layout.Controls)
                {
                    if (!c.Visible && c is Button) continue;
                    var wanted = c.GetPreferredSize(new Size(c.MaximumSize.Width > 0 ? c.MaximumSize.Width : int.MaxValue, 0));
                    Assert.True(c.Width >= wanted.Width && c.Height >= wanted.Height, $"\"{c.Text}\" is cut off: {c.Size} for {wanted}");
                    Assert.True(c.Right <= layout.Width && c.Bottom <= layout.Height, $"\"{c.Text}\" is outside the window");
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
