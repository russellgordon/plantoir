import XCTest
@testable import QuartzTeachers

/// u7-5a of #899 (ORDER section 13, 2026-12-13): one op kind,
/// `replaceContents`, says that a course folder's CONTENTS were replaced in
/// place, the folder itself never moved (it is Obsidian's vault). The
/// contents before are held by one zip (the restore's safety archive) and
/// the contents after by another (the backup). Undo and Redo each run the
/// one staged swap #909 built (`RestoreSwap.restore`) with the other zip;
/// recovery settles a stopped one with `RestoreSettle` first.
/// `contracts/file-formats.json` -> `undoJournal.opKinds.replaceContents`;
/// `contracts/shared-rules.json` -> `undo.replaceContentsCases`.
///
/// Steps are made by hand here: no door records this op yet (u7-5b does).
@MainActor
final class UndoReplaceContentsTests: XCTestCase {

    // MARK: - Stored properties

    var listFolder: URL = FileManager.default.temporaryDirectory

    var root: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore = ActivityTrail.store

    static let placePath: String = "courses/TST1O"

    /// The course as it was before the restore: three items at its top.
    static let contentsBefore: [String: String] = [
        "course_config.json": "{\"course_code\": \"TST1O\", \"said\": \"before\"}\n",
        "section1/Day 1.md": "# Day 1\n\nAs it was.\n",
        "shared/Notes.md": "# Notes\n\nKept before.\n",
    ]

    /// The backup's contents, put in by the restore.
    static let contentsAfter: [String: String] = [
        "course_config.json": "{\"course_code\": \"TST1O\", \"said\": \"after\"}\n",
        "section1/Day 1.md": "# Day 1\n\nFrom the backup.\n",
        "section1/Day 2.md": "# Day 2\n\nOnly in the backup.\n",
    ]

    /// Left out of every archive below the top, held by the leftOut zip.
    static let leftOutPage: String = "section1/node_modules/pkg/index.js"

    static let goneProcess: UndoProcess = UndoProcess(host: "", pid: 2_000_000_003, name: "gone", started: "1.000000")

    // MARK: - Computed properties

    var coursesFolder: URL {
        return root.appendingPathComponent("courses", isDirectory: true)
    }

    var place: URL {
        return coursesFolder.appendingPathComponent("TST1O", isDirectory: true)
    }

    var safetyArchiveRelative: String {
        return "courses/_backups/TST1O/TST1O_archive_2026-12-13_090000.zip"
    }

