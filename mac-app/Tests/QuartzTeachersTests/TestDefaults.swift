import Foundation
@testable import QuartzTeachers

/// A throwaway preferences store for tests.
///
/// Tests used to call `chooseWorkspace(at:)` with temporary fixture folders,
/// and those writes landed in the app's real preferences — so after a test
/// run the app launched pointing at a folder that had just been deleted, and
/// looked as though it had forgotten its working folder.
///
/// **Each store is a file in this run's own folder under `/private/tmp`,
/// never in `~/Library/Preferences`, and it goes when its test ends (#1270).**
/// A store with an ordinary name cannot be cleaned up by the test that made
/// it: the preferences daemon writes its file a second or two later, an
/// empty one even after the store is cleared (measured 2027-01-01), and a
/// million of them had gathered on the developer's Mac. A store named by a
/// path under `/private/tmp` is written at once and stays gone once removed.
enum TestDefaults {

    // MARK: - Stored properties

    /// Where this run keeps its stores. The preferences daemon honours a path
    /// only under `PlantoirDefaults.honouredParent`.
    static let storesFolderForThisRun: URL = URL(
        fileURLWithPath: PlantoirDefaults.honouredParent + "/plantoir-test-stores-" + RealHome.testRunIdentifier,
        isDirectory: true
    )

    /// The stores to remove when the running test finishes, under a lock: a
    /// test may make one from any thread.
    static let pendingNames: LockedValue<[String]> = LockedValue([])

    // MARK: - Functions

    /// A fresh store of the test's own, opened.
    static func make() -> UserDefaults {
        return open(makeStore())
    }

    /// A fresh store of the test's own, named so the code under test
    /// resolves it itself (#1094 P2): `AppSettings(store:)` and
    /// `UndoAppPreferences(store:)` take a name, never an instance.
    static func makeStore() -> PreferenceStore {
        return PreferenceStore.suite(name: makeStoreName())
    }

    /// The name alone, for a test that builds its `PreferenceStore` itself.
    /// Call it while the test runs (`setUp` or later), never in a property's
    /// initial value: XCTest makes every test object before the first test.
    static func makeStoreName() -> String {
        let name: String = storesFolderForThisRun.appendingPathComponent(UUID().uuidString).path
        pendingNames.change { (all: inout [String]) -> Void in
            all.append(name)
        }
        return name
    }

    /// The test's own handle on a store `makeStore()` named, to set or read
    /// a value beside the code under test. A write through it is read at
    /// once through every other instance of the same suite.
    static func open(_ store: PreferenceStore) -> UserDefaults {
        switch store {
        case .theApps:
            preconditionFailure("a test never opens the app's own store")
        case .suite(let name):
            precondition(isOneOfThisRuns(name), "a test store comes from makeStore() or makeStoreName(): \(name)")
            guard let defaults = UserDefaults(suiteName: name) else {
                preconditionFailure("a test store could not be opened: \(name)")
            }
            return defaults
        }
    }

    /// Whether a name came from `makeStoreName()`: any other is never removed,
    /// and an ordinary one is a file in `~/Library/Preferences`.
    static func isOneOfThisRuns(_ name: String) -> Bool {
        return name.hasPrefix(storesFolderForThisRun.path + "/")
    }

    /// The file a store is kept in.
    static func file(ofStoreNamed name: String) -> URL {
        return URL(fileURLWithPath: name + ".plist")
    }

    /// Clears a store and removes its file.
    static func removeStore(named name: String) {
        UserDefaults(suiteName: name)?.removePersistentDomain(forName: name)
        try? FileManager.default.removeItem(at: file(ofStoreNamed: name))
    }

    /// Removes every store made since the last test finished. Called by
    /// `TemporaryFolderSweeper` as each test finishes.
    static func removeStoresThisTestMade() {
        var names: [String] = []
        pendingNames.change { (all: inout [String]) -> Void in
            names = all
            all = []
        }
        for name in names {
            removeStore(named: name)
        }
    }
}
