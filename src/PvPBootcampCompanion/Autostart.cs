using Microsoft.Win32;

namespace PvPBootcampCompanion;

/// <summary>
/// Start with Windows through a shortcut in your Startup folder (0.1.3). Up to 0.1.2 the app used the Run key in the
/// registry, and a Windows 11 preview build (26300, 2026-12-04) skipped that entry at every sign-in without a word and
/// hid it in Task Manager, while a Startup-folder shortcut started fine (most likely the same cause as in
/// Settings.LoadAtStart: written from inside the Claude desktop app's package, the entry went to its private copy of the
/// registry). The old Run entry is moved to the shortcut by itself, and the shortcut always points at the version that
/// runs now.
/// </summary>
public static class Autostart
{
    public const string ShortcutName = "PvP Bootcamp Companion.lnk";

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string RunName = "PvPBootcampCompanion";

    /// <summary>Your Startup folder; tests point it somewhere else.</summary>
    public static string StartupFolder { get; set; } = Environment.GetFolderPath(Environment.SpecialFolder.Startup);

    /// <summary>Tests switch the registry part off, so they never touch the real Run key.</summary>
    public static bool UseRegistry { get; set; } = true;

    public static string ShortcutPath => Path.Combine(StartupFolder, ShortcutName);

    /// <summary>On when the shortcut is there, or the old Run entry from 0.1.2 and before.</summary>
    public static bool IsOn() => File.Exists(ShortcutPath) || HasRunEntry();

    /// <summary>On: write the shortcut to this exe and drop the old Run entry. Off: remove both.</summary>
    public static void Set(bool on, string exePath)
    {
        RemoveRunEntry();
        if (on) WriteShortcut(exePath);
        else if (File.Exists(ShortcutPath)) File.Delete(ShortcutPath);
    }

    /// <summary>At start: if starting with Windows is on (either way), make it the shortcut to this exe.</summary>
    public static void Refresh(string exePath)
    {
        if (!IsOn()) return;
        if (HasRunEntry() || ShortcutTarget() is not { } target || !string.Equals(target, exePath, StringComparison.OrdinalIgnoreCase))
        {
            Set(true, exePath);
            AppLog.Write("start with Windows: Startup-folder shortcut to " + exePath);
        }
    }

    /// <summary>Where the shortcut points, or null without one.</summary>
    public static string? ShortcutTarget()
    {
        if (!File.Exists(ShortcutPath)) return null;
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        dynamic link = shell.CreateShortcut(ShortcutPath);
        return (string)link.TargetPath;
    }

    private static void WriteShortcut(string exePath)
    {
        Directory.CreateDirectory(StartupFolder);
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        dynamic link = shell.CreateShortcut(ShortcutPath);
        link.TargetPath = exePath;
        link.WorkingDirectory = Path.GetDirectoryName(exePath);
        link.Description = "PvP Bootcamp Companion";
        link.Save();
    }

    private static bool HasRunEntry()
    {
        if (!UseRegistry) return false;
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(RunName) is string;
    }

    private static void RemoveRunEntry()
    {
        if (!UseRegistry) return;
        using (var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true))
            key?.DeleteValue(RunName, throwOnMissingValue: false);
        using (var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true))
            approved?.DeleteValue(RunName, throwOnMissingValue: false);
    }
}
