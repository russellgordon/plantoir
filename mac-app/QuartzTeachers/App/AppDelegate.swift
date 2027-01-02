import SwiftUI
import AppKit
import UserNotifications

/// The few things that still need an application delegate.
final class AppDelegate: NSObject, NSApplicationDelegate {

    // MARK: - Functions

    /// Takes on the notification centre's questions before launch finishes,
    /// which is where Apple asks for it to be done.
    ///
    /// Behind the test guard: the test host IS Plantoir.app, and the suite
    /// must not touch the real notification centre at all (#212).
    ///
    /// Nor under a state folder (#154): nothing is posted there to be clicked
    /// (`ScheduledPublishNotice.defaultPoster`).
    func applicationWillFinishLaunching(_ notification: Notification) {
        // FIRST, before any window exists: the unit suite's host is kept off
        // every display, out of the Dock and out of the menu bar (#633).
        // Nothing for a teacher, nothing in a UI-tested app, nothing in a
        // release build — see `UnitTestHostWindows`.
        UnitTestHostWindows.installIfThisIsTheUnitTestHost()
        // Before AppKit restores any window, so its word that restoration
        // has finished is heard: restored windows wait for it before they
        // look for their folders by frame (#998, `LaunchRestoration`).
        LaunchRestoration.shared.startListening()
        // Before any window exists, so before AppKit's first frame save: a
        // run a test drives puts AppKit's own preference keys back (#361).
        // HERE and not in `QuartzTeachersApp.init` — see
        // `AppKitBookkeepingGuard.armIfATestIsDrivingThisRun`.
        AppKitBookkeepingGuard.armIfATestIsDrivingThisRun()
        if !RealHome.isRedirected {
            UNUserNotificationCenter.current().delegate = self
        }
    }

    /// A click on a scheduled publish's notification still waiting for the
    /// windows is dropped when the app goes to the background (#306), so it
    /// can never capture a window the teacher opens later.
    func applicationDidResignActive(_ notification: Notification) {
        SectionFromNotification.forgetPendingRequest()
        // The same rule for a folder the File menu asked a new window to
        // open (#457): a window that never appeared must not leave the
        // choice behind for one the teacher opens later.
        WorkspaceModel.folderToOpenInNextNewWindow = nil
        // A key let go while another app is in front is never seen here, so
        // the Preview button must not go on saying Option is held (#504).
        OptionKeyWatcher.shared.appResignedActive()
        // What is being typed in Course Settings is written now (#986).
        SettingsAutosave.finishWhatIsBeingTypedEverywhere()
    }

    /// Which outside assistants are installed is asked again whenever the
    /// teacher comes back to Plantoir — they may have installed one meanwhile
    /// — and never while the menu bar is drawn (#457).
    func applicationDidBecomeActive(_ notification: Notification) {
        OutsideAssistantPresence.shared.refresh()
        OptionKeyWatcher.shared.appBecameActive()
    }

