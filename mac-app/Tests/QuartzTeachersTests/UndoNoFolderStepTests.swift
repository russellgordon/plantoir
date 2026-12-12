import XCTest
@testable import QuartzTeachers

/// U4d-7a of #899: a step with no working folder. A `JournaledStep` made
/// with `JournaledStep(maker:)` names no course, no section, no holds and no
/// working folder, and is made as ONE step of its `external` ops alone (7b's
/// Settings changes, `preference:<key>`). Its begin carries none of those
/// keys; it is read back, undone, redone and recovered through the same
/// paths as any other step (`UndoCheck.root` answers it). Planning a file
/// into it is a programming error, refused at `make()` with nothing written.
///
/// No working folder exists in any of these tests: the list lives in a
/// folder of its own, the preference in a store of the test's own (never
/// the app's), and `resolveRoot` counts every time it is asked.
@MainActor
final class UndoNoFolderStepTests: XCTestCase {

    // MARK: - Stored properties

    var listFolder: URL = FileManager.default.temporaryDirectory

    var suiteName: String = ""

    var store: UserDefaults = UserDefaults.standard

    var previousHook: ((_ action: String, _ course: String, _ section: Int?, _ change: UndoUnrecordedChange, _ why: String) -> Void)?

    static let key: String = "aPreferenceForTheNoFolderStep"

    static let target: String = "preference:aPreferenceForTheNoFolderStep"

    // MARK: - Setting up

    override func setUp() async throws {
        previousHook = UndoTrailHook.couldNotRecordLine
        let unique: String = UUID().uuidString
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-no-folder-list-\(unique)", isDirectory: true)
        suiteName = "UndoNoFolderStepTests-\(unique)"
        store = try XCTUnwrap(UserDefaults(suiteName: suiteName))
        store.set("before", forKey: UndoNoFolderStepTests.key)
        UndoJournalLocation.folderOverride = listFolder
        JournaledStep.modeOverride = .live
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        JournaledStep.modeOverride = nil
        UndoKillPoints.hook = nil
        UndoTrailHook.couldNotRecordLine = previousHook
        store.removePersistentDomain(forName: suiteName)
        try? FileManager.default.removeItem(at: listFolder)
    }

    // MARK: - Helpers

    func journal(processIsAlive: Bool = true) -> UndoJournal {
        if processIsAlive {
            return UndoJournal(folderURL: listFolder)
        }
        return UndoJournal(folderURL: listFolder, processIsAlive: { _ in false })
    }

    var places: UndoAppPreferences {
        return UndoAppPreferences(store: store)
    }

    /// A step with no working folder setting the test's preference from
    /// "before" to "after".
    func preferenceStep() -> JournaledStep {
        let step: JournaledStep = JournaledStep(maker: UndoStepMaker.sheet("changeSetting"))
        step.places = places
        step.setExternal(UndoNoFolderStepTests.target, from: .string("before"), to: .string("after"))
        return step
    }

    func newestRecord() throws -> UndoStepRecord {
        let fold: UndoFold = try journal().read()
        var newest: UndoStepRecord? = nil
        for (_, record) in fold.records {
            if newest == nil || record.step.seq > (newest?.step.seq ?? 0) {
                newest = record
            }
        }
        return try XCTUnwrap(newest)
    }

    /// The begin line of the newest step, as JSON members.
    func newestBeginLine() throws -> [String: Any] {
        let fileManager: FileManager = FileManager.default
        var begin: [String: Any]? = nil
        let names: [String] = try fileManager.contentsOfDirectory(atPath: listFolder.path)
        for name in names where name.hasSuffix(".jsonl") {
            let text: String = try String(contentsOf: listFolder.appendingPathComponent(name), encoding: .utf8)
            for line in text.split(separator: "\n") {
                guard let object = try JSONSerialization.jsonObject(with: Data(line.utf8)) as? [String: Any] else {
                    continue
                }
                if object["event"] as? String == "begin" {
                    begin = object
                }
            }
        }
        return try XCTUnwrap(begin, "no begin line in the list")
    }

    // MARK: - Functions

    /// ONE step on the list; its begin has no `course`, `section`, `holds`
    /// or `workingFolder`; the store holds the new value. MUST FAIL with
    /// `makeAsOps`' folder guard as it was (no step), and with a placeholder
    /// working folder written into the begin.
    func testAPreferenceStepIsOneStepWithNoCourseAndNoWorkingFolder() throws {
        try preferenceStep().make()

        XCTAssertEqual(store.string(forKey: UndoNoFolderStepTests.key), "after")
        XCTAssertEqual(try journal().read().records.count, 1)
        let record: UndoStepRecord = try newestRecord()
        XCTAssertNil(record.step.workingFolder, "a step with no working folder names none")
        XCTAssertNil(record.step.course)
        XCTAssertNil(record.step.section)
        XCTAssertNil(record.step.holds)
        XCTAssertEqual(record.step.action?.key, "changeSetting")
        XCTAssertEqual(record.step.ops.count, 1)
        XCTAssertEqual(record.step.ops.first?.knownKind, .external)
        XCTAssertEqual(record.step.ops.first?.target, UndoNoFolderStepTests.target)
        XCTAssertTrue(record.isReadable)
        let begin: [String: Any] = try newestBeginLine()
        let step: [String: Any] = try XCTUnwrap(begin["step"] as? [String: Any])
        for key in ["course", "section", "holds", "workingFolder"] {
            XCTAssertNil(step[key], "the begin carries no \(key)")
        }
    }

