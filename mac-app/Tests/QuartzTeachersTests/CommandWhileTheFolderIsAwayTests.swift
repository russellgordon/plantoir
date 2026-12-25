import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// A command chosen while the working folder cannot be opened says that, and
/// never something else about the course (#1068, ruling 225.5;
/// `contracts/shared-rules.json` → `aCommandWhileTheFolderIsAway`). The
/// greying is `WorkingFolderDriveAwayTests`.
@MainActor
final class CommandWhileTheFolderIsAwayTests: XCTestCase {

    // MARK: - Types

    /// What a test's drive is doing, and what ran.
    final class Doing {

        // MARK: - Stored properties

        var driveIsAway: Bool = false
        var ran: Int = 0
    }

    // MARK: - Stored properties

    private var hosts: [SheetHost] = []

    // MARK: - Functions

    override func setUp() async throws {
        useThrowawayTrail(prefix: "command-folder-away-trail")
        CourseActivity.reset()
    }

    override func tearDown() async throws {
        for host in hosts {
            if let sheet = host.sheet, let alert = sheet.attachedSheet {
                sheet.endSheet(alert)
            }
            host.close()
        }
        CourseActivity.reset()
    }

    private func contract() throws -> [String: Any] {
        return try StartOfYearTests.rules("aCommandWhileTheFolderIsAway")
    }

    /// A window's model on a working folder with one course.
    private func aWorkspace(on root: URL) -> WorkspaceModel {
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.workspaceURL = root
        workspace.reloadCourses(keepingUnsavedEdits: true)
        return workspace
    }

