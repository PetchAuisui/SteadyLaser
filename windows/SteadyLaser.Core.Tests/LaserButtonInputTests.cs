namespace SteadyLaser.Core.Tests;

public class LaserButtonInputTests
{
    private const int Ctrl = 0x1D, RightCtrl = 0xE01D, A = 0x1E, B = 0x30, L = 0x26;
    private static readonly InputDevice Norwii = new(0x3243, 0x3A2, "Norwii N95s BLE");
    private static readonly InputDevice Remote = new(0x1234, 1, "Some remote");
    private static readonly InputDevice Keyboard = new(0x5678, 1, "Keyboard");

    private readonly LaserButtonState _state;
    private readonly LaserButtonInput _input;
    private double _now = 100;
    private bool _locked;

    public LaserButtonInputTests()
    {
        _state = new LaserButtonState(() => _now);
        _input = new LaserButtonInput(_state, () => _now, () => _locked);
    }

    private void BindKey(int scanCode, KeyModifiers modifiers, InputDevice? device) =>
        _input.Bind(new LaserButton.Key(scanCode, modifiers, "", device));

    private void Press(InputDevice device, params int[] keys)
    {
        foreach (var key in keys) _input.Key(device, key, down: true);
    }

    /// <summary>After long enough that the press was a hold, not a tap.</summary>
    private void Release(InputDevice device, params int[] keys)
    {
        _now += 1;
        foreach (var key in keys) _input.Key(device, key, down: false);
    }

    [Fact]
    public void WithNothingBoundANorwiiRemoteTypesPointer()
    {
        var ended = 0;
        _input.ShortcutEnded += () => ended++;
        Press(Norwii, Ctrl, L);
        Assert.True(_state.Held);
        Release(Norwii, L, Ctrl);
        Assert.True(_state.Held);   // it ends with Ctrl+A, not with these keys
        Press(Norwii, Ctrl, A);
        Assert.False(_state.Held);
        Assert.Equal(1, ended);
    }

    [Fact]
    public void CtrlLOnAKeyboardIsNotPointer()
    {
        Press(Keyboard, Ctrl, L);
        Assert.False(_state.Held);
    }

    [Fact]
    public void WithAButtonBoundPointerIsLeftAlone()
    {
        BindKey(B, KeyModifiers.None, Remote);
        Press(Norwii, Ctrl, L);
        Assert.False(_state.Held);
    }

    [Fact]
    public void ABoundKeyHoldsTheLaser()
    {
        BindKey(B, KeyModifiers.None, Remote);
        Press(Remote, B, B, B);   // it repeats while held
        Assert.True(_state.Held);
        Release(Remote, B);
        Assert.False(_state.Held);
    }

    [Fact]
    public void OnlyFromTheRemoteItWasLearnedFrom()
    {
        BindKey(B, KeyModifiers.None, Remote);
        Press(Keyboard, B);
        Assert.False(_state.Held);
        BindKey(B, KeyModifiers.None, device: null);
        Press(Keyboard, B);
        Assert.True(_state.Held);
    }

    [Fact]
    public void ModifiersMustMatchForAPressButNotForARelease()
    {
        BindKey(B, KeyModifiers.Ctrl, Remote);
        Press(Remote, B);
        Assert.False(_state.Held);
        Release(Remote, B);
        Press(Remote, RightCtrl, B);
        Assert.True(_state.Held);
        Release(Remote, RightCtrl, B);
        Assert.False(_state.Held);
    }

    [Fact]
    public void AModifierCanBeTheButton()
    {
        BindKey(Ctrl, KeyModifiers.None, Remote);
        Press(Remote, Ctrl);
        Assert.True(_state.Held);
        Release(Remote, Ctrl);
        Assert.False(_state.Held);
    }

    [Fact]
    public void AMouseButton()
    {
        _input.Bind(new LaserButton.Mouse(4, Remote));
        _input.Mouse(Remote, 5, down: true);
        _input.Mouse(Keyboard, 4, down: true);
        Assert.False(_state.Held);
        _input.Mouse(Remote, 4, down: true);
        Assert.True(_state.Held);
        _now += 1;
        _input.Mouse(Remote, 4, down: false);
        Assert.False(_state.Held);
    }

    [Fact]
    public void NothingStartsWhileLocked()
    {
        _locked = true;
        Press(Norwii, Ctrl, L);
        Assert.False(_state.Held);
        BindKey(B, KeyModifiers.None, Remote);
        Press(Remote, B);
        Assert.False(_state.Held);
    }

    /// <summary>It's still held when the window that asked for it closes, and
    /// repeats: let go soon after, that would look like a tap and latch the laser on.</summary>
    [Fact]
    public void AButtonJustChosenWaitsForItsRelease()
    {
        _input.BindChosen(new LaserButton.Key(B, KeyModifiers.None, "", Remote));
        Press(Remote, B, B);
        Assert.False(_state.Held);
        Release(Remote, B);
        Assert.False(_state.Held);
        Press(Remote, B);
        Assert.True(_state.Held);
    }

    /// <summary>It's chosen by its release.</summary>
    [Fact]
    public void AModifierJustChosenWorksAtOnce()
    {
        _input.BindChosen(new LaserButton.Key(Ctrl, KeyModifiers.None, "", Remote));
        Press(Remote, Ctrl);
        Assert.True(_state.Held);
    }

    [Fact]
    public void UnpluggedMidPressLetsGo()
    {
        BindKey(B, KeyModifiers.None, Remote);
        Press(Remote, B);
        _input.DevicesChanged([Keyboard]);
        Assert.True(_state.Held);
        _input.DevicesChanged([Remote]);
        Assert.False(_state.Held);
        Press(Remote, B);   // plugged in again
        Assert.True(_state.Held);
    }

    [Fact]
    public void ALostRemoteLetsGoOfPointer()
    {
        Press(Norwii, Ctrl, L);
        _input.DevicesChanged([Norwii]);
        Assert.False(_state.Held);
    }

    /// <summary>The dongle holds Pointer, not these keys: it says itself when it's gone.</summary>
    [Fact]
    public void AnotherDeviceThatGoesDoesNotEndAHoldOfTheDongle()
    {
        Press(Norwii, Ctrl, L, Ctrl, A);
        _state.Pressed(PressSource.Dongle);
        _input.DevicesChanged([Norwii]);
        Assert.True(_state.Held);
    }

    /// <summary>The press that woke the PC may still be arriving.</summary>
    [Fact]
    public void ABoundKeyWaitsAMomentAfterThePcComesBack()
    {
        BindKey(B, KeyModifiers.None, Remote);
        _input.CameBack();
        Press(Remote, B);
        Assert.False(_state.Held);
        Release(Remote, B);
        _now += ButtonGate.AfterBack;
        Press(Remote, B);
        Assert.True(_state.Held);
    }

    /// <summary>Its release may never come: the remote was unplugged.</summary>
    [Fact]
    public void AModifierLeftDownIsForgotten()
    {
        BindKey(B, KeyModifiers.None, Remote);
        Press(Remote, Ctrl, B);
        Assert.False(_state.Held);
        _input.DevicesChanged([]);
        Press(Remote, B);
        Assert.True(_state.Held);
    }
}
