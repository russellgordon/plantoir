import XCTest
@testable import QuartzTeachers

/// The assistant's functions run from the Section menu (#457 batch B): the
/// SAME tool code, through `AssistToolRunner.run(call:)`, with a call built in
/// code — so the menu and the assistant cannot disagree about what a change
/// does, the reference-course gate is the tool's own, and the menu's own
/// differences (a copy before every change, named for the menu; pages named
/// by folder) are the only ones.
@MainActor
final class SectionVerbsTests: XCTestCase {

    // MARK: - Set up and tear down

    override func tearDown() async throws {
        SectionMenuActivity.reset()
        SectionSchedulePrompt.shared.stopAsking()
        try await super.tearDown()
    }

    // MARK: - The same code

    /// Publishing a page from the menu leaves the page byte for byte as the
    /// assistant's publish does — and so does hiding it again.
    func testTheMenuWritesWhatTheAssistantWrites() async throws {
        let assistant = try AssistFixture.makeRunner(surface: .local)
        let menu = try AssistFixture.makeRunner(surface: .menu)
        defer {
            try? FileManager.default.removeItem(at: assistant.root)
            try? FileManager.default.removeItem(at: menu.root)
        }
        for made in [assistant, menu] {
            try AssistFixture.write(page: "Unit 1, Day 1", publish: "false", body: "One links [[Notes]].", in: made.course)
            try "---\ntitle: Notes\npublish: false\n---\nNotes.\n".write(
                to: made.course.directoryURL.appendingPathComponent("Concepts/Notes.md"), atomically: true, encoding: .utf8
            )
        }
        // The assistant names a page by its title, as a teacher types it; the
        // menu names it by its folder as well (the plan review's finding 3).
        let said: AssistToolOutcome = await assistant.runner.run(call: SectionVerbs.call(
            "publish_pages", ["course": "ICS3U", "section": 1, "pages": "Unit 1, Day 1"]
        ))
        let done: AssistToolOutcome = await menu.runner.run(call: SectionVerbs.publishPages(
            course: "ICS3U", section: 1, names: ["section1/All Classes/Unit 1, Day 1"], planning: false
        ))
        XCTAssertEqual(said.summary, done.summary)
        XCTAssertEqual(
            try SectionVerbsTests.pages(in: assistant.course), try SectionVerbsTests.pages(in: menu.course),
            "the menu's publish wrote something the assistant's would not"
        )
        let hiddenByTheAssistant: AssistToolOutcome = await assistant.runner.run(call: SectionVerbs.call(
            "unpublish_pages", ["course": "ICS3U", "section": 1, "pages": "Unit 1, Day 1"]
        ))
        let hiddenByTheMenu: AssistToolOutcome = await menu.runner.run(call: SectionVerbs.hidePages(
            course: "ICS3U", section: 1, names: ["section1/All Classes/Unit 1, Day 1"], planning: false
        ))
        XCTAssertEqual(hiddenByTheAssistant.summary, hiddenByTheMenu.summary)
        XCTAssertEqual(try SectionVerbsTests.pages(in: assistant.course), try SectionVerbsTests.pages(in: menu.course))
    }

    /// Two pages share a file name — every shipped course has five to nine
    /// `_DUPLICATE ME` pages — and one has a semicolon in its name. By title
    /// alone the first is refused as ambiguous and the second is split in
    /// two; by folder, as the menu sends them, each publishes exactly the
    /// page ticked.
    func testPagesAreNamedByTheirFolder() async throws {
        let made = try AssistFixture.makeRunner(surface: .menu)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        let classes: URL = ClassPages.folderURL(forSection: 1, in: made.course)
        let concepts: URL = made.course.directoryURL.appendingPathComponent("Concepts")
        for folder in [classes, concepts] {
            try "---\ntitle: _DUPLICATE ME\npublish: false\n---\nCopy me.\n".write(
                to: folder.appendingPathComponent("_DUPLICATE ME.md"), atomically: true, encoding: .utf8
            )
        }
        try "---\ntitle: Q&A; review\npublish: false\n---\nQuestions.\n".write(
            to: concepts.appendingPathComponent("Q&A; review.md"), atomically: true, encoding: .utf8
        )

        let byTitle: AssistToolOutcome = await made.runner.run(call: SectionVerbs.call(
            "publish_pages", ["course": "ICS3U", "section": 1, "pages": "_DUPLICATE ME"]
        ))
        // Concepts is shared by every section, so a publish there writes
        // the section's own key (file-formats.json → pageVisibility).
        XCTAssertFalse(try String(contentsOf: concepts.appendingPathComponent("_DUPLICATE ME.md"), encoding: .utf8)
            .contains("publishForSection1"), "a bare title fits two pages and must not publish either: \(byTitle.summary)")

        let rows: [SectionVerbSheetModel.PageRow] = SectionVerbSheetModel.rows(
            publishing: true, course: made.course, sectionNumber: 1, workspaceURL: made.root
        )
        var names: [String] = []
        for row in rows where row.title == "_DUPLICATE ME" && row.folder == "Concepts" {
            names.append(row.name)
        }
        for row in rows where row.title == "Q&A; review" {
            names.append(row.name)
        }
        XCTAssertEqual(names, ["Concepts/_DUPLICATE ME", "Concepts/Q&A; review"])
        let byFolder: AssistToolOutcome = await made.runner.run(call: SectionVerbs.publishPages(
            course: "ICS3U", section: 1, names: names, planning: false
        ))
        XCTAssertTrue(try String(contentsOf: concepts.appendingPathComponent("_DUPLICATE ME.md"), encoding: .utf8)
            .contains("publishForSection1: true"), byFolder.summary)
        XCTAssertTrue(try String(contentsOf: concepts.appendingPathComponent("Q&A; review.md"), encoding: .utf8)
            .contains("publishForSection1: true"), byFolder.summary)
        XCTAssertTrue(try String(contentsOf: classes.appendingPathComponent("_DUPLICATE ME.md"), encoding: .utf8)
            .contains("publish: false"), "the class folder's copy was not ticked")
    }

    // MARK: - The menu's own differences

