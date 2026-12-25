import Synchronization
import XCTest
@testable import QuartzTeachers

/// What a check made while an Undo runs (off the main actor) saw.
nonisolated final class UndoLeaseSeen: Sendable {

    // MARK: - Stored properties

    let answers: Mutex<[Bool]> = Mutex([])

    // MARK: - Functions

    func record(_ answer: Bool) {
        answers.withLock { list in
            list.append(answer)
        }
    }

    var all: [Bool] {
        return answers.withLock { list in
            return list
        }
    }
}

/// #899 u7-12: an Undo or Redo takes the lease its step's `holds` names for
/// as long as it runs, and while anything else holds that lease the step is
/// not available (`shared-rules.json` → `undo.holdCases`).
@MainActor
final class UndoHoldsTheLeaseTests: XCTestCase {

    // MARK: - Stored properties

    var scratch: URL!

    var previews: [PreviewLeases.Lease] = []

    // MARK: - Set up

    override func setUp() async throws {
        scratch = FileManager.default.temporaryDirectory
            .appendingPathComponent("UndoHoldsTheLeaseTests-" + UUID().uuidString, isDirectory: true)
        try FileManager.default.createDirectory(at: scratch, withIntermediateDirectories: true)
        // A renamed course's built site goes with it: never the app's own.
        BuildOutputLocation.buildsRootOverride = scratch.appendingPathComponent("builds", isDirectory: true)
        CourseActivity.reset()
        WorkLeaseRegistry.reconcile()
    }

    override func tearDown() async throws {
        BuildOutputLocation.buildsRootOverride = nil
        UndoKillPoints.hook = nil
        UndoLeaseTaking.afterTheJudging = nil
        for lease in previews {
            PreviewLeases.release(lease)
        }
        previews = []
        if let active = AssistActivity.active {
            AssistActivity.end(folderPath: active.folderPath, courseCode: active.courseCode, sectionNumber: active.sectionNumber)
        }
        CourseActivity.reset()
        WorkLeaseRegistry.reconcile()
        try? FileManager.default.removeItem(at: scratch)
    }

    // MARK: - Functions

    /// One step of TST1O (or of no course), made live in a working folder of
    /// its own: an edit of `courses/TST1O/notes.md`, or a preference.
    func makeStep(_ shape: [String: Any], named name: String) throws -> (journal: UndoJournal, root: URL) {
        let made = try UndoContractReplay.scratch(under: scratch, named: name)
        let root: URL = made.root
        let journal: UndoJournal = UndoJournal(folderURL: made.journalFolder)
        let course: String? = shape["course"] as? String
        if let removes = shape["removes"] as? [String] {
            XCTAssertEqual(try UndoContractReplay.removeCourses(removes, root: root, in: journal), .applied(seq: 1))
            return (journal, root)
        }
        if let oldCode = shape["renamedFrom"] as? String, let course {
            XCTAssertEqual(try UndoContractReplay.renameACourse(from: oldCode, to: course, root: root, in: journal), .applied(seq: 1))
            return (journal, root)
        }
        if shape["shelf"] as? Bool ?? false {
            // The working folder's own file, which belongs to no course.
            let shelf: String = "courses/.internal/reference-shelf.json"
            try UndoContractReplay.write("Line one: old.\n", to: shelf, in: root)
            let edit: UndoOp = UndoOp.replaceText(path: shelf, before: "old", after: "new", contextBefore: "Line one: ", contextAfter: ".\n")
            let shelfDraft: UndoOpsDraft = UndoContractReplay.draftWithNoCourse(ops: [edit], blobs: [], root: root)
            XCTAssertEqual(JournaledWrite.perform(ops: shelfDraft, in: journal), .applied(seq: 1))
            return (journal, root)
        }
        if course == nil {
            let op: UndoOp = UndoOp.external(target: "preference:aPreference", before: .string("before"), after: .string("after"))
            let draft: UndoOpsDraft = UndoContractKinds.draft(ops: [op], blobs: [], root: nil, action: "setPreference")
            let places: UndoMemoryPlaces = UndoMemoryPlaces()
            XCTAssertTrue(places.write("preference:aPreference", .string("before")))
            XCTAssertEqual(JournaledWrite.perform(ops: draft, in: journal, places: places), .applied(seq: 1))
            return (journal, root)
        }
        try UndoContractReplay.write("Line one: old.\n", to: "courses/TST1O/notes.md", in: root)
        let op: UndoOp = UndoOp.replaceText(path: "courses/TST1O/notes.md", before: "old", after: "new", contextBefore: "Line one: ", contextAfter: ".\n")
        let draft: UndoOpsDraft = UndoOpsDraft(
            action: UndoAction(key: "editPage", arguments: [:]),
            madeBy: "menu",
            workingFolderURL: root,
            workingFolderPath: root.path,
            course: course,
            section: shape["section"] as? Int,
            actionClass: "A",
            holds: shape["holds"] as? String,
            ops: [op],
            blobs: []
        )
        XCTAssertEqual(JournaledWrite.perform(ops: draft, in: journal), .applied(seq: 1))
        return (journal, root)
    }

