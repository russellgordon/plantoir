import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// A deploy or a preview that stopped at a folder Plantoir could not open
/// (#870, rulings 209.23 and 211.4): the build's line is read, the words are the contract's
/// (`shared-rules.json` → `folderNotOpened`), and the sheet comes up over the
/// section. `scripts/test_folder_not_opened.py` holds the build's half.
@MainActor
final class CourseFolderNotOpenedTests: XCTestCase {

    // MARK: - Types

    /// The section page as the main window gives it.
    struct Page: View {

        // MARK: - Stored properties

        let workspace: WorkspaceModel
        let previewRunner: ScriptRunner

        // MARK: - Body

        var body: some View {
            if let course = workspace.selectedCourse {
                SectionDetailView(course: course, sectionNumber: 1, previewRunner: previewRunner)
                    .environment(workspace)
            }
        }
    }

    // MARK: - Stored properties

    /// What the build prints when it stops.
    private let stopped: String = """
    ❌ Plantoir could not open the folder “Labs”, so the website was left as it was.
    PLANTOIR_FOLDER_NOT_OPENED: {"for": "deploy", "course": "ICS3U", "section": 1, "folder": "Handouts/Labs"}
    """

    private let previewStopped: String = """
    ❌ Plantoir could not open the folder “Labs”.
    PLANTOIR_FOLDER_NOT_OPENED: {"for": "preview", "course": "ICS3U", "section": 1, "folder": "Handouts/Labs"}
    """

    // MARK: - Computed properties

    private var trail: String {
        return ActivityTrail.store.activityText(includingPrompts: true)
    }

    // MARK: - Functions

    override func setUp() async throws {
        useThrowawayTrail(prefix: "folder-not-opened-trail")
        CourseActivity.reset()
        SectionCoverage.shared.reset()
        SectionProblems.shared.reset()
    }

