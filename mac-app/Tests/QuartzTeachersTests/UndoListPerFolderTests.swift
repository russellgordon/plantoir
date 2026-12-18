import XCTest
@testable import QuartzTeachers

/// Each working folder has its own Undo list on disk (#899 M1, ruling
/// Round 24): every step, Undo, Redo, pruning and clearing reads and writes
/// only the list of the step's own working folder, so a change in one
/// folder never cuts, bars, clears, prunes or waits for another's. Two
/// working folders, A and B, in the throwaway home, with the app's real
/// layout of lists (`undo/folders/<folder id>/`): no list is pointed
/// anywhere by the test.
@MainActor
final class UndoListPerFolderTests: XCTestCase {

    // MARK: - Stored properties

    var folders: [URL] = []

    // MARK: - Setting up

    override func setUp() async throws {
        UndoJournalLocation.folderOverride = nil
        UndoLaunchRecovery.forgetForATest()
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        UndoKillPoints.hook = nil
        UndoLaunchRecovery.forgetForATest()
        for folder in folders {
            if let list = UndoJournalLocation.existingJournal(forWorkingFolderAt: folder) {
                UndoFoldCache.forget(list.folderURL)
                try? FileManager.default.removeItem(at: list.folderURL)
            }
            try? FileManager.default.removeItem(at: folder)
        }
        folders = []
    }

    // MARK: - Helpers

    /// A working folder with one course and one class page.
    func workingFolder(_ name: String) throws -> (root: URL, page: URL) {
        let root: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("list-per-folder-\(name)-\(UUID().uuidString)", isDirectory: true)
        folders.append(root)
        let classes: URL = root.appendingPathComponent("courses/ICS3U/section1/All Classes", isDirectory: true)
        try FileManager.default.createDirectory(at: classes, withIntermediateDirectories: true)
        let page: URL = classes.appendingPathComponent("Unit 1, Day 1.md")
        try "---\ntitle: Unit 1, Day 1\npublish: false\n---\nOne.\n".write(to: page, atomically: true, encoding: .utf8)
        return (root: root, page: page)
    }

    /// One step in the folder: the page's `publish` flipped.
    func makeAStep(on page: URL, in root: URL) throws {
        let course: URL = root.appendingPathComponent("courses/ICS3U", isDirectory: true)
        let step: JournaledStep = JournaledStep(
            courseCode: "ICS3U", courseDirectory: course, section: 1, maker: UndoStepMaker.sheet("publishPages")
        )
        let text: String = try String(contentsOf: page, encoding: .utf8)
        var flipped: String = text.replacingOccurrences(of: "publish: false", with: "publish: true")
        if flipped == text {
            flipped = text.replacingOccurrences(of: "publish: true", with: "publish: false")
        }
        step.write(flipped, to: page)
        try step.make()
    }

    func list(of root: URL) throws -> UndoJournal {
        return try XCTUnwrap(UndoJournalLocation.existingJournal(forWorkingFolderAt: root), "the folder has no list")
    }

    func undo(in root: URL) throws -> UndoOutcome {
        return try list(of: root).undoNewest(resolveRoot: { (_: UndoWorkingFolder) -> URL? in
            return root
        })
    }

    func redo(in root: URL) throws -> UndoOutcome {
        return try list(of: root).redoNewest(resolveRoot: { (_: UndoWorkingFolder) -> URL? in
            return root
        })
    }

    func isUndone(_ outcome: UndoOutcome) -> Bool {
        if case .undone = outcome {
            return true
        }
        return false
    }

    func isRedone(_ outcome: UndoOutcome) -> Bool {
        if case .redone = outcome {
            return true
        }
        return false
    }

    // MARK: - Tests: where each list is

    /// Each folder's list is a whole list of its own, at
    /// `undo/folders/<its folder id>/`, never inside the working folder.
    func testEachWorkingFolderHasAWholeListOfItsOwnOutsideTheFolder() throws {
        let a = try workingFolder("A")
        let b = try workingFolder("B")
        try makeAStep(on: a.page, in: a.root)
        try makeAStep(on: b.page, in: b.root)

        let listA: UndoJournal = try list(of: a.root)
        let listB: UndoJournal = try list(of: b.root)
        XCTAssertNotEqual(listA.folderURL.standardizedFileURL, listB.folderURL.standardizedFileURL)
        let idA: String = try XCTUnwrap(FolderIdentityFile.existingIdentifier(forWorkingFolder: a.root))
        XCTAssertEqual(listA.folderURL.lastPathComponent, idA.lowercased())
        XCTAssertEqual(listA.folderURL.deletingLastPathComponent().standardizedFileURL, UndoJournalLocation.foldersURL.standardizedFileURL)
        XCTAssertFalse(listA.folderURL.path.hasPrefix(a.root.path), "the list is inside the working folder")
        XCTAssertEqual(try listA.read().stepsOnTheList.count, 1)
        XCTAssertEqual(try listB.read().stepsOnTheList.count, 1)
        XCTAssertNotEqual(try listA.computerID(), "", "the list has no computer-id of its own")
    }

