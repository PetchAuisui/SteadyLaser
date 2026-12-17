using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace SteadyLaser.Probe;

/// <summary>The two ways to hide the cursor everywhere while other apps own
/// the mouse, and what happens to each when the process that did it is killed.</summary>
internal static class CursorHiding
{
    public const string Magnifier = "MagShowSystemCursor", SystemCursors = "SetSystemCursor";
    private static bool _magnifierReady;

    /// <summary>Returns what Windows said, for the report.</summary>
    public static string Hide(string method)
    {
        if (method == Magnifier)
        {
            if (!_magnifierReady && !(_magnifierReady = Native.MagInitialize())) return Failed("MagInitialize");
            return Native.MagShowSystemCursor(false) ? "ok" : Failed("MagShowSystemCursor");
        }
        // Every system cursor is replaced by a blank one.
        uint[] ids = [32512, 32513, 32514, 32515, 32516, 32642, 32643, 32644, 32645, 32646, 32648, 32649, 32650, 32651];
        var and = new byte[32 * 32 / 8];
        Array.Fill(and, (byte)0xFF);
        var failed = 0;
        foreach (var id in ids)
        {
            var blank = Native.CreateCursor(0, 0, 0, 32, 32, and, new byte[and.Length]);
            if (blank == 0 || !Native.SetSystemCursor(blank, id)) failed++;
        }
        return failed == 0 ? "ok" : $"{failed} of {ids.Length} cursors failed";
    }

    /// <summary>Undoes both, whoever hid it. Safe to call at any time.</summary>
    public static string Restore()
    {
        var magnifier = "ok";
        if (!_magnifierReady) _magnifierReady = Native.MagInitialize();
        if (!_magnifierReady) magnifier = Failed("MagInitialize");
        else if (!Native.MagShowSystemCursor(true)) magnifier = Failed("MagShowSystemCursor");
        const uint SPI_SETCURSORS = 0x57;
        var cursors = Native.SystemParametersInfoW(SPI_SETCURSORS, 0, 0, 0) ? "ok" : Failed("SPI_SETCURSORS");
        return $"magnifier {magnifier}, system cursors {cursors}";
    }

    /// <summary>What Windows thinks: 1 showing, 2 suppressed (touch), 0 hidden.</summary>
    public static string State()
    {
        var info = new Native.CURSORINFO { cbSize = Marshal.SizeOf<Native.CURSORINFO>() };
        return Native.GetCursorInfo(ref info) ? $"flags {info.flags}, handle {(info.hCursor == 0 ? "none" : "set")}" : "?";
    }

    private static string Failed(string call) => $"{call} failed: {new Win32Exception(Marshal.GetLastWin32Error()).Message}";

    // The process that gets killed

    private const string ChildArgument = "--hide-cursor";

    public static bool IsChild(string[] args) => args.Length == 2 && args[0] == ChildArgument;

    /// <summary>Hides the cursor, says so, and waits to be killed. If nobody
    /// does, it puts the cursor back by itself.</summary>
    public static int RunChild(string[] args)
    {
        Console.Out.WriteLine(Hide(args[1]));
        Console.Out.Flush();
        Thread.Sleep(15_000);
        Restore();
        return 0;
    }

    public static async Task<(Process Process, string Result)> StartChild(string method)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath ?? throw new InvalidOperationException("no process path"))
        {
            UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true,
        };
        start.ArgumentList.Add(ChildArgument);
        start.ArgumentList.Add(method);
        var child = Process.Start(start) ?? throw new IOException("the second process didn't start");
        return (child, await child.StandardOutput.ReadLineAsync() ?? "no answer");
    }
}
