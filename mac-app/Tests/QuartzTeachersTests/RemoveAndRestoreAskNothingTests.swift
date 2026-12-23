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

    func makeCourse(_ code: String = "ICS3U", sections: [Int] = [1, 2]) throws {
        let courseURL: URL = coursesURL.appendingPathComponent(code, isDirectory: true)
        for section in sections {
            let folder: URL = courseURL.appendingPathComponent("section\(section)")
            try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            try Data("# Day \(section)\n".utf8).write(to: folder.appendingPathComponent("index.md"))
        }
        let values: [String: Any] = [
            "course_name": "A Course",
            "course_code": code,
            "section_numbers": sections,
            "num_sections": sections.count,
        ]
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

    func moveTheList(_ direction: UndoDirection) -> UndoOutcome {
        let workingRoot: URL = root
        let journal: UndoJournal = UndoJournal(folderURL: listFolder)
        let places: UndoAppPlaces = UndoAppPlaces(schedules: UndoScheduledDeploys(runner: FakeLaunchControl()))
        if direction == .backward {
            return journal.undoNewest(resolveRoot: { _ in workingRoot }, places: places)
        }
        return journal.redoNewest(resolveRoot: { _ in workingRoot }, places: places)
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

    func testEachRemovalAddsItsBannerAndOnlyDismissTakesItAway() async throws {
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
    /// is removed and restored as the first one was. The banner stays
    /// through both (Round 42 number 22).
    func testACourseReadAgainAfterUndoAndRedo() async throws {
        try makeCourse()
        try scheduleADeploy(section: 1)
        let workspace: WorkspaceModel = openWindow()
        try await remove(.course("ICS3U"), in: workspace)

        guard case .undone = moveTheList(.backward) else {
            return XCTFail("the removal was not undone")
        }
        workspace.reloadCourses(keepingUnsavedEdits: true)
        XCTAssertEqual(courseCodes(in: workspace), ["ICS3U"])
        XCTAssertEqual(sentences(in: workspace), [sentence("ICS3U")], "the banner stays until dismissed")

        guard case .redone = moveTheList(.forward) else {
            return XCTFail("the removal was not redone")
        }
        workspace.reloadCourses(keepingUnsavedEdits: true)
        XCTAssertEqual(courseCodes(in: workspace), [])

        workspace.restore(try XCTUnwrap(workspace.archivedItems.first))
        XCTAssertNil(workspace.restoreProblem)
        XCTAssertEqual(workspace.selection, .course("ICS3U"))
        // The restored course is a new object; removing its section works on it.
        try await remove(.section("ICS3U", 2), in: workspace)
        XCTAssertEqual(workspace.courses.first?.sectionNumbers, [1])
        XCTAssertEqual(sentences(in: workspace), [sentence("ICS3U")], "no deploy was set this time")
    }

    // MARK: - Tests: restoring

    func testTheRestoredCourseAndTheRestoredSectionAreSelected() async throws {
        try makeCourse()
        let workspace: WorkspaceModel = openWindow()
        try await remove(.section("ICS3U", 2), in: workspace)
        workspace.restore(try XCTUnwrap(workspace.archivedItems.first))
        XCTAssertNil(workspace.restoreProblem)
        XCTAssertEqual(workspace.selection, .section("ICS3U", 2))
        XCTAssertEqual(workspace.courses.first?.sectionNumbers, [1, 2])

        try await remove(.course("ICS3U"), in: workspace)
        workspace.restore(try XCTUnwrap(workspace.archivedItems.first))
        XCTAssertNil(workspace.restoreProblem)
        XCTAssertEqual(workspace.selection, .course("ICS3U"))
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