    /// Opens the trail for this launch.
    func applicationDidFinishLaunching(_ notification: Notification) {
        ActivityTrail.noteLaunch()
        // A run that ended by a crash or a Force Quit is offered a report,
        // once the first window is up (#1084); judged off the main actor.
        EndedRunOffer.startAtLaunch()
        // Before the Edit menu can offer anything, the Undo list's recovery
        // runs once over the whole list, off the main
        // actor: every step a process that is gone left in flight is
        // settled (#899 u7-10). Not under the test host.
        // Recovery reads a website an Undo Deploy cut off had set through
        // the real hosts (#1071 D4a's review, MEDIUM 1); never under the
        // test host.
        if !WorkspaceModel.isRunningTests {
            let accountKey: String = AppSettings.cloudflareAccountIDKey
            UndoWebsiteRecovery.useHost { () -> UndoWebsiteHost in
                // Made on recovery's own thread, so the store is named and
                // resolved there, never `PlantoirDefaults.shared` (#1094 P2).
                let defaults: UserDefaults = PlantoirDefaults.defaultsOffTheMainActor(.theApps)
                let accountID: String = defaults.string(forKey: accountKey) ?? ""
                return UndoWebsiteHostOverHTTPS(cloudflareAccountID: accountID)
            }
        }
        UndoLaunchRecovery.startAtLaunch()
        OutsideAssistantPresence.shared.refresh()
        // The Preview button's title follows Option while it is held (#504).
        OptionKeyWatcher.shared.start()
        if !WorkspaceModel.isRunningTests {
            // "It broke after the update" needs to know WHEN the update was
            // (#204) — written by the first launch of a new version, however
            // it got here.
            AppUpdates.noteIfThisIsANewVersion()
            // The updater, and ONLY here (#204): the assistant's server, a
            // scheduled publish and writing the contracts never reach this
            // method, `shouldStart` refuses their flags anyway, and a
            // development build has no feed, so none of them ever checks for
            // or installs anything. See `AppUpdates` for why it is not a
            // stored property of the app.
            if AppUpdates.shouldStart(
                infoDictionary: Bundle.main.infoDictionary ?? [:],
                arguments: CommandLine.arguments,
                isRunningTests: WorkspaceModel.isRunningTests,
                stateDirectory: RealHome.stateDirectory,
                headlessFlags: AppUpdates.headlessFlags
            ) {
                AppUpdates.shared.start()
            }
        }
        // A launch started by a click on a notification may show no window of
        // its own; a click still waiting for one is decided now (#306).
        let launchedByANotification: Bool =
            notification.userInfo?[NSApplication.launchUserNotificationUserInfoKey] != nil
        SectionFromNotification.launchFinished(launchedByANotification: launchedByANotification)
        // Built websites are kept outside the working folder, so a folder the
        // teacher has thrown away leaves its builds behind with nothing left
        // to name them. Once a launch, off the main thread — it is a few
        // directory reads and touches nothing a window is about to show.
        if !WorkspaceModel.isRunningTests {
            Task.detached(priority: .utility) {
                BuildOutputLocation.discardBuildsForMissingWorkingFolders()
                // And the toolchain indexes nobody has used in ninety days
                // (#683): a folder's pass marks its index used as it reads
                // it, so one being opened now is never among them.
                ToolchainFingerprints.pruneIndexes(in: ToolchainFingerprints.indexFolder(), now: Date())
            }
            // Ask the helper programs which versions they are, off the main
            // thread, and only THEN write the trail's helpers line — about a
            // third of a second after the two lines above. Behind this guard
            // so the suite never probes the machine it runs on. The line is
            // written back on the main actor, where every other trail line
            // is written, so two writers never interleave one file.
            Task { @MainActor in
                let measurement: HelperMeasurement = await ProblemReportEnvironment.refreshHelpers().value
                ActivityTrail.noteHelpers(measurement.description)
            }
            // Watch for what a scheduled run leaves behind, so its notice
            // reaches a teacher who is already looking at that section. One
            // watcher for the app: the folder hangs off the home folder, not
            // off a working folder. Behind the same guard as the line above —
            // the suite must never watch the teacher's real Application
            // Support.
            ScheduledPublishWatcher.shared.start()
            // And for a scheduled deploy being set or cancelled anywhere (#836).
            ScheduledDeployJobsWatcher.shared.start()
            // Get the website builder ready in the background, so the first
            // preview is fast (bundle B). It decides for itself whether to run
            // at all — never twice for one version, never offline, never in a
            // headless run — and never blocks the window.
            BuilderWarmUp.shared.startIfItShould(arguments: CommandLine.arguments)
            // An outside assistant's set-up that a quit or a crash cut short
            // (#855): completed if what it needed is there and its maker's,
            // otherwise what it had added is taken away. Reads one small
            // record and does nothing more when no set-up was cut short.
            AssistantSetUpCentre.shared.launchSettleIsPending = true
            Task { @MainActor in
                await AssistantSetUpCentre.shared.settleInterruptedSetUps()
            }
        }
    }

    /// Without this, modern macOS quietly declines to restore state at all.
    nonisolated func applicationSupportsSecureRestorableState(_ app: NSApplication) -> Bool {
        return true
    }

