using System.Globalization;

namespace EqlLoadouts.Core.Content;

/// <summary>A spell the loadout uses, with the level its classes learn it at.</summary>
public readonly record struct LoadoutSpell(SpellInfo Spell, int Level);

public enum SwapAction
{
    Add,
    Replace,
    Remove,
    RestoreOwn,
}

/// <summary>One suggested change to a worn item's socket.</summary>
public sealed record ExaltationSwap(int WornIndex, SwapAction Action, string From, string To, string Focus, string Why, string Where, string Note, bool MayBeAvailable, double Value);

/// <summary>A remark about a worn item's socket, shown beside the exaltation.</summary>
public sealed record SocketNote(int WornIndex, SocketKind Socket, string Text);

public sealed record ExaltationAdvice(IReadOnlyList<ExaltationSwap> Swaps, IReadOnlyList<SocketNote> Notes, bool HealingLeftOut)
{
    public static ExaltationAdvice None { get; } = new([], [], false);
}

/// <summary>
/// Suggests which focus exaltations to socket. The highest rank that fits is always used, and the loadout's spells decide
/// which focuses are worth a socket. Clicks, worn effects and procs can't be compared, so <see cref="ExaltationPlanner"/> only lists what fits.
/// </summary>
public static class ExaltationAdvisor
{
    /// <summary>Socket 11 only ever holds a weapon's own exaltation.</summary>
    public const int OwnSocket = 11;

    // A Failed Phylactery reduces every heal that isn't a lifetap to nothing.
    private const string NoHealingEffect = "Corruption of Life";

    private sealed record Candidate(OwnedExaltation Owned, ItemInfo Item, FocusEffect Focus, double Score);

    private sealed record Pick(int Host, Candidate Candidate);

    public static ExaltationAdvice Suggest(
        IReadOnlyList<WornItem> worn,
        IReadOnlyList<OwnedExaltation> owned,
        IReadOnlyList<int> classes,
        IReadOnlyList<LoadoutSpell> spells,
        int casterLevel,
        ItemCatalog items,
        SpellCatalog spellCatalog)
    {
        var mine = ItemInfo.Mask(classes);
        if (mine == 0 || worn.Count == 0)
        {
            return ExaltationAdvice.None;
        }

        var noHealing = BlocksHealing(worn, items);
        var focuses = new Dictionary<string, FocusEffect?>(StringComparer.OrdinalIgnoreCase);
        var candidates = new List<Candidate>();
        // This loadout's gear comes first, so its own item is named when another loadout wears a copy too.
        var pool = worn
            .Where(item => item.Exaltation(SocketKind.Focus).Length > 0)
            .Select(item => new OwnedExaltation(item.Exaltation(SocketKind.Focus), ExaltationPlace.Worn, $"Worn: {item.Name}"))
            .Concat(owned);
        foreach (var group in pool.GroupBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase))
        {
            var best = group.MinBy(entry => entry.Place switch
            {
                ExaltationPlace.Storage => 0,
                ExaltationPlace.Worn => 1,
                ExaltationPlace.MayBeAvailable => 3,
                _ => 2,
            })!;
            if (items.Find(best.Name) is { } item && FocusOf(item) is { } focus)
            {
                candidates.Add(new Candidate(best, item, focus, focus.Spa == FocusEffect.Healing && noHealing ? 0 : Score(focus)));
            }
        }

        // What each item can still take, given the exaltations in its other sockets.
        var hosts = worn.Select(item => item.HasSocket(SocketKind.Focus) ? items.Find(item.Name) : null).ToList();
        var hostClasses = worn.Select((item, index) => hosts[index] is { } host ? OpenClasses(item, host, SocketKind.Focus, mine, items) : 0).ToList();
        var current = worn.Select(item => item.Exaltation(SocketKind.Focus)).ToList();
        var currentFocus = current.Select(name => name.Length > 0 && items.Find(name) is { } item ? FocusOf(item) : null).ToList();

