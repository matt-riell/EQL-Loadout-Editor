using System.Globalization;

namespace EqlLoadouts.Core.Content;

/// <summary>One worn item and its sockets. A socket number maps to the exaltation in it, or to an empty string.</summary>
public sealed record WornItem(string Slot, string Name, IReadOnlyDictionary<int, string> Sockets)
{
    public const string AnySlot = "Any Slot";

    public string BaseName => ItemNames.Base(Name);

    public bool HasSocket(SocketKind kind) => Sockets.ContainsKey((int)kind);

    /// <summary>The exaltation's item name, or empty when the socket is empty or missing.</summary>
    public string Exaltation(SocketKind kind) => Sockets.GetValueOrDefault((int)kind, string.Empty);
}

public enum ExaltationPlace
{
    Storage,
    Worn,
    Bags,
    Bank,
    KeyRing,

    /// <summary>Not listed anywhere. The export leaves out a key ring item's own exaltation, so it is probably still inside.</summary>
    MayBeAvailable,
}

public sealed record OwnedExaltation(string Name, ExaltationPlace Place, string Where);

/// <summary>Worn gear and exaltations from an inventory export.</summary>
public sealed class GearExport
{
    private static readonly HashSet<string> WornSlots = new(StringComparer.Ordinal)
    {
        "Charm", "Ear", "Head", "Face", "Neck", "Shoulders", "Arms", "Back", "Wrist", "Range", "Hands", "Primary",
        "Secondary", "Fingers", "Chest", "Legs", "Feet", "Waist", "Power Source", "Ammo", WornItem.AnySlot,
    };

    // Key rings that hold gear, in the export's own names.
    private static readonly string[] GearRings = ["Equipment", "Activated"];

    public static GearExport Empty { get; } = new([], [], []);

    private GearExport(IReadOnlyList<WornItem> worn, IReadOnlyList<OwnedExaltation> exaltations, IReadOnlyList<string> wornLines)
    {
        Worn = worn;
        Exaltations = exaltations;
        WornLines = wornLines;
    }

    public IReadOnlyList<WornItem> Worn { get; }

    /// <summary>Every exaltation the character has, one entry per copy. Assumed ones come last.</summary>
    public IReadOnlyList<OwnedExaltation> Exaltations { get; }

    /// <summary>The export's rows for worn gear, kept so a loadout's gear can be shown after a later export replaces the file.</summary>
    public IReadOnlyList<string> WornLines { get; }

    public static GearExport Parse(IEnumerable<string> lines)
    {
        var worn = new List<WornItem>();
        var wornLines = new List<string>();
        var owned = new List<OwnedExaltation>();
        var ring = new List<string>();
        Dictionary<int, string>? sockets = null;
        foreach (var line in lines)
        {
            var columns = line.Split('\t');
            if (columns.Length < 3)
            {
                continue;
            }

            var location = columns[0].Trim();
            var name = columns[1].Trim();
            var (parent, socket) = SplitSocket(location);
            if (WornSlots.Contains(parent))
            {
                wornLines.Add(line);
                if (socket is null)
                {
                    // An empty worn slot has no sockets of its own.
                    sockets = null;
                    if (!IsEmpty(name, columns[2]))
                    {
                        sockets = [];
                        worn.Add(new WornItem(parent, name, sockets));
                    }
                }
                else if (sockets is not null)
                {
                    var filled = !IsEmpty(name, columns[2]);
                    sockets[socket.Value] = filled ? ItemNames.Base(name) : string.Empty;
                    if (filled && ItemNames.IsExaltation(name))
                    {
                        owned.Add(new OwnedExaltation(ItemNames.Base(name), ExaltationPlace.Worn, $"Worn: {worn[^1].Name}"));
                    }
                }

                continue;
            }

            if (ItemNames.IsExaltation(name))
            {
                owned.Add(Place(location, ItemNames.Base(name)));
            }
            else if (GearRings.Contains(location))
            {
                ring.Add(name);
            }
        }

        var listed = owned.Select(entry => entry.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var group in ring.GroupBy(ItemNames.Base, StringComparer.OrdinalIgnoreCase))
        {
            if (!listed.Contains(group.Key))
            {
                owned.Add(new OwnedExaltation(group.Key, ExaltationPlace.MayBeAvailable, $"Key ring: {string.Join(", ", group.Distinct())}"));
            }
        }

        return new GearExport(worn, owned, wornLines);
    }

    private static OwnedExaltation Place(string location, string name)
    {
        if (location == "Augmentation")
        {
            return new OwnedExaltation(name, ExaltationPlace.Storage, "Exaltation storage");
        }

        foreach (var ring in GearRings)
        {
            // "Equipment-Rod of Annihilation +11" is another item's exaltation, socketed in that key ring item.
            if (location.StartsWith(ring + "-", StringComparison.Ordinal))
            {
                return new OwnedExaltation(name, ExaltationPlace.KeyRing, $"Key ring: in {location[(ring.Length + 1)..]}");
            }
        }

        return location switch
        {
            _ when location.StartsWith("General", StringComparison.Ordinal) => new OwnedExaltation(name, ExaltationPlace.Bags, "In an item in your bags"),
            _ when location.StartsWith("Bank", StringComparison.Ordinal) || location.StartsWith("SharedBank", StringComparison.Ordinal)
                => new OwnedExaltation(name, ExaltationPlace.Bank, "In an item in the bank"),
            _ => new OwnedExaltation(name, ExaltationPlace.KeyRing, "Key ring"),
        };
    }

    private static bool IsEmpty(string name, string id) => name.Length == 0 || name == "Empty" || id.Trim() == "0";

    private static (string Parent, int? Socket) SplitSocket(string location)
    {
        var dash = location.IndexOf("-Slot", StringComparison.Ordinal);
        return dash > 0 && int.TryParse(location.AsSpan(dash + "-Slot".Length), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? (location[..dash], number)
            : (location, null);
    }
}
