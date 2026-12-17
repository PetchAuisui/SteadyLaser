using System.ComponentModel;
using System.Runtime.InteropServices;

namespace SteadyLaser.App;

/// <summary>
/// Hides the cursor everywhere while other apps own the mouse, for the modes
/// where clicks go through the laser. (While the laser button is held the
/// overlay owns the mouse and simply shows no cursor.) <see cref="CursorGuard"/>
/// brings it back if the app is killed meanwhile.
/// </summary>
internal static class CursorHider
{
    private static readonly AutoResetEvent Signal = new(false);
    private static readonly ManualResetEventSlim Settled = new(true);
    private static readonly Lock Gate = new();
    private static Thread? _thread;
    private static bool _wanted;

    /// <summary>The cursor thread's own.</summary>
    private static bool _magnifier, _replaced;

    /// <summary>Returns at once: the work is done on a thread of its own, so
    /// the drawing thread, which asks for it, never waits.</summary>
    public static void Set(bool hidden)
    {
        lock (Gate)
        {
            if (_wanted == hidden) return;
            _wanted = hidden;
            Settled.Reset();
            if (_thread is null)
            {
                _thread = new Thread(Run) { IsBackground = true, Name = "cursor" };
                _thread.Start();
            }
        }
        Signal.Set();
    }

    /// <summary>For when the app quits: waits until the cursor is back.</summary>
    public static void ShowAndWait()
    {
        Set(false);
        if (!Settled.Wait(1000)) RestoreNow();
    }

    /// <summary>Undoes both ways of hiding, whoever hid it, on the calling thread.</summary>
    public static void RestoreNow()
    {
        if (Native.MagInitialize()) Native.MagShowSystemCursor(true);
        ReloadSystemCursors();
    }

    private static void Run()
    {
        var hidden = false;
        while (true)
        {
            Signal.WaitOne();
            while (!IsSettled(hidden, out var wanted))
            {
                if (wanted) Hide();
                else Show();
                hidden = wanted;
            }
        }
    }

    /// <summary>Whether the cursor is the way it was last asked to be.</summary>
    private static bool IsSettled(bool hidden, out bool wanted)
    {
        lock (Gate)
        {
            wanted = _wanted;
            if (wanted != hidden) return false;
            Settled.Set();
            return true;
        }
    }

    private static void Hide()
    {
        CursorGuard.Start();
        if (!_magnifier) _magnifier = Native.MagInitialize();
        if (_magnifier && Native.MagShowSystemCursor(false)) return;
        Log.Write($"the cursor couldn't be hidden ({new Win32Exception(Marshal.GetLastWin32Error()).Message}), replacing it");
        ReplaceSystemCursors();
        _replaced = true;
    }

    private static void Show()
    {
        if (_magnifier) Native.MagShowSystemCursor(true);
        if (_replaced) ReloadSystemCursors();
        _replaced = false;
    }

    /// <summary>The other way: every system cursor becomes a blank one.</summary>
    private static void ReplaceSystemCursors()
    {
        uint[] ids = [32512, 32513, 32514, 32515, 32516, 32642, 32643, 32644, 32645, 32646, 32648, 32649, 32650, 32651];
        var and = new byte[32 * 32 / 8];
        Array.Fill(and, (byte)0xFF);
        foreach (var id in ids)
            if (Native.CreateCursor(0, 0, 0, 32, 32, and, new byte[and.Length]) is var blank and not 0)
                Native.SetSystemCursor(blank, id);
    }

    private static void ReloadSystemCursors()
    {
        const uint SPI_SETCURSORS = 0x57;
        Native.SystemParametersInfoW(SPI_SETCURSORS, 0, 0, 0);
    }
}
