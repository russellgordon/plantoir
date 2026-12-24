import CryptoKit
import Darwin
import XCTest
@testable import QuartzTeachers

/// The shared Media store through a real working folder (#785, piece 785a).
///
/// What matters most here, since a small backup may be a teacher's only copy
/// of last week's course: it must restore to exactly what a whole zip would
/// have restored; a store file is whole or absent; a missing or damaged one
/// is NAMED; the sweep never runs while a backup or a restore holds the
/// store, and never deletes what a backup or a step on the Undo list still
/// names.
final class SharedMediaStoreTests: XCTestCase {

    // MARK: - Stored properties

    private var topURL: URL = URL(fileURLWithPath: "/")

    // MARK: - Functions

    override func setUpWithError() throws {
        topURL = FileManager.default.temporaryDirectory
            .appendingPathComponent("shared-media-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: topURL, withIntermediateDirectories: true)
    }

    override func tearDownWithError() throws {
        // A test that locks a course unlocks everything under its folder
        // first, so nothing undeletable is left on this Mac (785b-5b0).
        ReferenceLock.clearLock(at: topURL)
        try? FileManager.default.removeItem(at: topURL)
    }

    // MARK: - Byte for byte

    /// The REAL whole backup (`CourseArchiver.backingUp`) and a small backup
    /// of the same course, both unpacked as a restore unpacks them, and the
    /// two trees compared: names, kinds, bytes and permissions. Media dates
    /// are compared with the ORIGINAL files, which the small restore puts
    /// back exactly (a whole zip keeps DOS time in two-second steps).
    func testASmallBackupRestoresExactlyWhatAWholeZipRestores() async throws {
        let courses: URL = topURL.appendingPathComponent("courses")
        let course: URL = try SharedMediaTestFiles.makeAwkwardCourse(in: courses)

        let wholeURL: URL = try await CourseArchiver.backingUp(
            courseDirectoryPath: course.path, code: "ICS3U", coursesDirectoryPath: courses.path, for: .teacherPressedBackUp
        )
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: courses)
        let name: String = "ICS3U_backup_2026-11-13_183800_menu-section1_shared-media.zip"
        let written: SharedMediaStore.Written = try store.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U", zipName: name,
            rules: CourseArchiver.archiveRules(forFolderAt: course)
        )
        let entries: String = SharedMediaTestFiles.zipEntries(written.zipURL)
        XCTAssertFalse(entries.contains("ICS3U/Media/"), "a small backup holds no Media entry")
        XCTAssertTrue(entries.contains(SharedMediaList.nameInsideTheZip), "and holds its list")

        let wholeOut: URL = topURL.appendingPathComponent("whole-out")
        let smallOut: URL = topURL.appendingPathComponent("small-out")
        XCTAssertTrue(SharedMediaTestFiles.unpack(wholeURL, into: wholeOut))
        XCTAssertTrue(SharedMediaTestFiles.unpack(written.zipURL, into: smallOut))
        let list: SharedMediaList = try XCTUnwrap(try SharedMediaStore.list(inUnpackedBackupAt: smallOut, backupFileName: "small"))
        XCTAssertNil(try SharedMediaStore.list(inUnpackedBackupAt: wholeOut, backupFileName: "whole"), "a whole zip carries no list")
        let payload: URL = smallOut.appendingPathComponent("ICS3U")
        let restore: SharedMediaRestore = store.beginRestore(of: list, currentCourseFolderURL: course)
        XCTAssertEqual(restore.missing, [])
        let filled: SharedMediaRestore.Filled = try restore.fill(intoCourseAt: payload, backupFileName: name)
        restore.end()
        XCTAssertEqual(filled.missing, [])
        XCTAssertFalse(
            FileManager.default.fileExists(atPath: payload.appendingPathComponent(SharedMediaList.nameInsideTheZip).path),
            "the restored course carries no file the teacher did not make"
        )

        // Keyed by the names' BYTES: Swift's String equality treats the two
        // Unicode forms of a name as one, and so could not see a precomposed
        // name come back decomposed (#785 implementation review, W2).
        let small: [[UInt8]: SharedMediaTestFiles.Node] = SharedMediaTestFiles.tree(payload)
        let whole: [[UInt8]: SharedMediaTestFiles.Node] = SharedMediaTestFiles.tree(wholeOut.appendingPathComponent("ICS3U"))
        XCTAssertEqual(SharedMediaTestFiles.differences(small, whole), [])
        XCTAssertEqual(small.count, whole.count)
        XCTAssertNotNil(small[Array("Media/empty folder".utf8)], "an empty folder comes back")
        XCTAssertNil(small[Array("Media/build/left out.png".utf8)], "what the whole zip leaves out, the small one leaves out")
        XCTAssertNil(small[Array("Media/sub/.DS_Store".utf8)])
        XCTAssertNotNil(small[Array("Media/.hidden".utf8)], "hidden files come back")
        XCTAssertNotNil(small[Array("Media/real folder/inner.png".utf8)], "a folder a link sorted before comes back (W1)")
        XCTAssertNotNil(small[Array("Media/a link to the real folder/inner.png".utf8)], "and the link's copy too, as the whole zip has it")
        XCTAssertNotNil(small[Array("Media/link to outside/far.png".utf8)], "a link to a folder outside the course")
        XCTAssertNotNil(small[Array("Media/caf\u{00E9}/cr\u{00E8}me.png".utf8)], "a precomposed name keeps its bytes (W2)")
        XCTAssertNil(small[Array("Media/cafe\u{0301}/cre\u{0300}me.png".utf8)], "and is not decomposed")
        XCTAssertNotNil(small[Array("Media/\u{0308}Bild.png".utf8)], "a name that begins with a combining mark comes back (N1)")
        XCTAssertNotNil(small[Array("Media/\u{0301}dir/\u{0301}lead.png".utf8)], "and so does a folder whose name does")
        XCTAssertGreaterThan(small.count, 100, "the comparison saw the awkward course, its loop included")

