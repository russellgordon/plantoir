import XCTest
@testable import QuartzTeachers

/// #899 u7-6a: a one-section restore writes #909's record (`kind` "section")
/// before its first move, and a restore stopped by a kill at any point is
/// settled by `RestoreSettle` at the next reading: the section and its files
/// outside the folder whole as they were (before the commit) or whole as
/// restored (after it), never a mix, never a file lost.
///
/// A kill is a copy of the working folder taken at that point (the move
/// hook, or the commit point), settled as the next reading would settle it
/// with the restore's own process gone.
@MainActor
final class SectionRestoreSettleTests: XCTestCase {

    // MARK: - Stored properties

    /// Four files in Section 2 and two outside files the restore brings back:
    /// four out, two out, four in, two in.
    let movesInTheSwap: Int = 12

    let outsidePaths: [String] = [
        ".internal/timetable/section2.json",
        ".publish_state/section2.links-checklist-answered.json",
    ]

    // MARK: - Functions: the record

    /// The record is on the disk, flushed and whole, when the first move is
    /// made: kind "section", the section's number, every planned move.
    func testTheRecordIsWrittenBeforeTheFirstMove() async throws {
        let prepared: (fixture: OneSectionFixture, item: BackupItem) = try await preparedFixture()
        let fixture: OneSectionFixture = prepared.fixture
        defer { fixture.tearDown() }
        let recordAtTheFirstMove: LockedValue<RestoreSwap.Record?> = LockedValue(nil)
        let moves: LockedValue<Int> = LockedValue(0)
        let hooks: CourseRestorer.SectionSwapHooks = CourseRestorer.SectionSwapHooks(
            move: { (source: URL, destination: URL) throws in
                moves.change { (count: inout Int) -> Void in
                    count += 1
                }
                if moves.value == 1 {
                    recordAtTheFirstMove.value = SectionRestoreSettleTests.onlyRecord(in: fixture.coursesDirectoryURL)
                }
                try FileManager.default.moveItem(at: source, to: destination)
            },
            reached: { (_: CourseRestorer.SwapPoint) throws in
            }
        )
        _ = try CourseRestorer.restoreSectionFromTheMenu(
            2, from: prepared.item, coursesDirectoryURL: fixture.coursesDirectoryURL, hooks: hooks
        )
        let record: RestoreSwap.Record = try XCTUnwrap(recordAtTheFirstMove.value, "a record is there at the first move")
        XCTAssertEqual(record.kind, "section")
        XCTAssertEqual(record.section, 2)
        XCTAssertEqual(record.course, "ICS3U")
        XCTAssertEqual(record.phase, RestoreSwap.Phase.swapping)
        XCTAssertEqual(record.computer, SharedMediaStore.thisComputer)
        XCTAssertEqual(record.moves.count, movesInTheSwap, "every move is listed")
        XCTAssertTrue(record.moves[0].out)
        XCTAssertTrue(record.moves[0].from.hasPrefix("ICS3U/section2/"), record.moves[0].from)
        var namesAnOutsideFile: Bool = false
        for move in record.moves where move.out && move.from == "ICS3U/.internal/timetable/section2.json" {
            namesAnOutsideFile = true
        }
        XCTAssertTrue(namesAnOutsideFile, "the files outside the section are in the record")
        XCTAssertEqual(moves.value, movesInTheSwap)
        XCTAssertEqual(fixture.leftInRestoring(), 0, "a restore that finished leaves no record")
    }

    /// The assistant window's restore shares the swap, so it writes the
    /// record too.
    func testTheWindowsRestoreWritesTheRecordToo() async throws {
        let prepared: (fixture: OneSectionFixture, item: BackupItem) = try await preparedFixture()
        let fixture: OneSectionFixture = prepared.fixture
        defer { fixture.tearDown() }
        let recordAtTheFirstMove: LockedValue<RestoreSwap.Record?> = LockedValue(nil)
        let moves: LockedValue<Int> = LockedValue(0)
        let hooks: CourseRestorer.SectionSwapHooks = CourseRestorer.SectionSwapHooks(
            move: { (source: URL, destination: URL) throws in
                moves.change { (count: inout Int) -> Void in
                    count += 1
                }
                if moves.value == 1 {
                    recordAtTheFirstMove.value = SectionRestoreSettleTests.onlyRecord(in: fixture.coursesDirectoryURL)
                }
                try FileManager.default.moveItem(at: source, to: destination)
            },
            reached: { (_: CourseRestorer.SwapPoint) throws in
            }
        )
        _ = try CourseRestorer.restoreSection(
            2, from: prepared.item, coursesDirectoryURL: fixture.coursesDirectoryURL, hooks: hooks
        )
        let record: RestoreSwap.Record = try XCTUnwrap(recordAtTheFirstMove.value, "a record is there at the first move")
        XCTAssertEqual(record.kind, "section")
        XCTAssertEqual(record.section, 2)
        XCTAssertEqual(record.phase, RestoreSwap.Phase.swapping)
        XCTAssertEqual(record.moves.count, 8, "the window's swap moves.value the section folder's files alone")
        XCTAssertEqual(fixture.leftInRestoring(), 0)
    }

