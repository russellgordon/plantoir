import SwiftUI
import XCTest
@testable import QuartzTeachers

/// The one mark a section's row in the sidebar shows (#1089):
/// `contracts/app-rules.json` → `sidebarRowMarks`.
///
/// The cases run through the one function the row draws from; the rest shows
/// that what it is handed is what is truly happening to the section.
@MainActor
final class SectionRowMarkTests: XCTestCase {

    // MARK: - Stored properties

    private var folder: URL = URL(fileURLWithPath: "/")

    // MARK: - Set up

    override func setUp() async throws {
        CourseActivity.reset()
        PreviewLeases.reset()
        folder = FileManager.default.temporaryDirectory
            .appendingPathComponent("section-row-mark-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: courseFolder("ICS3U"), withIntermediateDirectories: true)
    }

    override func tearDown() async throws {
        CourseActivity.reset()
        PreviewLeases.reset()
        try? FileManager.default.removeItem(at: folder)
    }

    // MARK: - Functions

    private func courseFolder(_ code: String) -> URL {
        return folder.appendingPathComponent("courses/\(code)", isDirectory: true)
    }

    private func course(_ code: String = "ICS3U") throws -> Course {
        let configURL: URL = courseFolder(code).appendingPathComponent("course_config.json")
        try FileManager.default.createDirectory(at: courseFolder(code), withIntermediateDirectories: true)
        let config: String = #"{"course_code": "ICS3U", "course_name": "Computer Science", "num_sections": 2}"#
        try config.write(to: configURL, atomically: true, encoding: .utf8)
        return Course(
            code: code, directoryURL: courseFolder(code),
            configuration: try CourseConfiguration(contentsOf: configURL)
        )
    }

    private func source(_ path: String) throws -> String {
        let root: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
        return try String(contentsOf: root.appendingPathComponent(path), encoding: .utf8)
    }

    private func rule() throws -> [String: Any] {
        let text: String = try source("contracts/app-rules.json")
        let rules: [String: Any] = try XCTUnwrap(
            JSONSerialization.jsonObject(with: Data(text.utf8)) as? [String: Any]
        )
        return try XCTUnwrap(rules["sidebarRowMarks"] as? [String: Any])
    }

    private func date(_ value: Any?) throws -> Date? {
        guard let value else {
            return nil
        }
        return try XCTUnwrap(ISO8601DateFormatter().date(from: XCTUnwrap(value as? String)))
    }

    private func stampADeploy(of course: Course, section: Int = 1, at moment: Date) throws {
        let bytes: Data = try XCTUnwrap(
            SectionPublishState.stampBytes(fingerprint: "f", destinations: ["netlify"], at: moment)
        )
        let url: URL = SectionPublishState.stampURL(courseDirectory: course.directoryURL, sectionNumber: section)
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try bytes.write(to: url)
    }

    private func mark(of course: Course, visits: SectionVisits) -> SectionRowMark? {
        return SectionRowMark.mark(for: SectionRowFacts.all(
            folder: folder, course: course, sectionNumber: 1, stoppedDeploy: nil,
            problems: false, setForLater: nil, visits: visits
        ))
    }

    private func activityMark(section: Int = 1) -> SectionRowMark? {
        return SectionRowMark.mark(for: SectionRowFacts.activity(
            folder: folder, courseCode: "ICS3U", sectionNumber: section
        ))
    }

    // MARK: - The contract's cases

    func testEveryCaseShowsTheContractsOneMark() throws {
        let cases: [[String: Any]] = try XCTUnwrap(rule()["cases"] as? [[String: Any]])
        XCTAssertGreaterThan(cases.count, 20)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let given: [String: Any] = try XCTUnwrap(testCase["facts"] as? [String: Any], name)
            var facts: SectionRowMark.Facts = SectionRowMark.Facts()
            facts.deploying = given["deploying"] as? Bool ?? false
            facts.buildingThePreview = given["buildingThePreview"] as? Bool ?? false
            facts.previewOpen = given["previewOpen"] as? Bool ?? false
            facts.problems = given["problems"] as? Bool ?? false
            facts.keptForReference = given["keptForReference"] as? Bool ?? false
            facts.deployedAt = try date(given["deployedAt"])
            facts.seenDeployAt = try date(given["seenDeployAt"])
            facts.deployStoppedAt = try date(given["deployStoppedAt"])
            facts.setForLater = try date(given["setForLater"])
            XCTAssertEqual(
                SectionRowMark.mark(for: facts)?.name ?? "none", testCase["expect"] as? String, name
            )
        }
    }

