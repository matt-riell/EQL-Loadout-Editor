namespace EqlLoadouts.Core.Content;

/// <summary>
/// Names for hotbar buttons the game saves without a label.
/// Basic attacks are type B. Command buttons are type G. Skills and innate abilities are type J, with innate ids stored as 100 plus the innate index.
/// </summary>
public static class AbilityNames
{
    public static string? Weapon(int id) => id switch
    {
        0 => "Melee Attack",
        1 => "Range Attack",
        _ => null,
    };

    public static string? Command(int id) => id switch
    {
        12 => "Find",
        _ => null,
    };

    /// <summary>Skill 21 is Dragon Punch, which the game names Tail Rake for an Iksar.</summary>
    public const int DragonPunch = 21;

    /// <summary>
    /// The skill or innate ability name. <paramref name="race"/> is the character's race from /who, if known:
    /// an Iksar sees Tail Rake in place of Dragon Punch. With no race known, the default name is used.
    /// </summary>
    public static string? Skill(int id, string? race = null)
    {
        if (id == DragonPunch && string.Equals(race?.Trim(), "Iksar", StringComparison.OrdinalIgnoreCase))
        {
            return "Tail Rake";
        }

        if ((uint)id < (uint)Skills.Length && Skills[id] is { Length: > 0 } skill)
        {
            return skill;
        }

        var innate = id - 100;
        if (id >= 101 && (uint)innate < (uint)Innates.Length && Innates[innate] is { Length: > 0 } name)
        {
            return name;
        }

        return null;
    }

    private static readonly string?[] Skills =
    [
        "1H Blunt",
        "1H Slashing",
        "2H Blunt",
        "2H Slashing",
        "Abjuration",
        "Alteration",
        "Apply Poison",
        "Archery",
        "Backstab",
        "Bind Wound",
        "Bash",
        "Block",
        "Brass Instruments",
        "Channeling",
        "Conjuration",
        "Defense",
        "Disarm",
        "Disarm Traps",
        "Divination",
        "Dodge",
        "Double Attack",
        "Dragon Punch",
        "Dual Wield",
        "Eagle Strike",
        "Evocation",
        "Feign Death",
        "Flying Kick",
        "Forage",
        "Hand to Hand",
        "Hide",
        "Kick",
        "Meditate",
        "Mend",
        "Offense",
        "Parry",
        "Pick Lock",
        "1H Piercing",
        "Riposte",
        "Round Kick",
        "Safe Fall",
        "Sense Heading",
        "Singing",
        "Sneak",
        "Specialize Abjure",
        "Specialize Alteration",
        "Specialize Conjuration",
        "Specialize Divination",
        "Specialize Evocation",
        "Pick Pockets",
        "Stringed Instruments",
        "Swimming",
        "Throwing",
        "Tiger Claw",
        "Tracking",
        "Wind Instruments",
        "Fishing",
        "Make Poison",
        "Tinkering",
        "Research",
        "Alchemy",
        "Baking",
        "Tailoring",
        "Sense Traps",
        "Blacksmithing",
        "Fletching",
        "Brewing",
        "Alcohol Tolerance",
        "Begging",
        "Jewelry Making",
        "Pottery",
        "Percussion Instruments",
        "Intimidation",
        "Berserking",
        "Taunt",
        "Frenzy",
        "Remove Trap",
        "Triple Attack",
        "2H Piercing",
        "Cleave",
        null,
        null,
        "Smite",
        "Reave",
    ];

    private static readonly string?[] Innates =
    [
        null,
        "Awareness",
        "Bash Door",
        "Breathe Fire",
        "Harmony",
        "Harm Touch",
        "Infravision",
        "Lay Hands",
        "Lore",
        "No Bash",
        "Regeneration",
        "Slam",
        "Surprise",
        "Ultravision",
        "Inspect",
        "Open",
        "Reveal Trap",
    ];
}
