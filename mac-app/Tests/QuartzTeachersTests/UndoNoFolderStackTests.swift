import AppKit
import XCTest
@testable import QuartzTeachers

/// #899 M5 (ruling Round 27 number 4: "When no working folder is opened the
/// undo stack must be maintained and usable. It can then be appended to the
/// next working folder opened."): a Settings change made with no working
/// folder window open is a step on the no-folder list (`undo/no-folder/`);
/// Edit ▸ Undo and Redo with no folder window act on it; when a working
/// folder is next opened in a window, every applied step of that list is
/// moved, in order, newest last, onto that folder's list, each with the
/// folder's `workingFolder` and the next number, so the no-folder list is
/// then empty and no step is in both or lost.
///
/// Working folders in the throwaway home, with the app's real layout of
/// lists, and a preferences store of the test's own.
@MainActor
final class UndoNoFolderStackTests: XCTestCase {

    // MARK: - Stored properties

    var folders: [URL] = []

    var suiteName: String = ""

    var store: UserDefaults = UserDefaults.standard

    var registeredModels: [WorkspaceModel] = []

    // MARK: - Setting up

    override func setUp() async throws {
        UndoJournalLocation.folderOverride = nil
        removeTheNoFolderList()
        suiteName = "UndoNoFolderStackTests-\(UUID().uuidString)"
        store = try XCTUnwrap(UserDefaults(suiteName: suiteName))
    }

    override func tearDown() async throws {
        UndoKillPoints.hook = nil
        UndoNoFolderHandOver.whenAFolderOpens = UndoNoFolderHandOver.offTheMainActorUnlessTesting
        for model in registeredModels {
            WorkspaceModel.unregisterWindowModel(model)
        }
        registeredModels = []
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
            .appendingPathComponent("no-folder-stack-\(name)-\(UUID().uuidString)", isDirectory: true)
        folders.append(root)
        let section: URL = root.appendingPathComponent("courses/ICS3U/section1", isDirectory: true)
        try FileManager.default.createDirectory(at: section, withIntermediateDirectories: true)
        return root
    }

    /// A window that is never shown.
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

