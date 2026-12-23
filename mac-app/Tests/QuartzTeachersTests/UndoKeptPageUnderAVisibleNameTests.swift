import XCTest
@testable import QuartzTeachers

/// #1055 M5: the kept-page guard (U4b3 kept-original-named and review fix
/// 1, "a put-back never writes over a file it did not expect") laid on a
/// plain step with no link anywhere. The step moves Day 3's page to Day 4
/// as Insert Class does for an ordinary class (a new file at Day 4 with the
/// page's content, Day 3's page removed) and writes a new page at Day 5; a
/// plain file is then written at Day 3 by someone else before the step's
/// last swap, which is refused, so the step cannot put Day 3's page back
/// over what is there.
final class UndoKeptPageUnderAVisibleNameTests: XCTestCase {

    // MARK: - Stored properties

    var parent: URL = FileManager.default.temporaryDirectory

    let section: String = "courses/TST1O/section1/"

    // MARK: - Setting up

    override func setUpWithError() throws {
        let name: String = "kept-page-" + UUID().uuidString
        parent = FileManager.default.temporaryDirectory.appendingPathComponent(name, isDirectory: true)
        try FileManager.default.createDirectory(at: parent, withIntermediateDirectories: true)
    }

    override func tearDownWithError() throws {
        UndoKillPoints.fileInUseAtSwap = nil
        UndoKillPoints.hook = nil
        UndoKillPoints.beforeTheRename = nil
        UndoKillPoints.exclusiveRenameFails = nil
        UndoKillPoints.lookBeforeARenameFails = nil
        try? FileManager.default.removeItem(at: parent)
    }

    // MARK: - The kept-page guard on a plain step (#1055 M5)

    /// Going forward, a plain file written at Day 3 once its page has been
    /// removed, and the step's last swap then refused: the page is never
    /// put back over the file put there; both are left for recovery, the
    /// page's content kept.
    func testAFileWrittenWhereAPageWasRemovedIsNeverWrittenOver() throws {
        let laid: LaidStep = try layAPlainStep(named: "forward")
        let targets: [UndoSwapTarget] = try readyTargets(UndoCheck.plan(laid.ops, direction: .forward, root: laid.root, journal: laid.journal))
        let intruder: URL = laid.root.appendingPathComponent(day(3))
        let lastSwap: Int = targets.count - 1
        UndoKillPoints.fileInUseAtSwap = { index in
            if index == lastSwap {
                try? Data("Someone else's.\n".utf8).write(to: intruder)
                return true
            }
            return false
        }
        let result: UndoSwapResult = UndoSwap.swap(targets, label: "1-apply", root: laid.root)
        UndoKillPoints.fileInUseAtSwap = nil
        guard case .notPutBack(_, let kept) = result else {
            return XCTFail("the swap came to \(result), not notPutBack")
        }
        XCTAssertEqual(kept.count, 1)
        XCTAssertEqual(try String(contentsOf: intruder, encoding: .utf8), "Someone else's.\n")
        XCTAssertTrue(try holdsSomewhere("Three.\n", root: laid.root), "the removed page is kept")
    }

    /// The Undo of a plain step that wrote new pages at Day 3 and Day 5: a
    /// plain file written at Day 3 once the Undo has taken its new page
    /// away, and the Undo's last swap then refused: the new page is never
    /// put back over the file put there, its content kept.
    func testAFileWrittenWhereTheUndoTookAPageAwayIsNeverWrittenOver() throws {
        let laid: LaidStep = try layAPlainNewPageStep(named: "backward")
        try makeItForward(laid)
        let targets: [UndoSwapTarget] = try readyTargets(UndoCheck.plan(laid.ops, direction: .backward, root: laid.root, journal: laid.journal))
        let intruder: URL = laid.root.appendingPathComponent(day(3))
        let lastSwap: Int = targets.count - 1
        UndoKillPoints.fileInUseAtSwap = { index in
            if index == lastSwap {
                try? Data("Someone else's.\n".utf8).write(to: intruder)
                return true
            }
            return false
        }
        let result: UndoSwapResult = UndoSwap.swap(targets, label: "1-undo", root: laid.root)
        UndoKillPoints.fileInUseAtSwap = nil
        guard case .notPutBack(_, let kept) = result else {
            return XCTFail("the swap came to \(result), not notPutBack")
        }
        XCTAssertEqual(kept.count, 1)
        XCTAssertEqual(try String(contentsOf: intruder, encoding: .utf8), "Someone else's.\n")
        XCTAssertTrue(try holdsSomewhere("New.\n", root: laid.root), "the page taken away is kept")
    }

