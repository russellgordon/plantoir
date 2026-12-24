import XCTest
@testable import QuartzTeachers

/// The U3 sweep's findings 2 to 5, fixed in U4a (#899):
///
/// 2. The `undo could not record a step` line said "The change went ahead"
///    before a write that could still refuse: it is now written from what
///    happened.
/// 3. With the switch off, a daily action whose page is a link was refused,
///    not written over the link; since Russell's ruling of 2026-11-25
///    (U4b2-1) it is written through the link and the link stays a link
///    (`undo.rule.shadow`).
/// 4. Duplicate Class's copy refused, its room then refused too: the reply
///    said a blank page was waiting on that day.
/// 5. Sentences that were in Swift alone are `undo.wording`'s.
@MainActor
final class UndoSweepFindingsTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore = ActivityTrail.store

    var previousHook: (@Sendable (String, String, Int?, UndoUnrecordedChange, String) -> Void)?

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        previousHook = UndoTrailHook.couldNotRecordLine
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-sweep-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
    }

    override func tearDown() async throws {
        UndoTrailHook.couldNotRecordLine = previousHook
        UndoJournalLocation.folderOverride = nil
        ActivityTrail.store = previousTrail
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - Findings 2 and 3

    /// A page that is a link is written THROUGH the link, and the link stays
    /// a link (`undo.rule.links`), as U4a's Save of a linked settings file
    /// is. The step is recorded at the file the link leads to. (A link to a
    /// file outside the working folder is refused, pinned in
    /// `UndoDoorGuardTests`.)
    /// MUST FAIL with the plan made at the link's own place (U3's rule: the
    /// Publish was refused and the page stayed a draft).
    func testAStepOnALinkWritesThroughTheLinkAndTheLinkStaysALink() throws {
        for outside in [false] {
            UndoJournalLocation.folderOverride = root.appendingPathComponent("undo-\(outside)", isDirectory: true)
            let made = try linkedPage(outside: outside)
            defer {
                try? FileManager.default.removeItem(at: made.outsideFolder)
            }
            let step: JournaledStep = step(for: made.course)
            step.write(published, to: made.link)
            XCTAssertEqual(step.readText(made.link), published, "the plan does not read the link as it will be, outside: \(outside)")

            XCTAssertNoThrow(try step.make(), "the linked page was refused, outside: \(outside)")

            XCTAssertEqual(try String(contentsOf: made.target, encoding: .utf8), published, "outside: \(outside)")
            XCTAssertEqual(
                try FileManager.default.destinationOfSymbolicLink(atPath: made.link.path), made.target.path,
                "the link is not still a link to the same file, outside: \(outside)"
            )
            try FileManager.default.removeItem(at: made.course.deletingLastPathComponent())
        }
    }

    /// The same, stopped part way (the U3 stop seam: the second page in use
    /// at its swap, and the linked page cannot be put back): the linked
    /// page's file holds the new content, the link is still a link, and what
    /// the file held is kept BESIDE THE FILE THE LINK LEADS TO, as Windows
    /// keeps it (`APlainWriteLeftPartWayIsSaidAsPartWayAndNamesTheKeptFile`,
    /// through a link). MUST FAIL with the plan made at the link's own place.
    func testAStepOnALinkStoppedPartWayKeepsTheFileBesideTheFileTheLinkLeadsTo() throws {
        defer {
            UndoKillPoints.fileInUseAtSwap = nil
            UndoKillPoints.putBackFailsAt = nil
        }
        for outside in [false] {
            UndoJournalLocation.folderOverride = root.appendingPathComponent("undo-\(outside)", isDirectory: true)
            let made = try linkedPage(outside: outside)
            defer {
                try? FileManager.default.removeItem(at: made.outsideFolder)
            }
            let second: URL = made.course.appendingPathComponent("Unit 1, Day 2.md")
            try Data(draft.utf8).write(to: second)
            let step: JournaledStep = step(for: made.course)
            step.write(published, to: made.link)
            step.write(published, to: second)
            UndoKillPoints.fileInUseAtSwap = { index in index == 1 }
            UndoKillPoints.putBackFailsAt = { index in index == 0 }
            var kept: [String] = []
            XCTAssertThrowsError(try step.make()) { error in
                guard case JournaledStepError.leftPartWay(_, _, let keptOriginals) = error else {
                    return XCTFail("not refused part way, outside: \(outside): \(error)")
                }
                kept = keptOriginals
            }
            UndoKillPoints.fileInUseAtSwap = nil
            UndoKillPoints.putBackFailsAt = nil

            XCTAssertEqual(kept.count, 1, "outside: \(outside)")
            let keptURL: URL = made.target.deletingLastPathComponent().appendingPathComponent(kept.first ?? "?")
            XCTAssertEqual(try? String(contentsOf: keptURL, encoding: .utf8), draft, "not kept beside the linked file, outside: \(outside)")
            XCTAssertEqual(try String(contentsOf: made.target, encoding: .utf8), published, "outside: \(outside)")
            XCTAssertEqual(try String(contentsOf: second, encoding: .utf8), draft, "outside: \(outside)")
            XCTAssertEqual(
                try FileManager.default.destinationOfSymbolicLink(atPath: made.link.path), made.target.path,
                "the link is not still a link to the same file, outside: \(outside)"
            )
            try FileManager.default.removeItem(at: made.course.deletingLastPathComponent())
        }
    }

    /// A link to a FOLDER is still refused before anything changes: the
    /// folder and the link are as they were. MUST FAIL with the folder
    /// refusal dropped.
    func testAStepOnALinkToAFolderIsStillRefusedBeforeAnythingChanges() throws {
        UndoJournalLocation.folderOverride = root.appendingPathComponent("undo", isDirectory: true)
        let course: URL = root.appendingPathComponent("courses/ICS3U", isDirectory: true)
        let folder: URL = course.appendingPathComponent("Media", isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let link: URL = course.appendingPathComponent("Unit 1, Day 1.md")
        try FileManager.default.createSymbolicLink(at: link, withDestinationURL: folder)
        let step: JournaledStep = step(for: course)
        step.write(published, to: link)

        // Refused, whatever its reason (#899 u7-24): nothing changes on
        // disk either way, and symbolic links are not supported.
        XCTAssertThrowsError(try step.make(), "the step was made")

        XCTAssertEqual(try FileManager.default.contentsOfDirectory(atPath: folder.path), [])
        XCTAssertEqual(try FileManager.default.destinationOfSymbolicLink(atPath: link.path), folder.path)
    }

    /// A link to a file that cannot be read is still refused before
    /// anything changes: the file and the link are as they were.
    func testAStepOnALinkToAFileThatCannotBeReadIsStillRefused() throws {
        UndoJournalLocation.folderOverride = root.appendingPathComponent("undo", isDirectory: true)
        let course: URL = root.appendingPathComponent("courses/ICS3U", isDirectory: true)
        try FileManager.default.createDirectory(at: course, withIntermediateDirectories: true)
        let target: URL = course.appendingPathComponent("locked.md")
        try Data(draft.utf8).write(to: target)
        try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: target.path)
        defer {
            try? FileManager.default.setAttributes([.posixPermissions: 0o644], ofItemAtPath: target.path)
        }
        let link: URL = course.appendingPathComponent("Unit 1, Day 1.md")
        try FileManager.default.createSymbolicLink(at: link, withDestinationURL: target)
        let step: JournaledStep = step(for: course)
        step.write(published, to: link)

        // Refused, whatever its reason (#899 u7-24): nothing changes on
        // disk either way, and symbolic links are not supported.
        XCTAssertThrowsError(try step.make(), "the step was made")

        try FileManager.default.setAttributes([.posixPermissions: 0o644], ofItemAtPath: target.path)
        XCTAssertEqual(try String(contentsOf: target, encoding: .utf8), draft)
        XCTAssertEqual(try FileManager.default.destinationOfSymbolicLink(atPath: link.path), target.path)
    }

    /// The review of U4b2-1, MEDIUM 1: a step that REMOVES a page that is a
    /// link (here a hand-built step: the new name written, the old one
    /// removed) never follows the link, and is refused before anything
    /// changes (`undo.rule.links`). Insert Class plans such a step when a
    /// later class it would rename is a link, and is refused so (#1055,
    /// `UndoMakeRoomLinkedPageTests`). The link is left as it is and the
    /// file it leads to unchanged.
    /// MUST FAIL with `remove` following the link (the teacher's file is
    /// removed and the link left pointing at nothing).
    func testAStepThatRemovesALinkedPageIsRefusedBeforeAnythingChanges() throws {
        UndoJournalLocation.folderOverride = root.appendingPathComponent("undo", isDirectory: true)
        let made = try linkedPage(outside: false)
        let renamed: URL = made.course.appendingPathComponent("Unit 1, Day 2.md")
        let step: JournaledStep = step(for: made.course)
        step.write(published, to: renamed)
        step.remove(made.link)

        // Refused, whatever its reason (#899 u7-24): nothing changes on
        // disk either way, and symbolic links are not supported.
        XCTAssertThrowsError(try step.make(), "the step was made")

        XCTAssertFalse(FileManager.default.fileExists(atPath: renamed.path), "the new name was written")
        XCTAssertEqual(try String(contentsOf: made.target, encoding: .utf8), draft, "the linked file was changed")
        XCTAssertEqual(try FileManager.default.destinationOfSymbolicLink(atPath: made.link.path), made.target.path)
    }

    /// The review of U4b2-1, LOW 1: a link whose file is missing (a dangling
    /// link) is written through: the file is made where the link leads, and
    /// the link is left as it is, as Windows' `PlaceWritten` does. MUST FAIL with the
    /// plan made at the link's own place.
    func testAStepOnADanglingLinkMakesTheFileTheLinkLeadsTo() throws {
        for outside in [false] {
            UndoJournalLocation.folderOverride = root.appendingPathComponent("undo-\(outside)", isDirectory: true)
            let made = try linkedPage(outside: outside)
            defer {
                try? FileManager.default.removeItem(at: made.outsideFolder)
            }
            try FileManager.default.removeItem(at: made.target)
            let step: JournaledStep = step(for: made.course)
            step.write(published, to: made.link)
            XCTAssertTrue(step.fileExists(made.link), "fileExists does not find the planned file by its link, outside: \(outside)")

            XCTAssertNoThrow(try step.make(), "the dangling link was refused, outside: \(outside)")

            XCTAssertEqual(try? String(contentsOf: made.target, encoding: .utf8), published, "outside: \(outside)")
            XCTAssertEqual(
                try FileManager.default.destinationOfSymbolicLink(atPath: made.link.path), made.target.path,
                "the link is not still a link to the same file, outside: \(outside)"
            )
            try FileManager.default.removeItem(at: made.course.deletingLastPathComponent())
        }
    }

    /// A dangling link whose file's FOLDER is missing too (review 2 of
    /// U4b2-1, MEDIUM A, the director's decision): written through as
    /// Windows writes it (`UndoSwap.MakeTheFolderOf`): the folder is made,
    /// the file written where the link leads, and the link stays a link.
    /// MUST FAIL with the plan made at the link's own
    /// place, or with such a link refused.
    func testAStepOnADanglingLinkWhoseFolderIsMissingMakesTheFolderAndTheFile() throws {
        for outside in [false] {
            UndoJournalLocation.folderOverride = root.appendingPathComponent("undo-\(outside)", isDirectory: true)
            let made = try linkedPage(outside: outside)
            defer {
                try? FileManager.default.removeItem(at: made.outsideFolder)
            }
            let folder: URL = made.target.deletingLastPathComponent()
            try FileManager.default.removeItem(at: folder)
            let step: JournaledStep = step(for: made.course)
            step.write(published, to: made.link)

            XCTAssertNoThrow(try step.make(), "the dangling link was refused, outside: \(outside)")

            XCTAssertEqual(try? String(contentsOf: made.target, encoding: .utf8), published, "outside: \(outside)")
            XCTAssertEqual(
                try FileManager.default.destinationOfSymbolicLink(atPath: made.link.path), made.target.path,
                "the link is not still a link to the same file, outside: \(outside)"
            )
            try FileManager.default.removeItem(at: made.course.deletingLastPathComponent())
        }
    }

    /// The review of U4b2-1, LOW 4: the other two ways a step is planned
    /// (`write(_:to:plannedFrom:)`, which the folder rename uses, and
    /// `editJSON`) plan at the file a link leads to too, and every read
    /// through the plan finds the page by its link. MUST FAIL with either
    /// entry point, or `plannedKey`, back at the link's own place.
    func testEveryWayOfPlanningAndReadingFollowsALink() throws {
        for outside in [false] {
            UndoJournalLocation.folderOverride = root.appendingPathComponent("undo-\(outside)", isDirectory: true)
            let made = try linkedPage(outside: outside)
            defer {
                try? FileManager.default.removeItem(at: made.outsideFolder)
            }
            let jsonTarget: URL = made.target.deletingLastPathComponent().appendingPathComponent("real.json")
            try Data("{\"a\":1}\n".utf8).write(to: jsonTarget)
            let jsonLink: URL = made.course.appendingPathComponent("settings.json")
            try FileManager.default.createSymbolicLink(at: jsonLink, withDestinationURL: jsonTarget)
            let step: JournaledStep = step(for: made.course)
            step.write(Data(published.utf8), to: made.link, plannedFrom: Data(draft.utf8))
            step.editJSON(at: jsonLink, read: Data("{\"a\":1}\n".utf8), members: [], leaving: Data("{\"a\":2}\n".utf8))

            XCTAssertEqual(step.readData(made.link), Data(published.utf8), "readData, outside: \(outside)")
            XCTAssertEqual(try? step.readTextOrThrow(made.link), published, "readTextOrThrow, outside: \(outside)")
            XCTAssertEqual(step.readText(jsonLink), "{\"a\":2}\n", "readText, outside: \(outside)")
            XCTAssertNoThrow(try step.make(), "outside: \(outside)")

            XCTAssertEqual(try String(contentsOf: made.target, encoding: .utf8), published, "write(_:to:plannedFrom:), outside: \(outside)")
            XCTAssertEqual(try String(contentsOf: jsonTarget, encoding: .utf8), "{\"a\":2}\n", "editJSON, outside: \(outside)")
            XCTAssertEqual(
                try? FileManager.default.destinationOfSymbolicLink(atPath: made.link.path), made.target.path,
                "write(_:to:plannedFrom:) did not leave the link a link, outside: \(outside)"
            )
            XCTAssertEqual(
                try? FileManager.default.destinationOfSymbolicLink(atPath: jsonLink.path), jsonTarget.path,
                "editJSON did not leave the link a link, outside: \(outside)"
            )
            try FileManager.default.removeItem(at: made.course.deletingLastPathComponent())
        }
    }

    /// The line a step that cannot be named and is refused says.
    func testTheLineForARefusedStepSaysNothingWasChanged() {
        XCTAssertTrue(
            UndoTrail.couldNotRecordLine(action: "publishPages", course: "ICS3U", section: 1, change: .nothingWasChanged, why: "x")
                .hasSuffix(" Nothing was changed.")
        )
    }

    // MARK: - Finding 4

    /// A copy that cannot be made certainly hidden, and a room that then
    /// cannot be made either (live, the list cannot be written): the reply
    /// says nothing was changed, never that a blank page is waiting. MUST
    /// FAIL before the fix (`try?`): it said the blank page was waiting.
    func testACopyRefusedWhoseRoomCannotBeMadeSaysNothingWasChanged() async throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: .local)
        ActivityTrail.store = ProblemReportStore(folderURL: made.root.appendingPathComponent("trail"))
        try "---\ntitle: Unit 1, Day 1\npublish: true\ncreated: 2026-09-08T07:00:00.000-0400\ntags:\n\t- lesson\n---\n\nThe lesson.\n"
            .write(to: AssistFixture.pageURL(of: "Unit 1, Day 1", in: made.course), atomically: true, encoding: .utf8)
        try DuplicateAsNextClassTests.rememberTimetable(["2026-09-08", "2026-09-10", "2026-09-14"], in: made.course)
        let before: [String: Data] = UndoActionStepsTests.pages(of: made.course)
        let broken: URL = root.appendingPathComponent("list-is-a-file")
        try Data("not a folder".utf8).write(to: broken)
        UndoJournalLocation.folderOverride = broken.appendingPathComponent("undo", isDirectory: true)

        let outcome: AssistToolOutcome = await AssistFixture.run(
            "add_next_class", with: ["duplicate": "Unit 1, Day 1"], on: made.runner
        )

        // The list is no page, so there is none to name: the contract's title
        // and `nothingChanged` alone (#1068, `undo.savesOfSeveralPages`).
        let rules: [String: Any] = try XCTUnwrap(UndoContractReplay.undoBlock()["savesOfSeveralPages"] as? [String: Any])
        let wording: [String: String] = try XCTUnwrap(rules["wording"] as? [String: String])
        let title: String = try XCTUnwrap(wording["duplicated"])
        let nothingChanged: String = try XCTUnwrap(wording["nothingChanged"])
        XCTAssertEqual(outcome.summary, title + " " + nothingChanged)
        XCTAssertFalse(outcome.summary.contains("is waiting on that day"), outcome.summary)
        XCTAssertEqual(UndoActionStepsTests.pages(of: made.course), before)
    }

    // MARK: - Finding 5

    /// Each sentence is the contract's, placeholders and all. MUST FAIL with
    /// any one of them changed in Swift.
    func testTheUndoLinesSentencesAreTheContracts() throws {
        let rules: [String: Any] = try UndoContractReplay.contract("shared-rules.json")
        let undo: [String: Any] = try XCTUnwrap(rules["undo"] as? [String: Any])
        var wording: [String: String] = [:]
        // removeCourseObsidianWhy is the contract's prose about the
        // Obsidian question (#1092), not a sentence the teacher reads.
        // The four in-use sentences are Windows' alone: the Mac has no
        // in-use case and never names a program (Round 38 number 8).
        let saidOnlyOnWindows: [String] = [
            "editUndoInUseByAProgram", "editRedoInUseByAProgram", "editUndoInUseByAnotherProgram", "editRedoInUseByAnotherProgram",
            // Round 39: a teacher's own page in use, and no permission, are Windows' sentences too.
            "editUndoPageInUseByAProgram", "editRedoPageInUseByAProgram",
            "editUndoPageInUseByAnotherProgram", "editRedoPageInUseByAnotherProgram",
            "editUndoFileReadOnlyOnWindows", "editRedoFileReadOnlyOnWindows",
            "editUndoFileReadOnlyWithStepsOnWindows", "editRedoFileReadOnlyWithStepsOnWindows",
            // Round 40 number 2: a website file in use stops Undo Deploy or
            // Redo Deploy to a folder. Windows' sentences; the Mac has no
            // in-use case.
            "editUndoDeployWebsiteFileInUseByAProgram", "editRedoDeployWebsiteFileInUseByAProgram",
            "editUndoDeployWebsiteFileInUseByAnotherProgram", "editRedoDeployWebsiteFileInUseByAnotherProgram",
        ]
        let contractWording: [String: Any] = try XCTUnwrap(undo["wording"] as? [String: Any])
        for key in saidOnlyOnWindows {
            XCTAssertNotNil(contractWording[key] as? String, "\(key) is held as said only on Windows, so it must still be a sentence in the contract")
        }
        for (key, value) in contractWording where key != "note" && key != "removeCourseObsidianWhy" {
            if saidOnlyOnWindows.contains(key) {
                continue
            }
            wording[key] = value as? String
        }
        let ours: [String: String] = [
            "keptBesideIt": JournaledStepError.keptSentence(place: "{place}", kept: "{kept}"),
            "classDatesRememberedTitle": SectionTimetableStore.Problem.rememberedTitle("{code}", 0)
                .replacingOccurrences(of: "Section 0", with: "Section {number}"),
            "classDatesRememberedTitleForAMeeting": SectionTimetableStore.Problem.rememberedTitle("{code}", 0, noun: .meeting)
                .replacingOccurrences(of: "Section 0", with: "Section {number}"),
            "classDatesKeptLead": SectionTimetableStore.Problem.keptLead,
            "classDatesKeptBesideIt": SectionTimetableStore.Problem.keptSentence(place: "{place}", kept: "{kept}"),
            "rolloverDidNotHappen": AssistToolRunner.RolloverStoppedAfterARecordMoved.didNotHappen(
                course: "{course}", section: "{section}", said: "{said}"
            ),
            "renameFolderNothingWasChanged": SpecialFolderRenamer.nothingWasChanged(renaming: "{old}", said: "{said}"),
            "renameFolderStoppedPartWay": SpecialFolderRenamer.stoppedPartWay(renaming: "{old}", said: "{said}"),
            "renameFolderRenamedOnlyInPart": SpecialFolderRenamer.renamedOnlyInPart(renaming: "{old}", to: "{new}", places: ["{places}"], said: "{said}")
                .replacingOccurrences(of: "“{places}”", with: "{places}"),
            "renameFolderMayBeRenamedInPart": SpecialFolderRenamer.mayBeRenamedInPart(renaming: "{old}", to: "{new}", places: ["{places}"], said: "{said}")
                .replacingOccurrences(of: "“{places}”", with: "{places}"),
            "renameFolderUnderWay": CourseActivity.folderRenameIsUnderWay(course: "{course}"),
            "renameFolderUnderWayMenuReason": CourseActivity.availableOnceTheFolderIsRenamed,
            "renameFolderUnderWaySidebarRow": CourseRowLabel.workUnderWay(isBeingCopied: false, isRenamingAFolder: true) ?? "",
            "renameFolderUnderWaySpinner": CourseActivity.renamingSpinnerLabel,
            "renameCourseUnderWay": CourseActivity.courseIsBeingRenamed(course: "{course}"),
            "renameCourseUnderWayMenuReason": CourseActivity.availableOnceTheCourseIsRenamed,
            "restoreCourseUnderWayMenuReason": CourseActivity.availableOnceTheCourseIsRestored,
            "unitWordRenameUnderWayMenuReason": CourseActivity.availableOnceTheUnitWordIsRenamed,
            "renameCourseUnderWaySidebarRow": CourseRowLabel.workUnderWay(isBeingCopied: false, isRenamingAFolder: true, isRenamingTheCourse: true) ?? "",
            "undoRenameCourseObsidianQuestion": CourseRenamer.obsidianQuestion(for: .undoRenameCourse, openVaultCount: 1),
            "undoNewCourseObsidianQuestion": CourseRenamer.obsidianQuestion(for: .undoNewCourse, openVaultCount: 1),
            "undoInstallExampleCourseObsidianQuestion": CourseRenamer.obsidianQuestion(for: .undoInstallExampleCourse, openVaultCount: 1),
            "undoImportForReferenceObsidianQuestion": CourseRenamer.obsidianQuestion(for: .undoImportForReference, openVaultCount: 1),
            "undoKeepACopyForReferenceObsidianQuestion": CourseRenamer.obsidianQuestion(for: .undoKeepACopyForReference, openVaultCount: 1),
            "undoRestoreFromArchiveObsidianQuestion": CourseRenamer.obsidianQuestion(for: .undoRestoreFromArchive, openVaultCount: 1),
            "undoRestoreFromBackupObsidianQuestion": CourseRenamer.obsidianQuestion(for: .undoRestoreFromBackup, openVaultCount: 1),
            "undoObsidianHoldTitle": CourseRenamer.obsidianHoldTitle(course: "{course}"),
            "undoObsidianHoldUndoButton": CourseRenamer.obsidianHoldButton(for: .undo),
            "undoObsidianHoldRedoButton": CourseRenamer.obsidianHoldButton(for: .redo),
            // What Edit > Undo says when it does not go ahead (#899 u7-25).
            "renameCourseObsidianDidNotCloseTitle": EditUndoWording.obsidianDidNotCloseTitle,
            "undoRenameCourseObsidianDidNotClose": EditUndoWording.obsidianDidNotClose(.backward, action: "Rename Course"),
            "redoRenameCourseObsidianDidNotClose": EditUndoWording.obsidianDidNotClose(.forward, action: "Rename Course"),
            // The four steps that wait for Obsidian, by their own names
            // (Round 33 number 2, #899 Mac A).
            "undoNewCourseObsidianDidNotClose": EditUndoWording.obsidianDidNotClose(.backward, action: "New Course"),
            "undoInstallExampleCourseObsidianDidNotClose": EditUndoWording.obsidianDidNotClose(.backward, action: "Install Example Course"),
            "undoImportForReferenceObsidianDidNotClose": EditUndoWording.obsidianDidNotClose(.backward, action: "Import for Reference"),
            "undoKeepACopyForReferenceObsidianDidNotClose": EditUndoWording.obsidianDidNotClose(.backward, action: "Keep a Copy for Reference"),
            "undoRestoreFromArchiveObsidianDidNotClose": EditUndoWording.obsidianDidNotClose(.backward, action: "Restore from Archive"),
            "undoRestoreFromBackupObsidianDidNotClose": EditUndoWording.obsidianDidNotClose(.backward, action: "Restore from Backup"),
            "editUndoRefusedChangedSince": EditUndoWording.refusedChangedSince(.backward, action: "{action}", page: "{page}"),
            "editRedoRefusedChangedSince": EditUndoWording.refusedChangedSince(.forward, action: "{action}", page: "{page}"),
            "editUndoEarlierChangesGone": EditUndoWording.earlierChangesGone,
            "editUndoStillWorking": EditUndoWording.stillWorking(.backward, action: "{action}", course: "{course}"),
            "editRedoStillWorking": EditUndoWording.stillWorking(.forward, action: "{action}", course: "{course}"),
            "editUndoListUnreadable": EditUndoWording.listUnreadable(.backward, action: "{action}")
                .replacingOccurrences(of: "your Mac", with: "your {computer}"),
            "editRedoListUnreadable": EditUndoWording.listUnreadable(.forward, action: "{action}")
                .replacingOccurrences(of: "your Mac", with: "your {computer}"),
            // An Undo or Redo that cannot go ahead (Round 33 number 1, #899 Mac A).
            "editUndoCouldNotBeChanged": EditUndoWording.couldNotBeChanged(.backward, action: "{action}", page: "{page}"),
            "editRedoCouldNotBeChanged": EditUndoWording.couldNotBeChanged(.forward, action: "{action}", page: "{page}"),
            "editUndoSettingsCouldNotBeChanged": EditUndoWording.settingsCouldNotBeChanged(.backward, action: "{action}"),
            "editRedoSettingsCouldNotBeChanged": EditUndoWording.settingsCouldNotBeChanged(.forward, action: "{action}"),
            // A step whose kept files are gone (Round 39 number 7, #1071 eve batch 2).
            "editUndoKeptFilesDeleted": EditUndoWording.keptFilesDeleted(.backward, action: "{action}"),
            "editRedoKeptFilesDeleted": EditUndoWording.keptFilesDeleted(.forward, action: "{action}"),
            // The Mac's own (Round 38 numbers 8 and 9, #899 Mac E).
            "editUndoCouldNotTellWhy": EditUndoWording.couldNotTellWhy(.backward, action: "{action}"),
            "editRedoCouldNotTellWhy": EditUndoWording.couldNotTellWhy(.forward, action: "{action}"),
            "editUndoFileLocked": EditUndoWording.fileLocked(.backward, action: "{action}"),
            "editRedoFileLocked": EditUndoWording.fileLocked(.forward, action: "{action}"),
            "editUndoFileLockedWithSteps": EditUndoWording.fileLockedWithStepsParts(.backward, action: "{action}").sentence,
            "editRedoFileLockedWithSteps": EditUndoWording.fileLockedWithStepsParts(.forward, action: "{action}").sentence,
            "editUndoFileReadOnlyWithSteps": EditUndoWording.fileReadOnlyWithStepsParts(.backward, action: "{action}").sentence,
            "editRedoFileReadOnlyWithSteps": EditUndoWording.fileReadOnlyWithStepsParts(.forward, action: "{action}").sentence,
            "editUndoFileReadOnly": EditUndoWording.fileReadOnly(.backward, action: "{action}"),
            "editRedoFileReadOnly": EditUndoWording.fileReadOnly(.forward, action: "{action}"),
            "editUndoDiskFull": EditUndoWording.diskFull(.backward, action: "{action}")
                .replacingOccurrences(of: EditUndoWording.diskFullDisk, with: "{disk}"),
            "editRedoDiskFull": EditUndoWording.diskFull(.forward, action: "{action}")
                .replacingOccurrences(of: EditUndoWording.diskFullDisk, with: "{disk}"),
            // After Undo of a Roll Over whose new website was deployed since
            // (#899 u7-28, Round 22 number 1).
            "undoRollOverNewWebsiteTitle": UndoNewWebsiteAfterRollOver.title,
            "undoRollOverNewWebsiteMessage": UndoNewWebsiteAfterRollOver.message(course: "{course}", section: 0)
                .replacingOccurrences(of: "Section 0 of", with: "Section {section} of"),
            "undoRollOverNewWebsiteKeepButton": UndoNewWebsiteAfterRollOver.keepButton,
            "undoRollOverNewWebsiteDeleteButton": UndoNewWebsiteAfterRollOver.deleteButton,
            // Remove Course and its Redo with the course open in Obsidian (#1092).
            "removeCourseObsidianQuestion": ScheduledDeployCleanup.removeCourseObsidianQuestion,
            "removeCourseObsidianQuestionWithScheduledDeploys": ScheduledDeployCleanup.removeCourseObsidianQuestion(
                scheduledDeployWarning: "{scheduledDeploys}"
            ),
            "removeCourseObsidianHoldButton": ScheduledDeployCleanup.removeCourseObsidianButton,
            "removeCourseObsidianDidNotClose": ScheduledDeployCleanup.removeCourseObsidianDidNotClose,
            "redoRemoveCourseObsidianQuestion": CourseRenamer.obsidianQuestion(for: .redoRemoveCourse, openVaultCount: 1),
            "redoRemoveCourseObsidianQuestionWithScheduledDeploys": CourseRenamer.redoRemoveCourseObsidianQuestion(
                scheduledDeployWarning: "{scheduledDeploys}"
            ),
            "redoRemoveCourseObsidianDidNotClose": EditUndoWording.obsidianDidNotClose(
                .forward, action: EditUndoWording.actionName(of: .redoRemoveCourse)
            ),
            // When Delete Website fails (Round 35 number 1, Round 37 number 8).
            "undoRollOverNewWebsiteNotDeletedTitle": UndoNewWebsiteAfterRollOver.notDeletedTitle,
            "undoRollOverNewWebsiteNotDeletedMessage": UndoNewWebsiteAfterRollOver.notDeletedMessage(hostName: "{host}", section: 0)
                .replacingOccurrences(of: "Section 0 is", with: "Section {section} is"),
            "undoRollOverNewWebsiteTryAgainButton": UndoNewWebsiteAfterRollOver.tryAgainButton,
        ]
        XCTAssertEqual(ours, wording)
    }

    /// The three sentences a teacher reads while a COURSE is being renamed
    /// (#899 pm-5, Russell's words of 2026-12-12, round 1), as said for
    /// ICS3U: the refusal, the greyed item's reason, and the wheel's spoken
    /// name and hover tip. MUST FAIL with one byte of a Swift copy changed.
    func testTheCourseRenameUnderWaySentencesAreTheContracts() throws {
        let rules: [String: Any] = try UndoContractReplay.contract("shared-rules.json")
        let undo: [String: Any] = try XCTUnwrap(rules["undo"] as? [String: Any])
        let wording: [String: Any] = try XCTUnwrap(undo["wording"] as? [String: Any])
        XCTAssertEqual(
            CourseActivity.courseIsBeingRenamed(course: "ICS3U"),
            "ICS3U is being renamed right now. Try again once the rename has finished."
        )
        XCTAssertEqual(
            CourseActivity.courseIsBeingRenamed(course: "ICS3U"),
            try XCTUnwrap(wording["renameCourseUnderWay"] as? String).replacingOccurrences(of: "{course}", with: "ICS3U")
        )
        XCTAssertEqual(CourseActivity.availableOnceTheCourseIsRenamed, "Available once the course rename has finished")
        XCTAssertEqual(CourseActivity.availableOnceTheCourseIsRenamed, try XCTUnwrap(wording["renameCourseUnderWayMenuReason"] as? String))
        // While the course is being restored (#899 u7-23, Round 17).
        XCTAssertEqual(CourseActivity.availableOnceTheCourseIsRestored, try XCTUnwrap(wording["restoreCourseUnderWayMenuReason"] as? String))
        let wheel: String? = CourseRowLabel.workUnderWay(isBeingCopied: false, isRenamingAFolder: true, isRenamingTheCourse: true)
        XCTAssertEqual(wheel, "Renaming the course")
        XCTAssertEqual(wheel, try XCTUnwrap(wording["renameCourseUnderWaySidebarRow"] as? String))
    }

    /// The three sentences a teacher reads while a folder is being renamed
    /// (#899 U4b2-6), as said for a course named ICS3U: the refusal at the
    /// click, the greyed item's reason and the sidebar's row. MUST FAIL with
    /// one byte of a Swift sentence changed.
    func testTheRenameUnderWaySentencesAreTheContracts() throws {
        let rules: [String: Any] = try UndoContractReplay.contract("shared-rules.json")
        let undo: [String: Any] = try XCTUnwrap(rules["undo"] as? [String: Any])
        let wording: [String: Any] = try XCTUnwrap(undo["wording"] as? [String: Any])
        let refusal: String = try XCTUnwrap(wording["renameFolderUnderWay"] as? String)
        XCTAssertEqual(
            CourseActivity.folderRenameIsUnderWay(course: "ICS3U"),
            refusal.replacingOccurrences(of: "{course}", with: "ICS3U")
        )
        XCTAssertEqual(
            CourseActivity.availableOnceTheFolderIsRenamed,
            try XCTUnwrap(wording["renameFolderUnderWayMenuReason"] as? String)
        )
        XCTAssertEqual(
            CourseRowLabel.workUnderWay(isBeingCopied: false, isRenamingAFolder: true),
            try XCTUnwrap(wording["renameFolderUnderWaySidebarRow"] as? String)
        )
        // U4b2-9 (review 1 of U4b2-6, L1): what VoiceOver says for the
        // sheet's spinner.
        XCTAssertEqual(
            CourseActivity.renamingSpinnerLabel,
            try XCTUnwrap(wording["renameFolderUnderWaySpinner"] as? String)
        )
    }

    // MARK: - Computed properties

    var draft: String {
        return "---\npublish: false\n---\n"
    }

    var published: String {
        return "---\npublish: true\n---\n"
    }

    // MARK: - Functions

    func step(for course: URL) -> JournaledStep {
        return JournaledStep(
            courseCode: "ICS3U", courseDirectory: course, section: 1, maker: UndoStepMaker.sheet("publishPages")
        )
    }

    /// A course with a page that is a link: to a file in a folder inside
    /// the course, or to one in a folder outside the working folder.
    func linkedPage(outside: Bool) throws -> (course: URL, link: URL, target: URL, outsideFolder: URL) {
        let course: URL = root.appendingPathComponent("courses/ICS3U", isDirectory: true)
        let outsideFolder: URL = root.deletingLastPathComponent()
            .appendingPathComponent("undo-sweep-outside-\(UUID().uuidString)", isDirectory: true)
        let folder: URL = outside ? outsideFolder : course.appendingPathComponent("Media", isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        try FileManager.default.createDirectory(at: course, withIntermediateDirectories: true)
        let target: URL = folder.appendingPathComponent("real.md")
        try Data(draft.utf8).write(to: target)
        let link: URL = course.appendingPathComponent("Unit 1, Day 1.md")
        try FileManager.default.createSymbolicLink(at: link, withDestinationURL: target)
        return (course: course, link: link, target: target, outsideFolder: outsideFolder)
    }
}
