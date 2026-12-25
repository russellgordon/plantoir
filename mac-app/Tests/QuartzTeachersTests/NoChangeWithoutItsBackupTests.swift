import XCTest
@testable import QuartzTeachers

/// A change that saves a backup first changes nothing when that backup could
/// not be made, and says so (rulings 223.2, 224.G4 and 224.2): Publish Pages,
/// Hide Pages, Re-date Classes, Make Room, Add Class, Duplicate, and an
/// assistant's curriculum mentions, Roll Over, How I Teach page and class dates. The endings are
/// `course-management.json` → `backups.stoppedByTheBackup.places`.
///
/// MUST FAIL with any of them going on, with the preview stopped first, with
/// another change's ending, and with a later change of one conversation
/// stopped though its backup exists.
@MainActor
final class NoChangeWithoutItsBackupTests: XCTestCase {

    // MARK: - Types

    /// One change: its place in the contract, its title as ruled, and the
    /// call that makes it.
    private struct Change {

        // MARK: - Stored properties

        let place: String
        let title: String
        let surface: AssistToolRunner.Surface
        let call: AssistToolCall
    }

    // MARK: - Stored properties

    private static let whatToDo: String =
        "Make sure your working folder is available and has free space, then try again."

    // MARK: - Set up

    override func setUp() async throws {
        useThrowawayTrail(prefix: "no-change-without-its-backup-trail")
    }

    override func tearDown() async throws {
        FakePreview.shared.forget()
    }

    // MARK: - Helpers

