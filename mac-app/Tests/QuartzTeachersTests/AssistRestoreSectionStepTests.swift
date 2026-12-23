import AppKit
import XCTest
@testable import QuartzTeachers

/// #899 M6 (Round 27 number 1): the assistant window's "Restore Section 2"
/// acts at once, with no question first, and is ONE Undo step through
/// `UndoRestoreSectionStep`, named "Undo Restore Section" in the Edit menu;
/// the window's line afterwards ends "To take this back, choose Edit >
/// Undo." The restore itself is the window's own, as before: the section's
/// folder and the section's lines on the shared pages, nothing outside the
/// folder. Also the trail line for steps that join a folder's list from the
/// no-folder list (M5's set-aside cases, Round 30).
@MainActor
final class AssistRestoreSectionStepTests: XCTestCase {

    // MARK: - Stored properties

    var listFolder: URL = FileManager.default.temporaryDirectory

    var fixtures: [OneSectionFixture] = []

    static let timetable: String = ".internal/timetable/section2.json"

    // MARK: - Setting up

    override func setUp() async throws {
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("assist-restore-section-list-\(UUID().uuidString)", isDirectory: true)
        UndoJournalLocation.folderOverride = listFolder
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        for fixture in fixtures {
            fixture.tearDown()
        }
        fixtures = []
        try? FileManager.default.removeItem(at: listFolder)
    }

    // MARK: - Helpers

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    func root(_ fixture: OneSectionFixture) -> URL {
        return fixture.coursesDirectoryURL.deletingLastPathComponent()
    }

    /// A course backed up as a conversation's copy is, then changed during
    /// the conversation: Section 2's page rewritten, its key flipped on the
    /// outline, and its class dates moved (a file outside the section's
    /// folder, which the window's restore leaves as it is).
    func makeCourse() async throws -> (fixture: OneSectionFixture, item: BackupItem) {
        let fixture: OneSectionFixture = try OneSectionFixture()
        fixtures.append(fixture)
        try fixture.write("{\"days\":[\"2025-09-04\"]}", to: fixture.outside(AssistRestoreSectionStepTests.timetable))
        let item: BackupItem = try await fixture.backUp()

        try fixture.write("changed in the conversation", to: fixture.page(in: 2))
        try fixture.write(
            "---\ntitle: Course Outline\npublishForSection1: false\npublishForSection2: true\n---\nThe outline every section shares.",
            to: fixture.outlineURL
        )
        try fixture.write("{\"days\":[\"2026-09-03\"]}", to: fixture.outside(AssistRestoreSectionStepTests.timetable))
        return (fixture, item)
    }

    @discardableResult
    func restore(_ made: (fixture: OneSectionFixture, item: BackupItem)) throws -> CourseRestorer.SectionPutBack {
        return try CourseRestorer.restoreSectionSayingWhatWasKept(
            2, from: made.item, coursesDirectoryURL: made.fixture.coursesDirectoryURL
        )
    }

    func stepsOnTheList() throws -> [UndoStepRecord] {
        return try journal().read().stepsOnTheList
    }

    func undo(_ fixture: OneSectionFixture) -> UndoOutcome {
        let workingRoot: URL = root(fixture)
        return journal().undoNewest(resolveRoot: { _ in workingRoot }, places: UndoMemoryPlaces())
    }

    func redo(_ fixture: OneSectionFixture) -> UndoOutcome {
        let workingRoot: URL = root(fixture)
        return journal().redoNewest(resolveRoot: { _ in workingRoot }, places: UndoMemoryPlaces())
    }

    /// The zips a teacher sees in Backups and Archived: every `.zip` under
    /// `courses/_backups` but those in the hidden held place.
    func zipsInBackupsAndArchived(_ fixture: OneSectionFixture) -> Int {
        let backups: URL = fixture.coursesDirectoryURL.appendingPathComponent("_backups")
        guard let walker = FileManager.default.enumerator(at: backups, includingPropertiesForKeys: nil) else {
            return 0
        }
        var count: Int = 0
        while let entry = walker.nextObject() as? URL {
            if entry.pathExtension == "zip" && !entry.path.contains("/.plantoir-undo-held/") {
                count += 1
            }
        }
        return count
    }

