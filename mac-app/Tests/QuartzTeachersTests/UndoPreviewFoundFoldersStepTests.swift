import XCTest
@testable import QuartzTeachers

/// U4d-5 of #899: a preview the app starts passes
/// `--report-preflight-changes <file>`, and when the build prints a
/// `PLANTOIR_PREFLIGHT_CHANGES:` line the app lands what the file carries
/// (U4d-P2: the line names only the file's SHA-256) as ONE
/// step of its own (`PreviewSettingsStep`): each settings member an
/// `editJSON` planned from the bytes whose SHA-256 is the line's `readSha`,
/// each folder note a write planned from the page's bytes compared the same
/// way. A file whose bytes differ from its `readSha` makes no step and
/// writes nothing; no line, no step.
///
/// The course sits in `courses/` of a working folder of its own, with the
/// list in a folder of its own and the door live, so every step is
/// recorded and can be read back, undone and redone.
@MainActor
final class UndoPreviewFoundFoldersStepTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = FileManager.default.temporaryDirectory

    var listFolder: URL = FileManager.default.temporaryDirectory

    var madeFolders: [URL] = []

    /// The run's report file, outside the working folder as the builds
    /// folder is; `line(_:)` writes it.
    var reportFile: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore = ActivityTrail.store

    /// The teacher's settings, in a spacing of their own (four spaces, a
    /// space before each colon), which an `editJSON` keeps.
    static let settingsText: String = "{\n"
        + "    \"course_code\" : \"ICS3U\",\n"
        + "    \"course_name\" : \"Introduction to Computer Science\",\n"
        + "    \"expandable\" : [\n        \"Concepts\"\n    ],\n"
        + "    \"num_sections\" : 1,\n"
        + "    \"section_numbers\" : [\n        1\n    ],\n"
        + "    \"shared_folders\" : [\n        \"Concepts\"\n    ]\n"
        + "}\n"

    static let oldTestsPage: String = "---\ntitle: Old Tests\n---\nKept for me.\n"

    static let draftsPage: String = "---\ntitle: Drafts\n---\nNot yet.\n"

    static let note: String = "\n<!-- plantoir: excluded -->\nThis folder is not on the website.\n"

    // MARK: - Computed properties

    var courseURL: URL {
        return root.appendingPathComponent("courses/ICS3U", isDirectory: true)
    }

    var configURL: URL {
        return courseURL.appendingPathComponent("course_config.json")
    }

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        let unique: String = UUID().uuidString
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-preview-found-\(unique)", isDirectory: true)
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-preview-found-list-\(unique)", isDirectory: true)
        madeFolders.append(root)
        madeFolders.append(listFolder)
        let reportFolder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-preview-found-builds-\(unique)", isDirectory: true)
        madeFolders.append(reportFolder)
        try FileManager.default.createDirectory(at: reportFolder, withIntermediateDirectories: true)
        reportFile = reportFolder.appendingPathComponent(".preflight-changes-\(unique).json")
        try FileManager.default.createDirectory(at: courseURL, withIntermediateDirectories: true)
        UndoJournalLocation.folderOverride = listFolder
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent(".trail"))
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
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

    /// The course with its settings and two pages a folder note goes into.
    func buildCourse() throws -> Course {
        try put(UndoPreviewFoundFoldersStepTests.settingsText, at: "course_config.json")
        try put(UndoPreviewFoundFoldersStepTests.oldTestsPage, at: "Old Tests/index.md")
        try put(UndoPreviewFoundFoldersStepTests.draftsPage, at: "section1/Drafts/index.md")
        try FileManager.default.createDirectory(
            at: courseURL.appendingPathComponent("Quizzes"), withIntermediateDirectories: true
        )
        let loaded: CourseConfiguration = try CourseConfiguration(contentsOf: configURL)
        return Course(code: "ICS3U", directoryURL: courseURL, configuration: loaded)
    }

    /// The settings part of a line, as the build writes it, from the
    /// settings' bytes as they are now.
    func configPart() throws -> [String: Any] {
        let read: Data = try bytes(at: "course_config.json")
        return [
            "readSha": PreviewSettingsStep.sha256Hex(read),
            "members": [
                "shared_folders": ["before": ["Concepts"], "after": ["Concepts", "Quizzes"]],
                "expandable": ["before": ["Concepts"], "after": ["Concepts", "Quizzes"]],
                "shared_files": ["absentBefore": true, "after": [String]()],
            ] as [String: Any],
        ]
    }

    /// The pages part of a line: each page given the note at its end.
    func pagesPart() throws -> [[String: Any]] {
        var pages: [[String: Any]] = []
        let named: [String] = ["Old Tests/index.md", "section1/Drafts/index.md"]
        for path in named {
            pages.append(try noteAtTheEnd(of: path))
        }
        return pages
    }

    /// One page of a line as the build writes it (#899 U4d-5f): a splice of
    /// the bytes read, here the note added after the last byte.
    func noteAtTheEnd(of path: String) throws -> [String: Any] {
        let read: Data = try bytes(at: path)
        return [
            "path": path,
            "readSha": PreviewSettingsStep.sha256Hex(read),
            "from": read.count,
            "remove": 0,
            "insert": UndoPreviewFoundFoldersStepTests.note,
        ]
    }

    /// Writes `payload` to the run's report file as the build writes it,
    /// and answers the line the build prints for it, as `machine_line.text`
    /// writes it (U4d-P1): the file's SHA-256 only.
    func line(_ payload: [String: Any]) throws -> String {
        let data: Data = try JSONSerialization.data(withJSONObject: payload, options: [.sortedKeys, .withoutEscapingSlashes])
        try data.write(to: reportFile)
        return PreviewSettingsStep.markerPrefix + " {\"sha256\": \"" + PreviewSettingsStep.sha256Hex(data) + "\"}"
    }

    func land(_ text: String, in course: Course) throws -> Bool {
        let sentences: [String]? = PreviewSettingsStep.land(
            line: text, file: reportFile, in: course, by: UndoStepMaker.sheet(PreviewSettingsStep.actionKey)
        )
        return sentences != nil
    }

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    /// The steps that landed: closed applied. A step the door refused when
    /// it was made stays on the list closed otherwise, and is not counted.
    func steps() throws -> [UndoStepRecord] {
        let fold: UndoFold = try journal().read()
        var records: [UndoStepRecord] = []
        for (_, record) in fold.records where record.phase == .done {
            records.append(record)
        }
        return records
    }

    func settingsValues() throws -> [String: Any] {
        let read: Data = try bytes(at: "course_config.json")
        return try XCTUnwrap(try JSONSerialization.jsonObject(with: read) as? [String: Any])
    }

    func editedKeys(in record: UndoStepRecord) -> [String] {
        var result: [String] = []
        for op in record.step.ops where op.knownKind == .editJSON {
            result.append((op.keyPath ?? []).joined(separator: "."))
        }
        result.sort()
        return result
    }

    func undo(file: StaticString = #filePath, line: UInt = #line) {
        let workingFolder: URL = root
        let outcome: UndoOutcome = journal().undoNewest(resolveRoot: { _ in workingFolder }, places: UndoMemoryPlaces())
        guard case .undone = outcome else {
            XCTFail("Undo came to \(outcome)", file: file, line: line)
            return
        }
    }

    func redo(file: StaticString = #filePath, line: UInt = #line) {
        let workingFolder: URL = root
        let outcome: UndoOutcome = journal().redoNewest(resolveRoot: { _ in workingFolder }, places: UndoMemoryPlaces())
        guard case .redone = outcome else {
            XCTFail("Redo came to \(outcome)", file: file, line: line)
            return
        }
    }

    static var repositoryRoot: URL {
        return URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
    }

    static func sourceText(_ relativePath: String) throws -> String {
        return try String(contentsOf: repositoryRoot.appendingPathComponent(relativePath), encoding: .utf8)
    }

    // MARK: - 1: the settings

    func testFoundFoldersInTheSettingsAreOneStepOfOneEditPerMember() throws {
        let course: Course = try buildCourse()
        let made: Bool = try land(try line(["config": try configPart()]), in: course)

        XCTAssertTrue(made)
        let records: [UndoStepRecord] = try steps()
        XCTAssertEqual(records.count, 1, "one step")
        let record: UndoStepRecord = try XCTUnwrap(records.first)
        XCTAssertEqual(editedKeys(in: record), ["expandable", "shared_files", "shared_folders"])
        let values: [String: Any] = try settingsValues()
        XCTAssertEqual(values["shared_folders"] as? [String], ["Concepts", "Quizzes"])
        XCTAssertEqual(values["expandable"] as? [String], ["Concepts", "Quizzes"])
        XCTAssertEqual(values["shared_files"] as? [String], [])
        XCTAssertEqual(values["course_name"] as? String, "Introduction to Computer Science")
        XCTAssertEqual(values["section_numbers"] as? [Int], [1])
        let text: String = String(decoding: try bytes(at: "course_config.json"), as: UTF8.self)
        XCTAssertTrue(text.contains("    \"course_name\" : \"Introduction to Computer Science\",\n"),
                      "the teacher's spacing is kept: \(text)")
        XCTAssertEqual(course.configuration.values["shared_folders"] as? [String], ["Concepts", "Quizzes"],
                       "the app's copy follows the file")
    }

    // MARK: - 2: the folder notes

    func testTwoFolderNotesAreOneStepAndEachPageHoldsTheReportedText() throws {
        let course: Course = try buildCourse()
        let settingsBefore: Data = try bytes(at: "course_config.json")
        let made: Bool = try land(try line(["pages": try pagesPart()]), in: course)

        XCTAssertTrue(made)
        XCTAssertEqual(try steps().count, 1, "one step")
        XCTAssertEqual(try bytes(at: "Old Tests/index.md"),
                       Data((UndoPreviewFoundFoldersStepTests.oldTestsPage + UndoPreviewFoundFoldersStepTests.note).utf8))
        XCTAssertEqual(try bytes(at: "section1/Drafts/index.md"),
                       Data((UndoPreviewFoundFoldersStepTests.draftsPage + UndoPreviewFoundFoldersStepTests.note).utf8))
        XCTAssertEqual(try bytes(at: "course_config.json"), settingsBefore, "no settings named, none changed")
    }

    // MARK: - 3: changed since the line was printed

    func testSettingsChangedAfterTheLineMakeNoStepAndWriteNothing() throws {
        let course: Course = try buildCourse()
        let text: String = try line(["config": try configPart(), "pages": try pagesPart()])
        let changed: String = UndoPreviewFoundFoldersStepTests.settingsText
            .replacingOccurrences(of: "\"num_sections\" : 1", with: "\"num_sections\" : 1 ")
        try put(changed, at: "course_config.json")

        XCTAssertFalse(try land(text, in: course))
        XCTAssertEqual(try steps().count, 0, "no step")
        XCTAssertEqual(try bytes(at: "course_config.json"), Data(changed.utf8))
        XCTAssertEqual(try bytes(at: "Old Tests/index.md"), Data(UndoPreviewFoundFoldersStepTests.oldTestsPage.utf8))
        XCTAssertEqual(try bytes(at: "section1/Drafts/index.md"), Data(UndoPreviewFoundFoldersStepTests.draftsPage.utf8))
    }

    func testOnePageOfTwoChangedAfterTheLineMakesNoStepAndWritesNothing() throws {
        let course: Course = try buildCourse()
        let settingsBefore: Data = try bytes(at: "course_config.json")
        let text: String = try line(["config": try configPart(), "pages": try pagesPart()])
        let edited: String = UndoPreviewFoundFoldersStepTests.draftsPage + "A line typed meanwhile.\n"
        try put(edited, at: "section1/Drafts/index.md")

        XCTAssertFalse(try land(text, in: course))
        XCTAssertEqual(try steps().count, 0, "no step")
        XCTAssertEqual(try bytes(at: "course_config.json"), settingsBefore)
        XCTAssertEqual(try bytes(at: "Old Tests/index.md"), Data(UndoPreviewFoundFoldersStepTests.oldTestsPage.utf8))
        XCTAssertEqual(try bytes(at: "section1/Drafts/index.md"), Data(edited.utf8))
    }

    /// A page the teacher saves after it was compared and before the step
    /// is made: the step is planned from the bytes compared, so the door
    /// refuses it and the teacher's text stays.
    func testAPageSavedAfterTheComparisonIsNeverWrittenOver() throws {
        let course: Course = try buildCourse()
        let settingsBefore: Data = try bytes(at: "course_config.json")
        let text: String = try line(["config": try configPart(), "pages": try pagesPart()])
        let edited: String = UndoPreviewFoundFoldersStepTests.oldTestsPage + "Saved in that instant.\n"
        let pageURL: URL = courseURL.appendingPathComponent("Old Tests/index.md")
        PreviewSettingsStep.afterTheReadsAreCompared = {
            try? Data(edited.utf8).write(to: pageURL)
        }
        defer {
            PreviewSettingsStep.afterTheReadsAreCompared = nil
        }

        XCTAssertFalse(try land(text, in: course))
        XCTAssertEqual(try steps().count, 0, "no step")
        XCTAssertEqual(try bytes(at: "Old Tests/index.md"), Data(edited.utf8), "the teacher's text stays")
        XCTAssertEqual(try bytes(at: "course_config.json"), settingsBefore)
        XCTAssertEqual(try bytes(at: "section1/Drafts/index.md"), Data(UndoPreviewFoundFoldersStepTests.draftsPage.utf8))
    }

    // MARK: - 4: no line

    func testNoLineMakesNoStep() throws {
        let course: Course = try buildCourse()
        let runner: ScriptRunner = ScriptRunner()
        var handed: Int = 0
        let file: URL = reportFile
        runner.whenPreflightReports = { reported in
            handed += 1
            return PreviewSettingsStep.land(
                line: reported, file: file, in: course, by: UndoStepMaker.sheet(PreviewSettingsStep.actionKey)
            )
        }
        runner.receiveOutput("Building ICS3U Section 1\r\n")
        runner.receiveOutput("✅ Copied course_config.json\r\n")
        XCTAssertEqual(handed, 0)
        XCTAssertEqual(try steps().count, 0, "no step")
    }

    // MARK: - 4b: every page, however long (#899 U4d-5f)

    func testALongPageAndAShortPageLandInOneStep() throws {
        let course: Course = try buildCourse()
        let longPage: String = "---\ntitle: Unit overview\n---\n" + String(repeating: "Lesson notes, caf\u{e9}. ", count: 500)
        try put(longPage, at: "Old Tests/index.md")
        XCTAssertGreaterThan(longPage.utf8.count, 10_000)

        XCTAssertTrue(try land(try line(["pages": try pagesPart()]), in: course))
        XCTAssertEqual(try steps().count, 1, "one step")
        XCTAssertEqual(try bytes(at: "Old Tests/index.md"), Data((longPage + UndoPreviewFoundFoldersStepTests.note).utf8))
        XCTAssertEqual(try bytes(at: "section1/Drafts/index.md"),
                       Data((UndoPreviewFoundFoldersStepTests.draftsPage + UndoPreviewFoundFoldersStepTests.note).utf8))
    }

    func testASpliceInTheMiddleReplacesOnlyItsBytes() throws {
        let course: Course = try buildCourse()
        let page: String = "---\ntitle: R\u{e9}vision\n---\nOLD NOTE\nKept.\n"
        try put(page, at: "Old Tests/index.md")
        let from: Int = "---\ntitle: R\u{e9}vision\n---\n".utf8.count
        let entry: [String: Any] = [
            "path": "Old Tests/index.md",
            "readSha": PreviewSettingsStep.sha256Hex(try bytes(at: "Old Tests/index.md")),
            "from": from, "remove": "OLD NOTE\n".utf8.count, "insert": "Nouvelle note \u{e9}t\u{e9}\n",
        ]

        XCTAssertTrue(try land(try line(["pages": [entry]]), in: course))
        XCTAssertEqual(String(decoding: try bytes(at: "Old Tests/index.md"), as: UTF8.self),
                       "---\ntitle: R\u{e9}vision\n---\nNouvelle note \u{e9}t\u{e9}\nKept.\n")
    }

    func testManyPagesLandInOneStep() throws {
        let course: Course = try buildCourse()
        var entries: [[String: Any]] = []
        for number in 1...30 {
            let path: String = "Unit \(number)/index.md"
            try put("---\ntitle: Unit \(number)\n---\n" + String(repeating: "Notes. ", count: 600), at: path)
            entries.append(try noteAtTheEnd(of: path))
        }

        XCTAssertTrue(try land(try line(["pages": entries]), in: course))
        XCTAssertEqual(try steps().count, 1, "one step")
        for number in 1...30 {
            let text: String = String(decoding: try bytes(at: "Unit \(number)/index.md"), as: UTF8.self)
            XCTAssertTrue(text.hasSuffix(UndoPreviewFoundFoldersStepTests.note), "Unit \(number)")
        }
    }

    func testAnAccentedPageNameLandsInBothSpellings() throws {
        let course: Course = try buildCourse()
        let composed: String = "\u{c9}valuations/index.md"
        let decomposed: String = "Re\u{301}visions/index.md"
        try put("---\ntitle: \u{c9}valuations\n---\n", at: composed)
        try put("---\ntitle: Re\u{301}visions\n---\n", at: decomposed)

        XCTAssertTrue(try land(try line(["pages": [try noteAtTheEnd(of: composed), try noteAtTheEnd(of: decomposed)]]), in: course))
        XCTAssertEqual(try steps().count, 1, "one step")
        XCTAssertEqual(String(decoding: try bytes(at: composed), as: UTF8.self),
                       "---\ntitle: \u{c9}valuations\n---\n" + UndoPreviewFoundFoldersStepTests.note)
        XCTAssertEqual(String(decoding: try bytes(at: decomposed), as: UTF8.self),
                       "---\ntitle: Re\u{301}visions\n---\n" + UndoPreviewFoundFoldersStepTests.note)
    }

    func testASpliceThatDoesNotFitTheBytesReadMakesNoStepAndWritesNothing() throws {
        let course: Course = try buildCourse()
        let settingsBefore: Data = try bytes(at: "course_config.json")
        var tooFar: [String: Any] = try noteAtTheEnd(of: "Old Tests/index.md")
        tooFar["from"] = UndoPreviewFoundFoldersStepTests.oldTestsPage.utf8.count - 2
        tooFar["remove"] = 5
        let pages: [[String: Any]] = [try noteAtTheEnd(of: "section1/Drafts/index.md"), tooFar]

        XCTAssertFalse(try land(try line(["config": try configPart(), "pages": pages]), in: course))
        XCTAssertEqual(try steps().count, 0, "no step")
        XCTAssertEqual(try bytes(at: "course_config.json"), settingsBefore)
        XCTAssertEqual(try bytes(at: "Old Tests/index.md"), Data(UndoPreviewFoundFoldersStepTests.oldTestsPage.utf8))
        XCTAssertEqual(try bytes(at: "section1/Drafts/index.md"), Data(UndoPreviewFoundFoldersStepTests.draftsPage.utf8))
    }

    // MARK: - 5: Undo and Redo

    func testUndoPutsEverythingBackAndRedoLandsItAgainByteForByte() throws {
        let course: Course = try buildCourse()
        let settingsBefore: Data = try bytes(at: "course_config.json")
        XCTAssertTrue(try land(try line(["config": try configPart(), "pages": try pagesPart()]), in: course))
        let settingsAfter: Data = try bytes(at: "course_config.json")
        let oldTestsAfter: Data = try bytes(at: "Old Tests/index.md")
        let draftsAfter: Data = try bytes(at: "section1/Drafts/index.md")

        undo()
        // The settings by value: an `editJSON` is undone member by member,
        // and a member that was absent is taken out again (U4d-4 review,
        // LOW 2: members, not bytes). The pages byte for byte.
        let valuesBefore: NSDictionary = try XCTUnwrap(try JSONSerialization.jsonObject(with: settingsBefore) as? NSDictionary)
        XCTAssertEqual(try settingsValues() as NSDictionary, valuesBefore)
        XCTAssertEqual(try bytes(at: "Old Tests/index.md"), Data(UndoPreviewFoundFoldersStepTests.oldTestsPage.utf8))
        XCTAssertEqual(try bytes(at: "section1/Drafts/index.md"), Data(UndoPreviewFoundFoldersStepTests.draftsPage.utf8))

        redo()
        XCTAssertEqual(try bytes(at: "course_config.json"), settingsAfter)
        XCTAssertEqual(try bytes(at: "Old Tests/index.md"), oldTestsAfter)
        XCTAssertEqual(try bytes(at: "section1/Drafts/index.md"), draftsAfter)
    }

    // MARK: - 6: the arguments

    func testTheAppsPreviewsCarryTheFlagAndADeploysBuildNever() throws {
        let flag: String = "--report-preflight-changes"
        XCTAssertEqual(PreviewSettingsStep.reportFlag, flag)
        // The flag, then a new file in the working folder's builds folder
        // (under the test bundle's builds root), never in the working folder.
        let builds: String = BuildOutputLocation.buildsFolder(forWorkingFolder: root).path + "/"
        XCTAssertTrue(builds.hasPrefix(BuildOutputLocation.buildsRoot.path + "/"), builds)
        let first: URL = PreviewSettingsStep.newReportFile(forWorkingFolder: root)
        let second: URL = PreviewSettingsStep.newReportFile(forWorkingFolder: root)
        XCTAssertNotEqual(first, second, "a new file for every run")
        let button: [String] = PreviewSettingsStep.appPreviewArguments(["ICS3U", "1", "--port", "8081"], reportFile: first)
        XCTAssertEqual(Array(button.prefix(4)), ["ICS3U", "1", "--port", "8081"])
        guard button.count == 6 else {
            return XCTFail("the flag and the file: \(button)")
        }
        XCTAssertEqual(button[4], flag)
        XCTAssertEqual(button[5], first.path)
        XCTAssertTrue(button[5].hasPrefix(builds), button[5])
        XCTAssertFalse(button[5].hasPrefix(root.path + "/"), "never inside the working folder")
        XCTAssertTrue(PreviewSettingsStep.isAReportFile(named: first.lastPathComponent))
        let assistant: [String] = PreviewSettingsStep.appPreviewArguments(
            MultiDestinationDeployRunner.buildArguments(
                courseCode: "ICS3U", sectionNumber: 1, unattended: true, forADeploy: false
            ),
            reportFile: second
        )
        XCTAssertEqual(Array(assistant.suffix(2)), [flag, second.path], "\(assistant)")
        let deploy: [String] = MultiDestinationDeployRunner.buildArguments(
            courseCode: "ICS3U", sectionNumber: 1, unattended: true, forADeploy: true
        )
        XCTAssertEqual(deploy, ["ICS3U", "1", "--build-only", "--non-interactive", "--for-deploy"])

        let section: String = try UndoPreviewFoundFoldersStepTests.sourceText(
            "mac-app/QuartzTeachers/Views/Section/SectionDetailView.swift"
        )
        XCTAssertTrue(section.contains("arguments: PreviewSettingsStep.appPreviewArguments("),
                      "the Preview button passes the flag through the one helper")
        let assist: String = try UndoPreviewFoundFoldersStepTests.sourceText(
            "mac-app/QuartzTeachers/Models/Assist/AssistSiteWork.swift"
        )
        XCTAssertTrue(assist.contains("arguments: PreviewSettingsStep.appPreviewArguments("),
                      "the assistant's rebuild passes the flag through the one helper")
        let deployRunner: String = try UndoPreviewFoundFoldersStepTests.sourceText(
            "mac-app/QuartzTeachers/Scripting/MultiDestinationDeployRunner.swift"
        )
        // Since #1071 D3b a deploy's build carries the flag too, through
        // the same helper, and its report lands in the deploy's step
        // (UndoDeployPreflightTests); the name of this test is kept for
        // the rows that cite it.
        XCTAssertTrue(deployRunner.contains("PreviewSettingsStep.appPreviewArguments(buildArguments, reportFile: reportFile)"),
                      "a deploy's build passes the flag through the one helper")
    }

    // MARK: - 7: through the runner

    func testTheLineIsHiddenFromTheConsoleAndHandedOverOnce() throws {
        let runner: ScriptRunner = ScriptRunner()
        var handed: [String] = []
        runner.whenPreflightReports = { reported in
            handed.append(reported)
            return nil
        }
        let text: String = try line(["pages": [["path": "Old Tests/index.md", "readSha": "a", "from": 0, "remove": 0, "insert": "x"]]])
        XCTAssertLessThan(text.count, 120, "the line names only the file's SHA-256")
        let middle: String.Index = text.index(text.startIndex, offsetBy: 20)
        runner.receiveOutput("Building ICS3U Section 1\r\n")
        runner.receiveOutput(String(text[text.startIndex..<middle]))
        runner.receiveOutput(String(text[middle...]) + "\r\n")
        runner.receiveOutput("ok\r\n")
        runner.receiveOutput(text + "\r\n")
        let shown: String = runner.transcript.displayText
        XCTAssertFalse(shown.contains("PLANTOIR_PREFLIGHT_CHANGES"), shown)
        XCTAssertTrue(shown.contains("Building ICS3U Section 1"), shown)
        XCTAssertEqual(handed, [text], "once per run, the whole line")
    }

    // MARK: - 8: one prefix

    func testThePrefixIsTheBuildersOwn() throws {
        let builder: String = try UndoPreviewFoundFoldersStepTests.sourceText("scripts/build_site.py")
        XCTAssertTrue(builder.contains("PREFLIGHT_CHANGES_MARKER = \"" + PreviewSettingsStep.markerPrefix + "\"\n"))
        XCTAssertEqual(PreviewSettingsStep.markerPrefix, "PLANTOIR_PREFLIGHT_CHANGES:")
    }
}
