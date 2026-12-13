using System.Globalization;

namespace EqlLoadouts.Core.Content;

/// <summary>
/// Spells a character has scribed, from the game's spellbook export. The game writes one file per class,
/// such as Zenator_rivervale-SHM-Spellbook.txt, with a level and a spell name on each line, separated by a tab.
/// Every export for the character is read, so a spell in any of them counts.
/// </summary>
public sealed class SpellbookExport
{
    public const string Command = "/outputfile spellbook";

    private readonly HashSet<string> _names;

    private SpellbookExport(HashSet<string> names, DateTime writtenAt)
    {
        _names = names;
        WrittenAt = writtenAt;
    }

    /// <summary>When the newest export was written.</summary>
    public DateTime WrittenAt { get; }

    public int Count => _names.Count;

    /// <summary>Matches both the per-class name, Zenator_rivervale-SHM-Spellbook.txt, and Zenator_rivervale-Spellbook.txt.</summary>
    public static string FilePattern(string character, string server) => $"{character}_{server}-*Spellbook.txt";

    public static SpellbookExport? TryLoad(string? gameDirectory, string character, string server)
        => TryLoad(gameDirectory, [character], server);

    /// <summary>A character and its aliases share one spellbook, so the exports under every name are combined.</summary>
    public static SpellbookExport? TryLoad(string? gameDirectory, IReadOnlyList<string> characters, string server)
    {
        if (string.IsNullOrWhiteSpace(gameDirectory) || !Directory.Exists(gameDirectory))
        {
            return null;
        }

        try
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var newest = DateTime.MinValue;
            var any = false;
            foreach (var character in characters)
            {
                var prefix = $"{character}_{server}-";
                foreach (var path in Directory.EnumerateFiles(gameDirectory, FilePattern(character, server)))
                {
                    var file = Path.GetFileName(path);
                    if (!file.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                        || !file.EndsWith("Spellbook.txt", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    any = true;
                    names.UnionWith(Parse(File.ReadLines(path), DateTime.MinValue)._names);
                    var written = File.GetLastWriteTime(path);
                    if (written > newest)
                    {
                        newest = written;
                    }
                }
            }

            return any ? new SpellbookExport(names, newest) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static SpellbookExport Parse(IEnumerable<string> lines, DateTime writtenAt)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines)
        {
            var tab = line.IndexOf('\t');
            if (tab <= 0
                || !int.TryParse(line.AsSpan(0, tab).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out _))
            {
                continue;
            }

            var name = line[(tab + 1)..].Trim();
            if (name.Length > 0)
            {
                names.Add(name);
            }
        }

        return new SpellbookExport(names, writtenAt);
    }

    public bool Has(SpellInfo spell) => _names.Contains(spell.Name);

    public bool Has(string name) => _names.Contains(name);
}
