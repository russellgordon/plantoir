import XCTest
@testable import QuartzTeachers

/// While another program deploys a course, what would change its pages or
/// preview it is greyed here (#1152, ruling 202).
///
/// Follows a scratch folder in the app's own `LeaseWatchers`, and lets it go.
@MainActor
final class OutsideDeployGreysTests: XCTestCase {

    // MARK: - Stored properties

    private var holders: [StrangerProcess] = []

    // MARK: - Functions

    override func setUp() async throws {
        useThrowawayTrail(prefix: "outside-deploy-trail")
        CourseActivity.reset()
    }

    override func tearDown() async throws {
        LeaseWatchers.shared.follow([])
        CourseActivity.reset()
        for holder in holders {
            holder.terminate()
            holder.waitUntilExit()
        }
        holders = []
    }

    /// `linksChecklist.offeredWhen.deployCases`: Review…, its menu item, and
    /// Publish Pages… and its neighbours wait for a deploy of the course,
    /// whoever runs it, and are back when it has ended. MUST FAIL with only
    /// this app's own deploys asked about.
    func testWhatChangesTheCourseWaitsForADeployByAnyProgram() throws {
        let offered: [String: Any] = try WorkLeaseLivenessTests.sharedRules(["linksChecklist", "offeredWhen"])
        let cases: [[String: Any]] = try XCTUnwrap(offered["deployCases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 4)
        for one in cases {
            let name: String = try XCTUnwrap(one["name"] as? String)
            let waits: Bool = try XCTUnwrap(one["waits"] as? Bool)
            let made: AssistFixture.Made = try AssistFixture.makeRichSection(for: self)
            let workspace: WorkspaceModel = aWorkspace(on: made.root)
            LeaseWatchers.shared.follow([made.root])
            let watcher: LeaseWatcher = try XCTUnwrap(LeaseWatchers.shared.watcher(forFolder: made.root))

            let section: Int? = one["thisAppDeploysSection"] as? Int
            if let section {
                CourseActivity.beginPublish(folderPath: made.root.path, courseCode: "ICS3U", sectionNumber: section)
            }
            var leases: [URL] = []
            for kind in try XCTUnwrap(one["leasesElsewhere"] as? [String]) {
                leases.append(try writeALease(kind: kind, sections: nil, in: made.root))
            }
            watcher.reread()
            expect(workspace, in: made.root, waits: waits, name)

            if let section {
                CourseActivity.endPublish(folderPath: made.root.path, courseCode: "ICS3U", sectionNumber: section)
            }
            for lease in leases {
                try FileManager.default.removeItem(at: lease)
            }
            watcher.reread()
            expect(workspace, in: made.root, waits: false, name + " It has ended.")
        }
    }

    /// Preview waits for a deploy that names its section, or names none, and
    /// not for one that names another section, which a preview may run beside
    /// (#835).
    func testPreviewWaitsForADeployOfItsOwnSection() throws {
        let made: AssistFixture.Made = try AssistFixture.makeRichSection(for: self)
        LeaseWatchers.shared.follow([made.root])
        let watcher: LeaseWatcher = try XCTUnwrap(LeaseWatchers.shared.watcher(forFolder: made.root))
        let named: URL = try writeALease(kind: WorkLeaseFiles.publishKind, sections: [2], in: made.root)
        watcher.reread()
        XCTAssertFalse(watcher.aDeployIsRunning(forCourse: "ICS3U", section: 1))
        XCTAssertTrue(watcher.aDeployIsRunning(forCourse: "ICS3U", section: 2))
        XCTAssertTrue(watcher.aDeployIsRunning(forCourse: "ICS3U"))
        try FileManager.default.removeItem(at: named)
        _ = try writeALease(kind: WorkLeaseFiles.publishKind, sections: nil, in: made.root)
        watcher.reread()
        XCTAssertTrue(watcher.aDeployIsRunning(forCourse: "ICS3U", section: 1))
        XCTAssertFalse(watcher.aDeployIsRunning(forCourse: "MPM2D", section: 1))

        // From the source: no control can be read in a window never shown.
        let tests: SectionProblemsTests = SectionProblemsTests()
        let page: String = try tests.readSource("QuartzTeachers/Views/Section/SectionDetailView.swift")
        XCTAssertTrue(page.contains("return !(isBusy || sectionIsBeingDeployedElsewhere ||"))
        let sidebar: String = try tests.readSource("QuartzTeachers/Views/SidebarView.swift")
        XCTAssertTrue(sidebar.contains("&& !workspace.sectionFunctionsWait(course.code, section: sectionNumber) {"))
        XCTAssertTrue(sidebar.contains("return CourseActivity.courseIsBeingDeployed("))
    }

    /// Rename and Add Section… wait for another program's deploy of any
    /// section, in the row's menu, the menu bar, at the Return key and at the
    /// press; Rebuild Preview waits for a deploy of its own section only
    /// (ruling 209.19). MUST FAIL with only this app's own deploys asked about.
    func testRenameAndAddSectionWaitForAnyDeployAndRebuildPreviewForItsOwn() throws {
        let made: AssistFixture.Made = try AssistFixture.makeRichSection(for: self)
        let path: String = made.root.path
        let workspace: WorkspaceModel = aWorkspace(on: made.root)
        workspace.selection = .course("ICS3U")
        LeaseWatchers.shared.follow([made.root])
        let watcher: LeaseWatcher = try XCTUnwrap(LeaseWatchers.shared.watcher(forFolder: made.root))

        func check(waits: Bool, _ name: String) {
            let reason: String? = waits ? CourseActivity.availableOnceDeployCompleted : nil
            XCTAssertEqual(
                CourseActivity.structuralHoldReason(folderPath: path, courseCode: "ICS3U", revisedElsewhere: false), reason, name
            )
            XCTAssertEqual(workspace.renameIsUnavailableReason, reason, name)
            let refusal: String? = workspace.structuralRefusal(
                courseCode: "ICS3U", act: "rename", whenBusy: "busy", waitsForAnyDeploy: true
            )
            XCTAssertEqual(refusal, waits ? "busy" : nil, name)
        }

        check(waits: false, "nothing under way")
        let sibling: URL = try writeALease(kind: WorkLeaseFiles.publishKind, sections: [2], in: made.root)
        watcher.reread()
        check(waits: true, "a sibling section's deploy")
        XCTAssertFalse(CourseActivity.sectionIsBeingDeployed(folderPath: path, courseCode: "ICS3U", sectionNumber: 1))
        XCTAssertTrue(CourseActivity.sectionIsBeingDeployed(folderPath: path, courseCode: "ICS3U", sectionNumber: 2))
        try FileManager.default.removeItem(at: sibling)
        watcher.reread()
        check(waits: false, "that deploy has ended")

        CourseActivity.beginPublish(folderPath: path, courseCode: "ICS3U", sectionNumber: 1)
        XCTAssertTrue(CourseActivity.sectionIsBeingDeployed(folderPath: path, courseCode: "ICS3U", sectionNumber: 1))
        XCTAssertFalse(CourseActivity.sectionIsBeingDeployed(folderPath: path, courseCode: "ICS3U", sectionNumber: 2))
        CourseActivity.endPublish(folderPath: path, courseCode: "ICS3U", sectionNumber: 1)

        // From the source: both presses ask it, and the sidebar tells the menu bar.
        let tests: SectionProblemsTests = SectionProblemsTests()
        let sidebar: String = try tests.readSource("QuartzTeachers/Views/SidebarView.swift")
        XCTAssertTrue(sidebar.contains("situation.sectionDeploying = CourseActivity.sectionIsBeingDeployed("))
        XCTAssertTrue(SheetConventionScanTests.functionBody(named: "addSection", in: sidebar).contains("waitsForAnyDeploy: true"))
        let model: String = try tests.readSource("QuartzTeachers/Models/WorkspaceModel.swift")
        XCTAssertTrue(SheetConventionScanTests.functionBody(named: "rename", in: model).contains("waitsForAnyDeploy: true"))
    }

    private func expect(_ workspace: WorkspaceModel, in root: URL, waits: Bool, _ name: String) {
        XCTAssertEqual(workspace.startOfYearGroupWaits("ICS3U"), waits, name)
        XCTAssertEqual(workspace.sectionFunctionsWait("ICS3U", section: 1), waits, name)
        var situation: SubjectMenuRules.Situation = SubjectMenuRules.Situation()
        situation.row = .section
        situation.hasLinksOffer = true
        situation.deploying = CourseActivity.courseIsBeingDeployed(folderPath: root.path, courseCode: "ICS3U")
        let enabled: Set<SubjectMenuRules.Item> = SubjectMenuRules.enabledItems(situation)
        for item in [SubjectMenuRules.Item.publishPages, .hidePages, .publishPagesLinksLeadTo] {
            XCTAssertEqual(enabled.contains(item), !waits, name + " " + item.rawValue)
        }
        XCTAssertEqual(
            CourseActivity.courseIsBeingDeployedAtThePress(folderPath: root.path, courseCode: "ICS3U"), waits, name
        )
    }

    private func aWorkspace(on root: URL) -> WorkspaceModel {
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.workspaceURL = root
        workspace.reloadCourses(keepingUnsavedEdits: true)
        return workspace
    }

    /// A lease of a live process that this app did not start: a child's is
    /// this app's own (#962).
    private func writeALease(kind: String, sections: [Int]?, in root: URL) throws -> URL {
        let holder: StrangerProcess = try StrangerProcess()
        holders.append(holder)
        let pid: Int32 = holder.processIdentifier
        guard case .found(let name, _, let started) = ProcessLiveness.askTheProcessTable(pid: pid) else {
            throw CocoaError(.fileReadUnknown)
        }
        let moment: String = ProcessLiveness.leaseMomentText(Date())
        var body: String = "\(pid)\n\(name)\n\(moment)\n\(started)\n"
        if let sections {
            var entries: [WorkLeaseFiles.SectionEntry] = []
            for section in sections {
                entries.append(WorkLeaseFiles.SectionEntry(section: section, moment: moment))
            }
            body += "\n" + WorkLeaseFiles.sectionsLine(entries) + "\n"
        }
        let directory: URL = WorkLeaseFiles.activityDirectory(
            coursesDirectory: root.appendingPathComponent("courses", isDirectory: true)
        )
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
        let url: URL = directory.appendingPathComponent(
            WorkLeaseFiles.fileName(courseCode: "ICS3U", kind: kind, pid: pid)
        )
        try Data(body.utf8).write(to: url, options: .atomic)
        return url
    }
}
