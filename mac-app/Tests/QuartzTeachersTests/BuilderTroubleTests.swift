import SwiftUI
import XCTest
@testable import QuartzTeachers

/// The website builder could not be used (#969): what each launcher prints
/// is read as the right trouble, and the words are the approved ones
/// (drawing 12 of the third prototype page).
final class BuilderTroubleTests: XCTestCase {

    // MARK: - Stored properties

    /// The end of a run whose builder never started, as the launchers print it.
    static let didNotStart: String = """
    ▶️  Starting the website builder…
    > exiting, status={Running:false Degraded:false Exiting:true Errors:[] SSHLocalPort:0}
    FATA[0001] error starting vm: error at 'starting': exit status 1
    ⏳ Waiting for the website builder to be ready…
    🔁 The website builder isn't answering yet — restarting it…
    ❌ The website builder did not start.
       Restart this Mac, then try again.
    """

    static let cannotRun: String = """
    🐳 Setting up this Mac…
    ❌ This Mac can't run the website builder.
       The builder needs a feature that this Mac does not have. This happens when macOS is
       running inside another computer's virtual machine.
       Open your working folder in Plantoir on another Mac.
    """

    // MARK: - Functions

    @MainActor
    func testEachEndingIsReadAsItsOwnTrouble() {
        XCTAssertEqual(BuilderTrouble.reading(BuilderTroubleTests.didNotStart), .couldNotStart)
        XCTAssertEqual(BuilderTrouble.reading(BuilderTroubleTests.cannotRun), .cannotRunHere)
        XCTAssertNil(BuilderTrouble.reading("▶️  Starting the website builder…\nTraceback (most recent call last):"))
    }

    /// Restarting does not mend a Mac that is offline.
    @MainActor
    func testAMacThatIsOfflineIsToldThatInstead() {
        let output: String = "curl: (6) Could not resolve host: github.com\n" + BuilderTroubleTests.didNotStart
        XCTAssertNil(BuilderTrouble.reading(output))
        XCTAssertEqual(
            FailureExplainer.explanation(in: output),
            "Your computer couldn't reach the internet. Check your connection, then try again."
        )
    }

    /// The launchers print the lines the app looks for, all three the same.
    @MainActor
    func testTheLaunchersPrintTheWordsReadHere() throws {
        let repository: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
        for launcher in ["setup.sh", "preview.sh", "deploy.sh"] {
            let text: String = try String(contentsOf: repository.appendingPathComponent(launcher), encoding: .utf8)
            XCTAssertTrue(text.contains("echo \"❌ \(BuilderTrouble.couldNotStartMarker)\""), launcher)
            XCTAssertTrue(text.contains("echo \"❌ \(BuilderTrouble.cannotRunHereMarker)\""), launcher)
        }
    }

    @MainActor
    func testTheWordsForACourseThatWasNotMade() {
        XCTAssertEqual(BuilderTrouble.couldNotStart.title, "The website builder could not start.")
        XCTAssertEqual(BuilderTrouble.couldNotStart.paragraphs(for: .newCourse(named: "ICS3U")), [
            "ICS3U was not added.",
            "Restarting the Mac usually fixes this.",
            "If it happens again, choose Report a Problem… from the Help menu.",
        ])
        XCTAssertEqual(BuilderTrouble.cannotRunHere.title, "This Mac can’t run the website builder.")
        XCTAssertEqual(BuilderTrouble.cannotRunHere.paragraphs(for: .newCourse(named: "ICS3U")), [
            "ICS3U was not added.",
            "The builder needs a feature that this Mac does not have. This happens when macOS is running inside another computer’s virtual machine.",
            "Open your working folder in Plantoir on another Mac.",
        ])
        XCTAssertEqual(
            BuilderTrouble.couldNotStart.paragraphs(for: .exampleCourse).first, "The example course was not added."
        )
        // A course made for reference has its own sentence under the panel.
        XCTAssertEqual(
            BuilderTrouble.couldNotStart.paragraphs(for: .newCourse(named: nil)).first,
            "Restarting the Mac usually fixes this."
        )
    }

    @MainActor
    func testTheWordsForAPreviewAndForAnythingElse() {
        XCTAssertEqual(BuilderTrouble.couldNotStart.paragraphs(for: .preview(course: "ICS3U")), [
            "Restarting the Mac usually fixes this. Then open ICS3U and choose Preview.",
            "If it happens again, choose Report a Problem… from the Help menu.",
        ])
        XCTAssertEqual(BuilderTrouble.couldNotStart.paragraphs(for: .other), [
            "Restarting the Mac usually fixes this.",
            "If it happens again, choose Report a Problem… from the Help menu.",
        ])
    }

    /// What the assistant answers with, and what the problem report records.
    @MainActor
    func testTheReasonInOneLine() {
        XCTAssertEqual(
            FailureExplainer.explanation(in: BuilderTroubleTests.didNotStart),
            "The website builder could not start. Restarting the Mac usually fixes this. "
            + "If it happens again, choose Report a Problem… from the Help menu."
        )
        XCTAssertEqual(
            FailureExplainer.explanation(in: BuilderTroubleTests.cannotRun),
            BuilderTrouble.cannotRunHere.explanation(for: .other)
        )
    }

    /// The panel takes the words up only for a task that failed this way:
    /// never for one still running, stopped on purpose, or failed otherwise.
    @MainActor
    func testThePanelShowsItOnlyForATaskThatFailedThisWay() {
        let runner: ScriptRunner = ScriptRunner()
        runner.receiveOutput(BuilderTroubleTests.didNotStart + "\n")
        let panel: TaskProgressView = TaskProgressView(runner: runner, title: "Adding the example course")
        runner.isRunning = true
        XCTAssertNil(panel.builderTrouble)
        runner.isRunning = false
        runner.lastExitCode = 1
        XCTAssertEqual(panel.builderTrouble, .couldNotStart)
        runner.wasStoppedByUser = true
        XCTAssertNil(panel.builderTrouble)
        runner.wasStoppedByUser = false
        runner.lastExitCode = 0
        XCTAssertNil(panel.builderTrouble)
    }

    /// Both forms, as they are drawn, keep to the panel's width and wrap.
    @MainActor
    func testThePanelFitsTheSheet() {
        for trouble in [BuilderTrouble.couldNotStart, BuilderTrouble.cannotRunHere] {
            let host: NSHostingView = NSHostingView(
                rootView: BuilderTroubleView(trouble: trouble, task: .newCourse(named: "ICS3U")).frame(width: 520)
            )
            host.layoutSubtreeIfNeeded()
            XCTAssertGreaterThan(host.fittingSize.height, 80)
            XCTAssertLessThan(host.fittingSize.height, 220)
        }
    }
}
