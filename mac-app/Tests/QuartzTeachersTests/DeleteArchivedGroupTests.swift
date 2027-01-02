import AppKit
import XCTest
@testable import QuartzTeachers

/// Delete on a group in Archived (#1002, Russell's ruling 269.2): every
/// archive in it goes to the Trash in ONE step with nothing asked, and one
/// Undo brings back the group with all of them. Real folders, the list in a
/// folder of its own and a fixture Trash: no test touches the real Trash.
@MainActor
final class DeleteArchivedGroupTests: XCTestCase {

    // MARK: - Stored properties

    /// The folder, the group and the list Remove Group's own tests use.
    let removal: RemoveGroupTests = RemoveGroupTests()

    // MARK: - Computed properties

    var trashFolder: URL {
        return removal.listFolder.appendingPathComponent("Trash", isDirectory: true)
    }

    // MARK: - Setting up

    override func setUp() async throws {
        try await removal.setUp()
        try FileManager.default.createDirectory(at: trashFolder, withIntermediateDirectories: true)
        UndoTrashLocation.override = UndoFixtureTrash(folder: trashFolder)
    }

    override func tearDown() async throws {
        UndoTrashLocation.override = nil
        try await removal.tearDown()
    }

    // MARK: - Functions: helpers

    /// A window's model with the group in Archived and its row selected.
    func workspaceWithTheGroupSelected() async throws -> WorkspaceModel {
        let workspace: WorkspaceModel = removal.freshWorkspace()
        try await removal.removeTheGroup(in: workspace)
        XCTAssertNil(workspace.referenceGroupProblem?.sentence)
        workspace.selection = .archivedGroup(RemoveGroupTests.groupID)
        return workspace
    }

    func group(in workspace: WorkspaceModel) throws -> ArchivedGroup {
        return try XCTUnwrap(workspace.archivedGroup(withIdentifier: RemoveGroupTests.groupID), "the group is not in Archived")
    }

    func names(of group: ArchivedGroup) -> [String] {
        var names: [String] = []
        for item in group.items {
            names.append(item.fileURL.lastPathComponent)
        }
        return names
    }

    /// Each archive's bytes, by its file name: two archived in the same
    /// second have no order of their own.
    func bytes(of group: ArchivedGroup) throws -> [String: Data] {
        var bytes: [String: Data] = [:]
        for item in group.items {
            bytes[item.fileURL.lastPathComponent] = try Data(contentsOf: item.fileURL)
        }
        return bytes
    }

    func areThere(_ group: ArchivedGroup) -> [Bool] {
        var found: [Bool] = []
        for item in group.items {
            found.append(FileManager.default.fileExists(atPath: item.fileURL.path))
        }
        return found
    }

    func inTheTrash() throws -> [String] {
        return try FileManager.default.contentsOfDirectory(atPath: trashFolder.path).sorted()
    }

    /// How many steps the list holds: Remove Group's own is always the first.
    func stepCount() throws -> Int {
        return try removal.journal().read().records.count
    }

    /// The trail's lines about an archive deleted, without their time stamps.
    func trailLines() -> [String] {
        var found: [String] = []
        for line in ActivityTrail.store.activityText(includingPrompts: true).components(separatedBy: "\n") {
            guard let range = line.range(of: " · ") else {
                continue
            }
            let what: String = String(line[range.upperBound...])
            if what.contains("the archive of ") {
                found.append(what)
            }
        }
        return found
    }

    static func deleteArchiveWords() throws -> [String: Any] {
        let url: URL = UndoDeleteBackupStepTests.repositoryRoot().appendingPathComponent("contracts/course-management.json")
        let object: Any = try JSONSerialization.jsonObject(with: try Data(contentsOf: url))
        let top: [String: Any] = try XCTUnwrap(object as? [String: Any])
        return try XCTUnwrap(top["deleteArchive"] as? [String: Any])
    }

    static func word(_ key: String) throws -> String {
        return try XCTUnwrap(try deleteArchiveWords()[key] as? String, key)
    }

