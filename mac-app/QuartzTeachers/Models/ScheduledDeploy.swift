import Foundation

/// "Deploy tomorrow's class at 6:30 AM."
///
/// A launchd user agent runs `deploy.sh <CODE> <N>` at a set time with
/// Plantoir closed, as it usually is at half six in the morning. The plist
/// names the job, the moment and the working folder, and the PATH the
/// launcher needs; WHERE it deploys is read from the course's settings when
/// it runs (GitHub #323), because a destination written into the job when it
/// was set went to the old place after the teacher changed it.
///
/// The decision of WHETHER to schedule, and every word the teacher reads,
/// lives here in the app. The launchd layer below only runs the thing.
///
/// **No wake timer, deliberately.** `pmset schedule` needs administrator
/// rights and depends on the hardware and the power settings, and when it
/// fails it fails SILENTLY. Rather than promise a wake-up that may not
/// happen, the plan states the conditions and says what becomes of a deploy
/// whose time passed while the Mac was asleep or off: it runs the next time
/// the Mac is awake and the teacher is logged in (`ScheduledDeployJob`).
enum ScheduledDeploy {

    // MARK: - Stored properties

    /// The prefix every one of our agents' labels carries, so an agent of
    /// ours is never mistaken for anything else in the teacher's
    /// `LaunchAgents` folder.
    nonisolated static let labelPrefix: String = "ca.russellgordon.Plantoir.deploy"

    /// The environment key carrying the moment the agent was set for.
    ///
    /// `StartCalendarInterval` has no year — the same month and day come
    /// round again — so the plist alone cannot say which day it meant. launchd
    /// passes `EnvironmentVariables` through untouched, so the full moment
    /// rides there: it is what the sidebar reads back, what the RUN re-checks
    /// its own lateness against (`ScheduledDeployLateness`), and it also lands
    /// in the agent's own log.
    ///
    /// Since 2026-09-20 a job whose moment is further from now than the course
    /// allows stands down instead of deploying, so the annual return is closed
    /// rather than merely unlikely — but it is closed by THIS value, which is
    /// why a plist that does not carry one fails open.
    nonisolated static let scheduledForKey: String = "PLANTOIR_SCHEDULED_FOR"

    /// The environment key carrying where the deploy was SET to go, as a JSON
    /// array of the destinations' descriptions (GitHub #323).
    ///
    /// A note of what the teacher was told, and nothing more: the run reads
    /// WHERE to deploy from the course's own settings at the moment it fires,
    /// and a test pins that this value never decides it. It exists because
    /// the wrapper is written afresh at the run, so the wrapper can no longer
    /// be where "what was promised" is kept.
    nonisolated static let scheduledToKey: String = "PLANTOIR_SCHEDULED_TO"

    // MARK: - Functions

    /// This section's agent label, in the working folder it is set from:
    /// `…deploy.<CODE>.section<N>.<folder id>` (GitHub #237).
    ///
    /// The course code AND the section number, so two sections of one course
    /// can never collide, nor two courses — and, since #237, the working
    /// folder's id, so the same course in two working folders (last year's
    /// and this year's, or a restored copy) is two alarms rather than one.
    /// Until then the label ended at the section, so scheduling ICS3U section
    /// 1 in one folder booted out and overwrote the other folder's job.
    ///
    /// **The id is `BuildOutputLocation.folderIdentifier`** — the eight hex
    /// characters the folder's container and builds folder are already named
    /// by, from `FolderIdentity.canonicalPath` (#189). ONE derivation of
    /// "which folder" across the product, rather than a second one here that
    /// could disagree with it; two spellings of one folder give one label.
    ///
    /// **The id is a way of keeping two folders' files apart, not how a job
    /// is FOUND.** Every reader finds a folder's jobs by the plist's
    /// `WorkingDirectory` (`agents(inWorkingFolder:courseCode:sectionNumber:)`),
    /// never by rebuilding this label — so a job set before #237, or one
    /// whose id a later change to `canonicalPath` would compute differently,
    /// is still shown, cancelled and replaced.
    ///
    /// The working folder is REQUIRED, the argument #236 made for the cancel:
    /// an unscoped form of this must not compile.
    nonisolated static func agentLabel(
        courseCode: String,
        sectionNumber: Int,
        workingFolder workingFolderURL: URL
    ) -> String {
        let folderID: String = BuildOutputLocation.folderIdentifier(
            forWorkingFolder: workingFolderURL.path
        )
        return legacyAgentLabel(courseCode: courseCode, sectionNumber: sectionNumber) + "." + folderID
    }

    /// The label every release before #237 wrote: the course code and the
    /// section and nothing else, one per section for the whole Mac.
    ///
    /// **Never written any more; kept because such jobs are still on
    /// teachers' Macs.** A deploy set before the update is left exactly as it
    /// is on disk — not re-registered, not renamed — and it keeps working:
    /// it is found by the folder scan like any other, shown, cancelled,
    /// swept when too late, run, and replaced by the next schedule in its
    /// own folder. One-shot jobs delete their own plist, so the old spelling
    /// drains away by itself. See documentation/07-deployment.md, "One alarm
    /// per working folder (#237)", for the three migrations rejected.
    nonisolated static func legacyAgentLabel(courseCode: String, sectionNumber: Int) -> String {
        let code: String = sanitizedCode(courseCode)
        return "\(labelPrefix).\(code).section\(sectionNumber)"
    }

    /// The working folder's id a label ends with, or nil for a label written
    /// before #237 (which ends `section<N>`).
    ///
    /// Exactly eight lowercase hex characters after the last dot. A legacy
    /// label's last component always begins `section`, and course codes are
    /// upper-cased by `sanitizedCode`, so the two spellings cannot be taken
    /// for each other.
    nonisolated static func folderID(fromLabel label: String) -> String? {
        guard let lastDot = label.range(of: ".", options: .backwards) else {
            return nil
        }
        let tail: String = String(label[lastDot.upperBound...])
        if tail.count != 8 {
            return nil
        }
        for character in tail {
            let isDigit: Bool = character >= "0" && character <= "9"
            let isLowerHex: Bool = character >= "a" && character <= "f"
            if !isDigit && !isLowerHex {
                return nil
            }
        }
        return tail
    }

    /// The id a scheduled RUN keeps its notes under: the one baked into its
    /// own label, or — for a job set before #237, whose label carries none —
    /// the id of the working folder it names.
    ///
    /// The second is computed by the same `folderIdentifier` the app's
    /// readers use on the open folder, so a record a pre-#237 job leaves is
    /// filed where that folder's badge looks for it and nowhere else.
    nonisolated static func folderIDForRun(
        label: String?,
        section: (courseDirectory: URL, courseCode: String, sectionNumber: Int)
    ) -> String {
        if let label, let baked = folderID(fromLabel: label) {
            return baked
        }
        let workingFolder: URL = workingFolderURL(forCourseDirectory: section.courseDirectory)
        return BuildOutputLocation.folderIdentifier(forWorkingFolder: workingFolder.path)
    }

    /// The working folder a course directory sits in: `<folder>/courses/<CODE>`.
    /// One step, used by the id above and by the notification a run posts,
    /// which carries the folder's path so a click can open it (#306).
    nonisolated static func workingFolderURL(forCourseDirectory courseDirectory: URL) -> URL {
        return courseDirectory
            .deletingLastPathComponent()   // courses
            .deletingLastPathComponent()   // the working folder
    }

    /// A course code reduced to what a launchd label may carry. Codes are
    /// already letters and digits, so in practice this changes nothing —
    /// it is here so that a club named with a space cannot produce a label
    /// launchd refuses.
    nonisolated static func sanitizedCode(_ courseCode: String) -> String {
        var result: String = ""
        for character in courseCode.uppercased() {
            if character.isLetter || character.isNumber {
                result.append(character)
            } else {
                result.append("-")
            }
        }
        return result.isEmpty ? "COURSE" : result
    }

    /// A folder to write the one-shot scripts into instead of the teacher's
    /// own, and the other half of `launchAgentsDirectoryOverride`.
    ///
    /// **It was missing until 2026-09-20, and the gap had teeth.**
    /// `cancelScheduledDeploy` deletes the wrapper script whatever runner it
    /// was handed, so a test that moved only the AGENTS folder still deleted
    /// `~/Library/Application Support/Plantoir/scheduled/<label>.sh` for real —
    /// for `ICS3U`, the fixture code, chosen precisely because it is "a course
    /// a teacher plausibly has". The teacher's alarm would survive (its plist
    /// was in the test's folder) and fire on its date at a script that is no
    /// longer there: a scheduled deploy failing for a reason nothing explains,
    /// caused by somebody running the suite weeks earlier.
    nonisolated static let scheduledScriptsDirectoryOverrideSeam: LockedValue<URL?> = LockedValue(nil)

    /// `scheduledScriptsDirectoryOverrideSeam`'s value, read and written under its lock (#1094).
    nonisolated static var scheduledScriptsDirectoryOverride: URL? {
        get {
            return scheduledScriptsDirectoryOverrideSeam.value
        }
        set {
            scheduledScriptsDirectoryOverrideSeam.value = newValue
        }
    }

    /// Where the one-shot scripts live.
    ///
    /// **The structural guard**: setting the agents override and forgetting
    /// this one is the mistake that deletes a teacher's file, so it is trapped
    /// rather than written down. A test that has moved one and not the other
    /// fails on the spot in a Debug build, and falls back to a throwaway folder
    /// in any build where assertions are off — so the real folder is not
    /// reached either way. In the app both overrides are always nil and neither
    /// branch is live.
    nonisolated static func scheduledScriptsDirectoryURL() -> URL {
        if let scheduledScriptsDirectoryOverride {
            return scheduledScriptsDirectoryOverride
        }
        if launchAgentsDirectoryOverride != nil {
            assertionFailure(
                "A test has moved the agents folder and not the scheduled-scripts folder. "
                + "Set ScheduledDeploy.scheduledScriptsDirectoryOverride too, or cancelling "
                + "will delete a real teacher's wrapper script."
            )
            return quarantinedScriptsDirectoryURL
        }
        // Under the suite with neither override set: never the real folder
        // either (issue #240). The per-run home is the same one every other
        // scheduled note under test resolves against.
        return homeForScheduledNotes
            .appendingPathComponent("Library")
            .appendingPathComponent("Application Support")
            .appendingPathComponent("Plantoir")
            .appendingPathComponent("scheduled")
    }

    /// The home folder a scheduled deploy's notes — the success and findings
    /// sentinels, the wrapper scripts, the agent's log, and the stopped-run
    /// records the sidebar badge, the section's notice (and its Dismiss, which
    /// DELETES one) and `ScheduledPublishWatcher` read — are resolved against
    /// when a caller names none: the real one in the app and in a run launchd
    /// fired, and ONE throwaway folder per test run under the suite.
    ///
    /// **Why a redirect and not the trap issue #240 proposed.** The issue
    /// asked for a Debug trap "when `launchAgentsDirectoryOverride` is set and
    /// the home has not been moved" — but neither test that reached the real
    /// sentinels sets that override, so the trap would have fired for neither
    /// of the paths it was written for. The condition that identifies them is
    /// "under the suite, and nobody passed a home", and that is what this
    /// answers. It is the device `BuildOutputLocation.buildsRoot` already
    /// uses, keyed on the same `isRunningTests`, so the two cannot disagree
    /// about whether a test is driving.
    ///
    /// Every resolver that uses it takes `URL? = nil` rather than a default
    /// of the real home, on purpose: a default argument is evaluated at the
    /// CALL site, so it could not be redirected from inside the function. A
    /// caller that passes a home explicitly gets exactly that home, test or
    /// not.
    ///
    /// **Since issue #264 the real answer comes from `RealHome.forFiles`**,
    /// the one place allowed to ask the system, and so does every default
    /// that used to be `= homeDirectoryForCurrentUser` — `oneShotCommand`'s
    /// included. Under the unit suite `forFiles` already answers the same
    /// throwaway home as this, so the check below matters only in the app a
    /// UI test drives, which has no XCTest in it but was moved here by #240
    /// and stays moved.
    ///
    /// **Under a UI test's state folder (#154) it is that folder**, so the
    /// scheduled notes and agents land under the one root a test inspects.
    nonisolated static var homeForScheduledNotes: URL {
        return homeForScheduledNotes(
            isInsideTestBundle: RealHome.isInsideTestBundle,
            isUnderUITest: RealHome.isUnderUITest,
            stateDirectory: RealHome.stateDirectory,
            homeForFiles: RealHome.forFiles
        )
    }

    /// The rule above as a pure function. `homeForFiles` is only consulted
    /// without a state folder.
    nonisolated static func homeForScheduledNotes(
        isInsideTestBundle: Bool,
        isUnderUITest: Bool,
        stateDirectory: URL?,
        homeForFiles: URL
    ) -> URL {
        if RealHome.keepsTestStateInThrowawayFolders(
            isInsideTestBundle: isInsideTestBundle,
            isUnderUITest: isUnderUITest,
            stateDirectory: stateDirectory
        ) {
            return RealHome.homeWhileTesting
        }
        return stateDirectory ?? homeForFiles
    }

    /// Where the guard above sends a test that forgot, so that even with
    /// assertions off nothing real is touched. One folder per process, so a
    /// test that wrote and then read back still finds what it wrote.
    nonisolated static let quarantinedScriptsDirectoryURL: URL = FileManager.default
        .temporaryDirectory
        .appendingPathComponent("Plantoir-scheduled-quarantine-" + UUID().uuidString, isDirectory: true)

    /// Where this section's one-shot script is written.
    ///
    /// A file rather than a line inside the plist, because launchd no longer
    /// runs it directly — see `agentPlist` for why. The app runs this file.
    ///
    /// Named by its LABEL, as every per-job file is: the label is the one
    /// name a job carries on disk, and a job set before #237 has the old one.
    nonisolated static func scriptURL(label: String) -> URL {
        return scheduledScriptsDirectoryURL().appendingPathComponent("\(label).sh")
    }

    /// The same, for the job this working folder would set now.
    nonisolated static func scriptURL(
        courseCode: String,
        sectionNumber: Int,
        inWorkingFolder workingFolderURL: URL
    ) -> URL {
        return scriptURL(label: agentLabel(
            courseCode: courseCode, sectionNumber: sectionNumber, workingFolder: workingFolderURL
        ))
    }

    /// The flag the agent launches the app with.
    nonisolated static let runFlag: String = "--run-scheduled-deploy"

    /// The flag carrying which section the run belongs to, so the app can
    /// mark that section's pages as published once the script has
    /// finished. Without it a scheduled deploy publishes perfectly and
    /// leaves the window saying " — Edited" until somebody publishes again
    /// by hand — the flagship "publish tomorrow's class overnight" feature
    /// quietly disagreeing with the title bar.
    nonisolated static let sectionFlag: String = "--scheduled-section"

    /// Where the script says every destination succeeded. A file rather
    /// than an exit code because the script ends by booting its own agent
    /// out of launchd, so its status is `launchctl`'s and not the
    /// deploy's.
    ///
    /// Keyed by the job's LABEL: the wrapper has this path baked into it, so
    /// the run that reads it back must take the label from the script it was
    /// started with (`label(fromScriptPath:)`) and never rebuild one — a job
    /// set before #237 writes the old name.
    nonisolated static func successSentinelURL(
        label: String,
        inHomeFolder home: URL? = nil
    ) -> URL {
        return (home ?? homeForScheduledNotes)
            .appendingPathComponent("Library")
            .appendingPathComponent("Application Support")
            .appendingPathComponent("Plantoir")
            .appendingPathComponent("scheduled")
            .appendingPathComponent("\(label).succeeded")
    }

    /// The course folder and section a `--scheduled-section` invocation
    /// names, or nil when it names none.
    nonisolated static func requestedSection(
        from arguments: [String]
    ) -> (courseDirectory: URL, courseCode: String, sectionNumber: Int)? {
        guard let index = arguments.firstIndex(of: sectionFlag), index + 3 < arguments.count,
              let sectionNumber = Int(arguments[index + 3]) else {
            return nil
        }
        let workspace: URL = URL(fileURLWithPath: arguments[index + 1])
        let courseCode: String = arguments[index + 2]
        return (
            workspace.appendingPathComponent("courses").appendingPathComponent(courseCode),
            courseCode,
            sectionNumber
        )
    }

    /// Take the fired agent out of launchd, now that its work is finished.
    ///
    /// Only a deploy a released version set has a job of its own to take out.
    /// For one this version set there is none of that name, and this does
    /// nothing: Plantoir's one job (`ScheduledDeployJob`) let its date go when
    /// it started the run.
    ///
    /// Best effort on purpose: the plist is already gone by this point, so an
    /// agent left registered cannot fire again — it is untidy rather than
    /// dangerous, and a failure here must not take a publish's own exit code
    /// with it.
    ///
    /// By the LABEL, taken from the wrapper script's own name, and never
    /// rebuilt from a course and section. A plist written before v1.2.0
    /// carries no course code and no section number — three
    /// `ProgramArguments`, no `--scheduled-section` — and one written before
    /// #237 has the label without the folder id, so a rebuilt one would boot
    /// out a job that does not exist and leave the real one loaded. Every
    /// plist any release ever wrote is named after its label.
    ///
    /// It runs `/bin/launchctl` directly rather than through `LaunchControl`,
    /// so the refusal that guards every other launchctl call does not guard
    /// this one. That is safe only because its callers (`runScheduled`,
    /// `standDown`) end the process and no test can reach them — route it
    /// through `LaunchControl.run` before calling it from anywhere else.
    nonisolated static func bootOutAgent(label: String) {
        let process: Process = Process()
        process.executableURL = URL(fileURLWithPath: "/bin/launchctl")
        process.arguments = ["bootout", "gui/\(getuid())/\(label)"]
        process.standardOutput = FileHandle.nullDevice
        process.standardError = FileHandle.nullDevice
        try? process.run()
        process.waitUntilExit()
    }

    /// The script a `--run-scheduled-deploy` invocation should run, or nil
    /// when this is an ordinary launch.
    nonisolated static func requestedScript(from arguments: [String]) -> String? {
        guard let index = arguments.firstIndex(of: runFlag), index + 1 < arguments.count else {
            return nil
        }
        return arguments[index + 1]
    }

    /// Where this section's deploy is written down while it waits. Not in
    /// `~/Library/LaunchAgents` since #1062: macOS has one job for all of them
    /// (`ScheduledDeployJob`), which reads these.
    nonisolated static func plistURL(label: String) -> URL {
        return waitingDeploysDirectoryURL().appendingPathComponent("\(label).plist")
    }

    /// Where a released version (1.9 and before) wrote the same deploy, as a
    /// job of its own that macOS still runs. Found, shown, cancelled, run and
    /// replaced like any other; never written.
    nonisolated static func ownJobURL(label: String) -> URL {
        return launchAgentsDirectoryURL().appendingPathComponent("\(label).plist")
    }

    /// The file a deploy of this name really has: the one written now, or
    /// else a released version's. The first when there is neither.
    nonisolated static func plistURLOnDisk(label: String) -> URL {
        let waiting: URL = plistURL(label: label)
        if FileManager.default.fileExists(atPath: waiting.path) {
            return waiting
        }
        let ownJob: URL = ownJobURL(label: label)
        if FileManager.default.fileExists(atPath: ownJob.path) {
            return ownJob
        }
        return waiting
    }

    /// The same, for the job this working folder would set now. A job
    /// already on disk is found by `agents(inWorkingFolder:…)` and carries
    /// its own `plistURL`; rebuilding a name here would miss one set before
    /// #237.
    nonisolated static func plistURL(
        courseCode: String,
        sectionNumber: Int,
        inWorkingFolder workingFolderURL: URL
    ) -> URL {
        return plistURL(label: agentLabel(
            courseCode: courseCode, sectionNumber: sectionNumber, workingFolder: workingFolderURL
        ))
    }

    /// A folder to write agents into instead of the teacher's own.
    ///
    /// Set only by tests. A test that wrote into the real `LaunchAgents`
    /// folder would leave a deploy scheduled on the machine running the
    /// suite — which is exactly the kind of surprise this feature exists
    /// to make deliberate. `LaunchControl.run` refuses outright while it is
    /// set, so a test that forgets `FakeLaunchControl` fails rather than
    /// reaching the teacher's own agents.
    ///
    /// Under a lock and `nonisolated` (#1094), so that the run fired by
    /// launchd — which is `nonisolated` and never becomes an app — can ask
    /// where the agents are through the same two functions everything else
    /// uses, rather than carrying a second answer to that question. It is
    /// written by tests; `ActivityTrail.store` is replaceable on the same
    /// terms and for the same reason.
    nonisolated static let launchAgentsDirectoryOverrideSeam: LockedValue<URL?> = LockedValue(nil)

    /// `launchAgentsDirectoryOverrideSeam`'s value, read and written under its lock (#1094).
    nonisolated static var launchAgentsDirectoryOverride: URL? {
        get {
            return launchAgentsDirectoryOverrideSeam.value
        }
        set {
            launchAgentsDirectoryOverrideSeam.value = newValue
        }
    }

    /// A folder for the waiting deploys apart from the agents' folder, for a
    /// test about the two being different. Without it, a test that moved the
    /// agents' folder has both in that one.
    nonisolated static let waitingDeploysDirectoryOverrideSeam: LockedValue<URL?> = LockedValue(nil)

    /// Where the deploys waiting for their time are written down, one file
    /// each (#1062). A folder macOS does not read.
    nonisolated static func waitingDeploysDirectoryURL() -> URL {
        if let chosen = waitingDeploysDirectoryOverrideSeam.value {
            return chosen
        }
        if let launchAgentsDirectoryOverride {
            return launchAgentsDirectoryOverride
        }
        return scheduledScriptsDirectoryURL().appendingPathComponent("waiting", isDirectory: true)
    }

    /// Where the agents are: Plantoir's one job (`ScheduledDeployJob`), and
    /// any deploy a released version set, each with a job of its own.
    ///
    /// **Under the suite with no override, an empty throwaway folder** — never
    /// the teacher's real `~/Library/LaunchAgents` (issue #240). Every test
    /// that points a `WorkspaceModel` at a folder runs the sweep for deploys
    /// that are too late, every sidebar row asks for its clock, and every
    /// scheduling card asks what it would replace; on 2026-09-23 a probe
    /// counted about 344 reaches of the real folder in one run of the suite,
    /// each passing whatever that Mac happened to have scheduled. Reads only,
    /// but a transcript that depends on the machine running it is not a test.
    ///
    /// The half that makes this safe rather than dangerous is in
    /// `LaunchControl.run`: it refuses under the suite whether or not the
    /// override is set, so a plist a test writes here can never be handed to
    /// the real `launchd`.
    nonisolated static func launchAgentsDirectoryURL() -> URL {
        if let launchAgentsDirectoryOverride {
            return launchAgentsDirectoryOverride
        }
        return homeForScheduledNotes
            .appendingPathComponent("Library")
            .appendingPathComponent("LaunchAgents")
    }

