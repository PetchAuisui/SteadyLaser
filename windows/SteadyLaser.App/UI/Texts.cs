using SteadyLaser.Core;

namespace SteadyLaser.App;

/// <summary>What the menu and the settings window say about the app's state.</summary>
internal static class Texts
{
    public static string Button(Settings s) => s.LaserButton?.Title ?? "Pointer ของรีโมต Norwii";

    /// <summary>How the remote's Pointer switches Laser / Spotlight (and the physical laser).</summary>
    public static string SwitchHint(LaserApp app) => app.DongleInUse
        ? "ดับเบิลคลิก Pointer เพื่อวน เลเซอร์ → สปอตไลต์ → เลเซอร์จริงของรีโมต"
        : "กด Pointer 2 ครั้ง เว้นราวครึ่งวินาที เพื่อสลับ";

    public static string Dongle(LaserApp app) =>
        !app.DongleConnected ? "ไม่พบ dongle: ใช้ Ctrl+L / Ctrl+A ที่รีโมตส่งมาแทน (ต่อ Bluetooth ตรงก็แบบนี้) ให้ตั้งรีโมตเป็นโหมด Windows เพราะโหมด Mac จะส่ง Win+L ซึ่งล็อกจอ"
        : app.PhysicalLaserInUse ? "เสียบอยู่: แอปบอกรีโมตให้ยิงเลเซอร์จริงของมันเองตอนกดค้าง Pointer (ถ้ารีโมตหลับอยู่ จะได้รับตอนกดครั้งแรก)"
        : app.DongleInUse ? "เสียบอยู่: รีโมตส่งปุ่ม Pointer มาที่แอปตรงๆ (ถ้ารีโมตหลับอยู่ จะเริ่มหลังกดครั้งแรก)"
        : "เสียบอยู่ แต่ไม่ได้ใช้: รีโมตส่ง Ctrl+L / Ctrl+A ตามปกติ";
}
