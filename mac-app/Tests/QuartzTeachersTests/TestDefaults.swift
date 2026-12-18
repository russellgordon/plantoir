import Foundation
@testable import QuartzTeachers

/// A throwaway preferences store for tests.
///
/// Tests used to call `chooseWorkspace(at:)` with temporary fixture folders,
/// and those writes landed in the app's real preferences — so after a test
/// run the app launched pointing at a folder that had just been deleted, and
/// looked as though it had forgotten its working folder.
enum TestDefaults {

    // MARK: - Functions

    static func make() -> UserDefaults {
        let name: String = "test-" + UUID().uuidString
        guard let defaults = UserDefaults(suiteName: name) else {
            return UserDefaults.standard
        }
        defaults.removePersistentDomain(forName: name)
        return defaults
    }

    /// A fresh, cleared store of the test's own, named so the code under test
    /// resolves it itself (#1094 P2): `AppSettings(store:)` and
    /// `UndoAppPreferences(store:)` take a name, never an instance.
    static func makeStore() -> PreferenceStore {
        let name: String = "test-" + UUID().uuidString
        UserDefaults.standard.removePersistentDomain(forName: name)
        return PreferenceStore.suite(name: name)
    }

    /// The test's own handle on a store `makeStore()` named, to set or read
    /// a value beside the code under test. A write through it is read at
    /// once through every other instance of the same suite.
    static func open(_ store: PreferenceStore) -> UserDefaults {
        switch store {
        case .theApps:
            preconditionFailure("a test never opens the app's own store")
        case .suite(let name):
            guard let defaults = UserDefaults(suiteName: name) else {
                preconditionFailure("a test store could not be opened: \(name)")
            }
            return defaults
        }
    }
}