    /// Two hidden classes and one published, on days that are not the
    /// section's, with days to spare and one curriculum page.
    private func aSection(surface: AssistToolRunner.Surface) throws -> AssistFixture.Made {
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: surface, curriculumFolders: ["Curriculum"])
        try AssistFixture.keepScheduledPublishingInside(made.root, for: self)
        try DuplicateAsNextClassTests.rememberTimetable(
            ["2026-09-09", "2026-09-11", "2026-09-15", "2026-09-17", "2026-09-22", "2026-09-24"], in: made.course
        )
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "false", date: "2026-09-08", body: "One.", in: made.course)
        try AssistFixture.write(page: "Unit 1, Day 2", publish: "false", date: "2026-09-10", body: "Two.", in: made.course)
        try AssistFixture.write(page: "Unit 2, Day 1", publish: "true", date: "2026-09-14", body: "Three.", in: made.course)
        let curriculum: URL = made.course.directoryURL.appendingPathComponent("Curriculum")
        try FileManager.default.createDirectory(at: curriculum, withIntermediateDirectories: true)
        try "---\ntitle: A1.1\n---\n\nuse strategies to solve problems ^expectation\n".write(
            to: curriculum.appendingPathComponent("A1.1.md"), atomically: true, encoding: .utf8
        )
        // Curriculum connections go on an activity, never on a class page.
        try "---\ntitle: Loops\npublishForSection1: true\n---\n\nA loop repeats work.\n".write(
            to: made.course.directoryURL.appendingPathComponent("Concepts/Loops.md"), atomically: true, encoding: .utf8
        )
        return made
    }

    private static func toolCall(_ name: String, _ arguments: [String: Any]) -> AssistToolCall {
        var full: [String: Any] = ["course": "ICS3U", "section": 1]
        for (key, value) in arguments {
            full[key] = value
        }
        return SectionVerbs.call(name, full)
    }

    /// Every change, from the menu where the menu has it and from an assistant.
    private static func everyChange() throws -> [Change] {
        let nothingChanged: String = "ICS3U could not be backed up, so nothing was changed."
        let noDatesChanged: String = "ICS3U could not be backed up, so no dates were changed."
        let nothingMoved: String = "ICS3U could not be backed up, so nothing was moved."
        let noPagesCreated: String = "ICS3U could not be backed up, so no pages were created."
        let nothingCopied: String = "ICS3U could not be backed up, so nothing was copied."
        let pageNotChanged: String = "ICS3U could not be backed up, so the page was not changed."
        let day: CalendarDay = try XCTUnwrap(CalendarDay(year: 2026, month: 9, day: 8))
        let hiddenClass: String = "section1/All Classes/Unit 1, Day 1"
        let publishedClass: String = "section1/All Classes/Unit 2, Day 1"
        return [
            Change(place: "publishPages", title: nothingChanged, surface: .menu, call: SectionVerbs.publishPages(
                course: "ICS3U", section: 1, names: [hiddenClass], planning: false
            )),
            Change(place: "publishPages", title: nothingChanged, surface: .menu, call: SectionVerbs.publishClass(
                course: "ICS3U", section: 1, on: day, planning: false
            )),
            Change(place: "publishPages", title: nothingChanged, surface: .local, call: toolCall(
                "publish_pages", ["pages": "Unit 1, Day 1"]
            )),
            Change(place: "publishPages", title: nothingChanged, surface: .local, call: toolCall(
                "publish_pages", ["pages": "Unit 1"]
            )),
            Change(place: "hidePages", title: nothingChanged, surface: .menu, call: SectionVerbs.hidePages(
                course: "ICS3U", section: 1, names: [publishedClass], planning: false
            )),
            Change(place: "hidePages", title: nothingChanged, surface: .local, call: toolCall(
                "unpublish_pages", ["pages": "Unit 2"]
            )),
            Change(place: "reDateClasses", title: noDatesChanged, surface: .menu, call: SectionVerbs.reDateClasses(
                course: "ICS3U", section: 1, planning: false
            )),
            Change(place: "reDateClasses", title: noDatesChanged, surface: .local, call: toolCall("re_date_classes", [:])),
            Change(place: "makeRoom", title: nothingMoved, surface: .menu, call: SectionVerbs.makeRoom(
                course: "ICS3U", section: 1, unit: 1, atDay: 2, howMany: 1, planning: false
            )),
            Change(place: "makeRoom", title: nothingMoved, surface: .mcp, call: toolCall(
                "make_room_for_classes", ["unit": 1, "atDay": 2]
            )),
            Change(place: "addClass", title: noPagesCreated, surface: .menu, call: SectionVerbs.addNextClass(
                course: "ICS3U", section: 1
            )),
            Change(place: "addClass", title: noPagesCreated, surface: .menu, call: SectionVerbs.addNextClassInANewUnit(
                course: "ICS3U", section: 1
            )),
            Change(place: "addClass", title: noPagesCreated, surface: .local, call: toolCall("add_next_class", [:])),
            Change(
                place: "duplicateAClassFromTheMenu", title: nothingCopied, surface: .menu,
                call: SectionVerbs.duplicateAsNextClass(
                    course: "ICS3U", section: 1, sourcePath: hiddenClass + ".md", planning: false
                )
            ),
            Change(place: "duplicateAClassFromAnAssistant", title: nothingCopied, surface: .local, call: toolCall(
                "add_next_class", ["duplicate": "Unit 1, Day 1"]
            )),
            Change(place: "addCurriculumMentions", title: pageNotChanged, surface: .mcp, call: toolCall(
                "add_curriculum_mentions", ["page": "Loops", "codes": "A1.1"]
            )),
            Change(place: "rollOverFromAnAssistant", title: nothingChanged, surface: .local, call: toolCall(
                "re_date_classes", ["rollover": "yes", "website": "same"]
            )),
            Change(place: "writeHowITeach", title: pageNotChanged, surface: .mcp, call: toolCall(
                "write_how_i_teach", ["text": "I teach by asking first."]
            )),
            Change(place: "classDatesFromAnAssistant", title: noDatesChanged, surface: .mcp, call: toolCall(
                "remember_timetable", ["dates": "2026-10-05; 2026-10-07"]
            )),
        ]
    }

    /// Every page of the course, and the section's class dates as saved.
    private func pagesAndClassDates(in course: Course) -> [String: String] {
        var saved: [String: String] = DuplicateAsNextClassTests.everyPage(in: course)
        let datesURL: URL = course.directoryURL.appendingPathComponent(".internal/timetable/section1.json")
        saved["class dates"] = try? String(contentsOf: datesURL, encoding: .utf8)
        return saved
    }

    /// Every backup from now on is made, and counted.
    private func makeEveryCopy(of made: AssistFixture.Made) -> () -> Int {
        var copies: Int = 0
        made.runner.backUpACourse = { (course: Course, folder: URL, occasion: BackupOccasion) in
            copies += 1
            return try await CourseArchiver.backUpCourse(course, coursesDirectoryURL: folder, for: occasion)
        }
        return { return copies }
    }

    // MARK: - Tests

    /// Each change, with a section window's preview running: the ruled words,
    /// no page touched, the preview left up. Then, asked again once a backup
    /// can be made, the backup is made and the change with it.
    func testEachChangeStopsWhenItsBackupCannotBeMade() async throws {
        for change in try NoChangeWithoutItsBackupTests.everyChange() {
            let what: String = "\(change.place), \(change.surface), \(change.call.function.arguments)"
            let made: AssistFixture.Made = try aSection(surface: change.surface)
            FakePreview.shared.register(folderPath: made.root.path, courseCode: "ICS3U", sectionNumber: 1)
            RollOverFromTheMenuSafetyTests.failEveryCopy(of: made)
            let before: [String: String] = pagesAndClassDates(in: made.course)
            let changesBefore: Int = made.runner.changeCount
            let writesBefore: Int = made.runner.writesWithNoNewUndoEntry

            let stopped: AssistToolOutcome = await made.runner.run(call: change.call)
            XCTAssertEqual(stopped.backupStopped?.title, change.title, "\(what): \(stopped.summary)")
            XCTAssertEqual(stopped.backupStopped?.sentence, NoChangeWithoutItsBackupTests.whatToDo, what)
            XCTAssertEqual(stopped.summary, change.title + "\n\n" + NoChangeWithoutItsBackupTests.whatToDo, what)
            XCTAssertEqual(stopped.detail, stopped.summary, what)
            XCTAssertFalse(stopped.shouldContinue, what)
            XCTAssertEqual(pagesAndClassDates(in: made.course), before, "\(what): a page or the class dates were changed")
            XCTAssertEqual(made.runner.changeCount, changesBefore, what)
            XCTAssertEqual(made.runner.writesWithNoNewUndoEntry, writesBefore, what)
            XCTAssertEqual(FakePreview.shared.events, [], "\(what): the preview was touched")

            let copies: () -> Int = makeEveryCopy(of: made)
            let again: AssistToolOutcome = await made.runner.run(call: change.call)
            XCTAssertNil(again.backupStopped, "\(what): \(again.summary)")
            XCTAssertEqual(copies(), 1, "\(what): no backup was made the second time")
            XCTAssertNotEqual(pagesAndClassDates(in: made.course), before, "\(what): \(again.summary)")
            FakePreview.shared.forget()
        }
    }

    /// The contract's endings are the ones each change says on a Mac, and
    /// every row of it is checked here or beside its own sheet.
    func testEachChangeEndsAsTheContractSays() throws {
        let rule: [String: Any] = try WorkLeaseLivenessTests.contract("course-management.json", ["backups", "stoppedByTheBackup"])
        let wording: [String: Any] = try XCTUnwrap(rule["wording"] as? [String: Any])
        let endings: [String: String] = try XCTUnwrap(wording["notDone"] as? [String: String])
        // The last is `UndoUnitWordRenameStepTests` and `StoppedChangeAlertTests`.
        var checked: Set<String> = [
            "rollOverFromTheMenu", "getReadyForTheStartOfTheYear", "linksToHiddenPages", "renameUnitWord",
        ]
        var titles: [String: String] = [:]
        for change in try NoChangeWithoutItsBackupTests.everyChange() {
            titles[change.place] = change.title
            checked.insert(change.place)
        }
        var places: Set<String> = []
        for row in try XCTUnwrap(rule["places"] as? [[String: Any]]) {
            let place: String = try XCTUnwrap(row["place"] as? String)
            places.insert(place)
            let ending: String = try XCTUnwrap(endings[try XCTUnwrap(row["notDone"] as? String)], place)
            if let title = titles[place] {
                XCTAssertEqual(title, "ICS3U could not be backed up, so \(ending).", place)
            }
        }
        XCTAssertEqual(places, checked)
    }

    /// One backup covers a whole conversation: a later change goes ahead,
    /// though no backup could be made now.
    func testALaterChangeOfOneConversationIsNotStopped() async throws {
        let made: AssistFixture.Made = try aSection(surface: .local)
        let copies: () -> Int = makeEveryCopy(of: made)
        _ = await AssistFixture.run("publish_pages", with: ["pages": "Unit 1, Day 1"], on: made.runner)
        XCTAssertEqual(copies(), 1)
        RollOverFromTheMenuSafetyTests.failEveryCopy(of: made)
        let before: [String: String] = DuplicateAsNextClassTests.everyPage(in: made.course)
        let second: AssistToolOutcome = await AssistFixture.run(
            "publish_pages", with: ["pages": "Unit 1, Day 2"], on: made.runner
        )
        XCTAssertNil(second.backupStopped, second.summary)
        XCTAssertNotEqual(DuplicateAsNextClassTests.everyPage(in: made.course), before, second.summary)
    }

    /// A class added at once has no plan to go back to, so its Try Again adds
    /// it; with a plan, the plan is worked out again first.
    func testTryAgainAddsAClassThatHadNoPlan() throws {
        let made: AssistFixture.Made = try aSection(surface: .menu)
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: .addClass, course: made.course, sectionNumber: 1, title: "Add Class", item: .addClass
        )
        model.pendingCall = SectionVerbs.addNextClass(course: "ICS3U", section: 1)
        model.stage = .working
        let stopped: BackupStopped = BackupStopped(course: "ICS3U", notDone: .noPagesCreated, error: nil)
        model.show(finished: AssistToolOutcome(
            summary: stopped.asSentences, detail: stopped.asSentences, shouldContinue: false, backupStopped: stopped
        ))
        XCTAssertEqual(model.stoppedChange?.title, stopped.title)
        XCTAssertEqual(model.stage, .choosing, "the choice is not behind the alert")
        XCTAssertTrue(model.hasNoPlanToTryAgain)
        model.planningCall = SectionVerbs.reDateClasses(course: "ICS3U", section: 1, planning: true)
        XCTAssertFalse(model.hasNoPlanToTryAgain)
    }
}
