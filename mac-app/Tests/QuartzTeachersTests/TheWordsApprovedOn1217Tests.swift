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
        _ refusal: UndoRefusal, _ direction: UndoDirection, title: String = "Undo Publish Pages"
    ) -> String? {
        let outcome: UndoOutcome = UndoOutcome.refused(refusal, clearedTheList: false)
        return EditUndoWording.whatToSay(outcome, direction, judged: judged(title))?.sentence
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
    /// the disk is full. MUST FAIL with `stagingFailure` never set.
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
        guard case .refused(.couldNotWrite(let refusedPath, let diskIsFull, _), _) = outcome else {
            return XCTFail("not refused as couldNotWrite: \(outcome)")
        }
        XCTAssertEqual(refusedPath, path)
        XCTAssertTrue(diskIsFull)
        XCTAssertEqual(
            EditUndoWording.whatToSay(outcome, .backward, judged: judged("Undo Publish Pages"))?.sentence,
            "Plantoir could not undo Publish Pages, because this Mac's disk is full. Make some room, then choose Edit > Undo again."
        )
    }

    /// Through `UndoCheck`: a staging write turned down because the page's
    /// folder is read-only (EACCES) is refused as `couldNotWrite` with
    /// `.readOnly`, so a file of Plantoir's own says the read-only sentence
    /// (the re-review of Mac E, MEDIUM 1). MUST FAIL with the staging
    /// write's error number dropped.
    func testAReadOnlyFolderDuringTheStagingWriteIsReportedAsReadOnly() throws {
        let parent: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("words-1217-\(UUID().uuidString)", isDirectory: true)
        let path: String = "courses/TST1O/Section 1/Classes/Page 1.md"
        let place: (root: URL, journalFolder: URL) = try UndoContractReplay.scratch(under: parent, named: "read-only")
        let folder: URL = place.root.appendingPathComponent("courses/TST1O/Section 1/Classes")
        defer {
            try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: folder.path)
            try? FileManager.default.removeItem(at: parent)
        }
        try UndoContractReplay.write("---\ntitle: Page 1\npublish: false\n---\nBody.\n", to: path, in: place.root)
        let journal: UndoJournal = UndoJournal(folderURL: place.journalFolder)
        let stepChanges: [UndoFileChange] = UndoContractReplay.changes(setting: [(path: path, key: "publish", line: "publish: true")], in: place.root)
        _ = JournaledWrite.perform(UndoContractReplay.draft(changes: stepChanges, root: place.root, action: "publishPages"), in: journal)
        try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: folder.path)
        let outcome: UndoOutcome = journal.undoNewest(resolveRoot: { _ in place.root })
        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: folder.path)
        guard case .refused(.couldNotWrite(let refusedPath, let diskIsFull, let problem), _) = outcome else {
            return XCTFail("not refused as couldNotWrite: \(outcome)")
        }
        XCTAssertEqual(refusedPath, path)
        XCTAssertFalse(diskIsFull)
        XCTAssertEqual(problem, .readOnly)
        XCTAssertEqual(
            said(.couldNotWrite(path: "courses/TST1O/.publish_state/state.json", problem: problem), .backward),
            "Plantoir could not undo Publish Pages, because one of this course's files is read-only. Change its permissions in the Finder, then choose Edit > Undo again."
        )
    }

    /// A file of Plantoir's own that could not be read just now says the
    /// plain fallback, until a "still downloading" sentence is ruled (the
    /// re-review of Mac E, LOW 1); one whose kept copy is gone says that
    /// the files kept for Undo have been deleted (Round 39 number 7).
    /// MUST FAIL with nothing said.
    func testAFileOfPlantoirsOwnThatCannotBeReadNowSaysThePlainFallback() throws {
        XCTAssertEqual(
            said(.cannotTellNow(path: "courses/ICS3U/Section 1/site.css"), .backward),
            try contractWords("editUndoCouldNotTellWhy", action: "Publish Pages")
        )
        XCTAssertEqual(
            said(.contentMissing(path: "courses/ICS3U/Section 1/site.css"), .backward),
            try contractWords("editUndoKeptFilesDeleted", action: "Publish Pages")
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

    /// A file Plantoir keeps for itself is never named: a write whose cause
    /// the Mac was not told says the plain fallback (Round 38 number 8),
    /// and the trail line names the file.
    func testAFileOfPlantoirsOwnIsNeverNamed() {
        let fallback: String = "Plantoir could not undo Publish Pages. Choose Edit > Undo again."
        XCTAssertEqual(said(.couldNotWrite(path: "courses/ICS3U/.publish_state"), .backward), fallback)
        XCTAssertEqual(said(.couldNotWrite(path: "courses/ICS3U/Section 1/site.css"), .backward), fallback)
        XCTAssertEqual(said(.couldNotWrite(path: "preference:deployTokenExpiry"), .backward), fallback)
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

    /// A page that cannot be read now is named the same way ("could not
    /// be changed"); one whose kept content is gone says instead that the
    /// files kept for Undo have been deleted (Round 39 number 7).
    func testAPageThatCannotBeReadNowSaysItCouldNotBeChangedAndOneWhoseContentIsGoneSaysItsKeptFilesAreDeleted() throws {
        let sentence: String = "Plantoir could not undo Publish Pages, because “Lesson 3” could not be changed. Wait a moment, then choose Edit > Undo again."
        XCTAssertEqual(said(.cannotTellNow(path: "courses/ICS3U/Lesson 3.md"), .backward), sentence)
        XCTAssertEqual(
            said(.contentMissing(path: "courses/ICS3U/Lesson 3.md"), .backward),
            try contractWords("editUndoKeptFilesDeleted", action: "Publish Pages")
        )
    }

    /// Round 39 number 7: a step whose kept files are gone says so,
    /// whatever file the refusal names (a page, a file of Plantoir's own,
    /// the course's settings) or if it names none; Redo says "redo". MUST
    /// FAIL with "could not be changed" or nothing said.
    func testAStepWhoseKeptFilesAreGoneSaysSo() throws {
        let places: [String] = [
            "courses/ICS3U/Section 1/Classes/Unit 1, Day 1.md",
            "courses/ICS3U/.publish_state/state.json",
            "courses/ICS3U/course_config.json",
            "",
        ]
        let undoSentence: String = try contractWords("editUndoKeptFilesDeleted", action: "Publish Pages")
        let redoSentence: String = try contractWords("editRedoKeptFilesDeleted", action: "Publish Pages")
        for place in places {
            XCTAssertEqual(said(.contentMissing(path: place), .backward), undoSentence, place)
            XCTAssertEqual(said(.contentMissing(path: place), .forward, title: "Redo Publish Pages"), redoSentence, place)
        }
    }

    /// Round 39 number 7, by pattern: a Settings change's plain item says
    /// it with "this change". MUST FAIL with nothing said.
    func testASettingsChangeWhoseKeptFilesAreGoneSaysThisChange() throws {
        XCTAssertEqual(
            said(.contentMissing(path: "preference:deployTokenExpiry"), .backward, title: "Undo"),
            try contractWords("editUndoKeptFilesDeleted", action: "this change")
        )
        XCTAssertEqual(
            said(.contentMissing(path: "preference:deployTokenExpiry"), .forward, title: "Redo"),
            try contractWords("editRedoKeptFilesDeleted", action: "this change")
        )
    }

    /// A Settings change's plain "Undo" writes only this Mac's
    /// preferences, never the course's settings; no words are ruled for a
    /// plain item (Russell's to give), so it still says nothing in the menu,
    /// and the window says nothing (above).
    func testASettingsChangeSaysNothing() {
        XCTAssertNil(said(.couldNotWrite(path: "preference:deployTokenExpiry"), .backward, title: "Undo"))
        XCTAssertNil(said(.changedSince(firstPath: "preference:deployTokenExpiry", others: 0), .backward, title: "Undo"))
    }

    // MARK: - Round 38 numbers 8 and 9 (#899 Mac E): what the Mac can tell

    /// A sentence of `undo.wording`, with the action's name put in.
    private func contractWords(_ key: String, action: String) throws -> String {
        let rules: [String: Any] = try UndoContractReplay.contract("shared-rules.json")
        let undo: [String: Any] = try XCTUnwrap(rules["undo"] as? [String: Any])
        let wording: [String: Any] = try XCTUnwrap(undo["wording"] as? [String: Any])
        let words: String = try XCTUnwrap(wording[key] as? String, key)
        return words.replacingOccurrences(of: "{action}", with: action)
    }

    /// A file that is not the teacher's, changed for a reason the Mac cannot
    /// tell: the plain fallback. On a Mac one program cannot stop another
    /// changing a file, so the Mac has no "in use by another program" case
    /// (Round 38 number 8). MUST FAIL with nothing said.
    func testAFileOfPlantoirsOwnThatCouldNotBeChangedSaysThePlainFallback() throws {
        XCTAssertEqual(
            said(.fileIsInUse(path: "courses/ICS3U/Section 1/site.css"), .backward),
            "Plantoir could not undo Publish Pages. Choose Edit > Undo again."
        )
        XCTAssertEqual(said(.fileIsInUse(path: "courses/ICS3U/Section 1/site.css"), .backward), try contractWords("editUndoCouldNotTellWhy", action: "Publish Pages"))
        XCTAssertEqual(
            said(.fileIsInUse(path: "courses/ICS3U/.obsidian/workspace.json"), .forward, title: "Redo Publish Pages"),
            try contractWords("editRedoCouldNotTellWhy", action: "Publish Pages")
        )
    }

    /// The course open in Obsidian, the file inside it: the plain fallback,
    /// never "Obsidian" and never "another program". The Mac never names a
    /// program (Round 38 number 8); `whatToSay` reads no list of open vaults
    /// at all. MUST FAIL with Obsidian named.
    func testAFileInsideAVaultOpenInObsidianSaysThePlainFallback() throws {
        let insideObsidiansOwnFolder: String? = said(.fileIsInUse(path: "courses/ICS3U/.obsidian/workspace.json"), .backward)
        XCTAssertEqual(insideObsidiansOwnFolder, try contractWords("editUndoCouldNotTellWhy", action: "Publish Pages"))
        let insideTheCourse: String? = said(.fileIsInUse(path: "courses/ICS3U/Section 1/site.css"), .forward, title: "Redo Publish Pages")
        XCTAssertEqual(insideTheCourse, try contractWords("editRedoCouldNotTellWhy", action: "Publish Pages"))
        let plainUndo: String? = said(.fileIsInUse(path: "courses/ICS3U/.obsidian/app.json"), .backward, title: "Undo")
        for sentence in [insideObsidiansOwnFolder, insideTheCourse, plainUndo] {
            XCTAssertFalse((sentence ?? "").contains("Obsidian"), "the Mac named a program it cannot know")
            XCTAssertFalse((sentence ?? "").contains("another program"), "the Mac has no in-use case")
        }
    }

    /// A Settings change's plain "Undo" says "this change" in place of the
    /// action's name. MUST FAIL with nothing said.
    func testAPlainUndoThatCouldNotBeMadeSaysThisChange() throws {
        XCTAssertEqual(
            said(.fileIsInUse(path: "courses/ICS3U/Lesson 3.md"), .backward, title: "Undo"),
            "Plantoir could not undo this change. Choose Edit > Undo again."
        )
        XCTAssertEqual(said(.fileIsInUse(path: "courses/ICS3U/Lesson 3.md"), .forward, title: "Redo"), try contractWords("editRedoCouldNotTellWhy", action: "this change"))
        XCTAssertEqual(
            said(.couldNotWrite(path: "courses/ICS3U/Section 1/site.css", problem: .locked), .backward, title: "Undo"),
            try contractWords("editUndoFileLocked", action: "this change")
        )
    }

    /// A file of Plantoir's own locked in the Finder (EPERM) says so
    /// (Round 38 number 9). MUST FAIL with nothing said.
    func testALockedFileSaysItIsLocked() throws {
        XCTAssertEqual(
            said(UndoSwap.refusal(forAFailedChangeOf: "courses/ICS3U/Section 1/site.css", failure: EPERM), .backward),
            "Plantoir could not undo Publish Pages, because one of this course's files is locked. Unlock it in the Finder, then choose Edit > Undo again."
        )
        XCTAssertEqual(
            said(UndoSwap.refusal(forAFailedChangeOf: "courses/ICS3U/Section 1/site.css", failure: EPERM), .forward, title: "Redo Publish Pages"),
            try contractWords("editRedoFileLocked", action: "Publish Pages")
        )
    }

    /// A file of Plantoir's own, or its folder, read-only or without
    /// permission (EACCES, EROFS) says so (Round 38 number 9). A teacher's
    /// page keeps Round 33's sentence. MUST FAIL with nothing said.
    func testAReadOnlyFileSaysItIsReadOnly() throws {
        for failure in [EACCES, EROFS] {
            XCTAssertEqual(
                said(UndoSwap.refusal(forAFailedChangeOf: "courses/ICS3U/Section 1/site.css", failure: failure), .backward),
                "Plantoir could not undo Publish Pages, because one of this course's files is read-only. Change its permissions in the Finder, then choose Edit > Undo again."
            )
        }
        XCTAssertEqual(
            said(UndoSwap.refusal(forAFailedChangeOf: "courses/ICS3U/Section 1/site.css", failure: EACCES), .forward, title: "Redo Publish Pages"),
            try contractWords("editRedoFileReadOnly", action: "Publish Pages")
        )
        let teachersPage: String? = said(UndoSwap.refusal(forAFailedChangeOf: "courses/ICS3U/Lesson 3.md", failure: EACCES), .backward)
        XCTAssertFalse((teachersPage ?? "").contains("read-only"), "a teacher's page keeps Round 33's sentence")
        // A write that failed for a cause the Mac was not told says the
        // plain fallback (Round 38 number 8): it is neither sentence.
        XCTAssertEqual(said(.couldNotWrite(path: "courses/ICS3U/Section 1/site.css"), .backward), try contractWords("editUndoCouldNotTellWhy", action: "Publish Pages"))
    }

    /// The steps are given only when the file itself is locked or read-only
    /// (ruling 216): a folder that is keeps the words without them. Real
    /// files and folders. MUST FAIL with the refusal alone deciding, or with
    /// the steps never given.
    func testTheStepsAreOnlyForAFileThatIsItselfLockedOrReadOnly() throws {
        let root: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("steps-\(UUID().uuidString)", isDirectory: true)
        let path: String = "courses/ICS3U/site.css"
        let file: URL = root.appendingPathComponent(path)
        let folder: URL = file.deletingLastPathComponent()
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        try "p {}".write(to: file, atomically: true, encoding: .utf8)
        func putRight() {
            for place in [folder, file] {
                try? FileManager.default.setAttributes([.immutable: false], ofItemAtPath: place.path)
            }
            try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: folder.path)
            try? FileManager.default.setAttributes([.posixPermissions: 0o644], ofItemAtPath: file.path)
        }
        defer {
            putRight()
            try? FileManager.default.removeItem(at: root)
        }
        let rows: [(place: URL, attributes: [FileAttributeKey: Any], failure: Int32, key: String)] = [
            (file, [.immutable: true], EPERM, "FileLockedWithSteps"),
            (folder, [.immutable: true], EPERM, "FileLocked"),
            (file, [.posixPermissions: 0o444], EACCES, "FileReadOnlyWithSteps"),
            (folder, [.posixPermissions: 0o555], EACCES, "FileReadOnly"),
        ]
        for row in rows {
            try FileManager.default.setAttributes(row.attributes, ofItemAtPath: row.place.path)
            let outcome: UndoOutcome = .refused(UndoSwap.refusal(forAFailedChangeOf: path, failure: row.failure), clearedTheList: false)
            XCTAssertEqual(
                EditUndoWording.whatToSay(outcome, .backward, judged: judged("Undo Publish Pages"), workingFolder: root)?.sentence,
                try contractWords("editUndo" + row.key, action: "Publish Pages"), row.key
            )
            XCTAssertEqual(
                EditUndoWording.whatToSay(outcome, .forward, judged: judged("Redo Publish Pages"), workingFolder: root)?.sentence,
                try contractWords("editRedo" + row.key, action: "Publish Pages"), row.key
            )
            putRight()
        }
    }

    /// A file that is plainly not held by another program (locked, read
    /// only, no permission, a full disk) is never said to be in use: a
    /// failed change with such an error is `couldNotWrite`. MUST FAIL if a
    /// locked file is called in use.
    func testALockedOrReadOnlyFileIsNeverCalledInUse() {
        XCTAssertEqual(UndoSwap.refusal(forAFailedChangeOf: "a.css", failure: EPERM), .couldNotWrite(path: "a.css", problem: .locked))
        XCTAssertEqual(UndoSwap.refusal(forAFailedChangeOf: "a.css", failure: EACCES), .couldNotWrite(path: "a.css", problem: .readOnly))
        XCTAssertEqual(UndoSwap.refusal(forAFailedChangeOf: "a.css", failure: EROFS), .couldNotWrite(path: "a.css", problem: .readOnly))
        XCTAssertEqual(UndoSwap.refusal(forAFailedChangeOf: "a.css", failure: ENOSPC), .couldNotWrite(path: "a.css", diskIsFull: true))
        XCTAssertEqual(UndoSwap.refusal(forAFailedChangeOf: "a.css", failure: EBUSY), .fileIsInUse(path: "a.css"))
        XCTAssertEqual(said(.couldNotWrite(path: "courses/ICS3U/Section 1/site.css"), .backward), "Plantoir could not undo Publish Pages. Choose Edit > Undo again.")
    }

    /// A file Undo must delete that is locked in the Finder is not called
    /// in use: the delete's own error number is read, as a rename's is (the
    /// review of Mac E, LOW 1). MUST FAIL if the delete's failure is left 0.
    func testALockedFileThatCannotBeDeletedIsNeverCalledInUse() throws {
        let folder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("locked-delete-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let lockedFile: URL = folder.appendingPathComponent("site.css")
        try Data("body {}".utf8).write(to: lockedFile)
        try FileManager.default.setAttributes([.immutable: true], ofItemAtPath: lockedFile.path)
        defer {
            try? FileManager.default.setAttributes([.immutable: false], ofItemAtPath: lockedFile.path)
            try? FileManager.default.removeItem(at: folder)
        }
        let failure: Int32 = UndoSwap.removeAndTellWhyNot(lockedFile)
        XCTAssertEqual(failure, EPERM)
        XCTAssertEqual(UndoSwap.refusal(forAFailedChangeOf: "site.css", failure: failure), .couldNotWrite(path: "site.css", problem: .locked))
        let unlockedFile: URL = folder.appendingPathComponent("page.css")
        try Data("p {}".utf8).write(to: unlockedFile)
        XCTAssertEqual(UndoSwap.removeAndTellWhyNot(unlockedFile), 0)
        XCTAssertFalse(FileManager.default.fileExists(atPath: unlockedFile.path))
    }

    /// The error number inside a thrown error: its own when it is a POSIX
    /// error, otherwise the POSIX error underneath; 0 when there is none.
    func testTheErrorNumberIsReadFromAThrownError() {
        let underneath: NSError = NSError(domain: NSPOSIXErrorDomain, code: Int(EACCES))
        let cocoa: NSError = NSError(domain: NSCocoaErrorDomain, code: NSFileWriteNoPermissionError, userInfo: [NSUnderlyingErrorKey: underneath])
        XCTAssertEqual(UndoSwap.errorNumber(of: cocoa), EACCES)
        XCTAssertEqual(UndoSwap.errorNumber(of: NSError(domain: NSPOSIXErrorDomain, code: Int(EBUSY))), EBUSY)
        XCTAssertEqual(UndoSwap.errorNumber(of: NSError(domain: NSCocoaErrorDomain, code: NSFileWriteUnknownError)), 0)
    }

    /// The Mac's own sentences are the contract's, with their
    /// placeholders. The four `…InUseBy…` sentences are Windows' alone: the
    /// Mac has no in-use case and never names a program (Round 38 number 8).
    func testTheMacsOwnSentencesAreTheContracts() throws {
        let rules: [String: Any] = try UndoContractReplay.contract("shared-rules.json")
        let undo: [String: Any] = try XCTUnwrap(rules["undo"] as? [String: Any])
        let wording: [String: Any] = try XCTUnwrap(undo["wording"] as? [String: Any])
        XCTAssertEqual(EditUndoWording.couldNotTellWhy(.backward, action: "{action}"), wording["editUndoCouldNotTellWhy"] as? String)
        XCTAssertEqual(EditUndoWording.couldNotTellWhy(.forward, action: "{action}"), wording["editRedoCouldNotTellWhy"] as? String)
        XCTAssertEqual(EditUndoWording.fileLocked(.backward, action: "{action}"), wording["editUndoFileLocked"] as? String)
        XCTAssertEqual(EditUndoWording.fileLocked(.forward, action: "{action}"), wording["editRedoFileLocked"] as? String)
        XCTAssertEqual(EditUndoWording.fileReadOnly(.backward, action: "{action}"), wording["editUndoFileReadOnly"] as? String)
        XCTAssertEqual(EditUndoWording.fileReadOnly(.forward, action: "{action}"), wording["editRedoFileReadOnly"] as? String)
        let settings: [String: Any] = try XCTUnwrap(wording["inUseSettingsChangeAction"] as? [String: Any])
        XCTAssertEqual(EditUndoWording.settingsChangeAction, settings["words"] as? String)
        XCTAssertEqual(settings["placeholder"] as? String, "{action}")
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
