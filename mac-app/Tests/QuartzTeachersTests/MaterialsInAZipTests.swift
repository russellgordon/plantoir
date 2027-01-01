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
            let archive: URL = try await CourseArchiver.archiveCourse(course, coursesDirectoryURL: coursesURL)
            XCTAssertEqual(holdsMaterials(archive), one["archive"] as? Bool, "\(folder): archive")
            let backUpNow: URL = try await backUp(for: .teacherPressedBackUp)
            XCTAssertEqual(
                holdsMaterials(backUpNow), one["backUpNow"] as? Bool, "\(folder): Back Up Now"
            )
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
    }

    /// A copy that cannot be made leaves no zip, and the course where it was.
    func testACopyThatCannotBeMadeRemovesNothing() async throws {
        let course: Course = try makeCourse(recording: "ICS3U Materials")
        try fillTheMaterials()
        let unreadable: URL = materialsURL.appendingPathComponent("Unit 1/quiz.pdf")
        try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: unreadable.path)
        try await expectNothingCopied(course, saying: try words("couldNotBeRead", folder: "ICS3U Materials"))
    }

    /// A folder that cannot be looked into is not taken for one that is gone.
    func testAFolderThatCannotBeLookedIntoRemovesNothing() async throws {
        let course: Course = try makeCourse(recording: outside.appendingPathComponent("Closed/Handouts").path)
        let closed: URL = outside.appendingPathComponent("Closed")
        try write("quiz", to: closed.appendingPathComponent("Handouts/quiz.tex"))
        try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: closed.path)
        defer { try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: closed.path) }
        try await expectNothingCopied(course, saying: try words("couldNotBeRead", folder: "Handouts"))
    }

    func testADriveThatIsNotConnectedRemovesNothing() async throws {
        let course: Course = try makeCourse(recording: "/Volumes/no-drive-\(UUID().uuidString)/Handouts")
        try await expectNothingCopied(course, saying: try words("driveIsNotConnected", folder: "Handouts"))
    }

    /// A folder that is simply gone never keeps a course from being removed.
    func testAFolderThatIsGoneDoesNotKeepTheCourse() async throws {
        let course: Course = try makeCourse(recording: outside.appendingPathComponent("Handouts").path)
        try await CourseArchiver.archiveAndRemoveCourse(course, coursesDirectoryURL: coursesURL)
        XCTAssertFalse(FileManager.default.fileExists(atPath: courseURL.path))
        XCTAssertEqual(archivedItems().count, 1)
    }

    /// Remove Course and Back Up Now each stop, say `sentence` in the alert
    /// they have, and leave the course and no zip.
    private func expectNothingCopied(_ course: Course, saying sentence: String) async throws {
        let removal: ScheduledDeployCleanup.RemovalResult = await ScheduledDeployCleanup.removeCourse(
            course, coursesDirectoryURL: coursesURL, runner: FakeLaunchControl()
        )
        XCTAssertFalse(removal.didRemove)
        XCTAssertEqual(removal.problem, sentence)
        XCTAssertTrue(FileManager.default.fileExists(atPath: courseURL.path))
        do {
            _ = try await backUp(for: .teacherPressedBackUp)
            XCTFail("a backup was made without the materials")
        } catch {
            let alert: (title: String, message: String) = CourseArchiver.alertForAFailedBackUpNow(
                courseCode: "ICS3U", displayCode: "ICS3U", error: error
            )
            XCTAssertEqual(alert.message, sentence)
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
        try CourseRestorer.restore(try XCTUnwrap(archivedItems().first), coursesDirectoryURL: coursesURL, courses: [])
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
                try CourseRestorer.restore(item, coursesDirectoryURL: coursesURL, courses: [])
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
        try CourseRestorer.restore(
            try XCTUnwrap(archivedItems().first), coursesDirectoryURL: coursesURL, courses: [],
            materialsPutInstead: { (name: String) in XCTFail("put in \(name)") }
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
        try CourseRestorer.restore(
            try XCTUnwrap(archivedItems().first), coursesDirectoryURL: coursesURL, courses: [],
            materialsPutInstead: { (name: String) in told = name }
        )
        XCTAssertEqual(told, "ICS3U Materials 2")
        try expectTheNewFolder()
        XCTAssertTrue(isDone(undo()))
        XCTAssertFalse(FileManager.default.fileExists(atPath: newFolder.path))
        XCTAssertFalse(FileManager.default.fileExists(atPath: courseURL.path))
        XCTAssertEqual(archivedItems().count, 1)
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
            XCTAssertEqual(restored.materialsPutInstead, "ICS3U Materials 2")
            XCTAssertEqual(
                WholeCourseRestore.sentenceForWhatWasKept(restored, courseCode: "ICS3U"),
                try words("putInstead", folder: "ICS3U Materials 2")
            )
            try expectTheNewFolder()
            XCTAssertTrue(isDone(undo()), "there: \(courseIsThere)")
            XCTAssertFalse(FileManager.default.fileExists(atPath: newFolder.path))
            XCTAssertEqual(FileManager.default.fileExists(atPath: courseURL.path), courseIsThere)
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
        workspace.restore(try XCTUnwrap(workspace.archivedItems.first))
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
        XCTAssertEqual(apart?.putInsteadAt, "ICS3U Materials 2")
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

    private func words(_ key: String, folder: String) throws -> String {
        let wording: [String: Any] = try XCTUnwrap(try contractRule()["wording"] as? [String: Any])
        let sentence: String? = wording[key] as? String ?? (wording[key] as? [String: Any])?["mac"] as? String
        return try XCTUnwrap(sentence)
            .replacingOccurrences(of: "{FOLDER}", with: folder).replacingOccurrences(of: "{CODE}", with: "ICS3U")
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

    private func makeCourse(recording folder: String) throws -> Course {
        try write(
            "{\"course_code\": \"ICS3U\", \"course_name\": \"Computer Science\", \"section_numbers\": [1], \"num_sections\": 1}",
            to: courseURL.appendingPathComponent("course_config.json")
        )
        try write("class", to: courseURL.appendingPathComponent("section1/index.md"))
        try write("{\"folder\": \"\(folder)\"}", to: MaterialsFolder.fileURL(courseDirectory: courseURL))
        let configuration: CourseConfiguration = try CourseConfiguration(
            contentsOf: courseURL.appendingPathComponent("course_config.json")
        )
        return Course(code: "ICS3U", directoryURL: courseURL, configuration: configuration)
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
