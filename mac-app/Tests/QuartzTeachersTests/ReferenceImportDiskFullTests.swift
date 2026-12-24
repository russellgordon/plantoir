import Foundation
import Synchronization
import XCTest
@testable import QuartzTeachers

/// `contracts/shared-rules.json` → `referenceCourses.importing.whenTheDiskFills`
/// (ruling 217.4, #595): a course not imported because the disk filled says
/// so and what to do, and nothing of it is left.
///
/// The disk that fills is a small disk image each test makes, mounts and
/// removes itself, never the Mac's own. Where `hdiutil` cannot make or mount
/// one, the test is skipped and says so.
@MainActor
final class ReferenceImportDiskFullTests: XCTestCase {

    // MARK: - Stored properties

    /// Outside the small disk: last year's folder, the trail, and the list
    /// unless a test puts it on the disk.
    var parentURL: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore = ActivityTrail.store

    /// One megabyte, in bytes.
    let megabyte: Int = 1_048_576

    // MARK: - Computed properties

    var diskURL: URL {
        return parentURL.appendingPathComponent("disk", isDirectory: true)
    }

    var coursesDirectoryURL: URL {
        return diskURL.appendingPathComponent("wf/courses", isDirectory: true)
    }

    var oldFolderURL: URL {
        return parentURL.appendingPathComponent("Class Websites", isDirectory: true)
    }

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        parentURL = FileManager.default.temporaryDirectory
            .appendingPathComponent("import-disk-full-" + UUID().uuidString, isDirectory: true)
        try FileManager.default.createDirectory(at: diskURL, withIntermediateDirectories: true)
        ActivityTrail.store = ProblemReportStore(folderURL: parentURL.appendingPathComponent("trail"))
        UndoJournalLocation.folderOverride = parentURL.appendingPathComponent("list", isDirectory: true)
    }

    override func tearDown() async throws {
        UndoKillPoints.asALineIsWritten = nil
        UndoKillPoints.exclusiveRenameFails = nil
        UndoJournalLocation.folderOverride = nil
        ActivityTrail.store = previousTrail
        UndoOnAnExFATDriveTests.unmount()
        ReferenceLock.clearLock(at: parentURL)
        try? FileManager.default.removeItem(at: parentURL)
    }

    override class func tearDown() {
        UndoOnAnExFATDriveTests.unmount()
        super.tearDown()
    }

    // MARK: - The cases

    func testEveryCaseGivesItsReason() throws {
        let rules: [String: Any] = try ReferenceImportDiskFullTests.rules()
        let cases: [[String: Any]] = try XCTUnwrap(rules["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 15)
        for oneCase in cases {
            let name: String = try XCTUnwrap(oneCase["name"] as? String)
            let given: [String: Any] = try XCTUnwrap(oneCase["mac"] as? [String: Any], name)
            let error: Error = try ReferenceImportDiskFullTests.error(given, in: name)
            let reason: String = ReferenceImporter.reasonNotImported(error)
            switch oneCase["reason"] as? String {
            case "wording.diskIsFull":
                XCTAssertEqual(reason, ReferenceImportWording.diskIsFull, name)
            case "itsOwn":
                XCTAssertEqual(reason, error.localizedDescription, name)
                XCTAssertNotEqual(reason, ReferenceImportWording.diskIsFull, name)
            default:
                XCTFail("Unknown reason in: \(name)")
            }
        }
    }

    func testTheSentenceIsTheContracts() throws {
        let importing: [String: Any] = try ReferenceImportDiskFullTests.importing()
        let wording: [String: Any] = try XCTUnwrap(importing["wording"] as? [String: Any])
        XCTAssertEqual(ReferenceImportWording.diskIsFull, wording["diskIsFull"] as? String)
    }

    /// The disk may be full before the first file: the hidden folder cannot
    /// be made. Every caller of the claim is told which it was.
    func testAHiddenFolderThatCouldNotBeMadeSaysTheDiskIsFull() throws {
        try FileManager.default.createDirectory(at: coursesDirectoryURL, withIntermediateDirectories: true)
        let claim: ReferenceStaging.Claim = ReferenceStaging.claim(
            "ICS3U-2025", inCoursesDirectory: coursesDirectoryURL,
            creating: { _ in
                return .failed("the system's own sentence", diskIsFull: true)
            }
        )
        XCTAssertEqual(claim, .couldNotStart("the system's own sentence", diskIsFull: true))
        XCTAssertEqual(
            ReferenceImporter.reasonNotStarted("the system's own sentence", diskIsFull: true),
            ReferenceImportWording.diskIsFull
        )
        XCTAssertEqual(
            ReferenceImporter.reasonNotStarted("the system's own sentence", diskIsFull: false),
            "the system's own sentence"
        )
    }

    // MARK: - A disk that really fills

    /// The whole of it: the reason, nothing left, no step, the next course
    /// still imported, and, once there is room, the same course imported,
    /// undone and gone.
    func testACourseThatFillsTheDiskSaysSoAndLeavesNothing() async throws {
        try mountASmallDisk()
        try makeOldCourse("ICS3U", filmOf: 10 * megabyte)
        try makeOldCourse("ICS4U", filmOf: 0)
        let inTheWay: URL = diskURL.appendingPathComponent("holiday.mov")
        try write(8 * megabyte, to: inTheWay)
        let roomBefore: Int64 = try roomOnTheDisk()

        let outcomes: [ReferenceImporter.Outcome] = await importCourses(try foundCourses())

        XCTAssertEqual(outcomes.count, 2)
        XCTAssertEqual(
            outcomes.first, .notImported(course: "ICS3U", reason: ReferenceImportWording.diskIsFull)
        )
        guard case .imported(let made) = outcomes.last else {
            return XCTFail("The course after it was not imported: \(outcomes)")
        }
        XCTAssertEqual(made.displayCode, "ICS4U")
        XCTAssertEqual(try namesInCourses(), ["ICS4U-2025"], "Something of the unfinished course is left.")
        XCTAssertGreaterThan(try roomOnTheDisk(), roomBefore - Int64(megabyte), "The unfinished course still takes up room.")
        XCTAssertTrue(
            ActivityTrail.store.activityText(includingPrompts: true).contains(
                "could not import ICS3U for reference from \(oldFolderURL.lastPathComponent) — \(ReferenceImportWording.diskIsFull)"
            )
        )

        // The one step is the course that landed.
        XCTAssertEqual(undo(), .undone(seq: 1))
        XCTAssertEqual(try namesInCourses(), [])
        XCTAssertEqual(undo(), .nothingToUndo)

        // What the sentence says to do works.
        try FileManager.default.removeItem(at: inTheWay)
        let again: [ReferenceImporter.Outcome] = await importCourses([try XCTUnwrap(try foundCourses().first)])
        guard case .imported = again.first else {
            return XCTFail("With room made, it was not imported: \(again)")
        }
        XCTAssertEqual(try namesInCourses(), ["ICS3U-2025"])
        guard case .undone = undo() else {
            return XCTFail("The import could not be undone.")
        }
        XCTAssertEqual(try namesInCourses(), [])
    }

    /// The list keeps every file of a course it takes in, so the disk can
    /// fill after the last file is copied: the same reason, and what the list
    /// had already kept is gone too.
    func testADiskTheListFillsSaysTheSameAndTheListKeepsNothing() async throws {
        try mountASmallDisk()
        let listURL: URL = diskURL.appendingPathComponent("list", isDirectory: true)
        UndoJournalLocation.folderOverride = listURL
        try makeOldCourse("ICS3U", filmOf: 5 * megabyte)
        try write(4 * megabyte, to: oldFolderURL.appendingPathComponent("courses/ICS3U/Media/another.mov"), of: 0x42)

        let outcomes: [ReferenceImporter.Outcome] = await importCourses(try foundCourses())

        XCTAssertEqual(outcomes, [.notImported(course: "ICS3U", reason: ReferenceImportWording.diskIsFull)])
        XCTAssertEqual(try namesInCourses(), [])
        XCTAssertEqual(try filesKept(in: listURL.appendingPathComponent("content")), [])
        XCTAssertEqual(undo(), .nothingToUndo)
    }

    /// The course's files fit in the list and the line that names them does
    /// not: the same reason, and the list keeps none of them.
    func testADiskFullAtTheStepsOwnLineLeavesNothingInTheList() async throws {
        try mountASmallDisk()
        let listURL: URL = diskURL.appendingPathComponent("list", isDirectory: true)
        let contentURL: URL = listURL.appendingPathComponent("content")
        let fillerURL: URL = diskURL.appendingPathComponent("filler")
        UndoJournalLocation.folderOverride = listURL
        try makeOldCourse("ICS3U", filmOf: 3 * megabyte)
        let filesKeptAtTheLine: Mutex<Int> = Mutex(0)
        UndoKillPoints.asALineIsWritten = {
            let kept: Int = (try? FileManager.default.subpathsOfDirectory(atPath: contentURL.path))?.count ?? 0
            filesKeptAtTheLine.withLock { (count: inout Int) in
                count = kept
            }
            ReferenceImportDiskFullTests.fillTheDisk(with: fillerURL)
        }

        let outcomes: [ReferenceImporter.Outcome] = await importCourses(try foundCourses())
        UndoKillPoints.asALineIsWritten = nil

        let kept: Int = filesKeptAtTheLine.withLock { (count: inout Int) -> Int in
            return count
        }
        XCTAssertGreaterThan(kept, 0, "Nothing was kept before the line, so nothing was proved.")
        XCTAssertEqual(outcomes, [.notImported(course: "ICS3U", reason: ReferenceImportWording.diskIsFull)])
        XCTAssertEqual(try namesInCourses(), [])
        XCTAssertEqual(try filesKept(in: contentURL), [])
        try FileManager.default.removeItem(at: fillerURL)
        XCTAssertEqual(undo(), .nothingToUndo)
    }

    /// The disk usually fills at the list, before any page of a change is
    /// written: the sheet still says so, though there is no page to name
    /// (#1068, ruling 220.1), and with room made Try Again goes in.
    /// MUST FAIL with the list's reason not carried.
    func testAClassNotAddedForWantOfRoomInTheListSaysTheDiskIsFull() async throws {
        try mountASmallDisk()
        UndoJournalLocation.folderOverride = diskURL.appendingPathComponent("list", isDirectory: true)
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: .menu)
        try AssistFixture.keepScheduledPublishingInside(made.root, for: self)
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "false", date: "2026-09-08", body: "Body.", in: made.course)
        try DuplicateAsNextClassTests.rememberTimetable(
            ["2026-09-08", "2026-09-10", "2026-09-14", "2026-09-16"], in: made.course
        )
        // The list is there already, as a teacher's is.
        let first: AssistToolOutcome = await AssistFixture.run("add_next_class", with: [:], on: made.runner)
        XCTAssertNil(first.saveStopped, first.summary)
        let classes: URL = made.course.directoryURL.appendingPathComponent("section1/All Classes")
        let namesBefore: [String] = try FileManager.default.contentsOfDirectory(atPath: classes.path).sorted()
        let fillerURL: URL = diskURL.appendingPathComponent("holiday.mov")
        ReferenceImportDiskFullTests.fillTheDisk(with: fillerURL)

        let outcome: AssistToolOutcome = await AssistFixture.run("add_next_class", with: [:], on: made.runner)

        let stopped: SaveThatStopped = try XCTUnwrap(outcome.saveStopped, outcome.summary)
        XCTAssertEqual(stopped.title, "The class was not added.")
        XCTAssertNil(stopped.row)
        XCTAssertEqual(stopped.howToPutItRight, SaveThatStopped.Wording.diskIsFull)
        XCTAssertEqual(try FileManager.default.contentsOfDirectory(atPath: classes.path).sorted(), namesBefore)

        try FileManager.default.removeItem(at: fillerURL)
        let again: AssistToolOutcome = await AssistFixture.run("add_next_class", with: [:], on: made.runner)
        XCTAssertNil(again.saveStopped, again.summary)
        XCTAssertEqual(try FileManager.default.contentsOfDirectory(atPath: classes.path).count, namesBefore.count + 1)
    }

    /// A new file of the list that could not be made says why.
    func testANewFileOfTheListThatCouldNotBeMadeSaysWhetherTheDiskIsFull() {
        XCTAssertTrue(FullDisk.isTheReason(for: UndoJournalError.couldNotStartASegment("journal-000002.jsonl", systemError: ENOSPC)))
        XCTAssertFalse(FullDisk.isTheReason(for: UndoJournalError.couldNotStartASegment("journal-000002.jsonl", systemError: EACCES)))
    }

    /// The teacher answered Replace: the course on the shelf is as it was.
    func testAReplaceThatFillsTheDiskLeavesTheOldCourseAsItWas() async throws {
        try mountASmallDisk()
        try makeOldCourse("ICS3U", filmOf: 0)
        let first: [ReferenceImporter.Outcome] = await importCourses(try foundCourses())
        guard case .imported(let old) = first.first else {
            return XCTFail("The first import failed: \(first)")
        }
        let oldURL: URL = coursesDirectoryURL.appendingPathComponent(old.folderName)
        let before: [String: Data] = try contents(of: oldURL)
        XCTAssertGreaterThan(before.count, 2)
        try write(20 * megabyte, to: oldFolderURL.appendingPathComponent("courses/ICS3U/Media/film.mov"))

        var requests: [ReferenceImporter.Request] = []
        for course in try foundCourses() {
            requests.append(ReferenceImporter.Request(
                course: course, schoolYear: 2025, answer: .replace(folderName: old.folderName)
            ))
        }
        let outcomes: [ReferenceImporter.Outcome] = await ReferenceImporter.importCourses(
            requests,
            into: coursesDirectoryURL,
            existingFolderNames: [old.folderName],
            alreadyShelved: [ReferenceCourseRule.Shelved(displayCode: "ICS3U", schoolYear: 2025, folderName: old.folderName)],
            from: oldFolderURL,
            replaceWorld: ReferenceReplacerTests.quietWorld(),
            progress: { _ in }
        )

        XCTAssertEqual(outcomes, [.notReplacedTheDiskIsFull(course: "ICS3U")])
        XCTAssertEqual(try namesInCourses(), [old.folderName])
        XCTAssertEqual(try contents(of: oldURL), before)
        XCTAssertEqual(undo(), .undone(seq: 1), "The newest step is not the first import.")
    }

    // MARK: - A replace, and the message of its own (ruling 221.11)

    /// The message's words, its button and which outcome has it.
    func testTheMessageOfAReplaceIsTheContracts() throws {
        let importing: [String: Any] = try ReferenceImportDiskFullTests.importing()
        let wording: [String: Any] = try XCTUnwrap(importing["wording"] as? [String: Any])
        XCTAssertEqual(ReferenceImportWording.diskIsFullTitle(course: "{course}"), wording["diskIsFullTitle"] as? String)
        XCTAssertEqual(ReferenceImportWording.theOldOneIsAsItWas(course: "{course}"), wording["theOldOneIsAsItWas"] as? String)
        XCTAssertEqual(
            ImportCoursesForReferenceSheet.diskIsFullMessage(course: "ICS3U"),
            "The disk is full. Make some room and import the course again.\n\nThe ICS3U you already have is as it was."
        )

        let stopped: [ReferenceImporter.Outcome] = [.notReplacedTheDiskIsFull(course: "ICS3U")]
        XCTAssertEqual(ImportCoursesForReferenceSheet.courseNotReplacedForAFullDisk(in: stopped), "ICS3U")
        XCTAssertEqual(ImportCoursesForReferenceSheet.stageAfterImporting(stopped), .choosing)
        let plain: [ReferenceImporter.Outcome] = [.notImported(course: "ICS3U", reason: ReferenceImportWording.diskIsFull)]
        XCTAssertNil(ImportCoursesForReferenceSheet.courseNotReplacedForAFullDisk(in: plain))
        XCTAssertEqual(ImportCoursesForReferenceSheet.stageAfterImporting(plain), .done)
    }

    /// Only a full disk, and only when the teacher answered Replace.
    func testOnlyAReplaceStoppedByAFullDiskHasItsOwnOutcome() {
        for replacing in [true, false] {
            for diskIsFull in [true, false] {
                let outcome: ReferenceImporter.Outcome = ReferenceImporter.outcomeNotImported(
                    course: "ICS3U", reason: "why", diskIsFull: diskIsFull, replacing: replacing
                )
                if replacing && diskIsFull {
                    XCTAssertEqual(outcome, .notReplacedTheDiskIsFull(course: "ICS3U"))
                } else {
                    XCTAssertEqual(outcome, .notImported(course: "ICS3U", reason: "why"))
                }
            }
        }
    }

    /// The backup of the old course fills the disk, at each point its writer
    /// has. The full disk is the store's own seam, no disk is filled.
    func testABackupThatFillsTheDiskLeavesTheOldCourseAsItWas() async throws {
        for stopAt in [SharedMediaStore.WritePoint.pendingWritten, .mediaStored, .zipWritten, .listCopied] {
            var world: ReferenceReplacer.World = ReferenceReplacerTests.quietWorld()
            world.backUp = { course, coursesDirectoryURL, _ in
                let store: SharedMediaStore = SharedMediaStore(
                    coursesDirectoryURL: coursesDirectoryURL,
                    hooks: SharedMediaStore.Hooks(
                        reached: { (point: SharedMediaStore.WritePoint) throws in
                            if point == stopAt {
                                throw NSError(domain: NSPOSIXErrorDomain, code: Int(ENOSPC))
                            }
                        },
                        copiedIntoTheStore: { (_: URL) in
                        },
                        tidiesUpAfterAFailure: true
                    )
                )
                return try store.writeSmallBackup(
                    courseFolderURL: course.directoryURL, courseCode: course.code,
                    zipName: "ICS3U-2025_backup_2026-11-13_183800_shared-media.zip",
                    rules: CourseArchiver.archiveRules(forFolderAt: course.directoryURL)
                ).zipURL
            }
            try await replaceStoppedByAFullDisk("the backup, at \(stopAt)", world: world)
            let backups: URL = coursesDirectoryURL.appendingPathComponent("_backups/ICS3U-2025")
            XCTAssertEqual(try filesKept(in: backups), [], "\(stopAt): something of the backup is left")
        }
    }

    /// The swap: the old course taken out, and the new one taken in, each
    /// refused by a full disk through the rename's own seam.
    func testASwapThatFillsTheDiskLeavesTheOldCourseAsItWas() async throws {
        for place in ["taking the old one out", "taking the new one in"] {
            // By name: the swap spells the temporary folder's own path its own way.
            let refused: String = place == "taking the old one out"
                ? "ICS3U-2025" : ReferenceStaging.stagingName(for: "ICS3U-2025")
            var world: ReferenceReplacer.World = ReferenceReplacerTests.quietWorld()
            world.swap = { step in
                UndoKillPoints.exclusiveRenameFails = { (from: String, _: String) in
                    return (from as NSString).lastPathComponent == refused ? ENOSPC : nil
                }
                defer {
                    UndoKillPoints.exclusiveRenameFails = nil
                }
                try step.make()
            }
            try await replaceStoppedByAFullDisk(place, world: world)
        }
    }

    /// The same with nothing pretended: the real `zip` meets a disk with no
    /// room left. MUST FAIL with what `zip` printed not read.
    func testARealZipThatMeetsAFullDiskSaysSo() async throws {
        try mountASmallDisk()
        let fillerURL: URL = diskURL.appendingPathComponent("holiday.mov")
        var world: ReferenceReplacer.World = ReferenceReplacerTests.quietWorld()
        world.backUp = { course, coursesDirectoryURL, _ in
            let store: SharedMediaStore = SharedMediaStore(
                coursesDirectoryURL: coursesDirectoryURL,
                hooks: SharedMediaStore.Hooks(
                    reached: { (point: SharedMediaStore.WritePoint) throws in
                        // The next thing written is the zip.
                        if point == .mediaStored {
                            ReferenceImportDiskFullTests.fillTheDisk(with: fillerURL)
                        }
                    },
                    copiedIntoTheStore: { (_: URL) in
                    },
                    tidiesUpAfterAFailure: true
                )
            )
            return try store.writeSmallBackup(
                courseFolderURL: course.directoryURL, courseCode: course.code,
                zipName: "ICS3U-2025_backup_2026-11-13_183800_shared-media.zip",
                rules: CourseArchiver.archiveRules(forFolderAt: course.directoryURL)
            ).zipURL
        }
        try await replaceStoppedByAFullDisk("the backup, by the real zip", world: world)
        XCTAssertTrue(FileManager.default.fileExists(atPath: fillerURL.path), "The disk was never filled.")
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertTrue(trail.contains("zip I/O error: No space left on device"), "It was not zip that met the full disk: \(trail)")
    }

    /// What the backup leaves out is held in a zip of its own, made after the
    /// backup: that `zip`, on a disk with no room left, is told the same way.
    func testARealZipOfWhatTheBackupLeavesOutSaysTheDiskIsFull() throws {
        try mountASmallDisk()
        let workingFolderURL: URL = coursesDirectoryURL.deletingLastPathComponent()
        let courseURL: URL = coursesDirectoryURL.appendingPathComponent("ICS3U")
        try write(1_000, to: courseURL.appendingPathComponent("node_modules/a.txt"))
        let heldPlace: URL = workingFolderURL.appendingPathComponent(UndoHeldByZip.heldPlace, isDirectory: true)
        try FileManager.default.createDirectory(at: heldPlace, withIntermediateDirectories: true)
        ReferenceImportDiskFullTests.fillTheDisk(with: diskURL.appendingPathComponent("holiday.mov"))

        XCTAssertThrowsError(try CourseArchiver.holdLeftOut(
            ["node_modules/a.txt"], ofFolderAt: courseURL, workingFolderURL: workingFolderURL
        )) { (error: Error) in
            XCTAssertTrue(FullDisk.isTheReason(for: error), "\(error)")
        }
        XCTAssertEqual(try filesKept(in: heldPlace), [])

        // Another failure of the same program is not a full disk.
        try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: heldPlace.path)
        defer {
            try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: heldPlace.path)
        }
        XCTAssertThrowsError(try CourseArchiver.holdLeftOut(
            ["node_modules/a.txt"], ofFolderAt: courseURL, workingFolderURL: workingFolderURL
        )) { (error: Error) in
            XCTAssertFalse(FullDisk.isTheReason(for: error), "\(error)")
        }
    }

    /// The Undo list itself has no room for the step of a Replace: the list
    /// answers only that it could not record it, and the step says why.
    func testAnUndoListWithNoRoomLeavesTheOldCourseAsItWas() async throws {
        try mountASmallDisk()
        UndoJournalLocation.folderOverride = diskURL.appendingPathComponent("list", isDirectory: true)
        let fillerURL: URL = diskURL.appendingPathComponent("holiday.mov")
        var world: ReferenceReplacer.World = ReferenceReplacerTests.quietWorld()
        world.swap = { step in
            ReferenceImportDiskFullTests.fillTheDisk(with: fillerURL)
            defer {
                try? FileManager.default.removeItem(at: fillerURL)
            }
            do {
                try step.make()
            } catch {
                XCTAssertTrue(step.theListHadNoRoom, "It was not the list that had no room: \(error)")
                throw error
            }
        }
        try await replaceStoppedByAFullDisk("the Undo list", world: world)
    }

    /// Imports ICS3U, replaces it in a world whose disk fills, and checks all
    /// that ruling 221.11 says of it. The folder is put away again for the
    /// next turn.
    func replaceStoppedByAFullDisk(_ place: String, world: ReferenceReplacer.World) async throws {
        try FileManager.default.createDirectory(at: coursesDirectoryURL, withIntermediateDirectories: true)
        try makeOldCourse("ICS3U", filmOf: 1_000)
        let first: [ReferenceImporter.Outcome] = await importCourses(try foundCourses())
        guard case .imported(let old) = first.first else {
            return XCTFail("\(place): the first import failed: \(first)")
        }
        XCTAssertEqual(old.folderName, "ICS3U-2025")
        let oldURL: URL = coursesDirectoryURL.appendingPathComponent(old.folderName)
        let before: [String: Data] = try contents(of: oldURL)
        XCTAssertGreaterThan(before.count, 2)
        let film: URL = oldURL.appendingPathComponent("Media/film.mov")
        XCTAssertTrue(ReferenceLock.isLocked(film), place)
        // Another course than the one already there: two the same change nothing.
        try write(2_000, to: oldFolderURL.appendingPathComponent("courses/ICS3U/Media/film.mov"), of: 0x42)

        let outcomes: [ReferenceImporter.Outcome] = await ReferenceImporter.importCourses(
            [ReferenceImporter.Request(
                course: try XCTUnwrap(try foundCourses().first), schoolYear: 2025, answer: .replace(folderName: old.folderName)
            )],
            into: coursesDirectoryURL,
            existingFolderNames: [old.folderName],
            alreadyShelved: [ReferenceCourseRule.Shelved(displayCode: "ICS3U", schoolYear: 2025, folderName: old.folderName)],
            from: oldFolderURL,
            replaceWorld: world,
            progress: { _ in }
        )

        XCTAssertEqual(outcomes, [.notReplacedTheDiskIsFull(course: "ICS3U")], place)
        XCTAssertEqual(try contents(of: oldURL), before, place)
        XCTAssertTrue(ReferenceLock.isLocked(film), "\(place): the old course is not locked as it was")
        for name in try namesInCourses() where name != "_backups" {
            XCTAssertEqual(name, old.folderName, "\(place): something of the new course is left")
        }
        XCTAssertTrue(ActivityTrail.store.activityText(includingPrompts: true).contains(
            "could not import ICS3U for reference from \(oldFolderURL.lastPathComponent) — \(ReferenceImportWording.diskIsFull)"
        ), place)
        // The newest step is still the first import: undone, the course is gone.
        guard case .undone = undo() else {
            return XCTFail("\(place): the first import could not be undone")
        }
        XCTAssertFalse(FileManager.default.fileExists(atPath: oldURL.path), "\(place): a step was made for the replace")

        ReferenceLock.clearLock(at: parentURL)
        let listURL: URL = UndoJournalLocation.folderOverride ?? parentURL.appendingPathComponent("list")
        for folder in [coursesDirectoryURL, oldFolderURL, listURL] {
            try FileManager.default.removeItem(at: folder)
        }
    }

    // MARK: - Helpers

    /// Sixteen megabytes, mounted at `diskURL`, with an empty working folder.
    /// Mac OS Extended, which shares no file's space, as a disk that is not
    /// the teacher's own does not.
    func mountASmallDisk() throws {
        let imageURL: URL = parentURL.appendingPathComponent("small.dmg")
        let made: Int32? = UndoOnAnExFATDriveTests.runHdiutil(
            ["create", "-size", "16m", "-fs", "HFS+", "-volname", "PlantoirSmall", imageURL.path]
        )
        if made != 0 {
            throw XCTSkip("hdiutil could not make a disk image here (\(UndoOnAnExFATDriveTests.said(made))), so no disk was filled")
        }
        let mountPoint: URL = diskURL
        UndoOnAnExFATDriveTests.mountedAt.withLock { (place: inout URL?) in
            place = mountPoint
        }
        let mounted: Int32? = UndoOnAnExFATDriveTests.runHdiutil(
            ["attach", "-nobrowse", "-noverify", "-mountpoint", mountPoint.path, imageURL.path]
        )
        if mounted != 0 {
            throw XCTSkip("hdiutil could not mount a disk image here (\(UndoOnAnExFATDriveTests.said(mounted))), so no disk was filled")
        }
        // Never the Mac's own disk: a small one, or the test stops here.
        try XCTSkipIf(try roomOnTheDisk() > Int64(32 * megabyte), "the small disk is not mounted")
        try FileManager.default.createDirectory(at: coursesDirectoryURL, withIntermediateDirectories: true)
    }

    /// Writes one file until the small disk has no room, in smaller and
    /// smaller pieces.
    nonisolated static func fillTheDisk(with fillerURL: URL) {
        // Only ever the small disk: twice its size at most.
        var bytesLeft: Int = 32 * 1_048_576
        FileManager.default.createFile(atPath: fillerURL.path, contents: Data())
        guard let handle = try? FileHandle(forWritingTo: fillerURL) else {
            return
        }
        for size in [1_048_576, 65_536, 4_096] {
            let piece: Data = Data(repeating: 0x43, count: size)
            while bytesLeft > 0 {
                do {
                    try handle.write(contentsOf: piece)
                    bytesLeft -= size
                } catch {
                    break
                }
            }
        }
        try? handle.close()
    }

    func roomOnTheDisk() throws -> Int64 {
        var about: statfs = statfs()
        XCTAssertEqual(statfs(diskURL.path, &about), 0)
        return Int64(about.f_bavail) * Int64(about.f_bsize)
    }

    /// A course of last year's, with one film of that many bytes.
    func makeOldCourse(_ code: String, filmOf byteCount: Int) throws {
        try UndoActionStepsTests.writeOldCourse(code, in: oldFolderURL.appendingPathComponent("courses"))
        if byteCount > 0 {
            try write(byteCount, to: oldFolderURL.appendingPathComponent("courses/\(code)/Media/film.mov"))
        }
    }

    func write(_ byteCount: Int, to url: URL, of byte: UInt8 = 0x41) throws {
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data(repeating: byte, count: byteCount).write(to: url)
    }

    func foundCourses() throws -> [ReferenceImportSource.FoundCourse] {
        let outcome: ReferenceImportSource.Outcome = ReferenceImportSource.resolve(
            chosen: oldFolderURL,
            workingFolderURL: coursesDirectoryURL.deletingLastPathComponent(),
            leavingBehind: ReferenceImporter.leftBehindNames
        )
        guard case .found(let source) = outcome else {
            XCTFail("The old folder was refused: \(outcome)")
            return []
        }
        return source.courses
    }

    func importCourses(_ courses: [ReferenceImportSource.FoundCourse]) async -> [ReferenceImporter.Outcome] {
        var requests: [ReferenceImporter.Request] = []
        for course in courses {
            requests.append(ReferenceImporter.Request(course: course, schoolYear: 2025))
        }
        return await ReferenceImporter.importCourses(
            requests, into: coursesDirectoryURL, existingFolderNames: [], alreadyShelved: [],
            from: oldFolderURL, progress: { _ in }
        )
    }

    func undo() -> UndoOutcome {
        let workingFolderURL: URL = coursesDirectoryURL.deletingLastPathComponent()
        let listURL: URL = UndoJournalLocation.folderOverride ?? parentURL
        return UndoJournal(folderURL: listURL).undoNewest(resolveRoot: { _ in workingFolderURL })
    }

    /// Everything in `courses/` but Plantoir's own folder, hidden names too.
    func namesInCourses() throws -> [String] {
        var names: [String] = []
        for name in try FileManager.default.contentsOfDirectory(atPath: coursesDirectoryURL.path) where name != ".internal" {
            names.append(name)
        }
        return names.sorted()
    }

    func filesKept(in folderURL: URL) throws -> [String] {
        var files: [String] = []
        for path in (try? FileManager.default.subpathsOfDirectory(atPath: folderURL.path)) ?? [] {
            var isFolder: ObjCBool = false
            let isThere: Bool = FileManager.default.fileExists(
                atPath: folderURL.appendingPathComponent(path).path, isDirectory: &isFolder
            )
            if isThere && !isFolder.boolValue {
                files.append(path)
            }
        }
        return files
    }

    func contents(of folderURL: URL) throws -> [String: Data] {
        var found: [String: Data] = [:]
        for path in try filesKept(in: folderURL) {
            found[path] = try Data(contentsOf: folderURL.appendingPathComponent(path))
        }
        return found
    }

    static func importing() throws -> [String: Any] {
        let url: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts/shared-rules.json")
        let all: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any]
        )
        let reference: [String: Any] = try XCTUnwrap(all["referenceCourses"] as? [String: Any])
        return try XCTUnwrap(reference["importing"] as? [String: Any])
    }

    static func rules() throws -> [String: Any] {
        return try XCTUnwrap(try importing()["whenTheDiskFills"] as? [String: Any])
    }

    /// The error a case's `mac` column describes.
    static func error(_ given: [String: Any], in name: String) throws -> Error {
        if let inside = given["inside"] as? [String: Any] {
            let inner: Error = try error(inside, in: name)
            return CocoaError(.fileWriteUnknown, userInfo: [NSUnderlyingErrorKey: inner])
        }
        if let word = given["posix"] as? String {
            return NSError(domain: NSPOSIXErrorDomain, code: Int(try number(word, in: name)))
        }
        if let word = given["copying"] as? String {
            return ReferenceTreeCopier.Trouble.couldNotCopy(
                name: "film.mov", reason: "the system's own words", systemError: try number(word, in: name)
            )
        }
        switch given["cocoa"] as? String {
        case "fileWriteOutOfSpace":
            return CocoaError(.fileWriteOutOfSpace)
        case "fileWriteNoPermission":
            return CocoaError(.fileWriteNoPermission)
        default:
            break
        }
        switch given["takingIn"] as? String {
        case "diskIsFull":
            return JournaledStepError.refused(.couldNotWrite(path: "courses/ICS3U-2025", diskIsFull: true), fileName: "ICS3U-2025")
        case "listHadNoRoom":
            return NoRoomToRecordTheStep()
        case "refused":
            return JournaledStepError.refused(.couldNotWrite(path: "courses/ICS3U-2025"), fileName: "ICS3U-2025")
        default:
            break
        }
        let diskIsFull: Bool = given["diskIsFull"] as? Bool ?? false
        switch given["replacing"] as? String {
        case "couldNotReplace":
            return ReferenceReplacer.Problem.couldNotReplace(course: "ICS3U", diskIsFull: diskIsFull)
        case "couldNotBackUp":
            return ReferenceReplacer.Problem.couldNotBackUp(course: "ICS3U", diskIsFull: diskIsFull)
        case "aFileIsOpen":
            return ReferenceReplacer.Problem.fileIsOpen(course: "ICS3U", file: nil)
        default:
            break
        }
        XCTFail("Unknown error in: \(name)")
        return CocoaError(.fileWriteUnknown)
    }

    static func number(_ word: String, in name: String) throws -> Int32 {
        let numbers: [String: Int32] = ["ENOSPC": ENOSPC, "EDQUOT": EDQUOT, "EROFS": EROFS]
        return try XCTUnwrap(numbers[word], "Unknown system error \(word) in: \(name)")
    }
}
