import XCTest
@testable import QuartzTeachers

/// A whole New Course, run by the app's own runner and answered by
/// `NewCourseCreator`, against the REAL `setup_course.py` (#1019).
///
/// `setup.sh` here is a stand-in that starts that script on this Mac instead
/// of in the website builder: everything between the app and the questions is
/// real, the `PLANTOIR_QUESTION:` line before each of them included. A line
/// joined to the question after it would be kept from the transcript with it,
/// and New Course would wait for ever.
@MainActor
final class NewCourseQuestionLinesTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = FileManager.default.temporaryDirectory

    // MARK: - Setting up

    override func setUp() async throws {
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("new-course-questions-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: root.appendingPathComponent("courses"), withIntermediateDirectories: true)
    }

    override func tearDown() async throws {
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - Helpers

    /// Whether the `python3` the stand-in will find (the same PATH it sets) is new
    /// enough for `setup_course.py`, which is written for Python 3.10 and later.
    static func thisMacsPythonRunsTheSetupScript() -> Bool {
        let check: Process = Process()
        check.executableURL = URL(fileURLWithPath: "/bin/bash")
        check.arguments = [
            "-c",
            "export PATH=\"/opt/homebrew/bin:/usr/local/bin:$PATH\"; exec python3 -c 'import sys; sys.exit(0 if sys.version_info >= (3, 10) else 1)'",
        ]
        check.standardOutput = FileHandle.nullDevice
        check.standardError = FileHandle.nullDevice
        do {
            try check.run()
        } catch {
            return false
        }
        check.waitUntilExit()
        return check.terminationStatus == 0
    }

    func writeTheStandInSetup() throws {
        let repository: String = UndoContractReplay.repositoryURL().path
        let script: String = """
            #!/bin/bash
            # The app passes "--" and then setup_course.py's own arguments.
            shift
            printf '%s' "$PLANTOIR_RUN_BY_APP" > run-by-app.txt
            export PATH="/opt/homebrew/bin:/usr/local/bin:$PATH"
            export PYTHONDONTWRITEBYTECODE=1
            export PLANTOIR_SUPPORT_DIR="\(repository)/support"
            export PLANTOIR_CONTRACTS_DIR="\(repository)/contracts"
            export PLANTOIR_SCRIPTS_DIR="\(repository)/scripts"
            export PLANTOIR_QUARTZ_DIR="$PWD/no-quartz-here"
            export PLANTOIR_COURSES_DIR="$PWD/courses"
            exec python3 "\(repository)/scripts/setup_course.py" "$@"
            """
        let url: URL = root.appendingPathComponent("setup.sh")
        try script.write(to: url, atomically: true, encoding: .utf8)
        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: url.path)
    }

    static func configuration() -> [String: Any] {
        let fonts: [String: String] = ["header": "Helvetica, Arial", "body": "Helvetica, Arial", "code": "IBM Plex Mono"]
        return [
            "course_code": "ZZT2O",
            "course_name": "Question Lines Test",
            "custom_short_name": "",
            "locale": "en-US",
            "emojis": ["sections": ["section1": "🧪", "section2": "🌲"]],
            "num_sections": 2,
            "section_numbers": [1, 2],
            "shared_folders": ["Concepts", "Exercises"],
            "shared_files": ["Learning Goals.md"],
            "per_section_folders": ["All Classes"],
            "per_section_files": ["Key Links.md"],
            "hidden": ["Media"],
            "expandable": ["Concepts"],
            "expandOnFolderClick": false,
            "footer_html": "",
            "show_reading_time": false,
            "use_skeleton": false,
            "prepopulate_example_content": false,
            "fonts": ["default": fonts, "sections": ["section1": fonts, "section2": fonts]],
            "show_section_marker": ["sections": ["section1": true, "section2": true]],
            "color_schemes": ["section1": "quartz-standard", "section2": "quartz-standard"],
        ]
    }

    // MARK: - Functions

    func testACourseOfTwoSectionsIsMadeWithEveryQuestionNamed() async throws {
        try XCTSkipUnless(
            NewCourseQuestionLinesTests.thisMacsPythonRunsTheSetupScript(),
            "The stand-in runs scripts/setup_course.py with this Mac's own python3, which must be 3.10 or newer; the app itself never uses it."
        )
        try writeTheStandInSetup()
        let creator: NewCourseCreator = NewCourseCreator()
        creator.createCourse(configuration: NewCourseQuestionLinesTests.configuration(), workspaceURL: root)
        XCTAssertNil(creator.preparationProblem)

        let end: Date = Date().addingTimeInterval(240)
        while creator.isCreating && Date() < end {
            try await Task.sleep(for: .milliseconds(100))
        }
        let shown: String = creator.runner.transcript.displayText
        if creator.isCreating {
            creator.cancel()
            XCTFail("New Course is still waiting at a question; the end of what it shows:\n\(shown.suffix(1500))")
            return
        }
        XCTAssertEqual(creator.runner.lastExitCode, 0, String(shown.suffix(1500)))
        XCTAssertNil(creator.finishingProblem)
        XCTAssertEqual(creator.landedCourseCode, "ZZT2O")
        XCTAssertFalse(shown.contains("PLANTOIR_QUESTION"), "a teacher sees no such line")
        XCTAssertEqual(try String(contentsOf: root.appendingPathComponent("run-by-app.txt"), encoding: .utf8), "1")

        let course: URL = root.appendingPathComponent("courses/ZZT2O")
        let made: CourseConfiguration = try CourseConfiguration(contentsOf: course.appendingPathComponent("course_config.json"))
        XCTAssertEqual(made.courseName, "Question Lines Test")
        XCTAssertEqual(made.sectionNumbers, [1, 2])
        XCTAssertEqual(made.emoji(forSection: 2), "🌲")
        XCTAssertEqual(made.colourSchemeID(forSection: 2), "quartz-standard")
        for path in ["Concepts/index.md", "section1/index.md", "section2/index.md", "section2/Key Links.md"] {
            XCTAssertTrue(FileManager.default.fileExists(atPath: course.appendingPathComponent(path).path), path)
        }
    }
}
