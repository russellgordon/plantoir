import XCTest
@testable import QuartzTeachers

/// Roll Over, Copy a Page, curriculum mentions and How I Teach, stopped by a
/// full disk or by a page of the teacher's that is locked or read-only: the
/// sentence says which and what to do (#1068, rulings 222.1 and 222.15).
/// The words and cases are `shared-rules.json` →
/// `copyingAPageBetweenCourses.whenTheDiskIsFull`,
/// `subjectMenus.rollOverSheet.whenItCannotFinish.aFullDisk` and
/// `undo.savesOfSeveralPages.anAssistantsOtherChanges`.
@MainActor
final class StoppedByAFullDiskOrAPageTests: XCTestCase {

    // MARK: - Types

    /// One of the three changes an assistant makes, ready to be asked for.
    private struct Asked {

        // MARK: - Stored properties

        let made: AssistFixture.Made
        let tool: String
        let arguments: [String: Any]

        /// The page of the teacher's it writes, and its name.
        let page: URL
        let pageName: String

        /// How its sentence opens.
        let opening: String
    }

    // MARK: - Stored properties

    private let rollovers: UndoRolloverStepTests = UndoRolloverStepTests()
    private let copies: UndoCopyAPageStepTests = UndoCopyAPageStepTests()
    private let smallDisk: ReferenceImportDiskFullTests = ReferenceImportDiskFullTests()
    private var roots: [URL] = []
    private var changedPages: [URL] = []

    // MARK: - Set up and tear down

    override func setUp() async throws {
        try await super.setUp()
        try await smallDisk.setUp()
        try await copies.setUp()
        try await rollovers.setUp()
    }

    override func tearDown() async throws {
        UndoKillPoints.stagingWriteFailsAt = nil
        UndoKillPoints.asALineIsWritten = nil
        UndoKillPoints.makingAFolderFails = nil
        for page in changedPages {
            try? RollOverLastStepTests.putRight(page)
        }
        changedPages = []
        for root in roots {
            try? FileManager.default.removeItem(at: root)
        }
        roots = []
        try await rollovers.tearDown()
        try await copies.tearDown()
        try await smallDisk.tearDown()
        try await super.tearDown()
    }

    // MARK: - The contract

    private func contract(_ path: [String]) throws -> [String: Any] {
        var block: [String: Any] = try UndoContractReplay.contract("shared-rules.json")
        for key in path {
            block = try XCTUnwrap(block[key] as? [String: Any], key)
        }
        return block
    }

    private func fullDiskSentence(asAnAssistant: Bool) throws -> String {
        let rule: [String: Any] = try contract(["undo", "savesOfSeveralPages", "aFullDisk"])
        let sentences: [String: String] = try XCTUnwrap(
            rule[asAnAssistant ? "asAnAssistant" : "sentences"] as? [String: String]
        )
        return try XCTUnwrap(sentences["mac"])
    }

    private func pageSentence(_ cause: String, page: String) throws -> String {
        let rule: [String: Any] = try contract(
            ["undo", "savesOfSeveralPages", "aPageLockedOrReadOnly", "asAnAssistant", "aPage"]
        )
        let sentences: [String: String] = try XCTUnwrap(rule[cause] as? [String: String], cause)
        return try XCTUnwrap(sentences["mac"]).replacingOccurrences(of: "{page}", with: page)
    }

    private func opening(of change: String) throws -> String {
        let rule: [String: Any] = try contract(["undo", "savesOfSeveralPages", "anAssistantsOtherChanges"])
        let openings: [String: String] = try XCTUnwrap(rule["openings"] as? [String: String])
        return try XCTUnwrap(openings[change], change)
            .replacingOccurrences(of: "{course}", with: "ICS3U")
            .replacingOccurrences(of: "{section}", with: "1")
    }

    // MARK: - Fixtures

