import AppKit
import XCTest
@testable import QuartzTeachers

/// Restore on a group in Archived (#1002, Russell's ruling 79): the group
/// and every course in it come back in ONE step, and one Undo puts all of it
/// back in Archived. Real folders, the list in a folder of its own, and
/// every course read again from disk.
@MainActor
final class RestoreGroupTests: XCTestCase {

    // MARK: - Stored properties

    /// The folder, the group and the list Remove Group's own tests use.
    let removal: RemoveGroupTests = RemoveGroupTests()

    // MARK: - Setting up

    override func setUp() async throws {
        try await removal.setUp()
    }

    override func tearDown() async throws {
        try await removal.tearDown()
    }

    // MARK: - Functions: helpers

    /// A window's model with the group in Archived.
    func workspaceWithTheGroupInArchived() async throws -> WorkspaceModel {
        let workspace: WorkspaceModel = removal.freshWorkspace()
        try await removal.removeTheGroup(in: workspace)
        XCTAssertNil(workspace.referenceGroupProblem?.sentence)
        return workspace
    }

    func archivedGroup(in workspace: WorkspaceModel) throws -> ArchivedGroup {
        return try XCTUnwrap(workspace.archivedGroup(withIdentifier: RemoveGroupTests.groupID), "the group is not in Archived")
    }

    /// Damages one course's archive, so it cannot be unpacked.
    func damageTheArchive(of code: String, in workspace: WorkspaceModel) throws {
        for item in workspace.archivedItems where item.courseCode == code {
            try Data("not a zip".utf8).write(to: item.fileURL)
        }
    }

    /// Every course byte for byte, and the shelf's file saying the same: the
    /// group is written after the groups already there, and the sidebar
    /// draws them A to Z wherever the file has them.
    func assertSameButForTheOrderOfTheGroups(_ now: [String: Data], _ then: [String: Data]) {
        var coursesNow: [String: Data] = now
        var coursesThen: [String: Data] = then
        let shelfNow: ReferenceShelf.Arrangement = arrangement(coursesNow.removeValue(forKey: "the shelf"))
        let shelfThen: ReferenceShelf.Arrangement = arrangement(coursesThen.removeValue(forKey: "the shelf"))
        removal.assertSame(coursesNow, coursesThen, "every byte of every course is back")
        XCTAssertEqual(shelfNow.placements, shelfThen.placements)
        XCTAssertEqual(shelfNow.archivedGroups, shelfThen.archivedGroups)
        XCTAssertEqual(shelfNow.groups.count, shelfThen.groups.count)
        for group in shelfThen.groups {
            XCTAssertEqual(shelfNow.group(withID: group.id), group)
        }
    }

    private func arrangement(_ data: Data?) -> ReferenceShelf.Arrangement {
        return ReferenceShelf.reading(data).arrangement
    }

    /// The folders of `courses` that are not courses: what a restore stages
    /// must be gone when it ends.
    func leftBehind() throws -> [String] {
        var found: [String] = []
        for name in try FileManager.default.contentsOfDirectory(atPath: removal.coursesURL.path) {
            if ReferenceStaging.isStagingName(name) {
                found.append(name)
            }
        }
        let restoring: URL = RestoreSwap.restoringFolder(removal.coursesURL)
        found.append(contentsOf: (try? FileManager.default.contentsOfDirectory(atPath: restoring.path)) ?? [])
        return found
    }

    // MARK: - Functions: tests, the row

    /// Archived shows the group holding its courses, and only while they are
    /// there: Undo of the removal takes the row away.
    func testARemovedGroupIsInArchivedHoldingItsCourses() async throws {
        let workspace: WorkspaceModel = try await workspaceWithTheGroupInArchived()
        let group: ArchivedGroup = try archivedGroup(in: workspace)
        XCTAssertEqual(workspace.archivedRows, [.group(group)])
        XCTAssertEqual(group.title, RemoveGroupTests.groupName)
        XCTAssertEqual(group.items.count, 2)

        let undone: UndoOutcome = await removal.move(.backward)
        XCTAssertEqual(undone, .undone(seq: 1))
        XCTAssertEqual(removal.freshWorkspace().archivedRows, [])
    }

