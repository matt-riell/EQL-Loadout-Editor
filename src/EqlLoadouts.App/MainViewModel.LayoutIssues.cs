using System.Globalization;
using EqlLoadouts.Core.Layout;

namespace EqlLoadouts.App;

/// <summary>Warns about shown windows that are off the screen or cover other windows.</summary>
public partial class MainViewModel
{
    private const int LayoutIssueTipLimit = 12;

    private LayoutIssues _layoutIssues = LayoutIssues.None;

    public bool HasLayoutIssues => _layoutIssues.Any;

    public string LayoutIssueText
    {
        get
        {
            var parts = new List<string>();
            if (_layoutIssues.OffScreen.Count > 0)
            {
                parts.Add(string.Create(CultureInfo.InvariantCulture, $"{_layoutIssues.OffScreen.Count} off screen"));
            }

            if (_layoutIssues.Overlaps.Count > 0)
            {
                parts.Add(_layoutIssues.Overlaps.Count == 1
                    ? "1 overlap"
                    : string.Create(CultureInfo.InvariantCulture, $"{_layoutIssues.Overlaps.Count} overlaps"));
            }

            return string.Join(", ", parts);
        }
    }

    public string LayoutIssueTip
    {
        get
        {
            if (!_layoutIssues.Any)
            {
                return string.Empty;
            }

            var labels = Windows.ToDictionary(window => window.Name, window => window.Label, StringComparer.Ordinal);
            string Label(string name) => labels.TryGetValue(name, out var label) && label.Length > 0 ? label : name;
            var lines = new List<string>();
            if (_layoutIssues.OffScreen.Count > 0)
            {
                lines.Add("Partly or fully off the screen:");
                lines.AddRange(Limit(_layoutIssues.OffScreen.Select(name => "  " + Label(name)), _layoutIssues.OffScreen.Count));
            }

            if (_layoutIssues.Overlaps.Count > 0)
            {
                if (lines.Count > 0)
                {
                    lines.Add(string.Empty);
                }

                lines.Add("Covering each other:");
                lines.AddRange(Limit(
                    _layoutIssues.Overlaps.Select(pair => $"  {Label(pair.First)} and {Label(pair.Second)}"),
                    _layoutIssues.Overlaps.Count));
            }

            lines.Add(string.Empty);
            lines.Add("Only windows shown on the layout are checked. Click to select them.");
            return string.Join(Environment.NewLine, lines);
        }
    }

    /// <summary>Selects every window named in the warning so they can be moved or arranged together.</summary>
    public void SelectLayoutIssueWindows()
    {
        var names = _layoutIssues.OffScreen
            .Concat(_layoutIssues.Overlaps.SelectMany(pair => new[] { pair.First, pair.Second }))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (names.Count > 0)
        {
            SelectCanvasWindows(names, extend: false);
        }
    }

    /// <summary>
    /// Moves the selected windows by whole pixels, or by one grid step when <paramref name="byGrid"/> is set.
    /// The grid step is the snap size, or 10 pixels when snapping is off. Returns false when nothing is selected.
    /// </summary>
    public bool NudgeSelection(int dx, int dy, bool byGrid)
    {
        var names = _layoutSelection.ToList();
        if (names.Count == 0 || !HasResolution)
        {
            return false;
        }

        var step = byGrid ? (SelectedSnap.IsOff ? 10 : SelectedSnap.Size) : 1;
        var edits = names
            .Select(name =>
            {
                var rect = LayoutRect(name);
                return (name, new ScreenRect(rect.Left + (dx * step), rect.Top + (dy * step), rect.Width, rect.Height));
            })
            .ToList();
        var label = names.Count == 1
            ? $"move {names[0]}"
            : string.Create(CultureInfo.InvariantCulture, $"move {names.Count} windows");
        ApplyCanvasEdits(edits, resized: false, label);
        return true;
    }

    private void UpdateLayoutIssues()
    {
        var shown = Windows
            .Where(window => !window.Hidden && !window.Unplaced)
            .Select(window => new CheckedWindow(window.Name, new ScreenRect(window.Left, window.Top, window.Width, window.Height)))
            .ToList();
        var issues = HasResolution ? LayoutCheck.Find(shown, ScreenWidth, ScreenHeight) : LayoutIssues.None;
        if (SameIssues(issues, _layoutIssues))
        {
            return;
        }

        _layoutIssues = issues;
        Raise(nameof(HasLayoutIssues));
        Raise(nameof(LayoutIssueText));
        Raise(nameof(LayoutIssueTip));
    }

    private static bool SameIssues(LayoutIssues left, LayoutIssues right)
        => left.OffScreen.SequenceEqual(right.OffScreen) && left.Overlaps.SequenceEqual(right.Overlaps);

    private static IEnumerable<string> Limit(IEnumerable<string> lines, int count)
    {
        foreach (var line in lines.Take(LayoutIssueTipLimit))
        {
            yield return line;
        }

        if (count > LayoutIssueTipLimit)
        {
            yield return string.Create(CultureInfo.InvariantCulture, $"  and {count - LayoutIssueTipLimit} more");
        }
    }
}
