using System.Collections.Immutable;
using EqlLoadouts.Core.Content;
using EqlLoadouts.Core.Loadouts;

namespace EqlLoadouts.Core.Tests;

public class ExaltationPlannerTests
{
    private const int ShadowKnight = 4;
    private const int Bard = 7;
    private const int Magician = 12;

    private static readonly int[] Classes = [ShadowKnight, Magician];

    private static readonly ItemCatalog Items = ItemCatalog.Parse(
    [
        "Plain Ring\tFINGER\tALL\t",
        "Knight Ring\tFINGER\tSHD PAL\t",
        "Plain Belt\tWAIST\tALL\t",
        "Big Sword\tPRIMARY\tALL\t",
        "Phylactery\tNECK\tALL\tWorn:Corruption of Life",
        "Bard Mask\tFINGER\tBRD\tClick:Illusion",
        "Port Ring One\tFINGER\tALL\tClick:Portal I",
        "Port Ring Two\tFINGER\tALL\tClick:Portal II",
        "Port Ring Three\tFINGER\tWIZ\tClick:Portal III",
        "Mage Click Ring\tFINGER\tMAG\tClick:Shrink",
        "Knight Click Ring\tFINGER\tSHD\tClick:Fear",
        "Sight Ring\tFINGER\tALL\tWorn:Ultravision",
        "Sight Belt\tWAIST\tALL\tWorn:Ultravision",
        "Curse Sword\tPRIMARY\tSHD\tProc:Curse; Worn:Bash",
        "Plain Shield\tSECONDARY\tALL\t\tShield",
        "Off Hand Dirk\tSECONDARY\tALL\t\t",
        "Either Hand Axe\tPRIMARY SECONDARY\tALL\tProc:Burn",
        "Mana Ring Two\tFINGER\tALL\tFocus:Mana Preservation II",
        "Mana Ring Three\tFINGER\tMAG\tFocus:Mana Preservation III",
        "Damage Ring\tFINGER\tALL\tFocus:Improved Damage III",
        "Healing Ring\tFINGER\tALL\tFocus:Improved Healing III",
        "Low Ring\tFINGER\tALL\tFocus:Low Level Haste III",
        "Small Horn\tFINGER\tALL\tFocus:Brass Resonance 9",
        "Great Horn\tFINGER\tALL\tFocus:Brass Resonance 14",
        "Backtick`s Ring\tFINGER\tALL\tClick:Gate",
    ]);

    private static readonly SpellCatalog Spells = SpellCatalog.Parse(
    [
        Spell(1, "Nuke", 0, "1|0|-100|0|100|0"),
        Spell(2, "Heal", 1, "1|0|100|0|100|0"),
        Spell(102, "Mana Preservation II", 1, "1|132|1|10|100|0$2|134|60|5|100|0"),
        Spell(103, "Mana Preservation III", 1, "1|132|1|20|100|0$2|134|60|5|100|0"),
        Spell(113, "Improved Damage III", 1, "1|124|1|30|100|0$2|138|0|0|100|0"),
        Spell(123, "Improved Healing III", 1, "1|125|1|20|100|0$2|138|1|0|100|0"),
        Spell(133, "Low Level Haste III", 1, "1|127|30|0|100|0$2|134|10|0|100|0"),
        Spell(143, "Brass Resonance 14", 1, "1|413|140|0|100|0"),
    ]);

    private static string Spell(int id, string name, int goodEffect, string effects)
    {
        var fields = Enumerable.Repeat("0", 180).ToArray();
        fields[0] = id.ToString();
        fields[1] = name;
        fields[8] = "3000";
        fields[28] = goodEffect.ToString();
        fields[^1] = effects;
        return string.Join('^', fields);
    }

    private static WornItem Worn(string slot, string name, string? focus = null, string? click = null, string? worn = null, string? proc = null)
    {
        var sockets = new Dictionary<int, string>();
        foreach (var (kind, held) in new[] { (SocketKind.Focus, focus), (SocketKind.Click, click), (SocketKind.Worn, worn), (SocketKind.Proc, proc) })
        {
            if (held is not null)
            {
                sockets[(int)kind] = held;
            }
        }

        return new WornItem(slot, name, sockets);
    }

