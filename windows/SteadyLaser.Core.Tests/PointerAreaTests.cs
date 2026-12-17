namespace SteadyLaser.Core.Tests;

/// <summary>While the laser button shows the laser, the cursor stays off the taskbar.</summary>
public class PointerAreaTests
{
    private static readonly Rect2 Bounds = new(0, 0, 1920, 1080);

    /// <summary>With no other screen.</summary>
    private static Rect2 Of(Rect2 bounds, Rect2 workArea, ScreenEdge taskbar, double scale = 1) =>
        PointerArea.Of(bounds, workArea, taskbar, [bounds], scale);

    [Fact]
    public void TaskbarAtTheBottom() =>
        Assert.Equal(new Rect2(0, 0, 1920, 1032),
            Of(Bounds, new Rect2(0, 0, 1920, 1032), ScreenEdge.Bottom));

    /// <summary>An auto-hidden taskbar takes no room, but its edge brings it up.</summary>
    [Theory]
    [InlineData(ScreenEdge.Bottom, 0, 0, 1920, 1077)]
    [InlineData(ScreenEdge.Top, 0, 3, 1920, 1077)]
    [InlineData(ScreenEdge.Left, 3, 0, 1917, 1080)]
    [InlineData(ScreenEdge.Right, 0, 0, 1917, 1080)]
    public void AutoHiddenTaskbarKeepsItsEdge(ScreenEdge edge, double x, double y, double w, double h) =>
        Assert.Equal(new Rect2(x, y, w, h), Of(Bounds, Bounds, edge));

    [Fact]
    public void TheStripGrowsWithTheDisplayScale() =>
        Assert.Equal(1074, Of(Bounds, Bounds, ScreenEdge.Bottom, 2).MaxY);

    [Fact]
    public void SecondScreenKeepsItsOwnCoordinates()
    {
        var b = new Rect2(1920, -200, 2560, 1440);
        Assert.Equal(new Rect2(1920, -200, 2560, 1437), Of(b, b, ScreenEdge.Bottom));
    }

    /// <summary>A projector above the laptop: its taskbar is on the way down.</summary>
    [Theory]
    [InlineData(ScreenEdge.Bottom, 400, 1080, true)]
    [InlineData(ScreenEdge.Top, -1000, -1080, true)]
    [InlineData(ScreenEdge.Left, -1920, 900, true)]
    [InlineData(ScreenEdge.Right, 1920, 0, true)]
    [InlineData(ScreenEdge.Bottom, 1920, 0, false)]      // next to it
    [InlineData(ScreenEdge.Bottom, 1920, 1080, false)]   // only the corners touch
    public void AScreenBeyondTheTaskbarCanBeReached(ScreenEdge taskbar, double x, double y, bool reached)
    {
        var area = PointerArea.Of(Bounds, Bounds, taskbar, [Bounds, new Rect2(x, y, 1920, 1080)]);
        Assert.Equal(reached, area == Bounds);
    }

    [Fact]
    public void CornersOfTheAreaReachTheCornersOfTheScreen()
    {
        var area = new Rect2(0, 0, 1920, 1032);
        Assert.Equal(new Point2(0, 0), PointerArea.LaserPoint(new Point2(0, 0), area, Bounds));
        Assert.Equal(new Point2(1920, 1080), PointerArea.LaserPoint(new Point2(1920, 1032), area, Bounds));
        Assert.Equal(new Point2(700, 540), PointerArea.LaserPoint(new Point2(700, 516), area, Bounds));
    }

    [Fact]
    public void FullAreaIsIdentity() =>
        Assert.Equal(new Point2(123, 456), PointerArea.LaserPoint(new Point2(123, 456), Bounds, Bounds));
}
