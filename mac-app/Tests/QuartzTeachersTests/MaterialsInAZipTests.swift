import XCTest
@testable import QuartzTeachers

/// A course's materials in an archive and a backup of it, and back again
/// (#1257; `contracts/course-management.json` → `backups.materials`).
@MainActor
final class MaterialsInAZipTests: XCTestCase {

    // MARK: - Stored properties

    private var root: URL = FileManager.default.temporaryDirectory

    private var previousTrail: ProblemReportStore = ActivityTrail.store

    // MARK: - Computed properties

    private var workingFolder: URL {
        return root.appendingPathComponent("Teaching", isDirectory: true)
    }

    private var repositoryRoot: URL {
        return URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
    }

    private var outside: URL {
        return root.appendingPathComponent("Elsewhere", isDirectory: true)
    }

    private var coursesURL: URL {
        return workingFolder.appendingPathComponent("courses", isDirectory: true)
    }

    private var courseURL: URL {
        return coursesURL.appendingPathComponent("ICS3U", isDirectory: true)
    }

    private var materialsURL: URL {
        return workingFolder.appendingPathComponent("ICS3U Materials", isDirectory: true)
    }

    // MARK: - Set up

    override func setUp() async throws {
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("materials-zip-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: coursesURL, withIntermediateDirectories: true)
        try FileManager.default.createDirectory(at: outside, withIntermediateDirectories: true)
        UndoJournalLocation.folderOverride = root.appendingPathComponent("list")
        previousTrail = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent("trail"))
        BuildOutputLocation.buildsRootOverride = root.appendingPathComponent("builds")
        ScheduledDeploy.launchAgentsDirectoryOverride = root.appendingPathComponent("LaunchAgents")
        ScheduledDeploy.scheduledScriptsDirectoryOverride = root.appendingPathComponent("scheduled")
    }

    override func tearDown() async throws {
        ActivityTrail.store = previousTrail
        CourseActivity.reset()
        UndoJournalLocation.folderOverride = nil
        BuildOutputLocation.buildsRootOverride = nil
        ScheduledDeploy.launchAgentsDirectoryOverride = nil
        ScheduledDeploy.scheduledScriptsDirectoryOverride = nil
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - What a zip holds

    func testEveryContractCase() async throws {
        let rule: [String: Any] = try contractRule()
        XCTAssertEqual(rule["nameInTheZip"] as? String, MaterialsInAZip.nameInTheZip)
        let table: [String: Any] = try XCTUnwrap(rule["zipCases"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(table["cases"] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty)
        for (index, one) in cases.enumerated() {
            workingFolderIsNew(index)
            let folder: String = try XCTUnwrap(one["folder"] as? String)
                .replacingOccurrences(of: "{workingFolder}", with: workingFolder.path)
                .replacingOccurrences(of: "{outside}", with: outside.path)
            let course: Course = try makeCourse(recording: folder)
            if one["onDisk"] as? Bool != false {
                try write("quiz", to: place(folder).appendingPathComponent("quiz.tex"))
            }
            if one["archive"] as? String == "stops" {
                XCTAssertEqual(one["backUpNow"] as? String, "stops")
                try await expectNothingCopied(course, as: MaterialsNotCopied.holdsTheCourses(course: "ICS3U"))
            } else {
                let archive: URL = try await CourseArchiver.archiveCourse(course, coursesDirectoryURL: coursesURL)
                XCTAssertEqual(holdsMaterials(archive), one["archive"] as? Bool, "\(folder): archive")
                let backUpNow: URL = try await backUp(for: .teacherPressedBackUp)
                XCTAssertEqual(holdsMaterials(backUpNow), one["backUpNow"] as? Bool, "\(folder): Back Up Now")
            }
            let own: [BackupOccasion] = [
                .beforeAnAction, .assistant(sectionNumber: 1), .menu(sectionNumber: 1, inMenu: .classes),
            ]
            for occasion in own {
                let madeByPlantoir: URL = try await backUp(for: occasion)
                XCTAssertEqual(
                    holdsMaterials(madeByPlantoir), one["madeByPlantoir"] as? Bool, "\(folder): \(occasion)"
                )
            }
        }
    }

    /// Inside the course it is in the zip already, and a folder that only
    /// holds the working folder stops as the working folder itself does.
    func testAFolderAroundOrInsideTheCourse() async throws {
        let own: Course = try makeCourse(recording: "courses/ICS3U/Handouts")
        try write("quiz", to: courseURL.appendingPathComponent("Handouts/quiz.tex"))
        let archive: URL = try await CourseArchiver.archiveCourse(own, coursesDirectoryURL: coursesURL)
        XCTAssertTrue(SharedMediaTestFiles.zipEntries(archive).contains("ICS3U/Handouts/quiz.tex"))
        XCTAssertFalse(holdsMaterials(archive))
        for folder in [root.path, coursesURL.path, coursesURL.appendingPathComponent("_backups").path] {
            workingFolderIsNew(0)
            let course: Course = try makeCourse(recording: folder)
            try await expectNothingCopied(course, as: MaterialsNotCopied.holdsTheCourses(course: "ICS3U"))
        }
    }

    /// An empty folder is no reason to stop, and two courses that share one
    /// each take a copy and leave it where it is.
    func testAnEmptyAndASharedFolder() async throws {
        let course: Course = try makeCourse(recording: "ICS3U Materials")
        try FileManager.default.createDirectory(at: materialsURL, withIntermediateDirectories: true)
        let empty: URL = try await CourseArchiver.archiveCourse(course, coursesDirectoryURL: coursesURL)
        XCTAssertTrue(SharedMediaTestFiles.zipEntries(empty).contains("ICS3U/course_config.json"))
        try write("quiz", to: materialsURL.appendingPathComponent("quiz.tex"))
        let second: Course = try makeCourse(recording: "ICS3U Materials", code: "ICS4U")
        for one in [course, second] {
            try await CourseArchiver.archiveAndRemoveCourse(one, coursesDirectoryURL: coursesURL)
            XCTAssertEqual(files(in: materialsURL), ["quiz.tex": Data("quiz".utf8)])
        }
        var copies: Int = 0
        for item in archivedItems() where holdsMaterials(item.fileURL) {
            copies += 1
        }
        XCTAssertEqual(copies, 2)
    }

    /// A reference course by the code the teacher reads, not its folder's.
    func testTheNameACourseIsCalledBy() throws {
        let kept: URL = coursesURL.appendingPathComponent("ICS3U-2025")
        try write(
            "{\"course_code\": \"ICS3U\", \"kept_for_reference\": true}", to: kept.appendingPathComponent("course_config.json")
        )
        XCTAssertEqual(MaterialsInAZip.name(ofCourseAt: kept), "ICS3U")
        XCTAssertEqual(MaterialsInAZip.name(ofCourseAt: coursesURL.appendingPathComponent("ICS4U")), "ICS4U")
    }

    /// Another disk holds the copy and the zip at once.
    func testTheRoomACopyNeeds() throws {
        XCTAssertEqual(MaterialsInAZip.roomNeeded(bytes: 10, isShared: true), 10)
        XCTAssertEqual(MaterialsInAZip.roomNeeded(bytes: 10, isShared: false), 20)
    }

    /// Whole, in folders, a locked file with them, and the folder itself
    /// untouched; no second copy is left on the disk.
    func testTheWholeFolderGoesIn() async throws {
        let course: Course = try makeCourse(recording: "ICS3U Materials")
        try fillTheMaterials()
        let locked: URL = materialsURL.appendingPathComponent("Unit 1/quiz.pdf")
        try FileManager.default.setAttributes([.immutable: true], ofItemAtPath: locked.path)
        defer { try? FileManager.default.setAttributes([.immutable: false], ofItemAtPath: locked.path) }
        let archive: URL = try await CourseArchiver.archiveCourse(course, coursesDirectoryURL: coursesURL)
        let unpacked: URL = root.appendingPathComponent("unpacked")
        XCTAssertTrue(UndoHeldByZip.unzip(zipPath: archive.path, into: unpacked))
        XCTAssertEqual(files(in: unpacked.appendingPathComponent("_Materials")), files(in: materialsURL))
        XCTAssertEqual(files(in: materialsURL).count, 3)
        // The copy it is zipped from, which is locked as the file is.
        let copy: URL = root.appendingPathComponent("copy")
        try FileManager.default.createDirectory(at: copy, withIntermediateDirectories: true)
        try FileManager.default.copyItem(at: materialsURL, to: copy.appendingPathComponent("_Materials"))
        MaterialsInAZip.remove(copy)
        let isLeft: Bool = FileManager.default.fileExists(atPath: copy.path)
        ReferenceLock.clearLock(at: copy)
        XCTAssertFalse(isLeft, "the copy is left on the disk")
    }

    /// A copy that cannot be made leaves no zip, and the course where it was.
    func testACopyThatCannotBeMadeRemovesNothing() async throws {
        let course: Course = try makeCourse(recording: "ICS3U Materials")
        try fillTheMaterials()
        let unreadable: URL = materialsURL.appendingPathComponent("Unit 1/quiz.pdf")
        try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: unreadable.path)
        try await expectNothingCopied(course, as: MaterialsNotCopied.couldNotBeRead(file: "quiz.pdf", folder: materialsURL.path))
    }

    /// A folder that cannot be looked into is not taken for one that is gone.
    func testAFolderThatCannotBeLookedIntoRemovesNothing() async throws {
        let course: Course = try makeCourse(recording: outside.appendingPathComponent("Closed/Handouts").path)
        let closed: URL = outside.appendingPathComponent("Closed")
        try write("quiz", to: closed.appendingPathComponent("Handouts/quiz.tex"))
        try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: closed.path)
        defer { try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: closed.path) }
        try await expectNothingCopied(course, as: MaterialsNotCopied.couldNotBeRead(file: nil, folder: closed.path + "/Handouts"))
    }