    /// Where the agent's own output goes. A deploy that ran at half six
    /// with nobody watching has to have left something behind, or a
    /// failure is invisible until a student says the site is stale.
    ///
    /// Keyed by the LABEL, because launchd writes to the path baked into the
    /// plist's `StandardOutPath` — the old name, for a job set before #237.
    nonisolated static func logURL(
        label: String,
        inHomeFolder home: URL? = nil
    ) -> URL {
        return (home ?? homeForScheduledNotes)
            .appendingPathComponent("Library")
            .appendingPathComponent("Logs")
            .appendingPathComponent("Plantoir")
            .appendingPathComponent("\(label).log")
    }

    // MARK: - Planning

    /// Why this deploy cannot be scheduled, or nil when it can be.
    ///
    /// Everything refused here is something that would ASK A QUESTION at
    /// the scheduled moment. Attended, those questions get answered;
    /// scheduled, they wait at half six with nobody there, and the class
    /// site is not updated. So the questions are put now instead.
    static func problem(
        course: Course,
        sectionNumber: Int,
        when: Date,
        now: Date,
        cloudflareAccountID: String,
        tokens: SavedDeployTokens = .unknown,
        locale: Locale = Locale.current
    ) -> String? {
        // FIRST, before "that time has already passed": a course kept for
        // reference is refused whatever time was asked for, and telling the
        // teacher to pick a different time would send them round a loop that
        // ends in the same place.
        if course.isKeptForReference {
            return AssistWording.deployRefusedForAReferenceCourse(course: course.displayCode)
        }
        if timeHasPassed(course: course, when: when, now: now) {
            return "\(dayAndTimeText(when, locale: locale)) has already passed. Pick a time still to come."
        }
        return destinationRefusal(
            course: course, sectionNumber: sectionNumber, cloudflareAccountID: cloudflareAccountID, tokens: tokens
        )?.sentence(course: course, section: sectionNumber)
    }

    /// Why a deploy of this section cannot go ahead the way the course is set
    /// NOW, or nil when it can — everything `problem()` refuses except a time
    /// already passed (GitHub #323).
    ///
    /// Asked at three moments: when the deploy is SET (`problem()`), when it
    /// RUNS (`readAtTheRun`, because the destination is read then) and after
    /// a Save in Course Settings (`SettingsSaveNotice`). One function, so the
    /// three cannot disagree about what would ask a question at half six. In
    /// `problem()`'s order, which `scheduledDeployRefusals.cases` pins: the
    /// first match is what the teacher is told.
    static func destinationRefusal(
        course: Course,
        sectionNumber: Int,
        cloudflareAccountID: String,
        tokens: SavedDeployTokens = .unknown
    ) -> ScheduledDeployRefusal? {
        if course.isKeptForReference {
            return .keptForReference
        }
        let configuration: CourseConfiguration = course.configuration

        // A folder deploy with no usable folder would fail at the scheduled
        // moment, so it is refused now, with the same reasons the settings
        // screen gives.
        if configuration.deployTarget == "local_folder" {
            if let folderProblem = CourseConfiguration.deployFolderProblem(forPath: configuration.deployFolderPath) {
                return .deployFolderNeedsAttention(problem: folderProblem)
            }
        }

        // Cloudflare needs an Account ID that only the app has. Unlike the
        // Windows app — where the scheduled task cannot be handed one —
        // the wrapper carries `--account`, so the question is asked HERE and
        // answered once rather than making Cloudflare unschedulable. The one
        // rule for every way to deploy (#1129).
        let need: DeployAccountNeed? = DeployAccountNeed.first(
            destinations: configuration.allDeployDestinations, accountID: cloudflareAccountID, tokens: tokens
        )
        if let need, need.isAbout(destinationType: configuration.deployTarget) {
            return need.isAboutTheToken ? .tokenMissing(need: need) : .cloudflareAccountMissing(need: need)
        }

        // Every ADDITIONAL destination gets the same two checks — a
        // redundancy target with no valid folder or credential would
        // otherwise sit silently broken until the scheduled moment,
        // exactly the surprise asking everything up front exists to
        // prevent.
        for target in configuration.additionalDeployTargets {
            if target.type == "local_folder" {
                if let folderProblem = CourseConfiguration.deployFolderProblem(forPath: target.path) {
                    return .additionalDeployFolderNeedsAttention(problem: folderProblem)
                }
            }
            if let need, need.isAbout(destinationType: target.type) {
                return need.isAboutTheToken ? .tokenMissing(need: need) : .additionalCloudflareAccountMissing(need: need)
            }
        }

        if !DeployCommand.hasDeployedBefore(section: sectionNumber, in: course) {
            // Names the destination (#322): the refusal only fires for a
            // Netlify or Cloudflare primary — a folder keeps no marker and
            // `hasDeployedBefore` calls it always ready.
            return .neverDeployed(destination: DeployCommand.destinationDescription(for: configuration))
        }

        // Same reasoning, for any additional destination that has never
        // gone out — a brand-new Netlify or Cloudflare destination also
        // asks what to call the site, and local_folder never does
        // (`hasDeployedBefore` reports it as always ready).
        for target in configuration.additionalDeployTargets {
            if !DeployCommand.hasDeployedBefore(section: sectionNumber, in: course, destinationType: target.type) {
                let destinationName: String = DeployCommand.destinationDescription(
                    for: CourseConfiguration.DeployDestination(type: target.type, path: target.path)
                )
                return .additionalDestinationNeverDeployed(destination: destinationName)
            }
        }

        return nil
    }

    /// Whether the refusal is that the time picked has already passed: the
    /// one that is about the time, and not about something still to be done
    /// (ruling 286.2). A course kept for reference is refused whatever the time.
    static func timeHasPassed(course: Course, when: Date, now: Date) -> Bool {
        return !course.isKeptForReference && when <= now
    }

    /// Describes what scheduling would do, changing nothing.
    ///
    /// The words are meant to be read aloud, so they say what has to be
    /// true of the Mac and what happens when it isn't.
    ///
    /// The working folder is the one the deploy would be set from: what it
    /// would replace is read there and nowhere else (#237).
    static func plan(
        course: Course,
        sectionNumber: Int,
        when: Date,
        now: Date,
        cloudflareAccountID: String,
        tokens: SavedDeployTokens = .unknown,
        inWorkingFolder workingFolderURL: URL,
        locale: Locale = Locale.current
    ) -> ScheduledDeployPlan {
        let whyNot: String? = problem(
            course: course,
            sectionNumber: sectionNumber,
            when: when,
            now: now,
            cloudflareAccountID: cloudflareAccountID,
            tokens: tokens,
            locale: locale
        )
        // The destination the refusal was reached for, by kind, when it was a
        // destination that refused it — for the trail line a refusal at the
        // act leaves (#322, widened by #396 so a course with two destinations
        // names the one that caused it). Worked out only on a refusal, and
        // only kept when the destination's sentence IS the refusal: a time
        // already passed is checked first, and is not about any destination.
        var refusedOver: String? = nil
        if let whyNot {
            if let destinationProblem = destinationRefusal(
                course: course, sectionNumber: sectionNumber, cloudflareAccountID: cloudflareAccountID, tokens: tokens
            ) {
                if destinationProblem.sentence(course: course, section: sectionNumber) == whyNot {
                    refusedOver = destinationProblem.destinationKind
                }
            }
        }
        // Every destination, in the words the sheet has always used for one,
        // from the SAME function the job is written with and the run re-reads
        // (#396). So the sentence cannot name somewhere the job does not go.
        let destinations: [String] = deployPlan(
            course: course, sectionNumber: sectionNumber, cloudflareAccountID: cloudflareAccountID
        ).descriptions
        return ScheduledDeployPlan(
            courseCode: course.code,
            sectionNumber: sectionNumber,
            when: when,
            destinations: destinations,
            problem: whyNot,
            timeHasPassed: timeHasPassed(course: course, when: when, now: now),
            refusedOver: refusedOver,
            replacing: momentBeingReplaced(
                courseCode: course.code, sectionNumber: sectionNumber, by: when,
                inWorkingFolder: workingFolderURL, now: now
            ),
            locale: locale,
            noun: course.configuration.classNoun
        )
    }

    // MARK: - The launchd agent

    /// One waiting deploy, as a property list: what to run, when, and where.
    /// In the shape of a launchd job, which it was until #1062; now Plantoir's
    /// one job reads it (`ScheduledDeployJob`) and starts what it says.
    ///
    /// Built separately from anything that writes or loads it, so the
    /// exact plist a teacher would get can be inspected in a test without
    /// touching the real launchd.
    static func propertyList(
        courseCode: String,
        sectionNumber: Int,
        when: Date,
        workspaceURL: URL,
        scheduledTo: [String] = [],
        calendar: Calendar = Calendar.current,
        homeFolder: URL = RealHome.forFiles
    ) -> [String: Any] {
        let label: String = agentLabel(
            courseCode: courseCode, sectionNumber: sectionNumber, workingFolder: workspaceURL
        )
        let components: DateComponents = calendar.dateComponents([.month, .day, .hour, .minute], from: when)

        var schedule: [String: Any] = [:]
        schedule["Month"] = components.month ?? 1
        schedule["Day"] = components.day ?? 1
        schedule["Hour"] = components.hour ?? 0
        schedule["Minute"] = components.minute ?? 0

        var environment: [String: String] = [:]
        // A launchd agent starts with a bare PATH; the launcher needs to find
        // docker and colima the way a Terminal session does. Same definition
        // ScriptRunner uses when the app runs a launcher itself, and the same
        // one the quit path uses — and it begins with the folder the
        // launchers download the pinned copies into, which this list used to
        // leave out entirely. A scheduled publish on a Mac without Homebrew
        // was reaching the engine only because the launcher re-exports that
        // folder itself.
        environment["PATH"] = HelperPrograms.pathValue(inheriting: nil, inHomeFolder: homeFolder)
        environment[scheduledForKey] = ISO8601DateFormatter().string(from: when)
        // Where the teacher was told it would go (#323) — a NOTE, never read
        // to decide where to deploy: the run reads the course's settings for
        // that. Kept so the trail can say "set to deploy to Netlify; the
        // course deploys to … now" when the two differ. Absent for a job set
        // before #323, and then nothing is compared.
        if !scheduledTo.isEmpty,
           let encoded = try? JSONSerialization.data(withJSONObject: scheduledTo),
           let text = String(data: encoded, encoding: .utf8) {
            environment[scheduledToKey] = text
        }

        var plist: [String: Any] = [:]
        plist["Label"] = label
        // **Launched through PLANTOIR, not through bash, and this is the
        // whole reason a scheduled deploy works at all.**
        //
        // It used to be `/bin/bash -c <script>`, which failed in two ways at
        // once, both reported by a teacher on the same evening:
        //
        // 1. **macOS could not name it.** The Background Activity notice said
        //    `"bash" can run in the background`, which tells somebody nothing
        //    about which of their applications asked for it, and reads like
        //    something that should be turned off.
        // 2. **It had no permission to read the teacher's files.** A launchd
        //    agent running a bare interpreter has no application identity, so
        //    macOS's privacy system grants it nothing — and a working folder
        //    on the Desktop is protected. The log from a real 9:49 PM run is
        //    `Operation not permitted` on every path, including `getcwd`,
        //    while the identical deploy from the app seven minutes earlier
        //    finished in 144 seconds. Same files, same script, different
        //    caller.
        //
        // Running the app's own signed binary fixes the second outright and
        // the first as far as macOS allows.
        //
        // The name macOS shows is set on the one job, by
        // `AssociatedBundleIdentifiers` (#1062). `SMAppService.agent` was
        // rejected: it takes only a plist built into the app, which cannot
        // carry a time the teacher chooses.
        //
        // The permission half is what actually mattered: a script the APP
        // spawns is attributed to the app, which is exactly why pressing
        // Deploy has always worked.
        plist["ProgramArguments"] = [
            Bundle.main.executableURL?.path ?? "/bin/bash",
            runFlag,
            scriptURL(label: label).path,
            sectionFlag,
            workspaceURL.path,
            courseCode,
            String(sectionNumber),
        ]
        plist["StartCalendarInterval"] = schedule
        plist["WorkingDirectory"] = workspaceURL.path
        plist["EnvironmentVariables"] = environment
        plist["StandardOutPath"] = logURL(label: label).path
        plist["StandardErrorPath"] = logURL(label: label).path
        // Setting it must not deploy on the spot: the teacher's "Go ahead"
        // set an alarm, it did not consent to a deploy now.
        plist["RunAtLoad"] = false
        return plist
    }

    /// What the agent actually runs: the deploy, once, and then itself out
    /// of existence.
    ///
    /// Written when the deploy is scheduled, so the job on disk runs on its
    /// own — and written AGAIN, from the course's settings as they are then,
    /// when it runs (#323, `readAtTheRun`), so it deploys where the course
    /// deploys at that moment.
    ///
    /// `StartCalendarInterval` has no "just this once" — a month and day
    /// come round again every year — so a fired agent that did not clear
    /// itself away would sit in launchd for twelve months and then deploy
    /// a course that may not exist any more. The plist is removed FIRST,
    /// so even a Mac that restarts mid-deploy comes back with nothing
    /// pending, and the job boots itself out LAST, once the deploy is done.
    ///
    /// **This is still the FIRST line of defence and not the only one.** It
    /// only ever helped a job that RAN; a job whose moment passed while the Mac
    /// was off never reached this script at all and came due a year later
    /// anyway. Since 2026-09-20 the run re-checks its own moment before the
    /// script is reached, and stands down past the course's window — so the
    /// annual return is closed for a job that never ran too. See
    /// `ScheduledDeployLateness` and `standDown`.
    static func oneShotCommand(
        courseCode: String,
        sectionNumber: Int,
        workspaceURL: URL,
        deployArgumentsList: [[String]],
        destinationTypes: [String] = [],
        destinationDescriptions: [String] = [],
        // Takeable so a test can drive the GENERATED SHELL for real without
        // writing into the teacher's own Application Support. The default is
        // RealHome.forFiles (#264): the real home in the app, the suite's
        // throwaway one under XCTest — so a test that EXECUTES a script built
        // with the default writes its records there, not into real ones.
        homeFolder: URL = RealHome.forFiles
    ) -> String {
        let label: String = agentLabel(
            courseCode: courseCode, sectionNumber: sectionNumber, workingFolder: workspaceURL
        )
        // The folder's id, baked in once, so every record this wrapper writes
        // is the one THIS folder's badge reads (#237). Taken from the label
        // rather than computed a second time, so the two cannot differ.
        return oneShotCommand(
            label: label,
            folderID: folderID(fromLabel: label) ?? "",
            courseCode: courseCode,
            sectionNumber: sectionNumber,
            workspaceURL: workspaceURL,
            deployArgumentsList: deployArgumentsList,
            destinationTypes: destinationTypes,
            destinationDescriptions: destinationDescriptions,
            homeFolder: homeFolder
        )
    }