    /// The folder is moved, as in the Finder; what is returned puts it back.
    private func moveAway(_ root: URL) throws -> () throws -> Void {
        let elsewhere: URL = root.deletingLastPathComponent()
            .appendingPathComponent("moved-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.moveItem(at: root, to: elsewhere)
        TemporaryFolders.removeWhenThisTestEnds(elsewhere)
        return {
            try FileManager.default.moveItem(at: elsewhere, to: root)
        }
    }

    /// The door answers that the drive is not connected while `doing` says so.
    private func useADrive(_ doing: Doing, in workspace: WorkspaceModel) {
        workspace.lookForTheFolder = { path in
            if doing.driveIsAway {
                return FolderThatIsAway(reason: .driveNotConnected, path: path)
            }
            return nil
        }
    }

    private func runUntil(_ condition: () -> Bool) -> Bool {
        let end: Date = Date(timeIntervalSinceNow: 10)
        while !condition() && Date() < end {
            RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.02))
        }
        return condition()
    }

    private func source(_ file: String) throws -> String {
        return try String(contentsOf: AlertLookTests.appFolder().appendingPathComponent(file), encoding: .utf8)
    }

    private func saysTheFolderIsAway(_ stopped: StoppedChange?, _ root: URL, _ what: String) {
        XCTAssertEqual(stopped?.title, "“\(root.lastPathComponent)” could not be opened.", what)
        XCTAssertEqual(stopped?.paragraphs.first, "It can’t be found.", what)
    }

    // MARK: - The words

    func testTheWordsAndTheButtonsAreTheContracts() throws {
        let wording: [String: Any] = try XCTUnwrap(try contract()["wording"] as? [String: Any])
        let buttons: [String: Any] = try XCTUnwrap(try contract()["buttons"] as? [String: Any])
        XCTAssertEqual(wording.count, FolderThatIsAway.Reason.allCases.count)
        for reason in FolderThatIsAway.Reason.allCases {
            let words: [String: String] = try XCTUnwrap(wording[reason.rawValue] as? [String: String])
            let what: String = try XCTUnwrap(words["what"])
            let whatToDo: String = try XCTUnwrap(words["whatToDo"])
            let said: StoppedChange = StoppedChange.theFolderIsAway(
                FolderThatIsAway(reason: reason, path: "/Users/teacher/Teaching")
            )
            XCTAssertEqual(said.title, OpenRecentWording.title(folderName: "Teaching"))
            XCTAssertEqual(said.title, "“Teaching” could not be opened.")
            XCTAssertEqual(said.paragraphs, [what, whatToDo])

            let row: [String: Any] = try XCTUnwrap(buttons[reason.rawValue] as? [String: Any])
            var shown: [String] = [said.leaveButton]
            if !said.tryAgainButton.isEmpty {
                shown.append(said.tryAgainButton)
            }
            XCTAssertEqual(shown, try XCTUnwrap(row["mac"] as? [String]), reason.rawValue)
            XCTAssertEqual(shown.last, row["default"] as? String, reason.rawValue)
        }
    }

    func testWhichIsSaidAsTheContractsCases() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try contract()["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 5)
        let presences: [String: RememberedFolder.Presence] = [
            "there": .folder, "missing": .missing, "a file": .missing, "not allowed": .denied(.permissions),
        ]
        for row in cases {
            let why: String = try XCTUnwrap(row["why"] as? String)
            let folder: String = try XCTUnwrap(row["folder"] as? String)
            let said: FolderThatIsAway.Reason? = FolderThatIsAway.whyAway(
                driveIsMissing: !(try XCTUnwrap(row["driveIsConnected"] as? Bool)), presence: try XCTUnwrap(presences[folder])
            )
            XCTAssertEqual(said?.rawValue, row["says"] as? String, why)
        }
    }

    /// The real disk: a folder moved and put back, a file in its place, and a
    /// drive that is not there.
    func testTheDiskIsAsked() throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        XCTAssertNil(FolderThatIsAway.look(atPath: made.root.path))
        let putBack: () throws -> Void = try moveAway(made.root)
        XCTAssertEqual(FolderThatIsAway.look(atPath: made.root.path)?.reason, .gone)
        try "x".write(to: made.root, atomically: true, encoding: .utf8)
        XCTAssertEqual(FolderThatIsAway.look(atPath: made.root.path)?.reason, .gone, "a file in its place")
        try FileManager.default.removeItem(at: made.root)
        try putBack()
        XCTAssertNil(FolderThatIsAway.look(atPath: made.root.path))
        let onADrive: String = "/Volumes/No Such Drive \(UUID().uuidString)/Teaching"
        XCTAssertEqual(FolderThatIsAway.look(atPath: onADrive)?.reason, .driveNotConnected)
    }

    // MARK: - The door

    /// Moved: nothing of the command is done and the window says so, once on
    /// the trail each time. Put back, the command runs.
    func testACommandBeginsOnlyWhenTheFolderIsThere() throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        let workspace: WorkspaceModel = aWorkspace(on: made.root)
        let doing: Doing = Doing()
        workspace.whenTheFolderIsThere { doing.ran += 1 }
        XCTAssertEqual(doing.ran, 1)
        XCTAssertNil(workspace.commandStoppedByTheFolder)

        let putBack: () throws -> Void = try moveAway(made.root)
        workspace.whenTheFolderIsThere { doing.ran += 1 }
        XCTAssertEqual(doing.ran, 1, "the command ran in a folder that is not there")
        saysTheFolderIsAway(workspace.commandStoppedByTheFolder, made.root, "the window")
        let trail: String = ActivityTrail.store.activityText(includingPrompts: false)
        XCTAssertEqual(trail.components(separatedBy: " as a command that needs it — gone").count - 1, 1, trail)

        workspace.leaveTheCommandTheFolderStopped()
        XCTAssertNil(workspace.commandStoppedByTheFolder)
        try putBack()
        workspace.goOnWithTheStoppedCommand()
        XCTAssertEqual(doing.ran, 1, "OK let go of the command")
        workspace.whenTheFolderIsThere { doing.ran += 1 }
        XCTAssertEqual(doing.ran, 2)
    }

    /// Try Again asks again, says so again while the drive is still away, and
    /// goes on with the command chosen once it is back and the message closed.
    func testTryAgainGoesOnWithTheCommand() throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        let workspace: WorkspaceModel = aWorkspace(on: made.root)
        let doing: Doing = Doing()
        useADrive(doing, in: workspace)
        doing.driveIsAway = true
        workspace.whenTheFolderIsThere { doing.ran += 1 }
        let first: StoppedChange = try XCTUnwrap(workspace.commandStoppedByTheFolder)

        workspace.tryTheStoppedCommandAgain()
        let second: StoppedChange = try XCTUnwrap(workspace.commandStoppedByTheFolder, "still away, and nothing said")
        XCTAssertNotEqual(first, second, "the alert would not show again")
        XCTAssertEqual(doing.ran, 0)

        doing.driveIsAway = false
        workspace.sheetIsUp = true
        workspace.tryTheStoppedCommandAgain()
        XCTAssertEqual(doing.ran, 0, "it went on behind the message, where most commands refuse")
        workspace.sheetIsUp = false
        workspace.goOnWithTheStoppedCommand()
        XCTAssertEqual(doing.ran, 1, "Try Again forgot the command")
        workspace.goOnWithTheStoppedCommand()
        XCTAssertEqual(doing.ran, 1, "it ran twice")
    }

    /// The drive is back and the greying has not seen it: the command waits
    /// for that look, and is not lost.
    func testTryAgainWaitsForTheGreyingToSeeTheDrive() throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        let workspace: WorkspaceModel = aWorkspace(on: made.root)
        let drives: WorkingFolderDriveAwayTests.Drives = WorkingFolderDriveAwayTests.Drives()
        workspace.driveLooks = DeployFolderLooks(folderIsUsable: { path in
            return drives.isConnected(path)
        })
        let host: TableHost = TableHost(WorkingFolderDriveAwayTests.FollowsTheDrive(workspace: workspace))
        defer {
            host.close()
        }
        let doing: Doing = Doing()
        useADrive(doing, in: workspace)
        doing.driveIsAway = true
        drives.set(made.root.path, away: true)
        workspace.whenTheFolderIsThere { doing.ran += 1 }
        workspace.lookAtTheFoldersDrive()
        XCTAssertTrue(runUntil { workspace.folderIsAway })

        doing.driveIsAway = false
        drives.set(made.root.path, away: false)
        workspace.tryTheStoppedCommandAgain()
        XCTAssertEqual(doing.ran, 0, "it went on while every command is still greyed")
        XCTAssertTrue(runUntil { doing.ran == 1 }, "the command was lost")
        XCTAssertFalse(workspace.folderIsAway)
    }

    /// Every menu-bar item asks, but those that need no folder and the two
    /// with a true message of their own.
    func testTheMenuBarAsksForEachItemThatNeedsTheFolder() throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        let workspace: WorkspaceModel = aWorkspace(on: made.root)
        let window: NSWindow = NSWindow(
            contentRect: NSRect(x: -7000, y: -7000, width: 100, height: 100), styleMask: [.titled], backing: .buffered, defer: true
        )
        window.isReleasedWhenClosed = false
        workspace.window = window
        WorkspaceModel.registerWindowModel(workspace)
        defer {
            WorkspaceModel.unregisterWindowModel(workspace)
        }
        _ = try moveAway(made.root)
        var asked: Int = 0
        for item in SubjectMenuRules.Item.allCases {
            let ranBefore: Doing = Doing()
            workspace.leaveTheCommandTheFolderStopped()
            MenuRoute.run(item, in: window) {
                ranBefore.ran += 1
            }
            let mayRun: Bool = SubjectMenuRules.needNoFolder.contains(item) || item == .backUpNow
            XCTAssertEqual(ranBefore.ran, mayRun ? 1 : 0, item.rawValue)
            XCTAssertEqual(workspace.commandStoppedByTheFolder == nil, mayRun, item.rawValue)
            if !mayRun {
                asked += 1
            }
        }
        XCTAssertGreaterThan(asked, 20)
    }

    /// Back Up Now goes on, and fails with its own message; it does not make
    /// the folder anew, which would look like a folder that is there.
    func testBackUpNowDoesNotMakeTheFolderAnew() async throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        _ = try moveAway(made.root)
        do {
            _ = try await CourseArchiver.backUpCourse(
                made.course, coursesDirectoryURL: made.root.appendingPathComponent("courses"), for: .teacherPressedBackUp
            )
            XCTFail("a copy of nothing was saved")
        } catch {
            XCTAssertTrue(CourseArchiver.isAPlainBackUpFailure(error), "\(error)")
        }
        XCTAssertFalse(FileManager.default.fileExists(atPath: made.root.path), "the folder was made anew")
        XCTAssertEqual(FolderThatIsAway.look(atPath: made.root.path)?.reason, .gone)
    }

    // MARK: - The section's functions

    /// A plan and a write asked of a folder that is not there answer that it
    /// is away, and nothing about the course; back, both answer as before.
    func testASectionsFunctionSaysTheFolderIsAway() async throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        let verbs: SectionVerbs = SectionVerbs(folderPath: made.root.path, siteWork: StubSiteWork())
        let plan: AssistToolCall = SectionVerbs.hidePages(course: "ICS3U", section: 1, names: ["Loops"], planning: true)
        let write: AssistToolCall = SectionVerbs.hidePages(course: "ICS3U", section: 1, names: ["Loops"], planning: false)
        let putBack: () throws -> Void = try moveAway(made.root)
        let planned: AssistToolOutcome = await verbs.plan(plan)
        XCTAssertEqual(planned.folderAway?.reason, .gone)
        XCTAssertFalse(planned.isPlan)
        let written: AssistToolOutcome = await verbs.perform(write, item: .hidePages, courseCode: "ICS3U", sectionNumber: 1)
        XCTAssertEqual(written.folderAway?.reason, .gone)
        XCTAssertEqual(written.summary, "")
        XCTAssertFalse(FileManager.default.fileExists(atPath: made.root.path), "something was written where the folder was")
        try putBack()
        let after: AssistToolOutcome = await verbs.plan(plan)
        XCTAssertNil(after.folderAway)
    }

    /// The sheet goes back to what was chosen, with the message over it.
    func testTheSheetKeepsWhatWasChosen() throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: .publishPages, course: made.course, sectionNumber: 1, title: "t", item: .publishPages
        )
        model.stage = .working
        model.show(finished: AssistToolOutcome.stopped(by: FolderThatIsAway(reason: .gone, path: made.root.path)))
        XCTAssertEqual(model.stage, .choosing)
        saysTheFolderIsAway(model.stoppedChange, made.root, "the sheet")
    }

    // MARK: - The start of the year, and the hidden pages

    /// Read from a folder that is not there, the section has no first class:
    /// that is not said. Put back, Try Again reads the plan; and Go in a folder
    /// that has gone keeps the plan.
    func testGetReadyNeverSaysThereIsNoFirstClass() async throws {
        let year: [String: Any] = try XCTUnwrap((StartOfYearTests.rules("startOfYear")["cases"] as? [[String: Any]])?.first)
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: .mcp)
        _ = try StartOfYearTests.layOut(try XCTUnwrap(year["pages"] as? [[String: Any]]), in: made.course)
        let model: StartOfYearSheetModel = StartOfYearSheetModel(
            course: made.course, sectionNumber: 1, workspaceURL: made.root,
            scheduledDeploy: { (_: Course, _: Int, _: URL) in return nil }
        )
        let putBack: () throws -> Void = try moveAway(made.root)
        model.load()
        saysTheFolderIsAway(model.stoppedChange, made.root, "as it opens")
        if case .problem(let sentence) = model.stage {
            XCTFail(sentence)
        }
        try putBack()
        await model.tryAgain()
        XCTAssertNil(model.stoppedChange)
        guard case .ready(let plan) = model.stage else {
            XCTFail("Try Again did not read the plan: \(model.stage)")
            return
        }

        let putBackAgain: () throws -> Void = try moveAway(made.root)
        await model.goAhead()
        saysTheFolderIsAway(model.stoppedChange, made.root, "at Go")
        guard case .folderAway(let kept?) = model.stage else {
            XCTFail("the plan was lost: \(model.stage)")
            return
        }
        XCTAssertEqual(kept.classDrafts.count, plan.classDrafts.count)
        try putBackAgain()
        await model.tryAgain()
        guard case .done = model.stage else {
            XCTFail("Try Again did not go on: \(model.stage)")
            return
        }
    }

    /// The folder goes while Go's copy is being saved: said the same way, and
    /// nothing is written where the folder was.
    func testGetReadyWhenTheFolderGoesDuringTheCopy() async throws {
        let year: [String: Any] = try XCTUnwrap((StartOfYearTests.rules("startOfYear")["cases"] as? [[String: Any]])?.first)
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: .mcp)
        _ = try StartOfYearTests.layOut(try XCTUnwrap(year["pages"] as? [[String: Any]]), in: made.course)
        let model: StartOfYearSheetModel = StartOfYearSheetModel(
            course: made.course, sectionNumber: 1, workspaceURL: made.root,
            backUp: { (_: Course, folder: URL, _: BackupOccasion) in
                _ = try self.moveAway(made.root)
                return folder.appendingPathComponent("a copy.zip")
            },
            scheduledDeploy: { (_: Course, _: Int, _: URL) in return nil }
        )
        model.load()
        await model.goAhead()
        saysTheFolderIsAway(model.stoppedChange, made.root, "during the copy")
        guard case .folderAway(.some) = model.stage else {
            XCTFail("the plan was lost: \(model.stage)")
            return
        }
        XCTAssertFalse(FileManager.default.fileExists(atPath: made.root.path), "the folder was made anew")
    }

    /// Publish in Pages Hidden from Students keeps the ticks, and Try Again
    /// publishes them.
    func testTheHiddenPagesKeepTheirTicks() async throws {
        let testCase: [String: Any] = try LinksChecklistTests.publishCase("iv-e.")
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: .menu)
        let pages: [String: URL] = try LinksChecklistTests.layOut(testCase, made: made)
        let model: LinksChecklistSheetModel = LinksChecklistSheetModel(
            course: made.course, sectionNumber: 1, workspaceURL: made.root,
            offer: try LinksChecklistTests.offer(from: try XCTUnwrap(testCase["offer"] as? [[String: Any]])),
            answered: nil, occasion: .fromTheBand
        )
        model.ticked = ["Concepts/Glossary"]
        XCTAssertFalse(model.hasNothingToList)
        let putBack: () throws -> Void = try moveAway(made.root)
        await model.publish()
        saysTheFolderIsAway(model.stoppedChange, made.root, "the checklist")
        XCTAssertEqual(model.stage, .choosing)
        XCTAssertEqual(model.ticked, ["Concepts/Glossary"])
        XCTAssertFalse(FileManager.default.fileExists(atPath: made.root.path), "the folder was made anew")
        try putBack()
        await model.publish()
        XCTAssertNil(model.stoppedChange)
        XCTAssertTrue(try LinksChecklistTests.visible(try XCTUnwrap(pages["Glossary"])))
    }

    // MARK: - The alert

    /// OK alone, the default, for a folder that was moved.
    func testTheAlertForAMovedFolderHasOnlyOK() async throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: .publishPages, course: made.course, sectionNumber: 1, title: "t", item: .publishPages
        )
        let doing: Doing = Doing()
        let shown: SheetHost = SheetHost(SectionVerbSheet(model: model, pressDefault: {}, cancel: { doing.ran += 1 }))
        hosts.append(shown)
        model.show(finished: AssistToolOutcome.stopped(by: FolderThatIsAway(reason: .gone, path: "/Users/teacher/Teaching")))
        let end: Date = Date(timeIntervalSinceNow: 20)
        while StoppedChangeAlertTests.keysOverTheSheet(of: shown)["OK"] != "\r" && Date() < end {
            await shown.settle(turns: 1)
        }
        XCTAssertEqual(StoppedChangeAlertTests.keysOverTheSheet(of: shown), ["OK": "\r"])
        let alert: NSWindow = try XCTUnwrap(shown.sheet?.attachedSheet)
        // Counted with its untitled ones: a blank Try Again is a second button.
        var titles: [String] = []
        for view in StoppedChangeAlertTests.views(in: alert) {
            if let button = view as? NSButton {
                titles.append(button.title)
            }
        }
        XCTAssertEqual(titles, ["OK"])
        let words: String = StoppedChangeAlertTests.words(in: alert).joined(separator: "|")
        XCTAssertTrue(words.contains("“Teaching” could not be opened."), words)
        XCTAssertTrue(words.contains(FolderAwayWording.paragraphs(for: .gone).joined(separator: "\n\n")), words)
    }

    // MARK: - Every other command

    /// Read from the source, since no control can be clicked in a window that
    /// is never on screen: each button and row menu goes through the one door,
    /// and so does each list that a folder just gone would empty.
    func testEachCommandGoesThroughTheDoor() throws {
        let begins: String = "workspace.whenTheFolderIsThere {"
        let stops: String = "workspace.stopsBecauseTheFolderIsAway("
        let expected: [(String, String, Int)] = [
            ("Views/SidebarView.swift", begins, 34),
            ("Views/SidebarView.swift", stops, 2),
            ("Views/MainWindowView.swift", begins, 5),
            ("Views/MainWindowView.swift", ".stoppedChangeAlert(workspace.commandStoppedByTheFolder", 1),
            ("Views/AllBackupsView.swift", begins, 3),
            ("Views/ReferenceShelfHeading.swift", begins, 3),
            ("Views/WorkspacePickerView.swift", begins, 1),
            ("Views/CourseSettings/CourseDetailView.swift", begins, 1),
            ("Views/CourseSettings/CourseSettingsView.swift", "                whenTheFolderIsThere {", 2),
            ("Views/CourseSettings/CourseSettingsView.swift", "whenTheFolderIsThere: whenTheFolderIsThere,", 2),
            ("Views/CourseSettings/CourseSettingsView.swift", stops, 1),
            ("Views/CourseSettings/StringListEditorView.swift", "whenTheFolderIsThere {", 3),
            ("Views/Planning/PlanningTabView.swift", begins, 2),
            ("Views/Planning/PlanningTabView.swift", stops, 1),
            ("Views/Planning/PlanningTabView.swift", "whenTheFolderIsThere: workspace.whenTheFolderIsThere", 1),
            ("Views/Planning/PlanShareBar.swift", "whenTheFolderIsThere {", 6),
            ("Views/Section/ProblemsTableView.swift", begins, 1),
            ("Views/Section/ProblemsTableView.swift", stops, 1),
            ("Views/Section/SectionDetailCoverage.swift", stops, 2),
            ("Views/Section/SectionDetailFindings.swift", stops, 3),
            ("Views/Section/SectionDetailView.swift", stops, 1),
            ("Views/Section/SectionDetailView.swift", begins, 1),
            ("Views/Section/SectionDetailVerbs.swift", stops, 4),
            ("Views/Section/SectionDetailVerbs.swift", "if model.pageRows.isEmpty && " + stops, 1),
            ("App/WindowRootView.swift", "workspace.goOnWithTheStoppedCommand()", 1),
            ("App/EditUndoCommands.swift", "chosenIn.stopsBecauseTheFolderIsAway(", 1),
        ]
        for (file, text, times) in expected {
            XCTAssertEqual(try source(file).components(separatedBy: text).count - 1, times, "\(file): \(text)")
        }
    }

    /// The unticked classes at Deploy, with the folder away: nothing was
    /// hidden, so the deploy does not go ahead.
    func testDeployDoesNotGoAheadWhenNothingCouldBeHidden() throws {
        let verbs: String = try source("Views/Section/SectionDetailVerbs.swift")
        let start: Range<String.Index> = try XCTUnwrap(verbs.range(of: "func answerAtDeploy("))
        let body: String = String(verbs[start.upperBound...])
        let guarded: Range<String.Index> = try XCTUnwrap(body.range(of: "if outcome.folderAway != nil {"))
        let readAgain: Range<String.Index> = try XCTUnwrap(body.range(of: "var stillShowing"))
        XCTAssertLessThan(guarded.lowerBound, readAgain.lowerBound)
    }
}
