using System.Runtime.InteropServices;
using SteadyLaser.Core;

namespace SteadyLaser.Probe;

internal sealed record MonitorInfo(Rect2 Bounds, Rect2 WorkArea, double Scale, int Hertz, bool Primary)
{
    public static List<MonitorInfo> All()
    {
        var found = new List<MonitorInfo>();
        Native.EnumDisplayMonitors(0, 0, (monitor, _, _, _) =>
        {
            var info = new Native.MONITORINFOEX { cbSize = Marshal.SizeOf<Native.MONITORINFOEX>() };
            if (!Native.GetMonitorInfoW(monitor, ref info)) return true;
            var scale = Native.GetDpiForMonitor(monitor, 0, out var dpi, out _) == 0 ? dpi / 96.0 : 1;
            var mode = new Native.DEVMODE { dmSize = (ushort)Marshal.SizeOf<Native.DEVMODE>() };
            var hertz = Native.EnumDisplaySettingsW(info.szDevice, -1, ref mode) ? (int)mode.dmDisplayFrequency : 0;
            found.Add(new MonitorInfo(info.rcMonitor.ToRect(), info.rcWork.ToRect(), scale, hertz, (info.dwFlags & 1) != 0));
            return true;
        }, 0);
        return found;
    }

    public Screen ToScreen() => new(Bounds, Scale);
}
