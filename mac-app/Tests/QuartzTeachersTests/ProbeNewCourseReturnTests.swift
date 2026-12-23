import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// PROBE only (#1131), never merged.
@MainActor
final class ProbeNewCourseReturnTests: XCTestCase {

    func spin(_ limit: Double, until isTrue: () -> Bool) -> Bool {
        let end: Date = Date().addingTimeInterval(limit)
        while Date() < end {
            if isTrue() { return true }
            RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.02))
        }
        return isTrue()
    }

    func fields(in view: NSView?) -> [NSTextField] {
        var found: [NSTextField] = []
        for child in view?.subviews ?? [] {
            if let field = child as? NSTextField, field.isEditable { found.append(field) }
            found += fields(in: child)
        }
        return found
    }

    func hasReturn(_ window: NSWindow) -> Bool {
        return window.defaultButtonCell != nil
    }

    func holder(_ window: NSWindow) -> String {
        guard let editor = window.firstResponder as? NSTextView else { return "\(String(describing: window.firstResponder.map { (r: NSResponder) in Swift.type(of: r) }))" }
        return "editor of “\((editor.delegate as? NSTextField)?.stringValue ?? "?")”"
    }

    func state(_ window: NSWindow) -> String {
        let popup: Bool = AccessibilityInspector.frame(forIdentifier: "courseCodeNoMatches") != nil || AccessibilityInspector.frame(forIdentifier: "courseCodeSuggestionsList") != nil
        var values: [String] = []
        for field in fields(in: window.contentView) { values.append(field.stringValue) }
        return "popup=\(popup) createEnabled=\(AccessibilityInspector.isEnabled(identifier: "createCourseButton")) default=\(hasReturn(window)) keyboard=\(holder(window)) active=\(NSApp.isActive) key=\(window.isKeyWindow) values=\(values)"
    }

    /// Return is asked of the window but the course is not made: the folder has no setup script.
    func oneRound(settleFirst: Bool, spinBetween: Bool) -> String? {
        let root: URL = FileManager.default.temporaryDirectory.appendingPathComponent("probe-1131-" + UUID().uuidString)
        try? FileManager.default.createDirectory(at: root.appendingPathComponent("courses"), withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: root) }
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.workspaceURL = root
        let size: NSSize = NSSize(width: 800, height: 1600)
        let window: NSWindow = NSWindow(contentRect: NSRect(origin: .zero, size: size), styleMask: [.titled, .resizable], backing: .buffered, defer: false)
        window.isReleasedWhenClosed = false
        window.contentView = NSHostingView(rootView: NewCourseWizardView().environment(workspace))
        window.setFrameOrigin(TableHost.offScreenOrigin(for: size))
        window.orderFrontRegardless()
        defer { window.orderOut(nil); window.contentView = nil; window.close() }
        if !spin(10, until: { fields(in: window.contentView).count > 1 }) { return "never drawn" }
        let atOnce: String = holder(window)
        if settleFirst {
            if !spin(5, until: { (window.firstResponder as? NSTextView)?.isFieldEditor == true }) {
                return "the window never gave the code field the keyboard; " + state(window)
            }
        } else {
            window.makeFirstResponder(fields(in: window.contentView)[0])
        }
        guard let code = window.firstResponder as? NSTextView else { return "no editor" }
        code.insertText("ROBOT", replacementRange: code.selectedRange())
        var name: NSTextField? = nil
        if !spin(10, until: {
            for field in fields(in: window.contentView) where field.placeholderString == "ROBOT" { name = field }
            return name != nil
        }) { return "no name box; " + state(window) }
        if spinBetween { _ = spin(0.3, until: { false }) }
        window.makeFirstResponder(name)
        guard let editor = window.firstResponder as? NSTextView else { return "no name editor" }
        editor.insertText("Robotics", replacementRange: editor.selectedRange())
        let event: NSEvent = NSEvent.keyEvent(with: .keyDown, location: .zero, modifierFlags: [], timestamp: 0, windowNumber: window.windowNumber, context: nil, characters: "\r", charactersIgnoringModifiers: "\r", isARepeat: false, keyCode: 36)!
        if spin(2, until: { window.performKeyEquivalent(with: event) }) { return nil }
        let stuck: String = state(window)
        window.makeFirstResponder(fields(in: window.contentView)[0])
        _ = spin(0.3, until: { false })
        window.makeFirstResponder(name)
        let mended: Bool = spin(2, until: { window.performKeyEquivalent(with: event) })
        return "at once: \(atOnce); STUCK \(stuck); after going back to the code and out again Return works=\(mended)"
    }

    func rounds(_ name: String, _ count: Int, settleFirst: Bool, spinBetween: Bool) {
        var bad: Int = 0
        for round in 1...count {
            if let what = oneRound(settleFirst: settleFirst, spinBetween: spinBetween) {
                bad += 1
                if bad < 6 { print("UNDO-FROM PROBE \(name) round \(round): \(what)") }
            }
        }
        print("UNDO-FROM PROBE \(name): \(bad) of \(count) stuck")
    }

    func underLoad(_ work: () -> Void) {
        var burners: [Process] = []
        for _ in 0..<(ProcessInfo.processInfo.activeProcessorCount * 2) {
            let burner: Process = Process()
            burner.executableURL = URL(fileURLWithPath: "/usr/bin/yes")
            burner.standardOutput = FileHandle.nullDevice
            try? burner.run()
            burners.append(burner)
        }
        defer { for burner in burners { burner.terminate() } }
        work()
    }

    func test1AsTheTest() { rounds("as the test", 60, settleFirst: false, spinBetween: false) }
    func test2AsATeacher() { rounds("as a teacher", 60, settleFirst: true, spinBetween: false) }
    func test3AsTheTestUnderLoad() { underLoad { rounds("as the test, loaded", 60, settleFirst: false, spinBetween: false) } }
    func test4AsATeacherUnderLoad() { underLoad { rounds("as a teacher, loaded", 60, settleFirst: true, spinBetween: false) } }
    func test5AtOnceThenSpin() { rounds("at once, then a pause", 40, settleFirst: false, spinBetween: true) }
}
