import XCTest
@testable import QuartzTeachers

/// A page kept by Undo is never listed where a teacher or an assistant
/// chooses pages, and is never counted as a class (#1068, ruling 218.3).
///
/// The rule and its cases are `contracts/shared-rules.json` →
/// `keptByUndoOffTheWebsite.notListedAsAPage`. Today's class has its own
/// three cases in `TodaysClassOnTheFrontPageTests`, and copying a page to
/// another course two in `CoursePageCopyTests`.
@MainActor
final class KeptPagesNotListedTests: XCTestCase {

    // MARK: - Functions

    private func contractRule() throws -> [String: Any] {
        let url: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts/shared-rules.json")
        let all: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any]
        )
        let kept: [String: Any] = try XCTUnwrap(all["keptByUndoOffTheWebsite"] as? [String: Any])
        return try XCTUnwrap(kept["notListedAsAPage"] as? [String: Any])
    }

    /// Writes one page at a place in the course folder.
    @discardableResult
    private func write(_ place: String, publish: Bool, date: String = "2026-09-08",
                       body: String = "Words.", in course: Course) throws -> URL {
        let url: URL = course.directoryURL.appendingPathComponent(place)
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        let text: String = "---\npublish: \(publish)\ncreated: \(date)T07:00:00.000-0400\n---\n\(body)\n"
        try text.write(to: url, atomically: true, encoding: .utf8)
        return url
    }

    /// Unit 1's first two days, and three kept pages of the same unit: one
    /// beside its original, one inside a kept folder, one shared.
    private func makeCourse(publish: Bool, surface: AssistToolRunner.Surface = .local) throws -> AssistFixture.Made {
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: surface)
        let classes: String = "section1/All Classes"
        try write("\(classes)/Unit 1, Day 1.md", publish: publish, date: "2026-09-08", in: made.course)
        try write("\(classes)/Unit 1, Day 2.md", publish: publish, date: "2026-09-10", in: made.course)
        try write("Concepts/Loops.md", publish: publish, in: made.course)
        try write("\(classes)/Unit 1, Day 2 (kept by Undo).md", publish: publish, date: "2026-09-10", in: made.course)
        try write("\(classes)/Unit 1 (kept by Undo)/Unit 1, Day 3.md", publish: publish, date: "2026-09-15", in: made.course)
        try write("Concepts/Loops (kept by Undo).md", publish: publish, in: made.course)
        return made
    }

    private func bytes(in course: Course) throws -> [String: Data] {
        var found: [String: Data] = [:]
        for url in ClassPages.pagesOfSection(1, in: course) where url.path.contains("(kept by Undo)") {
            found[url.path] = try Data(contentsOf: url)
        }
        return found
    }

    // MARK: - Tests

    /// Every case: listed or not, a class or not, and always in the walk that
    /// puts links right.
    func testEveryCaseIsListedAsTheContractSays() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try contractRule()["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 11)
        for one in cases {
            let place: String = try XCTUnwrap(one["path"] as? String)
            let made: AssistFixture.Made = try AssistFixture.makeRunner()
            let pageURL: URL = try write(place, publish: true, in: made.course)
            let wanted: String = pageURL.standardizedFileURL.path

            var listed: Bool = false
            for page in ClassPages.pagesTheAssistantLists(forSection: 1, in: made.course)
            where page.standardizedFileURL.path == wanted {
                listed = true
            }
            XCTAssertEqual(listed, one["listed"] as? Bool, "listed: \(place)")

            let classes: [ClassPageSummary] = ClassPages.list(forSection: 1, in: made.course)
            XCTAssertEqual(!classes.isEmpty, one["aClass"] as? Bool, "a class: \(place)")
            XCTAssertEqual(SectionVerbs.hasAClassPage(forSection: 1, in: made.course), one["aClass"] as? Bool,
                           "a class to copy: \(place)")

            var walked: Bool = false
            for page in ClassPages.pagesOfSection(1, in: made.course) where page.standardizedFileURL.path == wanted {
                walked = true
            }
            XCTAssertTrue(walked, "the walk that puts links right must still see \(place)")
        }
    }

    /// Publish Pages: the rows, and the classes its units are judged by.
    func testPublishPagesOffersNoKeptPage() throws {
        let made: AssistFixture.Made = try makeCourse(publish: false)
        let model: SectionVerbSheetModel = SectionVerbSheetModel.choosingPages(
            publishing: true, course: made.course, sectionNumber: 1, workspaceURL: made.root
        )
        var names: [String] = []
        for row in model.pageRows {
            names.append(row.name)
        }
        XCTAssertEqual(names, [
            "section1/All Classes/Unit 1, Day 1", "section1/All Classes/Unit 1, Day 2", "Concepts/Loops",
        ])
        XCTAssertEqual(model.sectionClasses.count, 2, "a unit's box counts a kept page")
    }

    /// Hide Pages: the same.
    func testHidePagesOffersNoKeptPage() throws {
        let made: AssistFixture.Made = try makeCourse(publish: true)
        let model: SectionVerbSheetModel = SectionVerbSheetModel.choosingPages(
            publishing: false, course: made.course, sectionNumber: 1, workspaceURL: made.root
        )
        var names: [String] = []
        for row in model.pageRows {
            names.append(row.name)
        }
        XCTAssertEqual(names, [
            "section1/All Classes/Unit 1, Day 1", "section1/All Classes/Unit 1, Day 2", "Concepts/Loops",
        ])
        XCTAssertEqual(model.sectionClasses.count, 2, "a unit's box counts a kept page")
    }

    /// The lists of classes: Add Class…'s pages to copy, Make Room's places,
    /// and the question about classes dated later.
    func testNoListOfClassesHasAKeptPage() throws {
        let made: AssistFixture.Made = try makeCourse(publish: true)
        var copied: [String] = []
        for row in SectionVerbSheetModel.sourceRows(course: made.course, sectionNumber: 1) {
            copied.append(row.title)
        }
        XCTAssertEqual(copied, ["Unit 1, Day 1", "Unit 1, Day 2"])
        var places: [String] = []
        for row in SectionVerbSheetModel.classRows(course: made.course, sectionNumber: 1) {
            places.append(row.title)
        }
        XCTAssertEqual(places, ["Unit 1, Day 1", "Unit 1, Day 2"])
        var dated: [String] = []
        for page in ClassesDatedLater.classPages(forSection: 1, in: made.course) {
            dated.append(page.title)
        }
        XCTAssertEqual(dated, ["Unit 1, Day 1", "Unit 1, Day 2"])
    }

    /// The assistant's own list.
    func testTheAssistantListsNoKeptPage() async throws {
        let made: AssistFixture.Made = try makeCourse(publish: true)
        let outcome: AssistToolOutcome = await made.runner.run(call: SectionVerbs.call(
            "list_pages", ["course": "ICS3U", "section": 1]
        ))
        XCTAssertTrue(outcome.detail.contains("Unit 1, Day 2.md"), outcome.detail)
        XCTAssertFalse(outcome.detail.contains("kept by Undo"), outcome.detail)
    }

    /// Asked for by name, a kept page gets the ordinary answer for a page
    /// that is not there, and nothing is written into it.
    func testAKeptPageAskedForByNameIsNotFound() async throws {
        for name in ["Unit 1, Day 2 (kept by Undo)", "section1/All Classes/Unit 1, Day 2 (kept by Undo)"] {
            let made: AssistFixture.Made = try makeCourse(publish: false, surface: .mcp)
            let before: [String: Data] = try bytes(in: made.course)
            XCTAssertEqual(before.count, 3)
            for tool in ["plan_publish_pages", "publish_pages", "plan_unpublish_pages", "unpublish_pages"] {
                let outcome: AssistToolOutcome = await made.runner.run(call: SectionVerbs.call(
                    tool, ["course": "ICS3U", "section": 1, "pages": name]
                ))
                XCTAssertNotEqual(outcome.summary, AssistWording.howITeachIsNeverPublished(course: "ICS3U"), tool)
                XCTAssertEqual(
                    outcome.summary,
                    AssistWording.noPageCalled(page: name, course: "ICS3U", section: "1"), tool
                )
            }
            XCTAssertEqual(try bytes(in: made.course), before, "a kept page was written to")
        }
    }

    /// The contract's names, the ordinary Day 2 standing beside a kept one
    /// and a second inside a kept folder: publish and hide answer that there
    /// is no such page, and never act on the ordinary one.
    func testAKeptPagesPlaceNeverMeansTheOrdinaryPageOfThatName() async throws {
        let cases: [[String: Any]] = try XCTUnwrap(try contractRule()["askedForByNameCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 4)
        for publishing in [true, false] {
            for one in cases {
                let name: String = try XCTUnwrap(one["asked"] as? String)
                let made: AssistFixture.Made = try makeCourse(publish: !publishing, surface: .mcp)
                try write(
                    "section1/All Classes/Unit 1 (kept by Undo)/Unit 1, Day 2.md", publish: !publishing, in: made.course
                )
                let ordinary: URL = AssistFixture.pageURL(of: "Unit 1, Day 2", in: made.course)
                let ordinaryBefore: Data = try Data(contentsOf: ordinary)
                let keptBefore: [String: Data] = try bytes(in: made.course)
                XCTAssertEqual(keptBefore.count, 4)

                let outcome: AssistToolOutcome = await made.runner.run(call: SectionVerbs.call(
                    publishing ? "publish_pages" : "unpublish_pages",
                    ["course": "ICS3U", "section": 1, "pages": name]
                ))

                XCTAssertEqual(
                    outcome.summary,
                    AssistWording.noPageCalled(page: name, course: "ICS3U", section: "1"), name
                )
                XCTAssertEqual(try Data(contentsOf: ordinary), ordinaryBefore, "the ordinary page was changed: \(name)")
                XCTAssertEqual(try bytes(in: made.course), keptBefore, "a kept page was changed: \(name)")
            }
        }
    }

    /// A whole unit, and every page from a day: the kept pages of that unit
    /// stay exactly as they were.
    func testAWholeUnitLeavesItsKeptPagesAlone() async throws {
        let made: AssistFixture.Made = try makeCourse(publish: false, surface: .menu)
        let before: [String: Data] = try bytes(in: made.course)
        _ = await made.runner.run(call: SectionVerbs.call(
            "publish_pages", ["course": "ICS3U", "section": 1, "pages": "Unit 1"]
        ))
        let published: String = try String(contentsOf: AssistFixture.pageURL(of: "Unit 1, Day 2", in: made.course), encoding: .utf8)
        XCTAssertTrue(published.contains("publish: true"), published)
        XCTAssertEqual(try bytes(in: made.course), before, "publishing the unit wrote to a kept page")
    }

    /// Making room renames the classes only, and a link in a kept page still
    /// follows the class it names.
    func testMakingRoomLeavesAKeptPageWhereItIsAndPutsItsLinkRight() async throws {
        let made: AssistFixture.Made = try makeCourse(publish: false, surface: .mcp)
        let plan: RememberTimetablePlan = try SectionTimetableStore.planRememberTimetable(
            dates: ["2026-09-08", "2026-09-10", "2026-09-15", "2026-09-17", "2026-09-22"],
            source: "timetable.xlsx, block H", forSection: 1, in: made.course
        )
        try SectionTimetableStore.applyRememberTimetable(plan)
        let inAKeptFolder: URL = try write(
            "section1/All Classes/Unit 1 (kept by Undo)/Unit 1, Day 3.md", publish: false, date: "2026-09-15",
            body: "After [[Unit 1, Day 2]].", in: made.course
        )

        _ = await made.runner.run(call: SectionVerbs.call(
            "make_room_for_classes", ["course": "ICS3U", "section": 1, "unit": 1, "atDay": 2]
        ))

        let after: String = try String(contentsOf: inAKeptFolder, encoding: .utf8)
        XCTAssertTrue(after.contains("[[Unit 1, Day 3]]"), "the kept page's link did not follow: \(after)")
        XCTAssertTrue(after.contains("created: 2026-09-15"), "the kept page was given another date: \(after)")
        XCTAssertTrue(FileManager.default.fileExists(
            atPath: AssistFixture.pageURL(of: "Unit 1, Day 3", in: made.course).path
        ), "the class did not move along")
    }
}
