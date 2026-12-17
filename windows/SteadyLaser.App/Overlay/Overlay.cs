using SteadyLaser.Core;

namespace SteadyLaser.App;

/// <summary>
/// The laser over every monitor, one <see cref="OverlayWindow"/> each. Clicks go
/// through, except while the laser button shows the laser: then the overlay
/// takes the mouse, so nothing underneath sees the hidden cursor.
///
/// A thread of its own draws, and only while something moves; a window without
/// anything on it is hidden.
/// </summary>
internal sealed class Overlay : IDisposable
{
    /// <summary>A menu or another topmost window may have come above the
    /// laser: it's put on top again this often, in seconds.</summary>
    private const double RaiseEvery = 0.5;

    /// <summary>How often the cursor is looked at while nothing moves, in milliseconds.</summary>
    private const int LookEvery = 15;

    /// <summary>One frame, with what was true when it was made.</summary>
    /// <param name="CursorMatters">Moving the cursor would move the laser.</param>
    private readonly record struct Picture(
        Frame Frame, TrailPoint[] Trail, double Time, Point2 Cursor, bool Absorbs, bool HidesCursor, bool CursorMatters);

    private readonly List<OverlayWindow> _windows = [];
    private readonly Screen[] _screens;
    private readonly Settings _settings;
    private readonly LaserEngine _engine;
    private readonly Lock _gate;
    private readonly AutoResetEvent _wake = new(false);
    private readonly Thread _thread;
    private volatile bool _stop, _styleChanged = true, _quiet;
    private bool _absorbs;

    /// <summary>A click on the overlay while it has the mouse (UI thread).</summary>
    public event Action? Clicked;

    /// <summary>Drawing stopped for good: the graphics driver restarted, say. Called on the drawing thread.</summary>
    public event Action? Failed;

    public IReadOnlyList<Screen> Screens => _screens;

    /// <summary>Nothing is drawn before <see cref="Start"/>.</summary>
    /// <param name="gate">Held around every use of the engine and every change of the settings.</param>
    public Overlay(IReadOnlyList<MonitorInfo> monitors, LaserEngine engine, Settings settings, Lock gate)
    {
        (_engine, _settings, _gate) = (engine, settings, gate);
        _screens = [.. monitors.Select(m => m.ToScreen(monitors))];
        try
        {
            foreach (var monitor in monitors) _windows.Add(new OverlayWindow(monitor, settings));
        }
        catch
        {
            foreach (var window in _windows) window.Dispose();
            throw;
        }
        foreach (var window in _windows) window.Clicked += () => Clicked?.Invoke();
        engine.Wake += Wake;
        settings.Changed += StyleChanged;
        _thread = new Thread(DrawLoop) { IsBackground = true, Name = "laser", Priority = ThreadPriority.AboveNormal };
        Log.Write($"overlay on {_windows.Count} screens, {string.Join(", ", _windows.Select(w => w.Surface.Adapter).Distinct())}");
    }

    /// <summary>Once someone listens to <see cref="Failed"/>, which can come right away.</summary>
    public void Start()
    {
        if (_windows.Count > 0) _thread.Start();
    }

    public bool Owns(nint hwnd) => _windows.Any(w => w.Is(hwnd));

    /// <summary>The cursor is over something of the app's own, or over
    /// something Windows keeps above every app (the Start menu): the laser
    /// stays hidden there unless the laser button shows it.</summary>
    public bool Quiet
    {
        get => _quiet;
        set
        {
            if (_quiet == value) return;
            _quiet = value;
            _wake.Set();
        }
    }

    /// <summary>Takes the mouse from what's underneath, or lets it through again. UI thread.</summary>
    public void Absorb(bool absorb)
    {
        if (_absorbs == absorb) return;
        _absorbs = absorb;
        foreach (var window in _windows) window.Absorb(absorb);
        // Windows asks for the cursor's shape when the mouse moves: hide it, or bring it back, right away.
        if (Native.GetCursorPos(out var at)) Native.SetCursorPos(at.X, at.Y);
    }

    private void Wake() => _wake.Set();

    private void StyleChanged()
    {
        _styleChanged = true;
        _wake.Set();
    }

    // The drawing thread

    private void DrawLoop()
    {
        try
        {
            Draw();
        }
        catch (Exception e)
        {
            Log.Error("drawing stopped", e);
            CursorHider.Set(false);
            if (!_stop) Failed?.Invoke();
        }
    }

    private void Draw()
    {
        var picture = default(Picture);
        var active = _windows[0];
        double raised = 0;
        while (true)
        {
            if (picture.Frame.Idle && !SomethingHappened(picture)) continue;
            if (_stop) return;
            if (_styleChanged) Restyle();

            active.Surface.WaitForFrame();
            picture = NextPicture(picture.Cursor);
            CursorHider.Set(picture.HidesCursor);
            if (picture.Frame.MoveCursorTo is { } to) Native.SetCursorPos((int)to.X, (int)to.Y);

            var raise = picture.Time - raised > RaiseEvery;
            var drawn = false;
            foreach (var window in _windows)
            {
                var hasLaser = window.Surface.Shows(picture.Frame);
                var needed = hasLaser || picture.Absorbs;
                if (hasLaser) active = window;
                if (needed)
                {
                    window.Show(raise);
                    if (raise) raised = picture.Time;
                }
                drawn |= window.Surface.Draw(picture.Frame, picture.Trail, picture.Time);
                if (!needed) window.Hide();   // only now: what was on it has been cleared
            }
            if (!picture.Frame.Idle && !drawn) Native.DwmFlush();
        }
    }

    /// <summary>With nothing to animate: looks at the cursor now and then where
    /// moving it matters, else sleeps until something happens.</summary>
    private bool SomethingHappened(Picture last) =>
        _wake.WaitOne(last.CursorMatters ? LookEvery : Timeout.Infinite) || Cursor(last.Cursor) != last.Cursor;

    private void Restyle()
    {
        _styleChanged = false;
        lock (_gate)
            foreach (var window in _windows) window.Surface.Configure(_settings);
    }

    private Picture NextPicture(Point2 lastCursor)
    {
        var now = Clock.Now;
        var cursor = Cursor(lastCursor);
        lock (_gate)
        {
            if (cursor != lastCursor) _engine.CursorMoved();
            var frame = _engine.Update(now, cursor, _screens, _quiet);
            var held = _engine.ButtonShows;
            var absorbs = _engine.AbsorbsMouse;
            var follows = _engine.FollowsMouse;
            return new Picture(frame, [.. _engine.Trail], now, cursor, absorbs,
                // The overlay shows no cursor of its own while it has the mouse.
                HidesCursor: frame.HideCursor && (held ? follows || !absorbs : follows && !_quiet),
                // With the button held too: over Bluetooth the remote moves the cursor itself.
                CursorMatters: follows || held);
        }
    }

    /// <summary>Windows doesn't tell while the lock screen is up.</summary>
    private static Point2 Cursor(Point2 last) => Native.GetCursorPos(out var c) ? new Point2(c.X, c.Y) : last;

    public void Dispose()
    {
        _stop = true;
        _wake.Set();
        var ended = !_thread.IsAlive || _thread.Join(2000);
        _engine.Wake -= Wake;
        _settings.Changed -= StyleChanged;
        foreach (var window in _windows)
        {
            if (ended) window.Dispose();
            else window.Abandon();
        }
        _windows.Clear();
    }
}