    /// The first of those made through the door by a process that dies,
    /// then recovered by another process: the file at Day 3 byte for byte,
    /// the removed page kept as `Unit 1, Day 3 (kept by Undo).md`, nothing
    /// left hidden, the trail told once with both names, the step
    /// `interrupted`.
    func testAPageRemovedWhosePlaceIsTakenIsKeptUnderAVisibleNameAfterRecovery() throws {
        let found: KeptPageProbe = try probeAKeptPage(visibleNameTaken: false)
        XCTAssertEqual(stagedLeft(under: found.root), [])
        XCTAssertEqual(UndoItem.read(at: found.root.appendingPathComponent(section + "Unit 1, Day 3 (kept by Undo).md")), .file(Data("Three.\n".utf8)))
        XCTAssertEqual(try String(contentsOf: found.root.appendingPathComponent(day(3)), encoding: .utf8), "Someone else's.\n")
        XCTAssertEqual(found.lines, [day(3) + " -> " + section + "Unit 1, Day 3 (kept by Undo).md"])
        XCTAssertEqual(found.phase, "interrupted", "the step is \(found.phase)")
    }

    /// The same with the visible name already taken: kept as `(kept by
    /// Undo) 2`, the taken name untouched.
    func testAPageKeptUnderAVisibleNameSkipsATakenName() throws {
        let found: KeptPageProbe = try probeAKeptPage(visibleNameTaken: true)
        XCTAssertEqual(stagedLeft(under: found.root), [])
        XCTAssertEqual(UndoItem.read(at: found.root.appendingPathComponent(section + "Unit 1, Day 3 (kept by Undo).md")), .file(Data("earlier\n".utf8)))
        XCTAssertEqual(UndoItem.read(at: found.root.appendingPathComponent(section + "Unit 1, Day 3 (kept by Undo) 2.md")), .file(Data("Three.\n".utf8)))
        XCTAssertEqual(try String(contentsOf: found.root.appendingPathComponent(day(3)), encoding: .utf8), "Someone else's.\n")
        XCTAssertEqual(found.lines, [day(3) + " -> " + section + "Unit 1, Day 3 (kept by Undo) 2.md"])
    }

    // MARK: - An edited page and a new page (#1049)

    /// The step edits Day 3 and another program then writes Day 3 itself
    /// before the step's last swap is refused: the page as it was is never
    /// put back over that change; it stays kept beside it.
    func testAnEditIsNotPutBackOverAnotherProgramsChange() throws {
        let laid: LaidStep = try layAnEdit(named: "edit")
        let result: UndoSwapResult = try refuseTheLastSwap(of: laid, writingFirst: "Someone else's.\n", at: day(3))
        guard case .notPutBack(_, let kept) = result else {
            return XCTFail("the swap came to \(result), not notPutBack")
        }
        XCTAssertEqual(kept.count, 1)
        XCTAssertEqual(try text(at: day(3), in: laid.root), "Someone else's.\n")
        XCTAssertTrue(try holdsSomewhere("Three.\n", root: laid.root), "the page as it was is kept")
    }

    /// The step writes a new page at Day 4 and another program then changes
    /// it before the step's last swap is refused: it is not removed.
    func testANewPageAnotherProgramChangedIsNotRemoved() throws {
        let laid: LaidStep = try layAPlainStep(named: "new-page")
        let result: UndoSwapResult = try refuseTheLastSwap(of: laid, writingFirst: "Someone else's.\n", at: day(4))
        guard case .notPutBack = result else {
            return XCTFail("the swap came to \(result), not notPutBack")
        }
        XCTAssertEqual(try text(at: day(4), in: laid.root), "Someone else's.\n")
        XCTAssertEqual(try text(at: day(3), in: laid.root), "Three.\n")
    }

    /// Nothing changed by anyone else: the edit is put back, the new page
    /// goes, and nothing is left beside them.
    func testAnUndisturbedStepIsStillPutBackWhole() throws {
        let laid: LaidStep = try layAnEdit(named: "undisturbed")
        let result: UndoSwapResult = try refuseTheLastSwap(of: laid, writingFirst: nil, at: day(3))
        guard case .refused = result else {
            return XCTFail("the swap came to \(result), not refused")
        }
        XCTAssertEqual(try text(at: day(3), in: laid.root), "Three.\n")
        XCTAssertEqual(UndoItem.read(at: laid.root.appendingPathComponent(day(4))), .absent)
        XCTAssertEqual(stagedLeft(under: laid.root), [])
    }

