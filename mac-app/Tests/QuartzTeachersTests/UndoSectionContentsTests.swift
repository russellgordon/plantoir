import XCTest
@testable import QuartzTeachers

/// u7-6b-1 of #899 (the door can swap one section): a `replaceContents` at
/// a section's folder, `courses/<CODE>/section<N>`, names the section's
/// files outside the folder too (`outside`), and the door moves it through
/// the section swap (`CourseRestorer.swapASectionForUndo`) with a record
/// whose route is `undo`: the section's per-section keys are NOT written
/// after its commit (by the swap or by a settle of its `done` record), so
/// the step's own `editLine`s alone move the shared pages' lines.
/// `contracts/file-formats.json` -> `undoJournal.opKinds.replaceContents`
/// and `restoreRecord.route`.
///
/// Steps are made by hand here: Restore Section N makes none yet (u7-6b-2).
@MainActor
final class UndoSectionContentsTests: XCTestCase {

    // MARK: - Stored properties

    var listFolder: URL = FileManager.default.temporaryDirectory

    var root: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore = ActivityTrail.store

    static let sectionPath: String = "courses/TST1O/section2"

    static let outlinePath: String = "courses/TST1O/Outline.md"

    static let backupRelative: String = "courses/_backups/TST1O/TST1O_backup_2026-11-01_090000_assistant-section2.zip"

    static let archiveRelative: String = "courses/_backups/TST1O/TST1O_archive_2026-12-13_090000.zip"

    static let lineBefore: String = "publishForSection2: false"

    static let lineAfter: String = "publishForSection2: true"

    /// The course before the restore of Section 2.
    static let contentsBefore: [String: String] = [
        "course_config.json": "{\"course_code\": \"TST1O\"}\n",
        "section1/Day 1.md": "# Day 1\n\nSection 1, never touched.\n",
        "section2/Day 1.md": "# Day 1\n\nAs it was.\n",
        "section2/Day 2.md": "# Day 2\n\nOnly before.\n",
        ".internal/timetable/section2.json": "{\"said\": \"before\"}\n",
        ".publish_state/section2.published-pages/Day 1.md": "published before\n",
        ".publish_state/section2.json": "{\"left\": \"as it is\"}\n",
        "Outline.md": UndoSectionContentsTests.outline(UndoSectionContentsTests.lineBefore),
    ]

    /// The backup's course: Section 2 and its timetable differ, it has no
    /// published-pages folder, its outline says what the backup said.
    static let backupContents: [String: String] = [
        "course_config.json": "{\"course_code\": \"TST1O\"}\n",
        "section1/Day 1.md": "# Day 1\n\nSection 1 in the backup.\n",
        "section2/Day 1.md": "# Day 1\n\nFrom the backup.\n",
        "section2/Day 3.md": "# Day 3\n\nOnly in the backup.\n",
        ".internal/timetable/section2.json": "{\"said\": \"backup\"}\n",
        ".publish_state/section2.json": "{\"left\": \"the backup's\"}\n",
        "Outline.md": UndoSectionContentsTests.outline(UndoSectionContentsTests.lineAfter),
    ]

    /// Left out of every archive below the top, held by the leftOut zip.
    static let leftOutPage: String = "section2/node_modules/pkg/index.js"

    static let goneProcess: UndoProcess = UndoProcess(host: "", pid: 2_000_000_005, name: "gone", started: "1.000000")

    // MARK: - Computed properties

    var coursesFolder: URL {
        return root.appendingPathComponent("courses", isDirectory: true)
    }

    var courseURL: URL {
        return coursesFolder.appendingPathComponent("TST1O", isDirectory: true)
    }

    /// The course as the step left it: Section 2 and its outside files the
    /// backup's, everything else as it was, the outline's line the backup's.
    var contentsAfter: [String: String] {
        var result: [String: String] = UndoSectionContentsTests.contentsBefore
        result["section2/Day 1.md"] = UndoSectionContentsTests.backupContents["section2/Day 1.md"]
        result["section2/Day 2.md"] = nil
        result["section2/Day 3.md"] = UndoSectionContentsTests.backupContents["section2/Day 3.md"]
        result[".internal/timetable/section2.json"] = UndoSectionContentsTests.backupContents[".internal/timetable/section2.json"]
        result[".publish_state/section2.published-pages/Day 1.md"] = nil
        result["Outline.md"] = UndoSectionContentsTests.outline(UndoSectionContentsTests.lineAfter)
        return result
    }

