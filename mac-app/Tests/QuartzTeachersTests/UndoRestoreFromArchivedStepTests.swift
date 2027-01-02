import XCTest
@testable import QuartzTeachers

/// u7-4 of #899: Restore for an archived course or section is ONE step.
/// The folder made from the archive is a `createTree` held by that archive
/// (u7-2's `heldBy`), the archive is moved to u7-2's hidden held place
/// (`UndoHeldByZip.heldPlace`) rather than deleted, and the shelf's record
/// (a course) or the settings' section list (a section) goes in the same
/// step, all or none. Undo takes the folder out again and puts the archive
/// back in Archived, unchanged; Redo restores it again; the held archive is
/// deleted for good only when the step leaves the list.
///
/// Every test runs the door LIVE (`JournaledStep.modeOverride`), as U7
/// will, with the list in a folder of its own.
@MainActor
final class UndoRestoreFromArchivedStepTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = FileManager.default.temporaryDirectory

    var listFolder: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore = ActivityTrail.store

    static let settingsText: String = "{\n    \"course_name\": \"A Course\",\n    \"course_code\": \"ICS3U\",\n"
        + "    \"section_numbers\": [1, 2],\n    \"num_sections\": 2\n}\n"

    // MARK: - Computed properties

    var coursesURL: URL {
        return root.appendingPathComponent("courses", isDirectory: true)
    }

    var courseURL: URL {
        return coursesURL.appendingPathComponent("ICS3U", isDirectory: true)
    }

    var backupsURL: URL {
        return coursesURL.appendingPathComponent("_backups/ICS3U", isDirectory: true)
    }

    var heldPlaceURL: URL {
        return root.appendingPathComponent(UndoHeldByZip.heldPlace, isDirectory: true)
    }

    // MARK: - Setting up

    override func setUp() async throws {
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-restore-archived-\(UUID().uuidString)", isDirectory: true)
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-restore-archived-list-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: coursesURL, withIntermediateDirectories: true)
        UndoJournalLocation.folderOverride = listFolder
        previousTrail = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent("trail"))
        BuildOutputLocation.buildsRootOverride = root.appendingPathComponent("builds")
        ScheduledDeploy.launchAgentsDirectoryOverride = root.appendingPathComponent("LaunchAgents")
        ScheduledDeploy.scheduledScriptsDirectoryOverride = root.appendingPathComponent("scheduled")
        try FileManager.default.createDirectory(at: root.appendingPathComponent("LaunchAgents"), withIntermediateDirectories: true)
        try FileManager.default.createDirectory(at: root.appendingPathComponent("scheduled"), withIntermediateDirectories: true)
    }

    override func tearDown() async throws {
        UndoKillPoints.hook = nil
        ActivityTrail.store = previousTrail
        CourseActivity.reset()
        UndoJournalLocation.folderOverride = nil
        BuildOutputLocation.buildsRootOverride = nil
        ScheduledDeploy.launchAgentsDirectoryOverride = nil
        ScheduledDeploy.scheduledScriptsDirectoryOverride = nil
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - The fixture

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    /// ICS3U with two sections, a page in each, and the teacher's settings.
    func makeCourse() throws -> Course {
        for section in [1, 2] {
            let folder: URL = courseURL.appendingPathComponent("section\(section)/All Classes")
            try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            try Data("---\ntitle: Unit 1, Day \(section)\n---\nBody \(section).\n".utf8)
                .write(to: folder.appendingPathComponent("Unit 1, Day \(section).md"))
        }
        let configURL: URL = courseURL.appendingPathComponent("course_config.json")
        try Data(UndoRestoreFromArchivedStepTests.settingsText.utf8).write(to: configURL)
        return loadCourse()
    }

    func loadCourse() -> Course {
        let configURL: URL = courseURL.appendingPathComponent("course_config.json")
        let configuration: CourseConfiguration = (try? CourseConfiguration(contentsOf: configURL))
            ?? CourseConfiguration(values: [:], lastSavedData: Data())
        return Course(code: "ICS3U", directoryURL: courseURL, configuration: configuration)
    }

    /// Forgets every step: the archive the fixture made stays, and the
    /// restore is the only step on the list.
    func emptyTheList() throws {
        try? FileManager.default.removeItem(at: listFolder)
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-restore-archived-list-\(UUID().uuidString)", isDirectory: true)
        UndoJournalLocation.folderOverride = listFolder
    }

    /// The course archived and removed, as Remove Course leaves it; the
    /// list emptied. Gives the archived item the Archived list shows.
    func archiveTheCourse() async throws -> ArchivedItem {
        let course: Course = try makeCourse()
        try await CourseArchiver.archiveAndRemoveCourse(course, coursesDirectoryURL: coursesURL)
        try emptyTheList()
        return try XCTUnwrap(archivedItems().first)
    }

    /// Section 2 archived and removed, as Remove Section leaves it; the
    /// list emptied.
    func archiveSectionTwo() async throws -> ArchivedItem {
        let course: Course = try makeCourse()
        try await CourseArchiver.archiveAndRemoveSection(2, from: course, coursesDirectoryURL: coursesURL)
        try emptyTheList()
        return try XCTUnwrap(archivedItems().first)
    }

    /// The shelf still holding ICS3U in a made group: the restore's arrival
    /// files it by its school year again, in the same step.
    func shelveTheCourse() throws {
        let arrangement: ReferenceShelf.Arrangement = ReferenceShelf.Arrangement(
            groups: [ReferenceShelf.MadeGroup(id: "g-0000abcd", name: "Last year")],
            placements: ["ICS3U": "g-0000abcd"]
        )
        let fileURL: URL = ReferenceShelfStore.fileURL(inCoursesDirectory: coursesURL)
        try FileManager.default.createDirectory(at: fileURL.deletingLastPathComponent(), withIntermediateDirectories: true)
        try ReferenceShelf.encoded(arrangement).write(to: fileURL)
    }

    func placementOfTheCourse() -> String? {
        return ReferenceShelfStore.read(inCoursesDirectory: coursesURL).arrangement.placements["ICS3U"]
    }

    func archivedItems() -> [ArchivedItem] {
        return WorkspaceModel.findArchivedItems(in: coursesURL)
    }

    func archives() -> [String] {
        var names: [String] = []
        for name in (try? FileManager.default.contentsOfDirectory(atPath: backupsURL.path)) ?? [] where name.hasSuffix(".zip") {
            names.append(name)
        }
        return names
    }

    func heldZips() -> [String] {
        var names: [String] = []
        for name in (try? FileManager.default.contentsOfDirectory(atPath: heldPlaceURL.path)) ?? [] where name.hasSuffix(".zip") {
            names.append(name)
        }
        return names
    }

    /// Every file of the course, by its path inside the course, with its bytes.
    func snapshotOfTheCourse() -> [String: Data] {
        var files: [String: Data] = [:]
        let base: String = "/courses/ICS3U/"
        guard let walker = FileManager.default.enumerator(at: courseURL, includingPropertiesForKeys: nil) else {
            return files
        }
        for case let url as URL in walker {
            if url.lastPathComponent == ".DS_Store" {
                continue
            }
            if let data = try? Data(contentsOf: url), !url.hasDirectoryPath,
               let inside = url.path.components(separatedBy: base).last {
                files[inside] = data
            }
        }
        return files
    }

    func steps() throws -> [UndoStepRecord] {
        var records: [UndoStepRecord] = []
        for (_, record) in try journal().read().records {
            records.append(record)
        }
        return records
    }

    func op(ofKind kind: String, in record: UndoStepRecord) -> UndoOp? {
        for op in record.step.ops where op.kind == kind {
            return op
        }
        return nil
    }

    func restore(_ item: ArchivedItem) async throws {
        try await CourseRestorer.restore(item, coursesDirectoryURL: coursesURL, courses: [loadCourse()])
    }

    func undo() -> UndoOutcome {
        let workingRoot: URL = root
        return journal().undoNewest(resolveRoot: { _ in workingRoot }, places: UndoMemoryPlaces())
    }

    func redo() -> UndoOutcome {
        let workingRoot: URL = root
        return journal().redoNewest(resolveRoot: { _ in workingRoot }, places: UndoMemoryPlaces())
    }

    func recover() throws {
        let workingRoot: URL = root
        try journal().withLock { writer in
            _ = UndoRecovery.run(writer, resolveRoot: { _ in workingRoot })
        }
    }

    func bytes(of url: URL) -> Data? {
        return try? Data(contentsOf: url)
    }

    // MARK: - Tests: a whole course

    /// (1) ONE step: the course a `createTree` held by its archive in the
    /// held place, the archive's move there, and the shelf's record.
    func testRestoreIsOneStepHeldByItsArchive() async throws {
        let item: ArchivedItem = try await archiveTheCourse()
        let archiveName: String = item.fileURL.lastPathComponent
        try shelveTheCourse()
        try await restore(item)
        XCTAssertNil(placementOfTheCourse(), "filed by its school year")
        XCTAssertTrue(FileManager.default.fileExists(atPath: courseURL.appendingPathComponent("course_config.json").path))
        XCTAssertEqual(archives(), [], "the archive is no longer in Archived")
        XCTAssertEqual(archivedItems().count, 0, "the held archive is not listed")
        XCTAssertEqual(heldZips(), [archiveName], "the archive is held, not deleted")

        let records: [UndoStepRecord] = try steps()
        XCTAssertEqual(records.count, 1, "one step for the whole restore")
        let record: UndoStepRecord = try XCTUnwrap(records.first)
        XCTAssertEqual(record.phase, .done)
        XCTAssertEqual(record.step.action?.key, "restoreFromArchive")
        XCTAssertEqual(record.step.course, "ICS3U")
        let made: UndoOp = try XCTUnwrap(op(ofKind: "createTree", in: record))
        XCTAssertEqual(made.path, "courses/ICS3U")
        XCTAssertEqual(made.heldBy?.zip, UndoHeldByZip.heldPlace + "/" + archiveName)
        XCTAssertEqual(made.heldBy?.inZip, "ICS3U")
        let moved: UndoOp = try XCTUnwrap(op(ofKind: "move", in: record))
        XCTAssertEqual(moved.from, "courses/_backups/ICS3U/" + archiveName)
        XCTAssertEqual(moved.to, UndoHeldByZip.heldPlace + "/" + archiveName)
        var shelfOps: Int = 0
        for op in record.step.ops where op.path == "courses/.internal/reference-shelf.json" {
            shelfOps += 1
        }
        XCTAssertGreaterThan(shelfOps, 0, "the shelf's record is in the step")
    }

    /// (2) Undo takes the course out and puts the archive back in
    /// Archived byte for byte, listed again.
    func testUndoTakesTheCourseOutAndPutsTheArchiveBack() async throws {
        let item: ArchivedItem = try await archiveTheCourse()
        let archiveBytes: Data? = bytes(of: item.fileURL)
        try shelveTheCourse()
        try await restore(item)
        XCTAssertEqual(undo(), .undone(seq: 1))
        XCTAssertFalse(FileManager.default.fileExists(atPath: courseURL.path), "the course is gone")
        XCTAssertEqual(placementOfTheCourse(), "g-0000abcd", "the shelf as it was")
        XCTAssertEqual(bytes(of: item.fileURL), archiveBytes, "the archive is back byte for byte")
        XCTAssertEqual(archivedItems().count, 1, "and listed in Archived")
        XCTAssertEqual(heldZips(), [])
    }

    /// (3) Redo restores it again, from the archive it moves back to the
    /// held place.
    func testRedoRestoresItAgain() async throws {
        let item: ArchivedItem = try await archiveTheCourse()
        try await restore(item)
        let restored: [String: Data] = snapshotOfTheCourse()
        XCTAssertEqual(undo(), .undone(seq: 1))
        XCTAssertEqual(redo(), .redone(seq: 1))
        XCTAssertEqual(snapshotOfTheCourse(), restored, "the course is back byte for byte")
        XCTAssertEqual(archives(), [])
        XCTAssertEqual(heldZips(), [item.fileURL.lastPathComponent])
    }

    // MARK: - Tests: a section

    /// (4) A section's archive the same: the section a `createTree` held by
    /// its archive, the settings' section list in the step, the archive
    /// held; Undo and Redo as for a course.
    func testASectionIsOneStepAndUndoesAndRedoes() async throws {
        let item: ArchivedItem = try await archiveSectionTwo()
        let archiveBytes: Data? = bytes(of: item.fileURL)
        let sectionURL: URL = courseURL.appendingPathComponent("section2")
        try await restore(item)
        XCTAssertTrue(FileManager.default.fileExists(atPath: sectionURL.appendingPathComponent("All Classes").path))
        XCTAssertEqual(loadCourse().sectionNumbers, [1, 2])
        XCTAssertEqual(archives(), [])

        let records: [UndoStepRecord] = try steps()
        XCTAssertEqual(records.count, 1, "one step for the whole restore")
        let record: UndoStepRecord = try XCTUnwrap(records.first)
        XCTAssertEqual(record.step.section, 2)
        let made: UndoOp = try XCTUnwrap(op(ofKind: "createTree", in: record))
        XCTAssertEqual(made.path, "courses/ICS3U/section2")
        XCTAssertEqual(made.heldBy?.inZip, "section2")
        XCTAssertNotNil(op(ofKind: "editJSON", in: record), "the section list is in the step")
        XCTAssertNotNil(op(ofKind: "move", in: record), "the archive's move is in the step")

        XCTAssertEqual(undo(), .undone(seq: 1))
        XCTAssertFalse(FileManager.default.fileExists(atPath: sectionURL.path))
        XCTAssertEqual(loadCourse().sectionNumbers, [1])
        XCTAssertEqual(bytes(of: item.fileURL), archiveBytes)
        XCTAssertEqual(redo(), .redone(seq: 1))
        XCTAssertTrue(FileManager.default.fileExists(atPath: sectionURL.path))
        XCTAssertEqual(loadCourse().sectionNumbers, [1, 2])
        XCTAssertEqual(archives(), [])
    }

    // MARK: - Tests: a kill, the prune, a page edited since

    /// (5) Killed part way through the step: the restore's own settle and
    /// the list's recovery agree, nothing half there: either the course is
    /// whole and its archive held, or the course is absent and its archive
    /// in Archived.
    func testKilledMidStepIsAllOrNone() async throws {
        let item: ArchivedItem = try await archiveTheCourse()
        let archiveBytes: Data? = bytes(of: item.fileURL)
        UndoKillPoints.hook = { point in point == .beforeApplied }
        await assertThrowsWhenAwaited({ try await restore(item) })
        UndoKillPoints.hook = nil
        WholeCourseRestore.settleUnfinishedRestores(in: coursesURL)
        try recover()
        let courseIsThere: Bool = FileManager.default.fileExists(atPath: courseURL.path)
        if courseIsThere {
            XCTAssertTrue(FileManager.default.fileExists(atPath: courseURL.appendingPathComponent("section2/All Classes").path))
            XCTAssertEqual(heldZips(), [item.fileURL.lastPathComponent])
            XCTAssertEqual(archives(), [])
        } else {
            XCTAssertEqual(bytes(of: item.fileURL), archiveBytes, "the archive is back in Archived")
            XCTAssertEqual(heldZips(), [])
        }
        var leftBeside: [String] = []
        for name in (try? FileManager.default.contentsOfDirectory(atPath: coursesURL.path)) ?? [] where name.hasPrefix(".ICS3U") {
            leftBeside.append(name)
        }
        XCTAssertEqual(leftBeside, [], "nothing staged is left beside the course")
    }

    /// (6) The held archive is deleted for good only once the step leaves
    /// the list, never while it is on it.
    func testTheHeldArchiveGoesOnlyWhenTheStepLeavesTheList() async throws {
        let item: ArchivedItem = try await archiveTheCourse()
        try await restore(item)
        let workingRoot: URL = root
        try journal().withLock { writer in
            UndoPruning.releaseUnneededHolds(writer, resolveRoot: { _ in workingRoot })
        }
        XCTAssertEqual(heldZips(), [item.fileURL.lastPathComponent], "kept while the step is on the list")
        try journal().withLock { writer in
            try writer.append(UndoEventLine(seq: 1, event: .pruned, reason: "tooMany"))
        }
        try journal().withLock { writer in
            UndoPruning.releaseUnneededHolds(writer, resolveRoot: { _ in workingRoot })
        }
        XCTAssertEqual(heldZips(), [], "deleted once the step has left the list")
    }

    /// (7) A page edited in the restored course after the restore: Undo is
    /// greyed (content made since), by the check the Edit menu reads
    /// (`UndoMadeFolderCheck`), so it is never chosen; the archive stays
    /// held.
    func testAPageEditedSinceGreysUndo() async throws {
        let item: ArchivedItem = try await archiveTheCourse()
        try await restore(item)
        let workingRoot: URL = root
        XCTAssertEqual(
            UndoMadeFolderCheck.answers(in: journal(), resolveRoot: { _ in workingRoot }),
            [UndoMadeFolderCheck.OpAnswer(path: "courses/ICS3U", answer: .nothingMadeSince)],
            "offered while the course is as restored"
        )
        let page: URL = courseURL.appendingPathComponent("section1/All Classes/Unit 1, Day 1.md")
        try Data("---\ntitle: Unit 1, Day 1\n---\nEdited since.\n".utf8).write(to: page)
        XCTAssertEqual(
            UndoMadeFolderCheck.answers(in: journal(), resolveRoot: { _ in workingRoot }),
            [UndoMadeFolderCheck.OpAnswer(path: "courses/ICS3U", answer: .contentMadeSince)],
            "greyed: Undo would remove the edit"
        )
        XCTAssertEqual(heldZips(), [item.fileURL.lastPathComponent], "the archive stays held")
    }

    // MARK: - Tests: what the whole-course restore did before u7-4 (review of u7-4-fix)

    /// The trail's line for a whole-course restore from `archiveName` that
    /// did not go ahead, in `WholeCourseRestore.noteDidNotGoAhead`'s words.
    func leftAsItWasLine(_ archiveName: String, _ why: WholeCourseRestore.DidNotGoAhead) -> String {
        return "a whole-course restore from " + archiveName
            + " did not go ahead, and the course was left as it was: " + why.rawValue
    }

    func trailText() -> String {
        return ActivityTrail.store.activityText(includingPrompts: true)
    }

    /// The hidden staging folders an unpack leaves beside the courses.
    func stagingFolders() -> [String] {
        var names: [String] = []
        for name in (try? FileManager.default.contentsOfDirectory(atPath: coursesURL.path)) ?? [] {
            if name.hasPrefix(".ICS3U.plantoir-restore-") {
                names.append(name)
            }
        }
        return names
    }

    /// A restore that did not go ahead left everything as it was: the
    /// archive in Archived, no course, nothing staged, nothing held, no step.
    func assertLeftAsItWas(_ archiveName: String, file: StaticString = #filePath, line: UInt = #line) throws {
        XCTAssertEqual(archives(), [archiveName], "the archive is still in Archived", file: file, line: line)
        XCTAssertEqual(archivedItems().count, 1, "and listed", file: file, line: line)
        XCTAssertFalse(FileManager.default.fileExists(atPath: courseURL.path), "no course folder", file: file, line: line)
        XCTAssertEqual(stagingFolders(), [], "nothing staged is left", file: file, line: line)
        let held: [String] = (try? FileManager.default.contentsOfDirectory(atPath: heldPlaceURL.path)) ?? []
        XCTAssertEqual(held, [], "nothing in the held place", file: file, line: line)
        XCTAssertEqual(try steps().count, 0, "no step on the list", file: file, line: line)
    }

    /// (8) Settings inside the archive that cannot be read: refused with
    /// nothing moved, and the trail says so (`course restore left as it
    /// was`, #909 I4), as `WholeCourseRestore.noteLeftAsItWas` wrote it.
    func testUnreadableSettingsLeaveTheLineAndEverythingAsItWas() async throws {
        let item: ArchivedItem = try await archiveTheCourse()
        let archiveName: String = item.fileURL.lastPathComponent
        try WholeCourseRestoreDoorTests.replaceInsideZip(item.fileURL, entry: "ICS3U/course_config.json", with: "not settings")
        await assertThrowsWhenAwaited({ try await restore(item) }, check: { error in
            XCTAssertEqual(error.localizedDescription, CourseRestorer.Problem.backupSettingsUnreadable("ICS3U").localizedDescription)
        })
        try assertLeftAsItWas(archiveName)
        XCTAssertTrue(trailText().contains(leftAsItWasLine(archiveName, .unreadable)), trailText())
    }

    /// (9) An archive filed under ICS3U whose one folder is another course:
    /// the different-course check refuses it on the Archived path, with
    /// the archive's own sentence and the trail's line.
    func testAnArchiveOfAnotherCourseIsRefused() async throws {
        let other: URL = root.appendingPathComponent("other", isDirectory: true)
        let otherCourse: URL = other.appendingPathComponent("HIST2O/section1", isDirectory: true)
        try FileManager.default.createDirectory(at: otherCourse, withIntermediateDirectories: true)
        try Data("{\n    \"course_name\": \"History\",\n    \"course_code\": \"HIST2O\"\n}\n".utf8)
            .write(to: other.appendingPathComponent("HIST2O/course_config.json"))
        try FileManager.default.createDirectory(at: backupsURL, withIntermediateDirectories: true)
        let archiveName: String = "ICS3U_" + ArchiveStamp.text(for: Date()) + ".zip"
        let archiveURL: URL = backupsURL.appendingPathComponent(archiveName)
        try WholeCourseRestoreDoorTests.runZip(["-r", "-q", "-X", archiveURL.path, "HIST2O"], in: other)
        let item: ArchivedItem = try XCTUnwrap(ArchivedItem.from(fileURL: archiveURL, courseCode: "ICS3U"))
        await assertThrowsWhenAwaited({ try await restore(item) }, check: { error in
            XCTAssertEqual(error.localizedDescription, CourseRestorer.Problem.backupHoldsNoCopy("ICS3U").localizedDescription)
        })
        try assertLeftAsItWas(archiveName)
        XCTAssertTrue(trailText().contains(leftAsItWasLine(archiveName, .unreadable)), trailText())
    }

    /// (10) The course's built sites go with the restore, so a later Undo
    /// leaves no built site of a course that is not there (`justBeforeTheSwap`
    /// threw them away before u7-4).
    func testTheCoursesBuiltSitesAreThrownAway() async throws {
        let item: ArchivedItem = try await archiveTheCourse()
        let builtSite: URL = BuildOutputLocation.buildFolder(forWorkingFolder: root, courseCode: "ICS3U")
            .appendingPathComponent("section1/index.html")
        try FileManager.default.createDirectory(at: builtSite.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data("<html>old</html>".utf8).write(to: builtSite)
        try await restore(item)
        XCTAssertFalse(FileManager.default.fileExists(atPath: builtSite.path), "the old built site is thrown away")
        XCTAssertEqual(undo(), .undone(seq: 1))
        XCTAssertFalse(FileManager.default.fileExists(atPath: builtSite.path), "no built site without its course")
    }

    /// (11) The unit-word rename's record goes with the pages it described,
    /// as `WholeCourseRestore.afterTheCommit` cleared it before u7-4.
    func testTheRenameRecordIsCleared() async throws {
        let item: ArchivedItem = try await archiveTheCourse()
        let record: URL = UnitWordRenamer.renameMarkerURL(courseDirectory: courseURL)
        try FileManager.default.createDirectory(at: record.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data("{}".utf8).write(to: record)
        try await restore(item)
        XCTAssertFalse(FileManager.default.fileExists(atPath: record.path), "the rename record is cleared")
    }

    /// (12) Another restore of the same course holds it (`RestoreSwap.holdTheCourse`):
    /// refused, nothing moved, and the trail's line, as before u7-4.
    func testAnotherRestoreOfTheCourseRefusesThisOne() async throws {
        let item: ArchivedItem = try await archiveTheCourse()
        let archiveName: String = item.fileURL.lastPathComponent
        let hold: RestoreSwap.CourseHold = RestoreSwap.holdTheCourse("ICS3U", coursesDirectoryURL: coursesURL)
        defer { RestoreSwap.letGo(hold) }
        await assertThrowsWhenAwaited({ try await restore(item) }, check: { error in
            XCTAssertEqual(
                error.localizedDescription,
                CourseRestorer.Problem.refused(RestoreWholeCourseWording.anotherRestoreUnderWay(course: "ICS3U")).localizedDescription
            )
        })
        try assertLeftAsItWas(archiveName)
        let line: String = leftAsItWasLine(archiveName, .anotherRestore)
            + ", asked " + WholeCourseRestore.AskedWhen.whenItBegan.rawValue
        XCTAssertTrue(trailText().contains(line), trailText())
    }

    // MARK: - Tests: a busy list, a killed unpack (review of u7-4-fix2)

    /// Holds the list's lock through a second open of its lock file, as
    /// another process holding it does (`flock` belongs to the open file).
    /// Returns the descriptor; closing it lets the lock go.
    func holdTheListsLock() throws -> Int32 {
        try FileManager.default.createDirectory(at: listFolder, withIntermediateDirectories: true)
        let lockURL: URL = journal().lockFileURL
        let descriptor: Int32 = open(lockURL.path, O_RDWR | O_CREAT | O_CLOEXEC, 0o644)
        XCTAssertGreaterThanOrEqual(descriptor, 0)
        XCTAssertEqual(flock(descriptor, LOCK_EX | LOCK_NB), 0, "the test holds the list's lock")
        return descriptor
    }

    /// (13) The list busy with another change: the whole course is left as
    /// it was, and the teacher reads Round 15's two paragraphs
    /// (`undo.wording.refusedForAnotherChange.restoreCourse`), never Cocoa's
    /// "couldn't be saved" nor "a file could not be moved"; the trail's line
    /// is ruling 3's (#899 u7-22).
    func testABusyListLeavesTheCourseAsItWasInRoundFifteensSentence() async throws {
        let item: ArchivedItem = try await archiveTheCourse()
        let archiveName: String = item.fileURL.lastPathComponent
        let descriptor: Int32 = try holdTheListsLock()
        defer { close(descriptor) }
        await assertThrowsWhenAwaited({ try await restore(item) }, check: { error in
            let expected: String = RefusedForAnotherChange.said(RefusedForAnotherChange.restoreCourse(course: "ICS3U", listIsBusy: true))
            XCTAssertEqual((error as? CourseRestorer.Problem)?.wordsForRestoreFromArchived, expected)
            XCTAssertEqual(error.localizedDescription, expected)
        })
        try assertLeftAsItWas(archiveName)
        XCTAssertTrue(trailText().contains(RefusedForAnotherChange.restoreCourseTrailLine(course: "ICS3U", listIsBusy: true)), trailText())
        XCTAssertFalse(trailText().contains(leftAsItWasLine(archiveName, .aMoveFailed)), trailText())
    }

    /// (14) The same for a section: Round 15's two paragraphs
    /// (`refusedForAnotherChange.restoreSection`) and Round 18's trail line,
    /// the section not made, the settings and the archive as they were.
    func testABusyListLeavesTheSectionAsItWasInRoundFifteensSentence() async throws {
        let item: ArchivedItem = try await archiveSectionTwo()
        let archiveName: String = item.fileURL.lastPathComponent
        let descriptor: Int32 = try holdTheListsLock()
        defer { close(descriptor) }
        await assertThrowsWhenAwaited({ try await restore(item) }, check: { error in
            let expected: String = RefusedForAnotherChange.said(RefusedForAnotherChange.restoreSection(section: 2, course: "ICS3U", listIsBusy: true))
            XCTAssertEqual((error as? CourseRestorer.Problem)?.wordsForRestoreFromArchived, expected)
        })
        XCTAssertTrue(
            trailText().contains(RefusedForAnotherChange.restoreSectionTrailLine(section: 2, course: "ICS3U", listIsBusy: true)), trailText()
        )
        XCTAssertFalse(FileManager.default.fileExists(atPath: courseURL.appendingPathComponent("section2").path))
        XCTAssertEqual(loadCourse().sectionNumbers, [1])
        XCTAssertEqual(archives(), [archiveName])
        XCTAssertEqual(heldZips(), [])
        XCTAssertEqual(stagingFolders(), [])
    }

    /// (15) An Undo list that cannot be written (not held: a full disk, a
    /// list folder that cannot take a file): the whole course is left as it
    /// was and the teacher reads what every other action says when the list
    /// cannot take a step, never that another change was still being made;
    /// the trail says nothing was changed. MUST FAIL with `make()`'s "could
    /// not record" sent to the busy reason.
    func testAnUnwritableListLeavesTheCourseAsItWasInTheListsOwnLine() async throws {
        let item: ArchivedItem = try await archiveTheCourse()
        let archiveName: String = item.fileURL.lastPathComponent
        let previousHook: (@Sendable (String, String, Int?, UndoUnrecordedChange, String) -> Void)? = UndoTrailHook.couldNotRecordLine
        let changes: UndoSeam<[UndoUnrecordedChange]> = UndoSeam([])
        UndoTrailHook.couldNotRecordLine = { (_: String, _: String, _: Int?, change: UndoUnrecordedChange, _: String) in
            changes.change { (all: inout [UndoUnrecordedChange]) -> Void in
                all.append(change)
            }
        }
        defer { UndoTrailHook.couldNotRecordLine = previousHook }
        try? FileManager.default.removeItem(at: listFolder)
        try Data("not a folder".utf8).write(to: listFolder)
        await assertThrowsWhenAwaited({ try await restore(item) }, check: { error in
            XCTAssertFalse(error.localizedDescription.contains(RestoreSwap.listBusyReason), error.localizedDescription)
            XCTAssertEqual(error.localizedDescription, JournaledStepError.couldNotRecordTheStep.localizedDescription)
        })
        try FileManager.default.removeItem(at: listFolder)
        try assertLeftAsItWas(archiveName)
        XCTAssertEqual(changes.value, [.nothingWasChanged], "the trail says nothing was changed")
    }

    /// Every staging folder a restore has in `courses/.internal/restoring`.
    func restoringFolders() -> [String] {
        return UndoRestoreFromArchivedStepTests.restoringFolders(in: coursesURL)
    }

    /// The same, for a hook that may not reach the test itself (#1094).
    nonisolated static func restoringFolders(in coursesURL: URL) -> [String] {
        let restoring: URL = RestoreSwap.restoringFolder(coursesURL)
        var names: [String] = []
        for name in (try? FileManager.default.contentsOfDirectory(atPath: restoring.path)) ?? [] where !name.hasPrefix(".") {
            names.append(name)
        }
        return names
    }

    /// A lease body naming a process that was really killed (SIGKILL), as
    /// the record of a restore whose process was killed names it.
    func leaseBodyOfAKilledProcess() throws -> String {
        let sleeper: Process = Process()
        sleeper.executableURL = URL(fileURLWithPath: "/bin/sleep")
        sleeper.arguments = ["600"]
        try sleeper.run()
        let pid: Int32 = sleeper.processIdentifier
        kill(pid, SIGKILL)
        sleeper.waitUntilExit()
        XCTAssertFalse(WholeCourseRestore.ownerIsAlive(leaseBody: "\(pid)\nsleep\n\n\n"))
        return "\(pid)\nsleep\n\n\n"
    }

    /// (15) A killed unpack is swept: the staging is where `RestoreSettle`
    /// sweeps, with a restore record naming its process. Frozen at the
    /// moment after the unpack (no cleanup of the restore has run), while
    /// the restore is live the settle leaves it; once its process is a
    /// killed one, the settle at the next reading removes it.
    func testAKilledUnpackIsSweptAndALiveOneIsNot() async throws {
        let item: ArchivedItem = try await archiveTheCourse()
        let deadOwner: String = try leaseBodyOfAKilledProcess()
        let seenWhileLive: LockedValue<[String]> = LockedValue([])
        let seenAfterTheKill: LockedValue<[String]> = LockedValue([])
        let stagingWasThere: LockedValue<Bool> = LockedValue(false)
        let coursesURL: URL = self.coursesURL
        // The restore runs on the test's own (main) thread, so the hook does.
        CourseRestorer.whileStaged = { (staging: URL) in
            MainActor.assumeIsolated {
                stagingWasThere.value = FileManager.default.fileExists(
                    atPath: staging.appendingPathComponent(RestoreSwap.recordName).path
                )
                _ = WholeCourseRestore.settleUnfinishedRestores(in: coursesURL)
                seenWhileLive.value = UndoRestoreFromArchivedStepTests.restoringFolders(in: coursesURL)
                // The process that wrote the record is gone, as after a kill.
                let recordURL: URL = staging.appendingPathComponent(RestoreSwap.recordName)
                if var record = RestoreSwap.readRecord(at: recordURL) {
                    record.owner = deadOwner
                    try? RestoreSwap.writeRecord(record, to: recordURL, flushes: false)
                }
                _ = WholeCourseRestore.settleUnfinishedRestores(in: coursesURL)
                seenAfterTheKill.value = UndoRestoreFromArchivedStepTests.restoringFolders(in: coursesURL)
            }
        }
        defer { CourseRestorer.whileStaged = nil }
        _ = try? await restore(item)
        XCTAssertTrue(stagingWasThere.value, "the staging is in the swept place, with its record")
        XCTAssertEqual(seenWhileLive.value.count, 1, "a live restore's staging is never swept")
        XCTAssertEqual(seenAfterTheKill.value, [], "a killed restore's staging is swept at the next reading")
        XCTAssertEqual(stagingFolders(), [], "nothing hidden beside the courses")
    }

    /// (16) A section's unpack is staged in the same swept place.
    func testASectionsUnpackIsStagedWhereItIsSwept() async throws {
        let item: ArchivedItem = try await archiveSectionTwo()
        let seen: LockedValue<[String]> = LockedValue([])
        let coursesURL: URL = self.coursesURL
        CourseRestorer.whileStaged = { (_: URL) in
            seen.value = UndoRestoreFromArchivedStepTests.restoringFolders(in: coursesURL)
        }
        defer { CourseRestorer.whileStaged = nil }
        try await restore(item)
        XCTAssertEqual(seen.value.count, 1, "staged where RestoreSettle sweeps")
        XCTAssertEqual(restoringFolders(), [], "and removed at the end")
        XCTAssertFalse(FileManager.default.fileExists(atPath: RestoreSwap.restoringFolder(coursesURL).path))
    }
}
