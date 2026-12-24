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
                itsScheduledDeployIsRunning: try XCTUnwrap(given["itsScheduledDeployIsRunning"] as? Bool, name),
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

    /// The launcher could not say the recipe's name at launch: the next
    /// record any launcher writes asks again, and only a changed one does.
    func testARecipeNotKnownAtLaunchIsAskedForWhenTheRecordChanges() async throws {
        let asked: LockedValue<Int> = LockedValue(0)
        let name: String = Self.recipe
        let builder: BuilderWarmUp = BuilderWarmUp(recordURL: recordURL) { (_: String) async -> BuilderWarmUp.LauncherOutcome in
            asked.change { (count: inout Int) -> Void in
                count += 1
            }
            if asked.value == 1 {
                return BuilderWarmUp.LauncherOutcome(status: 1, output: "", why: "stopped with 1")
            }
            return BuilderWarmUp.LauncherOutcome(status: 0, output: "BUILDER_TAG=\(name)\n", why: "")
        }
        await builder.warmUp(network: Self.offline)
        builder.readTheRecordAgain()
        XCTAssertEqual(asked.value, 1, "nothing changed, so nothing is asked")
        try writeTheRecord(Self.recipe)
        let ready: XCTestExpectation = expectation(description: "ready")
        withObservationTracking {
            _ = builder.readiness
        } onChange: {
            ready.fulfill()
        }
        builder.readTheRecordAgain()
        await fulfillment(of: [ready], timeout: 10)
        await Task.yield()
        XCTAssertEqual(builder.readiness, .ready)
    }

    /// The trail tells the teacher's press from the background run.
    func testTheTrailSaysWhoAsked() async throws {
        let builder: BuilderWarmUp = BuilderWarmUp(recordURL: recordURL, runLauncher: Self.launcher(succeeds: false))
        await builder.warmUp(network: Self.offline)
        await builder.getReadyForTheTeacher()
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertTrue(trail.contains("did not finish getting this Mac ready after Get Ready Now (stopped with 1, after "), trail)
        XCTAssertTrue(trail.contains("— the scheduled deploy will do it"), trail)
        XCTAssertFalse(trail.contains("did not finish getting this Mac ready in the background"), trail)
    }

    // MARK: - From the disk

    func testADeploySetForLaterShowsTheLineAndOneGoneByDoesNot() throws {
        let workingFolder: URL = try makeWorkingFolder()
        XCTAssertEqual(lineNow(workingFolder, leases: nil, builder: .notReady), .nothing)
        try writeAgent(in: agents, workingFolder: workingFolder, when: Date().addingTimeInterval(3600))
        XCTAssertEqual(lineNow(workingFolder, leases: nil, builder: .notReady), .before)
        XCTAssertEqual(lineNow(workingFolder, section: 2, leases: nil, builder: .notReady), .nothing)
        try writeAgent(in: agents, workingFolder: workingFolder, when: Date().addingTimeInterval(-60))
        XCTAssertEqual(lineNow(workingFolder, leases: nil, builder: .notReady), .nothing)
    }

    /// The review's H1. The run's script has removed the job's file, as its
    /// second line does, and the builder is still being built: the line is
    /// there. It goes when the run gives its lease back, heard as an event.
    func testTheLineStaysWhileTheRunWorksWithItsJobsFileGone() async throws {
        let workingFolder: URL = try makeWorkingFolder()
        let courses: URL = workingFolder.appendingPathComponent("courses")
        let run: Process = Process()
        run.executableURL = URL(fileURLWithPath: "/bin/sleep")
        run.arguments = ["120"]
        try run.run()
        defer { run.terminate() }
        let lease: URL = try writeRunsLease(for: run.processIdentifier, courses: courses, scheduled: true)
        // The window did not start the run, and a program's own child is
        // passed over (#962): so another process id stands for the window.
        let watcher: LeaseWatcher = LeaseWatcher(coursesDirectory: courses, ownPID: 99_999_999)
        watcher.start()
        defer { watcher.stop() }
        XCTAssertEqual(lineNow(workingFolder, leases: watcher, builder: .notReady), .whileItRuns)
        XCTAssertEqual(lineNow(workingFolder, section: 2, leases: watcher, builder: .notReady), .nothing)
        XCTAssertEqual(lineNow(workingFolder, leases: watcher, builder: .ready), .nothing, "the builder was built")

        try FileManager.default.removeItem(at: lease)
        let ended: Bool = await moves(watcher) {
            return self.lineNow(workingFolder, leases: watcher, builder: .notReady) == .nothing
        }
        XCTAssertTrue(ended, "the run ended and the line stayed")

        // Somebody else's deploy of the section does not say it is one set
        // for later.
        _ = try writeRunsLease(for: run.processIdentifier, courses: courses, scheduled: false)
        watcher.reread()
        XCTAssertTrue(watcher.aDeployIsRunning(forCourse: "ICS3U", section: 1))
        XCTAssertEqual(lineNow(workingFolder, leases: watcher, builder: .notReady), .nothing)
    }

    /// The run's own publish lease says what it is, and its build lease has
    /// no such line.
    func testTheRunsLeaseSaysItIsAScheduledDeploy() throws {
        let workingFolder: URL = try makeWorkingFolder()
        let answer: ScheduledDeploy.CourseWait = ScheduledDeploy.waitForTheCourse(
            courseCode: "ICS3U", coursesDirectory: workingFolder.appendingPathComponent("courses"), section: 1
        )
        guard case .goAhead(let leases, _, _) = answer else {
            return XCTFail("the course is free")
        }
        XCTAssertEqual(leases.count, 2)
        for lease in leases {
            let text: String = try String(contentsOf: lease, encoding: .utf8)
            let kind: String = try XCTUnwrap(WorkLeaseFiles.parse(fileName: lease.lastPathComponent)).kind
            XCTAssertEqual(text.hasSuffix("\nscheduled\n"), kind == WorkLeaseFiles.publishKind, text)
            XCTAssertEqual(
                WorkLeaseFiles.isAScheduledDeploy(ofALeaseOfKind: kind, text: text), kind == WorkLeaseFiles.publishKind
            )
            XCTAssertEqual(WorkLeaseFiles.sections(ofALeaseOfKind: kind, text: text)?.first?.section, 1)
        }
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
        let sidebar: String = try AccessibilityNamesTests.source("Views/SidebarView.swift")
        XCTAssertTrue(sidebar.contains("if BuilderWarmUp.shared.readiness == .gettingReadyByItself {"))
    }

    /// Every launcher writes the builder down and says how long it took; the
    /// Python tests run them (scripts/test_getting_ready_turn.py).
    func testEveryLauncherRecordsAndTimesTheBuilder() throws {
        let repository: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        for launcher in ["setup.sh", "preview.sh", "deploy.sh"] {
            let text: String = try String(contentsOf: repository.appendingPathComponent(launcher), encoding: .utf8)
            XCTAssertTrue(text.contains(
                "    echo \"\(LongerScheduledDeploy.builtMarkerPrefix) $((SECONDS - build_started))\"\n"
                + "    note_the_builder_is_ready \"$IMAGE\"\n"
            ), launcher)
            XCTAssertTrue(text.contains("/Plantoir/getting-ready/ready-for.txt\""), launcher)
        }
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

    var agents: URL {
        return root.appendingPathComponent("LaunchAgents")
    }

    /// A working folder with one course, and a folder of its own for jobs.
    func makeWorkingFolder() throws -> URL {
        let workingFolder: URL = root.appendingPathComponent("workspace")
        try FileManager.default.createDirectory(at: agents, withIntermediateDirectories: true)
        try FileManager.default.createDirectory(
            at: workingFolder.appendingPathComponent("courses/ICS3U"), withIntermediateDirectories: true
        )
        ScheduledDeploy.launchAgentsDirectoryOverride = agents
        addTeardownBlock {
            ScheduledDeploy.launchAgentsDirectoryOverride = nil
        }
        return workingFolder
    }

    func lineNow(
        _ workingFolder: URL, section: Int = 1, leases: LeaseWatcher?, builder: BuilderWarmUp.Readiness
    ) -> LongerScheduledDeploy.Line {
        return LongerScheduledDeploy.lineNow(
            courseCode: "ICS3U", sectionNumber: section, inWorkingFolder: workingFolder, leases: leases, builder: builder
        )
    }

    /// A publish lease of section 1 as another program writes one.
    func writeRunsLease(for pid: Int32, courses: URL, scheduled: Bool) throws -> URL {
        guard case .found(let name, _, let start) = ProcessLiveness.askTheProcessTable(pid: pid) else {
            throw CocoaError(.fileReadUnknown)
        }
        let moment: String = ProcessLiveness.leaseMomentText(Date())
        let entry: WorkLeaseFiles.SectionEntry = WorkLeaseFiles.SectionEntry(section: 1, moment: moment)
        var body: String = "\(pid)\n\(name)\n\(moment)\n\(start)\n\n" + WorkLeaseFiles.sectionsLine([entry]) + "\n"
        if scheduled {
            body += "scheduled\n"
        }
        let directory: URL = WorkLeaseFiles.activityDirectory(coursesDirectory: courses)
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
        let url: URL = directory.appendingPathComponent(
            WorkLeaseFiles.fileName(courseCode: "ICS3U", kind: WorkLeaseFiles.publishKind, pid: pid)
        )
        try Data(body.utf8).write(to: url, options: .atomic)
        return url
    }

    /// Whether the condition holds after some move of the watcher's answer.
    func moves(_ watcher: LeaseWatcher, until condition: () -> Bool) async -> Bool {
        let giveUpAt: Date = Date().addingTimeInterval(15)
        while !condition() {
            let moved: XCTestExpectation = XCTestExpectation(description: "the watcher's answer moved")
            withObservationTracking {
                _ = watcher.generation
            } onChange: {
                moved.fulfill()
            }
            if condition() {
                return true
            }
            let remaining: TimeInterval = giveUpAt.timeIntervalSinceNow
            if remaining <= 0 {
                return false
            }
            _ = await XCTWaiter().fulfillment(of: [moved], timeout: remaining)
        }
        return true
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
