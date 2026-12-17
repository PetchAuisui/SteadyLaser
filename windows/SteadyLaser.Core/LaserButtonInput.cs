namespace SteadyLaser.Core;

/// <summary>
/// Finds the laser button among every key and mouse button going by, and
/// presses it: the one someone bound or, with none bound, Pointer of any Norwii
/// remote as the remote types it without the dongle's help.
/// </summary>
public sealed class LaserButtonInput(LaserButtonState state, Func<double> clock, Func<bool> isLocked)
{
    private readonly PointerShortcut _shortcut = new();
    private readonly HeldModifiers _modifiers = new();
    private readonly ButtonGate _gate = new();
    private LaserButton? _bound;
    private bool _down;

    /// <summary>A Norwii remote typed the end of a hold of Pointer.</summary>
    public event Action? ShortcutEnded;

    /// <summary>Null is the Norwii Pointer key.</summary>
    public void Bind(LaserButton? button)
    {
        Reset();
        _bound = button;
    }

    /// <param name="scanCode">Set 1, with 0xE000 added for an extended key.</param>
    public void Key(InputDevice device, int scanCode, bool down)
    {
        if (_bound is LaserButton.Key key)
        {
            _modifiers.Key(scanCode, down);
            if (scanCode != key.ScanCode || !IsFrom(device, key)) return;
            // A key held down repeats; its release counts whatever the modifiers are by then.
            if (down && !LaserButton.IsModifier(scanCode) && _modifiers.Now != key.Modifiers) return;
            Press(down);
        }
        else if (_bound is null && device.IsNorwii)
        {
            Pointer(_shortcut.Key(scanCode & 0xFF, scanCode > 0xFF, down));
        }
    }

    /// <param name="button">3 is the middle button, 4 and 5 the side ones.</param>
    public void Mouse(InputDevice device, int button, bool down)
    {
        if (_bound is LaserButton.Mouse mouse && mouse.Button == button && IsFrom(device, mouse)) Press(down);
    }

    private static bool IsFrom(InputDevice device, LaserButton button) =>
        button.Device is not { } own || own.IsSameMaker(device);

    private void Press(bool down)
    {
        if (down == _down) return;
        if (!down)
        {
            _down = false;
            state.Released(PressSource.Key);
        }
        else if (_gate.PressCounts(clock(), isLocked()))
        {
            _down = true;
            state.Pressed(PressSource.Key);
        }
    }

    private void Pointer(PointerShortcut.Press? press)
    {
        switch (press)
        {
            case PointerShortcut.Press.Down when !isLocked():
                state.Pressed(PressSource.Shortcut);
                break;
            case PointerShortcut.Press.Up:
                state.Released(PressSource.Shortcut);
                ShortcutEnded?.Invoke();
                break;
        }
    }

    /// <summary>The PC came back (unlocked, woke up).</summary>
    public void CameBack() => _gate.CameBack(clock());

    /// <summary>A device came or went: no modifier is down any more.</summary>
    public void ForgetModifiers()
    {
        _shortcut.Reset();
        _modifiers.Reset();
    }

    /// <summary>Forgets any half-seen press.</summary>
    public void Reset()
    {
        _down = false;
        ForgetModifiers();
    }
}
