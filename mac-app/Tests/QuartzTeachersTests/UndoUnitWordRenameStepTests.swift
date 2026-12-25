import Darwin
import XCTest
@testable import QuartzTeachers

/// U4d-3 of #899: the unit-word rename (Course Settings ▸ the unit word's
/// Rename…, `UnitWordRenameSheet` → `UnitWordRenamer.carryOut`;
/// `UnitWordRenamer.rename` for tests and other callers) lands as ONE step,
/// in `SpecialFolderRenamer.rename`'s shape since U4b.
///
/// Every class page that is retitled is a `move` to its new name and an
/// edit of its new text named at that new name, after the move
/// (`undoJournal.opKinds.wholeOps`); every page whose links change is a
/// write planned from the text read at plan time; and `unit_word` is set
/// by `CourseConfiguration.planRecordOnDisk` in the same step. Whole or
/// absent. The rename record is written before the step and cleared after
/// it, as `RenameRecordClaim` does for a folder rename.
///
/// The course sits in `courses/` of a working folder of its own, with the
/// list in a folder of its own and the door live, so every step is
/// recorded and can be read back, undone and redone.
@MainActor
final class UndoUnitWordRenameStepTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = FileManager.default.temporaryDirectory

    var listFolder: URL = FileManager.default.temporaryDirectory

    var madeFolders: [URL] = []

    var previousTrail: ProblemReportStore = ActivityTrail.store

    static let created: String = "created: 2026-09-08T07:00:00.000-0400"

    static let classesIndex: String = "---\ntitle: All Classes\n---\n"
        + "Start at [[Unit 1, Day 1|the first day]], then ![[Unit 1, Day 2#Agenda]].\n"
        + "By the end of Unit 3 you will have met [[Unit 2, Day 1]].\n"

    static let loops: String = "---\ntitle: Loops\n---\nTaught in [[Unit 1, Day 2]]. See also [[Unit 2 Test]].\n"

    // MARK: - Computed properties

    var coursesURL: URL {
        return root.appendingPathComponent("courses", isDirectory: true)
    }

    var courseURL: URL {
        return coursesURL.appendingPathComponent("ICS3U", isDirectory: true)
    }

    var configURL: URL {
        return courseURL.appendingPathComponent("course_config.json")
    }

    var recordURL: URL {
        return UnitWordRenamer.renameMarkerURL(courseDirectory: courseURL)
    }

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        try freshStart()
    }

    override func tearDown() async throws {
        UnitWordRenamer.afterThePlanIsRead = nil
        UndoKillPoints.beforeTheRename = nil
        UndoKillPoints.hook = nil
        UndoKillPoints.stagingWriteFailsAt = nil
        UndoOnAnExFATDriveTests.unmount()
        UndoJournalLocation.folderOverride = nil
        ActivityTrail.store = previousTrail
        for folder in madeFolders {
            try? FileManager.default.removeItem(at: folder)
        }
    }

    // MARK: - Helpers

    /// A new working folder and a new list, for a test that needs a second
    /// course from scratch.
    func freshStart() throws {
        let unique: String = UUID().uuidString
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-unit-word-\(unique)", isDirectory: true)
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-unit-word-list-\(unique)", isDirectory: true)
        madeFolders.append(root)
        madeFolders.append(listFolder)
        try FileManager.default.createDirectory(at: courseURL, withIntermediateDirectories: true)
        UndoJournalLocation.folderOverride = listFolder
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent(".trail"))
    }

    /// Writes `text` at a path inside the course, making its folders.
    func put(_ text: String, at relativePath: String) throws {
        let url: URL = courseURL.appendingPathComponent(relativePath)
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data(text.utf8).write(to: url)
    }

    /// The text of a class page called `title`, whose body links at `link`
    /// when one is given.
    static func classPage(_ title: String, linkingTo link: String? = nil) -> String {
        var page: String = "---\ntitle: \(title)\npublish: true\n\(created)\n---\n\n\(title)\n"
        if let link {
            page += "Next: [[\(link)]]\n"
        }
        return page
    }

    /// A two-section course: three class pages under the word "Unit" (the
    /// first linking at the second), a class page that is nobody's unit, a
    /// section index linking at three of them, and a shared page linking at
    /// one.
    func buildCourse() throws -> Course {
        let configuration: [String: Any] = [
            "course_code": "ICS3U",
            "course_name": "Introduction to Computer Science",
            "section_numbers": [1, 2],
            "num_sections": 2,
            "per_section_folders": ["All Classes"],
            "shared_folders": ["Concepts"],
            "per_section_files": [],
        ]
        let data: Data = try JSONSerialization.data(withJSONObject: configuration, options: [.prettyPrinted, .sortedKeys])
        try data.write(to: configURL)
        try put(UndoUnitWordRenameStepTests.classPage("Unit 1, Day 1", linkingTo: "Unit 1, Day 2"),
                at: "section1/All Classes/Unit 1, Day 1.md")
        try put(UndoUnitWordRenameStepTests.classPage("Unit 1, Day 2"), at: "section1/All Classes/Unit 1, Day 2.md")
        try put(UndoUnitWordRenameStepTests.classPage("Field Trip"), at: "section1/All Classes/Field Trip.md")
        try put(UndoUnitWordRenameStepTests.classPage("Unit 2, Day 1"), at: "section2/All Classes/Unit 2, Day 1.md")
        try put(UndoUnitWordRenameStepTests.classesIndex, at: "section1/All Classes/index.md")
        try put(UndoUnitWordRenameStepTests.loops, at: "Concepts/Loops.md")
        let loaded: CourseConfiguration = try CourseConfiguration(contentsOf: configURL)
        return Course(code: "ICS3U", directoryURL: courseURL, configuration: loaded)
    }

    /// Plans the rename from the disk as it is, then carries it out as the
    /// sheet does: read, back up, carry out.
    @discardableResult
    func renameTheWord(_ oldWord: String, to newWord: String, in course: Course) async throws -> UnitWordRenameOutcome {
        let plan: UnitWordRenamePlan = UnitWordRenamer.plan(from: oldWord, to: newWord, in: course)
        return try await UnitWordRenamer.rename(plan, in: course, coursesDirectoryURL: coursesURL)
    }

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    /// Every step on the list, oldest first.
    func steps() throws -> [UndoStepRecord] {
        let fold: UndoFold = try journal().read()
        var records: [UndoStepRecord] = []
        for (_, record) in fold.records {
            records.append(record)
        }
        records.sort { first, second in
            return first.step.seq < second.step.seq
        }
        return records
    }

    /// The one step on the list, failing when there is not exactly one.
    func theOneStep(file: StaticString = #filePath, line: UInt = #line) throws -> UndoStepRecord {
        let records: [UndoStepRecord] = try steps()
        XCTAssertEqual(records.count, 1, "steps on the list", file: file, line: line)
        return try XCTUnwrap(records.last, file: file, line: line)
    }

    /// Each move's `from` and `to`, in op order.
    func moves(in record: UndoStepRecord) -> [String] {
        var result: [String] = []
        for op in record.step.ops where op.knownKind == .move {
            result.append((op.from ?? "") + " -> " + (op.to ?? ""))
        }
        return result
    }

    /// The pages the step changes in place, each once: a page whose front
    /// matter alone changes is recorded as `editLine` ops, any other as one
    /// `writeFile` (the door's own rule, `JournaledWrite.ops(for:)`).
    func pagesChanged(in record: UndoStepRecord) -> [String] {
        var result: [String] = []
        for op in record.step.ops where op.knownKind == .editLine || op.knownKind == .writeFile {
            let path: String = op.path ?? ""
            if !result.contains(path) {
                result.append(path)
            }
        }
        result.sort()
        return result
    }

    /// The key paths of the `editJSON` ops, each after its file's path.
    func editedKeys(in record: UndoStepRecord) -> [String] {
        var result: [String] = []
        for op in record.step.ops where op.knownKind == .editJSON {
            result.append((op.path ?? "") + " " + (op.keyPath ?? []).joined(separator: "."))
        }
        return result
    }

    /// Every file's bytes under a folder, by path inside it.
    func files(at folder: URL) -> [String: Data] {
        var found: [String: Data] = [:]
        guard let walker = FileManager.default.enumerator(atPath: folder.path) else {
            return found
        }
        while let relative = walker.nextObject() as? String {
            let url: URL = folder.appendingPathComponent(relative)
            var isFolder: ObjCBool = false
            if FileManager.default.fileExists(atPath: url.path, isDirectory: &isFolder) && !isFolder.boolValue {
                found[relative] = (try? Data(contentsOf: url)) ?? Data()
            }
        }
        return found
    }

    /// The settings file's values, compared by value: Undo and Redo move
    /// each member by the door's member rule, which writes a value compactly
    /// (U4a).
    func settingsValues(in found: inout [String: Data]) throws -> NSDictionary? {
        let settings: Data = found.removeValue(forKey: "course_config.json") ?? Data()
        return try JSONSerialization.jsonObject(with: settings) as? NSDictionary
    }

    func text(_ relativePath: String) -> String? {
        return try? String(contentsOf: courseURL.appendingPathComponent(relativePath), encoding: .utf8)
    }

    func exists(_ relativePath: String) -> Bool {
        return FileManager.default.fileExists(atPath: courseURL.appendingPathComponent(relativePath).path)
    }

    func unitWordOnDisk() throws -> String? {
        let values: [String: Any]? = try JSONSerialization.jsonObject(with: try Data(contentsOf: configURL)) as? [String: Any]
        return values?["unit_word"] as? String
    }

    func trailText() -> String {
        return ActivityTrail.store.activityText(includingPrompts: true)
    }

    /// Every name in a folder, as the bytes the disk stores (`readdir`).
    func names(inFolderAt path: String) -> [[UInt8]] {
        return ReferenceTreeCopier.names(inFolderAt: UndoPlacePath.url(forPath: path))
    }

    func hex(_ bytes: [UInt8]) -> String {
        var parts: [String] = []
        for byte in bytes {
            parts.append(String(format: "%02x", byte))
        }
        return parts.joined(separator: " ")
    }

    func hexList(_ found: [[UInt8]]) -> [String] {
        var result: [String] = []
        for name in found {
            result.append(hex(name))
        }
        return result
    }

    func undo(file: StaticString = #filePath, line: UInt = #line) {
        let workingFolder: URL = root
        let outcome: UndoOutcome = journal().undoNewest(resolveRoot: { _ in workingFolder }, places: UndoMemoryPlaces())
        guard case .undone = outcome else {
            XCTFail("Undo came to \(outcome)", file: file, line: line)
            return
        }
    }

    func redo(file: StaticString = #filePath, line: UInt = #line) {
        let workingFolder: URL = root
        let outcome: UndoOutcome = journal().redoNewest(resolveRoot: { _ in workingFolder }, places: UndoMemoryPlaces())
        guard case .redone = outcome else {
            XCTFail("Redo came to \(outcome)", file: file, line: line)
            return
        }
    }

    /// Nothing of the rename on disk: every class page under its old name,
    /// the links and the settings as they were, no step applied.
    func assertNothingChanged(configBefore: Data, file: StaticString = #filePath, line: UInt = #line) throws {
        XCTAssertTrue(exists("section1/All Classes/Unit 1, Day 1.md"), "a page was moved", file: file, line: line)
        XCTAssertTrue(exists("section1/All Classes/Unit 1, Day 2.md"), "a page was moved", file: file, line: line)
        XCTAssertTrue(exists("section2/All Classes/Unit 2, Day 1.md"), "a page was moved", file: file, line: line)
        XCTAssertFalse(exists("section1/All Classes/Module 1, Day 1.md"), "a page was moved", file: file, line: line)
        XCTAssertFalse(exists("section2/All Classes/Module 2, Day 1.md"), "a page was moved", file: file, line: line)
        XCTAssertEqual(text("section1/All Classes/index.md"), UndoUnitWordRenameStepTests.classesIndex,
                       "a link was rewritten", file: file, line: line)
        XCTAssertEqual(try Data(contentsOf: configURL), configBefore, "the settings changed", file: file, line: line)
        for record in try steps() {
            XCTAssertNotEqual(record.phase, .done, "a step was applied", file: file, line: line)
        }
    }

    // MARK: - 1: one step

    /// 1. "Unit" renamed to "Module" in a course of three unit class pages
    /// over two sections, an index and a shared page linking at them: ONE
    /// step, made by the sheet as `renameUnitWord`, holding the course: a
    /// `move` of each class page to its new name, each one's new text named
    /// at its new name, each linking page's new text, and `unit_word` as an
    /// `editJSON`; the pages, links and settings on disk are today's result.
    /// MUST FAIL with a class page moved by `moveItem`, or with `unit_word`
    /// written by `recordOnDisk` after the step.
    func testTheRenameIsOneStep() async throws {
        let course: Course = try buildCourse()
        let outcome: UnitWordRenameOutcome = try await renameTheWord("Unit", to: "Module", in: course)

        let record: UndoStepRecord = try theOneStep()
        XCTAssertEqual(record.phase, .done)
        XCTAssertEqual(record.step.action?.key, "renameUnitWord")
        XCTAssertEqual(record.step.madeBy, "sheet")
        XCTAssertEqual(record.step.course, "ICS3U")
        XCTAssertEqual(record.step.holds, "course")
        XCTAssertNil(record.step.section)
        XCTAssertEqual(moves(in: record).sorted(), [
            "courses/ICS3U/section1/All Classes/Unit 1, Day 1.md -> courses/ICS3U/section1/All Classes/Module 1, Day 1.md",
            "courses/ICS3U/section1/All Classes/Unit 1, Day 2.md -> courses/ICS3U/section1/All Classes/Module 1, Day 2.md",
            "courses/ICS3U/section2/All Classes/Unit 2, Day 1.md -> courses/ICS3U/section2/All Classes/Module 2, Day 1.md",
        ])
        XCTAssertEqual(pagesChanged(in: record), [
            "courses/ICS3U/Concepts/Loops.md",
            "courses/ICS3U/section1/All Classes/Module 1, Day 1.md",
            "courses/ICS3U/section1/All Classes/Module 1, Day 2.md",
            "courses/ICS3U/section1/All Classes/index.md",
            "courses/ICS3U/section2/All Classes/Module 2, Day 1.md",
        ])
        XCTAssertEqual(editedKeys(in: record), ["courses/ICS3U/course_config.json unit_word"])

        XCTAssertEqual(outcome.pagesRenamed, 3)
        XCTAssertEqual(outcome.linksRewritten, 5)
        XCTAssertEqual(outcome.pagesNotWritten, 0)
        XCTAssertEqual(
            text("section1/All Classes/Module 1, Day 1.md"),
            "---\ntitle: Module 1, Day 1\npublish: true\n\(UndoUnitWordRenameStepTests.created)\n---\n\n"
                + "Unit 1, Day 1\nNext: [[Module 1, Day 2]]\n"
        )
        XCTAssertEqual(
            text("section2/All Classes/Module 2, Day 1.md"),
            "---\ntitle: Module 2, Day 1\npublish: true\n\(UndoUnitWordRenameStepTests.created)\n---\n\nUnit 2, Day 1\n"
        )
        XCTAssertFalse(exists("section1/All Classes/Unit 1, Day 1.md"))
        XCTAssertEqual(text("section1/All Classes/Field Trip.md"), UndoUnitWordRenameStepTests.classPage("Field Trip"))
        XCTAssertEqual(
            text("section1/All Classes/index.md"),
            "---\ntitle: All Classes\n---\n"
                + "Start at [[Module 1, Day 1|the first day]], then ![[Module 1, Day 2#Agenda]].\n"
                + "By the end of Unit 3 you will have met [[Module 2, Day 1]].\n"
        )
        XCTAssertEqual(
            text("Concepts/Loops.md"),
            "---\ntitle: Loops\n---\nTaught in [[Module 1, Day 2]]. See also [[Unit 2 Test]].\n"
        )
        XCTAssertEqual(try unitWordOnDisk(), "Module")
        XCTAssertEqual(course.configuration.unitWord, "Module", "the course's own copy follows the file")
        XCTAssertFalse(course.configuration.hasUnsavedChanges)
        XCTAssertFalse(FileManager.default.fileExists(atPath: recordURL.path), "the record outlived a whole rename")
    }

    // MARK: - 2: a page changed after the plan

    /// 2. A class page changed by another program after the plan read it and
    /// before the step, in a way the step's own change meets (its title, the
    /// line the rename retitles): nothing changed (no page moved, no link,
    /// no settings), no step applied, and the record put back as it was
    /// (none). A change elsewhere in the page is kept and carried by the
    /// move instead: the door records a title-only retitle as `editLine`
    /// ops, which merge a change on another line rather than refuse it
    /// (`JournaledWrite.ops(for:)`, as U4d-2 found for Add Section).
    func testAClassPageChangedAfterThePlanChangesNothing() async throws {
        let course: Course = try buildCourse()
        let configBefore: Data = try Data(contentsOf: configURL)
        let page: URL = courseURL.appendingPathComponent("section2/All Classes/Unit 2, Day 1.md")
        let theirs: String = UndoUnitWordRenameStepTests.classPage("Unit 2, Day 1")
            .replacingOccurrences(of: "title: Unit 2, Day 1", with: "title: Their Title") + "Their edit.\n"
        UnitWordRenamer.afterThePlanIsRead = {
            try? Data(theirs.utf8).write(to: page)
        }

        do {
            try await renameTheWord("Unit", to: "Module", in: course)
            XCTFail("a rename planned from a page changed since went ahead")
        } catch {
        }
        try assertNothingChanged(configBefore: configBefore)
        XCTAssertEqual(text("section2/All Classes/Unit 2, Day 1.md"), theirs, "the other program's edit was written over")
        XCTAssertEqual(course.configuration.unitWord, "Unit")
        XCTAssertFalse(FileManager.default.fileExists(atPath: recordURL.path), "a refused rename left its record")
        XCTAssertFalse(trailText().contains("renamed the word for a unit"), trailText())
    }

    /// 2b. A page whose links change, changed by another program after the
    /// plan read it and before the step: refused the same way, and the
    /// other program's edit kept. MUST FAIL with the page planned by
    /// `write(_:to:)` (which reads its before only when it is planned, so
    /// the change would be written over).
    func testALinkingPageChangedAfterThePlanChangesNothing() async throws {
        let course: Course = try buildCourse()
        let configBefore: Data = try Data(contentsOf: configURL)
        let loops: URL = courseURL.appendingPathComponent("Concepts/Loops.md")
        let theirs: String = UndoUnitWordRenameStepTests.loops + "Their edit.\n"
        UnitWordRenamer.afterThePlanIsRead = {
            try? Data(theirs.utf8).write(to: loops)
        }

        do {
            try await renameTheWord("Unit", to: "Module", in: course)
            XCTFail("a rename planned from a page changed since went ahead")
        } catch {
        }
        try assertNothingChanged(configBefore: configBefore)
        XCTAssertEqual(text("Concepts/Loops.md"), theirs, "the other program's edit was written over")
        XCTAssertFalse(FileManager.default.fileExists(atPath: recordURL.path), "a refused rename left its record")
    }

    // MARK: - 3: a page in the way

    /// 2c. A folder that cannot be written to (ruling 211.25E): the accepted
    /// sentence, never the computer's own report, which goes in the activity
    /// record instead; and nothing was changed.
    func testAFolderThatCannotBeWrittenSaysTheAcceptedSentenceAndIsRecorded() async throws {
        let course: Course = try buildCourse()
        let configBefore: Data = try Data(contentsOf: configURL)
        let folder: URL = courseURL.appendingPathComponent("section1/All Classes")
        try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: folder.path)
        defer { try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: folder.path) }
        let words: [String: Any] = try WorkLeaseLivenessTests.sharedRules(["specialNames", "renameUnitWord", "problems"])
        let accepted: String = try XCTUnwrap(words["recordNotWritten"] as? String)

        do {
            try await renameTheWord("Unit", to: "Module", in: course)
            XCTFail("a rename in a folder that cannot be written went ahead")
        } catch let problem as UnitWordRenameProblem {
            XCTAssertEqual(problem.localizedDescription, accepted)
            XCTAssertEqual(problem.nothingRenamedBecause, .theFolderCouldNotBeWritten, "the sheet would not say it in the alert")
            XCTAssertFalse(problem.changedTheCourse)
        }
        try assertNothingChanged(configBefore: configBefore)
        XCTAssertTrue(trailText().contains("ICS3U · the word for a unit was not renamed: "), trailText())
        XCTAssertFalse(trailText().contains("renamed the word for a unit"), trailText())
    }

    /// 2d. The alert says the accepted sentence and no other word: its first
    /// sentence is the title, its second the way out (ruling 219.1).
    func testTheAlertSaysTheAcceptedSentenceWhole() throws {
        let words: [String: Any] = try WorkLeaseLivenessTests.sharedRules(["specialNames", "renameUnitWord", "problems"])
        let accepted: String = try XCTUnwrap(words["recordNotWritten"] as? String)
        let stopped: StoppedChange = StoppedChange.unitWordNotRenamed(because: .theFolderCouldNotBeWritten)
        XCTAssertEqual(([stopped.title] + stopped.paragraphs).joined(separator: " "), accepted)
        XCTAssertTrue(stopped.title.hasSuffix("."), stopped.title)
        XCTAssertEqual(stopped.paragraphs.count, 1)

        let sheet: URL = AlertLookTests.appFolder().appendingPathComponent("Views/CourseSettings/UnitWordRenameSheet.swift")
        let code: String = TextFieldStyleScanTests.codeWithoutComments(try String(contentsOf: sheet, encoding: .utf8))
        XCTAssertTrue(code.contains(".stoppedChangeAlert(stoppedChange"), "the sheet has no alert for it")
        XCTAssertTrue(code.contains("stoppedChange = StoppedChange.unitWordNotRenamed(because: reason)"), "nothing raises the alert")
    }

    // MARK: - 2e: a full disk, wherever it filled (rulings 224.3 and 225.2)

    /// Every case of the contract's `aFullDisk` that is this Mac's: a full
    /// disk says so at the backup, at the Undo list and at a page; any other
    /// cause keeps its own words; and nothing is changed. MUST FAIL with the
    /// full disk not asked about at each of the three.
    func testEachStopSaysWhichOfTheThreeStoppedIt() async throws {
        let words: [String: Any] = try WorkLeaseLivenessTests.sharedRules(["specialNames", "renameUnitWord", "problems"])
        let fullDisk: [String: Any] = try XCTUnwrap(words["aFullDisk"] as? [String: Any])
        let titles: [String: String] = try XCTUnwrap(fullDisk["title"] as? [String: String])
        let buttons: [String: [String]] = try XCTUnwrap(fullDisk["buttons"] as? [String: [String]])
        let backup: [String: Any] = try WorkLeaseLivenessTests.contract(
            "course-management.json", ["backups", "stoppedByTheBackup", "wording"]
        )
        var casesRun: Int = 0
        for oneCase in try XCTUnwrap(fullDisk["cases"] as? [[String: Any]]) {
            if let onlyOn = oneCase["onlyOn"] as? String, onlyOn != "mac" {
                continue
            }
            let place: String = try XCTUnwrap(oneCase["stoppedAt"] as? String)
            let diskIsFull: Bool = try XCTUnwrap(oneCase["diskIsFull"] as? Bool)
            let what: String = place + ", full: \(diskIsFull)"
            let stopped: StoppedChange = try await whatIsSaid(whenStoppedAt: place, diskIsFull: diskIsFull)
            let said: String = ([stopped.title] + stopped.paragraphs).joined(separator: " ")
            switch oneCase["says"] as? String {
            case "aFullDisk":
                XCTAssertEqual(stopped.title, titles["mac"], what)
                XCTAssertEqual(stopped.paragraphs, [try XCTUnwrap(fullDisk["sentence"] as? String)], what)
            case "recordNotWritten":
                XCTAssertEqual(said, words["recordNotWritten"] as? String, what)
            case "stoppedByTheBackup":
                XCTAssertEqual(stopped.title, "ICS3U could not be backed up, so nothing was renamed.", what)
                XCTAssertEqual(stopped.paragraphs, [try XCTUnwrap(backup["anyOther"] as? String)], what)
            default:
                XCTFail("\(what): no such words")
            }
            XCTAssertEqual([stopped.leaveButton, stopped.tryAgainButton], buttons["mac"], what)
            casesRun += 1
        }
        XCTAssertEqual(casesRun, 6)
    }

    /// The backup: a drive that is gone is not a full disk, and a picture
    /// that cannot be read keeps the sentence that names it. MUST FAIL with
    /// every failure of the backup said as a full disk.
    func testTheBackupsOtherReasonsAreNotAFullDisk() {
        let goneReasons: [Error] = [
            NSError(domain: NSPOSIXErrorDomain, code: Int(ENXIO)), CocoaError(.fileNoSuchFile), CocoaError(.fileWriteVolumeReadOnly),
        ]
        for reason in goneReasons {
            let stopped: StoppedChange = StoppedChange.unitWordNotRenamed(course: "ICS3U", backupStoppedBy: reason)
            XCTAssertEqual(stopped.title, "ICS3U could not be backed up, so nothing was renamed.", "\(reason)")
            XCTAssertEqual(stopped.paragraphs, [BackupStopped.Wording.anyOther], "\(reason)")
        }
        let aPicture: SharedMediaStore.Problem = .mediaNameCannotBeKept("a\\b.png")
        let stopped: StoppedChange = StoppedChange.unitWordNotRenamed(course: "ICS3U", backupStoppedBy: aPicture)
        XCTAssertEqual(stopped.title, "ICS3U could not be backed up, so nothing was renamed.")
        XCTAssertEqual(stopped.paragraphs, [aPicture.localizedDescription])
    }

    /// What the sheet's alert says of a rename stopped at `place`, in a course
    /// of its own that is checked to be as it was.
    private func whatIsSaid(whenStoppedAt place: String, diskIsFull: Bool) async throws -> StoppedChange {
        if place == "theBackup" {
            let reason: Error = SharedMediaStore.problem(ofSystemError: diskIsFull ? ENOSPC : EIO)
            return StoppedChange.unitWordNotRenamed(course: "ICS3U", backupStoppedBy: reason)
        }
        try freshStart()
        let course: Course = try buildCourse()
        let configBefore: Data = try Data(contentsOf: configURL)
        let plan: UnitWordRenamePlan = UnitWordRenamer.plan(from: "Unit", to: "Module", in: course)
        let backupURL: URL = root.appendingPathComponent("a-backup.zip")
        let classes: URL = courseURL.appendingPathComponent("section1/All Classes")
        defer {
            UndoKillPoints.stagingWriteFailsAt = nil
            try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: classes.path)
            try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: listFolder.path)
        }
        switch (place, diskIsFull) {
        case ("theUndoList", true):
            try UndoUnitWordRenameStepTests.putTheListOnAFullDisk(under: root)
        case ("theUndoList", false):
            try FileManager.default.createDirectory(at: listFolder, withIntermediateDirectories: true)
            try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: listFolder.path)
        case ("aPage", true):
            // Every write: the first files of the step are moves, which write nothing.
            UndoKillPoints.stagingWriteFailsAt = { _ in true }
        case ("aPage", false):
            try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: classes.path)
        default:
            XCTFail("no way to stop a rename at \(place)")
        }
        var stopped: StoppedChange? = nil
        do {
            _ = try await UnitWordRenamer.carryOut(plan, in: course, backupURL: backupURL)
            XCTFail("\(place), full: \(diskIsFull): the rename went ahead")
        } catch let problem as UnitWordRenameProblem {
            XCTAssertFalse(problem.changedTheCourse)
            let reason: UnitWordNotRenamed = try XCTUnwrap(
                problem.nothingRenamedBecause, "\(place), full: \(diskIsFull): \(problem.sentence)"
            )
            let said: StoppedChange = StoppedChange.unitWordNotRenamed(because: reason)
            XCTAssertEqual(problem.sentence, ([said.title] + said.paragraphs).joined(separator: " "))
            stopped = said
        }
        UndoOnAnExFATDriveTests.unmount()
        XCTAssertEqual(try Data(contentsOf: configURL), configBefore, place)
        XCTAssertEqual(text("section1/All Classes/Unit 1, Day 1.md"),
                       UndoUnitWordRenameStepTests.classPage("Unit 1, Day 1", linkingTo: "Unit 1, Day 2"), place)
        XCTAssertFalse(exists("section1/All Classes/Module 1, Day 1.md"), place)
        XCTAssertEqual(text("Concepts/Loops.md"), UndoUnitWordRenameStepTests.loops, place)
        XCTAssertTrue(trailText().contains("ICS3U · the word for a unit was not renamed: "), place)
        return try XCTUnwrap(stopped)
    }

    /// The list in a small disk of its own with no room left on it: never the
    /// Mac's own disk.
    static func putTheListOnAFullDisk(under root: URL) throws {
        let parent: URL = root.appendingPathComponent(".small-disk", isDirectory: true)
        let mountPoint: URL = parent.appendingPathComponent("disk", isDirectory: true)
        try FileManager.default.createDirectory(at: mountPoint, withIntermediateDirectories: true)
        let imageURL: URL = parent.appendingPathComponent("small.dmg")
        let made: Int32? = UndoOnAnExFATDriveTests.runHdiutil(
            ["create", "-size", "16m", "-fs", "HFS+", "-volname", "PlantoirSmall", imageURL.path]
        )
        if made != 0 {
            throw XCTSkip("hdiutil could not make a disk image here (\(UndoOnAnExFATDriveTests.said(made))), so no disk was filled")
        }
        UndoOnAnExFATDriveTests.mountedAt.withLock { (stored: inout URL?) in
            stored = mountPoint
        }
        let mounted: Int32? = UndoOnAnExFATDriveTests.runHdiutil(
            ["attach", "-nobrowse", "-noverify", "-mountpoint", mountPoint.path, imageURL.path]
        )
        if mounted != 0 {
            throw XCTSkip("hdiutil could not mount a disk image here (\(UndoOnAnExFATDriveTests.said(mounted))), so no disk was filled")
        }
        var about: statfs = statfs()
        XCTAssertEqual(statfs(mountPoint.path, &about), 0)
        try XCTSkipIf(Int64(about.f_bavail) * Int64(about.f_bsize) > 32 * 1_048_576, "the small disk is not mounted")
        let list: URL = mountPoint.appendingPathComponent("list", isDirectory: true)
        try FileManager.default.createDirectory(at: list, withIntermediateDirectories: true)
        UndoJournalLocation.folderOverride = list
        ReferenceImportDiskFullTests.fillTheDisk(with: mountPoint.appendingPathComponent("holiday.mov"))
    }

    /// 3. A page already at a planned new name: refused before anything
    /// moves, with today's problem sentence (`plan.problems`), no step.
    func testAPageInTheWayRefusesBeforeAnythingMoves() async throws {
        let course: Course = try buildCourse()
        try put(UndoUnitWordRenameStepTests.classPage("Module 1, Day 2"), at: "section1/All Classes/Module 1, Day 2.md")
        let configBefore: Data = try Data(contentsOf: configURL)

        do {
            try await renameTheWord("Unit", to: "Module", in: course)
            XCTFail("a rename onto a page in the way went ahead")
        } catch {
            XCTAssertEqual(
                error.localizedDescription,
                UnitWordRenameWording.problemPageInTheWay(courseCode: "ICS3U", sectionNumber: 1, name: "Module 1, Day 2")
            )
        }
        try assertNothingChanged(configBefore: configBefore)
        XCTAssertEqual(try steps().count, 0, "a step for a rename that was refused")
    }

    // MARK: - 4: the record

    /// 4c. Live, the list alone settles a stopped rename (#899 u7-19): no
    /// rename record is on disk while the step is made, nor after it. MUST
    /// FAIL with the record written in live mode.
    func testLiveTheRenameWritesNoRecord() async throws {
        let course: Course = try buildCourse()
        let record: URL = recordURL
        let seenWhileMaking: UndoSeam<[Bool]> = UndoSeam([])
        UndoKillPoints.beforeTheRename = { _, _ in
            let recordIsThere: Bool = FileManager.default.fileExists(atPath: record.path)
            seenWhileMaking.change { (all: inout [Bool]) in
                all.append(recordIsThere)
            }
        }

        try await renameTheWord("Unit", to: "Module", in: course)

        XCTAssertFalse(seenWhileMaking.value.isEmpty, "the step was not made through the door")
        XCTAssertFalse(seenWhileMaking.value.contains(true), "a live rename wrote a rename record")
        XCTAssertFalse(FileManager.default.fileExists(atPath: record.path))
    }

    // MARK: - 4d: every window knows (#899 u7-19b)

    /// The second window's copy of the course: its own `Course`, read from
    /// the same disk.
    func anotherWindowsCopy() throws -> Course {
        let loaded: CourseConfiguration = try CourseConfiguration(contentsOf: configURL)
        return Course(code: "ICS3U", directoryURL: courseURL, configuration: loaded)
    }

    /// This process's course-wide build lease on ICS3U: what another program
    /// (the outside assistant's server) reads.
    var buildLeaseURL: URL {
        let activity: URL = WorkLeaseFiles.activityDirectory(coursesDirectory: coursesURL)
        let name: String = WorkLeaseFiles.fileName(courseCode: "ICS3U", kind: WorkLeaseFiles.buildKind, pid: getpid())
        return activity.appendingPathComponent(name)
    }

    /// 4d. Live, with the rename held part way through its swap, another
    /// window and the assistant know from the one claim, with no record on
    /// disk: the second window's Rename is refused, Add Class… in a new unit
    /// or as a copy waits, Restore Section N is withdrawn and refused, and
    /// another program sees a course-wide build lease. Once the rename is
    /// whole, all of it is let go. MUST FAIL with the claim dropped.
    func testLiveWhileTheWordIsRenamedEveryWindowAndTheAssistantKnow() async throws {
        let course: Course = try buildCourse()
        let other: Course = try anotherWindowsCopy()
        let reached: XCTestExpectation = XCTestExpectation(description: "the swap reached its first page")
        let gate: RenameHold = RenameHold(reached: reached)
        UndoKillPoints.beforeTheRename = { @Sendable (index: Int, place: URL) in
            gate.arrive()
        }
        let first: Task<Bool, Never> = Task { @MainActor in
            do {
                try await self.renameTheWord("Unit", to: "Module", in: course)
                return true
            } catch {
                return false
            }
        }
        await fulfillment(of: [reached])

        XCTAssertFalse(FileManager.default.fileExists(atPath: recordURL.path), "a live rename wrote a record")
        XCTAssertTrue(
            CourseActivity.courseIsRenamingItsUnitWord(folderPath: root.path, courseCode: "ICS3U"),
            "no claim while the word is renamed"
        )
        let refusal: String = RefusedForAnotherChange.said(RefusedForAnotherChange.unitWord(course: "ICS3U", listIsBusy: false))
        XCTAssertEqual(
            UnitWordRenameSheet.busyProblem(courseCode: "ICS3U", displayCode: "ICS3U", workingFolderPath: root.path),
            refusal, "the other window's Rename does not know"
        )
        XCTAssertEqual(
            UnitWordRenamer.addClassWaits(in: other),
            RefusedForAnotherChange.said(RefusedForAnotherChange.addClass(noun: .class, count: 1, course: "ICS3U", listIsBusy: false)),
            "the other window's Add Class does not wait"
        )
        XCTAssertTrue(OneSectionRestore.renameHoldsTheSections(of: other), "the other window's Restore Section N is offered")
        XCTAssertTrue(FileManager.default.fileExists(atPath: buildLeaseURL.path), "another program sees no lease")

        gate.open()
        let renamed: Bool = await first.value

        XCTAssertTrue(renamed, "the held rename did not finish")
        XCTAssertFalse(CourseActivity.courseIsRenamingItsUnitWord(folderPath: root.path, courseCode: "ICS3U"), "the claim outlived the rename")
        XCTAssertNil(UnitWordRenamer.addClassWaits(in: other))
        XCTAssertFalse(OneSectionRestore.renameHoldsTheSections(of: other))
        XCTAssertFalse(FileManager.default.fileExists(atPath: buildLeaseURL.path), "the lease outlived the rename")
    }

    /// 4e. A second Rename Unit Word of the course while the first's claim
    /// is held is refused, changes nothing, and leaves the first's claim
    /// held. MUST FAIL with a second claim allowed.
    func testASecondRenameWhileTheFirstIsHeldIsRefused() async throws {
        let course: Course = try buildCourse()
        guard let held = CourseActivity.beginUnitWordRename(folderPath: root.path, courseCode: "ICS3U") else {
            XCTFail("the first claim was refused")
            return
        }
        let configBefore: Data = try Data(contentsOf: configURL)
        var sentence: String? = nil
        do {
            try await renameTheWord("Unit", to: "Module", in: course)
        } catch {
            sentence = error.localizedDescription
        }
        let stillHeld: Bool = CourseActivity.courseIsRenamingItsUnitWord(folderPath: root.path, courseCode: "ICS3U")
        CourseActivity.endUnitWordRename(held)

        XCTAssertEqual(sentence, RefusedForAnotherChange.said(RefusedForAnotherChange.unitWord(course: "ICS3U", listIsBusy: false)))
        XCTAssertTrue(stillHeld, "the refused rename let go of the first's claim")
        XCTAssertEqual(try Data(contentsOf: configURL), configBefore)
        XCTAssertTrue(exists("section1/All Classes/Unit 1, Day 1.md"))
    }

    /// 4f. Live, a rename killed just after its begin line (nothing swapped)
    /// is whole before after recovery, with no record, and its claim is let
    /// go (#899 u7-19b; the u7-19 review's LOW 2).
    func testLiveARenameKilledAfterItsBeginIsWholeBeforeAndLetsGo() async throws {
        let reference: Course = try buildCourse()
        try await renameTheWord("Unit", to: "Module", in: reference)
        var whole: [String: Data] = files(at: courseURL)
        let wholeSettings: NSDictionary? = try settingsValues(in: &whole)
        try freshStart()

        let reachedIt: Bool = try await killTheRename(at: .afterBegin, whole: whole, wholeSettings: wholeSettings)

        XCTAssertTrue(reachedIt, "the kill after begin was never reached")
        XCTAssertTrue(exists("section1/All Classes/Unit 1, Day 1.md"), "a rename killed after its begin line is not whole before")
        XCTAssertFalse(exists("section1/All Classes/Module 1, Day 1.md"), "a rename killed after its begin line moved a page")
        XCTAssertFalse(CourseActivity.courseIsRenamingItsUnitWord(folderPath: root.path, courseCode: "ICS3U"), "a killed rename kept its claim")
    }

    // MARK: - 5: Undo and Redo

    /// 5. Undo leaves the course exactly as before (names, titles, links,
    /// `unit_word`); Redo makes it again byte for byte.
    func testUndoPutsTheCourseBackAndRedoMakesItAgain() async throws {
        let course: Course = try buildCourse()
        var before: [String: Data] = files(at: courseURL)
        try await renameTheWord("Unit", to: "Module", in: course)
        var renamed: [String: Data] = files(at: courseURL)
        XCTAssertNotEqual(renamed.keys.sorted(), before.keys.sorted())

        undo()
        var undone: [String: Data] = files(at: courseURL)
        let undoneSettings: NSDictionary? = try settingsValues(in: &undone)
        let beforeSettings: NSDictionary? = try settingsValues(in: &before)
        XCTAssertEqual(undone, before, "Undo did not leave the course's pages as they were")
        XCTAssertEqual(undoneSettings, beforeSettings, "Undo did not leave the settings as they were")

        redo()
        var redone: [String: Data] = files(at: courseURL)
        let redoneSettings: NSDictionary? = try settingsValues(in: &redone)
        let renamedSettings: NSDictionary? = try settingsValues(in: &renamed)
        XCTAssertEqual(redone, renamed, "Redo did not rename the course again byte for byte")
        XCTAssertEqual(redoneSettings, renamedSettings, "Redo did not set the word again")
    }

    // MARK: - 6: the trail line

    /// 6. The `unitWordRenamed` line, in today's words for a whole rename,
    /// is written after the step; a refused rename writes none.
    func testTheTrailLineIsWrittenAfterTheStep() async throws {
        let course: Course = try buildCourse()
        let outcome: UnitWordRenameOutcome = try await renameTheWord("Unit", to: "Module", in: course)
        let line: String = "renamed the word for a unit in ICS3U from Unit to Module (3 class pages renamed, "
            + "5 links updated, backup " + outcome.backupURL.lastPathComponent + ")"
        XCTAssertTrue(trailText().contains(line), trailText())
    }

    // MARK: - 7: an accented word keeps its bytes

    /// 7. A unit word with an accent, typed in either spelling (é as one
    /// character or as e and a combining accent): each renamed page lands
    /// under the name as given, Undo puts the old names back, and Redo makes
    /// the given names again, read by `readdir`.
    func testAnAccentedWordLandsAndComesBackAsBytes() async throws {
        for spelling in ["\u{E9}", "e\u{301}"] {
            try freshStart()
            let course: Course = try buildCourse()
            let word: String = "Unit" + spelling
            try await renameTheWord("Unit", to: word, in: course)
            let folder: String = courseURL.path + "/section1/All Classes"
            let wanted: [[UInt8]] = [
                Array("\(word) 1, Day 1.md".utf8), Array("\(word) 1, Day 2.md".utf8),
                Array("Field Trip.md".utf8), Array("index.md".utf8),
            ]
            var sortedWanted: [[UInt8]] = wanted
            sortedWanted.sort { first, second in
                return first.lexicographicallyPrecedes(second)
            }

            for pass in ["renamed", "redone"] {
                var found: [[UInt8]] = names(inFolderAt: folder)
                found.sort { first, second in
                    return first.lexicographicallyPrecedes(second)
                }
                XCTAssertEqual(found, sortedWanted, "\(pass): wanted \(hexList(sortedWanted)); the folder holds \(hexList(found))")
                if pass == "renamed" {
                    undo()
                    var back: [[UInt8]] = names(inFolderAt: folder)
                    back.sort { first, second in
                        return first.lexicographicallyPrecedes(second)
                    }
                    XCTAssertEqual(back, [
                        Array("Field Trip.md".utf8), Array("Unit 1, Day 1.md".utf8),
                        Array("Unit 1, Day 2.md".utf8), Array("index.md".utf8),
                    ], "Undo: the folder holds \(hexList(back))")
                    redo()
                }
            }
            let wordOnDisk: String = try XCTUnwrap(try unitWordOnDisk())
            XCTAssertEqual(Array(wordOnDisk.utf8), Array(word.utf8), "the settings hold the word as given")
        }
    }

    // MARK: - 8: killed part way, made whole by recovery (review LOW 2)

    /// 8. The rename killed before each of its swaps, and before the step is
    /// marked applied, then recovered with the process gone: the course is
    /// whole every time, either exactly as before (pages and settings) or
    /// exactly as a rename that ran to the end leaves it, and no staged file
    /// is left. A killed step whose swaps all went in is completed. Guards
    /// the door's order for a file move that carries an edit (U4d-3).
    func testARenameKilledBeforeEachOfItsSwapsIsWholeAfterRecovery() async throws {
        let reference: Course = try buildCourse()
        try await renameTheWord("Unit", to: "Module", in: reference)
        var whole: [String: Data] = files(at: courseURL)
        let wholeSettings: NSDictionary? = try settingsValues(in: &whole)

        var index: Int = 0
        try freshStart()
        while try await killTheRename(at: .beforeSwap(index), whole: whole, wholeSettings: wholeSettings) {
            try freshStart()
            index += 1
        }
        XCTAssertGreaterThanOrEqual(index, 4, "three page moves, their pages, the links and the word: at least four swaps")
        try freshStart()
        let reachedApplied: Bool = try await killTheRename(at: .beforeApplied, whole: whole, wholeSettings: wholeSettings)
        XCTAssertTrue(reachedApplied, "the kill before applied was never reached")
    }

    /// Kills the rename at `point` and recovers; returns whether the point
    /// was reached (and so tested).
    func killTheRename(at point: UndoKillPoint, whole: [String: Data], wholeSettings: NSDictionary?) async throws -> Bool {
        let course: Course = try buildCourse()
        var before: [String: Data] = files(at: courseURL)
        let settingsBytesBefore: Data = try Data(contentsOf: configURL)
        let beforeSettings: NSDictionary? = try settingsValues(in: &before)
        let reachedIt: UndoSeam<Bool> = UndoSeam(false)
        UndoKillPoints.hook = { reached in
            if reached == point {
                reachedIt.value = true
                return true
            }
            return false
        }
        do {
            try await renameTheWord("Unit", to: "Module", in: course)
        } catch {
        }
        UndoKillPoints.hook = nil
        if !reachedIt.value {
            return false
        }
        // Live, no rename record is written (#899 u7-19): the list's
        // recovery below is all that settles the killed rename.
        XCTAssertFalse(FileManager.default.fileExists(atPath: recordURL.path), "a live rename wrote a rename record, at \(point)")

        let workingFolder: URL = root
        let deadProcess: UndoJournal = UndoJournal(folderURL: listFolder, processIsAlive: { _ in false })
        await UndoRecovery.recoverAndRederive(deadProcess, resolveRoot: { _ in workingFolder })

        var now: [String: Data] = files(at: courseURL)
        // The record is the rename's own, kept by a killed run and judged
        // by `interruptedRenameTarget` (test 4b); it is no part of the step.
        let recordPath: String = recordURL.path.replacingOccurrences(of: courseURL.path + "/", with: "")
        now.removeValue(forKey: recordPath)
        // The settings are put back by member; the apply's kept original of
        // the settings file is the only copy of the teacher's spacing and
        // stays beside it. It must be the file exactly as it was.
        if let kept = now.removeValue(forKey: ".course_config.json.plantoir-undo-1-apply-orig") {
            XCTAssertEqual(kept, settingsBytesBefore, "the kept settings are not the file as it was, at \(point)")
            try FileManager.default.removeItem(at: courseURL.appendingPathComponent(".course_config.json.plantoir-undo-1-apply-orig"))
        }
        let nowSettings: NSDictionary? = try settingsValues(in: &now)
        if now == before {
            XCTAssertEqual(nowSettings, beforeSettings, "pages whole before, settings not, at \(point)")
            XCTAssertNotEqual(point, .beforeApplied, "a step whose swaps all went in was not completed")
        } else {
            XCTAssertEqual(now, whole, "neither before nor after at \(point)")
            XCTAssertEqual(nowSettings, wholeSettings, "pages whole after, settings not, at \(point)")
        }
        XCTAssertFalse(UndoContractReplay.staysBeside(root), "a staged file was left at \(point)")
        return true
    }
}
