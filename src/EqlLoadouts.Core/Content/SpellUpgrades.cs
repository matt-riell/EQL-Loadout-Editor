namespace EqlLoadouts.Core.Content;

/// <summary>
/// A gem upgrade is a later spell in the same line, such as Drain Soul after Drain Spirit,
/// when that spell is also measurably better. Otherwise a similar spell from another line is compared.
/// Direct damage, heals, and damage over time are ranked by <see cref="Score"/>: the power-adjusted
/// amount per second weighed against the power-adjusted mana per second. Both are divided by how
/// long the spell takes: its cast, then the longer of recovery and reuse. A spell that ticks
/// also occupies its duration when that outlasts the cast cycle. Buffs, debuffs, and utility spells are
/// ranked by strength: every effect the gem's spell has must be at least as strong, and the duration at least as long.
/// The category, the resist, and the intended target all have to match, so a regen is not replaced by a heal.
/// A candidate that adds a drawback, or drops an effect the gem's spell has, is never offered.
/// A gain under the minimum (<see cref="MinimumGain"/> unless the caller passes another) is not worth a gem swap, and one spell is offered to one gem at most.
/// </summary>
public static class SpellUpgrades
{
    /// <summary>The default minimum: an upgrade must score at least this many times the gem's spell. 1.05 is a 5% gain.</summary>
    public const double MinimumGain = 1.05;

    /// <summary>How a gain was measured.</summary>
    public enum Measure
    {
        /// <summary>Damage or healing per second weighed against mana per second.</summary>
        Score,

        /// <summary>Effect amounts and duration of a buff, debuff, or utility spell.</summary>
        Strength,

        /// <summary>Nothing comparable, so the later spell in the line is taken.</summary>
        Level,
    }

    /// <summary>
    /// What the upgrade changes. <see cref="Ratio"/> is the upgrade's measure over the gem's (1.18 is 18% better).
    /// <see cref="Output"/> and <see cref="Mana"/> are the per-second changes for damage and healing (0.18 is 18% more), null when not measured.
    /// </summary>
    public readonly record struct UpgradeGain(Measure Measure, double Ratio, double? Output, double? Mana, bool AddsEffects);

    public readonly record struct GemUpgrade(int GemNumber, SpellInfo Spell, UpgradeGain Gain);

    private readonly record struct Option(SpellInfo Spell, int Scribe, UpgradeGain Gain);

    public static IReadOnlyList<GemUpgrade> Find(
        IReadOnlyList<SpellInfo?> gems,
        IReadOnlyList<SpellInfo> castable,
        IReadOnlyList<int> classes,
        int level,
        Func<SpellInfo, int> power,
        double minimumGain = MinimumGain,
        Func<int, SpellInfo?>? lookup = null)
    {
        var memorized = new HashSet<int>();
        foreach (var gem in gems)
        {
            if (gem is not null)
            {
                memorized.Add(gem.Id);
            }
        }

        var options = new List<Option>?[gems.Count];
        for (var index = 0; index < gems.Count; index++)
        {
            var current = gems[index];
            if (current is null || ScribeLevel(current, classes, level, power(current)) is not { } currentLevel)
            {
                continue;
            }

            var choices = LineOptions(current, currentLevel, castable, memorized, classes, level, power, minimumGain, lookup);
            choices.AddRange(SimilarOptions(current, castable, memorized, classes, level, power, minimumGain, lookup));
            options[index] = choices;
        }

        return Assign(options);
    }

    /// <summary>
    /// The upgrades <see cref="Find"/> picks from every usable spell, kept only where the pick isn't scribed.
    /// A gem gets one only when the best spell for it is missing from the book; when the best is scribed,
    /// the normal upgrade already offers it.
    /// </summary>
    public static IReadOnlyList<GemUpgrade> FindUnscribed(
        IReadOnlyList<SpellInfo?> gems,
        IReadOnlyList<SpellInfo> usable,
        Func<SpellInfo, bool> scribed,
        IReadOnlyList<int> classes,
        int level,
        Func<SpellInfo, int> power,
        double minimumGain = MinimumGain,
        Func<int, SpellInfo?>? lookup = null)
        => Find(gems, usable, classes, level, power, minimumGain, lookup).Where(upgrade => !scribed(upgrade.Spell)).ToList();

