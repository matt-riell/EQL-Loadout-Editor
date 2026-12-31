using EqlLoadouts.Core.Content;
using EqlLoadouts.Core.Loadouts;

namespace EqlLoadouts.Core.Tests;

public class ExaltationTests
{
    private const int Magician = 12;
    private const int ShadowKnight = 4;

    private static readonly int[] Classes = [ShadowKnight, Magician];

    private static readonly ItemCatalog Items = ItemCatalog.Parse(
    [
        "# comment",
        "Plain Ring\tFINGER\tALL\t",
        "Knight Ring\tFINGER\tSHD PAL\t",
        "Plain Belt\tWAIST\tALL\t",
        "Bard Belt\tWAIST\tBRD\t",
        "Plain Helm\tHEAD\tALL\t",
        "Big Sword\tPRIMARY\tALL\t",
        "Mana Ring Two\tFINGER\tALL\tFocus:Mana Preservation II",
        "Mana Ring Three\tFINGER\tMAG\tFocus:Mana Preservation III",
        "Mana Helm Two\tHEAD\tALL\tFocus:Mana Preservation II",
        "Mana Belt Three\tWAIST\tWIZ\tFocus:Mana Preservation III",
        "Damage Ring\tFINGER\tALL\tFocus:Improved Damage III",
        "Healing Belt\tWAIST\tALL\tFocus:Improved Healing III",
        "Phylactery\tNECK\tALL\tWorn:Corruption of Life",
        "Bard Mask\tHEAD\tBRD\tClick:Illusion",
        "Backtick`s Ring\tFINGER\tALL\t",
    ]);

    private static readonly SpellCatalog Spells = SpellCatalog.Parse(
    [
        Spell(1, "Nuke", castTime: 3000, goodEffect: 0, "1|0|-100|0|100|0"),
        Spell(2, "Heal", castTime: 3000, goodEffect: 1, "1|0|100|0|100|0"),
        Spell(3, "Quick Nuke", castTime: 500, goodEffect: 0, "1|0|-50|0|100|0"),
        Spell(102, "Mana Preservation II", 0, 1, "1|132|1|10|100|0$2|134|44|5|100|0"),
        Spell(103, "Mana Preservation III", 0, 1, "1|132|1|10|100|0$2|134|60|5|100|0"),
        Spell(113, "Improved Damage III", 0, 1, "1|124|1|20|100|0$2|134|60|5|100|0$3|137|0|0|100|0$4|138|0|0|100|0"),
        Spell(123, "Improved Healing III", 0, 1, "1|125|1|20|100|0$2|134|60|5|100|0$3|138|1|0|100|0"),
        Spell(133, "Slow Cast Haste III", 0, 1, "1|127|30|0|100|0$2|134|60|5|100|0$3|143|3000|0|100|0"),
        Spell(143, "Exclusive Focus I", 0, 1, "1|124|10|0|100|0$2|137|-0|0|100|0$3|139|-1|0|100|0"),
    ]);

    private static string Spell(int id, string name, int castTime, int goodEffect, string effects)
    {
        var fields = Enumerable.Repeat("0", 180).ToArray();
        fields[0] = id.ToString();
        fields[1] = name;
        fields[8] = castTime.ToString();
        fields[28] = goodEffect.ToString();
        fields[^1] = effects;
        return string.Join('^', fields);
    }

    private static WornItem Worn(string slot, string name, string? focus = "", params (int Socket, string Name)[] others)
    {
        var sockets = others.ToDictionary(pair => pair.Socket, pair => pair.Name);
        if (focus is not null)
        {
            sockets[(int)SocketKind.Focus] = focus;
        }

        return new WornItem(slot, name, sockets);
    }

    private static OwnedExaltation Stored(string name) => new(name, ExaltationPlace.Storage, "Exaltation storage");

    private static OwnedExaltation Maybe(string name) => new(name, ExaltationPlace.MayBeAvailable, "Key ring");

    private static ExaltationAdvice Suggest(IReadOnlyList<WornItem> worn, IReadOnlyList<OwnedExaltation> owned, int spellLevel = 50)
    {
        var spells = new[] { 1, 2 }.Select(id => new LoadoutSpell(Spells.TryGet(id, out var spell) ? spell : throw new InvalidOperationException(), spellLevel)).ToList();
        return ExaltationAdvisor.Suggest(worn, owned, Classes, spells, 53, Items, Spells);
    }