    /// A course's own row is in the list only while its group is open, and
    /// the group's row whenever Archived is.
    func testTheRowsAreInTheListUnderOpenHeadingsOnly() async throws {
        let workspace: WorkspaceModel = try await workspaceWithTheGroupInArchived()
        let group: ArchivedGroup = try archivedGroup(in: workspace)
        workspace.isShowingArchived = true
        workspace.selection = .archivedGroup(group.id)
        XCTAssertTrue(workspace.selectedRowIsInTheList)
        workspace.selection = .archived(try XCTUnwrap(group.items.first).id)
        XCTAssertFalse(workspace.selectedRowIsInTheList, "the Delete key acts on a row in a folded group")
        workspace.expandedArchivedGroups = [group.id]
        XCTAssertTrue(workspace.selectedRowIsInTheList)
        workspace.isShowingArchived = false
        workspace.selection = .archivedGroup(group.id)
        XCTAssertFalse(workspace.selectedRowIsInTheList)
    }

    // MARK: - Functions: tests, the restore

    func testTheGroupComesBackInOneStepAndUndoAndRedoMoveAllOfIt() async throws {
        let before: [String: Data] = try removal.snapshot()
        let workspace: WorkspaceModel = try await workspaceWithTheGroupInArchived()
        let archived: [String: Data] = try removal.snapshot()

        await workspace.restoreArchivedGroup(try archivedGroup(in: workspace))

        XCTAssertNil(workspace.restoreProblem)
        let restored: [String: Data] = try removal.snapshot()
        assertSameButForTheOrderOfTheGroups(restored, before)
        XCTAssertEqual(try leftBehind(), [])
        let back: WorkspaceModel = removal.freshWorkspace()
        XCTAssertEqual(removal.courseCodes(in: back).count, 3)
        XCTAssertEqual(removal.archivedCodes(in: back), [])
        XCTAssertEqual(try removal.group(in: back).courses.count, 2)
        removal.assertIsLocked(RemoveGroupTests.firstFolder)
        removal.assertIsLocked(RemoveGroupTests.secondFolder)
        // The group is on screen, selected, as a restored course is.
        XCTAssertEqual(workspace.selectedReferenceGroup?.title, RemoveGroupTests.groupName)
        XCTAssertTrue(workspace.referenceGroupIsOpen(.made(RemoveGroupTests.groupID)))
        let records: [Int: UndoStepRecord] = try removal.journal().read().records
        XCTAssertEqual(records.count, 2, "one teacher action, one entry on the Undo list")
        let step: UndoStep = try XCTUnwrap(records[2]?.step)
        XCTAssertEqual(step.action?.key, "restoreFromArchive")
        XCTAssertNil(step.course)
        XCTAssertEqual(UndoMenuTitles.name(of: step, classNoun: .class), "Restore from Archive")

        let undone: UndoOutcome = await removal.move(.backward)
        XCTAssertEqual(undone, .undone(seq: 2))
        removal.assertSame(try removal.snapshot(), archived)
        let again: WorkspaceModel = removal.freshWorkspace()
        XCTAssertEqual(removal.courseCodes(in: again), [RemoveGroupTests.keptFolder])
        XCTAssertEqual(try archivedGroup(in: again).items.count, 2, "the group is in Archived again, holding both")

        let redone: UndoOutcome = await removal.move(.forward)
        XCTAssertEqual(redone, .redone(seq: 2))
        removal.assertSame(try removal.snapshot(), restored)
        XCTAssertEqual(try removal.group(in: removal.freshWorkspace()).courses.count, 2)
        removal.assertIsLocked(RemoveGroupTests.firstFolder)
        removal.assertIsLocked(RemoveGroupTests.secondFolder)
    }

