using System.Net;
using System.Security.Cryptography;

namespace PvPBootcampCompanion.Tests;

/// <summary>
/// The one-click update (0.1.4): the new exe is downloaded and checked next to the running one, then copies itself over
/// it once the old one has quit; a damaged, wrong or foreign download never gets that far. The "new version" served is
/// the app's own dll: a Windows program whose file version is the version these tests are built as.
/// </summary>
[Collection("app folder")]
public class UpdaterTests : IDisposable
{
    private const string Url = "https://github.com/nedimm/pvpbootcamp-companion/releases/download/v0.1.4/PvPBootcampCompanion.exe";
    private readonly DirectoryInfo dir = Directory.CreateTempSubdirectory("pbc-update-");
    private readonly byte[] fresh = File.ReadAllBytes(typeof(Updater).Assembly.Location);
    private string Exe => Path.Combine(dir.FullName, UpdateCheck.ExeName);
    private string New => Exe + Updater.NewSuffix;

    public UpdaterTests() => File.WriteAllText(Exe, "the old version");

    public void Dispose()
    {
        for (var i = 0; i < 20; i++)
        {
            try { dir.Delete(recursive: true); return; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(250); }
        }
    }

    private Release Good() => new(UpdateCheck.Current, Url, fresh.Length, Convert.ToHexStringLower(SHA256.HashData(fresh)));

    private string[] Files() => dir.GetFiles().Select(f => f.Name).Order().ToArray();

    [Fact]
    public async Task The_new_version_is_downloaded_next_to_the_running_one_and_takes_its_place_when_it_has_quit()
    {
        Assert.Null(await Updater.DownloadAsync(Good(), Exe, new Serve(fresh)));
        Assert.Equal("the old version", File.ReadAllText(Exe)); // nothing that runs is touched
        Assert.Equal(fresh, File.ReadAllBytes(New));

        Assert.Equal(Exe, Updater.Finish(New));
        Assert.Equal(fresh, File.ReadAllBytes(Exe));
        Assert.Equal(UpdateCheck.Current, Updater.VersionOf(Exe));

        Updater.CleanUp(Exe);
        for (var i = 0; i < 20 && File.Exists(New); i++) await Task.Delay(100);
        Assert.Equal([UpdateCheck.ExeName], Files());
    }

    [Fact]
    public async Task The_new_version_waits_while_Windows_still_holds_the_old_exe()
    {
        File.WriteAllBytes(New, fresh);
        var held = new FileStream(Exe, FileMode.Open, FileAccess.Read, FileShare.Read); // like an exe that is still closing
        var release = Task.Delay(700).ContinueWith(_ => held.Dispose());

        Assert.Equal(Exe, Updater.Finish(New, TimeSpan.FromSeconds(10)));
        await release;
        Assert.Equal(fresh, File.ReadAllBytes(Exe));
    }

    [Fact]
    public void When_the_old_exe_never_frees_up_the_old_version_starts_again()
    {
        File.WriteAllBytes(New, fresh);
        using var held = new FileStream(Exe, FileMode.Open, FileAccess.Read, FileShare.Read);

        Assert.Equal(Exe, Updater.Finish(New, TimeSpan.FromMilliseconds(600)));
        held.Dispose();
        Assert.Equal("the old version", File.ReadAllText(Exe));
    }

    public static TheoryData<string, string> Bad => new()
    {
        { "sha", "the download was damaged" },
        { "size", "the download was incomplete" },
        { "version", "the download isn't version 9.9.9" },
        { "text", "the download isn't a Windows program" },
        { "url", "the release has no Companion app file" },
        { "404", "the download answered 404" },
    };

    [Theory]
    [MemberData(nameof(Bad))]
    public async Task A_bad_download_is_thrown_away(string what, string reason)
    {
        var release = Good();
        byte[] body = fresh;
        switch (what)
        {
            case "sha": release = release with { Sha256 = new string('0', 64) }; break;
            case "size": release = release with { Size = fresh.Length + 1 }; break;
            case "version": release = release with { Version = new Version(9, 9, 9) }; break;
            case "text":
                body = "<html>not a program</html>"u8.ToArray();
                release = release with { Size = body.Length, Sha256 = Convert.ToHexStringLower(SHA256.HashData(body)) };
                break;
            case "url": release = release with { ExeUrl = "https://example.com/PvPBootcampCompanion.exe" }; break;
        }

        Assert.Equal(reason, await Updater.DownloadAsync(release, Exe, new Serve(body, what == "404" ? HttpStatusCode.NotFound : HttpStatusCode.OK)));
        Assert.Equal("the old version", File.ReadAllText(Exe));
        Assert.Equal([UpdateCheck.ExeName], Files());
    }

    private sealed class Serve(byte[] body, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new ByteArrayContent(body) });
    }
}
