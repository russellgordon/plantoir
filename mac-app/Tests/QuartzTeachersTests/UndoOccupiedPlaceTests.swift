import XCTest
@testable import QuartzTeachers

/// Undo or Redo is about to put something at a place, and another program
/// has just put a file or a folder there (Russell's ruling 54 of Round 43:
/// "Changed since", clear the list; `undo.rule.stagedThenSwapped`). Nothing
/// is replaced, the answer is "changed since" and never "in use", and the
/// list goes as for every change made behind Plantoir's back: an Undo clears
/// it, a Redo drops what could be redone. A file a program holds is still
/// "in use", and keeps the list. Real files throughout; the other program
/// writes just before the one rename.
/// (vm-tools/guest/mac-batch-M-mustfail.json)
final class UndoOccupiedPlaceTests: XCTestCase {

    // MARK: - Stored properties

    var parent: URL = FileManager.default.temporaryDirectory

    let section: String = "courses/TST1O/section1/"

    let theirs: String = "Someone else's.\n"

    // MARK: - Setting up

    override func setUpWithError() throws {
        parent = FileManager.default.temporaryDirectory
            .appendingPathComponent("occupied-place-" + UUID().uuidString, isDirectory: true)
        try FileManager.default.createDirectory(at: parent, withIntermediateDirectories: true)
    }

    override func tearDownWithError() throws {
        UndoKillPoints.exclusiveRenameFails = nil
        try? FileManager.default.removeItem(at: parent)
    }

    // MARK: - Tests: the four places

    func testAFolderMovedBackToATakenPlaceIsChangedSince() throws {
        let made: MadeStep = try moveAFolder()
        anotherProgramWrites(at: section + "Unit 2", in: made.root)
        let outcome: UndoOutcome = undo(made)
        try assertAnUndoSaidChangedSince(outcome, naming: section + "Unit 3", made)
        XCTAssertEqual(text(at: section + "Unit 2", in: made.root), theirs)
        XCTAssertEqual(text(at: section + "Unit 3/index.md", in: made.root), "# Unit 2\n")
    }

    func testARemovedFolderMadeAgainAtATakenPlaceIsChangedSince() throws {
        let made: MadeStep = try removeAFolder()
        anotherProgramWrites(at: section + "Unit 2", in: made.root)
        let outcome: UndoOutcome = undo(made)
        try assertAnUndoSaidChangedSince(outcome, naming: section + "Unit 2", made)
        XCTAssertEqual(text(at: section + "Unit 2", in: made.root), theirs)
    }

    func testAFolderTakenInAtATakenPlaceIsChangedSince() throws {
        let root: URL = try UndoContractReplay.scratch(under: parent, named: "taken-in").root
        let staged: URL = root.appendingPathComponent("staging/Unit 2", isDirectory: true)
        try UndoContractReplay.write("# Unit 2\n", to: "staging/Unit 2/index.md", in: root)
        try FileManager.default.createDirectory(at: root.appendingPathComponent(section), withIntermediateDirectories: true)
        let listingSha: String = try XCTUnwrap(UndoTreeReading.read(at: staged, rule: .everyItem).listingSha)
        let takenIn: UndoSwapTarget = UndoSwapTarget(
            url: root.appendingPathComponent(section + "Unit 2", isDirectory: true), relativePath: section + "Unit 2",
            change: .takeInTree(from: staged, listingSha: listingSha, rule: .everyItem)
        )
        anotherProgramWrites(at: section + "Unit 2", in: root)
        let result: UndoSwapResult = UndoSwap.swap([takenIn], label: "1-undo", root: root)
        XCTAssertEqual(result, .refused(.changedSince(firstPath: section + "Unit 2", others: 0)))
        XCTAssertEqual(text(at: section + "Unit 2", in: root), theirs)
        XCTAssertEqual(text(at: "staging/Unit 2/index.md", in: root), "# Unit 2\n")
    }

    func testAFileBackFromTheTrashAtATakenPlaceIsChangedSince() throws {
        let place: String = section + "Sketch.txt"
        let root: URL = try UndoContractReplay.scratch(under: parent, named: "trash").root
        try UndoContractReplay.write("Mine.\n", to: "Trash/Sketch.txt", in: root)
        try FileManager.default.createDirectory(at: root.appendingPathComponent(section), withIntermediateDirectories: true)
        let inTheTrash: String = root.appendingPathComponent("Trash/Sketch.txt").path
        guard case .file(let identity) = UndoFileIdentity.read(atPath: inTheTrash) else {
            return XCTFail("the file in the Trash has no identity")
        }
        let op: UndoOp = UndoOp.trash(path: place, resultingPath: inTheTrash, identity: identity)
        let back: UndoSwapTarget = UndoSwapTarget(
            url: root.appendingPathComponent(place), relativePath: place,
            change: .trashRename(from: inTheTrash, op: op, makesItsFolder: true)
        )
        anotherProgramWrites(at: place, in: root)
        let result: UndoSwapResult = UndoSwap.swap([back], label: "1-undo", root: root)
        XCTAssertEqual(result, .refused(.changedSince(firstPath: place, others: 0)))
        XCTAssertEqual(text(at: place, in: root), theirs)
        XCTAssertEqual(text(at: "Trash/Sketch.txt", in: root), "Mine.\n")
    }

    // MARK: - Tests: a Redo, and what is not a change since

    func testARedoToATakenPlaceDropsOnlyWhatCouldBeRedone() throws {
        let made: MadeStep = try moveAFolder()
        guard case .undone = undo(made) else {
            return XCTFail("the move was not undone")
        }
        anotherProgramWrites(at: section + "Unit 3", in: made.root)
        let outcome: UndoOutcome = made.journal.redoNewest(resolveRoot: { _ in made.root })
        XCTAssertEqual(outcome, .refused(.changedSince(firstPath: section + "Unit 2", others: 0), clearedTheList: false))
        XCTAssertEqual(text(at: section + "Unit 3", in: made.root), theirs)
        XCTAssertEqual(made.journal.redoNewest(resolveRoot: { _ in made.root }), .nothingToRedo)
    }

