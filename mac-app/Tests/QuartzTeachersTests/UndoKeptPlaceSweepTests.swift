import XCTest
@testable import QuartzTeachers

/// #1071, Round 39 number 5: a deploy's kept folder that no step names and
/// whose process is gone is removed, silently, at the first prune of its
/// working folder in a process; nothing else is ever removed
/// (`shared-rules.json` → `undo.keptPlaceSweepCases`). Every test uses a
/// scratch working folder and list of its own, so each is a working folder
/// this process has not swept yet.
final class UndoKeptPlaceSweepTests: XCTestCase {

    // MARK: - Stored properties

    var scratchURL: URL = URL(fileURLWithPath: NSTemporaryDirectory())

    var folderID: String = ""

    // MARK: - Computed properties

    var root: URL {
        return scratchURL.appendingPathComponent("folder", isDirectory: true)
    }

    var heldPlace: URL {
        return root.appendingPathComponent(UndoHeldByZip.heldPlace, isDirectory: true)
    }

    var journal: UndoJournal {
        return UndoJournal(folderURL: scratchURL.appendingPathComponent("undo", isDirectory: true))
    }

    // MARK: - Functions

    override func setUpWithError() throws {
        scratchURL = URL(fileURLWithPath: NSTemporaryDirectory())
            .appendingPathComponent("UndoKeptPlaceSweepTests-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: heldPlace, withIntermediateDirectories: true)
        folderID = try FolderIdentityFile.identifier(forWorkingFolder: root)
    }

    override func tearDownWithError() throws {
        try? FileManager.default.removeItem(at: scratchURL)
    }

    /// The id of a process that has run and finished: no process has it now.
    func aFinishedProcessID() throws -> Int32 {
        let process: Process = Process()
        process.executableURL = URL(fileURLWithPath: "/usr/bin/true")
        try process.run()
        process.waitUntilExit()
        return process.processIdentifier
    }

    /// One step in this working folder: on the list (`applied`), or closed
    /// in flight (`rolledBack`) and not yet pruned. It names `keptIn` in a
    /// `folderDeploy` op when given one, else holds one plain op.
    func writeStep(namingKeptFolder keptName: String?, closedInFlight: Bool) throws {
        var op: UndoOp = UndoOp.external(target: "settings:x", before: .string("a"), after: .string("b"))
        if let keptName {
            op = UndoOp(kind: UndoOpKind.folderDeploy.rawValue, path: nil)
            op.destination = scratchURL.appendingPathComponent("site", isDirectory: true).path
            op.keptIn = UndoHeldByZip.heldPlace + "/" + keptName
            op.keptFiles = [:]
            op.written = [:]
            op.added = []
        }
        try journal.withLock { (writer: UndoJournalWriter) -> Void in
            let seq: Int = writer.fold.highestSeq + 1
            let step: UndoStep = UndoStep(
                seq: seq, madeAt: "2026-12-18T21:04:05Z",
                action: UndoAction(key: "deploy", arguments: [:]),
                madeBy: "menu", workingFolder: UndoWorkingFolder(id: folderID, pathAtTheTime: root.path),
                course: nil, section: nil, actionClass: "A", holds: nil, ops: [op]
            )
            try writer.append(UndoEventLine(seq: seq, event: .begin, step: step))
            if closedInFlight {
                try writer.append(UndoEventLine(seq: seq, event: .rolledBack, phase: .begin))
            } else {
                try writer.append(UndoEventLine(seq: seq, event: .applied))
            }
        }
    }

    /// One prune of the list, as every finished step runs one: recovery,
    /// then the prune, in the same hold.
    func pruneNow() throws {
        try journal.withLock { (writer: UndoJournalWriter) -> Void in
            UndoRecovery.run(writer, trySwapsNow: false, resolveRoot: UndoReach.root)
            UndoPruning.prune(writer)
        }
    }

    /// The sweep alone, in a real hold after recovery, asking `isRunning`.
    func sweepNow(isRunning: (Int32) -> Bool) throws {
        try journal.withLock { (writer: UndoJournalWriter) -> Void in
            UndoRecovery.run(writer, trySwapsNow: false, resolveRoot: UndoReach.root)
            UndoKeptPlaceSweep.sweepOnce(writer, resolveRoot: UndoReach.root, processIsRunning: isRunning)
        }
    }

    func makeFolder(_ url: URL) throws {
        try FileManager.default.createDirectory(at: url, withIntermediateDirectories: true)
        try Data("kept\n".utf8).write(to: url.appendingPathComponent("index.html"))
    }

    func exists(_ url: URL) -> Bool {
        return FileManager.default.fileExists(atPath: url.path)
    }

    func keptName(pid: Int32) -> String {
        return "deploy-\(pid)-\(UUID().uuidString)"
    }

    /// Every row of `undo.keptPlaceSweepCases`, replayed through the real
    /// sweep on a real held place of its own. A row named by a step closed
    /// in flight is replayed through the sweep alone: the list's prune of
    /// that step removes its folder by its own rule (`releaseUnneededHolds`).
    func testEverySweepCaseIsTheContracts() throws {
        let url: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts/shared-rules.json")
        let all: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any]
        )
        let undo: [String: Any] = try XCTUnwrap(all["undo"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(undo["keptPlaceSweepCases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 14)
        for (index, row) in cases.enumerated() {
            try tearDownWithError()
            try setUpWithError()
            let why: String = row["why"] as? String ?? "row \(index + 1)"
            let given: [String: Any] = try XCTUnwrap(row["given"] as? [String: Any])
            let entry: [String: Any] = try XCTUnwrap(given["entry"] as? [String: Any])
            let name: String = try XCTUnwrap(entry["name"] as? String)
            let isFolder: Bool = try XCTUnwrap(entry["isFolder"] as? Bool)
            let inSubfolder: Bool = try XCTUnwrap(entry["inSubfolder"] as? Bool)
            let namedBy: String = try XCTUnwrap(given["namedBy"] as? String)
            let processState: String = try XCTUnwrap(given["process"] as? String)
            let alreadyRan: Bool = try XCTUnwrap(given["sweepAlreadyRanInThisProcess"] as? Bool)
            let holdsAnUnreadableLine: Bool = given["listHoldsALineItCannotRead"] as? Bool ?? false
            let expectRemoved: Bool = try XCTUnwrap((row["expect"] as? [String: Any])?["removed"] as? Bool)

            switch namedBy {
            case "none":
                try writeStep(namingKeptFolder: nil, closedInFlight: false)
            case "aStepOnTheList":
                try writeStep(namingKeptFolder: name, closedInFlight: false)
            case "aStepClosedInFlightNotYetPruned":
                try writeStep(namingKeptFolder: name, closedInFlight: true)
            default:
                XCTFail("\(why): unknown namedBy \(namedBy)")
            }
            if holdsAnUnreadableLine {
                try UndoContractReplay.appendRaw("{\"v\":2,\"seq\":2,\"event\":\"begin\",\"step\":{\"seq\":2,\"ops\":[]}}", to: journal)
            }
            var askedFor: [Int32] = []
            let isRunning: (Int32) -> Bool = { (pid: Int32) -> Bool in
                askedFor.append(pid)
                return processState != "gone"
            }
            if alreadyRan {
                try sweepNow(isRunning: isRunning)
            }
            var place: URL = heldPlace
            if inSubfolder {
                place = heldPlace.appendingPathComponent("deploy-0-6f1c2a9e-0b3d-4e5f-8a7b-1c2d3e4f5a6b", isDirectory: true)
            }
            let entryURL: URL = place.appendingPathComponent(name, isDirectory: isFolder)
            if isFolder {
                try makeFolder(entryURL)
            } else {
                try FileManager.default.createDirectory(at: place, withIntermediateDirectories: true)
                try Data("a file\n".utf8).write(to: entryURL)
            }
            try sweepNow(isRunning: isRunning)
            XCTAssertEqual(!exists(entryURL), expectRemoved, why)
            if holdsAnUnreadableLine {
                let listKey: String = journal.folderURL.standardizedFileURL.path
                let markedAsRun: Bool = UndoKeptPlaceSweep.sweptLists.withLock { swept in
                    return swept.contains(listKey)
                }
                XCTAssertFalse(markedAsRun, "\(why): the sweep still owes its run")
            }
            if processState == "zero" || processState == "notDigits" || processState == "otherShape" || processState == "unreadable" {
                XCTAssertEqual(askedFor, [], "\(why): no liveness asked")
            }
        }
    }

    /// The leftover of a deploy stopped by Quit Anyway: no step names it and
    /// its process has finished. The first prune removes it, and nothing else.
    func testAFolderLeftByAQuitAnywayIsGoneAtTheNextStart() throws {
        try writeStep(namingKeptFolder: nil, closedInFlight: false)
        let leftover: URL = heldPlace.appendingPathComponent(keptName(pid: try aFinishedProcessID()), isDirectory: true)
        try makeFolder(leftover)
        let zip: URL = heldPlace.appendingPathComponent("ICS3U.zip")
        try Data("zip\n".utf8).write(to: zip)
        let dotFile: URL = heldPlace.appendingPathComponent(".plantoir-unzipping")
        try Data("1\n".utf8).write(to: dotFile)
        let notDeploy: URL = heldPlace.appendingPathComponent("step-6f1c2a9e", isDirectory: true)
        try makeFolder(notDeploy)
        let page: URL = root.appendingPathComponent("courses/ICS3U/section1/Day 1.md")
        try FileManager.default.createDirectory(at: page.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data("page\n".utf8).write(to: page)
        // A link named as a leftover, to a folder outside the held place:
        // neither the link nor its target goes.
        let outside: URL = scratchURL.appendingPathComponent("outside", isDirectory: true)
        try makeFolder(outside)
        let link: URL = heldPlace.appendingPathComponent(keptName(pid: try aFinishedProcessID()))
        try FileManager.default.createSymbolicLink(at: link, withDestinationURL: outside)

        try pruneNow()

        XCTAssertFalse(exists(leftover))
        XCTAssertTrue(exists(zip))
        XCTAssertTrue(exists(dotFile))
        XCTAssertTrue(exists(notDeploy))
        XCTAssertTrue(exists(page))
        XCTAssertTrue(exists(outside.appendingPathComponent("index.html")))
        XCTAssertNotNil(try? FileManager.default.destinationOfSymbolicLink(atPath: link.path))
    }

    /// A kept folder of a deploy still running (this process) stays.
    func testARunningDeploysFolderIsKept() throws {
        try writeStep(namingKeptFolder: nil, closedInFlight: false)
        let running: URL = heldPlace.appendingPathComponent(keptName(pid: ProcessInfo.processInfo.processIdentifier), isDirectory: true)
        try makeFolder(running)
        try pruneNow()
        XCTAssertTrue(exists(running))
    }

    /// A kept folder a step on the list names stays, though its process is gone.
    func testAFolderAStepNamesIsKept() throws {
        let name: String = keptName(pid: try aFinishedProcessID())
        try writeStep(namingKeptFolder: name, closedInFlight: false)
        let named: URL = heldPlace.appendingPathComponent(name, isDirectory: true)
        try makeFolder(named)
        try pruneNow()
        XCTAssertTrue(exists(named))
    }

    /// A list holding a line this version cannot read (a newer format)
    /// that names a kept folder: the folder stays, as a line that cannot be
    /// read protects what it names (batch 6's review, L1).
    func testAFolderALineThatCannotBeReadNamesIsKept() throws {
        try writeStep(namingKeptFolder: nil, closedInFlight: false)
        let name: String = keptName(pid: try aFinishedProcessID())
        let named: URL = heldPlace.appendingPathComponent(name, isDirectory: true)
        try makeFolder(named)
        let line: String = "{\"v\":2,\"seq\":2,\"event\":\"begin\",\"step\":{\"seq\":2,\"ops\":[{\"kind\":\"folderDeploy\",\"keptIn\":\"\(UndoHeldByZip.heldPlace)/\(name)\"}]}}"
        try UndoContractReplay.appendRaw(line, to: journal)
        try pruneNow()
        XCTAssertTrue(exists(named))
    }

    /// Only the first prune of a working folder in a process sweeps: a
    /// leftover made after it stays until a later start.
    func testTheSweepRunsOncePerWorkingFolder() throws {
        try writeStep(namingKeptFolder: nil, closedInFlight: false)
        let first: URL = heldPlace.appendingPathComponent(keptName(pid: try aFinishedProcessID()), isDirectory: true)
        try makeFolder(first)
        try pruneNow()
        XCTAssertFalse(exists(first))
        let second: URL = heldPlace.appendingPathComponent(keptName(pid: try aFinishedProcessID()), isDirectory: true)
        try makeFolder(second)
        try pruneNow()
        XCTAssertTrue(exists(second))
    }

    /// A prune in a hold that has not run recovery sweeps nothing (and
    /// spends nothing of "once"): the next prune after a recovery sweeps.
    func testTheSweepWaitsForRecoveryInTheSameHold() throws {
        try writeStep(namingKeptFolder: nil, closedInFlight: false)
        let leftover: URL = heldPlace.appendingPathComponent(keptName(pid: try aFinishedProcessID()), isDirectory: true)
        try makeFolder(leftover)
        try journal.withLock { (writer: UndoJournalWriter) -> Void in
            UndoPruning.prune(writer)
        }
        XCTAssertTrue(exists(leftover))
        try pruneNow()
        XCTAssertFalse(exists(leftover))
    }

    /// A new kept folder carries this process's id, read back by the sweep's
    /// own reading of names.
    func testANewKeptPlaceNamesItsProcess() throws {
        let place: URL = UndoDeployRecord.newKeptPlace(forWorkingFolder: root)
        XCTAssertEqual(place.deletingLastPathComponent().standardizedFileURL.path, heldPlace.standardizedFileURL.path)
        let name: String = place.lastPathComponent
        XCTAssertTrue(name.hasPrefix("deploy-\(ProcessInfo.processInfo.processIdentifier)-"), name)
        XCTAssertEqual(UndoKeptPlaceSweep.reading(of: name), .process(ProcessInfo.processInfo.processIdentifier))
    }
}