        let original: [[UInt8]: SharedMediaTestFiles.Node] = SharedMediaTestFiles.tree(course)
        for (path, node) in small where node.kind == "file" && path.starts(with: Array("Media/".utf8)) {
            if let restoredDate = node.modified, let originalNode = original[path], originalNode.kind == "file",
               let originalDate = originalNode.modified {
                XCTAssertEqual(
                    restoredDate.timeIntervalSince1970, originalDate.timeIntervalSince1970, accuracy: 0.002,
                    "\(SharedMediaTestFiles.shown(path)) comes back with its own date"
                )
            }
        }
    }

    func testASecondBackupAddsOnlyWhatChanged() throws {
        let courses: URL = topURL.appendingPathComponent("courses")
        let course: URL = try SharedMediaTestFiles.makeAwkwardCourse(in: courses)
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: courses)
        let rules: SharedMediaStore.ArchiveRules = CourseArchiver.archiveRules(forFolderAt: course)
        let first: SharedMediaStore.Written = try store.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U",
            zipName: "ICS3U_backup_2026-11-13_183800_menu-section1_shared-media.zip", rules: rules
        )
        XCTAssertGreaterThan(first.filesAdded, 5)
        XCTAssertGreaterThan(first.filesAlreadyKept + first.filesAdded, 0)
        let second: SharedMediaStore.Written = try store.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U",
            zipName: "ICS3U_backup_2026-11-13_183801_menu-section1_shared-media.zip", rules: rules
        )
        XCTAssertEqual(second.filesAdded, 0, "an unchanged course adds nothing to the store")
        try SharedMediaTestFiles.write(SharedMediaTestFiles.randomData(4000), to: course.appendingPathComponent("Media/sub/c.jpg"))
        let third: SharedMediaStore.Written = try store.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U",
            zipName: "ICS3U_backup_2026-11-13_183802_menu-section1_shared-media.zip", rules: rules
        )
        XCTAssertEqual(third.filesAdded, 1, "one changed picture adds one file")
        try FileManager.default.moveItem(
            at: course.appendingPathComponent("Media/private.png"), to: course.appendingPathComponent("Media/renamed.png")
        )
        let fourth: SharedMediaStore.Written = try store.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U",
            zipName: "ICS3U_backup_2026-11-13_183803_menu-section1_shared-media.zip", rules: rules
        )
        XCTAssertEqual(fourth.filesAdded, 0, "a renamed picture adds nothing")
        XCTAssertThrowsError(try store.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U",
            zipName: "ICS3U_backup_2026-11-13_183803_menu-section1_shared-media.zip", rules: rules
        )) { (error: Error) in
            XCTAssertEqual(
                error as? SharedMediaStore.Problem,
                .nameAlreadyTaken("ICS3U_backup_2026-11-13_183803_menu-section1_shared-media.zip")
            )
        }
        XCTAssertThrowsError(try store.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U",
            zipName: "ICS3U_backup_2026-11-13_183804_menu-section1.zip", rules: rules
        ), "a whole backup's name is never written small")
    }

    // MARK: - Interrupted writes

    /// A backup stopped at each point, as a crash stops it (nothing tidied),
    /// then swept again and again over four days: every published backup
    /// stays whole, and one that never published leaves nothing behind.
    func testACrashAtEveryPointLeavesEveryPublishedBackupWhole() throws {
        let points: [SharedMediaStore.WritePoint] = [.pendingWritten, .mediaStored, .zipWritten, .listCopied, .zipPublished]
        for point in points {
            let courses: URL = topURL.appendingPathComponent("crash-\(point)/courses")
            let course: URL = try SharedMediaTestFiles.makeAwkwardCourse(in: courses)
            let clock: SharedMediaTestClock = SharedMediaTestClock()
            let crashing: SharedMediaStore = SharedMediaStore(
                coursesDirectoryURL: courses,
                clock: { clock.now },
                processIsRunning: { (_: Int32, _: String?) -> Bool in false },
                hooks: SharedMediaStore.Hooks(
                    reached: { (reached: SharedMediaStore.WritePoint) throws in
                        if reached == point {
                            throw SharedMediaTestFiles.Stopped()
                        }
                    },
                    copiedIntoTheStore: { (_: URL) in },
                    tidiesUpAfterAFailure: false
                )
            )
            let name: String = "ICS3U_backup_2026-11-13_183800_menu-section1_shared-media.zip"
            XCTAssertThrowsError(try crashing.writeSmallBackup(
                courseFolderURL: course, courseCode: "ICS3U", zipName: name,
                rules: CourseArchiver.archiveRules(forFolderAt: course)
            ), "\(point): stopped")
            let sweeper: SharedMediaStore = SharedMediaStore(
                coursesDirectoryURL: courses, clock: { clock.now },
                processIsRunning: { (_: Int32, _: String?) -> Bool in false }
            )
            let zipURL: URL = courses.appendingPathComponent("_backups/ICS3U/\(name)")
            let published: Bool = FileManager.default.fileExists(atPath: zipURL.path)
            XCTAssertEqual(published, point == .zipPublished, "\(point)")
            let start: Date = clock.now
            for hours in [0.0, 25.0, 50.0, 75.0, 100.0] {
                clock.now = start.addingTimeInterval(hours * 3600)
                sweeper.sweep()
                XCTAssertTrue(
                    try SharedMediaTestFiles.everySmallBackupIsWhole(sweeper, course: "ICS3U"),
                    "\(point): every published backup is whole after the sweep \(hours) h on"
                )
            }
            if published {
                let list: SharedMediaList = try SharedMediaStore.list(insideZipAt: zipURL)
                XCTAssertEqual(sweeper.pathsNotHeld(by: list), [], "\(point): the published backup keeps every file")
            } else {
                XCTAssertEqual(SharedMediaTestFiles.storeEntryCount(sweeper), 0, "\(point): nothing is left behind")
                XCTAssertEqual(SharedMediaTestFiles.leftoverCount(sweeper, course: "ICS3U"), 0, "\(point): no unpublished zip or list folder")
            }
        }
    }

    func testACopyThatDoesNotMatchFailsTheBackupAndPublishesNothing() throws {
        let courses: URL = topURL.appendingPathComponent("courses")
        let course: URL = try SharedMediaTestFiles.makeAwkwardCourse(in: courses)
        let damaging: SharedMediaStore = SharedMediaStore(
            coursesDirectoryURL: courses,
            hooks: SharedMediaStore.Hooks(
                reached: { (_: SharedMediaStore.WritePoint) throws in },
                copiedIntoTheStore: { (temporary: URL) in
                    try? Data("damaged".utf8).write(to: temporary)
                },
                tidiesUpAfterAFailure: true
            )
        )
        XCTAssertThrowsError(try damaging.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U",
            zipName: "ICS3U_backup_2026-11-13_183800_menu-section1_shared-media.zip",
            rules: CourseArchiver.archiveRules(forFolderAt: course)
        )) { (error: Error) in
            guard case .storeCopyDidNotMatch = error as? SharedMediaStore.Problem else {
                XCTFail("expected storeCopyDidNotMatch, got \(error)")
                return
            }
        }
        XCTAssertEqual(SharedMediaTestFiles.storeEntryCount(damaging), 0, "nothing under a checksum's name")
        let folder: [String] = (try? FileManager.default.contentsOfDirectory(
            atPath: courses.appendingPathComponent("_backups/ICS3U").path
        )) ?? []
        XCTAssertEqual(folder, [], "no zip published")
        XCTAssertEqual((try? FileManager.default.contentsOfDirectory(atPath: damaging.pendingURL.path)) ?? [], [])
    }

    func testAPictureThatChangesWhileBeingSavedIsNamed() throws {
        let courses: URL = topURL.appendingPathComponent("courses")
        let course: URL = courses.appendingPathComponent("ICS3U")
        try SharedMediaTestFiles.write(Data("{}".utf8), to: course.appendingPathComponent("course_config.json"))
        let picture: URL = course.appendingPathComponent("Media/unit 2/graph.png")
        try SharedMediaTestFiles.write(SharedMediaTestFiles.randomData(5000), to: picture)
        let changing: SharedMediaStore = SharedMediaStore(
            coursesDirectoryURL: courses,
            hooks: SharedMediaStore.Hooks(
                reached: { (_: SharedMediaStore.WritePoint) throws in },
                copiedIntoTheStore: { (temporary: URL) in
                    try? Data("damaged".utf8).write(to: temporary)
                    try? Data("changed".utf8).write(to: picture)
                },
                tidiesUpAfterAFailure: true
            )
        )
        XCTAssertThrowsError(try changing.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U",
            zipName: "ICS3U_backup_2026-11-13_183800_menu-section1_shared-media.zip",
            rules: CourseArchiver.archiveRules(forFolderAt: course)
        )) { (error: Error) in
            XCTAssertEqual(error as? SharedMediaStore.Problem, .mediaChangedWhileBeingSaved("unit 2/graph.png"))
        }
    }

    /// A store file damaged after it was written (a power cut, a failing
    /// disk): a restore names it as missing rather than writing wrong bytes,
    /// takes the course's own copy when it has the same bytes, and the next
    /// backup replaces the damaged file.
    func testADamagedStoreFileIsNamedMissingAndTheNextBackupMendsIt() throws {
        let courses: URL = topURL.appendingPathComponent("courses")
        let course: URL = try SharedMediaTestFiles.makeAwkwardCourse(in: courses)
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: courses)
        let rules: SharedMediaStore.ArchiveRules = CourseArchiver.archiveRules(forFolderAt: course)
        let first: SharedMediaStore.Written = try store.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U",
            zipName: "ICS3U_backup_2026-11-13_183800_menu-section1_shared-media.zip", rules: rules
        )
        var damagedFile: SharedMediaList.MediaFile? = nil
        for file in first.list.media where file.path == "Media/sub/c.jpg" {
            damagedFile = file
        }
        let target: SharedMediaList.MediaFile = try XCTUnwrap(damagedFile)
        try Data(count: Int(target.size)).write(to: store.fileURL(forChecksum: target.sha256))

        let noCourse: SharedMediaRestore = store.beginRestore(of: first.list, currentCourseFolderURL: nil)
        XCTAssertTrue(noCourse.missing.contains("Media/sub/c.jpg"), "named, by its path")
        for path in noCourse.missing {
            XCTAssertTrue(path.hasSuffix("/sub/c.jpg"), "only the damaged file, wherever a link also leads to it: \(path)")
        }
        XCTAssertTrue(noCourse.canBeRestored)
        let payload: URL = topURL.appendingPathComponent("staging/ICS3U")
        let filled: SharedMediaRestore.Filled = try noCourse.fill(intoCourseAt: payload, backupFileName: "x")
        noCourse.end()
        XCTAssertEqual(filled.missing, noCourse.missing, "named again, never skipped")
        XCTAssertFalse(FileManager.default.fileExists(atPath: payload.appendingPathComponent("Media/sub/c.jpg").path))

        let withCourse: SharedMediaRestore = store.beginRestore(of: first.list, currentCourseFolderURL: course)
        XCTAssertEqual(withCourse.missing, [], "the course's own copy of the same bytes is used")
        withCourse.end()

        let mended: SharedMediaStore.Written = try store.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U",
            zipName: "ICS3U_backup_2026-11-13_183801_menu-section1_shared-media.zip", rules: rules
        )
        XCTAssertEqual(mended.filesAdded, 1)
        XCTAssertEqual(store.pathsNotHeld(by: first.list), [])
    }

    // MARK: - The sweep and Undo's seam (#899)

    /// Two pictures enter the store at the same moment. The backup naming
    /// both is deleted (to the Trash, by Undo); Undo keeps one of them. The
    /// one Undo names survives every sweep for 61 days by the Undo list's own
    /// written moment; the other, of the same age, goes a day after a sweep
    /// first finds it unneeded.
    func testAFileAnUndoStepNamesSurvivesASweepAndOneOfTheSameAgeDoesNot() throws {
        let courses: URL = topURL.appendingPathComponent("courses")
        let course: URL = courses.appendingPathComponent("ICS3U")
        try SharedMediaTestFiles.write(Data("{}".utf8), to: course.appendingPathComponent("course_config.json"))
        try SharedMediaTestFiles.write(SharedMediaTestFiles.randomData(10_000), to: course.appendingPathComponent("Media/kept for undo.png"))
        try SharedMediaTestFiles.write(SharedMediaTestFiles.randomData(10_000), to: course.appendingPathComponent("Media/not kept.png"))
        let clock: SharedMediaTestClock = SharedMediaTestClock()
        let start: Date = clock.now
        let store: SharedMediaStore = SharedMediaStore(
            coursesDirectoryURL: courses, clock: { clock.now }, computer: "THIS-MAC",
            processIsRunning: { (_: Int32, _: String?) -> Bool in false }
        )
        let written: SharedMediaStore.Written = try store.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U",
            zipName: "ICS3U_backup_2026-11-13_183800_assistant-section1_shared-media.zip",
            rules: CourseArchiver.archiveRules(forFolderAt: course)
        )
        var keptChecksum: String = ""
        var otherChecksum: String = ""
        for file in written.list.media {
            if file.path == "Media/kept for undo.png" {
                keptChecksum = file.sha256
            } else {
                otherChecksum = file.sha256
            }
        }
        try store.keepForUndo(stepID: "THIS-MAC-41", checksums: [keptChecksum], writtenAt: start)
        try FileManager.default.removeItem(at: written.zipURL)
        let kept: URL = store.fileURL(forChecksum: keptChecksum)
        let other: URL = store.fileURL(forChecksum: otherChecksum)

        clock.now = start.addingTimeInterval(2 * 86_400)
        XCTAssertEqual(store.sweep().filesDeleted, 0, "nothing goes the first time it is found unneeded")
        XCTAssertTrue(FileManager.default.fileExists(atPath: other.path))
        clock.now = start.addingTimeInterval(3 * 86_400 + 3600)
        XCTAssertEqual(store.sweep().filesDeleted, 1)
        XCTAssertFalse(FileManager.default.fileExists(atPath: other.path), "the unreferenced one of the same age is gone")
        XCTAssertTrue(FileManager.default.fileExists(atPath: kept.path), "the one an Undo step names survives")
        clock.now = start.addingTimeInterval(30 * 86_400)
        store.sweep()
        XCTAssertTrue(FileManager.default.fileExists(atPath: kept.path), "and at 30 days")
        clock.now = start.addingTimeInterval(45 * 86_400)
        store.sweep()
        XCTAssertTrue(FileManager.default.fileExists(atPath: kept.path), "and at 45 days, within the journal's grace (#899)")
        clock.now = start.addingTimeInterval(61 * 86_400 + 60)
        store.sweep()
        XCTAssertTrue(FileManager.default.fileExists(atPath: kept.path), "found unneeded at 61 days, kept that day")
        XCTAssertFalse(FileManager.default.fileExists(
            atPath: store.listsURL.appendingPathComponent("undo-THIS-MAC-41.json").path
        ), "the expired Undo list is removed")
        clock.now = start.addingTimeInterval(62 * 86_400 + 120)
        store.sweep()
        XCTAssertFalse(FileManager.default.fileExists(atPath: kept.path), "a day after its Undo list expired, it goes")
        XCTAssertThrowsError(try store.keepForUndo(stepID: "../escape", checksums: [], writtenAt: start))
    }

    func testAnotherComputersUndoListKeepsItsFilesHereUntilReleased() throws {
        let courses: URL = topURL.appendingPathComponent("courses")
        let course: URL = courses.appendingPathComponent("ICS3U")
        try SharedMediaTestFiles.write(Data("{}".utf8), to: course.appendingPathComponent("course_config.json"))
        try SharedMediaTestFiles.write(SharedMediaTestFiles.randomData(500), to: course.appendingPathComponent("Media/a.png"))
        let clock: SharedMediaTestClock = SharedMediaTestClock()
        let start: Date = clock.now
        let here: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: courses, clock: { clock.now }, computer: "THIS-MAC")
        let there: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: courses, clock: { clock.now }, computer: "OTHER-MAC")
        let written: SharedMediaStore.Written = try there.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U",
            zipName: "ICS3U_backup_2026-11-13_183800_assistant-section1_shared-media.zip",
            rules: CourseArchiver.archiveRules(forFolderAt: course)
        )
        try there.keepForUndo(stepID: "OTHER-MAC-7", checksums: written.list.checksums, writtenAt: start)
        try FileManager.default.removeItem(at: written.zipURL)
        for days in [2.0, 4.0, 6.0] {
            clock.now = start.addingTimeInterval(days * 86_400)
            here.sweep()
        }
        XCTAssertEqual(here.pathsNotHeld(by: written.list), [], "another computer's Undo list keeps its files on this one")
        there.releaseForUndo(stepID: "OTHER-MAC-7")
        clock.now = start.addingTimeInterval(7 * 86_400)
        here.sweep()
        clock.now = start.addingTimeInterval(8 * 86_400 + 60)
        here.sweep()
        XCTAssertEqual(here.pathsNotHeld(by: written.list), [], "another computer has written here, so a day is not enough")
        clock.now = start.addingTimeInterval(21 * 86_400 + 120)
        here.sweep()
        XCTAssertEqual(here.pathsNotHeld(by: written.list).count, 1, "released, it goes fourteen days after it is found unneeded")
    }

    // MARK: - The lock

    /// A restore that holds the store through a symbolic link, or through
    /// the same path in another case, holds off a sweep through the real
    /// path; so does a backup in flight.
    func testTheSweepNeverRunsWhileARestoreOrABackupHoldsTheStore() throws {
        let courses: URL = topURL.appendingPathComponent("folder/courses")
        let course: URL = courses.appendingPathComponent("ICS3U")
        try SharedMediaTestFiles.write(Data("{}".utf8), to: course.appendingPathComponent("course_config.json"))
        try SharedMediaTestFiles.write(SharedMediaTestFiles.randomData(1000), to: course.appendingPathComponent("Media/a.png"))
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: courses)
        let written: SharedMediaStore.Written = try store.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U",
            zipName: "ICS3U_backup_2026-11-13_183800_menu-section1_shared-media.zip",
            rules: CourseArchiver.archiveRules(forFolderAt: course)
        )
        let link: URL = topURL.appendingPathComponent("link")
        XCTAssertEqual(symlink(topURL.appendingPathComponent("folder").path, link.path), 0)
        let throughLink: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: link.appendingPathComponent("courses"))
        let otherCase: URL = URL(fileURLWithPath: courses.path.replacingOccurrences(of: "/folder/", with: "/FOLDER/"))
        let throughCase: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: otherCase)

        let holding: SharedMediaRestore = throughLink.beginRestore(of: written.list, currentCourseFolderURL: nil)
        XCTAssertEqual(store.sweep().keptEverything, .theStoreIsBusy)
        if FileManager.default.fileExists(atPath: otherCase.path) {
            XCTAssertEqual(throughCase.sweep().keptEverything, .theStoreIsBusy, "the same folder in another case")
        }
        holding.end()
        XCTAssertNil(store.sweep().keptEverything)

        let during: SharedMediaTestBox = SharedMediaTestBox()
        let writer: SharedMediaStore = SharedMediaStore(
            coursesDirectoryURL: throughLink.coursesDirectoryURL,
            hooks: SharedMediaStore.Hooks(
                reached: { (point: SharedMediaStore.WritePoint) throws in
                    if point == .mediaStored {
                        during.result = store.sweep()
                    }
                },
                copiedIntoTheStore: { (_: URL) in },
                tidiesUpAfterAFailure: true
            )
        )
        _ = try writer.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U",
            zipName: "ICS3U_backup_2026-11-13_183801_menu-section1_shared-media.zip",
            rules: CourseArchiver.archiveRules(forFolderAt: course)
        )
        XCTAssertEqual(during.result?.keptEverything, .theStoreIsBusy, "a sweep during a backup deletes nothing")
    }

    // MARK: - What the sweep cannot read

    func testABackupInTheCloudOrDamagedStopsTheSweep() throws {
        let courses: URL = topURL.appendingPathComponent("courses")
        let course: URL = courses.appendingPathComponent("ICS3U")
        try SharedMediaTestFiles.write(Data("{}".utf8), to: course.appendingPathComponent("course_config.json"))
        try SharedMediaTestFiles.write(SharedMediaTestFiles.randomData(1000), to: course.appendingPathComponent("Media/a.png"))
        let clock: SharedMediaTestClock = SharedMediaTestClock()
        let start: Date = clock.now
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: courses, clock: { clock.now })
        let name: String = "ICS3U_backup_2026-11-13_183800_menu-section1_shared-media.zip"
        let written: SharedMediaStore.Written = try store.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U", zipName: name,
            rules: CourseArchiver.archiveRules(forFolderAt: course)
        )
        let placeholder: URL = written.zipURL.deletingLastPathComponent().appendingPathComponent(".\(name).icloud")
        try FileManager.default.moveItem(at: written.zipURL, to: placeholder)
        for days in [2.0, 4.0, 6.0] {
            clock.now = start.addingTimeInterval(days * 86_400)
            store.sweep()
        }
        XCTAssertEqual(store.pathsNotHeld(by: written.list), [], "a backup in the cloud keeps its pictures through its list copy")
        try FileManager.default.removeItem(at: store.listsURL.appendingPathComponent("backup-\(name).json"))
        clock.now = start.addingTimeInterval(8 * 86_400)
        XCTAssertEqual(store.sweep().keptEverything, .aBackupCouldNotBeRead(name), "with no list copy, nothing is deleted")
        try FileManager.default.removeItem(at: placeholder)
        try Data("not a zip".utf8).write(to: written.zipURL)
        XCTAssertEqual(store.sweep().keptEverything, .aBackupCouldNotBeRead(name), "a damaged zip stops the sweep")
        try FileManager.default.removeItem(at: written.zipURL)
        try Data("{\"format\": 2}".utf8).write(to: store.listsURL.appendingPathComponent("undo-LATER-1.json"))
        XCTAssertEqual(store.sweep().keptEverything, .aListCouldNotBeRead("lists/undo-LATER-1.json"))
        XCTAssertEqual(store.pathsNotHeld(by: written.list), [])
    }

    func testAListThatPointsOutsideMediaIsRefused() {
        // The last is a backslash followed by a combining mark: one
        // Character, which a Character search for a backslash did not find
        // (#785 fix review, N1).
        let unsafe: [String] = [
            "Media/../course_config.json", "/etc/hosts", "Media//x.png", "Media\\x.png", "Pages/x.png", "Media",
            "Media/\\\u{0301}x.png",
        ]
        for path in unsafe {
            let text: String = "{\"format\":1,\"kind\":\"backup\",\"course\":\"X\",\"backup\":\"b\","
                + "\"writtenAt\":\"2026-11-13T18:38:00.000Z\",\"host\":\"h\",\"folders\":[],\"media\":[{\"path\":"
                + "\"\(path.replacingOccurrences(of: "\\", with: "\\\\"))\",\"sha256\":\"\(String(repeating: "a", count: 64))\","
                + "\"size\":1,\"modified\":\"2026-11-13T18:38:00.000Z\",\"mode\":420}]}"
            XCTAssertThrowsError(try SharedMediaList.decoded(from: Data(text.utf8)), path)
            if path != "Media" {
                XCTAssertFalse(SharedMediaList.isSafeMediaPath(path), path)
            }
        }
    }

    /// Paths are judged and split on the `/` BYTE (#785 fix review, N1): a
    /// `/` followed by a combining mark is one Character.
    func testAPathIsSplitOnTheSlashByte() {
        XCTAssertTrue(SharedMediaList.isSafeMediaPath("Media/\u{0308}Bild.png"))
        XCTAssertTrue(SharedMediaList.isSafeMediaPath("Media/combo/\u{0301}lead.png"))
        XCTAssertEqual(SharedMediaRestore.folderPart(of: "Media/sub/\u{0308}x.png"), "Media/sub")
        XCTAssertEqual(SharedMediaRestore.folderPart(of: "Media/\u{0308}x.png"), "Media")
        XCTAssertEqual(SharedMediaRestore.folderPart(of: "x.png"), "")
    }

    /// A list this version would refuse to read is never published as a
    /// backup that was made (#785 fix review, N1). A backslash in a Media
    /// name is legal on the mac and refused by the list's path rule, so a
    /// backup of such a course must fail in words and leave no zip, no list
    /// copy and no pending list. Before the fix it was published, and
    /// could not be restored.
    func testABackupWhoseListCouldNotBeReadIsNeverPublished() throws {
        let courses: URL = topURL.appendingPathComponent("courses")
        let course: URL = courses.appendingPathComponent("ICS3U")
        try SharedMediaTestFiles.write(Data("{}".utf8), to: course.appendingPathComponent("course_config.json"))
        try SharedMediaTestFiles.write(
            SharedMediaTestFiles.randomData(500), to: course.appendingPathComponent("Media/back\\slash.png")
        )
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: courses)
        XCTAssertThrowsError(try store.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U",
            zipName: "ICS3U_backup_2026-11-13_183800_menu-section1_shared-media.zip",
            rules: CourseArchiver.archiveRules(forFolderAt: course)
        ))
        let fileManager: FileManager = FileManager.default
        let backupsFolder: URL = courses.appendingPathComponent("_backups/ICS3U")
        let inBackups: [String] = (try? fileManager.contentsOfDirectory(atPath: backupsFolder.path)) ?? []
        XCTAssertEqual(inBackups, [], "no zip, published or not")
        for folder in ["lists", "pending"] {
            let url: URL = courses.appendingPathComponent("_backups/.shared-media").appendingPathComponent(folder)
            let names: [String] = (try? fileManager.contentsOfDirectory(atPath: url.path)) ?? []
            XCTAssertEqual(names, [], "nothing left in \(folder)/")
        }
        XCTAssertEqual(SharedMediaTestFiles.storeEntryCount(store), 0, "nothing copied into the store")
    }

    // MARK: - Two computers on one synced folder (#785 implementation review, W3)

    /// Computer A deletes the only backup naming a picture and finds it
    /// unneeded; a day later computer B makes a backup that lists the same
    /// picture again (copying nothing). An hour on, only B's pending list
    /// has synced to A. A's sweep must keep the picture, and B's restore
    /// find it. Before the fix A deleted it within the hour.
    func testAPictureAnotherComputerHasJustListedAgainIsKept() throws {
        let courses: URL = topURL.appendingPathComponent("courses")
        let course: URL = courses.appendingPathComponent("ICS3U")
        try SharedMediaTestFiles.write(Data("{}".utf8), to: course.appendingPathComponent("course_config.json"))
        try SharedMediaTestFiles.write(SharedMediaTestFiles.randomData(3000), to: course.appendingPathComponent("Media/picture.png"))
        let clock: SharedMediaTestClock = SharedMediaTestClock()
        let start: Date = clock.now
        let a: SharedMediaStore = SharedMediaStore(
            coursesDirectoryURL: courses, clock: { clock.now }, computer: "MAC-A",
            processIsRunning: { (_: Int32, _: String?) -> Bool in false }
        )
        let b: SharedMediaStore = SharedMediaStore(
            coursesDirectoryURL: courses, clock: { clock.now }, computer: "MAC-B",
            processIsRunning: { (_: Int32, _: String?) -> Bool in false }
        )
        let rules: SharedMediaStore.ArchiveRules = CourseArchiver.archiveRules(forFolderAt: course)
        let first: SharedMediaStore.Written = try a.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U",
            zipName: "ICS3U_backup_2026-11-13_090000_menu-section1_shared-media.zip", rules: rules
        )
        try FileManager.default.removeItem(at: first.zipURL)
        clock.now = start.addingTimeInterval(1.1 * 86_400)
        a.sweep()
        clock.now = start.addingTimeInterval(2.1 * 86_400)
        let again: SharedMediaStore.Written = try b.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U",
            zipName: "ICS3U_backup_2026-11-15_110000_menu-section1_shared-media.zip", rules: rules
        )
        XCTAssertEqual(again.filesAdded, 0)
        let aside: URL = topURL.appendingPathComponent("not yet synced")
        try FileManager.default.createDirectory(at: aside, withIntermediateDirectories: true)
        let copy: URL = a.listsURL.appendingPathComponent("backup-\(again.list.backupName).json")
        try FileManager.default.moveItem(at: again.zipURL, to: aside.appendingPathComponent("zip"))
        try FileManager.default.moveItem(at: copy, to: aside.appendingPathComponent("copy"))
        clock.now = start.addingTimeInterval(2.15 * 86_400)
        XCTAssertEqual(a.sweep().filesDeleted, 0, "the picture B relies on is kept")
        try FileManager.default.moveItem(at: aside.appendingPathComponent("zip"), to: again.zipURL)
        try FileManager.default.moveItem(at: aside.appendingPathComponent("copy"), to: copy)
        let restore: SharedMediaRestore = b.beginRestore(of: again.list, currentCourseFolderURL: nil)
        XCTAssertEqual(restore.missing, [], "and B's restore finds it")
        restore.end()
    }

    // MARK: - A crash's leftovers (#785 implementation review, I1)

    /// A backup stopped once its zip is whole under its temporary name and
    /// its list folder is still there, as a crash leaves them: a sweep the
    /// same day keeps both (a writer that young might still be live), a
    /// sweep two days later removes both, and the next backup is whole.
    func testWhatACrashMidZipLeavesIsRemovedAfterADay() throws {
        let courses: URL = topURL.appendingPathComponent("courses")
        let course: URL = try SharedMediaTestFiles.makeAwkwardCourse(in: courses)
        let clock: SharedMediaTestClock = SharedMediaTestClock()
        clock.now = Date()
        let start: Date = clock.now
        let crashing: SharedMediaStore = SharedMediaStore(
            coursesDirectoryURL: courses, clock: { clock.now },
            processIsRunning: { (_: Int32, _: String?) -> Bool in false },
            hooks: SharedMediaStore.Hooks(
                reached: { (point: SharedMediaStore.WritePoint) throws in
                    if point == .zipWritten {
                        throw SharedMediaTestFiles.Stopped()
                    }
                },
                copiedIntoTheStore: { (_: URL) in },
                tidiesUpAfterAFailure: false
            )
        )
        let rules: SharedMediaStore.ArchiveRules = CourseArchiver.archiveRules(forFolderAt: course)
        XCTAssertThrowsError(try crashing.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U",
            zipName: "ICS3U_backup_2026-11-13_183800_menu-section1_shared-media.zip", rules: rules
        ))
        try Data("{}".utf8).write(to: crashing.listsURL.appendingPathComponent(".writing-left-by-a-crash"))
        let left: Int = SharedMediaTestFiles.leftoverCount(crashing, course: "ICS3U")
        XCTAssertGreaterThanOrEqual(left, 3, "an unpublished zip, a list folder and a temporary list")
        let store: SharedMediaStore = SharedMediaStore(
            coursesDirectoryURL: courses, clock: { clock.now },
            processIsRunning: { (_: Int32, _: String?) -> Bool in false }
        )
        store.sweep()
        XCTAssertEqual(SharedMediaTestFiles.leftoverCount(store, course: "ICS3U"), left, "kept the same day")
        clock.now = start.addingTimeInterval(2 * 86_400)
        XCTAssertEqual(store.sweep().leftoversRemoved, left)
        XCTAssertEqual(SharedMediaTestFiles.leftoverCount(store, course: "ICS3U"), 0)
        let healthy: SharedMediaStore.Written = try store.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U",
            zipName: "ICS3U_backup_2026-11-15_183800_menu-section1_shared-media.zip", rules: rules
        )
        XCTAssertEqual(store.pathsNotHeld(by: healthy.list), [])
    }

    // MARK: - The restore door's marker (#785 implementation review, I3)

    func testADoorThatDoesNotPutTheMediaBackIsRefused() throws {
        let courses: URL = topURL.appendingPathComponent("courses")
        let course: URL = try SharedMediaTestFiles.makeAwkwardCourse(in: courses)
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: courses)
        let written: SharedMediaStore.Written = try store.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U",
            zipName: "ICS3U_backup_2026-11-13_183800_menu-section1_shared-media.zip",
            rules: CourseArchiver.archiveRules(forFolderAt: course)
        )
        let staging: URL = topURL.appendingPathComponent("staging")
        XCTAssertTrue(SharedMediaTestFiles.unpack(written.zipURL, into: staging), "unpacked as CourseRestorer.unpack does")
        XCTAssertThrowsError(try SharedMediaStore.refuseUnlessItsMediaWasPutBack(
            unpackedAt: staging, backupFileName: written.list.backupName
        )) { (error: Error) in
            XCTAssertEqual(error as? SharedMediaStore.Problem, .mediaNotPutBack(written.list.backupName))
        }
        let list: SharedMediaList = try XCTUnwrap(try SharedMediaStore.list(inUnpackedBackupAt: staging, backupFileName: written.list.backupName))
        let restore: SharedMediaRestore = store.beginRestore(of: list, currentCourseFolderURL: nil)
        _ = try restore.fill(intoCourseAt: staging.appendingPathComponent("ICS3U"), backupFileName: list.backupName)
        restore.end()
        XCTAssertNoThrow(try SharedMediaStore.refuseUnlessItsMediaWasPutBack(
            unpackedAt: staging, backupFileName: list.backupName
        ), "once the Media is back, the door goes ahead")

        let wholeURL: URL = try wholeZip(of: course, in: courses)
        let wholeStaging: URL = topURL.appendingPathComponent("whole staging")
        XCTAssertTrue(SharedMediaTestFiles.unpack(wholeURL, into: wholeStaging))
        XCTAssertNoThrow(try SharedMediaStore.refuseUnlessItsMediaWasPutBack(
            unpackedAt: wholeStaging, backupFileName: wholeURL.lastPathComponent
        ), "a whole zip carries no marker")
    }

    /// A whole zip of the course, by the same `zip` call `CourseArchiver`
    /// makes, for a test that is not async.
    private func wholeZip(of course: URL, in courses: URL) throws -> URL {
        let zipURL: URL = topURL.appendingPathComponent("whole.zip")
        var arguments: [String] = ["-r", "-q", "-X", zipURL.path, course.lastPathComponent, "-x"]
        arguments.append(contentsOf: CourseArchiver.archiveRules(forFolderAt: course).zipExclusions)
        let result: SharedMediaStore.ProgramResult = SharedMediaStore.run("/usr/bin/zip", arguments, in: courses)
        XCTAssertEqual(result.status, 0)
        return zipURL
    }

    // MARK: - Which folder is Media (#785 implementation review, I2)

    /// Only a folder listed as exactly `Media` is left out. A course whose
    /// folder is spelled `media` keeps it in the zip, as the whole zip's
    /// case-sensitive `zip -x` does, and its list names nothing.
    func testAFolderSpelledOtherwiseStaysInTheZip() throws {
        let courses: URL = topURL.appendingPathComponent("courses")
        let course: URL = courses.appendingPathComponent("ICS3U")
        try SharedMediaTestFiles.write(Data("{}".utf8), to: course.appendingPathComponent("course_config.json"))
        try SharedMediaTestFiles.write(SharedMediaTestFiles.randomData(500), to: course.appendingPathComponent("media/u/p.png"))
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: courses)
        let written: SharedMediaStore.Written = try store.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U",
            zipName: "ICS3U_backup_2026-11-13_183800_menu-section1_shared-media.zip",
            rules: CourseArchiver.archiveRules(forFolderAt: course)
        )
        XCTAssertEqual(written.list.media.count, 0)
        XCTAssertEqual(written.filesAdded, 0)
        XCTAssertTrue(SharedMediaTestFiles.zipEntries(written.zipURL).contains("ICS3U/media/u/p.png"))
    }

    // MARK: - Undo's sentence (785b-4, LOW 1 of 785b-1 to 3 review 2)

    /// A step id Undo should never write is refused with Undo's own
    /// sentence, never a backup's. Matched by its words, the contract's
    /// `couldNotKeepForUndo` read as JSON.
    func testKeepForUndoWithAnUnusableIDSaysUndosSentence() throws {
        let undoSentence: String = try XCTUnwrap(
            SharedMediaContractTests.storeWording()["couldNotKeepForUndo"], "No backups.sharedMedia.wording.couldNotKeepForUndo"
        )
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: topURL.appendingPathComponent("courses"))
        XCTAssertThrowsError(try store.keepForUndo(stepID: "../escape", checksums: [], writtenAt: Date())) { (error: Error) in
            XCTAssertEqual(error.localizedDescription, undoSentence)
        }
    }

    /// The store's folders cannot be made: still Undo's own sentence, never
    /// "The backup could not be saved." and never the system's own words.
    func testKeepForUndoInAFolderThatCannotBeWrittenSaysUndosSentence() throws {
        let undoSentence: String = try XCTUnwrap(
            SharedMediaContractTests.storeWording()["couldNotKeepForUndo"], "No backups.sharedMedia.wording.couldNotKeepForUndo"
        )
        let courses: URL = topURL.appendingPathComponent("courses")
        let backups: URL = courses.appendingPathComponent("_backups")
        try FileManager.default.createDirectory(at: backups, withIntermediateDirectories: true)
        try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: backups.path)
        defer {
            try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: backups.path)
        }
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: courses)
        XCTAssertThrowsError(try store.keepForUndo(stepID: "THIS-MAC-1", checksums: [], writtenAt: Date())) { (error: Error) in
            XCTAssertTrue(error is SharedMediaStore.Problem, "a raw error: \(error)")
            XCTAssertNotEqual(error.localizedDescription, SharedMediaWording.couldNotSave)
            XCTAssertEqual(error.localizedDescription, undoSentence)
        }
    }

    // MARK: - A failure's words (785b-3, review 1)

    /// A program's own error output goes to the trail, and the sentence is
    /// the contract's plain one (THE MODEL, line 4; review 1, MEDIUM 2).
    func testAProgramsOwnErrorGoesToTheTrailNotTheSentence() throws {
        let previous: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: topURL.appendingPathComponent("trail"))
        let courses: URL = topURL.appendingPathComponent("courses")
        let course: URL = try SharedMediaTestFiles.makeAwkwardCourse(in: courses)
        let courseBackups: URL = courses.appendingPathComponent("_backups/ICS3U")
        try FileManager.default.createDirectory(at: courseBackups, withIntermediateDirectories: true)
        try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: courseBackups.path)
        defer {
            try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: courseBackups.path)
            ActivityTrail.store = previous
        }
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: courses)
        XCTAssertThrowsError(try store.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U",
            zipName: "ICS3U_backup_2026-11-13_183800_shared-media.zip",
            rules: CourseArchiver.archiveRules(forFolderAt: course)
        )) { (error: Error) in
            guard case .couldNotSave(let detail, let diskIsFull) = error as? SharedMediaStore.Problem else {
                XCTFail("expected couldNotSave, got \(error)")
                return
            }
            XCTAssertFalse(detail.isEmpty)
            XCTAssertFalse(diskIsFull, "A folder that may not be written is not a full disk: \(detail)")
            XCTAssertEqual(error.localizedDescription, SharedMediaWording.couldNotSave)
            XCTAssertFalse(error.localizedDescription.contains(detail), error.localizedDescription)
            let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
            XCTAssertTrue(trail.contains(detail), "the program's own words are on the trail: \(trail)")
        }
    }

    /// Both of a program's outputs are read while it runs: each far longer
    /// than a pipe holds, so reading one after the other would never end.
    func testLongOutputAndLongErrorsAreBothReadWhole() {
        let script: String = "/usr/bin/head -c 400000 /dev/zero >&2; /usr/bin/head -c 300000 /dev/zero; /usr/bin/head -c 400000 /dev/zero >&2; exit 3"
        let result: SharedMediaStore.ProgramResult = SharedMediaStore.run("/bin/sh", ["-c", script], in: topURL)
        XCTAssertEqual(result.status, 3)
        XCTAssertEqual(result.output.count, 300_000)
        XCTAssertEqual(result.errors.utf8.count, 800_000)
    }

    /// Whether the disk was full is carried beside the words (#595): from the
    /// system's number, from an error with one inside it, and from what a
    /// program printed. MUST FAIL with the answer not carried.
    func testAFullDiskIsCarriedBesideTheWords() throws {
        XCTAssertTrue(FullDisk.isTheReason(for: SharedMediaStore.problem(ofSystemError: ENOSPC)))
        XCTAssertTrue(FullDisk.isTheReason(for: SharedMediaStore.problem(ofSystemError: EDQUOT)))
        XCTAssertFalse(FullDisk.isTheReason(for: SharedMediaStore.problem(ofSystemError: EACCES)))
        let printed: [(words: String, isFull: Bool)] = [
            (words: "zip I/O error: No space left on device\nzip error: Output file write failure", isFull: true),
            (words: "zip error: Output file write failure (write error on zip file)", isFull: false),
            (words: "zip I/O error: Permission denied\nzip error: Could not create output file (/x/No space left on device.zip)", isFull: false),
            (words: "zip warning: name not matched: No space left on device.md\nzip error: Nothing to do!", isFull: false),
            (words: "", isFull: false),
        ]
        for one in printed {
            let result: SharedMediaStore.ProgramResult = SharedMediaStore.ProgramResult(status: 14, output: Data(one.words.utf8), errors: "")
            XCTAssertEqual(FullDisk.isTheReason(for: result.problem), one.isFull, one.words)
            let removal: NSError = CourseArchiver.couldNotWriteTheArchive(
                status: 14, zipSaid: ProgramPipes.Collected(output: Data(one.words.utf8), errors: Data())
            )
            XCTAssertEqual(FullDisk.isTheReason(for: removal), one.isFull, one.words)
        }

        let previous: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: topURL.appendingPathComponent("trail"))
        defer {
            ActivityTrail.store = previous
        }
        let courses: URL = topURL.appendingPathComponent("courses")
        let course: URL = try SharedMediaTestFiles.makeAwkwardCourse(in: courses)
        for code in [ENOSPC, EIO] {
            let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: courses, hooks: SharedMediaStore.Hooks(
                reached: { (point: SharedMediaStore.WritePoint) throws in
                    if point == .mediaStored {
                        throw NSError(domain: NSPOSIXErrorDomain, code: Int(code))
                    }
                },
                copiedIntoTheStore: { (_: URL) in
                },
                tidiesUpAfterAFailure: true
            ))
            XCTAssertThrowsError(try store.writeSmallBackup(
                courseFolderURL: course, courseCode: "ICS3U",
                zipName: "ICS3U_backup_2026-11-13_183800_shared-media.zip",
                rules: CourseArchiver.archiveRules(forFolderAt: course)
            )) { (error: Error) in
                XCTAssertEqual(FullDisk.isTheReason(for: error), code == ENOSPC, "\(error)")
                XCTAssertEqual(error.localizedDescription, SharedMediaWording.couldNotSave)
            }
        }
    }

    /// The system's own error (a folder the backup needs cannot be made)
    /// never reaches the sentence: it names the mechanism's folders.
    func testASystemErrorIsNeverTheSentence() throws {
        let previous: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: topURL.appendingPathComponent("trail"))
        defer {
            ActivityTrail.store = previous
        }
        let courses: URL = topURL.appendingPathComponent("courses")
        let course: URL = try SharedMediaTestFiles.makeAwkwardCourse(in: courses)
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: courses)
        try SharedMediaTestFiles.write(Data("in the way".utf8), to: store.storeURL)
        XCTAssertThrowsError(try store.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U",
            zipName: "ICS3U_backup_2026-11-13_183800_shared-media.zip",
            rules: CourseArchiver.archiveRules(forFolderAt: course)
        )) { (error: Error) in
            guard case .couldNotSave(let detail, let diskIsFull) = error as? SharedMediaStore.Problem else {
                XCTFail("expected couldNotSave, got \(error)")
                return
            }
            XCTAssertFalse(diskIsFull, detail)
            XCTAssertEqual(error.localizedDescription, SharedMediaWording.couldNotSave)
            let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
            XCTAssertTrue(trail.contains(detail), "the system's own words are on the trail: \(trail)")
        }
    }

    /// A folder inside Media that cannot be opened refuses the backup with
    /// the folder's own sentence, never a file's (#912 night-6), naming the
    /// folder by its path inside Media, "unit 2", as ruled (#912 eve-2).
    func testAFolderThatCannotBeListedRefusesWithTheFoldersOwnEnding() throws {
        let courses: URL = topURL.appendingPathComponent("courses")
        let course: URL = courses.appendingPathComponent("ICS3U")
        try SharedMediaTestFiles.write(Data("{}".utf8), to: course.appendingPathComponent("course_config.json"))
        try SharedMediaTestFiles.write(
            SharedMediaTestFiles.randomData(500), to: course.appendingPathComponent("Media/unit 2/graph.png")
        )
        let folder: URL = course.appendingPathComponent("Media/unit 2")
        try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: folder.path)
        defer {
            try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: folder.path)
        }
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: courses)
        XCTAssertThrowsError(try store.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U",
            zipName: "ICS3U_backup_2026-11-13_183800_shared-media.zip",
            rules: CourseArchiver.archiveRules(forFolderAt: course)
        )) { (error: Error) in
            XCTAssertEqual(error as? SharedMediaStore.Problem, .mediaFolderUnreadable("unit 2"))
            XCTAssertEqual(
                error.localizedDescription,
                SharedMediaWording.withPath(SharedMediaWording.mediaFolderUnreadable, "unit 2")
            )
            XCTAssertFalse(error.localizedDescription.contains("Media/"), error.localizedDescription)
        }
    }

    /// A folder deeper inside Media is named by its whole path inside Media,
    /// "unit 2/week 1" (#912 eve-2).
    func testAFolderDeeperInsideMediaIsNamedByItsPathInsideMedia() throws {
        let courses: URL = topURL.appendingPathComponent("courses")
        let course: URL = courses.appendingPathComponent("ICS3U")
        try SharedMediaTestFiles.write(Data("{}".utf8), to: course.appendingPathComponent("course_config.json"))
        try SharedMediaTestFiles.write(
            SharedMediaTestFiles.randomData(500), to: course.appendingPathComponent("Media/unit 2/week 1/graph.png")
        )
        let folder: URL = course.appendingPathComponent("Media/unit 2/week 1")
        try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: folder.path)
        defer {
            try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: folder.path)
        }
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: courses)
        XCTAssertThrowsError(try store.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U",
            zipName: "ICS3U_backup_2026-11-13_183800_shared-media.zip",
            rules: CourseArchiver.archiveRules(forFolderAt: course)
        )) { (error: Error) in
            XCTAssertEqual(error as? SharedMediaStore.Problem, .mediaFolderUnreadable("unit 2/week 1"))
        }
    }

    /// Guard: a file inside Media that cannot be read still says a file's
    /// sentence (#912 pm-1), unchanged by the folder's own ending.
    func testAFileThatCannotBeReadStillSaysTheFilesSentence() throws {
        let courses: URL = topURL.appendingPathComponent("courses")
        let course: URL = courses.appendingPathComponent("ICS3U")
        try SharedMediaTestFiles.write(Data("{}".utf8), to: course.appendingPathComponent("course_config.json"))
        let picture: URL = course.appendingPathComponent("Media/unit 2/graph.png")
        try SharedMediaTestFiles.write(SharedMediaTestFiles.randomData(500), to: picture)
        try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: picture.path)
        defer {
            try? FileManager.default.setAttributes([.posixPermissions: 0o644], ofItemAtPath: picture.path)
        }
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: courses)
        XCTAssertThrowsError(try store.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U",
            zipName: "ICS3U_backup_2026-11-13_183800_shared-media.zip",
            rules: CourseArchiver.archiveRules(forFolderAt: course)
        )) { (error: Error) in
            // Named by its path inside Media, as the ruling's words name it
            // (#912 eve-2b; morning ruling of 2026-12-12).
            XCTAssertEqual(error as? SharedMediaStore.Problem, .mediaUnreadable("unit 2/graph.png"))
            XCTAssertEqual(
                error.localizedDescription,
                SharedMediaWording.withPath(SharedMediaWording.mediaUnreadable, "unit 2/graph.png")
            )
            XCTAssertFalse(error.localizedDescription.contains("Media/"), error.localizedDescription)
        }
    }

    /// A picture that read when the backup began and cannot be read once its
    /// copy is made is named by its path inside Media too (#912 eve-2b).
    func testAFileThatStopsReadingBeforeItsCopyIsNamedByItsPathInsideMedia() throws {
        let courses: URL = topURL.appendingPathComponent("courses")
        let course: URL = courses.appendingPathComponent("ICS3U")
        try SharedMediaTestFiles.write(Data("{}".utf8), to: course.appendingPathComponent("course_config.json"))
        let picture: URL = course.appendingPathComponent("Media/unit 2/graph.png")
        try SharedMediaTestFiles.write(SharedMediaTestFiles.randomData(500), to: picture)
        defer {
            try? FileManager.default.setAttributes([.posixPermissions: 0o644], ofItemAtPath: picture.path)
        }
        let locking: SharedMediaStore = SharedMediaStore(
            coursesDirectoryURL: courses,
            hooks: SharedMediaStore.Hooks(
                reached: { (point: SharedMediaStore.WritePoint) throws in
                    if point == .pendingWritten {
                        try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: picture.path)
                    }
                },
                copiedIntoTheStore: { (temporary: URL) in },
                tidiesUpAfterAFailure: true
            )
        )
        XCTAssertThrowsError(try locking.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U",
            zipName: "ICS3U_backup_2026-11-13_183800_shared-media.zip",
            rules: CourseArchiver.archiveRules(forFolderAt: course)
        )) { (error: Error) in
            XCTAssertEqual(error as? SharedMediaStore.Problem, .mediaUnreadable("unit 2/graph.png"))
        }
    }

    /// A store copy that did not match the original names the picture by
    /// its path inside Media (#912 eve-2b).
    func testACopyThatDoesNotMatchNamesThePictureByItsPathInsideMedia() throws {
        let courses: URL = topURL.appendingPathComponent("courses")
        let course: URL = courses.appendingPathComponent("ICS3U")
        try SharedMediaTestFiles.write(Data("{}".utf8), to: course.appendingPathComponent("course_config.json"))
        try SharedMediaTestFiles.write(
            SharedMediaTestFiles.randomData(500), to: course.appendingPathComponent("Media/unit 2/graph.png")
        )
        let damaging: SharedMediaStore = SharedMediaStore(
            coursesDirectoryURL: courses,
            hooks: SharedMediaStore.Hooks(
                reached: { (_: SharedMediaStore.WritePoint) throws in },
                copiedIntoTheStore: { (temporary: URL) in
                    try? Data("damaged".utf8).write(to: temporary)
                },
                tidiesUpAfterAFailure: true
            )
        )
        XCTAssertThrowsError(try damaging.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U",
            zipName: "ICS3U_backup_2026-11-13_183800_shared-media.zip",
            rules: CourseArchiver.archiveRules(forFolderAt: course)
        )) { (error: Error) in
            XCTAssertEqual(error as? SharedMediaStore.Problem, .storeCopyDidNotMatch("unit 2/graph.png"))
            XCTAssertEqual(
                error.localizedDescription,
                SharedMediaWording.withPath(SharedMediaWording.copyDidNotMatch, "unit 2/graph.png")
            )
        }
    }

    /// A picture that reads but cannot be written into the backup is not
    /// called unreadable (review 1, L3).
    func testAPictureThatCannotBeWrittenIsNotCalledUnreadable() throws {
        let courses: URL = topURL.appendingPathComponent("courses")
        let course: URL = courses.appendingPathComponent("ICS3U")
        try SharedMediaTestFiles.write(Data("{}".utf8), to: course.appendingPathComponent("course_config.json"))
        let bytes: Data = SharedMediaTestFiles.randomData(5000)
        try SharedMediaTestFiles.write(bytes, to: course.appendingPathComponent("Media/p.png"))
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: courses)
        let group: URL = store.fileURL(forChecksum: SharedMediaTestFiles.checksum(of: bytes)).deletingLastPathComponent()
        try FileManager.default.createDirectory(at: group, withIntermediateDirectories: true)
        try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: group.path)
        defer {
            try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: group.path)
        }
        XCTAssertThrowsError(try store.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U",
            zipName: "ICS3U_backup_2026-11-13_183800_shared-media.zip",
            rules: CourseArchiver.archiveRules(forFolderAt: course)
        )) { (error: Error) in
            guard case .couldNotSave = error as? SharedMediaStore.Problem else {
                XCTFail("expected couldNotSave, got \(error)")
                return
            }
        }
    }

    /// A damaged list inside an unpacked backup is named as the Backups list
    /// names the backup, never by the file inside it (review 1, MEDIUM 1).
    func testADamagedListInsideAnUnpackedBackupNamesTheBackup() throws {
        let staging: URL = topURL.appendingPathComponent("staging")
        try SharedMediaTestFiles.write(
            Data("not a list".utf8), to: staging.appendingPathComponent(SharedMediaList.nameInsideTheZip)
        )
        XCTAssertThrowsError(try SharedMediaStore.list(
            inUnpackedBackupAt: staging, backupFileName: "ICS3U_backup_2026-11-13_183800_shared-media.zip"
        )) { (error: Error) in
            let sentence: String = error.localizedDescription
            XCTAssertFalse(sentence.contains(SharedMediaList.nameInsideTheZip), sentence)
            XCTAssertTrue(sentence.contains("ICS3U"), sentence)
        }
    }

    // MARK: - The trail

    func testNoTrailLineNamesAMediaFile() throws {
        let previous: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: topURL.appendingPathComponent("trail"))
        defer {
            ActivityTrail.store = previous
        }
        let courses: URL = topURL.appendingPathComponent("courses")
        let course: URL = try SharedMediaTestFiles.makeAwkwardCourse(in: courses)
        let clock: SharedMediaTestClock = SharedMediaTestClock()
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: courses, clock: { clock.now })
        let written: SharedMediaStore.Written = try store.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U",
            zipName: "ICS3U_backup_2026-11-13_183800_menu-section1_shared-media.zip",
            rules: CourseArchiver.archiveRules(forFolderAt: course)
        )
        try Data(count: 10).write(to: store.fileURL(forChecksum: written.list.media[0].sha256))
        let restore: SharedMediaRestore = store.beginRestore(of: written.list, currentCourseFolderURL: nil)
        _ = try restore.fill(intoCourseAt: topURL.appendingPathComponent("staging/ICS3U"), backupFileName: written.list.backupName)
        restore.end()
        try FileManager.default.removeItem(at: written.zipURL)
        clock.now = clock.now.addingTimeInterval(2 * 86_400)
        store.sweep()
        clock.now = clock.now.addingTimeInterval(2 * 86_400)
        store.sweep()

        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertTrue(trail.contains("pictures already saved"), trail)
        XCTAssertTrue(trail.contains("could not be found"), trail)
        XCTAssertTrue(trail.contains("removed"), trail)
        for file in written.list.media {
            let lastName: String = (file.path as NSString).lastPathComponent
            XCTAssertFalse(trail.contains(lastName), "the trail names \(lastName)")
        }
        XCTAssertFalse(trail.contains("Media/"), "the trail names a path inside Media")
    }

    // MARK: - Refused before the store is touched (785b-2)

    func testAMediaNameTheListCannotCarryIsRefusedByNameBeforeTheStoreIsTouched() throws {
        try assertRefusedBeforeTheStoreIsTouched(
            badFilePath: "Media/back\\slash.png", refusedPath: "Media/back\\slash.png"
        )
    }

    func testAMediaFolderNameTheListCannotCarryIsRefusedByNameBeforeTheStoreIsTouched() throws {
        try assertRefusedBeforeTheStoreIsTouched(
            badFilePath: "Media/a\\b/c.png", refusedPath: "Media/a\\b"
        )
    }

    /// A backslash followed by a combining mark is one Character, which a
    /// String search misses: the list's own rule, judged by bytes, is the
    /// one the walk calls (785b-2, M3).
    func testABackslashBeforeACombiningMarkIsRefusedByTheListsOwnRule() throws {
        try assertRefusedBeforeTheStoreIsTouched(
            badFilePath: "Media/\\\u{0301}x.png", refusedPath: "Media/\\\u{0301}x.png"
        )
    }

    /// The restore's search of a course's current Media reads names; it
    /// never lists them, so it keeps a name the list cannot carry.
    func testTheRestoresSearchOfTheCourseStillReadsEveryName() throws {
        let courses: URL = topURL.appendingPathComponent("courses")
        let course: URL = courses.appendingPathComponent("ICS3U")
        try SharedMediaTestFiles.write(
            SharedMediaTestFiles.randomData(500), to: course.appendingPathComponent("Media/back\\slash.png")
        )
        let found = SharedMediaStore.checksumsOfMedia(inCourseAt: course)
        XCTAssertNotNil(found)
        var sourcePaths: [String] = []
        for (_, sourcePath) in found?.byChecksum ?? [:] {
            sourcePaths.append(sourcePath)
        }
        XCTAssertEqual(sourcePaths, ["ICS3U/Media/back\\slash.png"])
    }

    /// A course holding `Media/ok.png` and `badFilePath`: the backup is
    /// refused naming `refusedPath`, first in a working folder with no
    /// store, then in one whose store already holds another course's backup.
    private func assertRefusedBeforeTheStoreIsTouched(
        badFilePath: String,
        refusedPath: String,
        file: StaticString = #filePath,
        line: UInt = #line
    ) throws {
        let fileManager: FileManager = FileManager.default
        let zipName: String = "ICS3U_backup_2026-11-13_183800_menu-section1_shared-media.zip"

        // A working folder with no store.
        let courses: URL = topURL.appendingPathComponent("first/courses")
        let course: URL = try makeCourseWithABadName(in: courses, badFilePath: badFilePath)
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: courses)
        assertRefusal(store: store, course: course, zipName: zipName, refusedPath: refusedPath, file: file, line: line)
        XCTAssertFalse(
            fileManager.fileExists(atPath: courses.appendingPathComponent("_backups/.shared-media").path),
            "no store was made", file: file, line: line
        )
        let courseBackups: URL = courses.appendingPathComponent("_backups/ICS3U")
        let inCourseBackups: [String] = (try? fileManager.contentsOfDirectory(atPath: courseBackups.path)) ?? []
        XCTAssertEqual(inCourseBackups, [], "nothing in the course's backups folder", file: file, line: line)

        // Another working folder, whose store already holds another course's backup.
        let secondCourses: URL = topURL.appendingPathComponent("second/courses")
        let secondCourse: URL = try makeCourseWithABadName(in: secondCourses, badFilePath: badFilePath)
        let secondStore: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: secondCourses)
        let other: URL = secondCourses.appendingPathComponent("MPM2D")
        try SharedMediaTestFiles.write(Data("{}".utf8), to: other.appendingPathComponent("course_config.json"))
        try SharedMediaTestFiles.write(
            SharedMediaTestFiles.randomData(700), to: other.appendingPathComponent("Media/kept.png")
        )
        _ = try secondStore.writeSmallBackup(
            courseFolderURL: other, courseCode: "MPM2D",
            zipName: "MPM2D_backup_2026-11-13_183700_menu-section1_shared-media.zip",
            rules: CourseArchiver.archiveRules(forFolderAt: other)
        )
        let backupsURL: URL = secondCourses.appendingPathComponent("_backups")
        let backupsBefore: [String: Data] = try SharedMediaStoreTests.tree(at: backupsURL)
        assertRefusal(
            store: secondStore, course: secondCourse, zipName: zipName, refusedPath: refusedPath, file: file, line: line
        )
        let backupsAfter: [String: Data] = try SharedMediaStoreTests.tree(at: backupsURL)
        XCTAssertEqual(
            backupsAfter, backupsBefore, "the store and the backups folders are as they were", file: file, line: line
        )
    }

    /// `ICS3U` holding `Media/ok.png` and a file at `badFilePath`.
    private func makeCourseWithABadName(in courses: URL, badFilePath: String) throws -> URL {
        let course: URL = courses.appendingPathComponent("ICS3U")
        try SharedMediaTestFiles.write(Data("{}".utf8), to: course.appendingPathComponent("course_config.json"))
        try SharedMediaTestFiles.write(
            SharedMediaTestFiles.randomData(500), to: course.appendingPathComponent("Media/ok.png")
        )
        try SharedMediaTestFiles.write(
            SharedMediaTestFiles.randomData(500), to: course.appendingPathComponent(badFilePath)
        )
        return course
    }

    private func assertRefusal(
        store: SharedMediaStore,
        course: URL,
        zipName: String,
        refusedPath: String,
        file: StaticString,
        line: UInt
    ) {
        XCTAssertThrowsError(try store.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U", zipName: zipName,
            rules: CourseArchiver.archiveRules(forFolderAt: course)
        ), file: file, line: line) { error in
            XCTAssertEqual(
                error as? SharedMediaStore.Problem, .mediaNameCannotBeKept(refusedPath), file: file, line: line
            )
            XCTAssertTrue(
                error.localizedDescription.contains("\"" + refusedPath + "\""),
                "the refusal names \(refusedPath): \(error.localizedDescription)", file: file, line: line
            )
        }
    }

    /// Every file and folder under `url`, by path from it: a folder as an
    /// empty value, a file as its contents.
    static func tree(at url: URL) throws -> [String: Data] {
        var found: [String: Data] = [:]
        let fileManager: FileManager = FileManager.default
        let paths: [String] = (try? fileManager.subpathsOfDirectory(atPath: url.path)) ?? []
        for path in paths {
            let itemURL: URL = url.appendingPathComponent(path)
            var isFolder: ObjCBool = false
            _ = fileManager.fileExists(atPath: itemURL.path, isDirectory: &isFolder)
            if isFolder.boolValue {
                found[path + "/"] = Data()
            } else {
                found[path] = try Data(contentsOf: itemURL)
            }
        }
        return found
    }
}