    /// Each course's materials come back with it in the one step; those whose
    /// place is taken by something else go to a new folder, and the alert
    /// says so (#1257, ruling 378).
    func testTheMaterialsOfEveryCourseComeBack() async throws {
        let first: URL = removal.root.appendingPathComponent(RemoveGroupTests.firstFolder + " Materials")
        let second: URL = removal.root.appendingPathComponent(RemoveGroupTests.secondFolder + " Materials")
        let secondAgain: URL = removal.root.appendingPathComponent(RemoveGroupTests.secondFolder + " Materials 2")
        for folder in [first, second] {
            try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            try Data(folder.lastPathComponent.utf8).write(to: folder.appendingPathComponent("quiz.tex"))
        }
        let workspace: WorkspaceModel = try await workspaceWithTheGroupInArchived()
        for folder in [first, second] {
            XCTAssertTrue(FileManager.default.fileExists(atPath: folder.path), "Remove Group leaves them")
            try FileManager.default.removeItem(at: folder)
        }
        try Data("a file".utf8).write(to: second)

        await workspace.restoreArchivedGroup(try archivedGroup(in: workspace))

        XCTAssertNil(workspace.restoreProblem)
        for _ in 1...2 {
            XCTAssertEqual(try String(contentsOf: first.appendingPathComponent("quiz.tex"), encoding: .utf8), first.lastPathComponent)
            XCTAssertEqual(
                try String(contentsOf: secondAgain.appendingPathComponent("quiz.tex"), encoding: .utf8), second.lastPathComponent
            )
            XCTAssertEqual(try String(contentsOf: second, encoding: .utf8), "a file")
            let secondCourse: URL = removal.coursesURL.appendingPathComponent(RemoveGroupTests.secondFolder)
            XCTAssertEqual(MaterialsFolder.location(courseDirectory: secondCourse).path, secondAgain.path)
            let undone: UndoOutcome = await removal.move(.backward)
            XCTAssertEqual(undone, .undone(seq: 2))
            XCTAssertFalse(FileManager.default.fileExists(atPath: first.path))
            XCTAssertFalse(FileManager.default.fileExists(atPath: secondAgain.path))
            let redone: UndoOutcome = await removal.move(.forward)
            XCTAssertEqual(redone, .redone(seq: 2))
        }
        XCTAssertEqual(workspace.backupProblemTitle, RemoveGroupTests.groupName + " is restored.")
        XCTAssertEqual(workspace.setAsideFoldersShown.first?.lastPathComponent, secondAgain.lastPathComponent)
    }

    /// The folder of one is still there and holds less than its archive: that
    /// archive alone stays in Archived, and the alert says so (#1257).
    func testAnArchiveThatHoldsMoreMaterialsStays() async throws {
        let first: URL = removal.root.appendingPathComponent(RemoveGroupTests.firstFolder + " Materials")
        let second: URL = removal.root.appendingPathComponent(RemoveGroupTests.secondFolder + " Materials")
        for folder in [first, second] {
            try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            try Data("quiz".utf8).write(to: folder.appendingPathComponent("quiz.tex"))
        }
        let workspace: WorkspaceModel = try await workspaceWithTheGroupInArchived()
        try FileManager.default.removeItem(at: first.appendingPathComponent("quiz.tex"))

        await workspace.restoreArchivedGroup(try archivedGroup(in: workspace))

        XCTAssertNil(workspace.restoreProblem)
        XCTAssertEqual(removal.archivedCodes(in: removal.freshWorkspace()), [RemoveGroupTests.firstFolder])
        XCTAssertEqual(removal.courseCodes(in: removal.freshWorkspace()).count, 3)
        XCTAssertEqual(
            workspace.backupProblem,
            RestoreWholeCourseWording.materialsArchiveKept(course: RemoveGroupTests.firstFolder, folder: first.lastPathComponent)
        )
        let undone: UndoOutcome = await removal.move(.backward)
        XCTAssertEqual(undone, .undone(seq: 2))
        XCTAssertEqual(removal.archivedCodes(in: removal.freshWorkspace()).count, 2)
        let redone: UndoOutcome = await removal.move(.forward)
        XCTAssertEqual(redone, .redone(seq: 2))
    }

    /// An Undo takes both courses out, so it waits while either is at work.
    func testUndoWaitsWhileACourseOfTheGroupIsHeld() async throws {
        let workspace: WorkspaceModel = try await workspaceWithTheGroupInArchived()
        await workspace.restoreArchivedGroup(try archivedGroup(in: workspace))
        CourseActivity.beginCopy(folderPath: removal.root.path, courseCode: RemoveGroupTests.firstFolder)

        let refused: UndoOutcome = await removal.move(.backward)

        CourseActivity.endCopy(folderPath: removal.root.path, courseCode: RemoveGroupTests.firstFolder)
        XCTAssertEqual(refused, .anotherChangeIsUnderWay)
        XCTAssertEqual(removal.courseCodes(in: removal.freshWorkspace()).count, 3)
        let undone: UndoOutcome = await removal.move(.backward)
        XCTAssertEqual(undone, .undone(seq: 2))
    }

