import XCTest
@testable import QuartzTeachers

/// An Undo that moves or takes away a course's folder asks about Obsidian
/// first (#899 U4d-6b): `UndoObsidianHold` answers for a step and a
/// direction, `CourseRenamer.obsidianQuestion(for:openVaultCount:)` holds
/// Russell's words, and `WorkspaceModel.closingObsidian` is the rename's
/// close, act, repoint and reopen sequence with the act passed in.
@MainActor
final class UndoObsidianHoldTests: XCTestCase {

    // MARK: - Stored properties

    let root: URL = URL(fileURLWithPath: "/Users/teacher/Teaching", isDirectory: true)

    /// What the fakes were asked to do, in order.
    var calls: [String] = []

    // MARK: - Computed properties

    var oldPlace: String {
        return root.appendingPathComponent("courses/ICS3U").path
    }

    var newPlace: String {
        return root.appendingPathComponent("courses/ICS4U").path
    }

    var otherCourse: String {
        return root.appendingPathComponent("courses/MPM2D").path
    }

    var fakes: WorkspaceModel.ObsidianCalls {
        return WorkspaceModel.ObsidianCalls(
            quit: {
                self.calls.append("quit")
            },
            repoint: { (oldFolder: String, newFolder: String) in
                self.calls.append("repoint \(oldFolder) -> \(newFolder)")
            },
            reopen: { (vaultPaths: [String]) in
                self.calls.append("reopen \(vaultPaths.joined(separator: " | "))")
            }
        )
    }

    // MARK: - Steps

    /// Row 6's recorded step (`renameCourse` in
    /// `contracts/undo-action-steps.json`): the course folder's move, then
    /// `course_code` at the new place.
    func renameCourseStep() -> UndoStep {
        var move: UndoOp = UndoOp(kind: "move", path: nil)
        move.from = "courses/ICS3U"
        move.to = "courses/ICS4U"
        move.listingSha = "listing"
        var code: UndoOp = UndoOp(kind: "editJSON", path: "courses/ICS4U/course_config.json")
        code.keyPath = ["course_code"]
        return step(action: CourseRenamer.renameCourseAction, ops: [move, code])
    }

    /// A step that lands a whole course: one `createTree` at its place.
    func landingStep(action: String, at path: String = "courses/HIST1O") -> UndoStep {
        var tree: UndoOp = UndoOp(kind: "createTree", path: path)
        tree.listingSha = "listing"
        return step(action: action, ops: [tree])
    }

    /// A Rename Folder step: a folder inside a course moves.
    func renameFolderStep() -> UndoStep {
        var move: UndoOp = UndoOp(kind: "move", path: nil)
        move.from = "courses/ICS3U/Tasks"
        move.to = "courses/ICS3U/Activities"
        move.listingSha = "listing"
        return step(action: "renameFolder", ops: [move])
    }

    func step(action: String, ops: [UndoOp]) -> UndoStep {
        return UndoStep(
            seq: 1,
            madeAt: "2026-12-12T10:00:00Z",
            action: UndoAction(key: action, arguments: [:]),
            madeBy: "menu",
            workingFolder: UndoWorkingFolder(id: "folder", pathAtTheTime: root.path),
            course: "ICS4U",
            section: nil,
            actionClass: "course",
            holds: "course",
            ops: ops
        )
    }

    func answer(_ step: UndoStep, _ direction: UndoObsidianHold.Direction, open: [String]) -> UndoObsidianHold.Answer {
        return UndoObsidianHold.answer(for: step, direction: direction, root: root, openVaultPaths: open)
    }

    // MARK: - 1. Undo Rename Course with the course open

    func testUndoRenameCourseWithTheCourseOpenAsksTheRenamesUndoQuestion() {
        let open: [String] = [otherCourse, newPlace]
        let expected: UndoObsidianHold.Request = UndoObsidianHold.Request(
            question: .undoRenameCourse,
            from: newPlace,
            after: .movedTo(oldPlace),
            openVaultPaths: open
        )
        XCTAssertEqual(answer(renameCourseStep(), .undo, open: open), .closeObsidianFirst(expected))
        XCTAssertEqual(expected.courseFolderName, "ICS4U")
    }

