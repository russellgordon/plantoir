import XCTest
@testable import QuartzTeachers

/// #1044: a walk that passes over an entry by its name asks the enumerator to
/// skip only when that entry is a folder. Asked after a file (`.DS_Store` is
/// in most courses), `skipDescendants` skips the contents of the NEXT folder
/// the walk meets, on APFS as on exFAT. Each course here has forty folders of
/// one page and one such file, so whatever order the disk lists them in, a
/// folder all but always follows the file.
@MainActor
final class WalkPastASkippedFileTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = FileManager.default.temporaryDirectory

    let folderCount: Int = 40

    // MARK: - Setting up

    override func setUp() async throws {
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("walk-past-a-file-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
    }

    override func tearDown() async throws {
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - The walks

    /// A one-section restore puts Section 1's key back on every shared page.
    func testAOneSectionRestoreReachesEverySharedPage() throws {
        let course: URL = root.appendingPathComponent("ICS3U", isDirectory: true)
        let backup: URL = root.appendingPathComponent("backup", isDirectory: true)
        try layPages("---\ntitle: P\npublishForSection1: false\n---\nText\n", in: course)
        try layPages("---\ntitle: P\npublishForSection1: true\n---\nText\n", in: backup)
        try Data("x".utf8).write(to: course.appendingPathComponent(".DS_Store"))

        let plan: CourseRestorer.SectionKeysPlan = CourseRestorer.planPerSectionKeys(
            1, inCourseAt: course, from: backup, fromTheMenu: false
        )

        XCTAssertEqual(plan.pages.count, folderCount)
    }

    /// Adding a section gives every shared page the new section's keys.
    func testAddingASectionReachesEverySharedPage() throws {
        let course: Course = try courseWithTwoSections()
        try layPages("---\ntitle: P\ncreatedSection1: 2026-09-08\npublishForSection1: true\n---\nText\n", in: course.directoryURL)
        try Data("x".utf8).write(to: course.directoryURL.appendingPathComponent("section2"))

        let plan: SectionAdder.CourseLevelPlan = SectionAdder.planCourseLevelPages(
            in: course, toInclude: 3, created: "2026-09-08"
        )

        XCTAssertEqual(plan.pages.count, folderCount)
    }

    func testASectionsPagesAreAllFound() throws {
        let course: Course = try courseWithTwoSections()
        try layPages("Text\n", in: course.directoryURL)
        try Data("x".utf8).write(to: course.directoryURL.appendingPathComponent("section2"))

        XCTAssertEqual(ClassPages.pagesOfSection(1, in: course).count, folderCount)
    }

    func testAFolderRenameReadsEveryPage() throws {
        try layPages("Text\n", in: root)
        try Data("x".utf8).write(to: root.appendingPathComponent("node_modules"))

        XCTAssertEqual(SpecialFolderRenamer.markdownPages(in: root).count, folderCount)
    }

    func testTheAssistantsFileNamesAreAllFound() throws {
        for index in 0..<folderCount {
            try write("x", to: "Media \(index)/picture \(index).png", in: root)
        }
        try Data("x".utf8).write(to: root.appendingPathComponent("node_modules"))

        let names: Set<String> = AssistToolRunner.fileNames(under: root)

        for index in 0..<folderCount {
            XCTAssertTrue(names.contains("picture \(index).png"), "picture \(index).png")
        }
    }

    /// Whichever page is removed, the section reads as changed.
    func testAChangeInAnyFolderChangesTheFingerprint() throws {
        try layPages("Text\n", in: root)
        try Data("x".utf8).write(to: root.appendingPathComponent("published"))
        var seen: Set<String> = [fingerprint()]
        for index in 0..<folderCount {
            try FileManager.default.removeItem(at: root.appendingPathComponent("Folder \(index)/page.md"))
            seen.insert(fingerprint())
        }
        XCTAssertEqual(seen.count, folderCount + 1)
    }

    // MARK: - Functions

    private func fingerprint() -> String {
        return SectionPublishState.fingerprint(
            courseDirectory: root, sectionNumber: 1, excludingRelativePaths: ["published"]
        )
    }

    private func courseWithTwoSections() throws -> Course {
        let folder: URL = root.appendingPathComponent("ICS3U", isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let settings: URL = folder.appendingPathComponent("course_config.json")
        try Data("{\"course_code\": \"ICS3U\", \"section_numbers\": [1, 2]}".utf8).write(to: settings)
        return Course(
            code: "ICS3U", directoryURL: folder, configuration: try CourseConfiguration(contentsOf: settings)
        )
    }

    private func layPages(_ text: String, in folder: URL) throws {
        for index in 0..<folderCount {
            try write(text, to: "Folder \(index)/page.md", in: folder)
        }
    }

    private func write(_ text: String, to relativePath: String, in folder: URL) throws {
        let url: URL = folder.appendingPathComponent(relativePath)
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data(text.utf8).write(to: url)
    }
}
