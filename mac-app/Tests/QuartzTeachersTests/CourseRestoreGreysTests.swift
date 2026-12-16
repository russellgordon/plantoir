import XCTest
@testable import QuartzTeachers

/// While a whole course is being restored from a backup, everything a Rename
/// Course of that course greys is greyed, in every window, with "Available
/// once the course restore has finished" beneath it; when the restore ends,
/// however it ends, it all comes back; another course is not greyed, and a
/// quick change (Add Section) greys nothing (#899 u7-23; Round 16 ruling 1,
/// Round 17).
///
/// The restore is the real one (`WorkspaceModel.restoreBackup`), held at its
/// seam (`whileAWholeCourseRestoreIsUnderWayForTests`) just after its record
/// is written: what each window greys is read there, with no wait.
///
/// The second half is the rider of 2026-12-15: while the COURSE is being
/// renamed, the reasons that are not menu items say the course's words.
@MainActor
final class CourseRestoreGreysTests: XCTestCase {

    // MARK: - Stored properties

    /// What each window greyed, read at the seam while the restore ran.
    private var seenWhileUnderWay: [String] = []

    // MARK: - Functions

    override func tearDown() {
        WorkspaceModel.whileAWholeCourseRestoreIsUnderWayForTests = nil
        WholeCourseRestore.freeSpaceForTests = nil
        CourseActivity.reset()
        super.tearDown()
    }

    /// Every item a Rename Course greys, as one window sees it: each line
    /// names an item and what it says, "free" when it is not greyed.
    func greyedItems(in workspace: WorkspaceModel, courseCode: String) -> [String] {
        var lines: [String] = []
        let folderPath: String = workspace.workspaceURL?.path ?? ""
        let restore: String = CourseActivity.availableOnceTheCourseIsRestored

        // The course row's menu (Rename, Add Section…, archive, restore) and
        // the Course menu's Rename, through the one structural hold.
        let structural: String? = CourseActivity.structuralHoldReason(
            folderPath: folderPath, courseCode: courseCode, revisedElsewhere: false
        )
        lines.append("course row: " + (structural ?? "free"))
        workspace.selection = SidebarSelection.course(courseCode)
        lines.append("Course ▸ Rename: " + (workspace.renameIsUnavailableReason ?? "free"))

        // The section menu's start-of-year group and the menu bar's.
        let startOfYear: String? = SidebarView.whyTheStartOfYearGroupWaits(
            renaming: workspace.isRenamingAFolder(courseCode),
            renamingTheCourse: workspace.courseRenameTarget(courseCode) != nil,
            restoring: workspace.isBeingRestored(courseCode),
            deploying: false
        )
        lines.append("start-of-year group: " + (startOfYear ?? "free"))

        // Copy a Page… and the menu bar's Get Ready and Copy a Page.
        if workspace.longChangeIsUnderWay(courseCode) {
            lines.append("Copy a Page, Preview, Deploy, Section menu: " + restore)
        } else {
            lines.append("Copy a Page, Preview, Deploy, Section menu: free")
        }

        // The section view's help tag on its greyed Preview and Deploy.
        let section: String? = SectionDetailView.greyedReason(
            folderReadinessReason: nil,
            renamingAFolder: workspace.isRenamingAFolder(courseCode),
            renamingTheCourse: workspace.courseRenameTarget(courseCode) != nil,
            restoring: workspace.isBeingRestored(courseCode)
        )
        lines.append("section view: " + (section ?? "free"))

        // Restore… of a backup or an archive of the course.
        lines.append("Restore… of a backup: " + (workspace.restoreOfABackupWaits(courseCode) ? "greyed" : "free"))
        lines.append("Restore… of an archive: " + (workspace.restoreFromArchivedWaits(courseCode) ? "greyed" : "free"))

        // The assistant window's Restore Section N….
        let assistantRestore: Bool = AssistSectionRestore.waitsForARename(
            courseCode: courseCode, coursesDirectoryURL: workspace.coursesDirectoryURL
        ) || AssistSectionRestore.waitsForAWholeCourseRestore(
            courseCode: courseCode, coursesDirectoryURL: workspace.coursesDirectoryURL
        )
        lines.append("assistant's Restore Section: " + (assistantRestore ? "greyed" : "free"))

        // Course Settings: the Rename folder sheet's Rename.
        for course in workspace.courses where course.code == courseCode {
            let form: CourseSettingsView = CourseSettingsView(course: course, session: CourseSettingsSession())
            let sheet: String? = form.folderRenameProblem("Concepts", to: "Ideas", scope: FolderScope.shared)
            lines.append("Rename folder sheet: " + (sheet ?? "free"))

            // The open Copy a Page sheet's Copy, with the course as where the
            // page comes from and as where it goes (review M1).
            let source: String? = CopyPageSheet.whyTheSourceWaits(workspacePath: folderPath, source: course)
            lines.append("Copy a Page sheet, from the course: " + (source ?? "free"))
            let destination: String? = CopyPageSheet.whyTheDestinationWaits(
                workspacePath: folderPath, destination: course
            )
            lines.append("Copy a Page sheet, into the course: " + (destination ?? "free"))
        }
        return lines
    }

