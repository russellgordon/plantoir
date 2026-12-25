import XCTest
@testable import QuartzTeachers

/// Renaming a course, beyond what `contracts/course-management.json`
/// already pins.
///
/// The contract carries the RULE (what a code may be) and the EFFECTS (what
/// renaming touches and what it refuses to touch), because both apps have to
/// agree on those. What is here is the mac's own care: the failures that
/// must leave nothing half-done, and the sentence a teacher reads when
/// renaming had a consequence beyond itself.
@MainActor
final class CourseRenamerTests: XCTestCase {

    // MARK: - Stored properties

    var coursesURL: URL = URL(fileURLWithPath: "/")

    // MARK: - Functions

    override func setUp() {
        super.setUp()
        let root: URL = URL(fileURLWithPath: NSTemporaryDirectory())
            .appendingPathComponent("renamer-\(UUID().uuidString)")
        coursesURL = root.appendingPathComponent("courses")
        try? FileManager.default.createDirectory(at: coursesURL, withIntermediateDirectories: true)
        addTeardownBlock {
            try? FileManager.default.removeItem(at: root)
        }
    }

    /// A course on disk with one section, ready to be renamed.
    func makeCourse(code: String) throws -> Course {
        let courseURL: URL = coursesURL.appendingPathComponent(code)
        try FileManager.default.createDirectory(
            at: courseURL.appendingPathComponent("section1"), withIntermediateDirectories: true
        )
        let configURL: URL = courseURL.appendingPathComponent("course_config.json")
        let values: [String: Any] = [
            "course_code": code,
            "course_name": "A Course",
            "section_numbers": [1],
            "num_sections": 1,
        ]
        try JSONSerialization.data(withJSONObject: values).write(to: configURL)
        return Course(
            code: code,
            directoryURL: courseURL,
            configuration: try CourseConfiguration(contentsOf: configURL)
        )
    }

    // MARK: - A course that could not be renamed, by its own name

    /// Ruling 225.9: every code of the contract's club table, a course's or a
    /// club's, is named in the contract's one title. MUST FAIL with either
    /// told what it is ("Could not rename club") in place of its name.
    func testACourseAndAClubThatCouldNotBeRenamedAreNamed() throws {
        var says: String?
        for row in try AlertLookTests.rows() {
            if row.id == "couldNotRename" {
                says = row.says
            }
        }
        let title: String = try XCTUnwrap(says)
        XCTAssertEqual(title, "{course} could not be renamed.")
        let table: [String: Any] = try WorkLeaseLivenessTests.contract(
            "course-management.json", ["courseCode", "clubDetection"]
        )
        let cases: [[String: Any]] = try XCTUnwrap(table["cases"] as? [[String: Any]])
        XCTAssertGreaterThan(cases.count, 8)
        for row in cases {
            let code: String = try XCTUnwrap(row["code"] as? String)
            XCTAssertEqual(
                CourseRenamer.couldNotRenameTitle(course: code),
                title.replacingOccurrences(of: "{course}", with: code)
            )
        }
    }

    /// The title is for what was being renamed, though another row is
    /// selected by the time it is refused, and by the code it still has.
    /// MUST FAIL with the title read from the selection, or with the code
    /// that was typed.
    func testTheTitleIsForTheOneBeingRenamedNotTheOneSelected() async throws {
        let club: Course = try makeCourse(code: "CODING")
        let course: Course = try makeCourse(code: "ICS3U")
        try FileManager.default.createDirectory(
            at: coursesURL.appendingPathComponent("TAKEN"), withIntermediateDirectories: true
        )
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.chooseWorkspace(at: coursesURL.deletingLastPathComponent())

        // The rename itself fails.
        workspace.selection = SidebarSelection.course("ICS3U")
        await workspace.rename(club, to: "TAKEN")?.value
        XCTAssertEqual(workspace.renameProblem?.title, "CODING could not be renamed.")
        XCTAssertEqual(
            workspace.renameProblem?.message, "There is already something called TAKEN in this working folder."
        )
        workspace.selection = SidebarSelection.course("CODING")
        await workspace.rename(course, to: "TAKEN")?.value
        XCTAssertEqual(workspace.renameProblem?.title, "ICS3U could not be renamed.")

        // Refused before it starts: its unit word is being renamed, then it
        // is previewing.
        let folderPath: String = try XCTUnwrap(workspace.workspaceURL).path
        workspace.renameProblem = nil
        let claim: CourseActivity.UnitWordRenameClaim = try XCTUnwrap(
            CourseActivity.beginUnitWordRename(folderPath: folderPath, courseCode: "CODING")
        )
        XCTAssertNil(workspace.rename(club, to: "ROBOTICS"))
        XCTAssertEqual(workspace.renameProblem?.title, "CODING could not be renamed.")
        CourseActivity.endUnitWordRename(claim)

        workspace.renameProblem = nil
        PreviewLeases.reset()
        defer { PreviewLeases.reset() }
        _ = try PreviewLeases.lease(folderPath: folderPath, courseCode: "CODING", sectionNumber: 1)
        XCTAssertNil(workspace.rename(club, to: "ROBOTICS"))
        XCTAssertEqual(workspace.renameProblem?.title, "CODING could not be renamed.")
        XCTAssertEqual(
            workspace.renameProblem?.message,
            "CODING is previewing or deploying right now. Stop that first, then rename."
        )
    }

