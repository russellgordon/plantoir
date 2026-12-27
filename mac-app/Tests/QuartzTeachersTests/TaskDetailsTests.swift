import SwiftUI
import XCTest
@testable import QuartzTeachers

/// The button over what a task printed: "Show Details" and "Hide Details"
/// everywhere (Russell's ruling 269.3; `contracts/shared-rules.json` →
/// `taskDetails`).
@MainActor
final class TaskDetailsTests: XCTestCase {

    // MARK: - Functions

    func testTheWordsAreTheContractsOwn() throws {
        let words: [String: Any] = try XCTUnwrap(try sharedRules()["taskDetails"] as? [String: Any])
        XCTAssertEqual(words["show"] as? String, TaskDetailsWording.show)
        XCTAssertEqual(words["hide"] as? String, TaskDetailsWording.hide)
        XCTAssertEqual(TaskDetailsButton(isShowingDetails: .constant(false)).title, words["show"] as? String)
        XCTAssertEqual(TaskDetailsButton(isShowingDetails: .constant(true)).title, words["hide"] as? String)
    }

    /// The notice about a synced folder has its own button, and says the same.
    func testTheSyncedFolderNoticeSaysTheSame() {
        XCTAssertEqual(CloudSyncWording.showDetailsButton, TaskDetailsWording.show)
        XCTAssertEqual(CloudSyncWording.hideDetailsButton, TaskDetailsWording.hide)
    }

    /// The form with a small d is nowhere in the app, its comments included.
    func testTheOlderFormIsNowhereInTheApp() throws {
        let app: URL = repository().appendingPathComponent("mac-app/QuartzTeachers", isDirectory: true)
        let files: FileManager.DirectoryEnumerator = try XCTUnwrap(
            FileManager.default.enumerator(at: app, includingPropertiesForKeys: nil)
        )
        var read: Int = 0
        for case let file as URL in files where file.pathExtension == "swift" {
            let source: String = try String(contentsOf: file, encoding: .utf8)
            read += 1
            for older in ["Show details", "Hide details"] {
                XCTAssertFalse(source.contains(older), "\(file.lastPathComponent) says \(older)")
            }
        }
        XCTAssertGreaterThan(read, 100, "the app's source was not read")
    }

    // MARK: - Functions: helpers

    private func repository() -> URL {
        return URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
    }

    private func sharedRules() throws -> [String: Any] {
        let data: Data = try Data(contentsOf: repository().appendingPathComponent("contracts/shared-rules.json"))
        return try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
    }
}