    func testADriveThatIsNotConnectedRemovesNothing() async throws {
        let folder: String = "/Volumes/no-drive-\(UUID().uuidString)/Handouts"
        let course: Course = try makeCourse(recording: folder)
        try await expectNothingCopied(course, as: MaterialsNotCopied.driveIsNotConnected(folder: folder))
    }

    /// A folder that is simply gone never keeps a course from being removed.
    func testAFolderThatIsGoneDoesNotKeepTheCourse() async throws {
        let course: Course = try makeCourse(recording: outside.appendingPathComponent("Handouts").path)
        try await CourseArchiver.archiveAndRemoveCourse(course, coursesDirectoryURL: coursesURL)
        XCTAssertFalse(FileManager.default.fileExists(atPath: courseURL.path))
        XCTAssertEqual(archivedItems().count, 1)
    }

    /// Remove Course and Back Up Now each stop for `reason`, and leave the
    /// course and no zip.
    private func expectNothingCopied(_ course: Course, as reason: MaterialsNotCopied) async throws {
        let removal: ScheduledDeployCleanup.RemovalResult = await ScheduledDeployCleanup.removeCourse(
            course, coursesDirectoryURL: coursesURL, runner: FakeLaunchControl()
        )
        XCTAssertFalse(removal.didRemove)
        XCTAssertNil(removal.problem, "it has an alert of its own")
        XCTAssertEqual(removal.materialsNotCopied, reason)
        XCTAssertTrue(FileManager.default.fileExists(atPath: courseURL.path))
        do {
            _ = try await backUp(for: .teacherPressedBackUp)
            XCTFail("a backup was made without the materials")
        } catch {
            XCTAssertEqual(error as? MaterialsNotCopied, reason)
        }
        let zips: [String] = (try? FileManager.default.contentsOfDirectory(
            atPath: coursesURL.appendingPathComponent("_backups/ICS3U").path
        )) ?? []
        XCTAssertEqual(zips, [])
    }

    /// What backups use counts a Back Up Now's materials, as its Media.
    func testTheMaterialsCountTowardTheLimit() async throws {
        _ = try makeCourse(recording: "ICS3U Materials")
        try FileManager.default.createDirectory(at: materialsURL, withIntermediateDirectories: true)
        var bytes: Data = Data()
        for _ in 0..<200_000 {
            bytes.append(UInt8.random(in: 0...255))
        }
        try bytes.write(to: materialsURL.appendingPathComponent("scan.pdf"))
        _ = try await backUp(for: .teacherPressedBackUp)
        XCTAssertGreaterThan(BackupSpace.inUse(BackupSpace.entries(inCoursesDirectory: coursesURL)), 200_000)
        XCTAssertEqual(MaterialsInAZip.bytes(ofCourseAt: courseURL), 200_000, "asked for before a restore's archive")
    }

    // MARK: - Removed and restored

    /// Removed: the folder stays. Restored with the folder gone: it is back,
    /// in the one step, and Undo and Redo take it with the course.
    func testRestoringBringsTheMaterialsBack() async throws {
        let course: Course = try makeCourse(recording: "ICS3U Materials")
        try fillTheMaterials()
        let asTheyWere: [String: Data] = files(in: materialsURL)
        try await CourseArchiver.archiveAndRemoveCourse(course, coursesDirectoryURL: coursesURL)
        XCTAssertFalse(FileManager.default.fileExists(atPath: courseURL.path))
        XCTAssertEqual(files(in: materialsURL), asTheyWere, "the folder stays where it is")

        try FileManager.default.removeItem(at: materialsURL)
        try await CourseRestorer.restore(try XCTUnwrap(archivedItems().first), coursesDirectoryURL: coursesURL, courses: [])
        XCTAssertEqual(files(in: materialsURL), asTheyWere)
        XCTAssertTrue(isDone(undo()))
        XCTAssertFalse(FileManager.default.fileExists(atPath: materialsURL.path), "Undo takes them out with the course")
        XCTAssertFalse(FileManager.default.fileExists(atPath: courseURL.path))
        XCTAssertTrue(isDone(redo()))
        XCTAssertEqual(files(in: materialsURL), asTheyWere)
        XCTAssertTrue(FileManager.default.fileExists(atPath: courseURL.path))
    }

    /// A folder still there is kept as it is, newer work included, by every
    /// restore of a whole course.
    func testAFolderStillThereIsKept() async throws {
        let course: Course = try makeCourse(recording: "ICS3U Materials")
        try fillTheMaterials()
        let backup: URL = try await backUp(for: .teacherPressedBackUp)
        try write("newer", to: materialsURL.appendingPathComponent("Unit 1/quiz.tex"))
        try FileManager.default.removeItem(at: materialsURL.appendingPathComponent("notes.txt"))
        let newer: [String: Data] = files(in: materialsURL)
        try await restoreInPlace(backup, course)
        XCTAssertEqual(files(in: materialsURL), newer, "from Backups")
        try await CourseArchiver.archiveAndRemoveCourse(course, coursesDirectoryURL: coursesURL)
        for item in archivedItems() {
            if !FileManager.default.fileExists(atPath: courseURL.path) {
                try await CourseRestorer.restore(item, coursesDirectoryURL: coursesURL, courses: [])
            }
        }
        XCTAssertTrue(FileManager.default.fileExists(atPath: courseURL.path))
        XCTAssertEqual(files(in: materialsURL), newer, "from Archived")
    }

