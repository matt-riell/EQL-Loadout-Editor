using EqlLoadouts.Core.Content;
using EqlLoadouts.Core.Ini;

namespace EqlLoadouts.Core.Tests;

/// <summary>
/// Skill 21 is Dragon Punch, which the game names Tail Rake for an Iksar. The editor learns the race from /who lines,
/// including an alias's, and keeps the default name until a /who has shown one.
/// </summary>
public class TailRakeTests
{
    /// <summary>A real /who line from the alias Lodark's log. The zone's short name is also in parentheses.</summary>
    private const string LodarkWho = "[Fri Dec 11 09:09:39 2026] [52 RNG/SHM/NEC] Lodark (Iksar)  ZONE: Cabilis (cabeast)  ";

    private static IniSection DragonPunchBar(string label = "")
        => IniDocument.Parse(
            "[HotButtons]\r\n" +
            $"Page1Button1=J21,@-1,0000000000000000,0,{label},\r\n" +
            "Page1Button2=J22,@-1,0000000000000000,0,,\r\n").Find("HotButtons")!;

    [Fact]
    public void A_who_line_gives_the_race_after_the_name()
    {
        var sightings = WhoLog.Parse([LodarkWho], "Lodark");

        Assert.Equal("Iksar", Assert.Single(sightings).Race);
        Assert.Equal("Iksar", WhoLog.RaceFor(sightings));
    }

    [Fact]
    public void A_two_word_race_is_read_whole()
    {
        var sightings = WhoLog.Parse(["[Fri Dec 11 09:09:39 2026] [20 WAR] Someone (Dark Elf)  ZONE: Neriak"], "Someone");

        Assert.Equal("Dark Elf", WhoLog.RaceFor(sightings));
    }

    [Fact]
    public void A_who_line_without_a_race_leaves_it_unknown()
    {
        var sightings = WhoLog.Parse(["[Fri Dec 11 09:09:39 2026] [52 RNG/SHM/NEC] Lodark  ZONE: Cabilis (cabeast)  "], "Lodark");

        Assert.Equal(52, Assert.Single(sightings).Level);
        Assert.Null(sightings[0].Race);
        Assert.Null(WhoLog.RaceFor(sightings));
    }

    [Fact]
    public void The_newest_who_with_a_race_wins()
    {
        var sightings = WhoLog.Parse(
        [
            "[Sat Oct 03 09:04:40 2026] [50 ROG/SHM/ENC] Zenator (Human)  ZONE: Qeynos",
            "[Fri Dec 11 09:09:39 2026] [52 RNG/SHM/NEC] Zenator (Iksar)  ZONE: Cabilis (cabeast)  ",
            "[Sat Dec 12 10:00:00 2026] [52 RNG/SHM/NEC] Zenator  ZONE: Cabilis (cabeast)  ",
        ], "Zenator");

        Assert.Equal("Iksar", WhoLog.RaceFor(sightings));
    }

    [Fact]
    public void An_alias_who_gives_the_characters_race()
    {
        var zenator = WhoLog.Parse(["[Sat Oct 03 09:04:40 2026] [50 ROG/SHM/ENC] Zenator (Human)  ZONE: Qeynos"], "Zenator");
        var lodark = WhoLog.Parse([LodarkWho], "Lodark");

        var merged = WhoLog.Merge(zenator, lodark);

        Assert.Equal("Iksar", WhoLog.RaceFor(merged));
    }

    [Fact]
    public void Merging_keeps_the_race_of_the_newer_sighting()
    {
        var older = WhoLog.Parse(["[Fri Dec 11 09:09:39 2026] [52 RNG/SHM/NEC] Zenator (Human)  ZONE: Qeynos"], "Zenator");
        var newer = WhoLog.Parse(["[Sat Dec 12 09:09:39 2026] [52 RNG/SHM/NEC] Zenator (Iksar)  ZONE: Cabilis"], "Zenator");

        var merged = WhoLog.Merge(older, newer);

        Assert.Equal("Iksar", Assert.Single(merged).Race);
        Assert.Equal(2, merged[0].Count);
    }

    [Theory]
    [InlineData("Iksar", "Tail Rake")]
    [InlineData("iksar", "Tail Rake")]
    [InlineData("Human", "Dragon Punch")]
    [InlineData(null, "Dragon Punch")]
    public void Skill_21_is_named_by_race(string? race, string expected)
    {
        Assert.Equal(expected, AbilityNames.Skill(AbilityNames.DragonPunch, race));
    }

    [Fact]
    public void Other_skills_keep_their_names_for_an_Iksar()
    {
        Assert.Equal("Dual Wield", AbilityNames.Skill(22, "Iksar"));
        Assert.Equal("Eagle Strike", AbilityNames.Skill(23, "Iksar"));
        Assert.Equal("Awareness", AbilityNames.Skill(101, "Iksar"));
    }

    [Fact]
    public void An_Iksar_hotbar_button_reads_Tail_Rake()
    {
        var faces = HotButtonText.ReadPage(DragonPunchBar(), socials: null, page: 1, race: "Iksar");

        Assert.Equal("Tail Rake", faces[0].Text);
        Assert.Equal("Dual Wield", faces[1].Text);
    }

    [Fact]
    public void With_no_race_known_the_button_keeps_Dragon_Punch()
    {
        var faces = HotButtonText.ReadPage(DragonPunchBar(), socials: null, page: 1);

        Assert.Equal("Dragon Punch", faces[0].Text);
    }

    [Fact]
    public void A_label_the_player_typed_still_wins()
    {
        var faces = HotButtonText.ReadPage(DragonPunchBar("Punch!"), socials: null, page: 1, race: "Iksar");

        Assert.Equal("Punch!", faces[0].Text);
    }
}
