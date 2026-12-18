import AppKit
import XCTest
@testable import QuartzTeachers

/// #899 M3 (ruling Round 24, Settings, 07:00): a change made in Plantoir's
/// Settings window while a working folder window is open is ONE step on the
/// list of the working folder frontmost when it is committed, read by M2's
/// own rule (`UndoMenuState.frontmost`: the topmost window with a folder
/// open, so with the Settings window in front, the folder window behind
/// it). The step carries that folder's `workingFolder` and no course or
/// section, and its title stays plain "Undo" (2026-12-12). Its Undo item is
/// greyed while the setting holds another value than the one the step left.
///
/// Two working folders, A and B, in the throwaway home, with the app's real
/// layout of lists, and a preferences store of the test's own.
@MainActor
final class UndoSettingsOnTheFrontFolderTests: XCTestCase {

    // MARK: - Stored properties

    var folders: [URL] = []

    var suiteName: String = ""

    var store: UserDefaults = UserDefaults.standard

    var previousStore: ProblemReportStore?

    var trailFolder: URL?

    // MARK: - Setting up

    override func setUp() async throws {
        UndoJournalLocation.folderOverride = nil
        removeTheNoFolderList()
        suiteName = "UndoSettingsOnTheFrontFolderTests-\(UUID().uuidString)"
        store = try XCTUnwrap(UserDefaults(suiteName: suiteName))
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        for folder in folders {
            if let list = UndoJournalLocation.existingJournal(forWorkingFolderAt: folder) {
                UndoFoldCache.forget(list.folderURL)
                try? FileManager.default.removeItem(at: list.folderURL)
            }
            try? FileManager.default.removeItem(at: folder)
        }
        folders = []
        removeTheNoFolderList()
        store.removePersistentDomain(forName: suiteName)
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

    var places: UndoAppPreferences {
        return UndoAppPreferences(store: .suite(name: suiteName))
    }

    /// A working folder with one course.
    func workingFolder(_ name: String) throws -> URL {
        let root: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("settings-front-folder-\(name)-\(UUID().uuidString)", isDirectory: true)
        folders.append(root)
        let section: URL = root.appendingPathComponent("courses/ICS3U/section1", isDirectory: true)
        try FileManager.default.createDirectory(at: section, withIntermediateDirectories: true)
        return root
    }

    /// A window that is never shown, as a window stands in
    /// `NSApp.orderedWindows`.
    func aWindow() -> NSWindow {
        let window: NSWindow = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 200, height: 100),
            styleMask: [.titled], backing: .buffered, defer: true
        )
        window.isReleasedWhenClosed = false
        return window
    }

    func folderWindow(_ window: NSWindow, on root: URL?) -> UndoMenuFolderWindow {
        let front: UndoMenuFront = UndoMenuFront(workingFolderPath: UndoMenuFront.canonicalFolderPath(of: root), courseCode: nil)
        return UndoMenuFolderWindow(window: window, front: front)
    }

    /// Settings over the test's store, with `windows` as the app's windows.
    func settings(_ windows: @escaping @MainActor () -> UndoMenuWindows) -> AppSettings {
        return AppSettings(store: .suite(name: suiteName), windows: windows)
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

    /// Every step on the folder's list, oldest first; none when it has no
    /// list.
    func steps(of root: URL) throws -> [UndoStep] {
        guard let list = UndoJournalLocation.existingJournal(forWorkingFolderAt: root) else {
            return []
        }
        return try steps(in: list)
    }

    func steps(in list: UndoJournal) throws -> [UndoStep] {
        if !FileManager.default.fileExists(atPath: list.folderURL.path) {
            return []
        }
        let fold: UndoFold = try list.read()
        var found: [UndoStep] = []
        for (_, record) in fold.records {
            found.append(record.step)
        }
        found.sort { (first: UndoStep, second: UndoStep) -> Bool in
            return first.seq < second.seq
        }
        return found
    }

    /// Asserts `step` is the one Settings change of `key`, on the folder at
    /// `root`, with no course and no section.
    func assertTheSettingsStep(_ step: UndoStep?, changes key: String, inFolder root: URL, file: StaticString = #filePath, line: UInt = #line) throws {
        let found: UndoStep = try XCTUnwrap(step, "no step", file: file, line: line)
        XCTAssertEqual(found.action?.key, AppSettings.changeSettingAction, file: file, line: line)
        let id: String = try XCTUnwrap(FolderIdentityFile.existingIdentifier(forWorkingFolder: root), file: file, line: line)
        XCTAssertEqual(found.workingFolder?.id.lowercased(), id.lowercased(), "the step names the front folder", file: file, line: line)
        XCTAssertNil(found.course, file: file, line: line)
        XCTAssertNil(found.section, file: file, line: line)
        XCTAssertEqual(found.ops.count, 1, file: file, line: line)
        XCTAssertEqual(found.ops.first?.target, "preference:" + key, file: file, line: line)
    }

    // MARK: - Tests

    /// (1) A in front, B behind: the change is a step on A's list, none on
    /// B's and none on the no-folder list. MUST FAIL with the step put on
    /// the first folder window found (the last-used folder) or on no folder.
    func testTheStepGoesOnTheFrontFoldersList() throws {
        let a: URL = try workingFolder("A")
        let b: URL = try workingFolder("B")
        let windowOfA: NSWindow = aWindow()
        let windowOfB: NSWindow = aWindow()
        let windows: UndoMenuWindows = UndoMenuWindows(
            ordered: [windowOfA, windowOfB],
            folderWindows: [folderWindow(windowOfB, on: b), folderWindow(windowOfA, on: a)]
        )
        let settings: AppSettings = settings({ windows })

        settings.asksBeforeStoppingADeploy = false

        let onA: [UndoStep] = try steps(of: a)
        XCTAssertEqual(onA.count, 1)
        try assertTheSettingsStep(onA.first, changes: AppSettings.asksBeforeStoppingADeployKey, inFolder: a)
        XCTAssertEqual(try steps(of: b).count, 0, "nothing on B's list")
        XCTAssertEqual(try steps(in: UndoJournalLocation.noFolderJournal()).count, 0, "nothing on the no-folder list")
        XCTAssertEqual(store.object(forKey: AppSettings.asksBeforeStoppingADeployKey) as? Bool, false)
    }

    /// (2) The Settings window in front of B's window: the change is a step
    /// on B's list. MUST FAIL with the window in front (the Settings window,
    /// the main window) read instead of the topmost folder window.
    func testTheSettingsWindowInFrontPutsTheStepOnTheFolderBehindIt() throws {
        let a: URL = try workingFolder("A")
        let b: URL = try workingFolder("B")
        let settingsWindow: NSWindow = aWindow()
        let windowOfA: NSWindow = aWindow()
        let windowOfB: NSWindow = aWindow()
        let windowWithNoFolder: NSWindow = aWindow()
        let windows: UndoMenuWindows = UndoMenuWindows(
            ordered: [settingsWindow, windowWithNoFolder, windowOfB, windowOfA],
            folderWindows: [
                folderWindow(windowWithNoFolder, on: nil),
                folderWindow(windowOfA, on: a),
                folderWindow(windowOfB, on: b)
            ]
        )
        let settings: AppSettings = settings({ windows })

        settings.previewOpensAt = .lastViewed

        let onB: [UndoStep] = try steps(of: b)
        XCTAssertEqual(onB.count, 1)
        try assertTheSettingsStep(onB.first, changes: AppSettings.previewOpensAtKey, inFolder: b)
        XCTAssertEqual(try steps(of: a).count, 0, "nothing on A's list")
    }

    /// The Account ID's commit is one step on the front folder's list too.
    func testTheAccountIDsCommitGoesOnTheFrontFoldersList() throws {
        let a: URL = try workingFolder("A")
        let windowOfA: NSWindow = aWindow()
        let windows: UndoMenuWindows = UndoMenuWindows(ordered: [windowOfA], folderWindows: [folderWindow(windowOfA, on: a)])
        let settings: AppSettings = settings({ windows })

        settings.cloudflareAccountID = "01"
        settings.cloudflareAccountID = "0123"
        settings.commitCloudflareAccountID()

        let onA: [UndoStep] = try steps(of: a)
        XCTAssertEqual(onA.count, 1)
        try assertTheSettingsStep(onA.first, changes: AppSettings.cloudflareAccountIDKey, inFolder: a)
    }

    /// (3) The same setting changed later with B in front: A's Undo item is
    /// greyed, still titled plain "Undo", since the setting no longer holds
    /// what A's step left. MUST FAIL with the preference not read when the
    /// menu judges a step.
    func testTheSameSettingChangedLaterFromBGreysAsUndo() async throws {
        let a: URL = try workingFolder("A")
        let b: URL = try workingFolder("B")
        let windowOfA: NSWindow = aWindow()
        let windowOfB: NSWindow = aWindow()
        let folderWindows: [UndoMenuFolderWindow] = [folderWindow(windowOfA, on: a), folderWindow(windowOfB, on: b)]
        var ordered: [NSWindow] = [windowOfA, windowOfB]
        let settings: AppSettings = settings({ UndoMenuWindows(ordered: ordered, folderWindows: folderWindows) })

        settings.asksBeforeStoppingAShare = false
        let listOfA: UndoJournal = try XCTUnwrap(UndoJournalLocation.existingJournal(forWorkingFolderAt: a))
        let before: UndoMenuJudgedAnswers = await UndoMenuReading.judgedAnswers(
            journal: listOfA, inThisCopy: UndoHoldsInThisCopy.nothing, resolveRoot: reach([a, b]), places: places
        )
        XCTAssertTrue(before.undo.isEnabled, "A's step can be undone while the setting holds what it left")

        ordered = [windowOfB, windowOfA]
        settings.asksBeforeStoppingAShare = true
        XCTAssertEqual(try steps(of: b).count, 1, "the later change is B's step")
        XCTAssertEqual(try steps(of: a).count, 1)

        let after: UndoMenuJudgedAnswers = await UndoMenuReading.judgedAnswers(
            journal: listOfA, inThisCopy: UndoHoldsInThisCopy.nothing, resolveRoot: reach([a, b]), places: places
        )
        XCTAssertFalse(after.undo.isEnabled, "A's Undo is greyed: the setting was changed since")
        XCTAssertEqual(after.undo.title, "Undo")
    }

    /// (4) Undo from a second window on A puts the value back, and Settings
    /// shows it without making a step of its own.
    func testAnUndoFromASecondWindowOnAPutsTheValueBackAndSettingsShowsIt() throws {
        let a: URL = try workingFolder("A")
        let firstWindow: NSWindow = aWindow()
        let secondWindow: NSWindow = aWindow()
        let folderWindows: [UndoMenuFolderWindow] = [folderWindow(firstWindow, on: a), folderWindow(secondWindow, on: a)]
        var ordered: [NSWindow] = [firstWindow, secondWindow]
        let settings: AppSettings = settings({ UndoMenuWindows(ordered: ordered, folderWindows: folderWindows) })

        settings.assistantAsksBeforeChanging = false
        XCTAssertEqual(store.object(forKey: AppSettings.assistantAsksBeforeChangingKey) as? Bool, false)

        // The second window on A comes to the front: the same folder, so
        // the same list.
        ordered = [secondWindow, firstWindow]
        let front: UndoMenuFront = UndoMenuState.frontmost(orderedWindows: ordered, folderWindows: folderWindows)
        let frontRoot: URL = URL(fileURLWithPath: try XCTUnwrap(front.workingFolderPath), isDirectory: true)
        let list: UndoJournal = try XCTUnwrap(UndoJournalLocation.existingJournal(forWorkingFolderAt: frontRoot))
        XCTAssertEqual(list.undoNewest(resolveRoot: reach([a]), places: places), .undone(seq: 1))

        XCTAssertNil(store.object(forKey: AppSettings.assistantAsksBeforeChangingKey), "the value is put back")
        XCTAssertTrue(settings.assistantAsksBeforeChanging, "Settings shows the Undo")
        XCTAssertEqual(try steps(of: a).count, 1, "showing the Undo makes no step")
    }

    /// (5) The item is titled plain "Undo", and the step's own folder names
    /// no course in brackets. MUST FAIL with the setting named in the title.
    func testTheTitleIsPlainUndo() async throws {
        let a: URL = try workingFolder("A")
        let windowOfA: NSWindow = aWindow()
        let windows: UndoMenuWindows = UndoMenuWindows(ordered: [windowOfA], folderWindows: [folderWindow(windowOfA, on: a)])
        let settings: AppSettings = settings({ windows })

        settings.obsidianFigureAddOns = .no

        let listOfA: UndoJournal = try XCTUnwrap(UndoJournalLocation.existingJournal(forWorkingFolderAt: a))
        let judged: UndoMenuJudgedAnswers = await UndoMenuReading.judgedAnswers(
            journal: listOfA, inThisCopy: UndoHoldsInThisCopy.nothing, resolveRoot: reach([a]), places: places
        )
        let shown: UndoMenuAnswers = judged.shown(front: UndoMenuFront(workingFolderPath: UndoMenuFront.canonicalFolderPath(of: a), courseCode: "ICS3U"))
        XCTAssertEqual(shown.undo, UndoMenuAnswer(isEnabled: true, title: "Undo"))
    }

    /// (6) The trail line of an undone or redone Settings change names the
    /// setting's key (CLAUDE.md rule 5; the review of M2, LOW). MUST FAIL
    /// with the line naming only the item's plain title.
    func testTheTrailLineOfAnUndoneSettingNamesItsKey() throws {
        let scratch: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("settings-front-folder-trail-" + UUID().uuidString, isDirectory: true)
        try FileManager.default.createDirectory(at: scratch, withIntermediateDirectories: true)
        trailFolder = scratch
        previousStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: scratch)

        let a: URL = try workingFolder("A")
        let windowOfA: NSWindow = aWindow()
        let windows: UndoMenuWindows = UndoMenuWindows(ordered: [windowOfA], folderWindows: [folderWindow(windowOfA, on: a)])
        let settings: AppSettings = settings({ windows })
        settings.asksBeforeStoppingADeploy = false

        let step: UndoStep = try XCTUnwrap(try steps(of: a).first)
        let undone: UndoMenuJudgedAnswer = UndoMenuJudgedAnswer.titled(.backward, of: step, isEnabled: true, resolveRoot: reach([a]))
        let redone: UndoMenuJudgedAnswer = UndoMenuJudgedAnswer.titled(.forward, of: step, isEnabled: true, resolveRoot: reach([a]))
        EditUndoCommandsModel.noteTheMove(undone)
        EditUndoCommandsModel.noteTheMove(redone)

        let trail: String = ActivityTrail.store.activityText(includingPrompts: false)
        var lines: [String] = []
        for line in trail.components(separatedBy: "\n") where line.contains("from the Edit menu") {
            lines.append(line)
        }
        XCTAssertEqual(lines.count, 2, trail)
        XCTAssertTrue(lines.first?.hasSuffix("Undo of the setting asksBeforeStoppingADeploy from the Edit menu") ?? false, trail)
        XCTAssertTrue(lines.last?.hasSuffix("Redo of the setting asksBeforeStoppingADeploy from the Edit menu") ?? false, trail)
    }

    /// The review of M3, LOW (carried by M5): the trail line of a refused
    /// Undo or Redo of a Settings change names the setting's key, as the
    /// line of a move does. MUST FAIL with the refused line naming only the
    /// item's plain title.
    func testTheTrailLineOfARefusedSettingNamesItsKey() throws {
        let scratch: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("settings-front-folder-refused-" + UUID().uuidString, isDirectory: true)
        try FileManager.default.createDirectory(at: scratch, withIntermediateDirectories: true)
        trailFolder = scratch
        previousStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: scratch)

        let a: URL = try workingFolder("A")
        let windowOfA: NSWindow = aWindow()
        let windows: UndoMenuWindows = UndoMenuWindows(ordered: [windowOfA], folderWindows: [folderWindow(windowOfA, on: a)])
        let settings: AppSettings = settings({ windows })
        settings.asksBeforeStoppingADeploy = false

        let step: UndoStep = try XCTUnwrap(try steps(of: a).first)
        let undone: UndoMenuJudgedAnswer = UndoMenuJudgedAnswer.titled(.backward, of: step, isEnabled: true, resolveRoot: reach([a]))
        EditUndoCommandsModel.noteTheRefusal(undone, reason: EditUndoWording.reasonNotTheNamedStep, clearedTheList: false)

        let trail: String = ActivityTrail.store.activityText(includingPrompts: false)
        var lines: [String] = []
        for line in trail.components(separatedBy: "\n") where line.contains("was refused") {
            lines.append(line)
        }
        XCTAssertEqual(lines.count, 1, trail)
        XCTAssertTrue(lines.first?.contains("Undo of the setting asksBeforeStoppingADeploy from the Edit menu was refused: ") ?? false, trail)
    }

    /// The review of M7, LOW 1 (carried by M3): a temporary list taken away
    /// once its change is made leaves nothing kept for it in this process.
    /// MUST FAIL with `removeIfItsOwn` not forgetting the list.
    func testATemporaryListTakenAwayLeavesNothingKept() throws {
        let list: UndoJournal = JournaledStep.listOfItsOwn()
        try FileManager.default.createDirectory(at: list.folderURL, withIntermediateDirectories: true)
        let op: UndoOp = UndoOp.external(target: "preference:aPreference", before: .string("before"), after: .string("after"))
        let draft: UndoOpsDraft = UndoContractKinds.draft(ops: [op], blobs: [], root: nil, action: "changeSetting")
        let memory: UndoMemoryPlaces = UndoMemoryPlaces()
        XCTAssertTrue(memory.write("preference:aPreference", .string("before")))
        XCTAssertEqual(JournaledWrite.perform(ops: draft, in: list, places: memory), .applied(seq: 1))
        _ = try list.read()
        XCTAssertTrue(UndoFoldCache.remembersAnything(of: list.folderURL), "the read is kept")

        JournaledStep.removeIfItsOwn(list, maker: UndoStepMaker.outsideAssistant("editPage"))

        XCTAssertFalse(FileManager.default.fileExists(atPath: list.folderURL.path))
        XCTAssertFalse(UndoFoldCache.remembersAnything(of: list.folderURL), "nothing kept for a list gone")
    }
}