    /// The moment to write down which folders are open: the windows are all
    /// still here. Waiting any later loses the answer — during termination
    /// the windows close one by one, and a list rewritten as they close
    /// shrinks to nothing.
    nonisolated func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        return MainActor.assumeIsolated {
            // A second request while a quit is already going ahead (U4b2-8,
            // U4b2-7 review 2's LOW-b) asks nothing and starts nothing: the
            // first quit's own answer ends the app.
            if let answer = AppDelegate.answerWhileAQuitGoesAhead() {
                return answer
            }
            // Why this quit is happening, read FIRST (#560): the Apple
            // event's quit reason is only there while this request is being
            // handled, so read inside the `.terminateLater` wait below it
            // would be gone and a log out would read as the teacher's quit.
            let closing: QuitConfirmation.ClosingReason = QuitConfirmation.closingReason(
                quitReasonCode: AppDelegate.quitReasonCode(),
                installingAnUpdate: AppUpdates.shared.isQuittingToInstall
            )

            // The question comes FIRST, and nothing is written down before it
            // is answered: a quit the teacher then calls off must leave the
            // app exactly as it was, and `isTerminating` is not a flag that
            // can be taken back.
            let underWay: String? = QuitConfirmation.workUnderWay()
            let reason: QuitConfirmation.Reason = QuitConfirmation.reason(
                forQuitReasonCode: AppDelegate.quitReasonCode()
            )
            if QuitConfirmation.shouldAsk(reason: reason, workUnderWay: underWay),
               let underWay {
                let choice: QuitConfirmation.Choice = AppDelegate.askAbout(underWay)
                ActivityTrail.note(
                    .quitAskedAboutWorkUnderWay,
                    QuitConfirmation.trailLine(workUnderWay: underWay, choice: choice)
                )
                if choice == .keepWorking {
                    return .terminateCancel
                }
            }
            // The quit is going ahead: kept for `applicationWillTerminate`,
            // which writes the line. A quit called off above leaves nothing.
            AppDelegate.closingReason = closing

            // An Account ID typed in Settings and not yet committed is
            // stored now (#899 eve-a), before anything waits: the quit counts
            // as leaving the box, so a scheduled deploy's own run, which
            // reads the store, finds the ID the teacher gave.
            AppDelegate.storeWhatSettingsStillHolds(AppSettings.shared)

            // A copy of a folder's tools still running (#476) is waited
            // for, never cut short: the copy used to hold the main thread,
            // so a quit could not land in the middle of it; off the main
            // actor, ⌘Q right after an update would leave `.toolchain/`
            // half old and half new for a scheduled run or a command-line
            // launcher to build from. Bounded by the copy itself (seconds
            // on this Mac; a minute on a slow one), and the window stays up
            // with its banner saying what is happening.
            //
            // A Rename folder under way (#899 U4b) is waited for the same
            // way, for the same reason: it used to hold the main thread, and
            // off the main actor a quit would leave some sections' folders
            // moved, some pages relinked and the settings naming the old
            // folder. Bounded by the rename itself; its sheet keeps its
            // spinner, and a window closed meanwhile does not end it. Only
            // a rename whose swap has begun is waited for: one still
            // planning has written nothing, and the quit halts it, as
            // Cancel would (U4b2-7).
            //
            // A Go of Get Ready for the Start of the Year whose copy is
            // saved (#912 pm-7) is waited for the same way: killed part way
            // it would leave pages in draft and no undo held. Nothing is
            // asked; its sheet keeps its wheel turning.
            //
            // A whole course being restored (#1257) is waited for the same
            // way: it used to hold the main thread too, and a quit in the
            // middle would leave the course not restored, with nothing said.
            //
            // A share of unit plans is put back first (#992, ruling 191), as
            // the question promised: about ten seconds, its sheet saying so.
            // A log out holds nothing up; the next opening puts it back.
            let waitsForWork: Bool = AppDelegate.quitWaitsAfterHaltingWhatOnlyPlans()
            let putsSharesBack: Bool = PlanShareRunner.aQuitPutsSomethingBack(reason: reason)
            if waitsForWork || putsSharesBack {
                Task { @MainActor in
                    if putsSharesBack {
                        await PlanShareRunner.putBackEveryShareForAQuit()
                    }
                    await AppDelegate.waitForWorkUnderWay()
                    if AppDelegate.finishTerminating() == .terminateNow {
                        NSApp.reply(toApplicationShouldTerminate: true)
                    }
                }
                return .terminateLater
            }
            return AppDelegate.finishTerminating()
        }
    }

    /// The answer to a quit request that arrives while an earlier quit is
    /// already going ahead (U4b2-8): `.terminateLater`, asking nothing,
    /// halting nothing more and waiting for nothing new. Nil when no quit
    /// is going ahead, and the request is answered as every quit is.
    ///
    /// AppKit can ask again during a `.terminateLater` wait: Apple's
    /// documentation of `NSApplication.TerminateReply.terminateLater` says
    /// Cocoa then runs the run loop in `NSModalPanelRunLoopMode` until
    /// `reply(toApplicationShouldTerminate:)`, a mode in which a sheet takes
    /// input, and nowhere says `terminate(_:)` is ignored meanwhile; so a
    /// second ⌘Q, or a log out, may reach the delegate. Asked again, the
    /// work-under-way question could be answered "keep working" and the
    /// request refused with `.terminateCancel` while the first quit, with
    /// `FolderRenameRun.quitIsGoingAhead` set and every Rename disabled,
    /// still replies yes later. `.terminateLater` refuses nothing: the
    /// first quit's reply (or the set-aside update's) ends the process,
    /// whichever request AppKit is waiting on. The latch is set only once
    /// a quit has gone ahead, and nothing clears it, so it is the one
    /// test of "a quit is already going ahead".
    static func answerWhileAQuitGoesAhead() -> NSApplication.TerminateReply? {
        if FolderRenameRun.quitIsGoingAhead {
            return .terminateLater
        }
        return nil
    }

    /// Whether a quit going ahead must first wait (`.terminateLater`) for
    /// work that may never be cut short: a copy of a folder's tools (#476),
    /// a Rename folder (#899 U4b), a Go of Get Ready for the Start of the
    /// Year (#912 pm-7) or the restore of a whole course (#1257). None asks a
    /// question; each finishes.
    static func quitWaitsForWorkUnderWay(
        toolchainCopying: Bool, renamingAFolder: Bool, gettingReadyForTheYear: Bool, restoringACourse: Bool
    ) -> Bool {
        return toolchainCopying || renamingAFolder || gettingReadyForTheYear || restoringACourse
    }

    /// A quit going ahead, before it decides whether to wait (#899
    /// U4b2-7): every Rename folder still only planning is halted, the
    /// same way its sheet's Cancel halts it, so the course is given back
    /// and nothing waits for it; then whether a tools copy or a rename
    /// whose swap has begun must be waited for. No question either way.
    /// One function, so the quit's own decision is what the test runs.
    ///
    /// The quit is going ahead from here: `FolderRenameRun.quitIsGoingAhead`
    /// is set in this same turn, so no rename starts and none begins its
    /// swap while the quit waits (review 1, M1); a swap already begun is
    /// waited for.
    static func quitWaitsAfterHaltingWhatOnlyPlans() -> Bool {
        FolderRenameRun.quitIsGoingAhead = true
        FolderRenameRun.haltEveryRunStillPlanning()
        // What is being typed in Course Settings is written before the app
        // goes (#986); called off above, the quit never comes here.
        SettingsAutosave.finishWhatIsBeingTypedEverywhere()
        let workUnderWay: Bool = quitWaitsForWorkUnderWay(
            toolchainCopying: ToolchainReadiness.shared.anyCopyIsRunning,
            renamingAFolder: CourseActivity.anyFolderRenameSwapIsUnderWay,
            gettingReadyForTheYear: CourseActivity.anyStartOfYearRunIsUnderWay,
            restoringACourse: CourseActivity.anyRestoreHoldsAQuit
        )
        // A sheet's or form's change in hand, waiting for the list (#899
        // u7-11b-3): handed over, it cannot be called back, so it is made
        // before the app goes, as Windows waits for a change in hand.
        return workUnderWay || ButtonWaitsForTheList.anyPressIsWaiting || SettingsAutosave.anyIsWriting
    }

    /// What a quit that answered `.terminateLater` waits for before it
    /// finishes: every tools copy (#476) and every Rename folder whose swap
    /// has begun (#899 U4b, U4b2-7) and every Go of Get Ready for the Start
    /// of the Year whose copy is saved (#912 pm-7) and every restore of a
    /// whole course (#1257) and every write of Course
    /// Settings (#986) to end, each an event,
    /// never a time. One function, so the quit's own
    /// wait is what the test runs (U4b part seven's review, L6).
    static func waitForWorkUnderWay() async {
        await ToolchainReadiness.shared.waitForAllCopies()
        await CourseActivity.waitForEveryFolderRenameSwap()
        await CourseActivity.waitForEveryStartOfYearRun()
        await CourseActivity.waitForEveryRestore()
        await ButtonWaitsForTheList.waitForEveryPress()
        await SettingsAutosave.untilEveryWriteHasEnded()
    }

    /// The trail's last word from this process (#560), written as late as
    /// AppKit allows: reached after `.terminateNow` and after a
    /// `.terminateLater` is answered yes (the set-aside update, a tool copy
    /// waited for). Nothing here enables sudden termination, and the trail
    /// writes synchronously, so the line is on disk before the process
    /// ends. Guarded exactly as the "Plantoir opened" line is — neither
    /// guards it beyond the test redirect of the store — so the two stay
    /// paired: a headless run (the assistant's server, a scheduled publish,
    /// writing the contracts) reaches neither.
    nonisolated func applicationWillTerminate(_ notification: Notification) {
        MainActor.assumeIsolated {
            AppDelegate.noteClosed()
        }
    }

    /// Stores what Settings still holds and has not committed (#899 eve-a):
    /// a Cloudflare Account ID typed or pasted and never committed by Return
    /// or by leaving the box. A quit going ahead counts as leaving the box,
    /// so the ID is ONE step and one trail line, exactly as at Return; the
    /// box stores only at a commit (U4d-7b), and every other choice Settings
    /// shows is stored the moment it changes. True when a change was stored
    /// and noted; false when there was nothing left to store.
    @MainActor
    @discardableResult
    static func storeWhatSettingsStillHolds(_ settings: AppSettings) -> Bool {
        return DeployingSettingsView.commitTheTypedAccountID(in: settings)
    }

    /// Why the quit under way is happening — set by
    /// `applicationShouldTerminate` once the quit is going ahead.
    @MainActor static var closingReason: QuitConfirmation.ClosingReason?

    /// Writes "Plantoir closed — … · pid N". A quit that never passed
    /// through `applicationShouldTerminate` is the teacher's.
    @MainActor
    static func noteClosed() {
        let reason: QuitConfirmation.ClosingReason = closingReason ?? .quitByTheTeacher
        ActivityTrail.note(.appClosed, ActivityTrail.closedLine(reason: reason))
    }

    /// Everything a quit decides once nothing is holding it back: the
    /// update at quit, then letting everything go. Answers `.terminateLater`
    /// only when a set-aside update will reply for itself.
    @MainActor
    private static func finishTerminating() -> NSApplication.TerminateReply {
        // A new version ready to install (#204). The installer installs
        // on ANY quit once it is prepared, and quitting is never refused
        // — so with work still under way the update is SET ASIDE here,
        // and the quit waits only for the installer to be told
        // (`appUpdates.atQuit`). Asked after the question above, whose
        // "keep working" must leave the update exactly as it was.
        let updateAtQuit: UpdateGate.QuitAction = AppUpdates.shared.decideAtQuit()

        // A Coverage tab refresh still waiting for an old preview to stop
        // must start nothing once the quit goes ahead, whether it ends now
        // or waits on a set-aside update (#793, the 793b fix review's LOW 2).
        SectionCoverage.shared.abandonEveryRefresh()
        // And a repair's Preview Again still waiting for its stop (#813).
        PreviewAgainPresses.shared.abandonEvery()
        AppDelegate.letEverythingGo()

        if updateAtQuit == .setAside {
            AppUpdates.shared.setAsideForQuit {
                NSApp.reply(toApplicationShouldTerminate: true)
            }
            return .terminateLater
        }
        return .terminateNow
    }

    /// Everything a quit does once it is going ahead: write down the open
    /// folders, stop this app's previews, hand back its leases, and let the
    /// builders rest.
    @MainActor
    static func letEverythingGo() {
        WorkspaceModel.isTerminating = true
        WorkspaceModel.rememberOpenFolders()

        // Deal with the work this app OWNS before asking anything to
        // rest. A preview left running keeps its container busy, a busy
        // container is left alone by the quit script, and a container of
        // ours that is still up keeps the shared virtual machine up too —
        // so a quit with a preview open would otherwise free nothing at
        // all, which is the ordinary case rather than a corner of one.
        //
        // BOTH halves, in the Stop button's own order: the processes
        // inside the container first, then the launcher on this Mac.
        // Ending only the first would leave a `preview.sh` that the app
        // no longer owns — measured, a child on a pseudo-terminal is
        // reparented rather than killed when its parent goes — and the
        // quit script's host-side check would then see it and refuse to
        // stop anything, for the full length of its wait.
        for lease in PreviewLeases.active {
            PreviewStopper.stopSectionProcessesOnTheWayOut(
                courseCode: lease.courseCode,
                sectionNumber: lease.sectionNumber,
                workspaceURL: URL(fileURLWithPath: lease.folderPath)
            )
        }
        ScriptRunner.stopEveryLivePreview()

        // A deployed folder open in the browser (#850) ends with the app,
        // and says so on the trail. Never asked about: nothing can be lost.
        DeployedFolderShows.shared.stopEverything()

        // An outside assistant being set up (#855) is stopped, not left to
        // run on unseen: the teacher was asked first, and its record stays
        // `installing` for the next launch to settle.
        AssistantSetUpCentre.shared.stopEverySetUp()

        // This app's work leases come down with it (#156) — tidiness
        // rather than safety: a lease whose process has gone is ignored
        // by every reader. A publish left running is not ended here (see
        // `stopEveryLivePreview`), and its lease goes anyway, because
        // the process that holds it is leaving; the quit script below
        // still refuses to rest the machine while its launcher runs.
        WorkLeaseRegistry.releaseEverything()

        // Let every folder's container rest — and if that leaves the
        // shared VM with nothing running at all, let the VM rest too.
        // Sequenced in one script: the emptiness check must come after
        // our own containers have stopped.
        var folders: [String] = []
        for model in WorkspaceModel.windowModels {
            if let path = model.workspaceURL?.path {
                if !folders.contains(path) {
                    folders.append(path)
                }
            }
        }
        FolderContainers.releaseEverythingAtQuit(folderPaths: folders)
    }

    /// The reason macOS gave for this quit, when it gave one.
    ///
    /// A log out, a restart and a shut down all arrive as the same
    /// `applicationShouldTerminate` an ordinary ⌘Q does; the only thing that
    /// tells them apart is the `kAEQuitReason` attribute on the Apple event
    /// being handled at that moment. Without reading it, a confirmation put
    /// up here would hold up the whole Mac logging out.
    @MainActor
    static func quitReasonCode() -> OSType? {
        guard let event = NSAppleEventManager.shared().currentAppleEvent else {
            return nil
        }
        guard let descriptor = event.attributeDescriptor(forKeyword: AEKeyword(kAEQuitReason)) else {
            return nil
        }
        return OSType(descriptor.enumCodeValue)
    }

    /// Puts the question up and waits for an answer.
    ///
    /// Only the presentation lives here. What is under way, whether to ask at
    /// all, and what each answer means are in `QuitConfirmation`, where they
    /// can be tested without a window on screen.
    @MainActor
    static func askAbout(_ workUnderWay: String) -> QuitConfirmation.Choice {
        if WorkspaceModel.isRunningTests {
            return .quitAnyway
        }
        let alert: NSAlert = quitAlert(about: workUnderWay)
        let response: NSApplication.ModalResponse = alert.runModal()
        return QuitConfirmation.choice(
            atButtonIndex: response.rawValue - NSApplication.ModalResponse.alertFirstButtonReturn.rawValue
        )
    }
}

