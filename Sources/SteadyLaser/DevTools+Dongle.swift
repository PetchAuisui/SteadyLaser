import AppKit

extension DevTools {
    /// `--dongle [seconds]`: tells a plugged-in Norwii dongle an app is there,
    /// prints what it reports (hold Pointer, turn the remote, double click),
    /// then tells it the app is gone. Quit Steady Laser first: both would
    /// tell the dongle, and the first to quit would take it from the other.
    static func dongleMonitor(seconds: TimeInterval) {
        setvbuf(stdout, nil, _IOLBF, 0)
        let dongle = NorwiiDongle()
        let start = CACurrentMediaTime()
        func say(_ s: String) { print(String(format: "%7.3f  ", CACurrentMediaTime() - start) + s) }

        var reports = 0, x = 0, y = 0, path = 0.0
        dongle.onEvent = { event in
            switch event {
            case let .motion(dx, dy):
                reports += 1
                x += dx
                y += dy
                path += hypot(Double(dx), Double(dy))
            case .pointerUp where reports > 0:
                say(String(format: "motion: %d reports, %.0f counts in all, ended %+d, %+d from the start", reports, path, x, y))
                reports = 0; x = 0; y = 0; path = 0
                say("\(event)")
            default:
                say("\(event)")
            }
        }
        dongle.onConnectionChange = {
            say(dongle.isConnected ? "dongle: \(dongle.productName)" : "dongle: unplugged")
        }
        dongle.wantsApp = true
        dongle.start()
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) {
            MainActor.assumeIsolated {
                if !dongle.isConnected { say("no Norwii dongle yet: plug it in") }
            }
        }

        for sig in [SIGINT, SIGTERM] {
            signal(sig, SIG_IGN)
            let source = DispatchSource.makeSignalSource(signal: sig, queue: .main)
            source.setEventHandler {
                MainActor.assumeIsolated {
                    dongle.stop()
                    say("told the dongle the app is gone")
                    exit(0)
                }
            }
            source.resume()
            _ = Unmanaged.passRetained(source)   // lives until exit
        }

        say("listening for \(Int(seconds)) s (Ctrl-C to stop)")
        RunLoop.main.run(until: Date(timeIntervalSinceNow: seconds))
        dongle.stop()
        say("told the dongle the app is gone")
    }
}
