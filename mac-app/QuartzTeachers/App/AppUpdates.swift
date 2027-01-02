import AppKit
import Observation
import Sparkle
import SwiftUI

/// Plantoir finding and installing its own new versions (#204).
///
/// **What is settled, and where.** Ask first, check once a day, never install
/// while work is under way, never a development feed, quit never refused:
/// `contracts/shared-rules.json` → `appUpdates`, from the decisions on #204.
/// The reasoning, what was measured and what was rejected:
/// `documentation/09-mac-app.md` → "Updating itself".
///
/// **Created only in `applicationDidFinishLaunching`, and only when the bundle
/// carries a feed.** Never as a stored property of the `App` struct: Swift
/// initialises those BEFORE `init()` runs, so the updater would start inside
/// the assistant's server and inside a scheduled publish, before the checks
/// that turn those launches away. Three independent things keep it out of
/// them — they never reach `applicationDidFinishLaunching`, `shouldStart`
/// refuses their flags, and nothing is created until `start()` — and
/// `AppUpdatesStartTests` pins each.
///
/// **Holding an install.** The updater's own window asks the teacher to
/// "Install and Relaunch". Its answer passes through `HoldingUserDriver`, which
/// hands it here instead of straight to the installer: with nothing under way
/// it goes on at once; with work under way (`UpdateGate`) it is KEPT, the
/// teacher is told why, and the install goes on by itself the moment the
/// work is done (Russell, #204 Q3). Keeping the answer — rather than letting
/// the installer have it and postponing its relaunch — is what makes a quit
/// safe: the installer, once prepared, installs on ANY quit, and the only
/// thing that stands it down is being told "skip" before it has been told
/// "install" (the plan review's H1; `SPUCoreBasedUpdateDriver`
/// `finishInstallationWithResponse:` → `cancelUpdate`). So a quit with the
/// answer still here and work under way sets the update aside
/// (`UpdateGate.quitAction`).
@Observable
final class AppUpdates: NSObject, SPUUpdaterDelegate {

    // MARK: - Stored properties

    static let shared: AppUpdates = AppUpdates(defaults: PlantoirDefaults.shared)

    /// Whether an updater exists — false in every development build, which
    /// has no feed, and in the test host. The menu item is drawn only when
    /// this is true.
    private(set) var isRunning: Bool = false

    /// The updater's own answer, kept in step with it. NOT "false while a
    /// session is open": because the wrapper answers `showUpdateInFocus`, the
    /// updater turns this back on as soon as its window is shown
    /// (`SPUUpdater.m` :894-897), and a click then brings that window
    /// forward — or, while an install is held here, re-shows the held notice
    /// (`checkForUpdates`). No second Install can reach the installer either
    /// way: the only kept answer is here. It is false only in the moment
    /// between starting a check and showing its window.
    private(set) var canCheckForUpdates: Bool = false

    @ObservationIgnored private var updater: SPUUpdater?
    @ObservationIgnored private var userDriver: HoldingUserDriver?
    @ObservationIgnored private var canCheckObservation: NSKeyValueObservation?

    /// Where an update stands, as far as quitting is concerned.
    private(set) var prepared: UpdateGate.PreparedUpdate = .none

    /// How many times the held notice has been put up — counted before the
    /// test guard, so a test can see the menu item asked for it.
    @ObservationIgnored private(set) var heldNoticesShown: Int = 0

    /// Whether an install is being held here right now.
    var isHoldingAnInstall: Bool {
        return prepared == .heldForWork || prepared == .postponedAtInstall
    }

    /// The installer's question, still unanswered: "Install and Relaunch?".
    @ObservationIgnored private var readyReply: ((SPUUserUpdateChoice) -> Void)?

    /// The installer's LAST question, "may I relaunch now?", answered "not
    /// yet" (`updater(_:shouldPostponeRelaunchForUpdate:untilInvokingBlock:)`).
    @ObservationIgnored private var postponedInstall: (() -> Void)?

    /// What the install is being held for, in the teacher's words.
    @ObservationIgnored private var heldWork: String?

    /// The version in hand, "1.3.2 (3120)".
    @ObservationIgnored private var versionInHand: String?

    /// How the install now under way came about, for `update installing`.
    @ObservationIgnored private var installMoment: UpdateTrail.InstallMoment = .straightAway

    /// Whether the app has handed the installer the teacher's Install, so
    /// the quit that follows is the installer's (#560: the `app closed` line
    /// says "to install a new version"). Set only where the APP decides to
    /// install — `installNow`, and the postponed install let go in
    /// `heldWorkIsDone` — never from `willInstallUpdate`, which also fires
    /// when the teacher quits with an update ready (that quit is theirs).
    /// Cleared when the updater stops, and when the installer's last look
    /// postpones the relaunch for work under way (a ⌘Q in that wait is the
    /// teacher's).
    @ObservationIgnored private(set) var isQuittingToInstall: Bool = false

    /// Watches for held work to end.
    @ObservationIgnored private var watchTask: Task<Void, Never>?

    /// The notice saying why the install is waiting.
    @ObservationIgnored private var heldNotice: NSAlert?

    /// Versions already written as `update found` in this launch.
    @ObservationIgnored private var versionsFoundThisLaunch: [String] = []