        var picks = new List<Pick>();
        var families = candidates.Where(candidate => candidate.Score > 0).GroupBy(candidate => candidate.Focus.Family, StringComparer.OrdinalIgnoreCase).ToList();
        // The highest rank with a place to go comes first. Lower ranks only fill sockets that are left.
        var legalRanks = families.ToDictionary(
            family => family.Key,
            family => family.Where(candidate => Enumerable.Range(0, worn.Count).Any(host => Fits(host, candidate)))
                .Select(candidate => candidate.Focus.Rank).Distinct().OrderDescending().ToList(),
            StringComparer.OrdinalIgnoreCase);
        for (var pass = 0; pass < legalRanks.Values.Select(ranks => ranks.Count).DefaultIfEmpty().Max(); pass++)
        {
            var open = families.Where(family => legalRanks[family.Key].Count > pass && !picks.Any(pick => SameFamily(pick.Candidate.Focus, family.Key)))
                .Select(family => family.Where(candidate => candidate.Focus.Rank == legalRanks[family.Key][pass]).ToList()).ToList();
            picks.AddRange(Assign(open, Enumerable.Range(0, worn.Count).Where(host => hosts[host] is not null && picks.All(pick => pick.Host != host)).ToList()));
        }

        var swaps = new List<ExaltationSwap>();
        foreach (var pick in picks.Where(pick => !SameName(current[pick.Host], pick.Candidate.Owned.Name)))
        {
            swaps.Add(Describe(pick));
        }

        for (var host = 0; host < worn.Count; host++)
        {
            if (currentFocus[host] is not { } focus || picks.Any(pick => pick.Host == host))
            {
                continue;
            }

            if (picks.FirstOrDefault(pick => SameFamily(pick.Candidate.Focus, focus.Family)) is { } better && better.Candidate.Focus.Rank > focus.Rank)
            {
                swaps.Add(new ExaltationSwap(host, SwapAction.Remove, current[host], string.Empty, focus.Name,
                    $"{focus.Name} is a weaker duplicate of {better.Candidate.Focus.Name} from {better.Candidate.Owned.Name}.", string.Empty, string.Empty, false, 0));
            }
        }

        for (var host = 0; host < worn.Count; host++)
        {
            if (worn[host].Sockets.TryGetValue(OwnSocket, out var own) && own.Length == 0
                && owned.Any(entry => entry.Place == ExaltationPlace.Storage && SameName(entry.Name, worn[host].BaseName)))
            {
                swaps.Add(new ExaltationSwap(host, SwapAction.RestoreOwn, string.Empty, worn[host].BaseName, string.Empty,
                    $"Socket {OwnSocket} is empty and this item's own exaltation is in storage.", "Exaltation storage",
                    "What this socket does isn't known.", false, -1));
            }
        }

        // Sort: most useful to the loadout's spells first, because the list is a ranking.
        return new ExaltationAdvice(
            swaps.OrderByDescending(swap => swap.Value).ToList(),
            Notes(),
            noHealing && candidates.Any(candidate => candidate.Focus.Spa == FocusEffect.Healing));

        FocusEffect? FocusOf(ItemInfo item)
        {
            foreach (var effect in item.Effects.Where(effect => effect.Kind == SocketKind.Focus))
            {
                if (!focuses.TryGetValue(effect.Name, out var focus))
                {
                    focus = FocusEffect.Find(spellCatalog, effect.Name);
                    focuses[effect.Name] = focus;
                }

                if (focus is not null)
                {
                    return focus;
                }
            }

            return null;
        }

        double Score(FocusEffect focus) => Weight(focus.Spa) * spells.Sum(spell => focus.PercentFor(spell.Spell, spell.Level, casterLevel));

        bool Fits(int host, Candidate candidate) => hosts[host] is { } item
            && (hostClasses[host] & candidate.Item.Classes & mine) != 0
            && SharesSlot(worn[host], item, candidate.Item);