    /// What every line says while nothing holds the course.
    func everyItemFree(in workspace: WorkspaceModel, courseCode: String) -> [String] {
        var lines: [String] = []
        for line in greyedItems(in: workspace, courseCode: courseCode) {
            let name: String = String(line.split(separator: ":").first ?? "")
            lines.append(name + ": free")
        }
        return lines
    }

    /// What every line says while the restore holds the course.
    func everyItemGreyedForTheRestore() -> [String] {
        let restore: String = CourseActivity.availableOnceTheCourseIsRestored
        return [
            "course row: " + restore,
            "Course ▸ Rename: " + restore,
            "start-of-year group: " + restore,
            "Copy a Page, Preview, Deploy, Section menu: " + restore,
            "section view: " + restore,
            "Restore… of a backup: greyed",
            "Restore… of an archive: greyed",
            "assistant's Restore Section: greyed",
            "Rename folder sheet: " + restore,
            "Copy a Page sheet, from the course: " + restore,
            "Copy a Page sheet, into the course: " + restore,
        ]
    }

    /// Holds the real restore at its seam and reads both windows there.
    func watchBothWindows(_ first: WorkspaceModel, _ second: WorkspaceModel) {
        seenWhileUnderWay = []
        WorkspaceModel.whileAWholeCourseRestoreIsUnderWayForTests = { (courseCode: String) in
            for line in self.greyedItems(in: first, courseCode: courseCode) {
                self.seenWhileUnderWay.append("first window, " + line)
            }
            for line in self.greyedItems(in: second, courseCode: courseCode) {
                self.seenWhileUnderWay.append("second window, " + line)
            }
            let other: String? = CourseActivity.structuralHoldReason(
                folderPath: first.workspaceURL?.path ?? "", courseCode: "MPM2D", revisedElsewhere: false
            )
            self.seenWhileUnderWay.append("another course: " + (other ?? "free"))
            self.seenWhileUnderWay.append(
                "another course's section view: "
                    + (first.longChangeIsUnderWay("MPM2D") || first.isBeingRestored("MPM2D") ? "greyed" : "free")
            )
        }
    }

    /// What both windows must have said while the restore ran.
    func expectedWhileUnderWay() -> [String] {
        var lines: [String] = []
        for line in everyItemGreyedForTheRestore() {
            lines.append("first window, " + line)
        }
        for line in everyItemGreyedForTheRestore() {
            lines.append("second window, " + line)
        }
        lines.append("another course: free")
        lines.append("another course's section view: free")
        return lines
    }

    // MARK: - Functions: the restore greys, in every window, and every ending gives back

    /// A restore that succeeds. MUST FAIL with any listed item left free
    /// while the restore is under way.
    func testARestoreGreysEveryItemInBothWindowsAndASuccessGivesThemBack() async throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let first: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let second: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let before: [String] = greyedItems(in: first, courseCode: "ICS3U")
        XCTAssertEqual(before, everyItemFree(in: first, courseCode: "ICS3U"), "nothing is greyed before the restore")
        watchBothWindows(first, second)

        await first.restoreBackup(try WholeCourseRestoreDoorTests.backup(fixture))