    /// Undo, then Redo: the store holds the old value, then the new one, and
    /// no working folder is ever asked for (none exists).
    func testAPreferenceStepIsUndoneAndRedoneWithNoFolder() throws {
        try preferenceStep().make()
        var foldersAskedFor: Int = 0

        let undone: UndoOutcome = journal().undoNewest(resolveRoot: { _ in
            foldersAskedFor += 1
            return nil
        }, places: places)
        XCTAssertEqual(undone, .undone(seq: 1))
        XCTAssertEqual(store.string(forKey: UndoNoFolderStepTests.key), "before")

        let redone: UndoOutcome = journal().redoNewest(resolveRoot: { _ in
            foldersAskedFor += 1
            return nil
        }, places: places)
        XCTAssertEqual(redone, .redone(seq: 1))
        XCTAssertEqual(store.string(forKey: UndoNoFolderStepTests.key), "after")
        XCTAssertEqual(foldersAskedFor, 0, "a step that names no path never asks for a folder")
        XCTAssertNil(try newestRecord().step.workingFolder)
    }

    /// A no-folder step with a file write planned beside its external op:
    /// `make()` refuses, nothing is written (the file, the store) and
    /// nothing goes on the list. MUST FAIL with the path refusal dropped.
    func testAFileWriteInAStepWithNoFolderIsRefusedAndNothingIsWritten() throws {
        let fileFolder: URL = listFolder.deletingLastPathComponent()
            .appendingPathComponent("undo-no-folder-file-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: fileFolder, withIntermediateDirectories: true)
        defer {
            try? FileManager.default.removeItem(at: fileFolder)
        }
        let fileURL: URL = fileFolder.appendingPathComponent("page.md")
        let step: JournaledStep = preferenceStep()
        step.writeNew(Data("# A page\n".utf8), to: fileURL)

        XCTAssertThrowsError(try step.make()) { error in
            XCTAssertEqual(error as? JournaledStepError, .aStepWithNoWorkingFolderNamesAPath)
        }
        XCTAssertFalse(FileManager.default.fileExists(atPath: fileURL.path), "nothing is written")
        XCTAssertEqual(store.string(forKey: UndoNoFolderStepTests.key), "before", "the preference is not set")
        XCTAssertEqual(try journal().read().records.count, 0, "nothing goes on the list")

        JournaledStep.modeOverride = .shadow
        XCTAssertThrowsError(try step.make(), "refused in shadow too: a programming error, never written plainly")
        XCTAssertFalse(FileManager.default.fileExists(atPath: fileURL.path))
        XCTAssertEqual(store.string(forKey: UndoNoFolderStepTests.key), "before")
    }

    /// A no-folder step whose process died after its begin is settled by
    /// recovery from the store's content: nothing took effect, so failed;
    /// and one killed before `applied`, with the value set, completed.
    func testRecoverySettlesANoFolderStepFromTheStore() async throws {
        UndoKillPoints.hook = { reached in reached == .afterBegin }
        XCTAssertThrowsError(try preferenceStep().make())
        UndoKillPoints.hook = nil
        XCTAssertEqual(try journal().read().inFlight.count, 1, "the step is left in flight")

        let testPlaces: UndoAppPreferences = places
        await UndoRecovery.recoverAndRederive(journal(processIsAlive: false), resolveRoot: { _ in nil }, places: testPlaces)

        XCTAssertEqual(store.string(forKey: UndoNoFolderStepTests.key), "before")
        XCTAssertEqual(try journal().read().records[1]?.phase, .failed)

        UndoKillPoints.hook = { reached in reached == .beforeApplied }
        XCTAssertThrowsError(try preferenceStep().make())
        UndoKillPoints.hook = nil
        XCTAssertEqual(store.string(forKey: UndoNoFolderStepTests.key), "after")

        await UndoRecovery.recoverAndRederive(journal(processIsAlive: false), resolveRoot: { _ in nil }, places: testPlaces)

        XCTAssertEqual(store.string(forKey: UndoNoFolderStepTests.key), "after")
        XCTAssertEqual(try journal().read().records[2]?.phase, .done)
    }

    /// In shadow, with a list that cannot be written (a FILE where its
    /// folder would go): the store still holds the new value, and one trail
    /// line says the step could not be recorded.
    func testInShadowAListThatCannotBeWrittenStillSetsThePreference() throws {
        JournaledStep.modeOverride = .shadow
        let blocked: URL = listFolder.deletingLastPathComponent()
            .appendingPathComponent("undo-no-folder-blocked-\(UUID().uuidString)")
        try Data("a file, not a folder".utf8).write(to: blocked)
        defer {
            try? FileManager.default.removeItem(at: blocked)
        }
        UndoJournalLocation.folderOverride = blocked.appendingPathComponent("undo", isDirectory: true)
        var lines: [String] = []
        var changes: [UndoUnrecordedChange] = []
        UndoTrailHook.couldNotRecordLine = { action, course, section, change, why in
            lines.append(UndoTrail.couldNotRecordLine(action: action, course: course, section: section, change: change, why: why))
            changes.append(change)
        }

        XCTAssertNoThrow(try preferenceStep().make())

        XCTAssertEqual(store.string(forKey: UndoNoFolderStepTests.key), "after")
        XCTAssertEqual(lines.count, 1, lines.joined(separator: "\n"))
        XCTAssertEqual(changes, [.wentAhead])
        XCTAssertTrue(lines.first?.hasPrefix("the undo list could not record changeSetting") ?? false, lines.joined(separator: "\n"))
    }
}
