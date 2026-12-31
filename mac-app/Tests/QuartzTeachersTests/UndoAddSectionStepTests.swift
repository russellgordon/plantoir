import XCTest
@testable import QuartzTeachers

/// U4d-2 of #899: Add Section (`SectionAdder.addSection`, the call
/// `AddSectionSheet.performAdd` makes) lands as ONE step, planned whole
/// before anything is written.
///
/// The new section's folder is one made folder (`createTree`) holding every
/// folder and file today's code made: its lowest sibling section's tree,
/// each Markdown page rewritten as `replicateMarkdownFile` rewrote it, then
/// the landing page and the per-section folders and files from their
/// templates where the sibling lacked them. Each course-level page given
/// the new section's keys is a write planned from the text read at plan
/// time, and the section numbers are one `editJSON` of the settings. The
/// `sectionAdded` trail line is written after the step, only for a section
/// that landed.
///
/// The course sits in `courses/` of a working folder of its own, with the
/// list in a folder of its own and the door live, so every step is
/// recorded and can be read back, undone and redone.
@MainActor
final class UndoAddSectionStepTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = FileManager.default.temporaryDirectory

    var listFolder: URL = FileManager.default.temporaryDirectory

    var madeFolders: [URL] = []

    var previousTrail: ProblemReportStore = ActivityTrail.store

    /// The one moment every test's section is created at.
    let created: String = "2026-09-25T07:00:00.000-0400"

    static let siblingIndex: String = "---\ntitle: Grade 11 Introduction to Computer Science, Section 1\n"
        + "created: 2026-08-10T14:30:00.000-0400\npublish: true\n---\n# Most Recent Class\n"

    static let siblingClassesIndex: String = "---\ntitle: All Classes\ncreated: 2026-08-10T14:30:00.000-0400\n"
        + "publish: true\n---\nClasses.\n"

    static let siblingDayOne: String = "---\ntitle: Unit 1, Day 1\npublish: true\n"
        + "created: 2026-09-08T07:00:00.000+0000\n---\n## Agenda\n"

    static let siblingSnippets: String = "---\ntitle: Snippets\ncreated: 2026-08-10T14:30:00.000-0400\n"
        + "publish: true\n---\nMine.\n"

    static let keyedLoops: String = "---\ntitle: Loops\ncreatedSection1: 2026-09-08T07:00:00.000-0400\n"
        + "publishForSection1: false\n---\nBody.\n"

    static let plainPage: String = "---\ntitle: Plain\ncreated: 2026-09-08T07:00:00.000-0400\n---\nBody.\n"

    // MARK: - Computed properties

    var courseURL: URL {
        return root.appendingPathComponent("courses/ICS3U", isDirectory: true)
    }

    var sectionTwoURL: URL {
        return courseURL.appendingPathComponent("section2", isDirectory: true)
    }

    var loopsURL: URL {
        return courseURL.appendingPathComponent("Concepts/Loops.md")
    }

    var configURL: URL {
        return courseURL.appendingPathComponent("course_config.json")
    }

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        let unique: String = UUID().uuidString
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-add-section-\(unique)", isDirectory: true)
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-add-section-list-\(unique)", isDirectory: true)
        madeFolders.append(root)
        madeFolders.append(listFolder)
        try FileManager.default.createDirectory(at: courseURL, withIntermediateDirectories: true)
        UndoJournalLocation.folderOverride = listFolder
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent(".trail"))
    }

    override func tearDown() async throws {
        SectionAdder.afterThePlanIsRead = nil
        UndoJournalLocation.folderOverride = nil
        ActivityTrail.store = previousTrail
        for folder in madeFolders {
            try? FileManager.default.removeItem(at: folder)
        }
    }

    // MARK: - Helpers

    /// Writes `text` at a path inside the course, making its folders.
    func put(_ text: String, at relativePath: String) throws {
        try put(bytes: Data(text.utf8), at: relativePath)
    }

    func put(bytes data: Data, at relativePath: String) throws {
        let url: URL = courseURL.appendingPathComponent(relativePath)
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try data.write(to: url)
    }

    /// A course `ICS3U` with section 1, two per-section folders and two
    /// per-section files, a course-level page carrying `createdSection1` and
    /// a plain one. With a sibling, section 1 holds its landing page, `All
    /// Classes` with a class page, `Snippets.md` and an empty folder, but no
    /// `Notes` folder and no `Private Notes.md`, so those come from the
    /// templates.
    func buildCourse(withSibling: Bool = true) throws -> Course {
        let configuration: [String: Any] = [
            "course_code": "ICS3U",
            "course_name": "Introduction to Computer Science",
            "section_numbers": [1],
            "num_sections": 1,
            "per_section_folders": ["All Classes", "Notes"],
            "per_section_files": ["Snippets.md", "Private Notes.md"],
        ]
        let data: Data = try JSONSerialization.data(withJSONObject: configuration, options: [.prettyPrinted, .sortedKeys])
        try data.write(to: configURL)
        if withSibling {
            try put(UndoAddSectionStepTests.siblingIndex, at: "section1/index.md")
            try put(UndoAddSectionStepTests.siblingClassesIndex, at: "section1/All Classes/index.md")
            try put(UndoAddSectionStepTests.siblingDayOne, at: "section1/All Classes/Unit 1, Day 1.md")
            try put(UndoAddSectionStepTests.siblingSnippets, at: "section1/Snippets.md")
            try FileManager.default.createDirectory(
                at: courseURL.appendingPathComponent("section1/Empty Folder"), withIntermediateDirectories: true
            )
        }
        try put(UndoAddSectionStepTests.keyedLoops, at: "Concepts/Loops.md")
        try put(UndoAddSectionStepTests.plainPage, at: "Concepts/Plain.md")
        let loaded: CourseConfiguration = try CourseConfiguration(contentsOf: configURL)
        return Course(code: "ICS3U", directoryURL: courseURL, configuration: loaded)
    }

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    /// Every step on the list, oldest first.
    func steps() throws -> [UndoStepRecord] {
        let fold: UndoFold = try journal().read()
        var records: [UndoStepRecord] = []
        for (_, record) in fold.records {
            records.append(record)
        }
        records.sort { first, second in
            return first.step.seq < second.step.seq
        }
        return records
    }

    /// The one step on the list, failing when there is not exactly one.
    func theOneStep(file: StaticString = #filePath, line: UInt = #line) throws -> UndoStepRecord {
        let records: [UndoStepRecord] = try steps()
        XCTAssertEqual(records.count, 1, "steps on the list", file: file, line: line)
        return try XCTUnwrap(records.last, file: file, line: line)
    }

    /// The paths of the ops of one kind, in op order.
    func paths(of kind: UndoOpKind, in record: UndoStepRecord) -> [String] {
        var result: [String] = []
        for op in record.step.ops where op.knownKind == kind {
            result.append(op.path ?? "")
        }
        return result
    }

    /// The pages the step changes in place, each once: a page whose
    /// front matter alone changes is recorded as `editLine` ops, one per
    /// entry, and any other as one `writeFile` (the door's own rule,
    /// `JournaledWrite.ops(for:)`).
    func pagesChanged(in record: UndoStepRecord) -> [String] {
        var result: [String] = []
        for op in record.step.ops where op.knownKind == .editLine || op.knownKind == .writeFile {
            let path: String = op.path ?? ""
            if !result.contains(path) {
                result.append(path)
            }
        }
        result.sort()
        return result
    }

    /// The key paths of the `editJSON` ops, joined by dots.
    func editedKeys(in record: UndoStepRecord) -> [String] {
        var result: [String] = []
        for op in record.step.ops where op.knownKind == .editJSON {
            result.append((op.path ?? "") + " " + (op.keyPath ?? []).joined(separator: "."))
        }
        return result
    }

    /// Every folder and every file's bytes under a folder, by path inside it.
    func tree(at folder: URL) -> (folders: [String], files: [String: Data]) {
        var folders: [String] = []
        var files: [String: Data] = [:]
        guard let walker = FileManager.default.enumerator(atPath: folder.path) else {
            return (folders, files)
        }
        while let relative = walker.nextObject() as? String {
            let url: URL = folder.appendingPathComponent(relative)
            var isFolder: ObjCBool = false
            if FileManager.default.fileExists(atPath: url.path, isDirectory: &isFolder) {
                if isFolder.boolValue {
                    folders.append(relative)
                } else {
                    files[relative] = (try? Data(contentsOf: url)) ?? Data()
                }
            }
        }
        folders.sort()
        return (folders, files)
    }

    func trailText() -> String {
        return ActivityTrail.store.activityText(includingPrompts: true)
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

    /// The template page today's code writes for a per-section folder the
    /// sibling lacked.
    func folderTemplate(_ folderName: String, course: Course) -> String {
        let frontmatter: String = SectionAdder.scaffoldFrontmatter(
            sibling: nil, replacingTitleWith: nil, fallbackTitle: folderName, created: created
        )
        return "---\n\(frontmatter)\n---\n"
            + "This is the **\(folderName)** folder. Add Markdown files to this folder to build out your site."
    }

    /// The template page today's code writes for a per-section file the
    /// sibling lacked.
    func fileTemplate(_ fileName: String, unpublished: Bool) -> String {
        let frontmatter: String = SectionAdder.scaffoldFrontmatter(
            sibling: nil, replacingTitleWith: nil,
            fallbackTitle: fileName.replacingOccurrences(of: ".md", with: ""),
            fallbackIsDraft: unpublished, created: created
        )
        let body: String = unpublished
            ? "This is the per-section file **\(fileName)**. It is marked `publish: false`, so it stays out of the built site — a private place for your own notes."
            : "This is the per-section file **\(fileName)**."
        return "---\n\(frontmatter)\n---\n\(body)"
    }

    // MARK: - 1: one step

    /// 1. Section 2 added beside section 1: ONE step, made by the sheet as
    /// `addSection`, holding the course: one `createTree` at the section's
    /// folder whose listing is exactly what today's code makes (written out
    /// here), the course-level page given keys (its two new entries, as
    /// `editLine` ops), and the
    /// settings' `section_numbers` as `editJSON`; the trail line after it.
    /// MUST FAIL with the settings written by `configuration.write(to:)`.
    func testAddSectionIsOneStep() throws {
        let course: Course = try buildCourse()
        try SectionAdder.addSection(2, to: course, created: created)

        let record: UndoStepRecord = try theOneStep()
        XCTAssertEqual(record.phase, .done)
        XCTAssertEqual(record.step.action?.key, "addSection")
        XCTAssertEqual(record.step.madeBy, "sheet")
        XCTAssertEqual(record.step.course, "ICS3U")
        XCTAssertEqual(record.step.holds, "course")
        XCTAssertEqual(paths(of: .createTree, in: record), ["courses/ICS3U/section2"])
        // The record of pages as they came too: a page was made from a template (#1194).
        XCTAssertEqual(
            pagesChanged(in: record), ["courses/ICS3U/.internal/pages-as-they-came.json", "courses/ICS3U/Concepts/Loops.md"]
        )
        XCTAssertTrue(
            editedKeys(in: record).contains("courses/ICS3U/course_config.json section_numbers"),
            "\(editedKeys(in: record))"
        )

        let title: String = SectionAdder.sectionTitle(for: course, sectionNumber: 2)
        let expectedFiles: [String: String] = [
            "index.md": "---\ntitle: \(FolderScaffold.frontmatterTitle(title))\ncreated: \(created)\n"
                + "publish: true\n---\n# Most Recent Class\n",
            "All Classes/index.md": UndoAddSectionStepTests.siblingClassesIndex,
            "All Classes/Unit 1, Day 1.md": UndoAddSectionStepTests.siblingDayOne,
            "Snippets.md": "---\ntitle: Snippets\ncreated: \(created)\npublish: true\n---\nMine.\n",
            "Notes/index.md": folderTemplate("Notes", course: course),
            "Private Notes.md": fileTemplate("Private Notes.md", unpublished: true),
        ]
        let made: (folders: [String], files: [String: Data]) = tree(at: sectionTwoURL)
        XCTAssertEqual(made.folders, ["All Classes", "Empty Folder", "Notes"])
        XCTAssertEqual(made.files.keys.sorted(), expectedFiles.keys.sorted())
        for (path, text) in expectedFiles {
            XCTAssertEqual(
                String(decoding: made.files[path] ?? Data(), as: UTF8.self), text, "\(path) is not what today's code makes"
            )
        }

        let loops: String = try String(contentsOf: loopsURL, encoding: .utf8)
        XCTAssertEqual(
            loops,
            "---\ntitle: Loops\ncreatedSection1: 2026-09-08T07:00:00.000-0400\npublishForSection1: false\n"
                + "createdSection2: \(created)\npublishForSection2: false\n---\nBody.\n"
        )
        let reloaded: CourseConfiguration = try CourseConfiguration(contentsOf: configURL)
        XCTAssertEqual(reloaded.sectionNumbers, [1, 2])
        XCTAssertEqual(course.configuration.sectionNumbers, [1, 2], "the course's own copy follows the file")
        XCTAssertTrue(trailText().contains(SectionAdder.trailLine(sectionNumber: 2, pagesGivenKeys: 1)), trailText())
    }

    // MARK: - 2: no sibling

    /// 2. No sibling section on disk: the landing page and the per-section
    /// folders and files from their templates, all in the one `createTree`.
    func testWithNoSiblingTheTemplatesAreInTheOneTree() throws {
        let course: Course = try buildCourse(withSibling: false)
        try SectionAdder.addSection(2, to: course, created: created)

        let record: UndoStepRecord = try theOneStep()
        XCTAssertEqual(paths(of: .createTree, in: record), ["courses/ICS3U/section2"])
        let made: (folders: [String], files: [String: Data]) = tree(at: sectionTwoURL)
        XCTAssertEqual(made.folders, ["All Classes", "Notes"])
        XCTAssertEqual(
            made.files.keys.sorted(),
            ["All Classes/index.md", "Notes/index.md", "Private Notes.md", "Snippets.md", "index.md"]
        )
        let title: String = SectionAdder.sectionTitle(for: course, sectionNumber: 2)
        let indexFrontmatter: String = SectionAdder.scaffoldFrontmatter(
            sibling: nil, replacingTitleWith: title, created: created
        )
        XCTAssertEqual(String(decoding: made.files["index.md"] ?? Data(), as: UTF8.self), "---\n\(indexFrontmatter)\n---")
        XCTAssertEqual(
            String(decoding: made.files["All Classes/index.md"] ?? Data(), as: UTF8.self),
            folderTemplate("All Classes", course: course)
        )
        XCTAssertEqual(
            String(decoding: made.files["Snippets.md"] ?? Data(), as: UTF8.self),
            fileTemplate("Snippets.md", unpublished: false)
        )
    }

    // MARK: - 3: a folder in the way

    /// 3. A folder already at the section's place: today's `folderInTheWay`
    /// error, nothing planned, no step, nothing written.
    func testAFolderInTheWayStopsItBeforeAnythingIsPlanned() throws {
        let course: Course = try buildCourse()
        try put("Theirs.\n", at: "section2/theirs.md")
        let configBefore: Data = try Data(contentsOf: configURL)

        XCTAssertThrowsError(try SectionAdder.addSection(2, to: course, created: created)) { error in
            guard case SectionAdder.Problem.folderInTheWay(let code, let number) = error else {
                XCTFail("wanted folderInTheWay, got \(error)")
                return
            }
            XCTAssertEqual(code, "ICS3U")
            XCTAssertEqual(number, 2)
        }
        XCTAssertEqual(try steps().count, 0, "a step for an add that was stopped")
        XCTAssertEqual(tree(at: sectionTwoURL).files.keys.sorted(), ["theirs.md"])
        XCTAssertEqual(try String(contentsOf: loopsURL, encoding: .utf8), UndoAddSectionStepTests.keyedLoops)
        XCTAssertEqual(try Data(contentsOf: configURL), configBefore)
        XCTAssertFalse(trailText().contains("added section"), trailText())
    }

    // MARK: - 4: a page changed after the plan

    /// 4. A course-level page changed by another program after the plan
    /// read it and before the step, in a way the step's own change meets
    /// (it gave the page a section 2 date of its own, as another window
    /// adding the same section would, and edited the body): nothing
    /// changed anywhere (no section
    /// folder, no keys, the settings as they were), no step applied, no
    /// trail line. MUST FAIL with the folder made before the step, with the
    /// page planned by `write(_:to:)` (which reads its before only when it
    /// is planned, so the change would be written over), or with the trail
    /// line written before the step.
    func testAPageChangedAfterThePlanChangesNothing() throws {
        let course: Course = try buildCourse()
        let configBefore: Data = try Data(contentsOf: configURL)
        let theirs: String = "---\ntitle: Loops\ncreatedSection1: 2026-09-08T07:00:00.000-0400\n"
            + "publishForSection1: false\ncreatedSection2: 2026-09-30T07:00:00.000-0400\n---\nTheir edit.\n"
        let loops: URL = loopsURL
        SectionAdder.afterThePlanIsRead = {
            try? Data(theirs.utf8).write(to: loops)
        }

        XCTAssertThrowsError(try SectionAdder.addSection(2, to: course, created: created))
        XCTAssertFalse(FileManager.default.fileExists(atPath: sectionTwoURL.path), "a section folder was left behind")
        XCTAssertEqual(try String(contentsOf: loopsURL, encoding: .utf8), theirs, "the other program's edit was written over")
        XCTAssertEqual(try Data(contentsOf: configURL), configBefore, "the settings changed")
        XCTAssertEqual(course.configuration.sectionNumbers, [1], "the course's own copy kept a section that never landed")
        for record in try steps() {
            XCTAssertNotEqual(record.phase, .done, "a step was applied")
        }
        XCTAssertFalse(trailText().contains("added section"), trailText())
    }

    // MARK: - 5: bytes that are not text

    /// 5. A picture inside the sibling section, and a Markdown page that is
    /// not UTF-8: both carried byte for byte in the one tree.
    func testFilesThatAreNotTextAreCarriedByteForByte() throws {
        let course: Course = try buildCourse()
        let picture: Data = Data([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0xFF, 0xFE])
        let notText: Data = Data([0x2D, 0x2D, 0x2D, 0x0A, 0xFF, 0xFE, 0x00, 0x0A])
        try put(bytes: picture, at: "section1/Pictures/photo.png")
        try put(bytes: notText, at: "section1/Odd.md")

        try SectionAdder.addSection(2, to: course, created: created)

        let record: UndoStepRecord = try theOneStep()
        XCTAssertEqual(paths(of: .createTree, in: record), ["courses/ICS3U/section2"])
        let made: (folders: [String], files: [String: Data]) = tree(at: sectionTwoURL)
        XCTAssertEqual(made.files["Pictures/photo.png"], picture)
        XCTAssertEqual(made.files["Odd.md"], notText)
    }

    // MARK: - 6: Undo and Redo

    /// 6. Undo leaves the course exactly as before (no section folder, the
    /// pages and settings as they were); Redo makes it again byte for byte.
    func testUndoTakesTheSectionAwayAndRedoMakesItAgain() throws {
        let course: Course = try buildCourse()
        // A course has its record of pages as they came from when it is made (#1194).
        try put("{\n  \"digests\": [\n    \"\(String(repeating: "0", count: 64))\"\n  ]\n}\n", at: ".internal/pages-as-they-came.json")
        let before: (folders: [String], files: [String: Data]) = tree(at: courseURL)
        try SectionAdder.addSection(2, to: course, created: created)
        let added: (folders: [String], files: [String: Data]) = tree(at: courseURL)
        XCTAssertNotEqual(added.files.count, before.files.count)

        undo()
        let undone: (folders: [String], files: [String: Data]) = tree(at: courseURL)
        XCTAssertEqual(undone.folders, before.folders, "Undo did not leave the course's folders as they were")
        var undoneFiles: [String: Data] = undone.files
        var beforeFiles: [String: Data] = before.files
        let undoneSettings: Data? = undoneFiles.removeValue(forKey: "course_config.json")
        let beforeSettings: Data? = beforeFiles.removeValue(forKey: "course_config.json")
        XCTAssertEqual(undoneFiles, beforeFiles, "Undo did not leave the course's files as they were")
        // The settings by value: Undo moves each member back by the door's
        // member rule, which writes a value compactly (U4a).
        let undoneValues: NSDictionary? = try JSONSerialization.jsonObject(with: undoneSettings ?? Data()) as? NSDictionary
        let beforeValues: NSDictionary? = try JSONSerialization.jsonObject(with: beforeSettings ?? Data()) as? NSDictionary
        XCTAssertEqual(undoneValues, beforeValues, "Undo did not leave the settings as they were")
        redo()
        let redone: (folders: [String], files: [String: Data]) = tree(at: courseURL)
        XCTAssertEqual(redone.folders, added.folders)
        XCTAssertEqual(redone.files, added.files, "Redo did not make the section again byte for byte")
    }

    // MARK: - 7: the counts and the words

    /// 7. The counts `extendCourseLevelPages` gave the trail, and its words,
    /// are today's: a page given keys, a page whose setting runs onto the
    /// line below kept hidden and counted apart, a plain page left alone.
    func testTheCountsAndTheTrailLineAreTodays() throws {
        let course: Course = try buildCourse()
        let held: String = "---\ntitle: Held\ncreatedSection1: 2026-09-08T07:00:00.000-0400\n"
            + "publishForSection1:\n  false\n---\nBody.\n"
        try put(held, at: "Concepts/Held.md")

        try SectionAdder.addSection(2, to: course, created: created)

        let record: UndoStepRecord = try theOneStep()
        XCTAssertEqual(
            pagesChanged(in: record), [
                "courses/ICS3U/.internal/pages-as-they-came.json", "courses/ICS3U/Concepts/Held.md",
                "courses/ICS3U/Concepts/Loops.md",
            ]
        )
        XCTAssertEqual(
            try String(contentsOf: courseURL.appendingPathComponent("Concepts/Plain.md"), encoding: .utf8),
            UndoAddSectionStepTests.plainPage
        )
        let line: String = SectionAdder.trailLine(sectionNumber: 2, pagesGivenKeys: 2, pagesKeptHiddenUnreadable: 1)
        XCTAssertEqual(
            line,
            "added section 2; 2 pages shared by every section given a date and a published-or-hidden setting for it; "
                + "1 of them was kept hidden because its setting for the other sections could not be read"
        )
        XCTAssertTrue(trailText().contains(line), trailText())
        XCTAssertTrue(trailText().contains("ICS3U/2"), trailText())
    }
}
