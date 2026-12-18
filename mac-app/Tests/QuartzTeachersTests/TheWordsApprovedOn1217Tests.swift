import XCTest
@testable import QuartzTeachers

/// #899 Mac A: Round 33 number 1 of 2026-12-12-RULINGS-pm (2026-12-17), the
/// Mac's half. An Edit > Undo or Redo that cannot go ahead never ends in
/// silence where a teacher's page, folder or the course's settings can be
/// named, and a full disk says so. The contract's rows are compared in
/// `UndoSweepFindingsTests.testTheUndoLinesSentencesAreTheContracts`.
final class TheWordsApprovedOn1217Tests: XCTestCase {

    // MARK: - Functions

    private func judged(_ title: String) -> UndoMenuJudgedAnswer {
        return UndoMenuJudgedAnswer(
            isEnabled: true, title: title, course: "ICS3U", hasWorkingFolder: true,
            workingFolderID: "id", workingFolderPath: "/scratch", seq: 4, courseAfterTheMove: "ICS3U"
        )
    }

    private func said(
        _ refusal: UndoRefusal, _ direction: UndoDirection, title: String = "Undo Publish Pages", openVaultPaths: [String] = []
    ) -> String? {
        let outcome: UndoOutcome = UndoOutcome.refused(refusal, clearedTheList: false)
        return EditUndoWording.whatToSay(outcome, direction, judged: judged(title), openVaultPaths: openVaultPaths)?.sentence
    }

    /// A page held by another program could not be changed. MUST FAIL with
    /// nothing said.
    func testAPageInUseSaysItCouldNotBeChanged() {
        XCTAssertEqual(
            said(.fileIsInUse(path: "courses/ICS3U/Section 1/Classes/Unit 1, Day 1.md"), .backward),
            "Plantoir could not undo Publish Pages, because “Unit 1, Day 1” could not be changed. Wait a moment, then choose Edit > Undo again."
        )
    }

    /// A page that cannot be written says the same; Redo says "redo".
    func testAPageThatCannotBeWrittenSaysItCouldNotBeChangedOnRedoToo() {
        XCTAssertEqual(
            said(.couldNotWrite(path: "courses/ICS3U/Section 1/Classes/Unit 1, Day 1.md"), .forward, title: "Redo Publish Pages"),
            "Plantoir could not redo Publish Pages, because “Unit 1, Day 1” could not be changed. Wait a moment, then choose Edit > Redo again."
        )
    }

    /// A full disk says so, and the trail line says why. MUST FAIL with
    /// "could not be changed" said, or with "your Mac's disk" (Round 33
    /// number 1 approved "this Mac's disk" word for word).
    func testAFullDiskSaysThisMacsDiskIsFull() {
        let refusal: UndoRefusal = .couldNotWrite(path: "courses/ICS3U/Section 1/Classes/Unit 1, Day 1.md", diskIsFull: true)
        XCTAssertEqual(
            said(refusal, .backward),
            "Plantoir could not undo Publish Pages, because this Mac's disk is full. Make some room, then choose Edit > Undo again."
        )
        XCTAssertEqual(
            said(refusal, .forward, title: "Redo Publish Pages"),
            "Plantoir could not redo Publish Pages, because this Mac's disk is full. Make some room, then choose Edit > Redo again."
        )
        XCTAssertEqual(
            EditUndoWording.reason(of: UndoOutcome.refused(refusal, clearedTheList: false)),
            "nothing could be written to courses/ICS3U/Section 1/Classes/Unit 1, Day 1.md, because the disk is full"
        )
    }

    /// The contract carries both approved words for `{disk}`: the Mac's
    /// "this Mac's disk", Windows' "your PC's disk".
    func testTheContractCarriesBothDisksWords() throws {
        let rules: [String: Any] = try UndoContractReplay.contract("shared-rules.json")
        let undo: [String: Any] = try XCTUnwrap(rules["undo"] as? [String: Any])
        let wording: [String: Any] = try XCTUnwrap(undo["wording"] as? [String: Any])
        let disk: [String: Any] = try XCTUnwrap(wording["diskFullDisk"] as? [String: Any])
        XCTAssertEqual(disk["placeholder"] as? String, "{disk}")
        XCTAssertEqual(disk["mac"] as? String, EditUndoWording.diskFullDisk)
        XCTAssertEqual(disk["windows"] as? String, "your PC's disk")
    }