    [Fact]
    public void GearExport_ReadsWornSocketsAndEveryExaltationPlace()
    {
        var gear = GearExport.Parse(
        [
            "Location\tName\tID\tCount\tSlots",
            "Head\tPlain Helm +7\t4831\t1\t10",
            "Head-Slot7\tMana Helm Two (Exaltation)\t1\t1\t0",
            "Head-Slot8\tEmpty\t0\t0\t0",
            "Face\tEmpty\t0\t0\t0",
            "Face-Slot7\tEmpty\t0\t0\t0",
            "Fingers\tPlain Ring\t5\t1\t10",
            "Fingers-Slot7\tEmpty\t0\t0\t0",
            "Fingers\tKnight Ring +2\t6\t1\t10",
            "General 4-Slot4-Slot8\tBag Thing (Exaltation)\t7\t1\t0",
            "KeyRing\tName\tID\t",
            "Augmentation\tDamage Ring (Exaltation)\t8",
            "Equipment\tDamage Ring +3\t8",
            "Equipment\tMana Ring Three +2\t9",
            "Equipment\tMana Ring Three +3\t9",
            "Equipment\tHost +11\t10",
            "Equipment-Host +11\tHealing Belt (Exaltation)\t11",
        ]);

        Assert.Equal(["Plain Helm +7", "Plain Ring", "Knight Ring +2"], gear.Worn.Select(item => item.Name));
        Assert.Equal("Mana Helm Two", gear.Worn[0].Exaltation(SocketKind.Focus));
        Assert.True(gear.Worn[0].HasSocket(SocketKind.Click));
        Assert.False(gear.Worn[0].HasSocket(SocketKind.Proc));
        Assert.Equal(8, gear.WornLines.Count);

        var places = gear.Exaltations.ToDictionary(entry => entry.Name, entry => entry.Place);
        Assert.Equal(ExaltationPlace.Worn, places["Mana Helm Two"]);
        Assert.Equal(ExaltationPlace.Bags, places["Bag Thing"]);
        Assert.Equal(ExaltationPlace.Storage, places["Damage Ring"]);
        Assert.Equal(ExaltationPlace.KeyRing, places["Healing Belt"]);
        // Not in the Augmentation list, so it is assumed to be in the item. One row covers both copies.
        Assert.Equal(ExaltationPlace.MayBeAvailable, places["Mana Ring Three"]);
        Assert.Contains("+2", gear.Exaltations.Single(entry => entry.Name == "Mana Ring Three").Where, StringComparison.Ordinal);
    }

    [Fact]
    public void GearExport_ReadsItsOwnWornLinesBack()
    {
        string[] lines = ["Waist\tPlain Belt\t1\t1\t10", "Waist-Slot7\tHealing Belt (Exaltation)\t2\t1\t0", "Bank1\tBox\t3\t1\t8"];
        var again = GearExport.Parse(GearExport.Parse(lines).WornLines);

        Assert.Equal("Healing Belt", Assert.Single(again.Worn).Exaltation(SocketKind.Focus));
    }

    [Theory]
    [InlineData("Bloodmoon +10", "Bloodmoon")]
    [InlineData("Bloodmoon (Exaltation)", "Bloodmoon")]
    [InlineData("Staff of +Power", "Staff of +Power")]
    [InlineData("Thing +", "Thing +")]
    public void ItemNames_BaseDropsLevelAndEnding(string name, string expected) => Assert.Equal(expected, ItemNames.Base(name));

    [Fact]
    public void ItemCatalog_MatchesBacktickAndApostrophe() => Assert.NotNull(Items.Find("Backtick's Ring +3"));

    [Fact]
    public void FocusEffect_LosesStrengthAboveItsLevelCap()
    {
        var two = FocusEffect.Find(Spells, "Mana Preservation II")!;
        var three = FocusEffect.Find(Spells, "Mana Preservation III")!;
        Spells.TryGet(1, out var nuke);

        Assert.Equal(("Mana Preservation", 2), (two.Family, two.Rank));
        Assert.Equal(5.5, two.PercentFor(nuke, 44, 53), 3);
        Assert.Equal(5.5 * 0.75, two.PercentFor(nuke, 49, 53), 3);
        Assert.Equal(5.5, three.PercentFor(nuke, 49, 53), 3);
        Assert.Equal(0, two.PercentFor(nuke, 64, 53), 3);
    }

