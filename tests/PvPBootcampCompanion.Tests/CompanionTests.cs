using System.IO.Compression;
using System.Text;

namespace PvPBootcampCompanion.Tests;

public class SavedVariablesTests
{
    private const string Saved = """

        PvPBootcampDB = {
        ["cards"] = true,
        ["trace"] = {
        "22:43:25 1.00 a line with \"quotes\" and a \\ backslash", -- [1]
        "second", -- [2]
        },
        ["levels"] = {
        ["ROGUE"] = 24,
        ["MAGE"] = 60,
        },
        ["kaizenBattles"] = {
        {
        ["ended"] = "2026-12-01T20:00:00Z",
        ["kind"] = "presses",
        ["count"] = 12,
        ["minutes"] = 6.5,
        ["value"] = 1.85,
        }, -- [1]
        {
        ["ended"] = "2026-12-01T21:00:00Z",
        ["kind"] = "presses",
        ["count"] = 3,
        ["minutes"] = 4,
        }, -- [2]
        },
        ["cardPos"] = {
        "RIGHT", -- [1]
        "RIGHT", -- [2]
        -1166.5, -- [3]
        1.0e-05, -- [4]
        },
        ["nothing"] = nil,
        }
        PvPBootcampOther = 0x1F

        """;

    [Fact]
    public void The_addons_battles_and_levels_are_read()
    {
        var (battles, levels) = SavedVariables.Read(Saved);
        Assert.Equal(2, battles.Count);
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 20, 0, 0, TimeSpan.Zero), battles[0].Ended);
        Assert.Equal(("presses", 12.0, 6.5), (battles[0].Kind, battles[0].Count, battles[0].Minutes));
        Assert.Equal(24, levels["ROGUE"]);
        Assert.Equal("MAGE:60,ROGUE:24", SavedVariables.LevelsText([levels]));
    }

    [Fact]
    public void Lua_data_values_are_read_as_written()
    {
        var top = LuaData.Parse(Saved);
        var db = Assert.IsType<Dictionary<object, object?>>(top["PvPBootcampDB"]);
        var trace = Assert.IsType<Dictionary<object, object?>>(db["trace"]);
        Assert.Equal("22:43:25 1.00 a line with \"quotes\" and a \\ backslash", trace[1.0]);
        var pos = Assert.IsType<Dictionary<object, object?>>(db["cardPos"]);
        Assert.Equal(-1166.5, pos[3.0]);
        Assert.Equal(1.0e-05, pos[4.0]);
        Assert.Null(db["nothing"]);
        Assert.Equal(31.0, top["PvPBootcampOther"]);
    }

    [Fact]
    public void A_file_without_the_addons_data_gives_nothing()
    {
        Assert.Empty(SavedVariables.Read("SomethingElse = { 1, 2 }").Battles);
        Assert.Empty(SavedVariables.Read("").Levels);
        Assert.Empty(SavedVariables.Read("PvPBootcampDB = { [\"kaizenBattles\"] = { { [\"kind\"] = \"presses\" } } }").Battles); // incomplete entry
    }

    [Fact]
    public void Levels_from_several_accounts_take_the_highest() =>
        Assert.Equal("ROGUE:60", SavedVariables.LevelsText([new() { ["ROGUE"] = 24 }, new() { ["ROGUE"] = 60 }]));
}

public class LogPartsTests
{
    private static MemoryStream Log(string text) => new(Encoding.UTF8.GetBytes(text));
    private static string Text(LogPart p) => Encoding.UTF8.GetString(p.Text);

    private const string Header = "12/1/2026 22:43:25.3151  COMBAT_LOG_VERSION,22,ADVANCED_LOG_ENABLED,1\n";

    [Fact]
    public void A_new_log_goes_up_whole_without_its_unfinished_last_line()
    {
        var log = Header + "line a\nline b\nline c is still being writ";
        var parts = LogParts.Read(Log(log), 0);
        var part = Assert.Single(parts);
        Assert.Equal(Header + "line a\nline b\n", Text(part));
        Assert.Equal(Encoding.UTF8.GetByteCount(Header + "line a\nline b\n"), part.End);
    }

    [Fact]
    public void The_rest_of_a_log_gets_the_header_in_front()
    {
        var log = Header + "line a\nline b\n";
        var offset = Encoding.UTF8.GetByteCount(Header + "line a\n");
        var part = Assert.Single(LogParts.Read(Log(log), offset));
        Assert.Equal(Header + "line b\n", Text(part));
        Assert.Equal(log.Length, part.End);
    }

    [Fact]
    public void Nothing_new_means_nothing_to_upload()
    {
        var log = Header + "line a\n";
        Assert.Empty(LogParts.Read(Log(log), log.Length));
    }

    [Fact]
    public void A_shorter_file_under_the_same_name_starts_over() =>
        Assert.Equal(Header + "x\n", Text(Assert.Single(LogParts.Read(Log(Header + "x\n"), 10_000))));

