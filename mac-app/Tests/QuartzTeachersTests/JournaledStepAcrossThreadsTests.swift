import XCTest
@testable import QuartzTeachers

/// A planned step guards its own plan (#1094, P3): every read and write of
/// a `JournaledStep`'s plan goes through its one lock, so a step is handed
/// to a task or a thread as it is, with no wrapper, and the plan, its order,
/// each file's first-planned `before` and `make()` are what they were.
@MainActor
final class JournaledStepAcrossThreadsTests: XCTestCase {

    // MARK: - Stored properties

    var folders: [URL] = []

    // MARK: - Setting up

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        UndoKillPoints.hook = nil
        for folder in folders {
            try? FileManager.default.removeItem(at: folder)
        }
        folders = []
    }

    // MARK: - Helpers

    /// A course inside a working folder, its class pages' folder, and the
    /// list in a folder of its own.
    func course() throws -> (root: URL, course: URL, classes: URL) {
        let root: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("step-across-threads-\(UUID().uuidString)", isDirectory: true)
        folders.append(root)
        let course: URL = root.appendingPathComponent("courses/ICS3U", isDirectory: true)
        let classes: URL = course.appendingPathComponent("section1/All Classes", isDirectory: true)
        try FileManager.default.createDirectory(at: classes, withIntermediateDirectories: true)
        UndoJournalLocation.folderOverride = root.appendingPathComponent("list", isDirectory: true)
        return (root: root, course: course, classes: classes)
    }

    func step(for course: URL) -> JournaledStep {
        return JournaledStep(
            courseCode: "ICS3U", courseDirectory: course, section: 1, maker: UndoStepMaker.sheet("publishPages")
        )
    }

    // MARK: - Tests

    /// 1. Handed to a detached task with no wrapper: planned on the main
    /// actor, then on the task, then on the main actor again, the plan
    /// keeps that order and `make()` writes all three files as one step.
    func testAStepPlannedOnTheMainActorAndOnATaskKeepsItsOrderAndIsMadeAsOneStep() async throws {
        let made = try course()
        let step: JournaledStep = step(for: made.course)
        let pageA: URL = made.classes.appendingPathComponent("A.md")
        let pageB: URL = made.classes.appendingPathComponent("B.md")
        let pageC: URL = made.classes.appendingPathComponent("C.md")

        step.write("Page A.\n", to: pageA)
        let planningB: Task<Void, Never> = Task.detached {
            step.write("Page B.\n", to: pageB)
        }
        await planningB.value
        step.write("Page C.\n", to: pageC)

        let expectedOrder: [String] = [JournaledStep.key(of: pageA), JournaledStep.key(of: pageB), JournaledStep.key(of: pageC)]
        XCTAssertEqual(step.plannedOrder, expectedOrder)
        try step.make()
        XCTAssertEqual(try String(contentsOf: pageA, encoding: .utf8), "Page A.\n")
        XCTAssertEqual(try String(contentsOf: pageB, encoding: .utf8), "Page B.\n")
        XCTAssertEqual(try String(contentsOf: pageC, encoding: .utf8), "Page C.\n")
        let records: Int = try UndoJournalLocation.theOneListOfATest().read().records.count
        XCTAssertEqual(records, 1, "the three files are one step")
    }

    /// 2. A file planned twice keeps the `before` it held when FIRST
    /// planned: changed on the disk in between, the step's before is still
    /// "one", and `make()` refuses as changed since. MUST FAIL with the
    /// second plan setting the before again.
    func testAFilePlannedTwiceKeepsTheBeforeItHeldWhenFirstPlanned() throws {
        let made = try course()
        let page: URL = made.classes.appendingPathComponent("X.md")
        try "one".write(to: page, atomically: true, encoding: .utf8)
        let step: JournaledStep = step(for: made.course)

        step.write("planned once", to: page)
        try "two".write(to: page, atomically: true, encoding: .utf8)
        step.write("planned twice", to: page)

        let changes: [UndoFileChange] = try XCTUnwrap(step.recordableChanges(under: made.root))
        XCTAssertEqual(changes.count, 1)
        XCTAssertEqual(changes.first?.before, Data("one".utf8), "the before is what the file held when first planned")
        XCTAssertEqual(changes.first?.after, Data("planned twice".utf8))
        XCTAssertThrowsError(try step.make()) { error in
            guard case JournaledStepError.refused(.changedSince, _) = error else {
                return XCTFail("not refused as changed since: \(error)")
            }
        }
        XCTAssertEqual(try String(contentsOf: page, encoding: .utf8), "two", "the other program's change was written over")
    }

    /// 3. Many planners at once: 8 threads plan 200 distinct files each into
    /// one step, and the plan holds each of the 1,600 files exactly once,
    /// in its order, its places and its bytes.
    func testEightThreadsPlanningAtOnceLoseAndRepeatNoFile() async throws {
        let made = try course()
        let step: JournaledStep = step(for: made.course)
        let threadCount: Int = 8
        let filesEach: Int = 200
        var finished: [XCTestExpectation] = []
        for threadNumber in 0..<threadCount {
            let done: XCTestExpectation = expectation(description: "planner \(threadNumber) finished")
            finished.append(done)
            let classes: URL = made.classes
            let thread: Thread = Thread {
                for fileNumber in 0..<filesEach {
                    let page: URL = classes.appendingPathComponent("Planner \(threadNumber), page \(fileNumber).md")
                    step.write("Planner \(threadNumber), page \(fileNumber).\n", to: page)
                }
                done.fulfill()
            }
            thread.start()
        }
        await fulfillment(of: finished, timeout: 60)

        let order: [String] = step.plannedOrder
        XCTAssertEqual(order.count, threadCount * filesEach)
        let distinctKeys: Set<String> = Set(order)
        XCTAssertEqual(distinctKeys.count, threadCount * filesEach, "a file was planned twice in the order")
        let changes: [UndoFileChange] = try XCTUnwrap(step.recordableChanges(under: made.root))
        XCTAssertEqual(changes.count, threadCount * filesEach, "a planned file lost its place or its bytes")
        var distinctPaths: Set<String> = []
        for change in changes {
            distinctPaths.insert(change.relativePath)
        }
        XCTAssertEqual(distinctPaths.count, threadCount * filesEach)
        for threadNumber in 0..<threadCount {
            for fileNumber in 0..<filesEach {
                let page: URL = made.classes.appendingPathComponent("Planner \(threadNumber), page \(fileNumber).md")
                XCTAssertEqual(step.readText(page), "Planner \(threadNumber), page \(fileNumber).\n")
            }
        }
    }

    /// 4. `makeOffTheMainActor()` called from the main actor makes the step
    /// on a thread that is not the main thread, and the step reads the same
    /// afterwards. MUST FAIL with `make()` called on the calling thread.
    func testAStepMadeOffTheMainActorIsMadeOffTheMainThreadAndReadsTheSameAfter() async throws {
        let made = try course()
        let page: URL = made.classes.appendingPathComponent("Y.md")
        let step: JournaledStep = step(for: made.course)
        step.write("Made off the main thread.\n", to: page)
        let orderBefore: [String] = step.plannedOrder
        let madeOnTheMainThread: LockedValue<[Bool]> = LockedValue([])
        UndoKillPoints.hook = { (point: UndoKillPoint) -> Bool in
            if point == .afterBegin {
                let isMain: Bool = Thread.isMainThread
                madeOnTheMainThread.change { (seen: inout [Bool]) in
                    seen.append(isMain)
                }
            }
            return false
        }

        try await step.makeOffTheMainActor()
        UndoKillPoints.hook = nil

        XCTAssertEqual(madeOnTheMainThread.value, [false], "the step was made on the main thread")
        XCTAssertEqual(step.plannedOrder, orderBefore)
        XCTAssertEqual(step.readText(page), "Made off the main thread.\n")
        XCTAssertEqual(try String(contentsOf: page, encoding: .utf8), "Made off the main thread.\n")
    }
}
