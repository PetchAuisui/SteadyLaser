namespace SteadyLaser.Core;

/// <summary>The modifiers held now, from the keys going by (set 1 scan codes,
/// with 0xE000 added for an extended key).</summary>
public sealed class HeldModifiers
{
    private readonly HashSet<int> _down = [];

    public KeyModifiers Now { get; private set; }

    /// <summary>The modifier this key is; none for any other key.</summary>
    public static KeyModifiers Of(int scanCode) => scanCode switch
    {
        0x1D or 0xE01D => KeyModifiers.Ctrl,
        0x38 or 0xE038 => KeyModifiers.Alt,
        0x2A or 0x36 => KeyModifiers.Shift,
        0xE05B or 0xE05C => KeyModifiers.Win,
        _ => KeyModifiers.None,
    };

    public void Key(int scanCode, bool down)
    {
        if (Of(scanCode) == KeyModifiers.None) return;
        if (down) _down.Add(scanCode);
        else _down.Remove(scanCode);
        Now = _down.Aggregate(KeyModifiers.None, (all, code) => all | Of(code));
    }

    public void Reset()
    {
        _down.Clear();
        Now = KeyModifiers.None;
    }
}
