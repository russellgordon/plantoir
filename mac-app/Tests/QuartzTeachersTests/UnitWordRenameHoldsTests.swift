import XCTest
@testable import QuartzTeachers

/// While a course's Unit word is being renamed, in any window (#899 u7-19c):
///
/// 1. the built-in assistant's chat, on every surface, refuses a class in a
///    new unit or a copy of a class with Round 21 number 4's sentence, and
///    writes no page (the u7-19b review's MEDIUM 1);
/// 2. everything a Rename folder greys is greyed, plus Restore Whole Course,
///    Rename Course and the assistant's Put Back, with "Available once the
///    Unit word has been renamed" (Round 19 number 1), and each of the three
///    is refused at the click in Round 15's words;
/// 3. `CourseActivity.reset()` lets go of a held rename, and Restore Section
///    N is refused at the click (the review's LOWs);
/// 4. the rider: Delete Backup and Delete Archive of a file already gone
///    from the disk read the list again, so its row goes.
///
/// Each hold is the rename's real claim (`beginUnitWordRename`), taken and
/// let go by the test: no rename has to be paused part way.
@MainActor
final class UnitWordRenameHoldsTests: XCTestCase {

    // MARK: - Stored properties

    var scratchURL: URL = URL(fileURLWithPath: NSTemporaryDirectory())

    var previousStore: ProblemReportStore = ActivityTrail.store

    // MARK: - Computed properties

    var reason: String {
        return CourseActivity.availableOnceTheUnitWordIsRenamed
    }

    // MARK: - Functions

    override func setUp() async throws {
        CourseActivity.reset()
        scratchURL = URL(fileURLWithPath: NSTemporaryDirectory())
            .appendingPathComponent("UnitWordRenameHoldsTests-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: scratchURL, withIntermediateDirectories: true)
        previousStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: scratchURL.appendingPathComponent("trail", isDirectory: true))
    }

    override func tearDown() async throws {
        CourseActivity.reset()
        ActivityTrail.store = previousStore
        UndoJournalLocation.folderOverride = nil
        UndoTrashLocation.override = nil
        JournaledStep.modeOverride = nil
        try? FileManager.default.removeItem(at: scratchURL)
    }

    /// Takes the rename's claim on a course, failing the test when refused.
    func holdTheRename(folderPath: String, courseCode: String = "ICS3U") throws -> CourseActivity.UnitWordRenameClaim {
        return try XCTUnwrap(
            CourseActivity.beginUnitWordRename(folderPath: folderPath, courseCode: courseCode),
            "the rename's claim was refused"
        )
    }

    /// The names of the class pages in section 1.
    func classPages(in course: Course) -> [String] {
        let folder: URL = ClassPages.folderURL(forSection: 1, in: course)
        let names: [String] = (try? FileManager.default.contentsOfDirectory(atPath: folder.path)) ?? []
        var pages: [String] = []
        for name in names {
            pages.append(name)
        }
        pages.sort()
        return pages
    }

    // MARK: - Functions: 1, the assistant's chat

    /// The chat (not the menu) asks for the next class in a new unit while
    /// the word is renamed: refused in Round 21 number 4's words, no page
    /// written; once the rename ends it is no longer refused. MUST FAIL with the
    /// claim asked on `.menu` only.
    func testTheChatRefusesANewUnitWhileTheWordIsRenamed() async throws {
        let made = try AssistFixture.makeRunner(surface: .local)
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "true", body: "Day one", in: made.course)
        let before: [String] = classPages(in: made.course)
        let claim: CourseActivity.UnitWordRenameClaim = try holdTheRename(folderPath: made.course.workingFolderPath)

        let refused: AssistToolOutcome = await AssistFixture.run("add_next_class", with: ["unit": "next"], on: made.runner)

        XCTAssertEqual(
            refused.summary,
            "The class could not be added because another change to ICS3U is still being made.\n\n"
                + "Wait a moment for it to finish, then try again."
        )
        XCTAssertEqual(classPages(in: made.course), before, "a page was written while the word was renamed")