    /// Over the course that is there: the same step, its folder inside
    /// another that is gone too.
    func testRestoringABackupBringsTheMaterialsBack() async throws {
        let course: Course = try makeCourse(recording: "Shared/Handouts")
        let folder: URL = workingFolder.appendingPathComponent("Shared/Handouts")
        try write("quiz", to: folder.appendingPathComponent("quiz.tex"))
        let backup: URL = try await backUp(for: .teacherPressedBackUp)
        try FileManager.default.removeItem(at: workingFolder.appendingPathComponent("Shared"))
        // A course restored to just what it was has nothing to redo.
        try write("changed", to: courseURL.appendingPathComponent("section1/index.md"))
        try await restoreInPlace(backup, course)
        XCTAssertEqual(files(in: folder), ["quiz.tex": Data("quiz".utf8)])
        XCTAssertTrue(isDone(undo()))
        XCTAssertFalse(FileManager.default.fileExists(atPath: folder.path))
        XCTAssertTrue(FileManager.default.fileExists(atPath: courseURL.path))
        XCTAssertTrue(isDone(redo()))
        XCTAssertEqual(files(in: folder), ["quiz.tex": Data("quiz".utf8)])
    }

    /// From Backups, with no course there.
    func testABackupOfACourseThatIsGoneBringsThemBack() async throws {
        _ = try makeCourse(recording: "ICS3U Materials")
        try fillTheMaterials()
        let asTheyWere: [String: Data] = files(in: materialsURL)
        let backup: BackupItem = try item(try await backUp(for: .teacherPressedBackUp))
        try FileManager.default.removeItem(at: materialsURL)
        try FileManager.default.removeItem(at: courseURL)
        try CourseRestorer.restoreBackup(backup, coursesDirectoryURL: coursesURL)
        XCTAssertEqual(files(in: materialsURL), asTheyWere)
        XCTAssertTrue(isDone(undo()))
        XCTAssertFalse(FileManager.default.fileExists(atPath: materialsURL.path))
    }

    /// A restore that stops leaves the course, and no materials, behind.
    func testARestoreThatDoesNotGoAheadTakesThemAway() async throws {
        let course: Course = try makeCourse(recording: "ICS3U Materials")
        try fillTheMaterials()
        let backup: URL = try await backUp(for: .teacherPressedBackUp)
        try FileManager.default.removeItem(at: materialsURL)
        let real: RestoreSwap.Hooks = RestoreSwap.Hooks.real
        let place: String = materialsURL.path
        var wasThere: Bool = false
        let failing: RestoreSwap.Hooks = RestoreSwap.Hooks(
            step: real.step,
            move: { (_: URL, _: URL) throws in
                wasThere = FileManager.default.fileExists(atPath: place)
                throw CocoaError(.fileWriteNoPermission)
            },
            moveBack: real.moveBack, flushes: false
        )
        do {
            try await restoreInPlace(backup, course, hooks: failing)
            XCTFail("the restore went ahead")
        } catch {
            XCTAssertTrue(wasThere, "they were put back before the course's files moved")
            XCTAssertFalse(FileManager.default.fileExists(atPath: materialsURL.path))
            XCTAssertTrue(FileManager.default.fileExists(atPath: courseURL.path))
        }
    }

    /// A zip made before materials went into one brings the course alone.
    func testAZipWithoutMaterialsBringsTheCourseAlone() async throws {
        let course: Course = try makeCourse(recording: "ICS3U Materials")
        try await CourseArchiver.archiveAndRemoveCourse(course, coursesDirectoryURL: coursesURL)
        try await CourseRestorer.restore(
            try XCTUnwrap(archivedItems().first), coursesDirectoryURL: coursesURL, courses: [],
            tellingOfMaterials: { (news: MaterialsNews) in XCTFail("\(news)") }
        )
        XCTAssertTrue(FileManager.default.fileExists(atPath: courseURL.path))
        XCTAssertFalse(FileManager.default.fileExists(atPath: materialsURL.path))
        XCTAssertEqual(archivedItems().count, 0)
    }

    // MARK: - An archive that holds the only copy

    /// Removed, the folder deleted, and the removal undone: the materials are
    /// back; the next change then lets the archive go, as it holds no more.
    func testUndoOfARemovalBringsTheMaterialsBack() async throws {
        let course: Course = try makeCourse(recording: "ICS3U Materials")
        try fillTheMaterials()
        let asTheyWere: [String: Data] = files(in: materialsURL)
        try await CourseArchiver.archiveAndRemoveCourse(course, coursesDirectoryURL: coursesURL)
        try FileManager.default.removeItem(at: materialsURL)
        let undone: UndoOutcome = await moveInTheApp(.backward)
        XCTAssertTrue(isDone(undone))
        XCTAssertEqual(files(in: materialsURL), asTheyWere)
        XCTAssertEqual(archivedItems().count, 0)
        let redone: UndoOutcome = await moveInTheApp(.forward)
        XCTAssertTrue(isDone(redone), "the record is as it was")
        XCTAssertEqual(files(in: materialsURL), asTheyWere, "the folder stays")
        XCTAssertEqual(archivedItems().count, 1)
        let again: UndoOutcome = await moveInTheApp(.backward)
        XCTAssertTrue(isDone(again))
        try await makeAnotherChange()
        XCTAssertEqual(heldZips(), [])
        XCTAssertEqual(archivedItems().count, 0)
    }

    /// Newer work in a folder still there is kept by that Undo, and the
    /// archive, which alone has the older, goes back to Archived.
    func testAnUndoneRemovalNeverEndsTheOnlyCopy() async throws {
        let course: Course = try makeCourse(recording: "ICS3U Materials")
        try fillTheMaterials()
        try await CourseArchiver.archiveAndRemoveCourse(course, coursesDirectoryURL: coursesURL)
        try write("newer", to: materialsURL.appendingPathComponent("notes.txt"))
        let undone: UndoOutcome = await moveInTheApp(.backward)
        XCTAssertTrue(isDone(undone))
        XCTAssertEqual(files(in: materialsURL)["notes.txt"], Data("newer".utf8))
        try await makeAnotherChange()
        XCTAssertEqual(heldZips(), [])
        XCTAssertEqual(archivedItems().count, 1, "it alone holds the older notes")
    }

