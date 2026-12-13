using EqlLoadouts.Core.Content;
using EqlLoadouts.Core.Ini;

namespace EqlLoadouts.Core.Tests;

/// <summary>
/// Skill 21 is Dragon Punch, which the game names Tail Rake for an Iksar. Each loadout has its own race, as it has its
/// own classes, so the race comes from the /who lines with the loadout's classes, under the character's name or an
/// alias's. /who shows an illusion's race, so only the 16 playable races count. The lines are real, from Zenator's and
/// Lodark's rivervale logs.
/// </summary>
public class TailRakeTests
{
    private const string LodarkIksar = "[Fri Dec 11 09:09:39 2026] [52 RNG/SHM/NEC] Lodark (Iksar)  ZONE: Cabilis (cabeast)  ";
    private const string ZenatorHighElf = "[Sun Dec 13 12:17:58 2026] [50 PAL/MNK/ENC] Zenator (High Elf) <Static> ZONE: Cabilis (cabeast)  ";
    private const string ZenatorIksar = "[Sat Dec 12 12:18:55 2026] [52 RNG/SHM/NEC] Zenator (Iksar) <Static> ZONE: Cabilis (cabeast)  ";

    private static readonly int[] RngShmNec = [.. CharacterClasses.Parse("RNG/SHM/NEC")];
    private static readonly int[] PalMnkEnc = [.. CharacterClasses.Parse("PAL/MNK/ENC")];
    private static readonly int[] PalWizEnc = [.. CharacterClasses.Parse("PAL/WIZ/ENC")];

    private static IniSection DragonPunchBar(string label = "")
        => IniDocument.Parse(
            "[HotButtons]\r\n" +
            $"Page1Button1=J21,@-1,0000000000000000,0,{label},\r\n" +
            "Page1Button2=J22,@-1,0000000000000000,0,,\r\n").Find("HotButtons")!;

    [Fact]
    public void A_who_line_gives_the_race_after_the_name()
    {
        var sightings = WhoLog.Parse([LodarkIksar], "Lodark");

        Assert.Equal("Iksar", Assert.Single(sightings).Race);
        Assert.Equal("Iksar", WhoLog.RaceFor(sightings, RngShmNec));
    }

    [Fact]
    public void Each_loadout_has_its_own_race()
    {
        var sightings = WhoLog.Parse([ZenatorIksar, ZenatorHighElf], "Zenator");

        Assert.Equal("Iksar", WhoLog.RaceFor(sightings, RngShmNec));
        Assert.Equal("High Elf", WhoLog.RaceFor(sightings, PalMnkEnc));
        Assert.Null(WhoLog.RaceFor(sightings, PalWizEnc));
        Assert.Null(WhoLog.RaceFor(sightings, []));
    }

    [Fact]
    public void The_classes_may_be_in_any_order()
    {
        var sightings = WhoLog.Parse([ZenatorHighElf], "Zenator");

        Assert.Equal("High Elf", WhoLog.RaceFor(sightings, [.. CharacterClasses.Parse("ENC/PAL/MNK")]));
    }

    [Fact]
    public void Every_playable_race_is_kept()
    {
        Assert.Equal(16, WhoLog.PlayableRaces.Count);
        foreach (var race in WhoLog.PlayableRaces)
        {
            var sightings = WhoLog.Parse([$"[Sun Dec 13 12:17:58 2026] [50 PAL/MNK/ENC] Zenator ({race}) <Static> ZONE: Cabilis"], "Zenator");

            Assert.Equal(race, WhoLog.RaceFor(sightings, PalMnkEnc));
        }
    }

    [Theory]
    [InlineData("[Thu Oct 29 21:51:12 2026] [41 PAL/WIZ/ENC] Zenator (Werewolf) <Static> ZONE: Kedge Keep 452 (kedge)  ", "PAL/WIZ/ENC")]
    [InlineData("[Wed Nov 25 16:50:35 2026] [43 SHD/DRU/MAG] Zenator (Ancient Wolf) <Static> ZONE: Kedge Keep (kedge)  ", "SHD/DRU/MAG")]
    [InlineData("[Tue Oct 20 18:03:05 2026] [36 RNG/SHM/NEC] Zenator (Iksar Skeleton) <Static> ZONE: New Sebilis Expedition (newsebexp)  ", "RNG/SHM/NEC")]
    public void An_illusions_race_is_not_the_loadouts(string line, string classes)
    {
        var sightings = WhoLog.Parse([line], "Zenator");

        Assert.Null(Assert.Single(sightings).Race);
        Assert.Null(WhoLog.RaceFor(sightings, [.. CharacterClasses.Parse(classes)]));
    }

    [Fact]
    public void An_illusion_keeps_the_last_playable_race()
    {
        var sightings = WhoLog.Parse(
        [
            "[Fri Oct 09 08:34:16 2026] [26 PAL/WIZ/ENC] Zenator (Iksar) <Static> ZONE: New Sebilis Expedition (newsebexp)",
            "[Thu Oct 29 21:51:12 2026] [41 PAL/WIZ/ENC] Zenator (Werewolf) <Static> ZONE: Kedge Keep 452 (kedge)  ",
        ], "Zenator");

        var sighting = Assert.Single(sightings);
        Assert.Equal(41, sighting.Level);
        Assert.Equal("Iksar", WhoLog.RaceFor(sightings, PalWizEnc));
    }

    [Fact]
    public void A_race_change_on_the_loadout_takes_the_newer_race()
    {
        var sightings = WhoLog.Parse(
        [
            "[Sun Dec 13 12:10:00 2026] [50 PAL/MNK/ENC] Zenator (Iksar) <Static> ZONE: Cabilis (cabeast)  ",
            ZenatorHighElf,
        ], "Zenator");

        Assert.Equal("High Elf", WhoLog.RaceFor(sightings, PalMnkEnc));
    }

    [Fact]
    public void A_who_line_without_a_race_leaves_it_unknown()
    {
        var sightings = WhoLog.Parse(["[Fri Dec 11 09:09:39 2026] [52 RNG/SHM/NEC] Lodark  ZONE: Cabilis (cabeast)  "], "Lodark");

        Assert.Equal(52, Assert.Single(sightings).Level);
        Assert.Null(WhoLog.RaceFor(sightings, RngShmNec));
    }

    [Fact]
    public void An_alias_who_gives_the_loadouts_race()
    {
        var zenator = WhoLog.Parse([ZenatorHighElf], "Zenator");
        var lodark = WhoLog.Parse([LodarkIksar], "Lodark");

        var merged = WhoLog.Merge(zenator, lodark);

        Assert.Equal("Iksar", WhoLog.RaceFor(merged, RngShmNec));
        Assert.Equal("High Elf", WhoLog.RaceFor(merged, PalMnkEnc));
    }

    [Fact]
    public void Merging_keeps_the_race_when_the_newer_sighting_has_none()
    {
        var older = WhoLog.Parse([ZenatorIksar], "Zenator");
        var newer = WhoLog.Parse(["[Sun Dec 13 12:19:11 2026] [55 RNG/SHM/NEC] Zenator (Werewolf) <Static> ZONE: The Burning Woods (burningwood)  "], "Zenator");

        var merged = WhoLog.Merge(older, newer);

        var sighting = Assert.Single(merged);
        Assert.Equal(55, sighting.Level);
        Assert.Equal("Iksar", sighting.Race);
        Assert.Equal(2, sighting.Count);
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
