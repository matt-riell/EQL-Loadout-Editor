using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows.Data;
using EqlLoadouts.App.Models;
using EqlLoadouts.App.Settings;
using EqlLoadouts.Core.Content;
using EqlLoadouts.Core.Loadouts;

namespace EqlLoadouts.App;

/// <summary>The Exaltations tab: worn gear with its sockets, every exaltation the character has, and suggested swaps. It never writes game files.</summary>
public partial class MainViewModel
{
    private const string AnyExaltationType = "All";

    private const string UnknownExaltationType = "Unknown";

    public const string ItemDataPage = "https://eqlwiki.com";

    public const string ItemDataLicensePage = "https://creativecommons.org/licenses/by-nc-sa/4.0/";

    private readonly GearSnapshotStore _gearSnapshots = new(Path.Combine(AppSettingsStore.DataFolder, "gear-snapshots.json"));
    private ICollectionView? _exaltationView;
    private bool _exaltationsOpen;
    private bool _showExaltationLibrary;
    private string _exaltationSearch = string.Empty;
    private string _exaltationType = AnyExaltationType;
    private bool _exaltationFitsOnly = true;
    private bool _includeMayBeAvailable = true;
    private SwapRow? _selectedSwap;
    private GearOwnerChoice? _gearOwner;
    private string _gearNote = string.Empty;
    private string _gearWarning = string.Empty;
    private string _swapNote = string.Empty;

    public bool ShowExaltationsTab => ViewedLoadout is not null;

    public ObservableCollection<WornGearRow> WornGear { get; } = [];

    public ObservableCollection<ExaltationRow> Exaltations { get; } = [];

    public ObservableCollection<SwapRow> ExaltationSwaps { get; } = [];

    /// <summary>The loadouts the current export can belong to.</summary>
    public ObservableCollection<GearOwnerChoice> GearOwners { get; } = [];

    public IReadOnlyList<string> ExaltationTypes { get; } = [AnyExaltationType, .. Enum.GetNames<SocketKind>(), UnknownExaltationType];

    public ICollectionView ExaltationView
    {
        get
        {
            if (_exaltationView is null)
            {
                _exaltationView = CollectionViewSource.GetDefaultView(Exaltations);
                _exaltationView.Filter = item => item is ExaltationRow row && ShowsExaltation(row);
            }

            return _exaltationView;
        }
    }

    /// <summary>The tab is only worked out while it is showing.</summary>
    public bool ExaltationsOpen
    {
        get => _exaltationsOpen;
        set
        {
            _exaltationsOpen = value;
            Raise(nameof(ShownEditorNote));
            Raise(nameof(ShowCopySection));
            RefreshExaltations();
        }
    }

    /// <summary>Turning one view on turns the other off. Turning a view off does nothing, so one is always on.</summary>
    public bool ShowExaltationLibrary
    {
        get => _showExaltationLibrary;
        set => ShowExaltationView(value || _showExaltationLibrary);
    }

    public bool ShowWornGear
    {
        get => !_showExaltationLibrary;
        set => ShowExaltationView(!value && _showExaltationLibrary);
    }

    private void ShowExaltationView(bool library)
    {
        _showExaltationLibrary = library;
        Raise(nameof(ShowExaltationLibrary));
        Raise(nameof(ShowWornGear));
    }

    public string ExaltationSearch
    {
        get => _exaltationSearch;
        set => FilterExaltations(SetProperty(ref _exaltationSearch, value ?? string.Empty));
    }

    public string ExaltationType
    {
        get => _exaltationType;
        set => FilterExaltations(SetProperty(ref _exaltationType, value ?? AnyExaltationType));
    }

    public bool ExaltationFitsOnly
    {
        get => _exaltationFitsOnly;
        set => FilterExaltations(SetProperty(ref _exaltationFitsOnly, value));
    }

    public bool IncludeMayBeAvailable
    {
        get => _includeMayBeAvailable;
        set => FilterExaltations(SetProperty(ref _includeMayBeAvailable, value));
    }

