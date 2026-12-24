import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// Bringing in a reference course whose name is taken: one question, asked
/// when the window's own button is pressed, with three answers that each do
/// what they say (#1002). `contracts/shared-rules.json` →
/// `referenceCourses.replacing.question`.
@MainActor
final class ReferenceNameIsTakenTests: XCTestCase {

    // MARK: - Stored properties

    var rootURL: URL = FileManager.default.temporaryDirectory

    /// The school year each of the three windows opens on.
    let year: Int = SchoolYear.startingYear(on: CalendarDay.today())

    // MARK: - Computed properties

    var workingFolderURL: URL {
        return rootURL.appendingPathComponent("workspace", isDirectory: true)
    }

    var coursesDirectoryURL: URL {
        return workingFolderURL.appendingPathComponent("courses", isDirectory: true)
    }

    /// The folder of the course already on the shelf.
    var oldFolder: String {
        return "ICS3U-\(year)"
    }

    var oldURL: URL {
        return coursesDirectoryURL.appendingPathComponent(oldFolder)
    }

    /// Everything directly inside `courses`, hidden names too.
    var namesInCourses: [String] {
        let names: [String]? = try? FileManager.default.contentsOfDirectory(atPath: coursesDirectoryURL.path)
        return (names ?? []).sorted()
    }

    // MARK: - Setting up

    override func setUp() async throws {
        try writeTheWorkingFolder()
        _ = useThrowawayTrail(prefix: "name-is-taken-trail")
    }

    /// A fresh working folder, for the next turn of a loop.
    func setUpAgain() throws {
        TemporaryFolders.unlockAndRemove(rootURL)
        ReferenceStaging.claimedStagingKeys = []
        try writeTheWorkingFolder()
    }

    /// A course being taught, and one kept for reference this school year.
    func writeTheWorkingFolder() throws {
        rootURL = FileManager.default.temporaryDirectory
            .appendingPathComponent("name-is-taken-\(UUID().uuidString)", isDirectory: true)
        try ReferenceReplacerTests.writeCourse(
            at: coursesDirectoryURL.appendingPathComponent("ICS3U"), reference: false, says: "live"
        )
        try Data("#!/bin/bash\n".utf8).write(to: workingFolderURL.appendingPathComponent("preview.sh"))
        try ReferenceReplacerTests.writeCourse(at: oldURL, reference: true, says: "old")
        try Data((
            "{\"course_code\": \"ICS3U\", \"section_numbers\": [1], \"kept_for_reference\": true, "
            + "\"reference_school_year\": \(year), \"deploy_target\": \"local_folder\"}\n"
        ).utf8).write(to: oldURL.appendingPathComponent("course_config.json"))
        ReferenceLock.lock(courseDirectory: oldURL)
        UndoJournalLocation.folderOverride = rootURL.appendingPathComponent("list", isDirectory: true)
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        ReferenceStaging.claimedStagingKeys = []
        TemporaryFolders.unlockAndRemove(rootURL)
    }

    // MARK: - Helpers

    static func questionRules() throws -> [String: Any] {
        return try XCTUnwrap(try ReferenceCreationTests.referenceRules(["replacing", "question"]))
    }

    /// A made group's name as an id, one for one.
    static func place(year: Int?, madeGroup: String?) -> ReferenceShelf.Place {
        if let madeGroup {
            return .made(madeGroup)
        }
        return ReferenceShelf.Place.forYear(year)
    }

    func workspaceShowingTheFolder() -> WorkspaceModel {
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.chooseWorkspace(at: workingFolderURL)
        workspace.reloadCourses()
        return workspace
    }

    func liveCourse(in workspace: WorkspaceModel) throws -> Course {
        for course in workspace.courses {
            if course.code == "ICS3U" {
                return course
            }
        }
        return try XCTUnwrap(nil, "the course being taught is not in the list")
    }

    /// The name a teacher reads for the reference course in `folderName`.
    func shownName(ofFolder folderName: String) -> String? {
        return ReferenceLock.frozenCourseOnDisk(at: coursesDirectoryURL.appendingPathComponent(folderName))?.displayCode
    }

    func steps() throws -> Int {
        let folder: URL = rootURL.appendingPathComponent("list", isDirectory: true)
        if !FileManager.default.fileExists(atPath: folder.path) {
            return 0
        }
        return try UndoJournal(folderURL: folder).read().records.count
    }

    /// A window with Keep a Copy for Reference… up, as the sidebar shows it.
    func keepACopyScreen(
        _ workspace: WorkspaceModel, made: MadeFolders
    ) throws -> ScreenUnderTest {
        let page: KeepACopyPage = KeepACopyPage(course: try liveCourse(in: workspace), made: made)
        let screen: ScreenUnderTest = ScreenUnderTest(showing: page.environment(workspace))
        screen.wait("the sheet is up") { return screen.window.attachedSheet != nil }
        return screen
    }

    /// The question over the window's own sheet, or nil.
    func questionSheet(of screen: ScreenUnderTest) -> NSWindow? {
        return screen.window.attachedSheet?.attachedSheet
    }

    /// Whether `words` are anywhere in the window: a line of its own, or, as
    /// beside a row of the import sheet, inside the name of the row's box.
    func says(_ words: String, on screen: ScreenUnderTest) -> Bool {
        for element in AccessibilityTree(ofWindowTitled: screen.window.title).elements {
            if element.value.contains(words) || element.label.contains(words) || element.title.contains(words) {
                return true
            }
        }
        return false
    }