    /// A lease of `kind` on TST1O written as another live program writes it:
    /// the test runner's parent process, with its name and start time.
    func writeLeaseOfAnotherProgram(kind: String, sections: [Int]?, course: String = "TST1O", root: URL) throws {
        let pid: Int32 = getppid()
        var name: String = "true"
        var started: String = "1.000000"
        if case .found(let tableName, _, let startTime) = ProcessLiveness.askTheProcessTable(pid: pid) {
            name = tableName
            started = startTime
        }
        let courses: URL = root.appendingPathComponent("courses", isDirectory: true)
        let directory: URL = WorkLeaseFiles.activityDirectory(coursesDirectory: courses)
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
        let url: URL = directory.appendingPathComponent(WorkLeaseFiles.fileName(courseCode: course, kind: kind, pid: pid))
        let moment: String = ProcessLiveness.leaseMomentText(Date(timeIntervalSinceNow: -60))
        var body: String = "\(pid)\n\(name)\n\(moment)\n\(started)\n"
        if let sections {
            var entries: [WorkLeaseFiles.SectionEntry] = []
            for section in sections {
                entries.append(WorkLeaseFiles.SectionEntry(section: section, moment: moment))
            }
            body += "\n" + WorkLeaseFiles.sectionsLine(entries) + "\n"
        }
        try Data(body.utf8).write(to: url, options: .atomic)
    }

    /// Puts every holder of a case in place.
    func hold(_ holders: [[String: Any]], root: URL) throws {
        for holder in holders {
            let by: String = holder["by"] as? String ?? "?"
            let course: String = holder["course"] as? String ?? "TST1O"
            if by == "anotherProgram" {
                try writeLeaseOfAnotherProgram(kind: holder["kind"] as? String ?? "?", sections: holder["sections"] as? [Int], course: course, root: root)
                continue
            }
            let what: String = holder["what"] as? String ?? "?"
            let section: Int = holder["section"] as? Int ?? 0
            if what == "preview" {
                previews.append(try PreviewLeases.lease(folderPath: root.path, courseCode: course, sectionNumber: section))
            } else if what == "previewBuild" {
                CourseActivity.beginPreviewBuild(folderPath: root.path, courseCode: course, sectionNumber: section)
            } else if what == "deploy" {
                CourseActivity.beginPublish(folderPath: root.path, courseCode: course, sectionNumber: section)
            } else if what == "assistantWorking" {
                AssistActivity.begin(folderPath: root.path, courseCode: course, sectionNumber: section)
                AssistActivity.reportWork(folderPath: root.path, courseCode: course, sectionNumber: section) {
                    return true
                }
            } else if what == "renameCourse" {
                XCTAssertNotNil(CourseActivity.beginCourseRename(folderPath: root.path, from: course, to: "TST2O"))
            } else if what == "restoreCourse" {
                CourseActivity.beginRestore(folderPath: root.path, courseCode: course)
            } else if what == "backup" {
                CourseActivity.beginCopy(folderPath: root.path, courseCode: course)
            } else if what == "renameUnitWord" {
                XCTAssertNotNil(CourseActivity.beginUnitWordRename(folderPath: root.path, courseCode: course))
            } else {
                XCTFail("no holder '" + what + "'")
            }
        }
    }

    /// Lets go of every holder this copy took for a case.
    func letGo(root: URL) {
        for lease in previews {
            PreviewLeases.release(lease)
        }
        previews = []
        if let active = AssistActivity.active {
            AssistActivity.end(folderPath: active.folderPath, courseCode: active.courseCode, sectionNumber: active.sectionNumber)
        }
        CourseActivity.reset()
        WorkLeaseRegistry.reconcile()
    }

