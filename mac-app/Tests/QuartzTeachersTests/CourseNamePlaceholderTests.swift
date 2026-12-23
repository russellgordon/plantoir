import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// The placeholder of an empty Course name box in Course Settings: the name
/// the course's code gives, else the code (Russell, 2026-12-23;
/// `contracts/course-management.json` → `defaultCourseName.whenEmptied`,
/// `placeholder`). Each test draws the real form in a window that is never
/// put on screen and reads the placeholder from the field itself.
@MainActor
final class CourseNamePlaceholderTests: XCTestCase {

    // MARK: - Stored properties

    private var rootURL: URL!

    /// The trail a write goes to, kept out of the real one.
    private var previousStore: ProblemReportStore?

    // MARK: - Functions

    override func setUp() async throws {
        rootURL = FileManager.default.temporaryDirectory
            .appendingPathComponent("course-name-placeholder-\(UUID().uuidString)", isDirectory: true)
        previousStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: rootURL.appendingPathComponent("trail", isDirectory: true))
    }

    override func tearDown() async throws {
        if let previousStore {
            ActivityTrail.store = previousStore
        }
        try? FileManager.default.removeItem(at: rootURL)
    }

    /// Runs the main run loop until `condition` holds or `timeout` passes.
    private func runUntil(timeout: TimeInterval, _ condition: () -> Bool) -> Bool {
        let end: Date = Date(timeIntervalSinceNow: timeout)
        while Date() < end {
            if condition() {
                return true
            }
            RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.02))
        }
        return condition()
    }

    private func editableField(under view: NSView, showing text: String) -> NSTextField? {
        if let field = view as? NSTextField, field.isEditable, field.stringValue == text {
            return field
        }
        for child in view.subviews {
            if let found = editableField(under: child, showing: text) {
                return found
            }
        }
        return nil
    }

    private func placeholder(of field: NSTextField) -> String? {
        if let attributed = field.placeholderAttributedString {
            return attributed.string
        }
        return field.placeholderString
    }

    /// Draws Course Settings for a course named "Mine", and gives back its
    /// window and its Course name field.
    private func openSettings(for course: Course) throws -> (NSWindow, NSTextField) {
        course.configuration.courseName = "Mine"
        let window: NSWindow = NSWindow(
            contentRect: NSRect(x: -6000, y: -6000, width: 700, height: 800),
            styleMask: [.titled, .resizable],
            backing: .buffered,
            defer: false
        )
        window.isReleasedWhenClosed = false
        let host: NSView = NSHostingView(
            rootView: CourseDetailContent(course: course, session: CourseSettingsSession(), showsPlanning: false) {
                Color.white
            }
        )
        window.contentView = host
        host.layoutSubtreeIfNeeded()
        var found: NSTextField? = nil
        _ = runUntil(timeout: 5) {
            found = editableField(under: host, showing: "Mine")
            return found != nil
        }
        return (window, try XCTUnwrap(found, "Settings never drew the Course name field"))
    }

    // MARK: - Tests

    func testAnEmptyNamesPlaceholderIsWhatTheContractSays() throws {
        let contract: [String: Any] = try FutureDatedClassesTests.contract("course-management.json")
        let section: [String: Any] = try XCTUnwrap(contract["defaultCourseName"] as? [String: Any])
        let rule: [String: Any] = try XCTUnwrap(section["whenEmptied"] as? [String: Any])
        XCTAssertNotNil(rule["placeholder"] as? String)
        let cases: [[String: Any]] = try XCTUnwrap(rule["cases"] as? [[String: Any]])
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: rootURL)
        let (window, field) = try openSettings(for: course)
        defer {
            window.close()
        }
        var checked: Int = 0
        for testCase in cases {
            let typed: String = try XCTUnwrap(testCase["typed"] as? String)
            if !typed.isEmpty {
                continue
            }
            let code: String = try XCTUnwrap(testCase["code"] as? String)
            let expected: String = try XCTUnwrap(testCase["expect"] as? String)
            course.configuration.setCourseCode(code)
            course.configuration.courseName = ""
            XCTAssertTrue(
                runUntil(timeout: 5) { field.stringValue.isEmpty && placeholder(of: field) == expected },
                "\(code): the empty field shows “\(placeholder(of: field) ?? "nothing")”, not “\(expected)”"
            )
            XCTAssertNotNil(field.window, "\(code): the field read is the one in the window")
            checked += 1
        }
        XCTAssertGreaterThanOrEqual(checked, 3, "a known code, another list's code and an unknown one")
    }

    /// The code changes while the name is empty: the placeholder follows.
    func testThePlaceholderFollowsTheCode() throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: rootURL)
        let (window, field) = try openSettings(for: course)
        defer {
            window.close()
        }
        course.configuration.courseName = ""
        XCTAssertTrue(runUntil(timeout: 5) { placeholder(of: field) == "Intro to Comp Sci" }, placeholder(of: field) ?? "nothing")
        course.configuration.setCourseCode("CODING")
        XCTAssertTrue(runUntil(timeout: 5) { placeholder(of: field) == "CODING" }, placeholder(of: field) ?? "nothing")
        course.configuration.setCourseCode("SPH4U")
        XCTAssertTrue(runUntil(timeout: 5) { placeholder(of: field) == "Physics" }, placeholder(of: field) ?? "nothing")
    }

    /// The teacher clears the box: the placeholder is there while the box
    /// still has the keyboard, and the name itself stays empty.
    func testClearingTheBoxShowsThePlaceholderAndLeavesTheNameEmpty() throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: rootURL)
        let (window, field) = try openSettings(for: course)
        defer {
            window.close()
        }
        XCTAssertTrue(window.makeFirstResponder(field))
        let editor: NSTextView = try XCTUnwrap(window.firstResponder as? NSTextView, "a field editor edits Course name")
        editor.selectAll(nil)
        editor.deleteBackward(nil)
        XCTAssertTrue(runUntil(timeout: 5) { course.configuration.courseName.isEmpty }, "clearing the box never reached the course")
        XCTAssertTrue(runUntil(timeout: 5) { placeholder(of: field) == "Intro to Comp Sci" }, placeholder(of: field) ?? "nothing")
        XCTAssertEqual(course.configuration.courseName, "", "the placeholder is shown, never written")
    }
}