    /// A deploy set for later that failed has a mark of another shape than one
    /// Plantoir did not start (ruling 278.2), and a sentence of its own (279).
    /// Either one's name is the stopped deploy's.
    func testTheStoppedDeploysTwoMarksAreTheContracts() throws {
        let marks: [String: Any] = try XCTUnwrap(rule()["marks"] as? [String: Any])
        let stopped: [String: Any] = try XCTUnwrap(marks["deployStopped"] as? [String: Any])
        XCTAssertEqual(stopped["macSymbol"] as? String, StatusColour.warning.filledSymbolName)
        XCTAssertEqual(stopped["macSymbolWhenItFailed"] as? String, StatusColour.blocking.filledSymbolName)
        let problems: [String: Any] = try XCTUnwrap(marks["problems"] as? [String: Any])
        XCTAssertEqual(problems["macSymbol"] as? String, StatusColour.warning.filledSymbolName)
        for failed in [true, false] {
            let mark: SectionRowMark = .deployStopped(failed: failed)
            XCTAssertEqual(mark.name, "deployStopped")
            XCTAssertEqual(
                SidebarView.markIdentifier(mark, courseCode: "ICS3U", sectionNumber: 1), "stoppedPublishBadge-ICS3U-section1"
            )
            XCTAssertEqual(
                SidebarView.markHelp(mark, hasProblems: true),
                (failed ? SectionRowMarkWording.deployFailed : SectionRowMarkWording.deployNotStarted) + " " + SectionProblemsWording.markerHelp
            )
        }
    }

    func testTheCourseRowsCases() throws {
        let courseRow: [String: Any] = try XCTUnwrap(rule()["courseRow"] as? [String: Any])
        for testCase in try XCTUnwrap(courseRow["cases"] as? [[String: Any]]) {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            var sections: [SectionRowMark?] = []
            for word in try XCTUnwrap(testCase["sections"] as? [String]) {
                switch word {
                case "deploying":
                    sections.append(.deploying)
                case "buildingThePreview":
                    sections.append(.buildingThePreview)
                case "previewOpen":
                    sections.append(.previewOpen)
                case "deployed":
                    sections.append(.deployed(Date()))
                default:
                    sections.append(nil)
                }
            }
            let shown: SectionRowMark? = SectionRowMark.courseMark(
                isFolded: try XCTUnwrap(testCase["folded"] as? Bool), sections: sections
            )
            XCTAssertEqual(shown?.name ?? "none", testCase["expect"] as? String, name)
        }
    }

    func testTheWordsAreTheContracts() throws {
        let words: [String: Any] = try XCTUnwrap(rule()["words"] as? [String: Any])
        XCTAssertEqual(SectionRowMarkWording.deploying, words["deploying"] as? String)
        XCTAssertEqual(SectionRowMarkWording.buildingThePreview, words["buildingThePreview"] as? String)
        XCTAssertEqual(SectionRowMarkWording.previewOpen, words["previewOpen"] as? String)
        XCTAssertEqual(SectionRowMarkWording.deployedToday, words["deployedToday"] as? String)
        XCTAssertEqual(SectionRowMarkWording.deployedOnAnotherDay, words["deployedOnAnotherDay"] as? String)
        XCTAssertEqual(SectionRowMarkWording.deployFailed, words["deployFailed"] as? String)
        XCTAssertEqual(SectionRowMarkWording.deployNotStarted, words["deployNotStarted"] as? String)

        let reader: DateFormatter = DateFormatter()
        reader.locale = Locale(identifier: "en_US_POSIX")
        reader.dateFormat = "yyyy-MM-dd'T'HH:mm"
        for testCase in try XCTUnwrap(words["deployedCases"] as? [[String: Any]]) {
            let moment: Date = try XCTUnwrap(reader.date(from: XCTUnwrap(testCase["deployed"] as? String)))
            let now: Date = try XCTUnwrap(reader.date(from: XCTUnwrap(testCase["now"] as? String)))
            // The system puts a narrow no-break space before AM and PM.
            let said: String = SectionRowMarkWording.deployed(
                at: moment, now: now, locale: Locale(identifier: "en_US")
            ).replacingOccurrences(of: "\u{202F}", with: " ")
            XCTAssertEqual(said, testCase["inEnglish"] as? String)
        }
    }

