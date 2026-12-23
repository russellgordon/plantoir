import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// What Course Settings writes and what it leaves alone (#364, #373, #986):
/// a freshly opened course reads clean and nothing is written by opening it;
/// a change made only on a section's page is a change, and is written. The
/// shapes and the changes are in `Tests/Goldens/course-settings-shapes.json`,
/// kept from the contract block that said what enabled Save.
///
/// Every real-window test has a MODEL half that never skips and an
/// accessibility half that skips when the window cannot be read (a locked
/// screen, another Space, another account). The skip is thrown at the END, so
/// the model half has always run by then; read the skip count.
@MainActor
final class SaveEnablesTests: XCTestCase {

    // MARK: - Stored properties

    var scratchURL: URL!

    // MARK: - Set up

    override func setUp() async throws {
        scratchURL = FileManager.default.temporaryDirectory
            .appendingPathComponent("SaveEnables-" + UUID().uuidString)
        try FileManager.default.createDirectory(at: scratchURL, withIntermediateDirectories: true)
        try FileManager.default.createDirectory(
            at: scratchURL.appendingPathComponent("existing folder"), withIntermediateDirectories: true
        )
        // A change in the real window is written as a step (#986).
        UndoJournalLocation.folderOverride = scratchURL.appendingPathComponent("undo list")
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        try? FileManager.default.removeItem(at: scratchURL)
    }

    // MARK: - The shapes

    /// Every per-section key the rule lists is one the file format documents.
    func testEveryPerSectionKeyIsInTheFileFormatsContract() throws {
        let block: [String: Any] = try SaveEnablesTests.block()
        let keys: [String] = try XCTUnwrap(block["perSectionKeys"] as? [String])
        XCTAssertEqual(keys.count, 6)
        let formats: [String: Any] = try FileFormatsContractTests.section("courseConfigKeys")
        var documented: Set<String> = []
        for entry in try XCTUnwrap(formats["keys"] as? [[String: Any]]) {
            if let key = entry["key"] as? String {
                documented.insert(key)
            }
        }
        for key in keys {
            let topLevel: String = String(key.split(separator: ".")[0])
            XCTAssertTrue(documented.contains(topLevel), "\(topLevel) is not in file-formats.json → courseConfigKeys")
        }
    }

    // MARK: - Direction 1: a freshly opened course writes nothing

    /// Model half, no window: each shape reads clean the moment it is loaded.
    func testEveryFreshOpenShapeLoadsClean() throws {
        let block: [String: Any] = try SaveEnablesTests.block()
        let cases: [[String: Any]] = try XCTUnwrap(block["freshOpenCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 8, "freshOpenCases has shrunk")
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let fileURL: URL = try writeConfiguration(for: testCase, code: "EXC2O", into: scratchURL.appendingPathComponent(UUID().uuidString))
            let configuration: CourseConfiguration = try CourseConfiguration(contentsOf: fileURL)
            XCTAssertFalse(configuration.hasUnsavedChanges, name)
            // Every section's emoji is ONE emoji as read, so the field has
            // nothing to settle and nothing to write (finding 11).
            for section in configuration.sectionNumbers {
                let emoji: String = configuration.emoji(forSection: section)
                XCTAssertEqual(emoji.count, 1, name + ": section \(section)'s emoji reads as \(emoji)")
            }
        }
    }

    /// The real window: each shape is opened, its settings shown and left to
    /// settle, and nothing has been written — the check that catches a child
    /// view writing on draw. The file is compared too: since #986 a
    /// value written on draw would reach it at once. Then the window is read
    /// through accessibility: no Save, no Revert, and the Class Pages rows (#376: an ordinary
    /// course shows none of them, a club all three).
    func testEveryFreshOpenShapeWritesNothingInTheRealWindow() async throws {
        let block: [String: Any] = try SaveEnablesTests.block()
        let cases: [[String: Any]] = try XCTUnwrap(block["freshOpenCases"] as? [[String: Any]])
        let workspace: WorkspaceModel = try XCTUnwrap(WorkspaceModel.windowModels.first, "No window model; the interface is not on screen")
        var accessibilityWasRead: Bool = false
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let course: Course = try await openInTheRealWindow(testCase, workspace: workspace)
            XCTAssertFalse(
                course.configuration.hasUnsavedChanges,
                name + ": the form wrote something on open: " + SaveEnablesTests.differingKeys(course.configuration, fileURL: course.configFileURL).joined(separator: ", ")
            )
            let untouched: URL = try writeConfiguration(
                for: testCase, code: "EXC2O", into: scratchURL.appendingPathComponent(UUID().uuidString)
            )
            XCTAssertTrue(
                NSDictionary(dictionary: try SaveEnablesTests.readJSON(course.configFileURL))
                    .isEqual(to: try SaveEnablesTests.readJSON(untouched)),
                name + ": opening Course Settings changed the file"
            )
            if SaveEnablesTests.windowCanBeRead(workspace) {
                accessibilityWasRead = true
                for retired in ["saveButton", "revertButton"] {
                    XCTAssertNil(AccessibilityInspector.frame(forIdentifier: retired), name + ": " + retired + " is back")
                }
                let isClub: Bool = (testCase["set"] as? [String: Any])?["class_noun"] != nil
                if isClub {
                    XCTAssertNotNil(AccessibilityInspector.frame(forIdentifier: "pageNamingValue"), name)
                    XCTAssertNotNil(AccessibilityInspector.frame(forIdentifier: "frontPageHeadingValue"), name)
                    XCTAssertNotNil(AccessibilityInspector.frame(forIdentifier: "classNounValue"), name)
                } else {
                    XCTAssertNil(AccessibilityInspector.frame(forIdentifier: "pageNamingValue"), name)
                    XCTAssertFalse(AccessibilityInspector.collectAllLabels().contains("Class Pages"), name)
                }
            }
            workspace.selection = nil
            await settle(seconds: 0.4)
        }
        if !accessibilityWasRead {
            throw XCTSkip("The model half ran; the window could not be read, so its controls were not checked through accessibility.")
        }
    }

