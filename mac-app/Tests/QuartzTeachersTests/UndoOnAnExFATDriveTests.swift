import Synchronization
import XCTest
@testable import QuartzTeachers

/// #1124: a working folder kept on an exFAT drive (many USB sticks). exFAT
/// answers `ENOTSUP` to the rename that never replaces, so every step that
/// makes, takes in, moves or removes a folder was refused there, and the
/// teacher was told a file was in use.
///
/// Each test mounts a small exFAT disk image of its own and runs real steps
/// on it, their Undo and their Redo, everything read again from the disk.
/// Where `hdiutil` cannot make or mount one, the test is skipped and says
/// so. The image is unmounted in `tearDown`, and again after the class.
@MainActor
final class UndoOnAnExFATDriveTests: XCTestCase {

    // MARK: - Stored properties

    /// Where a disk image is mounted now, for the class's last clean-up.
    nonisolated static let mountedAt: Mutex<URL?> = Mutex(nil)

    var parent: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore = ActivityTrail.store

    // MARK: - Computed properties

    /// The working folder, on the exFAT disk.
    var root: URL {
        return parent.appendingPathComponent("disk/wf", isDirectory: true)
    }

    var course: URL {
        return root.appendingPathComponent("courses/ICS3U", isDirectory: true)
    }

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        parent = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-exfat-" + UUID().uuidString, isDirectory: true)
        let mountPoint: URL = parent.appendingPathComponent("disk", isDirectory: true)
        try FileManager.default.createDirectory(at: mountPoint, withIntermediateDirectories: true)
        UndoJournalLocation.folderOverride = parent.appendingPathComponent("list", isDirectory: true)
        ActivityTrail.store = ProblemReportStore(folderURL: parent.appendingPathComponent("trail"))

