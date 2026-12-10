import XCTest
@testable import SteadyLaser

/// The Norwii dongle's vendor reports. The bytes are ones a real N95s sent
/// through its "BLE Presenter Dongle" (3243:0382) after being told an app
/// was there.
final class NorwiiDongleTests: XCTestCase {
    private func bytes(_ hex: String) -> [UInt8] {
        hex.split(separator: " ").map { UInt8($0, radix: 16)! }
    }

    private func parse(_ hex: String) -> DongleEvent? { DongleProtocol.parse(bytes(hex)) }

    // MARK: Commands

    /// Byte for byte what Norwii Presenter sends, and what the dongle took.
    func testAppCommands() {
        XCTAssertEqual(DongleProtocol.appCommand(.pointer), bytes("81 4B 52 03 03 02 00 26"))
        XCTAssertEqual(DongleProtocol.appCommand(.none), bytes("81 4B 52 03 00 02 00 23"))
    }

    /// Norwii Presenter's Physical Laser mode: flag 0x11 (its log shows
    /// `81 4B 52 03 11 02 00` and the remote answering 0x11).
    func testPhysicalLaserCommand() {
        XCTAssertEqual(DongleProtocol.appCommand(.physicalLaser), bytes("81 4B 52 03 11 02 00 34"))
        XCTAssertEqual(DongleProtocol.parse(bytes("03 51 4B 52 03 11 02 00")), .appFlag(DongleProtocol.appFlag(.physicalLaser)))
    }

    func testChecksumIsTheLowByteOfTheSum() {
        XCTAssertEqual(DongleProtocol.command([0x81, 0x4B, 0x41, 0x02]), bytes("81 4B 41 02 00 00 00 0F"))
        XCTAssertEqual(DongleProtocol.command([0xFF, 0xFF]), bytes("FF FF 00 00 00 00 00 FE"))
    }

    // MARK: Pointer key

    func testPointerHold() {
        XCTAssertEqual(parse("03 31 00 08 00 00 00 00"), .pointerDown)
        XCTAssertEqual(parse("03 31 00 00 00 00 00 00"), .pointerUp)
    }

    func testPointerTapAndDoubleClick() {
        XCTAssertEqual(parse("03 31 00 00 00 01 00 00"), .pointerTap)
        XCTAssertEqual(parse("03 31 00 01 00 00 00 00"), .pointerDoubleClick)
    }

    func testTheRemoteTakingTheFlag() {
        XCTAssertEqual(parse("03 51 4B 52 03 03 02 00"), .appFlag(0x03))
        XCTAssertEqual(parse("03 51 4B 52 03 00 02 00"), .appFlag(0x00))
        // What the answer is compared with, to know the remote took it.
        XCTAssertEqual(DongleProtocol.appFlag(.pointer), 0x03)
        XCTAssertEqual(DongleProtocol.appFlag(.none), 0x00)
    }

    func testOtherReports() {
        // The dongle's reply to "firmware and hardware version".
        XCTAssertEqual(parse("03 21 04 22 01 10 02 00"), .other(bytes("03 21 04 22 01 10 02 00")))
        XCTAssertEqual(parse("03 41 00 01 00 00 00 00"), .remoteStatus(0x01))
        XCTAssertNil(parse("04 31 00 08 00 00 00 00"), "only report 0x03 is the remote's")
        XCTAssertNil(parse("03 31 00"), "too short")
    }

    // MARK: Motion

    func testMotion() {
        // x = 0x021, y = 0x009: 33 and 9 counts, one less each.
        XCTAssertEqual(parse("03 61 00 21 90 00 00 00"), .motion(dx: 32, dy: 8))
        // x = 0xFF5 (-11), y = 0xFF1 (-15).
        XCTAssertEqual(parse("03 61 00 F5 1F FF 00 00"), .motion(dx: -10, dy: -14))
        // x = 0x00E (14), y = 0x021 (33).
        XCTAssertEqual(parse("03 61 00 0E 10 02 00 00"), .motion(dx: 13, dy: 32))
    }

    /// While the hand is still the remote keeps sending ±1: that's no movement.
    func testStillHandDoesNotDrift() {
        XCTAssertEqual(parse("03 61 00 00 F0 FF 00 00"), .motion(dx: 0, dy: 0))
        XCTAssertEqual(parse("03 61 00 01 00 00 00 00"), .motion(dx: 0, dy: 0))
        XCTAssertEqual(parse("03 61 00 FF FF FF 00 00"), .motion(dx: 0, dy: 0))
    }

    func testAxisRange() {
        XCTAssertEqual(DongleProtocol.axis(0x7FF), 2046)
        XCTAssertEqual(DongleProtocol.axis(0x800), -2047)
        XCTAssertEqual(DongleProtocol.axis(0xFFE), -1)
        XCTAssertEqual(DongleProtocol.axis(0x002), 1)
    }

    // MARK: Cursor

    private let main = CGRect(x: 0, y: 0, width: 1440, height: 900)
    /// A second screen to the right of the main one, lower and smaller.
    private let right = CGRect(x: 1440, y: -200, width: 1280, height: 720)

    func testMovesOnePointPerCountWithYDown() {
        let p = DongleCursor.moved(CGPoint(x: 700, y: 400), dx: 30, dy: 20, screens: [main])
        XCTAssertEqual(p, CGPoint(x: 730, y: 380))
    }

    func testStopsAtTheScreenEdge() {
        // AppKit's cursor y runs 1…900 on a 900 pt screen, x 0…1439.
        let p = DongleCursor.moved(CGPoint(x: 1430, y: 890), dx: 50, dy: -50, screens: [main])
        XCTAssertEqual(p, CGPoint(x: 1439, y: 900))
        let q = DongleCursor.moved(CGPoint(x: 5, y: 5), dx: -50, dy: 50, screens: [main])
        XCTAssertEqual(q, CGPoint(x: 0, y: 1))
    }

    func testCrossesToTheScreenNextToIt() {
        let p = DongleCursor.moved(CGPoint(x: 1430, y: 300), dx: 40, dy: 0, screens: [main, right])
        XCTAssertEqual(p, CGPoint(x: 1470, y: 300))
    }

    /// Above the right screen's top there's no screen: stay on the main one.
    func testDoesNotLeaveTheDesktopWhereScreensDoNotMeet() {
        let p = DongleCursor.moved(CGPoint(x: 1430, y: 800), dx: 40, dy: 0, screens: [main, right])
        XCTAssertEqual(p, CGPoint(x: 1439, y: 800))
    }

    func testCursorOffEveryScreenComesBackToTheNearest() {
        let p = DongleCursor.moved(CGPoint(x: -100, y: 450), dx: -5, dy: 0, screens: [main, right])
        XCTAssertEqual(p, CGPoint(x: 0, y: 450))
    }
}
