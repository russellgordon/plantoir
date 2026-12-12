import XCTest
@testable import QuartzTeachers

/// U4c-1 of #899: a folder already made on disk under a staged name (a
/// course setup.sh has just built, a copy, an unpacked import) is taken in
/// as ONE `createTree` at its place.
///
/// - The listing and every file's bytes go into the list's content store
///   one file at a time, read from the disk; the step never holds a file's
///   bytes in memory (`JournaledStep.plannedTrees` keeps no contents).
/// - The change itself is one rename of the staged folder onto its place,
///   which never replaces anything there; the pair is re-checked first.
/// - A file in the staged folder changed after planning refuses the step;
///   refused, the staged folder is left exactly where and as it was.
/// - Undo and Redo are `createTree`'s own.
///
/// Every test runs the door LIVE (`JournaledStep.modeOverride`) unless it
/// says otherwise, as U7 will.
@MainActor
final class UndoTakeInTreeTests: XCTestCase {

    // MARK: - Stored properties

    var listFolder: URL = FileManager.default.temporaryDirectory

    var root: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore = ActivityTrail.store

    static let placePath: String = "courses/ICS3U"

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
            .appendingPathComponent("undo-take-in-list-\(unique)", isDirectory: true)
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-take-in-\(unique)", isDirectory: true)
        try FileManager.default.createDirectory(at: coursesFolder, withIntermediateDirectories: true)
        UndoJournalLocation.folderOverride = listFolder
        JournaledStep.modeOverride = .live
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent(".trail"))
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        JournaledStep.modeOverride = nil
        UndoTrailHook.couldNotRecordLine = nil
        ActivityTrail.store = previousTrail
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - Helpers

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    /// Three files in two folders, built where setup.sh would build them.
    func buildTheStagedFolder() throws -> [String: Data] {
        let files: [String: Data] = [
            "course_config.json": Data("{\"course_code\": \"ICS3U\"}\n".utf8),
            "section1/index.md": Data("# Section 1\n".utf8),
            "Concepts/Loops.md": Data("Loops repeat.\n".utf8),
        ]
        for (path, data) in files {
            let url: URL = staged.appendingPathComponent(path)
            try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
            try data.write(to: url)
        }
        return files
    }

    func newStep() -> JournaledStep {
        return JournaledStep(
            courseCode: "ICS3U", courseDirectory: place, section: nil,
            maker: UndoStepMaker.sheet("newCourse"), holds: "course"
        )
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

    func records() throws -> [UndoStepRecord] {
        var found: [UndoStepRecord] = []
        for (_, record) in try journal().read().records {
            found.append(record)
        }
        return found
    }

    func inode(of url: URL) throws -> Int {
        let attributes: [FileAttributeKey: Any] = try FileManager.default.attributesOfItem(atPath: url.path)
        return try XCTUnwrap((attributes[.systemFileNumber] as? NSNumber)?.intValue)
    }

    // MARK: - Taken in whole

    /// 1. The staged folder is at its place with identical bytes, nothing is
    /// left at the staged place, and the list holds ONE step of ONE
    /// `createTree` whose listing is the folder's, with every listed file's
    /// content in the store. MUST FAIL before U4c-1 (nothing taken in).
    func testAStagedFolderIsTakenInAsOneCreateTree() throws {
        let files: [String: Data] = try buildTheStagedFolder()
        let step: JournaledStep = newStep()

        try step.takeInTree(from: staged, at: place)
        try step.make()

        XCTAssertEqual(try filesInside(place), files)
        XCTAssertFalse(FileManager.default.fileExists(atPath: staged.path), "the staged folder was left")
        let stepRecords: [UndoStepRecord] = try records()
        XCTAssertEqual(stepRecords.count, 1)
        let ops: [UndoOp] = try XCTUnwrap(stepRecords.first).step.ops
        XCTAssertEqual(ops.count, 1)
        XCTAssertEqual(ops.first?.knownKind, .createTree)
        XCTAssertEqual(ops.first?.path, UndoTakeInTreeTests.placePath)
        let listingSha: String = try XCTUnwrap(UndoTreeReading.read(at: place).listingSha)
        XCTAssertEqual(ops.first?.listingSha, listingSha)
        let listingData: Data = try XCTUnwrap(journal().readBlob(sha: listingSha))
        let listing: UndoTreeListing = try XCTUnwrap(UndoTreeListing.parse(listingData))
        XCTAssertEqual(listing.files.count, 3)
        for file in listing.files {
            XCTAssertEqual(journal().readBlob(sha: file.sha), files[file.path], "the content of \(file.path) is not held")
        }
        XCTAssertFalse(UndoContractReplay.staysBeside(root), "a staged name was left")
    }

    /// 2. Forward is ONE rename: the folder at its place is the staged
    /// folder itself (same inode), never a copy. MUST FAIL if the door
    /// copies it in or rebuilds it from the blobs.
    func testForwardIsARenameOfTheStagedFolder() throws {
        _ = try buildTheStagedFolder()
        let stagedInode: Int = try inode(of: staged)
        let step: JournaledStep = newStep()

        try step.takeInTree(from: staged, at: place)
        try step.make()

        XCTAssertEqual(try inode(of: place), stagedInode)
    }

    /// 3. Memory: the step holds no file's bytes for a taken-in tree; its
    /// planned tree names the staged place and keeps an empty `contents`,
    /// and its listing was read (hashed) from the disk at planning.
    func testAPlannedTakeInHoldsNoFilesBytes() throws {
        _ = try buildTheStagedFolder()
        let step: JournaledStep = newStep()

        try step.takeInTree(from: staged, at: place)

        XCTAssertEqual(step.plannedTrees.count, 1)
        let tree = try XCTUnwrap(step.plannedTrees.first)
        XCTAssertTrue(tree.contents.isEmpty, "a taken-in tree's bytes are held in memory")
        XCTAssertEqual(tree.takenInFrom?.standardizedFileURL, staged.standardizedFileURL)
        XCTAssertEqual(tree.listing.sha, UndoTreeReading.read(at: staged).listingSha)
    }

    // MARK: - Refused, the staged folder untouched

    /// 4. Something at the place by the time the step is made: refused as a
    /// change since, the staged folder and what is at the place untouched,
    /// and nothing on the list to undo.
    func testSomethingAtThePlaceRefusesAndLeavesTheStagedFolder() throws {
        let files: [String: Data] = try buildTheStagedFolder()
        let step: JournaledStep = newStep()
        try step.takeInTree(from: staged, at: place)
        let theirs: URL = place.appendingPathComponent("theirs.md")
        try FileManager.default.createDirectory(at: place, withIntermediateDirectories: true)
        try Data("theirs\n".utf8).write(to: theirs)

        XCTAssertThrowsError(try step.make()) { error in
            guard case JournaledStepError.refused(let refusal, _) = error else {
                return XCTFail("not refused: \(error)")
            }
            XCTAssertEqual(refusal, .changedSince(firstPath: UndoTakeInTreeTests.placePath, others: 0))
        }

        XCTAssertEqual(try filesInside(staged), files)
        XCTAssertEqual(try filesInside(place), ["theirs.md": Data("theirs\n".utf8)])
        for record in try records() {
            XCTAssertEqual(record.phase, .failed, "a refused take-in left a step to undo")
        }
    }

    /// 4b. The pair re-checked at the rename itself: a place taken after the
    /// check is refused as a change since, and the staged folder stays where
    /// it is. MUST FAIL if the swap renames without looking.
    func testTheSwapRechecksThatThePlaceIsFree() throws {
        let files: [String: Data] = try buildTheStagedFolder()
        let listingSha: String = try XCTUnwrap(UndoTreeReading.read(at: staged).listingSha)
        try FileManager.default.createDirectory(at: place, withIntermediateDirectories: true)
        let target: UndoSwapTarget = UndoSwapTarget(
            url: place, relativePath: UndoTakeInTreeTests.placePath,
            change: .takeInTree(from: staged, listingSha: listingSha, rule: .courseFolder)
        )

        let result: UndoSwapResult = UndoSwap.swap([target], label: "1-apply")

        XCTAssertEqual(result, .refused(.changedSince(firstPath: UndoTakeInTreeTests.placePath, others: 0)))
        XCTAssertEqual(try filesInside(staged), files)
    }

    /// 5. A file in the staged folder changed after planning and before
    /// `make()`: refused, the place still free, the staged folder holding
    /// what it holds now. Judged by content, never times.
    func testAStagedFileChangedAfterPlanningRefusesTheStep() throws {
        _ = try buildTheStagedFolder()
        let step: JournaledStep = newStep()
        try step.takeInTree(from: staged, at: place)
        let changed: URL = staged.appendingPathComponent("section1/index.md")
        try Data("# Section 1, changed\n".utf8).write(to: changed)
        let stagedNow: [String: Data] = try filesInside(staged)

        XCTAssertThrowsError(try step.make()) { error in
            guard case JournaledStepError.refused = error else {
                return XCTFail("not refused: \(error)")
            }
        }

        XCTAssertFalse(FileManager.default.fileExists(atPath: place.path), "the place was taken")
        XCTAssertEqual(try filesInside(staged), stagedNow)
        for record in try records() {
            XCTAssertEqual(record.phase, .failed, "a refused take-in left a step to undo")
        }
    }

    /// 5b. The swap judges the staged folder by its listing: one that no
    /// longer hashes to the planned listing is refused, and stays put.
    func testTheSwapRefusesAStagedFolderWhoseListingChanged() throws {
        _ = try buildTheStagedFolder()
        let listingSha: String = try XCTUnwrap(UndoTreeReading.read(at: staged).listingSha)
        try Data("extra\n".utf8).write(to: staged.appendingPathComponent("extra.md"))
        let target: UndoSwapTarget = UndoSwapTarget(
            url: place, relativePath: UndoTakeInTreeTests.placePath,
            change: .takeInTree(from: staged, listingSha: listingSha, rule: .courseFolder)
        )

        let result: UndoSwapResult = UndoSwap.swap([target], label: "1-apply")

        XCTAssertEqual(result, .refused(.changedSince(firstPath: UndoTakeInTreeTests.placePath, others: 0)))
        XCTAssertFalse(FileManager.default.fileExists(atPath: place.path))
        XCTAssertTrue(FileManager.default.fileExists(atPath: staged.appendingPathComponent("extra.md").path))
    }

    // MARK: - Undo and Redo

    /// 6. Undo leaves nothing at the place and nothing staged; Redo makes
    /// the folder again from the list's content, byte for byte.
    func testUndoTakesItOutAndRedoMakesItAgainFromTheList() throws {
        let files: [String: Data] = try buildTheStagedFolder()
        let step: JournaledStep = newStep()
        try step.takeInTree(from: staged, at: place)
        try step.make()
        let workingRoot: URL = root

        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in workingRoot }), .undone(seq: 1))
        XCTAssertFalse(FileManager.default.fileExists(atPath: place.path), "Undo left the folder")
        XCTAssertFalse(FileManager.default.fileExists(atPath: staged.path), "Undo put it back staged")
        XCTAssertFalse(UndoContractReplay.staysBeside(root), "Undo left a staged name")

        XCTAssertEqual(journal().redoNewest(resolveRoot: { _ in workingRoot }), .redone(seq: 1))
        XCTAssertEqual(try filesInside(place), files)
        XCTAssertFalse(UndoContractReplay.staysBeside(root), "Redo left a staged name")
    }

    // MARK: - Shadow

    /// 7. With the switch off, a list that cannot be written still takes the
    /// folder in (the rename alone), with one trail line saying it went
    /// ahead (`rule.shadow`).
    func testInShadowAListThatCannotBeWrittenStillTakesTheFolderIn() throws {
        JournaledStep.modeOverride = .shadow
        let broken: URL = listFolder.appendingPathComponent("broken", isDirectory: true)
        try FileManager.default.createDirectory(at: broken, withIntermediateDirectories: true)
        try Data("not a folder".utf8).write(to: broken.appendingPathComponent("undo"))
        UndoJournalLocation.folderOverride = broken.appendingPathComponent("undo", isDirectory: true)
        var lines: [UndoUnrecordedChange] = []
        UndoTrailHook.couldNotRecordLine = { _, _, _, change, _ in
            lines.append(change)
        }
        let files: [String: Data] = try buildTheStagedFolder()
        let stagedInode: Int = try inode(of: staged)
        let step: JournaledStep = newStep()

        try step.takeInTree(from: staged, at: place)
        try step.make()

        XCTAssertEqual(try filesInside(place), files)
        XCTAssertEqual(try inode(of: place), stagedInode, "taken in by anything but a rename")
        XCTAssertFalse(FileManager.default.fileExists(atPath: staged.path))
        XCTAssertEqual(lines, [.wentAhead])
    }
}