    func testRedoRenameCourseWithTheCourseOpenAsksTheForwardRenamesQuestion() {
        let open: [String] = [oldPlace]
        let expected: UndoObsidianHold.Request = UndoObsidianHold.Request(
            question: .redoRenameCourse,
            from: oldPlace,
            after: .movedTo(newPlace),
            openVaultPaths: open
        )
        XCTAssertEqual(answer(renameCourseStep(), .redo, open: open), .closeObsidianFirst(expected))
    }

    func testAVaultOpenOnAFolderInsideTheCourseAsks() {
        let section: String = newPlace + "/section1"
        guard case .closeObsidianFirst(let request) = answer(renameCourseStep(), .undo, open: [section]) else {
            return XCTFail("a vault inside the course is stranded by the move too")
        }
        XCTAssertEqual(request.question, .undoRenameCourse)
    }

    // MARK: - 2. No vault, or only another course's

    func testNoVaultOpenAsksNothing() {
        XCTAssertEqual(answer(renameCourseStep(), .undo, open: []), .noQuestion)
        XCTAssertEqual(answer(renameCourseStep(), .redo, open: []), .noQuestion)
    }

    func testOnlyAnotherCoursesVaultOpenAsksNothing() {
        let open: [String] = [otherCourse, root.appendingPathComponent("courses/ICS4U-2025").path]
        XCTAssertEqual(answer(renameCourseStep(), .undo, open: open), .noQuestion)
        // The course's old place, open before an Undo, is not where the
        // folder is now.
        XCTAssertEqual(answer(renameCourseStep(), .undo, open: [oldPlace]), .noQuestion)
    }

    func testAVaultHoldingTheWholeCoursesFolderAsksNothing() {
        let open: [String] = [root.appendingPathComponent("courses").path]
        XCTAssertEqual(answer(renameCourseStep(), .undo, open: open), .noQuestion)
    }

    // MARK: - 3. A step that lands a whole course

    func testUndoNewCourseWithItsVaultOpenAsksTheNewCourseQuestion() {
        let place: String = root.appendingPathComponent("courses/HIST1O").path
        let expected: UndoObsidianHold.Request = UndoObsidianHold.Request(
            question: .undoNewCourse,
            from: place,
            after: .takenOut,
            openVaultPaths: [place]
        )
        XCTAssertEqual(answer(landingStep(action: "newCourse"), .undo, open: [place]), .closeObsidianFirst(expected))
    }

    func testRedoNewCourseAsksNothing() {
        let place: String = root.appendingPathComponent("courses/HIST1O").path
        XCTAssertEqual(answer(landingStep(action: "newCourse"), .redo, open: [place]), .noQuestion)
    }

    func testEachActionThatLandsACourseNamesItsOwnQuestion() {
        let kinds: [(action: String, question: UndoObsidianHold.Question)] = [
            (action: "newCourse", question: .undoNewCourse),
            (action: "installExampleCourse", question: .undoInstallExampleCourse),
            (action: "importForReference", question: .undoImportForReference),
            (action: "keepACopyForReference", question: .undoKeepACopyForReference),
            (action: "restoreFromArchive", question: .undoRestoreFromArchive),
            (action: "restoreFromBackup", question: .undoRestoreFromBackup),
        ]
        let place: String = root.appendingPathComponent("courses/HIST1O").path
        for kind in kinds {
            guard case .closeObsidianFirst(let request) = answer(landingStep(action: kind.action), .undo, open: [place]) else {
                XCTFail("\(kind.action) asks nothing")
                continue
            }
            XCTAssertEqual(request.question, kind.question, kind.action)
            XCTAssertEqual(request.after, .takenOut, kind.action)
        }
    }