    /// They cannot be put back (the working folder takes nothing new): an
    /// alert says so, and its Try Again puts them back once there is room,
    /// with the Undo list as it was (ruling 384, 3a).
    func testMaterialsAnUndoCannotPutBackAreSaid() async throws {
        let course: Course = try makeCourse(recording: "ICS3U Materials")
        try fillTheMaterials()
        let asTheyWere: [String: Data] = files(in: materialsURL)
        try writeTheLaunchers()
        try await CourseArchiver.archiveAndRemoveCourse(course, coursesDirectoryURL: coursesURL)
        let step: UndoStep = try XCTUnwrap(try list.read().stepsOnTheList.first?.step)
        try FileManager.default.removeItem(at: materialsURL)
        let folder: URL = workingFolder
        try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: folder.path)
        defer {
            try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: folder.path)
        }
        let undone: UndoOutcome = await moveInTheApp(.backward)
        XCTAssertTrue(isDone(undone))
        XCTAssertFalse(FileManager.default.fileExists(atPath: materialsURL.path))
        let result: MaterialsAfterUndo.Result = await MaterialsAfterUndo.putBack(
            byAMoveOf: step, .backward, resolveRoot: { _ in folder }
        )
        XCTAssertEqual(result.notPutBack, ["ICS3U"])
        XCTAssertTrue(result.told.isEmpty)
        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: folder.path)

        let workspace: WorkspaceModel = UndoReferenceShelfStepTests.loadedWorkspace(at: workingFolder)
        WorkspaceModel.sayMaterialsNotPutBack(
            ofCourses: result.notPutBack, folderPath: folder.path, in: [workspace], putBackAgain: {
                Task { @MainActor in
                    await UndoLeaseTaking.putTheMaterialsBackAgain(
                        ofCourses: result.notPutBack, byAMoveOf: step, .backward, root: folder,
                        resolveRoot: { _ in folder }
                    )
                }
            }
        )
        try expectNotPutBack(workspace.commandStoppedByTheFolder, key: "one", courses: "ICS3U")
        XCTAssertNil(workspace.backupProblem)
        workspace.tryTheStoppedCommandAgain()
        try await wait("the materials are back", until: { return files(in: materialsURL) == asTheyWere })
        XCTAssertNil(workspace.commandStoppedByTheFolder)
        XCTAssertEqual(try list.read().stepsOnTheList.count, 1, "no step of its own")
    }

    /// The whole way: the window's own alert after the Undo, said again while
    /// there is still no room, and the materials once there is.
    func testTheWindowSaysItAfterTheUndoAndAgain() async throws {
        let course: Course = try makeCourse(recording: "ICS3U Materials")
        try fillTheMaterials()
        try writeTheLaunchers()
        try await CourseArchiver.archiveAndRemoveCourse(course, coursesDirectoryURL: coursesURL)
        try FileManager.default.removeItem(at: materialsURL)
        let workspace: WorkspaceModel = try XCTUnwrap(WorkspaceModel.windowModels.first, "no window")
        workspace.chooseWorkspace(at: workingFolder)
        defer { workspace.leaveTheCommandTheFolderStopped() }
        let folder: URL = workingFolder
        try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: folder.path)
        defer {
            try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: folder.path)
        }
        let undone: UndoOutcome = await moveInTheApp(.backward)
        XCTAssertTrue(isDone(undone))
        try expectNotPutBack(workspace.commandStoppedByTheFolder, key: "one", courses: "ICS3U")
        workspace.tryTheStoppedCommandAgain()
        XCTAssertNil(workspace.commandStoppedByTheFolder)
        try await wait("it is said again", until: { return workspace.commandStoppedByTheFolder != nil })
        try expectNotPutBack(workspace.commandStoppedByTheFolder, key: "one", courses: "ICS3U")
        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: folder.path)
        workspace.tryTheStoppedCommandAgain()
        try await wait("the materials are back", until: { return files(in: materialsURL).count == 3 })
    }

    func testSeveralCoursesAreSaidOnce() throws {
        try expectNotPutBack(
            StoppedChange.materialsNotPutBack(ofCourses: ["ICS3U", "ADA1O"]), key: "several", courses: "ICS3U and ADA1O"
        )
    }

    /// A copy that does not unpack whole is said as well.
    func testMaterialsThatDoNotUnpackAreSaid() async throws {
        let course: Course = try makeCourse(recording: "ICS3U Materials")
        try write("Qz7#kV", to: materialsURL.appendingPathComponent("notes.txt"))
        try await CourseArchiver.archiveAndRemoveCourse(course, coursesDirectoryURL: coursesURL)
        let step: UndoStep = try XCTUnwrap(try list.read().stepsOnTheList.first?.step)
        try FileManager.default.removeItem(at: materialsURL)
        XCTAssertTrue(isDone(undo()))
        let held: URL = workingFolder
            .appendingPathComponent(UndoHeldByZip.heldPlace).appendingPathComponent(try XCTUnwrap(heldZips().first))
        var bytes: Data = try Data(contentsOf: held)
        let place: Range<Data.Index> = try XCTUnwrap(bytes.range(of: Data("Qz7#kV".utf8)), "a short file is stored as it is")
        bytes.replaceSubrange(place, with: Data("XXXXXX".utf8))
        try bytes.write(to: held)
        let folder: URL = workingFolder
        let result: MaterialsAfterUndo.Result = await MaterialsAfterUndo.putBack(
            byAMoveOf: step, .backward, resolveRoot: { _ in folder }
        )
        XCTAssertEqual(result.notPutBack, ["ICS3U"])
        XCTAssertFalse(FileManager.default.fileExists(atPath: materialsURL.path))
    }

    /// The other way its words give: another change first, and the copy is in
    /// Archived.
    func testMaterialsNotPutBackAreInArchivedAfterAnotherChange() async throws {
        let course: Course = try makeCourse(recording: "ICS3U Materials")
        try fillTheMaterials()
        try await CourseArchiver.archiveAndRemoveCourse(course, coursesDirectoryURL: coursesURL)
        try FileManager.default.removeItem(at: materialsURL)
        let folder: URL = workingFolder
        try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: folder.path)
        let undone: UndoOutcome = await moveInTheApp(.backward)
        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: folder.path)
        XCTAssertTrue(isDone(undone))
        XCTAssertEqual(archivedItems().count, 0)
        try await makeAnotherChange()
        XCTAssertEqual(archivedItems().count, 1)
        XCTAssertEqual(heldZips(), [])
    }

    /// The place is lost: a new folder, which the course records.
    func testUndoOfARemovalWhosePlaceIsLostGetsANewFolder() async throws {
        let course: Course = try makeCourseWhoseMaterialsPlaceIsLost()
        try await CourseArchiver.archiveAndRemoveCourse(course, coursesDirectoryURL: coursesURL)
        let step: UndoStep = try XCTUnwrap(try list.read().stepsOnTheList.first?.step)
        try losePlace()
        try write("another course's", to: materialsURL.appendingPathComponent("theirs.txt"))
        XCTAssertTrue(isDone(undo()))
        let folder: URL = workingFolder
        let result: MaterialsAfterUndo.Result = await MaterialsAfterUndo.putBack(
            byAMoveOf: step, .backward, resolveRoot: { _ in folder }
        )
        let told: [(course: String, news: MaterialsNews)] = result.told
        XCTAssertEqual(told.first?.course, "ICS3U")
        XCTAssertEqual(told.first?.news.sentence, try words("putInstead", folder: "ICS3U Materials 2"))
        try expectTheNewFolder()
        for launcher in ["preview.sh", "deploy.sh"] {
            try write("#!/bin/bash\n", to: workingFolder.appendingPathComponent(launcher))
        }
        let workspace: WorkspaceModel = UndoReferenceShelfStepTests.loadedWorkspace(at: workingFolder)
        WorkspaceModel.sayOfMaterials(told, folderPath: workingFolder.path, in: [workspace])
        XCTAssertEqual(workspace.backupProblemTitle, "ICS3U is restored.")
        XCTAssertEqual(workspace.backupProblem, try words("putInstead", folder: "ICS3U Materials 2"))
        XCTAssertEqual(workspace.setAsideFoldersShown.first?.lastPathComponent, "ICS3U Materials 2")
        XCTAssertEqual(RestoreWholeCourseWording.restoredTitle(courses: ["ICS3U", "ADA1O"]), "ICS3U and ADA1O are restored.")
    }

    /// Redo of a restore whose folder, outside, was deleted after its Undo.
    func testRedoOfARestoreBringsTheMaterialsBack() async throws {
        let folder: URL = outside.appendingPathComponent("Handouts")
        let course: Course = try makeCourse(recording: folder.path)
        try write("quiz", to: folder.appendingPathComponent("quiz.tex"))
        try await CourseArchiver.archiveAndRemoveCourse(course, coursesDirectoryURL: coursesURL)
        try await CourseRestorer.restore(try XCTUnwrap(archivedItems().first), coursesDirectoryURL: coursesURL, courses: [])
        XCTAssertTrue(isDone(undo()))
        try FileManager.default.removeItem(at: folder)
        let redone: UndoOutcome = await moveInTheApp(.forward)
        XCTAssertTrue(isDone(redone))
        XCTAssertEqual(files(in: folder), ["quiz.tex": Data("quiz".utf8)])
    }

    /// Restored with the folder there, emptied: it is kept, the archive stays
    /// in Archived, and the teacher is told; renamed, a second restore brings
    /// them. Both doors: the course gone, and the course there.
    func testAnArchiveThatHoldsMoreThanTheFolderKeptStays() async throws {
        let course: Course = try makeCourse(recording: "ICS3U Materials")
        try fillTheMaterials()
        try await CourseArchiver.archiveAndRemoveCourse(course, coursesDirectoryURL: coursesURL)
        try FileManager.default.removeItem(at: materialsURL.appendingPathComponent("Unit 1"))
        let archive: ArchivedItem = try XCTUnwrap(archivedItems().first)
        var told: MaterialsNews? = nil
        try await CourseRestorer.restore(
            archive, coursesDirectoryURL: coursesURL, courses: [], tellingOfMaterials: { (news: MaterialsNews) in told = news }
        )
        XCTAssertEqual(told?.sentence, try words("archiveKept", folder: "ICS3U Materials"))
        let kept: URL? = await ArchivedMaterials().folderKept(
            byRestoring: archive, over: courseURL
        )
        XCTAssertEqual(kept?.path, materialsURL.path, "the archive's page names it")
        XCTAssertEqual(files(in: materialsURL).count, 1)
        XCTAssertEqual(archivedItems().count, 1)
        XCTAssertTrue(isDone(undo()))
        XCTAssertFalse(FileManager.default.fileExists(atPath: courseURL.path))
        XCTAssertTrue(isDone(redo()))

        let began: Date = Date()
        let first: URL = try await CourseArchiver.archiveCourse(course, coursesDirectoryURL: coursesURL)
        let over: RestoreSwap.Restored = try CourseRestorer.restoreOverTheCourseThere(
            archive, coursesDirectoryURL: coursesURL, archivedFirst: first, archiveBegan: began
        )
        XCTAssertEqual(over.materialsNews?.sentence, try words("archiveKept", folder: "ICS3U Materials"))
        XCTAssertEqual(try list.read().stepsOnTheList.last?.step.action?.key, CourseRestorer.restoreArchivedAction)
        XCTAssertTrue(FileManager.default.fileExists(atPath: archive.fileURL.path))
        try await makeAnotherChange()
        XCTAssertTrue(FileManager.default.fileExists(atPath: archive.fileURL.path))
        XCTAssertEqual(heldZips(), [])

        try FileManager.default.moveItem(at: materialsURL, to: workingFolder.appendingPathComponent("Older"))
        let keptNow: URL? = await ArchivedMaterials().folderKept(
            byRestoring: archive, over: courseURL
        )
        XCTAssertNil(keptNow, "renamed, the page says nothing of it")
        let again: URL = try await CourseArchiver.archiveCourse(course, coursesDirectoryURL: coursesURL)
        let back: RestoreSwap.Restored = try CourseRestorer.restoreOverTheCourseThere(
            archive, coursesDirectoryURL: coursesURL, archivedFirst: again, archiveBegan: Date()
        )
        XCTAssertNil(back.materialsNews)
        XCTAssertEqual(files(in: materialsURL).count, 3)
        XCTAssertFalse(FileManager.default.fileExists(atPath: archive.fileURL.path))
    }

    /// A restore's archive is let go with its step, and goes back to Archived
    /// when a file it holds is no longer in the folder.
    func testAnArchiveLetGoByARestoreGoesBackWhenItAloneHoldsAFile() async throws {
        for isDeleted in [false, true] {
            workingFolderIsNew(0)
            let course: Course = try makeCourse(recording: "ICS3U Materials")
            try fillTheMaterials()
            try await CourseArchiver.archiveAndRemoveCourse(course, coursesDirectoryURL: coursesURL)
            try await CourseRestorer.restore(try XCTUnwrap(archivedItems().first), coursesDirectoryURL: coursesURL, courses: [])
            XCTAssertEqual(heldZips().count, 1)
            try write("the teacher's own later work", to: materialsURL.appendingPathComponent("notes.txt"))
            if isDeleted {
                try FileManager.default.removeItem(at: materialsURL.appendingPathComponent("Unit 1/quiz.tex"))
            }
            let steps: [UndoStepRecord] = try list.read().stepsOnTheList
            UndoHeldByZip.releaseZipsInTheHeldPlace(of: try XCTUnwrap(steps.last?.step), root: workingFolder)
            XCTAssertEqual(heldZips(), [], "deleted: \(isDeleted)")
            XCTAssertEqual(archivedItems().count, isDeleted ? 1 : 0, "deleted: \(isDeleted)")
            try FileManager.default.removeItem(at: root.appendingPathComponent("list"))
        }
    }

    /// With the course removed again, the folder is read from the archive's
    /// own record.
    func testAnArchiveIsReadForTheFolderOfACourseThatIsGone() async throws {
        let folder: URL = outside.appendingPathComponent("Handouts")
        let course: Course = try makeCourse(recording: folder.path)
        try write("quiz", to: folder.appendingPathComponent("quiz.tex"))
        let archive: URL = try await CourseArchiver.archiveCourse(course, coursesDirectoryURL: coursesURL)
        try FileManager.default.removeItem(at: courseURL)
        XCTAssertFalse(MaterialsInAZip.areOnly(in: archive, ofCourseAt: courseURL, inZip: "ICS3U", orDiffer: true))
        try FileManager.default.removeItem(at: folder)
        XCTAssertTrue(MaterialsInAZip.areOnly(in: archive, ofCourseAt: courseURL, inZip: "ICS3U", orDiffer: true))
    }

    /// Stopped while a copy was being made on another disk: the staging
    /// folder names it, and whoever clears that clears the copy.
    func testACopyLeftHalfMadeIsCleared() throws {
        let staging: URL = root.appendingPathComponent("staging")
        let payload: URL = staging.appendingPathComponent("unpacked/ICS3U")
        try write("quiz", to: staging.appendingPathComponent("unpacked/_Materials/quiz.tex"))
        try write("{\"folder\": \"Shared\"}", to: MaterialsFolder.fileURL(courseDirectory: payload))
        let materials: MaterialsComingBack = try XCTUnwrap(
            try MaterialsComingBack.plan(besideTheCourseUnpackedAt: payload, goingTo: courseURL)
        )
        try materials.put(byCopying: true)
        XCTAssertEqual(files(in: workingFolder.appendingPathComponent("Shared")), ["quiz.tex": Data("quiz".utf8)])
        let copy: URL = URL(fileURLWithPath: try String(contentsOf: MaterialsComingBack.copyNote(inStaging: staging), encoding: .utf8))
        XCTAssertEqual(copy.deletingLastPathComponent().path, workingFolder.path)
        // As it stands when Plantoir is stopped before the last move.
        try write("half", to: copy.appendingPathComponent("quiz.tex"))
        RestoreSwap.removeStaging(staging)
        XCTAssertFalse(FileManager.default.fileExists(atPath: copy.path))
        XCTAssertEqual(files(in: workingFolder.appendingPathComponent("Shared")).count, 1)
    }

    /// Stopped after the materials are back and before the course's files
    /// move: the next launch takes them away with the rest.
    func testStoppedBetweenTheMaterialsAndTheSwap() async throws {
        let course: Course = try makeCourse(recording: "ICS3U Materials")
        try fillTheMaterials()
        let backup: URL = try await backUp(for: .teacherPressedBackUp)
        try FileManager.default.removeItem(at: materialsURL)
        try write("changed", to: courseURL.appendingPathComponent("section1/index.md"))
        let real: RestoreSwap.Hooks = RestoreSwap.Hooks.real
        let killed: URL = root.appendingPathComponent("killed")
        let living: URL = workingFolder
        let livingList: URL = root.appendingPathComponent("list")
        var wasCopied: Bool = false
        let copying: RestoreSwap.Hooks = RestoreSwap.Hooks(
            step: real.step,
            move: { (from: URL, to: URL) throws in
                if !wasCopied {
                    wasCopied = true
                    try FileManager.default.createDirectory(at: killed, withIntermediateDirectories: true)
                    try FileManager.default.copyItem(at: living, to: killed.appendingPathComponent("Teaching"))
                    try FileManager.default.copyItem(at: livingList, to: killed.appendingPathComponent("list"))
                }
                try real.move(from, to)
            },
            moveBack: real.moveBack, flushes: false
        )
        try await restoreInPlace(backup, course, hooks: copying)
        let killedFolder: URL = killed.appendingPathComponent("Teaching")
        let killedMaterials: URL = killedFolder.appendingPathComponent("ICS3U Materials")
        XCTAssertEqual(files(in: killedMaterials).count, 3, "they were back before the first move")
        let killedCourses: URL = killedFolder.appendingPathComponent("courses")
        try UndoRestoreFromBackupStepTests.makeEveryRestoreRecordsOwnerGone(coursesDirectoryURL: killedCourses)
        _ = WholeCourseRestore.settleUnfinishedRestoresTelling(in: killedCourses)
        let next: UndoJournal = UndoJournal(folderURL: killed.appendingPathComponent("list"), processIsAlive: { _ in false })
        try next.withLock { writer in
            _ = UndoRecovery.run(writer, resolveRoot: { _ in killedFolder })
        }
        let page: URL = killedCourses.appendingPathComponent("ICS3U/section1/index.md")
        XCTAssertEqual(try String(contentsOf: page, encoding: .utf8), "changed", "the course as it was")
        XCTAssertFalse(FileManager.default.fileExists(atPath: killedMaterials.path), "and no materials left behind")
        XCTAssertEqual(try next.read().stepsOnTheList.count, 0)
    }

    /// One section put back: the materials are not its business.
    func testRestoringOneSectionLeavesTheMaterialsAlone() async throws {
        _ = try makeCourse(recording: "ICS3U Materials")
        try fillTheMaterials()
        let backup: BackupItem = try item(try await backUp(for: .teacherPressedBackUp))
        try write("changed", to: courseURL.appendingPathComponent("section1/index.md"))
        try FileManager.default.removeItem(at: materialsURL)
        try CourseRestorer.restoreSection(1, from: backup, coursesDirectoryURL: coursesURL)
        XCTAssertEqual(files(in: courseURL.appendingPathComponent("section1"))["index.md"], Data("class".utf8))
        XCTAssertFalse(FileManager.default.fileExists(atPath: materialsURL.path))
    }

    // MARK: - Outside the working folder

    /// It is in the archive, and goes back where it was. An Undo step cannot
    /// name a place out there, so Undo leaves it.
    func testAFolderOutsideGoesBackWhereItWas() async throws {
        let folder: URL = outside.appendingPathComponent("Unit 1/Handouts")
        let course: Course = try makeCourse(recording: folder.path)
        try write("quiz", to: folder.appendingPathComponent("quiz.tex"))
        try await CourseArchiver.archiveAndRemoveCourse(course, coursesDirectoryURL: coursesURL)
        try FileManager.default.removeItem(at: outside.appendingPathComponent("Unit 1"))
        try await CourseRestorer.restore(
            try XCTUnwrap(archivedItems().first), coursesDirectoryURL: coursesURL, courses: [],
            tellingOfMaterials: { (news: MaterialsNews) in XCTFail("\(news)") }
        )
        XCTAssertEqual(files(in: folder), ["quiz.tex": Data("quiz".utf8)])
        XCTAssertTrue(isDone(undo()))
        XCTAssertFalse(FileManager.default.fileExists(atPath: courseURL.path))
        XCTAssertEqual(files(in: folder), ["quiz.tex": Data("quiz".utf8)])
    }

    // MARK: - A place that cannot be made again

    /// From Archived: a new folder in the working folder, beside one that has
    /// its name, recorded by the course; Undo and Redo move all of it.
    func testAPlaceThatCannotBeMadeGetsANewFolder() async throws {
        let course: Course = try makeCourseWhoseMaterialsPlaceIsLost()
        try await CourseArchiver.archiveAndRemoveCourse(course, coursesDirectoryURL: coursesURL)
        try losePlace()
        try write("another course's", to: materialsURL.appendingPathComponent("theirs.txt"))
        var told: String? = nil
        try await CourseRestorer.restore(
            try XCTUnwrap(archivedItems().first), coursesDirectoryURL: coursesURL, courses: [],
            tellingOfMaterials: { (news: MaterialsNews) in told = news.folder.lastPathComponent }
        )
        XCTAssertEqual(told, "ICS3U Materials 2")
        try expectTheNewFolder()
        XCTAssertTrue(isDone(undo()))
        XCTAssertFalse(FileManager.default.fileExists(atPath: newFolder.path))
        XCTAssertFalse(FileManager.default.fileExists(atPath: courseURL.path))
        XCTAssertEqual(archivedItems().count, 1)
        expectTheStepHoldsTheCourseAsItLanded()
        XCTAssertTrue(isDone(redo()))
        try expectTheNewFolder()
    }

    /// From Backups, over the course there and with none there.
    func testABackupWhosePlaceCannotBeMadeGetsANewFolder() async throws {
        for courseIsThere in [true, false] {
            workingFolderIsNew(0)
            let course: Course = try makeCourseWhoseMaterialsPlaceIsLost()
            let backup: URL = try await backUp(for: .teacherPressedBackUp)
            try losePlace()
            try write("another course's", to: materialsURL.appendingPathComponent("theirs.txt"))
            let restored: RestoreSwap.Restored
            if courseIsThere {
                restored = try await restoreInPlace(backup, course)
            } else {
                try FileManager.default.removeItem(at: courseURL)
                restored = try CourseRestorer.restoreBackup(try item(backup), coursesDirectoryURL: coursesURL)
            }
            XCTAssertEqual(restored.materialsNews?.folder.lastPathComponent, "ICS3U Materials 2")
            XCTAssertEqual(
                WholeCourseRestore.sentenceForWhatWasKept(restored, courseCode: "ICS3U"),
                try words("putInstead", folder: "ICS3U Materials 2")
            )
            try expectTheNewFolder()
            XCTAssertTrue(isDone(undo()), "there: \(courseIsThere)")
            XCTAssertFalse(FileManager.default.fileExists(atPath: newFolder.path))
            XCTAssertEqual(FileManager.default.fileExists(atPath: courseURL.path), courseIsThere)
            expectTheStepHoldsTheCourseAsItLanded()
            XCTAssertTrue(isDone(redo()), "there: \(courseIsThere)")
            try expectTheNewFolder()
        }
    }

    /// The window says it once, in the alert every restore has, with the
    /// folder for Show in Finder.
    func testTheWindowSaysWhereTheMaterialsWent() async throws {
        let course: Course = try makeCourseWhoseMaterialsPlaceIsLost()
        try await CourseArchiver.archiveAndRemoveCourse(course, coursesDirectoryURL: coursesURL)
        try losePlace()
        for launcher in ["preview.sh", "deploy.sh"] {
            try write("#!/bin/bash\n", to: workingFolder.appendingPathComponent(launcher))
        }
        let workspace: WorkspaceModel = UndoReferenceShelfStepTests.loadedWorkspace(at: workingFolder)
        await workspace.restore(try XCTUnwrap(workspace.archivedItems.first))?.value
        XCTAssertNil(workspace.restoreProblem)
        XCTAssertEqual(workspace.backupProblemTitle, "ICS3U is restored.")
        XCTAssertEqual(workspace.backupProblem, try words("putInstead", folder: "ICS3U Materials"))
        XCTAssertEqual(workspace.setAsideFoldersShown.first?.lastPathComponent, "ICS3U Materials")
        XCTAssertEqual(files(in: materialsURL), ["quiz.tex": Data("quiz".utf8)])
    }

    /// Two courses of one restore that share a folder: it comes back once.
    /// One whose folder holds the other's gets a new one.
    func testCoursesThatShareAFolderBringItBackOnce() throws {
        let payload: URL = root.appendingPathComponent("unpacked/ICS3U")
        try write("quiz", to: root.appendingPathComponent("unpacked/_Materials/quiz.tex"))
        try write("{\"folder\": \"Shared\"}", to: MaterialsFolder.fileURL(courseDirectory: payload))
        let shared: URL = workingFolder.appendingPathComponent("Shared")
        let alone: MaterialsComingBack? = try MaterialsComingBack.plan(besideTheCourseUnpackedAt: payload, goingTo: courseURL)
        XCTAssertEqual(alone?.placeURL.path, shared.path)
        for taken in [shared, workingFolder] {
            XCTAssertNil(try MaterialsComingBack.plan(besideTheCourseUnpackedAt: payload, goingTo: courseURL, taken: [taken]))
        }
        let apart: MaterialsComingBack? = try MaterialsComingBack.plan(
            besideTheCourseUnpackedAt: payload, goingTo: courseURL, taken: [shared.appendingPathComponent("Unit 1"), materialsURL]
        )
        XCTAssertEqual(apart?.news?.folder.lastPathComponent, "ICS3U Materials 2")
        // One whose archive holds another version of a shared file is told.
        try write("{\"folder\": \"Shared\"}", to: MaterialsFolder.fileURL(courseDirectory: payload))
        let other: URL = root.appendingPathComponent("unpacked 2/ICS4U")
        try write("older", to: root.appendingPathComponent("unpacked 2/_Materials/quiz.tex"))
        try write("{\"folder\": \"Shared\"}", to: MaterialsFolder.fileURL(courseDirectory: other))
        let first: MaterialsComingBack = try XCTUnwrap(alone)
        XCTAssertNil(MaterialsComingBack.folderKept(besideTheCourseUnpackedAt: payload, goingTo: courseURL, comingBack: [first]))
        XCTAssertEqual(
            MaterialsComingBack.folderKept(besideTheCourseUnpackedAt: other, goingTo: courseURL, comingBack: [first])?.path,
            shared.path
        )
    }

    /// A file where a folder inside the working folder should go: nothing is
    /// put over it or in it.
    func testAFileInThePlaceInsideTheWorkingFolder() async throws {
        for place in ["Shared", "Shared/Handouts"] {
            workingFolderIsNew(0)
            let course: Course = try makeCourse(recording: place)
            try write("quiz", to: workingFolder.appendingPathComponent(place + "/quiz.tex"))
            try await CourseArchiver.archiveAndRemoveCourse(course, coursesDirectoryURL: coursesURL)
            let shared: URL = workingFolder.appendingPathComponent("Shared")
            try FileManager.default.removeItem(at: shared)
            try write("a file", to: shared)
            var told: URL? = nil
            try await CourseRestorer.restore(
                try XCTUnwrap(archivedItems().first), coursesDirectoryURL: coursesURL, courses: [],
                tellingOfMaterials: { (news: MaterialsNews) in told = news.folder }
            )
            XCTAssertEqual(told?.lastPathComponent, "ICS3U Materials", place)
            XCTAssertEqual(files(in: materialsURL), ["quiz.tex": Data("quiz".utf8)])
            XCTAssertEqual(try String(contentsOf: shared, encoding: .utf8), "a file")
            try FileManager.default.removeItem(at: root.appendingPathComponent("list"))
        }
    }

    /// Redo unpacks the course from a zip whose own record names the new
    /// folder, which neither the archive nor the backup does.
    private func expectTheStepHoldsTheCourseAsItLanded() {
        let held: [String] = heldZips()
        XCTAssertEqual(held.count, 1, "a zip of its own, with the archive out of the held place")
        for name in held {
            let unpacked: URL = root.appendingPathComponent("held-\(UUID().uuidString)")
            let zip: URL = workingFolder.appendingPathComponent(UndoHeldByZip.heldPlace).appendingPathComponent(name)
            XCTAssertTrue(UndoHeldByZip.unzip(zipPath: zip.path, into: unpacked))
            let copy: URL = unpacked.appendingPathComponent("ICS3U")
            XCTAssertEqual(
                MaterialsFolder.location(courseDirectory: courseURL, recordedIn: copy).path, newFolder.path, "REDO-RECORD"
            )
        }
    }

    private var newFolder: URL {
        return workingFolder.appendingPathComponent("ICS3U Materials 2")
    }

    private func makeCourseWhoseMaterialsPlaceIsLost() throws -> Course {
        let folder: URL = outside.appendingPathComponent("Handouts")
        try write("quiz", to: folder.appendingPathComponent("quiz.tex"))
        return try makeCourse(recording: folder.path)
    }

    /// A file where the folder's own folder was: it cannot be made again.
    private func losePlace() throws {
        try FileManager.default.removeItem(at: outside)
        try Data("not a folder".utf8).write(to: outside)
    }

    private func expectTheNewFolder() throws {
        XCTAssertEqual(files(in: newFolder), ["quiz.tex": Data("quiz".utf8)])
        XCTAssertEqual(files(in: materialsURL), ["theirs.txt": Data("another course's".utf8)], "nothing is replaced")
        let location: MaterialsFolder.Location = MaterialsFolder.location(courseDirectory: courseURL)
        XCTAssertEqual(location, MaterialsFolder.Location(path: newFolder.path, isRecorded: true))
    }

    // MARK: - Who else reads the zip

    /// The readers that take the one folder a zip holds pass over the
    /// materials.
    func testTheCourseIsStillTheOneFolderInTheZip() async throws {
        let course: Course = try makeCourse(recording: "ICS3U Materials")
        try fillTheMaterials()
        let archive: URL = try await CourseArchiver.archiveCourse(course, coursesDirectoryURL: coursesURL)
        let staging: URL = root.appendingPathComponent("staging")
        XCTAssertEqual(
            try RestoreSwap.unpack(archive, named: "ICS4U", into: staging).lastPathComponent, "ICS3U", "filed under another code"
        )
        guard case .opened(let found, let openedInto) = ReferenceZipSource.openNow(archive, into: root) else {
            XCTFail("the archive was not opened for reference")
            return
        }
        XCTAssertEqual(found.lastPathComponent, "ICS3U")
        ReferenceZipSource.remove(openedInto)
    }

    // MARK: - Helpers

    private func contractRule() throws -> [String: Any] {
        let url: URL = repositoryRoot.appendingPathComponent("contracts/course-management.json")
        let contract: Any = try JSONSerialization.jsonObject(with: try Data(contentsOf: url))
        let backups: [String: Any] = try XCTUnwrap((contract as? [String: Any])?["backups"] as? [String: Any])
        return try XCTUnwrap(backups["materials"] as? [String: Any])
    }

    /// The alert is the contract's, with its two buttons.
    private func expectNotPutBack(_ said: StoppedChange?, key: String, courses: String) throws {
        let wording: [String: Any] = try XCTUnwrap(try contractRule()["wording"] as? [String: Any])
        let notPutBack: [String: Any] = try XCTUnwrap(wording["notPutBack"] as? [String: Any])
        var paragraphs: [String] = []
        for paragraph in try XCTUnwrap(notPutBack[key] as? [String]) {
            paragraphs.append(
                paragraph.replacingOccurrences(of: "{CODES}", with: courses).replacingOccurrences(of: "{CODE}", with: courses)
            )
        }
        let alert: StoppedChange = try XCTUnwrap(said, "nothing is said")
        XCTAssertEqual(alert.title, (notPutBack["title"] as? String)?.replacingOccurrences(of: "{CODES}", with: courses))
        XCTAssertEqual(alert.paragraphs, paragraphs)
        XCTAssertEqual(alert.leaveButton, notPutBack["notNowButton"] as? String)
        XCTAssertEqual(alert.tryAgainButton, notPutBack["tryAgainButton"] as? String)
    }

    /// A folder a window opens has these.
    private func writeTheLaunchers() throws {
        for launcher in ["preview.sh", "deploy.sh"] {
            try write("#!/bin/bash\n", to: workingFolder.appendingPathComponent(launcher))
        }
    }

    /// Ends as soon as it is so.
    private func wait(_ what: String, until isSo: () -> Bool) async throws {
        let end: Date = Date(timeIntervalSinceNow: 15)
        while !isSo() {
            if Date() > end {
                XCTFail("never: " + what)
                return
            }
            try await Task.sleep(for: .milliseconds(20))
        }
    }

    private func words(_ key: String, folder: String) throws -> String {
        let wording: [String: Any] = try XCTUnwrap(try contractRule()["wording"] as? [String: Any])
        return try XCTUnwrap(wording[key] as? String).replacingOccurrences(of: "{FOLDER}", with: folder)
    }

    /// Each contract case has folders of its own.
    private func workingFolderIsNew(_ index: Int) {
        try? FileManager.default.removeItem(at: workingFolder)
        try? FileManager.default.removeItem(at: outside)
        for folder in [coursesURL, outside] {
            try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        }
    }

    private func place(_ folder: String) -> URL {
        return folder.hasPrefix("/") ? URL(fileURLWithPath: folder) : workingFolder.appendingPathComponent(folder)
    }

    private func write(_ text: String, to url: URL) throws {
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data(text.utf8).write(to: url)
    }

    private func makeCourse(recording folder: String, code: String = "ICS3U") throws -> Course {
        let courseURL: URL = coursesURL.appendingPathComponent(code, isDirectory: true)
        try write(
            "{\"course_code\": \"\(code)\", \"course_name\": \"Computer Science\", \"section_numbers\": [1], \"num_sections\": 1}",
            to: courseURL.appendingPathComponent("course_config.json")
        )
        try write("class", to: courseURL.appendingPathComponent("section1/index.md"))
        try write("{\"folder\": \"\(folder)\"}", to: MaterialsFolder.fileURL(courseDirectory: courseURL))
        let configuration: CourseConfiguration = try CourseConfiguration(
            contentsOf: courseURL.appendingPathComponent("course_config.json")
        )
        return Course(code: code, directoryURL: courseURL, configuration: configuration)
    }

    private func fillTheMaterials() throws {
        try write("quiz", to: materialsURL.appendingPathComponent("Unit 1/quiz.tex"))
        try write("printed", to: materialsURL.appendingPathComponent("Unit 1/quiz.pdf"))
        try write("notes", to: materialsURL.appendingPathComponent("notes.txt"))
    }

    private func backUp(for occasion: BackupOccasion) async throws -> URL {
        return try await CourseArchiver.backingUp(
            courseDirectoryPath: courseURL.path, code: "ICS3U", coursesDirectoryPath: coursesURL.path, for: occasion
        )
    }

    private func item(_ zipURL: URL) throws -> BackupItem {
        return try XCTUnwrap(BackupItem.from(fileURL: zipURL, courseCode: "ICS3U"))
    }

    /// Restore from Backup over the course, which is archived first.
    @discardableResult
    private func restoreInPlace(
        _ zipURL: URL, _ course: Course, hooks: RestoreSwap.Hooks = RestoreSwap.Hooks.real
    ) async throws -> RestoreSwap.Restored {
        let began: Date = Date()
        let archive: URL = try await CourseArchiver.archiveCourse(course, coursesDirectoryURL: coursesURL)
        return try CourseRestorer.restoreBackup(
            try item(zipURL), coursesDirectoryURL: coursesURL, archiveURL: archive, archiveBegan: began, hooks: hooks
        )
    }

    private func archivedItems() -> [ArchivedItem] {
        return WorkspaceModel.findArchivedItems(in: coursesURL)
    }

    private func holdsMaterials(_ zipURL: URL) -> Bool {
        return SharedMediaTestFiles.zipEntries(zipURL).contains("_Materials/quiz.tex")
    }

    /// Every file in a folder, by its path inside it.
    private func files(in folder: URL) -> [String: Data] {
        var found: [String: Data] = [:]
        for path in (try? FileManager.default.subpathsOfDirectory(atPath: folder.path)) ?? [] {
            if let data = FileManager.default.contents(atPath: folder.appendingPathComponent(path).path) {
                found[path] = data
            }
        }
        return found
    }

    private var list: UndoJournal {
        return UndoJournal(folderURL: root.appendingPathComponent("list"))
    }

    private func heldZips() -> [String] {
        let held: URL = workingFolder.appendingPathComponent(UndoHeldByZip.heldPlace)
        return ((try? FileManager.default.contentsOfDirectory(atPath: held.path)) ?? []).sorted()
    }

    /// Undo and Redo as the app runs them.
    private func moveInTheApp(_ direction: UndoDirection) async -> UndoOutcome {
        let folder: URL = workingFolder
        return await UndoLeaseTaking.move(direction, in: list, resolveRoot: { _ in folder }, places: UndoMemoryPlaces())
    }

    /// A change that clears what could be redone, and so prunes the list.
    private func makeAnotherChange() async throws {
        let configuration: CourseConfiguration = try CourseConfiguration(
            contentsOf: courseURL.appendingPathComponent("course_config.json")
        )
        let course: Course = Course(code: "ICS3U", directoryURL: courseURL, configuration: configuration)
        let step: JournaledStep = JournaledStep(
            course: course, section: 1, maker: UndoStepMaker.sheet("saveCourseSettings"), holds: "course"
        )
        step.write(Data("another change".utf8), to: courseURL.appendingPathComponent("section1/index.md"))
        try await step.makeOffTheMainActor()
    }

    private func undo() -> UndoOutcome {
        let folder: URL = workingFolder
        return UndoJournal(folderURL: root.appendingPathComponent("list"))
            .undoNewest(resolveRoot: { _ in folder }, places: UndoMemoryPlaces())
    }

    private func redo() -> UndoOutcome {
        let folder: URL = workingFolder
        return UndoJournal(folderURL: root.appendingPathComponent("list"))
            .redoNewest(resolveRoot: { _ in folder }, places: UndoMemoryPlaces())
    }

    private func isDone(_ outcome: UndoOutcome) -> Bool {
        switch outcome {
        case .undone, .redone:
            return true
        default:
            print("UNDO-OUTCOME \(outcome)")
            return false
        }
    }
}
