import XCTest
@testable import QuartzTeachers

/// The stores tests use in place of the app's own: where they are kept, and
/// that they go when their test ends (#1270).
@MainActor
final class TestDefaultsTests: XCTestCase {

    // MARK: - Functions

    /// A store is a file of its own under `/private/tmp`, in this run's
    /// folder, so nothing lands beside the real settings.
    func testAStoreIsKeptOutsideTheRealSettings() throws {
        let name: String = TestDefaults.makeStoreName()
        TestDefaults.open(.suite(name: name)).set("written", forKey: "aSetting")

        XCTAssertEqual(TestDefaults.open(.suite(name: name)).string(forKey: "aSetting"), "written")
        XCTAssertTrue(name.hasPrefix(PlantoirDefaults.honouredParent + "/plantoir-test-stores-"), name)
        XCTAssertTrue(
            FileManager.default.fileExists(atPath: TestDefaults.file(ofStoreNamed: name).path),
            "the store was not written to its own file"
        )
    }

    /// A store named by hand is refused where it is opened, by the helper and
    /// by the app's own resolver, whatever the variable it came through.
    func testAStoreNamedByHandIsRefused() {
        let byHand: String = "MyTests-" + UUID().uuidString
        XCTAssertFalse(TestDefaults.isOneOfThisRuns(byHand))
        XCTAssertFalse(PlantoirDefaults.isKeptApart(suiteName: byHand))
        let fromTheHelper: String = TestDefaults.makeStoreName()
        XCTAssertTrue(TestDefaults.isOneOfThisRuns(fromTheHelper))
        XCTAssertTrue(PlantoirDefaults.isKeptApart(suiteName: fromTheHelper))
    }

    /// The suite may not change the app's own store; a teacher always may,
    /// and a test may change a store of its own.
    func testOnlyATestIsRefusedTheAppsOwnStore() {
        let own: UserDefaults = TestDefaults.make()
        XCTAssertTrue(PlantoirDefaults.mayChange(own))
        XCTAssertTrue(PlantoirDefaults.mayChange(own, isInsideTestBundle: true))
        // Compared, never read or written.
        XCTAssertFalse(PlantoirDefaults.mayChange(PlantoirDefaults.shared))
        XCTAssertTrue(PlantoirDefaults.mayChange(PlantoirDefaults.shared, isInsideTestBundle: false))
    }

    /// What the suite does as each test finishes: the store is cleared and
    /// its file is gone, though a handle on it is still held.
    func testAStoreIsGoneWhenItsTestEnds() throws {
        let sweeper: TemporaryFolderSweeper = try XCTUnwrap(TemporaryFolderSweeper.shared, "nothing clears up after the tests")
        let name: String = TestDefaults.makeStoreName()
        let file: URL = TestDefaults.file(ofStoreNamed: name)
        let held: UserDefaults = TestDefaults.open(.suite(name: name))
        held.set("written", forKey: "aSetting")
        XCTAssertTrue(FileManager.default.fileExists(atPath: file.path), "the store was never written, so nothing was checked")

        sweeper.testCaseDidFinish(self)

        XCTAssertFalse(FileManager.default.fileExists(atPath: file.path), "the store's file was left behind")
        XCTAssertNil(held.string(forKey: "aSetting"), "the store was not cleared")
        XCTAssertEqual(TestDefaults.pendingNames.value, [], "a store is still waiting to be removed")
    }

    /// The pane Settings opens on is chosen in the store handed in (#1270).
    func testAPaneIsChosenInTheStoreHandedIn() {
        let defaults: UserDefaults = TestDefaults.make()
        SettingsPane.select(.backups, in: defaults)
        XCTAssertEqual(defaults.string(forKey: SettingsPane.storageKey), SettingsPane.backups.rawValue)
    }
}
