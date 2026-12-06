namespace EqlLoadouts.Core.Layout;

/// <summary>One window as the layout check sees it.</summary>
public readonly record struct CheckedWindow(string Name, ScreenRect Rect);

/// <summary>Windows that are partly or fully off the screen, and pairs of windows that cover each other.</summary>
public sealed record LayoutIssues(IReadOnlyList<string> OffScreen, IReadOnlyList<(string First, string Second)> Overlaps)
{
    public static LayoutIssues None { get; } = new([], []);

    public bool Any => OffScreen.Count > 0 || Overlaps.Count > 0;
}

/// <summary>
/// Finds windows the player may not be able to reach or see in game: windows past an edge of the screen,
/// and windows drawn over other windows.
/// </summary>
public static class LayoutCheck
{
    /// <summary>Pixels a window may sit past an edge before it counts as off the screen. Covers rounding of saved percents.</summary>
    public const double EdgeTolerance = 2;

    /// <summary>An overlap must be at least this many pixels in both directions. Frames that only touch do not count.</summary>
    public const double MinimumOverlap = 8;

    public static LayoutIssues Find(IReadOnlyList<CheckedWindow> windows, double screenWidth, double screenHeight)
    {
        if (screenWidth <= 0 || screenHeight <= 0 || windows.Count == 0)
        {
            return LayoutIssues.None;
        }

        var offScreen = new List<string>();
        foreach (var window in windows)
        {
            if (IsOffScreen(window.Rect, screenWidth, screenHeight))
            {
                offScreen.Add(window.Name);
            }
        }

        var overlaps = new List<(string, string)>();
        for (var first = 0; first < windows.Count; first++)
        {
            for (var second = first + 1; second < windows.Count; second++)
            {
                if (Overlap(windows[first].Rect, windows[second].Rect))
                {
                    overlaps.Add((windows[first].Name, windows[second].Name));
                }
            }
        }

        return new LayoutIssues(offScreen, overlaps);
    }

    public static bool IsOffScreen(ScreenRect rect, double screenWidth, double screenHeight)
        => rect.Left < -EdgeTolerance
            || rect.Top < -EdgeTolerance
            || rect.Left + rect.Width > screenWidth + EdgeTolerance
            || rect.Top + rect.Height > screenHeight + EdgeTolerance;

    public static bool Overlap(ScreenRect first, ScreenRect second)
    {
        var width = Math.Min(first.Left + first.Width, second.Left + second.Width) - Math.Max(first.Left, second.Left);
        var height = Math.Min(first.Top + first.Height, second.Top + second.Height) - Math.Max(first.Top, second.Top);
        return width >= MinimumOverlap && height >= MinimumOverlap;
    }
}