    /// The checkmark's life, step by step, through real stamps on disk.
    func testTheCheckmarkStaysUntilTheSectionIsVisitedOrLeft() throws {
        let seen: [String: Any] = try XCTUnwrap(rule()["seen"] as? [String: Any])
        for sequence in try XCTUnwrap(seen["sequences"] as? [[String: Any]]) {
            let name: String = try XCTUnwrap(sequence["name"] as? String)
            let course: Course = try course()
            try? FileManager.default.removeItem(
                at: SectionPublishState.stampURL(courseDirectory: course.directoryURL, sectionNumber: 1)
            )
            let defaults: UserDefaults = TestDefaults.make()
            let before: Date = try XCTUnwrap(date("2026-12-01T00:00:00Z"))
            var visits: SectionVisits = SectionVisits(defaults: defaults, now: before)
            for step in try XCTUnwrap(sequence["steps"] as? [[String: Any]]) {
                let action: String = try XCTUnwrap(step["do"] as? String)
                switch action {
                case "goTo", "leave":
                    visits.noteSeen(folder: folder, course: course, sectionNumber: 1)
                case "deployFinishes":
                    try stampADeploy(of: course, at: XCTUnwrap(date(step["at"])))
                case "relaunch":
                    visits = SectionVisits(defaults: defaults)
                default:
                    XCTAssertEqual(action, "deployFails", name)
                }
                XCTAssertEqual(
                    mark(of: course, visits: visits)?.name == "deployed", step["checkmark"] as? Bool,
                    "\(name): after \(action)"
                )
            }
        }
    }

    func testADeployFromBeforeTheTimesWereKeptIsNotNews() throws {
        let course: Course = try course()
        try stampADeploy(of: course, at: Date(timeIntervalSinceNow: -3600))
        XCTAssertNil(mark(of: course, visits: SectionVisits(defaults: nil)))
    }

    /// A copy made for reference carries the original's stamp on disk, and
    /// its sections were never deployed. Its previews still show.
    func testACourseKeptForReferenceWearsNoCheckmarkButItsPreviewShows() throws {
        let original: Course = try course()
        try stampADeploy(of: original, at: Date())
        let visits: SectionVisits = SectionVisits(defaults: nil, now: Date(timeIntervalSinceNow: -3600))
        XCTAssertEqual(mark(of: original, visits: visits)?.name, "deployed")

        original.configuration.keptForReference = true
        XCTAssertNil(mark(of: original, visits: visits))
        let claim: CourseActivity.PreviewBuildClaim = CourseActivity.beginPreviewBuildClaim(
            folderPath: folder.path, courseCode: "ICS3U", sectionNumber: 1
        )
        XCTAssertEqual(mark(of: original, visits: visits), .buildingThePreview)
        CourseActivity.endPreviewBuild(claim)
    }

    /// The ten-minute wait running out leaves the run going: the lease goes
    /// when that run ends, so no glasses are left behind.
    func testAPreviewGivenUpOnHandsItsLeaseBackWhenItsRunEnds() throws {
        let view: String = try source("mac-app/QuartzTeachers/Views/Section/SectionDetailView.swift")
        let phaseThree: Range<String.Index> = try XCTUnwrap(view.range(of: "// Phase 3:"))
        let end: Range<String.Index> = try XCTUnwrap(view.range(of: "func stopBecauseNoAddressWasAnnounced()"))
        let waiting: String = String(view[phaseThree.upperBound..<end.lowerBound])
        let givenUp: Range<String.Index> = try XCTUnwrap(
            waiting.range(of: "previewBuildWait.end()", options: .backwards)
        )
        let after: String = String(waiting[givenUp.upperBound...])
        XCTAssertTrue(after.contains("await previewRunner.waitUntilFinished()"))
        XCTAssertTrue(after.contains("if previewLease == leaseGivenUpOn {\n                releasePreviewLease()"))
    }

