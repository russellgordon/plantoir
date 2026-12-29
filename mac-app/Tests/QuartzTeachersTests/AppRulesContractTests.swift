import XCTest
@testable import QuartzTeachers

/// Runs `contracts/app-rules.json` — the rules both apps must agree on that
/// have nothing to do with the assistant.
///
/// Same division as the assistant contract, for the same reason. The cases are
/// data, so the Windows suite runs the identical list; the setup is Swift,
/// because only this side knows what a `CourseConfiguration` is. And the
/// expectations are AUTHORED rather than generated wherever a regression must
/// be catchable: a readout of the code cannot fail when the code changes.
@MainActor
final class AppRulesContractTests: XCTestCase {

    // MARK: - The launcher's arguments

    /// The bug this exists for was silent. The assistant built its own
    /// `deploy.sh` arguments, never passed `--target cloudflare`, and a
    /// Cloudflare course deployed to Netlify: no error, no failure, the site
    /// simply appeared on the wrong host.
    func testDeployArgumentsAreWhatTheContractSays() throws {
        let rules: [String: Any] = try AppRulesContractTests.readRules()
        let section: [String: Any] = try XCTUnwrap(rules["deployArguments"] as? [String: Any])

        for testCase in try XCTUnwrap(section["cases"] as? [[String: Any]]) {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let configuration: CourseConfiguration = try roundTripped(
                try XCTUnwrap(testCase["configuration"] as? [String: Any])
            )
            // Absent means "somebody is at the computer", which is every
            // case written before a scheduled deploy could say otherwise.
            let arguments: [String] = DeployCommand.arguments(
                courseCode: try XCTUnwrap(testCase["course"] as? String),
                sectionNumber: try XCTUnwrap(testCase["section"] as? Int),
                configuration: configuration,
                cloudflareAccountID: testCase["cloudflareAccountID"] as? String ?? "",
                unattended: testCase["unattended"] as? Bool ?? false
            )
            XCTAssertEqual(arguments, try XCTUnwrap(testCase["expectArguments"] as? [String]), name)
        }
    }

    // MARK: - What a teacher is told about what they typed

