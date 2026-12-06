namespace EqlLoadouts.Core.Loadouts;

/// <summary>
/// Editing keeps the open screen, selection, and unsaved edits while a character is in the world.
/// File updates wait until the user refreshes.
/// </summary>
public static class GameEditReload
{
    /// <summary>The game may write its files: a character is in the world, or the state is unknown.</summary>
    public static bool Defer(GameState state) => state is GameState.InWorld or GameState.Unknown;

    /// <summary>
    /// An open loadout, a shared UI file, the client resolution, or a loaded spell or ability list
    /// rebuilds the editor. Logs and inventory exports do not.
    /// </summary>
    public static bool ResetsEditor(
        WatchedGameFile kind,
        bool openLoadout,
        bool sharedUiFile,
        bool spellCatalogLoaded,
        bool abilityCatalogLoaded)
    {
        return kind switch
        {
            WatchedGameFile.LoadoutIni => openLoadout || sharedUiFile,
            WatchedGameFile.ClientSettings => true,
            WatchedGameFile.SpellList or WatchedGameFile.SpellMessages => spellCatalogLoaded,
            WatchedGameFile.StringTable => spellCatalogLoaded || abilityCatalogLoaded,
            _ => false,
        };
    }
}
