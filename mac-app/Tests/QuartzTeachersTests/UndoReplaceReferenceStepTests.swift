import XCTest
@testable import QuartzTeachers

/// u7-7b of #899 (U4c row 12; ORDER section 13): Replace Reference Course
/// is ONE step, one u7-7a replacement pair at `courses/<OLD>`: the old
/// reference course's `removeTree` held by the backup Replace makes of it
/// (u7-2's `heldBy`, with u7-3's `leftOut` and `addOns` for what that
/// backup leaves out, Round 14), and the new course's `createTree` taken in
/// from its staged folder, locked whole. No second landing step. Undo takes
/// the new course away and puts the old one back; Redo replaces again; the
/// backup stays in Backups either way (ruling 4 of 2026-12-11). The list
/// keeps no lock, so after a move the door locks the course at the place
/// again (`ReferenceCourseUpkeep.lockAfterAnUndoOrRedo`).
///
/// The act runs on real folders through `ReferenceReplacer.replace` with
/// the real backup, check and swap (`ReferenceReplacerTests`' fixture).
@MainActor
final class UndoReplaceReferenceStepTests: XCTestCase {

    // MARK: - Stored properties

    var rootURL: URL = URL(fileURLWithPath: "/")

    var workingFolderURL: URL = URL(fileURLWithPath: "/")

    var coursesDirectoryURL: URL = URL(fileURLWithPath: "/")

    var listFolder: URL = URL(fileURLWithPath: "/")

    var previousTrail: ProblemReportStore = ActivityTrail.store

    static let placePath: String = "courses/ICS3U-2025"

    static let pagePaths: [String] = ["section1/index.md", "Lessons/Lesson.md"]

    // MARK: - Computed properties

    var oldURL: URL {
        return coursesDirectoryURL.appendingPathComponent("ICS3U-2025")
    }

    var stagingURL: URL {
        return coursesDirectoryURL.appendingPathComponent(ReferenceStaging.stagingName(for: "ICS3U-2025"))
    }

