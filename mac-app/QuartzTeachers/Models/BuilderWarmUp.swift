import Foundation
import Network
import Observation

/// Getting the website builder ready in the BACKGROUND, at first launch and
/// whenever the app's recipe is new, so that a teacher's first preview is fast
/// (bundle B, Russell's change of 2026-09-26).
///
/// **What it costs a teacher otherwise.** A first course used to spend its
/// first preview installing the helper programs, starting the builder's
/// virtual machine (22–27 s from the disk the app carries, #312) and building
/// the website builder itself (~340 MB downloaded, 88–137 s in a fresh
/// 3-CPU virtual machine, 49 s on an M4 Pro) — minutes of "Building your
/// website builder…" before a single page appeared. The teacher spends
/// minutes in the wizard anyway; this does the work then.
///
/// **What it runs.** `setup.sh --prepare-builder`, the launcher's own mode,
/// from a folder of Plantoir's (`~/Library/Application Support/Plantoir/
/// getting-ready`) holding only that launcher and a copy of the recipe made
/// by the SAME function that mirrors a working folder's `.toolchain`
/// (`WorkspaceModel.copyToolchainFiles`). The image is named by a hash of the
/// recipe, so the one built here is exactly the one every working folder's
/// launchers look for. No course, no workspace, no builds folder is made; no
/// toolchain logic is written in Swift.
///
/// **Keyed on the recipe, not the version** (implementation review N2). The
/// launcher's own `--builder-tag` names the image for the recipe as it
/// stands — the same hash every launcher uses — and a finished run writes
/// that name down (the launcher does, so any launcher's run counts, #836). So a development build whose version never changes still
/// gets a new recipe ready, and a release that changed no recipe does not
/// start the builder for nothing.
///
/// **Two launchers never get the builder ready at once**, and that rule lives
/// in the launchers, not here: a Create or a Preview that arrives mid-build
/// waits for this one's turn and then finds the builder ready
/// (`GETTING-READY TURN BLOCK`, `builderWarmUp.turn`). So nothing in the app
/// has to remember to wait, and a teacher at the command line gets the same
/// rule.
///
/// **When it does not run** — every case is `contracts/app-rules.json` →
/// `builderWarmUp.startsWhen`: not in the unit suite or a UI test, not when
/// this binary is the assistant's server, a scheduled publish or the contract
/// writer, not when the app carries no recipe, not when this recipe's builder
/// is already ready, and not offline or in Low Data Mode — then it says
/// NOTHING to the teacher (a line on the trail only) and the builder is got
/// ready the old way, at the first preview.
///
/// Rejected: running it only once a working folder is chosen (the folder's
/// `.toolchain` is not there until a course exists, and the teacher's time in
/// the wizard is what this spends); a status window or a progress bar (it is
/// background work the teacher did not ask for, so it gets one plain line);
/// stopping it at quit (what was downloaded would be thrown away, and #220's
/// quit path already leaves the builder running while a launcher is).
@MainActor
@Observable
final class BuilderWarmUp {

    // MARK: - Stored properties

    /// The one warm-up for the app.
    static let shared: BuilderWarmUp = BuilderWarmUp()

    /// The line the sidebar shows while this runs, and nothing else is ever
    /// said about it (`builderWarmUp.wording.statusLine`). Plain words only:
    /// no "image", no "container" (rule 1).
    nonisolated static let statusLine: String = "Getting this Mac ready to build your websites…"

    /// The last line `setup.sh --prepare-builder` prints when the builder is
    /// ready (`builderWarmUp.readyLine`).
    nonisolated static let readyLinePrefix: String = "BUILDER_READY="

    /// The line `setup.sh --builder-tag` prints (`builderWarmUp.tagLine`).
    nonisolated static let tagLinePrefix: String = "BUILDER_TAG="

    /// The launcher's flag for this mode.
    nonisolated static let launcherFlag: String = "--prepare-builder"

    /// The launcher's flag that names the builder for the recipe.
    nonisolated static let tagFlag: String = "--builder-tag"