    /// Whether this process has a lease file of its own on TST1O, as another
    /// program reads the folder.
    func thisProcessHoldsALease(on course: String = "TST1O", root: URL) -> Bool {
        let courses: URL = root.appendingPathComponent("courses", isDirectory: true)
        let holdings: [WorkLeaseFiles.Holding] = WorkLeaseFiles.heldElsewhere(courseCode: course, coursesDirectory: courses, ownPID: 0)
        for holding in holdings where holding.pid == getpid() {
            return true
        }
        return false
    }

    /// Every course a move of the case's step holds while it runs.
    func coursesHeld(by shape: [String: Any]) -> [String] {
        if let removes = shape["removes"] as? [String] {
            return removes
        }
        if let oldCode = shape["renamedFrom"] as? String, let newCode = shape["course"] as? String {
            return [oldCode, newCode]
        }
        return ["TST1O"]
    }

    func isAStep(_ answer: UndoAvailability) -> Bool {
        if case .step = answer {
            return true
        }
        return false
    }

    func word(_ outcome: UndoOutcome) -> String {
        switch outcome {
        case .undone:
            return "undone"
        case .redone:
            return "redone"
        case .refused:
            return "refused"
        case .anotherChangeIsUnderWay:
            return "anotherChangeIsUnderWay"
        default:
            return "other"
        }
    }

    /// Every availability row of `undo.holdCases`.
    func testEveryHoldCaseAnswersAsTheContractSays() throws {
        let cases: [[String: Any]] = try XCTUnwrap(UndoContractReplay.undoBlock()["holdCases"] as? [[String: Any]])
        var failures: [String] = []
        var number: Int = 0
        for testCase in cases where testCase["available"] != nil {
            number += 1
            let name: String = testCase["name"] as? String ?? "?"
            let made = try makeStep(testCase["step"] as? [String: Any] ?? [:], named: "available" + String(number))
            try hold(testCase["held"] as? [[String: Any]] ?? [], root: made.root)
            let root: URL = made.root
            var asked: UndoDirection = .backward
            if testCase["asked"] as? String == "redo" {
                asked = .forward
                XCTAssertEqual(made.journal.undoNewest(resolveRoot: { _ in root }), .undone(seq: 1), name)
            }
            let answer: UndoAvailability = made.journal.availability(
                asked, inThisCopy: UndoHoldsInThisCopy.now(), resolveRoot: { _ in root }
            )
            let expected: Bool = testCase["available"] as? Bool ?? false
            if isAStep(answer) != expected {
                failures.append("'" + name + "': " + String(describing: answer))
            }
            if !expected {
                if case .heldElsewhere(let record) = answer {
                    XCTAssertEqual(record.step.seq, 1, name + ": the answer names the step")
                } else {
                    failures.append("'" + name + "': not heldElsewhere")
                }
            }
            letGo(root: root)
        }
        XCTAssertGreaterThanOrEqual(number, 34)
        XCTAssertEqual(failures, [])
    }

