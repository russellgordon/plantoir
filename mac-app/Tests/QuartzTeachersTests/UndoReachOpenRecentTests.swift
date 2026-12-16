import XCTest
@testable import QuartzTeachers

/// #899 u7-18: a step's working folder is looked for first at the path the
/// step was made at and then, when it is not there, in File ▸ Open Recent:
/// reached only when exactly ONE recent folder carries the step's id
/// (`shared-rules.json` → `undo.reachCases`, ruling 10, the sweep's F7).
final class UndoReachOpenRecentTests: XCTestCase {

    // MARK: - Stored properties

    var scratch: URL!

    // MARK: - Set up

    override func setUpWithError() throws {
        scratch = FileManager.default.temporaryDirectory
            .appendingPathComponent("UndoReachOpenRecentTests-" + UUID().uuidString, isDirectory: true)
        try FileManager.default.createDirectory(at: scratch, withIntermediateDirectories: true)
    }

    override func tearDownWithError() throws {
        try? FileManager.default.removeItem(at: scratch)
    }

    // MARK: - Functions

    /// A working folder at `name` under the scratch folder, with no id yet.
    func makeFolder(_ name: String) throws -> URL {
        let folder: URL = scratch.appendingPathComponent(name, isDirectory: true)
        try FileManager.default.createDirectory(
            at: folder.appendingPathComponent("courses/.internal", isDirectory: true),
            withIntermediateDirectories: true
        )
        return folder
    }

    /// Gives `folder` the id `source` carries, as a Finder duplicate does.
    func copyIdentity(from source: URL, to folder: URL) throws {
        try FileManager.default.copyItem(
            at: FolderIdentityFile.fileURL(forWorkingFolder: source),
            to: FolderIdentityFile.fileURL(forWorkingFolder: folder)
        )
    }

    /// The step's folder: made at `made`, its id the one it carries now.
    func stepFolder(madeAt made: URL) throws -> UndoWorkingFolder {
        let id: String = try FolderIdentityFile.identifier(forWorkingFolder: made)
        return UndoWorkingFolder(id: id, pathAtTheTime: made.path)
    }

