namespace SteadyLaser.Core.Tests;

public class ButtonLearnerTests
{
    private const int Escape = 0x01, Ctrl = 0x1D, Shift = 0x2A, Alt = 0x38, F4 = 0x3E, B = 0x30, L = 0x26, PageDown = 0xE051;
    private static readonly InputDevice Norwii = new(0x3243, 0x3A2, "Norwii N95s BLE");
    private static readonly InputDevice Remote = new(0x1234, 1, "Remote");
    private static readonly InputDevice Laptop = new(0, 0, "Standard PS/2 Keyboard");

    private readonly ButtonLearner _learner;
    private readonly List<string> _heard = [];
    private LaserButton? _chosen;
    private double _now = 100;

    public ButtonLearnerTests()
    {
        _learner = new ButtonLearner(scanCode => $"{scanCode:X}", () => _now);
        _learner.Chosen += button =>
        {
            _chosen = button;
            _heard.Add(button is null ? "pointer" : "button");
        };
        _learner.Refused += name => _heard.Add($"refused {name}");
        _learner.Cancelled += () => _heard.Add("cancelled");
    }

    private void Down(InputDevice device, params int[] keys)
    {
        foreach (var key in keys) _learner.Key(device, key, down: true);
    }

    private void Tap(InputDevice device, int key, double seconds)
    {
        _learner.Key(device, key, down: true);
        _now += seconds;
        _learner.Key(device, key, down: false);
    }

    [Fact]
    public void PointerOfANorwiiRemote()
    {
        Down(Norwii, Ctrl);
        Assert.Empty(_heard);
        Down(Norwii, L);
        Assert.Equal(["pointer"], _heard);
    }

    [Fact]
    public void PointerThroughTheDongle()
    {
        _learner.Pointer();
        Assert.Equal(["pointer"], _heard);
    }

    /// <summary>They change slides.</summary>
    [Fact]
    public void OtherKeysOfANorwiiRemoteAreRefused()
    {
        Tap(Norwii, PageDown, 0.1);
        Assert.Equal(["refused E051"], _heard);
    }

    [Fact]
    public void AKeyWithItsModifiers()
    {
        Down(Remote, Shift, Ctrl, B);
        Assert.Equal(["button"], _heard);
        Assert.Equal(new LaserButton.Key(B, KeyModifiers.Ctrl | KeyModifiers.Shift, "Ctrl+Shift+30", Remote), _chosen);
    }

    [Fact]
    public void AMouseButtonWhenItGoesDown()
    {
        _learner.Mouse(Remote, 4, down: false);
        Assert.Empty(_heard);
        _learner.Mouse(Remote, 4, down: true);
        Assert.Equal(new LaserButton.Mouse(4, Remote), _chosen);
    }

    /// <summary>A remote taps it; a person on the way to a shortcut holds it.</summary>
    [Fact]
    public void AModifierAloneOnlyWhenTapped()
    {
        Tap(Remote, Ctrl, ButtonLearner.RemoteTap * 2);
        Assert.Empty(_heard);
        Tap(Remote, Ctrl, ButtonLearner.RemoteTap / 2);
        Assert.Equal(new LaserButton.Key(Ctrl, KeyModifiers.None, "1D", Remote), _chosen);
    }

    [Fact]
    public void ALaptopsOwnModifierIsRefused()
    {
        Tap(Laptop, Ctrl, 0.01);
        Assert.Equal(["refused 1D จาก Standard PS/2 Keyboard"], _heard);
    }

    [Fact]
    public void EscapeCancelsAndAltF4IsLeftToTheWindow()
    {
        Down(Laptop, Alt, F4);
        Assert.Empty(_heard);
        _learner.Key(Laptop, Alt, down: false);
        Down(Laptop, Escape);
        Assert.Equal(["cancelled"], _heard);
    }
}
