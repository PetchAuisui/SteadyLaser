import AppKit
import IOKit.hid

/// What the Norwii dongle reports on its vendor interface.
enum DongleEvent: Equatable, Sendable {
    /// `03 31 00 08`: the Pointer key is being held (the remote decides it's
    /// a hold, not a tap, a moment after it goes down).
    case pointerDown
    /// `03 31 00 00 00 00`: the key that was down came back up.
    case pointerUp
    /// `03 31 00 00 00 01`: Pointer pressed and let go quickly (Norwii
    /// Presenter's "click effect"), followed by a `pointerUp`.
    case pointerTap
    /// `03 31 00 01`: Pointer double clicked (Norwii Presenter's "change
    /// pointer type").
    case pointerDoubleClick
    /// `03 61 …`: how far the remote turned since the last report, in counts
    /// (one point each), y down. Sent about 100 times a second while Pointer
    /// is held; the remote doesn't move the cursor itself then.
    case motion(dx: Int, dy: Int)
    /// `03 51 4B 52 03 MM`: the remote took the "is there an app" flag MM.
    /// It's the remote that answers: asleep, it doesn't.
    case appFlag(UInt8)
    /// `03 41 00 SS`: the remote connected, woke or went away (Norwii
    /// Presenter's "transmitter status"; not seen from the N95s yet).
    case remoteStatus(UInt8)
    /// Anything else (replies to queries, other keys).
    case other([UInt8])
}

/// What the dongle is told about the app, which decides what the remote's
/// Pointer key does.
enum DongleMode: Equatable, Sendable {
    /// No app: Pointer sends ⌃L / ⌃A and the remote moves the cursor, or,
    /// after the remote's own double click, fires its physical laser.
    case none
    /// Pointer comes to the app as its own press, motion and release
    /// (`DongleEvent`), and the remote leaves the cursor alone.
    case pointer
    /// The remote fires its own physical laser while Pointer is held, as in
    /// Norwii Presenter's Physical Laser mode. A double click still comes to
    /// the app, to switch back.
    case physicalLaser
}

/// The Norwii vendor HID protocol, as Norwii Presenter speaks it (read from
/// its binary, then checked on a real N95s and its "BLE Presenter Dongle",
/// 3243:0382). Reports are 8 bytes, byte 0 the report ID: 0x03 in, 0x81 out.
enum DongleProtocol {
    static let vendorID = 0x3243
    /// The dongle's third HID interface, next to its keyboard and mouse.
    static let usagePage = 0xFF00
    static let reportLength = 8

    /// An output report: `payload` padded to 7 bytes, then the low byte of
    /// their sum, which the dongle checks.
    static func command(_ payload: [UInt8]) -> [UInt8] {
        var r = Array(payload.prefix(reportLength - 1))
        r += Array(repeating: 0, count: reportLength - 1 - r.count)
        r.append(UInt8(r.reduce(0) { ($0 + Int($1)) & 0xFF }))
        return r
    }

    /// Tells the dongle what the app wants the Pointer key to do (see
    /// `DongleMode`): the "is there an app" flag Norwii Presenter sends.
    static func appCommand(_ mode: DongleMode) -> [UInt8] {
        command([0x81, 0x4B, 0x52, 0x03, appFlag(mode), 0x02, 0x00])
    }

    /// The flag byte of the app command, echoed by the remote's answer
    /// (`03 51 4B 52 03 MM`). Bit 0 is "an app is there". Norwii Presenter
    /// sends 0x03 for its on-screen effects and 0x11 for its Physical Laser
    /// mode (read from its own log: while 0x11 is set it hears no long press
    /// at all, then a double click takes it on to the next mode), and 0x00
    /// when it quits.
    static func appFlag(_ mode: DongleMode) -> UInt8 {
        switch mode {
        case .none: 0x00
        case .pointer: 0x03
        case .physicalLaser: 0x11
        }
    }

    static func parse(_ r: [UInt8]) -> DongleEvent? {
        guard r.count >= 6, r[0] == 0x03 else { return nil }
        switch (r[1], r[2], r[3]) {
        case (0x31, 0x00, 0x08): return .pointerDown
        case (0x31, 0x00, 0x01): return .pointerDoubleClick
        case (0x31, 0x00, 0x00) where r[4] == 0 && r[5] == 0: return .pointerUp
        case (0x31, 0x00, 0x00) where r[4] == 0 && r[5] == 1: return .pointerTap
        case (0x61, _, _):
            return .motion(dx: axis(Int(r[3]) | Int(r[4] & 0x0F) << 8),
                           dy: axis(Int(r[4] >> 4) | Int(r[5]) << 4))
        case (0x51, 0x4B, 0x52) where r[4] == 0x03: return .appFlag(r[5])
        case (0x41, 0x00, _): return .remoteStatus(r[3])
        default: return .other(r)
        }
    }

