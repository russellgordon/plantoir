import XCTest
@testable import QuartzTeachers

/// Restore for an archive whose course, section or name is there (#1162,
/// ruling 211.14 and ruling 213 numbers 1 and 2), and what an earlier restore
/// left, tidied up at the press (#1163, ruling 211.22), row by row from
/// `contracts/course-management.json` -> `backups.restoreWholeCourse`
/// (`fromArchivedCases`, `fromArchivedSectionCases`,
/// `fromArchivedReferenceCases`, `fromArchivedWaitsCases`, `tidyCases`) and
/// `shared-rules.json` -> `undo.replaceContentsZipPlaceCases`. Windows reads
/// the same rows in its class of this name.
@MainActor
final class RestoreFromArchivedOverACourseTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = FileManager.default.temporaryDirectory

    var listFolder: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore = ActivityTrail.store

    // MARK: - Computed properties

    var coursesURL: URL {
        return root.appendingPathComponent("courses", isDirectory: true)
    }

    var courseURL: URL {
        return coursesURL.appendingPathComponent("ICS3U", isDirectory: true)
    }

    var dayOne: URL {
        return courseURL.appendingPathComponent("section1/index.md")
    }

    // MARK: - Setting up

    override func setUp() async throws {
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("restore-over-\(UUID().uuidString)", isDirectory: true)
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("restore-over-list-\(UUID().uuidString)", isDirectory: true)
        for name in ["courses", "LaunchAgents", "scheduled"] {
            try FileManager.default.createDirectory(
                at: root.appendingPathComponent(name), withIntermediateDirectories: true
            )
        }
        try Data("#!/bin/bash\n".utf8).write(to: root.appendingPathComponent("preview.sh"))
        UndoJournalLocation.folderOverride = listFolder
        previousTrail = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent("trail"))
        BuildOutputLocation.buildsRootOverride = root.appendingPathComponent("builds")
        ScheduledDeploy.launchAgentsDirectoryOverride = root.appendingPathComponent("LaunchAgents")
        ScheduledDeploy.scheduledScriptsDirectoryOverride = root.appendingPathComponent("scheduled")
    }

    override func tearDown() async throws {
        CourseActivity.reset()
        ActivityTrail.store = previousTrail
        UndoJournalLocation.folderOverride = nil
        BuildOutputLocation.buildsRootOverride = nil
        ScheduledDeploy.launchAgentsDirectoryOverride = nil
        ScheduledDeploy.scheduledScriptsDirectoryOverride = nil
        try? FileManager.default.removeItem(at: listFolder)
        ReferenceLock.clearLock(at: coursesURL)
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - The fixture

    static func contract(_ file: String) throws -> [String: Any] {
        let url: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts/" + file)
        return try XCTUnwrap(try JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any])
    }

    /// The rows under one key of the whole-course restore's block.
    static func rows(_ key: String) throws -> [[String: Any]] {
        let rows: [[String: Any]] = try XCTUnwrap(
            try RestoreWholeCourseContractTests.block()[key] as? [[String: Any]], key
        )
        XCTAssertFalse(rows.isEmpty, key)
        return rows
    }

    /// A course whose every page says `text`.
    func makeCourse(
        _ folder: String = "ICS3U", saying text: String, sections: [Int] = [1, 2], referenceYear: Int? = nil,
        copyNumber: Int? = nil
    ) throws {
        let url: URL = coursesURL.appendingPathComponent(folder, isDirectory: true)
        for section in sections {
            let page: URL = url.appendingPathComponent("section\(section)/index.md")
            try FileManager.default.createDirectory(at: page.deletingLastPathComponent(), withIntermediateDirectories: true)
            try Data("\(text) \(section)\n".utf8).write(to: page)
        }
        var values: [String: Any] = [
            "course_name": "A Course", "course_code": "ICS3U", "section_numbers": sections, "num_sections": sections.count,
        ]
        if let referenceYear {
            values["kept_for_reference"] = true
            values["reference_school_year"] = referenceYear
        }
        if let copyNumber {
            values["reference_copy_number"] = copyNumber
        }
        try JSONSerialization.data(withJSONObject: values).write(to: url.appendingPathComponent("course_config.json"))
    }

    func openWindow() -> WorkspaceModel {
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.workspaceURL = root
        workspace.reloadCourses()
        return workspace
    }

    func remove(_ selection: SidebarSelection, in workspace: WorkspaceModel) async throws {
        workspace.selection = selection
        let removal: CourseRemoval = try XCTUnwrap(workspace.removalOfTheSelection())
        _ = await workspace.remove(removal, openVaultPaths: [], runner: FakeLaunchControl())
    }

    /// The course archived as it was "then", and there again as it is "now".
    func archivedThenMadeAgain() async throws -> (workspace: WorkspaceModel, item: ArchivedItem) {
        try makeCourse(saying: "then")
        let workspace: WorkspaceModel = openWindow()
        try await remove(.course("ICS3U"), in: workspace)
        try makeCourse(saying: "now")
        workspace.reloadCourses()
        return (workspace: workspace, item: try XCTUnwrap(workspace.archivedItems.first))
    }

    /// Section 1 archived as it was "then", and there again as it is "now".
    func sectionArchivedThenMadeAgain() async throws -> (workspace: WorkspaceModel, item: ArchivedItem) {
        try makeCourse(saying: "then")
        let workspace: WorkspaceModel = openWindow()
        try await remove(.section("ICS3U", 1), in: workspace)
        try makeCourse(saying: "now")
        workspace.reloadCourses()
        return (workspace: workspace, item: try XCTUnwrap(workspace.archivedItems.first))
    }

    /// Restore pressed, and waited for: a swap runs in a task of its own.
    func pressRestore(_ item: ArchivedItem, in workspace: WorkspaceModel) async {
        if CourseRestorer.courseToMoveToArchived(item, courses: workspace.courses) != nil
            || CourseRestorer.sectionToMoveToArchived(item, courses: workspace.courses) != nil {
            await workspace.restoreOverWhatIsThere(item)
        } else {
            workspace.restore(item)
        }
    }

    func text(_ url: URL) -> String {
        return (try? String(contentsOf: url, encoding: .utf8)) ?? ""
    }

    func undo() -> UndoOutcome {
        let workingRoot: URL = root
        return UndoJournal(folderURL: listFolder).undoNewest(resolveRoot: { _ in workingRoot }, places: UndoMemoryPlaces())
    }

    func redo() -> UndoOutcome {
        let workingRoot: URL = root
        return UndoJournal(folderURL: listFolder).redoNewest(resolveRoot: { _ in workingRoot }, places: UndoMemoryPlaces())
    }

    func archivedFileNames() -> Set<String> {
        var names: Set<String> = []
        for item in WorkspaceModel.findArchivedItems(in: coursesURL) {
            names.insert(item.fileURL.lastPathComponent)
        }
        return names
    }

    func isUndone(_ outcome: UndoOutcome) -> Bool {
        if case .undone = outcome {
            return true
        }
        return false
    }

    func isRedone(_ outcome: UndoOutcome) -> Bool {
        if case .redone = outcome {
            return true
        }
        return false
    }

    // MARK: - Tests: a course (ruling 211.14)

    func testEveryFromArchivedCase() async throws {
        for row in try RestoreFromArchivedOverACourseTests.rows("fromArchivedCases") {
            let name: String = try XCTUnwrap(row["name"] as? String)
            let isThere: Bool = try XCTUnwrap(row["listed"] as? Bool, name)
            let folderThere: Bool = try XCTUnwrap(row["folderThere"] as? Bool, name)
            try await tearDown()
            try await setUp()
            try makeCourse(saying: "then")
            let workspace: WorkspaceModel = openWindow()
            try await remove(.course("ICS3U"), in: workspace)
            let item: ArchivedItem = try XCTUnwrap(workspace.archivedItems.first, name)
            if isThere {
                try makeCourse(saying: "now")
                workspace.reloadCourses()
            } else if folderThere {
                try makeAFolderThatIsNoCourse()
                workspace.reloadCourses()
                XCTAssertEqual(row["does"] as? String, "refusesAFolderInTheWay", name)
                try checkAFolderInTheWay(item, in: workspace, says: try XCTUnwrap(row["says"] as? String, name))
                continue
            }
            let moves: Bool = CourseRestorer.courseToMoveToArchived(item, courses: workspace.courses) != nil
            XCTAssertEqual(moves ? "movesTheCourseToArchivedFirst" : "addsTheCourse", row["does"] as? String, name)

            await pressRestore(item, in: workspace)

            XCTAssertNil(workspace.restoreProblem, name)
            XCTAssertNil(workspace.backupProblem, name)
            XCTAssertEqual(text(dayOne), "then 1\n", name)
            XCTAssertEqual(workspace.selection, .course("ICS3U"), name)
            XCTAssertEqual(archivedFileNames().count, isThere ? 1 : 0, "what was there is in Archived: \(name)")
            XCTAssertFalse(archivedFileNames().contains(item.fileURL.lastPathComponent), name)
        }
    }

    /// `shared-rules.json` → `keptDownloads.newYearLook.signs.restored`: where
    /// the course's next build reads that it came back from Archived (#1232).
    func newYearMark(_ courseFolder: String = "ICS3U") throws -> URL {
        let shared: [String: Any] = try RestoreFromArchivedOverACourseTests.contract("shared-rules.json")
        let downloads: [String: Any] = try XCTUnwrap(shared["keptDownloads"] as? [String: Any])
        let look: [String: Any] = try XCTUnwrap(downloads["newYearLook"] as? [String: Any])
        let signs: [String: Any] = try XCTUnwrap(look["signs"] as? [String: Any])
        let kept: String = BuildOutputLocation.buildsFolder(forWorkingFolder: root)
            .appendingPathComponent(BuildOutputLocation.keptDownloadsFolderName).path
        let path: String = try XCTUnwrap(signs["restored"] as? String)
            .replacingOccurrences(of: "{.downloaded}", with: kept)
            .replacingOccurrences(of: "{course folder}", with: courseFolder)
        return URL(fileURLWithPath: path)
    }

    func checkTheNewYearMark() throws {
        let data: Data = try Data(contentsOf: try newYearMark())
        let mark: [String: String] = try XCTUnwrap(try JSONSerialization.jsonObject(with: data) as? [String: String])
        let moment: String = try XCTUnwrap(mark["restoredAt"])
        XCTAssertNotNil(moment.wholeMatch(of: /\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z/), moment)
    }

    func testACourseAddedFromArchivedIsMarkedForANewYearsLook() async throws {
        try makeCourse(saying: "then")
        let workspace: WorkspaceModel = openWindow()
        try await remove(.course("ICS3U"), in: workspace)
        XCTAssertFalse(FileManager.default.fileExists(atPath: try newYearMark().path))

        await pressRestore(try XCTUnwrap(workspace.archivedItems.first), in: workspace)

        try checkTheNewYearMark()
    }

    func testACourseRestoredOverTheOneThereIsMarkedForANewYearsLook() async throws {
        let made = try await archivedThenMadeAgain()
        await pressRestore(made.item, in: made.workspace)
        try checkTheNewYearMark()
    }

    func testASectionAndACourseKeptForReferenceAreNotMarked() async throws {
        // The course first, whose mark is there to be taken away: so what is
        // missing afterwards was not written, not merely looked for in vain.
        let course = try await archivedThenMadeAgain()
        await pressRestore(course.item, in: course.workspace)
        try checkTheNewYearMark()
        try FileManager.default.removeItem(at: try newYearMark())

        try await remove(.section("ICS3U", 1), in: course.workspace)
        var archivedSection: ArchivedItem? = nil
        for item in course.workspace.archivedItems where item.sectionNumber == 1 {
            archivedSection = item
        }
        try makeCourse(saying: "now")
        course.workspace.reloadCourses()
        await pressRestore(try XCTUnwrap(archivedSection), in: course.workspace)
        XCTAssertNil(course.workspace.restoreProblem)
        XCTAssertEqual(text(dayOne), "then 1\n")
        XCTAssertFalse(FileManager.default.fileExists(atPath: try newYearMark().path), "a section")

        try makeCourse(saying: "kept", referenceYear: 2025)
        BuildOutputLocation.markRestoredFromArchived(forWorkingFolder: root, courseFolder: "ICS3U")
        XCTAssertFalse(FileManager.default.fileExists(atPath: try newYearMark().path), "a course kept for reference")
    }

    /// A folder named ICS3U with no settings, so the sidebar lists no course.
    func makeAFolderThatIsNoCourse() throws {
        try FileManager.default.createDirectory(at: courseURL, withIntermediateDirectories: true)
        try Data("mine\n".utf8).write(to: courseURL.appendingPathComponent("notes.txt"))
    }

    /// Restore refused by a folder with the course's name (ruling 217.3): one
    /// alert, its own title and message, with that folder for Show in Finder;
    /// nothing changed, and one line on the trail.
    func checkAFolderInTheWay(_ item: ArchivedItem, in workspace: WorkspaceModel, says: String) throws {
        let wording: [String: Any] = try XCTUnwrap(try RestoreWholeCourseContractTests.block()["wording"] as? [String: Any])
        let title: String = try XCTUnwrap(wording[says + "Title"] as? String).replacingOccurrences(of: "{CODE}", with: "ICS3U")
        let message: String = try XCTUnwrap(wording[says] as? String).replacingOccurrences(of: "{CODE}", with: "ICS3U")

        workspace.restore(item)

        XCTAssertNil(workspace.restoreProblem, "one alert, not two")
        XCTAssertEqual(workspace.backupProblemTitle, title)
        XCTAssertEqual(workspace.backupProblem, message)
        XCTAssertTrue(workspace.showsSetAsideFolderButton)
        var shown: [String] = []
        for folder in workspace.setAsideFoldersShown {
            shown.append(folder.standardizedFileURL.path)
        }
        XCTAssertEqual(shown, [courseURL.standardizedFileURL.path])

        XCTAssertEqual(try FileManager.default.contentsOfDirectory(atPath: courseURL.path), ["notes.txt"], "the folder is untouched")
        XCTAssertTrue(archivedFileNames().contains(item.fileURL.lastPathComponent), "still in Archived")
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        let line: String = ActivityTrail.courseRestoreLeftAsItWasLine(
            backup: item.fileURL.lastPathComponent,
            why: "refused: a folder with the course's name is there, and it is not a listed course",
            detail: nil, asked: nil, newcomersKeptAt: nil
        )
        XCTAssertEqual(trail.components(separatedBy: line).count - 1, 1, trail)
    }

    /// One step: Undo brings back the course that was there and lists the
    /// archive again; Redo restores it again.
    func testACourseRestoredOverIsOneStep() async throws {
        let (workspace, item) = try await archivedThenMadeAgain()
        await pressRestore(item, in: workspace)
        XCTAssertNil(workspace.restoreProblem)
        XCTAssertEqual(text(dayOne), "then 1\n")

        let outcome: UndoOutcome = undo()
        XCTAssertTrue(isUndone(outcome), "\(outcome)")
        XCTAssertEqual(text(dayOne), "now 1\n", "the course that was there is back")
        XCTAssertTrue(archivedFileNames().contains(item.fileURL.lastPathComponent), "its archive is listed again")

        let again: UndoOutcome = redo()
        XCTAssertTrue(isRedone(again), "\(again)")
        XCTAssertEqual(text(dayOne), "then 1\n")
        XCTAssertFalse(archivedFileNames().contains(item.fileURL.lastPathComponent))
    }

    /// The trail names the copy made of the course that was there.
    func testTheTrailSaysWhereTheCourseThatWasThereWent() async throws {
        let (workspace, item) = try await archivedThenMadeAgain()
        await pressRestore(item, in: workspace)
        let copy: String = try XCTUnwrap(archivedFileNames().first)
        let line: String = WorkspaceModel.restoredFromArchivedTrailLine(
            item: item, landedIn: "ICS3U", archivedFirst: copy, coursesDirectoryURL: coursesURL
        )
        XCTAssertTrue(line.hasSuffix("; the course as it was is in Archived as \(copy)"), line)
        XCTAssertTrue(ActivityTrail.store.activityText(includingPrompts: true).contains(line), ActivityTrail.store.activityText(includingPrompts: true))
    }

    // MARK: - Tests: a section (ruling 213.1)

    func testEveryFromArchivedSectionCase() async throws {
        for row in try RestoreFromArchivedOverACourseTests.rows("fromArchivedSectionCases") {
            let name: String = try XCTUnwrap(row["name"] as? String)
            let courseListed: Bool = try XCTUnwrap(row["courseListed"] as? Bool, name)
            let sectionThere: Bool = try XCTUnwrap(row["sectionThere"] as? Bool, name)
            let canBePressed: Bool = try XCTUnwrap(row["canBePressed"] as? Bool, name)
            try await tearDown()
            try await setUp()
            try makeCourse(saying: "then")
            let workspace: WorkspaceModel = openWindow()
            try await remove(.section("ICS3U", 1), in: workspace)
            let item: ArchivedItem = try XCTUnwrap(workspace.archivedItems.first, name)
            if sectionThere {
                try makeCourse(saying: "now")
            }
            let leftOutThere: [String] = row["leftOutThere"] as? [String] ?? []
            for path in leftOutThere {
                try makeAFolderArchivesLeaveOut(path)
            }
            if !courseListed {
                try FileManager.default.removeItem(at: courseURL)
            }
            workspace.reloadCourses()

            XCTAssertEqual(!workspace.restoreFromArchivedWaits(item), canBePressed, name)
            XCTAssertEqual(workspace.isASectionWithoutItsCourse(item), row["says"] != nil, name)
            if !canBePressed {
                XCTAssertEqual(row["says"] as? String, "sectionNeedsItsCourse", name)
                workspace.restore(item)
                XCTAssertEqual(workspace.restoreProblem, RestoreWholeCourseWording.sectionNeedsItsCourse(course: "ICS3U"), name)
                XCTAssertTrue(archivedFileNames().contains(item.fileURL.lastPathComponent), name)
                continue
            }
            let moves: Bool = CourseRestorer.sectionToMoveToArchived(item, courses: workspace.courses) != nil
            XCTAssertEqual(moves ? "movesTheSectionToArchivedFirst" : "addsTheSection", row["does"] as? String, name)

            await pressRestore(item, in: workspace)

            XCTAssertNil(workspace.restoreProblem, name)
            XCTAssertEqual(text(dayOne), "then 1\n", name)
            XCTAssertEqual(workspace.selection, .section("ICS3U", 1), name)
            XCTAssertEqual(workspace.courses.first?.sectionNumbers, [1, 2], name)
            XCTAssertEqual(archivedFileNames().count, sectionThere ? 1 : 0, name)
            XCTAssertFalse(archivedFileNames().contains(item.fileURL.lastPathComponent), name)
            try checkWhatIsTold(in: workspace, key: row["tells"] as? String, leftOut: leftOutThere, name: name)
        }
    }

    /// A folder archives leave out, at `path` inside Section 1.
    func makeAFolderArchivesLeaveOut(_ path: String) throws {
        let file: URL = courseURL.appendingPathComponent("section1/" + path + "/HEAD")
        try FileManager.default.createDirectory(at: file.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data("mine\n".utf8).write(to: file)
    }

    /// The folders `ICS3U not in the archive ...` beside the backups.
    func keptFolders() throws -> [URL] {
        let backups: URL = coursesURL.appendingPathComponent("_backups/ICS3U", isDirectory: true)
        var found: [URL] = []
        for name in try FileManager.default.contentsOfDirectory(atPath: backups.path) {
            if name.hasPrefix("ICS3U not in the archive ") {
                found.append(backups.appendingPathComponent(name))
            }
        }
        return found
    }

    /// What the teacher is told after a section came back (ruling 217.2): the
    /// message the row names, with the kept folder for Show in Finder, or
    /// nothing at all.
    func checkWhatIsTold(in workspace: WorkspaceModel, key: String?, leftOut: [String], name: String) throws {
        let kept: [URL] = try keptFolders()
        guard let key else {
            XCTAssertNil(workspace.backupProblem, name)
            XCTAssertEqual(workspace.setAsideFoldersShown, [], name)
            XCTAssertEqual(kept, [], name)
            return
        }
        let wording: [String: Any] = try XCTUnwrap(try OneSectionRestoreContractTests.block()["wording"] as? [String: Any], name)
        XCTAssertEqual(kept.count, 1, name)
        let keptFolder: URL = try XCTUnwrap(kept.first, name)
        func filled(_ template: Any?) throws -> String {
            return try XCTUnwrap(template as? String, name)
                .replacingOccurrences(of: "{N}", with: "1")
                .replacingOccurrences(of: "{CODE}", with: "ICS3U")
                .replacingOccurrences(of: "{NAME}", with: leftOut.first ?? "")
                .replacingOccurrences(of: "{COUNT}", with: "\(leftOut.count)")
                .replacingOccurrences(of: "{KEPT}", with: keptFolder.lastPathComponent)
        }
        XCTAssertEqual(workspace.backupProblemTitle, try filled(wording["fromArchivedTitle"]), name)
        XCTAssertEqual(workspace.backupProblem, try filled(wording[key]), name)
        XCTAssertTrue(workspace.showsSetAsideFolderButton, name)
        var shown: [String] = []
        for folder in workspace.setAsideFoldersShown {
            shown.append(folder.standardizedFileURL.path)
        }
        XCTAssertEqual(shown, [keptFolder.standardizedFileURL.path], name)
        for path in leftOut {
            XCTAssertEqual(text(keptFolder.appendingPathComponent("section1/" + path + "/HEAD")), "mine\n", name)
        }
    }

    /// One step, and the other section is never touched.
    func testASectionRestoredOverIsOneStep() async throws {
        let (workspace, item) = try await sectionArchivedThenMadeAgain()
        let settings: String = text(courseURL.appendingPathComponent("course_config.json"))
        await pressRestore(item, in: workspace)
        XCTAssertNil(workspace.restoreProblem)
        XCTAssertEqual(text(dayOne), "then 1\n")
        XCTAssertEqual(text(courseURL.appendingPathComponent("section2/index.md")), "now 2\n")
        XCTAssertEqual(text(courseURL.appendingPathComponent("course_config.json")), settings, "the section list is as it was")

        let outcome: UndoOutcome = undo()
        XCTAssertTrue(isUndone(outcome), "\(outcome)")
        XCTAssertEqual(text(dayOne), "now 1\n")
        XCTAssertTrue(archivedFileNames().contains(item.fileURL.lastPathComponent), "its archive is listed again")

        let again: UndoOutcome = redo()
        XCTAssertTrue(isRedone(again), "\(again)")
        XCTAssertEqual(text(dayOne), "then 1\n")
        XCTAssertFalse(archivedFileNames().contains(item.fileURL.lastPathComponent))
    }

    /// A section holding a folder archives leave out: the folder is kept
    /// beside the backups, and the trail says so, after the line naming the
    /// copy made of the section. The alert is `testEveryFromArchivedSectionCase`'s.
    func testAFolderArchivesLeaveOutInTheReplacedSectionIsKeptAndOnTheTrail() async throws {
        let (workspace, item) = try await sectionArchivedThenMadeAgain()
        try makeAFolderArchivesLeaveOut(".git")

        await pressRestore(item, in: workspace)

        XCTAssertNil(workspace.restoreProblem)
        XCTAssertEqual(text(dayOne), "then 1\n")
        let folders: [URL] = try keptFolders()
        XCTAssertEqual(folders.count, 1, "\(folders)")
        let keptFolder: URL = try XCTUnwrap(folders.first)
        let kept: String = keptFolder.lastPathComponent
        XCTAssertEqual(text(keptFolder.appendingPathComponent("section1/.git/HEAD")), "mine\n")

        let copy: String = try XCTUnwrap(archivedFileNames().first)
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        let restoredLine: String = "ICS3U/1 · put the section back from \(item.fileURL.lastPathComponent), from Archived; "
            + "that archive is used up; the section as it was is in Archived as \(copy)"
        let keptLine: String = "ICS3U/1 · a one-section restore kept 1 folder backups leave out, from inside the section, "
            + "instead of removing it; it is in courses/_backups/ICS3U/\(kept)"
        let restoredAt: Range<String.Index> = try XCTUnwrap(trail.range(of: restoredLine), trail)
        let keptAt: Range<String.Index> = try XCTUnwrap(trail.range(of: keptLine), trail)
        XCTAssertLessThan(restoredAt.lowerBound, keptAt.lowerBound)
    }

    /// Nothing left out was there: the section's own line, and no other.
    func testASectionWithNothingLeftOutHasNoKeptLine() async throws {
        let (workspace, item) = try await sectionArchivedThenMadeAgain()
        await pressRestore(item, in: workspace)
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertTrue(trail.contains("put the section back from \(item.fileURL.lastPathComponent), from Archived"), trail)
        XCTAssertFalse(trail.contains("a one-section restore kept"), trail)
    }

    // MARK: - Tests: the list's prune

    /// A step never wholly made whose archive cannot go back to Archived:
    /// the archive stays where it is, never deleted, and the trail says so.
    /// Once it can be moved, the next prune puts it back.
    func testAnArchiveThatCannotGoBackIsNeverDeleted() async throws {
        let (workspace, item) = try await archivedThenMadeAgain()
        await pressRestore(item, in: workspace)
        XCTAssertNil(workspace.restoreProblem)
        var restoreStep: UndoStep? = nil
        var held: String? = nil
        for (_, record) in try UndoJournal(folderURL: listFolder).read().records {
            for op in record.step.ops {
                if let moved = UndoHeldByZip.archiveMoved(by: op) {
                    restoreStep = record.step
                    held = moved.to
                }
            }
        }
        let step: UndoStep = try XCTUnwrap(restoreStep)
        let heldURL: URL = root.appendingPathComponent(try XCTUnwrap(held))
        let archived: URL = item.fileURL.deletingLastPathComponent()
        XCTAssertTrue(FileManager.default.fileExists(atPath: heldURL.path))

        try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: archived.path)
        UndoHeldByZip.releaseZipsInTheHeldPlace(of: step, root: root, neverWhollyMade: true)
        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: archived.path)

        XCTAssertTrue(FileManager.default.fileExists(atPath: heldURL.path), "the archive was deleted")
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        let line: String = "ICS3U · recording a change met an error putting an archive back in Archived (restoreFromArchive): "
        XCTAssertTrue(trail.contains(line), trail)
        XCTAssertTrue(trail.contains(". The archive is left where it is."), trail)

        UndoHeldByZip.releaseZipsInTheHeldPlace(of: step, root: root, neverWhollyMade: true)
        XCTAssertFalse(FileManager.default.fileExists(atPath: heldURL.path))
        XCTAssertTrue(archivedFileNames().contains(item.fileURL.lastPathComponent), "its archive is listed again")
    }

    // MARK: - Tests: a course kept for reference (ruling 213.2)

    func testEveryFromArchivedReferenceCase() async throws {
        for row in try RestoreFromArchivedOverACourseTests.rows("fromArchivedReferenceCases") {
            let name: String = try XCTUnwrap(row["name"] as? String)
            let folder: String = try XCTUnwrap(row["folder"] as? String, name)
            let year: Int = try XCTUnwrap(row["schoolYear"] as? Int, name)
            let landsIn: String = try XCTUnwrap(row["inTheFolder"] as? String, name)
            try await tearDown()
            try await setUp()
            try makeCourse(folder, saying: "then", referenceYear: year)
            let workspace: WorkspaceModel = openWindow()
            try await remove(.course(folder), in: workspace)
            let item: ArchivedItem = try XCTUnwrap(workspace.archivedItems.first, name)
            let shelf: [[String: Any]] = try XCTUnwrap(row["onTheShelf"] as? [[String: Any]], name)
            for other in shelf {
                try makeCourse(
                    try XCTUnwrap(other["folder"] as? String, name), saying: "now", referenceYear: year,
                    copyNumber: other["copyNumber"] as? Int
                )
            }
            workspace.reloadCourses()

            await pressRestore(item, in: workspace)

            XCTAssertNil(workspace.restoreProblem, name)
            XCTAssertEqual(workspace.courses.count, shelf.count + 1, "both are kept: \(name)")
            var shownAs: String? = nil
            for course in workspace.courses where course.code == landsIn {
                shownAs = course.displayCode
                XCTAssertEqual(course.configuration.courseCode, "ICS3U", "the code itself never changes: \(name)")
            }
            XCTAssertEqual(shownAs, row["comesBackAs"] as? String, name)
            XCTAssertEqual(workspace.selection, .course(landsIn), name)
            XCTAssertEqual(text(coursesURL.appendingPathComponent(landsIn + "/section1/index.md")), "then 1\n", name)
            for other in shelf {
                let otherFolder: String = try XCTUnwrap(other["folder"] as? String)
                XCTAssertEqual(text(coursesURL.appendingPathComponent(otherFolder + "/section1/index.md")), "now 1\n", name)
            }
            XCTAssertEqual(archivedFileNames(), [], name)

            let outcome: UndoOutcome = undo()
            XCTAssertTrue(isUndone(outcome), "\(name): \(outcome)")
            XCTAssertFalse(FileManager.default.fileExists(atPath: coursesURL.appendingPathComponent(landsIn).path), name)
            XCTAssertEqual(archivedFileNames(), [item.fileURL.lastPathComponent], name)
            let again: UndoOutcome = redo()
            XCTAssertTrue(isRedone(again), "\(name): \(again)")
            let back: CourseConfiguration = try CourseConfiguration(
                contentsOf: coursesURL.appendingPathComponent(landsIn + "/course_config.json")
            )
            XCTAssertEqual(
                ReferenceCourseRule.shownName(ofCode: back.courseCode, copyNumber: back.referenceCopyNumber),
                row["comesBackAs"] as? String, name
            )
            XCTAssertEqual(archivedFileNames(), [], name)
        }
    }

    // MARK: - Tests: when Restore waits

    func testEveryFromArchivedWaitsCase() throws {
        for row in try RestoreFromArchivedOverACourseTests.rows("fromArchivedWaitsCases") {
            let name: String = try XCTUnwrap(row["name"] as? String)
            let given: [String: Any] = try XCTUnwrap(row["facts"] as? [String: Any], name)
            var facts: WholeCourseRestore.FromArchivedFacts = WholeCourseRestore.FromArchivedFacts()
            facts.busyHere = given["busyHere"] as? Bool ?? false
            facts.longChange = given["longChange"] as? Bool ?? false
            facts.undoing = given["undoing"] as? Bool ?? false
            facts.heldByASession = given["heldByASession"] as? Bool ?? false
            XCTAssertEqual(WholeCourseRestore.fromArchivedWaits(facts), row["waits"] as? Bool, name)
        }
    }

    /// The facts are read: a copy and a preview of the course grey Restore at
    /// the page and in the File menu, and it is live again afterwards.
    func testRestoreIsGreyWhileTheCourseIsAtWork() async throws {
        let (workspace, item) = try await archivedThenMadeAgain()
        XCTAssertFalse(workspace.restoreFromArchivedWaits(item))

        CourseActivity.beginCopy(folderPath: root.path, courseCode: "ICS3U", displayCode: "ICS3U")
        XCTAssertTrue(workspace.restoreFromArchivedWaits(item), "a copy")
        let asked: SubjectMenuRules.Situation = SubjectMenuRules.Situation().withArchivedRow(
            true, waits: workspace.restoreFromArchivedWaits(item)
        )
        XCTAssertFalse(SubjectMenuRules.enabledItems(asked).contains(.restoreFromArchive), "File > Restore from Archive")
        CourseActivity.endCopy(folderPath: root.path, courseCode: "ICS3U")
        XCTAssertFalse(workspace.restoreFromArchivedWaits(item))

        CourseActivity.beginPublish(folderPath: root.path, courseCode: "ICS3U", sectionNumber: 1)
        XCTAssertTrue(workspace.restoreFromArchivedWaits(item), "a deploy")
        CourseActivity.endPublish(folderPath: root.path, courseCode: "ICS3U", sectionNumber: 1)
        XCTAssertFalse(workspace.restoreFromArchivedWaits(item))
    }

    /// The archived row's right-click asks about the ARCHIVE, not only its
    /// course, so a section with no course has no Restore there (ruling 213.1).
    func testTheRowsMenuAsksAboutTheArchiveItself() throws {
        let sidebar: String = try AccessibilityNamesTests.source("Views/SidebarView.swift")
        XCTAssertFalse(sidebar.contains("restoreFromArchivedWaits(item.courseCode)"))
        XCTAssertEqual(sidebar.components(separatedBy: "restoreFromArchivedWaits(item)").count - 1, 2)
    }

    // MARK: - Tests: an earlier restore's leftovers (ruling 211.22)

    func testEveryTidyCase() async throws {
        for row in try RestoreFromArchivedOverACourseTests.rows("tidyCases") {
            let name: String = try XCTUnwrap(row["name"] as? String)
            let fixture: WholeCourseFixture = try WholeCourseFixture()
            defer { fixture.tearDown() }
            let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
            let leftBy: String = try XCTUnwrap(row["leftBy"] as? String, name)
            var owner: String = ProcessLiveness.leaseBody()
            var running: Process? = nil
            if leftBy == "aProgramThatIsGone" {
                owner = try StagedRestore.goneOwner()
            }
            if leftBy == "anotherRunningProgram" {
                let other: Process = Process()
                other.executableURL = URL(fileURLWithPath: "/bin/sleep")
                other.arguments = ["600"]
                try other.run()
                running = other
                owner = "\(other.processIdentifier)\nsleep\n\(ProcessLiveness.leaseMomentText(Date()))\n\n"
            }
            defer { running?.terminate() }
            _ = try StagedRestore.make(fixture, phase: .stopped, movesMade: 1, owner: owner)
            let shelf: URL = fixture.coursesDirectoryURL.appendingPathComponent("_backups/ICS3U")
            try FileManager.default.createDirectory(at: shelf, withIntermediateDirectories: true)
            let filesCanBeMoved: Bool = try XCTUnwrap(row["filesCanBeMoved"] as? Bool, name)
            if !filesCanBeMoved {
                try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: shelf.path)
            }
            defer {
                try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: shelf.path)
            }
            let goesAhead: Bool = try XCTUnwrap(row["restoreGoesAhead"] as? Bool, name)
            let page: URL = fixture.courseURL.appendingPathComponent("section1/All Classes/Unit 1, Day 1.md")

            await workspace.restoreBackup(try WholeCourseRestoreDoorTests.backup(fixture))

            XCTAssertEqual(text(page), goesAhead ? "BACKUP class\n" : "LIVE class\n", name)
            if goesAhead {
                XCTAssertNil(workspace.restoreNotTidied, name)
                XCTAssertNil(workspace.backupProblem, "nothing is said: \(name)")
                continue
            }
            if leftBy == "anotherRunningProgram" {
                XCTAssertNil(workspace.restoreNotTidied, name)
                XCTAssertEqual(workspace.backupProblem, RestoreWholeCourseWording.anotherRestoreUnderWay(course: "ICS3U"), name)
                continue
            }
            XCTAssertEqual(workspace.restoreNotTidied, .backup(try WholeCourseRestoreDoorTests.backup(fixture)), name)
            XCTAssertNil(workspace.backupProblem, "the sheet, and nothing else: \(name)")

            // Try Again, once the files can be moved: the same Restore.
            try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: shelf.path)
            workspace.tryTheRestoreAgain()
            XCTAssertNil(workspace.restoreNotTidied, "the sheet is closed")
            let end: Date = Date(timeIntervalSinceNow: 20)
            while text(page) != "BACKUP class\n" && Date() < end {
                try await Task.sleep(for: .milliseconds(50))
            }
            XCTAssertEqual(text(page), "BACKUP class\n", "Try Again restored it")
            while workspace.isBeingRestored("ICS3U") && Date() < end {
                try await Task.sleep(for: .milliseconds(50))
            }
        }
    }

    // MARK: - Tests: what a restore kept (ruling 211.21)

    /// The restored alert carries the kept folder, so Show in Finder stands
    /// beside OK.
    func testTheRestoredAlertShowsTheKeptFolder() async throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        try FileManager.default.removeItem(at: fixture.courseURL.appendingPathComponent("course_config.json"))
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)

        await workspace.restoreBackup(try WholeCourseRestoreDoorTests.backup(fixture))

        XCTAssertEqual(workspace.backupProblemTitle, "ICS3U is restored.")
        XCTAssertTrue(workspace.showsSetAsideFolderButton)
        XCTAssertEqual(workspace.setAsideFoldersShown.count, 1)
        let folder: URL = try XCTUnwrap(workspace.setAsideFoldersShown.first)
        XCTAssertTrue(RestoreSwap.itemExists(at: folder), folder.path)
        XCTAssertTrue(folder.lastPathComponent.hasPrefix("ICS3U as it was before restoring again "), folder.path)
    }

    // MARK: - Tests: where a moved zip is

    func testEveryZipPlaceCase() throws {
        let undo: [String: Any] = try XCTUnwrap(
            try RestoreFromArchivedOverACourseTests.contract("shared-rules.json")["undo"] as? [String: Any]
        )
        let places: [String: String] = [
            "from": "courses/_backups/ICS3U/ICS3U_2026-12-24_080000.zip",
            "to": UndoHeldByZip.heldPlace + "/ICS3U_2026-12-24_080000.zip",
        ]
        let from: String = try XCTUnwrap(places["from"])
        let to: String = try XCTUnwrap(places["to"])
        for row in try XCTUnwrap(undo["replaceContentsZipPlaceCases"] as? [[String: Any]]) {
            let name: String = try XCTUnwrap(row["name"] as? String)
            for place in places.values {
                let url: URL = root.appendingPathComponent(place)
                try? FileManager.default.removeItem(at: url)
                try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
            }
            for key in try XCTUnwrap(row["zipIsAt"] as? [String], name) {
                try Data("zip".utf8).write(to: root.appendingPathComponent(try XCTUnwrap(places[key], name)))
            }
            let sha: String = UndoHash.sha256(of: Data("zip".utf8))
            let step: UndoStep = UndoStep(
                seq: 1, madeAt: "2026-12-24T13:00:00Z", action: nil, madeBy: "menu", workingFolder: nil, course: "ICS3U",
                section: nil, actionClass: "A", holds: "course", ops: [UndoOp.moveFile(from: from, to: to, sha: sha)]
            )
            let place: String = UndoReplaceContents.zipPlaceNow(to, root: root, in: step)
            let isThere: Bool = FileManager.default.fileExists(atPath: root.appendingPathComponent(place).path)
            var expected: String? = nil
            if let key = row["place"] as? String {
                expected = places[key]
            }
            XCTAssertEqual(isThere ? place : nil, expected, name)
        }
    }
}
