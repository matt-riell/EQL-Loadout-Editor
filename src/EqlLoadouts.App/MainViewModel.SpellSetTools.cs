using System.Globalization;
using EqlLoadouts.App.Models;
using EqlLoadouts.Core.Content;
using EqlLoadouts.Core.Ini;
using EqlLoadouts.Core.Loadouts;

namespace EqlLoadouts.App;

/// <summary>Upgrade every gem in a set, duplicate a set under a new name, and copy a set to the destination loadout.</summary>
public partial class MainViewModel
{
    /// <summary>The selected set has at least one gem with an Upgrade.</summary>
    public bool CanUpgradeAll => _selectedSpellSet is { } row && PlannedUpgrades(row).Count > 0;

    public string UpgradeAllTip => _selectedSpellSet is { } row && PlannedUpgrades(row) is { Count: > 0 } planned
        ? string.Create(CultureInfo.InvariantCulture, $"Put the Upgrade spell on {planned.Count} gem(s) in this set. Undo reverts all of them.")
        : "No gem in the selected set has an Upgrade.";

    public bool CanDuplicateSpellSet => _selectedSpellSet is not null;

    /// <summary>A single destination loadout other than the source is chosen, so a set can be copied there.</summary>
    public bool CanCopySpellSetToDestination
        => _selectedSpellSet is not null
            && !IsAll
            && DestinationLoadout is { } destination
            && SourceLoadout is { } source
            && !DestinationSet.SameLoadout(source, destination)
            && _destCharacter is not null;

    public string CopySpellSetTip => DestinationLoadout is { } destination && CanCopySpellSetToDestination
        ? $"Copy the selected spell set into {Describe(destination)} at its next free set number. Save to write the file."
        : "Choose a single destination loadout other than the source to copy a spell set there.";

    /// <summary>Lists the upgrade to make for each gem, skipping a spell the set already has or would get twice.</summary>
    private static Dictionary<int, string> PlannedUpgrades(SpellRow row)
    {
        var present = new HashSet<string>(row.Gems.Where(gem => !gem.IsEmpty).Select(gem => gem.Value.Trim()), StringComparer.Ordinal);
        var planned = new Dictionary<int, string>();
        foreach (var gem in row.Gems)
        {
            if (gem.Upgrade is not SuggestedGemFace { SpellId: >= 0 } face)
            {
                continue;
            }

            var id = face.SpellId.ToString(CultureInfo.InvariantCulture);
            if (present.Add(id))
            {
                planned[gem.Number] = id;
            }
        }

        return planned;
    }

    public void UpgradeAllGems()
    {
        if (SpellSetsStayOnTheEditedLoadout() || !EnsureContentClasses() || _selectedSpellSet is not { } row)
        {
            return;
        }

        var planned = PlannedUpgrades(row);
        if (planned.Count == 0)
        {
            Status = "No gem in this set has an Upgrade.";
            return;
        }

        if (_hoveredUpgrade is { } hovered)
        {
            ClearUpgradeHover(hovered);
        }

        var slots = row.Gems.Select(gem => planned.TryGetValue(gem.Number, out var id) ? id : gem.Value).ToList();
        row.AssignSpells(row.Name, slots);
        Status = string.Create(
            CultureInfo.InvariantCulture,
            $"Upgraded {planned.Count} gem(s) in {SetLabel(row.Index, row.Name)}. Undo reverts them together.");
    }

    /// <summary>Copies the selected set to the next free set number in the same loadout, under a new name.</summary>
    public bool DuplicateSelectedSpellSet(string name)
    {
        if (SpellSetsStayOnTheEditedLoadout() || !EnsureContentClasses() || _selectedSpellSet is not { } row)
        {
            return false;
        }

        var title = CleanSetName(name);
        var section = MutableSpellSection();
        if (title.Length == 0 || section is null)
        {
            return false;
        }

        var sets = SpellGems.Read(section);
        var index = SpellWindows.NextFreeIndex(sets);
        if (index == 0)
        {
            Status = "All 60 spell sets are already listed, named, or have gems.";
            return false;
        }

        SpellGems.WriteSet(section, CopyOf(row, index, title));
        if (!FinishSpellBookEdit(string.Create(CultureInfo.InvariantCulture, $"copy spell set {row.Index} to {index}")))
        {
            return false;
        }

        SelectedSpellSet = SpellRows.FirstOrDefault(set => set.Index == index) ?? SelectedSpellSet;
        Status = $"Copied {SetLabel(row.Index, row.Name)} to set {index.ToString(CultureInfo.InvariantCulture)}, {title}. Save to write the file.";
        return true;
    }

    /// <summary>Copies the selected set into the destination loadout at its next free set number.</summary>
    public bool CopySelectedSpellSetToDestination()
    {
        if (!CanCopySpellSetToDestination || _selectedSpellSet is not { } row || DestinationLoadout is not { } destination)
        {
            Status = CopySpellSetTip;
            return false;
        }

        var document = Document(editingDestination: true, LoadoutFileKind.Character);
        if (document is null)
        {
            return false;
        }

        var section = document.Find("SpellLoadouts");
        if (section is null)
        {
            section = new IniSection("SpellLoadouts");
            document.Sections.Add(section);
        }

        var index = SpellWindows.NextFreeIndex(SpellGems.Read(section));
        if (index == 0)
        {
            Status = $"{Describe(destination)} already uses all 60 spell sets.";
            return false;
        }

        SpellGems.WriteSet(section, CopyOf(row, index, row.Name));
        if (!MarkEdited(string.Create(CultureInfo.InvariantCulture, $"copy spell set {row.Index} to the destination"), selectedSection: false))
        {
            return false;
        }

        Status = $"Copied {SetLabel(row.Index, row.Name)} into {Describe(destination)} as set {index.ToString(CultureInfo.InvariantCulture)}. Save to write the file.";
        return true;
    }

    private void RaiseSpellSetTools()
    {
        Raise(nameof(CanUpgradeAll));
        Raise(nameof(UpgradeAllTip));
        Raise(nameof(CanDuplicateSpellSet));
        Raise(nameof(CanCopySpellSetToDestination));
        Raise(nameof(CopySpellSetTip));
    }

    private static SpellGemSet CopyOf(SpellRow row, int index, string name)
    {
        var copy = new SpellGemSet(index) { InUse = "1", Name = name };
        for (var slot = 0; slot < copy.Slots.Length && slot < row.Gems.Count; slot++)
        {
            var value = row.Gems[slot].Value;
            copy.Slots[slot] = SpellCatalog.IsEmptyGem(value) ? "-1" : value.Trim();
        }

        return copy;
    }

    private static string CleanSetName(string name)
    {
        var title = name.Trim();
        return title.Length > 40 ? title[..40] : title;
    }

    private static string SetLabel(int index, string name)
        => name.Length > 0
            ? $"\"{name}\""
            : string.Create(CultureInfo.InvariantCulture, $"spell set {index}");
}
