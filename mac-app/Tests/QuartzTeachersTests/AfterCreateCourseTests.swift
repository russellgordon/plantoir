import SwiftUI
import XCTest
@testable import QuartzTeachers

/// #1165, ruling 211.13: once New Course has made something, the sidebar opens
/// it and selects its Section 1 (`contracts/course-management.json` →
/// `afterCreateCourse`), however the finished sheet is put away.
@MainActor
final class AfterCreateCourseTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = FileManager.default.temporaryDirectory

    // MARK: - Setting up

    override func setUp() async throws {
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("after-create-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(
            at: root.appendingPathComponent("courses"), withIntermediateDirectories: true
        )
        try Data("#!/bin/bash\n".utf8).write(to: root.appendingPathComponent("preview.sh"))
        UndoJournalLocation.folderOverride = root.appendingPathComponent("undo", isDirectory: true)
        BuildOutputLocation.buildsRootOverride = root.appendingPathComponent("builds")
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        BuildOutputLocation.buildsRootOverride = nil
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - The fixture

    func makeCourse(_ code: String, sections: [Int], keptForReference: Bool = false) throws {
        let courseURL: URL = root.appendingPathComponent("courses/\(code)", isDirectory: true)
        for section in sections {
            try FileManager.default.createDirectory(
                at: courseURL.appendingPathComponent("section\(section)"), withIntermediateDirectories: true
            )
        }
        var values: [String: Any] = [
            "course_name": "A Course",
            "course_code": code,
            "section_numbers": sections,
            "num_sections": sections.count,
        ]
        if keptForReference {
            values["kept_for_reference"] = true
            values["reference_school_year"] = 2025
        }
        try JSONSerialization.data(withJSONObject: values)
            .write(to: courseURL.appendingPathComponent("course_config.json"))
    }

    /// A window on the working folder as it is before the course is made.
    func openWindow() -> WorkspaceModel {
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.workspaceURL = root
        workspace.reloadCourses()
        return workspace
    }

    // MARK: - Tests

    func testEveryCaseOfTheContract() throws {
        let file: URL = AssistContractTests.contractsFolder().appendingPathComponent("course-management.json")
        let contract: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: Data(contentsOf: file)) as? [String: Any]
        )
        let rule: [String: Any] = try XCTUnwrap(contract["afterCreateCourse"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(rule["cases"] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty)
        for (index, entry) in cases.enumerated() {
            let name: String = try XCTUnwrap(entry["name"] as? String)
            let isForReference: Bool = try XCTUnwrap(entry["keptForReference"] as? Bool)
            let code: String = "CASE\(index)"
            let workspace: WorkspaceModel = openWindow()
            workspace.isShowingReferenceCourses = false
            try makeCourse(
                code, sections: try XCTUnwrap(entry["sections"] as? [Int]), keptForReference: isForReference
            )
            workspace.showNewCourse(code: code)
            if let section = entry["selectsSection"] as? Int {
                XCTAssertEqual(workspace.selection, .section(code, section), name)
            } else {
                XCTAssertEqual(workspace.selection, .course(code), name)
            }
            let opens: Bool = try XCTUnwrap(entry["opensTheCourse"] as? Bool)
            XCTAssertEqual(workspace.expandedCourseCodes.contains(code), opens, name)
            XCTAssertEqual(workspace.isShowingReferenceCourses, isForReference, name)
        }
    }

    func testACourseThatIsNotThereChangesNothing() throws {
        try makeCourse("SNC2D", sections: [1])
        let workspace: WorkspaceModel = openWindow()
        workspace.selection = .course("SNC2D")
        workspace.showNewCourse(code: "ICS3U")
        XCTAssertEqual(workspace.selection, .course("SNC2D"))
        XCTAssertEqual(workspace.expandedCourseCodes, [])
    }

    /// Once only, so the sheet going away after Close does not pull the
    /// sidebar back.
    func testWhatWasMadeIsTakenOnce() {
        let creator: NewCourseCreator = NewCourseCreator()
        XCTAssertNil(creator.takeWhatWasMade())
        creator.landedCourseCode = "ICS3U 2"
        XCTAssertEqual(creator.takeWhatWasMade(), "ICS3U 2")
        XCTAssertNil(creator.takeWhatWasMade())
    }

    /// Escape puts a finished sheet away without its Close button.
    func testTheSheetGoingAwayOpensTheCourseAndSelectsItsSection() throws {
        let workspace: WorkspaceModel = openWindow()
        let creator: NewCourseCreator = NewCourseCreator()
        let sheet: SheetShown = SheetShown()
        let host: NSHostingView = NSHostingView(
            rootView: SheetHolder(sheet: sheet, creator: creator).environment(workspace)
        )
        let window: NSWindow = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 700, height: 640), styleMask: [.titled], backing: .buffered, defer: false
        )
        window.isReleasedWhenClosed = false
        window.contentView = host
        host.layoutSubtreeIfNeeded()
        try makeCourse("ICS3U", sections: [1, 2])
        creator.landedCourseCode = "ICS3U"
        XCTAssertNil(workspace.selection)

        let selected: XCTNSPredicateExpectation = XCTNSPredicateExpectation(
            predicate: NSPredicate { _, _ in
                return MainActor.assumeIsolated {
                    return workspace.selection != nil
                }
            },
            object: nil
        )
        sheet.isShown = false
        host.layoutSubtreeIfNeeded()
        wait(for: [selected], timeout: 20)
        XCTAssertEqual(workspace.selection, .section("ICS3U", 1))
        XCTAssertEqual(workspace.expandedCourseCodes, ["ICS3U"])
        window.contentView = nil
        window.close()
    }
}

/// Whether the finished wizard is on screen.
@MainActor
@Observable
private final class SheetShown {

    // MARK: - Stored properties

    var isShown: Bool = true
}

/// The finished wizard, there until it is put away.
private struct SheetHolder: View {

    // MARK: - Stored properties

    let sheet: SheetShown

    let creator: NewCourseCreator

    // MARK: - Computed properties

    var body: some View {
        VStack {
            if sheet.isShown {
                NewCourseWizardView(creator: creator, startedForTesting: true)
            }
        }
        .frame(width: 700, height: 640)
    }
}
