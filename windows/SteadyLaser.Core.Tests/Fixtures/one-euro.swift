// Writes one-euro.csv: the Mac app's own filter run over a made-up hand, for
// OneEuroFilterTests to compare the C# one with. From the repo's root:
//
//   cp windows/SteadyLaser.Core.Tests/Fixtures/one-euro.swift /tmp/main.swift
//   swiftc -o /tmp/one-euro /tmp/main.swift Sources/SteadyLaser/OneEuroFilter.swift
//   /tmp/one-euro > windows/SteadyLaser.Core.Tests/Fixtures/one-euro.csv
import CoreGraphics
import Foundation

var seed: UInt64 = 0x5EED
func random(_ range: ClosedRange<Double>) -> Double {
    seed = seed &* 6364136223846793005 &+ 1442695040888963407
    return range.lowerBound + (range.upperBound - range.lowerBound) * Double(seed >> 33) / Double(1 << 31)
}

print("stability,time,x,y,filteredX,filteredY")
// The Stability settings' minCutoff and beta.
for (name, minCutoff, beta) in [("low", 4.0, 0.010), ("medium", 1.8, 0.006), ("high", 0.8, 0.004)] {
    var f = OneEuroFilter2D(minCutoff: minCutoff, beta: beta)
    var t = 10.0, x = 500.0, y = 400.0
    for i in 0..<400 {
        // Still, a fast sweep, slow drift, then still again; now and then a
        // stalled frame, or two frames at once.
        switch i {
        case 100..<160: x += 12.5; y -= 4
        case 160..<300: x -= 0.7; y += 1.1
        default: break
        }
        t += i % 97 == 96 ? 0.4 : i % 53 == 52 ? 0 : random(0.004...0.018)
        let p = CGPoint(x: (x + random(-3...3)).rounded(), y: (y + random(-3...3)).rounded())
        let o = f.filter(p, time: t)
        print("\(name),\(t),\(p.x),\(p.y),\(o.x),\(o.y)")
        if i == 350 { f.reset() }
    }
}