    /// Settings with no folder window open (the Settings window alone).
    func settingsWithNoFolderOpen() -> AppSettings {
        let settingsWindow: NSWindow = aWindow()
        let windows: UndoMenuWindows = UndoMenuWindows(ordered: [settingsWindow], folderWindows: [])
        return settings({ windows })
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

    /// Every step of `list` that is on it (done or undone), oldest first.
    func stepsOnTheList(_ list: UndoJournal) throws -> [UndoStep] {
        if !FileManager.default.fileExists(atPath: list.folderURL.path) {
            return []
        }
        let fold: UndoFold = try list.read()
        var found: [UndoStep] = []
        for record in fold.stepsOnTheList {
            found.append(record.step)
        }
        return found
    }

    func stepsOnTheList(of root: URL) throws -> [UndoStep] {
        guard let list = UndoJournalLocation.existingJournal(forWorkingFolderAt: root) else {
            return []
        }
        return try stepsOnTheList(list)
    }

    /// A window's model, registered as an open window's is, that opens
    /// `root` the way a new window beside another does.
    func openInAWindow(_ root: URL) {
        let model: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        WorkspaceModel.registerWindowModel(model)
        registeredModels.append(model)
        model.adoptRestoredPath(root.path)
    }

    /// The hand-over made where it is asked for, so the test reads its
    /// result at once.
    func handOverAtOnce() {
        UndoNoFolderHandOver.whenAFolderOpens = { (root: URL) in
            _ = try? UndoNoFolderHandOver.handOver(toWorkingFolderAt: root)
        }
    }

    // MARK: - Tests

    /// (1) No folder window open: a setting changed is a step on the
    /// no-folder list, and Edit ▸ Undo (the list the menu reads with no
    /// folder in front) puts it back. MUST FAIL with no list kept.
    func testWithNoFolderOpenEditUndoPutsTheSettingBack() throws {
        let settings: AppSettings = settingsWithNoFolderOpen()

        settings.asksBeforeStoppingADeploy = false

        let list: UndoJournal = try XCTUnwrap(UndoMenuState.listOfFolder(nil))
        XCTAssertEqual(list.folderURL.standardizedFileURL, UndoJournalLocation.noFolderURL.standardizedFileURL)
        let onTheList: [UndoStep] = try stepsOnTheList(list)
        XCTAssertEqual(onTheList.count, 1)
        XCTAssertNil(onTheList.first?.workingFolder, "a no-folder step names no working folder")
        XCTAssertEqual(list.undoNewest(resolveRoot: reach([]), places: places), .undone(seq: 1))
        XCTAssertNil(store.object(forKey: AppSettings.asksBeforeStoppingADeployKey), "the value is put back")
        XCTAssertEqual(list.redoNewest(resolveRoot: reach([]), places: places), .redone(seq: 1))
        XCTAssertEqual(store.object(forKey: AppSettings.asksBeforeStoppingADeployKey) as? Bool, false)
    }

    /// (2) Then a folder is opened in a window: the step is that folder's
    /// newest, after the folder's own, and Undo from its window puts the
    /// setting back. MUST FAIL with the steps left behind on the no-folder
    /// list.
    func testTheFirstFolderOpenedTakesTheStepAsItsNewest() throws {
        handOverAtOnce()
        let a: URL = try workingFolder("A")
        let windowOfA: NSWindow = aWindow()
        let aInFront: UndoMenuWindows = UndoMenuWindows(ordered: [windowOfA], folderWindows: [folderWindow(windowOfA, on: a)])
        settings({ aInFront }).previewOpensAt = .lastViewed
        XCTAssertEqual(try stepsOnTheList(of: a).count, 1, "A's own step")

        let settings: AppSettings = settingsWithNoFolderOpen()
        settings.asksBeforeStoppingAShare = false
        settings.assistantAsksBeforeChanging = false

        openInAWindow(a)

        let onA: [UndoStep] = try stepsOnTheList(of: a)
        XCTAssertEqual(onA.count, 3)
        var targets: [String] = []
        var numbers: [Int] = []
        for step in onA {
            targets.append(step.ops.first?.target ?? "")
            numbers.append(step.seq)
        }
        XCTAssertEqual(targets, [
            "preference:" + AppSettings.previewOpensAtKey,
            "preference:" + AppSettings.asksBeforeStoppingAShareKey,
            "preference:" + AppSettings.assistantAsksBeforeChangingKey
        ], "in order, newest last")
        XCTAssertEqual(numbers, [1, 2, 3])
        let id: String = try XCTUnwrap(FolderIdentityFile.existingIdentifier(forWorkingFolder: a))
        XCTAssertEqual(onA.last?.workingFolder?.id.lowercased(), id.lowercased(), "rewritten with A's folder")
        XCTAssertNil(onA.last?.course)

        let listOfA: UndoJournal = try XCTUnwrap(UndoJournalLocation.existingJournal(forWorkingFolderAt: a))
        XCTAssertEqual(listOfA.undoNewest(resolveRoot: reach([a]), places: places), .undone(seq: 3))
        XCTAssertNil(store.object(forKey: AppSettings.assistantAsksBeforeChangingKey), "the value is put back")
        XCTAssertEqual(listOfA.undoNewest(resolveRoot: reach([a]), places: places), .undone(seq: 2))
        XCTAssertNil(store.object(forKey: AppSettings.asksBeforeStoppingAShareKey))
    }

    /// (3) The no-folder list is empty afterwards: nothing is in both.
    /// MUST FAIL with the steps copied, not moved.
    func testTheNoFolderListIsEmptyAfterTheHandOver() throws {
        handOverAtOnce()
        let a: URL = try workingFolder("A")
        let settings: AppSettings = settingsWithNoFolderOpen()
        settings.asksBeforeStoppingADeploy = false

        openInAWindow(a)

        XCTAssertEqual(try stepsOnTheList(UndoJournalLocation.noFolderJournal()).count, 0, "nothing left on the no-folder list")
        XCTAssertEqual(try stepsOnTheList(of: a).count, 1)
        let noFolderOffer: UndoOffer = try UndoJournalLocation.noFolderJournal().offer()
        XCTAssertEqual(noFolderOffer.undo, .nothing, "Edit ▸ Undo with no folder has nothing left")
    }

    /// (4) Killed between appending to the folder's list and clearing the
    /// no-folder list: the next hand-over passes over the step already
    /// there, so it is on the folder's list once. MUST FAIL with no
    /// `movedFrom` check.
    func testAHandOverKilledBeforeTheClearingLeavesTheStepOnce() throws {
        let a: URL = try workingFolder("A")
        let settings: AppSettings = settingsWithNoFolderOpen()
        settings.asksBeforeStoppingADeploy = false
        settings.asksBeforeStoppingAShare = false

        UndoKillPoints.hook = { (point: UndoKillPoint) -> Bool in
            return point == .afterTheHandOverAppended
        }
        XCTAssertThrowsError(try UndoNoFolderHandOver.handOver(toWorkingFolderAt: a))
        UndoKillPoints.hook = nil
        XCTAssertEqual(try stepsOnTheList(of: a).count, 2, "appended before the kill")
        XCTAssertEqual(try stepsOnTheList(UndoJournalLocation.noFolderJournal()).count, 2, "not yet cleared")

        XCTAssertEqual(try UndoNoFolderHandOver.handOver(toWorkingFolderAt: a), 0, "nothing appended again")

        let onA: [UndoStep] = try stepsOnTheList(of: a)
        XCTAssertEqual(onA.count, 2, "each step once")
        XCTAssertEqual(try stepsOnTheList(UndoJournalLocation.noFolderJournal()).count, 0, "cleared now")
    }

    /// (5) Two windows opening at launch, each on its own folder: the steps
    /// join the first folder opened only.
    func testTwoWindowsOpeningAtLaunchGiveTheStepsToOneFolderOnly() throws {
        handOverAtOnce()
        let a: URL = try workingFolder("A")
        let b: URL = try workingFolder("B")
        let settings: AppSettings = settingsWithNoFolderOpen()
        settings.asksBeforeStoppingADeploy = false

        openInAWindow(a)
        openInAWindow(b)

        XCTAssertEqual(try stepsOnTheList(of: a).count, 1, "the first folder opened takes it")
        XCTAssertEqual(try stepsOnTheList(of: b).count, 0, "the second has none of it")
        XCTAssertEqual(try stepsOnTheList(UndoJournalLocation.noFolderJournal()).count, 0)
    }

    /// An undone (Redo-only) no-folder step is not moved: dropped at the
    /// hand-over, as a new change drops Redo (the ORDER's set-aside line).
    func testAnUndoneNoFolderStepIsNotMoved() throws {
        handOverAtOnce()
        let a: URL = try workingFolder("A")
        let settings: AppSettings = settingsWithNoFolderOpen()
        settings.asksBeforeStoppingADeploy = false
        settings.asksBeforeStoppingAShare = false
        let noFolder: UndoJournal = UndoJournalLocation.noFolderJournal()
        XCTAssertEqual(noFolder.undoNewest(resolveRoot: reach([]), places: places), .undone(seq: 2))

        openInAWindow(a)

        let onA: [UndoStep] = try stepsOnTheList(of: a)
        XCTAssertEqual(onA.count, 1)
        XCTAssertEqual(onA.first?.ops.first?.target, "preference:" + AppSettings.asksBeforeStoppingADeployKey)
        XCTAssertEqual(try stepsOnTheList(noFolder).count, 0)
    }

    /// A folder opened with nothing on the no-folder list is not touched:
    /// no identifier is made for it, and no list.
    func testNothingToHandOverTouchesNothing() throws {
        handOverAtOnce()
        let a: URL = try workingFolder("A")

        openInAWindow(a)

        XCTAssertNil(FolderIdentityFile.existingIdentifier(forWorkingFolder: a))
    }
}
