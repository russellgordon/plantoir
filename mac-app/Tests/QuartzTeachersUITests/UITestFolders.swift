import CryptoKit
import Darwin
import Synchronization
import XCTest

/// The folders a UI test makes, and their removal when the test ends
/// (#978, the UI target).
///
/// A UI test makes two kinds of folder in its runner's temp folder, which
/// is inside the runner's sandbox container
/// (`~/Library/Containers/ca.russellgordon.QuartzTeachersUITests.xctrunner/Data/tmp`):
/// `cq4t-fixture-<UUID>` working folders (`FixtureWorkspace.materialize()`,
/// about 68 MB each once the app has copied its website builder in) and
/// `IsolatedLaunch`'s `plantoir-state-<UUID>` state folders. Until this
/// file, nothing removed either: measured on the main Mac on 2026-11-18,
/// 717 and 151 of them, 1.9 GB.
///
/// **Order, never a delay.** The app under test is a separate process that
/// writes into both folders (the trail, the website builder it mirrors into
/// the working folder) until it ends. So when a test finishes, every copy of
/// the app it launched is quit first, and only when its process has
/// exited are that test's folders removed. If the app will not
/// quit, its folders are left where they are, and the run says so on the
/// console, rather than being removed out from under a running app.
///
/// **What may be removed.** Only a folder this run registered, at a path
/// this code built, and only when, at removal time, it is still exactly
/// `<temp folder>/<one of the two prefixes>-<UUID>` and still a real folder,
/// examined without following a symbolic link. A path is never read back
/// from a file or the environment: the working folder named by
/// `UITEST_WORKSPACE` belongs to whoever set it and is never registered.
/// Inside a folder, nothing is followed: a link (the assistant's weights are
/// linked into a state folder one file at a time) is removed as a link, and
/// the file it points at is not touched.
///
/// The state folder's preferences live outside it, in
/// `/private/tmp/plantoir-state-preferences-<16 hex>` (the only place the
/// preferences daemon honours a path suite); that folder is built here by
/// the app's rule from the state folder's path and removed last.
///
/// The work happens in `testCaseDidFinish`, after the test's `tearDown`
/// (which reaps any stub launcher it started), whether the test passed,
/// failed, threw or skipped.
final class UITestFolders: NSObject, XCTestObservation, Sendable {

    // MARK: - Stored properties

    /// The one observer, once registered, under a lock the compiler checks
    /// (#1094); read through `shared`.
    private static let sharedSeam: Mutex<UITestFolders?> = Mutex(nil)

    /// The prefixes a folder this file may remove starts with.
    static let fixturePrefix: String = "cq4t-fixture-"
    static let statePrefix: String = "plantoir-state-"

    /// Where a state-folder launch keeps its preferences: the one parent the
    /// preferences daemon honours a path suite under (the app's
    /// `PlantoirDefaults.honouredParent`), so never inside the state folder.
    /// The UI target's entitlements give the runner write access here
    /// (`QuartzTeachersUITests.entitlements`), for this removal alone.
    static let preferencesParentPath: String = "/private/tmp"
    static let preferencesPrefix: String = "plantoir-state-preferences-"

    /// How long a launched app is given to end once asked. A ceiling on a
    /// wait for its process to exit, not a pause: the wait ends the
    /// moment the app has gone.
    static let quitTimeout: TimeInterval = 30

    /// What the running test has left to clear up, under a lock the
    /// compiler checks (#1094).
    struct Pending {

        // MARK: - Stored properties

        /// Folders to remove when the running test finishes.
        var folders: [URL] = []

        /// Apps launched during the running test, quit before its folders go.
        var applications: [XCUIApplication] = []
    }

    private let pending: Mutex<Pending> = Mutex(Pending())

    // MARK: - Computed properties

    /// `sharedSeam`'s value.
    static var shared: UITestFolders? {
        get {
            return sharedSeam.withLock { (stored: inout UITestFolders?) -> UITestFolders? in
                return stored
            }
        }
        set {
            sharedSeam.withLock { (stored: inout UITestFolders?) -> Void in
                stored = newValue
            }
        }
    }

    /// The runner's temp folder, the only parent a removable folder has.
    static var temporaryFolderURL: URL {
        return FileManager.default.temporaryDirectory
    }