    /// Whether the check now running is one the teacher asked for.
    @ObservationIgnored private var teacherAskedForThisCheck: Bool = false

    /// A held scheduled offer, and the retries that bring it forward (#472).
    @ObservationIgnored let reminders: UpdateReminders

    /// The standard driver's delegate: told, with the offer in hand, whether
    /// a scheduled offer is shown at once or held, and when the alert gets
    /// the teacher's attention (#472).
    @ObservationIgnored private var reminderDelegate: UpdateReminderDelegate?

    /// The retries for the offer now held, if any.
    @ObservationIgnored private var retryTask: Task<Void, Never>?

    /// Whether a failure of the DAILY check has been written this launch.
    @ObservationIgnored private var hasNotedADailyCheckFailure: Bool = false

    /// What finishes a quit that is waiting for a set-aside update to stand
    /// down.
    @ObservationIgnored private var quitWaiter: (() -> Void)?

    /// Whether the kept answer came from the updater's RESUMED window (an
    /// installer already prepared, `showUpdateFound` at the installing stage)
    /// rather than from "Ready to Install". A "skip" there also marks the
    /// version skipped, so a set-aside puts the skipped-version values back.
    @ObservationIgnored private var keptAnswerIsFromTheResumedWindow: Bool = false

    /// The skipped-version values as they were before a set-aside from the
    /// resumed window, restored when the session ends.
    @ObservationIgnored private var skippedVersionsToRestore: [String: Any?]?

    /// True from the moment a quit hands the installer "skip" until the
    /// session ends. The resumed window's answer passes through the updater's
    /// own `userDidMake` before it acts, so without this the set-aside would
    /// be written as the TEACHER answering Skip (the slice-2 review's L3).
    @ObservationIgnored private var isSettingAside: Bool = false

    /// Where the gate's facts come from — the live Mac, or a test's own.
    /// A test that read the real process table would go red whenever the
    /// Debug app it shares an executable with had a scheduled publish going.
    @ObservationIgnored var factsProvider: () -> UpdateGate.Facts = {
        return UpdateGate.currentFacts()
    }

    /// Where the offer not yet answered, the updater's skipped versions and
    /// the version being installed are kept.
    @ObservationIgnored private let defaults: UserDefaults

    // MARK: - Computed properties

    /// This version, "1.3.1 (3100)".
    static var runningVersion: String {
        let info: [String: Any] = Bundle.main.infoDictionary ?? [:]
        let version: String = info["CFBundleShortVersionString"] as? String ?? "?"
        let build: String = info["CFBundleVersion"] as? String ?? "?"
        return UpdateTrail.versionText(version: version, build: build)
    }

    /// Whether an updater was ever created in this process — for the test
    /// that proves the suite never creates one.
    var hasAnUpdater: Bool {
        return updater != nil
    }

    // MARK: - Initializer

    /// The store has no default, so a test cannot be given the settings of
    /// the Plantoir installed on the computer running it by leaving it out
    /// (#1270).
    init(defaults: UserDefaults) {
        self.defaults = defaults
        self.reminders = UpdateReminders(defaults: defaults)
        super.init()
    }

    // MARK: - Functions

    /// Whether this launch should have an updater at all.
    ///
    /// No under tests; no for the assistant's server, a scheduled publish, or
    /// writing the contracts (each read from its own constant, never retyped);
    /// no when the bundle has no feed — every development build.
    ///
    /// No under a state folder (#154), whatever the bundle carries: the
    /// updater keeps its own values in the REAL preferences domain (it opens
    /// the host bundle's defaults itself, past `PlantoirDefaults`) and could
    /// replace the app a test is driving.
    nonisolated static func shouldStart(
        infoDictionary: [String: Any],
        arguments: [String],
        isRunningTests: Bool,
        stateDirectory: URL?,
        headlessFlags: [String]
    ) -> Bool {
        if isRunningTests {
            return false
        }
        if stateDirectory != nil {
            return false
        }
        for flag in headlessFlags {
            if arguments.contains(flag) {
                return false
            }
        }
        guard let feed = infoDictionary["SUFeedURL"] as? String else {
            return false
        }
        return !feed.trimmingCharacters(in: .whitespaces).isEmpty
    }

    /// The flags that turn this binary into something other than an app.
    static var headlessFlags: [String] {
        return [
            AssistMCPServer.flag, ScheduledDeploy.runFlag, ScheduledDeployJob.lookAfterFlag,
            ScheduledDeployJob.settleFlag, AssistContract.flag,
        ]
    }

