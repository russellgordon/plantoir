import XCTest
@testable import QuartzTeachers

/// A course or a club that could not be renamed is told the one true cause
/// and its cure under its own name, and Try Again renames with the name
/// already typed (rulings 227.6 and 227.7, #1031;
/// `course-management.json` → `renameCourseThatStopped`).
@MainActor
final class CourseRenameStoppedTests: XCTestCase {

    // MARK: - Types

    /// What was seen while Obsidian's vaults were being opened again.
    final class Seen {

        // MARK: - Stored properties

        var calls: [String] = []
        var problemWasSaidFirst: Bool = false
    }

    // MARK: - Stored properties

    private var root: URL = FileManager.default.temporaryDirectory
    private var listFolder: URL = FileManager.default.temporaryDirectory

    // MARK: - Computed properties

    private var coursesURL: URL {
        return root.appendingPathComponent("courses", isDirectory: true)
    }

    // MARK: - Setting up

    override func setUp() async throws {
        useThrowawayTrail(prefix: "rename-stopped-trail")
        CourseActivity.reset()
        PreviewLeases.reset()
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("rename-stopped-\(UUID().uuidString)", isDirectory: true)
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("rename-stopped-list-\(UUID().uuidString)", isDirectory: true)
        for name in ["courses", "LaunchAgents", "scheduled"] {
            try FileManager.default.createDirectory(at: root.appendingPathComponent(name), withIntermediateDirectories: true)
        }
        try Data("#!/bin/bash\n".utf8).write(to: root.appendingPathComponent("preview.sh"))
        UndoJournalLocation.folderOverride = listFolder
        BuildOutputLocation.buildsRootOverride = root.appendingPathComponent("builds")
        ScheduledDeploy.launchAgentsDirectoryOverride = root.appendingPathComponent("LaunchAgents")
        ScheduledDeploy.scheduledScriptsDirectoryOverride = root.appendingPathComponent("scheduled")
        SheetsHungOffScreenStayThere.install()
    }

