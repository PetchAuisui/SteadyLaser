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

    /// <summary>The device whose press shows the laser now.</summary>
    private InputDevice? _pressedBy;

    /// <summary>A Norwii remote typed the end of a hold of Pointer.</summary>
    public event Action? ShortcutEnded;

    /// <summary>Null is the Norwii Pointer key.</summary>
    public void Bind(LaserButton? button)
    {
        Reset();
        _bound = button;
    }

    /// <summary>The same, right after someone chose it by pressing it. It's
    /// still down, and a key repeats then: only presses after its release count.</summary>
    public void BindChosen(LaserButton? button)
    {
        Bind(button);
        // A modifier is chosen when it's let go.
        _down = button is LaserButton.Mouse || button is LaserButton.Key key && !LaserButton.IsModifier(key.ScanCode);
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
            Press(device, down);
        }
        else if (_bound is null && device.IsNorwii)
        {
            Pointer(device, _shortcut.Key(scanCode & 0xFF, scanCode > 0xFF, down));
        }
    }

    /// <param name="button">3 is the middle button, 4 and 5 the side ones.</param>
    public void Mouse(InputDevice device, int button, bool down)
    {
        if (_bound is LaserButton.Mouse mouse && mouse.Button == button && IsFrom(device, mouse)) Press(device, down);
    }

    private static bool IsFrom(InputDevice device, LaserButton button) =>
        button.Device is not { } own || own.IsSameMaker(device);

    private void Press(InputDevice device, bool down)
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
        ShownBy(device);
    }

    private void Pointer(InputDevice device, PointerShortcut.Press? press)
    {
        switch (press)
        {
            case PointerShortcut.Press.Down when !isLocked():
                state.Pressed(PressSource.Shortcut);
                ShownBy(device);
                break;
            case PointerShortcut.Press.Up:
                state.Released(PressSource.Shortcut);
                ShownBy(device);
                ShortcutEnded?.Invoke();
                break;
        }
    }

    private void ShownBy(InputDevice device) => _pressedBy = state.Held ? device : null;

    /// <summary>The PC came back (unlocked, woke up).</summary>
    public void CameBack() => _gate.CameBack(clock());

    /// <summary>Devices came or went: no modifier is down any more, and what
    /// one of the <paramref name="gone"/> pressed won't be released.</summary>
    public void DevicesChanged(IReadOnlyCollection<InputDevice> gone)
    {
        ForgetModifiers();
        if (_pressedBy is not { } device || !gone.Contains(device)) return;
        Reset();
        state.Reset();
    }

    private void ForgetModifiers()
    {
        _shortcut.Reset();
        _modifiers.Reset();
    }

    /// <summary>Forgets any half-seen press.</summary>
    public void Reset()
    {
        _down = false;
        _pressedBy = null;
        ForgetModifiers();
    }
}
