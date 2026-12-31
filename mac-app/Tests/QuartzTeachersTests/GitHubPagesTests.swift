import XCTest
@testable import QuartzTeachers

/// GitHub Pages as a third web host (#669): `contracts/shared-rules.json` ->
/// `githubPages`. No test here reaches GitHub or runs a real deploy.
@MainActor
final class GitHubPagesTests: XCTestCase {

    // MARK: - Functions

    func rules() throws -> [String: Any] {
        return try SharedRulesContractTests.section("githubPages")
    }

    func words() throws -> [String: Any] {
        return try XCTUnwrap(try rules()["words"] as? [String: Any])
    }

    func configuration(primary: String, additional: [String] = []) throws -> CourseConfiguration {
        var entries: [[String: Any]] = []
        for type in additional {
            entries.append(["type": type])
        }
        let values: [String: Any] = [
            "course_code": "ICS3U", "deploy_target": primary, "additional_deploy_targets": entries,
        ]
        let url: URL = FileManager.default.temporaryDirectory.appendingPathComponent("github-\(UUID().uuidString).json")
        try JSONSerialization.data(withJSONObject: values).write(to: url)
        defer {
            try? FileManager.default.removeItem(at: url)
        }
        return try CourseConfiguration(contentsOf: url)
    }

    static func source(_ path: String) throws -> String {
        let root: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        return try String(contentsOf: root.appendingPathComponent("QuartzTeachers/" + path), encoding: .utf8)
    }

    // MARK: - The token's sheet

    func testTheSheetSaysWhatThePageSays() throws {
        let words: [String: Any] = try words()
        let request: CredentialRequest = CredentialRequest.githubToken
        XCTAssertEqual(request.title, words["sheetTitle"] as? String)
        let paragraphs: [String] = try XCTUnwrap(words["sheetExplanation"] as? [String])
        XCTAssertEqual(request.explanation, paragraphs.joined(separator: "\n\n"))
        XCTAssertEqual(CredentialRequest.githubTokenSteps(endsInJune: false), words["sheetSteps"] as? [String])
        var said: [String] = []
        for (_, value) in words {
            if let sentence = value as? String {
                said.append(sentence)
            }
        }
        for sentence in [request.linkTitle, request.fieldLabel, request.fieldPlaceholder] {
            XCTAssertTrue(said.contains(sentence), sentence)
        }
        XCTAssertTrue(request.isSecret)
        XCTAssertEqual(DeployTokenDestination.github.credentialRequest, request)
    }

