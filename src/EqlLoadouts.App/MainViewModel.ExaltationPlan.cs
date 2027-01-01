using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using EqlLoadouts.App.Models;
using EqlLoadouts.App.Settings;
using EqlLoadouts.Core.Content;
using EqlLoadouts.Core.Loadouts;

namespace EqlLoadouts.App;

/// <summary>
/// Planning on the Exaltations tab: pick a socket, choose what goes in it, and read the changes to make in the game.
/// Plans are saved in the app's own data folder and never touch game files.
/// </summary>
public partial class MainViewModel
{
    /// <summary>A shorter list is quicker to read than to search.</summary>
    private const int SearchAbove = 8;

    private readonly ExaltationPlanStore _planStore = new(Path.Combine(AppSettingsStore.DataFolder, "exaltation-plans.json"));
    private readonly Dictionary<LoadoutId, (DateTime WrittenAt, ExaltationPlanHistory History)> _planHistories = [];
    private readonly HashSet<string> _planDone = [];
    private ExaltationPlanner? _planner;
    private ExaltationPlanHistory? _plan;
    private LoadoutId? _planOwner;
    private ImmutableDictionary<SocketId, string> _planned = ExaltationPlanner.Empty;
    private SocketId? _socket;
    private string _socketPlace = string.Empty;
    private IReadOnlyList<PlanOption> _socketOptions = [];
    private bool _showPlanChanges;
    private bool _canUseSuggested;
    private string _planSearch = string.Empty;
    private string _planNote = string.Empty;
    private string _droppedNote = string.Empty;

    /// <summary>What works in the selected socket, and nothing else.</summary>
    public ObservableCollection<PlanOptionRow> PlanOptions { get; } = [];

    public ObservableCollection<PlanItemRow> PlanChanges { get; } = [];

    /// <summary>Exaltations the plan needs that the export doesn't list.</summary>
    public ObservableCollection<string> PlanChecks { get; } = [];

    /// <summary>The side pane shows the selected socket or the change list. One is always on.</summary>
    public bool ShowPlanSocket
    {
        get => !_showPlanChanges;
        set => ShowPlanPane(!value && _showPlanChanges);
    }

    public bool ShowPlanChanges
    {
        get => _showPlanChanges;
        set => ShowPlanPane(value || _showPlanChanges);
    }

    private void ShowPlanPane(bool changes)
    {
        _showPlanChanges = changes;
        Raise(nameof(ShowPlanSocket));
        Raise(nameof(ShowPlanChanges));
    }

    public string PlanChangesTitle => $"Changes ({PlanChanges.Sum(item => item.Steps.Count)})";

    public bool HasPlanChanges => PlanChanges.Count > 0;

    public bool HasPlanChecks => PlanChecks.Count > 0;

    public string PlanSummary
    {
        get
        {
            var steps = PlanChanges.Sum(item => item.Steps.Count);
            return steps == 0
                ? "No changes yet. Select a socket and pick an exaltation, or start with Use suggested focuses."
                : $"{steps} step{(steps == 1 ? string.Empty : "s")} on {PlanChanges.Count} item{(PlanChanges.Count == 1 ? string.Empty : "s")}. Do them in the game from top to bottom.";
        }
    }

    public bool CanUseSuggested => _canUseSuggested;

    public bool HasSocketSelected => _socket is not null;

    public string SocketItem => _socket is { } socket ? WornGear[socket.WornIndex].Name : "No socket selected";

    public string SocketKindText => _socket is { } socket
        ? $"{socket.Socket} socket, {WornGear[socket.WornIndex].Slot}"
        : "Select a socket in the grid to see what works in it.";

    private string SocketHolds => _socket is { } socket && _planner is { } planner ? planner.At(_planned, socket) : string.Empty;

    public string SocketNow => SocketHolds.Length > 0 ? SocketHolds : "Empty";

