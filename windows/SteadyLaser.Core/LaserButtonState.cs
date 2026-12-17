namespace SteadyLaser.Core;

/// <summary>Where a press of the laser button comes from, which decides what
/// its release means.</summary>
public enum PressSource
{
    /// <summary>A key or mouse button someone bound. Some remotes send a short
    /// tap however long the key is held, so a tap latches the laser on until
    /// the next one; a press that lasts is "hold to show".</summary>
    Key,

    /// <summary>Pointer's own press and release, reported by the Norwii dongle.</summary>
    Dongle,

    /// <summary>The Norwii Pointer key's Ctrl+L and Ctrl+A.</summary>
    Shortcut,
}

/// <summary>
/// Tap / hold / double-press timing of the laser button.
///
/// The dongle and the shortcut say exactly when Pointer is held, so the laser
/// shows for exactly that long: a short press doesn't latch it, and a press
/// while it shows (the last release got lost) keeps it on.
/// </summary>
public sealed class LaserButtonState(Func<double> clock)
{
    private const double TapLength = 0.3;

    /// <summary>The button is showing the laser.</summary>
    public bool Held { get; private set; }

    /// <summary>Pressed twice in a row (switches Laser / Spotlight).</summary>
    public event Action? DoublePress;

    public event Action? HeldChanged;

    private double _downAt;
    private bool _pressHidLaser;

    public void Pressed(PressSource source)
    {
        if (source != PressSource.Key)
        {
            _pressHidLaser = false;
            SetHeld(true, source);
        }
        else if (Held)
        {
            // Latched on by an earlier tap: this press turns it off.
            _pressHidLaser = true;
            SetHeld(false, source);
        }
        else
        {
            _pressHidLaser = false;
            _downAt = clock();
            SetHeld(true, source);
        }
    }

    public void Released(PressSource source)
    {
        if (source != PressSource.Key)
            SetHeld(false, source);
        else if (_pressHidLaser)
            _pressHidLaser = false;
        else if (clock() - _downAt >= TapLength)
            SetHeld(false, source);
    }

    /// <summary>The button was unbound or changed, or the PC was locked: drop any latched state.</summary>
    public void Reset()
    {
        _pressHidLaser = false;
        SetHeld(false, PressSource.Key);
        _lastHiddenAt = double.NegativeInfinity;
    }

    // Double press
    //
    // A short press, then another one after a pause of about half a second to
    // a second and a half. It must be slow: the Norwii remote keeps a fast
    // double click of Pointer for itself, to switch its own mode. Measured on
    // 10 slow double presses: the remote sends Ctrl+A 0.7–1.0 s after a short
    // press is let go, so a first press shows for 0.7–1.6 s; gaps were 0.7–1.4 s.
    private const double FirstMax = 1.8, GapMin = 0.6, GapMax = 1.6;

    /// <summary>The Mac app shows the laser 0.1 s after Ctrl+L, and those
    /// numbers were measured with that delay. Here there is none: the same
    /// press shows 0.1 s longer and the same gap is 0.1 s shorter.</summary>
    private const double NoDelay = 0.1;

    private double _shownAt = double.NegativeInfinity;
    private double _lastHiddenAt = double.NegativeInfinity;
    private double _lastShownFor = double.PositiveInfinity;
    private bool _secondOfDouble;

    private void SetHeld(bool held, PressSource source)
    {
        if (held == Held) return;
        Held = held;
        var now = clock();
        if (held)
        {
            var early = source == PressSource.Shortcut ? NoDelay : 0;
            var gap = now - _lastHiddenAt;
            _secondOfDouble = source != PressSource.Dongle && _lastShownFor < FirstMax + early
                && gap >= GapMin - early && gap < GapMax - early;
            _shownAt = now;
            HeldChanged?.Invoke();
            if (_secondOfDouble) DoublePress?.Invoke();
        }
        else
        {
            _lastHiddenAt = now;
            // The press that completed a double press can't start another, so a
            // quick third press starts over instead of switching back. A dongle
            // press can't start one either: the remote reports its own double click.
            _lastShownFor = _secondOfDouble || source == PressSource.Dongle
                ? double.PositiveInfinity : now - _shownAt;
            HeldChanged?.Invoke();
        }
    }
}