    /// <summary>
    /// Each gem takes its first choice that no other gem has taken. When two gems want the same spell,
    /// the gem that gains more from it gets it and the other falls back to its next choice.
    /// </summary>
    private static List<GemUpgrade> Assign(List<Option>?[] options)
    {
        var assigned = new Option?[options.Length];
        var taken = new HashSet<int>();
        while (true)
        {
            var bestGem = -1;
            Option best = default;
            for (var index = 0; index < options.Length; index++)
            {
                if (assigned[index] is not null || options[index] is not { } choices)
                {
                    continue;
                }

                foreach (var choice in choices)
                {
                    if (taken.Contains(choice.Spell.Id))
                    {
                        continue;
                    }

                    if (bestGem < 0 || choice.Gain.Ratio > best.Gain.Ratio)
                    {
                        bestGem = index;
                        best = choice;
                    }

                    break;
                }
            }

            if (bestGem < 0)
            {
                break;
            }

            assigned[bestGem] = best;
            taken.Add(best.Spell.Id);
        }

        var found = new List<GemUpgrade>();
        for (var index = 0; index < assigned.Length; index++)
        {
            if (assigned[index] is { } option)
            {
                found.Add(new GemUpgrade(index + 1, option.Spell, option.Gain));
            }
        }

        return found;
    }

    /// <summary>Best first: the larger gain, then the higher scribe level, then the lower spell id.</summary>
    private static void Rank(List<Option> options)
        => options.Sort((left, right) =>
        {
            var byGain = right.Gain.Ratio.CompareTo(left.Gain.Ratio);
            if (byGain != 0)
            {
                return byGain;
            }

            var byLevel = right.Scribe.CompareTo(left.Scribe);
            return byLevel != 0 ? byLevel : left.Spell.Id.CompareTo(right.Spell.Id);
        });

    private static List<Option> LineOptions(
        SpellInfo current,
        int currentLevel,
        IReadOnlyList<SpellInfo> castable,
        HashSet<int> memorized,
        IReadOnlyList<int> classes,
        int level,
        Func<SpellInfo, int> power,
        double minimumGain,
        Func<int, SpellInfo?>? lookup)
    {
        var options = new List<Option>();
        if (current.SpellLineId <= 0)
        {
            return options;
        }

        var currentPower = power(current);
        var currentScore = CombatKind(current, level) ? Score(current, level, currentPower) : 0;
        foreach (var candidate in castable)
        {
            if (candidate.Id == current.Id
                || candidate.SpellLineId != current.SpellLineId
                || memorized.Contains(candidate.Id)
                || candidate.Category != current.Category
                || !SpellPresentation.SameTarget(current.Casting, candidate.Casting)
                || AddsHarm(current, candidate, level)
                || AddsIllusion(current, candidate, level)
                || LosesEffect(current, candidate, level, lookup)
                || ScribeLevel(candidate, classes, level, power(candidate)) is not { } scribe
                || scribe <= currentLevel)
            {
                continue;
            }

            var candidatePower = power(candidate);
            if (currentScore > 0)
            {
                if (ScoreGain(current, currentPower, candidate, candidatePower, level, minimumGain) is { } gain)
                {
                    options.Add(new Option(candidate, scribe, gain));
                }

                continue;
            }

            var strength = Strength(current, currentPower, candidate, candidatePower, level, lookup);
            if (!strength.Measured)
            {
                if (!strength.Dominates)
                {
                    continue;
                }

                options.Add(new Option(candidate, scribe, new UpgradeGain(Measure.Level, 1, null, null, strength.AddsEffects)));
            }
            else if (strength.Dominates && (strength.Ratio >= minimumGain && strength.Ratio > 1 || strength.AddsEffects))
            {
                options.Add(new Option(candidate, scribe, new UpgradeGain(Measure.Strength, strength.Ratio, null, null, strength.AddsEffects)));
            }
            else if (strength.Dominates && strength.LastsLonger)
            {
                // Same effects, longer duration: a later rank of the line, but not a measured gain.
                options.Add(new Option(candidate, scribe, new UpgradeGain(Measure.Level, 1, null, null, strength.AddsEffects)));
            }
        }

        Rank(options);
        return options;
    }