    /// Every move row of `undo.holdCases`.
    func testEveryHoldCaseMoveTakesAndLetsGoOfTheLease() async throws {
        let cases: [[String: Any]] = try XCTUnwrap(UndoContractReplay.undoBlock()["holdCases"] as? [[String: Any]])
        var failures: [String] = []
        var number: Int = 0
        for testCase in cases where testCase["move"] != nil {
            number += 1
            let name: String = testCase["name"] as? String ?? "?"
            let made = try makeStep(testCase["step"] as? [String: Any] ?? [:], named: "move" + String(number))
            let root: URL = made.root
            let removes: [String]? = (testCase["step"] as? [String: Any])?["removes"] as? [String]
            let coursesHeld: [String] = coursesHeld(by: testCase["step"] as? [String: Any] ?? [:])
            if testCase["move"] as? String == "redo" {
                XCTAssertEqual(made.journal.undoNewest(resolveRoot: { _ in root }), .undone(seq: 1))
            }
            if testCase["changedByHand"] as? Bool ?? false {
                let page: String = "courses/" + (coursesHeld.last ?? "TST1O") + (removes == nil ? "/notes.md" : "/section1/A.md")
                try UndoContractReplay.write("Line one: changed by hand.\n", to: page, in: root)
            }
            let holders: [[String: Any]] = testCase["held"] as? [[String: Any]] ?? []
            if testCase["heldAfterTheJudging"] as? Bool ?? false {
                // Taken in the gap between the judging and the take (u7-12b).
                UndoLeaseTaking.afterTheJudging = {
                    do {
                        try self.hold(holders, root: root)
                    } catch {
                        XCTFail("could not hold: " + String(describing: error))
                    }
                }
            } else {
                try hold(holders, root: root)
            }
            let seen: UndoLeaseSeen = UndoLeaseSeen()
            let courses: URL = root.appendingPathComponent("courses", isDirectory: true)
            UndoKillPoints.hook = { point in
                if point == .afterTheCheck {
                    // Every course the step holds, or it is not held.
                    var everyOneIsHeld: Bool = true
                    for course in coursesHeld {
                        let holdings: [WorkLeaseFiles.Holding] = WorkLeaseFiles.heldElsewhere(courseCode: course, coursesDirectory: courses, ownPID: 0)
                        var mine: [WorkLeaseFiles.Holding] = []
                        for holding in holdings where holding.pid == getpid() {
                            mine.append(holding)
                        }
                        if WorkLeaseFiles.blocking(among: mine, asker: .aBuild, claim: nil, section: 1) == nil {
                            everyOneIsHeld = false
                        }
                    }
                    seen.record(everyOneIsHeld)
                }
                return false
            }
            let direction: UndoDirection = testCase["move"] as? String == "redo" ? .forward : .backward
            let outcome: UndoOutcome = await UndoLeaseTaking.move(direction, in: made.journal, resolveRoot: { _ in root }, places: UndoMemoryPlaces())
            UndoKillPoints.hook = nil
            UndoLeaseTaking.afterTheJudging = nil
            if word(outcome) != testCase["ends"] as? String {
                failures.append("'" + name + "': ended " + word(outcome))
            }
            if testCase["whileItRuns"] as? String == "held" && seen.all != [true] {
                failures.append("'" + name + "': while it ran another program saw " + String(describing: seen.all))
            }
            let heldLate: Bool = (testCase["heldOnlyAfterTheMenu"] as? Bool ?? false) || (testCase["heldAfterTheJudging"] as? Bool ?? false)
            if heldLate && !seen.all.isEmpty {
                failures.append("'" + name + "': the move ran")
            }
            var stillHeld: Bool = !UndoHoldsInThisCopy.now().held.isEmpty
            for course in coursesHeld where thisProcessHoldsALease(on: course, root: root) {
                stillHeld = true
            }
            if stillHeld {
                failures.append("'" + name + "': the lease is still held afterwards")
            }
            letGo(root: root)
        }
        XCTAssertGreaterThanOrEqual(number, 12)
        XCTAssertEqual(failures, [])
    }

    /// The brief's own: during an Undo, an action asking for the same
    /// section's lease is told it is held; a sibling section's is not.
    func testDuringAnUndoABuildOfTheSameSectionIsToldItIsHeld() async throws {
        let made = try makeStep(["course": "TST1O", "section": 1, "holds": "section"], named: "during")
        let root: URL = made.root
        let courses: URL = root.appendingPathComponent("courses", isDirectory: true)
        let sameSection: UndoLeaseSeen = UndoLeaseSeen()
        let otherSection: UndoLeaseSeen = UndoLeaseSeen()
        UndoKillPoints.hook = { point in
            if point == .afterTheCheck {
                let holdings: [WorkLeaseFiles.Holding] = WorkLeaseFiles.heldElsewhere(courseCode: "TST1O", coursesDirectory: courses, ownPID: 0)
                sameSection.record(WorkLeaseFiles.blocking(among: holdings, asker: .aBuild, claim: nil, section: 1) != nil)
                otherSection.record(WorkLeaseFiles.blocking(among: holdings, asker: .aBuild, claim: nil, section: 2) != nil)
            }
            return false
        }
        let outcome: UndoOutcome = await UndoLeaseTaking.move(.backward, in: made.journal, resolveRoot: { _ in root }, places: UndoMemoryPlaces())
        XCTAssertEqual(outcome, .undone(seq: 1))
        XCTAssertEqual(sameSection.all, [true])
        XCTAssertEqual(otherSection.all, [false])
        XCTAssertFalse(thisProcessHoldsALease(root: root))
    }

