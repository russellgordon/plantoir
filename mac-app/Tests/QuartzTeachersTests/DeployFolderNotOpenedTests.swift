import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// A deploy that stopped at a folder Plantoir could not open (#870, ruling
/// 209.23): the build's line is read, the words are the contract's
/// (`shared-rules.json` → `folderNotOpened`), and the sheet comes up over the
/// section. `scripts/test_folder_not_opened.py` holds the build's half.
@MainActor
final class DeployFolderNotOpenedTests: XCTestCase {

    // MARK: - Types

    /// The section page as the main window gives it.
    struct Page: View {

        // MARK: - Stored properties

        let workspace: WorkspaceModel

        // MARK: - Body

        var body: some View {
            if let course = workspace.selectedCourse {
                SectionDetailView(course: course, sectionNumber: 1)
                    .environment(workspace)
            }
        }
    }

    // MARK: - Stored properties

    /// What the build prints when it stops.
    private let stopped: String = """
    ❌ Plantoir could not open the folder “Labs”, so the website was left as it was.
    PLANTOIR_FOLDER_NOT_OPENED: {"course": "ICS3U", "section": 1, "folder": "Handouts/Labs"}
    """

    // MARK: - Computed properties

    private var trail: String {
        return ActivityTrail.store.activityText(includingPrompts: true)
    }

    // MARK: - Functions

    override func setUp() async throws {
        useThrowawayTrail(prefix: "folder-not-opened-trail")
        CourseActivity.reset()
    }

    override func tearDown() async throws {
        CourseActivity.reset()
    }

    /// A deploy whose build ended by failing with `output`.
    private func aFailedLeg(_ output: String) -> MultiDestinationDeployRunner.Leg {
        var leg: MultiDestinationDeployRunner.Leg = MultiDestinationDeployRunner.Leg(
            destination: CourseConfiguration.DeployDestination(type: "netlify", path: "")
        )
        leg.runner.receiveOutput(output + "\n")
        leg.runner.lastExitCode = 1
        leg.isFinished = true
        leg.buildFailed = true
        return leg
    }