    /// The wrapper for a job whose NAME is given rather than worked out —
    /// what the run uses when it writes its wrapper afresh (GitHub #323).
    ///
    /// **The label and the folder id are parameters, and that is the #237
    /// trap.** A job set before #237 carries the old label, with no folder id
    /// in it: its plist, log and success note are under that name, so the
    /// wrapper written at its run must use THAT name, not the one `agentLabel`
    /// would compute today. And its record must be filed under the id of the
    /// folder the job names (`folderIDForRun`), not under
    /// `folderID(fromLabel:) ?? ""`, which would make a third spelling
    /// (`ICS3U-section1..txt`) that no badge reads.
    static func oneShotCommand(
        label: String,
        folderID thisFolderID: String,
        courseCode: String,
        sectionNumber: Int,
        workspaceURL: URL,
        deployArgumentsList: [[String]],
        destinationTypes: [String],
        destinationDescriptions: [String],
        homeFolder: URL = RealHome.forFiles,
        buildReportFile: URL? = nil
    ) -> String {
        let plistPath: String = plistURL(label: label).path
        let scriptPath: String = workspaceURL.appendingPathComponent(DeployCommand.scriptName).path
        let logDirectory: String = logURL(
            label: label, inHomeFolder: homeFolder
        ).deletingLastPathComponent().path

        // One line per configured destination. Deliberately NOT chained
        // with `&&` — a destination failing must not stop the others from
        // running, which is the entire point of a course having more than
        // one. Only a failed BUILD (below, `$READY`) skips every line.
        var deployLines: [String] = []
        for arguments in deployArgumentsList {
            var deployLine: String = "/bin/bash \(shellQuoted(scriptPath))"
            for argument in arguments {
                deployLine += " \(shellQuoted(argument))"
            }
            deployLines.append(deployLine)
        }

        // BUILD IF STALE, THEN DEPLOY — exactly what the Deploy button does.
        //
        // `deploy.sh` refuses outright when there is no built site. Since #768
        // it asks the same question as this check before every destination,
        // and builds in two cases this check does not cover for it: a site an
        // earlier version of Plantoir built (#746) and a folder publish of a
        // preview's site. This check is therefore no longer the only guard
        // against a stale deploy; it is here so the BUILD is its own step, with
        // its own record kinds (`buildNeededAnAnswer`, `buildDidNotFinish`),
        // its own `--non-interactive`, and its own line on the trail.
        //
        // The staleness test is `BuildFreshness.whyRebuild` written out in
        // shell, because the app is closed when this runs and cannot be
        // asked. It has to stay in step with the Swift, so every part of it
        // is here: no site, an unreadable front page, a preview's build, a
        // build dated later than now, and anything in the course changed
        // since the build started. Its preview check reads the same tree as
        // the Swift's (`contracts/app-rules.json` → `buildFreshness.previewBuild`),
        // and `ScheduledPublishOutcomeTests` runs it against every case there;
        // `ReuseTheLastBuildTests` runs it against every
        // `buildFreshness.reuseTheLastBuild` case.
        let previewPath: String = workspaceURL.appendingPathComponent("preview.sh").path
        let builtIndexPath: String = workspaceURL
            .appendingPathComponent("courses")
            .appendingPathComponent(courseCode)
            .appendingPathComponent(".merged_output")
            .appendingPathComponent("section\(sectionNumber)")
            .appendingPathComponent("public")
            .appendingPathComponent("index.html")
            .path
        // The whole built site, for the preview check (issue #136).
        let builtPublicPath: String = workspaceURL
            .appendingPathComponent("courses")
            .appendingPathComponent(courseCode)
            .appendingPathComponent(".merged_output")
            .appendingPathComponent("section\(sectionNumber)")
            .appendingPathComponent("public")
            .path
        // Where the build notes when it STARTED (issue #265) — the time the
        // course's files are compared with, so a Save made while an earlier
        // publish was building still counts as unpublished. Beside `public/`.
        let buildStartedPath: String = workspaceURL
            .appendingPathComponent("courses")
            .appendingPathComponent(courseCode)
            .appendingPathComponent(".merged_output")
            .appendingPathComponent("section\(sectionNumber)")
            .appendingPathComponent(BuildFreshness.buildStartedMarkerName)
            .path
        let courseDirectoryPath: String = workspaceURL
            .appendingPathComponent("courses")
            .appendingPathComponent(courseCode)
            .path

        // --non-interactive on the BUILD leg as well as the deploy, and this
        // is the half that is easy to miss: the agent runs preview.sh
        // DIRECTLY, so a question there is asked with nobody in front of it
        // just as surely as one from deploy.sh. preview.sh has no `set -e`,
        // so without the flag its 'Open' course-code guard reads at end of
        // input, takes the [Y/n] DEFAULT, and builds a DIFFERENT course —
        // which then publishes successfully against the wrong course. A
        // refusal is the better failure.
        var buildLine: String = "/bin/bash \(shellQuoted(previewPath)) "
            + "\(shellQuoted(courseCode)) \(shellQuoted(String(sectionNumber))) "
            + "--build-only --non-interactive"
        // The run's build reports its preflight's changes instead of
        // writing them, as an app deploy's build does; they land in the
        // run's deploy step (#1071 D6b). Given only by the run.
        if let buildReportFile {
            buildLine += " \(shellQuoted(PreviewSettingsStep.reportFlag)) \(shellQuoted(buildReportFile.path))"
        }

        var lines: [String] = []
        lines.append("/bin/mkdir -p \(shellQuoted(logDirectory))")
        var removesTheAlarm: String = "/bin/rm -f \(shellQuoted(plistPath))"
        let ownJobPath: String = ownJobURL(label: label).path
        if ownJobPath != plistPath {
            // A job a released version set has its file there instead.
            removesTheAlarm += " \(shellQuoted(ownJobPath))"
        }
        lines.append(removesTheAlarm)

        lines.append("NEEDS_BUILD=1")
        // Why it builds, for the trail (#768): one of
        // `BuildFreshness.RebuildReason`'s raw values, printed in the marker
        // `BuiltBeforeDeployingReport` reads once the build has succeeded.
        lines.append("BUILD_WHY=\(BuildFreshness.RebuildReason.neverBuilt.rawValue)")
        // What the course is compared with: the START of the build that made
        // the site, when the build noted it and it is not newer than the page
        // — `BuildFreshness.referenceDate` in shell. The page's own time
        // otherwise, as before the start was noted. The page's time alone
        // missed a Save made while a publish was building: that Save is
        // older than the page the build writes at its end.
        //
        // Compared with `find -newer`, never `[ -nt ]`: /bin/sh is bash 3.2
        // on a Mac, whose `-nt` compares whole seconds (measured 2026-11-12),
        // so a marker a fraction of a second after the page read as not newer.
        lines.append("FRESH_SINCE=\(shellQuoted(builtIndexPath))")
        lines.append("if [ -f \(shellQuoted(buildStartedPath)) ] && [ -f \(shellQuoted(builtIndexPath)) ]"
            + " && [ -z \"$(/usr/bin/find \(shellQuoted(buildStartedPath)) -newer \(shellQuoted(builtIndexPath)) 2>/dev/null)\" ]; then")
        lines.append("  FRESH_SINCE=\(shellQuoted(buildStartedPath))")
        lines.append("fi")
        lines.append("if [ -f \(shellQuoted(builtIndexPath)) ]; then")
        // A PREVIEW's build is never deploy-fresh. Serve mode bakes a
        // live-reload client pointed at ws://localhost into every page, and
        // deploying that makes a visitor's browser knock on their own
        // machine. Rebuilding is the only way to be rid of it, however
        // recent the build looks.
        //
        // EVERY page, not the front page alone (issue #136) — the same tree
        // `BuildFreshness.builtForPreview` reads and deploy.sh greps, or a
        // clean front page in front of a preview's pages skips this build and
        // deploy.sh rebuilds it under the DESTINATION's leg below. The three
        // parts of the line are each the Swift's:
        //   `! [ -r index ]` — a front page that cannot be read is rebuilt,
        //     which grep alone cannot say (its exit 2 reads as "no" in an if);
        //   `-s` — any other page that cannot be read is passed over quietly:
        //     measured, BSD grep exits 0 on a match elsewhere and 2 otherwise;
        //   `-z` — each page read as ONE record: the rule is the client's
        //     script tag followed by its first statement (issue #291,
        //     `BuildFreshness.liveReloadPattern`), and Quartz writes those on
        //     different lines;
        //   `LC_ALL=C` — a byte match. Under a UTF-8 locale macOS's grep -z
        //     does not find the client in a file with a byte that is not
        //     valid UTF-8 anywhere BEFORE the client — in practice nearly the
        //     whole page (measured, grep 2.6.0-FreeBSD), which would call
        //     a preview's page clean; the Swift compares bytes. launchd gives
        //     the C locale anyway, but the line must not depend on that.
        // A job scheduled before #291 keeps the old line (the bare address,
        // line by line) in its written script until it is rescheduled. That
        // errs SAFE: a page that merely mentions the address is rebuilt every
        // morning, as it always was.
        lines.append("  if ! [ -r \(shellQuoted(builtIndexPath)) ]; then")
        lines.append("    BUILD_WHY=\(BuildFreshness.RebuildReason.frontPageUnreadable.rawValue)")
        lines.append("  elif LC_ALL=C /usr/bin/grep -rzqs"
            + " --include='*.html' -- \(shellQuoted(BuildFreshness.liveReloadPattern))"
            + " \(shellQuoted(builtPublicPath)); then")
        lines.append("    BUILD_WHY=\(BuildFreshness.RebuildReason.preview.rawValue)")
        lines.append("  else")
        // The build dated later than now (#768's review, M1): while it is, a
        // clock that was ahead then would hide a change made since; once real
        // time passes the build's date it no longer fires (knownLimits).
        // Compared with a file made now, removed again by its own path.
        lines.append("    DATED_LATER=\"\"")
        lines.append("    NOW_FILE=\"$(/usr/bin/mktemp \"${TMPDIR:-/tmp}/plantoir-now.XXXXXX\" 2>/dev/null)\" || NOW_FILE=\"\"")
        lines.append("    if [ -n \"$NOW_FILE\" ]; then")
        lines.append("      DATED_LATER=\"$(/usr/bin/find \"$FRESH_SINCE\" -newer \"$NOW_FILE\" 2>/dev/null)\"")
        lines.append("      /bin/rm -f \"$NOW_FILE\"")
        lines.append("    fi")
        lines.append("    if [ -n \"$DATED_LATER\" ]; then")
        lines.append("      BUILD_WHY=\(BuildFreshness.RebuildReason.clock.rawValue)")
        // The course folder itself, then every entry under it whose NAME
        // does not start with "." — folders as well as files, modified or
        // changed — exactly `BuildFreshness.newestChangeDate` (#768, #741):
        // only a folder's time shows a deleted or renamed page, and only the
        // change time shows a file copied in with its old time kept. `-H`
        // reads a course folder that is itself a link through it, as the
        // build does; without it find stops at the link (the #768 review's M3).
        // The course folder is asked twice, through the link and as the link,
        // so pointing a linked course at another folder builds (the fix
        // review's M1). The walk that FAILS met a folder it cannot list: what
        // is in it is unknown, so it builds (#870). A course folder that is
        // not there is not one.
        lines.append("    elif [ -n \"$(/usr/bin/find -H \(shellQuoted(courseDirectoryPath)) -maxdepth 0"
            + " \\( -newer \"$FRESH_SINCE\" -o -cnewer \"$FRESH_SINCE\" \\) -print 2>/dev/null)\" ]"
            + " || [ -n \"$(/usr/bin/find \(shellQuoted(courseDirectoryPath)) -maxdepth 0"
            + " \\( -newer \"$FRESH_SINCE\" -o -cnewer \"$FRESH_SINCE\" \\) -print 2>/dev/null)\" ]"
            + " || { ! COURSE_CHANGED=\"$(/usr/bin/find -H \(shellQuoted(courseDirectoryPath)) -mindepth 1 -name '.*' -prune"
            + " -o \\( -newer \"$FRESH_SINCE\" -o -cnewer \"$FRESH_SINCE\" \\) -print -quit 2>/dev/null)\""
            + " && [ -d \(shellQuoted(courseDirectoryPath)) ]; }"
            + " || [ -n \"$COURSE_CHANGED\" ]; then")
        lines.append("      BUILD_WHY=\(BuildFreshness.RebuildReason.pages.rawValue)")
        lines.append("    else")
        // Nothing in the course changed after the start of the build that
        // made the page (or the page, for a site built before that was noted), so the site
        // on disk already says what the teacher means. Rebuilding it at half
        // six would cost a container start and a full Quartz run to produce
        // the same bytes.
        lines.append("      NEEDS_BUILD=0")
        lines.append("    fi")
        lines.append("  fi")
        lines.append("fi")

        // `-name '.*' -prune` is the shell's version of skipsHiddenFiles, and
        // it earns its place: without it, .merged_output is itself newer than
        // the page it contains, so the site would look stale the instant it
        // was built and rebuild every single time. By NAME, not by path:
        // `-not -path '*/.*'`, the form until #768, matched the whole path, so
        // in a working folder kept under a hidden folder every entry was
        // skipped and the answer was always "built".
        let stoppedDirectory: String = ScheduledPublishOutcome
            .directory(inHomeFolder: homeFolder).path
        // Per working folder since #237. Once two folders can each hold ICS3U
        // section 1, both wrappers can run the same morning, and the line
        // below that clears LAST time's record would otherwise erase the
        // other folder's failure — whichever finished last wearing the badge
        // in both sidebars.
        let stoppedRecord: String = ScheduledPublishOutcome.recordURL(
            inHomeFolder: homeFolder,
            course: courseCode,
            section: sectionNumber,
            folderID: thisFolderID
        ).path
        // Every record is assembled here and MOVED into place, so the app's
        // watch on the record folder sees one event carrying a whole file. See
        // `recordCompletionLines` and `ScheduledPublishOutcome.partialRecordURL`
        // — including why this sits beside the record folder rather than in it.
        let stoppedPartialRecord: String = ScheduledPublishOutcome.partialRecordURL(
            inHomeFolder: homeFolder,
            course: courseCode,
            section: sectionNumber,
            folderID: thisFolderID
        ).path

        // Clear LAST time's record before this run does anything.
        //
        // Without this, "the first destination that stopped wins" quietly
        // becomes "the first destination that stopped SINCE THE LAST CLEARED
        // RUN wins": a record from last week that nobody dismissed blocks
        // tonight's from being written at all, so tonight's failure — a
        // different destination, possibly a different kind — reaches neither
        // the teacher nor the trail. Within one run the first still wins,
        // which is what was meant.
        lines.append("/bin/rm -f \(shellQuoted(stoppedRecord))")

        lines.append("READY=1")
        lines.append("if [ \"$NEEDS_BUILD\" = \"1\" ]; then")
        lines.append("  \(buildLine)")
        lines.append("  BUILD_RC=$?")
        lines.append("  if [ $BUILD_RC -ne 0 ]; then")
        lines.append("    READY=0")
        // A failed BUILD is a stopped scheduled publish too, and this is the
        // case the flag itself created: preview.sh --non-interactive REFUSES
        // the course-code guard and exits 3, and every deploy line below is
        // skipped when READY=0 — so without this the teacher would be told
        // nothing at all about the one failure this change introduced.
        //
        // Exit 3 HERE is its own kind, and not the one a destination gets.
        // Nothing was published because nothing was reached, so the sentence
        // names no destination and sends the teacher to Preview — previewing
        // is what asks the question. Until GitHub issue #132, proposed from
        // Windows, this wrote `neededAnAnswer` with a stand-in destination and
        // told a teacher that publishing to a site nobody had contacted needed
        // an answer.
        lines.append("    /bin/mkdir -p \(shellQuoted(stoppedDirectory))")
        lines.append("    if [ $BUILD_RC -eq 3 ]; then")
        lines.append("      /bin/echo \(shellQuoted(ScheduledPublishOutcome.Kind.buildNeededAnAnswer.rawValue))"
            + " > \(shellQuoted(stoppedPartialRecord))")
        lines.append("    else")
        // Any OTHER code from the build is its own kind too (#137): the
        // pages could not be built, nothing was contacted, and the sentence
        // names no destination and sends the teacher to Preview. `else`, not
        // `-eq 1` — a launcher that could not be run at all, or was stopped
        // by a signal, exits with another code, and
        // `scheduledPublishStopped.whichKind` carries a case for exactly
        // that. Until #137 this wrote `didNotFinish`, whose sentence put
        // buildDestinationName where a destination goes and said Publish.
        lines.append("      /bin/echo \(shellQuoted(ScheduledPublishOutcome.Kind.buildDidNotFinish.rawValue))"
            + " > \(shellQuoted(stoppedPartialRecord))")
        lines.append("    fi")
        // Written for BOTH build branches and shown by NEITHER: it is written
        // anyway so every record has one shape for the reader — see
        // ScheduledPublishOutcome.buildDestinationName.
        for completion in recordCompletionLines(
            indentedBy: "    ",
            destination: ScheduledPublishOutcome.buildDestinationName,
            temporaryPath: stoppedPartialRecord,
            recordPath: stoppedRecord
        ) {
            lines.append(completion)
        }
        // The build succeeded, so the trail says why (#768), from this run's
        // log: `BuiltBeforeDeployingReport`. The course's one permitted space
        // is written +, as every launcher marker writes it.
        lines.append("  else")
        lines.append("    /bin/echo \"\(BuiltBeforeDeployingReport.markerPrefix) $BUILD_WHY \""
            + "\(shellQuoted(courseCode.replacingOccurrences(of: " ", with: "+") + "/" + String(sectionNumber)))")
        lines.append("  fi")
        lines.append("fi")
        // Deploy only if there is something good to deploy — the button
        // returns early on a failed build rather than sending the previous
        // one, and an unattended run must not be less careful.
        // Every destination's own result is tracked, because the section
        // is only marked as published when EVERY one of them worked — a
        // course publishing to two hosts, one of which failed, has not
        // published. The sentinel is what tells the app that, since this
        // script's own exit status belongs to `launchctl bootout` below.
        let sentinelPath: String = successSentinelURL(
            label: label, inHomeFolder: homeFolder
        ).path
        lines.append("/bin/rm -f \(shellQuoted(sentinelPath))")
        lines.append("ALL_OK=\"$READY\"")
        // A stopped run leaves a note the app reads: at once, if the teacher is
        // looking at that section (`ScheduledPublishWatcher` watches the folder
        // these are moved into), and otherwise the next time they open it.
        // Until this existed, an overnight publish that did not
        // get through said so in the section's own log and NOWHERE else — so
        // "my site did not update on Tuesday and I do not know why" had no
        // answer, and a run that stopped looked exactly like one that was never
        // scheduled.
        //
        // Exit 3 is deploy.sh and deploy.py's NEEDS_AN_ANSWER and means that
        // alone; it is tested BEFORE the general non-zero branch because it is
        // also non-zero. Any other failure is recorded too — a revoked token, a
        // network that was down — because the SILENCE is the teacher's
        // complaint, not the cause. Where the two platforms stand on this is
        // compared in contracts/shared-rules.json → scheduledPublishStopped →
        // platformDifferences, and nowhere else, so it cannot rot in four
        // places at once.
        //
        // This is the DESTINATION leg, so exit 3 here is `neededAnAnswer` and
        // not the build's own kind: deploy.sh was reached, and the question it
        // refused is one the Publish button asks.
        //
        // ONE path through deploy.sh could escape that, and no longer can
        // from here (GitHub issue #136). Publishing to a FOLDER — and only to
        // a folder — reruns preview.sh --build-only itself when any page under
        // the section's `public/` carries the live-reload client, and passes
        // its exit 3 straight through: a BUILD question, which from here would
        // read as though the folder had asked it. (Netlify and Cloudflare go
        // through deploy.py, whose rebuild runs build_site.py directly, asks
        // nothing and fails with 1, so they land in `didNotFinish` honestly.)
        // It needs NEEDS_BUILD=0 above, and the check above now reads the same
        // tree deploy.sh greps, so whenever deploy.sh would rebuild FOR THAT
        // REASON, this script has already built — and a build question is
        // `buildNeededAnAnswer`, from the build leg. The rerun in deploy.sh stays: it is
        // what protects `./preview.sh` then `./deploy.sh --to-folder` typed at
        // a command line. Rejected: giving that rerun its own exit code, a
        // launcher contract change Windows shares for a fault that was this
        // check being narrower than the launcher's.
        //
        // A SECOND path does escape, deliberately (#746, v1.9.2). deploy.sh
        // runs preview.sh --build-only before ANY destination when the site's
        // `.built-with-toolchain` stamp is not its own image, and this check
        // does not read the stamp (the deploy decides, so every caller is
        // covered by one check). So on the first scheduled deploy after an
        // update the rebuild happens inside the DESTINATION leg: a build
        // question there is recorded as `neededAnAnswer` and a failed build as
        // `didNotFinish`, against the destination, not as the build's own
        // kinds. The advice those outcomes give (deploy it yourself) still
        // recovers. (This said a wrapper is written when the deploy is
        // SCHEDULED; since #323 it is written at the run. Since #748 part 4
        // the run also brings the folder's own launchers and `.toolchain/` up
        // to date before this script runs (`ScheduledRunFolderRefresh`), so
        // the launchers that compare the stamp are this version's. Before
        // that they were the version that last touched the folder, whose
        // image matched the old stamp, so nothing was rebuilt at all.) The
        // same leg also builds when the folder's launchers
        // ask the pages question (#768) and this check did not, which only a
        // change between the two can make happen. documentation/05-build-pipeline.md
        // → "Which toolchain built a site (#746)" and "A deploy asks for itself
        // whether anything changed (#768)".
        //
        // The FIRST destination that stopped is the one kept: a course can
        // publish to several and only one may have gone wrong, so overwriting
        // would report the last thing rather than the first.
        lines.append("if [ \"$READY\" = \"1\" ]; then")
        var legIndex: Int = 0
        for deployLine in deployLines {
            var name: String = "your website"
            if legIndex < destinationDescriptions.count {
                name = destinationDescriptions[legIndex]
            } else if legIndex < destinationTypes.count {
                name = destinationTypes[legIndex]
            }
            lines.append("  \(deployLine)")
            lines.append("  RC=$?")
            lines.append("  if [ $RC -ne 0 ]; then")
            lines.append("    ALL_OK=0")
            lines.append("    if [ ! -f \(shellQuoted(stoppedRecord)) ]; then")
            lines.append("      /bin/mkdir -p \(shellQuoted(stoppedDirectory))")
            lines.append("      if [ $RC -eq 3 ]; then")
            lines.append("        /bin/echo \(shellQuoted(ScheduledPublishOutcome.Kind.neededAnAnswer.rawValue))"
                + " > \(shellQuoted(stoppedPartialRecord))")
            lines.append("      else")
            lines.append("        /bin/echo \(shellQuoted(ScheduledPublishOutcome.Kind.didNotFinish.rawValue))"
                + " > \(shellQuoted(stoppedPartialRecord))")
            lines.append("      fi")
            for completion in recordCompletionLines(
                indentedBy: "      ",
                destination: name,
                temporaryPath: stoppedPartialRecord,
                recordPath: stoppedRecord
            ) {
                lines.append(completion)
            }
            lines.append("    fi")
            lines.append("  fi")
            legIndex += 1
        }
        lines.append("fi")
        // Cleared only by a run that got all the way through — every
        // destination, exit zero — and only after every destination has run.
        // The teacher can also dismiss it in the app, which is where this side
        // differs from Windows: clearing only on success leaves the message
        // standing after somebody has already fixed the problem by hand, and
        // the next scheduled run that would clear it could be a week away.
        // A run that got through records that it DID, rather than only
        // deleting the evidence that it did not. Same reason as the failures:
        // a scheduled publish leaving no trace cannot be told from one that
        // never happened, so the trail could answer "why did my site not
        // update?" and could not answer "did it?".
        lines.append("if [ \"$ALL_OK\" = \"1\" ]; then")
        lines.append("  /bin/mkdir -p \(shellQuoted(stoppedDirectory))")
        lines.append("  /bin/echo \(shellQuoted(ScheduledPublishOutcome.Kind.succeeded.rawValue))"
            + " > \(shellQuoted(stoppedPartialRecord))")
        var whereItWent: String = destinationDescriptions.joined(separator: ", ")
        if destinationDescriptions.isEmpty {
            whereItWent = destinationTypes.joined(separator: ", ")
        }
        for completion in recordCompletionLines(
            indentedBy: "  ",
            destination: whereItWent,
            temporaryPath: stoppedPartialRecord,
            recordPath: stoppedRecord
        ) {
            lines.append(completion)
        }
        lines.append("fi")
        // The sentinel carries WHERE it went, so the record a scheduled
        // publish leaves is the same shape as the button's.
        lines.append(
            "if [ \"$ALL_OK\" = \"1\" ]; then /bin/echo "
            + shellQuoted(destinationTypes.joined(separator: " "))
            + " > \(shellQuoted(sentinelPath)); fi"
        )
        // NO `launchctl bootout` here, and that is a fix rather than an
        // omission. It used to be this script's last line, and it killed the
        // publish's own parent: the agent runs THIS APP, which runs this
        // script and then does its post-run work — recording the publish,
        // reading folder problems out of the log, and writing the trail line
        // for a run that stopped. Booting the job out from inside the script
        // ends the job, and the app IS the job, so none of that work ever ran.
        //
        // Measured 2026-09-09 with a real scheduled deploy: the wrapper wrote
        // its stopped record at 05:38:09 and the trail got nothing. Running
        // the identical app arguments against a script that does NOT boot out
        // wrote the line immediately, and dated it 05:38:09 — the run's own
        // time, not the moment of reading.
        //
        // So the app boots the job out itself, after its work is done. The
        // property the old line was protecting is kept: the PLIST is still
        // removed first, so a Mac that restarts mid-deploy comes back with
        // nothing pending, whatever happens to the job afterwards.
        return lines.joined(separator: "\n")
    }

    /// The two shell lines that finish a record and put it in the folder the
    /// app watches, in ONE move.
    ///
    /// Only the TAIL of the write, deliberately: two of the three places that
    /// record an outcome choose the kind in shell rather than in Swift
    /// (`if [ $BUILD_RC -eq 3 ]`, `if [ $RC -eq 3 ]`), so a helper that took the
    /// kind as an argument could serve only the third — or would need a `$KIND`
    /// expression, which must not go through `shellQuoted` since that would
    /// quote the dollar sign. Each branch writes its own kind into the temporary
    /// file with `>`; this adds the destination line and moves the finished file
    /// into place.
    ///
    /// **Why a temporary file and a move rather than two `echo`s** — and why the
    /// temporary file sits in the PARENT of the record folder — is measured, with
    /// the numbers, in `ScheduledPublishOutcome.partialRecordURL`. The short
    /// version: the app watches that folder so the notice can appear while the
    /// teacher is looking at the section, and a record written in two steps was
    /// delivered as one event carrying half a file, 0 times out of 40.
    ///
    /// Nothing about FAILURE changes. The generated wrapper has no `set -e`, so a
    /// write that fails leaves an empty temporary file, which `mv` then installs,
    /// and an empty record reads as no record at all — exactly what a failed
    /// `echo` straight into the record produced before. A failed `mv` leaves no
    /// record, likewise.
    ///
    /// **A record already in place is NEVER replaced (#439).** The run clears
    /// its section's record as its first act and writes at most one of its
    /// own, so a record standing at this point was written by somebody ELSE
    /// since this run started — a newer run of the same section. That happens
    /// when setting the section again ends this run's app while its script
    /// carries on as a leftover: the newly set run waits for it, and if it
    /// gives up after thirty minutes it records that it stood down. Without
    /// this line the leftover finishing later replaced that with its own
    /// "succeeded", and the section read as deployed while the deploy the
    /// teacher had just set never ran. The temporary file is removed instead.
    /// The look and the move are two steps, so a newer record landing in the
    /// microseconds between them is still replaced; the window it closes is
    /// the leftover's whole deploy.
    static func recordCompletionLines(
        indentedBy indent: String,
        destination: String,
        temporaryPath: String,
        recordPath: String
    ) -> [String] {
        var result: [String] = []
        result.append(
            "\(indent)/bin/echo \(shellQuoted(destination)) >> \(shellQuoted(temporaryPath))"
        )
        result.append(
            "\(indent)if [ -f \(shellQuoted(recordPath)) ]; then /bin/rm -f \(shellQuoted(temporaryPath));"
            + " else /bin/mv \(shellQuoted(temporaryPath)) \(shellQuoted(recordPath)); fi"
        )
        return result
    }

    /// One argument, safe to paste into a shell command.
    ///
    /// The rule itself moved to `HelperPrograms`, which had to quote a home
    /// folder into a generated script for the same reason; this stays as the
    /// name the rest of this file and its tests already use, because two
    /// implementations of "how is a path put into a script" is one more than
    /// anybody can keep in step.
    static func shellQuoted(_ value: String) -> String {
        return HelperPrograms.shellQuoted(value)
    }

    /// What a scheduled run hands `deploy.sh`, one entry per destination, in
    /// `allDeployDestinations`' order: the primary first, then each
    /// additional one.
    struct DeployPlan: Equatable {

        // MARK: - Stored properties

        let argumentsList: [[String]]
        let types: [String]
        let descriptions: [String]
    }

    /// The deploy lines a scheduled run makes for this course AS IT IS SET —
    /// at scheduling, and again at the run (#323). ONE function, so the
    /// wrapper written when the deploy is set and the one written when it
    /// fires cannot drift apart (the byte-identical test pins it).
    ///
    /// `keepingFolderLegsIn` is given only by the run (#1071 D6b): it names
    /// a new held folder for each folder leg (given the destination's path)
    /// and each GitHub Pages leg (given its type, #669),
    /// where the leg keeps what it replaces, as an app deploy's leg does.
    /// So is `buildReportFile`, the run's one report file, which a rebuild a
    /// leg makes for itself writes in the build's place (#1097): the run's
    /// newest line is read against the file as it was last written.
    static func deployPlan(
        course: Course, sectionNumber: Int, cloudflareAccountID: String,
        keepingFolderLegsIn keptPlace: ((_ destinationPath: String) -> URL)? = nil,
        buildReportFile: URL? = nil
    ) -> DeployPlan {
        var argumentsList: [[String]] = []
        var types: [String] = []
        var descriptions: [String] = []
        for destination in course.configuration.allDeployDestinations {
            types.append(destination.type)
            descriptions.append(DeployCommand.destinationDescription(for: destination))
            var keepReplacedIn: URL?
            if destination.type == "local_folder", let keptPlace {
                keepReplacedIn = keptPlace(destination.path)
            } else if destination.type == "github_pages", let keptPlace {
                keepReplacedIn = keptPlace(destination.type)
            }
            argumentsList.append(DeployCommand.arguments(
                courseCode: course.code,
                sectionNumber: sectionNumber,
                destination: destination,
                cloudflareAccountID: cloudflareAccountID,
                // Nobody is at the Mac at the scheduled moment, so the
                // launcher must refuse a question rather than wait for an
                // answer or pick one.
                unattended: true,
                keepReplacedIn: keepReplacedIn,
                reportFile: buildReportFile
            ))
        }
        return DeployPlan(argumentsList: argumentsList, types: types, descriptions: descriptions)
    }

    // MARK: - Applying