    /// Whether the builder for the recipe this app carries is on this Mac, as
    /// far as Plantoir knows (#836). The line about a longer scheduled deploy
    /// follows it, in every window.
    private(set) var readiness: Readiness = .notKnownYet

    /// The builder's name for the recipe this app carries, once the launcher
    /// has said it.
    @ObservationIgnored private var recipe: String = ""

    /// What the record said when the recipe's name was last asked for.
    @ObservationIgnored private var recordWhenAsked: String?

    /// Runs the launcher with a flag. The tests pass a pretend one.
    @ObservationIgnored private let runLauncher: @Sendable (String) async -> LauncherOutcome

    /// Where the launchers write down the builder that is ready.
    @ObservationIgnored private let recordURL: URL

    /// Tells this when the record changed, whoever's launcher wrote it.
    @ObservationIgnored private var recordWatch: FolderChanges?

    // MARK: - Computed properties

    /// True while a run is under way, the background one or the teacher's
    /// own; the sidebar's status line follows it.
    var isGettingReady: Bool {
        return readiness == .gettingReadyByItself || readiness == .gettingReadyForTheTeacher
    }

    // MARK: - Initializer

    init(
        recordURL: URL = BuilderWarmUp.recordURL(),
        runLauncher: @escaping @Sendable (String) async -> LauncherOutcome = { (flag: String) async -> LauncherOutcome in
            return await BuilderWarmUp.runTheLauncher(flag: flag)
        }
    ) {
        self.recordURL = recordURL
        self.runLauncher = runLauncher
    }

    // MARK: - Functions

    /// The whole rule, pure over its facts (`builderWarmUp.startsWhen`).
    nonisolated static func decide(_ facts: Facts) -> Decision {
        if !facts.isAnAppLaunch {
            return .skip(reason: "not an app launch", noteOnTheTrail: false)
        }
        if !facts.carriesTheRecipe {
            return .skip(reason: "no recipe", noteOnTheTrail: false)
        }
        if facts.readyForThisRecipe {
            return .skip(reason: "already ready", noteOnTheTrail: false)
        }
        if facts.network == .offline {
            return .skip(reason: "no internet connection", noteOnTheTrail: true)
        }
        if facts.network == .lowDataMode {
            return .skip(reason: "Low Data Mode is on", noteOnTheTrail: true)
        }
        return .start
    }

    /// Plantoir's own folder for this, beside the helper programs.
    nonisolated static func folder(inHomeFolder homeFolder: URL = RealHome.forFiles) -> URL {
        return homeFolder
            .appendingPathComponent("Library")
            .appendingPathComponent("Application Support")
            .appendingPathComponent("Plantoir")
            .appendingPathComponent("getting-ready", isDirectory: true)
    }

    /// Where every launcher writes down the builder it found or built
    /// (`note_the_builder_is_ready`, #836).
    nonisolated static func recordURL(inHomeFolder homeFolder: URL = RealHome.forFiles) -> URL {
        return folder(inHomeFolder: homeFolder).appendingPathComponent("ready-for.txt")
    }

    /// Whether the builder named `tag` has already been got ready.
    nonisolated static func isReady(forRecipe tag: String, recordURL: URL) -> Bool {
        if tag.isEmpty {
            return false
        }
        guard let recorded = try? String(contentsOf: recordURL, encoding: .utf8) else {
            return false
        }
        return recorded.trimmingCharacters(in: .whitespacesAndNewlines) == tag
    }

    /// The value after `prefix` on the last line that starts with it, or nil.
    nonisolated static func value(after prefix: String, in output: String) -> String? {
        var found: String?
        for line in output.split(separator: "\n") {
            if line.hasPrefix(prefix) {
                let value: String = String(line.dropFirst(prefix.count))
                    .trimmingCharacters(in: .whitespacesAndNewlines)
                if !value.isEmpty {
                    found = value
                }
            }
        }
        return found
    }