    /// A copy of the course before EVERY change, named for the menu
    /// (`_menu-section1`), never for the assistant — and listed as the menu's.
    func testEveryChangeFromTheMenuSavesItsOwnCopy() async throws {
        let made = try AssistFixture.makeRunner(surface: .menu)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "false", body: "One.", in: made.course)
        try AssistFixture.write(page: "Unit 1, Day 2", publish: "false", date: "2026-09-09", body: "Two.", in: made.course)
        _ = await made.runner.run(call: SectionVerbs.publishPages(
            course: "ICS3U", section: 1, names: ["section1/All Classes/Unit 1, Day 1"], planning: false
        ))
        // No wait between them: two copies in one second take distinct names
        // (`CourseArchiver.unusedBackupName`), never one zip updated twice.
        _ = await made.runner.run(call: SectionVerbs.publishPages(
            course: "ICS3U", section: 1, names: ["section1/All Classes/Unit 1, Day 2"], planning: false
        ))
        let backups: URL = made.root.appendingPathComponent("courses/_backups/ICS3U")
        var menuCopies: [String] = []
        for name in try FileManager.default.contentsOfDirectory(atPath: backups.path).sorted() {
            XCTAssertFalse(name.contains("_assistant-section"), "the menu's copy is named for the assistant: \(name)")
            // A small backup carries `_shared-media` on disk; the name it is
            // listed by is the one that says which menu made it.
            let shownName: String = BackupItem.nameAsShown(name)
            if shownName.hasSuffix("_menu-section1.zip") {
                menuCopies.append(name)
                let item: BackupItem? = BackupItem.from(fileURL: backups.appendingPathComponent(name), courseCode: "ICS3U")
                XCTAssertEqual(item?.maker, .menu(sectionNumber: 1, inMenu: .section))
                XCTAssertFalse(item?.subtitle(noun: .class).contains("assistant") ?? true)
            }
        }
        XCTAssertEqual(menuCopies.count, 2, "one copy per change: \(menuCopies)")
    }

    /// Undo Last Change takes back the last change made from the menu, and
    /// says which section it was in.
    func testUndoTakesBackTheMenusLastChange() async throws {
        let made = try AssistFixture.makeRunner(surface: .menu)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        let verbs: SectionVerbs = SectionVerbs(
            folderPath: made.root.path, siteWork: StubSiteWork(),
            today: { return CalendarDay(year: 2026, month: 9, day: 8)! }
        )
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "false", body: "One.", in: made.course)
        let before: [String: String] = try SectionVerbsTests.pages(in: made.course)
        XCTAssertFalse(verbs.lastChangeIsIn(courseCode: "ICS3U", sectionNumber: 1))
        _ = await verbs.perform(
            SectionVerbs.publishPages(course: "ICS3U", section: 1, names: ["section1/All Classes/Unit 1, Day 1"], planning: false),
            item: .publishPages, courseCode: "ICS3U", sectionNumber: 1, counts: "1 page ticked"
        )
        XCTAssertTrue(verbs.lastChangeIsIn(courseCode: "ICS3U", sectionNumber: 1))
        XCTAssertNotEqual(try SectionVerbsTests.pages(in: made.course), before)
        let undone: AssistToolOutcome = await verbs.perform(
            SectionVerbs.undoLastChange(), item: .undoLastChange, courseCode: "ICS3U", sectionNumber: 1
        )
        XCTAssertTrue(undone.summary.hasPrefix("Undone."), undone.summary)
        XCTAssertEqual(try SectionVerbsTests.pages(in: made.course), before)
        XCTAssertFalse(verbs.lastChangeIsIn(courseCode: "ICS3U", sectionNumber: 1))
    }

    /// #528: Section ▸ Rebuild Preview, enabled only while a preview runs,
    /// stops the SERVING preview, waits for the stop, and starts it again —
    /// the menu's runner reaches the same `bringThePreviewUpToDate` as the
    /// assistant, with no branch of its own. A GUARD: it passes on dev too
    /// (the mac never had Windows' defect); it exists so a menu-only shortcut
    /// cannot make the item a no-op unnoticed.
    func testRebuildPreviewFromTheMenuRestartsAServingPreview() async throws {
        let made = try AssistFixture.makeRunner(surface: .menu)
        let previousTrail: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: made.root.appendingPathComponent("trail"))
        defer {
            ActivityTrail.store = previousTrail
            FakePreview.shared.forget()
            SectionWindowControllers.shared.forgetAll()
            try? FileManager.default.removeItem(at: made.root)
        }
        FakePreview.shared.register(folderPath: made.root.path, courseCode: "ICS3U", sectionNumber: 1, running: true)
        let verbs: SectionVerbs = SectionVerbs(
            folderPath: made.root.path, siteWork: StubSiteWork(),
            today: { return CalendarDay(year: 2026, month: 9, day: 8)! }
        )
        let outcome: AssistToolOutcome = await verbs.perform(
            SectionVerbs.rebuildPreview(course: "ICS3U", section: 1),
            item: .rebuildPreview, courseCode: "ICS3U", sectionNumber: 1
        )
        XCTAssertEqual(FakePreview.shared.events, ["stop-begins", "stop-ends", "start"],
                       "a serving preview must be stopped, waited for, and started again")
        XCTAssertEqual(outcome.summary, AssistWording.previewIsRebuilding(course: "ICS3U", section: "1"))
        XCTAssertTrue(
            ActivityTrail.store.activityText(includingPrompts: false)
                .contains(SectionVerbs.ranLine(.rebuildPreview, ending: "rebuilt", counts: "", noun: .class)),
            ActivityTrail.store.activityText(includingPrompts: false)
        )
    }

    // MARK: - The gate

    /// A course kept for reference: every writing call from the menu is
    /// refused by the tool's own gate, and nothing is written. (A guard that
    /// passes on the old code too — the gate is the runner's, and the menu
    /// reaching it at all is the point.)
    func testTheReferenceGateIsTheTools() async throws {
        let made = try AssistFixture.makeRunner(surface: .menu)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        try SectionVerbsTests.layOutClassesWithDates(in: made.course)
        let configURL: URL = made.course.directoryURL.appendingPathComponent("course_config.json")
        var config: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: configURL)) as? [String: Any]
        )
        config["kept_for_reference"] = true
        try JSONSerialization.data(withJSONObject: config).write(to: configURL)
        let before: [String: String] = try SectionVerbsTests.pages(in: made.course)
        let calls: [AssistToolCall] = [
            SectionVerbs.publishPages(course: "ICS3U", section: 1, names: ["section1/All Classes/Unit 1, Day 2"], planning: false),
            SectionVerbs.hidePages(course: "ICS3U", section: 1, names: ["section1/All Classes/Unit 1, Day 1"], planning: false),
            SectionVerbs.publishClass(course: "ICS3U", section: 1, on: CalendarDay(year: 2026, month: 9, day: 9)!, planning: false),
            SectionVerbs.addNextClass(course: "ICS3U", section: 1),
            SectionVerbs.reDateClasses(course: "ICS3U", section: 1, planning: false),
            SectionVerbs.makeRoom(course: "ICS3U", section: 1, unit: 1, atDay: 2, howMany: 1, planning: false),
        ]
        for call in calls {
            let outcome: AssistToolOutcome = await made.runner.run(call: call)
            XCTAssertEqual(
                outcome.summary, AssistToolRefusal.keptForReference("ICS3U").message, call.function.name
            )
        }
        XCTAssertEqual(try SectionVerbsTests.pages(in: made.course), before, "something was written to a course kept for reference")
    }

    /// While the menu is changing a section, the in-app assistant's change to
    /// the same section is refused before anything is written — the menu's
    /// own claim, never the assistant window's hold (#242).
    func testTheMenusClaimHoldsTheAssistantBack() async throws {
        let made = try AssistFixture.makeRunner(surface: .local)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "false", body: "One.", in: made.course)
        let before: [String: String] = try SectionVerbsTests.pages(in: made.course)
        SectionMenuActivity.begin(folderPath: made.root.path, courseCode: "ICS3U", sectionNumber: 1)
        let refused: AssistToolOutcome = await made.runner.run(call: SectionVerbs.call(
            "publish_pages", ["course": "ICS3U", "section": 1, "pages": "Unit 1, Day 1"]
        ))
        XCTAssertEqual(refused.summary, AssistWording.sectionIsChangingFromTheMenu(course: "ICS3U", section: "1", noun: .class))
        XCTAssertEqual(try SectionVerbsTests.pages(in: made.course), before)
        XCTAssertNil(AssistActivity.store.heldBackups, "the menu's claim took the assistant window's hold")
        SectionMenuActivity.end(folderPath: made.root.path, courseCode: "ICS3U", sectionNumber: 1)
        let allowed: AssistToolOutcome = await made.runner.run(call: SectionVerbs.call(
            "publish_pages", ["course": "ICS3U", "section": 1, "pages": "Unit 1, Day 1"]
        ))
        XCTAssertNotEqual(allowed.summary, refused.summary)
    }

    // MARK: - #475 at the other doors

    /// Publish Class for a Date… names the day, so the class it publishes is
    /// recorded as kept: the next Deploy does not undo it.
    func testAClassPublishedByItsDateIsKept() async throws {
        let made = try AssistFixture.makeRunner(surface: .menu)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        try AssistFixture.write(page: "Unit 2, Day 4", publish: "false", date: "2026-09-09", body: "Next.", in: made.course)
        try AssistFixture.write(page: "Unit 2, Day 5", publish: "false", date: "2026-09-11", body: "Later.", in: made.course)
        let today: CalendarDay = CalendarDay(year: 2026, month: 9, day: 8)!
        _ = await made.runner.run(call: SectionVerbs.publishClass(
            course: "ICS3U", section: 1, on: CalendarDay(year: 2026, month: 9, day: 11)!, planning: false
        ))
        XCTAssertTrue(try String(contentsOf: AssistFixture.pageURL(of: "Unit 2, Day 5", in: made.course), encoding: .utf8)
            .contains("publish: true"))
        XCTAssertEqual(ClassesDatedLater.flagged(forSection: 1, in: made.course, today: today), [], "the class just published by its date would be asked about")
        let kept: ClassesDatedLater.KeptRecord? = ClassesDatedLater.KeptRecord.read(courseDirectory: made.course.directoryURL, section: 1)
        XCTAssertEqual(kept?.kept, [ClassesDatedLater.Kept(place: "section1/All Classes/Unit 2, Day 5", date: "2026-09-11")])

        // Tomorrow's class leaves no record: it would never be asked about.
        _ = await made.runner.run(call: SectionVerbs.publishClass(
            course: "ICS3U", section: 1, on: CalendarDay(year: 2026, month: 9, day: 9)!, planning: false
        ))
        XCTAssertEqual(
            ClassesDatedLater.KeptRecord.read(courseDirectory: made.course.directoryURL, section: 1)?.kept.count, 1
        )
    }

    /// The in-app assistant with no window showing the section is told, in
    /// the teacher's words, and nothing is stopped or deployed; a class kept
    /// at its date lets the deploy through.
    func testTheAssistantWithNoWindowIsHeldBackUntilItIsAnswered() async throws {
        let made = try AssistFixture.makeRunner(surface: .local)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        try AssistFixture.write(page: "Unit 2, Day 3", publish: "true", date: "2026-09-08", body: "Today.", in: made.course)
        try AssistFixture.write(page: "Unit 2, Day 4", publish: "true", date: "2026-09-09", body: "Next.", in: made.course)
        try AssistFixture.write(page: "Unit 2, Day 5", publish: "true", date: "2026-09-11", body: "Later.", in: made.course)
        let held: AssistToolOutcome = await made.runner.run(call: SectionVerbs.call(
            "deploy_section", ["course": "ICS3U", "section": 1]
        ))
        XCTAssertEqual(held.summary, AssistWording.deployHasClassesDatedLaterAndNoWindow(
            course: "ICS3U", section: "1", pages: "“Unit 2, Day 5”", count: 1
        ))
        XCTAssertEqual(made.siteWork.deploys, 0)
        let today: CalendarDay = CalendarDay(year: 2026, month: 9, day: 8)!
        ClassesDatedLater.keep(ClassesDatedLater.flagged(forSection: 1, in: made.course, today: today), forSection: 1, in: made.course)
        _ = await made.runner.run(call: SectionVerbs.call("deploy_section", ["course": "ICS3U", "section": 1]))
        XCTAssertEqual(made.siteWork.deploys, 1, "kept at its date, the class no longer holds the deploy back")
    }

    // MARK: - Helpers

    /// Every page of the course, by path, with its text.
    static func pages(in course: Course) throws -> [String: String] {
        var found: [String: String] = [:]
        let enumerator: FileManager.DirectoryEnumerator? = FileManager.default.enumerator(
            at: course.directoryURL, includingPropertiesForKeys: nil, options: [.skipsHiddenFiles]
        )
        while let entry = enumerator?.nextObject() as? URL {
            if entry.pathExtension == "md" {
                found[entry.path.replacingOccurrences(of: course.directoryURL.path, with: "")] =
                    try String(contentsOf: entry, encoding: .utf8)
            }
        }
        return found
    }

    /// Unit 1, Days 1 to 3, and class dates from 2026-09-08.
    static func layOutClassesWithDates(in course: Course) throws {
        try MenuVoiceTests.layOutAUnitWithDates(in: course)
    }
}