    // MARK: - Tests: one folder never acts on another's list

    /// (1) Undo in A, then a step in B: A's Redo is still offered. MUST FAIL
    /// with one list for the app, where B's step cut A's redo branch.
    func testAStepInOneFolderLeavesAnotherFoldersRedo() throws {
        let a = try workingFolder("A")
        let b = try workingFolder("B")
        try makeAStep(on: a.page, in: a.root)
        XCTAssertTrue(isUndone(try undo(in: a.root)))

        try makeAStep(on: b.page, in: b.root)

        XCTAssertTrue(isRedone(try redo(in: a.root)), "B's step cut A's redo")
    }

    /// (2) An unreadable line in A's list does not bar Undo in B. MUST FAIL
    /// with one list, where the line above B's step bars it.
    func testAnUnreadableLineInOneFolderDoesNotBarAnother() throws {
        let a = try workingFolder("A")
        let b = try workingFolder("B")
        try makeAStep(on: a.page, in: a.root)
        try makeAStep(on: b.page, in: b.root)
        let listA: UndoJournal = try list(of: a.root)
        let newest: Int = try XCTUnwrap(try listA.segmentNumbers().last)
        let handle: FileHandle = try FileHandle(forWritingTo: listA.segmentURL(number: newest))
        try handle.seekToEnd()
        try handle.write(contentsOf: Data("not a line any version reads\n".utf8))
        try handle.close()
        UndoFoldCache.forget(listA.folderURL)

        XCTAssertTrue(isUndone(try undo(in: b.root)), "A's unreadable line barred B")
    }

    /// (3) A refused Undo that clears A's list leaves B's. MUST FAIL with
    /// one list, where the clearing took B's step too.
    func testARefusedUndoThatClearsOneFolderLeavesAnother() throws {
        let a = try workingFolder("A")
        let b = try workingFolder("B")
        try makeAStep(on: b.page, in: b.root)
        try makeAStep(on: a.page, in: a.root)
        try "---\ntitle: Unit 1, Day 1\n---\nEdited by hand.\n".write(to: a.page, atomically: true, encoding: .utf8)

        guard case .refused(_, let cleared) = try undo(in: a.root) else {
            return XCTFail("A's Undo over a hand edit was not refused")
        }
        XCTAssertTrue(cleared, "the refusal did not clear A's list")

        XCTAssertTrue(isUndone(try undo(in: b.root)), "clearing A's list took B's step")
    }

    /// (4) Fifty-one steps in B prune none of A's. MUST FAIL with one list,
    /// where A's step, the oldest, was pruned as the fifty-first.
    func testFiftyOneStepsInOneFolderPruneNoneOfAnother() throws {
        let a = try workingFolder("A")
        let b = try workingFolder("B")
        try makeAStep(on: a.page, in: a.root)
        for _ in 0...UndoSwitch.stepsKept {
            try makeAStep(on: b.page, in: b.root)
        }

        XCTAssertEqual(try list(of: b.root).read().stepsOnTheList.count, UndoSwitch.stepsKept)
        XCTAssertEqual(try list(of: a.root).read().stepsOnTheList.count, 1, "B's steps pushed A's off")
        XCTAssertTrue(isUndone(try undo(in: a.root)))
    }

    /// (5) A's list locked by another holder: a step in B is made at once.
    /// MUST FAIL with one lock for the app, where B waits two seconds and
    /// is refused as busy.
    func testAStepInOneFolderNeverWaitsForAnothersLock() throws {
        let a = try workingFolder("A")
        let b = try workingFolder("B")
        try makeAStep(on: a.page, in: a.root)
        let holder: UndoLock = try UndoLock.take(at: try list(of: a.root).lockFileURL, waitingAtMost: 1)
        defer {
            holder.release()
        }

        let started: Date = Date()
        XCTAssertNoThrow(try makeAStep(on: b.page, in: b.root), "B's step waited for A's lock")
        XCTAssertLessThan(Date().timeIntervalSince(started), UndoSwitch.lockWaitSeconds)
        XCTAssertEqual(try list(of: b.root).read().stepsOnTheList.count, 1)
    }