    /// Sets the alarm. Returns nil on success, or what went wrong in words
    /// the teacher can act on.
    ///
    /// Scheduling the same section twice IN ONE WORKING FOLDER replaces rather
    /// than stacks: the label is fixed per section and folder, and the
    /// previous agent is booted out before the new one is written. The same
    /// section in another working folder is another alarm, and is left alone
    /// (#237).
    ///
    /// Pass a course read by `Course.asSavedNow()` or by the runner's fresh
    /// reading — never a window's copy, which may hold unsaved Course
    /// Settings edits (#335).
    @discardableResult
    static func scheduleDeploy(
        course: Course,
        sectionNumber: Int,
        when: Date,
        workspaceURL: URL,
        cloudflareAccountID: String,
        maker: UndoStepMaker = UndoStepMaker.sheet(ScheduledDeploy.setActionKey),
        runner: LaunchControlRunning = LaunchControl()
    ) -> String? {
        // The BACKSTOP on the act, not on the advice. `problem()` is
        // advisory — a caller may read it and go ahead anyway — and this is
        // the function that actually writes a plist into the teacher's
        // LaunchAgents folder. Both callers check `problem()` first today, so
        // there is no hole; the guard is here because one guard in one caller
        // is one edit away from being gone, which is the same argument the
        // headless deploy path's backstop was written under.
        if course.isKeptForReference {
            return AssistWording.deployRefusedForAReferenceCourse(course: course.displayCode)
        }
        let scriptURL: URL = workspaceURL.appendingPathComponent(DeployCommand.scriptName)
        if !FileManager.default.fileExists(atPath: scriptURL.path) {
            return "This working folder is missing a piece it needs, so there is nothing to schedule."
        }

        // Written now so the job on disk is runnable on its own (an older
        // copy of the app, a downgrade) — and written AGAIN, from the settings
        // as they are then, when it runs (#323). The same function builds
        // both, so they cannot drift.
        let deploying: DeployPlan = deployPlan(
            course: course, sectionNumber: sectionNumber, cloudflareAccountID: cloudflareAccountID
        )
        let plist: [String: Any] = propertyList(
            courseCode: course.code,
            sectionNumber: sectionNumber,
            when: when,
            workspaceURL: workspaceURL,
            scheduledTo: deploying.descriptions
        )
        let label: String = agentLabel(
            courseCode: course.code, sectionNumber: sectionNumber, workingFolder: workspaceURL
        )
        let destinationURL: URL = plistURL(label: label)

        // ONE step (#899 u7-9, ruling 23): the job's plist and script set
        // from what is there now (nil: none; an earlier job's bytes when
        // this replaces it) to the new job's, made through the door, so
        // Undo takes it back and Redo sets it again. launchd is reached
        // through the runner the caller gave, noting what it says when it
        // refuses, so the refusal is said in its own words.
        let launchd: LaunchdRefusalNoting = LaunchdRefusalNoting(runner: runner)
        let step: JournaledStep = JournaledStep(
            course: course, section: sectionNumber, maker: maker
        )
        step.places = UndoAppPlaces(schedules: UndoScheduledDeploys(runner: launchd))
        let target: String = UndoScheduledDeploys.target(label: label)
        var jobBefore: UndoJSON? = nil
        var jobBeforeCannotBeRead: Bool = false
        switch step.places.read(target) {
        case .value(let value):
            jobBefore = value
        case .notSet:
            jobBefore = nil
        case .cannotTell:
            jobBeforeCannotBeRead = true
        }

        // What is about to be replaced, read BEFORE it goes (issue #195): once
        // the old agent is booted out and its plist overwritten, nothing
        // anywhere remembers it was ever set. Read here, in the one function
        // the sheet, the assistant and an outside assistant all reach, so the
        // trail line cannot be missing from one of them. THIS folder's only
        // since #237 — another folder's deploy of the same section is not
        // touched by what follows, so it is not being replaced.
        let replacing: Date? = momentBeingReplaced(
            courseCode: course.code, sectionNumber: sectionNumber, by: when,
            inWorkingFolder: workspaceURL
        )
        // What is on this Mac for the section in this folder AT ALL, same
        // minute included — for the record of a replacement that fails, which
        // must say what was lost even when the card rightly said nothing.
        let alreadySet: Date? = momentAlreadySet(
            courseCode: course.code, sectionNumber: sectionNumber, inWorkingFolder: workspaceURL
        )
        // Every job THIS folder already has for the section, found by the
        // folder scan rather than by name: the one under this label, and one
        // set before #237 under the old label, which would otherwise be left
        // beside the new one and publish the section twice. Another folder's
        // job of the same section is not in this list, and is left standing —
        // that is the fix.
        let existing: [Agent] = agents(
            inWorkingFolder: workspaceURL, courseCode: course.code, sectionNumber: sectionNumber
        )

        // Anything already scheduled for this section goes first, so the
        // replacement is never briefly a second agent. Booted out only: the
        // plists stay on disk until the new job is ACCEPTED, so a failure
        // below can hand them straight back to macOS (#237's review, M1).
        //
        // ALWAYS by this label, plist or no plist (GitHub #409). A run that is
        // working right now has already removed its own plist (the wrapper's
        // first line), yet its job is still loaded under this label — and the
        // job IS the running app, so this boot-out ends that run before the
        // new plist exists. That is what stops a run that finishes, or stands
        // down, after this point from booting out or deleting the deploy being
        // set now: it is no longer running. Asking only when a plist is found
        // would leave it alive. (The wrapper it started outlives it — a
        // `Process` child has a process group of its own — and finishes the
        // old deploy. It cannot remove the new deploy — its only plist line
        // is its first and it boots nothing out. The ended run's leases read
        // as stale while it works, so since #439 the launchers refuse a second
        // deploy of the section while its script runs, and the newly set run
        // waits for it (`waitForTheEarlierDeploy`). See doc 07.) Pinned by
        // `testSettingASectionAgainWhileItsRunWorksBootsTheRunOutFirst`;
        // measured in documentation/07-deployment.md → "Set again while the
        // run works (#409)".
        runner.bootOut(label: label)
        for agent in existing where agent.label != label {
            runner.bootOut(label: agent.label)
        }
        // A run that was WORKING has just been ended, and the deploy its app
        // started carries on by itself (#439): said on the trail once the new
        // job is ACCEPTED (below), since nothing else will — that run's app
        // writes no line of its own now, sends no notification and does not
        // mark the section deployed. Asked HERE, right after the boot-out, so
        // only a script that outlived it counts (a run that was still waiting
        // for the course had started none), and before the new job exists,
        // so the new run can never be mistaken for it.
        let anEarlierDeployWasLeftWorking: Bool = anEarlierDeployIsWorking(
            script: ScheduledDeploy.scriptURL(label: label).path
        )

        do {
            // The script the app will run, beside nothing else and
            // executable, so launchd's job is only "start Plantoir with this
            // file" and every decision stays in one place; then the job's
            // plist. Both are written, and the job handed to launchd, by the
            // step (`UndoScheduledDeploys.writeSaying`).
            let command: String = "#!/bin/bash\n" + oneShotCommand(
                courseCode: course.code,
                sectionNumber: sectionNumber,
                workspaceURL: workspaceURL,
                deployArgumentsList: deploying.argumentsList,
                destinationTypes: deploying.types,
                destinationDescriptions: deploying.descriptions
            ) + "\n"
            let data: Data = try PropertyListSerialization.data(
                fromPropertyList: plist,
                format: .xml,
                options: 0
            )
            if jobBeforeCannotBeRead {
                throw CocoaError(.fileReadUnknown, userInfo: [NSFilePathErrorKey: destinationURL.lastPathComponent])
            }
            let jobAfter: UndoJSON = .object([
                "plist": .string(data.base64EncodedString()),
                "script": .string(Data(command.utf8).base64EncodedString()),
            ])
            step.setExternal(target, from: jobBefore, to: jobAfter)
            try step.make()
        } catch where launchd.refusal == nil {
            // Every step that can throw comes before, or IS, the atomic plist
            // write — so every OLD plist is still on disk, only booted out.
            // Put them back in front of macOS, so that "it still stands" is
            // true now rather than from the next login, and say so.
            noteTheOldDeployAfterAFailedWrite(
                alreadySet, plists: plistURLs(of: existing), runner: runner,
                when: when, course: course, sectionNumber: sectionNumber
            )
            noteTheEarlierDeployGoesOn(anEarlierDeployWasLeftWorking, course: course, sectionNumber: sectionNumber)
            if RefusedForAnotherChange.isAnotherChangeUnderWay(error) {
                return RefusedForAnotherChange.said(
                    RefusedForAnotherChange.deployLaterSet(
                        section: sectionNumber, course: course.displayCode,
                        listIsBusy: RefusedForAnotherChange.listIsBusy(error)
                    )
                )
            }
            return "The scheduled deploy could not be written: \(error.localizedDescription)"
        } catch {
            // launchd refused the new job: the step took its plist and
            // script away again and recorded nothing.
        }

        if let failure = launchd.refusal {
            ActivityTrail.note(
                .scheduledDeployCouldNotBeSet,
                "could not set a scheduled deploy for \(dayAndTimeText(when)): macOS would not accept it",
                course: course.code,
                section: sectionNumber
            )
            noteTheEarlierDeployGoesOn(anEarlierDeployWasLeftWorking, course: course, sectionNumber: sectionNumber)
            // A job under ANOTHER name — one set before #237 — still has its
            // plist, because nothing is deleted until the new job is accepted.
            // Hand it back rather than lose it. A job under THIS label was
            // overwritten by the write above and is gone, as it always was.
            //
            // Each line names the job it is about (#237 review, L3): in the
            // rare folder holding BOTH — an older copy of the app still
            // running — the one that STANDS is the old-named job, and the one
            // LOST is the one under this label, whichever is earlier.
            var handedBack: [Agent] = []
            var overwritten: [Agent] = []
            for agent in existing {
                if agent.label == label {
                    overwritten.append(agent)
                } else {
                    handedBack.append(agent)
                }
            }
            if !handedBack.isEmpty && bootstrapEveryOne(of: plistURLs(of: handedBack), runner: runner) {
                if let standing = earliestUpcoming(of: handedBack) {
                    ActivityTrail.note(
                        .scheduledDeployCouldNotBeSet,
                        "could not set a scheduled deploy for \(dayAndTimeText(when)); "
                            + "the one set for \(dayAndTimeText(standing)) still stands",
                        course: course.code,
                        section: sectionNumber
                    )
                }
                noteTheReplacedDeployWasLost(
                    earliestUpcoming(of: overwritten), course: course, sectionNumber: sectionNumber
                )
            } else {
                noteTheReplacedDeployWasLost(alreadySet, course: course, sectionNumber: sectionNumber)
            }
            return "macOS would not accept the scheduled deploy: \(failure)"
        }

        // The new job is in. NOW the old ones under other names go — plist and
        // wrapper both, the way a cancel takes them, so no runnable copy is
        // left on disk.
        for agent in existing where agent.label != label {
            try? FileManager.default.removeItem(at: agent.plistURL)
            try? FileManager.default.removeItem(at: ScheduledDeploy.scriptURL(label: agent.label))
        }
        // Written only now the new job is in, so a re-set macOS refused
        // ("could not set a scheduled deploy…") never also says it was set
        // again (#439 review, finding 11).
        if anEarlierDeployWasLeftWorking {
            ActivityTrail.note(
                .scheduledDeploySetAgainWhileItsDeployWorked,
                "set this section's deploy again while its earlier deploy was still working — "
                + "that deploy will finish on its own",
                course: course.code,
                section: sectionNumber
            )
        }
        if let replacing {
            // "It went on Saturday; I set it for Friday" is otherwise a report
            // nothing can answer: the old job leaves no file behind.
            ActivityTrail.note(
                .scheduledDeployReplaced,
                "replaced the deploy set for \(dayAndTimeText(replacing)) "
                    + "with one set for \(dayAndTimeText(when))",
                course: course.code,
                section: sectionNumber
            )
        }
        return nil
    }

    /// A re-set that FAILED has still ended a working run's app (the boot-out
    /// comes first), and the deploy that app started still goes out (#439).
    /// "Set again" would be untrue here, so this says only what is: under
    /// the could-not-be-set event, beside the line that says the new one
    /// was not set (#439 fixes review, finding 2).
    private static func noteTheEarlierDeployGoesOn(_ wasLeftWorking: Bool, course: Course, sectionNumber: Int) {
        if !wasLeftWorking {
            return
        }
        ActivityTrail.note(
            .scheduledDeployCouldNotBeSet,
            "this section's earlier deploy was still working, and will finish on its own",
            course: course.code,
            section: sectionNumber
        )
    }

    /// The earliest moment still ahead among some jobs, or nil — the same
    /// reading `nextRun` makes, for a list already in hand.
    private static func earliestUpcoming(of agents: [Agent], now: Date = Date()) -> Date? {
        var earliest: Date?
        for agent in agents {
            guard let moment = agent.scheduledFor, moment > now else {
                continue
            }
            if let soonestSoFar = earliest, soonestSoFar <= moment {
                continue
            }
            earliest = moment
        }
        return earliest
    }

    /// The plist of every job in a list.
    private static func plistURLs(of agents: [Agent]) -> [URL] {
        var result: [URL] = []
        for agent in agents {
            result.append(agent.plistURL)
        }
        return result
    }

    /// Hands every plist still on disk back to macOS. True only when there was
    /// at least one and every one was accepted.
    private static func bootstrapEveryOne(of plists: [URL], runner: LaunchControlRunning) -> Bool {
        var anyRestored: Bool = false
        var allRestored: Bool = true
        for plist in plists {
            if !FileManager.default.fileExists(atPath: plist.path) {
                continue
            }
            if runner.bootstrap(plistURL: plist) == nil {
                anyRestored = true
            } else {
                allRestored = false
            }
        }
        return anyRestored && allRestored
    }

    /// A scheduled deploy was ASKED FOR and refused before anything was
    /// written — by the schedule sheet's button, or by `schedule_deploy`
    /// from either assistant (GitHub #322). Not by the approval card or
    /// `plan_scheduled_deploy`: those are advisory and repeat.
    ///
    /// Names the destination the refusal was reached for, because that is
    /// what #322 needed and nothing on the trail said: the teacher had saved
    /// the course as deploying to a folder, and the assistant refused it as
    /// "never deployed" from a copy that still said Netlify. With this line
    /// the contradiction sits two lines under "saved the settings", readable
    /// without the code. The destination is named by KIND — a folder's path
    /// is not written here — and only the refusal's first sentence is kept.
    ///
    /// Which destination (#396): the one the refusal was reached for
    /// (`ScheduledDeployPlan.refusedOver`), so a course that deploys to
    /// Netlify AND Cloudflare Pages, refused over the Cloudflare Account ID,
    /// reads "deploying to Cloudflare Pages" — until #396 it named the
    /// PRIMARY whatever the cause, and said "deploying to Netlify" above a
    /// sentence about Cloudflare. A refusal that is not about a destination
    /// (a time already passed, a course kept for reference) names every
    /// destination by kind, which for a course with one is what it always said.
    ///
    /// Takes the PLAN rather than its parts, so a caller cannot hand over
    /// the refusal without the destination that caused it (the #396
    /// implementation review's S1): the refusal, the moment, the section and
    /// the cause are all read from the one value. A plan with no refusal
    /// writes nothing. `course` is the copy the plan was made from — the one
    /// read at the act.
    static func noteRefusedBeforeAnythingWasWritten(plan: ScheduledDeployPlan, course: Course) {
        guard let refusal = plan.problem else {
            return
        }
        var destination: String = MultiDestinationDeployRunner.joinedWithAnd(
            SettingsSaveNotice.destinationKinds(of: course.configuration)
        )
        if let refusedOver = plan.refusedOver {
            destination = refusedOver
        }
        ActivityTrail.note(
            .scheduledDeployCouldNotBeSet,
            "could not set a scheduled deploy for \(dayAndTimeText(plan.when)): refused before anything was written, "
                + "deploying to \(destination): \(firstSentence(of: refusal))",
            course: course.code,
            section: plan.sectionNumber
        )
    }

    /// The text up to and including its first full stop followed by a
    /// space, or all of it when there is none.
    static func firstSentence(of text: String) -> String {
        guard let end = text.range(of: ". ") else {
            return text
        }
        return String(text[text.startIndex..<end.lowerBound]) + "."
    }

    /// The new deploy's files could not be written. The old ones' plists are
    /// untouched on disk (the write that failed is atomic, and everything
    /// before it writes elsewhere), but they were booted out a moment ago — so
    /// they are handed back to macOS, and the trail says what is TRUE: the
    /// deploy already set still stands, or, if macOS would not take it back,
    /// that it was turned off. Silent when nothing was set.
    ///
    /// Known and left as it was: the one-shot script is written BEFORE the
    /// plist, at the same path for the section, so an old plist restored here
    /// runs whatever script the failed attempt managed to write. (Only for a
    /// job under THIS label; one set before #237 has its own script.)
    private static func noteTheOldDeployAfterAFailedWrite(
        _ alreadySet: Date?,
        plists: [URL],
        runner: LaunchControlRunning,
        when: Date,
        course: Course,
        sectionNumber: Int
    ) {
        let notSet: String = "could not set a scheduled deploy for \(dayAndTimeText(when))"
        guard let alreadySet else {
            ActivityTrail.note(
                .scheduledDeployCouldNotBeSet, notSet, course: course.code, section: sectionNumber
            )
            return
        }
        if bootstrapEveryOne(of: plists, runner: runner) {
            ActivityTrail.note(
                .scheduledDeployCouldNotBeSet,
                notSet + "; the one set for \(dayAndTimeText(alreadySet)) still stands",
                course: course.code,
                section: sectionNumber
            )
            return
        }
        ActivityTrail.note(
            .scheduledDeployCouldNotBeSet, notSet, course: course.code, section: sectionNumber
        )
        noteTheReplacedDeployWasLost(alreadySet, course: course, sectionNumber: sectionNumber)
    }

    /// The old deploy was booted out to make way for a new one, and the new
    /// one then failed — so the teacher has NEITHER, and the refusal they are
    /// shown speaks only of the new one (issue #195's review). Filed under
    /// `scheduled deploy turned off`, whose job is exactly this: a deploy
    /// turned off by something other than the teacher asking. Silent when
    /// nothing was set — and NOT silent for the same minute, which the card
    /// rightly leaves unsaid but whose loss is still a loss.
    private static func noteTheReplacedDeployWasLost(
        _ replacing: Date?,
        course: Course,
        sectionNumber: Int
    ) {
        guard let replacing else {
            return
        }
        ActivityTrail.note(
            .scheduledDeployTurnedOff,
            "turned off the scheduled deploy set for \(dayAndTimeText(replacing)) "
                + "to make way for a new one that could not be set",
            course: course.code,
            section: sectionNumber
        )
    }

    /// A scheduled deploy goes out with any class dated after the next
    /// class as it is, and records their places (#475): the deploy is not
    /// held up for a question nobody is awake to answer. Read on the main
    /// thread, as the rest of this run's reading is.
    nonisolated static func classesDatedLaterLine(
        section: (courseDirectory: URL, courseCode: String, sectionNumber: Int)
    ) -> String? {
        return MainActor.assumeIsolated {
            let configURL: URL = section.courseDirectory.appendingPathComponent("course_config.json")
            guard let configuration = try? CourseConfiguration(contentsOf: configURL) else {
                return nil
            }
            let course: Course = Course(
                code: section.courseCode, directoryURL: section.courseDirectory, configuration: configuration
            )
            let flagged: [ClassesDatedLater.Flagged] = ClassesDatedLater.flagged(
                forSection: section.sectionNumber, in: course, today: CalendarDay.today()
            )
            return ClassesDatedLater.wentOutLine(flagged, noun: configuration.classNoun)
        }
    }

    /// What a scheduled run records once its script has ended: the section
    /// as published (when it was), then the classes dated after the next
    /// class it sent (#475) — the one function the run calls, so a test runs
    /// exactly what the run does.
    nonisolated static func recordTheRun(
        label: String?,
        section: (courseDirectory: URL, courseCode: String, sectionNumber: Int)?,
        fingerprint: String?,
        classesDatedLater line: String?,
        inHomeFolder home: URL? = nil,
        stamp: ((_ destinations: [String]) -> Bool)? = nil
    ) {
        let deployed: Bool = recordScheduledPublish(
            label: label, section: section, fingerprint: fingerprint, inHomeFolder: home, stamp: stamp
        )
        noteClassesDatedLaterWentOut(line, deployed: deployed, section: section)
    }

    /// The line above, on the trail — only for a run that DEPLOYED (its
    /// success sentinel was there): one that failed sent nothing out, and
    /// "deployed with" would be false.
    nonisolated static func noteClassesDatedLaterWentOut(
        _ line: String?, deployed: Bool,
        section: (courseDirectory: URL, courseCode: String, sectionNumber: Int)?
    ) {
        guard deployed, let line, let section else {
            return
        }
        ActivityTrail.note(.laterClassesWentOut, line, course: section.courseCode, section: section.sectionNumber)
    }