    /// The first of these through the door by a process that dies, then
    /// recovered by another: the other program's page stays, and the page as
    /// it was is kept beside it under a visible name, named on the trail
    /// (Round 43 number 58).
    func testRecoverySettlesAnEditThatWasNotPutBack() throws {
        let found: KeptPageProbe = try probeAKeptPage(visibleNameTaken: false, of: try layAnEdit(named: "edit-recovered"))
        XCTAssertEqual(try text(at: day(3), in: found.root), "Someone else's.\n")
        XCTAssertEqual(stagedLeft(under: found.root), [])
        XCTAssertEqual(UndoItem.read(at: found.root.appendingPathComponent(keptDay3)), .file(Data("Three.\n".utf8)))
        XCTAssertEqual(found.lines, [day(3) + " -> " + keptDay3])
        XCTAssertEqual(found.phase, "interrupted", "the step is \(found.phase)")
    }

    /// The same with the visible name taken: the Finder's next name, the
    /// taken one untouched.
    func testAnEditedPageKeptUnderAVisibleNameSkipsATakenName() throws {
        let found: KeptPageProbe = try probeAKeptPage(visibleNameTaken: true, of: try layAnEdit(named: "edit-name-taken"))
        XCTAssertEqual(stagedLeft(under: found.root), [])
        XCTAssertEqual(UndoItem.read(at: found.root.appendingPathComponent(keptDay3)), .file(Data("earlier\n".utf8)))
        let second: String = section + "Unit 1, Day 3 (kept by Undo) 2.md"
        XCTAssertEqual(UndoItem.read(at: found.root.appendingPathComponent(second)), .file(Data("Three.\n".utf8)))
        XCTAssertEqual(found.lines, [day(3) + " -> " + second])
    }

    /// The recovery itself killed once the page has its visible name: the
    /// next one finds nothing hidden, keeps that file and makes no second.
    func testTheRecoveryAfterAKillKeepsTheVisibleName() throws {
        let laid: LaidStep = try layAnEdit(named: "edit-killed-again")
        let found: KeptPageProbe = try probeAKeptPage(visibleNameTaken: false, of: laid)
        // What the next process does first for a step already closed.
        let step: UndoStep = try XCTUnwrap(try laid.journal.read().records[1]?.step)
        XCTAssertTrue(UndoRecovery.keepPagesWhosePlaceIsTaken(of: step, root: laid.root))
        XCTAssertEqual(UndoItem.read(at: found.root.appendingPathComponent(keptDay3)), .file(Data("Three.\n".utf8)))
        XCTAssertEqual(UndoItem.read(at: found.root.appendingPathComponent(section + "Unit 1, Day 3 (kept by Undo) 2.md")), .absent)
        XCTAssertEqual(try text(at: day(3), in: found.root), "Someone else's.\n")
    }

    /// A page another program writes at a new page's place in the instant
    /// before the new page goes in: it is never replaced, and the step is
    /// refused as a change since.
    func testANewPageNeverReplacesAPageThatJustAppeared() throws {
        let laid: LaidStep = try layAPlainNewPageStep(named: "appeared")
        let targets: [UndoSwapTarget] = try readyTargets(UndoCheck.plan(laid.ops, direction: .forward, root: laid.root, journal: laid.journal))
        UndoKillPoints.beforeTheRename = { index, url in
            if index == 1 {
                try? Data("Someone else's.\n".utf8).write(to: url)
            }
        }
        let result: UndoSwapResult = UndoSwap.swap(targets, label: "1-apply", root: laid.root)
        XCTAssertEqual(result, .refused(.changedSince(firstPath: day(3), others: 0)))
        XCTAssertEqual(try text(at: day(3), in: laid.root), "Someone else's.\n")
        XCTAssertEqual(UndoItem.read(at: laid.root.appendingPathComponent(day(5))), .absent)
        XCTAssertEqual(stagedLeft(under: laid.root), [])
    }

    // MARK: - A new folder (#1049)

    /// The step makes two folders and another program writes a file in the
    /// first before the second is refused: the folder stays at its place
    /// with that file in it.
    func testANewFolderAnotherProgramWroteInIsNotRemoved() throws {
        let laid: LaidStep = try layTwoNewFolders(named: "folders")
        let result: UndoSwapResult = try refuseTheLastSwap(of: laid, writingFirst: "Someone else's.\n", at: fileInUnit2)
        guard case .notPutBack = result else {
            return XCTFail("the swap came to \(result), not notPutBack")
        }
        XCTAssertEqual(try text(at: fileInUnit2, in: laid.root), "Someone else's.\n")
        XCTAssertEqual(try text(at: section + "Unit 2/index.md", in: laid.root), "# Unit 2\n")
    }

