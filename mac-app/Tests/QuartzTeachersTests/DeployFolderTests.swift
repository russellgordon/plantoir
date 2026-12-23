import AppKit
import SwiftUI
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
            let row: DeployFolderRow = DeployFolderRow(path: path)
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
                let watch: DeployFolderWatch = DeployFolderWatch()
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
            XCTAssertFalse(deployIsAvailable(watch), "gone, after \(name.rawValue)")
            try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            centre.post(name: name, object: nil)
            XCTAssertTrue(deployIsAvailable(watch), "back, after \(name.rawValue)")
        }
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

    func testTheChooserGreysWhatCannotBeWrittenTo() throws {
        let rule: WritableFoldersOnly = WritableFoldersOnly()
        let locked: URL = try makeLockedFolder()
        XCTAssertTrue(rule.panel(self, shouldEnable: try makeFolder("good")))
        XCTAssertFalse(rule.panel(self, shouldEnable: locked))
        XCTAssertThrowsError(try rule.panel(self, validate: locked))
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