    /// Creates the updater and starts its daily check. Called once, from
    /// `applicationDidFinishLaunching`, and only when `shouldStart` says so.
    func start() {
        if updater != nil {
            return
        }
        let delegate: UpdateReminderDelegate = UpdateReminderDelegate(owner: self)
        reminderDelegate = delegate
        let driver: HoldingUserDriver = HoldingUserDriver(hostBundle: Bundle.main, owner: self, delegate: delegate)
        adopt(driver)
        reminders.noteRunning(version: AppUpdates.runningVersion)
        let made: SPUUpdater = SPUUpdater(
            hostBundle: Bundle.main,
            applicationBundle: Bundle.main,
            userDriver: driver,
            delegate: self
        )
        // The updater reads a feed address from the user defaults BEFORE the
        // Info.plist, so `defaults write … SUFeedURL …` would point a released
        // Plantoir somewhere else — a development feed by another name
        // (decision 5; the plan review's M4). Cleared every launch.
        _ = made.clearFeedURLFromUserDefaults()
        updater = made
        // The updater changes this on the main thread (it is a main-actor
        // type), so the observation is delivered there too.
        canCheckObservation = made.observe(\.canCheckForUpdates, options: [.initial, .new]) { observed, _ in
            MainActor.assumeIsolated {
                AppUpdates.shared.canCheckForUpdates = observed.canCheckForUpdates
            }
        }
        do {
            try made.start()
            isRunning = true
            // An offer held in an earlier run and never seen (#472): looked
            // for again NOW — in the same run-loop turn as `start()`, which
            // Sparkle leaves free on purpose; a turn later its own cycle has
            // a session in progress and refuses the call (SPUUpdater.m
            // :172-174, :543, :664). The day's check is still stamped when
            // this one starts, so the offer returns today, not tomorrow.
            if reminders.shouldCheckAgainAtLaunch(runningVersion: AppUpdates.runningVersion) {
                made.checkForUpdatesInBackground()
            }
        } catch {
            let code: Int = (error as NSError).code
            ActivityTrail.note(.updateStopped, UpdateTrail.stoppedLine(version: nil, code: code))
        }
    }

    /// Remembers the wrapper, so a held install can close the updater's own
    /// window. Separate from `start` so a test can hand in one of its own.
    func adopt(_ driver: HoldingUserDriver) {
        userDriver = driver
    }

    /// Sparkle was handed a scheduled offer (#472). If its driver is holding
    /// the alert rather than showing it, the retries begin: after 1, 2, 4…
    /// minutes, while the offer is still pending and the app is active, the
    /// held alert is brought forward — the same call Check for Updates…
    /// makes — and they stop the moment the alert is seen or answered.
    func scheduledOfferWasHandedToSparkle(version: String, shownAtOnce: Bool) {
        reminders.noteOffered(version: version, shownAtOnce: shownAtOnce)
        retryTask?.cancel()
        retryTask = nil
        if shownAtOnce {
            return
        }
        retryTask = Task { @MainActor [weak self] in
            var attempt: Int = 0
            while !Task.isCancelled {
                let minutes: Int = UpdateReminders.minutesBeforeRetry(attempt)
                try? await Task.sleep(for: .seconds(minutes * 60))
                guard let self, !Task.isCancelled else {
                    return
                }
                if self.reminders.pendingVersion == nil {
                    return
                }
                // Only while the app is active AND the teacher has not
                // touched the keyboard or mouse for a few seconds (the
                // implementation review's finding 3): a held alert is shown
                // key with Install focused, and brought forward mid-keystroke
                // a Return typed into Plantoir would install the update.
                if self.reminders.shouldBringForward(
                    appIsActive: NSApp.isActive, secondsSinceInput: AppUpdates.secondsSinceLastInput()
                ) {
                    self.userDriver?.showUpdateInFocus()
                }
                attempt += 1
            }
        }
    }

    /// How long since the teacher last typed or moved the mouse, as Sparkle
    /// asks it for its own idle test. Nil when the event source cannot say.
    nonisolated static func secondsSinceLastInput() -> TimeInterval? {
        guard let anyInput = CGEventType(rawValue: ~0) else {
            return nil
        }
        return CGEventSource.secondsSinceLastEventType(.combinedSessionState, eventType: anyInput)
    }

    /// The alert reached the teacher — seen, or answered — so nothing is
    /// pending and the retries stop (#472).
    func offerReachedTheTeacher() {
        reminders.noteSeenOrAnswered()
        retryTask?.cancel()
        retryTask = nil
    }

    /// Check for Updates…, from the menu.
    ///
    /// While an install is held here the updater's own windows are closed, so
    /// the click re-shows the held notice instead. While any other session is
    /// open, the updater brings its own window forward. Neither is a new check
    /// the teacher asked for, so neither changes how its failures are written
    /// (once per launch for the daily check).
    func checkForUpdates() {
        if prepared == .heldForWork || prepared == .postponedAtInstall {
            showHeldNotice(work: heldWork ?? "")
            return
        }
        guard let updater else {
            return
        }
        if !updater.sessionInProgress {
            teacherAskedForThisCheck = true
        }
        updater.checkForUpdates()
    }

    /// The gate, asked of wherever this instance's facts come from.
    private func workUnderWayNow() -> String? {
        return UpdateGate.workUnderWay(facts: factsProvider())
    }

    // MARK: - Functions: the install, held and let go

    /// The installer is prepared and asking "Install and Relaunch?". The
    /// question is kept here until the teacher answers it.
    func updateIsReady(reply: @escaping (SPUUserUpdateChoice) -> Void, fromTheResumedWindow: Bool = false) {
        readyReply = reply
        keptAnswerIsFromTheResumedWindow = fromTheResumedWindow
        prepared = .readyToInstall
    }

