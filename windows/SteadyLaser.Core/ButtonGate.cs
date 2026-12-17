namespace SteadyLaser.Core;

/// <summary>
/// When a press of a key that latches the laser counts: not while the screen
/// is locked, and not for a moment after the PC comes back, when the press
/// that woke it may still be arriving. Only presses are held back: letting go
/// can only ever hide the laser.
///
/// The Norwii Pointer key doesn't need the moment after: here its Ctrl+L and
/// Ctrl+A are told apart (<see cref="PointerShortcut"/>), so a lost half can't
/// turn every later press the wrong way round as it can on the Mac.
/// </summary>
public sealed class ButtonGate
{
    public const double AfterBack = 2;

    private double _closedUntil = double.NegativeInfinity;

    /// <summary>The PC came back (unlocked, woke up) at <paramref name="now"/>.</summary>
    public void CameBack(double now) => _closedUntil = now + AfterBack;

    public bool PressCounts(double now, bool locked) => !locked && now >= _closedUntil;
}
