namespace SteadyLaser.App;

/// <summary>A native popup menu, built anew each time it's opened.</summary>
internal sealed class PopupMenu
{
    private readonly nint _handle = Native.CreatePopupMenu();

    /// <summary>What each item does, by its ID less one. A submenu shares its menu's.</summary>
    private readonly List<Action> _actions;

    public PopupMenu() => _actions = [];
    private PopupMenu(List<Action> actions) => _actions = actions;

    public void Label(string text) => Append(Native.MF_GRAYED, 0, text);
    public void Separator() => Append(Native.MF_SEPARATOR, 0, null);

    /// <summary>Returns its ID.</summary>
    public uint Item(string text, Action action, bool on = false)
    {
        _actions.Add(action);
        var id = (uint)_actions.Count;
        Append(on ? Native.MF_CHECKED : 0, (nint)id, text);
        return id;
    }

    /// <summary>One of several, marked with a dot.</summary>
    public void Choices<T>(IEnumerable<T> all, T selected, Func<T, string> title, Action<T> choose)
    {
        uint first = 0, last = 0, on = 0;
        foreach (var v in all)
        {
            last = Item(title(v), () => choose(v));
            if (first == 0) first = last;
            if (EqualityComparer<T>.Default.Equals(v, selected)) on = last;
        }
        if (on != 0) Native.CheckMenuRadioItem(_handle, first, last, on, 0);
    }

    public PopupMenu Submenu(string text)
    {
        var sub = new PopupMenu(_actions);
        Append(Native.MF_POPUP, sub._handle, text);
        return sub;
    }

    private void Append(uint flags, nint id, string? text) => Native.AppendMenuW(_handle, flags, id, text?.Replace("&", "&&"));

    /// <summary>Opens it and does what was picked.</summary>
    public void Show(nint hwnd, int x, int y)
    {
        const uint rightButton = 2, noNotify = 0x80, returnCommand = 0x100;
        // Without this and the empty message after, a click elsewhere wouldn't close it.
        Native.SetForegroundWindow(hwnd);
        var picked = Native.TrackPopupMenuEx(_handle, rightButton | noNotify | returnCommand, x, y, hwnd, 0);
        Native.PostMessageW(hwnd, Native.WM_NULL, 0, 0);
        Native.DestroyMenu(_handle);
        if (picked > 0) _actions[picked - 1]();
    }
}
