import XCTest
@testable import QuartzTeachers

/// The three ways a website check begins (#1233), and what the Problems tab
/// reads afterwards. No page is opened: the website is never reached.
@MainActor
final class WebsiteChecksTests: XCTestCase {

    // MARK: - Functions

    override func setUp() async throws {
        // Never the teacher's own answers.
        SectionProblems.shared.reset()
        SectionProblems.shared.acknowledgementFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("WebsiteChecksTests-answers-\(UUID().uuidString)", isDirectory: true)
        WebsiteChecks.shared.reset()
        WebsiteChecks.shared.tools = WebsiteCheckRun.Tools(
            scripts: WebsiteCheckScripts(judgements: "", drawingClock: "", videoPlayer: ""),
            videoHost: WebsiteCheckPageTests.VideoHostStandIn([nil]),
            reach: WebsiteCheckPageTests.ReachStandIn(isConnected: false)
        )
    }

    override func tearDown() async throws {
        SectionProblems.shared.reset()
        SectionProblems.shared.acknowledgementFolder = ProblemsAcknowledgements.folder()
        WebsiteChecks.shared.reset()
    }

    func makeCourse(site: Bool = true) throws -> (URL, Course) {
        let folder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("WebsiteChecksTests-\(UUID().uuidString)", isDirectory: true)
        let courseURL: URL = folder.appendingPathComponent("courses/MPM2D", isDirectory: true)
        try FileManager.default.createDirectory(at: courseURL, withIntermediateDirectories: true)
        addTeardownBlock {
            try? FileManager.default.removeItem(at: folder)
        }
        let configuration: [String: Any] = [
            "course_code": "MPM2D", "course_name": "Maths", "section_numbers": [1], "num_sections": 1,
        ]
        let settings: URL = courseURL.appendingPathComponent("course_config.json")
        try JSONSerialization.data(withJSONObject: configuration).write(to: settings)
        let course: Course = Course(
            code: "MPM2D", directoryURL: courseURL, configuration: try CourseConfiguration(contentsOf: settings)
        )
        try write(["ssl_url": "https://website.invalid"], to: ".netlify_sites/section1.json", in: course)
        try write(["pages": [String: Any]()], to: ".merged_output/section1/.page-sources.json", in: course)
        return (folder, course)
    }

    func write(_ object: [String: Any], to path: String, in course: Course) throws {
        let url: URL = course.directoryURL.appendingPathComponent(path)
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try JSONSerialization.data(withJSONObject: object).write(to: url)
    }

    func deploy(_ name: String, in course: Course) throws {
        try write(["places": [String]()], to: ".publish_state/section1.published-pages/\(name).json", in: course)
    }

    // MARK: - Tests

    func testCheckWebsiteWaitsForAWebsite() throws {
        let (folder, course) = try makeCourse()
        XCTAssertNil(WebsiteChecks.shared.lookForTheWebsite(folder: folder, course: course, sectionNumber: 1))
        try deploy("20261228T140000Z-folder", in: course)
        XCTAssertNil(WebsiteChecks.shared.lookForTheWebsite(folder: folder, course: course, sectionNumber: 1))
        try deploy("20261228T130000Z-netlify", in: course)
        let website: WebsiteCheckPlan.Website? = WebsiteChecks.shared.lookForTheWebsite(
            folder: folder, course: course, sectionNumber: 1
        )
        XCTAssertEqual(website?.address.absoluteString, "https://website.invalid/")
        XCTAssertEqual(website?.deploy, "20261228T130000Z-netlify")
    }

    /// A section deployed to one service only has a website to check, whichever
    /// it is (ruling 318.5), so Check Website is not greyed for it. Each record
    /// has the name a deploy writes (`publishedPagesRecord.recordNames`, which
    /// `scripts/test_published_page_names.py` holds to the writer itself).
    func testASectionOnOneServiceHasAWebsiteToCheck() throws {
        let names: [String: String] = try recordNames()
        let records: [String: [String: Any]] = [
            "netlify": ["ssl_url": "https://mpm2d-s1.website.invalid"],
            "cloudflare_pages": ["name": "mpm2d-s1", "subdomain": "mpm2d-s1.website.invalid"],
            "github_pages": ["name": "mpm2d-s1", "owner": "quill", "id": 1, "address": "website.invalid/mpm2d-s1"],
        ]
        for destination in WebsiteCheckRules.destinations {
            let (folder, course) = try makeCourse()
            try FileManager.default.removeItem(at: course.directoryURL.appendingPathComponent(".netlify_sites"))
            try write(
                try XCTUnwrap(records[destination], destination),
                to: DeployCommand.markerFolderName(destinationType: destination) + "/section1.json", in: course
            )
            let name: String = "20261228T140000Z-" + (try XCTUnwrap(names[destination], destination))
            try deploy(name, in: course)
            WebsiteChecks.shared.lookForTheWebsite(folder: folder, course: course, sectionNumber: 1)
            let website: WebsiteCheckPlan.Website? = WebsiteChecks.shared.run(
                folder: folder, courseCode: "MPM2D", sectionNumber: 1
            ).website
            XCTAssertEqual(website?.deploy, name)
            XCTAssertEqual(
                website?.address.absoluteString,
                destination == "github_pages" ? "https://website.invalid/mpm2d-s1/" : "https://mpm2d-s1.website.invalid/"
            )
        }
    }

    /// The word each destination has in a record's name, one for both apps and
    /// `deploy.py`.
    func testTheRecordsNamesAreTheContracts() throws {
        for (destination, name) in try recordNames() {
            XCTAssertEqual(UndoWebsite.recordWord(forDestinationType: destination), name)
        }
    }

