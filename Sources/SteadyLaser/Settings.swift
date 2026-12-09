import AppKit

enum LaserMode: String, CaseIterable {
    case off, moving, hold, always

    var title: String {
        switch self {
        case .off: "ปิด"
        case .moving: "แสดงเมื่อขยับเมาส์"
        case .hold: "แสดงเมื่อกดปุ่มเลเซอร์บนรีโมต"
        case .always: "เปิดตลอด"
        }
    }
}

/// What the pointer shows: a laser dot (looking like `LaserStyle`) or a spotlight.
enum PointerKind: String, CaseIterable {
    case laser, spotlight

    var title: String {
        switch self {
        case .laser: "เลเซอร์ (Laser)"
        case .spotlight: "สปอตไลต์ หรี่จอรอบวงกลม (Spotlight)"
        }
    }

    /// For a segment in the settings window.
    var shortTitle: String {
        switch self {
        case .laser: "เลเซอร์"
        case .spotlight: "สปอตไลต์"
        }
    }
}

/// How the laser dot looks.
enum LaserStyle: String, CaseIterable {
    case dot, glow, comet

    var title: String {
        switch self {
        case .dot: "จุด (Dot)"
        case .glow: "เรืองแสง (Glow)"
        case .comet: "ดาวหาง มีหาง (Comet)"
        }
    }

    /// For a segment in the settings window.
    var shortTitle: String {
        switch self {
        case .dot: "จุด"
        case .glow: "เรืองแสง"
        case .comet: "ดาวหาง"
        }
    }
}

enum LaserSize: String, CaseIterable {
    case small, medium, large

    var title: String {
        switch self {
        case .small: "เล็ก"
        case .medium: "กลาง"
        case .large: "ใหญ่"
        }
    }

    /// Radius of the solid core, in points.
    var radius: CGFloat {
        switch self {
        case .small: 6
        case .medium: 9
        case .large: 13
        }
    }
}

/// Size of the clear circle the spotlight leaves around the pointer.
enum SpotlightSize: String, CaseIterable {
    case xsmall, small, medium, large, xlarge

    var title: String {
        switch self {
        case .xsmall: "เล็กมาก"
        case .small: "เล็ก"
        case .medium: "กลาง"
        case .large: "ใหญ่"
        case .xlarge: "ใหญ่มาก"
        }
    }

    /// Radius of the clear circle, in points. Small, medium and large are
    /// the sizes the spotlight had when it followed the laser size.
    var radius: CGFloat {
        switch self {
        case .xsmall: 60
        case .small: 90
        case .medium: 135
        case .large: 195
        case .xlarge: 280
        }
    }

    /// The spotlight used to follow the laser size: start from the same circle.
    init(matching size: LaserSize) {
        switch size {
        case .small: self = .small
        case .medium: self = .medium
        case .large: self = .large
        }
    }
}

/// How dark the screen gets outside the spotlight circle.
enum SpotlightShade: String, CaseIterable {
    case lightest, light, medium, dark, darkest

    var title: String {
        let percent = Int((alpha * 100).rounded())
        switch self {
        case .lightest: return "จางมาก (\(percent)%)"
        case .light: return "จาง (\(percent)%)"
        case .medium: return "กลาง (\(percent)%)"
        case .dark: return "เข้ม (\(percent)%)"
        case .darkest: return "เข้มมาก (\(percent)%)"
        }
    }

    /// Opacity of the black outside the circle. Medium is the spotlight's
    /// shade from before it could be set.
    var alpha: CGFloat {
        switch self {
        case .lightest: 0.3
        case .light: 0.5
        case .medium: 0.7
        case .dark: 0.85
        case .darkest: 0.95
        }
    }
}

enum LaserColor: String, CaseIterable {
    case red, green, blue, magenta, orange

    var title: String {
        switch self {
        case .red: "แดง"
        case .green: "เขียว"
        case .blue: "น้ำเงิน"
        case .magenta: "ชมพู"
        case .orange: "ส้ม"
        }
    }

    var color: NSColor {
        switch self {
        case .red: NSColor(srgbRed: 1.00, green: 0.10, blue: 0.08, alpha: 1)
        case .green: NSColor(srgbRed: 0.20, green: 1.00, blue: 0.30, alpha: 1)
        case .blue: NSColor(srgbRed: 0.20, green: 0.55, blue: 1.00, alpha: 1)
        case .magenta: NSColor(srgbRed: 1.00, green: 0.20, blue: 0.85, alpha: 1)
        case .orange: NSColor(srgbRed: 1.00, green: 0.55, blue: 0.08, alpha: 1)
        }
    }
}

