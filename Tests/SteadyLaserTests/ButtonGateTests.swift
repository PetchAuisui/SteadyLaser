import XCTest
@testable import SteadyLaser

/// The laser button doesn't count while the screen is locked, nor for a
/// moment after the Mac comes back, so a half of ⌃L … ⌃A lost to the lock
/// screen or the wake-up can't leave the laser on and the mouse held.
final class ButtonGateTests: XCTestCase {
    func testPressCountsNormally() {
        XCTAssertTrue(ButtonGate().pressCounts(at: 100, locked: false))
    }

    func testNoPressWhileLocked() {
        XCTAssertFalse(ButtonGate().pressCounts(at: 100, locked: true))
    }

    /// The remote sends ⌃A up to a second after the press that woke the Mac
    /// is let go; that ⌃A alone would show the laser and keep it on.
    func testNoPressForAMomentAfterComingBack() {
        var gate = ButtonGate()
        gate.cameBack(at: 100)
        XCTAssertFalse(gate.pressCounts(at: 100.1, locked: false))
        XCTAssertFalse(gate.pressCounts(at: 101.5, locked: false))
        XCTAssertTrue(gate.pressCounts(at: 100 + ButtonGate.afterBack, locked: false))
        XCTAssertTrue(gate.pressCounts(at: 130, locked: false))
    }

    func testLockedAfterTheMomentStillDoesNotCount() {
        var gate = ButtonGate()
        gate.cameBack(at: 100)
        XCTAssertFalse(gate.pressCounts(at: 110, locked: true))
    }
}
