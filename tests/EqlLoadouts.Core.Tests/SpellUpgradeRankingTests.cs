using System.Globalization;
using EqlLoadouts.Core.Content;

namespace EqlLoadouts.Core.Tests;

public class SpellUpgradeRankingTests
{
    private const int Shaman = 9;

    [Fact]
    public void A_gain_under_five_percent_is_not_offered()
    {
        var current = Nuke(1, "Bolt", 100, line: 1);
        var slight = Nuke(2, "Blast", 103, line: 2);
        var clear = Nuke(3, "Burst", 110, line: 3);

        Assert.Empty(SpellUpgrades.Find([current], [current, slight], [Shaman], 50, _ => 0));
        Assert.Equal(3, Assert.Single(SpellUpgrades.Find([current], [current, slight, clear], [Shaman], 50, _ => 0)).Spell.Id);
    }

    [Fact]
    public void The_minimum_gain_can_be_changed()
    {
        var current = Nuke(1, "Bolt", 100, line: 1);
        var slight = Nuke(2, "Blast", 103, line: 2);
        var clear = Nuke(3, "Burst", 110, line: 3);

        Assert.Equal(2, Assert.Single(SpellUpgrades.Find([current], [current, slight], [Shaman], 50, _ => 0, minimumGain: 1.02)).Spell.Id);
        Assert.Empty(SpellUpgrades.Find([current], [current, clear], [Shaman], 50, _ => 0, minimumGain: 1.15));
    }

    [Fact]
    public void A_zero_minimum_still_needs_a_real_improvement()
    {
        var current = Nuke(1, "Bolt", 100, line: 1);
        var same = Nuke(2, "Blast", 100, line: 2);
        var buff = Buff(3, "Strength I", line: 5, level: 30, "1|4|25|0|100|0");
        var sameBuff = Buff(4, "Strength II", line: 5, level: 40, "1|4|25|0|100|0");

        Assert.Empty(SpellUpgrades.Find([current], [current, same], [Shaman], 50, _ => 0, minimumGain: 1));
        Assert.Empty(SpellUpgrades.Find([buff], [buff, sameBuff], [Shaman], 50, _ => 0, minimumGain: 1));
    }

    [Fact]
    public void Equal_scores_go_to_the_higher_level_then_the_lower_id()
    {
        var current = Nuke(1, "Bolt", 100, line: 1);
        var lower = Nuke(2, "Blast", 200, line: 2, level: 45);
        var higher = Nuke(9, "Burst", 200, line: 3, level: 47);
        var sameLevel = Nuke(5, "Flare", 200, line: 4, level: 47);

        Assert.Equal(9, Assert.Single(SpellUpgrades.Find([current], [current, lower, higher], [Shaman], 50, _ => 0)).Spell.Id);
        Assert.Equal(5, Assert.Single(SpellUpgrades.Find([current], [current, higher, sameLevel], [Shaman], 50, _ => 0)).Spell.Id);
        Assert.Equal(5, Assert.Single(SpellUpgrades.Find([current], [current, sameLevel, higher], [Shaman], 50, _ => 0)).Spell.Id);
    }

    [Fact]
    public void A_stronger_nuke_that_drops_the_stun_is_not_an_upgrade()
    {
        var stun = Nuke(1, "Stunning Bolt", 100, line: 7, level: 40, extra: "2|21|1000|0|100|0");
        var plain = Nuke(2, "Big Bolt", 300, line: 7, level: 45);
        var stunning = Nuke(3, "Stunning Blast", 300, line: 7, level: 45, extra: "2|21|1000|0|100|0");

        Assert.Empty(SpellUpgrades.Find([stun], [stun, plain], [Shaman], 50, _ => 0));
        Assert.Equal(3, Assert.Single(SpellUpgrades.Find([stun], [stun, plain, stunning], [Shaman], 50, _ => 0)).Spell.Id);
    }

    [Fact]
    public void One_spell_goes_to_the_gem_that_gains_most_and_the_other_gem_takes_its_next_choice()
    {
        var weak = Nuke(1, "Bolt", 100, line: 1);
        var middling = Nuke(2, "Blast", 150, line: 2);
        var best = Nuke(3, "Burst", 300, line: 3);

        var only = Assert.Single(SpellUpgrades.Find([weak, middling], [weak, middling, best], [Shaman], 50, _ => 0));
        Assert.Equal(1, only.GemNumber);
        Assert.Equal(3, only.Spell.Id);

        var second = Nuke(4, "Flare", 250, line: 4);
        var both = SpellUpgrades.Find([weak, middling], [weak, middling, best, second], [Shaman], 50, _ => 0);
        Assert.Equal(2, both.Count);
        Assert.Equal((1, 3), (both[0].GemNumber, both[0].Spell.Id));
        Assert.Equal((2, 4), (both[1].GemNumber, both[1].Spell.Id));
    }