    /// The teacher answered the updater's RESUMED window — the one it shows
    /// when a check finds an installer already prepared, with "Install and
    /// Relaunch" and "Install on Quit" (the plan review of slice 1, L3). The
    /// updater would hand that answer straight to the installer; it comes
    /// here instead, so the quit protection holds on this path too.
    /// "Install on Quit" keeps the answer — a quit with nothing under way then
    /// installs, which is what it promised, and one with work under way sets it
    /// aside. Skip This Version is the teacher's own, and goes on.
    func teacherAnsweredResumedWindow(_ choice: SPUUserUpdateChoice) {
        switch choice {
        case .install:
            teacherAnsweredReady(.install)
        case .skip:
            forwardReady(.skip)
        default:
            // "Install on Quit": the answer is kept here and never reaches the
            // updater, so its own `userDidMake` is not called — the trail
            // line is written here instead.
            ActivityTrail.note(
                .updateAnswered,
                UpdateTrail.answeredLine(answer: .installOnQuit, version: versionInHand ?? "?")
            )
        }
    }

    /// The teacher answered the updater's "Install and Relaunch".
    func teacherAnsweredReady(_ choice: SPUUserUpdateChoice) {
        if choice != .install {
            forwardReady(choice)
            return
        }
        guard let work = workUnderWayNow() else {
            installNow(.straightAway)
            return
        }
        prepared = .heldForWork
        // The updater's own "Ready to Install" window stays up with a button
        // that now does nothing; close it so the only thing on screen says
        // what is happening.
        userDriver?.closeTheUpdatersWindows()
        hold(for: work)
    }

    /// The installer's last question before relaunching. Asked again here in
    /// case work began in the instant since the teacher's Install — after
    /// which the answer has gone, and a quit would install anyway (the one
    /// case `appUpdates.atQuit` says cannot be prevented).
    func updater(
        _ updater: SPUUpdater,
        shouldPostponeRelaunchForUpdate item: SUAppcastItem,
        untilInvokingBlock installHandler: @escaping () -> Void
    ) -> Bool {
        guard let work = workUnderWayNow() else {
            return false
        }
        postponedInstall = installHandler
        prepared = .postponedAtInstall
        // The relaunch is waiting on the work, so a quit during the wait is
        // the teacher's (#560 review): the update installs as Plantoir quits,
        // as Install on Quit does, and its own line says so. Set again when
        // the held work ends and the app lets the install go.
        isQuittingToInstall = false
        hold(for: work)
        return true
    }

    /// Says why the install is waiting, and waits.
    private func hold(for work: String) {
        heldWork = work
        ActivityTrail.note(
            .updateHeldWhileWorkIsUnderWay,
            UpdateTrail.heldLine(work: work, version: versionInHand ?? "?")
        )
        showHeldNotice(work: work)
        watchTask?.cancel()
        watchTask = Task { @MainActor in
            await self.waitUntilNothingIsUnderWay()
        }
    }

    /// Returns once nothing is under way, or when the wait is cancelled.
    ///
    /// Event-driven, never on a clock: it wakes when this app's own record of
    /// publishes and preview builds changes, when a process it is waiting for
    /// ends, or when a lease folder changes — and then asks the whole gate
    /// again, because new work may have started meanwhile. Each round arms its
    /// watches FIRST and asks SECOND, so work that ends in between is seen.
    private func waitUntilNothingIsUnderWay() async {
        while !Task.isCancelled {
            let facts: UpdateGate.Facts = factsProvider()
            if UpdateGate.workUnderWay(facts: facts) == nil {
                heldWorkIsDone()
                return
            }
            let targets = UpdateGate.watchTargets(for: facts)
            var streams: [AsyncStream<Void>] = [AppUpdates.changesInThisApp()]
            for pid in targets.processIDs {
                streams.append(ProcessEnding.ends(of: pid))
            }
            for folder in targets.leaseFolders {
                streams.append(AppUpdates.changes(at: folder))
            }
            if workUnderWayNow() == nil {
                heldWorkIsDone()
                return
            }
            await AppUpdates.firstOf(streams)
        }
    }

    /// The held work is over: install and open again, straight away
    /// (Russell, #204 Q3 — the teacher already said yes).
    private func heldWorkIsDone() {
        let work: String = heldWork ?? ""
        switch prepared {
        case .heldForWork:
            installNow(.afterHeldWork(work))
        case .postponedAtInstall:
            installMoment = .afterHeldWork(work)
            isQuittingToInstall = true
            let handler: (() -> Void)? = postponedInstall
            postponedInstall = nil
            prepared = .none
            heldWork = nil
            closeHeldNotice()
            handler?()
        case .none, .readyToInstall:
            break
        }
    }

    /// Gives the installer the teacher's Install.
    private func installNow(_ moment: UpdateTrail.InstallMoment) {
        installMoment = moment
        isQuittingToInstall = true
        prepared = .none
        heldWork = nil
        watchTask?.cancel()
        watchTask = nil
        closeHeldNotice()
        forwardReady(.install)
    }

    /// Hands an answer to the installer's question, once.
    private func forwardReady(_ choice: SPUUserUpdateChoice) {
        guard let reply = readyReply else {
            return
        }
        readyReply = nil
        if choice != .install {
            prepared = .none
        }
        reply(choice)
    }

    // MARK: - Functions: quitting