    override func tearDown() async throws {
        UndoKillPoints.stagingWriteFailsAt = nil
        UndoOnAnExFATDriveTests.unmount()
        CourseActivity.reset()
        PreviewLeases.reset()
        UndoJournalLocation.folderOverride = nil
        BuildOutputLocation.buildsRootOverride = nil
        ScheduledDeploy.launchAgentsDirectoryOverride = nil
        ScheduledDeploy.scheduledScriptsDirectoryOverride = nil
        try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: listFolder.path)
        TemporaryFolders.unlockAndRemove(listFolder)
        TemporaryFolders.unlockAndRemove(root)
    }

    // MARK: - Helpers

    /// A course or a club on disk, in a window's model of its own.
    private func open(_ code: String) throws -> (workspace: WorkspaceModel, course: Course) {
        let folder: URL = coursesURL.appendingPathComponent(code, isDirectory: true)
        try FileManager.default.createDirectory(
            at: folder.appendingPathComponent("section1"), withIntermediateDirectories: true
        )
        let values: [String: Any] = [
            "course_code": code, "course_name": "A Course", "section_numbers": [1], "num_sections": 1,
        ]
        try JSONSerialization.data(withJSONObject: values).write(to: folder.appendingPathComponent("course_config.json"))
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.workspaceURL = root
        workspace.reloadCourses(keepingUnsavedEdits: true)
        return (workspace, try XCTUnwrap(course(code, in: workspace)))
    }

    private func course(_ code: String, in workspace: WorkspaceModel) -> Course? {
        for course in workspace.courses where course.code == code {
            return course
        }
        return nil
    }

    private func setLocked(_ isLocked: Bool, _ folder: URL) throws {
        try FileManager.default.setAttributes([.immutable: isLocked], ofItemAtPath: folder.path)
    }

    private func isThere(_ code: String) -> Bool {
        return FileManager.default.fileExists(atPath: coursesURL.appendingPathComponent(code).path)
    }

    /// Holds the Undo list's lock, as another change being made holds it.
    /// Closing the descriptor lets go.
    private func holdTheListsLock() throws -> Int32 {
        try FileManager.default.createDirectory(at: listFolder, withIntermediateDirectories: true)
        let descriptor: Int32 = Darwin.open(
            UndoJournal(folderURL: listFolder).lockFileURL.path, O_RDWR | O_CREAT | O_CLOEXEC, 0o644
        )
        XCTAssertGreaterThanOrEqual(descriptor, 0)
        XCTAssertEqual(flock(descriptor, LOCK_EX | LOCK_NB), 0)
        return descriptor
    }

    /// The rename of ICS3U to ICS4U was stopped: what is said has Cancel and
    /// Try Again, and nothing was changed.
    private func assertStopped(
        _ workspace: WorkspaceModel, _ paragraphs: [String], file: StaticString = #filePath, line: UInt = #line
    ) {
        XCTAssertEqual(workspace.renameProblem?.title, "ICS3U could not be renamed.", file: file, line: line)
        XCTAssertEqual(workspace.renameProblem?.said.paragraphs, paragraphs, file: file, line: line)
        XCTAssertEqual(workspace.renameProblem?.said.leaveButton, "Cancel", file: file, line: line)
        XCTAssertEqual(workspace.renameProblem?.said.tryAgainButton, "Try Again", file: file, line: line)
        XCTAssertTrue(isThere("ICS3U"), "the folder moved", file: file, line: line)
        XCTAssertFalse(isThere("ICS4U"), "the folder moved", file: file, line: line)
        XCTAssertNil(workspace.renamingCourseCode, file: file, line: line)
    }

    private func turnTheRunLoop() {
        RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.02))
    }

    /// Lets what was asked arrive until `condition` holds. The bound is a
    /// failure's, never a settling time.
    private func until(_ condition: () -> Bool) async -> Bool {
        let end: Date = Date(timeIntervalSinceNow: 20)
        while !condition() && Date() < end {
            await Task.yield()
            turnTheRunLoop()
        }
        return condition()
    }

    private func press(titled title: String, in window: NSWindow) throws {
        for button in StoppedChangeAlertTests.buttons(in: window) where button.title == title {
            button.performClick(nil)
            return
        }
        XCTFail("no button \(title)")
    }

    // MARK: - Tests: the words

    /// Every case of the contract that is the Mac's, with its buttons.
    func testTheContractsCasesAreWhatIsSaid() throws {
        let contract: [String: Any] = try WorkLeaseLivenessTests.contract(
            "course-management.json", ["renameCourseThatStopped"]
        )
        let wording: [String: Any] = try XCTUnwrap(contract["wording"] as? [String: Any])
        let buttons: [String: Any] = try XCTUnwrap(contract["buttons"] as? [String: Any])
        XCTAssertEqual(buttons["mac"] as? [String], ["cancelButton", "tryAgainButton"])
        XCTAssertEqual(buttons["default"] as? String, "tryAgainButton")
        let cases: [[String: Any]] = try XCTUnwrap(contract["cases"] as? [[String: Any]])
        var read: Int = 0
        for oneCase in cases {
            if let platform = oneCase["platform"] as? String, platform != "mac" {
                continue
            }
            let name: String = try XCTUnwrap(oneCase["cause"] as? String)
            let cause: CourseRenameStopped.Cause
            switch name {
            case "anotherChange":
                cause = .anotherChange(listIsBusy: try XCTUnwrap(oneCase["listIsBusy"] as? Bool))
            case "diskFull":
                cause = .diskFull
            case "locked":
                cause = .locked
            case "anyOther":
                cause = .anyOther
            default:
                XCTFail("a cause the Mac does not know: \(name)")
                continue
            }
            let course: String = try XCTUnwrap(oneCase["course"] as? String)
            let said: StoppedChange = StoppedChange.courseNotRenamed(
                because: CourseRenameStopped(course: course, folder: course, cause: cause)
            )
            XCTAssertEqual(said.title, oneCase["title"] as? String, name)
            XCTAssertEqual(said.paragraphs, oneCase["under"] as? [String], name)
            XCTAssertEqual(said.leaveButton, wording["cancelButton"] as? String, name)
            XCTAssertEqual(said.tryAgainButton, wording["tryAgainButton"] as? String, name)
            read += 1
        }
        XCTAssertEqual(read, 5)
    }

    // MARK: - Tests: each cause, from the system

    /// A club's folder locked in the Finder; then unlocked, and Try Again
    /// renames it with the name typed the first time.
    func testALockedFolderIsSaidAndTryAgainUsesTheNameTyped() async throws {
        let (workspace, club) = try open("CHESS CLUB")
        let folder: URL = club.directoryURL
        try setLocked(true, folder)

        await workspace.rename(club, to: "GO CLUB")?.value
        XCTAssertEqual(workspace.renameProblem?.title, "CHESS CLUB could not be renamed.")
        XCTAssertEqual(workspace.renameProblem?.said.paragraphs, [CourseRenameStopped.Wording.locked(folder: "CHESS CLUB")])
        XCTAssertEqual(workspace.renameProblem?.said.tryAgainButton, "Try Again")
        XCTAssertTrue(isThere("CHESS CLUB"))

        // Still locked: said again, as another stop.
        let first: StoppedChange? = workspace.renameProblem?.said
        await workspace.tryTheRenameAgain()?.value
        XCTAssertEqual(workspace.renameProblem?.said.paragraphs, first?.paragraphs)
        XCTAssertNotEqual(workspace.renameProblem?.said, first, "a second stop is an alert of its own")

        try setLocked(false, folder)
        await workspace.tryTheRenameAgain()?.value
        XCTAssertNil(workspace.renameProblem, workspace.renameProblem?.message ?? "")
        XCTAssertNotNil(course("GO CLUB", in: workspace), "Try Again did not use the name that was typed")
        XCTAssertFalse(isThere("CHESS CLUB"))
    }

    /// The folder the courses are in is locked, not the course's: the steps
    /// for unlocking the course's would be untrue.
    func testALockedCoursesFolderIsNotSaidAsTheCoursesOwn() async throws {
        let (workspace, course) = try open("ICS3U")
        try setLocked(true, coursesURL)
        await workspace.rename(course, to: "ICS4U")?.value
        try setLocked(false, coursesURL)
        assertStopped(workspace, [BackupStopped.Wording.anyOther])
    }

    /// A full disk at the folder.
    func testAFullDiskAtTheFolderIsSaid() async throws {
        let (workspace, course) = try open("ICS3U")
        UndoKillPoints.stagingWriteFailsAt = { _ in true }
        await workspace.rename(course, to: "ICS4U")?.value
        UndoKillPoints.stagingWriteFailsAt = nil
        assertStopped(workspace, [SaveThatStopped.Wording.diskIsFull])
    }

    /// A full disk at the Undo list, which is written before the folder is
    /// moved: where it is most often met.
    func testAFullDiskAtTheUndoListIsSaid() async throws {
        let (workspace, course) = try open("ICS3U")
        try UndoUnitWordRenameStepTests.putTheListOnAFullDisk(under: root)
        await workspace.rename(course, to: "ICS4U")?.value
        UndoOnAnExFATDriveTests.unmount()
        assertStopped(workspace, [SaveThatStopped.Wording.diskIsFull])
    }

    /// An Undo list that cannot be written for another reason.
    func testAListThatCannotBeWrittenIsAnyOther() async throws {
        let (workspace, course) = try open("ICS3U")
        try FileManager.default.createDirectory(at: listFolder, withIntermediateDirectories: true)
        try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: listFolder.path)
        await workspace.rename(course, to: "ICS4U")?.value
        assertStopped(workspace, [BackupStopped.Wording.anyOther])
    }

    /// The list held by another change: no course is named. Let go, Try Again
    /// renames.
    func testAnotherChangeIsSaidAndTryAgainGoesOn() async throws {
        let (workspace, course) = try open("ICS3U")
        let descriptor: Int32 = try holdTheListsLock()
        await workspace.rename(course, to: "ICS4U")?.value
        close(descriptor)
        assertStopped(workspace, ["Another change is still being made.", RefusedForAnotherChange.waitAMoment])
        await workspace.tryTheRenameAgain()?.value
        XCTAssertNil(workspace.renameProblem, workspace.renameProblem?.message ?? "")
        XCTAssertTrue(isThere("ICS4U"))
    }

    /// A step of the same course left part way names the course; and a cause
    /// is told by type, never by words that look like it.
    func testTheCauseIsToldByTheErrorsType() throws {
        let step: JournaledStep = JournaledStep(
            courseCode: "ICS4U", courseDirectory: coursesURL.appendingPathComponent("ICS4U"), section: nil,
            maker: UndoStepMaker(madeBy: "menu", action: CourseRenamer.renameCourseAction), holds: "course"
        )
        let folder: URL = coursesURL.appendingPathComponent("ICS3U")
        let expected: [(Error, CourseRenameStopped.Cause)] = [
            (JournaledStepError.anotherChangeIsUnderWay, .anotherChange(listIsBusy: false)),
            (JournaledStepError.theListIsBusy, .anotherChange(listIsBusy: true)),
            (JournaledStepError.refused(.couldNotWrite(path: "courses/ICS3U", diskIsFull: true), fileName: ""), .diskFull),
            // The system said locked, and the folder is not (any more).
            (JournaledStepError.refused(.couldNotWrite(path: "courses/ICS3U", problem: .locked), fileName: ""), .anyOther),
            (JournaledStepError.couldNotRecordTheStep, .anyOther),
            (NSError(domain: "test", code: 1, userInfo: [NSLocalizedDescriptionKey: "No space left on device"]), .anyOther),
        ]
        for (error, cause) in expected {
            XCTAssertEqual(CourseRenameStopped.Cause(of: error, making: step, folder: folder), cause, "\(error)")
        }

        // The same refusal, with the folder really locked.
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        try setLocked(true, folder)
        let refused: JournaledStepError = .refused(.couldNotWrite(path: "courses/ICS3U", problem: .locked), fileName: "")
        XCTAssertEqual(CourseRenameStopped.Cause(of: refused, making: step, folder: folder), .locked)
        try setLocked(false, folder)
    }

    // MARK: - Tests: Try Again

    /// Refused before its step, because the course's unit word is being
    /// renamed: the same words and buttons, and the name typed is kept.
    func testARenameRefusedForTheUnitWordHasTryAgainToo() async throws {
        let (workspace, course) = try open("ICS3U")
        let claim: CourseActivity.UnitWordRenameClaim = try XCTUnwrap(CourseActivity.beginUnitWordRename(
            folderPath: try XCTUnwrap(workspace.workspaceURL).path, courseCode: "ICS3U"
        ))
        XCTAssertNil(workspace.rename(course, to: "ICS4U"))
        assertStopped(workspace, ["Another change to ICS3U is still being made.", RefusedForAnotherChange.waitAMoment])
        CourseActivity.endUnitWordRename(claim)
        await workspace.tryTheRenameAgain()?.value
        XCTAssertNil(workspace.renameProblem, workspace.renameProblem?.message ?? "")
        XCTAssertTrue(isThere("ICS4U"))
    }

    /// Try Again looks at everything again: a course that is previewing by
    /// then is refused in that refusal's own words, which have OK alone, as a
    /// code already used has.
    func testTryAgainSaysWhatIsTrueThenAndTheOtherRefusalsKeepOK() async throws {
        let (workspace, course) = try open("ICS3U")
        try setLocked(true, course.directoryURL)
        await workspace.rename(course, to: "ICS4U")?.value
        try setLocked(false, course.directoryURL)
        _ = try PreviewLeases.lease(
            folderPath: try XCTUnwrap(workspace.workspaceURL).path, courseCode: "ICS3U", sectionNumber: 1
        )
        await workspace.tryTheRenameAgain()?.value
        XCTAssertEqual(
            workspace.renameProblem?.message, "ICS3U is previewing or deploying right now. Stop that first, then rename."
        )
        XCTAssertEqual(workspace.renameProblem?.said.leaveButton, "OK")
        XCTAssertEqual(workspace.renameProblem?.said.tryAgainButton, "")
        PreviewLeases.reset()

        try FileManager.default.createDirectory(
            at: coursesURL.appendingPathComponent("ICS4U"), withIntermediateDirectories: true
        )
        await workspace.rename(course, to: "ICS4U")?.value
        XCTAssertEqual(workspace.renameProblem?.message, "There is already something called ICS4U in this working folder.")
        XCTAssertEqual(workspace.renameProblem?.said.leaveButton, "OK")
        XCTAssertEqual(workspace.renameProblem?.said.tryAgainButton, "")
        XCTAssertNil(workspace.tryTheRenameAgain(), "there is nothing to try again")
    }

    /// Obsidian was closed for the rename, which stopped: its vaults are open
    /// again before the message is there to answer.
    func testObsidiansVaultsAreOpenAgainBeforeItIsSaid() async throws {
        let (workspace, course) = try open("ICS3U")
        let vault: String = course.directoryURL.path
        try setLocked(true, course.directoryURL)
        let seen: Seen = Seen()
        let calls: WorkspaceModel.ObsidianCalls = WorkspaceModel.ObsidianCalls(
            quit: {
                seen.calls.append("quit")
            },
            repoint: { (_: String, _: String) in
                seen.calls.append("repoint")
            },
            reopen: { (vaultPaths: [String]) in
                seen.calls.append("reopen " + vaultPaths.joined(separator: " | "))
                seen.problemWasSaidFirst = workspace.renameProblem != nil
            }
        )
        await workspace.renameClosingObsidian(
            CourseRenamer.ObsidianRequest(course: course, requestedCode: "ICS4U", openVaultPaths: [vault]), calls: calls
        )
        XCTAssertEqual(seen.calls, ["quit", "reopen \(vault)"])
        XCTAssertFalse(seen.problemWasSaidFirst, "Try Again was there before Obsidian was")
        assertStopped(workspace, [CourseRenameStopped.Wording.locked(folder: "ICS3U")])
        XCTAssertEqual(workspace.renameProblem?.requestedCode, "ICS4U")
    }

    // MARK: - Tests: the alert in the window

    /// Try Again with the course open in Obsidian by then, in the app's own
    /// window: the question about Obsidian, which is another alert, comes up
    /// as the first one goes. Obsidian itself is never asked.
    func testTryAgainAsksAboutObsidianInTheWindow() async throws {
        let fixture: URL = try FixtureWorkspace.materialize()
        removeWhenTestEndsAfterTheWindowLetsGo(fixture)
        let workspace: WorkspaceModel = try XCTUnwrap(WorkspaceModel.windowModels.first, "the interface is not on screen")
        let ownLook: () -> [String] = workspace.lookForOpenVaults
        addTeardownBlock { @MainActor in
            workspace.lookForOpenVaults = ownLook
        }
        workspace.chooseWorkspace(at: fixture)
        let course: Course = try XCTUnwrap(workspace.teachingCourses.first)
        let code: String = course.code
        let window: NSWindow = try XCTUnwrap(workspace.window)
        workspace.lookForOpenVaults = { () -> [String] in [] }
        try setLocked(true, course.directoryURL)
        await workspace.rename(course, to: "EXC3O")?.value
        try setLocked(false, course.directoryURL)
        func alertHas(_ keys: [String: String]) -> Bool {
            guard let alert = window.attachedSheet else {
                return false
            }
            return StoppedChangeAlertTests.keys(in: alert) == keys
        }
        let isSaid: Bool = await until { return alertHas(["Cancel": "\u{1b}", "Try Again": "\r"]) }
        XCTAssertTrue(isSaid, "no alert with Cancel and Try Again")

        let vault: String = course.directoryURL.path
        workspace.lookForOpenVaults = { () -> [String] in [vault] }
        try press(titled: "Try Again", in: try XCTUnwrap(window.attachedSheet))
        let isAsked: Bool = await until {
            guard let alert = window.attachedSheet else {
                return false
            }
            let titles: [String] = Array(StoppedChangeAlertTests.keys(in: alert).keys)
            return titles.contains("Close Obsidian and Rename") && titles.contains("Cancel")
        }
        XCTAssertTrue(isAsked, "Try Again did nothing the teacher sees")
        let question: NSWindow = try XCTUnwrap(window.attachedSheet)
        let words: String = StoppedChangeAlertTests.words(in: question).joined(separator: "|")
        XCTAssertTrue(words.contains(CourseRenamer.obsidianHoldTitle(course: code)), words)
        XCTAssertEqual(workspace.obsidianRenameRequest?.requestedCode, "EXC3O", "the name typed was lost")

        try press(titled: "Cancel", in: question)
        let isGone: Bool = await until { return window.attachedSheet == nil }
        XCTAssertTrue(isGone)
        XCTAssertNil(workspace.obsidianRenameRequest)
        XCTAssertTrue(FileManager.default.fileExists(atPath: vault), "Cancel renamed it")
    }

    /// In the app's own window: Cancel and Try Again with their keys; Try
    /// Again, still locked, says it again; unlocked, it renames. Then a stop
    /// whose folder is left behind takes its alert with it.
    func testTheWindowsAlertTriesAgain() async throws {
        let fixture: URL = try FixtureWorkspace.materialize()
        removeWhenTestEndsAfterTheWindowLetsGo(fixture)
        let elsewhere: URL = try FixtureWorkspace.materialize()
        removeWhenTestEndsAfterTheWindowLetsGo(elsewhere)
        let workspace: WorkspaceModel = try XCTUnwrap(WorkspaceModel.windowModels.first, "the interface is not on screen")
        workspace.chooseWorkspace(at: fixture)
        let course: Course = try XCTUnwrap(workspace.teachingCourses.first)
        let code: String = course.code
        let window: NSWindow = try XCTUnwrap(workspace.window)
        try setLocked(true, course.directoryURL)

        await workspace.rename(course, to: "EXC3O")?.value
        let keys: [String: String] = ["Cancel": "\u{1b}", "Try Again": "\r"]
        func isUp() -> Bool {
            guard let alert = window.attachedSheet else {
                return false
            }
            return StoppedChangeAlertTests.keys(in: alert) == keys
        }
        let isSaid: Bool = await until(isUp)
        XCTAssertTrue(isSaid, "no alert with Cancel and Try Again")
        let alert: NSWindow = try XCTUnwrap(window.attachedSheet)
        let words: String = StoppedChangeAlertTests.words(in: alert).joined(separator: "|")
        XCTAssertTrue(words.contains("\(code) could not be renamed."), words)
        XCTAssertTrue(words.contains(CourseRenameStopped.Wording.locked(folder: code)), words)

        let first: StoppedChange? = workspace.renameProblem?.said
        try press(titled: "Try Again", in: alert)
        let isSaidAgain: Bool = await until {
            return workspace.renameProblem != nil && workspace.renameProblem?.said != first
                && window.attachedSheet !== alert && isUp()
        }
        XCTAssertTrue(isSaidAgain, "still locked, and nothing said")

        try setLocked(false, course.directoryURL)
        try press(titled: "Try Again", in: try XCTUnwrap(window.attachedSheet))
        let isRenamed: Bool = await until {
            return self.course("EXC3O", in: workspace) != nil && window.attachedSheet == nil
        }
        XCTAssertTrue(isRenamed, "Try Again did not rename it")
        XCTAssertNil(workspace.renameProblem)

        let renamed: Course = try XCTUnwrap(self.course("EXC3O", in: workspace))
        try setLocked(true, renamed.directoryURL)
        await workspace.rename(renamed, to: "EXC4O")?.value
        let isSaidOnceMore: Bool = await until(isUp)
        try setLocked(false, renamed.directoryURL)
        XCTAssertTrue(isSaidOnceMore)
        workspace.chooseWorkspace(at: elsewhere)
        let isGone: Bool = await until { return window.attachedSheet == nil }
        XCTAssertTrue(isGone, "a message about a course this window no longer shows")
    }
}