    /// What the contract puts under the question about `subject`
    /// ("oneArchive"): the one reason a Mac has, then what will happen.
    static func underTheQuestion(about subject: String) throws -> String {
        let reasons: [String: Any] = try WorkLeaseLivenessTests.contract("course-management.json", ["deletingForGood", "reasons"])
        var macReasons: [String] = []
        for (key, value) in reasons {
            let reason: [String: Any] = try XCTUnwrap(value as? [String: Any], key)
            if reason["platform"] as? String == "mac" {
                macReasons.append(try XCTUnwrap(reason[subject] as? String, key))
            }
        }
        XCTAssertEqual(macReasons.count, 1, "a drive with no Trash is the one reason on a Mac")
        let words: [String: Any] = try WorkLeaseLivenessTests.contract("course-management.json", ["deletingForGood", subject])
        let then: String = try XCTUnwrap(words["then"] as? String)
        return try XCTUnwrap(macReasons.first) + "\n\n" + then
    }

    // MARK: - Functions: tests, the step

    func testTheGroupGoesInOneStepAndUndoAndRedoMoveAllOfIt() async throws {
        let workspace: WorkspaceModel = try await workspaceWithTheGroupSelected()
        let before: ArchivedGroup = try group(in: workspace)
        let bytesBefore: [String: Data] = try bytes(of: before)
        let shelfBefore: Data = try Data(contentsOf: removal.shelfURL)
        XCTAssertEqual(before.deleteCommand, "Delete 2 Archives")

        workspace.deleteArchivedGroup(before)

        XCTAssertNil(workspace.backupProblem)
        XCTAssertNil(workspace.archiveDeleteForGoodRequest, "nothing is asked")
        XCTAssertEqual(areThere(before), [false, false])
        XCTAssertEqual(try inTheTrash(), names(of: before).sorted(), "the archives are in the Trash, not deleted for good")
        XCTAssertEqual(workspace.archivedRows, [])
        XCTAssertNil(workspace.selection, "the page would say that a course was not found")
        XCTAssertEqual(try Data(contentsOf: removal.shelfURL), shelfBefore, "nothing is written in the shelf's file")
        XCTAssertEqual(try stepCount(), 2, "one teacher action, one entry on the Undo list")
        let step: UndoStep = try XCTUnwrap(try removal.journal().read().records[2]?.step)
        XCTAssertEqual(step.action?.key, "deleteArchive")
        XCTAssertNil(step.course, "the archives are of two courses")
        XCTAssertEqual(UndoMenuTitles.name(of: step, classNoun: .class), "Delete Archive")
        var kinds: [String] = []
        for op in step.ops {
            kinds.append(op.kind)
        }
        XCTAssertEqual(kinds, ["trash", "trash"])
        XCTAssertEqual(trailLines().count, 2, "one line for each archive")
        for line in trailLines() {
            XCTAssertTrue(line.hasPrefix("moved the archive of "), line)
        }

        let undone: UndoOutcome = await removal.move(.backward)
        XCTAssertEqual(undone, .undone(seq: 2))
        let back: ArchivedGroup = try group(in: removal.freshWorkspace())
        XCTAssertEqual(back.group, before.group)
        XCTAssertEqual(names(of: back).sorted(), names(of: before).sorted(), "one Undo brings back both archives")
        XCTAssertEqual(try bytes(of: back), bytesBefore)

        let redone: UndoOutcome = await removal.move(.forward)
        XCTAssertEqual(redone, .redone(seq: 2))
        XCTAssertEqual(areThere(before), [false, false])
        XCTAssertEqual(removal.freshWorkspace().archivedRows, [])
    }

    /// The next change to the groups takes the deleted group's entries out of
    /// the shelf's file, in its own step: two Undos bring the group back.
    func testTheGroupComesBackAfterAnotherGroupWasRenamedToo() async throws {
        let workspace: WorkspaceModel = try await workspaceWithTheGroupSelected()
        let before: ArchivedGroup = try group(in: workspace)
        workspace.deleteArchivedGroup(before)
        let kept: ReferenceShelfGroup = try UndoActionStepsTests.shelfGroup(named: "Kept", in: workspace)

        XCTAssertNil(workspace.renameReferenceGroup(kept, to: "Kept for next year"))

        XCTAssertEqual(removal.arrangement.archivedGroups.count, 0, "the change took the entries out, or this proves nothing")
        let renameUndone: UndoOutcome = await removal.move(.backward)
        XCTAssertEqual(renameUndone, .undone(seq: 3))
        XCTAssertEqual(removal.arrangement.archivedGroups.count, 2)
        let deleteUndone: UndoOutcome = await removal.move(.backward)
        XCTAssertEqual(deleteUndone, .undone(seq: 2))
        let again: WorkspaceModel = removal.freshWorkspace()
        let back: ArchivedGroup = try group(in: again)
        XCTAssertEqual(back.group, before.group)
        XCTAssertEqual(names(of: back).sorted(), names(of: before).sorted())
        XCTAssertNoThrow(try UndoActionStepsTests.shelfGroup(named: "Kept", in: again))
    }

