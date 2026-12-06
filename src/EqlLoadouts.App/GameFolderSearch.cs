using System.Diagnostics;
using System.IO;
using EqlLoadouts.Core.Loadouts;
using Microsoft.Win32;

namespace EqlLoadouts.App;

/// <summary>Finds the EverQuest Legends folder on this computer.</summary>
internal static class GameFolderSearch
{
    // The Daybreak launcher registers the game under this uninstall key.
    private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\DGC-EverQuest Legends";
    private const string Uninstall32Key = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\DGC-EverQuest Legends";

    /// <summary>The game folder from a running client, the launcher's uninstall entry, or the usual install path. Null when none is found.</summary>
    public static string? Find()
        => GameFolderLocator.FirstGameFolder(Candidates());

    private static IEnumerable<string?> Candidates()
    {
        yield return RunningClientFolder();
        foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            foreach (var name in new[] { UninstallKey, Uninstall32Key })
            {
                foreach (var folder in UninstallFolders(root, name))
                {
                    yield return folder;
                }
            }
        }

        var publicFolder = Environment.GetEnvironmentVariable("PUBLIC");
        if (!string.IsNullOrWhiteSpace(publicFolder))
        {
            yield return Path.Combine(publicFolder, "Daybreak Game Company", "Installed Games", "EverQuest Legends");
        }

        yield return LoadoutDiscovery.DefaultGameDirectory;
    }

    private static IEnumerable<string?> UninstallFolders(RegistryKey root, string name)
    {
        var folders = new List<string?>();
        try
        {
            using var key = root.OpenSubKey(name);
            if (key is null)
            {
                return folders;
            }

            folders.Add(key.GetValue("InstallLocation") as string);
            folders.Add(GameFolderLocator.FolderOfFile(key.GetValue("UninstallString") as string));
            folders.Add(GameFolderLocator.FolderOfFile(key.GetValue("DisplayIcon") as string));
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or IOException or UnauthorizedAccessException)
        {
        }

        return folders;
    }

    private static string? RunningClientFolder()
    {
        var processes = Process.GetProcessesByName("eqgame");
        try
        {
            foreach (var process in processes)
            {
                try
                {
                    if (process.MainModule?.FileName is { } file)
                    {
                        return Path.GetDirectoryName(file);
                    }
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
                {
                    // A client run as another user, or one that just exited.
                }
            }

            return null;
        }
        finally
        {
            foreach (var process in processes)
            {
                process.Dispose();
            }
        }
    }
}
