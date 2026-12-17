namespace SteadyLaser.Core.Tests;

public class ButtonGateTests
{
    [Fact]
    public void PressCountsNormally() => Assert.True(new ButtonGate().PressCounts(100, locked: false));

    [Fact]
    public void NoPressWhileLocked() => Assert.False(new ButtonGate().PressCounts(100, locked: true));

    [Fact]
    public void NoPressForAMomentAfterComingBack()
    {
        var gate = new ButtonGate();
        gate.CameBack(100);
        Assert.False(gate.PressCounts(100.1, false));
        Assert.False(gate.PressCounts(101.5, false));
        Assert.True(gate.PressCounts(100 + ButtonGate.AfterBack, false));
        Assert.True(gate.PressCounts(130, false));
        Assert.False(gate.PressCounts(130, true));
    }
}