    /// One archive that cannot be moved: the other goes, and the group stays
    /// with the one that is left.
    func testOneThatCannotBeMovedStaysInTheGroupAndIsSaid() async throws {
        let workspace: WorkspaceModel = try await workspaceWithTheGroupSelected()
        let before: ArchivedGroup = try group(in: workspace)
        let stuck: ArchivedItem = try XCTUnwrap(before.items.first)
        UndoTrashLocation.override = UndoOneFailingTrash(
            fixture: UndoFixtureTrash(folder: trashFolder), failing: stuck.fileURL.lastPathComponent,
            error: CocoaError(.fileWriteNoPermission)
        )

        workspace.deleteArchivedGroup(before)

        XCTAssertEqual(areThere(before), [true, false])
        let left: ArchivedGroup = try group(in: workspace)
        XCTAssertEqual(left.items, [stuck])
        XCTAssertEqual(left.deleteCommand, "Delete Archive")
        XCTAssertEqual(workspace.selection, .archivedGroup(before.id), "the group is still there, and selected")
        XCTAssertNil(workspace.archiveDeleteForGoodRequest)
        XCTAssertEqual(workspace.backupProblemTitle, try DeleteArchivedGroupTests.word("couldNotDeleteSeveralTitle"))
        XCTAssertEqual(
            workspace.backupProblem,
            try DeleteArchivedGroupTests.word("oneOfSeveralNotDeleted")
                .replacingOccurrences(of: "{reason}", with: CocoaError(.fileWriteNoPermission).localizedDescription)
        )
        let step: UndoStep = try XCTUnwrap(try removal.journal().read().records[2]?.step)
        XCTAssertEqual(step.ops.count, 1)
        XCTAssertEqual(trailLines().count, 1)
    }

    /// The step cannot be written down: both stay, and the sentence says so
    /// of both, naming the command as chosen.
    func testAStepThatCannotBeWrittenDownLeavesTheGroupAndSaysHowToRecover() async throws {
        let workspace: WorkspaceModel = try await workspaceWithTheGroupSelected()
        let before: ArchivedGroup = try group(in: workspace)
        let blocker: URL = removal.listFolder.appendingPathComponent("blocker")
        try Data("not a folder\n".utf8).write(to: blocker)
        UndoJournalLocation.folderOverride = blocker.appendingPathComponent("undo", isDirectory: true)

        workspace.deleteArchivedGroup(before)

        XCTAssertEqual(areThere(before), [true, true])
        XCTAssertEqual(try inTheTrash(), [])
        XCTAssertEqual(
            workspace.backupProblem,
            "2 archives could not be deleted: Another change was still being saved, "
                + "so the archives were left where they were. Try Delete 2 Archives again in a moment."
        )
        XCTAssertEqual(trailLines(), [])
    }

    // MARK: - Functions: tests, a drive with no Trash