    func testARenamedCourseKeepsWhatWasSeen() throws {
        let visits: SectionVisits = SectionVisits(defaults: nil, now: Date(timeIntervalSinceNow: -3600))
        let old: Course = try course("ICS3U")
        try stampADeploy(of: old, at: Date())
        visits.noteSeen(folder: folder, course: old, sectionNumber: 1)
        visits.followRename(folder: folder, from: "ICS3U", to: "ICS4U", sectionNumbers: [1, 2])
        let renamed: Course = try course("ICS4U")
        try stampADeploy(of: renamed, at: Date())
        let seen: Date = visits.seenDeploy(folder: folder, courseCode: "ICS4U", sectionNumber: 1)
        XCTAssertEqual(seen, visits.seenDeploy(folder: folder, courseCode: "ICS3U", sectionNumber: 1))
        XCTAssertGreaterThan(seen, visits.keptSince)
    }

    // MARK: - What is truly happening

    /// A deploy's spinner lasts exactly as long as its record, which every
    /// way out of a deploy ends, and a deploy that wrote no stamp (it failed
    /// or was stopped) leaves nothing.
    func testADeploysSpinnerEndsWithTheDeployAndAFailureLeavesNoCheckmark() throws {
        let course: Course = try course()
        let visits: SectionVisits = SectionVisits(defaults: nil, now: Date(timeIntervalSinceNow: -3600))
        CourseActivity.beginPublish(folderPath: folder.path, courseCode: "ICS3U", sectionNumber: 1)
        XCTAssertEqual(mark(of: course, visits: visits), .deploying)
        XCTAssertNil(activityMark(section: 2), "another section is not deploying")
        CourseActivity.endPublish(folderPath: folder.path, courseCode: "ICS3U", sectionNumber: 1)
        XCTAssertNil(mark(of: course, visits: visits))

        CourseActivity.beginPublish(folderPath: folder.path, courseCode: "ICS3U", sectionNumber: 1)
        try stampADeploy(of: course, at: Date())
        XCTAssertEqual(mark(of: course, visits: visits), .deploying)
        CourseActivity.endPublish(folderPath: folder.path, courseCode: "ICS3U", sectionNumber: 1)
        XCTAssertEqual(mark(of: course, visits: visits)?.name, "deployed")
    }

    /// The wait's end is the page's first answer after the landed line
    /// (#1011), or the run's end.
    func testAPreviewsSpinnerTurnsToGlassesWhenItsPageAnswersAndGoesWhenItEnds() throws {
        let wait: PreviewBuildWait = PreviewBuildWait()
        let outcome: PreviewStartRecords.Outcome = PreviewStartRecords.begin(
            wait: wait, folderPath: folder.path, courseCode: "ICS3U", sectionNumber: 1
        )
        guard case .began(let lease) = outcome else {
            return XCTFail("the preview began")
        }
        XCTAssertEqual(activityMark(), .buildingThePreview)
        wait.end()
        XCTAssertEqual(activityMark(), .previewOpen)
        XCTAssertNil(activityMark(section: 2))
        PreviewLeases.release(lease)
        XCTAssertNil(activityMark())
    }

    func testTheAssistantsRebuildWithNoWindowSpins() throws {
        let claim: CourseActivity.PreviewBuildClaim = CourseActivity.beginPreviewBuildClaim(
            folderPath: folder.path, courseCode: "ICS3U", sectionNumber: 2
        )
        XCTAssertEqual(activityMark(section: 2), .buildingThePreview)
        XCTAssertNil(activityMark(section: 1))
        CourseActivity.endPreviewBuild(claim)
        XCTAssertNil(activityMark(section: 2))
    }

