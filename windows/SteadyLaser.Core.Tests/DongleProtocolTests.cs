namespace SteadyLaser.Core.Tests;

/// <summary>The Norwii dongle's vendor reports. The bytes are ones a real N95s
/// sent through its "BLE Presenter Dongle" (3243:0382) after being told an app
/// was there.</summary>
public class DongleProtocolTests
{
    private static byte[] Bytes(string hex) => Convert.FromHexString(hex.Replace(" ", ""));
    private static DongleEvent? Parse(string hex) => DongleProtocol.Parse(Bytes(hex));

    /// <summary>Byte for byte what Norwii Presenter sends, and what the dongle took.</summary>
    [Theory]
    [InlineData(DongleMode.Pointer, "81 4B 52 03 03 02 00 26")]
    [InlineData(DongleMode.None, "81 4B 52 03 00 02 00 23")]
    [InlineData(DongleMode.PhysicalLaser, "81 4B 52 03 11 02 00 34")]
    public void AppCommands(DongleMode mode, string expected) =>
        Assert.Equal(Bytes(expected), DongleProtocol.AppCommand(mode));

    [Fact]
    public void ChecksumIsTheLowByteOfTheSum()
    {
        Assert.Equal(Bytes("81 4B 41 02 00 00 00 0F"), DongleProtocol.Command(0x81, 0x4B, 0x41, 0x02));
        Assert.Equal(Bytes("FF FF 00 00 00 00 00 FE"), DongleProtocol.Command(0xFF, 0xFF));
    }

    [Fact]
    public void PointerKey()
    {
        Assert.Equal(new DongleEvent.PointerDown(), Parse("03 31 00 08 00 00 00 00"));
        Assert.Equal(new DongleEvent.PointerUp(), Parse("03 31 00 00 00 00 00 00"));
        Assert.Equal(new DongleEvent.PointerTap(), Parse("03 31 00 00 00 01 00 00"));
        Assert.Equal(new DongleEvent.PointerDoubleClick(), Parse("03 31 00 01 00 00 00 00"));
    }

    [Fact]
    public void TheRemoteTakingTheFlag()
    {
        Assert.Equal(new DongleEvent.AppFlag(0x03), Parse("03 51 4B 52 03 03 02 00"));
        Assert.Equal(new DongleEvent.AppFlag(0x00), Parse("03 51 4B 52 03 00 02 00"));
        Assert.Equal(new DongleEvent.AppFlag(DongleProtocol.AppFlag(DongleMode.PhysicalLaser)), Parse("03 51 4B 52 03 11 02 00"));
    }

    [Fact]
    public void OtherReports()
    {
        // The dongle's reply to "firmware and hardware version".
        Assert.Equal(new DongleEvent.Other("03 21 04 22 01 10 02 00"), Parse("03 21 04 22 01 10 02 00"));
        Assert.Equal(new DongleEvent.RemoteStatus(0x01), Parse("03 41 00 01 00 00 00 00"));
        Assert.Null(Parse("04 31 00 08 00 00 00 00"));   // only report 0x03 is the remote's
        Assert.Null(Parse("03 31 00"));                  // too short
    }

    [Theory]
    [InlineData("03 61 00 21 90 00 00 00", 32, 8)]     // x = 0x021, y = 0x009: one less each
    [InlineData("03 61 00 F5 1F FF 00 00", -10, -14)]  // x = 0xFF5 (-11), y = 0xFF1 (-15)
    [InlineData("03 61 00 0E 10 02 00 00", 13, 32)]    // x = 0x00E (14), y = 0x021 (33)
    // While the hand is still the remote keeps sending ±1: that's no movement.
    [InlineData("03 61 00 00 F0 FF 00 00", 0, 0)]
    [InlineData("03 61 00 01 00 00 00 00", 0, 0)]
    [InlineData("03 61 00 FF FF FF 00 00", 0, 0)]
    public void Motion(string hex, int dx, int dy) =>
        Assert.Equal(new DongleEvent.Motion(dx, dy), Parse(hex));

    [Theory, InlineData(0x7FF, 2046), InlineData(0x800, -2047), InlineData(0xFFE, -1), InlineData(0x002, 1)]
    public void AxisRange(int raw, int expected) => Assert.Equal(expected, DongleProtocol.Axis(raw));
}