    /// Round 41 number 2 (2026-12-19): Undo of Restore from Archive says
    /// its own menu name in both sentences, from the step to the words.
    /// MUST FAIL while the step is asked about as a New Course.
    func testUndoRestoreFromArchiveSaysItsOwnNameInBothSentences() throws {
        let place: String = root.appendingPathComponent("courses/HIST1O").path
        let step: UndoStep = landingStep(action: CourseRestorer.restoreArchivedAction)
        guard case .closeObsidianFirst(let request) = answer(step, .undo, open: [place]) else {
            XCTFail("asks nothing")
            return
        }
        XCTAssertEqual(request.after, .takenOut)
        let asked: String = CourseRenamer.obsidianQuestion(for: request.question, openVaultCount: 1)
        let stillOpen: String = EditUndoWording.obsidianDidNotClose(.backward, action: EditUndoWording.actionName(of: request.question))
        XCTAssertEqual(
            asked,
            "Undo Restore from Archive removes this course’s folder, which is currently open in Obsidian.\n\n"
                + "To ensure that Obsidian does not show you files that have been removed by Plantoir, Obsidian should be closed. "
                + "Proceed, closing Obsidian for you?"
        )
        XCTAssertEqual(
            stillOpen,
            "Plantoir did not undo Restore from Archive, because Obsidian is still open. Close Obsidian, then choose Edit > Undo again."
        )
        let rules: [String: Any] = try UndoContractReplay.contract("shared-rules.json")
        let undo: [String: Any] = try XCTUnwrap(rules["undo"] as? [String: Any])
        let wording: [String: Any] = try XCTUnwrap(undo["wording"] as? [String: Any])
        XCTAssertEqual(asked, wording["undoRestoreFromArchiveObsidianQuestion"] as? String)
        XCTAssertEqual(stillOpen, wording["undoRestoreFromArchiveObsidianDidNotClose"] as? String)
        XCTAssertEqual(answer(step, .redo, open: [place]), .noQuestion)
    }

    /// Round 42 number 14 (2026-12-22): Undo of Restore from Backup, when
    /// it takes the course's folder away, says its own menu name in both
    /// sentences. MUST FAIL while the step is asked about as a New Course.
    func testUndoRestoreFromBackupSaysItsOwnNameInBothSentences() throws {
        let place: String = root.appendingPathComponent("courses/HIST1O").path
        let step: UndoStep = landingStep(action: UndoRestoreBackupStep.actionKey)
        guard case .closeObsidianFirst(let request) = answer(step, .undo, open: [place]) else {
            XCTFail("asks nothing")
            return
        }
        XCTAssertEqual(request.after, .takenOut)
        let asked: String = CourseRenamer.obsidianQuestion(for: request.question, openVaultCount: 1)
        let action: String = EditUndoWording.actionName(of: request.question)
        let stillOpen: String = EditUndoWording.obsidianDidNotClose(.backward, action: action)
        XCTAssertEqual(
            asked,
            "Undo Restore from Backup removes this course’s folder, which is currently open in Obsidian.\n\n"
                + "To ensure that Obsidian does not show you files that have been removed by Plantoir, Obsidian should be closed. "
                + "Proceed, closing Obsidian for you?"
        )
        XCTAssertEqual(
            stillOpen,
            "Plantoir did not undo Restore from Backup, because Obsidian is still open. Close Obsidian, then choose Edit > Undo again."
        )
        let rules: [String: Any] = try UndoContractReplay.contract("shared-rules.json")
        let undo: [String: Any] = try XCTUnwrap(rules["undo"] as? [String: Any])
        let wording: [String: Any] = try XCTUnwrap(undo["wording"] as? [String: Any])
        XCTAssertEqual(asked, wording["undoRestoreFromBackupObsidianQuestion"] as? String)
        XCTAssertEqual(stillOpen, wording["undoRestoreFromBackupObsidianDidNotClose"] as? String)
        XCTAssertEqual(answer(step, .redo, open: [place]), .noQuestion)
    }

