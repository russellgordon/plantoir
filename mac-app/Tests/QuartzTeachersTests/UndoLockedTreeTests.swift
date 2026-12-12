import XCTest
@testable import QuartzTeachers

/// U4c-4 of #899: a folder of locked files (a reference course, frozen with
/// the user-immutable flag on its files and never its folders) is taken out
/// whole.
///
/// - The flag is lifted only inside the folder already renamed to its
///   `-gone` name, once every change of the step has gone in, then the
///   folder is deleted: nothing of it is left behind.
/// - A step that is refused or set back leaves every flag as it was.
/// - Recovery finishing a delete that was cut short lifts the flags the same
///   way, and so does the delete of an earlier `-gone` leftover.
///
/// Every test clears every flag under its folders in `tearDown`, whatever
/// happened, so a failing run never leaves locked files behind.
@MainActor
final class UndoLockedTreeTests: XCTestCase {

    // MARK: - Stored properties

    var listFolder: URL = FileManager.default.temporaryDirectory

    var root: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore = ActivityTrail.store

    static let placePath: String = "courses/ICS3U"

    static let lockedPaths: [String] = ["section1/index.md", "Concepts/Loops.md"]

    // MARK: - Computed properties

    var coursesFolder: URL {
        return root.appendingPathComponent("courses", isDirectory: true)
    }

    var place: URL {
        return coursesFolder.appendingPathComponent("ICS3U", isDirectory: true)
    }

