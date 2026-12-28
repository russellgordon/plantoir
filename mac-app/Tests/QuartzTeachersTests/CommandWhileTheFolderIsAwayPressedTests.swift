import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// The same rule as `CommandWhileTheFolderIsAwayTests` (#1068, ruling 225.5;
/// `contracts/shared-rules.json` → `aCommandWhileTheFolderIsAway`), with the
/// real controls pressed in the real views, in windows no display shows.
@MainActor
final class CommandWhileTheFolderIsAwayPressedTests: XCTestCase {

    // MARK: - Types

    /// What a test's folder and its commands are doing.
    final class Doing {

        // MARK: - Stored properties

        var isAway: Bool = false
        var looks: Int = 0
        var copies: Int = 0
        var putBack: (() throws -> Void)?
    }

    // MARK: - Stored properties

    /// A title no other window has, to find a test's window by.
    private let windowTitle: String = "command-folder-away-\(UUID().uuidString)"

    /// The Undo list, builds and deploys set for later, all of the test's own.
    private var ownFolder: URL = FileManager.default.temporaryDirectory

    // MARK: - Functions

    override func setUp() async throws {
        useThrowawayTrail(prefix: "command-folder-away-pressed-trail")
        CourseActivity.reset()
        SectionProblems.shared.reset()
        ownFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("command-folder-away-\(UUID().uuidString)", isDirectory: true)
        for name in ["LaunchAgents", "scheduled", "site"] {
            try FileManager.default.createDirectory(
                at: ownFolder.appendingPathComponent(name), withIntermediateDirectories: true
            )
        }
        UndoJournalLocation.folderOverride = ownFolder.appendingPathComponent("list", isDirectory: true)
        BuildOutputLocation.buildsRootOverride = ownFolder.appendingPathComponent("builds")
        ScheduledDeploy.launchAgentsDirectoryOverride = ownFolder.appendingPathComponent("LaunchAgents")
        ScheduledDeploy.scheduledScriptsDirectoryOverride = ownFolder.appendingPathComponent("scheduled")
        SheetsHungOffScreenStayThere.install()
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        BuildOutputLocation.buildsRootOverride = nil
        ScheduledDeploy.launchAgentsDirectoryOverride = nil
        ScheduledDeploy.scheduledScriptsDirectoryOverride = nil
        SectionProblems.shared.reset()
        CourseActivity.reset()
        try? FileManager.default.removeItem(at: ownFolder)
    }

