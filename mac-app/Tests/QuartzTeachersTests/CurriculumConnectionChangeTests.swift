import XCTest
@testable import QuartzTeachers

/// Course Settings' Curriculum connections changes a whole course or nothing
/// (#1070, rulings 93, 107 and 231): every page with a connection and the
/// setting are in the chosen form, or nothing has changed. Class pages and
/// pages that are not UTF-8 are left and do not count.
///
/// The cases are `contracts/shared-rules.json` →
/// `curriculumRules.connectionForms.courseChange`, on real files, through the
/// model the two buttons bind to. That a crash cannot split the change is
/// `ChangeOutsideUndoTests`.
@MainActor
final class CurriculumConnectionChangeTests: XCTestCase {

    // MARK: - Stored properties

    private var root: URL = URL(fileURLWithPath: NSTemporaryDirectory())
    private var previousTrail: ProblemReportStore = ActivityTrail.store

    /// Pages a test locked or shut, put right before their folder goes.
    private var pagesToPutRight: [URL] = []

    /// Another program's leases a case wrote, taken away before the next.
    private var leasesToEnd: [URL] = []

    /// Folders a test shut, opened again before their folder goes.
    private var foldersToOpen: [URL] = []

    /// Tries that do not make a test wait three seconds.
    private let brief: JournaledStep.Patience = JournaledStep.Patience(
        tryFor: .milliseconds(60), between: .milliseconds(10)
    )

    private static let listedPage: String = "Words.\n\n## Curriculum connection\n\n![[A1.1]]\n"
    private static let foldedPage: String = "Words.\n\n> [!INFO]- Curriculum connection\n>\n> ![[A1.1]]\n"

    // MARK: - Set up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        CourseActivity.reset()
        UndoLaunchRecovery.forgetForATest()
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("connection-change-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathExtension("trail"))
    }

    override func tearDown() async throws {
        UndoKillPoints.hook = nil
        UndoKillPoints.fileInUseAtSwap = nil
        UndoKillPoints.beforeTheRename = nil
        UndoKillPoints.putBackFailsAt = nil
        OutsideUndoLists.processSeam.value = nil
        CourseActivity.reset()
        UndoLaunchRecovery.forgetForATest()
        ActivityTrail.store = previousTrail
        putEveryPageRight()
        if let id = FolderIdentityFile.existingIdentifier(forWorkingFolder: root) {
            try? FileManager.default.removeItem(at: OutsideUndoLists.folderURL(forWorkingFolderID: id))
            try? FileManager.default.removeItem(at: UndoJournalLocation.folderURL(forWorkingFolderID: id))
        }
        try? FileManager.default.removeItem(at: root.appendingPathExtension("trail"))
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - Helpers

    private func courseChange() throws -> [String: Any] {
        let forms: [String: Any] = try WorkLeaseLivenessTests.sharedRules(["curriculumRules", "connectionForms"])
        return try XCTUnwrap(forms["courseChange"] as? [String: Any])
    }

    /// A course in the working folder with these pages, each its bytes.
    private func makeCourse(
        _ code: String = "TST1O", pages: [String: Data], setting: String? = nil, classFolders: [String] = ["All Classes"]
    ) throws -> Course {
        let directory: URL = root.appendingPathComponent("courses/" + code, isDirectory: true)
        try? FileManager.default.removeItem(at: directory)
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
        for (place, held) in pages {
            let page: URL = directory.appendingPathComponent(place)
            try FileManager.default.createDirectory(at: page.deletingLastPathComponent(), withIntermediateDirectories: true)
            try held.write(to: page)
        }
        var settings: [String: Any] = [
            "course_code": code, "course_name": "A course", "section_numbers": [1], "num_sections": 1,
            "per_section_folders": classFolders, "shared_folders": ["Concepts", "Tasks"],
        ]
        if let setting {
            settings["curriculum_connections"] = setting
        }
        let settingsFile: URL = directory.appendingPathComponent("course_config.json")
        try JSONSerialization.data(withJSONObject: settings, options: [.prettyPrinted, .sortedKeys]).write(to: settingsFile)
        _ = try FolderIdentityFile.identifier(forWorkingFolder: root)
        return Course(code: code, directoryURL: directory, configuration: try CourseConfiguration(contentsOf: settingsFile))
    }

    /// Two pages listed in full and one with no connection, in a course that
    /// has recorded nothing.
    private func aListedCourse() throws -> Course {
        let held: Data = Data(CurriculumConnectionChangeTests.listedPage.utf8)
        return try makeCourse(pages: [
            "Concepts/Loops.md": held, "Tasks/Testing.md": held, "Concepts/Plain.md": Data("Words.\n".utf8),
        ])
    }

    private func choice(for course: Course) -> CurriculumConnectionChoice {
        return CurriculumConnectionChoice(course: course, whenSettingsAreWritten: {
        })
    }

    /// Every file of the course, by its place.
    private func files(of course: Course) throws -> [String: Data] {
        var held: [String: Data] = [:]
        let walker: FileManager.DirectoryEnumerator = try XCTUnwrap(
            FileManager.default.enumerator(atPath: course.directoryURL.path)
        )
        while let place = walker.nextObject() as? String {
            let file: URL = course.directoryURL.appendingPathComponent(place)
            var isDirectory: ObjCBool = false
            if FileManager.default.fileExists(atPath: file.path, isDirectory: &isDirectory), !isDirectory.boolValue {
                held[place] = try Data(contentsOf: file)
            }
        }
        return held
    }

    /// The file itself, which a page written again is not.
    private func fileNumber(_ place: String, in course: Course) throws -> Int {
        let file: URL = course.directoryURL.appendingPathComponent(place)
        let attributes: [FileAttributeKey: Any] = try FileManager.default.attributesOfItem(atPath: file.path)
        return try XCTUnwrap(attributes[.systemFileNumber] as? Int)
    }

    private func setting(of course: Course) throws -> String? {
        let held: Data = try Data(contentsOf: course.configFileURL)
        let settings: [String: Any] = try XCTUnwrap(try JSONSerialization.jsonObject(with: held) as? [String: Any])
        return settings["curriculum_connections"] as? String
    }

    private func stop(_ place: String, in course: Course, because: String) throws {
        let page: URL = course.directoryURL.appendingPathComponent(place)
        pagesToPutRight.append(page)
        switch because {
        case "locked":
            try FileManager.default.setAttributes([.immutable: true], ofItemAtPath: page.path)
        case "readOnly":
            // What stops a save on a Mac: the page's own access list. Plain
            // permissions (0444) do not (`aPageLockedOrReadOnly.cases`).
            try RollOverLastStepTests.setMyOwnAccess(to: page, "deny:write,delete")
        case "cannotBeRead":
            try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: page.path)
        default:
            XCTFail("nothing here stops a page that is " + because)
        }
    }

