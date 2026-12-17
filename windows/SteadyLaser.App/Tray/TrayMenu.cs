using SteadyLaser.Core;

namespace SteadyLaser.App;

/// <summary>The tray icon's menu: everything the settings window has, within
/// reach during a talk.</summary>
internal sealed class TrayMenu(LaserApp app, Action openSettings, Action learnButton, Action quit)
{
    /// <summary>As things are now.</summary>
    public PopupMenu Build()
    {
        var menu = new PopupMenu();
        menu.Label("โหมดเลเซอร์");
        Choices(menu, app.Settings.Mode, v => v.Title(), (s, v) => s.Mode = v);
        menu.Separator();
        AddLook(menu);
        menu.Separator();
        AddButtonAndCursor(menu);
        menu.Separator();
        menu.Item("ตั้งค่า…", openSettings);
        menu.Item("เปิด/ปิดเลเซอร์\tCtrl+Alt+L", app.Toggle);
        menu.Item("ออก", quit);
        return menu;
    }

    private void AddLook(PopupMenu menu)
    {
        var s = app.Settings;
        var pointers = menu.Submenu("รูปแบบ");
        pointers.Choices(Options.PointerChoices(app.PhysicalLaserAvailable), app.Pointer, v => v.Title(), v => app.Edit(s => s.SetPointer(v)));
        pointers.Separator();
        pointers.Label(Texts.SwitchHint(app));
        // Only the settings for what the pointer shows now.
        switch (app.Pointer)
        {
            case PointerChoice.Laser:
                Choices(menu.Submenu("รูปแบบเลเซอร์"), s.Style, v => v.Title(), (s, v) => s.Style = v);
                Choices(menu.Submenu("สี"), s.Color, v => v.Title(), (s, v) => s.Color = v);
                Choices(menu.Submenu("ขนาดเลเซอร์"), s.Size, v => v.Title(), (s, v) => s.Size = v);
                break;
            case PointerChoice.Spotlight:
                Choices(menu.Submenu("ขนาดสปอตไลต์"), s.SpotlightSize, v => v.Title(), (s, v) => s.SpotlightSize = v);
                Choices(menu.Submenu("ความทึบสปอตไลต์"), s.SpotlightShade, v => v.Title(), (s, v) => s.SpotlightShade = v);
                break;
        }
        Choices(menu.Submenu("ความนิ่ง"), s.Stability, v => v.Title(), (s, v) => s.Stability = v);
    }

    private void AddButtonAndCursor(PopupMenu menu)
    {
        var s = app.Settings;
        menu.Label("ปุ่มเลเซอร์: " + Texts.Button(s));
        menu.Item("เปลี่ยนปุ่มเลเซอร์…", learnButton);
        if (s.LaserButton is not null) menu.Item("กลับไปใช้ปุ่ม Pointer ของ Norwii", app.ClearButton);
        if (app.DongleConnected) Switch(menu, "รับปุ่ม Pointer ผ่าน dongle ของ Norwii", s.UseDongle, (s, on) => s.UseDongle = on);
        Switch(menu, "ซ่อนเคอร์เซอร์ตอนเลเซอร์แสดง", s.HideCursor, (s, on) => s.HideCursor = on);
        Switch(menu, "ตอนกดปุ่มเลเซอร์ เมาส์ไม่ไปชี้หรือคลิกอะไร", s.DetachCursor, (s, on) => s.DetachCursor = on);
        var atLogin = LoginItem.IsOn;
        menu.Item("เปิดอัตโนมัติตอนเข้าเครื่อง", () => LoginItem.Set(!atLogin), atLogin);
    }

    private void Choices<T>(PopupMenu menu, T now, Func<T, string> title, Action<Settings, T> set) where T : struct, Enum =>
        menu.Choices(Enum.GetValues<T>(), now, title, v => app.Edit(s => set(s, v)));

    private void Switch(PopupMenu menu, string text, bool on, Action<Settings, bool> set) =>
        menu.Item(text, () => app.Edit(s => set(s, !on)), on);
}
