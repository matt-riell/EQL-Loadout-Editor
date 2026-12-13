using System.Diagnostics;
using System.Windows.Threading;
using EqlLoadouts.Core.Loadouts;

namespace EqlLoadouts.App;

/// <summary>Game state shown in the status bar, opening the character in play, and saving once the character camps.</summary>
public partial class MainViewModel
{
    /// <summary>How long the game must stay at character select, or closed, before a waiting save runs. Camping writes files first.</summary>
    private static readonly TimeSpan CampSaveDelay = TimeSpan.FromSeconds(3);

    private readonly GameSessionTracker _gameTracker = new();
    private readonly DispatcherTimer _gameStatePoll = new() { Interval = TimeSpan.FromSeconds(2) };
    private GameSession _gameSession = GameSession.NotRunning;
    private bool _gameCharacterChecked;
    private CampSave? _campSave;
    private DateTime? _leftWorldAt;

    /// <summary>Raised after a save that waited for character select has run.</summary>
    public event Action<SaveResult>? CampSaveFinished;

    public string GameStateText => _gameSession.State switch
    {
        GameState.NotRunning => "Game not running",
        GameState.CharacterSelect => "Character select",
        GameState.InWorld => string.Join(" - ", new[] { _gameSession.Character, _gameSession.Zone }.Where(s => !string.IsNullOrEmpty(s))) is { Length: > 0 } text ? text : "In world",
        _ => "Game state unknown",
    };

    public string GameStateTip
    {
        get
        {
            var lines = new List<string> { GameStateSentence(_gameSession.State) };
            if (_gameSession.State is GameState.CharacterSelect or GameState.InWorld)
            {
                if (_gameSession.Character is { } character)
                {
                    lines.Add(_gameSession.State == GameState.InWorld
                        ? $"Character: {character}"
                        : $"Last character in the world: {character}");
                    if (_gameSession.Server is { } aliasServer && _aliases.IsAlias(character, aliasServer))
                    {
                        lines.Add($"Alias of {_aliases.CharacterFor(character, aliasServer)}");
                    }
                }

                if (_gameSession.Server is { } server)
                {
                    lines.Add($"Server: {FormatServerName(server)}");
                }

                if (_gameSession.State == GameState.InWorld && !string.IsNullOrEmpty(_gameSession.Zone))
                {
                    lines.Add($"Zone: {_gameSession.Zone}");
                }
            }

            return string.Join(Environment.NewLine, lines);
        }
    }

    private static string GameStateSentence(GameState state) => state switch
    {
        GameState.NotRunning => "EverQuest is not running. Saving is safe.",
        GameState.CharacterSelect => "EverQuest is at the character select screen. Saving is safe.",
        GameState.InWorld => "A character is in the world. The game can overwrite saved files when you camp or exit.",
        _ => "EverQuest is running, but the editor cannot tell whether a character is in the world. More than one client may be open.",
    };

    /// <summary>True while the game can write its files: a character is in the world, or the state cannot be read.</summary>
    public bool GameStateWarns => GameEditReload.Defer(_gameSession.State);

    /// <summary>Whether the character the game last had in the world is a loadout other than the one being edited.</summary>
    public bool CanOpenGameCharacter => GameCharacterChoice() is { } choice && !SameServer(choice, _sourceServer);

    public string OpenGameCharacterText
        => _gameSession.Character is { } character && _gameSession.Server is { } server
            ? $"Open {character} on {FormatServerName(server)}"
            : string.Empty;

    /// <summary>Only offered while a character is in the world, since that is the only state that can end in character select.</summary>
    public bool CanSaveWhenCamped => _gameSession.State == GameState.InWorld;

    public bool SaveWaitingForCamp => _campSave is not null;

    public string SaveWaitingText => _campSave is null
        ? string.Empty
        : "Save waits for character select";

    private void StartGameStatePoll()
    {
        _gameStatePoll.Tick += (_, _) => PollGameState();
        _gameStatePoll.Start();
        // The status bar shows the state at once. Opening the game's character waits for the first tick,
        // after the loadouts have been found.
        ReadGameSession();
    }

    /// <summary>Whether EverQuest is closed, at character select, or in the world, from its process and Logs\dbg.txt.</summary>
    private GameState CurrentGameState() => ReadGameSession().State;

