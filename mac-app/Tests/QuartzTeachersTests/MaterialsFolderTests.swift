import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// The folder where an assistant puts the materials it makes for a course,
/// shown and changed at the end of Printing in Course Settings (#1257;
/// `contracts/app-rules.json` → `configurationRules.materialsFolderRow`).
@MainActor
final class MaterialsFolderTests: XCTestCase {

    // MARK: - Types

    /// The course on screen, which Edit > Undo replaces.
    @Observable
    @MainActor
    final class Page {
        var course: Course

        init(_ course: Course) {
            self.course = course
        }
    }

    struct PageView: View {
        let page: Page
        let session: CourseSettingsSession
        let choice: DeployFolderChoice

        var body: some View {
            Form {
                MaterialsFolderView(
                    course: page.course, session: session, folderIsAway: false, folderChoice: choice
                )
            }
            .formStyle(.grouped)
        }
    }

    // MARK: - Stored properties

    private var root: URL = FileManager.default.temporaryDirectory

    private var listFolder: URL = FileManager.default.temporaryDirectory

    private var previousTrail: ProblemReportStore = ActivityTrail.store

    // MARK: - Set up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        let unique: String = UUID().uuidString
        root = FileManager.default.temporaryDirectory.appendingPathComponent("materials-\(unique)", isDirectory: true)
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("materials-list-\(unique)", isDirectory: true)
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
        UndoJournalLocation.folderOverride = listFolder
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent(".trail"))
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        ActivityTrail.store = previousTrail
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - The one value

    /// What an assistant wrote is what the row reads.
    func testTheRowReadsTheFileTheAssistantWrites() throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        XCTAssertEqual(MaterialsFolder.path(courseDirectory: course.directoryURL), "")
        try writeAsAnAssistant("/Users/teacher/Documents/handouts/ICS3U", for: course)
        XCTAssertEqual(
            MaterialsFolder.path(courseDirectory: course.directoryURL), "/Users/teacher/Documents/handouts/ICS3U"
        )
    }

    /// The app writes the very file, and keys, the skill tells an assistant
    /// to read.
    func testTheAppWritesTheFileTheSkillReads() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        try writeAsAnAssistant("/old", for: course)
        let day: CalendarDay = try XCTUnwrap(CalendarDay(text: "2027-01-04"))
        try await MaterialsFolder.choose("/Users/teacher/Documents/ICS3U", for: course, on: day)

        let written: [String: Any] = try remembered(course)
        XCTAssertEqual(written["folder"] as? String, "/Users/teacher/Documents/ICS3U")
        XCTAssertEqual(written["recorded"] as? String, "2027-01-04")
        XCTAssertNil(written["teacherSaid"], "the words were about the old folder")

        let formats: [String: Any] = try contract("file-formats.json")
        let format: [String: Any] = try XCTUnwrap(formats["handoutsFolder"] as? [String: Any])
        let place: String = try XCTUnwrap(format["path"] as? String)
        XCTAssertEqual(
            MaterialsFolder.fileURL(courseDirectory: course.directoryURL).path,
            root.path + "/" + place.replacingOccurrences(of: "<CODE>", with: "ICS3U")
        )
        let skill: String = try String(
            contentsOf: repositoryRoot.appendingPathComponent(
                "support/agent_guidance/skills/plantoir-handouts/SKILL.md"
            ),
            encoding: .utf8
        )
        XCTAssertTrue(skill.contains("Read `" + place + "` first"), "the skill reads another file")
    }

    /// One step, named as every other Course Settings change is; the Undo
    /// gives back the folder before it, and the file as it was.
    func testUndoTakesTheChangeBackUnderTheSettingsName() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        try writeAsAnAssistant("/old", for: course)
        let file: URL = MaterialsFolder.fileURL(courseDirectory: course.directoryURL)
        let before: Data = try Data(contentsOf: file)
        try await MaterialsFolder.choose("/new", for: course, on: CalendarDay.today())

        let journal: UndoJournal = UndoJournal(folderURL: listFolder)
        let records: [Int: UndoStepRecord] = try journal.read().records
        XCTAssertEqual(records.count, 1)
        XCTAssertEqual(records[1]?.step.action?.key, "saveCourseSettings")

        let root: URL = self.root
        XCTAssertEqual(journal.undoNewest(resolveRoot: { _ in root }), .undone(seq: 1))
        XCTAssertEqual(try Data(contentsOf: file), before)
    }

    /// The first folder a course is given: Undo goes back to none chosen.
    func testUndoOfTheFirstFolderLeavesNoneChosen() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        try await MaterialsFolder.choose("/new", for: course, on: CalendarDay.today())
        XCTAssertEqual(MaterialsFolder.path(courseDirectory: course.directoryURL), "/new")
        let root: URL = self.root
        XCTAssertEqual(
            UndoJournal(folderURL: listFolder).undoNewest(resolveRoot: { _ in root }), .undone(seq: 1)
        )
        XCTAssertEqual(MaterialsFolder.path(courseDirectory: course.directoryURL), "")
    }

    /// Choosing the folder that is chosen already is no change.
    func testTheSameFolderAgainIsNoStep() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        try writeAsAnAssistant("/same", for: course)
        let file: URL = MaterialsFolder.fileURL(courseDirectory: course.directoryURL)
        let before: Data = try Data(contentsOf: file)
        try await MaterialsFolder.choose("/same", for: course, on: CalendarDay.today())
        XCTAssertEqual(try Data(contentsOf: file), before)
        XCTAssertEqual(try UndoJournal(folderURL: listFolder).read().records.count, 0)
    }

    // MARK: - How the row reads

    func testEveryContractCase() throws {
        let rules: [String: Any] = try XCTUnwrap(
            try contract("app-rules.json")["configurationRules"] as? [String: Any]
        )
        let block: [String: Any] = try XCTUnwrap(rules["materialsFolderRow"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(block["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 3, "materialsFolderRow has shrunk")
        let words: [String: Any] = try SharedRulesContractTests.section("courseSettingsWording")
        for testCase in cases {
            let written: String = try XCTUnwrap(testCase["input"] as? String)
            let path: String = written
                .replacingOccurrences(of: "@FOLDER@", with: root.path)
                .replacingOccurrences(of: "@MISSING@", with: root.appendingPathComponent("nope").path)
            var sentences: [String] = []
            for key in try XCTUnwrap(testCase["says"] as? [String]) {
                sentences.append(try XCTUnwrap(words[key] as? String, key))
            }
            let isUsable: Bool = DeployFolderLooks.askTheDisk(path: path)
            let row: MaterialsFolderRow = MaterialsFolderRow(trail: DeployFolderRow(path: path, isUsable: isUsable).trail)
            XCTAssertEqual(row.trail.rawValue, testCase["trail"] as? String, written)
            XCTAssertEqual(row.line ?? row.caption, sentences.joined(separator: " "), written)
        }
    }

    // MARK: - The chooser

    /// The courses folder and all in it are grey; the working folder and a
    /// folder beside the courses are not.
    func testTheCoursesFolderIsGrey() throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let courses: URL = course.directoryURL.deletingLastPathComponent()
        let beside: URL = root.appendingPathComponent("courses for next year", isDirectory: true)
        try FileManager.default.createDirectory(at: beside, withIntermediateDirectories: true)
        let rule: MaterialsFolderChooserRule = MaterialsFolderChooserRule(coursesFolder: courses)
        XCTAssertFalse(rule.panel(self, shouldEnable: courses))
        XCTAssertFalse(rule.panel(self, shouldEnable: course.directoryURL))
        XCTAssertTrue(rule.panel(self, shouldEnable: root))
        XCTAssertTrue(rule.panel(self, shouldEnable: beside))
    }

    /// A chooser already standing inside the courses folder has nothing to
    /// grey: Choose is refused, in the contract's words.
    func testChooseInsideTheCoursesIsRefused() throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let rule: MaterialsFolderChooserRule = MaterialsFolderChooserRule(
            coursesFolder: course.directoryURL.deletingLastPathComponent()
        )
        XCTAssertThrowsError(try rule.panel(self, validate: course.directoryURL)) { error in
            XCTAssertEqual(error.localizedDescription, CourseSettingsWording.materialsFolderInsideACourse)
        }
        XCTAssertNoThrow(try rule.panel(self, validate: root))
    }

    // MARK: - On screen

    /// Choose… asks nothing more: the folder picked is remembered, and no
    /// file is moved out of the old one.
    func testAFolderPickedIsRememberedAndNothingMoves() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let old: URL = try makeFolder("old")
        let new: URL = try makeFolder("new")
        let handout: URL = old.appendingPathComponent("Graphs.tex")
        try Data("x".utf8).write(to: handout)
        try writeAsAnAssistant(old.path, for: course)
        let choice: DeployFolderChoice = DeployFolderChoice(ask: { (_: NSWindow?) in
            return new.path
        })
        let host: TableHost = TableHost(PageView(page: Page(course), session: CourseSettingsSession(), choice: choice))
        defer { host.close() }

        choice.choose(for: .primary)
        try await wait("the folder is remembered", until: {
            return MaterialsFolder.path(courseDirectory: course.directoryURL) == new.path
        })
        XCTAssertTrue(FileManager.default.fileExists(atPath: handout.path))
        XCTAssertEqual(try FileManager.default.contentsOfDirectory(atPath: new.path), [])
    }

    /// A folder that could not be remembered raises the page's own alert.
    func testAFolderThatCannotBeRememberedIsSaid() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let new: URL = try makeFolder("new")
        try writeAsAnAssistant("/old", for: course)
        let folder: String = MaterialsFolder.fileURL(courseDirectory: course.directoryURL).deletingLastPathComponent().path
        chmod(folder, 0o555)
        defer {
            chmod(folder, 0o755)
        }
        let session: CourseSettingsSession = CourseSettingsSession()
        let choice: DeployFolderChoice = DeployFolderChoice(ask: { (_: NSWindow?) in
            return new.path
        })
        let host: TableHost = TableHost(PageView(page: Page(course), session: session, choice: choice))
        defer { host.close() }
        choice.choose(for: .primary)
        try await wait("the alert is raised", until: { return session.couldNotBeSaved })
        XCTAssertEqual(MaterialsFolder.path(courseDirectory: course.directoryURL), "/old")
    }

    /// What VoiceOver is given: the row's name, the folder's location, and
    /// that it is gone. The line goes by itself when the folder comes back.
    func testVoiceOverIsToldTheLabelTheLocationAndThatTheFolderIsGone() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let folder: URL = root.appendingPathComponent("ICS3U handouts", isDirectory: true)
        try writeAsAnAssistant(folder.path, for: course)
        let host: TableHost = show(course)
        defer { host.close() }
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(host.window)
        try await wait("the folder is found gone", until: { return !problems(in: host).isEmpty })

        XCTAssertEqual(problems(in: host), [CourseSettingsWording.materialsFolderGone])
        let tree: AccessibilityTree = AccessibilityTree(ofWindowTitled: host.window.title)
        let trail: AccessibilityTree.Element = try XCTUnwrap(tree.element(identifiedAs: "materialsFolderTrail"))
        XCTAssertEqual(trail.names, ["Folder location: " + folder.path])
        XCTAssertTrue(says(CourseSettingsWording.materialsFolderLabel, in: tree), tree.described())
        let button: AccessibilityTree.Element = try XCTUnwrap(tree.element(identifiedAs: "materialsFolderChooseButton"))
        XCTAssertEqual(button.names, ["Choose…"])

        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        aWindowBecomesKey()
        try await wait("the line goes by itself", until: { return problems(in: host).isEmpty })
    }

    /// The assistant asks and writes its file while the page is open: the
    /// row has it when the teacher is back, and after an Undo.
    func testTheRowFollowsTheFile() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let page: Page = Page(course)
        let host: TableHost = show(page)
        defer { host.close() }
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(host.window)
        XCTAssertEqual(trailNames(in: host), [], "no folder is chosen, so there is no location to draw")

        let first: URL = try makeFolder("first")
        try writeAsAnAssistant(first.path, for: course)
        aWindowBecomesKey()
        try await wait("the assistant's answer shows", until: {
            return trailNames(in: host) == ["Folder location: " + first.path]
        })

        // Edit > Undo reads the course again, as a new `Course`.
        let second: URL = try makeFolder("second")
        try writeAsAnAssistant(second.path, for: course)
        page.course = Course(code: "ICS3U", directoryURL: course.directoryURL, configuration: course.configuration)
        try await wait("the course read again shows", until: {
            return trailNames(in: host) == ["Folder location: " + second.path]
        })
    }

    /// The row is in the form exactly when the Planning tab is there.
    func testTheRowIsShownOnlyWithAnAssistantSetUp() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        for isSetUp in [true, false] {
            let form: CourseSettingsView = CourseSettingsView(
                course: course,
                session: CourseSettingsSession(),
                presence: OutsideAssistantPresence(copilotIsInstalled: isSetUp)
            )
            // Tall enough for the form to draw every row.
            let host: TableHost = TableHost(form, size: NSSize(width: 900, height: 5000))
            defer { host.close() }
            let title: String = "materials-form-\(UUID().uuidString)"
            try AccessibilityInspector.skipUnlessTheWindowCanBeRead(host.window)
            var tree: AccessibilityTree = AccessibilityTree(ofWindowTitled: title)
            try await wait("Printing is drawn", until: {
                // The form gives its window the course's title and subtitle
                // as it draws, and both are in the name asked for.
                host.window.title = title
                host.window.subtitle = ""
                tree = AccessibilityTree(ofWindowTitled: title)
                return !tree.elements(identifiedAs: "printSchoolNameField").isEmpty
            })
            XCTAssertEqual(
                tree.elements(identifiedAs: "materialsFolderChooseButton").count, isSetUp ? 1 : 0,
                "set up: \(isSetUp); the window holds:\n" + tree.described()
            )
        }
    }

    // MARK: - Helpers

    private var repositoryRoot: URL {
        return URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
    }

    private func contract(_ name: String) throws -> [String: Any] {
        let data: Data = try Data(contentsOf: repositoryRoot.appendingPathComponent("contracts/" + name))
        return try XCTUnwrap(try JSONSerialization.jsonObject(with: data) as? [String: Any])
    }

    private func makeFolder(_ name: String) throws -> URL {
        let folder: URL = root.appendingPathComponent(name, isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        return folder
    }

    /// The file exactly as the skill's example shows it.
    private func writeAsAnAssistant(_ path: String, for course: Course) throws {
        let file: URL = course.directoryURL.appendingPathComponent(".internal/handouts/handouts.json")
        try FileManager.default.createDirectory(at: file.deletingLastPathComponent(), withIntermediateDirectories: true)
        let text: String = "{\"folder\": \"\(path)\", \"teacherSaid\": \"in Documents\", \"recorded\": \"2026-10-31\"}"
        try Data(text.utf8).write(to: file)
    }

    private func remembered(_ course: Course) throws -> [String: Any] {
        let data: Data = try Data(contentsOf: MaterialsFolder.fileURL(courseDirectory: course.directoryURL))
        return try XCTUnwrap(try JSONSerialization.jsonObject(with: data) as? [String: Any])
    }

    private func show(_ course: Course) -> TableHost {
        return show(Page(course))
    }

    private func show(_ page: Page) -> TableHost {
        let view: PageView = PageView(page: page, session: CourseSettingsSession(), choice: DeployFolderChoice())
        let host: TableHost = TableHost(view, size: NSSize(width: 900, height: 400))
        host.window.title = "materials-\(UUID().uuidString)"
        host.pump()
        return host
    }

    private func problems(in host: TableHost) -> [String] {
        var sentences: [String] = []
        for element in AccessibilityTree(ofWindowTitled: host.window.title).elements(identifiedAs: "materialsFolderProblem") {
            sentences.append(element.value)
        }
        return sentences
    }

    private func trailNames(in host: TableHost) -> [String] {
        var names: [String] = []
        for element in AccessibilityTree(ofWindowTitled: host.window.title).elements(identifiedAs: "materialsFolderTrail") {
            names.append(contentsOf: element.names)
        }
        return names
    }

    private func says(_ words: String, in tree: AccessibilityTree) -> Bool {
        for element in tree.elements {
            if element.value == words || element.names.contains(words) {
                return true
            }
        }
        return false
    }

    /// A window comes to the front, as when the teacher is back from the
    /// assistant or the Finder. The system's own listeners raise an exception
    /// at a notice without a window.
    private func aWindowBecomesKey() {
        let window: NSWindow = NSWindow(
            contentRect: NSRect(x: -7000, y: -7000, width: 100, height: 100), styleMask: [.titled],
            backing: .buffered, defer: true
        )
        window.isReleasedWhenClosed = false
        NotificationCenter.default.post(name: NSWindow.didBecomeKeyNotification, object: window)
    }

    /// Each turn lets the app's own work run; ends as soon as it is so.
    private func wait(_ what: String, until isSo: () -> Bool) async throws {
        let end: Date = Date(timeIntervalSinceNow: 10)
        while !isSo() {
            if Date() > end {
                XCTFail("never: " + what)
                return
            }
            try await Task.sleep(for: .milliseconds(20))
        }
    }
}
