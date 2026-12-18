import XCTest
@testable import QuartzTeachers

/// A file moved to the Trash as ONE op (#899 U5a, ruling 12): Undo puts that
/// very file back, Redo returns it to the same place in the Trash, anything
/// else found at either end is changed since, and a trash call that fails
/// records nothing. Every test goes through a fixture Trash folder in the
/// test's own scratch folder: no test ever touches the real Trash.
final class UndoTrashOpTests: XCTestCase {

    // MARK: - Stored properties

    var scratchURL: URL = URL(fileURLWithPath: NSTemporaryDirectory())

    /// The backup every test trashes, relative to the working folder.
    static let backupPath: String = "backups/ICS3U 2026-12-01.zip"

    static let backupBytes: Data = Data("PK backup bytes\n".utf8)

    // MARK: - Computed properties

    var root: URL {
        return scratchURL.appendingPathComponent("folder", isDirectory: true)
    }

    var trashFolder: URL {
        return scratchURL.appendingPathComponent("Trash", isDirectory: true)
    }

    var journal: UndoJournal {
        return UndoJournal(folderURL: scratchURL.appendingPathComponent("undo", isDirectory: true))
    }

    // MARK: - Functions

    override func setUpWithError() throws {
        scratchURL = URL(fileURLWithPath: NSTemporaryDirectory())
            .appendingPathComponent("UndoTrashOpTests-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: trashFolder, withIntermediateDirectories: true)
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
    }

    override func tearDownWithError() throws {
        try? FileManager.default.removeItem(at: scratchURL)
    }

    func makeTheBackup() throws {
        try UndoContractReplay.write(String(decoding: UndoTrashOpTests.backupBytes, as: UTF8.self), to: UndoTrashOpTests.backupPath, in: root)
    }

    func trashTheBackup(through trashing: UndoTrashing? = nil) throws -> JournaledWriteOutcome {
        let draft: UndoOpsDraft = UndoContractKinds.draft(ops: [], blobs: [], root: root, action: "deleteBackup")
        return try JournaledWrite.perform(
            trashing: UndoTrashOpTests.backupPath, draft: draft, in: journal,
            trashing: trashing ?? UndoFixtureTrash(folder: trashFolder)
        )
    }

    var backupURL: URL {
        return root.appendingPathComponent(UndoTrashOpTests.backupPath)
    }

    var trashedURL: URL {
        return trashFolder.appendingPathComponent((UndoTrashOpTests.backupPath as NSString).lastPathComponent)
    }

    func isChangedSince(_ outcome: UndoOutcome) -> Bool {
        if case .refused(.changedSince, _) = outcome {
            return true
        }
        return false
    }

    /// (1) Undo puts the very file back, byte for byte, and the Trash no
    /// longer holds it. RED before: the kind was unknown.
    func testUndoPutsTheFileBackByteForByte() throws {
        try makeTheBackup()
        XCTAssertEqual(try trashTheBackup(), .applied(seq: 1))
        XCTAssertFalse(FileManager.default.fileExists(atPath: backupURL.path))
        XCTAssertTrue(FileManager.default.fileExists(atPath: trashedURL.path))
        XCTAssertEqual(journal.undoNewest(), .undone(seq: 1))
        XCTAssertEqual(try Data(contentsOf: backupURL), UndoTrashOpTests.backupBytes)
        XCTAssertFalse(FileManager.default.fileExists(atPath: trashedURL.path))
    }

    /// (2) The Trash emptied: changed since, nothing moved.
    func testTheTrashEmptiedIsChangedSince() throws {
        try makeTheBackup()
        XCTAssertEqual(try trashTheBackup(), .applied(seq: 1))
        try FileManager.default.removeItem(at: trashedURL)
        XCTAssertTrue(isChangedSince(journal.undoNewest()))
        XCTAssertFalse(FileManager.default.fileExists(atPath: backupURL.path))
    }

    /// (3) Something else now at the path: changed since, both untouched.
    func testThePathTakenIsChangedSinceAndBothAreLeft() throws {
        try makeTheBackup()
        XCTAssertEqual(try trashTheBackup(), .applied(seq: 1))
        try UndoContractReplay.write("a new backup\n", to: UndoTrashOpTests.backupPath, in: root)
        XCTAssertTrue(isChangedSince(journal.undoNewest()))
        XCTAssertEqual(try String(contentsOf: backupURL, encoding: .utf8), "a new backup\n")
        XCTAssertEqual(try Data(contentsOf: trashedURL), UndoTrashOpTests.backupBytes)
    }

    /// (4) The same name in the Trash, another file (same size, other file
    /// number): the identity differs, so changed since.
    func testAnotherFileUnderTheSameNameInTheTrashIsChangedSince() throws {
        try makeTheBackup()
        XCTAssertEqual(try trashTheBackup(), .applied(seq: 1))
        try FileManager.default.removeItem(at: trashedURL)
        var sameSize: Data = UndoTrashOpTests.backupBytes
        sameSize[0] = UInt8(ascii: "Q")
        try sameSize.write(to: trashedURL)
        XCTAssertTrue(isChangedSince(journal.undoNewest()))
        XCTAssertFalse(FileManager.default.fileExists(atPath: backupURL.path))
        XCTAssertEqual(try Data(contentsOf: trashedURL), sameSize)
    }

    /// (5) Redo returns it to the same place in the Trash, by a rename,
    /// never by a second trash call.
    func testRedoReturnsItToTheSameTrashPlace() throws {
        try makeTheBackup()
        let counting: UndoCountingTrash = UndoCountingTrash(folder: trashFolder)
        XCTAssertEqual(try trashTheBackup(through: counting), .applied(seq: 1))
        XCTAssertEqual(journal.undoNewest(), .undone(seq: 1))
        XCTAssertEqual(journal.redoNewest(), .redone(seq: 1))
        XCTAssertEqual(counting.calls.count, 1, "the trash call is made once, when the step is made")
        XCTAssertEqual(try Data(contentsOf: trashedURL), UndoTrashOpTests.backupBytes)
        XCTAssertFalse(FileManager.default.fileExists(atPath: backupURL.path))
    }

    /// (5b) Redo with the Trash place taken: changed since, nothing moved.
    func testRedoWithTheTrashPlaceTakenIsChangedSince() throws {
        try makeTheBackup()
        XCTAssertEqual(try trashTheBackup(), .applied(seq: 1))
        XCTAssertEqual(journal.undoNewest(), .undone(seq: 1))
        try Data("another\n".utf8).write(to: trashedURL)
        XCTAssertTrue(isChangedSince(journal.redoNewest()))
        XCTAssertEqual(try Data(contentsOf: backupURL), UndoTrashOpTests.backupBytes)
    }

    /// (6) A trash call that fails records no step and leaves the file; the
    /// error comes back unchanged.
    func testAFailedTrashCallRecordsNothing() throws {
        try makeTheBackup()
        XCTAssertThrowsError(try trashTheBackup(through: UndoFailingTrash())) { error in
            XCTAssertEqual(error as? CocoaError, CocoaError(.fileWriteNoPermission))
        }
        XCTAssertEqual(try Data(contentsOf: backupURL), UndoTrashOpTests.backupBytes)
        XCTAssertEqual(journal.undoNewest(), .nothingToUndo)
    }

    /// (7) A folder at the path is refused by the door: nothing changed,
    /// nothing recorded.
    func testAFolderIsRefused() throws {
        try UndoContractReplay.write("inside\n", to: UndoTrashOpTests.backupPath + "/a.txt", in: root)
        XCTAssertEqual(try trashTheBackup(), .refused(.notReadable))
        XCTAssertTrue(FileManager.default.fileExists(atPath: backupURL.appendingPathComponent("a.txt").path))
        XCTAssertEqual(journal.undoNewest(), .nothingToUndo)
    }

    /// (6b) The trash call moved the file, the step cannot be recorded, and
    /// the file cannot be put back (another file came to the path at that
    /// moment): the caller hears that the file is in the Trash with no step
    /// for it, never "nothing changed". Both files are left as they are.
    func testAFileThatCannotBePutBackIsSaidToBeInTheTrash() throws {
        try makeTheBackup()
        let racing: UndoTrashThenANewFileAtThePath = UndoTrashThenANewFileAtThePath(folder: trashFolder)
        XCTAssertEqual(try trashTheBackup(through: racing), .inTheTrashWithoutAStep(resultingPath: trashedURL.path))
        XCTAssertEqual(try Data(contentsOf: trashedURL), UndoTrashOpTests.backupBytes)
        XCTAssertEqual(try String(contentsOf: backupURL, encoding: .utf8), "a new backup\n")
        XCTAssertEqual(journal.undoNewest(), .nothingToUndo)
    }

    /// The format: `trash` is a kind this version knows, with an absolute
    /// `resultingPath` and an identity; without either it is unreadable.
    func testTrashIsAKnownKind() throws {
        let known: String = "{\"kind\":\"trash\",\"path\":\"backups/a.zip\",\"resultingPath\":\"/Users/t/.Trash/a.zip\","
            + "\"identity\":{\"size\":3,\"fileNumber\":42,\"modified\":1700000000000000000}}"
        let op: UndoOp = try JSONDecoder().decode(UndoOp.self, from: Data(known.utf8))
        XCTAssertEqual(op.knownKind?.rawValue, "trash")
        XCTAssertTrue(op.isWhole)
        let relative: String = "{\"kind\":\"trash\",\"path\":\"backups/a.zip\",\"resultingPath\":\"a.zip\","
            + "\"identity\":{\"size\":3,\"fileNumber\":42,\"modified\":1700000000000000000}}"
        XCTAssertNil(try JSONDecoder().decode(UndoOp.self, from: Data(relative.utf8)).knownKind)
        let noIdentity: String = "{\"kind\":\"trash\",\"path\":\"backups/a.zip\",\"resultingPath\":\"/T/a.zip\"}"
        XCTAssertNil(try JSONDecoder().decode(UndoOp.self, from: Data(noIdentity.utf8)).knownKind)
    }

    /// (8) Every `shared-rules.json` → `undo.trashCases` row, replayed here.
    func testEveryTrashCaseReplays() throws {
        let cases: [[String: Any]] = try XCTUnwrap(UndoContractReplay.undoBlock()["trashCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 8)
        for row in cases {
            let name: String = row["name"] as? String ?? "?"
            try tearDownWithError()
            try setUpWithError()
            try replay(row, named: name)
        }
    }

    func replay(_ row: [String: Any], named name: String) throws {
        if row["item"] as? String == "folder" {
            try UndoContractReplay.write("inside\n", to: UndoTrashOpTests.backupPath + "/a.txt", in: root)
        } else {
            try makeTheBackup()
        }
        let trashing: UndoTrashing = row["trashCall"] as? String == "fails" ? UndoFailingTrash() : UndoFixtureTrash(folder: trashFolder)
        let made: String
        do {
            switch try trashTheBackup(through: trashing) {
            case .applied:
                made = "recorded"
            case .refused:
                made = "refused"
            default:
                made = "other"
            }
        } catch {
            made = "failed"
        }
        XCTAssertEqual(made, row["made"] as? String, name)
        try happen(row["beforeUndo"] as? String)
        if let undo = row["undo"] as? String {
            XCTAssertEqual(word(journal.undoNewest()), undo, name)
        }
        try happen(row["beforeRedo"] as? String)
        if let redo = row["redo"] as? String {
            XCTAssertEqual(word(journal.redoNewest()), redo, name)
        }
        let atThePath: Data? = try? Data(contentsOf: backupURL)
        let inTheTrash: Data? = try? Data(contentsOf: trashedURL)
        var endsAt: String = "nowhere"
        if row["item"] as? String == "folder" {
            endsAt = FileManager.default.fileExists(atPath: backupURL.appendingPathComponent("a.txt").path) ? "thePath" : "nowhere"
        } else if atThePath == UndoTrashOpTests.backupBytes {
            endsAt = "thePath"
        } else if inTheTrash == UndoTrashOpTests.backupBytes {
            endsAt = "theTrash"
        }
        XCTAssertEqual(endsAt, row["fileEndsAt"] as? String, name)
    }

    /// What a row says happens between two calls.
    func happen(_ what: String?) throws {
        switch what {
        case "theTrashEmptied":
            try FileManager.default.removeItem(at: trashedURL)
        case "anotherFileAtThePath":
            try UndoContractReplay.write("a new backup\n", to: UndoTrashOpTests.backupPath, in: root)
        case "anotherFileInTheTrashPlace":
            try? FileManager.default.removeItem(at: trashedURL)
            var sameSize: Data = UndoTrashOpTests.backupBytes
            sameSize[0] = UInt8(ascii: "Q")
            try sameSize.write(to: trashedURL)
        default:
            break
        }
    }

    func word(_ outcome: UndoOutcome) -> String {
        switch outcome {
        case .undone:
            return "undone"
        case .redone:
            return "redone"
        case .nothingToUndo:
            return "nothingToUndo"
        case .nothingToRedo:
            return "nothingToRedo"
        case .refused(.changedSince, _):
            return "changedSince"
        default:
            return "other"
        }
    }
}

/// A Trash folder of the test's own: the item is moved into it under its
/// own name, and that place is given back, as the system's call does.
nonisolated struct UndoFixtureTrash: UndoTrashing {

    // MARK: - Stored properties

    let folder: URL

    // MARK: - Functions

    func moveToTrash(_ url: URL) throws -> URL {
        let resulting: URL = folder.appendingPathComponent(url.lastPathComponent)
        try FileManager.default.moveItem(at: url, to: resulting)
        return resulting
    }
}

/// The fixture Trash, counting its calls.
nonisolated final class UndoCountingTrash: UndoTrashing, Sendable {

    // MARK: - Stored properties

    let fixture: UndoFixtureTrash

    private let storedCalls: UndoSeam<[URL]> = UndoSeam([])

    // MARK: - Computed properties

    var calls: [URL] {
        get {
            return storedCalls.value
        }
        set {
            storedCalls.value = newValue
        }
    }

    // MARK: - Initializer

    init(folder: URL) {
        self.fixture = UndoFixtureTrash(folder: folder)
    }

    // MARK: - Functions

    func moveToTrash(_ url: URL) throws -> URL {
        storedCalls.change { (all: inout [URL]) -> Void in
            all.append(url)
        }
        return try fixture.moveToTrash(url)
    }
}

/// The fixture Trash, after which another file is written at the path the
/// file left: the step cannot be recorded and the file cannot go back.
nonisolated struct UndoTrashThenANewFileAtThePath: UndoTrashing {

    // MARK: - Stored properties

    let folder: URL

    // MARK: - Functions

    func moveToTrash(_ url: URL) throws -> URL {
        let resulting: URL = try UndoFixtureTrash(folder: folder).moveToTrash(url)
        try Data("a new backup\n".utf8).write(to: url)
        return resulting
    }
}

/// A volume with no Trash, or no permission: the call fails.
nonisolated struct UndoFailingTrash: UndoTrashing {

    // MARK: - Functions

    func moveToTrash(_ url: URL) throws -> URL {
        throw CocoaError(.fileWriteNoPermission)
    }
}
