import SwiftUI
import XCTest
@testable import QuartzTeachers

/// A right-click menu leaves out what cannot be used now, with its divider,
/// and gives no reason (#1014; the HIG's context menus: "Hide unavailable
/// menu items, don't dim them"). The menu bar goes on dimming. The menus are
/// the ones the window's real sidebar opens.
@MainActor
final class RowMenusLeaveOutTests: XCTestCase {

    // MARK: - Stored properties

    static let courseFolder: String = "ICS3U"

    static let waitingItems: [String] = ["Rename", "Add Section…", ReferenceWording.keepACopyMenuItem]

    static let referenceFolder: String = "ICS4U-2024"

    /// The assistant's four functions, as a section's row names them.
    static let functionItems: [String] = [
        "Publish Pages…", "Hide Pages…",
        SectionMenu.title(for: .publishClassForADate, noun: .class) ?? "",
        SectionMenu.title(for: .addClass, noun: .class) ?? "",
    ]

    static let copiedItems: [String] = ["Back Up Now", "Remove Course"]

    var root: URL = FileManager.default.temporaryDirectory

    var listFolder: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore?

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        let unique: String = UUID().uuidString
        root = FileManager.default.temporaryDirectory.appendingPathComponent("row-menus-\(unique)", isDirectory: true)
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("row-menus-list-\(unique)", isDirectory: true)
        try ReferenceReplacerTests.writeCourse(
            at: root.appendingPathComponent("courses").appendingPathComponent(RowMenusLeaveOutTests.courseFolder),
            reference: false, says: "a page"
        )
        try ReferenceReplacerTests.writeCourse(
            at: root.appendingPathComponent("courses").appendingPathComponent(RowMenusLeaveOutTests.referenceFolder),
            reference: true, says: "a page"
        )
        for launcher in ["preview.sh", "deploy.sh"] {
            try Data("#!/bin/bash\n".utf8).write(to: root.appendingPathComponent(launcher))
        }
        try FileManager.default.createDirectory(at: listFolder, withIntermediateDirectories: true)
        ActivityTrail.store = ProblemReportStore(folderURL: listFolder.appendingPathComponent("trail"))
        UndoJournalLocation.folderOverride = listFolder.appendingPathComponent("list")
        CourseActivity.reset()
        WorkLeaseRegistry.reconcile()
    }

    override func tearDown() async throws {
        CourseActivity.reset()
        WorkLeaseRegistry.reconcile()
        UndoJournalLocation.folderOverride = nil
        if let previousTrail {
            ActivityTrail.store = previousTrail
        }
        try? FileManager.default.removeItem(at: listFolder)
    }

    // MARK: - Functions: tests

    /// While a deploy of it runs, Rename, Add Section… and Keep a Copy
    /// for Reference… are not in the course's menu; the rest is, and nothing
    /// is dimmed. MUST FAIL with any of them drawn `.disabled`.
    func testACoursesMenuLeavesOutWhatWaitsForADeploy() async throws {
        let window: NSWindow = try openTheFolder()
        let path: String = try XCTUnwrap(WorkspaceModel.windowModels.first?.workspaceURL).path
        try await expectCourseMenu(in: window, holds: RowMenusLeaveOutTests.waitingItems + RowMenusLeaveOutTests.copiedItems, lacks: [])

        CourseActivity.beginPublish(folderPath: path, courseCode: RowMenusLeaveOutTests.courseFolder, sectionNumber: 1)
        try await expectCourseMenu(in: window, holds: RowMenusLeaveOutTests.copiedItems, lacks: RowMenusLeaveOutTests.waitingItems)

        CourseActivity.endPublish(folderPath: path, courseCode: RowMenusLeaveOutTests.courseFolder, sectionNumber: 1)
        try await expectCourseMenu(in: window, holds: RowMenusLeaveOutTests.waitingItems + RowMenusLeaveOutTests.copiedItems, lacks: [])
    }

    /// While the course is being zipped, Back Up Now and Remove Course are
    /// not in its menu, and no divider is left at its end.
    func testACoursesMenuLeavesOutBackUpAndRemoveWhileItIsCopied() async throws {
        let window: NSWindow = try openTheFolder()
        let path: String = try XCTUnwrap(WorkspaceModel.windowModels.first?.workspaceURL).path
        CourseActivity.beginCopy(folderPath: path, courseCode: RowMenusLeaveOutTests.courseFolder)
        try await expectCourseMenu(in: window, holds: [], lacks: RowMenusLeaveOutTests.copiedItems)
    }

    /// While its materials are on a drive that is not connected, the same two
    /// are not in its menu (#1257, ruling 384).
    func testACoursesMenuLeavesOutBackUpAndRemoveWhileItsMaterialsAreAway() async throws {
        let window: NSWindow = try openTheFolder()
        let workspace: WorkspaceModel = try XCTUnwrap(WorkspaceModel.windowModels.first)
        let looks: MaterialsLooks = workspace.materialsLooks
        defer { workspace.materialsLooks = looks }
        try await expectCourseMenu(in: window, holds: RowMenusLeaveOutTests.copiedItems, lacks: [])
        workspace.materialsLooks = MaterialsLooks(holdOnDisk: { _ in return .driveIsNotConnected })
        workspace.reloadCourses()
        try await expectCourseMenu(in: window, holds: [], lacks: RowMenusLeaveOutTests.copiedItems)
    }

    /// Revise With goes from a row's menu only when every assistant this Mac
    /// has must wait: it would then hold only Set Up an Assistant….
    func testReviseWithGoesOnlyWhenEveryAssistantMustWait() {
        XCTAssertTrue(SidebarView.reviseWithIsOffered(installed: [], waiting: []), "none set up: the way to set one up")
        XCTAssertTrue(SidebarView.reviseWithIsOffered(installed: [.claude, .codex], waiting: []))
        XCTAssertTrue(SidebarView.reviseWithIsOffered(installed: [.claude, .localAssistant], waiting: [.localAssistant]))
        XCTAssertFalse(SidebarView.reviseWithIsOffered(installed: [.claude, .localAssistant], waiting: [.claude, .localAssistant]))
        XCTAssertFalse(SidebarView.reviseWithIsOffered(installed: [.codex], waiting: [.codex]))
    }

    /// A section's menu leaves out the assistant's four functions, and Get
    /// Ready, with their divider, while each thing that would make a press of
    /// one only beep is under way, and has them back when it ends. MUST FAIL
    /// with the four drawn whatever is under way, or dimmed.
    func testASectionsMenuLeavesOutTheFunctionsThatCannotRun() async throws {
        let window: NSWindow = try openTheFolder()
        let workspace: WorkspaceModel = try XCTUnwrap(WorkspaceModel.windowModels.first)
        workspace.expandedCourseCodes.insert(RowMenusLeaveOutTests.courseFolder)
        let path: String = try XCTUnwrap(workspace.workspaceURL).path
        let code: String = RowMenusLeaveOutTests.courseFolder
        let waiting: [String] = RowMenusLeaveOutTests.functionItems + [StartOfYearWording.menuItem]

        func expectAll(_ name: String) async throws {
            try await expectMenu(holding: "Schedule Deploy…", in: window, holds: waiting, lacks: [], name)
        }
        func expectNone(_ name: String) async throws {
            try await expectMenu(holding: "Schedule Deploy…", in: window, holds: [], lacks: waiting, name)
        }

        try await expectAll("nothing under way")
        CourseActivity.beginPublish(folderPath: path, courseCode: code, sectionNumber: 1)
        try await expectNone("a deploy")
        CourseActivity.endPublish(folderPath: path, courseCode: code, sectionNumber: 1)
        try await expectAll("the deploy has ended")

        // A copy writes nothing to the pages, so Get Ready stays.
        CourseActivity.beginCopy(folderPath: path, courseCode: code)
        try await expectMenu(
            holding: "Schedule Deploy…", in: window, holds: [], lacks: RowMenusLeaveOutTests.functionItems, "a copy being zipped"
        )
        CourseActivity.endCopy(folderPath: path, courseCode: code)

        let rename = try XCTUnwrap(CourseActivity.beginFolderRename(folderPath: path, courseCode: code))
        try await expectNone("a folder's rename")
        CourseActivity.endFolderRename(rename)

        CourseActivity.beginRestore(folderPath: path, courseCode: code)
        try await expectNone("a restore")
        CourseActivity.endRestore(folderPath: path, courseCode: code)

        let undo: UndoStepLease = UndoStepLease(folderPath: FolderIdentity.canonicalPath(path), courseCode: code, section: 1)
        CourseActivity.beginUndoMove(undo)
        try await expectNone("an Undo of the section")
        CourseActivity.endUndoMove(undo)
        try await expectAll("nothing again")
    }

    /// What a row's right-click menu leaves out, the menu bar dims, through
    /// each thing that can hold a course. The menu bar's situation is filled
    /// as the sidebar fills it. MUST FAIL with an Undo, a restore, a Rename
    /// Course or a rename of the Unit word left out of it.
    func testTheMenuBarDimsWhatTheRightClickMenuLeavesOut() async throws {
        _ = try openTheFolder()
        let workspace: WorkspaceModel = try XCTUnwrap(WorkspaceModel.windowModels.first)
        let path: String = try XCTUnwrap(workspace.workspaceURL).path
        let code: String = RowMenusLeaveOutTests.courseFolder

        func check(_ name: String, functionsWait: Bool, copyingWaits: Bool) {
            XCTAssertEqual(workspace.sectionFunctionsWait(code, section: 1), functionsWait, "the row, " + name)
            XCTAssertEqual(workspace.copyOrRemovalWaits(code), copyingWaits, "the row, " + name)
            var situation: SubjectMenuRules.Situation = SubjectMenuRules.Situation()
            workspace.putTheHolds(of: code, into: &situation)
            situation.deploying = CourseActivity.courseIsBeingDeployed(folderPath: path, courseCode: code)
            situation.row = .section
            let functions: [SubjectMenuRules.Item] = [
                .publishPages, .hidePages, .publishClassForADate, .addClass,
                .reDateClasses, .makeRoomForClasses, .classDates, .rollOverToANewYear,
            ]
            let onASection: Set<SubjectMenuRules.Item> = SubjectMenuRules.enabledItems(situation)
            for item in functions {
                XCTAssertEqual(onASection.contains(item), !functionsWait, "Section ▸ \(item.rawValue), " + name)
            }
            XCTAssertEqual(onASection.contains(.removeSection), !copyingWaits, "Remove Section, " + name)
            situation.row = .course
            let onACourse: Set<SubjectMenuRules.Item> = SubjectMenuRules.enabledItems(situation)
            XCTAssertEqual(onACourse.contains(.backUpNow), !copyingWaits, "Back Up Now, " + name)
            XCTAssertEqual(onACourse.contains(.removeCourse), !copyingWaits, "Remove Course, " + name)
        }

        check("nothing under way", functionsWait: false, copyingWaits: false)
        CourseActivity.beginPublish(folderPath: path, courseCode: code, sectionNumber: 2)
        check("a deploy", functionsWait: true, copyingWaits: false)
        CourseActivity.endPublish(folderPath: path, courseCode: code, sectionNumber: 2)
        CourseActivity.beginCopy(folderPath: path, courseCode: code)
        check("a copy being zipped", functionsWait: true, copyingWaits: true)
        CourseActivity.endCopy(folderPath: path, courseCode: code)
        for section in [1, 2] {
            let undo: UndoStepLease = UndoStepLease(
                folderPath: FolderIdentity.canonicalPath(path), courseCode: code, section: section
            )
            CourseActivity.beginUndoMove(undo)
            check("an Undo of Section \(section)", functionsWait: true, copyingWaits: true)
            CourseActivity.endUndoMove(undo)
        }
        CourseActivity.beginRestore(folderPath: path, courseCode: code)
        check("a restore", functionsWait: true, copyingWaits: false)
        CourseActivity.endRestore(folderPath: path, courseCode: code)
        let word = try XCTUnwrap(CourseActivity.beginUnitWordRename(folderPath: path, courseCode: code))
        check("a rename of the Unit word", functionsWait: true, copyingWaits: false)
        CourseActivity.endUnitWordRename(word)
        let course = try XCTUnwrap(CourseActivity.beginCourseRename(folderPath: path, from: code, to: "ICS4U"))
        check("a Rename Course", functionsWait: true, copyingWaits: false)
        CourseActivity.endFolderRename(course)
        let folder = try XCTUnwrap(CourseActivity.beginFolderRename(folderPath: path, courseCode: code))
        // Ruling 209.18: all eight are grey until the rename has finished.
        check("a Rename Folder", functionsWait: true, copyingWaits: false)
        CourseActivity.endFolderRename(folder)
        check("nothing again", functionsWait: false, copyingWaits: false)

        // Both menus ask the one rule, and the sidebar fills the situation
        // by the function used above.
        let tests: SectionProblemsTests = SectionProblemsTests()
        let sidebar: String = try tests.readSource("QuartzTeachers/Views/SidebarView.swift")
        XCTAssertTrue(sidebar.contains("workspace.putTheHolds(of: course.code, into: &situation)"))
        let model: String = try tests.readSource("QuartzTeachers/Models/WorkspaceModel.swift")
        let row: String = SheetConventionScanTests.functionBody(named: "sectionFunctionsWait", in: model)
        XCTAssertTrue(row.contains("SubjectMenuRules.sectionFunctionsWait("), row)
        let rules: String = try tests.readSource("QuartzTeachers/Models/SubjectMenuRules.swift")
        let menuBar: String = SheetConventionScanTests.functionBody(named: "enabledItems", in: rules)
        XCTAssertTrue(menuBar.contains("SubjectMenuRules.sectionFunctionsWait("), menuBar)
    }

    /// While an Undo or Redo moves part of the course, Copy a Page… is not in
    /// its menu, as the menu bar dims it. MUST FAIL without the Undo asked.
    func testACoursesMenuLeavesOutCopyAPageDuringAnUndo() async throws {
        let window: NSWindow = try openTheFolder()
        let path: String = try XCTUnwrap(WorkspaceModel.windowModels.first?.workspaceURL).path
        let undo: UndoStepLease = UndoStepLease(
            folderPath: FolderIdentity.canonicalPath(path), courseCode: RowMenusLeaveOutTests.courseFolder, section: nil
        )
        CourseActivity.beginUndoMove(undo)
        // The course's row is the first with a folder to show.
        try await expectMenu(
            holding: "Show in Finder", in: window, holds: [],
            lacks: RowMenusLeaveOutTests.waitingItems + RowMenusLeaveOutTests.copiedItems + [CopyPageWording.menuItem], "an Undo"
        )
        CourseActivity.endUndoMove(undo)
    }

    /// A reference course's menu, idle and while it is zipped: nothing
    /// dimmed, no divider alone.
    func testAReferenceCoursesMenuLeavesOutWhatWaits() async throws {
        let window: NSWindow = try openTheFolder()
        let workspace: WorkspaceModel = try XCTUnwrap(WorkspaceModel.windowModels.first)
        workspace.isShowingReferenceCourses = true
        workspace.expandedReferenceYears.insert(2025)
        let path: String = try XCTUnwrap(workspace.workspaceURL).path
        let own: String = ReferenceWording.setSchoolYearMenuItem
        try await expectMenu(holding: own, in: window, holds: RowMenusLeaveOutTests.copiedItems, lacks: [], "nothing under way")
        CourseActivity.beginCopy(folderPath: path, courseCode: RowMenusLeaveOutTests.referenceFolder)
        try await expectMenu(holding: own, in: window, holds: [own], lacks: RowMenusLeaveOutTests.copiedItems, "being zipped")
        CourseActivity.endCopy(folderPath: path, courseCode: RowMenusLeaveOutTests.referenceFolder)
    }

    /// A list with no Rename… offers Remove alone, with no divider above it.
    /// MUST FAIL with the divider drawn whether or not Rename… is.
    func testAListWithNoRenameHasNoDividerAboveRemove() async throws {
        let window: NSWindow = NSWindow(
            contentRect: NSRect(x: -7000, y: -7000, width: 400, height: 300),
            styleMask: [.titled], backing: .buffered, defer: false
        )
        window.isReleasedWhenClosed = false
        defer {
            window.contentView = nil
            window.close()
        }
        window.contentView = NSHostingView(rootView: StringListEditorView(
            title: "Shared files", removalTrail: .inNewCourse(typedCode: "ICS3U", list: .sharedFiles), items: .constant(["Tasks"])
        ))
        try await expectMenu(holding: "Remove", in: window, holds: ["Remove"], lacks: ["Rename…"], "no Rename…")
    }

    /// Every right-click menu written in the app's views, with every function
    /// and view of the same file it draws through: none dims an item or says a
    /// reason, but for what is listed here. MUST FAIL when any item is added
    /// with `.disabled`, inline or in a new helper.
    func testNoRightClickMenuDimsAnItemOrGivesAReason() throws {
        var menus: Int = 0
        var found: [String] = []
        for file in UserFacingLabelWordsTests.swiftFiles(under: TextFieldStyleScanTests.viewsURL()) {
            let source: String = try String(contentsOf: file, encoding: .utf8)
            var blocks: [SheetConventionScanTests.Block] = SheetConventionScanTests.blocks(
                after: ".contextMenu", in: source, file: file.lastPathComponent
            )
            blocks += SheetConventionScanTests.blocks(
                after: ".contextMenu(forSelectionType: String.self)", in: source, file: file.lastPathComponent
            )
            menus += blocks.count
            for block in blocks {
                for line in RowMenusLeaveOutTests.everythingDrawn(by: block.text, in: source).components(separatedBy: "\n") {
                    let code: String = line.trimmingCharacters(in: .whitespaces)
                    let gives: Bool = code.contains(".disabled(") || code.hasPrefix("Text(")
                    if gives && !found.contains(code) {
                        found.append(code)
                    }
                }
            }
        }
        XCTAssertGreaterThanOrEqual(menus, 11, "the scan lost sight of a menu")
        XCTAssertEqual(found.sorted(), [
            // The Reference Courses heading: its visible button's menu only.
            ".disabled(workspace.folderIsAway)",
            ".disabled(!workspace.referenceGroupsMayChange)",
            "Text(refusal)",
        ].sorted())
        let heading: String = try String(
            contentsOf: TextFieldStyleScanTests.viewsURL().appendingPathComponent("ReferenceShelfHeading.swift"), encoding: .utf8
        )
        let collapsed: String = FolderRenameGreysRowMenuTests.withSpacesCollapsed(heading)
        XCTAssertTrue(collapsed.contains("if !isTheRightClickMenu { Text(refusal) }"), "the right-click menu gives the reason")
        XCTAssertTrue(collapsed.contains("if workspace.referenceGroupsMayChange || !isTheRightClickMenu {"))
        XCTAssertTrue(collapsed.contains("if !workspace.folderIsAway || !isTheRightClickMenu {"))
    }

    // MARK: - Functions: helpers

    /// A menu's own code, with the body of every function that returns a view
    /// (each one of a name) and every view that it names in the same file.
    static func everythingDrawn(by menu: String, in source: String) -> String {
        let code: String = TextFieldStyleScanTests.codeWithoutComments(source)
        var bodies: [String: String] = [:]
        for part in code.components(separatedBy: "func ").dropFirst() {
            let name: String = String(part.prefix(while: { (character: Character) in return character.isLetter || character.isNumber }))
            let declaration: String = String(part.prefix(while: { (character: Character) in return character != "{" }))
            if !name.isEmpty && declaration.contains("-> some View") {
                bodies[name, default: ""] += SheetConventionScanTests.functionBody(named: name, in: "func " + part)
            }
        }
        for part in code.components(separatedBy: "\nstruct ").dropFirst() {
            let name: String = String(part.prefix(while: { (character: Character) in return character.isLetter || character.isNumber }))
            bodies[name] = part.components(separatedBy: "\n}\n")[0]
        }
        var drawn: String = TextFieldStyleScanTests.codeWithoutComments(menu)
        var taken: Set<String> = []
        var foundAnother: Bool = true
        while foundAnother {
            foundAnother = false
            for (name, body) in bodies {
                if !taken.contains(name) && drawn.contains(name + "(") {
                    taken.insert(name)
                    drawn += "\n" + body
                    foundAnother = true
                }
            }
        }
        return drawn
    }

    /// The app's window, showing this test's folder.
    func openTheFolder() throws -> NSWindow {
        let workspace: WorkspaceModel = try XCTUnwrap(
            WorkspaceModel.windowModels.first, "No window model registered; the interface is not on screen"
        )
        workspace.chooseWorkspace(at: root)
        removeWhenTestEndsAfterTheWindowLetsGo(root)
        return try XCTUnwrap(workspace.window)
    }

    /// The course row's menu: Copy a Page… is on no other live row.
    func expectCourseMenu(
        in window: NSWindow, holds: [String], lacks: [String], file: StaticString = #filePath, line: UInt = #line
    ) async throws {
        try await expectMenu(
            holding: CopyPageWording.menuItem, in: window, holds: holds, lacks: lacks, "the course's row", file: file, line: line
        )
    }

    /// Waits for the first row's menu that offers `own` to hold and lack
    /// these titles, with nothing in it dimmed and no divider alone.
    func expectMenu(
        holding own: String, in window: NSWindow, holds: [String], lacks: [String], _ name: String,
        file: StaticString = #filePath, line: UInt = #line
    ) async throws {
        var titles: [String] = []
        var problems: [String] = []
        let end: Date = Date(timeIntervalSinceNow: 10)
        var isRight: Bool = false
        while !isRight && Date() < end {
            if let menu = RemoveGroupTests.rowMenu(holding: own, in: window) {
                titles = []
                problems = []
                var lastWasADivider: Bool = true
                for item in menu.items {
                    titles.append(item.isSeparatorItem ? "-" : item.title)
                    if item.isSeparatorItem && lastWasADivider {
                        problems.append("a divider with nothing above it")
                    }
                    if !item.isSeparatorItem && !item.isEnabled {
                        problems.append("\(item.title) is dimmed")
                    }
                    lastWasADivider = item.isSeparatorItem
                }
                if lastWasADivider {
                    problems.append("a divider at the end")
                }
                isRight = problems.isEmpty
                for title in holds {
                    if !titles.contains(title) {
                        isRight = false
                    }
                }
                for title in lacks {
                    if titles.contains(title) {
                        isRight = false
                    }
                }
            }
            if !isRight {
                try await Task.sleep(for: .milliseconds(50))
            }
        }
        XCTAssertTrue(isRight, "\(name): the menu is \(titles); \(problems)", file: file, line: line)
    }
}
