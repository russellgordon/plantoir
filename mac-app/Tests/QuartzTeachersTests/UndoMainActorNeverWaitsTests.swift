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
    func makeAStepWhileTheLockIsHeld() async throws -> (happened: [String], page: String) {
        let made: (course: URL, page: URL) = try course()
        let step: JournaledStep = JournaledStep(
            courseCode: "ICS3U", courseDirectory: made.course, section: 1, maker: UndoStepMaker.sheet("publishPages")
        )
        step.write("---\ntitle: Unit 1, Day 1\npublish: true\n---\nOne.\n", to: made.page)

        let holder: UndoLock = try UndoLock.take(
            at: UndoJournalLocation.theOneListOfATest().lockFileURL, waitingAtMost: 1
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
        let outcome: (happened: [String], page: String) = try await makeAStepWhileTheLockIsHeld()

        XCTAssertEqual(outcome.happened, ["probe", "made"], "the probe ran before the grant, then the step was made")
        XCTAssertTrue(outcome.page.contains("publish: true"), "the step's change went in")
        let records: Int = try UndoJournalLocation.theOneListOfATest().read().records.count
        XCTAssertEqual(records, 1, "one step on the list")
    }

}

/// u7-11b-1 of #899: the same probe for any main-actor action that makes a
/// step, so each planner's own class can hold it (the step it makes, its
/// fixtures and its answer are that class's).
extension UndoMainActorNeverWaitsTests {

    // MARK: - Functions

    /// Runs `action` on the main actor while the list's lock is held as
    /// another process holds it, and gives back what happened, in order:
    /// the main-actor probe scheduled once the step is waiting ("probe"),
    /// and the action's end ("made", or "refused" when it threw).
    static func whileTheLockIsHeld(
        by test: XCTestCase,
        _ action: @escaping @MainActor () async throws -> Void
    ) async throws -> [String] {
        let holder: UndoLock = try UndoLock.take(
            at: UndoJournalLocation.theOneListOfATest().lockFileURL, waitingAtMost: 1
        )
        let waiting: XCTestExpectation = test.expectation(description: "the step is waiting for the lock")
        waiting.assertForOverFulfill = false
        UndoLock.aWaitBegins = {
            waiting.fulfill()
        }
        let happenings: Happenings = Happenings()
        let acting: Task<Void, Never> = Task { @MainActor in
            do {
                try await action()
                happenings.lines.append("made")
            } catch {
                happenings.lines.append("refused")
            }
        }
        await test.fulfillment(of: [waiting], timeout: 10)
        let probe: XCTestExpectation = test.expectation(description: "the window answers while the step waits")
        Task { @MainActor in
            happenings.lines.append("probe")
            probe.fulfill()
        }
        await test.fulfillment(of: [probe], timeout: 10)
        holder.release()
        await acting.value
        UndoLock.aWaitBegins = nil
        return happenings.lines
    }

