namespace SteadyLaser.Core.Tests;

public class TailTests
{
    /// <summary>A path straight to the right, the newest sample at the head.</summary>
    private static Tail? Straight(double length, double scale = 1)
    {
        var trail = Enumerable.Range(0, 13)
            .Select(i => new TrailPoint(new Point2(length * i / 12 * scale, 50 * scale), 10 - 0.12 + 0.01 * i)).ToList();
        return Tail.Build(trail[^1].Point, trail, now: 10, duration: 0.12, radius: 9 * scale, scale);
    }

    [Fact]
    public void TapersFromTheDotToAPoint()
    {
        var tail = Straight(120)!;
        var n = tail.Outline.Count / 2;
        double Width(int i) => tail.Outline[i].DistanceTo(tail.Outline[2 * n - 1 - i]);
        Assert.Equal(13, n);
        Assert.Equal(0, Width(0), 6);
        Assert.Equal(2 * 9 * 0.85, Width(n - 1), 6);
        for (var i = 1; i < n; i++) Assert.True(Width(i) > Width(i - 1));
        Assert.Equal((new Point2(0, 50), new Point2(120, 50)), (tail.End, tail.Head));
    }

    [Fact]
    public void TooShortToShow()
    {
        Assert.Null(Straight(4));
        Assert.Null(Tail.Build(new Point2(0, 0), [], 10, 0.12, 9));
    }

    [Fact]
    public void TheSameShapeAtEveryDisplayScale()
    {
        var plain = Straight(60)!.Outline;
        var doubled = Straight(60, 2)!.Outline;
        Assert.Equal(plain.Select(p => new Point2(p.X * 2, p.Y * 2)).ToList(),
            doubled, (a, b) => a.DistanceTo(b) < 1e-9);
    }
}
