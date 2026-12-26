import SwiftUI
import XCTest
@testable import QuartzTeachers

/// The message that Cloudflare has no room, the list of old websites and the
/// question before one is deleted (#723, rulings 103 and 244.1):
/// `shared-rules.json` → `fullCloudflareAccount`.
@MainActor
final class DeleteAnOldWebsiteTests: XCTestCase {

    // MARK: - Helpers

    static let refusal: String = """
         Cloudflare said: Cloudflare API error 400: (Cloudflare's own words)
        ❌ ICS3U Section 1 was not deployed. Your Cloudflare account has no room for another website. Each section uses one every year.
           Delete a website you no longer need, such as one from an earlier year. Its address will stop working.
           Then choose Deploy again.

        """

    /// A section's deploy to Cloudflare that ended as `output` says.
    func endedDeploy(output: String, exitCode: Int32) -> MultiDestinationDeployRunner {
        let deploy: MultiDestinationDeployRunner = MultiDestinationDeployRunner()
        var leg: MultiDestinationDeployRunner.Leg = MultiDestinationDeployRunner.Leg(
            destination: CourseConfiguration.DeployDestination(type: "cloudflare_pages", path: "")
        )
        leg.runner.transcript.append(rawText: output)
        leg.runner.lastExitCode = exitCode
        leg.isFinished = true
        leg.succeeded = exitCode == 0
        deploy.legs = [leg]
        return deploy
    }

    func paragraphs(_ deploy: MultiDestinationDeployRunner) -> String? {
        let panel: FullCloudflareAccountPanel = FullCloudflareAccountPanel(
            deployRun: deploy, workingFolder: FileManager.default.temporaryDirectory, done: {}
        )
        return panel.paragraphs(shown: deploy.activeRunner)
    }

    /// A working folder whose class left one website for each name behind.
    func workingFolder(leaving names: [String]) throws -> URL {
        let folder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("delete-an-old-website-\(UUID().uuidString)", isDirectory: true)
        let records: URL = folder.appendingPathComponent("courses/ICS3U/.cloudflare_sites")
        try FileManager.default.createDirectory(at: records, withIntermediateDirectories: true)
        removeWhenTestEnds(folder)
        try Data("{\"course_code\": \"ICS3U\"}".utf8).write(to: folder.appendingPathComponent("courses/ICS3U/course_config.json"))
        var year: Int = 2000
        for name in names {
            year += 1
            try Data("{\"name\": \"\(name)\"}".utf8).write(
                to: records.appendingPathComponent("section1.previous-\(year)-08-25_101500.json")
            )
        }
        return folder
    }

    /// The list opened from the message, its first row chosen, and Delete
    /// Website pressed; the question is then up.
    func askAboutTheFirst(_ deleting: DeletingAnOldWebsite) async throws -> OldWebsite {
        await deleting.openFromTheMessage()
        XCTAssertTrue(deleting.isListOpen)
        XCTAssertNil(deleting.chosen, "a row is chosen before the teacher chose one")
        let first: OldWebsite = try XCTUnwrap(deleting.websites.first)
        deleting.chosenID = first.id
        deleting.askAboutTheChosen()
        XCTAssertFalse(deleting.isListOpen, "two sheets at once")
        XCTAssertNil(deleting.askedAbout, "the question before the list has gone")
        deleting.theListHasGone()
        XCTAssertEqual(deleting.askedAbout, first)
        return first
    }

    // MARK: - What the panel shows

    /// The message shows for a deploy Cloudflare refused for want of room.
    func testTheRefusalForWantOfRoomShowsTheMessage() throws {
        let shown: String = try XCTUnwrap(paragraphs(endedDeploy(output: DeleteAnOldWebsiteTests.refusal, exitCode: 1)))
        XCTAssertTrue(shown.hasPrefix("ICS3U Section 1 was not deployed."))
        XCTAssertTrue(shown.hasSuffix("Then choose Deploy again."))
    }

    /// And for nothing else. MUST FAIL if any of these brings the message.
    func testNoOtherEndingShowsTheMessage() {
        XCTAssertNil(paragraphs(endedDeploy(output: "Netlify API error 429\n", exitCode: 1)), "another failure")
        XCTAssertNil(paragraphs(endedDeploy(output: DeleteAnOldWebsiteTests.refusal, exitCode: 0)), "a deploy that worked")

        let cancelled: MultiDestinationDeployRunner = endedDeploy(output: DeleteAnOldWebsiteTests.refusal, exitCode: 1)
        cancelled.activeRunner.wasCancelled = true
        XCTAssertNil(paragraphs(cancelled), "a cancel")

        let stopped: MultiDestinationDeployRunner = endedDeploy(output: DeleteAnOldWebsiteTests.refusal, exitCode: 1)
        stopped.wasStoppedByUser = true
        XCTAssertNil(paragraphs(stopped), "a stop")

        // What sharing unit plans prints has a message of its own.
        XCTAssertNil(paragraphs(endedDeploy(
            output: "❌ Your Cloudflare account has no room for another website.\n   On Cloudflare, delete a website.\n", exitCode: 1
        )), "a share of unit plans")

        // Another of the course's destinations was reached.
        let several: MultiDestinationDeployRunner = endedDeploy(output: DeleteAnOldWebsiteTests.refusal, exitCode: 1)
        var folder: MultiDestinationDeployRunner.Leg = MultiDestinationDeployRunner.Leg(
            destination: CourseConfiguration.DeployDestination(type: "local_folder", path: "/tmp/site")
        )
        folder.isFinished = true
        folder.succeeded = true
        several.legs.append(folder)
        XCTAssertNil(paragraphs(several), "a deploy that reached another destination")
    }

