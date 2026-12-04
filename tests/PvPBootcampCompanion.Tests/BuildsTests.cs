using System.Net;
using System.Text;
using System.Text.Json;

namespace PvPBootcampCompanion.Tests;

/// <summary>Your characters' newest builds go to pvpbootcamp.com for the arena, once per change.</summary>
[Collection("app folder")]
public class BuildsTests
{
    private const string Saved = """
        PvPBootcampDB = {
        ["builds"] = {
        ["Player-5826-0A1B2C3D"] = {
        {
        ["class"] = "ROGUE", ["level"] = 24, ["date"] = "2026-12-03 10:00:00",
        ["trees"] = { { ["name"] = "tree 1111", ["points"] = 3, ["talents"] = { "Malice 3", }, }, },
        }, -- [1]
        {
        ["class"] = "ROGUE", ["level"] = 25, ["race"] = "Skyborne", ["name"] = "Antrax", ["date"] = "2026-12-04 10:15:22", ["saved"] = "2026-12-04 15:15:00",
        ["gear"] = { { ["slot"] = 1, ["id"] = 4368, }, },
        ["trees"] = { { ["name"] = "tree 1111", ["points"] = 4, ["talents"] = { "Premeditation 1", "Improved Ambush 3", }, }, },
        ["bars"] = {
        { ["bar"] = "main", ["slots"] = { { ["key"] = "1", ["spell"] = "Sinister Strike", }, { ["key"] = "2", ["spell"] = "", }, { ["spell"] = "Rupture", }, }, },
        { ["bar"] = "stealth", ["slots"] = { { ["key"] = "ß", ["spell"] = "Ambush", }, }, },
        },
        ["moves"] = { ["MOVEFORWARD"] = { "E", "UP", }, ["STRAFELEFT"] = { "S", }, ["JUMP"] = { }, },
        }, -- [2]
        },
        ["Creature-0-1"] = { { ["class"] = "ROGUE", ["date"] = "2026-12-04 10:00:00", }, },
        },
        }
        """;

    [Fact]
    public void The_newest_build_per_character_is_read_without_gear()
    {
        var b = Assert.Single(SavedVariables.Builds(Saved));
        Assert.Equal(("Player-5826-0A1B2C3D", "ROGUE", 25, "Skyborne", "Antrax", "2026-12-04 10:15:22"), (b.Guid, b.Class, b.Level, b.Race, b.Name, b.From));
        Assert.Equal(["Premeditation 1", "Improved Ambush 3"], b.Talents);
        Assert.Equal("2026-12-04 15:15:00", b.Saved);
        Assert.Equal(["main", "stealth"], b.Bars.Select(x => x.Bar));
        Assert.Equal([new AddonSlot("Sinister Strike", "1"), new AddonSlot(null, "2"), new AddonSlot("Rupture", null)], b.Bars[0].Slots);
        Assert.Equal("ß", b.Bars[1].Slots[0].Key);
        Assert.Equal(["E", "UP"], b.Moves!["MOVEFORWARD"]);
        Assert.Empty(b.Moves["JUMP"]); // unbound
        Assert.Empty(SavedVariables.Builds("PvPBootcampDB = { [\"levels\"] = { } }"));
    }

    [Fact]
    public void An_empty_build_saved_at_logout_does_not_hide_the_real_one()
    {
        // Addons before 0.8.5's fix saved one more build at logout with no talents and no bars.
        const string Logout = """
            {
            ["class"] = "ROGUE", ["level"] = 25, ["date"] = "2026-12-04 15:53:00", ["saved"] = "2026-12-04 15:53:00", ["reason"] = "logout",
            ["trees"] = { }, ["bars"] = { },
            }, -- [3]
            """;
        var withLogout = Saved.Replace("}, -- [2]", "}, -- [2]\n" + Logout);
        Assert.Contains("logout", withLogout);
        var b = Assert.Single(SavedVariables.Builds(withLogout));
        Assert.Equal(["Premeditation 1", "Improved Ambush 3"], b.Talents);
        Assert.Equal(["main", "stealth"], b.Bars.Select(x => x.Bar));
        Assert.Equal(["E", "UP"], b.Moves!["MOVEFORWARD"]);
        Assert.Equal(("Antrax", 25, "2026-12-04 15:15:00"), (b.Name, b.Level, b.Saved));
    }

    [Fact]
    public void The_same_character_in_two_files_keeps_its_newest_build()
    {
        var old = new AddonBuild("Player-1-0A1B2C", "ROGUE", 20, null, null, "2026-12-01 10:00:00", [], []);
        var merged = SavedVariables.Newest([[old], [old with { Level = 30, From = "2026-12-02 10:00:00" }]]);
        Assert.Equal(30, Assert.Single(merged).Level);
    }

    [Fact]
    public async Task Builds_go_once_and_again_only_when_they_changed()
    {
        var root = Directory.CreateTempSubdirectory("pbc-builds-");
        try
        {
            Settings.Folder = Path.Combine(root.FullName, "appdata");
            var wow = Path.Combine(root.FullName, "_forever_");
            var saved = Directory.CreateDirectory(Path.Combine(wow, "WTF", "Account", "TEST", "SavedVariables")).FullName;
            var file = Path.Combine(saved, "PvPBootcamp.lua");
            File.WriteAllText(file, Saved);
            var server = new FakeServer();
            using var api = new ApiClient("https://example.test", server);
            var settings = new Settings { WowFolder = wow, Key = "k1" };
            var worker = new Worker(settings, api);

            await worker.RunOnceAsync(CancellationToken.None);
            var sent = Assert.Single(server.Builds);
            using (var doc = JsonDocument.Parse(sent))
            {
                var b = Assert.Single(doc.RootElement.EnumerateArray().ToList());
                Assert.Equal("Antrax", b.GetProperty("name").GetString());
                Assert.Equal("Sinister Strike", b.GetProperty("bars")[0].GetProperty("slots")[0].GetProperty("spell").GetString());
                Assert.False(b.TryGetProperty("gear", out _));
                Assert.Equal("S", b.GetProperty("moves").GetProperty("STRAFELEFT")[0].GetString());
            }
            await worker.RunOnceAsync(CancellationToken.None);
            Assert.Single(server.Builds); // nothing changed

            File.WriteAllText(file, Saved.Replace("\"Sinister Strike\"", "\"Backstab\""));
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddSeconds(5));
            await worker.RunOnceAsync(CancellationToken.None);
            Assert.Equal(2, server.Builds.Count);
        }
        finally
        {
            root.Delete(true);
        }
    }

    private sealed class FakeServer : HttpMessageHandler
    {
        public List<string> Builds { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.RequestUri!.AbsolutePath == "/api/companion/builds")
            {
                Assert.Equal("Bearer k1", request.Headers.Authorization?.ToString());
                Builds.Add(await request.Content!.ReadAsStringAsync(ct));
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"saved\":1}", Encoding.UTF8, "application/json") };
            }
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
        }
    }
}
