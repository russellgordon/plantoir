import XCTest
@testable import QuartzTeachers

/// u7-11 of #899 (U7d): no step ever waits for the list's lock on the main
/// actor. A main-actor caller awaits `JournaledStep.makeOffTheMainActor()`:
/// the step is made on a thread of its own, which asks for the lock as
/// `make()` does (the same kernel-queued `UndoLock` request) and answers the
/// caller through a continuation. So while another process holds the lock,
/// the window keeps answering, and the step completes once the lock is
/// granted, before the caller's next effect.
///
/// The lock is held the way another process holds it: a second open of the
/// list's lock file, which `flock` excludes as it excludes another process
/// (`UndoLock`). No timed wait: each test waits on expectations fulfilled
/// by the events themselves.
@MainActor
final class UndoMainActorNeverWaitsTests: XCTestCase {

    // MARK: - Types

    /// What happened, in order, on the main actor.
    @MainActor
    final class Happenings {

        // MARK: - Stored properties

        var lines: [String] = []
    }

    // MARK: - Stored properties

    var folders: [URL] = []

    // MARK: - Setting up

    override func tearDown() async throws {
        UndoLock.aWaitBegins = nil
        UndoJournalLocation.folderOverride = nil
        JournaledStep.modeOverride = nil
        for folder in folders {
            try? FileManager.default.removeItem(at: folder)
        }
        folders = []
    }

    // MARK: - Helpers

    /// A course with one class page, and the list in a folder of its own.
    func course() throws -> (course: URL, page: URL) {
        let root: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-main-actor-never-waits-\(UUID().uuidString)", isDirectory: true)
        folders.append(root)
        let course: URL = root.appendingPathComponent("courses/ICS3U", isDirectory: true)
        let classes: URL = course.appendingPathComponent("section1/All Classes", isDirectory: true)
        try FileManager.default.createDirectory(at: classes, withIntermediateDirectories: true)
        let page: URL = classes.appendingPathComponent("Unit 1, Day 1.md")
        try "---\ntitle: Unit 1, Day 1\npublish: false\n---\nOne.\n".write(to: page, atomically: true, encoding: .utf8)
        UndoJournalLocation.folderOverride = root.appendingPathComponent("list", isDirectory: true)
        try FileManager.default.createDirectory(
            at: root.appendingPathComponent("list", isDirectory: true), withIntermediateDirectories: true
        )
        return (course: course, page: page)
    }

    /// Makes a step publishing the page from the main actor while the
    /// list's lock is held elsewhere, and gives back what happened, in
    /// order: the main-actor probe scheduled once the step is waiting
    /// ("probe"), and the step's own answer ("made", or "refused").
    func makeAStepWhileTheLockIsHeld(mode: UndoMode) async throws -> (happened: [String], page: String) {
        JournaledStep.modeOverride = mode
        let made: (course: URL, page: URL) = try course()
        let step: JournaledStep = JournaledStep(
            courseCode: "ICS3U", courseDirectory: made.course, section: 1, maker: UndoStepMaker.sheet("publishPages")
        )
        step.write("---\ntitle: Unit 1, Day 1\npublish: true\n---\nOne.\n", to: made.page)

        let holder: UndoLock = try UndoLock.take(
            at: UndoJournalLocation.standardJournal().lockFileURL, waitingAtMost: 1
        )
        let waiting: XCTestExpectation = expectation(description: "the step is waiting for the lock")
        waiting.assertForOverFulfill = false
        UndoLock.aWaitBegins = {
            waiting.fulfill()
        }
        let happenings: Happenings = Happenings()
        let making: Task<Void, Never> = Task { @MainActor in
            do {
                try await step.makeOffTheMainActor()
                happenings.lines.append("made")
            } catch {
                happenings.lines.append("refused")
            }
        }

        await fulfillment(of: [waiting], timeout: 10)
        // A main-actor probe, scheduled while the step waits: it runs before
        // the grant only if the main actor is free.
        let probe: XCTestExpectation = expectation(description: "the window answers while the step waits")
        Task { @MainActor in
            happenings.lines.append("probe")
            probe.fulfill()
        }
        await fulfillment(of: [probe], timeout: 10)
        holder.release()
        await making.value
        UndoLock.aWaitBegins = nil

        let page: String = try String(contentsOf: made.page, encoding: .utf8)
        return (happened: happenings.lines, page: page)
    }

    // MARK: - Tests

    /// 1. Live: the main actor answers the probe while the step waits for
    /// the lock (up to 2 s to begin), and the step is made once the lock is
    /// granted. MUST FAIL with the main-actor form waiting on the caller
    /// (the blocking `make()`): the window is held for the whole wait, and
    /// the probe runs only after the step gave up.
    func testLiveTheWindowAnswersWhileAStepWaitsForTheLock() async throws {
        let outcome: (happened: [String], page: String) = try await makeAStepWhileTheLockIsHeld(mode: .live)

        XCTAssertEqual(outcome.happened, ["probe", "made"], "the probe ran before the grant, then the step was made")
        XCTAssertTrue(outcome.page.contains("publish: true"), "the step's change went in")
        let records: Int = try UndoJournalLocation.standardJournal().read().records.count
        XCTAssertEqual(records, 1, "one step on the list")
    }

    /// 2. Shadow, the same form: its short wait is never on the main actor
    /// either, so nothing differs at the switch. MUST FAIL as test 1.
    func testShadowTheWindowAnswersWhileAStepWaitsForTheLock() async throws {
        let outcome: (happened: [String], page: String) = try await makeAStepWhileTheLockIsHeld(mode: .shadow)

        XCTAssertEqual(outcome.happened, ["probe", "made"], "the probe ran before the grant, then the step was made")
        XCTAssertTrue(outcome.page.contains("publish: true"), "the step's change went in")
    }
}
