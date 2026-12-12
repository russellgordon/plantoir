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
    /// course's placement), `removeReferenceGroup` (`groups` and the
    /// placement of the course it held) and `startReferenceGroupsAgain`
    /// (one `move` of a file that cannot be read).
    func recordTheReferenceShelfActions() async throws -> [Recorded] {
        var recorded: [Recorded] = []
        let groupName: String = UndoReferenceShelfStepTests.groupName
        let groupID: String = UndoReferenceShelfStepTests.groupID
        let folder: String = UndoReferenceShelfStepTests.firstFolder

        let newRoot: URL = try shelfRoot()
        let made: WorkspaceModel = UndoReferenceShelfStepTests.loadedWorkspace(at: newRoot)
        recorded.append(try await record("newReferenceGroup", root: newRoot) {
            XCTAssertNil(made.makeReferenceGroup(named: "Department shares"))
        })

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
        holding.placements = [folder: groupID]
        try ReferenceShelf.encoded(holding).write(to: UndoReferenceShelfStepTests.shelfURL(in: removeRoot))
        let removed: WorkspaceModel = UndoReferenceShelfStepTests.loadedWorkspace(at: removeRoot)
        recorded.append(try await record("removeReferenceGroup", root: removeRoot) {
            let group: ReferenceShelfGroup = try UndoActionStepsTests.shelfGroup(named: groupName, in: removed)
            removed.removeReferenceGroup(group)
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
