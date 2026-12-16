import XCTest
@testable import QuartzTeachers

/// "Get Ready for the Start of the Year" and check_section's third group
/// (#96): the contract's cases run through the real MCP pair on a course on
/// disk, the plan code, the undo, the trail, and the app's own act.
@MainActor
final class StartOfYearTests: XCTestCase {

    // MARK: - Stored properties

    private var previousTrail: ProblemReportStore = ActivityTrail.store
    private var trailFolder: URL = URL(fileURLWithPath: "/")

    // MARK: - Set up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        trailFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("start-of-year-trail-\(UUID().uuidString)")
        ActivityTrail.store = ProblemReportStore(folderURL: trailFolder)
        StartOfYearUndoRegistry.shared.forgetAll()
        CourseActivity.reset()
    }

    override func tearDown() async throws {
        ActivityTrail.store = previousTrail
        try? FileManager.default.removeItem(at: trailFolder)
        StartOfYearUndoRegistry.shared.forgetAll()
        FakePreview.shared.forget()
        SectionWindowControllers.shared.forgetAll()
        // A run a test left counted (a break that never ends it) is let go
        // here, with whatever still waits for it, so it fails only its own
        // test and never the next one (#912 eve-b).
        CourseActivity.reset()
    }

    // MARK: - The contract: startOfYear.cases

    /// `shared-rules.json` → `startOfYear.cases`, each laid out as a real
    /// course and run through `plan_prepare_for_start_of_year` then
    /// `prepare_for_start_of_year` with the plan's code, over MCP.
    func testStartOfYearAsTheContractSays() async throws {
        let rules: [String: Any] = try StartOfYearTests.rules("startOfYear")
        let cases: [[String: Any]] = try XCTUnwrap(rules["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 16)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            // `curriculumFolders` is the course's `curriculum_folders`,
            // written before the course is read (#614).
            var declared: [String]? = nil
            if let field = testCase["curriculumFolders"] {
                declared = try XCTUnwrap(field as? [String], "\(name): curriculumFolders is a list of folder names")
            }
            let made = try AssistFixture.makeRunner(surface: .mcp, curriculumFolders: declared)
            defer { try? FileManager.default.removeItem(at: made.root) }
            if let declared {
                XCTAssertEqual(made.course.configuration.curriculumFolders, declared,
                               "\(name): the course did not read its curriculum folders")
            }

            if let naming = testCase["naming"] as? [String: String] {
                made.course.configuration.unitWord = naming["word"] ?? "Unit"
                made.course.configuration.classPageScheme = ClassPageScheme.reading(naming["scheme"])
                made.course.configuration.classNoun = ClassNoun.reading(naming["noun"])
                try made.course.configuration.write(
                    to: made.course.directoryURL.appendingPathComponent("course_config.json")
                )
            }
            let pages: [[String: Any]] = try XCTUnwrap(testCase["pages"] as? [[String: Any]])
            let urls: [String: URL] = try StartOfYearTests.layOut(pages, in: made.course)
            var before: [String: String] = [:]
            for (title, url) in urls {
                before[title] = try String(contentsOf: url, encoding: .utf8)
            }

            let planned: AssistToolOutcome = await made.runner.run(call: StartOfYearTests.call(
                "plan_prepare_for_start_of_year", ["course": "ICS3U", "section": 1]
            ))
            let code: String = try XCTUnwrap(
                StartOfYearPlanner.planCode(in: planned.detail), "\(name): the plan carries no code"
            )
            if let expectedNames = testCase["expectPlanNames"] as? [[String: String]] {
                let lines: [String] = planned.detail.components(separatedBy: "\n")
                for expected in expectedNames {
                    let page: String = try XCTUnwrap(expected["page"])
                    let expectedName: String
                    if let folder = expected["folder"] {
                        expectedName = StartOfYearWording.pageNameInFolder(page: page, folder: folder)
                    } else {
                        expectedName = StartOfYearWording.pageName(page: page)
                    }
                    var found: Bool = false
                    for line in lines where line.hasPrefix("• " + expectedName + " — ") {
                        found = true
                    }
                    XCTAssertTrue(found, "\(name): no line names the page as \(expectedName):\n\(planned.detail)")
                }
                for line in lines {
                    XCTAssertFalse(line.contains(".md"), "\(name): a path in the plan: \(line)")
                    XCTAssertFalse(line.contains("courses/"), "\(name): a path in the plan: \(line)")
                }
            }
            if let fragment = testCase["expectIntroContains"] as? String {
                XCTAssertTrue(planned.detail.contains(fragment), "\(name): \(planned.detail)")
            }
            if let warnings = testCase["expectWarnings"] as? [String] {
                let plan: StartOfYearPlan = try StartOfYearTests.plan(made)
                for warning in warnings {
                    switch warning {
                    case "firstClassIsHidden":
                        XCTAssertTrue(plan.warnings().contains(StartOfYearWording.firstClassIsHidden(
                            first: plan.firstClass.displayTitle, noun: plan.noun.singular
                        )), "\(name): no \(warning) warning")
                    default:
                        XCTFail("\(name): a warning this runner does not know: \(warning)")
                    }
                }
            }

            _ = await made.runner.run(call: StartOfYearTests.call(
                "prepare_for_start_of_year", ["course": "ICS3U", "section": 1, "planCode": code]
            ))

            for title in testCase["expectDraft"] as? [String] ?? [] {
                let url: URL = try XCTUnwrap(urls[title], "\(name): no page \(title)")
                let after: String = try String(contentsOf: url, encoding: .utf8)
                XCTAssertEqual(
                    PageVisibilityReader.answer(in: after, forSection: 1), .hidden,
                    "\(name): “\(title)” should be in draft:\n\(after)"
                )
                XCTAssertEqual(
                    StartOfYearTests.body(after), StartOfYearTests.body(before[title] ?? ""),
                    "\(name): “\(title)” says something different now"
                )
                XCTAssertEqual(
                    StartOfYearTests.dateLines(after), StartOfYearTests.dateLines(before[title] ?? ""),
                    "\(name): “\(title)” was re-dated"
                )
            }
            for title in testCase["expectUntouched"] as? [String] ?? [] {
                let url: URL = try XCTUnwrap(urls[title], "\(name): no page \(title)")
                XCTAssertEqual(
                    try String(contentsOf: url, encoding: .utf8), before[title],
                    "\(name): “\(title)” was written to"
                )
            }
            if let embedded = testCase["expectFrontPageEmbeds"] as? String {
                let front: String = try String(
                    contentsOf: SectionIndexPointer.indexURL(forSection: 1, in: made.course), encoding: .utf8
                )
                XCTAssertTrue(front.contains("![[\(embedded)]]"), "\(name): the front page reads\n\(front)")
                for (title, url) in urls where title != embedded && url.deletingLastPathComponent().lastPathComponent == "All Classes" {
                    XCTAssertFalse(front.contains("![[\(title)]]"), "\(name): the front page still embeds \(title)")
                }
            }
            if testCase["runTwice"] as? Bool == true {
                var once: [String: String] = [:]
                for (title, url) in urls {
                    once[title] = try String(contentsOf: url, encoding: .utf8)
                }
                let again: AssistToolOutcome = await made.runner.run(call: StartOfYearTests.call(
                    "plan_prepare_for_start_of_year", ["course": "ICS3U", "section": 1]
                ))
                let secondCode: String = try XCTUnwrap(StartOfYearPlanner.planCode(in: again.detail))
                let second: AssistToolOutcome = await made.runner.run(call: StartOfYearTests.call(
                    "prepare_for_start_of_year", ["course": "ICS3U", "section": 1, "planCode": secondCode]
                ))
                XCTAssertEqual(
                    second.summary,
                    StartOfYearWording.nothingToDo(first: "Unit 1, Day 1", nouns: "classes"),
                    name
                )
                for (title, url) in urls {
                    XCTAssertEqual(try String(contentsOf: url, encoding: .utf8), once[title], "\(name): \(title)")
                }
            }
        }
    }

    // MARK: - The contract: sectionCheck.cases

    /// `shared-rules.json` → `sectionCheck.cases`: the graph's three groups,
    /// and check_section's text naming each page under the right paragraph.
    func testSectionCheckGroupsAsTheContractSays() async throws {
        let rules: [String: Any] = try StartOfYearTests.rules("sectionCheck")
        let cases: [[String: Any]] = try XCTUnwrap(rules["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 7)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let made = try AssistFixture.makeRunner(surface: .mcp)
            defer { try? FileManager.default.removeItem(at: made.root) }
            let pages: [[String: Any]] = try XCTUnwrap(testCase["pages"] as? [[String: Any]])
            _ = try StartOfYearTests.layOut(pages, in: made.course)

            let graph: AssistSectionGraph = AssistSectionGraph.read(
                forSection: 1, in: made.course, workspaceURL: made.root
            )
            let excluded: Set<String> = AssistSectionGraph.pagesNeverInTheAudit(of: graph, in: made.course)

            var links: [[String]] = []
            for link in graph.linksIntoHiddenPages() {
                var from: String = link.fromRelativePath
                for page in graph.pages where page.relativePath == link.fromRelativePath {
                    from = page.displayTitle
                }
                links.append([from, link.toTitle])
            }
            XCTAssertEqual(
                StartOfYearTests.sorted(links),
                StartOfYearTests.sorted(testCase["expectLinksIntoHidden"] as? [[String]] ?? []),
                "\(name): links into hidden pages"
            )
            var nowhere: [String] = []
            for page in graph.visiblePagesNothingLinksTo(leavingOut: excluded) {
                nowhere.append(page.displayTitle)
            }
            XCTAssertEqual(
                nowhere.sorted(), (testCase["expectLinkedFromNowhere"] as? [String] ?? []).sorted(),
                "\(name): linked from nowhere"
            )
            var missed: [String] = []
            for page in graph.visiblePagesLinkedButMissed(leavingOut: excluded) {
                missed.append(page.displayTitle)
            }
            XCTAssertEqual(
                missed.sorted(), (testCase["expectLinkedButMissed"] as? [String] ?? []).sorted(),
                "\(name): linked but missed"
            )

            // The text: each group's pages under its own paragraph.
            let checked: AssistToolOutcome = await made.runner.run(call: StartOfYearTests.call(
                "check_section", ["course": "ICS3U", "section": 1]
            ))
            let paragraphs: [String] = checked.detail.components(separatedBy: "\n\n")
            for page in graph.visiblePagesLinkedButMissed(leavingOut: excluded) {
                var found: Bool = false
                for paragraph in paragraphs where paragraph.contains("linked only from classes students cannot see") {
                    found = paragraph.contains("• " + page.relativePath)
                }
                XCTAssertTrue(found, "\(name): check_section did not name \(page.relativePath) as linked but missed")
            }
            for page in graph.visiblePagesNothingLinksTo(leavingOut: excluded) {
                var found: Bool = false
                for paragraph in paragraphs where paragraph.contains("linked from nowhere") {
                    found = paragraph.contains("• " + page.relativePath)
                }
                XCTAssertTrue(found, "\(name): check_section did not name \(page.relativePath) as linked from nowhere")
            }
            if (testCase["expectLinkedButMissed"] as? [String] ?? []).isEmpty {
                XCTAssertFalse(checked.detail.contains("linked only from classes"), "\(name): \(checked.detail)")
            }
        }
    }

    // MARK: - The sentences

    func testTheWordingIsTheContractsWording() throws {
        let rules: [String: Any] = try StartOfYearTests.rules("startOfYear")
        let wording: [String: String] = try XCTUnwrap(rules["wording"] as? [String: String])
        let ours: [String: String] = [
            "menuItem": StartOfYearWording.menuItem,
            "undoMenuItem": StartOfYearWording.undoMenuItem,
            "sheetTitle": StartOfYearWording.sheetTitle(course: "{course}", section: "{section}"),
            "intro": StartOfYearWording.intro(first: "{first}", noun: "{noun}"),
            "classesHeading": StartOfYearWording.classesHeading(classes: "{classes}"),
            "pagesHeading": StartOfYearWording.pagesHeading(pages: "{pages}"),
            "staysHeading": StartOfYearWording.staysHeading(pages: "{pages}"),
            "alreadyInDraft": StartOfYearWording.alreadyInDraft(classes: "{classes}"),
            "reasonLaterClass": StartOfYearWording.reasonLaterClass(first: "{first}"),
            "reasonFirstUsedIn": StartOfYearWording.reasonFirstUsedIn(page: "{page}"),
            "reasonOnlyHiddenPagesLink": StartOfYearWording.reasonOnlyHiddenPagesLink(page: "{page}"),
            "reasonOnlyAFolderLists": StartOfYearWording.reasonOnlyAFolderLists(page: "{page}"),
            "reasonNothingLinks": StartOfYearWording.reasonNothingLinks,
            "reasonColumn": StartOfYearWording.reasonColumn,
            "staysFirstClass": StartOfYearWording.staysFirstClass(first: "{first}", pages: "{pages}"),
            "staysKeyLinks": StartOfYearWording.staysKeyLinks(pages: "{pages}"),
            "staysEverythingElse": StartOfYearWording.staysEverythingElse,
            "linksLeftHeading": StartOfYearWording.linksLeftHeading,
            "linksLeftLine": StartOfYearWording.linksLeftLine(name: "{name}", links: "{links}"),
            "pageName": StartOfYearWording.pageName(page: "{page}"),
            "pageNameInFolder": StartOfYearWording.pageNameInFolder(page: "{page}", folder: "{folder}"),
            "draftLine": StartOfYearWording.draftLine(name: "{name}", reason: "{reason}"),
            "publishingFromNowOn": StartOfYearWording.publishingFromNowOn(noun: "{noun}"),
            "alreadyTaught": StartOfYearWording.alreadyTaught(classes: "{classes}"),
            "scheduledDeploy": StartOfYearWording.scheduledDeploy(moment: "{moment}"),
            "firstClassIsHidden": StartOfYearWording.firstClassIsHidden(first: "{first}", noun: "{noun}"),
            "goButton": StartOfYearWording.goButton,
            "wheel": StartOfYearWording.wheel,
            "nothingToDo": StartOfYearWording.nothingToDo(first: "{first}", nouns: "{nouns}"),
            "done": StartOfYearWording.done(pages: "{pages}"),
            "undoAvailable": StartOfYearWording.undoAvailable(backup: "{backup}"),
            "changedSinceShown": StartOfYearWording.changedSinceShown,
            "deployUnderWay": StartOfYearWording.deployUnderWay(course: "{course}"),
            "backupFailed": StartOfYearWording.backupFailed(course: "{course}"),
            "writeFailed": StartOfYearWording.writeFailed(backup: "{backup}"),
            "stoppedPartWay": StartOfYearWording.stoppedPartWay(course: "{course}", section: "{section}"),
            "restoreOffer": StartOfYearWording.restoreOffer(course: "{course}", backup: "{backup}"),
            "leaveAsItIsButton": StartOfYearWording.leaveAsItIsButton,
            "restoreCourseButton": StartOfYearWording.restoreCourseButton,
            "noFirstClass": StartOfYearWording.noFirstClass(course: "{course}", section: "{section}", noun: "{noun}"),
            "undoTitle": StartOfYearWording.undoTitle(course: "{course}", section: "{section}"),
            "undoIntro": StartOfYearWording.undoIntro(pages: "{pages}"),
            "undoSkipped": StartOfYearWording.undoSkipped(pages: "{pages}"),
            "undoAllAlreadyBack": StartOfYearWording.undoAllAlreadyBack,
            "undoButton": StartOfYearWording.undoButton,
            "undone": StartOfYearWording.undone(pages: "{pages}"),
            "undoLeftSome": StartOfYearWording.undoLeftSome(pages: "{pages}", backup: "{backup}"),
            "undoButtonAfterward": StartOfYearWording.undoButtonAfterward,
            "undoHasEnded": StartOfYearWording.undoHasEnded,
            "backupHoldsIt": StartOfYearWording.backupHoldsIt(backup: "{backup}"),
            "undoEndsWhenYouQuit": StartOfYearWording.undoEndsWhenYouQuit,
        ]
        XCTAssertEqual(ours.keys.sorted(), wording.keys.sorted(), "The app and the contract name different sentences")
        for (key, sentence) in ours {
            XCTAssertEqual(sentence, wording[key], key)
        }
        let planCode: [String: Any] = try XCTUnwrap(rules["planCode"] as? [String: Any])
        XCTAssertEqual(StartOfYearPlanner.planCodeLine("{code}"), planCode["line"] as? String)
    }

    /// #912 pm-2: the sheet's spinning wheel, while it reads the section and
    /// while it carries out Go, speaks the contract's words to VoiceOver and
    /// shows none (HIG, Progress indicators: "Avoid labeling a spinning
    /// progress indicator").
    func testTheWheelSpeaksTheContractsWords() throws {
        let sheet: String = try AccessibilityNamesTests.source("Views/Section/StartOfYearSheet.swift")
        let named: String = "case .reading, .working:\n            ProgressView()\n                .accessibilityLabel(Text(StartOfYearWording.wheel))"
        XCTAssertNotNil(sheet.range(of: named), "Both wheels speak StartOfYearWording.wheel")
    }

    /// Rule 1: no machinery words in anything this feature says.
    func testNoSentenceNamesTheMachinery() throws {
        let rules: [String: Any] = try StartOfYearTests.rules("startOfYear")
        let wording: [String: String] = try XCTUnwrap(rules["wording"] as? [String: String])
        for (key, sentence) in wording {
            for word in ["toolchain", "script", "docker", "container", "frontmatter", "mcp", "model"] {
                XCTAssertFalse(sentence.lowercased().contains(word), "\(key) says “\(word)”: \(sentence)")
            }
        }
    }

    // MARK: - The plan code over MCP

    func testNoCodeWritesNothingAndHandsBackThePlan() async throws {
        let made = try StartOfYearTests.aSmallYear()
        defer { try? FileManager.default.removeItem(at: made.root) }
        let before: String = try String(contentsOf: made.day2, encoding: .utf8)

        let outcome: AssistToolOutcome = await made.runner.run(call: StartOfYearTests.call(
            "prepare_for_start_of_year", ["course": "ICS3U", "section": 1]
        ))
        XCTAssertEqual(outcome.summary, AssistWording.startOfYearNeedsItsPlan(course: "ICS3U", section: "1"))
        XCTAssertNotNil(StartOfYearPlanner.planCode(in: outcome.detail), outcome.detail)
        XCTAssertEqual(try String(contentsOf: made.day2, encoding: .utf8), before)
        XCTAssertTrue(StartOfYearTests.trail().contains("(missingPlanCode)"), StartOfYearTests.trail())
    }

    func testAPageChangedSinceThePlanWritesNothing() async throws {
        let made = try StartOfYearTests.aSmallYear()
        defer { try? FileManager.default.removeItem(at: made.root) }
        let planned: AssistToolOutcome = await made.runner.run(call: StartOfYearTests.call(
            "plan_prepare_for_start_of_year", ["course": "ICS3U", "section": 1]
        ))
        let code: String = try XCTUnwrap(StartOfYearPlanner.planCode(in: planned.detail))

        // A page appears between the plan and the write.
        try AssistFixture.write(page: "Unit 1, Day 3", publish: "true", date: "2026-09-10",
                                body: "Three.", in: made.course)
        let day3: URL = AssistFixture.pageURL(of: "Unit 1, Day 3", in: made.course)
        let before: String = try String(contentsOf: made.day2, encoding: .utf8)

        let outcome: AssistToolOutcome = await made.runner.run(call: StartOfYearTests.call(
            "prepare_for_start_of_year", ["course": "ICS3U", "section": 1, "planCode": code]
        ))
        XCTAssertEqual(outcome.summary, AssistWording.startOfYearPlanHasChanged(course: "ICS3U", section: "1"))
        XCTAssertEqual(try String(contentsOf: made.day2, encoding: .utf8), before)
        XCTAssertEqual(PageVisibilityReader.answer(in: try String(contentsOf: day3, encoding: .utf8), forSection: 1), .visible)
        let fresh: String = try XCTUnwrap(StartOfYearPlanner.planCode(in: outcome.detail))
        XCTAssertNotEqual(fresh, code, "The new plan must carry a new code")
    }

    func testTheRightCodeWritesAndUndoPutsEveryFileBack() async throws {
        let made = try StartOfYearTests.aSmallYear()
        defer { try? FileManager.default.removeItem(at: made.root) }
        let files: [URL] = [made.day1, made.day2, made.watt]
        var before: [URL: String] = [:]
        for url in files {
            before[url] = try String(contentsOf: url, encoding: .utf8)
        }
        let planned: AssistToolOutcome = await made.runner.run(call: StartOfYearTests.call(
            "plan_prepare_for_start_of_year", ["course": "ICS3U", "section": 1]
        ))
        let code: String = try XCTUnwrap(StartOfYearPlanner.planCode(in: planned.detail))
        let done: AssistToolOutcome = await made.runner.run(call: StartOfYearTests.call(
            "prepare_for_start_of_year", ["course": "ICS3U", "section": 1, "planCode": code]
        ))
        XCTAssertEqual(done.summary, StartOfYearWording.done(pages: "2 pages"))
        XCTAssertEqual(PageVisibilityReader.answer(in: try String(contentsOf: made.day2, encoding: .utf8), forSection: 1), .hidden)
        XCTAssertEqual(PageVisibilityReader.answer(in: try String(contentsOf: made.watt, encoding: .utf8), forSection: 1), .hidden)
        XCTAssertTrue(done.detail.contains("_assistant-section1"), "The backup is the assistant's: \(done.detail)")
        XCTAssertTrue(
            StartOfYearTests.trail().contains("made ready for the start of the year from an outside assistant — 1 class and 1 other page"),
            StartOfYearTests.trail()
        )

        _ = await made.runner.run(call: StartOfYearTests.call("undo_last_change"))
        for url in files {
            XCTAssertEqual(try String(contentsOf: url, encoding: .utf8), before[url], url.lastPathComponent)
        }
        XCTAssertTrue(StartOfYearTests.trail().contains("undid getting ready for the start of the year from an outside assistant"))
    }

    /// What the assistant is told names a small backup as its whole twin,
    /// as it always read; the trail keeps the real file, because support
    /// needs the file on disk (785b-5a-2).
    func testTheAssistantIsToldASmallBackupsNameAsItsWholeTwin() async throws {
        let made = try StartOfYearTests.aSmallYear()
        defer { try? FileManager.default.removeItem(at: made.root) }
        let small: String = "ICS3U_backup_2026-12-06_101500_assistant-section1_shared-media.zip"
        let whole: String = "ICS3U_backup_2026-12-06_101500_assistant-section1.zip"
        let smallURL: URL = made.root.appendingPathComponent(small)
        made.runner.backUpACourse = { _, _, _ in
            try Data("zip".utf8).write(to: smallURL)
            return smallURL
        }
        let planned: AssistToolOutcome = await made.runner.run(call: StartOfYearTests.call(
            "plan_prepare_for_start_of_year", ["course": "ICS3U", "section": 1]
        ))
        let code: String = try XCTUnwrap(StartOfYearPlanner.planCode(in: planned.detail))
        let done: AssistToolOutcome = await made.runner.run(call: StartOfYearTests.call(
            "prepare_for_start_of_year", ["course": "ICS3U", "section": 1, "planCode": code]
        ))
        XCTAssertTrue(done.detail.contains("“\(whole)”"), done.detail)
        XCTAssertFalse(done.detail.contains("shared-media"), done.detail)
        XCTAssertTrue(
            StartOfYearTests.trail().contains("assistant backed up the course as \(small) "),
            StartOfYearTests.trail()
        )
    }

    func testAnUndoLeavesAPageEditedSinceAndNamesIt() async throws {
        let made = try StartOfYearTests.aSmallYear()
        defer { try? FileManager.default.removeItem(at: made.root) }
        let planned: AssistToolOutcome = await made.runner.run(call: StartOfYearTests.call(
            "plan_prepare_for_start_of_year", ["course": "ICS3U", "section": 1]
        ))
        let code: String = try XCTUnwrap(StartOfYearPlanner.planCode(in: planned.detail))
        _ = await made.runner.run(call: StartOfYearTests.call(
            "prepare_for_start_of_year", ["course": "ICS3U", "section": 1, "planCode": code]
        ))
        let edited: String = try String(contentsOf: made.watt, encoding: .utf8) + "\nMore about watts."
        try edited.write(to: made.watt, atomically: true, encoding: .utf8)

        let undone: AssistToolOutcome = await made.runner.run(call: StartOfYearTests.call("undo_last_change"))
        XCTAssertTrue(undone.detail.contains("Watt.md"), undone.detail)
        XCTAssertEqual(try String(contentsOf: made.watt, encoding: .utf8), edited)
        XCTAssertTrue(StartOfYearTests.trail().contains("1 left as they are because they had changed since"))
    }

    // MARK: - The planner

    /// u7-11b-1 of #899: Get Ready for the Start of the Year never waits
    /// for the list's lock on the main actor. MUST FAIL with the planner on
    /// the blocking `make()`.
    @MainActor
    func testGettingReadyAnswersTheWindowWhileTheListIsBusy() async throws {
        let made = try AssistFixture.makeRunner()
        let list: URL = made.root.appendingPathComponent("list", isDirectory: true)
        try FileManager.default.createDirectory(at: list, withIntermediateDirectories: true)
        UndoJournalLocation.folderOverride = list
        defer {
            UndoJournalLocation.folderOverride = nil
            try? FileManager.default.removeItem(at: made.root)
        }
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "true", body: "One.", in: made.course)
        try AssistFixture.write(page: "Unit 1, Day 2", publish: "true", body: "Two.", in: made.course)
        let plan: StartOfYearPlan = try StartOfYearTests.plan((made.root, made.course, made.runner, made.siteWork))

        let happened: [String] = try await UndoMainActorNeverWaitsTests.whileTheLockIsHeld(by: self) {
            _ = try await StartOfYearPlanner.apply(plan, in: made.course)
        }
        XCTAssertEqual(happened, ["probe", "made"], "the window answered, then the course was made ready")
    }

    func testAnotherSectionsSettingsAndEveryBodyAndDateAreUntouched() async throws {
        let made = try AssistFixture.makeRunner()
        defer { try? FileManager.default.removeItem(at: made.root) }
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "true", body: "One.", in: made.course)
        try AssistFixture.write(page: "Unit 1, Day 2", publish: "true", body: "See [[Watt]].", in: made.course)
        let watt: URL = made.course.directoryURL.appendingPathComponent("Concepts/Watt.md")
        let text: String = "---\ntitle: Watt\npublishForSection1: true\ncreatedSection1: 2026-09-09T07:00:00.000-0400\n"
            + "publishForSection2: true\ncreatedSection2: 2026-09-10T07:00:00.000-0400\n---\n\nPower."
        try text.write(to: watt, atomically: true, encoding: .utf8)

        let plan: StartOfYearPlan = try StartOfYearTests.plan((made.root, made.course, made.runner, made.siteWork))
        _ = try await StartOfYearPlanner.apply(plan, in: made.course)
        let after: String = try String(contentsOf: watt, encoding: .utf8)
        XCTAssertTrue(after.contains("publishForSection2: true\ncreatedSection2: 2026-09-10T07:00:00.000-0400"), after)
        XCTAssertTrue(after.contains("createdSection1: 2026-09-09T07:00:00.000-0400"), after)
        XCTAssertTrue(after.hasSuffix("\n---\n\nPower."), after)
        XCTAssertEqual(PageVisibilityReader.answer(in: after, forSection: 1), .hidden)
    }

    func testNoNumberedClassIsRefused() async throws {
        let made = try AssistFixture.makeRunner(surface: .mcp)
        defer { try? FileManager.default.removeItem(at: made.root) }
        try AssistFixture.write(page: "Field Trip", publish: "true", body: "Out.", in: made.course)
        let outcome: AssistToolOutcome = await made.runner.run(call: StartOfYearTests.call(
            "prepare_for_start_of_year", ["course": "ICS3U", "section": 1, "planCode": "x"]
        ))
        XCTAssertEqual(outcome.summary, StartOfYearWording.noFirstClass(course: "ICS3U", section: "1", noun: "class"))
        XCTAssertTrue(StartOfYearTests.trail().contains("(noFirstClass)"))
    }

    func testTheWarningsAndTheLinksLeftPointingAtHiddenPages() throws {
        let made = try AssistFixture.makeRunner()
        defer { try? FileManager.default.removeItem(at: made.root) }
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "true", date: "2026-09-01",
                                body: "See [[Marks]].", in: made.course)
        try AssistFixture.write(page: "Unit 1, Day 2", publish: "true", date: "2026-09-02",
                                body: "See [[Watt]] and [[Volt]].", in: made.course)
        for concept in ["Watt", "Volt"] {
            try StartOfYearTests.writeCoursePage(concept, links: [], in: made.course)
        }
        try StartOfYearTests.writeCoursePage("Marks", links: ["Watt", "Volt"], in: made.course)

        let moment: Date = Date(timeIntervalSince1970: 1_800_000_000)
        guard case .success(let plan) = StartOfYearPlanner.plan(
            forSection: 1, in: made.course, workspaceURL: made.root,
            today: CalendarDay(year: 2026, month: 9, day: 8)!, scheduledDeploy: moment
        ) else {
            return XCTFail("no plan")
        }
        let warnings: [String] = plan.warnings()
        XCTAssertTrue(warnings.contains(StartOfYearWording.alreadyTaught(classes: "1 class")), "\(warnings)")
        XCTAssertTrue(warnings.contains(StartOfYearWording.scheduledDeploy(
            moment: ScheduledDeploy.dayAndTimeText(moment)
        )))
        XCTAssertEqual(plan.danglingSources.count, 1)
        XCTAssertEqual(plan.danglingSources.first?.page.title, "Marks")
        XCTAssertEqual(plan.danglingSources.first?.hiddenTargets.count, 2)
        XCTAssertTrue(plan.describe().contains(StartOfYearWording.linksLeftLine(
            name: StartOfYearWording.pageName(page: "Marks"), links: "2 links"
        )))
    }

    /// The front page's class embed is repointed by the write itself, so it
    /// is not listed as a link left pointing at a hidden page (review L4).
    func testTheFrontPagesClassEmbedIsNotADanglingLink() async throws {
        let made = try AssistFixture.makeRunner()
        defer { try? FileManager.default.removeItem(at: made.root) }
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "true", date: "2026-09-08", body: "One.", in: made.course)
        try AssistFixture.write(page: "Unit 4, Day 9", publish: "true", date: "2027-06-10", body: "Last.", in: made.course)
        try "---\ntitle: Section 1\npublish: true\n---\n# Most Recent Class\n![[Unit 4, Day 9]]\n".write(
            to: SectionIndexPointer.indexURL(forSection: 1, in: made.course), atomically: true, encoding: .utf8
        )
        let plan: StartOfYearPlan = try StartOfYearTests.plan((made.root, made.course, made.runner, made.siteWork))
        XCTAssertEqual(plan.danglingSources.count, 0, "\(plan.describe())")
        _ = try await StartOfYearPlanner.apply(plan, in: made.course)
        let front: String = try String(contentsOf: SectionIndexPointer.indexURL(forSection: 1, in: made.course), encoding: .utf8)
        XCTAssertTrue(front.contains("![[Unit 1, Day 1]]"), front)
    }

    func testGoRefusesWhileTheCourseIsBeingDeployed() async throws {
        let made = try StartOfYearTests.aSmallYear()
        defer { try? FileManager.default.removeItem(at: made.root) }
        let before: String = try String(contentsOf: made.day2, encoding: .utf8)
        let model: StartOfYearSheetModel = StartOfYearSheetModel(
            course: made.course, sectionNumber: 1, workspaceURL: made.root, mode: .getReady
        )
        model.load()
        CourseActivity.beginPublish(folderPath: made.root.path, courseCode: "ICS3U", sectionNumber: 1)
        await model.goAhead()
        CourseActivity.endPublish(folderPath: made.root.path, courseCode: "ICS3U", sectionNumber: 1)
        guard case .problem(let sentence) = model.stage else {
            return XCTFail("not refused: \(model.stage)")
        }
        XCTAssertEqual(sentence, StartOfYearWording.deployUnderWay(course: "ICS3U"))
        XCTAssertEqual(try String(contentsOf: made.day2, encoding: .utf8), before)
    }

    func testAFlagThatCannotBeReadIsWrittenAndAPageWithNoRoomIsNamed() throws {
        let made = try AssistFixture.makeRunner()
        defer { try? FileManager.default.removeItem(at: made.root) }
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "true", body: "One.", in: made.course)
        try AssistFixture.write(page: "Unit 1, Day 2", publish: "true", body: "See [[Odd]] and [[Listy]].", in: made.course)
        let concepts: URL = made.course.directoryURL.appendingPathComponent("Concepts")
        // A value on the line below the key: the reader will not guess.
        try "---\ntitle: Odd\npublishForSection1:\n  true\n---\n\nOdd.".write(
            to: concepts.appendingPathComponent("Odd.md"), atomically: true, encoding: .utf8
        )
        // Settings written as a list: no column-0 place for a new key.
        try "---\n- a\n- b\n---\n\nListy.".write(
            to: concepts.appendingPathComponent("Listy.md"), atomically: true, encoding: .utf8
        )
        let plan: StartOfYearPlan = try StartOfYearTests.plan((made.root, made.course, made.runner, made.siteWork))
        var changing: [String] = []
        for change in plan.publishPlan.changes {
            changing.append(change.page.title)
        }
        XCTAssertTrue(changing.contains("Odd"), "\(changing)")
        XCTAssertFalse(changing.contains("Listy"), "\(changing)")
        var declined: [String] = []
        for page in plan.publishPlan.noRoomForAKey {
            declined.append(page.title)
        }
        XCTAssertEqual(declined, ["Listy"])
        XCTAssertTrue(plan.describe().contains("Listy"))
        XCTAssertEqual(plan.changeCount, 2, "Day 2 and Odd; Listy is not counted")
    }

    func testTwoPagesWithOneNameAreEachDecidedAsThemselves() async throws {
        let made = try AssistFixture.makeRunner()
        defer { try? FileManager.default.removeItem(at: made.root) }
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "true", body: "See [[Notes]].", in: made.course)
        try AssistFixture.write(page: "Unit 1, Day 2", publish: "true", body: "Two.", in: made.course)
        // Two files named Notes: the one links reach (Concepts, first in path
        // order) and one in a later folder nothing can reach.
        try StartOfYearTests.writeCoursePage("Notes", links: [], in: made.course)
        let other: URL = made.course.directoryURL.appendingPathComponent("Zeta")
        try FileManager.default.createDirectory(at: other, withIntermediateDirectories: true)
        let otherNotes: URL = other.appendingPathComponent("Notes.md")
        try "---\ntitle: Notes\npublishForSection1: true\n---\n\nOther.".write(
            to: otherNotes, atomically: true, encoding: .utf8
        )
        let reached: URL = made.course.directoryURL.appendingPathComponent("Concepts/Notes.md")
        let reachedBefore: String = try String(contentsOf: reached, encoding: .utf8)

        let plan: StartOfYearPlan = try StartOfYearTests.plan((made.root, made.course, made.runner, made.siteWork))
        _ = try await StartOfYearPlanner.apply(plan, in: made.course)
        XCTAssertEqual(try String(contentsOf: reached, encoding: .utf8), reachedBefore,
                       "The Notes Day 1 links to must stay as it is")
        XCTAssertEqual(
            PageVisibilityReader.answer(in: try String(contentsOf: otherNotes, encoding: .utf8), forSection: 1),
            .hidden, "The Notes no link can reach goes into draft"
        )
    }

    // MARK: - check_section's third group, beside the planner

    /// The audit is not the planner's own predicate (plan review H2): a
    /// planner that skipped step 2 leaves pages the audit then flags.
    func testTheAuditFlagsWhatALeakyRuleWouldLeave() throws {
        let made = try AssistFixture.makeRunner()
        defer { try? FileManager.default.removeItem(at: made.root) }
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "true", body: "One.", in: made.course)
        try AssistFixture.write(page: "Unit 2, Day 1", publish: "false", body: "See [[Ohm's Law]].", in: made.course)
        try StartOfYearTests.writeCoursePage("Ohm's Law", links: [], in: made.course)
        try StartOfYearTests.writeCoursePage("How Marks Work", links: ["Ohm's Law"], in: made.course)
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "true", body: "See [[How Marks Work]].", in: made.course)

        let graph: AssistSectionGraph = AssistSectionGraph.read(forSection: 1, in: made.course, workspaceURL: made.root)
        var missed: [String] = []
        for page in graph.visiblePagesLinkedButMissed(leavingOut: []) {
            missed.append(page.title)
        }
        XCTAssertEqual(missed, ["Ohm's Law"])
    }

    /// After the operation the audit's third group is empty — and it is the
    /// ISSUE's definition, so a planner that leaks (step 2 deleted) turns it
    /// red on this same fixture (plan review H2's independence).
    func testAfterGettingReadyTheAuditFindsNothingMissed() async throws {
        let made = try AssistFixture.makeRunner(surface: .mcp)
        defer { try? FileManager.default.removeItem(at: made.root) }
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "true", body: "One.", in: made.course)
        try AssistFixture.write(page: "Unit 2, Day 1", publish: "true", body: "See [[Ohm's Law]].", in: made.course)
        try StartOfYearTests.writeCoursePage("Ohm's Law", links: [], in: made.course)
        try StartOfYearTests.writeCoursePage("How Marks Work", links: ["Ohm's Law"], in: made.course)
        try "---\ntitle: Key Links\npublish: true\n---\n\nSee [[How Marks Work]].".write(
            to: made.course.sectionDirectoryURL(forSection: 1).appendingPathComponent("Key Links.md"),
            atomically: true, encoding: .utf8
        )
        let planned: AssistToolOutcome = await made.runner.run(call: StartOfYearTests.call(
            "plan_prepare_for_start_of_year", ["course": "ICS3U", "section": 1]
        ))
        let code: String = try XCTUnwrap(StartOfYearPlanner.planCode(in: planned.detail))
        _ = await made.runner.run(call: StartOfYearTests.call(
            "prepare_for_start_of_year", ["course": "ICS3U", "section": 1, "planCode": code]
        ))
        let graph: AssistSectionGraph = AssistSectionGraph.read(forSection: 1, in: made.course, workspaceURL: made.root)
        let excluded: Set<String> = AssistSectionGraph.pagesNeverInTheAudit(of: graph, in: made.course)
        var missed: [String] = []
        for page in graph.visiblePagesLinkedButMissed(leavingOut: excluded) {
            missed.append(page.title)
        }
        XCTAssertEqual(missed, [], "Getting ready left pages a hidden class uses")
    }

    // MARK: - A quit during Go (#912 pm-7)

    /// What a waited-for task gave back, once it has finished.
    @MainActor
    final class FinishedValue<Value> {

        // MARK: - Stored properties

        var value: Value? = nil
    }

    /// The value of `task`, waited for at most 30 seconds: a run that is
    /// never ended fails the test, which then finishes, rather than holding
    /// the whole run for ever (#912 eve-b). Nil if it did not finish.
    func valueWithin<Value>(_ task: Task<Value, Never>, _ what: String) async -> Value? {
        let finished: XCTestExpectation = XCTestExpectation(description: what)
        let box: FinishedValue<Value> = FinishedValue<Value>()
        Task { @MainActor in
            box.value = await task.value
            finished.fulfill()
        }
        await fulfillment(of: [finished], timeout: 30)
        return box.value
    }

    /// Waits, for at most 30 seconds, until no start-of-year run is counted,
    /// as the quit does: fails, and finishes, if one is never ended.
    func everyStartOfYearRunEndsWithin(_ what: String) async {
        let waiting: Task<Bool, Never> = Task { @MainActor in
            await CourseActivity.waitForEveryStartOfYearRun()
            return true
        }
        _ = await valueWithin(waiting, what)
    }

    /// Holds a Go once its copy is saved, until the test lets it go on.
    @MainActor
    final class GoHold {

        // MARK: - Stored properties

        let reached: XCTestExpectation
        var isOpen: Bool = false
        var waiter: CheckedContinuation<Void, Never>? = nil

        // MARK: - Initializer

        init(reached: XCTestExpectation) {
            self.reached = reached
        }

        // MARK: - Functions

        func arrive() async {
            reached.fulfill()
            if isOpen {
                return
            }
            await withCheckedContinuation { (continuation: CheckedContinuation<Void, Never>) in
                waiter = continuation
            }
        }

        func open() {
            isOpen = true
            if let waiter {
                self.waiter = nil
                waiter.resume()
            }
        }
    }

    /// Starts a Go of section 1 that is held once its copy is saved; the
    /// test waits until it is held. `whileHeld` runs at the hold, first.
    static func aHeldGo(
        of made: (root: URL, course: Course, runner: AssistToolRunner, day1: URL, day2: URL, watt: URL),
        hold: GoHold,
        whileHeld: @escaping () throws -> Void = {}
    ) throws -> Task<StartOfYearPreparation.Outcome, Never> {
        let today: CalendarDay = CalendarDay(year: 2026, month: 9, day: 8)!
        let planned: Result<StartOfYearPlan, StartOfYearProblem> = StartOfYearPlanner.plan(
            forSection: 1, in: made.course, workspaceURL: made.root, today: today, scheduledDeploy: nil
        )
        guard case .success(let plan) = planned else {
            throw CocoaError(.fileReadUnknown)
        }
        let fingerprint: String = plan.fingerprint
        return Task { @MainActor in
            return await StartOfYearPreparation.carryOut(
                shownFingerprint: fingerprint, forSection: 1, in: made.course,
                workspaceURL: made.root, today: today,
                whenTheCopyIsSaved: {
                    try? whileHeld()
                    await hold.arrive()
                }
            )
        }
    }

    /// Test 1. A quit that goes ahead while Go carries out its changes
    /// waits: no question, nothing halted. MUST FAIL with Go left out of the
    /// quit's decision (`AppDelegate.quitWaitsAfterHaltingWhatOnlyPlans`).
    func testAQuitDuringGoDecidesToWait() async throws {
        let made = try StartOfYearTests.aSmallYear()
        defer { try? FileManager.default.removeItem(at: made.root) }
        addTeardownBlock { @MainActor in
            FolderRenameRun.quitIsGoingAhead = false
        }
        let hold: GoHold = GoHold(reached: XCTestExpectation(description: "Go saved its copy"))
        addTeardownBlock { @MainActor in
            hold.open()
        }
        let go: Task<StartOfYearPreparation.Outcome, Never> = try StartOfYearTests.aHeldGo(of: made, hold: hold)
        await fulfillment(of: [hold.reached], timeout: 60)

        XCTAssertTrue(AppDelegate.quitWaitsAfterHaltingWhatOnlyPlans(), "the quit does not wait for Go")
        hold.open()
        let outcome: StartOfYearPreparation.Outcome = await go.value
        guard case .done = outcome else {
            return XCTFail("Go did not finish: \(outcome)")
        }
        XCTAssertFalse(CourseActivity.anyStartOfYearRunIsUnderWay, "Go's run was not ended")
    }

    /// Test 2. The quit's own wait (`AppDelegate.waitForWorkUnderWay`, as
    /// `applicationShouldTerminate` awaits it) does not return until Go has
    /// written: what it reads the moment it returns is the finished page.
    /// MUST FAIL with Go left out of the wait.
    func testAQuitDuringGoWaitsUntilGoHasFinished() async throws {
        let made = try StartOfYearTests.aSmallYear()
        defer { try? FileManager.default.removeItem(at: made.root) }
        let hold: GoHold = GoHold(reached: XCTestExpectation(description: "Go saved its copy"))
        addTeardownBlock { @MainActor in
            hold.open()
        }
        let go: Task<StartOfYearPreparation.Outcome, Never> = try StartOfYearTests.aHeldGo(of: made, hold: hold)
        await fulfillment(of: [hold.reached], timeout: 60)

        let day2: URL = made.day2
        let quit: Task<PageVisibilityAnswer?, Never> = Task { @MainActor in
            await AppDelegate.waitForWorkUnderWay()
            let text: String = (try? String(contentsOf: day2, encoding: .utf8)) ?? ""
            return PageVisibilityReader.answer(in: text, forSection: 1)
        }
        // Until the quit's wait is registered: a bound on turns, not a time.
        var turns: Int = 0
        while CourseActivity.store.startOfYearWaiters.isEmpty && turns < 10_000 {
            await Task.yield()
            turns += 1
        }
        XCTAssertEqual(CourseActivity.store.startOfYearWaiters.count, 1, "the quit is not waiting for Go")
        hold.open()
        let waitEnded: PageVisibilityAnswer?? = await valueWithin(quit, "the quit's wait ended")
        let seenAtTheQuit: PageVisibilityAnswer? = waitEnded ?? nil
        _ = await go.value
        XCTAssertEqual(seenAtTheQuit, .hidden, "the quit went on before Go had written")
    }

    /// Test 3, the guard. With no Go running the quit's decision and wait
    /// are as before: nothing to wait for, and the wait returns at once.
    func testWithNoGoTheQuitDoesNotWait() async throws {
        addTeardownBlock { @MainActor in
            FolderRenameRun.quitIsGoingAhead = false
        }
        XCTAssertFalse(CourseActivity.anyStartOfYearRunIsUnderWay)
        XCTAssertFalse(AppDelegate.quitWaitsAfterHaltingWhatOnlyPlans())
        let quit: Task<Bool, Never> = Task { @MainActor in
            await AppDelegate.waitForWorkUnderWay()
            return true
        }
        _ = await valueWithin(quit, "the quit's wait ended")
    }

    /// A Go refused after its copy is saved (the course changed while the
    /// copy was being made) leaves no run that a quit would wait for.
    /// MUST FAIL with the run ended only on the way out that finishes.
    func testAGoRefusedAfterItsCopyLeavesNoRunToWaitFor() async throws {
        let made = try StartOfYearTests.aSmallYear()
        defer { try? FileManager.default.removeItem(at: made.root) }
        let hold: GoHold = GoHold(reached: XCTestExpectation(description: "Go saved its copy"))
        hold.isOpen = true
        let course: Course = made.course
        let go: Task<StartOfYearPreparation.Outcome, Never> = try StartOfYearTests.aHeldGo(
            of: made, hold: hold,
            whileHeld: {
                try AssistFixture.write(page: "Unit 1, Day 3", publish: "true", body: "Three.", in: course)
            }
        )
        let outcome: StartOfYearPreparation.Outcome = await go.value
        guard case .changedSinceShown = outcome else {
            return XCTFail("not refused: \(outcome)")
        }
        XCTAssertFalse(CourseActivity.anyStartOfYearRunIsUnderWay, "a refused Go is still counted")
        await everyStartOfYearRunEndsWithin("the refused Go's run ended")
    }

    // MARK: - A quit during the assistant's start-of-year run (#912 eve-b)

    /// Starts the assistant's `prepare_for_start_of_year` on section 1 with
    /// the plan's code, held once its copy is saved; the test waits until it
    /// is held. `whileHeld` runs at the hold, first.
    static func aHeldAssistantRun(
        of made: (root: URL, course: Course, runner: AssistToolRunner, day1: URL, day2: URL, watt: URL),
        hold: GoHold,
        whileHeld: @escaping () throws -> Void = {}
    ) async throws -> Task<AssistToolOutcome, Never> {
        let planned: AssistToolOutcome = await made.runner.run(call: StartOfYearTests.call(
            "plan_prepare_for_start_of_year", ["course": "ICS3U", "section": 1]
        ))
        let code: String = try XCTUnwrap(StartOfYearPlanner.planCode(in: planned.detail))
        made.runner.whenTheStartOfYearCopyIsSaved = {
            try? whileHeld()
            await hold.arrive()
        }
        let runner: AssistToolRunner = made.runner
        return Task { @MainActor in
            return await runner.run(call: StartOfYearTests.call(
                "prepare_for_start_of_year", ["course": "ICS3U", "section": 1, "planCode": code]
            ))
        }
    }

    /// A quit that goes ahead while the assistant writes the start-of-year
    /// changes waits, as it does for Go: no question, nothing halted. MUST
    /// FAIL with the assistant's run not registered as a Go run.
    func testAQuitDuringTheAssistantsRunDecidesToWait() async throws {
        let made = try StartOfYearTests.aSmallYear()
        defer { try? FileManager.default.removeItem(at: made.root) }
        addTeardownBlock { @MainActor in
            FolderRenameRun.quitIsGoingAhead = false
        }
        let hold: GoHold = GoHold(reached: XCTestExpectation(description: "the assistant saved its copy"))
        addTeardownBlock { @MainActor in
            hold.open()
        }
        let run: Task<AssistToolOutcome, Never> = try await StartOfYearTests.aHeldAssistantRun(of: made, hold: hold)
        await fulfillment(of: [hold.reached], timeout: 60)

        XCTAssertTrue(AppDelegate.quitWaitsAfterHaltingWhatOnlyPlans(), "the quit does not wait for the assistant")
        hold.open()
        let outcome: AssistToolOutcome = await run.value
        XCTAssertEqual(
            PageVisibilityReader.answer(in: try String(contentsOf: made.day2, encoding: .utf8), forSection: 1),
            .hidden, outcome.summary
        )
        XCTAssertFalse(CourseActivity.anyStartOfYearRunIsUnderWay, "the assistant's run was not ended")
    }

    /// The quit's own wait does not return until the assistant has written:
    /// what it reads the moment it returns is the finished page. MUST FAIL
    /// with the assistant's run not registered.
    func testAQuitDuringTheAssistantsRunWaitsUntilItHasFinished() async throws {
        let made = try StartOfYearTests.aSmallYear()
        defer { try? FileManager.default.removeItem(at: made.root) }
        let hold: GoHold = GoHold(reached: XCTestExpectation(description: "the assistant saved its copy"))
        addTeardownBlock { @MainActor in
            hold.open()
        }
        let run: Task<AssistToolOutcome, Never> = try await StartOfYearTests.aHeldAssistantRun(of: made, hold: hold)
        await fulfillment(of: [hold.reached], timeout: 60)

        let day2: URL = made.day2
        let quit: Task<PageVisibilityAnswer?, Never> = Task { @MainActor in
            await AppDelegate.waitForWorkUnderWay()
            let text: String = (try? String(contentsOf: day2, encoding: .utf8)) ?? ""
            return PageVisibilityReader.answer(in: text, forSection: 1)
        }
        // Until the quit's wait is registered: a bound on turns, not a time.
        var turns: Int = 0
        while CourseActivity.store.startOfYearWaiters.isEmpty && turns < 10_000 {
            await Task.yield()
            turns += 1
        }
        XCTAssertEqual(CourseActivity.store.startOfYearWaiters.count, 1, "the quit is not waiting for the assistant")
        hold.open()
        let waitEnded: PageVisibilityAnswer?? = await valueWithin(quit, "the quit's wait ended")
        let seenAtTheQuit: PageVisibilityAnswer? = waitEnded ?? nil
        _ = await run.value
        XCTAssertEqual(seenAtTheQuit, .hidden, "the quit went on before the assistant had written")
    }

    /// Round 7 Q8 (Russell, 2026-12-12): Quit waits for the whole of the
    /// assistant's run, its copy included, asking nothing. While its copy is
    /// being saved the run is already counted, and that copy is not asked
    /// about. MUST FAIL with the run begun only once the copy is saved.
    func testTheAssistantsRunIsCountedWhileItsCopyIsBeingSaved() async throws {
        let made = try StartOfYearTests.aSmallYear()
        defer { try? FileManager.default.removeItem(at: made.root) }
        let seen: CountedDuringTheCopy = CountedDuringTheCopy()
        made.runner.backUpACourse = { course, coursesDirectoryURL, occasion in
            StartOfYearTests.lookDuringTheCopy(of: course, into: seen)
            return try await CourseArchiver.backUpCourse(course, coursesDirectoryURL: coursesDirectoryURL, for: occasion)
        }
        let hold: GoHold = GoHold(reached: XCTestExpectation(description: "the assistant saved its copy"))
        hold.isOpen = true
        let run: Task<AssistToolOutcome, Never> = try await StartOfYearTests.aHeldAssistantRun(of: made, hold: hold)
        _ = await run.value
        XCTAssertGreaterThan(seen.copies, 0, "no copy was saved")
        XCTAssertTrue(seen.counted, "the run was not counted while its copy was being saved")
        XCTAssertTrue(seen.quitWouldWait, "a quit during the assistant's copy would not wait")
        XCTAssertNil(seen.quitWouldAsk, "a quit during the assistant's copy would ask: \(seen.quitWouldAsk ?? "")")
        XCTAssertEqual(seen.anotherCoursesCopyIsAsked, "saving a copy of HIST2O", "another course's copy is no longer asked about")
        XCTAssertFalse(CourseActivity.anyStartOfYearRunIsUnderWay)
    }

    /// Round 7 Q8: the same for the sheet's Go. MUST FAIL with Go's run
    /// begun only once its copy is saved.
    func testGosRunIsCountedWhileItsCopyIsBeingSaved() async throws {
        let made = try StartOfYearTests.aSmallYear()
        defer { try? FileManager.default.removeItem(at: made.root) }
        let today: CalendarDay = CalendarDay(year: 2026, month: 9, day: 8)!
        let planned: Result<StartOfYearPlan, StartOfYearProblem> = StartOfYearPlanner.plan(
            forSection: 1, in: made.course, workspaceURL: made.root, today: today, scheduledDeploy: nil
        )
        guard case .success(let plan) = planned else {
            return XCTFail("no plan")
        }
        let seen: CountedDuringTheCopy = CountedDuringTheCopy()
        let outcome: StartOfYearPreparation.Outcome = await StartOfYearPreparation.carryOut(
            shownFingerprint: plan.fingerprint, forSection: 1, in: made.course,
            workspaceURL: made.root, today: today,
            backUp: { course, coursesDirectoryURL, occasion in
                StartOfYearTests.lookDuringTheCopy(of: course, into: seen)
                return try await CourseArchiver.backUpCourse(course, coursesDirectoryURL: coursesDirectoryURL, for: occasion)
            }
        )
        guard case .done = outcome else {
            return XCTFail("Go did not finish: \(outcome)")
        }
        XCTAssertTrue(seen.counted, "Go's run was not counted while its copy was being saved")
        XCTAssertTrue(seen.quitWouldWait, "a quit during Go's copy would not wait")
        XCTAssertNil(seen.quitWouldAsk, "a quit during Go's copy would ask: \(seen.quitWouldAsk ?? "")")
        XCTAssertEqual(seen.anotherCoursesCopyIsAsked, "saving a copy of HIST2O", "another course's copy is no longer asked about")
        XCTAssertFalse(CourseActivity.anyStartOfYearRunIsUnderWay)
    }

    /// A Go whose copy could not be saved leaves no run that a quit would
    /// wait for. MUST FAIL with the run left counted when the copy fails.
    func testAGoWhoseCopyFailedLeavesNoRunToWaitFor() async throws {
        let made = try StartOfYearTests.aSmallYear()
        defer { try? FileManager.default.removeItem(at: made.root) }
        let today: CalendarDay = CalendarDay(year: 2026, month: 9, day: 8)!
        let planned: Result<StartOfYearPlan, StartOfYearProblem> = StartOfYearPlanner.plan(
            forSection: 1, in: made.course, workspaceURL: made.root, today: today, scheduledDeploy: nil
        )
        guard case .success(let plan) = planned else {
            return XCTFail("no plan")
        }
        let outcome: StartOfYearPreparation.Outcome = await StartOfYearPreparation.carryOut(
            shownFingerprint: plan.fingerprint, forSection: 1, in: made.course,
            workspaceURL: made.root, today: today,
            backUp: { _, _, _ in
                throw CocoaError(.fileWriteUnknown)
            }
        )
        guard case .refused = outcome else {
            return XCTFail("not refused: \(outcome)")
        }
        XCTAssertFalse(CourseActivity.anyStartOfYearRunIsUnderWay, "a Go whose copy failed is still counted")
    }

    /// What a quit would do at this moment of a copy: the run's own copy
    /// held as a record (as `CourseArchiver` holds it), and beside it a copy
    /// of another course, which is still asked about.
    static func lookDuringTheCopy(of course: Course, into seen: CountedDuringTheCopy) {
        let folderPath: String = course.workingFolderPath
        CourseActivity.beginCopy(folderPath: folderPath, courseCode: course.code, displayCode: course.displayCode)
        seen.counted = CourseActivity.anyStartOfYearRunIsUnderWay
        seen.copies += 1
        seen.quitWouldWait = AppDelegate.quitWaitsForWorkUnderWay(
            toolchainCopying: false, renamingAFolder: false,
            gettingReadyForTheYear: CourseActivity.anyStartOfYearRunIsUnderWay
        )
        seen.quitWouldAsk = QuitConfirmation.workUnderWay()
        CourseActivity.beginCopy(folderPath: folderPath, courseCode: "HIST2O", displayCode: "HIST2O")
        seen.anotherCoursesCopyIsAsked = QuitConfirmation.workUnderWay()
        CourseActivity.endCopy(folderPath: folderPath, courseCode: "HIST2O")
        CourseActivity.endCopy(folderPath: folderPath, courseCode: course.code)
    }

    /// The assistant's run refused after its copy is saved (the course
    /// changed while the copy was being made) leaves no run that a quit
    /// would wait for. MUST FAIL with the run ended only on the way out
    /// that finishes.
    func testTheAssistantsRunRefusedAfterItsCopyLeavesNoRunToWaitFor() async throws {
        let made = try StartOfYearTests.aSmallYear()
        defer { try? FileManager.default.removeItem(at: made.root) }
        let hold: GoHold = GoHold(reached: XCTestExpectation(description: "the assistant saved its copy"))
        hold.isOpen = true
        let course: Course = made.course
        let run: Task<AssistToolOutcome, Never> = try await StartOfYearTests.aHeldAssistantRun(
            of: made, hold: hold,
            whileHeld: {
                try AssistFixture.write(page: "Unit 1, Day 3", publish: "true", body: "Three.", in: course)
            }
        )
        let outcome: AssistToolOutcome = await run.value
        XCTAssertEqual(outcome.summary, AssistWording.startOfYearPlanHasChanged(course: "ICS3U", section: "1"))
        XCTAssertFalse(CourseActivity.anyStartOfYearRunIsUnderWay, "a refused run is still counted")
        await everyStartOfYearRunEndsWithin("the refused run ended")
    }

    /// Once the assistant has written the start-of-year changes and put them
    /// on the trail its run is over, as Go's is: a quit does not also wait
    /// for the preview to be brought up to date (a whole site build for an
    /// outside assistant). MUST FAIL with the run ended only when the call
    /// returns.
    func testAQuitDoesNotWaitForTheAssistantsPreviewRebuild() async throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: .mcp)
        defer { try? FileManager.default.removeItem(at: made.root) }
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "true", date: "2026-09-08",
                                body: "One.", in: made.course)
        try AssistFixture.write(page: "Unit 1, Day 2", publish: "true", date: "2026-09-09",
                                body: "See [[Watt]].", in: made.course)
        try StartOfYearTests.writeCoursePage("Watt", links: [], in: made.course)
        let day2: URL = AssistFixture.pageURL(of: "Unit 1, Day 2", in: made.course)
        let hold: GoHold = GoHold(reached: XCTestExpectation(description: "the preview rebuild started"))
        addTeardownBlock { @MainActor in
            hold.open()
        }
        made.siteWork.whenARebuildStarts = {
            await hold.arrive()
        }
        let planned: AssistToolOutcome = await made.runner.run(call: StartOfYearTests.call(
            "plan_prepare_for_start_of_year", ["course": "ICS3U", "section": 1]
        ))
        let code: String = try XCTUnwrap(StartOfYearPlanner.planCode(in: planned.detail))
        let runner: AssistToolRunner = made.runner
        let run: Task<AssistToolOutcome, Never> = Task { @MainActor in
            return await runner.run(call: StartOfYearTests.call(
                "prepare_for_start_of_year", ["course": "ICS3U", "section": 1, "planCode": code]
            ))
        }
        await fulfillment(of: [hold.reached], timeout: 60)

        XCTAssertEqual(
            PageVisibilityReader.answer(in: try String(contentsOf: day2, encoding: .utf8), forSection: 1),
            .hidden, "the rebuild started before the assistant had written"
        )
        XCTAssertFalse(
            CourseActivity.anyStartOfYearRunIsUnderWay,
            "a quit would wait for the assistant's preview rebuild"
        )
        hold.open()
        _ = await run.value
        XCTAssertEqual(made.siteWork.previewRebuilds, 1)
        XCTAssertFalse(CourseActivity.anyStartOfYearRunIsUnderWay)
    }

    /// What a replaced copy closure saw while the copy was being saved.
    @MainActor
    final class CountedDuringTheCopy {

        // MARK: - Stored properties

        var counted: Bool = false
        var copies: Int = 0
        var quitWouldWait: Bool = false
        var quitWouldAsk: String? = nil
        var anotherCoursesCopyIsAsked: String? = nil
    }

    // MARK: - The app's act

    func testGoMakesTheTeachersBackupStopsAndStartsThePreviewAndHoldsTheUndo() async throws {
        let made = try StartOfYearTests.aSmallYear()
        defer { try? FileManager.default.removeItem(at: made.root) }
        FakePreview.shared.register(folderPath: made.root.path, courseCode: "ICS3U", sectionNumber: 1, running: true)

        let model: StartOfYearSheetModel = StartOfYearSheetModel(
            course: made.course, sectionNumber: 1, workspaceURL: made.root, mode: .getReady,
            today: { return CalendarDay(year: 2026, month: 9, day: 8)! }
        )
        model.load()
        await model.goAhead()
        guard case .done(let done) = model.stage else {
            return XCTFail("not done: \(model.stage)")
        }
        XCTAssertTrue(done.backupFileName.hasPrefix("ICS3U_backup_"))
        XCTAssertFalse(done.backupFileName.contains("_assistant"), "The teacher pressed the button: \(done.backupFileName)")
        XCTAssertEqual(FakePreview.shared.events, ["stop-begins", "stop-ends", "start"])
        XCTAssertEqual(PageVisibilityReader.answer(in: try String(contentsOf: made.day2, encoding: .utf8), forSection: 1), .hidden)
        XCTAssertTrue(StartOfYearTests.trail().contains("from the app"), StartOfYearTests.trail())
        XCTAssertTrue(StartOfYearTests.trail().contains("preview rebuilt"))

        // The same folder spelled another way finds the same undo.
        let otherSpelling: String = FolderIdentity.canonicalPath(made.root.path)
        XCTAssertNotNil(StartOfYearUndoRegistry.shared.entry(
            folderPath: otherSpelling, courseCode: "ics3u", sectionNumber: 1
        ))
    }

    func testNoPreviewRunningIsNeitherStoppedNorStarted() async throws {
        let made = try StartOfYearTests.aSmallYear()
        defer { try? FileManager.default.removeItem(at: made.root) }
        FakePreview.shared.register(folderPath: made.root.path, courseCode: "ICS3U", sectionNumber: 1, running: false)
        let model: StartOfYearSheetModel = StartOfYearSheetModel(
            course: made.course, sectionNumber: 1, workspaceURL: made.root, mode: .getReady
        )
        model.load()
        await model.goAhead()
        XCTAssertEqual(FakePreview.shared.events, [])
    }

    /// The copy saved before getting the course ready is Plantoir's own,
    /// never the teacher's pressed Back Up (785b-4).
    func testTheCopyBeforeGettingReadyIsSavedBeforeAnAction() async throws {
        let made = try StartOfYearTests.aSmallYear()
        defer { try? FileManager.default.removeItem(at: made.root) }
        let asked: OccasionsAsked = OccasionsAsked()
        let model: StartOfYearSheetModel = StartOfYearSheetModel(
            course: made.course, sectionNumber: 1, workspaceURL: made.root, mode: .getReady,
            backUp: { _, _, occasion in
                asked.occasions.append(occasion)
                throw CocoaError(.fileWriteNoPermission)
            }
        )
        model.load()
        await model.goAhead()
        XCTAssertEqual(asked.occasions, [.beforeAnAction])
    }

    /// What a replaced copy closure was asked for.
    final class OccasionsAsked {

        // MARK: - Stored properties

        var occasions: [BackupOccasion] = []
    }

    func testAFailedBackupChangesNothing() async throws {
        let made = try StartOfYearTests.aSmallYear()
        defer { try? FileManager.default.removeItem(at: made.root) }
        let before: String = try String(contentsOf: made.day2, encoding: .utf8)
        let model: StartOfYearSheetModel = StartOfYearSheetModel(
            course: made.course, sectionNumber: 1, workspaceURL: made.root, mode: .getReady,
            backUp: { _, _, _ in throw CocoaError(.fileWriteNoPermission) }
        )
        model.load()
        await model.goAhead()
        guard case .problem(let sentence) = model.stage else {
            return XCTFail("not refused: \(model.stage)")
        }
        XCTAssertEqual(sentence, StartOfYearWording.backupFailed(course: "ICS3U"))
        XCTAssertEqual(try String(contentsOf: made.day2, encoding: .utf8), before)
        XCTAssertTrue(StartOfYearTests.trail().contains("(backupFailed)"))
    }

    func testAChangeAfterThePlanWasShownWritesNothingAndShowsTheNewPlan() async throws {
        let made = try StartOfYearTests.aSmallYear()
        defer { try? FileManager.default.removeItem(at: made.root) }
        let model: StartOfYearSheetModel = StartOfYearSheetModel(
            course: made.course, sectionNumber: 1, workspaceURL: made.root, mode: .getReady
        )
        model.load()
        try AssistFixture.write(page: "Unit 1, Day 3", publish: "true", body: "Three.", in: made.course)
        let before: String = try String(contentsOf: made.day2, encoding: .utf8)
        await model.goAhead()
        guard case .ready(let fresh) = model.stage else {
            return XCTFail("not re-planned: \(model.stage)")
        }
        XCTAssertEqual(model.notice, StartOfYearWording.changedSinceShown)
        XCTAssertEqual(fresh.classChangeCount, 2)
        XCTAssertEqual(try String(contentsOf: made.day2, encoding: .utf8), before)
        XCTAssertTrue(StartOfYearTests.trail().contains("(changedSinceShown)"))
    }

    func testTheUndoSheetPutsEverythingBack() async throws {
        let made = try StartOfYearTests.aSmallYear()
        defer { try? FileManager.default.removeItem(at: made.root) }
        let before: String = try String(contentsOf: made.day2, encoding: .utf8)
        let go: StartOfYearSheetModel = StartOfYearSheetModel(
            course: made.course, sectionNumber: 1, workspaceURL: made.root, mode: .getReady
        )
        go.load()
        await go.goAhead()

        let back: StartOfYearSheetModel = StartOfYearSheetModel(
            course: made.course, sectionNumber: 1, workspaceURL: made.root, mode: .undo
        )
        back.load()
        guard case .undoReady(_, let putBack, let skipped) = back.stage else {
            return XCTFail("no undo offered: \(back.stage)")
        }
        XCTAssertEqual(skipped.count, 0)
        XCTAssertGreaterThanOrEqual(putBack.count, 2)
        await back.undo()
        XCTAssertEqual(try String(contentsOf: made.day2, encoding: .utf8), before)
        XCTAssertNil(StartOfYearUndoRegistry.shared.entry(folderPath: made.root.path, courseCode: "ICS3U", sectionNumber: 1))
        XCTAssertTrue(StartOfYearTests.trail().contains("undid getting ready for the start of the year from the app"))
    }

    func testADeployEndsTheUndo() async throws {
        let made = try StartOfYearTests.aSmallYear()
        defer { try? FileManager.default.removeItem(at: made.root) }
        let go: StartOfYearSheetModel = StartOfYearSheetModel(
            course: made.course, sectionNumber: 1, workspaceURL: made.root, mode: .getReady
        )
        go.load()
        await go.goAhead()
        XCTAssertNotNil(StartOfYearUndoRegistry.shared.entry(folderPath: made.root.path, courseCode: "ICS3U", sectionNumber: 1))
        CourseActivity.beginPublish(folderPath: made.root.path, courseCode: "ICS3U", sectionNumber: 1)
        CourseActivity.endPublish(folderPath: made.root.path, courseCode: "ICS3U", sectionNumber: 1)
        XCTAssertNil(StartOfYearUndoRegistry.shared.entry(folderPath: made.root.path, courseCode: "ICS3U", sectionNumber: 1))
    }

    func testAVisibilityChangeSinceEndsTheUndo() async throws {
        let made = try StartOfYearTests.aSmallYear()
        defer { try? FileManager.default.removeItem(at: made.root) }
        let go: StartOfYearSheetModel = StartOfYearSheetModel(
            course: made.course, sectionNumber: 1, workspaceURL: made.root, mode: .getReady
        )
        go.load()
        await go.goAhead()
        // Day 2 published again, by hand.
        let hidden: String = try String(contentsOf: made.day2, encoding: .utf8)
        try hidden.replacingOccurrences(of: "publish: false", with: "publish: true")
            .write(to: made.day2, atomically: true, encoding: .utf8)

        let back: StartOfYearSheetModel = StartOfYearSheetModel(
            course: made.course, sectionNumber: 1, workspaceURL: made.root, mode: .undo
        )
        back.load()
        guard case .problem(let sentence) = back.stage else {
            return XCTFail("undo still offered: \(back.stage)")
        }
        XCTAssertTrue(sentence.hasPrefix(StartOfYearWording.undoHasEnded), sentence)
        XCTAssertNil(StartOfYearUndoRegistry.shared.entry(folderPath: made.root.path, courseCode: "ICS3U", sectionNumber: 1))
    }

    func testAScheduledDeployWhoseMomentHasPassedEndsTheUndo() {
        let change: AssistChange = AssistChange(
            whatHappened: "x", courseCode: "ICS3U", sectionNumber: 1, rebuildsThePreview: true, files: []
        )
        let moment: Date = Date(timeIntervalSince1970: 1_000)
        StartOfYearUndoRegistry.shared.record(
            StartOfYearUndoRegistry.Entry(change: change, backupFileName: "b.zip", visibilityAfter: "", scheduledDeploy: moment),
            folderPath: "/tmp/somewhere", courseCode: "ICS3U", sectionNumber: 1
        )
        XCTAssertNotNil(StartOfYearUndoRegistry.shared.entry(
            folderPath: "/tmp/somewhere", courseCode: "ICS3U", sectionNumber: 1, now: Date(timeIntervalSince1970: 999)
        ))
        XCTAssertNil(StartOfYearUndoRegistry.shared.entry(
            folderPath: "/tmp/somewhere", courseCode: "ICS3U", sectionNumber: 1, now: Date(timeIntervalSince1970: 1_001)
        ))
    }

    /// #555 plan review S3: the undo sheet sorts files by the undo's own
    /// rule, so a page already as it was before the change is neither "to be
    /// put back" nor "left alone" — and a created page still on disk as a
    /// folder is left alone, never already back. MUST FAIL on the code before
    /// #555, which listed the already-back page and the gone page as left alone.
    func testTheUndoSheetSortsFilesByTheUndosOwnRule() throws {
        let folder: URL = FileManager.default.temporaryDirectory.appendingPathComponent("SheetSort-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: folder) }
        let untouched: URL = folder.appendingPathComponent("untouched.md")
        let back: URL = folder.appendingPathComponent("back.md")
        let edited: URL = folder.appendingPathComponent("edited.md")
        let gone: URL = folder.appendingPathComponent("gone.md")
        let folderNow: URL = folder.appendingPathComponent("folder.md")
        try "after".write(to: untouched, atomically: true, encoding: .utf8)
        try "before".write(to: back, atomically: true, encoding: .utf8)
        try "after, edited".write(to: edited, atomically: true, encoding: .utf8)
        try FileManager.default.createDirectory(at: folderNow, withIntermediateDirectories: true)
        let files: [AssistSavedFile] = [
            AssistSavedFile(fileURL: untouched, before: "before", after: "after"),
            AssistSavedFile(fileURL: back, before: "before", after: "after"),
            AssistSavedFile(fileURL: edited, before: "before", after: "after"),
            AssistSavedFile(fileURL: gone, before: nil, after: "after"),
            AssistSavedFile(fileURL: folderNow, before: nil, after: "after"),
        ]
        let change: AssistChange = AssistChange(
            whatHappened: "x", courseCode: "ICS3U", sectionNumber: 1, rebuildsThePreview: true, files: files
        )
        let entry: StartOfYearUndoRegistry.Entry = StartOfYearUndoRegistry.Entry(
            change: change, backupFileName: "b.zip", visibilityAfter: "", scheduledDeploy: nil
        )
        let sorted: (putBack: [URL], skipped: [URL]) = StartOfYearPreparation.whatAnUndoWouldDo(entry)
        XCTAssertEqual(sorted.putBack, [untouched])
        XCTAssertEqual(sorted.skipped, [edited, folderNow])
    }

    // MARK: - Fixtures

    /// Unit 1, Day 1 (visible), Unit 1, Day 2 (visible, links Watt), and the
    /// course-level concept Watt (visible).
    static func aSmallYear() throws -> (root: URL, course: Course, runner: AssistToolRunner,
                                        day1: URL, day2: URL, watt: URL) {
        let made = try AssistFixture.makeRunner(surface: .mcp)
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "true", date: "2026-09-08",
                                body: "One.", in: made.course)
        try AssistFixture.write(page: "Unit 1, Day 2", publish: "true", date: "2026-09-09",
                                body: "See [[Watt]].", in: made.course)
        try writeCoursePage("Watt", links: [], in: made.course)
        return (
            made.root, made.course, made.runner,
            AssistFixture.pageURL(of: "Unit 1, Day 1", in: made.course),
            AssistFixture.pageURL(of: "Unit 1, Day 2", in: made.course),
            made.course.directoryURL.appendingPathComponent("Concepts/Watt.md")
        )
    }

    static func writeCoursePage(_ title: String, links: [String], in course: Course) throws {
        var body: String = "About \(title)."
        for target in links {
            body += "\n\nSee [[\(target)]]."
        }
        let folder: URL = course.directoryURL.appendingPathComponent("Concepts")
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        try "---\ntitle: \(title)\npublishForSection1: true\ncreatedSection1: 2026-09-08T07:00:00.000-0400\n---\n\n\(body)"
            .write(to: folder.appendingPathComponent(title + ".md"), atomically: true, encoding: .utf8)
    }

    static func plan(_ made: AssistFixture.Made) throws -> StartOfYearPlan {
        switch StartOfYearPlanner.plan(
            forSection: 1, in: made.course, workspaceURL: made.root,
            today: CalendarDay(year: 2026, month: 9, day: 8)!
        ) {
        case .failure(let problem):
            throw problem
        case .success(let plan):
            return plan
        }
    }

    /// One contract case's pages, laid out where their kind belongs —
    /// `startOfYear.howToRunACase`.
    static func layOut(_ pages: [[String: Any]], in course: Course) throws -> [String: URL] {
        let fileManager: FileManager = FileManager.default
        var urls: [String: URL] = [:]
        for page in pages {
            let title: String = try XCTUnwrap(page["title"] as? String)
            let kind: String = page["kind"] as? String ?? "page"
            let visible: Bool = page["visible"] as? Bool ?? true
            let links: [String] = page["links"] as? [String] ?? []
            let date: String = page["date"] as? String ?? "2026-09-08"
            let undated: Bool = page["undated"] as? Bool ?? false
            var body: String = "About \(title)."
            for target in links {
                body += "\n\nSee [[\(target)]]."
            }
            for embedded in page["embeds"] as? [String] ?? [] {
                body += "\n\n![[\(embedded)]]"
            }
            let flag: String = visible ? "true" : "false"
            let url: URL
            // `shownAs` is the title a teacher sees, while the file keeps
            // `title` as its name; `folder` puts a course-level page there
            // instead of Concepts (#362).
            let shownAs: String = page["shownAs"] as? String ?? title
            var frontmatter: [String] = ["title: \(shownAs)"]
            switch kind {
            case "class":
                url = ClassPages.folderURL(forSection: 1, in: course).appendingPathComponent(title + ".md")
                frontmatter.append("publish: \(flag)")
                if page["strayPublishForSection"] as? Bool == true {
                    frontmatter.append("publishForSection1: true")
                }
                if !undated {
                    frontmatter.append("created: \(date)T07:00:00.000-0400")
                }
            case "keyLinks":
                url = course.sectionDirectoryURL(forSection: 1).appendingPathComponent(title + ".md")
                frontmatter.append("publish: \(flag)")
            case "sectionFrontPage":
                url = SectionIndexPointer.indexURL(forSection: 1, in: course)
                frontmatter.append("publish: \(flag)")
            case "folderIndex":
                url = course.directoryURL.appendingPathComponent(title).appendingPathComponent("index.md")
                frontmatter.append("publishForSection1: \(flag)")
            case "curriculum":
                url = course.directoryURL.appendingPathComponent("Curriculum").appendingPathComponent(title + ".md")
                frontmatter.append("publishForSection1: \(flag)")
            default:
                let folder: String = page["folder"] as? String ?? "Concepts"
                url = course.directoryURL.appendingPathComponent(folder).appendingPathComponent(title + ".md")
                frontmatter.append("publishForSection1: \(flag)")
                if !undated {
                    frontmatter.append("createdSection1: \(date)T07:00:00.000-0400")
                }
            }
            try fileManager.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
            let text: String = "---\n" + frontmatter.joined(separator: "\n") + "\n---\n\n" + body
            try text.write(to: url, atomically: true, encoding: .utf8)
            urls[title] = url
        }
        return urls
    }

    static func call(_ name: String, _ arguments: [String: Any] = [:]) -> AssistToolCall {
        let encoded: Data = (try? JSONSerialization.data(withJSONObject: arguments)) ?? Data("{}".utf8)
        return AssistToolCall(
            id: UUID().uuidString,
            type: "function",
            function: AssistToolCall.Function(name: name, arguments: String(decoding: encoded, as: UTF8.self))
        )
    }

    static func rules(_ key: String) throws -> [String: Any] {
        let url: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts/shared-rules.json")
        let all: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any]
        )
        return try XCTUnwrap(all[key] as? [String: Any], "shared-rules.json has no \(key)")
    }

    static func trail() -> String {
        return ActivityTrail.store.activityText(includingPrompts: true)
    }

    static func body(_ text: String) -> String {
        guard text.hasPrefix("---\n"), let closing = text.dropFirst(4).range(of: "\n---\n") else {
            return text
        }
        return String(text.dropFirst(4)[closing.upperBound...])
    }

    static func dateLines(_ text: String) -> [String] {
        var lines: [String] = []
        for line in text.components(separatedBy: "\n") where line.hasPrefix("created") {
            lines.append(line)
        }
        return lines
    }

    static func sorted(_ pairs: [[String]]) -> [String] {
        var joined: [String] = []
        for pair in pairs {
            joined.append(pair.joined(separator: " → "))
        }
        joined.sort()
        return joined
    }
}