    private static List<Option> SimilarOptions(
        SpellInfo current,
        IReadOnlyList<SpellInfo> castable,
        HashSet<int> memorized,
        IReadOnlyList<int> classes,
        int level,
        Func<SpellInfo, int> power,
        double minimumGain,
        Func<int, SpellInfo?>? lookup)
    {
        var options = new List<Option>();
        var kind = SpellScale.KindOf(current, level);
        if (kind is SpellScale.Kind.Utility)
        {
            return options;
        }

        var combat = IsCombat(kind);
        var currentPower = power(current);
        if (combat && Score(current, level, currentPower) <= 0)
        {
            return options;
        }

        foreach (var candidate in castable)
        {
            if (candidate.Id == current.Id
                || memorized.Contains(candidate.Id)
                || candidate.SpellLineId == current.SpellLineId && current.SpellLineId > 0
                || candidate.Category != current.Category
                || !combat && candidate.Subcategory != current.Subcategory
                || SpellScale.KindOf(candidate, level) != kind
                || candidate.Casting.Resist != current.Casting.Resist
                || !SpellPresentation.SameTarget(current.Casting, candidate.Casting)
                || AddsHarm(current, candidate, level)
                || AddsIllusion(current, candidate, level)
                || LosesEffect(current, candidate, level, lookup)
                || ScribeLevel(candidate, classes, level, power(candidate)) is not { } scribe)
            {
                continue;
            }

            var candidatePower = power(candidate);
            if (combat)
            {
                if (ScoreGain(current, currentPower, candidate, candidatePower, level, minimumGain) is { } gain)
                {
                    options.Add(new Option(candidate, scribe, gain));
                }

                continue;
            }

            var strength = Strength(current, currentPower, candidate, candidatePower, level, lookup);
            if (strength.Measured && strength.Dominates && (strength.Ratio >= minimumGain && strength.Ratio > 1 || strength.AddsEffects))
            {
                options.Add(new Option(candidate, scribe, new UpgradeGain(Measure.Strength, strength.Ratio, null, null, strength.AddsEffects)));
            }
        }

        Rank(options);
        return options;
    }

    private static UpgradeGain? ScoreGain(SpellInfo current, int currentPower, SpellInfo candidate, int candidatePower, int level, double minimumGain)
    {
        var currentScore = Score(current, level, currentPower);
        var candidateScore = Score(candidate, level, candidatePower);
        if (currentScore <= 0 || candidateScore <= currentScore || candidateScore < currentScore * minimumGain)
        {
            return null;
        }

        var output = Change(PerSecond(current, level, currentPower), PerSecond(candidate, level, candidatePower));
        var mana = Change(ManaPerSecond(current, level, currentPower), ManaPerSecond(candidate, level, candidatePower));
        return new UpgradeGain(Measure.Score, candidateScore / currentScore, output, mana, AddsEffect(current, candidate, level));
    }

    private static double? Change(double before, double after)
        => before > 0 && after > 0 ? after / before - 1 : null;

