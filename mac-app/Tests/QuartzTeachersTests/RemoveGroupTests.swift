import SwiftUI
import XCTest
@testable import QuartzTeachers

/// Remove Group (#1002): the group and every course in it go to Archived at
/// once, in ONE step, and one Undo brings all of it back. Real folders, the
/// list in a folder of its own, and every course read again from disk.
@MainActor
final class RemoveGroupTests: XCTestCase {

    // MARK: - Stored properties

    static let firstFolder: String = "ICS3U-2025"

    static let secondFolder: String = "ADA1O-REF"

    static let keptFolder: String = "ICS4U-2024"

    static let groupID: String = "g-3f9a1c2e"

    static let groupName: String = "From colleagues"

    var root: URL = FileManager.default.temporaryDirectory

    var listFolder: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore?

    // MARK: - Computed properties

    var coursesURL: URL {
        return root.appendingPathComponent("courses", isDirectory: true)
    }

    var shelfURL: URL {
        return UndoReferenceShelfStepTests.shelfURL(in: root)
    }

    var arrangement: ReferenceShelf.Arrangement {
        return ReferenceShelfStore.read(inCoursesDirectory: coursesURL).arrangement
    }

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        let unique: String = UUID().uuidString
        root = FileManager.default.temporaryDirectory.appendingPathComponent("remove-group-\(unique)", isDirectory: true)
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("remove-group-list-\(unique)", isDirectory: true)
        for folder in [RemoveGroupTests.firstFolder, RemoveGroupTests.secondFolder, RemoveGroupTests.keptFolder] {
            try ReferenceReplacerTests.writeCourse(at: self.folder(of: folder), reference: true, says: folder)
            ReferenceLock.lock(courseDirectory: self.folder(of: folder))
        }
        for launcher in ["preview.sh", "deploy.sh"] {
            try Data("#!/bin/bash\n".utf8).write(to: root.appendingPathComponent(launcher))
        }
        var filed: ReferenceShelf.Arrangement = ReferenceShelf.Arrangement()
        filed.groups = [
            ReferenceShelf.MadeGroup(id: RemoveGroupTests.groupID, name: RemoveGroupTests.groupName),
            ReferenceShelf.MadeGroup(id: "g-keep0001", name: "Kept"),
        ]
        filed.placements = [
            RemoveGroupTests.firstFolder: RemoveGroupTests.groupID,
            RemoveGroupTests.secondFolder: RemoveGroupTests.groupID,
            RemoveGroupTests.keptFolder: "g-keep0001",
        ]
        try FileManager.default.createDirectory(at: shelfURL.deletingLastPathComponent(), withIntermediateDirectories: true)
        try ReferenceShelf.encoded(filed).write(to: shelfURL)
        for name in ["LaunchAgents", "scheduled"] {
            try FileManager.default.createDirectory(at: listFolder.appendingPathComponent(name), withIntermediateDirectories: true)
        }
        ActivityTrail.store = ProblemReportStore(folderURL: listFolder.appendingPathComponent("trail"))
        UndoJournalLocation.folderOverride = listFolder.appendingPathComponent("list")
        BuildOutputLocation.buildsRootOverride = listFolder.appendingPathComponent("builds")
        ScheduledDeploy.launchAgentsDirectoryOverride = listFolder.appendingPathComponent("LaunchAgents")
        ScheduledDeploy.scheduledScriptsDirectoryOverride = listFolder.appendingPathComponent("scheduled")
        CourseActivity.reset()
        WorkLeaseRegistry.reconcile()
    }

    override func tearDown() async throws {
        UndoKillPoints.hook = nil
        CourseActivity.reset()
        WorkLeaseRegistry.reconcile()
        UndoJournalLocation.folderOverride = nil
        BuildOutputLocation.buildsRootOverride = nil
        ScheduledDeploy.launchAgentsDirectoryOverride = nil
        ScheduledDeploy.scheduledScriptsDirectoryOverride = nil
        if let previousTrail {
            ActivityTrail.store = previousTrail
        }
        TemporaryFolders.unlockAndRemove(root)
        try? FileManager.default.removeItem(at: listFolder)
    }

    // MARK: - Functions: helpers

    func folder(of code: String) -> URL {
        return coursesURL.appendingPathComponent(code, isDirectory: true)
    }

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder.appendingPathComponent("list"))
    }

    func resolve() -> @Sendable (UndoWorkingFolder) -> URL? {
        let workingRoot: URL = root
        return { _ in workingRoot }
    }

    /// A window's model that has just read the folder from disk.
    func freshWorkspace() -> WorkspaceModel {
        return UndoReferenceShelfStepTests.loadedWorkspace(at: root)
    }

    func group(in workspace: WorkspaceModel) throws -> ReferenceShelfGroup {
        return try UndoActionStepsTests.shelfGroup(named: RemoveGroupTests.groupName, in: workspace)
    }

    func courseCodes(in workspace: WorkspaceModel) -> [String] {
        var codes: [String] = []
        for course in workspace.courses {
            codes.append(course.code)
        }
        return codes.sorted()
    }

    func archivedCodes(in workspace: WorkspaceModel) -> [String] {
        var codes: [String] = []
        for item in workspace.archivedItems {
            codes.append(item.courseCode)
        }
        return codes.sorted()
    }

    func move(_ direction: UndoDirection) async -> UndoOutcome {
        return await UndoLeaseTaking.move(direction, in: journal(), resolveRoot: resolve(), places: UndoMemoryPlaces())
    }

    /// Every file of every course and the shelf's own, with its bytes.
    func snapshot() throws -> [String: Data] {
        // The shelf's file by what it says: an Undo writes each member back
        // and does not keep the spacing.
        let shelf: Any = try JSONSerialization.jsonObject(with: try Data(contentsOf: shelfURL))
        var files: [String: Data] = [
            "the shelf": try JSONSerialization.data(withJSONObject: shelf, options: [.sortedKeys]),
        ]
        for code in [RemoveGroupTests.firstFolder, RemoveGroupTests.secondFolder, RemoveGroupTests.keptFolder] {
            guard let paths = try? FileManager.default.subpathsOfDirectory(atPath: folder(of: code).path) else {
                continue
            }
            for path in paths {
                let url: URL = folder(of: code).appendingPathComponent(path)
                var isAFolder: ObjCBool = false
                _ = FileManager.default.fileExists(atPath: url.path, isDirectory: &isAFolder)
                if !isAFolder.boolValue && url.lastPathComponent != ".DS_Store" {
                    files[code + "/" + path] = try Data(contentsOf: url)
                }
            }
        }
        return files
    }

    /// Fails naming each file that differs, the shelf's text with it.
    func assertSame(_ now: [String: Data], _ then: [String: Data], _ message: String = "") {
        for name in Set(now.keys).union(then.keys).sorted() where now[name] != then[name] {
            XCTFail(
                "\(message) \(name): \(String(decoding: now[name] ?? Data(), as: UTF8.self)) "
                    + "is not \(String(decoding: then[name] ?? Data(), as: UTF8.self))"
            )
        }
    }

    func removeTheGroup(in workspace: WorkspaceModel) async throws {
        await workspace.removeReferenceGroup(try group(in: workspace), runner: FakeLaunchControl())
    }

    /// Waits until `condition` holds, or five seconds have passed.
    private func wait(until condition: () -> Bool) async throws -> Bool {
        let end: Date = Date(timeIntervalSinceNow: 5)
        while Date() < end {
            if condition() {
                return true
            }
            try await Task.sleep(for: .milliseconds(50))
        }
        return condition()
    }

    // MARK: - Functions: tests, the removal

    func testTheGroupAndItsCoursesGoToArchivedInOneStepAndUndoAndRedoMoveAllOfIt() async throws {
        let before: [String: Data] = try snapshot()
        let workspace: WorkspaceModel = freshWorkspace()

        try await removeTheGroup(in: workspace)

        XCTAssertNil(workspace.referenceGroupProblem?.sentence)
        let removed: WorkspaceModel = freshWorkspace()
        XCTAssertEqual(courseCodes(in: removed), [RemoveGroupTests.keptFolder])
        XCTAssertEqual(archivedCodes(in: removed), [RemoveGroupTests.secondFolder, RemoveGroupTests.firstFolder])
        XCTAssertNil(arrangement.group(withID: RemoveGroupTests.groupID))
        XCTAssertEqual(arrangement.placements, [RemoveGroupTests.keptFolder: "g-keep0001"])
        XCTAssertEqual(arrangement.archivedGroups.count, 2)
        for item in removed.archivedItems {
            XCTAssertEqual(
                arrangement.archivedGroups[item.fileURL.lastPathComponent],
                ReferenceShelf.MadeGroup(id: RemoveGroupTests.groupID, name: RemoveGroupTests.groupName)
            )
        }
        let records = try journal().read().records
        XCTAssertEqual(records.count, 1, "one teacher action, one entry on the Undo list")
        XCTAssertEqual(records[1]?.step.action?.key, "removeReferenceGroup")
        let after: [String: Data] = try snapshot()

        let undone: UndoOutcome = await move(.backward)
        XCTAssertEqual(undone, .undone(seq: 1))
        assertSame(try snapshot(), before, "every byte is back, the shelf's file with it")
        let back: WorkspaceModel = freshWorkspace()
        XCTAssertEqual(courseCodes(in: back).count, 3)
        XCTAssertEqual(archivedCodes(in: back), [])
        XCTAssertEqual(try group(in: back).courses.count, 2)

        let redone: UndoOutcome = await move(.forward)
        XCTAssertEqual(redone, .redone(seq: 1))
        assertSame(try snapshot(), after)
        let again: WorkspaceModel = freshWorkspace()
        XCTAssertEqual(courseCodes(in: again), [RemoveGroupTests.keptFolder])
        XCTAssertEqual(archivedCodes(in: again), [RemoveGroupTests.secondFolder, RemoveGroupTests.firstFolder])
    }

    func testAFailureOnTheSecondArchiveLeavesEverythingAsItWas() async throws {
        let workspace: WorkspaceModel = freshWorkspace()
        // ADA1O-REF comes first in the list, so ICS3U-2025 is the second.
        XCTAssertEqual(try group(in: workspace).courses.first?.code, RemoveGroupTests.secondFolder)
        let pageURL: URL = folder(of: RemoveGroupTests.firstFolder).appendingPathComponent("section1/index.md")
        let before: [String: Data] = try snapshot()
        ReferenceLock.clearLock(at: folder(of: RemoveGroupTests.firstFolder))
        try FileManager.default.setAttributes([.posixPermissions: 0], ofItemAtPath: pageURL.path)

        try await removeTheGroup(in: workspace)

        ReferenceLock.clearLock(at: folder(of: RemoveGroupTests.firstFolder))
        try FileManager.default.setAttributes([.posixPermissions: 0o644], ofItemAtPath: pageURL.path)
        XCTAssertNotNil(workspace.referenceGroupProblem, "the teacher is told")
        assertSame(try snapshot(), before)
        XCTAssertEqual(archivedCodes(in: freshWorkspace()), [], "no archive is left behind")
        XCTAssertEqual(try journal().read().records.count, 0)
    }

    func testKilledPartWayTheNextLaunchPutsItAllBack() async throws {
        let before: [String: Data] = try snapshot()
        let workspace: WorkspaceModel = freshWorkspace()
        let firstPath: String = folder(of: RemoveGroupTests.firstFolder).path
        let secondPath: String = folder(of: RemoveGroupTests.secondFolder).path
        UndoKillPoints.hook = { point in
            if case .beforeSwap = point {
                let firstIsThere: Bool = FileManager.default.fileExists(atPath: firstPath)
                return firstIsThere != FileManager.default.fileExists(atPath: secondPath)
            }
            return false
        }
        try await removeTheGroup(in: workspace)
        UndoKillPoints.hook = nil
        XCTAssertNotEqual(
            FileManager.default.fileExists(atPath: firstPath), FileManager.default.fileExists(atPath: secondPath),
            "the step was not stopped between the two courses"
        )

        let nextLaunch: UndoJournal = UndoJournal(
            folderURL: listFolder.appendingPathComponent("list"), processIsAlive: { _ in false }
        )
        await UndoRecoveryLeases.recoverHolding(nextLaunch, resolveRoot: resolve(), places: UndoMemoryPlaces())

        assertSame(try snapshot(), before)
        let back: WorkspaceModel = freshWorkspace()
        XCTAssertEqual(courseCodes(in: back).count, 3)
        XCTAssertEqual(archivedCodes(in: back), [])
    }

    func testRestoringACourseTakesItsEntryOutAndItsUndoPutsItBack() async throws {
        let workspace: WorkspaceModel = freshWorkspace()
        try await removeTheGroup(in: workspace)
        var restoring: ArchivedItem?
        for item in workspace.archivedItems where item.courseCode == RemoveGroupTests.firstFolder {
            restoring = item
        }
        let item: ArchivedItem = try XCTUnwrap(restoring)

        try CourseRestorer.restore(item, coursesDirectoryURL: coursesURL, courses: workspace.courses)

        XCTAssertNil(arrangement.archivedGroups[item.fileURL.lastPathComponent])
        XCTAssertEqual(arrangement.archivedGroups.count, 1, "the other course's entry stays")
        XCTAssertNil(arrangement.placements[RemoveGroupTests.firstFolder], "it comes back to its school year")
        let undone: UndoOutcome = await move(.backward)
        XCTAssertEqual(undone, .undone(seq: 2))
        XCTAssertEqual(arrangement.archivedGroups.count, 2)
    }

    func testAnEntryWhoseArchiveIsGoneGoesWithTheNextChange() async throws {
        let workspace: WorkspaceModel = freshWorkspace()
        try await removeTheGroup(in: workspace)
        let gone: ArchivedItem = try XCTUnwrap(workspace.archivedItems.first)
        try FileManager.default.removeItem(at: gone.fileURL)

        XCTAssertNil(workspace.makeReferenceGroup(named: "Department shares"))

        XCTAssertEqual(arrangement.archivedGroups.count, 1)
        XCTAssertNil(arrangement.archivedGroups[gone.fileURL.lastPathComponent])
    }

    func testStartTheGroupsAgainAsksNothingAndOneUndoTakesItBack() async throws {
        let unreadable: Data = Data("{\n  \"version\": 1,\n  \"groups\": [".utf8)
        try unreadable.write(to: shelfURL)
        let workspace: WorkspaceModel = freshWorkspace()

        workspace.startReferenceGroupsAgain()

        XCTAssertNil(workspace.referenceGroupProblem)
        XCTAssertFalse(FileManager.default.fileExists(atPath: shelfURL.path))
        XCTAssertEqual(try journal().read().records.count, 1)
        let undone: UndoOutcome = await move(.backward)
        XCTAssertEqual(undone, .undone(seq: 1))
        XCTAssertEqual(try Data(contentsOf: shelfURL), unreadable)
    }

    // MARK: - Functions: tests, greyed beforehand

    func testRemoveGroupIsGreyedWhileACourseOfItIsBusyOrOpenInObsidian() throws {
        let workspace: WorkspaceModel = freshWorkspace()
        let made: ReferenceShelfGroup = try group(in: workspace)
        workspace.vaultsLastSeenOpen = []
        XCTAssertTrue(workspace.mayRemoveReferenceGroup(made))

        let workingFolderPath: String = try XCTUnwrap(workspace.workspaceURL).path
        CourseActivity.beginCopy(folderPath: workingFolderPath, courseCode: RemoveGroupTests.secondFolder)
        XCTAssertFalse(workspace.mayRemoveReferenceGroup(made), "being copied")
        CourseActivity.endCopy(folderPath: workingFolderPath, courseCode: RemoveGroupTests.secondFolder)
        XCTAssertTrue(workspace.mayRemoveReferenceGroup(made))

        // The folders as the window's own courses name them.
        var paths: [String: String] = [:]
        for course in workspace.courses {
            paths[course.code] = course.directoryURL.path
        }
        workspace.vaultsLastSeenOpen = [try XCTUnwrap(paths[RemoveGroupTests.keptFolder])]
        XCTAssertTrue(workspace.mayRemoveReferenceGroup(made), "a course outside the group")
        workspace.vaultsLastSeenOpen = [try XCTUnwrap(paths[RemoveGroupTests.secondFolder])]
        XCTAssertFalse(workspace.mayRemoveReferenceGroup(made), "open in Obsidian")
    }

    func testRedoRemoveGroupIsGreyedWhileACourseOfItIsOpenInObsidian() async throws {
        try await removeTheGroup(in: freshWorkspace())
        let undone: UndoOutcome = await move(.backward)
        XCTAssertEqual(undone, .undone(seq: 1))
        let rootPath: String = root.path
        let menuState: UndoMenuState = UndoMenuState(
            journal: journal(),
            frontWindow: { return UndoMenuFront(workingFolderPath: rootPath, courseCode: nil) },
            resolveRoot: resolve()
        )
        await menuState.refresh()
        let model: EditUndoCommandsModel = EditUndoCommandsModel(
            menuState: menuState,
            focus: { return EditUndoFocus.nothing },
            move: { (_: UndoDirection, _: UndoJudgedStep, _: UndoJournal) async -> UndoOutcome in
                return UndoOutcome.notAvailable
            },
            typing: { (_: UndoDirection) in },
            showCourse: { (_: String?, _: String?, _: WorkspaceModel?) in },
            say: { (_: String) in }
        )
        model.openVaultPaths = { return [] }
        XCTAssertEqual(model.item(.forward).title, "Redo Remove Group")
        XCTAssertTrue(model.item(.forward).isEnabled)

        let openVault: String = folder(of: RemoveGroupTests.secondFolder).path
        model.openVaultPaths = { return [openVault] }
        XCTAssertEqual(model.item(.forward).title, "Redo Remove Group")
        XCTAssertFalse(model.item(.forward).isEnabled)
    }

    // MARK: - Functions: tests, in the window

    /// The group's row right-clicked in the real sidebar, and the menu's own
    /// Remove Group chosen: nothing is asked, and all of it is in Archived.
    func testTheRowsMenuItemRemovesTheGroupAtOnceAndAsksNothing() async throws {
        let workspace: WorkspaceModel = try XCTUnwrap(
            WorkspaceModel.windowModels.first, "No window model registered; the interface is not on screen"
        )
        workspace.chooseWorkspace(at: root)
        removeWhenTestEndsAfterTheWindowLetsGo(root)
        workspace.isShowingReferenceCourses = true
        let window: NSWindow = try XCTUnwrap(workspace.window)

        var chosenFrom: NSMenu?
        let found: Bool = try await wait {
            chosenFrom = RemoveGroupTests.rowMenu(holding: "Remove Group", in: window)
            return chosenFrom != nil
        }
        XCTAssertTrue(found, "no row of the sidebar offers Remove Group")
        let menu: NSMenu = try XCTUnwrap(chosenFrom)
        menu.performActionForItem(at: menu.indexOfItem(withTitle: "Remove Group"))

        let gone: Bool = try await wait {
            return courseCodes(in: workspace) == [RemoveGroupTests.keptFolder]
        }
        XCTAssertTrue(gone, "Remove Group must take its courses at once: \(courseCodes(in: workspace))")
        XCTAssertNil(window.attachedSheet, "a question is on the window")
        XCTAssertEqual(archivedCodes(in: workspace), [RemoveGroupTests.secondFolder, RemoveGroupTests.firstFolder])
        XCTAssertEqual(try journal().read().records.count, 1)
    }

    /// The menu a right-click on a row of the window's sidebar opens, for
    /// the first row whose menu can choose `title`.
    static func rowMenu(holding title: String, in window: NSWindow) -> NSMenu? {
        var waiting: [NSView] = []
        if let contentView = window.contentView {
            waiting.append(contentView)
        }
        while !waiting.isEmpty {
            let view: NSView = waiting.removeFirst()
            if let table = view as? NSTableView {
                for row in 0..<table.numberOfRows {
                    let rowRect: NSRect = table.rect(ofRow: row)
                    let place: NSPoint = table.convert(NSPoint(x: rowRect.midX, y: rowRect.midY), to: nil)
                    guard let click = NSEvent.mouseEvent(
                        with: .rightMouseDown, location: place, modifierFlags: [], timestamp: 0,
                        windowNumber: window.windowNumber, context: nil, eventNumber: 0, clickCount: 1, pressure: 1
                    ), let menu = table.menu(for: click) else {
                        continue
                    }
                    menu.update()
                    let index: Int = menu.indexOfItem(withTitle: title)
                    if index >= 0 && menu.item(at: index)?.isEnabled == true {
                        return menu
                    }
                }
            }
            waiting.append(contentsOf: view.subviews)
        }
        return nil
    }
}