    private GameSession ReadGameSession()
    {
        var processes = Process.GetProcessesByName("eqgame");
        GameSession session;
        try
        {
            DateTime? started = null;
            if (processes.Length == 1)
            {
                try
                {
                    started = processes[0].StartTime.ToUniversalTime();
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
                {
                    // Without a start time the log's age cannot be checked. It is read anyway.
                }
            }

            session = _gameTracker.Read(GameDirectory, processes.Length, started);
        }
        finally
        {
            foreach (var process in processes)
            {
                process.Dispose();
            }
        }

        ShowGameSession(session);
        return session;
    }

    private void ShowGameSession(GameSession session)
    {
        if (session == _gameSession)
        {
            return;
        }

        _gameSession = session;
        Raise(nameof(GameStateText));
        Raise(nameof(GameStateTip));
        Raise(nameof(GameStateWarns));
        Raise(nameof(CanOpenGameCharacter));
        Raise(nameof(OpenGameCharacterText));
        Raise(nameof(CanSaveWhenCamped));
    }

    private void PollGameState()
    {
        if (_disposed)
        {
            _gameStatePoll.Stop();
            return;
        }

        var session = ReadGameSession();
        OpenGameCharacterAtStartup(session);
        RunCampSaveWhenReady(session.State);
    }

    /// <summary>
    /// The first time the game is seen running, the editor opens the character it last had in the world,
    /// as long as no edits are open. After that, the status bar offers it instead.
    /// </summary>
    private void OpenGameCharacterAtStartup(GameSession session)
    {
        if (_gameCharacterChecked || session.State == GameState.NotRunning)
        {
            _gameCharacterChecked |= session.State == GameState.NotRunning;
            return;
        }

        if (session.State == GameState.Unknown)
        {
            return;
        }

        _gameCharacterChecked = true;
        if (!HasUnsavedChanges && CanOpenGameCharacter)
        {
            OpenGameCharacter();
        }
    }

    /// <summary>Selects the game's character and server as the source, on the loadout the game wrote last.</summary>
    public bool OpenGameCharacter()
    {
        if (GameCharacterChoice() is not { } choice || !TrySetSourceServer(choice))
        {
            return false;
        }

        if (NewestGameLoadout(choice.Character!, choice.Server!) is { } newest
            && SourceLoadouts.FirstOrDefault(item => item.Loadout?.Id == newest.Id) is { } loadout)
        {
            TrySetSourceLoadout(loadout);
        }

        Raise(nameof(CanOpenGameCharacter));
        Status = _gameSession.Character is { } playing && !string.Equals(playing, choice.Character, StringComparison.OrdinalIgnoreCase)
            ? $"Opened {choice.Character} on {FormatServerName(choice.Server!)}. {playing}, its alias, is in EverQuest."
            : $"Opened {choice.Character} on {FormatServerName(choice.Server!)}, the character in EverQuest.";
        return true;
    }

    private ServerChoice? GameCharacterChoice()
    {
        if (_gameSession.Character is not { } name || _gameSession.Server is not { } server)
        {
            return null;
        }

        // An alias in the world is its character: the editor opens the character's loadouts.
        var character = _aliases.CharacterFor(name, server);
        return SourceServers.FirstOrDefault(item => !item.AllServers
            && string.Equals(item.Character, character, StringComparison.OrdinalIgnoreCase)
            && string.Equals(item.Server, server, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Holds a save until the character camps to character select or the game closes.</summary>
    public void QueueSaveWhenCamped(bool saveWindows, bool saveCharacter, SectionWriteMode characterMode)
    {
        _campSave = new CampSave(saveWindows, saveCharacter, characterMode);
        _leftWorldAt = null;
        RaiseCampSave();
        Status = "The save will run when you camp to character select or close EverQuest. Edits made before then are included.";
    }

    public void CancelSaveWhenCamped()
    {
        if (_campSave is null)
        {
            return;
        }

        _campSave = null;
        _leftWorldAt = null;
        RaiseCampSave();
        Status = "The waiting save was canceled. Nothing was written.";
    }

    /// <summary>A waiting save belongs to the loadouts it was set up on. Changing them cancels it.</summary>
    private void DropCampSave()
    {
        if (_campSave is null)
        {
            return;
        }

        _campSave = null;
        _leftWorldAt = null;
        RaiseCampSave();
    }

    private void RunCampSaveWhenReady(GameState state)
    {
        if (_campSave is not { } save)
        {
            return;
        }

        if (state is not (GameState.CharacterSelect or GameState.NotRunning))
        {
            _leftWorldAt = null;
            return;
        }

        var now = DateTime.UtcNow;
        _leftWorldAt ??= now;
        if (now - _leftWorldAt < CampSaveDelay)
        {
            return;
        }

        _campSave = null;
        _leftWorldAt = null;
        RaiseCampSave();
        var result = SaveChanges(save.Windows, save.Character, save.CharacterMode);
        CampSaveFinished?.Invoke(result);
    }

    private void RaiseCampSave()
    {
        Raise(nameof(SaveWaitingForCamp));
        Raise(nameof(SaveWaitingText));
    }

    private sealed record CampSave(bool Windows, bool Character, SectionWriteMode CharacterMode);
}