    /// What this quit does to a prepared update, and writes the line for an
    /// install that will happen as Plantoir goes. `.setAside` is left to
    /// `setAsideForQuit`, which the caller then runs.
    func decideAtQuit() -> UpdateGate.QuitAction {
        if prepared == .none {
            return .nothingToDo
        }
        let work: String? = workUnderWayNow()
        let action: UpdateGate.QuitAction = UpdateGate.quitAction(prepared: prepared, workUnderWay: work != nil)
        if action == .installsAsItQuits {
            var stillGoing: String? = nil
            if prepared == .postponedAtInstall {
                stillGoing = work
            }
            noteInstalling(moment: .asPlantoirQuits(workStillGoing: stillGoing))
        }
        if action == .setAside {
            heldWork = work
        }
        return action
    }

    /// Tells the installer to stand down, and calls `whenDone` once the
    /// updater says the session is over. That means the stand-down was SENT —
    /// queued on the updater's connection to its installer — not that the
    /// installer has acted on it; that it lands before the app is gone is a
    /// runtime fact the dress rehearsal measures (V4b).
    ///
    /// **The one timed wait here, and it is a bound, not a guess.** If the
    /// updater never reports the end of the session, the quit would hang for
    /// ever — and a quit during a log out holds up the whole Mac. So after ten
    /// seconds the quit goes ahead regardless, and the trail says the
    /// installer may not have heard. The signal that finishes the wait is the
    /// updater's own `didFinishUpdateCycleFor`; the clock only caps it.
    func setAsideForQuit(whenDone: @escaping () -> Void) {
        let work: String = heldWork ?? ""
        ActivityTrail.note(
            .updateSetAside,
            UpdateTrail.setAsideLine(version: versionInHand ?? "?", work: work)
        )
        quitWaiter = whenDone
        watchTask?.cancel()
        watchTask = nil
        closeHeldNotice()
        heldWork = nil
        if keptAnswerIsFromTheResumedWindow {
            // "Skip" in the resumed window also marks the version skipped,
            // which would stop the daily check offering it again — the
            // opposite of "set aside". Put the values back once the updater
            // has written them, at the end of the session.
            var saved: [String: Any?] = [:]
            for key in AppUpdates.skippedVersionKeys {
                saved[key] = defaults.object(forKey: key)
            }
            skippedVersionsToRestore = saved
        }
        isSettingAside = true
        forwardReady(.skip)
        Task { @MainActor in
            try? await Task.sleep(for: .seconds(10))
            self.finishWaitingQuit(heardBack: false)
        }
    }

    /// The updater's skipped-version values (`SUConstants.m`), which a
    /// set-aside from the resumed window puts back as they were.
    static let skippedVersionKeys: [String] = [
        "SUSkippedVersion",
        "SUSkippedMajorVersion",
        "SUSkippedMajorSubreleaseVersion"
    ]

    /// Puts the skipped-version values back, if a set-aside saved them.
    private func restoreSkippedVersions() {
        guard let saved = skippedVersionsToRestore else {
            return
        }
        skippedVersionsToRestore = nil
        if !PlantoirDefaults.mayChange(defaults) {
            return
        }
        for (key, value) in saved {
            if let value {
                defaults.set(value, forKey: key)
            } else {
                defaults.removeObject(forKey: key)
            }
        }
    }

    /// Lets a waiting quit go.
    private func finishWaitingQuit(heardBack: Bool) {
        guard let waiter = quitWaiter else {
            return
        }
        quitWaiter = nil
        // Even when the bound fires: a version left marked "skipped" would not
        // be offered by the daily check again.
        restoreSkippedVersions()
        if !heardBack {
            ActivityTrail.note(
                .updateStopped,
                "the installer did not confirm it had stood down within ten seconds of quitting; "
                    + "Plantoir \(versionInHand ?? "?") may install as Plantoir quits"
            )
        }
        waiter()
    }

    /// Writes `update installing`, and leaves the note the NEW version reads
    /// at its first launch to say it was installed by its own updater.
    private func noteInstalling(moment: UpdateTrail.InstallMoment) {
        let version: String = versionInHand ?? "?"
        ActivityTrail.note(
            .updateInstalling,
            UpdateTrail.installingLine(from: AppUpdates.runningVersion, to: version, moment: moment)
        )
        if !PlantoirDefaults.mayChange(defaults) {
            return
        }
        if let versionInHand {
            defaults.set(versionInHand, forKey: UpdateTrail.installingVersionKey)
        }
    }

    // MARK: - Functions: what the teacher is shown

    /// The held notice — NOT modal. A modal window here would stop the very
    /// work it is waiting for from being seen to end, and would be on screen
    /// when the app quits to install.
    private func showHeldNotice(work: String) {
        heldNoticesShown += 1
        closeHeldNotice()
        if WorkspaceModel.isRunningTests {
            return
        }
        let alert: NSAlert = heldAlert(work: work)
        alert.layout()
        alert.window.center()
        alert.window.makeKeyAndOrderFront(nil)
        NSApp.activate()
        heldNotice = alert
    }

