import XCTest
@testable import QuartzTeachers

/// What Archived shows: a group Remove Group took there holds its courses,
/// and every other archive is a row of its own (#1002, Russell's ruling 23;
/// `contracts/shared-rules.json` → `referenceCourses.groups.archived`).
@MainActor
final class ArchivedShelfTests: XCTestCase {

    // MARK: - Functions: helpers

    static func archivedRules() throws -> [String: Any] {
        return try XCTUnwrap(try ReferenceShelfTests.groupRules()["archived"] as? [String: Any])
    }

    /// The archive a case tells of, `place` rows below the newest.
    private func item(_ told: [String: Any], place: Int) throws -> ArchivedItem {
        let folder: String = try XCTUnwrap(told["folder"] as? String)
        return ArchivedItem(
            courseCode: folder,
            sectionNumber: told["section"] as? Int,
            archivedAt: Date(timeIntervalSince1970: 1_800_000_000 - Double(place) * 60),
            fileURL: URL(fileURLWithPath: "/courses/_backups/\(folder)/\(folder)-\(place).zip")
        )
    }

    private func spelled(_ item: ArchivedItem) -> String {
        if let section = item.sectionNumber {
            return "\(item.courseCode) section \(section)"
        }
        return item.courseCode
    }

    // MARK: - Functions: tests

    func testEveryShownCaseIsDrawnAsTheContractSays() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try ArchivedShelfTests.archivedRules()["shownCases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 4, "a case was added or lost; the README census counts them")
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let entries: [String: [String: String]] = try XCTUnwrap(testCase["archivedGroups"] as? [String: [String: String]])
            var items: [ArchivedItem] = []
            var archivedGroups: [String: ReferenceShelf.MadeGroup] = [:]
            var archivedFolders: Set<String> = []
            for told in try XCTUnwrap(testCase["archives"] as? [[String: Any]]) {
                let archive: ArchivedItem = try item(told, place: items.count)
                items.append(archive)
                archivedFolders.insert(archive.courseCode)
                if let entry = entries[archive.courseCode] {
                    archivedGroups[archive.fileURL.lastPathComponent] = ReferenceShelf.MadeGroup(
                        id: try XCTUnwrap(entry["id"]), name: try XCTUnwrap(entry["name"])
                    )
                }
            }
            for (folder, entry) in entries where !archivedFolders.contains(folder) {
                archivedGroups["\(folder)-gone.zip"] = ReferenceShelf.MadeGroup(
                    id: try XCTUnwrap(entry["id"]), name: try XCTUnwrap(entry["name"])
                )
            }

            var shown: [Any] = []
            for row in ArchivedShelf.rows(of: items, archivedGroups: archivedGroups) {
                switch row {
                case .item(let archive):
                    shown.append(spelled(archive))
                case .group(let group):
                    var holds: [String] = []
                    for archive in group.items {
                        holds.append(spelled(archive))
                    }
                    shown.append(["id": group.id, "title": group.title, "holds": holds] as [String: Any])
                }
            }
            XCTAssertEqual(shown as NSArray, try XCTUnwrap(testCase["expect"] as? NSArray), name)
        }
    }

    /// An archived section is never drawn inside a group, whatever the file
    /// says of its archive: a group holds whole courses.
    func testASectionsArchiveIsNeverInAGroup() throws {
        let section: ArchivedItem = try item(["folder": "ICS3U-2025", "section": 1], place: 0)
        let rows: [ArchivedShelf.Row] = ArchivedShelf.rows(
            of: [section], archivedGroups: [section.fileURL.lastPathComponent: ReferenceShelf.MadeGroup(id: "g-1", name: "Robotics")]
        )
        XCTAssertEqual(rows, [.item(section)])
    }

    func testASelectedArchivedGroupIsRememberedAsACourseIs() {
        let selection: SidebarSelection = .archivedGroup("g-3f9a1c2e")
        XCTAssertEqual(SidebarSelection.fromStorageValue(selection.storageValue), selection)
        XCTAssertNil(SidebarSelection.fromStorageValue("archivedGroup"))
    }

    /// Which groups in Archived are open comes back with the window.
    func testTheOpenGroupsAreRememberedWithTheWindow() throws {
        let folder: URL = FileManager.default.temporaryDirectory.appendingPathComponent("archived-open-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: folder) }
        let defaults: UserDefaults = TestDefaults.make()
        let model: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        model.workspaceURL = folder
        model.expandedArchivedGroups = ["g-2", "g-1"]
        WorkspaceModel.registerWindowModel(model)
        defer { WorkspaceModel.unregisterWindowModel(model) }
        WorkspaceModel.rememberOpenFolders(defaults: defaults)

        WindowFolderMemory.resetForLoading()
        WindowFolderMemory.systemRestoresWindowsOverride = true
        defer { WindowFolderMemory.systemRestoresWindowsOverride = nil }
        var remembered: WindowFolderMemory.Entry? = nil
        while let entry = WindowFolderMemory.claimNextEntry(defaults: defaults) {
            if entry.path == folder.path {
                remembered = entry
            }
        }
        XCTAssertEqual(remembered?.expandedArchivedGroups, ["g-1", "g-2"])
    }
}
