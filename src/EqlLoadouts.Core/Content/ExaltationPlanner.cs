using System.Collections.Immutable;
using System.Globalization;
using System.Text;

namespace EqlLoadouts.Core.Content;

/// <summary>One socket of one worn item.</summary>
public readonly record struct SocketId(int WornIndex, SocketKind Socket);

/// <summary>Where a copy of an exaltation is taken from. It leaves <see cref="Leaves"/> when the plan empties that socket.</summary>
public sealed record PlanSource(string Where, ExaltationPlace Place, SocketId? Leaves = null)
{
    public bool MayBeAvailable => Place == ExaltationPlace.MayBeAvailable;
}

/// <summary>
/// One exaltation that works in a socket. <see cref="Source"/> is null when every copy is already socketed in this gear.
/// Picking it then takes it out of <see cref="MovesFrom"/>.
/// </summary>
public sealed record PlanOption(string Name, string Effect, string Why, PlanSource? Source, SocketId? MovesFrom, bool IsSuggested, double Value, string Note);

/// <summary>What a socket can take. Hidden counts those the item's other exaltations rule out by class, named in <see cref="HiddenBy"/>.</summary>
public sealed record SocketChoices(IReadOnlyList<PlanOption> Options, int Hidden, IReadOnlyList<string> HiddenBy, string ClassesLeft)
{
    public static SocketChoices None { get; } = new([], 0, [], string.Empty);

    /// <summary>Options that don't have to be taken from other worn gear.</summary>
    public int Free => Options.Count(option => option.Source is not null);
}

/// <summary>One thing to do in the game. The key stays the same between exports, so finished steps can be remembered.</summary>
public sealed record PlanStep(SocketId Socket, bool IsRemoval, string Name, string Effect, PlanSource? Source, string Key)
{
    public string Text => $"{(IsRemoval ? "Remove" : "Put in")} {Name} ({Socket.Socket})";
}

public sealed record PlanItem(int WornIndex, IReadOnlyList<PlanStep> Steps);

/// <summary>
/// Works out what a loadout's worn gear would look like with other exaltations in its sockets. A plan holds only the sockets
/// that differ from the export, with an empty name for one to be emptied. Plans aren't changed in place, so any of them can be kept for undo.
/// </summary>
public sealed class ExaltationPlanner
{
    private const string BardOnly = " Resonance";

    private static readonly int Bard = CharacterClasses.Codes.ToList().IndexOf("BRD");

    private sealed record Focus(double Score, string Why, bool Works);

    private readonly IReadOnlyList<WornItem> _worn;
    private readonly IReadOnlyList<int> _classes;
    private readonly ItemCatalog _items;
    private readonly int _mine;
    private readonly IReadOnlyList<ItemInfo?> _hosts;
    private readonly Dictionary<SocketId, string> _original = [];
    private readonly Dictionary<string, List<PlanSource>> _elsewhere = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (string Name, ItemInfo Item)> _known = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Focus> _focuses = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<SocketId, List<string>> _fitting = [];
    private readonly IReadOnlyList<ExaltationSwap> _suggested;