    func recordNames() throws -> [String: String] {
        let url: URL = FixWithAssistantTests.repositoryRoot().appendingPathComponent("contracts/file-formats.json")
        let file: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any]
        )
        let record: [String: Any] = try XCTUnwrap(file["publishedPagesRecord"] as? [String: Any])
        var names: [String: String] = try XCTUnwrap(record["recordNames"] as? [String: String])
        names["note"] = nil
        XCTAssertEqual(names.count, 4)
        return names
    }

    func testADeployThatReachedAWebsiteIsChecked() async throws {
        let (folder, course) = try makeCourse()
        let run: WebsiteCheckRun = WebsiteChecks.shared.run(folder: folder, courseCode: "MPM2D", sectionNumber: 1)
        WebsiteChecks.shared.aDeployBegins(folder: folder, course: course, sectionNumber: 1)
        try deploy("20261228T140000Z-netlify", in: course)
        WebsiteChecks.shared.aDeployEnded(folder: folder, course: course, sectionNumber: 1)
        XCTAssertTrue(run.isRunning)
        XCTAssertEqual(run.why, .deploy)
        await run.waitUntilEnded()
        XCTAssertEqual(run.state, .ended(.finished(WebsiteCheckEnding.Count())))
    }

    func testADeployThatFailedIsNotChecked() throws {
        let (folder, course) = try makeCourse()
        try deploy("20261228T140000Z-netlify", in: course)
        let run: WebsiteCheckRun = WebsiteChecks.shared.run(folder: folder, courseCode: "MPM2D", sectionNumber: 1)
        WebsiteChecks.shared.aDeployBegins(folder: folder, course: course, sectionNumber: 1)
        WebsiteChecks.shared.aDeployEnded(folder: folder, course: course, sectionNumber: 1)
        XCTAssertEqual(run.state, .idle)
    }

    /// The first look notes the last deploy and checks nothing; the next
    /// scheduled one is checked, and once.
    func testAScheduledDeployIsCheckedTheNextTimePlantoirLooks() async throws {
        let (folder, course) = try makeCourse()
        try deploy("20261228T140000Z-netlify", in: course)
        let run: WebsiteCheckRun = WebsiteChecks.shared.run(folder: folder, courseCode: "MPM2D", sectionNumber: 1)
        WebsiteChecks.shared.startTheOwed(folder: folder, courses: [course])
        XCTAssertEqual(run.state, .idle)
        try deploy("20261229T113000Z-netlify", in: course)
        WebsiteChecks.shared.startTheOwed(folder: folder, courses: [course])
        XCTAssertEqual(run.why, .owed)
        XCTAssertTrue(run.isRunning)
        run.cancel()
        await run.waitUntilEnded()
        WebsiteChecks.shared.startTheOwed(folder: folder, courses: [course])
        XCTAssertFalse(run.isRunning, "one that was cancelled does not begin again by itself")
    }

    /// The deploy in the window tells the check at both of its ends, and the
    /// second only once the section has been given back.
    func testTheWindowsDeployBeginsItsCheck() throws {
        let view: String = try FixWithAssistantTests.readSource("QuartzTeachers/Views/Section/SectionDetailView.swift")
        let deploy: String = try FixWithAssistantTests.body(of: "func deployAndWait(", in: view)
        let begins: Range<String.Index> = try XCTUnwrap(deploy.range(of: "WebsiteChecks.shared.aDeployBegins("))
        let givenBack: Range<String.Index> = try XCTUnwrap(deploy.range(of: "run.holdsTheSection = false"))
        let ended: Range<String.Index> = try XCTUnwrap(deploy.range(of: "WebsiteChecks.shared.aDeployEnded("))
        XCTAssertLessThan(begins.lowerBound, givenBack.lowerBound)
        XCTAssertLessThan(givenBack.lowerBound, ended.lowerBound)
    }

    /// Page thirty-eight's drawing: the website's address stands under the
    /// title of a check asked for from the menu.
    func testTheMenusCheckNamesTheWebsitesAddress() throws {
        let views: String = try FixWithAssistantTests.readSource("QuartzTeachers/Views/Section/WebsiteCheckViews.swift")
        let band: Range<String.Index> = try XCTUnwrap(views.range(of: "struct WebsiteCheckBand: View"))
        XCTAssertTrue(views[band.upperBound...].contains("Link(address.absoluteString, destination: address)"))
    }

    func testTheChecksRowsReachTheProblemsTab() throws {
        let (folder, course) = try makeCourse()
        let id: String = "pictureMissingOnTheWebsite|Unit 1/Rocks|1"
        WebsiteCheckRecord.write(
            to: WebsiteCheckRecord.url(courseFolder: course.directoryURL, sectionNumber: 1), course: "MPM2D", section: 1,
            deploy: "D", checkedAt: "T", pages: [],
            rows: [["id": id, "kind": "pictureMissingOnTheWebsite", "page": "Unit 1/Rocks", "from": "check"]]
        )
        let page: URL = course.directoryURL.appendingPathComponent("Unit 1/Rocks.md")
        try FileManager.default.createDirectory(at: page.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data("Rocks".utf8).write(to: page)
        SectionProblems.shared.reload(folder: folder, course: course)
        let record: SectionProblemsRecord = try XCTUnwrap(
            SectionProblems.shared.record(folder: folder, courseCode: "MPM2D", sectionNumber: 1)
        )
        XCTAssertEqual(record.rows.count, 1)
        XCTAssertTrue(SectionProblemsRules.markerShows(record))
    }
}
