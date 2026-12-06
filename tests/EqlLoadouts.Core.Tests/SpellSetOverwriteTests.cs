using EqlLoadouts.Core.Content;

namespace EqlLoadouts.Core.Tests;

public class SpellSetOverwriteTests
{
    [Fact]
    public void Six_of_ten_gems_changed_is_an_overwrite()
    {
        var editor = Set(4, Filled(10));
        var disk = Set(4, Filled(10));
        for (var slot = 0; slot < 6; slot++)
        {
            disk.Slots[slot] = (200 + slot).ToString();
        }

        var suspect = SpellSetOverwrite.Compare(editor, disk);

        Assert.True(suspect.IsOverwrite);
        Assert.Equal(6, suspect.Changed);
        Assert.Equal(10, suspect.Spells);
    }

    [Fact]
    public void Exactly_half_the_gems_is_not_an_overwrite()
    {
        var editor = Set(4, Filled(10));
        var disk = Set(4, Filled(10));
        for (var slot = 0; slot < 5; slot++)
        {
            disk.Slots[slot] = (200 + slot).ToString();
        }

        Assert.False(SpellSetOverwrite.Compare(editor, disk).IsOverwrite);
    }

    [Fact]
    public void Two_swapped_gems_are_not_an_overwrite()
    {
        var editor = Set(1, Filled(10));
        var disk = Set(1, Filled(10));
        disk.Slots[0] = "201";
        disk.Slots[1] = "200";

        var suspect = SpellSetOverwrite.Compare(editor, disk);

        Assert.False(suspect.IsOverwrite);
        Assert.Equal(2, suspect.Changed);
    }

    [Fact]
    public void A_cleared_gem_counts_as_changed()
    {
        var editor = Set(2, Filled(2));
        var disk = Set(2, Filled(2));
        disk.Slots[0] = "-1";

        var suspect = SpellSetOverwrite.Compare(editor, disk);

        Assert.Equal(1, suspect.Changed);
        Assert.False(suspect.IsOverwrite);
    }

    [Fact]
    public void An_empty_editor_set_is_skipped()
    {
        var editor = Set(3, "-1", "-1", "");
        var disk = Set(3, Filled(8));

        var found = SpellSetOverwrite.Find([editor], [disk]);

        Assert.Empty(found);
    }

    [Fact]
    public void A_missing_disk_set_overwrites_every_spell()
    {
        var editor = Set(8, Filled(4));

        var found = SpellSetOverwrite.Find([editor], []);

        var suspect = Assert.Single(found);
        Assert.Equal(8, suspect.Index);
        Assert.Equal(4, suspect.Changed);
        Assert.Equal(4, suspect.Spells);
    }

    [Fact]
    public void Empty_slots_are_not_part_of_the_spell_count()
    {
        var editor = Set(5, "10", "-1", "11", "", "12");
        var disk = Set(5, "10", "99", "11", "98", "12");

        var suspect = SpellSetOverwrite.Compare(editor, disk);

        Assert.Equal(3, suspect.Spells);
        Assert.Equal(0, suspect.Changed);
        Assert.False(suspect.IsOverwrite);
    }

    [Fact]
    public void Matches_when_name_and_gems_are_the_same()
    {
        var snapshot = Set(2, " 10", "-1", "11");
        var disk = Set(2, "10 ", "", "11");

        Assert.True(SpellSetOverwrite.Matches(snapshot, disk));
    }

    [Fact]
    public void Does_not_match_when_one_gem_differs()
    {
        var snapshot = Set(2, Filled(10));
        var disk = Set(2, Filled(10));
        disk.Slots[9] = "999";

        Assert.False(SpellSetOverwrite.Matches(snapshot, disk));
    }

    [Fact]
    public void Does_not_match_when_disk_fills_an_empty_slot()
    {
        var snapshot = Set(2, "10", "-1");
        var disk = Set(2, "10", "11");

        Assert.False(SpellSetOverwrite.Matches(snapshot, disk));
    }

    [Fact]
    public void Does_not_match_when_the_name_differs()
    {
        var snapshot = Set(2, Filled(4));
        var disk = Set(2, Filled(4));
        disk.Name = "Other";

        Assert.False(SpellSetOverwrite.Matches(snapshot, disk));
    }

    [Fact]
    public void A_missing_disk_set_matches_only_an_empty_unnamed_snapshot()
    {
        Assert.False(SpellSetOverwrite.Matches(Set(2, Filled(1)), null));
        Assert.True(SpellSetOverwrite.Matches(new SpellGemSet(2), null));
    }

    private static SpellGemSet Set(int index, params string[] slots)
    {
        var set = new SpellGemSet(index) { Name = "Set" };
        for (var slot = 0; slot < slots.Length && slot < set.Slots.Length; slot++)
        {
            set.Slots[slot] = slots[slot];
        }

        return set;
    }

    private static string[] Filled(int count)
    {
        var slots = new string[count];
        for (var slot = 0; slot < count; slot++)
        {
            slots[slot] = (100 + slot).ToString();
        }

        return slots;
    }
}