    func testTheValidationSaysWhatTheContractSays() throws {
        let rules: [String: Any] = try AppRulesContractTests.readRules()
        let section: [String: Any] = try XCTUnwrap(rules["configurationRules"] as? [String: Any])

        for testCase in try XCTUnwrap(section["cloudflareAccountID"] as? [[String: Any]]) {
            let input: String = try XCTUnwrap(testCase["input"] as? String)
            XCTAssertEqual(
                CourseConfiguration.cloudflareAccountProblem(forID: input),
                testCase["expectProblem"] as? String,
                "Cloudflare Account ID \"\(input)\""
            )
        }

        for testCase in try XCTUnwrap(section["customDomain"] as? [[String: Any]]) {
            let input: String = try XCTUnwrap(testCase["input"] as? String)
            XCTAssertEqual(
                CourseConfiguration.normalizedCustomDomain(input),
                try XCTUnwrap(testCase["expectNormalized"] as? String),
                "Custom domain \"\(input)\""
            )
        }

        // The folder cases need a real filesystem, so the contract writes
        // tokens and the runner supplies the paths — which keeps the CASES
        // portable while the setup stays local. A Windows runner substitutes
        // its own paths for the same three tokens.
        let root: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("deploy-folder-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: root) }
        let realFile: URL = root.appendingPathComponent("not-a-folder.txt")
        try "x".write(to: realFile, atomically: true, encoding: .utf8)

        for testCase in try XCTUnwrap(section["deployFolder"] as? [[String: Any]]) {
            let written: String = try XCTUnwrap(testCase["input"] as? String)
            let input: String = written
                .replacingOccurrences(of: "@MISSING@", with: root.appendingPathComponent("nope").path)
                .replacingOccurrences(of: "@FILE@", with: realFile.path)
                .replacingOccurrences(of: "@FOLDER@", with: root.path)
            XCTAssertEqual(
                CourseConfiguration.deployFolderProblem(forPath: input),
                testCase["expectProblem"] as? String,
                "Deploy folder \"\(written)\""
            )
        }
    }

    // MARK: - The milestones, and where their markers come from

    /// The generated readout is still what `TaskMilestones` holds.
    func testTheCommittedMilestonesAreWhatTheAppWatchesFor() throws {
        let committed: [String: Any] = try XCTUnwrap(
            (try AppRulesContractTests.readRules())["milestones"] as? [String: Any]
        )
        let generated: [String: Any] = try XCTUnwrap(
            AppRulesContract.generated()["milestones"] as? [String: Any]
        )
        let left: Data = try AssistContract.encode(["value": generated])
        let right: Data = try AssistContract.encode(["value": committed])
        XCTAssertEqual(
            String(decoding: right, as: UTF8.self), String(decoding: left, as: UTF8.self),
            "contracts/app-rules.json no longer matches TaskMilestones."
            + "\n\nRegenerate it:\n    Plantoir --write-contracts contracts"
        )
    }

    /// Every milestone list the app HAS reaches the readout.
    ///
    /// This is the test whose absence let #82 happen. `AppRulesContract` kept
    /// its own array naming eight lists while `TaskMilestones` had nine, so
    /// `exampleCourse` was in no readout — and
    /// `testEveryMarkerIsClassifiedAndTheClassificationIsTrue` could not
    /// notice, because it walks the READOUT rather than the code the readout
    /// is of. A readout cannot catch a regression in the thing it reads, and
    /// that applies to its COMPLETENESS as much as to its contents.
    ///
    /// The fix is structural — the readout is now built from
    /// `TaskMilestones.allLists` — so this can no longer fail by omission. It
    /// is kept so that a change reintroducing a second hand-kept array goes
    /// red instead of quietly dropping a task again.
    func testEveryMilestoneListReachesTheReadout() throws {
        let milestones: [String: Any] = try XCTUnwrap(
            (try AppRulesContractTests.readRules())["milestones"] as? [String: Any]
        )

        var expected: [String] = []
        for entry in TaskMilestones.allLists {
            expected.append(entry.name)
        }
        expected.sort()

        var written: [String] = []
        for key in milestones.keys {
            if key != "note" {
                written.append(key)
            }
        }
        written.sort()

        XCTAssertEqual(
            written,
            expected,
            "contracts/app-rules.json → milestones does not name every list in "
            + "TaskMilestones.allLists. A task missing here is a task whose markers "
            + "nothing classifies, and a progress bar that stops moving is the only "
            + "symptom.\n\nRegenerate it:\n    Plantoir --write-contracts contracts"
        )
    }

    /// **The one worth having.** Every marker is classified by where its text
    /// comes from, and the classification is checked against the actual files
    /// — because it decides whether Windows must match the string exactly.
    ///
    /// A marker printed by `scripts/*.py` is identical on both platforms and
    /// must match to the character. A marker printed by a launcher has a
    /// separately written `.ps1` counterpart and deliberately differs: the
    /// mac's "Setting up this Mac" is Windows' "Setting up this PC". Telling
    /// the two apart by eye is how a progress bar quietly stops moving.
    func testEveryMarkerIsClassifiedAndTheClassificationIsTrue() throws {
        let rules: [String: Any] = try AppRulesContractTests.readRules()
        let milestones: [String: Any] = try XCTUnwrap(rules["milestones"] as? [String: Any])
        let origins: [String: String] = try XCTUnwrap(
            (rules["markerOrigins"] as? [String: Any])?["origins"] as? [String: String]
        )
        let repository: URL = AppRulesContractTests.repositoryRoot()

        var seen: Set<String> = []
        for (key, value) in milestones where key != "note" {
            for step in try XCTUnwrap(value as? [[String: String]]) {
                seen.insert(try XCTUnwrap(step["marker"]))
            }
        }

        // What a deploy to GitHub Pages prints is in the contract, and
        // `deploy.py` reads it there (#669).
        let gitHubPages: [String: Any] = try SharedRulesContractTests.section("githubPages")
        let progress: [String: String] = try XCTUnwrap(gitHubPages["progress"] as? [String: String])
        func isInADeployToGitHub(_ marker: String) -> Bool {
            for (key, line) in progress where key != "note" && line.contains(marker) {
                return true
            }
            return false
        }

        for marker in seen.sorted() {
            let origin: String = try XCTUnwrap(
                origins[marker],
                "The marker \"\(marker)\" is not classified in markerOrigins. Windows cannot tell "
                + "whether to match it exactly or write their own — say which."
            )
            switch origin {
            case "shared-python":
                XCTAssertTrue(
                    AppRulesContractTests.text(marker, appearsUnder: repository.appendingPathComponent("scripts"))
                        || isInADeployToGitHub(marker),
                    "\"\(marker)\" is classified as shared Python and is not printed by anything in "
                    + "scripts/ — so Windows would be told to match a string that no longer exists."
                )
            case "launcher":
                var found: Bool = false
                for launcher in ["setup.sh", "preview.sh", "deploy.sh"] {
                    let url: URL = repository.appendingPathComponent(launcher)
                    if let text = try? String(contentsOf: url, encoding: .utf8), text.contains(marker) {
                        found = true
                    }
                }
                XCTAssertTrue(found, "\"\(marker)\" is classified as a launcher marker and no launcher prints it.")
            default:
                // "elsewhere" is an honest answer — the Docker build and the
                // tools print things too — but it means somebody has to look.
                XCTAssertEqual(origin, "elsewhere", "Unknown origin \"\(origin)\" for \"\(marker)\"")
            }
        }
    }

    /// The test above passes if ANY ONE launcher prints a marker — so a
    /// rewrite of the first-start line that kept "Setting up this Mac" in
    /// setup.sh and dropped it from preview.sh would stay green while the
    /// preview's progress bar sat still. This asks EACH launcher that starts
    /// the website builder whether an `echo` line — what a teacher reads, not
    /// a comment — still prints the marker. On those same lines it pins the
    /// two claims #228 removed: "a one-time step" (untrue since quitting
    /// stops the builder) and "Starting Colima" (names the machinery, rule 1).
    func testEveryLauncherKeepsTheSetUpMarkerAndNamesNoMachinery() throws {
        let repository: URL = AppRulesContractTests.repositoryRoot()
        for launcher in ["setup.sh", "preview.sh", "deploy.sh"] {
            let url: URL = repository.appendingPathComponent(launcher)
            let text: String = try String(contentsOf: url, encoding: .utf8)
            // Only what is PRINTED counts. The file also carries a comment
            // naming the marker, and a check over the whole file was
            // satisfied by that comment with the echo itself reworded.
            var echoLines: [String] = []
            for line in text.components(separatedBy: "\n") {
                if line.trimmingCharacters(in: .whitespaces).hasPrefix("echo ") {
                    echoLines.append(line)
                }
            }
            var printsTheMarker: Bool = false
            for line in echoLines {
                if line.contains("Setting up this Mac") {
                    printsTheMarker = true
                }
            }
            XCTAssertTrue(
                printsTheMarker,
                "\(launcher) no longer prints \"Setting up this Mac\", so the progress bar stops moving there."
            )
            for line in echoLines {
                XCTAssertFalse(
                    line.contains("one-time step"),
                    "\(launcher) still tells a teacher this is a one-time step: \(line)"
                )
                XCTAssertFalse(
                    line.contains("Starting Colima"),
                    "\(launcher) still names the machinery to a teacher: \(line)"
                )
            }
        }
    }

    /// The test above pins two phrases; this one pins the whole first-run
    /// block. Everything from the `# >>> FIRST-RUN BLOCK >>>` line to the bare
    /// `ensure_container_runtime` call is what a teacher on a new Mac (or with
    /// a wedged builder) reads in the details: downloading, first start,
    /// waiting, restarting, failing. Until GitHub #263 it named Colima,
    /// Docker, the container runtime and the image builder. The block is
    /// written once and copied into all three launchers, so it also asks that
    /// the three copies are still the SAME text — a fix made in one copy only
    /// is how the first-run lines drift apart.
    ///
    /// The rest of each launcher is scanned by `scripts/test_launcher_words.py`
    /// (#382), which both platforms' suites run; this test stays for the
    /// block's three copies being the same text, which that one does not ask.
    func testTheFirstRunLinesNameNoMachinery() throws {
        let repository: URL = AppRulesContractTests.repositoryRoot()
        let forbiddenWords: [String] = [
            "toolchain", "toolchains", "script", "scripts",
            "docker", "container", "containers",
            "colima", "lima", "buildx", "buildkit",
            "virtual machine", "disk image", "image",
        ]
        var firstBlock: String? = nil
        for launcher in ["setup.sh", "preview.sh", "deploy.sh"] {
            let url: URL = repository.appendingPathComponent(launcher)
            let text: String = try String(contentsOf: url, encoding: .utf8)
            let block: [String] = AppRulesContractTests.firstRunBlock(in: text)
            let blockText: String = block.joined(separator: "\n")
            if let firstBlock {
                XCTAssertEqual(
                    blockText, firstBlock,
                    "\(launcher)'s first-run block differs from setup.sh's; the three copies must stay identical."
                )
            } else {
                firstBlock = blockText
            }

            let printed: [String] = AppRulesContractTests.printedText(of: block)
            XCTAssertGreaterThanOrEqual(
                printed.count, 10,
                "Found only \(printed.count) printed lines in \(launcher)'s first-run block; the extraction has lost its way."
            )
            for line in printed {
                for word in forbiddenWords {
                    XCTAssertFalse(
                        AppRulesContractTests.containsWholeWord(word, in: line),
                        "\(launcher) names the machinery (\"\(word)\") to a teacher: \(line)"
                    )
                }
            }
        }
    }

    /// The lines from `# >>> FIRST-RUN BLOCK >>>` up to and including the line
    /// that is exactly `ensure_container_runtime`. Empty when either end is
    /// missing.
    ///
    /// It started at `_download() {` until GitHub #312, which left the pinned
    /// versions — and, since #312, the SHA-256 each download must match —
    /// above it, where a pin changed in one launcher and not the others was
    /// caught by nothing. `scripts/test_helper_bootstrap.py` cuts the block
    /// out from the same line, so there is one extraction, not two.
    static let firstRunBlockStart: String = "# >>> FIRST-RUN BLOCK >>>"

    static func firstRunBlock(in text: String) -> [String] {
        var block: [String] = []
        var inside: Bool = false
        for line in text.components(separatedBy: "\n") {
            if line.hasPrefix(firstRunBlockStart) {
                inside = true
            }
            if inside {
                block.append(line)
                if line == "ensure_container_runtime" {
                    return block
                }
            }
        }
        return []
    }

    /// What a teacher can read from these lines: every `echo`, and the label
    /// each `_download` call passes (its last quoted argument), which
    /// `_download` prints. `$( … )` substitutions are removed first, because
    /// `$(_colima_cpus)` prints a number, not the word Colima.
    ///
    /// One exemption, by name: an `echo` of a `PLANTOIR_` line. Those are the
    /// machine-readable lines the app reads and keeps out of the console
    /// (`HelperBootstrapReport.isMarkerLine`, and its siblings for the other
    /// markers), so a teacher never reads them — and their fields name the
    /// programs, on purpose, because the trail is support's record (#312).
    static func printedText(of block: [String]) -> [String] {
        var printed: [String] = []
        for line in block {
            let trimmed: String = line.trimmingCharacters(in: .whitespaces)
            var shown: String? = nil
            if trimmed.hasPrefix("echo \"PLANTOIR_") {
                continue
            }
            if trimmed.hasPrefix("echo ") {
                shown = trimmed
            } else if trimmed.hasPrefix("_download ") {
                let pieces: [String] = trimmed.components(separatedBy: "\"")
                // `_download "url" "path" "label"` splits into
                // ["_download ", url, " ", path, " ", label, ""].
                if pieces.count >= 3 {
                    shown = pieces[pieces.count - 2]
                }
            }
            if let shown {
                printed.append(shown.replacingOccurrences(
                    of: #"\$\([^)]*\)"#, with: "", options: .regularExpression
                ))
            }
        }
        return printed
    }

    static func containsWholeWord(_ word: String, in line: String) -> Bool {
        let pattern: String = "\\b" + NSRegularExpression.escapedPattern(for: word) + "\\b"
        return line.range(of: pattern, options: [.regularExpression, .caseInsensitive]) != nil
    }

    // MARK: - What a teacher is told when something fails

    /// Both apps read the SAME output from the same shared scripts, so both
    /// must recognise the same troubles and say the same words — and both must
    /// say NOTHING about output they do not recognise, because a confident
    /// wrong guess about a failure is worse than the raw text.
    func testFailuresAreExplainedAsTheContractSays() throws {
        let section: [String: Any] = try XCTUnwrap(
            (try AppRulesContractTests.readRules())["failureExplanations"] as? [String: Any]
        )
        for testCase in try XCTUnwrap(section["cases"] as? [[String: Any]]) {
            let output: String = try XCTUnwrap(testCase["output"] as? String)
            XCTAssertEqual(
                FailureExplainer.explanation(in: output),
                testCase["expect"] as? String,
                "Output beginning \"\(output.prefix(40))…\""
            )
        }
    }

    // MARK: - The browser-safe address

    func testTheBrowserSafeAddressIsWhatTheContractSays() throws {
        let rules: [String: Any] = try XCTUnwrap(
            (try AppRulesContractTests.readRules())["linkRules"] as? [String: Any]
        )
        let section: [String: Any] = try XCTUnwrap(rules["browserSafe"] as? [String: Any])
        for testCase in try XCTUnwrap(section["cases"] as? [[String: Any]]) {
            let input: String = try XCTUnwrap(testCase["input"] as? String)
            let url: URL = try XCTUnwrap(URL(string: input))
            XCTAssertEqual(
                SectionDetailView.browserSafeURL(for: url).absoluteString,
                try XCTUnwrap(testCase["expect"] as? String), input
            )
        }
    }

    // MARK: - Whether a deploy has to build first

    /// The contract's freshness rules, driven against real files.
    ///
    /// The one worth having is the third: a site built by a PREVIEW is never
    /// deploy-fresh, however recent it is, because serve mode bakes a
    /// live-reload client into every page.
    func testBuildFreshnessFollowsTheContract() throws {
        let rules: [String: Any] = try XCTUnwrap(
            (try AppRulesContractTests.readRules())["buildFreshness"] as? [String: Any]
        )
        var expectations: [String: Bool] = [:]
        for rule in try XCTUnwrap(rules["rules"] as? [[String: Any]]) {
            expectations[try XCTUnwrap(rule["when"] as? String)] = rule["expectRebuild"] as? Bool
        }

        // A preview-built page carries the live-reload client; a deploy-built
        // one does not. That is the whole of the distinction, and it is the
        // rule the contract names (the client as Quartz writes it, #291).
        let root: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("freshness-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: root) }

        // Each built site is a `public/` folder: the check reads every page
        // in it (issue #136, `buildFreshness.previewBuild`), the front page
        // first.
        let previewBuilt: URL = root.appendingPathComponent("preview/public")
        try FileManager.default.createDirectory(at: previewBuilt, withIntermediateDirectories: true)
        try BuildFreshnessTests.clientAsQuartzWritesIt().write(
            to: previewBuilt.appendingPathComponent("index.html"), atomically: true, encoding: .utf8
        )
        let deployBuilt: URL = root.appendingPathComponent("deploy/public")
        try FileManager.default.createDirectory(at: deployBuilt, withIntermediateDirectories: true)
        try "<html>no live reload here</html>".write(
            to: deployBuilt.appendingPathComponent("index.html"), atomically: true, encoding: .utf8
        )

        XCTAssertEqual(
            BuildFreshness.builtForPreview(publicDirectory: previewBuilt), true,
            expectations["the built site was made by a PREVIEW"] == true
                ? "A preview build must be rebuilt before deploying"
                : "The contract and the app disagree about preview builds"
        )
        XCTAssertFalse(BuildFreshness.builtForPreview(publicDirectory: deployBuilt))
        // No front page at all — and no public/ folder either.
        XCTAssertEqual(
            BuildFreshness.builtForPreview(publicDirectory: root.appendingPathComponent("nothing-here/public")),
            expectations["the built index cannot be read"],
            "An unreadable built index is rebuilt rather than trusted"
        )
    }

    // MARK: - What the teacher is told about the model

    /// The contract says the interface names exactly two things and never a
    /// model. This checks the app agrees — the rest of that section is a
    /// requirement for the other platform, which no test here can reach.
    func testTheTierNamesAreTheOnesTheContractAllows() throws {
        let section: [String: Any] = try XCTUnwrap(
            (try AppRulesContractTests.readRules())["modelTiers"] as? [String: Any]
        )
        var names: [String: String] = [:]
        for requirement in try XCTUnwrap(section["requirements"] as? [[String: Any]]) {
            if let given = requirement["names"] as? [String: String] {
                names = given
            }
        }
        XCTAssertEqual(AssistModelTier.small.displayName, names["small"])
        XCTAssertEqual(AssistModelTier.large.displayName, names["large"])

        // And nothing about the machinery leaks through them.
        for shown in [AssistModelTier.small.displayName, AssistModelTier.large.displayName] {
            for machinery in ["Qwen", "Llama", "GGUF", "B ", "quant", "token"] {
                XCTAssertFalse(
                    shown.contains(machinery),
                    "\"\(shown)\" names machinery a teacher never asked about"
                )
            }
        }
    }

    /// Asks the same list the other way round: **every** requirement in
    /// `modelTiers.requirements` is either answered here or named as one no
    /// test can execute.
    ///
    /// The mirror of Windows'
    /// `EveryRequirementOfTheLocalAssistantIsAnsweredOrSaidToBeUnexecutable`,
    /// and added when this section gained rules the mac must keep rather than
    /// merely describe. The value is the FAILURE: a requirement added on
    /// either side now fails this test by name on the other, instead of
    /// sitting in the contract with nothing checking it. The test above
    /// checks one requirement; this one checks that nothing was skipped.
    func testEveryRequirementOfTheLocalAssistantIsAnsweredOrSaidToBeUnexecutable() throws {
        let section: [String: Any] = try XCTUnwrap(
            (try AppRulesContractTests.readRules())["modelTiers"] as? [String: Any]
        )
        let requirements: [[String: Any]] = try XCTUnwrap(section["requirements"] as? [[String: Any]])
        var unanswered: Set<String> = []
        for requirement in requirements {
            unanswered.insert(try XCTUnwrap(requirement["rule"] as? String))
        }
        XCTAssertFalse(unanswered.isEmpty)

        func answer(_ rule: String) {
            XCTAssertTrue(
                unanswered.remove(rule) != nil,
                "No requirement in the contract reads “\(rule)” any more."
            )
        }

        // Two rungs, no more.
        XCTAssertEqual(AssistModelTier.allCases.count, 2)
        answer("Two rungs, no more")

        // Chosen from the hardware: a small Mac and a large one reach
        // different answers with nothing asked of the teacher in between.
        XCTAssertEqual(AssistModelTier.forPhysicalMemory(bytes: 8 * 1_073_741_824), .small)
        XCTAssertEqual(AssistModelTier.forPhysicalMemory(bytes: 64 * 1_073_741_824), .large)
        answer("The rung is CHOSEN from the hardware, never asked")

        // The names, which the test above checks in full.
        var names: [String: String] = [:]
        for requirement in requirements {
            if let given = requirement["names"] as? [String: String] {
                names = given
            }
        }
        XCTAssertEqual(AssistModelTier.small.displayName, names["small"])
        XCTAssertEqual(AssistModelTier.large.displayName, names["large"])
        answer("The teacher never learns the model's name")

        // On the HOST, with hardware acceleration — the GPU offload flag is
        // the executable half, and `AssistModelTierTests` pins the rest of
        // the line.
        let arguments: [String] = AssistServerHost.serverArguments(
            modelPath: "/tmp/model.gguf", port: 8080, tier: .small, threadCount: 4
        )
        XCTAssertTrue(arguments.contains("--n-gpu-layers"))
        answer("The model runs on the HOST, with hardware acceleration")

        // The cap, with the contract's own number rather than a copy of it:
        // this is the assertion that stops the two apps drifting on a value
        // neither interface shows.
        //
        // Found by the rule it belongs to, not by "the last entry carrying a
        // cap": a second entry gaining one would otherwise win silently, and
        // the point of this test is that nothing here is decided by position.
        let capRule: String = "Every request caps how much the model may write"
        var entriesCarryingACap: Int = 0
        var capInTheContract: Int?
        for requirement in requirements {
            guard let cap = requirement["cap"] as? Int else {
                continue
            }
            entriesCarryingACap += 1
            if (requirement["rule"] as? String) == capRule {
                capInTheContract = cap
            }
        }
        XCTAssertEqual(entriesCarryingACap, 1, "More than one requirement carries a `cap`; which one is the wire value is now a guess.")
        XCTAssertEqual(capInTheContract, AssistModelClient.mostTokensPerReply)
        let body: [String: Any] = try AssistModelClient(
            baseURL: try XCTUnwrap(URL(string: "http://127.0.0.1:1"))
        ).requestBody(messages: [AssistMessage.user("Hello")], tools: [])
        XCTAssertEqual(body["max_tokens"] as? Int, capInTheContract)
        answer(capRule)

        // And what happens when a reply stops at that cap.
        //
        // The full behaviour is executed in `AssistCutOffAnswerTests`, where a
        // page on disk is the assertion. What is asserted HERE is the
        // mechanism the rule names, rather than the existence of a string: a
        // reply carrying `finish_reason: "length"` reads as cut off, and
        // arguments that stopped mid-JSON read as unreadable. Both are the
        // conditions `AssistAgent.think` gates on, so this fails if either
        // stops working — which "the sentence is not empty" would not.
        let stopped: AssistReply = AssistReply(
            message: AssistMessage(role: "assistant", content: "", toolCalls: nil),
            completionTokens: 512,
            wasCutOff: true
        )
        XCTAssertTrue(stopped.wasCutOff)
        let halfWritten: AssistToolCall = AssistToolCall(
            id: "1", type: "function",
            function: AssistToolCall.Function(
                name: "publish_pages", arguments: #"{"course": "ICS3U", "pages": "Unit 1, Day"#
            )
        )
        XCTAssertFalse(halfWritten.argumentsAreReadable, "A call that stopped mid-JSON reads as readable, so the gate would run it.")
        XCTAssertFalse(AssistWording.answerWasCutOff.isEmpty)
        answer("A reply the engine stopped part way runs no tool and says so")

        // A finished reply that wrote NOTHING (issue #198): it runs only when
        // the window supplies everything the tool needs. The contract's own
        // cases, run through the gate `AssistAgent.think` uses; the whole
        // behaviour — nothing changed, the teacher told
        // `answerLeftOutWhatItWasFor`, the trail saying "wrote nothing" — is
        // executed in `AssistCutOffAnswerTests`.
        let emptyRule: String = "A finished reply that wrote nothing runs a tool only when the window supplies everything that tool needs"
        var emptyCases: [[String: Any]] = []
        for requirement in requirements where (requirement["rule"] as? String) == emptyRule {
            emptyCases = try XCTUnwrap(requirement["cases"] as? [[String: Any]])
        }
        XCTAssertGreaterThan(emptyCases.count, 10, "The empty-arguments rule has lost its cases")
        for emptyCase in emptyCases {
            let name: String = try XCTUnwrap(emptyCase["name"] as? String)
            let tool: String = try XCTUnwrap(emptyCase["tool"] as? String)
            let written: String = try XCTUnwrap(emptyCase["arguments"] as? String)
            let required: [String] = try XCTUnwrap(emptyCase["required"] as? [String])
            let properties: [String] = try XCTUnwrap(emptyCase["properties"] as? [String])
            let readOnly: Bool = try XCTUnwrap(emptyCase["readOnly"] as? Bool)
            let readable: Bool = try XCTUnwrap(emptyCase["readable"] as? Bool)
            let call: AssistToolCall = AssistToolCall(
                id: "1", type: "function",
                function: AssistToolCall.Function(name: tool, arguments: written)
            )
            XCTAssertEqual(
                call.argumentsAreReadable(forToolRequiring: required, declaring: properties, readOnly: readOnly),
                readable, name
            )

            // And each case's schema facts are the tool's own, so the cases
            // cannot drift from the surface they model — and the agent's
            // gate, fed the real definition, agrees with the case.
            var definitionOnTheSurface: AssistToolDefinition?
            for definition in AssistToolRunner.mcpTools where definition.name == tool {
                definitionOnTheSurface = definition
            }
            let definition: AssistToolDefinition = try XCTUnwrap(definitionOnTheSurface, "\(name): no tool \(tool)")
            XCTAssertEqual(definition.required, required, "\(name): the case's required list is not the schema's")
            var declared: [String] = []
            for key in definition.parameters.keys {
                declared.append(key)
            }
            XCTAssertEqual(declared.sorted(), properties.sorted(), "\(name): the case's properties are not the schema's")
            XCTAssertEqual(definition.readOnly, readOnly, "\(name): the case's readOnly is not the tool's")
            XCTAssertEqual(AssistAgent.argumentsAreReadable(of: call, for: definition), readable, name)
        }
        answer(emptyRule)

        // The one that genuinely cannot be executed, named rather than
        // dropped. A polarity veto is a rule about how a MODEL is chosen: it
        // governs the routing suite in research/ai-assist/, measured by hand,
        // and a test pretending otherwise would be green for the wrong reason.
        XCTAssertTrue(
            unanswered.remove("A model that inverts polarity is VETOED, whatever it scores") != nil,
            "The polarity veto is recorded here as the one requirement no test can execute, and the contract no longer states it in those words."
        )

        XCTAssertEqual(
            unanswered, [],
            "contracts/app-rules.json requires things of the local assistant that no test here answers: \(unanswered.sorted()). The numbers in that section are not shared; the shape is."
        )
    }

    // MARK: - The flags the app passes the launcher

    /// Checks the LAUNCHER, not the app.
    ///
    /// The app passing `--build-only` is easy to see in Swift; what nobody
    /// sees is `preview.sh` quietly losing the flag in a refactor. The
    /// launcher then prints "Unknown option" and exits, and to a teacher that
    /// is a preview which simply did not start. Windows runs the same check
    /// against `preview.ps1`.
    func testTheLauncherStillAcceptsEveryFlagTheAppPasses() throws {
        let section: [String: Any] = try XCTUnwrap(
            (try AppRulesContractTests.readRules())["launcherFlags"] as? [String: Any]
        )
        let script: String = try String(
            contentsOf: AppRulesContractTests.repositoryRoot().appendingPathComponent("preview.sh"),
            encoding: .utf8
        )

        var documented: [String] = []
        for entry in try XCTUnwrap(section["preview"] as? [[String: Any]]) {
            documented.append(try XCTUnwrap(entry["flag"] as? String))
        }
        for entry in (section["alsoAccepted"] as? [String: Any])?["flags"] as? [String] ?? [] {
            documented.append(entry)
        }

        try assertAccepts(documented, script: script, named: "preview.sh")

        // The same for the other two launchers, because a flag is only ever
        // missed in the script nobody thought to check.
        var setupFlags: [String] = []
        for entry in try XCTUnwrap(section["setup"] as? [[String: Any]]) {
            setupFlags.append(try XCTUnwrap(entry["flag"] as? String))
        }
        try assertAccepts(
            setupFlags,
            script: try String(
                contentsOf: AppRulesContractTests.repositoryRoot().appendingPathComponent("setup.sh"),
                encoding: .utf8
            ),
            named: "setup.sh"
        )

        var deployFlags: [String] = ["--target", "--account", "--to-folder"]
        for entry in (section["deployExtras"] as? [[String: Any]]) ?? [] {
            deployFlags.append(try XCTUnwrap(entry["flag"] as? String))
        }
        try assertAccepts(
            deployFlags,
            script: try String(
                contentsOf: AppRulesContractTests.repositoryRoot().appendingPathComponent("deploy.sh"),
                encoding: .utf8
            ),
            named: "deploy.sh"
        )
    }

    /// A flag in the contract must still be a case the script answers to.
    private func assertAccepts(_ flags: [String], script: String, named name: String) throws {
        for flag in flags {
            // "--port <n>" in the contract is "--port)" in the script, and
            // "-- <args>" is the bare separator.
            let word: String = String(flag.split(separator: " ").first ?? "")
            XCTAssertTrue(
                script.contains("\(word))"),
                "\(name) no longer accepts \(word), which contracts/app-rules.json says the app passes. "
                + "A launcher that meets a flag it does not know exits, and to a teacher that is a step "
                + "which simply did not happen."
            )
        }
    }

    /// And the app really does pass the stop flag — the one whose absence is
    /// silent, because the host-side script ends either way and only the
    /// container-side processes are left behind.
    func testTheStopPathPassesTheStopFlag() throws {
        let source: String = try String(
            contentsOf: AppRulesContractTests.repositoryRoot()
                .appendingPathComponent("mac-app/QuartzTeachers/Scripting/PreviewStopper.swift"),
            encoding: .utf8
        )
        XCTAssertTrue(source.contains("\"--stop\""), "PreviewStopper must ask the launcher to stop")
    }

    // MARK: - The preview's ports

    func testThePortsAreWhatTheContractSays() throws {
        let ports: [String: Any] = try XCTUnwrap(
            (try AppRulesContractTests.readRules())["previewPorts"] as? [String: Any]
        )
        XCTAssertEqual(
            PreviewLeases.availablePorts, try XCTUnwrap(ports["containerPorts"] as? [Int]),
            "The container publishes these; both apps map onto them."
        )

        // The host-side block: 8081, 8091, 8101 — one block per working
        // folder, so two folders previewing at once cannot collide.
        let step: Int = try XCTUnwrap(ports["hostBlockStep"] as? Int)
        let blocks: [Int] = try XCTUnwrap(ports["firstHostBlock"] as? [Int])
        for index in 1..<blocks.count {
            XCTAssertEqual(blocks[index] - blocks[index - 1], step, "The blocks step by \(step)")
        }
        XCTAssertEqual(blocks.first, PreviewLeases.availablePorts.first)
    }

    // MARK: - Asking for a publishing credential

    /// A prompt that stops being recognised does not crash anything: the
    /// teacher just gets "Paste Netlify token:" back, with no idea what one
    /// is or where it comes from. So the recognition is authored, and this
    /// is what fails when it drifts.
    func testTheCredentialPromptsAreRecognisedAsTheContractSays() throws {
        let rules: [String: Any] = try AppRulesContractTests.readRules()
        let section: [String: Any] = try XCTUnwrap(rules["credentialPrompts"] as? [String: Any])

        for testCase in try XCTUnwrap(section["cases"] as? [[String: Any]]) {
            let prompt: String = try XCTUnwrap(testCase["prompt"] as? String)
            let expected: String = try XCTUnwrap(testCase["expectRequest"] as? String)
            let matched: String = CredentialRequest.matching(prompt)?.name ?? ""
            XCTAssertEqual(matched, expected, "Prompt \"\(prompt)\"")
        }
    }

    /// Minor wording differences in prompts (e.g. personal access token, API token)
    /// should still route to the correct credential sheet rather than falling back to
    /// the plain alert.
    func testPromptVariationsMatchAppropriateCredentialRequest() {
        XCTAssertEqual(CredentialRequest.matching("Paste Netlify personal access token:")?.name, "netlifyToken")
        XCTAssertEqual(CredentialRequest.matching("Paste Netlify access token:")?.name, "netlifyToken")
        XCTAssertEqual(CredentialRequest.matching("Paste your Netlify token:")?.name, "netlifyToken")
        XCTAssertEqual(CredentialRequest.matching("Paste Cloudflare API token:")?.name, "cloudflareToken")
        XCTAssertEqual(CredentialRequest.matching("Paste your GitHub token:")?.name, "githubToken")
        XCTAssertEqual(CredentialRequest.matching("Paste your Cloudflare token:")?.name, "cloudflareToken")
        XCTAssertEqual(CredentialRequest.matching("Paste your Cloudflare Account ID:")?.name, "cloudflareAccountID")
        XCTAssertEqual(CredentialRequest.matching("First time setup... what is your last name? (letters only):")?.name, "teacherSurname")
        XCTAssertEqual(CredentialRequest.matching("Please enter letters only for your last name (e.g., 'Quillfeather'):")?.name, "teacherSurname")
        XCTAssertEqual(CredentialRequest.matching("Enter Netlify site name:")?.name, "siteName")
        XCTAssertEqual(CredentialRequest.matching("Choose a different Netlify site name (or 'q' to cancel):")?.name, "siteNameConflict")
    }

    /// A token shown as it is typed is a live credential on a screen a
    /// class can see; an account ID hidden is a code the teacher cannot
    /// check they pasted right. Both directions are wrong, so both are
    /// pinned — along with the page each request links to.
    func testEveryCredentialRequestIsTheOneTheContractDescribes() throws {
        let rules: [String: Any] = try AppRulesContractTests.readRules()
        let section: [String: Any] = try XCTUnwrap(rules["credentialPrompts"] as? [String: Any])

        for testCase in try XCTUnwrap(section["everyRequest"] as? [[String: Any]]) {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            var found: CredentialRequest?
            for request in CredentialRequest.all where request.name == name {
                found = request
            }
            let request: CredentialRequest = try XCTUnwrap(found, "No credential request named \(name)")
            XCTAssertEqual(request.isSecret, try XCTUnwrap(testCase["expectSecret"] as? Bool), name)
            let expectLink: String = try XCTUnwrap(testCase["expectLink"] as? String)
            let address: String = request.linkAddress?.absoluteString ?? ""
            if testCase["linkIsTheStartOf"] == nil {
                XCTAssertEqual(address, expectLink, name)
            } else {
                XCTAssertTrue(address.hasPrefix(expectLink + "?"), name)
            }
            XCTAssertFalse(request.title.isEmpty, name)
            XCTAssertFalse(request.explanation.isEmpty, name)
            XCTAssertFalse(request.fieldLabel.isEmpty, name)
            XCTAssertGreaterThanOrEqual(request.steps.count, 2, "\(name) has to say how to get one")
        }

        // The generated readout is what the OTHER app reads these sentences
        // out of, so an empty or missing one is a silent divergence.
        let readout: [String: Any] = try XCTUnwrap(rules["credentialRequests"] as? [String: Any])
        let written: [[String: Any]] = try XCTUnwrap(readout["requests"] as? [[String: Any]])
        XCTAssertEqual(written.count, CredentialRequest.all.count)
    }

    /// The rest of GitHub's address is worked out from the day's date (#669),
    /// so the readout gives only its start and is the same on every day.
    func testTheReadoutGivesOnlyTheStartOfGitHubsAddress() throws {
        let readout: [String: Any] = try XCTUnwrap(
            AppRulesContract.generated()["credentialRequests"] as? [String: Any]
        )
        for request in try XCTUnwrap(readout["requests"] as? [[String: Any]]) where request["name"] as? String == "githubToken" {
            XCTAssertEqual(request["linkAddress"] as? String, GitHubTokenLink.base)
            XCTAssertEqual(request["steps"] as? [String], CredentialRequest.githubTokenSteps(endsInJune: false))
            return
        }
        XCTFail("the readout has no GitHub token")
    }

    /// The help variant exists to be opened from a FORM, possibly before any
    /// token has been made, so it must never be what a launcher's prompt
    /// resolves to — its twin's "the token you just made" would be a lie
    /// there, and this one's calm explanation would be wrong mid-publish.
    func testTheHelpVariantIsNeverWhatAPromptMatches() {
        XCTAssertNotEqual(CredentialRequest.matching("Paste Cloudflare Account ID: ")?.name, "cloudflareAccountIDHelp")
        XCTAssertEqual(CredentialRequest.matching("Paste Cloudflare Account ID: ")?.name, "cloudflareAccountID")

        // One list of steps between the two: the wording of where an
        // Account ID lives is the half that must not drift.
        XCTAssertEqual(
            CredentialRequest.cloudflareAccountIDHelp.steps,
            CredentialRequest.cloudflareAccountID.steps
        )
        XCTAssertNotEqual(
            CredentialRequest.cloudflareAccountIDHelp.explanation,
            CredentialRequest.cloudflareAccountID.explanation,
            "They differ in WHY they are asking, which is the whole reason there are two"
        )
    }

    /// Netlify's expiry box starts at 7 days, and a token left at that stops
    /// every deploy a week later. Before #696 an expired token announced
    /// nothing and was reported as the app breaking; Settings now says
    /// whether the saved token still works, but the advice that prevents the
    /// failure stays. Both token requests must give it, and Cloudflare's must
    /// also name the account-resources step a token cannot publish without.
    func testTheTokenStepsCarryTheAdviceThatPreventsASilentFailure() {
        var netlifySteps: String = ""
        for step in CredentialRequest.netlifyToken.steps {
            netlifySteps += step + " "
        }
        XCTAssertTrue(netlifySteps.contains("7 days"), netlifySteps)
        XCTAssertTrue(netlifySteps.contains("school year"), netlifySteps)

        var cloudflareSteps: String = ""
        for step in CredentialRequest.cloudflareToken.steps {
            cloudflareSteps += step + " "
        }
        XCTAssertTrue(cloudflareSteps.contains("TTL"), cloudflareSteps)
        XCTAssertTrue(cloudflareSteps.contains("school year"), cloudflareSteps)
        XCTAssertTrue(cloudflareSteps.contains("Account Resources"), cloudflareSteps)
    }

    /// The launchers used to open the token page themselves, and a browser
    /// tab arriving unasked reads as a fault rather than as help. Nothing
    /// in the toolchain may do that any more.
    func testNoLauncherOpensTheTokenPageByItself() throws {
        let root: URL = AppRulesContractTests.repositoryRoot()
        for name in ["deploy.sh", "deploy.ps1"] {
            let text: String = try String(contentsOf: root.appendingPathComponent(name), encoding: .utf8)
            XCTAssertFalse(text.contains("open \"https://"), "\(name) opens a page for the teacher")
            XCTAssertFalse(text.contains("Start-Process \"https://"), "\(name) opens a page for the teacher")
        }
    }

    // MARK: - The outside doors

    /// `outsideAgents.greetingHandoutsSentence` (#859): the sentence telling
    /// the teacher the session can make printed handouts is the contract's,
    /// in its place on every door. The Revise greeting is run through every
    /// `greetingHandoutsCases` case; the other two doors' cases are checked
    /// to carry it straight after their hold-until-agreed sentence (their own
    /// tests compare the code's message with each case's whole text).
    func testTheHandoutsSentenceIsTheContractsOnEveryDoor() throws {
        let rules: [String: Any] = try AppRulesContractTests.readRules()
        let section: [String: Any] = try XCTUnwrap(rules["outsideAgents"] as? [String: Any])
        let sentence: String = try XCTUnwrap(section["greetingHandoutsSentence"] as? String)
        XCTAssertEqual(sentence, ClaudeCodeLauncher.handoutsGreetingSentence)
        XCTAssertFalse(sentence.contains("\""), "greetingCarriesNoDoubleQuotes")
        XCTAssertFalse(sentence.contains(";"), "fixWith.replaceInTheMessage: no semicolon")
        // The opposite of marking and report comments, which no greeting
        // advertises (Russell, 2026-11-13).
        let lowered: String = sentence.lowercased()
        XCTAssertFalse(lowered.contains("mark"), sentence)
        XCTAssertFalse(lowered.contains("report"), sentence)
        XCTAssertFalse(lowered.contains("comment"), sentence)

        // The Revise doors, whole greeting, for every case.
        let block: [String: Any] = try XCTUnwrap(section["greetingHandoutsCases"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(block["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 3)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let course: String = try XCTUnwrap(testCase["course"] as? String, name)
            let courseName: String = try XCTUnwrap(testCase["courseName"] as? String, name)
            let referenceCourses: [String] = try XCTUnwrap(testCase["referenceCourses"] as? [String], name)
            let text: String = try XCTUnwrap(testCase["text"] as? String, name)
            var unitPlans: [UnitPlans.Plan]? = nil
            if testCase["unitPlans"] is [Any] {
                unitPlans = []
            }
            let made: String = ClaudeCodeLauncher.greeting(
                courseCode: course, courseName: courseName,
                referenceCourses: referenceCourses, unitPlans: unitPlans
            )
            XCTAssertEqual(made, text, name)
            XCTAssertTrue(made.contains("wait for me to agree. " + sentence), name)
        }

        // Fix with: every whole-message case carries it after planFirst and
        // before the closing.
        let fixWith: [String: Any] = try XCTUnwrap(section["fixWith"] as? [String: Any])
        let fixGreeting: [String: Any] = try XCTUnwrap(fixWith["fixGreeting"] as? [String: Any])
        let planFirst: String = try XCTUnwrap(fixGreeting["planFirst"] as? String)
        let fixCases: [[String: Any]] = try XCTUnwrap(fixWith["greetingCases"] as? [[String: Any]])
        var fixTextsSeen: Int = 0
        for testCase in fixCases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            guard let expect = testCase["expect"] as? [String: Any], let text = expect["text"] as? String else {
                continue
            }
            fixTextsSeen += 1
            XCTAssertTrue(text.contains(planFirst + sentence + " When you are done"), name)
        }
        XCTAssertGreaterThanOrEqual(fixTextsSeen, 6)

        // Plan a Unit: the message ends with it, and every case carries it.
        let planAUnit: [String: Any] = try XCTUnwrap(section["planAUnit"] as? [String: Any])
        let message: String = try XCTUnwrap(planAUnit["message"] as? String)
        XCTAssertTrue(message.hasSuffix("Do not build anything until I say go. {handouts}"), message)
        let messageCases: [[String: Any]] = try XCTUnwrap(planAUnit["messageCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(messageCases.count, 6)
        for testCase in messageCases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let text: String = try XCTUnwrap(testCase["text"] as? String, name)
            XCTAssertTrue(text.hasSuffix("Do not build anything until I say go. " + sentence), name)
            XCTAssertEqual(PlanAUnit.openingMessage(
                courseCode: try XCTUnwrap(testCase["course"] as? String, name),
                courseName: try XCTUnwrap(testCase["courseName"] as? String, name)
            ), text, name)
        }
    }

    /// `outsideAgents.greetingReferenceCourses` (#856): the sentence naming
    /// the same-code courses kept for reference is the contract's, placed
    /// where the contract says, and absent when there are none. The template
    /// and the separator are compared with the named constants, and every
    /// case runs through the greeting both doors send.
    func testTheReferenceCoursesSentenceIsTheContracts() throws {
        let rules: [String: Any] = try AppRulesContractTests.readRules()
        let section: [String: Any] = try XCTUnwrap(rules["outsideAgents"] as? [String: Any])
        let block: [String: Any] = try XCTUnwrap(section["greetingReferenceCourses"] as? [String: Any])
        XCTAssertEqual(block["sentence"] as? String, ClaudeCodeLauncher.referenceCoursesSentenceTemplate)
        XCTAssertEqual(block["separator"] as? String, ClaudeCodeLauncher.referenceCoursesSeparator)

        let cases: [[String: Any]] = try XCTUnwrap(block["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 4)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let course: String = try XCTUnwrap(testCase["course"] as? String, name)
            let courseName: String = try XCTUnwrap(testCase["courseName"] as? String, name)
            let referenceCourses: [String] = try XCTUnwrap(testCase["referenceCourses"] as? [String], name)
            let expectSentence: String? = testCase["expectSentence"] as? String

            let plain: String = ClaudeCodeLauncher.greeting(courseCode: course, courseName: courseName)
            let told: String = ClaudeCodeLauncher.greeting(
                courseCode: course, courseName: courseName, referenceCourses: referenceCourses
            )
            XCTAssertEqual(
                ClaudeCodeLauncher.referenceCoursesSentence(courseCode: course, referenceCourses: referenceCourses),
                expectSentence,
                name
            )
            if let expectSentence {
                XCTAssertEqual(told, plain + " " + expectSentence, name)
            } else {
                XCTAssertEqual(told, plain, name)
            }
        }
    }

    /// `outsideAgents.greetingMustSay` (#791): every entry is checked against
    /// the greeting each Revise door really sends, read off the command line
    /// its script starts the assistant with, in the variants
    /// `greetingMustSayHow` names. Each of `greetingMustNotSay`'s expressions
    /// (Russell's ruling on #750) is matched against the same greetings. The four sentences that
    /// gained a key are compared with their named constants as well.
    func testEveryDoorsGreetingSaysWhatTheContractSays() throws {
        let rules: [String: Any] = try AppRulesContractTests.readRules()
        let section: [String: Any] = try XCTUnwrap(rules["outsideAgents"] as? [String: Any])
        let entries: [[String: Any]] = try XCTUnwrap(section["greetingMustSay"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(entries.count, 8)
        let agents: [[String: Any]] = try XCTUnwrap(section["agents"] as? [[String: Any]])
        XCTAssertEqual(agents.count, 3)

        let opening: [String: Any] = try XCTUnwrap(section["greetingOpening"] as? [String: Any])
        let withName: String = try XCTUnwrap(opening["withName"] as? String)
        let withoutName: String = try XCTUnwrap(opening["withoutName"] as? String)
        let planFirst: String = try XCTUnwrap(section["greetingPlanFirstSentence"] as? String)
        let handouts: String = try XCTUnwrap(section["greetingHandoutsSentence"] as? String)
        let unitPlans: [String: Any] = try XCTUnwrap(section["greetingUnitPlans"] as? [String: Any])
        let noUnitPlanYet: String = try XCTUnwrap(unitPlans["none"] as? String)
        let references: [String: Any] = try XCTUnwrap(section["greetingReferenceCourses"] as? [String: Any])
        let referencesTemplate: String = try XCTUnwrap(references["sentence"] as? String)
        let referencesSeparator: String = try XCTUnwrap(references["separator"] as? String)
        let referencesFirstWords: String = referencesTemplate.components(separatedBy: "{course}")[0]
        XCTAssertFalse(referencesFirstWords.isEmpty)

        // The sentences that had no key until #791, each the named constant.
        XCTAssertEqual(ClaudeCodeLauncher.openingWithNameTemplate, withName)
        XCTAssertEqual(ClaudeCodeLauncher.openingWithoutNameTemplate, withoutName)
        XCTAssertEqual(ClaudeCodeLauncher.planFirstGreetingSentence, planFirst)
        XCTAssertEqual(ClaudeCodeLauncher.toolsGreetingSentence, section["greetingToolsSentence"] as? String)
        XCTAssertEqual(ClaudeCodeLauncher.sectionsGreetingSentence, section["greetingSectionsSentence"] as? String)

        let mustNotSay: [String: Any] = try XCTUnwrap(section["greetingMustNotSay"] as? [String: Any])
        let forbiddenPatterns: [String] = try XCTUnwrap(mustNotSay["expressions"] as? [String])
        XCTAssertFalse(forbiddenPatterns.isEmpty)
        var forbidden: [NSRegularExpression] = []
        for pattern in forbiddenPatterns {
            forbidden.append(try NSRegularExpression(pattern: pattern, options: [.caseInsensitive]))
        }

        // The variants greetingMustSayHow names.
        let variants: [GreetingVariant] = [
            GreetingVariant(
                name: "a name that differs from the code", courseCode: "MUSTSAY_A",
                courseName: "Grade 11 Computer Science", referenceCourses: [], unitPlans: nil
            ),
            GreetingVariant(
                name: "a reference course and no unit plan yet", courseCode: "MUSTSAY_B",
                courseName: "Grade 11 Computer Science", referenceCourses: ["MUSTSAY_B-2025 (2025–26)"],
                unitPlans: UnitPlans.Reading(plans: [], unreadable: 0)
            ),
            GreetingVariant(
                name: "a name that is the code", courseCode: "MUSTSAY_C",
                courseName: "MUSTSAY_C", referenceCourses: [], unitPlans: nil
            ),
        ]

        var greetingsChecked: Int = 0
        for agent in agents {
            let door: String = try XCTUnwrap(agent["key"] as? String)
            let arguments: [String] = try XCTUnwrap(agent["arguments"] as? [String])
            let greetingIndex: Int = try XCTUnwrap(arguments.firstIndex(of: "{greeting}"), door)
            for variant in variants {
                let label: String = door + ", " + variant.name
                let greeting: String = try AppRulesContractTests.greetingSent(
                    byDoor: door, variant: variant, atArgument: greetingIndex
                )
                greetingsChecked += 1

                for entry in entries {
                    let key: String = try XCTUnwrap(entry["key"] as? String, label)
                    let place: String = try XCTUnwrap(entry["where"] as? String, label + ": " + key)
                    XCTAssertNotNil(section[key], label + ": greetingMustSay names \(key), which the contract does not carry")
                    switch place {
                    case "first":
                        var expected: String = withoutName
                        if variant.courseName != variant.courseCode && !variant.courseName.isEmpty {
                            expected = withName.replacingOccurrences(of: "{courseName}", with: variant.courseName)
                        }
                        expected = expected.replacingOccurrences(of: "{course}", with: variant.courseCode)
                        XCTAssertTrue(greeting.hasPrefix(expected + " "), label + ": " + key + "\n" + greeting)
                    case "contains":
                        let sentence: String = try XCTUnwrap(section[key] as? String, label + ": " + key)
                        XCTAssertTrue(greeting.contains(sentence), label + ": " + key + "\n" + greeting)
                    case "afterPlanFirst":
                        let sentence: String = try XCTUnwrap(section[key] as? String, label + ": " + key)
                        XCTAssertTrue(greeting.contains(planFirst + " " + sentence), label + ": " + key + "\n" + greeting)
                    case "whenReferenceCourses":
                        if variant.referenceCourses.isEmpty {
                            XCTAssertFalse(greeting.contains(referencesFirstWords), label + ": " + key + "\n" + greeting)
                        } else {
                            let sentence: String = referencesTemplate
                                .replacingOccurrences(of: "{course}", with: variant.courseCode)
                                .replacingOccurrences(
                                    of: "{courses}",
                                    with: variant.referenceCourses.joined(separator: referencesSeparator)
                                )
                            XCTAssertTrue(greeting.contains(sentence), label + ": " + key + "\n" + greeting)
                        }
                    case "last":
                        if variant.unitPlans == nil {
                            XCTAssertFalse(greeting.contains(noUnitPlanYet), label + ": " + key + "\n" + greeting)
                            XCTAssertTrue(greeting.hasSuffix(handouts), label + ": " + key + "\n" + greeting)
                        } else {
                            XCTAssertTrue(greeting.hasSuffix(" " + noUnitPlanYet), label + ": " + key + "\n" + greeting)
                        }
                    default:
                        XCTFail(label + ": greetingMustSay has a 'where' this suite does not know: " + place)
                    }
                }

                let whole: NSRange = NSRange(greeting.startIndex..., in: greeting)
                for expression in forbidden {
                    XCTAssertNil(
                        expression.firstMatch(in: greeting, options: [], range: whole),
                        label + ": the greeting matches greetingMustNotSay's " + expression.pattern + "\n" + greeting
                    )
                }
            }
        }
        XCTAssertEqual(greetingsChecked, agents.count * variants.count)
    }

    /// `outsideAgents.greetingMustNotSay` (#791, the batch review): each
    /// `mustMatch` sentence is caught by at least one expression, and no
    /// `mustNotMatch` sentence by any. Matched without regard to case, as
    /// the greetings are.
    func testTheGreetingsForbiddenExpressionsCatchTheirCases() throws {
        let rules: [String: Any] = try AppRulesContractTests.readRules()
        let section: [String: Any] = try XCTUnwrap(rules["outsideAgents"] as? [String: Any])
        let mustNotSay: [String: Any] = try XCTUnwrap(section["greetingMustNotSay"] as? [String: Any])
        let patterns: [String] = try XCTUnwrap(mustNotSay["expressions"] as? [String])
        var forbidden: [NSRegularExpression] = []
        for pattern in patterns {
            forbidden.append(try NSRegularExpression(pattern: pattern, options: [.caseInsensitive]))
        }
        let mustMatch: [String] = try XCTUnwrap(mustNotSay["mustMatch"] as? [String])
        let mustNotMatch: [String] = try XCTUnwrap(mustNotSay["mustNotMatch"] as? [String])
        XCTAssertFalse(mustMatch.isEmpty)
        XCTAssertFalse(mustNotMatch.isEmpty)

        for sentence in mustMatch {
            let caughtBy: [String] = AppRulesContractTests.patternsMatching(sentence, among: forbidden)
            XCTAssertFalse(caughtBy.isEmpty, "greetingMustNotSay misses a mustMatch sentence: " + sentence)
        }
        for sentence in mustNotMatch {
            let caughtBy: [String] = AppRulesContractTests.patternsMatching(sentence, among: forbidden)
            XCTAssertTrue(
                caughtBy.isEmpty,
                "greetingMustNotSay catches a mustNotMatch sentence: " + sentence
                    + " (" + caughtBy.joined(separator: ", ") + ")"
            )
        }
    }

    /// `greetingReferenceCourses.listCases` (#856): which courses the
    /// sentence names, in what form and order, run through
    /// `referenceCoursesToMention` with each shelf built as `Course`s.
    func testTheReferenceCoursesListIsMadeAsTheContractSays() throws {
        let rules: [String: Any] = try AppRulesContractTests.readRules()
        let section: [String: Any] = try XCTUnwrap(rules["outsideAgents"] as? [String: Any])
        let block: [String: Any] = try XCTUnwrap(section["greetingReferenceCourses"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(block["listCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 11)
        let root: URL = URL(fileURLWithPath: "/pretend/courses", isDirectory: true)

        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let todayText: String = try XCTUnwrap(testCase["today"] as? String, name)
            let today: CalendarDay = try XCTUnwrap(CalendarDay(text: todayText), name)
            let given: [String: Any] = try XCTUnwrap(testCase["course"] as? [String: Any], name)
            let shelf: [[String: Any]] = try XCTUnwrap(testCase["shelf"] as? [[String: Any]], name)
            let expect: [String] = try XCTUnwrap(testCase["expect"] as? [String], name)

            let course: Course = try AppRulesContractTests.course(from: given, under: root)
            var courses: [Course] = [course]
            for entry in shelf {
                courses.append(try AppRulesContractTests.course(from: entry, under: root))
            }
            XCTAssertEqual(
                ClaudeCodeLauncher.referenceCoursesToMention(for: course, among: courses, today: today),
                expect,
                name
            )
        }
    }

    /// Runs `outsideAgents` — the two menu items that hand one course to a
    /// command-line assistant the teacher already has, "Revise with Claude…"
    /// and "Revise with Codex…".
    ///
    /// The block covers BOTH doors deliberately. The Claude door had shipped
    /// for a year with none of it written down anywhere two apps could
    /// compare, and adding the second door was the moment that stopped being
    /// harmless: the sentences, the arguments and what each one writes to disk
    /// are now data, so a drift on either side is a named failure rather than
    /// a teacher's report months later.
    ///
    /// Every sentence is read FROM the contract and compared with the named
    /// constant in the code. Nothing here retypes one.
    func testTheOutsideDoorsSayAndPassWhatTheContractSays() throws {
        let rules: [String: Any] = try AppRulesContractTests.readRules()
        let section: [String: Any] = try XCTUnwrap(rules["outsideAgents"] as? [String: Any])
        let agents: [[String: Any]] = try XCTUnwrap(section["agents"] as? [[String: Any]])
        XCTAssertEqual(agents.count, 3, "Every door is described here, not only the newest (GitHub Copilot, #783).")

        // Fixed, deliberately plain values: this test is about the SHAPE of
        // what each door passes, and CodexLauncherTests is where the awkward
        // paths live.
        let folder: String = "/Users/teacher/Teaching"
        let server: String = "/Applications/Plantoir.app/Contents/MacOS/Plantoir"
        let courseCode: String = "ICS3U_CONTRACT_TEST"
        let greeting: String = ClaudeCodeLauncher.greeting(courseCode: courseCode, courseName: "Grade 11 Computer Science")

        // #990 (D11): dimmed in the menu bar and on Fix with, hidden only in
        // a row's context menu.
        XCTAssertEqual(section["hiddenWhenNotInstalled"] as? Bool, false)
        XCTAssertEqual(section["hiddenInContextMenusWhenNotInstalled"] as? Bool, true)
        XCTAssertEqual(section["greetingIsTheSameForEveryAgent"] as? Bool, true)
        XCTAssertEqual(section["serverName"] as? String, "plantoir")
        XCTAssertEqual(section["doorCourseVariable"] as? String, AssistMCPServer.doorCourseVariable)
        XCTAssertEqual(section["doorAssistantVariable"] as? String, AssistMCPServer.doorAssistantVariable)
        XCTAssertFalse(greeting.contains("\""), "greetingCarriesNoDoubleQuotes")
        // The How I Teach sentence (#209), verbatim, in the one greeting both
        // doors send.
        let howITeach: String = try XCTUnwrap(section["greetingHowITeachSentence"] as? String)
        XCTAssertEqual(ClaudeCodeLauncher.howITeachGreetingSentence, howITeach)
        XCTAssertTrue(greeting.contains(howITeach), greeting)
        // The handouts sentence (#859), in the same one greeting every door
        // sends.
        let handouts: String = try XCTUnwrap(section["greetingHandoutsSentence"] as? String)
        XCTAssertTrue(greeting.contains(handouts), greeting)

        for agent in agents {
            let key: String = try XCTUnwrap(agent["key"] as? String)
            let menuItem: String = try XCTUnwrap(agent["menuItem"] as? String)
            let didNotOpenTitle: String = try XCTUnwrap(agent["didNotOpenTitle"] as? String)
            let couldNotStart: String = try XCTUnwrap(agent["couldNotStart"] as? String)
            let trailLine: String = try XCTUnwrap(agent["trailLine"] as? String)
            let expectedArguments: [String] = try XCTUnwrap(agent["arguments"] as? [String])
            let writesForTheConnection: [String] = try XCTUnwrap(agent["writesForTheConnection"] as? [String])
            let macHandsOverWith: String = try XCTUnwrap(agent["macHandsOverWith"] as? String)

            let scriptPath: String
            let toolPath: String
            let actualMenuItem: String
            let actualDidNotOpenTitle: String
            let actualCouldNotStart: String
            let actualTrailLine: String
            var tokens: [String: String] = [
                "{course}": courseCode,
                "{folder}": folder,
                "{server}": server,
                "{greeting}": greeting,
            ]

            switch key {
            case "claude":
                let configPath: String = try ClaudeCodeLauncher.writeConfig(
                    workspacePath: folder,
                    courseCode: courseCode,
                    serverPath: server
                )
                tokens["{config}"] = configPath
                toolPath = "/usr/local/bin/claude"
                scriptPath = try ClaudeCodeLauncher.writeLauncherScript(
                    workspacePath: folder,
                    courseCode: courseCode,
                    claudePath: toolPath,
                    configPath: configPath,
                    prompt: greeting
                )
                actualMenuItem = ClaudeCodeLauncher.menuItemTitle
                actualDidNotOpenTitle = ClaudeCodeLauncher.didNotOpenTitle
                actualCouldNotStart = ClaudeCodeLauncher.couldNotStartSentence(courseCode: courseCode)
                actualTrailLine = ClaudeCodeLauncher.trailSentence(courseCode: courseCode)
            case "codex":
                toolPath = "/opt/homebrew/bin/codex"
                scriptPath = try CodexLauncher.writeLauncherScript(
                    workspacePath: folder,
                    courseCode: courseCode,
                    codexPath: toolPath,
                    serverPath: server,
                    prompt: greeting
                )
                actualMenuItem = CodexLauncher.menuItemTitle
                actualDidNotOpenTitle = CodexLauncher.didNotOpenTitle
                actualCouldNotStart = CodexLauncher.couldNotStartSentence(courseCode: courseCode)
                actualTrailLine = CodexLauncher.trailSentence(courseCode: courseCode)
            case "copilot":
                let configPath: String = try CopilotLauncher.writeConfig(
                    workspacePath: folder,
                    courseCode: courseCode,
                    serverPath: server
                )
                tokens["{config}"] = configPath
                toolPath = "/opt/homebrew/bin/copilot"
                scriptPath = try CopilotLauncher.writeLauncherScript(
                    workspacePath: folder,
                    courseCode: courseCode,
                    copilotPath: toolPath,
                    configPath: configPath,
                    prompt: greeting
                )
                actualMenuItem = CopilotLauncher.menuItemTitle
                actualDidNotOpenTitle = CopilotLauncher.didNotOpenTitle
                actualCouldNotStart = CopilotLauncher.couldNotStartSentence(courseCode: courseCode)
                actualTrailLine = CopilotLauncher.trailSentence(courseCode: courseCode)
            default:
                XCTFail("The contract describes a door \"\(key)\" this app does not implement.")
                continue
            }
            defer {
                try? FileManager.default.removeItem(atPath: scriptPath)
                if let configPath = tokens["{config}"] {
                    try? FileManager.default.removeItem(atPath: configPath)
                }
            }

            XCTAssertEqual(actualMenuItem, menuItem, key)
            XCTAssertEqual(actualDidNotOpenTitle, didNotOpenTitle, key)
            XCTAssertEqual(actualCouldNotStart, AppRulesContractTests.filled(couldNotStart, with: tokens), key)
            XCTAssertEqual(actualTrailLine, AppRulesContractTests.filled(trailLine, with: tokens), key)

            // The arguments as the tool will RECEIVE them, not as the script
            // happens to spell them: the script leaves a bare flag unquoted
            // and single-quotes everything else, which is a fact about the
            // writer rather than about the contract.
            var expectedArgv: [String] = []
            for argument in expectedArguments {
                expectedArgv.append(AppRulesContractTests.filled(argument, with: tokens))
            }
            // The line that starts the tool: the last line for Claude and
            // Codex, and for GitHub Copilot the one before the check that
            // says it stopped at once (#783).
            let script: String = try String(contentsOfFile: scriptPath, encoding: .utf8)
            var commandLine: String = ""
            for line in script.components(separatedBy: "\n")
            where line.hasPrefix(ClaudeCodeLauncher.escapeForShell(toolPath) + " ") {
                commandLine = line
            }
            XCTAssertFalse(commandLine.isEmpty, "\(key): no line starts the tool\n\(script)")
            var argv: [String] = try XCTUnwrap(AppRulesContractTests.splitShellWords(commandLine))
            XCTAssertFalse(argv.isEmpty, key)
            argv.removeFirst()
            XCTAssertEqual(
                argv, expectedArgv,
                "The \(key) door does not pass what the contract says.\nscript:\n\(script)"
            )

            // The server is handed the WORKING FOLDER, by both doors.
            let serverArguments: [String] = try XCTUnwrap(section["serverArguments"] as? [String])
            var filledServerArguments: [String] = []
            for argument in serverArguments {
                filledServerArguments.append(AppRulesContractTests.filled(argument, with: tokens))
            }
            XCTAssertEqual(filledServerArguments, ["--mcp-stdio", folder])

            // What each door names to its SERVER'S ENVIRONMENT (#458): the
            // Claude door its course, in the configuration's "env", and the
            // Codex door the same, as a `-c mcp_servers.plantoir.env.<VAR>`
            // override — both for the server to hold (Russell, 2026-10-07).
            let expectedEnvironment: [String: String] = try XCTUnwrap(
                agent["serverEnvironment"] as? [String: String], key
            )
            var filledEnvironment: [String: String] = [:]
            for (name, value) in expectedEnvironment {
                filledEnvironment[name] = AppRulesContractTests.filled(value, with: tokens)
            }
            switch key {
            case "claude", "copilot":
                let configPath: String = try XCTUnwrap(tokens["{config}"])
                let configuration: [String: Any] = try XCTUnwrap(
                    try JSONSerialization.jsonObject(with: try Data(contentsOf: URL(fileURLWithPath: configPath)))
                        as? [String: Any]
                )
                let servers: [String: Any] = try XCTUnwrap(configuration["mcpServers"] as? [String: Any])
                let plantoir: [String: Any] = try XCTUnwrap(servers["plantoir"] as? [String: Any])
                let environment: [String: String] = (plantoir["env"] as? [String: String]) ?? [:]
                XCTAssertEqual(environment, filledEnvironment, "The \(key) door's server environment")
                XCTAssertEqual(filledEnvironment, [
                    AssistMCPServer.doorCourseVariable: courseCode,
                    AssistMCPServer.doorAssistantVariable: key,
                ], "every door names its course and itself (#783)")
                if key == "copilot" {
                    // The whole file is the contract's connectionFile, filled
                    // in: the server's name, type, command, folder, course,
                    // every tool and the timeout (#783, plan review H1).
                    let shape: [String: Any] = try XCTUnwrap(agent["connectionFile"] as? [String: Any])
                    let expected: Any = AppRulesContractTests.filledJSON(shape, with: tokens)
                    XCTAssertEqual(
                        configuration as NSDictionary, try XCTUnwrap(expected as? [String: Any]) as NSDictionary,
                        "The GitHub Copilot door's connection file"
                    )
                    let identity: [String: Any] = try XCTUnwrap(agent["identity"] as? [String: Any])
                    XCTAssertEqual(identity["signedIdentifier"] as? String, CopilotLauncher.signedIdentifier)
                    XCTAssertEqual(identity["signedTeam"] as? String, CopilotLauncher.signedTeam)
                    XCTAssertEqual(identity["requirement"] as? String, CopilotLauncher.signatureRequirement)
                    XCTAssertEqual(identity["npmPackage"] as? String, CopilotLauncher.npmPackage)
                    let stoppedAtOnce: [String: Any] = try XCTUnwrap(agent["stoppedAtOnce"] as? [String: Any])
                    XCTAssertEqual(stoppedAtOnce["sentence"] as? String, CopilotLauncher.stoppedAtOnceSentence)
                    XCTAssertEqual(stoppedAtOnce["withinSeconds"] as? Int, CopilotLauncher.stoppedAtOnceSeconds)
                    XCTAssertTrue(
                        script.contains(ClaudeCodeLauncher.escapeForShell(CopilotLauncher.stoppedAtOnceSentence)),
                        script
                    )
                }
            default:
                // Read the environment back out of the arguments the tool
                // RECEIVES: every `-c mcp_servers.plantoir.env.<NAME>="<value>"`.
                let environmentPrefix: String = "mcp_servers.plantoir.env."
                var environment: [String: String] = [:]
                var index: Int = 0
                while index + 1 < argv.count {
                    let override: String = argv[index + 1]
                    if argv[index] == "-c" && override.hasPrefix(environmentPrefix) {
                        let assignment: String = String(override.dropFirst(environmentPrefix.count))
                        let parts: [String] = assignment.components(separatedBy: "=")
                        if parts.count == 2 && parts[1].hasPrefix("\"") && parts[1].hasSuffix("\"") {
                            environment[parts[0]] = String(parts[1].dropFirst().dropLast())
                        }
                    }
                    index += 1
                }
                XCTAssertEqual(environment, filledEnvironment, "The \(key) door's server environment")
                XCTAssertEqual(filledEnvironment, [
                    AssistMCPServer.doorCourseVariable: courseCode,
                    AssistMCPServer.doorAssistantVariable: key,
                ], key)
            }

            // What each door writes for the CONNECTION, and what it therefore
            // does not write. The Codex list is deliberately empty: its server
            // is described in its arguments, so there is no file at all.
            let supportDirectory: URL = try ClaudeCodeLauncher.supportDirectory()
            var connectionFiles: [String] = []
            for name in writesForTheConnection {
                connectionFiles.append(AppRulesContractTests.filled(name, with: tokens))
            }
            for name in connectionFiles {
                XCTAssertTrue(
                    FileManager.default.fileExists(atPath: supportDirectory.appendingPathComponent(name).path),
                    "\(key) was supposed to write \(name)"
                )
            }
            if key == "codex" {
                XCTAssertEqual(connectionFiles, [], "The Codex door writes no file for its connection.")
                XCTAssertFalse(
                    FileManager.default.fileExists(
                        atPath: supportDirectory.appendingPathComponent("mcp-\(courseCode)-codex.json").path
                    )
                )
            }

            // And the file the MAC hands to a terminal, which is this
            // platform's mechanism rather than a shared requirement: Windows
            // passes the command line to wt.exe directly and writes no script.
            XCTAssertEqual(
                URL(fileURLWithPath: scriptPath).lastPathComponent,
                AppRulesContractTests.filled(macHandsOverWith, with: tokens),
                key
            )
        }
    }

    // MARK: - Private

    /// Split one line of the generated script back into the arguments a tool
    /// would receive.
    ///
    /// The writers emit only two shapes — a bare word, and a POSIX
    /// single-quoted string in which an apostrophe is written `\'` between
    /// quoted runs — so this reads both rather than shelling out. Returns nil
    /// if a quote is left open, which would mean the script is malformed.
    static func splitShellWords(_ line: String) -> [String]? {
        var words: [String] = []
        var current: String = ""
        var hasCurrent: Bool = false
        var isInsideQuotes: Bool = false
        var isEscaped: Bool = false

        for character in line {
            if isEscaped {
                current.append(character)
                hasCurrent = true
                isEscaped = false
                continue
            }
            if isInsideQuotes {
                if character == "'" {
                    isInsideQuotes = false
                } else {
                    current.append(character)
                }
                continue
            }
            switch character {
            case "'":
                isInsideQuotes = true
                hasCurrent = true
            case "\\":
                isEscaped = true
            case " ", "\t":
                if hasCurrent {
                    words.append(current)
                    current = ""
                    hasCurrent = false
                }
            default:
                current.append(character)
                hasCurrent = true
            }
        }

        if isInsideQuotes || isEscaped {
            return nil
        }
        if hasCurrent {
            words.append(current)
        }
        return words
    }

    /// `filled` through a JSON value: every string in it, at any depth, with
    /// numbers and booleans left as they are.
    private static func filledJSON(_ value: Any, with tokens: [String: String]) -> Any {
        if let text = value as? String {
            return filled(text, with: tokens)
        }
        if let list = value as? [Any] {
            var filledList: [Any] = []
            for item in list {
                filledList.append(filledJSON(item, with: tokens))
            }
            return filledList
        }
        if let table = value as? [String: Any] {
            var filledTable: [String: Any] = [:]
            for (name, item) in table {
                filledTable[name] = filledJSON(item, with: tokens)
            }
            return filledTable
        }
        return value
    }

    /// Substitute the contract's `{tokens}` without a regular expression, so
    /// the substitution is as plain as the contract's own notation.
    private static func filled(_ text: String, with tokens: [String: String]) -> String {
        var filled: String = text
        for (token, value) in tokens {
            filled = filled.replacingOccurrences(of: token, with: value)
        }
        return filled
    }


    private func roundTripped(_ values: [String: Any]) throws -> CourseConfiguration {
        let data: Data = try JSONSerialization.data(withJSONObject: values, options: [.sortedKeys])
        let url: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("app-rules-config-\(UUID().uuidString).json")
        try data.write(to: url)
        defer { try? FileManager.default.removeItem(at: url) }
        return try CourseConfiguration(contentsOf: url)
    }

    private static func text(_ needle: String, appearsUnder directory: URL) -> Bool {
        guard let walker = FileManager.default.enumerator(atPath: directory.path) else {
            return false
        }
        for case let relative as String in walker where relative.hasSuffix(".py") {
            let url: URL = directory.appendingPathComponent(relative)
            if let text = try? String(contentsOf: url, encoding: .utf8), text.contains(needle) {
                return true
            }
        }
        return false
    }

    private static func repositoryRoot() -> URL {
        return URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent()
            .deletingLastPathComponent()
            .deletingLastPathComponent()
            .deletingLastPathComponent()
    }

    /// One course for a `listCases` row: its folder, `course_code`,
    /// `kept_for_reference` and `reference_school_year`.
    private static func course(from entry: [String: Any], under root: URL) throws -> Course {
        let folder: String = try XCTUnwrap(entry["folder"] as? String)
        var values: [String: Any] = [
            "course_code": try XCTUnwrap(entry["courseCode"] as? String),
            "course_name": "A course",
        ]
        if entry["keptForReference"] as? Bool == true {
            values["kept_for_reference"] = true
        }
        if let year = entry["referenceSchoolYear"] as? Int {
            values["reference_school_year"] = year
        }
        if let copyNumber = entry["copyNumber"] as? Int {
            values["reference_copy_number"] = copyNumber
        }
        return Course(
            code: folder,
            directoryURL: root.appendingPathComponent(folder, isDirectory: true),
            configuration: CourseConfiguration(values: values, lastSavedData: Data())
        )
    }

    /// The patterns among `expressions` that find `sentence`, in order.
    private static func patternsMatching(_ sentence: String, among expressions: [NSRegularExpression]) -> [String] {
        var caughtBy: [String] = []
        let whole: NSRange = NSRange(sentence.startIndex..., in: sentence)
        for expression in expressions {
            if expression.firstMatch(in: sentence, options: [], range: whole) != nil {
                caughtBy.append(expression.pattern)
            }
        }
        return caughtBy
    }

    /// The greeting one Revise door really sends for `variant`:
    /// `prepareSession` writes the door's script, and the greeting is the
    /// argument at `index` (where the contract's `arguments` put
    /// `{greeting}`) on the line that starts the assistant. What the door
    /// wrote for the connection is removed again.
    private static func greetingSent(byDoor door: String, variant: GreetingVariant, atArgument index: Int) throws -> String {
        let folder: String = "/Users/teacher/Teaching"
        let server: String = "/Applications/Plantoir.app/Contents/MacOS/Plantoir"
        var toolPath: String = ""
        var scriptPath: String = ""
        var connectionFile: String = ""
        switch door {
        case "claude":
            toolPath = "/usr/local/bin/claude"
            scriptPath = try ClaudeCodeLauncher.prepareSession(
                workspacePath: folder, courseCode: variant.courseCode, courseName: variant.courseName,
                claudePath: toolPath, serverPath: server,
                referenceCourses: variant.referenceCourses, unitPlans: variant.unitPlans
            )
            connectionFile = "mcp-\(variant.courseCode).json"
        case "codex":
            toolPath = "/opt/homebrew/bin/codex"
            scriptPath = try CodexLauncher.prepareSession(
                workspacePath: folder, courseCode: variant.courseCode, courseName: variant.courseName,
                codexPath: toolPath, serverPath: server,
                referenceCourses: variant.referenceCourses, unitPlans: variant.unitPlans
            )
        case "copilot":
            toolPath = "/opt/homebrew/bin/copilot"
            scriptPath = try CopilotLauncher.prepareSession(
                workspacePath: folder, courseCode: variant.courseCode, courseName: variant.courseName,
                copilotPath: toolPath, serverPath: server,
                referenceCourses: variant.referenceCourses, unitPlans: variant.unitPlans
            )
            connectionFile = "mcp-\(variant.courseCode)-copilot.json"
        default:
            XCTFail("The contract describes a door \"\(door)\" this app does not implement.")
            return ""
        }
        defer {
            try? FileManager.default.removeItem(atPath: scriptPath)
            if !connectionFile.isEmpty, let support = try? ClaudeCodeLauncher.supportDirectory() {
                try? FileManager.default.removeItem(at: support.appendingPathComponent(connectionFile))
            }
        }
        let script: String = try String(contentsOfFile: scriptPath, encoding: .utf8)
        var commandLine: String = ""
        for line in script.components(separatedBy: "\n")
        where line.hasPrefix(ClaudeCodeLauncher.escapeForShell(toolPath) + " ") {
            commandLine = line
        }
        var argv: [String] = try XCTUnwrap(splitShellWords(commandLine), door + ": no line starts the assistant\n" + script)
        XCTAssertFalse(argv.isEmpty, door)
        argv.removeFirst()
        XCTAssertGreaterThan(argv.count, index, door + "\n" + script)
        if argv.count <= index {
            return ""
        }
        return argv[index]
    }

    private static func readRules() throws -> [String: Any] {
        let url: URL = repositoryRoot()
            .appendingPathComponent("contracts")
            .appendingPathComponent(AppRulesContract.fileName)
        return try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any]
        )
    }
}

/// One of the greetings `outsideAgents.greetingMustSayHow` names (#791).
struct GreetingVariant {

    // MARK: - Stored properties

    let name: String
    let courseCode: String
    let courseName: String
    let referenceCourses: [String]
    let unitPlans: UnitPlans.Reading?
}