    /// Through `UndoCheck`: a staging write that fails as a full disk does
    /// (ENOSPC) is refused as `couldNotWrite` with `diskIsFull`, and says
    /// the disk is full. MUST FAIL with `stagingFoundTheDiskFull` never set.
    func testAFullDiskDuringTheStagingWriteIsReportedAsAFullDisk() throws {
        let parent: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("words-1217-\(UUID().uuidString)", isDirectory: true)
        defer {
            UndoKillPoints.stagingWriteFailsAt = nil
            try? FileManager.default.removeItem(at: parent)
        }
        let place: (root: URL, journalFolder: URL) = try UndoContractReplay.scratch(under: parent, named: "full-disk")
        let path: String = "courses/TST1O/Section 1/Classes/Page 1.md"
        try UndoContractReplay.write("---\ntitle: Page 1\npublish: false\n---\nBody.\n", to: path, in: place.root)
        let journal: UndoJournal = UndoJournal(folderURL: place.journalFolder)
        let stepChanges: [UndoFileChange] = UndoContractReplay.changes(setting: [(path: path, key: "publish", line: "publish: true")], in: place.root)
        _ = JournaledWrite.perform(UndoContractReplay.draft(changes: stepChanges, root: place.root, action: "publishPages"), in: journal)
        UndoKillPoints.stagingWriteFailsAt = { index in index == 0 }
        let outcome: UndoOutcome = journal.undoNewest(resolveRoot: { _ in place.root })
        UndoKillPoints.stagingWriteFailsAt = nil
        guard case .refused(.couldNotWrite(let refusedPath, let diskIsFull), _) = outcome else {
            return XCTFail("not refused as couldNotWrite: \(outcome)")
        }
        XCTAssertEqual(refusedPath, path)
        XCTAssertTrue(diskIsFull)
        XCTAssertEqual(
            EditUndoWording.whatToSay(outcome, .backward, judged: judged("Undo Publish Pages"))?.sentence,
            "Plantoir could not undo Publish Pages, because this Mac's disk is full. Make some room, then choose Edit > Undo again."
        )
    }

    /// The course's settings are "this course's settings", never their
    /// file name. MUST FAIL with "course_config" said.
    func testTheCourseSettingsAreNamedAsThisCoursesSettings() {
        XCTAssertEqual(
            said(.fileIsInUse(path: "courses/ICS3U/course_config.json"), .backward, title: "Undo Save Course Settings"),
            "Plantoir could not undo Save Course Settings, because this course's settings could not be changed. Wait a moment, then choose Edit > Undo again."
        )
    }

    /// A file Plantoir keeps for itself is never named: nothing is said
    /// (its words are Russell's to give), and the trail line names it.
    func testAFileOfPlantoirsOwnIsNeverNamed() {
        XCTAssertNil(said(.couldNotWrite(path: "courses/ICS3U/.publish_state"), .backward))
        XCTAssertNil(said(.couldNotWrite(path: "courses/ICS3U/Section 1/site.css"), .backward))
        XCTAssertNil(said(.couldNotWrite(path: "preference:deployTokenExpiry"), .backward))
        XCTAssertNil(said(.notReadable, .backward))
        XCTAssertEqual(
            EditUndoWording.reason(of: UndoOutcome.refused(.couldNotWrite(path: "courses/ICS3U/Section 1/site.css"), clearedTheList: false)),
            "nothing could be written to courses/ICS3U/Section 1/site.css"
        )
    }

    /// The review of Mac A, M1: any file of the teacher's is named as the
    /// Finder shows it, extension kept: a picture, a video, a page whose
    /// name holds a dot. MUST FAIL with nothing said for the picture.
    func testAnyFileOfTheTeachersIsNamedAsTheFinderShowsIt() {
        XCTAssertEqual(
            said(.fileIsInUse(path: "courses/ICS3U/Section 1/Classes/attachments/IMG_0042.JPG"), .backward),
            "Plantoir could not undo Publish Pages, because “IMG_0042.JPG” could not be changed. Wait a moment, then choose Edit > Undo again."
        )
        XCTAssertEqual(
            said(.couldNotWrite(path: "courses/ICS3U/Section 1/clip.mp4"), .forward, title: "Redo Publish Pages"),
            "Plantoir could not redo Publish Pages, because “clip.mp4” could not be changed. Wait a moment, then choose Edit > Redo again."
        )
        XCTAssertEqual(
            said(.couldNotWrite(path: "courses/ICS3U/Section 1/Classes/Unit 1. Introduction.md"), .backward),
            "Plantoir could not undo Publish Pages, because “Unit 1. Introduction” could not be changed. Wait a moment, then choose Edit > Undo again."
        )
    }

    /// The review of Mac A, M1: a refusal with no words of its own says
    /// nothing in the assistant window either, never "There is nothing to
    /// undo", which would be untrue with the step still on the list. MUST
    /// FAIL with the nothing-to-undo reply.
    @MainActor
    func testTheWindowNeverSaysNothingToUndoForAStepStillOnTheList() {
        for direction in [UndoDirection.backward, UndoDirection.forward] {
            let reply: AssistToolOutcome = AssistToolRunner.outcome(ofTheWindows: .refusedWithoutWords, direction: direction)
            XCTAssertEqual(reply.summary, "")
            XCTAssertNotEqual(reply.detail, AssistWording.nothingToUndoInThisWorkingFolder)
            XCTAssertNotEqual(reply.detail, AssistWording.nothingToRedoInThisWorkingFolder)
            XCTAssertFalse(reply.shouldContinue)
        }
    }