    var backupRelative: String {
        return "courses/_backups/TST1O/TST1O_backup_2026-11-01_090000_assistant-section1.zip"
    }

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        let unique: String = UUID().uuidString
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-replace-contents-list-\(unique)", isDirectory: true)
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-replace-contents-\(unique)", isDirectory: true)
        try FileManager.default.createDirectory(at: coursesFolder, withIntermediateDirectories: true)
        UndoJournalLocation.folderOverride = listFolder
        JournaledStep.modeOverride = .live
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent(".trail"))
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        JournaledStep.modeOverride = nil
        ActivityTrail.store = previousTrail
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - Helpers

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    func resolve() -> (UndoWorkingFolder) -> URL? {
        let workingRoot: URL = root
        return { _ in workingRoot }
    }

    func write(_ contents: [String: String], into folder: URL) throws {
        for (path, text) in contents {
            let url: URL = folder.appendingPathComponent(path)
            try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
            try Data(text.utf8).write(to: url)
        }
    }

    /// A folder zipped by ditto with its parent, as Plantoir zips a course.
    func zip(_ folder: URL, to zipURL: URL) throws {
        try FileManager.default.createDirectory(at: zipURL.deletingLastPathComponent(), withIntermediateDirectories: true)
        let zipper: Process = Process()
        zipper.executableURL = URL(fileURLWithPath: "/usr/bin/ditto")
        zipper.arguments = ["-c", "-k", "--keepParent", folder.path, zipURL.path]
        try zipper.run()
        zipper.waitUntilExit()
        XCTAssertEqual(zipper.terminationStatus, 0)
    }

    func identity(of url: URL) throws -> UndoFileIdentity {
        guard case .file(let identity) = UndoFileIdentity.read(atPath: url.path) else {
            throw NSError(domain: "UndoReplaceContentsTests", code: 1)
        }
        return identity
    }

    func fileNumber(of url: URL) -> UInt64 {
        var information: stat = stat()
        _ = lstat(url.path, &information)
        return UInt64(information.st_ino)
    }

    /// The course folder's files and their text, `.DS_Store` aside.
    func contentsOfThePlace() -> [String: String] {
        var found: [String: String] = [:]
        guard let walker = FileManager.default.enumerator(at: place, includingPropertiesForKeys: [.isRegularFileKey]) else {
            return found
        }
        let prefix: String = place.standardizedFileURL.resolvingSymlinksInPath().path + "/"
        while let entry = walker.nextObject() as? URL {
            let values: URLResourceValues? = try? entry.resourceValues(forKeys: [.isRegularFileKey])
            if values?.isRegularFile != true || entry.lastPathComponent == ".DS_Store" {
                continue
            }
            let full: String = entry.standardizedFileURL.resolvingSymlinksInPath().path
            let inside: String = full.hasPrefix(prefix) ? String(full.dropFirst(prefix.count)) : full
            found[inside] = String(decoding: (try? Data(contentsOf: entry)) ?? Data(), as: UTF8.self)
        }
        return found
    }

    func expected(_ contents: [String: String], withLeftOut: Bool) -> [String: String] {
        var result: [String: String] = contents
        if withLeftOut {
            result[UndoReplaceContentsTests.leftOutPage] = "left out\n"
        }
        return result
    }

    /// The step made by hand: the course holds `contentsBefore`, its safety
    /// archive is zipped (without what archives leave out, which goes in a
    /// leftOut zip), the backup holds `contentsAfter`; the step is begun,
    /// the contents replaced by the op's own forward move, and applied.
    @discardableResult
    func makeTheStep(withLeftOut: Bool = false, archiveListsDifferently: Bool = false) throws -> (seq: Int, op: UndoOp) {
        var before: [String: String] = UndoReplaceContentsTests.contentsBefore
        try write(before, into: place)
        // The safety archive: the course without what archives leave out.
        let archiveSource: URL = root.appendingPathComponent("archive-source/TST1O", isDirectory: true)
        var archived: [String: String] = before
        if archiveListsDifferently {
            archived["shared/Notes.md"] = nil
        }
        try write(archived, into: archiveSource)
        try zip(archiveSource, to: root.appendingPathComponent(safetyArchiveRelative))
        var leftOut: UndoHeldLeftOut? = nil
        if withLeftOut {
            before[UndoReplaceContentsTests.leftOutPage] = "left out\n"
            try write([UndoReplaceContentsTests.leftOutPage: "left out\n"], into: place)
            let held: CourseArchiver.LeftOutOfTheArchive = UndoReplaceContents.leftOutToHold(inCourseAt: place)
            XCTAssertEqual(held.held, ["section1/node_modules"])
            let heldZip: URL = try XCTUnwrap(try CourseArchiver.holdLeftOut(held.held, ofFolderAt: place, workingFolderURL: root))
            let heldRelative: String = UndoHeldByZip.heldPlace + "/" + heldZip.lastPathComponent
            leftOut = UndoHeldLeftOut(zip: heldRelative, identity: try identity(of: heldZip))
        }
        let listingBefore: UndoTreeListing = try XCTUnwrap(UndoReplaceContents.listing(ofCourseAt: place))
        // The backup.
        let backupSource: URL = root.appendingPathComponent("backup-source/TST1O", isDirectory: true)
        try write(UndoReplaceContentsTests.contentsAfter, into: backupSource)
        try zip(backupSource, to: root.appendingPathComponent(backupRelative))
        let listingAfter: UndoTreeListing = try XCTUnwrap(UndoReplaceContents.listing(ofCourseAt: backupSource))

        let beforeSide: UndoContentsSide = UndoContentsSide(
            zip: safetyArchiveRelative, identity: try identity(of: root.appendingPathComponent(safetyArchiveRelative)),
            inZip: "TST1O", listingSha: listingBefore.sha
        )
        let afterSide: UndoContentsSide = UndoContentsSide(
            zip: backupRelative, identity: try identity(of: root.appendingPathComponent(backupRelative)),
            inZip: "TST1O", listingSha: listingAfter.sha
        )
        let op: UndoOp = UndoOp.replaceContents(
            path: UndoReplaceContentsTests.placePath, before: beforeSide, after: afterSide, leftOut: leftOut, addOns: nil
        )
        let draft: UndoOpsDraft = UndoContractKinds.draft(
            ops: [op], blobs: [listingBefore.data, listingAfter.data], root: root, action: "restoreBackup"
        )
        let seq: Int = try JournaledWrite.beginOps(draft, in: journal(), mode: .live)
        let stepID: String = "\(try journal().computerID())-\(seq)"
        try UndoReplaceContents.perform(op, direction: .forward, root: root, journalStep: stepID)
        JournaledWrite.finish(seq: seq, with: .applied, phase: nil, reason: nil, in: journal(), mode: .live)
        XCTAssertEqual(contentsOfThePlace().keys.sorted(), expected(UndoReplaceContentsTests.contentsAfter, withLeftOut: false).keys.sorted(),
                       "the step's own forward move put the backup in")
        return (seq: seq, op: op)
    }

    func word(_ outcome: UndoOutcome) -> String {
        switch outcome {
        case .undone:
            return "undone"
        case .redone:
            return "redone"
        case .notAvailable:
            return "greyed"
        default:
            return "\(outcome)"
        }
    }

    // MARK: - Tests: reading and writing

    /// 1. One `replaceContents` reads and writes back byte for byte; a path
    /// that is not a course's own folder, a listing missing from blobs, or a
    /// side with an extra key is unreadable.
    func testTheOpReadsAndWritesBackByteForByte() throws {
        let side: String = "{\"identity\":{\"fileNumber\":7,\"modified\":1765616400123456789,\"size\":10},\"inZip\":\"TST1O\",\"listingSha\":\"%@\",\"zip\":\"courses/_backups/TST1O/a.zip\"}"
        let shaBefore: String = String(repeating: "a", count: 64)
        let shaAfter: String = String(repeating: "b", count: 64)
        func opText(path: String, blobs: [String], extraKey: Bool) -> String {
            var afterSide: String = String(format: side, shaAfter)
            if extraKey {
                afterSide = afterSide.replacingOccurrences(of: "\"zip\":", with: "\"extra\":1,\"zip\":")
            }
            var blobList: [String] = []
            for blob in blobs {
                blobList.append("\"" + blob + "\"")
            }
            return "{\"after\":" + afterSide + ",\"before\":" + String(format: side, shaBefore)
                + ",\"blobs\":[" + blobList.joined(separator: ",") + "],\"kind\":\"replaceContents\",\"path\":\"" + path + "\"}"
        }
        let good: String = opText(path: "courses/TST1O", blobs: [shaBefore, shaAfter], extraKey: false)
        let read: UndoOp = try JSONDecoder().decode(UndoOp.self, from: Data(good.utf8))
        XCTAssertTrue(read.isReadable)
        XCTAssertEqual(read.knownKind, .replaceContents)
        let encoder: JSONEncoder = JSONEncoder()
        encoder.outputFormatting = [.sortedKeys, .withoutEscapingSlashes]
        let again: Data = try encoder.encode(read)
        let reread: UndoOp = try JSONDecoder().decode(UndoOp.self, from: again)
        XCTAssertEqual(try encoder.encode(reread), again, "written back byte for byte")
        XCTAssertEqual(reread.contentsBefore?.listingSha, shaBefore)
        XCTAssertEqual(reread.contentsAfter?.listingSha, shaAfter)

        let section: UndoOp = try JSONDecoder().decode(UndoOp.self, from: Data(opText(path: "courses/TST1O/section1", blobs: [shaBefore, shaAfter], extraKey: false).utf8))
        XCTAssertFalse(section.isReadable, "a section folder is not a course's own folder")
        let missing: UndoOp = try JSONDecoder().decode(UndoOp.self, from: Data(opText(path: "courses/TST1O", blobs: [shaBefore], extraKey: false).utf8))
        XCTAssertFalse(missing.isReadable, "a listing missing from blobs")
        let extra: UndoOp = try JSONDecoder().decode(UndoOp.self, from: Data(opText(path: "courses/TST1O", blobs: [shaBefore, shaAfter], extraKey: true).utf8))
        XCTAssertFalse(extra.isReadable, "a side with an extra key")
    }

    // MARK: - Tests: Undo and Redo

    /// 2. Undo puts the contents before back in the same folder; 4. both
    /// zips stay where they were.
    func testUndoPutsTheContentsBeforeBackInTheSameFolder() throws {
        try makeTheStep()
        let folderNumber: UInt64 = fileNumber(of: place)
        XCTAssertEqual(word(journal().undoNewest(resolveRoot: resolve())), "undone")
        XCTAssertEqual(contentsOfThePlace(), UndoReplaceContentsTests.contentsBefore)
        XCTAssertEqual(fileNumber(of: place), folderNumber, "the folder itself never moved")
        XCTAssertEqual(UndoReplaceContents.listing(ofCourseAt: place)?.sha, try XCTUnwrap(stepOp()).contentsBefore?.listingSha)
        XCTAssertTrue(FileManager.default.fileExists(atPath: root.appendingPathComponent(safetyArchiveRelative).path))
        XCTAssertTrue(FileManager.default.fileExists(atPath: root.appendingPathComponent(backupRelative).path))
    }

    /// 2. Undo puts back what the archive left out, from the leftOut zip.
    func testUndoPutsBackWhatTheArchiveLeftOut() throws {
        try makeTheStep(withLeftOut: true)
        XCTAssertEqual(word(journal().undoNewest(resolveRoot: resolve())), "undone")
        XCTAssertEqual(contentsOfThePlace(), expected(UndoReplaceContentsTests.contentsBefore, withLeftOut: true))
    }

    /// 3. Redo puts the backup's contents in again, the same folder; 4. both
    /// zips stay.
    func testRedoPutsTheContentsAfterBackInTheSameFolder() throws {
        try makeTheStep()
        let folderNumber: UInt64 = fileNumber(of: place)
        XCTAssertEqual(word(journal().undoNewest(resolveRoot: resolve())), "undone")
        XCTAssertEqual(word(journal().redoNewest(resolveRoot: resolve())), "redone")
        XCTAssertEqual(contentsOfThePlace(), UndoReplaceContentsTests.contentsAfter)
        XCTAssertEqual(fileNumber(of: place), folderNumber)
        XCTAssertTrue(FileManager.default.fileExists(atPath: root.appendingPathComponent(safetyArchiveRelative).path))
        XCTAssertTrue(FileManager.default.fileExists(atPath: root.appendingPathComponent(backupRelative).path))
    }

    // MARK: - Tests: greyed

    /// 5. A page edited, or a file added, since the step: Undo greyed.
    func testAPageEditedOrAFileAddedSinceGreysUndo() throws {
        try makeTheStep()
        try Data("# Day 1\n\nEdited since.\n".utf8).write(to: place.appendingPathComponent("section1/Day 1.md"))
        XCTAssertEqual(word(journal().undoNewest(resolveRoot: resolve())), "greyed")
        XCTAssertEqual(contentsOfThePlace()["section1/Day 1.md"], "# Day 1\n\nEdited since.\n", "nothing written")
        try Data("# Day 1\n\nFrom the backup.\n".utf8).write(to: place.appendingPathComponent("section1/Day 1.md"))
        try Data("new".utf8).write(to: place.appendingPathComponent("shared-new.md"))
        XCTAssertEqual(word(journal().undoNewest(resolveRoot: resolve())), "greyed")
        try FileManager.default.removeItem(at: place.appendingPathComponent("shared-new.md"))
        XCTAssertEqual(word(journal().undoNewest(resolveRoot: resolve())), "undone", "the list was kept")
    }

    /// 2. The staged contents are checked before the first move: a safety
    /// archive that does not hold the course as listed moves nothing, and
    /// the attempt is greyed.
    func testContentsThatListDifferentlyMoveNothing() throws {
        try makeTheStep(archiveListsDifferently: true)
        let folderNumber: UInt64 = fileNumber(of: place)
        XCTAssertEqual(word(journal().undoNewest(resolveRoot: resolve())), "greyed")
        XCTAssertEqual(contentsOfThePlace(), UndoReplaceContentsTests.contentsAfter, "nothing moved")
        XCTAssertEqual(fileNumber(of: place), folderNumber)
        let restoringPath: String = RestoreSwap.restoringFolder(coursesFolder).path
        XCTAssertEqual((try? FileManager.default.contentsOfDirectory(atPath: restoringPath))?.count ?? 0, 0, "no staging left")
    }

    /// 6. The backup trashed: Redo greyed; the safety archive changed:
    /// Undo greyed.
    func testAZipGoneOrChangedGreysItsDirection() throws {
        try makeTheStep()
        let archive: URL = root.appendingPathComponent(safetyArchiveRelative)
        let copy: URL = root.appendingPathComponent("copy.zip")
        try FileManager.default.copyItem(at: archive, to: copy)
        try FileManager.default.removeItem(at: archive)
        try FileManager.default.moveItem(at: copy, to: archive)
        XCTAssertEqual(word(journal().undoNewest(resolveRoot: resolve())), "greyed", "a copy of the safety archive is not that zip")
        XCTAssertEqual(contentsOfThePlace(), UndoReplaceContentsTests.contentsAfter)
    }

    func testTheBackupTrashedGreysRedo() throws {
        try makeTheStep()
        XCTAssertEqual(word(journal().undoNewest(resolveRoot: resolve())), "undone")
        try FileManager.default.removeItem(at: root.appendingPathComponent(backupRelative))
        XCTAssertEqual(word(journal().redoNewest(resolveRoot: resolve())), "greyed")
        XCTAssertEqual(contentsOfThePlace(), UndoReplaceContentsTests.contentsBefore, "nothing written")
    }

    // MARK: - Tests: recovery

    /// 7. An Undo stopped part way (its restore record left at `swapping`
    /// after k moves, its process gone): recovery settles the course with
    /// `RestoreSettle` first, so the folder is whole before or whole after,
    /// and then judges the step by it. For every k of a three-item course,
    /// and for a record that reached `done`.
    func testAStoppedUndoIsSettledFirstThenJudged() async throws {
        var k: Int = 0
        var lastMoveCount: Int = 1
        while k <= lastMoveCount + 1 {
            try await setUpAgain()
            let made: (seq: Int, op: UndoOp) = try makeTheStep()
            let reachedDone: Bool = k == lastMoveCount + 1
            lastMoveCount = try leaveAStoppedUndo(seq: made.seq, op: made.op, movesMade: reachedDone ? Int.max : k, done: reachedDone)
            try journal().withLock { writer in
                _ = UndoRecovery.run(writer, mode: .live, resolveRoot: { _ in self.root })
            }
            let now: [String: String] = contentsOfThePlace()
            let restoring: URL = RestoreSwap.restoringFolder(coursesFolder)
            XCTAssertFalse(RestoreSwap.itemExists(at: restoring.appendingPathComponent("stopped")), "k \(k)")
            if reachedDone {
                XCTAssertEqual(now, UndoReplaceContentsTests.contentsBefore, "done: whole before (k \(k))")
                XCTAssertEqual(word(journal().redoNewest(resolveRoot: resolve())), "redone", "judged undone (k \(k))")
            } else {
                XCTAssertEqual(now, UndoReplaceContentsTests.contentsAfter, "put back: whole after (k \(k))")
                XCTAssertEqual(word(journal().undoNewest(resolveRoot: resolve())), "undone", "judged not undone (k \(k))")
            }
            k += 1
        }
    }

    // MARK: - Tests: pruning

    /// 8. Every zip the step names is held from Plantoir's prunes while the
    /// step is on the list; the leftOut zip goes once it leaves.
    func testTheZipsAreNamedWhileOnTheListAndLeftOutGoesAfter() throws {
        try makeTheStep(withLeftOut: true)
        let op: UndoOp = try XCTUnwrap(stepOp())
        let named: Set<String> = UndoHeldByZip.zipsNamedOnTheList(journal(), root: root)
        let leftOutZip: URL = root.appendingPathComponent(try XCTUnwrap(op.leftOut).zip)
        for zipURL in [root.appendingPathComponent(safetyArchiveRelative), root.appendingPathComponent(backupRelative), leftOutZip] {
            XCTAssertTrue(named.contains(zipURL.standardizedFileURL.path), zipURL.lastPathComponent)
        }
        XCTAssertEqual(word(journal().undoNewest(resolveRoot: resolve())), "undone")
        _ = try UndoContractKinds.moveAPage(
            from: "courses/OTHER/a.md", to: "courses/OTHER/b.md", root: root, journal: journal(), places: UndoMemoryPlaces()
        )
        XCTAssertFalse(FileManager.default.fileExists(atPath: leftOutZip.path), "the leftOut zip goes with its step")
        XCTAssertTrue(FileManager.default.fileExists(atPath: root.appendingPathComponent(safetyArchiveRelative).path))
        XCTAssertTrue(FileManager.default.fileExists(atPath: root.appendingPathComponent(backupRelative).path))
    }

    // MARK: - Tests: the contract

    func testEveryReplaceContentsCaseJudgesAsTheContractSays() throws {
        let url: URL = UndoHeldByZipTests.contractsFolder.appendingPathComponent("shared-rules.json")
        let top: [String: Any] = try XCTUnwrap(JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any])
        let undo: [String: Any] = try XCTUnwrap(top["undo"] as? [String: Any])
        let rows: [[String: Any]] = try XCTUnwrap(undo["replaceContentsCases"] as? [[String: Any]])
        XCTAssertGreaterThan(rows.count, 0)
        func zipAnswer(_ word: String) -> UndoHeldByAnswer? {
            switch word {
            case "same":
                return .available
            case "gone":
                return .zipGone
            case "changed":
                return .zipChanged
            default:
                return nil
            }
        }
        for row in rows {
            let name: String = try XCTUnwrap(row["name"] as? String)
            let direction: UndoDirection = (row["direction"] as? String) == "undo" ? .backward : .forward
            let listingWord: String = try XCTUnwrap(row["listing"] as? String)
            var listing: UndoOpState = .neither
            if listingWord == "before" {
                listing = .before
            } else if listingWord == "after" {
                listing = .after
            }
            let answer: Bool = UndoReplaceContents.isAvailable(
                direction: direction,
                listing: listing,
                beforeZip: try XCTUnwrap(zipAnswer(try XCTUnwrap(row["beforeZip"] as? String))),
                afterZip: try XCTUnwrap(zipAnswer(try XCTUnwrap(row["afterZip"] as? String))),
                leftOutZip: zipAnswer(try XCTUnwrap(row["leftOutZip"] as? String)),
                unsettled: try XCTUnwrap(row["unsettled"] as? Bool)
            )
            let expect: String = try XCTUnwrap(row["expect"] as? String)
            XCTAssertEqual(answer ? (row["direction"] as? String ?? "") : "greyed", expect, name)
        }
    }

    // MARK: - Helpers: recovery

    func stepOp() -> UndoOp? {
        guard let fold = try? journal().read() else {
            return nil
        }
        for record in fold.stepsOnTheList {
            for op in record.step.ops where op.knownKind == .replaceContents {
                return op
            }
        }
        return nil
    }

    func setUpAgain() async throws {
        try await tearDown()
        try await setUp()
    }

    /// An Undo of `seq` killed part way, built on disk as a kill leaves it:
    /// the step `undoing` by a process that is gone, and a restore record
    /// naming the step, at `swapping` (or `done`) with the first
    /// `movesMade` moves made. Gives back how many moves the swap plans.
    func leaveAStoppedUndo(seq: Int, op: UndoOp, movesMade: Int, done: Bool) throws -> Int {
        let dying: UndoJournal = UndoJournal(
            folderURL: listFolder, process: UndoReplaceContentsTests.goneProcess, processIsAlive: { _ in false }
        )
        try dying.withLock { writer in
            try writer.append(UndoEventLine(seq: seq, event: .undoing, process: UndoReplaceContentsTests.goneProcess))
            try writer.sync()
        }
        let fileManager: FileManager = FileManager.default
        let staging: URL = RestoreSwap.restoringFolder(coursesFolder).appendingPathComponent(UUID().uuidString)
        let unpacked: URL = staging.appendingPathComponent("backup")
        try fileManager.createDirectory(at: unpacked, withIntermediateDirectories: true)
        let side: UndoContentsSide = try XCTUnwrap(op.contentsBefore)
        let payload: URL = try RestoreSwap.unpack(root.appendingPathComponent(side.zip), named: "TST1O", into: unpacked)
        let aside: URL = staging.appendingPathComponent("as-it-was")
        try fileManager.createDirectory(at: aside, withIntermediateDirectories: true)
        let moves: [RestoreSwap.Move] = try RestoreSwap.planCourseSwap(
            courseURL: place, payloadURL: payload, asideURL: aside,
            coursesDirectoryURL: coursesFolder, keptInPlace: WholeCourseRestore.keptInPlace
        )
        var record: RestoreSwap.Record = RestoreSwap.Record(
            course: "TST1O",
            backup: (side.zip as NSString).lastPathComponent,
            archive: nil,
            phase: done ? .done : .swapping,
            moves: moves,
            computer: SharedMediaStore.thisComputer,
            owner: try StagedRestore.goneOwner(),
            writtenAt: RestoreSettle.momentText(Date())
        )
        record.journalStep = "\(try journal().computerID())-\(seq)"
        record.keepsWhatWasReplaced = true
        try RestoreSwap.writeRecord(record, to: staging.appendingPathComponent(RestoreSwap.recordName), flushes: false)
        var made: Int = 0
        for move in moves where made < movesMade {
            let to: URL = RestoreSwap.absolute(move.to, in: coursesFolder)
            try fileManager.createDirectory(at: to.deletingLastPathComponent(), withIntermediateDirectories: true)
            try fileManager.moveItem(at: RestoreSwap.absolute(move.from, in: coursesFolder), to: to)
            made += 1
        }
        return moves.count
    }
}