    [Fact]
    public void A_later_buff_with_more_strength_is_an_upgrade_and_reports_how_much()
    {
        var current = Buff(1, "Strength I", line: 5, level: 30, "1|4|25|0|100|0");
        var stronger = Buff(2, "Strength II", line: 5, level: 40, "1|4|40|0|100|0");

        var upgrade = Assert.Single(SpellUpgrades.Find([current], [current, stronger], [Shaman], 50, _ => 0));

        Assert.Equal(2, upgrade.Spell.Id);
        Assert.Equal(SpellUpgrades.Measure.Strength, upgrade.Gain.Measure);
        Assert.Equal(Math.Sqrt(40d / 25), upgrade.Gain.Ratio, 4);
        Assert.Equal("+26% stronger", SpellUpgrades.Describe(upgrade.Gain, SpellScale.Kind.Buff));
    }

    [Fact]
    public void A_later_buff_that_is_weaker_or_shorter_is_not_an_upgrade()
    {
        var current = Buff(1, "Strength I", line: 5, level: 30, "1|4|25|0|100|0");
        var weaker = Buff(2, "Strength II", line: 5, level: 40, "1|4|20|0|100|0");
        var shorter = Buff(3, "Strength III", line: 5, level: 45, "1|4|40|0|100|0", duration: 50);

        Assert.Empty(SpellUpgrades.Find([current], [current, weaker], [Shaman], 50, _ => 0));
        Assert.Empty(SpellUpgrades.Find([current], [current, shorter], [Shaman], 50, _ => 0));
    }

    [Fact]
    public void A_later_buff_that_only_adds_an_effect_is_still_an_upgrade()
    {
        var current = Buff(1, "Strength I", line: 5, level: 30, "1|4|25|0|100|0");
        var more = Buff(2, "Might", line: 5, level: 40, "1|4|25|0|100|0$2|5|10|0|100|0");

        var upgrade = Assert.Single(SpellUpgrades.Find([current], [current, more], [Shaman], 50, _ => 0));

        Assert.True(upgrade.Gain.AddsEffects);
        Assert.Equal("Adds effects", SpellUpgrades.Describe(upgrade.Gain, SpellScale.Kind.Buff));
    }

    [Fact]
    public void A_similar_buff_from_another_line_must_share_the_subcategory()
    {
        var current = Buff(1, "Strength I", line: 5, level: 30, "1|4|25|0|100|0");
        var other = Buff(2, "Might", line: 6, level: 40, "1|4|25|0|100|0$2|5|10|0|100|0");
        var elsewhere = Buff(3, "Vigor", line: 8, level: 40, "1|4|25|0|100|0$2|5|10|0|100|0", subcategory: 21);

        Assert.Equal(2, Assert.Single(SpellUpgrades.Find([current], [current, other], [Shaman], 50, _ => 0)).Spell.Id);
        Assert.Empty(SpellUpgrades.Find([current], [current, elsewhere], [Shaman], 50, _ => 0));
    }

    [Fact]
    public void A_spell_with_nothing_to_measure_takes_the_later_one_in_its_line()
    {
        var current = Utility(1, "Gate", line: 3, level: 20);
        var later = Utility(2, "Greater Gate", line: 3, level: 40);

        var upgrade = Assert.Single(SpellUpgrades.Find([current], [current, later], [Shaman], 50, _ => 0));

        Assert.Equal(SpellUpgrades.Measure.Level, upgrade.Gain.Measure);
        Assert.Equal("Later in this spell line", SpellUpgrades.Describe(upgrade.Gain, SpellScale.Kind.Utility));
    }

    [Fact]
    public void The_card_text_names_the_output_and_mana_changes()
    {
        var gain = new SpellUpgrades.UpgradeGain(SpellUpgrades.Measure.Score, 1.1, 0.18, 0.06, false);

        Assert.Equal("+18% DPS, +6% MPS", SpellUpgrades.Describe(gain, SpellScale.Kind.Nuke));
        Assert.Equal("+18% HPS, +6% MPS", SpellUpgrades.Describe(gain, SpellScale.Kind.Heal));
        Assert.Equal("+18% DPS, -10% MPS, adds effects", SpellUpgrades.Describe(gain with { Mana = -0.1, AddsEffects = true }, SpellScale.Kind.Dot));
        Assert.Equal("Adds effects", SpellUpgrades.Describe(new SpellUpgrades.UpgradeGain(SpellUpgrades.Measure.Strength, 1.003, null, null, true), SpellScale.Kind.Buff));
    }

