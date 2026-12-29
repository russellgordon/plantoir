import XCTest
@testable import QuartzTeachers

/// What greys Deploy, and the banner that says why (#1129): every case of
/// `contracts/shared-rules.json` → `deployTokens.deployGreyed`.
@MainActor
final class DeployAccountNeedTests: XCTestCase {

    // MARK: - Functions

    func section() throws -> [String: Any] {
        let tokens: [String: Any] = try SharedRulesContractTests.section("deployTokens")
        return try XCTUnwrap(tokens["deployGreyed"] as? [String: Any])
    }

    func testEveryGreyingCase() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try section()["cases"] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let tokens: [String: String] = try XCTUnwrap(testCase["tokens"] as? [String: String])
            let need: DeployAccountNeed? = DeployAccountNeed.first(
                deployTypes: try XCTUnwrap(testCase["destinations"] as? [String]),
                accountID: try XCTUnwrap(testCase["accountID"] as? String),
                cloudflareToken: try XCTUnwrap(DeployAccountNeed.TokenState(rawValue: tokens["cloudflare"] ?? "")),
                netlifyToken: try XCTUnwrap(DeployAccountNeed.TokenState(rawValue: tokens["netlify"] ?? "")),
                githubToken: DeployAccountNeed.TokenState(rawValue: tokens["github"] ?? "") ?? .unknown
            )
            let expect: [String: Any] = try XCTUnwrap(testCase["expect"] as? [String: Any])
            XCTAssertEqual(need != nil, expect["greyed"] as? Bool, name)
            XCTAssertEqual(need?.kind.rawValue, expect["banner"] as? String, name)
            if let need {
                XCTAssertEqual(need.destination.serviceName, expect["service"] as? String, name)
            }
        }
    }

    func testTheBannersAreTheContracts() throws {
        let banners: [String: [String]] = try XCTUnwrap(try section()["banners"] as? [String: [String]])
        XCTAssertEqual(banners.count, DeployAccountNeed.Kind.allCases.count)
        for kind in DeployAccountNeed.Kind.allCases {
            let words: (title: String, message: String) = DeployAccountNeed.words(for: kind)
            XCTAssertEqual(banners[kind.rawValue], [words.title, words.message], kind.rawValue)
            let need: DeployAccountNeed = DeployAccountNeed(kind: kind, destination: .netlify)
            XCTAssertFalse((need.title + need.message).contains("{"), kind.rawValue)
        }
    }

    /// A token that cannot use the account has a state of its own (ruling
    /// 209.2), and an answer that is no answer never greys Deploy.
    func testTheStateEachAnswerLeaves() {
        func state(_ answer: String, _ problem: String? = nil) -> DeployAccountNeed.TokenState {
            return DeployAccountNeed.tokenState(
                from: DeployTokenAnswer(saved: true, answer: answer, endsOn: nil, problem: problem, unreachable: [])
            )
        }
        XCTAssertEqual(state("notSaved"), .notSaved)
        XCTAssertEqual(state("accepted"), .saved)
        XCTAssertEqual(state("refused", "tokenExpired"), .refused)
        XCTAssertEqual(state("refused", "tokenCannotUseAccount"), .cannotUseAccount)
        XCTAssertEqual(state("unheard"), .unknown)
        XCTAssertEqual(state(DeployTokenAnswer.notAnsweredWord), .unknown)
    }

    // MARK: - What is known about the tokens

    func answer(_ word: String, saved: Bool, problem: String? = nil) -> DeployTokenAnswer {
        return DeployTokenAnswer(saved: saved, answer: word, endsOn: nil, problem: problem, unreachable: [])
    }

    /// The store's "there is one" never takes back a refusal, no answer is
    /// never "not saved", and a failed save says nothing of the saved token.
    func testWhatAnAnswerLeavesKnown() {
        let stored: DeployTokenAnswer = answer("notChecked", saved: true)
        XCTAssertEqual(DeployTokenStates.state(after: stored, from: .unknown), .saved)
        XCTAssertEqual(DeployTokenStates.state(after: stored, from: .notSaved), .saved)
        XCTAssertEqual(DeployTokenStates.state(after: stored, from: .refused), .refused)
        XCTAssertEqual(DeployTokenStates.state(after: answer("accepted", saved: true), from: .refused), .saved)
        XCTAssertEqual(DeployTokenStates.state(after: answer("notSaved", saved: false), from: .saved), .notSaved)
        XCTAssertEqual(DeployTokenStates.state(after: answer("unheard", saved: false), from: .unknown), .unknown)
        XCTAssertEqual(DeployTokenStates.state(after: answer("unheard", saved: true), from: .saved), .saved)
        XCTAssertEqual(DeployTokenStates.state(after: answer("unheard", saved: true), from: .notSaved), .unknown)
        XCTAssertEqual(DeployAccountNeed.tokenState(from: answer("refused", saved: false, problem: "tokenRefused")), .unknown)
        XCTAssertEqual(DeployAccountNeed.tokenState(from: answer("accepted", saved: false, problem: "couldNotSave")), .unknown)
    }

    /// Ruling 209.3: what is remembered across a quit, from the contract's
    /// own cases. Opening the app again is a new `DeployTokenStates` on the
    /// same store of settings.
    func testWhatIsRememberedAcrossAQuit() throws {
        let remembered: [String: Any] = try XCTUnwrap(try section()["remembered"] as? [String: Any])
        let keys: [String: String] = try XCTUnwrap(remembered["keys"] as? [String: String])
        let words: [String] = try XCTUnwrap(remembered["words"] as? [String])
        let cases: [[String: Any]] = try XCTUnwrap(remembered["cases"] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let service: String = try XCTUnwrap(testCase["service"] as? String, name)
            let destination: DeployTokenDestination = try XCTUnwrap(DeployTokenDestination(rawValue: service), name)
            let store: UserDefaults = TestDefaults.make()
            var states: DeployTokenStates = DeployTokenStates(keptIn: store)
            for step in try XCTUnwrap(testCase["steps"] as? [Any], name) {
                if let said = step as? [String: Any] {
                    let given: DeployTokenAnswer = answer(
                        try XCTUnwrap(said["answer"] as? String, name),
                        saved: try XCTUnwrap(said["saved"] as? Bool, name),
                        problem: said["problem"] as? String
                    )
                    states.learn(given, for: destination)
                } else if step as? String == "quit" {
                    states = DeployTokenStates(keptIn: store)
                } else {
                    XCTAssertEqual(step as? String, "accountIDChanged", name)
                    states.accountIDChanged()
                }
            }
            XCTAssertEqual(states.tokens.state(of: destination).rawValue, testCase["expect"] as? String, name)
            // One word for a service, never anything else.
            for (keptFor, key) in keys {
                let kept: String? = store.string(forKey: key)
                if keptFor == service && words.contains(states.tokens.state(of: destination).rawValue) {
                    XCTAssertEqual(kept, states.tokens.state(of: destination).rawValue, name)
                } else {
                    XCTAssertNil(kept, name)
                }
            }
        }
    }

    /// Another process (an assistant's own) sees what the app has learned
    /// since: a refusal, and one that was taken back.
    func testAReadingBeginsFromWhatIsKeptNow() async throws {
        let folder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("token-states-" + UUID().uuidString, isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        defer {
            try? FileManager.default.removeItem(at: folder)
        }
        try Data("#!/bin/bash\n".utf8).write(to: folder.appendingPathComponent("deploy.sh"))
        let store: UserDefaults = TestDefaults.make()
        let app: DeployTokenStates = DeployTokenStates(keptIn: store)
        let assistants: DeployTokenStates = DeployTokenStates(keptIn: store)
        let stored: DeployTokenAnswer = answer("notChecked", saved: true)
        assistants.runLauncher = { _, _ in
            return stored
        }
        app.learn(answer("refused", saved: true, problem: "tokenRefused"), for: .netlify)
        await assistants.read(in: folder)
        XCTAssertEqual(assistants.tokens, SavedDeployTokens(cloudflare: .saved, netlify: .refused, github: .saved))
        app.learn(answer("accepted", saved: true), for: .netlify)
        await assistants.read(in: folder)
        XCTAssertEqual(assistants.tokens, SavedDeployTokens(cloudflare: .saved, netlify: .saved, github: .saved))
    }

    /// An assistant's own process reads what is remembered and never writes it
    /// (`deployGreyed.remembered.rule`): only the app does.
    func testAnAssistantsOwnProcessNeverWritesWhatIsRemembered() {
        let store: UserDefaults = TestDefaults.make()
        let app: DeployTokenStates = DeployTokenStates(keptIn: store)
        app.learn(answer("refused", saved: true, problem: "tokenRefused"), for: .netlify)
        let assistants: DeployTokenStates = DeployTokenStates(keptIn: store)
        let wasServing: Bool = AssistMCPServer.isServing
        AssistMCPServer.isServing = true
        defer {
            AssistMCPServer.isServing = wasServing
        }
        assistants.learn(answer("notSaved", saved: false), for: .netlify)
        assistants.learn(answer("refused", saved: true, problem: "tokenRefused"), for: .cloudflare)
        XCTAssertEqual(assistants.tokens, SavedDeployTokens(cloudflare: .refused, netlify: .notSaved))
        XCTAssertEqual(store.string(forKey: "netlifyTokenNotWorking"), "refused")
        XCTAssertNil(store.string(forKey: "cloudflareTokenNotWorking"))
    }

    /// The unit tests' own app-wide states remember nothing on this Mac.
    func testTheAppsOwnStatesKeepNothingUnderTests() {
        XCTAssertFalse(DeployTokenStates.shared.remembers)
    }

    /// A stored change of the Account ID is told once, by the commit and by
    /// an Undo alike; what is only typed is not.
    func testAStoredChangeOfTheAccountIDIsTold() {
        let store: PreferenceStore = TestDefaults.makeStore()
        let settings: AppSettings = AppSettings(store: store)
        var timesTold: Int = 0
        settings.whenTheAccountIDChanges = {
            timesTold += 1
        }
        settings.cloudflareAccountID = String(repeating: "a", count: 32)
        XCTAssertEqual(timesTold, 0, "typed, not stored")
        settings.commitCloudflareAccountID()
        XCTAssertEqual(timesTold, 1)
        settings.commitCloudflareAccountID()
        XCTAssertEqual(timesTold, 1, "nothing changed")
        TestDefaults.open(store).set(String(repeating: "b", count: 32), forKey: AppSettings.cloudflareAccountIDKey)
        XCTAssertEqual(settings.cloudflareAccountID, String(repeating: "b", count: 32))
        XCTAssertEqual(timesTold, 2, "as an Undo stores it")
    }

    /// The store is asked for every service with no network action, and an
    /// answer the pane got meanwhile is not overwritten.
    func testReadingAsksTheStoreAloneAndNeverUndoesTheSettingsPane() async throws {
        let folder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("token-states-" + UUID().uuidString, isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        defer {
            try? FileManager.default.removeItem(at: folder)
        }
        let states: DeployTokenStates = DeployTokenStates()
        var asked: [[String]] = []
        states.runLauncher = { _, arguments in
            asked.append(arguments)
            if arguments.contains("netlify") {
                states.learn(DeployTokenAnswer(saved: true, answer: "accepted", endsOn: nil, problem: nil, unreachable: []), for: .netlify)
            }
            return DeployTokenAnswer(saved: false, answer: "notSaved", endsOn: nil, problem: nil, unreachable: [])
        }
        await states.read(in: folder)
        XCTAssertEqual(asked, [], "a folder with no launcher is not asked")
        try Data("#!/bin/bash\n".utf8).write(to: folder.appendingPathComponent("deploy.sh"))
        await states.read(in: folder)
        XCTAssertEqual(asked, [
            ["--token", "saved", "--target", "netlify"], ["--token", "saved", "--target", "cloudflare"],
            ["--token", "saved", "--target", "github"],
        ])
        XCTAssertEqual(states.tokens, SavedDeployTokens(cloudflare: .notSaved, netlify: .saved, github: .notSaved))
    }

    // MARK: - One rule for every way to deploy

    func testTheButtonTheScheduleAndTheAssistantAskOneRule() throws {
        let tokens: SavedDeployTokens = SavedDeployTokens(cloudflare: .notSaved, netlify: .saved)
        let account: String = "0123456789abcdef0123456789abcdef"
        let need: DeployAccountNeed = DeployAccountNeed(kind: .tokenMissing, destination: .cloudflare)
        XCTAssertEqual(need.asText, "Plantoir needs your Cloudflare token to deploy. Add it in Settings.")
        XCTAssertFalse(DeployAccountNeed(kind: .accountIDNotRight, destination: .cloudflare).asText.contains("\n"))

        let configuration: CourseConfiguration = CourseConfiguration(
            values: ["course_code": "ICS3U", "deploy_target": "cloudflare_pages"], lastSavedData: Data()
        )
        let course: Course = Course(
            code: "ICS3U", directoryURL: FileManager.default.temporaryDirectory, configuration: configuration
        )
        XCTAssertEqual(
            MultiDestinationDeployRunner.refusalReason(
                destinations: configuration.allDeployDestinations, cloudflareAccountID: account, tokens: tokens
            ), need.asText
        )
        let refusal: ScheduledDeployRefusal? = ScheduledDeploy.destinationRefusal(
            course: course, sectionNumber: 1, cloudflareAccountID: account, tokens: tokens
        )
        XCTAssertEqual(refusal, .tokenMissing(need: need))
        XCTAssertEqual(refusal?.sentence(course: course, section: 1), need.asText)

        let run: SectionDeployRun = SectionDeployRun()
        XCTAssertFalse(SectionDetailView.deployIsAvailable(
            run: run, folderPath: nil, courseCode: "ICS3U", sectionNumber: 1, isBeingCopied: false,
            folderIsGettingReady: false, heldElsewhere: false, deployFoldersAreUsable: true, accountNeed: need
        ))
        XCTAssertEqual(SectionDetailView.deployHelp(
            folderReadinessReason: nil, heldElsewhere: false, courseCode: "ICS3U", accountNeed: need
        ), need.title)
    }

    /// What Deploy's help says when more than one thing greys it
    /// (`deployGreyed.helpOrder`), and that each greys it. MUST FAIL with the
    /// order of `deployHelp` changed.
    func testEveryHelpOrderCase() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try section()["helpOrderCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 6)
        let notReadyReason: String = "The folder is not ready."
        let run: SectionDeployRun = SectionDeployRun()
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let isNotReady: Bool = try XCTUnwrap(testCase["notReady"] as? Bool, name)
            let isHeld: Bool = try XCTUnwrap(testCase["heldElsewhere"] as? Bool, name)
            let foldersAreUsable: Bool = try XCTUnwrap(testCase["foldersUsable"] as? Bool, name)
            var need: DeployAccountNeed? = nil
            if let banner = testCase["banner"] as? String {
                need = DeployAccountNeed(
                    kind: try XCTUnwrap(DeployAccountNeed.Kind(rawValue: banner), name), destination: .cloudflare
                )
            }

            let expectedHelp: String
            switch try XCTUnwrap(testCase["help"] as? String, name) {
            case "notReady":
                expectedHelp = notReadyReason
            case "heldElsewhere":
                expectedHelp = SectionDetailView.deployIsHeldElsewhere(course: "ICS3U")
            case "deployFolderGone":
                expectedHelp = CourseSettingsWording.deployFolderGone
            case "bannerTitle":
                expectedHelp = try XCTUnwrap(need, name).title
            case let other:
                XCTFail("\(name): no such help as \(other)")
                continue
            }
            XCTAssertEqual(SectionDetailView.deployHelp(
                folderReadinessReason: isNotReady ? notReadyReason : nil, heldElsewhere: isHeld,
                courseCode: "ICS3U", deployFoldersAreUsable: foldersAreUsable, accountNeed: need
            ), expectedHelp, name)
            XCTAssertEqual(SectionDetailView.deployIsAvailable(
                run: run, folderPath: nil, courseCode: "ICS3U", sectionNumber: 1, isBeingCopied: false,
                folderIsGettingReady: isNotReady, heldElsewhere: isHeld, deployFoldersAreUsable: foldersAreUsable,
                accountNeed: need
            ), testCase["deployAvailable"] as? Bool, name)
        }
    }

    /// `tokens` has a default, for a run with no app; so every place in the
    /// app that decides is checked to hand over what is known.
    func testEveryWayToDeployHandsOverTheTokens() throws {
        let places: [(file: String, times: Int)] = [
            ("Views/Section/SectionDetailView.swift", 2),
            ("Views/Section/SectionDetailVerbs.swift", 1),
            ("Views/Section/SectionDetailDeployAccount.swift", 1),
            ("Views/Section/ScheduleDeploySheet.swift", 2),
            ("Models/Assist/AssistToolRunner.swift", 1),
            ("Models/Assist/AssistSiteWork.swift", 1),
            ("Models/WorkspaceModel+UndoDeployOffer.swift", 1),
        ]
        for place in places {
            let source: String = try DeployAccountNeedTests.source(place.file)
            XCTAssertEqual(
                source.components(separatedBy: "tokens: DeployTokenStates.shared.tokens").count - 1, place.times, place.file
            )
        }
        let section: String = try DeployAccountNeedTests.source("Views/Section/SectionDetailView.swift")
        XCTAssertTrue(section.contains("result.isAboutTheDestination, !result.isAboutAnAccount"),
                      "a missing account is an alert again")
    }

    // MARK: - The row, the box, the banner and the launcher's words

    func testEveryAccountRowCaseAndWord() throws {
        let row: [String: Any] = try part("accountRow")
        XCTAssertEqual(row["label"] as? String, DeployAccountWording.rowLabel)
        XCTAssertEqual(row["connected"] as? String, DeployAccountWording.rowConnected)
        XCTAssertEqual(row["notSetUp"] as? String, DeployAccountWording.rowNotSetUp)
        XCTAssertEqual(row["explanation"] as? String, DeployAccountWording.rowExplanation)
        XCTAssertEqual(row["explanationBoth"] as? String, DeployAccountWording.rowExplanationBoth)
        XCTAssertEqual(row["explanationButton"] as? String, DeployAccountWording.rowExplanationButton)
        let cases: [[String: Any]] = try XCTUnwrap(row["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 11)
        for testCase in cases {
            let destination: DeployTokenDestination = try service(testCase["destination"])
            var expected: String?
            if let key = testCase["expect"] as? String {
                expected = DeployTokenWording.filled(
                    try XCTUnwrap(row[key] as? String), ["service": destination.serviceName]
                )
            }
            let state: DeployAccountNeed.TokenState = try XCTUnwrap(
                DeployAccountNeed.TokenState(rawValue: testCase["token"] as? String ?? "")
            )
            // The other service's token is never what the row speaks of.
            var tokens: SavedDeployTokens = SavedDeployTokens(cloudflare: .notSaved, netlify: .notSaved)
            if destination == .netlify {
                tokens.netlify = state
            } else {
                tokens.cloudflare = state
            }
            XCTAssertEqual(DeployAccountWording.rowValue(
                for: destination,
                accountID: try XCTUnwrap(testCase["accountID"] as? String),
                tokens: tokens
            ), expected, testCase["name"] as? String ?? "")
        }
    }

    func testTheAccountRowsExplanationNamesTheCoursesServices() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try part("accountRow")["explanationCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 5)
        for testCase in cases {
            let types: [String] = try XCTUnwrap(testCase["destinations"] as? [String])
            XCTAssertEqual(
                DeployAccountWording.rowExplanation(for: try service(testCase["row"]), deployTypes: types),
                testCase["expect"] as? String, "\(types)"
            )
        }
    }

    /// Netlify has the row too, as the first destination and as one more
    /// (ruling 154), and only where the view shows account rows at all.
    func testNetlifyHasAnAccountRowWhereverItIsChosen() throws {
        let source: String = try DeployAccountNeedTests.source("Views/CourseSettings/PublishingChoiceView.swift")
        XCTAssertEqual(source.components(separatedBy: "DeployAccountRow(destination: .netlify").count - 1, 2)
        XCTAssertEqual(source.components(separatedBy: "DeployAccountRow(destination: .cloudflare").count - 1, 1)
        XCTAssertTrue(source.contains("if deployTarget == \"netlify\" && showsTheAccountRow {"))
        XCTAssertTrue(source.contains("showsNetlifyNote && showsTheAccountRow {"))
        let row: DeployAccountRow = DeployAccountRow(destination: .netlify, deployTypes: ["netlify"])
        XCTAssertEqual(
            row.explanation,
            "Plantoir uses one Netlify account for all your courses. You set it up once, in Settings."
        )
    }

    private func service(_ deployType: Any?) throws -> DeployTokenDestination {
        var found: DeployTokenDestination?
        for destination in DeployTokenDestination.allCases {
            if destination.deployTargetType == deployType as? String {
                found = destination
            }
        }
        return try XCTUnwrap(found, "the contract names a service this test does not know")
    }

    func testEveryAccountIDBoxCase() throws {
        let box: [String: Any] = try part("accountIDBox")
        XCTAssertEqual(box["sentence"] as? String, DeployingSettingsView.accountIDSentence)
        let cases: [[String: Any]] = try XCTUnwrap(box["markedCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 7)
        for testCase in cases {
            let typed: String = try XCTUnwrap(testCase["typed"] as? String)
            let ended: Bool = try XCTUnwrap(testCase["editHasEnded"] as? Bool)
            XCTAssertEqual(
                DeployingSettingsView.problem(with: typed, editHasEnded: ended) != nil,
                testCase["marked"] as? Bool, "\(typed), ended \(ended)"
            )
        }
    }

    /// A redraw asks for the saved settings several times; they are decoded
    /// once, and again only when the file's content changes.
    func testTheSavedSettingsAreDecodedOncePerChange() throws {
        let file: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("saved-copy-\(UUID().uuidString).json")
        defer {
            try? FileManager.default.removeItem(at: file)
        }
        try Data(#"{"course_code": "ICS3U", "deploy_target": "netlify"}"#.utf8).write(to: file)
        let configuration: CourseConfiguration = try CourseConfiguration(contentsOf: file)
        let first: CourseConfiguration = try XCTUnwrap(configuration.savedCopy)
        XCTAssertTrue(configuration.savedCopy === first)
        XCTAssertEqual(configuration.savedDeployDestinations?.first?.type, "netlify")
        try Data(#"{"course_code": "ICS3U", "deploy_target": "cloudflare"}"#.utf8).write(to: file)
        try configuration.reloadFromDisk(url: file)
        XCTAssertFalse(configuration.savedCopy === first)
        XCTAssertEqual(configuration.savedDeployDestinations?.first?.type, "cloudflare")
    }

    func testTheCustomAddressBanner() throws {
        let banner: [String: Any] = try part("customAddressNotValid")
        XCTAssertEqual(banner["title"] as? String, DeployAccountWording.customAddressTitlePattern)
        XCTAssertEqual(banner["message"] as? String, DeployAccountWording.customAddressMessage)
        XCTAssertEqual(banner["button"] as? String, DeployAccountWording.customAddressButton)
        XCTAssertEqual(
            DeployAccountWording.customAddressTitle(course: "ICS3U", section: 1),
            "ICS3U Section 1’s custom domain isn’t valid."
        )
        // The banner's button says where it goes, in the ruling's words (154).
        XCTAssertEqual(DeployAccountWording.customAddressButton, "Open Course Settings")
        let folder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("custom-domain-banner-\(UUID().uuidString)")
        let records: URL = folder.appendingPathComponent(".netlify_sites")
        try FileManager.default.createDirectory(at: records, withIntermediateDirectories: true)
        defer {
            try? FileManager.default.removeItem(at: folder)
        }
        for (address, isWrong) in [("ics3u", true), ("ics3u.school.ca", false), ("", false)] {
            let configuration: CourseConfiguration = CourseConfiguration(values: [
                "course_code": "ICS3U", "deploy_target": "netlify",
                "custom_domains": ["sections": ["section1": ["netlify": address]]],
            ], lastSavedData: Data())
            let course: Course = Course(code: "ICS3U", directoryURL: folder, configuration: configuration)
            let record: URL = records.appendingPathComponent("section1.json")
            XCTAssertFalse(SectionDetailView.hasDeployedWithACustomAddressThatCannotBeOne(
                configuration, course: course, section: 1
            ), "nothing has been deployed: \(address)")
            try Data("{}".utf8).write(to: record)
            XCTAssertEqual(SectionDetailView.hasDeployedWithACustomAddressThatCannotBeOne(
                configuration, course: course, section: 1
            ), isWrong, address)
            try FileManager.default.removeItem(at: record)
        }
    }

    /// A deploy the teacher watches never stops to ask for a token: the
    /// launcher is told so, and its two lines reach the teacher joined.
    func testADeployInTheAppNeverAsksForAToken() throws {
        let partWay: [String: Any] = try part("partWay")
        XCTAssertEqual(partWay["flag"] as? String, DeployCommand.accountsFromSettingsFlag)
        XCTAssertEqual(partWay["lines"] as? [String], DeployAccountWording.partWayLines)
        let watched: [String] = DeployCommand.arguments(
            courseCode: "ICS3U", sectionNumber: 1,
            destination: CourseConfiguration.DeployDestination(type: "netlify", path: ""),
            cloudflareAccountID: "", accountsFromSettings: true
        )
        XCTAssertEqual(watched, ["ICS3U", "1", "--accounts-from-settings", "--target", "netlify"])
        let runner: String = try DeployAccountNeedTests.source("Scripting/MultiDestinationDeployRunner.swift")
        XCTAssertTrue(runner.contains("accountsFromSettings: !unattended"))
        XCTAssertEqual(
            FailureExplainer.explanation(in: "Checking…\n❌ Plantoir needs your Netlify token to deploy.\n   Add it in Settings.\n"),
            "Plantoir needs your Netlify token to deploy. Add it in Settings."
        )
    }

    func part(_ key: String) throws -> [String: Any] {
        let tokens: [String: Any] = try SharedRulesContractTests.section("deployTokens")
        return try XCTUnwrap(tokens[key] as? [String: Any])
    }

    static func source(_ path: String) throws -> String {
        return try AccessibilityNamesTests.source(path)
    }
}
