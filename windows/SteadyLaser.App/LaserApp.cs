using System.Windows.Threading;
using SteadyLaser.Core;

namespace SteadyLaser.App;

/// <summary>
/// The app without its windows: ties the laser, the overlay, the dongle and
/// the remote's keys together. Everything here runs on the UI thread; the
/// drawing thread shares the engine and the settings with it under
/// <see cref="_gate"/>.
/// </summary>
internal sealed class LaserApp : IDisposable
{
    private readonly Lock _gate = new();
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly MessageWindow _window;
    private readonly LaserEngine _engine;
    private readonly OverlayHost _overlay;

    private readonly DongleDevice _device;
    private readonly NorwiiDongle _dongle;
    private readonly DongleSession _session;
    private readonly DongleCursor _cursor = new();

    private readonly RawInput _input;
    private readonly LaserButtonInput _button;
    private ButtonLearner? _learner;

    private readonly DispatcherTimer _silence;
    private readonly Delay _devices;
    private bool _changePosted, _disposed;

    public Settings Settings { get; }
    public bool HasHotKey => _window.HasHotKey;

    /// <summary>Something the menu or the settings window shows may have
    /// changed. Once for any number of changes in a row.</summary>
    public event Action? Changed;

    /// <param name="settings">Nothing else may have changed them yet.</param>
    public LaserApp(MessageWindow window, Settings settings)
    {
        (_window, Settings) = (window, settings);
        _engine = new LaserEngine(settings, () => Clock.Now);
        _device = new DongleDevice(action => _dispatcher.BeginInvoke(DispatcherPriority.Send, action));
        _dongle = new NorwiiDongle(_device.Send, () => Clock.Now);
        _session = new DongleSession(_dongle, _engine, settings, () => Clock.Now, ScreenLock.IsLocked);
        // After the session: the overlay must see what a change made of the engine.
        _overlay = new OverlayHost(_engine, settings, _gate);
        _input = new RawInput(window.Handle);
        _button = new LaserButtonInput(_engine.Button, () => Clock.Now, ScreenLock.IsLocked);
        _silence = UiTimer.Every(0.5, CheckSilence);
        _devices = new Delay(0.3, LookForDevices);

        settings.Changed += PostChanged;
        settings.SaveFailed += e => Log.Error("the settings couldn't be saved", e);
        // Pressing the laser button twice switches Laser / Spotlight.
        _engine.Button.DoublePress += () =>
        {
            if (settings.Mode != LaserMode.Off)
                settings.Kind = settings.Kind == PointerKind.Laser ? PointerKind.Spotlight : PointerKind.Laser;
        };
        _overlay.Clicked += ClickedOnOverlay;

        _device.Attached += Attached;
        _device.Removed += () => Locked(_dongle.Removed);
        _device.Received += report => Locked(() => _dongle.Received(report));
        _dongle.Event += DongleEvent;
        _dongle.ConnectionChanged += PostChanged;
        _session.Moved += MoveCursor;

        _input.Key += Key;
        _input.MouseButton += MouseButton;
        _button.ShortcutEnded += _session.ShortcutEnded;

        window.Input += _input.Input;
        window.HotKey += Toggle;
        window.DevicesChanged += _devices.Restart;
        window.DisplaysChanged += _overlay.CheckDisplays;
        window.AwayChanged += AwayChanged;
        window.SessionChanged += active => Locked(() => _session.SessionActive = active);
    }

    public void Start()
    {
        BindButton();
        _overlay.Build();
        _input.Start();
        _device.Rescan();
        _overlay.UpdateQuietWatch();
    }

    private void Locked(Action action)
    {
        lock (_gate) action();
    }

    // Settings

    /// <summary>The only way to change a setting.</summary>
    public void Edit(Action<Settings> change)
    {
        lock (_gate) change(Settings);
    }

    /// <summary>Ctrl+Alt+L.</summary>
    public void Toggle() => Edit(s => s.Mode = s.Mode == LaserMode.Off ? s.LastActiveMode : LaserMode.Off);

    private void PostChanged()
    {
        if (_changePosted) return;
        _changePosted = true;
        _dispatcher.BeginInvoke(() =>
        {
            _changePosted = false;
            if (_disposed) return;
            _overlay.UpdateQuietWatch();
            Changed?.Invoke();
        });
    }

    // The dongle

    /// <summary>A dongle is plugged in, whether or not it's used.</summary>
    public bool DongleConnected => _dongle.IsConnected;

    /// <summary>It sends Pointer to the app.</summary>
    public bool DongleInUse => _session.InUse;
    public bool PhysicalLaserAvailable => _session.PhysicalLaserAvailable;
    public bool PhysicalLaserInUse => _session.PhysicalLaserInUse;
    public PointerChoice Pointer => Settings.Pointer(PhysicalLaserAvailable);