    /// A window that is never shown.
    func aWindow() -> NSWindow {
        let window: NSWindow = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 200, height: 100),
            styleMask: [.titled], backing: .buffered, defer: true
        )
        window.isReleasedWhenClosed = false
        return window
    }

    func source(_ relativePath: String) throws -> String {
        let testFile: URL = URL(fileURLWithPath: #filePath)
        let appFolder: URL = testFile
            .deletingLastPathComponent()
            .deletingLastPathComponent()
            .deletingLastPathComponent()
            .appendingPathComponent("QuartzTeachers")
        return try String(contentsOf: appFolder.appendingPathComponent(relativePath), encoding: .utf8)
    }

    // MARK: - Tests: the button

    /// (1) The button reads "Restore Section 2", with no ellipsis, and acts
    /// at once: the window asks no question before it. MUST FAIL with the
    /// question kept.
    func testTheButtonRestoresAtOnceWithNoQuestion() throws {
        XCTAssertEqual(AssistSectionRestore.buttonTitle(sectionNumber: 2), "Restore Section 2")

        let window: String = try source("Views/Assist/AssistWindowView.swift")
        XCTAssertFalse(window.contains("assistConfirmRestoreButton"), "the window asks no question first")
        XCTAssertFalse(window.contains("isConfirmingRestore"), "no question is waiting to be shown")
        guard let buttonAt = window.range(of: "Button(AssistSectionRestore.buttonTitle(sectionNumber: session.sectionNumber)) {") else {
            XCTFail("the banner's button is not where it was")
            return
        }
        let afterTheButton: Substring = window[buttonAt.upperBound...]
        let firstLine: String = afterTheButton.split(separator: "\n", maxSplits: 2)[0].trimmingCharacters(in: .whitespaces)
        XCTAssertEqual(firstLine, "session.restoreSection()", "the click restores the section, nothing between")
    }

    // MARK: - Tests: the step

    /// (2) One step on the list, the section's `replaceContents` first, then
    /// the shared page; Edit ▸ Undo names it "Undo Restore Section". MUST
    /// FAIL with the restore written plainly, as before.
    func testTheRestoreIsOneStepNamedUndoRestoreSection() async throws {
        let made = try await makeCourse()

        try restore(made)

        let steps: [UndoStepRecord] = try stepsOnTheList()
        XCTAssertEqual(steps.count, 1, "one step, never two or none")
        let step: UndoStep = try XCTUnwrap(steps.first).step
        XCTAssertEqual(step.action?.key, UndoRestoreSectionStep.assistantWindowActionKey)
        XCTAssertEqual(step.section, 2)
        XCTAssertEqual(step.holds, "section")
        let first: UndoOp = try XCTUnwrap(step.ops.first)
        XCTAssertEqual(first.knownKind, .replaceContents)
        XCTAssertEqual(first.path, "courses/ICS3U/section2")
        XCTAssertEqual(first.outside, UndoReplaceContents.outsidePaths(courseCode: "ICS3U", section: 2))
        var pagePaths: [String] = []
        var index: Int = 0
        for op in step.ops {
            if index > 0 {
                pagePaths.append(op.path ?? "")
            }
            index += 1
        }
        XCTAssertEqual(pagePaths, ["courses/ICS3U/Course Outline.md"], "the shared page whose line came back")
        let front: UndoMenuFront = UndoMenuFront(
            workingFolderPath: UndoMenuFront.canonicalFolderPath(of: root(made.fixture)), courseCode: "ICS3U"
        )
        XCTAssertEqual(UndoMenuTitles.name(of: step, classNoun: ClassNoun.class), "Restore Section")
        XCTAssertTrue(UndoMenuTitles.title(.backward, of: step, front: front).hasPrefix("Undo Restore Section"))
        XCTAssertTrue(UndoMenuTitles.title(.forward, of: step, front: front).hasPrefix("Redo Restore Section"))
    }

    /// (3) Edit ▸ Undo puts the course back byte for byte as it was before
    /// the click (the section's page, the outline's line), and Redo puts
    /// the restore back byte for byte. The class dates outside the folder
    /// stay as the conversation left them throughout. MUST FAIL with the
    /// shared pages left out of the step.
    func testUndoPutsTheSectionBackAsItWasAndRedoRestoresAgain() async throws {
        let made = try await makeCourse()
        let asItWas: [String: Data] = try OneSectionFixture.snapshot(of: made.fixture.courseURL)
        try restore(made)
        let restored: [String: Data] = try OneSectionFixture.snapshot(of: made.fixture.courseURL)
        XCTAssertNotEqual(restored, asItWas, "the restore changed the section")
        XCTAssertEqual(
            restored[AssistRestoreSectionStepTests.timetable], asItWas[AssistRestoreSectionStepTests.timetable],
            "the window's restore leaves the files outside the section as they are"
        )
        let seq: Int = try XCTUnwrap(try stepsOnTheList().first).step.seq

        XCTAssertEqual(undo(made.fixture), .undone(seq: seq))
        XCTAssertEqual(try OneSectionFixture.snapshot(of: made.fixture.courseURL), asItWas, "exactly as before the click")

        XCTAssertEqual(redo(made.fixture), .redone(seq: seq))
        XCTAssertEqual(try OneSectionFixture.snapshot(of: made.fixture.courseURL), restored, "the restore again")
    }

    /// The two zips Plantoir made for the step are hidden in the held place
    /// and deleted once the step leaves the list; nothing is added to
    /// Archived or Backups.
    func testTheStepsZipsAreHeldAndReleasedWhenTheStepGoes() async throws {
        let made = try await makeCourse()
        let backupsBefore: Int = zipsInBackupsAndArchived(made.fixture)

        try restore(made)

        let step: UndoStep = try XCTUnwrap(try stepsOnTheList().first).step
        let op: UndoOp = try XCTUnwrap(step.ops.first)
        let before: String = try XCTUnwrap(op.contentsBefore?.zip)
        let after: String = try XCTUnwrap(op.contentsAfter?.zip)
        XCTAssertTrue(UndoHeldByZip.isInTheHeldPlace(before), "before is held, never in Archived")
        XCTAssertTrue(UndoHeldByZip.isInTheHeldPlace(after), "after is held, never in Backups")
        XCTAssertEqual(zipsInBackupsAndArchived(made.fixture), backupsBefore, "nothing new in Backups or Archived")
        let workingRoot: URL = root(made.fixture)
        let named: Set<String> = try XCTUnwrap(UndoHeldByZip.zipsTheListMayNeed(root: workingRoot, journal: journal()))
        XCTAssertTrue(named.contains(UndoPlacePath.url(root: workingRoot, relative: before).standardizedFileURL.path))

        UndoHeldByZip.releaseZipsInTheHeldPlace(of: step, root: workingRoot)

        XCTAssertFalse(FileManager.default.fileExists(atPath: UndoPlacePath.join(root: workingRoot.path, relative: before)))
        XCTAssertFalse(FileManager.default.fileExists(atPath: UndoPlacePath.join(root: workingRoot.path, relative: after)))
    }

    // MARK: - Tests: what the window says

    /// (4) The window's line afterwards ends "To take this back, choose
    /// Edit > Undo." MUST FAIL with the line as it was.
    func testTheDoneLineEndsWithEditUndo() {
        let ending: String = "To take this back, choose Edit > Undo."
        XCTAssertTrue(AssistSectionRestore.doneMessage(courseCode: "ICS3U", sectionNumber: 2).hasSuffix(" " + ending))
        XCTAssertTrue(
            AssistSectionRestore.doneMessage(courseCode: "ICS3U", sectionNumber: 2, settingsNotPutBack: 2).hasSuffix(" " + ending)
        )
    }

    // MARK: - Tests: the window Edit ▸ Undo reads

    /// The review's MEDIUM: with two working folders open and the
    /// assistant window of B in front of A's window, Edit ▸ Undo acts on B,
    /// the assistant's own folder, as the sentence it shows promises. MUST
    /// FAIL with assistant windows left out of the one rule.
    func testWithTheAssistantInFrontEditUndoActsOnItsOwnFolder() throws {
        let folderA: URL = FileManager.default.temporaryDirectory.appendingPathComponent("assist-front-A-\(UUID().uuidString)")
        let folderB: URL = FileManager.default.temporaryDirectory.appendingPathComponent("assist-front-B-\(UUID().uuidString)")
        let windowOfA: NSWindow = aWindow()
        let windowOfB: NSWindow = aWindow()
        let assistantOfB: NSWindow = aWindow()
        let mainWindows: [UndoMenuFolderWindow] = [
            UndoMenuFolderWindow(window: windowOfA, front: UndoMenuFront(
                workingFolderPath: UndoMenuFront.canonicalFolderPath(of: folderA), courseCode: "ICS3U"
            )),
            UndoMenuFolderWindow(window: windowOfB, front: UndoMenuFront(
                workingFolderPath: UndoMenuFront.canonicalFolderPath(of: folderB), courseCode: "ICS4U"
            )),
        ]
        UndoMenuAssistantWindows.register(assistantOfB, workingFolderURL: folderB, courseCode: "ICS4U")
        defer { UndoMenuAssistantWindows.forget(assistantOfB) }
        let assistants: [UndoMenuFolderWindow] = UndoMenuState.folderWindows(
            models: [], assistantWindows: UndoMenuAssistantWindows.open, withCourses: true
        )
        var every: [UndoMenuFolderWindow] = mainWindows
        for assistant in assistants {
            every.append(assistant)
        }

        let front: UndoMenuFront = UndoMenuState.frontmost(
            orderedWindows: [assistantOfB, windowOfA, windowOfB], folderWindows: every
        )

        XCTAssertEqual(front.workingFolderPath, UndoMenuFront.canonicalFolderPath(of: folderB), "the assistant's own folder")
        XCTAssertEqual(front.courseCode, "ICS4U")
    }

    /// The review's L3: the restore runs off the main actor, and the button
    /// is greyed while it runs. MUST FAIL with the restore on the main actor.
    func testTheRestoreRunsOffTheMainActorWithTheButtonGreyed() async throws {
        let made = try await makeCourse()
        let ready: AssistSectionRestore.ReadyToRestore = try AssistSectionRestore.checkBeforeRestoring(
            backupURL: made.item.fileURL, courseCode: "ICS3U", sectionNumber: 2,
            coursesDirectoryURL: made.fixture.coursesDirectoryURL
        )
        let seen: ThreadSeen = ThreadSeen()
        let hooks: CourseRestorer.SectionSwapHooks = CourseRestorer.SectionSwapHooks(
            move: { (source: URL, destination: URL) throws in
                try FileManager.default.moveItem(at: source, to: destination)
            },
            reached: { (point: CourseRestorer.SwapPoint) throws in
                if point == .staged {
                    seen.record(Thread.isMainThread)
                }
            }
        )

        _ = try await AssistSectionRestore.restoreOffTheMainActor(ready, sectionNumber: 2, hooks: hooks)

        XCTAssertEqual(seen.onTheMainThread, [false], "the restore ran off the main thread")
        let window: String = try source("Views/Assist/AssistWindowView.swift")
        XCTAssertTrue(window.contains(".disabled(session.isRestoring ||"), "the button is greyed while it runs")
    }

    // MARK: - Tests: the trail

    /// Steps made with no folder open that join a folder's list are named
    /// on the trail: how many, and their action keys (Round 30, for M5's
    /// two set-aside cases). MUST FAIL with no line written.
    func testTheHandOverWritesOneTrailLine() throws {
        let workingFolder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("assist-hand-over-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(
            at: workingFolder.appendingPathComponent("courses", isDirectory: true), withIntermediateDirectories: true
        )
        let previousTrail: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: workingFolder.appendingPathComponent("trail"))
        defer {
            ActivityTrail.store = previousTrail
            try? FileManager.default.removeItem(at: workingFolder)
        }
        let noFolder: UndoJournal = UndoJournal(folderURL: listFolder.appendingPathComponent("no-folder", isDirectory: true))
        try noFolder.withLock { (writer: UndoJournalWriter) in
            let step: UndoStep = UndoStep(
                seq: 1, madeAt: "2026-12-16T00:00:00Z", action: UndoAction(key: "changeSetting", arguments: [:]),
                madeBy: "menu", workingFolder: nil, course: nil, section: nil, actionClass: nil, holds: nil, ops: []
            )
            try writer.append(UndoEventLine(seq: 1, event: .begin, step: step, process: noFolder.process))
            try writer.append(UndoEventLine(seq: 1, event: .applied))
            try writer.sync()
        }

        XCTAssertEqual(try UndoNoFolderHandOver.handOver(toWorkingFolderAt: workingFolder, from: noFolder), 1)

        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertTrue(trail.contains(UndoNoFolderHandOver.handedOverLine(actionKeys: ["changeSetting"])), trail)
        XCTAssertEqual(
            UndoNoFolderHandOver.handedOverLine(actionKeys: ["changeSetting", "changeSetting"]),
            "the undo list moved 2 changes made with no working folder open onto the list of the folder just opened (changeSetting, changeSetting)"
        )
    }
}

/// What a swap hook saw, written from whichever thread the restore ran on.
final class ThreadSeen: Sendable {

    // MARK: - Stored properties

    /// Under a lock the compiler checks (#1094).
    private let seen: LockedValue<[Bool]> = LockedValue([])

    // MARK: - Computed properties

    var onTheMainThread: [Bool] {
        return seen.value
    }

    // MARK: - Functions

    func record(_ isMainThread: Bool) {
        seen.change { (all: inout [Bool]) -> Void in
            all.append(isMainThread)
        }
    }
}
