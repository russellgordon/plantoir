import XCTest
@testable import QuartzTeachers

/// Runs `contracts/shared-rules.json` — the rule sets both apps need and
/// neither platform owns.
///
/// Deliberately no count. This said "five" while the file held twenty, and the
/// file's own note said "eight"; a number in prose beside a list that grows is
/// a number that goes stale, and both of these proved it.
///
/// Two of them sit on top of machinery that could not be less alike: launchd
/// against Task Scheduler, AppKit against WinUI. That is the argument for
/// writing the RULES down rather than the implementation — what must be
/// refused, matched or stripped does not change with the machinery that does
/// it, and a Windows session reading "we refuse a section that has never been
/// deployed" does not need to know what a plist is.
@MainActor
final class SharedRulesContractTests: XCTestCase {

    // MARK: - What a scheduled deploy refuses, and in what order

    /// Everything a deploy running at 06:30 would ASK is asked now, while
    /// somebody is awake. The ORDER matters as much as the list: the first
    /// match is what the teacher is told.
    func testScheduledDeploysRefuseWhatTheContractSays() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("scheduledDeployRefusals")
        let now: Date = Date(timeIntervalSince1970: 1_786_000_000)
        var wording: [String: String] = try XCTUnwrap(section["wording"] as? [String: String])
        wording["note"] = nil

