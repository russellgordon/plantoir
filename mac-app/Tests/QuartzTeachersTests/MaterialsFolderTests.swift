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

    /// Every place the file can name, and the default when it names none.
    func testEveryContractLocation() throws {
        let block: [String: Any] = try rowContract()
        let locations: [[String: Any]] = try XCTUnwrap(block["locations"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(locations.count, 6, "locations has shrunk")
        for testCase in locations {
            let code: String = try XCTUnwrap(testCase["course"] as? String)
            let why: String = try XCTUnwrap(testCase["why"] as? String)
            let courseDirectory: URL = root.appendingPathComponent(UUID().uuidString + "/courses/" + code)
            try write(recorded: testCase["recorded"] as? String, courseDirectory: courseDirectory)
            let location: MaterialsFolder.Location = MaterialsFolder.location(courseDirectory: courseDirectory)
            XCTAssertEqual(location.path, filled(testCase["folder"], courseDirectory: courseDirectory), why)
            let gone: MaterialsFolderRow = MaterialsFolderRow(
                location: location, trail: .questioned, hold: nil, course: code
            )
            XCTAssertEqual(gone.line != nil, testCase["isMissingWhenNotThere"] as? Bool, why)
        }
    }

    /// A folder in the working folder is written from there; any other whole.
    func testEveryContractRecord() throws {
        let block: [String: Any] = try rowContract()
        let records: [[String: Any]] = try XCTUnwrap(block["howARecordIsWritten"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(records.count, 4, "howARecordIsWritten has shrunk")
        let courseDirectory: URL = root.appendingPathComponent("courses/ICS3U")
        for testCase in records {
            XCTAssertEqual(
                MaterialsFolder.record(
                    forChosen: filled(testCase["chosen"], courseDirectory: courseDirectory),
                    courseDirectory: courseDirectory
                ),
                filled(testCase["recorded"], courseDirectory: courseDirectory),
                testCase["why"] as? String ?? ""
            )
        }
    }

    /// The name is one value: the contract's, which the app shows and the
    /// skill tells an assistant to use without asking.
    func testTheDefaultIsTheSameFolderInTheSkill() throws {
        let formats: [String: Any] = try contract("file-formats.json")
        let format: [String: Any] = try XCTUnwrap(formats["handoutsFolder"] as? [String: Any])
        let name: String = try XCTUnwrap(format["defaultFolder"] as? String)
        XCTAssertEqual(
            MaterialsFolder.defaultLocation(courseDirectory: root.appendingPathComponent("courses/MCV4U")),
            MaterialsFolder.Location(
                path: root.path + "/" + name.replacingOccurrences(of: "<CODE>", with: "MCV4U"), isRecorded: false
            )
        )
        let skill: String = PrintablePagesTests.foldingWhiteSpace(in: try handoutsSkill())
        XCTAssertTrue(
            skill.contains(
                "use the default without asking:** a folder named `" + name + "` in the working folder, beside `courses`"
            ),
            "the skill uses another default"
        )
    }

    /// Showing the row makes nothing: the folder comes with the first
    /// material.
    func testShowingTheDefaultMakesNoFolder() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let before: [String] = try FileManager.default.contentsOfDirectory(atPath: root.path).sorted()
        let host: TableHost = show(course)
        defer { host.close() }
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(host.window)
        try await wait("the default shows", until: {
            return trailNames(in: host) == ["Folder location: " + root.path + "/ICS3U Materials"]
        })
        aWindowBecomesKey()
        host.pump()
        XCTAssertEqual(problems(in: host), [], "a folder never made is not missing")
        XCTAssertEqual(try FileManager.default.contentsOfDirectory(atPath: root.path).sorted(), before)
        XCTAssertFalse(FileManager.default.fileExists(
            atPath: MaterialsFolder.fileURL(courseDirectory: course.directoryURL).path
        ))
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
        let skill: String = try handoutsSkill()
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

    /// The first folder chosen for a course: Undo goes back to the default.
    func testUndoOfTheFirstFolderGivesBackTheDefault() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        try await MaterialsFolder.choose("/new", for: course, on: CalendarDay.today())
        XCTAssertEqual(MaterialsFolder.location(courseDirectory: course.directoryURL).path, "/new")
        let root: URL = self.root
        XCTAssertEqual(
            UndoJournal(folderURL: listFolder).undoNewest(resolveRoot: { _ in root }), .undone(seq: 1)
        )
        XCTAssertEqual(
            MaterialsFolder.location(courseDirectory: course.directoryURL),
            MaterialsFolder.defaultLocation(courseDirectory: course.directoryURL)
        )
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
        let block: [String: Any] = try rowContract()
        let cases: [[String: Any]] = try XCTUnwrap(block["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 6, "cases has shrunk")
        let words: [String: Any] = try SharedRulesContractTests.section("courseSettingsWording")
        for testCase in cases {
            let why: String = try XCTUnwrap(testCase["why"] as? String)
            let courseDirectory: URL = root.appendingPathComponent(UUID().uuidString + "/courses/ICS3U")
            try write(recorded: testCase["recorded"] as? String, courseDirectory: courseDirectory)
            let location: MaterialsFolder.Location = MaterialsFolder.location(courseDirectory: courseDirectory)
            if testCase["isThere"] as? Bool == true {
                try FileManager.default.createDirectory(atPath: location.path, withIntermediateDirectories: true)
            }
            let isUsable: Bool = DeployFolderLooks.askTheDisk(path: location.path)
            let row: MaterialsFolderRow = MaterialsFolderRow(
                location: location, trail: DeployFolderRow(path: location.path, isUsable: isUsable).trail,
                hold: MaterialsInAZip.hold(ofCourseAt: courseDirectory), course: "ICS3U"
            )
            let key: String = try XCTUnwrap(testCase["says"] as? String)
            XCTAssertEqual(row.trail.rawValue, testCase["trail"] as? String, why)
            let expected: String = try XCTUnwrap(words[key] as? String).replacingOccurrences(of: "{CODE}", with: "ICS3U")
            XCTAssertEqual(row.line ?? CourseSettingsWording.materialsFolderCaption, expected, why)
        }
    }

    // MARK: - The chooser

    /// The courses folder, all in it, the working folder and what it is in are
    /// grey, however they are written; a folder beside the courses is not.
    func testTheCoursesFolderIsGrey() throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let courses: URL = course.directoryURL.deletingLastPathComponent()
        let beside: URL = root.appendingPathComponent("courses for next year", isDirectory: true)
        try FileManager.default.createDirectory(at: beside, withIntermediateDirectories: true)
        let rule: MaterialsFolderChooserRule = MaterialsFolderChooserRule(coursesFolder: courses, homeFolder: root)
        XCTAssertFalse(rule.panel(self, shouldEnable: courses))
        XCTAssertFalse(rule.panel(self, shouldEnable: course.directoryURL))
        XCTAssertTrue(rule.panel(self, shouldEnable: beside))
        let home: URL = root.deletingLastPathComponent()
        let wider: MaterialsFolderChooserRule = MaterialsFolderChooserRule(coursesFolder: courses, homeFolder: home)
        var holders: [URL] = [root, home]
        // Another way of writing the same place.
        let roundabout: URL = URL(fileURLWithPath: "/Volumes/Macintosh HD" + root.resolvingSymlinksInPath().path)
        if FileManager.default.fileExists(atPath: roundabout.path) {
            holders.append(roundabout)
        }
        for holder in holders {
            XCTAssertFalse(wider.panel(self, shouldEnable: holder), holder.path)
            XCTAssertThrowsError(try wider.panel(self, validate: holder)) { error in
                XCTAssertEqual(error.localizedDescription, CourseSettingsWording.materialsFolderHoldsTheCourses)
            }
        }
    }

    /// The website builder makes the PDFs and reaches the home folder only.
    func testAFolderOutsideTheHomeFolderIsGrey() throws {
        let home: URL = try makeFolder("teacher")
        let inside: URL = try makeFolder("teacher/Documents")
        let outside: URL = try makeFolder("teacher 2")
        let rule: MaterialsFolderChooserRule = MaterialsFolderChooserRule(
            coursesFolder: home.appendingPathComponent("Teaching/courses"), homeFolder: home
        )
        XCTAssertTrue(rule.panel(self, shouldEnable: inside))
        XCTAssertFalse(rule.panel(self, shouldEnable: outside))
        XCTAssertFalse(rule.panel(self, shouldEnable: root), "the folder the home folder is in")
        // Another way of writing the same place.
        let roundabout: URL = URL(fileURLWithPath: "/Volumes/Macintosh HD" + inside.resolvingSymlinksInPath().path)
        if FileManager.default.fileExists(atPath: roundabout.path) {
            XCTAssertTrue(rule.panel(self, shouldEnable: roundabout))
        }
    }

    /// The greying is the system's. If it is ever got round, a folder inside
    /// the courses is still refused, in the contract's words.
    func testAFolderInsideTheCoursesIsRefusedAsWell() throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let rule: MaterialsFolderChooserRule = MaterialsFolderChooserRule(
            coursesFolder: course.directoryURL.deletingLastPathComponent(), homeFolder: root
        )
        XCTAssertThrowsError(try rule.panel(self, validate: course.directoryURL)) { error in
            XCTAssertEqual(error.localizedDescription, CourseSettingsWording.materialsFolderInsideACourse)
        }
        XCTAssertNoThrow(try rule.panel(self, validate: try makeFolder("Handouts")))
    }

    /// Beside the folder in use; the working folder when that place is gone,
    /// inside the courses or outside the home folder.
    func testTheChooserStartsBesideTheFolderInUse() throws {
        let home: URL = try makeFolder("teacher")
        let workingFolder: URL = try makeFolder("teacher/Teaching")
        let documents: URL = try makeFolder("teacher/Documents")
        let media: URL = try makeFolder("teacher/Teaching/courses/ICS3U/Media")
        let server: URL = try makeFolder("server")
        let rule: MaterialsFolderChooserRule = MaterialsFolderChooserRule(
            coursesFolder: workingFolder.appendingPathComponent("courses"), homeFolder: home
        )
        let expected: [(folder: String, start: URL)] = [
            (workingFolder.path + "/ICS3U Materials", workingFolder),
            (documents.path + "/ICS3U Handouts", documents),
            (documents.path + "/gone/ICS3U Handouts", workingFolder),
            (media.path + "/Handouts", workingFolder),
            (server.path + "/Handouts", workingFolder),
        ]
        for (folder, start) in expected {
            XCTAssertEqual(rule.startingFolder(besideTheFolderAt: folder).path, start.path, folder)
        }
    }

    // MARK: - A change that is not made

    /// Tried once more; the alert only when that fails too.
    func testAFailureIsTriedOnceMore() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        for (failures, isSaid) in [(1, false), (2, true)] {
            let session: CourseSettingsSession = CourseSettingsSession()
            var tries: Int = 0
            await MaterialsFolderView.write(
                {
                    tries += 1
                    if tries <= failures {
                        throw JournaledStepError.couldNotRecordTheStep
                    }
                },
                for: course, session: session
            )
            XCTAssertEqual(tries, 2)
            XCTAssertEqual(session.couldNotBeSaved, isSaid, "\(failures) failures")
        }
    }

    /// Another change holds the list: its own sentence, once, and never the
    /// alert about free space. The sentence goes with the next change made.
    func testARefusalForAnotherChangeHasItsOwnWords() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let session: CourseSettingsSession = CourseSettingsSession()
        var tries: Int = 0
        await MaterialsFolderView.write(
            {
                tries += 1
                throw JournaledStepError.anotherChangeIsUnderWay
            },
            for: course, session: session
        )
        XCTAssertEqual(tries, 1)
        XCTAssertFalse(session.couldNotBeSaved)
        XCTAssertEqual(
            session.saveProblem,
            RefusedForAnotherChange.said(
                RefusedForAnotherChange.saveCourseSettings(course: "ICS3U", listIsBusy: false)
            )
        )
        XCTAssertFalse(session.canTryAgain, "nothing of this row waits to be written")
        await MaterialsFolderView.write({}, for: course, session: session)
        XCTAssertNil(session.saveProblem)
    }

    /// Stopped part way: offered to be put back.
    func testAChangeStoppedPartWayIsOfferedBack() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let session: CourseSettingsSession = CourseSettingsSession()
        await MaterialsFolderView.write(
            {
                throw JournaledStepError.couldNotFinish(seq: 4, fileName: "handouts.json")
            },
            for: course, session: session
        )
        XCTAssertEqual(
            session.putBackOffer, SettingPutBackOffer(seq: 4, setting: "course settings", valueBefore: nil)
        )
        XCTAssertFalse(session.couldNotBeSaved)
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
            return MaterialsFolder.location(courseDirectory: course.directoryURL).path == new.path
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
        XCTAssertEqual(MaterialsFolder.location(courseDirectory: course.directoryURL).path, "/old")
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

    /// What keeps the course from being copied is said in the row, and goes
    /// by itself once another folder is chosen (#1257, ruling 384).
    func testTheRowSaysWhyTheCourseCannotBeCopied() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        try writeAsAnAssistant("/Volumes/no-drive-1257/Handouts", for: course)
        let host: TableHost = show(course)
        defer { host.close() }
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(host.window)
        try await wait("the drive is said", until: {
            return problems(in: host) == [CourseSettingsWording.materialsFolderDriveAway(course: "ICS3U")]
        })
        try writeAsAnAssistant(root.path, for: course)
        aWindowBecomesKey()
        try await wait("the courses are said", until: {
            return problems(in: host) == [CourseSettingsWording.materialsFolderHasTheCourses(course: "ICS3U")]
        })
        try writeAsAnAssistant(try makeFolder("Handouts").path, for: course)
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
        XCTAssertEqual(trailNames(in: host), ["Folder location: " + root.path + "/ICS3U Materials"])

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

    /// A course with an edit not saved stays the same object after an Undo:
    /// the row is told by the window's model.
    func testTheRowFollowsAnUndoThatKeepsTheCourse() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let workspace: WorkspaceModel = WorkspaceModel()
        let view: some View = PageView(
            page: Page(course), session: CourseSettingsSession(), choice: DeployFolderChoice()
        ).environment(workspace)
        let host: TableHost = TableHost(view, size: NSSize(width: 900, height: 400))
        defer { host.close() }
        host.window.title = "materials-\(UUID().uuidString)"
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(host.window)
        try await wait("the default shows", until: { return !trailNames(in: host).isEmpty })
        try writeAsAnAssistant(root.path + "/before", for: course)
        workspace.undoResultsShown += 1
        try await wait("the Undo's result shows", until: {
            return trailNames(in: host) == ["Folder location: " + root.path + "/before"]
        })
    }

    /// Nothing can be chosen while the working folder's drive is away, or
    /// while something else changes the whole course.
    func testChooseIsGreyWhileNothingCanBeWritten() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        for isAway in [false, true] {
            let view: some View = Form {
                MaterialsFolderView(course: course, session: CourseSettingsSession(), folderIsAway: isAway)
            }.formStyle(.grouped)
            let host: TableHost = TableHost(view, size: NSSize(width: 900, height: 400))
            defer { host.close() }
            host.window.title = "materials-\(UUID().uuidString)"
            try AccessibilityInspector.skipUnlessTheWindowCanBeRead(host.window)
            var button: AccessibilityTree.Element? = nil
            try await wait("the button is drawn", until: {
                button = AccessibilityTree(ofWindowTitled: host.window.title)
                    .element(identifiedAs: "materialsFolderChooseButton")
                return button != nil
            })
            XCTAssertEqual(button?.enabled, isAway ? "0" : "1", "away: \(isAway)")
        }
    }

    /// The row is in the form exactly when the Planning tab is there.
    func testTheRowIsShownOnlyWithAnAssistantSetUp() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let without: OutsideAssistantPresence = OutsideAssistantPresence(copilotIsInstalled: false)
        XCTAssertFalse(MaterialsFolder.rowIsShown(for: course, presence: without))
        try write(recorded: "Paper", courseDirectory: course.directoryURL)
        XCTAssertTrue(MaterialsFolder.rowIsShown(for: course, presence: without), "the way out when its drive is gone")
        try FileManager.default.removeItem(at: MaterialsFolder.fileURL(courseDirectory: course.directoryURL))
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

    // MARK: - A course kept for reference

    /// Ruling 383: its page has the same row, by the same rule, and a folder
    /// chosen there is remembered though the course is locked; Undo and Redo
    /// work, and its pages stay locked.
    func testAReferenceCourseHasTheRowAndItWorks() async throws {
        let taught: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let config: URL = taught.directoryURL.appendingPathComponent("course_config.json")
        var values: [String: Any] = taught.configuration.values
        values["kept_for_reference"] = true
        try JSONSerialization.data(withJSONObject: values).write(to: config)
        let course: Course = Course(
            code: taught.code, directoryURL: taught.directoryURL, configuration: try CourseConfiguration(contentsOf: config)
        )
        XCTAssertTrue(course.isKeptForReference)
        let without: OutsideAssistantPresence = OutsideAssistantPresence()
        XCTAssertFalse(MaterialsFolder.rowIsShown(for: course, presence: without))
        XCTAssertTrue(
            MaterialsFolder.rowIsShown(for: course, presence: OutsideAssistantPresence(codexIsInstalled: true))
        )
        let gone: String = root.path + "/gone"
        try writeAsAnAssistant(gone, for: course)
        XCTAssertTrue(MaterialsFolder.rowIsShown(for: course, presence: without))
        let page: URL = course.directoryURL.appendingPathComponent("page.md")
        try Data("page".utf8).write(to: page)
        ReferenceLock.lock(courseDirectory: course.directoryURL)
        let record: URL = MaterialsFolder.fileURL(courseDirectory: course.directoryURL)
        defer { ReferenceLock.clearLock(at: course.directoryURL) }
        XCTAssertTrue(ReferenceLock.isLocked(page))
        XCTAssertFalse(ReferenceLock.isLocked(record))
        // As an earlier version left it.
        try FileManager.default.setAttributes([.immutable: true], ofItemAtPath: record.path)

        let summary: ReferenceCourseSummaryView = ReferenceCourseSummaryView(
            course: course, presence: without, setSchoolYear: {}
        )
        let host: TableHost = TableHost(summary, size: NSSize(width: 900, height: 600))
        defer { host.close() }
        let title: String = "materials-\(UUID().uuidString)"
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(host.window)
        try await wait("the row is on the reference course's page", until: {
            host.window.title = title
            return !AccessibilityTree(ofWindowTitled: title).elements(identifiedAs: "materialsFolderChooseButton").isEmpty
        })
        try await wait("its folder is found gone", until: {
            return problems(in: host) == [CourseSettingsWording.materialsFolderGone]
        })

        let new: URL = try makeFolder("new")
        try await MaterialsFolder.choose(new.path, for: course, on: CalendarDay.today())
        XCTAssertEqual(MaterialsFolder.location(courseDirectory: course.directoryURL).path, new.path)
        let working: URL = course.directoryURL.deletingLastPathComponent().deletingLastPathComponent()
        let list: UndoJournal = UndoJournal(folderURL: listFolder)
        let undone: UndoOutcome = await UndoLeaseTaking.move(
            .backward, in: list, resolveRoot: { _ in working }, places: UndoMemoryPlaces()
        )
        XCTAssertEqual(MaterialsFolder.location(courseDirectory: course.directoryURL).path, gone, "\(undone)")
        let redone: UndoOutcome = await UndoLeaseTaking.move(
            .forward, in: list, resolveRoot: { _ in working }, places: UndoMemoryPlaces()
        )
        XCTAssertEqual(MaterialsFolder.location(courseDirectory: course.directoryURL).path, new.path, "\(redone)")
        XCTAssertTrue(ReferenceLock.isLocked(page))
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

    private func rowContract() throws -> [String: Any] {
        let rules: [String: Any] = try XCTUnwrap(
            try contract("app-rules.json")["configurationRules"] as? [String: Any]
        )
        return try XCTUnwrap(rules["materialsFolderRow"] as? [String: Any])
    }

    /// A contract path with the two full paths it stands for.
    private func filled(_ written: Any?, courseDirectory: URL) -> String {
        let workingFolder: URL = courseDirectory.deletingLastPathComponent().deletingLastPathComponent()
        return (written as? String ?? "no path")
            .replacingOccurrences(of: "@WORKING_FOLDER@", with: workingFolder.path)
            .replacingOccurrences(of: "@NO_DRIVE@", with: "/Volumes/no-drive-1257")
            .replacingOccurrences(of: "@ELSEWHERE@", with: root.path + "-elsewhere")
    }

    /// The course's file with a contract's `recorded` in it; no file for nil.
    private func write(recorded: String?, courseDirectory: URL) throws {
        let file: URL = MaterialsFolder.fileURL(courseDirectory: courseDirectory)
        try FileManager.default.createDirectory(at: file.deletingLastPathComponent(), withIntermediateDirectories: true)
        if let recorded {
            let values: [String: String] = ["folder": filled(recorded, courseDirectory: courseDirectory)]
            try JSONSerialization.data(withJSONObject: values).write(to: file)
        }
    }

    private func handoutsSkill() throws -> String {
        return try String(
            contentsOf: repositoryRoot.appendingPathComponent(
                "support/agent_guidance/skills/plantoir-handouts/SKILL.md"
            ),
            encoding: .utf8
        )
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
