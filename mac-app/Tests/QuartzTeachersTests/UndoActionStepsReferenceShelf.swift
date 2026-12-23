import XCTest
@testable import QuartzTeachers

/// U4c-3 of #899: the five changes to the Reference Courses shelf's groups
/// recorded from the real code (the window's own actions,
/// `ReferenceGroupActions`) into `undo-action-steps.json`: each ONE step
/// with no course, made by the menu.
extension UndoActionStepsTests {

    // MARK: - Functions

    /// `newReferenceGroup` (one `editJSON` of `groups`),
    /// `renameReferenceGroup` (`groups`), `moveToReferenceGroup` (one
    /// course's placement), `removeReferenceGroup` (`groups`: an
    /// empty group; one with courses is `RemoveGroupTests`, as Remove Course
    /// has tests of its own) and `startReferenceGroupsAgain`
    /// (one `move` of a file that cannot be read).
    func recordTheReferenceShelfActions() async throws -> [Recorded] {
        var recorded: [Recorded] = []
        let groupName: String = UndoReferenceShelfStepTests.groupName
        let groupID: String = UndoReferenceShelfStepTests.groupID
        let folder: String = UndoReferenceShelfStepTests.firstFolder

        let newRoot: URL = try shelfRoot()
        let made: WorkspaceModel = UndoReferenceShelfStepTests.loadedWorkspace(at: newRoot)
        let newGroup: Recorded = try await record("newReferenceGroup", root: newRoot) {
            XCTAssertNil(made.makeReferenceGroup(named: "Department shares"))
        }
        guard case .made(let madeID) = try UndoActionStepsTests.shelfGroup(named: "Department shares", in: made).place else {
            _ = try XCTUnwrap(nil as String?, "New Group made no group")
            return recorded
        }
        recorded.append(try UndoActionStepsTests.withFixedGroupID(newGroup, madeID: madeID))

        let renameRoot: URL = try shelfRoot()
        let renamed: WorkspaceModel = UndoReferenceShelfStepTests.loadedWorkspace(at: renameRoot)
        recorded.append(try await record("renameReferenceGroup", root: renameRoot) {
            let group: ReferenceShelfGroup = try UndoActionStepsTests.shelfGroup(named: groupName, in: renamed)
            XCTAssertNil(renamed.renameReferenceGroup(group, to: "Shared with me"))
        })

        let moveRoot: URL = try shelfRoot()
        let moved: WorkspaceModel = UndoReferenceShelfStepTests.loadedWorkspace(at: moveRoot)
        recorded.append(try await record("moveToReferenceGroup", root: moveRoot) {
            moved.moveReferenceCourse(try UndoActionStepsTests.shelfCourse(folder, in: moved), to: .made(groupID))
            XCTAssertNil(moved.referenceGroupProblem)
        })

        let removeRoot: URL = try shelfRoot()
        var holding: ReferenceShelf.Arrangement = ReferenceShelf.Arrangement()
        holding.groups = [ReferenceShelf.MadeGroup(id: groupID, name: groupName)]
        try ReferenceShelf.encoded(holding).write(to: UndoReferenceShelfStepTests.shelfURL(in: removeRoot))
        let removed: WorkspaceModel = UndoReferenceShelfStepTests.loadedWorkspace(at: removeRoot)
        recorded.append(try await record("removeReferenceGroup", root: removeRoot) {
            let group: ReferenceShelfGroup = try UndoActionStepsTests.shelfGroup(named: groupName, in: removed)
            await removed.removeReferenceGroup(group, runner: FakeLaunchControl())
            XCTAssertNil(removed.referenceGroupProblem)
        })

        let startRoot: URL = try shelfRoot()
        try Data("{\n  \"version\": 1,\n  \"groups\": [".utf8).write(to: UndoReferenceShelfStepTests.shelfURL(in: startRoot))
        let started: WorkspaceModel = UndoReferenceShelfStepTests.loadedWorkspace(at: startRoot)
        recorded.append(try await record("startReferenceGroupsAgain", root: startRoot) {
            started.startReferenceGroupsAgain()
            XCTAssertNil(started.referenceGroupProblem)
        })

        return recorded
    }

    /// `UndoReferenceShelfStepTests`' working folder: two reference courses
    /// and the shelf's file with one made group.
    func shelfRoot() throws -> URL {
        let root: URL = try UndoActionStepsTests.settingsRoot()
        try UndoReferenceShelfStepTests.makeWorkingFolder(at: root)
        try UndoReferenceShelfStepTests.writeShelfWithOneGroup(in: root)
        let trailFolder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-action-shelf-trail-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: trailFolder, withIntermediateDirectories: true)
        TemporaryFolders.removeWhenThisTestEnds(trailFolder)
        ActivityTrail.store = ProblemReportStore(folderURL: trailFolder)
        return root
    }

    /// The New Group step with the id the group was made with (eight
    /// random hexadecimal digits, `ReferenceShelf.newGroupID`) written as
    /// one fixed id, so the document is the same on every run.
    static func withFixedGroupID(_ step: Recorded, madeID: String) throws -> Recorded {
        let fixedID: String = "g-00000ae1"
        var files: [(path: String, before: Data?, after: Data?)] = []
        for file in step.files {
            var after: Data? = file.after
            if let data = file.after {
                after = Data(String(decoding: data, as: UTF8.self).replacingOccurrences(of: madeID, with: fixedID).utf8)
            }
            files.append((path: file.path, before: file.before, after: after))
        }
        var members: [(path: String, keyPath: [String], before: UndoJSON?, after: UndoJSON?)] = []
        for member in step.members {
            var after: UndoJSON? = member.after
            if let value = member.after {
                let data: Data = try JSONSerialization.data(withJSONObject: value.foundation(), options: [.fragmentsAllowed])
                let text: String = String(decoding: data, as: UTF8.self).replacingOccurrences(of: madeID, with: fixedID)
                let object: Any = try JSONSerialization.jsonObject(with: Data(text.utf8), options: [.fragmentsAllowed])
                after = try XCTUnwrap(UndoJSON.from(foundation: object))
            }
            members.append((path: member.path, keyPath: member.keyPath, before: member.before, after: after))
        }
        var fixed: Recorded = Recorded(
            name: step.name, action: step.action, madeBy: step.madeBy, files: files, recomputes: step.recomputes,
            moves: step.moves, opKinds: step.opKinds, phase: step.phase
        )
        fixed.members = members
        fixed.trees = step.trees
        fixed.folderMoves = step.folderMoves
        return fixed
    }

    static func shelfGroup(named name: String, in workspace: WorkspaceModel) throws -> ReferenceShelfGroup {
        for candidate in workspace.referenceShelfGroups() where candidate.title == name {
            return candidate
        }
        return try XCTUnwrap(nil as ReferenceShelfGroup?, "no group named \(name)")
    }

    static func shelfCourse(_ folder: String, in workspace: WorkspaceModel) throws -> Course {
        for candidate in workspace.courses where candidate.code == folder {
            return candidate
        }
        return try XCTUnwrap(nil as Course?, "the workspace did not load \(folder)")
    }
}
