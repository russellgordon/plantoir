import XCTest
@testable import QuartzTeachers

/// Printable pages (#454), the mac's share of it: the four course-wide print
/// settings, what a Save of them leaves on the trail, the preview handing a
/// page to the web browser, and the assistant guidance written into a working
/// folder. The rules themselves (which callout is an answer, the corners) are
/// the build's and the site's, gated by the shared Python and verify.sh — and
/// since #537 the mac runs every `printablePages.corners` case through Course
/// Settings' sketch too (`testEveryCornersCaseHoldsAsTheContractSays`), so the
/// sketch cannot say something the paper contradicts.
@MainActor
final class PrintablePagesTests: XCTestCase {

    // MARK: - Stored properties

    private var folder: URL!

    // MARK: - Functions

    override func setUpWithError() throws {
        folder = FileManager.default.temporaryDirectory
            .appendingPathComponent("plantoir-printable-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
    }

    override func tearDownWithError() throws {
        try? FileManager.default.removeItem(at: folder)
    }

    private func configuration(_ values: [String: Any]) -> CourseConfiguration {
        return CourseConfiguration(values: values, lastSavedData: Data())
    }

    private static func repositoryRoot() -> URL {
        return UserFacingLabelWordsTests.macAppRoot().deletingLastPathComponent()
    }

    // MARK: - The settings

    func testACourseWithNoPrintSettingsReadsTheDefaults() {
        let course: CourseConfiguration = configuration([:])
        XCTAssertEqual(course.printSchoolName, "")
        XCTAssertEqual(course.printBlanks, ["name", "date"])
        XCTAssertEqual(course.printSchoolNameAt, "header_left")
        XCTAssertEqual(course.printCourseCodeAt, "footer_left")
    }

    func testUnknownValuesReadAsNothingOrTheDefaultAndAreNotWrittenBack() {
        let course: CourseConfiguration = configuration([
            "print_blanks": ["seat", "class_number", "name"],
            "print_school_name_at": "top",
            "print_course_code_at": 7,
        ])
        XCTAssertEqual(course.printBlanks, ["name", "class_number"], "print order, unknown dropped")
        XCTAssertEqual(course.printSchoolNameAt, "header_left")
        XCTAssertEqual(course.printCourseCodeAt, "footer_left")
        XCTAssertEqual(course.values["print_blanks"] as? [String], ["seat", "class_number", "name"],
                       "reading must never rewrite what the file holds")
        XCTAssertEqual(course.values["print_school_name_at"] as? String, "top")
    }

    func testAnEmptyListMeansNoBlanks() {
        XCTAssertEqual(configuration(["print_blanks": [String]()]).printBlanks, [])
    }

    /// #537: a null list is the default, Name and Date, because that is what
    /// the build prints — read from real JSON bytes, the way a course opens,
    /// and READ ONLY: the null stays in the file and the course is not marked
    /// changed by looking at it. MUST FAIL on the old getter, which read null
    /// as no blanks.
    func testANullListIsTheDefaultAndReadingItWritesNothing() throws {
        let file: URL = folder.appendingPathComponent("course_config.json")
        try Data(#"{"course_code": "ICS3U", "print_blanks": null}"#.utf8).write(to: file)
        let course: CourseConfiguration = try CourseConfiguration(contentsOf: file)
        XCTAssertFalse(course.hasUnsavedChanges, "a course just opened has nothing to save")
        XCTAssertEqual(course.printBlanks, ["name", "date"])
        XCTAssertTrue(course.values["print_blanks"] is NSNull, "reading must never rewrite what the file holds")
        XCTAssertFalse(course.hasUnsavedChanges, "reading the blanks marked the course changed")
    }

    /// #537: every `printablePages.corners` case, through the getters and
    /// the sketch's own rule (`PrintSettingsView.placed`), the top right
    /// rendered with the contract's OWN words, line lengths and join — the
    /// mac's share of what `scripts/test_print_settings.py` and Windows'
    /// `PrintablePagesTests.EveryCornersCaseHoldsAsTheContractSays` run.
    /// MUST FAIL on the old getter, at exactly one case: "blanks of null are
    /// the default".
    func testEveryCornersCaseHoldsAsTheContractSays() throws {
        let printable: [String: Any] = try SharedRulesContractTests.section("printablePages")
        let corners: [String: Any] = try XCTUnwrap(printable["corners"] as? [String: Any])
        let words: [String: Any] = try XCTUnwrap(printable["words"] as? [String: Any])
        let lines: [String: Int] = try XCTUnwrap(corners["blankLines"] as? [String: Int])
        let join: String = try XCTUnwrap(corners["blankJoin"] as? String)
        let cases: [[String: Any]] = try XCTUnwrap(corners["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 14, "the contract holds fourteen cases since #1031")

        var wordFor: [String: String] = [:]
        wordFor["name"] = try XCTUnwrap(words["blankName"] as? String)
        wordFor["date"] = try XCTUnwrap(words["blankDate"] as? String)
        wordFor["class_number"] = try XCTUnwrap(words["blankClassNumber"] as? String)
        for blank in CourseConfiguration.printBlankOrder {
            XCTAssertEqual(CourseSettingsWording.printingBlank(blank, noun: .class), wordFor[blank],
                           "the settings' word for \(blank) is not the paper's")
        }

        for oneCase in cases {
            let name: String = try XCTUnwrap(oneCase["name"] as? String)
            let folderName: String = try XCTUnwrap(oneCase["folder"] as? String)
            let settings: [String: Any] = try XCTUnwrap(oneCase["settings"] as? [String: Any])
            let expect: [String: Any] = try XCTUnwrap(oneCase["expect"] as? [String: Any])
            let course: Course = Course(
                code: folderName,
                directoryURL: folder.appendingPathComponent(folderName),
                configuration: configuration(settings)
            )

            // The words the sketch says, a club's Meeting # included (#1031).
            let said: [String] = PrintSettingsView.wordsOfTheBlanks(configuration: course.configuration)
            var blanks: [String] = []
            for (index, blank) in course.configuration.printBlanks.enumerated() {
                let line: String = String(repeating: "_", count: lines[blank] ?? 0)
                blanks.append(said[index] + " " + line)
            }
            let topRight: String = blanks.joined(separator: join)
            let topLeft: String = PrintSettingsView.placed(
                at: "header_left", configuration: course.configuration, displayedCourseCode: course.displayCode
            )
            let bottomLeft: String = PrintSettingsView.placed(
                at: "footer_left", configuration: course.configuration, displayedCourseCode: course.displayCode
            )
            XCTAssertEqual(topLeft, expect["topLeft"] as? String, "topLeft, case: \(name)")
            XCTAssertEqual(topRight, expect["topRight"] as? String, "topRight, case: \(name)")
            XCTAssertEqual(bottomLeft, expect["bottomLeft"] as? String, "bottomLeft, case: \(name)")
        }
    }

    func testBlanksAreWrittenInPrintOrderAndAnEmptySchoolNameRemovesTheKey() {
        let course: CourseConfiguration = configuration(["print_school_name": "Juniper"])
        course.printBlanks = ["class_number", "name"]
        XCTAssertEqual(course.values["print_blanks"] as? [String], ["name", "class_number"])
        course.printSchoolName = "   "
        XCTAssertNil(course.values["print_school_name"])
    }

    // MARK: - The trail

    private func snapshot(
        _ name: String = "", _ blanks: [String] = ["name", "date"],
        _ schoolAt: String = "header_left", _ codeAt: String = "footer_left", noun: ClassNoun = .class
    ) -> SettingsSaveNotice.PrintingSnapshot {
        return SettingsSaveNotice.PrintingSnapshot(
            schoolName: name, blanks: blanks, schoolNameAt: schoolAt, courseCodeAt: codeAt, noun: noun
        )
    }

    func testNothingChangedSaysNothing() {
        XCTAssertNil(SettingsSaveNotice.printingClause(before: snapshot("A"), after: snapshot("A")))
        XCTAssertNil(SettingsSaveNotice.printingClause(before: nil, after: snapshot()),
                     "a file with no settings yet compares with the defaults")
    }

    func testTheSchoolNameIsSetChangedOrClearedAndNeverNamed() {
        let set: String? = SettingsSaveNotice.printingClause(before: snapshot(), after: snapshot("Juniper Hollow Collegiate"))
        XCTAssertEqual(set, "school name set")
        let changed: String? = SettingsSaveNotice.printingClause(
            before: snapshot("Juniper"), after: snapshot("Juniper Hollow Collegiate"))
        XCTAssertEqual(changed, "school name changed")
        let cleared: String? = SettingsSaveNotice.printingClause(before: snapshot("Juniper"), after: snapshot())
        XCTAssertEqual(cleared, "school name cleared")
        for line in [set, changed, cleared] {
            XCTAssertFalse((line ?? "").contains("Juniper"), "the trail must never carry the school's name")
        }
    }

    func testBlanksAndPlacesSayBeforeAndAfter() {
        let line: String? = SettingsSaveNotice.printingClause(
            before: snapshot(),
            after: snapshot("", ["name", "date", "class_number"], "none", "header_left")
        )
        XCTAssertEqual(
            line,
            "blanks Name, Date → Name, Date, Class #; school name top left → not printed; "
                + "course code bottom left → top left"
        )
        XCTAssertEqual(
            SettingsSaveNotice.printingClause(before: snapshot(), after: snapshot("", [])),
            "blanks Name, Date → none"
        )
    }

    /// #1031: a club's line says the word its settings and its paper say.
    func testAClubsLineSaysMeeting() {
        let all: [String] = ["name", "date", "class_number"]
        XCTAssertEqual(
            SettingsSaveNotice.printingClause(before: nil, after: snapshot("", all, noun: .meeting)),
            "blanks Name, Date → Name, Date, Meeting #"
        )
        let club: CourseConfiguration = configuration(["class_noun": "meeting", "print_blanks": all])
        XCTAssertEqual(SettingsSaveNotice.PrintingSnapshot(club).noun, .meeting)
        XCTAssertEqual(SettingsSaveNotice.PrintingSnapshot(configuration(["print_blanks": all])).noun, .class)
    }

    func testTheSettingsSavedLineCarriesThePrintingClause() {
        let line: String = SettingsSaveNotice.trailLine(
            courseCode: "ICS3U", hiddenBefore: [], hiddenAfter: [],
            result: CourseConfiguration.WriteResult(), notice: nil,
            printingBefore: snapshot(), printingAfter: snapshot("Juniper")
        )
        XCTAssertEqual(line, "saved the settings for ICS3U; printing: school name set")
    }

    // MARK: - The preview hands pages to the browser

    func testOnlyThePreviewsOwnPagesAndTheContractsModesAreOpened() throws {
        let opened: URL? = PreviewBrowserHandoff.printAddress(
            pageAddress: "http://localhost:8461/Unit-1/Worksheet-3", mode: "questionsOnly", paper: "landscape")
        XCTAssertEqual(
            opened?.absoluteString,
            "http://localhost:8461/Unit-1/Worksheet-3#plantoir-print=questionsOnly&paper=landscape"
        )
        XCTAssertNil(PreviewBrowserHandoff.printAddress(
            pageAddress: "https://example.com/x", mode: "questionsOnly", paper: "portrait"))
        XCTAssertNil(PreviewBrowserHandoff.printAddress(
            pageAddress: "file:///etc/hosts", mode: "questionsOnly", paper: "portrait"))
        XCTAssertNil(PreviewBrowserHandoff.printAddress(
            pageAddress: "http://localhost:8461/x", mode: "everything", paper: "portrait"))
        XCTAssertNil(PreviewBrowserHandoff.printAddress(
            pageAddress: "http://localhost:8461/x", mode: "questionsOnly", paper: "a4"),
            "only the contract's papers (#499)")

        let modes: [String: Any] = try XCTUnwrap(
            try SharedRulesContractTests.section("printablePages")["modes"] as? [String: Any])
        var named: [String] = []
        for entry in try XCTUnwrap(modes["list"] as? [[String: Any]]) {
            named.append(try XCTUnwrap(entry["mode"] as? String))
        }
        XCTAssertEqual(PreviewBrowserHandoff.modes, named, "the app accepts exactly the contract's ways of printing, in its order")
        let paper: [String: Any] = try XCTUnwrap(
            try SharedRulesContractTests.section("printablePages")["paper"] as? [String: Any])
        var papers: [String] = []
        for entry in try XCTUnwrap(paper["cases"] as? [[String: Any]]) {
            let size: String = try XCTUnwrap(entry["size"] as? String)
            let name: String = try XCTUnwrap(entry["paper"] as? String)
            if (name == "portrait" && size == "letter") || (name == "landscape" && size == "letter landscape") {
                papers.append(name)
            }
        }
        XCTAssertEqual(PreviewBrowserHandoff.papers, papers, "the app accepts exactly the contract's papers")
    }

    func testThePrintMessageOpensThePageAndTellsTheTrail() {
        let handoff: PreviewBrowserHandoff = PreviewBrowserHandoff()
        var opened: [URL] = []
        var told: [String] = []
        handoff.open = { url in opened.append(url) }
        handoff.whenHandedOver = { page, target, reason in
            told.append(PreviewBrowserHandoff.trailWords(page: page, target: target, reason: reason))
        }
        let address: URL = PreviewBrowserHandoff.printAddress(
            pageAddress: "http://localhost:8461/Unit-1/Worksheet-3", mode: "withAnswersAtTheEnd", paper: "portrait")!
        handoff.open(address)
        handoff.whenHandedOver?(address, address, .printHandout(mode: "withAnswersAtTheEnd", paper: "portrait"))
        let sideways: URL = PreviewBrowserHandoff.printAddress(
            pageAddress: "http://localhost:8461/Unit-1/Worksheet-3", mode: "answersOnly", paper: "landscape")!
        handoff.whenHandedOver?(sideways, sideways, .printHandout(mode: "answersOnly", paper: "landscape"))
        XCTAssertEqual(opened, [address])
        XCTAssertEqual(told, [
            "preview page opened in the web browser — to print it with the answers at the end (Unit-1/Worksheet-3)",
            "preview page opened in the web browser — to print it answers only, on landscape paper (Unit-1/Worksheet-3)",
        ])
    }

    func testTheTrailWordsMatchTheContractsExampleLine() throws {
        let events: [[String: Any]] = try XCTUnwrap(
            try SharedRulesContractTests.section("activityTrail")["mustRecord"] as? [[String: Any]])
        var example: String = ""
        for event in events where event["event"] as? String == ActivityTrail.Event.previewPageOpenedInBrowser.rawValue {
            example = (event["line"] as? String) ?? ""
        }
        let printed: URL = URL(
            string: "http://localhost:8461/Unit-1/Worksheet-3#plantoir-print=withAnswersAtTheEnd&paper=portrait")!
        let words: String = PreviewBrowserHandoff.trailWords(
            page: printed, target: printed, reason: .printHandout(mode: "withAnswersAtTheEnd", paper: "portrait")
        )
        XCTAssertEqual(example, "{course}/{section} · " + words)
        let page: URL = URL(string: "http://localhost:8461/Unit-1/Worksheet-3")!
        let pdf: String = PreviewBrowserHandoff.trailWords(
            page: page, target: URL(string: "http://localhost:8461/Media/Key.pdf")!, reason: .newWindow)
        XCTAssertEqual(pdf, "preview page opened in the web browser — the page's own PDF (Unit-1/Worksheet-3)")
    }

    /// Rule 5 (implementation review S2): a link's destination is something
    /// the teacher wrote, and a shared-document address is a key to it. The
    /// line names the page the teacher was on, and only the KIND of link.
    func testALinksDestinationNeverReachesTheTrail() {
        let page: URL = URL(string: "http://localhost:8461/Unit-1/Worksheet-3")!
        for secret in [
            "https://docs.google.com/document/d/1AbcSecretDocId/edit?usp=sharing",
            "https://zoom.us/j/81234567890",
            "mailto:teacher@school.ca",
        ] {
            let line: String = PreviewBrowserHandoff.trailWords(
                page: page, target: URL(string: secret)!, reason: .newWindow)
            XCTAssertEqual(line, "preview page opened in the web browser — a link to another site (Unit-1/Worksheet-3)")
            XCTAssertFalse(line.contains("Secret") || line.contains("8123") || line.contains("@"), line)
        }
        let external: String = PreviewBrowserHandoff.trailWords(
            page: URL(string: "https://example.com/x")!,
            target: URL(string: "https://example.com/y")!, reason: .newWindow)
        XCTAssertEqual(external, "preview page opened in the web browser — a link to another site (an unknown page)")
    }

    /// The real web view, as the preview builds it: the page's own print
    /// code posting to `plantoirPrint`, and a link that asks for a new
    /// window, both reach the browser. Before #454 both did nothing at all
    /// (plan review B1, measured on a bare WKWebView).
    func testThePreviewsWebViewHandsBothToTheBrowser() throws {
        let controller: WebPreviewController = WebPreviewController()
        var opened: [String] = []
        let printed: XCTestExpectation = expectation(description: "print request opened")
        let linked: XCTestExpectation = expectation(description: "new-window link opened")
        controller.browserHandoff.open = { url in
            opened.append(url.absoluteString)
            if url.absoluteString.contains("plantoir-print=") {
                printed.fulfill()
            } else {
                linked.fulfill()
            }
        }
        let page: String = """
        <html><body><a id="pdf" href="Media/Key.pdf" target="_blank">Print</a>
        <script>
        window.webkit.messageHandlers.plantoirPrint.postMessage({mode: "answersOnly", paper: "landscape", url: location.href});
        document.getElementById("pdf").click();
        </script></body></html>
        """
        controller.webView.loadHTMLString(page, baseURL: URL(string: "http://localhost:8461/Unit-1/Worksheet-3"))
        wait(for: [printed, linked], timeout: 10)
        XCTAssertTrue(
            opened.contains("http://localhost:8461/Unit-1/Worksheet-3#plantoir-print=answersOnly&paper=landscape"),
            "\(opened)"
        )
        XCTAssertTrue(opened.contains("http://localhost:8461/Unit-1/Media/Key.pdf"), "\(opened)")
    }

    // MARK: - The guidance written into a working folder

    private var guidanceSource: URL {
        return PrintablePagesTests.repositoryRoot().appendingPathComponent("support/agent_guidance")
    }

    private func agentGuidanceContract() throws -> [String: Any] {
        return try XCTUnwrap(try SharedRulesContractTests.section("printablePages")["agentGuidance"] as? [String: Any])
    }

    private func filled(_ text: String) -> String {
        return text
            .replacingOccurrences(of: "{start}", with: AgentGuidance.sectionStart)
            .replacingOccurrences(of: "{end}", with: AgentGuidance.sectionEnd)
    }

    /// Russell's P1 rulings: a managed SECTION - written, replaced, or added
    /// to a teacher's own file only after a yes - every case in the contract.
    func testEveryRootFileCaseHoldsAsTheContractSays() throws {
        let guidance: [String: Any] = try agentGuidanceContract()
        XCTAssertEqual(guidance["sectionStart"] as? String, AgentGuidance.sectionStart)
        XCTAssertEqual(guidance["sectionEnd"] as? String, AgentGuidance.sectionEnd)
        XCTAssertEqual(guidance["rootFiles"] as? [String], AgentGuidance.rootFiles)
        let block: [String: Any] = try XCTUnwrap(guidance["rootFileCases"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(block["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 9, "the contract lost root-file cases")
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            var existing: String? = nil
            if let text = testCase["existing"] as? String {
                existing = filled(text)
            }
            var declined: String? = nil
            if let said = testCase["declined"] as? String {
                declined = said == "thisSection"
                    ? AgentGuidance.signature(of: "NEW")
                    : AgentGuidance.signature(of: "EARLIER")
            }
            let action: AgentGuidance.RootFileAction = AgentGuidance.action(
                existing: existing, body: "NEW", declinedSignature: declined)
            let expected: String = filled(try XCTUnwrap(testCase["result"] as? String))
            switch try XCTUnwrap(testCase["expect"] as? String) {
            case "write":
                XCTAssertEqual(action, .write(expected), name)
            case "replace":
                XCTAssertEqual(action, .replace(expected), name)
            case "unchanged":
                XCTAssertEqual(action, .unchanged, name)
                XCTAssertEqual(existing, expected, name)
            case "leave":
                XCTAssertEqual(action, .leave, name)
                XCTAssertEqual(existing, expected, name)
            case "ask":
                XCTAssertEqual(action, .ask, name)
                XCTAssertEqual(AgentGuidance.appended(to: existing ?? "", body: "NEW"), expected, name)
            default:
                XCTFail("\(name): an expectation this test does not know")
            }
            // The property the first version lacked: whatever a pass (or an
            // Add) leaves, the next pass leaves alone.
            if let after = (testCase["expect"] as? String), after != "leave" {
                XCTAssertEqual(
                    AgentGuidance.action(existing: expected, body: "NEW", declinedSignature: nil), .unchanged,
                    "\(name): a second pass must change nothing"
                )
            }
        }
    }

    /// `addCases`: Add reads the file again, and refuses one it can no longer
    /// read rather than writing the section over the teacher's text.
    func testAddReadsTheFileAgainAndRefusesOneItCannotRead() throws {
        let block: [String: Any] = try XCTUnwrap(try agentGuidanceContract()["addCases"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(block["cases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 3)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let fileURL: URL = folder.appendingPathComponent(name.replacingOccurrences(of: " ", with: "-") + ".md")
            var before: Data? = nil
            switch try XCTUnwrap(testCase["file"] as? String) {
            case "readable":
                try (try XCTUnwrap(testCase["existing"] as? String)).write(to: fileURL, atomically: true, encoding: .utf8)
            case "unreadable":
                // Saved in another encoding: these bytes are not UTF-8.
                before = Data([0x4D, 0x79, 0x20, 0xE9, 0xE8, 0x0A, 0xFF, 0xFE])
                try before!.write(to: fileURL)
            default:
                break
            }
            let added: Bool = AgentGuidance.appendAfterYes(
                AgentGuidance.PendingAppend(fileName: "CLAUDE.md", fileURL: fileURL, body: "NEW"))
            switch try XCTUnwrap(testCase["expect"] as? String) {
            case "refused":
                XCTAssertFalse(added, name)
                XCTAssertEqual(try Data(contentsOf: fileURL), before, "\(name): the teacher's file must be untouched")
            default:
                XCTAssertTrue(added, name)
                let expected: String = filled(try XCTUnwrap(testCase["result"] as? String))
                XCTAssertEqual(try String(contentsOf: fileURL, encoding: .utf8), expected, name)
            }
        }
    }

    /// The trail line and the notice: the contract's example line is the
    /// app's own words, and the notice carries the system's sentence without
    /// a path or a doubled full stop.
    func testTheFailureLineIsTheContractsAndTheNoticeHasNoPath() throws {
        let events: [[String: Any]] = try XCTUnwrap(
            try SharedRulesContractTests.section("activityTrail")["mustRecord"] as? [[String: Any]])
        var example: String = ""
        for event in events where event["event"] as? String == ActivityTrail.Event.guidanceCouldNotBeWritten.rawValue {
            example = (event["line"] as? String) ?? ""
        }
        var outcome: AgentGuidance.Outcome = AgentGuidance.Outcome()
        outcome.note(".agents/skills/plantoir-printing", "You don’t have permission to save the file.")
        XCTAssertEqual(AgentGuidance.couldNotWriteLine(outcome.failures), example)
        XCTAssertEqual(
            AgentGuidanceWording.couldNotWrite(reason: try XCTUnwrap(outcome.firstReason)),
            "Plantoir could not put its guidance for assistants into this folder (You don’t have permission to save the file). Everything else works as usual."
        )
    }

    func testTheSheetsWordsAreTheContractsAndNameNoMachinery() throws {
        let words: [String: Any] = try XCTUnwrap(try agentGuidanceContract()["words"] as? [String: Any])
        let pairs: [(String, String)] = [
            ("askTitle", AgentGuidanceWording.askTitle(file: "{file}")),
            ("askFound", AgentGuidanceWording.askFound(file: "{file}")),
            ("askWhat", AgentGuidanceWording.askWhat),
            ("askYoursStays", AgentGuidanceWording.askYoursStays),
            ("showWhatIsAdded", AgentGuidanceWording.showWhatIsAdded),
            ("add", AgentGuidanceWording.add),
            ("notNow", AgentGuidanceWording.notNow),
            ("couldNotWrite", AgentGuidanceWording.couldNotWrite(reason: "{reason}")),
            ("dismiss", AgentGuidanceWording.dismiss),
        ]
        let forbidden: [String] = try UserFacingLabelWordsTests.forbiddenWords()
        for (key, said) in pairs {
            XCTAssertEqual(said, words[key] as? String, key)
            XCTAssertEqual(UserFacingLabelWordsTests.forbiddenWords(in: said, from: forbidden), [], key)
        }
    }

    func testAFreshFolderGetsTheSkillsAndBothFilesHoldingOnlyTheSection() throws {
        let outcome: AgentGuidance.Outcome = AgentGuidance.write(
            from: guidanceSource, into: folder, declined: { _ in nil }, forgetDeclined: { _ in })
        XCTAssertEqual(outcome.failures, [])
        XCTAssertEqual(outcome.pending, [])
        for home in [".claude", ".agents"] {
            let skill: String = try String(
                contentsOf: folder.appendingPathComponent("\(home)/skills/plantoir-printing/SKILL.md"), encoding: .utf8)
            XCTAssertTrue(skill.contains("name: plantoir-printing"))
            XCTAssertTrue(skill.contains("printable: true"))
        }
        for name in AgentGuidance.rootFiles {
            let text: String = try String(contentsOf: folder.appendingPathComponent(name), encoding: .utf8)
            XCTAssertTrue(text.hasPrefix(AgentGuidance.sectionStart), name)
            XCTAssertTrue(text.contains("plantoir-printing"), "\(name) must name the skill")
            XCTAssertTrue(text.hasSuffix(AgentGuidance.sectionEnd + "\n"), name)
        }
        let second: AgentGuidance.Outcome = AgentGuidance.write(
            from: guidanceSource, into: folder, declined: { _ in nil }, forgetDeclined: { _ in })
        XCTAssertEqual(second.changed, 0, "a second pass changes nothing")
    }

    /// #485 E1: the graphs-and-diagrams skill travels the same way as the
    /// printing one, and both root files name it - so an assistant asked for
    /// "a graph of y = x^2" is pointed at the fences the site draws.
    func testTheGraphsSkillIsWrittenAndBothRootFilesNameIt() throws {
        let figureFences: [String: Any] = try SharedRulesContractTests.section("figureFences")
        let guidance: [String: Any] = try XCTUnwrap(figureFences["agentGuidance"] as? [String: Any])
        let skillName: String = try XCTUnwrap(guidance["skill"] as? String)
        let outcome: AgentGuidance.Outcome = AgentGuidance.write(
            from: guidanceSource, into: folder, declined: { _ in nil }, forgetDeclined: { _ in })
        XCTAssertEqual(outcome.failures, [])
        for home in [".claude", ".agents"] {
            let skill: String = try String(
                contentsOf: folder.appendingPathComponent("\(home)/skills/\(skillName)/SKILL.md"), encoding: .utf8)
            XCTAssertTrue(skill.contains("name: \(skillName)"), home)
            XCTAssertTrue(skill.contains("```functionplot"), home)
            XCTAssertTrue(skill.contains("% alt:"), home)
        }
        for name in AgentGuidance.rootFiles {
            let text: String = try String(contentsOf: folder.appendingPathComponent(name), encoding: .utf8)
            XCTAssertTrue(text.contains(skillName), "\(name) must name the \(skillName) skill")
        }
    }

    /// #455: the runnable-code skill travels the same way, and both root
    /// files name it - so an assistant asked to "make this example
    /// runnable" is pointed at `codeRunner: true` and ```python run, and
    /// (#493) at the Swift section's ```swift run.
    func testTheRunnableCodeSkillIsWrittenAndBothRootFilesNameIt() throws {
        let codeRunnerBlocks: [String: Any] = try SharedRulesContractTests.section("codeRunnerBlocks")
        let guidance: [String: Any] = try XCTUnwrap(codeRunnerBlocks["agentGuidance"] as? [String: Any])
        let skillName: String = try XCTUnwrap(guidance["skill"] as? String)
        let words: [String: Any] = try XCTUnwrap(codeRunnerBlocks["words"] as? [String: Any])
        let endInput: String = try XCTUnwrap(words["endInput"] as? String)
        let outcome: AgentGuidance.Outcome = AgentGuidance.write(
            from: guidanceSource, into: folder, declined: { _ in nil }, forgetDeclined: { _ in })
        XCTAssertEqual(outcome.failures, [])
        for home in [".claude", ".agents"] {
            let skill: String = try String(
                contentsOf: folder.appendingPathComponent("\(home)/skills/\(skillName)/SKILL.md"), encoding: .utf8)
            XCTAssertTrue(skill.contains("name: \(skillName)"), home)
            // #583: live input - the program stops and asks, and the end of
            // input has its button (named by the contract's word) - and the
            // box where a page cannot stop to ask, with the note line saying why.
            XCTAssertTrue(skill.contains("stops and asks"), home)
            XCTAssertTrue(skill.contains(endInput), home)
            XCTAssertTrue(skill.contains("input box"), home)
            XCTAssertTrue(skill.contains("plantoir: note:"), home)
            XCTAssertTrue(skill.contains("codeRunner: true"), home)
            XCTAssertTrue(skill.contains("```python run"), home)
            // #493: ONE skill for every language - Swift is a section of
            // it, not a second skill (codeRunnerBlocks.agentGuidance).
            XCTAssertTrue(skill.contains("## Swift"), home)
            XCTAssertTrue(skill.contains("```swift run"), home)
            XCTAssertTrue(skill.contains("readLine()"), home)
            // #585: every runnable block numbers its lines, so a traceback's
            // line is the one a student sees (codeRunnerBlocks.editor.lineNumbers).
            XCTAssertTrue(skill.contains("line numbers down the left"), home)
            XCTAssertTrue(skill.contains("look at line 3"), home)
        }
        for name in AgentGuidance.rootFiles {
            let text: String = try String(contentsOf: folder.appendingPathComponent(name), encoding: .utf8)
            XCTAssertTrue(text.contains(skillName), "\(name) must name the \(skillName) skill")
        }
    }

    /// #563: the quizzes skill travels the same way, and both root files name
    /// it - so an assistant asked to "add a 5-question check" is pointed at
    /// the `> [!quiz]` callout rather than a plain question or an embed.
    func testTheQuizzesSkillIsWrittenAndBothRootFilesNameIt() throws {
        let quizCallouts: [String: Any] = try SharedRulesContractTests.section("quizCallouts")
        let guidance: [String: Any] = try XCTUnwrap(quizCallouts["agentGuidance"] as? [String: Any])
        let skillName: String = try XCTUnwrap(guidance["skill"] as? String)
        let outcome: AgentGuidance.Outcome = AgentGuidance.write(
            from: guidanceSource, into: folder, declined: { _ in nil }, forgetDeclined: { _ in })
        XCTAssertEqual(outcome.failures, [])
        for home in [".claude", ".agents"] {
            let skill: String = try String(
                contentsOf: folder.appendingPathComponent("\(home)/skills/\(skillName)/SKILL.md"), encoding: .utf8)
            XCTAssertTrue(skill.contains("name: \(skillName)"), home)
            XCTAssertTrue(skill.contains("> [!quiz]"), home)
            XCTAssertTrue(skill.contains("plantoir-math-graphs"), home)
            XCTAssertTrue(skill.contains("plantoir-runnable-code"), home)
        }
        for name in AgentGuidance.rootFiles {
            let text: String = try String(contentsOf: folder.appendingPathComponent(name), encoding: .utf8)
            XCTAssertTrue(text.contains(skillName), "\(name) must name the \(skillName) skill")
        }
    }

    /// #596: the page-authoring skill travels the same way, names every
    /// feature skill it routes to, and both root files name it in their FIRST
    /// bullet - so an assistant asked for "a page explaining X with a diagram
    /// and a checklist" reads it before writing anything.
    func testThePageAuthoringSkillIsWrittenAndBothRootFilesRouteToItFirst() throws {
        let guidance: [String: Any] = try XCTUnwrap(try agentGuidanceContract()["pageAuthoringSkill"] as? [String: Any])
        let skillName: String = try XCTUnwrap(guidance["skill"] as? String)
        let routesTo: [String] = try XCTUnwrap(guidance["routesTo"] as? [String])
        XCTAssertEqual(routesTo.count, 4)
        let fileManager: FileManager = FileManager.default
        let outcome: AgentGuidance.Outcome = AgentGuidance.write(
            from: guidanceSource, into: folder, declined: { _ in nil }, forgetDeclined: { _ in })
        XCTAssertEqual(outcome.failures, [])
        for home in [".claude", ".agents"] {
            let skill: String = try String(
                contentsOf: folder.appendingPathComponent("\(home)/skills/\(skillName)/SKILL.md"), encoding: .utf8)
            XCTAssertTrue(skill.contains("name: \(skillName)"), home)
            for routed in routesTo {
                XCTAssertTrue(skill.contains("`\(routed)`"), "\(home): the skill must route to \(routed)")
                XCTAssertTrue(fileManager.fileExists(
                    atPath: folder.appendingPathComponent("\(home)/skills/\(routed)/SKILL.md").path),
                              "\(home): \(routed) must be written beside it")
            }
            XCTAssertTrue(skill.contains("```mermaid"), home)
            XCTAssertTrue(skill.contains("> [!"), home)
            XCTAssertTrue(skill.contains("Success criteria"), home)
            XCTAssertTrue(skill.contains("My Progress"), home)
            XCTAssertTrue(skill.contains("publish: false"), home)
            XCTAssertTrue(skill.contains("Media"), home)
        }
        for name in AgentGuidance.rootFiles {
            let text: String = try String(contentsOf: folder.appendingPathComponent(name), encoding: .utf8)
            let firstBullet: String = try XCTUnwrap(
                text.components(separatedBy: "\n- ").dropFirst().first, "\(name) must have a bullet")
            XCTAssertTrue(firstBullet.contains(skillName), "\(name) must name the \(skillName) skill first")
        }
    }

    /// #631: the handouts skill travels the same way, with its starter
    /// sources, and both root files name it - so an assistant asked for "a
    /// worksheet" or "a quiz to print" offers the house style. The printing
    /// and page-authoring skills name it too, and it stays OUT of the page
    /// routing table, since a handout made as a PDF is not part of a page.
    func testTheHandoutsSkillIsWrittenWithItsStartersAndEveryRouteToItNamesIt() throws {
        let contract: [String: Any] = try agentGuidanceContract()
        let guidance: [String: Any] = try XCTUnwrap(contract["handoutsSkill"] as? [String: Any])
        let skillName: String = try XCTUnwrap(guidance["skill"] as? String)
        let starters: [String] = try XCTUnwrap(guidance["starters"] as? [String])
        let mentionedBy: [String] = try XCTUnwrap(guidance["mentionedBy"] as? [String])
        let starterMacros: [String: Any] = try XCTUnwrap(guidance["starterMacros"] as? [String: Any])
        XCTAssertFalse(starterMacros.isEmpty)
        let hintsStarter: String = try XCTUnwrap(guidance["hintsStarter"] as? String)
        let offeredTemplate: [String: Any] = try XCTUnwrap(guidance["offeredTemplate"] as? [String: Any])
        let templateName: String = try XCTUnwrap(offeredTemplate["name"] as? String)
        let templateNamedIn: [String] = try XCTUnwrap(offeredTemplate["namedIn"] as? [String])
        XCTAssertFalse(templateNamedIn.isEmpty)
        XCTAssertFalse(starters.contains(hintsStarter), "every starter defines \\showanswers, and the hints wrapper does not")
        let pageAuthoring: [String: Any] = try XCTUnwrap(contract["pageAuthoringSkill"] as? [String: Any])
        let routesTo: [String] = try XCTUnwrap(pageAuthoring["routesTo"] as? [String])
        XCTAssertFalse(routesTo.contains(skillName), "a handout made as a PDF is not part of a page")
        XCTAssertFalse(starters.isEmpty)
        let outcome: AgentGuidance.Outcome = AgentGuidance.write(
            from: guidanceSource, into: folder, declined: { _ in nil }, forgetDeclined: { _ in })
        XCTAssertEqual(outcome.failures, [])
        for home in [".claude", ".agents"] {
            let skillFolder: URL = folder.appendingPathComponent("\(home)/skills/\(skillName)")
            let skill: String = try String(
                contentsOf: skillFolder.appendingPathComponent("SKILL.md"), encoding: .utf8)
            XCTAssertTrue(skill.contains("name: \(skillName)"), home)
            XCTAssertTrue(skill.contains("tectonic"), home)
            XCTAssertTrue(skill.contains("\\qa"), home)
            XCTAssertTrue(skill.contains("- Answers"), home)
            XCTAssertTrue(skill.contains("- Solutions"), home)
            XCTAssertTrue(skill.contains("print_school_name"), home)
            XCTAssertTrue(skill.contains("pdftoppm"), home)
            XCTAssertTrue(skill.contains("never inside `courses/`"), home)
            XCTAssertTrue(skill.contains("`plantoir-printing`"), home)
            for starter in starters {
                XCTAssertTrue(skill.contains("`" + starter + "`"), "\(home): the skill must name \(starter)")
                let source: String = try String(
                    contentsOf: skillFolder.appendingPathComponent(starter), encoding: .utf8)
                XCTAssertTrue(source.contains("\\showanswers"), "\(home): \(starter)")
            }
            for mentioning in mentionedBy {
                let other: String = try String(
                    contentsOf: folder.appendingPathComponent("\(home)/skills/\(mentioning)/SKILL.md"), encoding: .utf8)
                XCTAssertTrue(other.contains("`\(skillName)`"), "\(home): \(mentioning) must name \(skillName)")
            }
            // #765: the hints wrapper is written beside the starters, defines
            // \showhints (not \showanswers, which is why it is not one of
            // `starters`) and is named in the skill.
            let hints: String = try String(
                contentsOf: skillFolder.appendingPathComponent(hintsStarter), encoding: .utf8)
            XCTAssertTrue(hints.contains("\\showhints"), "\(home): \(hintsStarter)")
            XCTAssertTrue(skill.contains("`" + hintsStarter + "`"), "\(home): the skill must name \(hintsStarter)")
            // #765: the offered template's name is defined in exactly one
            // sentence of each skill that names it, so a rename is the
            // contract's value and one sentence per skill.
            for naming in templateNamedIn {
                let other: String = try String(
                    contentsOf: folder.appendingPathComponent("\(home)/skills/\(naming)/SKILL.md"), encoding: .utf8)
                let folded: String = PrintablePagesTests.foldingWhiteSpace(in: other)
                let wanted: String = PrintablePagesTests.foldingWhiteSpace(in: templateName)
                let times: Int = folded.components(separatedBy: wanted).count - 1
                XCTAssertEqual(times, 1, "\(home): \(naming) must name the template \(templateName) exactly once")
            }
            // #754: each macro a starter must carry is defined in the written
            // starter and named in the skill, so an edit to either cannot
            // drop a macro the other relies on.
            for (starter, value) in starterMacros {
                let macros: [String] = try XCTUnwrap(value as? [String], starter)
                XCTAssertFalse(macros.isEmpty, starter)
                let source: String = try String(
                    contentsOf: skillFolder.appendingPathComponent(starter), encoding: .utf8)
                for macro in macros {
                    let defined: Bool = source.contains("\\newcommand{\(macro)}") || source.contains("\\newlength{\(macro)}")
                    XCTAssertTrue(defined, "\(home): \(starter) must define \(macro)")
                    XCTAssertTrue(skill.contains("`\(macro)"), "\(home): the skill must name \(macro)")
                }
            }
        }
        for name in AgentGuidance.rootFiles {
            let text: String = try String(contentsOf: folder.appendingPathComponent(name), encoding: .utf8)
            XCTAssertTrue(text.contains(skillName), "\(name) must name the \(skillName) skill")
        }
    }

    /// #707: the unit-planning skill travels the same way, with its whole
    /// template, the fonts included, each the bytes the contract pins, and
    /// both root files name it. The handouts and page-authoring skills name
    /// it, and the handouts skill no longer calls handouts.json the ONE place
    /// under a dot folder an assistant may write. It stays out of the page
    /// routing table, since a plan is not part of a page.
    func testTheUnitPlanningSkillIsWrittenWithItsTemplateAndBothRootFilesNameIt() throws {
        let unitPlanning: [String: Any] = try SharedRulesContractTests.section("unitPlanning")
        let guidance: [String: Any] = try XCTUnwrap(unitPlanning["agentGuidance"] as? [String: Any])
        let skillName: String = try XCTUnwrap(guidance["skill"] as? String)
        let template: [String] = try XCTUnwrap(guidance["template"] as? [String])
        let fonts: [[String: Any]] = try XCTUnwrap(guidance["fonts"] as? [[String: Any]])
        let mentionedBy: [String] = try XCTUnwrap(guidance["mentionedBy"] as? [String])
        let pageAuthoring: [String: Any] = try XCTUnwrap(try agentGuidanceContract()["pageAuthoringSkill"] as? [String: Any])
        let routesTo: [String] = try XCTUnwrap(pageAuthoring["routesTo"] as? [String])
        XCTAssertFalse(routesTo.contains(skillName), "a unit plan is not part of a page")
        XCTAssertFalse(template.isEmpty)
        XCTAssertFalse(fonts.isEmpty)
        let outcome: AgentGuidance.Outcome = AgentGuidance.write(
            from: guidanceSource, into: folder, declined: { _ in nil }, forgetDeclined: { _ in })
        XCTAssertEqual(outcome.failures, [])
        for home in [".claude", ".agents"] {
            let skillFolder: URL = folder.appendingPathComponent("\(home)/skills/\(skillName)")
            let skill: String = try String(
                contentsOf: skillFolder.appendingPathComponent("SKILL.md"), encoding: .utf8)
            XCTAssertTrue(skill.contains("name: \(skillName)"), home)
            XCTAssertTrue(skill.contains("This working folder holds courses for Plantoir"), home)
            XCTAssertTrue(skill.contains(".internal/planning"), home)
            XCTAssertTrue(skill.contains("read_how_i_teach"), home)
            XCTAssertTrue(skill.contains("list_curriculum_expectations"), home)
            XCTAssertTrue(skill.contains("`plantoir-handouts`"), home)
            XCTAssertTrue(skill.contains("plan.json"), home)
            for file in template {
                XCTAssertTrue(FileManager.default.fileExists(atPath: skillFolder.appendingPathComponent(file).path),
                              "\(home): the template's \(file) must be written beside the skill")
            }
            for font in fonts {
                let file: String = try XCTUnwrap(font["file"] as? String)
                let bytes: Int = try XCTUnwrap(font["bytes"] as? Int)
                let sha256: String = try XCTUnwrap(font["sha256"] as? String)
                let data: Data = try Data(contentsOf: skillFolder.appendingPathComponent(file))
                XCTAssertEqual(data.count, bytes, "\(home): \(file)")
                XCTAssertEqual(ToolchainFingerprints.sha256(of: data), sha256, "\(home): \(file)")
            }
            for mentioning in mentionedBy {
                let other: String = try String(
                    contentsOf: folder.appendingPathComponent("\(home)/skills/\(mentioning)/SKILL.md"), encoding: .utf8)
                XCTAssertTrue(other.contains("`\(skillName)`"), "\(home): \(mentioning) must name \(skillName)")
                XCTAssertTrue(other.contains(".internal/planning/"), "\(home): \(mentioning) must name the plan folder")
            }
            let handouts: String = try String(
                contentsOf: folder.appendingPathComponent("\(home)/skills/plantoir-handouts/SKILL.md"), encoding: .utf8)
            XCTAssertFalse(handouts.contains("This is the one file in"), "\(home): handouts.json is no longer the only one")
        }
        for name in AgentGuidance.rootFiles {
            let text: String = try String(contentsOf: folder.appendingPathComponent(name), encoding: .utf8)
            XCTAssertTrue(text.contains(skillName), "\(name) must name the \(skillName) skill")
        }
    }

    /// #751: the test-authoring skill travels the same way, with every file
    /// `assessment.agentGuidance.testAuthoringSkill.templates` lists, and
    /// both root files name it. Each skill in `mentionedBy` names it, the
    /// skill names the handouts skill whose style it uses, and it stays out
    /// of the page routing table, since a test is not part of a page. The
    /// root files' handouts bullet no longer offers a test for marks.
    func testTheTestAuthoringSkillIsWrittenWithItsTemplatesAndBothRootFilesNameIt() throws {
        let assessment: [String: Any] = try SharedRulesContractTests.section("assessment")
        let agentGuidance: [String: Any] = try XCTUnwrap(assessment["agentGuidance"] as? [String: Any])
        let guidance: [String: Any] = try XCTUnwrap(agentGuidance["testAuthoringSkill"] as? [String: Any])
        let skillName: String = try XCTUnwrap(guidance["skill"] as? String)
        let templates: [String] = try XCTUnwrap(guidance["templates"] as? [String])
        let mentionedBy: [String] = try XCTUnwrap(guidance["mentionedBy"] as? [String])
        let usesStyleOf: String = try XCTUnwrap(guidance["usesStyleOf"] as? String)
        let kitChecker: String = try XCTUnwrap(guidance["kitChecker"] as? String)
        XCTAssertTrue(templates.contains(kitChecker), "the kit checker is written with the skill")
        let pageAuthoring: [String: Any] = try XCTUnwrap(try agentGuidanceContract()["pageAuthoringSkill"] as? [String: Any])
        let routesTo: [String] = try XCTUnwrap(pageAuthoring["routesTo"] as? [String])
        XCTAssertFalse(routesTo.contains(skillName), "a test is not part of a page")
        XCTAssertFalse(templates.isEmpty)
        XCTAssertFalse(mentionedBy.isEmpty)
        let outcome: AgentGuidance.Outcome = AgentGuidance.write(
            from: guidanceSource, into: folder, declined: { _ in nil }, forgetDeclined: { _ in })
        XCTAssertEqual(outcome.failures, [])
        for home in [".claude", ".agents"] {
            let skillFolder: URL = folder.appendingPathComponent("\(home)/skills/\(skillName)")
            let skill: String = try String(
                contentsOf: skillFolder.appendingPathComponent("SKILL.md"), encoding: .utf8)
            XCTAssertTrue(skill.contains("name: \(skillName)"), home)
            XCTAssertTrue(skill.contains("This working folder holds courses for Plantoir"), home)
            XCTAssertTrue(skill.contains("`\(usesStyleOf)`"), "\(home): the skill must name \(usesStyleOf)")
            XCTAssertTrue(skill.contains("handouts.json"), home)
            XCTAssertTrue(skill.contains("read_how_i_teach"), home)
            XCTAssertTrue(skill.contains(kitChecker), "\(home): the skill must say how to run \(kitChecker)")
            for file in templates {
                XCTAssertTrue(FileManager.default.fileExists(atPath: skillFolder.appendingPathComponent(file).path),
                              "\(home): \(file) must be written beside the skill")
            }
            for mentioning in mentionedBy {
                let other: String = try String(
                    contentsOf: folder.appendingPathComponent("\(home)/skills/\(mentioning)/SKILL.md"), encoding: .utf8)
                XCTAssertTrue(other.contains("`\(skillName)`"), "\(home): \(mentioning) must name \(skillName)")
            }
        }
        for name in AgentGuidance.rootFiles {
            let text: String = try String(contentsOf: folder.appendingPathComponent(name), encoding: .utf8)
            XCTAssertTrue(text.contains(skillName), "\(name) must name the \(skillName) skill")
            XCTAssertFalse(text.contains("a quiz or test for marks"), "\(name): a unit test is no longer the handouts skill's")
        }
    }

    /// #750 (750a): the marking skill travels the same way, with every
    /// script, template and reference `assessment.agentGuidance.markingSkill`
    /// lists, and both root files name it. Each skill in `mentionedBy` names
    /// it (the test-authoring skill's one-time offer, and the two lists of
    /// the places under `.internal` a skill may write), the skill says where
    /// its pointer file lives and how to run its never-adapted runner, and
    /// it stays out of the page routing table: marking is not part of a page.
    func testTheMarkingSkillIsWrittenWithItsScriptsAndBothRootFilesNameIt() throws {
        let assessment: [String: Any] = try SharedRulesContractTests.section("assessment")
        let agentGuidance: [String: Any] = try XCTUnwrap(assessment["agentGuidance"] as? [String: Any])
        let guidance: [String: Any] = try XCTUnwrap(agentGuidance["markingSkill"] as? [String: Any])
        let skillName: String = try XCTUnwrap(guidance["skill"] as? String)
        if try isHeld(skillName) {
            try assertHeldSkillIsNotWritten(skillName)
            return
        }
        let scripts: [String] = try XCTUnwrap(guidance["scripts"] as? [String])
        let templates: [String] = try XCTUnwrap(guidance["templates"] as? [String])
        let references: [String] = try XCTUnwrap(guidance["references"] as? [String])
        let mentionedBy: [String] = try XCTUnwrap(guidance["mentionedBy"] as? [String])
        let runner: String = try XCTUnwrap(guidance["runner"] as? String)
        let folders: [String: Any] = try XCTUnwrap(assessment["folders"] as? [String: Any])
        let pointerFile: [String: Any] = try XCTUnwrap(folders["pointerFile"] as? [String: Any])
        let pointerPath: String = try XCTUnwrap(pointerFile["path"] as? String)
        XCTAssertTrue(scripts.contains(runner), "the runner is written with the skill")
        XCTAssertFalse(scripts.isEmpty)
        XCTAssertFalse(templates.isEmpty)
        XCTAssertFalse(references.isEmpty)
        XCTAssertFalse(mentionedBy.isEmpty)
        let pageAuthoring: [String: Any] = try XCTUnwrap(try agentGuidanceContract()["pageAuthoringSkill"] as? [String: Any])
        let routesTo: [String] = try XCTUnwrap(pageAuthoring["routesTo"] as? [String])
        XCTAssertFalse(routesTo.contains(skillName), "marking is not part of a page")
        let outcome: AgentGuidance.Outcome = AgentGuidance.write(
            from: guidanceSource, into: folder, declined: { _ in nil }, forgetDeclined: { _ in })
        XCTAssertEqual(outcome.failures, [])
        let pointerInSkill: String = pointerPath.replacingOccurrences(of: "courses/<CODE>/", with: "")
        for home in [".claude", ".agents"] {
            let skillFolder: URL = folder.appendingPathComponent("\(home)/skills/\(skillName)")
            let skill: String = try String(
                contentsOf: skillFolder.appendingPathComponent("SKILL.md"), encoding: .utf8)
            XCTAssertTrue(skill.contains("name: \(skillName)"), home)
            XCTAssertTrue(skill.contains("This working folder holds courses for Plantoir"), home)
            XCTAssertTrue(skill.contains("read_how_i_teach"), home)
            XCTAssertTrue(skill.contains(pointerInSkill), "\(home): the skill must say where its pointer file lives")
            XCTAssertTrue(skill.contains(runner), "\(home): the skill must say how to run \(runner)")
            var files: [String] = scripts
            files.append(contentsOf: templates)
            files.append(contentsOf: references)
            for file in files {
                XCTAssertTrue(FileManager.default.fileExists(atPath: skillFolder.appendingPathComponent(file).path),
                              "\(home): \(file) must be written beside the skill")
            }
            for mentioning in mentionedBy {
                let other: String = try String(
                    contentsOf: folder.appendingPathComponent("\(home)/skills/\(mentioning)/SKILL.md"), encoding: .utf8)
                XCTAssertTrue(other.contains("`\(skillName)`"), "\(home): \(mentioning) must name \(skillName)")
            }
        }
        for name in AgentGuidance.rootFiles {
            let text: String = try String(contentsOf: folder.appendingPathComponent(name), encoding: .utf8)
            XCTAssertTrue(text.contains(skillName), "\(name) must name the \(skillName) skill")
        }
    }

    /// #752: the report-comments skill travels the same way, with its
    /// reference, and both root files name it. Every script it `uses` is
    /// written in the marking skill's folder beside it (it has no scripts of
    /// its own: the names go in through `plantoir-marking`'s one name step),
    /// each skill in `mentionedBy` names it, and it stays out of the page
    /// routing table: report comments are not part of a page.
    func testTheReportCommentsSkillIsWrittenAndBothRootFilesNameIt() throws {
        let assessment: [String: Any] = try SharedRulesContractTests.section("assessment")
        let agentGuidance: [String: Any] = try XCTUnwrap(assessment["agentGuidance"] as? [String: Any])
        let guidance: [String: Any] = try XCTUnwrap(agentGuidance["reportCommentsSkill"] as? [String: Any])
        let skillName: String = try XCTUnwrap(guidance["skill"] as? String)
        if try isHeld(skillName) {
            try assertHeldSkillIsNotWritten(skillName)
            return
        }
        let references: [String] = try XCTUnwrap(guidance["references"] as? [String])
        let uses: [String] = try XCTUnwrap(guidance["uses"] as? [String])
        let mentionedBy: [String] = try XCTUnwrap(guidance["mentionedBy"] as? [String])
        XCTAssertFalse(references.isEmpty)
        XCTAssertFalse(uses.isEmpty)
        XCTAssertFalse(mentionedBy.isEmpty)
        let pageAuthoring: [String: Any] = try XCTUnwrap(try agentGuidanceContract()["pageAuthoringSkill"] as? [String: Any])
        let routesTo: [String] = try XCTUnwrap(pageAuthoring["routesTo"] as? [String])
        XCTAssertFalse(routesTo.contains(skillName), "report comments are not part of a page")
        let outcome: AgentGuidance.Outcome = AgentGuidance.write(
            from: guidanceSource, into: folder, declined: { _ in nil }, forgetDeclined: { _ in })
        XCTAssertEqual(outcome.failures, [])
        for home in [".claude", ".agents"] {
            let skillsFolder: URL = folder.appendingPathComponent("\(home)/skills")
            let skillFolder: URL = skillsFolder.appendingPathComponent(skillName)
            let skill: String = try String(
                contentsOf: skillFolder.appendingPathComponent("SKILL.md"), encoding: .utf8)
            XCTAssertTrue(skill.contains("name: \(skillName)"), home)
            XCTAssertTrue(skill.contains("This working folder holds courses for Plantoir"), home)
            XCTAssertTrue(skill.contains("read_how_i_teach"), home)
            for file in references {
                XCTAssertTrue(FileManager.default.fileExists(atPath: skillFolder.appendingPathComponent(file).path),
                              "\(home): \(file) must be written beside the skill")
            }
            for used in uses {
                XCTAssertTrue(FileManager.default.fileExists(atPath: skillsFolder.appendingPathComponent(used).path),
                              "\(home): \(used) must be written with the skill it belongs to")
                let fileName: String = URL(fileURLWithPath: used).lastPathComponent
                XCTAssertTrue(skill.contains(fileName), "\(home): the skill must say how to run \(fileName)")
            }
            for mentioning in mentionedBy {
                let other: String = try String(
                    contentsOf: skillsFolder.appendingPathComponent("\(mentioning)/SKILL.md"), encoding: .utf8)
                XCTAssertTrue(other.contains("`\(skillName)`"), "\(home): \(mentioning) must name \(skillName)")
            }
        }
        for name in AgentGuidance.rootFiles {
            let text: String = try String(contentsOf: folder.appendingPathComponent(name), encoding: .utf8)
            XCTAssertTrue(text.contains(skillName), "\(name) must name the \(skillName) skill")
        }
    }

    /// #750 hold (review M3): the two tests above were the ones that proved
    /// the marking and report-comments skills are written, named by the root
    /// files and by every skill in `mentionedBy`. While a skill is in
    /// `printablePages.agentGuidance.held.skills` each asserts the opposite
    /// (the skill is in neither home and neither root file names it) and
    /// stops; when the release that brings it back shortens that list, each
    /// asserts again that it IS written, so nothing it needs (the root
    /// bullets, the `.internal/marking` lines `mentionedBy` names) can stay
    /// missing silently.
    private func isHeld(_ skillName: String) throws -> Bool {
        let guidance: [String: Any] = try agentGuidanceContract()
        guard let held: [String: Any] = guidance["held"] as? [String: Any] else {
            return false
        }
        guard let skills: [String: Any] = held["skills"] as? [String: Any] else {
            return false
        }
        return skills[skillName] != nil
    }

    private func assertHeldSkillIsNotWritten(_ skillName: String) throws {
        let outcome: AgentGuidance.Outcome = AgentGuidance.write(
            from: guidanceSource, into: folder, declined: { _ in nil }, forgetDeclined: { _ in })
        XCTAssertEqual(outcome.failures, [])
        for home in [".claude", ".agents"] {
            let skillFolder: URL = folder.appendingPathComponent("\(home)/skills/\(skillName)")
            XCTAssertFalse(FileManager.default.fileExists(atPath: skillFolder.path), "\(home): \(skillName) is held, and must not be written")
        }
        for name in AgentGuidance.rootFiles {
            let text: String = try String(contentsOf: folder.appendingPathComponent(name), encoding: .utf8)
            XCTAssertFalse(text.contains(skillName), "\(name) must not name the held \(skillName) skill")
        }
    }

    /// #750 (2026-11-13): the marking and report-comments skills are HELD
    /// from this release (`printablePages.agentGuidance.held`). A freshly
    /// prepared working folder holds neither skill in either home, neither
    /// root file names them, and no file written into either home names
    /// them except in a skill `held.mayStillName` lists, which says what to
    /// do when they are absent. Each held skill is still kept whole in
    /// `held.place`, so the next release can bring it back by moving it.
    /// The blocks `assessment.held.keys` names are still in the contract.
    func testHeldSkillsAreNotWrittenAndNothingWrittenNamesThem() throws {
        let held: [String: Any] = try XCTUnwrap(try agentGuidanceContract()["held"] as? [String: Any])
        let heldSkills: [String: Any] = try XCTUnwrap(held["skills"] as? [String: Any])
        let place: String = try XCTUnwrap(held["place"] as? String)
        let mayStillName: [String: Any] = try XCTUnwrap(held["mayStillName"] as? [String: Any])
        XCTAssertFalse(heldSkills.isEmpty)
        let assessment: [String: Any] = try SharedRulesContractTests.section("assessment")
        let assessmentHeld: [String: Any] = try XCTUnwrap(assessment["held"] as? [String: Any])
        let assessmentHeldSkills: [String] = try XCTUnwrap(assessmentHeld["skills"] as? [String])
        for skillName in assessmentHeldSkills {
            XCTAssertNotNil(heldSkills[skillName], "assessment.held names \(skillName), which agentGuidance.held does not hold")
        }
        for key in try XCTUnwrap(assessmentHeld["keys"] as? [String]) {
            var node: Any? = assessment
            for part in key.components(separatedBy: ".") {
                node = (node as? [String: Any])?[part]
            }
            XCTAssertNotNil(node, "assessment.\(key) is held, so it is kept")
        }

        let outcome: AgentGuidance.Outcome = AgentGuidance.write(
            from: guidanceSource, into: folder, declined: { _ in nil }, forgetDeclined: { _ in })
        XCTAssertEqual(outcome.failures, [])
        let fileManager: FileManager = FileManager.default
        for (skillName, _) in heldSkills {
            let kept: URL = PrintablePagesTests.repositoryRoot()
                .appendingPathComponent(place).appendingPathComponent(skillName).appendingPathComponent("SKILL.md")
            XCTAssertTrue(fileManager.fileExists(atPath: kept.path), "\(skillName) is kept in \(place)")
            for home in [".claude", ".agents"] {
                let skillFolder: URL = folder.appendingPathComponent("\(home)/skills/\(skillName)")
                XCTAssertFalse(fileManager.fileExists(atPath: skillFolder.path), "\(home): \(skillName) is held, and must not be written")
            }
            for name in AgentGuidance.rootFiles {
                let text: String = try String(contentsOf: folder.appendingPathComponent(name), encoding: .utf8)
                XCTAssertFalse(text.contains(skillName), "\(name) must not name the held \(skillName) skill")
            }
        }
        for home in [".claude", ".agents"] {
            let skillsFolder: URL = folder.appendingPathComponent("\(home)/skills")
            let written: [URL] = try fileManager.contentsOfDirectory(
                at: skillsFolder, includingPropertiesForKeys: nil, options: [.skipsHiddenFiles])
            XCTAssertFalse(written.isEmpty, "\(home): the other skills are written")
            for skillFolder in written {
                let writtenSkill: String = skillFolder.lastPathComponent
                if mayStillName[writtenSkill] != nil {
                    continue
                }
                let enumerator: FileManager.DirectoryEnumerator? = fileManager.enumerator(
                    at: skillFolder, includingPropertiesForKeys: [.isRegularFileKey])
                while let file = enumerator?.nextObject() as? URL {
                    let isFile: Bool = (try? file.resourceValues(forKeys: [.isRegularFileKey]).isRegularFile) ?? false
                    if !isFile {
                        continue
                    }
                    guard let text = try? String(contentsOf: file, encoding: .utf8) else {
                        continue
                    }
                    for (skillName, _) in heldSkills {
                        XCTAssertFalse(text.contains(skillName),
                                       "\(home)/skills/\(writtenSkill)/\(file.lastPathComponent) names the held \(skillName) skill")
                    }
                }
            }
        }
    }

    /// #758: every phrase `printablePages.agentGuidance.mustSay` pins is in
    /// its skill as written into both homes, matched with white space folded
    /// as the contract's rule says, and every key names a skill that is
    /// written. Later pieces add their phrases to the contract, not here.
    func testEverySkillSaysWhatTheContractSaysItMust() throws {
        let mustSay: [String: Any] = try XCTUnwrap(try agentGuidanceContract()["mustSay"] as? [String: Any])
        let held: [String: Any] = try XCTUnwrap(try agentGuidanceContract()["held"] as? [String: Any])
        let heldSkills: [String: Any] = try XCTUnwrap(held["skills"] as? [String: Any])
        let outcome: AgentGuidance.Outcome = AgentGuidance.write(
            from: guidanceSource, into: folder, declined: { _ in nil }, forgetDeclined: { _ in })
        XCTAssertEqual(outcome.failures, [])
        var pinnedSkills: Int = 0
        for (skillName, value) in mustSay {
            if skillName == "rule" {
                continue
            }
            if heldSkills[skillName] != nil {
                // Held (#750): its pins are checked against its kept folder by
                // its own Python tests; here it must not be written at all.
                for home in [".claude", ".agents"] {
                    let file: URL = folder.appendingPathComponent("\(home)/skills/\(skillName)/SKILL.md")
                    XCTAssertFalse(FileManager.default.fileExists(atPath: file.path), "\(home): \(skillName) is held")
                }
                continue
            }
            let phrases: [String] = try XCTUnwrap(value as? [String], "\(skillName) must be a list of phrases")
            XCTAssertFalse(phrases.isEmpty, skillName)
            pinnedSkills += 1
            for home in [".claude", ".agents"] {
                let file: URL = folder.appendingPathComponent("\(home)/skills/\(skillName)/SKILL.md")
                guard FileManager.default.fileExists(atPath: file.path) else {
                    XCTFail("\(home): mustSay names \(skillName), and no such skill is written")
                    continue
                }
                let skill: String = try String(contentsOf: file, encoding: .utf8)
                let folded: String = PrintablePagesTests.foldingWhiteSpace(in: skill)
                let foldedWithoutQuoteMarks: String = PrintablePagesTests.foldingWhiteSpaceAndQuoteMarks(in: skill)
                for phrase in phrases {
                    let wanted: String = PrintablePagesTests.foldingWhiteSpace(in: phrase)
                    let found: Bool = folded.contains(wanted) || foldedWithoutQuoteMarks.contains(wanted)
                    XCTAssertTrue(found, "\(home): \(skillName) must say \(phrase)")
                }
            }
        }
        XCTAssertGreaterThan(pinnedSkills, 0, "mustSay pins no skill at all")
    }

    /// Every run of white space, a line break included, as one space
    /// (`mustSay.rule`), so re-wrapping a paragraph never breaks a pin.
    private static func foldingWhiteSpace(in text: String) -> String {
        return text.replacingOccurrences(of: "\\s+", with: " ", options: .regularExpression)
    }

    /// The same, with the `>` marks that begin a callout's or a quote's lines
    /// dropped as well, so a sentence wrapped inside `> ` lines is found.
    private static func foldingWhiteSpaceAndQuoteMarks(in text: String) -> String {
        let joined: String = text.replacingOccurrences(
            of: "\\s*\\n[ \\t]*(?:>[ \\t]*)*", with: " ", options: .regularExpression)
        return foldingWhiteSpace(in: joined)
    }

    func testATeachersOwnFileIsAskedAboutNotWrittenAndTheirSkillsAreLeftAlone() throws {
        let fileManager: FileManager = FileManager.default
        let own: String = "# My own notes for Claude\n\nAlways use British spelling.\n"
        try own.write(to: folder.appendingPathComponent("CLAUDE.md"), atomically: true, encoding: .utf8)
        let sibling: URL = folder.appendingPathComponent(".claude/skills/my-own-skill/SKILL.md")
        try fileManager.createDirectory(at: sibling.deletingLastPathComponent(), withIntermediateDirectories: true)
        try "mine\n".write(to: sibling, atomically: true, encoding: .utf8)
        let settings: URL = folder.appendingPathComponent(".claude/settings.local.json")
        try "{}\n".write(to: settings, atomically: true, encoding: .utf8)

        let outcome: AgentGuidance.Outcome = AgentGuidance.write(
            from: guidanceSource, into: folder, declined: { _ in nil }, forgetDeclined: { _ in })

        XCTAssertEqual(outcome.pending.count, 1)
        XCTAssertEqual(outcome.pending.first?.fileName, "CLAUDE.md")
        XCTAssertEqual(try String(contentsOf: folder.appendingPathComponent("CLAUDE.md"), encoding: .utf8), own,
                       "never appended without a yes")
        XCTAssertEqual(try String(contentsOf: sibling, encoding: .utf8), "mine\n")
        XCTAssertEqual(try String(contentsOf: settings, encoding: .utf8), "{}\n")
        XCTAssertTrue(fileManager.fileExists(atPath: folder.appendingPathComponent(".claude/skills/plantoir-printing/SKILL.md").path),
                      "the skills are written whatever the answer")

        // Add: below their text, which is left exactly as it was.
        XCTAssertTrue(AgentGuidance.appendAfterYes(try XCTUnwrap(outcome.pending.first)))
        let after: String = try String(contentsOf: folder.appendingPathComponent("CLAUDE.md"), encoding: .utf8)
        XCTAssertTrue(after.hasPrefix(own + "\n" + AgentGuidance.sectionStart), after)
        let again: AgentGuidance.Outcome = AgentGuidance.write(
            from: guidanceSource, into: folder, declined: { _ in nil }, forgetDeclined: { _ in })
        XCTAssertEqual(again.pending, [], "once it has the section, it is kept up to date without asking")
    }

    func testNotNowIsRememberedUntilTheWordsChangeOrTheFileGoes() throws {
        let defaults: UserDefaults = try XCTUnwrap(UserDefaults(suiteName: "plantoir-tests-\(UUID().uuidString)"))
        let pending: AgentGuidance.PendingAppend = AgentGuidance.PendingAppend(
            fileName: "CLAUDE.md", fileURL: folder.appendingPathComponent("CLAUDE.md"), body: "NEW")
        AgentGuidance.rememberDeclined(pending, in: defaults)
        let stored: String? = AgentGuidance.declinedSignature(forPath: pending.fileURL.path, in: defaults)
        XCTAssertEqual(AgentGuidance.action(existing: "Mine.\n", body: "NEW", declinedSignature: stored), .leave)
        XCTAssertEqual(AgentGuidance.action(existing: "Mine.\n", body: "NEWER", declinedSignature: stored), .ask)
        AgentGuidance.forgetDeclined(forPath: pending.fileURL.path, in: defaults)
        XCTAssertNil(AgentGuidance.declinedSignature(forPath: pending.fileURL.path, in: defaults))
    }

    /// Implementation review S1: a guidance write that fails is a notice and a
    /// trail line, and NEVER makes the folder "not ready".
    func testAGuidanceFailureNeverHoldsTheFolderBack() throws {
        try "not a folder".write(to: folder.appendingPathComponent(".claude"), atomically: true, encoding: .utf8)
        let outcome: AgentGuidance.Outcome = AgentGuidance.write(
            from: guidanceSource, into: folder, declined: { _ in nil }, forgetDeclined: { _ in })
        XCTAssertFalse(outcome.failures.isEmpty, "a file where a folder belongs cannot hold the skill")

        let readiness: ToolchainReadiness = ToolchainReadiness.shared
        readiness.noteReadyForTests(folder)
        readiness.applyGuidance(outcome, to: folder)
        XCTAssertEqual(readiness.state(of: folder), .ready)
        XCTAssertNil(readiness.reasonToWait(folder), "Preview, Deploy and New Course must not wait on guidance")
        XCTAssertNotNil(readiness.guidanceNotices[FolderIdentity.canonicalPath(folder.path)])
        readiness.dismissGuidanceNotice(for: folder)
        readiness.forgetEverything(about: folder)
    }

    /// And the toolchain copy no longer writes the guidance at all, so its
    /// own outcome cannot be failed by it.
    func testTheToolchainCopyDoesNotWriteTheGuidance() throws {
        let source: String = try String(
            contentsOf: UserFacingLabelWordsTests.macAppRoot().appendingPathComponent("QuartzTeachers/Models/WorkspaceModel.swift"),
            encoding: .utf8)
        XCTAssertFalse(source.contains("AgentGuidance.write("), "the copy's outcome decides readiness; guidance must stay out of it")
    }
}