    /// Run the one-shot script and leave, without ever becoming an app.
    ///
    /// Never returns. Same shape as `AssistMCPServer.serve` for the same
    /// reason: a process launched to do one job must not put a window on
    /// screen, register fonts, or touch the teacher's saved window state.
    ///
    /// Output is not captured here — launchd already points the agent's
    /// stdout and stderr at the section's log, and this process inherits
    /// them, so the script's own output lands where it always did.
    nonisolated static func runScheduled(
        script: String,
        section: (courseDirectory: URL, courseCode: String, sectionNumber: Int)? = nil,
        now: Date = Date()
    ) -> Never {
        // #475: the classes dated after the next class this run sends, read
        // when it is set to run and written on the trail once it has deployed.
        var classesDatedLaterGoingOut: String?

        // IS THIS STILL THE DAY IT WAS FOR? Asked before anything else
        // happens, because the answer can be no.
        //
        // A deploy missed while the Mac was off is started at the next login,
        // however long after that is (`ScheduledDeployJob`). And
        // `StartCalendarInterval` carries no year, so one a released version
        // set comes due on the same date TWELVE MONTHS LATER — against
        // whatever is in the working folder by then. Russell's
        // decision, 2026-09-20: a scheduled deploy is a one-off and must never
        // recur annually.
        //
        // This check reaches plists ALREADY ON DISK, which is why it is the
        // load-bearing half rather than the sweep: every released plist's
        // `ProgramArguments[0]` is the app's own binary, so an upgraded app
        // runs the new check for an old job the moment it next tries to fire.
        let moment: Date? = intendedMoment(forScript: script)
        let allowedDays: Int = allowedLatenessDays(forSection: section)
        if !ScheduledDeployLateness.mayStillRun(
            intendedMoment: moment, now: now, allowedDays: allowedDays
        ) {
            standDown(script: script, section: section, now: now)
        }

        // IS THIS SECTION'S EARLIER DEPLOY STILL WORKING? (#439) Setting the
        // section again while its run worked ended that run's app, and the
        // deploy it started may still be going, under this run's own script
        // name. Wait for it, up to thirty minutes, before anything else: the
        // launchers would refuse this run's legs while it works.
        //
        // Asked whether or not the plist names a section: the wait needs only
        // the script, and a pre-v1.2.0 run that skipped it would go straight
        // to legs the launchers refuse (#439 review, finding 8). Only the
        // trail line needs the section; `standDown` takes a nil section
        // already (it then writes no outcome record, as for lateness).
        switch waitForTheEarlierDeploy(script: script) {
        case .goAhead(let waited, let didWait):
            if didWait, let section {
                ActivityTrail.note(
                    .scheduledDeployWaitedForItsEarlierDeploy,
                    "a scheduled deploy waited \(Int(waited.rounded())) seconds for this section's "
                    + "earlier deploy to finish, then went ahead",
                    course: section.courseCode,
                    section: section.sectionNumber
                )
            }
        case .standDown(let waited):
            if let section {
                ActivityTrail.note(
                    .scheduledDeployWaitedForItsEarlierDeploy,
                    "a scheduled deploy waited \(Int(waited.rounded())) seconds for this section's "
                    + "earlier deploy to finish, and stood down",
                    course: section.courseCode,
                    section: section.sectionNumber
                )
            }
            standDown(script: script, section: section, now: Date(), kind: .earlierDeployStillWorking)
        }

        // IS ANOTHER PROGRAM BUILDING THIS COURSE? (#156) An assistant working
        // from another app, the teacher's own window, another copy of
        // Plantoir: two builds of one section clear the same folder, so this
        // waits for the other to finish — up to ten minutes, looking every
        // fifteen seconds — and then takes `build` and `publish` leases of its
        // own so the others wait for IT. Still busy after ten minutes, it
        // stands down and says so rather than spoil both. A pre-v1.2.0 plist
        // names no section, so there is no course to ask about and it goes
        // ahead as it always did.
        var leasesTaken: [URL] = []
        if let section {
            let coursesDirectory: URL = section.courseDirectory.deletingLastPathComponent()
            let answer: CourseWait = waitForTheCourse(
                courseCode: section.courseCode, coursesDirectory: coursesDirectory,
                section: section.sectionNumber
            )
            switch answer {
            case .goAhead(let leases, let waited, let waitedFor):
                leasesTaken = leases
                if let waitedFor {
                    ActivityTrail.note(
                        .scheduledPublishWaitedForTheCourse,
                        "a scheduled deploy waited \(Int(waited.rounded())) seconds while the course was "
                        + WorkLeaseFiles.describe(waitedFor) + ", then went ahead",
                        course: section.courseCode,
                        section: section.sectionNumber
                    )
                }
            case .standDown(let holding, let waited):
                ActivityTrail.note(
                    .scheduledPublishWaitedForTheCourse,
                    "a scheduled deploy waited \(Int(waited.rounded())) seconds while the course was "
                    + WorkLeaseFiles.describe(holding) + ", and stood down",
                    course: section.courseCode,
                    section: section.sectionNumber
                )
                standDown(script: script, section: section, now: Date(), kind: .courseWasBusy)
            }
        }

        // WHERE DOES THE COURSE DEPLOY NOW? (#323) Read after the lateness
        // check and after the wait, so a Save made while this run waited
        // counts. The wrapper is written afresh from the settings as they are
        // and run; one that would be refused now is not run at all. A plist
        // from before v1.2.0 names no section, so there is nothing to read
        // and it runs its wrapper as written — the one stale path left.
        // #1071 D6b: what the run's folder legs keep what they replace in
        // (kept folder's path, destination's path), and the file its build
        // reports its preflight's changes in, as an app deploy's.
        // Filled on this thread only, inside the reading just below; kept in
        // a lock so the main-actor reading may fill it with the compiler's
        // check (#1094).
        let runsFolderLegs: LockedValue<[String: String]> = LockedValue([:])
        var runsReportFile: URL?
        // How the folder's tools were brought up to date, for how much longer
        // this run took after an update (#836).
        var toolsCopy: ScheduledRunFolderRefresh.Report?
        if let section, let jobLabel = ScheduledDeploy.label(fromScriptPath: script) {
            let runsWorkingFolder: URL = workingFolderURL(forCourseDirectory: section.courseDirectory)
            runsReportFile = PreviewSettingsStep.newReportFile(forWorkingFolder: runsWorkingFolder)
            let environment: [String: String] = ProcessInfo.processInfo.environment
            // This process IS the app (same bundle, same defaults domain), so
            // the Account ID is the one the teacher set; measured under
            // launchd before this shipped — docs 07, "#323".
            let reading: RunReading = MainActor.assumeIsolated {
                let accountID: String = PlantoirDefaults.shared.string(forKey: AppSettings.cloudflareAccountIDKey) ?? ""
                return readAtTheRun(
                    label: jobLabel,
                    section: section,
                    scheduledTo: scheduledDestinations(from: environment),
                    cloudflareAccountID: accountID,
                    keepingFolderLegsIn: { (destinationPath: String) -> URL in
                        let kept: URL = UndoDeployRecord.newKeptPlace(forWorkingFolder: runsWorkingFolder)
                        runsFolderLegs.change { (legs: inout [String: String]) -> Void in
                            legs[kept.path] = destinationPath
                        }
                        return kept
                    },
                    buildReportFile: runsReportFile
                )
            }
            let stands: Bool = jobStillStands(label: jobLabel, environment: environment)
            var wrapper: WrapperWrite?
            if stands, case .deploy(let command, _, _) = reading {
                wrapper = writeTheRunsWrapper(command, to: URL(fileURLWithPath: script))
            }
            let step: RunStep = whatTheRunDoes(reading: reading, jobStillStands: stands, wrapper: wrapper)
            if let line = trailLineAtTheRun(step: step, reading: reading) {
                ActivityTrail.note(
                    .scheduledPublishReadTheSettings, line,
                    course: section.courseCode, section: section.sectionNumber
                )
            }
            switch step {
            case .run:
                clearTheOldNamedRecord(label: jobLabel, section: section, homeFolder: RealHome.forFiles)
                // Classes dated after the next class (#475) go out as they
                // are — there is nobody at half six to ask. Read NOW, as the
                // pages that go out; written on the trail only once the run
                // has deployed (#457 batch B's review, note 9).
                classesDatedLaterGoingOut = classesDatedLaterLine(section: section)
                // THE FOLDER'S OWN TOOLS, brought up to date (#748 part 4).
                // The wrapper written just above is this version's, but it
                // runs the folder's `preview.sh` and `deploy.sh`, which hash
                // the folder's `.toolchain/` to choose the website builder;
                // the window refreshes those when it opens a folder, and after
                // an update installed overnight nobody has. Holding the
                // course's leases, after the settings decision (so a run that
                // stands down copies nothing) and after the classes going out
                // are read, before anything runs. It never stops the deploy:
                // `ScheduledRunFolderRefresh.decide`.
                let refresh: ScheduledRunFolderRefresh.Report = ScheduledRunFolderRefresh.bringUpToDate(
                    workingFolder: workingFolderURL(forCourseDirectory: section.courseDirectory)
                )
                toolsCopy = refresh
                if let line = ScheduledRunFolderRefresh.trailLine(for: refresh) {
                    ActivityTrail.note(
                        .scheduledDeployGotItsFolderReady, line,
                        course: section.courseCode, section: section.sectionNumber
                    )
                }
                // A front page left refused by Done or by an assistant is
                // changed first, as a pressed Deploy does (#1175, ruling
                // 230.2); still refused, the deploy goes ahead as it is.
                MainActor.assumeIsolated {
                    putTheFrontPageRight(section: section)
                }
            case .leaveQuietly:
                for lease in leasesTaken {
                    WorkLeaseFiles.remove(at: lease)
                }
                exit(0)
            case .standDown(let refusal):
                // The leases go FIRST: `standDown` never returns, and until
                // #323 it was only ever reached holding none, so a refusal
                // here would otherwise leave the course reading as busy until
                // they went stale.
                for lease in leasesTaken {
                    WorkLeaseFiles.remove(at: lease)
                }
                standDown(
                    script: script, section: section, now: Date(),
                    kind: .couldNotRunAsSetNow, reason: refusal.reasonClause
                )
            }
        }

        // The job's own name, from the script it was started with — NEVER
        // rebuilt from the course, section and folder (#237). On a Mac that
        // has just been updated every pending job carries the label from
        // before #237, and its wrapper has that label's log and success note
        // baked in: a rebuilt label would read an empty log, miss the success
        // note (the section left " — Edited" after a good publish) and boot
        // out a job that does not exist, leaving the real one loaded.
        let label: String? = ScheduledDeploy.label(fromScriptPath: script)

        // Taken BEFORE anything runs, for the same reason the Deploy
        // button takes it before its own build: a page edited while an
        // overnight publish is running did not go out, and stamping the
        // finishing state would mark it published.
        var fingerprintBeforeRunning: String?
        var logSizeBeforeRunning: UInt64 = 0
        if let section {
            fingerprintBeforeRunning = SectionPublishState.fingerprint(
                courseDirectory: section.courseDirectory,
                sectionNumber: section.sectionNumber,
                rule: SectionPublishState.currentFingerprintRule
            )
            // launchd APPENDS to this log and nothing truncates it, so where it
            // ends now is where this run's own output begins.
            if let label {
                logSizeBeforeRunning = logSize(label: label)
            }
        }
        // #1071 D6: the fragments there before the run, so the step records
        // only those the run made.
        var fragmentsBeforeRunning: Set<String> = []
        if let section {
            fragmentsBeforeRunning = UndoDeployRecord.fragmentNames(in: UndoDeployRecord.fragmentFolder(
                courseDirectory: section.courseDirectory, section: section.sectionNumber
            ))
        }

        let process: Process = Process()
        process.executableURL = URL(fileURLWithPath: "/bin/bash")
        process.arguments = [script]
        // This is the script that runs deploy.sh at half six, so it needs to
        // find the same programs the app does. It would inherit them from the
        // agent's own PATH today — but only because the plist above sets one,
        // and a second answer to "where are the helpers" is how the first one
        // drifts.
        process.environment = HelperPrograms.environment()
        let wrapperStarted: Date = Date()
        do {
            try process.run()
            process.waitUntilExit()
            // How much longer this run took because Plantoir had been updated
            // (#836), first, so the notice a teacher is looking at says it as
            // near to at once as it can.
            if let section, let label {
                ScheduledPublishOutcome.addSecondsLonger(
                    LongerScheduledDeploy.secondsLonger(
                        toolsCopy: toolsCopy,
                        log: textOfLog(at: logURL(label: label), fromByteOffset: logSizeBeforeRunning) ?? ""
                    ),
                    writtenSince: wrapperStarted,
                    inHomeFolder: RealHome.forFiles,
                    course: section.courseCode,
                    section: section.sectionNumber,
                    folderID: folderIDForRun(label: label, section: section)
                )
            }
            // Which folder this run's build could not open, if that is what
            // stopped it (#870), as early and for the same reason.
            if let section, let label {
                ScheduledPublishOutcome.addFolderNotOpened(
                    log: textOfLog(at: logURL(label: label), fromByteOffset: logSizeBeforeRunning) ?? "",
                    writtenSince: wrapperStarted,
                    inHomeFolder: RealHome.forFiles,
                    course: section.courseCode,
                    section: section.sectionNumber,
                    folderID: folderIDForRun(label: label, section: section)
                )
            }
            // #1071 D6: the run is one step on its working folder's list,
            // and the Schedule Deploy step that set it leaves the list.
            // The step is recorded inside `stamp` when the run stamps, so
            // the classes-dated-later line hears whether the stamp was
            // really written (review of D6, LOW 2); otherwise just after.
            var logText: String?
            if let label {
                logText = textOfLog(at: logURL(label: label), fromByteOffset: logSizeBeforeRunning)
            }
            var recorded: Bool = false
            let recordTheStep = { (stampDestinations: [String]?) -> Bool in
                recorded = true
                guard let section else {
                    return false
                }
                return UndoScheduledDeployRun.record(
                    job: label, courseCode: section.courseCode, courseDirectory: section.courseDirectory,
                    section: section.sectionNumber, logText: logText, fragmentsBefore: fragmentsBeforeRunning,
                    fingerprint: fingerprintBeforeRunning, stampDestinations: stampDestinations,
                    folderLegs: runsFolderLegs.value, buildReportFile: runsReportFile
                )
            }
            recordTheRun(
                label: label, section: section, fingerprint: fingerprintBeforeRunning,
                classesDatedLater: classesDatedLaterGoingOut,
                stamp: { (destinations: [String]) -> Bool in
                    return recordTheStep(destinations)
                }
            )
            if !recorded {
                _ = recordTheStep(nil)
            }
            // Publishes regardless; the findings are kept for somebody to read
            // when they are next at the machine.
            recordFolderProblems(
                label: label, section: section, fromByteOffset: logSizeBeforeRunning
            )
            // The trail line for a run that stopped, written HERE rather than
            // when a teacher opens the section. This process IS Plantoir
            // (--run-scheduled-deploy), so the redactor and the trail are
            // loaded — and a teacher who never opens the section is exactly
            // the one who reports "my site did not update", so a line that
            // waits for them to look is a line they never get.
            if let section {
                let folderID: String = folderIDForRun(label: label, section: section)
                // A job set before #237 ran a wrapper that wrote the record
                // under the old, folder-less name. File it under this folder's
                // before anything reads it, so the badge that shows it is this
                // folder's and never another's.
                ScheduledPublishOutcome.fileUnderTheFolder(
                    inHomeFolder: RealHome.forFiles,
                    course: section.courseCode,
                    section: section.sectionNumber,
                    folderID: folderID,
                    jobLabel: label
                )
                ScheduledPublishOutcome.noteOnTrail(
                    inHomeFolder: RealHome.forFiles,
                    course: section.courseCode,
                    section: section.sectionNumber,
                    folderID: folderID
                )
            }
            // The build and the publish are over, so the leases go before
            // anything that could end this process — booting the job out
            // below ends it.
            for lease in leasesTaken {
                WorkLeaseFiles.remove(at: lease)
            }
            // LAST, once the work above is done. See the note in
            // oneShotCommand: this used to be the wrapper's final line, which
            // killed this process before any of the three calls above ran.
            // The notification (#212) goes out first, for the same reason.
            // The job is booted out by the LABEL it was started with (#237).
            let status: Int32 = process.terminationStatus
            let courseCode: String? = section?.courseCode
            let sectionNumber: Int? = section?.sectionNumber
            var noticeFolderID: String?
            var noticeFolderPath: String?
            if let section {
                noticeFolderID = folderIDForRun(label: label, section: section)
                noticeFolderPath = workingFolderURL(forCourseDirectory: section.courseDirectory).path
            }
            announceThenLeave(
                courseCode: courseCode, sectionNumber: sectionNumber, folderID: noticeFolderID,
                workingFolderPath: noticeFolderPath
            ) {
                if let label {
                    bootOutAgent(label: label)
                }
                exit(status)
            }
        } catch {
            for lease in leasesTaken {
                WorkLeaseFiles.remove(at: lease)
            }
            FileHandle.standardError.write(Data(
                "Plantoir could not run the scheduled deploy: \(error.localizedDescription)\n".utf8
            ))
            exit(1)
        }
    }

    // MARK: - Where it deploys is read when it runs (#323)

    /// Why a run could not deploy the way the course is set now.
    nonisolated enum RunRefusal: Equatable, Sendable {

        // MARK: - Cases

        /// Something the schedule sheet would refuse now.
        case refused(ScheduledDeployRefusal)

        /// The course's settings file was gone or would not parse. Fails
        /// CLOSED, the opposite of the lateness window's default, because a
        /// destination has no safe default: guessing where to deploy is the
        /// fault #323 is about.
        case settingsCouldNotBeRead

        /// The settings were read, but the run could not write its wrapper
        /// (the #323 plan review's M2). Said as what happened, never as "could
        /// not read the settings", which would be false.
        case wrapperCouldNotBeWritten

        // MARK: - Computed properties

        /// The clause the record carries as its second line, and the trail
        /// line's reason. True at the run, with no remedy and no path.
        var reasonClause: String {
            switch self {
            case .refused(let refusal):
                return refusal.reasonClause
            case .settingsCouldNotBeRead:
                return ScheduledDeployWording.settingsCouldNotBeRead
            case .wrapperCouldNotBeWritten:
                return ScheduledDeployWording.wrapperCouldNotBeWritten
            }
        }
    }

    /// What the settings said at the run: deploy with this wrapper, or not.
    nonisolated enum RunReading: Equatable, Sendable {
        case deploy(command: String, destinations: [String], scheduledTo: [String]?)
        case refuse(RunRefusal, destinationsNow: [String], scheduledTo: [String]?)
    }

    /// What writing the run's wrapper did.
    nonisolated enum WrapperWrite: Equatable, Sendable {

        /// Written, over the job's own wrapper.
        case written

        /// There was no wrapper to write over: the job was cancelled a moment
        /// ago (cancelling deletes the wrapper before the plist). Nothing is
        /// written, so a cancelled deploy cannot be brought back to life.
        case wasGone

        /// The write failed.
        case failed
    }

    /// The one decision the run makes after reading the settings.
    nonisolated enum RunStep: Equatable, Sendable {

        /// Run the wrapper just written.
        case run

        /// Deploy nothing, clear the job away, and say why.
        case standDown(RunRefusal)

        /// The job was cancelled or replaced while the run waited: deploy
        /// nothing, write no record and no notification, and leave — the
        /// teacher did this, and a new job under the same name must not be
        /// booted out.
        case leaveQuietly
    }

    /// Reads the course's settings AT THE RUN and writes the wrapper from
    /// them, or says why it will not (GitHub #323).
    ///
    /// Until #323 the wrapper written at scheduling was what ran, with every
    /// destination's `deploy.sh` arguments baked into it — so a course moved
    /// to a folder after scheduling published to the OLD place at half six
    /// and reported success. Everything `destinationRefusal` refuses is asked
    /// again here: reading the destination WITHOUT the refusals would let a
    /// course switched to a Cloudflare Pages destination never deployed to
    /// publish to a guessed project name and report success, because
    /// `publish_to_cloudflare` never refuses a first deploy.
    ///
    /// Pure apart from reading the settings file, so it is tested directly;
    /// the run (`runScheduled`, which never returns) only acts on the answer.
    /// `scheduledTo` is passed through for the trail and NEVER used to decide.
    static func readAtTheRun(
        label: String,
        section: (courseDirectory: URL, courseCode: String, sectionNumber: Int),
        scheduledTo: [String]?,
        cloudflareAccountID: String,
        homeFolder: URL = RealHome.forFiles,
        keepingFolderLegsIn keptPlace: ((_ destinationPath: String) -> URL)? = nil,
        buildReportFile: URL? = nil
    ) -> RunReading {
        guard let course = courseOfTheRun(section: section) else {
            return .refuse(.settingsCouldNotBeRead, destinationsNow: [], scheduledTo: scheduledTo)
        }
        let deploying: DeployPlan = deployPlan(
            course: course, sectionNumber: section.sectionNumber, cloudflareAccountID: cloudflareAccountID,
            keepingFolderLegsIn: keptPlace, buildReportFile: buildReportFile
        )
        if let refusal = destinationRefusal(
            course: course, sectionNumber: section.sectionNumber, cloudflareAccountID: cloudflareAccountID
        ) {
            return .refuse(.refused(refusal), destinationsNow: deploying.descriptions, scheduledTo: scheduledTo)
        }
        let command: String = "#!/bin/bash\n" + oneShotCommand(
            label: label,
            folderID: folderIDForRun(label: label, section: section),
            courseCode: course.code,
            sectionNumber: section.sectionNumber,
            workspaceURL: workingFolderURL(forCourseDirectory: course.directoryURL),
            deployArgumentsList: deploying.argumentsList,
            destinationTypes: deploying.types,
            destinationDescriptions: deploying.descriptions,
            homeFolder: homeFolder,
            buildReportFile: buildReportFile
        ) + "\n"
        return .deploy(command: command, destinations: deploying.descriptions, scheduledTo: scheduledTo)
    }

    /// The front page Done or an assistant left refused, changed before a
    /// scheduled run builds (#1175, ruling 230.2).
    static func putTheFrontPageRight(
        section: (courseDirectory: URL, courseCode: String, sectionNumber: Int)
    ) {
        guard let course = courseOfTheRun(section: section) else {
            return
        }
        FrontPageLeftBehind.putRight(forSection: section.sectionNumber, in: course)
    }

    /// The course a run is for, as its settings are now, or nil when they
    /// cannot be read.
    private static func courseOfTheRun(
        section: (courseDirectory: URL, courseCode: String, sectionNumber: Int)
    ) -> Course? {
        let coursesFolder: URL = section.courseDirectory.deletingLastPathComponent()
        // Found the way the lateness window finds it: the exact name first,
        // then a UNIQUE sanitised match (a job set before the course code went
        // into the plist carries only its label's spelling).
        guard let folderName = ScheduledDeployLateness.courseFolderName(
            matching: section.courseCode, inCoursesFolder: coursesFolder
        ) else {
            return nil
        }
        let courseDirectory: URL = coursesFolder.appendingPathComponent(folderName)
        guard let configuration = try? CourseConfiguration(
            contentsOf: courseDirectory.appendingPathComponent("course_config.json")
        ) else {
            return nil
        }
        return Course(code: folderName, directoryURL: courseDirectory, configuration: configuration)
    }

    /// Whether the job this run was started for still stands: its plist is
    /// still on disk AND still names this run's moment (the #323 plan
    /// review's M1).
    ///
    /// Only the wrapper's own first line removes the plist, and it has not
    /// run yet, so a missing plist means the teacher cancelled it while this
    /// run waited (#156 waits up to ten minutes). A plist naming another
    /// moment means it was scheduled again under the same name. Either way
    /// this run must not deploy — and, now that it writes its wrapper afresh,
    /// the deleted wrapper is no longer what stops it, so this is.
    nonisolated static func jobStillStands(
        label: String,
        environment: [String: String] = ProcessInfo.processInfo.environment
    ) -> Bool {
        let plistURL: URL = plistURLOnDisk(label: label)
        if !FileManager.default.fileExists(atPath: plistURL.path) {
            return false
        }
        guard let stamp = environment[scheduledForKey],
              let thisRunsMoment = ISO8601DateFormatter().date(from: stamp) else {
            // A job set before the moment was recorded: the plist being there
            // is all there is to go on.
            return true
        }
        guard let standing = agent(readingPlistAt: plistURL)?.scheduledFor else {
            return false
        }
        return standing == thisRunsMoment
    }

