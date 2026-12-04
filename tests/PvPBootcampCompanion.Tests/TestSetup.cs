using System.Runtime.CompilerServices;

namespace PvPBootcampCompanion.Tests;

/// <summary>
/// Tests never touch your real settings or log: before any test runs, the app's folder is a temp folder. The classes
/// that change it (or the Startup folder) run one after another in the "app folder" collection.
/// </summary>
internal static class TestSetup
{
    [ModuleInitializer]
    internal static void UseATempAppFolder()
    {
        Settings.Folder = Directory.CreateTempSubdirectory("pbc-tests-").FullName;
        Autostart.UseRegistry = false;
        Autostart.StartupFolder = Path.Combine(Settings.Folder, "Startup");
    }
}

[CollectionDefinition("app folder", DisableParallelization = true)]
public sealed class AppFolderCollection;
