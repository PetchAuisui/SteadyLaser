using System.Runtime.InteropServices;
using SteadyLaser.Core;

namespace SteadyLaser.App;

internal sealed record MonitorInfo(Rect2 Bounds, Rect2 WorkArea, double Scale)
{
    public static List<MonitorInfo> All()
    {
        var found = new List<MonitorInfo>();
        Native.EnumDisplayMonitors(0, 0, (monitor, _, _, _) =>
        {
            var info = new Native.MONITORINFO { cbSize = Marshal.SizeOf<Native.MONITORINFO>() };
            if (!Native.GetMonitorInfoW(monitor, ref info)) return true;
            var scale = Native.GetDpiForMonitor(monitor, 0, out var dpi, out _) == 0 ? dpi / 96.0 : 1;
            found.Add(new MonitorInfo(info.rcMonitor.ToRect(), info.rcWork.ToRect(), scale));
            return true;
        }, 0);
        return found;
    }

    /// <summary>The edge the taskbar takes from the screen; the bottom, where
    /// it usually is, for one that hides itself and takes nothing.</summary>
    private ScreenEdge Taskbar =>
        WorkArea.MinY > Bounds.MinY ? ScreenEdge.Top
        : WorkArea.MinX > Bounds.MinX ? ScreenEdge.Left
        : WorkArea.MaxX < Bounds.MaxX ? ScreenEdge.Right : ScreenEdge.Bottom;

    /// <param name="all">Every monitor, this one too.</param>
    public Screen ToScreen(IReadOnlyList<MonitorInfo> all) =>
        new(Bounds, PointerArea.Of(Bounds, WorkArea, Taskbar, all.Select(m => m.Bounds), Scale), Scale);
}
