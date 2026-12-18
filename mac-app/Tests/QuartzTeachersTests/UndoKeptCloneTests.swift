import Darwin
import XCTest
@testable import QuartzTeachers

/// U4c-5b of #899: when a step takes a staged folder in whole (U4c-1's
/// `createTree` take-in), each file's bytes the undo list keeps are made as
/// an APFS clone of the file, so a copied course does not take its size
/// twice on disk. Where the disk refuses a clone (another volume, a file
/// system without clones) the file is copied as before.
///
/// - The kept bytes, their checksum and everything recorded are exactly as
///   before; a kept blob carries none of the file's own settings (its
///   permissions, its locked flag, its extended attributes), as a plain
///   copy carries none.
/// - A clone shares the file's blocks until either changes: the test sees
///   it through `F_LOG2PHYS`, the first block's place on the disk.
///
/// Every test runs the door LIVE (`JournaledStep.modeOverride`), as U7 will.
@MainActor
final class UndoKeptCloneTests: XCTestCase {

    // MARK: - Stored properties

    var listFolder: URL = FileManager.default.temporaryDirectory

    var root: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore = ActivityTrail.store

    // MARK: - Computed properties

    var coursesFolder: URL {
        return root.appendingPathComponent("courses", isDirectory: true)
    }

    var place: URL {
        return coursesFolder.appendingPathComponent("ICS3U", isDirectory: true)
    }