    /// A move told to act on a step that is no longer the newest moves
    /// nothing, and the step the list has is still there to move (#899
    /// u7-14c, MEDIUM 4). MUST FAIL with the newest step undone.
    func testAMoveNamedForAnotherStepMovesNothing() async throws {
        let made = try makeStep(["course": "TST1O", "section": 1, "holds": "section"], named: "named")
        let root: URL = made.root
        let stale: UndoOutcome = await UndoLeaseTaking.move(.backward, in: made.journal, named: UndoJudgedStep.numbered(7), resolveRoot: { _ in root }, places: UndoMemoryPlaces())
        XCTAssertEqual(stale, UndoOutcome.anotherChangeIsUnderWay)
        XCTAssertFalse(thisProcessHoldsALease(root: root))
        let named: UndoOutcome = await UndoLeaseTaking.move(.backward, in: made.journal, named: UndoJudgedStep.numbered(1), resolveRoot: { _ in root }, places: UndoMemoryPlaces())
        XCTAssertEqual(named, UndoOutcome.undone(seq: 1))
    }

    /// A course step's Undo holds every section while it runs.
    func testACourseStepsUndoHoldsTheWholeCourse() async throws {
        let made = try makeStep(["course": "TST1O", "holds": "course"], named: "course")
        let root: URL = made.root
        let courses: URL = root.appendingPathComponent("courses", isDirectory: true)
        let otherSection: UndoLeaseSeen = UndoLeaseSeen()
        UndoKillPoints.hook = { point in
            if point == .afterTheCheck {
                let holdings: [WorkLeaseFiles.Holding] = WorkLeaseFiles.heldElsewhere(courseCode: "TST1O", coursesDirectory: courses, ownPID: 0)
                otherSection.record(WorkLeaseFiles.blocking(among: holdings, asker: .aBuild, claim: nil, section: 2) != nil)
            }
            return false
        }
        let outcome: UndoOutcome = await UndoLeaseTaking.move(.backward, in: made.journal, resolveRoot: { _ in root }, places: UndoMemoryPlaces())
        XCTAssertEqual(outcome, .undone(seq: 1))
        XCTAssertEqual(otherSection.all, [true])
    }

    /// A preview of section 1 in this copy that is only up holds no step
    /// (#899 M4, Round 26: settings changed in one window are undone from a
    /// second window that is previewing), and a preview of section 1 being
    /// built does; a build of section 2 does not (named, so a red one says
    /// which). MUST FAIL with this copy's previews counted as holds.
    func testThisCopysPreviewUpHoldsNothingAndItsBuildHoldsTheSection() throws {
        let made = try makeStep(["course": "TST1O", "section": 1, "holds": "section"], named: "sibling")
        let root: URL = made.root
        try hold([["by": "thisCopy", "what": "preview", "section": 1]], root: root)
        XCTAssertTrue(isAStep(made.journal.availability(.backward, inThisCopy: UndoHoldsInThisCopy.now(), resolveRoot: { _ in root })))
        let course = try makeStep(["course": "TST1O", "section": NSNull(), "holds": "course"], named: "coursewide")
        let courseRoot: URL = course.root
        try hold([["by": "thisCopy", "what": "preview", "section": 1]], root: courseRoot)
        XCTAssertTrue(isAStep(course.journal.availability(.backward, inThisCopy: UndoHoldsInThisCopy.now(), resolveRoot: { _ in courseRoot })))
        try hold([["by": "thisCopy", "what": "previewBuild", "section": 2]], root: root)
        XCTAssertTrue(isAStep(made.journal.availability(.backward, inThisCopy: UndoHoldsInThisCopy.now(), resolveRoot: { _ in root })))
        try hold([["by": "thisCopy", "what": "previewBuild", "section": 1]], root: root)
        let answer: UndoAvailability = made.journal.availability(.backward, inThisCopy: UndoHoldsInThisCopy.now(), resolveRoot: { _ in root })
        XCTAssertFalse(isAStep(answer))
    }

    /// Another program's preview that is only up holds no step; its build
    /// of the section does (#899 M4). MUST FAIL with a preview lease file
    /// counted as a hold.
    func testAnotherProgramsPreviewUpHoldsNothing() throws {
        let made = try makeStep(["course": "TST1O", "section": 1, "holds": "section"], named: "otherpreview")
        let root: URL = made.root
        try writeLeaseOfAnotherProgram(kind: WorkLeaseFiles.previewKind, sections: [1], root: root)
        XCTAssertTrue(isAStep(made.journal.availability(.backward, inThisCopy: UndoHoldsInThisCopy.now(), resolveRoot: { _ in root })))
        try writeLeaseOfAnotherProgram(kind: WorkLeaseFiles.buildKind, sections: [1], root: root)
        XCTAssertFalse(isAStep(made.journal.availability(.backward, inThisCopy: UndoHoldsInThisCopy.now(), resolveRoot: { _ in root })))
    }

