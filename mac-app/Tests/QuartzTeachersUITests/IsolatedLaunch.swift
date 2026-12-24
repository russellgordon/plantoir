import AppKit
import Darwin
import Synchronization
import XCTest

/// The ONE door a UI test launches Plantoir through (#154).
///
/// **What it gives the app.** A state folder of its own, passed as
/// `--state-dir`, which stands in for the home folder for everything the app
/// resolves: its breadcrumb trail, its preferences, scheduled-publish notes,
/// built websites, the assistant's files. Without it, the app a UI test drives
/// does not know it is under test — XCTest is loaded in this RUNNER, not in
/// the app — and it wrote the teacher's real trail and real preferences.
/// `-ApplePersistenceIgnoreState YES` keeps it from restoring (or saving)
/// the teacher's windows too.
///
/// **What it cannot give it.** The launchers the app runs take `HOME` from
/// their environment, which is the real one — so a test here must run STUB
/// launchers only (`writeStubPreviewScript`, the stub `deploy.sh`), never a
/// real one. `documentation/09-mac-app.md` → "Testing: the UI target keeps
/// its state in `--state-dir`" says why that was not changed.
///
/// `UITestLaunchTripwireTests`, in the unit suite, fails if a UI test file
/// other than this one (and the marketing captures, which need the real
/// toolchain) creates an `XCUIApplication`.
struct IsolatedLaunch {

    // MARK: - Stored properties

    /// The preferences key AppKit saves the main window's frame under. SwiftUI
    /// names the window from the group's id (`WindowGroup(id: "main")`), so
    /// it is `main-AppWindow-1`; before the group had an id it was a long
    /// `SwiftUI.ModifiedContent<…>-1-AppWindow-1`, and the marketing captures
    /// kept passing that dead name for months (#361). ONE constant, read by
    /// every launch and by the captures, so the next rename cannot leave one
    /// of them stale.
    static let mainWindowFrameKey: String = "NSWindow Frame main-AppWindow-1"

    /// The main window every isolated launch opens at, in AppKit's frame
    /// format (the window, then the screen it is on) — so a test sees the
    /// same size whatever frame the teacher last saved.
    static func mainWindowFrameValue(width: Int, height: Int) -> String {
        let screen: CGRect = NSScreen.main?.frame ?? CGRect(x: 0, y: 0, width: 1512, height: 982)
        return "40 60 \(width) \(height) \(Int(screen.minX)) \(Int(screen.minY)) \(Int(screen.width)) \(Int(screen.height)) "
    }

    /// The app, already launched.
    let application: XCUIApplication

    /// The folder standing in for the home folder.
    let stateDirectory: URL

    /// The working folder the app was pointed at.
    let workspaceURL: URL

    /// What happened to the real assistant choice, for a skip or failure
    /// message to say — nil when weights were not asked for.
    let modelChoiceNote: String?

    /// The app this runner launched last, so a test that must know no OTHER
    /// Plantoir is running can first end the one a previous test left behind
    /// (XCUITest leaves it running after a test that did not quit it).
    /// Under a lock the compiler checks (#1094); read through `lastLaunched`.
    private static let lastLaunchedSeam: Mutex<XCUIApplication?> = Mutex(nil)

    /// The copies of the app this runner launched and that are still
    /// running, each by its id and the moment it started, so a later process
    /// given the same id is never taken for one of them (#978c). A record is
    /// dropped once its process has ended.
    /// Under a lock the compiler checks (#1094); read through
    /// `copiesLaunchedHere`.
    private static let copiesLaunchedHereSeam: Mutex<Set<ProcessStamp>> = Mutex([])

    // MARK: - Computed properties

    /// `lastLaunchedSeam`'s value.
    static var lastLaunched: XCUIApplication? {
        get {
            return lastLaunchedSeam.withLock { (stored: inout XCUIApplication?) -> XCUIApplication? in
                return stored
            }
        }
        set {
            lastLaunchedSeam.withLock { (stored: inout XCUIApplication?) -> Void in
                stored = newValue
            }
        }
    }

    /// `copiesLaunchedHereSeam`'s value.
    static var copiesLaunchedHere: Set<ProcessStamp> {
        get {
            return copiesLaunchedHereSeam.withLock { (stored: inout Set<ProcessStamp>) -> Set<ProcessStamp> in
                return stored
            }
        }
        set {
            copiesLaunchedHereSeam.withLock { (stored: inout Set<ProcessStamp>) -> Void in
                stored = newValue
            }
        }
    }

    /// The trail this launch writes: the redirected one.
    var trailURL: URL {
        return stateDirectory.appendingPathComponent("Library/Logs/Plantoir/activity.txt")
    }

