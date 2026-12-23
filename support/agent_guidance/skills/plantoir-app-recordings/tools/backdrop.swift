// backdrop: a plain dark window covering one monitor, so nothing shows
// behind the app being recorded. Stop it by its process id.
// Usage: backdrop "Monitor name"   (as NSScreen.localizedName gives it)
import AppKit

guard CommandLine.arguments.count == 2 else {
    print("Usage: backdrop \"Monitor name\"")
    exit(1)
}
let monitorName: String = CommandLine.arguments[1]

let app: NSApplication = NSApplication.shared
app.setActivationPolicy(.accessory)

var chosenScreen: NSScreen? = nil
for screen in NSScreen.screens {
    if screen.localizedName == monitorName {
        chosenScreen = screen
        break
    }
}
guard let screen = chosenScreen else {
    print("No monitor is named \(monitorName). The monitors are:")
    for screen in NSScreen.screens {
        print("  \(screen.localizedName) \(screen.frame)")
    }
    exit(1)
}

let window: NSWindow = NSWindow(
    contentRect: screen.frame, styleMask: [.borderless], backing: .buffered, defer: false)
window.backgroundColor = NSColor(calibratedWhite: 0.11, alpha: 1)
window.level = .normal
window.ignoresMouseEvents = true
window.canHide = false
window.collectionBehavior = [.canJoinAllSpaces, .stationary]
window.orderFrontRegardless()
app.run()
