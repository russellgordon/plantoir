import XCTest
@testable import QuartzTeachers

/// The teacher's How I Teach page (#209): recognised by the contract's name
/// cases, left out of the assistant's page listings (and NOT out of the walk
/// link rewriting uses), read and written by three MCP-only tools that keep a
/// teacher's own page safe, and briefed to an outside session.
///
/// The rule is `contracts/shared-rules.json` → `howITeachPage`; every name
/// case is read FROM it, never retyped. The build's half — that the page never
/// reaches a website — is shared Python (`scripts/test_how_i_teach.py`, and
/// `verify.sh` against the real image).
@MainActor
final class HowITeachTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = URL(fileURLWithPath: "/")
    var workspace: WorkspaceModel = WorkspaceModel()
    var siteWork: StubSiteWork = StubSiteWork()
    var runner: AssistToolRunner = AssistToolRunner(workspace: WorkspaceModel())
    var live: Course = HowITeachTests.placeholder()
    var reference: Course = HowITeachTests.placeholder()
    var backupsAskedFor: Int = 0

    static func placeholder() -> Course {
        return Course(
            code: "", directoryURL: URL(fileURLWithPath: "/"),
            configuration: CourseConfiguration(values: [:], lastSavedData: Data())
        )
    }

    // MARK: - Setting up

    /// A working folder with ICS4U (live, sections 1 and 2) and, when asked,
    /// ICS4U-2025 kept for reference — the trail pointed at a scratch folder.
    func prepare(withReference: Bool = false, surface: AssistToolRunner.Surface = .mcp,
                 beforeLoading: ((URL) throws -> Void)? = nil) throws {
        let fileManager: FileManager = FileManager.default
        root = fileManager.temporaryDirectory.appendingPathComponent("how-i-teach-\(UUID().uuidString)")
        try fileManager.createDirectory(at: root.appendingPathComponent("courses"), withIntermediateDirectories: true)
        for launcher in ["preview.sh", "deploy.sh"] {
            try "#!/bin/bash\n".write(to: root.appendingPathComponent(launcher), atomically: true, encoding: .utf8)
        }
        let previousTrail: ProblemReportStore = ActivityTrail.store
        let trailFolder: URL = root.appendingPathComponent("trail")
        try fileManager.createDirectory(at: trailFolder, withIntermediateDirectories: true)
        ActivityTrail.store = ProblemReportStore(folderURL: trailFolder)

        try writeCourse(folder: "ICS4U", code: "ICS4U", keptForReference: false)
        if withReference {
            try writeCourse(folder: "ICS4U-2025", code: "ICS4U", keptForReference: true)
        }
        if let beforeLoading {
            try beforeLoading(root.appendingPathComponent("courses"))
        }

        workspace = WorkspaceModel(defaults: TestDefaults.make())
        workspace.chooseWorkspace(at: root)
        for candidate in workspace.courses {
            if candidate.code == "ICS4U" { live = candidate }
            if candidate.code == "ICS4U-2025" { reference = candidate }
        }
        siteWork = StubSiteWork()
        runner = AssistToolRunner(
            workspace: workspace,
            siteWork: siteWork,
            today: { return CalendarDay(year: 2026, month: 9, day: 26)! },
            launchControl: SilentLaunchControl(),
            surface: surface
        )

        let treeRoot: URL = root
        addTeardownBlock {
            MainActor.assumeIsolated {
                ActivityTrail.store = previousTrail
                ReferenceLock.clearLock(at: treeRoot)
            }
            try? FileManager.default.removeItem(at: treeRoot)
        }
    }

    private func writeCourse(folder: String, code: String, keptForReference: Bool) throws {
        let courseURL: URL = root.appendingPathComponent("courses").appendingPathComponent(folder)
        for section in ["section1/All Classes", "section2/All Classes", "Concepts"] {
            try FileManager.default.createDirectory(
                at: courseURL.appendingPathComponent(section), withIntermediateDirectories: true
            )
        }
        try "# Welcome\n".write(
            to: courseURL.appendingPathComponent("section1/index.md"), atomically: true, encoding: .utf8
        )
        var values: [String: Any] = [
            "course_code": code,
            "course_name": "Computer Science",
            "section_numbers": [1, 2],
            "num_sections": 2,
            "per_section_folders": ["All Classes"],
            "per_section_files": [],
        ]
        if keptForReference {
            values["kept_for_reference"] = true
            values["reference_school_year"] = 2025
        }
        try JSONSerialization.data(withJSONObject: values, options: [.prettyPrinted])
            .write(to: courseURL.appendingPathComponent("course_config.json"))
    }

    private func run(_ tool: String, _ arguments: [String: Any]) async -> AssistToolOutcome {
        let encoded: Data = (try? JSONSerialization.data(withJSONObject: arguments)) ?? Data("{}".utf8)
        return await runner.run(call: AssistToolCall(
            id: UUID().uuidString,
            type: "function",
            function: AssistToolCall.Function(name: tool, arguments: String(decoding: encoded, as: UTF8.self))
        ))
    }

    private var pageURL: URL {
        return live.directoryURL.appendingPathComponent(HowITeachPage.fileName)
    }

    /// Every backup from now on fails, and is counted.
    private func failEveryBackup() {
        backupsAskedFor = 0
        runner.backUpACourse = { (course: Course, coursesDirectoryURL: URL, occasion: BackupOccasion) in
            self.backupsAskedFor += 1
            throw NSError(domain: "test", code: 1, userInfo: [NSLocalizedDescriptionKey: "the disk is full"])
        }
    }

    private func bytes(_ url: URL) -> Data? {
        return try? Data(contentsOf: url)
    }

    private func trail() -> String {
        return ActivityTrail.store.activityText(includingPrompts: true)
    }

    private static func contractRule() throws -> [String: Any] {
        let url: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts/shared-rules.json")
        let all: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any]
        )
        return try XCTUnwrap(all["howITeachPage"] as? [String: Any])
    }

    // MARK: - The name, from the contract

    func testTheNameAndTheLimitAreTheContracts() throws {
        let rule: [String: Any] = try HowITeachTests.contractRule()
        XCTAssertEqual(rule["fileName"] as? String, HowITeachPage.fileName)
        let tools: [String: Any] = try XCTUnwrap(rule["tools"] as? [String: Any])
        XCTAssertEqual(tools["mostCharacters"] as? Int, HowITeachPage.mostCharacters)
        var names: [String] = []
        for tool in AssistToolRunner.mcpOnlyTools {
            names.append(tool.name)
        }
        for name in try XCTUnwrap(tools["names"] as? [String]) {
            XCTAssertTrue(names.contains(name), "\(name) is not an MCP-only tool")
        }
    }

    /// Every `nameCases` case: whether it is reserved, whether the assistant
    /// lists it for section 1 — and that the walk link rewriting uses still
    /// sees every page, reserved or not (#209 plan review, item 2).
    func testEveryNameCase() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try HowITeachTests.contractRule()["nameCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 10)
        for one in cases {
            let path: String = try XCTUnwrap(one["path"] as? String)
            let reserved: Bool = try XCTUnwrap(one["reserved"] as? Bool)
            let listed: Bool = try XCTUnwrap(one["listedAsAPage"] as? Bool)
            // A fresh course per case: "How I Teach.md" and "how i teach.md"
            // are the same file on this volume.
            try prepare()
            let fileURL: URL = live.directoryURL.appendingPathComponent(path)
            try FileManager.default.createDirectory(
                at: fileURL.deletingLastPathComponent(), withIntermediateDirectories: true
            )
            try "words\n".write(to: fileURL, atomically: true, encoding: .utf8)

            XCTAssertEqual(HowITeachPage.isTheHowITeachPage(fileURL, in: live), reserved, "reserved: \(path)")
            var listedPaths: [String] = []
            for page in ClassPages.pagesTheAssistantLists(forSection: 1, in: live) {
                listedPaths.append(page.standardizedFileURL.path)
            }
            XCTAssertEqual(listedPaths.contains(fileURL.standardizedFileURL.path), listed, "listed: \(path)")
            if fileURL.pathExtension.lowercased() == "md" && !path.hasPrefix("section2/") {
                var walked: [String] = []
                for page in ClassPages.pagesOfSection(1, in: live) {
                    walked.append(page.standardizedFileURL.path)
                }
                XCTAssertTrue(walked.contains(fileURL.standardizedFileURL.path),
                              "the link-rewriting walk must still see \(path)")
            }
        }
    }

    /// Making room renames classes, and a How I Teach page that links to one
    /// must follow it — Obsidian rewrites links only when IT does the rename.
    func testMakingRoomRewritesALinkOnTheHowITeachPage() async throws {
        try prepare()
        let plan: RememberTimetablePlan = try SectionTimetableStore.planRememberTimetable(
            dates: ["2026-09-08", "2026-09-10", "2026-09-15", "2026-09-17", "2026-09-22"],
            source: "timetable.xlsx, block H", forSection: 1, in: live
        )
        try SectionTimetableStore.applyRememberTimetable(plan)
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "false", date: "2026-09-08", body: "one", in: live)
        try AssistFixture.write(page: "Unit 1, Day 2", publish: "false", date: "2026-09-10", body: "two", in: live)
        try "I start with [[Unit 1, Day 2]].\n".write(to: pageURL, atomically: true, encoding: .utf8)

        _ = await run("make_room_for_classes", ["course": "ICS4U", "section": 1, "unit": 1, "atDay": 2])

        let after: String = try String(contentsOf: pageURL, encoding: .utf8)
        XCTAssertTrue(after.contains("[[Unit 1, Day 3]]"), "the How I Teach page's link did not follow: \(after)")
    }

    /// The mark's recipe, from the contract: the bytes AS ON DISK, a
    /// byte-order mark included.
    func testTheMarkIsTheContractsRecipe() throws {
        let tools: [String: Any] = try XCTUnwrap(try HowITeachTests.contractRule()["tools"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(tools["markCases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 2)
        for one in cases {
            let text: String = try XCTUnwrap(one["text"] as? String)
            let mark: String = try XCTUnwrap(one["mark"] as? String)
            var bytes: Data = Data()
            if one["startsWithAByteOrderMark"] as? Bool == true {
                bytes.append(contentsOf: [0xEF, 0xBB, 0xBF])
            }
            bytes.append(Data(text.utf8))
            XCTAssertEqual(HowITeachPage.mark(of: bytes), mark, text.debugDescription)
        }
    }

    // MARK: - Reading it

    func testReadingAPageGivesItsWordsAndLeavesACountOnTheTrail() async throws {
        try prepare()
        try "---\npublish: false\n---\n\nWe never give notes before the exploration zebraquill.\n"
            .write(to: pageURL, atomically: true, encoding: .utf8)

        let outcome: AssistToolOutcome = await run("read_how_i_teach", ["course": "ICS4U"])

        XCTAssertTrue(outcome.detail.contains("zebraquill"), outcome.detail)
        XCTAssertTrue(outcome.detail.hasPrefix(AssistWording.howITeachRead(course: "ICS4U", text: "")))
        XCTAssertFalse(outcome.detail.contains("publish: false"), "the settings are Plantoir's, not the teacher's words")
        let trail: String = trail()
        XCTAssertTrue(trail.contains("ICS4U · an outside assistant read the How I Teach page (8 words)"), trail)
        XCTAssertFalse(trail.contains("zebraquill"), "the trail never carries the page's words")
    }

    func testReadingNoPageSaysWhereOneGoesAndHowToOfferADraft() async throws {
        try prepare()
        let outcome: AssistToolOutcome = await run("read_how_i_teach", ["course": "ICS4U"])
        XCTAssertEqual(
            outcome.detail,
            AssistWording.howITeachMissing(course: "ICS4U") + "\n\n" + AssistWording.howITeachDraftingBrief
        )
        XCTAssertTrue(trail().contains("ICS4U · an outside assistant found no How I Teach page yet"))
    }

    func testALongPageIsCutAndNamesItsFile() async throws {
        try prepare()
        let long: String = String(repeating: "word ", count: 2000)
        try long.write(to: pageURL, atomically: true, encoding: .utf8)
        let outcome: AssistToolOutcome = await run("read_how_i_teach", ["course": "ICS4U"])
        XCTAssertTrue(outcome.detail.contains(AssistWording.howITeachCutShort(
            course: "ICS4U", path: AssistSectionGraph.relativePath(of: pageURL, workspaceURL: workspace.workspaceURL)
        )), outcome.detail)
        XCTAssertTrue(trail().contains("2000 words, more than one answer carries"), trail())
    }

    func testTheTeachersOwnSpellingIsWhatIsRead() async throws {
        try prepare()
        let lower: URL = live.directoryURL.appendingPathComponent("how i teach.md")
        try "lowercase page\n".write(to: lower, atomically: true, encoding: .utf8)
        let outcome: AssistToolOutcome = await run("read_how_i_teach", ["course": "ICS4U"])
        XCTAssertTrue(outcome.detail.contains("lowercase page"), outcome.detail)
        XCTAssertEqual(HowITeachPage.existingURL(for: live)?.lastPathComponent, "how i teach.md")
    }

    func testAReferenceCoursesPageCanBeRead() async throws {
        try prepare(withReference: true) { courses in
            try "Last year I taught by pinecrest.\n".write(
                to: courses.appendingPathComponent("ICS4U-2025/How I Teach.md"), atomically: true, encoding: .utf8
            )
        }
        let outcome: AssistToolOutcome = await run("read_how_i_teach", ["course": "ICS4U-2025"])
        XCTAssertTrue(outcome.detail.contains("pinecrest"), outcome.detail)
    }

    // MARK: - Writing it

    func testANewPageIsWrittenHiddenWithTheExactBytes() async throws {
        try prepare()
        let outcome: AssistToolOutcome = await run(
            "write_how_i_teach", ["course": "ICS4U", "text": "\n  I teach by asking first.  \n\n"]
        )
        XCTAssertEqual(outcome.summary, AssistWording.howITeachSaved(course: "ICS4U"))
        XCTAssertEqual(
            try String(contentsOf: pageURL, encoding: .utf8),
            "---\npublish: false\n---\n\nI teach by asking first.\n"
        )
    }

    func testTheTeachersPageIsNeverReplacedWithoutTheMark() async throws {
        try prepare()
        let original: Data = Data("My own words.\n".utf8)
        try original.write(to: pageURL)

        let refused: AssistToolOutcome = await run("write_how_i_teach", ["course": "ICS4U", "text": "Theirs."])
        XCTAssertEqual(refused.summary, AssistWording.howITeachAlreadyWritten(course: "ICS4U"))
        XCTAssertEqual(bytes(pageURL), original)

        let wrongMark: AssistToolOutcome = await run(
            "write_how_i_teach", ["course": "ICS4U", "text": "Theirs.", "replacing": "00000000"]
        )
        XCTAssertEqual(wrongMark.summary, AssistWording.howITeachChangedSincePlanned(course: "ICS4U"))
        XCTAssertEqual(bytes(pageURL), original)
    }

    /// Ruling 224.2: with no backup nothing is saved, whether the course has a
    /// page or none, and the answer says so. MUST FAIL with the page written.
    func testThePageIsNotSavedWhenTheBackupCannotBeMade() async throws {
        let original: Data = Data("My own words.\n".utf8)
        let started: Data = Data("---\npublish: false\n---\n\n".utf8)
        let pagesBefore: [Data?] = [nil, started, original]
        for before in pagesBefore {
            try prepare()
            var arguments: [String: Any] = ["course": "ICS4U", "text": "Theirs."]
            if let before {
                try before.write(to: pageURL)
                arguments["replacing"] = HowITeachPage.mark(of: before)
            }
            failEveryBackup()
            let writesBefore: Int = runner.writesWithNoNewUndoEntry
            let changesBefore: Int = runner.changeCount

            let stopped: AssistToolOutcome = await run("write_how_i_teach", arguments)
            XCTAssertEqual(
                stopped.summary,
                "ICS4U could not be backed up, so the page was not changed.\n\n"
                    + "Make sure your working folder is available and has free space, then try again."
            )
            XCTAssertEqual(stopped.detail, stopped.summary)
            XCTAssertFalse(stopped.shouldContinue)
            XCTAssertEqual(bytes(pageURL), before, "the page was saved without a backup")
            XCTAssertEqual(runner.changeCount, changesBefore)
            XCTAssertEqual(runner.writesWithNoNewUndoEntry, writesBefore)
            XCTAssertFalse(trail().contains("How I Teach page ("), trail())
        }
    }

    /// A page already written is still answered first, with no backup asked for.
    func testAPageAlreadyWrittenIsAnsweredBeforeAnyBackup() async throws {
        try prepare()
        try Data("My own words.\n".utf8).write(to: pageURL)
        failEveryBackup()
        let refused: AssistToolOutcome = await run("write_how_i_teach", ["course": "ICS4U", "text": "Theirs."])
        XCTAssertEqual(refused.summary, AssistWording.howITeachAlreadyWritten(course: "ICS4U"))
        XCTAssertEqual(backupsAskedFor, 0)
    }

    /// The backup of the same conversation still counts: a second save goes
    /// ahead though none could be made now, and the record names that backup.
    func testASecondSaveInOneConversationIsNotStopped() async throws {
        try prepare()
        _ = await run("write_how_i_teach", ["course": "ICS4U", "text": "First."])
        let backupName: String = try XCTUnwrap(runner.conversationBackupURL?.lastPathComponent)
        let first: Data = try XCTUnwrap(bytes(pageURL))
        failEveryBackup()
        let second: AssistToolOutcome = await run(
            "write_how_i_teach", ["course": "ICS4U", "text": "Second.", "replacing": HowITeachPage.mark(of: first)]
        )
        XCTAssertEqual(second.summary, AssistWording.howITeachSaved(course: "ICS4U"))
        XCTAssertEqual(try String(contentsOf: pageURL, encoding: .utf8), "---\npublish: false\n---\n\nSecond.\n")
        XCTAssertEqual(backupsAskedFor, 0)
        XCTAssertTrue(trail().contains(
            "an outside assistant replaced the How I Teach page (1 → 1 word), after backing up the course as \(backupName)"
        ), trail())
    }

    func testThePlanGivesTheMarkThatReplaces() async throws {
        try prepare()
        let original: Data = Data("My own words, all five.\n".utf8)
        try original.write(to: pageURL)
        let mark: String = HowITeachPage.mark(of: original)
        XCTAssertEqual(mark.count, 8)

        let plan: AssistToolOutcome = await run("plan_write_how_i_teach", ["course": "ICS4U", "text": "New."])
        XCTAssertTrue(plan.detail.contains("replacing: “\(mark)”"), plan.detail)
        XCTAssertTrue(plan.detail.contains("(5 words"), plan.detail)
        XCTAssertEqual(bytes(pageURL), original, "a plan changes nothing")

        _ = await run("write_how_i_teach", ["course": "ICS4U", "text": "New.", "replacing": mark])
        XCTAssertEqual(try String(contentsOf: pageURL, encoding: .utf8), "New.\n",
                       "a page with no settings is given none — the location is the guarantee")
    }

    func testReplacingKeepsTheirSettingsByteForByte() async throws {
        let shapes: [(existing: String, expected: String)] = [
            ("---\ntags: [mine]\npublish: false # keep\n---\nold body\n",
             "---\ntags: [mine]\npublish: false # keep\n---\n\nNew body.\n"),
            ("---\r\ntags: [mine]\r\n---\r\nold body\r\n",
             "---\r\ntags: [mine]\r\n---\r\n\r\nNew body.\r\n"),
            ("\u{FEFF}---\ntitle: x\n---\nold\n",
             "\u{FEFF}---\ntitle: x\n---\n\nNew body.\n"),
            // Opens a fence and never closes it: nothing to keep, and the old
            // text must NOT survive under a swallowed "block".
            ("---\nnever closed\nold body\n", "New body.\n"),
        ]
        for shape in shapes {
            try prepare()
            let data: Data = Data(shape.existing.utf8)
            try data.write(to: pageURL)
            let outcome: AssistToolOutcome = await run(
                "write_how_i_teach",
                ["course": "ICS4U", "text": "New body.", "replacing": HowITeachPage.mark(of: data)]
            )
            XCTAssertEqual(outcome.summary, AssistWording.howITeachSaved(course: "ICS4U"))
            XCTAssertEqual(bytes(pageURL), Data(shape.expected.utf8), "replacing \(shape.existing.debugDescription)")
        }
    }

    func testTextThatCannotBeSavedIsRefusedByThePlanAndTheWrite() async throws {
        try prepare()
        let refusals: [(text: String, said: String)] = [
            ("   \n ", AssistWording.howITeachNeedsWords),
            (String(repeating: "a", count: HowITeachPage.mostCharacters + 1), AssistWording.howITeachTooLong),
            ("---\npublish: true\n---\nhi", AssistWording.howITeachCarriesNoSettings),
            ("\u{FEFF}\n\n  ---  \npublish: true\n---\nhi", AssistWording.howITeachCarriesNoSettings),
        ]
        for refusal in refusals {
            let plan: AssistToolOutcome = await run("plan_write_how_i_teach", ["course": "ICS4U", "text": refusal.text])
            XCTAssertEqual(plan.summary, refusal.said)
            let write: AssistToolOutcome = await run("write_how_i_teach", ["course": "ICS4U", "text": refusal.text])
            XCTAssertEqual(write.summary, refusal.said)
            XCTAssertFalse(FileManager.default.fileExists(atPath: pageURL.path))
        }
        // Exactly the limit is allowed.
        let atTheLimit: AssistToolOutcome = await run(
            "write_how_i_teach", ["course": "ICS4U", "text": String(repeating: "a", count: HowITeachPage.mostCharacters)]
        )
        XCTAssertEqual(atTheLimit.summary, AssistWording.howITeachSaved(course: "ICS4U"))
    }

    func testAReferenceCourseIsNeverWrittenAndThePlanSaysSo() async throws {
        try prepare(withReference: true)
        let referencePage: URL = reference.directoryURL.appendingPathComponent(HowITeachPage.fileName)
        let expected: String = AssistToolRefusal.keptForReference(reference.displayCode).message
        let plan: AssistToolOutcome = await run("plan_write_how_i_teach", ["course": "ICS4U-2025", "text": "x"])
        XCTAssertEqual(plan.summary, expected)
        let write: AssistToolOutcome = await run("write_how_i_teach", ["course": "ICS4U-2025", "text": "x"])
        XCTAssertEqual(write.summary, expected)
        XCTAssertFalse(FileManager.default.fileExists(atPath: referencePage.path))
    }

    func testTheCourseIsBackedUpBeforeTheFirstWrite() async throws {
        try prepare()
        XCTAssertFalse(runner.hasConversationBackup)
        _ = await run("write_how_i_teach", ["course": "ICS4U", "text": "Hello."])
        XCTAssertTrue(runner.hasConversationBackup)
        let backups: [URL] = runner.backupsThisConversationMade
        XCTAssertEqual(backups.count, 1)
        let backup: URL = try XCTUnwrap(backups.first)
        XCTAssertTrue(FileManager.default.fileExists(atPath: backup.path))
        let trail: String = trail()
        XCTAssertTrue(trail.contains("ICS4U · an outside assistant wrote a new How I Teach page (1 word), "
                                     + "after backing up the course as \(backup.lastPathComponent)"), trail)
        XCTAssertFalse(trail.contains("Hello."), "the trail never carries the page's words")
    }

    func testUndoTakesBackTheWriteAndNeverTouchesAPreview() async throws {
        try prepare()
        let original: Data = Data("Mine.\n".utf8)
        try original.write(to: pageURL)
        _ = await run("write_how_i_teach",
                      ["course": "ICS4U", "text": "Replaced.", "replacing": HowITeachPage.mark(of: original)])
        XCTAssertNotEqual(bytes(pageURL), original)

        let undo: AssistToolOutcome = await run("undo_last_change", [:])
        XCTAssertEqual(undo.summary, AssistWording.undid("replaced the How I Teach page"))
        XCTAssertEqual(bytes(pageURL), original)
        XCTAssertEqual(siteWork.previewRebuilds, 0, "the page is never on the site, so no preview is rebuilt")
    }

    /// A page with a byte-order mark: Foundation's reading drops it, so a
    /// careless undo would either skip the page as "edited since" or put it
    /// back without the mark.
    func testUndoPutsBackAPageWithAByteOrderMarkExactly() async throws {
        try prepare()
        let original: Data = Data("\u{FEFF}---\ntitle: mine\n---\nMine.\n".utf8)
        try original.write(to: pageURL)
        _ = await run("write_how_i_teach",
                      ["course": "ICS4U", "text": "Replaced.", "replacing": HowITeachPage.mark(of: original)])
        XCTAssertEqual(bytes(pageURL), Data("\u{FEFF}---\ntitle: mine\n---\n\nReplaced.\n".utf8))
        let undo: AssistToolOutcome = await run("undo_last_change", [:])
        XCTAssertEqual(undo.summary, AssistWording.undid("replaced the How I Teach page"))
        XCTAssertEqual(bytes(pageURL), original)
    }

    func testUndoTakesAwayACreatedPage() async throws {
        try prepare()
        _ = await run("write_how_i_teach", ["course": "ICS4U", "text": "Fresh."])
        XCTAssertTrue(FileManager.default.fileExists(atPath: pageURL.path))
        _ = await run("undo_last_change", [:])
        XCTAssertFalse(FileManager.default.fileExists(atPath: pageURL.path))
    }

    func testAWholeCourseChangeDoesNotNameASection() {
        let change: AssistChange = AssistChange(
            whatHappened: "wrote a new How I Teach page", courseCode: "ICS4U", sectionNumber: 1,
            rebuildsThePreview: false, files: [], appliesToTheWholeCourse: true
        )
        XCTAssertEqual(change.description, "wrote a new How I Teach page in ICS4U")
    }

    // MARK: - Never published

    func testPublishingOrHidingItByNameIsRefusedInPlainWords() async throws {
        for surface in [AssistToolRunner.Surface.local, AssistToolRunner.Surface.mcp] {
            try prepare(surface: surface)
            let original: Data = Data("Mine.\n".utf8)
            try original.write(to: pageURL)
            for tool in ["plan_publish_pages", "publish_pages", "plan_unpublish_pages", "unpublish_pages"] {
                let outcome: AssistToolOutcome = await run(
                    tool, ["course": "ICS4U", "section": 1, "pages": "how i teach"]
                )
                XCTAssertEqual(outcome.summary, AssistWording.howITeachIsNeverPublished(course: "ICS4U"), tool)
            }
            XCTAssertEqual(bytes(pageURL), original, "nothing was written into it")
        }
    }

    func testAnOrdinaryPageWithTheNameInAFolderPublishesLikeAnyOther() async throws {
        try prepare()
        let ordinary: URL = live.directoryURL.appendingPathComponent("Concepts/How I Teach.md")
        try "---\npublish: false\n---\nshared\n".write(to: ordinary, atomically: true, encoding: .utf8)
        try "Mine.\n".write(to: pageURL, atomically: true, encoding: .utf8)
        let outcome: AssistToolOutcome = await run(
            "plan_publish_pages", ["course": "ICS4U", "section": 1, "pages": "How I Teach"]
        )
        XCTAssertNotEqual(outcome.summary, AssistWording.howITeachIsNeverPublished(course: "ICS4U"))
    }

    func testListPagesLeavesItOut() async throws {
        try prepare()
        try "Mine.\n".write(to: pageURL, atomically: true, encoding: .utf8)
        try "Section.\n".write(to: live.directoryURL.appendingPathComponent("section1/HOW I TEACH.md"),
                               atomically: true, encoding: .utf8)
        let outcome: AssistToolOutcome = await run("list_pages", ["course": "ICS4U", "section": 1])
        XCTAssertFalse(outcome.detail.lowercased().contains("how i teach"), outcome.detail)
        XCTAssertTrue(outcome.detail.contains("index.md"), outcome.detail)
    }

    // MARK: - What a session is told

    func testListCoursesSaysWhetherThereIsAPageOnlyToAnOutsideSession() async throws {
        try prepare(surface: .mcp)
        let before: AssistToolOutcome = await run("list_courses", [:])
        XCTAssertTrue(before.detail.contains(AssistWording.howITeachListedAsNotWritten), before.detail)
        try "Mine.\n".write(to: pageURL, atomically: true, encoding: .utf8)
        let after: AssistToolOutcome = await run("list_courses", [:])
        XCTAssertTrue(after.detail.contains(AssistWording.howITeachListedAsWritten), after.detail)

        try prepare(surface: .local)
        let local: AssistToolOutcome = await run("list_courses", [:])
        XCTAssertFalse(local.detail.contains("How I Teach"),
                       "the local window reaches list_courses and shows the teacher the answer: \(local.detail)")
    }

    func testTheSessionBriefingNamesTheCoursesWithAPage() throws {
        // One live course, no page, no reference course: only the back-up
        // sentence (#899 M9).
        try prepare(surface: .mcp)
        XCTAssertEqual(AssistMCPServer.instructions(for: runner), AssistWording.backUpBeforeTheFirstChange)

        try "Mine.\n".write(to: pageURL, atomically: true, encoding: .utf8)
        let told: String = try XCTUnwrap(AssistMCPServer.instructions(for: runner))
        XCTAssertTrue(told.contains(AssistWording.howITeachBriefing(courses: ["ICS4U"])), told)
    }

    func testAReferenceCoursesPageIsNotInTheBriefing() throws {
        try prepare(withReference: true) { courses in
            try "Old.\n".write(to: courses.appendingPathComponent("ICS4U-2025/How I Teach.md"),
                               atomically: true, encoding: .utf8)
        }
        let told: String = try XCTUnwrap(AssistMCPServer.instructions(for: runner))
        XCTAssertFalse(told.contains("How I Teach"), told)
    }

    func testTheGreetingAsksForThePageOnBothDoors() {
        let greeting: String = ClaudeCodeLauncher.greeting(courseCode: "ICS4U", courseName: "Computer Science")
        XCTAssertTrue(greeting.contains(ClaudeCodeLauncher.howITeachGreetingSentence), greeting)
        let listing: String = "Start by listing its sections so we both know what's there. "
        XCTAssertTrue(greeting.contains(listing + ClaudeCodeLauncher.howITeachGreetingSentence), greeting)
    }

    // MARK: - The build's marker

    func testTheKeptOffMarkerIsReadAndKeptOutOfTheConsole() throws {
        let marker: [String: Any] = try XCTUnwrap(try HowITeachTests.contractRule()["keptOffMarker"] as? [String: Any])
        XCTAssertEqual(marker["prefix"] as? String, HowITeachKeptOffReport.markerPrefix)
        let example: String = try XCTUnwrap((marker["examples"] as? [String])?.first)
        let reports: [HowITeachKeptOffReport] = HowITeachKeptOffReport.reports(in: "building\n" + example + "\n")
        XCTAssertEqual(reports, [HowITeachKeptOffReport(course: "ICS4U", section: 1, pages: ["How I Teach"])])
        let line: String = try XCTUnwrap(try HowITeachTests.contractRule()["keptOffTrailLine"] as? String)
        XCTAssertEqual(
            reports.first?.trailSentence,
            line.replacingOccurrences(of: "{count}", with: "1")
                .replacingOccurrences(of: "page(s)", with: "page")
                .replacingOccurrences(of: "{names}", with: "How I Teach")
        )
        XCTAssertFalse(ScriptRunner.looksLikeQuestion(example))
    }

    /// Through the real runner, with real line endings: the line lands on the
    /// trail and never in the console a teacher reads.
    func testARunRecordsTheKeptOffPageAndHidesTheMarker() throws {
        try prepare()
        let scriptRunner: ScriptRunner = ScriptRunner()
        scriptRunner.receiveOutput("🔒 Kept your How I Teach page off the website.\r\n")
        scriptRunner.receiveOutput(
            "PLANTOIR_KEPT_OFF: {\"course\": \"ICS4U\", \"section\": 2, \"pages\": [\"section2/How I Teach\"]}\r\n"
        )
        let shown: String = scriptRunner.transcript.displayText
        XCTAssertFalse(shown.contains("PLANTOIR_KEPT_OFF"), shown)
        XCTAssertTrue(shown.contains("Kept your How I Teach page"), shown)
        XCTAssertTrue(trail().contains(
            "ICS4U/2 · the build kept 1 page named How I Teach off the website that the course's settings "
            + "had listed for it: section2/How I Teach"
        ), trail())
    }

    // MARK: - Course Settings' row (#329)

    private func lines(in text: String, containing words: String) -> Int {
        var count: Int = 0
        for line in text.components(separatedBy: "\n") where line.contains(words) {
            count += 1
        }
        return count
    }

    private func howITeachFiles() throws -> [String] {
        var names: [String] = []
        for name in try FileManager.default.contentsOfDirectory(atPath: live.directoryURL.path)
        where name.lowercased().hasPrefix("how i teach") {
            names.append(name)
        }
        names.sort()
        return names
    }

    func testTheRowsWordsAreTheContracts() throws {
        let button: [String: Any] = try XCTUnwrap(try HowITeachTests.contractRule()["settingsButton"] as? [String: Any])
        XCTAssertEqual(button["rowLabel"] as? String, HowITeachButtonWording.rowLabel)
        XCTAssertEqual(button["openButton"] as? String, HowITeachButtonWording.openButton)
        XCTAssertEqual(button["createButton"] as? String, HowITeachButtonWording.createButton)
        XCTAssertEqual(button["caption"] as? String, HowITeachButtonWording.caption)
        XCTAssertEqual(button["couldNotCreate"] as? String, HowITeachButtonWording.couldNotCreate(reason: "{reason}"))
        XCTAssertEqual(button["createdBytes"] as? String, HowITeachPage.newPageSettings)
    }

    /// Every case in `howITeachPage.settingsButton.cases`, read from the
    /// contract and never retyped.
    func testEverySettingsButtonCaseInTheContractHolds() async throws {
        let button: [String: Any] = try XCTUnwrap(try HowITeachTests.contractRule()["settingsButton"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(button["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 6)
        let createdBytes: Data = Data(try XCTUnwrap(button["createdBytes"] as? String).utf8)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            try prepare()
            var existingURL: URL? = nil
            var existingBytes: Data? = nil
            if let existing = testCase["existing"] as? [String: Any] {
                let url: URL = live.directoryURL.appendingPathComponent(try XCTUnwrap(existing["file"] as? String))
                let bytes: Data = Data(try XCTUnwrap(existing["text"] as? String).utf8)
                try bytes.write(to: url)
                // An hour ago, so an unwanted rewrite would show as a new date.
                try FileManager.default.setAttributes(
                    [.modificationDate: Date(timeIntervalSinceNow: -3600)], ofItemAtPath: url.path
                )
                existingURL = url
                existingBytes = bytes
            }
            let unwritable: Bool = (testCase["unwritable"] as? Bool) ?? false
            if unwritable {
                try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: live.directoryURL.path)
            }
            defer {
                if unwritable {
                    try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: live.directoryURL.path)
                }
            }
            let filesBefore: [String] = try howITeachFiles()
            let dateBefore: Date? = existingURL.flatMap { url in
                return (try? FileManager.default.attributesOfItem(atPath: url.path))?[.modificationDate] as? Date
            }

            // The button's words, decided the way the row decides them.
            let expectedButton: String = try XCTUnwrap(button[try XCTUnwrap(testCase["button"] as? String)] as? String)
            let shown: String = HowITeachPage.existingURL(for: live) != nil
                ? HowITeachButtonWording.openButton : HowITeachButtonWording.createButton
            XCTAssertEqual(shown, expectedButton, name)

            switch try XCTUnwrap(testCase["expect"] as? String) {
            case "created":
                let page: (url: URL, created: Bool) = try await HowITeachPage.startOrFindOffTheMainActor(for: live)
                XCTAssertTrue(page.created, name)
                XCTAssertEqual(page.url.lastPathComponent, HowITeachPage.fileName, name)
                XCTAssertEqual(bytes(page.url), createdBytes, "\(name): exactly its settings, and nothing else")
                if let existingURL {
                    XCTAssertEqual(bytes(existingURL), existingBytes, "\(name): the look-alike was touched")
                }
                XCTAssertEqual(lines(in: trail(), containing: "started an empty How I Teach page from Course Settings"),
                               1, "\(name): \(trail())")
            case "opened":
                let page: (url: URL, created: Bool) = try await HowITeachPage.startOrFindOffTheMainActor(for: live)
                let theirURL: URL = try XCTUnwrap(existingURL)
                XCTAssertFalse(page.created, name)
                XCTAssertEqual(page.url.lastPathComponent, theirURL.lastPathComponent, name)
                XCTAssertEqual(bytes(theirURL), existingBytes, "\(name): the page was rewritten")
                let dateAfter: Date? = (try? FileManager.default.attributesOfItem(atPath: theirURL.path))?[.modificationDate] as? Date
                XCTAssertEqual(dateAfter, dateBefore, "\(name): the page was touched")
                XCTAssertEqual(try howITeachFiles(), filesBefore, "\(name): a second page was made")
                XCTAssertFalse(trail().contains("How I Teach page"), "\(name): opening wrote a line: \(trail())")
            case "couldNotCreate":
                var threw: Bool = false
                do {
                    _ = try await HowITeachPage.startOrFindOffTheMainActor(for: live)
                } catch {
                    threw = true
                }
                XCTAssertTrue(threw, "\(name): the page was started")
                XCTAssertEqual(try howITeachFiles(), filesBefore, name)
                XCTAssertEqual(lines(in: trail(), containing: "could not start the How I Teach page from Course Settings: "),
                               1, "\(name): \(trail())")
            default:
                XCTFail("Unknown expectation in \(name)")
            }
        }
    }

    /// A page that appears between the look and the write is the teacher's,
    /// and it is what is opened — never written over.
    func testAPageThatAppearsInTheMeantimeIsNeverWrittenOver() async throws {
        try prepare()
        let theirs: Data = Data("Written in Obsidian a moment ago.\n".utf8)
        let page: (url: URL, created: Bool) = try await HowITeachPage.startOrFindOffTheMainActor(for: live) {
            try? theirs.write(to: self.pageURL)
        }
        XCTAssertFalse(page.created)
        XCTAssertEqual(bytes(pageURL), theirs)
        XCTAssertFalse(trail().contains("started an empty How I Teach page"), trail())
    }

    // MARK: - An empty page is not written (#329)

    /// Every case in `howITeachPage.emptyPageIsNotWritten.cases`, through the
    /// real runner: the read, the listing, the briefing, the plan and the
    /// write, each deciding by the same predicate.
    func testEveryEmptyPageCaseInTheContractHolds() async throws {
        let rule: [String: Any] = try XCTUnwrap(try HowITeachTests.contractRule()["emptyPageIsNotWritten"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(rule["cases"] as? [[String: Any]])
        let newWords: String = try XCTUnwrap(rule["writeText"] as? String)
        XCTAssertGreaterThanOrEqual(cases.count, 5)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let pageText: String = try XCTUnwrap(testCase["text"] as? String)
            let written: Bool = try XCTUnwrap(testCase["written"] as? Bool)
            try prepare(surface: .mcp)
            let original: Data = Data(pageText.utf8)
            try original.write(to: pageURL)

            XCTAssertEqual(HowITeachPage.hasWords(pageText), written, name)

            let read: AssistToolOutcome = await run("read_how_i_teach", ["course": "ICS4U"])
            if written {
                XCTAssertTrue(read.summary.hasPrefix(AssistWording.howITeachRead(course: "ICS4U", text: "")), "\(name): \(read.summary)")
            } else {
                XCTAssertEqual(read.summary,
                               AssistWording.howITeachEmpty(course: "ICS4U") + "\n\n" + AssistWording.howITeachDraftingBrief,
                               name)
                XCTAssertTrue(trail().contains("ICS4U · an outside assistant found an empty How I Teach page"), "\(name): \(trail())")
            }

            let listed: AssistToolOutcome = await run("list_courses", [:])
            XCTAssertTrue(listed.detail.contains(written ? AssistWording.howITeachListedAsWritten
                                                         : AssistWording.howITeachListedAsNotWritten),
                          "\(name): \(listed.detail)")
            XCTAssertEqual(runner.coursesWithAHowITeachPage(), written ? ["ICS4U"] : [], name)

            let plan: AssistToolOutcome = await run("plan_write_how_i_teach", ["course": "ICS4U", "text": newWords])
            let path: String = AssistSectionGraph.relativePath(of: pageURL, workspaceURL: workspace.workspaceURL)
            XCTAssertEqual(plan.detail.contains(AssistWording.howITeachPlanCreates(course: "ICS4U", path: path)), !written,
                           "\(name): \(plan.detail)")

            let write: AssistToolOutcome = await run("write_how_i_teach", ["course": "ICS4U", "text": newWords])
            if written {
                XCTAssertEqual(write.summary, AssistWording.howITeachAlreadyWritten(course: "ICS4U"), name)
                XCTAssertEqual(bytes(pageURL), original, "\(name): a written page was replaced without its mark")
            } else {
                XCTAssertEqual(write.summary, AssistWording.howITeachSaved(course: "ICS4U"), "\(name): \(write.detail)")
                let expected: String = try XCTUnwrap(testCase["afterWrite"] as? String)
                XCTAssertEqual(bytes(pageURL), Data(expected.utf8), name)
                XCTAssertTrue(trail().contains("an outside assistant wrote a new How I Teach page"), "\(name): \(trail())")
            }
        }
    }

    /// #1068, place 7. Another program saves the How I Teach page in the
    /// instant the write goes in: `edit` is what it does to the page, and the
    /// put-back is made to fail.
    /// `savedAgain`, when given, is what the other program saves once more,
    /// over the new text, before it could be put back.
    private func writeOverAnotherChange(
        savedAgain: Data? = nil, _ edit: @escaping @Sendable (URL) -> Void
    ) async throws -> AssistToolOutcome {
        try prepare(surface: .local)
        try Data("My own words.\n".utf8).write(to: pageURL)
        let mark: String = HowITeachPage.mark(of: Data("My own words.\n".utf8))
        _ = await run("plan_write_how_i_teach", ["course": "ICS4U", "text": "New."])
        let page: URL = pageURL
        let pageName: String = page.lastPathComponent
        UndoKillPoints.beforeTheRename = { _, url in
            if url.lastPathComponent == pageName {
                edit(url)
            }
        }
        UndoKillPoints.putBackFailsAt = { index in
            if index == 0, let savedAgain, let handle = try? FileHandle(forWritingTo: page) {
                try? handle.truncate(atOffset: 0)
                try? handle.write(contentsOf: savedAgain)
                try? handle.close()
            }
            return index == 0
        }
        defer {
            UndoKillPoints.beforeTheRename = nil
            UndoKillPoints.putBackFailsAt = nil
        }
        return await run("write_how_i_teach", ["course": "ICS4U", "text": "New.", "replacing": mark])
    }

    /// Every name in the page's folder that is Plantoir's own or a kept page.
    private func namesLeftBesideThePage() throws -> [String] {
        var left: [String] = []
        for name in try FileManager.default.contentsOfDirectory(atPath: pageURL.deletingLastPathComponent().path).sorted() {
            if name.contains(UndoSwap.stagedMarker) || name.contains("kept by Undo") {
                left.append(name)
            }
        }
        return left
    }

    /// The page holds the new text, the other program's words are in a page
    /// the teacher can see, no hidden file is left, and the answer says so in
    /// the accepted words, never "Only part of" (page four, place 7).
    func testAWriteOverAnotherChangeKeepsTheOtherVersionWhereItCanBeSeen() async throws {
        let outcome: AssistToolOutcome = try await writeOverAnotherChange { url in
            guard let handle = try? FileHandle(forWritingTo: url) else {
                return
            }
            _ = try? handle.seekToEnd()
            try? handle.write(contentsOf: Data("Edited in Obsidian.\n".utf8))
            try? handle.close()
        }
        XCTAssertEqual(
            outcome.summary,
            AssistWording.howITeachAnotherChange + " "
                + AssistWording.howITeachOtherVersionKept(kept: "How I Teach (kept by Undo)")
        )
        XCTAssertEqual(try namesLeftBesideThePage(), ["How I Teach (kept by Undo).md"])
        let keptURL: URL = pageURL.deletingLastPathComponent().appendingPathComponent("How I Teach (kept by Undo).md")
        XCTAssertEqual(try String(contentsOf: keptURL, encoding: .utf8), "My own words.\nEdited in Obsidian.\n")
        XCTAssertTrue(try String(contentsOf: pageURL, encoding: .utf8).contains("New."))
    }

    /// Both programs saved the same words: nothing is kept, and nothing is
    /// said of a second version.
    func testAWriteOverTheSameChangeKeepsNothing() async throws {
        let sameWords: Data = Data(HowITeachPage.replacedPageText(existing: "My own words.\n", with: "New.").utf8)
        let outcome: AssistToolOutcome = try await writeOverAnotherChange { url in
            guard let handle = try? FileHandle(forWritingTo: url) else {
                return
            }
            try? handle.truncate(atOffset: 0)
            try? handle.write(contentsOf: sameWords)
            try? handle.close()
        }
        XCTAssertEqual(outcome.summary, AssistWording.howITeachAnotherChange)
        XCTAssertEqual(try namesLeftBesideThePage(), [])
    }

    /// The other program saved once more, over the new text: nothing of this
    /// write is in the page, and the answer says it changed since, never that
    /// it was saved (#1068; Windows'
    /// `AWriteOverAPageSavedAgainSaysItChangedSince`).
    func testAWriteOverAPageSavedAgainSaysItChangedSince() async throws {
        let theirsAgain: Data = Data("Theirs again.\n".utf8)
        let outcome: AssistToolOutcome = try await writeOverAnotherChange(savedAgain: theirsAgain) { url in
            guard let handle = try? FileHandle(forWritingTo: url) else {
                return
            }
            _ = try? handle.seekToEnd()
            try? handle.write(contentsOf: Data("Theirs.\n".utf8))
            try? handle.close()
        }
        XCTAssertEqual(outcome.summary, AssistWording.howITeachChangedSincePlanned(course: "ICS4U"))
        XCTAssertEqual(try Data(contentsOf: pageURL), theirsAgain)
        XCTAssertFalse(try namesLeftBesideThePage().contains("How I Teach (kept by Undo).md"))
    }
}
