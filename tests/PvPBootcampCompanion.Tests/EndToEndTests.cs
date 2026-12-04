namespace PvPBootcampCompanion.Tests;

/// <summary>
/// Against a running PvP Bootcamp server (only when COMPANION_E2E_SERVER and COMPANION_E2E_KEY are set, with a key from a
/// real link): a test WoW folder with a combat log and the addon's saved file; one round uploads the log, sends the
/// addon's counts and writes Focus.lua and Synced.lua. COMPANION_E2E_LOG: the combat log to use.
/// </summary>
[Collection("app folder")]
public class EndToEndTests
{
    [Fact]
    public async Task One_round_uploads_and_writes_the_addon_files()
    {
        var server = Environment.GetEnvironmentVariable("COMPANION_E2E_SERVER");
        var key = Environment.GetEnvironmentVariable("COMPANION_E2E_KEY");
        var logFile = Environment.GetEnvironmentVariable("COMPANION_E2E_LOG");
        if (string.IsNullOrEmpty(server) || string.IsNullOrEmpty(key) || string.IsNullOrEmpty(logFile)) return;

        var root = Directory.CreateTempSubdirectory("pbc-e2e-");
        try
        {
            Settings.Folder = Path.Combine(root.FullName, "appdata");
            var wow = Path.Combine(root.FullName, "_forever_");
            var addon = Directory.CreateDirectory(Path.Combine(wow, "Interface", "AddOns", "PvPBootcamp")).FullName;
            var logs = Directory.CreateDirectory(Path.Combine(wow, "Logs")).FullName;
            var saved = Directory.CreateDirectory(Path.Combine(wow, "WTF", "Account", "TEST", "SavedVariables")).FullName;
            File.Copy(logFile, Path.Combine(logs, "WoWCombatLog-120226_100000.txt"));
            // A copy keeps the old file's date, and logs older than a week are skipped: this one is from today.
            File.SetLastWriteTimeUtc(Path.Combine(logs, "WoWCombatLog-120226_100000.txt"), DateTime.UtcNow.AddMinutes(-2));
            File.WriteAllText(Path.Combine(saved, "PvPBootcamp.lua"), """
                PvPBootcampDB = {
                ["levels"] = { ["ROGUE"] = 24, },
                ["kaizenBattles"] = {
                { ["ended"] = "2026-12-01T20:00:00Z", ["kind"] = "presses", ["count"] = 12, ["minutes"] = 6, },
                },
                }
                """);

            var settings = new Settings { Server = server, WowFolder = wow, Key = key };
            using var api = new ApiClient(server);
            var worker = new Worker(settings, api);
            Worker.Quiet = TimeSpan.Zero;

            Assert.True(await worker.RunOnceAsync(CancellationToken.None));
            Assert.Equal("ROGUE:24", worker.Levels);
            Assert.Contains("PvPBootcampFocus = {", File.ReadAllText(Path.Combine(addon, "Focus.lua")));
            Assert.Contains("PvPBootcampSynced = {", File.ReadAllText(Path.Combine(addon, "Synced.lua")));
            Assert.Equal(new FileInfo(Path.Combine(logs, "WoWCombatLog-120226_100000.txt")).Length, settings.Offsets["WoWCombatLog-120226_100000.txt"]);
            Assert.Equal(new DateTimeOffset(2026, 12, 1, 20, 0, 0, TimeSpan.Zero), settings.ResultsSentUntil);
            Assert.NotNull(settings.FocusTitle);
            Assert.NotNull(settings.LastUpload); // the log really went up

            // Nothing new: the next round sends nothing and writes nothing.
            Assert.False(await worker.RunOnceAsync(CancellationToken.None));
            Assert.False(worker.Unlinked);
        }
        finally
        {
            root.Delete(true);
        }
    }
}