    /// A folder of the teacher's is named by its own name.
    func testAFolderIsNamedByItsOwnName() {
        XCTAssertEqual(
            said(.couldNotWrite(path: "/Users/teacher/Sites/Section 2"), .backward, title: "Undo Deploy"),
            "Plantoir could not undo Deploy, because “Section 2” could not be changed. Wait a moment, then choose Edit > Undo again."
        )
    }

    /// A page that cannot be read now, or whose kept content is gone, is
    /// named the same way.
    func testAPageThatCannotBeReadNowOrWhoseContentIsGoneSaysItCouldNotBeChanged() {
        let sentence: String = "Plantoir could not undo Publish Pages, because “Lesson 3” could not be changed. Wait a moment, then choose Edit > Undo again."
        XCTAssertEqual(said(.cannotTellNow(path: "courses/ICS3U/Lesson 3.md"), .backward), sentence)
        XCTAssertEqual(said(.contentMissing(path: "courses/ICS3U/Lesson 3.md"), .backward), sentence)
    }

    /// A Settings change's plain "Undo" writes only this Mac's
    /// preferences, never the course's settings; no words are ruled for a
    /// plain item (Russell's to give), so it still says nothing in the menu,
    /// and the window says nothing (above).
    func testASettingsChangeSaysNothing() {
        XCTAssertNil(said(.couldNotWrite(path: "preference:deployTokenExpiry"), .backward, title: "Undo"))
        XCTAssertNil(said(.changedSince(firstPath: "preference:deployTokenExpiry", others: 0), .backward, title: "Undo"))
    }

    // MARK: - Round 38 number 1 (#899 Mac E): a file in use names who uses it

    /// A file that is not the teacher's, in use by a program Plantoir
    /// cannot name: "another program". MUST FAIL with nothing said.
    func testAFileOfPlantoirsOwnInUseSaysAnotherProgramIsUsingIt() {
        XCTAssertEqual(
            said(.fileIsInUse(path: "courses/ICS3U/Section 1/site.css"), .backward),
            "Plantoir could not undo Publish Pages, because another program is using one of this course's files. Close any program that has this course open, then choose Edit > Undo again."
        )
        XCTAssertEqual(
            said(.fileIsInUse(path: "courses/ICS3U/.obsidian/workspace.json"), .forward, title: "Redo Publish Pages"),
            "Plantoir could not redo Publish Pages, because another program is using one of this course's files. Close any program that has this course open, then choose Edit > Redo again."
        )
    }

    /// The course open in Obsidian, the file inside it: Obsidian is named.
    /// A vault elsewhere names no one. MUST FAIL with "another program".
    func testAFileInsideAVaultOpenInObsidianNamesObsidian() {
        XCTAssertEqual(
            said(.fileIsInUse(path: "courses/ICS3U/.obsidian/workspace.json"), .backward, openVaultPaths: ["/scratch/courses/ICS3U"]),
            "Plantoir could not undo Publish Pages, because Obsidian is using one of this course's files. Close Obsidian, then choose Edit > Undo again."
        )
        XCTAssertEqual(
            said(.fileIsInUse(path: "courses/ICS3U/Section 1/site.css"), .forward, title: "Redo Publish Pages", openVaultPaths: ["/scratch/courses/ICS3U"]),
            "Plantoir could not redo Publish Pages, because Obsidian is using one of this course's files. Close Obsidian, then choose Edit > Redo again."
        )
        XCTAssertEqual(
            said(.fileIsInUse(path: "courses/ICS3U/Section 1/site.css"), .backward, openVaultPaths: ["/scratch/courses/ICS3U 2"]),
            "Plantoir could not undo Publish Pages, because another program is using one of this course's files. Close any program that has this course open, then choose Edit > Undo again."
        )
    }

    /// A Settings change's plain "Undo" stopped by a file in use says "this
    /// change" in place of the action's name. MUST FAIL with nothing said.
    func testAPlainUndoInUseSaysThisChange() {
        XCTAssertEqual(
            said(.fileIsInUse(path: "courses/ICS3U/Lesson 3.md"), .backward, title: "Undo"),
            "Plantoir could not undo this change, because another program is using one of this course's files. Close any program that has this course open, then choose Edit > Undo again."
        )
        XCTAssertEqual(
            said(.fileIsInUse(path: "courses/ICS3U/Lesson 3.md"), .forward, title: "Redo", openVaultPaths: ["/scratch/courses/ICS3U"]),
            "Plantoir could not redo this change, because Obsidian is using one of this course's files. Close Obsidian, then choose Edit > Redo again."
        )
    }

