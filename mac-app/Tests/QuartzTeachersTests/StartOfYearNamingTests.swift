import XCTest
@testable import QuartzTeachers

/// How the start-of-year plan and its sheet name a page (#362): by
/// its title, with its folder within the course only when another page has
/// the same title — never a path to the file.
final class StartOfYearNamingTests: XCTestCase {

    // MARK: - Tests

    /// Titles are compared as titles, not as link targets: "Input/Output"
    /// and "Output" are two titles (the graph's `normalized` would make them
    /// one), and a composed and a decomposed "Café" are one.
    func testTitlesAreComparedAsTitles() {
        XCTAssertEqual(StartOfYearPageNaming.titlesHeldByMoreThanOne(["Input/Output", "Output"]), [])
        let composed: String = "Caf\u{00E9}"
        let decomposed: String = "Cafe\u{0301}"
        XCTAssertEqual(StartOfYearPageNaming.titlesHeldByMoreThanOne([composed, decomposed]).count, 1)
        XCTAssertEqual(StartOfYearPageNaming.titlesHeldByMoreThanOne(["Notes", " notes", "Watt"]), ["notes"])
    }

    /// The folder is found from the URLs' components in one Unicode form, so
    /// a working folder stored decomposed on disk and typed composed still
    /// gives the folder within the course, not a path.
    func testTheFolderIsFoundWhateverFormTheWorkingFolderIsIn() {
        let composedCourse: URL = URL(fileURLWithPath: "/Users/t/Caf\u{00E9} Classes/courses/ICS3U")
        let decomposedPage: URL = URL(
            fileURLWithPath: "/Users/t/Cafe\u{0301} Classes/courses/ICS3U/Warm-Ups/Predict the Output.md"
        )
        XCTAssertEqual(
            StartOfYearPageNaming.folder(of: decomposedPage, courseDirectoryURL: composedCourse, courseCode: "ICS3U"),
            "Warm-Ups"
        )
    }

    /// The sheet builds its lines through the plan, the same builder
    /// `describe()` uses, and neither puts a path into a line: the risk is a
    /// fix in the MCP text that leaves the sheet printing paths.
    func testNeitherTheSheetNorThePlanBuildsALineFromAPath() throws {
        let appFolder: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("QuartzTeachers")
        let sheet: String = try String(
            contentsOf: appFolder.appendingPathComponent("Views/Section/StartOfYearSheet.swift"), encoding: .utf8
        )
        let planner: String = try String(
            contentsOf: appFolder.appendingPathComponent("Models/StartOfYear/StartOfYearPlanner.swift"),
            encoding: .utf8
        )
        for (fileName, text) in [("StartOfYearSheet.swift", sheet), ("StartOfYearPlanner.swift", planner)] {
            XCTAssertNil(
                text.range(of: #"\\\([^()]*relativePath\)"#, options: .regularExpression),
                "\(fileName) puts a page's path into the words it shows (#362)"
            )
            XCTAssertFalse(text.contains("relativePath(of:"), "\(fileName) shows a file's path (#362)")
        }
        // Positive controls: the lines come from the one builder. Since #589
        // the sheet shows the pages as a table, whose rows the plan builds
        // from the same drafts and reasons, naming the folder by its
        // components — never from a path.
        XCTAssertTrue(sheet.contains("plan.tableRows()"), "The sheet should build its rows through the plan")
        XCTAssertTrue(planner.contains("folder: StartOfYearPageNaming.folder("), "A row's folder should be named as #362 names it")
        XCTAssertTrue(planner.contains("why: draft.reason.sentence(first: first)"), "A row's reason should be the line's")
        XCTAssertTrue(planner.contains("\"• \" + line(for: draft"), "describe() should use the plan's builder")
    }
}