    // MARK: - Functions

    /// Idempotent. Registered on first use rather than from a principal
    /// class: the UI target has none, and a test that never launches or
    /// makes a fixture has nothing to remove.
    static func register() {
        if shared != nil {
            return
        }
        let made: UITestFolders = UITestFolders()
        shared = made
        XCTestObservationCenter.shared.addTestObserver(made)
    }

    /// A fresh `FixtureWorkspace` copy, removed when the running test ends.
    /// Every UI test makes its fixture through here rather than calling
    /// `FixtureWorkspace.materialize()` itself, which is shared with the unit
    /// target and registers nothing.
    static func makeFixture() throws -> URL {
        let fixtureURL: URL = try FixtureWorkspace.materialize()
        removeWhenThisTestEnds(fixtureURL)
        return fixtureURL
    }

    /// Registers a folder this run made for removal when the running test
    /// ends. One that is not a name this file may remove is refused here,
    /// loudly, so a mistake shows the day it is made.
    static func removeWhenThisTestEnds(_ folderURL: URL) {
        guard isRemovableName(folderURL) else {
            XCTFail("UITestFolders will not remove \(folderURL.path): only <temp>/\(fixturePrefix)<UUID>, <temp>/\(statePrefix)<UUID> and \(preferencesParentPath)/\(preferencesPrefix)<16 hex> folders this run made.")
            return
        }
        register()
        shared?.pending.withLock { (state: inout Pending) -> Void in
            state.folders.append(folderURL)
        }
    }

    /// The preferences folder the app makes for a state folder: the rule of
    /// the app's `PlantoirDefaults.preferencesPath(inStateDirectory:)`, built
    /// here from the state folder this run made rather than read back from
    /// the note the app leaves (a UI target cannot import the app). The
    /// first 16 hex digits of the SHA-256 of the state folder's path.
    static func preferencesFolder(forStateDirectory stateDirectory: URL) -> URL {
        let digest: SHA256.Digest = SHA256.hash(data: Data(stateDirectory.standardizedFileURL.path.utf8))
        var hex: String = ""
        for byte in digest {
            hex += String(format: "%02x", byte)
        }
        return URL(fileURLWithPath: preferencesParentPath, isDirectory: true)
            .appendingPathComponent(preferencesPrefix + String(hex.prefix(16)), isDirectory: true)
    }

    /// Registers a launched app, to be quit before the running test's folders
    /// are removed.
    static func quitWhenThisTestEnds(_ application: XCUIApplication) {
        register()
        shared?.pending.withLock { (state: inout Pending) -> Void in
            state.applications.append(application)
        }
    }

    /// True for `/private/tmp/plantoir-state-preferences-` followed by
    /// exactly 16 lower-case hex digits. Pure.
    static func isPreferencesFolderName(_ folderURL: URL) -> Bool {
        let parentPath: String = folderURL.deletingLastPathComponent().standardizedFileURL.path
        if parentPath != URL(fileURLWithPath: preferencesParentPath).standardizedFileURL.path {
            return false
        }
        let name: String = folderURL.lastPathComponent
        if name.hasPrefix(preferencesPrefix) == false {
            return false
        }
        let rest: String = String(name.dropFirst(preferencesPrefix.count))
        if rest.count != 16 {
            return false
        }
        for character in rest {
            let isDigit: Bool = character >= "0" && character <= "9"
            let isLowerHex: Bool = character >= "a" && character <= "f"
            if isDigit == false && isLowerHex == false {
                return false
            }
        }
        return true
    }

    /// True when the folder sits directly in the runner's temp folder and its
    /// name is one of the two prefixes followed by an upper-case UUID and
    /// nothing else, or is a state folder's preferences folder
    /// (`isPreferencesFolderName`). Pure: it checks the spelling, not the disk.
    static func isRemovableName(_ folderURL: URL) -> Bool {
        if isPreferencesFolderName(folderURL) {
            return true
        }
        let parentPath: String = folderURL.deletingLastPathComponent().standardizedFileURL.path
        if parentPath != temporaryFolderURL.standardizedFileURL.path {
            return false
        }
        let name: String = folderURL.lastPathComponent
        for prefix in [fixturePrefix, statePrefix] {
            if name.hasPrefix(prefix) {
                let rest: String = String(name.dropFirst(prefix.count))
                if let parsed = UUID(uuidString: rest), parsed.uuidString == rest {
                    return true
                }
            }
        }
        return false
    }

