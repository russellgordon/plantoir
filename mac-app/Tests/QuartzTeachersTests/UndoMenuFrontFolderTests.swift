import AppKit
import Observation
import XCTest
@testable import QuartzTeachers

/// What this copy holds now, as a test changes it: observed, so the menu
/// sees a hold let go as a refresh point (#899 M2, the sweep of tree 31,
/// item 2).
@MainActor
@Observable
final class UndoMenuHoldsSeen {

    // MARK: - Stored properties

    var holds: UndoHoldsInThisCopy = UndoHoldsInThisCopy.nothing
}

/// The built-in assistant's agent as a test drives it: observed, as
/// `AssistAgent.activity` is (#899 M4).
@MainActor
@Observable
final class UndoMenuAgentSeen {

    // MARK: - Stored properties

    var isBusy: Bool = true
}

/// #899 M2 (ruling Round 24): Edit ▸ Undo and Redo read the list of the
/// front window's working folder only, the front window being the topmost
/// window with a folder open, so with the Settings window in front, the
/// folder window behind it; with no folder window, the no-folder list. Two
/// working folders, A and B, in the throwaway home, with the app's real
/// layout of lists (`undo/folders/<folder id>/`).
@MainActor
final class UndoMenuFrontFolderTests: XCTestCase {

    // MARK: - Stored properties

    var folders: [URL] = []

    var previousStore: ProblemReportStore?

    var trailFolder: URL?

    // MARK: - Setting up

    override func setUp() async throws {
        UndoJournalLocation.folderOverride = nil
        removeTheNoFolderList()
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        CourseActivity.reset()
        for folder in folders {
            if let list = UndoJournalLocation.existingJournal(forWorkingFolderAt: folder) {
                UndoFoldCache.forget(list.folderURL)
                try? FileManager.default.removeItem(at: list.folderURL)
            }
            try? FileManager.default.removeItem(at: folder)
        }
        folders = []
        removeTheNoFolderList()
        if let previousStore {
            ActivityTrail.store = previousStore
        }
        previousStore = nil
        if let trailFolder {
            try? FileManager.default.removeItem(at: trailFolder)
        }
        trailFolder = nil
    }

    // MARK: - Helpers

    func removeTheNoFolderList() {
        UndoFoldCache.forget(UndoJournalLocation.noFolderURL)
        try? FileManager.default.removeItem(at: UndoJournalLocation.noFolderURL)
    }

    /// A working folder with the course `code` and one class page.
    func workingFolder(_ name: String, course code: String) throws -> (root: URL, page: URL) {
        let root: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("menu-front-folder-\(name)-\(UUID().uuidString)", isDirectory: true)
        folders.append(root)
        let classes: URL = root.appendingPathComponent("courses/\(code)/section1/All Classes", isDirectory: true)
        try FileManager.default.createDirectory(at: classes, withIntermediateDirectories: true)
        let page: URL = classes.appendingPathComponent("Unit 1, Day 1.md")
        try "---\ntitle: Unit 1, Day 1\npublish: false\n---\nOne.\n".write(to: page, atomically: true, encoding: .utf8)
        return (root: root, page: page)
    }

    /// One Publish Pages step of `code`, section 1, in the folder: the
    /// page's `publish` flipped.
    func makeAStep(on page: URL, in root: URL, course code: String) throws {
        let course: URL = root.appendingPathComponent("courses/\(code)", isDirectory: true)
        let step: JournaledStep = JournaledStep(
            courseCode: code, courseDirectory: course, section: 1, maker: UndoStepMaker.sheet("publishPages")
        )
        let text: String = try String(contentsOf: page, encoding: .utf8)
        var flipped: String = text.replacingOccurrences(of: "publish: false", with: "publish: true")
        if flipped == text {
            flipped = text.replacingOccurrences(of: "publish: true", with: "publish: false")
        }
        step.write(flipped, to: page)
        try step.make()
    }

    func front(_ root: URL?, course: String?) -> UndoMenuFront {
        return UndoMenuFront(workingFolderPath: UndoMenuFront.canonicalFolderPath(of: root), courseCode: course)
    }

    /// Each folder found where the test made it.
    func reach(_ roots: [URL]) -> @Sendable (UndoWorkingFolder) -> URL? {
        var byID: [String: URL] = [:]
        for root in roots {
            if let id = FolderIdentityFile.existingIdentifier(forWorkingFolder: root) {
                byID[id.lowercased()] = root
            }
        }
        let found: [String: URL] = byID
        return { (folder: UndoWorkingFolder) -> URL? in
            return found[folder.id.lowercased()]
        }
    }