    private func shut(_ folder: URL) throws {
        foldersToOpen.append(folder)
        try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: folder.path)
    }

    private func putEveryPageRight() {
        for folder in foldersToOpen {
            try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: folder.path)
        }
        foldersToOpen = []
        for page in pagesToPutRight {
            try? RollOverLastStepTests.putRight(page)
            let folder: URL = page.deletingLastPathComponent()
            for name in (try? FileManager.default.contentsOfDirectory(atPath: folder.path)) ?? [] {
                if isACopyKeptBeside(name) {
                    try? RollOverLastStepTests.putRight(folder.appendingPathComponent(name))
                }
            }
        }
        pagesToPutRight = []
    }

    /// The hidden copy the write itself takes beside a page. A page whose
    /// access list denies deleting gives it the same list, so it stays behind
    /// when the write is refused. That is the write's, whatever the change
    /// (`RollOverLastStepTests` asks for none only beside a locked page).
    private func isACopyKeptBeside(_ place: String) -> Bool {
        return place.contains(".plantoir-undo-")
    }

    private func press(_ form: CurriculumConnectionForm, _ choice: CurriculumConnectionChoice) async throws {
        try await JournaledStep.$patience.withValue(brief) {
            try await choice.choose(form)
        }
    }

    /// A lease of a course held by a program that is alive and not this one:
    /// what it holds, and where, so that a seam may write it.
    private func leaseOfAnotherProgram(kind: String, course: String) throws -> (url: URL, held: Data) {
        let pid: Int32 = getppid()
        guard case .found(let name, _, let started) = ProcessLiveness.askTheProcessTable(pid: pid) else {
            XCTFail("the process this one was started by is not to be seen")
            throw CocoaError(.fileNoSuchFile)
        }
        let directory: URL = WorkLeaseFiles.activityDirectory(
            coursesDirectory: root.appendingPathComponent("courses", isDirectory: true)
        )
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
        let moment: String = ProcessLiveness.leaseMomentText(Date(timeIntervalSinceNow: -60))
        return (
            url: directory.appendingPathComponent(WorkLeaseFiles.fileName(courseCode: course, kind: kind, pid: pid)),
            held: Data("\(pid)\n\(name)\n\(moment)\n\(started)\n".utf8)
        )
    }

    private func isOnThisPlatform(_ row: [String: Any]) -> Bool {
        let platform: String? = row["platform"] as? String
        return platform != "windows"
    }

    private func trailText() -> String {
        return ActivityTrail.store.activityText(includingPrompts: true)
    }

    // MARK: - Tests: the course

    /// Every `courseChange.cases` row of this platform, to the byte, with a
    /// page that is not written left as the very same file.
    func testEveryCourseChangeCase() async throws {
        let cases: [[String: Any]] = try XCTUnwrap(try courseChange()["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 14, "courseChange.cases has shrunk")
        var casesRun: Int = 0
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let stoppedBy: [String: Any]? = testCase["stoppedBy"] as? [String: Any]
            if let stoppedBy, !isOnThisPlatform(stoppedBy) {
                continue
            }
            casesRun += 1
            let notUTF8: [String] = testCase["notUTF8"] as? [String] ?? []
            var pages: [String: Data] = [:]
            for (place, text) in try XCTUnwrap(testCase["pages"] as? [String: String]) {
                if notUTF8.contains(place) {
                    pages[place] = try XCTUnwrap(text.data(using: .isoLatin1))
                } else {
                    pages[place] = Data(text.utf8)
                }
            }
            let course: Course = try makeCourse(
                pages: pages, setting: testCase["setting"] as? String,
                classFolders: try XCTUnwrap(testCase["classFolders"] as? [String])
            )
            var numbers: [String: Int] = [:]
            for place in pages.keys {
                numbers[place] = try fileNumber(place, in: course)
            }
            let before: [String: Data] = try files(of: course)
            if let folder = stoppedBy?["folder"] as? String {
                try shut(course.directoryURL.appendingPathComponent(folder, isDirectory: true))
            } else if let stoppedBy {
                try stop(
                    try XCTUnwrap(stoppedBy["path"] as? String), in: course,
                    because: try XCTUnwrap(stoppedBy["because"] as? String)
                )
            }
            let chosen: String = try XCTUnwrap(testCase["chosen"] as? String)
            let form: CurriculumConnectionForm = try XCTUnwrap(CurriculumConnectionForm(rawValue: chosen))
            let buttons: CurriculumConnectionChoice = choice(for: course)

            try await press(form, buttons)
            if let stoppedBy, stoppedBy["at"] as? String == "read" {
                // What could not be read is named by its own name alone.
                let place: String = try XCTUnwrap((stoppedBy["folder"] ?? stoppedBy["path"]) as? String)
                let named: String = URL(fileURLWithPath: place).deletingPathExtension().lastPathComponent
                XCTAssertEqual(
                    buttons.stopped?.paragraphs.last,
                    stoppedBy["folder"] == nil
                        ? SaveThatStopped.Wording.pageCouldNotBeRead(named)
                        : SaveThatStopped.Wording.folderCouldNotBeOpened(named),
                    name
                )
                // Read again below, which it could not be while it was shut.
                putEveryPageRight()
            }

            let written: [String: String] = try XCTUnwrap(testCase["written"] as? [String: String])
            var after: [String: Data] = try files(of: course)
            if stoppedBy?["because"] as? String == "readOnly" {
                // That one copy, the page's own bytes, and nothing else.
                var keptBeside: [String: Data] = [:]
                for (place, held) in after where isACopyKeptBeside(place) {
                    keptBeside[place] = held
                    after[place] = nil
                }
                XCTAssertEqual(keptBeside, [
                    "Tasks/.Testing Conductivity.md.plantoir-undo-1-apply-orig":
                        try XCTUnwrap(before["Tasks/Testing Conductivity.md"]),
                ], name)
            }
            var expected: [String: Data] = before
            for (place, text) in written {
                expected[place] = Data(text.utf8)
            }
            expected["course_config.json"] = after["course_config.json"]
            XCTAssertEqual(after, expected, name)
            for place in pages.keys where written[place] == nil {
                XCTAssertEqual(try fileNumber(place, in: course), numbers[place], "\(name): \(place) was written")
            }
            XCTAssertEqual(try setting(of: course), testCase["settingAfter"] as? String, name)
            XCTAssertEqual(buttons.chosen.rawValue, testCase["buttonAfter"] as? String, name)
            XCTAssertFalse(buttons.isGreyed, name)
            if stoppedBy == nil {
                XCTAssertNil(buttons.stopped, "\(name): something was said when it worked")
            } else {
                XCTAssertNotNil(buttons.stopped, "\(name): nothing was said")
                XCTAssertEqual(after["course_config.json"], before["course_config.json"], name)
            }
            putEveryPageRight()
        }
        XCTAssertGreaterThanOrEqual(casesRun, 12)
    }

    /// Folded and listed in full again, every page of the course is the same
    /// to the byte. (Never asked the other way about.)
    func testFoldedAndListedAgainEveryPageIsTheSameBytes() async throws {
        let rewrite: [String: Any] = try WorkLeaseLivenessTests.sharedRules(["curriculumRules", "connectionForms", "rewrite"])
        let cases: [[String: Any]] = try XCTUnwrap(rewrite["cases"] as? [[String: Any]])
        var pages: [String: Data] = [:]
        for (index, testCase) in cases.enumerated() {
            pages["Concepts/Page \(index).md"] = Data(try XCTUnwrap(testCase["listed"] as? String).utf8)
        }
        let course: Course = try makeCourse(pages: pages, setting: "listed")
        let before: [String: Data] = try files(of: course)
        let buttons: CurriculumConnectionChoice = choice(for: course)
        try await press(.folded, buttons)
        XCTAssertNotEqual(try files(of: course)["Concepts/Page 0.md"], before["Concepts/Page 0.md"])
        try await press(.listed, buttons)
        XCTAssertEqual(try files(of: course), before)
    }

    /// Through the disk, a page's byte-order mark and its Windows line ends
    /// are kept both ways: an ordinary reader drops the first.
    func testAByteOrderMarkAndWindowsLineEndsAreKeptOnTheDisk() async throws {
        let mark: Data = Data([0xEF, 0xBB, 0xBF])
        let listed: Data = Data(CurriculumConnectionChangeTests.listedPage.utf8)
        let folded: Data = Data(CurriculumConnectionChangeTests.foldedPage.utf8)
        let listedOnWindows: Data = Data(
            CurriculumConnectionChangeTests.listedPage.replacingOccurrences(of: "\n", with: "\r\n").utf8
        )
        let foldedOnWindows: Data = Data(
            CurriculumConnectionChangeTests.foldedPage.replacingOccurrences(of: "\n", with: "\r\n").utf8
        )
        let course: Course = try makeCourse(pages: [
            "Concepts/Marked.md": mark + listed, "Concepts/Windows.md": listedOnWindows,
        ], setting: "listed")
        let before: [String: Data] = try files(of: course)
        let buttons: CurriculumConnectionChoice = choice(for: course)
        try await press(.folded, buttons)
        XCTAssertEqual(try files(of: course)["Concepts/Marked.md"], mark + folded)
        XCTAssertEqual(try files(of: course)["Concepts/Windows.md"], foldedOnWindows)
        try await press(.listed, buttons)
        XCTAssertEqual(try files(of: course), before)
    }

    /// The pages and the setting are ONE change: killed with every page
    /// written and the setting not, the next opening puts every page back.
    func testKilledBetweenTheLastPageAndTheSettingItIsPutBack() async throws {
        let course: Course = try aListedCourse()
        let before: [String: Data] = try files(of: course)
        OutsideUndoLists.processSeam.value = UndoContractReplay.goneProcess
        UndoKillPoints.hook = { (reached: UndoKillPoint) -> Bool in
            return reached == .beforeSwap(2)
        }
        do {
            try await press(.folded, choice(for: course))
            XCTFail("the kill was never reached")
        } catch JournaledStepError.stoppedByATest {
        }
        OutsideUndoLists.processSeam.value = nil
        UndoKillPoints.hook = nil
        for place in ["Concepts/Loops.md", "Tasks/Testing.md"] {
            XCTAssertEqual(
                try files(of: course)[place], Data(CurriculumConnectionChangeTests.foldedPage.utf8),
                "\(place) was not written yet, so this proves nothing"
            )
        }
        XCTAssertNil(try setting(of: course), "the setting was written already, so this proves nothing")
        await UndoLaunchRecovery.recoveryAReadingWaitsFor(workingFolderAt: root, opening: true)?.value
        XCTAssertEqual(try files(of: course), before)
    }

    /// The other settings, and an edit of one not yet saved, are kept.
    func testNoOtherSettingIsTouched() async throws {
        let course: Course = try aListedCourse()
        course.configuration.courseName = "A name still being typed"
        try await press(.folded, choice(for: course))
        XCTAssertEqual(course.configuration.courseName, "A name still being typed")
        let saved: CourseConfiguration = try CourseConfiguration(contentsOf: course.configFileURL)
        XCTAssertEqual(saved.courseName, "A course")
        XCTAssertEqual(saved.curriculumConnections, .folded)
        XCTAssertTrue(trailText().contains(
            "saved the settings for TST1O; changed: curriculum_connections to folded, with 2 pages rewritten"
        ), trailText())
    }

    /// A class page is passed over before it is read, so one that cannot be
    /// read stops nothing; and which folders hold them is read from the
    /// file, not from an edit nobody has saved.
    func testAClassPageThatCannotBeReadStopsNothing() async throws {
        let held: Data = Data(CurriculumConnectionChangeTests.listedPage.utf8)
        let classPage: String = "section1/All Classes/Unit 1, Day 1.md"
        let course: Course = try makeCourse(pages: [classPage: held, "Tasks/Testing.md": held])
        course.configuration.perSectionFolders = ["Lessons"]
        try stop(classPage, in: course, because: "cannotBeRead")
        let buttons: CurriculumConnectionChoice = choice(for: course)
        try await press(.folded, buttons)
        putEveryPageRight()
        XCTAssertNil(buttons.stopped)
        XCTAssertEqual(try files(of: course)[classPage], held)
        XCTAssertEqual(try files(of: course)["Tasks/Testing.md"], Data(CurriculumConnectionChangeTests.foldedPage.utf8))
        XCTAssertTrue(trailText().contains("to folded, with 1 page rewritten"), trailText())
    }

    // MARK: - Tests: when it could not be made

    /// Every `courseChange.message.cases` row of this platform, as the alert
    /// says it.
    func testEveryMessageCase() async throws {
        let message: [String: Any] = try XCTUnwrap(try courseChange()["message"] as? [String: Any])
        let buttonNames: [String] = try XCTUnwrap(message["buttons"] as? [String])
        let cases: [[String: Any]] = try XCTUnwrap(message["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 9, "courseChange.message.cases has shrunk")
        var casesRun: Int = 0
        for testCase in cases where isOnThisPlatform(testCase) {
            casesRun += 1
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let because: String = try XCTUnwrap(testCase["because"] as? String)
            let chosen: String = try XCTUnwrap(testCase["chosen"] as? String)
            let form: CurriculumConnectionForm = try XCTUnwrap(CurriculumConnectionForm(rawValue: chosen))
            let page: String = "Tasks/" + (testCase["page"] as? String ?? "Any") + ".md"
            let isFolding: Bool = form == .folded
            let held: String = isFolding ? CurriculumConnectionChangeTests.listedPage : CurriculumConnectionChangeTests.foldedPage
            let course: Course = try makeCourse(pages: [page: Data(held.utf8)], setting: isFolding ? "listed" : "folded")

            var said: StoppedChange?
            if because == "cannotBeOpened" {
                let folder: String = try XCTUnwrap(testCase["folder"] as? String)
                let place: URL = course.directoryURL.appendingPathComponent("Tasks/" + folder, isDirectory: true)
                try FileManager.default.createDirectory(at: place, withIntermediateDirectories: true)
                try shut(place)
                let buttons: CurriculumConnectionChoice = choice(for: course)
                try await press(form, buttons)
                said = buttons.stopped
                putEveryPageRight()
            } else if ["locked", "readOnly", "cannotBeRead"].contains(because) {
                // The real page, through the buttons.
                try stop(page, in: course, because: because)
                let buttons: CurriculumConnectionChoice = choice(for: course)
                try await press(form, buttons)
                said = buttons.stopped
                putEveryPageRight()
            } else {
                let path: String = "courses/TST1O/" + page
                let refusal: UndoRefusal = .couldNotWrite(path: path, diskIsFull: because == "diskIsFull")
                let stopped: SaveThatStopped? = SaveThatStopped.from(
                    JournaledStepError.refused(refusal, fileName: page), change: .curriculumConnections(form),
                    course: course.displayCode, workingFolder: root
                )
                said = StoppedChange(try XCTUnwrap(stopped, name))
            }
            let alert: StoppedChange = try XCTUnwrap(said, name)
            XCTAssertEqual(alert.title, testCase["title"] as? String, name)
            var expected: [String] = []
            for part in try XCTUnwrap(testCase["under"] as? [Any]) {
                if let row = part as? [String] {
                    expected.append(row.joined(separator: ": "))
                } else {
                    expected.append(try XCTUnwrap(part as? String))
                }
            }
            XCTAssertEqual(alert.paragraphs, expected, name)
            XCTAssertEqual([alert.leaveButton, alert.tryAgainButton], buttonNames, name)
        }
        XCTAssertEqual(casesRun, 7)
        XCTAssertTrue(trailText().contains(
            "could not save the settings for TST1O (curriculum_connections to folded) — "
        ), trailText())
        XCTAssertFalse(trailText().contains("Testing Conductivity"), "the trail names a teacher's page")
    }

    /// What is said of a page or a folder that could not be read is the
    /// contract's.
    func testTheWordsForWhatCannotBeReadAreTheContracts() throws {
        let message: [String: Any] = try XCTUnwrap(try courseChange()["message"] as? [String: Any])
        let wording: [String: String] = try XCTUnwrap(message["wording"] as? [String: String])
        XCTAssertEqual(wording, [
            "pageCouldNotBeRead": SaveThatStopped.Wording.pageCouldNotBeRead("{page}"),
            "folderCouldNotBeOpened": SaveThatStopped.Wording.folderCouldNotBeOpened("{folder}"),
        ])
    }

    /// The two titles are the contract's, by form.
    func testTheTitlesAreTheContracts() throws {
        let message: [String: Any] = try XCTUnwrap(try courseChange()["message"] as? [String: Any])
        let titles: [String: String] = try XCTUnwrap(message["titles"] as? [String: String])
        XCTAssertEqual(titles.count, CurriculumConnectionForm.allCases.count)
        for form in CurriculumConnectionForm.allCases {
            XCTAssertEqual(SaveThatStopped.Change.curriculumConnections(form).title(noun: .class), titles[form.rawValue])
        }
    }

    /// Another change began first: Course Settings' own sentence and "Wait a
    /// moment", in place of the title and "Nothing was changed."
    func testAnotherChangeUnderWayIsSaidAsForAnyCourseSetting() async throws {
        let course: Course = try aListedCourse()
        let before: [String: Data] = try files(of: course)
        let buttons: CurriculumConnectionChoice = choice(for: course)
        XCTAssertFalse(buttons.isGreyed)
        let rename: CourseActivity.UnitWordRenameClaim = try XCTUnwrap(
            CourseActivity.beginUnitWordRename(folderPath: course.workingFolderPath, courseCode: course.code)
        )
        XCTAssertTrue(buttons.isGreyed, "the buttons are not greyed beside another change")
        try await press(.folded, buttons)
        CourseActivity.endUnitWordRename(rename)

        let alert: StoppedChange = try XCTUnwrap(buttons.stopped)
        XCTAssertEqual(alert.title, RefusedForAnotherChange.saveCourseSettings(course: "TST1O", listIsBusy: false))
        XCTAssertEqual(alert.paragraphs, [RefusedForAnotherChange.waitAMoment])
        XCTAssertEqual(try files(of: course), before)
        XCTAssertEqual(buttons.chosen, .listed)
        XCTAssertFalse(buttons.isGreyed)

        // Cancel closes it; Try Again makes the whole change.
        buttons.leave()
        XCTAssertNil(buttons.stopped)
        try await buttons.tryAgain()
        XCTAssertNil(buttons.stopped)
        XCTAssertEqual(buttons.chosen, .folded)
        XCTAssertEqual(try setting(of: course), "folded")
    }

    /// Another program lets go of a page a moment later: the change is made,
    /// and nothing is said.
    func testAPageLetGoInAMomentIsTriedAgainWithNothingSaid() async throws {
        let course: Course = try aListedCourse()
        let refusals: LockedValue<Int> = LockedValue(0)
        UndoKillPoints.fileInUseAtSwap = { (index: Int) -> Bool in
            if index == 1 && refusals.value < 2 {
                refusals.value += 1
                return true
            }
            return false
        }
        let buttons: CurriculumConnectionChoice = choice(for: course)
        try await buttons.choose(.folded)
        XCTAssertEqual(refusals.value, 2)
        XCTAssertNil(buttons.stopped)
        XCTAssertEqual(try setting(of: course), "folded")
        for place in ["Concepts/Loops.md", "Tasks/Testing.md"] {
            XCTAssertEqual(try files(of: course)[place], Data(CurriculumConnectionChangeTests.foldedPage.utf8), place)
        }
    }

    /// A page that is there and cannot be read stops the change: it is not
    /// passed over. Try Again reads every page again.
    func testAPageThatCannotBeReadStopsTheChange() async throws {
        let course: Course = try aListedCourse()
        let before: [String: Data] = try files(of: course)
        try stop("Tasks/Testing.md", in: course, because: "cannotBeRead")
        let buttons: CurriculumConnectionChoice = choice(for: course)
        try await press(.folded, buttons)
        XCTAssertEqual(
            buttons.stopped?.paragraphs,
            [SaveThatStopped.Wording.nothingChanged, SaveThatStopped.Wording.pageCouldNotBeRead("Testing")]
        )
        putEveryPageRight()
        XCTAssertEqual(try files(of: course), before)
        XCTAssertEqual(buttons.chosen, .listed)
        XCTAssertFalse(buttons.isGreyed)
        XCTAssertFalse(trailText().contains("Testing"), "the trail names a teacher's page")
        try await buttons.tryAgain()
        XCTAssertNil(buttons.stopped)
        XCTAssertEqual(buttons.chosen, .folded)
        XCTAssertEqual(try setting(of: course), "folded")
    }

    /// A folder inside a folder that cannot be opened stops the change, is
    /// named by its own place, and is never named on the trail. A folder the
    /// change does not walk, and a hidden one, stop nothing.
    func testAFolderThatCannotBeOpenedStopsTheChange() async throws {
        let held: Data = Data(CurriculumConnectionChangeTests.listedPage.utf8)
        let course: Course = try makeCourse(pages: [
            "Concepts/Loops.md": held, "Tasks/Labs/Testing.md": held,
            "node_modules/Notes.md": held, ".private/Notes.md": held,
        ])
        let before: [String: Data] = try files(of: course)
        for folder in ["node_modules", ".private"] {
            try shut(course.directoryURL.appendingPathComponent(folder, isDirectory: true))
        }
        let buttons: CurriculumConnectionChoice = choice(for: course)
        let labs: URL = course.directoryURL.appendingPathComponent("Tasks/Labs", isDirectory: true)
        try shut(labs)
        try await press(.folded, buttons)
        XCTAssertEqual(
            buttons.stopped?.paragraphs,
            [SaveThatStopped.Wording.nothingChanged, SaveThatStopped.Wording.folderCouldNotBeOpened("Labs")]
        )
        XCTAssertEqual(buttons.chosen, .listed)
        XCTAssertNil(try setting(of: course))
        XCTAssertFalse(trailText().contains("Labs"), "the trail names a teacher's folder")
        let id: String = try XCTUnwrap(FolderIdentityFile.existingIdentifier(forWorkingFolder: root))
        XCTAssertEqual(OutsideUndoLists.lists(forWorkingFolderID: id).count, 0, "something is left on the list")
        // A folder's rename still passes over it.
        XCTAssertEqual(SpecialFolderRenamer.markdownPages(in: course.directoryURL).count, 1)

        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: labs.path)
        try await JournaledStep.$patience.withValue(brief) {
            try await buttons.tryAgain()
        }
        putEveryPageRight()
        var expected: [String: Data] = before
        for place in ["Concepts/Loops.md", "Tasks/Labs/Testing.md"] {
            expected[place] = Data(CurriculumConnectionChangeTests.foldedPage.utf8)
        }
        let after: [String: Data] = try files(of: course)
        expected["course_config.json"] = after["course_config.json"]
        XCTAssertEqual(after, expected)
        XCTAssertEqual(try setting(of: course), "folded")
    }

    /// The folder named is the one that could not be opened, or the one an
    /// entry nothing can be told of is in; one that is gone stops nothing.
    func testWhichFolderIsNamed() throws {
        let course: Course = try aListedCourse()
        let folder: URL = course.directoryURL.appendingPathComponent("Tasks", isDirectory: true)
        let page: URL = folder.appendingPathComponent("Testing.md")
        let refused: CocoaError = CocoaError(.fileReadNoPermission)
        XCTAssertEqual(CurriculumConnectionChange.folderNotRead(at: folder, error: refused)?.path, folder.path)
        XCTAssertEqual(CurriculumConnectionChange.folderNotRead(at: page, error: refused)?.path, folder.path)
        for code in [CocoaError.Code.fileReadNoSuchFile, .fileNoSuchFile] {
            XCTAssertNil(CurriculumConnectionChange.folderNotRead(at: folder, error: CocoaError(code)))
        }
    }

    /// A folder that can be opened a moment later, or a page that can be read
    /// then, once it has come down from another computer: the change is made,
    /// and nothing is said.
    func testAFolderOpenedInAMomentIsTriedAgainWithNothingSaid() async throws {
        try await assertMadeWhenItOpens("Tasks", isAFolder: true)
    }

    func testAPageReadInAMomentIsTriedAgainWithNothingSaid() async throws {
        try await assertMadeWhenItOpens("Tasks/Testing.md", isAFolder: false)
    }

    private func assertMadeWhenItOpens(_ place: String, isAFolder: Bool) async throws {
        let course: Course = try aListedCourse()
        let shutPlace: URL = course.directoryURL.appendingPathComponent(place, isDirectory: isAFolder)
        if isAFolder {
            try shut(shutPlace)
        } else {
            try stop(place, in: course, because: "cannotBeRead")
        }
        let permissions: Int = isAFolder ? 0o755 : 0o644
        let opening: Task<Void, any Error> = Task {
            // The moment itself, inside the few seconds the change tries for.
            try await Task.sleep(for: .milliseconds(200))
            try FileManager.default.setAttributes([.posixPermissions: permissions], ofItemAtPath: shutPlace.path)
        }
        let buttons: CurriculumConnectionChoice = choice(for: course)
        try await buttons.choose(.folded)
        try await opening.value
        XCTAssertNil(buttons.stopped)
        XCTAssertEqual(try setting(of: course), "folded")
        XCTAssertEqual(try files(of: course)["Tasks/Testing.md"], Data(CurriculumConnectionChangeTests.foldedPage.utf8))
    }

    /// An earlier change a crash left part way, which cannot be put back
    /// yet: thrown with the place in the way, and Try Again puts it back and
    /// makes the change once the way is clear.
    func testAnEarlierChangeThatCannotBePutBackIsThrownWithItsPlace() async throws {
        let course: Course = try aListedCourse()
        OutsideUndoLists.processSeam.value = UndoContractReplay.goneProcess
        UndoKillPoints.hook = { (reached: UndoKillPoint) -> Bool in
            return reached == .beforeSwap(2)
        }
        let buttons: CurriculumConnectionChoice = choice(for: course)
        do {
            try await press(.folded, buttons)
            XCTFail("the kill was never reached")
        } catch JournaledStepError.stoppedByATest {
        }
        OutsideUndoLists.processSeam.value = nil
        UndoKillPoints.hook = nil
        for place in ["Concepts/Loops.md", "Tasks/Testing.md"] {
            try stop(place, in: course, because: "locked")
        }
        do {
            try await press(.folded, buttons)
            XCTFail("the change went past one that is still part way")
        } catch ChangeOutsideUndoProblem.couldNotBePutBack(let stoppedBy) {
            XCTAssertEqual(stoppedBy.pathExtension, "md", stoppedBy.path)
        }
        XCTAssertNil(buttons.stopped)
        putEveryPageRight()
        try await JournaledStep.$patience.withValue(brief) {
            try await buttons.tryAgain()
        }
        XCTAssertEqual(try setting(of: course), "folded")
        for place in ["Concepts/Loops.md", "Tasks/Testing.md"] {
            XCTAssertEqual(try files(of: course)[place], Data(CurriculumConnectionChangeTests.foldedPage.utf8), place)
        }
    }

    /// Another program saved a page as the change went in, and the page could
    /// not be put back: that is told, and no later try passes over it. MUST
    /// FAIL when every part-way stop is tried again: the change then goes in
    /// with the other program's version set aside and nothing said.
    func testAnotherProgramsVersionStopsTheChangeAndIsNotPassedOver() async throws {
        let course: Course = try aListedCourse()
        UndoUITestSeam.installIfAsked(arguments: [RealHome.stateDirectoryFlag, "/x", UndoUITestSeam.flag, "Testing.md"])
        let buttons: CurriculumConnectionChoice = choice(for: course)
        do {
            try await press(.folded, buttons)
            XCTFail("another program's version was passed over with nothing said")
        } catch JournaledStepError.leftPartWay {
        }
        XCTAssertNil(buttons.stopped)
        XCTAssertNil(try setting(of: course))
        XCTAssertEqual(buttons.chosen, .listed)
        var versionsKept: Int = 0
        for (_, held) in try files(of: course)
        where String(decoding: held, as: UTF8.self).contains("Edited in Obsidian as the change went in.") {
            versionsKept += 1
        }
        XCTAssertEqual(versionsKept, 1, "the other program's version is not kept")
        XCTAssertTrue(trailText().contains("(curriculum_connections to folded) — stopped part way"), trailText())
    }

    /// The first try is left part way, and a preview in another program
    /// begins before the second: the half-changed course is what is told,
    /// never "another change". MUST FAIL when the first stop is forgotten.
    func testAChangeThatBeginsBetweenTwoTriesDoesNotHideTheStop() async throws {
        let course: Course = try aListedCourse()
        let lease: (url: URL, held: Data) = try leaseOfAnotherProgram(kind: "preview", course: "TST1O")
        let leaseURL: URL = lease.url
        let leaseHeld: Data = lease.held
        let hasStopped: LockedValue<Bool> = LockedValue(false)
        UndoKillPoints.fileInUseAtSwap = { (index: Int) -> Bool in
            if index == 1 && !hasStopped.value {
                hasStopped.value = true
                try? leaseHeld.write(to: leaseURL)
            }
            return hasStopped.value
        }
        UndoKillPoints.putBackFailsAt = { (index: Int) -> Bool in
            return index == 0
        }
        let buttons: CurriculumConnectionChoice = choice(for: course)
        do {
            try await press(.folded, buttons)
            XCTFail("the half-changed course was not told: \(buttons.stopped?.title ?? "nothing said")")
        } catch JournaledStepError.leftPartWay {
        }
        XCTAssertTrue(FileManager.default.fileExists(atPath: leaseURL.path), "no preview began, so this proves nothing")
        XCTAssertNil(buttons.stopped)
        XCTAssertNil(try setting(of: course))

        // The way clear, Try Again puts it back and makes the change.
        UndoKillPoints.fileInUseAtSwap = nil
        UndoKillPoints.putBackFailsAt = nil
        try FileManager.default.removeItem(at: leaseURL)
        try await buttons.tryAgain()
        XCTAssertEqual(try setting(of: course), "folded")
        for place in ["Concepts/Loops.md", "Tasks/Testing.md"] {
            XCTAssertEqual(try files(of: course)[place], Data(CurriculumConnectionChangeTests.foldedPage.utf8), place)
        }
    }

    // MARK: - Tests: the buttons

    /// Another program's preview or deploy of this course greys the buttons,
    /// and they are drawn again when it begins and when it ends.
    func testAnotherProgramsPreviewOrDeployGreysTheButtons() async throws {
        let course: Course = try aListedCourse()
        let watchers: LeaseWatchers = LeaseWatchers()
        watchers.follow([root])
        defer {
            watchers.follow([])
        }
        let watcher: LeaseWatcher = try XCTUnwrap(watchers.watcher(forFolder: root))
        let buttons: CurriculumConnectionChoice = CurriculumConnectionChoice(
            course: course, leaseWatchers: watchers, whenSettingsAreWritten: {
            }
        )
        let another: (url: URL, held: Data) = try leaseOfAnotherProgram(kind: "preview", course: "TST2O")
        try another.held.write(to: another.url)
        watcher.reread()
        XCTAssertFalse(buttons.isGreyed, "greyed for another course")

        for kind in ["preview", "build", "publish"] {
            let lease: (url: URL, held: Data) = try leaseOfAnotherProgram(kind: kind, course: "TST1O")
            let isDrawnAgain: XCTestExpectation = XCTestExpectation(description: "drawn again: " + kind)
            withObservationTracking {
                XCTAssertFalse(buttons.isGreyed, kind)
            } onChange: {
                isDrawnAgain.fulfill()
            }
            try lease.held.write(to: lease.url)
            watcher.reread()
            await fulfillment(of: [isDrawnAgain], timeout: 5)
            XCTAssertTrue(buttons.isGreyed, "not greyed beside another program's " + kind)
            try FileManager.default.removeItem(at: lease.url)
            watcher.reread()
            XCTAssertFalse(buttons.isGreyed, kind + ", ended")
        }
    }

    private func whyGreyed() throws -> [String: Any] {
        let forms: [String: Any] = try WorkLeaseLivenessTests.sharedRules(["curriculumRules", "connectionForms"])
        let settings: [String: Any] = try XCTUnwrap(forms["courseSettings"] as? [String: Any])
        return try XCTUnwrap(settings["whyGreyed"] as? [String: Any])
    }

    /// Puts one of `whyGreyed.cases`' things in the way, in this copy of
    /// Plantoir.
    private func put(_ thing: String, inTheWayOf course: Course) throws {
        let folder: String = course.workingFolderPath
        switch thing {
        case "preview":
            _ = try PreviewLeases.lease(folderPath: folder, courseCode: course.code, sectionNumber: 1)
        case "deploy":
            CourseActivity.beginPublish(folderPath: folder, courseCode: course.code, sectionNumber: 1)
        case "copy":
            CourseActivity.beginCopy(folderPath: folder, courseCode: course.code)
        case "renameUnitWord":
            _ = try XCTUnwrap(CourseActivity.beginUnitWordRename(folderPath: folder, courseCode: course.code))
        case "renameFolder":
            _ = try XCTUnwrap(CourseActivity.beginFolderRename(folderPath: folder, courseCode: course.code))
        case "renameCourse":
            _ = try XCTUnwrap(CourseActivity.beginCourseRename(folderPath: folder, from: course.code, to: "TST9O"))
        case "restoreCourse":
            CourseActivity.beginRestore(folderPath: folder, courseCode: course.code)
        case "thisChange":
            // Made in another window.
            _ = try XCTUnwrap(CourseActivity.beginChangeOutsideUndo(folderPath: folder, courseCode: course.code))
        case "undo":
            CourseActivity.beginUndoMove(UndoStepLease(
                folderPath: FolderIdentity.canonicalPath(folder), courseCode: course.code, section: nil
            ))
        case "keptForReference":
            course.configuration.keptForReference = true
        case "anotherProgram":
            let lease: (url: URL, held: Data) = try leaseOfAnotherProgram(kind: "build", course: course.code)
            try lease.held.write(to: lease.url)
            leasesToEnd.append(lease.url)
        default:
            XCTFail("nothing here puts this in the way: " + thing)
        }
    }

    /// Every `courseSettings.whyGreyed.cases` row of this platform: the one
    /// line, and that the buttons are greyed exactly when something is in the
    /// way.
    func testEveryReasonTheButtonsAreGreyed() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try whyGreyed()["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 17, "courseSettings.whyGreyed.cases has shrunk")
        let watchers: LeaseWatchers = LeaseWatchers()
        watchers.follow([root])
        defer {
            watchers.follow([])
        }
        let watcher: LeaseWatcher = try XCTUnwrap(watchers.watcher(forFolder: root))
        for testCase in cases where isOnThisPlatform(testCase) {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let inTheWay: [String] = try XCTUnwrap(testCase["inTheWay"] as? [String])
            CourseActivity.reset()
            PreviewLeases.reset()
            defer {
                CourseActivity.reset()
                PreviewLeases.reset()
            }
            let course: Course = try aListedCourse()
            let buttons: CurriculumConnectionChoice = CurriculumConnectionChoice(
                course: course, leaseWatchers: watchers, whenSettingsAreWritten: {
                }
            )
            for thing in inTheWay {
                try put(thing, inTheWayOf: course)
            }
            watcher.reread()
            XCTAssertEqual(buttons.whyGreyed, testCase["line"] as? String, name)
            XCTAssertEqual(buttons.isGreyed, !inTheWay.isEmpty, name)
            for lease in leasesToEnd {
                try FileManager.default.removeItem(at: lease)
            }
            leasesToEnd = []
            watcher.reread()
        }
    }

    /// A preview, a deploy or a copy is said whichever program makes it, a
    /// copy greys the buttons too, and another program's build alone is
    /// said as its work (ruling 240.2). One made here and one made elsewhere are both.
    func testAnotherProgramsWorkIsSaidInTheSameWords() throws {
        let course: Course = try aListedCourse()
        let watchers: LeaseWatchers = LeaseWatchers()
        watchers.follow([root])
        defer {
            watchers.follow([])
            CourseActivity.reset()
        }
        let watcher: LeaseWatcher = try XCTUnwrap(watchers.watcher(forFolder: root))
        let buttons: CurriculumConnectionChoice = CurriculumConnectionChoice(
            course: course, leaseWatchers: watchers, whenSettingsAreWritten: {
            }
        )
        let lines: [String: String] = [
            "preview": CourseActivity.availableOncePreviewCompleted,
            "publish": CourseActivity.availableOnceDeployCompleted,
            "copy": CourseActivity.availableOnceTheCopyIsSaved,
            "build": CourseActivity.availableOnceAnotherProgramHasFinished,
        ]
        for (kind, line) in lines {
            let lease: (url: URL, held: Data) = try leaseOfAnotherProgram(kind: kind, course: "TST1O")
            try lease.held.write(to: lease.url)
            watcher.reread()
            XCTAssertTrue(buttons.isGreyed, kind)
            XCTAssertEqual(buttons.whyGreyed, line, kind)
            if kind == "preview" {
                CourseActivity.beginPublish(folderPath: course.workingFolderPath, courseCode: course.code, sectionNumber: 1)
                XCTAssertEqual(buttons.whyGreyed, CourseActivity.availableOncePreviewAndDeployCompleted)
                CourseActivity.reset()
            }
            try FileManager.default.removeItem(at: lease.url)
            watcher.reread()
            XCTAssertFalse(buttons.isGreyed, kind + ", ended")
            XCTAssertNil(buttons.whyGreyed, kind + ", ended")
        }
    }

    /// A setting still on its way to the file is written first, and the
    /// buttons are greyed from the press, with no line.
    func testTheChangeWaitsForSettingsStillBeingWritten() async throws {
        let course: Course = try aListedCourse()
        let page: URL = course.directoryURL.appendingPathComponent("Tasks/Testing.md")
        var hadNotBegun: Bool = false
        var wasGreyed: Bool = false
        var shown: CurriculumConnectionForm?
        var line: String?
        var buttons: CurriculumConnectionChoice?
        let made: CurriculumConnectionChoice = CurriculumConnectionChoice(course: course, whenSettingsAreWritten: {
            hadNotBegun = (try? Data(contentsOf: page)) == Data(CurriculumConnectionChangeTests.listedPage.utf8)
                && !CourseActivity.courseIsChangingOutsideUndo(folderPath: course.workingFolderPath, courseCode: course.code)
            wasGreyed = buttons?.isGreyed ?? false
            line = buttons?.whyGreyed
            shown = buttons?.chosen
        })
        buttons = made
        try await press(.folded, made)
        XCTAssertTrue(hadNotBegun, "the change had begun before the settings were written")
        XCTAssertTrue(wasGreyed)
        XCTAssertEqual(shown, .folded)
        XCTAssertNil(line, "a line for this change itself")
        XCTAssertFalse(made.isGreyed)
    }

    // MARK: - Tests: outside Undo

    /// Every file of the folder's own Undo list, to the byte.
    private func bytesOfTheFoldersList() throws -> [String: Data] {
        let id: String = try XCTUnwrap(FolderIdentityFile.existingIdentifier(forWorkingFolder: root))
        let list: URL = UndoJournalLocation.folderURL(forWorkingFolderID: id)
        var held: [String: Data] = [:]
        let walker: FileManager.DirectoryEnumerator = try XCTUnwrap(FileManager.default.enumerator(atPath: list.path))
        while let place = walker.nextObject() as? String {
            if let data = try? Data(contentsOf: list.appendingPathComponent(place)) {
                held[place] = data
            }
        }
        return held
    }

    private func editAPage(_ text: String, in course: Course) throws {
        let step: JournaledStep = JournaledStep(
            course: course, section: nil, maker: UndoStepMaker.sheet("editPage"), holds: "course"
        )
        step.write(text, to: course.directoryURL.appendingPathComponent("Concepts/Other.md"))
        try step.make()
    }

    /// The folder's Undo list is untouched, and what was undone can still be
    /// redone.
    func testTheUndoListAndRedoAreUntouched() async throws {
        let course: Course = try aListedCourse()
        try editAPage("One.\n", in: course)
        try editAPage("Two.\n", in: course)
        let folder: URL = root
        let list: UndoJournal = try XCTUnwrap(UndoJournalLocation.existingJournal(forWorkingFolderAt: root))
        guard case .undone = list.undoNewest(resolveRoot: { _ in folder }, places: UndoMemoryPlaces()) else {
            return XCTFail("there is no Redo to keep")
        }
        let before: [String: Data] = try bytesOfTheFoldersList()
        XCTAssertFalse(before.isEmpty)
        let buttons: CurriculumConnectionChoice = choice(for: course)
        try await press(.folded, buttons)
        try await press(.listed, buttons)
        XCTAssertNil(buttons.stopped)
        XCTAssertEqual(try bytesOfTheFoldersList(), before)
        guard case .redone = list.redoNewest(resolveRoot: { _ in folder }, places: UndoMemoryPlaces()) else {
            return XCTFail("Redo went")
        }
    }

    private func undoAnswer() async throws -> UndoMenuAnswer {
        let folder: URL = root
        let list: UndoJournal = try XCTUnwrap(UndoJournalLocation.existingJournal(forWorkingFolderAt: root))
        return await UndoMenuReading.answers(
            journal: list, inThisCopy: UndoHoldsInThisCopy.nothing, front: UndoMenuFront.noWindow,
            resolveRoot: { _ in folder }, places: UndoMemoryPlaces()
        ).undo
    }

    /// Add Curriculum Connections wrote the whole page: greyed, still named,
    /// while the page is folded, and offered again once Listed in full has
    /// given the page back.
    func testAddCurriculumConnectionsIsGreyedAfterFoldingAndOfferedAgainAfterListing() async throws {
        let course: Course = try makeCourse(pages: ["Concepts/Loops.md": Data("Words.\n".utf8)])
        _ = try await AssistCurriculumMentions.apply(AssistCurriculumMentionsPlan(
            courseCode: course.code, sectionNumber: 1, pageTitle: "Loops",
            fileURL: course.directoryURL.appendingPathComponent("Concepts/Loops.md"), relativePath: "Concepts/Loops.md",
            adding: [AssistCurriculumExpectation(code: "A1.1", text: "Words.", relativePath: "Curriculum/A1.1.md")],
            alreadyThere: [], unknown: [], hasBlockAlready: false, courseForm: .listed
        ))
        let offered: UndoMenuAnswer = try await undoAnswer()
        XCTAssertTrue(offered.isEnabled)
        XCTAssertTrue(offered.title.contains("Add Curriculum Connections"), offered.title)

        let buttons: CurriculumConnectionChoice = choice(for: course)
        try await press(.folded, buttons)
        let greyed: UndoMenuAnswer = try await undoAnswer()
        XCTAssertFalse(greyed.isEnabled)
        XCTAssertTrue(greyed.title.contains("Add Curriculum Connections"), greyed.title)

        try await press(.listed, buttons)
        let offeredAgain: UndoMenuAnswer = try await undoAnswer()
        XCTAssertEqual(offeredAgain, offered)
    }
}
