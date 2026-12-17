using System.Windows.Interop;

namespace SteadyLaser.App;

/// <summary>A window nobody sees, for what Windows only tells to windows: the
/// hotkey, raw input, the tray icon, and devices, displays, the lock screen
/// and sleep coming and going.</summary>
internal sealed class MessageWindow : IDisposable
{
    public const int TrayMessage = Native.WM_APP + 1;
    private const int ToggleHotKey = 1;

    /// <summary>Sent by a second copy of the app to the one that runs.</summary>
    private static readonly uint ShowSettingsMessage = Native.RegisterWindowMessageW("SteadyLaser.ShowSettings"),
        QuitMessage = Native.RegisterWindowMessageW("SteadyLaser.Quit"),
        TaskbarCreated = Native.RegisterWindowMessageW("TaskbarCreated");

    private readonly HwndSource _source;

    public nint Handle => _source.Handle;

    /// <summary>Ctrl+Alt+L is the app's (another app may have taken it first).</summary>
    public bool HasHotKey { get; }

    public event Action? HotKey, ShowSettings, Quit, DevicesChanged, DisplaysChanged, TaskbarRestarted, ThemeChanged;
    public event Action<nint>? Input;
    /// <summary>The tray icon's event, and where.</summary>
    public event Action<int, int, int>? Tray;
    /// <summary>True when the PC goes away from the user (locked, asleep), false when it comes back.</summary>
    public event Action<bool>? AwayChanged;
    /// <summary>Whether this user's session is the one on screen.</summary>
    public event Action<bool>? SessionChanged;

    public MessageWindow()
    {
        _source = new HwndSource(new HwndSourceParameters("Steady Laser")
        {
            WindowStyle = Native.WS_POPUP, ExtendedWindowStyle = Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE, Width = 0, Height = 0,
        });
        _source.AddHook(Hook);
        const uint ctrlAltNoRepeat = 0x4003;
        HasHotKey = Native.RegisterHotKey(Handle, ToggleHotKey, ctrlAltNoRepeat, 'L');
        if (!HasHotKey) Log.Write("Ctrl+Alt+L is taken by another app");
        Native.WTSRegisterSessionNotification(Handle, 0);
    }

    /// <summary>From a second copy: to the one that runs.</summary>
    public static void TellRunningApp(bool quit)
    {
        Native.AllowSetForegroundWindow(-1);   // its window may come to the front
        Native.PostMessageW(Native.HWND_BROADCAST, quit ? QuitMessage : ShowSettingsMessage, 0, 0);
    }

    private nint Hook(nint hwnd, int message, nint w, nint l, ref bool handled)
    {
        switch (message)
        {
            case Native.WM_INPUT:
                Input?.Invoke(l);
                break;
            case Native.WM_HOTKEY:
                HotKey?.Invoke();
                break;
            case TrayMessage:
                // NOTIFYICON_VERSION_4: the event in the low word of l, the place in w.
                Tray?.Invoke((int)l & 0xFFFF, (short)(w & 0xFFFF), (short)(w >> 16 & 0xFFFF));
                break;
            case Native.WM_DEVICECHANGE:
                DevicesChanged?.Invoke();
                break;
            case Native.WM_DISPLAYCHANGE:
                DisplaysChanged?.Invoke();
                break;
            case Native.WM_SETTINGCHANGE:
                DisplaysChanged?.Invoke();   // the taskbar moved, say
                ThemeChanged?.Invoke();
                break;
            case Native.WM_POWERBROADCAST:
                const int suspend = 4, resumeAutomatic = 0x12;
                if (w == suspend) AwayChanged?.Invoke(true);
                else if (w == resumeAutomatic) AwayChanged?.Invoke(false);
                break;
            case Native.WM_WTSSESSION_CHANGE:
                Session((int)w);
                break;
            case Native.WM_ENDSESSION when w != 0:
                Quit?.Invoke();
                break;
            default:
                if (message == ShowSettingsMessage) ShowSettings?.Invoke();
                else if (message == QuitMessage) Quit?.Invoke();
                else if (message == TaskbarCreated) TaskbarRestarted?.Invoke();
                break;
        }
        return 0;
    }

    private void Session(int change)
    {
        const int consoleConnect = 1, consoleDisconnect = 2, remoteConnect = 3, remoteDisconnect = 4, locked = 7, unlocked = 8;
        switch (change)
        {
            case consoleConnect or remoteConnect:
                SessionChanged?.Invoke(true);
                AwayChanged?.Invoke(false);
                break;
            case consoleDisconnect or remoteDisconnect:
                AwayChanged?.Invoke(true);
                SessionChanged?.Invoke(false);
                break;
            case locked:
                AwayChanged?.Invoke(true);
                break;
            case unlocked:
                AwayChanged?.Invoke(false);
                break;
        }
    }

    public void Dispose()
    {
        Native.UnregisterHotKey(Handle, ToggleHotKey);
        Native.WTSUnRegisterSessionNotification(Handle);
        _source.Dispose();
    }
}