    [Fact]
    public void FocusEffect_AppliesItsLimits()
    {
        Spells.TryGet(1, out var nuke);
        Spells.TryGet(2, out var heal);
        Spells.TryGet(3, out var quick);

        var damage = FocusEffect.Find(Spells, "Improved Damage III")!;
        Assert.True(damage.PercentFor(nuke, 50, 53) > 0);
        Assert.Equal(0, damage.PercentFor(heal, 50, 53));

        var haste = FocusEffect.Find(Spells, "Slow Cast Haste III")!;
        Assert.Equal(30, haste.PercentFor(nuke, 50, 53));
        Assert.Equal(0, haste.PercentFor(quick, 50, 53));

        var exclusive = FocusEffect.Find(Spells, "Exclusive Focus I")!;
        Assert.Equal(0, exclusive.PercentFor(nuke, 1, 53));
        Assert.Null(FocusEffect.Find(Spells, "Nuke"));
        Assert.Null(FocusEffect.Find(Spells, "No Such Focus"));
    }

    [Fact]
    public void Suggest_PicksTheHighestRankAndDropsTheWeakerDuplicate()
    {
        var advice = Suggest([Worn("Fingers", "Plain Ring +1"), Worn("Head", "Plain Helm", "Mana Helm Two")], [Maybe("Mana Ring Three")]);

        var add = Assert.Single(advice.Swaps, swap => swap.Action == SwapAction.Add);
        Assert.Equal("Mana Ring Three", add.To);
        Assert.True(add.MayBeAvailable);
        Assert.Contains("Magician only", add.Note, StringComparison.Ordinal);
        var remove = Assert.Single(advice.Swaps, swap => swap.Action == SwapAction.Remove);
        Assert.Equal("Mana Helm Two", remove.From);
        Assert.Contains(advice.Notes, note => note.WornIndex == 1 && note.Text.Contains("may be available", StringComparison.Ordinal));
    }

    [Fact]
    public void Suggest_PrefersTheHigherRankEvenWhenTheSpellsAreLowLevel()
    {
        // At level 10 both ranks are equally strong. The higher one is still the one to use.
        var advice = Suggest([Worn("Fingers", "Plain Ring", "Mana Ring Two")], [Stored("Mana Ring Three")], spellLevel: 10);

        var swap = Assert.Single(advice.Swaps);
        Assert.Equal((SwapAction.Replace, "Mana Ring Two", "Mana Ring Three"), (swap.Action, swap.From, swap.To));
    }

    [Fact]
    public void Suggest_KeepsTheLowerRankWhenTheHigherDoesNotFit()
    {
        // The ring is Shadow Knight and Paladin, the rank III ring Magician. The rank III belt is Wizard, which this loadout isn't.
        var advice = Suggest(
            [Worn("Fingers", "Knight Ring", "Mana Ring Two"), Worn("Waist", "Plain Belt")],
            [Stored("Mana Ring Three"), Stored("Mana Belt Three")]);

        Assert.Empty(advice.Swaps);
    }

    [Fact]
    public void Suggest_GivesEachItemOneFocus()
    {
        var advice = Suggest(
            [Worn("Fingers", "Plain Ring"), Worn("Fingers", "Knight Ring")],
            [Stored("Mana Ring Three"), Stored("Damage Ring")]);

        // Only the plain ring can take the Magician exaltation, so the damage one goes in the other.
        Assert.Equal(
            [(0, "Mana Ring Three"), (1, "Damage Ring")],
            advice.Swaps.Select(swap => (swap.WornIndex, swap.To)).Order());
    }

    [Fact]
    public void Suggest_ListsTheFocusThatHelpsTheMostSpellsFirst()
    {
        // The damage focus is stronger on its one spell. Mana helps all of them.
        var spells = new[] { 1, 2, 2, 2, 2, 2, 2, 2 }.Select(id => new LoadoutSpell(Spells.TryGet(id, out var spell) ? spell : throw new InvalidOperationException(), 50)).ToList();
        var advice = ExaltationAdvisor.Suggest(
            [Worn("Fingers", "Plain Ring", "Mana Ring Two"), Worn("Fingers", "Knight Ring")],
            [Stored("Mana Ring Three"), Stored("Damage Ring")], Classes, spells, 53, Items, Spells);

        Assert.Equal(["Mana Ring Three", "Damage Ring"], advice.Swaps.Select(swap => swap.To));
        Assert.Contains("on all 8 of this loadout's spells", advice.Swaps[0].Why, StringComparison.Ordinal);
        Assert.Contains("on 1 of this loadout's 8 spells", advice.Swaps[1].Why, StringComparison.Ordinal);
    }