extension SharedMediaStoreTests {

    // MARK: - A locked picture (785b-5b0)

    /// A course kept for reference, locked as `ReferenceLock` locks one,
    /// holding a page and two pictures.
    func makeLockedCourse(in courses: URL) throws -> URL {
        let course: URL = courses.appendingPathComponent("ICS3U")
        try SharedMediaTestFiles.write(Data("{}".utf8), to: course.appendingPathComponent("course_config.json"))
        try SharedMediaTestFiles.write(Data("a page\n".utf8), to: course.appendingPathComponent("section1/index.md"))
        try SharedMediaTestFiles.write(
            SharedMediaTestFiles.randomData(900), to: course.appendingPathComponent("Media/diagram.png")
        )
        try SharedMediaTestFiles.write(
            SharedMediaTestFiles.randomData(700), to: course.appendingPathComponent("Media/unit 2/graph.png")
        )
        ReferenceLock.lock(courseDirectory: course)
        XCTAssertTrue(
            ReferenceLock.isLocked(course.appendingPathComponent("Media/diagram.png")), "the picture is locked"
        )
        return course
    }

    /// Every name under `url` that begins `.incoming-`, by its path from it.
    static func unfinishedCopies(under url: URL) -> [String] {
        var found: [String] = []
        let paths: [String] = (try? FileManager.default.subpathsOfDirectory(atPath: url.path)) ?? []
        for path in paths {
            let name: String = (path as NSString).lastPathComponent
            if name.hasPrefix(".incoming-") {
                found.append(path)
            }
        }
        return found
    }

