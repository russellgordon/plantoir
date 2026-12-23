import Synchronization
import XCTest
@testable import QuartzTeachers

/// #1071 D4b, the folder half: Edit ▸ Undo Deploy for a folder destination
/// takes away the files the deploy added, then the folders it added once
/// they are empty, and puts back every file it replaced or removed, from
/// the step's held place, byte for byte; Redo Deploy puts the deploy's
/// files back and sets the replaced ones aside again. A file the deploy
/// wrote that has changed since is refused with the first alert, nothing
/// moved, the list cleared. A destination that cannot be found (its disk
/// not connected) is never judged changed: the list is kept.
///
/// The deploy is made by the real runner with a stand-in launcher that acts
/// as `deploy.sh --to-folder --keep-replaced-in` does; Undo is chosen
/// through the menu's own model. No host is ever reached: the web host is
/// `FakeWebsiteHost`, and no web leg is deployed here.
///
/// Resets `CourseActivity`, `PreviewLeases` and `WorkLeaseRegistry` —
/// process-wide state — around every test; safe only because the scheme runs
/// test classes one at a time (`parallelizable = "NO"`).
@MainActor
final class UndoDeployFolderAndFirstTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = URL(fileURLWithPath: "/")

    var listFolder: URL = URL(fileURLWithPath: "/")

    /// Where the deploy copies section 1: `section1` inside the folder
    /// the teacher chose, as `deploy.sh` copies it (#1098), outside the
    /// working folder.
    var siteFolder: URL = URL(fileURLWithPath: "/")

    /// The folder the teacher chose in Settings.
    var chosenFolder: URL {
        return siteFolder.deletingLastPathComponent()
    }

    var previousTrail: ProblemReportStore = ActivityTrail.store

    var host: FakeWebsiteHost = FakeWebsiteHost()

    /// Every alert said: title, then message.
    var said: [String] = []

    /// The destination's files before the deploy, by path inside it.
    var siteBefore: [String: Data] = [:]

    // MARK: - Computed properties

    var courseURL: URL {
        return root.appendingPathComponent("courses/ICS3U", isDirectory: true)
    }

    var fragmentFolder: URL {
        return courseURL.appendingPathComponent(".publish_state/section1.published-pages", isDirectory: true)
    }

    var folder: CourseConfiguration.DeployDestination {
        return CourseConfiguration.DeployDestination(type: "local_folder", path: chosenFolder.path)
    }

    // MARK: - Setting up

    override func setUp() async throws {
        CourseActivity.reset()
        PreviewLeases.reset()
        WorkLeaseRegistry.reset()
        ScriptRunner.refusesNewRuns = false
        let unique: String = UUID().uuidString
        let temporary: URL = FileManager.default.temporaryDirectory
        root = temporary.appendingPathComponent("undo-deploy-folder-\(unique)", isDirectory: true)
        listFolder = temporary.appendingPathComponent("undo-deploy-folder-list-\(unique)", isDirectory: true)
        siteFolder = temporary.appendingPathComponent("undo-deploy-folder-site-\(unique)", isDirectory: true)
            .appendingPathComponent("section1", isDirectory: true)
        try FileManager.default.createDirectory(
            at: courseURL.appendingPathComponent("section1/All Classes"), withIntermediateDirectories: true
        )
        try FileManager.default.createDirectory(
            at: siteFolder.appendingPathComponent("lessons"), withIntermediateDirectories: true
        )
        try Data("old home\n".utf8).write(to: siteFolder.appendingPathComponent("index.html"))
        try Data("old lesson\n".utf8).write(to: siteFolder.appendingPathComponent("lessons/one.html"))
        try Data("a page the deploy removes\n".utf8).write(to: siteFolder.appendingPathComponent("lessons/gone.html"))
        siteBefore = files(under: siteFolder)
        let configuration: [String: Any] = [
            "course_code": "ICS3U",
            "course_name": "Introduction to Computer Science",
            "section_numbers": [1],
            "num_sections": 1,
            "per_section_folders": ["All Classes"],
            "per_section_files": [],
        ]
        try JSONSerialization.data(withJSONObject: configuration, options: [.prettyPrinted])
            .write(to: courseURL.appendingPathComponent("course_config.json"))
        UndoJournalLocation.folderOverride = listFolder
        previousTrail = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent(".trail"))
        ScheduledDeploy.launchAgentsDirectoryOverride = root.appendingPathComponent("LaunchAgents")
        ScheduledDeploy.scheduledScriptsDirectoryOverride = root.appendingPathComponent("scheduled")
        try stubTheDeployLauncher()
        SectionWindowControllers.shared.forgetAll()
        host = FakeWebsiteHost()
        said = []
    }

    override func tearDown() async throws {
        UndoFolderDeploy.stopsAt = nil
        UndoKillPoints.hook = nil
        if let mountedDisk {
            detach(mountedDisk)
        }
        mountedDisk = nil
        XCTAssertEqual(host.everyCall(), [], "a folder deploy's Undo reaches no web host")
        CourseActivity.reset()
        PreviewLeases.reset()
        WorkLeaseRegistry.reset()
        UndoJournalLocation.folderOverride = nil
        ScheduledDeploy.launchAgentsDirectoryOverride = nil
        ScheduledDeploy.scheduledScriptsDirectoryOverride = nil
        ActivityTrail.store = previousTrail
        try? FileManager.default.removeItem(at: root)
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: chosenFolder)
    }

    // MARK: - A second disk (review of D4b, MEDIUM 1)

    /// The small disk image this test made and attached, if any.
    var mountedDisk: URL?

    /// Moves the destination onto a small disk image of the test's own,
    /// attached for this test and detached in `tearDown`, so the held place
    /// (in the working folder) and the destination are on two disks.
    func putTheDestinationOnASecondDisk() throws {
        let image: URL = root.appendingPathComponent("second-disk.dmg")
        let mountPoint: URL = root.appendingPathComponent("second-disk", isDirectory: true)
        try FileManager.default.createDirectory(at: mountPoint, withIntermediateDirectories: true)
        XCTAssertEqual(runTool("/usr/bin/hdiutil", ["create", "-size", "8m", "-fs", "HFS+", "-volname", "PlantoirTest", image.path]), 0)
        XCTAssertEqual(runTool("/usr/bin/hdiutil", ["attach", "-nobrowse", "-noverify", "-mountpoint", mountPoint.path, image.path]), 0)
        mountedDisk = mountPoint
        let onTheDisk: URL = mountPoint.appendingPathComponent("site/section1", isDirectory: true)
        try FileManager.default.createDirectory(at: onTheDisk.deletingLastPathComponent(), withIntermediateDirectories: true)
        try FileManager.default.copyItem(at: siteFolder, to: onTheDisk)
        try FileManager.default.removeItem(at: chosenFolder)
        siteFolder = onTheDisk
        let diskOfTheSite: URL? = (try? onTheDisk.resourceValues(forKeys: [.volumeURLKey]))?.volume
        let diskOfTheRoot: URL? = (try? root.resourceValues(forKeys: [.volumeURLKey]))?.volume
        XCTAssertNotNil(diskOfTheSite)
        XCTAssertNotEqual(diskOfTheSite?.standardizedFileURL.path, diskOfTheRoot?.standardizedFileURL.path, "two disks")
    }

    func detach(_ mountPoint: URL) {
        _ = runTool("/usr/bin/hdiutil", ["detach", "-force", mountPoint.path])
    }

    func runTool(_ path: String, _ arguments: [String]) -> Int32 {
        let process: Process = Process()
        process.executableURL = URL(fileURLWithPath: path)
        process.arguments = arguments
        process.standardOutput = FileHandle.nullDevice
        process.standardError = FileHandle.nullDevice
        do {
            try process.run()
        } catch {
            return -1
        }
        process.waitUntilExit()
        return process.terminationStatus
    }

    /// Every temporary copy an exchange left, anywhere in the destination
    /// or the working folder.
    func copiesLeft() -> [String] {
        var result: [String] = []
        for folder in [siteFolder, root] {
            let walker = FileManager.default.enumerator(atPath: folder.path)
            while let name = walker?.nextObject() as? String {
                if (name as NSString).lastPathComponent.hasPrefix(UndoFolderDeploy.copyPrefix) {
                    result.append(name)
                }
            }
        }
        return result
    }

    /// Stops the exchange of the destination's `index.html` once, at `stop`.
    func stopOnce(at stop: UndoFolderDeploy.ExchangeStop) {
        let stopped: UndoSeam<Bool> = UndoSeam(false)
        UndoFolderDeploy.stopsAt = { (point: UndoFolderDeploy.ExchangeStop, file: URL) -> Bool in
            if !stopped.value && point == stop && file.lastPathComponent == "index.html" {
                stopped.value = true
                return true
            }
            return false
        }
    }

    /// An Undo cut off with both copies whole and nothing renamed, on a
    /// destination on another disk: the next Undo goes in, the folder is
    /// as before, and no copy is left (at D4b's head every later try was
    /// refused).
    func testAnUndoCutAfterTheCopiesOnASecondDiskGoesInNextTime() async throws {
        try putTheDestinationOnASecondDisk()
        siteBefore = files(under: siteFolder)
        try await deploy()
        stopOnce(at: .afterTheCopies)
        try await choose(.backward)
        UndoFolderDeploy.stopsAt = nil
        said = []
        try await choose(.backward)
        XCTAssertEqual(said, [], "the second Undo goes in")
        XCTAssertEqual(files(under: siteFolder), siteBefore, "the destination is exactly as before the deploy")
        XCTAssertEqual(copiesLeft(), [], "no temporary copy is left")
        XCTAssertNotNil(try redoCandidate())
    }

    /// An Undo cut off after the destination's rename and before the held
    /// place's, on a second disk: the menu does not grey it, the next Undo
    /// finishes it, nothing is cut short or lost, one trail line says so,
    /// and Redo then puts the deploy back.
    func testAnUndoCutAfterTheFirstRenameIsFinishedAndNothingIsLost() async throws {
        try putTheDestinationOnASecondDisk()
        siteBefore = files(under: siteFolder)
        try await deploy()
        let deployed: [String: Data] = files(under: siteFolder)
        stopOnce(at: .afterTheFirstRename)
        try await choose(.backward)
        UndoFolderDeploy.stopsAt = nil
        XCTAssertNotEqual(try undoJudged(), .changedSince, "a cut-off move is not a change since")
        said = []
        try await choose(.backward)
        XCTAssertEqual(said, [], "the second Undo goes in")
        XCTAssertEqual(files(under: siteFolder), siteBefore, "every replaced file is back whole")
        XCTAssertEqual(copiesLeft(), [])
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertTrue(trail.contains("finishing a folder deploy's move that was cut off"), trail)
        try await choose(.forward)
        XCTAssertEqual(files(under: siteFolder), deployed, "Redo puts the deploy's files back whole")
    }

    /// Review of D4b's fix, FL1: an Undo cut off after the first rename,
    /// then the next Undo cannot rename the held place's copy in. The move
    /// stops there, refused as could not write (no words of its own: the
    /// refusal's trail line), with one trail line; the
    /// copy (the only copy of the replaced file) is never removed.
    func testASettleThatCannotRenameStopsTheMoveAndKeepsTheOnlyCopy() async throws {
        try putTheDestinationOnASecondDisk()
        siteBefore = files(under: siteFolder)
        try await deploy()
        stopOnce(at: .afterTheFirstRename)
        try await choose(.backward)
        let copies: [String] = copiesLeft()
        XCTAssertFalse(copies.isEmpty, "the cut-off exchange left the held place's copy")
        UndoFolderDeploy.stopsAt = { (point: UndoFolderDeploy.ExchangeStop, file: URL) -> Bool in
            return point == .atTheSettleRename
        }
        said = []
        try await choose(.backward)
        UndoFolderDeploy.stopsAt = nil
        XCTAssertNil(try redoCandidate(), "the Undo is refused: nothing moved to the Redo side")
        XCTAssertEqual(copiesLeft(), copies, "the held place's copy is still there, never removed")
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertTrue(trail.contains("could not finish a folder deploy's move that was cut off"), trail)
    }

    // MARK: - A refused exchange (#1111, point 1)

    /// The held place's copy of `path`.
    func heldFile(_ path: String) throws -> URL {
        let keptIn: String = try XCTUnwrap(try folderOp().keptIn)
        return URL(fileURLWithPath: root.path + "/" + keptIn + "/" + path)
    }

    /// A mover that refuses to rename onto `refusedRename`, to remove
    /// `refusedRemoval`, and to put back onto `refusedPutBack`; the real
    /// mover otherwise.
    func refusingMover(rename refusedRename: URL?, removal refusedRemoval: URL?, putBack refusedPutBack: URL?) -> UndoFolderMover {
        let standard: UndoFolderMover = UndoFolderMover.standard
        let renamePath: String? = refusedRename?.standardizedFileURL.path
        let removalPath: String? = refusedRemoval?.standardizedFileURL.path
        let putBackPath: String? = refusedPutBack?.standardizedFileURL.path
        return UndoFolderMover(
            name: "refusing",
            rename: { (copy: URL, place: URL) -> Bool in
                if place.standardizedFileURL.path == renamePath {
                    return false
                }
                return standard.rename(copy, place)
            },
            remove: { (place: URL) -> Bool in
                if place.standardizedFileURL.path == removalPath {
                    return false
                }
                return standard.remove(place)
            },
            putBack: { (copy: URL, place: URL) -> Bool in
                if place.standardizedFileURL.path == putBackPath {
                    return false
                }
                return standard.putBack(copy, place)
            }
        )
    }

    /// Undo or Redo through the list's door, with `mover` moving the files.
    func move(_ direction: UndoDirection, with mover: UndoFolderMover) throws -> UndoOutcome {
        let list: UndoJournal = UndoJournal(folderURL: try journal().folderURL, folderMover: mover)
        let workingFolder: URL = root
        let places: UndoMovePlaces = UndoMovePlaces(website: host)
        if direction == .backward {
            return list.undoNewest(resolveRoot: { _ in workingFolder }, places: places)
        }
        return list.redoNewest(resolveRoot: { _ in workingFolder }, places: places)
    }

    /// A Redo whose rename into the held place of the second of the files
    /// it moves is refused: every file in the deploy's folder is the
    /// teacher's own, byte for byte; no spare copy is left; the step is
    /// back on the Redo list.
    func testARedoRefusedAtTheHeldFileLeavesTheTeachersFilesInTheFolder() async throws {
        try await deploy()
        try await choose(.backward)
        let mover: UndoFolderMover = refusingMover(rename: try heldFile("index.html"), removal: nil, putBack: nil)
        let outcome: UndoOutcome = try move(.forward, with: mover)
        guard case .refused = outcome else {
            XCTFail("the Redo is refused: \(outcome)")
            return
        }
        XCTAssertEqual(files(under: siteFolder), siteBefore, "every file in the folder is the teacher's own")
        XCTAssertEqual(copiesLeft(), [], "no spare copy is left")
        XCTAssertNotNil(try redoCandidate(), "the step is on the Redo list")
    }

    /// The same for an Undo: every file is the deploy's; the step is on the
    /// Undo list.
    func testAnUndoRefusedAtTheHeldFileLeavesTheDeploysFilesInTheFolder() async throws {
        try await deploy()
        let deployed: [String: Data] = files(under: siteFolder)
        let mover: UndoFolderMover = refusingMover(rename: try heldFile("index.html"), removal: nil, putBack: nil)
        let outcome: UndoOutcome = try move(.backward, with: mover)
        guard case .refused = outcome else {
            XCTFail("the Undo is refused: \(outcome)")
            return
        }
        XCTAssertEqual(files(under: siteFolder), deployed, "every file in the folder is the deploy's")
        XCTAssertEqual(copiesLeft(), [], "no spare copy is left")
        XCTAssertNotNil(try head(), "the step is on the Undo list")
    }

    /// A Redo refused at the removal from the held place of a file the
    /// deploy added (the last file it moves): the added file goes again,
    /// every earlier file is put back, no spare copy is left.
    func testARedoRefusedAtTheRemovalLeavesTheTeachersFilesInTheFolder() async throws {
        try await deploy()
        try await choose(.backward)
        let mover: UndoFolderMover = refusingMover(rename: nil, removal: try heldFile("new.html"), putBack: nil)
        let outcome: UndoOutcome = try move(.forward, with: mover)
        guard case .refused = outcome else {
            XCTFail("the Redo is refused: \(outcome)")
            return
        }
        XCTAssertEqual(files(under: siteFolder), siteBefore, "every file in the folder is the teacher's own")
        XCTAssertEqual(copiesLeft(), [], "no spare copy is left")
        XCTAssertNotNil(try redoCandidate(), "the step is on the Redo list")
    }

    /// The put-back refused too: the teacher's old page still exists whole
    /// in the deploy's folder (beside its place, under the spare copy's
    /// name), which nothing of the list's clean-up deletes.
    func testAPutBackRefusedKeepsTheTeachersPageOutsideTheHeldPlace() async throws {
        try await deploy()
        try await choose(.backward)
        let place: URL = siteFolder.appendingPathComponent("index.html")
        let mover: UndoFolderMover = refusingMover(rename: try heldFile("index.html"), removal: nil, putBack: place)
        _ = try move(.forward, with: mover)
        let spare: URL = UndoFolderDeploy.copyPlace(beside: place)
        XCTAssertEqual(try? Data(contentsOf: spare), siteBefore["index.html"], "the teacher's page is whole in the deploy's folder")
    }

    /// Review of D4b, LOW 1: a folder the deploy added that the teacher
    /// opened in Finder (a lone `.DS_Store`) still goes with Undo.
    func testAnAddedFolderOpenedInFinderStillGoes() async throws {
        try await deploy()
        try Data("finder".utf8).write(to: siteFolder.appendingPathComponent("extra/deep/.DS_Store"))
        try await choose(.backward)
        XCTAssertFalse(exists("extra"), "the added folders are gone")
    }

    // MARK: - A move refused twice (#1111, part a2)

    /// The step's record on the list, whatever its phase.
    func record() throws -> UndoStepRecord {
        let seq: Int = try XCTUnwrap(try folderOpStep()?.seq)
        return try XCTUnwrap(try journal().read().records[seq])
    }

    /// The deploy's step, read from any phase.
    func folderOpStep() throws -> UndoStep? {
        for record in try journal().read().stepsOnTheList {
            for op in record.step.ops where op.knownKind == .folderDeploy {
                return record.step
            }
        }
        return nil
    }

    /// Every byte string anywhere under the deploy's folder or the working
    /// folder: where a page's bytes may still be found.
    func everyBytesKept() -> [Data] {
        var result: [Data] = []
        for folder in [siteFolder, root] {
            for (_, data) in files(under: folder) {
                result.append(data)
            }
        }
        return result
    }

    /// A new step by the teacher: publishes a page of the course, which
    /// drops the Redo list.
    func makeANewStep() throws {
        let path: String = "courses/ICS3U/section1/All Classes/Page \(UUID().uuidString).md"
        try Data("---\ntitle: Page\npublish: false\n---\nBody.\n".utf8).write(to: root.appendingPathComponent(path))
        let changes: [UndoFileChange] = UndoContractReplay.changes(
            setting: [(path: path, key: "publish", line: "publish: true")], in: root
        )
        let draft: UndoStepDraft = UndoStepDraft(
            action: UndoAction(key: "publishPages", arguments: ["pageCount": "1"]),
            madeBy: "menu",
            workingFolderURL: root,
            workingFolderPath: root.path,
            course: "ICS3U",
            section: 1,
            actionClass: "A",
            holds: "section",
            changes: changes,
            recomputes: []
        )
        let list: UndoJournal = try UndoJournalLocation.standardJournal(forWorkingFolderAt: root)
        _ = JournaledWrite.perform(draft, in: list)
    }

    /// A mover that refuses the held place's `index.html` and the put-back
    /// of the deploy folder's `index.html`: a move refused twice.
    func refusedTwice() throws -> UndoFolderMover {
        return refusingMover(
            rename: try heldFile("index.html"), removal: nil, putBack: siteFolder.appendingPathComponent("index.html")
        )
    }

    /// The menu's answers now, read through `mover`'s list.
    func menuAnswers(with mover: UndoFolderMover = UndoFolderMover.standard) async throws -> UndoMenuAnswers {
        let list: UndoJournal = UndoJournal(folderURL: try journal().folderURL, folderMover: mover)
        let workingFolder: URL = root
        let state: UndoMenuState = UndoMenuState(
            journal: list,
            frontWindow: { UndoMenuFront(workingFolderPath: UndoMenuFront.canonicalFolderPath(of: workingFolder), courseCode: "ICS3U") },
            holdsInThisCopy: { UndoHoldsInThisCopy.nothing },
            resolveRoot: { _ in workingFolder }
        )
        await state.refresh()
        return state.answers
    }

    /// A Redo refused at the held place and refused again at the put-back:
    /// left part way (in flight, noted here), never failed; a new step by
    /// the teacher then deletes nothing: the teacher's old page still
    /// exists whole. MUST FAIL with the second refusal reported as plain
    /// failure.
    func testARedoRefusedTwiceIsLeftPartWayAndANewStepLosesNothing() async throws {
        try await deploy()
        try await choose(.backward)
        let outcome: UndoOutcome = try move(.forward, with: try refusedTwice())
        guard case .refused(_, let cleared) = outcome else {
            return XCTFail("the Redo is refused: \(outcome)")
        }
        XCTAssertFalse(cleared)
        let left: UndoStepRecord = try record()
        XCTAssertEqual(left.phase, .redoing, "left part way: in flight, never failed")
        XCTAssertTrue(UndoStepsLeftHere.holds(left.step.seq, in: try journal()), "noted as given up on here")
        try makeANewStep()
        let oldHome: Data = try XCTUnwrap(siteBefore["index.html"])
        XCTAssertTrue(everyBytesKept().contains(oldHome), "the teacher's old page still exists whole")
    }

    /// The same with an earlier file's exchange-back refused: the move of
    /// `lessons/one.html` is refused at the held place, and putting back
    /// `index.html` (moved before it) is refused at its first rename.
    func testARedoWhoseExchangeBackIsRefusedIsLeftPartWay() async throws {
        try await deploy()
        try await choose(.backward)
        let held: String = try heldFile("lessons/one.html").standardizedFileURL.path
        let home: String = siteFolder.appendingPathComponent("index.html").standardizedFileURL.path
        let homeRenames: CallCount = CallCount()
        let standard: UndoFolderMover = UndoFolderMover.standard
        let mover: UndoFolderMover = UndoFolderMover(
            name: "refusing the exchange-back",
            rename: { (copy: URL, place: URL) -> Bool in
                let path: String = place.standardizedFileURL.path
                if path == held {
                    return false
                }
                if path == home && homeRenames.next() >= 2 {
                    return false
                }
                return standard.rename(copy, place)
            },
            remove: standard.remove,
            putBack: standard.putBack
        )
        let outcome: UndoOutcome = try move(.forward, with: mover)
        guard case .refused = outcome else {
            return XCTFail("the Redo is refused: \(outcome)")
        }
        let left: UndoStepRecord = try record()
        XCTAssertEqual(left.phase, .redoing, "left part way: in flight, never failed")
        try makeANewStep()
        let oldHome: Data = try XCTUnwrap(siteBefore["index.html"])
        XCTAssertTrue(everyBytesKept().contains(oldHome), "the teacher's old page still exists whole")
    }

    /// The menu for a Redo given up on here: Redo Deploy is offered, with
    /// its title; Undo is as it was before the refusal. A live process
    /// other than this one holding the step: not offered.
    func testAMoveGivenUpOnHereIsStillOfferedAndAnotherProcesssIsNot() async throws {
        try await deploy()
        try await choose(.backward)
        let before: UndoMenuAnswers = try await menuAnswers()
        _ = try move(.forward, with: try refusedTwice())
        let after: UndoMenuAnswers = try await menuAnswers()
        XCTAssertTrue(after.redo.isEnabled, "Redo is still offered: \(after.redo)")
        XCTAssertEqual(after.redo.title, before.redo.title)
        XCTAssertEqual(after.undo, before.undo, "the other item is as before")
        let list: UndoJournal = try journal()
        let elsewhere: UndoAvailability = list.availability(.forward, inThisCopy: UndoHoldsInThisCopy.nothing, ownPID: getpid() + 100_000)
        guard case .anotherChangeIsUnderWay = elsewhere else {
            return XCTFail("a step another live process holds stays greyed: \(elsewhere)")
        }
    }

    /// Chosen again with the cause gone: settled, then moved; every file is
    /// the deploy's, byte for byte; no spare copy left.
    func testARedoGivenUpOnIsSettledThenMovedWhenChosenAgain() async throws {
        try await deploy()
        let deployed: [String: Data] = files(under: siteFolder)
        try await choose(.backward)
        _ = try move(.forward, with: try refusedTwice())
        try await choose(.forward)
        XCTAssertEqual(said, [], "it goes in")
        XCTAssertEqual(files(under: siteFolder), deployed, "every file is the deploy's")
        XCTAssertEqual(copiesLeft(), [], "no spare copy is left")
        XCTAssertNotNil(try head(), "Undo Deploy is offered")
        XCTAssertFalse(UndoStepsLeftHere.holds(try record().step.seq, in: try journal()), "the mark is forgotten")
    }

    /// Chosen again with the cause still there: the same alert; the
    /// teacher's page is still whole; still offered.
    func testARedoGivenUpOnWithTheCauseStillThereSaysTheSameAgain() async throws {
        try await deploy()
        try await choose(.backward)
        let mover: UndoFolderMover = try refusedTwice()
        try await choose(.forward, with: mover)
        let first: [String] = said
        XCTAssertEqual(first.count, 2, "one alert: \(first)")
        said = []
        try await choose(.forward, with: mover)
        XCTAssertEqual(said, first, "the same alert again")
        let oldHome: Data = try XCTUnwrap(siteBefore["index.html"])
        XCTAssertTrue(everyBytesKept().contains(oldHome), "the teacher's old page still exists whole")
        let answers: UndoMenuAnswers = try await menuAnswers(with: mover)
        XCTAssertTrue(answers.redo.isEnabled, "still offered")
    }

    /// An Undo refused twice: left part way; a new step loses nothing (the
    /// deploy's page still exists whole).
    func testAnUndoRefusedTwiceIsLeftPartWay() async throws {
        try await deploy()
        let deployed: [String: Data] = files(under: siteFolder)
        let outcome: UndoOutcome = try move(.backward, with: try refusedTwice())
        guard case .refused = outcome else {
            return XCTFail("the Undo is refused: \(outcome)")
        }
        XCTAssertEqual(try record().phase, .undoing, "left part way: in flight, never failed")
        let answers: UndoMenuAnswers = try await menuAnswers()
        XCTAssertTrue(answers.undo.isEnabled, "Undo is still offered: \(answers.undo)")
        try makeANewStep()
        let newHome: Data = try XCTUnwrap(deployed["index.html"])
        XCTAssertTrue(everyBytesKept().contains(newHome), "the deploy's page still exists whole")
    }

    /// An Undo given up on, chosen again with the cause gone: settled, then
    /// moved; the folder exactly as before the deploy; no spare copy.
    func testAnUndoGivenUpOnIsSettledThenMovedWhenChosenAgain() async throws {
        try await deploy()
        _ = try move(.backward, with: try refusedTwice())
        try await choose(.backward)
        XCTAssertEqual(said, [], "it goes in")
        XCTAssertEqual(files(under: siteFolder), siteBefore, "the folder is exactly as before the deploy")
        XCTAssertEqual(copiesLeft(), [], "no spare copy is left")
        XCTAssertNotNil(try redoCandidate(), "Redo Deploy is offered")
    }

    // MARK: - A put-back judges each file (#1111 part a3)

    /// A mover that refuses the held place's `lessons/one.html` and the
    /// exchange-back of `index.html` (its second rename): the move is given
    /// up on with `index.html` moved and every other file where it started.
    func refusedPartWay() throws -> UndoFolderMover {
        let held: String = try heldFile("lessons/one.html").standardizedFileURL.path
        let home: String = siteFolder.appendingPathComponent("index.html").standardizedFileURL.path
        let homeRenames: CallCount = CallCount()
        let standard: UndoFolderMover = UndoFolderMover.standard
        return UndoFolderMover(
            name: "refusing part way",
            rename: { (copy: URL, place: URL) -> Bool in
                let path: String = place.standardizedFileURL.path
                if path == held {
                    return false
                }
                if path == home && homeRenames.next() >= 2 {
                    return false
                }
                return standard.rename(copy, place)
            },
            remove: standard.remove,
            putBack: standard.putBack
        )
    }

    /// Writes the teacher's hand edit into the deploy's folder.
    func editByHand(_ path: String) throws -> Data {
        let edit: Data = Data("<p>Edited by hand \(UUID().uuidString)</p>\n".utf8)
        try edit.write(to: siteFolder.appendingPathComponent(path))
        return edit
    }

    /// Whether any file in the held place holds `bytes`.
    func theHeldPlaceHolds(_ bytes: Data) throws -> Bool {
        let keptIn: String = try XCTUnwrap(try folderOp().keptIn)
        let held: URL = URL(fileURLWithPath: root.path + "/" + keptIn, isDirectory: true)
        for (_, data) in files(under: held) {
            if data == bytes {
                return true
            }
        }
        return false
    }

    /// Whether the list still holds the deploy's step.
    func theStepIsOnTheList() throws -> Bool {
        return try folderOpStep() != nil
    }

    /// A Redo given up on, then a page it had not reached edited by hand,
    /// then chosen again (through the list's door: the menu greys it while a page is changed since): the edit stays exactly where it is and never goes
    /// into the held place; the moved file is back; the step is closed and
    /// the list cleared (`undo.recoveryCases`); every old page and the edit
    /// are in the deploy's folder. MUST FAIL with the put-back not judging.
    func testARedoGivenUpOnThenAPageNotReachedEditedByHandLeavesTheEdit() async throws {
        try await deploy()
        try await choose(.backward)
        _ = try move(.forward, with: try refusedPartWay())
        XCTAssertEqual(try record().phase, .redoing, "given up on part way")
        let edit: Data = try editByHand("lessons/one.html")
        _ = try move(.forward, with: UndoFolderMover.standard)
        XCTAssertEqual(try Data(contentsOf: siteFolder.appendingPathComponent("lessons/one.html")), edit, "the edit is where it was")
        XCTAssertFalse(try theStepIsOnTheList(), "the step is closed and the list cleared")
        var expected: [String: Data] = siteBefore
        expected["lessons/one.html"] = edit
        XCTAssertEqual(files(under: siteFolder), expected, "every old page and the edit are in the deploy's folder")
        XCTAssertEqual(copiesLeft(), [], "no spare copy is left")
    }

    /// The same with the page it HAD moved edited by hand: the teacher's
    /// old page is then only in the held place, so the step stays in flight
    /// and keeps it; the edit stays where it is; choosing again says the
    /// folder changed since. MUST FAIL with the put-back not judging.
    func testARedoGivenUpOnThenAPageItMovedEditedByHandKeepsTheOldPage() async throws {
        try await deploy()
        try await choose(.backward)
        _ = try move(.forward, with: try refusedPartWay())
        let edit: Data = try editByHand("index.html")
        let outcome: UndoOutcome = try move(.forward, with: UndoFolderMover.standard)
        guard case .refused(let refusal, let cleared) = outcome, case .changedSince = refusal else {
            return XCTFail("refused as changed since: \(outcome)")
        }
        XCTAssertFalse(cleared, "the list is kept")
        XCTAssertEqual(try Data(contentsOf: siteFolder.appendingPathComponent("index.html")), edit, "the edit is where it was")
        XCTAssertFalse(try theHeldPlaceHolds(edit), "the edit is never taken into the held place")
        let oldHome: Data = try XCTUnwrap(siteBefore["index.html"])
        XCTAssertEqual(try Data(contentsOf: try heldFile("index.html")), oldHome, "the old page is kept in the held place")
        XCTAssertEqual(try record().phase, .redoing, "left in flight")
        _ = try move(.forward, with: UndoFolderMover.standard)
        XCTAssertEqual(try Data(contentsOf: siteFolder.appendingPathComponent("index.html")), edit, "still the edit")
        XCTAssertEqual(try Data(contentsOf: try heldFile("index.html")), oldHome, "still the old page")
    }

    /// An Undo given up on, then a page it had not reached edited by hand,
    /// then chosen again: the moved page goes forward again, the edit
    /// stays exactly where it is; closed and cleared. MUST FAIL with the
    /// put-back not judging.
    func testAnUndoGivenUpOnThenAPageNotReachedEditedByHandLeavesTheEdit() async throws {
        try await deploy()
        let deployed: [String: Data] = files(under: siteFolder)
        _ = try move(.backward, with: try refusedPartWay())
        XCTAssertEqual(try record().phase, .undoing, "given up on part way")
        let edit: Data = try editByHand("lessons/one.html")
        _ = try move(.backward, with: UndoFolderMover.standard)
        XCTAssertFalse(try theStepIsOnTheList(), "the step is closed and the list cleared")
        var expected: [String: Data] = deployed
        expected["lessons/one.html"] = edit
        XCTAssertEqual(files(under: siteFolder), expected, "the deploy's pages and the edit are in the deploy's folder")
    }

    /// An Undo given up on, then the page it had moved edited by hand: the
    /// edit stays where it is, never in the held place; closed and cleared.
    func testAnUndoGivenUpOnThenAPageItMovedEditedByHandLeavesTheEdit() async throws {
        try await deploy()
        let deployed: [String: Data] = files(under: siteFolder)
        let heldHome: URL = try heldFile("index.html")
        _ = try move(.backward, with: try refusedPartWay())
        let edit: Data = try editByHand("index.html")
        let heldBefore: Data = try Data(contentsOf: heldHome)
        _ = try move(.backward, with: UndoFolderMover.standard)
        XCTAssertFalse(try theStepIsOnTheList(), "the step is closed and the list cleared")
        var expected: [String: Data] = deployed
        expected["index.html"] = edit
        XCTAssertEqual(files(under: siteFolder), expected, "the deploy's pages and the edit are in the deploy's folder")
        XCTAssertEqual(heldBefore, deployed["index.html"], "the held place held the deploy's page, which a build makes again")
    }

    // MARK: - A move cut off by a sudden close (#1111 part b)

    /// Undo or Redo of the deploy stopped by a sudden close just after its
    /// undoing or redoing line: in flight, nothing moved yet.
    func cutJustAfterItsLine(_ direction: UndoDirection) throws {
        let point: UndoKillPoint = direction == .backward ? .afterUndoing : .afterRedoing
        UndoKillPoints.hook = { (stop: UndoKillPoint) -> Bool in
            return stop == point
        }
        _ = try move(direction, with: UndoFolderMover.standard)
        UndoKillPoints.hook = nil
    }

    /// Undo or Redo of the deploy stopped by a sudden close part way
    /// through the folder: the process reached the folder (its last
    /// target) and had moved its first `files` files (sorted, as it moves
    /// them) when it was closed. Stood in by a close after the last swap,
    /// then the files it had not reached exchanged back through the mover.
    ///
    /// `point` is where the close is stood in. The folder is the first
    /// target of a deploy with no web leg, so `.beforeSwap(1)` leaves the
    /// step's own pages untouched, as a real close in the folder does.
    func cutAfter(_ direction: UndoDirection, files: Int, at point: UndoKillPoint = .afterTheLastSwap) throws {
        UndoKillPoints.hook = { (stop: UndoKillPoint) -> Bool in
            return stop == point
        }
        _ = try move(direction, with: UndoFolderMover.standard)
        UndoKillPoints.hook = nil
        XCTAssertEqual(try record().phase, direction == .backward ? .undoing : .redoing, "cut off in flight")
        let paths: [String] = UndoFolderDeploy.filePaths(of: try folderOp())
        var index: Int = files
        while index < paths.count {
            let path: String = paths[index]
            let result: UndoFolderDeploy.ExchangeResult = UndoFolderDeploy.exchange(
                siteFolder.appendingPathComponent(path), try heldFile(path), mover: UndoFolderMover.standard
            )
            XCTAssertEqual(result, .exchanged, "\(path) not reached")
            index += 1
        }
    }

    /// The path of the folder op's file number `index`, counted from 0.
    func filePath(_ index: Int) throws -> String {
        return UndoFolderDeploy.filePaths(of: try folderOp())[index]
    }

    /// The next start: a new list whose predecessor's process is dead (or
    /// still running), recovered as at launch.
    func recoverAtTheNextStart(predecessorIsAlive: Bool = false) async throws {
        UndoTrail.install()
        let alive: Bool = predecessorIsAlive
        let next: UndoJournal = UndoJournal(
            folderURL: try journal().folderURL,
            processIsAlive: { (_: UndoProcess) -> Bool in
                return alive
            }
        )
        let workingFolder: URL = root
        await UndoRecoveryLeases.recoverHolding(next, resolveRoot: { (_: UndoWorkingFolder) -> URL? in
            return workingFolder
        })
    }

    /// How many trail lines are the contract's rolled-back line for
    /// `phase`, whatever count of files it names.
    func rolledBackLines(_ phase: UndoPhase) -> Int {
        let pattern: [String] = UndoTrail.rolledBackLine(course: "ICS3U", section: 1, phase: phase, files: 0)
            .components(separatedBy: "0 files")
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        var count: Int = 0
        for line in trail.components(separatedBy: "\n") where line.contains(pattern[0]) && line.hasSuffix(pattern[1]) {
            count += 1
        }
        return count
    }

    /// A Redo cut off by a sudden close after 1 file of 5: at the next
    /// start every file is the teacher's old one, no spare copy anywhere,
    /// the step back on the Redo list, one trail line. MUST FAIL with
    /// recovery trusting the folder's one state.
    func testARedoCutAfterOneFileIsPutBackAtTheNextStart() async throws {
        try await deploy()
        try await choose(.backward)
        try cutAfter(.forward, files: 1)
        try await recoverAtTheNextStart()
        XCTAssertEqual(files(under: siteFolder), siteBefore, "every file is the teacher's old one")
        XCTAssertEqual(copiesLeft(), [], "no spare copy is left")
        XCTAssertEqual(try record().phase, .undone, "back on the Redo list")
        XCTAssertNotNil(try redoCandidate())
        XCTAssertEqual(rolledBackLines(.redoing), 1, "one trail line")
    }

    /// The common real cut (review of part b, LOW 1): closed inside the
    /// folder, before any of the step's own pages was reached. The files
    /// put back make it rolled back, with its trail line, never "not made".
    /// MUST FAIL with the settle not told how many files were put back.
    func testARedoCutInTheFolderBeforeTheStepsPagesIsRolledBack() async throws {
        try await deploy()
        try await choose(.backward)
        try cutAfter(.forward, files: 1, at: .beforeSwap(1))
        try await recoverAtTheNextStart()
        XCTAssertEqual(files(under: siteFolder), siteBefore, "every file is the teacher's old one")
        XCTAssertEqual(try record().phase, .undone, "back on the Redo list")
        XCTAssertEqual(rolledBackLines(.redoing), 1, "one trail line")
    }

    /// An Undo cut off after 2 files of 5: every file the deployed one, the
    /// step on the Undo list, one trail line.
    func testAnUndoCutAfterTwoFilesIsPutForwardAtTheNextStart() async throws {
        try await deploy()
        let deployed: [String: Data] = files(under: siteFolder)
        try cutAfter(.backward, files: 2)
        try await recoverAtTheNextStart()
        XCTAssertEqual(files(under: siteFolder), deployed, "every file is the deployed one")
        XCTAssertEqual(copiesLeft(), [])
        XCTAssertEqual(try record().phase, .done, "back on the Undo list")
        XCTAssertNotNil(try head())
        XCTAssertEqual(rolledBackLines(.undoing), 1, "one trail line")
    }

    /// A Redo cut before any file: recorded as not made, nothing moved.
    func testARedoCutBeforeAnyFileIsRecordedAsNotMade() async throws {
        try await deploy()
        try await choose(.backward)
        try cutJustAfterItsLine(.forward)
        try await recoverAtTheNextStart()
        XCTAssertEqual(files(under: siteFolder), siteBefore)
        XCTAssertEqual(try record().phase, .undone)
        XCTAssertEqual(rolledBackLines(.redoing), 0)
    }

    /// A Redo cut after every file: recorded as made, nothing moved back.
    func testARedoCutAfterEveryFileIsRecordedAsMade() async throws {
        try await deploy()
        let deployed: [String: Data] = files(under: siteFolder)
        try await choose(.backward)
        try cutAfter(.forward, files: 5)
        try await recoverAtTheNextStart()
        XCTAssertEqual(files(under: siteFolder), deployed, "the deploy's files stay")
        XCTAssertEqual(try record().phase, .done, "recorded as made")
    }

    /// A Redo cut between the copies and the renames of its second file:
    /// the leftover copies are settled first, that file whole on the
    /// teacher's side, every file the teacher's old one, no copy left.
    /// MUST FAIL with the leftovers not settled first.
    func testARedoCutBetweenTheCopiesAndTheRenamesIsPutBackWhole() async throws {
        try await deploy()
        try await choose(.backward)
        try cutAfter(.forward, files: 1)
        let second: String = try filePath(1)
        let stopped: UndoSeam<Bool> = UndoSeam(false)
        UndoFolderDeploy.stopsAt = { (point: UndoFolderDeploy.ExchangeStop, _: URL) -> Bool in
            if !stopped.value && point == .afterTheCopies {
                stopped.value = true
                return true
            }
            return false
        }
        _ = UndoFolderDeploy.exchange(siteFolder.appendingPathComponent(second), try heldFile(second), mover: UndoFolderMover.standard)
        UndoFolderDeploy.stopsAt = nil
        XCTAssertFalse(copiesLeft().isEmpty, "the cut left its copies")
        try await recoverAtTheNextStart()
        XCTAssertEqual(files(under: siteFolder), siteBefore, "every file is the teacher's old one, whole")
        XCTAssertEqual(copiesLeft(), [], "no spare copy is left")
        XCTAssertEqual(try record().phase, .undone)
    }

    /// A Redo cut after 1 file, then a file it had not reached edited by
    /// hand before the next start: the edit untouched and never in the
    /// held place, the moved file put back, the step interrupted and the
    /// list cleared (`undo.recoveryCases`).
    func testARedoCutThenAPageEditedByHandLeavesTheEditAtTheNextStart() async throws {
        try await deploy()
        try await choose(.backward)
        try cutAfter(.forward, files: 1)
        var notReached: String = ""
        for path in UndoFolderDeploy.filePaths(of: try folderOp()).dropFirst() where siteBefore[path] != nil && notReached.isEmpty {
            notReached = path
        }
        let edit: Data = try editByHand(notReached)
        let keptIn: String = try XCTUnwrap(try folderOp().keptIn)
        let held: URL = URL(fileURLWithPath: root.path + "/" + keptIn, isDirectory: true)
        try await recoverAtTheNextStart()
        var expected: [String: Data] = siteBefore
        expected[notReached] = edit
        XCTAssertEqual(files(under: siteFolder), expected, "the edit is where it was; the moved file is back")
        var heldBytes: [Data] = []
        for (_, data) in files(under: held) {
            heldBytes.append(data)
        }
        XCTAssertFalse(heldBytes.contains(edit), "the edit is never taken into the held place")
        XCTAssertFalse(try theStepIsOnTheList(), "interrupted, the list cleared")
    }

    /// A step a live process holds is never touched at the next start.
    func testACutMoveALiveProcessHoldsIsUntouched() async throws {
        try await deploy()
        try await choose(.backward)
        try cutAfter(.forward, files: 1)
        let asLeft: [String: Data] = files(under: siteFolder)
        try await recoverAtTheNextStart(predecessorIsAlive: true)
        XCTAssertEqual(files(under: siteFolder), asLeft, "nothing moved")
        XCTAssertEqual(try record().phase, .redoing, "still in flight")
    }

    // MARK: - Helpers

    /// A stand-in `deploy.sh` for a folder leg, as rsync with
    /// `--backup --backup-dir` leaves it: the replaced `index.html` and
    /// `lessons/one.html` and the removed `lessons/gone.html` kept in the
    /// held place, `new.html` and `extra/deep/page.html` added (with their
    /// folders), and its line naming what it added, folders deepest first.
    /// It copies into `section<N>` inside the folder it is given, as
    /// `deploy.sh` does, and names paths inside that section folder (#1098).
    func stubTheDeployLauncher() throws {
        let script: String = """
        #!/bin/bash
        dest=netlify; folder=""; kept=""; section="$2"
        while [[ $# -gt 0 ]]; do
          case "$1" in
            --target) dest="$2"; shift ;;
            --to-folder) dest=local_folder; folder="$2"; shift ;;
            --keep-replaced-in) kept="$2"; shift ;;
          esac
          shift
        done
        [[ "$dest" == "local_folder" ]] || exit 3
        folder="${folder%/}/section$section"
        mkdir -p "$kept/lessons"
        mv "$folder/index.html" "$kept/index.html"
        mv "$folder/lessons/one.html" "$kept/lessons/one.html"
        mv "$folder/lessons/gone.html" "$kept/lessons/gone.html"
        echo "new home" > "$folder/index.html"
        echo "new lesson" > "$folder/lessons/one.html"
        echo "new page" > "$folder/new.html"
        mkdir -p "$folder/extra/deep"
        echo "deep page" > "$folder/extra/deep/page.html"
        mkdir -p "\(fragmentFolder.path)"
        echo '{"pages":["index"]}' > "\(fragmentFolder.path)/20261217T010000Z-local_folder.json"
        echo "PLANTOIR_DEPLOY_REPLACED: {\\"destination\\":\\"local_folder\\",\\"before\\":null,\\"after\\":null,\\"kept\\":\\"$kept\\",\\"added\\":[\\"new.html\\",\\"extra/deep/page.html\\",\\"extra/deep\\",\\"extra\\"]}"
        exit 0
        """
        try script.write(to: root.appendingPathComponent("deploy.sh"), atomically: true, encoding: .utf8)
        try "#!/bin/bash\nexit 0\n".write(to: root.appendingPathComponent("preview.sh"), atomically: true, encoding: .utf8)
    }

    func course() throws -> Course {
        let configuration: CourseConfiguration = try CourseConfiguration(
            contentsOf: courseURL.appendingPathComponent("course_config.json")
        )
        return Course(code: "ICS3U", directoryURL: courseURL, configuration: configuration)
    }

    func deploy() async throws {
        let runner: MultiDestinationDeployRunner = MultiDestinationDeployRunner()
        await runner.run(
            course: try course(),
            sectionNumber: 1,
            destinations: [folder],
            cloudflareAccountID: "acct",
            workingDirectory: root,
            buildReason: nil,
            maker: UndoStepMaker.sheet(UndoDeployOffer.deployActionKey)
        )
    }

    func journal() throws -> UndoJournal {
        return try XCTUnwrap(UndoJournalLocation.existingJournal(forWorkingFolderAt: root), "the deploy made a list")
    }

    func head() throws -> UndoStepRecord? {
        return try journal().read().offer(now: Date()).head
    }

    func redoCandidate() throws -> UndoStepRecord? {
        return try journal().read().offer(now: Date()).redoCandidate
    }

    /// The step's one `folderDeploy` op.
    func folderOp() throws -> UndoOp {
        let step: UndoStep = try XCTUnwrap(try head()?.step ?? redoCandidate()?.step ?? folderOpStep())
        var found: UndoOp?
        for op in step.ops where op.knownKind == .folderDeploy {
            found = op
        }
        return try XCTUnwrap(found)
    }

    /// Every regular file under `folder`, by its path inside it, with its
    /// bytes.
    func files(under folder: URL) -> [String: Data] {
        var result: [String: Data] = [:]
        let base: String = folder.resolvingSymlinksInPath().path + "/"
        guard let walker = FileManager.default.enumerator(at: folder, includingPropertiesForKeys: [.isRegularFileKey]) else {
            return result
        }
        for case let url as URL in walker {
            let values: URLResourceValues? = try? url.resourceValues(forKeys: [.isRegularFileKey])
            if values?.isRegularFile != true {
                continue
            }
            let path: String = url.resolvingSymlinksInPath().path
            if path.hasPrefix(base), let data = try? Data(contentsOf: url) {
                result[String(path.dropFirst(base.count))] = data
            }
        }
        return result
    }

    func exists(_ path: String) -> Bool {
        return FileManager.default.fileExists(atPath: siteFolder.appendingPathComponent(path).path)
    }

    /// Chooses Edit ▸ Undo (or Redo) through the menu's own model, with
    /// `mover` moving a folder deploy's files.
    func choose(_ direction: UndoDirection, with mover: UndoFolderMover = UndoFolderMover.standard) async throws {
        let list: UndoJournal = UndoJournal(folderURL: try journal().folderURL, folderMover: mover)
        let workingFolder: URL = root
        let places: UndoMovePlaces = UndoMovePlaces(website: host)
        let state: UndoMenuState = UndoMenuState(
            journal: list,
            frontWindow: { UndoMenuFront(workingFolderPath: UndoMenuFront.canonicalFolderPath(of: workingFolder), courseCode: "ICS3U") },
            holdsInThisCopy: { UndoHoldsInThisCopy.nothing },
            resolveRoot: { _ in workingFolder }
        )
        await state.refresh()
        let model: EditUndoCommandsModel = EditUndoCommandsModel(
            menuState: state,
            focus: { EditUndoFocus.nothing },
            move: { (direction: UndoDirection, named: UndoJudgedStep, journal: UndoJournal) async -> UndoOutcome in
                return await UndoLeaseTaking.move(
                    direction, in: journal, named: named, resolveRoot: { _ in workingFolder }, places: places
                )
            },
            typing: { (_: UndoDirection) in },
            showCourse: { (_: String?, _: String?, _: WorkspaceModel?) in },
            say: { (sentence: String) in
                self.said.append(sentence)
            },
            sayTitled: { (title: String, message: String) in
                self.said.append(title)
                self.said.append(message)
            },
            showSection: { (_: String, _: Int, _: String?, _: WorkspaceModel?) in }
        )
        await model.choose(direction)
    }

    // MARK: - Tests

    /// The stand-in deploy left the destination as a real one would, and
    /// recorded one folderDeploy op naming it.
    func testTheDeployIsRecordedAsOneFolderOp() async throws {
        try await deploy()
        let op: UndoOp = try folderOp()
        XCTAssertTrue(UndoDeployStep.folderShapeIsKnown(op), "\(op)")
        XCTAssertEqual(op.added ?? [], ["new.html", "extra/deep/page.html", "extra/deep", "extra"])
        XCTAssertEqual(op.keptFiles?.count, 3)
        XCTAssertTrue(exists("extra/deep/page.html"))
    }

    /// (1) Undo takes the added files and folders away and puts back every
    /// replaced and removed file, byte for byte; no alert; the step is on
    /// the Redo side.
    func testUndoPutsTheFolderBackAsItWas() async throws {
        try await deploy()
        try await choose(.backward)
        XCTAssertEqual(said, [], "a folder Undo that goes in says nothing")
        XCTAssertEqual(files(under: siteFolder), siteBefore, "the destination is exactly as before the deploy")
        XCTAssertFalse(exists("extra"), "the folders the deploy added are gone")
        XCTAssertTrue(exists("lessons"), "a folder that was there before stays")
        XCTAssertNil(try head(), "the step left the Undo side")
        XCTAssertNotNil(try redoCandidate(), "Redo Deploy is offered")
    }

    /// (2) Redo puts the deploy's own files back, byte for byte, and the
    /// replaced ones are set aside again.
    func testRedoPutsTheDeploysFilesBack() async throws {
        try await deploy()
        let deployed: [String: Data] = files(under: siteFolder)
        try await choose(.backward)
        try await choose(.forward)
        XCTAssertEqual(said, [])
        XCTAssertEqual(files(under: siteFolder), deployed, "the destination is exactly as the deploy left it")
        XCTAssertNotNil(try head(), "Undo Deploy is offered again")
        try await choose(.backward)
        XCTAssertEqual(files(under: siteFolder), siteBefore, "and a second Undo puts it back again")
    }

    /// What the menu would answer for Undo of the newest step now.
    func undoJudged() throws -> UndoMenuReading.Judged {
        let step: UndoStep = try XCTUnwrap(try head()?.step)
        let workingFolder: URL = root
        return UndoMenuReading.judge(
            step, direction: .backward, journal: try journal(),
            resolveRoot: { _ in workingFolder }, places: UndoMovePlaces(website: host)
        )
    }

    /// (3) A file the deploy added, changed since: Plantoir knows before
    /// it is chosen, so Undo Deploy is greyed (`grey-out-before-refusing`,
    /// as any step changed since is); chosen in the moment after the
    /// reading, the first alert, nothing moved, the list cleared.
    func testAnAddedFileChangedSinceIsRefusedWithTheFirstAlert() async throws {
        try await deploy()
        try Data("changed by hand\n".utf8).write(to: siteFolder.appendingPathComponent("new.html"))
        let siteNow: [String: Data] = files(under: siteFolder)
        XCTAssertEqual(try undoJudged(), .changedSince, "greyed: Plantoir knows beforehand")
        let workingFolder: URL = root
        let outcome: UndoOutcome = try journal().undoNewest(
            resolveRoot: { _ in workingFolder }, places: UndoMovePlaces(website: host)
        )
        guard case .refused(let refusal, let clearedTheList) = outcome, case .changedSince = refusal else {
            XCTFail("chosen anyway it is refused as changed since: \(outcome)")
            return
        }
        XCTAssertTrue(clearedTheList, "the list is cleared")
        XCTAssertNil(try head())
        XCTAssertEqual(files(under: siteFolder), siteNow, "nothing in the destination moved")
    }

    /// The same for a file the deploy replaced, changed since: greyed.
    func testAReplacedFileChangedSinceIsRefusedWithTheFirstAlert() async throws {
        try await deploy()
        try Data("changed by hand\n".utf8).write(to: siteFolder.appendingPathComponent("lessons/one.html"))
        let siteNow: [String: Data] = files(under: siteFolder)
        XCTAssertEqual(try undoJudged(), .changedSince, "greyed: Plantoir knows beforehand")
        try await choose(.backward)
        XCTAssertEqual(said, [], "a greyed Undo does nothing")
        XCTAssertEqual(files(under: siteFolder), siteNow, "nothing in the destination moved")
    }

    /// A destination that cannot be found (its disk not connected) is
    /// never judged changed: nothing moves and the list is kept (ruling 10:
    /// an unreachable place).
    func testADestinationNotThereKeepsTheList() async throws {
        try await deploy()
        let away: URL = siteFolder.deletingLastPathComponent()
            .appendingPathComponent(siteFolder.lastPathComponent + "-unplugged")
        try FileManager.default.moveItem(at: siteFolder, to: away)
        defer {
            try? FileManager.default.moveItem(at: away, to: siteFolder)
        }
        let journalBefore: UndoJournal = try journal()
        let plan: UndoPlan = UndoCheck.plan(
            [try folderOp()], direction: .backward, root: root, journal: journalBefore
        )
        guard case .refused(let refusal) = plan, case .cannotTellNow = refusal else {
            XCTFail("an unreachable destination is cannotTellNow, never changed since: \(plan)")
            return
        }
        try await choose(.backward)
        XCTAssertNotNil(try head(), "the list is kept")
        XCTAssertFalse(FileManager.default.fileExists(atPath: siteFolder.path), "nothing was made where the disk was")
    }

    /// (8) The held place is pruned when the step leaves the list.
    func testTheHeldPlaceIsPrunedWithTheStep() async throws {
        try await deploy()
        let keptIn: String = try XCTUnwrap(try folderOp().keptIn)
        try await choose(.backward)
        let step: UndoStep = try XCTUnwrap(try redoCandidate()?.step)
        XCTAssertTrue(FileManager.default.fileExists(atPath: root.path + "/" + keptIn + "/new.html"),
                      "after Undo the held place holds the deploy's files for Redo")
        UndoHeldByZip.releaseZipsInTheHeldPlace(of: step, root: root)
        XCTAssertFalse(FileManager.default.fileExists(atPath: root.path + "/" + keptIn))
    }

    /// #899 Mac A review, H2 (Round 33 number 1: "Undo Deploy to a folder
    /// with a file that could not be written uses the first"): a folder
    /// inside the destination that cannot be written stops the move at a
    /// file inside it; the refusal names the deploy's folder by its own
    /// name, the step stays on the list, and the trail names the file.
    /// MUST FAIL with nothing said (the refusal carrying the file's path
    /// inside the folder, which is never named).
    func testAFolderThatCannotBeWrittenNamesTheDeploysFolder() async throws {
        try await deploy()
        let lessons: URL = siteFolder.appendingPathComponent("lessons", isDirectory: true)
        try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: lessons.path)
        defer {
            try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: lessons.path)
        }
        try await choose(.backward)
        let name: String = siteFolder.lastPathComponent
        XCTAssertEqual(said.count, 2, "one alert: \(said)")
        XCTAssertEqual(said.first ?? "", "Plantoir could not undo Deploy, because “\(name)” could not be changed.")
        XCTAssertEqual(said.last ?? "", "Wait a moment, then choose Edit > Undo again.")
        XCTAssertNotNil(try head(), "the step is still on the list")
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertTrue(trail.contains("in a folder deploy's folder"), trail)
    }
}

/// Counts calls, safely from any thread.
final class CallCount: Sendable {

    // MARK: - Stored properties

    let count: Mutex<Int> = Mutex(0)

    // MARK: - Functions

    /// The number of this call, from 1.
    func next() -> Int {
        return count.withLock { (calls: inout Int) -> Int in
            calls += 1
            return calls
        }
    }
}
