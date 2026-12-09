import XCTest
@testable import SteadyLaser

/// Tap / hold / double-press handling in `LaserController`, driven by a fake
/// clock. "Remote press" = the Norwii pointer's ⌃L … ⌃A: two quick taps,
/// each a press immediately followed by a release.
@MainActor
final class LaserButtonTimingTests: XCTestCase {
    private var controller: LaserController!
    private var now: CFTimeInterval = 100
    private var doublePresses = 0

    override func setUp() async throws {
        controller = LaserController()
        now = 100
        doublePresses = 0
        controller.clock = { [unowned self] in self.now }
        controller.onDoublePress = { [unowned self] in self.doublePresses += 1 }
    }

    private func tap() {
        controller.laserButtonPressed()
        now += 0.02
        controller.laserButtonReleased()
    }

    /// One remote press shown for `shown` seconds (⌃L tap, wait, ⌃A tap).
    private func remotePress(shown: CFTimeInterval) {
        tap()
        XCTAssertTrue(controller.buttonHeld, "⌃L should show the laser")
        now += shown
        tap()
        XCTAssertFalse(controller.buttonHeld, "⌃A should hide the laser")
    }

    func testTapLatchesAndNextTapHides() {
        tap()
        now += 3
        XCTAssertTrue(controller.buttonHeld)
        tap()
        XCTAssertFalse(controller.buttonHeld)
    }

    func testLongHoldHidesOnRelease() {
        controller.laserButtonPressed()
        now += 1
        XCTAssertTrue(controller.buttonHeld)
        controller.laserButtonReleased()
        XCTAssertFalse(controller.buttonHeld)
    }

    /// Timings logged from the real remote: shown ~0.7 s, next press ~0.7 s later.
    func testTwoRemotePressesSwitch() {
        remotePress(shown: 0.7)
        now += 0.7
        remotePress(shown: 1.5)
        XCTAssertEqual(doublePresses, 1)
    }

    func testThirdPressStartsOver() {
        remotePress(shown: 0.5)
        now += 0.8
        remotePress(shown: 0.5)
        now += 0.8
        remotePress(shown: 0.5)
        XCTAssertEqual(doublePresses, 1, "press 3 alone isn't a double press")
        now += 0.8
        remotePress(shown: 0.5)
        XCTAssertEqual(doublePresses, 2, "presses 3 and 4 are")
    }

    /// Faster than ~0.5 s is the remote's own double click (it switches the
    /// remote's mode), so the app must not count it.
    func testFastSecondPressIsLeftToTheRemote() {
        remotePress(shown: 0.5)
        now += 0.3
        remotePress(shown: 0.5)
        XCTAssertEqual(doublePresses, 0)
    }

    /// The remote holds back ⌃A for up to a second after a short press, so a
    /// "short" first press can show for 1.6 s.
    func testFirstPressShownUpToAboutOneAndAHalfSecondsCounts() {
        remotePress(shown: 1.6)
        now += 0.8
        remotePress(shown: 0.8)
        XCTAssertEqual(doublePresses, 1)
    }

    func testSlowRhythmUpToOneAndAHalfSeconds() {
        remotePress(shown: 0.6)
        now += 1.4
        remotePress(shown: 0.6)
        XCTAssertEqual(doublePresses, 1)
        now += 3
        remotePress(shown: 0.6)
        now += 1.8
        remotePress(shown: 0.6)
        XCTAssertEqual(doublePresses, 1, "a pause of 1.8 s is two separate presses")
    }

    func testNormalPointingDoesNotSwitch() {
        remotePress(shown: 2.5)       // pointing at something
        now += 0.5
        remotePress(shown: 2.0)       // a long first press doesn't count
        now += 3
        remotePress(shown: 0.5)       // a gap over a second doesn't count
        XCTAssertEqual(doublePresses, 0)
    }

    // MARK: Presses the dongle reports

    /// One hold of Pointer as the dongle reports it: shown exactly while held.
    private func donglePress(held: CFTimeInterval) {
        controller.laserButtonPressed(exact: true)
        XCTAssertTrue(controller.buttonHeld)
        now += held
        controller.laserButtonReleased()
        XCTAssertFalse(controller.buttonHeld)
    }

    /// The remote reports a hold ~0.2 s in; let go right after, it must not
    /// latch the way a ⌃L tap does: no motion comes without the key held.
    func testShortDonglePressDoesNotLatch() {
        donglePress(held: 0.05)
        now += 2
        XCTAssertFalse(controller.buttonHeld)
    }

    /// A release that got lost: the next press keeps the laser on rather
    /// than turning it off, and its release hides it.
    func testDonglePressWhileShownKeepsItOn() {
        controller.laserButtonPressed(exact: true)
        now += 1
        controller.laserButtonPressed(exact: true)
        XCTAssertTrue(controller.buttonHeld)
        now += 1
        controller.laserButtonReleased()
        XCTAssertFalse(controller.buttonHeld)
    }

    /// The remote reports its own double click; two holds are just two holds.
    func testDonglePressesDoNotSwitch() {
        donglePress(held: 0.7)
        now += 0.7
        donglePress(held: 1.5)
        now += 0.8
        donglePress(held: 0.5)
        XCTAssertEqual(doublePresses, 0)
    }

    /// Back to ⌃L … ⌃A (the remote missed being told): those work as before.
    func testRemotePressesAfterDonglePresses() {
        donglePress(held: 0.6)
        now += 3
        remotePress(shown: 0.7)
        now += 0.7
        remotePress(shown: 1.5)
        XCTAssertEqual(doublePresses, 1)
        tap()
        now += 3
        XCTAssertTrue(controller.buttonHeld, "a ⌃L tap still latches")
    }

    func testResetForgetsTheLastPress() {
        remotePress(shown: 0.5)
        controller.resetLaserButton()
        now += 0.8
        remotePress(shown: 0.5)
        XCTAssertEqual(doublePresses, 0)
    }
}