    /// Asked once, before anything goes, with how many, the group's name and
    /// why Undo cannot bring them back; Delete then removes them all for good
    /// with no step.
    func testADriveWithNoTrashAsksOnceWithTheGroupsName() async throws {
        let workspace: WorkspaceModel = try await workspaceWithTheGroupSelected()
        let before: ArchivedGroup = try group(in: workspace)
        UndoTrashLocation.override = NoTrashAtAll()

        workspace.deleteArchivedGroup(before)

        XCTAssertEqual(areThere(before), [true, true], "nothing goes before the answer")
        XCTAssertNil(workspace.backupProblem, "the question, not a failure")
        let asked: ArchivesToDeleteForGood = try XCTUnwrap(workspace.archiveDeleteForGoodRequest)
        XCTAssertEqual(asked.items, before.items)
        XCTAssertEqual(
            asked.questionTitle,
            "Are you sure you want to delete the 2 archives in \u{201C}\(RemoveGroupTests.groupName)\u{201D}?"
        )
        XCTAssertEqual(
            asked.questionMessage,
            "This drive has no Trash, so Undo can\u{2019}t bring the archives back.\n\nThey will be deleted immediately."
        )

        workspace.deleteArchivesForGood(asked)

        XCTAssertEqual(areThere(before), [false, false])
        XCTAssertEqual(try inTheTrash(), [])
        XCTAssertEqual(try stepCount(), 1, "Undo cannot bring them back, so there is no step")
        XCTAssertNil(workspace.archiveDeleteForGoodRequest)
        XCTAssertNil(workspace.backupProblem)
        XCTAssertNil(workspace.selection)
        XCTAssertEqual(trailLines().count, 2)
        for line in trailLines() {
            XCTAssertTrue(line.hasPrefix("deleted the archive of "), line)
        }
    }

    // MARK: - Functions: tests, a group of one

    /// A group holding one archive is the delete of that archive, its
    /// question included.
    func testAGroupOfOneIsTheDeleteOfThatArchive() async throws {
        let workspace: WorkspaceModel = try await workspaceWithTheGroupSelected()
        workspace.deleteArchive(try XCTUnwrap(try group(in: workspace).items.first))
        let one: ArchivedGroup = try group(in: workspace)
        XCTAssertEqual(one.items.count, 1)
        XCTAssertEqual(one.deleteCommand, "Delete Archive")
        XCTAssertEqual(workspace.selection, .archivedGroup(one.id), "the group is still there")

        UndoTrashLocation.override = NoTrashAtAll()
        workspace.deleteArchivedGroup(one)
        let asked: ArchivesToDeleteForGood = try XCTUnwrap(workspace.archiveDeleteForGoodRequest)
        let fileName: String = try XCTUnwrap(one.items.first).fileURL.lastPathComponent
        XCTAssertEqual(asked.questionTitle, BackupDeleteWording.noTrashTitle(fileName: fileName), "its own name, not the group's")
        XCTAssertEqual(
            asked.questionMessage,
            "This drive has no Trash, so Undo can\u{2019}t bring the archive back.\n\nIt will be deleted immediately.",
            "one archive's words, not several's"
        )
        workspace.archiveDeleteForGoodRequest = nil

        UndoTrashLocation.override = UndoFixtureTrash(folder: trashFolder)
        workspace.deleteArchivedGroup(one)
        XCTAssertEqual(workspace.archivedRows, [])
        XCTAssertNil(workspace.selection)
        let undone: UndoOutcome = await removal.move(.backward)
        XCTAssertEqual(undone, .undone(seq: 3))
        XCTAssertEqual(try group(in: removal.freshWorkspace()), one)
    }

    // MARK: - Functions: tests, the words and the menus

    func testTheWordsAreTheContracts() throws {
        XCTAssertEqual(BackupDeleteWording.deleteArchivesCommand(count: 1), try DeleteArchivedGroupTests.word("title"))
        XCTAssertEqual(
            BackupDeleteWording.deleteArchivesCommand(count: 3),
            try DeleteArchivedGroupTests.word("titleSeveral").replacingOccurrences(of: "{count}", with: "3")
        )
        XCTAssertEqual(BackupProblemTitle.deletingArchives, try DeleteArchivedGroupTests.word("couldNotDeleteSeveralTitle"))
        XCTAssertEqual(
            BackupDeleteWording.archivesNotDeleted(count: 3, reason: "Why."),
            try DeleteArchivedGroupTests.word("severalNotDeleted")
                .replacingOccurrences(of: "{count}", with: "3").replacingOccurrences(of: "{reason}", with: "Why.")
        )
        XCTAssertEqual(
            BackupDeleteWording.archivesNotDeleted(count: 1, reason: "Why."),
            try DeleteArchivedGroupTests.word("oneOfSeveralNotDeleted").replacingOccurrences(of: "{reason}", with: "Why.")
        )
    }