    var staged: URL {
        return coursesFolder.appendingPathComponent(".ICS3U.setup-staging", isDirectory: true)
    }

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        let unique: String = UUID().uuidString
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-locked-tree-list-\(unique)", isDirectory: true)
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-locked-tree-\(unique)", isDirectory: true)
        try FileManager.default.createDirectory(at: coursesFolder, withIntermediateDirectories: true)
        UndoJournalLocation.folderOverride = listFolder
        JournaledStep.modeOverride = .live
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent(".trail"))
    }

    override func tearDown() async throws {
        UndoKillPoints.hook = nil
        UndoKillPoints.fileInUseAtSwap = nil
        UndoJournalLocation.folderOverride = nil
        JournaledStep.modeOverride = nil
        ActivityTrail.store = previousTrail
        // Every flag this test set, on every path, before anything is removed.
        ReferenceLock.clearLock(at: root)
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - Helpers

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    /// Three files in two folders.
    func buildFiles(in folder: URL) throws -> [String: Data] {
        let files: [String: Data] = [
            "course_config.json": Data("{\"course_code\": \"ICS3U\"}\n".utf8),
            "section1/index.md": Data("# Section 1\n".utf8),
            "Concepts/Loops.md": Data("Loops repeat.\n".utf8),
        ]
        for (path, data) in files {
            let url: URL = folder.appendingPathComponent(path)
            try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
            try data.write(to: url)
        }
        return files
    }

    /// Locks two of the folder's files, as a reference course's are locked.
    func lockTwoFiles(in folder: URL) throws {
        for path in UndoLockedTreeTests.lockedPaths {
            let url: URL = folder.appendingPathComponent(path)
            try FileManager.default.setAttributes([.immutable: true], ofItemAtPath: url.path)
            XCTAssertTrue(ReferenceLock.isLocked(url), "\(path) did not lock")
        }
    }

    /// A tree taken in as one `createTree` (row 1), then two files locked.
    func takeInALockedTree() throws -> [String: Data] {
        let files: [String: Data] = try buildFiles(in: staged)
        let step: JournaledStep = JournaledStep(
            courseCode: "ICS3U", courseDirectory: place, section: nil,
            maker: UndoStepMaker.sheet("newCourse"), holds: "course"
        )
        try step.takeInTree(from: staged, at: place)
        try step.make()
        try lockTwoFiles(in: place)
        return files
    }

    /// Every file under a folder and its bytes, by its path inside.
    func filesInside(_ folder: URL) throws -> [String: Data] {
        var found: [String: Data] = [:]
        guard let walker = FileManager.default.enumerator(atPath: folder.path) else {
            return found
        }
        while let item = walker.nextObject() as? String {
            let url: URL = folder.appendingPathComponent(item)
            var isFolder: ObjCBool = false
            if FileManager.default.fileExists(atPath: url.path, isDirectory: &isFolder), !isFolder.boolValue {
                found[item] = try Data(contentsOf: url)
            }
        }
        return found
    }

    /// The `-gone` name a folder taken out under this label is deleted from.
    func goneURL(label: String) -> URL {
        return UndoSwap.goneURL(for: UndoSwap.besideURL(for: place, label: label, role: "orig"))
    }

    /// A take-out of the folder at its place, as an Undo of its
    /// `createTree` makes it.
    func takeOutTarget() throws -> UndoSwapTarget {
        let listingSha: String = try XCTUnwrap(UndoTreeReading.read(at: place).listingSha)
        return UndoSwapTarget(
            url: place, relativePath: UndoLockedTreeTests.placePath,
            change: .takeTree(listingSha: listingSha, rule: UndoTreeListing.Rule.forPlace(UndoLockedTreeTests.placePath))
        )
    }

    // MARK: - Taken out whole

    /// 1. Undo of a taken-in tree with two locked files leaves nothing at
    /// the place, and no `-orig` or `-gone` folder anywhere. MUST FAIL if the
    /// flags are not lifted before the delete.
    func testUndoTakesOutALockedTreeWhole() throws {
        _ = try takeInALockedTree()
        let workingRoot: URL = root

        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in workingRoot }), .undone(seq: 1))

        XCTAssertFalse(FileManager.default.fileExists(atPath: place.path), "Undo left the folder")
        XCTAssertFalse(UndoContractReplay.staysBeside(root), "Undo left a staged folder of locked files")
    }

    /// 2. A step that also changes a second file, whose swap is refused:
    /// the take-out is set back, the folder is back at its place, and both
    /// files still carry the flag. MUST FAIL if a flag is lifted anywhere
    /// but inside the `-gone` folder.
    func testARefusedStepLeavesEveryFlagAsItWas() throws {
        let files: [String: Data] = try buildFiles(in: place)
        try lockTwoFiles(in: place)
        let other: URL = coursesFolder.appendingPathComponent("notes.md")
        try Data("before\n".utf8).write(to: other)
        let targets: [UndoSwapTarget] = [
            try takeOutTarget(),
            UndoSwapTarget(
                url: other, relativePath: "courses/notes.md",
                expected: Data("before\n".utf8), replacement: Data("after\n".utf8)
            ),
        ]
        UndoKillPoints.fileInUseAtSwap = { index in index == 1 }

        let result: UndoSwapResult = UndoSwap.swap(targets, label: "4-undo")

        XCTAssertEqual(result, .refused(.fileIsInUse(path: "courses/notes.md")))
        XCTAssertEqual(try filesInside(place), files)
        for path in UndoLockedTreeTests.lockedPaths {
            XCTAssertTrue(ReferenceLock.isLocked(place.appendingPathComponent(path)), "\(path) lost its flag")
        }
        XCTAssertFalse(UndoContractReplay.staysBeside(root), "a refused step left a staged name")
    }

    /// 3. Stopped between the rename to `-gone` and the end of the delete,
    /// with locked files inside: recovery finishes the delete, and nothing
    /// is left. MUST FAIL if recovery's finish does not lift the flags.
    func testRecoveryFinishesTheDeleteOfALockedTree() throws {
        _ = try buildFiles(in: place)
        try lockTwoFiles(in: place)
        let target: UndoSwapTarget = try takeOutTarget()
        UndoKillPoints.hook = { point in
            return point == .whileDeletingAFolder
        }

        XCTAssertEqual(UndoSwap.swap([target], label: "4-undo"), .stoppedByATest)
        UndoKillPoints.hook = nil
        let gone: URL = goneURL(label: "4-undo")
        XCTAssertTrue(ReferenceLock.isLocked(gone.appendingPathComponent(UndoLockedTreeTests.lockedPaths[0])))

        XCTAssertTrue(UndoSwap.tidyLeftovers(label: "4-undo", beside: [place]))

        XCTAssertFalse(FileManager.default.fileExists(atPath: place.path))
        XCTAssertFalse(UndoContractReplay.staysBeside(root), "recovery left a folder of locked files")
    }

    /// 4. An earlier `-gone` leftover of locked files under the same label
    /// is deleted before the new rename, and the new folder goes too.
    func testAnEarlierLockedLeftoverIsDeletedFirst() throws {
        _ = try buildFiles(in: place)
        try lockTwoFiles(in: place)
        let leftover: URL = goneURL(label: "4-undo")
        _ = try buildFiles(in: leftover)
        try FileManager.default.setAttributes(
            [.immutable: true],
            ofItemAtPath: leftover.appendingPathComponent(UndoLockedTreeTests.lockedPaths[0]).path
        )
        let target: UndoSwapTarget = try takeOutTarget()

        XCTAssertEqual(UndoSwap.swap([target], label: "4-undo"), .swapped)

        XCTAssertFalse(FileManager.default.fileExists(atPath: place.path))
        XCTAssertFalse(UndoContractReplay.staysBeside(root), "a locked leftover or the new folder was left")
    }

    /// 5. Redo after test 1 makes the folder again from the list, byte for
    /// byte and unlocked, with nothing left beside it.
    func testRedoMakesTheFolderAgainUnlocked() throws {
        let files: [String: Data] = try takeInALockedTree()
        let workingRoot: URL = root
        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in workingRoot }), .undone(seq: 1))

        XCTAssertEqual(journal().redoNewest(resolveRoot: { _ in workingRoot }), .redone(seq: 1))

        XCTAssertEqual(try filesInside(place), files)
        for path in UndoLockedTreeTests.lockedPaths {
            XCTAssertFalse(ReferenceLock.isLocked(place.appendingPathComponent(path)), "\(path) came back locked")
        }
        XCTAssertFalse(UndoContractReplay.staysBeside(root), "Redo left a staged name")
    }
}
