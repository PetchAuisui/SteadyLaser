namespace SteadyLaser.Core;

/// <summary>
/// Where the cursor goes for the dongle's motion reports. Norwii Presenter
/// moves its pointer one unscaled unit per count, so a count is 1.5 pixels at
/// 150%. Windows keeps the cursor on whole pixels, so what a step rounds off
/// is carried into the next one; dropped, slow movement would stutter.
/// </summary>
public sealed class DongleCursor
{
    private double _restX, _restY;

    /// <summary>Forget the carried fraction: a new hold starts.</summary>
    public void Reset() => _restX = _restY = 0;

    /// <summary><paramref name="p"/> moved by the counts, kept on the screens:
    /// a step that would leave every screen stops at the edge of the one it was
    /// on, so the cursor can cross to a screen next to it but not off the desktop.</summary>
    public Point2 Moved(Point2 p, int dx, int dy, IReadOnlyList<Screen> screens)
    {
        if (screens.Nearest(p) is not { } home) return p;
        var q = new Point2(p.X + _restX + dx * home.Scale, p.Y + _restY + dy * home.Scale);
        var whole = Round(q);
        if (screens.At(whole) is not null)
        {
            (_restX, _restY) = (q.X - whole.X, q.Y - whole.Y);
            return whole;
        }
        var inside = home.Bounds.Clamp(whole);
        // An axis that hit the edge starts over from it.
        _restX = inside.X == whole.X ? q.X - whole.X : 0;
        _restY = inside.Y == whole.Y ? q.Y - whole.Y : 0;
        return inside;
    }

    private static Point2 Round(Point2 p) => new(Math.Floor(p.X + 0.5), Math.Floor(p.Y + 0.5));
}