/// The fixes round of batch B (#457, #475): the director's rulings on the
/// implementation review.
@MainActor
final class SectionVerbsFixesTests: XCTestCase {

    // MARK: - Tests

    /// #694, Russell's ruling 1: a ticked box always means INCLUDED. Every
    /// class starts ticked, the default button is Deploy Ticked, and Return
    /// keeps every one at its date — so the next question about the same
    /// section asks nothing (what Keep All did until #694). MUST FAIL on the
    /// old polarity, where every class started ticked to HIDE.
    func testEveryClassStartsTickedAndReturnDeploysThemAll() async throws {
        let made = try AssistFixture.makeRunner(surface: .menu)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        try SectionVerbsFixesTests.writeTwoClassesDatedLater(in: made.course)
        let today: CalendarDay = CalendarDay(year: 2026, month: 9, day: 8)!
        let flagged: [ClassesDatedLater.Flagged] = ClassesDatedLater.flagged(forSection: 1, in: made.course, today: today)
        XCTAssertEqual(flagged.count, 2)
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: .laterClassesAtDeploy, course: made.course, sectionNumber: 1, title: "", item: nil
        )
        model.ask(about: flagged, nextDay: CalendarDay(year: 2026, month: 9, day: 9))
        XCTAssertEqual(model.laterHidden, [], "Return hides nothing: every class starts ticked to go out")
        XCTAssertEqual(model.laterKept.count, 2, "every class is kept, and deployed")
        XCTAssertEqual(model.defaultButtonTitle, AssistWording.deployTickedButton)
        // What Return records (answerAtDeploy keeps `laterKept`).
        ClassesDatedLater.keep(model.laterKept, forSection: 1, in: made.course)
        XCTAssertEqual(
            ClassesDatedLater.flagged(forSection: 1, in: made.course, today: today), [],
            "asked again after Return kept them all"
        )
    }

    /// #694, Russell's ruling 2: the class the teacher UNticks is the one
    /// hidden (through `unpublish_pages`, in `answerAtDeploy`), and the
    /// ticked one is kept. MUST FAIL on the old polarity.
    func testAnUntickedClassIsHiddenAndTheTickedOnesKept() async throws {
        let made = try AssistFixture.makeRunner(surface: .menu)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        try SectionVerbsFixesTests.writeTwoClassesDatedLater(in: made.course)
        let today: CalendarDay = CalendarDay(year: 2026, month: 9, day: 8)!
        let flagged: [ClassesDatedLater.Flagged] = ClassesDatedLater.flagged(forSection: 1, in: made.course, today: today)
        XCTAssertEqual(flagged.count, 2)
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: .laterClassesAtDeploy, course: made.course, sectionNumber: 1, title: "", item: nil
        )
        model.ask(about: flagged, nextDay: CalendarDay(year: 2026, month: 9, day: 9))
        let unticked: ClassesDatedLater.Flagged = flagged[0]
        model.laterBinding(for: unticked).wrappedValue = false
        var hiddenPlaces: [String] = []
        for page in model.laterHidden {
            hiddenPlaces.append(page.place)
        }
        var keptPlaces: [String] = []
        for page in model.laterKept {
            keptPlaces.append(page.place)
        }
        XCTAssertEqual(hiddenPlaces, [unticked.place], "the unticked class is the one hidden")
        XCTAssertEqual(keptPlaces, [flagged[1].place], "the ticked class is the one kept and deployed")
        XCTAssertEqual(model.defaultButtonTitle, AssistWording.deployTickedButton, "a fixed label, whatever is ticked")
    }

    /// #694: no second button. Keep All and Deploy would only repeat Return
    /// now that every class starts ticked, so the sheet has Cancel and the
    /// default alone. MUST FAIL with Keep All's closure or function back.
    func testThereIsNoSecondButton() throws {
        let sheet: String = try DeployAsksAboutLaterClassesTests.source(
            "mac-app/QuartzTeachers/Views/Section/SectionVerbSheet.swift"
        )
        XCTAssertFalse(sheet.contains("keepAll"), "the sheet carries no Keep All")
        let verbs: String = try DeployAsksAboutLaterClassesTests.source(
            "mac-app/QuartzTeachers/Views/Section/SectionDetailVerbs.swift"
        )
        XCTAssertFalse(verbs.contains("func keepAllAtDeploy("), "the window has no Keep All answer")
    }

    /// Finding 2: a class published from the links checklist is kept at its
    /// date, so the next Deploy does not offer to hide it again.
    func testAClassPublishedFromTheLinksChecklistIsKept() async throws {
        let made = try AssistFixture.makeRunner(surface: .local)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        try AssistFixture.write(page: "Unit 2, Day 4", publish: "true", date: "2026-09-09", body: "Next.", in: made.course)
        try AssistFixture.write(page: "Unit 2, Day 5", publish: "true", date: "2026-09-11", body: "Later.", in: made.course)
        let today: CalendarDay = CalendarDay(year: 2026, month: 9, day: 8)!
        XCTAssertEqual(ClassesDatedLater.flagged(forSection: 1, in: made.course, today: today).count, 1)
        LinksChecklistPublisher.keepTheLaterClassesItPublished(
            [LinksChecklistPublisher.place(of: AssistFixture.pageURL(of: "Unit 2, Day 5", in: made.course), in: made.course)],
            course: made.course, sectionNumber: 1, today: today
        )
        XCTAssertEqual(ClassesDatedLater.flagged(forSection: 1, in: made.course, today: today), [])
        let publisher: String = try DeployAsksAboutLaterClassesTests.body(
            of: "    static func publish(", in: try DeployAsksAboutLaterClassesTests.source(
                "mac-app/QuartzTeachers/Models/LinksChecklist/LinksChecklistPublisher.swift"
            )
        )
        XCTAssertTrue(
            publisher.contains("keepTheLaterClassesItPublished(\n                outcome.publishedPlaces"),
            "Publish in the links checklist keeps what it published"
        )
    }

    /// Note 4: an answer that arrives while something else is up waits for
    /// it, and is shown when it goes — never dropped.
    func testAnAnswerIsNeverDropped() throws {
        XCTAssertEqual(SectionDetailView.whereAnAnswerGoes(ownSheetIsUp: true, somethingIsUp: true), .intoItsOwnSheet)
        XCTAssertEqual(SectionDetailView.whereAnAnswerGoes(ownSheetIsUp: false, somethingIsUp: true), .whenTheWindowIsFree)
        XCTAssertEqual(SectionDetailView.whereAnAnswerGoes(ownSheetIsUp: false, somethingIsUp: false), .now)
        let verbs: String = DeployAsksAboutLaterClassesTests.codeOnly(try DeployAsksAboutLaterClassesTests.source(
            "mac-app/QuartzTeachers/Views/Section/SectionDetailVerbs.swift"
        ))
        let run: String = try DeployAsksAboutLaterClassesTests.body(of: "    func runAtOnce(", in: verbs)
        XCTAssertFalse(run.contains("NSSound.beep()"), "an answer is never dropped with a beep")
        XCTAssertTrue(run.contains("pendingVerbResult = model"))
        let view: String = DeployAsksAboutLaterClassesTests.codeOnly(try DeployAsksAboutLaterClassesTests.source(
            "mac-app/QuartzTeachers/Views/Section/SectionDetailView.swift"
        ))
        // Shown when each thing that can be up has gone: the health alert,
        // the preview alert, the links checklist, the deploy refusal, and the
        // Section menu's own sheet.
        XCTAssertGreaterThanOrEqual(view.components(separatedBy: "showAVerbResultIfWaiting()").count - 1, 4)
        XCTAssertTrue(verbs.contains("showAnythingWaiting()\n        showAVerbResultIfWaiting()"))
    }

    /// Note 7: a context-menu request whose row is no longer selected is
    /// dropped, never run the next time the section is shown.
    func testARequestNotTakenIsDropped() throws {
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.selection = SidebarSelection.section("ICS3U", 1)
        workspace.sectionVerbRequest = SectionVerbRequest(item: .addClass, courseCode: "ICS3U", sectionNumber: 1)
        workspace.selection = SidebarSelection.section("ICS3U", 1)
        XCTAssertNotNil(workspace.sectionVerbRequest, "the same row: still waiting for its window")
        workspace.selection = SidebarSelection.section("ICS3U", 2)
        XCTAssertNil(workspace.sectionVerbRequest, "the row was left: the request is dropped")
        workspace.sectionVerbRequest = SectionVerbRequest(item: .publishPages, courseCode: "ICS3U", sectionNumber: 2)
        workspace.selection = nil
        XCTAssertNil(workspace.sectionVerbRequest)
    }

    /// Note 5: two copies in one second take distinct names, and the second
    /// is read as the same moment and the same maker.
    func testTwoCopiesInOneSecondDoNotShareAName() throws {
        let folder: URL = FileManager.default.temporaryDirectory.appendingPathComponent("names-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        defer {
            try? FileManager.default.removeItem(at: folder)
        }
        let first: String = CourseArchiver.unusedBackupName(
            code: "ICS3U", stamp: "2026-08-11_221530", suffix: "_menu-section1", inFolder: folder.path
        )
        XCTAssertEqual(first, "ICS3U_backup_2026-08-11_221530_menu-section1.zip")
        try Data().write(to: folder.appendingPathComponent(first))
        let second: String = CourseArchiver.unusedBackupName(
            code: "ICS3U", stamp: "2026-08-11_221530", suffix: "_menu-section1", inFolder: folder.path
        )
        XCTAssertEqual(second, "ICS3U_backup_2026-08-11_221530-2_menu-section1.zip")
        let read: BackupItem? = BackupItem.from(fileURL: folder.appendingPathComponent(second), courseCode: "ICS3U")
        XCTAssertEqual(read?.maker, .menu(sectionNumber: 1, inMenu: .section))
        XCTAssertEqual(
            read?.backedUpAt,
            BackupItem.from(fileURL: folder.appendingPathComponent(first), courseCode: "ICS3U")?.backedUpAt
        )
    }

    /// Note 6: Make Room's pages left undone are said in the menu's voice.
    func testMakeRoomsLeftUndoneHasTheMenusVoice() {
        let outcome: ClassChangeOutcome = ClassChangeOutcome(
            message: "x", leftUndoneFromTheMenu: AssistWording.pagesAChangeCouldNotFinishFromTheMenu("“Unit 1, Day 3”", count: 1)
        )
        XCTAssertFalse(MenuVoiceTests.speaksAsAConversation(outcome.leftUndoneFromTheMenu))
        XCTAssertTrue(MenuVoiceTests.speaksAsAConversation(
            AssistWording.pagesAChangeCouldNotFinish("“Unit 1, Day 3”", count: 1)
        ))
    }

    // MARK: - Helpers

    /// Today, the next class day, and two classes after it (the 11th and the
    /// 14th) that are flagged.
    static func writeTwoClassesDatedLater(in course: Course) throws {
        try AssistFixture.write(page: "Unit 2, Day 3", publish: "true", date: "2026-09-08", body: "Today.", in: course)
        try AssistFixture.write(page: "Unit 2, Day 4", publish: "true", date: "2026-09-09", body: "Next.", in: course)
        try AssistFixture.write(page: "Unit 2, Day 5", publish: "true", date: "2026-09-11", body: "Later.", in: course)
        try AssistFixture.write(page: "Unit 2, Day 6", publish: "true", date: "2026-09-14", body: "Later still.", in: course)
    }
}

