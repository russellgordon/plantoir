import AppKit
import SwiftUI
import Synchronization
import XCTest
@testable import QuartzTeachers

/// The deploy folder is chosen, never typed; its row says when it is gone;
/// and Deploy is greyed while it cannot be used (#986,
/// `contracts/app-rules.json` → `configurationRules.deployFolderRow`).
@MainActor
final class DeployFolderTests: XCTestCase {

    // MARK: - Types

    /// The settings on screen, which a reload replaces as Edit > Undo does.
    @Observable
    @MainActor
    final class Page {
        var configuration: CourseConfiguration
        var changesSeen: Int = 0

        init(_ configuration: CourseConfiguration) {
            self.configuration = configuration
        }
    }

    struct PageView: View {
        @Bindable var page: Page
        let choice: DeployFolderChoice

        var body: some View {
            Form {
                PublishingChoiceView(
                    deployTarget: $page.configuration.deployTarget,
                    deployFolderPath: $page.configuration.deployFolderPath,
                    cloudflareAccountID: "",
                    additionalDeployTargets: $page.configuration.additionalDeployTargets,
                    folderChoice: choice
                )
            }
            .onChange(of: page.configuration.allDeployDestinations) { _, _ in
                page.changesSeen += 1
            }
        }
    }

    /// A chooser a test answers when it likes.
    @MainActor
    final class HeldChooser {
        private var waiting: CheckedContinuation<String?, Never>? = nil
        private(set) var timesAsked: Int = 0

        var isWaiting: Bool {
            return waiting != nil
        }

        func ask(_ window: NSWindow?) async -> String? {
            timesAsked += 1
            return await withCheckedContinuation { continuation in
                waiting = continuation
            }
        }

        func answer(_ path: String?) {
            waiting?.resume(returning: path)
            waiting = nil
        }
    }

    /// A disk whose answers a test holds back, as a network drive that has
    /// stopped answering does.
    final class HeldDisk: Sendable {
        private let held: Mutex<Bool> = Mutex(true)
        private let asked: Mutex<[String]> = Mutex([])
        private let answers: Mutex<[String: Bool]> = Mutex([:])

        var pathsAsked: [String] {
            return asked.withLock { paths in
                return paths
            }
        }

        func hold() {
            held.withLock { isHeld in
                isHeld = true
            }
        }

        func letGo() {
            held.withLock { isHeld in
                isHeld = false
            }
        }

        func set(_ path: String, usable: Bool) {
            answers.withLock { known in
                known[path] = usable
            }
        }

        /// Blocks its thread while held. The limit is only for a build that
        /// asks on the main thread, which would otherwise never fail.
        func folderIsUsable(_ path: String) -> Bool {
            asked.withLock { paths in
                paths.append(path)
            }
            let isUsable: Bool = answers.withLock { known in
                return known[path] ?? true
            }
            let limit: Date = Date(timeIntervalSinceNow: 5)
            while Date() < limit {
                let isHeld: Bool = held.withLock { value in
                    return value
                }
                if !isHeld {
                    break
                }
                Thread.sleep(forTimeInterval: 0.005)
            }
            return isUsable
        }
    }

    // MARK: - Stored properties

    private var root: URL = FileManager.default.temporaryDirectory

    // MARK: - Computed properties

    private var repositoryRoot: URL {
        return URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
    }

    // MARK: - Set up

    override func setUp() async throws {
        root = FileManager.default.temporaryDirectory.appendingPathComponent("deploy-folder-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
    }

    override func tearDown() async throws {
        let locked: URL = root.appendingPathComponent("locked")
        if FileManager.default.fileExists(atPath: locked.path) {
            try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: locked.path)
        }
        try FileManager.default.removeItem(at: root)
    }

    // MARK: - The row and Deploy