    /// The change, in a fresh working folder with a list of its own.
    private func ask(_ change: String, surface: AssistToolRunner.Surface = .mcp) throws -> Asked {
        rollovers.freshList()
        if change == "rollOver" {
            let made: AssistFixture.Made = try rollovers.section(surface: surface)
            roots.append(made.root)
            return Asked(
                made: made, tool: "re_date_classes", arguments: ["rollover": "yes", "website": "new"],
                page: made.root.appendingPathComponent(UndoRolloverStepTests.pagePath), pageName: "Unit 1, Day 1",
                opening: try opening(of: change)
            )
        }
        let made: AssistFixture.Made = try UndoActionStepsTests().section(surface: surface)
        roots.append(made.root)
        rollovers.freshList()
        if change == "addCurriculumMentions" {
            return Asked(
                made: made, tool: "add_curriculum_mentions", arguments: ["page": "Loops", "codes": "A1.1"],
                page: made.course.directoryURL.appendingPathComponent("Concepts/Loops.md"), pageName: "Loops",
                opening: try opening(of: change)
            )
        }
        // Started and never written, so writing it needs no mark.
        let page: URL = made.course.directoryURL.appendingPathComponent(HowITeachPage.fileName)
        try "---\npublish: false\n---\n".write(to: page, atomically: true, encoding: .utf8)
        return Asked(
            made: made, tool: "write_how_i_teach", arguments: ["text": "I start every class with a question."],
            page: page, pageName: "How I Teach", opening: try opening(of: change)
        )
    }

    /// The list goes on the small disk, which is full by the time the list
    /// writes this step's line.
    private func fillTheDiskAtTheList() {
        let filler: URL = smallDisk.diskURL.appendingPathComponent("holiday.mov")
        UndoJournalLocation.folderOverride = smallDisk.diskURL.appendingPathComponent(
            "list-\(UUID().uuidString)", isDirectory: true
        )
        UndoKillPoints.asALineIsWritten = {
            ReferenceImportDiskFullTests.fillTheDisk(with: filler)
        }
    }

    private func makeRoomAgain() {
        UndoKillPoints.asALineIsWritten = nil
        try? FileManager.default.removeItem(at: smallDisk.diskURL.appendingPathComponent("holiday.mov"))
    }

    // MARK: - From an assistant

    /// Every case stopped by a page: locked, then read-only by its access
    /// list, the page is named with what to do, for the model and the teacher
    /// alike, and with that done the same request goes in. MUST FAIL with the
    /// general sentence for a page.
    func testAnAssistantNamesTheTeachersPageAndSaysWhatToDo() async throws {
        let rule: [String: Any] = try contract(["undo", "savesOfSeveralPages", "anAssistantsOtherChanges"])
        var casesRun: Int = 0
        for contractCase in try XCTUnwrap(rule["cases"] as? [[String: String]]) {
            guard contractCase["stoppedBy"] == "aPage" else {
                continue
            }
            let change: String = try XCTUnwrap(contractCase["change"])
            for cause in ["locked", "readOnly"] {
                casesRun += 1
                let asked: Asked = try ask(change)
                changedPages.append(asked.page)
                let before: Data = try Data(contentsOf: asked.page)
                if cause == "locked" {
                    try FileManager.default.setAttributes([.immutable: true], ofItemAtPath: asked.page.path)
                } else {
                    try RollOverLastStepTests.setMyOwnAccess(to: asked.page, "deny:write,delete")
                }
                let outcome: AssistToolOutcome = await AssistFixture.run(asked.tool, with: asked.arguments, on: asked.made.runner)
                let said: String = asked.opening + " " + (try pageSentence(cause, page: asked.pageName))
                XCTAssertEqual(outcome.summary, said, "\(change), \(cause)")
                XCTAssertEqual(outcome.detail, said, "\(change), \(cause)")
                XCTAssertEqual(try Data(contentsOf: asked.page), before, "\(change), \(cause)")

                try RollOverLastStepTests.putRight(asked.page)
                let again: AssistToolOutcome = await AssistFixture.run(asked.tool, with: asked.arguments, on: asked.made.runner)
                XCTAssertNotEqual(try Data(contentsOf: asked.page), before, "\(change), \(cause): \(again.summary)")
            }
        }
        XCTAssertEqual(casesRun, 6)
    }

