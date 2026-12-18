import XCTest
@testable import QuartzTeachers

/// The app registers every `recompute` maintainer's runner when it starts
/// (#899, mac-d). Until 2026-12-18 nothing in the app called
/// `UndoMaintainers.registerTheAppsFrontPage()`: only a test did, so in the
/// real app every step that keeps a section's front page true by rule
/// (publishing or hiding a page, Get Ready) was greyed in Edit > Undo, and
/// recovery after a crash held such a step open.
///
/// Two halves, so neither can be fooled by another test's registration:
/// the behaviour of the very function the app calls, from a state with no
/// runner at all, and a reading of the source that the app's start really
/// calls it, before the app itself (and so before any Edit menu and before
/// the launch's recovery).
final class UndoAppStartUpTests: XCTestCase {

    // MARK: - Stored properties

    var scratchURL: URL!

    // MARK: - Functions

    override func setUpWithError() throws {
        scratchURL = FileManager.default.temporaryDirectory
            .appendingPathComponent("UndoAppStartUpTests-" + UUID().uuidString, isDirectory: true)
        try FileManager.default.createDirectory(at: scratchURL, withIntermediateDirectories: true)
    }

    override func tearDownWithError() throws {
        try? FileManager.default.removeItem(at: scratchURL)
    }

    /// Every maintainer this version knows has a runner once the app's own
    /// start-up function has run, from none at all; and a step holding such
    /// a `recompute` is then undone, where before it was not available.
    @MainActor
    func testTheAppsStartUpRegistersEveryMaintainerThisVersionKnows() throws {
        let known: [String] = Array(UndoOp.maintainersThisVersionKnows).sorted()
        var runnersBefore: [String: UndoMaintainers.Runner] = [:]
        for maintainer in known {
            if let runner = UndoMaintainers.runner(for: maintainer) {
                runnersBefore[maintainer] = runner
            }
        }
        defer {
            for maintainer in known {
                if let runner = runnersBefore[maintainer] {
                    UndoMaintainers.register(maintainer, runner)
                } else {
                    UndoMaintainers.forget(maintainer)
                }
            }
        }

        let made = try UndoContractReplay.scratch(under: scratchURL, named: "startup")
        let root: URL = made.root
        let notes: String = "courses/TST1O/notes.md"
        try UndoContractReplay.write("Line one: old.\n", to: notes, in: root)
        let ops: [UndoOp] = [
            UndoOp.replaceText(path: notes, before: "old", after: "new", contextBefore: "Line one: ", contextAfter: ".\n"),
            UndoOp.recompute(path: "courses/TST1O/section1/index.md", maintainer: "sectionFrontPage", section: 1),
        ]
        let journal: UndoJournal = UndoJournal(folderURL: made.journalFolder)
        XCTAssertEqual(JournaledWrite.perform(ops: UndoContractKinds.draft(ops: ops, blobs: [], root: root, action: "editPage"), in: journal), .applied(seq: 1))

        for maintainer in known {
            UndoMaintainers.forget(maintainer)
        }
        XCTAssertEqual(journal.undoNewest(resolveRoot: { _ in root }), .notAvailable)

        UndoAppStartUp.registerTheAppsMaintainers(isRunningTests: false)

        for maintainer in known {
            XCTAssertNotNil(UndoMaintainers.runner(for: maintainer), "the app's start registers no runner for \(maintainer)")
        }
        XCTAssertTrue(UndoMaintainers.canRun(ops))
        XCTAssertEqual(journal.undoNewest(resolveRoot: { _ in root }), .undone(seq: 1))
    }

    /// Under the test host the app's start registers nothing, as the launch's
    /// recovery starts nothing there: each test registers what it needs.
    @MainActor
    func testTheAppsStartUpRegistersNothingUnderTheTestHost() {
        let runnerBefore: UndoMaintainers.Runner? = UndoMaintainers.runner(for: "sectionFrontPage")
        defer {
            if let runnerBefore {
                UndoMaintainers.register("sectionFrontPage", runnerBefore)
            } else {
                UndoMaintainers.forget("sectionFrontPage")
            }
        }
        UndoMaintainers.forget("sectionFrontPage")

        UndoAppStartUp.registerTheAppsMaintainers(isRunningTests: true)

        XCTAssertNil(UndoMaintainers.runner(for: "sectionFrontPage"))
    }