    /// The source of one function, from its `func` line to the next one.
    func body(of function: String, in relativePath: String) throws -> String {
        let testsFolder: URL = URL(fileURLWithPath: #filePath).deletingLastPathComponent()
        let appFolder: URL = testsFolder.deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("QuartzTeachers", isDirectory: true)
        let text: String = try String(contentsOf: appFolder.appendingPathComponent(relativePath), encoding: .utf8)
        let start: Range<String.Index> = try XCTUnwrap(text.range(of: "func " + function + "("), relativePath + " has no " + function)
        let rest: Substring = text[start.upperBound...]
        // Up to the next declaration at the same depth (four spaces in).
        var lines: [Substring] = []
        var isFirst: Bool = true
        for line in rest.split(separator: "\n", omittingEmptySubsequences: false) {
            let startsADeclaration: Bool = line.hasPrefix("    ") && !line.hasPrefix("     ")
                && (line.contains(" func ") || line.contains("/// ") || line.contains("// MARK:"))
            if !isFirst && startsADeclaration {
                break
            }
            isFirst = false
            lines.append(line)
        }
        return lines.joined(separator: "\n")
    }

    /// Whether a function's code calls the door's blocking `make`, in either
    /// of its forms and however the step is named. Comments are not code.
    func callsTheBlockingMake(_ body: String) -> Bool {
        return codeOnly(body).range(of: "\\bmake\\(", options: .regularExpression) != nil
    }

    /// Whether a function's code awaits a step's `maker` (a function of
    /// `JournaledStep`), whatever it passes.
    func awaits(_ maker: String, in body: String) -> Bool {
        let call: String = "\\bawait (\\w+\\.)?" + maker + "\\("
        return codeOnly(body).range(of: call, options: .regularExpression) != nil
    }

    /// The lines of a function's body that are not comments.
    func codeOnly(_ body: String) -> String {
        var lines: [String] = []
        for line in body.components(separatedBy: "\n") {
            if !line.trimmingCharacters(in: .whitespaces).hasPrefix("//") {
                lines.append(line)
            }
        }
        return lines.joined(separator: "\n")
    }

    /// Whether the door `makeTryingAgain()` awaits makes the step on a thread
    /// of its own: `make` is called only inside what it hands to
    /// `onAThreadOfItsOwn`, and that runs what it is given only inside a
    /// `Thread`.
    func theDoorOfTryingAgainKeepsOff() throws -> Bool {
        let file: String = "Models/Undo/JournaledStep.swift"
        let door: String = codeOnly(try body(of: "makeOffTheMainActorSettlingARaceOnOnePage", in: file))
        let thread: String = codeOnly(try body(of: "onAThreadOfItsOwn<Answer: Sendable>", in: file))
        guard let handedOver = door.range(of: "await onAThreadOfItsOwn {"),
              let threadBegins = thread.range(of: "Thread {") else {
            return false
        }
        let beforeTheHandOver: String = String(door[..<handedOver.lowerBound])
        let beforeTheThread: String = String(thread[..<threadBegins.lowerBound])
        let insideTheThread: String = String(thread[threadBegins.upperBound...])
        return !callsTheBlockingMake(beforeTheHandOver)
            && !callsTheBlockingMake(thread)
            && !beforeTheThread.contains("makeTheStep()")
            && insideTheThread.contains("makeTheStep()")
    }

    /// 2. Live, for a save made again for a few seconds (#1068): the main
    /// actor answers the probe while `makeTryingAgain()` waits for the lock.
    /// MUST FAIL with `makeTryingAgain()` on `make()`.
    func testLiveTheWindowAnswersWhileAStepMadeAgainWaitsForTheLock() async throws {
        let made: (course: URL, page: URL) = try course()
        let step: JournaledStep = JournaledStep(
            courseCode: "ICS3U", courseDirectory: made.course, section: 1, maker: UndoStepMaker.sheet("publishPages")
        )
        step.write("---\ntitle: Unit 1, Day 1\npublish: true\n---\nOne.\n", to: made.page)

        let happened: [String] = try await UndoMainActorNeverWaitsTests.whileTheLockIsHeld(by: self) {
            try await step.makeTryingAgain()
        }

        XCTAssertEqual(happened, ["probe", "made"], "the probe ran before the grant, then the step was made")
        let page: String = try String(contentsOf: made.page, encoding: .utf8)
        XCTAssertTrue(page.contains("publish: true"), "the step's change went in")
    }

    /// 3. None of the assistant runner's seven step makers waits for the
    /// lock on the main actor: each awaits `makeOffTheMainActor()`, itself
    /// or through `makeTryingAgain()` (#1068), whose own body, and the door it
    /// awaits, are held to the same rule here, and none calls `make()`. (The
    /// four with fixtures of their own also run the probe in their own
    /// classes.) MUST FAIL with any of them, `makeTryingAgain()` or its door
    /// on `make()`.
    func testTheRunnersSevenStepMakersAwaitTheList() throws {
        let makers: [(function: String, file: String)] = [
            ("apply", "Models/ClassInsertionPlanner.swift"),
            ("apply", "Models/SectionReDatePlanner.swift"),
            ("apply", "Models/StartOfYear/StartOfYearPlanner.swift"),
            ("apply", "Models/PlaceholderClassPlanner.swift"),
            ("apply", "Models/Assist/AssistCurriculumMentions.swift"),
            ("apply", "Models/Assist/AssistPublishPlan.swift"),
            ("makeTheRolloverStep", "Models/Assist/AssistToolRunner.swift"),
        ]
        var waiting: [String] = []
        let tryingAgain: String = try body(of: "makeTryingAgain", in: "Models/Undo/SaveThatStopped.swift")
        let tryingAgainKeepsOff: Bool = !callsTheBlockingMake(tryingAgain)
            && awaits("makeOffTheMainActorSettlingARaceOnOnePage", in: tryingAgain)
        let theDoorKeepsOff: Bool = try theDoorOfTryingAgainKeepsOff()
        if !theDoorKeepsOff {
            waiting.append("Models/Undo/JournaledStep.swift makeOffTheMainActorSettlingARaceOnOnePage")
        }
        if !tryingAgainKeepsOff {
            waiting.append("Models/Undo/SaveThatStopped.swift makeTryingAgain")
        }
        for maker in makers {
            let text: String = try body(of: maker.function, in: maker.file)
            let keepsOff: Bool = awaits("makeOffTheMainActor", in: text)
                || (awaits("makeTryingAgain", in: text) && tryingAgainKeepsOff && theDoorKeepsOff)
            if callsTheBlockingMake(text) || !keepsOff {
                waiting.append(maker.file + " " + maker.function)
            }
        }
        XCTAssertEqual(waiting, [])
    }
}