    /// The BSD flags of the file at `url` (0 when it carries none), read
    /// with `lstat` so nothing is cached.
    static func flags(at url: URL) -> UInt32 {
        var status: stat = stat()
        if lstat(url.path, &status) != 0 {
            return UInt32.max
        }
        return status.st_flags
    }

    /// A small backup of a locked course is written, is listed in the
    /// course's backups, restores with its pictures, and leaves no
    /// unfinished copy. What comes back is unlocked, as the whole zip's
    /// restore of the same course leaves it (measured beside it).
    func testASmallBackupOfALockedCourseIsKeptAndPutBack() async throws {
        let courses: URL = topURL.appendingPathComponent("courses")
        let course: URL = try makeLockedCourse(in: courses)
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: courses)
        let name: String = "ICS3U_backup_2026-12-07_101500_shared-media.zip"

        let written: SharedMediaStore.Written = try store.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U", zipName: name,
            rules: CourseArchiver.archiveRules(forFolderAt: course)
        )

        let listed: [String] = (try? FileManager.default.contentsOfDirectory(
            atPath: courses.appendingPathComponent("_backups/ICS3U").path
        )) ?? []
        XCTAssertEqual(listed, [name], "the backup is in the course's backups")
        XCTAssertEqual(store.pathsNotHeld(by: written.list), [], "the store holds every picture")
        XCTAssertEqual(SharedMediaStoreTests.unfinishedCopies(under: store.storeURL), [], "no unfinished copy is left")
        for file in written.list.media {
            XCTAssertEqual(
                SharedMediaStoreTests.flags(at: store.fileURL(forChecksum: file.sha256)), 0,
                "the store's copy of \(file.path) carries no lock"
            )
        }

        let smallOut: URL = topURL.appendingPathComponent("small-out")
        XCTAssertTrue(SharedMediaTestFiles.unpack(written.zipURL, into: smallOut))
        let list: SharedMediaList = try XCTUnwrap(try SharedMediaStore.list(inUnpackedBackupAt: smallOut, backupFileName: name))
        let payload: URL = smallOut.appendingPathComponent("ICS3U")
        let restore: SharedMediaRestore = store.beginRestore(of: list, currentCourseFolderURL: nil)
        let filled: SharedMediaRestore.Filled = try restore.fill(intoCourseAt: payload, backupFileName: name)
        restore.end()
        XCTAssertEqual(filled.missing, [])
        XCTAssertEqual(SharedMediaStoreTests.unfinishedCopies(under: payload), [])

        let wholeURL: URL = try await CourseArchiver.backingUp(
            courseDirectoryPath: course.path, code: "ICS3U", coursesDirectoryPath: courses.path, for: .teacherPressedBackUp
        )
        let wholeOut: URL = topURL.appendingPathComponent("whole-out")
        XCTAssertTrue(SharedMediaTestFiles.unpack(wholeURL, into: wholeOut))
        for path in ["Media/diagram.png", "Media/unit 2/graph.png"] {
            let small: URL = payload.appendingPathComponent(path)
            let whole: URL = wholeOut.appendingPathComponent("ICS3U").appendingPathComponent(path)
            XCTAssertEqual(try Data(contentsOf: small), try Data(contentsOf: course.appendingPathComponent(path)), path)
            XCTAssertEqual(SharedMediaStoreTests.flags(at: whole), 0, "the whole zip puts \(path) back unlocked")
            XCTAssertEqual(
                SharedMediaStoreTests.flags(at: small), SharedMediaStoreTests.flags(at: whole),
                "\(path) comes back locked or not as the whole zip leaves it"
            )
        }
    }

    /// A restore that takes its pictures from the live course, which is
    /// locked: each is put back, unlocked, and no unfinished copy is left in
    /// what is being restored.
    func testARestoreFillsFromALockedLiveCourse() throws {
        let courses: URL = topURL.appendingPathComponent("courses")
        let course: URL = try makeLockedCourse(in: courses)
        ReferenceLock.clearLock(at: course)
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: courses)
        let name: String = "ICS3U_backup_2026-12-07_101500_shared-media.zip"
        let written: SharedMediaStore.Written = try store.writeSmallBackup(
            courseFolderURL: course, courseCode: "ICS3U", zipName: name,
            rules: CourseArchiver.archiveRules(forFolderAt: course)
        )
        for file in written.list.media {
            try FileManager.default.removeItem(at: store.fileURL(forChecksum: file.sha256))
        }
        ReferenceLock.lock(courseDirectory: course)
        XCTAssertTrue(ReferenceLock.isLocked(course.appendingPathComponent("Media/unit 2/graph.png")))

        let out: URL = topURL.appendingPathComponent("out")
        XCTAssertTrue(SharedMediaTestFiles.unpack(written.zipURL, into: out))
        let list: SharedMediaList = try XCTUnwrap(try SharedMediaStore.list(inUnpackedBackupAt: out, backupFileName: name))
        let payload: URL = out.appendingPathComponent("ICS3U")
        let restore: SharedMediaRestore = store.beginRestore(of: list, currentCourseFolderURL: course)
        XCTAssertEqual(restore.missing, [], "the live course holds every picture")
        let filled: SharedMediaRestore.Filled = try restore.fill(intoCourseAt: payload, backupFileName: name)
        restore.end()

        XCTAssertEqual(filled.missing, [], "every picture was put back")
        XCTAssertEqual(filled.filesTakenFromTheCourse, 2)
        XCTAssertEqual(SharedMediaStoreTests.unfinishedCopies(under: payload), [], "no unfinished copy is left")
        for path in ["Media/diagram.png", "Media/unit 2/graph.png"] {
            let restored: URL = payload.appendingPathComponent(path)
            XCTAssertEqual(try? Data(contentsOf: restored), try Data(contentsOf: course.appendingPathComponent(path)), path)
            XCTAssertEqual(SharedMediaStoreTests.flags(at: restored), 0, "\(path) comes back unlocked")
        }
    }

    // MARK: - A compressed picture (785b-5b, review 1 L1)

    /// Rewrites the file at `url` filesystem-compressed, as `ditto
    /// --hfsCompression` writes one (a picture copied from
    /// `/System/Library/Desktop Pictures` arrives this way), and checks it
    /// carries the compression flag. Random bytes repeated compress; a run
    /// of one short pattern was measured NOT to (flags 0), so the picture is
    /// built from 1,000 random bytes repeated 75 times.
    func compressPicture(at url: URL) throws {
        let compressed: URL = url.deletingLastPathComponent()
            .appendingPathComponent(".compressing-\(UUID().uuidString)")
        let ditto: Process = Process()
        ditto.executableURL = URL(fileURLWithPath: "/usr/bin/ditto")
        ditto.arguments = ["--hfsCompression", url.path, compressed.path]
        try ditto.run()
        ditto.waitUntilExit()
        XCTAssertEqual(ditto.terminationStatus, 0, "ditto compressed the picture")
        XCTAssertEqual(rename(compressed.path, url.path), 0, "the compressed copy took the picture's place")
        XCTAssertNotEqual(
            SharedMediaStoreTests.flags(at: url) & UInt32(UF_COMPRESSED), 0,
            "\(url.lastPathComponent) is filesystem-compressed"
        )
    }

    /// A course holding two filesystem-compressed pictures, locked or not.
    func makeCompressedCourse(in courses: URL, locked: Bool) throws -> URL {
        let course: URL = courses.appendingPathComponent("ICS3U")
        try SharedMediaTestFiles.write(Data("{}".utf8), to: course.appendingPathComponent("course_config.json"))
        try SharedMediaTestFiles.write(Data("a page\n".utf8), to: course.appendingPathComponent("section1/index.md"))
        for path in ["Media/diagram.png", "Media/unit 2/graph.png"] {
            let pattern: Data = SharedMediaTestFiles.randomData(1_000)
            var picture: Data = Data()
            for _ in 0..<75 {
                picture.append(pattern)
            }
            let url: URL = course.appendingPathComponent(path)
            try SharedMediaTestFiles.write(picture, to: url)
            try compressPicture(at: url)
        }
        if locked {
            ReferenceLock.lock(courseDirectory: course)
            XCTAssertTrue(ReferenceLock.isLocked(course.appendingPathComponent("Media/diagram.png")))
            XCTAssertNotEqual(
                SharedMediaStoreTests.flags(at: course.appendingPathComponent("Media/diagram.png"))
                    & UInt32(UF_COMPRESSED), 0,
                "the locked picture is still compressed"
            )
        }
        return course
    }

    /// A filesystem-compressed picture, locked or not, is copied into a small
    /// backup with its bytes intact (so the backup is written, not refused
    /// with `storeCopyDidNotMatch`), its store copy carries no lock, and it
    /// is put back intact, both from the store and from the live course.
    func testACompressedPictureIsKeptWholeAndPutBack() throws {
        for locked in [false, true] {
            let courses: URL = topURL.appendingPathComponent("locked-\(locked)/courses")
            let course: URL = try makeCompressedCourse(in: courses, locked: locked)
            let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: courses)
            let name: String = "ICS3U_backup_2026-12-07_101500_shared-media.zip"

            let written: SharedMediaStore.Written
            do {
                written = try store.writeSmallBackup(
                    courseFolderURL: course, courseCode: "ICS3U", zipName: name,
                    rules: CourseArchiver.archiveRules(forFolderAt: course)
                )
            } catch {
                XCTFail("locked \(locked): the small backup was refused: \(error)")
                continue
            }
            XCTAssertEqual(store.pathsNotHeld(by: written.list), [], "locked \(locked): the store holds every picture")
            let lockFlags: UInt32 = UInt32(UF_IMMUTABLE) | UInt32(UF_APPEND)
            for file in written.list.media {
                let kept: URL = store.fileURL(forChecksum: file.sha256)
                XCTAssertEqual(
                    try? Data(contentsOf: kept), try Data(contentsOf: course.appendingPathComponent(file.path)),
                    "locked \(locked): the store's copy of \(file.path) holds its bytes"
                )
                XCTAssertEqual(
                    SharedMediaStoreTests.flags(at: kept) & lockFlags, 0,
                    "locked \(locked): the store's copy of \(file.path) carries no lock"
                )
            }

            let out: URL = topURL.appendingPathComponent("locked-\(locked)/out")
            XCTAssertTrue(SharedMediaTestFiles.unpack(written.zipURL, into: out))
            let list: SharedMediaList = try XCTUnwrap(
                try SharedMediaStore.list(inUnpackedBackupAt: out, backupFileName: name)
            )
            let payload: URL = out.appendingPathComponent("ICS3U")
            let restore: SharedMediaRestore = store.beginRestore(of: list, currentCourseFolderURL: nil)
            let filled: SharedMediaRestore.Filled = try restore.fill(intoCourseAt: payload, backupFileName: name)
            restore.end()
            XCTAssertEqual(filled.missing, [], "locked \(locked): every picture was put back from the store")

            // The same restore with the store emptied takes each picture
            // from the live, compressed course.
            for file in written.list.media {
                try FileManager.default.removeItem(at: store.fileURL(forChecksum: file.sha256))
            }
            let liveOut: URL = topURL.appendingPathComponent("locked-\(locked)/live-out")
            XCTAssertTrue(SharedMediaTestFiles.unpack(written.zipURL, into: liveOut))
            let livePayload: URL = liveOut.appendingPathComponent("ICS3U")
            let liveRestore: SharedMediaRestore = store.beginRestore(of: list, currentCourseFolderURL: course)
            let liveFilled: SharedMediaRestore.Filled = try liveRestore.fill(
                intoCourseAt: livePayload, backupFileName: name
            )
            liveRestore.end()
            XCTAssertEqual(liveFilled.missing, [], "locked \(locked): every picture was put back from the course")
            XCTAssertEqual(liveFilled.filesTakenFromTheCourse, 2)

            for path in ["Media/diagram.png", "Media/unit 2/graph.png"] {
                let original: Data = try Data(contentsOf: course.appendingPathComponent(path))
                XCTAssertEqual(original.count, 75_000)
                XCTAssertEqual(
                    try? Data(contentsOf: payload.appendingPathComponent(path)), original,
                    "locked \(locked): \(path) comes back intact from the store"
                )
                XCTAssertEqual(
                    try? Data(contentsOf: livePayload.appendingPathComponent(path)), original,
                    "locked \(locked): \(path) comes back intact from the course"
                )
                XCTAssertEqual(
                    SharedMediaStoreTests.flags(at: livePayload.appendingPathComponent(path)) & lockFlags, 0,
                    "locked \(locked): \(path) comes back unlocked"
                )
            }
        }
    }

    /// A backup of a locked course that stops after a picture is copied into
    /// the store: a tidying store leaves no unfinished copy, and what a crash
    /// leaves can be removed.
    func testTheStoresTemporaryFilesAreRemovableAfterAFailure() throws {
        for tidies in [true, false] {
            let courses: URL = topURL.appendingPathComponent("tidies-\(tidies)/courses")
            let course: URL = try makeLockedCourse(in: courses)
            let failing: SharedMediaStore = SharedMediaStore(
                coursesDirectoryURL: courses,
                hooks: SharedMediaStore.Hooks(
                    reached: { (_: SharedMediaStore.WritePoint) throws in },
                    copiedIntoTheStore: { (temporary: URL) in
                        try? Data("damaged".utf8).write(to: temporary)
                    },
                    tidiesUpAfterAFailure: tidies
                )
            )
            XCTAssertThrowsError(try failing.writeSmallBackup(
                courseFolderURL: course, courseCode: "ICS3U",
                zipName: "ICS3U_backup_2026-12-07_101500_shared-media.zip",
                rules: CourseArchiver.archiveRules(forFolderAt: course)
            )) { (error: Error) in
                guard case .storeCopyDidNotMatch = error as? SharedMediaStore.Problem else {
                    XCTFail("tidies \(tidies): expected storeCopyDidNotMatch, got \(error)")
                    return
                }
            }
            let left: [String] = SharedMediaStoreTests.unfinishedCopies(under: failing.storeURL)
            if tidies {
                XCTAssertEqual(left, [], "a tidying store leaves no unfinished copy")
            } else {
                XCTAssertEqual(left.count, 1, "a crash leaves its one unfinished copy")
            }
            for path in left {
                let url: URL = failing.storeURL.appendingPathComponent(path)
                XCTAssertEqual(SharedMediaStoreTests.flags(at: url), 0, "\(path) carries no lock")
                XCTAssertNoThrow(try FileManager.default.removeItem(at: url), "\(path) can be removed")
            }
        }
    }
}