    /// A 12-bit two's complement axis, shrunk toward zero by one count the
    /// way Norwii Presenter reads it. The remote sends ±1 all the time while
    /// the hand is still; counted, they'd drift the pointer.
    static func axis(_ v: Int) -> Int {
        v & 0x800 != 0 ? v - 0xFFF : max(v - 1, 0)
    }
}

/// Where the cursor goes for a dongle motion report.
enum DongleCursor {
    /// Norwii Presenter moves its pointer one point per count.
    static let pointsPerCount: CGFloat = 1

    /// `p` moved by `dx`, `dy` counts (y down, AppKit's is up), kept on the
    /// screens: a step that would leave every screen stops at the edge of
    /// the one it was on, so the cursor can cross to a screen next to it but
    /// not off the desktop.
    static func moved(_ p: CGPoint, dx: Int, dy: Int, screens: [CGRect]) -> CGPoint {
        let q = CGPoint(x: p.x + CGFloat(dx) * pointsPerCount, y: p.y - CGFloat(dy) * pointsPerCount)
        if screens.contains(where: { NSMouseInRect(q, $0, false) }) { return q }
        guard let home = screens.first(where: { NSMouseInRect(p, $0, false) }) ?? nearest(to: p, in: screens) else { return q }
        // The cursor's y runs from just above a screen's bottom edge to its
        // top edge (NSMouseInRect counts the top edge, not the bottom).
        return CGPoint(x: min(max(q.x, home.minX), home.maxX - 1), y: min(max(q.y, home.minY + 1), home.maxY))
    }

    private static func nearest(to p: CGPoint, in screens: [CGRect]) -> CGRect? {
        screens.min { distance(p, $0) < distance(p, $1) }
    }

    private static func distance(_ p: CGPoint, _ r: CGRect) -> CGFloat {
        hypot(max(r.minX - p.x, 0, p.x - r.maxX), max(r.minY - p.y, 0, p.y - r.maxY))
    }
}

/// Talks to a Norwii USB dongle over its vendor HID interface, the one
/// Norwii Presenter uses. Opening it needs no Input Monitoring: it isn't a
/// keyboard or a mouse, and the dongle's keyboard and mouse are left alone.
///
/// The dongle is told `mode`: with `.pointer` the Pointer key comes here as
/// its own press, motion and release (see `DongleEvent`), with
/// `.physicalLaser` the remote fires its own laser. The dongle passes that
/// on to the remote, which misses it while asleep, so it's told again
/// whenever it (re)appears, when the remote reports in, after the Mac comes
/// back, and when the remote is caught sending ⌃L / ⌃A anyway (`remind`).
/// It's told the app is gone when `mode` goes back to `.none` and on
/// `stop()`, so the remote goes back to sending ⌃L / ⌃A by itself.
@MainActor
final class NorwiiDongle {
    var onEvent: ((DongleEvent) -> Void)?
    /// A dongle came or went.
    var onConnectionChange: (() -> Void)?

    private var manager: IOHIDManager?
    /// Held from `start()` to `stop()`: the manager's callbacks point at self.
    private var retained: Unmanaged<NorwiiDongle>?
    private var devices: [IOHIDDevice] = []

    var isConnected: Bool { !devices.isEmpty }
    /// Name of the dongle, for the menu.
    private(set) var productName = ""

    /// What the remote's Pointer should do (`.none`: no app is there).
    var mode: DongleMode = .none {
        didSet { if mode != oldValue { tell() } }
    }

