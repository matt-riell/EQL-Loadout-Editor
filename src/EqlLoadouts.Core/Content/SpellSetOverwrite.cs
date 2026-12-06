namespace EqlLoadouts.Core.Content;

/// <summary>A spell set whose gems on disk mostly differ from the editor's copy.</summary>
public readonly record struct SpellSetSuspect(int Index, int Changed, int Spells)
{
    public bool IsOverwrite => Spells > 0 && Changed * 2 > Spells;
}

/// <summary>
/// The game can save one spell set over another. More than half of the spells the editor
/// had for that set changing is treated as an overwrite. Empty slots are not spells.
/// </summary>
public static class SpellSetOverwrite
{
    public static IReadOnlyList<SpellSetSuspect> Find(IEnumerable<SpellGemSet> editorSets, IEnumerable<SpellGemSet> diskSets)
    {
        var disk = new Dictionary<int, SpellGemSet>();
        foreach (var set in diskSets)
        {
            disk[set.Index] = set;
        }

        var suspects = new List<SpellSetSuspect>();
        foreach (var editor in editorSets)
        {
            disk.TryGetValue(editor.Index, out var onDisk);
            var suspect = Compare(editor, onDisk);
            if (suspect.IsOverwrite)
            {
                suspects.Add(suspect);
            }
        }

        return suspects;
    }

    public static SpellSetSuspect Compare(SpellGemSet editor, SpellGemSet? disk)
    {
        var spells = 0;
        var changed = 0;
        var count = Math.Min(editor.Slots.Length, 14);
        for (var slot = 0; slot < count; slot++)
        {
            if (SpellCatalog.IsEmptyGem(editor.Slots[slot]))
            {
                continue;
            }

            spells++;
            var diskSlot = disk is null || slot >= disk.Slots.Length ? null : disk.Slots[slot];
            if (!SameSpell(editor.Slots[slot], diskSlot))
            {
                changed++;
            }
        }

        return new SpellSetSuspect(editor.Index, changed, spells);
    }

    /// <summary>
    /// True when the disk set holds the same name and gems as the snapshot. Blank and empty-gem
    /// slots count as the same. A missing disk set matches only a snapshot with no name and no gems.
    /// </summary>
    public static bool Matches(SpellGemSet snapshot, SpellGemSet? disk)
    {
        if (!string.Equals(snapshot.Name.Trim(), (disk?.Name ?? string.Empty).Trim(), StringComparison.Ordinal))
        {
            return false;
        }

        var count = Math.Max(snapshot.Slots.Length, disk?.Slots.Length ?? 0);
        for (var slot = 0; slot < count; slot++)
        {
            var expected = slot < snapshot.Slots.Length ? snapshot.Slots[slot] : null;
            var actual = disk is null || slot >= disk.Slots.Length ? null : disk.Slots[slot];
            var expectedEmpty = SpellCatalog.IsEmptyGem(expected);
            var actualEmpty = SpellCatalog.IsEmptyGem(actual);
            if (expectedEmpty != actualEmpty)
            {
                return false;
            }

            if (!expectedEmpty && !string.Equals(expected!.Trim(), actual!.Trim(), StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private static bool SameSpell(string? editorSlot, string? diskSlot)
    {
        if (SpellCatalog.IsEmptyGem(diskSlot))
        {
            return false;
        }

        return string.Equals(editorSlot!.Trim(), diskSlot!.Trim(), StringComparison.Ordinal);
    }
}
