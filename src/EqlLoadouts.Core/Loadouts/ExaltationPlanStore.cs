using System.Text.Json;

namespace EqlLoadouts.Core.Loadouts;

/// <summary>The exaltation changes planned for one loadout, and the steps marked as done.</summary>
public sealed class SavedExaltationPlan
{
    public string Character { get; set; } = string.Empty;

    public string Server { get; set; } = string.Empty;

    public int Number { get; set; }

    /// <summary>The exaltation planned for each socket. An empty name means the socket is to be emptied.</summary>
    public Dictionary<string, string> Sockets { get; set; } = [];

    public List<string> Done { get; set; } = [];
}

/// <summary>Keeps each loadout's exaltation plan in the app's own data folder. Game files are never touched.</summary>
public sealed class ExaltationPlanStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _path;
    private readonly List<SavedExaltationPlan> _plans;

    public ExaltationPlanStore(string path)
    {
        _path = path;
        _plans = Load(path);
    }

    public SavedExaltationPlan? Find(LoadoutId id) => _plans.FirstOrDefault(plan => Matches(plan, id));

    /// <summary>Saves a loadout's plan. An empty one is taken out. Returns false when the file couldn't be written.</summary>
    public bool Save(LoadoutId id, IReadOnlyDictionary<string, string> sockets, IEnumerable<string> done)
    {
        _plans.RemoveAll(plan => Matches(plan, id));
        if (sockets.Count > 0)
        {
            _plans.Add(new SavedExaltationPlan
            {
                Character = id.Character,
                Server = id.Server,
                Number = id.Number,
                Sockets = new Dictionary<string, string>(sockets),
                Done = [.. done],
            });
        }

        try
        {
            var temporary = _path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(_plans, JsonOptions));
            File.Move(temporary, _path, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static List<SavedExaltationPlan> Load(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<List<SavedExaltationPlan>>(File.ReadAllText(path)) ?? [] : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    private static bool Matches(SavedExaltationPlan plan, LoadoutId id)
        => plan.Number == id.Number
            && string.Equals(plan.Character, id.Character, StringComparison.OrdinalIgnoreCase)
            && string.Equals(plan.Server, id.Server, StringComparison.OrdinalIgnoreCase);
}
