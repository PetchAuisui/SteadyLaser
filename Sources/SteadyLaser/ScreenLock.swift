import AppKit
import QuartzCore

/// Tells the app when the Mac goes away from the user (screen locked, screen
/// saver, displays or the whole Mac asleep, another user's session) and when
/// it comes back.
///
/// The Norwii pointer key is two Control taps, ⌃L when a hold starts and ⌃A
/// when it ends, and the app can only count them: the first shows the laser,
/// the next hides it. A press made to wake the Mac or on the lock screen can
/// lose one of the two (the wake-up or the lock screen takes it), and then
/// every press after is the wrong way round: the laser stays on while the
/// key is up, with the overlay holding the mouse, so nothing can be clicked.
/// The app drops the laser on both edges and ignores the key for a moment
/// after the Mac comes back (`ButtonGate`).
@MainActor
final class ScreenLockWatcher {
    /// Called with true when the Mac goes away, false when it comes back.
    var onChange: ((_ away: Bool) -> Void)?
    /// Called with false when another user's session takes the screen (fast
    /// user switching), true when this one is back.
    var onSessionChange: ((_ active: Bool) -> Void)?
    private var observers: [NSObjectProtocol] = []

    func start() {
        let distributed = DistributedNotificationCenter.default()
        let workspace = NSWorkspace.shared.notificationCenter
        let events: [(NotificationCenter, Notification.Name, away: Bool)] = [
            (distributed, Notification.Name("com.apple.screenIsLocked"), true),
            (distributed, Notification.Name("com.apple.screenIsUnlocked"), false),
            (distributed, Notification.Name("com.apple.screensaver.didstart"), true),
            (distributed, Notification.Name("com.apple.screensaver.didstop"), false),
            (workspace, NSWorkspace.screensDidSleepNotification, true),
            (workspace, NSWorkspace.screensDidWakeNotification, false),
            (workspace, NSWorkspace.willSleepNotification, true),
            (workspace, NSWorkspace.didWakeNotification, false),
            (workspace, NSWorkspace.sessionDidResignActiveNotification, true),
            (workspace, NSWorkspace.sessionDidBecomeActiveNotification, false),
        ]
        for (center, name, away) in events {
            observers.append(center.addObserver(forName: name, object: nil, queue: .main) { [weak self] _ in
                MainActor.assumeIsolated {
                    DebugLog.write("screen: \(name.rawValue)")
                    self?.onChange?(away)
                    if name == NSWorkspace.sessionDidResignActiveNotification
                        || name == NSWorkspace.sessionDidBecomeActiveNotification {
                        self?.onSessionChange?(!away)
                    }
                }
            })
        }
    }

    /// Whether the lock screen is up, or this user's session isn't the one on
    /// screen, right now. Asked on each press rather than kept from the
    /// notifications, so a missed "unlocked" can't leave the button dead.
    static var isLocked: Bool {
        guard let info = CGSessionCopyCurrentDictionary() as? [String: Any] else { return false }
        if info["CGSSessionScreenIsLocked"] as? Bool == true { return true }
        if info["kCGSSessionOnConsoleKey"] as? Bool == false { return true }
        return false
    }
}

/// When a laser button press counts: not while the screen is locked, and not
/// for a moment after the Mac comes back, when the remote may still send the
/// ⌃A of the press that woke it (it sends ⌃A up to a second after a short
/// press is let go). Only presses are held back: letting go can only ever
/// hide the laser.
struct ButtonGate {
    static let afterBack: CFTimeInterval = 2

    private(set) var closedUntil: CFTimeInterval = -.infinity

    /// The Mac came back (unlocked, woke up, screen saver ended) at `now`.
    mutating func cameBack(at now: CFTimeInterval) {
        closedUntil = now + Self.afterBack
    }

    func pressCounts(at now: CFTimeInterval, locked: Bool) -> Bool {
        !locked && now >= closedUntil
    }
}
