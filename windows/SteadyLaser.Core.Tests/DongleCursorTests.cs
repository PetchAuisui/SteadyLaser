namespace SteadyLaser.Core.Tests;

public class DongleCursorTests
{
    private static readonly Screen Main = new(new Rect2(0, 0, 1440, 900));
    /// <summary>To the right of the main one, lower and smaller.</summary>
    private static readonly Screen Right = new(new Rect2(1440, 380, 1280, 720));

    private static Point2 Moved(double x, double y, int dx, int dy, params Screen[] screens) =>
        new DongleCursor().Moved(new Point2(x, y), dx, dy, screens);

    [Fact]
    public void MovesOnePixelPerCountAtFullScale() =>
        Assert.Equal(new Point2(730, 420), Moved(700, 400, 30, 20, Main));

    [Fact]
    public void StopsAtTheScreenEdge()
    {
        Assert.Equal(new Point2(1439, 0), Moved(1430, 10, 50, -50, Main));
        Assert.Equal(new Point2(0, 899), Moved(5, 895, -50, 50, Main));
    }

    [Fact]
    public void CrossesToTheScreenNextToIt() =>
        Assert.Equal(new Point2(1470, 600), Moved(1430, 600, 40, 0, Main, Right));

    /// <summary>Above the right screen's top there's no screen: stay on the main one.</summary>
    [Fact]
    public void DoesNotLeaveTheDesktopWhereScreensDoNotMeet() =>
        Assert.Equal(new Point2(1439, 100), Moved(1430, 100, 40, 0, Main, Right));

    [Fact]
    public void CursorOffEveryScreenComesBackToTheNearest() =>
        Assert.Equal(new Point2(0, 450), Moved(-100, 450, -5, 0, Main, Right));

    [Fact]
    public void NoScreensLeavesTheCursorAlone() => Assert.Equal(new Point2(5, 5), Moved(5, 5, 10, 10));

    /// <summary>At 150% a count is a pixel and a half. Ten slow steps must add
    /// up to 15 pixels, not 10 or 20.</summary>
    [Theory, InlineData(1, 15), InlineData(-1, -15)]
    public void SlowMovementAddsUpBetweenPixels(int step, int total)
    {
        var cursor = new DongleCursor();
        Screen[] screens = [new(new Rect2(0, 0, 2880, 1800), 1.5)];
        var p = new Point2(1000, 1000);
        for (var i = 0; i < 10; i++)
        {
            p = cursor.Moved(p, step, 0, screens);
            Assert.Equal(Math.Floor(p.X), p.X);
        }
        Assert.Equal(new Point2(1000 + total, 1000), p);
    }

    /// <summary>Pushing on against an edge must not be owed back on the way out.</summary>
    [Fact]
    public void AnEdgeForgetsWhatWasCarried()
    {
        var cursor = new DongleCursor();
        Screen[] screens = [new(new Rect2(0, 0, 1000, 1000), 1.25)];
        var p = new Point2(998, 500);
        for (var i = 0; i < 5; i++) p = cursor.Moved(p, 3, 0, screens);
        Assert.Equal(999, p.X);
        Assert.Equal(994, cursor.Moved(p, -4, 0, screens).X);
    }
}
