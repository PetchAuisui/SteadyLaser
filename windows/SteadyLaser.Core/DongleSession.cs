namespace SteadyLaser.Core;

/// <summary>
/// Runs the laser from the Norwii dongle.
///
/// With the dongle told the app is there, Pointer comes as its own press and
/// release with the remote's motion in between, and the remote leaves the
/// cursor alone: the app moves it (<see cref="Moved"/>), so the laser, the
/// spotlight and whatever is clicked next all follow the remote.
/// </summary>
public sealed class DongleSession
{
    /// <summary>The remote sends motion every 10–50 ms while Pointer is held,
    /// even when the hand is still (the first up to ~0.25 s after the press).
    /// This long without any means its release got lost (out of range, flat
    /// battery): let go rather than leave the mouse held.</summary>
    public const double Silence = 2;

    private readonly NorwiiDongle _dongle;
    private readonly LaserEngine _engine;
    private readonly Settings _settings;
    private readonly Func<double> _clock;
    private readonly Func<bool> _isLocked;
    private double _lastReport;

    public DongleSession(NorwiiDongle dongle, LaserEngine engine, Settings settings, Func<double> clock, Func<bool> isLocked)
    {
        (_dongle, _engine, _settings, _clock, _isLocked) = (dongle, engine, settings, clock, isLocked);
        dongle.Event += Handle;
        dongle.ConnectionChanged += Refresh;
        settings.Changed += Refresh;
        Refresh();
    }

    /// <summary>Move the cursor by this many counts (<see cref="DongleCursor"/>).</summary>
    public event Action<int, int>? Moved;

    /// <summary>Set while the "learn a button" window is open: it gets the
    /// press instead of the laser.</summary>
    public Action? Learning { get; set; }

    /// <summary>Pointer is held.</summary>
    public bool Held { get; private set; }

    /// <summary>A dongle is there and sends Pointer to the app.</summary>
    public bool InUse { get; private set; }

    /// <summary>The remote's physical laser is what Pointer shows now.</summary>
    public bool PhysicalLaserInUse { get; private set; }

    /// <summary>The physical laser can be picked: the dongle is there to tell
    /// the remote to fire it.</summary>
    public bool PhysicalLaserAvailable => _dongle.IsConnected && _settings.UseDongle;

    /// <summary>Whether this user's session is the one on screen. While another
    /// user's is, the remote is theirs: it goes back to Ctrl+L / Ctrl+A.</summary>
    public bool SessionActive
    {
        get;
        set
        {
            field = value;
            Refresh();
        }
    } = true;

    /// <summary>Uses the dongle unless it's turned off in the settings, the
    /// laser is off or another user has the screen.</summary>
    private DongleMode Wanted =>
        !_settings.UseDongle || _settings.Mode == LaserMode.Off || !SessionActive ? DongleMode.None
        : _settings.PhysicalLaser ? DongleMode.PhysicalLaser : DongleMode.Pointer;

    /// <summary>The PC was locked or came back. The caller resets the laser button itself.</summary>
    public void Reset() => EndHold(release: false);

    /// <summary>The remote sent a whole Ctrl+L … Ctrl+A although the dongle
    /// should be reporting Pointer: it missed being told. Tell it now the pair
    /// is over.</summary>
    public void ShortcutEnded()
    {
        if (InUse) _dongle.Remind(now: true);
    }

    /// <summary>Call a few times a second while <see cref="Held"/>.</summary>
    public void CheckSilence()
    {
        if (Held && _clock() - _lastReport > Silence) EndHold(release: true);
    }

    private void Refresh()
    {
        // Not mid-hold, though: told then, the remote sends a lone Ctrl+A when
        // Pointer is let go instead of its release. The hold's end brings this
        // back round.
        if (!Held) _dongle.Mode = Wanted;
        InUse = _dongle.IsConnected && _dongle.Mode != DongleMode.None;
        PhysicalLaserInUse = InUse && _dongle.Mode == DongleMode.PhysicalLaser;
        _engine.PhysicalLaser = PhysicalLaserInUse;
        if (!InUse) EndHold(release: true);
    }

    private void Handle(DongleEvent e)
    {
        if (!InUse) return;
        switch (e)
        {
            case DongleEvent.PointerDown when Learning is { } learned:
                learned();
                break;
            case DongleEvent.PointerDown when !_isLocked():
                Held = true;
                _lastReport = _clock();
                _engine.Button.Pressed(PressSource.Dongle);
                break;
            case DongleEvent.PointerUp:
                EndHold(release: true);
                // Told to fire its own laser, the remote shouldn't report the
                // hold at all: it missed being told (asleep). Tell it again now
                // the hold is over, so the next press is the physical laser.
                if (_dongle.Mode == DongleMode.PhysicalLaser) _dongle.Remind(now: true);
                break;
            case DongleEvent.Motion(var dx, var dy) when Held:
                _lastReport = _clock();
                if (dx != 0 || dy != 0) Moved?.Invoke(dx, dy);
                break;
            case DongleEvent.PointerDoubleClick when !_isLocked():
                // Reported in the physical laser mode too, so it's also the way back from there.
                _settings.SetPointer(_settings.Pointer(PhysicalLaserAvailable).Next());
                break;
        }
    }

    private void EndHold(bool release)
    {
        if (!Held) return;
        Held = false;
        if (release) _engine.Button.Released(PressSource.Dongle);
        // Something changed during the hold: tell the dongle now.
        if (_dongle.Mode != Wanted) Refresh();
    }
}
