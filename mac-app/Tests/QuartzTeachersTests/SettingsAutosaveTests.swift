import SwiftUI
import XCTest
@testable import QuartzTeachers

/// #986 a: a finished change in Course Settings is in `course_config.json`
/// at once, as one Undo step, with no Save pressed; a half-typed value never
/// is (`contracts/shared-rules.json` → `savingSettings.whenAChangeIsWritten`).
///
/// The model half drives `SettingsAutosave` as the form does. The window
/// half draws the real form, and a real text field, off the screen.
@MainActor
final class SettingsAutosaveTests: XCTestCase {

    // MARK: - Stored properties

    var listFolder: URL = FileManager.default.temporaryDirectory

    var root: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore = ActivityTrail.store

    /// What the page keeps, held here as the page holds it.
    var session: CourseSettingsSession = CourseSettingsSession()

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        let unique: String = UUID().uuidString
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("autosave-list-\(unique)", isDirectory: true)
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("autosave-\(unique)", isDirectory: true)
        UndoJournalLocation.folderOverride = listFolder
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent(".trail"))
        session = CourseSettingsSession()
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        ActivityTrail.store = previousTrail
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - Helpers

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    func stepCount() throws -> Int {
        return try journal().read().records.count
    }

    /// The settings each step changed, oldest step first.
    func settingsOfEachStep() throws -> [[String]] {
        let fold: UndoFold = try journal().read()
        var bySequence: [Int: [String]] = [:]
        for (_, record) in fold.records {
            var keys: [String] = []
            for op in record.step.ops {
                keys.append(op.keyPath?.first ?? "")
            }
            bySequence[record.step.seq] = keys
        }
        var ordered: [[String]] = []
        for sequence in bySequence.keys.sorted() {
            ordered.append(bySequence[sequence] ?? [])
        }
        return ordered
    }

    func onDisk(_ course: Course) throws -> [String: Any] {
        let data: Data = try Data(contentsOf: course.configFileURL)
        return try XCTUnwrap(try JSONSerialization.jsonObject(with: data) as? [String: Any])
    }

    /// The file as `course` has it now, with one setting given a value (or
    /// taken away), and the copy read from it again.
    func start(_ course: Course, with key: String, as value: Any?) throws {
        var whole: [String: Any] = try onDisk(course)
        whole[key] = value
        let data: Data = try JSONSerialization.data(withJSONObject: whole, options: [.prettyPrinted, .sortedKeys])
        try data.write(to: course.configFileURL)
        try course.configuration.reloadFromDisk(url: course.configFileURL)
    }

    /// Puts one setting in the list's own spelling, as a course that has been
    /// changed before has it, so bytes can be compared after an Undo.
    func respell(_ key: String, in course: Course) throws {
        let whole: [String: Any] = try onDisk(course)
        var without: [String: Any] = whole
        without[key] = [String]()
        let read: Data = try Data(contentsOf: course.configFileURL)
        let changed: Data = try XCTUnwrap(CourseConfiguration.memberChanges(from: read, to: without)).bytes
        let back: Data = try XCTUnwrap(CourseConfiguration.memberChanges(from: changed, to: whole)).bytes
        try back.write(to: course.configFileURL)
        try course.configuration.reloadFromDisk(url: course.configFileURL)
    }

    func trailLines(containing text: String) -> Int {
        var count: Int = 0
        let files: [URL] = (try? FileManager.default.contentsOfDirectory(
            at: root.appendingPathComponent(".trail"), includingPropertiesForKeys: nil
        )) ?? []
        for file in files {
            let whole: String = (try? String(contentsOf: file, encoding: .utf8)) ?? ""
            count += whole.components(separatedBy: text).count - 1
        }
        return count
    }

    func rule() throws -> [String: Any] {
        let url: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().appendingPathComponent("contracts/shared-rules.json")
        return try XCTUnwrap(try JSONSerialization.jsonObject(with: Data(contentsOf: url)) as? [String: Any])
    }

    /// Runs the main run loop until `isTrue`, or fails after ten seconds.
    func wait(_ what: String, until isTrue: () throws -> Bool) async throws {
        let end: Date = Date().addingTimeInterval(10)
        while Date() < end {
            if try isTrue() {
                return
            }
            try await Task.sleep(for: .milliseconds(20))
        }
        XCTFail("never happened: " + what)
    }

    /// An autosave whose writes are the real ones, except that the first
    /// `failures` of them fail.
    func autosave(for course: Course, failing failures: Int, told: @escaping @MainActor () -> Void) -> SettingsAutosave {
        let form: CourseSettingsView = CourseSettingsView(course: course, session: session)
        var left: Int = failures
        return SettingsAutosave(
            course: course,
            write: { (change: SettingsAutosave.Change) in
                if left > 0 {
                    left -= 1
                    return .failed(CocoaError(.fileWriteOutOfSpace))
                }
                return await form.writeAFinishedChange(change)
            },
            couldNotBeWritten: { (_: any Error) in told() }
        )
    }

    // MARK: - The contract's cases

    /// Each kind of control reaches the file when the contract says, as one
    /// step, and Undo gives the setting back, absent when it was absent.
    func testEachKindOfControlIsWrittenWhenItsChangeIsFinished() async throws {
        let saving: [String: Any] = try XCTUnwrap(try rule()["savingSettings"] as? [String: Any])
        let when: [String: Any] = try XCTUnwrap(saving["whenAChangeIsWritten"] as? [String: Any])
        XCTAssertEqual(when["footerPauseSeconds"] as? Int, SettingsAutosave.footerPauseSeconds)
        let cases: [[String: Any]] = try XCTUnwrap(when["cases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 9)
        for (index, one) in cases.enumerated() {
            let name: String = try XCTUnwrap(one["control"] as? String)
            let key: String = try XCTUnwrap(one["key"] as? String)
            let course: Course = try CourseSettingsGestureScript.makeCourse(in: root.appendingPathComponent(String(index)))
            try start(course, with: key, as: one["before"])
            let page: CourseSettingsSession = CourseSettingsSession()
            let autosave: SettingsAutosave = page.autosave(for: course)
            let stepsBefore: Int = try stepCount()

            let field: UUID = UUID()
            let isTyped: Bool = one["writtenWhen"] as? String != "changed"
            if isTyped {
                autosave.editBegan(field: field, key: key)
            }
            course.configuration.values[key] = one["after"]
            autosave.valuesChanged()
            await autosave.untilEverythingIsWritten()

            if isTyped {
                XCTAssertTrue(CourseConfiguration.sameValue(try onDisk(course)[key], one["before"]), name + ": a keystroke was written")
                XCTAssertEqual(try stepCount(), stepsBefore, name)
                autosave.editEnded(field: field)
                await autosave.untilEverythingIsWritten()
            }
            XCTAssertTrue(CourseConfiguration.sameValue(try onDisk(course)[key], one["after"]), name + ": not in the file")
            XCTAssertEqual(try stepCount(), stepsBefore + 1, name)

            let courseRoot: URL = root.appendingPathComponent(String(index))
            guard case .undone = journal().undoNewest(resolveRoot: { _ in courseRoot }) else {
                XCTFail(name + ": not undone")
                continue
            }
            XCTAssertTrue(CourseConfiguration.sameValue(try onDisk(course)[key], one["before"]), name + ": not put back")
        }
    }

    func testTheAlertsWordsAreTheContracts() throws {
        let words: [String: Any] = try XCTUnwrap(try rule()["courseSettingsWording"] as? [String: Any])
        let title: String = try XCTUnwrap(words["couldNotBeSavedTitle"] as? String)
        XCTAssertEqual(CourseSettingsWording.couldNotBeSavedTitle(course: "ICS3U"), title.replacingOccurrences(of: "{course}", with: "ICS3U"))
        XCTAssertEqual(CourseSettingsWording.couldNotBeSavedMessage, words["couldNotBeSavedMessage"] as? String)
    }

    // MARK: - Typing

    /// Another setting changed while a name is half typed is written; the
    /// name is not, and is still in the field. Leaving the field writes it.
    func testAHalfTypedNameWaitsWhileASwitchIsWritten() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let autosave: SettingsAutosave = session.autosave(for: course)
        let field: UUID = UUID()
        autosave.editBegan(field: field, key: "course_name")
        course.configuration.courseName = "Intro"
        autosave.valuesChanged()
        course.configuration.showReadingTime = !course.configuration.showReadingTime
        autosave.valuesChanged()
        await autosave.untilEverythingIsWritten()

        XCTAssertEqual(try settingsOfEachStep(), [["show_reading_time"]])
        XCTAssertEqual(try onDisk(course)["course_name"] as? String, "Introduction to Computer Science")
        XCTAssertEqual(course.configuration.courseName, "Intro", "what is typed stays in the field")

        autosave.fieldWasLeft(field: field)
        await autosave.untilEverythingIsWritten()
        XCTAssertEqual(try onDisk(course)["course_name"] as? String, "Intro")
        XCTAssertEqual(try settingsOfEachStep(), [["show_reading_time"], ["course_name"]])
    }

    /// The footer box is written once its pause has passed, and not when
    /// more typing cut the pause short.
    func testTheFooterIsWrittenAfterAPause() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let form: CourseSettingsView = CourseSettingsView(course: course, session: session)
        var isCutShort: Bool = true
        let autosave: SettingsAutosave = SettingsAutosave(
            course: course,
            write: { (change: SettingsAutosave.Change) in return await form.writeAFinishedChange(change) },
            couldNotBeWritten: { (_: any Error) in XCTFail("not written") },
            pause: {
                if isCutShort {
                    throw CancellationError()
                }
            }
        )
        let field: UUID = UUID()
        autosave.editBegan(field: field, key: "footer_html")
        course.configuration.footerHTML = "<p>"
        autosave.valuesChanged()
        await autosave.editMayPause(field: field)
        await autosave.untilEverythingIsWritten()
        XCTAssertEqual(try stepCount(), 0)

        isCutShort = false
        course.configuration.footerHTML = "<p>CC</p>"
        autosave.valuesChanged()
        await autosave.editMayPause(field: field)
        await autosave.untilEverythingIsWritten()
        XCTAssertEqual(try onDisk(course)["footer_html"] as? String, "<p>CC</p>")
        XCTAssertEqual(try stepCount(), 1)
        XCTAssertEqual(trailLines(containing: "<p>"), 0, "the trail holds what was typed")
        XCTAssertEqual(trailLines(containing: "changed: footer_html"), 1)
    }

    // MARK: - Order

    /// Two quick changes are two steps in order, and so is one setting
    /// changed twice; a change made during a write is written after it.
    func testQuickChangesAreStepsInOrder() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let form: CourseSettingsView = CourseSettingsView(course: course, session: session)
        var writesUnderWay: Int = 0
        var wasEverDoubled: Bool = false
        var changeDuringTheFirst: (() -> Void)? = nil
        let autosave: SettingsAutosave = SettingsAutosave(
            course: course,
            write: { (change: SettingsAutosave.Change) in
                writesUnderWay += 1
                wasEverDoubled = wasEverDoubled || writesUnderWay > 1
                changeDuringTheFirst?()
                changeDuringTheFirst = nil
                let outcome: SettingsAutosave.Outcome = await form.writeAFinishedChange(change)
                writesUnderWay -= 1
                return outcome
            },
            couldNotBeWritten: { (_: any Error) in XCTFail("not written") }
        )
        changeDuringTheFirst = {
            course.configuration.locale = "fr-CA"
            autosave.valuesChanged()
        }
        course.configuration.hiddenItems = ["Media"]
        autosave.valuesChanged()
        course.configuration.hiddenItems = []
        autosave.valuesChanged()
        await autosave.untilEverythingIsWritten()

        XCTAssertEqual(try settingsOfEachStep(), [["hidden"], ["hidden"], ["locale"]])
        XCTAssertFalse(wasEverDoubled)
        XCTAssertEqual(try onDisk(course)["hidden"] as? [String], [])
        XCTAssertEqual(try onDisk(course)["locale"] as? String, "fr-CA")
        XCTAssertFalse(course.configuration.hasUnsavedChanges)
        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in self.root }), .undone(seq: 3))
        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in self.root }), .undone(seq: 2))
        XCTAssertEqual(try onDisk(course)["hidden"] as? [String], ["Media"])
    }

    /// A change made while the course is being restored waits for the
    /// restore to end, and is then written.
    func testAChangeWaitsForARestoreToEnd() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let form: CourseSettingsView = CourseSettingsView(course: course, session: session)
        // Asked as each write begins: a real write takes a while, so a file
        // not yet changed is no proof that the change waited.
        var beganDuringTheRestore: [Bool] = []
        let autosave: SettingsAutosave = SettingsAutosave(
            course: course,
            write: { (change: SettingsAutosave.Change) in
                beganDuringTheRestore.append(course.settingsWaitForAnotherAction)
                return await form.writeAFinishedChange(change)
            },
            couldNotBeWritten: { (_: any Error) in XCTFail("not written") }
        )
        CourseActivity.beginRestore(folderPath: course.workingFolderPath, courseCode: course.code)
        course.configuration.hiddenItems = ["Media"]
        autosave.valuesChanged()
        for _ in 0..<20 {
            await Task.yield()
        }
        XCTAssertEqual(try stepCount(), 0)
        CourseActivity.endRestore(folderPath: course.workingFolderPath, courseCode: course.code)
        await autosave.untilEverythingIsWritten()
        XCTAssertEqual(beganDuringTheRestore, [false], "a write began while the course was being restored")
        XCTAssertEqual(try settingsOfEachStep(), [["hidden"]])
    }

    // MARK: - One action, one step

    /// Removing a folder takes it off its list, into `excluded_items` and
    /// out of the marks pool: one step, and Undo gives the file back byte
    /// for byte.
    func testRemovingAFolderIsOneStepAndUndoGivesTheFileBack() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        try start(course, with: "graded_folders", as: ["Tests"])
        let form: CourseSettingsView = CourseSettingsView(course: course, session: session)
        try respell("graded_folders", in: course)
        try respell("shared_folders", in: course)
        let before: Data = try Data(contentsOf: course.configFileURL)
        let stepsBefore: Int = try stepCount()

        course.configuration.sharedFolders = ["Concepts", "Curriculum", "Tasks"]
        form.folderWasRemoved("Tests", scope: .shared)
        session.autosave(for: course).valuesChanged()
        await session.autosave(for: course).untilEverythingIsWritten()

        XCTAssertEqual(try stepCount(), stepsBefore + 1)
        XCTAssertEqual(try settingsOfEachStep().last, ["excluded_items", "graded_folders", "shared_folders"])
        guard case .undone = journal().undoNewest(resolveRoot: { _ in self.root }) else {
            return XCTFail("not undone")
        }
        XCTAssertEqual(try Data(contentsOf: course.configFileURL), before)
    }

    /// Adding a folder is ONE step: the folder made on disk, with its pages,
    /// and its name in the list. Undo takes out both and Redo brings both
    /// back. MUST FAIL with the folder made in a step of its own.
    func testAddingAFolderIsOneStepWithItsNameInTheList() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let form: CourseSettingsView = CourseSettingsView(course: course, session: session)
        let made: URL = course.directoryURL.appendingPathComponent("Labs")
        try respell("shared_folders", in: course)
        let before: Data = try Data(contentsOf: course.configFileURL)

        // As Add's press does it, in the same order.
        course.configuration.sharedFolders.append("Labs")
        form.folderWasAdded("Labs", scope: .shared)
        let notice: String? = await form.noticeAfterAddingAFolder("Labs", scope: .shared)
        session.autosave(for: course).valuesChanged()
        await session.autosave(for: course).untilEverythingIsWritten()

        XCTAssertEqual(notice, SpecialNames.addCreatesTheFolderMessage(name: "Labs"))
        XCTAssertEqual(try stepCount(), 1)
        XCTAssertEqual(try settingsOfEachStep(), [["shared_folders", ""]], "its name, and the folder")
        XCTAssertEqual(try journal().read().records[1]?.step.action?.key, "addFolder")
        XCTAssertTrue(FileManager.default.fileExists(atPath: made.appendingPathComponent("index.md").path))
        XCTAssertEqual(trailLines(containing: "created the folder Labs"), 1)

        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in self.root }), .undone(seq: 1))
        XCTAssertFalse(FileManager.default.fileExists(atPath: made.path))
        XCTAssertEqual(try Data(contentsOf: course.configFileURL), before)

        XCTAssertEqual(journal().redoNewest(resolveRoot: { _ in self.root }), .redone(seq: 1))
        XCTAssertTrue(FileManager.default.fileExists(atPath: made.appendingPathComponent("index.md").path))
        XCTAssertEqual(try onDisk(course)["shared_folders"] as? [String], ["Concepts", "Curriculum", "Tasks", "Tests", "Labs"])
    }

    /// One switch, undone: the file is what it was, byte for byte.
    func testUndoOfASwitchGivesTheFileBackByteForByte() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let before: Data = try Data(contentsOf: course.configFileURL)
        course.configuration.includesCoverageNotes = !course.configuration.includesCoverageNotes
        course.configuration.showReadingTime = !course.configuration.showReadingTime
        session.autosave(for: course).valuesChanged()
        await session.autosave(for: course).untilEverythingIsWritten()
        XCTAssertNotEqual(try Data(contentsOf: course.configFileURL), before)
        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in self.root }), .undone(seq: 1))
        XCTAssertEqual(try Data(contentsOf: course.configFileURL), before)
    }

    /// Nothing changed, or changed and changed back before it was written:
    /// no step, no trail line.
    func testNoChangeIsNoStepAndNoTrailLine() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let before: Data = try Data(contentsOf: course.configFileURL)
        let autosave: SettingsAutosave = session.autosave(for: course)
        let field: UUID = UUID()
        autosave.valuesChanged()
        autosave.editBegan(field: field, key: "course_name")
        course.configuration.courseName += "s"
        autosave.valuesChanged()
        course.configuration.courseName = "Introduction to Computer Science"
        autosave.valuesChanged()
        autosave.fieldWasLeft(field: field)
        await autosave.untilEverythingIsWritten()
        XCTAssertEqual(try Data(contentsOf: course.configFileURL), before)
        XCTAssertEqual(try stepCount(), 0)
        XCTAssertEqual(trailLines(containing: "saved the settings"), 0)
    }

    // MARK: - Failing

    /// Fails once: written by the second try, nothing said. Fails twice: said
    /// once, the change stays on screen, and the next change carries it.
    func testAFailureIsTriedOnceMoreAndThenSaid() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        var timesTold: Int = 0
        let once: SettingsAutosave = autosave(for: course, failing: 1, told: { timesTold += 1 })
        course.configuration.hiddenItems = ["Media"]
        once.valuesChanged()
        await once.untilEverythingIsWritten()
        XCTAssertEqual(timesTold, 0)
        XCTAssertEqual(try onDisk(course)["hidden"] as? [String], ["Media"])

        let twice: SettingsAutosave = autosave(for: course, failing: 2, told: { timesTold += 1 })
        course.configuration.hiddenItems = []
        twice.valuesChanged()
        await twice.untilEverythingIsWritten()
        XCTAssertEqual(timesTold, 1)
        XCTAssertEqual(try onDisk(course)["hidden"] as? [String], ["Media"])
        XCTAssertEqual(course.configuration.hiddenItems, [], "the change stays on screen")

        course.configuration.locale = "fr-CA"
        twice.valuesChanged()
        await twice.untilEverythingIsWritten()
        XCTAssertEqual(try onDisk(course)["hidden"] as? [String], [])
        XCTAssertEqual(try onDisk(course)["locale"] as? String, "fr-CA")
        XCTAssertEqual(timesTold, 1)
    }

    /// The page's own autosave raises the page's alert when the folder
    /// cannot be written in.
    func testAFileThatCannotBeWrittenRaisesTheAlert() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let folder: String = course.directoryURL.path
        try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: folder)
        defer {
            try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: folder)
        }
        course.configuration.hiddenItems = ["Media"]
        session.autosave(for: course).valuesChanged()
        await session.autosave(for: course).untilEverythingIsWritten()
        XCTAssertTrue(session.couldNotBeSaved)
        XCTAssertEqual(session.saveProblem, CourseSettingsWording.couldNotBeSavedTitle(course: "ICS3U"))
        XCTAssertEqual(trailLines(containing: "tried twice"), 1)
    }

    /// The course was removed, or renamed, while a field was being typed in:
    /// the late write does not bring its folder back. MUST FAIL with a
    /// finished change planned as a whole new file.
    func testALateWriteNeverBringsARemovedCourseBack() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let autosave: SettingsAutosave = session.autosave(for: course)
        let field: UUID = UUID()
        autosave.editBegan(field: field, key: "course_name")
        course.configuration.courseName = "Intro"
        autosave.valuesChanged()
        try FileManager.default.removeItem(at: course.directoryURL)

        autosave.fieldWasLeft(field: field)
        await autosave.untilEverythingIsWritten()

        XCTAssertFalse(FileManager.default.fileExists(atPath: course.directoryURL.path), "the course came back")
        XCTAssertEqual(try stepCount(), 0)
        XCTAssertEqual(trailLines(containing: "tried twice"), 1)
    }

    /// A write that stopped part way waits for the teacher's answer: the
    /// changes behind it are carried by the next write, not sent one after
    /// another behind the alert. MUST FAIL with the queue going on.
    func testNothingIsWrittenBehindTheOfferToPutBack() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let form: CourseSettingsView = CourseSettingsView(course: course, session: session)
        var stops: Bool = true
        var writes: Int = 0
        let autosave: SettingsAutosave = SettingsAutosave(
            course: course,
            write: { (change: SettingsAutosave.Change) in
                writes += 1
                if stops {
                    stops = false
                    return .stoppedPartWay
                }
                return await form.writeAFinishedChange(change)
            },
            couldNotBeWritten: { (_: any Error) in XCTFail("not written") }
        )
        course.configuration.hiddenItems = ["Media"]
        autosave.valuesChanged()
        course.configuration.locale = "fr-CA"
        autosave.valuesChanged()
        await autosave.untilEverythingIsWritten()
        XCTAssertEqual(writes, 1)
        XCTAssertEqual(try stepCount(), 0)

        course.configuration.showReadingTime = !course.configuration.showReadingTime
        autosave.valuesChanged()
        await autosave.untilEverythingIsWritten()
        XCTAssertEqual(try onDisk(course)["locale"] as? String, "fr-CA")
    }

    /// A folder that could not be made is forgotten once its name has left
    /// the list again. MUST FAIL with the list not asked.
    func testAFolderTakenOffTheListAgainIsNeverMade() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        var timesTold: Int = 0
        let autosave: SettingsAutosave = autosave(for: course, failing: 2, told: { timesTold += 1 })
        course.configuration.sharedFolders.append("Labs")
        autosave.folderWasAdded("Labs", scope: .shared)
        autosave.valuesChanged()
        await autosave.untilEverythingIsWritten()
        XCTAssertEqual(timesTold, 1)

        course.configuration.sharedFolders.removeLast()
        autosave.valuesChanged()
        course.configuration.locale = "fr-CA"
        autosave.valuesChanged()
        await autosave.untilEverythingIsWritten()

        XCTAssertEqual(try onDisk(course)["locale"] as? String, "fr-CA")
        let labs: URL = course.directoryURL.appendingPathComponent("Labs")
        XCTAssertFalse(FileManager.default.fileExists(atPath: labs.path), "made after it was taken off the list")
    }

    /// A refused change has a way to be tried again with nothing else
    /// changed. MUST FAIL with nothing written until the next change.
    func testARefusedChangeIsWrittenByTryAgain() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let form: CourseSettingsView = CourseSettingsView(course: course, session: session)
        var refuses: Bool = true
        let autosave: SettingsAutosave = SettingsAutosave(
            course: course,
            write: { (change: SettingsAutosave.Change) in
                if refuses {
                    return .refused
                }
                return await form.writeAFinishedChange(change)
            },
            couldNotBeWritten: { (_: any Error) in XCTFail("not refused") }
        )
        course.configuration.locale = "fr-CA"
        autosave.valuesChanged()
        await autosave.untilEverythingIsWritten()
        XCTAssertEqual(try stepCount(), 0)

        refuses = false
        autosave.writeWhatWasNotKept()
        await autosave.untilEverythingIsWritten()
        XCTAssertEqual(try onDisk(course)["locale"] as? String, "fr-CA")
        XCTAssertEqual(try stepCount(), 1)
        autosave.writeWhatWasNotKept()
        await autosave.untilEverythingIsWritten()
        XCTAssertEqual(try stepCount(), 1, "nothing was left to write")
    }

    /// A change that failed twice has Try Again on screen once the alert is
    /// closed, and pressing it writes the change. MUST FAIL with the bottom
    /// row kept for a refused change only.
    func testTryAgainIsOnScreenAfterAFailedWriteAndWritesIt() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let folder: String = course.directoryURL.path
        defer {
            chmod(folder, 0o755)
        }
        let window: NSWindow = shown(CourseSettingsView(course: course, session: session))
        defer {
            window.orderOut(nil)
            window.close()
        }
        try await wait("the form is drawn", until: { return !textFields(in: window.contentView).isEmpty })
        chmod(folder, 0o555)
        course.configuration.hiddenItems = ["Media"]
        try await wait("the alert is raised", until: { return session.couldNotBeSaved })
        session.couldNotBeSaved = false
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(window)
        try await wait("Try Again is on screen", until: { return tryAgainButton(in: window) != nil })
        let title: String = try XCTUnwrap(window.accessibilityTitle())
        let button: AccessibilityTree.Element = try XCTUnwrap(tryAgainButton(in: window))
        XCTAssertEqual(button.names, [RestoreWholeCourseWording.tryAgainButton])
        XCTAssertEqual(button.enabled, "1")
        // The tree measures down from the top of the main display.
        let top: CGFloat = try XCTUnwrap(NSScreen.screens.first).frame.maxY
        let frame: NSRect = NSRect(
            x: button.frame.minX, y: top - button.frame.maxY, width: button.frame.width, height: button.frame.height
        )
        XCTAssertTrue(window.frame.contains(frame), "the button is out of the window: \(frame), \(window.frame)")

        chmod(folder, 0o755)
        let stepsBefore: Int = try stepCount()
        XCTAssertEqual(AccessibilityTree.press(identifiedAs: "settingsTryAgainButton", inWindowTitled: title), [.success])
        try await wait("the file has it", until: { return try onDisk(course)["hidden"] as? [String] == ["Media"] })
        await session.autosave(for: course).untilEverythingIsWritten()
        XCTAssertEqual(try stepCount(), stepsBefore + 1)
        try await wait("the button has gone", until: { return tryAgainButton(in: window) == nil })
    }

    /// The Try Again button as VoiceOver is given it, if it is drawn. The
    /// form names its window, course and subtitle, so the title is asked for.
    func tryAgainButton(in window: NSWindow) -> AccessibilityTree.Element? {
        let tree: AccessibilityTree = AccessibilityTree(ofWindowTitled: window.accessibilityTitle() ?? "")
        return tree.elements(identifiedAs: "settingsTryAgainButton").first
    }

    /// Return was pressed in a field, the write failed, and Try Again is
    /// clicked: a click leaves the keyboard in the field, and the change is
    /// written all the same. MUST FAIL with what is being edited left out.
    func testTryAgainWritesAFieldThatStillHasTheKeyboard() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let folder: String = course.directoryURL.path
        defer {
            chmod(folder, 0o755)
        }
        let form: CourseSettingsView = CourseSettingsView(course: course, session: session)
        let autosave: SettingsAutosave = session.autosave(for: course)
        let field: UUID = UUID()
        autosave.editBegan(field: field, key: "course_name")
        course.configuration.courseName = "Robotics"
        chmod(folder, 0o555)
        autosave.editEnded(field: field)
        await autosave.untilEverythingIsWritten()
        XCTAssertTrue(session.canTryAgain)

        chmod(folder, 0o755)
        form.tryAgain()
        await autosave.untilEverythingIsWritten()
        XCTAssertEqual(try onDisk(course)["course_name"] as? String, "Robotics")
        XCTAssertNil(session.saveProblem)
        XCTAssertFalse(session.canTryAgain)
    }

    /// Try Again stays while another change is written and the one that
    /// failed still is not. MUST FAIL with any write clearing the row.
    func testTryAgainStaysUntilTheChangeItIsAboutIsWritten() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let folder: String = course.directoryURL.path
        defer {
            chmod(folder, 0o755)
        }
        let autosave: SettingsAutosave = session.autosave(for: course)
        let field: UUID = UUID()
        autosave.editBegan(field: field, key: "course_name")
        course.configuration.courseName = "Robotics"
        chmod(folder, 0o555)
        autosave.editEnded(field: field)
        await autosave.untilEverythingIsWritten()
        chmod(folder, 0o755)

        course.configuration.hiddenItems = ["Media"]
        autosave.valuesChanged()
        await autosave.untilEverythingIsWritten()
        XCTAssertEqual(try onDisk(course)["hidden"] as? [String], ["Media"])
        XCTAssertNotEqual(try onDisk(course)["course_name"] as? String, "Robotics", "the premise: it still waits for its field")
        XCTAssertTrue(session.canTryAgain, "the form looks saved")

        autosave.fieldWasLeft(field: field)
        await autosave.untilEverythingIsWritten()
        XCTAssertEqual(try onDisk(course)["course_name"] as? String, "Robotics")
        XCTAssertFalse(session.canTryAgain)
    }

    /// The control was put back to what the file holds: there is nothing to
    /// try again. MUST FAIL with the row cleared only by a write.
    func testAFailedChangeTakenBackLeavesNoTryAgain() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let folder: String = course.directoryURL.path
        defer {
            chmod(folder, 0o755)
        }
        let asSaved: Bool = true
        try start(course, with: "show_reading_time", as: asSaved)
        let autosave: SettingsAutosave = session.autosave(for: course)
        chmod(folder, 0o555)
        course.configuration.showReadingTime = !asSaved
        autosave.valuesChanged()
        await autosave.untilEverythingIsWritten()
        XCTAssertTrue(session.canTryAgain)

        course.configuration.showReadingTime = asSaved
        autosave.valuesChanged()
        await autosave.untilEverythingIsWritten()
        XCTAssertNil(session.saveProblem)
        XCTAssertFalse(session.canTryAgain)
    }

    // MARK: - What the strip says of a scheduled deploy

    /// A course that has deployed to Netlify, with a deploy of its section
    /// set for tomorrow, moved to a folder: the strip says where it goes now.
    func courseWhoseScheduledDeployWasMoved() async throws -> Course {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        try start(course, with: "deploy_target", as: "netlify")
        let sites: URL = course.directoryURL.appendingPathComponent(".netlify_sites")
        try FileManager.default.createDirectory(at: sites, withIntermediateDirectories: true)
        try Data("{}".utf8).write(to: sites.appendingPathComponent("section1.json"))
        let agents: URL = root.appendingPathComponent("LaunchAgents")
        let destination: URL = root.appendingPathComponent("published-here")
        try FileManager.default.createDirectory(at: agents, withIntermediateDirectories: true)
        try FileManager.default.createDirectory(at: destination, withIntermediateDirectories: true)
        ScheduledDeploy.launchAgentsDirectoryOverride = agents
        ScheduledDeploy.scheduledScriptsDirectoryOverride = root.appendingPathComponent("scheduled")
        let plist: [String: Any] = ScheduledDeploy.propertyList(
            courseCode: course.code, sectionNumber: 1, when: Date().addingTimeInterval(86_400),
            workspaceURL: URL(fileURLWithPath: course.workingFolderPath)
        )
        let label: String = try XCTUnwrap(plist["Label"] as? String)
        try PropertyListSerialization.data(fromPropertyList: plist, format: .xml, options: 0)
            .write(to: ScheduledDeploy.plistURL(label: label))

        course.configuration.values["deploy_target"] = "local_folder"
        course.configuration.values["deploy_folder_path"] = destination.path
        session.autosave(for: course).valuesChanged()
        await session.autosave(for: course).untilEverythingIsWritten()
        XCTAssertEqual(session.saveNotice?.scheduledDeploys.count, 1, "the premise: the strip speaks of the deploy")
        XCTAssertNil(session.saveNotice?.scheduledDeploys.first?.refusal)
        return course
    }

    func forgetTheScheduledDeploys() {
        ScheduledDeploy.launchAgentsDirectoryOverride = nil
        ScheduledDeploy.scheduledScriptsDirectoryOverride = nil
    }

    /// Deploy to was changed, taken back with Edit > Undo, and another
    /// setting changed: the strip no longer says the deploy goes to the
    /// folder. MUST FAIL with only the deploy's time looked at.
    func testTheStripForgetsAPlaceTheDeployNoLongerGoesTo() async throws {
        defer {
            forgetTheScheduledDeploys()
        }
        let course: Course = try await courseWhoseScheduledDeployWasMoved()
        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in self.root }), .undone(seq: 1))
        try course.configuration.reloadFromDisk(url: course.configFileURL)
        XCTAssertEqual(try onDisk(course)["deploy_target"] as? String, "netlify")

        course.configuration.hiddenItems = ["Media"]
        session.autosave(for: course).valuesChanged()
        await session.autosave(for: course).untilEverythingIsWritten()
        XCTAssertEqual(try onDisk(course)["hidden"] as? [String], ["Media"])
        XCTAssertNil(session.saveNotice, "it still says: \(session.saveNotice?.sentences ?? [])")
    }

    /// The sentence goes with the Undo itself, on the form. MUST FAIL with
    /// the strip worked out only at a write.
    func testTheStripForgetsItAtTheUndo() async throws {
        defer {
            forgetTheScheduledDeploys()
        }
        let course: Course = try await courseWhoseScheduledDeployWasMoved()
        let window: NSWindow = shown(CourseSettingsView(course: course, session: session))
        defer {
            window.orderOut(nil)
            window.close()
        }
        try await wait("the form is drawn", until: { return !textFields(in: window.contentView).isEmpty })
        XCTAssertNotNil(session.saveNotice, "a sentence that is still true stays")
        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in self.root }), .undone(seq: 1))
        try course.configuration.reloadFromDisk(url: course.configFileURL)
        try await wait("the sentence has gone", until: { return session.saveNotice == nil })
    }

    // MARK: - The course read again

    /// The settings changed in another window while this page showed
    /// Planning: choosing the old value again here is a change. MUST FAIL
    /// with the form not looking when it appears.
    func testTheOldValueChosenAgainAfterAFollowedWriteIsWritten() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let startsWith: Bool = true
        try start(course, with: "show_reading_time", as: startsWith)
        // The page made its autosave, then went to Planning.
        _ = session.autosave(for: course)
        try start(course, with: "show_reading_time", as: !startsWith)
        let window: NSWindow = shown(CourseSettingsView(course: course, session: session))
        defer {
            window.orderOut(nil)
            window.close()
        }
        try await wait("the form is drawn", until: { return !textFields(in: window.contentView).isEmpty })
        await session.autosave(for: course).untilEverythingIsWritten()
        XCTAssertEqual(try stepCount(), 0, "following a write is not a change")
        course.configuration.showReadingTime = startsWith
        try await wait("the file has it", until: { return try onDisk(course)["show_reading_time"] as? Bool == startsWith })
        await session.autosave(for: course).untilEverythingIsWritten()
        XCTAssertEqual(try stepCount(), 1)
    }

    /// Edit > Undo reads the courses again, so the page on screen shows a new
    /// `Course`: the next change is still written, as a step, and a field
    /// that kept the keyboard through the Undo is still not written at a
    /// keystroke. MUST FAIL with the autosave staying with the first course.
    func testAChangeAfterAnUndoIsWritten() async throws {
        let first: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        try Data("#!/bin/bash\n".utf8).write(to: root.appendingPathComponent("preview.sh"))
        let model: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        model.workspaceURL = root
        model.reloadCourses()
        let before: Course = try XCTUnwrap(model.courses.first)
        XCTAssertEqual(before.code, first.code)
        let window: NSWindow = shown(PageOfTheFirstCourse(workspace: model, session: session))
        defer {
            window.orderOut(nil)
            window.close()
        }
        try await wait("the form is drawn", until: { return !textFields(in: window.contentView).isEmpty })
        let field: NSTextField = try XCTUnwrap(textField(holding: "Introduction to Computer Science", in: window))
        XCTAssertTrue(window.makeFirstResponder(field))
        try await wait("the field has the keyboard", until: { return session.autosave(for: before).keysBeingTyped == ["course_name"] })
        before.configuration.hiddenItems = ["Media"]
        try await wait("the first change is a step", until: { return try stepCount() == 1 })
        await session.autosave(for: before).untilEverythingIsWritten()

        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in self.root }), .undone(seq: 1))
        WorkspaceModel.showTheResult(
            ofStepInFolderAt: UndoMenuFront.canonicalFolderPath(of: root), course: "ICS3U", chosenIn: model, in: [model]
        )
        let after: Course = try XCTUnwrap(model.courses.first)
        XCTAssertFalse(after === before, "the premise: the course is read again")
        try await wait("the form shows the new course", until: { return session.writesFor(after) })

        after.configuration.locale = "fr-CA"
        try await wait("the file has it", until: { return try onDisk(after)["locale"] as? String == "fr-CA" })
        await session.autosave(for: after).untilEverythingIsWritten()
        XCTAssertEqual(try settingsOfEachStep().last, ["locale"])
        XCTAssertEqual(session.autosave(for: after).keysBeingTyped, ["course_name"])
    }

    // MARK: - In a window

    func textField(holding text: String, in window: NSWindow) -> NSTextField? {
        for field in textFields(in: window.contentView) {
            if field.stringValue == text {
                return field
            }
        }
        return nil
    }

    func textBoxes(in view: NSView?) -> [NSTextView] {
        var found: [NSTextView] = []
        for child in view?.subviews ?? [] {
            if let box = child as? NSTextView, box.isEditable, !box.isFieldEditor {
                found.append(box)
            }
            found += textBoxes(in: child)
        }
        return found
    }

    /// Every typed setting on the real form, found by what it holds: what is
    /// typed is not written at a keystroke, and is when the field is left.
    /// MUST FAIL for a field that lost `writtenWhenTheEditEnds`.
    func testEveryTypedSettingOnTheFormWaitsForItsEditToEnd() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let given: [(key: String, value: Any)] = [
            (key: "course_code", value: "ROBOT"),
            (key: "course_name", value: "Robotics"),
            (key: "custom_short_name", value: "Robo"),
            (key: "print_school_name", value: "Our School"),
            (key: "footer_html", value: "Our footer"),
            (key: "deploy_target", value: "local_folder"),
            (key: "deploy_folder_path", value: "/Sites/Robots"),
            (key: "additional_deploy_targets", value: [["type": "netlify"]]),
            (key: "custom_domains", value: ["sections": ["section1": ["netlify": "robots.example.com"]]]),
        ]
        for one in given {
            try start(course, with: one.key, as: one.value)
        }
        let window: NSWindow = shown(
            CourseSettingsView(course: course, session: session).disclosureGroupStyle(OpenDisclosureGroupStyle()),
            size: NSSize(width: 900, height: 5000)
        )
        defer {
            window.orderOut(nil)
            window.close()
        }
        let fields: [(key: String, holds: String)] = [
            (key: "course_name", holds: "Robotics"),
            (key: "custom_short_name", holds: "Robo"),
            (key: "print_school_name", holds: "Our School"),
            (key: "custom_domains", holds: "robots.example.com"),
            (key: "footer_html", holds: "Our footer"),
        ]
        let autosave: SettingsAutosave = session.autosave(for: course)
        for one in fields {
            var responder: NSView? = nil
            try await wait(one.key + " is drawn", until: {
                responder = textField(holding: one.holds, in: window)
                for box in textBoxes(in: window.contentView) {
                    if box.string == one.holds {
                        responder = box
                    }
                }
                return responder != nil
            })
            let typedInto: NSView = try XCTUnwrap(responder, one.key)
            let stepsBefore: Int = try stepCount()
            XCTAssertTrue(window.makeFirstResponder(typedInto), one.key)
            try await wait(one.key + " waits for its edit to end", until: { return autosave.keysBeingTyped == [one.key] })
            let editor: NSTextView = try XCTUnwrap(window.firstResponder as? NSTextView, one.key)
            editor.setSelectedRange(NSRange(location: (editor.string as NSString).length, length: 0))
            let was: Any? = course.configuration.values[one.key]
            editor.insertText("x", replacementRange: editor.selectedRange())
            try await wait(one.key + " is in the form", until: {
                return !CourseConfiguration.sameValue(course.configuration.values[one.key], was)
            })
            autosave.valuesChanged()
            await autosave.untilEverythingIsWritten()
            XCTAssertEqual(try stepCount(), stepsBefore, one.key + ": a keystroke was written")

            window.makeFirstResponder(nil)
            try await wait(one.key + " is a step", until: { return try stepCount() == stepsBefore + 1 })
            await autosave.untilEverythingIsWritten()
            XCTAssertEqual(try settingsOfEachStep().last, [one.key])
        }
    }

    func shown<Page: View>(_ page: Page, size: NSSize = NSSize(width: 900, height: 900)) -> NSWindow {
        let window: NSWindow = NSWindow(
            contentRect: NSRect(origin: .zero, size: size), styleMask: [.titled, .resizable],
            backing: .buffered, defer: false
        )
        window.isReleasedWhenClosed = false
        window.animationBehavior = .none
        window.contentView = NSHostingView(rootView: page)
        window.setFrameOrigin(TableHost.offScreenOrigin(for: size))
        window.orderFrontRegardless()
        return window
    }

    func textFields(in view: NSView?) -> [NSTextField] {
        var found: [NSTextField] = []
        for child in view?.subviews ?? [] {
            if let field = child as? NSTextField, field.isEditable {
                found.append(field)
            }
            found += textFields(in: child)
        }
        return found
    }

    /// The real form notices a control's change by itself, with no call in
    /// the control, and writes it.
    func testTheFormWritesAChangeByItself() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let window: NSWindow = shown(CourseSettingsView(course: course, session: session))
        defer {
            window.orderOut(nil)
            window.close()
        }
        try await wait("the form is drawn", until: { return !textFields(in: window.contentView).isEmpty })
        course.configuration.hiddenItems = ["Media"]
        try await wait("the file has it", until: { return try onDisk(course)["hidden"] as? [String] == ["Media"] })
        await session.autosave(for: course).untilEverythingIsWritten()
        XCTAssertEqual(try stepCount(), 1)
    }

    /// The real course name field: a keystroke is not written, leaving the
    /// field is.
    func testTypingInTheRealFieldIsWrittenWhenItIsLeft() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let window: NSWindow = shown(CourseSettingsView(course: course, session: session))
        defer {
            window.orderOut(nil)
            window.close()
        }
        try await wait("the form is drawn", until: { return !textFields(in: window.contentView).isEmpty })
        var nameField: NSTextField? = nil
        for field in textFields(in: window.contentView) {
            if field.stringValue == "Introduction to Computer Science" {
                nameField = field
            }
        }
        let field: NSTextField = try XCTUnwrap(nameField)
        XCTAssertTrue(window.makeFirstResponder(field))
        try await Task.sleep(for: .milliseconds(200))
        let editor: NSTextView = try XCTUnwrap(field.currentEditor() as? NSTextView)
        editor.selectAll(nil)
        editor.insertText("Intro", replacementRange: editor.selectedRange())
        try await wait("the model has it", until: { return course.configuration.courseName == "Intro" })
        try await Task.sleep(for: .milliseconds(300))
        await session.autosave(for: course).untilEverythingIsWritten()
        XCTAssertEqual(try stepCount(), 0, "a keystroke was written")

        window.makeFirstResponder(nil)
        try await wait("the file has it", until: { return try onDisk(course)["course_name"] as? String == "Intro" })
        XCTAssertEqual(try stepCount(), 1)
    }
}

/// The course's page as the main window draws it: whichever `Course` the
/// window's model has now, with the page's own session kept (`.id(code)`).
struct PageOfTheFirstCourse: View {

    // MARK: - Stored properties

    let workspace: WorkspaceModel

    let session: CourseSettingsSession

    // MARK: - Body

    var body: some View {
        if let course = workspace.courses.first {
            CourseSettingsView(course: course, session: session)
                .id(course.code)
        }
    }
}

/// Draws every disclosure group open, so a field inside Advanced is in the
/// window without a click.
struct OpenDisclosureGroupStyle: DisclosureGroupStyle {

    // MARK: - Functions

    func makeBody(configuration: Configuration) -> some View {
        VStack(alignment: .leading) {
            configuration.label
            configuration.content
        }
    }
}
