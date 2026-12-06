using EqlLoadouts.Core.Layout;

namespace EqlLoadouts.Core.Tests;

public class LayoutCheckTests
{
    [Fact]
    public void Windows_inside_the_screen_that_only_touch_have_no_issues()
    {
        var issues = LayoutCheck.Find(
            [
                new CheckedWindow("A", new ScreenRect(0, 0, 100, 100)),
                new CheckedWindow("B", new ScreenRect(100, 0, 100, 100)),
                new CheckedWindow("C", new ScreenRect(0, 104, 100, 100)),
            ],
            1920,
            1080);

        Assert.False(issues.Any);
    }

    [Fact]
    public void Finds_windows_past_any_edge()
    {
        var issues = LayoutCheck.Find(
            [
                new CheckedWindow("Left", new ScreenRect(-20, 10, 100, 100)),
                new CheckedWindow("Bottom", new ScreenRect(10, 1000, 100, 100)),
                new CheckedWindow("Gone", new ScreenRect(3000, 10, 100, 100)),
                new CheckedWindow("Rounded", new ScreenRect(1821, 981, 100, 100)),
            ],
            1920,
            1080);

        Assert.Equal(["Left", "Bottom", "Gone"], issues.OffScreen);
    }

    [Fact]
    public void Finds_windows_that_cover_each_other()
    {
        var issues = LayoutCheck.Find(
            [
                new CheckedWindow("A", new ScreenRect(0, 0, 200, 200)),
                new CheckedWindow("B", new ScreenRect(150, 150, 200, 200)),
                new CheckedWindow("C", new ScreenRect(195, 0, 100, 100)),
            ],
            1920,
            1080);

        Assert.Equal([("A", "B")], issues.Overlaps);
        Assert.Empty(issues.OffScreen);
    }
}
