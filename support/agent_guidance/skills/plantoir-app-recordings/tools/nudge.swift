// nudge: moves the pointer to a point, then 1 point back and forth every
// tenth of a second, without clicking. It keeps the screen changing, so the
// recording keeps its last frame.
// Usage: nudge x y seconds
import CoreGraphics
import Foundation

guard CommandLine.arguments.count == 4,
      let x = Double(CommandLine.arguments[1]),
      let y = Double(CommandLine.arguments[2]),
      let seconds = Double(CommandLine.arguments[3]) else {
    print("Usage: nudge x y seconds")
    exit(1)
}

let moves: Int = Int(seconds * 10)
var move: Int = 0
while move < moves {
    let point: CGPoint = CGPoint(x: x + Double(move % 2), y: y)
    let event: CGEvent? = CGEvent(
        mouseEventSource: nil, mouseType: .mouseMoved, mouseCursorPosition: point, mouseButton: .left)
    event?.post(tap: .cghidEventTap)
    usleep(100_000)
    move += 1
}
