using System.Windows.Threading;
using SteadyLaser.Core;

namespace SteadyLaser.App;

/// <summary>
/// Keeps an <see cref="Overlay"/> on the screens there are: makes it anew when
/// they change or the graphics driver restarts. Also watches what the cursor is
/// over, to keep the laser from covering it. UI thread.
/// </summary>
internal sealed class OverlayHost : IDisposable
{
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly LaserEngine _engine;
    private readonly Settings _settings;
    private readonly Lock _gate;
    private readonly Delay _displays, _retry;
    private readonly DispatcherTimer _quiet;
    private Overlay? _overlay;
    private List<MonitorInfo> _monitors = [];

    /// <summary>A click on the overlay while it has the mouse.</summary>
    public event Action? Clicked;

    /// <summary>Null while there's no overlay.</summary>
    public IReadOnlyList<Screen>? Screens => _overlay?.Screens;

    /// <param name="gate">Held around every use of the engine and every change of the settings.</param>
    public OverlayHost(LaserEngine engine, Settings settings, Lock gate)
    {
        (_engine, _settings, _gate) = (engine, settings, gate);
        _displays = new Delay(0.5, RebuildIfNeeded);
        _retry = new Delay(1, Build);
        _quiet = UiTimer.Every(0.05, CheckQuiet);
        engine.Button.HeldChanged += Absorb;
        settings.Changed += Absorb;
    }

    public void Build()
    {
        _retry.Cancel();
        _overlay?.Dispose();
        _overlay = null;
        _monitors = MonitorInfo.All();
        try
        {
            var overlay = new Overlay(_monitors, _engine, _settings, _gate);
            overlay.Clicked += () => Clicked?.Invoke();
            overlay.Failed += () => _dispatcher.BeginInvoke(() =>
            {
                if (_overlay == overlay) _retry.Restart();
            });
            _overlay = overlay;
            overlay.Start();
            Absorb();
        }
        catch (Exception e)
        {
            // Between two display modes, or while the graphics driver restarts.
            Log.Error("the overlay couldn't be made", e);
            _retry.Restart();
        }
    }

    /// <summary>Something about the displays changed: looks at them once that settles.</summary>
    public void CheckDisplays() => _displays.Restart();

    private void RebuildIfNeeded()
    {
        if (!MonitorInfo.All().SequenceEqual(_monitors)) Build();
    }

    private void Absorb() => _overlay?.Absorb(_engine.AbsorbsMouse);

    // Where the laser keeps out of the way

    /// <summary>Call when the laser may have started or stopped following the mouse.</summary>
    public void UpdateQuietWatch()
    {
        _quiet.IsEnabled = _engine.FollowsMouse;
        if (!_engine.FollowsMouse && _overlay is { } overlay) overlay.Quiet = false;
    }

    /// <summary>Over the app's own windows and menu the laser would be in the
    /// way. Over the Start menu and the like it would be underneath, with the
    /// cursor hidden: there'd be nothing to point with.</summary>
    private void CheckQuiet()
    {
        // The lock screen needs its cursor too, and only Windows can draw there.
        if (_overlay is { } overlay) overlay.Quiet = ScreenLock.IsLocked() || IsOverSomethingQuiet(overlay);
    }

    private static bool IsOverSomethingQuiet(Overlay overlay)
    {
        if (!Native.GetCursorPos(out var at)) return overlay.Quiet;
        const uint root = 2, desktopBand = 1;
        var under = Native.GetAncestor(Native.WindowFromPoint(at), root);
        if (under == 0 || overlay.Owns(under)) return false;
        Native.GetWindowThreadProcessId(under, out var process);
        return process == Environment.ProcessId || Native.GetWindowBand(under, out var band) && band > desktopBand;
    }

    public void Dispose()
    {
        _displays.Cancel();
        _retry.Cancel();
        _quiet.Stop();
        _overlay?.Dispose();
        _overlay = null;
    }
}