    /// Every `undo.reachCases` row, replayed on real folders.
    func testEveryReachCase() throws {
        let cases: [[String: Any]] = try XCTUnwrap(UndoContractReplay.undoBlock()["reachCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 8)
        var failures: [String] = []
        var number: Int = 0
        for testCase in cases {
            number += 1
            let name: String = testCase["name"] as? String ?? "?"
            let caseFolder: URL = scratch.appendingPathComponent("case" + String(number), isDirectory: true)
            try FileManager.default.createDirectory(at: caseFolder, withIntermediateDirectories: true)

            // The step was made at `made`, which carried the id then.
            let made: URL = caseFolder.appendingPathComponent("Made Here", isDirectory: true)
            try FileManager.default.createDirectory(
                at: made.appendingPathComponent("courses/.internal", isDirectory: true),
                withIntermediateDirectories: true
            )
            let step: UndoWorkingFolder = try stepFolder(madeAt: made)
            // The step's id is kept beside, so it can be copied after `made` changes.
            let idKeeper: URL = caseFolder.appendingPathComponent("Keeper", isDirectory: true)
            try FileManager.default.createDirectory(
                at: idKeeper.appendingPathComponent("courses/.internal", isDirectory: true),
                withIntermediateDirectories: true
            )
            try copyIdentity(from: made, to: idKeeper)

            let atThePath: String = testCase["atThePath"] as? String ?? "?"
            if atThePath == "nothing" {
                try FileManager.default.removeItem(at: made)
            } else if atThePath == "otherId" {
                try FileManager.default.removeItem(at: FolderIdentityFile.fileURL(forWorkingFolder: made))
                _ = try FolderIdentityFile.identifier(forWorkingFolder: made)
            }

            var recents: [RememberedFolder] = []
            let rows: [[String: Any]] = testCase["recents"] as? [[String: Any]] ?? []
            var index: Int = 0
            for row in rows {
                let carries: String = row["carries"] as? String ?? "?"
                let movedAfterOpening: Bool = row["movedAfterOpening"] as? Bool ?? false
                let inTrash: Bool = row["inTrash"] as? Bool ?? false
                let opened: URL = caseFolder.appendingPathComponent("Recent " + String(index), isDirectory: true)
                try FileManager.default.createDirectory(
                    at: opened.appendingPathComponent("courses/.internal", isDirectory: true),
                    withIntermediateDirectories: true
                )
                if carries == "sameId" {
                    try copyIdentity(from: idKeeper, to: opened)
                } else {
                    _ = try FolderIdentityFile.identifier(forWorkingFolder: opened)
                }
                let entry: RememberedFolder = RememberedFolder.make(for: opened)
                if movedAfterOpening {
                    let movedTo: URL = caseFolder.appendingPathComponent("Moved " + String(index), isDirectory: true)
                    try FileManager.default.moveItem(at: opened, to: movedTo)
                }
                if inTrash {
                    let trash: URL = caseFolder.appendingPathComponent(".Trash", isDirectory: true)
                    try FileManager.default.createDirectory(at: trash, withIntermediateDirectories: true)
                    try FileManager.default.moveItem(at: opened, to: trash.appendingPathComponent("Recent " + String(index)))
                }
                recents.append(entry)
                index += 1
            }

            let found: URL? = UndoReach.root(for: step, recents: recents)
            let reached: String = testCase["reached"] as? String ?? "?"
            var expected: String?
            if reached == "atThePath" {
                expected = made.path
            } else if reached.hasPrefix("recent ") {
                let which: Int = Int(reached.dropFirst("recent ".count)) ?? -1
                let row: [String: Any] = rows[which]
                if row["movedAfterOpening"] as? Bool ?? false {
                    expected = caseFolder.appendingPathComponent("Moved " + String(which), isDirectory: true).path
                } else {
                    expected = caseFolder.appendingPathComponent("Recent " + String(which), isDirectory: true).path
                }
            }
            if let expected {
                if found == nil || !FolderIdentity.isSameFolder(found!.path, expected) {
                    failures.append("'" + name + "': reached " + (found?.path ?? "none") + ", not " + expected)
                }
            } else if found != nil {
                failures.append("'" + name + "': reached " + found!.path + ", not none")
            }
        }
        XCTAssertEqual(failures, [])
    }

    /// The brief's five, by name, so a red one says what it is.
    func testAMovedFolderIsFoundThroughARecentEntry() throws {
        let made: URL = try makeFolder("Made")
        let step: UndoWorkingFolder = try stepFolder(madeAt: made)
        let moved: URL = scratch.appendingPathComponent("Moved", isDirectory: true)
        try FileManager.default.moveItem(at: made, to: moved)
        let found: URL? = UndoReach.root(for: step, recents: [RememberedFolder(path: moved.path, bookmark: nil)])
        XCTAssertEqual(found?.standardizedFileURL.path, moved.standardizedFileURL.path)
    }

    func testARecentFolderWithAnotherIdIsNotReached() throws {
        let made: URL = try makeFolder("Made")
        let step: UndoWorkingFolder = try stepFolder(madeAt: made)
        try FileManager.default.removeItem(at: made)
        let other: URL = try makeFolder("Other")
        _ = try FolderIdentityFile.identifier(forWorkingFolder: other)
        XCTAssertNil(UndoReach.root(for: step, recents: [RememberedFolder(path: other.path, bookmark: nil)]))
    }

    func testTwoRecentFoldersWithTheIdAreNotReached() throws {
        let made: URL = try makeFolder("Made")
        let step: UndoWorkingFolder = try stepFolder(madeAt: made)
        let first: URL = try makeFolder("First")
        let second: URL = try makeFolder("Second")
        try copyIdentity(from: made, to: first)
        try copyIdentity(from: made, to: second)
        try FileManager.default.removeItem(at: made)
        let recents: [RememberedFolder] = [
            RememberedFolder(path: first.path, bookmark: nil),
            RememberedFolder(path: second.path, bookmark: nil),
        ]
        XCTAssertNil(UndoReach.root(for: step, recents: recents))
    }

    func testTheOriginalPathWinsOverARecent() throws {
        let made: URL = try makeFolder("Made")
        let step: UndoWorkingFolder = try stepFolder(madeAt: made)
        let copy: URL = try makeFolder("Copy")
        try copyIdentity(from: made, to: copy)
        let found: URL? = UndoReach.root(for: step, recents: [RememberedFolder(path: copy.path, bookmark: nil)])
        XCTAssertEqual(found?.standardizedFileURL.path, made.standardizedFileURL.path)
    }

    func testAnEmptyRecentListIsNotReached() throws {
        let made: URL = try makeFolder("Made")
        let step: UndoWorkingFolder = try stepFolder(madeAt: made)
        let moved: URL = scratch.appendingPathComponent("Moved", isDirectory: true)
        try FileManager.default.moveItem(at: made, to: moved)
        XCTAssertNil(UndoReach.root(for: step, recents: []))
    }

    /// The one-argument form every caller uses reads the menu's own list,
    /// and reads it from a thread that is not the main actor.
    func testTheCallersFormReadsOpenRecentOffTheMainActor() async throws {
        let made: URL = try makeFolder("Made")
        let step: UndoWorkingFolder = try stepFolder(madeAt: made)
        let moved: URL = scratch.appendingPathComponent("Moved", isDirectory: true)
        try FileManager.default.moveItem(at: made, to: moved)
        let entry: RememberedFolder = RememberedFolder(path: moved.path, bookmark: nil)
        await MainActor.run {
            RecentWorkingFolders.shared.replaceEntriesForTests([entry])
        }
        let found: URL? = await Task.detached {
            return UndoReach.root(for: step)
        }.value
        await MainActor.run {
            RecentWorkingFolders.shared.replaceEntriesForTests([])
        }
        XCTAssertEqual(found?.standardizedFileURL.path, moved.standardizedFileURL.path)
    }
}
