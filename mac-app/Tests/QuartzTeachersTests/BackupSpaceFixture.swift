import XCTest
@testable import QuartzTeachers

/// What the tests of the limit on backup space (#1063) share: a working
/// folder of their own, backups that are sparse files, and a folder standing
/// in for the Trash. Never the real Trash or a real working folder.
@MainActor
class BackupSpaceTestCase: XCTestCase {

    // MARK: - Stored properties

    var rootURL: URL = FileManager.default.temporaryDirectory

    private var trailBefore: ProblemReportStore?

    private var other: Process?

    // MARK: - Computed properties

    var courses: URL {
        return rootURL.appendingPathComponent("courses", isDirectory: true)
    }

    var trash: URL {
        return rootURL.appendingPathComponent("Trash", isDirectory: true)
    }

    var activityFolder: URL {
        return WorkLeaseFiles.activityDirectory(coursesDirectory: courses)
    }

    // MARK: - Setting up

    override func setUp() async throws {
        try await super.setUp()
        rootURL = FileManager.default.temporaryDirectory
            .appendingPathComponent("BackupSpace-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: courses, withIntermediateDirectories: true)
        UndoTrashLocation.override = UndoFolderTrash(folder: trash)
        UndoJournalLocation.folderOverride = rootURL.appendingPathComponent("undo-list", isDirectory: true)
        trailBefore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: rootURL.appendingPathComponent("trail"))
        CourseActivity.reset()
    }

    override func tearDown() async throws {
        if let other, other.isRunning {
            other.terminate()
            other.waitUntilExit()
        }
        other = nil
        await SharedMediaSweeping.lastStarted?.value
        BackupSpaceKeeper.onceMeasuredForTests = nil
        AssistMCPServer.isServing = false
        AssistActivity.store.active = nil
        AssistActivity.store.heldBackups = nil
        CourseActivity.reset()
        UndoTrashLocation.override = nil
        UndoJournalLocation.folderOverride = nil
        if let trailBefore {
            ActivityTrail.store = trailBefore
        }
        try? FileManager.default.removeItem(at: rootURL)
        try await super.tearDown()
    }

    // MARK: - Functions

    /// One backup of the assistant's, `day` September 2026 at noon.
    func makeAssistants(day: Int, course: String = "ICS3U", megabytes: UInt64) throws -> URL {
        let twoDigits: String = day < 10 ? "0\(day)" : "\(day)"
        return try makeBackup(
            "\(course)_backup_2026-09-\(twoDigits)_120000_assistant-section1.zip", course: course, megabytes: megabytes
        )
    }

    func makeBackup(_ name: String, course: String, megabytes: UInt64) throws -> URL {
        let folder: URL = courses.appendingPathComponent("_backups/\(course)", isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let url: URL = folder.appendingPathComponent(name)
        XCTAssertTrue(FileManager.default.createFile(atPath: url.path, contents: nil))
        let handle: FileHandle = try FileHandle(forWritingTo: url)
        try handle.truncate(atOffset: megabytes * 1_000_000)
        try handle.close()
        return url
    }

    /// Settings of the test's own, 1 GB; `told` is whether the one alert was
    /// answered already.
    func makeSettings(told: Bool = true) -> AppSettings {
        let settings: AppSettings = AppSettings(store: .suite(name: "BackupSpace-\(UUID().uuidString)"))
        settings.hasBeenToldAboutBackupSpace = told
        return settings
    }

    /// Starts the pass after one of the assistant's copies.
    func startPass(after url: URL, settings: AppSettings) -> Task<BackupSpaceKeeper.Outcome, Never> {
        return BackupSpaceKeeper.start(
            after: url, for: .assistant(sectionNumber: 1), coursesDirectoryURL: courses, settings: settings
        )
    }

    func isThere(_ url: URL) -> Bool {
        return FileManager.default.fileExists(atPath: url.path)
    }

    func isInTheTrash(_ url: URL) -> Bool {
        return isThere(trash.appendingPathComponent(url.lastPathComponent))
    }

    /// A window's model on the test's folder, until the test ends.
    func openAWindow() -> WorkspaceModel {
        let model: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        model.chooseWorkspace(at: rootURL)
        WorkspaceModel.registerWindowModel(model)
        addTeardownBlock { @MainActor in
            WorkspaceModel.unregisterWindowModel(model)
        }
        return model
    }

    /// A step on the working folder's Undo list that names `zip`.
    func recordAStep(naming zip: URL) throws {
        guard case .file(let identity) = UndoFileIdentity.read(atPath: zip.path) else {
            return XCTFail("the zip's identity did not read")
        }
        let sha: String = UndoHash.sha256(of: Data("a listing".utf8))
        var op: UndoOp = UndoOp(kind: UndoOpKind.removeTree.rawValue, path: "courses/ICS3U")
        op.listingSha = sha
        op.blobs = [sha]
        op.heldBy = UndoHeldBy(
            zip: "courses/_backups/ICS3U/" + zip.lastPathComponent, identity: identity, inZip: "ICS3U"
        )
        let journal: UndoJournal = try UndoJournalLocation.standardJournal(forWorkingFolderAt: rootURL)
        let folderID: String = try FolderIdentityFile.identifier(forWorkingFolder: rootURL)
        try journal.withLock { writer in
            let step: UndoStep = UndoStep(
                seq: 1, madeAt: "2026-12-16T00:00:00Z", action: UndoAction(key: "removeCourse", arguments: [:]),
                madeBy: "menu", workingFolder: UndoWorkingFolder(id: folderID, pathAtTheTime: rootURL.path), course: "ICS3U",
                section: nil, actionClass: "A", holds: "course", ops: [op]
            )
            try writer.append(UndoEventLine(seq: 1, event: .begin, step: step, process: journal.process))
            try writer.append(UndoEventLine(seq: 1, event: .applied))
            try writer.sync()
        }
    }

    /// Another program, a real process the liveness reader can see.
    func otherProgram() throws -> Int32 {
        if let other {
            return other.processIdentifier
        }
        let process: Process = Process()
        process.executableURL = URL(fileURLWithPath: "/bin/sleep")
        process.arguments = ["120"]
        try process.run()
        other = process
        return process.processIdentifier
    }

    func writeOthers(_ name: String, _ text: String) throws {
        try FileManager.default.createDirectory(at: activityFolder, withIntermediateDirectories: true)
        try Data(text.utf8).write(to: activityFolder.appendingPathComponent(name))
    }

    func writeOthersLease(kind: String, taken: String) throws {
        let pid: Int32 = try otherProgram()
        let start: String = ProcessLiveness.startTime(ofProcess: pid) ?? ""
        try writeOthers(
            WorkLeaseFiles.fileName(courseCode: "ICS3U", kind: kind, pid: pid), "\(pid)\nsleep\n\(taken)\n\(start)\n"
        )
    }

    func spaceLimit() throws -> [String: Any] {
        return try XCTUnwrap(try backupsContract()["spaceLimit"] as? [String: Any])
    }

    func backupsContract() throws -> [String: Any] {
        let url: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts/course-management.json")
        let whole: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any]
        )
        return try XCTUnwrap(whole["backups"] as? [String: Any])
    }
}
