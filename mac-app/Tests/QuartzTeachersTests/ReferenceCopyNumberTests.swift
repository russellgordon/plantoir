import XCTest
@testable import QuartzTeachers

/// #1002 d: a year can hold a second reference copy of a course, and a
/// teacher reads it as "ICS3U 2" while its website stays ICS3U's.
@MainActor
final class ReferenceCopyNumberTests: XCTestCase {

    // MARK: - Stored properties

    var rootURL: URL = URL(fileURLWithPath: "/")

    var previousTrail: ProblemReportStore = ActivityTrail.store

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        rootURL = FileManager.default.temporaryDirectory
            .appendingPathComponent("reference-copy-number-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: rootURL, withIntermediateDirectories: true)
        ActivityTrail.store = ProblemReportStore(folderURL: rootURL.appendingPathComponent("trail"))
    }

    override func tearDown() async throws {
        ActivityTrail.store = previousTrail
        TemporaryFolders.unlockAndRemove(rootURL)
    }

    // MARK: - Helpers

    func rules() throws -> [String: Any] {
        let referenceCourses: [String: Any] = try SharedRulesContractTests.section("referenceCourses")
        return try XCTUnwrap(referenceCourses["copyNumber"] as? [String: Any])
    }

    func course(folder: String, values: [String: Any]) -> Course {
        return Course(
            code: folder, directoryURL: rootURL.appendingPathComponent(folder),
            configuration: CourseConfiguration(values: values, lastSavedData: Data())
        )
    }

    /// A course folder on the disk with these settings.
    @discardableResult
    func writeCourse(folder: String, values: [String: Any], in parent: URL) throws -> URL {
        let folderURL: URL = parent.appendingPathComponent(folder, isDirectory: true)
        try FileManager.default.createDirectory(
            at: folderURL.appendingPathComponent("section1"), withIntermediateDirectories: true
        )
        try JSONSerialization.data(withJSONObject: values)
            .write(to: folderURL.appendingPathComponent("course_config.json"))
        try Data("---\ntitle: Front\n---\nKept.\n".utf8)
            .write(to: folderURL.appendingPathComponent("section1/index.md"))
        return folderURL
    }

    // MARK: - Tests: the name

    /// Every shown case, from a loaded course and from the settings on the
    /// disk, which the lock's own refusal reads.
    func testEveryShownCaseHolds() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try rules()["shownCases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 9, "a case was added or lost; the README census counts them")
        var index: Int = 0
        for testCase in cases {
            index += 1
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let isKept: Bool = try XCTUnwrap(testCase["keptForReference"] as? Bool)
            let expected: String = try XCTUnwrap(testCase["expect"] as? String)
            var values: [String: Any] = [
                "course_code": try XCTUnwrap(testCase["code"] as? String),
                "section_numbers": [1],
                "kept_for_reference": isKept,
            ]
            if let stored = testCase["stored"] {
                values["reference_copy_number"] = stored
            }
            let folder: String = isKept ? "ICS3U-2025" : "ICS3U"
            XCTAssertEqual(course(folder: folder, values: values).displayCode, expected, name)

            let parent: URL = rootURL.appendingPathComponent("case\(index)")
            let folderURL: URL = try writeCourse(folder: folder, values: values, in: parent)
            let expectedOnDisk: String? = isKept ? expected : nil
            XCTAssertEqual(ReferenceLock.frozenCourseOnDisk(at: folderURL)?.displayCode, expectedOnDisk, name)
            XCTAssertEqual(CourseRestorer.keptForReferenceOnDisk(courseAt: folderURL), expectedOnDisk, name)
        }
    }

