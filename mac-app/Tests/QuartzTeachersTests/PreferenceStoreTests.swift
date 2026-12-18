import Foundation
import Observation
import XCTest
@testable import QuartzTeachers

/// Preferences are named, never shared, off the main actor (#1094 P2).
///
/// `UserDefaults` is not `Sendable`, so no instance is kept where another
/// thread can reach it. Undo, Redo and recovery name their store
/// (`PreferenceStore`) and resolve it at each read and write. These tests pin
/// what that resolution must give: in a teacher's run, the very object the
/// windows read; in a state-folder run, the same storage and never the real
/// one; and that Settings shows a change made through any instance of its
/// store.
@MainActor
final class PreferenceStoreTests: XCTestCase {

    // MARK: - Functions

    /// With no state folder (a teacher's app, and the unit suite), a thread
    /// that is not the main thread resolves the app's store to the same
    /// object the windows read, so an Undo made off the main actor writes
    /// exactly what Settings reads.
    func testOffTheMainActorTheAppsStoreIsTheVeryObjectTheWindowsRead() {
        XCTAssertNil(RealHome.stateDirectory, "the unit suite runs with no state folder")
        let resolvedOnTheThread: LockedValue<ObjectIdentifier?> = LockedValue(nil)
        let wasOffTheMainThread: LockedValue<Bool> = LockedValue(false)
        let answered: XCTestExpectation = expectation(description: "the thread resolved the store")
        let thread: Thread = Thread {
            let resolved: UserDefaults = PlantoirDefaults.defaultsOffTheMainActor(.theApps)
            resolvedOnTheThread.value = ObjectIdentifier(resolved)
            wasOffTheMainThread.value = !Thread.isMainThread
            answered.fulfill()
        }
        thread.start()
        wait(for: [answered], timeout: 10)

        XCTAssertTrue(wasOffTheMainThread.value)
        XCTAssertEqual(resolvedOnTheThread.value, ObjectIdentifier(PlantoirDefaults.shared))
        XCTAssertEqual(resolvedOnTheThread.value, ObjectIdentifier(UserDefaults.standard))
    }

    /// With a state folder (a UI test's launch, a marketing capture), the
    /// app's store off the main actor is the state folder's own preferences
    /// file in `/private/tmp`: a value written through it is read by a fresh
    /// instance of that path suite, and the real store never sees it.
    func testWithAStateFolderTheAppsStoreIsTheStateFoldersOwnPreferences() throws {
        let stateFolder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("PreferenceStoreTests-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: stateFolder, withIntermediateDirectories: true)
        let path: String = PlantoirDefaults.preferencesPath(inStateDirectory: stateFolder)
        let preferencesFolder: URL = URL(fileURLWithPath: path).deletingLastPathComponent()
        defer {
            if let store = UserDefaults(suiteName: path) {
                store.removePersistentDomain(forName: path)
            }
            try? FileManager.default.removeItem(at: preferencesFolder)
            try? FileManager.default.removeItem(at: stateFolder)
        }
        let key: String = "PreferenceStoreTests-\(UUID().uuidString)"

        let resolved: UserDefaults = PlantoirDefaults.defaultsOffTheMainActor(.theApps, stateDirectory: stateFolder)
        resolved.set("written", forKey: key)

        let fresh: UserDefaults = try XCTUnwrap(UserDefaults(suiteName: path))
        XCTAssertEqual(fresh.string(forKey: key), "written", "the same storage as the state folder's path suite")
        XCTAssertNil(UserDefaults.standard.object(forKey: key), "the real store is never touched")
        XCTAssertFalse(
            FileManager.default.fileExists(
                atPath: stateFolder.appendingPathComponent("Library/Preferences/" + PlantoirDefaults.locationNoteName).path
            ),
            "resolving off the main actor writes nothing beside the store"
        )
    }

    /// A Settings choice undone or redone through another instance of its
    /// store, on another thread, is shown by Settings: it follows every
    /// store's change notice and reads its own store again.
    func testSettingsShowsAChangeWrittenThroughAnotherInstanceOfItsStore() throws {
        let suiteName: String = "PreferenceStoreTests-\(UUID().uuidString)"
        defer {
            UserDefaults.standard.removePersistentDomain(forName: suiteName)
        }
        let settings: AppSettings = AppSettings(store: .suite(name: suiteName), windows: { UndoMenuWindows.none })
        XCTAssertEqual(settings.previewOpensAt, .frontPage, "nothing stored is the front page")

        let shown: XCTestExpectation = expectation(description: "Settings shows the new choice")
        withObservationTracking {
            _ = settings.previewOpensAt
        } onChange: {
            shown.fulfill()
        }
        let written: LockedValue<Bool> = LockedValue(false)
        let writeReturned: XCTestExpectation = expectation(description: "the write returned")
        let places: UndoAppPreferences = UndoAppPreferences(store: .suite(name: suiteName))
        let thread: Thread = Thread {
            let target: String = "preference:" + AppSettings.previewOpensAtKey
            written.value = places.write(target, .string(PreviewOpensAt.lastViewed.rawValue))
            writeReturned.fulfill()
        }
        thread.start()
        wait(for: [shown, writeReturned], timeout: 10)

        XCTAssertTrue(written.value)
        XCTAssertEqual(settings.previewOpensAt, .lastViewed)
    }
}