    // MARK: - Functions: a kill at every point

    /// A kill before each move k: the settle puts the section and its outside
    /// files back exactly as they were. A kill at the commit (every move
    /// made, the keys not yet written): the settle finishes it, exactly as an
    /// uninterrupted restore leaves the course.
    func testAKillAtEveryPointIsSettledWhole() async throws {
        let restored: [String: Data] = try await courseAfterAWholeRestore()
        for killAt in 1...movesInTheSwap {
            let prepared: (fixture: OneSectionFixture, item: BackupItem) = try await preparedFixture()
            let fixture: OneSectionFixture = prepared.fixture
            defer { fixture.tearDown() }
            let before: [String: Data] = try OneSectionFixture.snapshot(of: fixture.courseURL)
            let killed: URL = try killedCopy(of: fixture, item: prepared.item, atMove: killAt, atTheCommit: false)
            defer { try? FileManager.default.removeItem(at: killed.deletingLastPathComponent()) }

            let settled: [RestoreSettle.Settled] = RestoreSettle.settle(
                coursesDirectoryURL: killed, context: settleContext(coursesDirectoryURL: killed)
            )
            XCTAssertEqual(settled.count, 1, "kill at move \(killAt): the record is settled")
            XCTAssertEqual(settled.first?.action, RestoreSettleRule.Action.putBack, "kill at move \(killAt)")
            XCTAssertEqual(settled.first?.section, 2, "kill at move \(killAt): the settle names the section")
            XCTAssertEqual(
                try OneSectionFixture.snapshot(of: killed.appendingPathComponent("ICS3U")), before,
                "kill at move \(killAt): the course is whole as it was"
            )
            XCTAssertFalse(
                FileManager.default.fileExists(atPath: RestoreSwap.restoringFolder(killed).path),
                "kill at move \(killAt): nothing left staged"
            )
        }

        let prepared: (fixture: OneSectionFixture, item: BackupItem) = try await preparedFixture()
        let fixture: OneSectionFixture = prepared.fixture
        defer { fixture.tearDown() }
        let killed: URL = try killedCopy(of: fixture, item: prepared.item, atMove: 0, atTheCommit: true)
        defer { try? FileManager.default.removeItem(at: killed.deletingLastPathComponent()) }
        let settled: [RestoreSettle.Settled] = RestoreSettle.settle(
            coursesDirectoryURL: killed, context: settleContext(coursesDirectoryURL: killed)
        )
        XCTAssertEqual(settled.first?.action, RestoreSettleRule.Action.finish, "a kill at the commit is finished")
        XCTAssertEqual(
            try OneSectionFixture.snapshot(of: killed.appendingPathComponent("ICS3U")), restored,
            "a kill at the commit: the course is whole as restored, the section's keys written"
        )
        XCTAssertFalse(FileManager.default.fileExists(atPath: RestoreSwap.restoringFolder(killed).path))
    }

    // MARK: - Functions: a way back that cannot finish