    public string SocketNowEffect => _socket is { } socket && _planner is { } planner && SocketHolds is { Length: > 0 } name ? planner.EffectOf(name, socket.Socket) : string.Empty;

    public string SocketNowAbout => _socket is { } socket && SocketHolds is { Length: > 0 } name ? AboutExaltation(name, socket.Socket) : string.Empty;

    private string AboutExaltation(string name, SocketKind? kind = null) => ItemCatalog.Bundled.Find(name)?.About(Spells(), _effectLevel, kind) ?? string.Empty;

    public bool CanEmptySocket => SocketHolds.Length > 0;

    public bool CanPutBack => _socket is { } socket && _planned.ContainsKey(socket);

    public string PutBackText => _socket is { } socket && _planner?.Original(socket) is { Length: > 0 } name ? $"Put back {name}" : "Put back to empty";

    public bool ShowPlanSearch => _socketOptions.Count > SearchAbove;

    public string PlanSearch
    {
        get => _planSearch;
        set
        {
            if (SetProperty(ref _planSearch, value ?? string.Empty))
            {
                FillPlanOptions();
            }
        }
    }

    /// <summary>Why nothing is offered, or how much was left out.</summary>
    public string SocketNote { get; private set; } = string.Empty;

    /// <summary>What the plan or the suggestions leave out.</summary>
    public string PlanNote
    {
        get => _planNote;
        private set => SetProperty(ref _planNote, value);
    }

    /// <summary>Selects a socket, or none when the item has no socket of that kind.</summary>
    public void SelectSocket(WornGearRow? row, SocketKind? kind)
    {
        SocketId? socket = row is not null && kind is { } wanted ? new SocketId(row.Index, wanted) : null;
        SetSocket(socket is { } id && _planner?.HasSocket(id) == true ? id : null);
        ShowPlanPane(changes: false);
    }

    private void SetSocket(SocketId? socket)
    {
        if (socket != _socket)
        {
            _socket = socket;
            _planSearch = string.Empty;
            Raise(nameof(PlanSearch));
        }

        _socketPlace = socket is { } id && _planner is { } planner ? planner.PlaceOf(id) : string.Empty;
        ShowPlan();
    }

    public void PickExaltation(PlanOptionRow option)
    {
        if (_planner is not { } planner || _socket is not { } socket)
        {
            return;
        }

        var plan = planner.Put(_planned, socket, option.Name, out var from);
        var item = WornGear[socket.WornIndex].Name;
        ChangePlan(plan, from is { } giver
            ? $"move {option.Name} from {WornGear[giver.WornIndex].Name} to {item}"
            : $"put {option.Name} in {item}");
    }

    public void EmptySocket()
    {
        if (_planner is { } planner && _socket is { } socket)
        {
            ChangePlan(planner.Put(_planned, socket, string.Empty, out _), $"remove {SocketHolds} from {WornGear[socket.WornIndex].Name}");
        }
    }

    public void PutSocketBack()
    {
        if (_planner is { } planner && _socket is { } socket)
        {
            ChangePlan(planner.PutBack(_planned, socket), $"put back the {socket.Socket} socket of {WornGear[socket.WornIndex].Name}");
        }
    }

    public void ResetPlan() => ChangePlan(ExaltationPlanner.Empty, "reset the plan");

    public void UseSuggestedFocuses()
    {
        if (_planner is not { } planner)
        {
            return;
        }

        var plan = planner.UseSuggested(_planned, out var skipped);
        var left = skipped == 0 ? string.Empty : $" {skipped} no longer fit because of your other picks.";
        if (ChangePlan(plan, "use the suggested focuses"))
        {
            Status += left;
        }
        else
        {
            Status = $"The plan already has every suggested focus that fits.{left}";
        }

        ShowPlanPane(changes: true);
    }

    /// <summary>The change list as text, for the clipboard.</summary>
    public string PlanText => _planner?.ChangeText(_planned, $"Exaltation changes for {(ViewedLoadout is { } viewed ? FormatLoadout(viewed) : "this loadout")}") ?? string.Empty;