    func start() {
        guard manager == nil else { return }
        let m = IOHIDManagerCreate(kCFAllocatorDefault, IOOptionBits(kIOHIDOptionsTypeNone))
        manager = m
        IOHIDManagerSetDeviceMatching(m, [
            kIOHIDVendorIDKey: DongleProtocol.vendorID,
            kIOHIDPrimaryUsagePageKey: DongleProtocol.usagePage,
        ] as CFDictionary)
        let me = Unmanaged.passRetained(self)
        retained = me
        let context = me.toOpaque()
        // All three are called on the main run loop, where the manager is scheduled.
        IOHIDManagerRegisterDeviceMatchingCallback(m, { context, _, _, device in
            guard let context else { return }
            let me = Unmanaged<NorwiiDongle>.fromOpaque(context).takeUnretainedValue()
            MainActor.assumeIsolated { me.attached(device) }
        }, context)
        IOHIDManagerRegisterDeviceRemovalCallback(m, { context, _, _, device in
            guard let context else { return }
            let me = Unmanaged<NorwiiDongle>.fromOpaque(context).takeUnretainedValue()
            MainActor.assumeIsolated { me.removed(device) }
        }, context)
        IOHIDManagerRegisterInputReportCallback(m, { context, _, _, _, _, report, length in
            guard let context else { return }
            let me = Unmanaged<NorwiiDongle>.fromOpaque(context).takeUnretainedValue()
            let bytes = Array(UnsafeBufferPointer(start: report, count: length))
            MainActor.assumeIsolated { me.received(bytes) }
        }, context)
        // Common modes: reports keep coming while a menu is open or a slider
        // is dragged, rather than queueing up and arriving all at once.
        IOHIDManagerScheduleWithRunLoop(m, CFRunLoopGetMain(), CFRunLoopMode.commonModes.rawValue)
        let result = IOHIDManagerOpen(m, IOOptionBits(kIOHIDOptionsTypeNone))
        DebugLog.write("dongle: listening -> 0x\(String(UInt32(bitPattern: result), radix: 16))")
    }

    /// Tells the dongle the app is gone and stops listening. Called when the
    /// app quits, so the remote isn't left reporting to no one.
    func stop() {
        guard let m = manager else { return }
        send(DongleProtocol.appCommand(.none))
        IOHIDManagerUnscheduleFromRunLoop(m, CFRunLoopGetMain(), CFRunLoopMode.commonModes.rawValue)
        IOHIDManagerClose(m, IOOptionBits(kIOHIDOptionsTypeNone))
        manager = nil
        devices.removeAll()
        retained?.release()
        retained = nil
    }

    private var lastTold: CFTimeInterval = -.infinity
    /// The remote answered the last time it was told (the dongle only passes
    /// it on: a sleeping remote doesn't answer).
    private(set) var remoteAnswered = false

    /// Tells the dongle again whether an app is there: after the Mac comes
    /// back, or when the remote sent ⌃L / ⌃A although it should be reporting
    /// here (it was asleep, or another app told it otherwise). At most every
    /// few seconds unless `now`.
    func remind(now: Bool = false) {
        guard now || CACurrentMediaTime() - lastTold > 3 else { return }
        tell()
    }

    private func tell() {
        guard isConnected else { return }
        lastTold = CACurrentMediaTime()
        remoteAnswered = false
        send(DongleProtocol.appCommand(mode))
    }

    private func send(_ report: [UInt8]) {
        for device in devices {
            let result = report.withUnsafeBufferPointer {
                IOHIDDeviceSetReport(device, kIOHIDReportTypeOutput, CFIndex(report[0]), $0.baseAddress!, $0.count)
            }
            DebugLog.write("dongle: sent \(Self.hex(report)) -> 0x\(String(UInt32(bitPattern: result), radix: 16))")
        }
    }

    private func attached(_ device: IOHIDDevice) {
        guard !devices.contains(where: { $0 === device }) else { return }
        devices.append(device)
        productName = IOHIDDeviceGetProperty(device, kIOHIDProductKey as CFString) as? String ?? "Norwii"
        DebugLog.write("dongle: attached \"\(productName)\"")
        // Whatever an app left it at (Norwii Presenter, or this one if it
        // didn't get to quit properly), set it to what this one wants.
        // Norwii Presenter waits 50 ms after the dongle shows up.
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.05) { [weak self] in
            MainActor.assumeIsolated { self?.remind(now: true) }
        }
        onConnectionChange?()
    }

    private func removed(_ device: IOHIDDevice) {
        guard let i = devices.firstIndex(where: { $0 === device }) else { return }
        devices.remove(at: i)
        DebugLog.write("dongle: removed")
        onConnectionChange?()
    }

    private func received(_ bytes: [UInt8]) {
        guard let event = DongleProtocol.parse(bytes) else { return }
        switch event {
        case .motion: break   // ~100 a second while Pointer is held: too many to log
        default: DebugLog.write("dongle: \(Self.hex(bytes)) \(event)")
        }
        switch event {
        case let .appFlag(flag):
            remoteAnswered = flag == DongleProtocol.appFlag(mode)
        case .remoteStatus:
            // The flag goes to the remote, which misses it while asleep: tell
            // it again when it shows up, unless it already answered.
            remind(now: !remoteAnswered)
        default:
            break
        }
        onEvent?(event)
    }

    static func hex(_ bytes: [UInt8]) -> String {
        bytes.map { String(format: "%02X", $0) }.joined(separator: " ")
    }
}
