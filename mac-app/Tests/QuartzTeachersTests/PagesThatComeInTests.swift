import XCTest
@testable import QuartzTeachers

/// #1070, ruling 234.1: a page that comes into a course takes the form that
/// course's Curriculum connections have, as ONE step that Undo takes back
/// whole and Redo makes again exactly.
///
/// The cases are `contracts/shared-rules.json` →
/// `curriculumRules.connectionForms.pagesThatComeIn`, put through the real
/// doors on real files: Copy a Page, Restore Section N from the menu and from
/// the assistant's window, and an archived section put back over the one that
/// is there and into its empty place.
@MainActor
final class PagesThatComeInTests: XCTestCase {

    // MARK: - Types

    /// The four doors one section comes back by.
    enum SectionDoor: String, CaseIterable {
        case menu
        case assistantsWindow
        case archivedOverTheOneThere
        case archivedInItsEmptyPlace

        var isFromABackup: Bool {
            return self == .menu || self == .assistantsWindow
        }

        /// The doors a contract's row names.
        static func doors(ofRow name: String) throws -> [SectionDoor] {
            switch name {
            case "oneSectionRestored":
                return [.menu, .assistantsWindow]
            case "archivedSectionPutBackOverTheOneThere":
                return [.archivedOverTheOneThere]
            case "archivedSectionPutBack":
                return [.archivedInItsEmptyPlace]
            default:
                throw UnknownDoor(name: name)
            }
        }
    }

    struct UnknownDoor: Error {
        let name: String
    }

    /// What a section comes back from.
    @MainActor
    enum Origin {
        case backup(BackupItem)
        case archive(ArchivedItem)

        var zipURL: URL {
            switch self {
            case .backup(let item):
                return item.fileURL
            case .archive(let item):
                return item.fileURL
            }
        }
    }

    // MARK: - Stored properties

    static let listed: String = "Words.\n\n## Curriculum connection\n\n![[D2.2]]\n"

    static let folded: String = "Words.\n\n> [!INFO]- Curriculum connection\n>\n> ![[D2.2]]\n"

    /// A file of Section 2's that is kept outside its folder.
    static let classDates: String = ".internal/timetable/section2.json"

    static let labPage: String = "section2/Labs/Lab Stations.md"

    var root: URL = FileManager.default.temporaryDirectory

    var listFolder: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore = ActivityTrail.store

    // MARK: - Computed properties

    var coursesURL: URL {
        return root.appendingPathComponent("courses", isDirectory: true)
    }

    var courseURL: URL {
        return coursesURL.appendingPathComponent("ICS3U", isDirectory: true)
    }

    var heldPlaceURL: URL {
        return root.appendingPathComponent(UndoHeldByZip.heldPlace, isDirectory: true)
    }

    // MARK: - Setting up