        let image: URL = parent.appendingPathComponent("exfat.dmg")
        let made: Int32? = UndoOnAnExFATDriveTests.runHdiutil(
            ["create", "-size", "16m", "-fs", "ExFAT", "-volname", "PlantoirX", image.path]
        )
        if made != 0 {
            throw XCTSkip("hdiutil could not make an exFAT disk image here (\(UndoOnAnExFATDriveTests.said(made))), so nothing was tried on one")
        }
        UndoOnAnExFATDriveTests.mountedAt.withLock { (place: inout URL?) in
            place = mountPoint
        }
        let mounted: Int32? = UndoOnAnExFATDriveTests.runHdiutil(
            ["attach", "-nobrowse", "-noverify", "-mountpoint", mountPoint.path, image.path]
        )
        if mounted != 0 {
            throw XCTSkip("hdiutil could not mount an exFAT disk image here (\(UndoOnAnExFATDriveTests.said(mounted))), so nothing was tried on one")
        }
        var about: statfs = statfs()
        XCTAssertEqual(statfs(mountPoint.path, &about), 0)
        XCTAssertNotEqual(about.f_fsid.val.0, try deviceOfTheParent(), "the disk image is not mounted")
        try FileManager.default.createDirectory(at: root.appendingPathComponent("courses"), withIntermediateDirectories: true)
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        UndoKillPoints.fileInUseAtSwap = nil
        ActivityTrail.store = previousTrail
        UndoOnAnExFATDriveTests.unmount()
        try? FileManager.default.removeItem(at: parent)
    }

    override class func tearDown() {
        unmount()
        super.tearDown()
    }

    // MARK: - The disk image

    /// Runs `hdiutil`; its exit status, or nil when it could not be started
    /// or had not ended after a minute (it is then stopped).
    nonisolated static func runHdiutil(_ arguments: [String]) -> Int32? {
        let process: Process = Process()
        process.executableURL = URL(fileURLWithPath: "/usr/bin/hdiutil")
        process.arguments = arguments
        process.standardInput = FileHandle.nullDevice
        process.standardOutput = FileHandle.nullDevice
        process.standardError = FileHandle.nullDevice
        let ended: XCTestExpectation = XCTestExpectation(description: "hdiutil ended")
        process.terminationHandler = { _ in
            ended.fulfill()
        }
        do {
            try process.run()
        } catch {
            return nil
        }
        if XCTWaiter().wait(for: [ended], timeout: 60) != .completed {
            process.terminate()
            return nil
        }
        return process.terminationStatus
    }

    nonisolated static func said(_ status: Int32?) -> String {
        if let status {
            return "it ended with \(status)"
        }
        return "it did not start or did not end"
    }

    /// Unmounts the image this class has mounted, if any.
    nonisolated static func unmount() {
        let place: URL? = mountedAt.withLock { (stored: inout URL?) -> URL? in
            let found: URL? = stored
            stored = nil
            return found
        }
        if let place {
            _ = runHdiutil(["detach", "-force", place.path])
        }
    }

    func deviceOfTheParent() throws -> Int32 {
        var about: statfs = statfs()
        XCTAssertEqual(statfs(parent.path, &about), 0)
        return about.f_fsid.val.0
    }

    // MARK: - Helpers

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: parent.appendingPathComponent("list", isDirectory: true))
    }

    func undo() -> UndoOutcome {
        let workingFolder: URL = root
        return journal().undoNewest(resolveRoot: { _ in workingFolder })
    }

    func redo() -> UndoOutcome {
        let workingFolder: URL = root
        return journal().redoNewest(resolveRoot: { _ in workingFolder })
    }

    func newStep(_ actionKey: String) -> JournaledStep {
        return JournaledStep(
            courseCode: "ICS3U", courseDirectory: course, section: nil,
            maker: UndoStepMaker.sheet(actionKey), holds: "course"
        )
    }

    /// Every folder (its name ended with a slash) and file in the working
    /// folder with what it holds, read from the disk now. The `._` files
    /// macOS keeps beside others on such a drive are left out, and so is
    /// Plantoir's own folder, where the first step puts the folder's name.
    func onTheDisk() throws -> [String: String] {
        var found: [String: String] = [:]
        let walker: FileManager.DirectoryEnumerator = try XCTUnwrap(FileManager.default.enumerator(atPath: root.path))
        while let item = walker.nextObject() as? String {
            if (item as NSString).lastPathComponent.hasPrefix("._") || item.hasPrefix("courses/.internal") {
                continue
            }
            let url: URL = root.appendingPathComponent(item)
            var isFolder: ObjCBool = false
            if FileManager.default.fileExists(atPath: url.path, isDirectory: &isFolder), isFolder.boolValue {
                found[item + "/"] = ""
            } else {
                found[item] = try String(contentsOf: url, encoding: .utf8)
                if url.lastPathComponent == "course_config.json" {
                    // By its values: a changed list is written on one line.
                    let settings: Any = try JSONSerialization.jsonObject(with: try Data(contentsOf: url))
                    let data: Data = try JSONSerialization.data(withJSONObject: settings, options: [.sortedKeys])
                    found[item] = String(decoding: data, as: UTF8.self)
                }
            }
        }
        return found
    }

    func write(_ text: String, to path: String) throws {
        let url: URL = root.appendingPathComponent(path)
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data(text.utf8).write(to: url)
    }

    /// A course with a folder of its own for each section, and its settings.
    func layACourse() throws {
        try write("See [[Tasks/Quiz 2]].\n", to: "courses/ICS3U/section1/Tasks/Quiz 1.md")
        try write("Start with [[Tasks/Quiz 1]].\n", to: "courses/ICS3U/section1/index.md")
        let configuration: [String: Any] = [
            "course_code": "ICS3U",
            "course_name": "Introduction to Computer Science",
            "section_numbers": [1],
            "num_sections": 1,
            "shared_folders": ["Concepts"],
            "per_section_folders": ["All Classes", "Tasks"],
            "per_section_files": ["index.md"],
            "hidden": ["Tasks"],
            "expandable": ["Tasks"],
        ]
        let data: Data = try JSONSerialization.data(withJSONObject: configuration, options: [.prettyPrinted, .sortedKeys])
        try data.write(to: course.appendingPathComponent("course_config.json"))
    }

    /// The course read again from its settings file on the disk.
    func courseFromTheDisk() throws -> Course {
        let configuration: CourseConfiguration = try CourseConfiguration(contentsOf: course.appendingPathComponent("course_config.json"))
        return Course(code: "ICS3U", directoryURL: course, configuration: configuration)
    }

    /// Undo and Redo of the step just made, each against the disk.
    func checkUndoAndRedo(before: [String: String], after: [String: String]) throws {
        XCTAssertEqual(undo(), .undone(seq: 1))
        XCTAssertEqual(try onTheDisk(), before, "after Undo")
        XCTAssertEqual(redo(), .redone(seq: 1))
        XCTAssertEqual(try onTheDisk(), after, "after Redo")
        XCTAssertEqual(undo(), .undone(seq: 1))
        XCTAssertEqual(try onTheDisk(), before, "after the second Undo")
    }

    // MARK: - Real steps on the drive

    /// Rename folder in Course Settings: a folder moved, its pages relinked.
    func testAFolderIsRenamedUndoneAndRedone() async throws {
        try layACourse()
        let before: [String: String] = try onTheDisk()

        let result: RenameResult = await CourseSettingsView(course: try courseFromTheDisk())
            .renameFolder("Tasks", to: "Assessments", scope: .perSection)

        guard case .renamed = result else {
            return XCTFail("the rename came to \(result)")
        }
        let after: [String: String] = try onTheDisk()
        XCTAssertEqual(after["courses/ICS3U/section1/Assessments/Quiz 1.md"], "See [[Assessments/Quiz 2]].\n")
        XCTAssertNil(after["courses/ICS3U/section1/Tasks/"])
        XCTAssertEqual(try courseFromTheDisk().configuration.perSectionFolders, ["All Classes", "Assessments"])
        try checkUndoAndRedo(before: before, after: after)
        XCTAssertEqual(try courseFromTheDisk().configuration.perSectionFolders, ["All Classes", "Tasks"])
    }

    /// The same folder with only its capitals changed: one item under two
    /// spellings on such a drive, so nothing is in its way.
    func testAFolderIsRenamedByItsCapitalsOnly() async throws {
        try layACourse()
        let before: [String: String] = try onTheDisk()

        let result: RenameResult = await CourseSettingsView(course: try courseFromTheDisk())
            .renameFolder("Tasks", to: "TASKS", scope: .perSection)

        guard case .renamed = result else {
            return XCTFail("the rename came to \(result)")
        }
        let after: [String: String] = try onTheDisk()
        XCTAssertNotNil(after["courses/ICS3U/section1/TASKS/"])
        try checkUndoAndRedo(before: before, after: after)
    }

    /// A new folder made from its contents.
    func testAFolderIsMadeUndoneAndRedone() throws {
        try layACourse()
        let before: [String: String] = try onTheDisk()
        let step: JournaledStep = newStep("addFolder")
        step.makeTree(
            at: course.appendingPathComponent("Concepts"), folders: ["Drafts"],
            files: ["Loops.md": Data("Loops repeat.\n".utf8)]
        )
        try step.make()

        let after: [String: String] = try onTheDisk()
        XCTAssertEqual(after["courses/ICS3U/Concepts/Loops.md"], "Loops repeat.\n")
        XCTAssertNotNil(after["courses/ICS3U/Concepts/Drafts/"])
        try checkUndoAndRedo(before: before, after: after)
    }

    /// A course already built beside its place, taken in whole.
    func testANewCourseIsTakenInUndoneAndRedone() throws {
        let before: [String: String] = try onTheDisk()
        try write("{\"course_code\": \"ICS3U\"}\n", to: "courses/.ICS3U.setup-staging/course_config.json")
        try write("# Section 1\n", to: "courses/.ICS3U.setup-staging/section1/index.md")
        let step: JournaledStep = newStep("newCourse")
        try step.takeInTree(from: root.appendingPathComponent("courses/.ICS3U.setup-staging"), at: course)
        try step.make()

        let after: [String: String] = try onTheDisk()
        XCTAssertEqual(after["courses/ICS3U/section1/index.md"], "# Section 1\n")
        try checkUndoAndRedo(before: before, after: after)
    }

    /// A folder removed.
    func testAFolderIsRemovedUndoneAndRedone() throws {
        try layACourse()
        try write("Loops repeat.\n", to: "courses/ICS3U/Concepts/Loops.md")
        let before: [String: String] = try onTheDisk()
        let page: Data = Data("Loops repeat.\n".utf8)
        let listing: UndoTreeListing = UndoTreeListing(
            folders: [], files: [UndoTreeListing.File(path: "Loops.md", sha: UndoHash.sha256(of: page))], links: []
        )
        let draft: UndoOpsDraft = UndoContractKinds.draft(
            ops: [UndoOp.tree(.removeTree, path: "courses/ICS3U/Concepts", listing: listing)],
            blobs: [page, listing.data], root: root, action: "removeFolder"
        )

        let outcome: JournaledWriteOutcome = JournaledWrite.perform(ops: draft, in: journal(), places: UndoMemoryPlaces())

        let after: [String: String] = try onTheDisk()
        XCTAssertNil(after["courses/ICS3U/Concepts/"], "the removal came to \(outcome)")
        try checkUndoAndRedo(before: before, after: after)
    }

    // MARK: - The room a restore has there

    /// The drive says 0 for important work with nearly all of it free. A
    /// whole-course restore must not be stopped for space there.
    func testAWholeCourseRestoreHasTheRoomTheDriveHas() throws {
        XCTAssertNil(WholeCourseRestore.freeSpaceForTests, "the premise: the drive itself is asked")
        let free: Int64 = try XCTUnwrap(WholeCourseRestore.freeSpace(at: root.appendingPathComponent("courses")))
        XCTAssertGreaterThan(free, 1_000_000)
        XCTAssertNil(WholeCourseRestore.shortfall(courseBytes: 10_000, unpackedBytes: 10_000, free: free))
    }

    // MARK: - Nothing is ever replaced there

    /// A plain rename onto an empty folder replaces it: the look before it
    /// refuses instead, for a file and a folder alike.
    func testNothingAtThePlaceIsReplacedOnTheDrive() throws {
        try write("Mine.\n", to: "courses/Mine/page.md")
        try write("Mine.\n", to: "courses/mine.txt")
        try write("Theirs.\n", to: "courses/theirs.txt")
        let empty: URL = root.appendingPathComponent("courses/Empty", isDirectory: true)
        try FileManager.default.createDirectory(at: empty, withIntermediateDirectories: true)
        let before: [String: String] = try onTheDisk()

        XCTAssertEqual(UndoPlacePath.renameRefusingWhatIsThere(root.path + "/courses/Mine", empty.path), EEXIST)
        XCTAssertEqual(UndoPlacePath.renameRefusingWhatIsThere(root.path + "/courses/mine.txt", root.path + "/courses/theirs.txt"), EEXIST)

        XCTAssertEqual(try onTheDisk(), before)
    }
}