        // Best total score with one focus per item and one item per focus.
        IEnumerable<Pick> Assign(List<List<Candidate>> open, List<int> free)
        {
            if (open.Count == 0 || free.Count == 0)
            {
                return [];
            }

            var top = open.Max(family => family.Max(candidate => candidate.Score));
            var options = new Candidate?[open.Count, free.Count];
            var values = new double[open.Count, free.Count];
            for (var row = 0; row < open.Count; row++)
            {
                for (var column = 0; column < free.Count; column++)
                {
                    foreach (var candidate in open[row].Where(candidate => Fits(free[column], candidate)))
                    {
                        var value = candidate.Score + top * Preference(free[column], candidate);
                        if (value > values[row, column])
                        {
                            values[row, column] = value;
                            options[row, column] = candidate;
                        }
                    }
                }
            }

            return MaxAssignment.Solve(values)
                .Select((column, row) => (column, row))
                .Where(pair => pair.column >= 0 && options[pair.row, pair.column] is not null)
                .Select(pair => new Pick(free[pair.column], options[pair.row, pair.column]!))
                .ToList();
        }

        // Small enough to settle ties only: leave things where they are, then use what is surely there and an empty socket.
        double Preference(int host, Candidate candidate)
        {
            if (SameName(current[host], candidate.Owned.Name))
            {
                return 0.01;
            }

            var value = candidate.Owned.Place switch
            {
                ExaltationPlace.Storage => 0,
                ExaltationPlace.MayBeAvailable => -0.003,
                _ => -0.001,
            };
            var kept = hostClasses[host] & mine;
            return value - (current[host].Length > 0 ? 0.002 : 0)
                - 0.0005 * int.PopCount(kept & ~candidate.Item.Classes);
        }

        ExaltationSwap Describe(Pick pick)
        {
            var focus = pick.Candidate.Focus;
            // Sort: highest rank first, because only the strongest focus of a family counts.
            var before = currentFocus.Where(entry => entry is not null && SameFamily(entry, focus.Family)).OrderByDescending(entry => entry!.Rank).FirstOrDefault();
            var affected = spells.Select(spell => focus.PercentFor(spell.Spell, spell.Level, casterLevel)).Where(percent => percent > 0).ToList();
            var why = string.Create(CultureInfo.CurrentCulture, $"{Benefit(focus.Spa, affected.Average())} on {(affected.Count == spells.Count ? $"all {spells.Count}" : $"{affected.Count}")} of this loadout's{(affected.Count == spells.Count ? string.Empty : $" {spells.Count}")} spells.");
            if (before is not null && before.Rank < focus.Rank)
            {
                why += $" Replaces {before.Name}.";
            }

            var from = current[pick.Host];
            if (currentFocus[pick.Host] is { } lost && !SameFamily(lost, focus.Family))
            {
                var cover = picks.FirstOrDefault(other => SameFamily(other.Candidate.Focus, lost.Family));
                why += cover is null
                    ? $" You lose {lost.Name}, which helps this loadout less."
                    : $" {cover.Candidate.Focus.Name} is on your {worn[cover.Host].BaseName} instead.";
            }

            var notes = new List<string>();
            if (currentFocus[pick.Host] is { } moved && !SameFamily(moved, focus.Family)
                && picks.FirstOrDefault(other => SameFamily(other.Candidate.Focus, moved.Family)) is { Candidate.Owned.Place: ExaltationPlace.MayBeAvailable } unsure)
            {
                notes.Add($"Do this only if {unsure.Candidate.Owned.Name} still has its exaltation.");
            }

            var kept = hostClasses[pick.Host] & mine;
            var left = kept & pick.Candidate.Item.Classes;
            if (left != kept)
            {
                notes.Add($"The item would then be usable by {ClassNames(left, classes)} only.");
            }

            return new ExaltationSwap(pick.Host, from.Length == 0 ? SwapAction.Add : SwapAction.Replace, from, pick.Candidate.Owned.Name, focus.Name, why,
                pick.Candidate.Owned.Where, string.Join(" ", notes), pick.Candidate.Owned.Place == ExaltationPlace.MayBeAvailable, pick.Candidate.Score);
        }

