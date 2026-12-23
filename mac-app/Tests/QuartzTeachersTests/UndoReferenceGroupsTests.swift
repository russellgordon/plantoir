import XCTest
@testable import QuartzTeachers

/// #1143: every change to the groups on the Reference Courses shelf is
/// undone in order, from any start, a folder with no shelf file included.
/// Runs `shared-rules.json` → `referenceCourses.groups.undoSequences` and
/// `file-formats.json` → `referenceShelf.writing.newFile` through the
/// window's own commands (`ReferenceGroupActions`).
@MainActor
final class UndoReferenceGroupsTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = FileManager.default.temporaryDirectory

    var listFolder: URL = FileManager.default.temporaryDirectory

    var workspace: WorkspaceModel = WorkspaceModel()

    var previousTrail: ProblemReportStore = ActivityTrail.store

    // MARK: - Computed properties

    var shelfURL: URL {
        return UndoReferenceShelfStepTests.shelfURL(in: root)
    }

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        ActivityTrail.store = previousTrail
    }

    /// A working folder of its own for one case, with its own Undo list.
    func startAfresh(shelfText: String?) throws {
        let unique: String = UUID().uuidString
        let caseRoot: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-reference-groups-\(unique)", isDirectory: true)
        let caseList: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-reference-groups-list-\(unique)", isDirectory: true)
        let trailFolder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-reference-groups-trail-\(unique)", isDirectory: true)
        root = caseRoot
        listFolder = caseList
        try UndoReferenceShelfStepTests.makeWorkingFolder(at: caseRoot)
        try UndoReferenceGroupsTests.addACourseWithNoSchoolYear(to: caseRoot)
        try FileManager.default.createDirectory(at: trailFolder, withIntermediateDirectories: true)
        addTeardownBlock {
            try? FileManager.default.removeItem(at: caseList)
            try? FileManager.default.removeItem(at: trailFolder)
            TemporaryFolders.unlockAndRemove(caseRoot)
        }
        ActivityTrail.store = ProblemReportStore(folderURL: trailFolder)
        UndoJournalLocation.folderOverride = caseList
        if let shelfText {
            try Data(shelfText.utf8).write(to: shelfURL)
        }
        workspace = UndoReferenceShelfStepTests.loadedWorkspace(at: caseRoot)
    }

    /// ADA1O-REF, in the group for courses with no school year, so that
    /// group is on the shelf and can be renamed.
    static func addACourseWithNoSchoolYear(to root: URL) throws {
        let courseURL: URL = root.appendingPathComponent("courses/ADA1O-REF")
        try FileManager.default.createDirectory(
            at: courseURL.appendingPathComponent("section1/All Classes"), withIntermediateDirectories: true
        )
        let values: [String: Any] = [
            "course_code": "ADA1O", "section_numbers": [1], "num_sections": 1,
            "per_section_folders": ["All Classes"], "kept_for_reference": true,
        ]
        try JSONSerialization.data(withJSONObject: values)
            .write(to: courseURL.appendingPathComponent("course_config.json"))
    }

    // MARK: - Helpers

    static func contract(_ file: String) throws -> [String: Any] {
        let url: URL = ReferenceShelfTests.repositoryURL().appendingPathComponent("contracts").appendingPathComponent(file)
        return try XCTUnwrap(try JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any])
    }

    static func undoSequences() throws -> [[String: Any]] {
        let courses: [String: Any] = try XCTUnwrap(try contract("shared-rules.json")["referenceCourses"] as? [String: Any])
        let groups: [String: Any] = try XCTUnwrap(courses["groups"] as? [String: Any])
        let sequences: [String: Any] = try XCTUnwrap(groups["undoSequences"] as? [String: Any])
        return try XCTUnwrap(sequences["cases"] as? [[String: Any]])
    }

    static func newFileRules() throws -> [String: Any] {
        let shelf: [String: Any] = try XCTUnwrap(try contract("file-formats.json")["referenceShelf"] as? [String: Any])
        let writing: [String: Any] = try XCTUnwrap(shelf["writing"] as? [String: Any])
        return try XCTUnwrap(writing["newFile"] as? [String: Any])
    }

    /// The file's bytes now, or nil when there is no file.
    func shelfBytes() throws -> Data? {
        if !FileManager.default.fileExists(atPath: shelfURL.path) {
            return nil
        }
        return try Data(contentsOf: shelfURL)
    }

    /// What the file says now, compared as JSON; nil when there is no file.
    func shelfValues() throws -> NSDictionary? {
        guard let bytes = try shelfBytes() else {
            return nil
        }
        return try XCTUnwrap(try JSONSerialization.jsonObject(with: bytes) as? NSDictionary)
    }

    func group(named name: String) throws -> ReferenceShelfGroup {
        return try UndoActionStepsTests.shelfGroup(named: name, in: workspace)
    }

    /// Makes one act of a case through the window's own command.
    func make(_ act: [String: Any], _ label: String) async throws {
        if let name = act["newGroup"] as? String {
            workspace.newGroupThenMove = act["thenMove"] as? String
            XCTAssertNil(workspace.makeReferenceGroup(named: name), label)
        } else if let title = act["renameGroup"] as? String {
            let newName: String = try XCTUnwrap(act["to"] as? String)
            XCTAssertNil(workspace.renameReferenceGroup(try group(named: title), to: newName), label)
        } else if let folder = act["move"] as? String {
            let course: Course = try UndoActionStepsTests.shelfCourse(folder, in: workspace)
            var place: ReferenceShelf.Place = ReferenceShelf.Place.forYear(2025)
            if let name = act["to"] as? String {
                place = try group(named: name).place
            }
            workspace.moveReferenceCourse(course, to: place)
        } else if let name = act["removeGroup"] as? String {
            await workspace.removeReferenceGroup(try group(named: name), runner: FakeLaunchControl())
        } else {
            XCTFail("\(label): an act this test does not know")
        }
        XCTAssertNil(workspace.referenceGroupProblem, label)
    }

    /// Undoes every act, newest first, and checks what the file says after
    /// each against `said`, which holds what it said before each act.
    func undoEveryAct(_ said: [NSDictionary?], _ label: String) throws {
        let journal: UndoJournal = UndoJournal(folderURL: listFolder)
        let folder: URL = root
        var number: Int = said.count - 1
        while number >= 1 {
            XCTAssertEqual(journal.undoNewest(resolveRoot: { _ in folder }), .undone(seq: number), "\(label), Undo of act \(number)")
            XCTAssertEqual(try shelfValues(), said[number - 1], "\(label), after the Undo of act \(number)")
            number -= 1
        }
        XCTAssertEqual(journal.undoNewest(resolveRoot: { _ in folder }), .nothingToUndo, label)
    }

    // MARK: - The contract's cases

    /// Every sequence undone, redone and undone again, one step at a time.
    func testEverySequenceOfGroupChangesIsUndoneInOrder() async throws {
        let cases: [[String: Any]] = try UndoReferenceGroupsTests.undoSequences()
        XCTAssertEqual(cases.count, 7, "a case was added or lost; the README census counts them")
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            try startAfresh(shelfText: testCase["file"] as? String)
            var said: [NSDictionary?] = [try shelfValues()]
            for act in try XCTUnwrap(testCase["acts"] as? [[String: Any]]) {
                try await make(act, name)
                said.append(try shelfValues())
            }

            try undoEveryAct(said, name)
            let journal: UndoJournal = UndoJournal(folderURL: listFolder)
            let folder: URL = root
            for number in 1..<said.count {
                XCTAssertEqual(
                    journal.redoNewest(resolveRoot: { _ in folder }), .redone(seq: number), "\(name), Redo of act \(number)"
                )
                XCTAssertEqual(try shelfValues(), said[number], "\(name), after the Redo of act \(number)")
            }
            try undoEveryAct(said, "\(name), the second time")
        }
    }

    /// A new file's bytes are the member rule's own spelling.
    func testANewFileIsSpelledAsTheMemberRuleSpellsIt() async throws {
        let rules: [String: Any] = try UndoReferenceGroupsTests.newFileRules()
        XCTAssertEqual(ReferenceShelfStore.newFileStart, rules["start"] as? String)
        let cases: [[String: Any]] = try XCTUnwrap(rules["cases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 3, "a case was added or lost; the README census counts them")
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            try startAfresh(shelfText: nil)
            for act in try XCTUnwrap(testCase["acts"] as? [[String: Any]]) {
                try await make(act, name)
            }
            var expected: String = try XCTUnwrap(testCase["expectText"] as? String)
            if let made = workspace.referenceShelf.arrangement.groups.first {
                expected = expected.replacingOccurrences(of: "{id}", with: made.id)
            }
            let written: Data = try XCTUnwrap(try shelfBytes(), name)
            XCTAssertEqual(String(decoding: written, as: UTF8.self), expected, name)
        }
    }

    // MARK: - What stays refused

    /// The made file's check stays exact: a file changed by hand since is
    /// not taken away by the Undo of the change that made it.
    func testAMadeFileChangedByHandIsNotRemovedByUndo() throws {
        try startAfresh(shelfText: nil)
        XCTAssertNil(workspace.makeReferenceGroup(named: "From colleagues"))
        let made: Data = try XCTUnwrap(try shelfBytes())
        let changed: Data = made + Data("\n".utf8)
        try changed.write(to: shelfURL)

        let folder: URL = root
        let outcome: UndoOutcome = UndoJournal(folderURL: listFolder).undoNewest(resolveRoot: { _ in folder })

        if case .undone = outcome {
            XCTFail("a file somebody else changed was taken away")
        }
        XCTAssertEqual(try shelfBytes(), changed)
    }
}