    /// Nothing written by anyone else: both folders go, nothing is left.
    func testTwoUndisturbedNewFoldersAreTakenBackWhole() throws {
        let laid: LaidStep = try layTwoNewFolders(named: "folders-undisturbed")
        let result: UndoSwapResult = try refuseTheLastSwap(of: laid, writingFirst: nil, at: fileInUnit2)
        guard case .refused = result else {
            return XCTFail("the swap came to \(result), not refused")
        }
        XCTAssertEqual(UndoTreeReading.read(at: laid.root.appendingPathComponent(section + "Unit 2"), rule: .everyItem), .absent)
        XCTAssertEqual(stagedLeft(under: laid.root), [])
    }

    /// The same made by a process that dies, the list read again from the
    /// disk and recovered by another: the folder and the file stay.
    func testRecoveryKeepsANewFolderAnotherProgramWroteIn() throws {
        let laid: LaidStep = try layTwoNewFolders(named: "folders-recovered")
        let found: KeptPageProbe = try probeAKeptPage(visibleNameTaken: false, of: laid, writingAt: fileInUnit2)
        XCTAssertEqual(try text(at: fileInUnit2, in: found.root), "Someone else's.\n")
        XCTAssertEqual(try text(at: section + "Unit 2/index.md", in: found.root), "# Unit 2\n")
        XCTAssertEqual(stagedLeft(under: found.root), [])
        XCTAssertEqual(found.phase, "interrupted", "the step is \(found.phase)")
    }

    /// A folder already built and taken in whole, another program writing a
    /// file in it before the step's last swap is refused: it stays at its
    /// place, never back in the staging folder its caller removes.
    func testAFolderTakenInThatAnotherProgramWroteInStaysAtItsPlace() throws {
        let built: BuiltFolder = try buildAFolder(named: "taken-in")
        let written: URL = built.place.appendingPathComponent("theirs.md")
        UndoKillPoints.fileInUseAtSwap = { index in
            if index != 1 {
                return false
            }
            try? Data("Someone else's.\n".utf8).write(to: written)
            return true
        }
        let result: UndoSwapResult = UndoSwap.swap([built.takenIn, built.lastPage], label: "1-apply", root: built.root)
        guard case .notPutBack = result else {
            return XCTFail("the swap came to \(result), not notPutBack")
        }
        XCTAssertEqual(try? String(contentsOf: written, encoding: .utf8), "Someone else's.\n")
        XCTAssertFalse(FileManager.default.fileExists(atPath: built.staged.path), "it went back to the staging folder")
    }

    /// A folder this swap made empty inside the new folder, for something it
    /// took in there, is its own and not another program's change.
    func testAFolderTheSwapItselfMadeInsideIsNotAnothersChange() throws {
        let built: BuiltFolder = try buildAFolder(named: "own-folder")
        let outer: URL = built.root.appendingPathComponent(section + "Outer", isDirectory: true)
        let outerListing: UndoTreeListing = UndoTreeListing(folders: [], files: [], links: [])
        let listingSha: String = try XCTUnwrap(UndoTreeReading.read(at: built.staged, rule: .everyItem).listingSha)
        let targets: [UndoSwapTarget] = [
            UndoSwapTarget(url: outer, relativePath: section + "Outer", change: .makeTree(outerListing, contents: [:])),
            UndoSwapTarget(
                url: outer.appendingPathComponent("Between/Unit 2"), relativePath: section + "Outer/Between/Unit 2",
                change: .takeInTree(from: built.staged, listingSha: listingSha, rule: .everyItem)
            ),
            built.lastPage,
        ]
        UndoKillPoints.fileInUseAtSwap = { index in
            return index == 2
        }
        let result: UndoSwapResult = UndoSwap.swap(targets, label: "1-apply", root: built.root)
        guard case .refused = result else {
            return XCTFail("the swap came to \(result), not refused")
        }
        XCTAssertFalse(FileManager.default.fileExists(atPath: outer.path))
        XCTAssertTrue(FileManager.default.fileExists(atPath: built.staged.path))
    }

    /// The same, written in the instant between the look at its place and
    /// the rename: seen once it is under its staged name, and put back whole.
    func testAFolderWrittenInJustAsItIsTakenBackIsPutBackWhole() throws {
        let laid: LaidStep = try layTwoNewFolders(named: "folders-instant")
        let theirs: URL = laid.root.appendingPathComponent(fileInUnit2)
        UndoKillPoints.exclusiveRenameFails = { from, _ in
            if from.hasSuffix("/Unit 2") {
                try? Data("Someone else's.\n".utf8).write(to: theirs)
            }
            return nil
        }
        let result: UndoSwapResult = try refuseTheLastSwap(of: laid, writingFirst: nil, at: fileInUnit2)
        guard case .notPutBack = result else {
            return XCTFail("the swap came to \(result), not notPutBack")
        }
        XCTAssertEqual(try text(at: fileInUnit2, in: laid.root), "Someone else's.\n")
        XCTAssertEqual(try text(at: section + "Unit 2/index.md", in: laid.root), "# Unit 2\n")
    }

