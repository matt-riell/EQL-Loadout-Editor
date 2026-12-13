using EqlLoadouts.Core.Content;
using EqlLoadouts.Core.Loadouts;

namespace EqlLoadouts.Core.Tests;

/// <summary>
/// An account has one character per server. An alias is that character under another name: the game lists it in
/// the account's characters file, but it never gets loadout files of its own. These lines come from a real game folder
/// after the alias Lodark was made for Zenator on rivervale.
/// </summary>
public class CharacterAliasTests
{
    private static readonly string[] AccountFile =
    [
        "[Characters]",
        "Character0=Lodark,rivervale",
        "Character1=Zenator,rivervale",
        "Character2=Zenator,halas",
    ];

    private static readonly LoadoutId[] Loadouts =
    [
        new("Zenator", "rivervale", 1),
        new("Zenator", "rivervale", 7),
        new("Zenator", "halas", 1),
        new("Zenator", "freeport", 1),
    ];

    private static CharacterAliases RealAliases()
        => CharacterAliases.Build([CharacterAliases.ParseAccountFile(AccountFile)], Loadouts);

    [Fact]
    public void The_account_file_lists_every_name_and_server()
    {
        var entries = CharacterAliases.ParseAccountFile(AccountFile);

        Assert.Equal([("Lodark", "rivervale"), ("Zenator", "rivervale"), ("Zenator", "halas")], entries);
    }

    [Fact]
    public void A_name_without_loadouts_is_an_alias_of_the_one_with_loadouts_on_its_server()
    {
        var aliases = RealAliases();

        Assert.True(aliases.IsAlias("Lodark", "rivervale"));
        Assert.True(aliases.IsAlias("lodark", "Rivervale"));
        Assert.Equal("Zenator", aliases.CharacterFor("Lodark", "rivervale"));
        Assert.False(aliases.IsAlias("Zenator", "rivervale"));
        Assert.Equal("Zenator", aliases.CharacterFor("Zenator", "rivervale"));
        Assert.Equal(["Zenator", "Lodark"], aliases.NamesFor("Zenator", "rivervale"));
    }

    [Fact]
    public void An_alias_belongs_only_to_its_own_server()
    {
        var aliases = RealAliases();

        Assert.Equal(["Zenator"], aliases.NamesFor("Zenator", "halas"));
        Assert.Equal(["Zenator"], aliases.NamesFor("Zenator", "freeport"));
        Assert.Equal("Lodark", aliases.CharacterFor("Lodark", "halas"));
    }

    [Fact]
    public void Nothing_is_linked_without_exactly_one_name_with_loadouts()
    {
        var account = CharacterAliases.ParseAccountFile(
        [
            "[Characters]",
            "Character0=Lodark,rivervale",
            "Character1=Zenator,rivervale",
            "Character2=Newbie,qeynos",
            "Character3=Other,qeynos",
        ]);
        var aliases = CharacterAliases.Build(
            [account],
            [new("Zenator", "rivervale", 1), new("Lodark", "rivervale", 1)]);

        Assert.Equal(0, aliases.Count);
        Assert.Equal("Lodark", aliases.CharacterFor("Lodark", "rivervale"));
        Assert.Equal("Other", aliases.CharacterFor("Other", "qeynos"));
    }

    [Fact]
    public void Each_account_links_its_own_names()
    {
        var first = CharacterAliases.ParseAccountFile(["[Characters]", "Character0=Lodark,rivervale", "Character1=Zenator,rivervale"]);
        var second = CharacterAliases.ParseAccountFile(["[Characters]", "Character0=Twin,rivervale", "Character1=Other,rivervale"]);
        var aliases = CharacterAliases.Build(
            [first, second],
            [new("Zenator", "rivervale", 1), new("Other", "rivervale", 1)]);

        Assert.Equal("Zenator", aliases.CharacterFor("Lodark", "rivervale"));
        Assert.Equal("Other", aliases.CharacterFor("Twin", "rivervale"));
    }

    [Fact]
    public void The_game_folder_is_read_from_its_account_files()
    {
        using var folder = new GameFolder();
        folder.Write("mriell_characters.ini", AccountFile);

        var aliases = CharacterAliases.Read(folder.Path, Loadouts);

        Assert.Equal("Zenator", aliases.CharacterFor("Lodark", "rivervale"));
        Assert.Same(CharacterAliases.None, CharacterAliases.Read(System.IO.Path.Combine(folder.Path, "missing"), Loadouts));
    }