    public void ReportPlanCopied(bool copied) => Status = copied ? "Copied the change list." : "The change list couldn't be copied. Another program may be using the clipboard.";

    private void UndoPlan()
    {
        if (_plan?.Undo() is { } label)
        {
            AfterPlanChange($"Undid {label}.");
        }
    }

    private void RedoPlan()
    {
        if (_plan?.Redo() is { } label)
        {
            AfterPlanChange($"Redid {label}.");
        }
    }

    private bool ChangePlan(ImmutableDictionary<SocketId, string> plan, string label)
    {
        if (_plan?.Push(plan, label) != true)
        {
            return false;
        }

        AfterPlanChange($"Planned: {label}. Undo takes it back.");
        return true;
    }

    private void AfterPlanChange(string status)
    {
        Status = status;
        CleanPlan();
        ShowPlan();
        SavePlan();
    }

    private void SavePlan()
    {
        if (_planOwner is not { } owner || _planner is not { } planner || _plan is not { } plan)
        {
            return;
        }

        var steps = PlanChanges.Count == 0 ? [] : planner.Changes(_planned).SelectMany(item => item.Steps).Select(step => step.Key).ToHashSet();
        if (!_planStore.Save(owner, planner.Write(plan.Current), _planDone.Where(steps.Contains)))
        {
            Status = "The exaltation plan couldn't be saved. It will be gone when the editor closes.";
        }
    }

    private void SetStepDone(string key, bool done)
    {
        if (done)
        {
            _planDone.Add(key);
        }
        else
        {
            _planDone.Remove(key);
        }

        SavePlan();
    }

    // The history lasts until the loadout gets a new export. The plan itself is then read again for the gear as it is now.
    private void OpenPlan(DiscoveredLoadout? viewed, GearSnapshot? snapshot, ExaltationPlanner planner)
    {
        _planner = planner;
        _planOwner = snapshot is null ? null : viewed?.Id;
        _plan = null;
        _planDone.Clear();
        if (_planOwner is { } owner && snapshot is not null)
        {
            var saved = _planStore.Find(owner);
            _planDone.UnionWith(saved?.Done ?? []);
            if (!_planHistories.TryGetValue(owner, out var kept) || kept.WrittenAt != snapshot.WrittenAt)
            {
                kept = (snapshot.WrittenAt, new ExaltationPlanHistory(saved is null ? ExaltationPlanner.Empty : planner.Read(saved.Sockets)));
                _planHistories[owner] = kept;
            }

            _plan = kept.History;
        }

        CleanPlan();
    }

    private void CleanPlan()
    {
        _planned = _plan is { } plan && _planner is { } planner ? planner.Clean(plan.Current) : ExaltationPlanner.Empty;
        // Changes already made in the game match the export. They aren't lost, so they aren't counted.
        var dropped = _plan?.Current.Count(entry => !_planned.ContainsKey(entry.Key)
            && !string.Equals(_planner!.Original(entry.Key), entry.Value, StringComparison.OrdinalIgnoreCase)) ?? 0;
        _droppedNote = dropped == 0 ? string.Empty : $"{dropped} planned change{(dropped == 1 ? " no longer works and was" : "s no longer work and were")} left out.";
    }

    private void FillWornGear(IReadOnlyList<WornItem> worn)
    {
        WornGear.Clear();
        // Sort: the order of the export, not by name, so the rows follow the equipment slots and each row's index matches the planner's.
        for (var index = 0; index < worn.Count; index++)
        {
            WornGear.Add(new WornGearRow(index, worn[index].Name, worn[index].Slot));
        }

        // The same socket stays selected when the tab is worked out again.
        var place = _socketPlace;
        SocketId? again = null;
        if (place.Length > 0 && _planner is { } planner)
        {
            again = WornGear.SelectMany(row => Enum.GetValues<SocketKind>().Select(kind => new SocketId(row.Index, kind)))
                .Where(socket => planner.HasSocket(socket) && planner.PlaceOf(socket) == place)
                .Cast<SocketId?>().FirstOrDefault();
        }

        SetSocket(again);
    }

