import XCTest
@testable import QuartzTeachers

/// #1071 D3b: the build before a deploy the app starts passes
/// `--report-preflight-changes`, so its preflight writes nothing inside the
/// course; the report is read and checked as a preview's is
/// (`PreviewSettingsStep`), held until the legs finish, and lands in the
/// deploy's ONE step (D3a), so Undo Deploy takes it back too. No leg that
/// succeeded: nothing lands. A page changed during the upload: the step is
/// recorded without the report's part. A skipped build: no report. An
/// outside assistant's deploy makes no step, and its build is not given the
/// flag (Round 27: its changes are made as before, without a step).
///
/// The launchers are stand-ins in a throwaway working folder: the build
/// copies a prepared report into the file it is named and prints the line
/// with its SHA-256; each leg prints its line and exits as told. Nothing is
/// built and no host is ever reached.
///
/// Resets `CourseActivity`, `PreviewLeases` and `WorkLeaseRegistry`,
/// process-wide state, around every test; safe only because the scheme runs
/// test classes one at a time (`parallelizable = "NO"`).
@MainActor
final class UndoDeployPreflightTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = URL(fileURLWithPath: "/")

    var listFolder: URL = URL(fileURLWithPath: "/")

    var previousTrail: ProblemReportStore = ActivityTrail.store

    static let netlifyLine: String = "PLANTOIR_DEPLOY_REPLACED: {\"destination\":\"netlify\",\"site\":\"3f1c\","
        + "\"before\":\"6750a1\",\"beforeCreated\":\"2026-12-01T08:15:00.000Z\",\"after\":\"6751b2\"}"

    static let cloudflareLine: String = "PLANTOIR_DEPLOY_REPLACED: {\"destination\":\"cloudflare_pages\","
        + "\"project\":\"ics3u-s1\",\"before\":\"c1\",\"after\":\"c2\"}"

    /// What each build says of the page its report dates.
    static let datedLine: String = "PLANTOIR_DATED: {\"course\": \"ICS3U\", \"section\": 1, "
        + "\"pages\": [\"section1/All Classes/Notes\"]}"

    static let pageText: String = "Notes for the class\n"

    static let consoleSentence: String = "Found a new folder for D3b's test"

    let netlify: CourseConfiguration.DeployDestination = CourseConfiguration.DeployDestination(type: "netlify", path: "")

    let cloudflare: CourseConfiguration.DeployDestination = CourseConfiguration.DeployDestination(
        type: "cloudflare_pages", path: ""
    )

    // MARK: - Computed properties

    var courseURL: URL {
        return root.appendingPathComponent("courses/ICS3U", isDirectory: true)
    }

    var configURL: URL {
        return courseURL.appendingPathComponent("course_config.json")
    }

    var pageURL: URL {
        return courseURL.appendingPathComponent("section1/All Classes/Notes.md")
    }

    var buildsFolder: URL {
        return BuildOutputLocation.buildsFolder(forWorkingFolder: root)
    }

    // MARK: - Setting up

    override func setUp() async throws {
        CourseActivity.reset()
        PreviewLeases.reset()
        WorkLeaseRegistry.reset()
        ScriptRunner.refusesNewRuns = false
        let unique: String = UUID().uuidString
        let temporary: URL = FileManager.default.temporaryDirectory
        root = temporary.appendingPathComponent("undo-deploy-preflight-\(unique)", isDirectory: true)
        listFolder = temporary.appendingPathComponent("undo-deploy-preflight-list-\(unique)", isDirectory: true)
        try FileManager.default.createDirectory(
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
            .write(to: configURL)
        try Data(UndoDeployPreflightTests.pageText.utf8).write(to: pageURL)
        UndoJournalLocation.folderOverride = listFolder
        previousTrail = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent(".trail"))
        ScheduledDeploy.launchAgentsDirectoryOverride = root.appendingPathComponent("LaunchAgents")
        ScheduledDeploy.scheduledScriptsDirectoryOverride = root.appendingPathComponent("scheduled")
        try stubTheLaunchers()
        try writeTheReport()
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
        try? FileManager.default.removeItem(at: buildsFolder)
    }

    // MARK: - Helpers

    /// A stand-in `preview.sh` that writes down its words and, when it is
    /// named a report file, copies `report.json` there and prints the line
    /// with the file's SHA-256, as `build_site.py` does; it writes nothing
    /// in the course. A stand-in `deploy.sh` for a web host's leg: writes
    /// down its words; once told that it rebuilds (`rebuilds.txt`), reports
    /// as the build does when it is named a file, and writes the page itself
    /// when it is not, as `deploy.py`'s own rebuild did before #1097; waits
    /// for a go file if told to, exits as told, else prints its line.
    func stubTheLaunchers() throws {
        let build: String = """
        #!/bin/bash
        echo "$*" >> "\(root.path)/build-words.txt"
        report=""
        while [[ $# -gt 0 ]]; do
          case "$1" in
            --report-preflight-changes) report="$2"; shift ;;
          esac
          shift
        done
        if [[ -n "$report" ]]; then
          mkdir -p "$(dirname "$report")"
          cp "\(root.path)/report.json" "$report"
          sha="$(shasum -a 256 "$report" | cut -d' ' -f1)"
          echo '\(UndoDeployPreflightTests.datedLine)'
          echo "PLANTOIR_PREFLIGHT_CHANGES: {\\"sha256\\": \\"$sha\\"}"
        fi
        exit 0
        """
        try build.write(to: root.appendingPathComponent("preview.sh"), atomically: true, encoding: .utf8)
        let deploy: String = """
        #!/bin/bash
        echo "$*" >> "\(root.path)/deploy-words.txt"
        leg="\(root.path)/leg-netlify"
        line='\(UndoDeployPreflightTests.netlifyLine)'
        report=""
        while [[ $# -gt 0 ]]; do
          case "$1" in
            --report-preflight-changes) report="$2"; shift ;;
            --target) [[ "$2" == "cloudflare" ]] && line='\(UndoDeployPreflightTests.cloudflareLine)'; shift ;;
          esac
          shift
        done
        if [[ -f "\(root.path)/rebuilds.txt" ]]; then
          if [[ -n "$report" ]]; then
            mkdir -p "$(dirname "$report")"
            cp "\(root.path)/report.json" "$report"
            sha="$(shasum -a 256 "$report" | cut -d' ' -f1)"
            echo '\(UndoDeployPreflightTests.datedLine)'
            echo "PLANTOIR_PREFLIGHT_CHANGES: {\\"sha256\\": \\"$sha\\"}"
          else
            printf 'written by the rebuild itself' >> "\(pageURL.path)"
          fi
        fi
        if [[ -f "$leg.wait" ]]; then
          touch "$leg.started"
          for i in $(seq 1 300); do [[ -f "$leg.go" ]] && break; sleep 0.05; done
        fi
        code=0
        [[ -f "$leg.exit" ]] && code="$(cat "$leg.exit")"
        [[ "$code" == "0" ]] || exit "$code"
        echo "$line"
        exit 0
        """
        try deploy.write(to: root.appendingPathComponent("deploy.sh"), atomically: true, encoding: .utf8)
    }

    /// The report the build hands over: a settings member (a folder it
    /// found) and a folder note's page, each with the SHA-256 of the bytes
    /// as they stand now, and one console sentence.
    func writeTheReport() throws {
        let configSha: String = PreviewSettingsStep.sha256Hex(try Data(contentsOf: configURL))
        let pageSha: String = PreviewSettingsStep.sha256Hex(try Data(contentsOf: pageURL))
        let report: [String: Any] = [
            "config": [
                "readSha": configSha,
                "members": [
                    "per_section_folders": ["before": ["All Classes"], "after": ["All Classes", "Unit 1"]],
                ],
            ],
            "pages": [
                ["path": "section1/All Classes/Notes.md", "readSha": pageSha, "from": 0, "remove": 0, "insert": "# Notes\n"],
            ],
            "console": [UndoDeployPreflightTests.consoleSentence],
        ]
        try JSONSerialization.data(withJSONObject: report, options: [.sortedKeys])
            .write(to: root.appendingPathComponent("report.json"))
    }

    func tell(_ what: String, _ text: String) throws {
        try text.write(to: root.appendingPathComponent("leg-netlify.\(what)"), atomically: true, encoding: .utf8)
    }

    func course() throws -> Course {
        let configuration: CourseConfiguration = try CourseConfiguration(contentsOf: configURL)
        return Course(code: "ICS3U", directoryURL: courseURL, configuration: configuration)
    }

    /// Runs a deploy with its build first (unless `buildReason` is nil) and
    /// answers the runner, so a test can read its console.
    @discardableResult
    func deploy(
        buildReason: BuildFreshness.RebuildReason? = .neverBuilt,
        toCloudflareToo: Bool = false,
        maker: UndoStepMaker = UndoStepMaker.sheet(UndoDeployOffer.deployActionKey)
    ) async throws -> MultiDestinationDeployRunner {
        let runner: MultiDestinationDeployRunner = MultiDestinationDeployRunner()
        await runner.run(
            course: try course(),
            sectionNumber: 1,
            destinations: toCloudflareToo ? [netlify, cloudflare] : [netlify],
            cloudflareAccountID: "acct",
            workingDirectory: root,
            buildReason: buildReason,
            maker: maker
        )
        return runner
    }

    /// The steps on the working folder's own list, oldest first.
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

    func paths(in step: UndoStep) -> [String] {
        var result: [String] = []
        for op in step.ops {
            if let path = op.path {
                result.append(path)
            }
        }
        return result
    }

    func buildWords() -> String {
        let url: URL = root.appendingPathComponent("build-words.txt")
        return (try? String(contentsOf: url, encoding: .utf8)) ?? ""
    }

    /// The words each leg's `deploy.sh` was given, one line a leg.
    func deployWords() -> [String] {
        let url: URL = root.appendingPathComponent("deploy-words.txt")
        let text: String = (try? String(contentsOf: url, encoding: .utf8)) ?? ""
        var result: [String] = []
        for line in text.components(separatedBy: "\n") where !line.isEmpty {
            result.append(line)
        }
        return result
    }

    func theLegsRebuild() throws {
        try "yes".write(to: root.appendingPathComponent("rebuilds.txt"), atomically: true, encoding: .utf8)
    }

    /// How many times a text holds another.
    func count(of wanted: String, in text: String) -> Int {
        return text.components(separatedBy: wanted).count - 1
    }

    /// The report files left in the builds folder.
    func reportFilesLeft() -> [String] {
        let names: [String] = (try? FileManager.default.contentsOfDirectory(atPath: buildsFolder.path)) ?? []
        var result: [String] = []
        for name in names where PreviewSettingsStep.isAReportFile(named: name) {
            result.append(name)
        }
        return result
    }

    func console(of runner: MultiDestinationDeployRunner) -> String {
        guard let leg = runner.legs.first else {
            return ""
        }
        return leg.runner.transcript.recentText(maximumCharacters: 20000)
    }

    static let configPath: String = "courses/ICS3U/course_config.json"

    static let pagePath: String = "courses/ICS3U/section1/All Classes/Notes.md"

    // MARK: - Tests

    /// (1) The deploy's build is given the flag and a new report file in the
    /// working folder's builds folder, after `--for-deploy`.
    func testTheBuildIsGivenTheFlagAndAReportFileInTheBuildsFolder() async throws {
        try await deploy()
        let words: String = buildWords()
        XCTAssertTrue(words.contains("--for-deploy"), words)
        XCTAssertTrue(words.contains(PreviewSettingsStep.reportFlag + " " + buildsFolder.path + "/"), words)
        XCTAssertTrue(words.contains(PreviewSettingsStep.reportFilePrefix), words)
        XCTAssertEqual(reportFilesLeft(), [], "the report file is removed once it is read")
    }

    /// (2) A report with a folder note and a settings member: both are ops
    /// of the deploy's one step, landed through the door; no step of their
    /// own ("Undo Preview").
    func testTheReportLandsAsOpsOfTheDeploysStep() async throws {
        try await deploy()
        let made: [UndoStep] = try steps()
        XCTAssertEqual(made.count, 1, "one step: the deploy's")
        let step: UndoStep = try XCTUnwrap(made.first)
        XCTAssertEqual(step.action?.key, UndoDeployOffer.deployActionKey)
        let paths: [String] = paths(in: step)
        XCTAssertTrue(paths.contains(UndoDeployPreflightTests.configPath), "\(paths)")
        XCTAssertTrue(paths.contains(UndoDeployPreflightTests.pagePath), "\(paths)")
        let page: String = try String(contentsOf: pageURL, encoding: .utf8)
        XCTAssertEqual(page, "# Notes\n" + UndoDeployPreflightTests.pageText)
        let settings: CourseConfiguration = try CourseConfiguration(contentsOf: configURL)
        XCTAssertTrue(settings.perSectionFolders.contains("Unit 1"))
    }

    /// (3) A page changed between the build and the end of the upload: the
    /// deploy's step is recorded without the report's part, the page as the
    /// teacher left it, the settings untouched.
    func testAPageChangedDuringTheUploadDropsTheReportsPart() async throws {
        try tell("wait", "yes")
        let started: URL = root.appendingPathComponent("leg-netlify.started")
        let running: Task<MultiDestinationDeployRunner, Error> = Task { @MainActor in
            return try await self.deploy()
        }
        var waited: Int = 0
        while !FileManager.default.fileExists(atPath: started.path) && waited < 200 {
            try await Task.sleep(for: .milliseconds(50))
            waited += 1
        }
        XCTAssertTrue(FileManager.default.fileExists(atPath: started.path), "the upload began")
        try "Typed during the upload\n".write(to: pageURL, atomically: true, encoding: .utf8)
        try "go".write(to: root.appendingPathComponent("leg-netlify.go"), atomically: true, encoding: .utf8)
        let runner: MultiDestinationDeployRunner = try await running.value
        let made: [UndoStep] = try steps()
        XCTAssertEqual(made.count, 1, "the deploy is still a step")
        let paths: [String] = paths(in: try XCTUnwrap(made.first))
        XCTAssertFalse(paths.contains(UndoDeployPreflightTests.pagePath), "\(paths)")
        XCTAssertFalse(paths.contains(UndoDeployPreflightTests.configPath), "\(paths)")
        XCTAssertEqual(try String(contentsOf: pageURL, encoding: .utf8), "Typed during the upload\n")
        let settings: CourseConfiguration = try CourseConfiguration(contentsOf: configURL)
        XCTAssertFalse(settings.perSectionFolders.contains("Unit 1"))
        XCTAssertFalse(console(of: runner).contains(UndoDeployPreflightTests.consoleSentence))
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertTrue(
            trail.contains("recording the folders and folder notes the build found"),
            "review of D3b, LOW 1: the dropped part is said on the trail"
        )
    }

    /// (4) Every leg failed: nothing lands, no step, the report file gone.
    func testNoLegSucceededLandsNothing() async throws {
        try tell("exit", "1")
        let runner: MultiDestinationDeployRunner = try await deploy()
        XCTAssertTrue(buildWords().contains(PreviewSettingsStep.reportFlag), "the build was given the flag")
        XCTAssertEqual(try steps().count, 0)
        XCTAssertEqual(try String(contentsOf: pageURL, encoding: .utf8), UndoDeployPreflightTests.pageText)
        let settings: CourseConfiguration = try CourseConfiguration(contentsOf: configURL)
        XCTAssertFalse(settings.perSectionFolders.contains("Unit 1"))
        XCTAssertEqual(reportFilesLeft(), [])
        XCTAssertFalse(console(of: runner).contains(UndoDeployPreflightTests.consoleSentence))
    }

    /// (5) The build was skipped (the built site is fresh, #768): no report,
    /// and the step holds no part of one.
    func testASkippedBuildMakesAStepWithNoReportsPart() async throws {
        try await deploy(buildReason: nil)
        XCTAssertEqual(buildWords(), "", "no build ran")
        let made: [UndoStep] = try steps()
        XCTAssertEqual(made.count, 1)
        let paths: [String] = paths(in: try XCTUnwrap(made.first))
        XCTAssertFalse(paths.contains(UndoDeployPreflightTests.configPath), "\(paths)")
        XCTAssertFalse(paths.contains(UndoDeployPreflightTests.pagePath), "\(paths)")
    }

    /// (6) The report's console sentences are shown once the step is made,
    /// as a preview's are.
    func testTheConsoleSentencesShowWhenTheStepIsMade() async throws {
        let runner: MultiDestinationDeployRunner = try await deploy()
        XCTAssertEqual(try steps().count, 1)
        XCTAssertTrue(console(of: runner).contains(UndoDeployPreflightTests.consoleSentence))
    }

    /// An outside assistant's deploy makes no step (Round 27), so its build
    /// is not given the flag: what it changes is made as before.
    func testAnOutsideAssistantsBuildIsNotGivenTheFlag() async throws {
        try await deploy(maker: UndoStepMaker.outsideAssistant(UndoDeployOffer.deployActionKey))
        let words: String = buildWords()
        XCTAssertTrue(words.contains("--for-deploy"), words)
        XCTAssertFalse(words.contains(PreviewSettingsStep.reportFlag), words)
        XCTAssertEqual(try steps().count, 0)
    }

    /// #1097: each leg is given a report file of its own, for a rebuild it
    /// makes for its destination's address, whether or not a build ran first.
    func testEachLegIsGivenAReportFileOfItsOwn() async throws {
        try await deploy(buildReason: nil, toCloudflareToo: true)
        let words: [String] = deployWords()
        XCTAssertEqual(words.count, 2)
        var files: Set<String> = []
        for line in words {
            let parts: [String] = line.components(separatedBy: PreviewSettingsStep.reportFlag + " ")
            XCTAssertEqual(parts.count, 2, line)
            let file: String = parts.last?.components(separatedBy: ".json").first ?? ""
            XCTAssertTrue(file.hasPrefix(buildsFolder.path + "/" + PreviewSettingsStep.reportFilePrefix), line)
            files.insert(file)
        }
        XCTAssertEqual(files.count, 2, "one file a leg")
        XCTAssertEqual(reportFilesLeft(), [])
    }

    /// #1097: no build ran first and the leg built again for its address:
    /// what it found lands in the deploy's one step, and nothing before it.
    func testALegsOwnRebuildLandsInTheDeploysStep() async throws {
        try theLegsRebuild()
        let runner: MultiDestinationDeployRunner = try await deploy(buildReason: nil)
        let made: [UndoStep] = try steps()
        XCTAssertEqual(made.count, 1)
        let paths: [String] = paths(in: try XCTUnwrap(made.first))
        XCTAssertTrue(paths.contains(UndoDeployPreflightTests.configPath), "\(paths)")
        XCTAssertTrue(paths.contains(UndoDeployPreflightTests.pagePath), "\(paths)")
        XCTAssertEqual(try String(contentsOf: pageURL, encoding: .utf8), "# Notes\n" + UndoDeployPreflightTests.pageText)
        XCTAssertTrue(console(of: runner).contains(UndoDeployPreflightTests.consoleSentence))
        XCTAssertEqual(reportFilesLeft(), [])
    }

    /// #1097: a build first, then a rebuild by each of two hosts' legs: the
    /// newest report lands once, its sentence is shown once, its pages are
    /// on the trail once, and nothing is said to have been dropped.
    func testTheNewestOfSeveralReportsLandsOnce() async throws {
        try theLegsRebuild()
        let runner: MultiDestinationDeployRunner = try await deploy(toCloudflareToo: true)
        XCTAssertEqual(deployWords().count, 2)
        let made: [UndoStep] = try steps()
        XCTAssertEqual(made.count, 1)
        var pageOps: Int = 0
        for path in paths(in: try XCTUnwrap(made.first)) where path == UndoDeployPreflightTests.pagePath {
            pageOps += 1
        }
        XCTAssertEqual(pageOps, 1)
        XCTAssertEqual(try String(contentsOf: pageURL, encoding: .utf8), "# Notes\n" + UndoDeployPreflightTests.pageText)
        var consoles: String = ""
        for leg in runner.legs {
            consoles += leg.runner.transcript.recentText(maximumCharacters: 20000) + "\n"
        }
        XCTAssertEqual(count(of: UndoDeployPreflightTests.consoleSentence, in: consoles), 1, consoles)
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertEqual(count(of: "section1/All Classes/Notes", in: trail), 1, trail)
        XCTAssertFalse(trail.contains("recording the folders and folder notes the build found"), trail)
        XCTAssertEqual(reportFilesLeft(), [])
    }

    /// #1097: one leg rebuilds in the same run as the build before it, on
    /// the same console: its report still takes the first one's place.
    func testARebuildOnTheBuildsOwnConsoleIsReadToo() async throws {
        try theLegsRebuild()
        try await deploy()
        XCTAssertEqual(try steps().count, 1)
        XCTAssertEqual(reportFilesLeft(), [], "the second report was read and removed")
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertEqual(count(of: "section1/All Classes/Notes", in: trail), 1, trail)
        XCTAssertFalse(trail.contains("recording the folders and folder notes the build found"), trail)
    }

    /// #1097: an outside assistant's deploy is no step, so its legs' own
    /// rebuilds write as before.
    func testAnOutsideAssistantsLegsAreNotGivenAFile() async throws {
        try await deploy(maker: UndoStepMaker.outsideAssistant(UndoDeployOffer.deployActionKey))
        let words: [String] = deployWords()
        XCTAssertEqual(words.count, 1)
        XCTAssertFalse(words[0].contains(PreviewSettingsStep.reportFlag), words[0])
    }

    /// (7) The writer scan has no entry waiting for #1071's deploy build.
    func testTheScanHasNoWaitForTheDeploysBuild() {
        var waiting: [String] = []
        for (path, entry) in UndoWriterScanTests.allowed where entry.reason.contains("waitsFor: #1071") {
            waiting.append(path)
        }
        waiting.sort()
        XCTAssertEqual(waiting, [])
    }
}