    /// A folder another program has already written in is never moved from
    /// its place, not even for a moment: under its staged name, recovery
    /// would remove it without looking inside (#1124).
    func testAFolderAlreadyWrittenInIsNeverMovedFromItsPlace() throws {
        let laid: LaidStep = try layTwoNewFolders(named: "folders-never-moved")
        let movedAway: UndoSeam<[String]> = UndoSeam([])
        UndoKillPoints.exclusiveRenameFails = { from, to in
            if from.hasSuffix("/Unit 2") {
                movedAway.change { (all: inout [String]) in
                    all.append(to)
                }
            }
            return nil
        }
        _ = try refuseTheLastSwap(of: laid, writingFirst: "Someone else's.\n", at: fileInUnit2)
        XCTAssertEqual(movedAway.value, [])
        XCTAssertEqual(try text(at: fileInUnit2, in: laid.root), "Someone else's.\n")
    }

    // MARK: - A drive with no rename that never replaces (#1124)

    /// Whichever of the two error numbers such a drive answers with, a new
    /// page and a new folder go in; a page that just appeared is not
    /// replaced.
    func testBothAnswersOfADriveWithoutTheRenameAreUnderstood() throws {
        for answer in [ENOTSUP, EINVAL] {
            UndoKillPoints.exclusiveRenameFails = { _, _ in
                return answer
            }
            let pages: LaidStep = try layAPlainNewPageStep(named: "no-rename-pages-\(answer)")
            try makeItForward(pages)
            XCTAssertEqual(try text(at: day(3), in: pages.root), "New.\n")

            let folders: LaidStep = try layTwoNewFolders(named: "no-rename-folders-\(answer)")
            try makeItForward(folders)
            XCTAssertEqual(try text(at: section + "Unit 2/index.md", in: folders.root), "# Unit 2\n")

            let appeared: LaidStep = try layAPlainNewPageStep(named: "no-rename-appeared-\(answer)")
            let targets: [UndoSwapTarget] = try readyTargets(
                UndoCheck.plan(appeared.ops, direction: .forward, root: appeared.root, journal: appeared.journal)
            )
            UndoKillPoints.beforeTheRename = { index, url in
                if index == 1 {
                    try? Data("Someone else's.\n".utf8).write(to: url)
                }
            }
            let result: UndoSwapResult = UndoSwap.swap(targets, label: "1-apply", root: appeared.root)
            UndoKillPoints.beforeTheRename = nil
            XCTAssertEqual(result, .refused(.changedSince(firstPath: day(3), others: 0)))
            XCTAssertEqual(try text(at: day(3), in: appeared.root), "Someone else's.\n")
        }
    }

    /// There too, an item whose name changes only in its capitals is not in
    /// its own way, and an empty folder at the place is.
    func testOnlyTheItemItselfMayBeAtThePlaceOnSuchADrive() throws {
        UndoKillPoints.exclusiveRenameFails = { _, _ in
            return ENOTSUP
        }
        let folder: String = parent.path + "/media"
        let empty: String = parent.path + "/Empty"
        try FileManager.default.createDirectory(atPath: folder, withIntermediateDirectories: true)
        try FileManager.default.createDirectory(atPath: empty, withIntermediateDirectories: true)

        XCTAssertEqual(UndoPlacePath.renameRefusingWhatIsThere(folder, empty), EEXIST)
        XCTAssertEqual(UndoPlacePath.renameRefusingWhatIsThere(folder, parent.path + "/Media"), 0)

        let names: [String] = try FileManager.default.contentsOfDirectory(atPath: parent.path).sorted()
        XCTAssertEqual(names, ["Empty", "Media"])
    }

    /// A drive that could not look at the place just now has not said it is
    /// free: the rename is refused with the drive's own error, and the file
    /// that was there all along is not replaced.
    func testAPlaceThatCouldNotBeLookedAtIsNotTakenAsFree() throws {
        let mine: String = parent.path + "/mine.md"
        let theirs: String = parent.path + "/theirs.md"
        try Data("Mine.\n".utf8).write(to: URL(fileURLWithPath: mine))
        try Data("Theirs.\n".utf8).write(to: URL(fileURLWithPath: theirs))
        UndoKillPoints.exclusiveRenameFails = { _, _ in
            return ENOTSUP
        }
        UndoKillPoints.lookBeforeARenameFails = { _ in
            return EIO
        }

        XCTAssertEqual(UndoPlacePath.renameRefusingWhatIsThere(mine, theirs), EIO)

        XCTAssertEqual(try String(contentsOfFile: theirs, encoding: .utf8), "Theirs.\n")
        XCTAssertEqual(try String(contentsOfFile: mine, encoding: .utf8), "Mine.\n")
    }