    /// The preferences file this launch writes: the redirected one, which
    /// lives in `/private/tmp` (the only place the preferences daemon honours
    /// a path — `PlantoirDefaults.honouredParent`), named by a note the app
    /// leaves in the state folder. Nil until the app has written the note.
    var preferencesURL: URL? {
        let note: URL = stateDirectory.appendingPathComponent("Library/Preferences/plantoir-preferences-location.txt")
        guard let path = try? String(contentsOf: note, encoding: .utf8) else {
            return nil
        }
        return URL(fileURLWithPath: path.trimmingCharacters(in: .whitespacesAndNewlines))
    }

    /// Where the assistant looks for its weights under this launch.
    var modelsURL: URL {
        return IsolatedLaunch.modelsFolder(inHome: stateDirectory)
    }

    // MARK: - Functions

    /// Launches Plantoir on a working folder, with a fresh state folder.
    ///
    /// `workspace` nil means the one named by this runner's own
    /// `UITEST_WORKSPACE`, or a fresh fixture — so plain Cmd-U needs no setup.
    ///
    /// When the test ends, `UITestFolders` quits the app and then removes the
    /// state folder, and the fixture if this made it (#978). A `workspace`
    /// handed in is the caller's: made through `UITestFolders.makeFixture()`
    /// it goes too, and the one `UITEST_WORKSPACE` names is never removed.
    ///
    /// `linkRealAssistantWeights` links each real `*.gguf` into the state
    /// folder, ONE FILE AT A TIME: a link to the whole models folder would let
    /// a Settings "Remove" delete the teacher's real weights and put a
    /// download in their real folder. It also passes the real assistant
    /// choice through the argument domain, read from the real preferences
    /// FILE (never written).
    static func launch(
        workspace: URL? = nil,
        extraArguments: [String] = [],
        linkRealAssistantWeights: Bool = false
    ) throws -> IsolatedLaunch {
        let workspaceURL: URL
        if let workspace {
            workspaceURL = workspace
        } else if let fixturePath = ProcessInfo.processInfo.environment["UITEST_WORKSPACE"] {
            workspaceURL = URL(fileURLWithPath: fixturePath)
        } else {
            workspaceURL = try UITestFolders.makeFixture()
        }

        let stateDirectory: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("plantoir-state-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: stateDirectory, withIntermediateDirectories: true)
        UITestFolders.removeWhenThisTestEnds(stateDirectory)
        UITestFolders.removeWhenThisTestEnds(UITestFolders.preferencesFolder(forStateDirectory: stateDirectory))

        // The frame goes in the ARGUMENT domain, which outranks the saved one
        // for reading and is never written: every launch opens at 1100×720
        // whatever the teacher's window was left at (#361 — the rollover test
        // met a main window big enough to cover the assistant). What stops the
        // app WRITING the real frame is the product's AppKitBookkeepingGuard.
        var arguments: [String] = [
            "--state-dir", stateDirectory.path, "-ApplePersistenceIgnoreState", "YES",
            "-" + IsolatedLaunch.mainWindowFrameKey, IsolatedLaunch.mainWindowFrameValue(width: 1100, height: 720),
        ]
        var modelChoiceNote: String? = nil
        if linkRealAssistantWeights {
            try linkWeights(into: modelsFolder(inHome: stateDirectory))
            if let choice = realPreference(named: "assistantModelChoice") as? String {
                arguments += ["-assistantModelChoice", choice]
                modelChoiceNote = "the real assistant choice (\(choice)) was passed"
            } else {
                modelChoiceNote = "the real assistant choice could not be read, so the automatic tier was used"
            }
        }
        arguments += extraArguments

        let application: XCUIApplication = XCUIApplication()
        application.launchEnvironment["UITEST_WORKSPACE"] = workspaceURL.path
        application.launchArguments += arguments
        // XCUITest's launch ends any running copy of the bundle it launches,
        // so a copy at that path this runner did not start means the test
        // fails here, before any launch, and the copy is never quit (#978c).
        forgetCopiesThatHaveEnded()
        try refuseToLaunchOverACopyThisRunnerDidNotStart(among: runningCopiesOfTheAppUnderTest())
        // The tripwire: every other Plantoir, wherever it was opened from,
        // must still be the same process once the launch has returned.
        let otherCopiesBefore: [OtherCopy] = otherCopiesRunningNow()
        // Registered before the launch, so an app that starts and then
        // fails the test is still quit before its folders go (#978).
        UITestFolders.quitWhenThisTestEnds(application)
        application.launch()
        lastLaunched = application
        recordTheCopyLaunched(withStateDirectory: stateDirectory)
        failIfTheLaunchEndedAnyOf(otherCopiesBefore)
        return IsolatedLaunch(
            application: application,
            stateDirectory: stateDirectory,
            workspaceURL: workspaceURL,
            modelChoiceNote: modelChoiceNote
        )
    }

    /// The app bundle this runner launches: the `Plantoir.app` beside the
    /// runner's own bundle in the build's products folder, which is where
    /// Xcode puts the UI target's target application.
    static var appUnderTestURL: URL {
        return Bundle.main.bundleURL.deletingLastPathComponent()
            .appendingPathComponent("Plantoir.app", isDirectory: true)
    }

    /// This account's running copies of Plantoir, wherever each was opened
    /// from: `/Applications`, the Dock, a build folder, the debugger.
    static func runningCopiesOfPlantoir() -> [NSRunningApplication] {
        let running: [NSRunningApplication] = NSRunningApplication.runningApplications(
            withBundleIdentifier: "ca.russellgordon.Plantoir"
        )
        var copies: [NSRunningApplication] = []
        for application in running {
            if LaunchProcesses.owner(ofProcess: application.processIdentifier) == getuid() {
                copies.append(application)
            }
        }
        return copies
    }

    /// This account's running copies of the app opened from the bundle this
    /// runner launches. A copy that gives no bundle path is counted as one of
    /// them, so a launch is refused rather than risk ending it (#985).
    static func runningCopiesOfTheAppUnderTest() -> [NSRunningApplication] {
        let targetPath: String = appUnderTestURL.standardizedFileURL.resolvingSymlinksInPath().path
        var copies: [NSRunningApplication] = []
        for application in runningCopiesOfPlantoir() {
            guard let bundleURL = application.bundleURL else {
                copies.append(application)
                continue
            }
            if bundleURL.standardizedFileURL.resolvingSymlinksInPath().path == targetPath {
                copies.append(application)
            }
        }
        return copies
    }

    /// True when the running process is one this runner launched: its id and
    /// its start time match a record.
    static func isACopyLaunchedHere(_ processIdentifier: Int32) -> Bool {
        guard let stamp = LaunchProcesses.stamp(ofProcess: processIdentifier) else {
            return false
        }
        return copiesLaunchedHere.contains(stamp)
    }

    /// Records the copy this launch started: the running Plantoir whose
    /// arguments name this launch's own state folder, by its id and start
    /// time. Only that process, never every copy at the bundle's path.
    static func recordTheCopyLaunched(withStateDirectory stateDirectory: URL) {
        for copy in runningCopiesOfPlantoir() {
            let copyArguments: [String] = LaunchProcesses.arguments(ofProcess: copy.processIdentifier)
            if LaunchProcesses.argumentsName(copyArguments, folder: stateDirectory.path) == false {
                continue
            }
            if let stamp = LaunchProcesses.stamp(ofProcess: copy.processIdentifier) {
                copiesLaunchedHereSeam.withLock { (stored: inout Set<ProcessStamp>) -> Void in
                    stored.insert(stamp)
                }
            }
        }
    }

    /// Drops the record of every launched copy whose process has ended: no
    /// process holds its id any more, or the one that does started at
    /// another moment.
    static func forgetCopiesThatHaveEnded() {
        var stillRunning: Set<ProcessStamp> = []
        for recorded in copiesLaunchedHere {
            if LaunchProcesses.stamp(ofProcess: recorded.processIdentifier) == recorded {
                stillRunning.insert(recorded)
            }
        }
        copiesLaunchedHere = stillRunning
    }

    /// Fails the test, before anything is launched, when a copy of the app
    /// under test is running that this runner did not launch: a teacher's
    /// copy opened from the Dock when the Dock points at this same build, or
    /// one under Xcode's debugger. XCUITest's `launch()` would end it, and a
    /// run never ends a Plantoir it did not start; it is never quit here.
    /// Not a skip (Russell, 2026-11-18): the test reports, loudly, that it
    /// could not run.
    static func refuseToLaunchOverACopyThisRunnerDidNotStart(among copies: [NSRunningApplication]) throws {
        var described: [String] = []
        for copy in copies {
            if isACopyLaunchedHere(copy.processIdentifier) == false {
                described.append("pid \(copy.processIdentifier)")
            }
        }
        if described.isEmpty == false {
            let message: String = "Not launched: a Plantoir this run did not start is open from \(appUnderTestURL.path), "
                + "or would not say where it was opened from "
                + "(\(described.joined(separator: ", "))), and launching the app under test would end it. "
                + "This run will not end a Plantoir it did not start; whoever opened that copy must close it."
            XCTFail(message)
            throw ForeignCopyAtTheBuildPath(message: message)
        }
    }

    /// Every running Plantoir this run did not launch, wherever it was
    /// opened from, by its id, start time and path.
    static func otherCopiesRunningNow() -> [OtherCopy] {
        var others: [OtherCopy] = []
        for copy in runningCopiesOfPlantoir() {
            guard let stamp = LaunchProcesses.stamp(ofProcess: copy.processIdentifier) else {
                continue
            }
            if copiesLaunchedHere.contains(stamp) {
                continue
            }
            others.append(OtherCopy(stamp: stamp, path: copy.bundleURL?.path ?? "?"))
        }
        return others
    }

    /// The tripwire (#978c): fails the test, loudly, for each Plantoir that
    /// was running before the launch, was not this run's, and is no longer
    /// the same process after it. It does not rest on any measurement of
    /// what XCUITest ends; it only checks that nothing else was ended. A
    /// copy its owner quits during the launch looks the same, and the
    /// message says so.
    static func failIfTheLaunchEndedAnyOf(_ otherCopiesBefore: [OtherCopy]) {
        for other in otherCopiesBefore {
            let now: ProcessStamp? = LaunchProcesses.stamp(ofProcess: other.stamp.processIdentifier)
            if now != other.stamp {
                XCTFail(
                    "A Plantoir this run did not start went away during the UI test's launch: pid "
                    + "\(other.stamp.processIdentifier) at \(other.path) was running before the launch and is gone after it. "
                    + "Either the launch ended it, or whoever opened it quit it at that moment; if it was quit, run the test again."
                )
            }
        }
    }

    /// The lines of the redirected trail, or none when it is not there yet.
    func trailLines() -> [String] {
        guard let text = try? String(contentsOf: trailURL, encoding: .utf8) else {
            return []
        }
        var lines: [String] = []
        for line in text.components(separatedBy: "\n") {
            if !line.isEmpty {
                lines.append(line)
            }
        }
        return lines
    }

    /// The redirected preferences, as a dictionary; empty when not written yet.
    func preferences() -> [String: Any] {
        guard let preferencesURL, let data = try? Data(contentsOf: preferencesURL) else {
            return [:]
        }
        let parsed: Any? = try? PropertyListSerialization.propertyList(from: data, options: [], format: nil)
        return (parsed as? [String: Any]) ?? [:]
    }

    /// The teacher's REAL home folder, from the password database.
    ///
    /// A UI test runner is sandboxed, so `homeDirectoryForCurrentUser` and
    /// `HOME` both give it a container path. The one place in the UI target
    /// that asks; `RealHomeTripwireTests.testAllowances` names it.
    static func realHome() -> URL {
        return URL(fileURLWithPath: String(cString: getpwuid(getuid()).pointee.pw_dir), isDirectory: true)
    }

    /// `<home>/Library/Application Support/Plantoir/models`.
    static func modelsFolder(inHome home: URL) -> URL {
        return home.appendingPathComponent("Library/Application Support/Plantoir/models", isDirectory: true)
    }

    /// The real weights' file names, or none.
    static func realWeightNames() -> [String] {
        let names: [String] = (try? FileManager.default.contentsOfDirectory(
            atPath: modelsFolder(inHome: realHome()).path
        )) ?? []
        var weights: [String] = []
        for name in names where name.hasSuffix(".gguf") {
            weights.append(name)
        }
        return weights
    }

    /// One symbolic link per real weights file, into `folder`.
    static func linkWeights(into folder: URL) throws {
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let realFolder: URL = modelsFolder(inHome: realHome())
        for name in realWeightNames() {
            try FileManager.default.createSymbolicLink(
                at: folder.appendingPathComponent(name),
                withDestinationURL: realFolder.appendingPathComponent(name)
            )
        }
    }

    /// The real preferences file, READ ONLY.
    static var realPreferencesURL: URL {
        return realHome().appendingPathComponent("Library/Preferences/ca.russellgordon.Plantoir.plist")
    }

    /// One value from the real preferences file, or nil if it cannot be read.
    /// Never written, and never attached to a result.
    static func realPreference(named key: String) -> Any? {
        guard let data = try? Data(contentsOf: realPreferencesURL) else {
            return nil
        }
        let parsed: Any? = try? PropertyListSerialization.propertyList(from: data, options: [], format: nil)
        return (parsed as? [String: Any])?[key]
    }
}

/// A Plantoir this run did not launch, as it was just before a launch.
struct OtherCopy {

    // MARK: - Stored properties

    let stamp: ProcessStamp
    let path: String
}

/// Thrown, after the failure is recorded, to stop a test from launching over
/// a copy of the app it did not start.
struct ForeignCopyAtTheBuildPath: Error, CustomStringConvertible {

    // MARK: - Stored properties

    let message: String

    // MARK: - Computed properties

    var description: String {
        return message
    }
}