    private func aWorkspace(on root: URL) -> WorkspaceModel {
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.workspaceURL = root
        workspace.reloadCourses(keepingUnsavedEdits: true)
        workspace.selection = SidebarSelection.section("ICS3U", 1)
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

    private func turnTheRunLoop() {
        RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.02))
    }

    /// Lets what was asked arrive until `condition` holds.
    private func until(_ condition: () -> Bool) async -> Bool {
        let end: Date = Date(timeIntervalSinceNow: 20)
        while Date() < end {
            if condition() {
                return true
            }
            await Task.yield()
            turnTheRunLoop()
        }
        return condition()
    }

    private func host(_ view: some View, size: NSSize = NSSize(width: 900, height: 700)) -> TableHost {
        let host: TableHost = TableHost(view, size: size)
        host.window.title = windowTitle
        host.window.subtitle = ""
        addTeardownBlock { @MainActor in
            if let sheet = host.window.attachedSheet {
                if let alert = sheet.attachedSheet {
                    sheet.endSheet(alert)
                }
                host.window.endSheet(sheet)
            }
            host.close()
        }
        return host
    }

    /// Presses a control as VoiceOver does, once it can be pressed.
    private func press(_ identifier: String) async {
        let isLive: Bool = await until {
            let found: [AccessibilityTree.Element] = AccessibilityTree(ofWindowTitled: windowTitle)
                .elements(identifiedAs: identifier)
            return found.first?.enabled == "1"
        }
        XCTAssertTrue(isLive, "\(identifier) is not there to press")
        XCTAssertEqual(
            AccessibilityTree.press(identifiedAs: identifier, inWindowTitled: windowTitle), [.success], identifier
        )
    }

    private func press(titled title: String, in window: NSWindow) throws {
        for button in StoppedChangeAlertTests.buttons(in: window) where button.title == title {
            button.performClick(nil)
            return
        }
        XCTFail("no button \(title)")
    }

    /// Return, on the default button: Deploy Ticked, or Try Again.
    private func pressReturn(in window: NSWindow) throws {
        let event: NSEvent = try XCTUnwrap(NSEvent.keyEvent(
            with: .keyDown, location: .zero, modifierFlags: [], timestamp: 0, windowNumber: window.windowNumber,
            context: nil, characters: "\r", charactersIgnoringModifiers: "\r", isARepeat: false, keyCode: 36
        ))
        XCTAssertTrue(window.performKeyEquivalent(with: event), "Return pressed nothing")
    }

    private func saysItCannotBeFound(_ workspace: WorkspaceModel, _ root: URL, _ what: String) {
        XCTAssertEqual(
            workspace.commandStoppedByTheFolder?.title, "“\(root.lastPathComponent)” could not be opened.", what
        )
        XCTAssertEqual(workspace.commandStoppedByTheFolder?.paragraphs.first, "It can’t be found.", what)
    }

    private var trail: String {
        return ActivityTrail.store.activityText(includingPrompts: false)
    }

    // MARK: - Deploy

    /// The question at Deploy, up in the section's real page: the later class
    /// unticked, the one after it still ticked.
    private func atDeployWithAClassUnticked(
        _ made: AssistFixture.Made, _ workspace: WorkspaceModel
    ) async throws -> (window: NSWindow, sheet: NSWindow) {
        let asked: (window: NSWindow, sheet: NSWindow) = try await atDeployWithEveryClassTicked(made, workspace)
        await press("laterClassRow-section1/All Classes/Unit 2, Day 5")
        turnTheRunLoop()
        return asked
    }

    /// The question at Deploy as it opens: both later classes ticked.
    private func atDeployWithEveryClassTicked(
        _ made: AssistFixture.Made, _ workspace: WorkspaceModel
    ) async throws -> (window: NSWindow, sheet: NSWindow) {
        let day: TimeInterval = 24 * 60 * 60
        for (title, days) in [("Unit 2, Day 4", 2.0), ("Unit 2, Day 5", 5.0), ("Unit 2, Day 6", 8.0)] {
            try AssistFixture.write(
                page: title, publish: "true", date: CalendarDay.today(Date().addingTimeInterval(days * day)).text,
                body: "A class.", in: made.course
            )
        }
        let course: Course = try XCTUnwrap(workspace.courses.first)
        course.configuration.deployTarget = "local_folder"
        course.configuration.deployFolderPath = ownFolder.appendingPathComponent("site").path
        _ = try course.configuration.write(to: course.directoryURL.appendingPathComponent("course_config.json"))
        let page: TableHost = host(SectionDetailView(course: course, sectionNumber: 1).environment(workspace))
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(page.window)
        workspace.sectionVerbRequest = SectionVerbRequest(item: .deploy, courseCode: "ICS3U", sectionNumber: 1)
        let isAsked: Bool = await until { return page.window.attachedSheet != nil }
        XCTAssertTrue(isAsked, "Deploy did not ask about the later classes")
        let sheet: NSWindow = try XCTUnwrap(page.window.attachedSheet)
        return (window: page.window, sheet: sheet)
    }

    /// The alert over the question has `keys`; `leaving` closes both, and
    /// nothing was deployed, hidden or kept.
    private func theDeployWaitsThenIsCancelled(
        _ asked: (window: NSWindow, sheet: NSWindow), keys: [String: String], leaving: String,
        course: Course, putBack: () throws -> Void
    ) async throws {
        let isSaid: Bool = await until {
            guard let alert = asked.sheet.attachedSheet else {
                return false
            }
            return StoppedChangeAlertTests.keys(in: alert) == keys
        }
        XCTAssertTrue(isSaid, "nothing was said, and the deploy went ahead: \(trail)")
        XCTAssertFalse(trail.contains("asked about classes dated after"), "answered while the message is up: \(trail)")
        guard let alert = asked.sheet.attachedSheet else {
            return
        }
        try press(titled: leaving, in: alert)
        let isGone: Bool = await until { return asked.window.attachedSheet == nil }
        XCTAssertTrue(isGone, "\(leaving) left the question up")
        XCTAssertTrue(trail.contains("2 flagged, cancelled"), trail)
        try putBack()
        XCTAssertNil(
            ClassesDatedLater.KeptRecord.read(courseDirectory: course.directoryURL, section: 1),
            "a class was kept for a deploy that did not go ahead"
        )
    }

    /// The folder goes while the copy saved first is being made: the backup's
    /// own message, and the deploy waits. It went ahead: a folder that is not
    /// there shows no class.
    func testDeployStopsWhenTheFolderGoesDuringTheBackup() async throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        let workspace: WorkspaceModel = aWorkspace(on: made.root)
        let doing: Doing = Doing()
        let verbs: SectionVerbs = try XCTUnwrap(workspace.sectionVerbs())
        verbs.toolRunner.backUpACourse = { (_: Course, _: URL, _: BackupOccasion) in
            doing.putBack = try self.moveAway(made.root)
            throw CocoaError(.fileReadNoSuchFile)
        }
        let asked: (window: NSWindow, sheet: NSWindow) = try await atDeployWithAClassUnticked(made, workspace)
        try pressReturn(in: asked.sheet)
        try await theDeployWaitsThenIsCancelled(
            asked, keys: ["Cancel": "\u{1b}", "Try Again": "\r"], leaving: "Cancel", course: made.course,
            putBack: { try doing.putBack?() }
        )
    }

    /// The folder goes while the question is up: it cannot be found, with OK
    /// alone, and the deploy does not go ahead.
    func testDeployStopsWhenTheFolderHasGone() async throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        let workspace: WorkspaceModel = aWorkspace(on: made.root)
        let asked: (window: NSWindow, sheet: NSWindow) = try await atDeployWithAClassUnticked(made, workspace)
        let putBack: () throws -> Void = try moveAway(made.root)
        try pressReturn(in: asked.sheet)
        try await theDeployWaitsThenIsCancelled(
            asked, keys: ["OK": "\r"], leaving: "OK", course: made.course, putBack: putBack
        )
    }

    /// The same with every class left ticked, so nothing is hidden first:
    /// keeping the ticked classes made an empty folder where the working
    /// folder was, and the deploy went on into it.
    func testDeployWithEveryClassTickedDoesNotMakeTheFolderAnew() async throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        let workspace: WorkspaceModel = aWorkspace(on: made.root)
        let asked: (window: NSWindow, sheet: NSWindow) = try await atDeployWithEveryClassTicked(made, workspace)
        let putBack: () throws -> Void = try moveAway(made.root)
        try pressReturn(in: asked.sheet)
        try await theDeployWaitsThenIsCancelled(
            asked, keys: ["OK": "\r"], leaving: "OK", course: made.course,
            putBack: {
                XCTAssertFalse(FileManager.default.fileExists(atPath: made.root.path), "the folder was made anew")
                try putBack()
            }
        )
    }

    /// Try Again asks for the folder again, and says so again while its drive
    /// is still not connected.
    func testDeployWithEveryClassTickedAsksAgainAtTryAgain() async throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        let workspace: WorkspaceModel = aWorkspace(on: made.root)
        let asked: (window: NSWindow, sheet: NSWindow) = try await atDeployWithEveryClassTicked(made, workspace)
        let doing: Doing = Doing()
        workspace.lookForTheFolder = { (path: String) in
            doing.looks += 1
            return FolderThatIsAway(reason: .driveNotConnected, path: path)
        }
        try pressReturn(in: asked.sheet)
        let isSaid: Bool = await until { return asked.sheet.attachedSheet != nil }
        XCTAssertTrue(isSaid, "nothing was said: \(trail)")
        guard let first = asked.sheet.attachedSheet else {
            return
        }
        let looksBefore: Int = doing.looks
        try press(titled: "Try Again", in: first)
        let isSaidAgain: Bool = await until {
            guard let alert = asked.sheet.attachedSheet else {
                return false
            }
            return alert !== first && doing.looks > looksBefore
        }
        XCTAssertTrue(isSaidAgain, "Try Again said nothing, with the drive still away")
        try await theDeployWaitsThenIsCancelled(
            asked, keys: ["Cancel": "\u{1b}", "Try Again": "\r"], leaving: "Cancel", course: made.course,
            putBack: {}
        )
    }

    // MARK: - The section's functions

    /// Publish Pages and Hide Pages, in a folder that goes between the door
    /// and the reading of the pages: never that there is no page to list.
    func testAnEmptyListOfPagesIsNotSaidOfAFolderThatHasGone() async throws {
        for item in [SubjectMenuRules.Item.publishPages, SubjectMenuRules.Item.hidePages] {
            let made: AssistFixture.Made = try AssistFixture.makeRunner()
            let workspace: WorkspaceModel = aWorkspace(on: made.root)
            let doing: Doing = Doing()
            workspace.lookForTheFolder = { path in
                doing.looks += 1
                if doing.looks == 1 {
                    doing.putBack = try? self.moveAway(made.root)
                    return nil
                }
                return FolderThatIsAway.look(atPath: path)
            }
            let course: Course = try XCTUnwrap(workspace.courses.first)
            let page: TableHost = host(SectionDetailView(course: course, sectionNumber: 1).environment(workspace))
            workspace.sectionVerbRequest = SectionVerbRequest(item: item, courseCode: "ICS3U", sectionNumber: 1)
            let isAnswered: Bool = await until {
                return workspace.commandStoppedByTheFolder != nil || page.window.attachedSheet != nil
            }
            XCTAssertTrue(isAnswered, item.rawValue)
            XCTAssertNil(page.window.attachedSheet, "\(item.rawValue) said that there is no page")
            saysItCannotBeFound(workspace, made.root, item.rawValue)
        }
    }

    /// Rebuild Preview finds the folder gone while another sheet is on the
    /// window: said once that has gone, never while it is up.
    func testRebuildPreviewWaitsForTheSheetToGo() async throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        let workspace: WorkspaceModel = aWorkspace(on: made.root)
        let doing: Doing = Doing()
        workspace.lookForTheFolder = { path in
            doing.looks += 1
            if doing.looks == 1 {
                doing.putBack = try? self.moveAway(made.root)
                workspace.sheetIsUp = true
                return nil
            }
            return FolderThatIsAway.look(atPath: path)
        }
        let course: Course = try XCTUnwrap(workspace.courses.first)
        let previewRunner: ScriptRunner = ScriptRunner()
        previewRunner.isRunning = true
        defer {
            previewRunner.isRunning = false
        }
        let page: TableHost = host(
            SectionDetailView(course: course, sectionNumber: 1, previewRunner: previewRunner).environment(workspace)
        )
        workspace.sectionVerbRequest = SectionVerbRequest(item: .rebuildPreview, courseCode: "ICS3U", sectionNumber: 1)
        let isAsked: Bool = await until { return doing.looks == 1 }
        XCTAssertTrue(isAsked, "Rebuild Preview did not begin")
        _ = await until { return workspace.sectionVerbsIfMade != nil }
        await Task.yield()
        page.pump()
        XCTAssertNil(workspace.commandStoppedByTheFolder, "asked for while a sheet is on the window")

        workspace.sheetIsUp = false
        let isSaid: Bool = await until { return workspace.commandStoppedByTheFolder != nil }
        XCTAssertTrue(isSaid, "the message was lost")
        saysItCannotBeFound(workspace, made.root, "Rebuild Preview")
    }

    // MARK: - The hidden pages

    /// Dismiss, pressed: the answer could not be kept, so the line stays and
    /// the window says why.
    func testDismissKeepsTheLineAndSaysWhy() async throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        try "---\ntitle: Loops\npublishForSection1: false\n---\n\nText.\n".write(
            to: made.course.directoryURL.appendingPathComponent("Concepts/Loops.md"), atomically: true, encoding: .utf8
        )
        let row: [String: Any] = [
            "place": "Concepts/Loops", "title": "Loops", "group": "notReachedByAClass", "ticked": true,
            "why": "noClassToDateFrom", "linkedFrom": ["Concepts/Lists"],
        ]
        let offer: [String: Any] = ["version": 1, "course": "ICS3U", "section": 1, "buildId": "b1", "pages": [row]]
        let file: URL = LinksChecklistOffer.fileURL(courseDirectory: made.course.directoryURL, section: 1)
        try FileManager.default.createDirectory(at: file.deletingLastPathComponent(), withIntermediateDirectories: true)
        try JSONSerialization.data(withJSONObject: offer).write(to: file, options: .atomic)

        let workspace: WorkspaceModel = aWorkspace(on: made.root)
        let course: Course = try XCTUnwrap(workspace.courses.first)
        let page: TableHost = host(SectionDetailView(course: course, sectionNumber: 1).environment(workspace))
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(page.window)
        let lineShows: Bool = await until {
            return SectionProblems.shared.hiddenPagesCount(folder: made.root, courseCode: "ICS3U", sectionNumber: 1) == 1
        }
        XCTAssertTrue(lineShows, "no line to dismiss")
        _ = try moveAway(made.root)
        await press("hiddenPagesDismiss")
        _ = await until { return workspace.commandStoppedByTheFolder != nil }
        saysItCannotBeFound(workspace, made.root, "Dismiss")
        XCTAssertEqual(
            SectionProblems.shared.hiddenPagesCount(folder: made.root, courseCode: "ICS3U", sectionNumber: 1), 1
        )
        XCTAssertFalse(FileManager.default.fileExists(atPath: made.root.path), "the folder was made anew")
    }

    /// Publish stopped at a locked page, then by the folder: Try Again after
    /// both uses the copy the first press saved.
    func testPublishTriedAgainSavesNoSecondCopy() async throws {
        let testCase: [String: Any] = try LinksChecklistTests.publishCase("iv-e.")
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: .menu)
        let pages: [String: URL] = try LinksChecklistTests.layOut(testCase, made: made)
        let model: LinksChecklistSheetModel = LinksChecklistSheetModel(
            course: made.course, sectionNumber: 1, workspaceURL: made.root,
            offer: try LinksChecklistTests.offer(from: try XCTUnwrap(testCase["offer"] as? [[String: Any]])),
            answered: nil, occasion: .fromTheBand
        )
        model.ticked = ["Concepts/Glossary"]
        let doing: Doing = Doing()
        let copyMaker: @MainActor (Course, URL, BackupOccasion) async throws -> URL = LinksChecklistPublisher.copyMaker
        defer {
            LinksChecklistPublisher.copyMaker = copyMaker
        }
        LinksChecklistPublisher.copyMaker = { (course: Course, folder: URL, occasion: BackupOccasion) in
            doing.copies += 1
            return try await copyMaker(course, folder, occasion)
        }
        let page: String = try XCTUnwrap(pages["Glossary"]).path
        try FileManager.default.setAttributes([.immutable: true], ofItemAtPath: page)
        await model.publish()
        guard case .saveStopped = model.stage else {
            XCTFail("the locked page did not stop it: \(model.stage)")
            return
        }
        let putBack: () throws -> Void = try moveAway(made.root)
        await model.publish()
        XCTAssertEqual(model.stoppedChange?.paragraphs.first, "It can’t be found.")
        try putBack()
        try FileManager.default.setAttributes([.immutable: false], ofItemAtPath: page)
        await model.publish()
        guard case .done = model.stage else {
            XCTFail("Try Again did not publish: \(model.stage)")
            return
        }
        XCTAssertEqual(doing.copies, 1, "a second copy was saved")
    }

    // MARK: - The window

    /// The sidebar's −, pressed in the app's own window with the drive away:
    /// the window's alert, and again when Return tries again; then, with the
    /// drive back, Try Again removes the course.
    func testTryAgainInTheWindowGoesOnWithTheButtonPressed() async throws {
        let fixture: URL = try FixtureWorkspace.materialize()
        removeWhenTestEndsAfterTheWindowLetsGo(fixture)
        let workspace: WorkspaceModel = try XCTUnwrap(WorkspaceModel.windowModels.first, "the interface is not on screen")
        let ownLook: (String) -> FolderThatIsAway? = workspace.lookForTheFolder
        addTeardownBlock { @MainActor in
            workspace.leaveTheCommandTheFolderStopped()
            workspace.lookForTheFolder = ownLook
            workspace.selection = nil
        }
        let doing: Doing = Doing()
        workspace.lookForTheFolder = { path in
            if doing.isAway {
                return FolderThatIsAway(reason: .driveNotConnected, path: path)
            }
            return nil
        }
        workspace.chooseWorkspace(at: fixture)
        let code: String = try XCTUnwrap(workspace.teachingCourses.first).code
        workspace.selection = SidebarSelection.course(code)
        let window: NSWindow = try XCTUnwrap(workspace.window)
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(window)
        let isLive: Bool = await until { return AccessibilityInspector.isEnabled(identifier: "removeSelectedButton") }
        XCTAssertTrue(isLive, "− is not live")

        func courseIsThere() -> Bool {
            for course in workspace.courses where course.code == code {
                return true
            }
            return false
        }

        doing.isAway = true
        XCTAssertTrue(AccessibilityInspector.press(identifier: "removeSelectedButton"), "− could not be pressed")
        let isSaid: Bool = await until { return window.attachedSheet != nil }
        XCTAssertTrue(isSaid, "− said nothing")
        let first: NSWindow = try XCTUnwrap(window.attachedSheet)
        // The sheet is attached before SwiftUI has given its buttons their
        // keys, so the keys are waited for, as in the other alerts' tests.
        let keys: [String: String] = ["Cancel": "\u{1b}", "Try Again": "\r"]
        let hasItsKeys: Bool = await until { return StoppedChangeAlertTests.keys(in: first) == keys }
        XCTAssertTrue(hasItsKeys, "the keys are \(StoppedChangeAlertTests.keys(in: first))")
        let words: String = StoppedChangeAlertTests.words(in: first).joined(separator: "|")
        XCTAssertTrue(words.contains("“\(fixture.lastPathComponent)” could not be opened."), words)
        XCTAssertTrue(courseIsThere())

        let firstStop: StoppedChange? = workspace.commandStoppedByTheFolder
        try pressReturn(in: first)
        let isSaidAgain: Bool = await until {
            return window.attachedSheet != nil && workspace.commandStoppedByTheFolder != nil
                && workspace.commandStoppedByTheFolder != firstStop
        }
        XCTAssertTrue(isSaidAgain, "still away, and nothing said")
        XCTAssertTrue(courseIsThere())

        doing.isAway = false
        try press(titled: "Try Again", in: try XCTUnwrap(window.attachedSheet))
        let isRemoved: Bool = await until { return !courseIsThere() }
        XCTAssertTrue(isRemoved, "Try Again did not go on with −")
    }

    /// Set Up This Folder and Rename… on a folder, pressed in a folder that
    /// has gone: said, and nothing made where it was.
    func testOtherButtonsPressedSayTheFolderIsAway() async throws {
        let empty: URL = ownFolder.appendingPathComponent("Teaching", isDirectory: true)
        try FileManager.default.createDirectory(at: empty, withIntermediateDirectories: true)
        let picking: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        picking.workspaceURL = empty
        picking.reloadCourses(keepingUnsavedEdits: true)
        let picker: TableHost = host(WorkspacePickerView().environment(picking))
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(picker.window)
        _ = try moveAway(empty)
        await press("initializeFolderButton")
        _ = await until { return picking.commandStoppedByTheFolder != nil }
        saysItCannotBeFound(picking, empty, "Set Up This Folder")
        XCTAssertFalse(FileManager.default.fileExists(atPath: empty.path), "the folder was made anew")
        picker.window.title = "done"

        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        let workspace: WorkspaceModel = aWorkspace(on: made.root)
        let course: Course = try XCTUnwrap(workspace.courses.first)
        course.configuration.sharedFolders = ["Concepts"]
        // Tall enough for the form to draw every row.
        _ = host(CourseSettingsView(course: course).environment(workspace), size: NSSize(width: 900, height: 5000))
        _ = try moveAway(made.root)
        await press("rename-Concepts")
        _ = await until { return workspace.commandStoppedByTheFolder != nil }
        saysItCannotBeFound(workspace, made.root, "Rename…")
    }

    // MARK: - Undo

    /// The Edit menu over an Add Section step, in a window whose folder is
    /// away while `drives` says so; the move answers `seen.outcome`.
    private func theEditMenu(
        _ workspace: WorkspaceModel, _ made: (journal: UndoJournal, root: URL), seen: EditUndoSeen,
        drives: WorkingFolderDriveAwayTests.Drives
    ) async -> EditUndoCommandsModel {
        let root: URL = made.root
        workspace.workspaceURL = root
        workspace.lookForTheFolder = { path in
            if drives.isConnected(root.path) {
                return nil
            }
            return FolderThatIsAway(reason: .driveNotConnected, path: path)
        }
        let state: UndoMenuState = UndoMenuState(
            journal: made.journal,
            frontWindow: { UndoMenuFront(workingFolderPath: UndoMenuFront.canonicalFolderPath(of: root), courseCode: "TST1O") },
            holdsInThisCopy: { UndoHoldsInThisCopy.nothing },
            resolveRoot: { _ in
                if drives.isConnected(root.path) {
                    return root
                }
                return nil
            }
        )
        await state.refresh()
        return EditUndoCommandsModel(
            menuState: state,
            focus: { EditUndoFocus.nothing },
            move: { (direction: UndoDirection, _: UndoJudgedStep, _: UndoJournal) async -> UndoOutcome in
                return await MainActor.run {
                    seen.moves.append(direction)
                    return seen.outcome
                }
            },
            typing: { (_: UndoDirection) in },
            showCourse: { (course: String?, _: String?, _: WorkspaceModel?) in
                seen.coursesShown.append(course ?? "(none)")
            },
            say: { (sentence: String) in
                seen.said.append(sentence)
            },
            windowChosenIn: { return workspace }
        )
    }

    private func anAddSectionStep(named name: String) throws -> (journal: UndoJournal, root: URL) {
        let maker: UndoMenuAnswerTests = UndoMenuAnswerTests()
        maker.scratch = ownFolder
        return try maker.makeStep(
            action: "addSection", course: "TST1O", holds: "section", named: name, places: UndoMemoryPlaces()
        )
    }

    /// An Undo that needs no folder, or finds it through Open Recent, works
    /// with the window's folder away, and nothing is said.
    func testAnUndoThatCanBeMadeIsNotRefused() async throws {
        let seen: EditUndoSeen = EditUndoSeen()
        let drives: WorkingFolderDriveAwayTests.Drives = WorkingFolderDriveAwayTests.Drives()
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        let step: (journal: UndoJournal, root: URL) = try anAddSectionStep(named: "can-be-made")
        let menu: EditUndoCommandsModel = await theEditMenu(workspace, step, seen: seen, drives: drives)
        drives.set(step.root.path, away: true)
        await menu.choose(.backward)
        XCTAssertEqual(seen.moves, [.backward], "refused before it was tried")
        XCTAssertEqual(seen.coursesShown, ["TST1O"])
        XCTAssertNil(workspace.commandStoppedByTheFolder)
    }

    /// One that moved nothing says the folder is away; the menu is grey by
    /// then, and Try Again judges it afresh and is not dropped.
    func testUndoTriedAgainWaitsForTheMenu() async throws {
        let seen: EditUndoSeen = EditUndoSeen()
        let drives: WorkingFolderDriveAwayTests.Drives = WorkingFolderDriveAwayTests.Drives()
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        let step: (journal: UndoJournal, root: URL) = try anAddSectionStep(named: "tried-again")
        let menu: EditUndoCommandsModel = await theEditMenu(workspace, step, seen: seen, drives: drives)
        drives.set(step.root.path, away: true)
        seen.outcome = UndoOutcome.notAvailable
        await menu.choose(.backward)
        XCTAssertEqual(seen.moves, [.backward])
        XCTAssertEqual(workspace.commandStoppedByTheFolder?.paragraphs.first, "It is on a drive that isn’t connected.")
        XCTAssertFalse(menu.item(.backward).isEnabled, "the menu still offers it")

        drives.set(step.root.path, away: false)
        seen.outcome = UndoOutcome.undone(seq: 1)
        workspace.tryTheStoppedCommandAgain()
        let isMade: Bool = await until { return seen.moves.count == 2 }
        XCTAssertTrue(isMade, "Try Again was dropped")
    }
}
