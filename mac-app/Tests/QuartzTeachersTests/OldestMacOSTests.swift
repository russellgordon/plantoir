import XCTest

/// Plantoir opens on macOS 15.7.7 or later (#966, Russell's rulings 98 and
/// 101), and the website says the same as the app.
final class OldestMacOSTests: XCTestCase {

    // MARK: - Stored properties

    /// The oldest macOS Plantoir opens on, and is tested on.
    static let oldestMacOS: String = "15.7.7"

    // MARK: - Functions

    /// The test host IS the built app, so this is the number macOS reads
    /// before opening it, and the one the update feed takes at a cut.
    func testTheAppAsksForTheOldestMacOS() {
        let asked: String? = Bundle.main.object(forInfoDictionaryKey: "LSMinimumSystemVersion") as? String
        XCTAssertEqual(asked, OldestMacOSTests.oldestMacOS)
    }

    func testTheWebsiteNamesTheSameMacOS() throws {
        let repository: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
        for page in ["website/site.json", "website/pages/features.html", "website/pages/support.html"] {
            let text: String = try String(contentsOf: repository.appendingPathComponent(page), encoding: .utf8)
            XCTAssertTrue(text.contains("macOS \(OldestMacOSTests.oldestMacOS) or later"), page)
            XCTAssertFalse(text.contains("macOS 15 or later"), page)
        }
    }

    /// The address the notice for an older macOS is to open.
    func testTheSupportPageHasAPlaceToPointAt() throws {
        let page: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("website/pages/support.html")
        let text: String = try String(contentsOf: page, encoding: .utf8)
        XCTAssertTrue(text.contains("<h2 id=\"what-you-need\">What you need</h2>"))
    }
}