    func testAFolderAProgramHoldsIsStillInUseAndKeepsTheList() throws {
        let made: MadeStep = try moveAFolder()
        UndoKillPoints.exclusiveRenameFails = { _, _ in
            return EBUSY
        }
        XCTAssertEqual(undo(made), .refused(.fileIsInUse(path: section + "Unit 3"), clearedTheList: false))
        UndoKillPoints.exclusiveRenameFails = nil
        XCTAssertEqual(undo(made), .undone(seq: 1))
    }

    /// Setting a folder aside takes a name of Plantoir's own: one that is
    /// taken says nothing about the teacher's folder.
    func testPlantoirsOwnHiddenNameTakenIsNotAChangeSince() throws {
        let made: MadeStep = try makeAFolder()
        UndoKillPoints.exclusiveRenameFails = { _, to in
            return to.hasSuffix("-orig") ? EEXIST : nil
        }
        XCTAssertEqual(undo(made), .refused(.fileIsInUse(path: section + "Unit 2"), clearedTheList: false))
        UndoKillPoints.exclusiveRenameFails = nil
        XCTAssertEqual(undo(made), .undone(seq: 1))
    }

    // MARK: - Functions

    struct MadeStep {

        // MARK: - Stored properties

        let root: URL

        let journal: UndoJournal
    }

    func undo(_ made: MadeStep) -> UndoOutcome {
        return made.journal.undoNewest(resolveRoot: { _ in made.root })
    }

    func text(at place: String, in root: URL) -> String? {
        return try? String(contentsOf: root.appendingPathComponent(place), encoding: .utf8)
    }

    /// Another program writes a file at `place` just before the rename there.
    func anotherProgramWrites(at place: String, in root: URL) {
        let full: URL = root.appendingPathComponent(place)
        let bytes: Data = Data(theirs.utf8)
        UndoKillPoints.exclusiveRenameFails = { _, to in
            if to.hasSuffix("/" + place) && !FileManager.default.fileExists(atPath: full.path) {
                try? bytes.write(to: full)
            }
            return nil
        }
    }

    func assertAnUndoSaidChangedSince(
        _ outcome: UndoOutcome, naming place: String, _ made: MadeStep, file: StaticString = #filePath, line: UInt = #line
    ) throws {
        XCTAssertEqual(outcome, .refused(.changedSince(firstPath: place, others: 0), clearedTheList: true), file: file, line: line)
        XCTAssertEqual(undo(made), .nothingToUndo, "the list was not cleared", file: file, line: line)
    }

    func perform(_ ops: [UndoOp], blobs: [Data], root: URL, journal: UndoJournal) throws -> MadeStep {
        let draft: UndoOpsDraft = UndoContractKinds.draft(ops: ops, blobs: blobs, root: root, action: "insertClass")
        let outcome = JournaledWrite.perform(ops: draft, in: journal, places: UndoMemoryPlaces())
        XCTAssertNotNil(try journal.read().records[1], "\(outcome)")
        return MadeStep(root: root, journal: journal)
    }

    func listingOfUnit2() -> (listing: UndoTreeListing, page: Data) {
        let page: Data = Data("# Unit 2\n".utf8)
        let file: UndoTreeListing.File = UndoTreeListing.File(path: "index.md", sha: UndoHash.sha256(of: page))
        return (UndoTreeListing(folders: [], files: [file], links: []), page)
    }

    func moveAFolder() throws -> MadeStep {
        let place: (root: URL, journalFolder: URL) = try UndoContractReplay.scratch(under: parent, named: "moved")
        try UndoContractReplay.write("# Unit 2\n", to: section + "Unit 2/index.md", in: place.root)
        let folder: URL = place.root.appendingPathComponent(section + "Unit 2")
        let sha: String = try XCTUnwrap(
            UndoTreeReading.read(at: folder, rule: UndoTreeListing.Rule.forPlace(section + "Unit 2")).listingSha
        )
        let op: UndoOp = UndoOp.moveFolder(from: section + "Unit 2", to: section + "Unit 3", listingSha: sha)
        return try perform([op], blobs: [], root: place.root, journal: UndoJournal(folderURL: place.journalFolder))
    }

    func removeAFolder() throws -> MadeStep {
        let place: (root: URL, journalFolder: URL) = try UndoContractReplay.scratch(under: parent, named: "removed")
        try UndoContractReplay.write("# Unit 2\n", to: section + "Unit 2/index.md", in: place.root)
        let unit: (listing: UndoTreeListing, page: Data) = listingOfUnit2()
        let op: UndoOp = UndoOp.tree(.removeTree, path: section + "Unit 2", listing: unit.listing)
        return try perform(
            [op], blobs: [unit.page, unit.listing.data], root: place.root, journal: UndoJournal(folderURL: place.journalFolder)
        )
    }

    func makeAFolder() throws -> MadeStep {
        let place: (root: URL, journalFolder: URL) = try UndoContractReplay.scratch(under: parent, named: "made")
        try FileManager.default.createDirectory(at: place.root.appendingPathComponent(section), withIntermediateDirectories: true)
        let unit: (listing: UndoTreeListing, page: Data) = listingOfUnit2()
        let op: UndoOp = UndoOp.tree(.createTree, path: section + "Unit 2", listing: unit.listing)
        return try perform(
            [op], blobs: [unit.page, unit.listing.data], root: place.root, journal: UndoJournal(folderURL: place.journalFolder)
        )
    }
}