    func testEveryContractCaseForThePrimaryAndTheAdditionalFolder() throws {
        let good: URL = try makeFolder("good")
        let locked: URL = try makeLockedFolder()
        let file: URL = root.appendingPathComponent("a-file.txt")
        try "x".write(to: file, atomically: true, encoding: .utf8)

        let data: Data = try Data(contentsOf: repositoryRoot.appendingPathComponent("contracts/app-rules.json"))
        let contract: [String: Any] = try XCTUnwrap(try JSONSerialization.jsonObject(with: data) as? [String: Any])
        let rules: [String: Any] = try XCTUnwrap(contract["configurationRules"] as? [String: Any])
        let block: [String: Any] = try XCTUnwrap(rules["deployFolderRow"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(block["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 6, "deployFolderRow has shrunk")
        for testCase in cases {
            let written: String = try XCTUnwrap(testCase["input"] as? String)
            let path: String = written
                .replacingOccurrences(of: "@FOLDER@", with: good.path)
                .replacingOccurrences(of: "@MISSING@", with: root.appendingPathComponent("nope").path)
                .replacingOccurrences(of: "@FILE@", with: file.path)
                .replacingOccurrences(of: "@LOCKED@", with: locked.path)
            var line: String? = testCase["line"] as? String
            if line == "deployFolderGone" {
                line = CourseSettingsWording.deployFolderGone
            } else if line == "expectProblem" {
                line = CourseConfiguration.deployFolderProblem(forPath: path)
                XCTAssertNotNil(line, written)
            }
            let looks: DeployFolderLooks = DeployFolderLooks()
            looks.look(atFolder: path)
            if path.hasPrefix("/") {
                XCTAssertTrue(runUntil { looks.usableFolders[path] != nil }, "no answer for \(written)")
            }
            let row: DeployFolderRow = looks.row(forFolder: path)
            XCTAssertEqual(row.line, line, written)
            XCTAssertEqual(row.trail.rawValue, testCase["trail"] as? String, written)

            let available: Bool = try XCTUnwrap(testCase["deployAvailable"] as? Bool)
            let asPrimary: [CourseConfiguration.DeployDestination] = [
                CourseConfiguration.DeployDestination(type: "local_folder", path: path),
            ]
            let asAdditional: [CourseConfiguration.DeployDestination] = [
                CourseConfiguration.DeployDestination(type: "netlify", path: ""),
                CourseConfiguration.DeployDestination(type: "local_folder", path: path),
            ]
            for destinations in [asPrimary, asAdditional] {
                let watch: DeployFolderWatch = DeployFolderWatch(looks: looks)
                watch.look(at: destinations)
                XCTAssertEqual(deployIsAvailable(watch), available, "\(written), \(destinations.count) destinations")
            }
        }
    }

    func testTheSentenceIsTheContractsAndIsTheGreyedButtonsHelp() throws {
        let words: [String: Any] = try SharedRulesContractTests.section("courseSettingsWording")
        XCTAssertEqual(CourseSettingsWording.deployFolderGone, words["deployFolderGone"] as? String)
        XCTAssertEqual(
            SectionDetailView.deployHelp(
                folderReadinessReason: nil, heldElsewhere: false, courseCode: "EXC2O", deployFoldersAreUsable: false
            ),
            CourseSettingsWording.deployFolderGone
        )
    }

    /// A folder this Mac has no destination for does not hold Deploy, and
    /// neither does a missing Account ID.
    func testOnlyAFolderDestinationHoldsDeploy() {
        let watch: DeployFolderWatch = DeployFolderWatch()
        watch.look(at: [CourseConfiguration.DeployDestination(type: "cloudflare_pages", path: "/no/such/folder")])
        XCTAssertTrue(deployIsAvailable(watch))
    }

    /// The folder goes and comes back while the page shows. Each of the three
    /// events makes the page look again; nothing else does.
    func testDeployComesBackWithTheFolderAtEachEvent() throws {
        let folder: URL = try makeFolder("site")
        let destinations: [CourseConfiguration.DeployDestination] = [
            CourseConfiguration.DeployDestination(type: "local_folder", path: folder.path),
        ]
        let watch: DeployFolderWatch = DeployFolderWatch()
        let host: TableHost = TableHost(Text("page").modifier(LooksAgainAtDeployFolders {
            watch.look(at: destinations)
        }))
        defer {
            host.close()
        }
        let workspaceCentre: NotificationCenter = NSWorkspace.shared.notificationCenter
        let events: [(NotificationCenter, Notification.Name)] = [
            (NotificationCenter.default, NSWindow.didBecomeKeyNotification),
            (workspaceCentre, NSWorkspace.didMountNotification),
            (workspaceCentre, NSWorkspace.didUnmountNotification),
        ]
        for (centre, name) in events {
            try FileManager.default.removeItem(at: folder)
            centre.post(name: name, object: nil)
            XCTAssertTrue(runUntil { !deployIsAvailable(watch) }, "gone, after \(name.rawValue)")
            try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            centre.post(name: name, object: nil)
            XCTAssertTrue(runUntil { deployIsAvailable(watch) }, "back, after \(name.rawValue)")
        }
    }

    /// A network drive stops answering: looking returns at once, the last
    /// answer stands, the drive is asked once however often a window comes to
    /// the front, and another folder is still answered for. When it answers,
    /// it is asked once more, because the first question may have been put
    /// before the drive came back.
    func testAFolderThatNeverAnswersHoldsNothingUp() {
        let disk: HeldDisk = HeldDisk()
        defer {
            disk.letGo()
        }
        let looks: DeployFolderLooks = DeployFolderLooks(folderIsUsable: disk.folderIsUsable)
        let watch: DeployFolderWatch = DeployFolderWatch(looks: looks)
        let share: [CourseConfiguration.DeployDestination] = [
            CourseConfiguration.DeployDestination(type: "local_folder", path: "/Volumes/School/site"),
        ]
        disk.letGo()
        disk.set("/Volumes/School/site", usable: false)
        watch.look(at: share)
        XCTAssertTrue(runUntil { !watch.foldersAreUsable }, "the first answer arrives")

        disk.hold()
        disk.set("/Volumes/School/site", usable: true)
        let started: Date = Date()
        for _ in 0..<3 {
            watch.look(at: share)
        }
        XCTAssertLessThan(Date().timeIntervalSince(started), 2, "looking waited for the drive")
        XCTAssertTrue(runUntil { disk.pathsAsked.count == 2 }, "the drive is asked")
        runLoop(for: 0.2)
        XCTAssertEqual(disk.pathsAsked.count, 2, "one look at a folder at a time")
        XCTAssertFalse(watch.foldersAreUsable, "the last answer stands")
        XCTAssertEqual(looks.row(forFolder: "/Volumes/School/site").trail, .questioned)

        disk.letGo()
        XCTAssertTrue(runUntil { watch.foldersAreUsable }, "the new answer arrives")
        XCTAssertEqual(disk.pathsAsked.count, 3, "asked once more for the events in between")
    }

    /// The course's folder is changed while the old one is not answering:
    /// the new one is looked at, and the old one's answer is not used.
    func testAnAnswerForAFolderNoLongerDeployedToIsNotUsed() {
        let disk: HeldDisk = HeldDisk()
        defer {
            disk.letGo()
        }
        disk.set("/old", usable: false)
        let looks: DeployFolderLooks = DeployFolderLooks(folderIsUsable: disk.folderIsUsable)
        let watch: DeployFolderWatch = DeployFolderWatch(looks: looks)
        watch.look(at: [CourseConfiguration.DeployDestination(type: "local_folder", path: "/old")])
        watch.look(at: [CourseConfiguration.DeployDestination(type: "local_folder", path: "/new")])
        XCTAssertTrue(runUntil { disk.pathsAsked.contains("/new") }, "the old folder holds the new one up")
        disk.letGo()
        XCTAssertTrue(runUntil { looks.usableFolders["/old"] == false && looks.usableFolders["/new"] == true })
        XCTAssertTrue(watch.foldersAreUsable)
    }

    // MARK: - The section page

    /// The real page looks when it appears, at an event, and when the saved
    /// destinations change; and its button and menu read what was found.
    func testTheSectionPageLooksAtItsSavedDeployFolders() throws {
        let fixture: URL = try FixtureWorkspace.materialize()
        defer {
            try? FileManager.default.removeItem(at: fixture)
        }
        let course: Course = try XCTUnwrap(
            try WorkspaceModel.discoverCourses(in: fixture.appendingPathComponent("courses")).first
        )
        let first: URL = root.appendingPathComponent("first")
        let second: URL = try makeFolder("second")
        try save(course, deployingInto: first)
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.workspaceURL = fixture
        let watch: DeployFolderWatch = DeployFolderWatch(looks: DeployFolderLooks())
        let host: TableHost = TableHost(
            SectionDetailView(course: course, sectionNumber: 1, deployFolderWatch: watch).environment(workspace),
            size: NSSize(width: 900, height: 700)
        )
        defer {
            host.close()
        }
        XCTAssertTrue(runUntil { !watch.foldersAreUsable }, "the page looks when it appears")

        _ = try makeFolder("first")
        NotificationCenter.default.post(name: NSWindow.didBecomeKeyNotification, object: nil)
        XCTAssertTrue(runUntil { watch.foldersAreUsable }, "the page looks again at an event")

        try FileManager.default.removeItem(at: second)
        try save(course, deployingInto: second)
        XCTAssertTrue(runUntil { !watch.foldersAreUsable }, "the page looks at newly saved destinations")

        let page: String = try String(
            contentsOf: repositoryRoot.appendingPathComponent("mac-app/QuartzTeachers/Views/Section/SectionDetailView.swift"),
            encoding: .utf8
        )
        let readings: Int = page.components(separatedBy: "deployFoldersAreUsable: deployFolderWatch.foldersAreUsable").count - 1
        XCTAssertEqual(readings, 2, "the button's greying and its help read what the page found")
    }

    /// The offer after an Undo asks the same question as the button.
    func testTheOfferAfterAnUndoSeesDeployGreyedForAFolder() throws {
        let fixture: URL = try FixtureWorkspace.materialize()
        defer {
            try? FileManager.default.removeItem(at: fixture)
        }
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.workspaceURL = fixture
        workspace.reloadCourses()
        let course: Course = try XCTUnwrap(workspace.courses.first)
        let folder: URL = root.appendingPathComponent("site")
        try save(course, deployingInto: folder)
        DeployFolderLooks.shared.look(atFolder: folder.path)
        XCTAssertTrue(runUntil { DeployFolderLooks.shared.usableFolders[folder.path] == false })
        XCTAssertTrue(workspace.sectionDeployIsGreyed(courseCode: course.code, section: 1))

        _ = try makeFolder("site")
        DeployFolderLooks.shared.look(atFolder: folder.path)
        XCTAssertTrue(runUntil { DeployFolderLooks.shared.usableFolders[folder.path] == true })
        XCTAssertFalse(workspace.sectionDeployIsGreyed(courseCode: course.code, section: 1))
    }

    func testAMissingFoldersTrailKeepsItsPlaceAndQuestionsOnlyTheLastCrumb() {
        let trail: FinderPathBarView = FinderPathBarView(
            folderURL: URL(fileURLWithPath: "/Users/teacher/Sites/ICS3U website"), lastCrumbIsQuestioned: true
        )
        XCTAssertEqual(trail.ancestorPaths.last, "/Users/teacher/Sites/ICS3U website")
        XCTAssertEqual(trail.ancestorPaths.count, 5)
        for index in 0..<4 {
            XCTAssertFalse(trail.crumbIsQuestioned(at: index))
        }
        XCTAssertTrue(trail.crumbIsQuestioned(at: 4))
        XCTAssertNotNil(NSImage(systemSymbolName: "folder.badge.questionmark", accessibilityDescription: nil))
    }

    // MARK: - Choosing

    func testCancelPutsTheMenuBackAndChangesNothing() async throws {
        let page: Page = Page(try makeConfiguration())
        let before: NSDictionary = NSDictionary(dictionary: page.configuration.values)
        let chooser: HeldChooser = HeldChooser()
        let choice: DeployFolderChoice = DeployFolderChoice(ask: chooser.ask)
        let view: PublishingChoiceView = choiceView(page, choice)

        view.shownTargetBinding.wrappedValue = "local_folder"
        XCTAssertEqual(view.shownTargetBinding.wrappedValue, "local_folder", "the menu shows the choice meanwhile")
        XCTAssertEqual(page.configuration.deployTarget, "netlify", "nothing is set before a folder is chosen")
        await answer(chooser, nil, choice)
        XCTAssertEqual(view.shownTargetBinding.wrappedValue, "netlify")

        view.toggleBinding(forType: "local_folder").wrappedValue = true
        XCTAssertTrue(view.toggleBinding(forType: "local_folder").wrappedValue)
        await answer(chooser, nil, choice)
        XCTAssertFalse(view.toggleBinding(forType: "local_folder").wrappedValue)

        XCTAssertEqual(chooser.timesAsked, 2)
        XCTAssertEqual(NSDictionary(dictionary: page.configuration.values), before)
    }

    /// The folder and the destination arrive together, in the settings on
    /// screen NOW: the course was read again while the chooser was open, as
    /// Edit > Undo does, and the copy left behind is not written to.
    func testAChosenFolderGoesToTheReloadedCourseAsOneChange() async throws {
        let page: Page = Page(try makeConfiguration())
        let chosen: URL = try makeFolder("site")
        let chooser: HeldChooser = HeldChooser()
        let choice: DeployFolderChoice = DeployFolderChoice(ask: chooser.ask)
        let host: TableHost = TableHost(PageView(page: page, choice: choice))
        defer {
            host.close()
        }
        XCTAssertTrue(choice.window === host.window, "the chooser is a sheet on this window")

        choiceView(page, choice).shownTargetBinding.wrappedValue = "local_folder"
        let leftBehind: CourseConfiguration = page.configuration
        page.configuration = try makeConfiguration()
        host.pump()
        page.changesSeen = 0
        await answer(chooser, chosen.path, choice)
        host.pump()

        XCTAssertEqual(page.configuration.deployTarget, "local_folder")
        XCTAssertEqual(page.configuration.deployFolderPath, chosen.path)
        XCTAssertEqual(page.changesSeen, 1, "one change, so one Undo step")
        XCTAssertEqual(leftBehind.deployTarget, "netlify")
        XCTAssertEqual(leftBehind.deployFolderPath, "")
        XCTAssertNil(choice.asking)
    }

    func testTheAdditionalCopyIsSwitchedOnWithItsFolderAndChosenAgain() async throws {
        let page: Page = Page(try makeConfiguration())
        let chooser: HeldChooser = HeldChooser()
        let choice: DeployFolderChoice = DeployFolderChoice(ask: chooser.ask)
        let host: TableHost = TableHost(PageView(page: page, choice: choice))
        defer {
            host.close()
        }
        choiceView(page, choice).toggleBinding(forType: "local_folder").wrappedValue = true
        await answer(chooser, "/first", choice)
        host.pump()
        XCTAssertEqual(page.configuration.additionalDeployTargets, [
            CourseConfiguration.AdditionalDeployTarget(type: "local_folder", path: "/first"),
        ])
        XCTAssertEqual(page.changesSeen, 1)
        choice.choose(for: .additional)
        await answer(chooser, "/second", choice)
        host.pump()
        XCTAssertEqual(page.configuration.additionalDeployTargets, [
            CourseConfiguration.AdditionalDeployTarget(type: "local_folder", path: "/second"),
        ])
    }

    /// With a folder already kept, the menu goes back to it with no chooser.
    func testAFolderAlreadyKeptOpensNoChooser() throws {
        let page: Page = Page(try makeConfiguration())
        page.configuration.deployFolderPath = "/Users/teacher/Sites"
        let chooser: HeldChooser = HeldChooser()
        let choice: DeployFolderChoice = DeployFolderChoice(ask: chooser.ask)
        choiceView(page, choice).shownTargetBinding.wrappedValue = "local_folder"
        XCTAssertNil(choice.asking)
        XCTAssertEqual(page.configuration.deployTarget, "local_folder")
    }

    /// A folder that opens is never grey, because a grey one cannot be gone
    /// through to a usable folder inside it; Choose refuses it instead.
    func testTheChooserGreysOnlyWhatCannotBeOpenedAndRefusesWhatCannotBeWrittenTo() throws {
        let rule: DeployFolderChooserRule = DeployFolderChooserRule()
        let good: URL = try makeFolder("good")
        let locked: URL = try makeFolder("locked")
        let inside: URL = try makeFolder("locked/mine")
        try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: locked.path)
        for folder in [good, locked, inside] {
            XCTAssertTrue(rule.panel(self, shouldEnable: folder), folder.lastPathComponent)
        }
        XCTAssertNoThrow(try rule.panel(self, validate: good))
        XCTAssertNoThrow(try rule.panel(self, validate: inside))
        XCTAssertThrowsError(try rule.panel(self, validate: locked)) { error in
            XCTAssertEqual(
                error.localizedDescription, CourseConfiguration.deployFolderProblem(forPath: locked.path),
                "the chooser says the sentence there is for it"
            )
        }

        try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: locked.path)
        XCTAssertFalse(rule.panel(self, shouldEnable: locked), "a folder that cannot be opened is grey")
    }

    /// The chooser belongs to its window, so other windows stay usable.
    func testTheChooserIsASheetOnItsWindow() throws {
        let source: String = try String(
            contentsOf: repositoryRoot.appendingPathComponent(
                "mac-app/QuartzTeachers/Views/CourseSettings/DeployFolderChoice.swift"
            ),
            encoding: .utf8
        )
        XCTAssertTrue(source.contains("await panel.beginSheetModal(for: window)"))
        XCTAssertFalse(source.contains("runModal"))
    }

    // MARK: - What is not there

    func testNoTextFieldTakesAFolder() throws {
        let sources: URL = repositoryRoot.appendingPathComponent("mac-app/QuartzTeachers")
        let choice: String = try String(
            contentsOf: sources.appendingPathComponent("Views/CourseSettings/PublishingChoiceView.swift"), encoding: .utf8
        )
        XCTAssertFalse(choice.contains("TextField("))
        XCTAssertFalse(choice.contains("TextEditor("))
        for name in ["Views/Wizard/NewCourseWizardView.swift", "Views/CourseSettings/CourseSettingsView.swift"] {
            let source: String = try String(contentsOf: sources.appendingPathComponent(name), encoding: .utf8)
            XCTAssertTrue(source.contains("PublishingChoiceView("), name)
            XCTAssertFalse(source.contains("text: $deployFolderPath"), name)
            XCTAssertFalse(source.contains("text: $configuration.deployFolderPath"), name)
        }
    }

    func testAMissingAccountIDIsSaidOnlyInTheNewCourseWindow() {
        let missing: String? = CourseConfiguration.cloudflareAccountProblem(forID: "")
        let malformed: String? = CourseConfiguration.cloudflareAccountProblem(forID: "abc")
        XCTAssertNil(CloudflareDetailFields(
            cloudflareAccountID: "", accountProblem: missing, accountIDMayWait: false
        ).saidProblem)
        XCTAssertEqual(CloudflareDetailFields(
            cloudflareAccountID: "", accountProblem: missing, accountIDMayWait: true
        ).saidProblem, missing)
        XCTAssertEqual(CloudflareDetailFields(
            cloudflareAccountID: "abc", accountProblem: malformed, accountIDMayWait: false
        ).saidProblem, malformed)
    }

    // MARK: - Helpers

    private func makeFolder(_ name: String) throws -> URL {
        let folder: URL = root.appendingPathComponent(name)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        return folder
    }

    private func makeLockedFolder() throws -> URL {
        let folder: URL = try makeFolder("locked")
        try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: folder.path)
        return folder
    }

    /// Saves the course's settings, deploying into `folder`.
    private func save(_ course: Course, deployingInto folder: URL) throws {
        course.configuration.deployTarget = "local_folder"
        course.configuration.deployFolderPath = folder.path
        _ = try course.configuration.write(to: course.directoryURL.appendingPathComponent("course_config.json"))
    }

    /// Runs the main run loop until `condition` holds, for at most 10 seconds.
    private func runUntil(_ condition: () -> Bool) -> Bool {
        let end: Date = Date(timeIntervalSinceNow: 10)
        while Date() < end {
            if condition() {
                return true
            }
            runLoop(for: 0.02)
        }
        return condition()
    }

    private func runLoop(for seconds: TimeInterval) {
        RunLoop.main.run(until: Date(timeIntervalSinceNow: seconds))
    }

    /// A course's settings read from its file, deploying to Netlify.
    private func makeConfiguration() throws -> CourseConfiguration {
        let file: URL = root.appendingPathComponent("course_config.json")
        if !FileManager.default.fileExists(atPath: file.path) {
            try #"{"course_code": "EXC2O", "deploy_target": "netlify"}"#.write(to: file, atomically: true, encoding: .utf8)
        }
        return try CourseConfiguration(contentsOf: file)
    }

    private func choiceView(_ page: Page, _ choice: DeployFolderChoice) -> PublishingChoiceView {
        let bindable: Bindable<Page> = Bindable(page)
        return PublishingChoiceView(
            deployTarget: bindable.configuration.deployTarget,
            deployFolderPath: bindable.configuration.deployFolderPath,
            cloudflareAccountID: "",
            additionalDeployTargets: bindable.configuration.additionalDeployTargets,
            folderChoice: choice
        )
    }

    /// Lets the chooser open, answers it, and lets the answer arrive.
    private func answer(_ chooser: HeldChooser, _ path: String?, _ choice: DeployFolderChoice) async {
        // The asking is one hop on this actor; a chooser never asked for
        // fails here rather than waiting for ever.
        for _ in 0..<1000 where !chooser.isWaiting {
            await Task.yield()
        }
        XCTAssertTrue(chooser.isWaiting, "no chooser was opened")
        chooser.answer(path)
        for _ in 0..<1000 where choice.asking != nil && choice.picked == nil {
            await Task.yield()
        }
    }

    private func deployIsAvailable(_ watch: DeployFolderWatch) -> Bool {
        return SectionDetailView.deployIsAvailable(
            run: SectionRuns.shared.deploy(folder: root, courseCode: "EXC2O", sectionNumber: 1),
            folderPath: root.path,
            courseCode: "EXC2O",
            sectionNumber: 1,
            isBeingCopied: false,
            folderIsGettingReady: false,
            heldElsewhere: false,
            deployFoldersAreUsable: watch.foldersAreUsable
        )
    }
}