    /// A folder that could not be taken out is called in use only when it
    /// may be: never when it is locked or the drive cannot do it.
    func testAFolderThatCannotBeTakenOutIsNotCalledInUse() throws {
        XCTAssertEqual(UndoSwap.refusal(forAFailedChangeOf: "a", failure: ENOTSUP), .couldNotWrite(path: "a"))
        XCTAssertEqual(UndoSwap.refusal(forAFailedChangeOf: "a", failure: EINVAL), .couldNotWrite(path: "a"))
        let answers: [(failure: Int32, refusal: UndoRefusal)] = [
            (failure: EPERM, refusal: .couldNotWrite(path: section + "Unit 2", problem: .locked)),
            (failure: EBUSY, refusal: .fileIsInUse(path: section + "Unit 2")),
        ]
        for answer in answers {
            let built: BuiltFolder = try buildAFolder(named: "take-out-\(answer.failure)")
            try FileManager.default.moveItem(at: built.staged, to: built.place)
            let listingSha: String = try XCTUnwrap(UndoTreeReading.read(at: built.place, rule: .everyItem).listingSha)
            let takenOut: UndoSwapTarget = UndoSwapTarget(
                url: built.place, relativePath: section + "Unit 2", change: .takeTree(listingSha: listingSha, rule: .everyItem)
            )
            let failure: Int32 = answer.failure
            UndoKillPoints.exclusiveRenameFails = { _, _ in
                return failure
            }
            XCTAssertEqual(UndoSwap.swap([takenOut], label: "1-undo", root: built.root), .refused(answer.refusal))
            UndoKillPoints.exclusiveRenameFails = nil
            XCTAssertTrue(FileManager.default.fileExists(atPath: built.place.path))
        }
    }

    // MARK: - Laying a step

    struct BuiltFolder {
        let root: URL
        let staged: URL
        let place: URL
        let takenIn: UndoSwapTarget
        let lastPage: UndoSwapTarget
    }

    /// A folder built in a staging folder, the change that takes it in at
    /// Unit 2, and a new page at Day 5 to come after it.
    func buildAFolder(named name: String) throws -> BuiltFolder {
        let root: URL = try UndoContractReplay.scratch(under: parent, named: name).root
        let staged: URL = root.appendingPathComponent("staging/Unit 2", isDirectory: true)
        try UndoContractReplay.write("# Unit 2\n", to: "staging/Unit 2/index.md", in: root)
        try FileManager.default.createDirectory(at: root.appendingPathComponent(section), withIntermediateDirectories: true)
        let place: URL = root.appendingPathComponent(section + "Unit 2", isDirectory: true)
        let listingSha: String = try XCTUnwrap(UndoTreeReading.read(at: staged, rule: .everyItem).listingSha)
        return BuiltFolder(
            root: root, staged: staged, place: place,
            takenIn: UndoSwapTarget(
                url: place, relativePath: section + "Unit 2",
                change: .takeInTree(from: staged, listingSha: listingSha, rule: .everyItem)
            ),
            lastPage: UndoSwapTarget(
                url: root.appendingPathComponent(day(5)), relativePath: day(5), expected: nil, replacement: Data("Five.\n".utf8)
            )
        )
    }

    var fileInUnit2: String {
        return section + "Unit 2/theirs.md"
    }

    /// Two new folders, Unit 2 and Unit 3, each with its index page.
    func layTwoNewFolders(named name: String) throws -> LaidStep {
        let place: (root: URL, journalFolder: URL) = try UndoContractReplay.scratch(under: parent, named: name)
        let journal: UndoJournal = UndoJournal(folderURL: place.journalFolder)
        try FileManager.default.createDirectory(at: place.root.appendingPathComponent(section), withIntermediateDirectories: true)
        var ops: [UndoOp] = []
        var blobs: [Data] = []
        for unit in ["Unit 2", "Unit 3"] {
            let page: String = "# " + unit + "\n"
            let file: UndoTreeListing.File = UndoTreeListing.File(path: "index.md", sha: try store(page, in: journal))
            let listing: UndoTreeListing = UndoTreeListing(folders: [], files: [file], links: [])
            _ = try journal.withLock { writer in
                try writer.writeBlob(listing.data)
            }
            ops.append(UndoOp.tree(.createTree, path: section + unit, listing: listing))
            blobs.append(Data(page.utf8))
            blobs.append(listing.data)
        }
        return LaidStep(root: place.root, journal: journal, ops: ops, blobs: blobs)
    }