    private string PlanNoteFor(IReadOnlyList<WornItem> worn, ExaltationAdvice advice, int spells)
    {
        _canUseSuggested = advice.Swaps.Any(swap => swap.Action != SwapAction.RestoreOwn);
        Raise(nameof(CanUseSuggested));
        if (worn.Count == 0)
        {
            return "Planning needs this loadout's worn gear.";
        }

        if (_loadoutClasses.Count == 0)
        {
            return "Set this loadout's classes with the Class picker. Until then the editor can't tell what works.";
        }

        string[] notes =
        [
            _droppedNote,
            spells == 0 ? "No spells were found in this loadout's in-use spell sets, so focuses aren't rated." : string.Empty,
            advice.HealingLeftOut ? "Healing focuses are left out, because A Failed Phylactery reduces healing that isn't a lifetap to 0." : string.Empty,
            .. advice.Swaps.Where(swap => swap.Action == SwapAction.RestoreOwn)
                .Select(swap => $"{worn[swap.WornIndex].Name} can take its own exaltation back: it is in storage and socket {ExaltationAdvisor.OwnSocket} is empty."),
        ];
        return string.Join(" ", notes.Where(text => text.Length > 0));
    }

    private void ShowPlan()
    {
        if (_planner is not { } planner)
        {
            return;
        }

        foreach (var row in WornGear)
        {
            foreach (var kind in Enum.GetValues<SocketKind>())
            {
                var socket = new SocketId(row.Index, kind);
                if (planner.HasSocket(socket))
                {
                    row.SetCell(kind, CellFor(planner, socket));
                }
            }
        }

        FillPlanChanges(planner);
        FillPlanOptions();
        foreach (var name in new[]
        {
            nameof(HasSocketSelected), nameof(SocketItem), nameof(SocketKindText), nameof(SocketNow), nameof(SocketNowEffect), nameof(SocketNowAbout),
            nameof(CanEmptySocket), nameof(CanPutBack), nameof(PutBackText), nameof(ShowPlanSearch), nameof(PlanChangesTitle), nameof(HasPlanChanges),
            nameof(HasPlanChecks), nameof(PlanSummary),
        })
        {
            Raise(name);
        }

        RaiseUndo();
    }

    private SocketCell CellFor(ExaltationPlanner planner, SocketId socket)
    {
        var name = planner.At(_planned, socket);
        var before = planner.Original(socket);
        var planned = !_planned.ContainsKey(socket) ? string.Empty : before.Length > 0 ? $"Planned. Was {before}" : "Planned";
        if (name.Length > 0)
        {
            return new SocketCell(name, planner.EffectOf(name, socket.Socket), planner.Remark(_planned, socket), planned, true, false, socket == _socket, AboutExaltation(name, socket.Socket));
        }

        var choices = planner.Choices(_planned, socket);
        var free = choices.Free;
        return new SocketCell(
            free > 0 ? $"{free} to choose from" : "Empty",
            free > 0 ? "Empty" : !planner.HasClasses ? string.Empty : choices.Options.Count > 0 ? $"{choices.Options.Count} only by moving" : "Nothing to add",
            string.Empty, planned, false, free > 0, socket == _socket);
    }