        List<SocketNote> Notes()
        {
            var notes = new List<SocketNote>();
            for (var host = 0; host < worn.Count; host++)
            {
                foreach (var kind in Enum.GetValues<SocketKind>())
                {
                    var name = worn[host].Exaltation(kind);
                    if (name.Length > 0 && items.Find(name) is { Classes: not 0 } socketed && (socketed.Classes & mine) == 0)
                    {
                        notes.Add(new SocketNote(host, kind, $"Listed for {socketed.ClassText} only. Check it in game."));
                    }
                }

                if (currentFocus[host] is not { } focus)
                {
                    continue;
                }

                // Sort: highest rank first, to name the strongest duplicate.
                var other = Enumerable.Range(0, worn.Count)
                    .Where(index => index != host && currentFocus[index] is { } entry && SameFamily(entry, focus.Family) && entry.Rank >= focus.Rank)
                    .OrderByDescending(index => currentFocus[index]!.Rank).Select(index => (int?)index).FirstOrDefault();
                if (other is int duplicate)
                {
                    notes.Add(new SocketNote(host, SocketKind.Focus,
                        currentFocus[duplicate]!.Rank > focus.Rank ? $"Weaker duplicate of {current[duplicate]}" : $"Same as {current[duplicate]}"));
                }
                else if (candidates.Where(candidate => SameFamily(candidate.Focus, focus.Family) && candidate.Focus.Rank > focus.Rank
                    && Enumerable.Range(0, worn.Count).Any(index => Fits(index, candidate))).MaxBy(candidate => candidate.Focus.Rank) is { } higher)
                {
                    var certainty = higher.Owned.Place == ExaltationPlace.MayBeAvailable ? "may be available" : "available";
                    notes.Add(new SocketNote(host, SocketKind.Focus, $"{higher.Focus.Name} {certainty}: {higher.Owned.Name}"));
                }
            }

            return notes;
        }
    }

    /// <summary>
    /// True when an exaltation can go into at least one worn item and leave it usable by one of the classes.
    /// Exaltations are shared by every loadout, so one whose worn gear isn't known is judged by its classes alone.
    /// </summary>
    public static bool FitsAny(ItemInfo exaltation, IReadOnlyList<WornItem> worn, IReadOnlyList<int> classes, ItemCatalog items)
    {
        var mine = ItemInfo.Mask(classes);
        if (mine == 0)
        {
            // Classes that aren't set can't rule anything out.
            mine = ~0;
        }

        if (worn.Count == 0)
        {
            return exaltation.Effects.Count > 0 && (exaltation.Classes & mine) != 0;
        }

        return exaltation.Effects.Count > 0 && worn.Any(item => items.Find(item.Name) is { } host
            && exaltation.Effects.Any(effect => item.HasSocket(effect.Kind) && (effect.Kind != SocketKind.Proc || ProcWorksIn(host)))
            && (host.Classes & exaltation.Classes & mine) != 0
            && SharesSlot(item, host, exaltation));
    }

    /// <summary>True when worn gear reduces ordinary healing to nothing.</summary>
    internal static bool BlocksHealing(IReadOnlyList<WornItem> worn, ItemCatalog items)
        => worn.Any(item => items.Find(item.Name)?.Effects.Any(effect => effect.Kind == SocketKind.Worn && effect.Name == NoHealingEffect) == true);

    /// <summary>A shield takes a proc, but the proc never goes off.</summary>
    internal static bool ProcWorksIn(ItemInfo host) => !host.IsShield;

    internal static bool SharesSlot(WornItem item, ItemInfo host, ItemInfo exaltation)
        => SlotKey(item.Slot) is { } slot ? exaltation.Slots.Contains(slot) : host.Slots.Intersect(exaltation.Slots).Any();

    // The classes that can still use an item, given the exaltations in its sockets other than the one to fill.
    internal static int OpenClasses(WornItem item, ItemInfo host, SocketKind fill, int mine, ItemCatalog items)
    {
        var open = host.Classes;
        foreach (var kind in Enum.GetValues<SocketKind>().Where(kind => kind != fill))
        {
            if (item.Exaltation(kind) is { Length: > 0 } name && items.Find(name) is { Classes: not 0 } socketed)
            {
                open &= socketed.Classes;
            }
        }

        // The game already accepts what is worn, so a mismatch means the item data is off. Judge by the item alone.
        return (open & mine) != 0 ? open : host.Classes;
    }

    internal static string ClassNames(int mask, IReadOnlyList<int> classes)
        => string.Join(" and ", classes.Where(index => (mask & (1 << index)) != 0).Select(index => CharacterClasses.Names[index]));

    // The export's slot name as the item data writes it. Null when the item sits in an any-slot position.
    private static string? SlotKey(string slot) => slot switch
    {
        WornItem.AnySlot => null,
        "Fingers" => "FINGER",
        _ => slot.ToUpperInvariant(),
    };

    // How much one percent of each focus is worth against the others.
    internal static double Weight(int spa) => spa switch
    {
        FocusEffect.Damage or FocusEffect.Healing => 1,
        FocusEffect.Mana => 0.8,
        FocusEffect.Haste => 0.5,
        FocusEffect.Duration => 0.4,
        FocusEffect.Range => 0.1,
        FocusEffect.Reagents => 0.03,
        _ => 0,
    };

    internal static string Benefit(int spa, double percent)
    {
        var amount = percent.ToString(percent < 10 ? "0.#" : "0", CultureInfo.CurrentCulture) + "%";
        return spa switch
        {
            FocusEffect.Damage => $"About {amount} more damage",
            FocusEffect.Healing => $"About {amount} more healing",
            FocusEffect.Mana => $"About {amount} less mana",
            FocusEffect.Haste => $"About {amount} faster casting",
            FocusEffect.Duration => $"About {amount} longer duration",
            FocusEffect.Range => $"About {amount} more range",
            _ => $"About {amount} chance to keep reagents, if used,",
        };
    }

    private static bool SameName(string left, string right) => Plain(left).Equals(Plain(right), StringComparison.OrdinalIgnoreCase);

    internal static string Plain(string name) => name.Replace('`', '\'');

    private static bool SameFamily(FocusEffect focus, string family) => focus.Family.Equals(family, StringComparison.OrdinalIgnoreCase);
}