    /// <param name="gearIsCurrent">
    /// False when the gear comes from an older export than the exaltations. Its exaltations may since have moved to other gear,
    /// so a copy listed there is taken to be the same one.
    /// </param>
    public ExaltationPlanner(
        IReadOnlyList<WornItem> worn,
        IReadOnlyList<OwnedExaltation> owned,
        IReadOnlyList<int> classes,
        IReadOnlyList<LoadoutSpell> spells,
        int casterLevel,
        ItemCatalog items,
        SpellCatalog spellCatalog,
        IReadOnlyList<ExaltationSwap> suggested,
        bool gearIsCurrent = true)
    {
        _worn = worn;
        _classes = classes;
        _items = items;
        _mine = ItemInfo.Mask(classes);
        _suggested = suggested.Where(swap => swap.Action != SwapAction.RestoreOwn).ToList();
        _hosts = worn.Select(item => items.Find(item.Name)).ToList();
        for (var index = 0; index < worn.Count; index++)
        {
            foreach (var kind in Enum.GetValues<SocketKind>().Where(worn[index].HasSocket))
            {
                _original[new SocketId(index, kind)] = worn[index].Exaltation(kind);
            }
        }

        foreach (var group in owned.GroupBy(entry => Key(entry.Name), StringComparer.OrdinalIgnoreCase))
        {
            var held = _original.Where(entry => SameName(entry.Value, group.Key)).Select(entry => entry.Key.Socket).ToList();
            var here = held.Count;
            var copies = group.Where(entry => entry.Place != ExaltationPlace.Worn || here == 0).ToList();
            if (!gearIsCurrent)
            {
                foreach (var same in copies.Where(entry => entry.Place is not (ExaltationPlace.Storage or ExaltationPlace.MayBeAvailable)).Take(here).ToList())
                {
                    copies.Remove(same);
                }
            }

            // Sort: easiest to get first, because copies are used from the top: storage, bags, bank, key ring, other worn gear, then what may be available.
            var sources = copies.OrderBy(entry => entry.Place switch
            {
                ExaltationPlace.Storage => 0,
                ExaltationPlace.Bags => 1,
                ExaltationPlace.Bank => 2,
                ExaltationPlace.KeyRing => 3,
                ExaltationPlace.Worn => 4,
                _ => 5,
            }).Select(entry => new PlanSource(entry.Where, entry.Place)).ToList();
            foreach (var (kind, list) in Deal(KindsOf(group.Key), held, sources))
            {
                _elsewhere[Copy(group.Key, kind)] = list;
            }
        }

        foreach (var name in owned.Select(entry => entry.Name).Concat(_original.Values.Where(name => name.Length > 0)))
        {
            if (items.Find(name) is { Effects.Count: > 0 } item)
            {
                _known.TryAdd(Key(name), (name, item));
            }
        }

        var noHealing = ExaltationAdvisor.BlocksHealing(worn, items);
        foreach (var (key, (_, item)) in _known)
        {
            if (item.Effects.FirstOrDefault(effect => effect.Kind == SocketKind.Focus) is { } effect)
            {
                _focuses[key] = Rate(effect.Name, spells, casterLevel, spellCatalog, noHealing);
            }
        }

        foreach (var socket in _original.Keys)
        {
            _fitting[socket] = _known.Where(entry => CouldFit(socket, entry.Key, entry.Value.Item)).Select(entry => entry.Key).ToList();
        }
    }

    public static ImmutableDictionary<SocketId, string> Empty { get; } = ImmutableDictionary<SocketId, string>.Empty;

    /// <summary>Nothing is offered until the classes are set, because nothing can be said about what works.</summary>
    public bool HasClasses => _mine != 0;

    public bool HasSocket(SocketId socket) => _original.ContainsKey(socket);

    /// <summary>True for a shield's proc socket. It takes procs, but they do nothing there, so none are offered.</summary>
    public bool ProcDoesNothing(SocketId socket) => socket.Socket == SocketKind.Proc && _hosts[socket.WornIndex] is { } host && !ExaltationAdvisor.ProcWorksIn(host);

    public string Original(SocketId socket) => _original.GetValueOrDefault(socket, string.Empty);

    public string At(ImmutableDictionary<SocketId, string> plan, SocketId socket) => plan.TryGetValue(socket, out var name) ? name : Original(socket);

    public string EffectOf(string name, SocketKind kind)
        => string.Join(", ", _items.Find(name)?.Effects.Where(effect => effect.Kind == kind).Select(effect => effect.Name) ?? []) is { Length: > 0 } text ? text : "Effect unknown";