    /// Only the deploy's panel is given the message: a preview's and a
    /// share's are not.
    func testOnlyTheDeploysPanelIsGivenTheMessage() throws {
        let runner: ScriptRunner = ScriptRunner()
        XCTAssertNil(TaskProgressView(runner: runner, title: "Previewing").fullCloudflareAccount)
        var given: Int = 0
        let app: URL = UserFacingLabelWordsTests.macAppRoot().appendingPathComponent("QuartzTeachers/Views")
        for file in UserFacingLabelWordsTests.swiftFiles(under: app) {
            let text: String = try String(contentsOf: file, encoding: .utf8)
            given += text.components(separatedBy: "fullCloudflareAccount: fullCloudflareAccountPanel").count - 1
        }
        XCTAssertEqual(given, 1)
    }

    // MARK: - The buttons

    /// The buttons' order and their defaults are the contract's.
    func testTheButtonsAndTheirDefaultsAreTheContracts() throws {
        let message: [String: Any] = try WorkLeaseLivenessTests.sharedRules(["fullCloudflareAccount", "message"])
        var expected: [String] = []
        for key in try XCTUnwrap(message["buttons"] as? [String]) {
            expected.append(try XCTUnwrap(message[key] as? String))
        }
        var drawn: [String] = []
        for choice in FullCloudflareAccountMessage.Choice.allCases {
            drawn.append(choice.title)
        }
        XCTAssertEqual(drawn, expected)
        let theDefault: String = try XCTUnwrap(message["defaultButton"] as? String)
        XCTAssertEqual(FullCloudflareAccountMessage.defaultChoice.title, message[theDefault] as? String)
        XCTAssertNotNil(URL(string: FullCloudflareAccountWording.openCloudflareAddress))
        let list: [String: Any] = try WorkLeaseLivenessTests.sharedRules(["fullCloudflareAccount", "list"])
        XCTAssertEqual(list["defaultButton"] as? String, "deleteButton")
        let question: [String: Any] = try WorkLeaseLivenessTests.sharedRules(["fullCloudflareAccount", "confirmation"])
        XCTAssertTrue(question["defaultButton"] is NSNull, "the question has a default button now")
    }

    /// Greyed while there is no website to delete, and greyed again after
    /// the last one is deleted.
    func testTheButtonIsGreyedWhenTheListWouldBeEmpty() async throws {
        _ = useThrowawayTrail(prefix: "delete-an-old-website-trail")
        let none: DeletingAnOldWebsite = DeletingAnOldWebsite(workingFolder: try workingFolder(leaving: []))
        await none.readTheList()
        XCTAssertFalse(none.canOpenTheList)
        await none.openFromTheMessage()
        XCTAssertFalse(none.isListOpen, "an empty list was opened")

        let host: StandInOldWebsiteHost = StandInOldWebsiteHost(answers: [nil])
        let deleting: DeletingAnOldWebsite = DeletingAnOldWebsite(
            workingFolder: try workingFolder(leaving: ["ics3u-s1-2024"]), makeHost: { return host }
        )
        await deleting.readTheList()
        XCTAssertTrue(deleting.canOpenTheList)
        _ = try await askAboutTheFirst(deleting)
        deleting.goAhead()
        await deleting.theQuestionHasGone()
        XCTAssertEqual(host.asked(), ["ics3u-s1-2024"])
        XCTAssertFalse(deleting.canOpenTheList)
        XCTAssertFalse(deleting.isListOpen, "a delete that worked opens nothing")
    }

    // MARK: - The question

    /// Nothing is deleted without the question's Delete Website: Cancel asks
    /// Cloudflare nothing, and the list comes back with the row chosen.
    func testCancelInTheQuestionDeletesNothingAndGoesBackToTheList() async throws {
        let host: StandInOldWebsiteHost = StandInOldWebsiteHost(answers: [])
        let deleting: DeletingAnOldWebsite = DeletingAnOldWebsite(
            workingFolder: try workingFolder(leaving: ["ics3u-s1-2023", "ics3u-s1-2024"]), makeHost: { return host }
        )
        let asked: OldWebsite = try await askAboutTheFirst(deleting)
        XCTAssertEqual(host.asked(), [], "deleted before the question was answered")
        deleting.cancelTheQuestion()
        await deleting.theQuestionHasGone()
        XCTAssertEqual(host.asked(), [])
        XCTAssertTrue(deleting.isListOpen)
        XCTAssertEqual(deleting.chosen, asked)
        XCTAssertEqual(deleting.websites.count, 2)

        // Cancel in the list ends it: no question.
        deleting.closeTheList()
        deleting.theListHasGone()
        XCTAssertNil(deleting.askedAbout)
    }

