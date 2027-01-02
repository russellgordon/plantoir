import SwiftUI
import XCTest
@testable import QuartzTeachers

/// #1002 a (Round 42 numbers 3, 4, 22 and 24): Remove Course, Remove Section
/// and Restore from Archived happen at once, and a banner says when the
/// removal turned off a deploy set for later. Only a course open in Obsidian
/// is still asked about.
///
/// Driven through `WorkspaceModel`, as the sidebar drives it, with the Undo
/// list, launchd and the deploys set for later in folders of the test's own.
@MainActor
final class RemoveAndRestoreAskNothingTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = FileManager.default.temporaryDirectory

    var listFolder: URL = FileManager.default.temporaryDirectory

    // MARK: - Computed properties

    var coursesURL: URL {
        return root.appendingPathComponent("courses", isDirectory: true)
    }

    // MARK: - Setting up

    override func setUp() async throws {
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("remove-asks-nothing-\(UUID().uuidString)", isDirectory: true)
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("remove-asks-nothing-list-\(UUID().uuidString)", isDirectory: true)
        for name in ["courses", "LaunchAgents", "scheduled"] {
            try FileManager.default.createDirectory(
                at: root.appendingPathComponent(name), withIntermediateDirectories: true
            )
        }
        try Data("#!/bin/bash\n".utf8).write(to: root.appendingPathComponent("preview.sh"))
        UndoJournalLocation.folderOverride = listFolder
        BuildOutputLocation.buildsRootOverride = root.appendingPathComponent("builds")
        ScheduledDeploy.launchAgentsDirectoryOverride = root.appendingPathComponent("LaunchAgents")
        ScheduledDeploy.scheduledScriptsDirectoryOverride = root.appendingPathComponent("scheduled")
    }

    override func tearDown() async throws {
        CourseActivity.reset()
        UndoJournalLocation.folderOverride = nil
        BuildOutputLocation.buildsRootOverride = nil
        ScheduledDeploy.launchAgentsDirectoryOverride = nil
        ScheduledDeploy.scheduledScriptsDirectoryOverride = nil
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - The fixture

    func makeCourse(_ code: String = "ICS3U", sections: [Int] = [1, 2], referenceYear: Int? = nil) throws {
        let courseURL: URL = coursesURL.appendingPathComponent(code, isDirectory: true)
        for section in sections {
            let folder: URL = courseURL.appendingPathComponent("section\(section)")
            try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            try Data("# Day \(section)\n".utf8).write(to: folder.appendingPathComponent("index.md"))
        }
        var values: [String: Any] = [
            "course_name": "A Course",
            "course_code": code,
            "section_numbers": sections,
            "num_sections": sections.count,
        ]
        if let referenceYear {
            values["kept_for_reference"] = true
            values["reference_school_year"] = referenceYear
        }
        try JSONSerialization.data(withJSONObject: values)
            .write(to: courseURL.appendingPathComponent("course_config.json"))
    }

    func openWindow() -> WorkspaceModel {
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.workspaceURL = root
        workspace.reloadCourses()
        return workspace
    }

    /// A deploy set for later, an hour from now.
    func scheduleADeploy(course: String = "ICS3U", section: Int) throws {
        let label: String = ScheduledDeploy.agentLabel(courseCode: course, sectionNumber: section, workingFolder: root)
        let plist: [String: Any] = [
            "Label": label,
            "WorkingDirectory": root.path,
            "ProgramArguments": [
                "/Applications/Plantoir.app/Contents/MacOS/Plantoir",
                ScheduledDeploy.runFlag,
                ScheduledDeploy.scriptURL(label: label).path,
                ScheduledDeploy.sectionFlag,
                root.path,
                course,
                "\(section)",
            ],
            "EnvironmentVariables": [
                ScheduledDeploy.scheduledForKey: ISO8601DateFormatter().string(from: Date().addingTimeInterval(3600))
            ],
        ]
        try PropertyListSerialization.data(fromPropertyList: plist, format: .xml, options: 0)
            .write(to: ScheduledDeploy.plistURL(label: label))
        try "#!/bin/bash\n".write(to: ScheduledDeploy.scriptURL(label: label), atomically: true, encoding: .utf8)
    }

    /// The −, the menus and the Delete key: what they do with the selected row.
    @discardableResult
    func remove(
        _ selection: SidebarSelection, in workspace: WorkspaceModel, openVaultPaths: [String] = []
    ) async throws -> ScheduledDeployCleanup.RemovalResult? {
        workspace.selection = selection
        let removal: CourseRemoval = try XCTUnwrap(workspace.removalOfTheSelection())
        return await workspace.remove(removal, openVaultPaths: openVaultPaths, runner: FakeLaunchControl())
    }

    func moveTheList(_ direction: UndoDirection) async -> UndoOutcome {
        let workingRoot: URL = root
        let journal: UndoJournal = UndoJournal(folderURL: listFolder)
        let places: UndoAppPlaces = UndoAppPlaces(schedules: UndoScheduledDeploys(runner: FakeLaunchControl()))
        return await UndoLeaseTaking.move(direction, in: journal, resolveRoot: { _ in workingRoot }, places: places)
    }

    func courseCodes(in workspace: WorkspaceModel) -> [String] {
        var codes: [String] = []
        for course in workspace.courses {
            codes.append(course.code)
        }
        return codes
    }

    func sentences(in workspace: WorkspaceModel) -> [String] {
        var sentences: [String] = []
        for banner in workspace.turnedOffDeployBanners {
            sentences.append(banner.sentence)
        }
        return sentences
    }

    func sentence(_ what: String) -> String {
        return "\(what) was set to deploy on its own. That is now turned off. To take this back, choose Edit > Undo."
    }

    // MARK: - Tests: removing

    func testRemoveCourseHappensAtOnce() async throws {
        try makeCourse()
        let workspace: WorkspaceModel = openWindow()
        let result = try await remove(.course("ICS3U"), in: workspace)
        XCTAssertEqual(result?.didRemove, true)
        XCTAssertNil(workspace.removalRequest)
        XCTAssertEqual(courseCodes(in: workspace), [])
        XCTAssertEqual(workspace.archivedItems.count, 1)
        XCTAssertNil(workspace.selection)
        XCTAssertEqual(sentences(in: workspace), [], "no deploy was set, so nothing is said")
    }

    func testRemoveSectionHappensAtOnce() async throws {
        try makeCourse()
        let workspace: WorkspaceModel = openWindow()
        // Open in Obsidian too: a section's removal never asked about it.
        let courseFolder: String = coursesURL.appendingPathComponent("ICS3U").path
        try await remove(.section("ICS3U", 2), in: workspace, openVaultPaths: [courseFolder])
        XCTAssertNil(workspace.removalRequest)
        XCTAssertEqual(workspace.courses.first?.sectionNumbers, [1])
        XCTAssertEqual(workspace.archivedItems.first?.sectionNumber, 2)
    }

    func testTheOnlySectionTakesTheWholeCourse() async throws {
        try makeCourse(sections: [3])
        try scheduleADeploy(section: 3)
        let workspace: WorkspaceModel = openWindow()
        try await remove(.section("ICS3U", 3), in: workspace)
        XCTAssertEqual(courseCodes(in: workspace), [])
        XCTAssertEqual(workspace.archivedItems.count, 1)
        XCTAssertNil(workspace.archivedItems.first?.sectionNumber)
        XCTAssertEqual(sentences(in: workspace), [sentence("ICS3U")])
    }

    func testACourseOpenInObsidianIsStillAsked() async throws {
        try makeCourse()
        try scheduleADeploy(section: 1)
        let workspace: WorkspaceModel = openWindow()
        let courseFolder: String = try XCTUnwrap(workspace.courses.first).directoryURL.path
        let result = try await remove(.course("ICS3U"), in: workspace, openVaultPaths: [courseFolder])
        XCTAssertNil(result, "nothing is done before the answer")
        XCTAssertEqual(courseCodes(in: workspace), ["ICS3U"])
        XCTAssertEqual(sentences(in: workspace), [])
        let request: RemovalRequest = try XCTUnwrap(workspace.removalRequest)
        XCTAssertEqual(request.title, CourseRenamer.obsidianHoldTitle(course: "ICS3U"))
        XCTAssertEqual(
            request.message,
            ScheduledDeployCleanup.removeCourseObsidianQuestion(
                scheduledDeployWarning: ScheduledDeployCleanup.warningForRemovingACourse(courseCode: "ICS3U", sections: [1])
            )
        )

        // The answer "Close Obsidian and Remove": the banner shows after it too.
        let calls: WorkspaceModel.ObsidianCalls = WorkspaceModel.ObsidianCalls(
            quit: {},
            repoint: { (_: String, _: String) in },
            reopen: { (_: [String]) in }
        )
        let answered = await workspace.removeClosingObsidian(request, calls: calls, runner: FakeLaunchControl())
        XCTAssertEqual(answered?.didRemove, true)
        XCTAssertEqual(sentences(in: workspace), [sentence("ICS3U")])
    }

    func testAnotherRowChosenWhileTheRemovalRunsStaysChosen() async throws {
        try makeCourse("ICS3U")
        try makeCourse("ICS4U")
        let workspace: WorkspaceModel = openWindow()
        workspace.selection = .course("ICS3U")
        let removal: CourseRemoval = try XCTUnwrap(workspace.removalOfTheSelection())
        workspace.selection = .course("ICS4U")
        _ = await workspace.remove(removal, openVaultPaths: [], runner: FakeLaunchControl())
        XCTAssertEqual(courseCodes(in: workspace), ["ICS4U"])
        XCTAssertEqual(workspace.selection, .course("ICS4U"))
    }

    /// Course Settings typed in another course are still there afterwards.
    func testUnsavedSettingsInAnotherCourseSurviveARemoval() async throws {
        try makeCourse("ICS3U")
        try makeCourse("ICS4U")
        let workspace: WorkspaceModel = openWindow()
        for course in workspace.courses {
            if course.code == "ICS4U" {
                course.configuration.courseName = "Typed, not saved"
            }
        }
        try await remove(.course("ICS3U"), in: workspace)
        XCTAssertEqual(courseCodes(in: workspace), ["ICS4U"])
        XCTAssertEqual(workspace.courses.first?.configuration.courseName, "Typed, not saved")
    }

    // MARK: - Tests: the banner

    func testTheBannersWordsAreTheContracts() throws {
        let url: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts/shared-rules.json")
        let rules: [String: Any] = try XCTUnwrap(
            JSONSerialization.jsonObject(with: Data(contentsOf: url)) as? [String: Any]
        )
        let rule: [String: Any] = try XCTUnwrap(rules["scheduledDeployCancellation"] as? [String: Any])
        let wording: [String: Any] = try XCTUnwrap(rule["wording"] as? [String: Any])
        let template: String = try XCTUnwrap(wording["turnedOffBanner"] as? String)
        XCTAssertEqual(
            TurnedOffDeployBanner(course: "ICS3U", sectionNumber: nil).sentence,
            template.replacingOccurrences(of: "{what}", with: "ICS3U")
        )
        XCTAssertEqual(
            TurnedOffDeployBanner(course: "ICS3U", sectionNumber: 2).sentence,
            template.replacingOccurrences(of: "{what}", with: "ICS3U Section 2")
        )
        XCTAssertEqual(TurnedOffDeployBanner.dismissButton, wording["turnedOffBannerDismiss"] as? String)
    }

    func testEachRemovalAddsItsBannerAndDismissTakesItsOwnAway() async throws {
        try makeCourse("ICS3U")
        try makeCourse("ICS4U")
        try scheduleADeploy(course: "ICS3U", section: 2)
        try scheduleADeploy(course: "ICS4U", section: 1)
        try scheduleADeploy(course: "ICS4U", section: 2)
        let workspace: WorkspaceModel = openWindow()
        try await remove(.section("ICS3U", 2), in: workspace)
        workspace.selection = .course("ICS4U")
        XCTAssertEqual(sentences(in: workspace), [sentence("ICS3U Section 2")], "another row was chosen")
        try await remove(.course("ICS4U"), in: workspace)
        XCTAssertEqual(sentences(in: workspace), [sentence("ICS3U Section 2"), sentence("ICS4U")])

        workspace.dismiss(try XCTUnwrap(workspace.turnedOffDeployBanners.first))
        XCTAssertEqual(sentences(in: workspace), [sentence("ICS4U")])
    }

    /// The course the window reads again after Edit ▸ Undo, and after Redo,
    /// is removed and restored as the first one was. Undo takes the banner
    /// away and Redo shows it again (Round 43 number 67).
    func testACourseReadAgainAfterUndoAndRedo() async throws {
        try makeCourse()
        try scheduleADeploy(section: 1)
        let workspace: WorkspaceModel = openWindow()
        WorkspaceModel.registerWindowModel(workspace)
        defer {
            WorkspaceModel.unregisterWindowModel(workspace)
        }
        try await remove(.course("ICS3U"), in: workspace)

        guard case .undone = await moveTheList(.backward) else {
            return XCTFail("the removal was not undone")
        }
        workspace.reloadCourses(keepingUnsavedEdits: true)
        XCTAssertEqual(courseCodes(in: workspace), ["ICS3U"])
        XCTAssertEqual(sentences(in: workspace), [], "Undo takes the banner away")

        guard case .redone = await moveTheList(.forward) else {
            return XCTFail("the removal was not redone")
        }
        workspace.reloadCourses(keepingUnsavedEdits: true)
        XCTAssertEqual(courseCodes(in: workspace), [])
        XCTAssertEqual(sentences(in: workspace), [sentence("ICS3U")], "Redo shows the banner again")

        await workspace.restore(try XCTUnwrap(workspace.archivedItems.first))?.value
        XCTAssertNil(workspace.restoreProblem)
        XCTAssertEqual(workspace.selection, .course("ICS3U"))
        // The restored course is a new object; removing its section works on it.
        try await remove(.section("ICS3U", 2), in: workspace)
        XCTAssertEqual(workspace.courses.first?.sectionNumbers, [1])
        XCTAssertEqual(sentences(in: workspace), [sentence("ICS3U")], "no deploy was set this time")
    }

    /// Every window on the folder follows the Undo and the Redo, a banner
    /// dismissed before included; a window on another folder, and the
    /// banner of another removal, do not (Round 43 number 67).
    func testUndoAndRedoOfARemovalMoveItsBannerInEveryWindowOnTheFolder() async throws {
        try makeCourse("ICS3U")
        try makeCourse("ICS4U")
        try scheduleADeploy(course: "ICS3U", section: 1)
        try scheduleADeploy(course: "ICS4U", section: 2)
        let first: WorkspaceModel = openWindow()
        let second: WorkspaceModel = openWindow()
        let elsewhere: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        elsewhere.workspaceURL = listFolder
        for window in [first, second, elsewhere] {
            WorkspaceModel.registerWindowModel(window)
        }
        defer {
            for window in [first, second, elsewhere] {
                WorkspaceModel.unregisterWindowModel(window)
            }
        }
        try await remove(.course("ICS3U"), in: first)
        try await remove(.section("ICS4U", 2), in: first)
        XCTAssertEqual(sentences(in: first), [sentence("ICS3U"), sentence("ICS4U Section 2")])

        guard case .undone = await moveTheList(.backward) else {
            return XCTFail("the removal was not undone")
        }
        XCTAssertEqual(sentences(in: first), [sentence("ICS3U")], "only the undone removal's banner goes")

        guard case .redone = await moveTheList(.forward) else {
            return XCTFail("the removal was not redone")
        }
        XCTAssertEqual(sentences(in: first), [sentence("ICS3U"), sentence("ICS4U Section 2")])
        XCTAssertEqual(sentences(in: second), [sentence("ICS4U Section 2")])
        XCTAssertEqual(sentences(in: elsewhere), [])

        first.dismiss(try XCTUnwrap(first.turnedOffDeployBanners.last))
        guard case .undone = await moveTheList(.backward) else {
            return XCTFail("the removal was not undone again")
        }
        XCTAssertEqual(sentences(in: second), [], "gone from the window that did not remove it")
        guard case .redone = await moveTheList(.forward) else {
            return XCTFail("the removal was not redone again")
        }
        XCTAssertEqual(sentences(in: first), [sentence("ICS3U"), sentence("ICS4U Section 2")], "the deploy is off again")
    }

    /// A course code may hold a space, which the deploy's label writes as a
    /// dash. The banner still goes with Undo, and Redo's one says the course
    /// as the teacher does, for a whole course and for a section.
    func testUndoAndRedoMoveTheBannerOfACourseWithASpaceInItsCode() async throws {
        try makeCourse("CS CLUB")
        try scheduleADeploy(course: "CS CLUB", section: 1)
        try scheduleADeploy(course: "CS CLUB", section: 2)
        let window: WorkspaceModel = openWindow()
        WorkspaceModel.registerWindowModel(window)
        defer {
            WorkspaceModel.unregisterWindowModel(window)
        }
        let removals: [(selection: SidebarSelection, named: String)] = [
            (selection: .section("CS CLUB", 2), named: "CS CLUB Section 2"),
            (selection: .course("CS CLUB"), named: "CS CLUB"),
        ]
        for removal in removals {
            try await remove(removal.selection, in: window)
            XCTAssertEqual(sentences(in: window), [sentence(removal.named)])

            guard case .undone = await moveTheList(.backward) else {
                return XCTFail("the removal of \(removal.named) was not undone")
            }
            XCTAssertEqual(sentences(in: window), [], "Undo takes the banner of \(removal.named) away")

            guard case .redone = await moveTheList(.forward) else {
                return XCTFail("the removal of \(removal.named) was not redone")
            }
            XCTAssertEqual(sentences(in: window), [sentence(removal.named)])

            guard case .undone = await moveTheList(.backward) else {
                return XCTFail("the removal of \(removal.named) was not undone again")
            }
            XCTAssertEqual(sentences(in: window), [])
            window.reloadCourses(keepingUnsavedEdits: true)
        }
    }

    /// A removal that turned no deploy off has no banner to show again.
    func testARedoneRemovalThatTurnedNothingOffShowsNoBanner() async throws {
        try makeCourse()
        let window: WorkspaceModel = openWindow()
        WorkspaceModel.registerWindowModel(window)
        defer {
            WorkspaceModel.unregisterWindowModel(window)
        }
        try await remove(.course("ICS3U"), in: window)
        guard case .undone = await moveTheList(.backward), case .redone = await moveTheList(.forward) else {
            return XCTFail("the removal was not undone and redone")
        }
        XCTAssertEqual(sentences(in: window), [])
    }

    // MARK: - Tests: restoring

    func testTheRestoredCourseAndTheRestoredSectionAreSelected() async throws {
        try makeCourse()
        let workspace: WorkspaceModel = openWindow()
        try await remove(.section("ICS3U", 2), in: workspace)
        await workspace.restore(try XCTUnwrap(workspace.archivedItems.first))?.value
        XCTAssertNil(workspace.restoreProblem)
        XCTAssertEqual(workspace.selection, .section("ICS3U", 2))
        XCTAssertEqual(workspace.courses.first?.sectionNumbers, [1, 2])

        try await remove(.course("ICS3U"), in: workspace)
        await workspace.restore(try XCTUnwrap(workspace.archivedItems.first))?.value
        XCTAssertNil(workspace.restoreProblem)
        XCTAssertEqual(workspace.selection, .course("ICS3U"))
    }

    /// Ruling 24: what was restored is selected, and its row can be seen. A
    /// selected section in a folded course is a row nobody can see.
    func testARestoredSectionUnfoldsItsCourse() async throws {
        try makeCourse()
        let workspace: WorkspaceModel = openWindow()
        try await remove(.section("ICS3U", 2), in: workspace)
        workspace.expandedCourseCodes = []
        await workspace.restore(try XCTUnwrap(workspace.archivedItems.first))?.value
        XCTAssertNil(workspace.restoreProblem)
        XCTAssertEqual(workspace.selection, .section("ICS3U", 2))
        XCTAssertEqual(workspace.expandedCourseCodes, ["ICS3U"])
    }

    /// The same for a course kept for reference, whose row sits inside two
    /// groups: Reference Courses, and its school year's.
    func testARestoredReferenceCourseOpensItsGroups() async throws {
        try makeCourse("ICS3U-2025", referenceYear: 2025)
        let workspace: WorkspaceModel = openWindow()
        try await remove(.course("ICS3U-2025"), in: workspace)
        workspace.isShowingReferenceCourses = false
        workspace.expandedReferenceYears = []
        await workspace.restore(try XCTUnwrap(workspace.archivedItems.first))?.value
        XCTAssertNil(workspace.restoreProblem)
        XCTAssertEqual(workspace.selection, .course("ICS3U-2025"))
        XCTAssertTrue(workspace.isShowingReferenceCourses)
        XCTAssertEqual(workspace.expandedReferenceYears, [2025])
    }

    /// A second copy archived and restored is still "ICS3U 2" (#1002 d).
    func testARestoredSecondCopyKeepsItsNumber() async throws {
        try makeCourse("ICS3U-2025", referenceYear: 2025)
        let settingsURL: URL = root.appendingPathComponent("courses/ICS3U-2025/course_config.json")
        var settings: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: Data(contentsOf: settingsURL)) as? [String: Any]
        )
        settings["course_code"] = "ICS3U"
        settings["reference_copy_number"] = 2
        try JSONSerialization.data(withJSONObject: settings).write(to: settingsURL)
        let workspace: WorkspaceModel = openWindow()
        XCTAssertEqual(workspace.courses.first?.displayCode, "ICS3U 2")
        try await remove(.course("ICS3U-2025"), in: workspace)
        XCTAssertTrue(workspace.courses.isEmpty)
        await workspace.restore(try XCTUnwrap(workspace.archivedItems.first))?.value
        XCTAssertNil(workspace.restoreProblem)
        XCTAssertEqual(workspace.courses.first?.displayCode, "ICS3U 2")
    }

    /// File > Restore from Archive, pressed in the real menu bar with an
    /// archived row selected in the app's own window. The menu bar reads
    /// the front window only while this app is in front, so the test skips
    /// when it is not (as `MenuKeysBehindASheetTests`).
    func testRestoreFromArchiveInTheFileMenuActs() async throws {
        let fixtureURL: URL = try FixtureWorkspace.materialize()
        removeWhenTestEndsAfterTheWindowLetsGo(fixtureURL)
        let workspace: WorkspaceModel = try XCTUnwrap(WorkspaceModel.windowModels.first)
        let window: NSWindow = try XCTUnwrap(workspace.window)
        workspace.chooseWorkspace(at: fixtureURL)
        let code: String = try XCTUnwrap(workspace.teachingCourses.first).code
        try await remove(.course(code), in: workspace)
        XCTAssertFalse(courseCodes(in: workspace).contains(code))
        workspace.selection = .archived(try XCTUnwrap(workspace.archivedItems.first).id)
        defer {
            workspace.selection = nil
        }

        NSApp.activate(ignoringOtherApps: true)
        window.makeKeyAndOrderFront(nil)
        var pressed: Bool = false
        let end: Date = Date(timeIntervalSinceNow: 5)
        while !pressed && Date() < end {
            if let menu = MenuBarTreeTests.topMenu(named: "File") {
                for item in MenuBarTreeTests.visibleItems(of: menu) {
                    if item.title == "Restore from Archive" && item.isEnabled {
                        menu.performActionForItem(at: menu.index(of: item))
                        pressed = true
                    }
                }
            }
            try await Task.sleep(for: .milliseconds(50))
        }
        if !pressed && !(NSApp.isActive && window.isKeyWindow) {
            throw XCTSkip("Another app is in front, so the menu bar could not be read for this window (#846).")
        }
        XCTAssertTrue(pressed, "File > Restore from Archive stayed grey with an archived row selected")
        let restoredBy: Date = Date(timeIntervalSinceNow: 15)
        while workspace.isBeingRestored(code) && Date() < restoredBy {
            try await Task.sleep(for: .milliseconds(20))
        }
        XCTAssertNil(workspace.restoreProblem)
        XCTAssertTrue(courseCodes(in: workspace).contains(code))
        XCTAssertEqual(workspace.selection, .course(code))
    }

    // MARK: - Tests: the banner in a window

    /// The whole window, with another row chosen: the banner is there, with
    /// its sentence and its Dismiss button.
    func testTheBannerIsOnScreenInTheWindow() async throws {
        try makeCourse("ICS3U")
        try makeCourse("ICS4U")
        try scheduleADeploy(section: 1)
        let workspace: WorkspaceModel = openWindow()
        try await remove(.course("ICS3U"), in: workspace)
        let host: TableHost = TableHost(
            MainWindowView().environment(workspace), size: NSSize(width: 1000, height: 650)
        )
        defer {
            host.close()
        }
        let title: String = "turned-off-deploy-\(UUID().uuidString)"
        host.window.title = title
        host.pump(0.4)
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(host.window)
        let tree: AccessibilityTree = AccessibilityTree(ofWindowTitled: title)
        XCTAssertTrue(tree.foundTheWindow)
        var sentencesShown: Int = 0
        var dismissButtons: Int = 0
        for element in tree.elements {
            if element.value == sentence("ICS3U") || element.names.contains(sentence("ICS3U")) {
                sentencesShown += 1
            }
            if element.identifier == "dismissTurnedOffDeploy" && element.role == "AXButton" {
                dismissButtons += 1
            }
        }
        XCTAssertEqual(sentencesShown, 1, "the banner's sentence is not in the window")
        XCTAssertEqual(dismissButtons, 1, "the banner's Dismiss button is not in the window")
    }

    /// The approved drawing: a notice, not a warning. Nothing in the band
    /// has a colour of its own, in Light or in Dark.
    func testTheBannerHasNoWarningColour() throws {
        for name in [NSAppearance.Name.aqua, NSAppearance.Name.darkAqua] {
            let host: TableHost = TableHost(
                TurnedOffDeployNoticeView(sentence: sentence("ICS3U"), dismiss: {}),
                size: NSSize(width: 700, height: 80)
            )
            defer {
                host.close()
            }
            host.window.appearance = NSAppearance(named: name)
            host.pump(0.3)
            let content: NSView = try XCTUnwrap(host.window.contentView)
            let picture: NSBitmapImageRep = try XCTUnwrap(content.bitmapImageRepForCachingDisplay(in: content.bounds))
            content.cacheDisplay(in: content.bounds, to: picture)
            var drawnPixels: Int = 0
            var colouredPixels: Int = 0
            for row in 0..<picture.pixelsHigh {
                for column in 0..<picture.pixelsWide {
                    guard let colour = picture.colorAt(x: column, y: row)?.usingColorSpace(.sRGB),
                          colour.alphaComponent > 0.3 else {
                        continue
                    }
                    drawnPixels += 1
                    let parts: [CGFloat] = [colour.redComponent, colour.greenComponent, colour.blueComponent]
                    if (parts.max() ?? 0) - (parts.min() ?? 0) > 0.25 {
                        colouredPixels += 1
                    }
                }
            }
            XCTAssertGreaterThan(drawnPixels, 0, "nothing was drawn")
            XCTAssertEqual(colouredPixels, 0, "the banner wears a colour in \(name.rawValue)")
        }
    }

    // MARK: - Tests: the banner's size

    /// A sentence told to keep its height claims 1,800 points in a squeezed
    /// split-view column (`ProgressViewSizeTests`).
    func testTheBannerDoesNotBalloonWhenSqueezed() {
        let view: TurnedOffDeployNoticeView = TurnedOffDeployNoticeView(sentence: sentence("ICS3U Section 2"), dismiss: {})
        let controller: NSHostingController = NSHostingController(rootView: view)
        XCTAssertLessThanOrEqual(controller.sizeThatFits(in: NSSize(width: 1, height: 0)).height, ProgressViewSizeTests.squeezedHeightBound)
    }
}