    [Fact]
    public void A_big_log_is_cut_at_whole_lines_and_every_piece_has_the_header()
    {
        var lines = string.Concat(Enumerable.Range(0, 200).Select(i => $"line {i:000}\n")); // 9 bytes a line
        var log = Header + lines;
        var parts = LogParts.Read(Log(log), 0, maxPartBytes: 300);
        Assert.True(parts.Count > 5);
        Assert.All(parts, p => Assert.EndsWith("\n", Text(p)));
        Assert.All(parts, p => Assert.StartsWith(Header, Text(p)));
        Assert.All(parts, p => Assert.True(p.Text.Length <= 300));
        // Together, without the repeated headers, the pieces are the log.
        Assert.Equal(log, Header + string.Concat(parts.Select(p => Text(p)[Header.Length..])));
        Assert.Equal(log.Length, parts[^1].End);
    }

    [Fact]
    public void A_piece_is_gzip()
    {
        var gz = LogParts.Gzip(Encoding.UTF8.GetBytes(Header));
        using var reader = new StreamReader(new GZipStream(new MemoryStream(gz), CompressionMode.Decompress));
        Assert.Equal(Header, reader.ReadToEnd());
    }
}

public class AddonFileTests
{
    [Fact]
    public void A_file_is_written_only_when_more_than_its_time_changed()
    {
        var dir = Directory.CreateTempSubdirectory("pbc-companion-");
        try
        {
            var path = Path.Combine(dir.FullName, "Focus.lua");
            Assert.True(Worker.WriteIfChanged(path, "PvPBootcampFocus = {\n  updated = \"2026-12-01 20:00\",\n  kind = \"presses\",\n}\n"));
            Assert.Contains("\r\n", File.ReadAllText(path)); // Windows line ends, like the addon's own files
            Assert.False(Worker.WriteIfChanged(path, "PvPBootcampFocus = {\n  updated = \"2026-12-01 21:00\",\n  kind = \"presses\",\n}\n"));
            Assert.True(Worker.WriteIfChanged(path, "PvPBootcampFocus = {\n  updated = \"2026-12-01 21:00\",\n  kind = \"saver\",\n}\n"));
            Assert.False(File.Exists(path + ".tmp"));
        }
        finally
        {
            dir.Delete(true);
        }
    }

    [Fact]
    public void A_folder_is_wow_forever_when_it_has_its_game_folders()
    {
        var dir = Directory.CreateTempSubdirectory("pbc-wow-");
        try
        {
            Assert.False(WowFolder.IsValid(dir.FullName));
            Directory.CreateDirectory(Path.Combine(dir.FullName, "Interface", "AddOns", "PvPBootcamp"));
            Assert.True(WowFolder.IsValid(dir.FullName));
            Assert.NotNull(WowFolder.AddonFolder(dir.FullName));
            Assert.False(WowFolder.IsValid(Path.Combine(dir.FullName, "missing")));
        }
        finally
        {
            dir.Delete(true);
        }
    }
}

public class UpdateCheckTests
{
    [Theory]
    [InlineData("v0.2.0", "0.2.0")]
    [InlineData("0.10.1", "0.10.1")]
    [InlineData("V1.0", "1.0.0")]
    [InlineData("latest", null)]
    [InlineData(null, null)]
    public void Release_tags_are_read_as_versions(string? tag, string? expected) =>
        Assert.Equal(expected, UpdateCheck.Parse(tag)?.ToString(3));

    [Fact]
    public async Task A_newer_release_is_found_and_the_same_one_is_not()
    {
        Assert.Equal("9.9.9", (await UpdateCheck.NewerAsync(new Fake("v9.9.9")))?.Version.ToString(3));
        Assert.Null(await UpdateCheck.NewerAsync(new Fake("v" + UpdateCheck.Current.ToString(3))));
        Assert.Null(await UpdateCheck.NewerAsync(new Fake(null))); // no release yet: GitHub answers 404
    }

    [Fact]
    public async Task The_release_brings_its_exe_size_and_SHA256()
    {
        const string assets = """
            ,"assets":[{"name":"notes.txt","size":3,"browser_download_url":"https://github.com/x/notes.txt"},
                       {"name":"PvPBootcampCompanion.exe","size":51779764,"digest":"sha256:ABDAA8",
                        "browser_download_url":"https://github.com/nedimm/pvpbootcamp-companion/releases/download/v9.9.9/PvPBootcampCompanion.exe"}]
            """;
        var release = await UpdateCheck.NewerAsync(new Fake("v9.9.9", assets));
        Assert.Equal("https://github.com/nedimm/pvpbootcamp-companion/releases/download/v9.9.9/PvPBootcampCompanion.exe", release!.ExeUrl);
        Assert.Equal(51779764, release.Size);
        Assert.Equal("abdaa8", release.Sha256);

        var bare = await UpdateCheck.NewerAsync(new Fake("v9.9.9")); // a release without the exe: only the download page
        Assert.Null(bare!.ExeUrl);
    }

    private sealed class Fake(string? tag, string more = "") : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(tag is null
                ? new HttpResponseMessage(System.Net.HttpStatusCode.NotFound)
                : new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent($$"""{"tag_name":"{{tag}}"{{more}}}""") });
    }
}
