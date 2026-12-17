using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using SteadyLaser.Core;

namespace SteadyLaser.App;

/// <summary>The icon next to the clock. A click opens the settings window, a
/// right click the menu.</summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly MessageWindow _window;
    private readonly LaserApp _app;
    private readonly Action _openSettings;
    private readonly TrayMenu _menu;
    private nint _icon;
    private (bool On, bool Light)? _drawn;

    public TrayIcon(MessageWindow window, LaserApp app, TrayMenu menu, Action openSettings)
    {
        (_window, _app, _menu, _openSettings) = (window, app, menu, openSettings);
        window.Tray += Clicked;
        window.TaskbarRestarted += Add;
        window.ThemeChanged += Update;
        app.Changed += Update;
        Add();
    }

    private Native.NOTIFYICONDATA Data => new()
    {
        cbSize = Marshal.SizeOf<Native.NOTIFYICONDATA>(),
        hWnd = _window.Handle,
        uID = 1,
        uFlags = Native.NIF_MESSAGE | Native.NIF_ICON | Native.NIF_TIP | Native.NIF_SHOWTIP,
        uCallbackMessage = MessageWindow.TrayMessage,
        hIcon = _icon,
        szTip = "Steady Laser: " + _app.Settings.Mode.Title(),
        szInfo = "", szInfoTitle = "",
        uVersion = 4,
    };

    private void Add()
    {
        // The taskbar may not be there yet at login: TaskbarCreated brings this back then.
        if (!Tell(Native.NIM_ADD)) Log.Write("the tray icon couldn't be added");
        Tell(Native.NIM_SETVERSION);
    }

    private void Update() => Tell(Native.NIM_MODIFY);

    /// <summary>Tells the taskbar how the icon is now.</summary>
    private bool Tell(uint message)
    {
        var old = Redraw();
        var data = Data;
        var told = Native.Shell_NotifyIconW(message, ref data);
        if (old != 0) Native.DestroyIcon(old);
        return told;
    }

    private void Clicked(int message, int x, int y)
    {
        const int select = Native.WM_USER, keySelect = Native.WM_USER + 1;
        if (message is select or keySelect) _openSettings();
        else if (message == Native.WM_CONTEXTMENU) _menu.Build().Show(_window.Handle, x, y);
    }

    // What it looks like

    /// <summary>Returns the icon it replaced, for the caller to let go of once
    /// the taskbar has the new one.</summary>
    private nint Redraw()
    {
        var look = (On: _app.Settings.Mode != LaserMode.Off, Light: TaskbarIsLight());
        if (_drawn == look) return 0;
        _drawn = look;
        var old = _icon;
        _icon = Draw(look.On, look.Light);
        return old;
    }

    /// <summary>A ring with a dot, like ◉ on the Mac: the dot is red while the laser is on.</summary>
    private static nint Draw(bool on, bool light)
    {
        const int smallIcon = 49;   // SM_CXSMICON
        var size = Native.GetSystemMetricsForDpi(smallIcon, Native.GetDpiForSystem());
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var ring = new SolidColorBrush(light ? Color.FromRgb(0x20, 0x20, 0x20) : Colors.White) { Opacity = on ? 1 : 0.55 };
            var dot = on ? new SolidColorBrush(Color.FromRgb(0xFF, 0x3B, 0x30)) : ring;
            var center = new Point(size / 2.0, size / 2.0);
            dc.DrawEllipse(null, new Pen(ring, size * 0.09), center, size * 0.42, size * 0.42);
            dc.DrawEllipse(dot, null, center, size * 0.22, size * 0.22);
        }
        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        using var stream = new MemoryStream();
        new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } }.Save(stream);
        var png = stream.ToArray();
        return Native.CreateIconFromResourceEx(png, png.Length, true, 0x00030000, size, size, 0);
    }

    private static bool TaskbarIsLight() =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0) is 1;

    public void Dispose()
    {
        var data = Data;
        Native.Shell_NotifyIconW(Native.NIM_DELETE, ref data);
        if (_icon != 0) Native.DestroyIcon(_icon);
        _icon = 0;
    }
}
