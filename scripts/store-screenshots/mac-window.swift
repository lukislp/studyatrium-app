// Window facts for the Mac store screenshots (README "App Store screenshots"), compiled by capture-mac.sh.
//
//   mac-window display
//       prints "backing=<1|2> width=<points> height=<points>" of the main display.
//   mac-window window <pid> [timeout seconds]
//       waits until the process has an ordinary window that is on screen and has kept its frame for one second,
//       then prints "<window id> <x> <y> <width> <height>" (Mac points, title bar included). Exits 1 on timeout.
//       The window id goes to `screencapture -l`.
import AppKit
import CoreGraphics
import Foundation

let arguments = Array(CommandLine.arguments.dropFirst())

func fail(_ text: String) -> Never {
    FileHandle.standardError.write((text + "\n").data(using: .utf8)!)
    exit(2)
}

func frontWindow(of pid: Int32) -> (id: Int, frame: CGRect)? {
    let list = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] ?? []
    for info in list {
        guard (info[kCGWindowOwnerPID as String] as? Int32) == pid,
              (info[kCGWindowLayer as String] as? Int) == 0,
              let number = info[kCGWindowNumber as String] as? Int,
              let bounds = info[kCGWindowBounds as String] as? [String: CGFloat],
              let x = bounds["X"], let y = bounds["Y"], let w = bounds["Width"], let h = bounds["Height"],
              w >= 300, h >= 200 else { continue }
        return (number, CGRect(x: x, y: y, width: w, height: h))
    }
    return nil
}

switch arguments.first {
case "display":
    guard let screen = NSScreen.main else { fail("no main display") }
    print("backing=\(Int(screen.backingScaleFactor)) width=\(Int(screen.frame.width)) height=\(Int(screen.frame.height))")
case "window":
    guard arguments.count >= 2, let pid = Int32(arguments[1]) else { fail("usage: mac-window window <pid> [timeout]") }
    let timeout = arguments.count >= 3 ? (Double(arguments[2]) ?? 60) : 60
    let deadline = Date().addingTimeInterval(timeout)
    var last: (id: Int, frame: CGRect)?
    var stableSince = Date()
    while Date() < deadline {
        if let now = frontWindow(of: pid) {
            if let before = last, before.id == now.id, before.frame == now.frame {
                if Date().timeIntervalSince(stableSince) >= 1 {
                    print("\(now.id) \(Int(now.frame.minX)) \(Int(now.frame.minY)) \(Int(now.frame.width)) \(Int(now.frame.height))")
                    exit(0)
                }
            } else {
                last = now
                stableSince = Date()
            }
        } else {
            last = nil
        }
        Thread.sleep(forTimeInterval: 0.25)
    }
    fail("no window of process \(pid) within \(Int(timeout)) s")
default:
    fail("usage: mac-window display | window <pid> [timeout]")
}