/// <summary>Pairs rows with columns so the total value is as high as it can be (the Hungarian method).</summary>
internal static class MaxAssignment
{
    /// <summary>The column for each row, or -1. A pair worth zero or less is left out.</summary>
    public static int[] Solve(double[,] values)
    {
        var rows = values.GetLength(0);
        var columns = values.GetLength(1);
        var size = Math.Max(rows, columns);
        double Cost(int row, int column) => row < rows && column < columns ? -Math.Max(0, values[row, column]) : 0;

        var rowPotential = new double[size + 1];
        var columnPotential = new double[size + 1];
        var match = new int[size + 1];
        for (var row = 1; row <= size; row++)
        {
            var way = new int[size + 1];
            var slack = Enumerable.Repeat(double.PositiveInfinity, size + 1).ToArray();
            var used = new bool[size + 1];
            match[0] = row;
            var column = 0;
            do
            {
                used[column] = true;
                var delta = double.PositiveInfinity;
                var next = 0;
                for (var candidate = 1; candidate <= size; candidate++)
                {
                    if (used[candidate])
                    {
                        continue;
                    }

                    var reduced = Cost(match[column] - 1, candidate - 1) - rowPotential[match[column]] - columnPotential[candidate];
                    if (reduced < slack[candidate])
                    {
                        slack[candidate] = reduced;
                        way[candidate] = column;
                    }

                    if (slack[candidate] < delta)
                    {
                        delta = slack[candidate];
                        next = candidate;
                    }
                }

                for (var candidate = 0; candidate <= size; candidate++)
                {
                    if (used[candidate])
                    {
                        rowPotential[match[candidate]] += delta;
                        columnPotential[candidate] -= delta;
                    }
                    else
                    {
                        slack[candidate] -= delta;
                    }
                }

                column = next;
            }
            while (match[column] != 0);

            while (column != 0)
            {
                match[column] = match[way[column]];
                column = way[column];
            }
        }

        var result = Enumerable.Repeat(-1, rows).ToArray();
        for (var column = 1; column <= columns; column++)
        {
            var row = match[column] - 1;
            if (row < rows && values[row, column - 1] > 0)
            {
                result[row] = column - 1;
            }
        }

        return result;
    }
}