    /// Presses a button of the question that is up over the sheet, and waits
    /// for the question to go.
    func answerOverTheSheet(_ identifier: String, _ screen: ScreenUnderTest) {
        screen.press(identifier)
        screen.wait("\(identifier) closes the question") { return questionSheet(of: screen) == nil }
    }

    /// Sends a key with no modifiers to `window`.
    func pressKey(_ characters: String, code: UInt16, in window: NSWindow?) throws {
        let window: NSWindow = try XCTUnwrap(window)
        let event: NSEvent = try XCTUnwrap(NSEvent.keyEvent(
            with: .keyDown, location: .zero, modifierFlags: [], timestamp: 0,
            windowNumber: window.windowNumber, context: nil,
            characters: characters, charactersIgnoringModifiers: characters, isARepeat: false, keyCode: code
        ))
        if !window.performKeyEquivalent(with: event) {
            window.sendEvent(event)
        }
    }

    // MARK: - Types

    /// What the sheet handed back.
    @Observable
    final class MadeFolders {

        // MARK: - Stored properties

        var names: [String] = []
        var isShown: Bool = true
    }

    /// The sheet over a window, as the sidebar presents it.
    struct KeepACopyPage: View {

        // MARK: - Stored properties

        let course: Course
        let made: MadeFolders

        // MARK: - Body

        var body: some View {
            @Bindable var made = made
            Color.white
                .sheet(isPresented: $made.isShown) {
                    KeepACopyForReferenceSheet(course: course) { (folderName: String) in
                        made.names.append(folderName)
                    }
                }
        }
    }

    // MARK: - When it is asked