        for testCase in try XCTUnwrap(section["cases"] as? [[String: Any]]) {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let given: [String: Any] = testCase["given"] as? [String: Any] ?? [:]

            let root: URL = FileManager.default.temporaryDirectory
                .appendingPathComponent("scheduled-\(UUID().uuidString)")
            defer { try? FileManager.default.removeItem(at: root) }
            let course: Course = try makeCourse(
                in: root,
                target: given["target"] as? String,
                folderPath: (given["folderProblem"] as? Bool == true)
                    ? root.appendingPathComponent("no-such-folder").path
                    : root.path,
                hasDeployedBefore: given["hasDeployedBefore"] as? Bool ?? true,
                additionalTarget: given["additionalTarget"] as? String,
                additionalFolderPath: (given["additionalFolderProblem"] as? Bool == true)
                    ? root.appendingPathComponent("no-such-additional-folder").path
                    : root.path,
                additionalTargetHasDeployedBefore: given["additionalTargetHasDeployedBefore"] as? Bool ?? true
            )

            let when: Date = (given["whenIsInThePast"] as? Bool == true)
                ? now.addingTimeInterval(-3600)
                : now.addingTimeInterval(3600)

            let problem: String? = ScheduledDeploy.problem(
                course: course,
                sectionNumber: 1,
                when: when,
                now: now,
                cloudflareAccountID: given["cloudflareAccountID"] as? String ?? "",
                locale: Locale(identifier: "en_CA")
            )

            guard let expected = testCase["expectRefusal"] as? String else {
                XCTAssertNil(problem, "\(name): nothing should be wrong — it said \"\(problem ?? "")\"")
                continue
            }
            let said: String = try XCTUnwrap(problem, "\(name): should have been refused as \(expected)")
            // The two account refusals say one sentence (#1129), so they are
            // told apart by which destination was asked about.
            let refusal: ScheduledDeployRefusal? = ScheduledDeploy.destinationRefusal(
                course: course, sectionNumber: 1, cloudflareAccountID: given["cloudflareAccountID"] as? String ?? ""
            )
            let nameOfWhatWasSaid: String
            if let refusal, refusal.sentence(course: course, section: 1) == said {
                nameOfWhatWasSaid = refusal.contractKey
            } else {
                nameOfWhatWasSaid = SharedRulesContractTests.name(ofRefusal: said)
            }
            XCTAssertEqual(
                nameOfWhatWasSaid, expected,
                "\(name): refused, but not for the reason the contract names — it said \"\(said)\""
            )
            // The two never-deployed refusals are compared WHOLE, rendered
            // from the contract's template (#322): both contain "has never
            // been deployed to", so a phrase cannot tell them apart, and the
            // destination the sentence names is the point of it.
            if let template = wording[expected] {
                let destination: String = try XCTUnwrap(
                    testCase["destinationNamed"] as? String, "\(name): names no destination"
                )
                XCTAssertEqual(
                    said,
                    SharedRulesContractTests.render(
                        template, ["course": "ICS3U", "section": "1", "destination": destination]
                    ),
                    "\(name): not the contract's sentence"
                )
            }
        }
    }

    /// The Swift renders the contract's two never-deployed templates exactly.
    func testTheNeverDeployedSentencesAreTheContractsTemplates() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("scheduledDeployRefusals")
        let wording: [String: String] = try XCTUnwrap(section["wording"] as? [String: String])
        let values: [String: String] = ["course": "SPH4U", "section": "3", "destination": "Cloudflare Pages"]
        XCTAssertEqual(
            ScheduledDeployWording.neverDeployed(course: "SPH4U", section: 3, destination: "Cloudflare Pages"),
            SharedRulesContractTests.render(try XCTUnwrap(wording["neverDeployed"]), values)
        )
        XCTAssertEqual(
            ScheduledDeployWording.additionalDestinationNeverDeployed(
                course: "SPH4U", section: 3, destination: "Cloudflare Pages"
            ),
            SharedRulesContractTests.render(try XCTUnwrap(wording["additionalDestinationNeverDeployed"]), values)
        )
    }

    /// The plan's last two sentences are the contract's (`planClosing`), and
    /// the plan a teacher reads ends with them.
    func testTheSchedulePlanClosesAsTheContractSays() throws {
        let refusals: [String: Any] = try SharedRulesContractTests.section("scheduledDeployRefusals")
        let closing: [String: Any] = try XCTUnwrap(refusals["planClosing"] as? [String: Any])
        let whatGoesOut: String = try XCTUnwrap(closing["whatGoesOut"] as? String)
        let whenAsleep: String = try XCTUnwrap(closing["whenAsleepThenOnTheMac"] as? String)
        let asleepThen: String = SharedRulesContractTests.render(whenAsleep, ["class": "class"])
        XCTAssertEqual(ScheduledDeployWording.whatGoesOut, whatGoesOut)
        XCTAssertEqual(ScheduledDeployWording.whenAsleepThen(), asleepThen)
        XCTAssertEqual(
            ScheduledDeployWording.whenAsleepThen(noun: .meeting),
            SharedRulesContractTests.render(whenAsleep, ["class": "meeting"])
        )

        let when: Date = try XCTUnwrap(AssistToolRunner.moment(named: "2030-09-09 06:30"))
        let plan: ScheduledDeployPlan = ScheduledDeployPlan(
            courseCode: "ICS3U", sectionNumber: 1, when: when,
            destinations: ["Netlify"], problem: nil, refusedOver: nil, noun: .meeting
        )
        // The assistant's model reads the class form, and a club's teacher the meeting form.
        XCTAssertTrue(plan.description.hasSuffix(asleepThen + "\n\n" + whatGoesOut), plan.description)
        let inAClub: String = ScheduledDeployWording.whenAsleepThen(noun: .meeting)
        XCTAssertTrue(plan.forTheTeacher.hasSuffix(inAClub + "\n\n" + whatGoesOut), plan.forTheTeacher)
    }

    /// The plan's first line names EVERY destination, primary first, in the
    /// saved order, joined "A, B and C" (#396) — compared WHOLE; the approval
    /// card names the same ones by type; and the list is the one the job is
    /// written with (`deployPlan(...).descriptions`).
    func testTheSchedulePlanNamesEveryDestinationAsTheContractSays() throws {
        let refusals: [String: Any] = try SharedRulesContractTests.section("scheduledDeployRefusals")
        let opening: [String: Any] = try XCTUnwrap(refusals["planOpening"] as? [String: Any])
        let message: String = try XCTUnwrap(opening["message"] as? String)
        let cases: [[String: Any]] = try XCTUnwrap(opening["cases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 3)
        let accountID: String = "0123456789abcdef0123456789abcdef"
        let when: Date = try XCTUnwrap(AssistToolRunner.moment(named: "2030-09-09 06:30"))

        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let made: AssistFixture.Made = try AssistFixture.makeRunner(hasDeployedBefore: true)
            let root: URL = made.root
            defer { try? FileManager.default.removeItem(at: root) }
            let agents: URL = root.appendingPathComponent("LaunchAgents")
            try FileManager.default.createDirectory(at: agents, withIntermediateDirectories: true)
            ScheduledDeploy.launchAgentsDirectoryOverride = agents
            ScheduledDeploy.scheduledScriptsDirectoryOverride = root.appendingPathComponent("scheduled")
            defer {
                ScheduledDeploy.launchAgentsDirectoryOverride = nil
                ScheduledDeploy.scheduledScriptsDirectoryOverride = nil
            }
            let folder: URL = root.appendingPathComponent("published-here")
            try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            let courseURL: URL = root.appendingPathComponent("courses/ICS3U")
            // Every non-folder type has gone out once, so nothing asks a
            // question and the plan is the plan, not a refusal.
            for markerFolder in [".netlify_sites", ".cloudflare_sites"] {
                let marker: URL = courseURL.appendingPathComponent(markerFolder)
                try FileManager.default.createDirectory(at: marker, withIntermediateDirectories: true)
                try "{}".write(to: marker.appendingPathComponent("section1.json"), atomically: true, encoding: .utf8)
            }
            let configURL: URL = courseURL.appendingPathComponent("course_config.json")
            let saved: [String: Any] = try XCTUnwrap(testCase["saved"] as? [String: Any])
            var changes: [String: Any] = [:]
            for (key, value) in saved {
                changes[key] = SharedRulesContractTests.withFolder(value, folder.path)
            }
            try SharedRulesContractTests.change(configURL, changes)
            let course: Course = Course(
                code: "ICS3U", directoryURL: courseURL, configuration: try CourseConfiguration(contentsOf: configURL)
            )

            // The sheet, and plan_scheduled_deploy's first line.
            let plan: ScheduledDeployPlan = ScheduledDeploy.plan(
                course: course, sectionNumber: 1, when: when, now: Date(),
                cloudflareAccountID: accountID, inWorkingFolder: root
            )
            XCTAssertTrue(plan.isSchedulable, "\(name): \(plan.description)")
            let sheet: String = try XCTUnwrap(testCase["sheet"] as? String)
                .replacingOccurrences(of: "{folder}", with: folder.path)
            let firstLine: String = plan.description.components(separatedBy: "\n")[0]
            XCTAssertEqual(
                firstLine,
                SharedRulesContractTests.render(message, [
                    "course": "ICS3U", "section": "1", "destinations": sheet,
                    "moment": ScheduledDeploy.dayAndTimeText(when),
                ]),
                name
            )

            // The run's own list, not a second walk of the settings.
            XCTAssertEqual(
                plan.destinations,
                ScheduledDeploy.deployPlan(course: course, sectionNumber: 1, cloudflareAccountID: accountID).descriptions,
                name
            )

            // The assistant's approval card, driven through explain(call:).
            let card: String = try XCTUnwrap(testCase["card"] as? String)
            let encoded: Data = try JSONSerialization.data(
                withJSONObject: ["course": "ICS3U", "section": 1, "when": "2030-09-09 06:30"]
            )
            let shown: String = made.runner.explain(call: AssistToolCall(
                id: UUID().uuidString, type: "function",
                function: AssistToolCall.Function(
                    name: "schedule_deploy", arguments: String(decoding: encoded, as: UTF8.self)
                )
            ))
            XCTAssertTrue(shown.contains("to \(card) at "), "\(name): the card says \"\(shown)\"")
        }
    }

    /// `{folder}` replaced wherever it appears in a contract value, nested
    /// arrays and objects included.
    static func withFolder(_ value: Any, _ path: String) -> Any {
        if let text = value as? String {
            return text.replacingOccurrences(of: "{folder}", with: path)
        }
        if let list = value as? [Any] {
            var replaced: [Any] = []
            for item in list {
                replaced.append(withFolder(item, path))
            }
            return replaced
        }
        if let entry = value as? [String: Any] {
            var replaced: [String: Any] = [:]
            for (key, item) in entry {
                replaced[key] = withFolder(item, path)
            }
            return replaced
        }
        return value
    }

    /// A contract template with each `{name}` filled in.
    static func render(_ template: String, _ values: [String: String]) -> String {
        var rendered: String = template
        for (name, value) in values {
            rendered = rendered.replacingOccurrences(of: "{\(name)}", with: value)
        }
        return rendered
    }

    // MARK: - The assistant reads a course's settings at the call (#322)

    /// Each case opens the assistant on a folder, THEN changes the files on
    /// disk as Course Settings in another window (or another program) would,
    /// then makes one call — and the call must act on the files as they are.
    func testTheAssistantReadsSettingsAtTheCall() async throws {
        let section: [String: Any] = try SharedRulesContractTests.section("assistantReadsSettingsAtTheCall")
        let refusals: [String: Any] = try SharedRulesContractTests.section("scheduledDeployRefusals")
        let refusalWording: [String: String] = try XCTUnwrap(refusals["wording"] as? [String: String])
        let cases: [[String: Any]] = try XCTUnwrap(section["cases"] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty)

        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let opened: [String: Any] = testCase["opened"] as? [String: Any] ?? [:]
            let surface: AssistToolRunner.Surface
            switch try XCTUnwrap(testCase["surface"] as? String) {
            case "window":
                surface = .local
            case "outsideAssistant":
                surface = .mcp
            default:
                XCTFail("\(name): unknown surface")
                continue
            }

            // The folder as it was when the assistant opened.
            let made: AssistFixture.Made = try AssistFixture.makeRunner(
                hasDeployedBefore: opened["hasDeployedBefore"] as? Bool ?? false, surface: surface
            )
            let root: URL = made.root
            defer { try? FileManager.default.removeItem(at: root) }
            let agents: URL = root.appendingPathComponent("LaunchAgents")
            try FileManager.default.createDirectory(at: agents, withIntermediateDirectories: true)
            ScheduledDeploy.launchAgentsDirectoryOverride = agents
            ScheduledDeploy.scheduledScriptsDirectoryOverride = root.appendingPathComponent("scheduled")
            defer {
                ScheduledDeploy.launchAgentsDirectoryOverride = nil
                ScheduledDeploy.scheduledScriptsDirectoryOverride = nil
            }
            let savedFolder: URL = root.appendingPathComponent("published-here")
            try FileManager.default.createDirectory(at: savedFolder, withIntermediateDirectories: true)
            let configURL: URL = root.appendingPathComponent("courses/ICS3U/course_config.json")
            if let target = opened["target"] as? String {
                try SharedRulesContractTests.change(
                    configURL, ["deploy_target": target, "deploy_folder_path": savedFolder.path]
                )
            }
            let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
            workspace.chooseWorkspace(at: root)
            let siteWork: AssistSettingsFreshnessTests.RecordingSiteWork = AssistSettingsFreshnessTests.RecordingSiteWork()
            let runner: AssistToolRunner = AssistToolRunner(
                workspace: workspace, siteWork: siteWork,
                today: { return CalendarDay(year: 2026, month: 9, day: 8)! },
                launchControl: SilentLaunchControl(), surface: surface
            )
            SectionWindowControllers.shared.forgetAll()

            // Then the files change underneath it.
            if let saved = testCase["thenSaved"] as? [String: Any] {
                var changes: [String: Any] = [:]
                if let target = saved["target"] as? String {
                    changes["deploy_target"] = target
                    changes["deploy_folder_path"] = target == "local_folder" ? savedFolder.path : ""
                }
                if let sections = saved["sections"] as? [Int] {
                    changes["section_numbers"] = sections
                    changes["num_sections"] = sections.count
                    for number in sections {
                        try FileManager.default.createDirectory(
                            at: root.appendingPathComponent("courses/ICS3U/section\(number)/All Classes"),
                            withIntermediateDirectories: true
                        )
                    }
                }
                try SharedRulesContractTests.change(configURL, changes)
            }
            if let created = testCase["thenCreated"] as? [String: Any] {
                let code: String = try XCTUnwrap(created["code"] as? String)
                let courseURL: URL = root.appendingPathComponent("courses").appendingPathComponent(code)
                try FileManager.default.createDirectory(
                    at: courseURL.appendingPathComponent("section1/All Classes"), withIntermediateDirectories: true
                )
                let configuration: [String: Any] = [
                    "course_code": code, "course_name": "Made after the assistant opened",
                    "section_numbers": [1], "num_sections": 1,
                ]
                try JSONSerialization.data(withJSONObject: configuration)
                    .write(to: courseURL.appendingPathComponent("course_config.json"))
            }

            let asked: [String: Any] = try XCTUnwrap(testCase["call"] as? [String: Any])
            let arguments: [String: Any] = asked["arguments"] as? [String: Any] ?? [:]
            let encoded: Data = try JSONSerialization.data(withJSONObject: arguments)
            let toolCall: AssistToolCall = AssistToolCall(
                id: UUID().uuidString, type: "function",
                function: AssistToolCall.Function(
                    name: try XCTUnwrap(asked["tool"] as? String),
                    arguments: String(decoding: encoded, as: UTF8.self)
                )
            )
            let expect: [String: Any] = try XCTUnwrap(testCase["expect"] as? [String: Any])
            // Every key is one this runner reads (#322 review, L4): a misspelt
            // key would otherwise assert nothing and pass. The note defines each.
            let knownKeys: Set<String> = [
                "outcome", "destination", "refusal", "destinationNamed", "cardNames", "cardDoesNotName",
                "schedulable", "deployedTo", "found", "lists",
            ]
            for key in expect.keys {
                XCTAssertTrue(knownKeys.contains(key), "\(name): unknown expect key \"\(key)\"")
            }
            var checked: Int = 0
            func filledIn(_ text: String) -> String {
                return text.replacingOccurrences(of: "{savedFolder}", with: savedFolder.path)
            }

            // The card is read without running anything.
            if let named = expect["cardNames"] as? String {
                let card: String = runner.explain(call: toolCall)
                XCTAssertTrue(card.contains(filledIn(named)), "\(name): the card says \"\(card)\"")
                if let notNamed = expect["cardDoesNotName"] as? String {
                    XCTAssertFalse(card.contains(notNamed), "\(name): the card says \"\(card)\"")
                }
                continue
            }
            if let wanted = expect["outcome"] as? String {
                XCTAssertTrue(wanted == "scheduled" || wanted == "refused", "\(name): unknown outcome \(wanted)")
            }

            let outcome: AssistToolOutcome = await runner.run(call: toolCall)
            if let wanted = expect["outcome"] as? String, wanted == "scheduled" {
                XCTAssertTrue(outcome.summary.hasPrefix("Scheduled:"), "\(name): \(outcome.summary)")
                checked += 1
                if let destination = expect["destination"] as? String {
                    XCTAssertTrue(outcome.summary.contains(filledIn(destination)), "\(name): \(outcome.summary)")
                }
            }
            if let wanted = expect["outcome"] as? String, wanted == "refused" {
                let key: String = try XCTUnwrap(expect["refusal"] as? String)
                let destination: String = try XCTUnwrap(expect["destinationNamed"] as? String)
                let sentence: String = SharedRulesContractTests.render(
                    try XCTUnwrap(refusalWording[key]),
                    ["course": "ICS3U", "section": "1", "destination": destination]
                )
                XCTAssertEqual(outcome.summary, "Nothing was scheduled. " + sentence, "\(name)")
                checked += 1
            }
            if let schedulable = expect["schedulable"] as? Bool {
                XCTAssertEqual(
                    outcome.summary,
                    schedulable ? "Worked out what scheduling that deploy would mean."
                                : "That deploy cannot be scheduled.",
                    "\(name): \(outcome.detail)"
                )
                checked += 1
            }
            if let deployedTo = expect["deployedTo"] as? [String] {
                XCTAssertEqual(siteWork.destinationTypesSeen, [deployedTo], "\(name): \(outcome.summary)")
                checked += 1
            }
            if let found = expect["found"] as? Bool, found {
                let number: Int = arguments["section"] as? Int ?? 1
                XCTAssertTrue(
                    outcome.summary.contains("ICS3U Section \(number)"), "\(name): \(outcome.summary)"
                )
                checked += 1
            }
            if let listed = expect["lists"] as? [String] {
                for code in listed {
                    XCTAssertTrue(outcome.detail.contains(code), "\(name): \(code) not in \(outcome.detail)")
                }
                checked += 1
            }
            XCTAssertGreaterThan(checked, 0, "\(name): no expectation was checked")
        }
    }

    /// Another program saves these keys into a settings file.
    static func change(_ configURL: URL, _ changes: [String: Any]) throws {
        var values: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: configURL)) as? [String: Any]
        )
        for (key, value) in changes {
            values[key] = value
        }
        try JSONSerialization.data(withJSONObject: values, options: [.prettyPrinted])
            .write(to: configURL, options: [.atomic])
    }

    // MARK: - What the sidebar's filter shows

    func testTheSidebarFilterMatchesAsTheContractSays() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("sidebarFilter")
        let root: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("filter-\(UUID().uuidString)")
        defer { try? FileManager.default.removeItem(at: root) }

        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        // A working folder is recognised by its launchers; stubs are enough,
        // and nothing here ever runs one.
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
        for launcher in ["preview.sh", "deploy.sh", "setup.sh"] {
            try "#!/bin/bash\n".write(
                to: root.appendingPathComponent(launcher), atomically: true, encoding: .utf8
            )
        }
        for entry in try XCTUnwrap(section["courses"] as? [[String: Any]]) {
            let folder: String = try XCTUnwrap(entry["code"] as? String)
            try makeCourseFolder(code: folder, name: try XCTUnwrap(entry["name"] as? String), in: root)
            if entry["keptForReference"] as? Bool == true {
                let settingsURL: URL = root.appendingPathComponent("courses/\(folder)/course_config.json")
                let configuration: CourseConfiguration = try CourseConfiguration(contentsOf: settingsURL)
                configuration.values["course_code"] = try XCTUnwrap(entry["courseCode"] as? String)
                configuration.keptForReference = true
                configuration.referenceCopyNumber = entry["copyNumber"] as? Int
                try configuration.write(to: settingsURL)
            }
        }
        workspace.chooseWorkspace(at: root)

        for testCase in try XCTUnwrap(section["cases"] as? [[String: Any]]) {
            workspace.filterText = try XCTUnwrap(testCase["filter"] as? String)
            var shown: [String] = []
            for course in workspace.filteredCourses {
                shown.append(course.code)
            }
            XCTAssertEqual(
                shown.sorted(), (try XCTUnwrap(testCase["expect"] as? [String])).sorted(),
                "filter “\(workspace.filterText)”"
            )
        }
    }

    // MARK: - What is stripped from the launchers' output

    func testTheTranscriptStripsWhatTheContractSays() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("transcriptStripping")
        for testCase in try XCTUnwrap(section["cases"] as? [[String: Any]]) {
            let input: String = try XCTUnwrap(testCase["input"] as? String)
            XCTAssertEqual(
                TranscriptBuilder.strippingControlSequences(from: input),
                try XCTUnwrap(testCase["expect"] as? String),
                "input \(input.debugDescription)"
            )
        }
    }

    // MARK: - What is taken out of a problem report

    /// The redaction rules, run against the same cases the Windows suite
    /// runs. Both halves matter: what goes, and what STAYS — a redactor that
    /// swallowed the image tag or the site address would produce reports
    /// nobody could diagnose anything from.
    func testProblemReportRedactionMatchesTheContract() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("problemReportRedaction")
        for testCase in try XCTUnwrap(section["cases"] as? [[String: Any]]) {
            let template: String = try XCTUnwrap(testCase["input"] as? String)
            let input: String = try SharedRulesContractTests.assembledRedactionInput(for: testCase)
            XCTAssertEqual(
                LogRedactor.redacting(input),
                try XCTUnwrap(testCase["expect"] as? String),
                "input \(template.debugDescription)"
            )
        }
    }

    /// A case that holds its credential in pieces (#844,
    /// `problemReportRedaction.assembledInput`) really is filled before it
    /// is redacted. A template read as it stands redacts to the same
    /// `expect` (`{basic}'` is whatever follows `Basic`, and
    /// `{user}:{password}@` is a userinfo of its own), so a reader that
    /// forgot to fill it would stay green while proving less: braces are not
    /// characters the email rule takes, so the unfilled address no longer
    /// shows that `urlUserinfo` must run before `emailAddress`.
    func testAnAssembledRedactionCaseIsFilledBeforeItIsRedacted() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("problemReportRedaction")
        let notation: [String: Any] = try XCTUnwrap(section["assembledInput"] as? [String: Any])
        XCTAssertNotNil(notation["rule"] as? String)
        XCTAssertNotNil(notation["why"] as? String)

        var assembledCount: Int = 0
        for testCase in try XCTUnwrap(section["cases"] as? [[String: Any]]) {
            let template: String = try XCTUnwrap(testCase["input"] as? String)
            let input: String = try SharedRulesContractTests.assembledRedactionInput(for: testCase)
            XCTAssertFalse(input.contains("{user}"), template)
            XCTAssertFalse(input.contains("{password}"), template)
            XCTAssertFalse(input.contains("{basic}"), template)
            if testCase["assembledFrom"] != nil {
                assembledCount += 1
                XCTAssertNotEqual(input, template, "a case with assembledFrom whose input has nothing to fill")
                let carriesASecret: Bool = template.contains("{password}") || template.contains("{basic}")
                if carriesASecret {
                    XCTAssertNotEqual(LogRedactor.redacting(input), input, "the assembled credential was left in")
                }
            }
        }
        XCTAssertEqual(
            assembledCount, 12,
            "#709 and #844's three (the Basic header, the address with a username and password in it, the tripwire that only a filled template passes), #853's seven (two quoted Basic headers, two user flags, ftp, a slash and a space in a password) and its second round's two (an address as the -u username, a -u after a home folder)"
        )

        // The header really is the base64 of the pair, so the Basic case is
        // what a browser sends, not a word that only looks like it. Decoded
        // here rather than compared with a stored value, which would be the
        // very literal #844 took out.
        let basicCase: [String: Any] = [
            "assembledFrom": ["user": "example-user", "password": "example-password"],
            "input": "Basic {basic}",
        ]
        let header: String = try SharedRulesContractTests.assembledRedactionInput(for: basicCase)
        XCTAssertTrue(header.hasPrefix("Basic "), header)
        let encoded: String = String(header.dropFirst("Basic ".count))
        let decoded: Data = try XCTUnwrap(Data(base64Encoded: encoded), header)
        XCTAssertEqual(String(decoding: decoded, as: UTF8.self), "example-user:example-password")
    }

    /// One very long value does not keep a secret elsewhere in the text
    /// (#1141, `problemReportRedaction.longValueCases`). Its text is written
    /// as a count, since it is hundreds of thousands of characters long.
    func testALongValueKeepsNoSecretElsewhereInTheText() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("problemReportRedaction")
        let longValues: [String: Any] = try XCTUnwrap(section["longValueCases"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(longValues["cases"] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty)
        for testCase in cases {
            let why: String = try XCTUnwrap(testCase["why"] as? String)
            let template: String = try XCTUnwrap(testCase["input"] as? String)
            let repeated: [String: Any] = try XCTUnwrap(testCase["repeated"] as? [String: Any])
            let piece: String = try XCTUnwrap(repeated["text"] as? String)
            let times: Int = try XCTUnwrap(repeated["times"] as? Int)
            XCTAssertTrue(template.contains("{long}"), why)
            var input: String = template.replacingOccurrences(of: "{long}", with: String(repeating: piece, count: times))
            if let blanks: Int = testCase["blanks"] as? Int {
                input = input.replacingOccurrences(of: "{blanks}", with: String(repeating: " ", count: blanks))
            }
            XCTAssertFalse(input.contains("{blanks}"), "blanks not filled: \(why)")

            // Messages name the case only: the text is far too long to print.
            let startedAt: Date = Date()
            let redacted: String = LogRedactor.redacting(input)
            let seconds: Double = Date().timeIntervalSince(startedAt)
            if let secondsAtMost: Double = testCase["secondsAtMost"] as? Double {
                XCTAssertLessThanOrEqual(seconds, secondsAtMost, "too slow: \(why)")
            }
            for secret in try XCTUnwrap(testCase["gone"] as? [String]) {
                XCTAssertTrue(input.contains(secret), "\(secret) is not in the input: \(why)")
                XCTAssertFalse(redacted.contains(secret), "\(secret) was left in: \(why)")
            }
            for kept in try XCTUnwrap(testCase["stays"] as? [String]) {
                XCTAssertTrue(redacted.contains(kept), "\(kept.debugDescription) was lost: \(why)")
            }
            if try XCTUnwrap(testCase["longValueGoes"] as? Bool) {
                XCTAssertFalse(redacted.contains(String(repeating: piece, count: 20)), "the long value was left in: \(why)")
            }
            XCTAssertTrue(LogRedactor.redacting(redacted) == redacted, "redacting again changed it: \(why)")
        }
    }

    /// A redaction case's `input`, with its template filled from
    /// `assembledFrom` when it has one (`problemReportRedaction.assembledInput`,
    /// #844). A case without `assembledFrom` comes back as it stands.
    static func assembledRedactionInput(for testCase: [String: Any]) throws -> String {
        let template: String = try XCTUnwrap(testCase["input"] as? String)
        guard let pieces: [String: String] = testCase["assembledFrom"] as? [String: String] else {
            return template
        }
        let user: String = try XCTUnwrap(pieces["user"])
        let password: String = try XCTUnwrap(pieces["password"])
        let basic: String = Data((user + ":" + password).utf8).base64EncodedString()
        var filled: String = template
        filled = filled.replacingOccurrences(of: "{user}", with: user)
        filled = filled.replacingOccurrences(of: "{password}", with: password)
        filled = filled.replacingOccurrences(of: "{basic}", with: basic)
        return filled
    }

    /// The rules run in the order the contract names (#853 round 2). The
    /// order decides what is left when two rules match the same text, and
    /// in another order some of them leave a piece of a secret behind
    /// (`problemReportRedaction.ruleOrder.why`), so it is checked by name
    /// rather than trusted to stay as it was written.
    func testTheRedactionRulesRunInTheContractsOrder() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("problemReportRedaction")
        let ruleOrder: [String: Any] = try XCTUnwrap(section["ruleOrder"] as? [String: Any])
        XCTAssertNotNil(ruleOrder["rule"] as? String)
        XCTAssertNotNil(ruleOrder["why"] as? String)
        let expected: [String] = try XCTUnwrap(ruleOrder["order"] as? [String])
        var actual: [String] = []
        for rule in LogRedactor.patternRules {
            actual.append(rule.name)
        }
        XCTAssertEqual(actual, expected)
    }

    /// The order is pinned by what it does as well as by name (#853 round
    /// 3). Each `ruleOrder.cases` line comes out as its `expect` in the
    /// pinned order, and comes out differently when the one rule its
    /// `wrongOrder` names is moved to run just before another. So a list of
    /// rules in another order fails here on what it writes, not only on
    /// the names `testTheRedactionRulesRunInTheContractsOrder` compares.
    func testEachRuleOrderCaseDependsOnTheOrder() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("problemReportRedaction")
        let ruleOrder: [String: Any] = try XCTUnwrap(section["ruleOrder"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(ruleOrder["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 3)
        for testCase in cases {
            let template: String = try XCTUnwrap(testCase["input"] as? String)
            let input: String = try SharedRulesContractTests.assembledRedactionInput(for: testCase)
            let expect: String = try XCTUnwrap(testCase["expect"] as? String)
            XCTAssertNotNil(testCase["why"] as? String, template)
            XCTAssertEqual(LogRedactor.redacting(input), expect, "pinned order, input \(template.debugDescription)")

            let wrongOrder: [String: String] = try XCTUnwrap(testCase["wrongOrder"] as? [String: String], template)
            let moved: String = try XCTUnwrap(wrongOrder["move"], template)
            let before: String = try XCTUnwrap(wrongOrder["before"], template)
            let reordered: [RedactionRule] = try SharedRulesContractTests.patternRules(moving: moved, toRunBefore: before)
            XCTAssertNotEqual(
                LogRedactor.redacting(input, applyingInOrder: reordered), expect,
                "with \(moved) before \(before), input \(template.debugDescription) should come out differently"
            )
        }
    }

    /// Product code runs the rules in one order only (#944). `redacting(_:
    /// applyingInOrder:)`, `applying(_:to:)` and `RedactionRule` are there
    /// for `LogRedactor.redacting(_:)` and for these tests, so this reads the
    /// product's source, as `RealHomeTripwireTests` does, and fails on a use
    /// anywhere else. In `LogRedactor.swift` itself it counts them: one call
    /// of the seam, and one list of rules.
    func testProductCodeNeverPassesARuleOrderOfItsOwn() throws {
        let needles: [String] = ["applyingInOrder", "RedactionRule", "LogRedactor.patternRules", "LogRedactor.applying"]
        let productFolder: URL = ActivityTrailWiringTests.productSourceFolderURL()
        let productFiles: [URL] = ActivityTrailWiringTests.swiftFiles(under: productFolder)
        XCTAssertGreaterThan(productFiles.count, 50, "The scan found no product source at \(productFolder.path), so it checked nothing.")
        var usesElsewhere: [String] = []
        var readTheRedactor: Bool = false
        for fileURL in productFiles {
            if fileURL.lastPathComponent == "LogRedactor.swift" {
                readTheRedactor = true
                let calls: [RealHomeTripwireTests.Hit] = try RealHomeTripwireTests.hits(of: ["redacting(text, applyingInOrder: patternRules)"], in: fileURL)
                XCTAssertEqual(calls.count, 1, "LogRedactor.redacting(_:) should pass patternRules, once.")
                let seam: [RealHomeTripwireTests.Hit] = try RealHomeTripwireTests.hits(of: ["applyingInOrder"], in: fileURL)
                XCTAssertEqual(seam.count, 2, "The seam should be declared once and called once.")
                let lists: [RealHomeTripwireTests.Hit] = try RealHomeTripwireTests.hits(of: ["[RedactionRule] ="], in: fileURL)
                XCTAssertEqual(lists.count, 1, "There should be one list of rules, patternRules.")
                continue
            }
            for hit in try RealHomeTripwireTests.hits(of: needles, in: fileURL) {
                usesElsewhere.append("\(fileURL.lastPathComponent):\(hit.lineNumber) uses `\(hit.lookup)`")
            }
        }
        XCTAssertTrue(readTheRedactor, "LogRedactor.swift was not found, so its own calls were not checked.")
        XCTAssertEqual(usesElsewhere, [], "Product code redacts with LogRedactor.redacting(_:), which runs the rules in the contract's order.")
    }

    /// The app's pattern rules with the one named `moving` taken out and
    /// put back just before the one named `toRunBefore`.
    static func patternRules(moving moved: String, toRunBefore before: String) throws -> [RedactionRule] {
        var movedRule: RedactionRule? = nil
        var others: [RedactionRule] = []
        for rule in LogRedactor.patternRules {
            if rule.name == moved {
                movedRule = rule
            } else {
                others.append(rule)
            }
        }
        let ruleToMove: RedactionRule = try XCTUnwrap(movedRule, "no rule named \(moved)")
        var reordered: [RedactionRule] = []
        var placed: Bool = false
        for rule in others {
            if rule.name == before {
                reordered.append(ruleToMove)
                placed = true
            }
            reordered.append(rule)
        }
        XCTAssertTrue(placed, "no rule named \(before)")
        XCTAssertEqual(reordered.count, LogRedactor.patternRules.count)
        return reordered
    }

    /// The phrases left behind are named in the contract rather than
    /// described, so that a report reads identically on both platforms and
    /// neither side has to copy a string out of prose.
    func testTheRedactionPlaceholdersAreTheOnesInTheContract() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("problemReportRedaction")
        let placeholders: [String: Any] = try XCTUnwrap(section["placeholders"] as? [String: Any])
        XCTAssertEqual(placeholders["token"] as? String, LogRedactor.removedToken)
        XCTAssertEqual(placeholders["email"] as? String, LogRedactor.removedEmail)
        XCTAssertEqual(placeholders["account"] as? String, LogRedactor.removedAccount)
        XCTAssertEqual(placeholders["person"] as? String, LogRedactor.removedPersonPath)
        XCTAssertEqual(section["secretLength"] as? Int, LogRedactor.secretLength)
    }

    // MARK: - Following links

    /// The rules themselves are DATA here; the behaviour they describe is run
    /// against a real course in `AssistToolRunnerTests`, which reads the same
    /// two flags. Splitting it that way is deliberate: a synthetic page graph
    /// can be built to agree with whatever it is asked, and the thing worth
    /// testing is what happens to files on disk.
    @MainActor
    func testFollowingLinksIsDescribedWithItsReasons() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("followingLinks")

        let publishing: [String: Any] = try XCTUnwrap(section["publishing"] as? [String: Any])
        XCTAssertEqual(publishing["takesLinkedPages"] as? Bool, true)
        XCTAssertEqual(publishing["transitive"] as? Bool, true)
        XCTAssertEqual(publishing["disclosedInThePlan"] as? Bool, true)
        XCTAssertNotNil(publishing["why"] as? String)

        let unpublishing: [String: Any] = try XCTUnwrap(section["unpublishing"] as? [String: Any])
        XCTAssertEqual(unpublishing["aReferrerCountsOnlyWhenVisible"] as? Bool, true)
        XCTAssertNotNil(unpublishing["why"] as? String)

        XCTAssertEqual(
            (section["theOrderIsLoadBearing"] as? [String: Any])?["value"] as? Bool, true
        )
    }

    /// The walk stops at a class page — the rule decided in issue #173.
    ///
    /// **The three booleans above stay TRUE.** The walk is still transitive and
    /// still takes what a page links to; it has one stop. "Correcting"
    /// `transitive` to false is the single most plausible edit here, and both
    /// suites assert it.
    ///
    /// The BEHAVIOUR is run against a real course in `AssistToolRunnerTests`,
    /// which reads the same `cases` array. What is pinned here is what the file
    /// has to SAY: that the rule is on, which acts it covers, and that it
    /// explains itself.
    @MainActor
    func testTheWalkStopsAtAClassPageAndSaysWhy() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("followingLinks")
        let stop: [String: Any] = try XCTUnwrap(section["stopsAtAClassPage"] as? [String: Any])

        XCTAssertEqual(stop["value"] as? Bool, true)
        XCTAssertNotNil(stop["why"] as? String)
        XCTAssertNotNil(stop["theNamedPagesAreNeverStopped"] as? String)
        XCTAssertNotNil(stop["saidToTheTeacher"] as? String)

        // UNPUBLISHING joined on 2026-09-26 (issue #201): an unpublish stops
        // at a class the way publishing does. It was held out of this list
        // until the behaviour landed, because a contract claiming it early
        // would have been false on both platforms. Named HERE, as a stop the
        // three verbs share, and deliberately NOT as a fourth entry in
        // `neverTakenDownByFollowingLinks` — see the test after this one.
        let appliesTo: [String] = try XCTUnwrap(stop["appliesTo"] as? [String])
        XCTAssertTrue(appliesTo.contains("publishing"))
        XCTAssertTrue(appliesTo.contains("the dates a class brings"))
        XCTAssertTrue(appliesTo.contains("unpublishing"),
                      "An unpublish stops at a class since #201; the contract has to say so")

        // The unpublishing cases define their own harness, so the other app
        // can build it without reading this one.
        let unpublishing: [String: Any] = try XCTUnwrap(section["unpublishing"] as? [String: Any])
        let note: String = try XCTUnwrap(unpublishing["casesNote"] as? String)
        XCTAssertTrue(note.contains("`expectPlanSays`"))
        XCTAssertTrue(note.contains("never both"))
        let cases: [[String: Any]] = try XCTUnwrap(unpublishing["cases"] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty)
    }

    /// The kinds the sweep must never reach, each with the reason it is
    /// exempt — a list of exemptions nobody explained is a list nobody can
    /// safely change.
    @MainActor
    func testTheExclusionsTheContractNamesAreExplained() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("followingLinks")
        let kinds: [[String: Any]] = try XCTUnwrap(
            section["neverTakenDownByFollowingLinks"] as? [[String: Any]]
        )
        XCTAssertFalse(kinds.isEmpty)
        for kind in kinds {
            XCTAssertNotNil(kind["kind"] as? String)
            XCTAssertNotNil(kind["why"] as? String, "\(kind) has no reason")
        }
        var described: String = ""
        for kind in kinds {
            described += ((kind["kind"] as? String) ?? "") + " "
        }
        let all: String = described.lowercased()
        XCTAssertTrue(all.contains("key links"))
        XCTAssertTrue(all.contains("index.md"))
        XCTAssertTrue(all.contains("curriculum"))

        // Three, and a class is not the fourth (#201). The exclusions are
        // pages reached from somewhere other than a lesson; a class is a STOP
        // in the walk, named once in `stopsAtAClassPage.appliesTo`. The
        // Windows suite pins this count too, so a fourth entry would turn it
        // red on pull for a rule it already has in the right place.
        XCTAssertEqual(kinds.count, 3)
    }

    /// `readingALink.cases` (#294): what a wikilink NAMES, including the
    /// escaped pipe Obsidian writes for an alias inside a table,
    /// `[[Ohm's Law\|Ohm]]`. Walked through BOTH mac readers — the one the
    /// links answer uses (names as written) and the one publishing, dating,
    /// the site check and copying use (lowercased, last path component) —
    /// because both read `WikiLinkRewriter.pattern`, and the second is the one
    /// the issue was about. Since #313 the cases also say where CODE is, and
    /// both readers go through `WikiLinkRewriter.linkMatches`.
    @MainActor
    func testEveryLinkShapeReadsAsTheContractSays() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("readingALink")
        XCTAssertNotNil(section["rule"] as? String)
        XCTAssertNotNil(section["whenRewritten"] as? String)
        XCTAssertNotNil(section["why"] as? String)
        let cases: [[String: Any]] = try XCTUnwrap(section["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 40, "readingALink lost cases")
        // #313: what code is, written to be implemented from.
        XCTAssertNotNil(section["codeIsNeverALink"] as? String)
        XCTAssertNotNil(section["whatIsCode"] as? [String])
        XCTAssertNotNil(section["whatIsCodeLimits"] as? [String])

        for oneCase in cases {
            let name: String = try XCTUnwrap(oneCase["name"] as? String)
            let text: String = try XCTUnwrap(oneCase["text"] as? String, name)
            let expected: [String] = try XCTUnwrap(oneCase["expect"] as? [String], name)

            XCTAssertEqual(
                AssistSectionGraph.linksAsWritten(in: text), expected,
                "\(name): the names as written"
            )

            var expectedTargets: [String] = []
            for written in expected {
                expectedTargets.append(AssistSectionGraph.normalized(written))
            }
            XCTAssertEqual(
                AssistSectionGraph.linkTargets(in: text), expectedTargets,
                "\(name): the names publishing follows"
            )
        }
    }

    /// `followingLinks.publishing.casesNote` says what a case's `body` means,
    /// so the other app can build the same harness without reading this one —
    /// and, since #607, what `folder` and `expectAlreadyRight` mean, because a
    /// harness that ignores either passes the case without testing anything.
    @MainActor
    func testThePublishingCasesSayWhatABodyIs() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("followingLinks")
        let publishing: [String: Any] = try XCTUnwrap(section["publishing"] as? [String: Any])
        let note: String = try XCTUnwrap(publishing["casesNote"] as? String)
        XCTAssertTrue(note.contains("`body`"))
        XCTAssertTrue(note.contains("never both"))
        XCTAssertTrue(note.contains("`folder`"), "the note no longer says what a page's folder means")
        XCTAssertTrue(note.contains("`expectAlreadyRight`"), "the note no longer says what the already-visible list means")
        let cases: [[String: Any]] = try XCTUnwrap(publishing["cases"] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty)
    }

    // MARK: - Asking before the assistant changes anything

    @MainActor
    func testTheConfirmationSettingFollowsTheContract() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("assistantConfirmation")
        let preferenceStore: PreferenceStore = TestDefaults.makeStore()
        let settings: AppSettings = AppSettings(store: preferenceStore)

        if section["defaultsToOn"] as? Bool == true {
            XCTAssertTrue(settings.assistantAsksBeforeChanging)
        }

        let mentioned: [String: Any] = try XCTUnwrap(section["mentionedAfter"] as? [String: Any])
        let after: Int = try XCTUnwrap(mentioned["plansAccepted"] as? Int)
        XCTAssertEqual(AssistPlanMode.plansBeforeMentioningTheSetting, after)

        if section["sameOnBothAssistants"] as? [String: Any] != nil {
            for tier in AssistModelTier.allCases {
                let gate: AssistPlanMode = AssistPlanMode(
                    tier: tier, settings: AppSettings(store: TestDefaults.makeStore())
                )
                XCTAssertTrue(gate.isOn, "\(tier) should ask by default")
                for _ in 0..<after {
                    gate.recordAccepted()
                }
                XCTAssertTrue(gate.shouldOfferToStop, "\(tier) was never told the setting exists")
                gate.stopAsking()
                XCTAssertFalse(gate.isOn, "\(tier) refused to be turned off")
            }
        }

        if (mentioned["appWide"] as? Bool) == true {
            let sharedStore: PreferenceStore = TestDefaults.makeStore()
            let first: AssistPlanMode = AssistPlanMode(
                tier: .large, settings: AppSettings(store: sharedStore)
            )
            first.recordAccepted()
            let second: AssistPlanMode = AssistPlanMode(
                tier: .large, settings: AppSettings(store: sharedStore)
            )
            XCTAssertEqual(second.plansAccepted, 1, "The count reset when the window did")
        }
    }

    /// The card for a deploy that happens NOW has to say so.
    ///
    /// **A property, not a sentence.** The wording lives in `AssistWording`
    /// and has been rewritten three times; what must survive the next rewrite
    /// is the rule. The contract carries the word the sentence must contain,
    /// this runs it, and Windows can run the identical check.
    ///
    /// The rule is here because the two approval cards were asymmetric exactly
    /// where a misroute lands: the scheduled one names the whole moment, and
    /// this one named no time at all — so a teacher who asked for 6:30
    /// tomorrow, and was sent to an immediate deploy ten trials out of ten on
    /// the smaller assistant, read a card that was perfectly true and said
    /// nothing to contradict them (issue #168).
    @MainActor
    func testTheImmediateDeployCardSaysItIsImmediate() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("assistantConfirmation")
        let rule: [String: Any] = try XCTUnwrap(
            section["theImmediateDeployCardSaysItIsImmediate"] as? [String: Any]
        )
        XCTAssertNotNil(rule["why"] as? String, "a rule nobody explained is a rule that gets deleted")
        // ASSERTED, not read as a switch. Reading it as a guard would mean the
        // whole check could be turned off by flipping one word in a JSON file,
        // with a green suite either way — and a rule that can go quiet without
        // anybody deciding to turn it off is not a rule.
        XCTAssertEqual(rule["value"] as? Bool, true)

        // A WHOLE WORD, case-folded. `contains` would be satisfied by "knows",
        // "known" or "nowhere", so a sentence saying nothing about time could
        // keep this green.
        XCTAssertEqual(rule["mustContainIsAWholeWord"] as? Bool, true)
        let wanted: String = try XCTUnwrap(rule["mustContain"] as? String)
        var spoken: [String] = []
        for piece in AssistWording.deployApproval.lowercased()
            .split(whereSeparator: { character in return !character.isLetter }) {
            spoken.append(String(piece))
        }
        XCTAssertTrue(
            spoken.contains(wanted.lowercased()),
            "the immediate deploy card says nothing about when it happens: "
            + AssistWording.deployApproval
        )
    }

    /// The mirror of the rule above, for the QUESTION under a scheduled card
    /// (issue #184): it must not say the word the immediate card must say.
    ///
    /// "Shall I deploy?" was put under every approval card, including the one
    /// that had just named a moment tomorrow morning, and it reads as now.
    /// The word is read from the same contract rule rather than typed here,
    /// so the two cannot drift apart.
    @MainActor
    func testTheScheduledCardAsksItsOwnQuestion() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("assistantConfirmation")
        let rule: [String: Any] = try XCTUnwrap(
            section["theImmediateDeployCardSaysItIsImmediate"] as? [String: Any]
        )
        let immediateWord: String = try XCTUnwrap(rule["mustContain"] as? String).lowercased()

        XCTAssertEqual(
            AssistAgent.approvalQuestion(forToolNamed: "schedule_deploy"),
            AssistWording.scheduleQuestion
        )
        XCTAssertEqual(
            AssistAgent.approvalQuestion(forToolNamed: "deploy_section"),
            AssistWording.deployQuestion
        )
        XCTAssertEqual(
            AssistAgent.approvalQuestion(forToolNamed: "a_tool_nobody_has_written_yet"),
            AssistWording.deployQuestion,
            "Anything else that waits for approval gets the question that is safe for a deploy: now"
        )
        XCTAssertNotEqual(AssistWording.scheduleQuestion, AssistWording.deployQuestion)

        var spoken: [String] = []
        for piece in AssistWording.scheduleQuestion.lowercased()
            .split(whereSeparator: { character in return !character.isLetter }) {
            spoken.append(String(piece))
        }
        XCTAssertFalse(
            spoken.contains(immediateWord),
            "the scheduled card's question says it happens now: " + AssistWording.scheduleQuestion
        )
    }

    // MARK: - What a page is called

    /// Every case the contract lists, run against the real rule.
    ///
    /// The cases are the shapes a real course actually contains: a folder
    /// landing page with a title, one without, one whose title is the word
    /// that must never be shown, and two ordinary pages.
    @MainActor
    func testAPageIsNamedTheWayTheContractSays() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("pageNaming")
        let cases: [[String: Any]] = try XCTUnwrap(section["cases"] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty)

        let neverShown: String = try XCTUnwrap(section["neverShown"] as? String)

        for entry in cases {
            let file: String = try XCTUnwrap(entry["file"] as? String)
            let expected: String = try XCTUnwrap(entry["shown"] as? String)

            var pageText: String = "---\npublish: true\n---\n\nSome words.\n"
            if let declared = entry["frontmatterTitle"] as? String {
                pageText = "---\ntitle: \(declared)\npublish: true\n---\n\nSome words.\n"
            }

            let shown: String = AssistSectionGraph.displayName(
                forPageAt: URL(fileURLWithPath: "/courses/ADA1O/" + file), in: pageText
            )
            XCTAssertEqual(shown, expected, "\(file)")
            XCTAssertNotEqual(shown.lowercased(), neverShown.lowercased(),
                              "\(file) is shown to a teacher as “\(neverShown)”")
        }
    }

    /// The label may change; the IDENTITY may not. Wikilinks resolve by file
    /// name, so a page must still be findable by the name a teacher typed.
    @MainActor
    func testRenamingWhatIsShownDidNotChangeHowLinksResolve() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("pageNaming")
        let rule: [String: Any] = try XCTUnwrap(
            section["identityIsSeparateFromLabel"] as? [String: Any]
        )
        guard rule["value"] as? Bool == true else {
            return
        }
        let page: AssistSectionPage = AssistSectionPage(
            title: "index",
            displayTitle: "Portfolios",
            fileURL: URL(fileURLWithPath: "/courses/ADA1O/Portfolios/index.md"),
            relativePath: "courses/ADA1O/Portfolios/index.md",
            isSectionLocal: false,
            isVisibleToStudents: true,
            visibilityIsCertain: true,
            date: nil,
            linkedTitles: ["journal checklist"],
            classFolderNames: ["All Classes"],
            pathWithinSection: "Portfolios/index.md"
        )
        let graph: AssistSectionGraph = AssistSectionGraph(
            courseCode: "ADA1O", sectionNumber: 1, pages: [page]
        )
        XCTAssertNotNil(graph.page(titled: "index"),
                        "A link written [[index]] must still find the file called index")
        XCTAssertEqual(graph.page(titled: "index")?.displayTitle, "Portfolios")
    }

    // MARK: - Which assistant runs on this machine

    /// The three choices, their labels, and which of them name a rung.
    ///
    /// The list matters as much as the labels: dropping "Choose for me" and
    /// storing a resolved answer instead is the change that looks like a
    /// simplification and quietly freezes today's tier ladder into every
    /// teacher's preferences.
    @MainActor
    func testTheChoicesAreTheOnesTheContractLists() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("assistantModelChoice")
        let choices: [[String: Any]] = try XCTUnwrap(section["choices"] as? [[String: Any]])

        var keys: [String] = []
        for entry in choices {
            let key: String = try XCTUnwrap(entry["key"] as? String)
            keys.append(key)
            let choice: AssistModelChoice = try XCTUnwrap(
                AssistModelChoice(rawValue: key), "No choice called \(key)"
            )
            XCTAssertEqual(choice.label, entry["label"] as? String)
            XCTAssertEqual(choice.namedTier != nil, entry["namesATier"] as? Bool)
        }

        var known: [String] = []
        for choice in AssistModelChoice.allCases {
            known.append(choice.rawValue)
        }
        XCTAssertEqual(known.sorted(), keys.sorted())

        let fallback: String = try XCTUnwrap(section["defaultChoice"] as? String)
        XCTAssertEqual(AppSettings(store: TestDefaults.makeStore()).assistantModelChoice.rawValue, fallback)
    }

    /// "Choose for me" keeps meaning choose for me: it resolves differently on
    /// different machines rather than naming a rung.
    func testTheAutomaticChoiceResolvesAtThePointOfUse() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("assistantModelChoice")
        let rule: [String: Any] = try XCTUnwrap(section["automaticResolvesAtPointOfUse"] as? [String: Any])
        guard rule["value"] as? Bool == true else {
            return
        }
        XCTAssertNil(AssistModelChoice.automatic.namedTier)
        XCTAssertNotEqual(
            AssistModelChoice.automatic.resolved(for: SharedRulesContractTests.machine(gigabytes: 8)),
            AssistModelChoice.automatic.resolved(for: SharedRulesContractTests.machine(gigabytes: 48))
        )
    }

    /// The comfort line, the caution it produces, and the promise that the
    /// automatic choice can never trip it.
    func testTheCautionFollowsTheFractionInTheContract() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("assistantModelChoice")
        let fraction: [String: Any] = try XCTUnwrap(section["comfortFraction"] as? [String: Any])
        let denominator: Int64 = Int64(try XCTUnwrap(fraction["denominator"] as? Int))

        let small: AssistHardwareBudget = SharedRulesContractTests.machine(gigabytes: 8)
        XCTAssertEqual(small.comfortableResidentBytes, small.physicalMemoryBytes / denominator)

        let caution: String = try XCTUnwrap(AssistModelChoice.larger.caution(for: small))
        XCTAssertTrue(caution.contains(small.memoryDescription))
        XCTAssertTrue(caution.contains(AssistModelTier.large.memoryDescription))

        for gigabytes in [4, 8, 16, 32, 48, 128] as [Int64] {
            XCTAssertNil(
                AssistModelChoice.automatic.caution(for: SharedRulesContractTests.machine(gigabytes: gigabytes)),
                "\(gigabytes) GB: the automatic ladder picked something it then warned about"
            )
        }
    }

    /// Both costs, on both rungs, and no model named anywhere the panel can
    /// put a sentence on screen.
    @MainActor
    func testWhatThePanelSaysFollowsTheContract() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("assistantModelChoice")
        let guidance: [String: Any] = try XCTUnwrap(section["guidance"] as? [String: Any])

        for tier in AssistModelTier.allCases {
            if guidance["mustNameDownloadSize"] as? Bool == true {
                XCTAssertTrue(tier.sizeGuidance.contains(tier.downloadDescription), "\(tier)")
            }
            if guidance["mustNameMemoryWhileWorking"] as? Bool == true {
                XCTAssertTrue(tier.sizeGuidance.contains(tier.memoryDescription), "\(tier)")
            }
        }

        let naming: [String: Any] = try XCTUnwrap(section["namesNoModel"] as? [String: Any])
        guard naming["value"] as? Bool == true else {
            return
        }
        let jargon: [String] = try XCTUnwrap(naming["jargon"] as? [String])

        var shown: [String] = []
        for gigabytes in [8, 48] as [Int64] {
            let machine: AssistHardwareBudget = SharedRulesContractTests.machine(gigabytes: gigabytes)
            for choice in AssistModelChoice.allCases {
                shown.append(choice.label)
                shown.append(choice.detail(for: machine))
                if let caution = choice.caution(for: machine) {
                    shown.append(caution)
                }
            }
            let panel: AssistModelLibrary = AssistModelLibrary(
                budget: machine, settings: AppSettings(store: TestDefaults.makeStore())
            )
            shown.append(panel.whatHappensNext)
        }
        for tier in AssistModelTier.allCases {
            shown.append(tier.choiceLabel)
            shown.append(tier.sizeGuidance)
        }

        for sentence in shown {
            let lowered: String = sentence.lowercased()
            for word in jargon {
                XCTAssertFalse(lowered.contains(word), "\"\(sentence)\" says '\(word)' to a teacher")
            }
        }
    }

    /// Removing one: refused while an assistant is open, naming the section —
    /// and allowed for the rung currently chosen.
    @MainActor
    func testRemovingFollowsTheContract() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("assistantModelChoice")
        let removal: [String: Any] = try XCTUnwrap(section["removal"] as? [String: Any])

        let folder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("plantoir-contract-models-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        AssistModelStore.directoryOverride = folder
        AssistModelStores.reset()
        defer {
            AssistModelStores.reset()
            AssistModelStore.directoryOverride = nil
            try? FileManager.default.removeItem(at: folder)
        }

        let tier: AssistModelTier = .large
        let file: URL = folder.appendingPathComponent(tier.fileName)
        FileManager.default.createFile(atPath: file.path, contents: nil)
        let handle: FileHandle = try FileHandle(forWritingTo: file)
        try handle.truncate(atOffset: UInt64(tier.downloadBytes))
        try handle.close()

        let panel: AssistModelLibrary = AssistModelLibrary(
            budget: SharedRulesContractTests.machine(gigabytes: 48),
            settings: AppSettings(store: TestDefaults.makeStore())
        )

        if removal["refusedWhileAnyAssistantWindowIsOpen"] as? Bool == true {
            AssistActivity.begin(folderPath: "/tmp/contract", courseCode: "ICS3U", sectionNumber: 2)
            defer { AssistActivity.end(folderPath: "/tmp/contract", courseCode: "ICS3U", sectionNumber: 2) }
            XCTAssertFalse(panel.mayRemove(tier))
            if removal["messageNamesTheSectionToClose"] as? Bool == true {
                let reason: String = try XCTUnwrap(panel.reasonItCannotBeRemoved(tier))
                XCTAssertTrue(reason.contains("ICS3U"), reason)
                XCTAssertTrue(reason.contains("Section 2"), reason)
            }
        }

        // #987, D22: removing asks first, in the contract's words.
        if removal["asksFirst"] as? Bool == true {
            let words: [String: String] = try XCTUnwrap(removal["words"] as? [String: String])
            for each in [AssistModelTier.small, AssistModelTier.large] {
                let question: String = try XCTUnwrap(words["question"]).replacingOccurrences(of: "{assistant}", with: each.displayName)
                XCTAssertEqual(AssistModelLibrary.removeQuestion(for: each), question)
            }
            XCTAssertEqual(AssistModelLibrary.removeButton, words["removeButton"])
        }

        if removal["theCurrentlyChosenOneMayBeRemoved"] as? Bool == true {
            XCTAssertEqual(panel.chosenTier, tier, "This test only means something for the chosen rung")
            XCTAssertTrue(panel.mayRemove(tier))
            panel.remove(tier)
            XCTAssertFalse(panel.isDownloaded(tier))
        }
    }

    /// A machine of a given size, for the rules above.
    private static func machine(gigabytes: Int64) -> AssistHardwareBudget {
        return AssistHardwareBudget(
            physicalMemoryBytes: gigabytes * 1_073_741_824,
            coreCount: 8,
            performanceCoreCount: 4
        )
    }

    // MARK: - What the trail must record

    /// The standing requirement, as a gate rather than as a paragraph.
    ///
    /// This is the test that makes "every new or changed feature leaves a
    /// line" mean something. Adding an event to the contract turns the mac
    /// suite red until the mac records it; dropping one the app still emits
    /// turns it red the other way. A prose rule in a handoff document gets
    /// read once; this gets read every run.
    func testTheTrailRecordsEveryEventTheContractRequires() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("activityTrail")
        let required: [[String: Any]] = try XCTUnwrap(section["mustRecord"] as? [[String: Any]])

        var wanted: [String] = []
        for entry in required {
            let event: String = try XCTUnwrap(entry["event"] as? String)
            // An event nobody explained is an event nobody can implement.
            XCTAssertNotNil(entry["carries"] as? String, "\(entry) has no 'carries'")
            XCTAssertNotNil(entry["why"] as? String, "\(entry) has no 'why'")

            if SharedRulesContractTests.macMustRecord(entry) {
                wanted.append(event)
            }
        }
        wanted.sort()

        var recorded: [String] = ActivityTrail.eventKeys
        recorded.sort()

        XCTAssertEqual(
            recorded, wanted,
            "The trail and the contract disagree. Add the event to ActivityTrail.Event, "
            + "or to contracts/shared-rules.json, whichever is behind."
        )
    }

    /// Whether a `mustRecord` entry is one the MAC has to record.
    ///
    /// `appliesOn` names the platforms an event belongs to; an entry without
    /// it belongs to both.
    ///
    /// **Honouring it is not a loosening**, and that is the part worth
    /// keeping. The assertion in the test above is still EQUALITY, so an event
    /// this app records and the contract does not still fails, and so does a
    /// both-platform event the app has forgotten. All this does is stop one
    /// platform's event reddening the other's suite forever.
    ///
    /// Windows added the same filter to its twin first, and its reason is the
    /// one that matters: the mac's own `built site moved out of the working
    /// folder` is `appliesOn: ["mac"]`, and until Windows filtered it, it held
    /// the WINDOWS suite red no matter what was implemented there — and a test
    /// that cannot go green stops being read. The mac met the mirror image on
    /// 2026-09-07, the day Windows proposed its first windows-only event.
    ///
    /// Windows-only entries come and go — `section restored` and `remembered
    /// timetable set aside` (#377) each dropped their `appliesOn` when the mac
    /// adopted them — so `SectionRestoredTrailTests` exercises this with
    /// entries of its own rather than depending on whichever ones the
    /// contract holds today. (Windows' filter is exercised by the data too,
    /// because the mac-only `built site moved out of the working folder`
    /// remains.)
    ///
    /// **Anything it cannot READ as a platform list means "both".** Not just a
    /// value of the wrong type: an EMPTY list, or one naming no platform this
    /// knows — `["macos"]`, `["Mac"]`, a typo like `["windwos"]` — would
    /// otherwise excuse the event from both suites at once, silently, which is
    /// the exact failure the list exists to prevent. Erring towards "required"
    /// makes a typo show up as a red suite naming the event, which is a
    /// five-minute fix; erring the other way makes it disappear, which is
    /// nobody's five minutes because nobody finds out.
    static func macMustRecord(_ entry: [String: Any]) -> Bool {
        guard let platforms = entry["appliesOn"] as? [String] else {
            return true
        }
        var namesAPlatformThisKnows: Bool = false
        for platform in platforms {
            if platform == "mac" || platform == "windows" {
                namesAPlatformThisKnows = true
            }
        }
        if !namesAPlatformThisKnows {
            return true
        }
        return platforms.contains("mac")
    }

    /// The teacher's own words are behind a fixed prefix so a report can drop
    /// them without parsing anything — both apps must use the same one.
    func testThePromptMarkerIsTheOneInTheContract() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("activityTrail")
        let marker: [String: Any] = try XCTUnwrap(section["promptMarker"] as? [String: Any])
        XCTAssertEqual(marker["prefix"] as? String, AssistTurnRecord.promptMarker)
    }

    // MARK: - The dialog that asks what to send

    /// The question about the local AI assistant is only asked when there is
    /// something to ask about, and the note then says one of three things.
    func testTheReportDialogAsksAboutPromptsOnlyWhenTheContractSays() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("problemReportDialog")

        XCTAssertEqual(
            section["includePromptsLabel"] as? String,
            ProblemReportPresenter.includePromptsLabel
        )
        XCTAssertEqual(section["supportEmail"] as? String, ProblemReportBuilder.supportEmail)

        for testCase in try XCTUnwrap(section["askAboutPromptsWhen"] as? [[String: Any]]) {
            let hasPrompts: Bool = try XCTUnwrap(testCase["trailHasPromptLines"] as? Bool)
            let store: ProblemReportStore = try SharedRulesContractTests.storeWithTrail(
                includingAPrompt: hasPrompts
            )
            XCTAssertEqual(
                store.hasAssistantPrompts,
                try XCTUnwrap(testCase["expect"] as? String) == "ask",
                "prompt lines present: \(hasPrompts)"
            )
        }
    }

    /// Never used it, used it and kept it back, used it and sent it — three
    /// different things to be told.
    func testTheNoteSaysWhichOfTheThreeStatesApplies() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("problemReportDialog")
        let states: [[String: Any]] = try XCTUnwrap(section["promptStates"] as? [[String: Any]])
        XCTAssertEqual(states.count, 3)

        XCTAssertEqual(
            ProblemReportBuilder.promptState(hasAny: false, including: false), .none
        )
        XCTAssertEqual(
            ProblemReportBuilder.promptState(hasAny: false, including: true), .none
        )
        XCTAssertEqual(
            ProblemReportBuilder.promptState(hasAny: true, including: false), .excluded
        )
        XCTAssertEqual(
            ProblemReportBuilder.promptState(hasAny: true, including: true), .included
        )
    }

    /// A trail with, or without, a line carrying something the teacher typed.
    private static func storeWithTrail(includingAPrompt: Bool) throws -> ProblemReportStore {
        let folderURL: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("dialog-" + UUID().uuidString, isDirectory: true)
        try FileManager.default.createDirectory(at: folderURL, withIntermediateDirectories: true)
        TemporaryFolders.removeWhenThisTestEnds(folderURL)
        let store: ProblemReportStore = ProblemReportStore(folderURL: folderURL)
        store.appendActivityLine("2026-08-16 07:06:40 · started preview.sh COMP 1")
        if includingAPrompt {
            store.appendActivityLine(
                "2026-08-16 07:07:00 · COMP/1 · chose check_section(course, section)\n"
                + AssistTurnRecord.promptMarker + "What will students see?",
                keepingLineBreaks: true
            )
        }
        return store
    }

    // MARK: - Reading the trail back into a report (#301)

    /// One unreadable byte used to empty the whole trail. Every case writes
    /// the contract's bytes as they are, reads them back the way a report
    /// does, and compares line by line — so the readable part of a damaged
    /// line, its neighbours and the notes at the top are all held to it.
    func testProblemReportTrailCasesReadBackAsTheContractSays() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("problemReportTrail")
        let cases: [[String: Any]] = try XCTUnwrap(section["cases"] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty)

        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let input: String = try XCTUnwrap(testCase["input"] as? String)
            let includingPrompts: Bool = try XCTUnwrap(testCase["includingPrompts"] as? Bool)
            let expectedTokens: [String] = try XCTUnwrap(testCase["expectLines"] as? [String])
            let expectSomething: Bool = try XCTUnwrap(testCase["expectSomethingToReport"] as? Bool)

            let folderURL: URL = FileManager.default.temporaryDirectory
                .appendingPathComponent("trail-read-" + UUID().uuidString, isDirectory: true)
            try FileManager.default.createDirectory(at: folderURL, withIntermediateDirectories: true)
            defer { try? FileManager.default.removeItem(at: folderURL) }
            let bytes: [UInt8] = try SharedRulesContractTests.bytes(fromContractNotation: input)
            try Data(bytes).write(
                to: folderURL.appendingPathComponent(ProblemReportStore.activityFileName)
            )
            let store: ProblemReportStore = ProblemReportStore(folderURL: folderURL)

            var expectedLines: [String] = []
            for token in expectedTokens {
                expectedLines.append(try SharedRulesContractTests.trailLine(forContractToken: token))
            }
            let text: String = store.activityText(includingPrompts: includingPrompts)
            XCTAssertEqual(
                text.components(separatedBy: "\n"), expectedLines,
                "\(name): the trail read back differently"
            )
            XCTAssertEqual(store.hasAnythingToReport, expectSomething, "\(name)")
        }
    }

    /// The two sentences are the app's own, and they come in the order the
    /// contract fixes.
    func testProblemReportTrailSentencesAreTheApps() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("problemReportTrail")
        XCTAssertEqual(section["promptsLeftOutNote"] as? String, ProblemReportStore.promptsLeftOutNote)
        let template: String = try XCTUnwrap(section["unreadableCharactersNote"] as? String)
        for count in [1, 2, 17] {
            XCTAssertEqual(
                template.replacingOccurrences(of: "{count}", with: String(count)),
                ProblemReportStore.unreadableCharactersNote(lineCount: count)
            )
        }

        let order: [String] = try XCTUnwrap(section["noteOrder"] as? [String])
        XCTAssertEqual(order, ["promptsLeftOutNote", "unreadableCharactersNote"])
        let folderURL: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("trail-order-" + UUID().uuidString, isDirectory: true)
        try FileManager.default.createDirectory(at: folderURL, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: folderURL) }
        let bytes: [UInt8] = try SharedRulesContractTests.bytes(
            fromContractNotation: "chose\n" + AssistTurnRecord.promptMarker + "hi\nbad {C3}\n"
        )
        try Data(bytes).write(to: folderURL.appendingPathComponent(ProblemReportStore.activityFileName))
        let lines: [String] = ProblemReportStore(folderURL: folderURL)
            .activityText(includingPrompts: false)
            .components(separatedBy: "\n")
        var notesInOrder: [String] = []
        for key in order {
            if key == "promptsLeftOutNote" {
                notesInOrder.append(ProblemReportStore.promptsLeftOutNote)
            } else {
                notesInOrder.append(ProblemReportStore.unreadableCharactersNote(lineCount: 1))
            }
        }
        XCTAssertEqual(Array(lines.prefix(2)), notesInOrder)
    }

    /// Guards the parser the cases above lean on: were `{C3}` written as
    /// four characters, every "damaged" case would be a readable file and
    /// could only fail on its note.
    func testTheByteNotationIsReadAsTheContractDefinesIt() throws {
        XCTAssertEqual(
            try SharedRulesContractTests.bytes(fromContractNotation: "a{C3}b"),
            [0x61, 0xC3, 0x62]
        )
        XCTAssertEqual(
            try SharedRulesContractTests.bytes(fromContractNotation: "{80}{80}"),
            [0x80, 0x80]
        )
        XCTAssertEqual(
            try SharedRulesContractTests.bytes(fromContractNotation: "caf\u{E9} · ok"),
            Array("caf\u{E9} · ok".utf8)
        )
    }

    /// `{XX}` is one raw byte; everything else is the UTF-8 of its text.
    /// `problemReportTrail.byteNotation`.
    private static func bytes(fromContractNotation notation: String) throws -> [UInt8] {
        var result: [UInt8] = []
        let characters: [Character] = Array(notation)
        var index: Int = 0
        while index < characters.count {
            let character: Character = characters[index]
            if character == "{" && index + 3 < characters.count && characters[index + 3] == "}" {
                let hexDigits: String = String(characters[index + 1]) + String(characters[index + 2])
                let value: UInt8 = try XCTUnwrap(
                    UInt8(hexDigits, radix: 16), "not a byte in the contract's notation: {\(hexDigits)}"
                )
                result.append(value)
                index += 4
                continue
            }
            for byte in String(character).utf8 {
                result.append(byte)
            }
            index += 1
        }
        return result
    }

    /// Turns an `expectLines` entry into the line the app should write:
    /// `{promptsLeftOutNote}` and `{unreadableCharactersNote:N}` stand for the
    /// app's sentences, anything else is the line itself.
    private static func trailLine(forContractToken token: String) throws -> String {
        if token == "{promptsLeftOutNote}" {
            return ProblemReportStore.promptsLeftOutNote
        }
        let prefix: String = "{unreadableCharactersNote:"
        if token.hasPrefix(prefix) && token.hasSuffix("}") {
            let digits: String = String(token.dropFirst(prefix.count).dropLast())
            let count: Int = try XCTUnwrap(Int(digits), "not a count: \(token)")
            return ProblemReportStore.unreadableCharactersNote(lineCount: count)
        }
        return token
    }

    // MARK: - The New Course wizard's words

    /// The button a teacher presses to make a course says what the contract says.
    ///
    /// AUTHORED rather than generated, deliberately. Were this key written by
    /// `--write-contracts`, changing the button would rewrite the contract to
    /// match it and this test could never fail — which is the difference
    /// `AppRulesContract` draws between a readout and an expectation, and the
    /// reason this one is written by hand.
    func testTheWizardsCreateButtonIsTheOneInTheContract() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("wizard")

        XCTAssertEqual(
            WizardWording.createCourseButton,
            section["createCourseButton"] as? String,
            "The wizard's affirmative button and contracts/shared-rules.json → wizard "
            + "disagree. Both apps show this button and have said the same word since "
            + "the wizard existed; change it in the contract and in both apps, or not "
            + "at all."
        )
    }

    /// What a teacher is told when the course will start with nothing in it.
    ///
    /// One sentence for two situations — no content and no skeleton for the
    /// code, or a skeleton the teacher has turned down — because they are one
    /// situation for a teacher. Windows has said it in both places since
    /// 2026-09-07; the mac since 2026-09-18 (issue #77).
    func testTheEmptyCourseNoteIsTheOneInTheContract() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("wizard")

        XCTAssertEqual(
            WizardWording.noExampleContentNote,
            section["noExampleContentNote"] as? String,
            "The wizard's empty-course note and contracts/shared-rules.json → wizard "
            + "disagree. Both apps show this sentence, in both of the situations "
            + "wizard.whenTheNoteIsShown names; change it in the contract and in both "
            + "apps, or not at all."
        )
    }

    /// The third situation, and the sentences around the skeleton toggle.
    ///
    /// All authored, all shown by both apps, and every one of them either
    /// new on 2026-09-21 or reworded by it (issue #248) — which is exactly
    /// when a sentence is most likely to drift, since Windows will copy
    /// them from here rather than from the Swift.
    func testTheStartingContentSentencesAreTheOnesInTheContract() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("wizard")

        XCTAssertEqual(
            WizardWording.noStartingContentNote,
            section["noStartingContentNote"] as? String,
            "What a teacher reads after declining ready-made pages AND the skeleton. It is a "
            + "second sentence rather than a reword of noExampleContentNote, whose first "
            + "clause is false for a code that HAS ready-made pages — see "
            + "wizard.whenTheNoteIsShown, situation 3."
        )
        XCTAssertEqual(
            WizardWording.skeletonToggleLabelTemplate,
            section["skeletonToggleLabel"] as? String,
            "The skeleton toggle's own label. {article} and {subject} are filled as "
            + "wizard.skeletonToggleLabelSubject says (#336)."
        )
        XCTAssertEqual(
            WizardWording.skeletonToggleLabelForAGeneralSkeleton,
            section["skeletonToggleLabelForAGeneralSkeleton"] as? String,
            "The label for the GENERAL family, whose own label is \"This Course\" and which "
            + "the template renders as \"Start from a this course skeleton\"."
        )
        XCTAssertEqual(
            WizardWording.skeletonToggleCaption,
            section["skeletonToggleCaption"] as? String,
            "The caption for a code with no ready-made pages — unchanged wording, pinned for "
            + "the first time so that the variant beside it cannot drift away from it."
        )
        XCTAssertEqual(
            WizardWording.skeletonToggleCaptionWhenExampleContentIsDeclined,
            section["skeletonToggleCaptionWhenExampleContentIsDeclined"] as? String,
            "The caption for a code whose ready-made pages were just declined, where the one "
            + "above opens by saying there is no ready-made course for the code."
        )
        XCTAssertEqual(
            WizardWording.structureFromExampleNote,
            section["structureFromExampleNote"] as? String,
            "What stands in for the structure editor while the example content chooses the "
            + "folders. Its second sentence moved with issue #248: turning pre-populating off "
            + "now leaves the SUBJECT's lists on screen, not the factory ones."
        )
    }

    /// The general family really is the one the label is written for, and
    /// the template really does render the sentence that reads as a typo.
    ///
    /// Without this the two keys above could both be right while nothing
    /// chose between them — and the case that matters is a real course
    /// code, not only a club: MCMPR11's prefix is in no map entry, so the
    /// one British Columbia code with ready-made pages falls to `general`.
    func testTheGeneralFamilyGetsTheLabelWrittenForIt() throws {
        let general: SkeletonCatalog.Family = try XCTUnwrap(
            SkeletonCatalog.family(forCode: "MCMPR11")
        )
        XCTAssertEqual(general.name, SkeletonCatalog.generalFamilyName)
        XCTAssertEqual(
            WizardWording.skeletonToggleLabel(
                forFamilyNamed: general.name, label: general.label
            ),
            WizardWording.skeletonToggleLabelForAGeneralSkeleton
        )

        let drama: SkeletonCatalog.Family = try XCTUnwrap(SkeletonCatalog.family(forCode: "ADA1O"))
        XCTAssertEqual(
            WizardWording.skeletonToggleLabel(forFamilyNamed: drama.name, label: drama.label),
            "Start from a drama skeleton",
            "Every other family reads its own subject back, lowercased."
        )
    }

    /// The toggle label for the families it used to get wrong (#336), and
    /// four it already got right, each resolved through the real catalog.
    ///
    /// The lists the rule is built from are pinned too, so a word added on
    /// one side is a red line on this one rather than a label that differs
    /// between the two apps for one family nobody tried.
    func testTheSkeletonToggleLabelReadsEachFamilyAsTheContractSays() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("wizard")
        let rule: [String: Any] = try XCTUnwrap(section["skeletonToggleLabelSubject"] as? [String: Any])
        XCTAssertEqual(
            WizardWording.skeletonToggleProperNouns,
            rule["properNouns"] as? [String],
            "The words that keep their capitals."
        )
        let article: [String: Any] = try XCTUnwrap(rule["article"] as? [String: Any])
        XCTAssertEqual(
            WizardWording.consonantSoundVowelStarts,
            article["consonantSoundVowelStarts"] as? [String]
        )
        XCTAssertEqual(
            WizardWording.vowelSoundConsonantStarts,
            article["vowelSoundConsonantStarts"] as? [String]
        )

        let cases: [[String: Any]] = try XCTUnwrap(rule["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 16, "Twelve families #336 fixed, four controls.")
        for testCase in cases {
            let familyName: String = try XCTUnwrap(testCase["family"] as? String)
            let expected: String = try XCTUnwrap(testCase["expect"] as? String)
            let family: SkeletonCatalog.Family = try XCTUnwrap(
                SkeletonCatalog.family(named: familyName),
                "No skeleton family called \(familyName)"
            )
            XCTAssertEqual(
                WizardWording.skeletonToggleLabel(forFamilyNamed: family.name, label: family.label),
                expected,
                "The toggle label for \(familyName) (label \"\(family.label)\")."
            )
        }
    }

    /// The article rule on its own, for the words no family starts with
    /// today — the #328 review's point that a first-letter check says
    /// "an unit".
    func testTheArticleFollowsTheSoundNotTheLetter() {
        let expectations: [(word: String, article: String)] = [
            (word: "unit", article: "a"),
            (word: "European", article: "a"),
            (word: "one-page", article: "a"),
            (word: "hour", article: "an"),
            (word: "urban", article: "an"),
            (word: "English", article: "an"),
            (word: "history", article: "a"),
        ]
        for expectation in expectations {
            XCTAssertEqual(
                WizardWording.article(for: expectation.word),
                expectation.article,
                "The article in front of \(expectation.word)."
            )
        }
    }

    // MARK: - The skeleton toggle, in both directions

    /// The structure editor shows what will actually be created: the toggle
    /// adopts a subject's folders and gives them up again, list by list
    /// against what the adoption put there.
    ///
    /// Every case in `wizard.skeletonToggle`, played the way the contract's
    /// own `howToRunACase` says — each with its own fixture, so one case's
    /// adoption cannot answer another's.
    func testTheSkeletonToggleRestoresWhatTheContractSays() throws {
        let toggle: [String: Any] = try SharedRulesContractTests.skeletonToggleRules()
        let defaultCode: String = try XCTUnwrap(toggle["courseCode"] as? String)
        let otherCode: String = try XCTUnwrap(toggle["otherCourseCode"] as? String)
        let vocabulary: [String: Any] = try XCTUnwrap(toggle["lists"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(toggle["cases"] as? [[String: Any]])

        // The floor is the count as it stands, not a round number below it:
        // a floor four cases down lets four be deleted without a word, in a
        // check whose whole purpose is to notice that. Raise it with the list.
        XCTAssertGreaterThanOrEqual(
            cases.count, 17,
            "wizard.skeletonToggle has lost cases. The list is the acceptance list for both "
            + "apps; a case removed here is a behaviour neither suite checks any more."
        )

        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let given: [String: Any] = try XCTUnwrap(testCase["given"] as? [String: Any])
            let code: String = (given["courseCode"] as? String) ?? defaultCode
            let usesLCSTerminology: Bool = given["usesLCSTerminology"] as? Bool ?? false
            let family: SkeletonCatalog.Family = try XCTUnwrap(
                SkeletonCatalog.family(forCode: code), "No skeleton family for \(code)"
            )

            var lists: WizardStructure.Lists = try SharedRulesContractTests.lists(
                from: try XCTUnwrap(given["lists"] as? [String: Any]),
                family: family, vocabulary: vocabulary, caseName: name
            )
            var snapshot: WizardStructure.Lists? = (given["hasSnapshot"] as? Bool == true)
                ? WizardStructure.adopting(family)
                : nil
            // Where a new wizard opens, and what the guard in
            // adoptSkeletonStructure() reads when a code is typed.
            var skeletonIsWanted: Bool = true
            // Where the example-content toggle starts. ABSENT MEANS TRUE, as
            // the contract says: that is where a new wizard opens, and it
            // leaves every case written before 2026-09-21 meaning exactly
            // what it meant. Read with `as? Bool ?? true` rather than
            // unwrapped, so a case that says nothing about it still runs.
            var takesExampleContent: Bool = given["takesExampleContent"] as? Bool ?? true

            for step in try XCTUnwrap(testCase["steps"] as? [String]) {
                switch step {
                case "turnOn":
                    skeletonIsWanted = true
                    adopt(forCode: code, takingExampleContent: takesExampleContent,
                          into: &lists, snapshot: &snapshot)
                case "turnOff":
                    skeletonIsWanted = false
                    lists = WizardStructure.restoringDefaults(
                        in: lists, adopted: snapshot, usesLCSTerminology: usesLCSTerminology
                    )
                    snapshot = nil
                case "typeAnotherCode":
                    // What `adoptSkeletonStructure()` does on a change to the
                    // course code — nothing at all while the toggle is off.
                    if skeletonIsWanted {
                        adopt(forCode: otherCode, takingExampleContent: takesExampleContent,
                              into: &lists, snapshot: &snapshot)
                    }
                case "declineExampleContent":
                    // The teacher turns the ready-made pages down, which is
                    // what reveals the skeleton. Adopts for THIS course code,
                    // through the same guard: a teacher who declined the
                    // skeleton first must not be handed it back.
                    takesExampleContent = false
                    if skeletonIsWanted {
                        adopt(forCode: code, takingExampleContent: takesExampleContent,
                              into: &lists, snapshot: &snapshot)
                    }
                case "takeExampleContent":
                    // …and changes their mind, which retires the skeleton
                    // again and puts back what a teacher who never touched
                    // the toggle would have.
                    takesExampleContent = true
                    lists = WizardStructure.restoringDefaults(
                        in: lists, adopted: snapshot, usesLCSTerminology: usesLCSTerminology
                    )
                    snapshot = nil
                default:
                    XCTFail("\(name): unknown step \"\(step)\"")
                }
            }

            let expected: WizardStructure.Lists = try SharedRulesContractTests.lists(
                from: try XCTUnwrap(testCase["expect"] as? [String: Any]),
                family: family, vocabulary: vocabulary, caseName: name
            )
            XCTAssertEqual(lists, expected, "wizard.skeletonToggle → \(name)")

            // What the file says, where the case pins it — read out of the
            // PRODUCTION config writer rather than recomputed here.
            //
            // Recomputing `hasSkeleton(…) && skeletonIsWanted` in the runner
            // was this assertion's first shape, and it pinned the RULE while
            // leaving the wiring free: deleting the predicate from
            // `buildConfigurationDictionary` left the case green, which is
            // exactly the gap between "the rule is right" and "the file the
            // Create button writes is right". The wizard is built through the
            // initialiser with the state the steps left behind — the one seam
            // that works, since `@State` never takes on a view that is not on
            // screen (`WizardStructure.swift`).
            let expectedUseSkeleton: Bool? = testCase["expectSavedUseSkeleton"] as? Bool
            // Absent means "not asserted", exactly as the contract says —
            // most cases are about the five lists and say nothing about
            // the curriculum.
            let expectedCurriculumPages: Bool? = testCase["expectSavedIncludeCurriculumPages"] as? Bool
            if expectedUseSkeleton != nil || expectedCurriculumPages != nil {
                let wizard: NewCourseWizardView = NewCourseWizardView(
                    courseCode: code,
                    prepopulatesExampleContent: takesExampleContent,
                    startsFromSkeleton: skeletonIsWanted,
                    sharedFolders: lists.sharedFolders,
                    sharedFiles: lists.sharedFiles,
                    perSectionFolders: lists.perSectionFolders,
                    perSectionFiles: lists.perSectionFiles,
                    gradedFolders: lists.gradedFolders
                )
                let configuration: [String: Any] = wizard.buildConfigurationDictionary(
                    code: code, name: "Contract Case"
                )
                if let expectedUseSkeleton {
                    XCTAssertEqual(
                        configuration["use_skeleton"] as? Bool, expectedUseSkeleton,
                        "wizard.skeletonToggle → \(name): use_skeleton in course_config.json"
                    )
                }
                if let expectedCurriculumPages {
                    XCTAssertEqual(
                        configuration["include_curriculum_pages"] as? Bool,
                        expectedCurriculumPages,
                        "wizard.skeletonToggle → \(name): include_curriculum_pages in "
                        + "course_config.json"
                    )
                }
            }
        }
    }

    /// The contract's own copy of the factory lists is the app's copy.
    ///
    /// Without this the vocabulary the cases are written in could drift away
    /// from the thing it names, and every case would keep passing against a
    /// contract that no longer describes the product. Windows owes the same
    /// assertion against its own `WizardDefaults`.
    func testTheSkeletonTogglesVocabularyIsTheAppsOwnDefaults() throws {
        let toggle: [String: Any] = try SharedRulesContractTests.skeletonToggleRules()
        let vocabulary: [String: Any] = try XCTUnwrap(toggle["lists"] as? [String: Any])
        let factory: [String: Any] = try XCTUnwrap(vocabulary["factory"] as? [String: Any])
        let lcs: [String: Any] = try XCTUnwrap(vocabulary["lcs"] as? [String: Any])

        XCTAssertEqual(factory["sharedFolders"] as? [String], WizardDefaults.sharedFolders)
        XCTAssertEqual(factory["sharedFiles"] as? [String], WizardDefaults.sharedFiles)
        XCTAssertEqual(factory["perSectionFolders"] as? [String], WizardDefaults.perSectionFolders)
        XCTAssertEqual(factory["perSectionFiles"] as? [String], WizardDefaults.perSectionFiles)
        XCTAssertEqual(lcs["sharedFolders"] as? [String], WizardDefaults.lcsSharedFolders)
        XCTAssertEqual(lcs["sharedFiles"] as? [String], WizardDefaults.lcsSharedFiles)
        // BOTH per-section slots, not just the folders: the note says this set
        // carries two arrays rather than four, and an authored
        // `lcs.perSectionFiles` would otherwise sit here unread and unnoticed.
        XCTAssertNil(
            lcs["perSectionFolders"],
            "Neither per-section list has an LCS variant — the terminology switch rewrites only "
            + "the two shared ones, and a variant written here would be a rule the apps do not have."
        )
        XCTAssertNil(lcs["perSectionFiles"], "Same rule, the other per-section list.")
    }

    // MARK: - What a teacher reads on the Marks control

    /// The Marks tick list's title and its caption are the contract's, word
    /// for word. Pinned because they are sentences a teacher reads, and
    /// because the two apps worded them differently from the day the control
    /// was built with nothing to catch it — `gradedFolders.wording`, proposed
    /// from Windows 2026-09-08 and adopted here 2026-09-09 (issue #71).
    func testTheMarksWordingIsTheContractsOwn() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("gradedFolders")
        let wording: [String: Any] = try XCTUnwrap(section["wording"] as? [String: Any])

        XCTAssertEqual(
            GradedFolderWording.listTitle,
            wording["listTitle"] as? String,
            "The Marks list's title and contracts/shared-rules.json → gradedFolders.wording "
            + "disagree. Four surfaces show this title — Course Settings and the New Course "
            + "wizard, on both platforms — so change it in the contract and in both apps, or "
            + "not at all."
        )
        XCTAssertEqual(
            GradedFolderWording.caption,
            wording["caption"] as? String,
            "The Marks list's caption and contracts/shared-rules.json → gradedFolders.wording "
            + "disagree. Same four surfaces, same rule."
        )
    }

    /// The caption names only actions this control actually offers.
    ///
    /// It is a tick list: `MembershipToggleListView` draws check boxes and has
    /// no Add button, so a teacher told to "add Tests" is being pointed at a
    /// control that cannot do it — and "remove what you don't" invites the one
    /// action the product refuses outright, unticking the last graded folder
    /// while the coverage map is on (`SpecialNames.lastGradedFolderBlocked`).
    /// **Both verbs were the mac's own wording until this test existed**,
    /// which is why the correction is asserted rather than left to review.
    ///
    /// Whole words, and that matters twice over: a plain "does not contain
    /// add" lets through "adding" and a sentence-initial "Add", while the
    /// obvious tightening — anything starting "add" — matches "ADDRESSES it",
    /// which this caption legitimately contains. Windows' half of this
    /// (`TheMarksCaptionNamesOnlyActionsThisControlOffers`) records the same
    /// two failed alternatives.
    func testTheMarksCaptionNamesOnlyActionsThisControlOffers() {
        let caption: String = GradedFolderWording.caption

        XCTAssertTrue(
            SharedRulesContractTests.caption(caption, containsWord: "tick"),
            "The Marks caption stopped telling a teacher to tick anything."
        )

        var verbsFound: [String] = []
        // Eight forms where Windows' half of this test bans six: "anything
        // you added" is the same wrong promise in the past tense, and nothing
        // in this caption legitimately says either word. Windows could match
        // it and nothing breaks if it does not — this is code on each side
        // rather than contract data, so the two lists may differ.
        for verb in ["add", "adds", "adding", "added", "remove", "removes", "removing", "removed"] {
            if SharedRulesContractTests.caption(caption, containsWord: verb) {
                verbsFound.append(verb)
            }
        }
        XCTAssertEqual(
            verbsFound, [],
            "The Marks caption names an action this control does not offer: "
            + "\(verbsFound). It is a tick list with no Add button, and unticking the "
            + "last graded folder while the coverage map is on is refused outright."
        )
    }

    /// Both surfaces draw these sentences from the one constant, and no third
    /// copy exists.
    ///
    /// A contract test alone cannot see this: `GradedFolderWording` could
    /// match the contract perfectly while a view quietly went on rendering a
    /// literal of its own, which is the state this whole issue was fixing.
    /// The scan is the shape `ActivityTrailWiringTests` uses — and reuses its
    /// scanner rather than growing a second one.
    func testBothSurfacesDrawTheMarksWordingFromOneHome() throws {
        let productFolderURL: URL = ActivityTrailWiringTests.productSourceFolderURL()
        let viewFileNames: [String] = ["CourseSettingsView.swift", "NewCourseWizardView.swift"]

        for fileName in viewFileNames {
            let fileURL: URL = try XCTUnwrap(
                SharedRulesContractTests.fileNamed(fileName, under: productFolderURL),
                "\(fileName) was not found where this test expects it, so the checks below would pass vacuously."
            )
            let contents: String = try String(contentsOf: fileURL, encoding: .utf8)
            // Outside comments, so a doc note NAMING the constant cannot stand
            // in for a view that actually draws from it.
            XCTAssertTrue(
                SharedRulesContractTests.source(contents, uses: "GradedFolderWording.listTitle"),
                "\(fileName) no longer takes the Marks list's title from GradedFolderWording, so it can drift from the contract without a test noticing."
            )
            XCTAssertTrue(
                SharedRulesContractTests.source(contents, uses: "GradedFolderWording.caption"),
                "\(fileName) no longer takes the Marks caption from GradedFolderWording, so it can drift from the contract without a test noticing."
            )
        }

        // A fragment rather than the whole sentence: a second copy written as
        // concatenated pieces across lines — which is exactly how the near-twin
        // at SpecialFoldersHelpView is written — would slip past a
        // whole-sentence search. Taken from the constant, never retyped, so the
        // needle cannot drift from what the app shows.
        //
        // Honest about its reach: this is a PASTE-BACK guard, not an
        // adversarial one. The needle is the caption's first 24 characters, so
        // a copy split before that point, and any paraphrase, evades it — the
        // reference checks above are what catch a view that stops using the
        // constant at all.
        let captionOpening: String = String(GradedFolderWording.caption.prefix(24))
        var filesWithACopy: [String] = []
        for fileURL in ActivityTrailWiringTests.swiftFiles(under: productFolderURL) {
            if fileURL.lastPathComponent == "GradedFolderWording.swift" {
                continue
            }
            let contents: String = try String(contentsOf: fileURL, encoding: .utf8)
            for line in contents.components(separatedBy: "\n") {
                let trimmedLine: String = line.trimmingCharacters(in: .whitespaces)
                if trimmedLine.hasPrefix("//") {
                    continue
                }
                if trimmedLine.contains(captionOpening) || trimmedLine.contains(GradedFolderWording.listTitle) {
                    filesWithACopy.append(fileURL.lastPathComponent)
                    break
                }
            }
        }
        XCTAssertEqual(
            filesWithACopy, [],
            "These files carry their own copy of a Marks sentence: \(filesWithACopy). "
            + "There is one home for both of them, GradedFolderWording, because four "
            + "literals on two surfaces is the state issue #71 fixed."
        )
    }

    /// The caption is drawn BELOW its list, which the contract requires by
    /// name (`gradedFolders.wording.rule`): it says "a page in one of these",
    /// and above the list "these" follows the section header "Marks" and
    /// refers to nothing. Windows drew it above until 2026-09-08 and moved.
    ///
    /// Source order IS stacking order inside the `Section` and `VStack` these
    /// two live in, so this reads it there. **A hosted-view geometry check was
    /// rejected**: `Form` and `Section` render lazily on macOS, so a walk of
    /// the view tree would have to fight the layout for an answer source order
    /// already gives — Windows asserts real UI-Automation tree order in
    /// `CourseSettingsCaptionUiTests.TheMarksCaptionIsOnScreenBelowItsList`,
    /// which it can because its list is built into a panel eagerly.
    ///
    /// **What this reaches**: the FIRST non-comment mention of each constant in
    /// the file, not the pair inside that one `Section`. Exact while each view
    /// references each constant once, which both do today — but a view that
    /// gained an earlier mention of `listTitle` that draws nothing (a stored
    /// property, a `.help(…)`) could pass this with the caption above its list.
    func testTheMarksCaptionIsDrawnBelowItsList() throws {
        let productFolderURL: URL = ActivityTrailWiringTests.productSourceFolderURL()

        for fileName in ["CourseSettingsView.swift", "NewCourseWizardView.swift"] {
            let fileURL: URL = try XCTUnwrap(
                SharedRulesContractTests.fileNamed(fileName, under: productFolderURL),
                "\(fileName) was not found where this test expects it."
            )
            let lines: [String] = try String(contentsOf: fileURL, encoding: .utf8)
                .components(separatedBy: "\n")

            var titleLine: Int = -1
            var captionLine: Int = -1
            var lineNumber: Int = 0
            for line in lines {
                // Comments skipped, as ActivityTrailWiringTests does: a note
                // ABOVE the list that happens to name the caption constant
                // would otherwise read as the caption itself being drawn there.
                if line.trimmingCharacters(in: .whitespaces).hasPrefix("//") {
                    lineNumber += 1
                    continue
                }
                if titleLine < 0 && line.contains("GradedFolderWording.listTitle") {
                    titleLine = lineNumber
                }
                if captionLine < 0 && line.contains("GradedFolderWording.caption") {
                    captionLine = lineNumber
                }
                lineNumber += 1
            }

            XCTAssertGreaterThan(titleLine, -1, "\(fileName) does not draw the Marks list.")
            // Answered here and not left to the comparison below: a missing
            // caption makes captionLine -1, which loses to any title line, so
            // the comparison would report a caption drawn ABOVE its list when
            // there is no caption at all. Measured — it said exactly that.
            if captionLine < 0 {
                XCTFail("\(fileName) does not draw the Marks caption at all.")
                continue
            }
            XCTAssertGreaterThan(
                captionLine, titleLine,
                "\(fileName) draws the Marks caption ABOVE its list. The caption says "
                + "\"a page in one of these\", which points at the list; above it, "
                + "\"these\" refers to the section header and to nothing else. "
                + "contracts/shared-rules.json → gradedFolders.wording.rule requires it below."
            )
        }
    }

    // MARK: - The working-folder path bar

    /// Only the crumb LIST is testable here — the gestures and the menu live
    /// in a view. The contract carries all four so Windows has the whole
    /// picture; this pins the half a test can reach.
    func testThePathBarListsEveryAncestor() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("workingFolderPathBar")
        let ancestors: [String: Any] = try XCTUnwrap(section["ancestorPaths"] as? [String: Any])

        for testCase in try XCTUnwrap(ancestors["cases"] as? [[String: Any]]) {
            let path: String = try XCTUnwrap(testCase["path"] as? String)
            XCTAssertEqual(
                FinderPathBarView.ancestorPaths(for: URL(fileURLWithPath: path)),
                try XCTUnwrap(testCase["expect"] as? [String]), path
            )
        }

        // And the two actions really are two different things, which is the
        // part Windows is missing — one reveals, one opens.
        let actions: [[String: Any]] = try XCTUnwrap(section["actions"] as? [[String: Any]])
        var named: [String] = []
        for action in actions {
            named.append(try XCTUnwrap(action["action"] as? String))
        }
        XCTAssertTrue(named.contains("reveal"), "\(named)")
        XCTAssertTrue(named.contains("open"), "\(named)")
    }

    // MARK: - What counts as a curriculum expectation

    func testCurriculumPagesAreRecognisedAsTheContractSays() throws {
        let rules: [String: Any] = try SharedRulesContractTests.section("curriculumRules")
        let root: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("curriculum-\(UUID().uuidString)")
        defer { try? FileManager.default.removeItem(at: root) }
        let course: Course = try makeCourse(in: root, target: nil, folderPath: root.path,
                                            hasDeployedBefore: true)

        // Each case is asked twice: at the top of the course and inside
        // `section1/`, since a page may be in either and the contract allows
        // a harness to put it in either. `curriculumFolders` is the course's
        // declared list (#614), set in memory, the way the course would have
        // read it from `curriculum_folders`; absent means none declared.
        let pages: [String: Any] = try XCTUnwrap(rules["isCurriculumPage"] as? [String: Any])
        for testCase in try XCTUnwrap(pages["cases"] as? [[String: Any]]) {
            let path: String = try XCTUnwrap(testCase["path"] as? String)
            let expected: Bool? = testCase["expect"] as? Bool
            var declared: [String] = []
            if let field = testCase["curriculumFolders"] {
                declared = try XCTUnwrap(field as? [String], "curriculumFolders is a list of names: \(path)")
            }
            course.configuration.curriculumFolders = declared
            XCTAssertEqual(course.configuration.curriculumFolders, declared, path)

            let inTheSection: URL = course.directoryURL.appendingPathComponent("section1").appendingPathComponent(path)
            let atTheTop: URL = course.directoryURL.appendingPathComponent(path)
            XCTAssertEqual(
                AssistCurriculumMentions.isCurriculum(pageAt: inTheSection, in: course),
                expected, "section1/\(path) declaring \(declared)"
            )
            XCTAssertEqual(
                AssistCurriculumMentions.isCurriculum(pageAt: atTheTop, in: course),
                expected, "\(path) declaring \(declared)"
            )
        }
        course.configuration.curriculumFolders = []

        let codes: [String: Any] = try XCTUnwrap(rules["isExpectationCode"] as? [String: Any])
        for testCase in try XCTUnwrap(codes["cases"] as? [[String: Any]]) {
            let code: String = try XCTUnwrap(testCase["code"] as? String)
            XCTAssertEqual(
                AssistCurriculumMentions.isExpectationCode(code), testCase["expect"] as? Bool, code
            )
        }

        let wording: [String: Any] = try XCTUnwrap(rules["expectationWording"] as? [String: Any])
        for testCase in try XCTUnwrap(wording["cases"] as? [[String: Any]]) {
            let body: String = try XCTUnwrap(testCase["body"] as? String)
            let page: String = """
            ---
            title: B2.1
            ---

            \(body)
            """
            XCTAssertEqual(
                AssistCurriculumMentions.wording(in: page),
                try XCTUnwrap(testCase["expect"] as? String), body
            )
        }
    }

    // MARK: - Special names and folder protections

    /// The record of platform-worded sentences is COMPLETE, not a snapshot.
    ///
    /// `platformWording.keys` names every `specialNames` sentence containing the
    /// mac's platform word, so the other platform's suite can substitute its own
    /// word rather than assert the mac's.
    ///
    /// It pins the RECORD, not the behaviour, and the difference is worth
    /// stating: nothing on Windows reads `keys` today — its two tests name the
    /// sentences one at a time — so a fourth sentence fails HERE and still
    /// leaves a Windows test to be written by hand. What this buys is that the
    /// list cannot silently fall behind the contract it describes.
    ///
    /// The provenance, because two passes at the surrounding note got it wrong
    /// in opposite directions: issue #102 named two of the three, the mac's own
    /// log had all three from 2026-09-01 (GUI-IMPROVEMENTS.md rows 388-389),
    /// and Windows began substituting on the third on 2026-09-07. The list was
    /// never wrong; one issue body was.
    func testPlatformWordedKeysAreComplete() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("specialNames")
        let platformWording: [String: Any] = try XCTUnwrap(section["platformWording"] as? [String: Any])
        let macWord: String = try XCTUnwrap(platformWording["mac"] as? String)

        var found: [String] = []
        collectKeyPaths(saying: macWord, in: section, prefix: "", into: &found)
        found.sort()

        var recorded: [String] = try XCTUnwrap(platformWording["keys"] as? [String])
        recorded.sort()

        // Both empty is the one way this passes having checked nothing: an
        // emptied `mac` matches nothing, and an emptied `keys` expects nothing.
        // MilestoneContractTests guards its mirror of this the same way.
        XCTAssertFalse(
            found.isEmpty,
            "No specialNames sentence contains the platform word \"\(macWord)\", so this "
            + "test would pass against an empty record. Either the word changed or "
            + "platformWording.mac is wrong."
        )

        XCTAssertEqual(
            found,
            recorded,
            "The specialNames sentences containing \"\(macWord)\" are not the ones "
            + "platformWording.keys names. Add the new sentence to that list — and note "
            + "that doing so does not give it a Windows test, which still has to be "
            + "written by hand, because nothing over there reads this list yet."
        )
    }

    /// Every dotted key path under `node` whose string value contains `phrase`.
    ///
    /// `platformWording` itself is skipped: it QUOTES the platform word as its
    /// own `mac` value and in its explanation, so walking it would make the
    /// list contain itself and the test would pass by accident.
    ///
    /// ARRAYS are walked too. No array under `specialNames` carries a
    /// platform-worded sentence today, but this contract's established shape
    /// puts teacher sentences inside arrays of cases — `renameFolder`
    /// .`linkRewriting`.`cases` and `curriculumFoldersResolution`.`cases` are
    /// both here already — so a fourth sentence added as a case would otherwise
    /// be invisible to a test whose whole purpose is to notice a fourth
    /// sentence.
    private func collectKeyPaths(
        saying phrase: String,
        in node: [String: Any],
        prefix: String,
        into found: inout [String]
    ) {
        for (key, value) in node {
            if prefix.isEmpty && key == "platformWording" {
                continue
            }
            let path: String = prefix.isEmpty ? key : "\(prefix).\(key)"
            collectKeyPaths(saying: phrase, inValue: value, path: path, into: &found)
        }
    }

    /// One value of any shape, on the way to the strings inside it.
    private func collectKeyPaths(
        saying phrase: String,
        inValue value: Any,
        path: String,
        into found: inout [String]
    ) {
        if let text = value as? String {
            if text.contains(phrase) {
                found.append(path)
            }
        } else if let child = value as? [String: Any] {
            collectKeyPaths(saying: phrase, in: child, prefix: path, into: &found)
        } else if let items = value as? [Any] {
            var index: Int = 0
            for item in items {
                collectKeyPaths(saying: phrase, inValue: item, path: "\(path)[\(index)]", into: &found)
                index += 1
            }
        }
    }

    // MARK: - The machine's name (#418, #410)

    /// The mac's word for the machine is the contract's, so a sentence written
    /// with `{machine}` comes out the same here as it is written there.
    func testTheMachineWordIsTheContracts() throws {
        let machine: [String: Any] = try MachineWordContract.machineRecord()
        XCTAssertEqual(MachineWord.placeholder, machine["placeholder"] as? String)
        XCTAssertEqual(MachineWord.onThisPlatform, machine["mac"] as? String)
        XCTAssertEqual(MachineWord.filling("on this {machine}"), "on this Mac")
    }

    /// `machine.usedIn` names EVERY string in `contracts/` that carries the
    /// placeholder, and nothing else — both ways, so a sentence that gains
    /// `{machine}` without being recorded, or a record left behind after a
    /// sentence lost it, is red. Windows drives its fill off this list, so a
    /// sentence missing from it would reach a Windows teacher as "{machine}".
    func testEveryMachinePlaceholderIsRecorded() throws {
        let machine: [String: Any] = try MachineWordContract.machineRecord()
        let placeholder: String = try XCTUnwrap(machine["placeholder"] as? String)
        var recorded: [String] = try XCTUnwrap(machine["usedIn"] as? [String])
        recorded.sort()

        let contractsURL: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts")
        let fileNames: [String] = try FileManager.default.contentsOfDirectory(atPath: contractsURL.path)
        var found: [String] = []
        var filesRead: Int = 0
        for fileName in fileNames.sorted() where fileName.hasSuffix(".json") {
            let data: Data = try Data(contentsOf: contractsURL.appendingPathComponent(fileName))
            let contents: Any = try JSONSerialization.jsonObject(with: data)
            var inThisFile: [String] = []
            collectKeyPaths(saying: placeholder, inValue: contents, path: "", into: &inThisFile)
            for path in inThisFile {
                // The record itself quotes the placeholder; it is not a sentence.
                if path.hasPrefix("specialNames.platformWording.") {
                    continue
                }
                found.append(fileName + ":" + path)
            }
            filesRead += 1
        }
        found.sort()

        XCTAssertGreaterThanOrEqual(filesRead, 10, "The walk did not read the contract files.")
        XCTAssertEqual(
            found,
            recorded,
            "The strings in contracts/ that carry \(placeholder) are not the ones "
            + "specialNames.platformWording.machine.usedIn names."
        )
        for entry in recorded {
            XCTAssertTrue(entry.contains(".json:"), "\(entry) is not written file:path")
        }
    }

    func testSpecialNamesSentencesMatchContract() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("specialNames")

        let excludedNote: [String: Any] = try XCTUnwrap(section["excludedFolderIndexNote"] as? [String: Any])
        XCTAssertEqual(SpecialNames.excludedFolderIndexNoteBody, excludedNote["noteBody"] as? String)
        XCTAssertEqual(SpecialNames.excludedFolderSentinelStart, excludedNote["sentinelStart"] as? String)
        XCTAssertEqual(SpecialNames.excludedFolderSentinelEnd, excludedNote["sentinelEnd"] as? String)

        let covSetting: [String: Any] = try XCTUnwrap(section["curriculumFolderBlockedByCoverageSetting"] as? [String: Any])
        XCTAssertEqual(SpecialNames.curriculumFolderBlockedByCoverageSetting, covSetting["reason"] as? String)

        let covMap: [String: Any] = try XCTUnwrap(section["curriculumFolderBlockedByCoverageMap"] as? [String: Any])
        XCTAssertEqual(SpecialNames.curriculumFolderBlockedByCoverageMap, covMap["reason"] as? String)

        let curPages: [String: Any] = try XCTUnwrap(section["curriculumFolderBlockedByCurriculumPages"] as? [String: Any])
        let expectedCurPagesTemplate: String = try XCTUnwrap(curPages["reason"] as? String)
        let actualCurPages: String = SpecialNames.curriculumFolderBlockedByCurriculumPages(jurisdiction: "Ontario")
        XCTAssertEqual(actualCurPages, expectedCurPagesTemplate.replacingOccurrences(of: "{jurisdiction}", with: "Ontario"))

        let lastGraded: [String: Any] = try XCTUnwrap(section["lastGradedFolderBlocked"] as? [String: Any])
        XCTAssertEqual(SpecialNames.lastGradedFolderBlocked, lastGraded["reason"] as? String)

        let lastGradedWiz: [String: Any] = try XCTUnwrap(section["lastGradedFolderBlockedWizard"] as? [String: Any])
        XCTAssertEqual(SpecialNames.lastGradedFolderBlockedWizard, lastGradedWiz["reason"] as? String)

        let classBlocked: [String: Any] = try XCTUnwrap(section["classFolderBlocked"] as? [String: Any])
        XCTAssertEqual(SpecialNames.classFolderBlocked(folder: "All Classes", noun: .class), classBlocked["reason"] as? String)

        let lastPerSec: [String: Any] = try XCTUnwrap(section["lastPerSectionFolderBlocked"] as? [String: Any])
        XCTAssertEqual(SpecialNames.lastPerSectionFolderBlocked(noun: .class), lastPerSec["reason"] as? String)

        let secIndex: [String: Any] = try XCTUnwrap(section["sectionIndexFileBlocked"] as? [String: Any])
        XCTAssertEqual(SpecialNames.sectionIndexFileBlocked, secIndex["reason"] as? String)

        let rename: [String: Any] = try XCTUnwrap(section["renameFolder"] as? [String: Any])
        XCTAssertEqual(SpecialNames.renameFolderExplanation, rename["explanation"] as? String)
        XCTAssertEqual(
            SpecialNames.renameFolderTitle(for: "Tasks"),
            (rename["sheetTitle"] as? String)?.replacingOccurrences(of: "{name}", with: "Tasks")
        )
        XCTAssertEqual(
            SpecialNames.renameFolderDone(from: "Tasks", to: "Assessments"),
            (rename["done"] as? String)?
                .replacingOccurrences(of: "{old}", with: "Tasks")
                .replacingOccurrences(of: "{new}", with: "Assessments")
        )
        XCTAssertEqual(SpecialNames.renameFolderRelinked(pages: 0), rename["doneRelinkedNone"] as? String)
        XCTAssertEqual(SpecialNames.renameFolderNothingWasThere, rename["doneNothingWasThere"] as? String)
        XCTAssertEqual(SpecialNames.renameFolderRelinked(pages: 1), rename["doneRelinkedOne"] as? String)
        XCTAssertEqual(
            SpecialNames.renameFolderRelinked(pages: 4),
            (rename["doneRelinkedMany"] as? String)?.replacingOccurrences(of: "{count}", with: "4")
        )

        let renameProblems: [String: Any] = try XCTUnwrap(rename["problems"] as? [String: Any])
        XCTAssertEqual(SpecialNames.renameFolderProblemEmpty, renameProblems["empty"] as? String)
        XCTAssertEqual(SpecialNames.renameFolderProblemUnchanged, renameProblems["unchanged"] as? String)
        XCTAssertEqual(SpecialNames.renameFolderProblemHasSeparator, renameProblems["hasSeparator"] as? String)
        XCTAssertEqual(SpecialNames.renameFolderProblemIsHidden, renameProblems["isHidden"] as? String)
        XCTAssertEqual(SpecialNames.renameFolderProblemIsMedia, renameProblems["isMedia"] as? String)
        XCTAssertEqual(
            SpecialNames.renameFolderProblemAlreadyUsed(name: "Tasks"),
            (renameProblems["alreadyUsed"] as? String)?.replacingOccurrences(of: "{name}", with: "Tasks")
        )
        XCTAssertEqual(
            SpecialNames.renameFolderProblemLooksLikeASection(name: "section3"),
            (renameProblems["looksLikeASection"] as? String)?.replacingOccurrences(of: "{name}", with: "section3")
        )
        XCTAssertEqual(
            SpecialNames.renameFolderProblemDestinationExists(name: "Tasks"),
            (renameProblems["destinationExists"] as? String)?.replacingOccurrences(of: "{name}", with: "Tasks")
        )

        let added: [String: Any] = try XCTUnwrap(section["addCreatesTheFolder"] as? [String: Any])
        XCTAssertEqual(
            SpecialNames.addCreatesTheFolderMessage(name: "Tests"),
            (added["message"] as? String)?.replacingOccurrences(of: "{name}", with: "Tests")
        )

        let removed: [String: Any] = try XCTUnwrap(section["removeLeavesTheFolderOnDisk"] as? [String: Any])
        XCTAssertEqual(
            SpecialNames.removeLeavesTheFolderOnDiskMessage(name: "Tests"),
            (removed["message"] as? String)?.replacingOccurrences(of: "{name}", with: "Tests")
        )

        let tip: [String: Any] = try XCTUnwrap(section["contentStructureTip"] as? [String: Any])
        XCTAssertEqual(
            SpecialNames.contentStructureTip,
            tip["message"] as? String,
            "The Content Structure caption and contracts/shared-rules.json → "
            + "specialNames.contentStructureTip disagree. The two apps worded this same rule "
            + "differently for two weeks with nothing pinning either, which is the failure a "
            + "contract case exists to make impossible rather than to discover later."
        )
    }

    /// The tip promises its behaviour for BOTH kinds of thing the four lists
    /// above it hold. Both apps said "folders" alone until 2026-09-07, while
    /// the build discovers and excludes files identically — `discover_shared_items`
    /// and `discover_section_items` append top-level FILES, and `build_site.py`
    /// skips and drops excluded ones from `shared_files` and `per_section_files`
    /// exactly as it does folders. So a teacher who removed a file met a
    /// permanent, silent rule that no sentence anywhere warned them about.
    ///
    /// **Honest about its reach**: this guards the PROMISE clause only. An edit
    /// dropping "and files" from the first sentence fails here; one that
    /// narrowed the second sentence back to folders would not, and no test
    /// would catch it. Windows' half of this
    /// (`TheContentStructureTipCoversFilesAsWellAsFolders`) has the same limit
    /// and says so.
    func testTheContentStructureTipCoversFilesAsWellAsFolders() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("specialNames")
        let tip: [String: Any] = try XCTUnwrap(section["contentStructureTip"] as? [String: Any])
        let message: String = try XCTUnwrap(tip["message"] as? String)

        XCTAssertTrue(
            message.contains("folders and files"),
            "The Content Structure caption promises its behaviour for folders alone. Two of "
            + "the four lists it sits under are FILE lists, and discovery and exclusion treat "
            + "files identically, so the narrower promise leaves a teacher who removed a file "
            + "with no warning anywhere about a permanent, silent rule."
        )
    }

    /// It is a caption, not a removal-blocked sentence, so it deliberately
    /// carries no `reason` key.
    ///
    /// Asserted HERE, on the side that can act on it, because the cost lands
    /// on the OTHER side: Windows'
    /// `NoBlockedSentenceInTheContractIsUnusedHere` sweeps every top-level
    /// entry's `reason` under `specialNames` and demands each be one of the seven sentences
    /// that app shows in a flyout. A `reason` added to this entry would fail
    /// the Windows suite for something that has nothing to do with what the
    /// sentence says — and `shared-rules.json` is an AUTHORED contract file
    /// that a mac session edits freely, so the mac is where that mistake gets
    /// made and where it should be caught.
    func testTheContentStructureTipIsNotABlockedSentence() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("specialNames")
        let tip: [String: Any] = try XCTUnwrap(section["contentStructureTip"] as? [String: Any])

        XCTAssertNil(
            tip["reason"],
            "specialNames.contentStructureTip gained a `reason` key. It is a caption rather "
            + "than a removal-blocked sentence, and Windows sweeps every top-level `reason` here "
            + "expecting to find it in a flyout — so this breaks that suite for a reason "
            + "unrelated to the wording."
        )
    }

    /// Course Settings actually DRAWS the caption, from the one constant.
    ///
    /// The gap this closes is the one Windows named when it proposed the case:
    /// a contract test alone proves the constant matches the contract, and
    /// stays perfectly green if the line that renders it is deleted. Windows
    /// answered that with an opt-in UI-Automation test
    /// (`CourseSettingsCaptionUiTests`), MEASURED to fail with the caption
    /// commented out. The mac HAS an XCUITest target that could do the same,
    /// but it is outside the gate (`-only-testing:QuartzTeachersTests` runs
    /// this target only), and an attempt at it reached this caption — four
    /// list editors down the form — in one run out of four. So this is the
    /// gated guard: the source scan issue #71 established for the Marks
    /// wording (`testBothSurfacesDrawTheMarksWordingFromOneHome`), which
    /// reads the view rather than the screen. What went wrong with the UI
    /// attempt, and which part of it is worth fixing, is in
    /// `documentation/09-mac-app.md`.
    ///
    /// **What it reaches, plainly**: that the view references the constant on
    /// a non-comment line, and that no other product file carries a pasted
    /// copy of the sentence. It cannot see that the `Text` is inside the
    /// Content Structure section, that the section is reachable, or that
    /// anything is on screen. A paraphrase, or a copy split before the
    /// needle's 24th character, evades the paste-back half.
    func testCourseSettingsDrawsTheContentStructureTipFromOneHome() throws {
        let productFolderURL: URL = ActivityTrailWiringTests.productSourceFolderURL()
        let fileURL: URL = try XCTUnwrap(
            SharedRulesContractTests.fileNamed("CourseSettingsView.swift", under: productFolderURL),
            "CourseSettingsView.swift was not found where this test expects it, so the checks below would pass vacuously."
        )
        let contents: String = try String(contentsOf: fileURL, encoding: .utf8)

        XCTAssertTrue(
            SharedRulesContractTests.source(contents, uses: "SpecialNames.contentStructureTip"),
            "CourseSettingsView.swift no longer draws the Content Structure caption from "
            + "SpecialNames.contentStructureTip. Either it was deleted — and the one rule a "
            + "teacher cannot infer went with it — or it went back to being a literal that "
            + "can drift from the contract without a test noticing."
        )

        // Taken from the constant, never retyped, so the needle cannot drift
        // from what the app shows.
        let tipOpening: String = String(SpecialNames.contentStructureTip.prefix(24))
        var filesWithACopy: [String] = []
        for candidateURL in ActivityTrailWiringTests.swiftFiles(under: productFolderURL) {
            if candidateURL.lastPathComponent == "SpecialNames.swift" {
                continue
            }
            let candidateContents: String = try String(contentsOf: candidateURL, encoding: .utf8)
            for line in candidateContents.components(separatedBy: "\n") {
                let trimmedLine: String = line.trimmingCharacters(in: .whitespaces)
                if trimmedLine.hasPrefix("//") {
                    continue
                }
                if trimmedLine.contains(tipOpening) {
                    filesWithACopy.append(candidateURL.lastPathComponent)
                    break
                }
            }
        }
        XCTAssertEqual(
            filesWithACopy, [],
            "These files carry their own copy of the Content Structure caption: "
            + "\(filesWithACopy). There is one home for it, SpecialNames.contentStructureTip, "
            + "because a second copy is how the two apps came to word this same rule "
            + "differently in the first place."
        )
    }

    /// Every key the contract says a rename carries across is one the renamer
    /// actually rewrites. A key added to the list and not to the code is the
    /// failure this catches — the config would then name a folder that is not
    /// there, which is the state the whole feature exists to make impossible.
    func testEveryKeyARenameCarriesAcrossIsActuallyRewritten() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("specialNames")
        let rename: [String: Any] = try XCTUnwrap(section["renameFolder"] as? [String: Any])
        let keys: [String] = try XCTUnwrap(rename["carriesAcross"] as? [String])

        let before: [String: Any] = [
            "shared_folders": ["Tasks"],
            "per_section_folders": ["Tasks"],
            "graded_folders": ["Tasks"],
            "curriculum_folder": "Tasks",
            "class_folder": "Tasks",
            "hidden": ["Tasks", "Private Notes.md"],
            "expandable": ["Tasks", "Concepts"],
            "excluded_items": ["shared": ["Tasks"], "per_section": ["Tasks"]],
        ]
        let afterShared: [String: Any] = SpecialFolderRenamer.renaming(
            "Tasks", to: "Assessments", scope: .shared, in: before
        )
        let afterPerSection: [String: Any] = SpecialFolderRenamer.renaming(
            "Tasks", to: "Assessments", scope: .perSection, in: before
        )

        for key in keys {
            switch key {
            case "shared_folders":
                XCTAssertEqual(afterShared[key] as? [String], ["Assessments"])
            case "per_section_folders":
                XCTAssertEqual(afterPerSection[key] as? [String], ["Assessments"])
            case "graded_folders":
                XCTAssertEqual(afterShared[key] as? [String], ["Assessments"])
            case "hidden":
                // The dangerous one: left naming the old folder, a rename
                // un-hides it and the next publish puts the folder back in
                // the site's sidebar (#888).
                XCTAssertEqual(afterShared[key] as? [String], ["Assessments", "Private Notes.md"])
                XCTAssertEqual(afterPerSection[key] as? [String], ["Assessments", "Private Notes.md"])
            case "expandable":
                XCTAssertEqual(afterShared[key] as? [String], ["Assessments", "Concepts"])
            case "curriculum_folders":
                // Materialised (#128): the legacy name was the course's one
                // curriculum folder, so the list is written with the new name.
                XCTAssertEqual(afterShared[key] as? [String], ["Assessments"])
                XCTAssertNil(
                    afterPerSection[key],
                    "The curriculum folders are SHARED; a per-section rename must not write them"
                )
            case "curriculum_folder":
                XCTAssertEqual(afterShared[key] as? String, "Assessments")
                XCTAssertEqual(
                    afterPerSection[key] as? String, "Tasks",
                    "The curriculum folder is SHARED; a per-section rename must not touch it"
                )
            case "class_folder":
                // Carried by the per-section rename: a class folder is a
                // per-section folder, and a SHARED rename of a name that
                // happens to match must not touch it.
                XCTAssertEqual(afterPerSection[key] as? String, "Assessments")
                XCTAssertEqual(
                    afterShared[key] as? String, "Tasks",
                    "The class folder is PER-SECTION; a shared rename must not touch it"
                )
            case "excluded_items":
                // Each scope's list is rewritten by a rename in THAT scope and
                // left alone by the other — the whole reason the key is keyed
                // by scope is that the same bare name can exist in both.
                let shared: [String: Any] = try XCTUnwrap(afterShared[key] as? [String: Any])
                XCTAssertEqual(shared["shared"] as? [String], ["Assessments"])
                XCTAssertEqual(shared["per_section"] as? [String], ["Tasks"])
                let perSection: [String: Any] = try XCTUnwrap(afterPerSection[key] as? [String: Any])
                XCTAssertEqual(perSection["per_section"] as? [String], ["Assessments"])
                XCTAssertEqual(perSection["shared"] as? [String], ["Tasks"])
            default:
                XCTFail("The contract says a rename carries \(key) across, and nothing here checks it.")
            }
        }
    }

    /// Every sentence the unit-word rename sheet shows is the contract's.
    /// Named rather than quoted, so rewording is a one-place change.
    func testRenameUnitWordSentencesMatchContract() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("specialNames")
        let rename: [String: Any] = try XCTUnwrap(section["renameUnitWord"] as? [String: Any])
        XCTAssertEqual(UnitWordRenameWording.fieldLabel, rename["fieldLabel"] as? String)
        XCTAssertEqual(UnitWordRenameWording.renameButton, rename["renameButton"] as? String)
        XCTAssertEqual(UnitWordRenameWording.sheetTitle(for: "Unit"), "Rename “Unit”")
        XCTAssertEqual(
            UnitWordRenameWording.sheetTitle(for: "Unit"),
            (rename["sheetTitle"] as? String)?.replacingOccurrences(of: "{word}", with: "Unit")
        )
        XCTAssertEqual(
            UnitWordRenameWording.rowCaption(word: "Module"),
            (rename["rowCaption"] as? String)?.replacingOccurrences(of: "{word}", with: "Module")
        )
        // A numbered course (#267): its own caption, and the sentence beside
        // its disabled Rename… button.
        XCTAssertEqual(
            UnitWordRenameWording.rowCaption(naming: ClassPageNaming(word: "Week", scheme: .numbered), noun: .class),
            (rename["rowCaptionNumbered"] as? String)?.replacingOccurrences(of: "{word}", with: "Week")
        )
        XCTAssertEqual(
            UnitWordRenameWording.rowCaption(naming: ClassPageNaming(word: "Module", scheme: .unitDay), noun: .class),
            (rename["rowCaption"] as? String)?.replacingOccurrences(of: "{word}", with: "Module")
        )
        XCTAssertEqual(UnitWordRenameWording.renameLockedNumbered, rename["renameLockedNumbered"] as? String)
        XCTAssertEqual(UnitWordRenameWording.explanation, rename["explanation"] as? String)
        XCTAssertEqual(UnitWordRenameWording.proseIsLeftAlone, rename["proseIsLeftAlone"] as? String)

        let problems: [String: Any] = try XCTUnwrap(rename["problems"] as? [String: Any])
        XCTAssertEqual(UnitWordRenameWording.problemEmpty, problems["empty"] as? String)
        XCTAssertEqual(UnitWordRenameWording.problemUnchanged, problems["unchanged"] as? String)
        XCTAssertEqual(UnitWordRenameWording.lookingOver, rename["lookingOver"] as? String)
        XCTAssertEqual(
            UnitWordRenameWording.problemMustFinishFirst(target: "Module"),
            (problems["mustFinishFirst"] as? String)?.replacingOccurrences(of: "{target}", with: "Module")
        )
        XCTAssertEqual(UnitWordRenameWording.doneLinksNotWritten(pages: 1), rename["doneLinksNotWrittenOne"] as? String)
        XCTAssertEqual(
            UnitWordRenameWording.doneLinksNotWritten(pages: 3),
            (rename["doneLinksNotWrittenMany"] as? String)?.replacingOccurrences(of: "{pages}", with: "3")
        )
        XCTAssertEqual(
            UnitWordRenameWording.doneSentence(from: "Unit", to: "Module", pages: 86, links: 12, pagesNotWritten: 2),
            [
                UnitWordRenameWording.done(from: "Unit", to: "Module"),
                UnitWordRenameWording.donePages(count: 86),
                UnitWordRenameWording.doneLinks(count: 12),
                UnitWordRenameWording.doneLinksNotWritten(pages: 2),
                UnitWordRenameWording.donePublish,
                UnitWordRenameWording.doneBackup,
            ].joined(separator: " ")
        )
        XCTAssertEqual(
            UnitWordRenameWording.problemPageInTheWay(courseCode: "ICS3U", sectionNumber: 2, name: "Module 1, Day 2"),
            (problems["pageInTheWay"] as? String)?
                .replacingOccurrences(of: "{code}", with: "ICS3U")
                .replacingOccurrences(of: "{n}", with: "2")
                .replacingOccurrences(of: "{name}", with: "Module 1, Day 2")
        )
        XCTAssertEqual(
            UnitWordRenameWording.problemPageUnreadable(courseCode: "ICS3U", sectionNumber: 2, name: "Unit 1, Day 2"),
            (problems["pageUnreadable"] as? String)?
                .replacingOccurrences(of: "{code}", with: "ICS3U")
                .replacingOccurrences(of: "{n}", with: "2")
                .replacingOccurrences(of: "{name}", with: "Unit 1, Day 2")
        )
        XCTAssertEqual(
            UnitWordRenameWording.problemBusy(courseCode: "ICS3U"),
            (problems["busy"] as? String)?.replacingOccurrences(of: "{code}", with: "ICS3U")
        )
        XCTAssertEqual(
            UnitWordRenameWording.problemRecordNotWritten(reason: "read-only"),
            (problems["recordNotWritten"] as? String)?.replacingOccurrences(of: "{reason}", with: "read-only")
        )

        let preview: [String: Any] = try XCTUnwrap(rename["preview"] as? [String: Any])
        XCTAssertEqual(
            UnitWordRenameWording.previewPages(courseCode: "ICS3U", pages: 0, sections: [], old: "Unit", new: "Module"),
            (preview["pagesNone"] as? String)?
                .replacingOccurrences(of: "{code}", with: "ICS3U")
                .replacingOccurrences(of: "{old}", with: "Unit")
                .replacingOccurrences(of: "{new}", with: "Module")
        )
        XCTAssertEqual(
            UnitWordRenameWording.previewPages(courseCode: "ICS3U", pages: 1, sections: [3], old: "Unit", new: "Module"),
            (preview["pagesOne"] as? String)?
                .replacingOccurrences(of: "{sections}", with: "Section 3")
                .replacingOccurrences(of: "{old}", with: "Unit")
                .replacingOccurrences(of: "{new}", with: "Module")
        )
        XCTAssertEqual(
            UnitWordRenameWording.previewPages(courseCode: "ICS3U", pages: 86, sections: [1, 2, 4], old: "Unit", new: "Module"),
            (preview["pagesMany"] as? String)?
                .replacingOccurrences(of: "{pages}", with: "86")
                .replacingOccurrences(of: "{sections}", with: "Sections 1, 2 and 4")
                .replacingOccurrences(of: "{old}", with: "Unit")
                .replacingOccurrences(of: "{new}", with: "Module")
        )
        XCTAssertEqual(UnitWordRenameWording.sectionsPhrase([1, 3]), "Sections 1 and 3")
        XCTAssertEqual(UnitWordRenameWording.previewLinks(count: 0), preview["linksNone"] as? String)
        XCTAssertEqual(UnitWordRenameWording.previewLinks(count: 1), preview["linksOne"] as? String)
        XCTAssertEqual(
            UnitWordRenameWording.previewLinks(count: 12),
            (preview["linksMany"] as? String)?.replacingOccurrences(of: "{count}", with: "12")
        )

        XCTAssertEqual(
            UnitWordRenameWording.done(from: "Unit", to: "Module"),
            (rename["done"] as? String)?
                .replacingOccurrences(of: "{old}", with: "Unit")
                .replacingOccurrences(of: "{new}", with: "Module")
        )
        XCTAssertEqual(UnitWordRenameWording.donePages(count: 0), rename["donePagesNone"] as? String)
        XCTAssertEqual(UnitWordRenameWording.donePages(count: 1), rename["donePagesOne"] as? String)
        XCTAssertEqual(
            UnitWordRenameWording.donePages(count: 86),
            (rename["donePagesMany"] as? String)?.replacingOccurrences(of: "{pages}", with: "86")
        )
        XCTAssertEqual(UnitWordRenameWording.doneLinks(count: 0), rename["doneLinksNone"] as? String)
        XCTAssertEqual(UnitWordRenameWording.doneLinks(count: 1), rename["doneLinksOne"] as? String)
        XCTAssertEqual(
            UnitWordRenameWording.doneLinks(count: 12),
            (rename["doneLinksMany"] as? String)?.replacingOccurrences(of: "{links}", with: "12")
        )
        XCTAssertEqual(UnitWordRenameWording.donePublish, rename["donePublish"] as? String)
        XCTAssertEqual(UnitWordRenameWording.doneBackup, rename["doneBackup"] as? String)
        // The order of the whole sentence, as `doneOrder` describes it.
        XCTAssertEqual(
            UnitWordRenameWording.doneSentence(from: "Unit", to: "Module", pages: 86, links: 12),
            [
                UnitWordRenameWording.done(from: "Unit", to: "Module"),
                UnitWordRenameWording.donePages(count: 86),
                UnitWordRenameWording.doneLinks(count: 12),
                UnitWordRenameWording.donePublish,
                UnitWordRenameWording.doneBackup,
            ].joined(separator: " ")
        )

        let interrupted: [String: Any] = try XCTUnwrap(rename["interruptedRename"] as? [String: Any])
        XCTAssertEqual(
            UnitWordRenameWording.interruptedRename(from: "Unit", to: "Module"),
            (interrupted["message"] as? String)?
                .replacingOccurrences(of: "{old}", with: "Unit")
                .replacingOccurrences(of: "{new}", with: "Module")
        )
        XCTAssertEqual(
            UnitWordRenameWording.halfDone(renamed: 40, of: 86, stoppedAt: "Unit 3, Day 2", reason: "disk full"),
            (rename["halfDone"] as? String)?
                .replacingOccurrences(of: "{renamed}", with: "40")
                .replacingOccurrences(of: "{total}", with: "86")
                .replacingOccurrences(of: "{name}", with: "Unit 3, Day 2")
                .replacingOccurrences(of: "{reason}", with: "disk full")
        )
        XCTAssertEqual(
            UnitWordRenameWording.settingsNotWritten(new: "Module", reason: "disk full"),
            (rename["settingsNotWritten"] as? String)?
                .replacingOccurrences(of: "{new}", with: "Module")
                .replacingOccurrences(of: "{reason}", with: "disk full")
        )
    }

    /// `specialNames.curriculumFoldersResolution` (#128): what the build maps
    /// and what the apps protect and name, over the declared names and the
    /// folders holding pages. The Python half runs the same cases against the
    /// build (`scripts/test_coverage_maps.py`).
    func testCurriculumFoldersResolutionCases() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("specialNames")
        let resolution: [String: Any] = try XCTUnwrap(section["curriculumFoldersResolution"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(resolution["cases"] as? [[String: Any]])
        // A floor: a loop over a list an edit has emptied passes having read nothing.
        XCTAssertGreaterThanOrEqual(cases.count, 12)
        XCTAssertNil(section["curriculumFolderResolution"],
                     "the singular rule was replaced by curriculumFoldersResolution and must stay gone")

        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let declared: [String] = CurriculumFolderRule.declaredFolders(
                list: testCase["curriculumFolders"], legacy: testCase["curriculumFolder"]
            )
            let folders: [String] = try XCTUnwrap(testCase["folders"] as? [String])
            let withPages: [String] = try XCTUnwrap(testCase["withPages"] as? [String])
            let letterFirst: [String]? = testCase["withLetterFirstPages"] as? [String]
            XCTAssertEqual(
                CurriculumFolderRule.mappedFolders(
                    declared: declared, in: folders, withPages: withPages, withLetterFirstPages: letterFirst
                ),
                try XCTUnwrap(testCase["mapped"] as? [String]), "mapped: \(name)"
            )
            XCTAssertEqual(
                CurriculumFolderRule.resolvedFolders(
                    declared: declared, in: folders, withPages: withPages, withLetterFirstPages: letterFirst
                ),
                try XCTUnwrap(testCase["resolved"] as? [String]), "resolved: \(name)"
            )
            XCTAssertEqual(
                CurriculumFolderRule.coveragePageTitles(
                    declared: declared, in: folders, withPages: withPages, withLetterFirstPages: letterFirst
                ),
                try XCTUnwrap(testCase["titles"] as? [String]), "titles: \(name)"
            )
        }
    }

    /// `curriculumRules.coveragePageTitles` (#128).
    func testCoveragePageTitlesCases() throws {
        let rules: [String: Any] = try SharedRulesContractTests.section("curriculumRules")
        let titles: [String: Any] = try XCTUnwrap(rules["coveragePageTitles"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(titles["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 6)
        for testCase in cases {
            let folders: [String] = try XCTUnwrap(testCase["folders"] as? [String])
            XCTAssertEqual(
                CurriculumFolderRule.coveragePageTitles(for: folders, primary: testCase["primary"] as? String),
                try XCTUnwrap(testCase["titles"] as? [String]), "\(folders)"
            )
        }
        XCTAssertEqual(CurriculumFolderRule.primaryMapTitle, "Curriculum Coverage")
    }

    /// `specialNames.curriculumFolderProtection` (#128): only the LAST folder
    /// with a map is refused while the map is on.
    func testCurriculumFolderProtectionCases() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("specialNames")
        let protection: [String: Any] = try XCTUnwrap(section["curriculumFolderProtection"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(protection["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 10)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let folder: String = try XCTUnwrap(testCase["folder"] as? String)
            let surface: CurriculumFolderProtection.Surface =
                (testCase["surface"] as? String) == "wizard" ? .wizard : .settings
            let decided: ItemProtection? = CurriculumFolderProtection.decide(
                folder: folder,
                resolved: try XCTUnwrap(testCase["resolved"] as? [String]),
                coverageOn: try XCTUnwrap(testCase["coverageOn"] as? Bool),
                pagesOn: try XCTUnwrap(testCase["pagesOn"] as? Bool),
                declaredPayloadFolder: testCase["declaredPayloadFolder"] as? String,
                surface: surface,
                jurisdiction: "Ontario"
            )
            let expected: ItemProtection?
            let sentenceKey: String = testCase["sentence"] as? String ?? ""
            switch sentenceKey {
            case "curriculumFolderBlockedByCoverageSetting":
                expected = .blocked(reason: SpecialNames.curriculumFolderBlockedByCoverageSetting)
            case "curriculumFolderBlockedByCoverageMap":
                expected = .blocked(reason: SpecialNames.curriculumFolderBlockedByCoverageMap)
            case "curriculumFolderBlockedByCurriculumPages":
                expected = .blocked(reason: SpecialNames.curriculumFolderBlockedByCurriculumPages(jurisdiction: "Ontario"))
            default:
                expected = (testCase["kind"] as? String) == "ordinary" ? .ordinary : nil
            }
            XCTAssertEqual(decided, expected, name)
            XCTAssertEqual(decided == nil, (testCase["kind"] as? String) == "notACurriculumFolder", name)
        }
    }

    /// `specialNames.curriculumFoldersOffer` (#128): the checkboxes, what is
    /// ticked, and what a tick or an untick writes.
    func testCurriculumFoldersOfferCases() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("specialNames")
        let offer: [String: Any] = try XCTUnwrap(section["curriculumFoldersOffer"] as? [String: Any])
        XCTAssertEqual(CurriculumFoldersOffer.label, offer["label"] as? String)
        XCTAssertEqual(CurriculumFoldersOffer.caption, offer["caption"] as? String)
        XCTAssertEqual(CurriculumFoldersOffer.lastStaysTicked, offer["lastStaysTicked"] as? String)
        let cases: [[String: Any]] = try XCTUnwrap(offer["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 8)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let folders: [String] = try XCTUnwrap(testCase["folders"] as? [String])
            let declared: [String] = try XCTUnwrap(testCase["declared"] as? [String])
            let mapped: [String] = try XCTUnwrap(testCase["mapped"] as? [String])
            let ticked: [String] = CurriculumFoldersOffer.ticked(folders: folders, declared: declared, mapped: mapped)
            if let offered = testCase["offered"] as? [String] {
                XCTAssertEqual(CurriculumFoldersOffer.offered(folders: folders, declared: declared), offered, name)
            }
            if let expected = testCase["ticked"] as? [String] {
                XCTAssertEqual(ticked, expected, name)
            }
            if let tick = testCase["tick"] as? String {
                XCTAssertEqual(
                    CurriculumFoldersOffer.ticking(tick, ticked: ticked, folders: folders),
                    try XCTUnwrap(testCase["writes"] as? [String]), name
                )
            }
            if let untick = testCase["untick"] as? String {
                XCTAssertEqual(
                    CurriculumFoldersOffer.unticking(untick, ticked: ticked),
                    testCase["writes"] as? [String], name
                )
            }
        }
    }

    /// `renameFolder.materialisesOnRename.curriculumFoldersCases` (#128).
    func testARenameMaterialisesTheCurriculumFolders() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("specialNames")
        let rename: [String: Any] = try XCTUnwrap(section["renameFolder"] as? [String: Any])
        let materialises: [String: Any] = try XCTUnwrap(rename["materialisesOnRename"] as? [String: Any])
        XCTAssertEqual(materialises["keys"] as? [String], ["class_folder", "curriculum_folders"])
        let cases: [[String: Any]] = try XCTUnwrap(materialises["curriculumFoldersCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 5)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let before: [String: Any] = try XCTUnwrap(testCase["before"] as? [String: Any])
            var values: [String: Any] = [:]
            for (key, value) in before where !(value is NSNull) {
                values[key] = value
            }
            let scope: FolderScope = (testCase["scope"] as? String) == "perSection" ? .perSection : .shared
            let updated: [String: Any] = SpecialFolderRenamer.renaming(
                try XCTUnwrap(testCase["old"] as? String),
                to: try XCTUnwrap(testCase["new"] as? String),
                scope: scope,
                in: values,
                foldersWithPages: try XCTUnwrap(testCase["withPages"] as? [String])
            )
            let after: [String: Any] = try XCTUnwrap(testCase["after"] as? [String: Any])
            XCTAssertEqual(updated["curriculum_folders"] as? [String], after["curriculum_folders"] as? [String],
                           "curriculum_folders: \(name)")
            XCTAssertEqual(updated["curriculum_folder"] as? String, after["curriculum_folder"] as? String,
                           "curriculum_folder: \(name)")
        }
    }

    // MARK: - Functions

    /// Whether a caption uses a word AS a word — so "addresses" is not a use
    /// of "add", and a sentence-initial "Add" is. Letters only: the caption's
    /// curly quotes and semicolon are separators like any other.
    private static func caption(_ caption: String, containsWord word: String) -> Bool {
        let wordsInCaption: [String] = caption.lowercased()
            .components(separatedBy: CharacterSet.letters.inverted)
        for wordInCaption in wordsInCaption {
            if wordInCaption == word.lowercased() {
                return true
            }
        }
        return false
    }

    /// Whether source code USES a token — on a line that is not a comment, so
    /// a doc comment mentioning it does not count as a use.
    ///
    /// `//` only: a use inside a `/* … */` block would still count, and a
    /// reference split across two lines would not be found. Both are shapes
    /// this repository's Swift does not use, and the cost of being wrong is a
    /// test that has to be read rather than a bug that ships.
    private static func source(_ contents: String, uses token: String) -> Bool {
        for line in contents.components(separatedBy: "\n") {
            let trimmedLine: String = line.trimmingCharacters(in: .whitespaces)
            if trimmedLine.hasPrefix("//") {
                continue
            }
            if trimmedLine.contains(token) {
                return true
            }
        }
        return false
    }

    /// The one product source file with this name, or nil.
    private static func fileNamed(_ fileName: String, under folderURL: URL) -> URL? {
        for fileURL in ActivityTrailWiringTests.swiftFiles(under: folderURL) {
            if fileURL.lastPathComponent == fileName {
                return fileURL
            }
        }
        return nil
    }

    private static func name(ofRefusal said: String) -> String {
        if said.contains("has already passed") {
            return "hasAlreadyPassed"
        }
        // The ADDITIONAL-destination phrasings are checked first in each
        // pair — "also deploys to a folder" contains "deploys to a
        // folder", so checking the general one first would misclassify
        // every additional-destination refusal as the primary's.
        if said.contains("also deploys to a folder") {
            return "additionalDeployFolderNeedsAttention"
        }
        if said.contains("deploys to a folder") {
            return "deployFolderNeedsAttention"
        }
        if said.contains("also deploys to Cloudflare Pages") {
            return "additionalCloudflareAccountMissing"
        }
        if said.contains("Account ID") {
            return "cloudflareAccountMissing"
        }
        // Since #322 both never-deployed sentences say "never been deployed
        // to"; only the additional one asks what to call "that site". The
        // whole sentence is compared in the test itself.
        if said.contains("asks what to call that site") {
            return "additionalDestinationNeverDeployed"
        }
        if said.contains("never been deployed") {
            return "neverDeployed"
        }
        return "other"
    }

    private func makeCourse(
        in root: URL, target: String?, folderPath: String,
        hasDeployedBefore: Bool,
        additionalTarget: String? = nil,
        additionalFolderPath: String = "",
        additionalTargetHasDeployedBefore: Bool = true
    ) throws -> Course {
        let courseURL: URL = root.appendingPathComponent("courses").appendingPathComponent("ICS3U")
        try FileManager.default.createDirectory(
            at: courseURL.appendingPathComponent("section1/All Classes"), withIntermediateDirectories: true
        )
        var configuration: [String: Any] = [
            "course_code": "ICS3U",
            "course_name": "Introduction to Computer Science",
            "section_numbers": [1],
            "num_sections": 1,
        ]
        if let target {
            configuration["deploy_target"] = target
            configuration["deploy_folder_path"] = folderPath
        }
        if let additionalTarget {
            var entry: [String: Any] = ["type": additionalTarget]
            if additionalTarget == "local_folder" {
                entry["path"] = additionalFolderPath
            }
            configuration["additional_deploy_targets"] = [entry]
        }
        try JSONSerialization.data(withJSONObject: configuration, options: [.prettyPrinted])
            .write(to: courseURL.appendingPathComponent("course_config.json"))
        let loaded: CourseConfiguration = try CourseConfiguration(
            contentsOf: courseURL.appendingPathComponent("course_config.json")
        )
        // Markers are keyed purely by destination TYPE, never by whether
        // that type is this course's primary or an additional one — see
        // DeployCommand.firstDeployMarkerURL. The primary's own marker
        // has always assumed netlify here, which happens to be correct
        // for every existing case (none combines hasDeployedBefore with a
        // non-netlify primary target).
        if hasDeployedBefore {
            let marker: URL = courseURL.appendingPathComponent(".netlify_sites")
            try FileManager.default.createDirectory(at: marker, withIntermediateDirectories: true)
            try "{}".write(to: marker.appendingPathComponent("section1.json"),
                           atomically: true, encoding: .utf8)
        }
        if let additionalTarget, additionalTarget != "local_folder", additionalTargetHasDeployedBefore {
            let folderName: String = additionalTarget == "cloudflare_pages" ? ".cloudflare_sites" : ".netlify_sites"
            let marker: URL = courseURL.appendingPathComponent(folderName)
            try FileManager.default.createDirectory(at: marker, withIntermediateDirectories: true)
            try "{}".write(to: marker.appendingPathComponent("section1.json"),
                           atomically: true, encoding: .utf8)
        }
        return Course(code: "ICS3U", directoryURL: courseURL, configuration: loaded)
    }

    private func makeCourseFolder(code: String, name: String, in root: URL) throws {
        let courseURL: URL = root.appendingPathComponent("courses").appendingPathComponent(code)
        try FileManager.default.createDirectory(
            at: courseURL.appendingPathComponent("section1"), withIntermediateDirectories: true
        )
        let configuration: [String: Any] = [
            "course_code": code,
            "course_name": name,
            "section_numbers": [1],
            "num_sections": 1,
        ]
        try JSONSerialization.data(withJSONObject: configuration, options: [.prettyPrinted])
            .write(to: courseURL.appendingPathComponent("course_config.json"))
    }

    // MARK: - Where built websites are kept

    /// The contract states the two paths a built website is found at, with
    /// `{home}` and `{folder id}` standing in — and the app computes exactly
    /// those. Written out rather than left implicit because the launchers are
    /// a second implementation of this rule and the contract is what they are
    /// both written against: if the app's answer drifts, the app and the
    /// command line build into different places and every build reads as
    /// stale, which is precisely the failure this section exists to stop.
    func testTheBuiltWebsiteIsWhereTheContractSaysItIs() throws {
        let section: [String: Any] = try SharedRulesContractTests.section("buildOutputLocation")
        let macLocation: [String: Any] = try XCTUnwrap(section["macLocation"] as? [String: Any])

        let home: URL = FileManager.default.homeDirectoryForCurrentUser
        let folder: URL = URL(fileURLWithPath: "/tmp/some working folder")
        let identifier: String = BuildOutputLocation.folderIdentifier(forWorkingFolder: folder.path)

        func filledIn(_ key: String) throws -> String {
            return try XCTUnwrap(macLocation[key] as? String)
                .replacingOccurrences(of: "{home}", with: home.path)
                .replacingOccurrences(of: "{folder id}", with: identifier)
                .replacingOccurrences(of: "{COURSE}", with: "ICS3U")
        }

        // The REAL rule, as a pure function of the home folder: the live
        // buildsRoot answers a temporary folder while the suite runs so that
        // no test can write into the teacher's own Application Support.
        let real: URL = BuildOutputLocation.buildsRoot(inHomeFolder: home)
            .appendingPathComponent(identifier)
        XCTAssertEqual(real.path, try filledIn("buildsRoot"))
        XCTAssertEqual(real.appendingPathComponent("ICS3U").path, try filledIn("perCourse"))
        XCTAssertEqual(
            BuildOutputLocation.workingFolderMarkerName,
            "working-folder.txt",
            "the contract's macLocation.workingFolderMarker names this file"
        )
        XCTAssertTrue(
            try XCTUnwrap(macLocation["workingFolderMarker"] as? String)
                .contains(BuildOutputLocation.workingFolderMarkerName)
        )
    }

    /// Every launcher carries the same rule, because a teacher at the command
    /// line and a publish scheduled with launchd have no app to do it for
    /// them. Checked against the shell itself: all three must define the
    /// builds root, create it before the container, mount it at its own
    /// absolute path, and recreate a container that was made without it.
    /// The text of `run_container_with_mount()` in one launcher, from the
    /// line that opens it to the `}` that closes it, or nil when the function
    /// is not there at all. Written out by hand rather than with a regular
    /// expression so that what it matches is plain to read.
    func containerFunctionBody(of launcherText: String) -> String? {
        let opening: String = "\nrun_container_with_mount() {\n"
        guard let start = launcherText.range(of: opening) else {
            return nil
        }
        let rest: Substring = launcherText[start.lowerBound...]
        guard let end = rest.range(of: "\n}\n") else {
            return nil
        }
        return String(rest[..<end.upperBound])
    }

    func testEveryLauncherCarriesTheSameRule() throws {
        let repository: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
        for launcher in ["setup.sh", "preview.sh", "deploy.sh"] {
            let text: String = try String(
                contentsOf: repository.appendingPathComponent(launcher), encoding: .utf8
            )
            XCTAssertTrue(
                text.contains("Library/Application Support/Plantoir/builds/${WORKDIR_ID}"),
                "\(launcher) does not know where built websites go"
            )
            // Named through the shared helper rather than with `-v`, which
            // splits its argument on ':' and so cannot express a working
            // folder called "Comm Tech 26:27" at all — see the contract's
            // buildOutputLocation.containerRecreate.mountForm, and
            // scripts/test_container_mount.sh, which pins the helper itself.
            XCTAssertTrue(
                text.contains("--mount \"$(bind_mount_argument \"$BUILD_ROOT\" \"$BUILD_ROOT\")\""),
                "\(launcher) does not mount the builds folder at its own absolute path, so the link would dangle inside the container"
            )
            // The DEFINITION is not the behaviour. An earlier version of this
            // test matched only the function names and the mount flag, and
            // passed with `setup.sh` never calling the function at all — so
            // each of these asks for the CALL, on its own line.
            XCTAssertTrue(
                text.contains("\n  elif ! container_has_builds_mount; then"),
                "\(launcher) defines the check but never branches on it, so a container made before this change keeps running without the mount — and a mount cannot be added to a container that exists"
            )
            // Asked as an ORDER rather than as two adjacent lines: the call
            // and the container creation now have the missing-folder guard
            // between them, and pinning them adjacent would make any line
            // added there read as this rule being broken.
            //
            // Asked of the FUNCTION's own body, not of the file. Searching the
            // whole launcher finds `ensure_build_root` in the BUILD OUTPUT
            // BLOCK's link_course_build_output(), hundreds of lines above, so
            // the order was satisfied by a call that has nothing to do with
            // the container — and deleting the real one left this green. That
            // is measured rather than feared: it is how the first version of
            // this rewrite behaved.
            let functionBody: String = try XCTUnwrap(
                containerFunctionBody(of: text),
                "\(launcher) has no run_container_with_mount()"
            )
            let makesTheBuildsFolder: Range<String.Index>? =
                functionBody.range(of: "\n  ensure_build_root\n")
            // Since GitHub #280 the container is made by ONE function the
            // three launchers share (the PREVIEW PORT BLOCK, which
            // scripts/test_port_blocks.py pins byte-identical and runs), so
            // the order asked here is "builds folder, then the call to it" —
            // and the shared function is asked for its refusable form below.
            let makesTheWorkspace: Range<String.Index>? =
                functionBody.range(of: "\n  create_the_workspace_on_free_ports\n")
            XCTAssertNotNil(
                makesTheBuildsFolder,
                "\(launcher) never makes the builds folder in run_container_with_mount()"
            )
            XCTAssertNotNil(
                makesTheWorkspace,
                "\(launcher) does not create the container through the shared create_the_workspace_on_free_ports"
            )
            XCTAssertTrue(
                text.contains("\ncreate_the_workspace_on_free_ports() {\n")
                    && text.contains("    if output=\"$(docker run -dit \\\n"),
                "\(launcher) does not create the container in a form that can refuse"
            )
            if let buildsFolder = makesTheBuildsFolder, let workspace = makesTheWorkspace {
                XCTAssertTrue(
                    buildsFolder.upperBound < workspace.lowerBound,
                    "\(launcher) creates the container without making the builds folder first — this mount form REFUSES a source that does not exist, so the run would stop on the builds folder rather than build into it"
                )
            }
            XCTAssertTrue(
                text.contains("\nlink_course_build_output \"$")
                    || text.contains("\n  link_course_build_output \"$"),
                "\(launcher) never calls link_course_build_output, so it does nothing about where the built website goes"
            )
        }
    }

    // MARK: - A scheduled publish that stopped

    /// The sentences a teacher reads are the contract's, filled in.
    ///
    /// Both apps show these to a teacher, so both retype them and both pin
    /// them here. `neededAnAnswer` and `buildNeededAnAnswer` are Windows'
    /// wording, adopted verbatim; `didNotFinish` and `succeeded` were written
    /// on this side. Which platform a sentence came from stops mattering the
    /// moment it is in the contract, which is the point of the contract.
    func testTheStoppedPublishSentencesAreTheContractsOwn() throws {
        let section: [String: Any] = try SharedRulesContractTests
            .section("scheduledPublishStopped")
        let sentences: [String: Any] = try XCTUnwrap(section["sentences"] as? [String: Any])

        // Walked from `allCases`, NEVER from a list retyped here. A
        // hard-coded list of four is how `tooLateToRun` reached both the
        // contract and the Swift on 2026-09-20 and was pinned to neither: the
        // one sentence Windows would implement FROM the contract was the one
        // sentence the mac did not check against it. `contractKey(for:)` is an
        // exhaustive switch, so a sixth kind cannot compile without being
        // given a key here.
        for kind in ScheduledPublishOutcome.Kind.allCases {
            let key: String = SharedRulesContractTests.contractKey(for: kind)
            let template: String = try XCTUnwrap(sentences[key] as? String)
            let expected: String = template
                .replacingOccurrences(of: "{course}", with: "ICS3U")
                .replacingOccurrences(of: "{section}", with: "2")
                .replacingOccurrences(of: "{destination}", with: "Netlify")
                // The record's second line fills {reason} for
                // couldNotRunAsSetNow (#323), as it fills {destination} for
                // the kinds that name one.
                .replacingOccurrences(of: "{reason}", with: "Netlify")
            let actual: String = ScheduledPublishOutcome.sentence(
                for: ScheduledPublishOutcome.Stopped(
                    kind: kind, destination: "Netlify", when: Date()
                ),
                course: "ICS3U",
                section: 2
            )
            XCTAssertEqual(
                actual, expected,
                "The \(key) sentence and contracts/shared-rules.json → "
                + "scheduledPublishStopped.sentences disagree. Both apps show this to a "
                + "teacher; change it in the contract and in both apps, or not at all."
            )
        }
    }

    /// Every kind the contract names is a kind the app has, and the other way
    /// round — so a kind added on one platform cannot be missed on the other.
    func testTheStoppedPublishKindsAreTheOnesTheContractNames() throws {
        let section: [String: Any] = try SharedRulesContractTests
            .section("scheduledPublishStopped")
        let kinds: [String: Any] = try XCTUnwrap(section["kinds"] as? [String: Any])

        var named: [String] = []
        for key in kinds.keys {
            named.append(key)
        }
        named.sort()

        var built: [String] = []
        for kind in ScheduledPublishOutcome.Kind.allCases {
            built.append(SharedRulesContractTests.contractKey(for: kind))
        }
        built.sort()

        XCTAssertEqual(built, named)
    }

    // MARK: - Stopping a section's preview

    /// The mac app does not implement this rule — it shells out to
    /// `preview.sh --stop`, and the rule itself lives in
    /// `scripts/stop_preview.py`, run against these cases by
    /// `scripts/test_stop_preview.py`. What the mac suite is for here is the
    /// SHAPE: that the cases exist, that they are well formed, and that the
    /// launcher on this side still delegates rather than growing a fourth
    /// copy of the question. The same precedent as `gradedFolders`.
    func testStopPreviewCasesAreWellFormed() throws {
        let rule: [String: Any] = try Self.section("stopPreview")
        let cases: [[String: Any]] = try XCTUnwrap(rule["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(
            cases.count, 23,
            "the stopPreview case list has lost cases; it is the only gate on a rule that "
                + "used to be written out three times"
        )
        var modesSeen: Set<String> = []
        for oneCase in cases {
            let name: String = try XCTUnwrap(oneCase["name"] as? String)
            let mode: String = try XCTUnwrap(oneCase["mode"] as? String, "\(name) has no mode")
            modesSeen.insert(mode)
            XCTAssertNotNil(oneCase["why"] as? String, "\(name) does not say why it exists")
            let section: [String: Any] = try XCTUnwrap(
                oneCase["section"] as? [String: Any], "\(name) names no section"
            )
            let directories: [String] = try XCTUnwrap(section["directories"] as? [String])
            XCTAssertFalse(directories.isEmpty, "\(name) gives no build directory")
            // A blank directory is a prefix of every path, so a case carrying
            // one would sweep an entire container — that was a real hole in
            // the rule, found by review. One case tests it ON PURPOSE and
            // says so in its name; anything else with a blank is a mistake.
            if !name.contains("blank build directory") {
                for directory in directories {
                    XCTAssertFalse(
                        directory.isEmpty,
                        "\(name) carries a blank build directory, which matches everything"
                    )
                }
            }
            // A case that only some platforms can answer must SAY so, and
            // may name only evidence a platform can genuinely lack.
            if let needs = oneCase["needsEvidence"] as? [String] {
                XCTAssertFalse(needs.isEmpty, "\(name) has an empty needsEvidence")
                for evidence in needs {
                    XCTAssertEqual(
                        evidence, "workingDirectory",
                        "\(name) excuses a runner from '\(evidence)', which every platform "
                            + "can see; the only evidence a platform genuinely lacks is a "
                            + "working directory, and Windows is the platform"
                    )
                }
            }
            let snapshot: [[String: Any]] = try XCTUnwrap(
                oneCase["snapshot"] as? [[String: Any]], "\(name) has no process snapshot"
            )
            XCTAssertFalse(snapshot.isEmpty, "\(name) has an empty snapshot")
            let pids: Set<Int> = Set(snapshot.compactMap { process in process["pid"] as? Int })
            XCTAssertEqual(pids.count, snapshot.count, "\(name) reuses a process id")
            let stops: [Int] = try XCTUnwrap(oneCase["stops"] as? [Int], "\(name) has no verdict")
            for stopped in stops {
                XCTAssertTrue(
                    pids.contains(stopped),
                    "\(name) expects pid \(stopped) to be stopped and its snapshot has no such process"
                )
            }
        }
        XCTAssertEqual(
            modesSeen, ["everything", "servingOnly"],
            "both questions must be covered: what `--stop` reclaims, and what a build for "
                + "publishing removes from its own way"
        )
    }

    // MARK: - What a window lets go of when it changes working folder

    /// Runs `workingFolderSelection` against the real model — GitHub issue
    /// #93.
    ///
    /// The folders are labels the case list names and this suite
    /// materialises, and a selection is written by its KIND and the folder
    /// whose course it means rather than by the string the mac happens to
    /// store it as. That spelling is pinned in no contract and must not
    /// become pinned by accident here.
    func testAWindowLetsGoOfTheOldFolderAsTheContractSays() throws {
        let rule: [String: Any] = try Self.section("workingFolderSelection")
        let cases: [[String: Any]] = try XCTUnwrap(rule["cases"] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty, "shared-rules.json carries no workingFolderSelection cases")

        // Every folder made here, so the clean-up can find them all however
        // many a case asked for.
        var everyFolderMade: [URL] = []
        defer {
            for folder in everyFolderMade {
                try? FileManager.default.removeItem(at: folder)
            }
        }

        for oneCase in cases {
            let name: String = try XCTUnwrap(oneCase["name"] as? String)
            XCTAssertNotNil(oneCase["why"] as? String, "\(name) does not say why it exists")

            // Fresh folders for EVERY case, never shared across the loop.
            // One of these cases deletes a course from the folder it starts
            // in, and a cache would hand the damaged folder to whatever ran
            // next — so the data file would be silently order-dependent, and
            // would pass only for as long as the destructive case stayed
            // last. Materialising is a copy of three stub launchers and one
            // config file; correctness is worth far more than that.
            var foldersByLabel: [String: URL] = [:]
            func folder(labelled label: String) throws -> URL {
                if let existing = foldersByLabel[label] {
                    return existing
                }
                let made: URL = try FixtureWorkspace.materialize()
                everyFolderMade.append(made)
                if label == "folderBEmpty" {
                    try FileManager.default.removeItem(at: try courseDirectory(in: made))
                }
                foldersByLabel[label] = made
                return made
            }

            let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
            workspace.chooseWorkspace(
                at: try folder(labelled: try XCTUnwrap(oneCase["startIn"] as? String))
            )

            let wanted: [String: Any] = try XCTUnwrap(oneCase["select"] as? [String: Any])
            let code: String = try courseDirectory(
                in: try folder(labelled: try XCTUnwrap(wanted["courseIn"] as? String))
            ).lastPathComponent
            let selection: SidebarSelection
            switch try XCTUnwrap(wanted["kind"] as? String) {
            case "course":
                selection = .course(code)
            case "section":
                selection = .section(code, try XCTUnwrap(wanted["section"] as? Int))
            default:
                XCTFail("\(name) asks for a kind of selection this suite does not know")
                continue
            }
            workspace.selection = selection
            XCTAssertNotNil(workspace.selectedCourse, "\(name): the course it selects should be there")

            let then: [String: Any] = try XCTUnwrap(oneCase["then"] as? [String: Any])
            if let label = then["pointAt"] as? String {
                workspace.chooseWorkspace(at: try folder(labelled: label))
            } else if then["removeTheSelectedCourseAndReload"] as? Bool == true {
                try FileManager.default.removeItem(
                    at: try courseDirectory(in: try XCTUnwrap(workspace.workspaceURL))
                )
                workspace.reloadCourses()
            } else {
                XCTFail("\(name) asks for something this suite does not know how to do")
                continue
            }

            switch try XCTUnwrap(oneCase["expect"] as? String) {
            case "cleared":
                XCTAssertNil(workspace.selection, name)
            case "unchanged":
                XCTAssertEqual(workspace.selection, selection, name)
            default:
                XCTFail("\(name) expects an outcome this suite does not know")
                continue
            }
            if let namesACourse = oneCase["expectNamesALoadedCourse"] as? Bool {
                XCTAssertEqual(workspace.selectedCourse != nil, namesACourse, name)
            }
        }
    }

    /// The one course folder inside a fixture working folder.
    private func courseDirectory(in workingFolder: URL) throws -> URL {
        let courses: URL = workingFolder.appendingPathComponent("courses")
        let entries: [URL] = try FileManager.default.contentsOfDirectory(
            at: courses, includingPropertiesForKeys: nil, options: [.skipsHiddenFiles]
        )
        return try XCTUnwrap(entries.first, "the fixture working folder has no course in it")
    }

    // The launcher's own half of this — that `preview.sh` delegates to the
    // shared rule, keeps no sweep of its own, and pipes the code in rather
    // than naming a path baked into the image — is asserted ONCE, in
    // `scripts/test_stop_preview.py` (`ThereIsOnlyOneCopyOfTheRule`), which
    // runs in `verify.sh` beside the rule it protects. It was asserted here
    // too for a while; two gates checking the same three substrings of the
    // same file is the shape that drifts, and the toolchain's gate is the
    // right home for a claim about a toolchain file.

    /// What the contract calls one outcome kind.
    ///
    /// ONE exhaustive switch, walked by the kinds test AND the sentences test,
    /// so a kind added to the enum cannot compile until somebody has given it
    /// a contract key — and then both tests reach it at once. Two lists, one
    /// per test, is what let `tooLateToRun` land unpinned.
    static func contractKey(for kind: ScheduledPublishOutcome.Kind) -> String {
        switch kind {
        case .neededAnAnswer: return "neededAnAnswer"
        case .buildNeededAnAnswer: return "buildNeededAnAnswer"
        case .buildDidNotFinish: return "buildDidNotFinish"
        case .didNotFinish: return "didNotFinish"
        case .succeeded: return "succeeded"
        case .tooLateToRun: return "tooLateToRun"
        case .courseWasBusy: return "courseWasBusy"
        case .couldNotRunAsSetNow: return "couldNotRunAsSetNow"
        case .earlierDeployStillWorking: return "earlierDeployStillWorking"
        }
    }

    static func section(_ name: String) throws -> [String: Any] {
        let url: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts/shared-rules.json")
        let all: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any]
        )
        return try XCTUnwrap(all[name] as? [String: Any], "No \(name) in shared-rules.json")
    }

    /// One adoption, as `adoptSkeletonStructure()` performs it: the rule that
    /// predates this one still holds, so a folder list the teacher has changed
    /// is never overwritten and no snapshot is taken.
    private func adopt(
        forCode code: String,
        takingExampleContent: Bool,
        into lists: inout WizardStructure.Lists,
        snapshot: inout WizardStructure.Lists?
    ) {
        guard let adoptable = SkeletonCatalog.structureToAdopt(
            forCode: code,
            takingExampleContent: takingExampleContent, numbered: false,
            currentSharedFolders: lists.sharedFolders
        ) else {
            return
        }
        lists = WizardStructure.adopting(adoptable)
        snapshot = lists
    }

    /// `wizard.skeletonToggle` — the rule, its vocabulary and its cases.
    private static func skeletonToggleRules() throws -> [String: Any] {
        let wizard: [String: Any] = try SharedRulesContractTests.section("wizard")
        return try XCTUnwrap(wizard["skeletonToggle"] as? [String: Any],
                             "No skeletonToggle in shared-rules.json → wizard")
    }

    /// One case's five lists, with each symbol resolved as
    /// `wizard.skeletonToggle.symbols` says. A literal array means itself.
    private static func lists(
        from described: [String: Any],
        family: SkeletonCatalog.Family,
        vocabulary: [String: Any],
        caseName: String
    ) throws -> WizardStructure.Lists {
        return WizardStructure.Lists(
            sharedFolders: try list(
                described["sharedFolders"], slot: "sharedFolders",
                familyList: family.sharedFolders, family: family,
                vocabulary: vocabulary, caseName: caseName
            ),
            sharedFiles: try list(
                described["sharedFiles"], slot: "sharedFiles",
                familyList: family.sharedFiles, family: family,
                vocabulary: vocabulary, caseName: caseName
            ),
            perSectionFolders: try list(
                described["perSectionFolders"], slot: "perSectionFolders",
                familyList: family.perSectionFolders, family: family,
                vocabulary: vocabulary, caseName: caseName
            ),
            perSectionFiles: try list(
                described["perSectionFiles"], slot: "perSectionFiles",
                familyList: family.perSectionFiles, family: family,
                vocabulary: vocabulary, caseName: caseName
            ),
            gradedFolders: try list(
                described["gradedFolders"], slot: "gradedFolders",
                familyList: SkeletonCatalog.adoptedGradedFolders(for: family), family: family,
                vocabulary: vocabulary, caseName: caseName
            )
        )
    }

    /// One slot's value: an array is itself, a string is one of the
    /// contract's symbols.
    private static func list(
        _ described: Any?,
        slot: String,
        familyList: [String],
        family: SkeletonCatalog.Family,
        vocabulary: [String: Any],
        caseName: String
    ) throws -> [String] {
        if let literal = described as? [String] {
            return literal
        }
        let symbol: String = try XCTUnwrap(
            described as? String, "\(caseName): nothing said about \(slot)"
        )
        switch symbol {
        case "skeleton":
            return familyList
        case "skeletonReversed":
            return familyList.reversed()
        case "factory", "lcs":
            let set: [String: Any] = try XCTUnwrap(
                vocabulary[symbol] as? [String: Any], "\(caseName): no \(symbol) lists in the contract"
            )
            return try XCTUnwrap(
                set[slot] as? [String],
                "\(caseName): the contract has no \(symbol) list for \(slot), so the symbol means nothing here"
            )
        case "lcsFlippedFromSkeleton":
            let factory: [String: Any] = try XCTUnwrap(vocabulary["factory"] as? [String: Any])
            let lcs: [String: Any] = try XCTUnwrap(vocabulary["lcs"] as? [String: Any])
            return WizardDefaults.switchingFactoryItems(
                in: familyList,
                toFactory: try XCTUnwrap(lcs[slot] as? [String]),
                fromFactory: try XCTUnwrap(factory[slot] as? [String])
            )
        default:
            XCTFail("\(caseName): unknown list symbol \"\(symbol)\" for \(slot)")
            return []
        }
    }
}

/// The contract's record of the machine's name
/// (`specialNames.platformWording.machine`, #418), read for any test that
/// compares one of the app's sentences with a contract sentence written with
/// `{machine}`. Not isolated to the main actor, so every test can use it.
nonisolated enum MachineWordContract {

    // MARK: - Functions

    /// A contract sentence with the CONTRACT's word for this machine put in —
    /// what a test compares the app's own sentence with. Read from the
    /// contract rather than from `MachineWord`, so a wrong word in the app is
    /// red rather than agreed with.
    static func filledWithTheMachine(_ template: String) throws -> String {
        let machine: [String: Any] = try machineRecord()
        let placeholder: String = try XCTUnwrap(machine["placeholder"] as? String)
        let word: String = try XCTUnwrap(machine["mac"] as? String)
        return template.replacingOccurrences(of: placeholder, with: word)
    }

    /// `specialNames.platformWording.machine`.
    static func machineRecord() throws -> [String: Any] {
        let url: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts/shared-rules.json")
        let all: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any]
        )
        let specialNames: [String: Any] = try XCTUnwrap(all["specialNames"] as? [String: Any])
        let platformWording: [String: Any] = try XCTUnwrap(specialNames["platformWording"] as? [String: Any])
        return try XCTUnwrap(platformWording["machine"] as? [String: Any], "No platformWording.machine")
    }
}
