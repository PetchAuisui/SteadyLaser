using System.Diagnostics;

namespace SteadyLaser.App;

internal static class Clock
{
    private static readonly Stopwatch Running = Stopwatch.StartNew();

    /// <summary>Seconds since the app started.</summary>
    public static double Now => Running.Elapsed.TotalSeconds;
}