    override func tearDown() async throws {
        CourseActivity.reset()
        SectionCoverage.shared.reset()
        SectionProblems.shared.reset()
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
        XCTAssertGreaterThanOrEqual(cases.count, 8)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let output: String = try XCTUnwrap(testCase["output"] as? String, name)
            let found: CourseFolderNotOpened? = CourseFolderNotOpened.reading(output)
            XCTAssertEqual(found?.folder, testCase["folder"] as? String, name)
            XCTAssertEqual(found?.purpose.rawValue, testCase["for"] as? String, name)
            XCTAssertEqual(found?.folderName, testCase["nameShown"] as? String, name)
            let explained: [String: String]? = testCase["explained"] as? [String: String]
            XCTAssertEqual(FailureExplainer.explanation(in: output), explained?["mac"], name)
        }
    }

    func testTheWordsAreTheContracts() throws {
        let block: [String: Any] = try SharedRulesContractTests.section("folderNotOpened")
        let words: [String: Any] = try XCTUnwrap(block["words"] as? [String: Any])
        let marker: [String: Any] = try XCTUnwrap(block["marker"] as? [String: Any])
        let previewWords: [String: Any] = try XCTUnwrap(words["preview"] as? [String: Any])
        for (output, itsWords) in [(stopped, words), (previewStopped, previewWords)] {
            let found: CourseFolderNotOpened = try XCTUnwrap(CourseFolderNotOpened.reading(output))
            let title: String = try XCTUnwrap(itsWords["title"] as? String)
            XCTAssertEqual(
                found.title(course: "ICS3U", section: "1"),
                title.replacingOccurrences(of: "{course}", with: "ICS3U")
                    .replacingOccurrences(of: "{section}", with: "1")
            )
            let reason: String = try XCTUnwrap(itsWords["reason"] as? String)
            XCTAssertEqual(found.reason, reason.replacingOccurrences(of: "{folder}", with: "Labs"))
            XCTAssertEqual((itsWords["advice"] as? [String: String])?["mac"], found.advice)
        }
        XCTAssertEqual((words["showInFileManager"] as? [String: String])?["mac"], CourseFolderNotOpened.showInFinder)
        XCTAssertEqual(words["done"] as? String, CourseFolderNotOpened.done)
        XCTAssertEqual(marker["prefix"] as? String, CourseFolderNotOpened.markerPrefix)
        XCTAssertEqual(marker["trailLine"] as? String, CourseFolderNotOpened.trailSentence)
        XCTAssertTrue(BuildMarkerLine.isMachineLine(stopped.components(separatedBy: "\n")[1]))
    }

    /// A deploy watched in the window leaves one line, without the folder's name.
    func testADeployInTheWindowLeavesItsLineOnTheTrail() {
        let runner: ScriptRunner = ScriptRunner()
        runner.receiveOutput(stopped + "\n")
        XCTAssertTrue(trail.contains("ICS3U/1 · " + CourseFolderNotOpened.trailSentence), trail)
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
        XCTAssertTrue(trail.contains("ICS3U/1 · " + CourseFolderNotOpened.trailSentence), trail)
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
            + "as it was. " + CourseFolderNotOpened.advice(for: .deploy)
        )
    }

    /// An assistant's rebuild builds as a deploy does, but nobody was
    /// deploying: it hears a preview's words.
    func testAnAssistantsRebuildIsSaidAsAPreview() throws {
        let folder: CourseFolderNotOpened = try XCTUnwrap(
            CourseFolderNotOpened.reading(theEndOf: aFailedLeg(stopped).runner)
        )
        XCTAssertEqual(
            AssistSiteWorkResult.previewStopped(at: folder, course: "ICS3U", section: "1").message,
            "ICS3U Section 1 could not be previewed. Plantoir could not open the folder “Labs”. "
            + CourseFolderNotOpened.advice(for: .preview)
        )
    }

    /// A deploy set for later names the folder wherever its ending is shown;
    /// any other build that did not finish keeps its sentence, and so does a
    /// record another run wrote.
    func testADeploySetForLaterSaysWhichFolder() throws {
        let block: [String: Any] = try SharedRulesContractTests.section("folderNotOpened")
        let scheduled: [String: Any] = try XCTUnwrap(block["scheduled"] as? [String: Any])
        let template: String = try XCTUnwrap(scheduled["sentence"] as? String)
        let found: CourseFolderNotOpened = try XCTUnwrap(CourseFolderNotOpened.reading(stopped))
        let expected: String = template
            .replacingOccurrences(of: "{title}", with: found.title(course: "ICS3U", section: "1"))
            .replacingOccurrences(of: "{reason}", with: found.reason)
            .replacingOccurrences(of: "{advice}", with: found.advice)

        let home: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("folder-not-opened-\(UUID().uuidString)", isDirectory: true)
        TemporaryFolders.removeWhenThisTestEnds(home)
        ScheduledPublishOutcome.recordStopped(
            ScheduledPublishOutcome.Stopped(
                kind: .buildDidNotFinish, destination: ScheduledPublishOutcome.buildDestinationName, when: Date()
            ),
            inHomeFolder: home, course: "ICS3U", section: 1, folderID: "deadbeef"
        )
        let now: Date = Date()
        XCTAssertFalse(add(log: "❌ another failure\n", since: now, home: home))
        XCTAssertFalse(add(log: stopped, since: now.addingTimeInterval(60), home: home), "another run's record")
        XCTAssertTrue(add(log: stopped, since: now, home: home))

        let outcome: ScheduledPublishOutcome.Stopped = try XCTUnwrap(ScheduledPublishOutcome.stopped(
            inHomeFolder: home, course: "ICS3U", section: 1, folderID: "deadbeef"
        ))
        XCTAssertEqual(outcome.kind, .buildDidNotFinish)
        XCTAssertTrue(outcome.kind.needsAttention)
        XCTAssertEqual(ScheduledPublishNotice.body(for: outcome, course: "ICS3U", section: 1), expected)
        let notice: ScheduledPublishNoticeView = ScheduledPublishNoticeView(
            outcome: outcome, course: "ICS3U", sectionNumber: 1, dismiss: {}
        )
        XCTAssertEqual(notice.sentence, expected)
    }

    /// `runScheduled` ends the process, so it is read rather than run: the
    /// folder comes from the run's own log, before the notification goes out.
    func testTheRunReadsItsOwnLogBeforeItTellsTheTeacher() throws {
        let source: String = try String(
            contentsOf: UserFacingLabelWordsTests.macAppRoot()
                .appendingPathComponent("QuartzTeachers/Models/ScheduledDeploy.swift"),
            encoding: .utf8
        )
        let run: Range<String.Index> = try XCTUnwrap(source.range(of: "static func runScheduled("))
        let kept: Range<String.Index> = try XCTUnwrap(source.range(
            of: "ScheduledPublishOutcome.addFolderNotOpened(\n"
                + "                    log: textOfLog(at: logURL(label: label), fromByteOffset: logSizeBeforeRunning)",
            range: run.upperBound..<source.endIndex
        ))
        XCTAssertNotNil(source.range(of: "announceThenLeave(", range: kept.upperBound..<source.endIndex))
        XCTAssertNil(source.range(of: "announceThenLeave(\n                courseCode: courseCode",
                                  range: run.upperBound..<kept.lowerBound))
    }

    private func add(log: String, since: Date, home: URL) -> Bool {
        return ScheduledPublishOutcome.addFolderNotOpened(
            log: log, writtenSince: since, inHomeFolder: home, course: "ICS3U", section: 1, folderID: "deadbeef"
        )
    }

    /// The panel's words and the kept record's come from the console, which
    /// holds the sentence and not the machine line.
    func testTheConsoleStillSaysWhy() throws {
        let runner: ScriptRunner = aFailedLeg(stopped).runner
        XCTAssertFalse(runner.transcript.displayText.contains(CourseFolderNotOpened.markerPrefix))
        let found: CourseFolderNotOpened = try XCTUnwrap(runner.folderNotOpened)
        XCTAssertEqual(runner.failureExplanation, found.explanation)
    }

    /// Only for a run that failed this way, and only until a view has shown
    /// the sheet: a teacher who left while it waited still gets it.
    func testARunHandsTheFolderToOneViewOnly() {
        let run: SectionDeployRun = SectionDeployRun()
        run.runner.legs = [aFailedLeg(stopped)]
        XCTAssertNil(run.folderNotOpenedToShow(), "the run has not ended")
        run.noteEnded()
        XCTAssertEqual(run.folderNotOpenedToShow()?.folder, "Handouts/Labs")
        run.noteEndingShown()
        XCTAssertNotNil(run.folderNotOpenedToShow(), "the ending was seen, its sheet was not")
        run.noteFolderNotOpenedShown()
        XCTAssertNil(run.folderNotOpenedToShow())

        let stoppedByTheTeacher: MultiDestinationDeployRunner.Leg = aFailedLeg(stopped)
        stoppedByTheTeacher.runner.wasStoppedByUser = true
        run.runner.legs = [stoppedByTheTeacher]
        run.noteEnded()
        XCTAssertNil(run.folderNotOpenedToShow())
    }

    func testADeploysSheetComesUpOverTheSectionAndReturnIsDone() async throws {
        try await theSheetComesUpAndReturnIsDone { (folder: URL, _: ScriptRunner) in
            let run: SectionDeployRun = SectionRuns.shared.deploy(folder: folder, courseCode: "ICS3U", sectionNumber: 1)
            run.runner.legs = [self.aFailedLeg(self.stopped)]
            run.noteEnded()
        }
    }

    func testAPreviewsSheetComesUpOverTheSectionAndReturnIsDone() async throws {
        try await theSheetComesUpAndReturnIsDone { (_: URL, previewRunner: ScriptRunner) in
            previewRunner.receiveOutput(self.previewStopped + "\n")
            previewRunner.lastExitCode = 1
        }
    }

    /// While the Coverage tab shows, the sheet waits (`coverageTab.tab` →
    /// `alertsWait`), and comes up when the teacher leaves the tab. To see
    /// each fail: drop `!alertsWaitForCoverage` from its branch of
    /// `showAVerbResultIfWaiting` (the sheet covers the tab), or drop the call
    /// in `raiseWhatWaitedForCoverage` (it never comes up).
    func testADeploysSheetWaitsWhileCoverageShows() async throws {
        try await theSheetComesUpAndReturnIsDone(whileCoverageShows: true) { (folder: URL, _: ScriptRunner) in
            let run: SectionDeployRun = SectionRuns.shared.deploy(folder: folder, courseCode: "ICS3U", sectionNumber: 1)
            run.runner.legs = [self.aFailedLeg(self.stopped)]
            run.noteEnded()
        }
    }

    func testAPreviewsSheetWaitsWhileCoverageShows() async throws {
        try await theSheetComesUpAndReturnIsDone(whileCoverageShows: true) { (_: URL, previewRunner: ScriptRunner) in
            previewRunner.receiveOutput(self.previewStopped + "\n")
            previewRunner.lastExitCode = 1
        }
    }

    /// Gives the course an expectation page, so that its page has a Coverage
    /// tab, and chooses that tab.
    private func chooseCoverage(in workspace: WorkspaceModel, root: URL) throws {
        let course: Course = try XCTUnwrap(workspace.selectedCourse)
        let curriculum: URL = course.directoryURL.appendingPathComponent("Curriculum", isDirectory: true)
        try FileManager.default.createDirectory(at: curriculum, withIntermediateDirectories: true)
        try Data("An expectation.".utf8).write(to: curriculum.appendingPathComponent("A1.1.md"))
        course.configuration.sharedFolders = ["Concepts", "Curriculum"]
        course.configuration.curriculumFolders = ["Curriculum"]
        let coverage: SectionCoverage = SectionCoverage.shared
        coverage.reload(folder: root, course: course, sectionNumber: 1)
        XCTAssertTrue(coverage.showsTheTab(coverage.key(folder: root, course: course, sectionNumber: 1)))
        SectionProblems.shared.show(.coverage, folder: root, courseCode: "ICS3U", sectionNumber: 1)
    }

    /// Notes one more ending of the section's deploy and waits until the page
    /// has taken it, so everything that happened before it has been taken too.
    private func thePageTakesAnotherEnding(root: URL) async {
        let run: SectionDeployRun = SectionRuns.shared.deploy(folder: root, courseCode: "ICS3U", sectionNumber: 1)
        let taken: XCTestExpectation = XCTestExpectation(description: "the page took the ending")
        withObservationTracking {
            _ = run.endingShown
        } onChange: {
            taken.fulfill()
        }
        run.noteEnded()
        await fulfillment(of: [taken], timeout: 30)
    }

    /// `ending` puts the sheet over the section, Done is its default button,
    /// and Return closes it. With `whileCoverageShows`, the ending comes while
    /// the Coverage tab shows, and the sheet only when the tab is left.
    private func theSheetComesUpAndReturnIsDone(
        whileCoverageShows: Bool = false, after ending: (URL, ScriptRunner) -> Void
    ) async throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.workspaceURL = made.root
        workspace.reloadCourses(keepingUnsavedEdits: true)
        workspace.selection = SidebarSelection.section("ICS3U", 1)
        if whileCoverageShows {
            try chooseCoverage(in: workspace, root: made.root)
        }
        let previewRunner: ScriptRunner = ScriptRunner()
        let size: NSSize = NSSize(width: 900, height: 700)
        let origin: NSPoint = TableHost.offScreenOrigin(for: size)
        let window: OffScreenWindow = OffScreenWindow(
            contentRect: NSRect(origin: origin, size: size), styleMask: [.titled], backing: .buffered, defer: false
        )
        window.isReleasedWhenClosed = false
        window.animationBehavior = .none
        SheetsHungOffScreenStayThere.install()
        window.contentView = NSHostingView(rootView: Page(workspace: workspace, previewRunner: previewRunner))
        window.setFrameOrigin(origin)
        window.orderFrontRegardless()
        defer {
            if let sheet = window.attachedSheet {
                window.endSheet(sheet)
            }
            window.contentView = nil
            window.close()
        }
        if whileCoverageShows {
            // The page is drawn and answering before the build ends.
            await thePageTakesAnotherEnding(root: made.root)
            ending(made.root, previewRunner)
            // Two more endings taken: a sheet asked for would be up by now.
            await thePageTakesAnotherEnding(root: made.root)
            await thePageTakesAnotherEnding(root: made.root)
            XCTAssertNil(window.attachedSheet, "nothing a build raises comes up over the Coverage tab")
        }
        let begins: XCTNSNotificationExpectation = XCTNSNotificationExpectation(
            name: NSWindow.willBeginSheetNotification, object: window
        )
        if whileCoverageShows {
            SectionProblems.shared.show(.website, folder: made.root, courseCode: "ICS3U", sectionNumber: 1)
        } else {
            ending(made.root, previewRunner)
        }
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
        let found: CourseFolderNotOpened = try XCTUnwrap(CourseFolderNotOpened.reading(stopped))
        let course: URL = URL(fileURLWithPath: "/w/courses/ICS3U", isDirectory: true)
        XCTAssertEqual(found.folderURL(inCourseAt: course).path, "/w/courses/ICS3U/Handouts/Labs")
    }

    /// The sheet keeps its width and shows all of its words.
    func testTheSheetIsAsWideAsItsWordsNeed() throws {
        let found: CourseFolderNotOpened = try XCTUnwrap(CourseFolderNotOpened.reading(stopped))
        let host: NSHostingView<CourseFolderNotOpenedSheet> = NSHostingView(rootView: CourseFolderNotOpenedSheet(
            found: found, courseName: "ICS3U", courseDirectory: URL(fileURLWithPath: "/w/courses/ICS3U")
        ))
        host.layoutSubtreeIfNeeded()
        XCTAssertEqual(host.fittingSize.width, 460, accuracy: 1)
        XCTAssertGreaterThan(host.fittingSize.height, 150)
        XCTAssertLessThan(host.fittingSize.height, 300)
    }
}