    [Fact]
    public void The_spellbook_combines_the_exports_under_every_name()
    {
        using var folder = new GameFolder();
        folder.Write("Zenator_rivervale-WIZ-Spellbook.txt", ["1\tBlast of Frost", "50\tSunstrike"]);
        folder.Write("Lodark_rivervale-NEC-Spellbook.txt", ["1\tCavorting Bones", "44\tScourge"]);

        var book = SpellbookExport.TryLoad(folder.Path, RealAliases().NamesFor("Zenator", "rivervale"), "rivervale");

        Assert.NotNull(book);
        Assert.Equal(4, book.Count);
        Assert.True(book.Has("Sunstrike"));
        Assert.True(book.Has("Scourge"));
    }

    [Fact]
    public void The_newest_inventory_export_under_any_name_is_used()
    {
        using var folder = new GameFolder();
        folder.Write("Zenator_rivervale-Inventory.txt", ["Location\tName\tID\tCount\tSlots"]);
        folder.Write("Lodark_rivervale-Inventory.txt", ["Location\tName\tID\tCount\tSlots"]);
        File.SetLastWriteTimeUtc(System.IO.Path.Combine(folder.Path, "Zenator_rivervale-Inventory.txt"), new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc));
        File.SetLastWriteTimeUtc(System.IO.Path.Combine(folder.Path, "Lodark_rivervale-Inventory.txt"), new DateTime(2026, 12, 11, 17, 9, 46, DateTimeKind.Utc));
        var names = RealAliases().NamesFor("Zenator", "rivervale");

        Assert.Equal("Lodark", InventoryExport.NewestOwner(folder.Path, names, "rivervale"));

        File.SetLastWriteTimeUtc(System.IO.Path.Combine(folder.Path, "Zenator_rivervale-Inventory.txt"), new DateTime(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc));
        Assert.Equal("Zenator", InventoryExport.NewestOwner(folder.Path, names, "rivervale"));
        Assert.Null(InventoryExport.NewestOwner(folder.Path, ["Nobody"], "rivervale"));
    }

    [Fact]
    public void The_aliases_newer_who_sets_the_characters_level()
    {
        var zenator = WhoLog.Parse(["[Sun Dec 06 13:32:32 2026] [50 SHM/NEC/RNG] Zenator (Iksar) <Static> ZONE: Cabilis (cabeast)  "], "Zenator");
        var lodark = WhoLog.Parse(["[Fri Dec 11 09:09:39 2026] [52 RNG/SHM/NEC] Lodark (Iksar)  ZONE: Cabilis (cabeast)  "], "Lodark");

        var merged = WhoLog.Merge(zenator, lodark);

        Assert.Equal(52, merged[0].Level);
        Assert.Equal(52, WhoLog.LevelFor(merged, CharacterClasses.Parse("SHM/NEC/RNG")));
    }

    [Fact]
    public void An_alias_in_the_world_is_its_character()
    {
        Assert.True(GameStateLog.TryParsePlayer("[Fri Dec 11 09:09:21 2026]00514:Received MSG_EQ_ADDPLAYER, Player = Lodark, zone = Cabilis", out var name, out var zone));

        Assert.Equal("Lodark", name);
        Assert.Equal("Cabilis", zone);
        Assert.Equal("Zenator", RealAliases().CharacterFor(name, "rivervale"));
    }

    [Fact]
    public void Spell_ranks_keep_the_highest_rank_from_any_name()
    {
        using var folder = new GameFolder();
        folder.Write("eqlog_Zenator_rivervale.txt", ["[Sun Dec 06 13:00:00 2026] You begin casting Scourge III.", "[Sun Dec 06 13:01:00 2026] You begin casting Ward of Calliav II."]);
        folder.Write("eqlog_Lodark_rivervale.txt", ["[Fri Dec 11 09:10:00 2026] You begin casting Scourge IV."]);
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Scourge"] = "Scourge",
            ["Ward of Calliav"] = "Ward of Calliav",
        };

        var powers = SpellPower.ReadFiles(
            [System.IO.Path.Combine(folder.Path, "eqlog_Zenator_rivervale.txt"), System.IO.Path.Combine(folder.Path, "eqlog_Lodark_rivervale.txt")],
            names,
            null,
            CancellationToken.None);

        Assert.NotNull(powers);
        Assert.Equal(4, powers["Scourge"]);
        Assert.Equal(2, powers["Ward of Calliav"]);
    }

    private sealed class GameFolder : IDisposable
    {
        public GameFolder()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"eql-alias-{Guid.NewGuid():N}");
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Write(string name, string[] lines) => File.WriteAllLines(System.IO.Path.Combine(Path, name), lines);

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
