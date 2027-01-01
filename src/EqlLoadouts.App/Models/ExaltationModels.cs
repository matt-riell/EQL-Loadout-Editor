using EqlLoadouts.Core.Content;
using EqlLoadouts.Core.Loadouts;

namespace EqlLoadouts.App.Models;

/// <summary>One socket in the worn gear grid, as the plan would leave it.</summary>
public sealed record SocketCell(string Title, string Effect, string Note, string Planned, bool IsFilled, bool HasChoices, bool IsSelected, string About = "")
{
    public static SocketCell NoSocket { get; } = new("No socket", string.Empty, string.Empty, string.Empty, false, false, false);

    public bool IsPlanned => Planned.Length > 0;
}

public sealed class WornGearRow(int index, string name, string slot) : ObservableObject
{
    private readonly Dictionary<SocketKind, SocketCell> _cells = [];

    public int Index { get; } = index;

    public string Name { get; } = name;

    public string Slot { get; } = slot;

    public SocketCell Focus => Cell(SocketKind.Focus);

    public SocketCell Click => Cell(SocketKind.Click);

    public SocketCell Worn => Cell(SocketKind.Worn);

    public SocketCell Proc => Cell(SocketKind.Proc);

    /// <summary>Cells are changed in place, so the grid keeps its position while the player plans.</summary>
    public void SetCell(SocketKind kind, SocketCell cell)
    {
        if (cell != Cell(kind))
        {
            _cells[kind] = cell;
            Raise(kind.ToString());
        }
    }

    private SocketCell Cell(SocketKind kind) => _cells.GetValueOrDefault(kind, SocketCell.NoSocket);
}

/// <summary>One exaltation in the library. Copies share a row.</summary>
public sealed record ExaltationRow(string Name, string Type, string Effect, string About, string Slot, string Classes, string Where, bool MayBeAvailable, bool Fits)
{
    public IReadOnlyList<string> Slots { get; } = Slot.Split(", ");

    public string AvailabilityNote => MayBeAvailable ? "May be available" : string.Empty;
}

/// <summary>One exaltation that works in the selected socket. The first of each group carries the group's heading.</summary>
public sealed record PlanOptionRow(string Group, string Name, string Effect, string About, string Slot, string Why, string Where, string Note, bool IsSuggested)
{
    public override string ToString() => $"{Effect}, {Name}";
}

/// <summary>One item in the change list.</summary>
public sealed record PlanItemRow(string Name, string Slot, IReadOnlyList<PlanStepRow> Steps);

public sealed class PlanStepRow(string key, string text, string detail, string note, bool isDone, Action<string, bool> changed) : ObservableObject
{
    private bool _isDone = isDone;

    public string Text { get; } = text;

    public string Detail { get; } = detail;

    public string Note { get; } = note;

    public bool IsDone
    {
        get => _isDone;
        set
        {
            if (SetProperty(ref _isDone, value))
            {
                changed(key, value);
            }
        }
    }
}

/// <summary>A loadout the current inventory export can be assigned to.</summary>
public sealed record GearOwnerChoice(LoadoutId Id, string Text);