    /// The settle's way back fails: the set-aside copy is kept in the
    /// course's backups folder under the section's own name, never removed,
    /// and the section's stopped-part-way sentence names it.
    func testAWayBackThatFailsKeepsTheSetAsideCopy() async throws {
        let prepared: (fixture: OneSectionFixture, item: BackupItem) = try await preparedFixture()
        let fixture: OneSectionFixture = prepared.fixture
        defer { fixture.tearDown() }
        let killed: URL = try killedCopy(of: fixture, item: prepared.item, atMove: 9, atTheCommit: false)
        defer { try? FileManager.default.removeItem(at: killed.deletingLastPathComponent()) }

        let settled: [RestoreSettle.Settled] = RestoreSettle.settle(
            coursesDirectoryURL: killed, context: settleContext(coursesDirectoryURL: killed, moveBackFails: true)
        )
        let outcome: RestoreSettle.Settled = try XCTUnwrap(settled.first)
        XCTAssertEqual(outcome.action, RestoreSettleRule.Action.keep)
        XCTAssertEqual(outcome.says, RestoreSettleRule.Saying.stoppedPartWay)
        let keptAt: String = try XCTUnwrap(outcome.keptAt)
        XCTAssertTrue(keptAt.hasPrefix("courses/_backups/ICS3U/Section 2 before a restore "), keptAt)
        let keptFolder: URL = killed.deletingLastPathComponent().appendingPathComponent(keptAt)
        XCTAssertTrue(
            SectionRestoreSettleTests.holds(text: "Live page 1 of Section 2.", under: keptFolder),
            "the live pages set aside are kept where Finder shows them"
        )
        XCTAssertEqual(
            WholeCourseRestore.sentence(for: outcome, coursesDirectoryURL: killed),
            OneSectionRestoreWording.stoppedPartWay(section: 2, keptAt: keptAt),
            "the section's own stopped-part-way sentence"
        )
    }

    // MARK: - Functions: another computer's record

    /// Another computer's section record is left as a whole restore's is:
    /// nothing moved while it is young.
    func testAnotherComputersSectionRecordIsLeft() async throws {
        let prepared: (fixture: OneSectionFixture, item: BackupItem) = try await preparedFixture()
        let fixture: OneSectionFixture = prepared.fixture
        defer { fixture.tearDown() }
        let killed: URL = try killedCopy(of: fixture, item: prepared.item, atMove: 5, atTheCommit: false)
        defer { try? FileManager.default.removeItem(at: killed.deletingLastPathComponent()) }
        let recordURL: URL = try XCTUnwrap(SectionRestoreSettleTests.onlyRecordURL(in: killed))
        var record: RestoreSwap.Record = try XCTUnwrap(RestoreSwap.readRecord(at: recordURL))
        record.computer = "ANOTHER-COMPUTER"
        try RestoreSwap.writeRecord(record, to: recordURL, flushes: false)
        let courseBefore: [String: Data] = try OneSectionFixture.snapshot(of: killed.appendingPathComponent("ICS3U"))

        let settled: [RestoreSettle.Settled] = RestoreSettle.settle(
            coursesDirectoryURL: killed, context: settleContext(coursesDirectoryURL: killed)
        )
        XCTAssertTrue(settled.isEmpty, "left alone")
        XCTAssertEqual(try OneSectionFixture.snapshot(of: killed.appendingPathComponent("ICS3U")), courseBefore)
        XCTAssertNotNil(SectionRestoreSettleTests.onlyRecordURL(in: killed), "its record stays")
    }

    // MARK: - Functions: helpers

    /// A course whose Section 2 holds four pages and two outside files the
    /// restore brings back, backed up, then changed: every one of those
    /// files and Section 2's key on the shared outline.
    func preparedFixture() async throws -> (fixture: OneSectionFixture, item: BackupItem) {
        let fixture: OneSectionFixture = try OneSectionFixture()
        for number in 1...3 {
            try fixture.write(
                "Backed up page \(number) of Section 2.",
                to: fixture.sectionURL(2).appendingPathComponent("page\(number).md")
            )
        }
        for path in outsidePaths {
            try fixture.write("{\"from\":\"the backup\"}", to: fixture.outside(path))
        }
        let item: BackupItem = try await fixture.backUp()
        try fixture.write("Live landing page of Section 2.", to: fixture.page(in: 2))
        for number in 1...3 {
            try fixture.write(
                "Live page \(number) of Section 2.",
                to: fixture.sectionURL(2).appendingPathComponent("page\(number).md")
            )
        }
        for path in outsidePaths {
            try fixture.write("{\"from\":\"tonight\"}", to: fixture.outside(path))
        }
        let outlineNow: String = """
        ---
        title: Course Outline
        publishForSection1: true
        publishForSection2: true
        ---
        The outline every section shares.
        """
        try outlineNow.write(to: fixture.outlineURL, atomically: true, encoding: .utf8)
        return (fixture: fixture, item: item)
    }

    /// The course after an uninterrupted Restore Section 2.
    func courseAfterAWholeRestore() async throws -> [String: Data] {
        let prepared: (fixture: OneSectionFixture, item: BackupItem) = try await preparedFixture()
        defer { prepared.fixture.tearDown() }
        _ = try CourseRestorer.restoreSectionFromTheMenu(
            2, from: prepared.item, coursesDirectoryURL: prepared.fixture.coursesDirectoryURL
        )
        return try OneSectionFixture.snapshot(of: prepared.fixture.courseURL)
    }