    /// One archive that cannot be opened: neither course comes back.
    func testAFailureOnOneArchiveLeavesEverythingAsItWas() async throws {
        let workspace: WorkspaceModel = try await workspaceWithTheGroupInArchived()
        let group: ArchivedGroup = try archivedGroup(in: workspace)
        // The LAST of them, so the first is already unpacked.
        let last: ArchivedItem = try XCTUnwrap(group.items.last)
        try damageTheArchive(of: last.courseCode, in: workspace)
        let archived: [String: Data] = try removal.snapshot()

        await workspace.restoreArchivedGroup(group)

        XCTAssertEqual(workspace.restoreProblem, CourseRestorer.Problem.backupWillNotUnpack.wordsForRestoreFromArchived)
        removal.assertSame(try removal.snapshot(), archived)
        XCTAssertEqual(try removal.journal().read().records.count, 1)
        XCTAssertEqual(try archivedGroup(in: removal.freshWorkspace()).items.count, 2)
        XCTAssertEqual(try leftBehind(), [])
        removal.assertNothingIsHeld("after the failure")
    }

    /// The Undo list held by another change: the sentence names the group.
    func testABusyListIsSaidWithTheGroupsName() async throws {
        let workspace: WorkspaceModel = try await workspaceWithTheGroupInArchived()
        let archived: [String: Data] = try removal.snapshot()
        let descriptor: Int32 = open(removal.journal().lockFileURL.path, O_RDWR | O_CREAT | O_CLOEXEC, 0o644)
        defer {
            close(descriptor)
        }
        XCTAssertEqual(flock(descriptor, LOCK_EX | LOCK_NB), 0, "the test holds the list's lock")

        await workspace.restoreArchivedGroup(try archivedGroup(in: workspace))

        XCTAssertEqual(
            workspace.restoreProblem,
            "From colleagues could not be restored because another change is still being made.\n\n"
                + "Wait a moment for it to finish, then try again."
        )
        removal.assertSame(try removal.snapshot(), archived)
        removal.assertNothingIsHeld("after the refusal")
    }

    /// Restore on the group is grey while one of its courses could not be
    /// restored, and while the groups cannot be changed; pressed all the
    /// same, it does nothing.
    func testRestoreWaitsForEveryCourseAndForGroupsThatCanBeChanged() async throws {
        let workspace: WorkspaceModel = try await workspaceWithTheGroupInArchived()
        let group: ArchivedGroup = try archivedGroup(in: workspace)
        workspace.selection = .archivedGroup(group.id)
        XCTAssertTrue(restoreIsLive(in: workspace))
        for code in [RemoveGroupTests.firstFolder, RemoveGroupTests.secondFolder] {
            CourseActivity.beginCopy(folderPath: removal.root.path, courseCode: code)
            XCTAssertFalse(restoreIsLive(in: workspace), code)
            await workspace.restoreArchivedGroup(group)
            CourseActivity.endCopy(folderPath: removal.root.path, courseCode: code)
        }
        XCTAssertEqual(removal.courseCodes(in: removal.freshWorkspace()), [RemoveGroupTests.keptFolder])
        XCTAssertTrue(restoreIsLive(in: workspace))

        workspace.referenceShelf = .newer(workspace.referenceShelf.arrangement)
        XCTAssertFalse(restoreIsLive(in: workspace), "a newer Plantoir arranged the groups")
    }

    /// Whether File ▸ Restore from Archive is live, by the menus' own rule.
    private func restoreIsLive(in workspace: WorkspaceModel) -> Bool {
        var situation: SubjectMenuRules.Situation = SubjectMenuRules.Situation()
        situation.hasFolder = true
        workspace.putTheSelectedArchivedGroup(into: &situation)
        XCTAssertEqual(situation.row, .archivedGroup)
        return SubjectMenuRules.enabledItems(situation).contains(.restoreFromArchive)
    }