    /// A file that is plainly not held by another program (locked, read
    /// only, no permission, a full disk) is never said to be in use: a
    /// failed change with such an error is `couldNotWrite`. MUST FAIL if a
    /// locked file is called in use.
    func testALockedOrReadOnlyFileIsNeverCalledInUse() {
        XCTAssertEqual(UndoSwap.refusal(forAFailedChangeOf: "a.css", failure: EPERM), .couldNotWrite(path: "a.css"))
        XCTAssertEqual(UndoSwap.refusal(forAFailedChangeOf: "a.css", failure: EACCES), .couldNotWrite(path: "a.css"))
        XCTAssertEqual(UndoSwap.refusal(forAFailedChangeOf: "a.css", failure: EROFS), .couldNotWrite(path: "a.css"))
        XCTAssertEqual(UndoSwap.refusal(forAFailedChangeOf: "a.css", failure: ENOSPC), .couldNotWrite(path: "a.css", diskIsFull: true))
        XCTAssertEqual(UndoSwap.refusal(forAFailedChangeOf: "a.css", failure: EBUSY), .fileIsInUse(path: "a.css"))
        XCTAssertNil(said(.couldNotWrite(path: "courses/ICS3U/Section 1/site.css"), .backward, openVaultPaths: ["/scratch/courses/ICS3U"]))
    }

    /// The four sentences are the contract's, with its placeholders.
    func testTheInUseSentencesAreTheContracts() throws {
        let rules: [String: Any] = try UndoContractReplay.contract("shared-rules.json")
        let undo: [String: Any] = try XCTUnwrap(rules["undo"] as? [String: Any])
        let wording: [String: Any] = try XCTUnwrap(undo["wording"] as? [String: Any])
        XCTAssertEqual(EditUndoWording.inUseByAProgram(.backward, action: "{action}", program: "{program}"), wording["editUndoInUseByAProgram"] as? String)
        XCTAssertEqual(EditUndoWording.inUseByAProgram(.forward, action: "{action}", program: "{program}"), wording["editRedoInUseByAProgram"] as? String)
        XCTAssertEqual(EditUndoWording.inUseByAnotherProgram(.backward, action: "{action}"), wording["editUndoInUseByAnotherProgram"] as? String)
        XCTAssertEqual(EditUndoWording.inUseByAnotherProgram(.forward, action: "{action}"), wording["editRedoInUseByAnotherProgram"] as? String)
        let settings: [String: Any] = try XCTUnwrap(wording["inUseSettingsChangeAction"] as? [String: Any])
        XCTAssertEqual(EditUndoWording.settingsChangeAction, settings["words"] as? String)
        XCTAssertEqual(settings["placeholder"] as? String, "{action}")
        let program: [String: Any] = try XCTUnwrap(wording["inUseProgram"] as? [String: Any])
        XCTAssertEqual(EditUndoWording.obsidianProgramName, program["obsidian"] as? String)
    }

    /// Get Ready's finished sheet points at Edit > Undo, then the backup
    /// (Round 33 number 3). MUST FAIL with the old sentence, which named
    /// the section's menu and quitting.
    func testGetReadysFinishedSheetPointsAtEditUndo() {
        XCTAssertEqual(
            StartOfYearWording.takeThisBack(backup: "TST1O 2026-12-17 09.00.zip"),
            "To take this back, choose Edit > Undo. After that, the backup “\(BackupItem.nameAsShown("TST1O 2026-12-17 09.00.zip"))” is the way back."
        )
        XCTAssertTrue(StartOfYearWording.takeThisBack(backup: "x.zip").hasPrefix("To take this back, choose Edit > Undo. After that, the backup “"))
    }

    /// The four steps that wait for Obsidian say their own names (Round 33
    /// number 2).
    func testTheFourStepsThatWaitForObsidianSayTheirOwnNames() {
        let questions: [UndoObsidianHold.Question] = [.undoNewCourse, .undoInstallExampleCourse, .undoImportForReference, .undoKeepACopyForReference]
        var sentences: [String] = []
        for question in questions {
            sentences.append(EditUndoWording.obsidianDidNotClose(.backward, action: EditUndoWording.actionName(of: question)))
        }
        XCTAssertEqual(sentences, [
            "Plantoir did not undo New Course, because Obsidian is still open. Close Obsidian, then choose Edit > Undo again.",
            "Plantoir did not undo Install Example Course, because Obsidian is still open. Close Obsidian, then choose Edit > Undo again.",
            "Plantoir did not undo Import for Reference, because Obsidian is still open. Close Obsidian, then choose Edit > Undo again.",
            "Plantoir did not undo Keep a Copy for Reference, because Obsidian is still open. Close Obsidian, then choose Edit > Undo again.",
        ])
    }
}