    override func setUp() async throws {
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("pages-that-come-in-\(UUID().uuidString)", isDirectory: true)
        for name in ["courses", "LaunchAgents", "scheduled"] {
            try FileManager.default.createDirectory(
                at: root.appendingPathComponent(name), withIntermediateDirectories: true
            )
        }
        useANewList()
        previousTrail = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent("trail"))
        BuildOutputLocation.buildsRootOverride = root.appendingPathComponent("builds")
        ScheduledDeploy.launchAgentsDirectoryOverride = root.appendingPathComponent("LaunchAgents")
        ScheduledDeploy.scheduledScriptsDirectoryOverride = root.appendingPathComponent("scheduled")
    }

    override func tearDown() async throws {
        UndoKillPoints.hook = nil
        CourseRestorer.whileStaged = nil
        ActivityTrail.store = previousTrail
        CourseActivity.reset()
        UndoJournalLocation.folderOverride = nil
        BuildOutputLocation.buildsRootOverride = nil
        ScheduledDeploy.launchAgentsDirectoryOverride = nil
        ScheduledDeploy.scheduledScriptsDirectoryOverride = nil
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: root)
    }

    func startAgain() async throws {
        try await tearDown()
        try await setUp()
    }

    /// An empty list, so the act under test is the only step on it.
    func useANewList() {
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("pages-that-come-in-list-\(UUID().uuidString)", isDirectory: true)
        UndoJournalLocation.folderOverride = listFolder
    }

    // MARK: - The contract

    func cases() throws -> [[String: Any]] {
        let block: [String: Any] = try WorkLeaseLivenessTests.sharedRules(
            ["curriculumRules", "connectionForms", "pagesThatComeIn"]
        )
        let rows: [[String: Any]] = try XCTUnwrap(block["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(rows.count, 10, "pagesThatComeIn.cases has shrunk")
        return rows
    }

    /// A row's pages by their places, as bytes; those it names in `notUTF8`
    /// in Latin 1.
    func pages(_ key: String, of row: [String: Any]) throws -> [String: Data] {
        let notUTF8: [String] = row["notUTF8"] as? [String] ?? []
        var result: [String: Data] = [:]
        for (place, text) in try XCTUnwrap(row[key] as? [String: String]) {
            if notUTF8.contains(place) {
                result[place] = try XCTUnwrap(text.data(using: .isoLatin1))
            } else {
                result[place] = Data(text.utf8)
            }
        }
        return result
    }

    // MARK: - The course

    func write(_ files: [String: Data], into folder: URL) throws {
        for (place, bytes) in files {
            let url: URL = folder.appendingPathComponent(place)
            try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
            try bytes.write(to: url)
        }
    }

    /// The section list is spelled as Plantoir spells one it has changed, so
    /// an Undo gives back the same bytes.
    func settings(form: String?, classFolders: [String], sections: [Int]) throws -> Data {
        var values: [String: Any] = [
            "course_code": "ICS3U", "course_name": "A Course", "num_sections": sections.count,
            "shared_folders": ["Concepts"], "per_section_folders": classFolders,
        ]
        if let form {
            values["curriculum_connections"] = form
        }
        let others: Data = try JSONSerialization.data(withJSONObject: values, options: [.prettyPrinted, .sortedKeys])
        let list: String = "{\n  \"section_numbers\" : " + (sections.count == 2 ? "[1, 2]" : "[1]") + ","
        return Data((list + String(decoding: others, as: UTF8.self).dropFirst()).utf8)
    }

    func loadCourse() throws -> Course {
        return Course(
            code: "ICS3U", directoryURL: courseURL,
            configuration: try CourseConfiguration(contentsOf: courseURL.appendingPathComponent("course_config.json"))
        )
    }

    /// The course as it was when the backup or the archive was made, in the
    /// other form: `arrives` in Section 2, and the class dates of then.
    func makeTheCourseAsItWas(form: String?, classFolders: [String], arrives: [String: Data]) throws {
        let otherForm: String = form == "folded" ? "listed" : "folded"
        var files: [String: Data] = arrives
        files["course_config.json"] = try settings(form: otherForm, classFolders: classFolders, sections: [1, 2])
        files["section1/index.md"] = Data("Section 1.\n".utf8)
        files["Concepts/Loops.md"] = sharedPage(form: form)
        files[PagesThatComeInTests.classDates] = Data("{\"days\":[\"2025-09-04\"]}".utf8)
        try write(files, into: courseURL)
    }

    /// The course as it is now: a page of Section 2's written since, unless
    /// its place is empty, and the class dates of now.
    func makeTheCourseAsItIs(form: String?, classFolders: [String], withSectionTwo: Bool) throws {
        try FileManager.default.removeItem(at: courseURL)
        var files: [String: Data] = [
            "course_config.json": try settings(form: form, classFolders: classFolders, sections: withSectionTwo ? [1, 2] : [1]),
            "section1/index.md": Data("Section 1.\n".utf8),
            "Concepts/Loops.md": sharedPage(form: form),
        ]
        if withSectionTwo {
            files["section2/Written Since.md"] = Data("Written since.\n".utf8)
            files[PagesThatComeInTests.classDates] = Data("{\"days\":[\"2026-09-03\"]}".utf8)
        }
        try write(files, into: courseURL)
    }

    /// A page the sections share, in the form the course does not have: no
    /// door may write it.
    func sharedPage(form: String?) -> Data {
        return Data((form == "folded" ? PagesThatComeInTests.listed : PagesThatComeInTests.folded).utf8)
    }

    /// Makes the backup or the archive that holds `arrives`, then the course
    /// as it is now.
    func prepare(
        _ door: SectionDoor, form: String? = "folded", classFolders: [String] = ["All Classes"], arrives: [String: Data]
    ) async throws -> Origin {
        try makeTheCourseAsItWas(form: form, classFolders: classFolders, arrives: arrives)
        let origin: Origin
        if door.isFromABackup {
            let backupURL: URL = try await CourseArchiver.backUpCourse(
                try loadCourse(), coursesDirectoryURL: coursesURL, for: .menu(sectionNumber: 2, inMenu: .section)
            )
            origin = .backup(try XCTUnwrap(BackupItem.from(fileURL: backupURL, courseCode: "ICS3U")))
        } else {
            try await CourseArchiver.archiveAndRemoveSection(2, from: try loadCourse(), coursesDirectoryURL: coursesURL)
            origin = .archive(try XCTUnwrap(WorkspaceModel.findArchivedItems(in: coursesURL).first))
            try FileManager.default.removeItem(at: listFolder)
        }
        try makeTheCourseAsItIs(form: form, classFolders: classFolders, withSectionTwo: door != .archivedInItsEmptyPlace)
        useANewList()
        return origin
    }

    /// The safety archive the menu makes first; nil for the other doors.
    func safetyArchive(for door: SectionDoor) async throws -> URL? {
        if door != .menu {
            return nil
        }
        return try await CourseArchiver.archiveCourse(try loadCourse(), coursesDirectoryURL: coursesURL)
    }

    func comeBack(
        by door: SectionDoor, from origin: Origin, safetyArchive: URL?,
        hooks: CourseRestorer.SectionSwapHooks = CourseRestorer.SectionSwapHooks.real
    ) async throws {
        switch (door, origin) {
        case (.menu, .backup(let item)):
            _ = try CourseRestorer.restoreSectionFromTheMenu(
                2, from: item, coursesDirectoryURL: coursesURL, safetyArchive: try XCTUnwrap(safetyArchive), hooks: hooks
            )
        case (.assistantsWindow, .backup(let item)):
            _ = try CourseRestorer.restoreSectionSayingWhatWasKept(2, from: item, coursesDirectoryURL: coursesURL, hooks: hooks)
        case (.archivedOverTheOneThere, .archive(let item)):
            try CourseRestorer.restoreOverTheSectionThere(2, from: item, coursesDirectoryURL: coursesURL, hooks: hooks)
        case (.archivedInItsEmptyPlace, .archive(let item)):
            try await CourseRestorer.restore(item, coursesDirectoryURL: coursesURL, courses: [try loadCourse()])
        default:
            throw UnknownDoor(name: door.rawValue)
        }
    }

    // MARK: - The list

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    /// The list as the next launch finds it: whoever wrote it has gone.
    func recover(listAt folder: URL, workingFolder: URL) throws {
        let gone: UndoProcess = UndoProcess(host: "", pid: 2_000_000_005, name: "gone", started: "1.000000")
        let list: UndoJournal = UndoJournal(folderURL: folder, process: gone, processIsAlive: { _ in false })
        try list.withLock { writer in
            _ = UndoRecovery.run(writer, resolveRoot: { _ in workingFolder })
        }
    }

    func releaseWhatIsNotNeeded() throws {
        let workingFolder: URL = root
        try journal().withLock { writer in
            UndoPruning.releaseUnneededHolds(writer, resolveRoot: { _ in workingFolder })
        }
    }

    func assertUndone(_ label: String, line: UInt = #line) {
        let workingFolder: URL = root
        let outcome: UndoOutcome = journal().undoNewest(resolveRoot: { _ in workingFolder }, places: UndoMemoryPlaces())
        guard case .undone = outcome else {
            XCTFail("\(label): Undo came to \(outcome)", line: line)
            return
        }
    }

    func assertRedone(_ label: String, line: UInt = #line) {
        let workingFolder: URL = root
        let outcome: UndoOutcome = journal().redoNewest(resolveRoot: { _ in workingFolder }, places: UndoMemoryPlaces())
        guard case .redone = outcome else {
            XCTFail("\(label): Redo came to \(outcome)", line: line)
            return
        }
    }

    func theOneStep() throws -> UndoStep {
        let steps: [UndoStepRecord] = try journal().read().stepsOnTheList
        XCTAssertEqual(steps.count, 1, "one step, never two or none")
        return try XCTUnwrap(steps.first).step
    }

    func heldZips() throws -> [String] {
        var names: [String] = []
        if !FileManager.default.fileExists(atPath: heldPlaceURL.path) {
            return names
        }
        for name in try FileManager.default.contentsOfDirectory(atPath: heldPlaceURL.path) where name.hasSuffix(".zip") {
            names.append(name)
        }
        return names
    }

    func relative(_ url: URL) throws -> String {
        return try XCTUnwrap(UndoPlacePath.relative(of: url.path, under: root))
    }

    func filesOfTheCourse() throws -> [String: Data] {
        return try OneSectionFixture.snapshot(of: courseURL)
    }

    /// The whole course, byte for byte.
    func assertTheCourse(is expected: [String: Data], _ label: String, line: UInt = #line) throws {
        let found: [String: Data] = try filesOfTheCourse()
        XCTAssertEqual(found.keys.sorted(), expected.keys.sorted(), label, line: line)
        for (place, bytes) in expected where found[place] != bytes {
            let text: String = String(decoding: found[place] ?? Data(), as: UTF8.self)
            XCTFail("\(label): \(place) is\n\(text)", line: line)
        }
    }

    // MARK: - Tests: a section that comes back

    /// Every row of a section, by each of its doors: Section 2 is the
    /// contract's to the byte, nothing the sections share is written, the
    /// backup or the archive is as it was, and Undo and Redo, twice, give back
    /// exactly what was there and exactly what came in.
    func testEveryRowOfASectionThatComesBack() async throws {
        var run: Int = 0
        for row in try cases() {
            let rowsDoor: String = try XCTUnwrap(row["door"] as? String)
            if rowsDoor == "copiedPage" {
                continue
            }
            for door in try SectionDoor.doors(ofRow: rowsDoor) {
                run += 1
                try await startAgain()
                let label: String = try XCTUnwrap(row["name"] as? String) + ", " + door.rawValue
                let origin: Origin = try await prepare(
                    door, form: row["setting"] as? String,
                    classFolders: try XCTUnwrap(row["classFolders"] as? [String]), arrives: try pages("arrives", of: row)
                )
                let archive: URL? = try await safetyArchive(for: door)
                let zipBefore: Data = try Data(contentsOf: origin.zipURL)
                let before: [String: Data] = try filesOfTheCourse()

                try await comeBack(by: door, from: origin, safetyArchive: archive)

                let after: [String: Data] = try filesOfTheCourse()
                var sectionTwo: [String: Data] = [:]
                for (place, bytes) in after where place.hasPrefix("section2/") {
                    sectionTwo[place] = bytes
                }
                let expected: [String: Data] = try pages("after", of: row)
                XCTAssertEqual(sectionTwo.keys.sorted(), expected.keys.sorted(), label)
                for (place, bytes) in expected where sectionTwo[place] != bytes {
                    XCTFail("\(label): \(place) is\n" + String(decoding: sectionTwo[place] ?? Data(), as: UTF8.self))
                }
                XCTAssertEqual(after["Concepts/Loops.md"], before["Concepts/Loops.md"], "\(label): a shared page was written")
                XCTAssertEqual(after["section1/index.md"], before["section1/index.md"], label)
                if door == .menu {
                    XCTAssertEqual(after[PagesThatComeInTests.classDates], Data("{\"days\":[\"2025-09-04\"]}".utf8), label)
                }
                if door.isFromABackup {
                    XCTAssertEqual(try Data(contentsOf: origin.zipURL), zipBefore, "\(label): the backup was written")
                }

                for time in 1...2 {
                    assertUndone("\(label), Undo \(time)")
                    try assertTheCourse(is: before, "\(label), Undo \(time)")
                    XCTAssertEqual(
                        try Data(contentsOf: origin.zipURL), zipBefore, "\(label), Undo \(time): the zip is in its place as it was"
                    )
                    assertRedone("\(label), Redo \(time)")
                    try assertTheCourse(is: after, "\(label), Redo \(time)")
                }
                XCTAssertEqual(try journal().read().stepsOnTheList.count, 1, "\(label): one step")
            }
        }
        XCTAssertGreaterThanOrEqual(run, 9)
    }

    /// The menu's step names a zip of its own only when a page took the
    /// course's form; otherwise the backup, holding nothing, as it always has.
    func testTheMenusStepNamesTheBackupUnlessAPageWasRewritten() async throws {
        for isRewritten in [true, false] {
            try await startAgain()
            let arrives: String = isRewritten ? PagesThatComeInTests.listed : PagesThatComeInTests.folded
            let origin: Origin = try await prepare(.menu, arrives: [PagesThatComeInTests.labPage: Data(arrives.utf8)])
            try await comeBack(by: .menu, from: origin, safetyArchive: try await safetyArchive(for: .menu))

            let after: UndoContentsSide = try XCTUnwrap(try theOneStep().ops.first?.contentsAfter)
            XCTAssertEqual(after.inZip, "ICS3U")
            if isRewritten {
                XCTAssertEqual(try heldZips().count, 1)
                XCTAssertEqual(after.zip, UndoHeldByZip.heldPlace + "/" + (try heldZips().first ?? "-"))
            } else {
                XCTAssertEqual(after.zip, try relative(origin.zipURL))
                XCTAssertEqual(try heldZips(), [])
            }
        }
    }

    /// The same of an archived section put back in its empty place: held by
    /// its archive alone when nothing was rewritten. The archive's own move is
    /// in the step either way.
    func testAnArchiveHoldsItsSectionUnlessAPageWasRewritten() async throws {
        for isRewritten in [true, false] {
            try await startAgain()
            let arrives: String = isRewritten ? PagesThatComeInTests.listed : PagesThatComeInTests.folded
            let origin: Origin = try await prepare(
                .archivedInItsEmptyPlace, arrives: [PagesThatComeInTests.labPage: Data(arrives.utf8)]
            )
            try await comeBack(by: .archivedInItsEmptyPlace, from: origin, safetyArchive: nil)

            let heldArchive: String = UndoHeldByZip.heldPlace + "/" + origin.zipURL.lastPathComponent
            var heldBy: UndoHeldBy?
            var movedTo: String?
            for op in try theOneStep().ops {
                if op.knownKind == .createTree {
                    heldBy = op.heldBy
                }
                if op.knownKind == .move {
                    movedTo = op.to
                }
            }
            XCTAssertEqual(movedTo, heldArchive)
            XCTAssertEqual(heldBy?.inZip, "section2")
            XCTAssertEqual(heldBy?.zip == heldArchive, !isRewritten)
            XCTAssertEqual(try heldZips().count, isRewritten ? 2 : 1)
        }
    }

    /// Plantoir removes its own leftovers: every zip held for the step stays
    /// while the step is on the list, and goes when it leaves. In the empty
    /// place no `heldBy` names the archive, so it is its own move that lets
    /// it go.
    func testTheHeldZipsGoWhenTheStepLeavesTheList() async throws {
        for door in SectionDoor.allCases {
            try await startAgain()
            let origin: Origin = try await prepare(
                door, arrives: [PagesThatComeInTests.labPage: Data(PagesThatComeInTests.listed.utf8)]
            )
            try await comeBack(by: door, from: origin, safetyArchive: try await safetyArchive(for: door))
            let held: [String] = try heldZips()
            XCTAssertFalse(held.isEmpty, door.rawValue)
            XCTAssertEqual(held.contains(origin.zipURL.lastPathComponent), !door.isFromABackup, door.rawValue)

            try releaseWhatIsNotNeeded()
            XCTAssertEqual(try heldZips().sorted(), held.sorted(), "\(door.rawValue): kept while the step is on the list")

            let seq: Int = try theOneStep().seq
            try journal().withLock { writer in
                try writer.append(UndoEventLine(seq: seq, event: .pruned, reason: "tooMany"))
            }
            try releaseWhatIsNotNeeded()
            XCTAssertEqual(try heldZips(), [], "\(door.rawValue): nothing is left when the step has gone")
            XCTAssertEqual(FileManager.default.fileExists(atPath: origin.zipURL.path), door.isFromABackup, door.rawValue)
        }
    }

    // MARK: - Tests: refused

    /// A restore whose step the list cannot take changes nothing and leaves
    /// no zip of what would have come in.
    func testARestoreThatIsRefusedLeavesNoZip() async throws {
        for door in SectionDoor.allCases {
            try await startAgain()
            let origin: Origin = try await prepare(
                door, arrives: [PagesThatComeInTests.labPage: Data(PagesThatComeInTests.listed.utf8)]
            )
            let archive: URL? = try await safetyArchive(for: door)
            let before: [String: Data] = try filesOfTheCourse()
            // A file where the list's folder goes: it cannot be written.
            if FileManager.default.fileExists(atPath: listFolder.path) {
                try FileManager.default.removeItem(at: listFolder)
            }
            try Data("not a folder".utf8).write(to: listFolder)

            await assertThrowsWhenAwaited({ try await comeBack(by: door, from: origin, safetyArchive: archive) }, door.rawValue, check: { error in
                XCTAssertEqual(error as? JournaledStepError, .couldNotRecordTheStep, "\(door.rawValue): \(error)")
            })

            try assertTheCourse(is: before, door.rawValue)
            XCTAssertEqual(try heldZips(), [], door.rawValue)
            XCTAssertTrue(FileManager.default.fileExists(atPath: origin.zipURL.path), door.rawValue)
        }
    }

    /// A page or a folder of what comes in that cannot be read stops the
    /// restore before anything moves, by its own error: passed over, a page
    /// would keep the old form and nobody would know.
    func testWhatCannotBeReadStopsTheRestore() async throws {
        for shut in ["Labs/Lab Stations.md", "Labs"] {
            try await startAgain()
            let origin: Origin = try await prepare(
                .archivedInItsEmptyPlace, arrives: [PagesThatComeInTests.labPage: Data(PagesThatComeInTests.listed.utf8)]
            )
            let before: [String: Data] = try filesOfTheCourse()
            let shutPlace: LockedValue<String?> = LockedValue(nil)
            CourseRestorer.whileStaged = { (staging: URL) in
                let place: String = staging.appendingPathComponent(RestoreSwap.unpackName)
                    .appendingPathComponent("section2").appendingPathComponent(shut).path
                shutPlace.value = place
                chmod(place, 0)
            }

            await assertThrowsWhenAwaited({ try await comeBack(by: .archivedInItsEmptyPlace, from: origin, safetyArchive: nil) }, shut, check: { error in
                XCTAssertEqual((error as? CocoaError)?.code, .fileReadNoPermission, "\(shut): \(error)")
            })

            if let place = shutPlace.value {
                chmod(place, 0o755)
            }
            try assertTheCourse(is: before, shut)
            XCTAssertEqual(try heldZips(), [], shut)
            XCTAssertTrue(FileManager.default.fileExists(atPath: origin.zipURL.path), shut)
            XCTAssertEqual(try journal().read().stepsOnTheList.count, 0, shut)
        }
    }

    // MARK: - Tests: a kill

    /// Plantoir killed at every moment of a restore that swaps a section and
    /// rewrote a page: at the next launch the course is as it was with no
    /// step, or as the restore leaves it with its step, and every zip the
    /// step needs is there. The archive is never lost.
    func testAKillAtEveryMomentOfASwapIsAllOrNone() async throws {
        let arrives: [String: Data] = [
            PagesThatComeInTests.labPage: Data(PagesThatComeInTests.listed.utf8),
            "section2/index.md": Data("Words.\n".utf8),
            "section2/A.md": Data(PagesThatComeInTests.listed.utf8),
        ]
        for door in [SectionDoor.menu, .assistantsWindow, .archivedOverTheOneThere] {
            var moment: Int = 0
            var momentsSeen: Int = 1
            var foundAsItWas: Bool = false
            var foundRestored: Bool = false
            while moment < momentsSeen {
                try await startAgain()
                let label: String = "\(door.rawValue), killed at moment \(moment)"
                let origin: Origin = try await prepare(door, arrives: arrives)
                let archive: URL? = try await safetyArchive(for: door)
                let before: [String: Data] = try filesOfTheCourse()
                let killed: URL = root.deletingLastPathComponent()
                    .appendingPathComponent("killed-\(UUID().uuidString)", isDirectory: true)
                defer { try? FileManager.default.removeItem(at: killed) }

                momentsSeen = try await comeBackTakingACopy(
                    atMoment: moment, to: killed, by: door, from: origin, safetyArchive: archive
                )

                let restored: [String: Data] = try filesOfTheCourse()
                XCTAssertEqual(restored[PagesThatComeInTests.labPage], Data(PagesThatComeInTests.folded.utf8), label)
                let killedRoot: URL = killed.appendingPathComponent("root")
                let killedList: URL = killed.appendingPathComponent("list")
                try UndoRestoreFromBackupStepTests.makeEveryRestoreRecordsOwnerGone(
                    coursesDirectoryURL: killedRoot.appendingPathComponent("courses")
                )
                try recover(listAt: killedList, workingFolder: killedRoot)
                let killedCourse: [String: Data] = try OneSectionFixture.snapshot(
                    of: killedRoot.appendingPathComponent("courses/ICS3U")
                )
                let steps: [UndoStepRecord] = try UndoJournal(folderURL: killedList).read().stepsOnTheList
                if let step = steps.first?.step {
                    foundRestored = true
                    XCTAssertEqual(killedCourse, restored, label)
                    let section: UndoOp = try XCTUnwrap(step.ops.first, label)
                    for side in [section.contentsBefore, section.contentsAfter] {
                        let zip: String = try XCTUnwrap(side?.zip, label)
                        XCTAssertTrue(FileManager.default.fileExists(atPath: killedRoot.appendingPathComponent(zip).path), label)
                    }
                } else {
                    foundAsItWas = true
                    XCTAssertEqual(killedCourse, before, label)
                    let zipThere: String = killedRoot.appendingPathComponent(try relative(origin.zipURL)).path
                    XCTAssertTrue(FileManager.default.fileExists(atPath: zipThere), "\(label): where he had it")
                }
                moment += 1
            }
            XCTAssertGreaterThan(momentsSeen, 5, door.rawValue)
            XCTAssertTrue(foundAsItWas, door.rawValue)
            XCTAssertTrue(foundRestored, door.rawValue)
        }
    }

    /// The restore made whole, with the working folder and the list copied at
    /// one of its moments, as a kill there leaves them. Answers how many
    /// moments there were.
    func comeBackTakingACopy(
        atMoment moment: Int, to killed: URL, by door: SectionDoor, from origin: Origin, safetyArchive: URL?
    ) async throws -> Int {
        let workingFolder: URL = root
        let list: URL = listFolder
        let seen: LockedValue<Int> = LockedValue(0)
        let copyHere: @Sendable () throws -> Void = { () throws in
            if seen.value == moment {
                try UndoRestoreFromBackupStepTests.copy(workingFolder, to: killed.appendingPathComponent("root"))
                try UndoRestoreFromBackupStepTests.copy(list, to: killed.appendingPathComponent("list"))
            }
            seen.change { (count: inout Int) -> Void in
                count += 1
            }
        }
        let hooks: CourseRestorer.SectionSwapHooks = CourseRestorer.SectionSwapHooks(
            move: { (source: URL, destination: URL) throws in
                try copyHere()
                try FileManager.default.moveItem(at: source, to: destination)
            },
            reached: { (point: CourseRestorer.SwapPoint) throws in
                switch point {
                case .stepBegun, .committed, .perSectionKeysPutBack, .aSharedPageWritten:
                    try copyHere()
                case .staged, .setAside:
                    break
                }
            }
        )
        try await comeBack(by: door, from: origin, safetyArchive: safetyArchive, hooks: hooks)
        return seen.value
    }

    /// Stops the door at the moment of this number, and answers whether there
    /// was one.
    func stopping(atMoment moment: Int, _ act: () async throws -> Void) async rethrows -> Bool {
        let seen: LockedValue<Int> = LockedValue(0)
        UndoKillPoints.hook = { (_: UndoKillPoint) -> Bool in
            var isHere: Bool = false
            seen.change { (count: inout Int) -> Void in
                isHere = count == moment
                count += 1
            }
            return isHere
        }
        defer { UndoKillPoints.hook = nil }
        try await act()
        return seen.value > moment
    }

    /// The same of an archived section put back in its empty place. A step
    /// finished at the next launch needs its zip for Undo and Redo, so the
    /// stopped restore must have left it.
    func testAKillAtEveryMomentInTheEmptyPlaceIsAllOrNone() async throws {
        var moment: Int = 0
        var foundAsItWas: Bool = false
        var foundRestored: Bool = false
        while true {
            try await startAgain()
            let label: String = "killed at moment \(moment)"
            let origin: Origin = try await prepare(
                .archivedInItsEmptyPlace, arrives: [PagesThatComeInTests.labPage: Data(PagesThatComeInTests.listed.utf8)]
            )
            let before: [String: Data] = try filesOfTheCourse()
            let wasStopped: Bool = try await stopping(atMoment: moment) {
                do {
                    try await comeBack(by: .archivedInItsEmptyPlace, from: origin, safetyArchive: nil)
                } catch JournaledStepError.stoppedByATest {
                    return
                }
            }
            if !wasStopped {
                break
            }
            try recover(listAt: listFolder, workingFolder: root)
            try releaseWhatIsNotNeeded()

            if try journal().read().stepsOnTheList.isEmpty {
                foundAsItWas = true
                try assertTheCourse(is: before, label)
                XCTAssertTrue(FileManager.default.fileExists(atPath: origin.zipURL.path), "\(label): the archive is in Archived")
                XCTAssertEqual(try heldZips(), [], label)
            } else {
                foundRestored = true
                let restored: [String: Data] = try filesOfTheCourse()
                XCTAssertEqual(restored[PagesThatComeInTests.labPage], Data(PagesThatComeInTests.folded.utf8), label)
                assertUndone(label)
                try assertTheCourse(is: before, label + ", undone")
                XCTAssertTrue(FileManager.default.fileExists(atPath: origin.zipURL.path), label)
                assertRedone(label)
                try assertTheCourse(is: restored, label + ", redone")
            }
            moment += 1
        }
        XCTAssertGreaterThanOrEqual(moment, 3)
        XCTAssertTrue(foundAsItWas)
        XCTAssertTrue(foundRestored)
    }

    // MARK: - Tests: a copied page

    /// A course to copy from or into, with one shared folder.
    func makeACourse(_ folderName: String, sharedFolder: String, form: String?, classFolders: [String]) throws -> CopyCourseFacts {
        let folder: URL = coursesURL.appendingPathComponent(folderName, isDirectory: true)
        var values: [String: Any] = [
            "course_code": folderName, "section_numbers": [1], "num_sections": 1,
            "shared_folders": [sharedFolder], "per_section_folders": classFolders,
        ]
        if let form {
            values["curriculum_connections"] = form
        }
        try write(["course_config.json": try JSONSerialization.data(withJSONObject: values)], into: folder)
        try FileManager.default.createDirectory(
            at: folder.appendingPathComponent(sharedFolder), withIntermediateDirectories: true
        )
        return CopyCourseFacts(
            code: folderName, displayCode: folderName, displayName: folderName, directoryPath: folder.path,
            sectionNumbers: [1], sharedFolderNames: [sharedFolder], isKeptForReference: false, classFolderNames: classFolders,
            curriculumConnections: CurriculumConnectionForm(rawValue: form ?? "") ?? .listed
        )
    }

    /// A row's page in last year's course, and the request that copies it into
    /// this year's.
    func prepareACopy(of row: [String: Any]) throws -> (request: CoursePageCopyRequest, place: String) {
        let arrives: [String: Data] = try pages("arrives", of: row)
        XCTAssertEqual(arrives.count, 1)
        let place: String = try XCTUnwrap(arrives.keys.first)
        let sharedFolder: String = String(place.split(separator: "/")[0])
        let fileName: String = String(place.split(separator: "/")[1])
        let classFolders: [String] = try XCTUnwrap(row["classFolders"] as? [String])
        let source: CopyCourseFacts = try makeACourse(
            "ICS3U-2025", sharedFolder: sharedFolder, form: nil, classFolders: classFolders
        )
        try write(arrives, into: source.directoryURL)
        let destination: CopyCourseFacts = try makeACourse(
            "ICS3U", sharedFolder: sharedFolder, form: row["setting"] as? String, classFolders: classFolders
        )
        let request: CoursePageCopyRequest = CoursePageCopyRequest(
            source: source, page: CopyablePage(folderName: sharedFolder, fileName: ExactName(bytes: Array(fileName.utf8))),
            destination: destination, destinationFolderName: sharedFolder
        )
        return (request: request, place: place)
    }

    /// Every row of a copied page: under the settings Plantoir writes, the
    /// page is the contract's; the one it was copied from is as it was; Undo
    /// takes the copy away and Redo brings back the same bytes.
    func testEveryRowOfACopiedPage() async throws {
        var run: Int = 0
        for row in try cases() where row["door"] as? String == "copiedPage" {
            run += 1
            try await startAgain()
            let name: String = try XCTUnwrap(row["name"] as? String)
            let copy: (request: CoursePageCopyRequest, place: String) = try prepareACopy(of: row)
            let before: [String: Data] = try filesOfTheCourse()

            let outcome: CoursePageCopyOutcome = await CoursePageCopier.copying(copy.request)

            XCTAssertEqual(outcome.pagesCreated.count, 1, "\(name): \(outcome.skipped)")
            let after: [String: Data] = try filesOfTheCourse()
            let written: String = String(decoding: try XCTUnwrap(after[copy.place], name), as: UTF8.self)
            let expected: String = String(decoding: try XCTUnwrap(try pages("after", of: row)[copy.place]), as: UTF8.self)
            XCTAssertTrue(written.hasSuffix(expected), "\(name):\n\(written)")
            let above: String = written.dropLast(expected.count).trimmingCharacters(in: .whitespacesAndNewlines)
            XCTAssertTrue(above.hasPrefix("---") && above.hasSuffix("---"), "\(name): more than its settings is above it:\n\(written)")
            XCTAssertEqual(
                try Data(contentsOf: copy.request.source.directoryURL.appendingPathComponent(copy.place)),
                try pages("arrives", of: row)[copy.place], "\(name): the page it was copied from was written"
            )

            assertUndone(name)
            try assertTheCourse(is: before, name + ", undone")
            assertRedone(name)
            try assertTheCourse(is: after, name + ", redone")
        }
        XCTAssertGreaterThanOrEqual(run, 4)
    }

    /// The course's settings damaged after the sheet read them: the copy takes
    /// the form the window knew, and a class page is still left as it was.
    func testACopyTakesTheFormTheWindowKnewWhenTheSettingsCannotBeRead() async throws {
        var run: Int = 0
        for row in try cases() where row["door"] as? String == "copiedPage" {
            run += 1
            try await startAgain()
            let name: String = try XCTUnwrap(row["name"] as? String)
            let copy: (request: CoursePageCopyRequest, place: String) = try prepareACopy(of: row)
            try Data("{ \"course_code\": ".utf8).write(to: copy.request.destination.configFileURL)

            let outcome: CoursePageCopyOutcome = await CoursePageCopier.copying(copy.request)

            XCTAssertEqual(outcome.pagesCreated.count, 1, "\(name): \(outcome.skipped)")
            let written: Data = try XCTUnwrap(try filesOfTheCourse()[copy.place], name)
            let expected: Data = try XCTUnwrap(try pages("after", of: row)[copy.place])
            XCTAssertTrue(written.suffix(expected.count) == expected, "\(name):\n\(String(decoding: written, as: UTF8.self))")
        }
        XCTAssertGreaterThanOrEqual(run, 4)
    }

    /// Killed at every moment of a copy: no page and no step, or the page in
    /// the course's form with its step, which Undo and Redo then take.
    func testAKillAtEveryMomentOfACopyIsAllOrNone() async throws {
        var row: [String: Any] = [:]
        for candidate in try cases() where candidate["name"] as? String == "a page listed in full, copied into a folded course" {
            row = candidate
        }
        var moment: Int = 0
        var foundAsItWas: Bool = false
        var foundCopied: Bool = false
        while true {
            try await startAgain()
            let label: String = "a copy killed at moment \(moment)"
            let copy: (request: CoursePageCopyRequest, place: String) = try prepareACopy(of: row)
            let before: [String: Data] = try filesOfTheCourse()
            let wasStopped: Bool = await stopping(atMoment: moment) {
                _ = await CoursePageCopier.copying(copy.request)
            }
            if !wasStopped {
                break
            }
            try recover(listAt: listFolder, workingFolder: root)

            if try journal().read().stepsOnTheList.isEmpty {
                foundAsItWas = true
                try assertTheCourse(is: before, label)
            } else {
                foundCopied = true
                let after: [String: Data] = try filesOfTheCourse()
                let written: String = String(decoding: try XCTUnwrap(after[copy.place], label), as: UTF8.self)
                XCTAssertTrue(written.hasSuffix(PagesThatComeInTests.folded), "\(label):\n\(written)")
                assertUndone(label)
                try assertTheCourse(is: before, label + ", undone")
                assertRedone(label)
                try assertTheCourse(is: after, label + ", redone")
            }
            moment += 1
        }
        XCTAssertGreaterThanOrEqual(moment, 3)
        XCTAssertTrue(foundAsItWas)
        XCTAssertTrue(foundCopied)
    }
}
