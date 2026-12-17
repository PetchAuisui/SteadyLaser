namespace SteadyLaser.Core;

/// <summary>
/// The Norwii Pointer key without the dongle: the remote types PowerPoint's
/// laser shortcuts, Ctrl+L when a hold starts and Ctrl+A when it ends (with the
/// Windows key instead of Ctrl in the remote's Mac mode). Raw Input shows both
/// whole, and which device typed them, so the laser follows them directly. The
/// Mac app only sees the modifier and has to count its taps.
///
/// Feed it one remote's keys, as set 1 scan codes: those are the same key on
/// every keyboard layout, virtual keys aren't.
/// </summary>
public sealed class PointerShortcut
{
    private const int ScanCtrl = 0x1D, ScanL = 0x26, ScanA = 0x1E;
    /// <summary>These two have the E0 prefix.</summary>
    private const int ScanLeftWin = 0x5B, ScanRightWin = 0x5C;

    private bool _ctrl, _win;

    public enum Press { Down, Up }

    /// <summary>Whether this key starts or ends a hold of Pointer; null for any other.</summary>
    public Press? Key(int scanCode, bool extended, bool down)
    {
        if (scanCode == ScanCtrl)
            _ctrl = down;
        else if (extended && scanCode is ScanLeftWin or ScanRightWin)
            _win = down;
        else if (down && !extended && _ctrl != _win)
            return scanCode switch { ScanL => Press.Down, ScanA => Press.Up, _ => null };
        return null;
    }

    /// <summary>The remote went away: no key is down any more.</summary>
    public void Reset() => _ctrl = _win = false;
}