    /// Whether a run's output says the builder is ready.
    nonisolated static func sawTheReadyLine(in output: String) -> Bool {
        return value(after: readyLinePrefix, in: output) != nil
    }

    /// The flags that make this binary something other than an app.
    static func isAnAppLaunch(arguments: [String]) -> Bool {
        if WorkspaceModel.isRunningTests {
            return false
        }
        if ProcessInfo.processInfo.environment["UITEST_WORKSPACE"] != nil {
            return false
        }
        for flag in AppUpdates.headlessFlags {
            if arguments.contains(flag) {
                return false
            }
        }
        return true
    }

    /// Called once, from `applicationDidFinishLaunching`. Never blocks the
    /// window: the recipe's name, the network question and the run are all
    /// awaited off it.
    func startIfItShould(arguments: [String] = CommandLine.arguments) {
        if isGettingReady {
            return
        }
        let isAnApp: Bool = BuilderWarmUp.isAnAppLaunch(arguments: arguments)
        let carries: Bool = Bundle.main.url(forResource: "Dockerfile", withExtension: nil) != nil
            && Bundle.main.url(forResource: "setup.sh", withExtension: nil) != nil
        // Decided once with what costs nothing, so a launch that will never
        // warm up does not lay out its folder or ask the network.
        let before: Decision = BuilderWarmUp.decide(Facts(
            isAnAppLaunch: isAnApp, carriesTheRecipe: carries, readyForThisRecipe: false, network: .online
        ))
        if before != .start {
            return
        }
        // Any launcher may write the record from now on: a preview, a deploy,
        // a scheduled run, the assistant's server (#836).
        let watch: FolderChanges = FolderChanges(folder: recordURL.deletingLastPathComponent())
        watch.start { [weak self] in
            self?.readTheRecordAgain()
        }
        recordWatch = watch
        Task { @MainActor in
            await warmUp(network: BuilderWarmUp.currentNetwork)
        }
    }

    /// The background run, once this is known to be an app launch that
    /// carries the recipe: learns the recipe's name, and gets its builder
    /// ready unless it is ready already or the network says no.
    func warmUp(network currentNetwork: @Sendable () async -> NetworkState) async {
        recordWhenAsked = try? String(contentsOf: recordURL, encoding: .utf8)
        let tag: String = await recipeTag()
        recipe = tag
        let ready: Bool = BuilderWarmUp.isReady(forRecipe: tag, recordURL: recordURL)
        let network: NetworkState = ready ? .online : await currentNetwork()
        let decision: Decision = BuilderWarmUp.decide(Facts(
            isAnAppLaunch: true, carriesTheRecipe: true, readyForThisRecipe: ready, network: network
        ))
        if case .skip(let reason, let noteOnTheTrail) = decision {
            readiness = ready ? .ready : .notReady
            // A launcher may have written it while the network was asked.
            readTheRecordAgain()
            if noteOnTheTrail {
                ActivityTrail.note(
                    .builderWarmUpSkipped,
                    "did not get this Mac ready to build websites in the background: \(reason) — it will be done at the first preview"
                )
            }
            return
        }
        ActivityTrail.note(
            .builderWarmUpStarted,
            "started getting this Mac ready to build websites, in the background, for \(tag.isEmpty ? "this recipe" : tag)"
        )
        await getReady(as: .gettingReadyByItself, orElse: .notReady)
    }

    /// Get Ready Now, and Try Again (#836): the same run, with the teacher
    /// there. The network is not asked first, since the run itself says
    /// whether it could. Pressed in two windows at once, it runs once.
    func getReadyForTheTeacher() async {
        if isGettingReady {
            return
        }
        readTheRecordAgain()
        if readiness == .ready {
            return
        }
        await getReady(as: .gettingReadyForTheTeacher, orElse: .couldNotFinish)
    }