/// How hard the One Euro filter smooths hand tremor.
/// minCutoff: cutoff (Hz) when the hand is still — lower = steadier.
/// beta: how fast the cutoff opens up with speed — higher = less lag on fast moves.
enum Stability: String, CaseIterable {
    case low, medium, high

    var title: String {
        switch self {
        case .low: "ต่ำ (ตอบสนองไว)"
        case .medium: "กลาง"
        case .high: "สูง (นิ่งที่สุด)"
        }
    }

    /// For a segment in the settings window.
    var shortTitle: String {
        switch self {
        case .low: "ต่ำ"
        case .medium: "กลาง"
        case .high: "สูง"
        }
    }

    var minCutoff: Double {
        switch self {
        case .low: 4.0
        case .medium: 1.8
        case .high: 0.8
        }
    }

    var beta: Double {
        switch self {
        case .low: 0.010
        case .medium: 0.006
        case .high: 0.004
        }
    }
}

@MainActor
final class Settings {
    static let shared = Settings()

    /// `defaults` other than the standard ones keep a snapshot or a test off
    /// the user's own settings.
    init(defaults: UserDefaults = .standard) {
        self.defaults = defaults
    }

    /// Called after any setting changes.
    var onChange: (() -> Void)?

    private let defaults: UserDefaults

    private func value<T: RawRepresentable>(_ key: String, _ fallback: T) -> T where T.RawValue == String {
        guard let raw = defaults.string(forKey: key), let v = T(rawValue: raw) else { return fallback }
        return v
    }

    private func store<T: RawRepresentable>(_ v: T, _ key: String) where T.RawValue == String {
        defaults.set(v.rawValue, forKey: key)
        onChange?()
    }

    var mode: LaserMode {
        get { value("laserMode", .moving) }
        set {
            if newValue != .off { defaults.set(newValue.rawValue, forKey: "lastActiveMode") }
            store(newValue, "laserMode")
        }
    }

    /// The mode the hotkey returns to when turning the laser back on.
    var lastActiveMode: LaserMode {
        let m: LaserMode = value("lastActiveMode", .moving)
        return m == .off ? .moving : m
    }

    var kind: PointerKind {
        // Spotlight used to be a laser style: carry it over.
        get { value("pointerKind", defaults.string(forKey: "laserStyle") == "spotlight" ? .spotlight : .laser) }
        set { store(newValue, "pointerKind") }
    }

    var style: LaserStyle {
        get { value("laserStyle", .comet) }
        set { store(newValue, "laserStyle") }
    }

    var size: LaserSize {
        get { value("laserSize", .medium) }
        set { store(newValue, "laserSize") }
    }

    var spotlightSize: SpotlightSize {
        get { value("spotlightSize", SpotlightSize(matching: size)) }
        set { store(newValue, "spotlightSize") }
    }

    var spotlightShade: SpotlightShade {
        get { value("spotlightShade", .medium) }
        set { store(newValue, "spotlightShade") }
    }

    var color: LaserColor {
        get { value("laserColor", .red) }
        set { store(newValue, "laserColor") }
    }

    var stability: Stability {
        get { value("stability", .medium) }
        set { store(newValue, "stability") }
    }

    /// Button on the remote held down to show the laser (nil = none set).
    var laserButton: LaserButton? {
        get { (defaults.dictionary(forKey: "laserButton")).flatMap(LaserButton.init(plist:)) }
        set {
            if let newValue { defaults.set(newValue.plist, forKey: "laserButton") } else { defaults.removeObject(forKey: "laserButton") }
            onChange?()
        }
    }

    /// While the laser button shows the laser, the overlay takes the mouse so
    /// the hidden cursor doesn't hover, point at or click anything underneath.
    var detachCursor: Bool {
        get { defaults.object(forKey: "detachCursor") as? Bool ?? true }
        set {
            defaults.set(newValue, forKey: "detachCursor")
            onChange?()
        }
    }

    /// Have a Norwii USB dongle send the Pointer key straight to the app
    /// (`NorwiiDongle`) instead of as ⌃L / ⌃A.
    var useDongle: Bool {
        get { defaults.object(forKey: "useDongle") as? Bool ?? true }
        set {
            defaults.set(newValue, forKey: "useDongle")
            onChange?()
        }
    }

    var hideCursor: Bool {
        get { defaults.object(forKey: "hideCursor") as? Bool ?? true }
        set {
            defaults.set(newValue, forKey: "hideCursor")
            onChange?()
        }
    }

    /// Seconds without movement before the laser fades in "moving" mode.
    let idleDelay: CFTimeInterval = 1.5
    /// How long the comet tail lasts, in seconds.
    let trailDuration: CFTimeInterval = 0.12
}