    /// The menu with `seen` in front, reading each folder's own list.
    func aState(front seen: UndoMenuFrontSeen, roots: [URL], holds: UndoMenuHoldsSeen = UndoMenuHoldsSeen()) -> UndoMenuState {
        return UndoMenuState(
            frontWindow: { UndoMenuFront(workingFolderPath: UndoMenuFront.canonicalFolderPath(of: seen.folder), courseCode: seen.course) },
            holdsInThisCopy: { holds.holds },
            resolveRoot: reach(roots)
        )
    }

    /// A window that is never shown, as the Settings window or a folder
    /// window stands in `NSApp.orderedWindows`.
    func aWindow() -> NSWindow {
        let window: NSWindow = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 200, height: 100),
            styleMask: [.titled], backing: .buffered, defer: true
        )
        window.isReleasedWhenClosed = false
        return window
    }

    // MARK: - Tests

    /// (1) Windows on A and B, B in front: Undo names B's newest step though
    /// A's is newer. MUST FAIL with one list read for every folder.
    func testTheFrontFoldersListIsReadThoughAnotherFoldersStepIsNewer() async throws {
        let a = try workingFolder("A", course: "ICS3U")
        let b = try workingFolder("B", course: "ICS4U")
        try makeAStep(on: b.page, in: b.root, course: "ICS4U")
        try makeAStep(on: a.page, in: a.root, course: "ICS3U")

        let seen: UndoMenuFrontSeen = UndoMenuFrontSeen(folder: b.root, course: nil)
        let state: UndoMenuState = aState(front: seen, roots: [a.root, b.root])
        await state.refresh()
        XCTAssertEqual(state.answers.undo, UndoMenuAnswer(isEnabled: true, title: "Undo Publish Pages (ICS4U)"))

        seen.folder = a.root
        await state.refresh()
        XCTAssertEqual(state.answers.undo, UndoMenuAnswer(isEnabled: true, title: "Undo Publish Pages (ICS3U)"))
        let listOfA: UndoJournal = try XCTUnwrap(UndoJournalLocation.existingJournal(forWorkingFolderAt: a.root))
        XCTAssertEqual(state.judgedJournal?.folderURL.standardizedFileURL, listOfA.folderURL.standardizedFileURL)
    }

    /// Another folder brought to the front shows nothing of the first
    /// folder's list, even before the refresh its arrival asks for.
    func testAnotherFolderInFrontShowsNothingOfTheFirstFoldersList() async throws {
        let a = try workingFolder("A", course: "ICS3U")
        let b = try workingFolder("B", course: "ICS4U")
        try makeAStep(on: a.page, in: a.root, course: "ICS3U")
        let seen: UndoMenuFrontSeen = UndoMenuFrontSeen(folder: a.root, course: "ICS3U")
        let state: UndoMenuState = aState(front: seen, roots: [a.root, b.root])
        await state.refresh()
        XCTAssertEqual(state.answers.undo, UndoMenuAnswer(isEnabled: true, title: "Undo Publish Pages"))

        seen.folder = b.root
        XCTAssertEqual(state.answers.undo, UndoMenuAnswer(isEnabled: false, title: "Undo"))
        await state.refresh()
        XCTAssertEqual(state.answers.undo, UndoMenuAnswer(isEnabled: false, title: "Undo"))
    }

    /// (2) The Settings window in front of A's window: the front window is
    /// A's, the topmost with a folder open. MUST FAIL with the main window
    /// read (`isMainWindow`): the Settings window is main, or none is.
    func testTheSettingsWindowInFrontReadsTheFolderWindowBehindIt() {
        let settings: NSWindow = aWindow()
        let windowOfA: NSWindow = aWindow()
        let windowOfB: NSWindow = aWindow()
        let windowWithNoFolder: NSWindow = aWindow()
        let frontOfA: UndoMenuFront = UndoMenuFront(workingFolderPath: "/A", courseCode: "ICS3U")
        let frontOfB: UndoMenuFront = UndoMenuFront(workingFolderPath: "/B", courseCode: "ICS4U")
        let folderWindows: [UndoMenuFolderWindow] = [
            UndoMenuFolderWindow(window: windowOfB, front: frontOfB),
            UndoMenuFolderWindow(window: windowWithNoFolder, front: UndoMenuFront.noWindow),
            UndoMenuFolderWindow(window: windowOfA, front: frontOfA)
        ]
        let ordered: [NSWindow] = [settings, windowWithNoFolder, windowOfA, windowOfB]
        XCTAssertEqual(UndoMenuState.frontmost(orderedWindows: ordered, folderWindows: folderWindows), frontOfA)
        XCTAssertEqual(UndoMenuState.frontmost(orderedWindows: [settings], folderWindows: folderWindows), UndoMenuFront.noWindow)
    }

    /// (3) Two windows on A name the same step, and after an Undo from one
    /// the other names the next.
    func testTwoWindowsOnOneFolderNameTheSameStep() async throws {
        let a = try workingFolder("A", course: "ICS3U")
        try makeAStep(on: a.page, in: a.root, course: "ICS3U")
        try makeAStep(on: a.page, in: a.root, course: "ICS3U")
        let seen: UndoMenuFrontSeen = UndoMenuFrontSeen(folder: a.root, course: "ICS3U")
        let state: UndoMenuState = aState(front: seen, roots: [a.root])
        await state.refresh()
        let inTheFirstWindow: UndoMenuAnswers = state.answers
        // The second window on A comes to the front: the same folder.
        seen.course = "ICS3U"
        XCTAssertEqual(state.answers, inTheFirstWindow)
        XCTAssertEqual(state.answers.undo, UndoMenuAnswer(isEnabled: true, title: "Undo Publish Pages"))

        let journal: UndoJournal = try XCTUnwrap(state.judgedJournal)
        let moved: UndoOutcome = await UndoLeaseTaking.move(.backward, in: journal, named: UndoJudgedStep.numbered(2), resolveRoot: reach([a.root]))
        XCTAssertTrue(EditUndoCommandsModel.moved(moved), String(describing: moved))
        await state.refresh()
        XCTAssertEqual(state.answers.undo, UndoMenuAnswer(isEnabled: true, title: "Undo Publish Pages"))
        XCTAssertEqual(state.answers.redo, UndoMenuAnswer(isEnabled: true, title: "Redo Publish Pages"))
        XCTAssertEqual(state.judged.undo.seq, 1)
    }

    /// (4) No folder window: the no-folder list's step; with none, greyed
    /// plain "Undo" and "Redo". MUST FAIL with a folder's list read.
    func testNoFolderWindowReadsTheNoFolderList() async throws {
        let a = try workingFolder("A", course: "ICS3U")
        try makeAStep(on: a.page, in: a.root, course: "ICS3U")
        let seen: UndoMenuFrontSeen = UndoMenuFrontSeen(folder: nil, course: nil)
        let state: UndoMenuState = aState(front: seen, roots: [a.root])
        await state.refresh()
        XCTAssertEqual(state.answers.undo, UndoMenuAnswer(isEnabled: false, title: "Undo"))
        XCTAssertEqual(state.answers.redo, UndoMenuAnswer(isEnabled: false, title: "Redo"))
        XCTAssertEqual(state.judgedJournal?.folderURL.standardizedFileURL, UndoJournalLocation.noFolderURL.standardizedFileURL)

        // A step on the no-folder list (an app Settings change).
        let noFolder: UndoJournal = UndoJournalLocation.noFolderJournal()
        let places: UndoMemoryPlaces = UndoMemoryPlaces()
        XCTAssertTrue(places.write("preference:aPreference", .string("before")))
        let op: UndoOp = UndoOp.external(target: "preference:aPreference", before: .string("before"), after: .string("after"))
        let draft: UndoOpsDraft = UndoContractKinds.draft(ops: [op], blobs: [], root: nil, action: "changeSetting")
        XCTAssertEqual(JournaledWrite.perform(ops: draft, in: noFolder, places: places), .applied(seq: 1))
        await state.refresh()
        XCTAssertEqual(state.judged.undo.seq, 1, "the no-folder list's step is not the one judged")
        XCTAssertEqual(state.answers.undo.title, "Undo")
    }

    /// (5) "(ICS3U)" only for another course in the same folder: the front
    /// window's own course names none.
    func testTheCourseIsNamedOnlyForAnotherCourseOfTheSameFolder() async throws {
        let a = try workingFolder("A", course: "ICS3U")
        try makeAStep(on: a.page, in: a.root, course: "ICS3U")
        let seen: UndoMenuFrontSeen = UndoMenuFrontSeen(folder: a.root, course: "ICS4U")
        let state: UndoMenuState = aState(front: seen, roots: [a.root])
        await state.refresh()
        XCTAssertEqual(state.answers.undo, UndoMenuAnswer(isEnabled: true, title: "Undo Publish Pages (ICS3U)"))
        seen.course = "ICS3U"
        XCTAssertEqual(state.answers.undo, UndoMenuAnswer(isEnabled: true, title: "Undo Publish Pages"))
    }

    /// (6) A hold let go is a refresh point (the sweep of tree 31, item 2):
    /// Publish Pages during a preview, then Stop, and Undo comes back with
    /// no window switched, by an event, never a timer. MUST FAIL with the
    /// holds read only at the other refresh points.
    func testAHoldLetGoRedrawsTheMenu() async throws {
        let a = try workingFolder("A", course: "ICS3U")
        try makeAStep(on: a.page, in: a.root, course: "ICS3U")
        let holds: UndoMenuHoldsSeen = UndoMenuHoldsSeen()
        var held: UndoHoldsInThisCopy = UndoHoldsInThisCopy()
        held.add(a.root.path, "ICS3U", 1)
        holds.holds = held
        let seen: UndoMenuFrontSeen = UndoMenuFrontSeen(folder: a.root, course: "ICS3U")
        let state: UndoMenuState = aState(front: seen, roots: [a.root], holds: holds)
        await state.refresh()
        XCTAssertEqual(state.answers.undo, UndoMenuAnswer(isEnabled: false, title: "Undo Publish Pages"))

        let answered: XCTestExpectation = expectation(description: "answered once the hold is let go")
        answered.assertForOverFulfill = false
        state.answered = {
            if state.answers.undo.isEnabled {
                answered.fulfill()
            }
        }
        holds.holds = UndoHoldsInThisCopy.nothing
        await fulfillment(of: [answered], timeout: 30)
        XCTAssertEqual(state.answers.undo, UndoMenuAnswer(isEnabled: true, title: "Undo Publish Pages"))

        // And the other way round: a hold taken greys the item.
        let greyed: XCTestExpectation = expectation(description: "answered once a hold is taken")
        greyed.assertForOverFulfill = false
        state.answered = {
            if !state.answers.undo.isEnabled {
                greyed.fulfill()
            }
        }
        holds.holds = held
        await fulfillment(of: [greyed], timeout: 30)
    }

    /// The end of a turn of the built-in assistant that changed nothing
    /// redraws the menu, as a hold let go does (#899 M4, M2's set aside):
    /// the app's own reading of this copy's holds, the agent reported
    /// through `AssistActivity.reportWork`. MUST FAIL with the assistant's
    /// work read where Observation cannot see it.
    func testTheEndOfAnAssistantTurnRedrawsTheMenu() async throws {
        let a = try workingFolder("A", course: "ICS3U")
        try makeAStep(on: a.page, in: a.root, course: "ICS3U")
        let agent: UndoMenuAgentSeen = UndoMenuAgentSeen()
        AssistActivity.begin(folderPath: a.root.path, courseCode: "ICS3U", sectionNumber: 1)
        AssistActivity.reportWork(folderPath: a.root.path, courseCode: "ICS3U", sectionNumber: 1) { [weak agent] in
            return agent?.isBusy ?? false
        }
        defer {
            AssistActivity.end(folderPath: a.root.path, courseCode: "ICS3U", sectionNumber: 1)
        }
        let seen: UndoMenuFrontSeen = UndoMenuFrontSeen(folder: a.root, course: "ICS3U")
        let state: UndoMenuState = UndoMenuState(
            frontWindow: { UndoMenuFront(workingFolderPath: UndoMenuFront.canonicalFolderPath(of: seen.folder), courseCode: seen.course) },
            resolveRoot: reach([a.root])
        )
        await state.refresh()
        XCTAssertEqual(state.answers.undo, UndoMenuAnswer(isEnabled: false, title: "Undo Publish Pages"))

        let answered: XCTestExpectation = expectation(description: "answered once the turn ends")
        answered.assertForOverFulfill = false
        state.answered = {
            if state.answers.undo.isEnabled {
                answered.fulfill()
            }
        }
        agent.isBusy = false
        await fulfillment(of: [answered], timeout: 30)
        XCTAssertEqual(state.answers.undo, UndoMenuAnswer(isEnabled: true, title: "Undo Publish Pages"))
    }

    /// (9) Another working folder opened in a window is a refresh point:
    /// the menu then reads that folder's list. MUST FAIL with the point
    /// taken out of `refreshPoints`.
    func testAWindowsFolderChangingRefreshes() async throws {
        let a = try workingFolder("A", course: "ICS3U")
        let b = try workingFolder("B", course: "ICS4U")
        try makeAStep(on: b.page, in: b.root, course: "ICS4U")
        let seen: UndoMenuFrontSeen = UndoMenuFrontSeen(folder: a.root, course: "ICS3U")
        let state: UndoMenuState = aState(front: seen, roots: [a.root, b.root])
        await state.refresh()
        XCTAssertEqual(state.answers.undo, UndoMenuAnswer(isEnabled: false, title: "Undo"))
        let answered: XCTestExpectation = expectation(description: "answered for B")
        answered.assertForOverFulfill = false
        state.answered = {
            if state.answers.undo.isEnabled {
                answered.fulfill()
            }
        }
        state.startListening()
        defer {
            state.stopListening()
        }
        seen.folder = b.root
        UndoMenuReading.postFrontFolderChanged()
        await fulfillment(of: [answered], timeout: 30)
        XCTAssertEqual(state.answers.undo, UndoMenuAnswer(isEnabled: true, title: "Undo Publish Pages (ICS4U)"))
    }

    /// (7) A Rename Unit Word of the course holds it in this copy (the sweep
    /// of tree 31, item 5). MUST FAIL with the claim left out of `now()`.
    func testAUnitWordRenameHoldsItsCourse() throws {
        let a = try workingFolder("A", course: "ICS3U")
        let claim: CourseActivity.UnitWordRenameClaim = try XCTUnwrap(
            CourseActivity.beginUnitWordRename(folderPath: a.root.path, courseCode: "ICS3U")
        )
        let lease: UndoStepLease = UndoStepLease(folderPath: FolderIdentity.canonicalPath(a.root.path), courseCode: "ICS3U", section: 1)
        XCTAssertTrue(UndoLeaseCheck.isHeld(lease, inThisCopy: UndoHoldsInThisCopy.now()))
        CourseActivity.endUnitWordRename(claim)
        XCTAssertFalse(UndoLeaseCheck.isHeld(lease, inThisCopy: UndoHoldsInThisCopy.now()))
    }

    /// (8) A successful Undo and a successful Redo from the Edit menu each
    /// leave one line on the activity trail (CLAUDE.md rule 5): the step's
    /// name, its course and section, no page text. MUST FAIL with no line
    /// written by `choose`.
    func testASuccessfulUndoAndRedoEachLeaveOneTrailLine() async throws {
        let scratch: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("menu-front-folder-trail-" + UUID().uuidString, isDirectory: true)
        try FileManager.default.createDirectory(at: scratch, withIntermediateDirectories: true)
        trailFolder = scratch
        previousStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: scratch)

        let a = try workingFolder("A", course: "ICS3U")
        try makeAStep(on: a.page, in: a.root, course: "ICS3U")
        let seen: UndoMenuFrontSeen = UndoMenuFrontSeen(folder: a.root, course: "ICS3U")
        let state: UndoMenuState = aState(front: seen, roots: [a.root])
        await state.refresh()
        let roots: @Sendable (UndoWorkingFolder) -> URL? = reach([a.root])
        let model: EditUndoCommandsModel = EditUndoCommandsModel(
            menuState: state,
            focus: { EditUndoFocus.nothing },
            move: { (direction: UndoDirection, named: UndoJudgedStep, journal: UndoJournal) async -> UndoOutcome in
                return await UndoLeaseTaking.move(direction, in: journal, named: named, resolveRoot: roots)
            },
            typing: { (_: UndoDirection) in },
            showCourse: { (_: String?, _: String?, _: WorkspaceModel?) in },
            say: { (_: String) in }
        )
        await model.choose(.backward)
        await model.choose(.forward)
        let trail: String = ActivityTrail.store.activityText(includingPrompts: false)
        var lines: [String] = []
        for line in trail.components(separatedBy: "\n") where line.contains("from the Edit menu") {
            lines.append(line)
        }
        XCTAssertEqual(lines.count, 2, trail)
        XCTAssertTrue(lines.first?.hasSuffix("ICS3U/1 · Undo Publish Pages from the Edit menu") ?? false, trail)
        XCTAssertTrue(lines.last?.hasSuffix("ICS3U/1 · Redo Publish Pages from the Edit menu") ?? false, trail)
    }
}
