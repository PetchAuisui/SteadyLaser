namespace SteadyLaser.Core;

/// <summary>
/// "Press the button you want": goes through every key and mouse button until
/// one that can be the laser button comes.
/// </summary>
/// <param name="nameOf">A key's name on the keyboard layout in use, from its scan code.</param>
public sealed class ButtonLearner(Func<int, string> nameOf, Func<double> clock)
{
    /// <summary>A modifier on its own counts only when tapped this quickly, as
    /// a remote does; a person's Ctrl or Alt (Alt+Tab, say) is longer.</summary>
    public const double RemoteTap = 0.06;

    private const int Escape = 0x01, F4 = 0x3E;

    private readonly PointerShortcut _pointer = new();
    private readonly HeldModifiers _modifiers = new();
    private (int ScanCode, double At)? _alone;

    /// <summary>With the button; null for Pointer of a Norwii remote, the
    /// default, which needs no binding.</summary>
    public event Action<LaserButton?>? Chosen;

    /// <summary>With the name of a button that can't be used.</summary>
    public event Action<string>? Refused;

    /// <summary>Escape.</summary>
    public event Action? Cancelled;

    /// <param name="scanCode">Set 1, with 0xE000 added for an extended key.</param>
    public void Key(InputDevice device, int scanCode, bool down)
    {
        if (device.IsNorwii) NorwiiKey(scanCode, down);
        else if (HeldModifiers.Of(scanCode) != KeyModifiers.None) Modifier(device, scanCode, down);
        else if (down) PlainKey(device, scanCode);
    }

    /// <param name="button">3 is the middle button, 4 and 5 the side ones.</param>
    public void Mouse(InputDevice device, int button, bool down)
    {
        if (down) Use(new LaserButton.Mouse(button, device));
    }

    /// <summary>Pointer, through the dongle.</summary>
    public void Pointer() => Chosen?.Invoke(null);

    /// <summary>Pointer types Ctrl+L: wait for the whole of it.</summary>
    private void NorwiiKey(int scanCode, bool down)
    {
        var isPointer = _pointer.Key(scanCode & 0xFF, scanCode > 0xFF, down) == PointerShortcut.Press.Down;
        var isPlain = down && HeldModifiers.Of(scanCode) == KeyModifiers.None && _modifiers.Now == KeyModifiers.None;
        _modifiers.Key(scanCode, down);
        if (isPointer) Pointer();
        else if (isPlain) Refused?.Invoke(nameOf(scanCode));
    }

    private void Modifier(InputDevice device, int scanCode, bool down)
    {
        _modifiers.Key(scanCode, down);
        if (down)
        {
            if (_alone?.ScanCode != scanCode)
                _alone = _modifiers.Now == HeldModifiers.Of(scanCode) ? (scanCode, clock()) : null;
        }
        else if (_alone is { } tap && tap.ScanCode == scanCode)
        {
            _alone = null;
            if (clock() - tap.At <= RemoteTap)
                Use(new LaserButton.Key(scanCode, KeyModifiers.None, nameOf(scanCode), device));
        }
    }

    private void PlainKey(InputDevice device, int scanCode)
    {
        _alone = null;
        switch (scanCode, _modifiers.Now)
        {
            case (Escape, KeyModifiers.None):
                Cancelled?.Invoke();
                break;
            case (F4, KeyModifiers.Alt):   // closes the window
                break;
            case var (_, held):
                Use(new LaserButton.Key(scanCode, held, NameWith(held, scanCode), device));
                break;
        }
    }

    private string NameWith(KeyModifiers held, int scanCode)
    {
        KeyModifiers[] order = [KeyModifiers.Ctrl, KeyModifiers.Alt, KeyModifiers.Shift, KeyModifiers.Win];
        return string.Join('+', [.. order.Where(m => held.HasFlag(m)).Select(m => m.ToString()), nameOf(scanCode)]);
    }

    private void Use(LaserButton button)
    {
        if (LaserButton.Allowed(button)) Chosen?.Invoke(button);
        else Refused?.Invoke(button.Title);
    }
}
