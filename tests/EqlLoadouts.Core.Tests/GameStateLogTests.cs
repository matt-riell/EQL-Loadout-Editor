using System.Text;
using EqlLoadouts.Core.Loadouts;

namespace EqlLoadouts.Core.Tests;

public class GameStateLogTests
{
    // Taken from an EverQuest Legends Logs\dbg.txt: launch, enter the world, camp, enter again.
    private static readonly string[] Launch =
    [
        "[Tue Nov 24 13:59:33 2026]00000:Starting EverQuest (Built Nov 17 2026 09:39:03)",
        "[Tue Nov 24 13:59:46 2026]00039:WorldRPServer message: server name rivervale",
        "[Tue Nov 24 13:59:56 2026]00302:World initialized: load",
        "[Tue Nov 24 13:59:56 2026]00304:Starting char select.",
        "[Tue Nov 24 13:59:56 2026]00307:DoCharacterSelection() - 1 bForNewPersona = 0",
        "[Tue Nov 24 13:59:56 2026]00308:Initializing character select UI.",
    ];

    private static readonly string[] EnterWorld =
    [
        "[Tue Nov 24 14:00:04 2026]00320:Received MSG_EQ_ADDPLAYER, Player = Zenator, zone = The Lair of the Splitpaw 805",
        "[Tue Nov 24 14:00:06 2026]00367:World initialized: paw",
        "[Tue Nov 24 14:00:06 2026]00370:Zone initialized.",
        "[Tue Nov 24 14:00:13 2026]00380:Resetting character select UI.",
        "[Tue Nov 24 14:00:13 2026]00401:Entering main loop.",
        "[Tue Nov 24 14:00:16 2026]00418:Initialization complete.",
        "Entering main loop.",
        "[Tue Nov 24 14:00:20 2026]00419:Out of combat timer changed by server for character Zenator:9.",
    ];

    private static readonly string[] Camp =
    [
        "[Tue Nov 24 14:00:51 2026]00422:Cleaning up groups.",
        "[Tue Nov 24 14:00:51 2026]00424:Stopping world display.",
        "[Tue Nov 24 14:00:51 2026]00426:Cleaning up.",
    ];

    private static readonly string[] Zone =
    [
        "[Tue Nov 24 14:09:53 2026]00613:Stopping world display.",
        "[Tue Nov 24 14:09:55 2026]00631:Waiting to connect to zone... Character Zenator",
    ];

    [Fact]
    public void Launching_reaches_character_select()
    {
        Assert.Equal(GameState.CharacterSelect, GameStateLog.LastState(Launch));
    }

    [Fact]
    public void Entering_a_zone_is_in_the_world()
    {
        Assert.Equal(GameState.InWorld, GameStateLog.LastState([.. Launch, .. EnterWorld]));
    }

    [Fact]
    public void Camping_is_in_the_world_until_character_select()
    {
        Assert.Equal(GameState.InWorld, GameStateLog.LastState([.. Launch, .. EnterWorld, .. Camp]));
        Assert.Equal(GameState.CharacterSelect, GameStateLog.LastState([.. Launch, .. EnterWorld, .. Camp, .. Launch[1..]]));
    }

    [Fact]
    public void Zoning_is_in_the_world()
    {
        Assert.Equal(GameState.InWorld, GameStateLog.LastState([.. Launch, .. EnterWorld, .. Zone]));
    }

    [Fact]
    public void Loading_the_game_ui_does_not_count_as_character_select()
    {
        Assert.Null(GameStateLog.StateOf("[Tue Nov 24 14:00:13 2026]00380:Resetting character select UI."));
    }

    [Fact]
    public void A_log_without_markers_has_no_state()
    {
        Assert.Null(GameStateLog.LastState([Launch[0], "Entering main loop."]));
    }

    [Fact]
    public void No_client_is_not_running()
    {
        Assert.Equal(GameState.NotRunning, GameStateLog.Read(null, 0, null));
    }

    [Fact]
    public void Two_clients_share_one_log_so_the_state_is_unknown()
    {
        using var folder = new GameFolder([.. Launch]);
        Assert.Equal(GameState.Unknown, GameStateLog.Read(folder.Path, 2, null));
    }

    [Fact]
    public void Reads_the_state_from_the_game_folder()
    {
        using var folder = new GameFolder([.. Launch, .. EnterWorld]);
        Assert.Equal(GameState.InWorld, GameStateLog.Read(folder.Path, 1, DateTime.UtcNow.AddMinutes(-5)));
    }

    [Fact]
    public void A_log_older_than_the_client_is_unknown()
    {
        using var folder = new GameFolder([.. Launch]);
        File.SetLastWriteTimeUtc(GameStateLog.PathFor(folder.Path), DateTime.UtcNow.AddHours(-1));
        Assert.Equal(GameState.Unknown, GameStateLog.Read(folder.Path, 1, DateTime.UtcNow.AddMinutes(-5)));
    }

