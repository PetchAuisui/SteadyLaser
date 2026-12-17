namespace SteadyLaser.Core.Tests;

public class LaserButtonTests
{
    private static readonly InputDevice Dongle = new(0x3243, 0x382, "BLE Presenter Dongle");
    private static readonly InputDevice Bluetooth = new(0x3243, 0x3A2, "Norwii N95s BLE");
    private static readonly InputDevice Laptop = new(0, 0, "Standard PS/2 Keyboard");
    private static readonly InputDevice OtherRemote = new(0x046D, 0xC53F, "Other Presenter");

    [Fact]
    public void RemoteMatchesByMaker()
    {
        Assert.True(Dongle.IsSameMaker(Bluetooth));
        Assert.False(Laptop.IsSameMaker(Dongle));
        Assert.False(Dongle.IsSameMaker(Laptop));
        Assert.True(Laptop.IsSameMaker(Laptop));
    }

    /// <summary>A Norwii remote's Pointer needs no binding, and its other keys mustn't get one.</summary>
    [Fact]
    public void WhichButtonsMayBeBound()
    {
        LaserButton F5(InputDevice? d) => new LaserButton.Key(0x3F, KeyModifiers.None, "F5", d);
        LaserButton Ctrl(InputDevice? d) => new LaserButton.Key(0x1D, KeyModifiers.None, "Ctrl", d);
        Assert.False(LaserButton.Allowed(F5(Dongle)));
        Assert.False(LaserButton.Allowed(new LaserButton.Mouse(4, Bluetooth)));
        Assert.False(LaserButton.Allowed(Ctrl(Laptop)));
        Assert.True(LaserButton.Allowed(F5(Laptop)));
        Assert.True(LaserButton.Allowed(Ctrl(OtherRemote)));
        Assert.True(LaserButton.Allowed(F5(null)));
    }

    [Fact]
    public void Titles()
    {
        Assert.Equal("ปุ่มเมาส์ 4", new LaserButton.Mouse(4, null).Title);
        Assert.Equal("F5 จาก Other Presenter", new LaserButton.Key(0x3F, KeyModifiers.None, "F5", OtherRemote).Title);
    }
}