/// A clock a test can move.
final class SharedMediaTestClock: Sendable {

    // MARK: - Stored properties

    /// Under a lock the compiler checks (#1094).
    private let storedNow: LockedValue<Date> = LockedValue(Date(timeIntervalSince1970: 1_800_000_000))

    // MARK: - Computed properties

    var now: Date {
        get {
            return storedNow.value
        }
        set {
            storedNow.value = newValue
        }
    }
}

/// Somewhere a hook can leave a result.
final class SharedMediaTestBox: Sendable {

    // MARK: - Stored properties

    /// Under a lock the compiler checks (#1094).
    private let storedResult: LockedValue<SharedMediaStore.SweepResult?> = LockedValue(nil)

    // MARK: - Computed properties

    var result: SharedMediaStore.SweepResult? {
        get {
            return storedResult.value
        }
        set {
            storedResult.value = newValue
        }
    }
}

/// Building and reading the folders these tests need.
enum SharedMediaTestFiles {

    // MARK: - Types

    struct Stopped: Error {
    }

    struct Node: Equatable {

        // MARK: - Stored properties

        let kind: String
        let mode: Int
        let bytes: Data?
        let modified: Date?
    }

    // MARK: - Functions

    static func randomData(_ count: Int) -> Data {
        var bytes: [UInt8] = [UInt8](repeating: 0, count: count)
        arc4random_buf(&bytes, count)
        return Data(bytes)
    }

