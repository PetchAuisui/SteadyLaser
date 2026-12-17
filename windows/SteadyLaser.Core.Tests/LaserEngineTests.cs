namespace SteadyLaser.Core.Tests;

public class LaserEngineTests
{
    private const double Step = 1 / 60.0;
    private static readonly Rect2 Bounds = new(0, 0, 1920, 1080);

    private double _now = 100;
    private Point2 _cursor = new(500, 500);
    private Screen[] _screens = [new(Bounds)];
    private bool _quiet;
    private readonly Settings _settings = new() { Mode = LaserMode.Always };
    private readonly LaserEngine _engine;

    public LaserEngineTests() => _engine = new LaserEngine(_settings, () => _now);

    private Frame Run(double seconds, Action? each = null)
    {
        Frame frame = default;
        for (var i = 0; i < Math.Ceiling(seconds / Step); i++)
        {
            _now += Step;
            each?.Invoke();
            frame = _engine.Update(_now, _cursor, _screens, _quiet);
        }
        return frame;
    }

    // Modes

    [Fact]
    public void AlwaysShowsAndSettlesOnAStillCursor()
    {
        var frame = Run(0.5);
        Assert.Equal((1.0, true, _cursor), (frame.Opacity, frame.Idle, frame.Position));
        Assert.True(frame.HideCursor);
        Assert.Empty(_engine.Trail);
    }

    [Theory]
    [InlineData(LaserMode.Off, false), InlineData(LaserMode.Hold, false), InlineData(LaserMode.Moving, true), InlineData(LaserMode.Always, true)]
    public void FollowsTheMouseUnlessTheRemoteFiresItsOwnLaser(LaserMode mode, bool follows)
    {
        _settings.Mode = mode;
        Assert.Equal(follows, _engine.FollowsMouse);
        _engine.PhysicalLaser = true;
        Assert.False(_engine.FollowsMouse);
    }

    [Fact]
    public void OffShowsNothing()
    {
        _settings.Mode = LaserMode.Off;
        var frame = Run(0.5, () => _cursor = new(_cursor.X + 10, 500));
        Assert.Equal((0.0, true, false), (frame.Opacity, frame.Idle, frame.HideCursor));
    }

    [Fact]
    public void MovingShowsUntilTheCursorRests()
    {
        _settings.Mode = LaserMode.Moving;
        Assert.Equal(0, Run(0.2).Opacity);
        Assert.Equal(1, Run(0.3, () => _cursor = new(_cursor.X + 5, 500)).Opacity);
        Assert.Equal(1, Run(1.3).Opacity);
        var rested = Run(1);
        Assert.Equal((0.0, true), (rested.Opacity, rested.Idle));
    }

    /// <summary>The overlay stops drawing at the first idle frame, so that can't
    /// come while the laser still has to go away by itself.</summary>
    [Fact]
    public void MovingIsNotIdleUntilTheLaserIsGone()
    {
        _settings.Mode = LaserMode.Moving;
        Run(0.3, () => _cursor = new(_cursor.X + 5, 500));
        Frame frame;
        do frame = Run(Step);
        while (!frame.Idle);
        Assert.Equal(0, frame.Opacity);
    }

    /// <summary>Turned off, the button shows nothing and leaves the mouse alone.
    /// (Off, the dongle is told there's no app, so the remote types Ctrl+L.)</summary>
    [Fact]
    public void OffIsOffForTheButtonToo()
    {
        _settings.Mode = LaserMode.Off;
        _engine.Button.Pressed(PressSource.Shortcut);
        Assert.Equal((0.0, true), (Run(0.5).Opacity, _engine.Button.Held));
        Assert.False(_engine.AbsorbsMouse);
    }

    /// <summary>Ctrl+Alt+L during a hold.</summary>
    [Fact]
    public void TurnedOffMidHoldItGoesAndGivesTheMouseBack()
    {
        _settings.Mode = LaserMode.Hold;
        _engine.Button.Pressed(PressSource.Dongle);
        Assert.Equal(1, Run(0.2).Opacity);
        _settings.Mode = LaserMode.Off;
        Assert.False(_engine.AbsorbsMouse);
        Assert.Equal(0, Run(0.5).Opacity);
    }

    /// <summary>A tap latches the laser on, but not for later.</summary>
    [Fact]
    public void ATapWhileOffShowsNothingOnceItIsOn()
    {
        _settings.Mode = LaserMode.Off;
        _engine.Button.Pressed(PressSource.Key);
        _engine.Button.Released(PressSource.Key);
        _settings.Mode = LaserMode.Hold;
        Assert.Equal(0, Run(0.5).Opacity);
        Assert.False(_engine.AbsorbsMouse);
    }