    /// Writes the run's wrapper over the job's own — only if it is still
    /// there — and says what happened.
    ///
    /// Write-if-exists, so a job cancelled a moment ago (its wrapper deleted
    /// first) is not brought back. The permissions are not a condition: the
    /// run starts `/bin/bash <script>`, so the executable bit does not matter,
    /// and a failure to set it must not cancel a publish over nothing.
    nonisolated static func writeTheRunsWrapper(_ command: String, to scriptURL: URL) -> WrapperWrite {
        if !FileManager.default.fileExists(atPath: scriptURL.path) {
            return .wasGone
        }
        do {
            try command.write(to: scriptURL, atomically: true, encoding: .utf8)
        } catch {
            return .failed
        }
        try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: scriptURL.path)
        return .written
    }

    /// The run's decision, as a pure function (the #323 plan review's M2).
    ///
    /// **The only way to `.run` is a wrapper written from the settings just
    /// read.** There is no path that runs the wrapper left on disk from
    /// scheduling: that is the stale deploy #323 exists to stop.
    nonisolated static func whatTheRunDoes(
        reading: RunReading,
        jobStillStands: Bool,
        wrapper: WrapperWrite?
    ) -> RunStep {
        if !jobStillStands {
            return .leaveQuietly
        }
        switch reading {
        case .refuse(let refusal, _, _):
            return .standDown(refusal)
        case .deploy:
            guard let wrapper else {
                return .standDown(.wrapperCouldNotBeWritten)
            }
            switch wrapper {
            case .written:
                return .run
            case .wasGone:
                return .leaveQuietly
            case .failed:
                return .standDown(.wrapperCouldNotBeWritten)
            }
        }
    }

    /// The line `scheduled publish read the course's settings` carries, or
    /// nil when there is nothing to say.
    ///
    /// Written ONLY when something differs from what the teacher was told:
    /// a run that went ahead somewhere other than where it was set to go
    /// (shape A), or one that stood down (shape B). A run that went where it
    /// was set to writes nothing here — `scheduled publish finished` already
    /// names where it went, and a line per run saying "the same as before" is
    /// noise. A job set before #323 recorded no promise, so it is never
    /// "somewhere else".
    nonisolated static func trailLineAtTheRun(step: RunStep, reading: RunReading) -> String? {
        switch step {
        case .leaveQuietly:
            return nil
        case .run:
            guard case .deploy(_, let destinations, let scheduledTo) = reading,
                  let scheduledTo, scheduledTo != destinations else {
                return nil
            }
            return "a scheduled deploy was set to deploy to " + scheduledTo.joined(separator: ", ")
                + "; the course deploys to " + destinations.joined(separator: ", ")
                + " now, so it is deploying there"
        case .standDown(let refusal):
            var line: String = "a scheduled deploy could not go ahead the way the course is set now ("
                + refusal.reasonClause + ")"
            var now: [String] = []
            var then: [String]?
            switch reading {
            case .refuse(_, let destinationsNow, let scheduledTo):
                now = destinationsNow
                then = scheduledTo
            case .deploy(_, let destinations, let scheduledTo):
                now = destinations
                then = scheduledTo
            }
            if let then, !now.isEmpty, then != now {
                line += "; it was set to deploy to " + then.joined(separator: ", ")
                    + ", and the course deploys to " + now.joined(separator: ", ") + " now"
            }
            return line
        }
    }

    /// Where the deploy was set to go, from the environment launchd hands the
    /// run — or nil for a job set before #323, or a value that does not read.
    nonisolated static func scheduledDestinations(from environment: [String: String]) -> [String]? {
        guard let text = environment[scheduledToKey],
              let data = text.data(using: .utf8),
              let decoded = try? JSONSerialization.jsonObject(with: data),
              let list = decoded as? [String] else {
            return nil
        }
        return list
    }

    /// Before the run's own wrapper runs, for a job set before #237: remove
    /// the record under the OLD, folder-less name (the #323 plan review's H1).
    ///
    /// That job's own wrapper used to clear it as its first act. The wrapper
    /// written at the run files its record under the folder's name instead,
    /// so nothing would clear the old one — and `fileUnderTheFolder`, which
    /// runs after every such job, would then move LAST WEEK's record over
    /// tonight's: a failed run announced as last week's success. Removing it
    /// here does what the old first line did, and drains the orphan.
    nonisolated static func clearTheOldNamedRecord(
        label: String,
        section: (courseDirectory: URL, courseCode: String, sectionNumber: Int),
        homeFolder: URL
    ) {
        if folderID(fromLabel: label) != nil {
            return
        }
        try? FileManager.default.removeItem(at: ScheduledPublishOutcome.legacyRecordURL(
            inHomeFolder: homeFolder, course: section.courseCode, section: section.sectionNumber
        ))
    }

    // MARK: - Waiting for this section's earlier deploy (#439)

    /// What `waitForTheEarlierDeploy` decided.
    enum EarlierDeployWait: Equatable {

        /// Nothing of this section's is working any more. `didWait` is false
        /// when nothing was working in the first place, which is nearly always.
        case goAhead(waited: TimeInterval, didWait: Bool)

        /// The earlier deploy was still working after the longest wait.
        case standDown(waited: TimeInterval)
    }

    /// How long a newly set run waits for its own section's earlier deploy.
    ///
    /// Thirty minutes, three times the course wait (Russell's ruling on #439,
    /// 2026-10-04): what is waited for is the SAME section's deploy, which
    /// normally ends, and a large course deploying to two places can take
    /// longer than ten minutes. Standing down after ten would all but promise
    /// that the deploy the teacher has just set never happens.
    nonisolated static let longestWaitForTheEarlierDeploy: TimeInterval = 1800

    /// Stands in for the process table in tests; nil reads the real one.
    nonisolated static let earlierDeployIsWorkingOverrideSeam: LockedValue<(@Sendable (String) -> Bool)?> = LockedValue(nil)

    /// `earlierDeployIsWorkingOverrideSeam`'s value, read and written under its lock (#1094).
    nonisolated static var earlierDeployIsWorkingOverride: (@Sendable (String) -> Bool)? {
        get {
            return earlierDeployIsWorkingOverrideSeam.value
        }
        set {
            earlierDeployIsWorkingOverrideSeam.value = newValue
        }
    }

    /// Waits while this section's EARLIER deploy is still working, before
    /// this run starts its own (GitHub #439).
    ///
    /// The earlier deploy is a "leftover run". Setting a section again boots
    /// its job out first — the order #237's "never briefly two agents" rests
    /// on — and the job is the running app, so a run that was working ends
    /// there (#409). The script that app started is a process group of its
    /// own and carries on building and uploading. It runs under this run's
    /// own name: the same label, so the same script path. The launchers
    /// refuse a second deploy of a section while that script runs
    /// (`deployWhileItsSectionDeploys`), so starting this run's script now
    /// would only have its first leg refused and the run recorded as
    /// stopped for a reason it did not have. Waiting is what the teacher
    /// meant: their new deploy goes out once the old one has.
    ///
    /// Its own loop rather than one more holder in `waitForTheCourse`: that
    /// wait reads work leases, and the leases of the app that was ended read
    /// as stale. A leftover run holds live ones of its own only while its
    /// `deploy.sh` runs (#962), not while it builds. This wait comes first
    /// and is the longer one, so those leases never cut it short.
    nonisolated static func waitForTheEarlierDeploy(
        script: String,
        now: () -> Date = { return Date() },
        pause: (TimeInterval) -> Void = { seconds in Thread.sleep(forTimeInterval: seconds) },
        isWorking: ((String) -> Bool)? = nil,
        longest: TimeInterval = ScheduledDeploy.longestWaitForTheEarlierDeploy,
        every: TimeInterval = ScheduledDeploy.lookAgainEvery
    ) -> EarlierDeployWait {
        let started: Date = now()
        var didWait: Bool = false
        while true {
            var working: Bool
            if let isWorking {
                working = isWorking(script)
            } else {
                working = ScheduledDeploy.anEarlierDeployIsWorking(script: script)
            }
            let waited: TimeInterval = now().timeIntervalSince(started)
            if !working {
                return .goAhead(waited: waited, didWait: didWait)
            }
            if waited >= longest {
                return .standDown(waited: waited)
            }
            didWait = true
            pause(every)
        }
    }

    /// Whether some OTHER process is running `script` right now as
    /// `/bin/bash <script>` — which, asked before this run starts its own,
    /// can only be a leftover run of the same section in the same folder.
    /// Read from the kernel's process list (`SameExecutableProcesses`), never
    /// from a file, so nothing left on disk can make a run wait.
    nonisolated static func anEarlierDeployIsWorking(script: String) -> Bool {
        if let override = earlierDeployIsWorkingOverride {
            return override(script)
        }
        let shells: [SameExecutableProcesses.Sighting] = SameExecutableProcesses.sightings(
            ofExecutableAt: "/bin/bash"
        )
        for shell in shells {
            if isTheRunsScript(arguments: shell.arguments, script: script) {
                return true
            }
        }
        return false
    }

    /// Whether a process's arguments are a shell running `script` as its
    /// program — `/bin/bash <script>`, exactly as `runScheduled` starts it.
    /// Not `bash -x <script>`, and not an editor or a pager holding the
    /// file: the same rule the launchers' reader applies to a script's name
    /// (`the_launchers_running`'s `program`). Arguments are whole here, so a
    /// path with a space ("Application Support") is one argument.
    nonisolated static func isTheRunsScript(arguments: [String], script: String) -> Bool {
        if arguments.count < 2 {
            return false
        }
        let program: String = URL(fileURLWithPath: arguments[0]).lastPathComponent
        if program != "bash" {
            return false
        }
        return SameExecutableProcesses.resolved(arguments[1]) == SameExecutableProcesses.resolved(script)
    }

    // MARK: - Waiting for another build of the course (#156)

    /// What `waitForTheCourse` decided.
    enum CourseWait: Equatable {

        /// The course is free and this run's own leases are on disk.
        /// `waitedFor` is the holding it waited on, or nil when it did not
        /// have to wait at all.
        case goAhead(leases: [URL], waited: TimeInterval, waitedFor: WorkLeaseFiles.Holding?)

        /// Still busy at the cap. Nothing of this run's is on disk.
        case standDown(WorkLeaseFiles.Holding, waited: TimeInterval)
    }

    /// The longest a publish set for later waits for another build of its
    /// course: ten minutes (#156, director's ruling, 2026-09-25 — reversible).
    /// Long enough for any ordinary build or deploy to finish; short enough
    /// that a run which then stands down is still early in the teacher's
    /// morning, when there is time to publish by hand.
    nonisolated static let longestWaitForTheCourse: TimeInterval = 600

    /// How often it looks again while waiting.
    nonisolated static let lookAgainEvery: TimeInterval = 15

    /// Waits until no other live program holds `build` or `publish` on the
    /// course, then takes this run's own `build` and `publish` leases and
    /// looks once more — take, then check — so that two runs, or a run and
    /// the window, cannot both go ahead.
    ///
    /// **The cap is measured on the WALL clock** (`now`, a `Date`): a Mac
    /// that sleeps part way through would otherwise pause the count, and a
    /// run woken at eight would still be "waiting" for the build it found at
    /// half six. It is synchronous because the scheduled run is (it never
    /// returns and has no app around it); the pause between looks is a
    /// blocking sleep of the interval, which is the intended behaviour — a
    /// paced re-check — rather than a guess at when something settles.
    ///
    /// Holds NOTHING while it waits, so the program it is waiting for is not
    /// itself made to wait. Every seam is injectable so a test can run the
    /// whole ten minutes in no time and stage the race exactly.
    ///
    /// **Its section, since #835** (the director's ruling on #835's plan):
    /// it waits only for work on its own section, or for work that names no
    /// section (Windows, an older Plantoir, course-wide work), and its own
    /// leases name its section, so a build of a sibling elsewhere neither
    /// holds it up nor is held up by it. `section` nil is the whole course,
    /// as before.
    nonisolated static func waitForTheCourse(
        courseCode: String,
        coursesDirectory: URL,
        section: Int? = nil,
        now: () -> Date = { return Date() },
        pause: (TimeInterval) -> Void = { seconds in Thread.sleep(forTimeInterval: seconds) },
        heldElsewhere: (() -> [WorkLeaseFiles.Holding])? = nil,
        longest: TimeInterval = ScheduledDeploy.longestWaitForTheCourse,
        every: TimeInterval = ScheduledDeploy.lookAgainEvery
    ) -> CourseWait {
        let started: Date = now()
        let deadline: Date = started.addingTimeInterval(longest)
        var lastSeen: WorkLeaseFiles.Holding? = nil

        while true {
            let holdings: [WorkLeaseFiles.Holding] = ScheduledDeploy.readHoldings(
                heldElsewhere: heldElsewhere, courseCode: courseCode, coursesDirectory: coursesDirectory
            )
            let asked: Int? = WorkLeaseRegistry.sectionAsked(section)
            if let inTheWay = WorkLeaseFiles.blocking(
                among: holdings, asker: .aScheduledPublish, claim: nil, section: asked
            ) {
                lastSeen = inTheWay
            } else {
                // Free: take, then check. The section's entry carries the
                // same moment as line 3: one moment, one claim.
                var taken: [URL] = []
                var claim: WorkLeaseFiles.Claim? = nil
                // The real clock, as the lease has always been stamped: `now`
                // is the wall-clock seam for the cap, which a test moves.
                let takenAt: Date = Date()
                var entries: [WorkLeaseFiles.SectionEntry]? = nil
                if let asked {
                    entries = [
                        WorkLeaseFiles.SectionEntry(section: asked, moment: ProcessLiveness.leaseMomentText(takenAt))
                    ]
                }
                if let build = WorkLeaseFiles.write(
                    kind: WorkLeaseFiles.buildKind, courseCode: courseCode, coursesDirectory: coursesDirectory,
                    moment: takenAt, sections: entries
                ) {
                    taken.append(build.url)
                    claim = WorkLeaseFiles.Claim(moment: build.moment, pid: getpid())
                }
                if let publish = WorkLeaseFiles.write(
                    kind: WorkLeaseFiles.publishKind, courseCode: courseCode, coursesDirectory: coursesDirectory,
                    moment: takenAt, sections: entries, isAScheduledDeploy: true
                ) {
                    taken.append(publish.url)
                }
                let waited: TimeInterval = now().timeIntervalSince(started)
                guard let claim else {
                    // Nothing could be written. A lease that cannot be written
                    // must not stop the publish (Windows' rule too).
                    return .goAhead(leases: taken, waited: waited, waitedFor: lastSeen)
                }
                let afterTaking: [WorkLeaseFiles.Holding] = ScheduledDeploy.readHoldings(
                    heldElsewhere: heldElsewhere, courseCode: courseCode, coursesDirectory: coursesDirectory
                )
                if let earlier = WorkLeaseFiles.blocking(
                    among: afterTaking, asker: .aScheduledPublish, claim: claim, section: asked
                ) {
                    for url in taken {
                        WorkLeaseFiles.remove(at: url)
                    }
                    lastSeen = earlier
                } else {
                    return .goAhead(leases: taken, waited: waited, waitedFor: lastSeen)
                }
            }

            let current: Date = now()
            if current >= deadline, let lastSeen {
                return .standDown(lastSeen, waited: current.timeIntervalSince(started))
            }
            let remaining: TimeInterval = deadline.timeIntervalSince(current)
            pause(min(every, max(remaining, 0)))
        }
    }

    /// The other programs' holdings, from the injected source or from disk.
    nonisolated private static func readHoldings(
        heldElsewhere: (() -> [WorkLeaseFiles.Holding])?,
        courseCode: String,
        coursesDirectory: URL
    ) -> [WorkLeaseFiles.Holding] {
        if let heldElsewhere {
            return heldElsewhere()
        }
        return WorkLeaseFiles.heldElsewhere(courseCode: courseCode, coursesDirectory: coursesDirectory)
    }

    // MARK: - Standing down: a job whose day has gone by

    /// The label a wrapper script's own path carries.
    ///
    /// `…/Application Support/Plantoir/scheduled/<label>.sh`, so the basename
    /// IS the label and `<label>.plist` is the agent. Taken from the SCRIPT
    /// rather than rebuilt from a course code and a section, because a plist
    /// written before v1.2.0 carries neither — and this has to work for every
    /// plist any release ever wrote, since those are exactly the jobs that
    /// have been sitting on teachers' Macs waiting to fire a year late.
    nonisolated static func label(fromScriptPath script: String) -> String? {
        let name: String = URL(fileURLWithPath: script).lastPathComponent
        guard name.hasSuffix(".sh") else {
            return nil
        }
        let label: String = String(name.dropLast(3))
        guard label.hasPrefix(labelPrefix) else {
            return nil
        }
        return label
    }

    /// The moment this run was set for.
    ///
    /// launchd hands the plist's `EnvironmentVariables` to the process it
    /// starts, so the stamp is normally right here in the environment. The
    /// plist is read as a fallback — it is still on disk at this instant,
    /// because only the wrapper deletes it and the wrapper has not run yet.
    ///
    /// nil when neither says, and `ScheduledDeployLateness` FAILS OPEN on a
    /// nil: a deploy the teacher asked for beats a refusal nobody sees.
    nonisolated static func intendedMoment(
        forScript script: String,
        environment: [String: String] = ProcessInfo.processInfo.environment
    ) -> Date? {
        if let stamp = environment[scheduledForKey],
           let moment = ISO8601DateFormatter().date(from: stamp) {
            return moment
        }
        guard let label = label(fromScriptPath: script) else {
            return nil
        }
        return agent(readingPlistAt: plistURLOnDisk(label: label))?.scheduledFor
    }

    /// How late this course lets a deploy be, read at the moment it fires.
    ///
    /// From the course's own settings in the working folder the job named, so
    /// a teacher who changed the setting after scheduling changes what the
    /// job already on disk does. The destination follows the same rule since
    /// #323 (`readAtTheRun`). A pre-v1.2.0 plist names no section and no
    /// folder, so it gets the default.
    nonisolated static func allowedLatenessDays(
        forSection section: (courseDirectory: URL, courseCode: String, sectionNumber: Int)?
    ) -> Int {
        guard let section else {
            return ScheduledDeployLateness.defaultDays
        }
        let workingFolderURL: URL = section.courseDirectory
            .deletingLastPathComponent()   // courses
            .deletingLastPathComponent()   // the working folder
        return ScheduledDeployLateness.days(
            forCourseCode: section.courseCode, inWorkingFolder: workingFolderURL
        )
    }

    /// Deploys nothing, clears the job away, and leaves the teacher a note.
    ///
    /// The order is the wrapper's own, for the wrapper's own reason: the
    /// PLIST goes first, so a Mac that restarts in the middle of this comes
    /// back with nothing pending, and the job is booted out LAST, because
    /// booting it out ends this very process.
    ///
    /// The note goes through the machinery a scheduled deploy that did not get
    /// through already has — a record the section shows, and a line on the
    /// trail — rather than through anything new: a teacher whose site did not
    /// update looks in one place, and this is that place.
    nonisolated static func standDown(
        script: String,
        section: (courseDirectory: URL, courseCode: String, sectionNumber: Int)?,
        now: Date = Date(),
        kind: ScheduledPublishOutcome.Kind = .tooLateToRun,
        reason: String? = nil
    ) -> Never {
        let fileManager: FileManager = FileManager.default
        if let label = label(fromScriptPath: script) {
            try? fileManager.removeItem(at: plistURL(label: label))
            try? fileManager.removeItem(at: ownJobURL(label: label))
        }
        // The wrapper goes with it, for the reason `cancelScheduledDeploy`
        // takes it: a job that is off must not leave a runnable copy of
        // itself on disk.
        try? fileManager.removeItem(at: URL(fileURLWithPath: script))

        if let section {
            recordTheStandDown(
                label: label(fromScriptPath: script), section: section, now: now, kind: kind, reason: reason
            )
            ScheduledPublishOutcome.noteOnTrail(
                inHomeFolder: RealHome.forFiles, course: section.courseCode, section: section.sectionNumber,
                folderID: folderIDForRun(label: label(fromScriptPath: script), section: section)
            )
        }

        let jobLabel: String? = label(fromScriptPath: script)
        var noticeFolderID: String?
        var noticeFolderPath: String?
        if let section {
            noticeFolderID = folderIDForRun(label: jobLabel, section: section)
            noticeFolderPath = workingFolderURL(forCourseDirectory: section.courseDirectory).path
        }
        announceThenLeave(
            courseCode: section?.courseCode, sectionNumber: section?.sectionNumber, folderID: noticeFolderID,
            workingFolderPath: noticeFolderPath
        ) {
            if let jobLabel {
                bootOutAgent(label: jobLabel)
            }
            // Zero, not a failure: nothing went wrong. The job was asked to do
            // something that no longer made sense and declined, which is the
            // feature rather than a fault, and a non-zero exit here would land
            // in the section's log as an error nobody can act on.
            exit(0)
        }
    }

    /// Writes down, for the section to show, that a deploy was not run.
    ///
    /// By a run that stands down, and by the app when it clears one that is
    /// too late before its run could (`sweepDeploysThatAreTooLate`).
    nonisolated static func recordTheStandDown(
        label: String?,
        section: (courseDirectory: URL, courseCode: String, sectionNumber: Int),
        now: Date,
        kind: ScheduledPublishOutcome.Kind,
        reason: String? = nil
    ) {
        let home: URL = RealHome.forFiles
        let folderID: String = folderIDForRun(label: label, section: section)
        // Anything an earlier run left is cleared first — the same thing the
        // wrapper does with its own first line, and for the same reason:
        // `recordStopped` keeps the FIRST record, so last week's would block
        // today's from being written at all.
        ScheduledPublishOutcome.clear(
            inHomeFolder: home, course: section.courseCode, section: section.sectionNumber, folderID: folderID
        )
        ScheduledPublishOutcome.recordStopped(
            ScheduledPublishOutcome.Stopped(
                kind: kind,
                // The record's second line: the unshown stand-in for the kinds
                // that attempted nothing, and — for `couldNotRunAsSetNow` —
                // the reason, which IS shown (#323). One shape for every
                // record either way.
                destination: reason ?? ScheduledPublishOutcome.nothingWasDeployedName,
                when: now
            ),
            inHomeFolder: home, course: section.courseCode, section: section.sectionNumber, folderID: folderID
        )
    }

    /// Tell the teacher how the run went (#212), then leave. Never returns.
    ///
    /// Called with the record written and the trail line down, and BEFORE the
    /// job is booted out, because booting it out ends this process. A plist
    /// written before v1.2.0 names no section, writes no record, and so has
    /// nothing to announce: it leaves at once, as it always did.
    ///
    /// **`dispatchMain()` is a deliberate exception to the no-GCD rule**, the
    /// same one `AssistMCPServer.serve` makes and #216's `DispatchSource`
    /// was given. This function is synchronous and never returns — it runs
    /// inside `App.init`, before any run loop exists — and the notification
    /// centre only answers asynchronously. Something has to keep the process
    /// alive while it does, and parking the main thread in `dispatchMain()`
    /// is what lets the task below (and the main actor) run at all.
    /// REJECTED: `RunLoop.main.run()`, which returns at once when no input
    /// source is attached; a semaphore, which is worse GCD and would block the
    /// very thread the answer may need.
    ///
    /// The wait is bounded (`ScheduledPublishNotice.ceiling`), so a
    /// notification service that never answers cannot keep a finished run
    /// alive.
    ///
    /// `folderID` is the working folder's id the run's record is filed under
    /// (`folderIDForRun`, #237) — the notification is keyed by it too.
    /// `workingFolderPath` is that folder's path, which the notification
    /// carries so a click on it opens the section (#306).
    nonisolated static func announceThenLeave(
        courseCode: String?,
        sectionNumber: Int?,
        folderID: String?,
        workingFolderPath: String?,
        leave: @escaping @Sendable () -> Never
    ) -> Never {
        guard let courseCode, let sectionNumber, let folderID, let workingFolderPath else {
            leave()
        }
        Task { @MainActor in
            await ScheduledPublishNotice.announce(
                inHomeFolder: RealHome.forFiles, course: courseCode, section: sectionNumber,
                folderID: folderID, workingFolderPath: workingFolderPath
            )
            leave()
        }
        dispatchMain()
    }

    /// Where a scheduled run leaves the folder problems it found, for the app
    /// to read the next time it opens.
    ///
    /// Beside the success sentinel and consumed the same way, because the
    /// shape is already proven here: a one-shot run writes a small file, the
    /// app reads it and deletes it.
    ///
    /// Named after the section AND the working folder (#237), whatever label
    /// the run that wrote it had: the run writes it in Swift, so a job set
    /// before #237 files its findings under the new name too
    /// (`folderIDForRun`), and the section's window reads only that. Two
    /// folders holding the same section therefore never read — and consume —
    /// each other's.
    nonisolated static func findingsSentinelURL(
        courseCode: String,
        sectionNumber: Int,
        folderID: String,
        inHomeFolder home: URL? = nil
    ) -> URL {
        let label: String = legacyAgentLabel(courseCode: courseCode, sectionNumber: sectionNumber)
            + "." + folderID
        return (home ?? homeForScheduledNotes)
            .appendingPathComponent("Library")
            .appendingPathComponent("Application Support")
            .appendingPathComponent("Plantoir")
            .appendingPathComponent("scheduled")
            .appendingPathComponent("\(label).findings")
    }

    /// Keeps whatever the run said about this course's folders, so it can be
    /// shown when somebody is next there to read it.
    ///
    /// **A scheduled deploy never refuses on a finding** — it publishes and
    /// reports afterwards. A slightly inaccurate curriculum map is a paper cut;
    /// a site update a teacher was counting on that silently did not happen is
    /// not. See `contracts/shared-rules.json` →
    /// `siteHealth.scheduledDeployPublishesAnyway`.
    ///
    /// The findings are read back out of the LOG rather than from a pipe.
    /// `runScheduled` deliberately does not capture the child's output —
    /// launchd points its stdout and stderr at that log and the process
    /// inherits them — and an unread pipe is exactly what wedged the Windows
    /// assistant's server, so this reads the file launchd already wrote.
    ///
    /// **It also leaves the `folder problem found` trail line, here, at the
    /// end of the run (#153)** — one per distinct finding. Until then a
    /// scheduled run's findings reached the trail only if somebody later
    /// opened the section, and `takeFolderProblems` noted nothing even then,
    /// so the overnight path — the one the check exists for — left no line at
    /// all. Written by THIS process rather than when the section is opened
    /// (Windows' shape), for the reason `scheduledPublishStopped.trail`
    /// gives: a problem found at half six must be dated to half six, and a
    /// teacher who never opens that section must still get the line. Two
    /// imprecisions accepted: the line is stamped when the run FINISHES, not
    /// when the build printed the finding (minutes apart, the same as
    /// `notePagesDatedByTheBuild`); and a log found SHORTER than the offset
    /// is read whole (`textOfLog`), so after a rotation mid-run an older
    /// night's findings are noted again — the sentinel has always had the
    /// same edge.
    ///
    /// The LOG is the job's own (its label, from the script); the findings go
    /// under the section and the working FOLDER (`folderIDForRun`), so that a
    /// job set before #237 files them where this folder's window looks.
    nonisolated static func recordFolderProblems(
        label: String?,
        section: (courseDirectory: URL, courseCode: String, sectionNumber: Int)?,
        fromByteOffset offset: UInt64,
        inHomeFolder home: URL? = nil
    ) {
        guard let label, let section else {
            return
        }
        let log: URL = logURL(label: label, inHomeFolder: home)
        guard let text = textOfLog(at: log, fromByteOffset: offset) else {
            return
        }
        notePagesDatedByTheBuild(in: text)
        // Which curriculum maps this run's build wrote (#128) — the build
        // nobody watches is the one "my map is missing" is asked about.
        CoverageMapsBuilt.noteOnTheTrail(from: text)
        // And what it did about My Progress (#545), for the same reason.
        MyProgressBuilt.noteOnTheTrail(from: text)
        // A launcher of this run that waited for, or refused on, something
        // running in the folder's workspace before remaking it (#94) — read
        // from the log for the same reason as the line above: nobody is
        // watching a console at half six in the morning.
        WorkspaceInUseReport.noteOnTheTrail(from: text)
        // Work left behind in the workspace by a program that had closed,
        // which a launcher of this run ended before setting the folder up
        // again (#378) — a publish at half six is exactly when nobody would
        // otherwise know.
        LeftoverWorkReport.noteOnTheTrail(from: text)
        // The folder's workspace made again by a launcher of this run, and
        // why (#684): the next preview is slow, and nobody saw it happen.
        FolderSetUpAgainReport.noteOnTheTrail(from: text)
        // This run's own build first, and why (#768): "why was this
        // morning's deploy slow?" is the question it answers.
        BuiltBeforeDeployingReport.noteOnTheTrail(from: text)
        // A section's Cloudflare project made again by this run's publish
        // (2026-09-30): its address may have changed while nobody watched.
        CloudflareProjectRemadeReport.noteOnTheTrail(from: text)
        // The Cloudflare or GitHub token's end date this run's deploy read (#696), so
        // the section's Deploy screen can warn before it ends.
        DeployTokenEndReport.remember(from: text, source: .scheduledDeploy)
        // A scheduled run is started by Plantoir itself, so it carries the
        // app's helpers folder and can install from it, or create the
        // website builder, while nobody is watching (#312).
        HelperBootstrapReport.noteOnTheTrail(from: text)
        // A scheduled run's build gets Swift ready too, the first time a
        // course with Swift blocks is published that way (#635).
        SwiftGotReadyReport.noteOnTheTrail(from: text)
        // What this run's build downloaded for its pages, or why it stopped
        // without it, at an hour nobody was watching (#674).
        KeptDownloadsReport.noteOnTheTrail(from: text)
        // Which course files this run's site leaves off, and anything the
        // check after its build put back or took out (#901).
        SiteFilesReport.noteOnTheTrail(from: text)
        // A folder this run's build could not open, so nothing was sent (#870).
        CourseFolderNotOpened.noteOnTheTrail(from: text)
        // A How I Teach page kept off the website this run (#209) — the same
        // reader as the console's, for the same reason as the lines above.
        HowITeachKeptOffReport.noteOnTheTrail(from: text)
        // How many files and folders kept by Undo this run's build left off
        // (#1068).
        KeptByUndoLeftOffReport.noteOnTheTrail(from: text)
        // Why this run's build could not set up the site's diagrams (#566).
        DiagramsNotSetUpReport.noteOnTheTrail(from: text)
        // A front page's title this run's build quoted in the teacher's own
        // page (#584) — a change to their files nobody watched happen.
        BuildRepairReport.noteOnTheTrail(from: text)
        noteFolderProblems(in: text)
        var markerLines: [String] = []
        // Split on scalars, not Characters: Swift folds "\r\n" into one
        // Character, so `split(separator: "\n")` would not split a PTY's
        // output at all. launchd hands the child a plain file, so the log has
        // "\n" endings today (the launchers ask for a terminal only when they
        // have one) — this is hardening, not a fix for something seen.
        for rawLine in SiteHealthFinding.linesOf(text) {
            let line: String = rawLine.trimmingCharacters(in: .whitespaces)
            // Once each: a finding the build printed twice is one problem,
            // and the dialog listed it twice (#153 review).
            if SiteHealthFinding.isMarkerLine(line) && !markerLines.contains(line) {
                markerLines.append(line)
            }
        }
        let sentinel: URL = findingsSentinelURL(
            courseCode: section.courseCode,
            sectionNumber: section.sectionNumber,
            folderID: folderIDForRun(label: label, section: section),
            inHomeFolder: home
        )
        if markerLines.isEmpty {
            // Nothing wrong this time: clear anything an earlier run left, so
            // a problem that has since been put right stops being reported.
            try? FileManager.default.removeItem(at: sentinel)
            return
        }
        try? FileManager.default.createDirectory(
            at: sentinel.deletingLastPathComponent(), withIntermediateDirectories: true
        )
        try? markerLines.joined(separator: "\n").write(to: sentinel, atomically: true, encoding: .utf8)
    }

    /// The pages this run's build gave their class's date (#275, #276), on
    /// the activity trail — the same line a preview or a publish from the app
    /// leaves, read from the same `PLANTOIR_DATED:` line, but out of this
    /// run's own log rather than a console, because nobody is watching one.
    ///
    /// Recorded here rather than left out because a scheduled publish is
    /// often the FIRST build after a class goes visible, so it is the build
    /// likeliest to rewrite a teacher's files — and a change to their files
    /// nobody asked for in so many words is what "why did this page's date
    /// change?" is asked about, long after the night it ran.
    nonisolated static func notePagesDatedByTheBuild(in text: String) {
        for report in PagesDatedByTheBuild.reports(in: text) {
            ActivityTrail.note(
                .pagesDatedByTheBuild, report.trailSentence,
                course: report.course, section: report.section
            )
        }
    }

    /// This run's folder problems, on the activity trail: one
    /// `folder problem found` line per DISTINCT finding, in the words the
    /// console path writes (`SiteHealthFinding.trailSentence`). Why here and
    /// not when the section is opened: `recordFolderProblems`.
    nonisolated static func noteFolderProblems(in text: String) {
        var noted: [SiteHealthFinding] = []
        for finding in SiteHealthFinding.findings(in: text) {
            if noted.contains(finding) {
                continue
            }
            noted.append(finding)
            ActivityTrail.note(
                .folderProblemFound, finding.trailSentence,
                course: finding.course, section: finding.section
            )
        }
    }

    /// How big the log is right now.
    ///
    /// Taken BEFORE the run so that afterwards only THIS run's output is read.
    /// launchd opens `StandardOutPath` with O_APPEND and nothing rotates or
    /// truncates it, so the file still holds every previous night's output —
    /// reading the whole thing meant last week's findings were rewritten into
    /// the sentinel every night, and the "nothing wrong this time" branch
    /// became unreachable the moment a single problem had ever been logged. A
    /// teacher who fixed the folder would have gone on being told about it
    /// forever.
    nonisolated static func logSize(
        label: String,
        inHomeFolder home: URL? = nil
    ) -> UInt64 {
        let log: URL = logURL(label: label, inHomeFolder: home)
        let attributes = try? FileManager.default.attributesOfItem(atPath: log.path)
        return (attributes?[.size] as? UInt64) ?? 0
    }

    /// The log from `offset` onward, or the whole file when it is SHORTER than
    /// the offset — which means somebody rotated or deleted it mid-run, and
    /// reading from a stale offset would return nothing at all.
    nonisolated static func textOfLog(at log: URL, fromByteOffset offset: UInt64) -> String? {
        guard let data = try? Data(contentsOf: log) else {
            return nil
        }
        if offset == 0 || UInt64(data.count) < offset {
            return String(data: data, encoding: .utf8)
        }
        return String(data: data.suffix(from: Int(offset)), encoding: .utf8)
    }

    /// What the last scheduled run found, if anything, consuming the record so
    /// it is reported once rather than every time the app opens.
    ///
    /// Notes NOTHING on the trail: the run itself already did, dated to the
    /// run (`recordFolderProblems`), so a finding is one trail line whether or
    /// not anybody ever opens the section.
    ///
    /// THIS working folder's only (#237): another folder holding the same
    /// section keeps its own, and is not robbed of it by this one opening
    /// first. A findings file written before #237 carries no folder and is not
    /// read — it would be another folder's as often as this one's.
    nonisolated static func takeFolderProblems(
        courseCode: String,
        sectionNumber: Int,
        inWorkingFolder workingFolderURL: URL,
        inHomeFolder home: URL? = nil
    ) -> [SiteHealthFinding] {
        let sentinel: URL = findingsSentinelURL(
            courseCode: courseCode,
            sectionNumber: sectionNumber,
            folderID: BuildOutputLocation.folderIdentifier(forWorkingFolder: workingFolderURL.path),
            inHomeFolder: home
        )
        guard let text = try? String(contentsOf: sentinel, encoding: .utf8) else {
            return []
        }
        try? FileManager.default.removeItem(at: sentinel)
        return SiteHealthFinding.findings(in: text)
    }

    /// Marks the section's pages as published, if the script said every
    /// destination worked. The sentinel is consumed either way, so a run
    /// that failed cannot be read as a success by the next one.
    ///
    /// Read under the job's own LABEL — the name its wrapper wrote — never a
    /// rebuilt one (#237; see `runScheduled`).
    ///
    /// Returns whether the run DEPLOYED — whether the wrapper left its success
    /// sentinel. The wrapper's own exit status cannot say: it exits 0 either
    /// way, because its status belongs to `launchctl bootout` (#457 batch B's
    /// fixes review, A).
    @discardableResult
    nonisolated static func recordScheduledPublish(
        label: String?,
        section: (courseDirectory: URL, courseCode: String, sectionNumber: Int)?,
        fingerprint: String?,
        inHomeFolder home: URL? = nil,
        stamp: ((_ destinations: [String]) -> Bool)? = nil
    ) -> Bool {
        guard let label, let section, let fingerprint else {
            return false
        }
        let sentinel: URL = successSentinelURL(label: label, inHomeFolder: home)
        guard let written = try? String(contentsOf: sentinel, encoding: .utf8) else {
            return false
        }
        try? FileManager.default.removeItem(at: sentinel)
        var destinations: [String] = []
        for name in written.split(separator: " ") {
            destinations.append(String(name).trimmingCharacters(in: .whitespacesAndNewlines))
        }
        // #1071 D6: the run's step holds the stamp, as an app deploy's does.
        if let stamp {
            return stamp(destinations)
        }
        SectionPublishState.recordPublish(
            courseDirectory: section.courseDirectory,
            sectionNumber: section.sectionNumber,
            fingerprint: fingerprint,
            destinations: destinations,
            rule: SectionPublishState.currentFingerprintRule
        )
        return true
    }

    /// Takes the alarm off. Returns nil on success.
    ///
    /// **The working folder is REQUIRED, and that is the point of it.** A
    /// caller that did not think about which folder it meant would once have
    /// cancelled another working folder's live deploy and reported success.
    /// Every caller used to have to remember to ask first; one of them did not
    /// (`AssistToolRunner.turnOffAnyScheduledPublish`, the rollover path, until
    /// 2026-09-20), and a rule enforced by everybody remembering is a rule
    /// with a hole in it. Making the parameter mandatory means the unscoped
    /// form cannot be written by accident.
    ///
    /// **Everything this folder has for the section goes**, found by the
    /// folder scan: the job under this folder's label and one set before #237
    /// under the old label, each by the name it really has. **A job belonging
    /// to another folder is LEFT ALONE and reported as success**, deliberately
    /// — there is nothing of this folder's to turn off, which is the same
    /// answer as "there was never one set".
    ///
    /// It waits for `launchctl`, so nothing on the main actor calls it:
    /// `cancelScheduledDeployOffTheMainActor` is for that.
    @discardableResult
    nonisolated static func cancelScheduledDeploy(
        courseCode: String,
        sectionNumber: Int,
        inWorkingFolder workingFolderURL: URL,
        maker: UndoStepMaker? = nil,
        runner: LaunchControlRunning = LaunchControl()
    ) -> String? {
        let ours: [Agent] = agents(
            inWorkingFolder: workingFolderURL, courseCode: courseCode, sectionNumber: sectionNumber
        )
        if ours.isEmpty {
            // Nothing on disk, but a job can still be LOADED with its plist
            // already gone — a wrapper removes its own plist first. Only this
            // folder's own label is safe to boot out blind: since #237 it
            // cannot name another folder's job.
            let label: String = agentLabel(
                courseCode: courseCode, sectionNumber: sectionNumber, workingFolder: workingFolderURL
            )
            runner.bootOut(label: label)
            try? FileManager.default.removeItem(at: scriptURL(label: label))
            return nil
        }
        if let maker {
            return cancelAsAStep(
                ours, courseCode: courseCode, sectionNumber: sectionNumber,
                inWorkingFolder: workingFolderURL, maker: maker, runner: runner
            )
        }
        for agent in ours {
            if let problem = cancel(agent: agent, runner: runner) {
                return problem
            }
        }
        return nil
    }

    /// `cancelScheduledDeploy` for a caller on the main actor: made on a
    /// thread of its own, which alone waits for `launchctl` and for the Undo
    /// list's lock. `Process.waitUntilExit` turns the run loop of the thread
    /// it waits on, and the window was being laid out on that one (#1284).
    /// A thread, not a task, as for `JournaledStep.makeOffTheMainActor()`.
    @discardableResult
    static func cancelScheduledDeployOffTheMainActor(
        courseCode: String,
        sectionNumber: Int,
        inWorkingFolder workingFolderURL: URL,
        maker: UndoStepMaker? = nil,
        runner: LaunchControlRunning = UndoScheduledDeploys.runnerOverride.value ?? LaunchControl()
    ) async -> String? {
        return await withCheckedContinuation { (continuation: CheckedContinuation<String?, Never>) in
            let thread: Thread = Thread {
                let problem: String? = ScheduledDeploy.cancelScheduledDeploy(
                    courseCode: courseCode, sectionNumber: sectionNumber,
                    inWorkingFolder: workingFolderURL, maker: maker, runner: runner
                )
                continuation.resume(returning: problem)
            }
            thread.name = "Plantoir: removing a scheduled deploy"
            thread.start()
        }
    }

    /// The action keys of the steps (#899 u7-9, ruling 23). The teacher's
    /// Change Deploy Time… has a key of its own, since Edit > Undo names the
    /// command that was chosen (#525, ruling 143).
    nonisolated static let setActionKey: String = "scheduleDeploy"

    nonisolated static let changeActionKey: String = "changeDeployTime"

    nonisolated static let cancelActionKey: String = "cancelScheduledDeploy"

    /// A teacher's cancel as ONE step (#899 u7-9, ruling 23): each of this
    /// folder's jobs for the section, by the label it really has, from its
    /// plist and script to not set, made through the door, so Undo sets it
    /// again while its moment is ahead and Redo cancels it again.
    nonisolated private static func cancelAsAStep(
        _ ours: [Agent],
        courseCode: String,
        sectionNumber: Int,
        inWorkingFolder workingFolderURL: URL,
        maker: UndoStepMaker,
        runner: LaunchControlRunning
    ) -> String? {
        let courseDirectory: URL = workingFolderURL
            .appendingPathComponent("courses", isDirectory: true)
            .appendingPathComponent(courseCode, isDirectory: true)
        let step: JournaledStep = JournaledStep(
            courseCode: courseCode, courseDirectory: courseDirectory, section: sectionNumber,
            maker: maker.making(ScheduledDeploy.cancelActionKey)
        )
        step.places = UndoAppPlaces(schedules: UndoScheduledDeploys(runner: runner))
        for agent in ours {
            let target: String = UndoScheduledDeploys.target(label: agent.label)
            switch step.places.read(target) {
            case .value(let value):
                step.setExternal(target, from: value, to: nil)
            case .notSet:
                continue
            case .cannotTell:
                let error: CocoaError = CocoaError(.fileReadUnknown, userInfo: [NSFilePathErrorKey: agent.plistURL.lastPathComponent])
                return "The scheduled deploy could not be removed: \(error.localizedDescription)"
            }
        }
        do {
            try step.make()
        } catch {
            if RefusedForAnotherChange.isAnotherChangeUnderWay(error) {
                return RefusedForAnotherChange.said(
                    RefusedForAnotherChange.deployLaterCancelled(
                        section: sectionNumber, course: courseCode, listIsBusy: RefusedForAnotherChange.listIsBusy(error)
                    )
                )
            }
            return "The scheduled deploy could not be removed: \(error.localizedDescription)"
        }
        return nil
    }

    /// Takes one job off, by the name it really has — its own label and its
    /// own plist, read off disk — rather than one rebuilt from the course,
    /// which for a job set before #237 would name a job that does not exist.
    @discardableResult
    nonisolated static func cancel(agent: Agent, runner: LaunchControlRunning) -> String? {
        runner.bootOut(label: agent.label)
        // The script goes with the alarm. A cancelled deploy that left its
        // command behind would leave a runnable copy of itself on disk.
        try? FileManager.default.removeItem(at: scriptURL(label: agent.label))
        if FileManager.default.fileExists(atPath: agent.plistURL.path) {
            do {
                try FileManager.default.removeItem(at: agent.plistURL)
            } catch {
                return "The scheduled deploy could not be removed: \(error.localizedDescription)"
            }
        }
        return nil
    }

    /// When this section is next set to deploy on its own IN THIS WORKING
    /// FOLDER, or nil when nothing is scheduled there.
    ///
    /// Read back from the agents themselves rather than from a note of our
    /// own. The teacher can delete an agent from `~/Library/LaunchAgents`
    /// without telling us, and a badge promising a deploy that will never
    /// happen is worse than no badge at all.
    ///
    /// **Found by the folder scan, not by rebuilding the label** (#237): a
    /// job set before #237 has the old label and is shown all the same. When
    /// the folder somehow holds two jobs for the section — one set before the
    /// update, left by an older copy of the app still running — the EARLIER
    /// is the one shown, since that is the next thing that will happen.
    static func nextRun(
        courseCode: String,
        sectionNumber: Int,
        now: Date = Date(),
        inWorkingFolder workingFolderURL: URL
    ) -> Date? {
        var earliest: Date?
        for agent in agents(
            inWorkingFolder: workingFolderURL, courseCode: courseCode, sectionNumber: sectionNumber
        ) {
            // An agent whose moment has passed has either just fired and is
            // clearing itself away, or was left behind by a Mac that was off.
            // Either way it is not a promise worth showing.
            guard let moment = agent.scheduledFor, moment > now else {
                continue
            }
            if let soonestSoFar = earliest, soonestSoFar <= moment {
                continue
            }
            earliest = moment
        }
        return earliest
    }

    /// When the deploy this section has in THIS working folder is set for, or
    /// nil when there is none or its moment has gone by. The reading behind
    /// both `momentBeingReplaced` (which then leaves out the same minute, for
    /// what a teacher is TOLD) and the record of a replacement that failed
    /// (which must not: a same-minute job lost is still lost).
    ///
    /// **Folder-scoped since #237, reversing #195's "read Mac-wide, on
    /// purpose".** That reading existed because scheduling overwrote the one
    /// job the section had on the whole Mac, whichever folder set it; now it
    /// cannot, so a Mac-wide reading would name, on this folder's card, a
    /// deploy this folder's scheduling no longer touches.
    ///
    /// Under the test suite this reads ONLY a folder a test chose. The card
    /// reads this whenever a scheduled deploy is proposed, and tests that put
    /// one up without moving the agents folder would otherwise read the real
    /// `~/Library/LaunchAgents` of whoever runs the suite — the #240 fault
    /// arriving through a new door. (Since #240 `launchAgentsDirectoryURL()`
    /// itself answers an empty throwaway folder under the suite, so this is
    /// the second of two guards; it stays because it also keeps a plist some
    /// other test left in that shared throwaway folder from being read.)
    static func momentAlreadySet(
        courseCode: String,
        sectionNumber: Int,
        inWorkingFolder workingFolderURL: URL,
        now: Date = Date()
    ) -> Date? {
        if WorkspaceModel.isRunningTests && launchAgentsDirectoryOverride == nil {
            return nil
        }
        return nextRun(
            courseCode: courseCode,
            sectionNumber: sectionNumber,
            now: now,
            inWorkingFolder: workingFolderURL
        )
    }

    /// When the deploy that scheduling this section for `when` in this working
    /// folder would REPLACE is set for — or nil when there is none, or when it
    /// is set for that same minute and so replaces nothing a teacher would
    /// notice (issue #195).
    ///
    /// **Scoped to the working folder since #237.** It used to be read
    /// Mac-wide on purpose, because `scheduleDeploy` overwrote the one job a
    /// section had on the whole Mac; now another folder's job of the same
    /// section is a different alarm that scheduling here leaves standing, so
    /// saying it is "replaced" would be false. A moment already past is nil
    /// here as it is in `nextRun`.
    static func momentBeingReplaced(
        courseCode: String,
        sectionNumber: Int,
        by when: Date,
        inWorkingFolder workingFolderURL: URL,
        now: Date = Date(),
        calendar: Calendar = Calendar.current
    ) -> Date? {
        guard let existing = momentAlreadySet(
            courseCode: courseCode, sectionNumber: sectionNumber,
            inWorkingFolder: workingFolderURL, now: now
        ) else {
            return nil
        }
        if calendar.isDate(existing, equalTo: when, toGranularity: .minute) {
            return nil
        }
        return existing
    }

    // MARK: - Which agents belong to this working folder

    /// One scheduled deploy as it stands on disk, read back from its own
    /// agent.
    nonisolated struct Agent: Equatable {

        // MARK: - Stored properties

        /// The agent's label, which is also the name of its plist and of its
        /// wrapper script.
        let label: String

        /// The course code the job names. Un-sanitised when the plist carries
        /// it (v1.2.0 and later); recovered from the LABEL, and so in
        /// `sanitizedCode` form, for anything older.
        let courseCode: String

        let sectionNumber: Int

        /// Which working folder the job belongs to.
        let workingFolderPath: String

        /// The moment it was set for, or nil when the plist does not say.
        let scheduledFor: Date?

        let plistURL: URL
    }

    /// Every scheduled deploy that belongs to ONE working folder.
    ///
    /// **Scoped by the plist's `WorkingDirectory`, and this is the half that
    /// is easy to leave out.** Until #237 a label was the course code and the
    /// section number and nothing else, so one file per code and section
    /// stood for the whole Mac, and asking "does this course have a scheduled
    /// deploy?" by looking for a file answered yes in the folder that did not
    /// own it. Since #237 a new label carries the folder's id — but a job set
    /// before the update still has the old one, and the id is a way of keeping
    /// two folders' files apart, never how a folder's jobs are FOUND. This
    /// scan is how they are found, by every reader: the clock, the card, the
    /// cancel, a removal, a rename, the sweep.
    ///
    /// Nothing is asked of launchd and nothing outside `labelPrefix` is read —
    /// the prefix exists for exactly this reason.
    nonisolated static func agents(inWorkingFolder workingFolderURL: URL) -> [Agent] {
        return agents(inWorkingFolder: workingFolderURL, courseCode: nil, sectionNumber: nil)
    }

    /// The same, for one course — and, given one, one section.
    ///
    /// A file whose NAME names another course or section is passed over
    /// without being opened (both codes sanitised, since a pre-v1.2.0 plist's
    /// code comes back only from its label), so the sidebar's clock reads the
    /// one or two plists that can be this section's rather than every one.
    nonisolated static func agents(
        inWorkingFolder workingFolderURL: URL,
        courseCode: String?,
        sectionNumber: Int?
    ) -> [Agent] {
        // The deploys this version set, then those a released version did,
        // each still a job of its own (#1062). One folder in most tests.
        let waitingFolder: URL = waitingDeploysDirectoryURL()
        let agentsFolder: URL = launchAgentsDirectoryURL()
        var files: [URL] = plistsOfOurs(in: waitingFolder)
        if agentsFolder.path != waitingFolder.path {
            files += plistsOfOurs(in: agentsFolder)
        }
        var wantedCode: String?
        if let courseCode {
            wantedCode = sanitizedCode(courseCode)
        }
        let wanted: String = physicalPath(workingFolderURL.path)

        var found: [Agent] = []
        for file in files {
            let name: String = file.lastPathComponent
            if wantedCode != nil || sectionNumber != nil {
                let labelFromName: String = String(name.dropLast(".plist".count))
                guard let named = codeAndSection(fromLabel: labelFromName) else {
                    continue
                }
                if let wantedCode, sanitizedCode(named.courseCode) != wantedCode {
                    continue
                }
                if let sectionNumber, named.sectionNumber != sectionNumber {
                    continue
                }
            }
            guard let agent = agent(readingPlistAt: file) else {
                continue
            }
            if physicalPath(agent.workingFolderPath) != wanted {
                continue
            }
            found.append(agent)
        }
        found.sort { first, second in
            if first.courseCode == second.courseCode {
                if first.sectionNumber == second.sectionNumber {
                    return first.label < second.label
                }
                return first.sectionNumber < second.sectionNumber
            }
            return first.courseCode < second.courseCode
        }
        return found
    }

    /// The scheduled deploys' files in one folder, each named in the folder's
    /// own spelling, the one every other path here is built from, rather than
    /// the listing's (which can come back with `/private` added).
    nonisolated private static func plistsOfOurs(in folder: URL) -> [URL] {
        guard let entries = try? FileManager.default.contentsOfDirectory(
            at: folder, includingPropertiesForKeys: nil, options: [.skipsHiddenFiles]
        ) else {
            return []
        }
        var found: [URL] = []
        for entry in entries {
            let name: String = entry.lastPathComponent
            if name.hasPrefix(labelPrefix) && name.hasSuffix(".plist") {
                found.append(folder.appendingPathComponent(name))
            }
        }
        return found
    }

    /// One agent, read out of its own plist — or nil when the file is not one
    /// of ours, or says too little to act on.
    nonisolated static func agent(readingPlistAt plistURL: URL) -> Agent? {
        guard let data = try? Data(contentsOf: plistURL) else {
            return nil
        }
        guard let decoded = try? PropertyListSerialization.propertyList(from: data, format: nil) else {
            return nil
        }
        guard let plist = decoded as? [String: Any] else {
            return nil
        }
        guard let label = plist["Label"] as? String, label.hasPrefix(labelPrefix) else {
            return nil
        }
        guard let workingFolderPath = plist["WorkingDirectory"] as? String,
              !workingFolderPath.isEmpty else {
            // A job that does not say which folder it belongs to cannot be
            // scoped to one, and acting on it would be acting blind.
            return nil
        }

        var courseCode: String?
        var sectionNumber: Int?
        // The plist's OWN copy first: `--scheduled-section <folder> <CODE> <N>`
        // carries the course code as the teacher spells it.
        if let arguments = plist["ProgramArguments"] as? [String] {
            if let index = arguments.firstIndex(of: sectionFlag), index + 3 < arguments.count {
                courseCode = arguments[index + 2]
                sectionNumber = Int(arguments[index + 3])
            }
        }
        // Anything written before v1.2.0 has three `ProgramArguments` and no
        // section flag, so the label is the only route — and the code comes
        // back in `sanitizedCode` form, which is why every comparison against
        // a course's own code sanitises both sides.
        if courseCode == nil || sectionNumber == nil {
            let recovered = codeAndSection(fromLabel: label)
            courseCode = recovered?.courseCode
            sectionNumber = recovered?.sectionNumber
        }
        guard let courseCode, let sectionNumber else {
            return nil
        }

        var scheduledFor: Date?
        if let environment = plist["EnvironmentVariables"] as? [String: String],
           let stamp = environment[scheduledForKey] {
            scheduledFor = ISO8601DateFormatter().date(from: stamp)
        }

        return Agent(
            label: label,
            courseCode: courseCode,
            sectionNumber: sectionNumber,
            workingFolderPath: workingFolderPath,
            scheduledFor: scheduledFor,
            plistURL: plistURL
        )
    }

    /// The course code and section a LABEL carries, for a plist that does not
    /// carry them itself.
    ///
    /// Reads both spellings: `…<CODE>.section<N>` (before #237) and
    /// `…<CODE>.section<N>.<folder id>`, whose id is taken off first.
    nonisolated static func codeAndSection(fromLabel label: String) -> (courseCode: String, sectionNumber: Int)? {
        guard label.hasPrefix(labelPrefix + ".") else {
            return nil
        }
        var remainder: String = String(label.dropFirst(labelPrefix.count + 1))
        if let idAtTheEnd = folderID(fromLabel: label) {
            remainder = String(remainder.dropLast(idAtTheEnd.count + 1))
        }
        guard let separator = remainder.range(of: ".section", options: .backwards) else {
            return nil
        }
        let code: String = String(remainder[remainder.startIndex..<separator.lowerBound])
        guard let sectionNumber = Int(remainder[separator.upperBound...]), !code.isEmpty else {
            return nil
        }
        return (courseCode: code, sectionNumber: sectionNumber)
    }

    /// A path in the disk's own spelling — `FolderIdentity.canonicalPath`,
    /// the one answer the container naming and every other folder comparison
    /// use (#189).
    ///
    /// Not Foundation's `resolvingSymlinksInPath()`, which strips the
    /// `/private` prefix from `/var` and `/tmp` paths and folds neither case
    /// nor Unicode form. Two spellings of one folder comparing as DIFFERENT
    /// would quietly scope every job out, and nothing would be cancelled or
    /// shown at all.
    ///
    /// A path that does not exist comes back as it went in, so a working
    /// folder on an unmounted volume compares by its plain text rather than
    /// matching nothing.
    nonisolated static func physicalPath(_ path: String) -> String {
        return FolderIdentity.canonicalPath(path)
    }

    // MARK: - Wording

    /// "Tuesday 12 August, 6:30 AM" — the whole moment.
    nonisolated static func dayAndTimeText(_ date: Date, locale: Locale = Locale.current) -> String {
        return "\(dayText(date, locale: locale)), \(timeText(date, locale: locale))"
    }

    /// "Tuesday 12 August".
    nonisolated static func dayText(_ date: Date, locale: Locale = Locale.current) -> String {
        let formatter: DateFormatter = DateFormatter()
        formatter.locale = locale
        formatter.setLocalizedDateFormatFromTemplate("EEEEdMMMM")
        return formatter.string(from: date)
    }

    /// "6:30 AM", in whatever way this Mac writes times.
    nonisolated static func timeText(_ date: Date, locale: Locale = Locale.current) -> String {
        let formatter: DateFormatter = DateFormatter()
        formatter.locale = locale
        formatter.timeStyle = .short
        formatter.dateStyle = .none
        return formatter.string(from: date)
    }
}

