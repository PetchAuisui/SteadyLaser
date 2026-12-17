namespace SteadyLaser.Core;

public readonly record struct TrailPoint(Point2 Point, double Time);

/// <summary>The comet's tail: a closed outline, filled with
/// <see cref="LaserLook.Tail"/> running from <paramref name="End"/> to <paramref name="Head"/>.</summary>
public sealed record Tail(IReadOnlyList<Point2> Outline, Point2 End, Point2 Head)
{
    /// <summary>Builds a ribbon whose half-width shrinks with each sample's
    /// age. Null when there's too little of it to show.</summary>
    /// <param name="radius">The laser dot's, in the same units as the points.</param>
    /// <param name="scale">Pixels per unscaled unit.</param>
    public static Tail? Build(Point2 head, IReadOnlyList<TrailPoint> trail, double now, double duration, double radius, double scale = 1)
    {
        // Drop samples closer than half a unit to their neighbour so the
        // direction (and the ribbon's normals) stay stable.
        var near = 0.5 * scale;
        var points = new List<(Point2 P, double W)>(trail.Count + 1);
        foreach (var s in trail)
        {
            if (points.Count > 0 && s.Point.DistanceTo(points[^1].P) < near) continue;
            var freshness = Math.Max(0, 1 - (now - s.Time) / duration);
            points.Add((s.Point, radius * 0.85 * freshness));
        }
        if (points.Count == 0) return null;
        if (head.DistanceTo(points[^1].P) >= near) points.Add((head, radius * 0.85));
        else points[^1] = (head, radius * 0.85);

        if (points.Count < 2 || head.DistanceTo(points[0].P) <= radius * 0.5) return null;

        var n = points.Count;
        var outline = new Point2[n * 2];
        for (var i = 0; i < n; i++)
        {
            Point2 a = points[Math.Max(i - 1, 0)].P, b = points[Math.Min(i + 1, n - 1)].P;
            double dx = b.X - a.X, dy = b.Y - a.Y;
            var length = Math.Max(double.Hypot(dx, dy), 0.0001);
            dx /= length;
            dy /= length;
            var (p, w) = points[i];
            outline[i] = new(p.X - dy * w, p.Y + dx * w);
            outline[2 * n - 1 - i] = new(p.X + dy * w, p.Y - dx * w);
        }
        return new Tail(outline, points[0].P, head);
    }
}
