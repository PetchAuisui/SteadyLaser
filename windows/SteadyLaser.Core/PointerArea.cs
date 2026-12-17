namespace SteadyLaser.Core;

public enum ScreenEdge { Left, Top, Right, Bottom }

/// <summary>Keeps the hidden cursor off the taskbar while the laser button
/// shows the laser, with the laser mapped over the whole screen so it still
/// gets there.</summary>
public static class PointerArea
{
    /// <summary>In unscaled units: the last bit of the taskbar's edge, where an
    /// auto-hidden taskbar would pop up.</summary>
    public const double RevealStrip = 3;

    /// <summary>The screen minus the taskbar, and never the last few pixels of
    /// the taskbar's edge, which bring an auto-hidden one up.</summary>
    /// <param name="screens">All there are. With one right beyond the taskbar,
    /// that's the way there, so the cursor may go everywhere.</param>
    public static Rect2 Of(Rect2 bounds, Rect2 workArea, ScreenEdge taskbar, IEnumerable<Rect2> screens, double scale = 1)
    {
        var beyond = taskbar switch
        {
            ScreenEdge.Left => bounds with { X = bounds.MinX - 1, Width = 1 },
            ScreenEdge.Right => bounds with { X = bounds.MaxX, Width = 1 },
            ScreenEdge.Top => bounds with { Y = bounds.MinY - 1, Height = 1 },
            _ => bounds with { Y = bounds.MaxY, Height = 1 },
        };
        if (screens.Any(s => s.Overlaps(beyond))) return bounds;

        var strip = RevealStrip * scale;
        double minX = bounds.MinX, maxX = bounds.MaxX, minY = bounds.MinY, maxY = bounds.MaxY;
        switch (taskbar)
        {
            case ScreenEdge.Left: minX = Math.Max(workArea.MinX, bounds.MinX + strip); break;
            case ScreenEdge.Right: maxX = Math.Min(workArea.MaxX, bounds.MaxX - strip); break;
            case ScreenEdge.Top: minY = Math.Max(workArea.MinY, bounds.MinY + strip); break;
            default: maxY = Math.Min(workArea.MaxY, bounds.MaxY - strip); break;
        }
        return new Rect2(minX, minY, maxX - minX, maxY - minY);
    }

    /// <summary>Maps a cursor inside <paramref name="area"/> onto the whole
    /// <paramref name="bounds"/>. The cursor is hidden, so the small stretch
    /// doesn't show.</summary>
    public static Point2 LaserPoint(Point2 p, Rect2 area, Rect2 bounds)
    {
        if (area.Width <= 0 || area.Height <= 0) return p;
        return new Point2(
            bounds.MinX + (p.X - area.MinX) * bounds.Width / area.Width,
            bounds.MinY + (p.Y - area.MinY) * bounds.Height / area.Height);
    }
}
