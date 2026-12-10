import AppKit
import ServiceManagement

/// What the menu and the settings window show besides `Settings`, and what
/// they can ask the app to do. AppDelegate fills in the actions and calls
/// `changed()` whenever anything shown here may have changed.
@MainActor
final class AppModel: ObservableObject {
    let settings: Settings

    init(settings: Settings? = nil) {
        self.settings = settings ?? .shared
    }

    /// Why the laser button couldn't be bound, if it couldn't.
    var laserButtonError: String?

    var launchesAtLogin: Bool { SMAppService.mainApp.status == .enabled }

    /// A Norwii USB dongle is plugged in and sends Pointer to the app
    /// (`Settings.useDongle` on, the laser not off).
    var dongleInUse = false
    /// A Norwii USB dongle is plugged in, whether or not it's used.
    var dongleConnected = false
    /// The remote's physical laser is what Pointer shows now (told through the dongle).
    var physicalLaserInUse = false

    /// The physical laser can be picked: the dongle is there to tell the
    /// remote to fire it.
    var physicalLaserAvailable: Bool { dongleConnected && settings.useDongle }

    /// What Pointer shows, as the menu and the settings window show it.
    var pointer: PointerChoice { settings.pointer(physicalAvailable: physicalLaserAvailable) }
    var pointerChoices: [PointerChoice] { PointerChoice.available(physical: physicalLaserAvailable) }

    /// How the remote's Pointer switches Laser / Spotlight (and the physical laser).
    var switchHint: String {
        dongleInUse
            ? "ดับเบิลคลิก Pointer เพื่อวน เลเซอร์ → สปอตไลต์ → เลเซอร์จริงของรีโมต"
            : "กด Pointer 2 ครั้ง เว้นราวครึ่งวินาที เพื่อสลับ"
    }

    var dongleStatus: String {
        if !dongleConnected { return "ไม่พบ dongle: ใช้ ⌃L / ⌃A ที่รีโมตส่งมาแทน (ต่อ Bluetooth ตรงก็แบบนี้)" }
        if physicalLaserInUse { return "เสียบอยู่: แอปบอกรีโมตให้ยิงเลเซอร์จริงของมันเองตอนกดค้าง Pointer (ถ้ารีโมตหลับอยู่ จะได้รับตอนกดครั้งแรก)" }
        if dongleInUse { return "เสียบอยู่: แอปบอกรีโมตให้ส่งปุ่ม Pointer มาที่แอปตรงๆ แทน ⌃L / ⌃A (ถ้ารีโมตหลับอยู่ จะได้รับตอนกดครั้งแรก)" }
        return "เสียบอยู่ แต่ไม่ได้ใช้: รีโมตส่ง ⌃L / ⌃A ตามปกติ"
    }

    var learnLaserButton: () -> Void = {}
    var clearLaserButton: () -> Void = {}
    var toggleLaunchAtLogin: () -> Void = {}

    func changed() { objectWillChange.send() }
}