    /// A delete that fails: the list again, the website still in it and
    /// chosen, and nothing new. When the alert's words come (`wordsOwed`
    /// leaves the contract) this test goes red, so the alert is not
    /// forgotten: it goes in `DeletingAnOldWebsite.wasNotDeleted`.
    func testAFailedDeleteLeavesTheListAsItWas() async throws {
        _ = useThrowawayTrail(prefix: "delete-an-old-website-trail")
        let whenItFails: [String: Any] = try WorkLeaseLivenessTests.sharedRules(["fullCloudflareAccount", "whenItFails"])
        XCTAssertNotNil(whenItFails["wordsOwed"], "The words are here: build the alert.")
        let refused: OldWebsiteNotDeleted = OldWebsiteNotDeleted(why: "did not answer", cloudflareSaid: [])
        let host: StandInOldWebsiteHost = StandInOldWebsiteHost(answers: [refused])
        let deleting: DeletingAnOldWebsite = DeletingAnOldWebsite(
            workingFolder: try workingFolder(leaving: ["ics3u-s1-2023", "ics3u-s1-2024"]), makeHost: { return host }
        )
        let asked: OldWebsite = try await askAboutTheFirst(deleting)
        deleting.goAhead()
        XCTAssertNil(deleting.askedAbout)
        await deleting.theQuestionHasGone()
        XCTAssertEqual(host.asked(), [asked.name], "asked more than once, or not at all")
        XCTAssertTrue(deleting.isListOpen)
        XCTAssertEqual(deleting.chosen, asked)
        XCTAssertEqual(deleting.websites.count, 2)
        XCTAssertFalse(deleting.isDeleting)
    }

    // MARK: - Done

    /// Done hides this ending, even over an older preview's output, and not
    /// the next deploy's.
    func testDoneHidesThisEndingAndNotTheNextDeploys() {
        let run: SectionDeployRun = SectionDeployRun()
        run.runner.legs = endedDeploy(output: DeleteAnOldWebsiteTests.refusal, exitCode: 1).legs
        run.runner.startedAt = Date(timeIntervalSince1970: 1_790_000_000)
        run.noteEnded()
        XCTAssertTrue(consoleIsShown(run, hidingEnding: nil))
        let hidden: Int = run.endings
        XCTAssertFalse(consoleIsShown(run, hidingEnding: hidden), "Done left the panel up")
        run.runner.isRunning = true
        XCTAssertTrue(consoleIsShown(run, hidingEnding: hidden))
        run.runner.isRunning = false
        run.noteEnded()
        XCTAssertTrue(consoleIsShown(run, hidingEnding: hidden), "the next deploy's ending is hidden")
    }

    /// The Website tab over a preview that printed something earlier.
    func consoleIsShown(_ run: SectionDeployRun, hidingEnding: Int?) -> Bool {
        return SectionDetailView.consoleIsShown(
            isBusy: run.isBusy, previewHasOutput: true, showsDeployProgress: true,
            deployRun: run, hidingEnding: hidingEnding
        )
    }

    // MARK: - Sizes

    /// The longest list keeps its buttons on the smallest screen, and the
    /// message fits its window.
    func testTheListAndTheMessageFit() async throws {
        var names: [String] = []
        for number in 1...40 {
            names.append("ics3u-s1-\(number)-quillfeather")
        }
        let deleting: DeletingAnOldWebsite = DeletingAnOldWebsite(workingFolder: try workingFolder(leaving: names))
        await deleting.readTheList()
        XCTAssertEqual(deleting.websites.count, 40)
        let height: CGFloat = PageTablesSheetTests.fittingSize(of: DeleteAnOldWebsiteSheet(deleting: deleting)).height
        XCTAssertLessThanOrEqual(height, CopyPageChecklist.tallestSheet, "the list is \(height) points")

        let deploy: MultiDestinationDeployRunner = endedDeploy(output: DeleteAnOldWebsiteTests.refusal, exitCode: 1)
        let panel: TaskProgressView = TaskProgressView(
            runner: deploy.activeRunner, title: "Deploying ICS3U-S1",
            fullCloudflareAccount: FullCloudflareAccountPanel(
                deployRun: deploy, workingFolder: deleting.workingFolder, done: {}
            )
        )
        let hostingView: NSHostingView = NSHostingView(rootView: AnyView(panel))
        hostingView.frame = NSRect(x: 0, y: 0, width: 800, height: 720)
        hostingView.layoutSubtreeIfNeeded()
        XCTAssertLessThanOrEqual(hostingView.fittingSize.height, 721)
    }
}
