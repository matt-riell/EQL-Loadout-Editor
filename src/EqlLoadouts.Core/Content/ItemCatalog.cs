using System.Reflection;

namespace EqlLoadouts.Core.Content;

/// <summary>What an exaltation socket holds. The values are the socket numbers in the inventory export.</summary>
public enum SocketKind
{
    Focus = 7,
    Click = 8,
    Worn = 9,
    Proc = 10,
}

public sealed record ItemEffect(SocketKind Kind, string Name);

/// <summary>Slots, classes and effects of one item. An exaltation has the same ones as the item it came from.</summary>
public sealed class ItemInfo
{
    public const int AllClasses = (1 << CharacterClasses.Count) - 1;

    public required string Name { get; init; }

    /// <summary>Equip slots in capitals, such as FINGER or PRIMARY.</summary>
    public required IReadOnlyList<string> Slots { get; init; }

    /// <summary>One bit per class index. Zero when the source didn't list any, so nothing can be said about who can use it.</summary>
    public required int Classes { get; init; }

    public required IReadOnlyList<ItemEffect> Effects { get; init; }

    public bool IsShield { get; init; }

    // Sort: the order of CharacterClasses.Codes, not A to Z, because each class's bit in Classes is its place in that list.
    public string ClassText => Classes switch
    {
        0 => "Unknown",
        AllClasses => "All",
        _ => string.Join(" ", Enumerable.Range(0, CharacterClasses.Count).Where(index => (Classes & (1 << index)) != 0).Select(index => CharacterClasses.Codes[index])),
    };

    public string SlotText => string.Join(", ", Slots.Order(StringComparer.OrdinalIgnoreCase).Select(slot => slot[..1] + slot[1..].ToLowerInvariant()));

    /// <summary>
    /// What the item's effects do, or only the one for a kind of socket. With several, each starts with its name.
    /// Empty when the spell file doesn't know the effect.
    /// </summary>
    public string About(SpellCatalog spells, int casterLevel, SocketKind? kind = null)
    {
        var known = Effects.Where(effect => kind is null || effect.Kind == kind)
            .Select(effect => (effect.Name, Text: spells.TryGetByName(effect.Name, out var spell)
                ? SpellPresentation.Brief(spell, spells, casterLevel, alwaysOn: effect.Kind is SocketKind.Worn or SocketKind.Focus) : string.Empty))
            .Where(effect => effect.Text.Length > 0).ToList();
        return string.Join("\n", known.Select(effect => known.Count > 1 ? $"{effect.Name}: {effect.Text}" : effect.Text));
    }

    public static int Mask(IEnumerable<int> classes)
        => classes.Where(index => index is >= 0 and < CharacterClasses.Count).Aggregate(0, (mask, index) => mask | (1 << index));
}

/// <summary>
/// Item slots, classes and effects bundled with the app. The game files have none of these.
/// The data is adapted from EQL Wiki, see ITEM_DATA_LICENSE.md, and rebuilt with tools\update-item-data.ps1.
/// </summary>
public sealed class ItemCatalog
{
    private const string ResourceName = "EqlLoadouts.Core.Data.items.tsv";

    private static readonly Lazy<ItemCatalog> Lazy = new(LoadBundled);

    private readonly Dictionary<string, ItemInfo> _items;

    private ItemCatalog(Dictionary<string, ItemInfo> items) => _items = items;

    public static ItemCatalog Bundled => Lazy.Value;

    public int Count => _items.Count;

    /// <summary>Finds an item by its export name. An upgrade level such as "+7" and the "(Exaltation)" ending are ignored.</summary>
    public ItemInfo? Find(string name) => _items.GetValueOrDefault(Key(ItemNames.Base(name)));

    public static ItemCatalog Parse(IEnumerable<string> lines)
    {
        var items = new Dictionary<string, ItemInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines)
        {
            var columns = line.Split('\t');
            if (line.StartsWith('#') || columns.Length < 4 || columns[0].Length == 0)
            {
                continue;
            }

            var classes = columns[2].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var effects = new List<ItemEffect>();
            foreach (var entry in columns[3].Split("; ", StringSplitOptions.RemoveEmptyEntries))
            {
                var colon = entry.IndexOf(':');
                if (colon > 0 && Enum.TryParse<SocketKind>(entry[..colon], out var kind))
                {
                    effects.Add(new ItemEffect(kind, entry[(colon + 1)..].Trim()));
                }
            }

            items.TryAdd(Key(columns[0]), new ItemInfo
            {
                Name = columns[0],
                Slots = columns[1].Split(' ', StringSplitOptions.RemoveEmptyEntries),
                Classes = classes.Contains("ALL") ? ItemInfo.AllClasses : ItemInfo.Mask(classes.Select(CharacterClasses.IndexOf)),
                Effects = effects,
                IsShield = columns.Length > 4 && columns[4] == "Shield",
            });
        }

        return new ItemCatalog(items);
    }

    // The game writes a backtick in some names where the wiki has an apostrophe, and the other way round.
    private static string Key(string name) => name.Trim().Replace('`', '\'');

    private static ItemCatalog LoadBundled()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"{ResourceName} is missing from the build.");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd().Split('\n').Select(line => line.TrimEnd('\r')));
    }
}

public static class ItemNames
{
    public const string ExaltationEnding = " (Exaltation)";

    public static bool IsExaltation(string name) => name.EndsWith(ExaltationEnding, StringComparison.Ordinal);

    /// <summary>The name without the upgrade level or the exaltation ending.</summary>
    public static string Base(string name)
    {
        name = name.Trim();
        if (IsExaltation(name))
        {
            name = name[..^ExaltationEnding.Length];
        }

        var plus = name.LastIndexOf(" +", StringComparison.Ordinal);
        return plus > 0 && plus + 2 < name.Length && name.AsSpan(plus + 2).IndexOfAnyExceptInRange('0', '9') < 0 ? name[..plus] : name;
    }
}