    /// Every case stopped by a full disk, at the page and at the Undo list.
    /// MUST FAIL with the system's own sentence, or with "Try Again".
    func testAnAssistantSaysTheDiskIsFull() async throws {
        try smallDisk.mountASmallDisk()
        let rule: [String: Any] = try contract(["undo", "savesOfSeveralPages", "anAssistantsOtherChanges"])
        var casesRun: Int = 0
        for contractCase in try XCTUnwrap(rule["cases"] as? [[String: String]]) {
            guard contractCase["stoppedBy"] == "aFullDisk" else {
                continue
            }
            let change: String = try XCTUnwrap(contractCase["change"])
            for place in ["page", "theList"] {
                casesRun += 1
                // An outside assistant's change is on no Undo list, so the
                // list is the assistant's window's.
                let asked: Asked = try ask(change, surface: place == "page" ? .mcp : .local)
                let before: Data = try Data(contentsOf: asked.page)
                if place == "page" {
                    UndoKillPoints.stagingWriteFailsAt = { (index: Int) -> Bool in return index == 0 }
                } else {
                    fillTheDiskAtTheList()
                }
                let outcome: AssistToolOutcome = await AssistFixture.run(asked.tool, with: asked.arguments, on: asked.made.runner)
                UndoKillPoints.stagingWriteFailsAt = nil
                makeRoomAgain()
                let said: String = asked.opening + " " + (try fullDiskSentence(asAnAssistant: true))
                XCTAssertEqual(outcome.summary, said, "\(change), \(place)")
                XCTAssertEqual(outcome.detail, said, "\(change), \(place)")
                XCTAssertEqual(try Data(contentsOf: asked.page), before, "\(change), \(place)")
            }
        }
        XCTAssertEqual(casesRun, 6)
    }

    /// A record of Plantoir's own is never named as a page, whatever is wrong
    /// with it; nor is a page left part way, or one another program holds.
    /// MUST FAIL with a locked record named.
    func testOnlyALockedPageOfTheTeachersIsNamed() async throws {
        let asked: Asked = try ask("rollOver")
        let record: URL = asked.made.root.appendingPathComponent(UndoRolloverStepTests.markerPath)
        changedPages.append(record)
        try FileManager.default.setAttributes([.immutable: true], ofItemAtPath: record.path)
        let outcome: AssistToolOutcome = await AssistFixture.run(asked.tool, with: asked.arguments, on: asked.made.runner)
        XCTAssertTrue(outcome.summary.hasPrefix("Nothing was changed: "), outcome.summary)
        XCTAssertFalse(outcome.summary.contains("is locked"), outcome.summary)

        let folder: URL = asked.made.root
        let path: String = UndoRolloverStepTests.pagePath
        let others: [JournaledStepError] = [
            .refused(.fileIsInUse(path: path), fileName: "a page"),
            .leftPartWay(.couldNotWrite(path: path, diskIsFull: true), fileName: "a page", keptOriginals: []),
            .couldNotRecordTheStep,
            .theListIsBusy,
        ]
        for error in others {
            XCTAssertNil(SaveThatStopped.whatToDoAndAskAgain(error, workingFolder: folder), "\(error)")
        }
    }

    // MARK: - Roll Over from the menu