    func testAFolderMadeInsideACourseAsksNothing() {
        let place: String = root.appendingPathComponent("courses/HIST1O").path
        let addFolder: UndoStep = landingStep(action: "addFolder", at: "courses/HIST1O/Unit 2")
        XCTAssertEqual(answer(addFolder, .undo, open: [place]), .noQuestion)
    }

    // MARK: - 4. A folder inside a course moves

    func testRenameFolderAsksNothingWhateverIsOpen() {
        let inside: String = root.appendingPathComponent("courses/ICS3U/Activities").path
        let open: [String] = [oldPlace, inside, otherCourse]
        XCTAssertEqual(answer(renameFolderStep(), .undo, open: open), .noQuestion)
        XCTAssertEqual(answer(renameFolderStep(), .redo, open: open), .noQuestion)
    }

    // MARK: - 5. The words are the contract's

    func testTheWordsAreTheContracts() throws {
        let rules: [String: Any] = try UndoContractReplay.contract("shared-rules.json")
        let undo: [String: Any] = try XCTUnwrap(rules["undo"] as? [String: Any])
        let wording: [String: Any] = try XCTUnwrap(undo["wording"] as? [String: Any])
        let keys: [(key: String, question: UndoObsidianHold.Question)] = [
            (key: "undoRenameCourseObsidianQuestion", question: .undoRenameCourse),
            (key: "undoNewCourseObsidianQuestion", question: .undoNewCourse),
            (key: "undoInstallExampleCourseObsidianQuestion", question: .undoInstallExampleCourse),
            (key: "undoImportForReferenceObsidianQuestion", question: .undoImportForReference),
            (key: "undoKeepACopyForReferenceObsidianQuestion", question: .undoKeepACopyForReference),
            (key: "undoRestoreFromArchiveObsidianQuestion", question: .undoRestoreFromArchive),
            (key: "undoRestoreFromBackupObsidianQuestion", question: .undoRestoreFromBackup),
        ]
        for entry in keys {
            let sentence: String = try XCTUnwrap(wording[entry.key] as? String, entry.key)
            for vaultCount in [1, 3] {
                XCTAssertEqual(CourseRenamer.obsidianQuestion(for: entry.question, openVaultCount: vaultCount), sentence, entry.key)
            }
        }
        let title: String = try XCTUnwrap(wording["undoObsidianHoldTitle"] as? String)
        XCTAssertEqual(CourseRenamer.obsidianHoldTitle(course: "{course}"), title)
        XCTAssertEqual(CourseRenamer.obsidianHoldButton(for: .undo), wording["undoObsidianHoldUndoButton"] as? String)
        XCTAssertEqual(CourseRenamer.obsidianHoldButton(for: .redo), wording["undoObsidianHoldRedoButton"] as? String)
    }

    /// #1074 rider (Russell, pm round 4: "Add to both"): the forward
    /// rename's own alert is titled by the same words as the Undo and Redo
    /// alerts, full stop included, never a literal of its own. MUST FAIL
    /// with the literal title back in `SidebarView`.
    func testTheRenamesOwnAlertIsTitledByTheSameWords() throws {
        let views: URL = TextFieldStyleScanTests.viewsURL()
        let source: String = try String(contentsOf: views.appendingPathComponent("SidebarView.swift"), encoding: .utf8)
        XCTAssertFalse(source.contains("is open in Obsidian\""), "the rename's title is a literal of its own")
        XCTAssertTrue(source.contains("CourseRenamer.obsidianHoldTitle(course: workspace.obsidianRenameRequest?.course.code ?? \"\")"))
        XCTAssertEqual(CourseRenamer.obsidianHoldTitle(course: "HIST2O"), "HIST2O is open in Obsidian.")
    }