    [Fact]
    public void The_spellbook_export_reads_level_and_name_lines()
    {
        var book = SpellbookExport.Parse(["1\tMinor Healing", "12\tSpirit of Wolf", "not a spell", "\tNo Level", ""], DateTime.MinValue);

        Assert.Equal(2, book.Count);
        Assert.True(book.Has("minor healing"));
        Assert.True(book.Has("Spirit of Wolf"));
        Assert.False(book.Has("No Level"));
    }

    /// <summary>
    /// After Rulers of Kunark a real NEC export has 1,167 lines, with levels up to 65 and 781 lines at level 255.
    /// This book is several times larger, read from a file, with every spell kept and no cap on size or level.
    /// </summary>
    [Fact]
    public void A_large_spellbook_export_is_read_whole()
    {
        string[] real =
        [
            "1\tBurst of Flame",
            "1\tCavorting Bones",
            "51\tDread of Night",
            "51\tEnsnare",
            "255\tZephyr: Toxxulia",
            "255\tZephyr: West Commons",
        ];
        var generated = Enumerable.Range(1, 5000)
            .Select(index => string.Create(CultureInfo.InvariantCulture, $"{(index % 10 == 0 ? 255 : 1 + (index % 65))}\tSpell {index:D4}"));
        var lines = real.Concat(generated).Concat(["60\tSpell 0001", "60\tBURST OF FLAME"]).ToArray();
        var folder = Path.Combine(Path.GetTempPath(), "eql-spellbook-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllLines(Path.Combine(folder, "Lodark_rivervale-NEC-Spellbook.txt"), lines);

            var book = SpellbookExport.TryLoad(folder, "Lodark", "rivervale");

            Assert.NotNull(book);
            Assert.Equal(5006, book.Count);
            Assert.True(book.Has("Burst of Flame"));
            Assert.True(book.Has("Dread of Night"));
            Assert.True(book.Has("Zephyr: West Commons"));
            Assert.True(book.Has("Spell 0001"));
            Assert.True(book.Has("Spell 5000"));
            Assert.False(book.Has("Spell 5001"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Every_class_export_for_the_character_counts_and_other_characters_do_not()
    {
        var folder = Path.Combine(Path.GetTempPath(), "eql-spellbook-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllLines(Path.Combine(folder, "Zenator_rivervale-SHM-Spellbook.txt"), ["1\tMinor Healing"]);
            File.WriteAllLines(Path.Combine(folder, "Zenator_rivervale-NEC-Spellbook.txt"), ["1\tLifetap"]);
            File.WriteAllLines(Path.Combine(folder, "Zenatorx_rivervale-SHM-Spellbook.txt"), ["1\tGate"]);
            File.WriteAllLines(Path.Combine(folder, "Zenator_other-SHM-Spellbook.txt"), ["1\tBurst of Flame"]);

            var book = SpellbookExport.TryLoad(folder, "Zenator", "rivervale");

            Assert.NotNull(book);
            Assert.True(book.Has("Minor Healing"));
            Assert.True(book.Has("Lifetap"));
            Assert.False(book.Has("Gate"));
            Assert.False(book.Has("Burst of Flame"));
            Assert.Null(SpellbookExport.TryLoad(folder, "Nobody", "rivervale"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void A_buff_whose_proc_is_weaker_is_not_an_upgrade_even_if_it_lasts_longer_and_adds_stats()
    {
        var maw = Nuke(100, "Maw", 154, line: 90);
        var tap = Nuke(101, "Tap", 25, line: 91);
        var current = Buff(1, "Spirit of the Cat", line: 5, level: 30, "1|85|100|400|100|0", duration: 10);
        var wolf = Buff(2, "Boon of the Wolf", line: 6, level: 40, "1|85|101|0|100|0$2|2|30|0|100|0$3|5|100|0|100|0", duration: 50);

        Assert.Empty(SpellUpgrades.Find([current], [current, wolf], [Shaman], 50, _ => 0, lookup: Lookup(maw, tap)));
    }

    [Fact]
    public void A_buff_with_a_stronger_proc_is_an_upgrade_by_the_proc_value()
    {
        var maw = Nuke(100, "Maw", 154, line: 90);
        var fang = Nuke(102, "Fang", 300, line: 92);
        var current = Buff(1, "Spirit of the Cat", line: 5, level: 30, "1|85|100|400|100|0");
        var stronger = Buff(2, "Spirit of the Lion", line: 5, level: 40, "1|85|102|400|100|0");

        var upgrade = Assert.Single(SpellUpgrades.Find([current], [current, stronger], [Shaman], 50, _ => 0, lookup: Lookup(maw, fang)));

        Assert.Equal(SpellUpgrades.Measure.Strength, upgrade.Gain.Measure);
        Assert.Equal(Math.Sqrt(300d / 154), upgrade.Gain.Ratio, 4);
    }

    [Fact]
    public void A_proc_to_a_different_spell_that_cannot_be_measured_is_a_tradeoff()
    {
        var current = Buff(1, "Spirit of the Cat", line: 5, level: 30, "1|85|100|0|100|0");
        var other = Buff(2, "Spirit of the Owl", line: 5, level: 40, "1|85|103|0|100|0$2|4|10|0|100|0");

        Assert.Empty(SpellUpgrades.Find([current], [current, other], [Shaman], 50, _ => 0));
    }

    [Fact]
    public void A_buff_that_only_lasts_longer_is_not_stronger()
    {
        var current = Buff(1, "Strength I", line: 5, level: 30, "1|4|25|0|100|0", duration: 20);
        var sameLine = Buff(2, "Strength II", line: 5, level: 40, "1|4|25|0|100|0", duration: 100);
        var otherLine = Buff(3, "Brawn", line: 6, level: 40, "1|4|25|0|100|0", duration: 100);

        var upgrade = Assert.Single(SpellUpgrades.Find([current], [current, sameLine], [Shaman], 50, _ => 0));
        Assert.Equal(SpellUpgrades.Measure.Level, upgrade.Gain.Measure);
        Assert.Empty(SpellUpgrades.Find([current], [current, otherLine], [Shaman], 50, _ => 0));
    }

    [Fact]
    public void Duration_counts_toward_the_gain_once_an_effect_is_stronger()
    {
        var current = Buff(1, "Strength I", line: 5, level: 30, "1|4|25|0|100|0", duration: 20);
        var better = Buff(2, "Strength II", line: 5, level: 40, "1|4|40|0|100|0", duration: 40);

        var upgrade = Assert.Single(SpellUpgrades.Find([current], [current, better], [Shaman], 50, _ => 0));

        Assert.True(upgrade.Gain.Ratio > 40d / 25);
    }

    [Fact]
    public void A_buff_that_adds_an_illusion_is_not_an_upgrade()
    {
        var current = Buff(1, "Strength I", line: 5, level: 30, "1|4|25|0|100|0");
        var werewolf = Buff(2, "Feral Strength", line: 5, level: 40, "1|4|40|0|100|0$2|58|14|0|100|0");

        Assert.Empty(SpellUpgrades.Find([current], [current, werewolf], [Shaman], 50, _ => 0));
    }

    private static Func<int, SpellInfo?> Lookup(params SpellInfo[] spells)
        => id => spells.FirstOrDefault(spell => spell.Id == id);

    private static SpellInfo Nuke(int id, string name, int damage, int line, int level = 40, string extra = "")
    {
        var effects = "1|0|-" + damage.ToString(CultureInfo.InvariantCulture) + "|0|100|0";
        if (extra.Length > 0)
        {
            effects += "$" + extra;
        }

        return new SpellInfo(
            id,
            name,
            Levels(level),
            category: 25,
            spellLineId: line,
            goodEffect: 0,
            casting: new SpellCasting(10, 1000, 0, 0, 200, 0, 2, 5, 0, 0, effects, 0));
    }

    private static SpellInfo Buff(int id, string name, int line, int level, string effects, int duration = 100, int subcategory = 20)
        => new(
            id,
            name,
            Levels(level),
            category: 10,
            subcategory: subcategory,
            durationFormula: 3,
            duration: duration,
            spellLineId: line,
            goodEffect: 1,
            casting: new SpellCasting(20, 2000, 1500, 0, 100, 0, 0, 5, 0, 0, effects, 0));

    private static SpellInfo Utility(int id, string name, int line, int level)
        => new(
            id,
            name,
            Levels(level),
            category: 30,
            spellLineId: line,
            goodEffect: 1,
            casting: new SpellCasting(20, 5000, 1500, 0, 0, 0, 0, 6, 0, 0, "1|83|1|0|100|0", 0));

    private static byte[] Levels(int level)
    {
        var levels = Enumerable.Repeat((byte)255, 16).ToArray();
        levels[Shaman] = (byte)level;
        return levels;
    }
}