extension AppDelegate {

    /// The quit question itself, built but not shown, so `QuitAlertKeysTests`
    /// can press its keys on a sheet (#987).
    ///
    /// The titles, their meanings AND their keys come from one ordered list,
    /// because `NSAlert` reports a POSITION and nothing else: two
    /// `addButton` calls written out here could be reordered in one line and
    /// would then swap what each answer means, so Cancel would quit. NSAlert
    /// gives its first button Return on its own, so each button's key is set
    /// from the list after it is added: Quit Anyway none, Cancel Escape.
    @MainActor
    static func quitAlert(about workUnderWay: String) -> NSAlert {
        let changesAPassword: Bool = QuitConfirmation.aPasswordIsChanging()
        let alert: NSAlert = NSAlert()
        alert.wearLook(of: changesAPassword ? .quitWhileAPasswordIsChanging : .quitWhileWorkIsUnderWay)
        alert.wearHelp(opening: .quitting)
        alert.messageText = QuitConfirmation.title(about: workUnderWay)
        alert.informativeText = QuitConfirmation.explanation()
        // A row for each thing when several kinds of work are under way
        // (ruling 207). Alerts: "Append a custom view if it's necessary to
        // provide additional information."
        if let rows = QuitConfirmation.rows() {
            let facts: NSHostingView<some View> = NSHostingView(
                rootView: FactsQuestionFacts(rows: rows, identifier: "quitQuestion").frame(width: 420)
            )
            facts.setFrameSize(facts.fittingSize)
            alert.accessoryView = facts
        }
        for button in QuitConfirmation.buttonsInOrder {
            let added: NSButton = alert.addButton(withTitle: button.title)
            added.keyEquivalent = button.keyEquivalent
        }
        return alert
    }
}

