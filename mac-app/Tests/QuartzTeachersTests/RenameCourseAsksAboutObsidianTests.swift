import XCTest
@testable import QuartzTeachers

/// #1166, ruling 211.16: Rename Course asks to close Obsidian only when the
/// course is open there, in the contract's words
/// (`contracts/course-management.json` → `renamingWhileOpenInObsidian`).
@MainActor
final class RenameCourseAsksAboutObsidianTests: XCTestCase {

    // MARK: - Functions

    func rule() throws -> [String: Any] {
        let file: URL = AssistContractTests.contractsFolder().appendingPathComponent("course-management.json")
        let contract: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: Data(contentsOf: file)) as? [String: Any]
        )
        return try XCTUnwrap(contract["renamingWhileOpenInObsidian"] as? [String: Any])
    }

    func testEveryCaseOfTheContract() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try rule()["cases"] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty)
        for entry in cases {
            let name: String = try XCTUnwrap(entry["name"] as? String)
            var vaults: [String: Any] = [:]
            for vault in try XCTUnwrap(entry["openVaults"] as? [String]) {
                vaults["vault\(vaults.count)"] = ["path": vault, "open": true] as [String: Any]
            }
            let openVaults: [String] = FolderActions.openVaultPaths(
                obsidianRunning: try XCTUnwrap(entry["obsidianRunning"] as? Bool),
                windowCount: 1,
                registryData: try JSONSerialization.data(withJSONObject: ["vaults": vaults])
            )
            let asks: Bool = FolderActions.openVaultWouldBeStranded(
                byMoving: try XCTUnwrap(entry["course"] as? String), openVaultPaths: openVaults
            )
            XCTAssertEqual(asks, try XCTUnwrap(entry["asks"] as? Bool), name)
        }
    }

    func testTheWordsAreTheContracts() throws {
        let wording: [String: Any] = try XCTUnwrap(try rule()["wording"] as? [String: Any])
        let title: String = try XCTUnwrap(wording["title"] as? String)
        XCTAssertEqual(
            CourseRenamer.obsidianHoldTitle(course: "ICS3U"), title.replacingOccurrences(of: "{course}", with: "ICS3U")
        )
        XCTAssertEqual(CourseRenamer.obsidianQuestion(openVaultCount: 1), wording["message"] as? String)
        XCTAssertEqual(CourseRenamer.obsidianQuestion(openVaultCount: 2), wording["messageForSeveralVaults"] as? String)

        let sidebar: String = try String(
            contentsOf: AssistContractTests.contractsFolder().deletingLastPathComponent()
                .appendingPathComponent("mac-app/QuartzTeachers/Views/SidebarView.swift"),
            encoding: .utf8
        )
        let goAhead: String = try XCTUnwrap(wording["goAhead"] as? String)
        XCTAssertTrue(sidebar.contains("Button(\"\(goAhead)\")"))
    }
}