    private static OwnedExaltation Stored(string name) => new(name, ExaltationPlace.Storage, "Exaltation storage");

    private static OwnedExaltation Maybe(string name) => new(name, ExaltationPlace.MayBeAvailable, $"Key ring: {name}");

    private static SocketId Focus(int index) => new(index, SocketKind.Focus);

    private static SocketId Click(int index) => new(index, SocketKind.Click);

    private static ExaltationPlanner Planner(IReadOnlyList<WornItem> worn, IReadOnlyList<OwnedExaltation> owned, int[]? classes = null, bool noSpells = false, bool gearIsCurrent = true)
    {
        var mine = classes ?? Classes;
        var spells = noSpells ? [] : new[] { 1, 2 }.Select(id => new LoadoutSpell(Spells.TryGet(id, out var spell) ? spell : throw new InvalidOperationException(), 50)).ToList();
        // The export lists what is worn as well.
        var all = gearIsCurrent
            ? [.. worn.SelectMany(item => item.Sockets.Values.Where(name => name.Length > 0).Select(name => new OwnedExaltation(name, ExaltationPlace.Worn, $"Worn: {item.Name}"))), .. owned]
            : owned;
        var swaps = ExaltationAdvisor.Suggest(worn, all, mine, spells, 50, Items, Spells).Swaps;
        return new ExaltationPlanner(worn, all, mine, spells, 50, Items, Spells, swaps, gearIsCurrent);
    }

    private static string[] Names(ExaltationPlanner planner, SocketId socket, ImmutableDictionary<SocketId, string>? plan = null)
        => planner.Choices(plan ?? ExaltationPlanner.Empty, socket).Options.Select(option => option.Name).ToArray();