/// A deploy that has not been scheduled yet, described in full.
///
/// The plan half of the plan/apply pair: making one changes nothing at all,
/// which is what lets the app — or the assistant — read it out and wait for
/// a yes before anything is set.
struct ScheduledDeployPlan {

    // MARK: - Stored properties

    let courseCode: String
    let sectionNumber: Int
    let when: Date

    /// Every place the deploy goes, primary first and then each additional
    /// destination in the order saved, in the teacher's words ("Netlify",
    /// "Cloudflare Pages", a folder's path) — the same list the run deploys
    /// to, `ScheduledDeploy.deployPlan(...).descriptions` (#396).
    let destinations: [String]

    /// Why this cannot be scheduled, or nil when it can be.
    let problem: String?

    /// Whether `problem` is that the time has already passed. Every other
    /// problem is something still to be done before a deploy can be scheduled.
    let timeHasPassed: Bool

    /// The destination the refusal was reached for, BY KIND ("Netlify",
    /// "Cloudflare Pages", "a folder" — never a path), or nil when the plan
    /// is not refused or its refusal is not about a destination. Read only by
    /// the trail line a refusal at the act leaves (#322, #396).
    let refusedOver: String?

    /// When the deploy this would replace is set for, or nil when it replaces
    /// nothing (issue #195). Read in the working folder the deploy would be
    /// set from (Mac-wide until #237) — see `ScheduledDeploy.momentBeingReplaced`.
    let replacing: Date?

