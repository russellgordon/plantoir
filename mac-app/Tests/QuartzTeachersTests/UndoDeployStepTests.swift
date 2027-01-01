import XCTest
@testable import QuartzTeachers

/// #1071 D3a: every deploy the app starts is ONE step on the list of the
/// section's own working folder (Round 24), recorded when its legs finish
/// and at least one succeeded: action `deploySection`, one `website` op per
/// web-host leg that succeeded (from that leg's `PLANTOIR_DEPLOY_REPLACED:`
/// line, D1), one `folderDeploy` op per folder leg that succeeded, each
/// published-pages fragment the run made as a made file, and the publish
/// stamp. A deploy where no leg succeeded records nothing. An outside
/// assistant's deploy records nothing at all (Round 27 numbers 3 and 5).
///
/// The launchers are stand-ins in a throwaway working folder: each leg
/// prints the line it is told to, writes the fragment it is told to and
/// exits as told. Nothing is built and no host is ever reached.
///
/// Resets `CourseActivity`, `PreviewLeases` and `WorkLeaseRegistry` —
/// process-wide state — around every test; safe only because the scheme runs
/// test classes one at a time (`parallelizable = "NO"`).
@MainActor
final class UndoDeployStepTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = URL(fileURLWithPath: "/")

    var listFolder: URL = URL(fileURLWithPath: "/")

    /// The folder destination, outside the working folder.
    var siteFolder: URL = URL(fileURLWithPath: "/")

    var previousTrail: ProblemReportStore = ActivityTrail.store

    static let netlifyLine: String = "PLANTOIR_DEPLOY_REPLACED: {\"destination\":\"netlify\",\"site\":\"3f1c\","
        + "\"before\":\"6750a1\",\"beforeCreated\":\"2026-12-01T08:15:00.000Z\",\"after\":\"6751b2\"}"

    static let cloudflareLine: String = "PLANTOIR_DEPLOY_REPLACED: {\"destination\":\"cloudflare_pages\","
        + "\"project\":\"ics3u-s1\",\"before\":\"cf-old\",\"after\":\"cf-new\"}"

    // MARK: - Computed properties

    var courseURL: URL {
        return root.appendingPathComponent("courses/ICS3U", isDirectory: true)
    }

    var fragmentFolder: URL {
        return courseURL.appendingPathComponent(".publish_state/section1.published-pages", isDirectory: true)
    }

    // MARK: - Setting up

    override func setUp() async throws {
        CourseActivity.reset()
        PreviewLeases.reset()
        WorkLeaseRegistry.reset()
        ScriptRunner.refusesNewRuns = false
        let unique: String = UUID().uuidString
        let temporary: URL = FileManager.default.temporaryDirectory
        root = temporary.appendingPathComponent("undo-deploy-step-\(unique)", isDirectory: true)
        listFolder = temporary.appendingPathComponent("undo-deploy-step-list-\(unique)", isDirectory: true)
        siteFolder = temporary.appendingPathComponent("undo-deploy-step-site-\(unique)", isDirectory: true)
            .appendingPathComponent("section1", isDirectory: true)
        try FileManager.default.createDirectory(
            at: courseURL.appendingPathComponent("section1/All Classes"), withIntermediateDirectories: true
        )
        try FileManager.default.createDirectory(at: siteFolder, withIntermediateDirectories: true)
        try Data("old home\n".utf8).write(to: siteFolder.appendingPathComponent("index.html"))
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
        UndoJournalLocation.folderOverride = listFolder
        previousTrail = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent(".trail"))
        ScheduledDeploy.launchAgentsDirectoryOverride = root.appendingPathComponent("LaunchAgents")
        ScheduledDeploy.scheduledScriptsDirectoryOverride = root.appendingPathComponent("scheduled")
        try stubTheDeployLauncher()
        SectionWindowControllers.shared.forgetAll()
    }

    override func tearDown() async throws {
        CourseActivity.reset()
        PreviewLeases.reset()
        WorkLeaseRegistry.reset()
        UndoJournalLocation.folderOverride = nil
        ScheduledDeploy.launchAgentsDirectoryOverride = nil
        ScheduledDeploy.scheduledScriptsDirectoryOverride = nil
        ActivityTrail.store = previousTrail
        try? FileManager.default.removeItem(at: root)
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: siteFolder.deletingLastPathComponent())
    }

    // MARK: - Helpers

    /// A stand-in `deploy.sh`: writes down the words it was given, then for
    /// its destination (`leg-<destination>.*` beside it) waits for a go file
    /// if told to, exits non-zero if told to (printing its line first only
    /// when told that it `wentout`, as the real one does; waiting to be
    /// cancelled after it when told to `linger`), else writes its fragment,
    /// makes the change to a folder destination (keeping what it replaces
    /// where `--keep-replaced-in` says), writes a site record if told to,
    /// and prints its line.
    func stubTheDeployLauncher() throws {
        let script: String = """
        #!/bin/bash
        echo "$*" >> "\(root.path)/deploy-words.txt"
        dest=netlify; folder=""; kept=""; section="$2"
        while [[ $# -gt 0 ]]; do
          case "$1" in
            --target) dest="$2"; shift ;;
            --to-folder) dest=local_folder; folder="$2"; shift ;;
            --keep-replaced-in) kept="$2"; shift ;;
          esac
          shift
        done
        [[ "$dest" == "cloudflare" ]] && dest=cloudflare_pages
        # Into section<N> of the folder it is given, as deploy.sh (#1098).
        [[ -n "$folder" ]] && folder="${folder%/}/section$section"
        leg="\(root.path)/leg-$dest"
        if [[ -f "$leg.wait" ]]; then
          touch "$leg.started"
          for i in $(seq 1 300); do [[ -f "$leg.go" ]] && break; sleep 0.05; done
        fi
        code=0
        [[ -f "$leg.exit" ]] && code="$(cat "$leg.exit")"
        if [[ "$code" != "0" && -f "$leg.keepfirst" && -n "$kept" ]]; then
          mkdir -p "$kept" && cp -p "$folder/index.html" "$kept/index.html"
        fi
        if [[ "$code" != "0" && -f "$leg.wentout" ]]; then cat "$leg.line"; echo; fi
        [[ -f "$leg.linger" ]] && exec sleep 60
        [[ "$code" == "0" ]] || exit "$code"
        if [[ "$dest" == "local_folder" ]]; then
          keptok=""
          if [[ -n "$kept" ]] && mkdir -p "$kept" 2>/dev/null && cp -p "$folder/index.html" "$kept/index.html"; then keptok=yes; fi
          echo "new home" > "$folder/index.html"
          echo "new page" > "$folder/new.html"
        fi
        if [[ -f "$leg.siterecord" ]]; then
          mkdir -p "\(courseURL.path)/.netlify_sites"
          echo '{"site_id":"3f1c"}' > "\(courseURL.path)/.netlify_sites/section1.json"
        fi
        mkdir -p "\(fragmentFolder.path)"
        echo '{"pages":["index"]}' > "\(fragmentFolder.path)/20261217T010000Z-$dest.json"
        if [[ "$dest" == "local_folder" ]]; then
          if [[ -n "$keptok" ]]; then k="\\"$kept\\""; else k=null; fi
          echo "PLANTOIR_DEPLOY_REPLACED: {\\"destination\\":\\"local_folder\\",\\"before\\":null,\\"after\\":null,\\"kept\\":$k,\\"added\\":[\\"new.html\\"]}"
        elif [[ -f "$leg.line" ]]; then
          cat "$leg.line"; echo
        fi
        exit 0
        """
        try script.write(to: root.appendingPathComponent("deploy.sh"), atomically: true, encoding: .utf8)
        try "#!/bin/bash\nexit 0\n".write(to: root.appendingPathComponent("preview.sh"), atomically: true, encoding: .utf8)
    }

    func tell(_ destination: String, _ what: String, _ text: String) throws {
        try text.write(to: root.appendingPathComponent("leg-\(destination).\(what)"), atomically: true, encoding: .utf8)
    }

    func course() throws -> Course {
        let configuration: CourseConfiguration = try CourseConfiguration(
            contentsOf: courseURL.appendingPathComponent("course_config.json")
        )
        return Course(code: "ICS3U", directoryURL: courseURL, configuration: configuration)
    }

    let netlify: CourseConfiguration.DeployDestination = CourseConfiguration.DeployDestination(type: "netlify", path: "")

    let cloudflare: CourseConfiguration.DeployDestination = CourseConfiguration.DeployDestination(
        type: "cloudflare_pages", path: ""
    )

    var folder: CourseConfiguration.DeployDestination {
        return CourseConfiguration.DeployDestination(type: "local_folder", path: siteFolder.deletingLastPathComponent().path)
    }

    func deploy(
        to destinations: [CourseConfiguration.DeployDestination],
        maker: UndoStepMaker = UndoStepMaker.sheet(UndoDeployOffer.deployActionKey),
        runner: MultiDestinationDeployRunner = MultiDestinationDeployRunner()
    ) async throws {
        await runner.run(
            course: try course(),
            sectionNumber: 1,
            destinations: destinations,
            cloudflareAccountID: "acct",
            workingDirectory: root,
            buildReason: nil,
            maker: maker
        )
    }

    /// The section window's deploy panel, as it shows `run`.
    func panel(for run: SectionDeployRun) -> TaskProgressView {
        return TaskProgressView(
            runner: run.runner.activeRunner, title: "Deploying", stopQuestion: .deploy, deployRun: run
        )
    }

    /// Whether the section window's Deploy button can be pressed.
    func deployCanBePressed(for run: SectionDeployRun) -> Bool {
        return SectionDetailView.deployIsAvailable(
            run: run, folderPath: root.path, courseCode: "ICS3U", sectionNumber: 1,
            isBeingCopied: false, folderIsGettingReady: false, heldElsewhere: false, deployFoldersAreUsable: true
        )
    }

    /// The steps on the working folder's own list, closed applied, oldest
    /// first.
    func steps() throws -> [UndoStep] {
        guard let journal = UndoJournalLocation.existingJournal(forWorkingFolderAt: root) else {
            return []
        }
        let fold: UndoFold = try journal.read()
        var records: [UndoStepRecord] = []
        for (_, record) in fold.records where record.phase == .done {
            records.append(record)
        }
        records.sort { (first: UndoStepRecord, second: UndoStepRecord) -> Bool in
            return first.step.seq < second.step.seq
        }
        var result: [UndoStep] = []
        for record in records {
            result.append(record.step)
        }
        return result
    }

    func websiteOps(in step: UndoStep) -> [UndoOp] {
        var result: [UndoOp] = []
        for op in step.ops where op.knownKind == .external {
            if let target = op.target, UndoDeployStep.isWebsiteTarget(target) {
                result.append(op)
            }
        }
        return result
    }

    func folderOps(in step: UndoStep) -> [UndoOp] {
        var result: [UndoOp] = []
        for op in step.ops where op.knownKind == .folderDeploy {
            result.append(op)
        }
        return result
    }

    func paths(in step: UndoStep) -> [String] {
        var result: [String] = []
        for op in step.ops {
            if let path = op.path {
                result.append(path)
            }
        }
        return result
    }

    static let fragmentPrefix: String = "courses/ICS3U/.publish_state/section1.published-pages/"

    static let stampPath: String = "courses/ICS3U/.publish_state/section1.json"

    func version(_ siteKey: String, _ site: String, _ version: String) -> UndoJSON {
        return .object([siteKey: .string(site), "version": .string(version)])
    }

    // MARK: - Tests

    /// #1148: while the deploy's Undo step is made, after its last launcher,
    /// Deploy is still greyed, so the panel does not yet say how it ended;
    /// the moment it says so, Deploy can be pressed.
    func testDoneIsShownOnlyOnceDeployCanBePressedAgain() async throws {
        let run: SectionDeployRun = SectionDeployRun()
        let published: Course = try course()
        let workingFolder: URL = root
        let destinations: [CourseConfiguration.DeployDestination] = [netlify, folder]
        try tell("netlify", "line", UndoDeployStepTests.netlifyLine)
        var hasEnded: Bool = false
        let deploying: Task<Void, Never> = Task { @MainActor in
            await run.runner.run(
                course: published,
                sectionNumber: 1,
                destinations: destinations,
                cloudflareAccountID: "acct",
                workingDirectory: workingFolder,
                buildReason: nil
            )
            hasEnded = true
        }
        // Looks between every two pieces of the deploy's work on this actor,
        // as the window does when it draws.
        var looksWhileTheStepWasMade: Int = 0
        while !hasEnded {
            if run.runner.isRunning, let lastLeg = run.runner.legs.last, lastLeg.isFinished {
                looksWhileTheStepWasMade += 1
                XCTAssertFalse(deployCanBePressed(for: run))
                XCTAssertTrue(
                    panel(for: run).showsAsWorking,
                    "the panel said how the deploy ended while Deploy was still greyed for it"
                )
                XCTAssertFalse(panel(for: run).runIsUnderWay, "nothing is left for Cancel to stop")
                if lastLeg.succeeded {
                    XCTAssertTrue(panel(for: run).cancelIsGrey, "every place has the new website")
                }
            }
            await Task.yield()
        }
        await deploying.value

        XCTAssertGreaterThan(looksWhileTheStepWasMade, 0, "the test never looked while the step was made")
        XCTAssertEqual(run.runner.activeRunner.lastExitCode, 0)
        XCTAssertFalse(panel(for: run).showsAsWorking, "a deploy that has ended is drawn as working")
        XCTAssertTrue(deployCanBePressed(for: run))
        XCTAssertEqual(try steps().count, 1)
    }

    /// #1148: the same for what `deployAndWait` does after the run, until it
    /// gives the section back: the panel and the button read one answer.
    func testDoneAndDeployComeBackTogetherWhenTheSectionIsGivenBack() {
        let run: SectionDeployRun = SectionDeployRun()
        run.runner.legs = [MultiDestinationDeployRunner.Leg(destination: netlify)]
        run.runner.activeRunner.lastExitCode = 0
        run.holdsTheSection = true
        XCTAssertTrue(panel(for: run).showsAsWorking)
        XCTAssertFalse(deployCanBePressed(for: run))

        // It never looks frozen meanwhile: the line under the bar counts.
        run.runner.activeRunner.milestones = TaskMilestones.deployToFolder
        let now: Date = Date()
        run.runner.activeRunner.lastOutputAt = now.addingTimeInterval(-8)
        let line: String = panel(for: run).milestoneLine(asOf: now)
        XCTAssertTrue(line.hasSuffix("still working… (8s)"), "got: \(line)")

        run.holdsTheSection = false
        XCTAssertFalse(panel(for: run).milestoneLine(asOf: now).contains("still working"))
        XCTAssertFalse(panel(for: run).showsAsWorking)
        XCTAssertTrue(deployCanBePressed(for: run))
    }

    /// #1148, the views' half, read from the source: the panel draws by
    /// `showsAsWorking`, the section window gives it the section's deploy,
    /// and the deploy gives the section and its claim back together.
    func testTheSectionWindowsPanelReadsTheDeploysOwnEnding() throws {
        let panelSource: String = try String(
            contentsOf: TextFieldStyleScanTests.viewsURL().appendingPathComponent("Console/TaskProgressView.swift"),
            encoding: .utf8
        )
        XCTAssertTrue(panelSource.contains("if showsAsWorking {"))
        XCTAssertTrue(panelSource.contains("Text(milestoneLine(asOf: context.date))"))
        XCTAssertTrue(panelSource.contains("if cancelIsShowing {"))
        let windowSource: String = try String(
            contentsOf: TextFieldStyleScanTests.viewsURL().appendingPathComponent("Section/SectionDetailView.swift"),
            encoding: .utf8
        )
        // Whatever else the deploy's own panel is given beside it.
        let panelBegins: Range<String.Index> = try XCTUnwrap(windowSource.range(of: "runner: deployRunner.activeRunner,\n"))
        let afterThePanelBegins: Substring = windowSource[panelBegins.upperBound...]
        let panelEnds: Range<Substring.Index> = try XCTUnwrap(afterThePanelBegins.range(of: "\n                        )\n"))
        let givenToThePanel: String = String(afterThePanelBegins[..<panelEnds.lowerBound]) + ",\n"
        XCTAssertTrue(givenToThePanel.contains(" deployRun: deployRun,\n"))
        // Preview comes back with them.
        XCTAssertTrue(windowSource.contains("return previewRunner.isRunning || deployRun.isBusy\n"))
        let holds: Range<String.Index> = try XCTUnwrap(windowSource.range(of: "run.holdsTheSection = true\n"))
        let afterTheHold: Substring = windowSource[holds.upperBound...]
        let deferBegins: Range<Substring.Index> = try XCTUnwrap(afterTheHold.range(of: "\n        defer {"))
        // Nothing between the hold and its `defer` may leave the function or
        // wait: the section would then stay held (#1233 put a call there).
        let beforeTheDefer: Substring = afterTheHold[..<deferBegins.lowerBound]
        for wayOut in ["return", "throw", "try ", "await "] {
            XCTAssertFalse(beforeTheDefer.contains(wayOut), "\(wayOut) before the section is sure to be given back")
        }
        let afterTheClaim: Substring = afterTheHold[deferBegins.upperBound...]
        let endOfTheDefer: Range<Substring.Index> = try XCTUnwrap(afterTheClaim.range(of: "\n        }\n"))
        let givesBack: Substring = afterTheClaim[..<endOfTheDefer.lowerBound]
        XCTAssertTrue(givesBack.contains("CourseActivity.endPublish("))
        XCTAssertTrue(givesBack.contains("run.holdsTheSection = false"))
    }

    /// (1) One Netlify leg: one step, one website op with before and after
    /// from the line, the fragment as a made file, the stamp.
    func testOneNetlifyLegIsOneStep() async throws {
        try tell("netlify", "line", UndoDeployStepTests.netlifyLine)
        try await deploy(to: [netlify])
        let made: [UndoStep] = try steps()
        XCTAssertEqual(made.count, 1)
        let step: UndoStep = try XCTUnwrap(made.first)
        XCTAssertEqual(step.action?.key, UndoDeployOffer.deployActionKey)
        XCTAssertEqual(step.course, "ICS3U")
        XCTAssertEqual(step.section, 1)
        XCTAssertEqual(step.madeBy, "sheet")
        let website: [UndoOp] = websiteOps(in: step)
        XCTAssertEqual(website.count, 1)
        let op: UndoOp = try XCTUnwrap(website.first)
        XCTAssertEqual(op.target, "website:ICS3U/section1/netlify")
        XCTAssertEqual(op.valueBefore, version("site", "3f1c", "6750a1"))
        XCTAssertEqual(op.valueAfter, version("site", "3f1c", "6751b2"))
        XCTAssertEqual(op.beforeCreated, "2026-12-01T08:15:00.000Z")
        XCTAssertTrue(UndoDeployStep.shapeIsKnown(op))
        let fragment: String = UndoDeployStepTests.fragmentPrefix + "20261217T010000Z-netlify.json"
        var fragmentOp: UndoOp?
        for candidate in step.ops where candidate.path == fragment {
            fragmentOp = candidate
        }
        let made1: UndoOp = try XCTUnwrap(fragmentOp, "the fragment is in the step")
        XCTAssertEqual(made1.knownKind, .writeFile)
        XCTAssertNil(made1.beforeSha, "the fragment was made: absent before")
        XCTAssertTrue(paths(in: step).contains(UndoDeployStepTests.stampPath), "the stamp is in the step")
        XCTAssertNotNil(SectionPublishState.stamp(courseDirectory: courseURL, sectionNumber: 1), "the stamp was written")
    }

    /// #1098: a folder leg listed BEFORE a web-host leg still records the
    /// website op first (shared-rules.json -> undo.deployStep.step: one
    /// website op per web-host leg, then one folderDeploy op per folder
    /// leg, then the rest).
    func testAFolderLegListedFirstStillRecordsTheWebsiteOpFirst() async throws {
        try tell("netlify", "line", UndoDeployStepTests.netlifyLine)
        try await deploy(to: [folder, netlify])
        let step: UndoStep = try XCTUnwrap(try steps().first)
        var kinds: [String] = []
        for op in step.ops {
            if op.knownKind == .external || op.knownKind == .folderDeploy {
                kinds.append(op.kind)
            }
        }
        XCTAssertEqual(kinds, [UndoOpKind.external.rawValue, UndoOpKind.folderDeploy.rawValue], "the website op, then the folder's")
    }

    /// (2) Netlify and a folder: ONE step holding both legs' ops.
    func testNetlifyAndAFolderAreOneStep() async throws {
        try tell("netlify", "line", UndoDeployStepTests.netlifyLine)
        try await deploy(to: [netlify, folder])
        let made: [UndoStep] = try steps()
        XCTAssertEqual(made.count, 1, "one step for the whole deploy, never one per leg")
        let step: UndoStep = try XCTUnwrap(made.first)
        XCTAssertEqual(websiteOps(in: step).count, 1)
        let folderOp: UndoOp = try XCTUnwrap(folderOps(in: step).first)
        XCTAssertEqual(folderOps(in: step).count, 1)
        XCTAssertTrue(UndoDeployStep.folderShapeIsKnown(folderOp), "\(folderOp)")
        XCTAssertEqual(folderOp.destination, siteFolder.path)
        XCTAssertEqual(folderOp.added ?? [], ["new.html"])
        XCTAssertEqual(Array((folderOp.keptFiles ?? [:]).keys), ["index.html"])
        var writtenNames: [String] = Array((folderOp.written ?? [:]).keys)
        writtenNames.sort()
        XCTAssertEqual(writtenNames, ["index.html", "new.html"])
    }

    /// (3) The second leg fails: the step holds the first leg only, and no
    /// stamp (a deploy with a failed destination has not published).
    func testAFailedSecondLegLeavesOnlyTheFirst() async throws {
        try tell("netlify", "line", UndoDeployStepTests.netlifyLine)
        try tell("cloudflare_pages", "line", UndoDeployStepTests.cloudflareLine)
        try tell("cloudflare_pages", "exit", "1")
        try await deploy(to: [netlify, cloudflare])
        let made: [UndoStep] = try steps()
        XCTAssertEqual(made.count, 1)
        let step: UndoStep = try XCTUnwrap(made.first)
        let website: [UndoOp] = websiteOps(in: step)
        XCTAssertEqual(website.count, 1)
        XCTAssertEqual(website.first?.target, "website:ICS3U/section1/netlify")
        XCTAssertFalse(paths(in: step).contains(UndoDeployStepTests.stampPath))
    }

    /// (4) Every leg fails: no step, the list unchanged.
    func testEveryLegFailedRecordsNothing() async throws {
        try tell("netlify", "line", UndoDeployStepTests.netlifyLine)
        try tell("cloudflare_pages", "line", UndoDeployStepTests.cloudflareLine)
        try tell("netlify", "exit", "1")
        try tell("cloudflare_pages", "exit", "1")
        try await deploy(to: [netlify, cloudflare])
        XCTAssertEqual(try steps().count, 0)
    }

    /// True once the run's shown leg has printed its line, woken by each
    /// change; false when it has not in `seconds`, so a stand-in that ends
    /// without its line fails the test and does not hang the suite.
    func theLineCame(from runner: MultiDestinationDeployRunner, within seconds: TimeInterval) async -> Bool {
        let giveUpAt: Date = Date().addingTimeInterval(seconds)
        while true {
            let changed: XCTestExpectation = XCTestExpectation(description: "the leg's lines changed")
            withObservationTracking {
                _ = runner.activeRunner.deployReplacedLines
            } onChange: {
                changed.fulfill()
            }
            if !runner.activeRunner.deployReplacedLines.isEmpty {
                return true
            }
            let remaining: TimeInterval = giveUpAt.timeIntervalSinceNow
            if remaining <= 0 {
                return false
            }
            _ = await XCTWaiter().fulfillment(of: [changed], timeout: remaining)
        }
    }

    /// #1136: a Cancel after Cloudflare's website has gone out, while old
    /// versions are being deleted: the deploy is a step, and the next
    /// destination is never started.
    func testACancelAfterTheWebsiteHasGoneOutKeepsTheStep() async throws {
        try tell("cloudflare_pages", "line", UndoDeployStepTests.cloudflareLine)
        try tell("cloudflare_pages", "exit", "130")
        try tell("cloudflare_pages", "wentout", "yes")
        try tell("cloudflare_pages", "linger", "yes")
        try tell("netlify", "line", UndoDeployStepTests.netlifyLine)
        let runner: MultiDestinationDeployRunner = MultiDestinationDeployRunner()
        let destinations: [CourseConfiguration.DeployDestination] = [cloudflare, netlify]
        let run: Task<Void, any Error> = Task { @MainActor in
            try await deploy(to: destinations, runner: runner)
        }
        let lineCame: Bool = await theLineCame(from: runner, within: 30)
        XCTAssertTrue(lineCame, "the stand-in deploy.sh never printed PLANTOIR_DEPLOY_REPLACED: in 30 seconds")
        // Whether or not it came: the stand-in is ended, so the run ends too.
        runner.cancel()
        try await run.value
        XCTAssertTrue(runner.wasCancelled)
        let step: UndoStep = try XCTUnwrap(try steps().first, "the deploy that went out is a step")
        let website: [UndoOp] = websiteOps(in: step)
        XCTAssertEqual(website.count, 1)
        XCTAssertEqual(website.first?.target, "website:ICS3U/section1/cloudflare_pages")
        XCTAssertFalse(paths(in: step).contains(UndoDeployStepTests.stampPath), "Netlify never got the site")
    }

    /// #1136: with one destination, every website has gone out, so the
    /// section is stamped as deployed too, whatever the shell's ending.
    func testAWebsiteThatWentOutIsDeployedHoweverItsRunEnded() async throws {
        try tell("cloudflare_pages", "line", UndoDeployStepTests.cloudflareLine)
        try tell("cloudflare_pages", "exit", "130")
        try tell("cloudflare_pages", "wentout", "yes")
        let runner: MultiDestinationDeployRunner = MultiDestinationDeployRunner()
        try await deploy(to: [cloudflare], runner: runner)
        XCTAssertTrue(runner.outcome.allSucceeded)
        let step: UndoStep = try XCTUnwrap(try steps().first)
        XCTAssertEqual(websiteOps(in: step).count, 1)
        XCTAssertTrue(paths(in: step).contains(UndoDeployStepTests.stampPath))
    }

    /// #1136: a folder is judged by its run's ending alone, line or no line.
    func testAFolderWhoseRunFailedIsNotDeployedByItsLine() async throws {
        try tell(
            "local_folder", "line",
            "PLANTOIR_DEPLOY_REPLACED: {\"destination\":\"local_folder\",\"before\":null,"
                + "\"after\":null,\"kept\":null,\"added\":[]}"
        )
        try tell("local_folder", "exit", "130")
        try tell("local_folder", "wentout", "yes")
        let runner: MultiDestinationDeployRunner = MultiDestinationDeployRunner()
        try await deploy(to: [folder], runner: runner)
        XCTAssertFalse(runner.outcome.allSucceeded)
        XCTAssertEqual(try steps().count, 0)
    }

    /// (5) The built-in assistant with no section window: the same step,
    /// made by that assistant.
    func testTheBuiltInAssistantsDeployIsTheSameStep() async throws {
        try tell("netlify", "line", UndoDeployStepTests.netlifyLine)
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.chooseWorkspace(at: root)
        var found: Course?
        for candidate in workspace.courses where candidate.code == "ICS3U" {
            found = candidate
        }
        let work: AssistToolchainWork = AssistToolchainWork(workspace: workspace)
        let maker: UndoStepMaker = UndoStepMaker(madeBy: "builtInAssistant:abc", action: UndoDeployOffer.deployActionKey)
        let result: AssistSiteWorkResult = await work.deploy(course: try XCTUnwrap(found), sectionNumber: 1, maker: maker)
        XCTAssertTrue(result.succeeded, result.message)
        let made: [UndoStep] = try steps()
        XCTAssertEqual(made.count, 1)
        XCTAssertEqual(made.first?.madeBy, "builtInAssistant:abc")
        XCTAssertEqual(made.first?.action?.key, UndoDeployOffer.deployActionKey)
        XCTAssertEqual(websiteOps(in: try XCTUnwrap(made.first)).count, 1)
    }

    /// (6) An outside assistant's deploy records nothing (Round 27 numbers 3
    /// and 5), so an earlier deploy step then reads as changed since.
    func testAnOutsideAssistantsDeployRecordsNothing() async throws {
        try tell("netlify", "line", UndoDeployStepTests.netlifyLine)
        try await deploy(to: [netlify])
        let earlier: UndoStep = try XCTUnwrap(try steps().first)
        let outsideLine: String = "PLANTOIR_DEPLOY_REPLACED: {\"destination\":\"netlify\",\"site\":\"3f1c\","
            + "\"before\":\"6751b2\",\"beforeCreated\":\"2026-12-17T01:00:00.000Z\",\"after\":\"6752c3\"}"
        try tell("netlify", "line", outsideLine)
        try await deploy(to: [netlify], maker: UndoStepMaker.outsideAssistant(UndoDeployOffer.deployActionKey))
        XCTAssertEqual(try steps().count, 1, "the outside assistant's deploy is not on the list")
        let op: UndoOp = try XCTUnwrap(websiteOps(in: earlier).first)
        let live: UndoJSON = version("site", "3f1c", "6752c3")
        XCTAssertEqual(UndoDeployStep.undoVerdict(op, live: live, stoodIn: nil), .changedSince)
        // Its folder leg keeps nothing in the working folder (review of
        // D3a, MEDIUM 1): no step would ever remove what it kept.
        try await deploy(to: [folder], maker: UndoStepMaker.outsideAssistant(UndoDeployOffer.deployActionKey))
        XCTAssertEqual(try steps().count, 1, "the outside assistant's folder deploy is not on the list")
        XCTAssertEqual(keptDeployFolders(), [], "an outside assistant's folder leg keeps nothing in the held place")
    }

    /// A folder leg that kept what it replaced and then failed leaves no
    /// kept folder behind (review of D3a, LOW 2): no step names it.
    func testAFolderLegThatKeptAndFailedLeavesNothingKept() async throws {
        try tell("local_folder", "keepfirst", "yes")
        try tell("local_folder", "exit", "1")
        try await deploy(to: [folder])
        XCTAssertEqual(try steps().count, 0, "a deploy with no leg that succeeded is no step")
        XCTAssertEqual(keptDeployFolders(), [], "the failed leg's kept folder is removed")
    }

    /// The names of the deploys' kept folders in the held place.
    func keptDeployFolders() -> [String] {
        let held: URL = root.appendingPathComponent(UndoHeldByZip.heldPlace, isDirectory: true)
        let names: [String] = (try? FileManager.default.contentsOfDirectory(atPath: held.path)) ?? []
        var result: [String] = []
        for name in names where name.hasPrefix(UndoDeployRecord.keptFolderPrefix) {
            result.append(name)
        }
        return result
    }

    /// (7) A first deploy: before null, and the site record it wrote is
    /// never an op (Round 9 Q1: the address is kept).
    func testAFirstDeployRecordsNullBeforeAndNotTheSiteRecord() async throws {
        let line: String = "PLANTOIR_DEPLOY_REPLACED: {\"destination\":\"netlify\",\"site\":\"3f1c\","
            + "\"before\":null,\"beforeCreated\":null,\"after\":\"6751b2\"}"
        try tell("netlify", "line", line)
        try tell("netlify", "siterecord", "yes")
        try await deploy(to: [netlify])
        let step: UndoStep = try XCTUnwrap(try steps().first)
        let op: UndoOp = try XCTUnwrap(websiteOps(in: step).first)
        XCTAssertEqual(op.valueBefore, .null)
        XCTAssertNil(op.beforeCreated)
        XCTAssertTrue(UndoDeployStep.shapeIsKnown(op))
        for path in paths(in: step) {
            XCTAssertFalse(path.contains(".netlify_sites"), "the site record is kept, never an op: \(path)")
        }
        XCTAssertTrue(FileManager.default.fileExists(atPath: courseURL.path + "/.netlify_sites/section1.json"))
    }

    /// (8) `"before":"unknown"` is recorded as unknown (D2: its Undo is
    /// refused as changed since).
    func testAnUnknownBeforeIsRecordedAsUnknown() async throws {
        try tell("cloudflare_pages", "line", "PLANTOIR_DEPLOY_REPLACED: {\"destination\":\"cloudflare_pages\","
            + "\"project\":\"ics3u-s1\",\"before\":\"unknown\",\"after\":\"cf-new\"}")
        try await deploy(to: [cloudflare])
        let step: UndoStep = try XCTUnwrap(try steps().first)
        let op: UndoOp = try XCTUnwrap(websiteOps(in: step).first)
        XCTAssertEqual(op.target, "website:ICS3U/section1/cloudflare_pages")
        XCTAssertEqual(op.valueBefore, .string(UndoDeployStep.unknownBefore))
        XCTAssertEqual(op.valueAfter, version("project", "ics3u-s1", "cf-new"))
        XCTAssertTrue(UndoDeployStep.shapeIsKnown(op))
    }

    /// (9) The list's lock is never held across the upload: a step the
    /// teacher makes while the deploy runs goes in at once and sits below
    /// the deploy's step.
    func testAStepMadeDuringTheDeploySitsBelowIt() async throws {
        try tell("netlify", "line", UndoDeployStepTests.netlifyLine)
        try tell("netlify", "wait", "yes")
        let started: URL = root.appendingPathComponent("leg-netlify.started")
        let running: Task<Void, Error> = Task { @MainActor in
            try await self.deploy(to: [self.netlify])
        }
        var waited: Int = 0
        while !FileManager.default.fileExists(atPath: started.path) && waited < 200 {
            try await Task.sleep(for: .milliseconds(50))
            waited += 1
        }
        XCTAssertTrue(FileManager.default.fileExists(atPath: started.path), "the upload began")
        let page: URL = courseURL.appendingPathComponent("section1/All Classes/Notes.md")
        let teachers: JournaledStep = JournaledStep(
            course: try course(), section: 1, maker: UndoStepMaker.sheet("publishPages")
        )
        teachers.write("Notes\n", to: page)
        try await teachers.makeOffTheMainActor()
        try "go".write(to: root.appendingPathComponent("leg-netlify.go"), atomically: true, encoding: .utf8)
        try await running.value
        let made: [UndoStep] = try steps()
        XCTAssertEqual(made.count, 2)
        XCTAssertEqual(made.first?.action?.key, "publishPages", "the teacher's step is below")
        XCTAssertEqual(made.last?.action?.key, UndoDeployOffer.deployActionKey, "the deploy's step is on top")
    }

    /// (10) The folder leg is given `--keep-replaced-in` with a place inside
    /// the working folder's held place; the web legs are not.
    func testTheFolderLegKeepsWhatItReplacesInTheHeldPlace() async throws {
        try tell("netlify", "line", UndoDeployStepTests.netlifyLine)
        try await deploy(to: [netlify, folder])
        let words: String = (try? String(contentsOf: root.appendingPathComponent("deploy-words.txt"), encoding: .utf8)) ?? ""
        var folderWords: String = ""
        var netlifyWords: String = ""
        for line in words.components(separatedBy: "\n") {
            if line.contains("--to-folder") {
                folderWords = line
            } else if line.contains("--target netlify") {
                netlifyWords = line
            }
        }
        let held: String = root.path + "/" + UndoHeldByZip.heldPlace + "/"
        XCTAssertTrue(folderWords.contains("--keep-replaced-in " + held), folderWords)
        XCTAssertFalse(netlifyWords.contains("--keep-replaced-in"), netlifyWords)
        let step: UndoStep = try XCTUnwrap(try steps().first)
        let folderOp: UndoOp = try XCTUnwrap(folderOps(in: step).first)
        let keptIn: String = try XCTUnwrap(folderOp.keptIn)
        XCTAssertTrue(UndoHeldByZip.isInTheHeldPlace(keptIn), keptIn)
        XCTAssertTrue(FileManager.default.fileExists(atPath: root.path + "/" + keptIn + "/index.html"))
    }

    /// The kept folder goes when its step leaves the list, by the held
    /// place's prune.
    func testTheKeptFolderIsPrunedWithItsStep() async throws {
        try await deploy(to: [folder])
        let step: UndoStep = try XCTUnwrap(try steps().first)
        let keptIn: String = try XCTUnwrap(folderOps(in: step).first?.keptIn)
        XCTAssertTrue(FileManager.default.fileExists(atPath: root.path + "/" + keptIn))
        UndoHeldByZip.releaseZipsInTheHeldPlace(of: step, root: root)
        XCTAssertFalse(FileManager.default.fileExists(atPath: root.path + "/" + keptIn))
    }

    /// A folder leg whose keeping failed (`"kept":null`) records no
    /// folderDeploy op: its Undo could only guess.
    func testAFolderLegThatKeptNothingIsNoOp() async throws {
        try tell("netlify", "line", UndoDeployStepTests.netlifyLine)
        let blocked: URL = root.appendingPathComponent(UndoHeldByZip.heldPlace)
        try FileManager.default.createDirectory(at: blocked.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data("not a folder".utf8).write(to: blocked)
        try await deploy(to: [netlify, folder])
        let step: UndoStep = try XCTUnwrap(try steps().first)
        XCTAssertEqual(websiteOps(in: step).count, 1)
        XCTAssertEqual(folderOps(in: step).count, 0)
    }
}
