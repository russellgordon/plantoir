import XCTest
@testable import QuartzTeachers

/// U4d-5b2 of #899: the preview's ONE step ("Undo Preview", action key
/// `preview`) lands every page the build's `PLANTOIR_PREFLIGHT_CHANGES:` line
/// carries, whichever pass reported it: a folder note, a class's date, a
/// front page's title quotes (U4d-5b1). The activity record's lines for those
/// pages (`PLANTOIR_DATED:`, `PLANTOIR_REPAIRED:`) are held, on a run that
/// hands its report line to the app, until the step is decided: written after
/// the step lands, in today's words, and not at all when no step is made.
///
/// The course sits in `courses/` of a working folder of its own, with the
/// list in a folder of its own and the door live, as row 5's tests set it up.
@MainActor
final class UndoPreviewDatesStepTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = FileManager.default.temporaryDirectory

    var listFolder: URL = FileManager.default.temporaryDirectory

    var madeFolders: [URL] = []

    var previousTrail: ProblemReportStore = ActivityTrail.store

    static let settingsText: String = "{\n"
        + "    \"course_code\" : \"ICS3U\",\n"
        + "    \"course_name\" : \"Introduction to Computer Science\",\n"
        + "    \"expandable\" : [\n        \"Concepts\"\n    ],\n"
        + "    \"num_sections\" : 1,\n"
        + "    \"section_numbers\" : [\n        1\n    ],\n"
        + "    \"shared_folders\" : [\n        \"Concepts\"\n    ]\n"
        + "}\n"

    /// A course-level page a dated class links to.
    static let loopsPage: String = "---\ntitle: Loops\ncreatedSection1: 2026-09-10\n---\nWhile and for.\n"

    /// A front page whose title reads wrong unquoted, and whose date differs
    /// from its class's.
    static let frontPage: String = "---\ntitle: Week 1: Loops\ndate: 2026-09-10\n---\nWelcome back.\n"

    static let oldTestsPage: String = "---\ntitle: Old Tests\n---\nKept for me.\n"

    static let datedLine: String = "PLANTOIR_DATED: {\"course\": \"ICS3U\", \"section\": 1, "
        + "\"pages\": [\"Concepts/Loops\", \"section1/index\"]}"

    static let repairedLine: String = "PLANTOIR_REPAIRED: {\"course\": \"ICS3U\", \"section\": 1, "
        + "\"repair\": \"frontPageTitleQuoted\", \"page\": \"section1/index\"}"

    // MARK: - Computed properties

    var courseURL: URL {
        return root.appendingPathComponent("courses/ICS3U", isDirectory: true)
    }

    var configURL: URL {
        return courseURL.appendingPathComponent("course_config.json")
    }

    var trail: String {
        return ActivityTrail.store.activityText(includingPrompts: true)
    }

    /// The sentence today's reader writes for the dated-pages line.
    var datedSentence: String {
        let reports: [PagesDatedByTheBuild] = PagesDatedByTheBuild.reports(in: UndoPreviewDatesStepTests.datedLine)
        return reports.first?.trailSentence ?? "no dated report"
    }

    /// The sentence today's reader writes for the repair line.
    var repairedSentence: String {
        let reports: [BuildRepairReport] = BuildRepairReport.reports(in: UndoPreviewDatesStepTests.repairedLine)
        return reports.first?.trailSentence ?? "no repair report"
    }

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        JournaledStep.modeOverride = .live
        let unique: String = UUID().uuidString
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-preview-dates-\(unique)", isDirectory: true)
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-preview-dates-list-\(unique)", isDirectory: true)
        madeFolders.append(root)
        madeFolders.append(listFolder)
        try FileManager.default.createDirectory(at: courseURL, withIntermediateDirectories: true)
        UndoJournalLocation.folderOverride = listFolder
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent(".trail"))
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        JournaledStep.modeOverride = nil
        PreviewSettingsStep.afterTheReadsAreCompared = nil
        ActivityTrail.store = previousTrail
        for folder in madeFolders {
            try? FileManager.default.removeItem(at: folder)
        }
    }

    // MARK: - Helpers

    func put(_ text: String, at relativePath: String) throws {
        let url: URL = courseURL.appendingPathComponent(relativePath)
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data(text.utf8).write(to: url)
    }

    func bytes(at relativePath: String) throws -> Data {
        return try Data(contentsOf: courseURL.appendingPathComponent(relativePath))
    }

    func buildCourse() throws -> Course {
        try put(UndoPreviewDatesStepTests.settingsText, at: "course_config.json")
        try put(UndoPreviewDatesStepTests.loopsPage, at: "Concepts/Loops.md")
        try put(UndoPreviewDatesStepTests.frontPage, at: "section1/index.md")
        try put(UndoPreviewDatesStepTests.oldTestsPage, at: "Old Tests/index.md")
        try FileManager.default.createDirectory(
            at: courseURL.appendingPathComponent("Quizzes"), withIntermediateDirectories: true
        )
        let loaded: CourseConfiguration = try CourseConfiguration(contentsOf: configURL)
        return Course(code: "ICS3U", directoryURL: courseURL, configuration: loaded)
    }

    /// One page entry as the build writes it: `old` in the page replaced by
    /// `new`, as a splice of the bytes now on disk.
    func splice(at path: String, replacing old: String, with new: String) throws -> [String: Any] {
        let read: Data = try bytes(at: path)
        let text: String = String(decoding: read, as: UTF8.self)
        let range: Range<String.Index> = try XCTUnwrap(text.range(of: old), "\(old) in \(path)")
        let from: Int = text[text.startIndex..<range.lowerBound].utf8.count
        return [
            "path": path,
            "readSha": PreviewSettingsStep.sha256Hex(read),
            "from": from,
            "remove": old.utf8.count,
            "insert": new,
        ]
    }

    /// The course-level page's new date.
    func loopsEntry() throws -> [String: Any] {
        return try splice(at: "Concepts/Loops.md", replacing: "2026-09-10", with: "2026-09-12")
    }

    /// The front page quoted and dated in ONE entry (U4d-5b1: one splice
    /// from the bytes first read to the text both passes leave).
    func frontPageEntry() throws -> [String: Any] {
        return try splice(
            at: "section1/index.md",
            replacing: "Week 1: Loops\ndate: 2026-09-10",
            with: "\"Week 1: Loops\"\ndate: 2026-09-12"
        )
    }

    static let loopsAfter: String = "---\ntitle: Loops\ncreatedSection1: 2026-09-12\n---\nWhile and for.\n"

    static let frontPageAfter: String = "---\ntitle: \"Week 1: Loops\"\ndate: 2026-09-12\n---\nWelcome back.\n"

    func line(_ payload: [String: Any]) throws -> String {
        let data: Data = try JSONSerialization.data(withJSONObject: payload, options: [.sortedKeys, .withoutEscapingSlashes])
        return PreviewSettingsStep.markerPrefix + " " + String(decoding: data, as: UTF8.self)
    }

    func datesLine() throws -> String {
        return try line(["pages": [try loopsEntry(), try frontPageEntry()]])
    }

    func land(_ text: String, in course: Course) -> Bool {
        return PreviewSettingsStep.land(line: text, in: course, by: UndoStepMaker.sheet(PreviewSettingsStep.actionKey))
    }

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    func steps() throws -> [UndoStepRecord] {
        let fold: UndoFold = try journal().read()
        var records: [UndoStepRecord] = []
        for (_, record) in fold.records where record.phase == .done {
            records.append(record)
        }
        return records
    }

    /// A runner whose report closure is the Preview button's: it lands the
    /// line and answers whether the step was made. `trailWhenLanded` holds
    /// the activity record as it stood the moment the step was decided.
    func previewRunner(for course: Course, trailWhenLanded: @escaping (String) -> Void) -> ScriptRunner {
        let runner: ScriptRunner = ScriptRunner()
        runner.whenPreflightReports = { reported in
            let landed: Bool = PreviewSettingsStep.land(
                line: reported, in: course, by: UndoStepMaker.sheet(PreviewSettingsStep.actionKey)
            )
            trailWhenLanded(ActivityTrail.store.activityText(includingPrompts: true))
            return landed
        }
        return runner
    }

    func count(of needle: String, in haystack: String) -> Int {
        return haystack.components(separatedBy: needle).count - 1
    }

    static var repositoryRoot: URL {
        return URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
    }

    static func sourceText(_ relativePath: String) throws -> String {
        return try String(contentsOf: repositoryRoot.appendingPathComponent(relativePath), encoding: .utf8)
    }

    // MARK: - 1: a dated page and a quoted-and-dated front page

    func testADatedPageAndAQuotedAndDatedFrontPageAreOneStep() throws {
        let course: Course = try buildCourse()
        let settingsBefore: Data = try bytes(at: "course_config.json")

        XCTAssertTrue(land(try datesLine(), in: course))
        let records: [UndoStepRecord] = try steps()
        XCTAssertEqual(records.count, 1, "one step")
        XCTAssertEqual(records.first?.step.action?.key, "preview")
        XCTAssertEqual(try bytes(at: "Concepts/Loops.md"), Data(UndoPreviewDatesStepTests.loopsAfter.utf8))
        XCTAssertEqual(try bytes(at: "section1/index.md"), Data(UndoPreviewDatesStepTests.frontPageAfter.utf8))
        XCTAssertEqual(try bytes(at: "course_config.json"), settingsBefore)
        XCTAssertEqual(try bytes(at: "Old Tests/index.md"), Data(UndoPreviewDatesStepTests.oldTestsPage.utf8))
    }

    // MARK: - 2: one page changed after the line was printed

    func testOnePageChangedAfterTheLineMakesNoStepAndWritesNothing() throws {
        let course: Course = try buildCourse()
        let settingsBefore: Data = try bytes(at: "course_config.json")
        let read: Data = try bytes(at: "course_config.json")
        let config: [String: Any] = [
            "readSha": PreviewSettingsStep.sha256Hex(read),
            "members": [
                "shared_folders": ["before": ["Concepts"], "after": ["Concepts", "Quizzes"]],
            ] as [String: Any],
        ]
        let note: [String: Any] = try splice(at: "Old Tests/index.md", replacing: "Kept for me.\n", with: "Kept for me.\nNot on the website.\n")
        let text: String = try line(["config": config, "pages": [note, try loopsEntry(), try frontPageEntry()]])
        let typed: String = UndoPreviewDatesStepTests.loopsPage + "A line typed meanwhile.\n"
        try put(typed, at: "Concepts/Loops.md")

        XCTAssertFalse(land(text, in: course))
        XCTAssertEqual(try steps().count, 0, "no step")
        XCTAssertEqual(try bytes(at: "course_config.json"), settingsBefore)
        XCTAssertEqual(try bytes(at: "Old Tests/index.md"), Data(UndoPreviewDatesStepTests.oldTestsPage.utf8))
        XCTAssertEqual(try bytes(at: "Concepts/Loops.md"), Data(typed.utf8))
        XCTAssertEqual(try bytes(at: "section1/index.md"), Data(UndoPreviewDatesStepTests.frontPage.utf8))
    }

    // MARK: - 3: a path that is not a page

    func testAPathThatIsNotAPageLandsNothingOfTheLine() throws {
        let course: Course = try buildCourse()
        let notPages: [String] = ["../x.md", "/abs.md", "a/./b.md", "notes.txt", "a//b.md", ""]
        for path in notPages {
            var entry: [String: Any] = try loopsEntry()
            entry["path"] = path
            let text: String = try line(["pages": [try frontPageEntry(), entry]])
            XCTAssertNil(PreviewSettingsStep.report(in: text), path)
            XCTAssertFalse(land(text, in: course), path)
        }
        XCTAssertEqual(try steps().count, 0, "no step")
        XCTAssertEqual(try bytes(at: "section1/index.md"), Data(UndoPreviewDatesStepTests.frontPage.utf8))
        XCTAssertEqual(try bytes(at: "Concepts/Loops.md"), Data(UndoPreviewDatesStepTests.loopsPage.utf8))
        XCTAssertTrue(PreviewSettingsStep.isAPageInsideTheCourse("Concepts/Loops.md"))
        XCTAssertTrue(PreviewSettingsStep.isAPageInsideTheCourse("section1/index.md"))
    }

    // MARK: - 4: through the runner, the lines after the step

    func testTheActivityLinesAreWrittenAfterTheStepLands() throws {
        let course: Course = try buildCourse()
        var trailAtTheStep: String = ""
        let runner: ScriptRunner = previewRunner(for: course) { text in
            trailAtTheStep = text
        }
        runner.receiveOutput("🔧 Put quotes around the title of the front page of ICS3U Section 1.\r\n")
        runner.receiveOutput(UndoPreviewDatesStepTests.repairedLine + "\r\n")
        runner.receiveOutput("📆 Dated 2 page(s) from the first class that links to them.\r\n")
        runner.receiveOutput(UndoPreviewDatesStepTests.datedLine + "\r\n")
        XCTAssertFalse(trail.contains(datedSentence), "held until the step is decided: \(trail)")
        XCTAssertFalse(trail.contains(repairedSentence), "held until the step is decided: \(trail)")

        runner.receiveOutput(try datesLine() + "\r\n")
        runner.receiveOutput("ok\r\n")
        runner.simulateFinishForTesting(exitCode: 0)

        XCTAssertEqual(try steps().count, 1, "one step")
        XCTAssertEqual(try bytes(at: "section1/index.md"), Data(UndoPreviewDatesStepTests.frontPageAfter.utf8))
        XCTAssertFalse(trailAtTheStep.contains(datedSentence), "written after the step, not before")
        XCTAssertFalse(trailAtTheStep.contains(repairedSentence), "written after the step, not before")
        XCTAssertEqual(count(of: "ICS3U/1 · " + datedSentence, in: trail), 1, trail)
        XCTAssertEqual(count(of: "ICS3U/1 · " + repairedSentence, in: trail), 1, trail)
        let repairedAt: Range<String.Index> = try XCTUnwrap(trail.range(of: repairedSentence))
        let datedAt: Range<String.Index> = try XCTUnwrap(trail.range(of: datedSentence))
        XCTAssertTrue(repairedAt.lowerBound < datedAt.lowerBound, "in the order the build printed them: \(trail)")
    }

    // MARK: - 5: no step, no lines

    func testAReportWhosePageNoLongerMatchesLeavesNeitherLine() throws {
        let course: Course = try buildCourse()
        let runner: ScriptRunner = previewRunner(for: course) { _ in }
        let text: String = try datesLine()
        try put(UndoPreviewDatesStepTests.frontPage + "Saved meanwhile.\n", at: "section1/index.md")
        runner.receiveOutput(UndoPreviewDatesStepTests.repairedLine + "\r\n")
        runner.receiveOutput(UndoPreviewDatesStepTests.datedLine + "\r\n")
        runner.receiveOutput(text + "\r\n")
        runner.receiveOutput("ok\r\n")
        runner.simulateFinishForTesting(exitCode: 0)

        XCTAssertEqual(try steps().count, 0, "no step")
        XCTAssertFalse(trail.contains(datedSentence), trail)
        XCTAssertFalse(trail.contains(repairedSentence), trail)
    }

    func testHeldLinesWithNoReportLineAreNeverWritten() throws {
        let course: Course = try buildCourse()
        let runner: ScriptRunner = previewRunner(for: course) { _ in }
        runner.receiveOutput(UndoPreviewDatesStepTests.repairedLine + "\r\n")
        runner.receiveOutput(UndoPreviewDatesStepTests.datedLine + "\r\n")
        runner.receiveOutput("Traceback: the build stopped\r\n")
        runner.simulateFinishForTesting(exitCode: 1)

        XCTAssertEqual(try steps().count, 0, "no step")
        XCTAssertFalse(trail.contains(datedSentence), trail)
        XCTAssertFalse(trail.contains(repairedSentence), trail)
    }

    // MARK: - 6: a run with no report closure

    func testARunWithNoReportClosureRecordsBothLinesAtOnce() throws {
        let runner: ScriptRunner = ScriptRunner()
        runner.receiveOutput(UndoPreviewDatesStepTests.repairedLine + "\r\n")
        XCTAssertEqual(count(of: "ICS3U/1 · " + repairedSentence, in: trail), 1, trail)
        runner.receiveOutput(UndoPreviewDatesStepTests.datedLine + "\r\n")
        XCTAssertEqual(count(of: "ICS3U/1 · " + datedSentence, in: trail), 1, trail)
        runner.simulateFinishForTesting(exitCode: 0)
        XCTAssertEqual(count(of: "ICS3U/1 · " + datedSentence, in: trail), 1, trail)
        XCTAssertEqual(count(of: "ICS3U/1 · " + repairedSentence, in: trail), 1, trail)
    }

    // MARK: - 7: Undo and Redo

    func testUndoPutsBothPagesBackAndRedoLandsThemAgainByteForByte() throws {
        let course: Course = try buildCourse()
        XCTAssertTrue(land(try datesLine(), in: course))
        let workingFolder: URL = root

        let undone: UndoOutcome = journal().undoNewest(resolveRoot: { _ in workingFolder }, places: UndoMemoryPlaces())
        guard case .undone = undone else {
            return XCTFail("Undo came to \(undone)")
        }
        XCTAssertEqual(try bytes(at: "Concepts/Loops.md"), Data(UndoPreviewDatesStepTests.loopsPage.utf8))
        XCTAssertEqual(try bytes(at: "section1/index.md"), Data(UndoPreviewDatesStepTests.frontPage.utf8))

        let redone: UndoOutcome = journal().redoNewest(resolveRoot: { _ in workingFolder }, places: UndoMemoryPlaces())
        guard case .redone = redone else {
            return XCTFail("Redo came to \(redone)")
        }
        XCTAssertEqual(try bytes(at: "Concepts/Loops.md"), Data(UndoPreviewDatesStepTests.loopsAfter.utf8))
        XCTAssertEqual(try bytes(at: "section1/index.md"), Data(UndoPreviewDatesStepTests.frontPageAfter.utf8))
    }

    // MARK: - 8: one action key

    func testTheStepsActionKeyIsPreviewForBothCallers() throws {
        XCTAssertEqual(PreviewSettingsStep.actionKey, "preview")
        let section: String = try UndoPreviewDatesStepTests.sourceText(
            "mac-app/QuartzTeachers/Views/Section/SectionDetailView.swift"
        )
        XCTAssertTrue(section.contains("UndoStepMaker.sheet(PreviewSettingsStep.actionKey)"),
                      "the Preview button names the step through the one key")
        // The old key, spelled in two halves so a search for it finds only
        // file and class names.
        let oldKey: String = "\"preview" + "FoundFolders\""
        XCTAssertFalse(section.contains(oldKey))
        let assistant: String = try UndoPreviewDatesStepTests.sourceText(
            "mac-app/QuartzTeachers/Models/Assist/AssistToolRunner.swift"
        )
        XCTAssertTrue(assistant.contains("undoMaker(PreviewSettingsStep.actionKey)"),
                      "the assistant's rebuild names the step through the one key")
        XCTAssertFalse(assistant.contains(oldKey))
    }

    // MARK: - 9: a shortened report line (#899 U4d-5bfix)

    /// The name of lesson `number`'s page, without `.md`, as the dated line
    /// names it.
    static func lessonName(_ number: Int) -> String {
        let twoDigits: String = number < 10 ? "0\(number)" : "\(number)"
        return "Concepts/Lesson \(twoDigits) Using Aggregate Functions"
    }

    /// Thirty dated lessons and the front page, all dated by one preview.
    /// The report line is shortened as the build shortens it (`count`,
    /// `more`): it carries the first 18 entries of `order` (31 entries in
    /// all), and the dated line names all 31 pages. Answers the activity
    /// record after the run, and the names the step landed.
    func runAShortenedPreview(frontPageFirst: Bool) throws -> (trail: String, landed: [String]) {
        let course: Course = try buildCourse()
        var order: [String] = []
        if frontPageFirst {
            order.append("section1/index")
        }
        for number in 1...30 {
            let name: String = UndoPreviewDatesStepTests.lessonName(number)
            try put("---\ntitle: Lesson \(number)\ncreatedSection1: 2026-09-10\n---\nSELECT COUNT(*).\n",
                    at: name + ".md")
            order.append(name)
        }
        if !frontPageFirst {
            order.append("section1/index")
        }
        var entries: [[String: Any]] = []
        var landed: [String] = []
        for name in order {
            if entries.count == 18 {
                break
            }
            if name == "section1/index" {
                entries.append(try frontPageEntry())
            } else {
                entries.append(try splice(at: name + ".md", replacing: "2026-09-10", with: "2026-09-12"))
            }
            landed.append(name)
        }
        let reportLine: String = try line(["pages": entries, "count": order.count, "more": order.count - 18])
        let namesData: Data = try JSONSerialization.data(
            withJSONObject: ["course": "ICS3U", "section": 1, "pages": order] as [String: Any],
            options: [.sortedKeys, .withoutEscapingSlashes]
        )
        let datedLine: String = PagesDatedByTheBuild.markerPrefix + " " + String(decoding: namesData, as: UTF8.self)

        let runner: ScriptRunner = previewRunner(for: course) { _ in }
        runner.receiveOutput(UndoPreviewDatesStepTests.repairedLine + "\r\n")
        runner.receiveOutput(datedLine + "\r\n")
        runner.receiveOutput(reportLine + "\r\n")
        runner.receiveOutput("ok\r\n")
        runner.simulateFinishForTesting(exitCode: 0)
        XCTAssertEqual(try steps().count, 1, "one step")
        return (trail: trail, landed: landed)
    }

    func testAShortenedLineNamesAndCountsOnlyThePagesThatLanded() throws {
        let result: (trail: String, landed: [String]) = try runAShortenedPreview(frontPageFirst: false)
        XCTAssertEqual(result.landed.count, 18)
        let expected: String = PagesDatedByTheBuild(course: "ICS3U", section: 1, pages: result.landed).trailSentence
        XCTAssertEqual(count(of: "ICS3U/1 · " + expected, in: result.trail), 1, result.trail)
        XCTAssertFalse(result.trail.contains("the build gave 31 pages"), result.trail)
        XCTAssertFalse(result.trail.contains(UndoPreviewDatesStepTests.lessonName(19)), result.trail)
        XCTAssertFalse(result.trail.contains(UndoPreviewDatesStepTests.lessonName(30)), result.trail)
        XCTAssertFalse(result.trail.contains("section1/index"), "the front page did not land: \(result.trail)")
        XCTAssertFalse(result.trail.contains(repairedSentence), "its repair did not land: \(result.trail)")
        let lesson19: Data = try bytes(at: UndoPreviewDatesStepTests.lessonName(19) + ".md")
        XCTAssertTrue(String(decoding: lesson19, as: UTF8.self).contains("2026-09-10"), "left for the next preview")
    }

    func testAShortenedLineKeepsTheRepairLineWhenTheFrontPageLanded() throws {
        let result: (trail: String, landed: [String]) = try runAShortenedPreview(frontPageFirst: true)
        XCTAssertEqual(result.landed.first, "section1/index")
        let expected: String = PagesDatedByTheBuild(course: "ICS3U", section: 1, pages: result.landed).trailSentence
        XCTAssertEqual(count(of: "ICS3U/1 · " + expected, in: result.trail), 1, result.trail)
        XCTAssertEqual(count(of: "ICS3U/1 · " + repairedSentence, in: result.trail), 1, result.trail)
        XCTAssertFalse(result.trail.contains(UndoPreviewDatesStepTests.lessonName(18)), result.trail)
    }
}
