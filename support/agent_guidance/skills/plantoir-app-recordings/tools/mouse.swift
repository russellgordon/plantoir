// mouse: moves the real pointer smoothly to a point and clicks there.
// Usage: mouse x y   (measured from the top left of the main display, as
// System Events reports positions)
import CoreGraphics
import Foundation

func postMouse(_ type: CGEventType, at point: CGPoint) {
    let event: CGEvent? = CGEvent(
        mouseEventSource: nil, mouseType: type, mouseCursorPosition: point, mouseButton: .left)
    event?.post(tap: .cghidEventTap)
}

guard CommandLine.arguments.count == 3,
      let targetX = Double(CommandLine.arguments[1]),
      let targetY = Double(CommandLine.arguments[2]) else {
    print("Usage: mouse x y")
    exit(1)
}
let target: CGPoint = CGPoint(x: targetX, y: targetY)

// Where the pointer is now.
let start: CGPoint = CGEvent(source: nil)?.location ?? target

// Glide there over about a third of a second, so viewers can follow it.
let steps: Int = 20
for step in 1...steps {
    let fraction: Double = Double(step) / Double(steps)
    let eased: Double = fraction * fraction * (3 - 2 * fraction)
    let point: CGPoint = CGPoint(
        x: start.x + (target.x - start.x) * eased,
        y: start.y + (target.y - start.y) * eased)
    postMouse(.mouseMoved, at: point)
    usleep(16_000)
}

// A short pause before the click, and a press long enough to see.
usleep(120_000)
postMouse(.leftMouseDown, at: target)
usleep(90_000)
postMouse(.leftMouseUp, at: target)