    struct LaidStep {

        // MARK: - Stored properties

        let root: URL

        let journal: UndoJournal

        let ops: [UndoOp]
        var blobs: [Data] = []
    }

    struct KeptPageProbe {

        // MARK: - Stored properties

        let root: URL

        let lines: [String]

        let phase: String
    }

    var keptDay3: String {
        return section + "Unit 1, Day 3 (kept by Undo).md"
    }

    func day(_ number: Int) -> String {
        return section + "Unit 1, Day \(number).md"
    }

    /// Day 3's page moved to Day 4 (a new file holding its content, Day 3's
    /// page removed), and a new page written at Day 5. No link anywhere.
    func layAPlainStep(named name: String) throws -> LaidStep {
        let place: (root: URL, journalFolder: URL) = try UndoContractReplay.scratch(under: parent, named: name)
        let journal: UndoJournal = UndoJournal(folderURL: place.journalFolder)
        let root: URL = place.root
        try UndoContractReplay.write("Three.\n", to: day(3), in: root)
        let three: String = try store("Three.\n", in: journal)
        let ops: [UndoOp] = [
            UndoOp.writeFile(path: day(4), beforeSha: nil, afterSha: three),
            UndoOp.writeFile(path: day(3), beforeSha: three, afterSha: nil),
            UndoOp.writeFile(path: day(5), beforeSha: nil, afterSha: try store("Five.\n", in: journal)),
        ]
        return LaidStep(root: root, journal: journal, ops: ops)
    }

    /// A new page written at Day 5 and one at Day 3, so the Undo (swapped
    /// in the step's order reversed) takes Day 3's away first. No link
    /// anywhere.
    func layAPlainNewPageStep(named name: String) throws -> LaidStep {
        let place: (root: URL, journalFolder: URL) = try UndoContractReplay.scratch(under: parent, named: name)
        let journal: UndoJournal = UndoJournal(folderURL: place.journalFolder)
        let root: URL = place.root
        try FileManager.default.createDirectory(at: root.appendingPathComponent(section), withIntermediateDirectories: true)
        let ops: [UndoOp] = [
            UndoOp.writeFile(path: day(5), beforeSha: nil, afterSha: try store("Five.\n", in: journal)),
            UndoOp.writeFile(path: day(3), beforeSha: nil, afterSha: try store("New.\n", in: journal)),
        ]
        return LaidStep(root: root, journal: journal, ops: ops)
    }

    /// Day 3's page edited, then new pages written at Day 4 and Day 5.
    func layAnEdit(named name: String) throws -> LaidStep {
        let place: (root: URL, journalFolder: URL) = try UndoContractReplay.scratch(under: parent, named: name)
        let journal: UndoJournal = UndoJournal(folderURL: place.journalFolder)
        try UndoContractReplay.write("Three.\n", to: day(3), in: place.root)
        let ops: [UndoOp] = [
            UndoOp.writeFile(
                path: day(3), beforeSha: try store("Three.\n", in: journal), afterSha: try store("Three, edited.\n", in: journal)
            ),
            UndoOp.writeFile(path: day(4), beforeSha: nil, afterSha: try store("Four.\n", in: journal)),
            UndoOp.writeFile(path: day(5), beforeSha: nil, afterSha: try store("Five.\n", in: journal)),
        ]
        return LaidStep(root: place.root, journal: journal, ops: ops)
    }

    /// The step's swap with its last file refused, another program writing
    /// `text` (when given) at `place` just before that.
    func refuseTheLastSwap(of laid: LaidStep, writingFirst text: String?, at place: String) throws -> UndoSwapResult {
        let targets: [UndoSwapTarget] = try readyTargets(UndoCheck.plan(laid.ops, direction: .forward, root: laid.root, journal: laid.journal))
        let written: URL = laid.root.appendingPathComponent(place)
        let lastSwap: Int = targets.count - 1
        UndoKillPoints.fileInUseAtSwap = { index in
            if index != lastSwap {
                return false
            }
            if let text {
                try? Data(text.utf8).write(to: written)
            }
            return true
        }
        defer {
            UndoKillPoints.fileInUseAtSwap = nil
        }
        return UndoSwap.swap(targets, label: "1-apply", root: laid.root)
    }

    func text(at place: String, in root: URL) throws -> String {
        return try String(contentsOf: root.appendingPathComponent(place), encoding: .utf8)
    }