    /// <summary>
    /// Everything that works in a socket, given the rest of the plan: one of the loadout's classes can use it, it fits the item,
    /// and a focus helps the loadout's spells without repeating one in use. When an effect has ranks, only the highest is listed.
    /// </summary>
    public SocketChoices Choices(ImmutableDictionary<SocketId, string> plan, SocketId socket)
    {
        if (!_fitting.TryGetValue(socket, out var could) || _hosts[socket.WornIndex] is not { } host || !HasClasses)
        {
            return SocketChoices.None;
        }

        var kind = socket.Socket;
        var current = Key(At(plan, socket));
        var open = Open(plan, socket, host);
        var fits = could.Where(name => (open & _known[name].Item.Classes) != 0).ToList();
        var best = fits.SelectMany(name => Ranks(name, kind)).GroupBy(effect => effect.Family, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(family => family.Key, family => family.Max(effect => effect.Rank), StringComparer.OrdinalIgnoreCase);
        var options = new List<PlanOption>();
        foreach (var name in fits.Where(name => !SameName(name, current) && Ranks(name, kind).Any(effect => effect.Rank == best[effect.Family])))
        {
            var source = NextSource(plan, name, kind);
            SocketId? from = source is null ? Holders(plan, name, kind).Where(holder => holder != socket).Cast<SocketId?>().FirstOrDefault() : null;
            var without = from is { } giver ? Set(plan, giver, string.Empty) : plan;
            if ((source is null && from is null) || (kind == SocketKind.Focus && Rival(without, socket, name) is { } rival && rival.Rank >= Ranks(name, kind)[0].Rank))
            {
                continue;
            }

            var left = open & _known[name].Item.Classes;
            options.Add(new PlanOption(
                _known[name].Name,
                EffectOf(name, kind),
                kind == SocketKind.Focus ? _focuses[name].Why : string.Empty,
                source,
                from,
                kind == SocketKind.Focus && _suggested.Any(swap => swap.WornIndex == socket.WornIndex && SameName(swap.To, name)),
                kind == SocketKind.Focus ? _focuses[name].Score : 0,
                left != open ? $"The item would then be usable by {ExaltationAdvisor.ClassNames(left, _classes)} only." : string.Empty));
        }

        var hiddenBy = Enum.GetValues<SocketKind>()
            .Where(other => other != kind)
            .Select(other => (Kind: other, Name: At(plan, new SocketId(socket.WornIndex, other))))
            .Where(entry => entry.Name.Length > 0 && _items.Find(entry.Name) is { Classes: not 0 } item && (host.Classes & _mine & ~item.Classes) != 0)
            .Select(entry => $"{entry.Name} ({entry.Kind})").ToList();
        // Sort: most useful first, because the list is a ranking. Equal ones, such as every click, worn and proc effect, are A to Z by effect, then name.
        return new SocketChoices(
            options.OrderByDescending(option => option.Value)
                .ThenBy(option => option.Effect, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(option => option.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
            could.Count - fits.Count - (could.Contains(current, StringComparer.OrdinalIgnoreCase) && !fits.Contains(current, StringComparer.OrdinalIgnoreCase) ? 1 : 0),
            hiddenBy,
            ExaltationAdvisor.ClassNames(open, _classes));
    }

    /// <summary>Puts an exaltation in a socket. When every copy is in use, one is taken out of the socket given back.</summary>
    public ImmutableDictionary<SocketId, string> Put(ImmutableDictionary<SocketId, string> plan, SocketId socket, string name, out SocketId? movedFrom)
    {
        movedFrom = null;
        if (SameName(At(plan, socket), name))
        {
            return plan;
        }

        if (name.Length > 0 && NextSource(plan, name, socket.Socket) is null && Holders(plan, name, socket.Socket).Cast<SocketId?>().FirstOrDefault() is { } holder)
        {
            movedFrom = holder;
            plan = Set(plan, holder, string.Empty);
        }

        return Set(plan, socket, name);
    }

    /// <summary>Returns a socket to what the export says it holds, taking that exaltation back if the plan moved it.</summary>
    public ImmutableDictionary<SocketId, string> PutBack(ImmutableDictionary<SocketId, string> plan, SocketId socket) => Put(plan, socket, Original(socket), out _);

    /// <summary>Applies the suggested focus swaps on top of a plan. Those the plan's other picks rule out are skipped.</summary>
    public ImmutableDictionary<SocketId, string> UseSuggested(ImmutableDictionary<SocketId, string> plan, out int skipped)
    {
        skipped = 0;
        foreach (var swap in _suggested.Where(swap => swap.Action != SwapAction.Remove))
        {
            var socket = new SocketId(swap.WornIndex, SocketKind.Focus);
            if (Fits(plan, socket, swap.To))
            {
                plan = Put(plan, socket, swap.To, out _);
            }
            else
            {
                skipped++;
            }
        }

        foreach (var swap in _suggested.Where(swap => swap.Action == SwapAction.Remove))
        {
            // Only while the stronger one is in the plan. A skipped swap would leave the loadout with neither.
            var socket = new SocketId(swap.WornIndex, SocketKind.Focus);
            if (SameName(At(plan, socket), swap.From) && Rival(plan, socket, swap.From) is { } rival && rival.Rank > Ranks(swap.From, SocketKind.Focus)[0].Rank)
            {
                plan = Set(plan, socket, string.Empty);
            }
        }

        return plan;
    }

    /// <summary>Drops what no longer holds after a new export or a class change, such as an exaltation that is gone or now fits nowhere.</summary>
    public ImmutableDictionary<SocketId, string> Clean(ImmutableDictionary<SocketId, string> plan)
    {
        foreach (var (socket, name) in plan)
        {
            if (!HasSocket(socket) || SameName(Original(socket), name))
            {
                plan = plan.Remove(socket);
            }
        }

        // Taking one change out can break another, so this repeats until nothing is wrong. Each round drops one.
        // Sort: last item and socket first, so the first ones in the grid keep their change when two conflict.
        while (plan.OrderByDescending(entry => entry.Key.WornIndex).ThenByDescending(entry => entry.Key.Socket)
            .Where(entry => entry.Value.Length > 0 && ((HasClasses && !Fits(plan, entry.Key, entry.Value)) || Holders(plan, entry.Value, entry.Key.Socket).Count > Total(entry.Value, entry.Key.Socket)))
            .Select(entry => (SocketId?)entry.Key).FirstOrDefault() is { } wrong)
        {
            plan = plan.Remove(wrong);
        }

        return plan;
    }

    /// <summary>A remark on what a socket holds in the plan, or empty.</summary>
    public string Remark(ImmutableDictionary<SocketId, string> plan, SocketId socket)
    {
        var name = At(plan, socket);
        if (name.Length == 0 || !HasClasses || _items.Find(name) is not { } item)
        {
            return string.Empty;
        }

        if (item.Classes != 0 && (item.Classes & _mine) == 0)
        {
            return $"Listed for {item.ClassText} only. Check it in game.";
        }

        if (socket.Socket != SocketKind.Focus || Ranks(name, SocketKind.Focus) is not [var mine, ..])
        {
            return string.Empty;
        }

        if (Rival(plan, socket, name) is { } rival && rival.Rank >= mine.Rank)
        {
            return $"{(rival.Rank > mine.Rank ? "Weaker duplicate of" : "Same as")} {rival.Name}";
        }

        var higher = _known.Keys
            .Where(other => Ranks(other, SocketKind.Focus) is [var effect, ..] && effect.Rank > mine.Rank && effect.Family.Equals(mine.Family, StringComparison.OrdinalIgnoreCase)
                && _original.Keys.Any(host => host.Socket == SocketKind.Focus && Fits(plan, host, other)))
            .MaxBy(other => Ranks(other, SocketKind.Focus)[0].Rank);
        return higher is null
            ? string.Empty
            : $"{EffectOf(higher, SocketKind.Focus)} {(NextSource(plan, higher, SocketKind.Focus) is { MayBeAvailable: true } ? "may be available" : "available")}: {_known[higher].Name}";
    }

    /// <summary>What to do in the game, by item. Removals come first, and an item that gives an exaltation to another comes before it.</summary>
    public IReadOnlyList<PlanItem> Changes(ImmutableDictionary<SocketId, string> plan)
    {
        var sources = Sources(plan);
        var left = new List<PlanItem>();
        // Sort: by grid position, not by name. The loop below then moves an item that gives an exaltation ahead of the one that gets it.
        foreach (var group in plan.Keys.OrderBy(socket => socket.WornIndex).ThenBy(socket => socket.Socket).GroupBy(socket => socket.WornIndex))
        {
            var removals = group.Where(socket => Original(socket).Length > 0).Select(socket => Step(socket, Original(socket), removal: true));
            var additions = group.Where(socket => plan[socket].Length > 0).Select(socket => Step(socket, plan[socket], removal: false));
            left.Add(new PlanItem(group.Key, [.. removals, .. additions]));
        }

        var ordered = new List<PlanItem>();
        while (left.Count > 0)
        {
            var next = left.FirstOrDefault(item => !item.Steps.Any(step => step.Source?.Leaves is { } giver && giver.WornIndex != item.WornIndex && left.Any(other => other.WornIndex == giver.WornIndex))) ?? left[0];
            ordered.Add(next);
            left.Remove(next);
        }

        return ordered;

        PlanStep Step(SocketId socket, string name, bool removal)
            => new(socket, removal, name, EffectOf(name, socket.Socket), removal ? null : sources.GetValueOrDefault(socket), $"{(removal ? '-' : '+')}{PlaceOf(socket)}|{name}");
    }

    /// <summary>Where a step's exaltation comes from, in words. Empty for a removal.</summary>
    public string SourceText(PlanStep step) => step.Source switch
    {
        null => string.Empty,
        { Leaves: { } giver } => $"From {_worn[giver.WornIndex].Name} ({giver.Socket}), after you remove it there",
        var source => source.Where,
    };

    /// <summary>The change list as plain text.</summary>
    public string ChangeText(ImmutableDictionary<SocketId, string> plan, string title)
    {
        var changes = Changes(plan);
        var text = new StringBuilder().AppendLine(title);
        var unsure = changes.SelectMany(item => item.Steps).Where(step => step.Source is { MayBeAvailable: true }).ToList();
        if (unsure.Count > 0)
        {
            text.AppendLine().AppendLine("Check these first (may be available):");
            foreach (var step in unsure)
            {
                text.AppendLine(CultureInfo.CurrentCulture, $"- {step.Name}. {SourceText(step)}");
            }
        }

        foreach (var item in changes)
        {
            text.AppendLine().AppendLine(CultureInfo.CurrentCulture, $"{_worn[item.WornIndex].Name} ({_worn[item.WornIndex].Slot})");
            foreach (var step in item.Steps)
            {
                text.AppendLine(CultureInfo.CurrentCulture, $"- {step.Text}{(step.IsRemoval ? string.Empty : $". {SourceText(step)}")}");
            }
        }

        return text.ToString();
    }

    /// <summary>A name for a socket that survives a new export: slot, item without its level, which one of those, and the socket.</summary>
    public string PlaceOf(SocketId socket)
    {
        var item = _worn[socket.WornIndex];
        var copy = _worn.Take(socket.WornIndex).Count(other => other.Slot == item.Slot && SameName(other.BaseName, item.BaseName));
        return string.Create(CultureInfo.InvariantCulture, $"{item.Slot}|{item.BaseName}|{copy}|{socket.Socket}");
    }

    /// <summary>Reads a plan saved with <see cref="PlaceOf"/>. Sockets of gear that is no longer worn are left out.</summary>
    public ImmutableDictionary<SocketId, string> Read(IReadOnlyDictionary<string, string> saved)
        => _original.Keys.Where(socket => saved.ContainsKey(PlaceOf(socket))).ToImmutableDictionary(socket => socket, socket => saved[PlaceOf(socket)]);

    public IReadOnlyDictionary<string, string> Write(ImmutableDictionary<SocketId, string> plan) => plan.ToDictionary(entry => PlaceOf(entry.Key), entry => entry.Value);

    private static Focus Rate(string name, IReadOnlyList<LoadoutSpell> spells, int casterLevel, SpellCatalog catalog, bool noHealing)
    {
        if (FocusEffect.Find(catalog, name) is not { } focus)
        {
            return new Focus(0, "Its benefit can't be rated.", true);
        }

        if (spells.Count == 0)
        {
            return new Focus(0, string.Empty, true);
        }

        var percents = spells.Select(spell => focus.PercentFor(spell.Spell, spell.Level, casterLevel)).Where(percent => percent > 0).ToList();
        return percents.Count == 0 || (noHealing && focus.Spa == FocusEffect.Healing)
            ? new Focus(0, string.Empty, false)
            : new Focus(
                ExaltationAdvisor.Weight(focus.Spa) * percents.Sum(),
                string.Create(CultureInfo.CurrentCulture, $"{ExaltationAdvisor.Benefit(focus.Spa, percents.Average())} on {percents.Count} of this loadout's {spells.Count} spells."),
                true);
    }

    // Instrument focuses are listed for every class, but only a Bard has songs for them.
    private bool CouldFit(SocketId socket, string key, ItemInfo item)
        => _hosts[socket.WornIndex] is { } host
            && item.Effects.Any(effect => effect.Kind == socket.Socket && (!effect.Name.Contains(BardOnly, StringComparison.OrdinalIgnoreCase) || _classes.Contains(Bard)))
            && !ProcDoesNothing(socket)
            && (host.Classes & item.Classes & _mine) != 0
            && ExaltationAdvisor.SharesSlot(_worn[socket.WornIndex], host, item)
            && (socket.Socket != SocketKind.Focus || _focuses[key].Works);

    private bool Fits(ImmutableDictionary<SocketId, string> plan, SocketId socket, string name)
        => _fitting.TryGetValue(socket, out var could) && could.Contains(Key(name), StringComparer.OrdinalIgnoreCase)
            && (Open(plan, socket, _hosts[socket.WornIndex]!) & _known[Key(name)].Item.Classes) != 0;

    // The loadout's classes that can still use an item, going by the plan for its other sockets.
    private int Open(ImmutableDictionary<SocketId, string> plan, SocketId socket, ItemInfo host)
    {
        var item = _worn[socket.WornIndex];
        var planned = item with { Sockets = Enum.GetValues<SocketKind>().Where(item.HasSocket).ToDictionary(kind => (int)kind, kind => At(plan, socket with { Socket = kind })) };
        return ExaltationAdvisor.OpenClasses(planned, host, socket.Socket, _mine, _items) & _mine;
    }

    private ImmutableDictionary<SocketId, string> Set(ImmutableDictionary<SocketId, string> plan, SocketId socket, string name)
        => SameName(Original(socket), name) ? plan.Remove(socket) : plan.SetItem(socket, name);

    private List<SocketId> Holders(ImmutableDictionary<SocketId, string> plan, string name, SocketKind kind)
        => _original.Keys.Where(socket => SameCopy(At(plan, socket), socket.Socket, name, kind)).ToList();

    private int Total(string name, SocketKind kind)
        => (_elsewhere.GetValueOrDefault(Copy(name, kind))?.Count ?? 0) + _original.Count(held => SameCopy(held.Value, held.Key.Socket, name, kind));

    // A copy the plan takes out of worn gear is used first, then copies elsewhere, with uncertain ones last.
    private List<PlanSource> Supply(ImmutableDictionary<SocketId, string> plan, string name, SocketKind kind) =>
    [
        .. plan.Keys.Where(socket => SameCopy(Original(socket), socket.Socket, name, kind)).OrderBy(socket => socket.WornIndex).ThenBy(socket => socket.Socket)
            .Select(socket => new PlanSource($"From {_worn[socket.WornIndex].Name} ({socket.Socket}), which the plan empties", ExaltationPlace.Worn, socket)),
        .. _elsewhere.GetValueOrDefault(Copy(name, kind)) ?? [],
    ];

    private PlanSource? NextSource(ImmutableDictionary<SocketId, string> plan, string name, SocketKind kind)
        => Supply(plan, name, kind).ElementAtOrDefault(plan.Count(entry => SameCopy(entry.Value, entry.Key.Socket, name, kind)));

    private Dictionary<SocketId, PlanSource> Sources(ImmutableDictionary<SocketId, string> plan)
        // Sort: by grid position, so the same plan always gives the same copy to the same socket.
        => plan.Where(entry => entry.Value.Length > 0).OrderBy(entry => entry.Key.WornIndex).ThenBy(entry => entry.Key.Socket)
            .GroupBy(entry => Copy(entry.Value, entry.Key.Socket), StringComparer.OrdinalIgnoreCase)
            .SelectMany(group => group.Zip(Supply(plan, group.First().Value, group.First().Key.Socket), (entry, source) => (entry.Key, source)))
            .ToDictionary(pair => pair.Key, pair => pair.source);

    // An item with effects of two kinds gives two exaltations with the same name, one for each kind of socket.
    private List<SocketKind> KindsOf(string name) => _items.Find(name)?.Effects.Select(effect => effect.Kind).Distinct().ToList() ?? [];

    private string Copy(string name, SocketKind kind) => KindsOf(name) is { Count: > 1 } kinds && kinds.Contains(kind) ? $"{Key(name)}|{kind}" : Key(name);

    private bool SameCopy(string held, SocketKind heldKind, string name, SocketKind kind)
        => SameName(held, name) && (heldKind == kind || Copy(held, heldKind).Equals(Copy(name, kind), StringComparison.OrdinalIgnoreCase));

    // The export gives only the name of a copy outside this gear. Copies go to the kinds this gear lacks first. A key ring item
    // that still has its exaltations has one of each. With a single copy and nothing to go by, either kind is possible.
    private static IEnumerable<(SocketKind Kind, List<PlanSource> Sources)> Deal(List<SocketKind> kinds, List<SocketKind> held, List<PlanSource> sources)
    {
        if (kinds.Count < 2)
        {
            return [(kinds.FirstOrDefault(), sources)];
        }

        var listed = sources.Where(source => !source.MayBeAvailable).ToList();
        // Sort: the kind this gear holds fewest of first, because it is the likeliest one to be elsewhere.
        var order = kinds.OrderBy(kind => held.Count(other => other == kind)).ToList();
        return order.Select((kind, turn) =>
        {
            var mine = listed.Where((_, index) => index % order.Count == turn).ToList();
            if (listed.Count == 1 && held.Count == 0)
            {
                mine = [listed[0] with { Where = $"{listed[0].Where}. Check that it is the {kind} one" }];
            }

            return (kind, mine.Concat(sources.Where(source => source.MayBeAvailable)).ToList());
        }).ToList();
    }

    // The strongest focus of the same family in any other socket.
    private (string Name, int Rank)? Rival(ImmutableDictionary<SocketId, string> plan, SocketId socket, string name)
    {
        if (Ranks(name, SocketKind.Focus) is not [var mine, ..])
        {
            return null;
        }

        // Sort: highest rank first, because only the strongest focus of a family counts.
        return _original.Keys.Where(other => other != socket && other.Socket == SocketKind.Focus)
            .Select(other => At(plan, other))
            .Where(other => other.Length > 0)
            .SelectMany(other => Ranks(other, SocketKind.Focus).Take(1), (other, effect) => (Name: other, effect.Family, effect.Rank))
            .Where(other => other.Family.Equals(mine.Family, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(other => other.Rank)
            .Select(other => ((string, int)?)(other.Name, other.Rank)).FirstOrDefault();
    }

    private List<(string Family, int Rank)> Ranks(string name, SocketKind kind)
        => _items.Find(name)?.Effects.Where(effect => effect.Kind == kind).Select(effect => SplitRank(effect.Name)).ToList() ?? [];

    // Instrument focuses are numbered, as in Brass Resonance 14.
    private static (string Family, int Rank) SplitRank(string effect)
        => effect.LastIndexOf(' ') is > 0 and var space && effect.Contains(BardOnly, StringComparison.OrdinalIgnoreCase)
            && int.TryParse(effect.AsSpan(space + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? (effect[..space], number)
            : FocusEffect.SplitRank(effect);

    private static bool SameName(string left, string right) => Key(left).Equals(Key(right), StringComparison.OrdinalIgnoreCase);

    private static string Key(string name) => ExaltationAdvisor.Plain(name);
}

/// <summary>One loadout's plan with its own undo and redo, apart from the loadout's file edits.</summary>
public sealed class ExaltationPlanHistory(ImmutableDictionary<SocketId, string> start)
{
    private const int MaxSteps = 200;

    private readonly List<(ImmutableDictionary<SocketId, string> Plan, string Label)> _undo = [];
    private readonly List<(ImmutableDictionary<SocketId, string> Plan, string Label)> _redo = [];

    public ImmutableDictionary<SocketId, string> Current { get; private set; } = start;

    /// <summary>What undo would take back, or null.</summary>
    public string? UndoLabel => _undo.Count > 0 ? _undo[^1].Label : null;

    public string? RedoLabel => _redo.Count > 0 ? _redo[^1].Label : null;

    /// <summary>Makes a changed plan current. Returns false when it is the same as before.</summary>
    public bool Push(ImmutableDictionary<SocketId, string> plan, string label)
    {
        if (plan.Count == Current.Count && plan.All(entry => Current.TryGetValue(entry.Key, out var name) && name == entry.Value))
        {
            return false;
        }

        _undo.Add((Current, label));
        if (_undo.Count > MaxSteps)
        {
            _undo.RemoveAt(0);
        }

        _redo.Clear();
        Current = plan;
        return true;
    }

    /// <summary>Goes back one step and returns its label, or null when there is none.</summary>
    public string? Undo() => Step(_undo, _redo);

    public string? Redo() => Step(_redo, _undo);

    private string? Step(List<(ImmutableDictionary<SocketId, string> Plan, string Label)> from, List<(ImmutableDictionary<SocketId, string> Plan, string Label)> to)
    {
        if (from.Count == 0)
        {
            return null;
        }

        var (plan, label) = from[^1];
        from.RemoveAt(from.Count - 1);
        to.Add((Current, label));
        Current = plan;
        return label;
    }
}
