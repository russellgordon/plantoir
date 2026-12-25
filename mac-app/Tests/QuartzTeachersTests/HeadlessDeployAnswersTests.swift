import XCTest
@testable import QuartzTeachers

/// GitHub #378's cause, folded into its fix: a deploy or rebuild started for
/// a caller with no window — an assistant working from another app over MCP,
/// or the in-app assistant with no section window open — runs its launchers
/// with `--non-interactive`, so a question refuses with exit 3 instead of
/// waiting for ever on a terminal nobody reads, and the refusal reaches the
/// assistant's reply as a named sentence (`AssistWording.deployNeedsAnAnswer`,
/// `.previewBuildNeedsAnAnswer`). The window's own Deploy never passes the
/// flag: there a question becomes a dialog the teacher answers.
///
/// MF-6 of the #378 plan. The launchers are stand-ins in a throwaway working
/// folder that write down the words they were run with and exit as told, so
/// nothing is built or published.
///
/// Resets `CourseActivity`, `PreviewLeases` and `WorkLeaseRegistry` —
/// process-wide state — around every test; safe only because the scheme runs
/// test classes one at a time (`parallelizable = "NO"`).
@MainActor
final class HeadlessDeployAnswersTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = URL(fileURLWithPath: "/")
    var workspace: WorkspaceModel = WorkspaceModel()
    var course: Course = Course(
        code: "ICS3U", directoryURL: URL(fileURLWithPath: "/"),
        configuration: CourseConfiguration(values: [:], lastSavedData: Data())
    )
    var previousTrail: ProblemReportStore = ActivityTrail.store

    // MARK: - Setting up

    override func setUp() async throws {
        CourseActivity.reset()
        PreviewLeases.reset()
        WorkLeaseRegistry.reset()
        ScriptRunner.refusesNewRuns = false

        let fileManager: FileManager = FileManager.default
        root = fileManager.temporaryDirectory.appendingPathComponent("headless-answers-378-\(UUID().uuidString)")
        let coursesURL: URL = root.appendingPathComponent("courses")
        try fileManager.createDirectory(at: coursesURL, withIntermediateDirectories: true)
        ScheduledDeploy.launchAgentsDirectoryOverride = root.appendingPathComponent("LaunchAgents")
        ScheduledDeploy.scheduledScriptsDirectoryOverride = root.appendingPathComponent("scheduled")
        previousTrail = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent("trail"))

        let courseURL: URL = coursesURL.appendingPathComponent("ICS3U")
        try fileManager.createDirectory(
            at: courseURL.appendingPathComponent("section1/All Classes"), withIntermediateDirectories: true
        )
        let configuration: [String: Any] = [
            "course_code": "ICS3U",
            "course_name": "Introduction to Computer Science",
            "section_numbers": [1],
            "num_sections": 1,
            "per_section_folders": ["All Classes"],
            "per_section_files": [],
        ]
        try JSONSerialization.data(withJSONObject: configuration, options: [.prettyPrinted])
            .write(to: courseURL.appendingPathComponent("course_config.json"))

        try stubLaunchers(buildExits: 0, deployExits: 3)

        workspace = WorkspaceModel(defaults: TestDefaults.make())
        workspace.chooseWorkspace(at: root)
        var found: Course? = nil
        for candidate in workspace.courses where candidate.code == "ICS3U" {
            found = candidate
        }
        course = try XCTUnwrap(found)
        SectionWindowControllers.shared.forgetAll()
    }

    override func tearDown() async throws {
        CourseActivity.reset()
        PreviewLeases.reset()
        WorkLeaseRegistry.reset()
        ScheduledDeploy.launchAgentsDirectoryOverride = nil
        ScheduledDeploy.scheduledScriptsDirectoryOverride = nil
        ActivityTrail.store = previousTrail
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - Helpers

    /// Stand-in launchers: each writes the words it was run with to a file
    /// beside it, then exits with the code given.
    func stubLaunchers(buildExits: Int, deployExits: Int) throws {
        let build: String = "#!/bin/bash\necho \"$*\" >> \"\(root.path)/preview-words.txt\"\nexit \(buildExits)\n"
        let deploy: String = "#!/bin/bash\necho \"$*\" >> \"\(root.path)/deploy-words.txt\"\nexit \(deployExits)\n"
        try build.write(to: root.appendingPathComponent("preview.sh"), atomically: true, encoding: .utf8)
        try deploy.write(to: root.appendingPathComponent("deploy.sh"), atomically: true, encoding: .utf8)
    }

    func wordsGiven(to launcher: String) -> String {
        let url: URL = root.appendingPathComponent(launcher + "-words.txt")
        return (try? String(contentsOf: url, encoding: .utf8)) ?? ""
    }

    // MARK: - Tests

    /// The windowless deploy passes --non-interactive to BOTH legs, and a
    /// question at the destination reaches the reply as the named sentence —
    /// not `deployDidNotFinish`, which reads as something broken.
    func testAHeadlessDeployThatMeetsAQuestionSaysSo() async throws {
        let work: AssistToolchainWork = AssistToolchainWork(workspace: workspace)
        let result: AssistSiteWorkResult = await work.deploy(course: course, sectionNumber: 1, maker: UndoStepMaker.sheet(UndoDeployOffer.deployActionKey))
        XCTAssertFalse(result.succeeded)
        XCTAssertTrue(
            result.message.hasPrefix(AssistWording.deployNeedsAnAnswer(course: "ICS3U", section: "1")),
            result.message
        )
        XCTAssertTrue(wordsGiven(to: "deploy").contains("--non-interactive"), wordsGiven(to: "deploy"))
        if !wordsGiven(to: "preview").isEmpty {
            XCTAssertTrue(wordsGiven(to: "preview").contains("--build-only --non-interactive"), wordsGiven(to: "preview"))
        }
        XCTAssertTrue(
            ActivityTrail.store.activityText(includingPrompts: true).contains("stopped at a question nobody was there to answer"),
            ActivityTrail.store.activityText(includingPrompts: true)
        )
    }

    /// A front page left behind is put right before the site is built, with
    /// no window as from one (#1175, ruling 230.1).
    func testAHeadlessDeployPutsAFrontPageLeftBehindRightFirst() async throws {
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "true", date: "2026-09-08", body: "Body.", in: course)
        try AssistFixture.write(page: "Unit 1, Day 2", publish: "true", date: "2026-09-10", body: "Body.", in: course)
        let frontPage: URL = SectionIndexPointer.indexURL(forSection: 1, in: course)
        try "---\ntitle: Section 1\npublish: true\ncreated: 2026-09-08T07:00:00.000-0400\n---\n![[Unit 1, Day 1]]\n"
            .write(to: frontPage, atomically: true, encoding: .utf8)
        XCTAssertTrue(FrontPageLeftBehind.remember(refusedWith: "Unit 1, Day 1", forSection: 1, in: course))
        let built: URL = root.appendingPathComponent("front-page-built.md")
        try "#!/bin/bash\ncp \"\(frontPage.path)\" \"\(built.path)\"\nexit 0\n"
            .write(to: root.appendingPathComponent("preview.sh"), atomically: true, encoding: .utf8)

        let work: AssistToolchainWork = AssistToolchainWork(workspace: workspace)
        _ = await work.deploy(course: course, sectionNumber: 1, maker: UndoStepMaker.sheet(UndoDeployOffer.deployActionKey))
        XCTAssertTrue(try String(contentsOf: built, encoding: .utf8).contains("![[Unit 1, Day 2]]"))
        XCTAssertNil(FrontPageLeftBehind.refusedWith(courseDirectory: course.directoryURL, section: 1))
    }

    /// A headless rebuild the launcher REFUSED because the section was still
    /// being deployed (#471) says the launcher's own line — read off the
    /// real runner's output, as the window reads it — and never points at a
    /// window this path has not got. Through the real `AssistToolchainWork`,
    /// so a stub that reads the output for itself cannot pass this.
    func testAHeadlessRebuildRefusedWhileItsSectionDeploysSaysTheLaunchersLine() async throws {
        let rule: [String: Any] = try WorkLeaseLivenessTests.sharedRules(["deployWhileItsSectionDeploys"])
        let sentences: [String: Any] = try XCTUnwrap(rule["sentences"] as? [String: Any])
        let launcher: [String: Any] = try XCTUnwrap(sentences["launcher"] as? [String: Any])
        let lines: [String] = try XCTUnwrap(launcher["anotherBuild"] as? [String])
        var script: String = "#!/bin/bash\n"
        for line in lines {
            let filled: String = line
                .replacingOccurrences(of: "{course}", with: "ICS3U")
                .replacingOccurrences(of: "{section}", with: "1")
            script += "echo \"\(filled)\"\n"
        }
        script += "exit 1\n"
        try script.write(to: root.appendingPathComponent("preview.sh"), atomically: true, encoding: .utf8)

        let work: AssistToolchainWork = AssistToolchainWork(workspace: workspace)
        let result: AssistSiteWorkResult = await work.rebuildPreview(course: course, sectionNumber: 1, maker: UndoStepMaker.sheet(PreviewSettingsStep.actionKey))
        XCTAssertFalse(result.succeeded)
        let lifted: String = FailureExplainer.liftedSentence(from: Substring(
            lines[0].replacingOccurrences(of: "{course}", with: "ICS3U").replacingOccurrences(of: "{section}", with: "1")
        ))
        XCTAssertEqual(
            result.message,
            AssistWording.previewDidNotBuildBecause(course: "ICS3U", section: "1", reason: lifted)
        )
        XCTAssertFalse(result.message.contains("❌"), result.message)
        XCTAssertFalse(result.message.contains(AssistWording.whereTheOutputIs), result.message)
    }

    /// A copy of the course begun while the token store is being asked is
    /// still met by the deploy, which starts nothing (#1129, review M2).
    func testACopyBegunWhileTheTokenStoreIsAskedHoldsTheDeployBack() async throws {
        let states: DeployTokenStates = DeployTokenStates.shared
        let launcherBefore: (URL, [String]) async -> DeployTokenAnswer? = states.runLauncher
        defer {
            states.runLauncher = launcherBefore
        }
        let folderPath: String = root.path
        var hasBegun: Bool = false
        states.runLauncher = { _, _ in
            if !hasBegun {
                hasBegun = true
                CourseActivity.beginCopy(folderPath: folderPath, courseCode: "ICS3U")
            }
            return nil
        }
        let work: AssistToolchainWork = AssistToolchainWork(workspace: workspace)
        let result: AssistSiteWorkResult = await work.deploy(course: course, sectionNumber: 1, maker: UndoStepMaker.sheet(UndoDeployOffer.deployActionKey))
        XCTAssertTrue(hasBegun)
        XCTAssertEqual(result.message, AssistWording.courseIsBeingCopied(course: "ICS3U"))
        XCTAssertEqual(wordsGiven(to: "preview"), "")
        XCTAssertEqual(wordsGiven(to: "deploy"), "")
    }

    /// The build leg asking is told apart from the destination asking.
    func testAHeadlessDeployWhoseBuildMeetsAQuestionSaysSo() async throws {
        try stubLaunchers(buildExits: 3, deployExits: 0)
        let work: AssistToolchainWork = AssistToolchainWork(workspace: workspace)
        let result: AssistSiteWorkResult = await work.deploy(course: course, sectionNumber: 1, maker: UndoStepMaker.sheet(UndoDeployOffer.deployActionKey))
        XCTAssertFalse(result.succeeded)
        XCTAssertEqual(result.message, AssistWording.deployNeedsAnAnswer(course: "ICS3U", section: "1"))
        XCTAssertEqual(wordsGiven(to: "deploy"), "", "nothing may be sent when the build did not finish")
        XCTAssertTrue(wordsGiven(to: "preview").contains("--non-interactive"), wordsGiven(to: "preview"))
    }

    /// GitHub #439, review finding 1: a build leg REFUSED because the section
    /// is still being deployed reaches the windowless assistant as the
    /// refusal, not as "could not be built". The stand-in `preview.sh` prints
    /// the launcher's own line and exits 1, as the real guard does; the site
    /// is stale (nothing has been built), so the build leg runs — the usual
    /// case after a teacher edits and sets a deploy again.
    func testAHeadlessDeployWhoseBuildIsRefusedSaysTheRefusal() async throws {
        let laterDeploy: String = "\u{274C} ICS3U section 1 is still being deployed by a scheduled deploy that is still running, "
            + "so it cannot be built until that has finished."
        let build: String = "#!/bin/bash\necho \"$*\" >> \"\(root.path)/preview-words.txt\"\n"
            + "echo \"\(laterDeploy)\"\necho \"   Nothing was changed.\"\nexit 1\n"
        try build.write(to: root.appendingPathComponent("preview.sh"), atomically: true, encoding: .utf8)
        let work: AssistToolchainWork = AssistToolchainWork(workspace: workspace)
        let result: AssistSiteWorkResult = await work.deploy(course: course, sectionNumber: 1, maker: UndoStepMaker.sheet(UndoDeployOffer.deployActionKey))
        XCTAssertFalse(result.succeeded)
        XCTAssertTrue(wordsGiven(to: "preview").contains("--build-only"), "the build leg must have run: " + wordsGiven(to: "preview"))
        XCTAssertEqual(wordsGiven(to: "deploy"), "", "nothing may be sent when the build was refused")
        XCTAssertTrue(
            result.message.hasPrefix(AssistWording.deployRefusedWhileALaterDeployWorks(course: "ICS3U", section: "1")),
            result.message
        )
    }

    /// The same for the other refusal (another deploy of the section), and an
    /// ordinary broken build still says "could not be built".
    func testAHeadlessBuildRefusedByAnotherDeployAndABrokenBuildAreToldApart() async throws {
        let another: String = "\u{274C} ICS3U section 1 is already being deployed, so it cannot be built until that has finished."
        let refused: String = "#!/bin/bash\necho \"\(another)\"\necho \"   Nothing was changed.\"\nexit 1\n"
        try refused.write(to: root.appendingPathComponent("preview.sh"), atomically: true, encoding: .utf8)
        let work: AssistToolchainWork = AssistToolchainWork(workspace: workspace)
        let refusedResult: AssistSiteWorkResult = await work.deploy(course: course, sectionNumber: 1, maker: UndoStepMaker.sheet(UndoDeployOffer.deployActionKey))
        XCTAssertTrue(
            refusedResult.message.hasPrefix(AssistWording.deployRefusedWhileItsSectionDeploys(course: "ICS3U", section: "1")),
            refusedResult.message
        )

        try stubLaunchers(buildExits: 1, deployExits: 0)
        let brokenResult: AssistSiteWorkResult = await work.deploy(course: course, sectionNumber: 1, maker: UndoStepMaker.sheet(UndoDeployOffer.deployActionKey))
        XCTAssertTrue(
            brokenResult.message.hasPrefix(AssistWording.couldNotBuildBeforeDeploying(course: "ICS3U", section: "1")),
            brokenResult.message
        )
    }

    /// The window's assistant path, read from the source: `deployAndWait` asks
    /// the SAME shared answer the windowless path asks, and never builds the
    /// "could not be built" sentence itself (which is how it skipped the
    /// refusal before).
    ///
    /// This pins PRESENCE, not order or behaviour. `deployAndWait` lives on a
    /// SwiftUI view and needs a section window, its preview controller and a
    /// running workspace, none of which a unit test can stand up; so an
    /// earlier `buildFailed` branch added above the call, the answer computed
    /// but not returned, or the sentence spelt another way would all stay
    /// green here. The behaviour itself is proved on the windowless path above,
    /// which calls the same function.
    func testTheWindowsAssistantPathAsksTheSharedBuildAnswer() throws {
        var sourceURL: URL?
        for fileURL in ActivityTrailWiringTests.swiftFiles(under: ActivityTrailWiringTests.productSourceFolderURL()) {
            if fileURL.lastPathComponent == "SectionDetailView.swift" {
                sourceURL = fileURL
            }
        }
        let source: String = try String(contentsOf: try XCTUnwrap(sourceURL), encoding: .utf8)
        XCTAssertTrue(source.contains("MultiDestinationDeployRunner.answerWhenTheBuildDidNotFinish("))
        XCTAssertFalse(source.contains("AssistWording.couldNotBuildBeforeDeploying("))
    }

    /// The headless rebuild passes it too, and says so.
    func testAHeadlessRebuildThatMeetsAQuestionSaysSo() async throws {
        try stubLaunchers(buildExits: 3, deployExits: 0)
        let work: AssistToolchainWork = AssistToolchainWork(workspace: workspace)
        let result: AssistSiteWorkResult = await work.rebuildPreview(course: course, sectionNumber: 1, maker: UndoStepMaker.sheet(PreviewSettingsStep.actionKey))
        XCTAssertFalse(result.succeeded)
        XCTAssertEqual(result.message, AssistWording.previewBuildNeedsAnAnswer(course: "ICS3U", section: "1"))
        // And the preflight report flag, as every preview the app starts
        // (#899 U4d-5), followed by the run's report file in the working
        // folder's builds folder (U4d-P2; its name carries a new UUID).
        let words: String = wordsGiven(to: "preview")
        let fixed: String = "ICS3U 1 --build-only --non-interactive --report-preflight-changes "
        XCTAssertTrue(words.hasPrefix(fixed), words)
        let builds: String = BuildOutputLocation.buildsFolder(forWorkingFolder: root).path + "/"
        XCTAssertTrue(words.dropFirst(fixed.count).hasPrefix(builds + PreviewSettingsStep.reportFilePrefix), words)
        XCTAssertTrue(words.hasSuffix(".json\n"), words)
    }

    /// The window's Deploy goes through the same runner WITHOUT the flag, and
    /// an exit 3 there (which it cannot really produce) is no answer-sentence.
    func testTheWindowsDeployNeverPassesTheFlag() async throws {
        let runner: MultiDestinationDeployRunner = MultiDestinationDeployRunner()
        await runner.run(
            course: course,
            sectionNumber: 1,
            destinations: course.configuration.allDeployDestinations,
            cloudflareAccountID: "",
            workingDirectory: root,
            buildReason: .pages
        )
        XCTAssertFalse(wordsGiven(to: "deploy").contains("--non-interactive"), wordsGiven(to: "deploy"))
        XCTAssertFalse(wordsGiven(to: "preview").contains("--non-interactive"), wordsGiven(to: "preview"))
        let said: AssistSiteWorkResult = MultiDestinationDeployRunner.result(
            course: "ICS3U", section: "1", destinationCount: 1, outcome: runner.outcome
        )
        XCTAssertEqual(said.message, AssistWording.deployDidNotFinish(course: "ICS3U", section: "1"))
    }

    // MARK: - The trail says why a deploy built first (#768, #748 part 2)

    /// A build first that succeeded leaves one line, in the words for its
    /// OWN reason: a first build is never said to be a changed page (the
    /// plan review's H3). The words are `BuiltBeforeDeployingReport`'s, which
    /// `BuiltBeforeDeployingReportTests` pins to the contract.
    func testABuildFirstThatSucceededSaysWhyOnce() async throws {
        try stubLaunchers(buildExits: 0, deployExits: 0)
        for reason in [BuildFreshness.RebuildReason.pages, .neverBuilt, .preview] {
            let runner: MultiDestinationDeployRunner = MultiDestinationDeployRunner()
            await runner.run(
                course: course,
                sectionNumber: 1,
                destinations: course.configuration.allDeployDestinations,
                cloudflareAccountID: "",
                workingDirectory: root,
                buildReason: reason
            )
        }
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        for reason in [BuildFreshness.RebuildReason.pages, .neverBuilt, .preview] {
            let line: String = "ICS3U/1 · " + BuiltBeforeDeployingReport.sentence(for: reason)
            XCTAssertEqual(trail.components(separatedBy: line).count - 1, 1, trail)
        }
        XCTAssertFalse(trail.contains(BuiltBeforeDeployingReport.sentence(for: .clock)), trail)
    }

    /// A build that failed, and a deploy that did not build, write none.
    func testNoBuildOrAFailedBuildSaysNothing() async throws {
        try stubLaunchers(buildExits: 1, deployExits: 0)
        let failing: MultiDestinationDeployRunner = MultiDestinationDeployRunner()
        await failing.run(
            course: course, sectionNumber: 1, destinations: course.configuration.allDeployDestinations,
            cloudflareAccountID: "", workingDirectory: root, buildReason: .pages
        )
        try stubLaunchers(buildExits: 0, deployExits: 0)
        let reusing: MultiDestinationDeployRunner = MultiDestinationDeployRunner()
        await reusing.run(
            course: course, sectionNumber: 1, destinations: course.configuration.allDeployDestinations,
            cloudflareAccountID: "", workingDirectory: root, buildReason: nil
        )
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertFalse(trail.contains("before deploying it"), trail)
    }

    /// Two destinations, one asking and one going out: both are said.
    func testAPartOfAMultiDestinationDeployThatAskedIsNamed() {
        let netlify: CourseConfiguration.DeployDestination = CourseConfiguration.DeployDestination(type: "netlify", path: "")
        let cloudflare: CourseConfiguration.DeployDestination =
            CourseConfiguration.DeployDestination(type: "cloudflare_pages", path: "")
        let outcome: MultiDestinationDeployRunner.Outcome = MultiDestinationDeployRunner.Outcome(
            anySucceeded: true,
            failedDestinations: [cloudflare],
            succeededDestinations: [netlify],
            destinationsThatNeededAnAnswer: [cloudflare]
        )
        let said: AssistSiteWorkResult = MultiDestinationDeployRunner.result(
            course: "ICS3U", section: "1", destinationCount: 2, outcome: outcome
        )
        XCTAssertFalse(said.succeeded)
        XCTAssertEqual(
            said.message,
            AssistWording.deployNeedsAnAnswerAt(
                course: "ICS3U", section: "1", destinations: DeployCommand.destinationDescription(for: cloudflare)
            ) + " " + AssistWording.deployWentOutTo(destinations: DeployCommand.destinationDescription(for: netlify))
        )
    }
}