    // MARK: - Direction 2: a change made only on a section's page is written

    /// Model half: each change is made through the section's own binding,
    /// it counts as a change, and it is written — and nothing else in that map.
    func testEveryPerSectionEditIsWritten() throws {
        let block: [String: Any] = try SaveEnablesTests.block()
        let cases: [[String: Any]] = try XCTUnwrap(block["perSectionEditCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 7, "perSectionEditCases has shrunk")
        var keysCovered: Set<String> = []
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let fileURL: URL = try writeConfiguration(for: testCase, code: "EXC2O", into: scratchURL.appendingPathComponent(UUID().uuidString))
            let configuration: CourseConfiguration = try CourseConfiguration(contentsOf: fileURL)
            XCTAssertFalse(configuration.hasUnsavedChanges, name + " (before)")

            let change: [String: Any] = try XCTUnwrap(testCase["change"] as? [String: Any])
            keysCovered.insert(try XCTUnwrap(change["key"] as? String))
            try SaveEnablesTests.apply(change, to: configuration, placeholders: placeholders())

            XCTAssertTrue(configuration.hasUnsavedChanges, name)

            try configuration.write(to: fileURL)
            let written: [String: Any] = try SaveEnablesTests.readJSON(fileURL)
            for expectation in try XCTUnwrap(testCase["written"] as? [[String: Any]]) {
                let path: [String] = try XCTUnwrap(expectation["path"] as? [String])
                XCTAssertTrue(SaveEnablesTests.sameJSON(SaveEnablesTests.value(at: path, in: written), expectation["value"]), name + ": " + path.joined(separator: "."))
            }
            for expectation in try XCTUnwrap(testCase["unchanged"] as? [[String: Any]]) {
                let path: [String] = try XCTUnwrap(expectation["path"] as? [String])
                XCTAssertTrue(SaveEnablesTests.sameJSON(SaveEnablesTests.value(at: path, in: written), expectation["value"]), name + ": " + path.joined(separator: ".") + " changed")
            }
            XCTAssertFalse(configuration.hasUnsavedChanges, name + " (after Save)")
        }
        let listed: [String] = try XCTUnwrap(block["perSectionKeys"] as? [String])
        XCTAssertEqual(keysCovered, Set(listed), "every per-section key has a case")
    }

    /// The real window: the section's own toggle, pressed through
    /// accessibility, is written at once, with no Save pressed (#986; it
    /// enabled Save before that, #373's report).
    func testASectionTogglePressedInTheRealWindowIsWritten() async throws {
        let workspace: WorkspaceModel = try XCTUnwrap(WorkspaceModel.windowModels.first, "No window model; the interface is not on screen")
        let course: Course = try await openInTheRealWindow(["name": "base", "set": [String: Any](), "remove": [String]()], workspace: workspace)
        XCTAssertFalse(course.configuration.hasUnsavedChanges)
        guard SaveEnablesTests.windowCanBeRead(workspace) else {
            // The model half of this direction is testEveryPerSectionEditIsWritten.
            course.configuration.setShowsGradeInTitle(false, forSection: 1)
            XCTAssertTrue(course.configuration.hasUnsavedChanges)
            try course.configuration.write(to: course.configFileURL)
            workspace.selection = nil
            throw XCTSkip("The window could not be read, so the toggle was not pressed through accessibility.")
        }
        XCTAssertTrue(AccessibilityInspector.press(identifier: "gradeInTitleToggle-section1"), "the section's toggle could not be pressed")
        await settle(seconds: 0.8)
        XCTAssertFalse(course.configuration.hasUnsavedChanges)
        let written: CourseConfiguration = try CourseConfiguration(contentsOf: course.configFileURL)
        XCTAssertFalse(written.showsGradeInTitle(forSection: 1), "the toggle is not in the file")
        workspace.selection = nil
        await settle(seconds: 0.4)
    }

    // MARK: - A destination that is not there

    /// The real window: an edit that moves the course to a folder that does
    /// not exist is written like any other, and nothing is held back or said
    /// to be (#986, Round 42 items 29 and 42). Until #986 it held Save back.
    func testAnEditToAMissingFolderIsWrittenAndNothingIsHeldBack() async throws {
        let previousStore: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: scratchURL.appendingPathComponent("trail"))
        defer {
            ActivityTrail.store = previousStore
        }
        let workspace: WorkspaceModel = try XCTUnwrap(WorkspaceModel.windowModels.first, "No window model; the interface is not on screen")
        let course: Course = try await openInTheRealWindow(["name": "base", "set": [String: Any](), "remove": [String]()], workspace: workspace)
        let missing: String = scratchURL.appendingPathComponent("no such folder").path

        course.configuration.deployTarget = "local_folder"
        course.configuration.deployFolderPath = missing
        await settle(seconds: 0.8)

        let written: CourseConfiguration = try CourseConfiguration(contentsOf: course.configFileURL)
        XCTAssertEqual(written.deployTarget, "local_folder")
        XCTAssertEqual(written.deployFolderPath, missing)
        let trail: String = ActivityTrail.store.activityText(includingPrompts: false)
        XCTAssertEqual(SaveEnablesTests.occurrences(of: "Save held back", in: trail), 0)
        XCTAssertFalse(trail.contains("no such folder"), "the trail must never carry the path")
        XCTAssertNil(AccessibilityInspector.frame(forIdentifier: "saveHeldBackReason"))
        workspace.selection = nil
        await settle(seconds: 0.4)
    }

