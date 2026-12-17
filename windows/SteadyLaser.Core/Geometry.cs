namespace SteadyLaser.Core;

/// <summary>A point in physical pixels, y down, as Win32 gives them. (AppKit's
/// y goes up; everything ported from the Mac app is flipped here.)</summary>
public readonly record struct Point2(double X, double Y)
{
    public double DistanceTo(Point2 o) => double.Hypot(X - o.X, Y - o.Y);
}

/// <summary>Half open, like Win32's RECT: the right and bottom edges are
/// outside, so a cursor on a screen runs from MinX to MaxX - 1.</summary>
public readonly record struct Rect2(double X, double Y, double Width, double Height)
{
    public double MinX => X;
    public double MinY => Y;
    public double MaxX => X + Width;
    public double MaxY => Y + Height;

    public bool Contains(Point2 p) => p.X >= MinX && p.X < MaxX && p.Y >= MinY && p.Y < MaxY;

    public bool Overlaps(Rect2 o) => o.MinX < MaxX && o.MaxX > MinX && o.MinY < MaxY && o.MaxY > MinY;

    /// <summary>The nearest place to <paramref name="p"/> a cursor can be in here.</summary>
    public Point2 Clamp(Point2 p) => new(
        Math.Min(Math.Max(p.X, MinX), MaxX - 1),
        Math.Min(Math.Max(p.Y, MinY), MaxY - 1));

    public double DistanceTo(Point2 p) => double.Hypot(
        Math.Max(Math.Max(MinX - p.X, 0), p.X - MaxX),
        Math.Max(Math.Max(MinY - p.Y, 0), p.Y - MaxY));
}

/// <summary>One monitor. <paramref name="Scale"/> is its display scaling
/// (1.5 at 150%): the app's sizes and speeds are in unscaled units, as points
/// are on the Mac. <paramref name="CursorArea"/> is where the cursor may go
/// while the laser button shows the laser (see <see cref="PointerArea"/>).</summary>
public readonly record struct Screen(Rect2 Bounds, Rect2 CursorArea, double Scale)
{
    public Screen(Rect2 bounds, double scale = 1) : this(bounds, bounds, scale) { }
}

public static class Screens
{
    /// <summary>The screen <paramref name="p"/> is on, or null.</summary>
    public static Screen? At(this IReadOnlyList<Screen> screens, Point2 p)
    {
        foreach (var s in screens)
            if (s.Bounds.Contains(p)) return s;
        return null;
    }

    /// <summary>The screen <paramref name="p"/> is on or nearest to; null only without any screen.</summary>
    public static Screen? Nearest(this IReadOnlyList<Screen> screens, Point2 p)
    {
        Screen? best = null;
        var distance = double.PositiveInfinity;
        foreach (var s in screens)
        {
            if (s.Bounds.Contains(p)) return s;
            var d = s.Bounds.DistanceTo(p);
            if (d < distance) (best, distance) = (s, d);
        }
        return best;
    }
}
