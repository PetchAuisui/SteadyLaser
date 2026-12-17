namespace SteadyLaser.Core;

/// <summary>What to do for one frame.</summary>
/// <param name="Position">Where the laser is, in pixels.</param>
/// <param name="MoveCursorTo">Put the cursor back here: it left the area it's kept in.</param>
/// <param name="Idle">Nothing is left to animate. Stop drawing until
/// <see cref="LaserEngine.Wake"/> asks for frames again.</param>
public readonly record struct Frame(Point2 Position, double Opacity, bool HideCursor, Point2? MoveCursorTo, bool Idle);

/// <summary>
/// The laser's state: where the dot is (smoothed), how visible it is, and the
/// comet tail. It draws nothing and reads nothing from Windows: the overlay
/// gives it the cursor every frame and does what the <see cref="Frame"/> says.
/// </summary>
public sealed class LaserEngine
{
    private readonly Settings _settings;
    private readonly OneEuroFilter2D _filter = new(1.8, 0.006);
    private readonly List<TrailPoint> _trail = [];

    private Point2? _lastRaw;
    private double _lastMoveTime = double.NegativeInfinity;
    private double _lastUpdate;
    private double _scale = 1;
    private bool _mapsLaser;
    private bool _idle, _off;
    private Frame _frame;

    public LaserEngine(Settings settings, Func<double> clock)
    {
        _settings = settings;
        _off = settings.Mode == LaserMode.Off;
        Button = new LaserButtonState(clock);
        Button.HeldChanged += () =>
        {
            // Start fresh at the cursor, no tail sweeping in from the old spot.
            if (Button.Held) StartFresh();
            WakeUp();
        };
        settings.Changed += () =>
        {
            // A press belongs to the time it came in: one from before, or from
            // while the laser was off, doesn't show it when it's back on.
            if (_off != (_off = settings.Mode == LaserMode.Off)) Button.Reset();
            if (!_off || Opacity > 0) WakeUp();
        };
    }

    public LaserButtonState Button { get; }
    public double Opacity { get; private set; }
    public IReadOnlyList<TrailPoint> Trail => _trail;

    /// <summary>Frames are needed again.</summary>
    public event Action? Wake;

    /// <summary>The remote fires its own physical laser (told through the
    /// dongle): the app shows nothing then, whatever the mode, except for a
    /// press that still reaches it because the remote missed being told, so
    /// that press shows the app's laser instead of nothing.</summary>
    public bool PhysicalLaser
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            WakeUp();
        }
    }

    /// <summary>The laser button shows the laser now. Turned off, it doesn't.</summary>
    public bool ButtonShows => Button.Held && _settings.Mode != LaserMode.Off;

    /// <summary>While the laser button shows the laser, the overlay takes the
    /// mouse, so whatever is underneath doesn't see the hidden cursor: no
    /// hover, tooltips or clicks.</summary>
    public bool AbsorbsMouse => ButtonShows && _settings.DetachCursor;

    /// <summary>The laser replaces the cursor wherever it goes, with no button held.</summary>
    public bool FollowsMouse => Mode is LaserMode.Moving or LaserMode.Always;

    private LaserMode Mode => PhysicalLaser && _settings.Mode != LaserMode.Off ? LaserMode.Hold : _settings.Mode;

    /// <summary>The cursor moved (a mouse event, or the app moved it itself).</summary>
    public void CursorMoved()
    {
        // Movement alone doesn't show anything in these modes.
        if (Mode is LaserMode.Off or LaserMode.Hold && Opacity <= 0 && !ButtonShows) return;
        if (_idle) WakeUp();
    }

    /// <param name="cursor">The real cursor, in pixels.</param>
    /// <param name="inQuietArea">It's over the settings window, where the laser
    /// stays hidden unless the laser button shows it.</param>
    public Frame Update(double now, Point2 cursor, IReadOnlyList<Screen> screens, bool inQuietArea = false)
    {
        // Too soon for another. Woken since, though, it isn't idle any more.
        if (now - _lastUpdate < 0.002) return _frame with { Idle = _idle };
        var dt = Math.Min(now - _lastUpdate, 0.1);
        _lastUpdate = now;

        var screen = screens.At(cursor);
        _scale = screen?.Scale ?? _scale;
        _filter.Scale = _scale;
        _filter.MinCutoff = _settings.Stability.MinCutoff();
        _filter.Beta = _settings.Stability.Beta();

        // While the overlay takes the mouse, the cursor stays in the screen's
        // cursor area and the laser is mapped over the whole screen. The mapping
        // lasts through the fade-out, so the laser doesn't jump.
        var raw = cursor;
        Point2? back = null;
        if (AbsorbsMouse) _mapsLaser = true;
        if (_mapsLaser && screen is { } on)
        {
            var inside = on.CursorArea.Clamp(cursor);
            if (AbsorbsMouse && inside != cursor) back = inside;
            raw = PointerArea.LaserPoint(inside, on.CursorArea, on.Bounds);
        }

        if (_lastRaw is { } last)
        {
            var jump = raw.DistanceTo(last);
            if (jump > 0.5 * _scale) _lastMoveTime = now;
            // Teleport (the cursor moved to another screen): don't sweep across.
            if (jump > 600 * _scale) StartFresh();
        }
        _lastRaw = raw;

        var shown = ButtonShows || !inQuietArea && Mode switch
        {
            LaserMode.Always => true,
            LaserMode.Moving => now - _lastMoveTime < Settings.IdleDelay,
            _ => false,
        };
        double target = shown ? 1 : 0;

        // Fade in quickly, fade out gently.
        Opacity = target > Opacity
            ? Math.Min(target, Opacity + dt / 0.06)
            : Math.Max(target, Opacity - dt / 0.35);

        Point2 position;
        if (Opacity <= 0)
        {
            StartFresh();
            position = raw;
            if (!AbsorbsMouse) _mapsLaser = false;
        }
        else
        {
            position = _filter.Filter(raw, now);
            // Not moving: don't grow the tail with duplicate points, or start
            // a new one once the last has gone.
            var previous = _trail.Count > 0 ? _trail[^1].Point : _frame.Position;
            if (position.DistanceTo(previous) >= 0.05 * _scale)
                _trail.Add(new TrailPoint(position, now));
            var fresh = _trail.FindIndex(p => p.Time >= now - Settings.TrailDuration);
            if (fresh < 0) _trail.Clear();
            // Keep one older point so the tail starts smoothly.
            else if (fresh > 1) _trail.RemoveRange(0, fresh - 1);
        }

        // Hidden for good, or shown and caught up with a still cursor. Not
        // when it still has to go away by itself: nothing else would wake it.
        var goesAway = shown && !ButtonShows && Mode == LaserMode.Moving;
        var settled = !goesAway && Opacity == target && _trail.Count == 0 && position.DistanceTo(raw) < 0.05 * _scale;
        _idle = Opacity == 0 && target == 0 || settled;

        _frame = new Frame(position, Opacity, _settings.HideCursor && Opacity > 0, back, _idle);
        return _frame;
    }

    private void StartFresh()
    {
        _filter.Reset();
        _trail.Clear();
    }

    private void WakeUp()
    {
        _idle = false;
        Wake?.Invoke();
    }
}