// MARK: - Notifications about scheduled publishes

extension AppDelegate: UNUserNotificationCenterDelegate {

    /// Show a scheduled publish's notification even when Plantoir is the app
    /// in front (#212).
    ///
    /// macOS asks the app in front whether to show a notification of its own,
    /// and the default answer is not to. The notification is posted by the
    /// scheduled RUN — a separate Plantoir process — so a teacher working in
    /// Plantoir at half six should still see it arrive. Shown as a banner and
    /// kept in Notification Center; no sound, for the reason the permission
    /// asks for none.
    nonisolated func userNotificationCenter(
        _ center: UNUserNotificationCenter,
        willPresent notification: UNNotification
    ) async -> UNNotificationPresentationOptions {
        return [.banner, .list]
    }

    /// A click on a scheduled publish's notification opens that section
    /// (#306), whether Plantoir was running or the click launched it.
    ///
    /// Thin on purpose: which responses count is decided by
    /// `NotificationClickTarget.requested`, and what the click does by
    /// `SectionFromNotification`, both tested. Returns at once — the window
    /// work happens on the main actor, and may wait there for the launch
    /// windows to decide their folders.
    nonisolated func userNotificationCenter(
        _ center: UNUserNotificationCenter,
        didReceive response: UNNotificationResponse
    ) async {
        let request: NotificationClickTarget.Request = NotificationClickTarget.requested(
            identifier: response.notification.request.identifier,
            isAClick: response.actionIdentifier == UNNotificationDefaultActionIdentifier,
            userInfo: response.notification.request.content.userInfo
        )
        guard case .click(let target) = request else {
            return
        }
        await MainActor.run {
            SectionFromNotification.receive(target)
        }
    }
}
