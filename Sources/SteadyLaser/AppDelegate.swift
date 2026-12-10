import AppKit
import Carbon.HIToolbox
import ServiceManagement

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate {
    private let settings = Settings.shared
    private let model = AppModel()
    private lazy var settingsWindow = SettingsWindow(model: model)
    private let controller = LaserController()
    private let capture = ButtonCapture()
    private var statusItem: NSStatusItem!

    private var laserButtonHotKey: UInt32?
    private var laserButtonMonitors: [Any] = []
    private var modifierButtonDown = false
    private var binding = LaserButton.norwiiPointer
    private let screenLock = ScreenLockWatcher()
    private var gate = ButtonGate()
    private var clickMonitor: Any?
    private let dongle = NorwiiDongle()
    private var signalSources: [DispatchSourceSignal] = []

    func applicationDidFinishLaunching(_ notification: Notification) {
        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        if let button = statusItem.button {
            let image = NSImage(systemSymbolName: "smallcircle.filled.circle", accessibilityDescription: "Steady Laser")
            image?.isTemplate = true
            button.image = image
        }

        settings.onChange = { [weak self] in
            guard let self else { return }
            self.refresh()
            self.controller.settingsChanged()
        }

        model.learnLaserButton = { [weak self] in self?.learnLaserButton(nil) }
        model.clearLaserButton = { [weak self] in self?.clearLaserButton(nil) }
        model.toggleLaunchAtLogin = { [weak self] in self?.toggleLaunchAtLogin(nil) }

        // ⌃⌥L toggles the laser on/off.
        HotKeyCenter.shared.register(keyCode: kVK_ANSI_L, modifiers: controlKey | optionKey) { [weak self] in
            guard let self else { return }
            self.settings.mode = (self.settings.mode == .off) ? self.settings.lastActiveMode : .off
        }

        // Pressing the laser button twice switches Laser / Spotlight.
        controller.onDoublePress = { [weak self] in
            guard let self else { return }
            self.settings.kind = (self.settings.kind == .laser) ? .spotlight : .laser
        }

        controller.quietArea = { [weak self] in self?.settingsWindow.visibleFrame }

        screenLock.onChange = { [weak self] away in self?.screenLockChanged(away: away) }
        screenLock.onSessionChange = { [weak self] active in self?.sessionChanged(active: active) }
        screenLock.start()
        watchClicksOnOverlay()

        dongle.onEvent = { [weak self] event in self?.dongleEvent(event) }
        dongle.onConnectionChange = { [weak self] in self?.dongleConnectionChanged() }
        quitOnSignals()

        installMainMenu()
        bindLaserButton()
        refresh()
        dongle.start()
        controller.start()

        // Opened by the user: show what the app does and how it's set up.
        // Opened by macOS at login: stay quietly in the menu bar.
        if !launchedAsLoginItem { settingsWindow.show() }
    }

    /// Whether macOS opened the app as a login item, read from the event
    /// that launched it.
    private var launchedAsLoginItem: Bool {
        guard let event = NSAppleEventManager.shared().currentAppleEvent,
              event.eventID == kAEOpenApplication
        else { return false }
        return event.paramDescriptor(forKeyword: keyAEPropData)?.enumCodeValue == keyAELaunchedAsLogInItem
    }

    /// Opening the app again (Finder, Spotlight, Launchpad) while it runs
    /// shows the settings window too.
    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        settingsWindow.show()
        return false
    }

    @objc private func openSettings(_ sender: Any?) {
        settingsWindow.show()
    }

    /// Never on screen (menu bar app), but gives the settings window the
    /// usual keys: ⌘, ⌘W ⌘M ⌘Q.
    private func installMainMenu() {
        let app = NSMenu()
        let open = action("ตั้งค่า…", #selector(openSettings(_:)))
        open.keyEquivalent = ","
        app.addItem(open)
        app.addItem(.separator())
        app.addItem(NSMenuItem(title: "ออก", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q"))

        let window = NSMenu(title: "หน้าต่าง")
        window.addItem(NSMenuItem(title: "ปิด", action: #selector(NSWindow.performClose(_:)), keyEquivalent: "w"))
        window.addItem(NSMenuItem(title: "ย่อ", action: #selector(NSWindow.performMiniaturize(_:)), keyEquivalent: "m"))

        let main = NSMenu()
        for sub in [app, window] {
            let item = NSMenuItem()
            item.submenu = sub
            main.addItem(item)
        }
        NSApp.mainMenu = main
    }

    func applicationWillTerminate(_ notification: Notification) {
        // The remote must go back to sending ⌃L / ⌃A and moving the cursor
        // itself, or its Pointer key does nothing once the app is gone.
        dongle.stop()
        controller.stop()
    }

    /// `pkill` (build.sh --install), Ctrl-C in a terminal, a closed terminal:
    /// quit properly, so the dongle is told the app is gone.
    private func quitOnSignals() {
        for sig in [SIGTERM, SIGINT, SIGHUP] {
            signal(sig, SIG_IGN)
            let source = DispatchSource.makeSignalSource(signal: sig, queue: .main)
            source.setEventHandler {
                MainActor.assumeIsolated { NSApp.terminate(nil) }
            }
            source.resume()
            signalSources.append(source)
        }
    }

    // MARK: - Laser button on the remote

    private func unbindLaserButton() {
        if let id = laserButtonHotKey { HotKeyCenter.shared.unregister(id) }
        laserButtonHotKey = nil
        laserButtonMonitors.forEach(NSEvent.removeMonitor)
        laserButtonMonitors.removeAll()
        resetButtonState()
    }

    /// Hides the laser, gives the mouse back and forgets any half-seen press.
    private func resetButtonState() {
        modifierButtonDown = false
        pendingPress?.cancel()
        pendingPress = nil
        annotating = false
        skipRelease = false
        stopDongleHold()
        controller.resetLaserButton()
    }

    // MARK: Screen locked, asleep, just back

    private func screenLockChanged(away: Bool) {
        resetButtonState()
        if !away {
            gate.cameBack(at: CACurrentMediaTime())
            // The dongle may have lost power while the Mac slept.
            dongle.remind(now: true)
        }
    }

    /// Whether this user's session is the one on screen. While another user's
    /// is, the remote is theirs: it goes back to ⌃L / ⌃A and moving the cursor.
    private var sessionActive = true

    private func sessionChanged(active: Bool) {
        sessionActive = active
        refresh()
    }

    // MARK: - Norwii dongle
    //
    // With the dongle told the app is there, Pointer comes as its own press
    // and release with the remote's motion in between, and the remote leaves
    // the cursor alone: the app moves it, one point per count as Norwii
    // Presenter does, so the laser, the spotlight and whatever is clicked
    // next all follow the remote as before.

    private var dongleHeld = false
    private var dongleLastReport: CFTimeInterval = 0
    private var dongleWatchdog: Timer?
    /// The remote sends motion every 10–50 ms while Pointer is held, even
    /// when the hand is still (the first comes up to ~0.25 s after the
    /// press). This long without any means its release got lost (out of
    /// range, flat battery): let go rather than leave the mouse held.
    private let dongleSilence: CFTimeInterval = 2

    /// Uses the dongle unless it's turned off in the settings, the laser is
    /// off or another user has the screen: then the remote's Pointer goes
    /// back to PowerPoint's ⌃L / ⌃A. With the physical laser picked, the
    /// remote is told to fire its own laser instead of reporting Pointer.
    private var wantedDongleMode: DongleMode {
        guard settings.useDongle && settings.mode != .off && sessionActive else { return .none }
        return settings.physicalLaser ? .physicalLaser : .pointer
    }

    private func updateDongle() {
        // Not mid-hold, though: told then, the remote sends a lone ⌃A when
        // Pointer is let go, which would latch the laser. The hold's end
        // brings this back round.
        if !dongleHeld { dongle.mode = wantedDongleMode }
        model.dongleConnected = dongle.isConnected
        model.dongleInUse = dongle.isConnected && dongle.mode != .none
        model.physicalLaserInUse = model.dongleInUse && dongle.mode == .physicalLaser
        controller.physicalLaser = model.physicalLaserInUse
        if !model.dongleInUse { stopDongleHold(releasing: true) }
    }

    private func dongleConnectionChanged() {
        refresh()
    }

    private func dongleEvent(_ event: DongleEvent) {
        guard model.dongleInUse else { return }
        switch event {
        case .pointerDown:
            if capture.isActive {
                capture.pointerFromDongle()
                return
            }
            // Its release is reported too, so no need to wait after the Mac
            // comes back as with ⌃L / ⌃A: only not on the lock screen.
            guard !ScreenLockWatcher.isLocked else {
                DebugLog.write("dongle: press ignored (screen locked)")
                return
            }
            dongleHeld = true
            dongleLastReport = CACurrentMediaTime()
            watchDongleSilence()
            controller.laserButtonPressed(exact: true)
        case .pointerUp:
            stopDongleHold(releasing: true)
            // Told to fire its own laser, the remote shouldn't report the
            // hold at all: it missed being told (asleep). Tell it again now
            // the hold is over, so the next press is the physical laser.
            if dongle.mode == .physicalLaser { dongle.remind(now: true) }
        case let .motion(dx, dy):
            guard dongleHeld else { return }
            dongleLastReport = CACurrentMediaTime()
            moveCursor(dx: dx, dy: dy)
        case .pointerDoubleClick:
            // Laser → Spotlight → the remote's physical laser → Laser. The
            // remote reports the double click in its physical laser mode
            // too, so it's also the way back from there.
            guard !ScreenLockWatcher.isLocked else { return }
            settings.setPointer(model.pointer.next)
        case .pointerTap, .appFlag, .remoteStatus, .other:
            break
        }
    }

    /// Ends a hold the dongle started, hiding the laser if `releasing`
    /// (otherwise the caller resets the laser button itself).
    private func stopDongleHold(releasing: Bool = false) {
        dongleWatchdog?.invalidate()
        dongleWatchdog = nil
        guard dongleHeld else { return }
        dongleHeld = false
        if releasing { controller.laserButtonReleased() }
        // Something changed during the hold (see `updateDongle`): tell the
        // dongle now. Not from inside whatever called this.
        DispatchQueue.main.async { [weak self] in
            MainActor.assumeIsolated {
                guard let self, self.dongle.mode != self.wantedDongleMode else { return }
                self.refresh()
            }
        }
    }

    private func watchDongleSilence() {
        dongleWatchdog?.invalidate()
        let timer = Timer(timeInterval: 0.5, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated {
                guard let self, self.dongleHeld,
                      CACurrentMediaTime() - self.dongleLastReport > self.dongleSilence else { return }
                DebugLog.write("dongle: nothing from the remote while held, laser off")
                self.stopDongleHold(releasing: true)
            }
        }
        // Common modes, as the dongle's reports: also while a menu is open.
        RunLoop.main.add(timer, forMode: .common)
        dongleWatchdog = timer
    }

    private func moveCursor(dx: Int, dy: Int) {
        guard dx != 0 || dy != 0 else { return }
        var p = DongleCursor.moved(NSEvent.mouseLocation, dx: dx, dy: dy, screens: NSScreen.screens.map(\.frame))
        // While the overlay holds the mouse, stay off the Dock and the menu
        // bar the way the laser controller keeps the cursor off them.
        if controller.absorbsMouse, let inside = CursorHider.keepOffSystemUI(p).cursor { p = inside }
        CursorHider.warp(to: p)
        controller.cursorMoved()
    }

    /// Whether a press of the laser button counts now (see `ButtonGate`).
    private var pressCounts: Bool {
        let counts = gate.pressCounts(at: CACurrentMediaTime(), locked: ScreenLockWatcher.isLocked)
        if !counts { DebugLog.write("button: press ignored (screen locked or just back)") }
        return counts
    }

    private func buttonPressed() {
        if pressCounts { controller.laserButtonPressed() }
    }

    // MARK: A click gives the mouse back

    /// Safety net: if the laser is ever left on with the key up (a lost half
    /// of ⌃L … ⌃A), the overlay holds the mouse and nothing can be clicked.
    /// A click on the overlay with the Mac's own mouse or trackpad hides the
    /// laser and lets go, so the next click works. The remote's own click
    /// (Annotate) is left to the button logic.
    private func watchClicksOnOverlay() {
        clickMonitor = NSEvent.addLocalMonitorForEvents(matching: [.leftMouseDown, .rightMouseDown]) { [weak self] e in
            MainActor.assumeIsolated { self?.clickedOnOverlay(e) }
            return e
        }
    }

    private func clickedOnOverlay(_ e: NSEvent) {
        guard controller.absorbsMouse, e.window is OverlayWindow else { return }
        if case let .modifier(_, device?) = binding, let from = InputDevice.of(e), from.isSameMaker(as: device) { return }
        DebugLog.write("mouse: clicked while the overlay held the mouse, laser off")
        resetButtonState()
    }

    // MARK: Modifier button (Norwii pointer key)
    //
    // The Norwii pointer key, held in its PowerPoint-laser mode, sends ⌃L when
    // the hold starts and ⌃A when it ends. Its annotate key sends ⌃P, a left
    // mouse press for as long as it's held, then ⌃A. Without Input Monitoring
    // only the Control part shows, so a Control tap turns the laser on 0.1 s
    // later unless the remote's own mouse press comes first (annotate, skipped
    // along with its closing ⌃A), and the next tap turns it off.

    private var pendingPress: DispatchWorkItem?
    private var annotating = false
    private var skipRelease = false
    private let annotateWindow: TimeInterval = 0.1

    private func modifierButton(down: Bool) {
        DebugLog.write("button: modifier \(down ? "down" : "up")")
        guard down != modifierButtonDown else { return }
        // Held back whole: its release then finds the key already up and does nothing.
        if down && !pressCounts { return }
        modifierButtonDown = down
        if down {
            if annotating {
                annotating = false
                skipRelease = true
            } else if controller.buttonHeld {
                controller.laserButtonPressed()   // turns it off right away
                // ⌃L … ⌃A came although the dongle should be reporting
                // Pointer: the remote missed being told (it was asleep when
                // the app started, or another app told it otherwise). Tell it
                // now the pair is over; told mid-hold, its ⌃A wouldn't come.
                if model.dongleInUse { dongle.remind(now: true) }
            } else {
                let work = DispatchWorkItem { [weak self] in
                    MainActor.assumeIsolated {
                        guard let self else { return }
                        self.pendingPress = nil
                        self.controller.laserButtonPressed()
                        // A tap already came back up: let the controller latch it.
                        if !self.modifierButtonDown { self.controller.laserButtonReleased() }
                    }
                }
                pendingPress = work
                DispatchQueue.main.asyncAfter(deadline: .now() + annotateWindow, execute: work)
            }
        } else if skipRelease {
            skipRelease = false
        } else if pendingPress == nil {
            controller.laserButtonReleased()
        }
    }

    /// Another modifier joined while a press was pending: it's another key's
    /// shortcut (⌘⇧…), not the Pointer key. Drop the press.
    private func remoteOtherModifier() {
        pendingPress?.cancel()
        pendingPress = nil
    }

    private func remoteMouseDown() {
        guard let pending = pendingPress else { return }
        pending.cancel()
        pendingPress = nil
        annotating = true
    }

    /// Watches `mask` both in other apps (global) and in this one (local).
    private func monitor(_ mask: NSEvent.EventTypeMask, _ handler: @escaping (NSEvent) -> Void) {
        if let g = NSEvent.addGlobalMonitorForEvents(matching: mask, handler: handler) {
            laserButtonMonitors.append(g)
        }
        if let l = NSEvent.addLocalMonitorForEvents(matching: mask, handler: { handler($0); return $0 }) {
            laserButtonMonitors.append(l)
        }
    }

    private func bindLaserButton() {
        unbindLaserButton()
        model.laserButtonError = nil
        // No button set: use the Norwii pointer key (⌃L … ⌃A from any Norwii remote).
        var binding = settings.laserButton ?? LaserButton.norwiiPointer
        if case let .modifier(_, device) = binding, !LaserButton.allowed(binding, from: device) {
            // A Norwii key other than Pointer, saved before the learn window
            // refused them: every press latched the laser on. Back to Pointer.
            settings.laserButton = nil
            binding = .norwiiPointer
        }
        self.binding = binding

        switch binding {
        case let .key(code, modifiers, _):
            laserButtonHotKey = HotKeyCenter.shared.register(
                keyCode: code, modifiers: modifiers,
                onPress: { [weak self] in self?.buttonPressed() },
                onRelease: { [weak self] in self?.controller.laserButtonReleased() }
            )
            if laserButtonHotKey == nil {
                model.laserButtonError = "ปุ่มนี้ถูกแอปอื่นจองไว้ ลองตั้งปุ่มใหม่"
            }

        case let .modifier(_, device):
            // Not a hotkey: the keys still reach other apps untouched.
            let codes = binding.modifierCodes
            monitor(.flagsChanged) { [weak self] e in
                guard let down = LaserButton.modifierIsDown(e) else { return }
                let key = Int(e.keyCode)
                MainActor.assumeIsolated {
                    guard let self else { return }
                    // Only the remote it was learned from, not the Mac keyboard's
                    // modifiers. Unknown senders are let through.
                    if let device, let from = InputDevice.of(e), !from.isSameMaker(as: device) { return }
                    if codes.contains(key) {
                        // On its own only: ⌘⇧… / ⌃⇧… come from the remote's other keys.
                        let alone = e.modifierFlags.intersection(LaserButton.allModifierFlags) == LaserButton.modifierKeys[key]?.flag
                        if down && !alone { return }
                        self.modifierButton(down: down)
                    } else if down {
                        self.remoteOtherModifier()
                    }
                }
            }
            if let device {
                monitor(.leftMouseDown) { [weak self] e in
                    MainActor.assumeIsolated {
                        guard let from = InputDevice.of(e), from.isSameMaker(as: device) else { return }
                        self?.remoteMouseDown()
                    }
                }
            }

        case let .mouse(button):
            monitor([.otherMouseDown, .otherMouseUp]) { [weak self] e in
                guard e.buttonNumber == button else { return }
                MainActor.assumeIsolated {
                    if e.type == .otherMouseDown { self?.buttonPressed() } else { self?.controller.laserButtonReleased() }
                }
            }
        }
    }

    @objc private func learnLaserButton(_ sender: Any?) {
        // In "off" and "always" the button would do nothing, so switch to the
        // button mode once one is learned.
        startLearning(switchToHold: settings.mode == .off || settings.mode == .always)
    }

    private func startLearning(switchToHold: Bool) {
        // Free the old key while learning, or the hotkey would swallow it.
        unbindLaserButton()
        capture.begin { [weak self] result in
            guard let self else { return }
            if let result {
                // Pointer through the dongle is the default button already.
                self.settings.laserButton = result == .norwiiPointer ? nil : result
                if switchToHold { self.settings.mode = .hold }
            }
            self.bindLaserButton()
            self.refresh()
        }
    }

    @objc private func clearLaserButton(_ sender: Any?) {
        settings.laserButton = nil
        bindLaserButton()
        refresh()
    }

    // MARK: - Launch at login

    @objc private func toggleLaunchAtLogin(_ sender: Any?) {
        do {
            if model.launchesAtLogin {
                try SMAppService.mainApp.unregister()
            } else {
                try SMAppService.mainApp.register()
            }
        } catch {
            let alert = NSAlert()
            alert.messageText = "ตั้งค่าเปิดอัตโนมัติไม่สำเร็จ"
            alert.informativeText = error.localizedDescription
            NSApp.activate()
            alert.runModal()
        }
        if SMAppService.mainApp.status == .requiresApproval {
            SMAppService.openSystemSettingsLoginItems()
        }
        refresh()
    }

    // MARK: - Menu

    /// Something the menu or the settings window shows may have changed.
    private func refresh() {
        updateDongle()
        statusItem.menu = buildMenu()
        model.changed()
    }

    private func buildMenu() -> NSMenu {
        let menu = NSMenu()

        menu.addItem(label("Steady Laser"))
        menu.addItem(.separator())

        menu.addItem(label("โหมดเลเซอร์"))
        for m in LaserMode.allCases {
            let item = choice(m.title, m.rawValue, selected: m == settings.mode, #selector(setMode(_:)))
            menu.addItem(item)
        }
        menu.addItem(.separator())

        menu.addItem(label("ปุ่มเลเซอร์บนรีโมต: " + (settings.laserButton?.title ?? "ปุ่ม pointer ของรีโมต Norwii")))
        if let error = model.laserButtonError { menu.addItem(label("⚠︎ " + error)) }
        menu.addItem(action(settings.laserButton == nil ? "ตั้งปุ่มเลเซอร์…" : "เปลี่ยนปุ่มเลเซอร์…", #selector(learnLaserButton(_:))))
        if settings.laserButton != nil {
            menu.addItem(action("กลับไปใช้ปุ่ม Pointer ของ Norwii", #selector(clearLaserButton(_:))))
        }
        if model.dongleConnected {
            let use = action("รับปุ่ม Pointer ผ่าน dongle ของ Norwii", #selector(toggleUseDongle(_:)))
            use.state = settings.useDongle ? .on : .off
            menu.addItem(use)
        }
        menu.addItem(.separator())

        // With the dongle, Pointer's double click is reported to the app;
        // without, the remote keeps it to switch its own mode (PowerPoint
        // laser / its physical laser).
        let switchHints = model.dongleInUse
            ? [label("วน: ดับเบิลคลิก Pointer (เลเซอร์ → สปอตไลต์ → เลเซอร์จริง)")]
            : [label("สลับ: กด Pointer 2 ครั้ง เว้นราวครึ่งวินาที"),
               label("ดับเบิลคลิกเร็วๆ: สลับเลเซอร์จริงของรีโมต กับเลเซอร์ของแอป")]
        menu.addItem(submenu("รูปแบบ", model.pointerChoices.map {
            choice($0.title, $0.rawValue, selected: $0 == model.pointer, #selector(setPointer(_:)))
        } + [.separator()] + switchHints))
        // Only the settings for what the pointer shows now. The menu is
        // rebuilt on every change, so switching Laser / Spotlight swaps them.
        switch model.pointer {
        case .physical:
            break
        case .laser:
            menu.addItem(submenu("รูปแบบเลเซอร์", LaserStyle.allCases.map {
                choice($0.title, $0.rawValue, selected: $0 == settings.style, #selector(setStyle(_:)))
            }))
            menu.addItem(submenu("สี", LaserColor.allCases.map {
                let item = choice($0.title, $0.rawValue, selected: $0 == settings.color, #selector(setColor(_:)))
                item.image = swatch($0.color)
                return item
            }))
            menu.addItem(submenu("ขนาดเลเซอร์", LaserSize.allCases.map {
                choice($0.title, $0.rawValue, selected: $0 == settings.size, #selector(setSize(_:)))
            }))
        case .spotlight:
            menu.addItem(submenu("ขนาดสปอตไลต์", SpotlightSize.allCases.map {
                choice($0.title, $0.rawValue, selected: $0 == settings.spotlightSize, #selector(setSpotlightSize(_:)))
            }))
            menu.addItem(submenu("ความทึบสปอตไลต์", SpotlightShade.allCases.map {
                choice($0.title, $0.rawValue, selected: $0 == settings.spotlightShade, #selector(setSpotlightShade(_:)))
            }))
        }
        menu.addItem(submenu("ความนิ่ง", Stability.allCases.map {
            choice($0.title, $0.rawValue, selected: $0 == settings.stability, #selector(setStability(_:)))
        }))

        let hide = action("ซ่อนเคอร์เซอร์ตอนเลเซอร์แสดง", #selector(toggleHideCursor(_:)))
        hide.state = settings.hideCursor ? .on : .off
        menu.addItem(hide)

        let detach = action("ตอนกดปุ่มเลเซอร์ เมาส์ไม่ไปชี้หรือ hover อะไร", #selector(toggleDetachCursor(_:)))
        detach.state = settings.detachCursor ? .on : .off
        menu.addItem(detach)

        let login = action("เปิดอัตโนมัติตอนเข้าเครื่อง", #selector(toggleLaunchAtLogin(_:)))
        login.state = model.launchesAtLogin ? .on : .off
        menu.addItem(login)

        menu.addItem(.separator())
        let open = action("ตั้งค่า…", #selector(openSettings(_:)))
        open.keyEquivalent = ","
        menu.addItem(open)
        menu.addItem(label("เปิด/ปิดเลเซอร์: ⌃⌥L"))
        let quit = action("ออก", #selector(quit(_:)))
        quit.keyEquivalent = "q"
        menu.addItem(quit)
        return menu
    }

    private func label(_ title: String) -> NSMenuItem {
        let item = NSMenuItem(title: title, action: nil, keyEquivalent: "")
        item.isEnabled = false
        return item
    }

    private func action(_ title: String, _ selector: Selector) -> NSMenuItem {
        let item = NSMenuItem(title: title, action: selector, keyEquivalent: "")
        item.target = self
        return item
    }

    private func choice(_ title: String, _ value: String, selected: Bool, _ selector: Selector) -> NSMenuItem {
        let item = action(title, selector)
        item.representedObject = value
        item.state = selected ? .on : .off
        return item
    }

    private func submenu(_ title: String, _ items: [NSMenuItem]) -> NSMenuItem {
        let parent = NSMenuItem(title: title, action: nil, keyEquivalent: "")
        let sub = NSMenu(title: title)
        items.forEach { sub.addItem($0) }
        parent.submenu = sub
        return parent
    }

    private func swatch(_ color: NSColor) -> NSImage {
        NSImage(size: NSSize(width: 12, height: 12), flipped: false) { rect in
            color.setFill()
            NSBezierPath(ovalIn: rect.insetBy(dx: 1, dy: 1)).fill()
            return true
        }
    }

    private func raw(_ sender: NSMenuItem) -> String { sender.representedObject as? String ?? "" }

    @objc private func setMode(_ sender: NSMenuItem) {
        guard let v = LaserMode(rawValue: raw(sender)) else { return }
        settings.mode = v
    }
    @objc private func setPointer(_ sender: NSMenuItem) { if let v = PointerChoice(rawValue: raw(sender)) { settings.setPointer(v) } }
    @objc private func setStyle(_ sender: NSMenuItem) { if let v = LaserStyle(rawValue: raw(sender)) { settings.style = v } }
    @objc private func setColor(_ sender: NSMenuItem) { if let v = LaserColor(rawValue: raw(sender)) { settings.color = v } }
    @objc private func setSize(_ sender: NSMenuItem) { if let v = LaserSize(rawValue: raw(sender)) { settings.size = v } }
    @objc private func setSpotlightSize(_ sender: NSMenuItem) { if let v = SpotlightSize(rawValue: raw(sender)) { settings.spotlightSize = v } }
    @objc private func setSpotlightShade(_ sender: NSMenuItem) { if let v = SpotlightShade(rawValue: raw(sender)) { settings.spotlightShade = v } }
    @objc private func setStability(_ sender: NSMenuItem) { if let v = Stability(rawValue: raw(sender)) { settings.stability = v } }
    @objc private func toggleHideCursor(_ sender: NSMenuItem) { settings.hideCursor.toggle() }
    @objc private func toggleDetachCursor(_ sender: NSMenuItem) { settings.detachCursor.toggle() }
    @objc private func toggleUseDongle(_ sender: NSMenuItem) { settings.useDongle.toggle() }
    @objc private func quit(_ sender: NSMenuItem) { NSApp.terminate(nil) }
}
