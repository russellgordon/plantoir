import XCTest
@testable import QuartzTeachers

/// U4c-3 of #899: each change a teacher makes to the Reference Courses
/// shelf's groups (New Group, Rename Group, Move to Group, Remove Group,
/// Start the Groups Again) changes `courses/.internal/reference-shelf.json`
/// as ONE step with no course (U4c-2's planner), decided under the shelf's
/// lock from the file read fresh and made through the door while that lock
/// is still held. A change that writes nothing makes no step.
///
/// Every act runs through the window's own actions (`WorkspaceModel`'s
/// `ReferenceGroupActions`), on a real working folder with two reference
/// courses, and the list is a folder of the test's own.
@MainActor
final class UndoReferenceShelfStepTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = FileManager.default.temporaryDirectory

    var listFolder: URL = FileManager.default.temporaryDirectory

    var workspace: WorkspaceModel = WorkspaceModel()

    var previousTrail: ProblemReportStore = ActivityTrail.store

    static let groupID: String = "g-0000c0de"

    static let groupName: String = "From colleagues"

    static let firstFolder: String = "ICS3U-2025"

    static let secondFolder: String = "MPM2D-2025"

    /// The shelf's file as a step names it, under the working folder.
    static let shelfPath: String = "courses/.internal/reference-shelf.json"

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        let unique: String = UUID().uuidString
        root = FileManager.default.temporaryDirectory.appendingPathComponent("undo-reference-shelf-\(unique)", isDirectory: true)
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-reference-shelf-list-\(unique)", isDirectory: true)
        try UndoReferenceShelfStepTests.makeWorkingFolder(at: root)
        try UndoReferenceShelfStepTests.writeShelfWithOneGroup(in: root)
        let trailFolder: URL = listFolder.deletingLastPathComponent().appendingPathComponent("undo-reference-shelf-trail-\(unique)")
        try FileManager.default.createDirectory(at: trailFolder, withIntermediateDirectories: true)
        ActivityTrail.store = ProblemReportStore(folderURL: trailFolder)
        addTeardownBlock {
            try? FileManager.default.removeItem(at: trailFolder)
        }
        UndoJournalLocation.folderOverride = listFolder
        workspace = UndoReferenceShelfStepTests.loadedWorkspace(at: root)
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        UndoKillPoints.hook = nil
        ActivityTrail.store = previousTrail
        try? FileManager.default.removeItem(at: listFolder)
        TemporaryFolders.unlockAndRemove(root)
    }

    // MARK: - Helpers

    /// A working folder with two courses kept for reference, ICS3U and
    /// MPM2D, both of the 2025 school year.
    static func makeWorkingFolder(at root: URL) throws {
        let fileManager: FileManager = FileManager.default
        try fileManager.createDirectory(at: root.appendingPathComponent("courses/.internal"), withIntermediateDirectories: true)
        for launcher in ["preview.sh", "deploy.sh"] {
            try "#!/bin/bash\n".write(to: root.appendingPathComponent(launcher), atomically: true, encoding: .utf8)
        }
        for (folder, code) in [(firstFolder, "ICS3U"), (secondFolder, "MPM2D")] {
            let courseURL: URL = root.appendingPathComponent("courses").appendingPathComponent(folder)
            try fileManager.createDirectory(at: courseURL.appendingPathComponent("section1/All Classes"), withIntermediateDirectories: true)
            try "# Welcome\n".write(to: courseURL.appendingPathComponent("section1/index.md"), atomically: true, encoding: .utf8)
            let values: [String: Any] = [
                "course_code": code,
                "course_name": "Kept course",
                "section_numbers": [1],
                "num_sections": 1,
                "per_section_folders": ["All Classes"],
                "per_section_files": [],
                "kept_for_reference": true,
                "reference_school_year": 2025,
            ]
            try JSONSerialization.data(withJSONObject: values, options: [.prettyPrinted])
                .write(to: courseURL.appendingPathComponent("course_config.json"))
        }
    }

    /// The shelf's file as the app writes it, with one made group and no
    /// placement.
    static func writeShelfWithOneGroup(in root: URL) throws {
        var arrangement: ReferenceShelf.Arrangement = ReferenceShelf.Arrangement()
        arrangement.groups = [ReferenceShelf.MadeGroup(id: groupID, name: groupName)]
        try ReferenceShelf.encoded(arrangement).write(to: shelfURL(in: root))
    }

    static func shelfURL(in root: URL) -> URL {
        return root.appendingPathComponent("courses").appendingPathComponent(ReferenceShelf.relativePath)
    }

    static func loadedWorkspace(at root: URL) -> WorkspaceModel {
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.chooseWorkspace(at: root)
        return workspace
    }

    var shelfURL: URL {
        return UndoReferenceShelfStepTests.shelfURL(in: root)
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

    /// The one step the act left, or a failure.
    func onlyStep(_ act: String) throws -> UndoStepRecord {
        let records: [UndoStepRecord] = try steps()
        XCTAssertEqual(records.count, 1, "\(act): \(records.count) steps, not one")
        return try XCTUnwrap(records.last, "\(act): no step on the list")
    }

    /// A step with no course, made by the menu, under its action key.
    func assertNoCourseMenuStep(_ record: UndoStepRecord, action: String) {
        XCTAssertNil(record.step.course, "\(action): a shelf step carries no course")
        XCTAssertNil(record.step.section, "\(action): a shelf step carries no section")
        XCTAssertNil(record.step.holds, "\(action): a shelf step takes no course's or section's lease")
        XCTAssertEqual(record.step.madeBy, "menu", action)
        XCTAssertEqual(record.step.action?.key, action)
        XCTAssertEqual(record.phase, .done, "\(action): the step was not closed applied")
    }

    /// The key paths of a step's `editJSON` ops on the shelf's file.
    func keyPaths(_ record: UndoStepRecord) -> [[String]] {
        var result: [[String]] = []
        for op in record.step.ops where op.knownKind == .editJSON {
            XCTAssertEqual(op.path, UndoReferenceShelfStepTests.shelfPath)
            result.append(op.keyPath ?? [])
        }
        return result
    }

    func course(_ folder: String) throws -> Course {
        for candidate in workspace.courses where candidate.code == folder {
            return candidate
        }
        return try XCTUnwrap(nil as Course?, "the workspace did not load \(folder)")
    }

    func group(named name: String) throws -> ReferenceShelfGroup {
        for candidate in workspace.referenceShelfGroups() where candidate.title == name {
            return candidate
        }
        return try XCTUnwrap(nil as ReferenceShelfGroup?, "no group named \(name)")
    }

    /// The placements the file holds now.
    func placements() throws -> [String: String] {
        let object: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: shelfURL)) as? [String: Any]
        )
        return (object["placements"] as? [String: String]) ?? [:]
    }

    /// Whether this process could take the shelf's lock right now: false
    /// while anybody (this process included, through another open folder)
    /// holds it.
    nonisolated static func shelfLockIsFree(in root: URL) -> Bool {
        let internalURL: URL = root.appendingPathComponent("courses/.internal")
        let folder: Int32 = open(internalURL.path, O_RDONLY | O_CLOEXEC)
        if folder < 0 {
            return false
        }
        defer {
            close(folder)
        }
        if flock(folder, LOCK_EX | LOCK_NB) != 0 {
            return false
        }
        flock(folder, LOCK_UN)
        return true
    }

    /// What the door's begin hook saw. The hook may run off the test's
    /// thread, so the two values are kept under a lock (#1094).
    final class LockSeen: Sendable {

        // MARK: - Stored properties

        private let storedBegins: UndoSeam<Int> = UndoSeam(0)

        private let storedHeldAtEveryBegin: UndoSeam<Bool> = UndoSeam(true)

        // MARK: - Computed properties

        var begins: Int {
            get {
                return storedBegins.value
            }
            set {
                storedBegins.value = newValue
            }
        }

        var heldAtEveryBegin: Bool {
            get {
                return storedHeldAtEveryBegin.value
            }
            set {
                storedHeldAtEveryBegin.value = newValue
            }
        }
    }

    // MARK: - Each change is one step

    /// New Group: one step, one `editJSON` of `groups`. MUST FAIL with no
    /// step made (the file written as before U4c-3).
    func testNewGroupIsOneStepOfTheGroupsMember() throws {
        XCTAssertNil(workspace.makeReferenceGroup(named: "Department shares"))

        let record: UndoStepRecord = try onlyStep("New Group")
        assertNoCourseMenuStep(record, action: "newReferenceGroup")
        XCTAssertEqual(keyPaths(record), [["groups"]])
        XCTAssertEqual(record.step.ops.count, 1)
    }

    /// Rename Group: one step, one `editJSON` of `groups`.
    func testRenameGroupIsOneStepOfTheGroupsMember() throws {
        let made: ReferenceShelfGroup = try group(named: UndoReferenceShelfStepTests.groupName)

        XCTAssertNil(workspace.renameReferenceGroup(made, to: "Shared with me"))

        let record: UndoStepRecord = try onlyStep("Rename Group")
        assertNoCourseMenuStep(record, action: "renameReferenceGroup")
        XCTAssertEqual(keyPaths(record), [["groups"]])
        XCTAssertEqual(record.step.ops.count, 1)
    }

    /// Move to Group: one step, one `editJSON` of that course's placement
    /// alone (`["placements", "<folder>"]`).
    func testMoveToGroupIsOneStepOfThatCoursesPlacement() throws {
        workspace.moveReferenceCourse(try course(UndoReferenceShelfStepTests.firstFolder), to: .made(UndoReferenceShelfStepTests.groupID))

        XCTAssertNil(workspace.referenceGroupProblem)
        let record: UndoStepRecord = try onlyStep("Move to Group")
        assertNoCourseMenuStep(record, action: "moveToReferenceGroup")
        XCTAssertEqual(keyPaths(record), [["placements", UndoReferenceShelfStepTests.firstFolder]])
        XCTAssertEqual(record.step.ops.count, 1)
        XCTAssertEqual(try placements(), [UndoReferenceShelfStepTests.firstFolder: UndoReferenceShelfStepTests.groupID])
    }

    /// Remove Group with a course in it: one step, `groups` and the
    /// course's placement.
    func testRemoveGroupIsOneStepOfTheGroupsAndItsCoursesPlacements() throws {
        workspace.moveReferenceCourse(try course(UndoReferenceShelfStepTests.firstFolder), to: .made(UndoReferenceShelfStepTests.groupID))
        let made: ReferenceShelfGroup = try group(named: UndoReferenceShelfStepTests.groupName)

        workspace.removeReferenceGroup(made)

        XCTAssertNil(workspace.referenceGroupProblem)
        let records: [UndoStepRecord] = try steps()
        XCTAssertEqual(records.count, 2, "the move, then the removal")
        let record: UndoStepRecord = try XCTUnwrap(records.last)
        assertNoCourseMenuStep(record, action: "removeReferenceGroup")
        XCTAssertEqual(keyPaths(record), [["groups"], ["placements", UndoReferenceShelfStepTests.firstFolder]])
        XCTAssertEqual(try placements(), [:])
    }

    /// Start the Groups Again on a file that cannot be read: one step, one
    /// `move` op to the dated name beside it.
    func testStartTheGroupsAgainIsOneStepOfOneMove() throws {
        try Data("{\n  \"version\": 1,\n  \"groups\": [".utf8).write(to: shelfURL)
        workspace.refreshReferenceShelf()

        workspace.startReferenceGroupsAgain()

        XCTAssertNil(workspace.referenceGroupProblem)
        XCTAssertFalse(FileManager.default.fileExists(atPath: shelfURL.path))
        let record: UndoStepRecord = try onlyStep("Start the Groups Again")
        assertNoCourseMenuStep(record, action: "startReferenceGroupsAgain")
        XCTAssertEqual(record.step.ops.count, 1)
        XCTAssertEqual(record.step.ops.first?.knownKind, .move)
        XCTAssertEqual(record.step.ops.first?.from, UndoReferenceShelfStepTests.shelfPath)
        XCTAssertTrue(record.step.ops.first?.to?.hasPrefix("courses/.internal/reference-shelf.unreadable-") ?? false)
    }

    /// New Group chosen from a course's Move to Group submenu: ONE step
    /// holding both the `groups` edit and the course's placement. MUST FAIL
    /// with the group made and the course moved as two steps.
    func testNewGroupFromAMoveToGroupSubmenuIsOneStepWithBothChanges() throws {
        workspace.newGroupThenMove = UndoReferenceShelfStepTests.firstFolder

        XCTAssertNil(workspace.makeReferenceGroup(named: "Department shares"))

        XCTAssertNil(workspace.referenceGroupProblem)
        let record: UndoStepRecord = try onlyStep("New Group, then move")
        assertNoCourseMenuStep(record, action: "newReferenceGroup")
        XCTAssertEqual(keyPaths(record), [["groups"], ["placements", UndoReferenceShelfStepTests.firstFolder]])
        let placed: [String: String] = try placements()
        XCTAssertEqual(placed.count, 1)
        XCTAssertNotNil(placed[UndoReferenceShelfStepTests.firstFolder])
    }

    // MARK: - What an Undo takes back

    /// A Move to Group, then another course placed in the same group by a
    /// change that is not this step (an arriving course's placement): Undo
    /// of the move takes back only the first course's placement. MUST FAIL
    /// with `placements` planned as one whole member (the Undo is refused,
    /// the member having changed since).
    func testUndoOfAMoveTakesBackOnlyThatCoursesPlacement() throws {
        workspace.moveReferenceCourse(try course(UndoReferenceShelfStepTests.firstFolder), to: .made(UndoReferenceShelfStepTests.groupID))
        let arrived: ReferenceShelfStore.Outcome = ReferenceShelfStore.change(
            inCoursesDirectory: root.appendingPathComponent("courses")
        ) { (arrangement: inout ReferenceShelf.Arrangement) -> String? in
            ReferenceShelfStore.placeArrival(
                of: UndoReferenceShelfStepTests.secondFolder, inMadeGroup: UndoReferenceShelfStepTests.groupID, in: &arrangement
            )
            return nil
        }
        XCTAssertNil(arrived.refusal)
        XCTAssertEqual(try placements().count, 2)

        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in self.root }), .undone(seq: 1))

        XCTAssertEqual(try placements(), [UndoReferenceShelfStepTests.secondFolder: UndoReferenceShelfStepTests.groupID])
    }

    // MARK: - Nothing changed, no step

    /// A course moved to the group it is already in, on a file written by
    /// hand (not as the app lays it out): nothing is written, and no step
    /// is made. MUST FAIL with a step made when nothing changed.
    func testAMoveThatChangesNothingMakesNoStep() throws {
        let handWritten: String = "{\"groups\":[{\"id\":\"\(UndoReferenceShelfStepTests.groupID)\",\"name\":\"\(UndoReferenceShelfStepTests.groupName)\"}],"
            + "\"placements\":{\"\(UndoReferenceShelfStepTests.firstFolder)\":\"\(UndoReferenceShelfStepTests.groupID)\"},\"version\":1}"
        try Data(handWritten.utf8).write(to: shelfURL)
        workspace.refreshReferenceShelf()

        workspace.moveReferenceCourse(try course(UndoReferenceShelfStepTests.firstFolder), to: .made(UndoReferenceShelfStepTests.groupID))

        XCTAssertNil(workspace.referenceGroupProblem)
        XCTAssertEqual(try Data(contentsOf: shelfURL), Data(handWritten.utf8), "nothing is written")
        XCTAssertEqual(try steps().count, 0, "a change that writes nothing makes no step")
    }

    // MARK: - The lock

    /// The shelf's lock is held while the step is made: the door's begin
    /// hook (`UndoKillPoints.hook` at `.afterBegin`, inside `make()`) finds
    /// the lock taken by another open of `courses/.internal` (`flock` with
    /// `LOCK_NB` refused). MUST FAIL with the lock let go before `make()`.
    func testTheShelfsLockIsHeldWhileTheStepIsMade() throws {
        let seen: LockSeen = LockSeen()
        let workingFolder: URL = root
        UndoKillPoints.hook = { point in
            if point == .afterBegin {
                seen.begins += 1
                if UndoReferenceShelfStepTests.shelfLockIsFree(in: workingFolder) {
                    seen.heldAtEveryBegin = false
                }
            }
            return false
        }

        workspace.moveReferenceCourse(try course(UndoReferenceShelfStepTests.firstFolder), to: .made(UndoReferenceShelfStepTests.groupID))
        XCTAssertNil(workspace.makeReferenceGroup(named: "Department shares"))

        XCTAssertEqual(seen.begins, 2, "each change began one step")
        XCTAssertTrue(seen.heldAtEveryBegin, "the shelf's lock was let go before the step was made")
        XCTAssertTrue(UndoReferenceShelfStepTests.shelfLockIsFree(in: root), "the lock is let go once the change is made")
    }
}