    // MARK: - Tests: launch recovery and a list long unused

    /// A step left in flight in `root` by a process that has gone: the page
    /// swapped, the step neither applied nor put back.
    func leaveAStepInFlight(on page: URL, in root: URL) throws -> UndoJournal {
        let relative: String = "courses/ICS3U/section1/All Classes/" + page.lastPathComponent
        let before: Data = try Data(contentsOf: page)
        let after: Data = Data(String(decoding: before, as: UTF8.self)
            .replacingOccurrences(of: "publish: false", with: "publish: true").utf8)
        let change: UndoFileChange = UndoFileChange(relativePath: relative, before: before, after: after)
        let draft: UndoStepDraft = UndoContractReplay.draft(changes: [change], root: root, action: "publishPages")
        let folder: URL = try UndoJournalLocation.standardJournal(forWorkingFolderAt: root).folderURL
        let dying: UndoJournal = UndoJournal(folderURL: folder, process: UndoContractReplay.goneProcess)
        UndoKillPoints.hook = { (point: UndoKillPoint) -> Bool in
            return point == .beforeApplied
        }
        let outcome: JournaledWriteOutcome = JournaledWrite.perform(draft, in: dying)
        UndoKillPoints.hook = nil
        XCTAssertEqual(outcome, .stoppedByATest)
        let nextLaunch: UndoJournal = UndoJournal(folderURL: folder, processIsAlive: { (process: UndoProcess) -> Bool in
            return process.pid != UndoContractReplay.goneProcess.pid
        })
        XCTAssertEqual(try nextLaunch.read().inFlight.count, 1, "the step is not in flight")
        return nextLaunch
    }

    /// (6) Launch recovery settles a dead process's step in each folder's
    /// list, and the app's launch finds every list. MUST FAIL with recovery
    /// over one list only.
    func testLaunchRecoverySettlesADeadStepInEachFoldersList() async throws {
        let a = try workingFolder("A")
        let b = try workingFolder("B")
        let listA: UndoJournal = try leaveAStepInFlight(on: a.page, in: a.root)
        let listB: UndoJournal = try leaveAStepInFlight(on: b.page, in: b.root)
        var found: Set<String> = []
        for list in UndoJournalLocation.everyList() {
            found.insert(list.folderURL.standardizedFileURL.path)
        }
        XCTAssertTrue(found.contains(listA.folderURL.standardizedFileURL.path), "the launch does not find A's list")
        XCTAssertTrue(found.contains(listB.folderURL.standardizedFileURL.path), "the launch does not find B's list")

        let roots: [String: URL] = [
            try XCTUnwrap(FolderIdentityFile.existingIdentifier(forWorkingFolder: a.root)).lowercased(): a.root,
            try XCTUnwrap(FolderIdentityFile.existingIdentifier(forWorkingFolder: b.root)).lowercased(): b.root
        ]
        await UndoLaunchRecovery.start(journals: [listA, listB], resolveRoot: { (folder: UndoWorkingFolder) -> URL? in
            return roots[folder.id.lowercased()]
        }).value

        XCTAssertEqual(try listA.read().inFlight.count, 0, "A's step is still in flight")
        XCTAssertEqual(try listB.read().inFlight.count, 0, "B's step is still in flight")
    }