    let locale: Locale

    /// The course's own word for a class, for what the teacher reads (#1031).
    let noun: ClassNoun

    // MARK: - Computed properties

    /// True when scheduling this would work.
    var isSchedulable: Bool {
        return problem == nil
    }

    /// Every destination, joined the way a teacher would say them: "A",
    /// "A and B", "A, B and C" — no comma before "and", the same joining an
    /// immediate deploy's result uses.
    var destinationsText: String {
        return MultiDestinationDeployRunner.joinedWithAnd(destinations)
    }

    /// The whole plan, in words meant to be read aloud, in the class form,
    /// which the assistant's model reads (#267); the teacher
    /// reads `describe(noun:)` in the course's own.
    var description: String {
        return describe(noun: .class)
    }

    /// The same plan as the teacher reads it, in the course's own noun.
    var forTheTeacher: String {
        return describe(noun: noun)
    }

    /// Where the deploy goes and when: the plan's first sentence.
    var opening: String {
        return ScheduledDeployWording.planOpening(
            course: courseCode,
            section: sectionNumber,
            destinations: destinationsText,
            moment: ScheduledDeploy.dayAndTimeText(when, locale: locale)
        )
    }

    /// What this takes the place of, or nil when it replaces nothing. Apart
    /// from the rest because the sheet draws it as a warning (#1204).
    var whatItReplaces: String? {
        guard let replacing else {
            return nil
        }
        return AssistWording.scheduleReplaces(
            moment: ScheduledDeploy.dayAndTimeText(replacing, locale: locale)
        )
    }

    // MARK: - Functions

    func describe(noun: ClassNoun) -> String {
        if let problem {
            return problem
        }

        var lines: [String] = [opening]
        if let whatItReplaces {
            lines.append(whatItReplaces)
        }
        lines.append("")
        lines.append(whatItNeeds(noun: noun))
        return lines.joined(separator: "\n")
    }

    /// Everything after the opening: what the Mac must be, what happens when
    /// it is not, and what goes out.
    func whatItNeeds(noun: ClassNoun) -> String {
        var lines: [String] = []
        lines.append("For this to happen, at that moment this Mac must be:")
        lines.append("  • switched on, and awake — not asleep or shut down")
        lines.append("  • with the lid open, if closing it puts it to sleep")
        // Not "plugged in, if it is a laptop" (said until #521): launchd runs
        // the job on battery — nothing in the agent's plist gates on power —
        // so the cable was standing in for "has not idle-slept". What battery
        // really changes is how soon a Mac left alone goes to sleep, which is
        // what this line says (Russell's words, 2026-10-16) — its own line
        // after the list, not a bullet: it is a sentence, and does not read
        // on from "this Mac must be:" (the implementation review's L1).
        lines.append("")
        lines.append("On battery, a Mac goes to sleep sooner, so be sure to keep it awake until then.")
        lines.append("")
        lines.append(ScheduledDeployWording.whenAsleepThen(noun: noun))
        lines.append("")
        // The agent rebuilds only when something has changed and then
        // deploys, which is what the Deploy button does. So a page written
        // after the alarm was set IS in what goes out, and the teacher is
        // told that plainly — otherwise they would keep previewing out of
        // caution the night before.
        lines.append(ScheduledDeployWording.whatGoesOut)

        return lines.joined(separator: "\n")
    }

    // MARK: - Initializer

    init(
        courseCode: String,
        sectionNumber: Int,
        when: Date,
        destinations: [String],
        problem: String?,
        timeHasPassed: Bool = false,
        refusedOver: String?,
        replacing: Date? = nil,
        locale: Locale = Locale.current,
        noun: ClassNoun
    ) {
        self.noun = noun
        self.courseCode = courseCode
        self.sectionNumber = sectionNumber
        self.when = when
        self.destinations = destinations
        self.problem = problem
        self.timeHasPassed = timeHasPassed
        self.refusedOver = refusedOver
        self.replacing = replacing
        self.locale = locale
    }
}

/// The two `launchctl` calls a scheduled deploy needs.
///
/// Behind a protocol so a test can watch what would be asked of launchd
/// without asking it — a test that really bootstrapped an agent would leave
/// one in the person running the suite.
///
/// Not tied to any thread (#899 pm-4): it only runs `/bin/launchctl`, so a
/// step, an Undo or a Redo made off the main actor sets and removes a deploy
/// for later exactly as one made on it.
nonisolated protocol LaunchControlRunning: Sendable {

    // MARK: - Functions

    /// The deploy written in this file now waits for its time, and macOS is
    /// to know. Returns nil on success, or what launchctl said.
    func bootstrap(plistURL: URL) -> String?

    /// The deploy of this name no longer waits; its run, if it is working,
    /// is ended. Silent about one that was not there: cancelling something
    /// already gone is not a failure.
    func bootOut(label: String)
}

/// A runner that passes every call on and notes what launchd said when it
/// refused a job (#899 u7-9): setting a deploy for later goes through the
/// step, whose op says only that the job was not set, and the teacher is
/// told launchd's own words.
nonisolated final class LaunchdRefusalNoting: LaunchControlRunning, Sendable {

    // MARK: - Stored properties

    let runner: LaunchControlRunning

    /// What launchd last said, under a lock the compiler checks (#1094).
    private let noted: LockedValue<String?> = LockedValue(nil)

    // MARK: - Computed properties

    /// What launchd said when it last refused a job, or nil.
    var refusal: String? {
        return noted.value
    }

    // MARK: - Initializer

    init(runner: LaunchControlRunning) {
        self.runner = runner
    }

    // MARK: - Functions

    func bootstrap(plistURL: URL) -> String? {
        let said: String? = runner.bootstrap(plistURL: plistURL)
        if let said {
            noted.value = said
        }
        return said
    }

    func bootOut(label: String) {
        runner.bootOut(label: label)
    }
}

/// The real `launchctl`.
///
/// macOS has ONE job for every deploy set for later (`ScheduledDeployJob`,
/// #1062), so both calls bring that one up to date. A deploy a released
/// version set is still a job of its own, and is handled under its own name.
///
/// `bootstrap` and `bootout` rather than the deprecated `load`/`unload`:
/// the modern pair names the domain explicitly (`gui/<uid>`, the logged-in
/// user's session), reports real errors, and is what launchd's own
/// documentation has told people to use for years.
nonisolated struct LaunchControl: LaunchControlRunning {

    // MARK: - Stored properties

    /// A job with a stand-in `launchctl`, given only by a test. Nil in the
    /// app, where `launchctl` is the real one and `mayReachLaunchd` decides.
    let jobInATest: ScheduledDeployJob?

    // MARK: - Computed properties

    /// The logged-in user's GUI domain, e.g. "gui/501".
    var domainTarget: String {
        return "gui/\(getuid())"
    }

    // MARK: - Initializer

    init(jobInATest: ScheduledDeployJob? = nil) {
        self.jobInATest = jobInATest
    }

    // MARK: - Functions

    func bootstrap(plistURL: URL) -> String? {
        if jobInATest == nil && !LaunchControl.mayReachLaunchdNow {
            return LaunchControl.refusedUnderATestRun
        }
        let job: ScheduledDeployJob = jobInATest ?? ScheduledDeployJob()
        if plistURL.deletingLastPathComponent().path != ScheduledDeploy.launchAgentsDirectoryURL().path {
            return job.bringUpToDate()
        }
        // A released version's, handed back after a new one could not be set.
        let result = job.launchctl(["bootstrap", domainTarget, plistURL.path])
        if result.exitCode == 0 {
            return nil
        }
        let message: String = result.output.trimmingCharacters(in: .whitespacesAndNewlines)
        return message.isEmpty ? "launchctl exited with code \(result.exitCode)." : message
    }

    func bootOut(label: String) {
        if jobInATest == nil && !LaunchControl.mayReachLaunchdNow {
            return
        }
        let job: ScheduledDeployJob = jobInATest ?? ScheduledDeployJob()
        // A released version's job of this name, if there is one.
        _ = job.launchctl(["bootout", "\(domainTarget)/\(label)"])
        ScheduledDeployJob.endTheRun(label: label)
        job.bringUpToDate(leavingOut: label)
    }

    /// What this says when it refuses to run, because a test is driving.
    static let refusedUnderATestRun: String =
        "launchctl was not run: this app is writing its agents somewhere other than "
        + "~/Library/LaunchAgents, which only a test does. Pass FakeLaunchControl."

    /// Whether `run` may hand anything to the real launchd — the refusal
    /// below, as a pure function.
    nonisolated static func mayReachLaunchd(overrideIsSet: Bool, isRunningTests: Bool, stateDirectory: URL?) -> Bool {
        if overrideIsSet {
            return false
        }
        if isRunningTests {
            return false
        }
        if stateDirectory != nil {
            return false
        }
        return true
    }

    /// The same, for this process as it is.
    nonisolated static var mayReachLaunchdNow: Bool {
        return mayReachLaunchd(
            overrideIsSet: ScheduledDeploy.launchAgentsDirectoryOverride != nil,
            isRunningTests: BuildOutputLocation.isRunningTests,
            stateDirectory: RealHome.stateDirectory
        )
    }

    /// Runs launchctl and collects what it said.
    ///
    /// **It refuses outright while `launchAgentsDirectoryOverride` is set**,
    /// which is set by tests and by nothing else. Every test that can reach an
    /// agent is supposed to pass `FakeLaunchControl`, and that was a rule for
    /// whoever writes the test — exactly the kind that holds until somebody
    /// adds the eleventh one. The cost of forgetting is not a red test: the
    /// suite builds an ICS3U fixture, and "a course a teacher plausibly has"
    /// means the forgotten default would boot out and delete Russell's own
    /// ICS3U schedule on the machine running it. So the guard is structural
    /// rather than written down.
    ///
    /// **And it refuses under the suite even with NO override**, since issue
    /// #240: `ScheduledDeploy.launchAgentsDirectoryURL()` now answers a
    /// throwaway folder there, so a test that forgot the override would
    /// otherwise write its plist somewhere harmless and then hand that plist
    /// to the REAL launchd — the redirect would have un-guarded the one call
    /// it most needed to keep guarded.
    ///
    /// **And under a state folder (#154), with or without a UI test.** A
    /// plist written under a state folder and handed to the real launchd
    /// would fire a real publish at a real time; nothing about the folder
    /// the agent was written to stops launchd from running it.
    static func run(arguments: [String]) -> (exitCode: Int32, output: String) {
        if !mayReachLaunchdNow {
            return (exitCode: -1, output: refusedUnderATestRun)
        }
        let process: Process = Process()
        process.executableURL = URL(fileURLWithPath: "/bin/launchctl")
        process.arguments = arguments
        let pipe: Pipe = Pipe()
        process.standardOutput = pipe
        process.standardError = pipe
        do {
            try process.run()
        } catch {
            return (exitCode: -1, output: error.localizedDescription)
        }
        let data: Data = pipe.fileHandleForReading.readDataToEndOfFile()
        process.waitUntilExit()
        return (exitCode: process.terminationStatus, output: String(decoding: data, as: UTF8.self))
    }
}
