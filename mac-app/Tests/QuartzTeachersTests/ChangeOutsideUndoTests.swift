import XCTest
@testable import QuartzTeachers

/// A change of a whole course made outside Undo is whole or absent, even
/// when Plantoir is killed at any moment of it (#1070, piece K;
/// `file-formats.json` → `undoJournal.directory`; ruling 231). It is never
/// on Edit > Undo or Redo and never touches the folder's own list, and no
/// other change to the course runs beside it.
///
/// Proven with a made-up change of three pages and a setting, in
/// `ChangeOutsideUndo.make`'s own place under the suite's throwaway home. A
/// death is the built recovery's own: a kill point stops the work with
/// nothing tidied, and the list names a process that is gone
/// (`UndoContractReplay.goneProcess`), so every settling below runs the
/// app's own question about whether that process is alive.
@MainActor
final class ChangeOutsideUndoTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = URL(fileURLWithPath: NSTemporaryDirectory())

    var previousTrail: ProblemReportStore = ActivityTrail.store

    var previews: [PreviewLeases.Lease] = []

    static let pages: [String] = ["Concepts/Loops.md", "Tasks/Testing.md", "section1/All Classes/index.md"]

    static let settings: String = "course_config.json"

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        CourseActivity.reset()
        UndoLaunchRecovery.forgetForATest()
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("change-outside-undo-\(UUID().uuidString)", isDirectory: true)
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathExtension("trail"))
        for course in ["TST1O", "TST2O"] {
            try buildCourse(course)
        }
        _ = try FolderIdentityFile.identifier(forWorkingFolder: root)
    }

    override func tearDown() async throws {
        UndoKillPoints.hook = nil
        UndoKillPoints.fileInUseAtSwap = nil
        UndoKillPoints.putBackFailsAt = nil
        OutsideUndoLists.processSeam.value = nil
        letGo()
        UndoLaunchRecovery.forgetForATest()
        ActivityTrail.store = previousTrail
        if let id = FolderIdentityFile.existingIdentifier(forWorkingFolder: root) {
            try? FileManager.default.removeItem(at: OutsideUndoLists.folderURL(forWorkingFolderID: id))
            try? FileManager.default.removeItem(at: UndoJournalLocation.folderURL(forWorkingFolderID: id))
        }
        try? FileManager.default.removeItem(at: root.appendingPathExtension("trail"))
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - Helpers

    func courseURL(_ course: String) -> URL {
        return root.appendingPathComponent("courses/" + course, isDirectory: true)
    }

    func buildCourse(_ course: String) throws {
        for page in ChangeOutsideUndoTests.pages {
            let url: URL = courseURL(course).appendingPathComponent(page)
            try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
            try Data("\(course) \(page), as it was.\n".utf8).write(to: url)
        }
        let configuration: [String: Any] = [
            "course_code": course, "course_name": "A course", "section_numbers": [1], "num_sections": 1,
            "per_section_folders": ["All Classes"], "shared_folders": ["Concepts", "Tasks"], "per_section_files": [],
            "form": "one",
        ]
        let data: Data = try JSONSerialization.data(withJSONObject: configuration, options: [.prettyPrinted, .sortedKeys])
        try data.write(to: courseURL(course).appendingPathComponent(ChangeOutsideUndoTests.settings))
    }

    /// Every file of the change, by name, as the disk holds it.
    func files(of course: String) -> [String: String] {
        var found: [String: String] = [:]
        for name in ChangeOutsideUndoTests.pages + [ChangeOutsideUndoTests.settings] {
            found[name] = try? String(contentsOf: courseURL(course).appendingPathComponent(name), encoding: .utf8)
        }
        return found
    }

    func isWhole(_ course: String) -> Bool {
        for (name, text) in files(of: course) {
            let isNew: Bool = name == ChangeOutsideUndoTests.settings
                ? text.contains("\"form\" : \"two\"") : text.contains("as it is now.")
            if !isNew {
                return false
            }
        }
        return files(of: course).count == ChangeOutsideUndoTests.pages.count + 1
    }

    /// The hidden files a change stages or keeps beside its pages.
    func hiddenFiles(of course: String) -> [String] {
        var hidden: [String] = []
        guard let walker = FileManager.default.enumerator(atPath: courseURL(course).path) else {
            return hidden
        }
        while let path = walker.nextObject() as? String {
            if path.contains(".plantoir-undo-") {
                hidden.append(path)
            }
        }
        return hidden
    }

    /// The made-up change: three pages and a setting.
    func plan(_ course: String, into step: JournaledStep) throws {
        for page in ChangeOutsideUndoTests.pages {
            let url: URL = courseURL(course).appendingPathComponent(page)
            let read: Data = try Data(contentsOf: url)
            step.write(Data("\(course) \(page), as it is now.\n".utf8), to: url, plannedFrom: read)
        }
        let settingsURL: URL = courseURL(course).appendingPathComponent(ChangeOutsideUndoTests.settings)
        let configuration: CourseConfiguration = try CourseConfiguration(contentsOf: settingsURL)
        _ = try configuration.planRecordOnDisk({ (values: [String: Any]) -> [String: Any] in
            var changed: [String: Any] = values
            changed["form"] = "two"
            return changed
        }, at: settingsURL, into: step)
    }

    func change(_ course: String, meanwhile: (() async throws -> Void)? = nil) async throws {
        try await ChangeOutsideUndo.make(
            courseCode: course, courseDirectory: courseURL(course), workingFolder: root, action: "changeTheForm"
        ) { (step: JournaledStep) in
            try self.plan(course, into: step)
            try await meanwhile?()
        }
    }

    /// The change killed at `point`, by a process that is then gone, or by
    /// `process`.
    func kill(_ course: String, at point: UndoKillPoint, process: UndoProcess = UndoContractReplay.goneProcess) async throws {
        OutsideUndoLists.processSeam.value = process
        UndoKillPoints.hook = { (reached: UndoKillPoint) -> Bool in
            return reached == point
        }
        defer {
            OutsideUndoLists.processSeam.value = nil
            UndoKillPoints.hook = nil
        }
        do {
            try await change(course)
            XCTAssertEqual(point, .beforeAnOutsideUndoListGoes, "the kill was never reached")
        } catch JournaledStepError.stoppedByATest {
            XCTAssertNotEqual(point, .beforeAnOutsideUndoListGoes)
        }
    }

    func workingFolderID() throws -> String {
        return try XCTUnwrap(FolderIdentityFile.existingIdentifier(forWorkingFolder: root))
    }

    /// The changes' folders of this working folder on the disk now.
    func changesLeft() throws -> [UndoJournal] {
        return OutsideUndoLists.lists(forWorkingFolderID: try workingFolderID())
    }

    /// What a launch does with this folder's changes.
    func launch() async throws {
        UndoLaunchRecovery.forgetForATest()
        await UndoLaunchRecovery.start(
            journals: [], outsideUndo: try changesLeft(), resolveRoot: { (folder: UndoWorkingFolder) -> URL? in
                return UndoReach.root(for: folder)
            }
        ).value
    }

    /// Every file of the folder's own Undo list, to the byte.
    func bytesOfTheFoldersList() throws -> [String: Data] {
        let list: URL = UndoJournalLocation.folderURL(forWorkingFolderID: try workingFolderID())
        var found: [String: Data] = [:]
        guard let walker = FileManager.default.enumerator(atPath: list.path) else {
            return found
        }
        while let path = walker.nextObject() as? String {
            if let data = try? Data(contentsOf: list.appendingPathComponent(path)) {
                found[path] = data
            }
        }
        return found
    }

    /// An ordinary step of a course on the folder's own list.
    func makeAnOrdinaryStep(_ course: String, _ text: String) throws {
        let step: JournaledStep = JournaledStep(
            courseCode: course, courseDirectory: courseURL(course), section: nil,
            maker: UndoStepMaker.sheet("editPage"), holds: "course"
        )
        step.write(text, to: courseURL(course).appendingPathComponent("Concepts/Other.md"))
        try step.make()
    }

    func letGo() {
        for lease in previews {
            PreviewLeases.release(lease)
        }
        previews = []
        CourseActivity.reset()
    }

    /// The program that started this test, alive for as long as it runs.
    func aLiveProcess() -> UndoProcess {
        let pid: Int32 = getppid()
        if case .found(let name, _, let started) = ProcessLiveness.askTheProcessTable(pid: pid) {
            return UndoProcess(host: "", pid: pid, name: name, started: started)
        }
        return UndoProcess(host: "", pid: pid, name: "", started: "")
    }

    func leaseURL(kind: String) -> URL {
        let directory: URL = WorkLeaseFiles.activityDirectory(coursesDirectory: root.appendingPathComponent("courses", isDirectory: true))
        return directory.appendingPathComponent(WorkLeaseFiles.fileName(courseCode: "TST1O", kind: kind, pid: getppid()))
    }

    func writeALeaseOfAnotherProgram(kind: String) throws {
        let owner: UndoProcess = aLiveProcess()
        let url: URL = leaseURL(kind: kind)
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        let moment: String = ProcessLiveness.leaseMomentText(Date(timeIntervalSinceNow: -60))
        try Data("\(owner.pid)\n\(owner.name)\n\(moment)\n\(owner.started)\n".utf8).write(to: url)
    }

    // MARK: - Tests: made

    /// The change is made whole and its folder goes with it.
    func testAChangeIsMadeWholeAndLeavesNoList() async throws {
        try await change("TST1O")
        XCTAssertTrue(isWhole("TST1O"), "\(files(of: "TST1O"))")
        XCTAssertEqual(try changesLeft().count, 0, "the change left its list")
        XCTAssertEqual(hiddenFiles(of: "TST1O"), [])
    }

    /// While it is made its list is where the contract says, a UUID in lower
    /// case under the folder's id, beside `folders/` and not in it.
    func testTheListIsWhereTheContractSays() async throws {
        var seen: [String] = []
        OutsideUndoLists.processSeam.value = nil
        UndoKillPoints.hook = nil
        try await kill("TST1O", at: .afterBegin)
        for list in try changesLeft() {
            seen.append(list.folderURL.path)
        }
        XCTAssertEqual(seen.count, 1)
        let path: String = try XCTUnwrap(seen.first)
        let changeID: String = (path as NSString).lastPathComponent
        XCTAssertNotNil(UUID(uuidString: changeID))
        XCTAssertEqual(changeID, changeID.lowercased())
        XCTAssertTrue(path.hasSuffix("/undo/outside-undo/\(try workingFolderID().lowercased())/\(changeID)"), path)
        for list in UndoJournalLocation.everyList() {
            XCTAssertFalse(list.folderURL.path.contains("outside-undo"), "the folders' lists include a change outside Undo")
        }
        let formats: [String: Any] = try UndoContractReplay.contract("file-formats.json")
        let journal: [String: Any] = try XCTUnwrap(formats["undoJournal"] as? [String: Any])
        let place: String = "undo/outside-undo/<folder id>/<change id>/"
        XCTAssertTrue(try XCTUnwrap(journal["directory"] as? String).contains(place))
        let files: [String: Any] = try XCTUnwrap(journal["files"] as? [String: Any])
        XCTAssertTrue(try XCTUnwrap(files[".lock"] as? String).contains(place))
    }

    // MARK: - Tests: 1, killed at each kill point, then launched

    func testKilledAtEachPointThenLaunchedItIsWholeOrAbsent() async throws {
        var points: [(point: UndoKillPoint, isWhole: Bool)] = [(.afterBegin, false)]
        for index in 0...3 {
            points.append((.beforeSwap(index), false))
        }
        points.append((.afterTheLastSwap, true))
        points.append((.beforeApplied, true))
        points.append((.beforeAnOutsideUndoListGoes, true))
        for (point, endsWhole) in points {
            try buildCourse("TST1O")
            let before: [String: String] = files(of: "TST1O")
            try await kill("TST1O", at: point)
            XCTAssertEqual(try changesLeft().count, 1, "\(point): nothing was left for the launch to find")

            try await launch()

            if endsWhole {
                XCTAssertTrue(isWhole("TST1O"), "\(point): not whole: \(files(of: "TST1O"))")
            } else {
                XCTAssertEqual(files(of: "TST1O"), before, "\(point): not absent")
            }
            XCTAssertEqual(try changesLeft().count, 0, "\(point): the folder is still there")
            XCTAssertEqual(hiddenFiles(of: "TST1O"), [], "\(point): files left beside the pages")
        }
    }

    // MARK: - Tests: 2, the folder away at launch, then opened

    func testWithTheFolderAwayAtLaunchOpeningItSettlesADeadProcesssChange() async throws {
        let before: [String: String] = files(of: "TST1O")
        try await kill("TST1O", at: .beforeSwap(2))
        XCTAssertNotEqual(files(of: "TST1O"), before, "nothing was swapped, so this proves nothing")
        let away: URL = root.appendingPathExtension("away")
        let left: [UndoJournal] = try changesLeft()
        try FileManager.default.moveItem(at: root, to: away)
        await UndoLaunchRecovery.start(journals: [], outsideUndo: left, resolveRoot: { (folder: UndoWorkingFolder) -> URL? in
            return UndoReach.root(for: folder)
        }).value
        try FileManager.default.moveItem(at: away, to: root)
        XCTAssertEqual(try changesLeft().count, 1, "the launch took away what it could not settle")
        XCTAssertNotEqual(files(of: "TST1O"), before)

        XCTAssertNil(
            UndoLaunchRecovery.recoveryAReadingWaitsFor(workingFolderAt: root, opening: false),
            "an ordinary reading again settles nothing"
        )
        let settledBefore: Int = UndoLaunchRecovery.settledSoFar
        let recovery: Task<Void, Never> = try XCTUnwrap(
            UndoLaunchRecovery.recoveryAReadingWaitsFor(workingFolderAt: root, opening: true)
        )
        await recovery.value

        XCTAssertEqual(files(of: "TST1O"), before)
        XCTAssertEqual(try changesLeft().count, 0)
        XCTAssertEqual(UndoLaunchRecovery.settledSoFar, settledBefore + 1, "the window would not read the folder again")
    }

    // MARK: - Tests: 3, two courses of one folder

    func testTwoCoursesAtOnceTheFirstEndingLeavesTheSecondsWayBack() async throws {
        let secondBefore: [String: String] = files(of: "TST2O")
        try await change("TST1O", meanwhile: {
            try await self.kill("TST2O", at: .beforeSwap(2))
        })
        XCTAssertTrue(isWhole("TST1O"))
        XCTAssertNotEqual(files(of: "TST2O"), secondBefore)
        XCTAssertEqual(try changesLeft().count, 1, "the first took the second's list with it, or left its own")

        try await launch()

        XCTAssertEqual(files(of: "TST2O"), secondBefore)
        XCTAssertTrue(isWhole("TST1O"))
        XCTAssertEqual(try changesLeft().count, 0)
    }

    // MARK: - Tests: 4, killed after "made"

    func testKilledAfterItWasMadeThePagesStayAndALiveProcesssFolderIsLeft() async throws {
        try await kill("TST1O", at: .beforeAnOutsideUndoListGoes, process: aLiveProcess())
        try await launch()
        XCTAssertTrue(isWhole("TST1O"))
        XCTAssertEqual(try changesLeft().count, 1, "a live process's folder was taken from it")

        try await kill("TST2O", at: .beforeAnOutsideUndoListGoes)
        XCTAssertEqual(try changesLeft().count, 2)
        try await launch()
        XCTAssertTrue(isWhole("TST2O"))
        XCTAssertEqual(try changesLeft().count, 1, "the dead process's folder stays")
    }

    /// A live process's change part way is its own to finish: no launch, no
    /// opening and no other change of the course touches it.
    func testALiveProcesssChangeIsLeftToIt() async throws {
        try await kill("TST1O", at: .beforeSwap(2), process: aLiveProcess())
        let partWay: [String: String] = files(of: "TST1O")
        try await launch()
        await UndoLaunchRecovery.recoveryAReadingWaitsFor(workingFolderAt: root, opening: true)?.value
        XCTAssertEqual(files(of: "TST1O"), partWay)
        XCTAssertEqual(try changesLeft().count, 1)
        await assertRefused("a live process's change of the course")
        XCTAssertEqual(files(of: "TST1O"), partWay)
        try await change("TST2O")
        XCTAssertTrue(isWhole("TST2O"), "another course waits for it")
    }

    // MARK: - Tests: 5, a page edited by hand meanwhile

    func testAPageEditedByHandIsLeftAndTheRestArePutBack() async throws {
        var expected: [String: String] = files(of: "TST1O")
        try await kill("TST1O", at: .beforeSwap(3))
        let page: String = ChangeOutsideUndoTests.pages[0]
        try Data("My own words.\n".utf8).write(to: courseURL("TST1O").appendingPathComponent(page))
        expected[page] = "My own words.\n"

        try await launch()

        XCTAssertEqual(files(of: "TST1O"), expected)
        XCTAssertEqual(try changesLeft().count, 0)
    }

    // MARK: - Tests: 6, the folder's own list

    func testTheFoldersOwnListIsNeverTouched() async throws {
        try makeAnOrdinaryStep("TST1O", "One.\n")
        try makeAnOrdinaryStep("TST1O", "Two.\n")
        let folder: URL = root
        let list: UndoJournal = try XCTUnwrap(UndoJournalLocation.existingJournal(forWorkingFolderAt: root))
        guard case .undone = list.undoNewest(resolveRoot: { _ in folder }, places: UndoMemoryPlaces()) else {
            return XCTFail("there is no Redo to keep")
        }
        let before: [String: Data] = try bytesOfTheFoldersList()
        XCTAssertFalse(before.isEmpty)

        // Made.
        try await change("TST1O")
        XCTAssertEqual(try bytesOfTheFoldersList(), before, "a change touched the folder's list")
        // Refused at the door: a page changed since it was read.
        try buildCourse("TST1O")
        let page: URL = courseURL("TST1O").appendingPathComponent(ChangeOutsideUndoTests.pages[1])
        do {
            try await change("TST1O", meanwhile: { try Data("Changed.\n".utf8).write(to: page) })
            XCTFail("the change went over another program's")
        } catch JournaledStepError.refused {
        }
        XCTAssertEqual(try bytesOfTheFoldersList(), before, "a refusal touched the folder's list")
        // Recovered.
        try await kill("TST1O", at: .beforeSwap(2))
        try await launch()
        XCTAssertEqual(try bytesOfTheFoldersList(), before, "a recovery touched the folder's list")
        guard case .redone = list.redoNewest(resolveRoot: { _ in folder }, places: UndoMemoryPlaces()) else {
            return XCTFail("Redo went")
        }
    }

    /// A page another program changed after it was read stops the change, and
    /// one that cannot be swapped in puts the others back, its folder gone.
    func testAPageThatStopsItLeavesNothingChanged() async throws {
        let before: [String: String] = files(of: "TST1O")
        UndoKillPoints.fileInUseAtSwap = { (index: Int) -> Bool in
            return index == 2
        }
        do {
            try await change("TST1O")
            XCTFail("the change was made over a page in use")
        } catch JournaledStepError.refused {
        }
        XCTAssertEqual(files(of: "TST1O"), before)
        XCTAssertEqual(try changesLeft().count, 0)
        XCTAssertFalse(CourseActivity.courseIsChangingOutsideUndo(folderPath: root.path, courseCode: "TST1O"))

        // And when putting one back fails too, it is put back at once from
        // the list.
        UndoKillPoints.putBackFailsAt = { (index: Int) -> Bool in
            return index == 0
        }
        do {
            try await change("TST1O")
            XCTFail("the change was made over a page in use")
        } catch JournaledStepError.refused {
        } catch JournaledStepError.leftPartWay {
            UndoKillPoints.fileInUseAtSwap = nil
            UndoKillPoints.putBackFailsAt = nil
            XCTAssertEqual(try changesLeft().count, 1, "left part way with no way back")
            await UndoLaunchRecovery.recoveryAReadingWaitsFor(workingFolderAt: root, opening: true)?.value
        }
        XCTAssertEqual(files(of: "TST1O"), before)
        XCTAssertEqual(try changesLeft().count, 0)
    }

    // MARK: - Tests: 7, refused beside anything else

    /// Refused as another change, with no page read, nothing written, and
    /// the claim let go.
    func assertRefused(_ what: String, line: UInt = #line) async {
        let before: [String: String] = files(of: "TST1O")
        let heldBefore: Bool = CourseActivity.courseIsChangingOutsideUndo(folderPath: root.path, courseCode: "TST1O")
        var asked: Bool = false
        do {
            try await ChangeOutsideUndo.make(
                courseCode: "TST1O", courseDirectory: courseURL("TST1O"), workingFolder: root, action: "changeTheForm"
            ) { (step: JournaledStep) in
                asked = true
                try self.plan("TST1O", into: step)
            }
            XCTFail("\(what): the change went ahead", line: line)
        } catch {
            XCTAssertTrue(RefusedForAnotherChange.isAnotherChangeUnderWay(error), "\(what): \(error)", line: line)
        }
        XCTAssertFalse(asked, "\(what): a page was read", line: line)
        XCTAssertEqual(files(of: "TST1O"), before, what, line: line)
        XCTAssertEqual(
            CourseActivity.courseIsChangingOutsideUndo(folderPath: root.path, courseCode: "TST1O"), heldBefore,
            "\(what): the claim", line: line
        )
    }

    func testItIsRefusedBesideEachThingItAsksAbout() async throws {
        let folderPath: String = root.path
        let canonical: String = FolderIdentity.canonicalPath(folderPath)
        let holders: [(what: String, hold: @MainActor () throws -> Void)] = [
            ("a folder being renamed", { XCTAssertNotNil(CourseActivity.beginFolderRename(folderPath: folderPath, courseCode: "TST1O")) }),
            ("the course being renamed", { XCTAssertNotNil(CourseActivity.beginCourseRename(folderPath: folderPath, from: "TST1O", to: "TST3O")) }),
            ("the word for a unit", { XCTAssertNotNil(CourseActivity.beginUnitWordRename(folderPath: folderPath, courseCode: "TST1O")) }),
            ("a whole restore", { CourseActivity.beginRestore(folderPath: folderPath, courseCode: "TST1O") }),
            ("a preview", { self.previews.append(try PreviewLeases.lease(folderPath: folderPath, courseCode: "TST1O", sectionNumber: 1)) }),
            ("a deploy", { CourseActivity.beginPublish(folderPath: folderPath, courseCode: "TST1O", sectionNumber: 1) }),
            ("a backup copy", { CourseActivity.beginCopy(folderPath: folderPath, courseCode: "TST1O") }),
            ("a preview being built", { CourseActivity.beginPreviewBuild(folderPath: folderPath, courseCode: "TST1O", sectionNumber: 1) }),
            ("an Undo", { CourseActivity.beginUndoMove(UndoStepLease(folderPath: canonical, courseCode: "TST1O", section: 1)) }),
            ("a second change", { XCTAssertNotNil(CourseActivity.beginChangeOutsideUndo(folderPath: folderPath, courseCode: "TST1O")) }),
        ]
        for (what, hold) in holders {
            try hold()
            await assertRefused(what)
            letGo()
        }
        for kind in ["build", "publish", "preview", "copy"] {
            try writeALeaseOfAnotherProgram(kind: kind)
            await assertRefused("another program's \(kind)")
            try FileManager.default.removeItem(at: leaseURL(kind: kind))
        }
        // A step of the course in flight on the folder's own list.
        UndoKillPoints.hook = { (point: UndoKillPoint) -> Bool in
            return point == .afterBegin
        }
        XCTAssertThrowsError(try makeAnOrdinaryStep("TST1O", "In flight.\n"))
        UndoKillPoints.hook = nil
        await assertRefused("a step in flight")
        try await change("TST2O")
        XCTAssertTrue(isWhole("TST2O"), "another course's step refused this one")
    }

    /// A session of an assistant that is only open does not refuse.
    func testAnOpenAssistantsSessionDoesNotRefuse() async throws {
        try writeALeaseOfAnotherProgram(kind: WorkLeaseFiles.assistKind)
        try await change("TST1O")
        XCTAssertTrue(isWhole("TST1O"))
    }

    /// The course's next change settles what a dead process left first, then
    /// is made. With the pages out of reach it does not begin.
    func testTheNextChangeSettlesWhatADeadProcessLeftFirst() async throws {
        try await kill("TST1O", at: .beforeSwap(2))
        var pageAtThePlan: String? = nil
        try await ChangeOutsideUndo.make(
            courseCode: "TST1O", courseDirectory: courseURL("TST1O"), workingFolder: root, action: "changeTheForm"
        ) { (step: JournaledStep) in
            pageAtThePlan = self.files(of: "TST1O")[ChangeOutsideUndoTests.pages[0]]
            try self.plan("TST1O", into: step)
        }
        XCTAssertEqual(pageAtThePlan, "TST1O Concepts/Loops.md, as it was.\n", "planned from a course half changed")
        XCTAssertTrue(isWhole("TST1O"))
        XCTAssertEqual(try changesLeft().count, 0)
    }

    // MARK: - Tests: 8, while it runs

    func testWhileItRunsTheCourseIsHeldAndAnotherProgramSeesIt() async throws {
        let folderPath: String = root.path
        let courses: URL = root.appendingPathComponent("courses", isDirectory: true)
        let lease: UndoStepLease = UndoStepLease(
            folderPath: FolderIdentity.canonicalPath(folderPath), courseCode: "TST1O", section: nil
        )
        var waiterWentOn: Bool = false
        var waiter: Task<Void, Never>? = nil
        try await change("TST1O", meanwhile: {
            XCTAssertTrue(
                UndoLeaseCheck.isHeld(lease, inThisCopy: UndoHoldsInThisCopy.now()), "Undo is offered while it runs"
            )
            var kinds: [String] = []
            for holding in WorkLeaseFiles.heldElsewhere(courseCode: "TST1O", coursesDirectory: courses, ownPID: 0) {
                if holding.pid == getpid() && holding.holds(section: nil) {
                    kinds.append(holding.kind)
                }
            }
            XCTAssertEqual(kinds, [WorkLeaseFiles.buildKind], "what another program reads")
            XCTAssertTrue(CourseActivity.courseIsBeingUndone(folderPath: folderPath, courseCode: "TST1O"), "greyed as for an Undo")
            XCTAssertFalse(CourseActivity.courseIsBeingUndone(folderPath: folderPath, courseCode: "TST2O"))
            XCTAssertNil(CourseActivity.beginUnitWordRename(folderPath: folderPath, courseCode: "TST1O"))
            await self.assertRefused("a second change")
            waiter = Task { @MainActor in
                await CourseActivity.untilNoUndoMoveMeets(folderPath: folderPath, courseCode: "TST1O", section: 1)
                waiterWentOn = true
            }
            await Task.yield()
            XCTAssertFalse(waiterWentOn, "a preview went ahead beside it")
        })
        await waiter?.value
        XCTAssertTrue(waiterWentOn)
        XCTAssertFalse(UndoLeaseCheck.isHeld(lease, inThisCopy: UndoHoldsInThisCopy.now()))
        XCTAssertTrue(isWhole("TST1O"))
    }

    // MARK: - Tests: the folder itself

    /// A folder in which no change ever began is left for a day, then goes.
    func testAFolderWithNoChangeInItGoesAfterADay() async throws {
        let list: UndoJournal = try OutsideUndoLists.newList(forWorkingFolderAt: root)
        OutsideUndoLists.theChangeHasEnded(on: list, leavingItsList: true)
        try await launch()
        XCTAssertEqual(try changesLeft().count, 1, "a folder made a moment ago was taken away")
        let twoDaysAgo: Date = Date(timeIntervalSinceNow: -2 * 86_400)
        try FileManager.default.setAttributes([.modificationDate: twoDaysAgo], ofItemAtPath: list.folderURL.path)
        try await launch()
        XCTAssertEqual(try changesLeft().count, 0)
    }

    /// Whoever comes second finds the list gone and makes nothing again:
    /// arriving late, or granted the lock it waited for.
    func testWhoeverComesSecondMakesNothingAgain() async throws {
        try await kill("TST1O", at: .beforeSwap(2))
        let second: UndoJournal = try XCTUnwrap(changesLeft().first)
        let held: Int32 = open(second.lockFileURL.path, O_RDWR)
        XCTAssertEqual(flock(held, LOCK_EX | LOCK_NB), 0)
        UndoLock.aWaitBegins = {
            // The first removes the folder while the second waits.
            OutsideUndoLists.takeAway(second)
            close(held)
        }
        defer {
            UndoLock.aWaitBegins = nil
        }
        XCTAssertThrowsError(try second.withLock(waitingAtMost: 5) { _ in XCTFail("worked on a list that is gone") }) { error in
            XCTAssertEqual(error as? UndoJournalError, .theListIsGone)
        }
        UndoLock.aWaitBegins = nil
        XCTAssertThrowsError(try second.withLock { _ in }) { error in
            XCTAssertEqual(error as? UndoJournalError, .theListIsGone)
        }
        let settled: Int = await OutsideUndoLists.settle(second, resolveRoot: { (folder: UndoWorkingFolder) -> URL? in
            return UndoReach.root(for: folder)
        })
        XCTAssertEqual(settled, 0)
        XCTAssertFalse(FileManager.default.fileExists(atPath: second.folderURL.path))
    }

    /// A removal cut short, as one that fails part way leaves it: the folder
    /// is there and `.lock` has gone. It is not made again.
    func testAListWhoseLockHasGoneIsNotMadeAgain() async throws {
        try await kill("TST1O", at: .beforeAnOutsideUndoListGoes)
        let list: UndoJournal = try XCTUnwrap(changesLeft().first)
        try FileManager.default.removeItem(at: list.lockFileURL)
        XCTAssertThrowsError(try list.withLock { _ in }) { error in
            XCTAssertEqual(error as? UndoJournalError, .theListIsGone)
        }
        XCTAssertFalse(FileManager.default.fileExists(atPath: list.lockFileURL.path), "the lock was made again")
    }

    /// The app's own launch finds and settles what is on this computer.
    func testTheAppsLaunchSettlesTheChangesLeftOnThisComputer() async throws {
        let before: [String: String] = files(of: "TST1O")
        try await kill("TST1O", at: .beforeSwap(2))
        UndoLaunchRecovery.forgetForATest()
        UndoLaunchRecovery.startAtLaunch(isRunningTests: false)
        await UndoLaunchRecovery.untilItHasRun()
        XCTAssertTrue(UndoLaunchRecovery.hasRun)
        XCTAssertEqual(files(of: "TST1O"), before)
        XCTAssertEqual(try changesLeft().count, 0)
    }

    /// Killed again while it is being settled: the next launch settles it.
    func testKilledWhileSettlingItIsStillWholeOrAbsent() async throws {
        let points: [UndoKillPoint] = [.afterRecoveryTidied, .beforeSwap(0), .beforeSwap(1), .afterTheLastSwap]
        for point in points {
            try buildCourse("TST1O")
            let before: [String: String] = files(of: "TST1O")
            try await kill("TST1O", at: .beforeSwap(2))
            let reached: LockedValue<Bool> = LockedValue(false)
            UndoKillPoints.hook = { (met: UndoKillPoint) -> Bool in
                if met == point {
                    reached.value = true
                }
                return met == point
            }
            try await launch()
            UndoKillPoints.hook = nil
            XCTAssertTrue(reached.value, "\(point) was never reached")
            XCTAssertEqual(try changesLeft().count, 1, "\(point): the way back went with a settling cut short")

            try await launch()

            XCTAssertEqual(files(of: "TST1O"), before, "\(point): not absent")
            XCTAssertEqual(try changesLeft().count, 0, "\(point): the folder is still there")
            XCTAssertEqual(hiddenFiles(of: "TST1O"), [], "\(point)")
        }
    }

    /// The removal of the folder killed between any two of its parts: the
    /// pages stay as made, and the next launch takes the rest. With only the
    /// events gone it reads as a folder in which nothing began: after a day.
    func testARemovalCutShortIsFinishedByTheNextLaunch() async throws {
        var part: Int = 0
        var wasCutShort: Bool = true
        while wasCutShort && part < 10 {
            try buildCourse("TST1O")
            try await kill("TST1O", at: .beforeAnOutsideUndoListGoes)
            let list: UndoJournal = try XCTUnwrap(changesLeft().first)
            let cutHere: Int = part
            UndoKillPoints.hook = { (met: UndoKillPoint) -> Bool in
                return met == .whileAnOutsideUndoListGoes(cutHere)
            }
            try await launch()
            UndoKillPoints.hook = nil
            wasCutShort = try !changesLeft().isEmpty
            if wasCutShort {
                let segmentsLeft: [Int] = try list.segmentNumbers()
                if segmentsLeft.isEmpty {
                    let twoDaysAgo: Date = Date(timeIntervalSinceNow: -2 * 86_400)
                    for name in try UndoJournal.namesListed(in: list.folderURL) {
                        try FileManager.default.setAttributes(
                            [.modificationDate: twoDaysAgo], ofItemAtPath: list.folderURL.appendingPathComponent(name).path
                        )
                    }
                    try FileManager.default.setAttributes([.modificationDate: twoDaysAgo], ofItemAtPath: list.folderURL.path)
                }
                try await launch()
                part += 1
            }
            XCTAssertTrue(isWhole("TST1O"), "cut at part \(cutHere): \(files(of: "TST1O"))")
            XCTAssertEqual(try changesLeft().count, 0, "cut at part \(cutHere)")
        }
        XCTAssertGreaterThanOrEqual(part, 4, "content, the events, .lock and the folder are cut between")
        XCTAssertFalse(wasCutShort)
    }

    // MARK: - Tests: one that cannot be put back yet

    /// Its own answer, naming the page in the way, never "another change";
    /// and the next try, with the way clear, puts it back and is made.
    func testOneThatCannotBePutBackYetNamesThePageInTheWay() async throws {
        try await kill("TST1O", at: .beforeSwap(2))
        let partWay: [String: String] = files(of: "TST1O")
        UndoKillPoints.fileInUseAtSwap = { (index: Int) -> Bool in
            return index == 0
        }
        var asked: Bool = false
        do {
            try await ChangeOutsideUndo.make(
                courseCode: "TST1O", courseDirectory: courseURL("TST1O"), workingFolder: root, action: "changeTheForm"
            ) { (_: JournaledStep) in
                asked = true
            }
            XCTFail("it began on a course half changed")
        } catch {
            XCTAssertFalse(RefusedForAnotherChange.isAnotherChangeUnderWay(error), "nothing is still being made")
            guard case ChangeOutsideUndoProblem.couldNotBePutBack(let stoppedBy) = error else {
                return XCTFail("\(error)")
            }
            var isAFileOfTheChange: Bool = false
            for name in ChangeOutsideUndoTests.pages + [ChangeOutsideUndoTests.settings]
            where stoppedBy.path == courseURL("TST1O").appendingPathComponent(name).path {
                isAFileOfTheChange = true
            }
            XCTAssertTrue(isAFileOfTheChange, stoppedBy.path)
        }
        XCTAssertFalse(asked, "a page was read")
        XCTAssertEqual(files(of: "TST1O"), partWay)
        XCTAssertFalse(CourseActivity.courseIsChangingOutsideUndo(folderPath: root.path, courseCode: "TST1O"))

        UndoKillPoints.fileInUseAtSwap = nil
        try await change("TST1O")
        XCTAssertTrue(isWhole("TST1O"))
        XCTAssertEqual(try changesLeft().count, 0)
    }

    // MARK: - Tests: two working folders

    /// A second working folder opened while the first is being settled waits
    /// for its own settling, and is settled.
    func testASecondFolderOpenedMeanwhileIsSettledToo() async throws {
        let firstRoot: URL = root
        let before: [String: String] = files(of: "TST1O")
        try await kill("TST1O", at: .beforeSwap(2))
        let secondRoot: URL = root.appendingPathExtension("second")
        defer {
            root = firstRoot
            if let id = FolderIdentityFile.existingIdentifier(forWorkingFolder: secondRoot) {
                try? FileManager.default.removeItem(at: OutsideUndoLists.folderURL(forWorkingFolderID: id))
            }
            try? FileManager.default.removeItem(at: secondRoot)
        }
        root = secondRoot
        try buildCourse("TST1O")
        _ = try FolderIdentityFile.identifier(forWorkingFolder: secondRoot)
        try await kill("TST1O", at: .beforeSwap(2))

        // Nothing is awaited between the two, so the first is still running.
        let first: Task<Void, Never> = try XCTUnwrap(
            UndoLaunchRecovery.recoveryAReadingWaitsFor(workingFolderAt: firstRoot, opening: true)
        )
        let second: Task<Void, Never> = try XCTUnwrap(
            UndoLaunchRecovery.recoveryAReadingWaitsFor(workingFolderAt: secondRoot, opening: true)
        )
        XCTAssertNotNil(
            UndoLaunchRecovery.recoveryAReadingWaitsFor(workingFolderAt: firstRoot, opening: false),
            "another reading of the first no longer waits for it"
        )
        await first.value
        await second.value
        XCTAssertEqual(files(of: "TST1O"), before, "the second folder was left half changed")
        XCTAssertEqual(try changesLeft().count, 0)
        root = firstRoot
        XCTAssertEqual(files(of: "TST1O"), before)
        XCTAssertEqual(try changesLeft().count, 0)
    }

    // MARK: - Tests: what would archive or copy a course half changed

    func course(_ code: String) throws -> Course {
        let settings: URL = courseURL(code).appendingPathComponent(ChangeOutsideUndoTests.settings)
        return Course(code: code, directoryURL: courseURL(code), configuration: try CourseConfiguration(contentsOf: settings))
    }

    func testNoRemovalGoesAheadBesideIt() async throws {
        let courses: URL = root.appendingPathComponent("courses", isDirectory: true)
        let changing: Course = try course("TST1O")
        let other: Course = try course("TST2O")
        let before: [String: String] = files(of: "TST1O")
        let claim: CourseActivity.ChangeOutsideUndoClaim = try XCTUnwrap(
            CourseActivity.beginChangeOutsideUndo(folderPath: root.path, courseCode: "TST1O")
        )
        let whole: ScheduledDeployCleanup.RemovalResult = await ScheduledDeployCleanup.removeCourse(
            changing, coursesDirectoryURL: courses, runner: SilentLaunchControl()
        )
        XCTAssertFalse(whole.didRemove)
        XCTAssertEqual(whole.problem, RefusedForAnotherChange.said(
            RefusedForAnotherChange.removeCourse(course: changing.displayCode, listIsBusy: false)
        ))
        let section: ScheduledDeployCleanup.RemovalResult = await ScheduledDeployCleanup.removeSection(
            1, from: changing, coursesDirectoryURL: courses, runner: SilentLaunchControl()
        )
        XCTAssertFalse(section.didRemove)
        XCTAssertEqual(section.problem, RefusedForAnotherChange.said(
            RefusedForAnotherChange.removeSection(section: 1, course: changing.displayCode, listIsBusy: false)
        ))
        let group: ScheduledDeployCleanup.GroupRemovalResult = await ScheduledDeployCleanup.removeGroup(
            withID: "g-1", named: "From colleagues", courses: [other, changing],
            coursesDirectoryURL: courses, runner: SilentLaunchControl()
        )
        XCTAssertEqual(group.problem, RefusedForAnotherChange.said(
            RefusedForAnotherChange.removeGroup(group: "From colleagues", listIsBusy: false)
        ))
        XCTAssertEqual(files(of: "TST1O"), before)
        CourseActivity.endChangeOutsideUndo(claim)
    }

    /// Refused with the sentence for another change, nothing touched, and the
    /// trail's line is the contract's whole one, never the Unit word's.
    func testAWholeCourseRestoreBesideItIsRefusedAndTheTrailSaysWhy() async throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let live: [String: Data] = try WholeCourseFixture.snapshot(of: fixture.courseURL)
        let folderPath: String = try XCTUnwrap(workspace.workspaceURL).path
        let claim: CourseActivity.ChangeOutsideUndoClaim = try XCTUnwrap(
            CourseActivity.beginChangeOutsideUndo(folderPath: folderPath, courseCode: "ICS3U")
        )
        defer { CourseActivity.endChangeOutsideUndo(claim) }

        await workspace.restoreBackup(try WholeCourseRestoreDoorTests.backup(fixture))

        XCTAssertEqual(workspace.backupProblem, RefusedForAnotherChange.said(
            RefusedForAnotherChange.restoreCourse(course: "ICS3U", listIsBusy: false)
        ))
        XCTAssertEqual(try WholeCourseFixture.snapshot(of: fixture.courseURL), live)
        let trail: String = fixture.trailText()
        XCTAssertTrue(
            trail.contains(RefusedForAnotherChange.restoreCourseTrailLine(course: "ICS3U", listIsBusy: false)), trail
        )
        XCTAssertFalse(trail.contains("Unit word"), trail)
    }

    func testNoPageIsCopiedOutOfItOrIntoIt() throws {
        let changing: Course = try course("TST1O")
        let other: Course = try course("TST2O")
        let expected: String = RefusedForAnotherChange.said(
            RefusedForAnotherChange.copyPage(page: "Loops", course: changing.displayCode, listIsBusy: false)
        )
        let claim: CourseActivity.ChangeOutsideUndoClaim = try XCTUnwrap(
            CourseActivity.beginChangeOutsideUndo(folderPath: root.path, courseCode: "TST1O")
        )
        XCTAssertEqual(CopyPageSheet.whyAnotherChangeRefuses(
            page: "Loops", workspacePath: root.path, source: changing, destination: other
        ), expected)
        XCTAssertEqual(CopyPageSheet.whyAnotherChangeRefuses(
            page: "Loops", workspacePath: root.path, source: other, destination: changing
        ), expected)
        CourseActivity.endChangeOutsideUndo(claim)
        XCTAssertNil(CopyPageSheet.whyAnotherChangeRefuses(
            page: "Loops", workspacePath: root.path, source: other, destination: changing
        ))
    }
}