    /// The record on disk may have changed. While a run of this app's own is
    /// under way its ending decides, so nothing is concluded here.
    func readTheRecordAgain() {
        if isGettingReady {
            return
        }
        if recipe.isEmpty {
            askForTheRecipeAgain()
            return
        }
        if BuilderWarmUp.isReady(forRecipe: recipe, recordURL: recordURL) {
            readiness = .ready
        }
    }

    /// The launcher could not say the recipe's name at launch. A record that
    /// has CHANGED since means some launcher works now, so it is asked once
    /// more; asking itself writes in the watched folder, so an unchanged
    /// record asks nothing.
    private func askForTheRecipeAgain() {
        let record: String? = try? String(contentsOf: recordURL, encoding: .utf8)
        if readiness == .notKnownYet || record == recordWhenAsked {
            return
        }
        recordWhenAsked = record
        Task { @MainActor in
            let name: String = await recipeTag()
            if recipe.isEmpty && !name.isEmpty {
                recipe = name
                readTheRecordAgain()
            }
        }
    }

    /// Runs the launcher and says on the trail how it ended.
    private func getReady(as running: Readiness, orElse unfinished: Readiness) async {
        readiness = running
        let started: Date = Date()
        let outcome: LauncherOutcome = await runLauncher(BuilderWarmUp.launcherFlag)
        let seconds: Int = Int(Date().timeIntervalSince(started).rounded())
        if outcome.status == 0, let built = BuilderWarmUp.value(after: BuilderWarmUp.readyLinePrefix, in: outcome.output) {
            // The launcher wrote the record itself, before this line.
            recipe = built
            readiness = .ready
            let how: String = running == .gettingReadyForTheTeacher
                ? "got ready in \(seconds)s after Get Ready Now"
                : "got ready in the background in \(seconds)s"
            ActivityTrail.note(.builderWarmUpFinished, "this Mac is ready to build websites (\(how))")
        } else {
            readiness = unfinished
            // Another launcher may have got it ready meanwhile.
            readTheRecordAgain()
            var sentence: String = "did not finish getting this Mac ready in the background "
                + "(\(outcome.why), after \(seconds)s) — it will be done at the first preview"
            if running == .gettingReadyForTheTeacher {
                sentence = "did not finish getting this Mac ready after Get Ready Now "
                    + "(\(outcome.why), after \(seconds)s) — the scheduled deploy will do it"
            }
            ActivityTrail.note(.builderWarmUpDidNotFinish, sentence)
        }
    }

    /// Asks the system once whether there is a network, and whether Low Data
    /// Mode is on. Three seconds without an answer counts as offline, which
    /// only ever means "do it at the first preview instead".
    nonisolated static func currentNetwork() async -> NetworkState {
        return await withTaskGroup(of: NetworkState?.self) { group in
            group.addTask {
                let monitor: NWPathMonitor = NWPathMonitor()
                for await path in monitor {
                    monitor.cancel()
                    if path.status != .satisfied {
                        return NetworkState.offline
                    }
                    if path.isConstrained {
                        return NetworkState.lowDataMode
                    }
                    return NetworkState.online
                }
                return nil
            }
            group.addTask {
                try? await Task.sleep(for: .seconds(3))
                return nil
            }
            var answer: NetworkState = .offline
            if let first = await group.next(), let state = first {
                answer = state
            }
            group.cancelAll()
            return answer
        }
    }

    /// The name of the builder for the recipe this app carries, asked of the
    /// launcher itself (`setup.sh --builder-tag`, which starts nothing), after
    /// laying out the folder. Empty when it cannot be asked, which counts as
    /// "not ready".
    private func recipeTag() async -> String {
        let outcome: LauncherOutcome = await runLauncher(BuilderWarmUp.tagFlag)
        if outcome.status != 0 {
            return ""
        }
        return BuilderWarmUp.value(after: BuilderWarmUp.tagLinePrefix, in: outcome.output) ?? ""
    }