    static func checksum(of data: Data) -> String {
        var text: String = ""
        for byte in SHA256.hash(data: data) {
            text += String(format: "%02x", byte)
        }
        return text
    }

    static func write(_ data: Data, to url: URL, mode: Int = 0o644) throws {
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try data.write(to: url)
        chmod(url.path, mode_t(mode))
    }

    /// A course whose Media folder has every awkward thing a teacher's can:
    /// the same picture twice, names in both Unicode forms, hidden files,
    /// what a whole zip leaves out, odd permissions, an empty file and an
    /// empty folder, a closed folder, a link and a link to nowhere, a date
    /// from another season.
    static func makeAwkwardCourse(in courses: URL) throws -> URL {
        let course: URL = courses.appendingPathComponent("ICS3U")
        try write(Data("{\"courseCode\": \"ICS3U\"}".utf8), to: course.appendingPathComponent("course_config.json"))
        try write(Data("# Day 1\n".utf8), to: course.appendingPathComponent("section1/Unit 1/Day 1.md"))
        try write(Data("x".utf8), to: course.appendingPathComponent(".DS_Store"))
        try write(randomData(5000), to: course.appendingPathComponent(".merged_output/big.bin"))
        let media: URL = course.appendingPathComponent("Media")
        let picture: Data = randomData(200_000)
        try write(picture, to: media.appendingPathComponent("a.png"))
        try write(picture, to: media.appendingPathComponent("copy of a.png"))
        try write(randomData(150_000), to: media.appendingPathComponent("sub/c.jpg"))
        try write(randomData(1000), to: media.appendingPathComponent("unit 2/\u{00E9}-composed.png"))
        try write(randomData(1000), to: media.appendingPathComponent("unit 2/e\u{0301}-decomposed.png"))
        try write(Data("hidden".utf8), to: media.appendingPathComponent(".hidden"))
        try write(Data("ds".utf8), to: media.appendingPathComponent("sub/.DS_Store"))
        try write(randomData(800), to: media.appendingPathComponent("build/left out.png"))
        try write(randomData(300), to: media.appendingPathComponent("read only.png"), mode: 0o444)
        try write(randomData(300), to: media.appendingPathComponent("private.png"), mode: 0o600)
        try write(Data(), to: media.appendingPathComponent("empty file.txt"))
        try FileManager.default.createDirectory(at: media.appendingPathComponent("empty folder"), withIntermediateDirectories: true)
        try write(randomData(100), to: media.appendingPathComponent("closed/inner/deep.png"))
        chmod(media.appendingPathComponent("closed").path, 0o700)
        // #785 implementation review, W1: a link to a sibling folder that
        // sorts first, a link to a folder outside the course, and a loop
        // (zip follows it until the system refuses more links in a path).
        try write(randomData(400), to: media.appendingPathComponent("real folder/inner.png"))
        symlink("real folder", media.appendingPathComponent("a link to the real folder").path)
        let outside: URL = courses.deletingLastPathComponent().appendingPathComponent("outside")
        try write(randomData(300), to: outside.appendingPathComponent("far.png"))
        symlink(outside.path, media.appendingPathComponent("link to outside").path)
        try write(randomData(50), to: media.appendingPathComponent("loop/f.png"))
        symlink("..", media.appendingPathComponent("loop/back up").path)
        // W2: a precomposed folder and file, made by POSIX calls so their
        // bytes stay precomposed.
        let composedFolder: String = media.path + "/caf\u{00E9}"
        mkdir(composedFolder, 0o755)
        let composedFile: Int32 = open(composedFolder + "/cr\u{00E8}me.png", O_WRONLY | O_CREAT, 0o644)
        let creme: [UInt8] = Array("creme".utf8)
        _ = Darwin.write(composedFile, creme, creme.count)
        close(composedFile)
        // #785 fix review, N1: a picture and a folder whose names BEGIN with
        // a combining mark, directly inside Media. A `/` followed by one is a
        // single Character, so a Character split read `Media/\u{0308}Bild.png`
        // as one part and refused the list.
        for path in [media.path + "/\u{0308}Bild.png", media.path + "/\u{0301}dir/\u{0301}lead.png"] {
            mkdir((path as NSString).deletingLastPathComponent, 0o755)
            let markFirst: Int32 = open(path, O_WRONLY | O_CREAT, 0o644)
            let markBytes: [UInt8] = Array("mark first".utf8)
            _ = Darwin.write(markFirst, markBytes, markBytes.count)
            close(markFirst)
        }
        symlink("a.png", media.appendingPathComponent("link to a.png").path)
        symlink("/nonexistent/nowhere.png", media.appendingPathComponent("broken link.png").path)
        try FileManager.default.setAttributes(
            [.modificationDate: Date(timeIntervalSince1970: 1_600_000_000)],
            ofItemAtPath: media.appendingPathComponent("sub/c.jpg").path
        )
        return course
    }