    // MARK: - Helpers

    func settle(seconds: Double) async {
        try? await Task.sleep(for: .seconds(seconds))
    }

    func placeholders() -> [String: String] {
        return [
            "{missingFolder}": scratchURL.appendingPathComponent("missing folder").path,
            "{anotherMissingFolder}": scratchURL.appendingPathComponent("another missing folder").path,
            "{existingFolder}": scratchURL.appendingPathComponent("existing folder").path,
        ]
    }

    /// Writes the case's configuration — baseShape with `set` and `remove`
    /// applied, placeholders filled, the code replaced — and returns its URL.
    func writeConfiguration(for testCase: [String: Any], code: String, into folder: URL) throws -> URL {
        let block: [String: Any] = try SaveEnablesTests.block()
        var values: [String: Any] = try XCTUnwrap(block["baseShape"] as? [String: Any])
        if let set = testCase["set"] as? [String: Any] {
            for (key, value) in set {
                values[key] = value
            }
        }
        if let remove = testCase["remove"] as? [String] {
            for key in remove {
                values.removeValue(forKey: key)
            }
        }
        values["course_code"] = code
        for (key, value) in values {
            if let text = value as? String {
                values[key] = SaveEnablesTests.filled(text, placeholders())
            }
        }
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let fileURL: URL = folder.appendingPathComponent("course_config.json")
        let data: Data = try JSONSerialization.data(withJSONObject: values, options: [.prettyPrinted, .sortedKeys])
        try data.write(to: fileURL)
        return fileURL
    }

    /// Opens a fresh fixture working folder in the real window with this
    /// case's configuration, shows the course's settings and lets them settle.
    func openInTheRealWindow(_ testCase: [String: Any], workspace: WorkspaceModel) async throws -> Course {
        let fixtureURL: URL = try FixtureWorkspace.materialize()
        removeWhenTestEndsAfterTheWindowLetsGo(fixtureURL)
        let courseFolder: URL = fixtureURL.appendingPathComponent("courses/EXC2O")
        _ = try writeConfiguration(for: testCase, code: "EXC2O", into: courseFolder)
        workspace.chooseWorkspace(at: fixtureURL)
        await settle(seconds: 1.0)
        let course: Course = try XCTUnwrap(workspace.courses.first)
        workspace.selection = SidebarSelection.course(course.code)
        await settle(seconds: 1.5)
        return course
    }

    static func block() throws -> [String: Any] {
        let shapes: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("Goldens/course-settings-shapes.json")
        return try XCTUnwrap(try JSONSerialization.jsonObject(with: Data(contentsOf: shapes)) as? [String: Any])
    }