    [Fact]
    public void A_missing_log_is_unknown()
    {
        using var folder = new GameFolder(null);
        Assert.Equal(GameState.Unknown, GameStateLog.Read(folder.Path, 1, null));
    }

    [Fact]
    public void Finds_a_marker_before_a_long_run_of_other_lines()
    {
        var filler = Enumerable.Range(0, 5000)
            .Select(index => $"[Tue Nov 24 14:01:00 2026]{index:D5}:Out of combat timer changed by server for character Zenator:9.");
        using var folder = new GameFolder([.. Launch, .. filler]);
        Assert.True(new FileInfo(GameStateLog.PathFor(folder.Path)).Length > 64 * 1024);
        Assert.Equal(GameState.CharacterSelect, GameStateLog.Read(folder.Path, 1, null));
    }

    [Fact]
    public void Reads_a_log_the_game_holds_open()
    {
        using var folder = new GameFolder([.. Launch]);
        using var held = new FileStream(GameStateLog.PathFor(folder.Path), FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
        Assert.Equal(GameState.CharacterSelect, GameStateLog.Read(folder.Path, 1, null));
    }

    [Fact]
    public void Parses_the_character_zone_and_server()
    {
        Assert.True(GameStateLog.TryParsePlayer(EnterWorld[0], out var character, out var zone));
        Assert.Equal("Zenator", character);
        Assert.Equal("The Lair of the Splitpaw", zone);
        Assert.True(GameStateLog.TryParseServer(Launch[1], out var server));
        Assert.Equal("rivervale", server);
        Assert.False(GameStateLog.TryParsePlayer(Launch[0], out _, out _));
        Assert.False(GameStateLog.TryParseServer(Launch[0], out _));
    }

    [Fact]
    public void Tracker_follows_the_session_as_the_log_grows()
    {
        using var folder = new GameFolder([.. Launch]);
        var tracker = new GameSessionTracker();
        Assert.Equal(new GameSession(GameState.CharacterSelect, null, "rivervale", null), tracker.Read(folder.Path, 1, null));

        folder.Append(EnterWorld);
        Assert.Equal(
            new GameSession(GameState.InWorld, "Zenator", "rivervale", "The Lair of the Splitpaw"),
            tracker.Read(folder.Path, 1, null));

        folder.Append([.. Camp, .. Launch[1..]]);
        Assert.Equal(GameState.CharacterSelect, tracker.Read(folder.Path, 1, null).State);
        Assert.Equal("Zenator", tracker.Read(folder.Path, 1, null).Character);
    }

    [Fact]
    public void Tracker_reads_a_last_line_that_has_no_line_break_yet()
    {
        using var folder = new GameFolder([.. Launch, .. EnterWorld]);
        var tracker = new GameSessionTracker();
        Assert.Equal(GameState.InWorld, tracker.Read(folder.Path, 1, null).State);

        File.AppendAllText(GameStateLog.PathFor(folder.Path), Launch[3], Encoding.ASCII);
        Assert.Equal(GameState.CharacterSelect, tracker.Read(folder.Path, 1, null).State);
    }

    [Fact]
    public void Tracker_starts_over_when_the_game_rewrites_the_log()
    {
        using var folder = new GameFolder([.. Launch, .. EnterWorld]);
        var tracker = new GameSessionTracker();
        Assert.Equal("Zenator", tracker.Read(folder.Path, 1, null).Character);

        string[] relaunch = ["[Tue Nov 24 16:00:00 2026]00000:Starting EverQuest (Built Nov 17 2026 09:39:03)", .. Launch[1..]];
        folder.Rewrite(relaunch);
        Assert.Equal(new GameSession(GameState.CharacterSelect, null, "rivervale", null), tracker.Read(folder.Path, 1, null));
    }

    [Fact]
    public void Tracker_without_a_client_is_not_running()
    {
        Assert.Equal(GameSession.NotRunning, new GameSessionTracker().Read(null, 0, null));
        using var folder = new GameFolder([.. Launch]);
        Assert.Equal(GameSession.Unknown, new GameSessionTracker().Read(folder.Path, 2, null));
    }

    private sealed class GameFolder : IDisposable
    {
        public GameFolder(string[]? lines)
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"eql-state-{Guid.NewGuid():N}");
            Directory.CreateDirectory(System.IO.Path.Combine(Path, "Logs"));
            if (lines is not null)
            {
                Rewrite(lines);
            }
        }

        public string Path { get; }

        public void Rewrite(string[] lines)
            => File.WriteAllText(GameStateLog.PathFor(Path), string.Join("\r\n", lines) + "\r\n", Encoding.ASCII);

        public void Append(string[] lines)
            => File.AppendAllText(GameStateLog.PathFor(Path), string.Join("\r\n", lines) + "\r\n", Encoding.ASCII);

        public void Dispose()
        {
            Directory.Delete(Path, recursive: true);
        }
    }
}
