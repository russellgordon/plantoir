import XCTest
@testable import QuartzTeachers

/// Every door that removes a backup's zip is followed by exactly one sweep
/// of the working folder's shared Media store, and a picture any remaining
/// backup needs survives every door (#785, 785b-8). Every test works in a
/// scratch working folder it makes itself.
@MainActor
final class SharedMediaSweepDoorTests: XCTestCase {

    // MARK: - Stored properties

    /// The scratch working folder, removed afterwards (never a real one).
    private var rootURL: URL?

    private let nameOfA: String = "ICS3U_backup_2026-11-10_090000_menu-section1_shared-media.zip"
    private let nameOfB: String = "ICS3U_backup_2026-11-11_090000_menu-section1_shared-media.zip"
    private let nameOfTheOtherComputers: String = "ICS3U_backup_2026-11-09_090000_assistant-section1_shared-media.zip"
    private let nameOfTheListWithoutItsZip: String = "ICS3U_backup_2026-12-01_070000_assistant-section2_shared-media.zip"
    private let nameOfAWholeBackup: String = "ICS3U_backup_2026-11-08_090000.zip"
    private let nameOfC: String = "ICS3U_backup_2026-12-04_090000_menu-section1_shared-media.zip"

    /// The pictures, by name, and their checksums once written.
    private var checksums: [String: String] = [:]

    // MARK: - Setting up

    override func setUp() async throws {
        SharedMediaSweeping.lastStarted = nil
        SharedMediaSweeping.lastRanOnTheMainThread = nil
        checksums = [:]
    }

    override func tearDown() async throws {
        _ = await SharedMediaSweeping.lastStarted?.value
        if let rootURL {
            try? FileManager.default.removeItem(at: rootURL)
        }
        rootURL = nil
    }

    // MARK: - Every door is followed by one sweep (785b-8)

    func testDeletingOneBackupIsFollowedByOneSweep() async throws {
        let (root, model) = try await openFixture()
        try writeTheSweepRecord(in: root)
        let zipOfA: URL = backupURL(nameOfA, in: root)
        let aWasThereAtTheStart: LockedValue<[Bool]> = LockedValue([])
        SharedMediaSweeping.whenStarting = { (_: URL) in
            aWasThereAtTheStart.change { (all: inout [Bool]) -> Void in
                all.append(FileManager.default.fileExists(atPath: zipOfA.path))
            }
        }
        defer { SharedMediaSweeping.whenStarting = nil }
        model.deleteBackup(try item(named: nameOfA, in: model))
        XCTAssertEqual(aWasThereAtTheStart.value, [false], "one sweep, started after the zip was gone")
        _ = await SharedMediaSweeping.lastStarted?.value
        try assertOnlyQIsGone(in: root, unlessHeldByTheDeleteStep: true)
        try assertTheOtherBackupsRestoreWhole(in: root)
    }

    func testDeletingSeveralIsFollowedByOneSweep() async throws {
        let (root, model) = try await openFixture()
        try writeTheSweepRecord(in: root)
        let countBefore: Int = SharedMediaSweeping.startCount
        let several: [BackupItem] = [try item(named: nameOfA, in: model), try item(named: nameOfAWholeBackup, in: model)]
        let deletion: WorkspaceModel.BackupDeletion = model.deleteBackups(several, following: [])
        XCTAssertEqual(deletion.deleted.count, 2)
        XCTAssertEqual(SharedMediaSweeping.startCount, countBefore + 1, "one sweep for the whole delete, not one per backup")
        _ = await SharedMediaSweeping.lastStarted?.value
        try assertOnlyQIsGone(in: root, unlessHeldByTheDeleteStep: true)
        try assertTheOtherBackupsRestoreWhole(in: root)
    }

    func testPruningIsFollowedByOneSweep() async throws {
        let (root, model) = try await openFixture()
        try writeTheSweepRecord(in: root)
        let course: Course = try theCourse(in: model)
        let courses: URL = root.appendingPathComponent("courses")
        try await CourseArchiver.backUpCourse(
            course, coursesDirectoryURL: courses, for: .menu(sectionNumber: 1, inMenu: .section)
        )
        _ = await SharedMediaSweeping.lastStarted?.value
        XCTAssertFalse(FileManager.default.fileExists(atPath: backupURL(nameOfA, in: root).path), "A, the oldest menu copy, is pruned")
        XCTAssertTrue(FileManager.default.fileExists(atPath: backupURL(nameOfB, in: root).path))
        try assertOnlyQIsGone(in: root)
        try assertTheOtherBackupsRestoreWhole(in: root)
    }