    /// The held notice, built but not shown, so a test can press its Help
    /// button.
    func heldAlert(work: String) -> NSAlert {
        let alert: NSAlert = NSAlert()
        alert.wearLook(of: .updateWaitsForWork)
        alert.wearHelp(opening: .updates)
        alert.messageText = UpdateWording.heldTitle(work: work)
        // In the one state where a quit cannot be stopped from installing,
        // the notice must not promise that it sets the update aside
        // (`appUpdates.atQuit`, postponedAtInstall).
        if prepared == .postponedAtInstall {
            alert.informativeText = UpdateWording.heldExplanationOnceInstalling
        } else {
            alert.informativeText = UpdateWording.heldExplanation
        }
        alert.addButton(withTitle: UpdateWording.okButton)
        let button: NSButton = alert.buttons[0]
        button.target = self
        button.action = #selector(closeHeldNotice)
        return alert
    }

    @objc private func closeHeldNotice() {
        heldNotice?.window.orderOut(nil)
        heldNotice = nil
    }

    /// The managed-Mac refusal, which the updater drops in silence.
    private func showNeedsAdministrator() {
        if WorkspaceModel.isRunningTests {
            return
        }
        AppUpdates.needsAdministratorAlert().runModal()
    }

    /// The refusal, built but not shown.
    static func needsAdministratorAlert() -> NSAlert {
        let alert: NSAlert = NSAlert()
        alert.wearLook(of: .updateNeedsAnAdministrator)
        alert.wearHelp(opening: .updates)
        alert.messageText = UpdateWording.needsAdministratorTitle
        alert.informativeText = UpdateWording.needsAdministratorExplanation
        alert.addButton(withTitle: UpdateWording.okButton)
        return alert
    }

    /// The session is over however it ended: nothing is prepared any more.
    private func sessionEnded() {
        isSettingAside = false
        prepared = .none
        readyReply = nil
        keptAnswerIsFromTheResumedWindow = false
        postponedInstall = nil
        heldWork = nil
        watchTask?.cancel()
        watchTask = nil
        closeHeldNotice()
        teacherAskedForThisCheck = false
    }

    // MARK: - Functions: the updater's reports, for the trail

    func updater(_ updater: SPUUpdater, didFindValidUpdate item: SUAppcastItem) {
        let found: String = UpdateTrail.versionText(
            version: item.displayVersionString, build: item.versionString
        )
        versionInHand = found
        if versionsFoundThisLaunch.contains(found) {
            return
        }
        versionsFoundThisLaunch.append(found)
        ActivityTrail.note(
            .updateFound,
            UpdateTrail.foundLine(
                found: found,
                running: AppUpdates.runningVersion,
                teacherAsked: teacherAskedForThisCheck,
                important: item.isCriticalUpdate
            )
        )
    }

    func updater(
        _ updater: SPUUpdater,
        userDidMake choice: SPUUserUpdateChoice,
        forUpdate updateItem: SUAppcastItem,
        state: SPUUserUpdateState
    ) {
        if isSettingAside {
            return
        }
        offerReachedTheTeacher()
        let answer: UpdateTrail.Answer
        switch choice {
        case .install:
            answer = .install
        case .skip:
            answer = .skip
        default:
            answer = .notNow
        }
        let version: String = UpdateTrail.versionText(
            version: updateItem.displayVersionString, build: updateItem.versionString
        )
        ActivityTrail.note(.updateAnswered, UpdateTrail.answeredLine(answer: answer, version: version))
    }

    func updater(_ updater: SPUUpdater, willInstallUpdate item: SUAppcastItem) {
        versionInHand = UpdateTrail.versionText(version: item.displayVersionString, build: item.versionString)
        noteInstalling(moment: installMoment)
    }

    /// Every stop but "nothing new" (1001), which the end of the cycle
    /// reports. The updater says NOTHING to the teacher when the daily check
    /// cannot update, nor when an administrator's password was asked for and
    /// not given (4007) — so the trail says it, and for 4007 the teacher is
    /// told in our words.
    func updater(_ updater: SPUUpdater, didAbortWithError error: any Error) {
        let code: Int = (error as NSError).code
        // Whatever stopped it, the install is not happening now, so a later
        // quit is the teacher's again (#560; 4007, a password not given, is
        // the one seen in practice).
        isQuittingToInstall = false
        if code == 1001 {
            return
        }
        noteStopped(code: code)
        if UpdateTrail.needsAnAdministrator(code: code) {
            showNeedsAdministrator()
        }
    }

    func updater(
        _ updater: SPUUpdater,
        didFinishUpdateCycleFor updateCheck: SPUUpdateCheck,
        error: (any Error)?
    ) {
        if let error {
            // A cycle that ended in an error installed nothing (#560).
            isQuittingToInstall = false
            let code: Int = (error as NSError).code
            if code == 1001 {
                // Nothing newer: whatever offer was pending has left the
                // feed, and must not be looked for at every launch (#472).
                reminders.noteNothingNew()
            }
            if code == 1001 && teacherAskedForThisCheck {
                ActivityTrail.note(
                    .updateCheckFoundNothingNew,
                    UpdateTrail.nothingNewLine(running: AppUpdates.runningVersion)
                )
            }
            // "Authorize later" (4008) never reaches `didAbortWithError`.
            if code == 4008 {
                noteStopped(code: code)
            }
        }
        sessionEnded()
        restoreSkippedVersions()
        finishWaitingQuit(heardBack: true)
    }

    /// `update stopped`, at most once per launch for the daily check.
    private func noteStopped(code: Int) {
        if !teacherAskedForThisCheck {
            if hasNotedADailyCheckFailure {
                return
            }
            hasNotedADailyCheckFailure = true
        }
        ActivityTrail.note(.updateStopped, UpdateTrail.stoppedLine(version: versionInHand, code: code))
    }