    var backupsURL: URL {
        return coursesDirectoryURL.appendingPathComponent("_backups").appendingPathComponent("ICS3U-2025")
    }

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        let unique: String = UUID().uuidString
        rootURL = FileManager.default.temporaryDirectory.appendingPathComponent("undo-replace-reference-\(unique)")
        listFolder = FileManager.default.temporaryDirectory.appendingPathComponent("undo-replace-reference-list-\(unique)")
        workingFolderURL = rootURL.appendingPathComponent("workspace")
        coursesDirectoryURL = workingFolderURL.appendingPathComponent("courses")
        try ReferenceReplacerTests.writeCourse(at: coursesDirectoryURL.appendingPathComponent("ICS3U"), reference: false, says: "live")
        try Data("#!/bin/bash\n".utf8).write(to: workingFolderURL.appendingPathComponent("preview.sh"))
        try ReferenceReplacerTests.writeCourse(at: oldURL, reference: true, says: "old")
        ReferenceLock.lock(courseDirectory: oldURL)
        ActivityTrail.store = ProblemReportStore(folderURL: rootURL.appendingPathComponent("trail"))
        UndoJournalLocation.folderOverride = listFolder
        BuildOutputLocation.buildsRootOverride = rootURL.appendingPathComponent("builds")
    }

    override func tearDown() async throws {
        UndoKillPoints.hook = nil
        UndoKillPoints.fileInUseAtSwap = nil
        UndoKillPoints.putBackFailsAt = nil
        CourseActivity.reset()
        UndoJournalLocation.folderOverride = nil
        BuildOutputLocation.buildsRootOverride = nil
        ReferenceStaging.claimedStagingKeys = []
        ActivityTrail.store = previousTrail
        UndoReplaceReferenceStepTests.letEverythingBeWritten(in: rootURL)
        ReferenceLock.clearLock(at: rootURL)
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: rootURL)
    }

    // MARK: - Functions: helpers

    /// Every folder under `folderURL` writable again (a test that made one
    /// read-only, so a delete inside it fails, may stop before it puts it
    /// back).
    static func letEverythingBeWritten(in folderURL: URL) {
        guard let walker = FileManager.default.enumerator(at: folderURL, includingPropertiesForKeys: [.isDirectoryKey]) else {
            return
        }
        while let entry = walker.nextObject() as? URL {
            let values: URLResourceValues? = try? entry.resourceValues(forKeys: [.isDirectoryKey])
            if values?.isDirectory == true {
                try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: entry.path)
            }
        }
    }

    /// What the next opening of the working folder does once the process
    /// that replaced is gone: recovery over the list (u7-10 runs it at
    /// launch), then the reading's own tidies, then the reading's upkeep
    /// that locks every reference course (`WorkspaceModel` reads the folder
    /// in this order).
    func openTheFolderAgain() async throws {
        let survivor: UndoJournal = UndoJournal(folderURL: listFolder, processIsAlive: { _ in false })
        let root: URL = workingFolderURL
        try survivor.withLock { writer in
            _ = UndoRecovery.run(writer, resolveRoot: { _ in root })
        }
        ReferenceReplacer.finishingFoldersTakenOut = nil
        ReferenceReplacer.sweepLeftovers(inCoursesDirectory: coursesDirectoryURL)
        // The finish of a `-gone` folder runs off the main actor (A-L1 of
        // the review of u7-8 to u7-10): the reading starts it, and the
        // opening is done once it is.
        let finishing: Task<Int, Never>? = ReferenceReplacer.finishingFoldersTakenOut
        XCTAssertNotNil(finishing, "the reading starts the finish of a -gone folder off the main actor")
        _ = await finishing?.value
        ReferenceStaging.sweepLeftovers(inCoursesDirectory: coursesDirectoryURL)
        if let course = ReferenceReplacer.courseOnTheShelf(folderName: "ICS3U-2025", coursesDirectoryURL: coursesDirectoryURL) {
            ReferenceCourseUpkeep.bringUpToDate([course], inWorkingFolder: workingFolderURL)
        }
    }

    /// Every file under the old course's place, by relative path, with its
    /// bytes.
    func snapshotOfThePlace() throws -> [String: Data] {
        var result: [String: Data] = [:]
        let rootPath: String = oldURL.standardizedFileURL.path + "/"
        guard let walker = FileManager.default.enumerator(at: oldURL, includingPropertiesForKeys: [.isDirectoryKey]) else {
            return result
        }
        while let entry = walker.nextObject() as? URL {
            let values: URLResourceValues = try entry.resourceValues(forKeys: [.isDirectoryKey])
            if values.isDirectory == true {
                continue
            }
            let path: String = entry.standardizedFileURL.path
            result[String(path.dropFirst(rootPath.count))] = try Data(contentsOf: entry)
        }
        return result
    }

    /// Gives the old course what a backup of it leaves out and Replace's
    /// check accepts missing: Plantoir's diagram and graph add-ons, the
    /// first exactly as a pass leaves it (put back from the app's carried
    /// copy) and the second with Obsidian's own settings file for it added
    /// (held in the step's zip of what the backup leaves out), as
    /// `UndoRemoveCourseStepTests` does; locked again after. No `.git`:
    /// Replace's check refuses a course holding one (parked for Russell).
    func giveTheOldCourseWhatBackupsLeaveOut() throws {
        ReferenceLock.clearLock(at: oldURL)
        let resources: URL = try XCTUnwrap(Bundle.main.resourceURL)
        let carried: URL = resources.appendingPathComponent(ObsidianFigureAddOns.carriedFolderName, isDirectory: true)
        var files: [String: Data] = [
            ".obsidian/app.json": Data("{}\n".utf8),
            ".obsidian/community-plugins.json": Data("[\"obsidian-tikzjax\", \"obsidian-functionplot\"]\n".utf8),
        ]
        var first: Bool = true
        for addOn in ObsidianFigureAddOns.pinned {
            let folder: ObsidianFigureAddOns.FolderInMemory = try XCTUnwrap(
                ObsidianFigureAddOns.carriedFolder(of: addOn, in: carried), "the app carries \(addOn.id)"
            )
            for (path, data) in folder.files {
                files[".obsidian/plugins/" + addOn.id + "/" + path] = data
            }
            if !first {
                files[".obsidian/plugins/" + addOn.id + "/data.json"] = Data("{\"chosenByTheTeacher\": true}\n".utf8)
            }
            first = false
        }
        for (path, data) in files {
            let fileURL: URL = oldURL.appendingPathComponent(path)
            try FileManager.default.createDirectory(at: fileURL.deletingLastPathComponent(), withIntermediateDirectories: true)
            try data.write(to: fileURL)
        }
        ReferenceLock.lock(courseDirectory: oldURL)
    }

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    func resolve() -> (UndoWorkingFolder) -> URL? {
        let root: URL = workingFolderURL
        return { _ in root }
    }

    func steps() throws -> [UndoStepRecord] {
        var records: [UndoStepRecord] = []
        for (_, record) in try journal().read().records {
            records.append(record)
        }
        return records
    }

    /// The new course, made under the old course's hidden name, claimed
    /// and locked, as every door makes it; then Replace.
    func replace() async throws {
        XCTAssertEqual(ReferenceStaging.claim("ICS3U-2025", inCoursesDirectory: coursesDirectoryURL), .claimed)
        try ReferenceReplacerTests.writeCourse(at: stagingURL, reference: true, says: "new")
        ReferenceLock.lock(courseDirectory: stagingURL)
        defer {
            ReferenceStaging.giveBack("ICS3U-2025", inCoursesDirectory: coursesDirectoryURL)
        }
        _ = try await ReferenceReplacer.replace(
            ReferenceReplacer.Asked(folderName: "ICS3U-2025", source: "a test course"),
            withStagedAt: stagingURL,
            coursesDirectoryURL: coursesDirectoryURL,
            world: ReferenceReplacerTests.quietWorld()
        )
    }

    func undo() -> UndoOutcome {
        return journal().undoNewest(resolveRoot: resolve())
    }

    func redo() -> UndoOutcome {
        return journal().redoNewest(resolveRoot: resolve())
    }

    func isUndone(_ outcome: UndoOutcome) -> Bool {
        if case .undone = outcome {
            return true
        }
        return false
    }

    func isRedone(_ outcome: UndoOutcome) -> Bool {
        if case .redone = outcome {
            return true
        }
        return false
    }

    /// The door's own lock after a move, as `afterUndoMove` makes it.
    func lockAfterTheMove() throws {
        let record: UndoStepRecord = try XCTUnwrap(try steps().first)
        ReferenceCourseUpkeep.lockAfterAnUndoOrRedo(of: record.step, inWorkingFolder: workingFolderURL)
    }

    func everyPageIsLocked(_ folderURL: URL) -> Bool {
        for path in UndoReplaceReferenceStepTests.pagePaths {
            if !ReferenceLock.isLocked(folderURL.appendingPathComponent(path)) {
                return false
            }
        }
        return true
    }

    func backups() -> [String] {
        let names: [String] = (try? FileManager.default.contentsOfDirectory(atPath: backupsURL.path)) ?? []
        var zips: [String] = []
        for name in names where name.hasSuffix(".zip") {
            zips.append(name)
        }
        return zips
    }

    /// What the courses folder holds by name, Backups and Plantoir's own
    /// `.internal` left out.
    func coursesFolderNames() -> [String] {
        var names: [String] = []
        let found: [String] = (try? FileManager.default.contentsOfDirectory(atPath: coursesDirectoryURL.path)) ?? []
        for name in found where name != "_backups" && name != ".internal" {
            names.append(name)
        }
        names.sort()
        return names
    }

    /// The pages of a course folder and what they say: "old" or "new"
    /// when both pages say so and the settings are there, else a line
    /// saying what is wrong.
    func whatThePlaceHolds() -> String {
        if !FileManager.default.fileExists(atPath: oldURL.path) {
            return "nothing"
        }
        var words: Set<String> = []
        for path in UndoReplaceReferenceStepTests.pagePaths {
            guard let text = try? String(contentsOf: oldURL.appendingPathComponent(path), encoding: .utf8) else {
                return "a page missing: \(path)"
            }
            words.insert(text.contains("\nold\n") ? "old" : (text.contains("\nnew\n") ? "new" : "?"))
        }
        if !FileManager.default.fileExists(atPath: oldURL.appendingPathComponent("course_config.json").path) {
            return "no settings"
        }
        if words.count != 1 {
            return "a mix: \(words.sorted())"
        }
        return words.first ?? "?"
    }

    // MARK: - Functions: 1, one step

    /// 1. Replace makes ONE step holding the replacement pair at the old
    /// course's place, the removal held by the backup Replace made; no
    /// second landing step. MUST FAIL with Replace left off the list, or the
    /// landing made as a step of its own.
    func testReplaceIsOneStepHoldingTheReplacementPair() async throws {
        try await replace()

        let records: [UndoStepRecord] = try steps()
        XCTAssertEqual(records.count, 1, "one step, no second landing step")
        let step: UndoStep = try XCTUnwrap(records.first?.step)
        XCTAssertEqual(step.action?.key, "replaceReferenceCourse")
        var kinds: [String] = []
        for op in step.ops {
            kinds.append(op.kind)
        }
        XCTAssertEqual(kinds, ["removeTree", "createTree"])
        XCTAssertEqual(UndoOp.replacementPairs(in: step.ops).count, 1, "the pair")
        let removal: UndoOp = try XCTUnwrap(step.ops.first)
        XCTAssertEqual(removal.path, UndoReplaceReferenceStepTests.placePath)
        let zip: String = try XCTUnwrap(removal.heldBy?.zip)
        XCTAssertTrue(zip.hasPrefix("courses/_backups/ICS3U-2025/"), zip)
        XCTAssertEqual(backups().count, 1, "the backup is in Backups")

        XCTAssertEqual(whatThePlaceHolds(), "new")
        XCTAssertTrue(everyPageIsLocked(oldURL), "the new course is locked whole")
        XCTAssertEqual(coursesFolderNames(), ["ICS3U", "ICS3U-2025"], "nothing beside the place")
    }

    // MARK: - Functions: 2 to 4, Undo and Redo

    /// 2 and 4. Undo takes the new course away and puts the old one back,
    /// locked as it was once the door has locked it again; the backup stays.
    /// MUST FAIL with the lock not put back after the Undo.
    func testUndoPutsTheOldCourseBackLockedAndKeepsTheBackup() async throws {
        try await replace()

        XCTAssertTrue(isUndone(undo()), "the Undo went ahead")
        try lockAfterTheMove()

        XCTAssertEqual(whatThePlaceHolds(), "old", "the old course is back")
        XCTAssertTrue(everyPageIsLocked(oldURL), "the old course is locked as it was")
        XCTAssertEqual(coursesFolderNames(), ["ICS3U", "ICS3U-2025"], "the new course is gone, nothing beside the place")
        XCTAssertEqual(backups().count, 1, "the backup stays in Backups")
    }

    /// 3 and 4. Redo replaces again, the new course locked; the backup
    /// stays. MUST FAIL with the lock not put back after the Redo.
    func testRedoReplacesAgainLockedAndKeepsTheBackup() async throws {
        try await replace()
        XCTAssertTrue(isUndone(undo()))
        try lockAfterTheMove()

        XCTAssertTrue(isRedone(redo()), "the Redo went ahead")
        try lockAfterTheMove()

        XCTAssertEqual(whatThePlaceHolds(), "new", "the new course is back")
        XCTAssertTrue(everyPageIsLocked(oldURL), "the new course is locked again")
        XCTAssertEqual(coursesFolderNames(), ["ICS3U", "ICS3U-2025"])
        XCTAssertEqual(backups().count, 1, "the backup stays in Backups")
    }

    /// Undo and Redo, twice round: each time the place holds one whole locked
    /// course, and nothing piles up beside it or in Backups (#1002).
    func testUndoAndRedoTwiceRound() async throws {
        try await replace()
        for round in 1...2 {
            XCTAssertTrue(isUndone(undo()), "Undo, round \(round)")
            try lockAfterTheMove()
            XCTAssertEqual(whatThePlaceHolds(), "old", "round \(round)")
            XCTAssertTrue(everyPageIsLocked(oldURL), "the old course is locked, round \(round)")
            XCTAssertEqual(coursesFolderNames(), ["ICS3U", "ICS3U-2025"], "after Undo, round \(round)")

            XCTAssertTrue(isRedone(redo()), "Redo, round \(round)")
            try lockAfterTheMove()
            XCTAssertEqual(whatThePlaceHolds(), "new", "round \(round)")
            XCTAssertTrue(everyPageIsLocked(oldURL), "the new course is locked, round \(round)")
            XCTAssertEqual(coursesFolderNames(), ["ICS3U", "ICS3U-2025"], "after Redo, round \(round)")
        }
        XCTAssertEqual(backups().count, 1, "the one backup stays in Backups")
    }

    // MARK: - Functions: 5, the new course changed since

    /// 5. A page added to the new course after Replace (in Obsidian, say):
    /// Undo would take content away, so it does not go ahead (U4c row 8's
    /// rule) and nothing moves. MUST FAIL with the new course judged by
    /// anything looser than its listing or as made.
    func testANewCourseChangedSinceIsNotUndone() async throws {
        try await replace()
        try Data("---\ntitle: Added\n---\nadded\n".utf8).write(to: oldURL.appendingPathComponent("Lessons/Added.md"))

        XCTAssertFalse(isUndone(undo()), "the Undo went ahead over a page added since")
        XCTAssertEqual(whatThePlaceHolds(), "new")
        XCTAssertTrue(FileManager.default.fileExists(atPath: oldURL.appendingPathComponent("Lessons/Added.md").path))
        XCTAssertEqual(coursesFolderNames(), ["ICS3U", "ICS3U-2025"])
    }

    // MARK: - Functions: 6, a stop at each move

    /// 6. Replace stopped at each point of its swap (before the old course
    /// is taken out, between the take-out and the take-in, after the last
    /// rename, while the old course is deleted) as a process that died
    /// there stops: nothing tidied by Replace's own catch, so a stop before
    /// the take-in leaves the staged new course where it was (the review's
    /// L3). Then the next opening of the folder: one whole course at the
    /// place, old or new, never neither, locked, nothing beside it.
    /// MUST FAIL with the new course renamed in before the old one is out,
    /// or the old one deleted before the new one is in.
    func testAStopAtEachMoveThenRecoveryLeavesOneWholeCourse() async throws {
        let points: [(name: String, point: UndoKillPoint, stagingLeft: Bool)] = [
            (name: "before the take-out", point: .beforeSwap(0), stagingLeft: true),
            (name: "between the take-out and the take-in", point: .beforeSwap(1), stagingLeft: true),
            (name: "after the last rename", point: .afterTheLastSwap, stagingLeft: false),
            (name: "while the old course is deleted", point: .whileDeletingAFolder, stagingLeft: false),
        ]
        for stop in points {
            try await tearDown()
            try await setUp()
            let wanted: UndoKillPoint = stop.point
            UndoKillPoints.hook = { point in point == wanted }
            do {
                try await replace()
                XCTFail("\(stop.name): Replace went ahead past the stop")
            } catch {
            }
            UndoKillPoints.hook = nil
            XCTAssertEqual(
                FileManager.default.fileExists(atPath: stagingURL.path), stop.stagingLeft,
                "\(stop.name): the staged course is not as a process that died there leaves it"
            )

            try await openTheFolderAgain()

            let holds: String = whatThePlaceHolds()
            XCTAssertTrue(holds == "old" || holds == "new", "\(stop.name): the place holds \(holds)")
            XCTAssertTrue(everyPageIsLocked(oldURL), "\(stop.name): the course at the place is not locked")
            XCTAssertEqual(coursesFolderNames(), ["ICS3U", "ICS3U-2025"], "\(stop.name): something left beside the place")
            XCTAssertEqual(backups().count, 1, "\(stop.name): the backup stays")
        }
    }

    // MARK: - Functions: 7, what the backup leaves out

    /// 7. (Brief test 2; the review's L1.) The old course holds Plantoir's
    /// add-ons, one as a pass leaves it and one with a file of the
    /// teacher's added, which no backup holds: after Undo every byte of it
    /// is back, both included (Round 14, "Back exactly"). MUST FAIL with
    /// the step not holding what the backup leaves out.
    func testUndoPutsBackTheAddOnsTheBackupLeavesOut() async throws {
        try giveTheOldCourseWhatBackupsLeaveOut()
        let before: [String: Data] = try snapshotOfThePlace()
        var addOnFiles: Int = 0
        for path in before.keys where path.hasPrefix(".obsidian/plugins/") {
            addOnFiles += 1
        }
        XCTAssertGreaterThan(addOnFiles, 2)

        try await replace()
        XCTAssertNotEqual(try snapshotOfThePlace(), before, "the new course is in")
        XCTAssertTrue(isUndone(undo()), "the Undo went ahead")
        try lockAfterTheMove()

        XCTAssertEqual(try snapshotOfThePlace(), before, "every byte is back, both add-ons included")
        XCTAssertTrue(everyPageIsLocked(oldURL))
        XCTAssertEqual(coursesFolderNames(), ["ICS3U", "ICS3U-2025"])
    }

    // MARK: - Functions: 8 and 9, the two sentences that rest on recovery

    /// 8. (The review's L2; u7-10b, MEDIUM 2.) The new course cannot be
    /// taken in, and the old one cannot be put back either: the teacher
    /// reads `couldNotPutBackYet` ("Plantoir puts it back the next time
    /// this working folder is opened"), and the next opening does, in the
    /// app's own order and in this same Plantoir: a window reads the
    /// folder, the step left part way here is settled off the main actor,
    /// and the window reads again: the old course back whole, locked,
    /// nothing beside it, and in the sidebar. MUST FAIL with that case said
    /// as an ordinary `couldNotReplace`, or with the opening leaving the
    /// step to a later launch because its process is this one.
    func testNotPutBackIsSaidAndTheNextOpeningPutsItBack() async throws {
        UndoKillPoints.fileInUseAtSwap = { index in index == 1 }
        UndoKillPoints.putBackFailsAt = { index in index == 0 }
        do {
            try await replace()
            XCTFail("Replace went ahead with the take-in refused")
        } catch let problem as ReferenceReplacer.Problem {
            XCTAssertEqual(problem, .couldNotPutBackYet(course: "ICS3U"))
        }
        UndoKillPoints.fileInUseAtSwap = nil
        UndoKillPoints.putBackFailsAt = nil
        XCTAssertNotEqual(whatThePlaceHolds(), "old", "the put-back failed, so the old course is not at its place yet")

        let workspace: WorkspaceModel = try await aWindowOpensTheFolder()

        XCTAssertEqual(whatThePlaceHolds(), "old", "the next opening puts the old course back")
        XCTAssertTrue(everyPageIsLocked(oldURL), "the old course is locked again")
        XCTAssertEqual(coursesFolderNames(), ["ICS3U", "ICS3U-2025"], "nothing beside the place")
        XCTAssertEqual(backups().count, 1)
        XCTAssertTrue(theWindowLists("ICS3U-2025", workspace), "the course put back is in the sidebar")
    }

    /// Replace leaves the old course out and cannot put it back yet, so the
    /// teacher reads `couldNotPutBackYet`.
    func aReplaceThatCouldNotPutBackYet() async throws {
        UndoKillPoints.fileInUseAtSwap = { index in index == 1 }
        UndoKillPoints.putBackFailsAt = { index in index == 0 }
        do {
            try await replace()
            XCTFail("Replace went ahead with the take-in refused")
        } catch let problem as ReferenceReplacer.Problem {
            XCTAssertEqual(problem, .couldNotPutBackYet(course: "ICS3U"))
        }
        UndoKillPoints.fileInUseAtSwap = nil
        UndoKillPoints.putBackFailsAt = nil
        XCTAssertNotEqual(whatThePlaceHolds(), "old", "the put-back failed, so the old course is not at its place yet")
    }

    /// Waits for a window's reading, and any reading after a recovery.
    func theReadingsOf(_ workspace: WorkspaceModel) async {
        await workspace.readingAfterRecovery?.value
        _ = await ReferenceReplacer.finishingFoldersTakenOut?.value
        lockAsTheReadingDoes()
    }

    /// 8b. (u7-10b's review, MEDIUM 1, `reopen`.) After `couldNotPutBackYet`
    /// the teacher closes the window and opens a new one (File > New Window,
    /// or the Dock icon), which reopens the last working folder: that is an
    /// opening too, so the old course is back and in the sidebar. MUST FAIL
    /// with `reopen` not counted as an opening.
    func testANewWindowReopeningTheFolderPutsItBack() async throws {
        try await aReplaceThatCouldNotPutBackYet()
        ReferenceReplacer.finishingFoldersTakenOut = nil
        let defaults: UserDefaults = TestDefaults.make()
        WindowFolderMemory.recordLastWorkingFolder(RememberedFolder.make(for: workingFolderURL), defaults: defaults)
        let workspace: WorkspaceModel = WorkspaceModel(defaults: defaults)
        WorkspaceModel.registerWindowModel(workspace)
        defer {
            WorkspaceModel.unregisterWindowModel(workspace)
        }
        workspace.adoptFolderForNewWindow(among: [workspace])
        await theReadingsOf(workspace)

        XCTAssertEqual(whatThePlaceHolds(), "old", "the new window's opening puts the old course back")
        XCTAssertTrue(theWindowLists("ICS3U-2025", workspace), "the course put back is in the sidebar")
    }

    /// 8c. (u7-10b's review, MEDIUM 1, a window beside one already on the
    /// folder.) The new window opens the folder the window in front shows:
    /// an opening too. MUST FAIL with that route not counted as an opening.
    func testANewWindowBesideOneOnTheFolderPutsItBack() async throws {
        try await aReplaceThatCouldNotPutBackYet()
        ReferenceReplacer.finishingFoldersTakenOut = nil
        let front: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        front.adoptRestoredPath(workingFolderURL.path)
        let claimsBefore: Date = WindowFolderMemory.claimsOpenUntil
        WindowFolderMemory.claimsOpenUntil = Date(timeIntervalSinceNow: -1)
        defer {
            WindowFolderMemory.claimsOpenUntil = claimsBefore
        }
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.adoptFolderForNewWindow(among: [front, workspace])
        XCTAssertNotNil(workspace.workspaceURL, "the new window opened the front window's folder")
        await theReadingsOf(workspace)

        XCTAssertEqual(whatThePlaceHolds(), "old", "the new window's opening puts the old course back")
        XCTAssertTrue(theWindowLists("ICS3U-2025", workspace), "the course put back is in the sidebar")
    }

    /// Opens a window on the working folder in this process, as a teacher
    /// does, and returns once its reading, and any reading again after a
    /// recovery, has ended (the finish of a `-gone` folder included).
    func aWindowOpensTheFolder() async throws -> WorkspaceModel {
        ReferenceReplacer.finishingFoldersTakenOut = nil
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.chooseWorkspace(at: workingFolderURL)
        await workspace.readingAfterRecovery?.value
        _ = await ReferenceReplacer.finishingFoldersTakenOut?.value
        lockAsTheReadingDoes()
        return workspace
    }

    /// The reading's upkeep locks every reference course it lists, in the
    /// background (`ReferenceCourseUpkeep.bringUpToDateInBackground`, which
    /// hands back nothing to wait on): the same walk, waited for here.
    func lockAsTheReadingDoes() {
        if let course = ReferenceReplacer.courseOnTheShelf(folderName: "ICS3U-2025", coursesDirectoryURL: coursesDirectoryURL) {
            ReferenceCourseUpkeep.bringUpToDate([course], inWorkingFolder: workingFolderURL)
        }
    }

    /// Whether the window lists a course in the folder `folderName`.
    func theWindowLists(_ folderName: String, _ workspace: WorkspaceModel) -> Bool {
        for course in workspace.courses where course.directoryURL.lastPathComponent == folderName {
            return true
        }
        return false
    }

    /// 11. (u7-10b, MEDIUM 2.) Replace killed between the take-out and the
    /// take-in, and Plantoir opened again with that folder open: the window
    /// reads while launch recovery is under way, recovery puts the old
    /// course back, and the window reads the folder again, so the course
    /// is in the sidebar. MUST FAIL with no reading after recovery.
    func testAReplaceKilledThenALaunchWithTheFolderOpenShowsTheCourse() async throws {
        UndoLaunchRecovery.forgetForATest()
        defer {
            UndoLaunchRecovery.forgetForATest()
        }
        UndoKillPoints.hook = { point in point == .beforeSwap(1) }
        do {
            try await replace()
            XCTFail("Replace went ahead past the stop")
        } catch {
        }
        UndoKillPoints.hook = nil
        XCTAssertEqual(whatThePlaceHolds(), "nothing", "the old course is out and the new one not in")
        let root: URL = workingFolderURL
        let recovery: Task<Void, Never> = UndoLaunchRecovery.start(
            journal: UndoJournal(folderURL: listFolder, processIsAlive: { _ in false }),
            resolveRoot: { _ in root }
        )

        let workspace: WorkspaceModel = try await aWindowOpensTheFolderDuring(recovery)

        XCTAssertEqual(whatThePlaceHolds(), "old", "recovery puts the old course back")
        XCTAssertTrue(theWindowLists("ICS3U-2025", workspace), "the course put back is in the sidebar")
    }

    /// Opens a window while `recovery` is under way, then waits for it and
    /// for the window's reading after it.
    func aWindowOpensTheFolderDuring(_ recovery: Task<Void, Never>) async throws -> WorkspaceModel {
        ReferenceReplacer.finishingFoldersTakenOut = nil
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.chooseWorkspace(at: workingFolderURL)
        await recovery.value
        await workspace.readingAfterRecovery?.value
        _ = await ReferenceReplacer.finishingFoldersTakenOut?.value
        lockAsTheReadingDoes()
        return workspace
    }

    /// 9. (The review's L2.) The swap is made, and the old course's folder
    /// cannot be deleted just now (a folder inside it that will not let go
    /// of its files): the trail says "its own folder could not be tidied
    /// away yet, and is the next time this working folder is opened", and
    /// the next opening does. MUST FAIL with the line not said, or the
    /// leftover not finished.
    func testAnOldFolderNotDeletedYetIsSaidAndTheNextOpeningFinishesIt() async throws {
        let stubborn: URL = oldURL.appendingPathComponent("Lessons")
        try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: stubborn.path)

        try await replace()

        XCTAssertEqual(whatThePlaceHolds(), "new")
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertTrue(
            trail.contains("its own folder could not be tidied away yet, and is the next time this working folder is opened"),
            trail
        )
        var leftBeside: Bool = false
        for name in (try? FileManager.default.contentsOfDirectory(atPath: coursesDirectoryURL.path)) ?? [] {
            if name.hasPrefix(".ICS3U-2025" + UndoSwap.stagedMarker) {
                leftBeside = true
            }
        }
        XCTAssertTrue(leftBeside, "the old course's folder is still beside the place")
        UndoReplaceReferenceStepTests.letEverythingBeWritten(in: coursesDirectoryURL)

        try await openTheFolderAgain()

        XCTAssertEqual(coursesFolderNames(), ["ICS3U", "ICS3U-2025"], "nothing left beside the place")
        XCTAssertEqual(whatThePlaceHolds(), "new")
        XCTAssertTrue(everyPageIsLocked(oldURL))
    }

    // MARK: - Functions: refused for another change (#899 u7-24, Round 23 number 3)

    /// Replace with the list held by another change says Round 23's
    /// sentence, then "Wait a moment…", and the old course stays as it was.
    /// The reference course's folder is "ICS3U-2025" and its recorded code
    /// "ICS3U": the sentence names the code, as the sidebar shows it.
    /// MUST FAIL with the old "could not be replaced. It is as it was.", or
    /// with the folder's name.
    func testAReplaceWithTheListHeldSaysItsSentence() async throws {
        try FileManager.default.createDirectory(at: listFolder, withIntermediateDirectories: true)
        let lockURL: URL = UndoJournal(folderURL: listFolder).lockFileURL
        let descriptor: Int32 = open(lockURL.path, O_RDWR | O_CREAT | O_CLOEXEC, 0o644)
        XCTAssertEqual(flock(descriptor, LOCK_EX | LOCK_NB), 0, "the test holds the list's lock")
        defer { close(descriptor) }

        do {
            try await replace()
            XCTFail("the replace went ahead")
        } catch {
            XCTAssertEqual(
                error.localizedDescription,
                RefusedForAnotherChange.said(RefusedForAnotherChange.replaceReferenceCourse(course: "ICS3U", listIsBusy: true))
            )
        }
        XCTAssertEqual(whatThePlaceHolds(), "old")
        XCTAssertEqual(ReferenceReplacer.courseOnTheShelf(
            folderName: "ICS3U-2025", coursesDirectoryURL: coursesDirectoryURL
        )?.displayCode, "ICS3U", "the fixture's code differs from its folder")
    }
}