    /// Every case of the contract: the sheet's title over the one paragraph,
    /// Done and Try Again, nothing changed, and Try Again goes in. MUST FAIL
    /// with "Another program may be using it." or no stop at all.
    func testRollOverFromTheMenuSaysTheDiskIsFull() async throws {
        try smallDisk.mountASmallDisk()
        let sentence: String = try fullDiskSentence(asAnAssistant: false)
        let rule: [String: Any] = try contract(["subjectMenus", "rollOverSheet", "whenItCannotFinish", "aFullDisk"])
        var casesRun: [String] = []
        for contractCase in try XCTUnwrap(rule["cases"] as? [[String: String]]) {
            let stoppedBy: String = try XCTUnwrap(contractCase["stoppedBy"])
            casesRun.append(stoppedBy)
            if stoppedBy == "aRecord" {
                let error: JournaledStepError = .refused(
                    .couldNotWrite(path: "courses/ICS3U/.publish_state/section1.published-pages/a.json", diskIsFull: true),
                    fileName: "a.json"
                )
                let stop: RollOverLastStep.Stop = try XCTUnwrap(RollOverLastStep.whatStopped(error, section: 1, pages: []))
                XCTAssertEqual(stop.paragraphs(noun: .class), [sentence], stoppedBy)
                continue
            }
            rollovers.freshList()
            let made: AssistFixture.Made = try rollovers.section(surface: .menu)
            roots.append(made.root)
            let page: String? = rollovers.text(UndoRolloverStepTests.pagePath, in: made)
            if stoppedBy == "page" {
                UndoKillPoints.stagingWriteFailsAt = { (index: Int) -> Bool in return index == 0 }
            } else {
                fillTheDiskAtTheList()
            }
            let outcome: AssistToolOutcome = await rollovers.rollOver(made, surface: .menu)
            UndoKillPoints.stagingWriteFailsAt = nil
            makeRoomAgain()
            let stop: RollOverLastStep.Stop = try XCTUnwrap(outcome.rollOverStoppedAt, "\(stoppedBy): \(outcome.summary)")
            let alert: StoppedChange = StoppedChange(rollOver: stop, course: "ICS3U", section: 1, noun: .class)
            XCTAssertEqual(alert.title, "ICS3U Section 1 was not rolled over. Nothing was changed.", stoppedBy)
            XCTAssertEqual(alert.paragraphs, [sentence], stoppedBy)
            XCTAssertEqual(alert.leaveButton, "Done", stoppedBy)
            XCTAssertEqual(alert.tryAgainButton, "Try Again", stoppedBy)
            XCTAssertEqual(rollovers.text(UndoRolloverStepTests.pagePath, in: made), page, stoppedBy)

            rollovers.freshList()
            let again: AssistToolOutcome = await rollovers.rollOver(made, surface: .menu)
            XCTAssertNil(again.rollOverStoppedAt, "\(stoppedBy): \(again.summary)")
            XCTAssertNotEqual(rollovers.text(UndoRolloverStepTests.pagePath, in: made), page, stoppedBy)
        }
        XCTAssertEqual(casesRun, ["page", "aRecord", "theList"])
    }

    // MARK: - Copy a Page

