import XCTest
@testable import QuartzTeachers

/// u7-2 of #899 (director decision D1, 2026-12-12: `heldBy`): a folder
/// taken out (`removeTree`) or made (`createTree`) whose content is held by
/// a zip Plantoir made is one op. Undo makes it again from that very zip,
/// unzipped beside the place and renamed in; a zip gone, replaced by a copy
/// or holding another folder leaves the step greyed, never refused
/// (Russell's ruling 2 of 2026-12-11); recovery removes what a killed unzip
/// left; the prunes keep a zip a step on the list names.
/// `contracts/shared-rules.json` -> `undo.heldByCases`, replayed row by row.
///
/// Every step is made LIVE, in folders under the temporary directory only.
@MainActor
final class UndoHeldByZipTests: XCTestCase {

    // MARK: - Stored properties

    var listFolder: URL = FileManager.default.temporaryDirectory

    var root: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore = ActivityTrail.store

    static let placePath: String = "courses/TST1O"

    static let pages: [String: String] = [
        "section1/Day 1.md": "# Day 1\n\nFirst class.\n",
        "section1/Day 2.md": "# Day 2\n\nSecond class.\n",
    ]

    static let backupName: String = "TST1O_backup_2026-11-01_090000_assistant-section1.zip"

    // MARK: - Computed properties

    var coursesFolder: URL {
        return root.appendingPathComponent("courses", isDirectory: true)
    }

    var place: URL {
        return coursesFolder.appendingPathComponent("TST1O", isDirectory: true)
    }

    var backupsFolder: URL {
        return coursesFolder.appendingPathComponent("_backups/TST1O", isDirectory: true)
    }

