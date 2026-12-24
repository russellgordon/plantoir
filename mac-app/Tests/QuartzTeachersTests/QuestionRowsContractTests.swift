import XCTest
@testable import QuartzTeachers

/// The five questions that moved to the question sheet (#1002, R43-83 and
/// R43-86): the title, the sentence, the rows in order and the buttons each
/// one asks are the contract's.
@MainActor
final class QuestionRowsContractTests: XCTestCase {

    // MARK: - Functions

    /// One object in a contract file, by its keys from the top.
    static func block(_ file: String, _ path: [String]) throws -> [String: Any] {
        let url: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts/\(file)")
        var here: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any]
        )
        for key in path {
            here = try XCTUnwrap(here[key] as? [String: Any], key)
        }
        return here
    }

    static func filled(_ template: String, _ values: [String: String]) -> String {
        var text: String = template
        for (placeholder, value) in values {
            text = text.replacingOccurrences(of: placeholder, with: value)
        }
        return text
    }

    /// The contract's rows, filled, leaving out each whose `when` is not in
    /// `holding`.
    static func rows(
        _ block: [String: Any], key: String, _ values: [String: String], holding: Set<String> = []
    ) throws -> [FactsQuestionRow] {
        let written: [[String: String]] = try XCTUnwrap(block[key] as? [[String: String]])
        var rows: [FactsQuestionRow] = []
        for each in written {
            if let condition = each["when"], !holding.contains(condition) {
                continue
            }
            rows.append(FactsQuestionRow(
                label: filled(try XCTUnwrap(each["label"]), values), value: filled(try XCTUnwrap(each["value"]), values)
            ))
        }
        return rows
    }

    static func backup(_ maker: BackupMaker) throws -> BackupItem {
        let name: String = "ICS3U_backup_2026-10-03_080200\(maker.nameSuffix).zip"
        return try XCTUnwrap(BackupItem.from(fileURL: URL(fileURLWithPath: "/tmp/\(name)"), courseCode: "ICS3U"), name)
    }

    /// The five questions, each with its name, for the tests of the keys.
    static func fiveQuestions() throws -> [(String, FactsQuestion)] {
        let workspace: WorkspaceModel = WorkspaceModel()
        return [
            ("Restore, whole course", workspace.backupRestoreQuestion(for: try backup(.teacher), offering: nil).question),
            ("Restore, one section",
             workspace.backupRestoreQuestion(for: try backup(.assistant(sectionNumber: 2)), offering: 2).question),
            ("Stop Sharing", PlanSharing.stopQuestion(year: 2026, address: "https://ics3u-plans-2026-x7k2m9.pages.dev")),
            ("Remove the small assistant", AssistModelLibrary.removalQuestion(for: .small)),
            ("Remove Codex", AssistantSetUpWording.removalQuestion(for: try XCTUnwrap(AssistantSetUp.agents.last))),
        ]
    }

    // MARK: - Tests

    func testTheWholeCourseRestoreQuestionIsTheContracts() throws {
        let block: [String: Any] = try QuestionRowsContractTests.block("course-management.json", ["backups", "restoreWholeCourse"])
        let wording: [String: Any] = try XCTUnwrap(block["wording"] as? [String: Any])
        for maker in [BackupMaker.teacher, BackupMaker.assistant(sectionNumber: 2)] {
            let item: BackupItem = try QuestionRowsContractTests.backup(maker)
            let values: [String: String] = [
                "{CODE}": "ICS3U", "{WHEN}": item.whenDescription, "{MADE_BY}": "Before an assistant chat about Section 2",
            ]
            let madeBy: String = maker == .teacher ? "madeByTheTeacher" : "notMadeByTheTeacher"
            let endings: [(CourseBeforeARestore, String)] = [
                (.listed, "listed"), (.folderNotListed, "folderNotListed"), (.noFolder, "noFolder"),
            ]
            for (courseNow, ending) in endings {
                XCTAssertEqual(
                    RestoreWholeCourseWording.confirmRows(
                        course: "ICS3U", maker: maker, noun: .class, when: item.whenDescription, courseNow: courseNow
                    ),
                    try QuestionRowsContractTests.rows(block, key: "questionRows", values, holding: [madeBy, ending]),
                    "\(maker), \(ending)"
                )
            }
            let asked: FactsQuestion = WorkspaceModel().backupRestoreQuestion(for: item, offering: nil).question
            XCTAssertEqual(asked.title, "Restore ICS3U from this backup?")
            let sentence: String = QuestionRowsContractTests.filled(try XCTUnwrap(wording["confirmMessage"] as? String), values)
            XCTAssertEqual(RestoreWholeCourseWording.confirmMessage(course: "ICS3U", courseNow: .listed), sentence)
            XCTAssertEqual(RestoreWholeCourseWording.confirmMessage(course: "ICS3U", courseNow: .folderNotListed), sentence)
            XCTAssertEqual(asked.message, "", "no course of that name is there: nothing goes back to how it was (#1163)")
            XCTAssertEqual(asked.cancel, "Cancel")
            XCTAssertEqual(asked.action, "Restore")
            XCTAssertNil(asked.otherAction, "two buttons")
        }
    }

    func testTheOneSectionRestoreQuestionIsTheContractsWithThreeButtons() throws {
        let block: [String: Any] = try QuestionRowsContractTests.block("course-management.json", ["backups", "restoreOneSection"])
        let wording: [String: Any] = try XCTUnwrap(block["wording"] as? [String: Any])
        let item: BackupItem = try QuestionRowsContractTests.backup(.assistant(sectionNumber: 2))
        let values: [String: String] = [
            "{CODE}": "ICS3U", "{N}": "2", "{WHEN}": item.whenDescription,
            "{MADE_BY}": "Before an assistant chat about Section 2",
        ]
        let asked: FactsQuestion = WorkspaceModel().backupRestoreQuestion(for: item, offering: 2).question
        XCTAssertEqual(asked.title, QuestionRowsContractTests.filled(try XCTUnwrap(wording["title"] as? String), values))
        XCTAssertEqual(asked.message, QuestionRowsContractTests.filled(try XCTUnwrap(wording["message"] as? String), values))
        XCTAssertEqual(asked.rows, try QuestionRowsContractTests.rows(block, key: "questionRows", values))
        XCTAssertEqual(asked.cancel, "Cancel")
        XCTAssertEqual(asked.otherAction, wording["restoreWholeCourseButton"] as? String)
        XCTAssertEqual(asked.action, "Restore Section 2")
    }

    func testTheStopSharingQuestionIsTheContracts() throws {
        let share: [String: Any] = try QuestionRowsContractTests.block("shared-rules.json", ["unitPlanning", "share"])
        let words: [String: Any] = try XCTUnwrap(share["words"] as? [String: Any])
        let stopSharing: [String: Any] = try XCTUnwrap(share["stopSharing"] as? [String: Any])
        let address: String = "https://ics3u-plans-2026-x7k2m9.pages.dev"
        let asked: FactsQuestion = PlanSharing.stopQuestion(year: 2026, address: address)
        XCTAssertEqual(asked.title, QuestionRowsContractTests.filled(
            try XCTUnwrap(words["stopTitle"] as? String), ["{year}": PlanSharing.yearLabel(2026)]
        ))
        XCTAssertEqual(asked.message, words["stopMessage"] as? String)
        XCTAssertEqual(asked.action, words["stopSharing"] as? String)
        XCTAssertEqual(asked.rows, try QuestionRowsContractTests.rows(
            stopSharing, key: "questionRows", ["{address}": address, "{machine}": "Mac"]
        ))
        // A missing fact is no row, never a blank one.
        XCTAssertEqual(PlanSharing.stopQuestion(year: 2026, address: "").rows.count, asked.rows.count - 1)
    }

    func testTheRemoveADownloadQuestionIsTheContracts() throws {
        let removal: [String: Any] = try QuestionRowsContractTests.block("shared-rules.json", ["assistantModelChoice", "removal"])
        let words: [String: Any] = try XCTUnwrap(removal["words"] as? [String: Any])
        for tier in AssistModelTier.allCases {
            let size: String = ByteCountFormatter.string(fromByteCount: tier.downloadBytes, countStyle: .file)
            let asked: FactsQuestion = AssistModelLibrary.removalQuestion(for: tier)
            XCTAssertEqual(asked.title, "Remove \(tier.displayName)?")
            XCTAssertEqual(asked.message, QuestionRowsContractTests.filled(
                try XCTUnwrap(words["message"] as? String), ["{machine}": "Mac"]
            ))
            XCTAssertEqual(asked.action, words["removeButton"] as? String)
            XCTAssertEqual(asked.rows, try QuestionRowsContractTests.rows(removal, key: "questionRows", ["{size}": size]))
        }
    }

    func testTheRemoveAnAssistantQuestionIsTheContracts() throws {
        let setUp: [String: Any] = try QuestionRowsContractTests.block("app-rules.json", ["outsideAgents", "setUp"])
        let wording: [String: Any] = try XCTUnwrap(setUp["wording"] as? [String: Any])
        XCTAssertFalse(AssistantSetUp.agents.isEmpty)
        for agent in AssistantSetUp.agents {
            let values: [String: String] = ["{tool}": agent.displayName]
            let asked: FactsQuestion = AssistantSetUpWording.removalQuestion(for: agent)
            XCTAssertEqual(asked.title, QuestionRowsContractTests.filled(try XCTUnwrap(wording["removeTitle"] as? String), values))
            XCTAssertEqual(asked.message, QuestionRowsContractTests.filled(try XCTUnwrap(wording["removeBody"] as? String), values))
            XCTAssertEqual(asked.action, wording["removeConfirmButton"] as? String)
            XCTAssertEqual(asked.rows, try QuestionRowsContractTests.rows(setUp, key: "removeQuestionRows", values))
        }
    }
}
