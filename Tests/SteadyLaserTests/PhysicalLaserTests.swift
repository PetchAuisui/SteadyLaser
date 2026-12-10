import XCTest
@testable import SteadyLaser

/// The remote's own physical laser, picked from the menu, the settings
/// window or Pointer's double click through the Norwii dongle.
@MainActor
final class PhysicalLaserTests: XCTestCase {
    private let domain = "local.steadylaser.tests.physical"
    private var settings: Settings!

    override func setUp() async throws {
        UserDefaults.standard.removePersistentDomain(forName: domain)
        settings = Settings(defaults: try XCTUnwrap(UserDefaults(suiteName: domain)))
    }

    override func tearDown() async throws {
        UserDefaults.standard.removePersistentDomain(forName: domain)
    }

    /// Laser → Spotlight → physical laser → Laser, as Norwii Presenter goes
    /// round its modes with Physical Laser last.
    func testDoubleClickGoesRoundAllThree() {
        var seen: [PointerChoice] = []
        for _ in 0..<4 {
            seen.append(settings.pointer(physicalAvailable: true))
            settings.setPointer(settings.pointer(physicalAvailable: true).next)
        }
        XCTAssertEqual(seen, [.laser, .spotlight, .physical, .laser])
    }

    func testOffByDefault() {
        XCTAssertFalse(settings.physicalLaser)
        XCTAssertEqual(settings.pointer(physicalAvailable: true), .laser)
    }

    /// Without the dongle the remote can't be told to fire it: the app's own
    /// pointer shows, and comes back as it was once the dongle is there again.
    func testNeedsTheDongle() {
        settings.kind = .spotlight
        settings.setPointer(.physical)
        XCTAssertEqual(settings.pointer(physicalAvailable: false), .spotlight)
        XCTAssertEqual(settings.pointer(physicalAvailable: true), .physical)
        XCTAssertEqual(PointerChoice.available(physical: false), [.laser, .spotlight])
        XCTAssertEqual(PointerChoice.available(physical: true), [.laser, .spotlight, .physical])
    }

    /// Picking Laser or Spotlight turns the physical laser off, and the
    /// change is announced once, so the dongle is told once.
    func testPickingTheAppsPointerTurnsItOff() {
        settings.setPointer(.physical)
        var changes = 0
        settings.onChange = { changes += 1 }
        settings.setPointer(.spotlight)
        XCTAssertFalse(settings.physicalLaser)
        XCTAssertEqual(settings.kind, .spotlight)
        XCTAssertEqual(changes, 1)
    }

    /// Picking the physical laser keeps the app's pointer for when it's off.
    func testPickingThePhysicalLaserKeepsTheKind() {
        settings.kind = .spotlight
        settings.setPointer(.physical)
        XCTAssertTrue(settings.physicalLaser)
        XCTAssertEqual(settings.kind, .spotlight)
    }
}