    public string ExaltationCount => string.Create(CultureInfo.CurrentCulture, $"{Exaltations.Count(ShowsExaltation)} of {Exaltations.Count} exaltations");

    public bool NoExaltationsShown => !Exaltations.Any(ShowsExaltation);

    public SwapRow? SelectedSwap
    {
        get => _selectedSwap;
        set
        {
            if (!SetProperty(ref _selectedSwap, value))
            {
                return;
            }

            foreach (var row in WornGear)
            {
                row.IsHighlighted = ReferenceEquals(row, value?.Gear);
            }

            if (value is not null)
            {
                ShowExaltationView(library: false);
            }
        }
    }

    /// <summary>When the shown gear was exported.</summary>
    public string GearNote
    {
        get => _gearNote;
        private set => SetProperty(ref _gearNote, value);
    }

    /// <summary>What the player has to do before the tab can show gear.</summary>
    public string GearWarning
    {
        get => _gearWarning;
        private set => SetProperty(ref _gearWarning, value);
    }

    /// <summary>Why there are no suggestions, or what was left out of them.</summary>
    public string SwapNote
    {
        get => _swapNote;
        private set => SetProperty(ref _swapNote, value);
    }

    public bool HasGearOwners => GearOwners.Count > 0;

    /// <summary>The loadout the current export was written on. The player can correct it.</summary>
    public GearOwnerChoice? SelectedGearOwner
    {
        get => _gearOwner;
        set
        {
            // The combo box writes null while its list is refilled.
            if (value is null || value == _gearOwner || _inventory is not { } export)
            {
                return;
            }

            _gearOwner = value;
            Raise(nameof(SelectedGearOwner));
            if (!_gearSnapshots.Save(value.Id, export.WrittenAt, export.Gear.WornLines))
            {
                Status = "The gear for this loadout couldn't be saved. It will be gone when the editor closes.";
            }

            RefreshExaltations();
        }
    }

    /// <summary>Saves a new export's worn gear for the loadout it was written on, when that can be told.</summary>
    private void KeepWornGear()
    {
        if (ViewedLoadout is { } viewed && _inventory is { Gear.Worn.Count: > 0 } export
            && _gearSnapshots.OwnerOf(viewed.Id.Character, viewed.Id.Server, export.WrittenAt) is null)
        {
            var loadouts = LoadoutsOf(viewed.Id).ToList();
            // The game writes a loadout's files while it is played. Two written after the export means the player has switched since.
            var exported = export.WrittenAt.ToUniversalTime();
            var since = loadouts.Count(loadout => GameWriteTime(loadout.CharacterFile) > exported || GameWriteTime(loadout.UiFile) > exported);
            var newest = since > 1 ? null : NewestGameLoadout(viewed.Id.Character, viewed.Id.Server)?.Id;
            var owner = GearLoadoutMatch.Find(
                export.Gear.Worn,
                loadouts.Select(loadout => (loadout.Id, CharacterClasses.Parse(_store.GetLabel(loadout.Id)))).ToList(),
                newest,
                ItemCatalog.Bundled);
            if (owner is not null)
            {
                _gearSnapshots.Save(owner, export.WrittenAt, export.Gear.WornLines);
            }
        }

        RefreshExaltations();
    }

    private IEnumerable<DiscoveredLoadout> LoadoutsOf(LoadoutId id) => _catalog
        .Where(loadout => string.Equals(loadout.Id.Character, id.Character, StringComparison.OrdinalIgnoreCase)
            && string.Equals(loadout.Id.Server, id.Server, StringComparison.OrdinalIgnoreCase))
        .OrderBy(loadout => loadout.Id.Number);