    func testTheLinkCarriesTheEndDateOnEachDay() throws {
        let token: [String: Any] = try XCTUnwrap(try rules()["token"] as? [String: Any])
        let link: [String: Any] = try XCTUnwrap(token["link"] as? [String: Any])
        var calendar: Calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = try XCTUnwrap(TimeZone(identifier: "America/Toronto"))
        let cases: [[String: Any]] = try XCTUnwrap(link["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 6)
        for testCase in cases {
            let day: String = try XCTUnwrap(testCase["today"] as? String)
            var numbers: [Int] = []
            for part in day.split(separator: "-") {
                numbers.append(try XCTUnwrap(Int(part)))
            }
            let today: Date = try XCTUnwrap(calendar.date(from: DateComponents(
                year: numbers[0], month: numbers[1], day: numbers[2], hour: 21
            )))
            let days: Int = try XCTUnwrap(testCase["days"] as? Int)
            XCTAssertEqual(GitHubTokenLink.daysUntilTheEndDate(from: today, calendar: calendar), days, day)
            let endsInJune: Bool = try XCTUnwrap(testCase["endsInJune"] as? Bool, day)
            XCTAssertEqual(GitHubTokenLink.endsInJune(from: today, calendar: calendar), endsInJune, day)
            let firstStep: Any? = endsInJune
                ? try words()["sheetFirstStepWhenItEndsInJune"]
                : (try words()["sheetSteps"] as? [String])?.first
            XCTAssertEqual(
                CredentialRequest.githubToken(today: today, calendar: calendar).steps.first, firstStep as? String, day
            )
            if day == "2026-12-28" {
                XCTAssertEqual(
                    CredentialRequest.githubToken(today: today, calendar: calendar).linkAddress?.absoluteString,
                    link["example"] as? String
                )
            }
        }
    }

    func testSaveWaitsForAToken() throws {
        for testCase in try XCTUnwrap(try rules()["saveCases"] as? [[String: Any]]) {
            XCTAssertEqual(
                CredentialRequestSheet.canSend(
                    try XCTUnwrap(testCase["box"] as? String), for: CredentialRequest.githubToken
                ),
                testCase["save"] as? Bool, String(describing: testCase)
            )
        }
    }

    // MARK: - Settings, and what each place calls it

    func testSettingsHasATokenRowUnderGitHubPagesLast() throws {
        let source: String = try GitHubPagesTests.source("Views/Settings/DeployingSettingsView.swift")
        let netlify: Range<String.Index> = try XCTUnwrap(source.range(of: "DeployTokenRows(panel: netlifyToken)"))
        let gitHub: Range<String.Index> = try XCTUnwrap(source.range(of: "DeployTokenRows(panel: githubToken)"))
        XCTAssertLessThan(netlify.lowerBound, gitHub.lowerBound)
        XCTAssertNotNil(source.range(of: "Text(\"GitHub Pages\")", range: gitHub.lowerBound..<source.endIndex))
        XCTAssertTrue(source.contains("checkAtOnce([cloudflareToken, netlifyToken, githubToken])"))
        XCTAssertEqual(DeployTokenStates.key(for: .github), "githubTokenNotWorking")
    }

    func testEveryPlaceCallsItByItsName() throws {
        let destination: CourseConfiguration.DeployDestination = CourseConfiguration.DeployDestination(
            type: "github_pages", path: ""
        )
        XCTAssertEqual(PublishingChoiceView.label(forDeployTargetType: "github_pages"), "GitHub Pages")
        XCTAssertEqual(DeployCommand.destinationDescription(for: destination), "GitHub Pages")
        XCTAssertEqual(AssistToolRunner.destinationName(of: destination), "GitHub Pages")
        let need: DeployAccountNeed = DeployAccountNeed(kind: .tokenMissing, destination: .github)
        XCTAssertEqual(ScheduledDeployRefusal.tokenMissing(need: need).destinationKind, "GitHub Pages")
        XCTAssertTrue(need.isAbout(destinationType: "github_pages"))
        XCTAssertEqual(UndoDeployStep.hostName("github_pages"), "GitHub")
    }

    func testTheAccountRowSaysGitHub() {
        var tokens: SavedDeployTokens = SavedDeployTokens(cloudflare: .saved, netlify: .saved, github: .notSaved)
        XCTAssertEqual(DeployAccountWording.rowValue(for: .github, accountID: "", tokens: tokens), "Not set up")
        tokens.github = .saved
        XCTAssertEqual(DeployAccountWording.rowValue(for: .github, accountID: "", tokens: tokens), "GitHub, connected")
        XCTAssertEqual(
            DeployAccountWording.rowExplanation(
                for: .github, deployTypes: ["cloudflare_pages", "netlify", "github_pages"]
            ),
            "Plantoir uses one GitHub account for all your courses. You set it up once, in Settings."
        )
    }

    // MARK: - The deploy

    func testTheLauncherIsToldGitHubAndWhereToKeepWhatItReplaces() {
        let place: URL = URL(fileURLWithPath: "/tmp/kept place")
        let arguments: [String] = DeployCommand.arguments(
            courseCode: "ICS3U", sectionNumber: 2,
            destination: CourseConfiguration.DeployDestination(type: "github_pages", path: ""),
            cloudflareAccountID: "0123456789abcdef0123456789abcdef", accountsFromSettings: true, keepReplacedIn: place
        )
        XCTAssertEqual(arguments, [
            "ICS3U", "2", "--accounts-from-settings", "--target", "github", "--keep-replaced-in", "/tmp/kept place",
        ])
    }

    /// Each step's marker is in a line the contract says a deploy prints.
    func testTheProgressStepsFollowTheDeploysOwnLines() throws {
        let progress: [String: String] = try XCTUnwrap(try rules()["progress"] as? [String: String])
        XCTAssertEqual(
            MultiDestinationDeployRunner.deployOnlyMilestones(forDestinationType: "github_pages").count,
            TaskMilestones.deployToGitHubPages.count
        )
        for list in [
            MultiDestinationDeployRunner.deployOnlyMilestones(forDestinationType: "github_pages"),
            MultiDestinationDeployRunner.buildAndDeployMilestones(forDestinationType: "github_pages"),
        ] {
            var markers: [String] = []
            for milestone in list {
                markers.append(milestone.marker)
            }
            let lastThree: [String] = Array(markers.suffix(3))
            for key in ["ready", "existing"] {
                XCTAssertTrue(try XCTUnwrap(progress[key]).contains("GitHub repository"), key)
            }
            XCTAssertTrue(markers.contains("GitHub repository"))
            var labels: [String] = []
            for milestone in list {
                labels.append(milestone.label)
            }
            XCTAssertEqual(Array(labels.suffix(4)), [
                "Connecting to GitHub…", "Uploading your pages…",
                "Waiting for GitHub to put the new version up. This takes about a minute…", "Finishing up…",
            ])
            for (marker, key) in zip(lastThree, ["uploading", "waiting", "done"]) {
                XCTAssertTrue(try XCTUnwrap(progress[key]).contains(marker), marker)
            }
        }
    }

    /// Every failure the contract lists is explained in its own words, even
    /// when GitHub's answer under it says "rate limit" (Netlify's sign).
    func testEveryFailureIsExplainedInItsOwnWords() throws {
        let failures: [String: Any] = try XCTUnwrap(try rules()["failures"] as? [String: Any])
        var explained: Int = 0
        for (key, value) in failures {
            guard let failure = value as? [String: Any] else {
                continue
            }
            let lines: [String] = try XCTUnwrap(failure["lines"] as? [String], key)
            var output: String = " Uploading the built site to GitHub…\n" + lines.joined(separator: "\n") + "\n"
            var expected: String = String(lines[0].dropFirst()).trimmingCharacters(in: .whitespaces)
            for line in lines.dropFirst() {
                expected += "\n\n" + line.trimmingCharacters(in: .whitespaces)
                    .replacingOccurrences(of: "This computer may", with: "This Mac may")
            }
            if let after = failure["after"] as? [String] {
                output += "      Media/film.mp4 — 120.0 MB\n      Media/song.wav — 101.0 MB\n"
                output += after.joined(separator: "\n") + "\n"
                expected += "\n\nMedia/film.mp4 — 120.0 MB\nMedia/song.wav — 101.0 MB"
                for line in after {
                    expected += "\n\n" + line.trimmingCharacters(in: .whitespaces)
                }
            }
            output += " Details: API rate limit exceeded\n"
            XCTAssertEqual(FailureExplainer.gitHubPagesExplanation(in: output), expected, key)
            XCTAssertEqual(FailureExplainer.explanation(in: output), expected, key)
            explained += 1
        }
        // And the one said when the teacher chose no other name (304.7).
        let taken: [String: Any] = try XCTUnwrap(try rules()["nameTaken"] as? [String: Any])
        let cancelled: String = try XCTUnwrap(taken["cancelled"] as? String)
        XCTAssertEqual(FailureExplainer.explanation(in: cancelled), String(cancelled.dropFirst(2)))
        XCTAssertEqual(explained + 1, FailureExplainer.gitHubPagesFailureMarkers.count)
    }

    /// The files that are too large are the rows of a table, never one line.
    func testFilesTooLargeAreListedInATable() throws {
        let output: String = """
        ❌ Some files are too large for GitHub Pages, so nothing was deployed.
           GitHub refuses any single file bigger than 100 MB:
              Media/film — take 2.mp4 — 120.0 MB
              Media/song.wav — 101.0 MB
              …and 3 more.
           Make each one smaller, or take it out of the course. Then choose Deploy again.
        """
        let failure: GitHubPagesFailure = try XCTUnwrap(FailureExplainer.gitHubPagesFailure(in: output))
        XCTAssertEqual(failure.paragraphs.count, 2)
        XCTAssertEqual(failure.files, [
            PageListRow(position: 0, page: "Media/film — take 2.mp4", says: "120.0 MB"),
            PageListRow(position: 1, page: "Media/song.wav", says: "101.0 MB"),
        ])
        XCTAssertEqual(failure.filesNotListed, "…and 3 more.")
        XCTAssertEqual(failure.paragraphsAfterTheFiles.count, 1)
        XCTAssertTrue(
            try GitHubPagesTests.source("Views/Console/TaskProgressView.swift")
                .contains("GitHubPagesFailureView(failure: tooLarge)")
        )
    }

    /// A repository with the website's name is there already: the sheet asks
    /// for another, with the launcher's next one filled in (ruling 304.7).
    func testATakenRepositoryNameAsksForAnother() throws {
        let taken: [String: Any] = try XCTUnwrap(try rules()["nameTaken"] as? [String: Any])
        let sheet: [String: Any] = try XCTUnwrap(taken["sheet"] as? [String: Any])
        let line: String = #"PLANTOIR_QUESTION: repositoryNameConflict {"suggested": "ics3u-s1-2026-quillfeather-2"}"#
        let asked: NamedQuestion = try XCTUnwrap(NamedQuestion.reading(line))
        XCTAssertEqual(asked.suggested, "ics3u-s1-2026-quillfeather-2")
        let request: CredentialRequest = try XCTUnwrap(CredentialRequest.asked(by: asked))
        XCTAssertEqual(request.name, "repositoryNameConflict")
        XCTAssertEqual(request.title, sheet["title"] as? String)
        XCTAssertEqual(request.explanation, sheet["explanation"] as? String)
        XCTAssertEqual(request.steps, sheet["steps"] as? [String])
        XCTAssertEqual(request.fieldLabel, sheet["fieldLabel"] as? String)
        XCTAssertFalse(request.isSecret)
        // Ruling 316: the same two buttons on every service. The other
        // requests keep theirs.
        XCTAssertEqual(request.sendTitleDuringADeploy, sheet["button"] as? String)
        XCTAssertEqual(request.cancelTitleDuringADeploy, sheet["cancelButton"] as? String)
        XCTAssertEqual(CredentialRequest.netlifyToken.sendTitleDuringADeploy, "Continue")
        XCTAssertEqual(CredentialRequest.netlifyToken.cancelTitleDuringADeploy, "Cancel")
    }

    /// A token made in June, from the 2nd on, ends the next June.
    func testTheFirstStepSaysNextJuneForATokenMadeInJune() throws {
        var calendar: Calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = try XCTUnwrap(TimeZone(identifier: "America/Toronto"))
        let days: [(month: Int, day: Int, says: String)] = [
            (6, 1, "with an end date after your school year."), (6, 2, "with an end date next June."),
            (6, 15, "with an end date next June."), (7, 15, "with an end date after your school year."),
            (12, 28, "with an end date after your school year."),
        ]
        for (month, day, says) in days {
            let today: Date = try XCTUnwrap(calendar.date(from: DateComponents(year: 2027, month: month, day: day)))
            let request: CredentialRequest = CredentialRequest.githubToken(today: today, calendar: calendar)
            XCTAssertTrue(try XCTUnwrap(request.steps.first).contains(says), "\(month)-\(day)")
        }
    }

    // MARK: - A finished deploy

    func testTheTenMinuteLineIsShownWhenTheContractSays() throws {
        XCTAssertEqual(GitHubPagesTenMinutes.line, try words()["tenMinutes"] as? String)
        let cases: [[String: Any]] = try XCTUnwrap(try rules()["tenMinutesCases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 4)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let line: String = try XCTUnwrap(testCase["line"] as? String, name)
            XCTAssertEqual(
                GitHubPagesTenMinutes.isShown(deployReplacedLines: [line]), testCase["shown"] as? Bool, name
            )
        }
        for place in ["Views/Console/TaskProgressView.swift", "Views/Section/DeployDestinationLinks.swift"] {
            let source: String = try GitHubPagesTests.source(place)
            let link: Range<String.Index> = try XCTUnwrap(source.range(of: "Link(GitHubPagesAddress.shown(siteURL)"), place)
            XCTAssertNotNil(
                source.range(of: "GitHubPagesTenMinuteNote()", range: link.upperBound..<source.endIndex), place
            )
        }
    }

    func testAnAddressIsShownAsTheRuleSays() throws {
        let repository: [String: Any] = try XCTUnwrap(try rules()["repository"] as? [String: Any])
        for testCase in try XCTUnwrap(repository["addressCases"] as? [[String: String]]) {
            let address: String = try XCTUnwrap(testCase["address"])
            XCTAssertEqual(
                GitHubPagesAddress.address(
                    owner: try XCTUnwrap(testCase["owner"]), repository: try XCTUnwrap(testCase["repository"])
                ),
                address
            )
            let live: URL = try XCTUnwrap(URL(string: "https://" + address + "/"))
            XCTAssertEqual(GitHubPagesAddress.shown(live), address)
        }
        let other: URL = try XCTUnwrap(URL(string: "https://ics3u.pages.dev"))
        XCTAssertEqual(GitHubPagesAddress.shown(other), "https://ics3u.pages.dev")
    }

    // MARK: - Undo Deploy

    func testTheUndoLineBecomesAnOpThatNamesWhereTheWebsiteIsKept() throws {
        let version: String = String(repeating: "a", count: 40)
        let line: String = "PLANTOIR_DEPLOY_REPLACED: {\"destination\":\"github_pages\","
            + "\"repository\":\"quill/ics3u-s1\",\"before\":null,\"after\":\"" + version + "\"}"
        let replaced: UndoDeployRecord.Replaced = try XCTUnwrap(UndoDeployRecord.replaced(inLine: line))
        XCTAssertNil(UndoDeployRecord.websiteOp(courseCode: "ICS3U", section: 1, replaced: replaced))
        let place: URL = UndoDeployRecord.newKeptPlace(forWorkingFolder: URL(fileURLWithPath: "/tmp/folder"))
        let op: UndoOp = try XCTUnwrap(UndoDeployRecord.websiteOp(
            courseCode: "ICS3U", section: 1, replaced: replaced, keptPlace: place
        ))
        XCTAssertEqual(op.target, "website:ICS3U/section1/github_pages")
        XCTAssertEqual(op.valueAfter, .object(["repository": .string("quill/ics3u-s1"), "version": .string(version)]))
        XCTAssertEqual(op.keptIn, UndoHeldByZip.heldPlace + "/" + place.lastPathComponent)
        let read: UndoOp = try JSONDecoder().decode(UndoOp.self, from: try JSONEncoder().encode(op))
        XCTAssertTrue(read.isReadable)
        XCTAssertEqual(read.keptIn, op.keptIn)
        var withoutThePlace: UndoOp = op
        withoutThePlace.keptIn = nil
        XCTAssertFalse(UndoDeployStep.shapeIsKnown(withoutThePlace))
    }

    func testTheCommandsTheLauncherIsGivenToPutAWebsiteBack() throws {
        let request: UndoPutBackRequest = UndoPutBackRequest(
            workingFolder: URL(fileURLWithPath: "/tmp/f"), courseCode: "ICS3U", section: 1, repository: "quill/ics3u-s1",
            version: "aaa", replacing: "bbb", keptIn: URL(fileURLWithPath: "/tmp/f/kept")
        )
        XCTAssertEqual(UndoWebsiteHostOverHTTPS.arguments(toPutBack: request), [
            "ICS3U", "1", "--non-interactive", "--target", "github", "--put-back-version", "aaa",
            "--replacing", "bbb", "--keep-replaced-in", "/tmp/f/kept",
        ])
        XCTAssertEqual(UndoWebsiteHostOverHTTPS.putBackAnswer(status: 0), .putBack)
        XCTAssertEqual(UndoWebsiteHostOverHTTPS.putBackAnswer(status: 4), .changedSince)
        for status in [1, 5, nil] as [Int32?] {
            XCTAssertEqual(UndoWebsiteHostOverHTTPS.putBackAnswer(status: status), .notPutBack)
        }

        // The one page after a first deploy, with where to keep the website.
        let real: UndoWebsiteHostOverHTTPS = UndoWebsiteHostOverHTTPS(cloudflareAccountID: "acct")
        var page: UndoOnePage = try XCTUnwrap(UndoOnePage(
            target: "website:ICS3U/section1/github_pages", workingFolder: URL(fileURLWithPath: "/tmp/f")
        ))
        page.keptIn = URL(fileURLWithPath: "/tmp/f/kept")
        XCTAssertEqual(real.arguments(toUpload: page, destination: "github_pages"), [
            "ICS3U", "1", "--non-interactive", "--target", "github", "--keep-replaced-in", "/tmp/f/kept",
            "--one-page", page.folder.path,
        ])
    }

    /// The live version is read from GitHub's own answer; nothing is asked.
    func testTheLiveVersionIsReadFromGitHubsAnswer() {
        let real: UndoWebsiteHostOverHTTPS = UndoWebsiteHostOverHTTPS(cloudflareAccountID: "")
        XCTAssertEqual(
            real.liveAddress(destination: "github_pages", site: "Quill/ics3u-s1"),
            "https://api.github.com/repos/Quill/ics3u-s1/git/ref/heads/site"
        )
        XCTAssertNil(real.liveAddress(destination: "github_pages", site: "ics3u-s1"))
        let answer: Data = Data("{\"ref\":\"refs/heads/site\",\"object\":{\"sha\":\"abc\"}}".utf8)
        XCTAssertEqual(real.reading((status: 200, data: answer), destination: "github_pages"), .version("abc"))
        XCTAssertEqual(real.reading((status: 404, data: Data()), destination: "github_pages"), .nothing)
        XCTAssertEqual(real.reading((status: 401, data: Data()), destination: "github_pages"), .notAnswered)
        let page: Data = Data("{\"sha\":\"abc\",\"commit\":{\"message\":\"Plantoir one page\"}}".utf8)
        XCTAssertEqual(UndoWebsiteHostOverHTTPS.onePageVersionOnGitHub(in: page), "abc")
        let site: Data = Data("{\"sha\":\"abc\",\"commit\":{\"message\":\"Class website\"}}".utf8)
        XCTAssertNil(UndoWebsiteHostOverHTTPS.onePageVersionOnGitHub(in: site))
        XCTAssertEqual(UndoDeployTokens.service(for: "github_pages"), "containerized-quartz-github")
    }

    // MARK: - The records in a course

    /// The record of a GitHub website counts as one wherever the others' do,
    /// and there is no custom domain for it.
    func testTheRecordsFolderIsKnownWhereTheOthersAre() throws {
        let course: Course = Course(
            code: "ICS3U", directoryURL: URL(fileURLWithPath: "/tmp/ICS3U"),
            configuration: try configuration(primary: "github_pages")
        )
        XCTAssertEqual(
            DeployCommand.firstDeployMarkerURL(forSection: 1, in: course)?.path, "/tmp/ICS3U/.github_sites/section1.json"
        )
        XCTAssertEqual(UndoWebsite.markerFolders["github"], ".github_sites")
        XCTAssertEqual(UndoWebsite.recordWord(forDestinationType: "github_pages"), "github")
        XCTAssertEqual(UndoWebsite.recordWord(forDestinationType: "cloudflare_pages"), "cloudflare")
        XCTAssertEqual(UndoWebsite.recordWord(forDestinationType: "local_folder"), "folder")
        XCTAssertTrue(SpecialFolderRenamer.foldersNeverWalked.contains(".github_sites"))
        XCTAssertFalse(CourseConfiguration.destinationTypesWithAnAddress.contains("github_pages"))
    }

    /// Rolling over to a new address sets a GitHub website's record aside.
    func testARollOverLeavesAGitHubWebsite() throws {
        let folder: URL = FileManager.default.temporaryDirectory.appendingPathComponent("github-roll-" + UUID().uuidString)
        try FileManager.default.createDirectory(
            at: folder.appendingPathComponent(".github_sites"), withIntermediateDirectories: true
        )
        defer {
            try? FileManager.default.removeItem(at: folder)
        }
        let course: Course = Course(
            code: "ICS3U", directoryURL: folder, configuration: try configuration(primary: "github_pages")
        )
        XCTAssertFalse(DeployCommand.aRolloverWouldLeaveAWebsite(forSection: 1, in: course))
        let record: URL = folder.appendingPathComponent(".github_sites/section1.json")
        try Data("{\"name\":\"ics3u-s1\",\"owner\":\"quill\",\"id\":7}".utf8).write(to: record)
        XCTAssertTrue(DeployCommand.aRolloverWouldLeaveAWebsite(forSection: 1, in: course))
        XCTAssertEqual(ReferenceCopier.sectionsToRelease(in: course).contains(1), true)
        _ = DeployCommand.releaseSite(forSection: 1, in: course, at: Date())
        XCTAssertFalse(FileManager.default.fileExists(atPath: record.path))
    }
}
