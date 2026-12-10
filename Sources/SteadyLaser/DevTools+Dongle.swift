import AppKit

extension DevTools {
    /// `--dongle [seconds] [--physical-laser]`: tells a plugged-in Norwii
    /// dongle an app is there, prints what it reports (hold Pointer, turn the
    /// remote, double click), then tells it the app is gone. With
    /// `--physical-laser` the remote is told to fire its own laser instead,
    /// so a hold should light it and report nothing. Quit Steady Laser first:
    /// both would tell the dongle, and the first to quit would take it from
    /// the other.
    static func dongleMonitor(seconds: TimeInterval, mode: DongleMode = .pointer) {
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
        dongle.mode = mode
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

        say("told the remote: \(mode), listening for \(Int(seconds)) s (Ctrl-C to stop)")
        RunLoop.main.run(until: Date(timeIntervalSinceNow: seconds))
        dongle.stop()
        say("told the dongle the app is gone")
    }
}
