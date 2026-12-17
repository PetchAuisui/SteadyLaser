namespace SteadyLaser.App;

internal static class ScreenLock
{
    /// <summary>Whether the lock screen (or a permission prompt) has the
    /// screen right now. Asked on each press rather than kept, so a missed
    /// "unlocked" can't leave the button dead.</summary>
    public static bool IsLocked()
    {
        const uint readObjects = 1;
        var desktop = Native.OpenInputDesktop(0, false, readObjects);
        if (desktop == 0) return true;
        Native.CloseDesktop(desktop);
        return false;
    }
}
