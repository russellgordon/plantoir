import AppKit
import ApplicationServices
import Synchronization
import XCTest
@testable import QuartzTeachers

/// How many times the system was told that one element's value changed.
/// The observer's callback adds to it, and the test reads it.
nonisolated final class ToldCount: Sendable {

    // MARK: - Stored properties

    let times: Mutex<Int> = Mutex(0)

    // MARK: - Functions

    func addOne() {
        times.withLock { (count: inout Int) in
            count += 1
        }
    }

    func current() -> Int {
        return times.withLock { (count: inout Int) in
            return count
        }
    }
}

/// Makes the observer. It stands outside any actor because the system calls
/// its callback as a plain C function. The callback never reads the element:
/// asking an AppKit checkbox anything while its press is still running hung
/// the program (measured 2027-01-01), so a test reads the value afterwards.
nonisolated func makeValueObserver() -> AXObserver? {
    var made: AXObserver?
    let result: AXError = AXObserverCreate(ProcessInfo.processInfo.processIdentifier, { _, _, _, context in
        guard let context else {
            return
        }
        Unmanaged<ToldCount>.fromOpaque(context).takeUnretainedValue().addOne()
    }, &made)
    if result != .success {
        return nil
    }
    return made
}

/// Whether the system WAS TOLD that a control's value changed (#1217): an
/// `AXObserver` on the test's own process listening for `AXValueChanged`
/// from one element, which is what a screen reader listens for. Reading the
/// value alone proves only the state; an app can change that and tell nobody.
///
/// Being told is not the same as speaking: what VoiceOver then says is not
/// shown here.
@MainActor
final class ToldWatcher {

    // MARK: - Types

    /// The system would not watch an element.
    struct Refused: Error, CustomStringConvertible {

        // MARK: - Stored properties

        let description: String
    }

    // MARK: - Stored properties

    let element: AXUIElement
    let observer: AXObserver
    let count: ToldCount = ToldCount()

    // MARK: - Computed properties

    /// The element's value as the accessibility tree gives it now: "0", "1"
    /// or "2" (mixed) for a checkbox, the words for a text.
    var value: String {
        return AccessibilityTree.text(of: element, attribute: kAXValueAttribute)
    }

    // MARK: - Initializer

    /// Starts listening to `element`. Throws when the system refuses, so a
    /// refusal is never read as "the app told nobody".
    init(_ element: AXUIElement) throws {
        self.element = element
        observer = try XCTUnwrap(makeValueObserver(), "the system made no observer")
        let added: AXError = AXObserverAddNotification(
            observer, element, kAXValueChangedNotification as CFString, Unmanaged.passUnretained(count).toOpaque()
        )
        if added != .success {
            throw Refused(description: "the system refused to watch the element: \(added.rawValue)")
        }
        CFRunLoopAddSource(CFRunLoopGetMain(), AXObserverGetRunLoopSource(observer), .commonModes)
    }

    // MARK: - Functions

    /// Does `change`, then runs the main run loop until the system has been
    /// told, and says whether it was. It gives up after five seconds; that
    /// limit is only reached by a change nobody was told of.
    ///
    /// What was told of an EARLIER change is let through first, so it cannot
    /// be taken for this one.
    func isTold(by change: () -> Void) -> Bool {
        var before: Int = -1
        while before != count.current() {
            before = count.current()
            RunLoop.main.run(until: Date().addingTimeInterval(0.2))
        }
        change()
        let giveUp: Date = Date().addingTimeInterval(5)
        while count.current() == before && Date() < giveUp {
            _ = RunLoop.main.run(mode: .default, before: Date().addingTimeInterval(0.05))
        }
        return count.current() > before
    }

    func stop() {
        CFRunLoopRemoveSource(CFRunLoopGetMain(), AXObserverGetRunLoopSource(observer), .commonModes)
        _ = AXObserverRemoveNotification(observer, element, kAXValueChangedNotification as CFString)
    }

    /// The one element identified as `identifier` in the window.
    static func element(identifiedAs identifier: String, in window: NSWindow) throws -> AXUIElement {
        var matching: [AXUIElement] = []
        let application: AXUIElement = AXUIElementCreateApplication(ProcessInfo.processInfo.processIdentifier)
        for node in AccessibilityTree.elementList(of: application, attribute: kAXWindowsAttribute) {
            if AccessibilityTree.text(of: node, attribute: kAXTitleAttribute) == window.title {
                AccessibilityTree.collectElements(identifiedAs: identifier, under: node, into: &matching, depth: 0)
            }
        }
        XCTAssertEqual(matching.count, 1, "\(matching.count) elements are identified as \(identifier)")
        return try XCTUnwrap(matching.first, "nothing is identified as \(identifier)")
    }

    /// The printed words in the same table row as `element`, left to right,
    /// each as the element that holds them.
    static func texts(inTheRowOf element: AXUIElement) throws -> [AXUIElement] {
        guard let row = try row(of: element) else {
            return []
        }
        var found: [AXUIElement] = []
        collectTexts(under: row, into: &found)
        return found
    }

    /// What the row holds, in the order it is given: a text's words, and a
    /// checkbox's role.
    static func contents(ofTheRowOf element: AXUIElement) throws -> [String] {
        guard let row = try row(of: element) else {
            return []
        }
        var found: [String] = []
        collectContents(under: row, into: &found)
        return found
    }

    static func collectContents(under node: AXUIElement, into found: inout [String]) {
        let role: String = AccessibilityTree.text(of: node, attribute: kAXRoleAttribute)
        if role == kAXStaticTextRole {
            found.append(AccessibilityTree.text(of: node, attribute: kAXValueAttribute))
        } else if role == kAXCheckBoxRole {
            found.append(role)
        }
        for child in AccessibilityTree.elementList(of: node, attribute: kAXChildrenAttribute) {
            collectContents(under: child, into: &found)
        }
    }

    /// The table row `element` is in.
    static func row(of element: AXUIElement) throws -> AXUIElement? {
        var node: AXUIElement = element
        while AccessibilityTree.text(of: node, attribute: kAXRoleAttribute) != kAXRowRole {
            var parent: CFTypeRef?
            let result: AXError = AXUIElementCopyAttributeValue(node, kAXParentAttribute as CFString, &parent)
            guard result == .success, let parent, CFGetTypeID(parent) == AXUIElementGetTypeID() else {
                XCTFail("the element is in no table row")
                return nil
            }
            node = parent as! AXUIElement
        }
        return node
    }

    static func collectTexts(under node: AXUIElement, into found: inout [AXUIElement]) {
        if AccessibilityTree.text(of: node, attribute: kAXRoleAttribute) == kAXStaticTextRole {
            found.append(node)
        }
        for child in AccessibilityTree.elementList(of: node, attribute: kAXChildrenAttribute) {
            collectTexts(under: child, into: &found)
        }
    }

    /// The words of those texts.
    static func words(of texts: [AXUIElement]) -> [String] {
        var words: [String] = []
        for text in texts {
            words.append(AccessibilityTree.text(of: text, attribute: kAXValueAttribute))
        }
        return words
    }
}