    static func outline(_ line: String) -> String {
        return "---\ntitle: Outline\n" + line + "\n---\nShared by every section.\n"
    }

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        let unique: String = UUID().uuidString
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-section-contents-list-\(unique)", isDirectory: true)
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-section-contents-\(unique)", isDirectory: true)
        try FileManager.default.createDirectory(at: coursesFolder, withIntermediateDirectories: true)
        UndoJournalLocation.folderOverride = listFolder
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent(".trail"))
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        ActivityTrail.store = previousTrail
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: root)
    }

    func setUpAgain() async throws {
        try await tearDown()
        try await setUp()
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
            throw NSError(domain: "UndoSectionContentsTests", code: 1)
        }
        return identity
    }

    /// The course folder's files and their text, `.DS_Store` aside.
    func contentsOfTheCourse() -> [String: String] {
        var found: [String: String] = [:]
        guard let walker = FileManager.default.enumerator(at: courseURL, includingPropertiesForKeys: [.isRegularFileKey]) else {
            return found
        }
        let prefix: String = courseURL.standardizedFileURL.resolvingSymlinksInPath().path + "/"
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

    func before(withLeftOut: Bool) -> [String: String] {
        var result: [String: String] = UndoSectionContentsTests.contentsBefore
        if withLeftOut {
            result[UndoSectionContentsTests.leftOutPage] = "left out\n"
        }
        return result
    }

    static func contract(_ name: String) throws -> [String: Any] {
        let url: URL = UndoHeldByZipTests.contractsFolder.appendingPathComponent(name)
        let top: Any = try JSONSerialization.jsonObject(with: try Data(contentsOf: url))
        return try XCTUnwrap(top as? [String: Any])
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

    /// The section's op and the outline's line, made by hand: the course
    /// holds `contentsBefore`, its safety archive is zipped (what archives
    /// leave out held in a leftOut zip), the backup holds `backupContents`;
    /// the step is begun, the section replaced by the op's own forward move,
    /// the outline's line written, and the step applied.
    @discardableResult
    func makeTheStep(withLeftOut: Bool = false) throws -> (seq: Int, op: UndoOp, line: UndoOp) {
        try write(UndoSectionContentsTests.contentsBefore, into: courseURL)
        let archiveSource: URL = root.appendingPathComponent("archive-source/TST1O", isDirectory: true)
        try write(UndoSectionContentsTests.contentsBefore, into: archiveSource)
        try zip(archiveSource, to: root.appendingPathComponent(UndoSectionContentsTests.archiveRelative))
        var leftOut: UndoHeldLeftOut? = nil
        if withLeftOut {
            try write([UndoSectionContentsTests.leftOutPage: "left out\n"], into: courseURL)
            let held: CourseArchiver.LeftOutOfTheArchive = UndoReplaceContents.leftOutToHold(inCourseAt: courseURL)
            XCTAssertEqual(held.held, ["section2/node_modules"])
            let heldZip: URL = try XCTUnwrap(try CourseArchiver.holdLeftOut(held.held, ofFolderAt: courseURL, workingFolderURL: root))
            leftOut = UndoHeldLeftOut(zip: UndoHeldByZip.heldPlace + "/" + heldZip.lastPathComponent, identity: try identity(of: heldZip))
        }
        let outside: [String] = UndoReplaceContents.outsidePaths(courseCode: "TST1O", section: 2)
        let listingBefore: UndoTreeListing = try XCTUnwrap(
            UndoReplaceContents.sectionListing(courseURL: courseURL, section: 2, outside: outside)
        )
        let backupSource: URL = root.appendingPathComponent("backup-source/TST1O", isDirectory: true)
        try write(UndoSectionContentsTests.backupContents, into: backupSource)
        try zip(backupSource, to: root.appendingPathComponent(UndoSectionContentsTests.backupRelative))
        let listingAfter: UndoTreeListing = try XCTUnwrap(
            UndoReplaceContents.sectionListing(courseURL: backupSource, section: 2, outside: outside)
        )
        XCTAssertNotEqual(listingBefore.sha, listingAfter.sha)
        let beforeSide: UndoContentsSide = UndoContentsSide(
            zip: UndoSectionContentsTests.archiveRelative,
            identity: try identity(of: root.appendingPathComponent(UndoSectionContentsTests.archiveRelative)),
            inZip: "TST1O", listingSha: listingBefore.sha
        )
        let afterSide: UndoContentsSide = UndoContentsSide(
            zip: UndoSectionContentsTests.backupRelative,
            identity: try identity(of: root.appendingPathComponent(UndoSectionContentsTests.backupRelative)),
            inZip: "TST1O", listingSha: listingAfter.sha
        )
        let op: UndoOp = UndoOp.replaceContents(
            path: UndoSectionContentsTests.sectionPath, before: beforeSide, after: afterSide,
            leftOut: leftOut, addOns: nil, outside: outside
        )
        let line: UndoOp = UndoOp.editLine(
            path: UndoSectionContentsTests.outlinePath, key: "publishForSection2",
            before: UndoSectionContentsTests.lineBefore, after: UndoSectionContentsTests.lineAfter,
            afterKey: nil, createdTheBlock: false
        )
        let draft: UndoOpsDraft = UndoContractKinds.draft(
            ops: [op, line], blobs: [listingBefore.data, listingAfter.data], root: root, action: "restoreSection"
        )
        let seq: Int = try JournaledWrite.beginOps(draft, in: journal())
        let stepID: String = "\(try journal().computerID())-\(seq)"
        try UndoReplaceContents.perform(op, direction: .forward, root: root, journalStep: stepID)
        try write(["Outline.md": UndoSectionContentsTests.outline(UndoSectionContentsTests.lineAfter)], into: courseURL)
        JournaledWrite.finish(seq: seq, with: .applied, phase: nil, reason: nil, in: journal())
        XCTAssertEqual(contentsOfTheCourse(), contentsAfter, "the step's own forward move put the backup's section in")
        return (seq: seq, op: op, line: line)
    }

    /// An Undo of `seq` killed at move `killAt` of the section swap (1-based),
    /// or at its commit when `killAt` is nil, left on disk as a kill leaves
    /// it: the step `undoing` by a process that is gone, the courses folder
    /// as it was at that point, and the swap's record owned by a gone process.
    func leaveAKilledUndo(seq: Int, op: UndoOp, killAt: Int?) throws -> Bool {
        let dying: UndoJournal = UndoJournal(
            folderURL: listFolder, process: UndoSectionContentsTests.goneProcess, processIsAlive: { _ in false }
        )
        try dying.withLock { writer in
            try writer.append(UndoEventLine(seq: seq, event: .undoing, process: UndoSectionContentsTests.goneProcess))
            try writer.sync()
        }
        let snapshot: URL = root.appendingPathComponent("killed-courses", isDirectory: true)
        let courses: URL = coursesFolder
        let moves: LockedValue<Int> = LockedValue(0)
        let hooks: CourseRestorer.SectionSwapHooks = CourseRestorer.SectionSwapHooks(
            move: { (source: URL, destination: URL) throws in
                moves.change { (count: inout Int) -> Void in
                    count += 1
                }
                if let killAt, moves.value == killAt {
                    try FileManager.default.copyItem(at: courses, to: snapshot)
                    throw OneSectionFixture.Stop.here
                }
                try FileManager.default.moveItem(at: source, to: destination)
            },
            reached: { (point: CourseRestorer.SwapPoint) throws in
                if killAt == nil && point == .committed {
                    try FileManager.default.copyItem(at: courses, to: snapshot)
                }
            }
        )
        let stepID: String = "\(try journal().computerID())-\(seq)"
        try? UndoReplaceContents.perform(op, direction: .backward, root: root, journalStep: stepID, sectionHooks: hooks)
        if !FileManager.default.fileExists(atPath: snapshot.path) {
            return false
        }
        // The zips under `_backups` are never written by the swap; the live
        // ones are kept, since a copy has new file numbers and would no
        // longer be the zips the step names.
        let snapshotBackups: URL = snapshot.appendingPathComponent("_backups", isDirectory: true)
        try FileManager.default.removeItem(at: snapshotBackups)
        try FileManager.default.moveItem(at: courses.appendingPathComponent("_backups", isDirectory: true), to: snapshotBackups)
        try FileManager.default.removeItem(at: courses)
        try FileManager.default.moveItem(at: snapshot, to: courses)
        let recordURL: URL = try XCTUnwrap(SectionRestoreSettleTests.onlyRecordURL(in: coursesFolder), "the swap's record")
        var record: RestoreSwap.Record = try XCTUnwrap(RestoreSwap.readRecord(at: recordURL))
        XCTAssertEqual(record.route, RestoreSwap.sectionRouteUndo)
        XCTAssertEqual(record.journalStep, stepID, "the record names the step")
        record.owner = try StagedRestore.goneOwner()
        try RestoreSwap.writeRecord(record, to: recordURL, flushes: false)
        return true
    }

    // MARK: - Tests: the op

    /// 1. A section's `replaceContents` names its outside files, reads and
    /// writes back byte for byte; a section path with no `outside`, an
    /// `outside` on a course's own folder, or an outside path inside the
    /// section or outside the course is unreadable.
    func testTheSectionOpReadsAndWritesBackByteForByte() throws {
        let side: UndoContentsSide = UndoContentsSide(
            zip: "courses/_backups/TST1O/a.zip",
            identity: UndoFileIdentity(size: 10, fileNumber: 7, modified: 1_765_616_400_123_456_789),
            inZip: "TST1O", listingSha: String(repeating: "a", count: 64)
        )
        var otherSide: UndoContentsSide = side
        otherSide.listingSha = String(repeating: "b", count: 64)
        let outside: [String] = UndoReplaceContents.outsidePaths(courseCode: "TST1O", section: 2)
        XCTAssertEqual(outside, [
            "courses/TST1O/.internal/timetable/section2.json",
            "courses/TST1O/.publish_state/section2.published-pages",
            "courses/TST1O/.publish_state/section2.links-checklist-answered.json",
            "courses/TST1O/.publish_state/section2.later-classes-kept.json",
            "courses/TST1O/.publish_state/section2.front-page-not-today.json",
            // The front page left behind for the next preview or deploy (ruling 227.5), kept for each section.
            "courses/TST1O/.publish_state/section2.front-page-left-behind.json",
        ], "the files the restore brings back from the backup, in the restore's order")
        func readBack(path: String, outside: [String]?) throws -> UndoOp {
            let op: UndoOp = UndoOp.replaceContents(path: path, before: side, after: otherSide, leftOut: nil, addOns: nil, outside: outside)
            // Keys sorted, as UndoEventLine.encoded() writes them: unsorted,
            // two encodings of one op can differ in the order of their keys.
            let encoder: JSONEncoder = JSONEncoder()
            encoder.outputFormatting = [.sortedKeys, .withoutEscapingSlashes]
            let data: Data = try encoder.encode(op)
            let read: UndoOp = try JSONDecoder().decode(UndoOp.self, from: data)
            if read.isReadable {
                XCTAssertEqual(try encoder.encode(read), data, "byte for byte: \(path)")
            }
            return read
        }
        XCTAssertTrue(try readBack(path: UndoSectionContentsTests.sectionPath, outside: outside).isReadable)
        XCTAssertEqual(try readBack(path: UndoSectionContentsTests.sectionPath, outside: outside).outside, outside)
        XCTAssertTrue(try readBack(path: "courses/TST1O", outside: nil).isReadable, "a course's own folder, as u7-5a")
        XCTAssertFalse(try readBack(path: UndoSectionContentsTests.sectionPath, outside: nil).isReadable, "a section names its outside files")
        XCTAssertFalse(try readBack(path: "courses/TST1O", outside: outside).isReadable, "a course's own folder names none")
        XCTAssertFalse(try readBack(path: "courses/TST1O/shared", outside: outside).isReadable, "only a section's folder")
        XCTAssertFalse(try readBack(path: "courses/TST1O/section2/Unit 1", outside: outside).isReadable)
        XCTAssertFalse(try readBack(path: UndoSectionContentsTests.sectionPath, outside: ["courses/TST1O/section2/a.md"]).isReadable,
                       "an outside path inside the section")
        XCTAssertFalse(try readBack(path: UndoSectionContentsTests.sectionPath, outside: ["courses/OTHER/.internal/timetable/section2.json"]).isReadable,
                       "an outside path in another course")
        // `outside` on any other kind makes the op unreadable.
        let page: String = "{\"kind\":\"writeFile\",\"path\":\"courses/TST1O/a.md\",\"outside\":[\"courses/TST1O/b.md\"]}"
        XCTAssertFalse(try JSONDecoder().decode(UndoOp.self, from: Data(page.utf8)).isReadable)
    }

    /// 2. The step's places stand alone: a line on a shared page beside the
    /// section's op; never a line inside the section or on an outside file.
    func testTheSectionAndItsOutsideFilesStandAloneInTheStep() throws {
        let side: UndoContentsSide = UndoContentsSide(
            zip: "courses/_backups/TST1O/a.zip",
            identity: UndoFileIdentity(size: 10, fileNumber: 7, modified: 1),
            inZip: "TST1O", listingSha: String(repeating: "a", count: 64)
        )
        var otherSide: UndoContentsSide = side
        otherSide.listingSha = String(repeating: "b", count: 64)
        let op: UndoOp = UndoOp.replaceContents(
            path: UndoSectionContentsTests.sectionPath, before: side, after: otherSide, leftOut: nil, addOns: nil,
            outside: UndoReplaceContents.outsidePaths(courseCode: "TST1O", section: 2)
        )
        func line(_ path: String) -> UndoOp {
            return UndoOp.editLine(path: path, key: "publishForSection2", before: "a: 1", after: "a: 2", afterKey: nil, createdTheBlock: false)
        }
        XCTAssertTrue(UndoStep.wholeOpsStandAlone([op, line(UndoSectionContentsTests.outlinePath)]))
        XCTAssertTrue(UndoStep.wholeOpsStandAlone([op, line("courses/TST1O/section1/Day 1.md")]))
        XCTAssertFalse(UndoStep.wholeOpsStandAlone([op, line("courses/TST1O/section2/Day 1.md")]))
        XCTAssertFalse(UndoStep.wholeOpsStandAlone([op, line("courses/TST1O/.internal/timetable/section2.json")]))
    }

    // MARK: - Tests: the door

    /// 3. Undo puts Section 2's folder contents, its outside files, the
    /// folders archives leave out and the outline's line back exactly; the
    /// rest of the course is never touched; nothing is left staged.
    func testUndoPutsTheSectionAndTheLineBackExactly() throws {
        try makeTheStep(withLeftOut: true)
        XCTAssertEqual(word(journal().undoNewest(resolveRoot: resolve())), "undone")
        XCTAssertEqual(contentsOfTheCourse(), before(withLeftOut: true))
        XCTAssertFalse(RestoreSettle.unsettledRecordExists(forCourse: "TST1O", coursesDirectoryURL: coursesFolder))
        XCTAssertFalse(RestoreSwap.itemExists(at: RestoreSwap.restoringFolder(coursesFolder)), "nothing left staged")
    }

    /// 4. Redo puts the backup's section, outside files and line back.
    func testRedoPutsTheRestoredSectionAndLineBack() throws {
        try makeTheStep(withLeftOut: true)
        XCTAssertEqual(word(journal().undoNewest(resolveRoot: resolve())), "undone")
        XCTAssertEqual(word(journal().redoNewest(resolveRoot: resolve())), "redone")
        XCTAssertEqual(contentsOfTheCourse(), contentsAfter)
        XCTAssertEqual(word(journal().undoNewest(resolveRoot: resolve())), "undone", "and again")
        XCTAssertEqual(contentsOfTheCourse(), before(withLeftOut: true))
    }

    /// 5. The door's route writes no keys: the section's op moved alone
    /// leaves every shared page as it is, and the record says `undo`.
    func testTheDoorsRouteWritesNoKeys() throws {
        let made: (seq: Int, op: UndoOp, line: UndoOp) = try makeTheStep()
        let stepID: String = "\(try journal().computerID())-\(made.seq)"
        try UndoReplaceContents.perform(made.op, direction: .backward, root: root, journalStep: stepID)
        var expected: [String: String] = UndoSectionContentsTests.contentsBefore
        expected["Outline.md"] = UndoSectionContentsTests.outline(UndoSectionContentsTests.lineAfter)
        XCTAssertEqual(contentsOfTheCourse(), expected, "only the section and its outside files moved")
    }

    /// 6. A section edited since greys Undo; the list is kept.
    func testAPageEditedInTheSectionSinceGreysUndo() throws {
        try makeTheStep()
        try write(["section2/Day 1.md": "Edited since.\n"], into: courseURL)
        XCTAssertEqual(word(journal().undoNewest(resolveRoot: resolve())), "greyed")
        try write(["section2/Day 1.md": UndoSectionContentsTests.backupContents["section2/Day 1.md"] ?? ""], into: courseURL)
        try write([".internal/timetable/section2.json": "{}\n"], into: courseURL)
        XCTAssertEqual(word(journal().undoNewest(resolveRoot: resolve())), "greyed", "an outside file changed since")
    }

    // MARK: - Tests: a kill

    /// 7. An Undo killed before each move of the section swap, and at its
    /// commit: recovery settles the swap (never writing the keys), then the
    /// step is whole as the step left it or whole as it was, never a mix;
    /// the other direction is then offered and works.
    func testAnUndoKilledAtEachMoveIsAllOrNone() async throws {
        var killAt: Int? = 1
        while true {
            try await setUpAgain()
            let made: (seq: Int, op: UndoOp, line: UndoOp) = try makeTheStep()
            let reached: Bool = try leaveAKilledUndo(seq: made.seq, op: made.op, killAt: killAt)
            if !reached {
                XCTAssertNotNil(killAt, "the commit is always reached")
                killAt = nil
                continue
            }
            var label: String = "kill at the commit"
            if let killAt {
                label = "kill at move \(killAt)"
            }
            try journal().withLock { writer in
                _ = UndoRecovery.run(writer, resolveRoot: { _ in self.root })
            }
            XCTAssertFalse(RestoreSettle.unsettledRecordExists(forCourse: "TST1O", coursesDirectoryURL: coursesFolder), label)
            let now: [String: String] = contentsOfTheCourse()
            if now == UndoSectionContentsTests.contentsBefore {
                XCTAssertEqual(word(journal().redoNewest(resolveRoot: resolve())), "redone", "judged undone: \(label)")
                XCTAssertEqual(contentsOfTheCourse(), contentsAfter, label)
            } else {
                XCTAssertEqual(now, contentsAfter, "whole as the step left it: \(label)")
                XCTAssertEqual(word(journal().undoNewest(resolveRoot: resolve())), "undone", "judged not undone: \(label)")
                XCTAssertEqual(contentsOfTheCourse(), UndoSectionContentsTests.contentsBefore, label)
            }
            if killAt == nil {
                break
            }
            killAt = (killAt ?? 0) + 1
        }
    }

    /// 8. A settle of the door's `done` record writes no keys: the course's
    /// outline is left exactly as the settle found it.
    func testASettleOfTheDoorsDoneRecordWritesNoKeys() throws {
        let made: (seq: Int, op: UndoOp, line: UndoOp) = try makeTheStep()
        XCTAssertTrue(try leaveAKilledUndo(seq: made.seq, op: made.op, killAt: nil))
        let outlineNow: String = contentsOfTheCourse()["Outline.md"] ?? ""
        _ = RestoreSettle.settle(
            coursesDirectoryURL: coursesFolder, onlyCourse: "TST1O",
            context: UndoReplaceContents.settleContext(coursesDirectoryURL: coursesFolder)
        )
        XCTAssertFalse(RestoreSettle.unsettledRecordExists(forCourse: "TST1O", coursesDirectoryURL: coursesFolder))
        XCTAssertEqual(contentsOfTheCourse()["Outline.md"], outlineNow, "no key written by the settle")
        XCTAssertEqual(contentsOfTheCourse()["section2/Day 2.md"], UndoSectionContentsTests.contentsBefore["section2/Day 2.md"])
    }

    // MARK: - Tests: the contract

    /// 9. The contract names the section's place, `outside` and the `undo`
    /// route, and its shape cases read as this version reads them.
    func testTheContractNamesTheSectionShape() throws {
        let formats: [String: Any] = try UndoSectionContentsTests.contract("file-formats.json")
        let journalFormat: [String: Any] = try XCTUnwrap(formats["undoJournal"] as? [String: Any])
        let kinds: [String: Any] = try XCTUnwrap(journalFormat["opKinds"] as? [String: Any])
        let text: String = try XCTUnwrap(kinds["replaceContents"] as? String)
        XCTAssertTrue(text.contains("u7-6b-1"))
        XCTAssertTrue(text.contains("`courses/<CODE>/section<N>`"))
        XCTAssertTrue(text.contains("outside"))
        let rules: [String: Any] = try UndoSectionContentsTests.contract("shared-rules.json")
        let undo: [String: Any] = try XCTUnwrap(rules["undo"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(undo["replaceContentsSectionShapeCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 5)
        for shapeCase in cases {
            let name: String = shapeCase["name"] as? String ?? "?"
            let op: Any = try XCTUnwrap(shapeCase["op"], name)
            let readable: Bool = try XCTUnwrap(shapeCase["readable"] as? Bool, name)
            let data: Data = try JSONSerialization.data(withJSONObject: op)
            let read: UndoOp = try JSONDecoder().decode(UndoOp.self, from: data)
            XCTAssertEqual(read.isReadable, readable, name)
        }
    }
}
