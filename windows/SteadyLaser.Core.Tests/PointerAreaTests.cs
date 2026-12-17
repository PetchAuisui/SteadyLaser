namespace SteadyLaser.Core.Tests;

/// <summary>While the laser button shows the laser, the cursor stays off the taskbar.</summary>
public class PointerAreaTests
{
    private static readonly Rect2 Bounds = new(0, 0, 1920, 1080);

    [Fact]
    public void TaskbarAtTheBottom() =>
        Assert.Equal(new Rect2(0, 0, 1920, 1032),
            PointerArea.Of(Bounds, new Rect2(0, 0, 1920, 1032), ScreenEdge.Bottom));

    /// <summary>An auto-hidden taskbar takes no room, but its edge brings it up.</summary>
    [Theory]
    [InlineData(ScreenEdge.Bottom, 0, 0, 1920, 1077)]
    [InlineData(ScreenEdge.Top, 0, 3, 1920, 1077)]
    [InlineData(ScreenEdge.Left, 3, 0, 1917, 1080)]
    [InlineData(ScreenEdge.Right, 0, 0, 1917, 1080)]
    public void AutoHiddenTaskbarKeepsItsEdge(ScreenEdge edge, double x, double y, double w, double h) =>
        Assert.Equal(new Rect2(x, y, w, h), PointerArea.Of(Bounds, Bounds, edge));

    [Fact]
    public void TheStripGrowsWithTheDisplayScale() =>
        Assert.Equal(1074, PointerArea.Of(Bounds, Bounds, ScreenEdge.Bottom, 2).MaxY);

    [Fact]
    public void SecondScreenKeepsItsOwnCoordinates()
    {
        var b = new Rect2(1920, -200, 2560, 1440);
        Assert.Equal(new Rect2(1920, -200, 2560, 1437), PointerArea.Of(b, b, ScreenEdge.Bottom));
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