    // MARK: - Functions: tests, the contract

    func testEveryRestoreCaseHolds() async throws {
        let cases: [[String: Any]] = try XCTUnwrap(try ArchivedShelfTests.archivedRules()["restoreCases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 3, "a case was added or lost; the README census counts them")
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let shelf: ReferenceShelfTests = ReferenceShelfTests()
            try shelf.prepareCoursesFolder()
            let previousList: URL? = UndoJournalLocation.folderOverride
            UndoJournalLocation.folderOverride = shelf.rootURL.appendingPathComponent("list")
            defer {
                UndoJournalLocation.folderOverride = previousList
                TemporaryFolders.unlockAndRemove(shelf.rootURL)
            }
            for entry in try ReferenceShelfTests.entries(testCase["courses"]) {
                try shelf.writeReferenceCourse(folder: entry.folderName, code: entry.displayCode, year: entry.schoolYear)
            }
            try shelf.writeShelfFile(testCase["file"])
            let root: URL = shelf.coursesDirectoryURL.deletingLastPathComponent()
            for launcher in ["preview.sh", "deploy.sh"] {
                try Data("#!/bin/bash\n".utf8).write(to: root.appendingPathComponent(launcher))
            }
            let workspace: WorkspaceModel = UndoReferenceShelfStepTests.loadedWorkspace(at: root)
            let removing: String = try XCTUnwrap(testCase["remove"] as? String)
            await workspace.removeReferenceGroup(
                try UndoActionStepsTests.shelfGroup(named: removing, in: workspace), runner: FakeLaunchControl()
            )
            for folder in try XCTUnwrap(testCase["restoredAlone"] as? [String]) {
                for item in workspace.archivedItems where item.courseCode == folder {
                    workspace.restore(item)
                }
            }
            for entry in try ReferenceShelfTests.entries(testCase["arrives"]) {
                try shelf.writeReferenceCourse(folder: entry.folderName, code: entry.displayCode, year: entry.schoolYear)
            }
            workspace.reloadCourses()
            guard case .group(let group) = workspace.archivedRows.first else {
                return XCTFail("\(name): the group is not in Archived")
            }

            await workspace.restoreArchivedGroup(group)

            XCTAssertNil(workspace.restoreProblem, name)
            XCTAssertEqual(workspace.archivedRows, [], name)
            var groupNames: [String] = []
            for made in workspace.referenceShelf.arrangement.groups {
                groupNames.append(made.name)
            }
            XCTAssertEqual(groupNames, testCase["expectGroupNames"] as? [String], name)
            XCTAssertEqual(workspace.referenceShelf.arrangement.group(withID: group.id)?.name, removing, name)
            var groups: [String: String] = [:]
            var shownAs: [String: String] = [:]
            for shown in workspace.referenceShelfGroups() {
                for course in shown.courses {
                    groups[course.code] = shown.title
                    shownAs[course.code] = course.displayCode
                }
            }
            XCTAssertEqual(groups, testCase["expectGroups"] as? [String: String], name)
            for (folder, expected) in testCase["expectShownAs"] as? [String: String] ?? [:] {
                XCTAssertEqual(shownAs[folder], expected, "\(name): \(folder)")
            }
        }
    }

    // MARK: - Functions: tests, the window

    /// The window's real sidebar: the group's row offers Restore and Delete 2
    /// Archives and nothing else, its triangle opens it on its courses, and Restore brings the
    /// group back.
    func testTheRealRowHoldsItsCoursesAndItsMenuRestoresThem() async throws {
        let workspace: WorkspaceModel = try XCTUnwrap(WorkspaceModel.windowModels.first, "the interface is not on screen")
        workspace.chooseWorkspace(at: removal.root)
        removeWhenTestEndsAfterTheWindowLetsGo(removal.root)
        let window: NSWindow = try XCTUnwrap(workspace.window)
        try await removal.removeTheGroup(in: workspace)
        workspace.isShowingArchived = true
        let group: ArchivedGroup = try archivedGroup(in: workspace)
        let rows: ReferenceGroupRowTests = ReferenceGroupRowTests()
        let list: NSOutlineView = try XCTUnwrap(ReferenceGroupRowTests.sidebar(in: window) as? NSOutlineView)
        try await rows.until("the group's row is drawn") {
            return ReferenceGroupRowTests.row(offering: "Restore", in: list, of: window) != nil
        }
        let index: Int = try XCTUnwrap(ReferenceGroupRowTests.row(offering: "Restore", in: list, of: window))
        let menu: NSMenu = try XCTUnwrap(ReferenceGroupRowTests.menu(ofRow: index, in: list, of: window))
        var titles: [String] = []
        for item in menu.items where !item.isSeparatorItem {
            titles.append(item.title)
        }
        XCTAssertEqual(titles, ["Restore", "Delete 2 Archives"], "a group's two commands")
        XCTAssertEqual(list.numberOfRows, index + 1, "its courses are drawn while it is folded")

        outlineOpens(list, row: index)
        try await rows.until("the group opens on its two courses") {
            return workspace.expandedArchivedGroups == [group.id] && list.numberOfRows == index + 3
        }
        let courseMenu: NSMenu = try XCTUnwrap(ReferenceGroupRowTests.menu(ofRow: index + 1, in: list, of: window))
        for title in ["Restore", "Show in Finder", "Delete Archive"] {
            XCTAssertGreaterThanOrEqual(courseMenu.indexOfItem(withTitle: title), 0, "a course in the group lacks \(title)")
        }

        list.selectRowIndexes(IndexSet(integer: index), byExtendingSelection: false)
        try await rows.until("the row's selection reaches the window") {
            return workspace.selection == .archivedGroup(group.id)
        }
        let restore: NSMenu = try XCTUnwrap(ReferenceGroupRowTests.menu(ofRow: index, in: list, of: window))
        restore.performActionForItem(at: 0)
        try await rows.until("the group is back on the shelf, selected") {
            return workspace.selectedReferenceGroup?.title == RemoveGroupTests.groupName && workspace.archivedRows.isEmpty
        }
    }

    /// A course INSIDE an archived group opens on its sections too (ruling
    /// 79; `theCoursesRow`): group, course and section, as on the shelf.
    func testACourseInTheGroupOpensOnItsSections() async throws {
        let workspace: WorkspaceModel = try XCTUnwrap(WorkspaceModel.windowModels.first, "the interface is not on screen")
        workspace.chooseWorkspace(at: removal.root)
        removeWhenTestEndsAfterTheWindowLetsGo(removal.root)
        let window: NSWindow = try XCTUnwrap(workspace.window)
        try await removal.removeTheGroup(in: workspace)
        workspace.isShowingArchived = true
        // The window is every test's: what is opened here is folded again.
        defer {
            workspace.expandedArchivedGroups = []
            workspace.expandedArchivedCourses = []
        }
        let group: ArchivedGroup = try archivedGroup(in: workspace)
        let course: ArchivedItem = try XCTUnwrap(group.items.first)
        let rows: ReferenceGroupRowTests = ReferenceGroupRowTests()
        let list: NSOutlineView = try XCTUnwrap(ReferenceGroupRowTests.sidebar(in: window) as? NSOutlineView)
        try await rows.until("the group's row is drawn") {
            return ReferenceGroupRowTests.row(offering: "Restore", in: list, of: window) != nil
        }
        let index: Int = try XCTUnwrap(ReferenceGroupRowTests.row(offering: "Restore", in: list, of: window))
        outlineOpens(list, row: index)
        try await rows.until("the group opens on its two courses") {
            return list.numberOfRows == index + 3
        }

        outlineOpens(list, row: index + 1)
        try await rows.until("the course opens on its one section") {
            return workspace.archivedCourseIsOpen(course) && list.numberOfRows == index + 4
        }
        XCTAssertEqual(workspace.archivedSectionNumbers(of: course), [1])
        list.selectRowIndexes(IndexSet(integer: index + 2), byExtendingSelection: false)
        try await rows.until("the section's row is selected") {
            return workspace.selection == .archivedSection(course.id, 1)
        }
        XCTAssertTrue(workspace.selectedRowIsInTheList)
        workspace.selection = nil
    }

    private func outlineOpens(_ outline: NSOutlineView, row: Int) {
        outline.expandItem(outline.item(atRow: row))
    }
}