    /// <summary>Short text for the upgrade card, such as "+18% DPS, +6% MPS" or "+12% stronger, adds effects".</summary>
    public static string Describe(UpgradeGain gain, SpellScale.Kind kind)
    {
        var parts = new List<string>();
        switch (gain.Measure)
        {
            case Measure.Score:
                var rate = kind is SpellScale.Kind.Heal or SpellScale.Kind.Hot ? "HPS" : "DPS";
                if (gain.Output is { } output)
                {
                    parts.Add(Percent(output) + " " + rate);
                }

                if (gain.Mana is { } mana)
                {
                    parts.Add(Percent(mana) + " MPS");
                }

                if (parts.Count == 0)
                {
                    parts.Add(Percent(gain.Ratio - 1) + " score");
                }

                break;
            case Measure.Strength:
                if (Math.Round((gain.Ratio - 1) * 100, MidpointRounding.AwayFromZero) >= 1)
                {
                    parts.Add(Percent(gain.Ratio - 1) + " stronger");
                }

                break;
            case Measure.Level:
                parts.Add("Later in this spell line");
                break;
        }

        if (gain.AddsEffects)
        {
            parts.Add("adds effects");
        }

        if (parts.Count == 0)
        {
            return string.Empty;
        }

        var text = string.Join(", ", parts);
        return char.ToUpperInvariant(text[0]) + text[1..];
    }

    private static string Percent(double change)
    {
        var rounded = Math.Round(change * 100, MidpointRounding.AwayFromZero);
        return (rounded >= 0 ? "+" : string.Empty) + rounded.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "%";
    }

    private readonly record struct StrengthResult(bool Measured, bool Dominates, double Ratio, bool AddsEffects, bool LastsLonger);

    /// <summary>
    /// Compares the measured effects (stats, armor, resists, attack speed, movement, mana, health, stun length), the value of
    /// each proc, and the power-adjusted duration. The candidate dominates when every one of them is at least as strong in the
    /// same direction. The ratio is the geometric mean of candidate over current across them. Duration only counts toward the
    /// ratio when an effect or proc also got stronger, so a buff that merely lasts longer is not a stronger buff.
    /// </summary>
    private static StrengthResult Strength(SpellInfo current, int currentPower, SpellInfo candidate, int candidatePower, int level, Func<int, SpellInfo?>? lookup)
    {
        var before = MeasuredEffects(current, level);
        var after = MeasuredEffects(candidate, level);
        var adds = AddsEffect(current, candidate, level);
        var dominates = true;
        var improved = false;
        var logSum = 0d;
        var count = 0;
        foreach (var (spa, amount) in before)
        {
            if (!after.TryGetValue(spa, out var other) || Math.Sign(other) != Math.Sign(amount) || Math.Abs(other) < Math.Abs(amount))
            {
                dominates = false;
                if (!after.TryGetValue(spa, out other) || Math.Sign(other) != Math.Sign(amount))
                {
                    continue;
                }
            }

            improved |= Math.Abs(other) > Math.Abs(amount);
            logSum += Math.Log((double)Math.Abs(other) / Math.Abs(amount));
            count++;
        }

        var procRatios = ProcRatios(current, candidate, level, lookup);
        foreach (var ratio in procRatios)
        {
            if (ratio is not { } value || value < 1)
            {
                dominates = false;
                if (ratio is null)
                {
                    continue;
                }
            }

            improved |= ratio > 1;
            logSum += Math.Log(ratio!.Value);
            count++;
        }

        var currentKind = SpellScale.KindOf(current, level);
        var candidateKind = SpellScale.KindOf(candidate, level);
        var currentTicks = SpellScale.DurationTicks(SpellPresentation.Ticks(level, current.DurationFormula, current.Duration), currentPower, currentKind);
        var candidateTicks = SpellScale.DurationTicks(SpellPresentation.Ticks(level, candidate.DurationFormula, candidate.Duration), candidatePower, candidateKind);
        var longer = false;
        if (current.IsPermanent)
        {
            dominates &= candidate.IsPermanent;
        }
        else if (currentTicks > 0)
        {
            if (candidate.IsPermanent)
            {
                candidateTicks = currentTicks;
            }

            if (candidateTicks < currentTicks)
            {
                dominates = false;
            }

            longer = candidateTicks > currentTicks;
            if (candidateTicks > 0 && improved)
            {
                logSum += Math.Log((double)candidateTicks / currentTicks);
                count++;
            }
        }

        var measured = before.Count > 0 || procRatios.Count > 0;
        return new StrengthResult(measured, dominates, count == 0 ? 1 : Math.Exp(logSum / count), adds, longer);
    }