    func testEveryReadingCaseInTheContract() throws {
        let block: [String: Any] = try SharedRulesContractTests.section("folderNotOpened")
        let reading: [String: Any] = try XCTUnwrap(block["readingCases"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(reading["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 5)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let output: String = try XCTUnwrap(testCase["output"] as? String, name)
            let found: DeployFolderNotOpened? = DeployFolderNotOpened.reading(output)
            XCTAssertEqual(found?.folder, testCase["folder"] as? String, name)
            XCTAssertEqual(found?.folderName, testCase["nameShown"] as? String, name)
            let explained: [String: String]? = testCase["explained"] as? [String: String]
            XCTAssertEqual(FailureExplainer.explanation(in: output), explained?["mac"], name)
        }
    }

    func testTheWordsAreTheContracts() throws {
        let block: [String: Any] = try SharedRulesContractTests.section("folderNotOpened")
        let words: [String: Any] = try XCTUnwrap(block["words"] as? [String: Any])
        let marker: [String: Any] = try XCTUnwrap(block["marker"] as? [String: Any])
        let title: String = try XCTUnwrap(words["title"] as? String)
        XCTAssertEqual(
            DeployFolderNotOpened.title(course: "ICS3U", section: "1"),
            title.replacingOccurrences(of: "{course}", with: "ICS3U").replacingOccurrences(of: "{section}", with: "1")
        )
        let found: DeployFolderNotOpened = try XCTUnwrap(DeployFolderNotOpened.reading(stopped))
        let reason: String = try XCTUnwrap(words["reason"] as? String)
        XCTAssertEqual(found.reason, reason.replacingOccurrences(of: "{folder}", with: "Labs"))
        XCTAssertEqual((words["advice"] as? [String: String])?["mac"], DeployFolderNotOpened.advice)
        XCTAssertEqual((words["showInFileManager"] as? [String: String])?["mac"], DeployFolderNotOpened.showInFinder)
        XCTAssertEqual(words["done"] as? String, DeployFolderNotOpened.done)
        XCTAssertEqual(marker["prefix"] as? String, DeployFolderNotOpened.markerPrefix)
        XCTAssertEqual(marker["trailLine"] as? String, DeployFolderNotOpened.trailSentence)
        XCTAssertTrue(BuildMarkerLine.isMachineLine(stopped.components(separatedBy: "\n")[1]))
    }

    /// A deploy watched in the window leaves one line, without the folder's name.
    func testADeployInTheWindowLeavesItsLineOnTheTrail() {
        let runner: ScriptRunner = ScriptRunner()
        runner.receiveOutput(stopped + "\n")
        XCTAssertTrue(trail.contains("ICS3U/1 · " + DeployFolderNotOpened.trailSentence), trail)
        XCTAssertFalse(trail.contains("Labs"), trail)
    }

    /// A deploy set for later is read from its log.
    func testADeploySetForLaterLeavesItsLineOnTheTrail() throws {
        let home: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("folder-not-opened-\(UUID().uuidString)", isDirectory: true)
        TemporaryFolders.removeWhenThisTestEnds(home)
        let label: String = ScheduledDeploy.legacyAgentLabel(courseCode: "ICS3U", sectionNumber: 1) + ".0a1b2c3d"
        let log: URL = ScheduledDeploy.logURL(label: label, inHomeFolder: home)
        try FileManager.default.createDirectory(at: log.deletingLastPathComponent(), withIntermediateDirectories: true)
        try (stopped + "\n").write(to: log, atomically: true, encoding: .utf8)
        ScheduledDeploy.recordFolderProblems(
            label: label,
            section: (courseDirectory: home, courseCode: "ICS3U", sectionNumber: 1),
            fromByteOffset: 0,
            inHomeFolder: home
        )
        XCTAssertTrue(trail.contains("ICS3U/1 · " + DeployFolderNotOpened.trailSentence), trail)
    }

    /// An assistant that asked for the deploy hears why, not "could not be built".
    func testAnAssistantIsToldTheReason() throws {
        let answer: AssistSiteWorkResult = try XCTUnwrap(MultiDestinationDeployRunner.answerWhenTheBuildDidNotFinish(
            course: "ICS3U", section: "1", firstLeg: aFailedLeg(stopped)
        ))
        XCTAssertFalse(answer.succeeded)
        XCTAssertEqual(
            answer.message,
            "ICS3U Section 1 was not deployed. Plantoir could not open the folder “Labs”, so the website was left "
            + "as it was. " + DeployFolderNotOpened.advice
        )
    }

    /// The panel's words and the kept record's come from the console, which
    /// holds the sentence and not the machine line.
    func testTheConsoleStillSaysWhy() throws {
        let runner: ScriptRunner = aFailedLeg(stopped).runner
        XCTAssertFalse(runner.transcript.displayText.contains(DeployFolderNotOpened.markerPrefix))
        let found: DeployFolderNotOpened = try XCTUnwrap(runner.folderNotOpened)
        XCTAssertEqual(runner.failureExplanation, found.explanation)
    }

    /// Only for a run that failed this way, and only until a view has shown it.
    func testARunHandsTheFolderToOneViewOnly() {
        let run: SectionDeployRun = SectionDeployRun()
        run.runner.legs = [aFailedLeg(stopped)]
        XCTAssertNil(run.folderNotOpenedToShow(), "the run has not ended")
        run.noteEnded()
        XCTAssertEqual(run.folderNotOpenedToShow()?.folder, "Handouts/Labs")
        run.noteEndingShown()
        XCTAssertNil(run.folderNotOpenedToShow())

        let stoppedByTheTeacher: MultiDestinationDeployRunner.Leg = aFailedLeg(stopped)
        stoppedByTheTeacher.runner.wasStoppedByUser = true
        run.runner.legs = [stoppedByTheTeacher]
        run.noteEnded()
        XCTAssertNil(run.folderNotOpenedToShow())
    }

    /// The deploy's ending puts the sheet over the section, Done is its
    /// default button, and Return closes it.
    func testTheSheetComesUpOverTheSectionAndReturnIsDone() async throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.workspaceURL = made.root
        workspace.reloadCourses(keepingUnsavedEdits: true)
        workspace.selection = SidebarSelection.section("ICS3U", 1)
        let size: NSSize = NSSize(width: 900, height: 700)
        let origin: NSPoint = TableHost.offScreenOrigin(for: size)
        let window: OffScreenWindow = OffScreenWindow(
            contentRect: NSRect(origin: origin, size: size), styleMask: [.titled], backing: .buffered, defer: false
        )
        window.isReleasedWhenClosed = false
        window.animationBehavior = .none
        SheetsHungOffScreenStayThere.install()
        window.contentView = NSHostingView(rootView: Page(workspace: workspace))
        window.setFrameOrigin(origin)
        window.orderFrontRegardless()
        defer {
            if let sheet = window.attachedSheet {
                window.endSheet(sheet)
            }
            window.contentView = nil
            window.close()
        }
        let run: SectionDeployRun = SectionRuns.shared.deploy(folder: made.root, courseCode: "ICS3U", sectionNumber: 1)
        run.runner.legs = [aFailedLeg(stopped)]

        let begins: XCTNSNotificationExpectation = XCTNSNotificationExpectation(
            name: NSWindow.willBeginSheetNotification, object: window
        )
        run.noteEnded()
        await fulfillment(of: [begins], timeout: 30)

        let sheet: NSWindow = try XCTUnwrap(window.attachedSheet, "no sheet came up")
        XCTAssertFalse(TableHost.isOnAScreen(sheet.frame), "the sheet reached a display")
        let returnKey: NSEvent = try XCTUnwrap(NSEvent.keyEvent(
            with: .keyDown, location: .zero, modifierFlags: [], timestamp: 0, windowNumber: sheet.windowNumber,
            context: nil, characters: "\r", charactersIgnoringModifiers: "\r", isARepeat: false, keyCode: 36
        ))
        let ends: XCTNSNotificationExpectation = XCTNSNotificationExpectation(
            name: NSWindow.didEndSheetNotification, object: window
        )
        XCTAssertTrue(sheet.performKeyEquivalent(with: returnKey), "Return reached no button")
        await fulfillment(of: [ends], timeout: 30)
    }

    /// Show in Finder selects the folder itself, wherever it is in the course.
    func testTheFolderShownIsTheOneThatCouldNotBeOpened() throws {
        let found: DeployFolderNotOpened = try XCTUnwrap(DeployFolderNotOpened.reading(stopped))
        let course: URL = URL(fileURLWithPath: "/w/courses/ICS3U", isDirectory: true)
        XCTAssertEqual(found.folderURL(inCourseAt: course).path, "/w/courses/ICS3U/Handouts/Labs")
    }

    /// The sheet keeps its width and shows all of its words.
    func testTheSheetIsAsWideAsItsWordsNeed() throws {
        let found: DeployFolderNotOpened = try XCTUnwrap(DeployFolderNotOpened.reading(stopped))
        let host: NSHostingView<DeployFolderNotOpenedSheet> = NSHostingView(rootView: DeployFolderNotOpenedSheet(
            found: found, courseName: "ICS3U", courseDirectory: URL(fileURLWithPath: "/w/courses/ICS3U")
        ))
        host.layoutSubtreeIfNeeded()
        XCTAssertEqual(host.fittingSize.width, 460, accuracy: 1)
        XCTAssertGreaterThan(host.fittingSize.height, 150)
        XCTAssertLessThan(host.fittingSize.height, 300)
    }
}