    /// (7) A list that keeps no step and was last written more than sixty
    /// days ago is removed whole; one written fifty-nine days ago, and one
    /// that keeps a step however old, stay. MUST FAIL with no removal (the
    /// empty list stays for ever) or with removal by age alone (the list
    /// with a step goes).
    func testAListLongUnusedIsRemovedAndAListInUseStays() throws {
        let a = try workingFolder("A")
        let b = try workingFolder("B")
        let c = try workingFolder("C")
        try makeAStep(on: b.page, in: b.root)
        let emptyA: UndoJournal = try UndoJournalLocation.standardJournal(forWorkingFolderAt: a.root)
        let emptyC: UndoJournal = try UndoJournalLocation.standardJournal(forWorkingFolderAt: c.root)
        _ = try emptyA.computerID()
        _ = try emptyC.computerID()
        let sixtyOneDaysOn: Date = Date().addingTimeInterval(61 * 86_400)
        let fiftyNineDaysOn: Date = Date().addingTimeInterval(59 * 86_400)
        let laterA: UndoJournal = UndoJournal(folderURL: emptyA.folderURL, now: { sixtyOneDaysOn })
        let laterB: UndoJournal = UndoJournal(folderURL: try list(of: b.root).folderURL, now: { sixtyOneDaysOn })
        let laterC: UndoJournal = UndoJournal(folderURL: emptyC.folderURL, now: { fiftyNineDaysOn })

        XCTAssertEqual(UndoListsLongUnused.removeEach(of: [laterA, laterB, laterC]), 1)

        XCTAssertFalse(FileManager.default.fileExists(atPath: emptyA.folderURL.path), "the empty list was kept")
        XCTAssertTrue(FileManager.default.fileExists(atPath: laterB.folderURL.path), "a list with a step was removed")
        XCTAssertTrue(FileManager.default.fileExists(atPath: emptyC.folderURL.path), "a list used 59 days ago was removed")
    }

    // MARK: - Tests: a step belongs to one folder

    /// (8) A draft naming a path outside its working folder (climbing out
    /// with `..`, or from the top of the disk) is refused before anything
    /// is written. MUST FAIL without the guard in `JournaledWrite.begin`.
    func testADraftNamingTwoWorkingFoldersIsRefused() throws {
        let a = try workingFolder("A")
        let b = try workingFolder("B")
        let outside: String = "../" + b.root.lastPathComponent + "/courses/ICS3U/course_config.json"
        let fromTheTop: String = b.root.appendingPathComponent("courses/ICS3U/course_config.json").path
        let journal: UndoJournal = try UndoJournalLocation.standardJournal(forWorkingFolderAt: a.root)
        for path in [outside, fromTheTop] {
            let draft: UndoStepDraft = UndoStepDraft(
                action: UndoAction(key: "saveCourseSettings", arguments: [:]),
                madeBy: "menu",
                workingFolderURL: a.root,
                workingFolderPath: FolderIdentity.canonicalPath(a.root.path),
                course: "ICS3U",
                section: nil,
                actionClass: "A",
                holds: "course",
                changes: [],
                recomputes: []
            )
            let op: UndoOp = UndoOp.editJSON(path: path, keyPath: ["courseName"], before: .string("A"), after: .string("B"))
            XCTAssertThrowsError(try JournaledWrite.begin(draft, ops: [op], in: journal)) { error in
                XCTAssertEqual(error as? UndoJournalError, UndoJournalError.namesTwoWorkingFolders, path)
            }
        }
        XCTAssertEqual(try journal.read().highestSeq, 0, "a begin was written")
    }

    // MARK: - Tests: the list's place is read from any thread

    /// The app's own Undo menu reads where the list is off the main actor
    /// while a test sets `folderOverride` on it (the 2026-12-17 gate's two
    /// crashes, in `noFolderURL` and `UndoFoldCache.read`). Every read
    /// gets a whole place. MUST FAIL (the test process crashes) with the
    /// override unguarded.
    func testTheListsPlaceIsReadWholeWhileATestChangesIt() async {
        let timesRead: Int = 200_000
        let reader: Task<Int, Never> = Task.detached {
            var wholePlacesRead: Int = 0
            for _ in 0..<timesRead {
                let place: URL = UndoJournalLocation.noFolderURL
                if !place.path.isEmpty {
                    wholePlacesRead += 1
                }
            }
            return wholePlacesRead
        }
        let base: URL = FileManager.default.temporaryDirectory
        for index in 0..<timesRead {
            if index % 2 == 0 {
                UndoJournalLocation.folderOverride = base.appendingPathComponent("override-\(index)", isDirectory: true)
            } else {
                UndoJournalLocation.folderOverride = nil
            }
        }
        let wholePlacesRead: Int = await reader.value
        XCTAssertEqual(wholePlacesRead, timesRead)
    }
}

/// The one list of a test that points every list at one place
/// (`UndoJournalLocation.folderOverride`): tests of one working folder.
extension UndoJournalLocation {

    // MARK: - Functions

    static func theOneListOfATest() -> UndoJournal {
        return UndoJournal(folderURL: UndoJournalLocation.folderOverride ?? UndoJournalLocation.noFolderURL)
    }
}