    /// Lays out the folder (the launcher and a mirror of the recipe) and runs
    /// `setup.sh <flag>` there, its output kept beside it (`last-run.log` for
    /// the warm-up) for anyone looking into a slow first preview.
    @concurrent
    nonisolated private static func runTheLauncher(flag: String) async -> LauncherOutcome {
        let place: URL = folder()
        do {
            try FileManager.default.createDirectory(at: place, withIntermediateDirectories: true)
        } catch {
            return LauncherOutcome(status: -1, output: "", why: "could not make its folder")
        }
        guard let launcher = Bundle.main.url(forResource: "setup.sh", withExtension: nil) else {
            return LauncherOutcome(status: -1, output: "", why: "no launcher in the app")
        }
        _ = WorkspaceModel.syncFile(from: launcher, to: place.appendingPathComponent("setup.sh"))
        // A recipe that could not be copied whole would be hashed and built
        // under the wrong tag (#476): say so and build nothing.
        let recipe: WorkspaceModel.MirrorOutcome = WorkspaceModel.copyToolchainFiles(into: place)
        if recipe.failed > 0 {
            return LauncherOutcome(status: -1, output: "", why: "could not copy its recipe (\(recipe.failed) file(s))")
        }

        let logName: String = flag == launcherFlag ? "last-run.log" : "recipe-tag.log"
        let logURL: URL = place.appendingPathComponent(logName)
        FileManager.default.createFile(atPath: logURL.path, contents: nil)
        guard let log = FileHandle(forWritingAtPath: logURL.path) else {
            return LauncherOutcome(status: -1, output: "", why: "could not keep its notes")
        }
        let process: Process = Process()
        process.executableURL = URL(fileURLWithPath: "/bin/bash")
        process.arguments = [place.appendingPathComponent("setup.sh").path, flag]
        process.currentDirectoryURL = place
        process.environment = HelperPrograms.environment()
        process.standardOutput = log
        process.standardError = log
        process.standardInput = FileHandle.nullDevice

        let status: Int32 = await withCheckedContinuation { continuation in
            process.terminationHandler = { finished in
                continuation.resume(returning: finished.terminationStatus)
            }
            do {
                try process.run()
            } catch {
                process.terminationHandler = nil
                continuation.resume(returning: -1)
            }
        }
        try? log.close()
        let output: String = (try? String(contentsOf: logURL, encoding: .utf8)) ?? ""
        let why: String = status == -1 ? "could not start" : "stopped with \(status)"
        return LauncherOutcome(status: status, output: output, why: why)
    }
}

/// The plain values `BuilderWarmUp` decides over and reports with, kept out
/// of the class so its sections are the four the house style names.
extension BuilderWarmUp {

    /// `firstScheduledDeployAfterAnUpdate.facts.builder`, by its own names.
    enum Readiness: String, CaseIterable, Sendable {
        case notKnownYet
        case ready
        case gettingReadyByItself
        case gettingReadyForTheTeacher
        case notReady
        case couldNotFinish
    }

    /// What the network allows, as the decision sees it.
    enum NetworkState: String, Sendable {
        case online
        case offline
        /// macOS Low Data Mode: the teacher has asked apps not to download
        /// what they were not asked for, and ~340 MB is exactly that.
        case lowDataMode
    }

    /// Everything the decision depends on, as plain values.
    struct Facts: Equatable, Sendable {

        // MARK: - Stored properties

        /// False in the unit suite, a UI test, or a headless run (the
        /// assistant's server, a scheduled publish, the contract writer).
        let isAnAppLaunch: Bool

        /// Whether this app carries the recipe (a test bundle does not).
        let carriesTheRecipe: Bool

        /// Whether the builder for this recipe has already been got ready.
        let readyForThisRecipe: Bool

        let network: NetworkState
    }

    /// What to do, and whether the trail hears about a skip.
    enum Decision: Equatable, Sendable {
        case start
        case skip(reason: String, noteOnTheTrail: Bool)
    }

    /// How a run ended, in words for the trail.
    struct LauncherOutcome: Sendable {

        // MARK: - Stored properties

        let status: Int32
        let output: String
        let why: String
    }
}
