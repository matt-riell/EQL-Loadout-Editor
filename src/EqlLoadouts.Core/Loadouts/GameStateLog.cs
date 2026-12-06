using System.Text;

namespace EqlLoadouts.Core.Loadouts;

/// <summary>Where EverQuest is, as far as the editor can tell.</summary>
public enum GameState
{
    /// <summary>No eqgame process is running.</summary>
    NotRunning,

    /// <summary>The game is at the character select screen. It does not write the character's files there.</summary>
    CharacterSelect,

    /// <summary>A character is in the world, zoning, or camping. The game can write its files at any time.</summary>
    InWorld,

    /// <summary>The game is running but its state could not be read. Treated like <see cref="InWorld"/>.</summary>
    Unknown,
}

/// <summary>
/// Reads the game state from <c>Logs\dbg.txt</c>. The game rewrites that file at each launch and
/// logs a line each time it reaches character select or enters a zone. The last such line wins.
/// </summary>
public static class GameStateLog
{
    private const int TailBytes = 64 * 1024;

    // Lines the game writes on reaching the character select screen.
    private static readonly string[] CharacterSelectLines =
    [
        "Starting char select.",
        "Initializing character select UI.",
    ];

    private static readonly string[] CharacterSelectPrefixes =
    [
        "DoCharacterSelection()",
    ];

    // Lines the game writes while entering, zoning in, or leaving the world. Camping logs
    // "Stopping world display." and "Cleaning up." before character select, and the game
    // saves the character's files in that window, so it still counts as in the world.
    private static readonly string[] InWorldLines =
    [
        "Zone initialized.",
        "Initialization complete.",
        "Stopping world display.",
        "Cleaning up groups.",
        "Cleaning up.",
    ];

    private static readonly string[] InWorldPrefixes =
    [
        "Waiting to connect to zone",
        "Zone Connect --",
        "Received MSG_EQ_ADDPLAYER",
    ];

    public static string PathFor(string gameDirectory) => Path.Combine(gameDirectory, "Logs", "dbg.txt");

    /// <summary>
    /// The state for a game folder. More than one running client shares one log, so that is
    /// <see cref="GameState.Unknown"/>. So is a log older than the running client.
    /// </summary>
    public static GameState Read(string? gameDirectory, int clientCount, DateTime? clientStartUtc)
    {
        if (clientCount == 0)
        {
            return GameState.NotRunning;
        }

        if (clientCount > 1 || string.IsNullOrWhiteSpace(gameDirectory))
        {
            return GameState.Unknown;
        }

        var path = PathFor(gameDirectory);
        try
        {
            if (!File.Exists(path))
            {
                return GameState.Unknown;
            }

            if (clientStartUtc is { } started && File.GetLastWriteTimeUtc(path) < started)
            {
                return GameState.Unknown;
            }

            return ReadFile(path) ?? GameState.Unknown;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return GameState.Unknown;
        }
    }

    /// <summary>The state from the last marker line in the file, or null when it has none.</summary>
    public static GameState? ReadFile(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var length = stream.Length;
        var start = Math.Max(0, length - TailBytes);
        while (true)
        {
            stream.Position = start;
            var buffer = new byte[length - start];
            stream.ReadExactly(buffer);
            var lines = Encoding.Latin1.GetString(buffer).Split('\n');
            // A tail that starts mid-file may begin part way through a line.
            var first = start == 0 ? 0 : 1;
            var state = LastState(lines.Skip(first));
            if (state is not null || start == 0)
            {
                return state;
            }

            start = 0;
        }
    }

    /// <summary>The state from the last marker line, or null when there is none.</summary>
    public static GameState? LastState(IEnumerable<string> lines)
    {
        GameState? state = null;
        foreach (var line in lines)
        {
            state = StateOf(line) ?? state;
        }

        return state;
    }

    /// <summary>The state one log line marks, or null for any other line.</summary>
    public static GameState? StateOf(string line)
    {
        var message = Message(line);
        if (Matches(message, CharacterSelectLines, CharacterSelectPrefixes))
        {
            return GameState.CharacterSelect;
        }

        if (Matches(message, InWorldLines, InWorldPrefixes))
        {
            return GameState.InWorld;
        }

        return null;
    }

    // Lines look like "[Tue Nov 24 15:12:39 2026]01214:Initialization complete.".
    // Some continuation lines have no prefix.
    private static string Message(string line)
    {
        var text = line.Trim();
        if (!text.StartsWith('['))
        {
            return text;
        }

        var close = text.IndexOf(']');
        if (close < 0)
        {
            return text;
        }

        var index = close + 1;
        while (index < text.Length && char.IsAsciiDigit(text[index]))
        {
            index++;
        }

        if (index < text.Length && text[index] == ':')
        {
            index++;
        }

        return text[index..].Trim();
    }

    /// <summary>
    /// The character from "Received MSG_EQ_ADDPLAYER, Player = Zenator, zone = The Lair of the Splitpaw 805",
    /// with the zone's trailing instance number removed.
    /// </summary>
    public static bool TryParsePlayer(string line, out string character, out string zone)
    {
        character = string.Empty;
        zone = string.Empty;
        var message = Message(line);
        if (!message.StartsWith("Received MSG_EQ_ADDPLAYER", StringComparison.Ordinal))
        {
            return false;
        }

        const string playerKey = "Player = ";
        const string zoneKey = ", zone = ";
        var player = message.IndexOf(playerKey, StringComparison.Ordinal);
        if (player < 0)
        {
            return false;
        }

        var start = player + playerKey.Length;
        var zoneAt = message.IndexOf(zoneKey, start, StringComparison.Ordinal);
        character = (zoneAt < 0 ? message[start..] : message[start..zoneAt]).Trim();
        if (zoneAt >= 0)
        {
            zone = message[(zoneAt + zoneKey.Length)..].Trim();
            var space = zone.LastIndexOf(' ');
            if (space > 0 && zone[(space + 1)..].All(char.IsAsciiDigit))
            {
                zone = zone[..space].TrimEnd();
            }
        }

        return character.Length > 0 && character.All(char.IsAsciiLetter);
    }

    /// <summary>The server from "WorldRPServer message: server name rivervale".</summary>
    public static bool TryParseServer(string line, out string server)
    {
        const string key = "WorldRPServer message: server name ";
        var message = Message(line);
        server = message.StartsWith(key, StringComparison.Ordinal) ? message[key.Length..].Trim() : string.Empty;
        return server.Length > 0 && !server.Contains(' ', StringComparison.Ordinal);
    }

    private static bool Matches(string message, string[] lines, string[] prefixes)
    {
        foreach (var line in lines)
        {
            if (string.Equals(message, line, StringComparison.Ordinal))
            {
                return true;
            }
        }

        foreach (var prefix in prefixes)
        {
            if (message.StartsWith(prefix, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