    // MARK: - Functions: the version this launch is

    /// Writes `app updated` when this launch's version differs from the last
    /// one's — by its own updater, or by hand.
    ///
    /// First records the version this teacher began with, for tips (#851): the
    /// line after it rewrites the version last launched.
    static func noteIfThisIsANewVersion(
        running: String = AppUpdates.runningVersion,
        defaults: UserDefaults = PlantoirDefaults.shared
    ) {
        TipsModel.recordTheFirstRelease(running: running, defaults: defaults)
        if let line = UpdateTrail.appUpdatedLine(current: running, defaults: defaults) {
            ActivityTrail.note(.appUpdated, line)
        }
    }

    // MARK: - Functions: waiting for an event

    /// Yields once when this app's own publishes or preview builds change.
    nonisolated static func changesInThisApp() -> AsyncStream<Void> {
        return AsyncStream<Void>(bufferingPolicy: .bufferingNewest(1)) { continuation in
            MainActor.assumeIsolated {
                withObservationTracking {
                    _ = CourseActivity.store.activePublishes
                    _ = CourseActivity.store.previewBuildClaims
                } onChange: {
                    continuation.yield(())
                    continuation.finish()
                }
            }
        }
    }

    /// Yields once when a lease folder changes.
    nonisolated static func changes(at folder: URL) -> AsyncStream<Void> {
        return AsyncStream<Void>(bufferingPolicy: .bufferingNewest(1)) { continuation in
            let task: Task<Void, Never> = Task {
                let events: AsyncStream<ScheduledPublishWatcher.Change> = ScheduledPublishWatcher.changes(
                    at: folder, watching: [.write, .delete, .rename, .extend]
                )
                for await _ in events {
                    continuation.yield(())
                    break
                }
                continuation.finish()
            }
            continuation.onTermination = { _ in
                task.cancel()
            }
        }
    }

    /// Returns when the first of several streams yields, or the task is
    /// cancelled.
    ///
    /// A stream that FINISHES without yielding — a lease folder that could not
    /// be opened — has nothing to say, and is not taken as a change: taking it
    /// as one would ask the gate again at once, find the same work, arm the
    /// same failing watch, and spin. The process being waited for is watched
    /// as well, so the wait still ends when it does.
    nonisolated static func firstOf(_ streams: [AsyncStream<Void>]) async {
        await withTaskGroup(of: Void.self) { group in
            for stream in streams {
                group.addTask {
                    for await _ in stream {
                        return
                    }
                    let silence: AsyncStream<Void> = AsyncStream<Void> { _ in }
                    for await _ in silence {
                        return
                    }
                }
            }
            _ = await group.next()
            group.cancelAll()
        }
    }
}

// MARK: - The updater's own window, with the Install answer passing through here

/// The updater's standard windows, unchanged, except that the teacher's
/// answer to "Install and Relaunch" comes to `AppUpdates` first.
///
/// A thin wrapper rather than a user interface of our own: the updater's
/// windows are localized into 35 languages and maintained by it, and a second
/// set would be ours to keep in step for ever. Every call but two is passed
/// straight through.
final class HoldingUserDriver: NSObject, SPUUserDriver {

    // MARK: - Stored properties

    /// The updater's own windows — `SPUStandardUserDriver`, or a stand-in
    /// a test hands in so nothing appears on screen.
    private let standard: any SPUUserDriver
    private weak var owner: AppUpdates?

    // MARK: - Initializer

    init(standard: any SPUUserDriver, owner: AppUpdates) {
        self.standard = standard
        self.owner = owner
        super.init()
    }

    convenience init(hostBundle: Bundle, owner: AppUpdates, delegate: UpdateReminderDelegate? = nil) {
        self.init(standard: SPUStandardUserDriver(hostBundle: hostBundle, delegate: delegate), owner: owner)
    }

    // MARK: - Functions: the two that are not simply passed on

    func showReady(toInstallAndRelaunch reply: @escaping (SPUUserUpdateChoice) -> Void) {
        guard let owner else {
            standard.showReady(toInstallAndRelaunch: reply)
            return
        }
        owner.updateIsReady(reply: reply)
        standard.showReady { [weak owner] choice in
            owner?.teacherAnsweredReady(choice)
        }
    }

    /// Closes the updater's windows while the install is held.
    func closeTheUpdatersWindows() {
        standard.dismissUpdateInstallation()
    }

    // MARK: - Functions: passed straight through

    func show(_ request: SPUUpdatePermissionRequest, reply: @escaping (SUUpdatePermissionResponse) -> Void) {
        standard.show(request, reply: reply)
    }

    func showUserInitiatedUpdateCheck(cancellation: @escaping () -> Void) {
        standard.showUserInitiatedUpdateCheck(cancellation: cancellation)
    }