    /// The question about several archives.
    func testTheQuestionAboutSeveralIsTheContracts() throws {
        let several: [String: Any] = try WorkLeaseLivenessTests.contract("course-management.json", ["deletingForGood", "severalArchives"])
        let title: String = try XCTUnwrap(several["title"] as? String)
        XCTAssertEqual(
            BackupDeleteWording.deleteSeveralArchivesTitle(count: 3, groupName: "Older"),
            title.replacingOccurrences(of: "{count}", with: "3").replacingOccurrences(of: "{group}", with: "Older")
        )
        XCTAssertEqual(BackupDeleteWording.noTrashForSeveralArchives, try DeleteArchivedGroupTests.underTheQuestion(about: "severalArchives"))
    }

    /// The question about one archive and the one about one backup (ruling
    /// 281.4): each its own words, the reason first.
    func testTheQuestionsAboutOneAreTheContracts() throws {
        XCTAssertEqual(BackupDeleteWording.noTrashForOneArchive, try DeleteArchivedGroupTests.underTheQuestion(about: "oneArchive"))
        XCTAssertEqual(BackupDeleteWording.noTrashForOneBackup, try DeleteArchivedGroupTests.underTheQuestion(about: "oneBackup"))
    }

    /// The alert shows the title and the message that the question holds.
    func testTheAlertShowsTheQuestionsOwnWords() throws {
        let app: URL = UndoDeleteBackupStepTests.repositoryRoot().appendingPathComponent("mac-app/QuartzTeachers")
        let sidebar: String = FolderRenameGreysRowMenuTests.withSpacesCollapsed(
            try String(contentsOf: app.appendingPathComponent("Views/SidebarView.swift"), encoding: .utf8)
        )
        XCTAssertTrue(sidebar.contains("workspace.archiveDeleteForGoodRequest?.questionTitle"))
        XCTAssertTrue(sidebar.contains("message: { asked in Text(asked.questionMessage) } .alertLook(.deleteAnArchiveForGood)"))
        XCTAssertTrue(sidebar.contains("message: { _ in Text(BackupDeleteWording.noTrashForOneBackup) } .alertLook(.deleteABackupForGood)"))
    }

    /// Delete does not wait while Restore does, as an archived course's does
    /// not; a drive that is not connected greys both.
    func testDeleteIsLiveWhileRestoreWaits() async throws {
        let workspace: WorkspaceModel = try await workspaceWithTheGroupSelected()
        CourseActivity.beginCopy(folderPath: removal.root.path, courseCode: RemoveGroupTests.firstFolder)
        var situation: SubjectMenuRules.Situation = SubjectMenuRules.Situation()
        situation.hasFolder = true
        workspace.putTheSelectedArchivedGroup(into: &situation)
        CourseActivity.endCopy(folderPath: removal.root.path, courseCode: RemoveGroupTests.firstFolder)
        let live: Set<SubjectMenuRules.Item> = SubjectMenuRules.enabledItems(situation)
        XCTAssertFalse(live.contains(.restoreFromArchive))
        XCTAssertTrue(live.contains(.deleteArchive))
        situation.folderIsAway = true
        XCTAssertFalse(SubjectMenuRules.enabledItems(situation).contains(.deleteArchive))
    }

    /// But it waits while one of the group's courses is being restored, which
    /// reads that course's archive (#1257).
    func testDeleteWaitsWhileACourseOfTheGroupIsBeingRestored() async throws {
        let workspace: WorkspaceModel = try await workspaceWithTheGroupSelected()
        var situation: SubjectMenuRules.Situation = SubjectMenuRules.Situation()
        situation.hasFolder = true
        CourseActivity.beginRestore(folderPath: removal.root.path, courseCode: RemoveGroupTests.firstFolder)
        workspace.putTheSelectedArchivedGroup(into: &situation)
        XCTAssertTrue(workspace.deleteArchivedGroupWaits(try group(in: workspace)))
        XCTAssertFalse(SubjectMenuRules.enabledItems(situation).contains(.deleteArchive))
        CourseActivity.endRestore(folderPath: removal.root.path, courseCode: RemoveGroupTests.firstFolder)
        workspace.putTheSelectedArchivedGroup(into: &situation)
        XCTAssertTrue(SubjectMenuRules.enabledItems(situation).contains(.deleteArchive))
    }

