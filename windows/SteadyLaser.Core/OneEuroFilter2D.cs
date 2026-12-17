namespace SteadyLaser.Core;

/// <summary>
/// 2D One Euro filter (Casiez et al., CHI 2012).
///
/// Strong smoothing when the pointer is slow (kills hand tremor), and the
/// cutoff opens up with speed so fast sweeps don't lag. Speed is measured as
/// a 2D magnitude so smoothing is the same in every direction.
/// </summary>
public sealed class OneEuroFilter2D(double minCutoff, double beta)
{
    public double MinCutoff { get; set; } = minCutoff;
    public double Beta { get; set; } = beta;
    public double DerivativeCutoff { get; set; } = 1.0;

    /// <summary>Pixels per unscaled unit on the screen the pointer is on. Only
    /// the speed depends on it, so the same hand movement is smoothed the same
    /// at 100% and 200%, and crossing between screens doesn't jump.</summary>
    public double Scale { get; set; } = 1;

    private Point2? _last;
    private double _vx, _vy;
    private double _lastTime;

    public void Reset()
    {
        _last = null;
        _vx = _vy = 0;
    }

    private static double Alpha(double dt, double cutoff)
    {
        var tau = 1.0 / (2.0 * Math.PI * cutoff);
        return 1.0 / (1.0 + tau / dt);
    }

    public Point2 Filter(Point2 p, double time)
    {
        if (_last is not { } prev)
        {
            _last = p;
            _lastTime = time;
            _vx = _vy = 0;
            return p;
        }
        // Clamp dt so a stalled frame can't produce a huge jump or a divide by ~0.
        var dt = Math.Min(Math.Max(time - _lastTime, 1.0 / 1000.0), 0.1);
        _lastTime = time;

        var ad = Alpha(dt, DerivativeCutoff);
        _vx += ad * ((p.X - prev.X) / dt - _vx);
        _vy += ad * ((p.Y - prev.Y) / dt - _vy);

        var speed = double.Hypot(_vx, _vy) / Scale;
        var a = Alpha(dt, MinCutoff + Beta * speed);
        var result = new Point2(prev.X + a * (p.X - prev.X), prev.Y + a * (p.Y - prev.Y));
        _last = result;
        return result;
    }
}