    /// Makes one change the way the form makes it.
    static func apply(_ change: [String: Any], to configuration: CourseConfiguration, placeholders: [String: String]) throws {
        if let setting = change["setting"] as? String {
            switch setting {
            case "deployTarget":
                configuration.deployTarget = try XCTUnwrap(change["value"] as? String)
            case "deployFolderPath":
                configuration.deployFolderPath = filled(try XCTUnwrap(change["value"] as? String), placeholders)
            case "addAdditionalDestination":
                let type: String = try XCTUnwrap(change["type"] as? String)
                configuration.setAdditionalDeployTarget(true, ofType: type)
                configuration.setAdditionalDeployTargetPath(filled(try XCTUnwrap(change["path"] as? String), placeholders), ofType: type)
            default:
                XCTFail("unknown setting \(setting)")
            }
            return
        }
        let section: Int = try XCTUnwrap(change["section"] as? Int)
        let key: String = try XCTUnwrap(change["key"] as? String)
        let view: SectionSettingsView = SectionSettingsView(
            configuration: configuration, sectionNumber: section, showsAdvanced: .constant(false)
        )
        switch key {
        case "emojis.sections.section<N>":
            view.emojiBinding.wrappedValue = try XCTUnwrap(change["value"] as? String)
        case "color_schemes.section<N>":
            view.schemeBinding.wrappedValue = try XCTUnwrap(change["value"] as? String)
        case "fonts.sections.section<N>":
            view.fontBinding.wrappedValue = FontChoice(dictionary: try XCTUnwrap(change["value"] as? [String: Any]))
        case "show_section_marker.sections.section<N>":
            view.markerBinding.wrappedValue = try XCTUnwrap(change["value"] as? Bool)
        case "show_grade_in_title.sections.section<N>":
            view.gradeInTitleBinding.wrappedValue = try XCTUnwrap(change["value"] as? Bool)
        case "custom_domains.sections.section<N>":
            let destination: String = try XCTUnwrap(change["destinationType"] as? String)
            view.customDomainBinding(forDestinationType: destination).wrappedValue = try XCTUnwrap(change["value"] as? String)
        default:
            XCTFail("unknown per-section key \(key)")
        }
    }

    static func filled(_ text: String, _ placeholders: [String: String]) -> String {
        var result: String = text
        for (placeholder, value) in placeholders {
            result = result.replacingOccurrences(of: placeholder, with: value)
        }
        return result
    }

    static func readJSON(_ url: URL) throws -> [String: Any] {
        let data: Data = try Data(contentsOf: url)
        return try XCTUnwrap(try JSONSerialization.jsonObject(with: data) as? [String: Any])
    }

    static func value(at path: [String], in dictionary: [String: Any]) -> Any? {
        var current: Any? = dictionary
        for step in path {
            guard let map = current as? [String: Any] else {
                return nil
            }
            current = map[step]
        }
        return current
    }

    static func sameJSON(_ first: Any?, _ second: Any?) -> Bool {
        guard let first, let second else {
            return first == nil && second == nil
        }
        let wrapped: NSArray = [first]
        return wrapped.isEqual(to: [second])
    }

    static func occurrences(of needle: String, in text: String) -> Int {
        return text.components(separatedBy: needle).count - 1
    }

    /// The keys where this copy and the file disagree, for a failure message.
    static func differingKeys(_ configuration: CourseConfiguration, fileURL: URL) -> [String] {
        let onDisk: [String: Any] = (try? readJSON(fileURL)) ?? [:]
        var keys: Set<String> = []
        for key in configuration.values.keys {
            keys.insert(key)
        }
        for key in onDisk.keys {
            keys.insert(key)
        }
        var result: [String] = []
        for key in keys.sorted() {
            if !sameJSON(configuration.values[key], onDisk[key]) {
                result.append(key)
            }
        }
        return result
    }

    static func windowCanBeRead(_ workspace: WorkspaceModel) -> Bool {
        do {
            try AccessibilityInspector.skipUnlessTheWindowCanBeRead(workspace.window)
            return true
        } catch {
            return false
        }
    }

    static func findElement(_ element: AXUIElement, _ identifier: String, _ depth: Int) -> AXUIElement? {
        if depth > 70 {
            return nil
        }
        var value: CFTypeRef?
        if AXUIElementCopyAttributeValue(element, kAXIdentifierAttribute as CFString, &value) == .success,
           let found = value as? String, found == identifier {
            return element
        }
        var children: CFTypeRef?
        if AXUIElementCopyAttributeValue(element, kAXChildrenAttribute as CFString, &children) == .success,
           let list = children as? [AXUIElement] {
            for child in list {
                if let hit = findElement(child, identifier, depth + 1) {
                    return hit
                }
            }
        }
        return nil
    }
}