    func testRedoRenameCourseAsksTheForwardRenamesOwnQuestionWithEachEnding() {
        for vaultCount in [1, 2] {
            XCTAssertEqual(
                CourseRenamer.obsidianQuestion(for: .redoRenameCourse, openVaultCount: vaultCount),
                CourseRenamer.obsidianQuestion(openVaultCount: vaultCount)
            )
        }
        XCTAssertNotEqual(
            CourseRenamer.obsidianQuestion(for: .redoRenameCourse, openVaultCount: 1),
            CourseRenamer.obsidianQuestion(for: .redoRenameCourse, openVaultCount: 2)
        )
    }

    func testRussellsWordsLetterForLetterInShortParagraphs() {
        XCTAssertEqual(
            CourseRenamer.obsidianQuestion(for: .undoRenameCourse, openVaultCount: 1),
            "Undo Rename Course moves this course’s folder back to its old name, and the course is currently open in Obsidian.\n\n"
                + "To ensure that Obsidian does not show you files that are no longer there, Obsidian should be closed. "
                + "Proceed, closing Obsidian for you?"
        )
        XCTAssertEqual(
            CourseRenamer.obsidianQuestion(for: .undoNewCourse, openVaultCount: 1),
            "Undo New Course removes this course’s folder, which is currently open in Obsidian.\n\n"
                + "To ensure that Obsidian does not show you files that have been removed by Plantoir, Obsidian should be closed. "
                + "Proceed, closing Obsidian for you?"
        )
        XCTAssertEqual(CourseRenamer.obsidianHoldTitle(course: "HIST2O"), "HIST2O is open in Obsidian.")
        XCTAssertEqual(CourseRenamer.obsidianHoldButton(for: .undo), "Close Obsidian and Undo")
        XCTAssertEqual(CourseRenamer.obsidianHoldButton(for: .redo), "Close Obsidian and Redo")
    }

    // MARK: - 6. The shared sequence

    func testTheActRunsAfterTheQuitThenRepointThenReopenWithTheMovedVaultLast() async {
        let inside: String = newPlace + "/section1"
        await WorkspaceModel.closingObsidian(
            from: newPlace, after: .movedTo(oldPlace), openVaultPaths: [inside, otherCourse, newPlace], calls: fakes
        ) {
            self.calls.append("act")
            return true
        }
        XCTAssertEqual(calls, [
            "quit",
            "act",
            "repoint \(newPlace) -> \(oldPlace)",
            "reopen \(otherCourse) | \(oldPlace)/section1 | \(oldPlace)",
        ])
    }

    func testAnActThatFailsRepointsNothingAndReopensEveryVaultWhereItWas() async {
        await WorkspaceModel.closingObsidian(
            from: newPlace, after: .movedTo(oldPlace), openVaultPaths: [newPlace, otherCourse], calls: fakes
        ) {
            self.calls.append("act")
            return false
        }
        XCTAssertEqual(calls, ["quit", "act", "reopen \(newPlace) | \(otherCourse)"])
    }

    func testAFolderTakenOutLeavesItsVaultsOutOfTheReopen() async {
        let place: String = root.appendingPathComponent("courses/HIST1O").path
        await WorkspaceModel.closingObsidian(
            from: place, after: .takenOut, openVaultPaths: [place, otherCourse, place + "/section1"], calls: fakes
        ) {
            self.calls.append("act")
            return true
        }
        XCTAssertEqual(calls, ["quit", "act", "reopen \(otherCourse)"])
    }

    func testAFolderNotTakenOutAfterAllReopensEveryVault() async {
        let place: String = root.appendingPathComponent("courses/HIST1O").path
        await WorkspaceModel.closingObsidian(
            from: place, after: .takenOut, openVaultPaths: [place, otherCourse], calls: fakes
        ) {
            self.calls.append("act")
            return false
        }
        XCTAssertEqual(calls, ["quit", "act", "reopen \(place) | \(otherCourse)"])
    }

