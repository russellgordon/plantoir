import SwiftUI
import XCTest
@testable import QuartzTeachers

/// Whether a removal a test started has ended, watched beside what is held.
@MainActor
@Observable
final class RemovalUnderWay {

    // MARK: - Stored properties

    var hasEnded: Bool = false
}

/// Remove Group (#1002): the group and every course in it go to Archived at
/// once, in ONE step, and one Undo brings all of it back. Real folders, the
/// list in a folder of its own, and every course read again from disk.
@MainActor
final class RemoveGroupTests: XCTestCase {

    // MARK: - Stored properties

    static let firstFolder: String = "ICS3U-2025"

    static let secondFolder: String = "ADA1O REF"

    static let keptFolder: String = "ICS4U-2024"

    static let groupID: String = "g-3f9a1c2e"

    static let groupName: String = "From colleagues"

    var root: URL = FileManager.default.temporaryDirectory

    var listFolder: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore?

    // MARK: - Computed properties

    var coursesURL: URL {
        return root.appendingPathComponent("courses", isDirectory: true)
    }

    var shelfURL: URL {
        return UndoReferenceShelfStepTests.shelfURL(in: root)
    }

    var arrangement: ReferenceShelf.Arrangement {
        return ReferenceShelfStore.read(inCoursesDirectory: coursesURL).arrangement
    }

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        let unique: String = UUID().uuidString
        root = FileManager.default.temporaryDirectory.appendingPathComponent("remove-group-\(unique)", isDirectory: true)
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("remove-group-list-\(unique)", isDirectory: true)
        for folder in [RemoveGroupTests.firstFolder, RemoveGroupTests.secondFolder, RemoveGroupTests.keptFolder] {
            try ReferenceReplacerTests.writeCourse(at: self.folder(of: folder), reference: true, says: folder)
            ReferenceLock.lock(courseDirectory: self.folder(of: folder))
        }
        for launcher in ["preview.sh", "deploy.sh"] {
            try Data("#!/bin/bash\n".utf8).write(to: root.appendingPathComponent(launcher))
        }
        var filed: ReferenceShelf.Arrangement = ReferenceShelf.Arrangement()
        filed.groups = [
            ReferenceShelf.MadeGroup(id: RemoveGroupTests.groupID, name: RemoveGroupTests.groupName),
            ReferenceShelf.MadeGroup(id: "g-keep0001", name: "Kept"),
        ]
        filed.placements = [
            RemoveGroupTests.firstFolder: RemoveGroupTests.groupID,
            RemoveGroupTests.secondFolder: RemoveGroupTests.groupID,
            RemoveGroupTests.keptFolder: "g-keep0001",
        ]
        try FileManager.default.createDirectory(at: shelfURL.deletingLastPathComponent(), withIntermediateDirectories: true)
        try ReferenceShelf.encoded(filed).write(to: shelfURL)
        for name in ["LaunchAgents", "scheduled"] {
            try FileManager.default.createDirectory(at: listFolder.appendingPathComponent(name), withIntermediateDirectories: true)
        }
        ActivityTrail.store = ProblemReportStore(folderURL: listFolder.appendingPathComponent("trail"))
        UndoJournalLocation.folderOverride = listFolder.appendingPathComponent("list")
        BuildOutputLocation.buildsRootOverride = listFolder.appendingPathComponent("builds")
        ScheduledDeploy.launchAgentsDirectoryOverride = listFolder.appendingPathComponent("LaunchAgents")
        ScheduledDeploy.scheduledScriptsDirectoryOverride = listFolder.appendingPathComponent("scheduled")
        CourseActivity.reset()
        WorkLeaseRegistry.reconcile()
    }

    override func tearDown() async throws {
        UndoKillPoints.hook = nil
        CourseActivity.reset()
        WorkLeaseRegistry.reconcile()
        UndoJournalLocation.folderOverride = nil
        BuildOutputLocation.buildsRootOverride = nil
        ScheduledDeploy.launchAgentsDirectoryOverride = nil
        ScheduledDeploy.scheduledScriptsDirectoryOverride = nil
        if let previousTrail {
            ActivityTrail.store = previousTrail
        }
        TemporaryFolders.unlockAndRemove(root)
        try? FileManager.default.removeItem(at: listFolder)
    }

    // MARK: - Functions: helpers

    func folder(of code: String) -> URL {
        return coursesURL.appendingPathComponent(code, isDirectory: true)
    }

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder.appendingPathComponent("list"))
    }

    func resolve() -> @Sendable (UndoWorkingFolder) -> URL? {
        let workingRoot: URL = root
        return { _ in workingRoot }
    }

    /// A window's model that has just read the folder from disk.
    func freshWorkspace() -> WorkspaceModel {
        return UndoReferenceShelfStepTests.loadedWorkspace(at: root)
    }

    func group(in workspace: WorkspaceModel) throws -> ReferenceShelfGroup {
        return try UndoActionStepsTests.shelfGroup(named: RemoveGroupTests.groupName, in: workspace)
    }

    func courseCodes(in workspace: WorkspaceModel) -> [String] {
        var codes: [String] = []
        for course in workspace.courses {
            codes.append(course.code)
        }
        return codes.sorted()
    }

    func archivedCodes(in workspace: WorkspaceModel) -> [String] {
        var codes: [String] = []
        for item in workspace.archivedItems {
            codes.append(item.courseCode)
        }
        return codes.sorted()
    }

    func move(_ direction: UndoDirection) async -> UndoOutcome {
        return await UndoLeaseTaking.move(direction, in: journal(), resolveRoot: resolve(), places: UndoMemoryPlaces())
    }

    /// Every file of every course and the shelf's own, with its bytes.
    func snapshot() throws -> [String: Data] {
        // The shelf's file by what it says: an Undo writes each member back
        // and does not keep the spacing.
        let shelf: Any = try JSONSerialization.jsonObject(with: try Data(contentsOf: shelfURL))
        var files: [String: Data] = [
            "the shelf": try JSONSerialization.data(withJSONObject: shelf, options: [.sortedKeys]),
        ]
        for code in [RemoveGroupTests.firstFolder, RemoveGroupTests.secondFolder, RemoveGroupTests.keptFolder] {
            guard let paths = try? FileManager.default.subpathsOfDirectory(atPath: folder(of: code).path) else {
                continue
            }
            for path in paths {
                let url: URL = folder(of: code).appendingPathComponent(path)
                var isAFolder: ObjCBool = false
                _ = FileManager.default.fileExists(atPath: url.path, isDirectory: &isAFolder)
                if !isAFolder.boolValue && url.lastPathComponent != ".DS_Store" {
                    files[code + "/" + path] = try Data(contentsOf: url)
                }
            }
        }
        return files
    }

    /// Fails naming each file that differs, the shelf's text with it.
    func assertSame(_ now: [String: Data], _ then: [String: Data], _ message: String = "") {
        for name in Set(now.keys).union(then.keys).sorted() where now[name] != then[name] {
            XCTFail(
                "\(message) \(name): \(String(decoding: now[name] ?? Data(), as: UTF8.self)) "
                    + "is not \(String(decoding: then[name] ?? Data(), as: UTF8.self))"
            )
        }
    }

    func removeTheGroup(in workspace: WorkspaceModel) async throws {
        await workspace.removeReferenceGroup(try group(in: workspace), runner: FakeLaunchControl())
    }

    /// Waits until `condition` holds, or five seconds have passed.
    private func wait(until condition: () -> Bool) async throws -> Bool {
        let end: Date = Date(timeIntervalSinceNow: 5)
        while Date() < end {
            if condition() {
                return true
            }
            try await Task.sleep(for: .milliseconds(50))
        }
        return condition()
    }

    /// True once the group's second course (ICS3U-2025) is being zipped;
    /// false when the removal ended without that.
    func secondCourseIsBeingZipped(by removal: RemovalUnderWay) async -> Bool {
        while true {
            if CourseActivity.courseIsBeingCopied(folderPath: root.path, courseCode: RemoveGroupTests.firstFolder) {
                return true
            }
            if removal.hasEnded {
                return false
            }
            await withCheckedContinuation { (continuation: CheckedContinuation<Void, Never>) in
                withObservationTracking {
                    _ = CourseActivity.activeCopies
                    _ = removal.hasEnded
                } onChange: {
                    continuation.resume()
                }
            }
        }
    }

    /// Whether another program finds a lease of Plantoir's on the course.
    func isHeldForOtherPrograms(_ code: String) -> Bool {
        return !WorkLeaseFiles.heldElsewhere(courseCode: code, coursesDirectory: coursesURL, ownPID: 0).isEmpty
    }

    func assertNothingIsHeld(_ message: String, line: UInt = #line) {
        XCTAssertEqual(UndoHoldsInThisCopy.now().held, [], message, line: line)
        for code in [RemoveGroupTests.firstFolder, RemoveGroupTests.secondFolder] {
            XCTAssertFalse(isHeldForOtherPrograms(code), "\(message): \(code)", line: line)
        }
    }

    /// Every page of the course is locked, as a reference course's are.
    func assertIsLocked(_ code: String, line: UInt = #line) {
        let pageURL: URL = folder(of: code).appendingPathComponent("section1/index.md")
        XCTAssertTrue(ReferenceLock.isLocked(pageURL), "\(code) can be written to", line: line)
    }

    /// A deploy of the course's Section 1 set for an hour from now.
    func scheduleADeploy(of code: String) throws -> URL {
        let label: String = ScheduledDeploy.agentLabel(courseCode: code, sectionNumber: 1, workingFolder: root)
        let plist: [String: Any] = [
            "Label": label,
            "WorkingDirectory": root.path,
            "ProgramArguments": [
                "/Applications/Plantoir.app/Contents/MacOS/Plantoir",
                ScheduledDeploy.runFlag,
                ScheduledDeploy.scriptURL(label: label).path,
                ScheduledDeploy.sectionFlag,
                root.path,
                code,
                "1",
            ],
            "EnvironmentVariables": [
                ScheduledDeploy.scheduledForKey: ISO8601DateFormatter().string(from: Date().addingTimeInterval(3600))
            ],
        ]
        let plistURL: URL = ScheduledDeploy.plistURL(label: label)
        try PropertyListSerialization.data(fromPropertyList: plist, format: .xml, options: 0).write(to: plistURL)
        try Data("#!/bin/bash\n".utf8).write(to: ScheduledDeploy.scriptURL(label: label))
        return plistURL
    }

    // MARK: - Functions: tests, the hold

    /// While the second course is zipped the first is held whole, so what
    /// starts work on it or removes it is greyed, here and in other programs.
    func testEveryCourseIsHeldUntilTheRemovalEnds() async throws {
        let workspace: WorkspaceModel = freshWorkspace()
        let removal: RemovalUnderWay = RemovalUnderWay()
        let removing: Task<Void, Error> = Task { @MainActor in
            defer {
                removal.hasEnded = true
            }
            try await removeTheGroup(in: workspace)
        }

        let isBeingZipped: Bool = await secondCourseIsBeingZipped(by: removal)
        XCTAssertTrue(isBeingZipped, "the second course was never zipped")
        XCTAssertFalse(workspace.isBeingCopied(RemoveGroupTests.secondFolder), "the first zip is done")
        XCTAssertTrue(workspace.isBeingUndone(RemoveGroupTests.secondFolder), "Remove Course is offered on the first course")
        XCTAssertTrue(
            workspace.isBeingUndone(RemoveGroupTests.secondFolder, section: 1), "Preview is offered on the first course"
        )
        XCTAssertTrue(isHeldForOtherPrograms(RemoveGroupTests.secondFolder), "another program may start on it")
        XCTAssertFalse(workspace.isBeingUndone(RemoveGroupTests.keptFolder), "a course outside the group is free")

        try await removing.value
        XCTAssertNil(workspace.referenceGroupProblem?.sentence)
        XCTAssertEqual(courseCodes(in: workspace), [RemoveGroupTests.keptFolder])
        assertNothingIsHeld("after the removal")
    }

    /// One course held by an Undo: nothing is taken, removed or said.
    func testOneCourseHeldAlreadyLeavesTheGroupAloneAndSaysNothing() async throws {
        let before: [String: Data] = try snapshot()
        let workspace: WorkspaceModel = freshWorkspace()
        let made: ReferenceShelfGroup = try group(in: workspace)
        let courses: [Course] = workspace.referenceCourses(in: made)
        let undoing: UndoStepLease = UndoStepLease(
            folderPath: FolderIdentity.canonicalPath(root.path), courseCode: RemoveGroupTests.firstFolder, section: nil
        )
        CourseActivity.beginUndoMove(undoing)

        XCTAssertFalse(workspace.mayRemoveReferenceGroup(made))
        try await removeTheGroup(in: workspace)
        // Past the greyed item, the removal's own look.
        let result: ScheduledDeployCleanup.GroupRemovalResult = await ScheduledDeployCleanup.removeGroup(
            withID: RemoveGroupTests.groupID, named: RemoveGroupTests.groupName, courses: courses, coursesDirectoryURL: coursesURL, runner: FakeLaunchControl()
        )

        XCTAssertFalse(result.didRemove, "a course was removed from under an Undo")
        XCTAssertNil(result.problem)
        XCTAssertNil(workspace.referenceGroupProblem)
        XCTAssertEqual(CourseActivity.activeUndoMoves, [undoing], "all or none: no other course stays held")
        assertSame(try snapshot(), before)
        XCTAssertEqual(archivedCodes(in: freshWorkspace()), [])
        CourseActivity.endUndoMove(undoing)
        XCTAssertTrue(workspace.mayRemoveReferenceGroup(made))
    }

    /// Another program building or deploying a course: found after the
    /// taking, so it is said, with the group's name (ruling 57), and every
    /// lease is let go again. An outside assistant's session
    /// holds back no removal (#458).
    func testAnotherProgramsBuildIsSaidWithTheGroupsNameAndAnAssistantHoldsNothingBack() async throws {
        let workspace: WorkspaceModel = freshWorkspace()
        let leases: UndoHoldsTheLeaseTests = UndoHoldsTheLeaseTests()
        try leases.writeLeaseOfAnotherProgram(
            kind: WorkLeaseFiles.buildKind, sections: nil, course: RemoveGroupTests.firstFolder, root: root
        )

        try await removeTheGroup(in: workspace)

        XCTAssertEqual(courseCodes(in: freshWorkspace()).count, 3, "removed from under another program's build")
        XCTAssertEqual(
            workspace.referenceGroupProblem?.sentence,
            "From colleagues could not be removed because another change to From colleagues is still being made.\n\n"
                + "Wait a moment for it to finish, then try again."
        )
        workspace.referenceGroupProblem = nil
        XCTAssertEqual(UndoHoldsInThisCopy.now().held, [])

        let leaseURL: URL = WorkLeaseFiles.activityDirectory(coursesDirectory: coursesURL).appendingPathComponent(
            WorkLeaseFiles.fileName(courseCode: RemoveGroupTests.firstFolder, kind: WorkLeaseFiles.buildKind, pid: getppid())
        )
        try FileManager.default.removeItem(at: leaseURL)
        try leases.writeLeaseOfAnotherProgram(
            kind: WorkLeaseFiles.assistKind, sections: nil, course: RemoveGroupTests.firstFolder, root: root
        )
        try await removeTheGroup(in: workspace)
        XCTAssertEqual(courseCodes(in: freshWorkspace()), [RemoveGroupTests.keptFolder])
    }

    /// The Undo list held by another change: the sentence names the group,
    /// never its first course (ruling 57).
    func testABusyListIsSaidWithTheGroupsName() async throws {
        let before: [String: Data] = try snapshot()
        let workspace: WorkspaceModel = freshWorkspace()
        try FileManager.default.createDirectory(
            at: listFolder.appendingPathComponent("list"), withIntermediateDirectories: true
        )
        let descriptor: Int32 = open(journal().lockFileURL.path, O_RDWR | O_CREAT | O_CLOEXEC, 0o644)
        defer {
            close(descriptor)
        }
        XCTAssertEqual(flock(descriptor, LOCK_EX | LOCK_NB), 0, "the test holds the list's lock")

        try await removeTheGroup(in: workspace)

        XCTAssertEqual(
            workspace.referenceGroupProblem?.sentence,
            "From colleagues could not be removed because another change is still being made.\n\n"
                + "Wait a moment for it to finish, then try again."
        )
        assertSame(try snapshot(), before)
        assertNothingIsHeld("after the refusal")
    }

    // MARK: - Functions: tests, the removal

    /// A deploy set for later goes with its course, the banner names the
    /// course, and Undo sets it again.
    func testADeploySetForLaterIsTurnedOffAndUndoSetsItAgain() async throws {
        let workspace: WorkspaceModel = freshWorkspace()
        WorkspaceModel.registerWindowModel(workspace)
        defer {
            WorkspaceModel.unregisterWindowModel(workspace)
        }
        // Set after the folder is read: reading it turns off a reference
        // course's deploys.
        let plistURL: URL = try scheduleADeploy(of: RemoveGroupTests.secondFolder)
        var displayCode: String = ""
        for course in workspace.courses where course.code == RemoveGroupTests.secondFolder {
            displayCode = course.displayCode
        }

        try await removeTheGroup(in: workspace)

        XCTAssertNil(workspace.referenceGroupProblem?.sentence)
        XCTAssertFalse(FileManager.default.fileExists(atPath: plistURL.path), "the deploy is still set")
        XCTAssertEqual(workspace.turnedOffDeployBanners.count, 1)
        let banner: TurnedOffDeployBanner = try XCTUnwrap(workspace.turnedOffDeployBanners.first)
        XCTAssertNil(banner.sectionNumber)
        XCTAssertEqual(banner.course, displayCode, "the banner names the course")

        let places: UndoAppPlaces = UndoAppPlaces(schedules: UndoScheduledDeploys(runner: FakeLaunchControl()))
        let undone: UndoOutcome = await UndoLeaseTaking.move(.backward, in: journal(), resolveRoot: resolve(), places: places)
        XCTAssertEqual(undone, .undone(seq: 1))
        XCTAssertTrue(FileManager.default.fileExists(atPath: plistURL.path), "Undo must set the deploy again")
        XCTAssertEqual(workspace.turnedOffDeployBanners.count, 0, "Undo takes the group's banner away")
        workspace.reloadCourses(keepingUnsavedEdits: true)

        let redone: UndoOutcome = await UndoLeaseTaking.move(.forward, in: journal(), resolveRoot: resolve(), places: places)
        XCTAssertEqual(redone, .redone(seq: 1))
        XCTAssertEqual(workspace.turnedOffDeployBanners.count, 1)
        XCTAssertEqual(workspace.turnedOffDeployBanners.first?.course, displayCode, "Redo names the course the same way")
    }

    /// An archive is called gone only when Archived was listed: one that
    /// cannot be listed just then drops no entry.
    func testAnArchivedFolderThatCannotBeListedDropsNoEntry() async throws {
        let workspace: WorkspaceModel = freshWorkspace()
        try await removeTheGroup(in: workspace)
        let backupsPath: String = coursesURL.appendingPathComponent("_backups").path
        try FileManager.default.setAttributes([.posixPermissions: 0], ofItemAtPath: backupsPath)

        let problem: String? = workspace.makeReferenceGroup(named: "Department shares")

        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: backupsPath)
        XCTAssertNil(problem)
        XCTAssertEqual(arrangement.archivedGroups.count, 2)
    }

    func testTheGroupAndItsCoursesGoToArchivedInOneStepAndUndoAndRedoMoveAllOfIt() async throws {
        let before: [String: Data] = try snapshot()
        let workspace: WorkspaceModel = freshWorkspace()

        try await removeTheGroup(in: workspace)

        XCTAssertNil(workspace.referenceGroupProblem?.sentence)
        let removed: WorkspaceModel = freshWorkspace()
        XCTAssertEqual(courseCodes(in: removed), [RemoveGroupTests.keptFolder])
        XCTAssertEqual(archivedCodes(in: removed), [RemoveGroupTests.secondFolder, RemoveGroupTests.firstFolder])
        XCTAssertNil(arrangement.group(withID: RemoveGroupTests.groupID))
        XCTAssertEqual(arrangement.placements, [RemoveGroupTests.keptFolder: "g-keep0001"])
        XCTAssertEqual(arrangement.archivedGroups.count, 2)
        for item in removed.archivedItems {
            XCTAssertEqual(
                arrangement.archivedGroups[item.fileURL.lastPathComponent],
                ReferenceShelf.MadeGroup(id: RemoveGroupTests.groupID, name: RemoveGroupTests.groupName)
            )
        }
        let records = try journal().read().records
        XCTAssertEqual(records.count, 1, "one teacher action, one entry on the Undo list")
        XCTAssertEqual(records[1]?.step.action?.key, "removeReferenceGroup")
        let after: [String: Data] = try snapshot()

        let undone: UndoOutcome = await move(.backward)
        XCTAssertEqual(undone, .undone(seq: 1))
        assertSame(try snapshot(), before, "every byte is back, the shelf's file with it")
        let back: WorkspaceModel = freshWorkspace()
        XCTAssertEqual(courseCodes(in: back).count, 3)
        XCTAssertEqual(archivedCodes(in: back), [])
        XCTAssertEqual(try group(in: back).courses.count, 2)

        let redone: UndoOutcome = await move(.forward)
        XCTAssertEqual(redone, .redone(seq: 1))
        assertSame(try snapshot(), after)
        let again: WorkspaceModel = freshWorkspace()
        XCTAssertEqual(courseCodes(in: again), [RemoveGroupTests.keptFolder])
        XCTAssertEqual(archivedCodes(in: again), [RemoveGroupTests.secondFolder, RemoveGroupTests.firstFolder])
    }

    func testAFailureOnTheSecondArchiveLeavesEverythingAsItWas() async throws {
        let workspace: WorkspaceModel = freshWorkspace()
        // ADA1O REF comes first in the list, so ICS3U-2025 is the second.
        XCTAssertEqual(try group(in: workspace).courses.first?.code, RemoveGroupTests.secondFolder)
        let pageURL: URL = folder(of: RemoveGroupTests.firstFolder).appendingPathComponent("section1/index.md")
        let before: [String: Data] = try snapshot()
        ReferenceLock.clearLock(at: folder(of: RemoveGroupTests.firstFolder))
        try FileManager.default.setAttributes([.posixPermissions: 0], ofItemAtPath: pageURL.path)

        try await removeTheGroup(in: workspace)

        ReferenceLock.clearLock(at: folder(of: RemoveGroupTests.firstFolder))
        try FileManager.default.setAttributes([.posixPermissions: 0o644], ofItemAtPath: pageURL.path)
        XCTAssertNotNil(workspace.referenceGroupProblem, "the teacher is told")
        assertSame(try snapshot(), before)
        XCTAssertEqual(archivedCodes(in: freshWorkspace()), [], "no archive is left behind")
        assertNothingIsHeld("after a failure")
        XCTAssertEqual(try journal().read().records.count, 0)
    }

    /// The materials of the second cannot be copied: neither course goes, and
    /// the first one's archive does not stay (#1257).
    func testMaterialsThatCannotBeCopiedLeaveTheWholeGroup() async throws {
        let materials: URL = root.appendingPathComponent(RemoveGroupTests.firstFolder + " Materials")
        try FileManager.default.createDirectory(at: materials, withIntermediateDirectories: true)
        let quiz: URL = materials.appendingPathComponent("quiz.tex")
        try Data("quiz".utf8).write(to: quiz)
        try FileManager.default.setAttributes([.posixPermissions: 0], ofItemAtPath: quiz.path)
        let before: [String: Data] = try snapshot()
        let workspace: WorkspaceModel = freshWorkspace()
        XCTAssertEqual(try group(in: workspace).courses.first?.code, RemoveGroupTests.secondFolder, "the other is the second")

        try await removeTheGroup(in: workspace)

        XCTAssertNil(workspace.referenceGroupProblem)
        let said: StoppedChange = try XCTUnwrap(workspace.commandStoppedByTheFolder)
        XCTAssertEqual(said.title, MaterialsNotCopied.Wording.groupNotRemovedTitle(group: try group(in: workspace).title))
        XCTAssertEqual(
            said.paragraphs, MaterialsNotCopied.couldNotBeRead(file: "quiz.tex", folder: materials.path).paragraphs
        )
        assertSame(try snapshot(), before)
        XCTAssertEqual(archivedCodes(in: freshWorkspace()), [], "no archive is left behind")
        XCTAssertEqual(try journal().read().records.count, 0)
    }

    /// Try Again under that alert removes the group once the file opens.
    func testTryAgainRemovesTheGroupOnceTheFileOpens() async throws {
        let materials: URL = root.appendingPathComponent(RemoveGroupTests.firstFolder + " Materials")
        try FileManager.default.createDirectory(at: materials, withIntermediateDirectories: true)
        let quiz: URL = materials.appendingPathComponent("quiz.tex")
        try Data("quiz".utf8).write(to: quiz)
        try FileManager.default.setAttributes([.posixPermissions: 0], ofItemAtPath: quiz.path)
        let workspace: WorkspaceModel = freshWorkspace()
        try await removeTheGroup(in: workspace)
        XCTAssertNotNil(workspace.commandStoppedByTheFolder)
        try FileManager.default.setAttributes([.posixPermissions: 0o644], ofItemAtPath: quiz.path)
        workspace.tryTheStoppedCommandAgain()
        let end: Date = Date(timeIntervalSinceNow: 20)
        while archivedCodes(in: freshWorkspace()).count < 2 && Date() < end {
            try await Task.sleep(for: .milliseconds(50))
        }
        XCTAssertEqual(archivedCodes(in: freshWorkspace()).count, 2)
        XCTAssertNil(workspace.commandStoppedByTheFolder)
    }

    /// Try Again with the drive still away says the same again, though Remove
    /// Group itself is greyed by then (#1257).
    func testTryAgainSaysItAgainWhileTheDriveIsAway() async throws {
        let workspace: WorkspaceModel = freshWorkspace()
        workspace.materialsLooks = MaterialsLooks()
        let removed: ReferenceShelfGroup = try group(in: workspace)
        let record: URL = MaterialsFolder.fileURL(courseDirectory: folder(of: RemoveGroupTests.firstFolder))
        try FileManager.default.createDirectory(at: record.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data("{\"folder\": \"/Volumes/no-drive-1257/Handouts\"}".utf8).write(to: record)
        let words: [String] = MaterialsNotCopied.driveIsNotConnected(folder: "/Volumes/no-drive-1257/Handouts").paragraphs
        try await removeTheGroup(in: workspace)
        XCTAssertEqual(workspace.commandStoppedByTheFolder?.paragraphs, words)
        let isGreyed: Bool = try await wait(until: { return !workspace.mayRemoveReferenceGroup(removed) })
        XCTAssertTrue(isGreyed, "the look after the stop greys it")

        workspace.tryTheStoppedCommandAgain()

        let isSaidAgain: Bool = try await wait(until: { return workspace.commandStoppedByTheFolder != nil })
        XCTAssertTrue(isSaidAgain, "Try Again did nothing and said nothing")
        XCTAssertEqual(workspace.commandStoppedByTheFolder?.paragraphs, words)
        XCTAssertEqual(archivedCodes(in: freshWorkspace()), [])
    }

    /// One course of the group on a drive that is not connected: Remove Group
    /// waits, and the remove button names that course (#1257, ruling 384).
    func testACourseWhoseMaterialsAreAwayHoldsTheGroup() async throws {
        let workspace: WorkspaceModel = freshWorkspace()
        let held: ReferenceShelfGroup = try group(in: workspace)
        workspace.isShowingReferenceCourses = true
        workspace.selection = SidebarSelection.referenceGroup(held.id)
        XCTAssertTrue(workspace.mayRemoveReferenceGroup(held))
        let second: URL = folder(of: RemoveGroupTests.secondFolder)
        workspace.materialsLooks = MaterialsLooks(holdOnDisk: { (courseURL: URL) in
            return courseURL.lastPathComponent == second.lastPathComponent ? .driveIsNotConnected : nil
        })
        workspace.lookAtTheMaterials()
        let end: Date = Date(timeIntervalSinceNow: 10)
        while workspace.materialsHold(ofGroup: held) == nil && Date() < end {
            try await Task.sleep(for: .milliseconds(20))
        }
        XCTAssertFalse(workspace.mayRemoveReferenceGroup(held))
        var situation: SubjectMenuRules.Situation = SubjectMenuRules.Situation()
        workspace.putTheSelectedGroup(into: &situation)
        XCTAssertTrue(situation.groupHeld)
        let name: String = try XCTUnwrap(workspace.materialsHold(ofGroup: held)?.course)
        XCTAssertEqual(workspace.removeButtonHelp, "\(name)’s materials are on a drive that is not connected")
    }

    /// Removed, the folders deleted, and the removal undone: every course has
    /// its materials again (#1257).
    func testUndoBringsTheMaterialsOfEveryCourseBack() async throws {
        var folders: [URL] = []
        for code in [RemoveGroupTests.firstFolder, RemoveGroupTests.secondFolder] {
            let folder: URL = root.appendingPathComponent(code + " Materials")
            try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            try Data(code.utf8).write(to: folder.appendingPathComponent("quiz.tex"))
            folders.append(folder)
        }
        try await removeTheGroup(in: freshWorkspace())
        for folder in folders {
            try FileManager.default.removeItem(at: folder)
        }
        let undone: UndoOutcome = await move(.backward)
        XCTAssertEqual(undone, .undone(seq: 1))
        for folder in folders {
            XCTAssertTrue(FileManager.default.fileExists(atPath: folder.appendingPathComponent("quiz.tex").path), folder.path)
        }
        assertIsLocked(RemoveGroupTests.firstFolder)
    }

    func testKilledPartWayTheNextLaunchPutsItAllBack() async throws {
        let before: [String: Data] = try snapshot()
        let workspace: WorkspaceModel = freshWorkspace()
        let firstPath: String = folder(of: RemoveGroupTests.firstFolder).path
        let secondPath: String = folder(of: RemoveGroupTests.secondFolder).path
        UndoKillPoints.hook = { point in
            if case .beforeSwap = point {
                let firstIsThere: Bool = FileManager.default.fileExists(atPath: firstPath)
                return firstIsThere != FileManager.default.fileExists(atPath: secondPath)
            }
            return false
        }
        try await removeTheGroup(in: workspace)
        UndoKillPoints.hook = nil
        XCTAssertNotEqual(
            FileManager.default.fileExists(atPath: firstPath), FileManager.default.fileExists(atPath: secondPath),
            "the step was not stopped between the two courses"
        )

        let nextLaunch: UndoJournal = UndoJournal(
            folderURL: listFolder.appendingPathComponent("list"), processIsAlive: { _ in false }
        )
        assertNothingIsHeld("after the step was cut off")
        await UndoRecoveryLeases.recoverHolding(nextLaunch, resolveRoot: resolve(), places: UndoMemoryPlaces())

        assertSame(try snapshot(), before)
        assertIsLocked(RemoveGroupTests.firstFolder)
        assertIsLocked(RemoveGroupTests.secondFolder)
        let back: WorkspaceModel = freshWorkspace()
        XCTAssertEqual(courseCodes(in: back).count, 3)
        XCTAssertEqual(archivedCodes(in: back), [])
    }

    func testRestoringACourseTakesItsEntryOutAndItsUndoPutsItBack() async throws {
        let workspace: WorkspaceModel = freshWorkspace()
        try await removeTheGroup(in: workspace)
        var restoring: ArchivedItem?
        for item in workspace.archivedItems where item.courseCode == RemoveGroupTests.firstFolder {
            restoring = item
        }
        let item: ArchivedItem = try XCTUnwrap(restoring)

        try await CourseRestorer.restore(item, coursesDirectoryURL: coursesURL, courses: workspace.courses)

        XCTAssertNil(arrangement.archivedGroups[item.fileURL.lastPathComponent])
        XCTAssertEqual(arrangement.archivedGroups.count, 1, "the other course's entry stays")
        XCTAssertNil(arrangement.placements[RemoveGroupTests.firstFolder], "it comes back to its school year")
        let undone: UndoOutcome = await move(.backward)
        XCTAssertEqual(undone, .undone(seq: 2))
        XCTAssertEqual(arrangement.archivedGroups.count, 2)
    }

    func testAnEntryWhoseArchiveIsGoneGoesWithTheNextChange() async throws {
        let workspace: WorkspaceModel = freshWorkspace()
        try await removeTheGroup(in: workspace)
        let gone: ArchivedItem = try XCTUnwrap(workspace.archivedItems.first)
        try FileManager.default.removeItem(at: gone.fileURL)

        XCTAssertNil(workspace.makeReferenceGroup(named: "Department shares"))

        XCTAssertEqual(arrangement.archivedGroups.count, 1)
        XCTAssertNil(arrangement.archivedGroups[gone.fileURL.lastPathComponent])
    }

    func testStartTheGroupsAgainAsksNothingAndOneUndoTakesItBack() async throws {
        let unreadable: Data = Data("{\n  \"version\": 1,\n  \"groups\": [".utf8)
        try unreadable.write(to: shelfURL)
        let workspace: WorkspaceModel = freshWorkspace()

        workspace.startReferenceGroupsAgain()

        XCTAssertNil(workspace.referenceGroupProblem)
        XCTAssertFalse(FileManager.default.fileExists(atPath: shelfURL.path))
        XCTAssertEqual(try journal().read().records.count, 1)
        let undone: UndoOutcome = await move(.backward)
        XCTAssertEqual(undone, .undone(seq: 1))
        XCTAssertEqual(try Data(contentsOf: shelfURL), unreadable)
    }

    // MARK: - Functions: tests, greyed beforehand

    func testRemoveGroupIsGreyedWhileACourseOfItIsBusyOrOpenInObsidian() throws {
        let workspace: WorkspaceModel = freshWorkspace()
        let made: ReferenceShelfGroup = try group(in: workspace)
        workspace.vaultsLastSeenOpen = []
        XCTAssertTrue(workspace.mayRemoveReferenceGroup(made))

        let workingFolderPath: String = try XCTUnwrap(workspace.workspaceURL).path
        CourseActivity.beginCopy(folderPath: workingFolderPath, courseCode: RemoveGroupTests.secondFolder)
        XCTAssertFalse(workspace.mayRemoveReferenceGroup(made), "being copied")
        CourseActivity.endCopy(folderPath: workingFolderPath, courseCode: RemoveGroupTests.secondFolder)
        XCTAssertTrue(workspace.mayRemoveReferenceGroup(made))

        // The folders as the window's own courses name them.
        var paths: [String: String] = [:]
        for course in workspace.courses {
            paths[course.code] = course.directoryURL.path
        }
        workspace.vaultsLastSeenOpen = [try XCTUnwrap(paths[RemoveGroupTests.keptFolder])]
        XCTAssertTrue(workspace.mayRemoveReferenceGroup(made), "a course outside the group")
        workspace.vaultsLastSeenOpen = [try XCTUnwrap(paths[RemoveGroupTests.secondFolder])]
        XCTAssertFalse(workspace.mayRemoveReferenceGroup(made), "open in Obsidian")
    }

    func testRedoRemoveGroupIsGreyedWhileACourseOfItIsOpenInObsidian() async throws {
        try await removeTheGroup(in: freshWorkspace())
        let undone: UndoOutcome = await move(.backward)
        XCTAssertEqual(undone, .undone(seq: 1))
        let rootPath: String = root.path
        let menuState: UndoMenuState = UndoMenuState(
            journal: journal(),
            frontWindow: { return UndoMenuFront(workingFolderPath: rootPath, courseCode: nil) },
            resolveRoot: resolve()
        )
        await menuState.refresh()
        let model: EditUndoCommandsModel = EditUndoCommandsModel(
            menuState: menuState,
            focus: { return EditUndoFocus.nothing },
            move: { (_: UndoDirection, _: UndoJudgedStep, _: UndoJournal) async -> UndoOutcome in
                return UndoOutcome.notAvailable
            },
            typing: { (_: UndoDirection) in },
            showCourse: { (_: String?, _: String?, _: WorkspaceModel?) in },
            say: { (_: String) in }
        )
        model.openVaultPaths = { return [] }
        XCTAssertEqual(model.item(.forward).title, "Redo Remove Group")
        XCTAssertTrue(model.item(.forward).isEnabled)

        let openVault: String = folder(of: RemoveGroupTests.secondFolder).path
        model.openVaultPaths = { return [openVault] }
        XCTAssertEqual(model.item(.forward).title, "Redo Remove Group")
        XCTAssertFalse(model.item(.forward).isEnabled)
    }

    // MARK: - Functions: tests, in the window

    /// The group's row right-clicked in the real sidebar, and the menu's own
    /// Remove Group chosen: nothing is asked, and all of it is in Archived.
    func testTheRowsMenuItemRemovesTheGroupAtOnceAndAsksNothing() async throws {
        let workspace: WorkspaceModel = try XCTUnwrap(
            WorkspaceModel.windowModels.first, "No window model registered; the interface is not on screen"
        )
        workspace.chooseWorkspace(at: root)
        removeWhenTestEndsAfterTheWindowLetsGo(root)
        workspace.isShowingReferenceCourses = true
        let window: NSWindow = try XCTUnwrap(workspace.window)

        var chosenFrom: NSMenu?
        let found: Bool = try await wait {
            chosenFrom = RemoveGroupTests.rowMenu(holding: "Remove Group", in: window)
            return chosenFrom != nil
        }
        XCTAssertTrue(found, "no row of the sidebar offers Remove Group")
        let menu: NSMenu = try XCTUnwrap(chosenFrom)
        menu.performActionForItem(at: menu.indexOfItem(withTitle: "Remove Group"))

        let gone: Bool = try await wait {
            return courseCodes(in: workspace) == [RemoveGroupTests.keptFolder]
        }
        XCTAssertTrue(gone, "Remove Group must take its courses at once: \(courseCodes(in: workspace))")
        XCTAssertNil(window.attachedSheet, "a question is on the window")
        XCTAssertEqual(archivedCodes(in: workspace), [RemoveGroupTests.secondFolder, RemoveGroupTests.firstFolder])
        XCTAssertEqual(try journal().read().records.count, 1)
    }

    /// The menu a right-click on a row of the window's sidebar opens, for
    /// the first row whose menu can choose `title`.
    static func rowMenu(holding title: String, in window: NSWindow) -> NSMenu? {
        var waiting: [NSView] = []
        if let contentView = window.contentView {
            waiting.append(contentView)
        }
        while !waiting.isEmpty {
            let view: NSView = waiting.removeFirst()
            if let table = view as? NSTableView {
                for row in 0..<table.numberOfRows {
                    let rowRect: NSRect = table.rect(ofRow: row)
                    let place: NSPoint = table.convert(NSPoint(x: rowRect.midX, y: rowRect.midY), to: nil)
                    guard let click = NSEvent.mouseEvent(
                        with: .rightMouseDown, location: place, modifierFlags: [], timestamp: 0,
                        windowNumber: window.windowNumber, context: nil, eventNumber: 0, clickCount: 1, pressure: 1
                    ), let menu = table.menu(for: click) else {
                        continue
                    }
                    menu.update()
                    let index: Int = menu.indexOfItem(withTitle: title)
                    if index >= 0 && menu.item(at: index)?.isEnabled == true {
                        return menu
                    }
                }
            }
            waiting.append(contentsOf: view.subviews)
        }
        return nil
    }
}
