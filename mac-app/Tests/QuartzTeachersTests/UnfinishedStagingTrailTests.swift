import XCTest
@testable import QuartzTeachers

/// #899 U4d-8: since U4c-7, New Course and Install Example Course stage under
/// the same hidden name an import uses, so the leftover sweep meets their
/// leftovers too. The activity record names each for what it was (Russell,
/// Q-L1, 2026-12-12): "tidied away a new course that was not finished —
/// HIST1O"; "tidied away the example course, which was not finished". An
/// import's leftover keeps today's words. Nothing on screen changes, and the
/// sweep removes exactly what it removed before.
@MainActor
final class UnfinishedStagingTrailTests: XCTestCase {

    // MARK: - Stored properties

    var rootURL: URL = URL(fileURLWithPath: "/")
    var workingFolderURL: URL = URL(fileURLWithPath: "/")
    var coursesDirectoryURL: URL = URL(fileURLWithPath: "/")

    // MARK: - Functions

    /// A working folder `reloadCourses` will read, with an activity record
    /// of its own.
    func prepareWorkingFolder() throws {
        rootURL = URL(fileURLWithPath: NSTemporaryDirectory())
            .appendingPathComponent("unfinished-staging-\(UUID().uuidString)")
        workingFolderURL = rootURL.appendingPathComponent("workspace")
        coursesDirectoryURL = workingFolderURL.appendingPathComponent("courses")
        try FileManager.default.createDirectory(at: coursesDirectoryURL, withIntermediateDirectories: true)
        // What makes a folder a working folder to `reloadCourses`.
        try Data("#!/bin/bash\n".utf8).write(to: workingFolderURL.appendingPathComponent("preview.sh"))
        let previousStore: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: rootURL.appendingPathComponent("trail"))
        let root: URL = rootURL
        addTeardownBlock {
            MainActor.assumeIsolated {
                ActivityTrail.store = previousStore
                ReferenceStaging.claimedStagingKeys = []
            }
            try? FileManager.default.removeItem(at: root)
        }
    }

    /// A staged folder left behind, holding `course_config.json` when
    /// `keptForReference` is given, nothing when it is nil.
    @discardableResult
    func leaveAStagedFolder(named claimName: String, keptForReference: Bool?, courseCode: String = "HIST1O") throws -> URL {
        let staging: URL = coursesDirectoryURL.appendingPathComponent(
            ReferenceStaging.stagingName(for: claimName)
        )
        try FileManager.default.createDirectory(
            at: staging.appendingPathComponent("section1"), withIntermediateDirectories: true
        )
        if let keptForReference = keptForReference {
            var settings: String = "{\"course_code\": \"\(courseCode)\", \"section_numbers\": [1]"
            if keptForReference {
                settings += ", \"kept_for_reference\": true, \"reference_school_year\": 2025"
            }
            settings += "}\n"
            try Data(settings.utf8).write(to: staging.appendingPathComponent("course_config.json"))
        }
        return staging
    }

    /// Reads the working folder the way opening it does: the sweep runs.
    func openTheWorkingFolder() {
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.chooseWorkspace(at: workingFolderURL)
        workspace.reloadCourses()
    }

    func trailText() -> String {
        return ActivityTrail.store.activityText(includingPrompts: true)
    }

    /// How many lines of the record start a "tidied away" sentence of this
    /// sweep's kind.
    func countOfSweepLines(in text: String) -> Int {
        var count: Int = 0
        for line in text.components(separatedBy: "\n") {
            if line.contains("tidied away a new course")
                || line.contains("tidied away the example course")
                || line.contains("tidied away an unfinished import")
                || line.contains("tidied away unfinished imports") {
                count += 1
            }
        }
        return count
    }

    // MARK: - Tests

    /// 1. MUST FAIL with the kind ignored (every leftover named an import).
    func testALeftoverNewCourseIsNamedAsOne() throws {
        try prepareWorkingFolder()
        let staging: URL = try leaveAStagedFolder(named: "HIST1O", keptForReference: false)

        openTheWorkingFolder()

        XCTAssertFalse(FileManager.default.fileExists(atPath: staging.path))
        let text: String = trailText()
        XCTAssertTrue(text.contains("tidied away a new course that was not finished — HIST1O"), text)
        XCTAssertFalse(text.contains("unfinished import"), text)
    }

    /// 2. MUST FAIL with the `example_` test dropped (the example named as a
    /// new course called `example_1a2b3c4d`).
    func testALeftoverExampleCourseIsNamedAsTheExample() throws {
        try prepareWorkingFolder()
        let staging: URL = try leaveAStagedFolder(named: "example_1a2b3c4d", keptForReference: false)

        openTheWorkingFolder()

        XCTAssertFalse(FileManager.default.fileExists(atPath: staging.path))
        let text: String = trailText()
        XCTAssertTrue(text.contains("tidied away the example course, which was not finished"), text)
        XCTAssertFalse(text.contains("example_1a2b3c4d"), text)
    }

    /// 3. An import's leftover keeps today's words exactly.
    func testALeftoverImportKeepsTodaysWords() throws {
        try prepareWorkingFolder()
        let staging: URL = try leaveAStagedFolder(named: "ICS4U-2025", keptForReference: true)

        openTheWorkingFolder()

        XCTAssertFalse(FileManager.default.fileExists(atPath: staging.path))
        let text: String = trailText()
        XCTAssertTrue(
            text.contains("tidied away an unfinished import left behind by an earlier run — ICS4U-2025"), text
        )
        XCTAssertEqual(countOfSweepLines(in: text), 1, text)
    }

    /// 4. One of each in one sweep: three lines, each in its words, and
    /// every folder removed.
    func testOneOfEachLeavesThreeLines() throws {
        try prepareWorkingFolder()
        let newCourse: URL = try leaveAStagedFolder(named: "HIST1O", keptForReference: false)
        let example: URL = try leaveAStagedFolder(named: "example_1a2b3c4d", keptForReference: false)
        let anImport: URL = try leaveAStagedFolder(named: "ICS4U-2025", keptForReference: true)

        openTheWorkingFolder()

        XCTAssertFalse(FileManager.default.fileExists(atPath: newCourse.path))
        XCTAssertFalse(FileManager.default.fileExists(atPath: example.path))
        XCTAssertFalse(FileManager.default.fileExists(atPath: anImport.path))
        let text: String = trailText()
        XCTAssertTrue(text.contains("tidied away a new course that was not finished — HIST1O"), text)
        XCTAssertTrue(text.contains("tidied away the example course, which was not finished"), text)
        XCTAssertTrue(
            text.contains("tidied away an unfinished import left behind by an earlier run — ICS4U-2025"), text
        )
        XCTAssertEqual(countOfSweepLines(in: text), 3, text)
    }

    /// 5. A folder somebody is still working on is left, and no line.
    func testAFolderSomeoneIsWorkingOnIsLeftWithNoLine() throws {
        try prepareWorkingFolder()
        let staging: URL = try leaveAStagedFolder(named: "HIST1O", keptForReference: false)
        // This process's own lease: a live process says it is making it.
        ReferenceStaging.takeLease(for: "HIST1O", inCoursesDirectory: coursesDirectoryURL)
        let courses: URL = coursesDirectoryURL
        addTeardownBlock {
            MainActor.assumeIsolated {
                ReferenceStaging.releaseLease(for: "HIST1O", inCoursesDirectory: courses)
            }
        }

        openTheWorkingFolder()

        XCTAssertTrue(FileManager.default.fileExists(atPath: staging.path))
        XCTAssertEqual(countOfSweepLines(in: trailText()), 0, trailText())
    }

    /// 7. (#899 U4d-78fix) A copy or import kept for reference that
    /// stopped part way still holds the live course's settings, not yet
    /// marked as kept for reference (the mark is written last). Its staged
    /// folder is named by `ReferenceCourseRule.proposedFolderName`, never
    /// exactly its course code as a New Course's is, so it keeps the
    /// import's words and is never called a new course. MUST FAIL with every
    /// unmarked leftover called a new course.
    func testAnUnfinishedReferenceCopyIsNeverCalledANewCourse() throws {
        try prepareWorkingFolder()
        let withAYear: String = ReferenceCourseRule.proposedFolderName(
            forCode: "ICS3U", schoolYear: 2025, existingFolderNames: ["ICS3U"]
        )
        let withNoYear: String = ReferenceCourseRule.proposedFolderName(
            forCode: "SCH3U", schoolYear: nil, existingFolderNames: ["SCH3U"]
        )
        let copy: URL = try leaveAStagedFolder(named: withAYear, keptForReference: false, courseCode: "ICS3U")
        let anImport: URL = try leaveAStagedFolder(named: withNoYear, keptForReference: false, courseCode: "SCH3U")
        let newCourse: URL = try leaveAStagedFolder(named: "HIST1O", keptForReference: false)

        openTheWorkingFolder()

        XCTAssertFalse(FileManager.default.fileExists(atPath: copy.path))
        XCTAssertFalse(FileManager.default.fileExists(atPath: anImport.path))
        XCTAssertFalse(FileManager.default.fileExists(atPath: newCourse.path))
        let text: String = trailText()
        XCTAssertFalse(text.contains("a new course that was not finished — \(withAYear)"), text)
        XCTAssertFalse(text.contains("a new course that was not finished — \(withNoYear)"), text)
        XCTAssertTrue(text.contains("tidied away unfinished imports left behind by an earlier run — "), text)
        XCTAssertTrue(text.contains(withAYear), text)
        XCTAssertTrue(text.contains(withNoYear), text)
        // Russell's words for a New Course's leftover do not change.
        XCTAssertTrue(text.contains("tidied away a new course that was not finished — HIST1O"), text)
        XCTAssertEqual(countOfSweepLines(in: text), 2, text)
    }

    /// 6. The contract's `carries` and `why` say what the record now names.
    func testTheContractSaysWhatTheRecordNames() throws {
        let contracts: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts", isDirectory: true)
        let sharedRules: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(
                with: try Data(contentsOf: contracts.appendingPathComponent("shared-rules.json"))
            ) as? [String: Any]
        )
        let trail: [String: Any] = try XCTUnwrap(sharedRules["activityTrail"] as? [String: Any])
        let required: [[String: Any]] = try XCTUnwrap(trail["mustRecord"] as? [[String: Any]])
        var entry: [String: Any] = [:]
        for candidate in required {
            if candidate["event"] as? String == ActivityTrail.Event.unfinishedImportForReferenceTidiedAway.rawValue {
                entry = candidate
            }
        }
        XCTAssertEqual(
            entry["carries"] as? String,
            "which course an unfinished import, New Course or Install Example Course was going to be, and which of the three it was"
        )
        let why: String = try XCTUnwrap(entry["why"] as? String)
        XCTAssertTrue(
            why.contains("New Course and Install Example Course stage the same way since #899 U4c-7"), why
        )
        XCTAssertTrue(why.contains("Q-L1, 2026-12-12"), why)
    }
}