    [Fact]
    public void Suggest_SkipsItemsWithoutAFocusSocketAndUnknownClasses()
    {
        Assert.Empty(Suggest([Worn("Fingers", "Plain Ring", focus: null)], [Stored("Damage Ring")]).Swaps);
        Assert.Empty(ExaltationAdvisor.Suggest([Worn("Fingers", "Plain Ring")], [Stored("Damage Ring")], [], [], 53, Items, Spells).Swaps);
    }

    [Fact]
    public void Suggest_LeavesHealingOutWithAPhylactery()
    {
        WornItem[] worn = [Worn("Waist", "Plain Belt")];
        Assert.Single(Suggest(worn, [Stored("Healing Belt")]).Swaps);

        var advice = Suggest([.. worn, Worn("Neck", "Phylactery", focus: null)], [Stored("Healing Belt")]);
        Assert.Empty(advice.Swaps);
        Assert.True(advice.HealingLeftOut);
    }

    [Fact]
    public void Suggest_NotesAnExaltationTheClassesCannotUseButStillFillsTheItem()
    {
        var advice = Suggest([Worn("Head", "Plain Helm", "", ((int)SocketKind.Click, "Bard Mask"))], [Stored("Mana Helm Two")]);

        Assert.Contains(advice.Notes, note => note.Socket == SocketKind.Click && note.Text.Contains("BRD", StringComparison.Ordinal));
        Assert.Equal("Mana Helm Two", Assert.Single(advice.Swaps).To);
    }

    [Fact]
    public void Suggest_PutsAnItemsOwnExaltationBackLast()
    {
        var advice = Suggest(
            [Worn("Primary", "Big Sword +11", "", (ExaltationAdvisor.OwnSocket, "")), Worn("Fingers", "Plain Ring")],
            [Stored("Big Sword"), Stored("Damage Ring")]);

        Assert.Equal([SwapAction.Add, SwapAction.RestoreOwn], advice.Swaps.Select(swap => swap.Action));
    }

    [Fact]
    public void FitsAny_NeedsASharedClassSlotAndSocket()
    {
        WornItem[] ring = [Worn("Fingers", "Knight Ring")];
        Assert.True(ExaltationAdvisor.FitsAny(Items.Find("Damage Ring")!, ring, Classes, Items));
        Assert.False(ExaltationAdvisor.FitsAny(Items.Find("Mana Ring Three")!, ring, Classes, Items));
        Assert.False(ExaltationAdvisor.FitsAny(Items.Find("Healing Belt")!, ring, Classes, Items));
        Assert.False(ExaltationAdvisor.FitsAny(Items.Find("Damage Ring")!, [Worn("Fingers", "Plain Ring", focus: null)], Classes, Items));
    }

    [Fact]
    public void FitsAny_WithoutSavedGear_ChecksOnlyTheClasses()
    {
        Assert.True(ExaltationAdvisor.FitsAny(Items.Find("Mana Ring Three")!, [], Classes, Items));
        Assert.False(ExaltationAdvisor.FitsAny(Items.Find("Mana Belt Three")!, [], Classes, Items));
        Assert.False(ExaltationAdvisor.FitsAny(Items.Find("Plain Ring")!, [], Classes, Items));
    }

    [Fact]
    public void FitsAny_WithoutClasses_DoesNotRuleOutByClass()
    {
        Assert.True(ExaltationAdvisor.FitsAny(Items.Find("Mana Belt Three")!, [], [], Items));
        Assert.True(ExaltationAdvisor.FitsAny(Items.Find("Damage Ring")!, [Worn("Fingers", "Plain Ring")], [], Items));
        Assert.False(ExaltationAdvisor.FitsAny(Items.Find("Healing Belt")!, [Worn("Fingers", "Plain Ring")], [], Items));
    }