    /// A step with no course is never held.
    func testAStepWithNoCourseIsNeverHeld() throws {
        let made = try makeStep(["course": NSNull()], named: "nocourse")
        let root: URL = made.root
        try hold([["by": "thisCopy", "what": "renameCourse"]], root: root)
        XCTAssertTrue(isAStep(made.journal.availability(.backward, inThisCopy: UndoHoldsInThisCopy.now(), resolveRoot: { _ in root })))
    }
}

/// #899 u7-10c, LOW 1 of the sweep of window int28: an Undo runs recovery
/// before it judges, so the step it judged is the step it moves, and the
/// list's move answers that another change is under way for any other.
extension UndoHoldsTheLeaseTests {

    // MARK: - Functions: helpers

    /// A second change of TST1O section 1's notes, as the contract replay
    /// draws a page change: `new` becomes `newer`.
    func aSecondChange(root: URL) throws -> UndoStepDraft {
        let notes: URL = root.appendingPathComponent("courses/TST1O/notes.md")
        let before: Data = try Data(contentsOf: notes)
        let after: Data = Data("Line one: newer.\n".utf8)
        let change: UndoFileChange = UndoFileChange(relativePath: "courses/TST1O/notes.md", before: before, after: after)
        return UndoContractReplay.draft(changes: [change], root: root, action: "editPage")
    }

    func notes(in root: URL) -> String {
        let data: Data = (try? Data(contentsOf: root.appendingPathComponent("courses/TST1O/notes.md"))) ?? Data()
        return String(decoding: data, as: UTF8.self)
    }

    // MARK: - Functions: tests

    /// The newest step is a dead process's, begun and never finished: the
    /// judging alone would say "another change is under way". Recovery runs
    /// first, settles it, and the Undo of the step under it holds that
    /// step's section while it moves. MUST FAIL with recovery left to the
    /// move, after a judging that took no lease.
    func testAnUndoAfterADeadProcesssStepHoldsItsSection() async throws {
        let made = try makeStep(["course": "TST1O", "section": 1, "holds": "section"], named: "dead-newest")
        let root: URL = made.root
        let courses: URL = root.appendingPathComponent("courses", isDirectory: true)
        let dying: UndoJournal = UndoJournal(folderURL: made.journal.folderURL, process: UndoContractReplay.goneProcess)
        let draft: UndoStepDraft = try aSecondChange(root: root)
        _ = try JournaledWrite.begin(draft, ops: JournaledWrite.ops(for: draft), in: dying)
        let sectionOne: UndoLeaseSeen = UndoLeaseSeen()
        UndoKillPoints.hook = { point in
            if point == .afterTheCheck {
                let holdings: [WorkLeaseFiles.Holding] = WorkLeaseFiles.heldElsewhere(courseCode: "TST1O", coursesDirectory: courses, ownPID: 0)
                sectionOne.record(WorkLeaseFiles.blocking(among: holdings, asker: .aBuild, claim: nil, section: 1) != nil)
            }
            return false
        }

        let outcome: UndoOutcome = await UndoLeaseTaking.move(.backward, in: made.journal, resolveRoot: { _ in root }, places: UndoMemoryPlaces())

        XCTAssertEqual(outcome, .undone(seq: 1))
        XCTAssertEqual(sectionOne.all, [true], "the Undo moved section 1 holding its lease")
        XCTAssertFalse(thisProcessHoldsALease(root: root))
    }

    /// A step made between the judging and the move: the move finds a step
    /// other than the one judged, takes nothing of it, and answers that
    /// another change is under way. MUST FAIL with the newer step undone
    /// under the older one's judging.
    func testAStepMadeAfterTheJudgingIsNotUndone() async throws {
        let made = try makeStep(["course": "TST1O", "section": 1, "holds": "section"], named: "made-after")
        let root: URL = made.root
        let draft: UndoStepDraft = try aSecondChange(root: root)
        let journal: UndoJournal = made.journal
        UndoLeaseTaking.afterTheJudging = {
            XCTAssertEqual(JournaledWrite.perform(draft, in: journal), .applied(seq: 2))
        }

        let outcome: UndoOutcome = await UndoLeaseTaking.move(.backward, in: made.journal, resolveRoot: { _ in root }, places: UndoMemoryPlaces())

        XCTAssertEqual(outcome, .anotherChangeIsUnderWay)
        XCTAssertEqual(notes(in: root), "Line one: newer.\n", "the newer step is left as it was made")
        XCTAssertFalse(thisProcessHoldsALease(root: root))
    }
}