    /// What any unzip would leave beside the place, whatever its step.
    var leftBesideThePlace: [String] {
        var found: [String] = []
        let names: [String] = (try? FileManager.default.contentsOfDirectory(atPath: coursesFolder.path)) ?? []
        for name in names where name.hasPrefix(".TST1O.plantoir-undo-") {
            found.append(name)
        }
        return found
    }

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        let unique: String = UUID().uuidString
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-held-by-zip-list-\(unique)", isDirectory: true)
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-held-by-zip-\(unique)", isDirectory: true)
        try FileManager.default.createDirectory(at: coursesFolder, withIntermediateDirectories: true)
        UndoJournalLocation.folderOverride = listFolder
        JournaledStep.modeOverride = .live
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent(".trail"))
    }

    override func tearDown() async throws {
        UndoKillPoints.hook = nil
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

    /// A journal whose process is gone: what a killed Undo leaves behind.
    func dyingJournal() -> UndoJournal {
        return UndoJournal(
            folderURL: listFolder,
            process: UndoContractReplay.goneProcess,
            processIsAlive: { process in process.pid != UndoContractReplay.goneProcess.pid }
        )
    }

    func resolve() -> (UndoWorkingFolder) -> URL? {
        let workingRoot: URL = root
        return { _ in workingRoot }
    }

    func writeTheCourse(leavingOut: String? = nil) throws {
        for (path, text) in UndoHeldByZipTests.pages where path != leavingOut {
            let url: URL = place.appendingPathComponent(path)
            try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
            try Data(text.utf8).write(to: url)
        }
    }

    /// The course zipped by ditto with its parent, as Plantoir zips one.
    func zipTheCourse(to zipURL: URL) throws {
        try FileManager.default.createDirectory(at: zipURL.deletingLastPathComponent(), withIntermediateDirectories: true)
        let zipper: Process = Process()
        zipper.executableURL = URL(fileURLWithPath: "/usr/bin/ditto")
        zipper.arguments = ["-c", "-k", "--keepParent", place.path, zipURL.path]
        try zipper.run()
        zipper.waitUntilExit()
        XCTAssertEqual(zipper.terminationStatus, 0)
    }

    func listingOfTheCourse() throws -> UndoTreeListing {
        let reading: UndoTreeReading = UndoTreeReading.read(
            at: place, rule: UndoTreeListing.Rule.forPlace(UndoHeldByZipTests.placePath)
        )
        guard case .tree(let listing, _) = reading else {
            throw NSError(domain: "UndoHeldByZipTests", code: 1)
        }
        return listing
    }

    func identity(of url: URL) throws -> UndoFileIdentity {
        guard case .file(let identity) = UndoFileIdentity.read(atPath: url.path) else {
            throw NSError(domain: "UndoHeldByZipTests", code: 2)
        }
        return identity
    }

    func assertTheCourseIsThere(_ file: StaticString = #filePath, line: UInt = #line) {
        for (path, text) in UndoHeldByZipTests.pages {
            let data: Data? = FileManager.default.contents(atPath: place.appendingPathComponent(path).path)
            XCTAssertEqual(data, Data(text.utf8), "\(path) byte for byte", file: file, line: line)
        }
    }

    func assertTheCourseIsAbsent(_ file: StaticString = #filePath, line: UInt = #line) {
        XCTAssertFalse(FileManager.default.fileExists(atPath: place.path), "nothing at the place", file: file, line: line)
    }

    /// The step a row makes: the course taken out (`removeTree`) or made
    /// from the zip (`createTree`), the zip as `zipState` says. Gives back
    /// the zip's URL.
    @discardableResult
    func makeTheStep(kind: String, zipState: String) throws -> URL {
        let inTheHeldPlace: Bool = zipState == "inTheHeldPlace"
        let zipRelative: String = inTheHeldPlace
            ? UndoHeldByZip.heldPlace + "/" + UndoHeldByZipTests.backupName
            : "courses/_backups/TST1O/" + UndoHeldByZipTests.backupName
        let zipURL: URL = root.appendingPathComponent(zipRelative)
        if zipState == "listsDifferently" {
            // The zip holds the course without its second page; the folder
            // taken out holds both.
            try writeTheCourse(leavingOut: "section1/Day 2.md")
            try zipTheCourse(to: zipURL)
            try writeTheCourse()
        } else {
            try writeTheCourse()
            try zipTheCourse(to: zipURL)
        }
        let listing: UndoTreeListing = try listingOfTheCourse()
        let undoKind: UndoOpKind = kind == "createTree" ? .createTree : .removeTree
        var op: UndoOp = UndoOp.tree(undoKind, path: UndoHeldByZipTests.placePath, listing: listing)
        var blobs: [Data] = [listing.data]
        if zipState == "none" {
            for (_, text) in UndoHeldByZipTests.pages {
                blobs.append(Data(text.utf8))
            }
        } else {
            op.blobs = [listing.sha]
            op.heldBy = UndoHeldBy(zip: zipRelative, identity: try identity(of: zipURL), inZip: "TST1O")
        }
        var draft: UndoOpsDraft = UndoContractKinds.draft(ops: [op], blobs: blobs, root: root, action: "removeCourse")
        if undoKind == .createTree {
            // A restore: the folder unzipped beside the place, then taken in.
            let staging: URL = coursesFolder.appendingPathComponent(".TST1O.restore-staging", isDirectory: true)
            try FileManager.default.createDirectory(at: staging, withIntermediateDirectories: true)
            try FileManager.default.moveItem(at: place, to: staging.appendingPathComponent("TST1O"))
            draft.takenIn[UndoHeldByZipTests.placePath] = staging.appendingPathComponent("TST1O")
            let outcome: JournaledWriteOutcome = JournaledWrite.perform(ops: draft, in: journal(), mode: .live)
            try? FileManager.default.removeItem(at: staging)
            guard case .applied = outcome else {
                XCTFail("the restore step was not made: \(outcome)")
                return zipURL
            }
            assertTheCourseIsThere()
        } else {
            let outcome: JournaledWriteOutcome = JournaledWrite.perform(ops: draft, in: journal(), mode: .live)
            guard case .applied = outcome else {
                XCTFail("the remove step was not made: \(outcome)")
                return zipURL
            }
            assertTheCourseIsAbsent()
        }
        if zipState == "gone" {
            try FileManager.default.removeItem(at: zipURL)
        }
        if zipState == "anIdenticalCopy" {
            let copy: URL = root.appendingPathComponent("copy.zip")
            try FileManager.default.copyItem(at: zipURL, to: copy)
            try FileManager.default.removeItem(at: zipURL)
            try FileManager.default.moveItem(at: copy, to: zipURL)
        }
        return zipURL
    }

    func seqOfTheStepUndoWouldTake() -> Int? {
        guard let offer = try? journal().offer(), case .step(let record) = offer.undo else {
            return nil
        }
        return record.step.seq
    }

    func seqOfTheStepRedoWouldTake() -> Int? {
        guard let offer = try? journal().offer(), case .step(let record) = offer.redo else {
            return nil
        }
        return record.step.seq
    }

    /// One row of `undo.heldByCases`, run and judged.
    func replay(_ row: [String: Any]) throws {
        let name: String = try XCTUnwrap(row["name"] as? String)
        let kind: String = try XCTUnwrap(row["kind"] as? String)
        let zipState: String = try XCTUnwrap(row["zip"] as? String)
        let steps: [String] = try XCTUnwrap(row["then"] as? [String])
        let expect: String = try XCTUnwrap(row["expect"] as? String)
        let folderEndsAt: String = try XCTUnwrap(row["folderEndsAt"] as? String)
        let zipURL: URL = try makeTheStep(kind: kind, zipState: zipState)
        var last: String = ""
        for (index, step) in steps.enumerated() {
            if zipState == "goneBeforeTheLast" && index == steps.count - 1 {
                try FileManager.default.removeItem(at: zipURL)
            }
            switch step {
            case "undo":
                let before: Int? = seqOfTheStepUndoWouldTake()
                let outcome: UndoOutcome = journal().undoNewest(resolveRoot: resolve())
                last = word(outcome)
                if last == "greyed" {
                    XCTAssertEqual(seqOfTheStepUndoWouldTake(), before, "\(name): the step still offered")
                }
            case "redo":
                let before: Int? = seqOfTheStepRedoWouldTake()
                let outcome: UndoOutcome = journal().redoNewest(resolveRoot: resolve())
                last = word(outcome)
                if last == "greyed" {
                    XCTAssertEqual(seqOfTheStepRedoWouldTake(), before, "\(name): the step still offered")
                }
            case "undoKilledAfterTheUnzip":
                UndoKillPoints.hook = { point in point == .afterTheUnzip }
                // Killed: the process that unzipped is gone, so recovery
                // knows the unzip folder is no one's (C-L1 of the review of
                // u7-8 to u7-10).
                last = word(dyingJournal().undoNewest(resolveRoot: resolve()))
                UndoKillPoints.hook = nil
                XCTAssertFalse(leftBesideThePlace.isEmpty, "\(name): the unzip was left beside the place")
            case "recover":
                let workingRoot: URL = root
                try journal().withLock { writer in
                    _ = UndoRecovery.run(writer, mode: .live, resolveRoot: { _ in workingRoot })
                }
            case "pruneBackups":
                for daysAgo in 1...6 {
                    let stamp: String = ArchiveStamp.text(for: Date().addingTimeInterval(-86_400 * Double(daysAgo)))
                    let name: String = "TST1O_backup_\(stamp)_assistant-section1.zip"
                    try Data("planted".utf8).write(to: backupsFolder.appendingPathComponent(name))
                }
                CourseArchiver.pruneBackups(forCourseCode: "TST1O", coursesDirectoryURL: coursesFolder, undoJournal: journal())
                last = FileManager.default.fileExists(atPath: zipURL.path) ? "kept" : "zipDeleted"
            case "stepsAfter:1":
                _ = try UndoContractKinds.moveAPage(
                    from: "courses/OTHER/a.md", to: "courses/OTHER/b.md", root: root, journal: journal(), places: UndoMemoryPlaces()
                )
                last = FileManager.default.fileExists(atPath: zipURL.path) ? "kept" : "zipDeleted"
            default:
                XCTFail("\(name): no such step \(step)")
            }
        }
        if expect == "kept" && last != "kept" {
            last = FileManager.default.fileExists(atPath: zipURL.path) ? "kept" : "zipDeleted"
        }
        XCTAssertEqual(last, expect, name)
        if folderEndsAt == "there" {
            assertTheCourseIsThere()
        } else {
            assertTheCourseIsAbsent()
        }
        XCTAssertEqual(leftBesideThePlace, [], "\(name): nothing left beside the place")
    }

    func word(_ outcome: UndoOutcome) -> String {
        switch outcome {
        case .undone:
            return "undone"
        case .redone:
            return "redone"
        case .notAvailable:
            return "greyed"
        case .stoppedByATest:
            return "stoppedByATest"
        default:
            return "\(outcome)"
        }
    }

    func rows() throws -> [[String: Any]] {
        let url: URL = UndoHeldByZipTests.contractsFolder.appendingPathComponent("shared-rules.json")
        let data: Data = try Data(contentsOf: url)
        let top: [String: Any] = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
        let undo: [String: Any] = try XCTUnwrap(top["undo"] as? [String: Any])
        return try XCTUnwrap(undo["heldByCases"] as? [[String: Any]])
    }

    func row(named name: String) throws -> [String: Any] {
        for candidate in try rows() where (candidate["name"] as? String) == name {
            return candidate
        }
        throw NSError(domain: "UndoHeldByZipTests", code: 3, userInfo: [NSLocalizedDescriptionKey: "no row \(name)"])
    }

    static var contractsFolder: URL {
        return URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent()
            .deletingLastPathComponent()
            .deletingLastPathComponent()
            .deletingLastPathComponent()
            .appendingPathComponent("contracts", isDirectory: true)
    }

    // MARK: - Tests

    /// 1. Undo makes the folder byte for byte from the zip.
    func testUndoMakesTheFolderFromTheZip() throws {
        try replay(try row(named: "undo makes the folder again from that very zip"))
    }

    /// 2. Redo takes it out again.
    func testRedoTakesItOutAgain() throws {
        try replay(try row(named: "redo takes it out again"))
    }

    /// 3. The zip removed: greyed, nothing written.
    func testTheZipGoneIsGreyed() throws {
        try replay(try row(named: "the zip gone: greyed, nothing written"))
        let answer: UndoHeldByAnswer = UndoHeldByZip.answer(in: journal(), direction: .backward, resolveRoot: resolve())
        XCTAssertEqual(answer, .zipGone)
    }

    /// 3b. Taking the folder out checks the zip too (the am6 review of
    /// u7-2, MEDIUM 1): Redo of a removeTree with its zip gone is greyed,
    /// and the menu's answer says so beforehand; the folder stays.
    func testRedoWithTheZipGoneIsGreyed() throws {
        try replay(try row(named: "redo with the zip gone is greyed, the folder kept"))
        let answer: UndoHeldByAnswer = UndoHeldByZip.answer(in: journal(), direction: .forward, resolveRoot: resolve())
        XCTAssertEqual(answer, .zipGone)
    }

    /// 3c. The mirror: Undo of a restore with its zip gone is greyed, the
    /// restored folder kept, and the menu's answer says so beforehand.
    func testUndoOfARestoreWithTheZipGoneIsGreyed() throws {
        try replay(try row(named: "a folder made from a zip: undo with the zip gone is greyed, the folder kept"))
        let answer: UndoHeldByAnswer = UndoHeldByZip.answer(in: journal(), direction: .backward, resolveRoot: resolve())
        XCTAssertEqual(answer, .zipGone)
    }

    /// 4. The zip replaced by an identical copy (a new file number): greyed.
    func testAnIdenticalCopyIsGreyed() throws {
        try replay(try row(named: "the zip replaced by an identical copy: the identity differs, greyed"))
        let answer: UndoHeldByAnswer = UndoHeldByZip.answer(in: journal(), direction: .backward, resolveRoot: resolve())
        XCTAssertEqual(answer, .zipChanged)
    }

    /// 5. The folder in the zip lists differently: greyed.
    func testAListingMismatchIsGreyed() throws {
        try replay(try row(named: "the folder in the zip lists differently: greyed"))
    }

    /// 6. Killed after the unzip, before the rename: recovery leaves the
    /// place empty and no staged folder.
    func testRecoveryRemovesAKilledUnzip() throws {
        try replay(try row(named: "killed after the unzip, before the rename: recovery leaves the place empty and nothing beside it"))
    }

    /// 6b. An unzip folder a LIVE process is using (an Undo between its
    /// unzip and its rename, in another window's process or the outside
    /// assistant's server) is never deleted by another process's recovery;
    /// once that process is gone, recovery deletes it. Told the way the
    /// list tells a live process from a dead one (C-L1 of the review of
    /// u7-8 to u7-10). MUST FAIL with the unzip folder tidied whoever owns
    /// it.
    func testRecoveryLeavesAnUnzipALiveProcessIsUsing() throws {
        _ = try makeTheStep(kind: "removeTree", zipState: "asZipped")
        let other: UndoProcess = UndoProcess(host: "", pid: 2_000_000_002, name: "another window", started: "2.000000")
        let unzipping: UndoJournal = UndoJournal(folderURL: listFolder, process: other, processIsAlive: { _ in true })
        UndoKillPoints.hook = { point in point == .afterTheUnzip }
        XCTAssertEqual(word(unzipping.undoNewest(resolveRoot: resolve())), "stoppedByATest")
        UndoKillPoints.hook = nil
        let leftByTheUnzip: [String] = leftBesideThePlace
        XCTAssertFalse(leftByTheUnzip.isEmpty, "the unzip is beside the place")

        let workingRoot: URL = root
        let whileItLives: UndoJournal = UndoJournal(folderURL: listFolder, processIsAlive: { _ in true })
        try whileItLives.withLock { writer in
            _ = UndoRecovery.run(writer, mode: .live, resolveRoot: { _ in workingRoot })
        }
        XCTAssertEqual(leftBesideThePlace, leftByTheUnzip, "the live process's unzip is left as it is")

        let onceItIsGone: UndoJournal = UndoJournal(
            folderURL: listFolder, processIsAlive: { process in process.pid != other.pid }
        )
        try onceItIsGone.withLock { writer in
            _ = UndoRecovery.run(writer, mode: .live, resolveRoot: { _ in workingRoot })
        }
        XCTAssertEqual(leftBesideThePlace, [], "nothing beside the place once its process is gone")
        assertTheCourseIsAbsent()
    }

    /// 7. The prune of backups skips a named zip; a zip in the held place
    /// is deleted once its step leaves the list.
    func testThePrunesKeepANamedZip() throws {
        try replay(try row(named: "the prune of backups keeps a zip a step on the list names"))
    }

    func testAHeldPlaceZipGoesWhenItsStepLeavesTheList() throws {
        try replay(try row(named: "a zip in the held place goes when its step leaves the list"))
    }

    /// 8. Every `heldByCases` row replays.
    func testEveryHeldByCaseReplays() throws {
        let all: [[String: Any]] = try rows()
        XCTAssertGreaterThanOrEqual(all.count, 15)
        for candidate in all {
            // A fresh list and working folder for each row: the list is read
            // on from where this process last stopped, so it is never
            // deleted under a reader.
            try? FileManager.default.removeItem(at: listFolder)
            try? FileManager.default.removeItem(at: root)
            let unique: String = UUID().uuidString
            listFolder = FileManager.default.temporaryDirectory
                .appendingPathComponent("undo-held-by-zip-list-\(unique)", isDirectory: true)
            root = FileManager.default.temporaryDirectory
                .appendingPathComponent("undo-held-by-zip-\(unique)", isDirectory: true)
            UndoJournalLocation.folderOverride = listFolder
            try FileManager.default.createDirectory(at: coursesFolder, withIntermediateDirectories: true)
            try replay(candidate)
        }
    }

    /// The op reads and writes `heldBy`; on another kind it is unreadable.
    func testHeldByIsReadOnATreeAndUnreadableElsewhere() throws {
        let held: String = """
        {"kind": "removeTree", "path": "courses/TST1O", "listingSha": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "blobs": ["aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"], \
        "heldBy": {"zip": "courses/_backups/TST1O/x.zip", "identity": {"size": 1, "fileNumber": 2, "modified": 3}, "inZip": "TST1O"}}
        """
        let op: UndoOp = try JSONDecoder().decode(UndoOp.self, from: Data(held.utf8))
        XCTAssertTrue(op.isReadable)
        XCTAssertEqual(op.heldBy?.inZip, "TST1O")
        let again: UndoOp = try JSONDecoder().decode(UndoOp.self, from: try JSONEncoder().encode(op))
        XCTAssertEqual(again, op)
        let onAMove: String = """
        {"kind": "writeFile", "path": "a.md", "afterSha": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "blobs": ["aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"], \
        "heldBy": {"zip": "x.zip", "identity": {"size": 1, "fileNumber": 2, "modified": 3}, "inZip": ""}}
        """
        XCTAssertFalse(try JSONDecoder().decode(UndoOp.self, from: Data(onAMove.utf8)).isReadable)
        let leaving: String = """
        {"kind": "removeTree", "path": "courses/TST1O", "listingSha": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "blobs": ["aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"], \
        "heldBy": {"zip": "../x.zip", "identity": {"size": 1, "fileNumber": 2, "modified": 3}, "inZip": "TST1O"}}
        """
        XCTAssertFalse(try JSONDecoder().decode(UndoOp.self, from: Data(leaving.utf8)).isReadable)
    }
}
