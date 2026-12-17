using System.ComponentModel;
using System.Diagnostics;

namespace SteadyLaser.App;

/// <summary>
/// Windows doesn't bring the cursor back by itself when the app that hid it is
/// killed (tried on Windows 11), so before it's first hidden a second, tiny
/// process starts: this app again, which waits for the first to end and
/// restores the cursor.
/// </summary>
internal static class CursorGuard
{
    private const string Argument = "--cursor-guard";
    private static bool _started;

    public static void Start()
    {
        if (_started) return;
        _started = true;
        try
        {
            var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
            start.ArgumentList.Add(Argument);
            start.ArgumentList.Add(Environment.ProcessId.ToString());
            Process.Start(start)?.Dispose();
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            Log.Error("no cursor guard", e);
        }
    }

    /// <summary>Whether this process was started to be the guard.</summary>
    public static bool IsWanted(string[] args) => args.Length == 2 && args[0] == Argument;

    /// <summary>The guard's whole life. Returns its exit code.</summary>
    public static int Run(string[] args)
    {
        if (!int.TryParse(args[1], out var id)) return 1;
        try
        {
            using var app = Process.GetProcessById(id);
            app.WaitForExit();
        }
        catch (ArgumentException) { }   // already gone
        CursorHider.RestoreNow();
        return 0;
    }
}