    private void Attached(string name)
    {
        Locked(() => _dongle.Attached(name));
        // Whatever an app left it at: told again 50 ms later, as Norwii Presenter does.
        new Delay(0.05, () =>
        {
            if (!_disposed) Locked(() => _dongle.Remind(now: true));
        }).Restart();
    }

    private void LookForDevices()
    {
        var gone = _input.ForgetDevices();
        Locked(() => _button.DevicesChanged(gone));
        _device.Rescan();
    }

    private void DongleEvent(DongleEvent e)
    {
        switch (e)
        {
            case Core.DongleEvent.PointerDown:
                _cursor.Reset();
                _silence.Start();
                break;
            case Core.DongleEvent.AppFlag or Core.DongleEvent.RemoteStatus:
                Log.Write($"dongle: {e}");
                break;
        }
    }

    private void CheckSilence()
    {
        lock (_gate)
        {
            _session.CheckSilence();
            if (!_session.Held) _silence.Stop();
        }
    }

    private void MoveCursor(int dx, int dy)
    {
        if (_overlay.Screens is not { } screens || !Native.GetCursorPos(out var p)) return;
        var to = _cursor.Moved(new Point2(p.X, p.Y), dx, dy, screens);
        // While the overlay has the mouse, stay off the taskbar.
        if (_engine.AbsorbsMouse && screens.At(to) is { } screen) to = screen.CursorArea.Clamp(to);
        Native.SetCursorPos((int)to.X, (int)to.Y);
        _engine.CursorMoved();   // the drawing may have stopped while the hand was still
    }

    // The laser button

    /// <summary>Someone is choosing a button: until <see cref="StopLearning"/>
    /// every key, mouse button and Pointer go to <paramref name="learner"/>.</summary>
    public void Learn(ButtonLearner learner)
    {
        ResetButton();
        _learner = learner;
        _session.Learning = () => _dispatcher.BeginInvoke(learner.Pointer);
        _input.WatchesMouse = true;
    }

    public void StopLearning()
    {
        (_learner, _session.Learning) = (null, null);
        BindButton();
    }

    /// <summary>The one just chosen by pressing it; null is the Norwii Pointer key.</summary>
    public void SetButton(LaserButton? button)
    {
        Edit(s =>
        {
            s.LaserButton = button;
            // In "off" and "always" the button would do nothing.
            if (s.Mode is LaserMode.Off or LaserMode.Always) s.Mode = LaserMode.Hold;
        });
        BindButton(chosen: true);
    }

    public void ClearButton()
    {
        Edit(s => s.LaserButton = null);
        BindButton();
    }

    /// <param name="chosen">Someone chose it by pressing it, just now.</param>
    private void BindButton(bool chosen = false)
    {
        ResetButton();
        var button = Settings.LaserButton;
        if (button is not null && !LaserButton.Allowed(button))
        {
            Edit(s => s.LaserButton = null);
            button = null;
        }
        if (chosen) _button.BindChosen(button);
        else _button.Bind(button);
        _input.WatchesMouse = button is LaserButton.Mouse;
    }

    private void Key(InputDevice device, int scanCode, bool down)
    {
        if (_learner is { } learner) learner.Key(device, scanCode, down);
        else Locked(() => _button.Key(device, scanCode, down));
    }

    private void MouseButton(InputDevice device, int button, bool down)
    {
        if (_learner is { } learner) learner.Mouse(device, button, down);
        else Locked(() => _button.Mouse(device, button, down));
    }

    /// <summary>Hides the laser, gives the mouse back and forgets any half-seen press.</summary>
    private void ResetButton()
    {
        lock (_gate)
        {
            _button.Reset();
            _session.Reset();
            _engine.Button.Reset();
        }
    }

    /// <summary>Safety net: if the laser is ever left on with the key up, the
    /// overlay holds the mouse and nothing can be clicked. A click hides the
    /// laser and lets go, so the next click works.</summary>
    private void ClickedOnOverlay()
    {
        Log.Write("clicked while the overlay had the mouse, laser off");
        ResetButton();
    }

    // Locked, asleep, back

    private void AwayChanged(bool away)
    {
        ResetButton();
        if (away) return;
        _button.CameBack();
        // The dongle may have lost power while the PC slept.
        Locked(() => _dongle.Remind(now: true));
        _devices.Restart();
        _overlay.CheckDisplays();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _silence.Stop();
        _devices.Cancel();
        ResetButton();
        // The remote must go back to typing Ctrl+L / Ctrl+A and moving the
        // cursor itself, or its Pointer key does nothing once the app is gone.
        Locked(_dongle.Stop);
        _device.Dispose();
        _input.Dispose();
        _overlay.Dispose();
        CursorHider.ShowAndWait();
    }
}