    /// Runs Restore Section 2 and copies the courses folder as it is just
    /// before move `atMove` (1-based), or at the commit, returning the
    /// copy's courses folder: what a kill at that point leaves.
    func killedCopy(
        of fixture: OneSectionFixture,
        item: BackupItem,
        atMove killAt: Int,
        atTheCommit: Bool
    ) throws -> URL {
        let copyRoot: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("section-restore-killed-\(UUID().uuidString)")
        let copied: URL = copyRoot.appendingPathComponent("courses")
        try FileManager.default.createDirectory(at: copyRoot, withIntermediateDirectories: true)
        let moves: LockedValue<Int> = LockedValue(0)
        let hooks: CourseRestorer.SectionSwapHooks = CourseRestorer.SectionSwapHooks(
            move: { (source: URL, destination: URL) throws in
                moves.change { (count: inout Int) -> Void in
                    count += 1
                }
                if moves.value == killAt {
                    try FileManager.default.copyItem(at: fixture.coursesDirectoryURL, to: copied)
                    throw OneSectionFixture.Stop.here
                }
                try FileManager.default.moveItem(at: source, to: destination)
            },
            reached: { (point: CourseRestorer.SwapPoint) throws in
                if atTheCommit && point == .committed {
                    try FileManager.default.copyItem(at: fixture.coursesDirectoryURL, to: copied)
                }
            }
        )
        _ = try? CourseRestorer.restoreSectionFromTheMenu(
            2, from: item, coursesDirectoryURL: fixture.coursesDirectoryURL, hooks: hooks
        )
        XCTAssertTrue(FileManager.default.fileExists(atPath: copied.path), "the kill point was reached")
        return copied
    }

    /// The settle a next reading makes, with the restore's process gone.
    func settleContext(coursesDirectoryURL: URL, moveBackFails: Bool = false) -> RestoreSettle.Context {
        let hooks: RestoreSwap.Hooks = RestoreSwap.Hooks(
            step: { (_: String) throws in
            },
            move: { (source: URL, destination: URL) throws in
                try FileManager.default.moveItem(at: source, to: destination)
            },
            moveBack: { (source: URL, destination: URL) throws in
                if moveBackFails {
                    throw OneSectionFixture.Stop.failedMove
                }
                try FileManager.default.moveItem(at: source, to: destination)
            },
            flushes: false
        )
        var context: RestoreSettle.Context = RestoreSettle.Context(
            computer: SharedMediaStore.thisComputer,
            owner: "a settler in a test",
            processID: getpid(),
            ownerIsAlive: { (_: String) -> Bool in
                return false
            },
            now: Date(),
            stamp: { () -> String in
                return ArchiveStamp.text(for: Date())
            },
            afterCommit: { (_: String) in
            },
            afterPuttingBack: { (_: String) in
            },
            hooks: hooks
        )
        context.afterASectionCommit = { (record: RestoreSwap.Record, payload: URL) in
            CourseRestorer.finishASectionAfterItsCommit(
                record, payload: payload, coursesDirectoryURL: coursesDirectoryURL
            )
        }
        return context
    }

    /// The one record under `courses/.internal/restoring/`, or nil.
    nonisolated static func onlyRecord(in coursesDirectoryURL: URL) -> RestoreSwap.Record? {
        guard let url = onlyRecordURL(in: coursesDirectoryURL) else {
            return nil
        }
        return RestoreSwap.readRecord(at: url)
    }

    nonisolated static func onlyRecordURL(in coursesDirectoryURL: URL) -> URL? {
        let restoring: URL = RestoreSwap.restoringFolder(coursesDirectoryURL)
        guard let names = try? FileManager.default.contentsOfDirectory(atPath: restoring.path) else {
            return nil
        }
        for name in names.sorted() {
            let record: URL = restoring.appendingPathComponent(name).appendingPathComponent(RestoreSwap.recordName)
            if FileManager.default.fileExists(atPath: record.path) {
                return record
            }
        }
        return nil
    }

    static func holds(text: String, under folder: URL) -> Bool {
        guard let walker = FileManager.default.enumerator(at: folder, includingPropertiesForKeys: nil) else {
            return false
        }
        while let entry = walker.nextObject() as? URL {
            if let contents = try? String(contentsOf: entry, encoding: .utf8), contents == text {
                return true
            }
        }
        return false
    }
}