    /// #899 u7-25, Round 28 number 4: an Undo or Redo whose quit leaves
    /// Obsidian running takes no act, repoints and reopens nothing, and
    /// answers false. MUST FAIL with the act taken after the quit.
    func testAnUndoWithObsidianStillRunningTakesNoAct() async {
        var stillRunning: WorkspaceModel.ObsidianCalls = fakes
        stillRunning.isStillRunning = { () -> Bool in true }
        let acted: Bool = await WorkspaceModel.closingObsidian(
            from: newPlace, after: .movedTo(oldPlace), openVaultPaths: [newPlace], calls: stillRunning, stopIfStillRunning: true
        ) {
            self.calls.append("act")
            return true
        }
        XCTAssertFalse(acted)
        XCTAssertEqual(calls, ["quit"])
    }

    /// The forward rename keeps its own behaviour: it goes on after the
    /// quit whatever Obsidian does (#899 u7-25 leaves it as it is).
    func testTheForwardRenameGoesOnAfterTheQuitAsBefore() async {
        var stillRunning: WorkspaceModel.ObsidianCalls = fakes
        stillRunning.isStillRunning = { () -> Bool in true }
        let acted: Bool = await WorkspaceModel.closingObsidian(
            from: newPlace, after: .movedTo(oldPlace), openVaultPaths: [newPlace], calls: stillRunning
        ) {
            self.calls.append("act")
            return true
        }
        XCTAssertTrue(acted)
        XCTAssertEqual(calls.first, "quit")
        XCTAssertEqual(calls.dropFirst().first, "act")
    }

    // MARK: - 6. The rename's own path, today's calls in today's order

    func makeWorkspace() throws -> (root: URL, workspace: WorkspaceModel, course: Course) {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        let trailFolder: URL = made.root.appendingPathComponent("trail")
        try FileManager.default.createDirectory(at: trailFolder, withIntermediateDirectories: true)
        let previousTrail: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: trailFolder)
        let madeRoot: URL = made.root
        addTeardownBlock {
            MainActor.assumeIsolated {
                ActivityTrail.store = previousTrail
            }
            try? FileManager.default.removeItem(at: madeRoot)
        }
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.chooseWorkspace(at: made.root)
        var found: Course? = nil
        for candidate in workspace.courses where candidate.code == "ICS3U" {
            found = candidate
        }
        return (made.root, workspace, try XCTUnwrap(found))
    }

    func testTheRenamesOwnPathMakesTodaysCallsInTodaysOrder() async throws {
        let made = try makeWorkspace()
        let oldPath: String = made.course.directoryURL.path
        let newPath: String = try XCTUnwrap(made.workspace.coursesDirectoryURL).appendingPathComponent("ICS4U").path
        let elsewhere: String = "/Users/teacher/Notes"
        let request: CourseRenamer.ObsidianRequest = CourseRenamer.ObsidianRequest(
            course: made.course, requestedCode: "ICS4U", openVaultPaths: [oldPath, elsewhere, oldPath + "/section1"]
        )
        await made.workspace.renameClosingObsidian(request, calls: fakes)
        XCTAssertNil(made.workspace.renameProblem)
        XCTAssertTrue(FileManager.default.fileExists(atPath: newPath))
        XCTAssertEqual(calls, [
            "quit",
            "repoint \(oldPath) -> \(newPath)",
            "reopen \(elsewhere) | \(newPath) | \(newPath)/section1",
        ])
    }

    func testARenameThatFailsReopensEveryVaultWhereItWas() async throws {
        let made = try makeWorkspace()
        let oldPath: String = made.course.directoryURL.path
        let taken: URL = try XCTUnwrap(made.workspace.coursesDirectoryURL).appendingPathComponent("ICS4U")
        try FileManager.default.createDirectory(at: taken, withIntermediateDirectories: true)
        let request: CourseRenamer.ObsidianRequest = CourseRenamer.ObsidianRequest(
            course: made.course, requestedCode: "ICS4U", openVaultPaths: [oldPath]
        )
        await made.workspace.renameClosingObsidian(request, calls: fakes)
        XCTAssertNotNil(made.workspace.renameProblem)
        XCTAssertEqual(calls, ["quit", "reopen \(oldPath)"])
    }
}