    /// With the app's OWN runner, registered by the app's start-up function:
    /// a step that publishes a class, through Undo and then Redo, leaves the
    /// front page on the class the rule picks after each (the real rule,
    /// never a stand-in: these steps had never run in the app).
    @MainActor
    func testTheAppsOwnRunnerKeepsTheFrontPageTrueThroughUndoAndRedo() async throws {
        let runnersBefore: [String: UndoMaintainers.Runner] = UndoAppStartUpTests.registerTheAppsOwnRunners()
        defer {
            UndoAppStartUpTests.putBack(runnersBefore)
        }
        let made = try AssistFixture.makeRunner()
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        let front: FrontPageStep = try UndoAppStartUpTests.publishingDay2(in: made.course, scratch: scratchURL)
        XCTAssertEqual(JournaledWrite.perform(ops: UndoContractKinds.draft(ops: front.ops, blobs: [], root: front.root, action: "publishPages"), in: front.journal), .applied(seq: 1))
        let workingRoot: URL = front.root

        let undone: UndoOutcome = await front.journal.undoNewestAndRederive(resolveRoot: { _ in workingRoot }, places: UndoMemoryPlaces())

        XCTAssertEqual(undone, .undone(seq: 1))
        let afterUndo: String = try String(contentsOf: front.indexURL, encoding: .utf8)
        XCTAssertTrue(afterUndo.contains("![[Unit 1, Day 1]]"), "after Undo the front page does not show Day 1: " + afterUndo)
        XCTAssertFalse(afterUndo.contains("![[Unit 1, Day 2]]"), afterUndo)

        let redone: UndoOutcome = await front.journal.redoNewestAndRederive(resolveRoot: { _ in workingRoot }, places: UndoMemoryPlaces())

        XCTAssertEqual(redone, .redone(seq: 1))
        let afterRedo: String = try String(contentsOf: front.indexURL, encoding: .utf8)
        XCTAssertTrue(afterRedo.contains("![[Unit 1, Day 2]]"), "after Redo the front page does not show Day 2: " + afterRedo)
    }

    /// Documentation 09's condition for registering the runner: a dead
    /// front-page step (its process gone after the step began) is settled by
    /// recovery with the app's own runner, and the front page is right
    /// afterwards, though it was left stale.
    @MainActor
    func testADeadFrontPageStepIsSettledByRecoveryAndTheFrontPageIsRight() async throws {
        let runnersBefore: [String: UndoMaintainers.Runner] = UndoAppStartUpTests.registerTheAppsOwnRunners()
        defer {
            UndoAppStartUpTests.putBack(runnersBefore)
        }
        let made = try AssistFixture.makeRunner()
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        let front: FrontPageStep = try UndoAppStartUpTests.publishingDay2(in: made.course, scratch: scratchURL)
        UndoKillPoints.hook = { (point: UndoKillPoint) -> Bool in
            return point == .afterBegin
        }
        _ = JournaledWrite.perform(ops: UndoContractKinds.draft(ops: front.ops, blobs: [], root: front.root, action: "publishPages"), in: front.journal)
        UndoKillPoints.hook = nil
        XCTAssertEqual(try front.journal.read().records[1]?.phase, .begun, "the step was not left in flight")
        // Left stale, as a process that died part way could leave it: the
        // front page names Day 2, which is not published.
        try UndoAppStartUpTests.frontPage(showing: "Unit 1, Day 2", at: front.indexURL)
        let workingRoot: URL = front.root
        let later: UndoJournal = UndoJournal(folderURL: front.journal.folderURL, processIsAlive: { (_: UndoProcess) -> Bool in
            return false
        })

        let settled: Int = await UndoRecovery.recoverAndRederive(later, resolveRoot: { _ in workingRoot }, places: UndoMemoryPlaces())

        XCTAssertEqual(settled, 1, "recovery did not settle the dead front-page step")
        XCTAssertNotNil(try later.read().records[1]?.phase)
        XCTAssertNotEqual(try later.read().records[1]?.phase, .begun, "the step is still open")
        let afterRecovery: String = try String(contentsOf: front.indexURL, encoding: .utf8)
        XCTAssertTrue(afterRecovery.contains("![[Unit 1, Day 1]]"), "after recovery the front page does not show Day 1: " + afterRecovery)
        XCTAssertFalse(afterRecovery.contains("![[Unit 1, Day 2]]"), afterRecovery)
    }

    /// A step that publishes Day 2 (its `publish` line) and keeps the
    /// section's front page true by rule, with Day 1 published and the
    /// front page showing it.
    struct FrontPageStep {

        // MARK: - Stored properties

        let root: URL
        let indexURL: URL
        let ops: [UndoOp]
        let journal: UndoJournal
    }