    private void FillPlanOptions()
    {
        PlanOptions.Clear();
        SocketNote = string.Empty;
        _socketOptions = [];
        if (_planner is { } planner && _socket is { } socket)
        {
            var choices = planner.Choices(_planned, socket);
            _socketOptions = choices.Options;
            var text = ShowPlanSearch ? _planSearch.Trim() : string.Empty;
            var abouts = choices.Options.DistinctBy(option => option.Name).ToDictionary(option => option.Name, option => AboutExaltation(option.Name, socket.Socket));
            var shown = choices.Options.Where(option => text.Length == 0
                || abouts[option.Name].Contains(text, StringComparison.CurrentCultureIgnoreCase)
                || option.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                || option.Effect.Contains(text, StringComparison.CurrentCultureIgnoreCase)).ToList();
            // Sort: by group, most useful first (see GroupOf), not by heading. The options keep the planner's order within a group.
            foreach (var group in shown.GroupBy(option => GroupOf(option, socket.Socket)).OrderBy(group => group.Key.Order))
            {
                var heading = $"{group.Key.Text} ({group.Count()})";
                foreach (var option in group)
                {
                    PlanOptions.Add(new PlanOptionRow(
                        heading,
                        option.Name,
                        option.Effect,
                        abouts[option.Name],
                        $"Slot: {ItemCatalog.Bundled.Find(option.Name)?.SlotText}",
                        option.Why,
                        option.Source?.Where ?? (option.MovesFrom is { } from ? $"In {WornGear[from.WornIndex].Name} ({from.Socket}). Picking it moves it here." : string.Empty),
                        string.Join(" ", new[] { option.Source is { MayBeAvailable: true } ? "May be available." : string.Empty, option.Note }.Where(note => note.Length > 0)),
                        option.IsSuggested));
                    heading = string.Empty;
                }
            }

            SocketNote = string.Join("\n", new[]
            {
                !planner.HasClasses ? "Set this loadout's classes with the Class picker to see what works here."
                    : planner.ProcDoesNothing(socket) ? "Procs do nothing in a shield, so none are offered."
                    : choices.Options.Count == 0 ? $"Nothing{(SocketHolds.Length > 0 ? " else" : string.Empty)} you have works in this socket{(socket.Socket == SocketKind.Focus ? " and helps this loadout" : string.Empty)}."
                    : shown.Count == 0 ? "No choices match your search." : string.Empty,
                choices.Hidden > 0 ? $"{choices.Hidden} more hidden: {string.Join(" and ", choices.HiddenBy)} limit{(choices.HiddenBy.Count == 1 ? "s" : string.Empty)} this item to {choices.ClassesLeft}." : string.Empty,
            }.Where(note => note.Length > 0));
        }

        Raise(nameof(SocketNote));
        Raise(nameof(ShowPlanSearch));
    }

    // Sort: Order puts what helps or is surely available first, then what may be available. What another item would lose comes last.
    private static (int Order, string Text) GroupOf(PlanOption option, SocketKind kind) => option switch
    {
        { Source: null } => (3, "Used in your other gear"),
        _ when kind == SocketKind.Focus => option.Value > 0 ? (0, "Helps this loadout, best first") : (1, "Not rated"),
        { Source.MayBeAvailable: true } => (2, "May be available"),
        _ => (0, "Available"),
    };

    private void FillPlanChanges(ExaltationPlanner planner)
    {
        PlanChanges.Clear();
        PlanChecks.Clear();
        // Sort: the order to do the steps in the game (see ExaltationPlanner.Changes), not by name. The checks follow the same order.
        foreach (var item in planner.Changes(_planned))
        {
            PlanChanges.Add(new PlanItemRow(WornGear[item.WornIndex].Name, WornGear[item.WornIndex].Slot, item.Steps.Select(step =>
            {
                var where = planner.SourceText(step);
                var unsure = step.Source is { MayBeAvailable: true };
                if (unsure)
                {
                    PlanChecks.Add(string.Create(CultureInfo.CurrentCulture, $"{step.Name}\n{where}"));
                }

                return new PlanStepRow(step.Key, step.Text, step.IsRemoval ? string.Empty : $"{step.Effect}. {where}", unsure ? "May be available." : string.Empty, _planDone.Contains(step.Key), SetStepDone);
            }).ToList()));
        }
    }
}
