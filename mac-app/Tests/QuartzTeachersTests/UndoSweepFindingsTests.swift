import XCTest
@testable import QuartzTeachers

/// The U3 sweep's findings 2 to 5, fixed in U4a (#899):
///
/// 2. The `undo could not record a step` line said "The change went ahead"
///    before a write that could still refuse: it is now written from what
///    happened.
/// 3. With the switch off, a daily action whose page is a link was refused,
///    not written over the link; since Russell's ruling of 2026-11-25
///    (U4b2-1) it is written through the link and the link stays a link
///    (`undo.rule.shadow`).
/// 4. Duplicate Class's copy refused, its room then refused too: the reply
///    said a blank page was waiting on that day.
/// 5. Sentences that were in Swift alone are `undo.wording`'s.
@MainActor
final class UndoSweepFindingsTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore = ActivityTrail.store

    var previousHook: ((String, String, Int?, UndoUnrecordedChange, String) -> Void)?

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        previousHook = UndoTrailHook.couldNotRecordLine
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-sweep-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
    }

    override func tearDown() async throws {
        UndoTrailHook.couldNotRecordLine = previousHook
        UndoJournalLocation.folderOverride = nil
        ActivityTrail.store = previousTrail
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - Findings 2 and 3

    /// The review of U4b2-1, LOW 4: the other two ways a step is planned
    /// (`write(_:to:plannedFrom:)`, which the folder rename uses, and
    /// `editJSON`) plan at the file a link leads to too, and every read
    /// through the plan finds the page by its link. MUST FAIL with either
    /// entry point, or `plannedKey`, back at the link's own place.
    func testEveryWayOfPlanningAndReadingFollowsALink() throws {
        for outside in [false] {
            UndoJournalLocation.folderOverride = root.appendingPathComponent("undo-\(outside)", isDirectory: true)
            let made = try linkedPage(outside: outside)
            defer {
                try? FileManager.default.removeItem(at: made.outsideFolder)
            }
            let jsonTarget: URL = made.target.deletingLastPathComponent().appendingPathComponent("real.json")
            try Data("{\"a\":1}\n".utf8).write(to: jsonTarget)
            let jsonLink: URL = made.course.appendingPathComponent("settings.json")
            try FileManager.default.createSymbolicLink(at: jsonLink, withDestinationURL: jsonTarget)
            let step: JournaledStep = step(for: made.course)
            step.write(Data(published.utf8), to: made.link, plannedFrom: Data(draft.utf8))
            step.editJSON(at: jsonLink, read: Data("{\"a\":1}\n".utf8), members: [], leaving: Data("{\"a\":2}\n".utf8))

            XCTAssertEqual(step.readData(made.link), Data(published.utf8), "readData, outside: \(outside)")
            XCTAssertEqual(try? step.readTextOrThrow(made.link), published, "readTextOrThrow, outside: \(outside)")
            XCTAssertEqual(step.readText(jsonLink), "{\"a\":2}\n", "readText, outside: \(outside)")
            XCTAssertNoThrow(try step.make(), "outside: \(outside)")

            XCTAssertEqual(try String(contentsOf: made.target, encoding: .utf8), published, "write(_:to:plannedFrom:), outside: \(outside)")
            XCTAssertEqual(try String(contentsOf: jsonTarget, encoding: .utf8), "{\"a\":2}\n", "editJSON, outside: \(outside)")
            XCTAssertEqual(
                try? FileManager.default.destinationOfSymbolicLink(atPath: made.link.path), made.target.path,
                "write(_:to:plannedFrom:) did not leave the link a link, outside: \(outside)"
            )
            XCTAssertEqual(
                try? FileManager.default.destinationOfSymbolicLink(atPath: jsonLink.path), jsonTarget.path,
                "editJSON did not leave the link a link, outside: \(outside)"
            )
            try FileManager.default.removeItem(at: made.course.deletingLastPathComponent())
        }
    }

    /// The line a step that cannot be named and is refused says.
    func testTheLineForARefusedStepSaysNothingWasChanged() {
        XCTAssertTrue(
            UndoTrail.couldNotRecordLine(action: "publishPages", course: "ICS3U", section: 1, change: .nothingWasChanged, why: "x")
                .hasSuffix(" Nothing was changed.")
        )
    }

    // MARK: - Finding 4

    /// A copy that cannot be made certainly hidden, and a room that then
    /// cannot be made either (live, the list cannot be written): the reply
    /// says nothing was changed, never that a blank page is waiting. MUST
    /// FAIL before the fix (`try?`): it said the blank page was waiting.
    func testACopyRefusedWhoseRoomCannotBeMadeSaysNothingWasChanged() async throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: .local)
        ActivityTrail.store = ProblemReportStore(folderURL: made.root.appendingPathComponent("trail"))
        try "---\ntitle: Unit 1, Day 1\npublish: true\ncreated: 2026-09-08T07:00:00.000-0400\ntags:\n\t- lesson\n---\n\nThe lesson.\n"
            .write(to: AssistFixture.pageURL(of: "Unit 1, Day 1", in: made.course), atomically: true, encoding: .utf8)
        try DuplicateAsNextClassTests.rememberTimetable(["2026-09-08", "2026-09-10", "2026-09-14"], in: made.course)
        let before: [String: Data] = UndoActionStepsTests.pages(of: made.course)
        let broken: URL = root.appendingPathComponent("list-is-a-file")
        try Data("not a folder".utf8).write(to: broken)
        UndoJournalLocation.folderOverride = broken.appendingPathComponent("undo", isDirectory: true)

        let outcome: AssistToolOutcome = await AssistFixture.run(
            "add_next_class", with: ["duplicate": "Unit 1, Day 1"], on: made.runner
        )

        XCTAssertTrue(outcome.summary.hasPrefix("Nothing was changed"), outcome.summary)
        XCTAssertFalse(outcome.summary.contains("is waiting on that day"), outcome.summary)
        XCTAssertEqual(UndoActionStepsTests.pages(of: made.course), before)
    }

    // MARK: - Finding 5

    /// Each sentence is the contract's, placeholders and all. MUST FAIL with
    /// any one of them changed in Swift.
    func testTheUndoLinesSentencesAreTheContracts() throws {
        let rules: [String: Any] = try UndoContractReplay.contract("shared-rules.json")
        let undo: [String: Any] = try XCTUnwrap(rules["undo"] as? [String: Any])
        var wording: [String: String] = [:]
        for (key, value) in try XCTUnwrap(undo["wording"] as? [String: Any]) where key != "note" {
            wording[key] = value as? String
        }
        let ours: [String: String] = [
            "keptBesideIt": JournaledStepError.keptSentence(place: "{place}", kept: "{kept}"),
            "classDatesRememberedTitle": SectionTimetableStore.Problem.rememberedTitle("{code}", 0)
                .replacingOccurrences(of: "Section 0", with: "Section {number}"),
            "classDatesKeptLead": SectionTimetableStore.Problem.keptLead,
            "classDatesKeptBesideIt": SectionTimetableStore.Problem.keptSentence(place: "{place}", kept: "{kept}"),
            "rolloverNothingElseWasChanged": AssistToolRunner.RolloverStoppedAfterARecordMoved.nothingElseWasChanged("{said}"),
            "rolloverRecordStillMoved": AssistToolRunner.RolloverStoppedAfterARecordMoved.recordStillMoved(legacy: "{legacy}", place: "{place}"),
            "rolloverLeftoverStillMoved": AssistToolRunner.RolloverStoppedAfterARecordMoved.leftoverStillMoved(legacy: "{legacy}", place: "{place}"),
            "rolloverUnreadableStillMoved": AssistToolRunner.RolloverStoppedAfterARecordMoved.unreadableStillMoved(current: "{current}", aside: "{aside}"),
            "renameFolderNothingWasChanged": SpecialFolderRenamer.nothingWasChanged(renaming: "{old}", said: "{said}"),
            "renameFolderStoppedPartWay": SpecialFolderRenamer.stoppedPartWay(renaming: "{old}", said: "{said}"),
            "renameFolderRenamedOnlyInPart": SpecialFolderRenamer.renamedOnlyInPart(renaming: "{old}", to: "{new}", places: ["{places}"], said: "{said}")
                .replacingOccurrences(of: "“{places}”", with: "{places}"),
            "renameFolderMayBeRenamedInPart": SpecialFolderRenamer.mayBeRenamedInPart(renaming: "{old}", to: "{new}", places: ["{places}"], said: "{said}")
                .replacingOccurrences(of: "“{places}”", with: "{places}"),
            "renameFolderUnderWay": CourseActivity.folderRenameIsUnderWay(course: "{course}"),
            "renameFolderUnderWayMenuReason": CourseActivity.availableOnceTheFolderIsRenamed,
            "renameFolderUnderWaySidebarRow": CourseRowLabel.workUnderWay(isBeingCopied: false, isRenamingAFolder: true) ?? "",
            "renameFolderUnderWaySpinner": CourseActivity.renamingSpinnerLabel,
            "renameCourseUnderWay": CourseActivity.courseIsBeingRenamed(course: "{course}"),
            "renameCourseUnderWayMenuReason": CourseActivity.availableOnceTheCourseIsRenamed,
            "restoreCourseUnderWayMenuReason": CourseActivity.availableOnceTheCourseIsRestored,
            "unitWordRenameUnderWayMenuReason": CourseActivity.availableOnceTheUnitWordIsRenamed,
            "renameCourseUnderWaySidebarRow": CourseRowLabel.workUnderWay(isBeingCopied: false, isRenamingAFolder: true, isRenamingTheCourse: true) ?? "",
            "undoRenameCourseObsidianQuestion": CourseRenamer.obsidianQuestion(for: .undoRenameCourse, openVaultCount: 1),
            "undoNewCourseObsidianQuestion": CourseRenamer.obsidianQuestion(for: .undoNewCourse, openVaultCount: 1),
            "undoInstallExampleCourseObsidianQuestion": CourseRenamer.obsidianQuestion(for: .undoInstallExampleCourse, openVaultCount: 1),
            "undoImportForReferenceObsidianQuestion": CourseRenamer.obsidianQuestion(for: .undoImportForReference, openVaultCount: 1),
            "undoKeepACopyForReferenceObsidianQuestion": CourseRenamer.obsidianQuestion(for: .undoKeepACopyForReference, openVaultCount: 1),
            "undoObsidianHoldTitle": CourseRenamer.obsidianHoldTitle(course: "{course}"),
            "undoObsidianHoldUndoButton": CourseRenamer.obsidianHoldButton(for: .undo),
            "undoObsidianHoldRedoButton": CourseRenamer.obsidianHoldButton(for: .redo),
        ]
        XCTAssertEqual(ours, wording)
    }

    /// The three sentences a teacher reads while a COURSE is being renamed
    /// (#899 pm-5, Russell's words of 2026-12-12, round 1), as said for
    /// ICS3U: the refusal, the greyed item's reason, and the wheel's spoken
    /// name and hover tip. MUST FAIL with one byte of a Swift copy changed.
    func testTheCourseRenameUnderWaySentencesAreTheContracts() throws {
        let rules: [String: Any] = try UndoContractReplay.contract("shared-rules.json")
        let undo: [String: Any] = try XCTUnwrap(rules["undo"] as? [String: Any])
        let wording: [String: Any] = try XCTUnwrap(undo["wording"] as? [String: Any])
        XCTAssertEqual(
            CourseActivity.courseIsBeingRenamed(course: "ICS3U"),
            "ICS3U is being renamed right now. Try again once the rename has finished."
        )
        XCTAssertEqual(
            CourseActivity.courseIsBeingRenamed(course: "ICS3U"),
            try XCTUnwrap(wording["renameCourseUnderWay"] as? String).replacingOccurrences(of: "{course}", with: "ICS3U")
        )
        XCTAssertEqual(CourseActivity.availableOnceTheCourseIsRenamed, "Available once the course rename has finished")
        XCTAssertEqual(CourseActivity.availableOnceTheCourseIsRenamed, try XCTUnwrap(wording["renameCourseUnderWayMenuReason"] as? String))
        // While the course is being restored (#899 u7-23, Round 17).
        XCTAssertEqual(CourseActivity.availableOnceTheCourseIsRestored, try XCTUnwrap(wording["restoreCourseUnderWayMenuReason"] as? String))
        let wheel: String? = CourseRowLabel.workUnderWay(isBeingCopied: false, isRenamingAFolder: true, isRenamingTheCourse: true)
        XCTAssertEqual(wheel, "Renaming the course")
        XCTAssertEqual(wheel, try XCTUnwrap(wording["renameCourseUnderWaySidebarRow"] as? String))
    }

    /// The three sentences a teacher reads while a folder is being renamed
    /// (#899 U4b2-6), as said for a course named ICS3U: the refusal at the
    /// click, the greyed item's reason and the sidebar's row. MUST FAIL with
    /// one byte of a Swift sentence changed.
    func testTheRenameUnderWaySentencesAreTheContracts() throws {
        let rules: [String: Any] = try UndoContractReplay.contract("shared-rules.json")
        let undo: [String: Any] = try XCTUnwrap(rules["undo"] as? [String: Any])
        let wording: [String: Any] = try XCTUnwrap(undo["wording"] as? [String: Any])
        let refusal: String = try XCTUnwrap(wording["renameFolderUnderWay"] as? String)
        XCTAssertEqual(
            CourseActivity.folderRenameIsUnderWay(course: "ICS3U"),
            refusal.replacingOccurrences(of: "{course}", with: "ICS3U")
        )
        XCTAssertEqual(
            CourseActivity.availableOnceTheFolderIsRenamed,
            try XCTUnwrap(wording["renameFolderUnderWayMenuReason"] as? String)
        )
        XCTAssertEqual(
            CourseRowLabel.workUnderWay(isBeingCopied: false, isRenamingAFolder: true),
            try XCTUnwrap(wording["renameFolderUnderWaySidebarRow"] as? String)
        )
        // U4b2-9 (review 1 of U4b2-6, L1): what VoiceOver says for the
        // sheet's spinner.
        XCTAssertEqual(
            CourseActivity.renamingSpinnerLabel,
            try XCTUnwrap(wording["renameFolderUnderWaySpinner"] as? String)
        )
    }

    // MARK: - Computed properties

    var draft: String {
        return "---\npublish: false\n---\n"
    }

    var published: String {
        return "---\npublish: true\n---\n"
    }

    // MARK: - Functions

    func step(for course: URL) -> JournaledStep {
        return JournaledStep(
            courseCode: "ICS3U", courseDirectory: course, section: 1, maker: UndoStepMaker.sheet("publishPages")
        )
    }

    /// A course with a page that is a link: to a file in a folder inside
    /// the course, or to one in a folder outside the working folder.
    func linkedPage(outside: Bool) throws -> (course: URL, link: URL, target: URL, outsideFolder: URL) {
        let course: URL = root.appendingPathComponent("courses/ICS3U", isDirectory: true)
        let outsideFolder: URL = root.deletingLastPathComponent()
            .appendingPathComponent("undo-sweep-outside-\(UUID().uuidString)", isDirectory: true)
        let folder: URL = outside ? outsideFolder : course.appendingPathComponent("Media", isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        try FileManager.default.createDirectory(at: course, withIntermediateDirectories: true)
        let target: URL = folder.appendingPathComponent("real.md")
        try Data(draft.utf8).write(to: target)
        let link: URL = course.appendingPathComponent("Unit 1, Day 1.md")
        try FileManager.default.createSymbolicLink(at: link, withDestinationURL: target)
        return (course: course, link: link, target: target, outsideFolder: outsideFolder)
    }
}