    static func unpack(_ zipURL: URL, into folder: URL) -> Bool {
        try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        return SharedMediaStore.run("/usr/bin/ditto", ["-x", "-k", zipURL.path, folder.path], in: folder).status == 0
    }

    static func zipEntries(_ zipURL: URL) -> String {
        let result: SharedMediaStore.ProgramResult = SharedMediaStore.run(
            "/usr/bin/unzip", ["-Z1", zipURL.path], in: zipURL.deletingLastPathComponent()
        )
        return String(data: result.output, encoding: .utf8) ?? ""
    }

    /// Every entry under `top`, keyed by its name BYTES, read with the
    /// folder's own listing.
    static func tree(_ top: URL) -> [[UInt8]: Node] {
        var found: [[UInt8]: Node] = [:]
        guard let folder = SharedMediaFiles.Folder(path: top.path) else {
            return found
        }
        var waiting: [String] = [""]
        while let relative = waiting.popLast() {
            let listing: String = relative.isEmpty ? "." : relative
            guard let names = SharedMediaFiles.names(in: folder, at: listing) else {
                continue
            }
            for name in names {
                let path: String = relative.isEmpty ? name : relative + "/" + name
                var status: stat = stat()
                if fstatat(folder.descriptor, path, &status, AT_SYMLINK_NOFOLLOW) != 0 {
                    continue
                }
                let kind: mode_t = status.st_mode & S_IFMT
                let mode: Int = Int(status.st_mode & 0o7777)
                if kind == S_IFDIR {
                    found[Array(path.utf8)] = Node(kind: "folder", mode: mode, bytes: nil, modified: nil)
                    waiting.append(path)
                } else if kind == S_IFLNK {
                    found[Array(path.utf8)] = Node(kind: "link", mode: mode, bytes: nil, modified: nil)
                } else {
                    var data: Data = Data()
                    let opened: Int32 = openat(folder.descriptor, path, O_RDONLY)
                    if opened >= 0 {
                        data = FileHandle(fileDescriptor: opened, closeOnDealloc: true).readDataToEndOfFile()
                    }
                    let facts: SharedMediaFiles.Facts? = SharedMediaFiles.facts(in: folder, at: path)
                    found[Array(path.utf8)] = Node(kind: "file", mode: mode, bytes: data, modified: facts?.modified)
                }
            }
        }
        return found
    }