    /// What the build is handed: the folder, and settings whose code is the
    /// real one.
    func testTheWebsiteKeepsTheRealCode() throws {
        let folderURL: URL = try writeCourse(
            folder: "ICS3U-2025-2", values: ["course_code": "ICS3U", "section_numbers": [1]], in: rootURL
        )
        let made: ReferenceCopier.Made = try ReferenceCopier.makeIntoAReferenceCourse(
            at: folderURL, schoolYear: 2025, copyNumber: 2
        )
        XCTAssertEqual(made.displayCode, "ICS3U 2")
        XCTAssertEqual(made.folderName, "ICS3U-2025-2")
        let written: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(
                with: Data(contentsOf: folderURL.appendingPathComponent("course_config.json"))
            ) as? [String: Any]
        )
        XCTAssertEqual(written["course_code"] as? String, "ICS3U")
        XCTAssertEqual(written["reference_copy_number"] as? Int, 2)
    }

    /// A number given among another folder's courses is not kept.
    func testAnArrivalWithNoNumberClearsOneItCameWith() throws {
        let folderURL: URL = try writeCourse(
            folder: "ICS3U-2025",
            values: ["course_code": "ICS3U", "section_numbers": [1], "reference_copy_number": 3], in: rootURL
        )
        let made: ReferenceCopier.Made = try ReferenceCopier.makeIntoAReferenceCourse(at: folderURL, schoolYear: 2025)
        XCTAssertEqual(made.displayCode, "ICS3U")
        let configuration: CourseConfiguration = try CourseConfiguration(
            contentsOf: folderURL.appendingPathComponent("course_config.json")
        )
        XCTAssertNil(configuration.values["reference_copy_number"])
    }

    // MARK: - Tests: the number

    func testEveryGivenCaseHolds() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try rules()["givenCases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 8, "a case was added or lost; the README census counts them")
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            var shelved: [ReferenceCourseRule.Shelved] = []
            for entry in try XCTUnwrap(testCase["shelf"] as? [[String: Any]]) {
                shelved.append(ReferenceCourseRule.Shelved(
                    displayCode: ReferenceCourseRule.shownName(
                        ofCode: try XCTUnwrap(entry["code"] as? String), copyNumber: entry["copyNumber"] as? Int
                    ),
                    schoolYear: entry["year"] as? Int,
                    folderName: "FOLDER-\(shelved.count)",
                    madeGroupID: entry["madeGroup"] as? String
                ))
            }
            let placing: [String: Any] = try XCTUnwrap(testCase["placing"] as? [String: Any])
            var place: ReferenceShelf.Place = ReferenceShelf.Place.forYear(placing["year"] as? Int)
            if let madeGroup = placing["madeGroup"] as? String {
                place = .made(madeGroup)
            }
            XCTAssertEqual(
                ReferenceCourseRule.copyNumberForAnArrival(
                    ofCode: try XCTUnwrap(placing["code"] as? String), in: place, among: shelved
                ),
                testCase["expect"] as? Int, name
            )
        }
    }

    // MARK: - Tests: finding it

    /// The filter field finds the name on the row, and "ICS3U" finds both.
    func testTheFilterFindsTheNameATeacherReads() throws {
        for launcher in ["preview.sh", "deploy.sh", "setup.sh"] {
            try Data("#!/bin/bash\n".utf8).write(to: rootURL.appendingPathComponent(launcher))
        }
        let coursesURL: URL = rootURL.appendingPathComponent("courses")
        let first: [String: Any] = [
            "course_code": "ICS3U", "section_numbers": [1], "kept_for_reference": true, "reference_school_year": 2025,
        ]
        var second: [String: Any] = first
        second["reference_copy_number"] = 2
        try writeCourse(folder: "ICS3U-2025", values: first, in: coursesURL)
        try writeCourse(folder: "ICS3U-2025-2", values: second, in: coursesURL)
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.chooseWorkspace(at: rootURL)

        workspace.filterText = "ics3u 2"
        XCTAssertEqual(workspace.filteredCourses.count, 1)
        XCTAssertEqual(workspace.filteredCourses.first?.displayCode, "ICS3U 2")
        workspace.filterText = "ICS3U"
        XCTAssertEqual(workspace.filteredCourses.count, 2)
    }

    /// An assistant opened on this year's ICS3U is told about both copies.
    func testTheSecondCopyIsMentionedToAnAssistantOnTheSameCode() throws {
        let day: CalendarDay = try XCTUnwrap(CalendarDay(text: "2026-09-20"))
        let live: Course = course(folder: "ICS3U", values: ["course_code": "ICS3U"])
        let first: Course = course(folder: "ICS3U-2025", values: [
            "course_code": "ICS3U", "kept_for_reference": true, "reference_school_year": 2025,
        ])
        let second: Course = course(folder: "ICS3U-2025-2", values: [
            "course_code": "ICS3U", "kept_for_reference": true, "reference_school_year": 2025, "reference_copy_number": 2,
        ])
        XCTAssertEqual(
            ClaudeCodeLauncher.referenceCoursesToMention(for: live, among: [live, first, second], today: day),
            ["ICS3U-2025 (2025–26)", "ICS3U-2025-2 (2025–26)"]
        )
    }
}