    /// <summary>
    /// For each proc of the gem's spell, how the candidate's best proc of the same kind compares: the same spell at a
    /// different rate, or the damage or healing of the spell it casts times its rate. Null when the candidate has no proc
    /// of that kind or the two cannot be compared.
    /// </summary>
    private static List<double?> ProcRatios(SpellInfo current, SpellInfo candidate, int level, Func<int, SpellInfo?>? lookup)
    {
        var ratios = new List<double?>();
        var offered = SpellPresentation.Procs(candidate);
        foreach (var proc in SpellPresentation.Procs(current))
        {
            double? best = null;
            var currentValue = ProcValue(proc, level, lookup);
            foreach (var other in offered)
            {
                if (other.Spa != proc.Spa)
                {
                    continue;
                }

                double? ratio = other.SpellId == proc.SpellId
                    ? RateFactor(other.RateModifier) / RateFactor(proc.RateModifier)
                    : currentValue is { } mine && ProcValue(other, level, lookup) is { } theirs ? theirs / mine : null;
                if (ratio > (best ?? 0))
                {
                    best = ratio;
                }
            }

            ratios.Add(best);
        }

        return ratios;
    }

    /// <summary>Damage or healing of the spell a proc casts, scaled by its rate modifier. Null when it does neither.</summary>
    private static double? ProcValue(SpellPresentation.ProcEffect proc, int level, Func<int, SpellInfo?>? lookup)
    {
        if (lookup?.Invoke(proc.SpellId) is not { } spell)
        {
            return null;
        }

        var amount = 0;
        foreach (var effect in SpellPresentation.EffectsAt(spell, level))
        {
            if (effect.Spa is 0 or 79)
            {
                amount += Math.Abs(effect.Amount);
            }
        }

        return amount > 0 ? amount * RateFactor(proc.RateModifier) : null;
    }

    private static double RateFactor(int modifier) => Math.Max(100 + modifier, 1) / 100d;

    /// <summary>An illusion changes how the character looks; offering one in place of a spell without it is not an upgrade.</summary>
    private static bool AddsIllusion(SpellInfo current, SpellInfo candidate, int level)
        => HasIllusion(candidate, level) && !HasIllusion(current, level);

    private static bool HasIllusion(SpellInfo spell, int level)
    {
        foreach (var effect in SpellPresentation.EffectsAt(spell, level))
        {
            if (effect.Spa == Illusion)
            {
                return true;
            }
        }

        return false;
    }

    private const int Illusion = 58;

    /// <summary>Signed amount per measured effect. Attack speed is the change from 100, so 70 is -30.</summary>
    private static Dictionary<int, int> MeasuredEffects(SpellInfo spell, int level)
    {
        var effects = new Dictionary<int, int>();
        foreach (var effect in SpellPresentation.EffectsAt(spell, level))
        {
            if (!SpellPresentation.IsMeasuredEffect(effect.Spa))
            {
                continue;
            }

            var amount = effect.Spa == 11 && effect.Amount > 0 ? effect.Amount - 100 : effect.Amount;
            if (amount != 0)
            {
                effects[effect.Spa] = effects.GetValueOrDefault(effect.Spa) + amount;
            }
        }

        return effects;
    }

    /// <summary>
    /// Effects the caster may be counting on, by effect and direction. Damage and healing are left to the score.
    /// </summary>
    private static HashSet<(int Spa, int Direction)> Kept(SpellInfo spell, int level)
    {
        var kept = new HashSet<(int, int)>();
        foreach (var effect in SpellPresentation.EffectsAt(spell, level))
        {
            if (effect.Spa is 0 or 79 or 100)
            {
                continue;
            }

            var amount = effect.Spa == 11 && effect.Amount > 0 ? effect.Amount - 100 : effect.Amount;
            if (amount != 0)
            {
                kept.Add((effect.Spa, Math.Sign(amount)));
            }
        }

        return kept;
    }

