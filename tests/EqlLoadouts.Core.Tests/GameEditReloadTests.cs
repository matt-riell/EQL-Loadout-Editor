using EqlLoadouts.Core.Loadouts;

namespace EqlLoadouts.Core.Tests;

public class GameEditReloadTests
{
    [Theory]
    [InlineData(GameState.InWorld, true)]
    [InlineData(GameState.Unknown, true)]
    [InlineData(GameState.CharacterSelect, false)]
    [InlineData(GameState.NotRunning, false)]
    public void DefersOnlyWhileTheGameMayWrite(GameState state, bool defer)
    {
        Assert.Equal(defer, GameEditReload.Defer(state));
    }

    [Theory]
    [InlineData(WatchedGameFile.LoadoutIni, true, false, false, false, true)]
    [InlineData(WatchedGameFile.LoadoutIni, false, true, false, false, true)]
    [InlineData(WatchedGameFile.LoadoutIni, false, false, true, true, false)]
    [InlineData(WatchedGameFile.ClientSettings, false, false, false, false, true)]
    [InlineData(WatchedGameFile.SpellList, false, false, true, false, true)]
    [InlineData(WatchedGameFile.SpellMessages, false, false, true, false, true)]
    [InlineData(WatchedGameFile.SpellList, false, false, false, true, false)]
    [InlineData(WatchedGameFile.StringTable, false, false, true, false, true)]
    [InlineData(WatchedGameFile.StringTable, false, false, false, true, true)]
    [InlineData(WatchedGameFile.StringTable, false, false, false, false, false)]
    [InlineData(WatchedGameFile.InventoryExport, true, true, true, true, false)]
    [InlineData(WatchedGameFile.WhoLog, true, true, true, true, false)]
    [InlineData(WatchedGameFile.None, true, true, true, true, false)]
    public void ResetsEditor_OnlyForFilesThatRebuildIt(
        WatchedGameFile kind,
        bool openLoadout,
        bool sharedUiFile,
        bool spellCatalogLoaded,
        bool abilityCatalogLoaded,
        bool resets)
    {
        Assert.Equal(
            resets,
            GameEditReload.ResetsEditor(kind, openLoadout, sharedUiFile, spellCatalogLoaded, abilityCatalogLoaded));
    }
}
