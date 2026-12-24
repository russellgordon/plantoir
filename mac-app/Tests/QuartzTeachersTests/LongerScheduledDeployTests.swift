import SwiftUI
import XCTest
@testable import QuartzTeachers

/// The first scheduled deploy after an update takes longer, and the teacher
/// is told (#836): `contracts/shared-rules.json` →
/// `firstScheduledDeployAfterAnUpdate`.
///
/// Folders of the test's own, a pretend launcher, nothing scheduled.
@MainActor
final class LongerScheduledDeployTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = URL(fileURLWithPath: "/")

    /// The builder's name the pretend launcher answers with.
    static let recipe: String = "teaching-quartz:src-1234abcd"

    // MARK: - Set up

    override func setUp() async throws {
        try await super.setUp()
        root = RealHome.forFiles.appendingPathComponent("plantoir-836-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
        let created: URL = root
        let previousStore: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent("trail"))
        addTeardownBlock {
            await MainActor.run {
                ActivityTrail.store = previousStore
            }
            try? FileManager.default.removeItem(at: created)
        }
    }

    // MARK: - The rule and the words

    func testEveryCaseShowsTheLineTheContractSays() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try Self.rule()["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 13)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let given: [String: Any] = try XCTUnwrap(testCase["given"] as? [String: Any])
            let isSet: String = try XCTUnwrap(given["deployIsSet"] as? String)
            let builder: String = try XCTUnwrap(given["builder"] as? String)
            let line: LongerScheduledDeploy.Line = LongerScheduledDeploy.line(
                deployIsSet: try XCTUnwrap(LongerScheduledDeploy.DeployIsSet(rawValue: isSet), name),
                anotherProgramIsDeployingTheSection:
                    try XCTUnwrap(given["anotherProgramIsDeployingTheSection"] as? Bool),
                builder: try XCTUnwrap(BuilderWarmUp.Readiness(rawValue: builder), name)
            )
            XCTAssertEqual(line.rawValue, try XCTUnwrap(testCase["expect"] as? String), name)
        }
    }

    func testTheWordsAreTheContracts() throws {
        let wording: [String: String] = try XCTUnwrap(try Self.rule()["wording"] as? [String: String])
        let ours: [String: String] = [
            "before": LongerScheduledDeploy.before,
            "getReadyNowButton": LongerScheduledDeploy.getReadyNowButton,
            "gettingReady": LongerScheduledDeploy.gettingReady,
            "couldNotFinish": LongerScheduledDeploy.couldNotFinish,
            "couldNotFinishWhatToDo": LongerScheduledDeploy.couldNotFinishWhatToDo,
            "tryAgainButton": LongerScheduledDeploy.tryAgainButton,
            "whileItRuns": LongerScheduledDeploy.whileItRuns,
            "afterwards": LongerScheduledDeploy.afterwards
        ]
        XCTAssertEqual(ours, wording)
    }

    func testTheTimeIsRoundedDownAndAShortOneIsNotMentioned() throws {
        let theTime: [String: Any] = try XCTUnwrap(try Self.rule()["theTime"] as? [String: Any])
        for testCase in try XCTUnwrap(theTime["cases"] as? [[String: Any]]) {
            let seconds: Double = try XCTUnwrap(testCase["seconds"] as? Double)
            XCTAssertEqual(LongerScheduledDeploy.timeWords(seconds: seconds), testCase["expect"] as? String, "\(seconds)")
        }
        let marker: [String: Any] = try XCTUnwrap(theTime["marker"] as? [String: Any])
        XCTAssertEqual(LongerScheduledDeploy.builtMarkerPrefix, try XCTUnwrap(marker["prefix"] as? String))
        XCTAssertTrue(BuildMarkerLine.isMachineLine("PLANTOIR_BUILDER_BUILT: 58"), "the console would show it")
    }

    // MARK: - The builder's readiness

    func testAnOfflineLaunchIsNotReadyAndGetReadyNowMakesItReady() async throws {
        let builder: BuilderWarmUp = BuilderWarmUp(recordURL: recordURL, runLauncher: Self.launcher(succeeds: true))
        XCTAssertEqual(builder.readiness, .notKnownYet)
        await builder.warmUp(network: Self.offline)
        XCTAssertEqual(builder.readiness, .notReady)
        await builder.getReadyForTheTeacher()
        XCTAssertEqual(builder.readiness, .ready)
    }

    func testGetReadyNowThatFailsSaysSoAndTheBackgroundRunDoesNot() async throws {
        let builder: BuilderWarmUp = BuilderWarmUp(recordURL: recordURL, runLauncher: Self.launcher(succeeds: false))
        await builder.warmUp(network: Self.online)
        XCTAssertEqual(builder.readiness, .notReady, "the background run says nothing of its own")
        await builder.getReadyForTheTeacher()
        XCTAssertEqual(builder.readiness, .couldNotFinish)
        XCTAssertFalse(builder.isGettingReady)
    }

    func testABuilderAlreadyRecordedIsReadyAndNothingRuns() async throws {
        try writeTheRecord(Self.recipe)
        let builder: BuilderWarmUp = BuilderWarmUp(recordURL: recordURL, runLauncher: Self.launcher(succeeds: false))
        await builder.warmUp(network: Self.offline)
        XCTAssertEqual(builder.readiness, .ready)
    }

    /// A preview or a deploy, from any program, writes the record: the line
    /// goes by that event, with no clock.
    func testAnotherLaunchersRecordMakesItReadyByItself() async throws {
        let builder: BuilderWarmUp = BuilderWarmUp(recordURL: recordURL, runLauncher: Self.launcher(succeeds: true))
        await builder.warmUp(network: Self.offline)
        let changed: XCTestExpectation = expectation(description: "the folder's change arrived")
        changed.assertForOverFulfill = false
        let watch: FolderChanges = FolderChanges(folder: recordURL.deletingLastPathComponent())
        watch.start {
            builder.readTheRecordAgain()
            if builder.readiness == .ready {
                changed.fulfill()
            }
        }
        try writeTheRecord("teaching-quartz:src-99999999")
        builder.readTheRecordAgain()
        XCTAssertEqual(builder.readiness, .notReady, "another recipe's builder is not this one")
        try writeTheRecord(Self.recipe)
        await fulfillment(of: [changed], timeout: 10)
        watch.stop()
        XCTAssertEqual(builder.readiness, .ready)
    }

    // MARK: - Whether a deploy is set

    func testADeploySetForLaterIsToldFromOneWhoseMomentHasCome() throws {
        let agents: URL = root.appendingPathComponent("LaunchAgents")
        let workingFolder: URL = root.appendingPathComponent("workspace")
        try FileManager.default.createDirectory(at: agents, withIntermediateDirectories: true)
        try FileManager.default.createDirectory(
            at: workingFolder.appendingPathComponent("courses/ICS3U"), withIntermediateDirectories: true
        )
        ScheduledDeploy.launchAgentsDirectoryOverride = agents
        defer { ScheduledDeploy.launchAgentsDirectoryOverride = nil }
        let now: Date = Date()
        func isSet(section: Int) -> LongerScheduledDeploy.DeployIsSet {
            return LongerScheduledDeploy.deployIsSet(
                courseCode: "ICS3U", sectionNumber: section, inWorkingFolder: workingFolder, now: now
            )
        }
        XCTAssertEqual(isSet(section: 1), .no)
        try writeAgent(in: agents, workingFolder: workingFolder, when: now.addingTimeInterval(3600))
        XCTAssertEqual(isSet(section: 1), .later)
        XCTAssertEqual(isSet(section: 2), .no)
        try writeAgent(in: agents, workingFolder: workingFolder, when: now.addingTimeInterval(-60))
        XCTAssertEqual(isSet(section: 1), .itsMomentHasCome)
    }

    // MARK: - Afterwards

    func testTheTimeIsTheCopyThatChangedSomethingAndEachBuilding() {
        var report: ScheduledRunFolderRefresh.Report = ScheduledRunFolderRefresh.Report()
        report.seconds = 5
        let log: String = "a line\nPLANTOIR_BUILDER_BUILT: 58\nPLANTOIR_BUILDER_BUILT: x\n"
        XCTAssertEqual(LongerScheduledDeploy.secondsLonger(toolsCopy: report, log: log), 58, "a copy that changed nothing")
        report.launchersRefreshed = ["setup.sh"]
        XCTAssertEqual(LongerScheduledDeploy.secondsLonger(toolsCopy: report, log: log), 63)
        XCTAssertEqual(LongerScheduledDeploy.secondsLonger(toolsCopy: nil, log: ""), 0)
    }

    func testTheRunsTimeJoinsItsRecordAndTheNotice() throws {
        let now: Date = Date()
        let yesterday: Date = Date(timeIntervalSince1970: (now.timeIntervalSince1970 - 86_400).rounded())
        try record(.succeeded, writtenAt: yesterday)
        XCTAssertFalse(add(70, since: now), "an earlier run's record is not this run's")
        XCTAssertTrue(add(70, since: yesterday.addingTimeInterval(-30)))
        let outcome: ScheduledPublishOutcome.Stopped = try XCTUnwrap(read())
        XCTAssertEqual(outcome.destination, "Cloudflare Pages")
        XCTAssertEqual(outcome.secondsLonger, 70)
        XCTAssertEqual(outcome.when, yesterday, "the record keeps the moment the run wrote it")

        let notice: ScheduledPublishNoticeView = ScheduledPublishNoticeView(
            outcome: outcome, course: "ICS3U", sectionNumber: 1, dismiss: {}
        )
        XCTAssertEqual(
            notice.sentence,
            "ICS3U Section 1 deployed on its own to Cloudflare Pages. Your website has the new pages. "
            + "It took 1 minute longer because Plantoir had been updated."
        )
        XCTAssertFalse(
            ScheduledPublishNotice.body(for: outcome, course: "ICS3U", section: 1).contains("longer"),
            "the system notification keeps its words"
        )
    }

    func testAShortTimeOrAFailedRunAddsNothing() throws {
        let now: Date = Date()
        try record(.succeeded, writtenAt: now)
        XCTAssertFalse(add(9, since: now))
        XCTAssertNil(try XCTUnwrap(read()).secondsLonger)
        try record(.didNotFinish, writtenAt: now)
        XCTAssertFalse(add(70, since: now))
        ScheduledPublishOutcome.clear(inHomeFolder: root, course: "ICS3U", section: 1, folderID: "deadbeef")
        XCTAssertFalse(add(70, since: now), "a record dismissed meanwhile does not come back")
        XCTAssertNil(read())
    }

    /// The run hands over its copy's report and its own part of the log,
    /// after the wrapper ends.
    func testTheRunMeasuresAfterItsWrapperEnds() throws {
        let body: String = try DeployWhileItsSectionDeploysTests.runScheduledSource()
        let kept: Range<String.Index> = try XCTUnwrap(body.range(of: "toolsCopy = refresh"))
        let ended: Range<String.Index> = try XCTUnwrap(body.range(of: "process.waitUntilExit()"))
        let added: Range<String.Index> = try XCTUnwrap(body.range(of: "ScheduledPublishOutcome.addSecondsLonger("))
        let announced: Range<String.Index> = try XCTUnwrap(body.range(of: "announceThenLeave("))
        XCTAssertLessThan(kept.lowerBound, ended.lowerBound)
        XCTAssertLessThan(ended.lowerBound, added.lowerBound)
        XCTAssertLessThan(added.lowerBound, announced.lowerBound)
    }

    // MARK: - The line itself

    func testEachLineHasItsButtonOrNone() {
        let buttons: [(line: LongerScheduledDeploy.Line, title: String?)] = [
            (line: .before, title: "Get Ready Now"),
            (line: .gettingReady, title: nil),
            (line: .couldNotFinish, title: "Try Again"),
            (line: .whileItRuns, title: nil)
        ]
        for expected in buttons {
            let view: LongerScheduledDeployNoticeView = LongerScheduledDeployNoticeView(line: expected.line, getReady: {})
            XCTAssertEqual(view.buttonTitle, expected.title, expected.line.rawValue)
            // Squeezed as a split view measures a column, no sentence may
            // claim its height at a character per line (#211).
            let controller: NSHostingController = NSHostingController(rootView: view)
            let claimed: CGFloat = controller.sizeThatFits(in: NSSize(width: 1, height: 0)).height
            XCTAssertLessThanOrEqual(claimed, ProgressViewSizeTests.squeezedHeightBound, expected.line.rawValue)
        }
    }

    /// The line stands above the section's website, and both watches start
    /// with the app.
    func testTheLineIsInTheSectionAndItsWatchesStart() throws {
        let section: String = try AccessibilityNamesTests.source("Views/Section/SectionDetailView.swift")
        let ours: Range<String.Index> = try XCTUnwrap(section.range(of: "            longerScheduledDeployNotice\n"))
        let tabs: Range<String.Index> = try XCTUnwrap(section.range(of: "SectionTabContent(showing:"))
        XCTAssertLessThan(ours.lowerBound, tabs.lowerBound)
        let app: String = try AccessibilityNamesTests.source("App/AppDelegate.swift")
        XCTAssertTrue(app.contains("ScheduledDeployJobsWatcher.shared.start()"))
        let builder: String = try AccessibilityNamesTests.source("Models/BuilderWarmUp.swift")
        XCTAssertTrue(builder.contains("watch.start { [weak self] in\n            self?.readTheRecordAgain()"))
    }

    // MARK: - Helpers

    var recordURL: URL {
        return BuilderWarmUp.recordURL(inHomeFolder: root)
    }

    static func rule() throws -> [String: Any] {
        return try WorkLeaseLivenessTests.sharedRules(["firstScheduledDeployAfterAnUpdate"])
    }

    @Sendable nonisolated static func offline() async -> BuilderWarmUp.NetworkState {
        return .offline
    }

    @Sendable nonisolated static func online() async -> BuilderWarmUp.NetworkState {
        return .online
    }

    /// A launcher that names the recipe, and gets it ready or does not.
    static func launcher(succeeds: Bool) -> @Sendable (String) async -> BuilderWarmUp.LauncherOutcome {
        let name: String = recipe
        return { (flag: String) async -> BuilderWarmUp.LauncherOutcome in
            if flag == BuilderWarmUp.tagFlag {
                return BuilderWarmUp.LauncherOutcome(status: 0, output: "BUILDER_TAG=\(name)\n", why: "")
            }
            if succeeds {
                return BuilderWarmUp.LauncherOutcome(status: 0, output: "BUILDER_READY=\(name)\n", why: "")
            }
            return BuilderWarmUp.LauncherOutcome(status: 1, output: "", why: "stopped with 1")
        }
    }

    func writeTheRecord(_ name: String) throws {
        try FileManager.default.createDirectory(
            at: recordURL.deletingLastPathComponent(), withIntermediateDirectories: true
        )
        try (name + "\n").write(to: recordURL, atomically: true, encoding: .utf8)
    }

    func record(_ kind: ScheduledPublishOutcome.Kind, writtenAt moment: Date) throws {
        let url: URL = ScheduledPublishOutcome.recordURL(
            inHomeFolder: root, course: "ICS3U", section: 1, folderID: "deadbeef"
        )
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try (kind.rawValue + "\nCloudflare Pages\n").write(to: url, atomically: true, encoding: .utf8)
        try FileManager.default.setAttributes([.modificationDate: moment], ofItemAtPath: url.path)
    }

    func read() -> ScheduledPublishOutcome.Stopped? {
        return ScheduledPublishOutcome.stopped(inHomeFolder: root, course: "ICS3U", section: 1, folderID: "deadbeef")
    }

    func add(_ seconds: Double, since started: Date) -> Bool {
        return ScheduledPublishOutcome.addSecondsLonger(
            seconds, writtenSince: started, inHomeFolder: root, course: "ICS3U", section: 1, folderID: "deadbeef"
        )
    }

    /// The parts of a job's plist the reader needs.
    func writeAgent(in agents: URL, workingFolder: URL, when: Date) throws {
        let label: String = ScheduledDeploy.agentLabel(
            courseCode: "ICS3U", sectionNumber: 1, workingFolder: workingFolder
        )
        let plist: [String: Any] = [
            "Label": label,
            "WorkingDirectory": workingFolder.path,
            "ProgramArguments": [
                "/Applications/Plantoir.app/Contents/MacOS/Plantoir", ScheduledDeploy.runFlag, "/tmp/\(label).sh",
                ScheduledDeploy.sectionFlag, workingFolder.path, "ICS3U", "1"
            ],
            "EnvironmentVariables": [ScheduledDeploy.scheduledForKey: ISO8601DateFormatter().string(from: when)]
        ]
        let data: Data = try PropertyListSerialization.data(fromPropertyList: plist, format: .xml, options: 0)
        try data.write(to: agents.appendingPathComponent("\(label).plist"))
    }
}
