using System.Globalization;

namespace EqlLoadouts.Core.Content;

/// <summary>A focus such as Mana Preservation III, with the limits spells_us.txt gives it.</summary>
public sealed class FocusEffect
{
    public const int Damage = 124;
    public const int Healing = 125;
    public const int Haste = 127;
    public const int Duration = 128;
    public const int Range = 129;
    public const int Reagents = 131;
    public const int Mana = 132;

    private const int LimitMaxLevel = 134;
    private const int LimitResist = 135;
    private const int LimitTarget = 136;
    private const int LimitEffect = 137;
    private const int LimitType = 138;
    private const int LimitSpell = 139;
    private const int LimitMinDuration = 140;
    private const int LimitInstant = 141;
    private const int LimitMinLevel = 142;
    private const int LimitMinCastTime = 143;

    private readonly IReadOnlyList<(int Spa, int Base, int Limit)> _limits;

    private FocusEffect(string name, int spa, double percent, IReadOnlyList<(int, int, int)> limits)
    {
        Name = name;
        (Family, Rank) = SplitRank(name);
        Spa = spa;
        Percent = percent;
        _limits = limits;
    }

    public string Name { get; }

    /// <summary>The name without its rank. Only one focus of a family is counted.</summary>
    public string Family { get; }

    public int Rank { get; }

    public int Spa { get; }

    /// <summary>Strength on a spell within the level cap. A focus with a random range uses its middle.</summary>
    public double Percent { get; }

    /// <summary>Reads a focus by name, or returns null when the spell file has no such focus or its effect isn't one the app can compare.</summary>
    public static FocusEffect? Find(SpellCatalog catalog, string name)
    {
        if (!catalog.TryGetByName(name, out var spell))
        {
            return null;
        }

        var slots = Slots(spell);
        foreach (var (spa, low, high) in slots)
        {
            if (spa is Damage or Healing or Haste or Duration or Range or Reagents or Mana)
            {
                var percent = high > low ? (low + high) / 2.0 : low;
                return percent > 0 ? new FocusEffect(spell.Name, spa, percent, slots) : null;
            }
        }

        return null;
    }

    /// <summary>Percent this focus gives one spell. Zero when a limit leaves the spell out.</summary>
    public double PercentFor(SpellInfo spell, int spellLevel, int casterLevel)
    {
        var effects = Slots(spell).Where(slot => slot.Spa != 254 && (slot.Spa != 10 || slot.Base != 0)).Select(slot => slot.Spa).ToHashSet();
        var ticks = SpellPresentation.Ticks(casterLevel, spell.DurationFormula, spell.Duration);
        var percent = Percent;
        if (!Allows(LimitEffect, effects.Contains) || !Allows(LimitTarget, target => target == spell.Casting.Target)
            || !Allows(LimitResist, resist => resist == spell.Casting.Resist) || !Allows(LimitSpell, id => id == spell.Id))
        {
            return 0;
        }

        foreach (var (spa, value, extra) in _limits)
        {
            switch (spa)
            {
                case LimitMaxLevel when spellLevel > value:
                    percent *= extra > 0 ? Math.Max(0, 1 - (spellLevel - value) * extra / 100.0) : 0;
                    break;
                case LimitMinLevel when spellLevel < value:
                case LimitType when (value == 0) != (spell.GoodEffect == 0):
                case LimitMinDuration when ticks >= 0 && ticks < value:
                case LimitInstant when (value == 1) != (ticks == 0):
                case LimitMinCastTime when spell.Casting.CastTime < value:
                    return 0;
            }
        }

        return percent;
    }

    /// <summary>Splits "Mana Preservation III" into its family and 3. A name without a roman rank keeps rank 0.</summary>
    public static (string Family, int Rank) SplitRank(string name)
    {
        var space = name.LastIndexOf(' ');
        var rank = space <= 0 ? 0 : name[(space + 1)..] switch
        {
            "I" => 1,
            "II" => 2,
            "III" => 3,
            "IV" => 4,
            "V" => 5,
            _ => 0,
        };
        return rank == 0 ? (name, 0) : (name[..space], rank);
    }

    // A negative value leaves matching spells out. When any value is not negative, a spell has to match one of those.
    private bool Allows(int spa, Func<int, bool> matches)
    {
        var limits = _limits.Where(limit => limit.Spa == spa).Select(limit => limit.Base).ToList();
        return !limits.Any(value => value < 0 && matches(-value))
            && (!limits.Any(value => value >= 0) || limits.Any(value => value >= 0 && matches(value)));
    }

    private static List<(int Spa, int Base, int Limit)> Slots(SpellInfo spell)
    {
        var slots = new List<(int, int, int)>();
        foreach (var part in spell.Casting.Effects.Split('$', StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = part.Split('|');
            if (fields.Length >= 4 && Read(fields[1], out var spa) && Read(fields[2], out var value) && Read(fields[3], out var limit))
            {
                slots.Add((spa, value, limit));
            }
        }

        return slots;
    }

    private static bool Read(string text, out int value) => int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
}
