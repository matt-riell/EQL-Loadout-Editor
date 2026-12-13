namespace EqlLoadouts.Core.Loadouts;

/// <summary>
/// An account has one character on each server. Any other name it lists on that server is an alias:
/// the same character under another name, with the same loadouts, items, spells and level.
/// The game lists every name in <c>{account}_characters.ini</c>, as <c>Character0=Lodark,rivervale</c>,
/// and only the character has loadout files. So on each server, the name with loadout files is the character
/// and every other name is one of its aliases.
/// </summary>
public sealed class CharacterAliases
{
    public const string AccountFilePattern = "*_characters.ini";

    public static readonly CharacterAliases None = new(new Dictionary<(string, string), string>(NameComparer.Instance));

    private readonly Dictionary<(string Name, string Server), string> _characterOf;

    private CharacterAliases(Dictionary<(string Name, string Server), string> characterOf)
    {
        _characterOf = characterOf;
    }

    public int Count => _characterOf.Count;

    /// <summary>Reads every account file in the game folder.</summary>
    public static CharacterAliases Read(string? gameDirectory, IEnumerable<LoadoutId> loadouts)
    {
        if (string.IsNullOrWhiteSpace(gameDirectory) || !Directory.Exists(gameDirectory))
        {
            return None;
        }

        var accounts = new List<IReadOnlyList<(string Name, string Server)>>();
        try
        {
            foreach (var path in Directory.EnumerateFiles(gameDirectory, AccountFilePattern, SearchOption.TopDirectoryOnly))
            {
                try
                {
                    accounts.Add(ParseAccountFile(File.ReadLines(path)));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // An unreadable account file only loses its aliases.
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return None;
        }

        return Build(accounts, loadouts);
    }

    /// <summary>Links each alias to the one name on its account and server that has loadout files.</summary>
    public static CharacterAliases Build(IEnumerable<IReadOnlyList<(string Name, string Server)>> accounts, IEnumerable<LoadoutId> loadouts)
    {
        var owners = new HashSet<(string, string)>(NameComparer.Instance);
        foreach (var id in loadouts)
        {
            owners.Add((id.Character, id.Server));
        }

        var characterOf = new Dictionary<(string, string), string>(NameComparer.Instance);
        foreach (var account in accounts)
        {
            foreach (var server in account.GroupBy(entry => entry.Server, StringComparer.OrdinalIgnoreCase))
            {
                var names = server.Select(entry => entry.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                var characters = names.Where(name => owners.Contains((name, server.Key))).ToList();
                if (characters.Count != 1)
                {
                    // No character yet, or more than one name with loadouts: nothing can be linked safely.
                    continue;
                }

                foreach (var alias in names)
                {
                    if (!string.Equals(alias, characters[0], StringComparison.OrdinalIgnoreCase))
                    {
                        characterOf[(alias, server.Key)] = characters[0];
                    }
                }
            }
        }

        return new CharacterAliases(characterOf);
    }

    /// <summary>Reads the <c>CharacterN=Name,server</c> lines.</summary>
    public static IReadOnlyList<(string Name, string Server)> ParseAccountFile(IEnumerable<string> lines)
    {
        var entries = new List<(string, string)>();
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            var equals = line.IndexOf('=');
            if (equals <= 0 || !line.StartsWith("Character", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var value = line[(equals + 1)..];
            var comma = value.LastIndexOf(',');
            if (comma <= 0 || comma >= value.Length - 1)
            {
                continue;
            }

            var name = value[..comma].Trim();
            var server = value[(comma + 1)..].Trim();
            if (name.Length > 0 && server.Length > 0)
            {
                entries.Add((name, server));
            }
        }

        return entries;
    }

    /// <summary>The character a name belongs to: the character itself for a name that is not an alias.</summary>
    public string CharacterFor(string name, string server)
        => _characterOf.TryGetValue((name, server), out var character) ? character : name;

    public bool IsAlias(string name, string server) => _characterOf.ContainsKey((name, server));

    /// <summary>The character's own name first, then each of its aliases on that server.</summary>
    public IReadOnlyList<string> NamesFor(string character, string server)
    {
        var names = new List<string> { character };
        foreach (var pair in _characterOf)
        {
            if (string.Equals(pair.Key.Server, server, StringComparison.OrdinalIgnoreCase)
                && string.Equals(pair.Value, character, StringComparison.OrdinalIgnoreCase))
            {
                names.Add(pair.Key.Name);
            }
        }

        if (names.Count > 2)
        {
            names.Sort(1, names.Count - 1, StringComparer.OrdinalIgnoreCase);
        }

        return names;
    }

    private sealed class NameComparer : IEqualityComparer<(string Name, string Server)>
    {
        public static readonly NameComparer Instance = new();

        public bool Equals((string Name, string Server) x, (string Name, string Server) y)
            => string.Equals(x.Name, y.Name, StringComparison.OrdinalIgnoreCase)
                && string.Equals(x.Server, y.Server, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string Name, string Server) obj)
            => HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Name),
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Server));
    }
}