    private void RefreshExaltations()
    {
        Raise(nameof(ShowExaltationsTab));
        if (!_exaltationsOpen)
        {
            return;
        }

        var items = ItemCatalog.Bundled;
        var viewed = ViewedLoadout;
        var snapshot = viewed is null ? null : _gearSnapshots.Find(viewed.Id);
        var worn = snapshot is null ? [] : GearExport.Parse(snapshot.Lines).Worn;
        FillGearOwners(viewed);
        var owned = SharedExaltations(viewed);

        var spells = LoadoutSpells();
        var advice = ExaltationAdvisor.Suggest(worn, owned, _loadoutClasses, spells, CasterLevel(), items, Spells());

        SelectedSwap = null;
        WornGear.Clear();
        for (var index = 0; index < worn.Count; index++)
        {
            var item = worn[index];
            WornGear.Add(new WornGearRow(item.Name, item.Slot, Cell(SocketKind.Focus), Cell(SocketKind.Click), Cell(SocketKind.Worn), Cell(SocketKind.Proc)));

            SocketCell Cell(SocketKind kind)
            {
                if (!item.HasSocket(kind))
                {
                    return SocketCell.NoSocket;
                }

                var name = item.Exaltation(kind);
                if (name.Length == 0)
                {
                    return SocketCell.Empty;
                }

                var effects = items.Find(name)?.Effects.Where(effect => effect.Kind == kind).Select(effect => effect.Name).ToList() ?? [];
                var notes = advice.Notes.Where(note => note.WornIndex == index && note.Socket == kind).Select(note => note.Text);
                return new SocketCell(name, effects.Count == 0 ? "Effect unknown" : string.Join(", ", effects), string.Join("\n", notes), true);
            }
        }

        ExaltationSwaps.Clear();
        foreach (var swap in advice.Swaps)
        {
            var move = swap.Action switch
            {
                SwapAction.Add => $"Focus: add {swap.To}",
                SwapAction.Replace => $"Focus: {swap.From} → {swap.To}",
                SwapAction.Remove => $"Focus: remove {swap.From}",
                _ => $"Socket {ExaltationAdvisor.OwnSocket}: put its own exaltation back",
            };
            ExaltationSwaps.Add(new SwapRow(
                WornGear[swap.WornIndex],
                move,
                swap.Focus.Length > 0 && swap.Action != SwapAction.Remove ? $"{swap.Focus}. {swap.Why}" : swap.Why,
                swap.Where,
                string.Join(" ", new[] { swap.MayBeAvailable ? "May be available." : string.Empty, swap.Note }.Where(text => text.Length > 0))));
        }

        FillExaltationLibrary(worn, owned, items);
        GearNote = snapshot is null ? string.Empty : string.Create(CultureInfo.CurrentCulture, $"Gear exported {snapshot.WrittenAt:g}");
        GearWarning = viewed is null || worn.Count > 0
            ? string.Empty
            : _inventory is null
                ? $"No inventory export was found. Type {InventoryExport.Command} in the game while you wear this loadout's gear."
                : $"Only this loadout's worn gear is missing. Your exaltations are shared by every loadout and are listed in Library. To see the gear here, switch to this loadout in the game and type {InventoryExport.Command}. If the current export was made on this loadout, choose it above.";
        SwapNote = worn.Count == 0
            ? "Suggestions need this loadout's worn gear."
            : _loadoutClasses.Count == 0
                ? "Set this loadout's classes with the Class picker to get suggestions."
                : spells.Count == 0
                    ? "Suggestions are ranked by the spells in this loadout's in-use spell sets, and none were found."
                    : string.Join(" ", new[]
                    {
                        advice.Swaps.Count == 0 ? "Nothing better to socket was found." : string.Empty,
                        advice.HealingLeftOut ? "Healing focuses are left out, because A Failed Phylactery reduces healing that isn't a lifetap to 0." : string.Empty,
                    }.Where(text => text.Length > 0));
    }

    /// <summary>
    /// Every loadout shares the character's exaltations. Those in worn gear say which loadout wears it, when that isn't the viewed one.
    /// </summary>
    private IReadOnlyList<OwnedExaltation> SharedExaltations(DiscoveredLoadout? viewed)
    {
        var owned = _inventory?.Gear.Exaltations ?? [];
        if (viewed is null || _gearOwner?.Id == viewed.Id)
        {
            return owned;
        }

        var wearer = _gearOwner is { } owner ? string.Create(CultureInfo.InvariantCulture, $"Worn on L{owner.Id.Number:00}") : "Worn when exported";
        return owned.Select(entry => entry.Place == ExaltationPlace.Worn ? entry with { Where = entry.Where.Replace("Worn:", wearer + ":", StringComparison.Ordinal) } : entry).ToList();
    }