    [Fact]
    public void HoldShowsOnlyWhileTheButtonDoes()
    {
        _settings.Mode = LaserMode.Hold;
        Assert.Equal(0, Run(0.2, () => _cursor = new(_cursor.X + 5, 500)).Opacity);
        _engine.Button.Pressed(PressSource.Dongle);
        Assert.Equal(1, Run(0.2).Opacity);
        _engine.Button.Released(PressSource.Dongle);
        Assert.Equal(0, Run(0.5).Opacity);
    }

    /// <summary>The remote fires its own: movement shows nothing, but a press that still gets here does.</summary>
    [Fact]
    public void PhysicalLaserShowsOnlyAPress()
    {
        _engine.PhysicalLaser = true;
        Assert.Equal(0, Run(0.3, () => _cursor = new(_cursor.X + 5, 500)).Opacity);
        _engine.Button.Pressed(PressSource.Shortcut);
        Assert.Equal(1, Run(0.2).Opacity);
    }

    /// <summary>Over the settings window the laser stays hidden, unless the button shows it.</summary>
    [Fact]
    public void QuietArea()
    {
        _quiet = true;
        Assert.Equal(0, Run(0.3).Opacity);
        _engine.Button.Pressed(PressSource.Dongle);
        Assert.Equal(1, Run(0.3).Opacity);
    }

    // Movement

    [Fact]
    public void TheTailFollowsAndGoesAway()
    {
        Run(0.2);
        Run(0.3, () => _cursor = new(_cursor.X + 15, 500));
        Assert.InRange(_engine.Trail.Count, 5, 12);   // 0.12 s of it, at 60 Hz
        Run(1.5);
        Assert.Empty(_engine.Trail);
    }

    /// <summary>The cursor jumps to another screen: the laser jumps too, it doesn't sweep across.</summary>
    [Fact]
    public void AJumpDoesNotSweep()
    {
        Run(0.2);
        _cursor = new(1800, 900);
        var frame = Run(Step);
        Assert.Equal(_cursor, frame.Position);
        Assert.Single(_engine.Trail);
    }

    /// <summary>Two overlays ask in the same frame; the second gets the first's answer.</summary>
    [Fact]
    public void SecondScreenReusesTheFrame()
    {
        var first = Run(0.3);
        _cursor = new(900, 500);
        Assert.Equal(first, _engine.Update(_now + 0.0005, _cursor, _screens));
    }

    // Waking up

    [Fact]
    public void WakesForWhatChangesThePicture()
    {
        var wakes = 0;
        _engine.Wake += () => wakes++;
        Run(0.5);
        _engine.CursorMoved();
        _engine.CursorMoved();
        Assert.Equal(1, wakes);   // awake already the second time
        _settings.Color = LaserColor.Green;
        Assert.Equal(2, wakes);
        _engine.Button.Pressed(PressSource.Dongle);
        Assert.Equal(3, wakes);
    }

    /// <summary>Woken right after a frame, too soon for a new one: that old
    /// frame mustn't send the overlay back to sleep.</summary>
    [Fact]
    public void AWakeRightAfterAnIdleFrameIsNotLost()
    {
        _settings.Mode = LaserMode.Hold;
        Assert.True(Run(0.5).Idle);
        _engine.Button.Pressed(PressSource.Dongle);
        Assert.False(_engine.Update(_now + 0.001, _cursor, _screens).Idle);
    }

    [Fact]
    public void MovementDoesNotWakeAModeItCannotShowIn()
    {
        _settings.Mode = LaserMode.Hold;
        Run(0.5);
        var wakes = 0;
        _engine.Wake += () => wakes++;
        _engine.CursorMoved();
        Assert.Equal(0, wakes);
    }

    // Not a mouse

    [Fact]
    public void TakesTheMouseOnlyWhileTheButtonShowsTheLaser()
    {
        Assert.False(_engine.AbsorbsMouse);
        _engine.Button.Pressed(PressSource.Dongle);
        Assert.True(_engine.AbsorbsMouse);
        _settings.DetachCursor = false;
        Assert.False(_engine.AbsorbsMouse);
        _settings.DetachCursor = true;
        _engine.Button.Reset();
        Assert.False(_engine.AbsorbsMouse);
    }

    /// <summary>The cursor is kept off the taskbar, and the laser still gets there.</summary>
    [Fact]
    public void KeepsTheCursorOffTheTaskbar()
    {
        _screens = [new(Bounds, new Rect2(0, 0, 1920, 1032), 1)];
        _cursor = new(960, 1060);
        Assert.Null(Run(0.2).MoveCursorTo);   // only while the button shows the laser
        _engine.Button.Pressed(PressSource.Dongle);
        var frame = Run(0.5);
        Assert.Equal(new Point2(960, 1031), frame.MoveCursorTo);
        Assert.InRange(frame.Position.Y, 1078, 1080);
        // Let go: the laser fades where it was, with the cursor free again.
        _cursor = new(960, 1031);
        _engine.Button.Released(PressSource.Dongle);
        frame = Run(Step);
        Assert.Null(frame.MoveCursorTo);
        Assert.InRange(frame.Position.Y, 1078, 1080);
    }
}
