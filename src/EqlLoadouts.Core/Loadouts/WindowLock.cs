using EqlLoadouts.Core.Ini;

namespace EqlLoadouts.Core.Loadouts;

/// <summary>What a save does to the game's lock on the windows that were changed.</summary>
public enum WindowLockMode
{
    Locked,
    Unlocked,
    AsIs,
}

public static class WindowLock
{
    private const string Key = "Locked";

    /// <summary>
    /// Sets the game's lock on a window section. A UI section that is not a window, such as ChatManager, is left alone.
    /// </summary>
    public static void Apply(IniSection section, WindowLockMode mode)
    {
        if (mode == WindowLockMode.AsIs)
        {
            return;
        }

        // A window the editor adds, or one the game has only placed, has a position and no lock yet.
        if (section.Get(Key) is not null || section.Entries.Any(entry => entry.HasEquals && entry.Key.StartsWith("XPos", StringComparison.Ordinal)))
        {
            section.Set(Key, mode == WindowLockMode.Locked ? "1" : "0");
        }
    }
}