import XCTest
@testable import QuartzTeachers

/// #961: a file Undo or Redo writes back has the permissions it had, not
/// the default ones. The real case is a Cloudflare marker, which
/// `deploy.py` saves readable by the teacher alone (0600).
///
/// The rows are `contracts/shared-rules.json` → `undo.permissionsCases`
/// (Mac only: Windows files carry no such permissions).
@MainActor
final class UndoFilePermissionsTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = URL(fileURLWithPath: "/")

    var previousTrail: ProblemReportStore = ActivityTrail.store

    // MARK: - Computed properties

    var courseURL: URL {
        return root.appendingPathComponent("courses/ICS3U", isDirectory: true)
    }

    // MARK: - Setting up

    override func setUp() async throws {
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-permissions-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: courseURL, withIntermediateDirectories: true)
        UndoJournalLocation.folderOverride = root.appendingPathComponent("list", isDirectory: true)
        previousTrail = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent("trail"))
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        ActivityTrail.store = previousTrail
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - Helpers

    /// A file's permissions in octal, as a contract row writes them, or nil
    /// when nothing is there.
    static func permissions(of url: URL) -> String? {
        let attributes: [FileAttributeKey: Any]? = try? FileManager.default.attributesOfItem(atPath: url.path)
        guard let number = attributes?[.posixPermissions] as? NSNumber else {
            return nil
        }
        return String(number.intValue, radix: 8)
    }

    static func set(_ permissions: String, on url: URL) throws {
        let number: Int = try XCTUnwrap(Int(permissions, radix: 8))
        try FileManager.default.setAttributes([.posixPermissions: number], ofItemAtPath: url.path)
    }

    func newStep() -> JournaledStep {
        return JournaledStep(
            courseCode: "ICS3U", courseDirectory: courseURL, section: 1, maker: UndoStepMaker.sheet("publishPages")
        )
    }

    // MARK: - Tests

    /// Every row of `undo.permissionsCases`, on a real file and a real
    /// list: the step, then Undo, then Redo, the file's permissions read
    /// after each. MUST FAIL with the step's record carrying none.
    func testEveryPermissionsCase() throws {
        let undo: [String: Any] = try UndoContractReplay.undoBlock()
        let cases: [[String: Any]] = try XCTUnwrap(undo["permissionsCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 5)
        var number: Int = 0
        for row in cases {
            number += 1
            let name: String = try XCTUnwrap(row["name"] as? String)
            let list: URL = root.appendingPathComponent("list-\(number)", isDirectory: true)
            UndoJournalLocation.folderOverride = list
            let place: URL = courseURL.appendingPathComponent("case-\(number).json")
            let before: String? = row["before"] as? String
            let after: String? = row["after"] as? String
            if let before {
                try before.write(to: place, atomically: false, encoding: .utf8)
                try UndoFilePermissionsTests.set(try XCTUnwrap(row["permissions"] as? String), on: place)
            }
            let step: JournaledStep = newStep()
            if row["alreadyMade"] as? Bool == true {
                // A file a deploy's script made, recorded once it is there.
                let made: Data = Data(try XCTUnwrap(after).utf8)
                try made.write(to: place)
                try UndoFilePermissionsTests.set(try XCTUnwrap(row["permissions"] as? String), on: place)
                step.recordAlreadyMade(
                    UndoOp.writeFile(
                        path: "courses/ICS3U/case-\(number).json", beforeSha: nil, afterSha: UndoHash.sha256(of: made),
                        permissions: UndoFilePermissions.read(at: place)
                    ),
                    blobs: [made]
                )
            } else if let after {
                step.write(after, to: place)
            } else {
                step.remove(place)
            }
            try step.make()
            let journal: UndoJournal = UndoJournal(folderURL: list)
            let op: UndoOp = try XCTUnwrap(journal.read().records[1]?.step.ops.first, name)
            XCTAssertEqual(op.permissions, row["recorded"] as? String, "\(name): what the step's record carries")
            XCTAssertEqual(UndoFilePermissionsTests.permissions(of: place), row["made"] as? String, "\(name): once made")
            let workingFolder: URL = root
            XCTAssertEqual(journal.undoNewest(resolveRoot: { _ in workingFolder }), .undone(seq: 1), name)
            XCTAssertEqual(UndoFilePermissionsTests.permissions(of: place), row["undone"] as? String, "\(name): undone")
            XCTAssertEqual(journal.redoNewest(resolveRoot: { _ in workingFolder }), .redone(seq: 1), name)
            XCTAssertEqual(UndoFilePermissionsTests.permissions(of: place), row["redone"] as? String, "\(name): redone")
            // Undone once more, from the record alone.
            XCTAssertEqual(journal.undoNewest(resolveRoot: { _ in workingFolder }), .undone(seq: 1), name)
            XCTAssertEqual(UndoFilePermissionsTests.permissions(of: place), row["undone"] as? String, "\(name): undone again")
        }
    }

    /// Permissions no file can have make the op one this version cannot
    /// read, as any other field of the wrong shape does.
    func testPermissionsThatAreNotOctalMakeTheOpUnreadable() throws {
        let sha: String = UndoHash.sha256(of: Data("x".utf8))
        for (written, isReadable) in [("600", true), ("0600", false), ("888", false), ("", false), ("7777", false)] {
            let json: String = "{\"kind\": \"writeFile\", \"path\": \"a.md\", \"beforeSha\": \"\(sha)\", "
                + "\"blobs\": [\"\(sha)\"], \"permissions\": \"\(written)\"}"
            let op: UndoOp = try JSONDecoder().decode(UndoOp.self, from: Data(json.utf8))
            XCTAssertEqual(op.isReadable, isReadable, written)
        }
    }

    /// A removed file put back from the original kept beside its place, the
    /// list having lost its content, has its permissions too (the review of
    /// #961, L1). MUST FAIL with that branch not passing them on.
    func testAFilePutBackFromItsKeptOriginalHasItsPermissions() throws {
        let words: Data = Data("words".utf8)
        let op: UndoOp = UndoOp.writeFile(
            path: "courses/ICS3U/gone.json", beforeSha: UndoHash.sha256(of: words), afterSha: nil, permissions: "600"
        )
        let emptyList: UndoJournal = UndoJournal(folderURL: root.appendingPathComponent("empty-list", isDirectory: true))
        let plan: UndoPlan = UndoCheck.plan(
            [op], direction: .backward, root: root, journal: emptyList,
            keptOriginal: { (_: String, _: String) -> Data? in
                return words
            }
        )
        guard case .ready(let targets, _, _) = plan else {
            return XCTFail("not planned: \(plan)")
        }
        XCTAssertEqual(targets.first?.replacement, words)
        XCTAssertEqual(targets.first?.permissions, "600")
    }

    /// An outside assistant's own undo (today's in-memory list) puts a
    /// Cloudflare marker back as `deploy.py` saved it. MUST FAIL with the
    /// marker written back with default permissions.
    func testAnOutsideAssistantsUndoPutsTheMarkerBackWithItsPermissions() throws {
        let marker: URL = courseURL.appendingPathComponent("section1.json")
        try "{\"project_name\": \"ics3u\"}".write(to: marker, atomically: false, encoding: .utf8)
        try UndoFilePermissionsTests.set("600", on: marker)
        let history: AssistChangeHistory = AssistChangeHistory()
        history.record(AssistChange(
            whatHappened: "started a new website for Section 1", courseCode: "ICS3U", sectionNumber: 1,
            rebuildsThePreview: false,
            files: [AssistSavedFile(
                fileURL: marker, before: "{\"project_name\": \"ics3u\"}", after: nil,
                permissions: UndoFilePermissions.read(at: marker)
            )]
        ))
        try FileManager.default.removeItem(at: marker)
        XCTAssertTrue(history.undo().succeeded)
        XCTAssertEqual(UndoFilePermissionsTests.permissions(of: marker), "600")
    }
}