    // MARK: - Refusals

    /// The folder is checked, not just the list of courses the app knows
    /// about. A folder with no settings in it is invisible to the sidebar
    /// but very much in the way of a move.
    func testRenamingOntoAFolderThatIsAlreadyThereIsRefused() async throws {
        let course: Course = try makeCourse(code: "ICS3U")
        try FileManager.default.createDirectory(
            at: coursesURL.appendingPathComponent("ICS4U"), withIntermediateDirectories: true
        )

        do {
            let error: Error = await errorThrown(by: {
            _ = try await CourseRenamer.rename(
                course, to: "ICS4U", coursesDirectoryURL: coursesURL, existingCodes: ["ICS3U"],
                runner: SilentLaunchControl()
            )
        })
            XCTAssertEqual(
                (error as? CourseRenamer.Problem)?.errorDescription,
                "There is already something called ICS4U in this working folder."
            )
        }

        XCTAssertTrue(
            FileManager.default.fileExists(atPath: course.directoryURL.path),
            "a refused rename leaves the course exactly where it was"
        )
        XCTAssertEqual(course.configuration.courseCode, "ICS3U", "and its settings untouched")
    }

    /// A code the rule refuses never reaches the file system, and the reason
    /// a teacher reads is the rule's own sentence rather than a second one
    /// written here.
    ///
    /// The refused example is `ICS4U!` rather than the `ICS-4U` it used to
    /// be: dashes became legal on 2026-08-23, because British Columbia's
    /// course codes contain them. What this test is actually about is that
    /// the reason a teacher reads comes off `CourseCodeRule` rather than
    /// being written a second time here, so any still-refused character
    /// serves.
    func testAnUnusableCodeIsRefusedInTheRulesOwnWords() async throws {
        let course: Course = try makeCourse(code: "ICS3U")

        do {
            let error: Error = await errorThrown(by: {
            _ = try await CourseRenamer.rename(
                course, to: "ICS4U!", coursesDirectoryURL: coursesURL, existingCodes: ["ICS3U"],
                runner: SilentLaunchControl()
            )
        })
            XCTAssertEqual(
                (error as? CourseRenamer.Problem)?.errorDescription,
                CourseCodeRule.problem("ICS4U!", existingCodes: ["ICS3U"])
            )
        }
    }

    /// Pressing Return without changing anything, or changing only the
    /// capitalisation, is a teacher changing their mind — not an error, and
    /// not a move.
    func testRenamingToTheSameCodeDoesNothingAtAll() async throws {
        let course: Course = try makeCourse(code: "ICS3U")

        for typed in ["ICS3U", "ics3u", "  ICS3U  ", ""] {
            let outcome: CourseRenamer.Outcome = try await CourseRenamer.rename(
                course, to: typed, coursesDirectoryURL: coursesURL, existingCodes: ["ICS3U"],
                runner: SilentLaunchControl()
            )
            XCTAssertEqual(outcome.newCode, "ICS3U", "typed “\(typed)”")
            XCTAssertTrue(outcome.isQuiet, "typed “\(typed)”")
            XCTAssertTrue(FileManager.default.fileExists(atPath: course.directoryURL.path))
        }
    }