    func makeItForward(_ laid: LaidStep) throws {
        let targets: [UndoSwapTarget] = try readyTargets(UndoCheck.plan(laid.ops, direction: .forward, root: laid.root, journal: laid.journal))
        XCTAssertEqual(UndoSwap.swap(targets, label: "1-apply", root: laid.root), .swapped)
    }

    /// The plain step made through the door by a process that dies, with a
    /// file written at Day 3 once its page is removed and the last swap
    /// refused (and, when asked, the visible name taken first), then
    /// recovered by another process; the root, every 'undo kept a page
    /// under a visible name' line as "place -> visible name", and the
    /// step's phase.
    func probeAKeptPage(visibleNameTaken: Bool, of given: LaidStep? = nil, writingAt place: String? = nil) throws -> KeptPageProbe {
        let laid: LaidStep
        if let given {
            laid = given
        } else {
            laid = try layAPlainStep(named: "probe")
        }
        let dying: UndoJournal = UndoJournal(
            folderURL: laid.journal.folderURL, process: UndoContractReplay.goneProcess,
            processIsAlive: { process in process.pid != UndoContractReplay.goneProcess.pid }
        )
        let blobs: [Data] = [
            Data("Three.\n".utf8), Data("Three, edited.\n".utf8), Data("Four.\n".utf8), Data("Five.\n".utf8),
        ] + laid.blobs
        let draft: UndoOpsDraft = UndoContractKinds.draft(ops: laid.ops, blobs: blobs, root: laid.root, action: "insertClass")
        let intruder: URL = laid.root.appendingPathComponent(place ?? day(3))
        UndoKillPoints.fileInUseAtSwap = { index in
            if index == laid.ops.count - 1 {
                try? Data("Someone else's.\n".utf8).write(to: intruder)
                return true
            }
            return false
        }
        _ = JournaledWrite.perform(ops: draft, in: dying, places: UndoMemoryPlaces())
        UndoKillPoints.fileInUseAtSwap = nil
        if visibleNameTaken {
            try UndoContractReplay.write("earlier\n", to: section + "Unit 1, Day 3 (kept by Undo).md", in: laid.root)
        }
        let lines: UndoSeam<[String]> = UndoSeam([])
        let hookBefore = UndoTrailHook.keptAPageLine
        UndoTrailHook.keptAPageLine = { _, _, place, keptAs in
            lines.change { (all: inout [String]) in
                all.append(place + " -> " + keptAs)
            }
        }
        defer {
            UndoTrailHook.keptAPageLine = hookBefore
        }
        let survivor: UndoJournal = UndoJournal(
            folderURL: laid.journal.folderURL,
            processIsAlive: { process in process.pid != UndoContractReplay.goneProcess.pid }
        )
        try survivor.withLock { writer in
            UndoRecovery.run(writer, resolveRoot: { _ in laid.root })
        }
        let phase: String = (try survivor.read()).records[1]?.phase.rawValue ?? "missing"
        return KeptPageProbe(root: laid.root, lines: lines.value, phase: phase)
    }

    func store(_ text: String, in journal: UndoJournal) throws -> String {
        let data: Data = Data(text.utf8)
        _ = try journal.withLock { writer in
            try writer.writeBlob(data)
        }
        return UndoHash.sha256(of: data)
    }

    func readyTargets(_ plan: UndoPlan) throws -> [UndoSwapTarget] {
        guard case .ready(let targets, _, _) = plan else {
            XCTFail("the plan came to \(plan), not ready")
            throw CocoaError(.featureUnsupported)
        }
        return targets
    }

    /// Whether any file under the root, kept originals included, holds
    /// exactly this text, outside the journal.
    func holdsSomewhere(_ text: String, root: URL) throws -> Bool {
        let wanted: Data = Data(text.utf8)
        guard let walker = FileManager.default.enumerator(atPath: root.path) else {
            return false
        }
        while let name = walker.nextObject() as? String {
            if name.hasPrefix("courses/.internal") {
                continue
            }
            let url: URL = root.appendingPathComponent(name)
            let attributes: [FileAttributeKey: Any] = try FileManager.default.attributesOfItem(atPath: url.path)
            let type: FileAttributeType? = attributes[.type] as? FileAttributeType
            if type == .typeRegular, (try Data(contentsOf: url)) == wanted {
                return true
            }
        }
        return false
    }

    /// Every name under the root holding the swap's staged marker.
    func stagedLeft(under root: URL) -> [String] {
        var found: [String] = []
        guard let walker = FileManager.default.enumerator(atPath: root.path) else {
            return found
        }
        while let name = walker.nextObject() as? String {
            if name.contains(UndoSwap.stagedMarker) {
                found.append(name)
            }
        }
        return found
    }
}