        CourseActivity.endUnitWordRename(claim)
        let after: AssistToolOutcome = await AssistFixture.run("add_next_class", with: ["unit": "next"], on: made.runner)
        XCTAssertNotEqual(after.summary, refused.summary, "the new unit was still refused after the rename")
    }

    /// The chat asks for a copy of a class while the word is renamed:
    /// refused in the same words, no page written. MUST FAIL with a copy
    /// not asked.
    func testTheChatRefusesACopyWhileTheWordIsRenamed() async throws {
        let made = try AssistFixture.makeRunner(surface: .mcp)
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "true", body: "Day one", in: made.course)
        let before: [String] = classPages(in: made.course)
        _ = try holdTheRename(folderPath: made.course.workingFolderPath)

        let refused: AssistToolOutcome = await AssistFixture.run(
            "add_next_class", with: ["duplicate": "Unit 1, Day 1"], on: made.runner
        )

        XCTAssertEqual(
            refused.summary,
            RefusedForAnotherChange.said(RefusedForAnotherChange.addClass(noun: .class, course: "ICS3U", listIsBusy: false))
        )
        XCTAssertEqual(classPages(in: made.course), before, "a copy was written while the word was renamed")
    }

    // MARK: - Functions: 2, what is greyed

    /// Everything a Rename folder greys, and Restore Whole Course, Rename
    /// Course and Put Back, say the rename's line while it is held and are
    /// free once it ends. MUST FAIL with any one of them not asking it.
    func testWhileTheWordIsRenamedEverythingARenameGreysIsGreyed() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let course: Course = try XCTUnwrap(WholeCourseRestoreDoorTests.course("ICS3U", in: workspace))
        let folderPath: String = try XCTUnwrap(workspace.workspaceURL?.path)
        let claim: CourseActivity.UnitWordRenameClaim = try holdTheRename(folderPath: folderPath)

        XCTAssertEqual(reason, "Available once the Unit word has been renamed")
        XCTAssertEqual(
            CourseActivity.structuralHoldReason(folderPath: folderPath, courseCode: "ICS3U", revisedElsewhere: false), reason,
            "the course row's Rename, Add Section, archive and Restore Whole Course"
        )
        workspace.selection = SidebarSelection.course("ICS3U")
        XCTAssertEqual(workspace.renameIsUnavailableReason, reason, "Course ▸ Rename")
        XCTAssertTrue(workspace.longChangeIsUnderWay("ICS3U"), "Copy a Page, Preview, Deploy, the Section menu")
        XCTAssertEqual(
            SidebarView.whyTheStartOfYearGroupWaits(
                renaming: false, renamingTheUnitWord: workspace.isRenamingItsUnitWord("ICS3U"), deploying: false
            ),
            reason
        )
        XCTAssertEqual(
            SectionDetailView.greyedReason(
                folderReadinessReason: nil, renamingAFolder: false,
                renamingTheUnitWord: workspace.isRenamingItsUnitWord("ICS3U")
            ),
            reason
        )
        XCTAssertTrue(workspace.restoreOfABackupWaits("ICS3U"), "Restore… of a backup")
        XCTAssertTrue(workspace.restoreFromArchivedWaits("ICS3U"), "Restore… of an archive")
        XCTAssertTrue(
            AssistSectionRestore.waitsForARename(courseCode: "ICS3U", coursesDirectoryURL: workspace.coursesDirectoryURL),
            "the assistant's Put Back"
        )
        let form: CourseSettingsView = CourseSettingsView(course: course, session: CourseSettingsSession())
        XCTAssertEqual(form.folderRenameProblem("Concepts", to: "Ideas", scope: FolderScope.shared), reason, "Rename Folder")
        // An unsaved edit, so Save would be enabled but for the rename
        // (u7-19d: with nothing to save it was greyed anyway).
        course.configuration.courseName = "Computer Science, Renamed"
        XCTAssertFalse(form.saveIsEnabled, "Save")
        XCTAssertEqual(CopyPageSheet.whyTheSourceWaits(workspacePath: folderPath, source: course), reason)
        XCTAssertEqual(CopyPageSheet.whyTheDestinationWaits(workspacePath: folderPath, destination: course), reason)

        CourseActivity.endUnitWordRename(claim)

        XCTAssertNil(CourseActivity.structuralHoldReason(folderPath: folderPath, courseCode: "ICS3U", revisedElsewhere: false))
        XCTAssertFalse(workspace.longChangeIsUnderWay("ICS3U"))
        XCTAssertFalse(AssistSectionRestore.waitsForARename(courseCode: "ICS3U", coursesDirectoryURL: workspace.coursesDirectoryURL))
        XCTAssertNil(form.folderRenameProblem("Concepts", to: "Ideas", scope: FolderScope.shared))
        XCTAssertTrue(form.saveIsEnabled, "Save with an unsaved edit, once the rename ends")
        XCTAssertNil(CopyPageSheet.whyTheSourceWaits(workspacePath: folderPath, source: course))
    }

    /// Restore Whole Course clicked while the word is renamed: refused in
    /// Round 15's words, the course left as it was. MUST FAIL with the
    /// restore not asking the claim.
    func testRestoreWholeCourseIsRefusedAtTheClick() async throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let page: URL = fixture.courseURL.appendingPathComponent("section1/All Classes/Unit 1, Day 1.md")
        let pageBefore: Data = try Data(contentsOf: page)
        _ = try holdTheRename(folderPath: try XCTUnwrap(workspace.workspaceURL?.path))

        await workspace.restoreBackup(try WholeCourseRestoreDoorTests.backup(fixture))

        XCTAssertEqual(
            workspace.backupProblem,
            RefusedForAnotherChange.said(RefusedForAnotherChange.restoreCourse(course: "ICS3U", listIsBusy: false))
        )
        XCTAssertEqual(try Data(contentsOf: page), pageBefore, "the course was restored while the word was renamed")
    }

    /// Rename Course clicked while the word is renamed: refused in Round
    /// 15's words, the folder not moved. MUST FAIL with the rename not
    /// asking the claim.
    func testRenameCourseIsRefusedAtTheClick() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let course: Course = try XCTUnwrap(WholeCourseRestoreDoorTests.course("ICS3U", in: workspace))
        _ = try holdTheRename(folderPath: try XCTUnwrap(workspace.workspaceURL?.path))

        let started: Task<Void, Never>? = workspace.rename(course, to: "ICS4U")

        XCTAssertNil(started)
        XCTAssertEqual(
            workspace.renameProblem,
            RefusedForAnotherChange.said(RefusedForAnotherChange.renameCourse(course: "ICS3U", listIsBusy: false))
        )
        XCTAssertTrue(FileManager.default.fileExists(atPath: fixture.courseURL.path), "the course folder moved")
    }

    /// The assistant's Put Back while the word is renamed: refused in Round
    /// 15's words for a section. MUST FAIL with Put Back not asking it.
    func testPutBackIsRefusedWhileTheWordIsRenamed() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        _ = try holdTheRename(folderPath: fixture.rootURL.path)

        var sentence: String? = nil
        do {
            try AssistSectionRestore.restore(
                backupURL: fixture.zipURL, courseCode: "ICS3U", sectionNumber: 1,
                coursesDirectoryURL: fixture.coursesDirectoryURL
            )
        } catch {
            sentence = error.localizedDescription
        }

        XCTAssertEqual(
            sentence,
            RefusedForAnotherChange.said(RefusedForAnotherChange.restoreSection(section: 1, course: "ICS3U", listIsBusy: false))
        )
    }

    // MARK: - Functions: 3, the LOWs

    /// `reset()` lets go of a held rename. MUST FAIL with reset leaving it.
    func testResetLetsGoOfAUnitWordRename() throws {
        _ = try holdTheRename(folderPath: scratchURL.path)
        CourseActivity.reset()
        XCTAssertFalse(CourseActivity.courseIsRenamingItsUnitWord(folderPath: scratchURL.path, courseCode: "ICS3U"))
    }

    /// Restore Section 1 clicked while the word is renamed is refused at
    /// the click, read apart from the offer. MUST FAIL with the click-time
    /// question gone (`WorkspaceModel.oneSectionRestoreRefusal`).
    func testRestoreSectionIsRefusedAtTheClick() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let menuBackup: URL = fixture.coursesDirectoryURL
            .appendingPathComponent("_backups/ICS3U/ICS3U_backup_2026-11-13_201500_menu-section1.zip")
        let item: BackupItem = try XCTUnwrap(BackupItem.from(fileURL: menuBackup, courseCode: "ICS3U"))
        _ = try holdTheRename(folderPath: try XCTUnwrap(workspace.workspaceURL?.path))

        XCTAssertEqual(
            try workspace.oneSectionRestoreRefusal(1, from: item),
            RefusedForAnotherChange.said(RefusedForAnotherChange.restoreSection(section: 1, course: "ICS3U", listIsBusy: false))
        )
    }

    // MARK: - Functions: u7-19d

    /// Add Section while the word is renamed (the review of u7-19c, MEDIUM
    /// 1): a sheet opened before the rename greys its Add Section with the
    /// rename's line, its add is refused in Round 23 number 2's words and
    /// makes no section folder. MUST FAIL with the add not asking.
    func testAddSectionIsRefusedWhileTheWordIsRenamed() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let course: Course = try XCTUnwrap(WholeCourseRestoreDoorTests.course("ICS3U", in: workspace))
        let number: Int = SectionAdder.suggestedNumber(existing: course.sectionNumbers)
        let claim: CourseActivity.UnitWordRenameClaim = try holdTheRename(folderPath: try XCTUnwrap(workspace.workspaceURL?.path))

        var sentence: String? = nil
        do {
            try SectionAdder.addSection(number, to: course)
        } catch {
            sentence = error.localizedDescription
        }

        XCTAssertEqual(
            sentence,
            "Section \(number) could not be added because another change to ICS3U is still being made.\n\n"
                + "Wait a moment for it to finish, then try again."
        )
        XCTAssertFalse(
            FileManager.default.fileExists(atPath: course.sectionDirectoryURL(forSection: number).path),
            "a section folder was made while the word was renamed"
        )
        CourseActivity.endUnitWordRename(claim)
        XCTAssertNil(AddSectionSheet(course: course, onAdd: { (_: Int) in }).whyAddWaits)
    }

    /// The sheet's Add Section is greyed with the rename's line while it is
    /// held. MUST FAIL with the sheet not asking.
    func testTheAddSectionSheetSaysWhyItWaits() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let course: Course = try XCTUnwrap(WholeCourseRestoreDoorTests.course("ICS3U", in: workspace))
        _ = try holdTheRename(folderPath: try XCTUnwrap(workspace.workspaceURL?.path))

        XCTAssertEqual(AddSectionSheet(course: course, onAdd: { (_: Int) in }).whyAddWaits, reason)
    }

    /// Add Section… clicked from the menu while the word is renamed, the
    /// menu not yet redrawn: refused at the click in Add Section's words.
    /// MUST FAIL with `structuralRefusal` not asking the rename.
    func testAddSectionIsRefusedAtTheMenuClick() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let course: Course = try XCTUnwrap(WholeCourseRestoreDoorTests.course("ICS3U", in: workspace))
        let claim: CourseActivity.UnitWordRenameClaim = try holdTheRename(folderPath: try XCTUnwrap(workspace.workspaceURL?.path))
        let sentence: String = SidebarView.addSectionWaitsForTheUnitWord(course)

        let refusal: String? = workspace.structuralRefusal(
            courseCode: "ICS3U", act: "add the section", whenBusy: "busy", whenTheUnitWordIsRenamed: sentence
        )

        XCTAssertEqual(refusal, sentence)
        XCTAssertTrue(sentence.hasPrefix("Section "), sentence)
        CourseActivity.endUnitWordRename(claim)
        XCTAssertNil(workspace.structuralRefusal(
            courseCode: "ICS3U", act: "add the section", whenBusy: "busy", whenTheUnitWordIsRenamed: sentence
        ))
    }

    /// The chat's everyday "add the next class" (the current unit) and
    /// "add two more days to Unit 1" while the word is renamed (the review
    /// of u7-19c, MEDIUM 2): refused in Round 21 number 4's words, no page
    /// written. MUST FAIL with the claim asked only for a new unit or a copy.
    func testTheChatRefusesThePlainNextClassWhileTheWordIsRenamed() async throws {
        let made = try AssistFixture.makeRunner(surface: .local)
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "true", body: "Day one", in: made.course)
        let before: [String] = classPages(in: made.course)
        _ = try holdTheRename(folderPath: made.course.workingFolderPath)
        let said: String = RefusedForAnotherChange.said(
            RefusedForAnotherChange.addClass(noun: .class, course: "ICS3U", listIsBusy: false)
        )

        let plain: AssistToolOutcome = await AssistFixture.run("add_next_class", with: [:], on: made.runner)
        let days: AssistToolOutcome = await AssistFixture.run(
            "add_next_class", with: ["unit": "1", "days": 2], on: made.runner
        )

        XCTAssertEqual(plain.summary, said)
        XCTAssertEqual(days.summary, said)
        XCTAssertEqual(classPages(in: made.course), before, "a page was written while the word was renamed")
    }

    /// Put Back's greyed button says why beside it (the review of u7-19c,
    /// LOW 1, Round 19 number 1). MUST FAIL with no reason line.
    func testPutBackSaysWhyItWaits() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let claim: CourseActivity.UnitWordRenameClaim = try holdTheRename(folderPath: fixture.rootURL.path)

        XCTAssertEqual(
            AssistSectionRestore.whyPutBackWaits(courseCode: "ICS3U", coursesDirectoryURL: fixture.coursesDirectoryURL),
            reason
        )
        CourseActivity.endUnitWordRename(claim)
        XCTAssertNil(AssistSectionRestore.whyPutBackWaits(courseCode: "ICS3U", coursesDirectoryURL: fixture.coursesDirectoryURL))
    }

    // MARK: - Functions: 4, the rider

    /// A working folder with one backup and one archive of ICS3U, a fixture
    /// Trash and its own Undo list; the model opened on it.
    func openTheBackupsFolder() throws -> WorkspaceModel {
        let root: URL = scratchURL.appendingPathComponent("folder", isDirectory: true)
        let trash: URL = scratchURL.appendingPathComponent("Trash", isDirectory: true)
        try FileManager.default.createDirectory(at: trash, withIntermediateDirectories: true)
        let backups: URL = root.appendingPathComponent("courses/_backups/ICS3U", isDirectory: true)
        try FileManager.default.createDirectory(at: backups, withIntermediateDirectories: true)
        FileManager.default.createFile(atPath: root.appendingPathComponent("preview.sh").path, contents: Data())
        try Data("PK backup\n".utf8).write(to: backups.appendingPathComponent("ICS3U_backup_2026-12-01_090000.zip"))
        try Data("PK archive\n".utf8).write(to: backups.appendingPathComponent("ICS3U-section2_2026-12-01_090000.zip"))
        UndoJournalLocation.folderOverride = scratchURL.appendingPathComponent("undo", isDirectory: true)
        UndoTrashLocation.override = UndoFixtureTrash(folder: trash)
        JournaledStep.modeOverride = .live
        let model: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        model.chooseWorkspace(at: root)
        return model
    }

    /// Delete Backup of a backup already deleted in the Finder: its row
    /// goes and nothing is said (Round 27 item 6). MUST FAIL with no reload
    /// after a failure.
    func testDeleteBackupOfAFileAlreadyGoneTakesItsRowAway() throws {
        let model: WorkspaceModel = try openTheBackupsFolder()
        let item: BackupItem = try XCTUnwrap(model.backupItems.first, "the backup is not in the list")
        try FileManager.default.removeItem(at: item.fileURL)

        model.deleteBackups([item])

        XCTAssertTrue(model.backupItems.isEmpty, "the gone backup's row stayed")
        XCTAssertNil(model.backupProblem, "something was said for a backup already gone")
    }

    /// Delete Archive of an archive already deleted in the Finder: its row
    /// goes and nothing is said (Round 27 item 6). MUST FAIL with no reload
    /// after a failure.
    func testDeleteArchiveOfAFileAlreadyGoneTakesItsRowAway() throws {
        let model: WorkspaceModel = try openTheBackupsFolder()
        let item: ArchivedItem = try XCTUnwrap(model.archivedItems.first, "the archive is not in the list")
        try FileManager.default.removeItem(at: item.fileURL)

        model.deleteArchive(item)

        XCTAssertTrue(model.archivedItems.isEmpty, "the gone archive's row stayed")
        XCTAssertNil(model.backupProblem, "something was said for an archive already gone")
    }
}