    func testEveryQuestionCase() throws {
        let cases: [[String: Any]] = try XCTUnwrap(
            try ReferenceNameIsTakenTests.questionRules()["cases"] as? [[String: Any]]
        )
        XCTAssertEqual(cases.count, 9, "a case was added or lost")
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            var shelved: [ReferenceCourseRule.Shelved] = []
            for entry in try XCTUnwrap(testCase["shelf"] as? [[String: Any]]) {
                shelved.append(ReferenceCourseRule.Shelved(
                    displayCode: ReferenceCourseRule.shownName(
                        ofCode: try XCTUnwrap(entry["code"] as? String), copyNumber: entry["copyNumber"] as? Int
                    ),
                    schoolYear: entry["year"] as? Int,
                    folderName: try XCTUnwrap(entry["folderName"] as? String),
                    madeGroupID: entry["madeGroup"] as? String
                ))
            }
            let placing: [String: Any] = try XCTUnwrap(testCase["placing"] as? [String: Any])
            let taken: ReferenceCourseRule.TakenName? = ReferenceCourseRule.takenName(
                placing: try XCTUnwrap(placing["code"] as? String),
                in: ReferenceNameIsTakenTests.place(
                    year: placing["year"] as? Int, madeGroup: placing["madeGroup"] as? String
                ),
                among: shelved,
                rowsInTheSheet: (testCase["rowsInTheSheet"] as? Int) ?? 1
            )
            XCTAssertEqual(taken != nil, testCase["asks"] as? Bool, name)
            XCTAssertEqual(taken?.folderName, testCase["inTheWay"] as? String, name)
            XCTAssertEqual(taken?.keepBothAdds, testCase["keepBothAdds"] as? String, name)
        }
    }

    /// One course in the import sheet: its row says nothing of the one on
    /// the shelf. Several: the row keeps the shelf rule's sentence.
    func testOnlyAnImportOfSeveralSaysSoBesideTheRow() {
        let first: ReferenceImportSource.FoundCourse = OlderLayoutImportTests.row("ICD2O-S1-2023-24")
        let other: ReferenceImportSource.FoundCourse = OlderLayoutImportTests.row("ICS4U-S1-2023-24")
        var years: [String: Int?] = [:]
        years[first.id] = .some(2023)
        years[other.id] = .some(2022)
        let shelf: [ReferenceCourseRule.Shelved] = [
            ReferenceCourseRule.Shelved(displayCode: "ICD2O", schoolYear: 2023, folderName: "ICD2O-2023"),
        ]
        let alone: [String: String] = ImportCoursesForReferenceSheet.troubleByCourse(
            courses: [first], ticked: [first.id], years: years, onTheShelf: shelf
        )
        XCTAssertEqual(alone, [:])
        let withAnother: [String: String] = ImportCoursesForReferenceSheet.troubleByCourse(
            courses: [first, other], ticked: [first.id, other.id], years: years, onTheShelf: shelf
        )
        XCTAssertEqual(
            withAnother[first.id],
            ReferenceCourseRule.Trouble.codeAlreadyInThatYear(code: "ICD2O", schoolYear: 2023).sentence
        )
    }

    // MARK: - Keep a Copy for Reference

    /// Nothing is said while the choices are made. The button asks; Return
    /// answers nothing; Escape and Stop leave everything as it was, and the
    /// button asks again.
    func testStopAtKeepACopyMakesNothingAndLeavesTheSheet() throws {
        let workspace: WorkspaceModel = workspaceShowingTheFolder()
        let made: MadeFolders = MadeFolders()
        let screen: ScreenUnderTest = try keepACopyScreen(workspace, made: made)
        defer { screen.close() }
        let namesBefore: [String] = namesInCourses
        let trailBefore: String = ActivityTrail.store.activityText(includingPrompts: true)

        let title: String = screen.window.title
        XCTAssertEqual(AccessibilityTree(ofWindowTitled: title).elements(identifiedAs: "keepACopyProblem").count, 0)
        for route in ["Escape", "Stop"] {
            screen.press("keepACopyButton")
            screen.wait("the question is up, \(route)") { return questionSheet(of: screen) != nil }
            try pressKey("\r", code: 36, in: questionSheet(of: screen))
            XCTAssertNotNil(questionSheet(of: screen), "Return answered the question")
            XCTAssertEqual(made.names, [], "Return made a copy")
            if route == "Escape" {
                try pressKey("\u{1b}", code: 53, in: questionSheet(of: screen))
                screen.wait("Escape closes the question") { return questionSheet(of: screen) == nil }
            } else {
                answerOverTheSheet("replaceReferenceCourseCancel", screen)
            }
            XCTAssertNotNil(screen.window.attachedSheet, "\(route) closed the window that asked")
            XCTAssertEqual(namesInCourses, namesBefore, route)
        }
        XCTAssertEqual(made.names, [])
        XCTAssertEqual(try steps(), 0)
        XCTAssertEqual(ActivityTrail.store.activityText(includingPrompts: true), trailBefore)
    }

    /// Keep Both is the ordinary copy with a number: "ICS3U 2", then
    /// "ICS3U 3". The course already there is untouched, even while it is
    /// busy, and each arrival is one Undo step.
    func testKeepBothAtKeepACopyAddsASecondThenAThird() throws {
        PageCopySourceReads.begin(oldURL)
        defer { PageCopySourceReads.end(oldURL) }
        for (folder, name, stepCount) in [("\(oldFolder)-2", "ICS3U 2", 1), ("\(oldFolder)-3", "ICS3U 3", 2)] {
            let workspace: WorkspaceModel = workspaceShowingTheFolder()
            let made: MadeFolders = MadeFolders()
            let screen: ScreenUnderTest = try keepACopyScreen(workspace, made: made)
            screen.press("keepACopyButton")
            screen.press("replaceReferenceCourseOtherGoAhead")
            screen.wait("both sheets are gone, \(name)") { return screen.window.attachedSheet == nil }
            screen.close()
            XCTAssertEqual(made.names, [folder])
            XCTAssertEqual(shownName(ofFolder: folder), name)
            let settings: CourseConfiguration = try CourseConfiguration(
                contentsOf: coursesDirectoryURL.appendingPathComponent(folder).appendingPathComponent("course_config.json")
            )
            XCTAssertEqual(settings.values["course_code"] as? String, "ICS3U", "the real code changed")
            XCTAssertEqual(ReferenceReplacerTests.whatItSays(oldURL), "old")
            XCTAssertEqual(shownName(ofFolder: oldFolder), "ICS3U")
            XCTAssertEqual(try steps(), stepCount, name)
        }
        XCTAssertFalse(namesInCourses.contains("_backups"), "Keep Both backed something up")

        // One Undo takes the newest away, and nothing else.
        let workingRoot: URL = workingFolderURL
        let journal: UndoJournal = UndoJournal(folderURL: rootURL.appendingPathComponent("list", isDirectory: true))
        _ = journal.undoNewest(resolveRoot: { _ in workingRoot })
        XCTAssertFalse(namesInCourses.contains("\(oldFolder)-3"))
        XCTAssertTrue(namesInCourses.contains("\(oldFolder)-2"))
        XCTAssertEqual(ReferenceReplacerTests.whatItSays(oldURL), "old")
    }

    /// Undo and Redo of a Keep Both, twice round: the second copy goes and
    /// comes back as "ICS3U 2", and the first is never touched.
    func testUndoAndRedoOfKeepBothTwiceRound() throws {
        let workspace: WorkspaceModel = workspaceShowingTheFolder()
        let made: ReferenceCopier.Made = try ReferenceCopier.keepACopy(
            of: try liveCourse(in: workspace), named: "\(oldFolder)-2", schoolYear: year, copyNumber: 2,
            coursesDirectoryURL: coursesDirectoryURL
        )
        let workingRoot: URL = workingFolderURL
        let journal: UndoJournal = UndoJournal(folderURL: rootURL.appendingPathComponent("list", isDirectory: true))
        for round in 1...2 {
            XCTAssertEqual(journal.undoNewest(resolveRoot: { _ in workingRoot }), .undone(seq: 1), "round \(round)")
            XCTAssertFalse(namesInCourses.contains(made.folderName), "round \(round)")
            XCTAssertEqual(journal.redoNewest(resolveRoot: { _ in workingRoot }), .redone(seq: 1), "round \(round)")
            XCTAssertEqual(shownName(ofFolder: made.folderName), "ICS3U 2", "round \(round)")
            XCTAssertEqual(ReferenceReplacerTests.whatItSays(oldURL), "old", "round \(round)")
            XCTAssertEqual(shownName(ofFolder: oldFolder), "ICS3U", "round \(round)")
        }
    }

    /// Replace is refused while the course there is busy, in the sheet, and
    /// the button stays live: pressed again once it is free, Replace replaces.
    func testReplaceAtKeepACopyIsRefusedWhileBusyThenReplaces() throws {
        let workspace: WorkspaceModel = workspaceShowingTheFolder()
        let made: MadeFolders = MadeFolders()
        let screen: ScreenUnderTest = try keepACopyScreen(workspace, made: made)
        defer { screen.close() }
        PageCopySourceReads.begin(oldURL)
        screen.press("keepACopyButton")
        answerOverTheSheet("replaceReferenceCourseGoAhead", screen)
        let title: String = screen.window.title
        screen.wait("the refusal is said") {
            return AccessibilityTree(ofWindowTitled: title).elements(identifiedAs: "keepACopyProblem").count > 0
        }
        PageCopySourceReads.end(oldURL)
        XCTAssertEqual(ReferenceReplacerTests.whatItSays(oldURL), "old")
        XCTAssertEqual(made.names, [])

        screen.press("keepACopyButton")
        screen.press("replaceReferenceCourseGoAhead")
        screen.wait("the sheet is gone") { return screen.window.attachedSheet == nil }
        XCTAssertEqual(made.names, [oldFolder])
        XCTAssertEqual(ReferenceReplacerTests.whatItSays(oldURL), "live")
        XCTAssertEqual(shownName(ofFolder: oldFolder), "ICS3U")
        XCTAssertTrue(FileManager.default.fileExists(
            atPath: coursesDirectoryURL.appendingPathComponent("_backups/\(oldFolder)").path
        ), "no backup was made")
    }

    // MARK: - Import Courses for Reference

    /// The import sheet over one course from another folder, whose pages say
    /// "new". Its year is proposed from when those pages last changed.
    func importScreen(made: MadeFolders, pagesLastChanged: Date? = nil) throws -> ScreenUnderTest {
        let elsewhere: URL = rootURL.appendingPathComponent("Last year").appendingPathComponent("ICS3U")
        try ReferenceReplacerTests.writeCourse(at: elsewhere, reference: false, says: "new")
        try Data("{\"course_code\": \"ICS3U\", \"section_numbers\": [1]}\n".utf8)
            .write(to: elsewhere.appendingPathComponent("course_config.json"))
        if let pagesLastChanged {
            for page in ["section1/index.md", "Lessons/Lesson.md"] {
                try FileManager.default.setAttributes(
                    [.modificationDate: pagesLastChanged], ofItemAtPath: elsewhere.appendingPathComponent(page).path
                )
            }
        }
        let workspace: WorkspaceModel = workspaceShowingTheFolder()
        let sheet: ImportCoursesForReferenceSheet = ImportCoursesForReferenceSheet(chosenURL: elsewhere) { (folders: [String]) in
            made.names.append(contentsOf: folders)
        }
        return ScreenUnderTest(showing: sheet.environment(workspace))
    }

    /// The import sheet over one course from another folder. Stop, then
    /// `answer`; handed back are the folders it said it brought in.
    func importOneCourse(answering answer: String, pagesLastChanged: Date? = nil, says note: String? = nil) throws -> [String] {
        let made: MadeFolders = MadeFolders()
        let screen: ScreenUnderTest = try importScreen(made: made, pagesLastChanged: pagesLastChanged)
        defer { screen.close() }
        let namesBefore: [String] = namesInCourses
        screen.wait("the course was found") {
            return AccessibilityTree(ofWindowTitled: screen.window.title).elements(identifiedAs: "importButton").count == 1
        }
        XCTAssertFalse(says("You already have", on: screen), "something is said beside the row")
        screen.press("importButton")
        screen.answer("replaceReferenceCourseCancel")
        XCTAssertEqual(namesInCourses, namesBefore, "Stop made something")
        screen.press("importButton")
        screen.answer(answer)
        screen.wait("the import has finished") { return !made.names.isEmpty }
        if let note {
            screen.wait("the summary says \(note)") {
                return says(note, on: screen)
            }
        }
        return made.names
    }

    func testKeepBothAtImport() throws {
        let folder: String = try XCTUnwrap(try importOneCourse(answering: "replaceReferenceCourseOtherGoAhead").first)
        XCTAssertNotEqual(folder, oldFolder)
        XCTAssertEqual(shownName(ofFolder: folder), "ICS3U 2")
        XCTAssertEqual(ReferenceReplacerTests.whatItSays(coursesDirectoryURL.appendingPathComponent(folder)), "new")
        XCTAssertEqual(ReferenceReplacerTests.whatItSays(oldURL), "old")
        XCTAssertEqual(try steps(), 1)
    }

    func testReplaceAtImport() throws {
        XCTAssertEqual(try importOneCourse(answering: "replaceReferenceCourseGoAhead"), [oldFolder])
        XCTAssertEqual(ReferenceReplacerTests.whatItSays(oldURL), "new")
        XCTAssertEqual(shownName(ofFolder: oldFolder), "ICS3U")
    }

    /// The words and the buttons a system alert shows.
    func wordsAndButtons(in alert: NSWindow) -> (words: [String], buttons: [NSButton]) {
        var words: [String] = []
        var buttons: [NSButton] = []
        var waiting: [NSView] = []
        if let content = alert.contentView {
            waiting.append(content)
        }
        while !waiting.isEmpty {
            let view: NSView = waiting.removeFirst()
            if view.isHidden {
                continue
            }
            if let field = view as? NSTextField {
                words.append(field.stringValue)
            }
            if let button = view as? NSButton {
                buttons.append(button)
            }
            waiting.append(contentsOf: view.subviews)
        }
        return (words: words, buttons: buttons)
    }

    /// The disk fills as the two courses change places: a message of its own
    /// over the sheet, never the sheet headed "Imported", and afterwards the
    /// choices again (`whenTheDiskFills.withReplace`, ruling 221.11).
    /// MUST FAIL with the stage set to done as well.
    func testAReplaceStoppedByAFullDiskHasAMessageOfItsOwn() throws {
        let made: MadeFolders = MadeFolders()
        let screen: ScreenUnderTest = try importScreen(made: made)
        defer { screen.close() }
        let staged: String = ReferenceStaging.stagingName(for: oldFolder)
        UndoKillPoints.exclusiveRenameFails = { (from: String, _: String) in
            return (from as NSString).lastPathComponent == staged ? ENOSPC : nil
        }
        defer { UndoKillPoints.exclusiveRenameFails = nil }
        screen.wait("the course was found") {
            return AccessibilityTree(ofWindowTitled: screen.window.title).elements(identifiedAs: "importButton").count == 1
        }
        screen.press("importButton")
        screen.answer("replaceReferenceCourseGoAhead")
        // The question's own panel may still be going: the message is up once
        // its title is.
        screen.wait("the message is up") {
            guard let sheet = screen.window.attachedSheet else {
                return false
            }
            return wordsAndButtons(in: sheet).words.contains("ICS3U was not imported.")
        }

        let alert: NSWindow = try XCTUnwrap(screen.window.attachedSheet)
        let shown: (words: [String], buttons: [NSButton]) = wordsAndButtons(in: alert)
        let texts: [String] = shown.words
        let buttons: [NSButton] = shown.buttons
        XCTAssertTrue(texts.contains(
            "The disk is full. Make some room and import the course again.\n\nThe ICS3U you already have is as it was."
        ), "\(texts)")
        XCTAssertNotNil(AlertIconShownTests.icon(in: alert))
        XCTAssertEqual(buttons.count, 1)
        XCTAssertEqual(buttons.first?.title, "OK")
        XCTAssertFalse(says(ReferenceImportWording.whereTheyAre, on: screen), "the finished sheet is shown as well")

        buttons.first?.performClick(nil)
        screen.wait("the message is gone") { return screen.window.attachedSheet == nil }
        XCTAssertFalse(says(ReferenceImportWording.whereTheyAre, on: screen), "the finished sheet follows it")
        XCTAssertEqual(AccessibilityTree(ofWindowTitled: screen.window.title).elements(identifiedAs: "importButton").count, 1)
        XCTAssertEqual(ReferenceReplacerTests.whatItSays(oldURL), "old")
        XCTAssertEqual(made.names, [])
        // The list may note a step that stopped; there is none to undo.
        let folder: URL = workingFolderURL
        XCTAssertEqual(
            UndoJournal(folderURL: rootURL.appendingPathComponent("list", isDirectory: true)).undoNewest(resolveRoot: { _ in folder }),
            .nothingToUndo
        )

        // With room made, the same button does it.
        UndoKillPoints.exclusiveRenameFails = nil
        screen.press("importButton")
        screen.answer("replaceReferenceCourseGoAhead")
        screen.wait("the import has finished") { return !made.names.isEmpty }
        XCTAssertEqual(ReferenceReplacerTests.whatItSays(oldURL), "new")
    }

    // MARK: - A course that came or went since the window was drawn

    /// The course in the way was deleted in the Finder while the window was
    /// up. There is nothing to ask about: the copy is made, under the name
    /// that is free again. (Before: "Only a course kept for reference can be
    /// replaced…", at every press.)
    func testACourseGoneFromDiskIsNotAskedAboutAtKeepACopy() throws {
        let workspace: WorkspaceModel = workspaceShowingTheFolder()
        let made: MadeFolders = MadeFolders()
        let screen: ScreenUnderTest = try keepACopyScreen(workspace, made: made)
        defer { screen.close() }
        TemporaryFolders.unlockAndRemove(oldURL)

        screen.press("keepACopyButton")

        screen.wait("the sheet is gone") { return screen.window.attachedSheet == nil }
        XCTAssertEqual(made.names, [oldFolder])
        XCTAssertEqual(shownName(ofFolder: oldFolder), "ICS3U")
        XCTAssertEqual(ReferenceReplacerTests.whatItSays(oldURL), "live")
    }

    func testACourseGoneFromDiskIsNotAskedAboutAtImport() throws {
        let made: MadeFolders = MadeFolders()
        let screen: ScreenUnderTest = try importScreen(made: made)
        defer { screen.close() }
        TemporaryFolders.unlockAndRemove(oldURL)

        screen.press("importButton")

        screen.wait("the import has finished") { return !made.names.isEmpty }
        XCTAssertEqual(made.names, [oldFolder])
        XCTAssertEqual(shownName(ofFolder: oldFolder), "ICS3U")
    }

    /// Another window kept the course after this one read the folder: the
    /// question is asked about what is on disk, not what this window listed.
    func testACourseThatArrivedSinceIsAskedAbout() throws {
        let aside: URL = rootURL.appendingPathComponent("aside")
        ReferenceLock.clearLock(at: oldURL)
        try FileManager.default.moveItem(at: oldURL, to: aside)
        let workspace: WorkspaceModel = workspaceShowingTheFolder()
        let made: MadeFolders = MadeFolders()
        let screen: ScreenUnderTest = try keepACopyScreen(workspace, made: made)
        defer { screen.close() }
        try FileManager.default.moveItem(at: aside, to: oldURL)

        screen.press("keepACopyButton")
        screen.press("replaceReferenceCourseOtherGoAhead")

        screen.wait("the sheet is gone") { return screen.window.attachedSheet == nil }
        XCTAssertEqual(made.names, ["\(oldFolder)-2"])
        XCTAssertEqual(shownName(ofFolder: "\(oldFolder)-2"), "ICS3U 2")
        XCTAssertEqual(ReferenceReplacerTests.whatItSays(oldURL), "old")
    }

    /// "in Other" for the group with no school year alone, under whatever name
    /// the teacher gave it: a group the teacher made keeps "for" (ruling
    /// 209.24J).
    func testACourseWithNoSchoolYearIsInItsGroup() async throws {
        let wording: [String: Any] = try XCTUnwrap(
            try ReferenceReplacerTests.replacingRules()["wording"] as? [String: Any]
        )
        ReferenceLock.clearLock(at: oldURL)
        try Data((
            "{\"course_code\": \"ICS3U\", \"section_numbers\": [1], \"kept_for_reference\": true, "
            + "\"deploy_target\": \"local_folder\"}\n"
        ).utf8).write(to: oldURL.appendingPathComponent("course_config.json"))
        try FileManager.default.createDirectory(
            at: coursesDirectoryURL.appendingPathComponent(".internal"), withIntermediateDirectories: true
        )
        let arrangements: [(shelf: String, key: String, group: String)] = [
            (shelf: "{\"version\": 1}", key: "titleInNoYear", group: "Other"),
            (shelf: "{\"version\": 1, \"noYearGroupName\": \"Older courses\"}", key: "titleInNoYear", group: "Older courses"),
            (
                shelf: "{\"version\": 1, \"groups\": [{\"id\": \"g1\", \"name\": \"Robotics\"}], "
                    + "\"placements\": {\"\(oldFolder)\": \"g1\"}}",
                key: "title", group: "Robotics"
            ),
        ]
        for arrangement in arrangements {
            try Data(arrangement.shelf.utf8)
                .write(to: ReferenceShelfStore.fileURL(inCoursesDirectory: coursesDirectoryURL))
            let asked: ReferenceReplacer.NameIsTaken? = await ReferenceReplacer.question(
                about: ReferenceCourseRule.TakenName(folderName: oldFolder, keepBothAdds: "ICS3U 2"),
                coursesDirectoryURL: coursesDirectoryURL
            )
            let expected: String = try XCTUnwrap(wording[arrangement.key] as? String)
                .replacingOccurrences(of: "{course}", with: "ICS3U")
                .replacingOccurrences(of: "{group}", with: arrangement.group)
            XCTAssertEqual(asked?.question.title, expected)
        }
    }

    /// The summary of an import that replaced a course names the group as
    /// the sidebar does, also when the teacher renamed the no-year group.
    func testTheImportSummaryNamesTheGroupAsTheTeacherDid() throws {
        try FileManager.default.createDirectory(
            at: coursesDirectoryURL.appendingPathComponent(".internal"), withIntermediateDirectories: true
        )
        try Data("{\"version\": 1, \"noYearGroupName\": \"From colleagues\"}".utf8)
            .write(to: ReferenceShelfStore.fileURL(inCoursesDirectory: coursesDirectoryURL))
        ReferenceLock.clearLock(at: oldURL)
        try Data((
            "{\"course_code\": \"ICS3U\", \"section_numbers\": [1], \"kept_for_reference\": true, "
            + "\"deploy_target\": \"local_folder\"}\n"
        ).utf8).write(to: oldURL.appendingPathComponent("course_config.json"))
        ReferenceLock.lock(courseDirectory: oldURL)

        let folders: [String] = try importOneCourse(
            answering: "replaceReferenceCourseGoAhead",
            pagesLastChanged: Date(timeIntervalSince1970: 0),
            says: ReferenceReplaceWording.replacedNote(course: "ICS3U", group: "From colleagues", folder: oldFolder)
        )
        XCTAssertEqual(folders, [oldFolder])
    }

    // MARK: - A course that changed while the question was up

    /// What another window, or the Finder, did to the course in the way
    /// while the question was up.
    func changeTheCourseInTheWay(_ change: String) throws {
        TemporaryFolders.unlockAndRemove(oldURL)
        if change == "replaced" {
            try ReferenceReplacerTests.writeCourse(at: oldURL, reference: true, says: "old")
            try Data((
                "{\"course_code\": \"ICS3U\", \"section_numbers\": [1], \"kept_for_reference\": true, "
                + "\"reference_school_year\": \(year), \"deploy_target\": \"local_folder\"}\n"
            ).utf8).write(to: oldURL.appendingPathComponent("course_config.json"))
        }
        if change == "renamed" {
            try ReferenceReplacerTests.writeCourse(
                at: coursesDirectoryURL.appendingPathComponent("\(oldFolder)-9"), reference: true, says: "old"
            )
        }
    }

    /// Whether the window says that the course asked about is no longer the
    /// one in the way.
    func saysItIsNotInTheWay(_ screen: ScreenUnderTest) -> Bool {
        return says(ReferenceReplaceWording.notTheCourseInTheWay(course: "ICS3U"), on: screen)
    }

    /// Replace answered about a course that is no longer that course makes
    /// nothing, and says so (`replacing.twoAtOnce`): New Course.
    func testReplaceOfACourseThatChangedMakesNothingInTheWizard() throws {
        for change in ["gone", "renamed", "replaced"] {
            try setUpAgain()
            let workspace: WorkspaceModel = workspaceShowingTheFolder()
            try writeAStandInSetup()
            let creator: NewCourseCreator = NewCourseCreator()
            let wizard: NewCourseWizardView = NewCourseWizardView(
                creator: creator, courseCode: "ICS3U", startsForReference: true
            )
            let screen: ScreenUnderTest = ScreenUnderTest(showing: wizard.environment(workspace))
            screen.press("createCourseButton")
            screen.wait("the question is up") { return screen.window.attachedSheet != nil }
            try changeTheCourseInTheWay(change)
            let namesBefore: [String] = namesInCourses
            screen.answer("replaceReferenceCourseGoAhead")
            screen.wait("it is said, \(change)") { return saysItIsNotInTheWay(screen) }
            screen.wait("no run is going, \(change)") { return !creator.isCreating }
            screen.close()
            XCTAssertNil(creator.madeReferenceFolderName, change)
            XCTAssertEqual(namesInCourses, namesBefore, change)
        }
    }

    /// The same, for an import of one course.
    func testReplaceOfACourseThatChangedMakesNothingAtImport() throws {
        for change in ["gone", "renamed", "replaced"] {
            try setUpAgain()
            let made: MadeFolders = MadeFolders()
            let screen: ScreenUnderTest = try importScreen(made: made)
            screen.press("importButton")
            screen.wait("the question is up") { return screen.window.attachedSheet != nil }
            try changeTheCourseInTheWay(change)
            let namesBefore: [String] = namesInCourses
            screen.answer("replaceReferenceCourseGoAhead")
            screen.wait("it is said, \(change)") { return saysItIsNotInTheWay(screen) }
            screen.close()
            XCTAssertEqual(made.names, [], change)
            XCTAssertEqual(namesInCourses, namesBefore, change)
        }
    }

    /// The same, at Keep a Copy for Reference.
    func testReplaceOfACourseThatChangedMakesNothingAtKeepACopy() throws {
        for change in ["gone", "renamed", "replaced"] {
            try setUpAgain()
            let made: MadeFolders = MadeFolders()
            let screen: ScreenUnderTest = try keepACopyScreen(workspaceShowingTheFolder(), made: made)
            screen.press("keepACopyButton")
            screen.wait("the question is up") { return questionSheet(of: screen) != nil }
            try changeTheCourseInTheWay(change)
            let namesBefore: [String] = namesInCourses
            answerOverTheSheet("replaceReferenceCourseGoAhead", screen)
            screen.wait("it is said, \(change)") { return saysItIsNotInTheWay(screen) }
            screen.close()
            XCTAssertEqual(made.names, [], change)
            XCTAssertEqual(namesInCourses, namesBefore, change)
        }
    }

    // MARK: - New Course

    /// Create Reference Course asks, over the wizard; Stop leaves it as it
    /// was, with nothing made and nothing said.
    func testCreateReferenceCourseAsksAndStopMakesNothing() throws {
        let workspace: WorkspaceModel = workspaceShowingTheFolder()
        let wizard: NewCourseWizardView = NewCourseWizardView(courseCode: "ICS3U", startsForReference: true)
        let screen: ScreenUnderTest = ScreenUnderTest(showing: wizard.environment(workspace))
        defer { screen.close() }
        let namesBefore: [String] = namesInCourses
        screen.wait("the wizard is drawn") {
            return AccessibilityTree(ofWindowTitled: screen.window.title).elements(identifiedAs: "createCourseButton").count == 1
        }
        XCTAssertEqual(
            AccessibilityTree(ofWindowTitled: screen.window.title).elements(identifiedAs: "courseCodeWarning").count, 0,
            "something is said beside the code"
        )
        for _ in 1...2 {
            screen.press("createCourseButton")
            screen.answer("replaceReferenceCourseCancel")
            XCTAssertEqual(namesInCourses, namesBefore)
        }
        PageCopySourceReads.begin(oldURL)
        defer { PageCopySourceReads.end(oldURL) }
        screen.press("createCourseButton")
        screen.answer("replaceReferenceCourseGoAhead")
        XCTAssertEqual(namesInCourses, namesBefore, "a replace that must wait began to make the course")
        XCTAssertEqual(ReferenceReplacerTests.whatItSays(oldURL), "old")
    }

    /// A setup that writes what the real one does, in the folder it is given.
    func writeAStandInSetup() throws {
        try Data("""
        #!/bin/bash
        while [ $# -gt 0 ]; do
            if [ "$1" = "--reference-staging-folder" ]; then name="$2"; fi
            shift
        done
        course="$(dirname "$0")/courses/$name"
        mkdir -p "$course/section1" "$course/Lessons" "$course/Media"
        printf -- '---\\ntitle: Front\\n---\\nnew\\n' > "$course/section1/index.md"
        printf -- '---\\ntitle: Variables\\n---\\nA page.\\n' > "$course/Lessons/Variables.md"
        echo "\(ReferenceCreation.pagesInstalledMarker): 1 page"
        """.utf8).write(to: workingFolderURL.appendingPathComponent("setup.sh"))
    }

    /// Create Reference Course, then `answer`, with a stand-in setup that
    /// writes what the real one does. Waits for the course, or for the
    /// reason there is none, and hands back the folder it was given.
    func createInTheWizard(answering answer: String) throws -> String? {
        let workspace: WorkspaceModel = workspaceShowingTheFolder()
        try writeAStandInSetup()
        let creator: NewCourseCreator = NewCourseCreator()
        let wizard: NewCourseWizardView = NewCourseWizardView(
            creator: creator, courseCode: "ICS3U", startsForReference: true
        )
        let screen: ScreenUnderTest = ScreenUnderTest(showing: wizard.environment(workspace))
        defer { screen.close() }
        screen.press("createCourseButton")
        screen.answer(answer)
        screen.wait("the course is made, or refused") {
            return creator.madeReferenceFolderName != nil || creator.preparationProblem != nil
                || creator.finishingProblem != nil
        }
        XCTAssertNil(creator.preparationProblem)
        XCTAssertNil(creator.finishingProblem)
        return creator.madeReferenceFolderName
    }

    /// Keep Both pressed in the wizard makes "ICS3U 2" and leaves the first.
    func testKeepBothPressedInTheWizard() throws {
        XCTAssertEqual(try createInTheWizard(answering: "replaceReferenceCourseOtherGoAhead"), "\(oldFolder)-2")
        XCTAssertEqual(shownName(ofFolder: "\(oldFolder)-2"), "ICS3U 2")
        XCTAssertEqual(ReferenceReplacerTests.whatItSays(oldURL), "old")
        XCTAssertEqual(try steps(), 1)
    }

    /// Replace pressed in the wizard puts the new course in the old one's
    /// place, once that one is backed up.
    func testReplacePressedInTheWizard() throws {
        XCTAssertEqual(try createInTheWizard(answering: "replaceReferenceCourseGoAhead"), oldFolder)
        XCTAssertEqual(shownName(ofFolder: oldFolder), "ICS3U")
        XCTAssertEqual(ReferenceReplacerTests.whatItSays(oldURL), "new")
        XCTAssertTrue(FileManager.default.fileExists(
            atPath: coursesDirectoryURL.appendingPathComponent("_backups/\(oldFolder)").path
        ), "no backup was made")
        XCTAssertEqual(try steps(), 1)
    }

    /// Keep Both in the wizard, in a group the teacher made: the new course
    /// is "ICS3U 2" in that group. With no answer the act refuses the clash.
    func testKeepBothInTheWizardLandsInTheGroupChosen() throws {
        try FileManager.default.createDirectory(
            at: coursesDirectoryURL.appendingPathComponent(".internal"), withIntermediateDirectories: true
        )
        try Data((
            "{\"version\": 1, \"groups\": [{\"id\": \"g-00000001\", \"name\": \"From colleagues\"}], "
            + "\"placements\": {\"\(oldFolder)\": \"g-00000001\"}}"
        ).utf8).write(to: ReferenceShelfStore.fileURL(inCoursesDirectory: coursesDirectoryURL))
        let shelved: [ReferenceCourseRule.Shelved] = [ReferenceCourseRule.Shelved(
            displayCode: "ICS3U", schoolYear: year, folderName: oldFolder, madeGroupID: "g-00000001"
        )]
        XCTAssertThrowsError(try ReferenceCreation.prepare(
            configuration: ["course_code": "ICS3U", "section_numbers": [1]], schoolYear: year,
            coursesDirectoryURL: coursesDirectoryURL, existingFolderNames: ["ICS3U", oldFolder],
            shelved: shelved, madeGroupID: "g-00000001"
        ))
        let prepared: ReferenceCreation.Prepared = try ReferenceCreation.prepare(
            configuration: ["course_code": "ICS3U", "section_numbers": [1]], schoolYear: year,
            coursesDirectoryURL: coursesDirectoryURL, existingFolderNames: ["ICS3U", oldFolder],
            shelved: shelved, answer: .keepBoth, madeGroupID: "g-00000001"
        )
        XCTAssertNil(prepared.replacing)
        try ReferenceCreationTests.writeWhatSetupWrites(into: prepared.stagingURL, withPages: true)
        let made: ReferenceCopier.Made = try ReferenceCreation.finish(
            prepared, setupSucceeded: true, wasStopped: false,
            transcript: "📖 \(ReferenceCreation.pagesInstalledMarker): 1 page"
        )
        XCTAssertEqual(made.folderName, "\(oldFolder)-2")
        XCTAssertEqual(made.displayCode, "ICS3U 2")
        XCTAssertEqual(shownName(ofFolder: made.folderName), "ICS3U 2")
        let arrangement: ReferenceShelf.Arrangement = ReferenceShelfStore.read(
            inCoursesDirectory: coursesDirectoryURL
        ).arrangement
        XCTAssertEqual(arrangement.placements[made.folderName], "g-00000001")
        XCTAssertEqual(ReferenceReplacerTests.whatItSays(oldURL), "old")
        XCTAssertEqual(try steps(), 1)
    }
}