/// #531: how the Section menu's "ran from a menu" line ENDS. "Carried out"
/// when the runner wrote something — the undo list moved, or it wrote files
/// with no new undo entry (`AssistToolRunner.writesWithNoNewUndoEntry`) —
/// and "changed nothing" only when it wrote nothing. Until #531 the depth
/// alone decided, so Make Room, a partial undo and a publish that stopped
/// part way were all written as "changed nothing". Endings are built with
/// `SectionVerbs.ranLine`, never typed.
@MainActor
final class SectionVerbsEndingTests: XCTestCase {

    // MARK: - Stored properties

    private var root: URL?

    private var lockedFolder: URL?

    private var previousTrail: ProblemReportStore = ActivityTrail.store

    // MARK: - Set up and tear down

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
    }

    override func tearDown() async throws {
        if let lockedFolder {
            try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: lockedFolder.path)
        }
        lockedFolder = nil
        ActivityTrail.store = previousTrail
        SectionMenuActivity.reset()
        SectionSchedulePrompt.shared.stopAsking()
        if let root {
            try? FileManager.default.removeItem(at: root)
        }
        root = nil
        try await super.tearDown()
    }

    // MARK: - Helpers

    private func makeVerbs() throws -> (made: AssistFixture.Made, verbs: SectionVerbs) {
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: .menu)
        root = made.root
        ActivityTrail.store = ProblemReportStore(folderURL: made.root.appendingPathComponent("trail"))
        let verbs: SectionVerbs = SectionVerbs(
            folderPath: made.root.path, siteWork: StubSiteWork(),
            today: { return CalendarDay(year: 2026, month: 9, day: 8)! }
        )
        return (made, verbs)
    }

    /// The last "ran from a menu" line on the trail: from the Section menu
    /// or, since #990, the Classes menu.
    private func lastMenuLine() -> String {
        var found: String = ""
        for line in ActivityTrail.store.activityText(includingPrompts: false).components(separatedBy: "\n") {
            if line.contains("Section ▸ ") || line.contains("Classes ▸ ") {
                found = line
            }
        }
        return found
    }

    private func publish(_ names: [String], with verbs: SectionVerbs) async -> AssistToolOutcome {
        return await verbs.perform(
            SectionVerbs.publishPages(course: "ICS3U", section: 1, names: names, planning: false),
            item: .publishPages, courseCode: "ICS3U", sectionNumber: 1
        )
    }

    /// A class page that links a course-level page, so a publish writes
    /// `Concepts/Notes.md` first (paths are written in sorted order) and then
    /// meets the class folder, which is made unwritable.
    private func layOutAPublishThatStopsAfterAWrite(in made: AssistFixture.Made) throws {
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "false", body: "One links [[Notes]].", in: made.course)
        try "---\ntitle: Notes\npublish: false\n---\nNotes.\n".write(
            to: made.course.directoryURL.appendingPathComponent("Concepts/Notes.md"), atomically: true, encoding: .utf8
        )
        let folder: URL = ClassPages.folderURL(forSection: 1, in: made.course)
        try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: folder.path)
        lockedFolder = folder
    }

    // MARK: - Tests

    /// #990 (Russell's ruling "name the real menu"): Make Room for Classes…
    /// is in the Classes menu, so the copy saved before it is named
    /// `_classes-section1`, listed as the Classes menu's, and its trail line
    /// says so; a Section item's copy keeps `_menu-section1`. MUST FAIL with
    /// `SectionVerbs.perform` not telling the runner the menu (proved by
    /// taking the line that sets `menuMakingTheChange` out).
    func testACopyBeforeAClassesItemIsNamedForTheClassesMenu() async throws {
        let (made, verbs) = try makeVerbs()
        try MenuVoiceTests.layOutAUnitWithDates(in: made.course)
        _ = await verbs.perform(
            SectionVerbs.makeRoom(course: "ICS3U", section: 1, unit: 1, atDay: 2, howMany: 1, planning: false),
            item: .makeRoomForClasses, courseCode: "ICS3U", sectionNumber: 1
        )
        let backups: URL = made.root.appendingPathComponent("courses/_backups/ICS3U")
        var classesCopies: [String] = []
        for name in try FileManager.default.contentsOfDirectory(atPath: backups.path).sorted() {
            // A small backup carries `_shared-media` on disk; the name it is
            // listed by is the one that says which menu made it.
            let shownName: String = BackupItem.nameAsShown(name)
            XCTAssertFalse(shownName.hasSuffix("_menu-section1.zip"), "a Classes item's copy named for Section: \(name)")
            if shownName.hasSuffix("_classes-section1.zip") {
                classesCopies.append(name)
                let item: BackupItem? = BackupItem.from(fileURL: backups.appendingPathComponent(name), courseCode: "ICS3U")
                XCTAssertEqual(item?.maker, .menu(sectionNumber: 1, inMenu: .classes))
                XCTAssertTrue(item?.subtitle(noun: .class).contains("the Classes menu") ?? false, item?.subtitle(noun: .class) ?? "")
            }
        }
        XCTAssertEqual(classesCopies.count, 1, "one Classes copy: \(classesCopies)")
        let trail: String = ActivityTrail.store.activityText(includingPrompts: false)
        XCTAssertTrue(trail.contains("the Classes menu backed up the course as "), trail)
        XCTAssertEqual(verbs.toolRunner.menuMakingTheChange, .section, "the menu is set for one call only")
    }

    /// Make Room records no undo entry, on purpose. MUST FAIL on the old
    /// `perform`, which wrote "changed nothing".
    func testMakeRoomFromTheMenuIsCarriedOut() async throws {
        let (made, verbs) = try makeVerbs()
        try MenuVoiceTests.layOutAUnitWithDates(in: made.course)
        let before: [String: String] = try SectionVerbsTests.pages(in: made.course)
        _ = await verbs.perform(
            SectionVerbs.makeRoom(course: "ICS3U", section: 1, unit: 1, atDay: 2, howMany: 1, planning: false),
            item: .makeRoomForClasses, courseCode: "ICS3U", sectionNumber: 1
        )
        XCTAssertNotEqual(try SectionVerbsTests.pages(in: made.course), before, "Make Room wrote nothing")
        XCTAssertTrue(
            lastMenuLine().hasSuffix(SectionVerbs.ranLine(.makeRoomForClasses, ending: "carried out", counts: "", noun: .class)),
            lastMenuLine()
        )
    }

    /// A Make Room whose every write failed — the class folder unwritable —
    /// returns without throwing (each failure is carried past and named) and
    /// wrote nothing, so the line says "changed nothing" (ruling L5: the
    /// signal is "wrote something", not "ran"). MUST FAIL on the first fix.
    func testMakeRoomThatWroteNothingChangedNothing() async throws {
        let (made, verbs) = try makeVerbs()
        try MenuVoiceTests.layOutAUnitWithDates(in: made.course)
        let folder: URL = ClassPages.folderURL(forSection: 1, in: made.course)
        try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: folder.path)
        lockedFolder = folder
        let before: [String: String] = try SectionVerbsTests.pages(in: made.course)
        _ = await verbs.perform(
            SectionVerbs.makeRoom(course: "ICS3U", section: 1, unit: 1, atDay: 2, howMany: 1, planning: false),
            item: .makeRoomForClasses, courseCode: "ICS3U", sectionNumber: 1
        )
        XCTAssertEqual(try SectionVerbsTests.pages(in: made.course), before, "something was written after all")
        XCTAssertTrue(
            lastMenuLine().hasSuffix(SectionVerbs.ranLine(.makeRoomForClasses, ending: "changed nothing", counts: "", noun: .class)),
            lastMenuLine()
        )
    }

    /// An undo that put one file back and left an edited one alone keeps
    /// its entry, so the depth does not move — and the line says only PART
    /// of the change went back (ruling L2), since Undo can be pressed again.
    /// MUST FAIL on the old `perform` ("changed nothing") and on the first
    /// fix ("took the last change back").
    func testAPartialUndoTookPartOfTheLastChangeBack() async throws {
        let (made, verbs) = try makeVerbs()
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "false", body: "One.", in: made.course)
        try AssistFixture.write(page: "Unit 1, Day 2", publish: "false", date: "2026-09-09", body: "Two.", in: made.course)
        _ = await publish(["section1/All Classes/Unit 1, Day 1", "section1/All Classes/Unit 1, Day 2"], with: verbs)
        let edited: URL = AssistFixture.pageURL(of: "Unit 1, Day 2", in: made.course)
        try (try String(contentsOf: edited, encoding: .utf8) + "\nEdited in Obsidian since.\n")
            .write(to: edited, atomically: true, encoding: .utf8)

        let undone: AssistToolOutcome = await verbs.perform(
            SectionVerbs.undoLastChange(), item: .undoLastChange, courseCode: "ICS3U", sectionNumber: 1
        )
        let template: String = AssistWording.undidPartlyFromTheMenu("\u{1}", leftAlone: 1)
        let partly: String = template.components(separatedBy: "\u{1}").last ?? template
        XCTAssertTrue(undone.summary.hasSuffix(partly), "not a partial undo: \(undone.summary)")
        XCTAssertTrue(
            lastMenuLine().hasSuffix(SectionVerbs.ranLine(.undoLastChange, ending: "took part of the last change back", counts: "", noun: .class)),
            lastMenuLine()
        )
    }

    /// #555: once the teacher has set the edited page back to what the
    /// change left, the SECOND press puts it back, finds the first page
    /// already back, and takes the change off the list — so the line ends
    /// "took the last change back", the list is empty, and a third press has
    /// nothing to undo. MUST FAIL on the code before #555, where the second
    /// press skipped the already-restored page as edited, kept the entry and
    /// ended "took part of the last change back".
    func testASecondUndoAfterThePageIsSetBackTakesTheChangeOff() async throws {
        let (made, verbs) = try makeVerbs()
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "false", body: "One.", in: made.course)
        try AssistFixture.write(page: "Unit 1, Day 2", publish: "false", date: "2026-09-09", body: "Two.", in: made.course)
        _ = await publish(["section1/All Classes/Unit 1, Day 1", "section1/All Classes/Unit 1, Day 2"], with: verbs)
        let edited: URL = AssistFixture.pageURL(of: "Unit 1, Day 2", in: made.course)
        let asTheChangeLeftIt: String = try String(contentsOf: edited, encoding: .utf8)
        try (asTheChangeLeftIt + "\nEdited in Obsidian since.\n").write(to: edited, atomically: true, encoding: .utf8)

        _ = await verbs.perform(
            SectionVerbs.undoLastChange(), item: .undoLastChange, courseCode: "ICS3U", sectionNumber: 1
        )
        XCTAssertEqual(verbs.toolRunner.changeCount, 1, "the partial undo should keep the change")

        try asTheChangeLeftIt.write(to: edited, atomically: true, encoding: .utf8)
        let second: AssistToolOutcome = await verbs.perform(
            SectionVerbs.undoLastChange(), item: .undoLastChange, courseCode: "ICS3U", sectionNumber: 1
        )
        let template: [String] = AssistWording.undidFromTheMenu("\u{1}").components(separatedBy: "\u{1}")
        XCTAssertTrue(
            second.summary.hasPrefix(template[0]) && second.summary.hasSuffix(template[template.count - 1]),
            "not a whole undo: \(second.summary)"
        )
        XCTAssertEqual(verbs.toolRunner.changeCount, 0, "the change is still on the list: \(second.summary)")
        XCTAssertTrue(
            lastMenuLine().hasSuffix(SectionVerbs.ranLine(.undoLastChange, ending: "took the last change back", counts: "", noun: .class)),
            lastMenuLine()
        )
        let page: String = try String(contentsOf: edited, encoding: .utf8)
        XCTAssertTrue(page.contains("publish: false"), "the second page was not put back: \(page)")

        let third: AssistToolOutcome = await verbs.perform(
            SectionVerbs.undoLastChange(), item: .undoLastChange, courseCode: "ICS3U", sectionNumber: 1
        )
        XCTAssertEqual(third.summary, AssistWording.nothingToUndoFromTheMenu(noun: .class))
    }

    /// #555, `undoFiles.presses` row 2 through the real runner: a repeat
    /// press while the page is STILL edited writes nothing new — the first
    /// page is already back, the edited one left alone — so it is answered
    /// with the existing couldNotUndo sentence, the change stays on the list,
    /// and the line ends "changed nothing". (Not a must-fail: the code before
    /// #555 gave the same answer here, for the wrong reason — it called the
    /// restored page edited too.)
    func testARepeatUndoWhileThePageIsStillEditedChangesNothing() async throws {
        let (made, verbs) = try makeVerbs()
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "false", body: "One.", in: made.course)
        try AssistFixture.write(page: "Unit 1, Day 2", publish: "false", date: "2026-09-09", body: "Two.", in: made.course)
        _ = await publish(["section1/All Classes/Unit 1, Day 1", "section1/All Classes/Unit 1, Day 2"], with: verbs)
        let edited: URL = AssistFixture.pageURL(of: "Unit 1, Day 2", in: made.course)
        try (try String(contentsOf: edited, encoding: .utf8) + "\nEdited in Obsidian since.\n")
            .write(to: edited, atomically: true, encoding: .utf8)

        _ = await verbs.perform(
            SectionVerbs.undoLastChange(), item: .undoLastChange, courseCode: "ICS3U", sectionNumber: 1
        )
        let second: AssistToolOutcome = await verbs.perform(
            SectionVerbs.undoLastChange(), item: .undoLastChange, courseCode: "ICS3U", sectionNumber: 1
        )
        let template: [String] = AssistWording.couldNotUndoFromTheMenu("\u{1}", leftAlone: 1)
            .components(separatedBy: "\u{1}")
        XCTAssertTrue(
            second.summary.hasPrefix(template[0]) && second.summary.contains(template[template.count - 1]),
            "not couldNotUndo: \(second.summary)"
        )
        XCTAssertEqual(verbs.toolRunner.changeCount, 1, "the change must stay on the list")
        XCTAssertTrue(
            lastMenuLine().hasSuffix(SectionVerbs.ranLine(.undoLastChange, ending: "changed nothing", counts: "", noun: .class)),
            lastMenuLine()
        )
    }

    /// A page list one of whose pages cannot be written (#412). Before U3
    /// of #899 the linked page was written first and the class then failed,
    /// so the change was carried out part way. Since U3 the pages are ONE
    /// step through the door, staged and swapped in together or not at all
    /// (`undo.rule.stagedThenSwapped`): nothing is written, the trail says
    /// "changed nothing", and the teacher is told "Nothing was changed: …"
    /// with the reason, which is true (the first review of U3a, MEDIUM 1:
    /// `publishStoppedPartWay`, "Only part of …", was said here and is
    /// false). MUST FAIL on the writes before U3, which left Notes
    /// published, and on U3a's first round, which said only part changed.
    func testAPublishThatCannotWriteEveryPageWritesNone() async throws {
        let (made, verbs) = try makeVerbs()
        try layOutAPublishThatStopsAfterAWrite(in: made)
        let outcome: AssistToolOutcome = await publish(["section1/All Classes/Unit 1, Day 1"], with: verbs)
        XCTAssertTrue(outcome.detail.hasPrefix("Nothing was changed: "), outcome.detail)
        let notes: String = try String(
            contentsOf: made.course.directoryURL.appendingPathComponent("Concepts/Notes.md"), encoding: .utf8
        )
        XCTAssertEqual(notes, "---\ntitle: Notes\npublish: false\n---\nNotes.\n", "a page was written part way")
        XCTAssertTrue(
            lastMenuLine().hasSuffix(SectionVerbs.ranLine(.publishPages, ending: "changed nothing", counts: "", noun: .class)),
            lastMenuLine()
        )
    }

    /// A whole unit one of whose pages cannot be written: since U3 the unit
    /// is one step, so nothing of it is written, the trail says "changed
    /// nothing" and the teacher is told "Nothing was changed: …". MUST FAIL
    /// on the writes before U3, and on U3a's first round, which said
    /// `publishStoppedPartWay` ("Only part of Unit 1 was changed").
    func testAWholeUnitThatCannotWriteEveryPageWritesNone() async throws {
        let (made, verbs) = try makeVerbs()
        try layOutAPublishThatStopsAfterAWrite(in: made)
        let notesBefore: String = try String(
            contentsOf: made.course.directoryURL.appendingPathComponent("Concepts/Notes.md"), encoding: .utf8
        )
        let outcome: AssistToolOutcome = await verbs.perform(
            SectionVerbs.call("publish_pages", ["course": "ICS3U", "section": 1, "pages": "Unit 1"]),
            item: .publishPages, courseCode: "ICS3U", sectionNumber: 1
        )
        XCTAssertTrue(outcome.detail.hasPrefix("Nothing was changed: "), outcome.detail)
        XCTAssertFalse(
            outcome.detail.hasPrefix(AssistWording.publishStoppedPartWay(what: "Unit 1", problem: "")), outcome.detail
        )
        XCTAssertEqual(
            try String(contentsOf: made.course.directoryURL.appendingPathComponent("Concepts/Notes.md"), encoding: .utf8),
            notesBefore, "a page of the unit was written part way"
        )
        XCTAssertTrue(
            lastMenuLine().hasSuffix(SectionVerbs.ranLine(.publishPages, ending: "changed nothing", counts: "", noun: .class)),
            lastMenuLine()
        )
    }

    /// Re-date Classes… with a page it uses that cannot be written (ruling
    /// M3). Before U3 the class was re-dated first and the reply said only
    /// part was changed, naming it. Since U3 the re-date is one step: the
    /// class keeps its date, the teacher is told nothing was changed and
    /// why, and the trail says "changed nothing". MUST FAIL on the writes
    /// before U3, on every count.
    func testAReDateThatCannotWriteEveryPageWritesNoneAndSaysSo() async throws {
        let (made, verbs) = try makeVerbs()
        let timetable: RememberTimetablePlan = try SectionTimetableStore.planRememberTimetable(
            dates: ["2026-09-08", "2026-09-10"], source: "typed in by hand", forSection: 1, in: made.course,
            today: try XCTUnwrap(CalendarDay(text: "2026-09-08"))
        )
        try SectionTimetableStore.applyRememberTimetable(timetable)
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "true", date: "2020-01-15",
                                body: "One links [[Notes]].", in: made.course)
        let concepts: URL = made.course.directoryURL.appendingPathComponent("Concepts")
        try "---\ntitle: Notes\npublish: true\ncreated: 2020-01-15T07:00:00.000-0400\n---\nNotes.\n".write(
            to: concepts.appendingPathComponent("Notes.md"), atomically: true, encoding: .utf8
        )
        try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: concepts.path)
        lockedFolder = concepts

        let outcome: AssistToolOutcome = await verbs.perform(
            SectionVerbs.reDateClasses(course: "ICS3U", section: 1, planning: false),
            item: .reDateClasses, courseCode: "ICS3U", sectionNumber: 1
        )
        let classText: String = try String(
            contentsOf: AssistFixture.pageURL(of: "Unit 1, Day 1", in: made.course), encoding: .utf8
        )
        XCTAssertTrue(classText.contains("2020-01-15"), "the class was re-dated part way: \(classText)")
        XCTAssertTrue(outcome.summary.hasPrefix("Nothing was changed: "), outcome.summary)
        XCTAssertTrue(outcome.summary.contains("Notes.md"), "the page in the way is not named: \(outcome.summary)")
        XCTAssertTrue(
            lastMenuLine().hasSuffix(SectionVerbs.ranLine(.reDateClasses, ending: "changed nothing", counts: "", noun: .class)),
            lastMenuLine()
        )
    }

    /// The other side, so the signal cannot pass by always claiming: a
    /// publish whose FIRST write failed wrote nothing, and says so.
    func testAPublishThatWroteNothingChangedNothing() async throws {
        let (made, verbs) = try makeVerbs()
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "false", body: "One.", in: made.course)
        let folder: URL = ClassPages.folderURL(forSection: 1, in: made.course)
        try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: folder.path)
        lockedFolder = folder
        let outcome: AssistToolOutcome = await publish(["section1/All Classes/Unit 1, Day 1"], with: verbs)
        XCTAssertTrue(outcome.detail.hasPrefix("Nothing was changed: "), outcome.detail)
        XCTAssertTrue(
            lastMenuLine().hasSuffix(SectionVerbs.ranLine(.publishPages, ending: "changed nothing", counts: "", noun: .class)),
            lastMenuLine()
        )
    }

    /// Windows' second case: the 21st change in a window's life. The mac's
    /// undo list has no cap (`AssistChangeHistory.record` appends), so this
    /// PASSES on the old code too — a GUARD, so a cap added later cannot
    /// turn every change after it into "changed nothing" unnoticed.
    func testTheTwentyFirstChangeIsCarriedOut() async throws {
        let (made, verbs) = try makeVerbs()
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "false", body: "One.", in: made.course)
        let page: [String] = ["section1/All Classes/Unit 1, Day 1"]
        for change in 1...21 {
            if change % 2 == 1 {
                _ = await publish(page, with: verbs)
            } else {
                _ = await verbs.perform(
                    SectionVerbs.hidePages(course: "ICS3U", section: 1, names: page, planning: false),
                    item: .hidePages, courseCode: "ICS3U", sectionNumber: 1
                )
            }
            XCTAssertTrue(lastMenuLine().contains("— carried out"), "change \(change): \(lastMenuLine())")
        }
        XCTAssertEqual(verbs.toolRunner.changeCount, 21)
    }
}
