import XCTest
@testable import QuartzTeachers

/// What the assistant adds goes into the Curriculum connection the page has,
/// in that connection's own form, and never makes a second one (#1070,
/// rulings 145 and 234).
///
/// The cases are `contracts/shared-rules.json` →
/// `curriculumRules.connectionForms.assistant`, put through the two real tools
/// on real files.
@MainActor
final class AssistAddsToTheConnectionTests: XCTestCase {

    // MARK: - Stored properties

    /// The undo list of this test's own.
    var listFolder: URL = FileManager.default.temporaryDirectory

    // MARK: - Setting up

    override func setUp() async throws {
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("adds-to-the-connection-list-\(UUID().uuidString)", isDirectory: true)
        UndoJournalLocation.folderOverride = listFolder
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        if FileManager.default.fileExists(atPath: listFolder.path) {
            try FileManager.default.removeItem(at: listFolder)
        }
    }

    // MARK: - Functions

    private func assistantRules() throws -> [String: Any] {
        let url: URL = FolderIdentityTests.repositoryRoot().appendingPathComponent("contracts/shared-rules.json")
        let all: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any]
        )
        let rules: [String: Any] = try XCTUnwrap(all["curriculumRules"] as? [String: Any])
        let forms: [String: Any] = try XCTUnwrap(rules["connectionForms"] as? [String: Any])
        return try XCTUnwrap(forms["assistant"] as? [String: Any])
    }

    /// A course with three expectations, and nothing else in it. The section's
    /// own window makes the change: an outside assistant's is never on the list.
    private func makeCourse() throws -> AssistFixture.Made {
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: .local, curriculumFolders: ["Curriculum"])
        let folder: URL = made.course.directoryURL.appendingPathComponent("Curriculum")
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        for code in ["A1.1", "B1.1", "B1.2"] {
            try Data("share findings clearly ^text\n".utf8).write(to: folder.appendingPathComponent(code + ".md"))
        }
        return made
    }

    private func record(_ value: Any, under key: String, in course: Course) throws {
        try AssistCurriculumMentionsTests.rewriteSettings({ values in
            var changed: [String: Any] = values
            changed[key] = value
            return changed
        }, at: course.configFileURL)
    }

    private func occurrences(of needle: String, in text: String) -> Int {
        return text.components(separatedBy: needle).count - 1
    }

    /// Every file of the working folder with its bytes.
    private func everyFile(in root: URL) throws -> [String: Data] {
        var files: [String: Data] = [:]
        for path in try FileManager.default.subpathsOfDirectory(atPath: root.path) {
            let url: URL = root.appendingPathComponent(path)
            var isFolder: ObjCBool = false
            if FileManager.default.fileExists(atPath: url.path, isDirectory: &isFolder), !isFolder.boolValue {
                files[path] = try Data(contentsOf: url)
            }
        }
        return files
    }

    /// The steps on this test's undo list, which is not made until the first.
    private func steps() throws -> Int {
        if !FileManager.default.fileExists(atPath: listFolder.path) {
            return 0
        }
        return try UndoJournal(folderURL: listFolder).read().stepsOnTheList.count
    }

    private func undo(in root: URL, _ name: String) {
        let outcome: UndoOutcome = UndoJournal(folderURL: listFolder)
            .undoNewest(resolveRoot: { _ in root }, places: UndoMemoryPlaces())
        guard case .undone = outcome else {
            XCTFail("\(name): Undo came to \(outcome)")
            return
        }
    }

    private func redo(in root: URL, _ name: String) {
        let outcome: UndoOutcome = UndoJournal(folderURL: listFolder)
            .redoNewest(resolveRoot: { _ in root }, places: UndoMemoryPlaces())
        guard case .redone = outcome else {
            XCTFail("\(name): Redo came to \(outcome)")
            return
        }
    }

    /// The page's bytes are this text's, said as text when they are not.
    private func assertThePage(at url: URL, holds text: String, _ name: String, line: UInt = #line) throws {
        let onDisk: Data = try Data(contentsOf: url)
        XCTAssertTrue(
            onDisk == Data(text.utf8),
            "\(name)\nexpected:\n\(text)\non the disk:\n\(String(decoding: onDisk, as: UTF8.self))", line: line
        )
    }

    // MARK: - Tests

    /// Every `assistant.cases` row on a real page of a course whose setting is
    /// the row's: what is written, then Undo, then Redo, each to the byte. The
    /// answer speaks of the markers only when they were put in: a connection
    /// that was there may have none.
    func testEveryAssistantCaseIsWrittenUndoneAndRedoneToTheByte() async throws {
        let cases: [[String: Any]] = try XCTUnwrap(try assistantRules()["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 15)
        let made: AssistFixture.Made = try makeCourse()
        for (index, one) in cases.enumerated() {
            let name: String = try XCTUnwrap(one["name"] as? String)
            let text: String = try XCTUnwrap(one["text"] as? String)
            let after: String = try XCTUnwrap(one["after"] as? String)
            let codes: [String] = try XCTUnwrap(one["codes"] as? [String])
            let title: String = "Case \(index + 1)"
            let page: URL = made.course.directoryURL.appendingPathComponent("Concepts/\(title).md")
            try record(try XCTUnwrap(one["setting"]), under: "curriculum_connections", in: made.course)
            try Data(text.utf8).write(to: page)

            let asked: [String: Any] = ["page": title, "codes": codes.joined(separator: ", ")]
            let planned: AssistToolOutcome = await AssistFixture.run("plan_curriculum_mentions", with: asked, on: made.runner)
            XCTAssertTrue(planned.isPlan, "\(name): \(planned.summary)")
            try assertThePage(at: page, holds: text, name + ", planned")
            let added: AssistToolOutcome = await AssistFixture.run("add_curriculum_mentions", with: asked, on: made.runner)
            try assertThePage(at: page, holds: after, name)

            let start: String = FolderScaffold.curriculumBlockStart
            let madeAConnection: Bool = occurrences(of: start, in: after) > occurrences(of: start, in: text)
            XCTAssertEqual(
                planned.detail.contains(AssistCurriculumMentionsPlan.theyJoinTheConnection), !madeAConnection, name
            )
            XCTAssertEqual(
                added.detail.contains(AssistCurriculumMentions.wrappedInTheMarkers), madeAConnection,
                "\(name): \(added.detail)"
            )

            undo(in: made.root, name)
            try assertThePage(at: page, holds: text, name + ", undone")
            redo(in: made.root, name)
            try assertThePage(at: page, holds: after, name + ", redone")
        }
    }

    /// Every `assistant.classPageCases` row, through both tools: on a class
    /// page each answers ruling 145's sentence and nothing else happens, no
    /// copy of the course, no step, no write, and the plan offers no Go. Any
    /// other page is written to.
    func testEveryClassPageCaseIsRefusedByBothToolsWithNothingDone() async throws {
        let rules: [String: Any] = try assistantRules()
        let refusal: String = AssistWording.curriculumConnectionsGoOnActivities
        XCTAssertEqual(rules["onAClassPage"] as? String, refusal)
        let cases: [[String: Any]] = try XCTUnwrap(rules["classPageCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 4)
        for one in cases {
            let path: String = try XCTUnwrap(one["path"] as? String)
            let isRefused: Bool = try XCTUnwrap(one["refused"] as? Bool)
            let made: AssistFixture.Made = try makeCourse()
            try record(try XCTUnwrap(one["classFolders"]), under: "per_section_folders", in: made.course)
            // So that the folder is spelled on the disk as the row spells it.
            try FileManager.default.removeItem(at: made.course.directoryURL.appendingPathComponent("section1/All Classes"))
            let page: URL = made.course.directoryURL.appendingPathComponent(path)
            try FileManager.default.createDirectory(
                at: page.deletingLastPathComponent(), withIntermediateDirectories: true
            )
            try Data("Words.\n".utf8).write(to: page)
            let before: [String: Data] = try everyFile(in: made.root)
            let stepsBefore: Int = try steps()

            let asked: [String: Any] = ["page": path, "codes": "A1.1"]
            let planned: AssistToolOutcome = await AssistFixture.run("plan_curriculum_mentions", with: asked, on: made.runner)
            XCTAssertEqual(try everyFile(in: made.root), before, path)
            let added: AssistToolOutcome = await AssistFixture.run("add_curriculum_mentions", with: asked, on: made.runner)

            if isRefused {
                for answer in [planned, added] {
                    XCTAssertEqual(answer.summary, refusal, path)
                    XCTAssertEqual(answer.detail, refusal, path)
                    XCTAssertFalse(answer.isPlan, path)
                }
                XCTAssertNil(made.runner.conversationBackupURL, path)
                XCTAssertEqual(try steps(), stepsBefore, path)
                XCTAssertEqual(try everyFile(in: made.root), before, path)
            } else {
                XCTAssertTrue(planned.isPlan, "\(path): \(planned.summary)")
                XCTAssertTrue(try String(contentsOf: page, encoding: .utf8).contains("![[A1.1]]"), path)
                XCTAssertEqual(try steps(), stepsBefore + 1, path)
            }
        }
    }

    /// A list that Plantoir for Windows wrote up to v1.9.3 is added to, as the
    /// Mac did before #1070: whether it counts as a connection is not settled.
    func testAnOlderListIsAddedToAsItWas() async throws {
        let made: AssistFixture.Made = try makeCourse()
        let page: URL = made.course.directoryURL.appendingPathComponent("Concepts/Arrays.md")
        for lineEnd in ["\n", "\r\n"] {
            let above: String = "Words.\n\n%%curriculum-start%%\nToday's work points here:\n\n![[A1.1]]\n"
            let below: String = "%%curriculum-end%%\n\n## Practice\n"
            let text: String = (above + below).replacingOccurrences(of: "\n", with: lineEnd)
            let after: String = (above + "\n![[B1.1]]\n\n![[B1.2]]\n" + below)
                .replacingOccurrences(of: "\n", with: lineEnd)
            try Data(text.utf8).write(to: page)

            let asked: [String: Any] = ["page": "Arrays", "codes": "B1.1, B1.2"]
            let planned: AssistToolOutcome = await AssistFixture.run("plan_curriculum_mentions", with: asked, on: made.runner)
            XCTAssertTrue(planned.detail.contains(AssistCurriculumMentionsPlan.theyJoinTheConnection), planned.detail)
            _ = await AssistFixture.run("add_curriculum_mentions", with: asked, on: made.runner)
            try assertThePage(at: page, holds: after, "an older list")
        }
    }
}