    func showUpdateFound(
        with appcastItem: SUAppcastItem,
        state: SPUUserUpdateState,
        reply: @escaping (SPUUserUpdateChoice) -> Void
    ) {
        guard state.stage == .installing, let owner else {
            // A SCHEDULED offer (#472) is reported by the standard driver's
            // DELEGATE, not here: the driver asks it whether it will show
            // the alert at once or hold it inside this very call, before any
            // window is shown — reported before, the answer is the previous
            // offer's; reported after, an alert shown at once may already
            // have been seen and cleared (the implementation review's
            // finding 2).
            standard.showUpdateFound(with: appcastItem, state: state, reply: reply)
            return
        }
        owner.updateIsReady(reply: reply, fromTheResumedWindow: true)
        standard.showUpdateFound(with: appcastItem, state: state) { [weak owner] choice in
            owner?.teacherAnsweredResumedWindow(choice)
        }
    }

    func showUpdateReleaseNotes(with downloadData: SPUDownloadData) {
        standard.showUpdateReleaseNotes(with: downloadData)
    }

    func showUpdateReleaseNotesFailedToDownloadWithError(_ error: any Error) {
        standard.showUpdateReleaseNotesFailedToDownloadWithError(error)
    }

    func showUpdateNotFoundWithError(_ error: any Error, acknowledgement: @escaping () -> Void) {
        standard.showUpdateNotFoundWithError(error, acknowledgement: acknowledgement)
    }

    func showUpdaterError(_ error: any Error, acknowledgement: @escaping () -> Void) {
        standard.showUpdaterError(error, acknowledgement: acknowledgement)
    }

    func showDownloadInitiated(cancellation: @escaping () -> Void) {
        standard.showDownloadInitiated(cancellation: cancellation)
    }

    func showDownloadDidReceiveExpectedContentLength(_ expectedContentLength: UInt64) {
        standard.showDownloadDidReceiveExpectedContentLength(expectedContentLength)
    }

    func showDownloadDidReceiveData(ofLength length: UInt64) {
        standard.showDownloadDidReceiveData(ofLength: length)
    }

    func showDownloadDidStartExtractingUpdate() {
        standard.showDownloadDidStartExtractingUpdate()
    }

    func showExtractionReceivedProgress(_ progress: Double) {
        standard.showExtractionReceivedProgress(progress)
    }

    func showInstallingUpdate(
        withApplicationTerminated applicationTerminated: Bool,
        retryTerminatingApplication: @escaping () -> Void
    ) {
        standard.showInstallingUpdate(
            withApplicationTerminated: applicationTerminated,
            retryTerminatingApplication: retryTerminatingApplication
        )
    }

    func showUpdateInstalledAndRelaunched(_ relaunched: Bool, acknowledgement: @escaping () -> Void) {
        standard.showUpdateInstalledAndRelaunched(relaunched, acknowledgement: acknowledgement)
    }

    func dismissUpdateInstallation() {
        standard.dismissUpdateInstallation()
    }

    func showUpdateInFocus() {
        standard.showUpdateInFocus?()
    }
}

// MARK: - The standard driver's delegate

/// What Sparkle's standard driver tells the app about a scheduled offer
/// (#472): whether it will show it at once or hold it, and when the alert
/// gets the teacher's attention — the signal that stops the retries, so a
/// teacher who leaves the alert open is never made to look at it again (the
/// plan review's finding 13: a repeated `showUpdateInFocus` makes the alert
/// key with Install focused, and a Return typed into Plantoir would install).
///
/// `shouldHandleShowingScheduledUpdate` answers YES, so the standard driver
/// keeps showing the update exactly as before — the app only LISTENS. (The
/// gentle-reminders flag below is declared for honesty's sake; in Sparkle
/// 2.9.6 it gates only a log line for background apps, not whether these
/// callbacks are consulted.)
final class UpdateReminderDelegate: NSObject, SPUStandardUserDriverDelegate {

    // MARK: - Stored properties

    private weak var owner: AppUpdates?

    // MARK: - Initializer

    init(owner: AppUpdates) {
        self.owner = owner
        super.init()
    }

    // MARK: - Functions

    var supportsGentleScheduledUpdateReminders: Bool {
        return true
    }

    func standardUserDriverShouldHandleShowingScheduledUpdate(
        _ update: SUAppcastItem, andInImmediateFocus immediateFocus: Bool
    ) -> Bool {
        // Asked before any window is shown, for scheduled checks only — the
        // one moment the app can learn whether this offer is shown at once
        // or held, with the offer in hand.
        owner?.scheduledOfferWasHandedToSparkle(
            version: UpdateTrail.versionText(version: update.displayVersionString, build: update.versionString),
            shownAtOnce: immediateFocus
        )
        return true
    }

    func standardUserDriverDidReceiveUserAttention(forUpdate update: SUAppcastItem) {
        owner?.offerReachedTheTeacher()
    }
}

// MARK: - The menu item

/// "Check for Updates…" under "About Plantoir" — drawn only when there is an
/// updater, so a development build has no item that could never work. NOT
/// greyed during a session: a click brings the updater's window forward, or
/// re-shows the held notice while an install is held (`checkForUpdates`).
struct CheckForUpdatesButton: View {

    // MARK: - Stored properties

    var updates: AppUpdates = AppUpdates.shared

    // MARK: - Body

    var body: some View {
        if updates.isRunning {
            Button(UpdateWording.menuItem) {
                updates.checkForUpdates()
            }
            .disabled(!updates.canCheckForUpdates && !updates.isHoldingAnInstall)
        }
    }
}