    [Fact]
    public void Choices_AreOnlyForTheSocketAskedAbout()
    {
        var planner = Planner(
            [Worn("Fingers", "Plain Ring", "", "", ""), Worn("Primary", "Big Sword", proc: "")],
            [Stored("Sight Ring"), Stored("Sight Belt"), Stored("Port Ring Two"), Maybe("Mage Click Ring"), Stored("Curse Sword"), Stored("Damage Ring")]);

        Assert.Equal(["Port Ring Two", "Mage Click Ring"], Names(planner, Click(0)));
        Assert.Equal(["Sight Ring"], Names(planner, new SocketId(0, SocketKind.Worn)));
        Assert.Equal(["Damage Ring"], Names(planner, Focus(0)));
        // Only the effect of the socket's own kind is named.
        Assert.Equal("Curse", Assert.Single(planner.Choices(ExaltationPlanner.Empty, new SocketId(1, SocketKind.Proc)).Options).Effect);
        Assert.Empty(Names(planner, Click(1)));

        var shrink = planner.Choices(ExaltationPlanner.Empty, Click(0)).Options[1];
        Assert.True(shrink.Source!.MayBeAvailable);
        Assert.Contains("Magician only", shrink.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void Choices_LeaveProcsOutOfShields()
    {
        static SocketId Proc(int index) => new(index, SocketKind.Proc);
        OwnedExaltation[] owned = [Stored("Either Hand Axe"), Stored("Sight Ring")];
        WornItem[] worn =
        [
            Worn("Secondary", "Plain Shield +5", click: "", proc: ""), Worn(WornItem.AnySlot, "Plain Shield", proc: ""),
            Worn("Secondary", "Off Hand Dirk", proc: ""), Worn("Secondary", "Either Hand Axe", proc: ""),
        ];
        var planner = Planner(worn, owned);

        foreach (var shield in new[] { 0, 1 })
        {
            Assert.True(planner.ProcDoesNothing(Proc(shield)));
            Assert.Empty(Names(planner, Proc(shield)));
        }

        Assert.False(planner.ProcDoesNothing(Click(0)));
        Assert.Equal(["Either Hand Axe"], Names(planner, Proc(2)));
        Assert.Equal(["Either Hand Axe"], Names(planner, Proc(3)));
        // One planned before this was known is dropped.
        Assert.Empty(planner.Clean(ExaltationPlanner.Empty.SetItem(Proc(0), "Either Hand Axe")));

        // The library's filter agrees.
        var axe = Items.Find("Either Hand Axe")!;
        Assert.False(ExaltationAdvisor.FitsAny(axe, worn[..2], Classes, Items));
        Assert.True(ExaltationAdvisor.FitsAny(axe, worn, Classes, Items));
    }

    [Fact]
    public void About_SaysWhatAnEffectDoes()
    {
        static string Row(int id, string name, string effects, string formula = "0", string ticks = "0")
        {
            var fields = Spell(id, name, 1, effects).Split('^');
            fields[11] = formula;
            fields[12] = ticks;
            return string.Join('^', fields);
        }

        var spells = SpellCatalog.Parse(
            [
                Row(201, "Breath", "1|14|1|0|100|0", "11", "270"), Row(202, "Bolt", "1|0|-50|0|100|50"), Row(203, "Bite", "1|0|-20|0|100|0", "11", "9"),
                Row(204, "Quiet", "1|0|-30|0|100|0"), Row(205, "Faction", "1|0|-30|0|100|0"), Row(207, "Thrift", "1|132|1|10|100|0$2|134|44|5|100|0"), Row(208, "Daze", "1|0|-10|0|100|0$2|21|1000|500|100|0"),
                Row(209, "Slow", "1|11|80|0|101|50", "11", "27"), Row(210, "Drain", "1|457|1000|0|100|74"), Row(211, "Nova", "1|0|-40|0|100|0"),
                Row(212, "Illusion: Imp", "1|58|994|0|100|0"), Row(206, "Convert", "1|0|-30|0|100|0"),
            ],
            [
                "201^6^Fills your lungs with air for up to %z.  Consumes a handful of fish scales to cast.^0^", "202^6^Causes between #1 and @1 damage.^0^",
                "203^6^Causes #1 damage every six seconds for %z.^0^", "205^6^Raises your faction in %Q ways.^0^", "207^6^Reduces the mana cost of spells by up to $1%.^0^",
                "208^6^Stuns targets up to level @2 for #2 second.^0^", "209^6^Reduces attack speed by #1% for %z.^0^", "210^6^#1% of the life taken heals you.^0^",
                "211^6^Causes #1 damage to up to %T nearby creatures.^0^", "206^6^Consumes the energy of your body.^0^",
            ]);
        string About(string effects, SocketKind? kind = null) => ItemCatalog.Parse([$"Thing\tFINGER\tALL\t{effects}"]).Find("Thing")!.About(spells, 50, kind);

        // A worn effect is always on, and an item uses no reagents.
        Assert.Equal("Fills your lungs with air.", About("Worn:Breath"));
        Assert.Equal("Fills your lungs with air for up to 27 min.", About("Click:Breath"));
        Assert.Equal("Causes 50 damage.", About("Proc:Bolt"));
        Assert.Equal("Causes 20 damage every six seconds for 54 sec.", About("Proc:Bite"));
        Assert.Equal("Consumes the energy of your body.", About("Click:Convert"));
        // Stored numbers are turned into the ones to read.
        Assert.Equal("Reduces the mana cost of spells by up to 10%.", About("Focus:Thrift"));
        Assert.Equal("Stuns for 1 second.", About("Proc:Daze"));
        Assert.Equal("Reduces attack speed by 45% for 2 min 42 sec.", About("Proc:Slow"));
        Assert.Equal("100% of the life taken heals you.", About("Proc:Drain"));
        Assert.Equal("Causes 40 damage to nearby creatures.", About("Proc:Nova"));
        Assert.Equal("Changes your appearance to Imp.", About("Click:Illusion: Imp"));
        // Without a usable description, the amounts are given.
        Assert.Equal("Decreases Health by 30.", About("Proc:Quiet"));
        Assert.Equal("Decreases Health by 30.", About("Proc:Faction"));
        Assert.Empty(About("Click:Not in the game"));
        // Each of two effects is named, unless only one is asked for.
        Assert.Equal("Bolt: Causes 50 damage.\nBreath: Fills your lungs with air.", About("Proc:Bolt; Worn:Breath"));
        Assert.Equal("Fills your lungs with air.", About("Proc:Bolt; Worn:Breath", SocketKind.Worn));
    }

    [Fact]
    public void BundledItems_TellShieldsFromOffHandWeapons()
    {
        // Few shields are tagged as one on the wiki, so the update script works out the rest. This runs on each refreshed list.
        foreach (var name in new[] { "Shield of Elders", "Shield of the Green Dragon +5", "Kite Shield", "Aegis of Ice", "Bladestopper", "Lodizal Shell Shield" })
        {
            Assert.True(ItemCatalog.Bundled.Find(name)?.IsShield, name);
        }

        foreach (var name in new[] { "Efreeti Dirk", "Claw of Phara Dar", "Bloodmoon", "Blood's Unity" })
        {
            Assert.False(ItemCatalog.Bundled.Find(name)?.IsShield ?? true, name);
        }

        Assert.Contains(ItemCatalog.Bundled.Find("A Failed Phylactery")!.Effects, effect => effect is { Kind: SocketKind.Worn, Name: "Corruption of Life" });
        Assert.Equal([SocketKind.Proc, SocketKind.Worn], ItemCatalog.Bundled.Find("Torrid Corruptor")!.Effects.Select(effect => effect.Kind).Order().Reverse());
    }

    [Fact]
    public void SameNameExaltations_OfTwoKindsAreNotInterchangeable()
    {
        var proc = new SocketId(0, SocketKind.Proc);
        var bash = new SocketId(0, SocketKind.Worn);
        var otherProc = new SocketId(1, SocketKind.Proc);
        var otherBash = new SocketId(1, SocketKind.Worn);
        WornItem[] worn = [Worn("Primary", "Big Sword", worn: "Curse Sword", proc: "Curse Sword"), Worn("Primary", "Big Sword", worn: "", proc: "")];
        var planner = Planner(worn, []);

        // Taking the proc leaves the worn effect where it is.
        var plan = planner.Put(ExaltationPlanner.Empty, otherProc, "Curse Sword", out var from);
        Assert.Equal(proc, from);
        Assert.Equal("Curse Sword", planner.At(plan, bash));
        // Emptying the worn socket frees the worn effect, not the proc.
        plan = planner.Put(ExaltationPlanner.Empty, bash, string.Empty, out _);
        Assert.Equal(bash, Assert.Single(planner.Choices(plan, otherBash).Options).Source!.Leaves);
        Assert.Null(Assert.Single(planner.Choices(plan, otherProc).Options).Source);

        WornItem[] empty = [Worn("Primary", "Big Sword", worn: "", proc: "")];
        PlanSource? Source(ExaltationPlanner from, SocketId socket) => Assert.Single(from.Choices(ExaltationPlanner.Empty, socket).Options).Source;
        // Two copies are one of each. One copy could be either, so it has to be checked.
        Assert.Equal("Exaltation storage", Source(Planner(empty, [Stored("Curse Sword"), Stored("Curse Sword")]), proc)!.Where);
        Assert.Equal("Exaltation storage. Check that it is the Worn one", Source(Planner(empty, [Stored("Curse Sword")]), bash)!.Where);
        Assert.True(Source(Planner(empty, [Maybe("Curse Sword")]), bash)!.MayBeAvailable);
        // With the proc in use, a stored copy is the worn effect.
        WornItem[] half = [Worn("Primary", "Big Sword", worn: "", proc: "Curse Sword"), Worn("Primary", "Big Sword", proc: "")];
        var rest = Planner(half, [Stored("Curse Sword")]);
        Assert.Equal("Exaltation storage", Source(rest, bash)!.Where);
        Assert.Null(Source(rest, otherProc));
    }

    [Fact]
    public void Choices_NeverOfferWhatTheLoadoutsClassesCannotUse()
    {
        OwnedExaltation[] owned = [Stored("Mage Click Ring"), Stored("Knight Click Ring"), Stored("Bard Mask"), Stored("Mana Ring Three")];
        WornItem[] worn = [Worn("Fingers", "Plain Ring", "", "")];

        Assert.Equal(["Knight Click Ring"], Names(Planner(worn, owned, [ShadowKnight]), Click(0)));
        Assert.Empty(Names(Planner(worn, owned, [ShadowKnight]), Focus(0)));
        Assert.Equal(["Mage Click Ring"], Names(Planner(worn, owned, [Magician]), Click(0)));
        // The item has to be usable too.
        Assert.Empty(Names(Planner([Worn("Fingers", "Knight Ring", "", "")], owned, [Magician]), Click(0)));
    }

    [Fact]
    public void Choices_NeedTheClassesToBeSet()
    {
        var planner = Planner([Worn("Fingers", "Plain Ring", "", "")], [Stored("Port Ring Two")], []);

        Assert.False(planner.HasClasses);
        Assert.Empty(Names(planner, Click(0)));
    }

    [Fact]
    public void Choices_ListOnlyTheHighestRankThatFits()
    {
        // Rank III is for a Wizard, which this loadout isn't.
        OwnedExaltation[] owned = [Stored("Port Ring One"), Maybe("Port Ring Two"), Stored("Port Ring Three")];

        Assert.Equal(["Port Ring Two"], Names(Planner([Worn("Fingers", "Plain Ring", click: "")], owned), Click(0)));
        // A lower rank isn't offered in place of a higher one.
        Assert.Empty(Names(Planner([Worn("Fingers", "Plain Ring", click: "Port Ring Two")], [Stored("Port Ring One")]), Click(0)));
    }

    [Fact]
    public void Choices_LeaveOutFocusesThatDoNothingForTheSpells()
    {
        OwnedExaltation[] owned = [Stored("Low Ring"), Stored("Healing Ring"), Stored("Damage Ring")];
        WornItem ring = Worn("Fingers", "Plain Ring", "");

        // Low Level Haste stops at level 10 and the spells are level 50. The damage focus is stronger.
        Assert.Equal(["Damage Ring", "Healing Ring"], Names(Planner([ring], owned), Focus(0)));
        Assert.Equal(["Damage Ring"], Names(Planner([ring, Worn("Neck", "Phylactery")], owned), Focus(0)));
        // Without spells to go by, nothing can be ruled out.
        Assert.Equal(3, Names(Planner([ring], owned, noSpells: true), Focus(0)).Length);
    }

    [Fact]
    public void Choices_OfferInstrumentFocusesToABardOnly()
    {
        OwnedExaltation[] owned = [Stored("Small Horn"), Stored("Great Horn")];
        WornItem[] worn = [Worn("Fingers", "Plain Ring", "")];

        Assert.Empty(Names(Planner(worn, owned), Focus(0)));
        Assert.Equal(["Great Horn"], Names(Planner(worn, owned, [Bard]), Focus(0)));
    }

    [Fact]
    public void Choices_LeaveOutAFocusAlreadyInUse()
    {
        var planner = Planner([Worn("Fingers", "Plain Ring", "Mana Ring Three"), Worn("Fingers", "Plain Ring", "")], [Stored("Mana Ring Two"), Stored("Mana Ring Three")]);

        // The stored copy would repeat the one worn, and so would the weaker rank.
        Assert.Empty(Names(planner, Focus(1)));
        var emptied = planner.Put(ExaltationPlanner.Empty, Focus(0), string.Empty, out _);
        Assert.Equal(["Mana Ring Three"], Names(planner, Focus(1), emptied));
    }

    [Fact]
    public void Choices_FollowTheClassLimitsOfThePlan()
    {
        var planner = Planner([Worn("Fingers", "Plain Ring", "", "")], [Stored("Mana Ring Three"), Stored("Mage Click Ring"), Stored("Knight Click Ring")]);
        Assert.Equal(["Knight Click Ring", "Mage Click Ring"], Names(planner, Click(0)));

        var plan = planner.Put(ExaltationPlanner.Empty, Focus(0), "Mana Ring Three", out _);
        var choices = planner.Choices(plan, Click(0));

        Assert.Equal("Mage Click Ring", Assert.Single(choices.Options).Name);
        Assert.Empty(choices.Options[0].Note);
        Assert.Equal((1, "Magician"), (choices.Hidden, choices.ClassesLeft));
        Assert.Equal(["Mana Ring Three (Focus)"], choices.HiddenBy);
    }

    [Fact]
    public void Put_MovesTheOnlyCopyButUsesASpareFirst()
    {
        WornItem[] worn = [Worn("Fingers", "Plain Ring", click: "Port Ring Two"), Worn("Fingers", "Plain Ring", click: "")];
        var planner = Planner(worn, []);
        var option = Assert.Single(planner.Choices(ExaltationPlanner.Empty, Click(1)).Options);
        Assert.Null(option.Source);
        Assert.Equal(Click(0), option.MovesFrom);
        Assert.Equal(0, planner.Choices(ExaltationPlanner.Empty, Click(1)).Free);

        var plan = planner.Put(ExaltationPlanner.Empty, Click(1), "Port Ring Two", out var from);
        Assert.Equal(Click(0), from);
        Assert.Equal((string.Empty, "Port Ring Two"), (planner.At(plan, Click(0)), planner.At(plan, Click(1))));
        // Putting the first socket back takes it out of the second, which leaves no changes.
        Assert.Empty(planner.PutBack(plan, Click(0)));

        var spare = Planner(worn, [Stored("Port Ring Two")]);
        plan = spare.Put(ExaltationPlanner.Empty, Click(1), "Port Ring Two", out from);
        Assert.Null(from);
        Assert.Equal("Port Ring Two", spare.At(plan, Click(0)));
    }

    [Fact]
    public void Changes_ListRemovalsFirstAndTheGivingItemBeforeTheTaker()
    {
        var planner = Planner(
            [Worn("Fingers", "Plain Ring +1", click: "Mage Click Ring"), Worn("Fingers", "Plain Ring +2", click: "Port Ring Two")],
            [Maybe("Backtick`s Ring")]);
        var plan = planner.Put(ExaltationPlanner.Empty, Click(0), "Port Ring Two", out _);
        plan = planner.Put(plan, Click(1), "Backtick's Ring", out _);

        var changes = planner.Changes(plan);
        Assert.Equal([1, 0], changes.Select(item => item.WornIndex));
        Assert.Equal(["Remove Port Ring Two (Click)", "Put in Backtick's Ring (Click)"], changes[0].Steps.Select(step => step.Text));
        Assert.Equal(["Remove Mage Click Ring (Click)", "Put in Port Ring Two (Click)"], changes[1].Steps.Select(step => step.Text));
        Assert.Equal("From Plain Ring +2 (Click), after you remove it there", planner.SourceText(changes[1].Steps[1]));

        var text = planner.ChangeText(plan, "Changes");
        Assert.True(text.IndexOf("Check these first", StringComparison.Ordinal) < text.IndexOf("Remove Port Ring Two", StringComparison.Ordinal));
        Assert.Contains("- Backtick's Ring. Key ring: Backtick`s Ring", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Changes_ListItemsThatTradeExaltations()
    {
        var planner = Planner([Worn("Fingers", "Plain Ring", click: "Port Ring Two"), Worn("Fingers", "Plain Ring", click: "Mage Click Ring")], []);
        var plan = ExaltationPlanner.Empty.SetItem(Click(0), "Mage Click Ring").SetItem(Click(1), "Port Ring Two");

        Assert.Equal(4, planner.Changes(plan).Sum(item => item.Steps.Count));
        Assert.Equal(plan, planner.Clean(plan));
    }

    [Fact]
    public void UseSuggested_AppliesTheSwapsAndRespectsOtherPicks()
    {
        WornItem[] worn = [Worn("Fingers", "Plain Ring", "Mana Ring Two", ""), Worn("Fingers", "Knight Ring", "", "")];
        var planner = Planner(worn, [Stored("Mana Ring Three"), Stored("Damage Ring"), Stored("Knight Click Ring")]);
        Assert.True(planner.Choices(ExaltationPlanner.Empty, Focus(0)).Options.Single(option => option.Name == "Mana Ring Three").IsSuggested);

        var plan = planner.UseSuggested(ExaltationPlanner.Empty, out var skipped);
        Assert.Equal(0, skipped);
        Assert.Equal(("Mana Ring Three", "Damage Ring"), (planner.At(plan, Focus(0)), planner.At(plan, Focus(1))));

        // A Shadow Knight click in the first ring rules the Magician focus out.
        var picked = planner.Put(ExaltationPlanner.Empty, Click(0), "Knight Click Ring", out _);
        plan = planner.UseSuggested(picked, out skipped);
        Assert.Equal(1, skipped);
        Assert.Equal(("Mana Ring Two", "Knight Click Ring"), (planner.At(plan, Focus(0)), planner.At(plan, Click(0))));
    }

    [Fact]
    public void Remark_FollowsThePlan()
    {
        var planner = Planner([Worn("Fingers", "Plain Ring", "Mana Ring Two"), Worn("Fingers", "Plain Ring", "", "Bard Mask")], [Maybe("Mana Ring Three")]);

        Assert.Equal("Mana Preservation III may be available: Mana Ring Three", planner.Remark(ExaltationPlanner.Empty, Focus(0)));
        Assert.Equal("Listed for BRD only. Check it in game.", planner.Remark(ExaltationPlanner.Empty, Click(1)));
        var plan = planner.Put(ExaltationPlanner.Empty, Focus(1), "Mana Ring Three", out _);
        Assert.Equal("Weaker duplicate of Mana Ring Three", planner.Remark(plan, Focus(0)));
        Assert.Empty(planner.Remark(plan, Focus(1)));
    }

    [Fact]
    public void Clean_DropsWhatANewExportOrClassChangeRulesOut()
    {
        WornItem[] before = [Worn("Fingers", "Plain Ring +1", "", ""), Worn("Waist", "Plain Belt", worn: "")];
        var planner = Planner(before, [Stored("Damage Ring"), Stored("Port Ring Two"), Stored("Sight Belt")]);
        var plan = planner.Put(ExaltationPlanner.Empty, Focus(0), "Damage Ring", out _);
        plan = planner.Put(plan, Click(0), "Port Ring Two", out _);
        plan = planner.Put(plan, new SocketId(1, SocketKind.Worn), "Sight Belt", out _);
        var saved = planner.Write(plan);

        // The ring was leveled and its focus socketed, the click is gone, and the belt was taken off. Another item now comes first.
        var after = Planner([Worn("Primary", "Big Sword", proc: ""), Worn("Fingers", "Plain Ring +2", "Damage Ring", "")], [Stored("Sight Belt")]);
        var read = after.Read(saved);
        Assert.Equal([1, 1], read.Keys.Select(socket => socket.WornIndex));
        Assert.Empty(after.Clean(read));

        var shrink = planner.Put(ExaltationPlanner.Empty, Click(0), "Port Ring Two", out _);
        Assert.Equal(shrink, planner.Clean(shrink));
        var mage = Planner([Worn("Fingers", "Plain Ring", click: "")], [Stored("Mage Click Ring")]);
        var magePlan = mage.Put(ExaltationPlanner.Empty, Click(0), "Mage Click Ring", out _);
        Assert.Empty(Planner([Worn("Fingers", "Plain Ring", click: "")], [Stored("Mage Click Ring")], [ShadowKnight]).Clean(magePlan));
        // Classes that aren't set yet don't cost the player their plan.
        Assert.Equal(magePlan, Planner([Worn("Fingers", "Plain Ring", click: "")], [Stored("Mage Click Ring")], []).Clean(magePlan));
    }

    [Fact]
    public void OlderGear_DoesNotCountAMovedExaltationTwice()
    {
        // This loadout's gear was saved earlier. The current export shows the exaltation on another loadout or in the bags.
        WornItem[] worn = [Worn("Fingers", "Plain Ring", click: "Port Ring Two"), Worn("Fingers", "Plain Ring", click: "")];
        foreach (var place in new[] { ExaltationPlace.Worn, ExaltationPlace.Bags })
        {
            var planner = Planner(worn, [new OwnedExaltation("Port Ring Two", place, "Elsewhere")], gearIsCurrent: false);
            Assert.Equal(Click(0), Assert.Single(planner.Choices(ExaltationPlanner.Empty, Click(1)).Options).MovesFrom);
        }

        var other = Planner([Worn("Fingers", "Plain Ring", click: "")], [new OwnedExaltation("Port Ring Two", ExaltationPlace.Worn, "Worn on L02: Ring")], gearIsCurrent: false);
        Assert.Equal("Worn on L02: Ring", Assert.Single(other.Choices(ExaltationPlanner.Empty, Click(0)).Options).Source!.Where);
    }

    [Fact]
    public void AnyRunOfPicks_StaysValidAndUndoes()
    {
        WornItem[] worn =
        [
            Worn("Fingers", "Plain Ring", "Mana Ring Two", "Port Ring Two", ""),
            Worn("Fingers", "Knight Ring", "", "", "Sight Ring"),
            Worn("Fingers", "Plain Ring", "", "", ""),
        ];
        var names = new[] { "Mana Ring Three", "Damage Ring", "Healing Ring", "Mage Click Ring", "Knight Click Ring", "Port Ring One", "Bard Mask", "Low Ring", "Small Horn" };
        var planner = Planner(worn, names.Select(Stored).ToList());
        var sockets = Enumerable.Range(0, 3).SelectMany(index => new[] { Focus(index), Click(index), new SocketId(index, SocketKind.Worn) }).ToList();
        var history = new ExaltationPlanHistory(ExaltationPlanner.Empty);
        var seen = new List<ImmutableDictionary<SocketId, string>>();
        var random = new Random(11);
        for (var turn = 0; turn < 150; turn++)
        {
            var socket = sockets[random.Next(sockets.Count)];
            var options = planner.Choices(history.Current, socket).Options;
            Assert.All(options, option => Assert.NotEqual(0, Items.Find(option.Name)!.Classes & ItemInfo.Mask(Classes)));
            var before = history.Current;
            var next = options.Count > 0 && random.Next(4) > 0
                ? planner.Put(before, socket, options[random.Next(options.Count)].Name, out _)
                : random.Next(2) == 0 ? planner.Put(before, socket, string.Empty, out _) : planner.PutBack(before, socket);
            if (history.Push(next, "step"))
            {
                seen.Add(before);
            }

            var held = sockets.Select(entry => planner.At(history.Current, entry)).Where(name => name.Length > 0).ToList();
            Assert.Equal(held.Count, held.Distinct().Count());
            Assert.All(planner.Changes(history.Current).SelectMany(item => item.Steps), step => Assert.True(step.IsRemoval || step.Source is not null));
        }

        Assert.NotEmpty(seen);
        for (var index = seen.Count - 1; index >= 0; index--)
        {
            Assert.Equal("step", history.Undo());
            Assert.Equal(seen[index], history.Current);
        }

        Assert.Null(history.Undo());
    }

    [Fact]
    public void History_RedoIsLostAfterANewPick()
    {
        var one = ExaltationPlanner.Empty.SetItem(Click(0), "One");
        var two = ExaltationPlanner.Empty.SetItem(Click(0), "Two");
        var history = new ExaltationPlanHistory(ExaltationPlanner.Empty);
        Assert.True(history.Push(one, "first"));
        Assert.False(history.Push(ExaltationPlanner.Empty.SetItem(Click(0), "One"), "same"));
        Assert.Equal("first", history.UndoLabel);

        Assert.Equal("first", history.Undo());
        Assert.Equal(("first", null), (history.RedoLabel, history.UndoLabel));
        Assert.Equal("first", history.Redo());
        Assert.Equal(one, history.Current);

        history.Undo();
        Assert.True(history.Push(two, "second"));
        Assert.Null(history.Redo());
        Assert.Equal(two, history.Current);
    }

    [Fact]
    public void PlanStore_KeepsOnePlanForEachLoadout()
    {
        var folder = Directory.CreateTempSubdirectory("eql-plan-");
        try
        {
            var path = Path.Combine(folder.FullName, "plans.json");
            var one = new LoadoutId("Zed", "test", 1);
            var two = new LoadoutId("Zed", "test", 2);
            var store = new ExaltationPlanStore(path);
            Assert.Null(store.Find(one));
            Assert.True(store.Save(one, new Dictionary<string, string> { ["a"] = "Ring", ["b"] = "" }, ["+a|Ring"]));
            Assert.True(store.Save(two, new Dictionary<string, string> { ["c"] = "Belt" }, []));

            var again = new ExaltationPlanStore(path);
            Assert.Equal("Ring", again.Find(new LoadoutId("zed", "TEST", 1))!.Sockets["a"]);
            Assert.Equal(["+a|Ring"], again.Find(one)!.Done);
            Assert.True(again.Save(one, new Dictionary<string, string>(), []));
            Assert.Null(new ExaltationPlanStore(path).Find(one));
            Assert.NotNull(new ExaltationPlanStore(path).Find(two));

            File.WriteAllText(path, "not json");
            Assert.Null(new ExaltationPlanStore(path).Find(two));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