    /// The Course menu's one item is titled for the group, and the menu bar
    /// and the Delete key both reach the group's delete.
    func testTheCourseMenuNamesTheNumberAndRunsTheGroupsDelete() throws {
        let app: URL = UndoDeleteBackupStepTests.repositoryRoot().appendingPathComponent("mac-app/QuartzTeachers")
        let menus: String = FolderRenameGreysRowMenuTests.withSpacesCollapsed(
            try String(contentsOf: app.appendingPathComponent("App/SubjectMenus.swift"), encoding: .utf8)
        )
        XCTAssertTrue(menus.contains("item(deleteArchiveTitle, .deleteArchive, enabled)"))
        XCTAssertTrue(menus.contains("if let group = workspace?.selectedArchivedGroup { return group.deleteCommand }"))
        let sidebar: String = FolderRenameGreysRowMenuTests.withSpacesCollapsed(
            try String(contentsOf: app.appendingPathComponent("Views/SidebarView.swift"), encoding: .utf8)
        )
        XCTAssertTrue(sidebar.contains(
            "workspace.deleteArchive(archived) } else if let group = workspace.selectedArchivedGroup { workspace.deleteArchivedGroup(group) }"
        ))
    }

    // MARK: - Functions: tests, the window

    /// The window's real sidebar: the group's right-click menu deletes it at
    /// once, with no question on the window.
    func testTheRealRowsMenuDeletesTheGroupAndAsksNothing() async throws {
        let workspace: WorkspaceModel = try XCTUnwrap(WorkspaceModel.windowModels.first, "the interface is not on screen")
        workspace.chooseWorkspace(at: removal.root)
        removeWhenTestEndsAfterTheWindowLetsGo(removal.root)
        let window: NSWindow = try XCTUnwrap(workspace.window)
        try await removal.removeTheGroup(in: workspace)
        workspace.isShowingArchived = true
        let rows: ReferenceGroupRowTests = ReferenceGroupRowTests()
        let list: NSOutlineView = try XCTUnwrap(ReferenceGroupRowTests.sidebar(in: window) as? NSOutlineView)
        try await rows.until("the group's row is drawn") {
            return ReferenceGroupRowTests.row(offering: "Delete 2 Archives", in: list, of: window) != nil
        }
        let index: Int = try XCTUnwrap(ReferenceGroupRowTests.row(offering: "Delete 2 Archives", in: list, of: window))
        let menu: NSMenu = try XCTUnwrap(ReferenceGroupRowTests.menu(ofRow: index, in: list, of: window))

        menu.performActionForItem(at: menu.indexOfItem(withTitle: "Delete 2 Archives"))

        try await rows.until("the group has left Archived") {
            return workspace.archivedRows.isEmpty && workspace.selection == nil
        }
        XCTAssertNil(window.attachedSheet, "a question is on the window")
        XCTAssertEqual(try inTheTrash().count, 2)
        XCTAssertEqual(try stepCount(), 2)
    }

    /// The group's page has the two buttons an archived course's has.
    func testTheGroupsPageHasBothButtons() async throws {
        let workspace: WorkspaceModel = try await workspaceWithTheGroupSelected()
        let host: TableHost = TableHost(MainWindowView().environment(workspace), size: NSSize(width: 1000, height: 650))
        defer {
            host.close()
        }
        let title: String = "archived-group-\(UUID().uuidString)"
        host.window.title = title
        host.pump(0.4)
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(host.window)
        let page: AccessibilityTree = AccessibilityTree(ofWindowTitled: title)
        XCTAssertEqual(page.elements(identifiedAs: "restoreArchivedGroupButton").count, 1, page.described())
        let buttons = page.elements(identifiedAs: "deleteArchivedGroupButton")
        XCTAssertEqual(buttons.count, 1, page.described())
        XCTAssertEqual(buttons.first?.names.contains("Delete 2 Archives"), true, page.described())
    }
}

/// A drive with no Trash: every call fails as FileManager's does there.
nonisolated struct NoTrashAtAll: UndoTrashing {

    // MARK: - Functions

    func moveToTrash(_ url: URL) throws -> URL {
        throw CocoaError(.featureUnsupported)
    }
}
