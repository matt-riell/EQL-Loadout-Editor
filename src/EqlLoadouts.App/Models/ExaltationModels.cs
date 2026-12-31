using EqlLoadouts.Core.Content;
using EqlLoadouts.Core.Loadouts;

namespace EqlLoadouts.App.Models;

/// <summary>One socket in the worn gear list.</summary>
public sealed record SocketCell(string Title, string Effect, string Note, bool IsFilled)
{
    public static SocketCell NoSocket { get; } = new("No socket", string.Empty, string.Empty, false);

    public static SocketCell Empty { get; } = new("Empty", string.Empty, string.Empty, false);
}

public sealed class WornGearRow(string name, string slot, SocketCell focus, SocketCell click, SocketCell worn, SocketCell proc) : ObservableObject
{
    private bool _isHighlighted;

    public string Name { get; } = name;

    public string Slot { get; } = slot;

    public SocketCell Focus { get; } = focus;

    public SocketCell Click { get; } = click;

    public SocketCell Worn { get; } = worn;

    public SocketCell Proc { get; } = proc;

    /// <summary>The selected suggestion changes this item.</summary>
    public bool IsHighlighted
    {
        get => _isHighlighted;
        set => SetProperty(ref _isHighlighted, value);
    }
}

/// <summary>One exaltation in the library. Copies share a row.</summary>
public sealed record ExaltationRow(string Name, string Type, string Effect, string Slot, string Classes, string Where, bool MayBeAvailable, bool Fits)
{
    public string AvailabilityNote => MayBeAvailable ? "May be available" : string.Empty;
}

public sealed record SwapRow(WornGearRow Gear, string Move, string Why, string Where, string Note)
{
    public string Item => Gear.Name;
}

/// <summary>A loadout the current inventory export can be assigned to.</summary>
public sealed record GearOwnerChoice(LoadoutId Id, string Text);
