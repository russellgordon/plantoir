import XCTest
@testable import QuartzTeachers

/// u7-3 of #899: Remove Course and Remove Section are each ONE step. The
/// archive is made first, as before; then the folder is taken out as a
/// `removeTree` held by that archive (u7-2's `heldBy`), with each deploy
/// set for later that the removal cancels as an `external` op and the
/// reference shelf's record as its own op, all or none. Undo puts the
/// folder back from the archive and sets the deploys again while their
/// moment is ahead; Redo removes it again. The archive is listed under
/// Archived exactly while the folder is removed (Round 37 number 11):
/// Undo takes it into the hidden held place, Redo lists it again.
///
/// Every test runs the door LIVE (`JournaledStep.modeOverride`), as U7
/// will, with the list in a folder of its own, launchd a fake and the
/// deploys set for later in folders of the test's own.
@MainActor
final class UndoRemoveCourseStepTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = FileManager.default.temporaryDirectory

    var listFolder: URL = FileManager.default.temporaryDirectory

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

    // MARK: - Setting up

    override func setUp() async throws {
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-remove-course-\(UUID().uuidString)", isDirectory: true)
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-remove-course-list-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: coursesURL, withIntermediateDirectories: true)
        UndoJournalLocation.folderOverride = listFolder
        BuildOutputLocation.buildsRootOverride = root.appendingPathComponent("builds")
        ScheduledDeploy.launchAgentsDirectoryOverride = root.appendingPathComponent("LaunchAgents")
        ScheduledDeploy.scheduledScriptsDirectoryOverride = root.appendingPathComponent("scheduled")
        try FileManager.default.createDirectory(at: root.appendingPathComponent("LaunchAgents"), withIntermediateDirectories: true)
        try FileManager.default.createDirectory(at: root.appendingPathComponent("scheduled"), withIntermediateDirectories: true)
    }

    override func tearDown() async throws {
        UndoKillPoints.hook = nil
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

    func places(now: Date = Date()) -> UndoAppPlaces {
        return UndoAppPlaces(schedules: UndoScheduledDeploys(runner: FakeLaunchControl(), now: { now }))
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
        try Data(UndoRemoveCourseStepTests.settingsText.utf8).write(to: configURL)
        return Course(code: "ICS3U", directoryURL: courseURL, configuration: try CourseConfiguration(contentsOf: configURL))
    }

    /// The shelf holding one made group with ICS3U placed in it.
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

    /// A deploy set for later for `section`, at `moment`: its label.
    func scheduleADeploy(section: Int, at moment: Date) throws -> String {
        let label: String = ScheduledDeploy.agentLabel(courseCode: "ICS3U", sectionNumber: section, workingFolder: root)
        let plist: [String: Any] = [
            "Label": label,
            "WorkingDirectory": root.path,
            "ProgramArguments": [
                "/Applications/Plantoir.app/Contents/MacOS/Plantoir",
                ScheduledDeploy.runFlag,
                ScheduledDeploy.scriptURL(label: label).path,
                ScheduledDeploy.sectionFlag,
                root.path,
                "ICS3U",
                "\(section)",
            ],
            "EnvironmentVariables": [ScheduledDeploy.scheduledForKey: ISO8601DateFormatter().string(from: moment)],
        ]
        try PropertyListSerialization.data(fromPropertyList: plist, format: .xml, options: 0)
            .write(to: ScheduledDeploy.plistURL(label: label))
        try "#!/bin/bash\necho deploy\n".write(to: ScheduledDeploy.scriptURL(label: label), atomically: true, encoding: .utf8)
        return label
    }

    func isScheduled(_ label: String) -> Bool {
        return FileManager.default.fileExists(atPath: ScheduledDeploy.plistURL(label: label).path)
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
            // The path inside the course, whichever spelling of the
            // temporary folder (`/var` or `/private/var`) the walk gives.
            if let data = try? Data(contentsOf: url), !url.hasDirectoryPath,
               let inside = url.path.components(separatedBy: base).last {
                files[inside] = data
            }
        }
        return files
    }

    func archives() -> [String] {
        var names: [String] = []
        for name in (try? FileManager.default.contentsOfDirectory(atPath: backupsURL.path)) ?? [] where name.hasSuffix(".zip") {
            names.append(name)
        }
        return names
    }

    func steps() throws -> [UndoStepRecord] {
        var records: [UndoStepRecord] = []
        for (_, record) in try journal().read().records {
            records.append(record)
        }
        return records
    }

    func kinds(of record: UndoStepRecord) -> [String] {
        var kinds: [String] = []
        for op in record.step.ops {
            kinds.append(op.kind)
        }
        return kinds
    }

    func removalOp(in record: UndoStepRecord) -> UndoOp? {
        for op in record.step.ops where op.kind == "removeTree" {
            return op
        }
        return nil
    }

    func removeCourse(_ course: Course) async -> ScheduledDeployCleanup.RemovalResult {
        return await ScheduledDeployCleanup.removeCourse(course, coursesDirectoryURL: coursesURL, runner: FakeLaunchControl())
    }

    func removeSection(_ section: Int, of course: Course) async -> ScheduledDeployCleanup.RemovalResult {
        return await ScheduledDeployCleanup.removeSection(section, from: course, coursesDirectoryURL: coursesURL, runner: FakeLaunchControl())
    }

    func undo(now: Date = Date()) -> UndoOutcome {
        let workingRoot: URL = root
        return journal().undoNewest(resolveRoot: { _ in workingRoot }, places: places(now: now))
    }

    func redo() -> UndoOutcome {
        let workingRoot: URL = root
        return journal().redoNewest(resolveRoot: { _ in workingRoot }, places: places())
    }

    // MARK: - Tests: Remove Course

    /// (1) ONE step: the folder a `removeTree` held by the new archive, the
    /// shelf's record its `editJSON`, and the deploy set for later an
    /// `external` op to nothing.
    func testRemoveCourseIsOneStepHeldByItsArchive() async throws {
        let course: Course = try makeCourse()
        try shelveTheCourse()
        let label: String = try scheduleADeploy(section: 1, at: Date().addingTimeInterval(7 * 86_400))
        let result: ScheduledDeployCleanup.RemovalResult = await removeCourse(course)
        XCTAssertTrue(result.didRemove, result.problem ?? "")
        XCTAssertEqual(result.stoppedSections, [1])
        XCTAssertFalse(FileManager.default.fileExists(atPath: courseURL.path))
        XCTAssertFalse(isScheduled(label))
        XCTAssertNil(placementOfTheCourse())
        let made: [String] = archives()
        XCTAssertEqual(made.count, 1, "the archive is made, as before")

        let records: [UndoStepRecord] = try steps()
        XCTAssertEqual(records.count, 1, "one step for the whole removal")
        let record: UndoStepRecord = try XCTUnwrap(records.first)
        XCTAssertEqual(record.phase, .done)
        XCTAssertEqual(record.step.action?.key, "removeCourse")
        XCTAssertEqual(record.step.course, "ICS3U")
        var removals: Int = 0
        for kind in kinds(of: record) where kind == "removeTree" {
            removals += 1
        }
        XCTAssertEqual(removals, 1)
        let removal: UndoOp = try XCTUnwrap(removalOp(in: record))
        XCTAssertEqual(removal.path, "courses/ICS3U")
        XCTAssertEqual(removal.heldBy?.zip, "courses/_backups/ICS3U/" + (made.first ?? ""))
        XCTAssertEqual(removal.heldBy?.inZip, "ICS3U")
        var shelfOps: Int = 0
        var externalTargets: [String] = []
        for op in record.step.ops {
            if op.path == "courses/.internal/reference-shelf.json" {
                shelfOps += 1
            }
            if op.knownKind == .external {
                externalTargets.append(op.target ?? "")
                XCTAssertNil(op.valueAfter)
            }
        }
        XCTAssertGreaterThan(shelfOps, 0, "the shelf's record is in the step")
        XCTAssertEqual(externalTargets, [UndoScheduledDeploys.target(label: label)])
    }

    /// (2) Undo brings the course back byte for byte from the archive, the
    /// shelf's placement and the deploy set for later with it; the archive
    /// is no longer listed under Archived (Round 37 number 11).
    func testUndoBringsTheCourseBackAndTheDeploy() async throws {
        let course: Course = try makeCourse()
        try shelveTheCourse()
        let label: String = try scheduleADeploy(section: 1, at: Date().addingTimeInterval(7 * 86_400))
        let before: [String: Data] = snapshotOfTheCourse()
        let result: ScheduledDeployCleanup.RemovalResult = await removeCourse(course)
        XCTAssertTrue(result.didRemove, result.problem ?? "")
        XCTAssertEqual(undo(), .undone(seq: 1))
        XCTAssertEqual(snapshotOfTheCourse(), before, "the course is back byte for byte")
        XCTAssertTrue(isScheduled(label), "the deploy set for later is set again")
        XCTAssertEqual(placementOfTheCourse(), "g-0000abcd")
        XCTAssertEqual(archives().count, 0, "the archive is no longer in Archived")
    }

    /// (3) Redo removes it again and lists the archive again.
    func testRedoRemovesTheCourseAgain() async throws {
        let course: Course = try makeCourse()
        let label: String = try scheduleADeploy(section: 2, at: Date().addingTimeInterval(7 * 86_400))
        let result: ScheduledDeployCleanup.RemovalResult = await removeCourse(course)
        XCTAssertTrue(result.didRemove, result.problem ?? "")
        XCTAssertEqual(undo(), .undone(seq: 1))
        XCTAssertEqual(redo(), .redone(seq: 1))
        XCTAssertFalse(FileManager.default.fileExists(atPath: courseURL.path))
        XCTAssertFalse(isScheduled(label))
        XCTAssertEqual(archives().count, 1)
    }

    // MARK: - Tests: Remove Section

    /// (4) Remove Section: ONE step, the section's folder held by its
    /// archive, the settings' section list an `editJSON`, the section's
    /// deploy an `external` op; Undo puts all three back, Redo removes
    /// them again, the archive stays.
    func testRemoveSectionIsOneStepAndUndoesAndRedoes() async throws {
        let course: Course = try makeCourse()
        let label: String = try scheduleADeploy(section: 2, at: Date().addingTimeInterval(7 * 86_400))
        let before: [String: Data] = snapshotOfTheCourse()
        let result: ScheduledDeployCleanup.RemovalResult = await removeSection(2, of: course)
        XCTAssertTrue(result.didRemove, result.problem ?? "")
        XCTAssertFalse(FileManager.default.fileExists(atPath: courseURL.appendingPathComponent("section2").path))
        XCTAssertFalse(isScheduled(label))

        let records: [UndoStepRecord] = try steps()
        XCTAssertEqual(records.count, 1, "one step for the whole removal")
        let record: UndoStepRecord = try XCTUnwrap(records.first)
        XCTAssertEqual(record.step.action?.key, "removeSection")
        XCTAssertEqual(record.step.section, 2)
        let removal: UndoOp = try XCTUnwrap(removalOp(in: record))
        XCTAssertEqual(removal.path, "courses/ICS3U/section2")
        XCTAssertEqual(removal.heldBy?.inZip, "section2")
        XCTAssertTrue(kinds(of: record).contains("editJSON"), "the section list is in the step")
        XCTAssertTrue(kinds(of: record).contains("external"), "the deploy is in the step")
        let archive: String = try XCTUnwrap(archives().first)
        XCTAssertTrue(archive.hasPrefix("ICS3U-section2_"))

        XCTAssertEqual(undo(), .undone(seq: 1))
        var after: [String: Data] = snapshotOfTheCourse()
        var expected: [String: Data] = before
        // The settings are moved back member by member (`editJSON`): the
        // same values, the section list as it was.
        let settingsAfter: Data? = after.removeValue(forKey: "course_config.json")
        let settingsBefore: Data? = expected.removeValue(forKey: "course_config.json")
        XCTAssertEqual(after, expected, "the section is back byte for byte")
        let valuesAfter: NSDictionary? = try JSONSerialization.jsonObject(with: try XCTUnwrap(settingsAfter)) as? NSDictionary
        let valuesBefore: NSDictionary? = try JSONSerialization.jsonObject(with: try XCTUnwrap(settingsBefore)) as? NSDictionary
        XCTAssertEqual(valuesAfter, valuesBefore, "the settings hold section 2 again")
        XCTAssertTrue(isScheduled(label))
        XCTAssertEqual(archives().count, 0, "the section's archive is no longer in Archived")
        XCTAssertEqual(redo(), .redone(seq: 1))
        XCTAssertFalse(FileManager.default.fileExists(atPath: courseURL.appendingPathComponent("section2").path))
        XCTAssertFalse(isScheduled(label))
        XCTAssertEqual(archives().count, 1)
    }

    // MARK: - Tests: a moment gone by, a kill, the archive in the Trash

    /// (5) A deploy whose moment has passed by the Undo is left apart and
    /// reported; the course still comes back.
    func testADeployWhoseMomentPassedIsLeftApart() async throws {
        let course: Course = try makeCourse()
        let label: String = try scheduleADeploy(section: 1, at: Date().addingTimeInterval(3_600))
        let result: ScheduledDeployCleanup.RemovalResult = await removeCourse(course)
        XCTAssertTrue(result.didRemove, result.problem ?? "")
        let later: Date = Date().addingTimeInterval(2 * 3_600)
        XCTAssertEqual(undo(now: later), .undone(seq: 1, leftApart: [UndoScheduledDeploys.target(label: label)]))
        XCTAssertTrue(FileManager.default.fileExists(atPath: courseURL.path))
        XCTAssertFalse(isScheduled(label))
    }

    /// (6) Stopped after the zip and before the delete: nothing removed,
    /// the archive stays, and recovery writes no step.
    func testStoppedAfterTheZipRemovesNothing() async throws {
        let course: Course = try makeCourse()
        let before: [String: Data] = snapshotOfTheCourse()
        do {
            try await CourseArchiver.archiveAndRemoveCourse(course, coursesDirectoryURL: coursesURL) {
                throw CocoaError(.userCancelled)
            }
            XCTFail("the removal went ahead")
        } catch {
        }
        XCTAssertEqual(snapshotOfTheCourse(), before, "nothing removed")
        XCTAssertEqual(archives().count, 1, "the archive stays")
        let workingRoot: URL = root
        try journal().withLock { writer in
            _ = UndoRecovery.run(writer, resolveRoot: { _ in workingRoot })
        }
        XCTAssertEqual(try steps().count, 0, "no step")
    }

    /// (7) Killed part way through the step: recovery puts it all back or
    /// all forward, the deploy with the folder.
    func testKilledMidStepRecoveryIsAllOrNone() async throws {
        let course: Course = try makeCourse()
        let label: String = try scheduleADeploy(section: 1, at: Date().addingTimeInterval(7 * 86_400))
        UndoKillPoints.hook = { point in point == .beforeApplied }
        let result: ScheduledDeployCleanup.RemovalResult = await removeCourse(course)
        UndoKillPoints.hook = nil
        XCTAssertFalse(result.didRemove)
        let workingRoot: URL = root
        let recoveryPlaces: UndoAppPlaces = places()
        // Recovery as at the next launch: the process that made the step is gone.
        try UndoJournal(folderURL: listFolder, processIsAlive: { _ in false }).withLock { writer in
            _ = UndoRecovery.run(writer, resolveRoot: { _ in workingRoot }, places: recoveryPlaces)
        }
        XCTAssertNotEqual(try steps().first?.phase, .begun, "recovery settled the step")
        let courseIsThere: Bool = FileManager.default.fileExists(atPath: courseURL.path)
        XCTAssertEqual(courseIsThere, isScheduled(label), "the deploy goes with the folder, all or none")
        // Settled back, the archive is listed as a refused removal's is,
        // once the list's prune follows recovery (Round 37 number 11).
        try UndoJournal(folderURL: listFolder, processIsAlive: { _ in false }).withLock { writer in
            UndoPruning.prune(writer, resolveRoot: { _ in workingRoot })
        }
        XCTAssertEqual(archives().count, 1, "the archive is in Archived either way")
    }

    /// (8) The archive moved to the Trash by Delete Archive: Undo Remove
    /// Course is greyed, nothing written; with the archive back (Undo
    /// Delete Archive) it is offered again.
    func testUndoIsGreyedWhileTheArchiveIsInTheTrash() async throws {
        let course: Course = try makeCourse()
        let result: ScheduledDeployCleanup.RemovalResult = await removeCourse(course)
        XCTAssertTrue(result.didRemove, result.problem ?? "")
        let archive: URL = backupsURL.appendingPathComponent(try XCTUnwrap(archives().first))
        let trash: URL = root.appendingPathComponent("Trash", isDirectory: true)
        try FileManager.default.createDirectory(at: trash, withIntermediateDirectories: true)
        let inTheTrash: URL = trash.appendingPathComponent(archive.lastPathComponent)
        try FileManager.default.moveItem(at: archive, to: inTheTrash)
        // The menu's check greys it for the zip being gone, never only
        // because the unzip then fails.
        let workingRoot: URL = root
        XCTAssertEqual(UndoHeldByZip.answer(in: journal(), direction: .backward, resolveRoot: { _ in workingRoot }), .zipGone)
        XCTAssertEqual(undo(), .notAvailable)
        XCTAssertFalse(FileManager.default.fileExists(atPath: courseURL.path), "nothing written")
        try FileManager.default.moveItem(at: inTheTrash, to: archive)
        XCTAssertEqual(undo(), .undone(seq: 1))
        XCTAssertTrue(FileManager.default.fileExists(atPath: courseURL.path))
    }

    // MARK: - Tests: what every archive leaves out (Russell, Round 14, "Back exactly")

    /// The add-ons the app carries (`Contents/Resources/obsidian-addons`).
    func carriedAddOns() throws -> URL {
        let resources: URL = try XCTUnwrap(Bundle.main.resourceURL)
        return resources.appendingPathComponent(ObsidianFigureAddOns.carriedFolderName, isDirectory: true)
    }

    /// Writes `files` (paths inside `folder`) into `folder`.
    func write(_ files: [String: Data], into folder: URL) throws {
        for (path, data) in files {
            let fileURL: URL = folder.appendingPathComponent(path)
            try FileManager.default.createDirectory(at: fileURL.deletingLastPathComponent(), withIntermediateDirectories: true)
            try data.write(to: fileURL)
        }
    }

    /// Gives the course Plantoir's diagram and graph add-ons, as a pass
    /// leaves them, and a `.git` folder, `node_modules` and a `build`
    /// folder deeper down: everything a Remove Course archive leaves out.
    func giveTheCourseWhatArchivesLeaveOut() throws {
        let carried: URL = try carriedAddOns()
        let pluginsURL: URL = courseURL.appendingPathComponent(".obsidian/plugins", isDirectory: true)
        for addOn in ObsidianFigureAddOns.pinned {
            let folder: ObsidianFigureAddOns.FolderInMemory = try XCTUnwrap(
                ObsidianFigureAddOns.carriedFolder(of: addOn, in: carried), "the app carries \(addOn.id)"
            )
            try write(folder.files, into: pluginsURL.appendingPathComponent(addOn.id, isDirectory: true))
        }
        try write([
            ".obsidian/app.json": Data("{}\n".utf8),
            ".obsidian/community-plugins.json": Data("[\"obsidian-tikzjax\", \"obsidian-functionplot\"]\n".utf8),
            ".git/HEAD": Data("ref: refs/heads/main\n".utf8),
            ".git/objects/ab/cdef0123": Data([0, 1, 2, 3, 254, 255]),
            "node_modules/left-pad/index.js": Data("module.exports = 1;\n".utf8),
            "section1/build/site.txt": Data("built\n".utf8),
        ], into: courseURL)
        try FileManager.default.createDirectory(
            at: courseURL.appendingPathComponent(".git/refs/tags", isDirectory: true), withIntermediateDirectories: true
        )
    }

    /// Gives section 2 a `.git` folder, `node_modules` and a `build` folder.
    func giveSectionTwoWhatArchivesLeaveOut() throws {
        try write([
            "section2/.git/HEAD": Data("ref: refs/heads/main\n".utf8),
            "section2/node_modules/left-pad/index.js": Data("module.exports = 2;\n".utf8),
            "section2/All Classes/build/site.txt": Data("built\n".utf8),
        ], into: courseURL)
    }

    /// The names inside a zip, one per line.
    func namesInside(_ zipURL: URL) throws -> [String] {
        let lister: Process = Process()
        lister.executableURL = URL(fileURLWithPath: "/usr/bin/zipinfo")
        lister.arguments = ["-1", zipURL.path]
        let output: Pipe = Pipe()
        lister.standardOutput = output
        try lister.run()
        let data: Data = output.fileHandleForReading.readDataToEndOfFile()
        lister.waitUntilExit()
        var names: [String] = []
        for line in String(decoding: data, as: UTF8.self).split(separator: "\n") {
            names.append(String(line))
        }
        return names
    }

    /// The zips in the hidden held place.
    func zipsInTheHeldPlace() -> [String] {
        let heldURL: URL = root.appendingPathComponent(UndoHeldByZip.heldPlace, isDirectory: true)
        var names: [String] = []
        for name in (try? FileManager.default.contentsOfDirectory(atPath: heldURL.path)) ?? [] where name.hasSuffix(".zip") {
            names.append(name)
        }
        return names
    }

    /// (9) A course holding Plantoir's add-ons and a `.git` folder: the
    /// archive still leaves them out, Undo is offered and brings back every
    /// byte of both, Redo removes it again, and Undo once more brings it
    /// all back again.
    func testUndoBringsBackTheAddOnsAndWhatArchivesLeaveOut() async throws {
        let course: Course = try makeCourse()
        try giveTheCourseWhatArchivesLeaveOut()
        let before: [String: Data] = snapshotOfTheCourse()
        let result: ScheduledDeployCleanup.RemovalResult = await removeCourse(course)
        XCTAssertTrue(result.didRemove, result.problem ?? "")
        XCTAssertFalse(FileManager.default.fileExists(atPath: courseURL.path))

        let archive: URL = backupsURL.appendingPathComponent(try XCTUnwrap(archives().first))
        for name in try namesInside(archive) {
            XCTAssertFalse(name.contains("/.git/"), "the archive still leaves out \(name)")
            XCTAssertFalse(name.contains("node_modules"), "the archive still leaves out \(name)")
            XCTAssertFalse(name.contains("obsidian-tikzjax"), "the archive still leaves out \(name)")
        }

        XCTAssertEqual(UndoHeldByZip.answer(in: journal(), direction: .backward, resolveRoot: { [root] _ in root }), .available)
        XCTAssertEqual(undo(), .undone(seq: 1), "Undo is offered, not greyed")
        XCTAssertEqual(snapshotOfTheCourse(), before, "every byte is back, the add-ons and .git included")
        var isFolder: ObjCBool = false
        XCTAssertTrue(FileManager.default.fileExists(atPath: courseURL.appendingPathComponent(".git/refs/tags").path, isDirectory: &isFolder))
        XCTAssertTrue(isFolder.boolValue, "an empty folder comes back too")

        XCTAssertEqual(redo(), .redone(seq: 1))
        XCTAssertFalse(FileManager.default.fileExists(atPath: courseURL.path))
        XCTAssertEqual(undo(), .undone(seq: 1), "Redo held them again")
        XCTAssertEqual(snapshotOfTheCourse(), before)
        XCTAssertEqual(archives().count, 0, "undone: the archive is held, not listed")
    }

    /// (10) The same for Remove Section.
    func testUndoRemoveSectionBringsBackWhatArchivesLeaveOut() async throws {
        let course: Course = try makeCourse()
        try giveSectionTwoWhatArchivesLeaveOut()
        let before: [String: Data] = snapshotOfTheCourse()
        let result: ScheduledDeployCleanup.RemovalResult = await removeSection(2, of: course)
        XCTAssertTrue(result.didRemove, result.problem ?? "")
        let archive: URL = backupsURL.appendingPathComponent(try XCTUnwrap(archives().first))
        for name in try namesInside(archive) {
            XCTAssertFalse(name.contains("/.git/"), "the archive still leaves out \(name)")
        }
        XCTAssertEqual(undo(), .undone(seq: 1), "Undo is offered, not greyed")
        var after: [String: Data] = snapshotOfTheCourse()
        var expected: [String: Data] = before
        after.removeValue(forKey: "course_config.json")
        expected.removeValue(forKey: "course_config.json")
        XCTAssertEqual(after, expected, "every byte of the section is back")
        XCTAssertEqual(redo(), .redone(seq: 1))
        XCTAssertFalse(FileManager.default.fileExists(atPath: courseURL.appendingPathComponent("section2").path))
        XCTAssertEqual(undo(), .undone(seq: 1), "Redo held them again")
        var again: [String: Data] = snapshotOfTheCourse()
        again.removeValue(forKey: "course_config.json")
        XCTAssertEqual(again, expected)
    }

    /// (11) Killed part way through the step: recovery puts it all back or
    /// all forward, and either way the course ends whole (back now, or
    /// back at the Undo).
    func testKilledMidStepWithWhatArchivesLeaveOutIsAllOrNone() async throws {
        let course: Course = try makeCourse()
        try giveTheCourseWhatArchivesLeaveOut()
        let before: [String: Data] = snapshotOfTheCourse()
        UndoKillPoints.hook = { point in point == .beforeApplied }
        let result: ScheduledDeployCleanup.RemovalResult = await removeCourse(course)
        UndoKillPoints.hook = nil
        XCTAssertFalse(result.didRemove)
        let workingRoot: URL = root
        let recoveryPlaces: UndoAppPlaces = places()
        // Recovery as at the next launch: the process that made the step is gone.
        try UndoJournal(folderURL: listFolder, processIsAlive: { _ in false }).withLock { writer in
            _ = UndoRecovery.run(writer, resolveRoot: { _ in workingRoot }, places: recoveryPlaces)
        }
        XCTAssertNotEqual(try steps().first?.phase, .begun, "recovery settled the step")
        if FileManager.default.fileExists(atPath: courseURL.path) {
            XCTAssertEqual(snapshotOfTheCourse(), before, "all back")
            try UndoJournal(folderURL: listFolder, processIsAlive: { _ in false }).withLock { writer in
                UndoPruning.prune(writer, resolveRoot: { _ in workingRoot })
            }
            XCTAssertEqual(everythingInTheHeldPlace(), [], "rolled back: nothing held for the step")
        } else {
            XCTAssertEqual(undo(), .undone(seq: 1), "all forward, and Undo is offered")
            XCTAssertEqual(snapshotOfTheCourse(), before)
        }
    }

    /// (12) What Plantoir holds for the step is in the hidden held place
    /// while the step is on the list, and goes when the step leaves it.
    func testWhatIsHeldGoesWhenTheStepLeavesTheList() async throws {
        let course: Course = try makeCourse()
        try giveTheCourseWhatArchivesLeaveOut()
        let result: ScheduledDeployCleanup.RemovalResult = await removeCourse(course)
        XCTAssertTrue(result.didRemove, result.problem ?? "")
        XCTAssertEqual(zipsInTheHeldPlace().count, 1, "the left-out items are held while the step is on the list")
        XCTAssertEqual(undo(), .undone(seq: 1))
        XCTAssertEqual(zipsInTheHeldPlace().count, 2, "still held: Redo needs them, and the archive with them")
        // A new step: the undone removal leaves the list.
        _ = try UndoContractKinds.moveAPage(
            from: "courses/OTHER/a.md", to: "courses/OTHER/b.md", root: root, journal: journal(), places: UndoMemoryPlaces()
        )
        XCTAssertEqual(zipsInTheHeldPlace(), [], "pruned with the step")
        XCTAssertTrue(FileManager.default.fileExists(atPath: courseURL.appendingPathComponent(".git/HEAD").path), "the course keeps its own")
        XCTAssertEqual(archives().count, 0, "the undone removal's archive went with its step")
    }

    // MARK: - Tests: the held zip refused, failed or under way (review of the Round 14 fix)

    /// Everything in the hidden held place, zips and anything else.
    func everythingInTheHeldPlace() -> [String] {
        let heldURL: URL = root.appendingPathComponent(UndoHeldByZip.heldPlace, isDirectory: true)
        return (try? FileManager.default.contentsOfDirectory(atPath: heldURL.path)) ?? []
    }

    /// (13) The held zip cannot be made (a file in `.git` that cannot be
    /// read): the removal fails as it does when the archive cannot be
    /// written, with that same sentence and nothing new; nothing is
    /// removed, no step is made, and the held place holds nothing.
    func testAHeldZipThatFailsFailsTheRemovalWithTheArchivesSentence() async throws {
        let course: Course = try makeCourse()
        try giveTheCourseWhatArchivesLeaveOut()
        let before: [String: Data] = snapshotOfTheCourse()
        let unreadable: URL = courseURL.appendingPathComponent(".git/objects/ab/cdef0123")
        try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: unreadable.path)
        let result: ScheduledDeployCleanup.RemovalResult = await removeCourse(course)
        try FileManager.default.setAttributes([.posixPermissions: 0o644], ofItemAtPath: unreadable.path)
        XCTAssertFalse(result.didRemove)
        let problem: String = result.problem ?? ""
        XCTAssertTrue(problem.hasPrefix("Could not write the archive: "), problem)
        XCTAssertGreaterThan(problem.count, "Could not write the archive: ".count, "the zip's own reason follows, as for the archive")
        XCTAssertFalse(problem.contains("hold"), "nothing new is said: \(problem)")
        XCTAssertEqual(snapshotOfTheCourse(), before, "nothing removed")
        XCTAssertEqual(try steps().count, 0, "no step")
        XCTAssertEqual(everythingInTheHeldPlace(), [], "nothing held for the step")
    }

    /// (14) A removal the step refuses (a deploy that will not let go):
    /// nothing removed, and the held place holds nothing for it.
    func testARefusedRemovalLeavesNothingHeld() async throws {
        let course: Course = try makeCourse()
        try giveTheCourseWhatArchivesLeaveOut()
        _ = try scheduleADeploy(section: 1, at: Date().addingTimeInterval(7 * 86_400))
        let agents: URL = root.appendingPathComponent("LaunchAgents")
        try FileManager.default.setAttributes([.posixPermissions: 0o500], ofItemAtPath: agents.path)
        let result: ScheduledDeployCleanup.RemovalResult = await removeCourse(course)
        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: agents.path)
        XCTAssertFalse(result.didRemove)
        XCTAssertEqual(result.problem, ScheduledDeployCleanup.couldNotTurnItOff(courseCode: "ICS3U", sections: [1]))
        XCTAssertTrue(FileManager.default.fileExists(atPath: courseURL.appendingPathComponent(".git/HEAD").path), "nothing removed")
        XCTAssertEqual(everythingInTheHeldPlace(), [], "nothing held for a refused removal")
        XCTAssertEqual(archives().count, 1, "a refused removal's archive stays in Archived")

        // Refused before the step reaches the list (the list cannot be
        // written): no step, so no prune lets go of the held zip; the
        // removal itself must.
        try? FileManager.default.removeItem(at: listFolder)
        try Data("not a folder\n".utf8).write(to: listFolder)
        let refusedBeforeTheList: ScheduledDeployCleanup.RemovalResult = await removeCourse(course)
        try FileManager.default.removeItem(at: listFolder)
        XCTAssertFalse(refusedBeforeTheList.didRemove)
        XCTAssertTrue(FileManager.default.fileExists(atPath: courseURL.appendingPathComponent(".git/HEAD").path), "nothing removed")
        XCTAssertEqual(everythingInTheHeldPlace(), [], "nothing held for a removal refused before the list")
        // Made in the same second as the first, so by the same name.
        XCTAssertFalse(archives().isEmpty, "the refused removal's archive stays in Archived")
    }

    /// (16) Killed just after the step began: recovery at the next launch
    /// rolls it back, the course is all there, and once the list is pruned
    /// (in the same hold, as every prune follows recovery) the held place
    /// holds nothing for the step.
    func testARolledBackRemovalLeavesNothingHeld() async throws {
        let course: Course = try makeCourse()
        try giveTheCourseWhatArchivesLeaveOut()
        let before: [String: Data] = snapshotOfTheCourse()
        UndoKillPoints.hook = { point in point == .afterBegin }
        let result: ScheduledDeployCleanup.RemovalResult = await removeCourse(course)
        UndoKillPoints.hook = nil
        XCTAssertFalse(result.didRemove)
        let workingRoot: URL = root
        let recoveryPlaces: UndoAppPlaces = places()
        try UndoJournal(folderURL: listFolder, processIsAlive: { _ in false }).withLock { writer in
            _ = UndoRecovery.run(writer, resolveRoot: { _ in workingRoot }, places: recoveryPlaces)
            UndoPruning.prune(writer, resolveRoot: { _ in workingRoot })
        }
        XCTAssertEqual(try steps().first?.phase, .failed, "rolled back")
        XCTAssertEqual(snapshotOfTheCourse(), before, "all back")
        XCTAssertEqual(everythingInTheHeldPlace(), [], "nothing held for a rolled-back removal")
        XCTAssertEqual(archives().count, 1, "a rolled-back removal's archive is listed under Archived")
    }

    /// (15) The held zip is a copy of the course for as long as it runs,
    /// as the archive is, so Quit waits for it: while anything is in the
    /// held place being written, the course has a copy under way.
    func testTheHeldZipIsACopyQuitWaitsFor() async throws {
        let course: Course = try makeCourse()
        try giveTheCourseWhatArchivesLeaveOut()
        // Enough under .git that the held zip takes a moment to write.
        let randomSource: FileHandle = try XCTUnwrap(FileHandle(forReadingAtPath: "/dev/urandom"))
        let bytes: Data = randomSource.readData(ofLength: 24 * 1_048_576)
        try randomSource.close()
        try write([".git/objects/ff/large": bytes], into: courseURL)
        let progress: RemovalProgress = RemovalProgress()
        let removal: Task<ScheduledDeployCleanup.RemovalResult, Never> = Task { @MainActor in
            let result: ScheduledDeployCleanup.RemovalResult = await self.removeCourse(course)
            progress.isFinished = true
            return result
        }
        var seenHeldWithoutACopy: Bool = false
        var seenHeldWithACopy: Bool = false
        while !progress.isFinished {
            if !everythingInTheHeldPlace().isEmpty && zipsInTheHeldPlace().isEmpty {
                // The held zip is being written (zip's own temporary file).
                if CourseActivity.activeCopies.isEmpty {
                    seenHeldWithoutACopy = true
                } else {
                    seenHeldWithACopy = true
                }
            }
            await Task.yield()
        }
        let result: ScheduledDeployCleanup.RemovalResult = await removal.value
        XCTAssertTrue(result.didRemove, result.problem ?? "")
        XCTAssertFalse(seenHeldWithoutACopy, "the held zip was written with no copy recorded, so Quit would not wait for it")
        XCTAssertTrue(seenHeldWithACopy, "the held zip was seen being written")
        XCTAssertEqual(CourseActivity.activeCopies.count, 0, "the copy ended with the zip")
    }

    // MARK: - Tests: listed under Archived exactly while removed (Round 37 number 11)

    /// The archives the Archived list itself shows, by file name.
    func listedUnderArchived() -> [String] {
        var names: [String] = []
        for item in WorkspaceModel.findArchivedItems(in: coursesURL) {
            names.append(item.fileURL.lastPathComponent)
        }
        names.sort()
        return names
    }

    /// (17) Undo of Remove Course takes its archive off Archived into the
    /// held place; Redo lists it again, that very file; a second Undo and
    /// Redo still find it.
    func testUndoRemoveCourseTakesItsArchiveOffArchivedAndRedoListsItAgain() async throws {
        let course: Course = try makeCourse()
        let result: ScheduledDeployCleanup.RemovalResult = await removeCourse(course)
        XCTAssertTrue(result.didRemove, result.problem ?? "")
        let archive: String = try XCTUnwrap(archives().first)
        XCTAssertEqual(listedUnderArchived(), [archive], "listed while the course is removed")
        let archiveURL: URL = backupsURL.appendingPathComponent(archive)
        guard case .file(let identity) = UndoFileIdentity.read(atPath: archiveURL.path) else {
            return XCTFail("the archive cannot be read")
        }

        XCTAssertEqual(undo(), .undone(seq: 1))
        XCTAssertTrue(FileManager.default.fileExists(atPath: courseURL.path))
        XCTAssertEqual(listedUnderArchived(), [], "not listed once the course is back")
        XCTAssertTrue(zipsInTheHeldPlace().contains(archive), "kept out of sight for Redo")

        XCTAssertEqual(redo(), .redone(seq: 1))
        XCTAssertEqual(listedUnderArchived(), [archive], "listed again")
        XCTAssertEqual(UndoFileIdentity.read(atPath: archiveURL.path), .file(identity), "that very archive")
        XCTAssertFalse(zipsInTheHeldPlace().contains(archive))

        XCTAssertEqual(undo(), .undone(seq: 1), "the step still finds its archive")
        XCTAssertEqual(listedUnderArchived(), [])
        XCTAssertEqual(redo(), .redone(seq: 1))
        XCTAssertEqual(listedUnderArchived(), [archive])
    }

    /// (18) The same for Remove Section.
    func testUndoRemoveSectionTakesItsArchiveOffArchivedAndRedoListsItAgain() async throws {
        let course: Course = try makeCourse()
        let result: ScheduledDeployCleanup.RemovalResult = await removeSection(2, of: course)
        XCTAssertTrue(result.didRemove, result.problem ?? "")
        let archive: String = try XCTUnwrap(archives().first)
        XCTAssertEqual(listedUnderArchived(), [archive])
        XCTAssertEqual(undo(), .undone(seq: 1))
        XCTAssertTrue(FileManager.default.fileExists(atPath: courseURL.appendingPathComponent("section2").path))
        XCTAssertEqual(listedUnderArchived(), [], "not listed once the section is back")
        XCTAssertEqual(redo(), .redone(seq: 1))
        XCTAssertEqual(listedUnderArchived(), [archive], "listed again")
    }

    /// (19) An archive made earlier, by another removal of the same
    /// course, is not touched by an Undo of a later one.
    func testAnEarlierRemovalsArchiveIsNotTouched() async throws {
        let course: Course = try makeCourse()
        let first: ScheduledDeployCleanup.RemovalResult = await removeSection(2, of: course)
        XCTAssertTrue(first.didRemove, first.problem ?? "")
        let earlier: String = try XCTUnwrap(archives().first)
        let earlierData: Data = try Data(contentsOf: backupsURL.appendingPathComponent(earlier))
        let reread: Course = Course(
            code: "ICS3U", directoryURL: courseURL,
            configuration: try CourseConfiguration(contentsOf: courseURL.appendingPathComponent("course_config.json"))
        )
        let second: ScheduledDeployCleanup.RemovalResult = await removeCourse(reread)
        XCTAssertTrue(second.didRemove, second.problem ?? "")
        XCTAssertEqual(listedUnderArchived().count, 2)
        XCTAssertEqual(undo(), .undone(seq: 2))
        XCTAssertEqual(listedUnderArchived(), [earlier], "the earlier archive is still listed")
        XCTAssertEqual(try Data(contentsOf: backupsURL.appendingPathComponent(earlier)), earlierData, "byte for byte")
    }

    /// (20) Releasing what a standing removal holds keeps its archive in
    /// Archived: it is the teacher's. Calls the prune's release directly, on
    /// a step still on the list, which the list's own prune skips; it shows
    /// that the release never touches an archive listed under Archived.
    func testThePruneOfAStandingRemovalKeepsItsArchive() async throws {
        let course: Course = try makeCourse()
        let result: ScheduledDeployCleanup.RemovalResult = await removeCourse(course)
        XCTAssertTrue(result.didRemove, result.problem ?? "")
        let record: UndoStepRecord = try XCTUnwrap(try steps().first)
        UndoHeldByZip.releaseZipsInTheHeldPlace(of: record.step, root: root)
        XCTAssertEqual(archives().count, 1, "the archive stays in Archived")
    }

    // MARK: - Tests: the prune knows a removal's archive (#1114)

    /// Restore from Archive of this archive of ICS3U, as the Archived list
    /// offers it.
    func restoreFromArchive(_ archive: String) async throws {
        var chosen: ArchivedItem? = nil
        for item in WorkspaceModel.findArchivedItems(in: coursesURL) where item.fileURL.lastPathComponent == archive {
            chosen = item
        }
        let item: ArchivedItem = try XCTUnwrap(chosen, "the archive is not in the Archived list: " + archive)
        var courses: [Course] = []
        if FileManager.default.fileExists(atPath: courseURL.path) {
            let configURL: URL = courseURL.appendingPathComponent("course_config.json")
            courses.append(Course(code: "ICS3U", directoryURL: courseURL, configuration: try CourseConfiguration(contentsOf: configURL)))
        }
        try await CourseRestorer.restore(item, coursesDirectoryURL: coursesURL, courses: courses)
    }

    /// Another change on the same list: a second course, removed (it never
    /// touches ICS3U's archive).
    func removeAnotherCourse() async throws {
        let otherURL: URL = coursesURL.appendingPathComponent("ICS4U", isDirectory: true)
        let folder: URL = otherURL.appendingPathComponent("section1/All Classes")
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        try Data("---\ntitle: Other\n---\nOther.\n".utf8).write(to: folder.appendingPathComponent("Other.md"))
        let configURL: URL = otherURL.appendingPathComponent("course_config.json")
        let settings: String = UndoRemoveCourseStepTests.settingsText.replacingOccurrences(of: "ICS3U", with: "ICS4U")
        try Data(settings.utf8).write(to: configURL)
        let other: Course = Course(code: "ICS4U", directoryURL: otherURL, configuration: try CourseConfiguration(contentsOf: configURL))
        let result: ScheduledDeployCleanup.RemovalResult = await removeCourse(other)
        XCTAssertTrue(result.didRemove, result.problem ?? "")
    }

    /// The list's prune, as every new step runs it.
    func prune() throws {
        let workingRoot: URL = root
        try journal().withLock { writer in
            UndoPruning.prune(writer, resolveRoot: { _ in workingRoot })
        }
    }

    /// (21) Walk 1: Remove Course; Restore from Archive of its archive;
    /// Undo; another change (the undone restore leaves the list); Undo
    /// twice. The undone removal's archive stays held, that very file, and
    /// Redo Remove Course works.
    func testAnUndoneRemovalsArchiveOutlivesADroppedRestoreOfIt() async throws {
        let course: Course = try makeCourse()
        let removal: ScheduledDeployCleanup.RemovalResult = await removeCourse(course)
        XCTAssertTrue(removal.didRemove, removal.problem ?? "")
        let archive: String = try XCTUnwrap(archives().first)
        guard case .file(let identity) = UndoFileIdentity.read(atPath: backupsURL.appendingPathComponent(archive).path) else {
            return XCTFail("the archive cannot be read")
        }
        try await restoreFromArchive(archive)
        XCTAssertEqual(undo(), .undone(seq: 2), "Undo Restore from Archive")
        try await removeAnotherCourse()
        XCTAssertEqual(undo(), .undone(seq: 3), "Undo the other change")
        XCTAssertEqual(undo(), .undone(seq: 1), "Undo Remove Course")
        XCTAssertTrue(FileManager.default.fileExists(atPath: courseURL.path), "the course is back")
        try prune()

        XCTAssertTrue(zipsInTheHeldPlace().contains(archive), "the prune deleted the archive an undone removal on the list names")
        let heldPath: String = root.appendingPathComponent(UndoHeldByZip.heldPlace).appendingPathComponent(archive).path
        XCTAssertEqual(UndoFileIdentity.read(atPath: heldPath), .file(identity), "that very archive")
        XCTAssertEqual(redo(), .redone(seq: 1), "Redo Remove Course")
        XCTAssertFalse(FileManager.default.fileExists(atPath: courseURL.path))
        XCTAssertEqual(listedUnderArchived(), [archive])
    }

    /// (22) Walk 2: a Remove Course rolled back; the course gone; that
    /// archive restored. The prune leaves the restore's held
    /// archive where its step needs it, and Undo Restore from Archive works.
    func testARolledBackRemovalsArchiveRestoredLaterStaysWithTheRestore() async throws {
        let course: Course = try makeCourse()
        UndoKillPoints.hook = { point in point == .afterBegin }
        let stopped: ScheduledDeployCleanup.RemovalResult = await removeCourse(course)
        UndoKillPoints.hook = nil
        XCTAssertFalse(stopped.didRemove)
        let workingRoot: URL = root
        let recoveryPlaces: UndoAppPlaces = places()
        try UndoJournal(folderURL: listFolder, processIsAlive: { _ in false }).withLock { writer in
            _ = UndoRecovery.run(writer, resolveRoot: { _ in workingRoot }, places: recoveryPlaces)
            UndoPruning.prune(writer, resolveRoot: { _ in workingRoot })
        }
        let first: String = try XCTUnwrap(listedUnderArchived().first)
        XCTAssertEqual(listedUnderArchived().count, 1)
        // The course removed a second time, as on Windows: its archive
        // takes a name of its own even in the same second (#1114).
        let reread: Course = Course(
            code: "ICS3U", directoryURL: courseURL,
            configuration: try CourseConfiguration(contentsOf: courseURL.appendingPathComponent("course_config.json"))
        )
        let second: ScheduledDeployCleanup.RemovalResult = await removeCourse(reread)
        XCTAssertTrue(second.didRemove, second.problem ?? "")
        XCTAssertEqual(listedUnderArchived().count, 2, "the second archive has its own name")
        try await restoreFromArchive(first)
        XCTAssertTrue(zipsInTheHeldPlace().contains(first), "the restore holds its archive in the held place")
        try prune()

        XCTAssertTrue(zipsInTheHeldPlace().contains(first), "the prune moved the archive a restore on the list names back into Archived")
        XCTAssertFalse(listedUnderArchived().contains(first))
        let newest: Int = try journal().read().orderedSeqs.last ?? 0
        XCTAssertEqual(undo(), .undone(seq: newest), "Undo Restore from Archive")
        XCTAssertFalse(FileManager.default.fileExists(atPath: courseURL.path))
        XCTAssertTrue(listedUnderArchived().contains(first))
    }

    /// One moment for both removals of the #1114 walks: the clock handed
    /// in, never the real one raced.
    static let theSameSecond: Date = Date(timeIntervalSince1970: 1_797_000_000)

    /// (23) #1114 walk 1: Remove Course; Undo (its archive held, the course
    /// back); Remove Course again in the same second. The second archive
    /// takes its own name, the held one is untouched, and Undo and Redo of
    /// the second removal work.
    func testASecondRemovalInTheSameSecondAfterUndoTakesItsOwnName() async throws {
        let course: Course = try makeCourse()
        try await CourseArchiver.archiveAndRemoveCourse(
            course, coursesDirectoryURL: coursesURL, places: places(), moment: UndoRemoveCourseStepTests.theSameSecond
        )
        let first: String = try XCTUnwrap(archives().first)
        XCTAssertEqual(undo(), .undone(seq: 1))
        XCTAssertTrue(zipsInTheHeldPlace().contains(first))
        let heldURL: URL = root.appendingPathComponent(UndoHeldByZip.heldPlace).appendingPathComponent(first)
        XCTAssertTrue(FileManager.default.fileExists(atPath: heldURL.path), "the archive is held for the Redo")

        let reread: Course = Course(
            code: "ICS3U", directoryURL: courseURL,
            configuration: try CourseConfiguration(contentsOf: courseURL.appendingPathComponent("course_config.json"))
        )
        try await CourseArchiver.archiveAndRemoveCourse(
            reread, coursesDirectoryURL: coursesURL, places: places(), moment: UndoRemoveCourseStepTests.theSameSecond
        )
        XCTAssertFalse(FileManager.default.fileExists(atPath: courseURL.path), "removed again")
        let second: String = try XCTUnwrap(listedUnderArchived().first)
        XCTAssertNotEqual(second, first, "the second archive took the held archive's name")
        XCTAssertTrue(second.hasPrefix("ICS3U_"), second)
        // The second removal clears the first one's Redo, so the archive
        // held for it goes at the prune: gone, never written over.
        XCTAssertFalse(FileManager.default.fileExists(atPath: heldURL.path), "the held archive went with its step")
        let newest: Int = try journal().read().orderedSeqs.last ?? 0
        XCTAssertEqual(undo(), .undone(seq: newest), "Undo the second Remove Course")
        XCTAssertTrue(FileManager.default.fileExists(atPath: courseURL.path))
        XCTAssertEqual(redo(), .redone(seq: newest), "Redo the second Remove Course")
        XCTAssertFalse(FileManager.default.fileExists(atPath: courseURL.path))
        XCTAssertEqual(listedUnderArchived(), [second])
    }

    /// (24) #1114 walk 2: a course removed; a course of the same code made
    /// again and removed in the same second, while the first archive is
    /// still in Archived. The first archive is byte for byte what it was,
    /// the second has its own name, and both removals undo and redo.
    func testASecondArchiveInTheSameSecondNeverAddsToTheFirst() async throws {
        let course: Course = try makeCourse()
        try await CourseArchiver.archiveAndRemoveCourse(
            course, coursesDirectoryURL: coursesURL, places: places(), moment: UndoRemoveCourseStepTests.theSameSecond
        )
        let first: String = try XCTUnwrap(archives().first)
        let firstData: Data = try Data(contentsOf: backupsURL.appendingPathComponent(first))

        let again: Course = try makeCourse()
        try Data("A page only the second course has.\n".utf8)
            .write(to: courseURL.appendingPathComponent("section1/All Classes/Unit 2, Day 1.md"))
        try await CourseArchiver.archiveAndRemoveCourse(
            again, coursesDirectoryURL: coursesURL, places: places(), moment: UndoRemoveCourseStepTests.theSameSecond
        )
        XCTAssertEqual(try Data(contentsOf: backupsURL.appendingPathComponent(first)), firstData, "byte for byte")
        XCTAssertEqual(listedUnderArchived().count, 2, "the second archive has its own name")

        XCTAssertEqual(undo(), .undone(seq: 2))
        XCTAssertTrue(FileManager.default.fileExists(atPath: courseURL.path))
        XCTAssertEqual(listedUnderArchived(), [first])
        XCTAssertEqual(redo(), .redone(seq: 2))
        XCTAssertFalse(FileManager.default.fileExists(atPath: courseURL.path))
        XCTAssertEqual(listedUnderArchived().count, 2)
        XCTAssertEqual(try Data(contentsOf: backupsURL.appendingPathComponent(first)), firstData, "still byte for byte")
    }

    // MARK: - By the app's own places (#1180)

    /// Remove Course with a deploy set for later, undone and redone through
    /// the Edit menu's own places, then each stopped before its closing line
    /// and settled as the app's launch settles it: the course and its deploy
    /// are there together or gone together. MUST FAIL with those places
    /// unable to read a deploy set for later.
    func testByTheAppsOwnPlacesTheCourseAndItsDeployGoTogether() async throws {
        UndoScheduledDeploys.runnerOverride.value = FakeLaunchControl()
        defer {
            UndoScheduledDeploys.runnerOverride.value = nil
        }
        let menu: UndoMovePlaces = UndoMovePlaces(website: FakeWebsiteHost())
        let workingRoot: URL = root
        let nextLaunch: UndoJournal = UndoJournal(folderURL: listFolder, processIsAlive: { _ in false })
        func assertBoth(there: Bool, _ label: String, _ moment: String) {
            XCTAssertEqual(FileManager.default.fileExists(atPath: courseURL.path), there, moment)
            XCTAssertEqual(isScheduled(label), there, moment)
        }
        let course: Course = try makeCourse()
        let label: String = try scheduleADeploy(section: 1, at: Date().addingTimeInterval(7 * 86_400))

        UndoKillPoints.hook = { point in point == .beforeApplied }
        _ = await removeCourse(course)
        UndoKillPoints.hook = nil
        await UndoLaunchRecovery.recover(nextLaunch, resolveRoot: { _ in workingRoot })
        assertBoth(there: false, label, "the removal, stopped")

        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in workingRoot }, places: menu), .undone(seq: 1))
        assertBoth(there: true, label, "undone")
        XCTAssertEqual(journal().redoNewest(resolveRoot: { _ in workingRoot }, places: menu), .redone(seq: 1))
        assertBoth(there: false, label, "redone")

        UndoKillPoints.hook = { point in point == .beforeUndone }
        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in workingRoot }, places: menu), .stoppedByATest)
        UndoKillPoints.hook = nil
        await UndoLaunchRecovery.recover(nextLaunch, resolveRoot: { _ in workingRoot })
        assertBoth(there: true, label, "the Undo, stopped")

        UndoKillPoints.hook = { point in point == .beforeRedone }
        XCTAssertEqual(journal().redoNewest(resolveRoot: { _ in workingRoot }, places: menu), .stoppedByATest)
        UndoKillPoints.hook = nil
        await UndoLaunchRecovery.recover(nextLaunch, resolveRoot: { _ in workingRoot })
        assertBoth(there: false, label, "the Redo, stopped")
        XCTAssertEqual(try steps().first?.phase, .done, "the list is kept")
    }
}

/// Whether test 15's removal has finished, read by its loop.
@MainActor
final class RemovalProgress {

    // MARK: - Stored properties

    var isFinished: Bool = false
}