    /// <summary>
    /// A candidate that drops a stun, snare, cure, or any other effect of the gem's spell is a tradeoff, not an upgrade.
    /// So is one whose proc is weaker, or casts a different spell that cannot be compared.
    /// </summary>
    private static bool LosesEffect(SpellInfo current, SpellInfo candidate, int level, Func<int, SpellInfo?>? lookup)
    {
        var after = Kept(candidate, level);
        foreach (var effect in Kept(current, level))
        {
            if (!after.Contains(effect))
            {
                return true;
            }
        }

        foreach (var ratio in ProcRatios(current, candidate, level, lookup))
        {
            if (ratio is not { } value || value < 1)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>New effects the candidate brings. An illusion is a side effect, not a benefit.</summary>
    private static bool AddsEffect(SpellInfo current, SpellInfo candidate, int level)
    {
        var before = Kept(current, level);
        foreach (var effect in Kept(candidate, level))
        {
            if (effect.Spa != Illusion && !before.Contains(effect))
            {
                return true;
            }
        }

        return false;
    }

    private static int ScaledAmount(SpellInfo spell, SpellScale.Kind kind, int level, int power)
    {
        var overTime = kind is SpellScale.Kind.Dot or SpellScale.Kind.Hot;
        var ticks = Math.Max(SpellScale.DurationTicks(SpellPresentation.Ticks(level, spell.DurationFormula, spell.Duration), power, kind), 1);
        var total = 0;
        foreach (var effect in SpellPresentation.EffectsAt(spell, level))
        {
            var overTimeHit = effect.Spa is 0 or 100 && overTime;
            var hit = effect.Spa is 0 or 100 || effect.Spa == 79 && !overTime;
            if (!hit || effect.Amount == 0)
            {
                continue;
            }

            if (kind is SpellScale.Kind.Heal or SpellScale.Kind.Hot)
            {
                if (effect.Amount < 0)
                {
                    continue;
                }
            }
            else if (effect.Amount > 0)
            {
                continue;
            }

            var grown = SpellScale.Grow(Math.Abs(effect.Amount), power, SpellScale.AmountPerRank(kind, overTimeHit));
            total += overTimeHit ? grown * ticks : grown;
        }

        return total;
    }

    /// <summary>
    /// How much mana per second counts against output in <see cref="Score"/>. At 0.5 a spell has to
    /// add more output than the square root of its extra mana: twice the mana per second breaks even
    /// at about 41% more damage or healing per second.
    /// </summary>
    public const double ManaWeight = 0.5;

    /// <summary>Power-adjusted damage or healing divided by the seconds until that spell can land again. Zero when the spell is not damage or healing.</summary>
    public static double PerSecond(SpellInfo spell, int level, int power)
    {
        var kind = SpellScale.KindOf(spell, level);
        var amount = ScaledAmount(spell, kind, level, power);
        if (amount <= 0)
        {
            return 0;
        }

        var seconds = CycleSeconds(spell, kind, level, power);
        return seconds <= 0 ? amount : amount / seconds;
    }

    /// <summary>
    /// Power-adjusted mana divided by the same seconds <see cref="PerSecond"/> uses, so for a spell that
    /// ticks it is the mana needed to keep it running. Zero when the spell is not damage or healing or costs no mana.
    /// </summary>
    public static double ManaPerSecond(SpellInfo spell, int level, int power)
    {
        var kind = SpellScale.KindOf(spell, level);
        if (!IsCombat(kind))
        {
            return 0;
        }

        var mana = SpellScale.Mana(spell.Casting.Mana, power, kind);
        if (mana <= 0)
        {
            return 0;
        }

        var seconds = CycleSeconds(spell, kind, level, power);
        return seconds <= 0 ? mana : mana / seconds;
    }

    /// <summary>
    /// Damage or healing per second weighed against mana per second: PerSecond / ManaPerSecond^<see cref="ManaWeight"/>.
    /// This is a weighted geometric mean of output per second and output per mana. Mana per second below one is
    /// counted as one, so a free or nearly free spell is ranked by its output alone. Zero when the spell is not damage or healing.
    /// </summary>
    public static double Score(SpellInfo spell, int level, int power)
    {
        var rate = PerSecond(spell, level, power);
        if (rate <= 0)
        {
            return 0;
        }

        var mana = Math.Max(ManaPerSecond(spell, level, power), 1);
        return rate / Math.Pow(mana, ManaWeight);
    }

    /// <summary>Cast, then the longer of recovery and reuse. A spell that ticks occupies its duration when that is longer.</summary>
    private static double CycleSeconds(SpellInfo spell, SpellScale.Kind kind, int level, int power)
    {
        var overTime = kind is SpellScale.Kind.Dot or SpellScale.Kind.Hot;
        var castCut = kind == SpellScale.Kind.Nuke ? 2 : 4;
        var cast = Seconds(spell.Casting.CastTime, power, castCut);
        var recovery = Seconds(spell.Casting.RecoveryTime, power, 2);
        var reuse = Seconds(spell.Casting.RecastTime, power, 2);
        var cycle = cast + Math.Max(recovery, reuse);
        var ticks = SpellScale.DurationTicks(SpellPresentation.Ticks(level, spell.DurationFormula, spell.Duration), power, kind);
        var duration = ticks > 0 ? ticks * 6d : 0;
        return overTime ? Math.Max(duration, cycle) : cycle;
    }

    /// <summary>A new slow, snare, or other penalty is a tradeoff the caster has to weigh, so it is not offered as an upgrade.</summary>
    private static bool AddsHarm(SpellInfo current, SpellInfo candidate, int level)
    {
        var present = Harms(current, level);
        foreach (var spa in Harms(candidate, level))
        {
            if (!present.Contains(spa))
            {
                return true;
            }
        }

        return false;
    }

    private static HashSet<int> Harms(SpellInfo spell, int level)
    {
        var harms = new HashSet<int>();
        var beneficial = spell.GoodEffect != 0;
        foreach (var effect in SpellPresentation.EffectsAt(spell, level))
        {
            var harmful = effect.Spa switch
            {
                0 or 79 or 100 => beneficial ? effect.Amount < 0 : effect.Amount > 0,
                11 => effect.Amount is > 0 and < 100,
                21 => effect.Amount > 0,
                _ => effect.Amount < 0,
            };
            if (harmful)
            {
                harms.Add(effect.Spa);
            }
        }

        return harms;
    }

    private static bool CombatKind(SpellInfo spell, int level)
        => IsCombat(SpellScale.KindOf(spell, level));

    private static bool IsCombat(SpellScale.Kind kind)
        => kind is SpellScale.Kind.Nuke or SpellScale.Kind.Heal or SpellScale.Kind.Dot or SpellScale.Kind.Hot;

    private static double Seconds(int milliseconds, int rank, int cutPerRank)
    {
        if (milliseconds <= 0)
        {
            return 0;
        }

        if (rank <= 0)
        {
            return milliseconds / 1000d;
        }

        var percent = 100 - cutPerRank * Math.Clamp(rank, 0, SpellPower.MaxRank);
        return milliseconds * percent / 100d / 1000d;
    }

    /// <summary>
    /// The lowest base level among the classes that can use the spell at <paramref name="level"/>.
    /// A ranked spell is usable at its effective level, but the base level still orders a spell line.
    /// </summary>
    private static int? ScribeLevel(SpellInfo spell, IReadOnlyList<int> classes, int level, int power)
    {
        int? scribe = null;
        foreach (var index in classes)
        {
            if (spell.LevelFor(index) is { } required
                && SpellPower.EffectiveLevel(required, power) <= level
                && (scribe is null || required < scribe))
            {
                scribe = required;
            }
        }

        return scribe;
    }
}