    /// A name's bytes as text a failure message can show, every byte
    /// outside plain ASCII written as `\xNN`.
    static func shown(_ bytes: [UInt8]) -> String {
        var text: String = ""
        for byte in bytes {
            if byte >= 32 && byte < 127 {
                text.append(Character(UnicodeScalar(byte)))
            } else {
                text += String(format: "\\x%02x", byte)
            }
        }
        return text
    }

    /// Names (by their bytes), kinds, bytes and permissions that differ.
    /// Dates are compared apart, against the original files.
    static func differences(_ small: [[UInt8]: Node], _ whole: [[UInt8]: Node]) -> [String] {
        var found: [String] = []
        var names: Set<[UInt8]> = []
        for (name, _) in small {
            names.insert(name)
        }
        for (name, _) in whole {
            names.insert(name)
        }
        var ordered: [[UInt8]] = []
        for name in names {
            ordered.append(name)
        }
        ordered.sort { (first: [UInt8], second: [UInt8]) -> Bool in
            return first.lexicographicallyPrecedes(second)
        }
        for key in ordered {
            let name: String = shown(key)
            guard let mine = small[key] else {
                found.append("only in the whole restore: \(name)")
                continue
            }
            guard let theirs = whole[key] else {
                found.append("only in the small restore: \(name)")
                continue
            }
            if mine.kind != theirs.kind {
                found.append("\(name): \(mine.kind) against \(theirs.kind)")
            }
            if mine.mode != theirs.mode {
                found.append("\(name): mode \(String(mine.mode, radix: 8)) against \(String(theirs.mode, radix: 8))")
            }
            if mine.bytes != theirs.bytes {
                found.append("\(name): different bytes")
            }
        }
        return found
    }

    /// What a crash leaves that names nothing: unpublished zips in the
    /// course's backups folder, list folders and temporaries in the store.
    static func leftoverCount(_ store: SharedMediaStore, course: String) -> Int {
        var count: Int = 0
        let fileManager: FileManager = FileManager.default
        let folders: [URL] = [
            store.backupsURL.appendingPathComponent(course), store.storeURL, store.listsURL, store.pendingURL,
        ]
        for folder in folders {
            for name in (try? fileManager.contentsOfDirectory(atPath: folder.path)) ?? [] {
                if name.hasPrefix(".writing-") || name.hasPrefix(".incoming-") {
                    count += 1
                }
            }
        }
        return count
    }

    static func everySmallBackupIsWhole(_ store: SharedMediaStore, course: String) throws -> Bool {
        let folder: URL = store.backupsURL.appendingPathComponent(course)
        let names: [String] = (try? FileManager.default.contentsOfDirectory(atPath: folder.path)) ?? []
        for name in names where SharedMediaStore.isSmallBackupName(name) {
            let list: SharedMediaList = try SharedMediaStore.list(insideZipAt: folder.appendingPathComponent(name))
            if !store.pathsNotHeld(by: list).isEmpty {
                return false
            }
        }
        return true
    }

    static func storeEntryCount(_ store: SharedMediaStore) -> Int {
        var count: Int = 0
        let fileManager: FileManager = FileManager.default
        let groups: [String] = (try? fileManager.contentsOfDirectory(atPath: store.filesURL.path)) ?? []
        for group in groups {
            let names: [String] = (try? fileManager.contentsOfDirectory(
                atPath: store.filesURL.appendingPathComponent(group).path
            )) ?? []
            count += names.count
        }
        return count
    }
}