    [Fact]
    public void MaxAssignment_BeatsTakingTheBestPairFirst()
    {
        Assert.Equal([1, 0], MaxAssignment.Solve(new double[,] { { 10, 9 }, { 9, 1 } }));
        Assert.Equal([0, -1], MaxAssignment.Solve(new double[,] { { 5 }, { 4 } }));
        Assert.Equal([-1], MaxAssignment.Solve(new double[,] { { 0, 0 } }));
    }

    [Fact]
    public void MaxAssignment_MatchesEveryOrderingTried()
    {
        var random = new Random(7);
        for (var run = 0; run < 200; run++)
        {
            var values = new double[random.Next(1, 5), random.Next(1, 6)];
            for (var row = 0; row < values.GetLength(0); row++)
            {
                for (var column = 0; column < values.GetLength(1); column++)
                {
                    values[row, column] = random.Next(0, 20);
                }
            }

            var found = MaxAssignment.Solve(values).Select((column, row) => column < 0 ? 0 : values[row, column]).Sum();
            Assert.Equal(Best(values, 0, 0), found);
        }

        static double Best(double[,] values, int row, int used)
        {
            if (row == values.GetLength(0))
            {
                return 0;
            }

            var best = Best(values, row + 1, used);
            for (var column = 0; column < values.GetLength(1); column++)
            {
                if ((used & (1 << column)) == 0)
                {
                    best = Math.Max(best, values[row, column] + Best(values, row + 1, used | (1 << column)));
                }
            }

            return best;
        }
    }

    [Fact]
    public void GearLoadoutMatch_TrustsTheNewestOnlyWhenItsClassesCanWearTheGear()
    {
        WornItem[] worn = [Worn("Fingers", "Knight Ring")];
        var knight = new LoadoutId("Zed", "test", 1);
        var mage = new LoadoutId("Zed", "test", 2);
        var paladin = new LoadoutId("Zed", "test", 3);
        (LoadoutId, IReadOnlyList<int>)[] two = [(knight, [ShadowKnight]), (mage, [Magician])];

        Assert.Equal(knight, GearLoadoutMatch.Find(worn, two, knight, Items));
        Assert.Equal(knight, GearLoadoutMatch.Find(worn, two, mage, Items));
        Assert.Null(GearLoadoutMatch.Find(worn, [.. two, (paladin, [2])], mage, Items));
        Assert.Null(GearLoadoutMatch.Find(worn, [.. two, (paladin, [])], null, Items));
        Assert.Null(GearLoadoutMatch.Find([], two, knight, Items));
    }

    [Fact]
    public void GearSnapshotStore_KeepsOneExportForOneLoadout()
    {
        var folder = Directory.CreateTempSubdirectory("eql-gear-");
        try
        {
            var path = Path.Combine(folder.FullName, "gear.json");
            var one = new LoadoutId("Zed", "test", 1);
            var two = new LoadoutId("Zed", "test", 2);
            var written = new DateTime(2026, 12, 29, 9, 53, 51, 123, DateTimeKind.Local);
            var store = new GearSnapshotStore(path);
            Assert.Null(store.OwnerOf("Zed", "test", written));
            Assert.True(store.Save(one, written, ["a"]));
            Assert.True(store.Save(two, written.AddDays(1), ["b"]));

            var again = new GearSnapshotStore(path);
            Assert.Equal(one, again.OwnerOf("zed", "test", written));
            Assert.Equal(["b"], again.Find(two)!.Lines);

            // Correcting the loadout moves the export.
            Assert.True(again.Save(two, written, ["a"]));
            Assert.Null(again.Find(one));
            Assert.Equal(["a"], again.Find(two)!.Lines);

            File.WriteAllText(path, "not json");
            Assert.Null(new GearSnapshotStore(path).Find(two));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void BundledItems_HaveSlotsClassesAndEffects()
    {
        var items = ItemCatalog.Bundled;

        Assert.True(items.Count > 5000);
        var ring = items.Find("Signet Ring of Lord Everling +3")!;
        Assert.Equal(["FINGER"], ring.Slots);
        Assert.Equal("SHD NEC WIZ MAG ENC", ring.ClassText);
        Assert.Equal(new ItemEffect(SocketKind.Focus, "Mana Preservation III"), Assert.Single(ring.Effects));
        Assert.Equal("Improved Vampirism III", Assert.Single(items.Find("Bloodmoon")!.Effects).Name);
    }
}