    var staged: URL {
        return coursesFolder.appendingPathComponent(".ICS3U.setup-staging", isDirectory: true)
    }

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        let unique: String = UUID().uuidString
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-kept-clone-list-\(unique)", isDirectory: true)
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-kept-clone-\(unique)", isDirectory: true)
        try FileManager.default.createDirectory(at: coursesFolder, withIntermediateDirectories: true)
        UndoJournalLocation.folderOverride = listFolder
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent(".trail"))
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        UndoKillPoints.cloneIntoTheStoreRefused = nil
        ActivityTrail.store = previousTrail
        unlockEverything(under: root)
        unlockEverything(under: listFolder)
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - Helpers

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    /// Two files large enough to be given blocks of their own (64 KB and
    /// 128 KB), written and pushed to the disk where setup.sh would build
    /// them.
    func buildTheStagedFolder() throws -> [String: Data] {
        let files: [String: Data] = [
            "media/diagram.png": Data(repeating: 7, count: 65_536),
            "section1/index.md": Data(repeating: 65, count: 131_072),
        ]
        for (path, data) in files {
            let url: URL = staged.appendingPathComponent(path)
            try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
            try data.write(to: url)
            let handle: FileHandle = try FileHandle(forReadingFrom: url)
            try handle.synchronize()
            try handle.close()
        }
        return files
    }

    func newStep() -> JournaledStep {
        return JournaledStep(
            courseCode: "ICS3U", courseDirectory: place, section: nil,
            maker: UndoStepMaker.sheet("newCourse"), holds: "course"
        )
    }

    func takeInTheStagedFolder() throws {
        let step: JournaledStep = newStep()
        try step.takeInTree(from: staged, at: place)
        try step.make()
    }

    func sha(of data: Data) -> String {
        return UndoHash.sha256(of: data)
    }

    /// Where the first block of a file sits on the disk, or nil when the
    /// file system will not say.
    func firstBlockOnDisk(of url: URL) -> Int64? {
        let descriptor: Int32 = open(url.path, O_RDONLY)
        if descriptor < 0 {
            return nil
        }
        defer {
            close(descriptor)
        }
        var whereItSits: log2phys = log2phys()
        if fcntl(descriptor, F_LOG2PHYS, &whereItSits) == -1 {
            return nil
        }
        return whereItSits.l2p_devoffset
    }

    /// Lifts the locked flag from everything under a folder so it can be
    /// removed.
    func unlockEverything(under folder: URL) {
        guard let walker = FileManager.default.enumerator(atPath: folder.path) else {
            return
        }
        while let item = walker.nextObject() as? String {
            Darwin.chflags(folder.appendingPathComponent(item).path, 0)
        }
    }

    // MARK: - A clone where the disk allows

    /// 1. Each kept blob is a clone of its file: its first block is the
    /// file's own block on the disk, and its bytes hash to its name. MUST
    /// FAIL while the store copies the bytes (a copy is given new blocks).
    func testAKeptFileIsACloneOfTheFile() throws {
        let files: [String: Data] = try buildTheStagedFolder()

        try takeInTheStagedFolder()

        for (path, data) in files {
            let blobURL: URL = journal().blobURL(sha: sha(of: data))
            XCTAssertEqual(try Data(contentsOf: blobURL), data, "the content of \(path) is not held")
            let fileBlock: Int64 = try XCTUnwrap(firstBlockOnDisk(of: place.appendingPathComponent(path)))
            let blobBlock: Int64 = try XCTUnwrap(firstBlockOnDisk(of: blobURL))
            XCTAssertEqual(blobBlock, fileBlock, "the content of \(path) was copied, not cloned")
        }
    }

    /// 2. A kept clone stays whole when the file is changed in place
    /// afterwards or removed: the blob still holds the bytes it was named
    /// for.
    func testAKeptCloneStaysWholeWhenTheFileChangesOrGoes() throws {
        let files: [String: Data] = try buildTheStagedFolder()
        try takeInTheStagedFolder()

        let changedURL: URL = place.appendingPathComponent("section1/index.md")
        let writer: FileHandle = try FileHandle(forWritingTo: changedURL)
        try writer.write(contentsOf: Data(repeating: 90, count: 4_096))
        try writer.synchronize()
        try writer.close()
        try FileManager.default.removeItem(at: place.appendingPathComponent("media/diagram.png"))

        for (path, data) in files {
            let blobURL: URL = journal().blobURL(sha: sha(of: data))
            XCTAssertEqual(try Data(contentsOf: blobURL), data, "the kept \(path) changed with its file")
            XCTAssertEqual(UndoHash.sha256(ofFileAt: blobURL), sha(of: data))
        }
    }

    /// 3. A kept clone carries none of the file's own settings: a locked
    /// file with its own permissions and an extended attribute (a reference
    /// course's file, or a downloaded one) is kept as a plain copy is, mode
    /// 644, no flags, no attributes, and the store can remove it. MUST FAIL
    /// if the clone's settings are kept (the locked flag also refuses the
    /// rename into the store).
    func testAKeptCloneCarriesNoneOfTheFilesOwnSettings() throws {
        let files: [String: Data] = try buildTheStagedFolder()
        let lockedPath: String = "media/diagram.png"
        let lockedURL: URL = staged.appendingPathComponent(lockedPath)
        XCTAssertEqual(Darwin.chmod(lockedURL.path, 0o600), 0)
        XCTAssertEqual(setxattr(lockedURL.path, "ca.plantoir.test", "x", 1, 0, 0), 0)
        XCTAssertEqual(Darwin.chflags(lockedURL.path, UInt32(UF_IMMUTABLE)), 0)

        try takeInTheStagedFolder()

        let blobURL: URL = journal().blobURL(sha: sha(of: try XCTUnwrap(files[lockedPath])))
        var status: stat = stat()
        XCTAssertEqual(lstat(blobURL.path, &status), 0, "the locked file's content is not held")
        XCTAssertEqual(status.st_mode & 0o7777, 0o644)
        XCTAssertEqual(status.st_flags, 0)
        XCTAssertEqual(getxattr(blobURL.path, "ca.plantoir.test", nil, 0, 0, 0), -1, "the kept file carries the file's attributes")
        XCTAssertEqual(try Data(contentsOf: blobURL), files[lockedPath])
        XCTAssertNoThrow(try FileManager.default.removeItem(at: blobURL))
    }

    // MARK: - A plain copy where a clone is refused

    /// 4. Where the disk refuses a clone (the seam answers `EXDEV`, as
    /// another volume does), every file is still kept, by a plain copy:
    /// the same bytes under the same name, on blocks of its own, and the
    /// step is recorded exactly as with clones.
    func testWhereACloneIsRefusedTheFileIsCopied() throws {
        let files: [String: Data] = try buildTheStagedFolder()
        let refusedFiles: UndoSeam<[URL]> = UndoSeam([])
        UndoKillPoints.cloneIntoTheStoreRefused = { url in
            refusedFiles.change { (all: inout [URL]) in
                all.append(url)
            }
            return EXDEV
        }

        try takeInTheStagedFolder()

        XCTAssertEqual(refusedFiles.value.count, files.count, "a clone was not tried for every file")
        let records: [Int: UndoStepRecord] = try journal().read().records
        XCTAssertEqual(records.count, 1)
        for (path, data) in files {
            let blobURL: URL = journal().blobURL(sha: sha(of: data))
            XCTAssertEqual(try Data(contentsOf: blobURL), data, "the content of \(path) is not held")
            let fileBlock: Int64 = try XCTUnwrap(firstBlockOnDisk(of: place.appendingPathComponent(path)))
            let blobBlock: Int64 = try XCTUnwrap(firstBlockOnDisk(of: blobURL))
            XCTAssertNotEqual(blobBlock, fileBlock, "a refused clone was not copied")
        }
        let leftovers: [String] = try FileManager.default.subpathsOfDirectory(atPath: listFolder.path)
        for leftover in leftovers {
            XCTAssertFalse(leftover.contains(".tmp-"), "a half-made blob was left: \(leftover)")
        }
    }
}
