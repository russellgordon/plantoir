import XCTest
@testable import QuartzTeachers

/// U4d-6x of #899: a folder `move` whose `from` AND `to` are both a course's
/// own folder (`courses/<name>`) is listed by the course-folder rule on both
/// sides (`UndoTreeListing.Rule.forMove`), by every reader of that op's
/// listing: the built site at the top, the links checklist a build writes
/// in its top `.publish_state`, and an otherwise empty top `.publish_state`
/// are never a change since. Every other move lists every item, as before.
///
/// Every test runs the door LIVE (`JournaledStep.modeOverride`), as U7
/// will, with the list in a folder of its own and launchd a fake.
@MainActor
final class UndoCourseFolderMoveListingTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = FileManager.default.temporaryDirectory

    var listFolder: URL = FileManager.default.temporaryDirectory

    /// The five check cases this piece adds to `undo.checkCases`.
    static let caseNames: [String] = [
        "move of a course's own folder (Rename Course): its built site at the top, made since, is not a change",
        "move of a course's own folder (Rename Course): its built site and a links checklist at the top, made since, are not a change",
        "move of a course's own folder (Rename Course), after an Undo: its built site back at the old name is not a change",
        "move of a folder inside a course: a built site inside it, made since, is a change",
        "move of a course's own folder to a place that is not one: a built site at its top, made since, is a change",
    ]

    static let settingsText: String = "{\n    \"course_name\": \"A Course\",\n    \"course_code\": \"ICS3U\",\n"
        + "    \"section_numbers\": [1],\n    \"num_sections\": 1\n}\n"

    // MARK: - Computed properties

    var coursesURL: URL {
        return root.appendingPathComponent("courses")
    }

    // MARK: - Setting up

    override func setUp() async throws {
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-course-folder-move-\(UUID().uuidString)", isDirectory: true)
        listFolder = root.appendingPathComponent("list", isDirectory: true)
        try FileManager.default.createDirectory(at: coursesURL, withIntermediateDirectories: true)
        UndoJournalLocation.folderOverride = listFolder
        JournaledStep.modeOverride = .live
        BuildOutputLocation.buildsRootOverride = root.appendingPathComponent("builds")
        ScheduledDeploy.launchAgentsDirectoryOverride = root.appendingPathComponent("LaunchAgents")
        ScheduledDeploy.scheduledScriptsDirectoryOverride = root.appendingPathComponent("scheduled")
        try FileManager.default.createDirectory(at: root.appendingPathComponent("LaunchAgents"), withIntermediateDirectories: true)
        try FileManager.default.createDirectory(at: root.appendingPathComponent("scheduled"), withIntermediateDirectories: true)
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        JournaledStep.modeOverride = nil
        BuildOutputLocation.buildsRootOverride = nil
        ScheduledDeploy.launchAgentsDirectoryOverride = nil
        ScheduledDeploy.scheduledScriptsDirectoryOverride = nil
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - Functions

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    /// ICS3U with one section, a page, a shared Concepts folder and the
    /// teacher's own settings.
    func makeCourse() throws -> Course {
        let courseURL: URL = coursesURL.appendingPathComponent("ICS3U")
        try FileManager.default.createDirectory(at: courseURL.appendingPathComponent("section1/All Classes"), withIntermediateDirectories: true)
        try Data("---\ntitle: Unit 1, Day 1\n---\nBody.\n".utf8)
            .write(to: courseURL.appendingPathComponent("section1/All Classes/Unit 1, Day 1.md"))
        let configURL: URL = courseURL.appendingPathComponent("course_config.json")
        try Data(UndoCourseFolderMoveListingTests.settingsText.utf8).write(to: configURL)
        return Course(code: "ICS3U", directoryURL: courseURL, configuration: try CourseConfiguration(contentsOf: configURL))
    }

    /// The course as previewed before: its `.merged_output` made as a
    /// preview makes it, into the scratch builds folder, with a page there.
    func previewBefore(_ course: Course) throws {
        _ = try BuildOutputLocation.ensureLink(courseDirectory: course.directoryURL, workingFolderURL: root)
        let build: URL = BuildOutputLocation.buildFolder(forWorkingFolder: root, courseCode: course.code)
        try Data("site".utf8).write(to: build.appendingPathComponent("index.html"))
    }

    func rename(_ course: Course, to code: String) async throws -> CourseRenamer.Outcome {
        return try await CourseRenamer.rename(
            course, to: code, coursesDirectoryURL: coursesURL, existingCodes: [course.code], runner: FakeLaunchControl()
        )
    }

    func settings(of code: String) -> String? {
        return try? String(contentsOf: coursesURL.appendingPathComponent("\(code)/course_config.json"), encoding: .utf8)
    }

    /// Every file under the courses folder, by its path, with its bytes (a
    /// link to a folder is not walked into and holds no bytes of its own).
    func snapshot() -> [String: Data] {
        var files: [String: Data] = [:]
        let base: String = coursesURL.path + "/"
        guard let walker = FileManager.default.enumerator(at: coursesURL, includingPropertiesForKeys: nil) else {
            return files
        }
        for case let url as URL in walker {
            if url.path.contains("/courses/.internal/") {
                continue
            }
            if let data = try? Data(contentsOf: url), !url.hasDirectoryPath {
                files[String(url.path.dropFirst(base.count))] = data
            }
        }
        return files
    }

    func onlyStep() throws -> UndoStepRecord {
        var records: [UndoStepRecord] = []
        for (_, record) in try journal().read().records {
            records.append(record)
        }
        XCTAssertEqual(records.count, 1)
        return try XCTUnwrap(records.first)
    }

    func undoNewest() -> UndoOutcome {
        let places: UndoAppPlaces = UndoAppPlaces(schedules: UndoScheduledDeploys(runner: FakeLaunchControl()))
        return journal().undoNewest(resolveRoot: { _ in self.root }, places: places)
    }

    func redoNewest() -> UndoOutcome {
        let places: UndoAppPlaces = UndoAppPlaces(schedules: UndoScheduledDeploys(runner: FakeLaunchControl()))
        return journal().redoNewest(resolveRoot: { _ in self.root }, places: places)
    }

    // MARK: - Tests

    /// The five new check cases, through the Mac's own replay (the helper
    /// `UndoJournalContractTests.testCheckCases` runs): each is in the
    /// contract and none of them fails.
    func testTheFiveNewCheckCasesAreTheMacsVerdict() throws {
        var names: Set<String> = []
        let cases: [[String: Any]] = try UndoContractReplay.undoBlock()["checkCases"] as? [[String: Any]] ?? []
        for testCase in cases {
            if let name = testCase["name"] as? String {
                names.insert(name)
            }
        }
        for name in UndoCourseFolderMoveListingTests.caseNames {
            XCTAssertTrue(names.contains(name), "not in undo.checkCases: \(name)")
        }
        let scratch: URL = root.appendingPathComponent("cases")
        try FileManager.default.createDirectory(at: scratch, withIntermediateDirectories: true)
        let result: (cases: Int, failures: [String]) = try UndoContractReplay.runCheckCases(under: scratch)
        var ours: [String] = []
        for failure in result.failures {
            for name in UndoCourseFolderMoveListingTests.caseNames where failure.contains("'" + name + "'") {
                ours.append(failure)
            }
        }
        XCTAssertEqual(ours, [])
    }

    /// A course previewed before: the step is made, and its move's listing
    /// is the course-folder listing (no `.merged_output` line). MUST FAIL
    /// before U4d-6x, which planned every move by every item.
    func testARenamedCoursesMoveIsListedAsACourseFolder() async throws {
        let course: Course = try makeCourse()
        try previewBefore(course)
        let oldPlace: URL = coursesURL.appendingPathComponent("ICS3U")
        let asACourse: String? = UndoTreeReading.read(at: oldPlace, rule: .courseFolder).listingSha
        let everyItem: String? = UndoTreeReading.read(at: oldPlace, rule: .everyItem).listingSha
        XCTAssertNotNil(asACourse)
        XCTAssertNotEqual(asACourse, everyItem, "the fixture's link is listed by every item")
        _ = try await rename(course, to: "ICS4U")
        let record: UndoStepRecord = try onlyStep()
        XCTAssertEqual(record.step.ops.first?.kind, "move")
        XCTAssertEqual(record.step.ops.first?.listingSha, asACourse)
    }

    /// After the rename (`moveBuild` re-pointed the link), Undo puts the
    /// folder back at the old name with the old code; Redo makes it again,
    /// byte for byte. MUST FAIL before U4d-6x (changed since).
    func testUndoAfterAPreviewedCoursesRenameIsUndoneAndRedone() async throws {
        let course: Course = try makeCourse()
        try previewBefore(course)
        let before: [String: Data] = snapshot()
        _ = try await rename(course, to: "ICS4U")
        let after: [String: Data] = snapshot()
        XCTAssertEqual(undoNewest(), .undone(seq: 1, leftApart: []))
        XCTAssertEqual(snapshot(), before)
        XCTAssertEqual(settings(of: "ICS3U"), UndoCourseFolderMoveListingTests.settingsText)
        XCTAssertFalse(FileManager.default.fileExists(atPath: coursesURL.appendingPathComponent("ICS4U").path))
        XCTAssertEqual(redoNewest(), .redone(seq: 1))
        XCTAssertEqual(snapshot(), after)
    }

    /// A links checklist written into the renamed course's top
    /// `.publish_state` after the rename, as a preview would: Undo is still
    /// undone. MUST FAIL before U4d-6x.
    func testALinksChecklistWrittenAfterTheRenameDoesNotStopTheUndo() async throws {
        let course: Course = try makeCourse()
        try previewBefore(course)
        _ = try await rename(course, to: "ICS4U")
        let publishState: URL = coursesURL.appendingPathComponent("ICS4U/.publish_state")
        try FileManager.default.createDirectory(at: publishState, withIntermediateDirectories: true)
        try Data("{\"links\": []}\n".utf8).write(to: publishState.appendingPathComponent("section1.links-checklist.json"))
        XCTAssertEqual(undoNewest(), .undone(seq: 1, leftApart: []))
        XCTAssertEqual(settings(of: "ICS3U"), UndoCourseFolderMoveListingTests.settingsText)
        XCTAssertTrue(FileManager.default.fileExists(
            atPath: coursesURL.appendingPathComponent("ICS3U/.publish_state/section1.links-checklist.json").path
        ), "it travels with the folder")
    }

    /// Rename folder of a folder holding a `.merged_output` deeper down:
    /// its move's listing lists it, exactly as every item lists it.
    func testRenameFolderStillListsEveryItemOfAFolderInsideACourse() throws {
        let course: Course = try makeCourse()
        let concepts: URL = course.directoryURL.appendingPathComponent("Concepts")
        try FileManager.default.createDirectory(at: concepts.appendingPathComponent(".merged_output"), withIntermediateDirectories: true)
        try Data("site".utf8).write(to: concepts.appendingPathComponent(".merged_output/index.html"))
        try Data("# Arrays\n".utf8).write(to: concepts.appendingPathComponent("Arrays.md"))
        let everyItem: String? = UndoTreeReading.read(at: concepts, rule: .everyItem).listingSha
        XCTAssertNotNil(everyItem)
        XCTAssertNotEqual(everyItem, UndoTreeReading.read(at: concepts, rule: .courseFolder).listingSha)
        let planned: FolderRenamePlan = try SpecialFolderRenamer.plan(
            "Concepts", to: "Ideas", scope: .shared,
            courseDirectory: course.directoryURL, sectionNumbers: [1]
        )
        XCTAssertEqual(planned.moves.count, 1)
        XCTAssertEqual(planned.moves.first?.listingSha, everyItem)
    }
}