    /// Every case's lines, letter for letter. MUST FAIL with the disk said
    /// after every page, or "choose Try Again".
    func testCopyAPagesLinesAreTheContracts() throws {
        let rule: [String: Any] = try contract(["copyingAPageBetweenCourses", "whenTheDiskIsFull"])
        let wording: [String: Any] = try contract(["copyingAPageBetweenCourses", "wording"])
        let sentence: String = try XCTUnwrap((rule["sentences"] as? [String: String])?["mac"])
        let cases: [[String: Any]] = try XCTUnwrap(rule["cases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 5)
        XCTAssertEqual(rule["rowsBeforeItScrolls"] as? Int, CopyPageStoppedView.mostRowsShown)
        for contractCase in cases {
            let why: String = try XCTUnwrap(contractCase["why"] as? String)
            var skipped: [CopySkip] = []
            for each in try XCTUnwrap(contractCase["skipped"] as? [[String]], why) {
                skipped.append(CopySkip(name: each[0], reason: try XCTUnwrap(CopySkip.Reason(rawValue: each[1]), each[1])))
            }
            var expected: [String] = []
            for line in try XCTUnwrap(contractCase["lines"] as? [[String]], why) {
                let words: String = line[0] == "sentence" ? sentence : try XCTUnwrap(wording[line[0]] as? String, line[0])
                expected.append(words.replacingOccurrences(of: "{page}", with: line[1]))
            }
            var leftOut: [CopySkip] = []
            for each in (contractCase["leftOutOnTheChecklist"] as? [[String]]) ?? [] {
                leftOut.append(CopySkip(name: each[0], reason: try XCTUnwrap(CopySkip.Reason(rawValue: each[1]), each[1])))
            }
            let outcome: CoursePageCopyOutcome = CoursePageCopyOutcome(
                pagesCreated: [], mediaCreated: 0, mediaReused: 0, renamed: [], skipped: skipped,
                linksLeadingNowhere: [], bytesCopied: 0, couldNotBeRemoved: []
            )
            guard outcome.wasStoppedByAFullDisk else {
                XCTAssertNil(CopyPageSheet.whatAFullDiskStopped(outcome, leftOutOnTheChecklist: leftOut, noun: .class), why)
                XCTAssertEqual(CopyPageResultView.skipLines(for: skipped, couldNotBeRemoved: [], noun: .class), expected, why)
                continue
            }
            let stopped: CopyStoppedByAFullDisk = try XCTUnwrap(
                CopyPageSheet.whatAFullDiskStopped(outcome, leftOutOnTheChecklist: leftOut, noun: .class), why
            )
            var said: [String] = []
            for row in stopped.rows {
                said.append(row.line)
            }
            said.append(stopped.sentence)
            XCTAssertEqual(said, expected, why)
        }
    }

    /// A copy the disk stopped, at a page, at a picture, at the Media folder
    /// made for a course that has none, and at the Undo list: nothing is
    /// made, every page says so, no picture is listed, and the same copy goes
    /// in once there is room. MUST FAIL with "could not be copied." alone.
    func testACopyStoppedByAFullDiskSaysSoAndCanBeTriedAgain() async throws {
        try smallDisk.mountASmallDisk()
        for place in ["page", "picture", "aNewMediaFolder", "theList"] {
            try copies.freshStart()
            let request: CoursePageCopyRequest = try copies.buildTwoPagesAndAPicture(withoutMedia: place == "aNewMediaFolder")
            let list: URL? = UndoJournalLocation.folderOverride
            if place == "page" {
                UndoKillPoints.stagingWriteFailsAt = { (index: Int) -> Bool in return index == 1 }
            } else if place == "picture" || place == "aNewMediaFolder" {
                // After the two pages.
                UndoKillPoints.stagingWriteFailsAt = { (index: Int) -> Bool in return index == 2 }
            } else {
                fillTheDiskAtTheList()
            }
            let outcome: CoursePageCopyOutcome = await CoursePageCopier.copying(request)
            UndoKillPoints.stagingWriteFailsAt = nil
            makeRoomAgain()
            UndoJournalLocation.folderOverride = list
            XCTAssertTrue(outcome.createdNothing, place)
            var reasons: [String: CopySkip.Reason] = [:]
            for skip in outcome.skipped {
                reasons[skip.name] = skip.reason
            }
            XCTAssertEqual(reasons, [
                "Recursion": .thePageCouldNotBeWrittenTheDiskIsFull, "Loops": .thePageCouldNotBeWrittenTheDiskIsFull,
            ], place)
            let stopped: CopyStoppedByAFullDisk = try XCTUnwrap(
                CopyPageSheet.whatAFullDiskStopped(outcome, leftOutOnTheChecklist: [], noun: .class), place
            )
            let said: String = stopped.sentence
            XCTAssertEqual(stopped.rows.count, 1, place)
            XCTAssertTrue(said.hasSuffix("This Mac’s disk is full. Make some room, then try again."), said)
            XCTAssertFalse(FileManager.default.fileExists(atPath: copies.destinationPath + "/Concepts/Loops.md"), place)
            XCTAssertEqual(
                FileManager.default.fileExists(atPath: copies.destinationPath + "/Media"), place != "aNewMediaFolder", place
            )

            let again: CoursePageCopyOutcome = await CoursePageCopier.copying(request)
            XCTAssertEqual(again.pagesCreated.count, 2, place)
            XCTAssertNil(CopyPageSheet.whatAFullDiskStopped(again, leftOutOnTheChecklist: [], noun: .class), place)
        }
    }

    // MARK: - Every step of staging

    /// A step in a working folder of its own, at `root`.
    private func step(in root: URL) -> JournaledStep {
        return JournaledStep(workingFolder: root, maker: UndoStepMaker(madeBy: "menu", action: "copyAPage"))
    }

    /// What `step` was refused with.
    private func refusal(of step: JournaledStep, _ why: String) throws -> UndoRefusal {
        do {
            try step.make()
        } catch JournaledStepError.refused(let refusal, _) {
            return refusal
        }
        return try XCTUnwrap(nil, "\(why): the step went in")
    }

    /// A whole new folder on a disk that is really full: the system's own
    /// error is said as a full disk, nothing is left, and the same folder goes
    /// in once there is room. MUST FAIL with the error not told.
    func testANewFolderOnADiskThatIsReallyFullSaysSo() throws {
        try smallDisk.mountASmallDisk()
        let root: URL = smallDisk.diskURL.appendingPathComponent("wf", isDirectory: true)
        try FileManager.default.createDirectory(
            at: root.appendingPathComponent("courses/ICS4U"), withIntermediateDirectories: true
        )
        let media: URL = root.appendingPathComponent("courses/ICS4U/Media", isDirectory: true)
        // Named before the disk fills, as a folder a teacher works in is.
        _ = try FolderIdentityFile.identifier(forWorkingFolder: root)
        let picture: Data = Data(repeating: 0x41, count: 1_000_000)
        let stopped: JournaledStep = step(in: root)
        stopped.makeTree(at: media, folders: [], files: ["one.png": picture])
        ReferenceImportDiskFullTests.fillTheDisk(with: smallDisk.diskURL.appendingPathComponent("holiday.mov"))

        XCTAssertEqual(
            try refusal(of: stopped, "a full disk"), .couldNotWrite(path: "courses/ICS4U/Media", diskIsFull: true)
        )

        makeRoomAgain()
        XCTAssertEqual(
            try FileManager.default.contentsOfDirectory(atPath: root.appendingPathComponent("courses/ICS4U").path), []
        )
        let again: JournaledStep = step(in: root)
        again.makeTree(at: media, folders: [], files: ["one.png": picture])
        try again.make()
        XCTAssertEqual(try Data(contentsOf: media.appendingPathComponent("one.png")), picture)
    }

    /// A disk that fills as a staged file is pushed to it is a full disk too.
    /// MUST FAIL with only the write's own error read.
    func testAStagedFileThatCouldNotBePushedToTheDiskGivesItsError() {
        XCTAssertEqual(UndoSwap.stagingErrorNumber(of: UndoJournalError.couldNotStoreContent(ENOSPC)), ENOSPC)
        XCTAssertEqual(UndoSwap.stagingErrorNumber(of: UndoJournalError.couldNotSync(ENOSPC)), ENOSPC)
        XCTAssertEqual(UndoSwap.stagingErrorNumber(of: CocoaError(.fileNoSuchFile)), 0)
    }

    /// The disk fills as a FOLDER is made: on the way to a new folder, inside
    /// it, or on the way to where a file or a folder moves. Each says the full
    /// disk; any other error says what it did before. MUST FAIL with the
    /// folder's own error lost to the rename after it.
    func testAFolderThatCouldNotBeMadeSaysTheDiskIsFull() throws {
        for place in ["onTheWayToANewFolder", "insideANewFolder", "aFileMoved", "aFolderMoved"] {
            for systemError in [ENOSPC, EDQUOT, EIO] {
                let why: String = "\(place), \(systemError)"
                try copies.freshStart()
                let course: URL = copies.root.appendingPathComponent("courses/ICS4U", isDirectory: true)
                try FileManager.default.createDirectory(
                    at: course.appendingPathComponent("Old"), withIntermediateDirectories: true
                )
                try Data("Body.\n".utf8).write(to: course.appendingPathComponent("Old/Loops.md"))
                let stopped: JournaledStep = step(in: copies.root)
                var otherwise: UndoRefusal = .couldNotWrite(path: "courses/ICS4U/New/Media")
                var path: String = "courses/ICS4U/New/Media"
                var folderThatFails: String = "New"
                switch place {
                case "onTheWayToANewFolder":
                    stopped.makeTree(at: course.appendingPathComponent("New/Media"), folders: [], files: ["a.md": Data("A".utf8)])
                case "insideANewFolder":
                    stopped.makeTree(at: course.appendingPathComponent("New/Media"), folders: ["Inside"], files: [:])
                    folderThatFails = "Inside"
                case "aFileMoved":
                    XCTAssertTrue(stopped.move(
                        course.appendingPathComponent("Old/Loops.md"), to: course.appendingPathComponent("New/Loops.md")
                    ), why)
                    path = "courses/ICS4U/Old/Loops.md"
                    otherwise = .fileIsInUse(path: path)
                default:
                    XCTAssertTrue(stopped.moveFolder(
                        course.appendingPathComponent("Old"), to: course.appendingPathComponent("New/Old")
                    ), why)
                    path = "courses/ICS4U/Old"
                    otherwise = .fileIsInUse(path: path)
                }
                let failing: String = folderThatFails
                UndoKillPoints.makingAFolderFails = { (folder: String) -> Int32? in
                    return folder.hasSuffix("/" + failing) ? systemError : nil
                }
                let refused: UndoRefusal = try refusal(of: stopped, why)
                UndoKillPoints.makingAFolderFails = nil

                XCTAssertEqual(refused, systemError == EIO ? otherwise : .couldNotWrite(path: path, diskIsFull: true), why)
                XCTAssertEqual(try FileManager.default.contentsOfDirectory(atPath: course.path), ["Old"], why)
                XCTAssertEqual(
                    try Data(contentsOf: course.appendingPathComponent("Old/Loops.md")), Data("Body.\n".utf8), why
                )
            }
        }
    }

    /// The full disk is said only of what it stopped: a page whose place was
    /// taken meanwhile keeps its own sentence, and a copy refused for that is
    /// never a full disk. MUST FAIL with every refusal taken for a full disk.
    func testACopyStoppedByAnythingElseKeepsItsWords() async throws {
        let request: CoursePageCopyRequest = try copies.buildTwoPagesAndAPicture()
        let theirs: URL = URL(fileURLWithPath: copies.destinationPath + "/Concepts/Recursion.md")
        CoursePageCopier.beforeTheStepIsMade = {
            try? Data("THEIRS\n".utf8).write(to: theirs)
        }
        let outcome: CoursePageCopyOutcome = await CoursePageCopier.copying(request)
        XCTAssertNil(CopyPageSheet.whatAFullDiskStopped(outcome, leftOutOnTheChecklist: [], noun: .class))
        XCTAssertEqual(CopyPageResultView.skipLines(for: outcome.skipped, couldNotBeRemoved: [], noun: .class), [
            CopyPageWording.aPageOfThatNameIsAlreadyHere(page: "Recursion"),
            CopyPageWording.thePageCouldNotBeWritten(page: "Loops"),
            CopyPageWording.aPictureCouldNotBeCopied(name: "one.png"),
        ])
    }
}