    func testOpeningTheFolderSweeps() async throws {
        let root: URL = try makeFixture()
        try FileManager.default.removeItem(at: backupURL(nameOfA, in: root))
        try writeTheSweepRecord(in: root)
        let model: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        model.chooseWorkspace(at: root)
        _ = await SharedMediaSweeping.lastStarted?.value
        try assertOnlyQIsGone(in: root)
        try assertTheOtherBackupsRestoreWhole(in: root)
    }

    /// The guard: `p`, `r` and `s` survive on the base as well, since no
    /// door sweeps there; red overall only through `q`.
    func testAPictureAnyRemainingBackupNeedsSurvivesEveryDoor() async throws {
        for door in ["one", "several", "prune", "open"] {
            SharedMediaSweeping.lastStarted = nil
            checksums = [:]
            let root: URL
            if door == "open" {
                root = try makeFixture()
                try FileManager.default.removeItem(at: backupURL(nameOfA, in: root))
                try writeTheSweepRecord(in: root)
                WorkspaceModel(defaults: TestDefaults.make()).chooseWorkspace(at: root)
            } else {
                let opened: (URL, WorkspaceModel) = try await openFixture()
                root = opened.0
                let model: WorkspaceModel = opened.1
                try writeTheSweepRecord(in: root)
                if door == "one" {
                    model.deleteBackup(try item(named: nameOfA, in: model))
                } else if door == "several" {
                    model.deleteBackups([try item(named: nameOfA, in: model), try item(named: nameOfAWholeBackup, in: model)], following: [])
                } else {
                    try await CourseArchiver.backUpCourse(
                        try theCourse(in: model), coursesDirectoryURL: root.appendingPathComponent("courses"),
                        for: .menu(sectionNumber: 1, inMenu: .section)
                    )
                }
            }
            _ = await SharedMediaSweeping.lastStarted?.value
            let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: root.appendingPathComponent("courses"))
            for picture in ["p", "r", "s"] {
                let url: URL = store.fileURL(forChecksum: try XCTUnwrap(checksums[picture]))
                XCTAssertTrue(FileManager.default.fileExists(atPath: url.path), "\(picture) survives the door \(door)")
            }
            // A delete is one Undo step that holds the pictures of the
            // backups it moved to the Trash (#899 U5b), so q stays while the
            // step can be undone; every other door lets it go.
            let isADelete: Bool = door == "one" || door == "several"
            XCTAssertEqual(
                FileManager.default.fileExists(atPath: store.fileURL(forChecksum: try XCTUnwrap(checksums["q"])).path),
                isADelete,
                "q, needed by A alone, after the door \(door)"
            )
            try? FileManager.default.removeItem(at: root)
            rootURL = nil
        }
    }

    func testNothingIsDeletedWhenAListCannotBeRead() async throws {
        let (root, model) = try await openFixture()
        try writeTheSweepRecord(in: root)
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: root.appendingPathComponent("courses"))
        try Data("{".utf8).write(
            to: store.listsURL.appendingPathComponent("backup-ICS3U_backup_2026-11-01_090000_menu-section1_shared-media.json")
        )
        let previousStore: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent("trail", isDirectory: true))
        defer { ActivityTrail.store = previousStore }

        model.deleteBackup(try item(named: nameOfA, in: model))
        _ = await SharedMediaSweeping.lastStarted?.value
        XCTAssertTrue(FileManager.default.fileExists(atPath: store.fileURL(forChecksum: try XCTUnwrap(checksums["q"])).path))
        XCTAssertEqual(keptLineCount(), 1, "one kept-everything line")
        model.deleteBackup(try item(named: nameOfB, in: model))
        _ = await SharedMediaSweeping.lastStarted?.value
        XCTAssertEqual(keptLineCount(), 1, "the same reason in the same folder is not written again")
    }

    func testTheSweepNeverWaitsForTheLock() async throws {
        let (root, model) = try await openFixture()
        try writeTheSweepRecord(in: root)
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: root.appendingPathComponent("courses"))
        let previousStore: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent("trail", isDirectory: true))
        defer { ActivityTrail.store = previousStore }
        let lock: SharedMediaLock = SharedMediaLock.shared(at: store.lockURL)
        defer { lock.release() }

        model.deleteBackup(try item(named: nameOfA, in: model))
        let sweep: Task<SharedMediaStore.SweepResult, Never> = try XCTUnwrap(SharedMediaSweeping.lastStarted, "a sweep was started")
        let result: SharedMediaStore.SweepResult = await sweep.value
        XCTAssertEqual(result.keptEverything, .theStoreIsBusy)
        XCTAssertTrue(FileManager.default.fileExists(atPath: store.fileURL(forChecksum: try XCTUnwrap(checksums["q"])).path))
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertFalse(trail.contains("removed no pictures"), "a busy store writes no trail line")
    }

    func testTheSweepRunsOffTheMainThread() async throws {
        let (root, model) = try await openFixture()
        try writeTheSweepRecord(in: root)
        model.deleteBackup(try item(named: nameOfA, in: model))
        _ = await SharedMediaSweeping.lastStarted?.value
        XCTAssertEqual(SharedMediaSweeping.lastRanOnTheMainThread, false)
    }

    // MARK: - A picture listed again waits again (785b-8 review 1, L1)

    /// The review's sequence. A backup listing `x` was deleted and a sweep
    /// found `x` unneeded 15 days ago; a new backup C listed `x` again 3 days
    /// ago (reusing the store file); every sweep while C was here found the
    /// store busy; C is deleted now. The wait runs from the LATEST moment `x`
    /// stopped being needed, so the delete's sweep keeps `x`.
    func testAPictureListedAgainWaitsAgainAfterItsBackupIsDeleted() async throws {
        let root: URL = try makeFixtureWithAPictureListedAgain()
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: root.appendingPathComponent("courses"))
        let x: URL = store.fileURL(forChecksum: try XCTUnwrap(checksums["x"]))

        let lock: SharedMediaLock = SharedMediaLock.shared(at: store.lockURL)
        let model: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        model.chooseWorkspace(at: root)
        let openingSweep: SharedMediaStore.SweepResult? = await SharedMediaSweeping.lastStarted?.value
        XCTAssertEqual(openingSweep?.keptEverything, .theStoreIsBusy, "every sweep while C was here was blocked")
        lock.release()

        model.deleteBackup(try item(named: nameOfC, in: model))
        let deletesSweep: SharedMediaStore.SweepResult? = await SharedMediaSweeping.lastStarted?.value
        XCTAssertNil(deletesSweep?.keptEverything, "the delete's sweep ran")
        XCTAssertTrue(FileManager.default.fileExists(atPath: x.path), "x waits again from the delete's sweep, not from 15 days ago")
    }

    // MARK: - Functions

    /// The fixture, opened in a window, and the sweep that opening starts
    /// awaited, so the door's own sweep is the one that decides.
    private func openFixture() async throws -> (URL, WorkspaceModel) {
        let root: URL = try makeFixture()
        let model: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        model.chooseWorkspace(at: root)
        _ = await SharedMediaSweeping.lastStarted?.value
        SharedMediaSweeping.lastStarted = nil
        return (root, model)
    }

    /// A working folder with ICS3U and: A (p, q, r, s), B (p), another
    /// computer's small backup (s), another computer's list whose zip is not
    /// here, written 2 hours ago (r), three whole menu copies after B (so
    /// A is the oldest of five), and one whole teacher's backup. Written 16
    /// days ago by this computer, so nothing young holds a picture but the
    /// lists the fixture means to.
    private func makeFixture() throws -> URL {
        let root: URL = try makeWorkingFolder()
        let courses: URL = root.appendingPathComponent("courses")
        let course: URL = courses.appendingPathComponent("ICS3U")

        var pictures: [String: Data] = [:]
        for name in ["p", "q", "r", "s"] {
            pictures[name] = SharedMediaTestFiles.randomData(4000)
        }
        let rules: SharedMediaStore.ArchiveRules = CourseArchiver.archiveRules(forFolderAt: course)
        let past: Date = Date().addingTimeInterval(-16 * 86_400)
        let twoHoursAgo: Date = Date().addingTimeInterval(-2 * 3600)
        let here: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: courses, clock: { past }, computer: SharedMediaStore.thisComputer)
        let there: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: courses, clock: { past }, computer: "another-computer")
        let thereLately: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: courses, clock: { twoHoursAgo }, computer: "another-computer")

        try putMedia(["p", "q", "r", "s"], of: pictures, in: course)
        let a: SharedMediaStore.Written = try here.writeSmallBackup(courseFolderURL: course, courseCode: "ICS3U", zipName: nameOfA, rules: rules)
        for file in a.list.media {
            let name: String = String(file.path.dropFirst("Media/".count).dropLast(".png".count))
            checksums[name] = file.sha256
        }
        try putMedia(["p"], of: pictures, in: course)
        _ = try here.writeSmallBackup(courseFolderURL: course, courseCode: "ICS3U", zipName: nameOfB, rules: rules)
        try putMedia(["s"], of: pictures, in: course)
        _ = try there.writeSmallBackup(courseFolderURL: course, courseCode: "ICS3U", zipName: nameOfTheOtherComputers, rules: rules)
        try putMedia(["r"], of: pictures, in: course)
        let lately: SharedMediaStore.Written = try thereLately.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U", zipName: nameOfTheListWithoutItsZip, rules: rules
        )
        try FileManager.default.removeItem(at: lately.zipURL)
        try putMedia(["p"], of: pictures, in: course)

        let backups: URL = courses.appendingPathComponent("_backups/ICS3U")
        for stamp in ["2026-11-12_090000", "2026-11-12_090001", "2026-11-12_090002"] {
            try Data(repeating: 1, count: 100).write(to: backups.appendingPathComponent("ICS3U_backup_\(stamp)_menu-section1.zip"))
        }
        try Data(repeating: 2, count: 100).write(to: backups.appendingPathComponent(nameOfAWholeBackup))
        return root
    }

    /// A scratch working folder holding the course ICS3U, with no backups.
    private func makeWorkingFolder() throws -> URL {
        let root: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("sweep-doors-\(UUID().uuidString)", isDirectory: true)
        rootURL = root
        let course: URL = root.appendingPathComponent("courses/ICS3U")
        try FileManager.default.createDirectory(at: course.appendingPathComponent("section1"), withIntermediateDirectories: true)
        FileManager.default.createFile(atPath: root.appendingPathComponent("preview.sh").path, contents: Data())
        try Data("# lesson\n".utf8).write(to: course.appendingPathComponent("section1/index.md"))
        let values: [String: Any] = [
            "course_code": "ICS3U", "course_name": "Intro to Comp Sci", "section_numbers": [1], "num_sections": 1,
        ]
        try JSONSerialization.data(withJSONObject: values).write(to: course.appendingPathComponent("course_config.json"))
        return root
    }

    /// The review's sequence up to C's delete: A (x) written 20 days ago
    /// and its zip removed; a sweep 15 days ago that found x unneeded; C (x)
    /// written 3 days ago by this computer, so neither C's list copy nor its
    /// finished pending list still holds x once C's zip is gone.
    private func makeFixtureWithAPictureListedAgain() throws -> URL {
        let root: URL = try makeWorkingFolder()
        let courses: URL = root.appendingPathComponent("courses")
        let course: URL = courses.appendingPathComponent("ICS3U")
        let rules: SharedMediaStore.ArchiveRules = CourseArchiver.archiveRules(forFolderAt: course)
        let twentyDaysAgo: Date = Date().addingTimeInterval(-20 * 86_400)
        let fifteenDaysAgo: Date = Date().addingTimeInterval(-15 * 86_400)
        let threeDaysAgo: Date = Date().addingTimeInterval(-3 * 86_400)
        try putMedia(["x"], of: ["x": SharedMediaTestFiles.randomData(4000)], in: course)

        let a: SharedMediaStore.Written = try SharedMediaStore(coursesDirectoryURL: courses, clock: { twentyDaysAgo })
            .writeSmallBackup(courseFolderURL: course, courseCode: "ICS3U", zipName: nameOfA, rules: rules)
        for file in a.list.media {
            checksums["x"] = file.sha256
        }
        try FileManager.default.removeItem(at: a.zipURL)
        let firstFound: SharedMediaStore.SweepResult = SharedMediaStore(coursesDirectoryURL: courses, clock: { fifteenDaysAgo }).sweep()
        XCTAssertEqual(firstFound.filesFoundUnneededForTheFirstTime, 1, "x was found unneeded 15 days ago")

        _ = try SharedMediaStore(coursesDirectoryURL: courses, clock: { threeDaysAgo })
            .writeSmallBackup(courseFolderURL: course, courseCode: "ICS3U", zipName: nameOfC, rules: rules)
        return root
    }

    /// Makes the course's Media hold exactly the named pictures.
    private func putMedia(_ names: [String], of pictures: [String: Data], in course: URL) throws {
        let media: URL = course.appendingPathComponent("Media")
        try? FileManager.default.removeItem(at: media)
        try FileManager.default.createDirectory(at: media, withIntermediateDirectories: true)
        for name in names {
            try XCTUnwrap(pictures[name]).write(to: media.appendingPathComponent(name + ".png"))
        }
    }

    /// This computer's sweep record: every picture found unneeded 15 days
    /// ago, another computer seen, so the door's own sweep decides.
    private func writeTheSweepRecord(in root: URL) throws {
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: root.appendingPathComponent("courses"))
        let fifteenDaysAgo: Date = Date().addingTimeInterval(-15 * 86_400)
        var since: [String: Date] = [:]
        for (_, checksum) in checksums {
            since[String(checksum.prefix(2)) + "/" + checksum] = fifteenDaysAgo
        }
        let decision: SharedMediaSweepRule.Decision = SharedMediaSweepRule.Decision(
            keptEverything: nil, entriesToDelete: [], listFilesToRemove: [], unneededSince: since,
            sharedWithAnotherComputer: true, listsFirstSeen: [:], leftoversToRemove: []
        )
        try SharedMediaStore.encodeSweepRecord(decision, computer: SharedMediaStore.thisComputer).write(to: store.sweepRecordURL)
    }

    private func backupURL(_ name: String, in root: URL) -> URL {
        return root.appendingPathComponent("courses/_backups/ICS3U").appendingPathComponent(name)
    }

    private func item(named name: String, in model: WorkspaceModel) throws -> BackupItem {
        for item in model.backupItems where item.fileURL.lastPathComponent == name {
            return item
        }
        throw XCTSkip("no backup named \(name) is listed")
    }

    private func theCourse(in model: WorkspaceModel) throws -> Course {
        for course in model.courses where course.code == "ICS3U" {
            return course
        }
        throw XCTSkip("the course is not listed")
    }

    /// `q`'s store file is gone; `p`, `r` and `s` are there.
    /// q goes with A; after a delete, A's step holds q while it can be
    /// undone (#899 U5b), so q stays.
    private func assertOnlyQIsGone(
        in root: URL, unlessHeldByTheDeleteStep: Bool = false, file: StaticString = #filePath, line: UInt = #line
    ) throws {
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: root.appendingPathComponent("courses"))
        let q: URL = store.fileURL(forChecksum: try XCTUnwrap(checksums["q"]))
        XCTAssertEqual(
            FileManager.default.fileExists(atPath: q.path), unlessHeldByTheDeleteStep,
            "q, needed by A alone", file: file, line: line
        )
        for picture in ["p", "r", "s"] {
            let url: URL = store.fileURL(forChecksum: try XCTUnwrap(checksums[picture]))
            XCTAssertEqual(
                SharedMediaTestFiles.checksum(of: try Data(contentsOf: url)), checksums[picture],
                "\(picture) is there byte for byte", file: file, line: line
            )
        }
    }

    /// B and the other computer's backup restore whole.
    private func assertTheOtherBackupsRestoreWhole(in root: URL) throws {
        let courses: URL = root.appendingPathComponent("courses")
        for name in [nameOfB, nameOfTheOtherComputers] {
            let restored: RestoreSwap.Restored = try WholeCourseRestore.restore(
                fromZipAt: backupURL(name, in: root), courseCode: "ICS3U", coursesDirectoryURL: courses
            )
            XCTAssertEqual(restored.picturesNotPutBack, [], "\(name) restores whole")
        }
    }

    private func keptLineCount() -> Int {
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        return trail.components(separatedBy: "removed no pictures: ").count - 1
    }
}