    private void FillGearOwners(DiscoveredLoadout? viewed)
    {
        GearOwners.Clear();
        _gearOwner = null;
        if (viewed is not null && _inventory is { Gear.Worn.Count: > 0 } export)
        {
            foreach (var loadout in LoadoutsOf(viewed.Id))
            {
                GearOwners.Add(new GearOwnerChoice(loadout.Id, FormatLoadout(loadout)));
            }

            var owner = _gearSnapshots.OwnerOf(viewed.Id.Character, viewed.Id.Server, export.WrittenAt);
            _gearOwner = GearOwners.FirstOrDefault(choice => choice.Id == owner);
        }

        Raise(nameof(SelectedGearOwner));
        Raise(nameof(HasGearOwners));
    }

    private void FillExaltationLibrary(IReadOnlyList<WornItem> worn, IReadOnlyList<OwnedExaltation> owned, ItemCatalog items)
    {
        Exaltations.Clear();
        foreach (var group in owned.GroupBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase).OrderBy(group => group.Key, StringComparer.CurrentCultureIgnoreCase))
        {
            var item = items.Find(group.Key);
            var assumed = group.All(entry => entry.Place == ExaltationPlace.MayBeAvailable);
            if (assumed && item is not { Effects.Count: > 0 })
            {
                // Most key ring gear has no effect to socket.
                continue;
            }

            var where = group.GroupBy(entry => entry.Where).Select(place => place.Count() > 1 ? $"{place.Key} ×{place.Count()}" : place.Key);
            Exaltations.Add(new ExaltationRow(
                group.Key,
                item is { Effects.Count: > 0 } ? string.Join(", ", item.Effects.Select(effect => effect.Kind.ToString()).Distinct()) : UnknownExaltationType,
                item is { Effects.Count: > 0 } ? string.Join(", ", item.Effects.Select(effect => effect.Name)) : "Effect unknown",
                item?.SlotText ?? UnknownExaltationType,
                item?.ClassText ?? UnknownExaltationType,
                string.Join("\n", where),
                assumed,
                item is not null && ExaltationAdvisor.FitsAny(item, worn, _loadoutClasses, items)));
        }

        FilterExaltations(changed: true);
    }

    private List<LoadoutSpell> LoadoutSpells()
    {
        if (_loadoutClasses.Count == 0 || Document(editingDestination: false, LoadoutFileKind.Character)?.Find("SpellLoadouts") is not { } section)
        {
            return [];
        }

        var catalog = Spells();
        var found = new Dictionary<int, LoadoutSpell>();
        foreach (var value in SpellGems.Read(section).Where(set => set.InUse == "1").SelectMany(set => set.Slots))
        {
            if (catalog.TryGet(value, out var spell) && spell.BestWithin(_loadoutClasses, SpellCatalog.MaxSearchLevel, PowerRank(spell.Name)) is { } best)
            {
                found[spell.Id] = new LoadoutSpell(spell, best.Level);
            }
        }

        return [.. found.Values];
    }

    private void FilterExaltations(bool changed)
    {
        if (changed)
        {
            ExaltationView.Refresh();
            Raise(nameof(ExaltationCount));
            Raise(nameof(NoExaltationsShown));
        }
    }

    private bool ShowsExaltation(ExaltationRow row)
    {
        var text = _exaltationSearch.Trim();
        return (_exaltationType == AnyExaltationType || row.Type.Contains(_exaltationType, StringComparison.Ordinal))
            && (!_exaltationFitsOnly || row.Fits)
            && (_includeMayBeAvailable || !row.MayBeAvailable)
            && (text.Length == 0
                || row.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                || row.Effect.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                || row.Where.Contains(text, StringComparison.CurrentCultureIgnoreCase));
    }
}
