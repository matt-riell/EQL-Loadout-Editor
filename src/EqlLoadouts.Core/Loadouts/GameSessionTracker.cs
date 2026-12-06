using System.Text;

namespace EqlLoadouts.Core.Loadouts;

/// <summary>What the game's <c>Logs\dbg.txt</c> says about the running client.</summary>
/// <param name="State">Where the game is.</param>
/// <param name="Character">The last character to enter the world since the game started, if any.</param>
/// <param name="Server">The server the game last connected to, if logged.</param>
/// <param name="Zone">The zone the character last entered, if any.</param>
public sealed record GameSession(GameState State, string? Character, string? Server, string? Zone)
{
    public static GameSession NotRunning { get; } = new(GameState.NotRunning, null, null, null);

    public static GameSession Unknown { get; } = new(GameState.Unknown, null, null, null);
}

/// <summary>
/// Follows <c>Logs\dbg.txt</c> between calls, reading only what the game appended since the last call.
/// The game rewrites the file at each launch, which is noticed when the file shrinks or its first line changes.
/// Not thread safe.
/// </summary>
public sealed class GameSessionTracker
{
    private const int FirstLineBytes = 128;

    private string? _path;
    private long _offset;
    private string _firstLine = string.Empty;
    private string _partial = string.Empty;
    private GameState? _state;
    private string? _character;
    private string? _server;
    private string? _zone;

    /// <summary>
    /// The session for a game folder. With no client it is <see cref="GameSession.NotRunning"/>. With more than one
    /// client, which share one log, or a log older than the client, it is <see cref="GameSession.Unknown"/>.
    /// </summary>
    public GameSession Read(string? gameDirectory, int clientCount, DateTime? clientStartUtc)
    {
        if (clientCount == 0)
        {
            return GameSession.NotRunning;
        }

        if (clientCount > 1 || string.IsNullOrWhiteSpace(gameDirectory))
        {
            return GameSession.Unknown;
        }

        var path = GameStateLog.PathFor(gameDirectory);
        try
        {
            if (!File.Exists(path))
            {
                return GameSession.Unknown;
            }

            if (clientStartUtc is { } started && File.GetLastWriteTimeUtc(path) < started)
            {
                return GameSession.Unknown;
            }

            return Advance(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return GameSession.Unknown;
        }
    }

    private GameSession Advance(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var length = stream.Length;
        var firstLine = ReadFirstLine(stream);
        if (!string.Equals(path, _path, StringComparison.OrdinalIgnoreCase)
            || length < _offset
            || !string.Equals(firstLine, _firstLine, StringComparison.Ordinal))
        {
            Reset(path, firstLine);
        }

        if (length > _offset)
        {
            stream.Position = _offset;
            var buffer = new byte[length - _offset];
            stream.ReadExactly(buffer);
            _offset = length;
            var lines = (_partial + Encoding.Latin1.GetString(buffer)).Split('\n');
            for (var index = 0; index < lines.Length - 1; index++)
            {
                Take(lines[index]);
            }

            _partial = lines[^1];
        }

        // A last line without its line break yet still counts. It is kept to be read again whole.
        var state = GameStateLog.StateOf(_partial) ?? _state;
        var character = _character;
        var zone = _zone;
        if (GameStateLog.TryParsePlayer(_partial, out var partialCharacter, out var partialZone))
        {
            character = partialCharacter;
            zone = partialZone;
        }

        var server = GameStateLog.TryParseServer(_partial, out var partialServer) ? partialServer : _server;
        return new GameSession(state ?? GameState.Unknown, character, server, zone);
    }

    private void Take(string line)
    {
        _state = GameStateLog.StateOf(line) ?? _state;
        if (GameStateLog.TryParsePlayer(line, out var character, out var zone))
        {
            _character = character;
            _zone = zone;
        }
        else if (GameStateLog.TryParseServer(line, out var server))
        {
            _server = server;
        }
    }

    private void Reset(string path, string firstLine)
    {
        _path = path;
        _offset = 0;
        _firstLine = firstLine;
        _partial = string.Empty;
        _state = null;
        _character = null;
        _server = null;
        _zone = null;
    }

    private static string ReadFirstLine(FileStream stream)
    {
        stream.Position = 0;
        var buffer = new byte[(int)Math.Min(FirstLineBytes, stream.Length)];
        stream.ReadExactly(buffer);
        var text = Encoding.Latin1.GetString(buffer);
        var end = text.IndexOf('\n', StringComparison.Ordinal);
        return end < 0 ? text : text[..end];
    }
}