    /// A course whose OLD code is outside the rule can be renamed to one
    /// inside it (#402).
    ///
    /// The command-line setup lets such a course through with a note that
    /// says "rename the course in Plantoir" — a course made at the command
    /// line before #402 could be called "C++". That sentence is only true if
    /// the rename accepts any old code and asks the rule of the NEW one only.
    func testACourseWithACodeOutsideTheRuleCanBeRenamedIntoIt() async throws {
        let buildsRoot: URL = coursesURL.deletingLastPathComponent().appendingPathComponent("builds")
        BuildOutputLocation.buildsRootOverride = buildsRoot
        defer { BuildOutputLocation.buildsRootOverride = nil }
        let course: Course = try makeCourse(code: "C++")
        XCTAssertNotNil(CourseCodeRule.problem("C++", existingCodes: []), "the old code is outside the rule")

        let outcome: CourseRenamer.Outcome = try await CourseRenamer.rename(
            course, to: "CPP", coursesDirectoryURL: coursesURL, existingCodes: ["C++"],
            runner: SilentLaunchControl()
        )

        XCTAssertEqual(outcome.newCode, "CPP")
        let movedConfigURL: URL = coursesURL.appendingPathComponent("CPP/course_config.json")
        XCTAssertEqual(try CourseConfiguration(contentsOf: movedConfigURL).courseCode, "CPP")
        XCTAssertFalse(FileManager.default.fileExists(atPath: coursesURL.appendingPathComponent("C++").path))
    }

    // MARK: - What the teacher is told

    /// Nothing at all, in the ordinary case. A teacher who has just watched
    /// the row change does not need an alert to confirm it.
    func testAnOrdinaryRenameSaysNothing() {
        let outcome = CourseRenamer.Outcome(
            newCode: "ICS4U", stoppedScheduledSections: [], unstoppedScheduledSections: []
        )
        XCTAssertNil(CourseRenamer.noticeAfterRenaming(outcome))
    }

    func testTheNoticeNamesTheSectionsAndReadsAsEnglish() {
        let one = CourseRenamer.Outcome(
            newCode: "ICS4U", stoppedScheduledSections: [1], unstoppedScheduledSections: []
        )
        let notice: CourseRenamer.Notice = try! XCTUnwrap(CourseRenamer.noticeAfterRenaming(one))
        XCTAssertEqual(notice.title, "Deploying on a schedule was turned off.")
        XCTAssertTrue(notice.message.hasPrefix("Section 1 of ICS4U was set to deploy on its own."), notice.message)

        let several = CourseRenamer.Outcome(
            newCode: "ICS4U", stoppedScheduledSections: [1, 2, 4], unstoppedScheduledSections: []
        )
        let plural: CourseRenamer.Notice = try! XCTUnwrap(CourseRenamer.noticeAfterRenaming(several))
        XCTAssertTrue(
            plural.message.hasPrefix("Sections 1, 2 and 4 of ICS4U were set to deploy on their own."),
            plural.message
        )
    }

    /// A scheduled deploy that could NOT be turned off is a warning rather
    /// than news, and the title says so — an alert headed "Renamed" would be
    /// true of both cases and useful for neither.
    func testAScheduledPublishThatSurvivesIsHeadedAsAWarning() {
        let outcome = CourseRenamer.Outcome(
            newCode: "ICS4U", stoppedScheduledSections: [], unstoppedScheduledSections: [2]
        )
        let notice: CourseRenamer.Notice = try! XCTUnwrap(CourseRenamer.noticeAfterRenaming(outcome))
        XCTAssertEqual(notice.title, "A scheduled deploy may still run.")
        XCTAssertTrue(notice.message.contains("may still try to deploy under the old name"), notice.message)
    }

    func testSectionsAreListedTheWayEnglishListsThem() {
        XCTAssertEqual(CourseRenamer.listed([1]), "Section 1")
        XCTAssertEqual(CourseRenamer.listed([1, 2]), "Sections 1 and 2")
        XCTAssertEqual(CourseRenamer.listed([1, 2, 4]), "Sections 1, 2 and 4")
    }
}