        XCTAssertNil(first.backupProblem, first.backupProblem ?? "")
        XCTAssertEqual(seenWhileUnderWay, expectedWhileUnderWay())
        XCTAssertEqual(greyedItems(in: first, courseCode: "ICS3U"), everyItemFree(in: first, courseCode: "ICS3U"))
        XCTAssertEqual(greyedItems(in: second, courseCode: "ICS3U"), everyItemFree(in: second, courseCode: "ICS3U"))
    }

    /// A restore that stops before it begins (too little free space). MUST
    /// FAIL with the record left after it stops.
    func testARestoreThatStopsForSpaceGivesEveryItemBack() async throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let first: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let second: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        WholeCourseRestore.freeSpaceForTests = 1
        watchBothWindows(first, second)

        await first.restoreBackup(try WholeCourseRestoreDoorTests.backup(fixture))

        XCTAssertNotNil(first.backupProblem, "the restore stopped for space")
        XCTAssertEqual(seenWhileUnderWay, expectedWhileUnderWay())
        XCTAssertEqual(greyedItems(in: first, courseCode: "ICS3U"), everyItemFree(in: first, courseCode: "ICS3U"))
        XCTAssertEqual(greyedItems(in: second, courseCode: "ICS3U"), everyItemFree(in: second, courseCode: "ICS3U"))
    }

    /// A restore that fails part way, after the archive (the backup cannot
    /// be read). MUST FAIL with the record left after it fails.
    func testARestoreThatFailsPartWayGivesEveryItemBack() async throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let item: BackupItem = try WholeCourseRestoreDoorTests.backup(fixture)
        try Data("not a zip".utf8).write(to: fixture.zipURL)
        let first: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let second: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        watchBothWindows(first, second)

        await first.restoreBackup(item)

        XCTAssertNotNil(first.backupProblem, "the restore failed")
        XCTAssertEqual(seenWhileUnderWay, expectedWhileUnderWay())
        XCTAssertEqual(greyedItems(in: first, courseCode: "ICS3U"), everyItemFree(in: first, courseCode: "ICS3U"))
        XCTAssertEqual(greyedItems(in: second, courseCode: "ICS3U"), everyItemFree(in: second, courseCode: "ICS3U"))
    }

    /// A quick change greys nothing: Add Section writes no record, so after
    /// it every item is free (Round 16 ruling 1).
    func testAddSectionGreysNothing() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let course: Course = try XCTUnwrap(WholeCourseRestoreDoorTests.course("ICS3U", in: workspace))
        var next: Int = 1
        for number in course.sectionNumbers where number >= next {
            next = number + 1
        }
        try SectionAdder.addSection(next, to: course)
        XCTAssertTrue(CourseActivity.activeRestores.isEmpty)
        XCTAssertEqual(greyedItems(in: workspace, courseCode: "ICS3U"), everyItemFree(in: workspace, courseCode: "ICS3U"))
    }

    // MARK: - Functions: what the views read

    /// The order of reasons: a rename first, then the restore, then the
    /// course's own busy line; the restore's line is the contract's.
    func testTheReasonsAreAskedInOrder() {
        let restore: String = CourseActivity.availableOnceTheCourseIsRestored
        XCTAssertEqual(restore, "Available once the course restore has finished")
        XCTAssertEqual(
            SidebarView.whyTheStartOfYearGroupWaits(renaming: false, restoring: true, deploying: true), restore
        )
        XCTAssertEqual(
            SidebarView.whyTheStartOfYearGroupWaits(renaming: true, renamingTheCourse: true, restoring: false, deploying: false),
            CourseActivity.availableOnceTheCourseIsRenamed
        )
        XCTAssertEqual(SectionDetailView.greyedReason(folderReadinessReason: nil, renamingAFolder: false, restoring: true), restore)
        XCTAssertEqual(
            SectionDetailView.greyedReason(folderReadinessReason: "Getting ready", renamingAFolder: false, restoring: true),
            "Getting ready"
        )
        XCTAssertNil(SectionDetailView.greyedReason(folderReadinessReason: nil, renamingAFolder: false, restoring: false))
    }

    /// The views that grey by the long change read it where the rename was
    /// read, and each shows the restore's line where it shows the rename's.
    /// MUST FAIL with any one of them left reading the rename alone.
    func testEveryViewThatGreysForARenameGreysForTheRestore() throws {
        let views: URL = TextFieldStyleScanTests.viewsURL()
        let sidebar: String = try String(contentsOf: views.appendingPathComponent("SidebarView.swift"), encoding: .utf8)
        let copyAPage: String = SheetConventionScanTests.functionBody(named: "copyAPageItem", in: sidebar)
        XCTAssertTrue(copyAPage.contains("let restoring: Bool = workspace.isBeingRestored(course.code)"), copyAPage)
        XCTAssertTrue(copyAPage.contains(".disabled(renaming || restoring)"), copyAPage)
        XCTAssertTrue(
            FolderRenameGreysRowMenuTests.withSpacesCollapsed(copyAPage).contains(
                "if restoring { Text(CourseActivity.availableOnceTheCourseIsRestored) }"
            ),
            copyAPage
        )
        let startOfYear: String = SheetConventionScanTests.functionBody(named: "startOfYearItems", in: sidebar)
        XCTAssertTrue(startOfYear.contains("restoring: workspace.isBeingRestored(course.code)"), startOfYear)
        XCTAssertTrue(sidebar.contains("situation.folderRenameUnderWay = workspace.longChangeIsUnderWay(course.code)"))

        let sectionView: String = try String(
            contentsOf: views.appendingPathComponent("Section/SectionDetailView.swift"), encoding: .utf8
        )
        XCTAssertEqual(
            sectionView.components(separatedBy: "workspace.longChangeIsUnderWay(course.code)").count - 1, 3,
            "Preview's and Deploy's enablement and the preview's own guard"
        )
        XCTAssertTrue(sectionView.contains("restoring: workspace.isBeingRestored(course.code)"))
        let verbs: String = try String(
            contentsOf: views.appendingPathComponent("Section/SectionDetailVerbs.swift"), encoding: .utf8
        )
        XCTAssertTrue(verbs.contains("workspace.longChangeIsUnderWay(course.code)"), "the Section menu's verbs")
        XCTAssertTrue(
            verbs.contains("CourseActivity.courseIsBeingRestored(folderPath: workspaceURL.path, courseCode: course.code)"),
            "Deploy's hold"
        )

        let settings: String = try String(
            contentsOf: views.appendingPathComponent("CourseSettings/CourseSettingsView.swift"), encoding: .utf8
        )
        XCTAssertTrue(settings.contains("if course.isRenamingAFolder || course.isBeingRestored {"), "Save is greyed")
        XCTAssertTrue(
            settings.contains("} else if course.isBeingRestored && course.configuration.hasUnsavedChanges {"),
            "and says why beside it"
        )
        XCTAssertTrue(settings.contains("Text(CourseActivity.availableOnceTheCourseIsRestored)"))
        let detail: String = try String(
            contentsOf: views.appendingPathComponent("CourseSettings/CourseDetailView.swift"), encoding: .utf8
        )
        XCTAssertEqual(
            detail.components(separatedBy: "course.isRenamingAFolder || course.isBeingRestored").count - 1, 2,
            "⌘S and Save in the menu bar"
        )
        let assistant: String = try String(
            contentsOf: views.appendingPathComponent("Assist/AssistWindowView.swift"), encoding: .utf8
        )
        XCTAssertTrue(assistant.contains("AssistSectionRestore.waitsForAWholeCourseRestore("))
    }

    // MARK: - Functions: the rider, a course rename's other reasons say the course's words

    /// While the COURSE is being renamed, the four reasons that are not menu
    /// items say the course's approved words, never the folder's.
    func testACourseRenamesOtherReasonsSayTheCoursesWords() async throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let course: Course = try XCTUnwrap(WholeCourseRestoreDoorTests.course("ICS3U", in: workspace))
        let folderPath: String = try XCTUnwrap(workspace.workspaceURL?.path)
        let claim: CourseActivity.FolderRenameRecord = try XCTUnwrap(
            CourseActivity.beginCourseRename(folderPath: folderPath, from: "ICS3U", to: "ICS4U")
        )
        defer { CourseActivity.endFolderRename(claim) }
        let courseLine: String = CourseActivity.availableOnceTheCourseIsRenamed
        let courseSentence: String = CourseActivity.courseIsBeingRenamed(course: "ICS3U")

        // A section button's greyed reason.
        XCTAssertEqual(
            SectionDetailView.greyedReason(
                folderReadinessReason: nil,
                renamingAFolder: workspace.isRenamingAFolder("ICS3U"),
                renamingTheCourse: workspace.courseRenameTarget("ICS3U") != nil
            ),
            courseLine
        )
        // Course Settings' Save line.
        XCTAssertEqual(CourseSettingsView.whySaveWaitsForTheRename(folderPath: folderPath, courseCode: "ICS3U"), courseLine)
        // A whole-course restore's refusal, at the click and in the restore.
        XCTAssertEqual(
            WholeCourseRestore.sentence(for: WholeCourseRestore.Refusal.folderRenameUnderWay, courseCode: "ICS3U", assistant: nil),
            courseSentence
        )
        await workspace.restoreBackup(try WholeCourseRestoreDoorTests.backup(fixture))
        XCTAssertEqual(workspace.backupProblem, courseSentence)
        // A Rename folder refused at its click.
        let form: CourseSettingsView = CourseSettingsView(course: course, session: CourseSettingsSession())
        let result: RenameResult = await form.renameFolder("Concepts", to: "Ideas", scope: FolderScope.shared)
        if case RenameResult.failed(let said) = result {
            XCTAssertEqual(said, courseSentence)
        } else {
            XCTFail("the Rename folder should have been refused at its click")
        }
    }
}
