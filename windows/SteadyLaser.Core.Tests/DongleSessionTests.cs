namespace SteadyLaser.Core.Tests;

/// <summary>The remote as the dongle reports it, from plugging in to quitting.</summary>
public class DongleSessionTests
{
    private const string Down = "0331000800000000", Up = "0331000000000000", DoubleClick = "0331000100000000";
    private const string Motion = "0361002190000000";   // 32, 8 counts
    private const string TellPointer = "81 4B 52 03 03 02 00 26", TellPhysical = "81 4B 52 03 11 02 00 34", TellNone = "81 4B 52 03 00 02 00 23";

    private double _now = 100;
    private bool _locked;
    private readonly List<string> _sent = [];
    private readonly List<(int, int)> _moves = [];
    private readonly Settings _settings = new();
    private readonly LaserEngine _engine;
    private readonly NorwiiDongle _dongle;
    private readonly DongleSession _session;

    public DongleSessionTests()
    {
        _engine = new LaserEngine(_settings, () => _now);
        _dongle = new NorwiiDongle(r => _sent.Add(DongleProtocol.Hex(r)), () => _now);
        _session = new DongleSession(_dongle, _engine, _settings, () => _now, () => _locked);
        _session.Moved += (x, y) => _moves.Add((x, y));
    }

    private void Report(params string[] reports)
    {
        foreach (var r in reports) _dongle.Received(Convert.FromHexString(r));
    }

    private void PlugIn()
    {
        _dongle.Attached("BLE Presenter Dongle");
        _dongle.Remind(now: true);
    }

    /// <summary>What was sent since the last time this was asked.</summary>
    private string[] Sent()
    {
        var sent = _sent.ToArray();
        _sent.Clear();
        return sent;
    }

    [Fact]
    public void ToldWhenPluggedInAndWhenTheAppQuits()
    {
        Assert.Empty(Sent());
        PlugIn();
        Assert.Equal([TellPointer], Sent());
        Assert.True(_session.InUse);
        _dongle.Stop();
        Assert.Equal([TellNone], Sent());
    }

    [Fact]
    public void AHoldShowsTheLaserAndMovesTheCursor()
    {
        PlugIn();
        Report(Motion);             // not held: not ours to move
        Assert.Empty(_moves);
        Report(Down, Motion, Motion, "03610001F0FF0000");   // the last one is a still hand
        Assert.True(_engine.Button.Held);
        Assert.Equal([(32, 8), (32, 8)], _moves);
        Report(Up);
        Assert.False(_engine.Button.Held);
    }

    /// <summary>Out of range with Pointer held: let go rather than keep the mouse.</summary>
    [Fact]
    public void SilenceEndsAHold()
    {
        PlugIn();
        Report(Down);
        _now += 1.9;
        Report(Motion);
        _now += 1.9;
        _session.CheckSilence();
        Assert.True(_session.Held);
        _now += 0.2;
        _session.CheckSilence();
        Assert.False(_session.Held);
        Assert.False(_engine.Button.Held);
    }

    [Fact]
    public void UnpluggedMidHoldLetsGo()
    {
        PlugIn();
        Report(Down);
        _dongle.Removed();
        Assert.False(_engine.Button.Held);
        Assert.False(_session.InUse);
    }

    [Fact]
    public void DoubleClickGoesRoundAndTellsTheRemote()
    {
        PlugIn();
        Sent();
        Report(DoubleClick);
        Assert.Equal(PointerKind.Spotlight, _settings.Kind);
        Assert.Empty(Sent());
        Report(DoubleClick);
        Assert.Equal([TellPhysical], Sent());
        Assert.True(_engine.PhysicalLaser);
        Report(DoubleClick);
        Assert.Equal([TellPointer], Sent());
        Assert.False(_engine.PhysicalLaser);
        Assert.Equal(PointerKind.Laser, _settings.Kind);
    }

    /// <summary>Told mid-hold, the remote would end it with a lone Ctrl+A.</summary>
    [Fact]
    public void AChangeDuringAHoldWaitsForItsEnd()
    {
        PlugIn();
        Report(Down);
        Sent();
        _settings.Mode = LaserMode.Off;
        Assert.Empty(Sent());
        Assert.True(_session.Held);
        Report(Up);
        Assert.Equal([TellNone], Sent());
        Assert.False(_session.InUse);
    }

    /// <summary>A hold reported in the physical laser mode: the remote was asleep when told.</summary>
    [Fact]
    public void ARemoteThatMissedThePhysicalLaserIsToldAgain()
    {
        _settings.SetPointer(PointerChoice.Physical);
        PlugIn();
        Assert.Equal([TellPhysical], Sent());
        Report(Down);
        Assert.True(_engine.Button.Held);
        Report(Up);
        Assert.Equal([TellPhysical], Sent());
    }

    [Fact]
    public void ARemoteThatWakesIsToldUnlessItAnswered()
    {
        const string woke = "0341000100000000", took = "03514B5203030200";
        PlugIn();
        Sent();
        Report(woke);
        Assert.Equal([TellPointer], Sent());
        Report(took);
        Assert.True(_dongle.RemoteAnswered);
        Report(woke);
        Assert.Empty(Sent());                // told a moment ago, and it answered
        _now += 4;
        Report(woke);
        Assert.Equal([TellPointer], Sent());
    }

    [Fact]
    public void NotUsedWhenTurnedOffOrAnotherUserIsOnScreen()
    {
        PlugIn();
        Sent();
        _session.SessionActive = false;
        Assert.Equal([TellNone], Sent());
        _session.SessionActive = true;
        Assert.Equal([TellPointer], Sent());
        _settings.UseDongle = false;
        Assert.Equal([TellNone], Sent());
        Report(Down);
        Assert.False(_engine.Button.Held);
        Assert.False(_session.PhysicalLaserAvailable);
    }

    [Fact]
    public void NothingHappensOnTheLockScreen()
    {
        PlugIn();
        _locked = true;
        Report(Down, DoubleClick);
        Assert.False(_engine.Button.Held);
        Assert.Equal(PointerKind.Laser, _settings.Kind);
    }

    [Fact]
    public void TheLearnWindowGetsThePress()
    {
        PlugIn();
        var learned = 0;
        _session.Learning = () => learned++;
        Report(Down, Up);
        Assert.Equal((1, false), (learned, _engine.Button.Held));
    }
}
