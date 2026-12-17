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
}

/// The one list of a test that points every list at one place
/// (`UndoJournalLocation.folderOverride`): tests of one working folder.
extension UndoJournalLocation {

    // MARK: - Functions

    static func theOneListOfATest() -> UndoJournal {
        return UndoJournal(folderURL: UndoJournalLocation.folderOverride ?? UndoJournalLocation.noFolderURL)
    }
}