    @MainActor
    static func publishingDay2(in course: Course, scratch: URL) throws -> FrontPageStep {
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "true", date: "2026-09-08", body: "one", in: course)
        try AssistFixture.write(page: "Unit 1, Day 2", publish: "false", date: "2026-09-10", body: "two", in: course)
        let indexURL: URL = SectionIndexPointer.indexURL(forSection: 1, in: course)
        try frontPage(showing: "Unit 1, Day 1", at: indexURL)
        let root: URL = course.directoryURL.deletingLastPathComponent().deletingLastPathComponent()
        let indexPath: String = try XCTUnwrap(UndoFolderPlaces.relativePath(of: indexURL, under: root))
        let day2URL: URL = ClassPages.folderURL(forSection: 1, in: course).appendingPathComponent("Unit 1, Day 2.md")
        let day2Path: String = try XCTUnwrap(UndoFolderPlaces.relativePath(of: day2URL, under: root))
        let ops: [UndoOp] = [
            UndoOp.replaceText(path: day2Path, before: "false", after: "true", contextBefore: "publish: ", contextAfter: "\n"),
            UndoOp.recompute(path: indexPath, maintainer: "sectionFrontPage", section: 1),
        ]
        let journal: UndoJournal = UndoJournal(folderURL: scratch.appendingPathComponent("undo-" + UUID().uuidString, isDirectory: true))
        return FrontPageStep(root: root, indexURL: indexURL, ops: ops, journal: journal)
    }

    static func frontPage(showing title: String, at indexURL: URL) throws {
        let text: String = "---\ntitle: Section 1\ncreated: 2026-08-01T09:00:00.000-0400\npublish: true\n---\n# Most Recent Class\n![[" + title + "]]\n"
        try text.write(to: indexURL, atomically: true, encoding: .utf8)
    }

    /// Registers the app's own runners through the app's start-up function
    /// and hands back what was registered before, for `putBack`.
    @MainActor
    static func registerTheAppsOwnRunners() -> [String: UndoMaintainers.Runner] {
        var runnersBefore: [String: UndoMaintainers.Runner] = [:]
        for maintainer in UndoOp.maintainersThisVersionKnows {
            if let runner = UndoMaintainers.runner(for: maintainer) {
                runnersBefore[maintainer] = runner
            }
        }
        UndoAppStartUp.registerTheAppsMaintainers(isRunningTests: false)
        return runnersBefore
    }

    static func putBack(_ runnersBefore: [String: UndoMaintainers.Runner]) {
        for maintainer in UndoOp.maintainersThisVersionKnows {
            if let runner = runnersBefore[maintainer] {
                UndoMaintainers.register(maintainer, runner)
            } else {
                UndoMaintainers.forget(maintainer)
            }
        }
    }

    /// The source tripwire: the process's start (`PlantoirMain.main`) calls
    /// the start-up function, before it hands over to the app, so the runner
    /// is there before any window can show an Edit menu and before
    /// `applicationDidFinishLaunching` starts the launch's recovery.
    func testThePlantoirStartCallsTheUndoStartUpBeforeTheApp() throws {
        let sourceURL: URL = UndoAppStartUpTests.productFolderURL()
            .appendingPathComponent("App/PlantoirMain.swift")
        let source: String = try String(contentsOf: sourceURL, encoding: .utf8)
        let codeLines: [String] = UndoAppStartUpTests.codeLines(of: source)

        let startUpCall: String = "UndoAppStartUp.registerTheAppsMaintainers("
        let appCall: String = "QuartzTeachersApp.main()"
        var startUpLine: Int? = nil
        var appLine: Int? = nil
        var lineNumber: Int = 0
        for line in codeLines {
            lineNumber += 1
            if startUpLine == nil && line.contains(startUpCall) {
                startUpLine = lineNumber
            }
            if appLine == nil && line.contains(appCall) {
                appLine = lineNumber
            }
        }
        let foundStartUp: Int = try XCTUnwrap(startUpLine, "PlantoirMain.swift does not call \(startUpCall)…): no maintainer's runner is registered in the app, so every step that keeps a front page true is greyed in Edit > Undo")
        let foundApp: Int = try XCTUnwrap(appLine, "PlantoirMain.swift no longer calls \(appCall)")
        XCTAssertLessThan(foundStartUp, foundApp, "the Undo start-up must run before the app starts")
    }

    /// The source tripwire's other half: the start-up function registers a
    /// runner for every maintainer this version knows, by its own name, so
    /// a new maintainer added to `maintainersThisVersionKnows` with no line
    /// here is red.
    func testTheStartUpNamesARegistrationForEveryMaintainerThisVersionKnows() throws {
        let startUpURL: URL = UndoAppStartUpTests.productFolderURL()
            .appendingPathComponent("Models/Undo/UndoAppStartUp.swift")
        let startUp: String = UndoAppStartUpTests.codeLines(of: try String(contentsOf: startUpURL, encoding: .utf8)).joined(separator: "\n")
        for maintainer in UndoOp.maintainersThisVersionKnows.sorted() {
            XCTAssertTrue(
                startUp.contains("\"" + maintainer + "\""),
                "UndoAppStartUp registers no runner for \(maintainer)"
            )
        }
    }

    /// The product's source folder, `mac-app/QuartzTeachers/`.
    static func productFolderURL() -> URL {
        return URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent()
            .deletingLastPathComponent()
            .deletingLastPathComponent()
            .appendingPathComponent("QuartzTeachers", isDirectory: true)
    }

    /// Each line of `source` with any `//` comment taken off, so a comment
    /// naming a call is not counted as the call.
    static func codeLines(of source: String) -> [String] {
        var lines: [String] = []
        for line in source.components(separatedBy: "\n") {
            if let commentStart = line.range(of: "//") {
                lines.append(String(line[line.startIndex..<commentStart.lowerBound]))
            } else {
                lines.append(line)
            }
        }
        return lines
    }
}
