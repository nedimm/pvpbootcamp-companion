using System.Net;
using System.Text;

namespace PvPBootcampCompanion.Tests;

/// <summary>"Upload now" (0.1.7): after the click the app says what happened: fights sent, nothing new, or why not.</summary>
[Collection("app folder")]
public class UploadNowTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Fights_sent_are_counted() =>
        Assert.Equal("Sent 3 fights just now.", Worker.Describe(new UploadCheck(2, 3, null, false), Now, Now));

    [Fact]
    public void One_fight_is_singular() =>
        Assert.Equal("Sent 1 fight just now.", Worker.Describe(new UploadCheck(1, 1, null, false), Now, Now));

    [Fact]
    public void A_part_without_fights_says_so() =>
        Assert.Equal("Sent the new part of your log just now: no fights in it.", Worker.Describe(new UploadCheck(1, 0, null, false), Now, Now));

    [Fact]
    public void Nothing_new_names_the_last_upload()
    {
        var last = Now.AddHours(-2);
        Assert.Equal($"Checked just now: no new fights since {last.ToLocalTime():HH:mm}.",
            Worker.Describe(new UploadCheck(0, 0, null, false), last, last.AddMinutes(5)));
        Assert.Equal("Checked just now: no fights in your log yet.", Worker.Describe(new UploadCheck(0, 0, null, false), null, Now));
    }

    [Fact]
    public void An_older_last_upload_gets_its_day() =>
        Assert.Contains("Mon 7 Dec", Worker.Describe(new UploadCheck(0, 0, null, false), new DateTimeOffset(2026, 12, 7, 12, 0, 0, TimeSpan.Zero), Now));

    [Fact]
    public void Problems_say_why_and_that_it_tries_again()
    {
        Assert.Equal("Couldn't reach pvpbootcamp.com just now. The Companion app tries again by itself in a minute.",
            Worker.Describe(new UploadCheck(0, 0, "Couldn't reach pvpbootcamp.com: No such host is known.", false), Now, Now));
        Assert.Equal("Couldn't upload just now (Too many uploads: trying again later). The Companion app tries again by itself in a minute.",
            Worker.Describe(new UploadCheck(0, 0, "Too many uploads: trying again later.", false), Now, Now));
        Assert.StartsWith("Sent 2 fights, then stopped (", Worker.Describe(new UploadCheck(1, 2, "pvpbootcamp.com answered 500.", false), Now, Now));
        Assert.StartsWith("No combat log yet", Worker.Describe(new UploadCheck(0, 0, null, true), Now, Now));
        Assert.StartsWith("Couldn't check", Worker.Describe(null, Now, Now));
    }

    [Fact]
    public async Task A_round_reports_what_it_sent_and_then_nothing_new()
    {
        var root = Directory.CreateTempSubdirectory("pbc-upload-");
        try
        {
            Settings.Folder = Path.Combine(root.FullName, "appdata");
            var wow = Path.Combine(root.FullName, "_forever_");
            var logs = Directory.CreateDirectory(Path.Combine(wow, "Logs")).FullName;
            var log = Path.Combine(logs, "WoWCombatLog-121026_170000.txt");
            File.WriteAllText(log, "12/10 17:00:00.000  COMBAT_LOG_VERSION,9\n12/10 17:00:01.000  SPELL_DAMAGE,a\n");
            File.SetLastWriteTimeUtc(log, DateTime.UtcNow.AddMinutes(-2));
            using var api = new ApiClient("https://example.test", new FakeServer());
            var settings = new Settings { WowFolder = wow, Key = "k1" };
            var worker = new Worker(settings, api);

            await worker.RunOnceAsync(CancellationToken.None, force: true);
            Assert.Equal(new UploadCheck(1, 2, null, false), worker.LastCheck);

            await worker.RunOnceAsync(CancellationToken.None, force: true);
            Assert.Equal(new UploadCheck(0, 0, null, false), worker.LastCheck);
            Assert.StartsWith("Checked just now: no new fights since", Worker.Describe(worker.LastCheck, settings.LastUpload, DateTimeOffset.Now));
        }
        finally
        {
            root.Delete(true);
        }
    }

    private sealed class FakeServer : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(request.RequestUri!.AbsolutePath == "/api/companion/logs" ? "{\"fights\":2}" : "{}", Encoding.UTF8, "application/json"),
            });
    }
}
