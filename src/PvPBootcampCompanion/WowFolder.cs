using Microsoft.Win32;

namespace PvPBootcampCompanion;

/// <summary>Where World of Warcraft: Forever is installed (the _forever_ folder) and the files the app uses in it.</summary>
public static class WowFolder
{
    public const string Flavor = "_forever_";

    /// <summary>The usual places, then Blizzard's registry entry; null if none looks like WoW: Forever.</summary>
    public static string? Find()
    {
        foreach (var candidate in Candidates())
            if (IsValid(candidate)) return candidate;
        return null;
    }

    public static IEnumerable<string> Candidates()
    {
        foreach (var key in new[] { @"SOFTWARE\WOW6432Node\Blizzard Entertainment\World of Warcraft", @"SOFTWARE\Blizzard Entertainment\World of Warcraft" })
        {
            string? install = null;
            try { install = Registry.LocalMachine.OpenSubKey(key)?.GetValue("InstallPath") as string; }
            catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
            if (!string.IsNullOrWhiteSpace(install))
            {
                // InstallPath points at one flavor's folder (_retail_, _classic_ ...); Forever sits next to it.
                var trimmed = install.TrimEnd('\\', '/');
                var root = Path.GetFileName(trimmed).StartsWith('_') ? Path.GetDirectoryName(trimmed) : trimmed;
                if (root is not null) yield return Path.Combine(root, Flavor);
            }
        }
        var programs = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        }.Where(p => !string.IsNullOrEmpty(p)).Distinct();
        foreach (var p in programs)
        {
            yield return Path.Combine(p, "World of Warcraft", Flavor);
            yield return Path.Combine(p, "Battle.net", "World of Warcraft", Flavor);
        }
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed))
        {
            yield return Path.Combine(drive.RootDirectory.FullName, "World of Warcraft", Flavor);
            yield return Path.Combine(drive.RootDirectory.FullName, "Games", "World of Warcraft", Flavor);
            yield return Path.Combine(drive.RootDirectory.FullName, "Program Files (x86)", "World of Warcraft", Flavor);
        }
    }

    /// <summary>A folder WoW: Forever runs from: it has its Interface, WTF or Logs folder.</summary>
    public static bool IsValid(string? folder) =>
        !string.IsNullOrEmpty(folder) && Directory.Exists(folder)
        && (Directory.Exists(Path.Combine(folder, "Interface")) || Directory.Exists(Path.Combine(folder, "WTF")) || Directory.Exists(Path.Combine(folder, "Logs")));

    public static string Logs(string wow) => Path.Combine(wow, "Logs");

    /// <summary>The PvP Bootcamp addon's own folder (Focus.lua and Synced.lua go here), or null if the addon isn't installed.</summary>
    public static string? AddonFolder(string wow)
    {
        var folder = Path.Combine(wow, "Interface", "AddOns", "PvPBootcamp");
        return Directory.Exists(folder) ? folder : null;
    }

    /// <summary>The addon's saved file in every WoW account on this PC.</summary>
    public static IEnumerable<string> SavedVariables(string wow)
    {
        var accounts = Path.Combine(wow, "WTF", "Account");
        if (!Directory.Exists(accounts)) yield break;
        foreach (var account in Directory.EnumerateDirectories(accounts))
        {
            var file = Path.Combine(account, "SavedVariables", "PvPBootcamp.lua");
            if (File.Exists(file)) yield return file;
        }
    }
}
