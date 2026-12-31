using System.Text.Json;
using EqlLoadouts.Core.Content;

namespace EqlLoadouts.Core.Loadouts;

/// <summary>Worn gear saved for one loadout, from the export written at <see cref="WrittenAt"/>.</summary>
public sealed class GearSnapshot
{
    public string Character { get; set; } = string.Empty;

    public string Server { get; set; } = string.Empty;

    public int Number { get; set; }

    public DateTime WrittenAt { get; set; }

    public List<string> Lines { get; set; } = [];
}

/// <summary>
/// The game overwrites its one inventory export each time, so the worn gear is kept here for each loadout.
/// </summary>
public sealed class GearSnapshotStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _path;
    private readonly List<GearSnapshot> _snapshots;

    public GearSnapshotStore(string path)
    {
        _path = path;
        _snapshots = Load(path);
    }

    public GearSnapshot? Find(LoadoutId id) => _snapshots.FirstOrDefault(snapshot => Matches(snapshot, id));

    /// <summary>The loadout an export was saved for, or null when it hasn't been saved.</summary>
    public LoadoutId? OwnerOf(string character, string server, DateTime writtenAt)
        => _snapshots.FirstOrDefault(snapshot => snapshot.WrittenAt == writtenAt && SameText(snapshot.Character, character) && SameText(snapshot.Server, server)) is { } found
            ? new LoadoutId(found.Character, found.Server, found.Number)
            : null;

    /// <summary>
    /// Saves an export's gear for a loadout. An export belongs to one loadout, so it is taken off any other.
    /// Returns false when the file couldn't be written. The gear is still kept until the app closes.
    /// </summary>
    public bool Save(LoadoutId id, DateTime writtenAt, IReadOnlyList<string> wornLines)
    {
        _snapshots.RemoveAll(snapshot => Matches(snapshot, id)
            || (snapshot.WrittenAt == writtenAt && SameText(snapshot.Character, id.Character) && SameText(snapshot.Server, id.Server)));
        _snapshots.Add(new GearSnapshot
        {
            Character = id.Character,
            Server = id.Server,
            Number = id.Number,
            WrittenAt = writtenAt,
            Lines = [.. wornLines],
        });
        try
        {
            var temporary = _path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(_snapshots, JsonOptions));
            File.Move(temporary, _path, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static List<GearSnapshot> Load(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<List<GearSnapshot>>(File.ReadAllText(path)) ?? [] : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    private static bool Matches(GearSnapshot snapshot, LoadoutId id)
        => snapshot.Number == id.Number && SameText(snapshot.Character, id.Character) && SameText(snapshot.Server, id.Server);

    private static bool SameText(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}

/// <summary>Works out which loadout an inventory export was written on. The export doesn't say.</summary>
public static class GearLoadoutMatch
{
    /// <summary>
    /// The newest-written loadout, when its classes can wear the gear. Otherwise the only loadout whose classes can.
    /// Null means the player has to say.
    /// </summary>
    public static LoadoutId? Find(
        IReadOnlyList<WornItem> worn,
        IReadOnlyList<(LoadoutId Id, IReadOnlyList<int> Classes)> loadouts,
        LoadoutId? newest,
        ItemCatalog items)
    {
        if (worn.Count == 0)
        {
            return null;
        }

        var able = loadouts.Where(loadout => loadout.Classes.Count > 0 && CanWear(worn, loadout.Classes, items)).Select(loadout => loadout.Id).ToList();
        if (newest is not null && able.Contains(newest))
        {
            return newest;
        }

        return able.Count == 1 && loadouts.All(loadout => loadout.Classes.Count > 0) ? able[0] : null;
    }

    public static bool CanWear(IReadOnlyList<WornItem> worn, IReadOnlyList<int> classes, ItemCatalog items)
    {
        var mask = ItemInfo.Mask(classes);
        return worn.All(item => items.Find(item.Name) is not { Classes: not 0 } info || (info.Classes & mask) != 0);
    }
}
