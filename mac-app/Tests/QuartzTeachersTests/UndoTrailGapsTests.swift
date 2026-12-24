import XCTest
@testable import QuartzTeachers

/// #1083 Piece 1 (Round 30): an error caught on the recovery paths that
/// used to be dropped leaves ONE 'action met an error' line, once per step
/// per launch, naming the step and the kind of error, never page text.
///
/// The step left in flight is the contract replay's, as in
/// `UndoLaunchRecoveryTests`: two pages published by a process that is gone,
/// stopped after the first page's swap.
@MainActor
final class UndoTrailGapsTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = URL(fileURLWithPath: "/")

    var listFolder: URL = URL(fileURLWithPath: "/")

    var trailFolder: URL = URL(fileURLWithPath: "/")

    var previousStore: ProblemReportStore? = nil

    static let pages: [String] = [
        "courses/TST1O/Section 1/Classes/Page 1.md",
        "courses/TST1O/Section 1/Classes/Page 2.md",
    ]

    // MARK: - Setting up

    override func setUp() async throws {
        let unique: String = UUID().uuidString
        root = FileManager.default.temporaryDirectory.appendingPathComponent("undo-trail-gaps-\(unique)")
        listFolder = FileManager.default.temporaryDirectory.appendingPathComponent("undo-trail-gaps-list-\(unique)")
        trailFolder = FileManager.default.temporaryDirectory.appendingPathComponent("undo-trail-gaps-trail-\(unique)")
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
        try Data("#!/bin/bash\n".utf8).write(to: root.appendingPathComponent("preview.sh"))
        previousStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: trailFolder)
        UndoErrorsSaid.forgetForATest()
    }

    override func tearDown() async throws {
        UndoKillPoints.hook = nil
        UndoKillPoints.readOfTheListFails = nil
        UndoErrorsSaid.forgetForATest()
        if let previousStore {
            ActivityTrail.store = previousStore
        }
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: root)
        try? FileManager.default.removeItem(at: trailFolder)
    }

    // MARK: - Functions: helpers

    func theNextLaunchsList() -> UndoJournal {
        return UndoJournal(folderURL: listFolder, processIsAlive: { process in
            return process.pid != UndoContractReplay.goneProcess.pid
        })
    }

    /// Two pages published by a process that then died after the first
    /// page's swap.
    func leaveAStepInFlight() throws {
        var edits: [(path: String, key: String, line: String)] = []
        for path in UndoTrailGapsTests.pages {
            let pageURL: URL = root.appendingPathComponent(path)
            try FileManager.default.createDirectory(at: pageURL.deletingLastPathComponent(), withIntermediateDirectories: true)
            try Data("---\ntitle: Page\npublish: false\n---\nBody.\n".utf8).write(to: pageURL)
            edits.append((path: path, key: "publish", line: "publish: true"))
        }
        let changes: [UndoFileChange] = UndoContractReplay.changes(setting: edits, in: root)
        let draft: UndoStepDraft = UndoContractReplay.draft(changes: changes, root: root, action: "publishPages")
        let dying: UndoJournal = UndoJournal(folderURL: listFolder, process: UndoContractReplay.goneProcess)
        UndoKillPoints.hook = { point in point == .beforeSwap(1) }
        let outcome: JournaledWriteOutcome = JournaledWrite.perform(draft, in: dying)
        UndoKillPoints.hook = nil
        XCTAssertEqual(outcome, .stoppedByATest)
        XCTAssertEqual(try theNextLaunchsList().read().inFlight.count, 1, "the step is in flight")
    }

    /// The trail's lines of the new event.
    func errorLines() -> [String] {
        var result: [String] = []
        let text: String = ActivityTrail.store.activityText(includingPrompts: false)
        for line in text.components(separatedBy: "\n") where line.contains(" met an error ") {
            result.append(line)
        }
        return result
    }

    /// Runs recovery inside the lock, as before every change.
    func runRecovery(resolveRoot: @escaping (UndoWorkingFolder) -> URL?) throws {
        try theNextLaunchsList().withLock { writer in
            _ = UndoRecovery.run(writer, resolveRoot: resolveRoot)
        }
    }

    // MARK: - Functions: the tests

    /// A step whose working folder cannot be found: one line across two
    /// runs, the step left as it was. MUST FAIL with no line.
    func testAStepWhoseFolderCannotBeFoundGivesOneLineOnly() throws {
        try leaveAStepInFlight()
        try runRecovery(resolveRoot: { _ in nil })
        try runRecovery(resolveRoot: { _ in nil })
        let lines: [String] = errorLines()
        XCTAssertEqual(lines.count, 1, lines.description)
        XCTAssertTrue(
            lines.first?.hasSuffix("launch recovery met an error finding the working folder (publishPages). The change is left as it was.") == true,
            lines.description
        )
        XCTAssertEqual(try theNextLaunchsList().read().inFlight.count, 1, "the step is left in flight")
    }

    /// A step this version cannot read (a later version's op): one line
    /// across two runs. MUST FAIL with no line.
    func testAStepThisVersionCannotReadGivesOneLineOnly() throws {
        try leaveAStepInFlight()
        try makeTheStepUnreadable()
        let folder: URL = root
        try runRecovery(resolveRoot: { _ in folder })
        try runRecovery(resolveRoot: { _ in folder })
        let lines: [String] = errorLines()
        XCTAssertEqual(lines.count, 1, lines.description)
        XCTAssertTrue(
            lines.first?.hasSuffix("launch recovery met an error reading a change that stopped. The change is left as it was.") == true,
            lines.description
        )
    }

    /// The list could not be read while recovery held it: one line naming
    /// the kind of error, once across two tries. MUST FAIL with no line.
    func testAListThatCannotBeReadGivesOneLineOnly() async throws {
        try leaveAStepInFlight()
        UndoKillPoints.readOfTheListFails = { true }
        let folder: URL = root
        let first: Int = await UndoRecovery.recoverAndRederive(theNextLaunchsList(), resolveRoot: { _ in folder })
        let second: Int = await UndoRecovery.recoverAndRederive(theNextLaunchsList(), resolveRoot: { _ in folder })
        UndoKillPoints.readOfTheListFails = nil
        XCTAssertEqual(first + second, 0)
        let lines: [String] = errorLines()
        XCTAssertEqual(lines.count, 1, lines.description)
        XCTAssertTrue(
            lines.first?.hasSuffix("launch recovery met an error reading the undo list: UndoJournalError couldNotRead. It tries again at the next opening.") == true,
            lines.description
        )
    }

    /// Removing a list unused for 60 days that cannot be locked (another
    /// copy holds it): one line, and the list is left. MUST FAIL with no
    /// line.
    func testAnUnusedListThatCannotBeLockedGivesOneLine() throws {
        try FileManager.default.createDirectory(at: listFolder, withIntermediateDirectories: true)
        let holder: UndoJournal = UndoJournal(folderURL: listFolder)
        let other: UndoJournal = UndoJournal(folderURL: listFolder)
        var removed: Bool = true
        try holder.withLock { _ in
            removed = UndoListsLongUnused.removeIfLongUnused(other)
        }
        XCTAssertFalse(removed)
        XCTAssertTrue(FileManager.default.fileExists(atPath: listFolder.path))
        let lines: [String] = errorLines()
        XCTAssertEqual(lines.count, 1, lines.description)
        XCTAssertTrue(
            lines.first?.hasSuffix("launch recovery met an error removing an unused list: UndoJournalError lockBusy. The list is left as it was.") == true,
            lines.description
        )
    }

    /// The line builder names no free text: only the fixed words and the
    /// error's domain and code. MUST FAIL with no builder.
    func testTheLineCarriesTheDomainAndCodeNeverTheSentence() {
        let error: Error = CocoaError(.fileWriteNoPermission)
        let line: String = ActivityTrail.actionMetAnErrorLine(
            action: "launch recovery", step: "settling a change that stopped", about: "Publish Pages",
            errorKind: ActivityTrail.errorKind(error), next: "It tries again at the next opening."
        )
        XCTAssertEqual(
            line,
            "launch recovery met an error settling a change that stopped (Publish Pages): NSCocoaErrorDomain 513. It tries again at the next opening."
        )
        XCTAssertEqual(
            ActivityTrail.errorKind(UndoJournalError.couldNotStartASegment("/Users/someone/secret", systemError: 5)),
            "UndoJournalError couldNotStartASegment"
        )
    }

    /// Rewrites the in-flight step's first op to a kind this version does
    /// not know, as a later version's step would be.
    func makeTheStepUnreadable() throws {
        guard let walker = FileManager.default.enumerator(at: listFolder, includingPropertiesForKeys: nil) else {
            XCTFail("the list folder is there")
            return
        }
        var changed: Int = 0
        while let item = walker.nextObject() as? URL {
            guard let data = FileManager.default.contents(atPath: item.path), let text = String(data: data, encoding: .utf8) else {
                continue
            }
            // Keys are sorted, so the op's kind is the first "kind" after
            // the step's "ops".
            guard let ops = text.range(of: "\"ops\":[{"),
                  let kind = text.range(of: "\"kind\":\"", range: ops.upperBound..<text.endIndex) else {
                continue
            }
            var rewritten: String = text
            rewritten.insert(contentsOf: "aLaterVersions", at: kind.upperBound)
            if rewritten != text {
                try Data(rewritten.utf8).write(to: item)
                changed += 1
            }
        }
        XCTAssertGreaterThan(changed, 0, "the step's op was rewritten")
        let fold: UndoFold = try theNextLaunchsList().read()
        var unreadable: Int = 0
        for record in fold.inFlight where !record.isReadable {
            unreadable += 1
        }
        XCTAssertEqual(unreadable, 1, "the step is one this version cannot read")
    }
}