    /// True when the entry at the path is a real folder, examined with
    /// `lstat`, so a symbolic link (to a folder or not) is never one.
    static func isRealFolder(atPath path: String) -> Bool {
        var status: stat = stat()
        if lstat(path, &status) != 0 {
            return false
        }
        return (status.st_mode & S_IFMT) == S_IFDIR
    }

    /// Clears the user flags on the folder and everything in it, without
    /// following a link (`UserFlagClearing`), then removes it. A locked (`uchg`) entry cannot be
    /// deleted, and the app's reference locks set that flag.
    static func unlockAndRemove(_ folderURL: URL) {
        let path: String = folderURL.path
        guard isRemovableName(folderURL), isRealFolder(atPath: path) else {
            return
        }
        // By file descriptor, so nothing swapped for a link is followed.
        UserFlagClearing.clearFlags(inFolderAtPath: path)
        // `removeItem` removes a link inside the folder as a link.
        do {
            try FileManager.default.removeItem(atPath: path)
        } catch {
            print("UITestFolders could not remove \(path): \(error.localizedDescription)")
        }
    }

    /// Quits every app this test launched, then, if they have all gone,
    /// removes this test's folders. On the main actor, where XCTest calls
    /// its observers and where `XCUIApplication` lives.
    @MainActor
    func quitThenRemove() {
        let taken: Pending = pending.withLock { (state: inout Pending) -> Pending in
            let all: Pending = state
            state = Pending()
            return all
        }
        let applications: [XCUIApplication] = taken.applications
        let folders: [URL] = taken.folders

        var launchFolderPaths: [String] = []
        for folderURL in folders {
            if UITestFolders.isPreferencesFolderName(folderURL) == false {
                launchFolderPaths.append(folderURL.path)
            }
        }
        // Quit only while a copy that names this test's own folders is
        // running. If it has already gone, XCTest's proxy may be reporting a
        // copy somebody else opened from the same build, and `terminate()`
        // would end that one (#985).
        // Asked again before each proxy, because the one before it may have
        // been this test's last copy.
        let ownCopies: [Int32] = LaunchProcesses.copiesOfPlantoir(naming: launchFolderPaths)
        for application in applications {
            if LaunchProcesses.copiesOfPlantoir(naming: launchFolderPaths).isEmpty {
                break
            }
            if application.state != .notRunning {
                application.terminate()
            }
        }
        // The process's own exit, not the proxy's state, for the same reason.
        let deadline: Date = Date().addingTimeInterval(UITestFolders.quitTimeout)
        let ownCopiesHaveExited: Bool = LaunchProcesses.waitForExit(of: ownCopies, until: deadline).isEmpty
        // Processes that could not be read are not an app that has gone: the
        // folders are left. A test that launched nothing has no app to wait for.
        let everyAppHasGone: Bool = ownCopiesHaveExited && (applications.isEmpty || LaunchProcesses.canBeRead())
        if everyAppHasGone == false {
            var paths: [String] = []
            for folderURL in folders {
                paths.append(folderURL.path)
            }
            print("UITestFolders left \(folders.count) folder(s) because the app under test did not quit, or whether it had could not be read: \(paths)")
            return
        }
        // Then what the app started and a terminate() left running (a model
        // server, a stub launcher), found by this test's own folders in its
        // arguments, never by name (`LaunchProcesses`).
        let endedCount: Int = LaunchProcesses.end(processesNaming: launchFolderPaths)
        if endedCount > 0 {
            print("UITestFolders ended \(endedCount) process(es) the app under test had started.")
        }
        for application in applications {
            if IsolatedLaunch.lastLaunched === application {
                // It has been quit; a later test has nothing of this one to end.
                IsolatedLaunch.lastLaunched = nil
            }
        }
        for folderURL in folders {
            UITestFolders.unlockAndRemove(folderURL)
        }
    }

    func testCaseDidFinish(_ testCase: XCTestCase) {
        MainActor.assumeIsolated {
            UITestFolders.shared?.quitThenRemove()
        }
    }
}
