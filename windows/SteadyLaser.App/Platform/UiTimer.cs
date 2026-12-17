using System.Windows.Threading;

namespace SteadyLaser.App;

/// <summary>Timers that tick on the UI thread, which is where they're made.</summary>
internal static class UiTimer
{
    /// <summary>Not started yet.</summary>
    public static DispatcherTimer Every(double seconds, Action tick)
    {
        var timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromSeconds(seconds) };
        timer.Tick += (_, _) => tick();
        return timer;
    }
}

/// <summary>Does something once, this long after it was last asked to.</summary>
internal sealed class Delay
{
    private readonly DispatcherTimer _timer;

    public Delay(double seconds, Action action) => _timer = UiTimer.Every(seconds, () =>
    {
        Cancel();
        action();
    });

    public void Restart()
    {
        _timer.Stop();
        _timer.Start();
    }

    public void Cancel() => _timer.Stop();
}
