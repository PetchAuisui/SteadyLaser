using static SteadyLaser.Core.PressSource;

namespace SteadyLaser.Core.Tests;

/// <summary>Tap / hold / double-press handling, driven by a fake clock.</summary>
public class LaserButtonStateTests
{
    private double _now = 100;
    private int _doublePresses;
    private readonly LaserButtonState _button;

    public LaserButtonStateTests()
    {
        _button = new LaserButtonState(() => _now);
        _button.DoublePress += () => _doublePresses++;
    }

    // A bound key on a remote that sends taps

    private void Tap()
    {
        _button.Pressed(Key);
        _now += 0.02;
        _button.Released(Key);
    }

    /// <summary>One press of such a remote: a tap shows the laser, another hides it.</summary>
    private void TapPress(double shown)
    {
        Tap();
        Assert.True(_button.Held);
        _now += shown;
        Tap();
        Assert.False(_button.Held);
    }

    [Fact]
    public void TapLatchesAndNextTapHides()
    {
        Tap();
        _now += 3;
        Assert.True(_button.Held);
        Tap();
        Assert.False(_button.Held);
    }

    [Fact]
    public void LongHoldHidesOnRelease()
    {
        _button.Pressed(Key);
        _now += 1;
        Assert.True(_button.Held);
        _button.Released(Key);
        Assert.False(_button.Held);
    }

    [Fact]
    public void TwoTapPressesSwitch()
    {
        TapPress(0.7);
        _now += 0.7;
        TapPress(1.5);
        Assert.Equal(1, _doublePresses);
    }

    [Fact]
    public void ThirdPressStartsOver()
    {
        TapPress(0.5);
        _now += 0.8;
        TapPress(0.5);
        _now += 0.8;
        TapPress(0.5);
        Assert.Equal(1, _doublePresses);   // press 3 alone isn't a double press
        _now += 0.8;
        TapPress(0.5);
        Assert.Equal(2, _doublePresses);   // presses 3 and 4 are
    }

    [Fact]
    public void ResetForgetsTheLastPress()
    {
        TapPress(0.5);
        _button.Reset();
        _now += 0.8;
        TapPress(0.5);
        Assert.Equal(0, _doublePresses);
    }

    // Pointer's Ctrl+L … Ctrl+A

    private void ShortcutPress(double shown)
    {
        _button.Pressed(Shortcut);
        Assert.True(_button.Held);
        _now += shown;
        _button.Released(Shortcut);
        Assert.False(_button.Held);
    }

    /// <summary>Timings logged from the real remote. On the Mac the laser came
    /// 0.1 s after Ctrl+L; here it comes with it.</summary>
    [Theory]
    [InlineData(0.8, 0.6, 1)]    // shown 0.7 s there, next press 0.7 s later
    [InlineData(1.7, 0.7, 1)]    // the remote holds Ctrl+A back after a short press
    [InlineData(0.7, 1.3, 1)]    // a slow rhythm
    [InlineData(0.7, 1.7, 0)]    // two separate presses
    [InlineData(0.6, 0.2, 0)]    // fast: the remote's own double click, left to it
    [InlineData(2.6, 0.6, 0)]    // pointing at something, then again
    public void TwoShortcutPresses(double shown, double gap, int switches)
    {
        ShortcutPress(shown);
        _now += gap;
        ShortcutPress(1);
        Assert.Equal(switches, _doublePresses);
    }

    /// <summary>Told apart, a lost half can't turn the rest the wrong way round.</summary>
    [Fact]
    public void LostHalvesOfTheShortcut()
    {
        _button.Released(Shortcut);          // only Ctrl+A arrived
        Assert.False(_button.Held);
        _button.Pressed(Shortcut);           // its Ctrl+A is lost
        _now += 5;
        _button.Pressed(Shortcut);
        Assert.True(_button.Held);
        _now += 1;
        _button.Released(Shortcut);
        Assert.False(_button.Held);
    }

    // Presses the dongle reports

    private void DonglePress(double held)
    {
        _button.Pressed(Dongle);
        Assert.True(_button.Held);
        _now += held;
        _button.Released(Dongle);
        Assert.False(_button.Held);
    }

    [Fact]
    public void ShortDonglePressDoesNotLatch() => DonglePress(0.05);

    /// <summary>A release that got lost: the next press keeps the laser on, and its release hides it.</summary>
    [Fact]
    public void DonglePressWhileShownKeepsItOn()
    {
        _button.Pressed(Dongle);
        _now += 1;
        DonglePress(1);
    }

    /// <summary>The remote reports its own double click; two holds are just two holds.</summary>
    [Fact]
    public void DonglePressesDoNotSwitch()
    {
        DonglePress(0.7);
        _now += 0.7;
        DonglePress(1.5);
        _now += 0.8;
        DonglePress(0.5);
        _now += 0.8;
        ShortcutPress(0.5);
        Assert.Equal(0, _doublePresses);
    }
}
