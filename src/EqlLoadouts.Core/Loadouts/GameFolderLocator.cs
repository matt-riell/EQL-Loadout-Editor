namespace EqlLoadouts.Core.Loadouts;

/// <summary>Picks the EverQuest Legends folder from places it is likely to be.</summary>
public static class GameFolderLocator
{
    /// <summary>The folder holds the game's settings file or its program.</summary>
    public static bool IsGameFolder(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        try
        {
            return Directory.Exists(path)
                && (File.Exists(Path.Combine(path, GameFolderWatch.ClientFileName))
                    || File.Exists(Path.Combine(path, "eqgame.exe")));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>The first candidate that is a game folder, in the order given, or null.</summary>
    public static string? FirstGameFolder(IEnumerable<string?> candidates)
    {
        foreach (var candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                continue;
            }

            var path = candidate.Trim().Trim('"');
            if (IsGameFolder(path))
            {
                return Path.TrimEndingDirectorySeparator(path);
            }
        }

        return null;
    }

    /// <summary>
    /// The folder of a file path such as the uninstall entry's "C:\...\EverQuest Legends\Uninstaller.exe",
    /// which may be quoted or followed by arguments.
    /// </summary>
    public static string? FolderOfFile(string? command)
    {
        if (string.IsNullOrWhiteSpace(command))
        {
            return null;
        }

        var text = command.Trim();
        if (text.StartsWith('"'))
        {
            var close = text.IndexOf('"', 1);
            text = close > 0 ? text[1..close] : text.Trim('"');
        }
        else
        {
            var exe = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            var ico = text.IndexOf(".ico", StringComparison.OrdinalIgnoreCase);
            var end = exe >= 0 ? exe : ico;
            if (end >= 0)
            {
                text = text[..(end + 4)];
            }
        }

        try
        {
            return Path.GetDirectoryName(text);
        }
        catch (Exception ex) when (ex is ArgumentException or PathTooLongException)
        {
            return null;
        }
    }
}