    /// Another program's leases, real files: this process's own, read by a
    /// watcher told it is someone else.
    func testAnotherProgramsWorkOnTheSectionIsShownAndOnlyWhereItIsNamed() throws {
        let courses: URL = folder.appendingPathComponent("courses", isDirectory: true)
        let watcher: LeaseWatcher = LeaseWatcher(coursesDirectory: courses, ownPID: 1)
        let entry: WorkLeaseFiles.SectionEntry = WorkLeaseFiles.SectionEntry(
            section: 1, moment: ProcessLiveness.leaseMomentText(Date())
        )
        func shown(section: Int) -> SectionRowMark? {
            watcher.reread()
            var facts: SectionRowMark.Facts = SectionRowMark.Facts()
            SectionRowFacts.add(watcher.kindsNaming(section: section, ofCourse: "ics3u"), to: &facts)
            return SectionRowMark.mark(for: facts)
        }
        var written: [URL] = []
        for (kind, expected) in [
            (WorkLeaseFiles.previewKind, SectionRowMark.previewOpen),
            (WorkLeaseFiles.buildKind, SectionRowMark.buildingThePreview),
            (WorkLeaseFiles.publishKind, SectionRowMark.deploying)
        ] {
            written.append(try XCTUnwrap(WorkLeaseFiles.write(
                kind: kind, courseCode: "ICS3U", coursesDirectory: courses, sections: [entry]
            )).url)
            XCTAssertEqual(shown(section: 1), expected)
            XCTAssertNil(shown(section: 2), "a lease that names section 1 is not section 2's")
        }
        for url in written {
            try FileManager.default.removeItem(at: url)
        }
        XCTAssertNil(shown(section: 1), "nothing is left behind when the leases go")
        _ = try XCTUnwrap(WorkLeaseFiles.write(
            kind: WorkLeaseFiles.buildKind, courseCode: "ICS3U", coursesDirectory: courses
        ))
        XCTAssertNil(shown(section: 1), "work on the whole course is not one section's")
    }

    // MARK: - The row

    /// Going to a section and leaving it, in the window's own model.
    func testSelectingAndLeavingASectionSeesItsDeploy() throws {
        let course: Course = try course()
        let model: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        model.workspaceURL = folder
        model.courses = [course]
        let visits: SectionVisits = SectionVisits.shared

        try stampADeploy(of: course, at: Date(timeIntervalSinceNow: 60))
        XCTAssertEqual(mark(of: course, visits: visits)?.name, "deployed")
        model.selection = SidebarSelection.section("ICS3U", 2)
        XCTAssertEqual(mark(of: course, visits: visits)?.name, "deployed", "another section was visited")
        model.selection = SidebarSelection.section("ICS3U", 1)
        XCTAssertNil(mark(of: course, visits: visits))

        try stampADeploy(of: course, at: Date(timeIntervalSinceNow: 120))
        XCTAssertEqual(mark(of: course, visits: visits)?.name, "deployed", "finished while on the section")
        model.selection = SidebarSelection.course("ICS3U")
        XCTAssertNil(mark(of: course, visits: visits))
    }

    /// The row is one height and one width whatever it shows, so the name's
    /// room never changes either.
    func testNoMarkChangesTheRowsSize() {
        func size(_ mark: SectionRowMark?) -> CGSize {
            return NSHostingView(rootView: SectionRowLabel(
                sectionNumber: 1, systemImage: "doc.richtext", mark: mark, help: "", markIdentifier: ""
            ).fixedSize()).fittingSize
        }
        let unmarked: CGSize = size(nil)
        let marks: [SectionRowMark] = [
            .deploying, .buildingThePreview, .deployed(Date()), .deployStopped(failed: true),
            .deployStopped(failed: false), .previewOpen, .problems,
            .setForLater(Date())
        ]
        for mark in marks {
            XCTAssertEqual(size(mark), unmarked, mark.name)
        }
        let bare: CGFloat = NSHostingView(
            rootView: Label("Section 1", systemImage: "doc.richtext").fixedSize()
        ).fittingSize.height
        XCTAssertEqual(unmarked.height, bare, "the row is as tall as its name alone")
    }

    /// The words are attached to what is drawn, and the row asks the one
    /// rule.
    func testTheRowDrawsTheRulesMarkWithItsWords() throws {
        let sidebar: String = try source("mac-app/QuartzTeachers/Views/SidebarView.swift")
        XCTAssertTrue(sidebar.contains("mark = SectionRowMark.mark(for: SectionRowFacts.all("))
        XCTAssertTrue(sidebar.contains(".help(help)\n                            .accessibilityLabel(Text(help))"))
        XCTAssertEqual(sidebar.components(separatedBy: "sectionsWork: sectionsWork(of: course)").count - 1, 2)
        XCTAssertEqual(
            SidebarView.markHelp(.deploying, hasProblems: true), "Deploying"
        )
        XCTAssertEqual(
            SidebarView.markHelp(.previewOpen, hasProblems: true), "Preview is open"
        )
        XCTAssertEqual(
            SidebarView.markIdentifier(.previewOpen, courseCode: "ICS3U", sectionNumber: 2),
            "previewOpenMark-ICS3U-section2"
        )
    }
}
