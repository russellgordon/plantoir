import AppKit
import Foundation
import Observation

/// The app's top-level state: which working folder is active, the courses
/// found inside it, and what is selected in the sidebar.
///
/// The working folder is the one teachers use with the command-line
/// toolchain — it contains `setup.sh`, `preview.sh`, `deploy.sh`, and a
/// `courses/` directory.
@Observable
class WorkspaceModel {

    // MARK: - Stored properties

    /// Where the last-used folder is remembered. Injected so a test can
    /// never write into the real preferences — which is how a test run used
    /// to leave the app pointing at a deleted temporary folder.
    private let defaults: UserDefaults

    /// The key holding the most recently chosen folder.
    static let storedPathKey: String = "workspacePath"

    // Where each working folder's `.toolchain` stands — being copied,
    // ready, failed — is `ToolchainReadiness.shared` (#476), one record per
    // folder; until then it was a process-wide set of "fresh" paths here.

    /// True when the hosted test suite is running. Tests drive the real
    /// window, and must not leave the teacher pointed at a fixture folder
    /// that is deleted when the run ends. Asked of `RealHome`, which keeps
    /// the one definition of "XCTest is in this process" (#264).
    static let isRunningTests: Bool = RealHome.isInsideTestBundle

    /// The models belonging to open windows, in the order they appeared.
    /// Windows register themselves so the in-app tests can drive the real
    /// interface rather than a model nothing is showing.
    static private(set) var windowModels: [WorkspaceModel] = []

    /// The working folder of the window most recently key, so a new window
    /// can open where the teacher just was.
    static var mostRecentKeyFolderPath: String?

    /// A folder the NEXT new window must open on, set just before something
    /// opens one for a reason of its own — the assistant revealing a
    /// section, or a click on a scheduled publish's notification (#306).
    /// Taken by exactly one window; without it, a window opened with none
    /// other on screen would reopen the last working folder, write a reopen
    /// the teacher never saw, and then be moved (#311 review M1).
    static var folderForNextNewWindow: String?

    /// What File ▸ Open Working Folder… or File ▸ Open Recent asked for with
    /// no Plantoir window in front (#457): the NEXT new window opens it, as
    /// the teacher's own choice — the #290 refusal, the "working folder
    /// opened" line and the last-folder memory all apply, exactly as they do
    /// for a folder chosen in a window.
    ///
    /// Kept apart from `folderForNextNewWindow`, which is the app's own
    /// request (the assistant, a notification) and is adopted as a RESTORED
    /// folder, writing nothing. Dropped when the app goes to the background
    /// (`AppDelegate.applicationDidResignActive`), the rule that value has
    /// too: a window the teacher opens an hour later must not be captured by
    /// a stale menu choice whose window never appeared. Only in memory, so
    /// nothing of it survives a relaunch.
    static var folderToOpenInNextNewWindow: PendingOpen?

    /// A folder a new window has been asked to open by the File menu.
    enum PendingOpen: Equatable {
        /// Chosen in the app-level Open panel.
        case chosen(URL)
        /// Chosen from File ▸ Open Recent.
        case recent(RememberedFolder)
    }

    /// Decides the folder a window starts on, once, before its first frame
    /// renders — see `WindowStartRule` for the rule and why. A window that
    /// may yet claim a remembered window waits quietly instead, and settles
    /// when its claim resolves (`WindowRootView.attemptClaim`).
    ///
    /// `models` is the open windows' models — a parameter only so a test can
    /// play a lone window, since the hosted suite's own window is always open.
    func adoptFolderForNewWindow(among models: [WorkspaceModel] = WorkspaceModel.windowModels) {
        guard workspaceURL == nil, !hasSettledItsFolder else {
            return
        }
        // The File menu's own request comes first (#457). After the guard
        // above, so a window being RESTORED — which may still claim a
        // remembered folder — never consumes it: a restored window settles
        // through its claim and never reaches here unsettled with a claim
        // pending, while a brand-new window does.
        if let pending = WorkspaceModel.folderToOpenInNextNewWindow {
            WorkspaceModel.folderToOpenInNextNewWindow = nil
            switch pending {
            case .chosen(let url):
                chooseWorkspace(at: url)
            case .recent(let remembered):
                openRecent(remembered)
            }
            settleItsFolder()
            return
        }
        var otherWindowCount: Int = 0
        var otherOpenFolderPaths: [String] = []
        for existing in models {
            if existing !== self {
                otherWindowCount += 1
                if let path = existing.workspaceURL?.path {
                    otherOpenFolderPaths.append(path)
                }
            }
        }
        let requested: String? = WorkspaceModel.folderForNextNewWindow
        WorkspaceModel.folderForNextNewWindow = nil
        let lastFolder: RememberedFolder? = lastWorkingFolder()
        let start: WindowStartRule.Start = WindowStartRule.start(
            requestedFolder: requested,
            aClaimMayStillArrive: WindowFolderMemory.aClaimMayStillArrive(),
            isDuringLaunch: Date() <= WindowFolderMemory.claimsOpenUntil,
            otherWindowCount: otherWindowCount,
            otherOpenFolderPaths: otherOpenFolderPaths,
            mostRecentKeyPath: WorkspaceModel.mostRecentKeyFolderPath,
            hasLastWorkingFolder: lastFolder != nil
        )
        switch start {
        case .waitForRememberedWindow:
            // A beat of quiet rather than the picker it is about to replace.
            isResolvingRestoredFolder = true
            return
        case .requested(let path), .sameAsOpenWindow(let path):
            // A new window on the folder opens it, as `chooseWorkspace`
            // does (#899 u7-10b's review, MEDIUM 1).
            opensTheFolderAtThisReading = true
            adoptRestoredPath(path)
            opensTheFolderAtThisReading = false
        case .lastWorkingFolder:
            if let lastFolder {
                reopen(lastFolder, occasion: .lastWorkingFolder)
            }
        case .picker:
            break
        }
        settleItsFolder()
    }

    /// What a brand-new window beside open ones should open to: the folder
    /// of the window that was key when the command ran, falling back to any
    /// open window's folder. Nil with no other window's folder — which is
    /// no longer "the picker" on its own: a LONE window reopens the last
    /// working folder (#311), a separate branch of `WindowStartRule.start`.
    static func folderForNewWindow(otherOpenFolderPaths: [String], mostRecentKeyPath: String?) -> String? {
        return WindowStartRule.folderBesideOpenWindows(
            otherOpenFolderPaths: otherOpenFolderPaths,
            mostRecentKeyPath: mostRecentKeyPath
        )
    }

    /// This window's folder is final. Once per window, whichever way it got
    /// there — the one-decision rule (#311 review B1) that keeps a late
    /// backstop from deciding a second time, and #306's hook point.
    func settleItsFolder() {
        if hasSettledItsFolder {
            return
        }
        hasSettledItsFolder = true
        isResolvingRestoredFolder = false
        WindowSettling.windowSettled(self)
    }

    static func registerWindowModel(_ model: WorkspaceModel) {
        for existing in windowModels {
            if existing === model {
                return
            }
        }
        windowModels.append(model)
        watchTheLeasesOfTheOpenFolders()
    }

    /// One lease watcher per working folder a window shows, so Deploy greys
    /// and un-greys while another program holds a course there (#729,
    /// `LeaseWatcher`). Asked whenever a window registers, leaves, or points
    /// at a folder. Never under the unit-test suite, whose windows are built
    /// on pretend folders and must touch no disk this way.
    static func watchTheLeasesOfTheOpenFolders() {
        if isRunningTests {
            return
        }
        var folders: [URL] = []
        for model in windowModels {
            if let folder = model.workspaceURL {
                folders.append(folder)
            }
        }
        LeaseWatchers.shared.follow(folders)
    }

    /// A course's settings file was just written by `writer`: bring every
    /// other open window's copy of that course up to date (issue #265).
    ///
    /// Each window keeps its own copy of every course's settings, and "the
    /// same folder in a second window" is supported, so without this a window
    /// that had not seen a Save went on showing — and could save back — the
    /// settings as they were before it. A copy with unsaved changes keeps
    /// them and takes the file for every setting, and every custom domain,
    /// not changed in it (`rebaseOnTheFile`; #957): left alone, it wrote the
    /// custom domains a rollover had just changed back over the file.
    ///
    /// Returns how many copies were reloaded, for the tests.
    @discardableResult
    static func followWrite(
        of writer: CourseConfiguration,
        at url: URL,
        in models: [WorkspaceModel] = windowModels
    ) -> Int {
        return followTheFile(at: url, except: writer, in: models)
    }

    /// The same, for a write no open copy of the settings made.
    @discardableResult
    static func followTheFile(
        at url: URL,
        except writer: CourseConfiguration? = nil,
        in models: [WorkspaceModel] = windowModels
    ) -> Int {
        let writtenPath: String = FolderIdentity.canonicalPath(url.standardizedFileURL.path)
        var reloadedCount: Int = 0
        for model in models {
            for course in model.courses {
                if course.configuration === writer {
                    continue
                }
                let coursePath: String = FolderIdentity.canonicalPath(course.configFileURL.standardizedFileURL.path)
                if coursePath != writtenPath {
                    continue
                }
                do {
                    if course.configuration.hasUnsavedChanges {
                        try course.configuration.rebaseOnTheFile(url: course.configFileURL)
                        continue
                    }
                    try course.configuration.reloadFromDisk(url: course.configFileURL)
                    reloadedCount += 1
                } catch {
                    // An unreadable file leaves this copy as it was; the next
                    // folder reload reports the problem the usual way.
                }
            }
        }
        return reloadedCount
    }

    /// After Edit ▸ Undo or Redo moved a step (#899 M4, Round 26): every
    /// open window on the step's working folder reads again what a folder
    /// reload reads (sidebar, courses and sections, each course's settings,
    /// and so the page on screen), at once, with nothing to close or click.
    ///
    /// - A course whose settings hold edits nobody saved keeps its own
    ///   object in that window (#265), as `followWrite` leaves such a copy.
    /// - The step's course (`course`, as it is now called) is selected only
    ///   in `chosen`, the window the teacher is in; a selection that names a
    ///   course the step took away names nothing, in every window.
    /// - No window is brought forward ("The frontmost window that people
    ///   view is an app's main window"), and the preview is not rebuilt:
    ///   "Refresh can happen manually" (Russell, Round 26).
    ///
    /// One refresh for every kind of step, so a kind added later is covered.
    static func showTheResult(
        ofStepInFolderAt folderPath: String?,
        course: String?,
        section: Int? = nil,
        chosenIn chosen: WorkspaceModel?,
        in models: [WorkspaceModel] = windowModels
    ) {
        guard let folderPath else {
            return
        }
        for model in models {
            guard let shownPath = model.undoMenuFolderPath else {
                continue
            }
            if !FolderIdentity.isSameFolder(shownPath, folderPath) {
                continue
            }
            model.reloadCourses(keepingUnsavedEdits: true)
            model.undoResultsShown += 1
            var code: String? = nil
            if model === chosen, let course {
                for candidate in model.courses where candidate.code.uppercased() == course.uppercased() {
                    code = candidate.code
                }
            }
            if let code, let section {
                // A deploy's result is its section, whose title shows
                // " — Edited" again after Undo Deploy (#1071 D4a; Apple's
                // "Show the results of an undo or redo").
                model.selection = SidebarSelection.section(code, section)
            } else if let code {
                model.selection = SidebarSelection.course(code)
            } else if !selectionIsListed(model.selection, in: model.courses) {
                // The course is gone: a selection that named it names
                // nothing; one on another course stays.
                model.selection = nil
            }
        }
        // The step may have hidden pages, or shown them again (#1222).
        SectionProblems.shared.noteThePagesChanged()
    }

    /// Whether `selection` names a course or a section of one of `courses`;
    /// any other selection (an archive, a backup) counts as listed.
    static func selectionIsListed(_ selection: SidebarSelection?, in courses: [Course]) -> Bool {
        var code: String? = nil
        switch selection {
        case .course(let selectedCode):
            code = selectedCode
        case .section(let selectedCode, _):
            code = selectedCode
        default:
            return true
        }
        for course in courses where course.code == code {
            return true
        }
        return false
    }

    /// True once the app has begun quitting. Windows closing as part of
    /// the quit must not rewrite the remembered list — that is the list
    /// the next launch restores from.
    static var isTerminating: Bool = false

    /// A window has closed, so it should no longer be remembered as open.
    static func unregisterWindowModel(_ model: WorkspaceModel) {
        if isTerminating {
            return
        }
        var remaining: [WorkspaceModel] = []
        for existing in windowModels {
            if existing !== model {
                remaining.append(existing)
            }
        }
        windowModels = remaining
        rememberOpenFolders()
        // Closing the window is leaving the section it showed (#1089).
        model.noteTheSectionSeen(model.selection)
        if let path = model.workspaceURL?.path {
            releaseFolderIfUnused(path)
        }
        watchTheLeasesOfTheOpenFolders()
    }

    /// True when this model is one a window shows — as against one the
    /// assistant or the MCP server made for its own reading.
    static func isShownInAWindow(_ model: WorkspaceModel) -> Bool {
        for existing in windowModels {
            if existing === model {
                return true
            }
        }
        return false
    }

    /// True while some open window is working in this folder.
    ///
    /// **However either of them is spelled** (GitHub #189). This gates
    /// stopping the folder's workspace, and the workspace is named by
    /// `BuildOutputLocation.folderIdentifier`, which folds case, Unicode form,
    /// links and the firmlink through `FolderIdentity.canonicalPath` — so a
    /// plain `==` here would call the open folder, re-chosen in another
    /// spelling, a DIFFERENT folder and stop the workspace it is using. The
    /// hash and this comparison are the same function on purpose: change
    /// one and you change the other.
    static func folderIsInUse(_ path: String) -> Bool {
        for model in windowModels {
            guard let openPath = model.workspaceURL?.path else {
                continue
            }
            if FolderIdentity.isSameFolder(openPath, path) {
                return true
            }
        }
        return false
    }

    /// Lets a folder's container rest once no window is using the folder.
    static func releaseFolderIfUnused(_ path: String) {
        if folderIsInUse(path) {
            return
        }
        FolderContainers.stopContainer(forFolder: path)
    }

    /// Writes down which folder each open window is in, paired with the
    /// window's frame so a restored window can find its own.
    static func rememberOpenFolders(defaults: UserDefaults = PlantoirDefaults.shared) {
        var entries: [WindowFolderMemory.Entry] = []
        for model in windowModels {
            if let path = model.workspaceURL?.path {
                let frame: String = model.window.map { NSStringFromRect($0.frame) } ?? ""
                entries.append(WindowFolderMemory.Entry(
                    path: path,
                    frame: frame,
                    expandedCourses: model.expandedCourseCodes.sorted(),
                    archivedExpanded: model.isShowingArchived,
                    expandedArchivedGroups: model.expandedArchivedGroups.sorted(),
                    expandedArchivedCourses: model.expandedArchivedCourses.sorted(),
                    backupsExpanded: model.isShowingBackups,
                    referenceExpanded: model.isShowingReferenceCourses,
                    expandedReferenceYears: Array(model.expandedReferenceYears),
                    expandedReferenceGroups: model.expandedReferenceGroups.sorted(),
                    selection: model.selection?.storageValue ?? "",
                    bookmark: model.rememberedBookmark
                ))
            }
        }
        WindowFolderMemory.record(entries, defaults: defaults)
    }

    /// The active working folder, or nil before one has been chosen.
    var workspaceURL: URL? {
        didSet {
            undoMenuFolderPath = UndoMenuFront.canonicalFolderPath(of: workspaceURL)
            // The Edit menu reads the front folder's own list (#899 M2).
            UndoMenuReading.postFrontFolderChanged()
        }
    }

    /// `workspaceURL` as the Edit menu's Undo and Redo compare it with a
    /// step's folder, spelled once each time the folder is set (the review
    /// of u7-10c, LOW 3), so the menu reads no files when it opens.
    @ObservationIgnored private(set) var undoMenuFolderPath: String?

    /// True while this window is still waiting to learn which restored
    /// folder is its own — the brief moment between launch and the claim
    /// resolving. While true, the window shows a quiet holding view
    /// instead of flashing the folder picker it is about to replace.
    var isResolvingRestoredFolder: Bool = false

    /// True once this window's folder is decided (`settleItsFolder`).
    @ObservationIgnored var hasSettledItsFolder: Bool = false

    /// The reading of this window's folder that waits for a recovery the
    /// reading left a settle to (#899 u7-10b), while one is owed; nil when
    /// the last reading waited for none.
    @ObservationIgnored var readingAfterRecovery: Task<Void, Never>? = nil

    /// True while the reading after a recovery runs.
    @ObservationIgnored var isTheReadingAfterRecovery: Bool = false

    /// True when a reading that left its settles to a recovery found a
    /// restore not yet settled in the folder (#899 u7-10c): the folder is
    /// then read again after the recovery whatever it settled.
    @ObservationIgnored var aReadingLeftARestoreToRecovery: Bool = false

    /// True only while choosing the folder points the window at it: the
    /// reading made then is the folder's opening, which settles a step this
    /// Plantoir left part way there (#899 u7-10b).
    @ObservationIgnored var opensTheFolderAtThisReading: Bool = false

    /// A plain bookmark of the folder, made when it was adopted, so the
    /// window list written at quit does not bookmark every window again.
    @ObservationIgnored var rememberedBookmark: Data?

    /// Why the folder this window was about to open is not open — the ONE
    /// slot for it (#311 and #290): a remembered folder that could not be
    /// reopened, or a chosen one the website builder cannot reach. Shown
    /// on the picker, or as an alert when the window keeps a folder.
    var folderNotOpened: FolderNotOpened?

    /// A command stopped because the working folder is away, for the
    /// window's alert (#1068, ruling 225.5: `whenTheFolderIsThere`).
    var commandStoppedByTheFolder: StoppedChange?

    /// The command itself, which Try Again goes on with.
    @ObservationIgnored var commandWaitingForTheFolder: (@MainActor () -> Void)?

    /// Try Again was chosen, and the command has not gone on yet.
    @ObservationIgnored var goesOnWhenTheMessageHasClosed: Bool = false

    /// Asks the disk whether a folder is away. A test hands in its own.
    @ObservationIgnored var lookForTheFolder: (String) -> FolderThatIsAway? = FolderThatIsAway.look(atPath:)

    /// The one alert about the space backups use, waiting for this window
    /// (#1063, `BackupSpaceAlert`).
    var backupSpaceNotice: BackupSpaceNotice?

    /// Which courses' sidebar disclosure triangles are open, and whether
    /// the Archived group is — per window, remembered with the folder so
    /// a restored window shows the same courses unfolded.
    var expandedCourseCodes: Set<String> = []
    var isShowingArchived: Bool = false

    /// Which groups in Archived are folded open, by id (#1002).
    var expandedArchivedGroups: Set<String> = []

    /// Which courses in Archived are folded open, by their archives' file
    /// names (#1002).
    var expandedArchivedCourses: Set<String> = []

    /// The sections of each archived course opened so far, by its archive's
    /// path (`readTheSectionsIfOpen`).
    var archivedSectionsByPath: [String: [Int]] = [:]

    /// The window this model belongs to, once it is on screen. Used only
    /// to read the frame; never retained.
    @ObservationIgnored weak var window: NSWindow?

    /// The problem chosen on this window's Problems tab, while the tab shows:
    /// what Edit ▸ Copy copies (`CopyTheChosenProblem`). Nothing is drawn
    /// from it.
    @ObservationIgnored var chosenProblem: ChosenProblem?

    /// How many times an Edit ▸ Undo or Redo has shown its result in this
    /// window (#899 M4, Round 26): a page that reads files of its own, the
    /// Planning tab, reads them again when it moves.
    var undoResultsShown: Int = 0

    /// True while the New Course wizard sheet should be shown.
    var isShowingNewCourseWizard: Bool = false

    /// True when the wizard was opened from New Reference Course… on the
    /// Reference Courses heading (#572), so it opens with "Keep this course
    /// for reference" already on. Put back to false when the sheet closes.
    var newCourseWizardIsForReference: Bool = false

    /// True while a freshly chosen folder is being set up.
    ///
    /// Setting up a folder mirrors the whole build recipe into it, and that
    /// is 12,091 files and 65 MB — 2.4 seconds of pure copying on a fast
    /// NVMe, and far longer on an older disk, a USB drive or a folder the
    /// system is syncing. Done on the main thread it is a beachball with
    /// nothing on screen to explain it, which reads as a hang rather than
    /// as work. The button watches this to say so instead.
    var isInitializingWorkspace: Bool = false

    /// The courses discovered inside `<workspace>/courses/`.
    var courses: [Course] = []

    /// The offer to deploy a section after a live Undo left its website
    /// showing what was undone (#899 U6a), while its alert is up.
    var deployOfferAfterAnUndo: UndoDeployOffer.Offer?

    /// Stands in for the section's own Deploy when the offer's Deploy is
    /// pressed (#899 U6a): a test puts a recorder here, so nothing in a test
    /// deploys. Nil: the section window's own Deploy is pressed.
    @ObservationIgnored
    var pressTheSectionsDeployForTheOffer: (@MainActor (_ courseCode: String, _ section: Int) -> Void)? = nil

    /// Writes the offer's trail line (#899 U6a). A test puts a recorder here.
    @ObservationIgnored
    var noteTheDeployOffer: @MainActor (_ course: String, _ section: Int, _ line: String) -> Void = { course, section, line in
        ActivityTrail.note(.undoOfferedToDeploy, line, course: course, section: section)
    }

    /// Courses and sections the teacher has removed, newest first.
    var archivedItems: [ArchivedItem] = []

    /// The course Remove Course asks about, open in Obsidian; nothing else
    /// about a removal is asked (#1002).
    var removalRequest: RemovalRequest?

    /// The bands saying which removals turned off a deploy set for later,
    /// oldest first. Each stays until the teacher dismisses it.
    var turnedOffDeployBanners: [TurnedOffDeployBanner] = []

    /// The archive, or the group's archives, a drive with no Trash asks
    /// about (#899 U5c, #1002).
    var archiveDeleteForGoodRequest: ArchivesToDeleteForGood?

    /// Why a restore could not go ahead, shown as an alert.
    var restoreProblem: String?

    /// Saved copies of whole courses, newest first.
    var backupItems: [BackupItem] = []

    /// Whether the sidebar's Backups group is open.
    var isShowingBackups: Bool = false

    /// The reference course whose "Set School Year…" sheet should open, by
    /// folder name, or nil for none.
    ///
    /// On the MODEL rather than on the sidebar's own `@State` because two
    /// places ask for it — the course's context menu and the read-only
    /// summary in the detail pane — and the sheet itself is presented once,
    /// by the sidebar, which owns every sheet in this window.
    var schoolYearRequestCode: String?

    /// The calm note about a reference course's locked pages, waiting to be
    /// shown before Obsidian opens — asked for by ANY route (the section
    /// window's toolbar, a row's menu, Course ▸ / Section ▸ Open in Obsidian)
    /// through `openInObsidian(course:sectionNumber:)`, and presented by the
    /// main window rather than the sidebar, so it shows with the sidebar
    /// collapsed (#457, the HIG sweep).
    var lockedPagesNoteRequest: LockedPagesNoteRequest?

    /// Obsidian's add-ons question (#495), waiting to be shown before
    /// Obsidian opens — asked for by `openInObsidian(course:sectionNumber:)`
    /// and presented by the main window, like the note above.
    var obsidianAddOnsOfferRequest: ObsidianAddOnsRequest?

    /// "Reopen Obsidian to show diagrams and graphs?" (#495), the same way.
    var obsidianReopenRequest: ObsidianAddOnsRequest?

    /// "Close Obsidian to open {course}?" (#995), the same way: asked before
    /// Plantoir closes a running Obsidian to add a course it has never seen.
    var obsidianClosingRequest: ObsidianClosingRequest?

    /// "Waiting for Obsidian to close" (#1008), while it is up: the course
    /// that opens as soon as Obsidian has gone.
    var obsidianWaitingRequest: ObsidianClosingRequest?

    /// "Could not open {course} in Obsidian" (#1008), waiting to be shown.
    var obsidianNotAddedRequest: ObsidianNotAddedRequest?

    /// The wait the sheet above belongs to.
    @ObservationIgnored var obsidianWait: ObsidianWait?

    /// Adding a course to the list of an Obsidian that is not running, while
    /// it is being tried again (#1008), and what came of it.
    @ObservationIgnored var obsidianAddingWork: Task<ObsidianHandOver, Never>?

    /// What Open in Obsidian asks of Obsidian and the disk (#495) —
    /// replaced only by a test, so the route can be driven without reaching
    /// the teacher's Obsidian.
    @ObservationIgnored var obsidianOpening: ObsidianOpening = ObsidianOpening()

    /// The most recent scan-and-decide Open in Obsidian or a finished preview
    /// started (#495) — awaited by a test, never by the app.
    @ObservationIgnored var obsidianAddOnsWork: Task<Void, Never>?

    /// Whether the "Reference Courses" group is folded open. Remembered with
    /// the folder, exactly as Archived and Backups are.
    var isShowingReferenceCourses: Bool = false

    /// Which school-year sub-groups are folded open, by starting year, with
    /// the no-year group as `0` (`ReferenceShelfGroup.otherIdentifier`).
    /// Remembered the same way. Kept as it was before teacher-made groups
    /// (#572, third piece), so nobody's fold state moves on upgrade.
    var expandedReferenceYears: Set<Int> = []

    /// Which groups the teacher MADE are folded open, by their id in the
    /// shelf's arrangement. Remembered beside the years.
    var expandedReferenceGroups: Set<String> = []

    /// The shelf's arrangement as this window last read it: the groups the
    /// teacher made, where they put courses, and what the no-year group is
    /// called (#572, third piece). Read with the courses, and again after
    /// every change any window makes (`ReferenceShelfStore.didChange`).
    /// A click decides against the file as it is then, never against this.
    var referenceShelf: ReferenceShelf.Reading = .absent

    /// A group the teacher asked to rename, waiting for the sheet: a made
    /// group or the no-year group. Nil when no sheet is up.
    var renameGroupRequest: ReferenceShelfGroup?

    /// True while the New Group sheet is up. `newGroupThenMove` is the
    /// course to move into it once it is made, when New Group… was chosen
    /// from inside a course's Move to Group submenu.
    var isMakingAReferenceGroup: Bool = false
    var newGroupThenMove: String?

    /// The ids of the groups whose removal is under way.
    var referenceGroupsBeingRemoved: Set<String> = []

    /// The vaults open in Obsidian when Plantoir last came to the front, for
    /// greying Remove Group (`ReferenceGroupObsidianHold`).
    var vaultsLastSeenOpen: [String] = []

    /// A group change that did not happen, for the alert: its title and the
    /// sentence.
    var referenceGroupProblem: ReferenceGroupProblem?

    /// The backup a restore confirmation is being shown for, if any.
    ///
    /// Setting it works out, once, which section the alert offers to put
    /// back on its own (#897 C), so the alert never reads a zip while it is
    /// drawn (the implementation review, MINOR 6).
    var backupRestoreRequest: BackupItem? {
        didSet {
            if let request = backupRestoreRequest {
                let offeredSection: Int? = oneSectionRestoreOffer(for: request)
                backupRestoreOfferedSection = offeredSection
                backupRestoreQuestion = backupRestoreQuestion(for: request, offering: offeredSection)
            } else {
                backupRestoreOfferedSection = nil
                backupRestoreQuestion = nil
            }
        }
    }

    /// The section the restore confirmation offers to put back on its own,
    /// or nil for the whole-course question. Set with `backupRestoreRequest`.
    private(set) var backupRestoreOfferedSection: Int?

    /// The question the sheet asks about `backupRestoreRequest`, set with it.
    private(set) var backupRestoreQuestion: BackupRestoreQuestion?

    /// What each backup zip holds that Restore from Backup… needs to offer
    /// one section (#897 C), by the zip's path. Read once per backup, off
    /// observation: the alert asks while it is drawn.
    @ObservationIgnored private var backupFactsByPath: [String: OneSectionRestore.BackupFacts] = [:]

    /// The backup on a drive with no Trash that the teacher is being asked
    /// about deleting for good (#899 U5b, round 6 Q2); nil otherwise.
    var backupDeleteForGoodRequest: BackupItem?

    /// The staging folders of another computer's unfinished restores this
    /// window has already told the teacher about (#909, the implementation
    /// review's I2), so each is said once per opening and not at every
    /// reading of the folder.
    @ObservationIgnored private var restoresElsewhereAlreadyTold: Set<String> = []

    /// Why a backup action could not go ahead, shown as an alert. Any
    /// change to it, closing the alert included, lets go of the set-aside
    /// folders carried with it, so Show in Finder never outlives the
    /// sentence that named them; the settle sets them again after it.
    var backupProblem: String? {
        didSet {
            setAsideFoldersShown = []
            offersCheckAgain = false
            checksAgainWhenTheAlertCloses = false
        }
    }

    /// The kept folders the backup alert's set-aside sentences name, shown
    /// by its Show in Finder (#873 R3m, Russell's rulings 3 and 8 of
    /// 2026-12-07); empty when the alert says no such sentence. Set with
    /// `backupProblem` at the next reading, cleared with it.
    var setAsideFoldersShown: [URL] = []

    /// Whether the backup alert offers Check Again beside OK (#873 R10m,
    /// Russell's ruling 10 of 2026-12-07): only while it holds the sentence
    /// about another computer's unfinished restore. Set with
    /// `backupProblem` at the reading that says it, cleared with it. The
    /// view reads this.
    var offersCheckAgain: Bool = false

    /// Check Again was pressed: the alert's closing looks again. Set by the
    /// button's action, which runs before the closing, and read by the
    /// closing (`closeBackupProblem`), so what the look says is written
    /// after the closing has cleared the alert, never cleared by it.
    @ObservationIgnored private var checksAgainWhenTheAlertCloses: Bool = false

    /// That alert's title, naming the act that failed — "Could not back up
    /// ICS3U", "Could not delete the backup" — set beside every
    /// `backupProblem` (#457, the HIG sweep: it said "Could not do that",
    /// a sentence met on a bad day that names nothing). `BackupProblemTitle`.
    var backupProblemTitle: String = BackupProblemTitle.generic

    /// The Restore whose course still holds what an earlier restore left and
    /// Plantoir could not tidy up (#1163), shown as a sheet with Done and Try
    /// Again; nil when there is none.
    var restoreNotTidied: RestoreNotTidied?

    /// The Restore that sheet's Try Again presses again.
    enum RestoreNotTidied: Equatable {
        case backup(BackupItem)
        case archived(ArchivedItem)

        // MARK: - Computed properties

        var courseCode: String {
            switch self {
            case .backup(let item):
                return item.courseCode
            case .archived(let item):
                return item.courseCode
            }
        }
    }

    /// The dialog after a restore from Backups that could not find some
    /// pictures (#785 pm-3), or nil when it is not shown. OK clears it.
    var picturesMissingAfterARestore: PicturesMissingReport? = nil

    /// The course whose code is being edited IN PLACE in the sidebar, or
    /// nil when nothing is being renamed.
    ///
    /// It lives on the window's model rather than in the sidebar's own state
    /// because two things start a rename — Course ▸ Rename (the Edit menu
    /// until #457) and the Return key — and a menu command can only reach
    /// the focused window's model.
    var renamingCourseCode: String?

    /// Why a rename could not go ahead, shown as an alert.
    var renameProblem: CourseRenamer.CouldNotRename?

    /// The courses in this folder another program's Claude, Codex or GitHub Copilot session is
    /// holding right now (#458), upper-cased — the snapshot the sidebar's
    /// menus are drawn from, because another process's lease file changes
    /// nothing this window observes. Refreshed when the folder is shown, when
    /// Plantoir becomes the active app (a session is opened and closed in
    /// Terminal, so coming back is the moment it matters) and at every click
    /// that acts on it (`refreshCoursesRevisedElsewhere`). Click-time checks
    /// read the disk themselves; this is only what a menu shows.
    var coursesRevisedElsewhere: Set<String> = []

    /// Who is revising each course in `coursesRevisedElsewhere`, as the busy
    /// sentences' slot says it (#783: "GitHub Copilot", or all three when the
    /// hold names none), upper-cased course code to words, refreshed with it.
    var assistantsRevisingElsewhere: [String: String] = [:]

    /// A rename waiting on the teacher's answer about Obsidian, because
    /// this course's vault is open in it right now.
    var obsidianRenameRequest: CourseRenamer.ObsidianRequest?

    /// Which vaults Obsidian has open, asked by a rename. A test gives its
    /// own answer, so it never depends on the teacher's Obsidian.
    @ObservationIgnored
    var lookForOpenVaults: () -> [String] = { () -> [String] in FolderActions.openVaultPathsNow }

    /// What a rename that SUCCEEDED has to tell the teacher about — turning
    /// off a scheduled publish, so far. Nil in the ordinary case, which gets
    /// no interruption.
    var renameNotice: CourseRenamer.Notice?

    /// The current sidebar selection.
    var selection: SidebarSelection? {
        didSet {
            // A function asked for from a section row's context menu belongs
            // to that row: once the selection has left it, the request is
            // DROPPED, never run the next time the section is shown (#457
            // batch B's review, note 7).
            dropAVerbRequestForAnotherRow()
            // Going to a section, and leaving one, are when its finished
            // deploy stops being news (#1089).
            if oldValue != selection {
                noteTheSectionSeen(oldValue)
                noteTheSectionSeen(selection)
            }
            // The third of the rulings' re-assertion points: SELECTING a
            // reference course. The other two are the folder being read and
            // the teacher previewing it or opening it in Obsidian.
            //
            // Cheap and quiet: a stat per file (~23 ms on a 1,220-file
            // course, measured) and nothing written anywhere unless it
            // actually had to lock something. Skipped entirely when the
            // selection did not change, because a sidebar redraw sets this
            // more often than a teacher clicks.
            guard oldValue != selection, let course = selectedCourse,
                  course.isKeptForReference else {
                return
            }
            ReferenceLock.ensureLockedInBackground(course)
        }
    }

    /// The section a course's page opens on, asked for by the custom domain
    /// banner (ruling 209.4), until that page takes it.
    @ObservationIgnored private var sectionToOpenOn: (courseCode: String, section: Int)?

    /// True while the folder-picker sheet should be shown.
    var isChoosingWorkspace: Bool = false

    /// True while a sheet or alert is attached to this window (#457). Kept
    /// here, set from AppKit's own sheet notifications in `WindowRootView`,
    /// so the menu bar re-renders and greys every verb while one is up —
    /// a menu key equivalent fires behind a sheet otherwise (measured: a
    /// real ⇧⌘D ran Deploy behind one). `MenuRoute` asks the window again
    /// at the click, which is the guard that counts.
    var sheetIsUp: Bool = false

    /// A command asked for from the Section and Classes menus
    /// (`askTheSelectedSection`, #523), or from a section row's
    /// context menu (#457 batch B) — Publish Pages…, Hide Pages…, Publish
    /// Class for a Date… and Add Class…, which took Add Next Class's place
    /// in #897 (ruled by Russell on 2026-11-13). The row is
    /// selected first, so the
    /// section window that answers it is the one for that section: it takes
    /// the request only when it names its own course and section
    /// (`SectionDetailView.takeAVerbRequestIfItIsMine`).
    var sectionVerbRequest: SectionVerbRequest?

    /// A command of the Course or Section menu for this window's sidebar to
    /// run (`askTheSidebar`, #523).
    var sidebarCommandRequest: SidebarCommandRequest?

    /// The sections whose scheduled deploy is being removed now (#1284).
    var scheduledDeploysBeingRemoved: Set<SidebarSelection> = []

    /// This window's runner for the Section menu's functions, made the first
    /// time one is used (`sectionVerbs()`), so its undo list is the window's.
    private(set) var sectionVerbsIfMade: SectionVerbs?

    /// A test's own Open Recent list, made on first use.
    @ObservationIgnored var ownRecentFolders: RecentWorkingFolders?

    /// True while the teacher is choosing the OLD folder to import courses
    /// for reference out of. Set by the File menu; the chooser and the sheet
    /// that follows it live on the sidebar, beside "Keep a Copy for
    /// Reference…", because the two are the same act from different sources.
    var isChoosingFolderToImportFrom: Bool = false

    /// The folder they chose, once they have chosen one. Nil closes the
    /// import sheet.
    var referenceImportRequest: ReferenceImportRequest?

    /// Text typed into the sidebar's filter field.
    var filterText: String = ""

    /// A human-readable problem with the current folder, if any.
    var workspaceProblem: String?

    /// True when the chosen folder is empty and can be set up as a fresh
    /// working folder by copying the launcher scripts in.
    var workspaceCanBeInitialized: Bool = false

    /// True when the chosen folder is neither a working folder nor empty.
    /// The picker stays up (its guidance already covers what to choose)
    /// without displaying an error — this state is not the teacher's
    /// fault, just an unfinished choice.
    var workspaceIsUnrecognized: Bool = false

    /// The cloud service keeping this working folder in sync, when one is
    /// — see `CloudSyncedFolder` for what that costs and why it is allowed.
    /// Nil for an ordinary folder.
    var syncedFolder: CloudSyncedFolder?

    /// True while the picker waits for the teacher to decide about a synced
    /// folder they have just CHOSEN: use it anyway, or pick a different one.
    /// The moment they can still change their mind for free, so it is a
    /// choice here and only a notice later.
    var needsCloudSyncDecision: Bool = false

    /// True while the window shows the quiet, dismissable notice about a
    /// synced folder it RESTORED rather than one the teacher just chose — a
    /// folder that was moved into iCloud after it was set up, or set up
    /// before Plantoir could tell. Never a dialog: a folder that opens on
    /// every launch must not nag on every launch.
    var isShowingCloudSyncNotice: Bool = false

    /// The preferences key holding the folders whose sync note the teacher
    /// has already seen and gone past. Per folder, not per app: a second
    /// synced folder deserves its own note.
    static let acknowledgedSyncedFoldersKey: String = "acknowledgedSyncedFolders"

    /// How a folder is recognised as synced. Replaceable so a test can make
    /// a temporary folder read as synced without putting one in iCloud.
    static var syncDetector: (URL) -> CloudSyncedFolder? = { folderURL in
        return CloudSyncDetector.syncedFolder(at: folderURL)
    }

    /// Set by the test harness (UITEST_WORKSPACE) to bypass persistence.
    private let isUnderUITest: Bool

    // MARK: - Computed properties

    /// Whether the backup alert shows Show in Finder beside OK (#873 R3m,
    /// rulings 3 and 8): only when it tells of files a restore set aside,
    /// and so carries the folders that sentence names. The view reads this.
    var showsSetAsideFolderButton: Bool {
        return !setAsideFoldersShown.isEmpty
    }

    var coursesDirectoryURL: URL? {
        if let workspaceURL {
            return workspaceURL.appendingPathComponent("courses")
        }
        return nil
    }

    /// The courses the sidebar should show, honouring the filter field.
    /// Matching is case-insensitive across the code and the course name.
    var filteredCourses: [Course] {
        let query: String = filterText.trimmingCharacters(in: .whitespaces)
        if query.isEmpty {
            return courses
        }
        var result: [Course] = []
        for course in courses {
            let codeMatches: Bool = course.code.localizedCaseInsensitiveContains(query)
            let nameMatches: Bool = course.configuration.shownCourseName.localizedCaseInsensitiveContains(query)
            // A second reference copy is read as "ICS3U 2" while its folder
            // is "ICS3U-2025-2" (#1002): what a teacher reads is found.
            let shownCodeMatches: Bool = course.displayCode.localizedCaseInsensitiveContains(query)
            if codeMatches || shownCodeMatches || nameMatches {
                result.append(course)
            }
        }
        return result
    }

    /// The courses a teacher is TEACHING — everything the sidebar's own
    /// "Courses & Clubs" group has always shown.
    ///
    /// **Downstream of `filteredCourses`**, deliberately: the filter's own
    /// contract cases are written against that property, and putting the
    /// split in front of it would make them mean something else.
    var teachingCourses: [Course] {
        var result: [Course] = []
        for course in filteredCourses where !course.isKeptForReference {
            result.append(course)
        }
        return result
    }

    /// The courses kept for reference, in their own group.
    var referenceCourses: [Course] {
        var result: [Course] = []
        for course in filteredCourses where course.isKeptForReference {
            result.append(course)
        }
        return result
    }

    /// The reference courses as the shelf rule and the arrangement see them:
    /// EVERY one, never only those the filter field shows.
    func referenceShelfEntries(on day: CalendarDay = CalendarDay.today()) -> [ReferenceShelf.Entry] {
        var result: [ReferenceShelf.Entry] = []
        for course in courses where course.isKeptForReference {
            result.append(ReferenceShelf.Entry(
                folderName: course.code, displayCode: course.displayCode, schoolYear: course.schoolYear(on: day)
            ))
        }
        return result
    }

    /// The groups the sidebar draws (#572, third piece): year groups newest
    /// first, the teacher's own groups A to Z, the no-year group last — and
    /// a year group with nothing in it is not drawn at all.
    ///
    /// An empty "2023–24" is a row that teaches a teacher to stop reading the
    /// sidebar, so year groups are built from the courses that are there
    /// rather than from the years that could be. A group the teacher made is
    /// drawn even when empty, except while the filter field narrows the
    /// list. With no arrangement this is exactly the shelf before groups.
    ///
    /// Takes the day rather than reading the clock, like everything else that
    /// touches a school year: which years are OFFERED grows with time, and a
    /// stored year outside the offered range reads as the no-year group.
    func referenceShelfGroups(on day: CalendarDay = CalendarDay.today()) -> [ReferenceShelfGroup] {
        var entries: [ReferenceShelf.Entry] = []
        var byFolder: [String: Course] = [:]
        for course in referenceCourses {
            entries.append(ReferenceShelf.Entry(
                folderName: course.code, displayCode: course.displayCode, schoolYear: course.schoolYear(on: day)
            ))
            byFolder[course.code] = course
        }
        let isFiltering: Bool = !filterText.trimmingCharacters(in: .whitespaces).isEmpty
        let groups: [ReferenceShelf.Group] = ReferenceShelf.groups(
            of: entries, arrangement: referenceShelf.arrangement, drawsEmptyMadeGroups: !isFiltering
        )
        var result: [ReferenceShelfGroup] = []
        for group in groups {
            var inIt: [Course] = []
            for folderName in group.folderNames {
                if let course = byFolder[folderName] {
                    inIt.append(course)
                }
            }
            result.append(ReferenceShelfGroup(group: group, courses: inIt))
        }
        return result
    }

    /// Where a reference course sits on the shelf now.
    func referenceShelfPlace(of course: Course, on day: CalendarDay = CalendarDay.today()) -> ReferenceShelf.Place {
        return ReferenceShelf.place(
            ofFolder: course.code, schoolYear: course.schoolYear(on: day), in: referenceShelf.arrangement
        )
    }

    /// The name of the made group a course was put in, or nil when it sits
    /// where its school year puts it — for the read-only summary.
    func madeGroupName(of course: Course, on day: CalendarDay = CalendarDay.today()) -> String? {
        if case .made(let id) = referenceShelfPlace(of: course, on: day) {
            return referenceShelf.arrangement.group(withID: id)?.name
        }
        return nil
    }

    /// Reads the shelf's arrangement again, after a change in any window.
    func refreshReferenceShelf() {
        guard let coursesDirectoryURL else {
            referenceShelf = .absent
            return
        }
        referenceShelf = ReferenceShelfStore.read(inCoursesDirectory: coursesDirectoryURL)
    }

    /// Opens the groups a reference course sits in, so one that has just
    /// arrived is on screen rather than filed away behind two closed
    /// triangles.
    ///
    /// Both levels, because there are two: the "Reference Courses" group and
    /// the group inside it. A course that lands in a shut group reads as a
    /// course that did not land at all.
    func revealReferenceCourse(folderName: String, on day: CalendarDay = CalendarDay.today()) {
        refreshReferenceShelf()
        for course in courses where course.code == folderName {
            guard course.isKeptForReference else {
                continue
            }
            isShowingReferenceCourses = true
            openReferenceGroup(referenceShelfPlace(of: course, on: day))
            WorkspaceModel.rememberOpenFolders()
        }
    }

    /// Reads the courses again and takes the sidebar to one New Course has
    /// just made (#1165, ruling 211.13; `contracts/course-management.json` →
    /// `afterCreateCourse`): the course opened and its first section selected,
    /// which is Section 1 when it has one. A course kept for reference opens
    /// the groups it sits in and is itself selected (#572).
    func showNewCourse(code: String) {
        reloadCourses()
        for course in courses where course.code == code {
            if course.isKeptForReference {
                revealReferenceCourse(folderName: code)
                selection = SidebarSelection.course(code)
                return
            }
            // Sorted, so the first is the lowest number.
            guard let firstSection = course.sectionNumbers.first else {
                selection = SidebarSelection.course(code)
                return
            }
            // Opened first: a selected row inside a shut course is a row
            // nobody can see.
            expandedCourseCodes.insert(code)
            selection = SidebarSelection.section(code, firstSection)
            return
        }
    }

    /// Folds one group open.
    func openReferenceGroup(_ place: ReferenceShelf.Place) {
        switch place {
        case .year(let year):
            expandedReferenceYears.insert(year)
        case .noYear:
            expandedReferenceYears.insert(ReferenceShelfGroup.otherIdentifier)
        case .made(let id):
            expandedReferenceGroups.insert(id)
        }
    }

    /// What is already on the shelf, for the uniqueness rule.
    func shelvedReferenceCourses(on day: CalendarDay = CalendarDay.today()) -> [ReferenceCourseRule.Shelved] {
        // Asked of EVERY course, not of `referenceCourses`, which is behind
        // the filter field: a code is taken whether or not the teacher
        // happens to be filtering the sidebar right now.
        //
        // Each course's made group is read from the arrangement on disk NOW
        // (#572, third piece): the rule is asked at a click, and another
        // window may have moved a course since this one drew its shelf.
        var arrangement: ReferenceShelf.Arrangement = referenceShelf.arrangement
        if let coursesDirectoryURL {
            arrangement = ReferenceShelfStore.read(inCoursesDirectory: coursesDirectoryURL).arrangement
        }
        return ReferenceShelfStore.shelved(referenceShelfEntries(on: day), in: arrangement)
    }

    /// Opens Course Settings with this section chosen: the custom domain
    /// banner's button (ruling 209.4).
    func openCourseSettings(courseCode: String, section: Int) {
        sectionToOpenOn = (courseCode: courseCode, section: section)
        selection = SidebarSelection.course(courseCode)
    }

    /// The section the course's page now appearing was asked to open on, once.
    func takeTheSectionToOpenOn(courseCode: String) -> Int? {
        let asked: (courseCode: String, section: Int)? = sectionToOpenOn
        sectionToOpenOn = nil
        guard let asked, asked.courseCode == courseCode else {
            return nil
        }
        return asked.section
    }

    /// The course object matching the sidebar selection, if any.
    var selectedCourse: Course? {
        var selectedCode: String?
        switch selection {
        case .course(let code):
            selectedCode = code
        case .section(let code, _):
            selectedCode = code
        case .archived:
            // An archived item belongs to no live course.
            selectedCode = nil
        case .backup:
            // A backup is a copy, not the live course itself.
            selectedCode = nil
        case .allBackups:
            selectedCode = nil
        case .referenceGroup:
            // The group itself is selected, not a course in it (ruling 210).
            selectedCode = nil
        case .archivedGroup, .archivedSection:
            selectedCode = nil
        case nil:
            selectedCode = nil
        }
        guard let selectedCode else {
            return nil
        }
        for course in courses {
            if course.code == selectedCode {
                return course
            }
        }
        return nil
    }

    /// True while the window shows the folder picker rather than courses —
    /// the one definition, used by `MainWindowView` to choose the screen and
    /// by the refusal of a chosen folder to choose between saying so on the
    /// picker and saying so in an alert (#290 review M1).
    var isShowingPicker: Bool {
        return workspaceURL == nil || workspaceProblem != nil || workspaceCanBeInitialized || workspaceIsUnrecognized || needsCloudSyncDecision
    }

    // MARK: - Initializer

    init(defaults: UserDefaults = PlantoirDefaults.shared) {
        self.defaults = defaults
        // A UI test can point the app at a fixture folder via the
        // environment, which also keeps test runs out of the preferences.
        let environment: [String: String] = ProcessInfo.processInfo.environment
        if RealHome.isUnderUITest, let fixturePath = environment["UITEST_WORKSPACE"] {
            self.isUnderUITest = true
            self.workspaceURL = URL(fileURLWithPath: fixturePath)
        } else {
            self.isUnderUITest = false
            WorkspaceModel.migratePreferencesFromOldName(into: defaults)
            // No folder is adopted here: the window-group closure runs on
            // every render, so the folder is decided in the window's
            // onAppear (`adoptFolderForNewWindow`). A RESTORED window's
            // folder arrives through the window claims; a window beside
            // others inherits the key window's; a window on its own reopens
            // the last working folder (#311 — row 84's "a lone new window
            // starts with the picker" was reversed after the #204 rehearsal,
            // where every launch in a fresh account met the picker).
        }
        reloadCourses()
    }

    /// Whether this model may record the folder for next time.
    ///
    /// A test may exercise remembering with a store of its own, but nothing
    /// under test may write the REAL preference — that is how a test run
    /// used to leave the app pointing at a deleted fixture folder.
    var canRememberChoice: Bool {
        if isUnderUITest {
            return false
        }
        if WorkspaceModel.isRunningTests && defaults === PlantoirDefaults.shared {
            return false
        }
        return true
    }

    /// Brings settings across from the app's earlier bundle identifier
    /// (ca.russellgordon.QuartzTeachers), once, so renaming the app does
    /// not cost anyone their working folder or remembered windows.
    ///
    /// Never under a state folder (#154): a run keeping its state in a
    /// folder of its own must start from that folder, not import the
    /// teacher's old preferences into it.
    static func migratePreferencesFromOldName(into defaults: UserDefaults) {
        let intoTheSharedStore: Bool = defaults === PlantoirDefaults.shared
        if !mayMigratePreferences(
            isRunningTests: isRunningTests,
            stateDirectory: RealHome.stateDirectory,
            intoTheSharedStore: intoTheSharedStore
        ) {
            return
        }
        if defaults.string(forKey: storedPathKey) != nil {
            return
        }
        guard let old = UserDefaults(suiteName: "ca.russellgordon.QuartzTeachers") else {
            return
        }
        if let path = old.string(forKey: storedPathKey) {
            defaults.set(path, forKey: storedPathKey)
        }
        if let folders = old.array(forKey: WindowFolderMemory.storageKey) {
            defaults.set(folders, forKey: WindowFolderMemory.storageKey)
        }
    }

    /// Whether the old-name migration may run — the rule above, as a pure
    /// function: only in the app proper, only into its own store, and never
    /// under a state folder.
    nonisolated static func mayMigratePreferences(isRunningTests: Bool, stateDirectory: URL?, intoTheSharedStore: Bool) -> Bool {
        if isRunningTests {
            return false
        }
        if stateDirectory != nil {
            return false
        }
        return intoTheSharedStore
    }

    /// True when a folder is actually there to be worked in.
    static func folderExists(atPath path: String) -> Bool {
        var isDirectory: ObjCBool = false
        let exists: Bool = FileManager.default.fileExists(atPath: path, isDirectory: &isDirectory)
        return exists && isDirectory.boolValue
    }

    // MARK: - Functions

    /// Adopts a new working folder, validates it, and remembers it — unless
    /// the website builder cannot reach it (#290), in which case NOTHING is
    /// done to it: not adopted, not remembered, nothing written into it, and
    /// the folder this window had stays exactly as it was.
    func chooseWorkspace(at url: URL, fromOpenRecent: Bool = false) {
        // A window newly pointed at the folder retries a copy that failed (#476).
        ToolchainReadiness.shared.forgetFailure(url)
        if let refusal = WorkingFolderReach.refusal(forFolder: url) {
            refuseChosenFolder(refusal, fromOpenRecent: fromOpenRecent)
            return
        }
        folderNotOpened = nil
        let previousPath: String? = workspaceURL?.path
        var line: String = "opened the working folder " + url.path
        if fromOpenRecent {
            line += " from File ▸ Open Recent"
        }
        ActivityTrail.note(.workingFolderOpened, line)
        if canRememberChoice {
            // Remembered app-wide so a NEW window opens where the last one
            // left off; each window then keeps its own choice in its scene.
            defaults.set(url.path, forKey: WorkspaceModel.storedPathKey)
        }
        // The reading pointing at the folder makes is its opening (#899
        // u7-10b); no later reading is.
        opensTheFolderAtThisReading = true
        pointAtFolder(url)
        opensTheFolderAtThisReading = false
        // Choosing the folder this window already shows is not a new
        // choice — a teacher who does that with the notice showing would
        // otherwise find their courses hidden behind the picker.
        // Compared as one folder however it is spelled (#189): a teacher
        // re-choosing the open folder in another case is not choosing a new one.
        var isTheSameFolder: Bool = false
        if let previousPath {
            isTheSameFolder = FolderIdentity.isSameFolder(previousPath, url.path)
        }
        noticeCloudSync(folderWasChosen: !isTheSameFolder)
        if let previousPath, !isTheSameFolder {
            WorkspaceModel.releaseFolderIfUnused(previousPath)
        }
        rememberAsTheLastWorkingFolder()
        noteOpenedInRecents()
    }

    /// File ▸ Open Recent (#457): open a folder from the list, in THIS window.
    ///
    /// Asked of the disk the way a remembered folder is (`RememberedFolder`),
    /// so a folder moved since is found by its bookmark. One that can be
    /// opened goes through `chooseWorkspace(at:)`, because it IS the
    /// teacher's choice: the #290 refusal, the "working folder opened" line,
    /// letting go of the folder being left, and the cloud-sync note treated
    /// as a choice. One that cannot says why in Open Recent's own words —
    /// on the picker, or in an alert when the window keeps its courses —
    /// and the list keeps it, since a drive plugged back in makes it good
    /// again. The plan routed this through `reopen`, which the review found
    /// silent, wrongly worded and never releasing the folder left behind.
    func openRecent(_ remembered: RememberedFolder, trashRoots: [String]? = nil) {
        let facts: RememberedFolder.Facts = RememberedFolder.observe(remembered, trashRoots: trashRoots)
        switch RememberedFolder.decide(facts) {
        case .reopen(let path, _):
            chooseWorkspace(at: URL(fileURLWithPath: path), fromOpenRecent: true)
        case .cannotReopen(let reason, let folderName, let path):
            if reason == .outsideHome || reason == .coursesOutsideHome {
                // The picker's own refusal and words (#290).
                chooseWorkspace(at: URL(fileURLWithPath: path), fromOpenRecent: true)
                return
            }
            folderNotOpened = FolderNotOpened(
                how: .recent,
                reason: reason,
                folderPath: path,
                folderName: folderName,
                isShownAsAlert: !isShowingPicker
            )
            ActivityTrail.note(
                .workingFolderNotReopened,
                "did not reopen the working folder " + LogRedactor.redacting(path)
                    + " as " + ReopenOccasion.openRecent.rawValue + " — " + reason.rawValue
            )
        }
    }

    /// Puts this window's folder at the top of File ▸ Open Recent — on an
    /// OPEN only (#457), never when the window merely comes to the front,
    /// and only for a model a window shows, where remembering is allowed.
    func noteOpenedInRecents() {
        guard WorkspaceModel.isShownInAWindow(self), canRememberChoice, let url = workspaceURL else {
            return
        }
        var bookmark: Data? = rememberedBookmark
        if bookmark == nil {
            bookmark = RememberedFolder.make(for: url).bookmark
        }
        recentFolders.noteOpened(RememberedFolder(path: url.path, bookmark: bookmark))
    }

    /// The Open Recent list this model writes: the app's own, or a test's.
    var recentFolders: RecentWorkingFolders {
        if defaults === PlantoirDefaults.shared {
            return RecentWorkingFolders.shared
        }
        if let ownRecentFolders {
            return ownRecentFolders
        }
        let made: RecentWorkingFolders = RecentWorkingFolders(defaults: defaults)
        ownRecentFolders = made
        return made
    }

    /// A chosen folder the builder cannot reach: say so, write it down, and
    /// change nothing else. The trail says WHERE it was chosen — the Open
    /// panel (the picker's own, or File's with no window open) or File ▸ Open
    /// Recent (#457) — because "I never chose that folder" is answered by it.
    private func refuseChosenFolder(_ refusal: WorkingFolderReach.Refusal, fromOpenRecent: Bool) {
        folderNotOpened = FolderNotOpened(
            how: .chosen,
            reason: refusal.whichPath == .workingFolder ? .outsideHome : .coursesOutsideHome,
            folderPath: refusal.folderPath,
            folderName: refusal.folderName,
            isShownAsAlert: !isShowingPicker
        )
        let why: String = refusal.whichPath == .workingFolder
            ? "it is not inside the home folder"
            : "its courses lead outside the home folder"
        ActivityTrail.note(
            .workingFolderRefused,
            "refused the working folder " + LogRedactor.redacting(refusal.folderPath) + " — " + why
                + (fromOpenRecent ? " (chosen from File ▸ Open Recent)" : " (chosen in the picker)")
        )
    }

    /// How a remembered folder came to be reopened, for the trail.
    enum ReopenOccasion: String {
        case rememberedWindow = "the window it was open in last time"
        case lastWorkingFolder = "the last working folder"
        /// A window choosing a folder took the one a clicked scheduled
        /// deploy notification named (#306).
        case scheduledPublishNotification = "the folder a clicked scheduled deploy notification named"
        /// Chosen from File ▸ Open Recent (#457). Only ever written for a
        /// folder that could NOT be opened: one that can goes through
        /// `chooseWorkspace` and writes "working folder opened".
        case openRecent = "a folder chosen from Open Recent"
        /// A command chosen in a window whose folder is away (#1068, ruling
        /// 225.5). Only ever written for a folder that could NOT be opened.
        case command = "a command that needs it"
    }

    /// Reopens a folder remembered from last time — THE route by which a
    /// window gets a remembered folder back (#311 with #290 folded in), so
    /// the Trash, a missing drive, a gone or unreadable folder and a folder
    /// the builder cannot reach are each caught in one place.
    ///
    /// On success the folder is adopted and remembered as the last working
    /// folder (its new place, when the bookmark found it moved). Otherwise
    /// the window keeps no folder, `folderNotOpened` says why, and the
    /// memory is KEPT — a drive plugged back in reopens next launch.
    ///
    /// Trail lines only for a model a window shows: the assistant and the
    /// MCP server never come here, and must never be recorded as a reopen.
    @discardableResult
    func reopen(_ remembered: RememberedFolder, occasion: ReopenOccasion, trashRoots: [String]? = nil) -> Bool {
        if isUnderUITest {
            return false
        }
        let facts: RememberedFolder.Facts = RememberedFolder.observe(remembered, trashRoots: trashRoots)
        let isWindow: Bool = WorkspaceModel.isShownInAWindow(self)
        switch RememberedFolder.decide(facts) {
        case .reopen(let path, let movedFrom):
            folderNotOpened = nil
            if let currentPath = workspaceURL?.path, FolderIdentity.isSameFolder(currentPath, path) {
                return true
            }
            // A window reopening the folder opens it (#899 u7-10b's review,
            // MEDIUM 1): only windows come here.
            opensTheFolderAtThisReading = true
            pointAtFolder(URL(fileURLWithPath: path))
            opensTheFolderAtThisReading = false
            noticeCloudSync(folderWasChosen: false)
            if isWindow {
                var line: String = "reopened the working folder " + LogRedactor.redacting(path) + " as " + occasion.rawValue
                if let movedFrom {
                    line += " — found where it had been moved, from " + LogRedactor.redacting(movedFrom)
                }
                ActivityTrail.note(.workingFolderReopened, line)
            }
            rememberAsTheLastWorkingFolder()
            noteOpenedInRecents()
            return true
        case .cannotReopen(let reason, let folderName, let path):
            folderNotOpened = FolderNotOpened(how: .remembered, reason: reason, folderPath: path, folderName: folderName)
            if isWindow {
                ActivityTrail.note(
                    .workingFolderNotReopened,
                    "did not reopen the working folder " + LogRedactor.redacting(path) + " as " + occasion.rawValue + " — " + reason.rawValue
                )
            }
            return false
        }
    }

    /// The last working folder, as this model's store remembers it.
    func lastWorkingFolder() -> RememberedFolder? {
        if isUnderUITest {
            return nil
        }
        return WindowFolderMemory.lastWorkingFolder(defaults: defaults)
    }

    /// Writes this window's folder down as the last working folder — only
    /// for a model a window shows, and only where remembering is allowed
    /// (never the real preferences under a test). Called when a folder is
    /// chosen or reopened, and whenever the window comes to the front.
    func rememberAsTheLastWorkingFolder() {
        // Once quitting has begun, windows close one by one and AppKit makes
        // the next one key — which would record IT as last in front, not
        // the window the teacher quit from (#311 review 1). The same
        // protection the window list has.
        if WorkspaceModel.isTerminating {
            return
        }
        guard WorkspaceModel.isShownInAWindow(self), canRememberChoice, let url = workspaceURL else {
            return
        }
        var bookmark: Data? = rememberedBookmark
        if bookmark == nil {
            bookmark = RememberedFolder.make(for: url).bookmark
        }
        WindowFolderMemory.recordLastWorkingFolder(RememberedFolder(path: url.path, bookmark: bookmark), defaults: defaults)
    }

    /// Points this window at a working folder and reads what is in it.
    ///
    /// The one way a folder is adopted, so that neither route can gain the
    /// letting-go below while the other quietly keeps the old folder's
    /// selection. What each CALLER owns stays with the caller — the trail
    /// line, the remembered path, releasing the folder being left — because
    /// those differ between a folder a teacher chose and one a window
    /// restored, and moving them here would give a restored window a trail
    /// line saying the teacher had opened something.
    private func pointAtFolder(_ url: URL) {
        // The same comparison `chooseWorkspace` makes to decide whether the
        // cloud-sync note is a question or a notice and whether the folder
        // being left may rest: one folder however it is spelled (#189), so
        // re-choosing the open folder in another case keeps its selection.
        // Two different folders cannot read as the same — the disk is asked
        // for each one's own name.
        var isADifferentFolder: Bool = true
        if let currentPath = workspaceURL?.path {
            isADifferentFolder = !FolderIdentity.isSameFolder(currentPath, url.path)
        }
        if isADifferentFolder {
            forgetWhatBelongedToTheOldFolder()
        }
        workspaceURL = url
        folderNotOpened = nil
        rememberedBookmark = RememberedFolder.make(for: url).bookmark
        reloadCourses()
        sweepScheduledDeploysThatAreTooLate(inWorkingFolder: url)
        // One sweep of the backups' pictures (785b-8): catches a backup
        // removed outside Plantoir, and is one of the later sweeps the
        // rule's day of waiting needs before space comes back.
        if let coursesDirectoryURL {
            SharedMediaSweeping.start(coursesDirectoryURL: coursesDirectoryURL)
            // Copies an outside assistant saved while no window had the
            // folder open come back to five (#1145). Not awaited.
            CourseArchiver.startPruningEveryCourse(coursesDirectoryURL: coursesDirectoryURL)
        }
        WorkspaceModel.watchTheLeasesOfTheOpenFolders()
        // The first folder opened in a window takes the steps made with no
        // folder open (#899 M5, Round 27 number 4).
        if WorkspaceModel.isShownInAWindow(self) {
            UndoNoFolderHandOver.whenAFolderOpens(url)
        }
    }

    /// Clears this folder's scheduled deploys whose moment has long gone by.
    ///
    /// **After first paint, not during the adoption.** `LaunchControl.run` is
    /// a synchronous `Process` with `waitUntilExit`, and this runs on the main
    /// actor, so doing it inline would hold the window's opening for one
    /// `launchctl bootout` per job found. A `Task` yields to the run loop
    /// first, so the sidebar is on screen before any of it happens — and in
    /// the ordinary case the whole thing is one directory listing that finds
    /// nothing to do.
    ///
    /// Not gated on a test run: `ScheduledDeploy.launchAgentsDirectoryOverride`
    /// is nil under the suite, so the listing reads the real `LaunchAgents`
    /// folder and — this is the load-bearing part — finds no agent naming a
    /// throwaway fixture folder, so there is never anything to cancel.
    private func sweepScheduledDeploysThatAreTooLate(inWorkingFolder url: URL) {
        Task { @MainActor in
            await ScheduledDeployCleanup.clearDeploysThatAreTooLate(inWorkingFolder: url)
            // After the sweep, so that none too late to run is given back.
            if LaunchControl.mayReachLaunchdNow {
                ScheduledDeployJob().askAgainIfRefused()
            }
        }
    }

    /// What this window lets go of when it points at a different folder.
    ///
    /// ONE rule, so that nothing has to be argued item by item: **anything
    /// that names a course, an archive or a backup in the folder being
    /// left.** Those are the things that would otherwise either describe
    /// the old folder — the detail pane reading "Course Not Found" for a
    /// course that was never in the folder now shown, which is the defect
    /// this fixes — or ACT on it, a confirmation still holding the file URL
    /// of an archive in a folder this window has left.
    ///
    /// A course in the new folder wearing the SAME code is cleared along
    /// with the rest. It is a different course; landing on it would be a
    /// guess dressed up as a memory. Nothing is selected in its place
    /// either: the empty state already says what to do, and choosing for
    /// the teacher would be the same guess made twice.
    ///
    /// Two things deliberately stay, and they are the rule's edge rather
    /// than exceptions to it:
    ///
    /// - `filterText` is a way of LOOKING, not a thing named. A teacher who
    ///   typed "3U" to narrow one folder is usually after the same courses
    ///   in the next, and the field is in front of them either way.
    /// - `expandedCourseCodes`, `isShowingArchived` and `isShowingBackups`
    ///   are the sidebar's SHAPE. A code left in the set that this folder
    ///   does not have draws nothing at all, and no action hangs off a
    ///   disclosure triangle for it to aim at the wrong folder — so
    ///   clearing them would buy nothing, while leaving them means a
    ///   teacher who keeps two folders of the same courses finds the
    ///   sidebar arranged as they left it.
    ///
    /// Deliberately NOT done inside `reloadCourses()`, which is the other
    /// place that could have held it: a selection checked against the
    /// courses just loaded would also erase the legitimately right "Course
    /// Not Found" for a course deleted from disk in the folder still in
    /// use, would make what a teacher sees depend on when some unrelated
    /// reload next happened to run, and would still land on the wrong
    /// course when the new folder has one with the same code.
    private func forgetWhatBelongedToTheOldFolder() {
        selection = nil
        renamingCourseCode = nil
        // Confirmations waiting on an answer about a particular archive,
        // backup or course. Each holds something from the old folder, so
        // answering one after the window has moved would act there.
        removalRequest = nil
        turnedOffDeployBanners = []
        archiveDeleteForGoodRequest = nil
        backupRestoreRequest = nil
        backupDeleteForGoodRequest = nil
        obsidianRenameRequest = nil
        // Alerts about what just happened in the folder being left. A
        // sentence naming a course this window no longer shows is worse
        // than no sentence, because it will be read as being about the
        // folder now on screen.
        renameProblem = nil
        renameNotice = nil
        restoreProblem = nil
        backupProblem = nil
    }

    // MARK: - A folder a cloud service keeps in sync

    /// Works out whether the folder just adopted is synced, and what — if
    /// anything — to show about it.
    ///
    /// A folder the teacher has already been told about shows nothing; the
    /// note is per folder and shown once. Otherwise a folder they CHOSE gets
    /// the picker's choice, and a folder the window RESTORED gets the notice.
    private func noticeCloudSync(folderWasChosen: Bool) {
        needsCloudSyncDecision = false
        isShowingCloudSyncNotice = false
        guard let workspaceURL else {
            syncedFolder = nil
            return
        }
        syncedFolder = WorkspaceModel.syncDetector(workspaceURL)
        guard let syncedFolder else {
            return
        }
        // A folder the picker will not take anyway — neither a working
        // folder nor empty — gets no question about syncing: the teacher is
        // about to choose again, and a note about a folder they cannot use
        // is noise beside the guidance that says what to choose.
        if workspaceIsUnrecognized {
            return
        }
        // Keyed by the RESOLVED path the detector answers with, so a folder
        // reached through a symlink (`~/Dropbox` → `~/Library/CloudStorage/
        // Dropbox`) is one folder, told about once.
        if hasAcknowledgedCloudSync(forPath: syncedFolder.folderPath) {
            return
        }
        // Only a model that belongs to a window records the line: the
        // assistant and the MCP server adopt folders on models nothing
        // shows, and "noticed" from those would say Plantoir told the
        // teacher something it never did.
        if WorkspaceModel.isShownInAWindow(self) {
            ActivityTrail.note(
                .syncedFolderNoticed,
                "noticed the working folder is kept in sync with \(syncedFolder.serviceName) — " + LogRedactor.redacting(syncedFolder.folderPath)
            )
        }
        if folderWasChosen {
            needsCloudSyncDecision = true
        } else {
            isShowingCloudSyncNotice = true
        }
    }

    /// Whether the teacher has already gone past the note for this folder.
    func hasAcknowledgedCloudSync(forPath path: String) -> Bool {
        let acknowledgedPaths: [String] = defaults.stringArray(forKey: WorkspaceModel.acknowledgedSyncedFoldersKey) ?? []
        return acknowledgedPaths.contains(path)
    }

    /// The teacher has read the note and chosen to go on — from the picker's
    /// "Use This Folder Anyway", from setting up an empty synced folder, or
    /// from dismissing the window's notice. Remembered for this folder so it
    /// is not said again.
    func acknowledgeCloudSync() {
        guard let workspaceURL, let syncedFolder else {
            needsCloudSyncDecision = false
            isShowingCloudSyncNotice = false
            return
        }
        let wasAChoice: Bool = needsCloudSyncDecision
        needsCloudSyncDecision = false
        isShowingCloudSyncNotice = false
        if canRememberChoice {
            var acknowledgedPaths: [String] = defaults.stringArray(forKey: WorkspaceModel.acknowledgedSyncedFoldersKey) ?? []
            if !acknowledgedPaths.contains(syncedFolder.folderPath) {
                acknowledgedPaths.append(syncedFolder.folderPath)
                defaults.set(acknowledgedPaths, forKey: WorkspaceModel.acknowledgedSyncedFoldersKey)
            }
        }
        // The same folder open in a second window: its notice goes too,
        // or "Got It" here leaves it there until relaunch, against the
        // once-per-folder rule.
        for other in WorkspaceModel.windowModels {
            if other !== self, let theirPath = other.workspaceURL?.path,
               FolderIdentity.isSameFolder(theirPath, workspaceURL.path) {
                other.needsCloudSyncDecision = false
                other.isShowingCloudSyncNotice = false
            }
        }
        let howTheyWentOn: String = wasAChoice
            ? "chose to use the working folder anyway"
            : "read the note about the working folder"
        ActivityTrail.note(.syncedFolderAccepted, howTheyWentOn + ", kept in sync with \(syncedFolder.serviceName)")
    }

    /// Section ▸ and Classes ▸: hands `item` to the window showing the
    /// selected section. The selection is read here, when the command is
    /// chosen, so it cannot reach a section the teacher has left (#523).
    /// Nothing is asked with no section selected, or one whose course is not
    /// in the sidebar: no window is showing that could take it.
    func askTheSelectedSection(for item: SubjectMenuRules.Item, previewOpensAt: PreviewOpensAt? = nil) {
        guard case .section(_, let number) = selection, let course = selectedCourse else {
            return
        }
        sectionVerbRequest = SectionVerbRequest(
            item: item, courseCode: course.code, sectionNumber: number,
            from: .sectionMenu, previewOpensAt: previewOpensAt
        )
    }

    /// Course ▸ and the rest of Section ▸: hands `item` to THIS window's
    /// sidebar, for the row selected now (#523).
    func askTheSidebar(for item: SubjectMenuRules.Item) {
        sidebarCommandRequest = SidebarCommandRequest(item: item, selection: selection)
    }

    /// Drops a request whose section is no longer selected.
    func dropAVerbRequestForAnotherRow() {
        guard let request = sectionVerbRequest else {
            return
        }
        if case .section(let code, let number) = selection,
           code.lowercased() == request.courseCode.lowercased(), number == request.sectionNumber {
            return
        }
        sectionVerbRequest = nil
    }

    /// This window's runner for the Section menu (#457 batch B), made on
    /// first use and made again when the window has moved to another
    /// folder — which drops the old folder's undo list with it. Nil with no
    /// folder open.
    func sectionVerbs() -> SectionVerbs? {
        guard let folder = workspaceURL else {
            return nil
        }
        if let made = sectionVerbsIfMade, FolderIdentity.isSameFolder(made.folderPath, folder.path) {
            return made
        }
        let made: SectionVerbs = SectionVerbs(folderPath: folder.path)
        sectionVerbsIfMade = made
        return made
    }

    /// Adopts a folder that is ALREADY in use — silently, with no check, no
    /// trail line and nothing remembered.
    ///
    /// For a window opened beside one already on the folder, and for the
    /// assistant's, the MCP server's and the Section menu's own models. **A window getting a
    /// remembered folder back must NOT come here**: it goes through
    /// `reopen(_:occasion:)`, which catches the Trash, a missing drive and a
    /// folder the builder cannot reach. `AdoptRestoredPathCallersTests`
    /// holds the callers to a named list, so a new one is a decision.
    func adoptRestoredPath(_ path: String) {
        if path.isEmpty || isUnderUITest {
            return
        }
        if !WorkspaceModel.folderExists(atPath: path) {
            return
        }
        if let currentPath = workspaceURL?.path, FolderIdentity.isSameFolder(currentPath, path) {
            return
        }
        // The same funnel the picker goes through, so the letting-go cannot
        // belong to one route and not the other. Here it is DEFENSIVE: every
        // caller in the product reaches this with no folder yet — a window
        // opened beside another or for a requested folder, the assistant
        // and the MCP server each on a model of their own (a RESTORED window
        // goes through `reopen` since #311) — and the guard above
        // turns away the one path that would arrive with the same folder
        // already set. It stays because "no caller does that today" is a
        // fact about today.
        pointAtFolder(URL(fileURLWithPath: path))
        noticeCloudSync(folderWasChosen: false)
    }

    /// Keeps this folder's launcher scripts current.
    ///
    /// A working folder carries its own copy of the launchers, taken when
    /// the folder was set up — and a copy taken once is a copy that goes
    /// stale, exactly as the image and the container used to. Whenever the
    /// app works in a folder, any launcher that differs from the app's
    /// bundled (current) copy is replaced. These are toolchain files, not
    /// the teacher's own work, so replacing them is correct.
    func refreshLaunchersIfNeeded() {
        guard let workspaceURL else {
            return
        }
        // Test fixtures use stub launchers on purpose; leave them alone.
        if isUnderUITest || WorkspaceModel.isRunningTests {
            return
        }
        var sources: [String: URL] = [:]
        for scriptName in ["setup.sh", "preview.sh", "deploy.sh"] {
            if let bundledURL = Bundle.main.url(forResource: scriptName, withExtension: nil) {
                sources[scriptName] = bundledURL
            }
        }
        let refreshed: [String] = WorkspaceModel.refreshLaunchers(in: workspaceURL, from: sources)
        if !refreshed.isEmpty {
            AppLog.interface.info("refreshed launchers in \(LogRedactor.redacting(workspaceURL.path), privacy: .public): \(refreshed.joined(separator: ", "), privacy: .public)")
        }
        refreshToolchain(in: workspaceURL)
    }

    /// Keeps the folder's `.toolchain/` — the recipe the image is built
    /// from — mirroring the app's bundled copy. The launchers hash this
    /// folder to name the image, so a changed recipe rebuilds the image
    /// and, through the image-mismatch check, recreates the container.
    /// One updater (the app) now drives every layer.
    func refreshToolchain(in workspaceURL: URL) {
        WorkspaceModel.mirrorToolchain(into: workspaceURL)
    }

    /// Starts the mirror if the folder needs it — OFF the main actor since
    /// #476 (`ToolchainReadiness.ensure`), so the window appears while the
    /// copy runs and Preview, Deploy and New Course wait for it with a
    /// banner saying why.
    static func mirrorToolchain(into workspaceURL: URL) {
        ToolchainReadiness.shared.ensure(workspaceURL)
    }

    /// Whether the mirror has anything to do.
    ///
    /// Once per folder per run of the app, and that is not a shortcut: the
    /// SOURCE is the app's own bundle, which cannot change while the app
    /// is running, so a second mirror of the same folder cannot find
    /// anything the first one missed — unless the destination is actually
    /// missing its files on disk. It used to run inside every
    /// `reloadCourses()` — which is after every rename, backup, restore and
    /// archive — and cost 0.37 s each time even with nothing to do. That is
    /// what a teacher felt as a pause between pressing Return on a renamed
    /// course and the field going away. (Before the mirror was made cheap it
    /// was 3.8 s.) A copy still running, and a copy that failed (retried
    /// only from File ▸ Reload Courses or a newly pointed window, #476), are
    /// not started again either.
    static func shouldMirrorToolchain(into workspaceURL: URL) -> Bool {
        let fileManager: FileManager = FileManager.default
        // Only a folder that is already a workspace gets a toolchain.
        if !fileManager.fileExists(atPath: workspaceURL.appendingPathComponent("preview.sh").path) {
            return false
        }
        let dockerfileURL: URL = workspaceURL.appendingPathComponent(".toolchain").appendingPathComponent("Dockerfile")
        switch ToolchainReadiness.shared.state(of: workspaceURL) {
        case .copying, .failed:
            return false
        case .ready:
            return !fileManager.fileExists(atPath: dockerfileURL.path)
        case .notStarted:
            return true
        }
    }

    /// What a mirror pass did: how many files it wrote or removed, how
    /// many it could not, and the first that failed. The second number is
    /// why this is not an `Int` (#476): a count of successes cannot say
    /// whether the folder is now up to date, and the state that skips the
    /// next pass depends on it.
    ///
    /// Since #663 it also says how many files were COMPARED with a copy that
    /// was already there, and how many of those had to be READ IN FULL to
    /// answer — the same two counts Windows' `CopyResult` keeps (#559). The
    /// second is what a slow first launch is explained by: a pass that reads
    /// twelve thousand files and changes none used to leave no trace at all.
    nonisolated struct MirrorOutcome: Equatable, Sendable {

        // MARK: - Stored properties

        var changed: Int = 0
        var failed: Int = 0

        /// The first file that could not be copied or removed, from the
        /// working folder down, with its error — what a problem report
        /// needs and a count cannot give.
        var firstFailure: String? = nil

        /// Files that already had a copy, compared with it — by length and
        /// time, by fingerprint, or by reading (#663).
        var compared: Int = 0

        /// Of `compared`, the files read in full to compare them: the copy
        /// hashed, or both files read (#663).
        var readInFull: Int = 0

        // MARK: - Functions

        nonisolated static func += (left: inout MirrorOutcome, right: MirrorOutcome) {
            left.changed += right.changed
            left.failed += right.failed
            left.compared += right.compared
            left.readInFull += right.readInFull
            if left.firstFailure == nil {
                left.firstFailure = right.firstFailure
            }
        }
    }

    /// The copying itself — the expensive half, and the only half that has
    /// to leave the main thread.
    ///
    /// `nonisolated` on purpose: it reads the app's own bundle, which cannot
    /// change while the app runs, and writes into one folder. It touches no
    /// model state and no shared set, so there is nothing here for a
    /// background thread to race against. Answers how many files it wrote.
    ///
    /// Since #663 it compares by fingerprint where it can: the bundle's
    /// manifest (`toolchain.hashes`, written by the build) and the folder's
    /// index from the last pass (`ToolchainMirrorPass`). A bundle with no
    /// manifest — or one that no longer describes its files — is compared
    /// exactly as before. The index is written once, whole, after a pass that
    /// failed nothing. `resourcesURL` and `indexFolder` are the tests' seams:
    /// the app passes neither.
    nonisolated static func copyToolchainFiles(
        into workspaceURL: URL,
        from resourcesURL: URL? = Bundle.main.resourceURL,
        indexFolder: URL = ToolchainFingerprints.indexFolder(),
        firstChange: (@Sendable () -> Void)? = nil
    ) -> MirrorOutcome {
        let toolchainURL: URL = workspaceURL.appendingPathComponent(".toolchain")
        var changed: MirrorOutcome = MirrorOutcome()
        guard let resourcesURL else {
            return changed
        }
        let fileManager: FileManager = FileManager.default
        let indexURL: URL = ToolchainFingerprints.indexURL(forWorkingFolder: workspaceURL, in: indexFolder)
        let pass: ToolchainMirrorPass = ToolchainMirrorPass(
            bundled: ToolchainFingerprints.read(
                resourcesURL.appendingPathComponent(ToolchainFingerprints.manifestName)
            ),
            applied: ToolchainFingerprints.read(indexURL)
        )
        // Used now (#683), whether or not this pass rewrites it: the
        // launch-time sweep removes an index by its age, and marking it at
        // READ time — not after the pass — is what keeps that sweep from
        // removing the index of a folder being opened at the same moment.
        ToolchainFingerprints.markUsed(indexURL)
        var announced: Bool = false
        // Says once, the moment a file is actually written or removed — the
        // banner's cue (#476); a pass that changes nothing never says it.
        func noteProgress() {
            if !announced && changed.changed + changed.failed > 0 {
                announced = true
                firstChange?()
            }
        }
        // The manifest (`ToolchainFingerprints.manifestName`) sits beside
        // these at the Resources root and is none of them, so it is never
        // mirrored. `BuildScripts/write_toolchain_hashes.py` carries the same
        // two lists; keep them in step (ToolchainFingerprintTests).
        var rootFiles: [String] = ["Dockerfile"]
        rootFiles += ["setup.sh", "preview.sh", "deploy.sh"]
        rootFiles += ["setup.bat", "preview.bat", "deploy.bat"]
        rootFiles += ["setup.ps1", "preview.ps1", "deploy.ps1"]
        for name in rootFiles {
            let sourceURL: URL = resourcesURL.appendingPathComponent(name)
            if fileManager.fileExists(atPath: sourceURL.path) {
                changed += WorkspaceModel.syncFile(
                    from: sourceURL, to: toolchainURL.appendingPathComponent(name), pass: pass, relative: name
                )
                noteProgress()
            }
        }
        // Whole folders, mirrored (extraneous files removed — they would
        // change the hash and force rebuilds for nothing).
        for folderName in WorkspaceModel.mirroredFolders {
            let sourceURL: URL = resourcesURL.appendingPathComponent(folderName)
            if fileManager.fileExists(atPath: sourceURL.path) {
                changed += WorkspaceModel.syncDirectory(
                    from: sourceURL, to: toolchainURL.appendingPathComponent(folderName),
                    firstChange: announced ? nil : { announced = true; firstChange?() },
                    pass: pass, relativeRoot: folderName
                )
            }
        }
        if changed.failed == 0 && pass.indexChanged() {
            // Best effort: a missing index costs the next pass reads, never
            // correctness.
            try? ToolchainFingerprints.write(pass.next, to: indexURL)
        }
        // The guidance for assistants (#454) is NOT written here: its failure
        // must never hold the folder back from Preview and Deploy (review S1),
        // so ToolchainReadiness writes it after this copy, on its own outcome
        // (AgentGuidance.write).
        return changed
    }

    /// The four folders `copyToolchainFiles` mirrors whole.
    nonisolated static let mirroredFolders: [String] = ["patches", "scripts", "support", "contracts"]

    /// Copies one file when the destination differs or is missing.
    ///
    /// With a `pass` (`copyToolchainFiles` only, since #663), a same-length
    /// copy whose time differs is compared by hash when the manifest and the
    /// index both still describe their files — the bundle's file is then not
    /// read at all; by hashing the copy alone when only the manifest does;
    /// and otherwise by reading both, as it always was. Without one — the
    /// launcher `BuilderWarmUp` places, the assistants' skills — this is the
    /// pre-#663 comparison.
    nonisolated static func syncFile(
        from sourceURL: URL, to destinationURL: URL,
        pass: ToolchainMirrorPass? = nil, relative: String? = nil
    ) -> MirrorOutcome {
        let fileManager: FileManager = FileManager.default
        // One `stat` of each, used by every question below: this runs for
        // twelve thousand files on the pass a teacher waits through.
        let sourceStamp: ToolchainFingerprints.Stamp? = ToolchainFingerprints.stamp(of: sourceURL)
        let copyStamp: ToolchainFingerprints.Stamp? = ToolchainFingerprints.stamp(of: destinationURL)
        var bundledHash: String? = nil
        if let pass, let relative {
            bundledHash = pass.bundledHash(relative, stamp: sourceStamp)
        }

        // The cheap question first: same size, same modification date.
        //
        // This is what makes the mirror usable. `support/` alone is 61 MB
        // across 11,354 files, and reading BOTH copies of every one of them to
        // prove they match cost 3.8 seconds — every time the courses were
        // reloaded, which is after every rename, backup, restore and archive.
        // Two stat calls answer the same question for almost all of them.
        if ToolchainFingerprints.lookIdentical(sourceStamp, copyStamp) {
            if let pass, let relative, let copyStamp {
                if let bundledHash {
                    pass.remember(relative, stamp: copyStamp, sha256: bundledHash)
                } else {
                    // A Sparkle delta keeps the OLD install's time on every
                    // file it did not change, so the new build's manifest
                    // describes none of them and this cheap match is how they
                    // are compared. What the index already knew about the
                    // copy is kept, so the next FULL install can still answer
                    // from fingerprints (documentation/09, M2).
                    pass.keepWhatIsStillKnown(relative, stamp: copyStamp)
                }
            }
            return MirrorOutcome(compared: 1)
        }

        let compared: Int = copyStamp == nil ? 0 : 1
        var readInFull: Int = 0
        var sameLength: Bool = false
        if let copyStamp, let sourceStamp {
            sameLength = copyStamp.length == sourceStamp.length
        }

        // Same length, different time — every file in the bundle after a
        // rebuild or an install that restamped it (#663). The fingerprints
        // answer without reading the bundle's file.
        if sameLength, let pass, let relative, let bundledHash {
            var copyHash: String? = pass.appliedHash(relative, stamp: copyStamp)
            if copyHash == nil {
                readInFull = 1
                copyHash = ToolchainFingerprints.sha256(of: destinationURL)
            }
            if copyHash == bundledHash {
                WorkspaceModel.copyModificationDate(from: sourceURL, to: destinationURL)
                pass.remember(relative, copy: destinationURL, sha256: bundledHash)
                return MirrorOutcome(compared: compared, readInFull: readInFull)
            }
        }

        guard let sourceData = try? Data(contentsOf: sourceURL) else {
            // A bundle file that cannot be read is a failure too (#476): the
            // folder is not up to date, whatever else was written.
            return MirrorOutcome(
                changed: 0, failed: 1,
                firstFailure: "\(sourceURL.lastPathComponent): could not be read from the app",
                compared: compared, readInFull: readInFull
            )
        }
        if sameLength && bundledHash == nil {
            readInFull = 1
            if let existing = try? Data(contentsOf: destinationURL), existing == sourceData {
                // Same bytes, different stamp — which is every file in the
                // bundle the first time the app is rebuilt. Copy the stamp
                // across so the cheap check can answer next time instead of
                // re-reading 61 MB for the rest of the session.
                WorkspaceModel.copyModificationDate(from: sourceURL, to: destinationURL)
                if let pass, let relative {
                    pass.remember(relative, copy: destinationURL, sha256: ToolchainFingerprints.sha256(of: sourceData))
                }
                return MirrorOutcome(compared: compared, readInFull: readInFull)
            }
        }
        do {
            try fileManager.createDirectory(at: destinationURL.deletingLastPathComponent(), withIntermediateDirectories: true)
            try sourceData.write(to: destinationURL, options: [.atomic])
            if destinationURL.pathExtension == "sh" {
                try? fileManager.setAttributes([.posixPermissions: 0o755], ofItemAtPath: destinationURL.path)
            }
            WorkspaceModel.copyModificationDate(from: sourceURL, to: destinationURL)
            if let pass, let relative {
                // The bytes just written are in hand, so the index learns the
                // copy even when no manifest vouched for the bundle's file.
                pass.remember(
                    relative, copy: destinationURL,
                    sha256: bundledHash ?? ToolchainFingerprints.sha256(of: sourceData)
                )
            }
            return MirrorOutcome(changed: 1, failed: 0, compared: compared, readInFull: readInFull)
        } catch {
            // Counted, not swallowed (#476): `mirrorToolchain` marks the
            // folder fresh only when this is zero.
            return MirrorOutcome(
                changed: 0, failed: 1,
                firstFailure: "\(destinationURL.lastPathComponent): \(error.localizedDescription)",
                compared: compared, readInFull: readInFull
            )
        }
    }

    /// Whether two files can be taken for the same file without reading them.
    ///
    /// Size AND modification date, both. Either alone is far too easy to
    /// match by accident. A file edited in place so cleverly that it keeps
    /// both would be missed, and that is the trade: the alternative is
    /// reading 122 MB to answer a question two stat calls almost always
    /// answer correctly. The dates only line up because `syncFile` stamps
    /// what it writes — see `copyModificationDate`.
    ///
    /// Since #663 this asks `stat` once per file (`ToolchainFingerprints.lookIdentical`),
    /// the same question `syncFile` asks, so there is one definition of it.
    nonisolated static func filesLookIdentical(_ oneURL: URL, _ otherURL: URL) -> Bool {
        return ToolchainFingerprints.lookIdentical(
            ToolchainFingerprints.stamp(of: oneURL), ToolchainFingerprints.stamp(of: otherURL)
        )
    }

    /// Gives the copy the original's modification date, so the cheap check
    /// recognises it next time.
    nonisolated static func copyModificationDate(from sourceURL: URL, to destinationURL: URL) {
        guard let date = try? sourceURL.resourceValues(forKeys: [.contentModificationDateKey]).contentModificationDate else {
            return
        }
        try? FileManager.default.setAttributes([.modificationDate: date], ofItemAtPath: destinationURL.path)
    }

    /// Where a file sits inside a folder, as a relative path.
    ///
    /// This is arithmetic on strings, and it was wrong in a way that only
    /// shows up on some paths: the enumerator hands back RESOLVED paths, so
    /// a folder reached through a symlink (`/var/…`, which is really
    /// `/private/var/…`) does not match the prefix it was asked about. The
    /// old code took a fixed number of characters off the front regardless,
    /// produced nonsense, and the mirror then decided every file in the
    /// destination was extraneous — deleting the whole toolchain and copying
    /// it back on every pass. A working folder on the Desktop never showed
    /// it; one under a symlinked path would have.
    ///
    /// Returns nil when the file is not inside the folder at all, which the
    /// callers treat as "not mine to touch".
    nonisolated static func relativePath(of fileURL: URL, under folderURL: URL) -> String? {
        let candidates: [(String, String)] = [
            (fileURL.path, folderURL.path),
            (fileURL.resolvingSymlinksInPath().path, folderURL.resolvingSymlinksInPath().path),
        ]
        for (filePath, folderPath) in candidates {
            if filePath.hasPrefix(folderPath + "/") {
                return String(filePath.dropFirst(folderPath.count + 1))
            }
        }
        return nil
    }

    /// A true mirror: copies what differs and removes what should not be
    /// there. `pass` and `relativeRoot` (the folder's name inside the recipe,
    /// so a file's key in the manifest is `scripts/build_site.py`) are given
    /// by `copyToolchainFiles` only (#663).
    nonisolated static func syncDirectory(
        from sourceURL: URL, to destinationURL: URL, firstChange: (() -> Void)? = nil,
        pass: ToolchainMirrorPass? = nil, relativeRoot: String? = nil
    ) -> MirrorOutcome {
        let fileManager: FileManager = FileManager.default
        var changed: MirrorOutcome = MirrorOutcome()
        var announced: Bool = false

        // A SET, not an array. This was an array, and the removal pass below
        // asked it `contains` once per destination file — 11,354 files each
        // scanning an 11,354-element list is around 129 million string
        // comparisons for a folder in which nothing had changed.
        var sourceFiles: Set<String> = []
        if let enumerator = fileManager.enumerator(at: sourceURL, includingPropertiesForKeys: [.isRegularFileKey]) {
            for case let fileURL as URL in enumerator {
                let isFile: Bool = (try? fileURL.resourceValues(forKeys: [.isRegularFileKey]).isRegularFile) ?? false
                if isFile {
                    guard let relative = WorkspaceModel.relativePath(of: fileURL, under: sourceURL) else {
                        continue
                    }
                    sourceFiles.insert(relative)
                    var key: String? = nil
                    if let relativeRoot {
                        key = relativeRoot + "/" + relative
                    }
                    changed += WorkspaceModel.syncFile(
                        from: fileURL, to: destinationURL.appendingPathComponent(relative),
                        pass: pass, relative: key
                    )
                    if !announced && changed.changed + changed.failed > 0 {
                        announced = true
                        firstChange?()
                    }
                }
            }
        }

        if let enumerator = fileManager.enumerator(at: destinationURL, includingPropertiesForKeys: [.isRegularFileKey]) {
            var toRemove: [URL] = []
            for case let fileURL as URL in enumerator {
                let isFile: Bool = (try? fileURL.resourceValues(forKeys: [.isRegularFileKey]).isRegularFile) ?? false
                if isFile {
                    guard let relative = WorkspaceModel.relativePath(of: fileURL, under: destinationURL) else {
                        // Not recognisably inside the folder being mirrored,
                        // so not ours to delete.
                        continue
                    }
                    if !sourceFiles.contains(relative) {
                        toRemove.append(fileURL)
                    }
                }
            }
            for fileURL in toRemove {
                if !announced {
                    announced = true
                    firstChange?()
                }
                switch WorkspaceModel.removeStrayFile(fileURL) {
                case .removed:
                    changed.changed += 1
                case .alreadyGone:
                    continue
                case .failed(let reason):
                    // A stray file that will not go changes the recipe's
                    // hash, so the folder is not up to date (#476).
                    changed.failed += 1
                    if changed.firstFailure == nil {
                        changed.firstFailure = "\(fileURL.lastPathComponent): \(reason)"
                    }
                }
            }
        }
        return changed
    }

    /// What removing one stray file from a mirrored folder came to.
    nonisolated enum StrayRemoval: Equatable, Sendable {
        case removed
        /// It was not there to remove: another copy into the same folder
        /// removed it first.
        case alreadyGone
        /// It is still there; the error, for the trail.
        case failed(String)
    }

    /// Removes one file the mirror's source does not have.
    ///
    /// **Already gone is what was wanted, not a failure** (#748). Two copies
    /// into one folder at once each list the stray files, and the second to
    /// reach one finds it gone. Measured with two copies of the app's recipe
    /// started at the same instant (documentation/09-mac-app.md): after an
    /// update one of the two counted 18 or 19 such files as FAILED in every
    /// one of 5 runs, and into an empty folder 5 runs of 8 had one (the other
    /// copy's temporary file, renamed into place before it could be removed),
    /// though the folder ended byte for byte right every time. A failed copy
    /// greys Preview and Deploy in the window. Asked of the entry itself,
    /// never through a link.
    nonisolated static func removeStrayFile(_ fileURL: URL) -> StrayRemoval {
        let fileManager: FileManager = FileManager.default
        do {
            try fileManager.removeItem(at: fileURL)
            return .removed
        } catch {
            if (try? fileManager.attributesOfItem(atPath: fileURL.path)) == nil {
                return .alreadyGone
            }
            return .failed(error.localizedDescription)
        }
    }

    /// Replaces any launcher whose content differs from the current copy.
    /// Only files that already exist are touched: a folder without
    /// launchers is a folder that has not been initialized, which is the
    /// picker's business, not this method's.
    nonisolated static func refreshLaunchers(in workspaceURL: URL, from sources: [String: URL]) -> [String] {
        return WorkspaceModel.refreshLaunchersReporting(in: workspaceURL, from: sources).refreshed
    }

    /// What `refreshLaunchersReporting` did: the launchers replaced, and the
    /// ones that differed and could not be written.
    nonisolated struct LauncherRefresh: Equatable, Sendable {

        // MARK: - Stored properties

        var refreshed: [String] = []
        var failed: [String] = []
    }

    /// `refreshLaunchers`, saying which launchers could not be written too —
    /// what a scheduled run's trail line needs (#748), and nothing the window
    /// needs: there a stale launcher fails loudly on its own when it runs.
    /// Each launcher is written whole to a temporary file and moved into
    /// place, so a launcher already running keeps reading the file it opened
    /// and a launcher started now reads the old or the new, never half of
    /// one (measured under /bin/bash, documentation/09-mac-app.md).
    nonisolated static func refreshLaunchersReporting(in workspaceURL: URL, from sources: [String: URL]) -> LauncherRefresh {
        let fileManager: FileManager = FileManager.default
        var refreshed: [String] = []
        var failed: [String] = []
        for (scriptName, sourceURL) in sources {
            let destinationURL: URL = workspaceURL.appendingPathComponent(scriptName)
            if !fileManager.fileExists(atPath: destinationURL.path) {
                continue
            }
            // A launcher that cannot be READ, the app's or the folder's, is
            // one that could not be brought up to date: counted, not skipped
            // (the 748b review's LOW 5), so a scheduled run never says the
            // folder's tools were already up to date when it could not tell.
            guard let current = try? Data(contentsOf: sourceURL),
                  let existing = try? Data(contentsOf: destinationURL) else {
                failed.append(scriptName)
                continue
            }
            if current == existing {
                continue
            }
            do {
                try current.write(to: destinationURL, options: [.atomic])
                try fileManager.setAttributes([.posixPermissions: 0o755], ofItemAtPath: destinationURL.path)
                refreshed.append(scriptName)
            } catch {
                // A read-only folder is unusual but not fatal: the stale
                // script will fail loudly on its own if it matters.
                failed.append(scriptName)
                continue
            }
        }
        return LauncherRefresh(refreshed: refreshed.sorted(), failed: failed.sorted())
    }

    /// Which folders in `courses/` are courses, each read from its
    /// `course_config.json` as it is on disk now, sorted by code.
    ///
    /// The ONE answer to "which folders are courses" — `reloadCourses()` and
    /// `readCoursesAsSavedNow()` both ask it, the same shape as Windows'
    /// `Workspace.DiscoverCourses`. A malformed config hides only its own
    /// course. Throws only when the folder itself cannot be listed.
    static func discoverCourses(in coursesDirectoryURL: URL) throws -> [Course] {
        return courses(among: try listCoursesFolder(coursesDirectoryURL))
    }

    /// Everything in `courses/` that is not hidden — courses, and whatever
    /// else is there (`reloadCourses()` needs the rest too).
    static func listCoursesFolder(_ coursesDirectoryURL: URL) throws -> [URL] {
        return try FileManager.default.contentsOfDirectory(
            at: coursesDirectoryURL,
            includingPropertiesForKeys: [.isDirectoryKey],
            options: [.skipsHiddenFiles]
        )
    }

    /// The entries that are courses, each read from its settings file,
    /// sorted by code.
    static func courses(among entryURLs: [URL]) -> [Course] {
        let fileManager: FileManager = FileManager.default
        var loadedCourses: [Course] = []
        for entryURL in entryURLs {
            let configURL: URL = entryURL.appendingPathComponent("course_config.json")
            if !fileManager.fileExists(atPath: configURL.path) {
                continue
            }
            do {
                let configuration: CourseConfiguration = try CourseConfiguration(contentsOf: configURL)
                let course: Course = Course(
                    code: entryURL.lastPathComponent,
                    directoryURL: entryURL,
                    configuration: configuration
                )
                loadedCourses.append(course)
            } catch {
                // A malformed config should not hide every other course.
                continue
            }
        }

        // Sort courses alphabetically by code for a stable sidebar.
        loadedCourses.sort { firstCourse, secondCourse in
            return firstCourse.code < secondCourse.code
        }
        return loadedCourses
    }

    /// Reads the course list and every course's settings from disk again,
    /// for a model NO WINDOW SHOWS — the assistant's and the MCP server's
    /// (GitHub #322).
    ///
    /// Those models are made once, when the assistant's window opens or the
    /// server starts, and a Save in Course Settings does not reach them:
    /// `followWrite` walks window models only, and the server is another
    /// process. So the assistant reads the settings at the moment of each
    /// call instead — which is what "act on the course as it is" means.
    ///
    /// Deliberately NOTHING else `reloadCourses()` does: no launcher refresh,
    /// no reference-course upkeep, no staging sweep, no `.merged_output`
    /// placement, no backup listing. Those are folder-level acts a tool call
    /// has no business re-triggering. And never on a window's model: its
    /// `CourseConfiguration` objects hold Course Settings' UNSAVED edits, and
    /// replacing them would throw those away — the guard makes that
    /// impossible rather than merely unlikely.
    func readCoursesAsSavedNow() {
        guard !WorkspaceModel.isShownInAWindow(self) else {
            return
        }
        guard let coursesDirectoryURL else {
            return
        }
        guard FileManager.default.fileExists(atPath: coursesDirectoryURL.path) else {
            return
        }
        do {
            courses = try WorkspaceModel.discoverCourses(in: coursesDirectoryURL)
        } catch {
            // The folder could not be listed at this moment. Keep what was
            // read before rather than reporting every course gone.
            return
        }
    }

    /// What was last found of the drives working folders are on, one answer
    /// for every window. A test hands in its own.
    @ObservationIgnored var driveLooks: DeployFolderLooks = DeployFolderLooks.workingFolderDrives

    /// What was last found of each course's materials. A test hands in its own.
    @ObservationIgnored var materialsLooks: MaterialsLooks = MaterialsLooks.shared

    /// Whether this window's folder is on a drive that is not connected, as
    /// the last look found it (#1068, ruling 225.5): every command that needs
    /// the folder is greyed meanwhile. Read by the folder the window has NOW,
    /// so a late answer about another folder says nothing here.
    var folderIsAway: Bool {
        guard let workspaceURL else {
            return false
        }
        return driveLooks.driveIsAway(ofFolder: workspaceURL.path)
    }

    /// Looks at the folder's drive again and returns at once, never waiting
    /// for the drive.
    func lookAtTheFoldersDrive() {
        guard let workspaceURL else {
            return
        }
        driveLooks.look(atFolder: workspaceURL.path)
    }

    /// The folder the list of courses on screen was read from.
    @ObservationIgnored var folderTheListIsOf: URL?

    /// A reading of the folder was asked for while its drive was away.
    @ObservationIgnored var readingIsOwed: Bool = false

    /// The folder's drive was found gone, or back (#1068, ruling 225.5): Edit
    /// ▸ Undo and Redo are judged again, and a folder whose list could not be
    /// read meanwhile is read once it is back.
    func theFoldersDriveWentOrCameBack() {
        UndoMenuReading.postFolderDriveChanged()
        if folderIsAway {
            return
        }
        if readingIsOwed || workspaceIsUnrecognized || workspaceCanBeInitialized {
            reloadCourses(keepingUnsavedEdits: true)
        }
        goOnWithTheStoppedCommand()
    }

    /// Whether this window's folder is still getting ready (#476): its tools
    /// being copied, or a copy that failed and has not been retried. Read
    /// straight off `ToolchainReadiness.shared` so every window and section
    /// window watching it updates together.
    var folderIsGettingReady: Bool {
        guard let workspaceURL else {
            return false
        }
        return ToolchainReadiness.shared.isGettingReady(workspaceURL)
    }

    /// The sentence a greyed Preview, Deploy or New Course shows as help.
    var folderReadinessReason: String? {
        guard let workspaceURL else {
            return nil
        }
        return ToolchainReadiness.shared.reasonToWait(workspaceURL)
    }

    /// Check Again's action (#873 R10m): marks the alert so that its
    /// closing, which the window runs after this action, looks again. It
    /// does not close the alert itself.
    func checkAgainWhenTheAlertCloses() {
        checksAgainWhenTheAlertCloses = true
    }

    /// The backup alert's closing (its binding's set(false), after any
    /// button's action). After Check Again it reads the working folder
    /// again exactly as File ▸ Reload Courses does, having forgotten for
    /// that one look which other computers' restores it has told of, so a
    /// restore still unfinished is said again in the same alert (Russell's
    /// answer of the night of 2026-12-07) and one that has finished shows
    /// its course.
    func closeBackupProblem() {
        let checksAgain: Bool = checksAgainWhenTheAlertCloses
        backupProblem = nil
        if checksAgain {
            restoresElsewhereAlreadyTold = []
            reloadCoursesFromTheMenu()
        }
    }

    /// File ▸ Reload Courses: the one routine reload that retries a
    /// toolchain copy that failed (#476), because the teacher asked.
    func reloadCoursesFromTheMenu() {
        if let workspaceURL {
            ToolchainReadiness.shared.forgetFailure(workspaceURL)
        }
        reloadCourses()
    }

    /// Whether this reading leaves its settles to a recovery of the Undo
    /// list under way (`UndoLaunchRecovery.recoveryAReadingWaitsFor`); if
    /// so, the folder is read once more when that recovery has ended
    /// (`readingAfterRecovery`). The reading made then starts no recovery
    /// of its own, so a step that is still not put back is never retried
    /// in a loop.
    ///
    /// That second reading happens only when it can show something new
    /// (#899 u7-10c, LOW 3 of the sweep of window int28): when the
    /// recovery settled a step, or when a reading left it a restore to
    /// settle.
    func leavesItsSettlesToARecovery(workingFolderAt root: URL) -> Bool {
        let restoring: URL = RestoreSwap.restoringFolder(root.appendingPathComponent("courses", isDirectory: true))
        let holdsARestore: Bool = FileManager.default.fileExists(atPath: restoring.path)
        if readingAfterRecovery != nil {
            if holdsARestore {
                aReadingLeftARestoreToRecovery = true
            }
            return true
        }
        if isTheReadingAfterRecovery {
            return false
        }
        let opening: Bool = opensTheFolderAtThisReading
        opensTheFolderAtThisReading = false
        guard let recovery = UndoLaunchRecovery.recoveryAReadingWaitsFor(workingFolderAt: root, opening: opening) else {
            return false
        }
        aReadingLeftARestoreToRecovery = holdsARestore
        let settledBefore: Int = UndoLaunchRecovery.settledSoFar
        readingAfterRecovery = Task { @MainActor [weak self] in
            await recovery.value
            guard let self else {
                return
            }
            self.readingAfterRecovery = nil
            let recoverySettledAStep: Bool = UndoLaunchRecovery.settledSoFar != settledBefore
            let readsAgain: Bool = recoverySettledAStep || self.aReadingLeftARestoreToRecovery
            self.aReadingLeftARestoreToRecovery = false
            if !readsAgain {
                return
            }
            self.isTheReadingAfterRecovery = true
            self.reloadCourses()
            self.isTheReadingAfterRecovery = false
        }
        return true
    }

    /// The reading after a recovery comes by itself while the window is in
    /// use (#899 u7-10c, MEDIUM 1 of the sweep of window int28), so a course
    /// whose Course Settings hold edits nobody saved keeps its own object,
    /// as `followWrite` leaves such a copy alone, while its folder is still
    /// there (it is among `loaded`); every other course is the one just
    /// read. A course whose folder is gone goes with it. The course in
    /// `folderReadAfresh` is the one just read, whatever was typed.
    static func keepingUnsavedEdits(
        of earlier: [Course], in loaded: [Course], exceptOf folderReadAfresh: String? = nil
    ) -> [Course] {
        var result: [Course] = []
        for course in loaded {
            if let folderReadAfresh, course.directoryURL.lastPathComponent == folderReadAfresh {
                result.append(course)
                continue
            }
            let path: String = FolderIdentity.canonicalPath(course.directoryURL.standardizedFileURL.path)
            var shown: Course = course
            for earlierCourse in earlier where earlierCourse.configuration.hasUnsavedChanges {
                let earlierPath: String = FolderIdentity.canonicalPath(earlierCourse.directoryURL.standardizedFileURL.path)
                if earlierPath == path {
                    shown = earlierCourse
                }
            }
            result.append(shown)
        }
        return result
    }

    /// Scans `<workspace>/courses/` for course folders containing a
    /// `course_config.json` and loads each one. `keepingUnsavedEdits`: a
    /// course whose settings hold edits nobody saved keeps its object, as
    /// after a recovery (the reading after an Edit ▸ Undo, #899 M4), all but
    /// the one in `folderReadAfresh`, which a restore has just replaced.
    func reloadCourses(
        keepingUnsavedEdits keepsUnsavedEdits: Bool = false, exceptOf folderReadAfresh: String? = nil
    ) {
        // A drive that is not connected says nothing about its courses: the
        // list stays, and is read when the drive is back (#1068).
        if folderIsAway && folderTheListIsOf == workspaceURL {
            readingIsOwed = true
            return
        }
        readingIsOwed = false
        folderTheListIsOf = nil
        let earlierCourses: [Course] = courses
        courses = []
        archivedItems = []
        workspaceProblem = nil
        refreshLaunchersIfNeeded()
        workspaceCanBeInitialized = false
        workspaceIsUnrecognized = false

        guard let workspaceURL else {
            return
        }

        let fileManager: FileManager = FileManager.default
        let previewScriptURL: URL = workspaceURL.appendingPathComponent("preview.sh")
        if !fileManager.fileExists(atPath: previewScriptURL.path) {
            // The drive may have gone unnoticed (a network drive says
            // nothing): once found gone, its return is heard.
            lookAtTheFoldersDrive()
            if folderIsEffectivelyEmpty(workspaceURL) {
                // A brand-new folder: offer to set it up rather than
                // presenting an error.
                workspaceCanBeInitialized = true
            } else {
                // Not a working folder: keep the picker up, no error —
                // its own guidance already says what to choose.
                workspaceIsUnrecognized = true
            }
            return
        }

        guard let coursesDirectoryURL else {
            return
        }
        if !fileManager.fileExists(atPath: coursesDirectoryURL.path) {
            workspaceProblem = "There are no courses in this folder yet. Click New Course to create your first one."
            return
        }

        // A replace of a reference course that did not finish (#572) is
        // settled FIRST, before the folder is listed, so a course renamed
        // back to its own folder is in the list this reading makes.
        for outcome in ReferenceReplacer.sweepLeftovers(inCoursesDirectory: coursesDirectoryURL) {
            ActivityTrail.note(
                .unfinishedReplaceOfAReferenceCoursePutRight, ReferenceReplacer.trailLine(for: outcome)
            )
        }
        // A restore that did not finish (#909) is settled here too, before
        // the listing, so a course put back as it was is in the list. Only
        // by a process with a window to say so in: an outside assistant's
        // server leaves it for the app, and with the settings moved out
        // first and in last the half-moved course reads as no course to it
        // meanwhile. Told once, in the backup alert's slot.
        //
        // Another computer's unfinished restore is never moved by here; while
        // its course has no settings here it is missing from the sidebar, so
        // that is said once per opening (the implementation review's I2).
        // What the settles say is ADDED to a problem already showing rather
        // than dropped (the review's M-e): the settle has already acted.
        //
        // While a recovery of the Undo list is under way (this launch's, or
        // one settling a step this Plantoir left part way here), it alone
        // settles: this reading leaves every settle to it and the folder is
        // read again once it has ended, so a course it put back is in the
        // list (#899 u7-10b).
        if !AssistMCPServer.isServing && !leavesItsSettlesToARecovery(workingFolderAt: workspaceURL) {
            let settlement: (said: [String], setAsideFolders: [URL]) =
                WholeCourseRestore.settleUnfinishedRestoresTelling(in: coursesDirectoryURL)
            let settledHere: [String] = settlement.said
            var said: [String] = settledHere
            let elsewhere: (said: [String], told: [String]) = WholeCourseRestore.unfinishedOnAnotherComputer(
                in: coursesDirectoryURL, alreadyTold: restoresElsewhereAlreadyTold
            )
            for sentence in elsewhere.said {
                said.append(sentence)
            }
            for staging in elsewhere.told {
                restoresElsewhereAlreadyTold.insert(staging)
            }
            // The likely cause (#873 R1m, Russell's ruling 1), said once,
            // after the last sentence, and only when this computer's own
            // settles said something: never for another computer's restore
            // alone (ruling 10).
            if !settledHere.isEmpty {
                said.append(RestoreWholeCourseWording.didNotFinishCause)
            }
            if !said.isEmpty {
                var shown: String = said.joined(separator: "\n\n")
                var title: String = RestoreWholeCourseWording.didNotFinishTitle
                if let showing = backupProblem {
                    shown = showing + "\n\n" + shown
                    title = backupProblemTitle
                }
                // Folders already carried by the alert this adds to stay
                // with it: setting backupProblem lets them go.
                var folders: [URL] = setAsideFoldersShown
                for folder in settlement.setAsideFolders {
                    folders.append(folder)
                }
                // Check Again is offered while the alert holds another
                // computer's sentence (#873 R10m), this reading's or the
                // alert's it adds to.
                let offersCheckAgainNow: Bool = offersCheckAgain || !elsewhere.said.isEmpty
                backupProblemTitle = title
                backupProblem = shown
                setAsideFoldersShown = folders
                offersCheckAgain = offersCheckAgainNow
            }
        }

        var entryURLs: [URL] = []
        do {
            entryURLs = try WorkspaceModel.listCoursesFolder(coursesDirectoryURL)
        } catch {
            workspaceProblem = "Could not read the courses folder: \(error.localizedDescription)"
            return
        }
        var loadedCourses: [Course] = WorkspaceModel.courses(among: entryURLs)
        if isTheReadingAfterRecovery || keepsUnsavedEdits {
            loadedCourses = WorkspaceModel.keepingUnsavedEdits(
                of: earlierCourses, in: loadedCourses, exceptOf: folderReadAfresh
            )
        }
        if keepsUnsavedEdits {
            // A kept copy shows the file under the keys nobody typed in
            // (#899 M4, the review's MEDIUM 1): the Undo's result is on
            // screen in this window too, the teacher’s typing kept. A file
            // that cannot be read leaves the copy as it was, as `followWrite`
            // does; the next reading reports it the usual way.
            for course in loadedCourses where course.configuration.hasUnsavedChanges {
                try? course.configuration.rebaseOnTheFile(url: course.configFileURL)
            }
        }
        courses = loadedCourses
        folderTheListIsOf = workspaceURL
        referenceShelf = ReferenceShelfStore.read(inCoursesDirectory: coursesDirectoryURL)
        // A reference course says it is frozen; this is what makes that still
        // true after a restore, after a second Mac has had the folder, or
        // after somebody marked a course by hand. Quiet and cheap when there
        // is nothing to do, which is every ordinary folder — it walks only
        // the courses that claim to be kept for reference.
        ReferenceCourseUpkeep.bringUpToDateInBackground(
            loadedCourses, inWorkingFolder: workspaceURL
        )
        // A reference course is built under a hidden name and renamed into
        // place as the last act, so an import the app never finished — a
        // quit, a crash, a power cut — leaves one of those behind. Nothing
        // can see it, so nothing would ever take it away. New Course and the
        // example course stage the same way (#899 U4c-7), and the record names
        // each for what it was (U4d-8).
        let swept: [ReferenceStaging.SweptLeftover] = ReferenceStaging.sweepLeftoversNamingEach(
            inCoursesDirectory: coursesDirectoryURL
        )
        for line in ReferenceStaging.trailLines(for: swept) {
            ActivityTrail.note(.unfinishedImportForReferenceTidiedAway, line)
        }
        // Not while this reading leaves its settles to a recovery (#899
        // u7-10b's review, L3): a course mid-restore may be absent from this
        // listing, and its built website would be cleared. The reading after
        // the recovery places them.
        if readingAfterRecovery == nil {
            placeBuiltSitesOutsideTheFolder(for: loadedCourses, everythingIn: entryURLs)
        }
        archivedItems = WorkspaceModel.findArchivedItems(in: coursesDirectoryURL)
        backupItems = WorkspaceModel.findBackupItems(in: coursesDirectoryURL)
        lookAtTheMaterials()
    }

    /// Points every course's `.merged_output` at this folder's builds folder,
    /// outside the working folder, and clears builds left behind by courses
    /// that are no longer here.
    ///
    /// Run whenever the courses are read rather than once, because a folder
    /// can gain a course at any time — and because the answer for a course
    /// that is already linked is one `readlink`, so asking often costs
    /// nothing. Done SYNCHRONOUSLY, before anything can act on the courses
    /// just loaded: the work is a rename within one volume, and a build
    /// started against a `.merged_output` that is about to move would be
    /// writing into a folder nothing will read again.
    ///
    /// The launchers carry the same rule in shell — `preview.sh`, `deploy.sh`
    /// and `setup.sh` each ensure the link before they build — because a
    /// teacher at the command line and a deploy scheduled with launchd have no
    /// app to do it for them. See `contracts/shared-rules.json` →
    /// `buildOutputLocation`, which is where the rule itself is written down.
    private func placeBuiltSitesOutsideTheFolder(for loadedCourses: [Course], everythingIn entryURLs: [URL]) {
        guard let workspaceURL else {
            return
        }
        // Test fixtures build their own folders and must not reach into the
        // real Application Support; the rule itself is tested directly.
        if isUnderUITest || WorkspaceModel.isRunningTests {
            return
        }
        // Every folder in `courses/`, not only the courses that LOADED. A
        // course whose `course_config.json` will not parse is skipped above,
        // and treating it as gone would throw away the built website of the
        // one course whose teacher is already having a bad morning.
        var codesPresent: [String] = []
        for entryURL in entryURLs {
            codesPresent.append(entryURL.lastPathComponent)
        }
        for course in loadedCourses {
            // Never out from under a running build. Moving a course's output
            // while a preview is writing into it would break that build on a
            // path the teacher can see working, and the courses are reloaded
            // at plenty of moments a preview is live. A course previewing now
            // is simply left until the next reload; the launchers ensure the
            // link before every build in any case.
            if previewIsRunning(forCourse: course.code) {
                continue
            }
            do {
                let outcome: BuildOutputLocation.Outcome = try BuildOutputLocation.ensureLink(
                    courseDirectory: course.directoryURL,
                    workingFolderURL: workspaceURL
                )
                if outcome == .migrated {
                    ActivityTrail.note(
                        .builtSiteMovedOutOfTheFolder,
                        BuildOutputLocation.trailLine(courseCode: course.code)
                    )
                }
            } catch {
                // Not fatal: the launchers try again before every build, and
                // a build with no link still writes a real folder in the old
                // place rather than failing.
                AppLog.interface.error("could not place \(course.code, privacy: .public)'s built site outside the working folder: \(error.localizedDescription, privacy: .public)")
            }
        }
        BuildOutputLocation.discardBuildsForMissingCourses(
            workingFolderURL: workspaceURL,
            courseCodesPresent: codesPresent,
            reportFilesInUse: ScriptRunner.reportFileNamesInUse()
        )
    }

    /// Whether any window is previewing a section of this course in this
    /// folder. Across windows, because the leases are shared.
    private func previewIsRunning(forCourse code: String) -> Bool {
        guard let workspaceURL else {
            return false
        }
        for lease in PreviewLeases.active {
            if lease.courseCode == code && FolderIdentity.isSameFolder(lease.folderPath, workspaceURL.path) {
                return true
            }
        }
        return false
    }

    /// The archived item matching a sidebar selection, if that is what is
    /// selected.
    var selectedArchivedItem: ArchivedItem? {
        guard case .archived(let identifier) = selection else {
            return nil
        }
        for item in archivedItems {
            if item.id == identifier {
                return item
            }
        }
        return nil
    }

    /// Brings an archived course or section back, then reloads so the
    /// sidebar shows it in its proper place.
    ///
    /// Returns at once: the work is done away from the main actor, and the
    /// course is held meanwhile. The task is for a test to wait for; nil when
    /// nothing was begun.
    @discardableResult
    func restore(_ item: ArchivedItem) -> Task<Void, Never>? {
        guard let coursesDirectoryURL, let workspacePath = workspaceURL?.path, !FolderRenameRun.quitIsGoingAhead else {
            return nil
        }
        // Never while a Rename folder of the course is under way, in any
        // window (#909, the review after the merge of `dev`, HIGH 1): a
        // section put back from Archived moves folders the rename is moving.
        if isRenamingAFolder(item.courseCode) {
            restoreProblem = CourseActivity.folderRenameIsUnderWay(course: item.courseCode)
            return nil
        }
        // Something of that name is there: it moves to Archived and the copy
        // takes its place, as when a backup is restored (#1162).
        if CourseRestorer.courseToMoveToArchived(item, courses: courses) != nil
            || CourseRestorer.sectionToMoveToArchived(item, courses: courses) != nil {
            return Task {
                await restoreOverWhatIsThere(item)
            }
        }
        if isBeingCopied(item.courseCode) || isBeingRestored(item.courseCode) {
            return nil
        }
        // Taken before the task, so that a second press finds it.
        CourseActivity.beginRestore(folderPath: workspacePath, courseCode: item.courseCode)
        return Task {
            await bringBack(item, coursesDirectoryURL: coursesDirectoryURL)
            CourseActivity.endRestore(folderPath: workspacePath, courseCode: item.courseCode)
        }
    }

    /// Restore for an archive with nothing of its name in the sidebar.
    private func bringBack(_ item: ArchivedItem, coursesDirectoryURL: URL) async {
        let folderName: String
        var materialsNews: MaterialsNews? = nil
        do {
            folderName = try await CourseRestorer.restore(
                item, coursesDirectoryURL: coursesDirectoryURL, courses: courses,
                tellingOfMaterials: { (news: MaterialsNews) in
                    materialsNews = news
                }
            )
        } catch let problem as CourseRestorer.Problem {
            if !stillShows(coursesDirectoryURL) {
                return
            }
            if case .folderInTheWay(let courseCode, let folder) = problem {
                sayAFolderIsInTheWay(problem.wordsForRestoreFromArchived, courseCode: courseCode, folder: folder)
                return
            }
            // Archived keeps the archive's own words (#785 night-1, review M1).
            restoreProblem = problem.wordsForRestoreFromArchived
            return
        } catch {
            if stillShows(coursesDirectoryURL) {
                restoreProblem = error.localizedDescription
            }
            return
        }
        // A whole course from Archived leaves the same line a backup's
        // restore does (#572 implementation review L5): it is how the
        // replacement a reference course's restore archived comes back.
        if item.sectionNumber == nil {
            ActivityTrail.note(
                .courseRestoredFromABackup,
                WorkspaceModel.restoredFromArchivedTrailLine(
                    item: item, landedIn: folderName, coursesDirectoryURL: coursesDirectoryURL
                )
            )
            BuildOutputLocation.markRestoredFromArchived(
                forWorkingFolder: coursesDirectoryURL.deletingLastPathComponent(), courseFolder: folderName
            )
        }
        if !stillShows(coursesDirectoryURL) {
            return
        }
        if let materialsNews {
            sayOfMaterials(
                [(course: item.courseCode, news: materialsNews)],
                title: RestoreWholeCourseWording.restoredTitle(course: item.courseCode)
            )
        }
        select(item, restoredIn: folderName)
    }

    /// Whether the window still shows the working folder a restore began in.
    /// The work is done away from the main actor, so the teacher may have
    /// opened another folder in this window meanwhile: then nothing is said,
    /// read or selected here (#1257).
    private func stillShows(_ coursesDirectoryURL: URL) -> Bool {
        return self.coursesDirectoryURL == coursesDirectoryURL
    }

    /// Reads the list again once a restore of `folderName` has ended. What is
    /// being typed in another course's Course Settings stays as it was typed;
    /// the course restored is shown as it is on the disk now (#1257).
    private func reloadAfterARestore(of folderName: String) {
        reloadCourses(keepingUnsavedEdits: true, exceptOf: folderName)
    }

    /// Says what became of the materials of courses that came back from
    /// Archived (ruling 378), when there is anything to say: in the alert that
    /// says what any restore kept, with Show in Finder beside OK.
    func sayOfMaterials(_ told: [(course: String, news: MaterialsNews)], title: String) {
        if told.isEmpty {
            return
        }
        var sentences: [String] = []
        var folders: [URL] = []
        for one in told {
            sentences.append(one.news.sentence)
            folders.append(one.news.folder)
        }
        backupProblemTitle = title
        backupProblem = sentences.joined(separator: "\n\n")
        // After `backupProblem`, whose change lets go of the folders.
        setAsideFoldersShown = folders
    }

    /// The same after an Undo or a Redo that brought courses back, in the
    /// first window on their folder.
    static func sayOfMaterials(
        _ told: [(course: String, news: MaterialsNews)], folderPath: String, in models: [WorkspaceModel] = windowModels
    ) {
        if told.isEmpty {
            return
        }
        var names: [String] = []
        for one in told {
            names.append(one.course)
        }
        for model in models {
            if let shownPath = model.undoMenuFolderPath, FolderIdentity.isSameFolder(shownPath, folderPath) {
                model.sayOfMaterials(told, title: RestoreWholeCourseWording.restoredTitle(courses: names))
                return
            }
        }
    }

    /// Restore for an archive whose course or section is there: that one is
    /// copied into Archived first, then the archive takes its place as ONE
    /// Undo step (#1162, rulings 211.14 and 213.1). Nothing is asked. Held
    /// and refused as `restoreBackup` is, which it is modelled on.
    func restoreOverWhatIsThere(_ item: ArchivedItem) async {
        guard let coursesDirectoryURL, let workspacePath = workspaceURL?.path, !FolderRenameRun.quitIsGoingAhead else {
            return
        }
        if isBeingCopied(item.courseCode) || isBeingRestored(item.courseCode) {
            return
        }
        CourseActivity.beginRestore(folderPath: workspacePath, courseCode: item.courseCode)
        defer { CourseActivity.endRestore(folderPath: workspacePath, courseCode: item.courseCode) }
        let archiveName: String = item.fileURL.lastPathComponent
        if let refused = wholeCourseRestoreRefusal(courseCode: item.courseCode, ownStaging: nil) {
            WholeCourseRestore.noteDidNotGoAhead(
                WholeCourseRestore.DidNotGoAhead.refused(refused.refusal), courseCode: item.courseCode,
                backupFileName: archiveName, asked: WholeCourseRestore.AskedWhen.beforeTheArchive
            )
            tell(refused, of: item)
            return
        }
        var archivedFirst: URL? = nil
        var restored: RestoreSwap.Restored? = nil
        do {
            let archiveBegan: Date = Date()
            if let current = CourseRestorer.courseToMoveToArchived(item, courses: courses) {
                if let shortfall = await WholeCourseRestore.spaceShortfall(
                    courseURL: current.directoryURL, zipURL: item.fileURL, coursesDirectoryURL: coursesDirectoryURL
                ) {
                    WholeCourseRestore.noteDidNotGoAhead(
                        WholeCourseRestore.DidNotGoAhead.notEnoughSpace, courseCode: item.courseCode,
                        backupFileName: archiveName,
                        detail: "about " + WholeCourseRestore.sizeText(shortfall) + " more needed"
                    )
                    if stillShows(coursesDirectoryURL) {
                        restoreProblem = CourseRestorer.Problem.notEnoughSpace(item.courseCode, shortfall).localizedDescription
                    }
                    return
                }
                let copy: URL = try await CourseArchiver.archiveCourse(current, coursesDirectoryURL: coursesDirectoryURL)
                archivedFirst = copy
                if refusedAfterTheCopy(item, in: coursesDirectoryURL) {
                    return
                }
                restored = try await CourseRestorer.restoreOverTheCourseThereOffTheMainActor(
                    item,
                    coursesDirectoryURL: coursesDirectoryURL,
                    archivedFirst: copy,
                    archiveBegan: archiveBegan,
                    beforeTheSwap: { (ownStaging: URL) throws in
                        if let refused = self.wholeCourseRestoreRefusal(
                            courseCode: item.courseCode, ownStaging: ownStaging, in: coursesDirectoryURL
                        ) {
                            WholeCourseRestore.noteDidNotGoAhead(
                                WholeCourseRestore.DidNotGoAhead.refused(refused.refusal), courseCode: item.courseCode,
                                backupFileName: archiveName, asked: WholeCourseRestore.AskedWhen.beforeTheSwap
                            )
                            throw CourseRestorer.Problem.refused(refused.sentence)
                        }
                    }
                )
            } else if let there = CourseRestorer.sectionToMoveToArchived(item, courses: courses) {
                if there.course.isKeptForReference {
                    throw ReferenceCourseIsFrozen(displayCode: there.course.displayCode)
                }
                let copy: URL = try await CourseArchiver.archivingSection(
                    there.section, of: there.course, coursesDirectoryURL: coursesDirectoryURL
                )
                if refusedAfterTheCopy(item, in: coursesDirectoryURL) {
                    return
                }
                let kept: CourseRestorer.LeftOutFoldersKept = try CourseRestorer.restoreOverTheSectionThere(
                    there.section, from: item, coursesDirectoryURL: coursesDirectoryURL
                )
                ActivityTrail.note(
                    .sectionRestored,
                    ActivityTrail.restoredASectionFromArchivedLine(
                        archiveFileName: archiveName, copyFileName: copy.lastPathComponent
                    ),
                    course: item.courseCode,
                    section: there.section
                )
                ActivityTrail.noteSectionRestoreKeptFiles(
                    keptAt: kept.keptAt, folders: kept.insideTheSection.count,
                    course: item.courseCode, section: there.section
                )
                if stillShows(coursesDirectoryURL) {
                    sayWhatArchivedLeftOut(kept, section: there.section, courseCode: item.courseCode)
                }
            } else {
                return
            }
        } catch let problem as CourseRestorer.Problem {
            if stillShows(coursesDirectoryURL) {
                restoreProblem = problem.wordsForRestoreFromArchived
                reloadAfterARestore(of: item.courseCode)
            }
            return
        } catch let stopped as MaterialsNotCopied {
            if !stillShows(coursesDirectoryURL) {
                return
            }
            say(stopped, title: RestoreWholeCourseWording.notRestoredTitle(course: item.courseCode), goingOnWith: {
                self.restore(item)
            })
            return
        } catch {
            if stillShows(coursesDirectoryURL) {
                restoreProblem = error.localizedDescription
                reloadAfterARestore(of: item.courseCode)
            }
            return
        }
        if item.sectionNumber == nil {
            ActivityTrail.note(
                .courseRestoredFromABackup,
                WorkspaceModel.restoredFromArchivedTrailLine(
                    item: item, landedIn: item.courseCode, archivedFirst: archivedFirst?.lastPathComponent,
                    coursesDirectoryURL: coursesDirectoryURL
                )
            )
            BuildOutputLocation.markRestoredFromArchived(
                forWorkingFolder: coursesDirectoryURL.deletingLastPathComponent(), courseFolder: item.courseCode
            )
        }
        if !stillShows(coursesDirectoryURL) {
            return
        }
        if let restored {
            sayWhatWasKept(restored, courseCode: item.courseCode)
        }
        select(item, restoredIn: item.courseCode)
    }

    /// The refusals asked again once the copy of what is there is made, for
    /// the reason `restoreBackup` gives. True when one applied and was told.
    private func refusedAfterTheCopy(_ item: ArchivedItem, in coursesDirectoryURL: URL) -> Bool {
        guard let refused = wholeCourseRestoreRefusal(
            courseCode: item.courseCode, ownStaging: nil, in: coursesDirectoryURL
        ) else {
            return false
        }
        WholeCourseRestore.noteDidNotGoAhead(
            WholeCourseRestore.DidNotGoAhead.refused(refused.refusal), courseCode: item.courseCode,
            backupFileName: item.fileURL.lastPathComponent, asked: WholeCourseRestore.AskedWhen.afterTheArchive
        )
        if stillShows(coursesDirectoryURL) {
            tell(refused, of: item)
            reloadAfterARestore(of: item.courseCode)
        }
        return true
    }

    /// Says a refusal of a restore from Archived: what an earlier restore
    /// left has a sheet of its own (#1163).
    private func tell(_ refused: (refusal: WholeCourseRestore.Refusal, sentence: String), of item: ArchivedItem) {
        if refused.refusal == .anEarlierRestoreDidNotFinish {
            restoreNotTidied = .archived(item)
        } else {
            restoreProblem = refused.sentence
        }
    }

    /// Says what a restore that worked kept, once, with Show in Finder beside
    /// OK (#1163): in the missing pictures' dialog when there is one, else in
    /// the backup alert.
    private func sayWhatWasKept(_ restored: RestoreSwap.Restored, courseCode: String) {
        if let report = PicturesMissingReport.after(restored, courseCode: courseCode) {
            picturesMissingAfterARestore = report
            return
        }
        guard let kept = WholeCourseRestore.sentenceForWhatWasKept(restored, courseCode: courseCode) else {
            return
        }
        backupProblemTitle = RestoreWholeCourseWording.restoredTitle(course: courseCode)
        backupProblem = kept
        // After `backupProblem`, whose change lets go of the folders.
        setAsideFoldersShown = keptFolders(of: restored)
    }

    /// Says where the folders Archived leaves out went, when the section that
    /// was replaced held one (#1162, ruling 217.2): in the backup alert, with
    /// Show in Finder beside OK. Said before the folder is read again, which
    /// adds to an alert that is showing and never replaces it.
    private func sayWhatArchivedLeftOut(_ kept: CourseRestorer.LeftOutFoldersKept, section: Int, courseCode: String) {
        guard let workspaceURL, let keptAt = kept.keptAt,
              let sentence = OneSectionRestoreWording.fromArchivedLeftOutKept(
                section: section, inside: kept.insideTheSection, keptAt: keptAt
              ) else {
            return
        }
        backupProblemTitle = OneSectionRestoreWording.fromArchivedTitle(section: section, course: courseCode)
        backupProblem = sentence
        // After `backupProblem`, whose change lets go of the folders.
        setAsideFoldersShown = [workspaceURL.appendingPathComponent(keptAt)]
    }

    /// Says that a folder with the course's name stopped a restore from
    /// Archived (#1162, ruling 217.3): in the backup alert, whose title is its
    /// own, with Show in Finder beside OK.
    private func sayAFolderIsInTheWay(_ sentence: String, courseCode: String, folder: URL) {
        backupProblemTitle = RestoreWholeCourseWording.folderInTheWayTitle(course: courseCode)
        backupProblem = sentence
        // After `backupProblem`, whose change lets go of the folders.
        setAsideFoldersShown = [folder]
    }

    /// The folders a restore kept files in, as the alert's Show in Finder
    /// shows them.
    private func keptFolders(of restored: RestoreSwap.Restored) -> [URL] {
        guard let workspaceURL else {
            return []
        }
        var folders: [URL] = []
        if let keptAt = restored.keptWhatWasReplacedAt {
            folders.append(workspaceURL.appendingPathComponent(keptAt))
        }
        if let keptAt = restored.keptWhatTheArchiveMayNotHoldAt {
            folders.append(workspaceURL.appendingPathComponent(keptAt))
        }
        if let folder = restored.materialsNews?.folder {
            folders.append(folder)
        }
        return folders
    }

    /// The sheet's Try Again (#1163): the same Restore, pressed again.
    func tryTheRestoreAgain() {
        guard let again = restoreNotTidied else {
            return
        }
        restoreNotTidied = nil
        switch again {
        case .backup(let item):
            startRestoring(item, section: nil)
        case .archived(let item):
            restore(item)
        }
    }

    /// Selects what a restore from Archived put back: a section in its
    /// course, or the course in the folder it came back in.
    private func select(_ item: ArchivedItem, restoredIn folderName: String) {
        selection = nil
        reloadAfterARestore(of: folderName)
        // Unfolded first: a selected row inside a shut course or a shut
        // reference group is a row nobody can see (Round 42 number 24).
        revealReferenceCourse(folderName: folderName)
        if let sectionNumber = item.sectionNumber {
            expandedCourseCodes.insert(item.courseCode)
            selection = SidebarSelection.section(item.courseCode, sectionNumber)
        } else {
            selection = SidebarSelection.course(folderName)
        }
    }

    /// The backup matching a sidebar selection, if that is what is
    /// selected.
    var selectedBackupItem: BackupItem? {
        guard case .backup(let identifier) = selection else {
            return nil
        }
        for item in backupItems {
            if item.id == identifier {
                return item
            }
        }
        return nil
    }

    /// Whether a copy of this course is being zipped right now (#351) — a
    /// backup, or the archive before a restore or a removal. While it is,
    /// Back Up Now, Restore and Remove for the course are greyed and refuse,
    /// and its preview cannot be started.
    func isBeingCopied(_ courseCode: String) -> Bool {
        guard let workspacePath = workspaceURL?.path else {
            return false
        }
        return CourseActivity.courseIsBeingCopied(folderPath: workspacePath, courseCode: courseCode)
    }

    /// Whether Restore… for a backup of this course waits: a copy of the
    /// course is being zipped (#351), or a Rename folder of it is under way
    /// in any window (#909, the review after the merge of `dev`, HIGH 1).
    /// While it is true the window's Restore… is disabled, the sidebar's and
    /// All Backups' right-click menus leave theirs out (#1014), and Course ▸ Restore from Backup… through the
    /// backup row's `structuralHold`; each restore also refuses at the click.
    /// It waits too while the materials of the course that is there, which is
    /// archived first, cannot be copied (#1257, ruling 384).
    func restoreOfABackupWaits(_ courseCode: String) -> Bool {
        return copyOrRemovalWaits(courseCode) || longChangeIsUnderWay(courseCode) || materialsHold(ofCourse: courseCode) != nil
            || FolderRenameRun.quitIsGoingAhead
    }

    /// Whether Restore for an archive of this course waits (#1162,
    /// `fromArchivedWaitsCases`): it can replace the course or the section
    /// that is there, so it waits, grey, for a preview, a deploy, a copy, a
    /// rename, another restore, an Undo and an outside session.
    func restoreFromArchivedWaits(_ courseCode: String) -> Bool {
        guard let workspacePath = workspaceURL?.path else {
            return false
        }
        if folderIsAway || FolderRenameRun.quitIsGoingAhead {
            return true
        }
        var facts: WholeCourseRestore.FromArchivedFacts = WholeCourseRestore.FromArchivedFacts()
        facts.busyHere = CourseActivity.courseIsBusy(folderPath: workspacePath, courseCode: courseCode)
        facts.longChange = longChangeIsUnderWay(courseCode) || isBeingCopied(courseCode)
        facts.undoing = isBeingUndone(courseCode)
        facts.heldByASession = revisingAssistant(courseCode) != nil
        return WholeCourseRestore.fromArchivedWaits(facts)
    }

    /// Whether Restore for this archive is grey, at every door: it waits, or
    /// it is a section whose course is not in the sidebar, or the course it
    /// replaces has materials that cannot be copied (#1257).
    func restoreFromArchivedWaits(_ item: ArchivedItem) -> Bool {
        return isASectionWithoutItsCourse(item) || materialsHold(onRestoring: item) != nil
            || restoreFromArchivedWaits(item.courseCode)
    }

    /// Whether Delete Archive is grey: the folder is away, or the archive's
    /// course is being restored, which reads the archive (#1257).
    func deleteArchiveWaits(_ item: ArchivedItem) -> Bool {
        return folderIsAway || isBeingRestored(item.courseCode)
    }

    /// Whether an archive is a section whose course is not in the sidebar
    /// (ruling 213.1): there is nothing to put it into, so its Restore is
    /// grey and the Archived page says which course to restore first.
    func isASectionWithoutItsCourse(_ item: ArchivedItem) -> Bool {
        if item.sectionNumber == nil {
            return false
        }
        for course in courses where course.code == item.courseCode {
            return false
        }
        return true
    }

    /// Whether an Undo or Redo of this copy is moving `section` of the course
    /// (nil: any part of it), in any window (#899 u7-12b). What would start
    /// work there is greyed meanwhile, with no line of its own: the move
    /// lasts a moment, and no sentence names it.
    func isBeingUndone(_ courseCode: String, section: Int? = nil) -> Bool {
        guard let workspacePath = workspaceURL?.path else {
            return false
        }
        return CourseActivity.sectionIsBeingUndone(folderPath: workspacePath, courseCode: courseCode, section: section)
    }

    /// Whether a Rename folder of this course is under way, in any window
    /// (#899 U4b). While it is, the course's Preview and Deploy are greyed
    /// and refuse, as for a copy being zipped.
    func isRenamingAFolder(_ courseCode: String) -> Bool {
        guard let workspacePath = workspaceURL?.path else {
            return false
        }
        return CourseActivity.courseIsRenamingAFolder(folderPath: workspacePath, courseCode: courseCode)
    }

    /// Whether this course is being restored from a backup, in any window
    /// (#899 u7-23; `CourseActivity.beginRestore`).
    func isBeingRestored(_ courseCode: String) -> Bool {
        guard let workspacePath = workspaceURL?.path else {
            return false
        }
        return CourseActivity.courseIsBeingRestored(folderPath: workspacePath, courseCode: courseCode)
    }

    /// Whether one of the long changes Plantoir shows as under way holds the
    /// course, in any window (#899 Round 16 ruling 1): a Rename folder or
    /// Rename Course of it, or a restore of it from a backup. Everything a
    /// rename greys is greyed while it is true.
    func longChangeIsUnderWay(_ courseCode: String) -> Bool {
        return isRenamingAFolder(courseCode) || isBeingRestored(courseCode) || isRenamingItsUnitWord(courseCode)
    }

    /// Whether Get Ready and the list of hidden pages have to wait for this
    /// course (`SubjectMenuRules.startOfYearGroupWaits`): the menu bar's item
    /// and the band's Review… (#991) are greyed by this one answer.
    func startOfYearGroupWaits(_ courseCode: String) -> Bool {
        guard let workspacePath = workspaceURL?.path else {
            return false
        }
        if folderIsAway {
            return true
        }
        return SubjectMenuRules.startOfYearGroupWaits(
            deploying: CourseActivity.courseIsBeingDeployed(folderPath: workspacePath, courseCode: courseCode),
            folderRenameUnderWay: longChangeIsUnderWay(courseCode) || isBeingUndone(courseCode)
        )
    }

    /// Whether the assistant's functions (Publish Pages… and the rest) have
    /// to wait for this section because something else is changing or copying
    /// it: another of them, a copy being zipped, a rename, a restore, or an
    /// Undo or Redo. A deploy is asked apart, since a press reads it afresh
    /// from disk (`SectionDetailView.verbMayRunNow`) and a drawing does not.
    func sectionIsHeld(_ courseCode: String, section: Int) -> Bool {
        return sectionVerbsIfMade?.isRunning == true
            || sectionIsBeingChanged(section, courseCode: courseCode)
            || isBeingCopied(courseCode)
            || longChangeIsUnderWay(courseCode)
            || isBeingUndone(courseCode, section: section)
    }

    /// Whether a section row's right-click menu leaves those functions out
    /// (#1014): while the section is held, or its course is being deployed by
    /// this app or another program (#1152).
    func sectionFunctionsWait(_ courseCode: String, section: Int) -> Bool {
        guard let workspacePath = workspaceURL?.path else {
            return false
        }
        return SubjectMenuRules.sectionFunctionsWait(
            deploying: CourseActivity.courseIsBeingDeployed(folderPath: workspacePath, courseCode: courseCode),
            copying: copyOrRemovalWaits(courseCode),
            verbIsRunning: sectionVerbsIfMade?.isRunning == true || sectionIsBeingChanged(section, courseCode: courseCode),
            heldByAChange: longChangeIsUnderWay(courseCode)
        )
    }

    /// Whether Back Up Now and Remove wait for this course: a copy of it is
    /// being zipped, an Undo or Redo is moving part of it, or the folder's
    /// drive is not connected (#1068). Asked by the
    /// row's right-click menu, which leaves them out, and the menu bar, which
    /// dims them (#1014).
    func copyOrRemovalWaits(_ courseCode: String) -> Bool {
        return folderIsAway || isBeingCopied(courseCode) || isBeingUndone(courseCode)
    }

    /// Whether a whole copy of the course can be made now: the same, and its
    /// materials can go into it (#1257, `backups.materials.greyed`). Back Up
    /// Now, and Remove Course, which archives it.
    func mayBeCopiedNow(_ courseCode: String) -> Bool {
        return !copyOrRemovalWaits(courseCode) && materialsHold(ofCourse: courseCode) == nil
    }

    /// Tells the menu bar what holds Back Up Now, Remove and the assistant's
    /// functions on this course, by the questions the rows' right-click menus
    /// ask (#1014). What waits for a Rename Folder waits for every long
    /// change, and for an Undo or Redo moving part of the course (#1067).
    func putTheHolds(of courseCode: String, into situation: inout SubjectMenuRules.Situation) {
        situation.copying = copyOrRemovalWaits(courseCode)
        situation.materialsHeld = materialsHold(ofCourse: courseCode) != nil
        situation.folderRenameUnderWay = longChangeIsUnderWay(courseCode) || isBeingUndone(courseCode)
    }

    /// Whether a Rename Unit Word of this course is under way, in any window
    /// (#899 u7-19c, Round 19 number 1): what a Rename folder greys is greyed
    /// meanwhile.
    func isRenamingItsUnitWord(_ courseCode: String) -> Bool {
        guard let workspacePath = workspaceURL?.path else {
            return false
        }
        return CourseActivity.courseIsRenamingItsUnitWord(folderPath: workspacePath, courseCode: courseCode)
    }

    /// The code a course is being renamed to, while its Rename Course is
    /// under way in any window (#899 pm-5), or nil: its sidebar line shows
    /// that code, greyed, with the small wheel after it.
    func courseRenameTarget(_ courseCode: String) -> String? {
        guard let workspacePath = workspaceURL?.path else {
            return nil
        }
        return CourseActivity.courseRenameTarget(folderPath: workspacePath, courseCode: courseCode)
    }

    /// Saves a copy of a whole course, then reloads so the Backups group
    /// shows it — opened, so the new row is visible feedback.
    ///
    /// Async since #351: the zip runs off the main actor, so the window keeps
    /// drawing while a course full of pictures is copied.
    func backUp(_ course: Course) async {
        guard let coursesDirectoryURL else {
            return
        }
        // One at a time: a second press while the first copy is zipping would
        // make a second full copy (#351). The menu item is greyed then too;
        // this is what catches every other way in.
        if isBeingCopied(course.code) {
            return
        }
        // Not while an Undo or Redo is moving any part of the course (#899
        // u7-12b): the copy would catch a half-moved section. It waits the
        // moment that lasts, then goes on.
        await CourseActivity.untilNoUndoMoveMeets(
            folderPath: coursesDirectoryURL.deletingLastPathComponent().path, courseCode: course.code, section: nil
        )
        if isBeingCopied(course.code) {
            return
        }
        do {
            try await CourseArchiver.backUpCourse(course, coursesDirectoryURL: coursesDirectoryURL, for: .teacherPressedBackUp)
        } catch let stopped as MaterialsNotCopied {
            // For the activity record: what is said has an alert of its own.
            _ = CourseArchiver.sentenceForAFailedBackUp(courseCode: course.code, error: stopped)
            say(stopped, title: MaterialsNotCopied.Wording.notBackedUpTitle(course: course.displayCode), goingOnWith: {
                Task { @MainActor in
                    await self.backUp(course)
                }
            })
            return
        } catch {
            let alert: (title: String, message: String) = CourseArchiver.alertForAFailedBackUpNow(
                courseCode: course.code, displayCode: course.displayCode, error: error
            )
            backupProblemTitle = alert.title
            backupProblem = alert.message
            return
        }
        isShowingBackups = true
        reloadCourses()
    }

    // MARK: - Renaming a course

    /// The course a rename would act on — the selected one, whether its own
    /// row or one of its sections is what is selected. A teacher who has
    /// clicked into Section 2 and presses Return means the course it belongs
    /// to; there is nothing else in a section's row to rename.
    /// **Never a course kept for reference**, from any route. The context
    /// menu already hid the item; the Edit menu (Course ▸ Rename since #457)
    /// and the Return key did not,
    /// and both set `renamingCourseCode` on a row that draws no editing
    /// field — so nothing appeared to happen AND the code was never cleared,
    /// which left Return-to-rename dead for every other course in the window
    /// until it was closed.
    var courseThatCanBeRenamed: Course? {
        guard let course = selectedCourse, !course.isKeptForReference else {
            return nil
        }
        return course
    }

    /// Why the selected course cannot be renamed right now, or nil when it
    /// can be.
    ///
    /// Renaming moves the folder a preview is serving out of and a publish
    /// is reading, so it waits for both — the same rule "Add Section…"
    /// follows, worded the same way so the two read as one idea rather than
    /// as two coincidences.
    var renameIsUnavailableReason: String? {
        guard let course = courseThatCanBeRenamed else {
            return nil
        }
        guard let workspaceURL else {
            return nil
        }
        return CourseActivity.structuralHoldReason(
            folderPath: workspaceURL.path,
            courseCode: course.code,
            revisedElsewhere: isRevisedElsewhere(course.code),
            revisingAssistant: revisingAssistant(course.code)
        )
    }

    /// Whether the snapshot says another program's Claude, Codex or GitHub Copilot session holds this
    /// course (#458).
    func isRevisedElsewhere(_ courseCode: String) -> Bool {
        return coursesRevisedElsewhere.contains(courseCode.uppercased())
    }

    /// The snapshot's words for who holds this course (#783), or nil.
    func revisingAssistant(_ courseCode: String) -> String? {
        return assistantsRevisingElsewhere[courseCode.uppercased()]
    }

    /// Re-reads which courses another program's Claude, Codex or GitHub Copilot session holds (#458).
    /// Assigned only when the answer changed, so an unchanged folder does not
    /// redraw every row that reads it.
    func refreshCoursesRevisedElsewhere() {
        var held: Set<String> = []
        var named: [String: String] = [:]
        if let workspacePath = workspaceURL?.path {
            for course in courses {
                if let assistant = CourseActivity.revisingAssistant(folderPath: workspacePath, courseCode: course.code) {
                    held.insert(course.code.uppercased())
                    named[course.code.uppercased()] = assistant
                }
            }
        }
        if held != coursesRevisedElsewhere {
            coursesRevisedElsewhere = held
        }
        if named != assistantsRevisingElsewhere {
            assistantsRevisingElsewhere = named
        }
    }

    /// The sentence a structural act is refused with at the click (#458):
    /// a Claude, Codex or GitHub Copilot session open on the course elsewhere is said as itself, and
    /// anything else this process is doing keeps the sentence it had.
    ///
    /// `whenTheUnitWordIsRenamed` is the act's own sentence for a Rename Unit
    /// Word of the course under way in any window (#899 u7-19d, Round 19
    /// number 1); nil for a caller that asks the rename itself, first.
    ///
    /// `waitsForAnyDeploy` is Rename's and Add Section's (#1152, ruling
    /// 209.19): another program's deploy of the course refuses too, read from
    /// disk now, for a deploy that began after the item was drawn.
    func structuralRefusal(
        courseCode: String, act: String, whenBusy: String, whenTheUnitWordIsRenamed: String? = nil,
        waitsForAnyDeploy: Bool = false
    ) -> String? {
        guard let workspacePath = workspaceURL?.path else {
            return nil
        }
        if let whenTheUnitWordIsRenamed,
           CourseActivity.anotherChangeHoldsTheCourse(folderPath: workspacePath, courseCode: courseCode) {
            return whenTheUnitWordIsRenamed
        }
        // A Rename folder of the course under way in any window (#899 U4b):
        // said as itself, since `whenBusy` names a preview or a deploy.
        if CourseActivity.courseIsRenamingAFolder(folderPath: workspacePath, courseCode: courseCode) {
            return CourseActivity.folderRenameIsUnderWay(course: courseCode)
        }
        if CourseActivity.courseIsBusy(folderPath: workspacePath, courseCode: courseCode) {
            return whenBusy
        }
        if waitsForAnyDeploy
            && CourseActivity.courseIsBeingDeployedAtThePress(folderPath: workspacePath, courseCode: courseCode) {
            return whenBusy
        }
        let holder: String? = CourseActivity.revisingAssistant(folderPath: workspacePath, courseCode: courseCode)
        refreshCoursesRevisedElsewhere()
        if let holder {
            return AssistWording.sessionIsRevisingTheCourse(course: courseCode, then: act, assistant: holder)
        }
        return nil
    }

    /// An alert a Revise item answers a click with when it may not open.
    struct ReviseRefusal: Equatable {

        // MARK: - Stored properties

        let title: String
        let message: String
    }

    /// Why a Revise item may not open a session on this course NOW, read from
    /// disk at the click (#458) — the guarantee behind the greyed menu, since
    /// a session can start between the menu opening and the click. Nil when
    /// it may.
    ///
    /// Each cause is said as itself: a Claude, Codex or GitHub Copilot session open elsewhere (all
    /// three items), or the in-app assistant open on this course (the two
    /// doors only).
    func reviseRefusal(
        item: CourseActivity.ReviseItem,
        courseCode: String,
        sectionNumber: Int?
    ) -> ReviseRefusal? {
        guard let workspacePath = workspaceURL?.path else {
            return nil
        }
        let holder: String? = CourseActivity.revisingAssistant(folderPath: workspacePath, courseCode: courseCode)
        refreshCoursesRevisedElsewhere()
        let title: String = AssistWording.courseIsAlreadyBeingRevised(course: courseCode)
        if let holder {
            return ReviseRefusal(title: title, message: AssistWording.finishTheSessionFirst(assistant: holder))
        }
        // The local item's one-window rule is the menu's alone, as it was
        // before #458: the window it would open names the one already open.
        if item == .localAssistant {
            return nil
        }
        guard let reason = CourseActivity.reviseUnavailableReason(
            item: item,
            folderPath: workspacePath,
            courseCode: courseCode,
            sectionNumber: sectionNumber,
            revisedElsewhere: false,
            active: AssistActivity.active
        ) else {
            return nil
        }
        return ReviseRefusal(title: title, message: reason + ".")
    }

    /// Puts the selected course's sidebar row into edit mode.
    ///
    /// Silent when there is no course selected or it is busy: the menu item
    /// is disabled in both cases, and a Return key that did something
    /// half-way would be worse than one that does nothing.
    ///
    /// A course the Filter box hides has no row to hold the field, and the
    /// menu still acts on it (ruling 213.10, #1164): the box is cleared, so
    /// the row comes back with its field.
    func beginRenamingSelectedCourse() {
        guard let course = courseThatCanBeRenamed else {
            return
        }
        if renameIsUnavailableReason != nil || folderIsAway {
            return
        }
        if !courseRowIsInTheList(course.code) {
            filterText = ""
        }
        renamingCourseCode = course.code
    }

    /// Changes a course's code and brings the sidebar with it — after the
    /// two things that can stand in the way.
    ///
    /// The busy check is made AGAIN here, not only when editing began: a
    /// preview can start while the field is open, and the check that matters
    /// is the one nearest the folder being moved. The Obsidian check turns
    /// the rename into a QUESTION rather than doing it, because putting it
    /// right means closing an application the teacher is using.
    @discardableResult
    func rename(_ course: Course, to requestedCode: String) -> Task<Void, Never>? {
        guard coursesDirectoryURL != nil else {
            return nil
        }
        // A Rename Unit Word of the course, in any window (#899 u7-19c,
        // Round 19 number 1): greyed first, refused here when the click beat
        // the grey, since the course rename moves the folder its swaps name.
        // A change of the whole course outside Undo the same (#1070).
        if isRenamingItsUnitWord(course.code)
            || CourseActivity.courseIsChangingOutsideUndo(folderPath: course.workingFolderPath, courseCode: course.code) {
            renamingCourseCode = nil
            renameProblem = CourseRenamer.CouldNotRename(
                course: course, requestedCode: requestedCode,
                stopped: CourseRenameStopped(course: course, cause: .anotherChange(listIsBusy: false))
            )
            return nil
        }
        // A Claude, Codex or GitHub Copilot session open on the course elsewhere holds it too (#458):
        // the rename moves the folder that session is writing into.
        if let refusal = structuralRefusal(
            courseCode: course.code,
            act: "rename",
            whenBusy: "\(course.code) is previewing or deploying right now. Stop that first, then rename.",
            waitsForAnyDeploy: true
        ) {
            renamingCourseCode = nil
            renameProblem = CourseRenamer.CouldNotRename(course: course, message: refusal)
            return nil
        }

        // Only when the folder is actually going to move. Retyping the same
        // code changes nothing on disk, so it has nothing to ask about.
        let newCode: String = CourseCodeRule.normalized(requestedCode)
        if !newCode.isEmpty && newCode != course.code {
            let openVaultPaths: [String] = lookForOpenVaults()
            if FolderActions.openVaultWouldBeStranded(
                byMoving: course.directoryURL.path, openVaultPaths: openVaultPaths
            ) {
                renamingCourseCode = nil
                obsidianRenameRequest = CourseRenamer.ObsidianRequest(
                    course: course,
                    requestedCode: requestedCode,
                    openVaultPaths: openVaultPaths
                )
                return nil
            }
        }

        return Task {
            if let problem = await performRename(course, to: requestedCode) {
                renameProblem = problem
            }
        }
    }

    /// Try Again, on a rename that was stopped: the same rename from the
    /// start, with the name already typed (ruling 227.6). Whatever can stand
    /// in its way is looked at again, so Obsidian may be asked about again.
    @discardableResult
    func tryTheRenameAgain() -> Task<Void, Never>? {
        guard let problem = renameProblem, let requestedCode = problem.requestedCode else {
            return nil
        }
        renameProblem = nil
        // The course as the list has it now, which may have been read again
        // while the message was up.
        var course: Course = problem.course
        for listedCourse in courses where listedCourse.code == problem.course.code {
            course = listedCourse
        }
        return rename(course, to: requestedCode)
    }

    /// Why what has been typed into a course's rename field cannot be used,
    /// or nil when it can — the same rule the New Course wizard asks, in the
    /// short words a sidebar row has room for.
    ///
    /// ONE function for both halves of the field: the reason drawn under it,
    /// and Return's refusal in `renameFromTheField`. Two copies of this
    /// check could drift until the field showed no problem and still beeped,
    /// or showed one and renamed anyway.
    func renameFieldProblem(_ course: Course, typed text: String) -> String? {
        var existingCodes: [String] = []
        for existingCourse in courses {
            existingCodes.append(existingCourse.code)
        }
        return CourseCodeRule.shortProblem(text, existingCodes: existingCodes, currentCode: course.code)
    }

    /// Return in the rename field. False — and nothing changes — when the
    /// code cannot be used: its reason is already under the field, so it is
    /// not raised again as an alert, and the field stays open for another
    /// try. True when the rename was handed on to `rename(_:to:)`, which
    /// still has its own reasons to stop (a preview, an open Obsidian).
    ///
    /// A model function rather than a line in the field so a test can press
    /// Return without the window: #293 was a test that waited for the
    /// window instead, and lost the field to a focus change on the way.
    func renameFromTheField(_ course: Course, typed text: String) -> Bool {
        if renameFieldProblem(course, typed: text) != nil {
            return false
        }
        rename(course, to: text)
        return true
    }

    /// Closes Obsidian, renames, and opens the vaults again — the answer to
    /// the question `rename` asked, through `closingObsidian`.
    ///
    /// If the rename fails, the vaults still open again — where they were.
    /// Closing somebody's editor and then not reopening it because a
    /// separate thing went wrong would be the worst of both.
    func renameClosingObsidian(
        _ request: CourseRenamer.ObsidianRequest,
        calls: ObsidianCalls = ObsidianCalls.real
    ) async {
        let oldPath: String = request.course.directoryURL.path
        var newPath: String = oldPath
        if let coursesDirectoryURL {
            newPath = coursesDirectoryURL
                .appendingPathComponent(CourseCodeRule.normalized(request.requestedCode)).path
        }
        var problem: CourseRenamer.CouldNotRename?
        await WorkspaceModel.closingObsidian(
            from: oldPath,
            after: .movedTo(newPath),
            openVaultPaths: request.openVaultPaths,
            calls: calls
        ) {
            problem = await performRename(request.course, to: request.requestedCode)
            return problem == nil && coursesDirectoryURL != nil
        }
        // Said once the vaults are open again, so Try Again finds Obsidian as
        // the teacher had it.
        if let problem {
            renameProblem = problem
        }
    }

    /// The three things done to Obsidian around a step that moves a
    /// course's folder or takes it away, as values so a test can stand in
    /// for each (the suite never quits or opens the real Obsidian).
    struct ObsidianCalls {

        // MARK: - Stored properties

        /// Quits Obsidian and waits until it has gone.
        var quit: () async -> Void

        /// Writes Obsidian's list of vaults with every vault under the
        /// first folder moved to the second.
        var repoint: (String, String) -> Void

        /// Opens these vaults, in order: the last is left in front.
        var reopen: ([String]) -> Void

        /// Whether Obsidian is still running, asked after the quit by an
        /// Undo or Redo (#899 u7-25).
        var isStillRunning: () -> Bool = { () -> Bool in false }

        // MARK: - Computed properties

        static var real: ObsidianCalls {
            return ObsidianCalls(
                quit: {
                    await FolderActions.quitObsidianAndWait()
                },
                repoint: { (oldFolder: String, newFolder: String) in
                    FolderActions.repointVaults(under: oldFolder, to: newFolder)
                },
                reopen: { (vaultPaths: [String]) in
                    FolderActions.reopenVaults(vaultPaths)
                },
                isStillRunning: { () -> Bool in
                    return FolderActions.obsidianIsRunning
                }
            )
        }
    }

    /// Closes Obsidian, takes the act, and opens the vaults again: the
    /// rename's sequence, which an Undo or Redo that moves a course's folder
    /// or takes it away also takes (#899 U4d-6b; the Edit menu, U7, passes
    /// the step as `act` once `UndoObsidianHold` has asked and the teacher
    /// said yes).
    ///
    /// Obsidian is quit BEFORE the folder moves and the registry is written
    /// afterwards, both for the same reason: a running Obsidian holds its
    /// vault list in memory and writes it back out when it exits, so a
    /// registry edited underneath it is simply lost.
    ///
    /// `act` answers whether it did what it set out to. Only then are the
    /// vaults repointed, and only to a place the folder moved to. Every
    /// vault opens again either way, where it is now: a folder taken out
    /// leaves its own vaults out, and the moved folder's vaults open last so
    /// the course the teacher was just working on is the one in front.
    ///
    /// `stopIfStillRunning` (an Undo or Redo, #899 u7-25, Round 28 number
    /// 4): Obsidian still running after the quit takes no act, repoints and
    /// reopens nothing, and answers false. The forward rename keeps its own
    /// behaviour. Answers whether the act was taken.
    @discardableResult
    static func closingObsidian(
        from oldPath: String,
        after: UndoObsidianHold.FolderAfter,
        openVaultPaths: [String],
        calls: ObsidianCalls = ObsidianCalls.real,
        stopIfStillRunning: Bool = false,
        act: () async -> Bool
    ) async -> Bool {
        await calls.quit()

        if stopIfStillRunning && calls.isStillRunning() {
            return false
        }

        let actWorked: Bool = await act()

        var movedTo: String? = nil
        if actWorked, case .movedTo(let newPath) = after {
            calls.repoint(oldPath, newPath)
            movedTo = newPath
        }

        var others: [String] = []
        var moved: [String] = []
        for vaultPath in openVaultPaths {
            let wasInTheFolder: Bool = FolderActions.openVaultWouldBeStranded(
                byMoving: oldPath, openVaultPaths: [vaultPath]
            )
            if !wasInTheFolder || !actWorked {
                others.append(vaultPath)
            } else if let movedTo {
                moved.append(FolderActions.path(vaultPath, movedFrom: oldPath, to: movedTo))
            }
            // Otherwise the folder was taken out: its vault is not opened.
        }
        calls.reopen(others + moved)
        return true
    }

    /// The rename itself, once nothing is in the way. Awaited, never held
    /// on the main actor (#899 pm-5): the field gives way in the same turn
    /// as `CourseRenamer.rename` claims the course, so the line goes from
    /// the field straight to the typed code with its wheel, and back to the
    /// course under its new code on the rename's own answer. Answers why it
    /// could not go ahead, for the caller to say; nil when it did.
    private func performRename(_ course: Course, to requestedCode: String) async -> CourseRenamer.CouldNotRename? {
        guard let coursesDirectoryURL else {
            return nil
        }
        renamingCourseCode = nil

        var existingCodes: [String] = []
        for existingCourse in courses {
            existingCodes.append(existingCourse.code)
        }

        let previousCode: String = course.code
        do {
            let outcome: CourseRenamer.Outcome = try await CourseRenamer.rename(
                course,
                to: requestedCode,
                coursesDirectoryURL: coursesDirectoryURL,
                existingCodes: existingCodes
            )
            renamingCourseCode = nil
            if outcome.newCode != previousCode {
                followRename(from: previousCode, to: outcome.newCode)
            }
            reloadCourses()
            renameNotice = CourseRenamer.noticeAfterRenaming(outcome)
            return nil
        } catch let stopped as CourseRenameStopped {
            renamingCourseCode = nil
            return CourseRenamer.CouldNotRename(course: course, requestedCode: requestedCode, stopped: stopped)
        } catch {
            renamingCourseCode = nil
            return CourseRenamer.CouldNotRename(course: course, message: error.localizedDescription)
        }
    }

    /// A teacher has gone to this row, or left it: a section's last deploy
    /// is seen (#1089, `SectionVisits`). Any other row is nothing.
    func noteTheSectionSeen(_ row: SidebarSelection?) {
        guard let workspaceURL, case .section(let code, let sectionNumber) = row else {
            return
        }
        for course in courses where course.code == code {
            SectionVisits.shared.noteSeen(folder: workspaceURL, course: course, sectionNumber: sectionNumber)
        }
    }

    /// Keeps the sidebar pointing at what it was pointing at: the same row
    /// selected and the same disclosure triangle open, under the new code.
    ///
    /// Without this a rename looks like a deletion followed by an unrelated
    /// course appearing — the selection empties, the detail pane clears, and
    /// the sections the teacher had unfolded fold themselves back up.
    private func followRename(from previousCode: String, to newCode: String) {
        if let workspaceURL {
            for course in courses where course.code == previousCode {
                SectionVisits.shared.followRename(
                    folder: workspaceURL, from: previousCode, to: newCode, sectionNumbers: course.sectionNumbers
                )
            }
        }
        if expandedCourseCodes.contains(previousCode) {
            expandedCourseCodes.remove(previousCode)
            expandedCourseCodes.insert(newCode)
        }
        switch selection {
        case .course(let code):
            if code == previousCode {
                selection = SidebarSelection.course(newCode)
            }
        case .section(let code, let sectionNumber):
            if code == previousCode {
                selection = SidebarSelection.section(newCode, sectionNumber)
            }
        default:
            break
        }
    }

    /// The tests' seam (#899 u7-23): run once the restore's record is
    /// written, so a test reads every window's greyed items while the
    /// restore is under way, without a wait. Nil in the app.
    static var whileAWholeCourseRestoreIsUnderWayForTests: ((String) -> Void)? = nil

    /// Starts the restore the teacher answered the question with: the section,
    /// or the whole course when `sectionNumber` is nil. The backup is in use
    /// from the press, so the limit on backup space (#1063) cannot take it
    /// between the question closing and the restore beginning.
    func startRestoring(_ item: BackupItem, section sectionNumber: Int?) {
        BackupsInUse.begin(item.fileURL)
        Task {
            if let sectionNumber {
                await restoreOneSection(sectionNumber, from: item)
            } else {
                await restoreBackup(item)
            }
            BackupsInUse.end(item.fileURL)
        }
    }

    /// Puts a backed-up course back in place of the current one. The
    /// current version is ARCHIVED first — even a restore has an undo —
    /// and the backup itself stays until the teacher deletes it.
    ///
    /// Async since #351: that archive is a zip, and it runs off the main
    /// actor.
    ///
    /// Since #909 the restore is staged (`CourseRestorer.restoreBackup`), and
    /// this function holds it: a course-wide `build` lease from the click
    /// until the restore has happened or stopped, so another program's build
    /// of the course declines and a publish set for later waits; the
    /// refusals asked before the archive, after it, and immediately before
    /// the swap (`wholeCourseRestoreRefusal`); and the free space asked
    /// before the archive, which is written to the same disk.
    func restoreBackup(_ item: BackupItem) async {
        BackupsInUse.begin(item.fileURL)
        defer {
            BackupsInUse.end(item.fileURL)
        }
        guard let coursesDirectoryURL, let workspacePath = workspaceURL?.path, !FolderRenameRun.quitIsGoingAhead else {
            return
        }
        if isBeingCopied(item.courseCode) {
            return
        }
        // This folder's, whatever the window shows once the work begins.
        let coursesHere: [Course] = courses
        // Taken first, then looked past (take, then check), so this restore
        // and another program's build cannot both go ahead.
        CourseActivity.beginRestore(folderPath: workspacePath, courseCode: item.courseCode)
        defer { CourseActivity.endRestore(folderPath: workspacePath, courseCode: item.courseCode) }
        if let whileUnderWay = WorkspaceModel.whileAWholeCourseRestoreIsUnderWayForTests {
            whileUnderWay(item.courseCode)
        }
        // A Claude, Codex or GitHub Copilot session open on the course elsewhere holds a restore too
        // (#458): it replaces the pages that session is changing.
        if let refused = wholeCourseRestoreRefusal(courseCode: item.courseCode, ownStaging: nil) {
            WholeCourseRestore.noteDidNotGoAhead(
                WholeCourseRestore.DidNotGoAhead.refused(refused.refusal), courseCode: item.courseCode,
                backupFileName: item.fileURL.lastPathComponent, asked: WholeCourseRestore.AskedWhen.beforeTheArchive
            )
            if refused.refusal == .anEarlierRestoreDidNotFinish {
                restoreNotTidied = .backup(item)
                return
            }
            backupProblemTitle = BackupProblemTitle.restoring(item.courseCode)
            backupProblem = refused.sentence
            return
        }
        var liveCourseURL: URL? = coursesDirectoryURL.appendingPathComponent(item.courseCode)
        if let candidate = liveCourseURL, !FileManager.default.fileExists(atPath: candidate.path) {
            liveCourseURL = nil
        }
        if let shortfall = await WholeCourseRestore.spaceShortfall(
            courseURL: liveCourseURL, zipURL: item.fileURL, coursesDirectoryURL: coursesDirectoryURL
        ) {
            WholeCourseRestore.noteDidNotGoAhead(
                WholeCourseRestore.DidNotGoAhead.notEnoughSpace, courseCode: item.courseCode,
                backupFileName: item.fileURL.lastPathComponent,
                detail: "about " + WholeCourseRestore.sizeText(shortfall) + " more needed"
            )
            if stillShows(coursesDirectoryURL) {
                backupProblemTitle = BackupProblemTitle.restoring(item.courseCode)
                backupProblem = CourseRestorer.Problem.notEnoughSpace(item.courseCode, shortfall).localizedDescription
            }
            return
        }
        do {
            // Archive WITHOUT removing: the restore replaces the course's
            // contents in place, so Obsidian's file watcher — anchored to
            // the course folder, which is the vault — keeps up instead of
            // showing stale files until the vault is reopened.
            var archiveURL: URL?
            // The moment the archive begins: a file of the course written
            // after it may not be in the archive, so the restore keeps it
            // rather than removing it with the copy it sets aside.
            let archiveBegan: Date = Date()
            for course in coursesHere {
                if course.code == item.courseCode {
                    archiveURL = try await CourseArchiver.archiveCourse(
                        course, coursesDirectoryURL: coursesDirectoryURL
                    )
                }
            }
            // Asked AGAIN after the zip (#351). It runs off the main actor
            // and can take a minute, and a preview or publish started during
            // it would have the course replaced under it — the case the check
            // above exists to refuse. The archive stays: it is a copy of the
            // course as it is, and harmless.
            if let refused = wholeCourseRestoreRefusal(
                courseCode: item.courseCode, ownStaging: nil, in: coursesDirectoryURL
            ) {
                WholeCourseRestore.noteDidNotGoAhead(
                    WholeCourseRestore.DidNotGoAhead.refused(refused.refusal), courseCode: item.courseCode,
                    backupFileName: item.fileURL.lastPathComponent, asked: WholeCourseRestore.AskedWhen.afterTheArchive
                )
                if stillShows(coursesDirectoryURL) {
                    backupProblemTitle = BackupProblemTitle.restoring(item.courseCode)
                    backupProblem = refused.sentence
                    reloadAfterARestore(of: item.courseCode)
                }
                return
            }
            // And a third time, once the backup is unpacked and checked and
            // immediately before anything moves (#909 plan review, M3): the
            // unpack takes seconds on a slow disk, minutes from a backup the
            // cloud has to download first.
            let restored: RestoreSwap.Restored = try await CourseRestorer.restoreBackupOffTheMainActor(
                item,
                coursesDirectoryURL: coursesDirectoryURL,
                archiveURL: archiveURL,
                archiveBegan: archiveURL == nil ? nil : archiveBegan,
                beforeTheSwap: { (ownStaging: URL) throws in
                    // This restore's own record is written by now: it is
                    // passed so the refusal counts every record but it (the
                    // implementation review's W1).
                    if let refused = self.wholeCourseRestoreRefusal(
                            courseCode: item.courseCode, ownStaging: ownStaging, in: coursesDirectoryURL
                        ) {
                        WholeCourseRestore.noteDidNotGoAhead(
                            WholeCourseRestore.DidNotGoAhead.refused(refused.refusal), courseCode: item.courseCode,
                            backupFileName: item.fileURL.lastPathComponent, asked: WholeCourseRestore.AskedWhen.beforeTheSwap
                        )
                        throw CourseRestorer.Problem.refused(refused.sentence)
                    }
                }
            )
            // The built site went with the pages it was built from, inside
            // the restore and BEFORE its swap since #909 (the reason is
            // `CourseRestorer.restoreSection`'s: the restored files carry the
            // timestamps they had when they were backed up, which can be
            // OLDER than the site built since). The kept copies of
            // geogebra.org sketches stay (#789). The records of renames
            // under way are cleared by the restorer itself, after the
            // restore has happened.
            //
            // One line for every whole-course restore (#572): it is how a
            // replaced reference course comes back, and until then nothing on
            // the trail said a course had been put back at all.
            ActivityTrail.note(
                .courseRestoredFromABackup,
                WorkspaceModel.restoredTrailLine(
                    item: item,
                    archiveFileName: archiveURL?.lastPathComponent,
                    coursesDirectoryURL: coursesDirectoryURL
                )
            )
            // What it kept is said once, where it is (the fix review's
            // I-b: a course folder no archive was made of went to a folder
            // nothing listed or named).
            // Pictures it could not find are shown in a dialog of their own,
            // one row each, with the kept sentences inside it: one dialog,
            // never the backup alert as well (#785 pm-3, round 5 Q4).
            if stillShows(coursesDirectoryURL) {
                sayWhatWasKept(restored, courseCode: item.courseCode)
            }
        } catch let stopped as MaterialsNotCopied {
            if !stillShows(coursesDirectoryURL) {
                return
            }
            say(stopped, title: RestoreWholeCourseWording.notRestoredTitle(course: item.courseCode), goingOnWith: {
                self.startRestoring(item, section: nil)
            })
            return
        } catch {
            if !stillShows(coursesDirectoryURL) {
                return
            }
            if let unreadable = WorkspaceModel.backupCouldNotBeOpenedMessage(error, courseCode: item.courseCode) {
                backupProblemTitle = RestoreWholeCourseWording.backupCouldNotBeOpenedTitle
                backupProblem = unreadable
            } else {
                backupProblemTitle = BackupProblemTitle.restoring(item.courseCode)
                backupProblem = error.localizedDescription
            }
            reloadAfterARestore(of: item.courseCode)
            return
        }
        if !stillShows(coursesDirectoryURL) {
            return
        }
        selection = nil
        reloadAfterARestore(of: item.courseCode)
        selection = SidebarSelection.course(item.courseCode)
    }

    /// What stands where `item`'s course goes, so the question says what
    /// truly happens to it: a course the sidebar lists is archived (the same
    /// test the restore makes before it archives); a folder that is there but
    /// is not one is kept with its backups (the fix review's I-b); with no
    /// folder nothing is replaced.
    func courseBeforeARestore(of item: BackupItem) -> CourseBeforeARestore {
        for course in courses {
            if course.code == item.courseCode {
                return .listed
            }
        }
        if let coursesDirectoryURL,
           RestoreSwap.itemExists(at: coursesDirectoryURL.appendingPathComponent(item.courseCode)) {
            return .folderNotListed
        }
        return .noFolder
    }

    /// Restore from Backup…'s question about `item` (#1002, R43-83 and
    /// R43-86): three answers for a backup made for `section`, two for the
    /// whole course.
    func backupRestoreQuestion(for item: BackupItem, offering section: Int?) -> BackupRestoreQuestion {
        let noun: ClassNoun = classNoun(ofCourse: item.courseCode)
        let title: String = OneSectionRestoreWording.title(course: item.courseCode)
        if let section {
            let question: FactsQuestion = FactsQuestion(
                title: title,
                message: OneSectionRestoreWording.message(section: section),
                rows: OneSectionRestoreWording.rows(
                    course: item.courseCode, section: section,
                    madeBy: item.maker.description(noun: noun), when: item.whenDescription, noun: noun
                ),
                action: OneSectionRestoreWording.restoreSectionButton(section: section),
                cancel: "Cancel",
                otherAction: OneSectionRestoreWording.restoreWholeCourseButton
            )
            return BackupRestoreQuestion(item: item, section: section, question: question)
        }
        let courseNow: CourseBeforeARestore = courseBeforeARestore(of: item)
        let question: FactsQuestion = FactsQuestion(
            title: title,
            message: RestoreWholeCourseWording.confirmMessage(course: item.courseCode, courseNow: courseNow),
            rows: RestoreWholeCourseWording.confirmRows(
                course: item.courseCode, maker: item.maker, noun: noun,
                when: item.whenDescription, courseNow: courseNow
            ),
            action: RestoreWholeCourseWording.restoreButton,
            cancel: "Cancel"
        )
        return BackupRestoreQuestion(item: item, section: nil, question: question)
    }

    /// Why a whole-course restore of this course may not go on now, as the
    /// refusal and the sentence the teacher reads, or nil
    /// (`WholeCourseRestore.refusal`, in its order): a Rename folder of the
    /// course under way in any window; this app's own preview,
    /// deploy or copy; an outside session's hold (#458); a restore of the
    /// course that has not settled (#909), counting every record but
    /// `ownStaging`'s, the asking restore's own (the implementation review's
    /// W1: it was counted, so every restore from Backups refused itself);
    /// another program building the course, counted against this restore's
    /// own lease (`workLeases.declining`, take then check).
    ///
    /// `folder` is the courses folder the restore began in, which the window
    /// may no longer show (#1257); nil asks of the one it shows.
    func wholeCourseRestoreRefusal(
        courseCode: String,
        ownStaging: URL?,
        in folder: URL? = nil
    ) -> (refusal: WholeCourseRestore.Refusal, sentence: String)? {
        guard let coursesDirectoryURL = folder ?? self.coursesDirectoryURL else {
            return nil
        }
        let workspacePath: String = coursesDirectoryURL.deletingLastPathComponent().path
        var facts: WholeCourseRestore.RefusalFacts = WholeCourseRestore.RefusalFacts()
        // First, as `structuralRefusal` asks it (the review after the merge
        // of `dev`, HIGH 1): the rename's check and swap run off the main
        // actor, so a restore meanwhile would move the course's items while
        // the rename is moving folders inside them.
        facts.folderRenameUnderWay = CourseActivity.courseIsRenamingAFolder(
            folderPath: workspacePath, courseCode: courseCode
        )
        facts.unitWordRenameUnderWay = CourseActivity.courseIsRenamingItsUnitWord(
            folderPath: workspacePath, courseCode: courseCode
        )
        // The same sentence, and its own line on the trail (#1070).
        facts.changeOutsideUndoUnderWay = CourseActivity.courseIsChangingOutsideUndo(
            folderPath: workspacePath, courseCode: courseCode
        )
        facts.busyHere = CourseActivity.courseIsBusy(folderPath: workspacePath, courseCode: courseCode)
        facts.revisingAssistant = CourseActivity.revisingAssistant(folderPath: workspacePath, courseCode: courseCode)
        refreshCoursesRevisedElsewhere()
        var unsettled: RestoreSettle.Unsettled? = unsettledRestore(of: courseCode, otherThan: ownStaging, in: coursesDirectoryURL)
        if ownStaging == nil && unsettled == RestoreSettle.Unsettled.leftOver {
            // What an earlier restore left is tidied up here, at the press,
            // with nothing said; only what still cannot be is (#1163).
            WholeCourseRestore.tidyAnEarlierRestore(of: courseCode, in: coursesDirectoryURL)
            unsettled = unsettledRestore(of: courseCode, otherThan: ownStaging, in: coursesDirectoryURL)
        }
        facts.unsettledRestore = unsettled == RestoreSettle.Unsettled.underWay
        facts.earlierRestoreLeftOver = unsettled == RestoreSettle.Unsettled.leftOver
        facts.buildingElsewhere = WorkLeaseRegistry.whatBlocksABuild(
            folderPath: workspacePath, courseCode: courseCode, afterTaking: true
        ) != nil
        guard let refusal = WholeCourseRestore.refusal(facts) else {
            return nil
        }
        let sentence: String = WholeCourseRestore.sentence(
            for: refusal, courseCode: courseCode, assistant: facts.revisingAssistant
        )
        return (refusal: refusal, sentence: sentence)
    }

    /// The unsettled restore of a course on the disk now, but for the asking
    /// restore's own record.
    private func unsettledRestore(
        of courseCode: String, otherThan ownStaging: URL?, in coursesDirectoryURL: URL
    ) -> RestoreSettle.Unsettled? {
        return RestoreSettle.unsettledRecord(
            forCourse: courseCode,
            coursesDirectoryURL: coursesDirectoryURL,
            otherThan: ownStaging,
            computer: SharedMediaStore.thisComputer,
            owner: ProcessLiveness.leaseBody(),
            ownerIsAlive: { (body: String) -> Bool in
                return WholeCourseRestore.ownerIsAlive(leaseBody: body)
            }
        )
    }

    /// The line a whole-course restore leaves: the code it shows (read from
    /// the settings that came back), its folder, the backup's file name, the
    /// archive made of the course as it was first (or that there was no
    /// course to archive), and whether what came back is kept for reference.
    static func restoredTrailLine(item: BackupItem, archiveFileName: String?, coursesDirectoryURL: URL) -> String {
        let folderName: String = item.courseCode
        let restored: CourseConfiguration? = try? CourseConfiguration(
            contentsOf: coursesDirectoryURL.appendingPathComponent(folderName)
                .appendingPathComponent("course_config.json")
        )
        var shown: String = folderName
        var kept: Bool = false
        if let restored {
            kept = restored.keptForReference
            let recorded: String = restored.courseCode.trimmingCharacters(in: .whitespacesAndNewlines)
            if kept && !recorded.isEmpty {
                shown = recorded
            }
        }
        var line: String = "restored \(shown) (\(folderName)) from \(item.fileURL.lastPathComponent)"
        if let archiveFileName {
            line += " — the course as it was is in Archived as \(archiveFileName)"
        } else {
            line += " — there was no course in that folder to archive first"
        }
        line += kept ? "; kept for reference" : "; a course you teach"
        return line
    }

    /// The line a whole course put back from Archived leaves: the code it
    /// shows, its folder, the archive's file name (which is used up), and
    /// whether it is kept for reference.
    static func restoredFromArchivedTrailLine(
        item: ArchivedItem, landedIn landedFolderName: String? = nil, archivedFirst: String? = nil, coursesDirectoryURL: URL
    ) -> String {
        let folderName: String = landedFolderName ?? item.courseCode
        let restored: CourseConfiguration? = try? CourseConfiguration(
            contentsOf: coursesDirectoryURL.appendingPathComponent(folderName)
                .appendingPathComponent("course_config.json")
        )
        var shown: String = folderName
        var kept: Bool = false
        if let restored {
            kept = restored.keptForReference
            let recorded: String = restored.courseCode.trimmingCharacters(in: .whitespacesAndNewlines)
            if kept && !recorded.isEmpty {
                shown = recorded
            }
        }
        var line: String = "restored \(shown) (\(folderName)) from Archived, \(item.fileURL.lastPathComponent) — "
             + "that archive is used up" + (kept ? "; kept for reference" : "; a course you teach")
        if let archivedFirst {
            line += "; the course as it was is in Archived as \(archivedFirst)"
        }
        return line
    }

    // MARK: - Restoring ONE section from a backup (#897 C)

    /// The section Restore from Backup… offers to put back on its own for
    /// this backup, or nil for today's whole-course alert
    /// (`OneSectionRestore.offeredSection` decides; this gathers its facts).
    ///
    /// The course's facts are read from the course as it is loaded; the
    /// zip's are read once per backup and kept, since a zip does not change.
    func oneSectionRestoreOffer(for item: BackupItem) -> Int? {
        var madeFor: Int?
        switch item.maker {
        case .teacher:
            madeFor = nil
        case .assistant(let sectionNumber):
            madeFor = sectionNumber
        case .menu(let sectionNumber, _):
            madeFor = sectionNumber
        }
        guard let sectionNumber = madeFor else {
            return nil
        }
        var matchingCourse: Course?
        for course in courses where course.code == item.courseCode {
            matchingCourse = course
        }
        guard let course = matchingCourse else {
            return nil
        }
        let sectionFolderIsThere: Bool = FileManager.default.fileExists(
            atPath: course.sectionDirectoryURL(forSection: sectionNumber).path
        )
        let sectionExistsNow: Bool = course.sectionNumbers.contains(sectionNumber) && sectionFolderIsThere
        // Kept whether or not it read: a zip does not change, and an
        // unreadable one reads as holding nothing.
        var facts: OneSectionRestore.BackupFacts
        if let kept = backupFactsByPath[item.fileURL.path] {
            facts = kept
        } else {
            facts = OneSectionRestore.readFacts(ofBackupAt: item.fileURL)
            backupFactsByPath[item.fileURL.path] = facts
        }
        let backupHasTheSection: Bool = facts.sectionsInside.contains(sectionNumber)
        // Asked of the settings as SAVED, as the restorer asks them: a build
        // may have added a folder to the file since the window last read it.
        let savedCourse: Course = (try? course.asSavedNow()) ?? course
        var namingSameAsNow: Bool = false
        if let backedUpNaming = facts.naming {
            namingSameAsNow = OneSectionRestore.Naming(configuration: savedCourse.configuration)
                .difference(fromBackup: backedUpNaming) == nil
        }
        return OneSectionRestore.offeredSection(
            maker: item.maker,
            sectionExistsNow: sectionExistsNow,
            keptForReference: course.isKeptForReference,
            renameUnfinished: OneSectionRestore.renameHoldsTheSections(of: course),
            backupHasTheSection: backupHasTheSection,
            namingSameAsNow: namingSameAsNow
        )
    }

    /// Puts ONE section back from a backup made for it: Restore from
    /// Backup…'s "Restore Section N" (#897 C, Russell's ruling: the default
    /// button for such a backup).
    ///
    /// The order is `restoreBackup`'s: the same refusals before and after,
    /// and the WHOLE course archived first, so "nothing is lost" holds
    /// before Undo (#899) exists. Then the section alone is restored
    /// (`CourseRestorer.restoreSectionFromTheMenu`), its built site is
    /// discarded there, and the finished line is shown in the backup alert's
    /// slot. A section the Section menu or the assistant is changing right
    /// now is refused first (the #897 plan review, amendment 22).
    func restoreOneSection(_ sectionNumber: Int, from item: BackupItem) async {
        BackupsInUse.begin(item.fileURL)
        defer {
            BackupsInUse.end(item.fileURL)
        }
        guard let coursesDirectoryURL else {
            return
        }
        if isBeingCopied(item.courseCode) {
            return
        }
        let busyRefusal: String = "\(item.courseCode) is previewing or deploying right now. Stop that first, then restore."
        if let refusal = structuralRefusal(courseCode: item.courseCode, act: "restore", whenBusy: busyRefusal) {
            backupProblemTitle = BackupProblemTitle.restoring(item.courseCode)
            backupProblem = refusal
            return
        }
        if sectionIsBeingChanged(sectionNumber, courseCode: item.courseCode) {
            backupProblemTitle = BackupProblemTitle.restoring(item.courseCode)
            backupProblem = OneSectionRestoreWording.busy(section: sectionNumber, course: item.courseCode)
            return
        }
        // The cheap questions BEFORE the archive, which can take ten seconds
        // and half a gigabyte: a refused click should leave nothing in
        // Archived (the implementation review, MINORs 2 and 7).
        let refusal: String?
        do {
            refusal = try oneSectionRestoreRefusal(sectionNumber, from: item)
        } catch {
            // The backup's settings did not read when the click asked
            // (#785 night-1): told by the problem's case, the same alert as
            // the restore's own refusal.
            if let unreadable = WorkspaceModel.backupCouldNotBeOpenedMessage(error, courseCode: item.courseCode) {
                backupProblemTitle = RestoreWholeCourseWording.backupCouldNotBeOpenedTitle
                backupProblem = unreadable
            } else {
                backupProblemTitle = BackupProblemTitle.restoring(item.courseCode)
                backupProblem = error.localizedDescription
            }
            return
        }
        if let refusal {
            backupProblemTitle = BackupProblemTitle.restoring(item.courseCode)
            backupProblem = refusal
            return
        }
        do {
            var archiveFileName: String?
            var safetyArchive: URL?
            for course in courses where course.code == item.courseCode {
                let archiveURL: URL = try await CourseArchiver.archiveCourse(
                    course, coursesDirectoryURL: coursesDirectoryURL
                )
                archiveFileName = archiveURL.lastPathComponent
                safetyArchive = archiveURL
            }
            // Asked AGAIN after the zip, for the reason `restoreBackup` gives.
            if let refusal = structuralRefusal(courseCode: item.courseCode, act: "restore", whenBusy: busyRefusal) {
                backupProblemTitle = BackupProblemTitle.restoring(item.courseCode)
                backupProblem = refusal
                reloadCourses()
                return
            }
            if sectionIsBeingChanged(sectionNumber, courseCode: item.courseCode) {
                backupProblemTitle = BackupProblemTitle.restoring(item.courseCode)
                backupProblem = OneSectionRestoreWording.busy(section: sectionNumber, course: item.courseCode)
                reloadCourses()
                return
            }
            // The archive just made is the before side of the restore's one
            // Undo step (#899 u7-6b-2).
            let outcome: OneSectionRestore.Outcome = try CourseRestorer.restoreSectionFromTheMenu(
                sectionNumber, from: item, coursesDirectoryURL: coursesDirectoryURL, safetyArchive: safetyArchive
            )
            ActivityTrail.note(
                .sectionRestored,
                ActivityTrail.restoredOneSectionFromTheMenuLine(
                    backupFileName: item.fileURL.lastPathComponent,
                    archiveFileName: archiveFileName,
                    pagesMadeSinceHidden: outcome.pagesMadeSinceHidden,
                    pagesNotSaved: outcome.pagesNotSaved
                ),
                course: item.courseCode,
                section: sectionNumber
            )
            ActivityTrail.noteSectionRestoreKeptFiles(
                keptAt: outcome.leftOutFoldersKeptAt, folders: outcome.leftOutFoldersKept.count,
                course: item.courseCode, section: sectionNumber
            )
            if outcome.pagesNotPutBack > 0 {
                ActivityTrail.note(
                    .pageSettingsLeftAsTheyWere,
                    ActivityTrail.pageSettingsLeftAsTheyWereLine(
                        act: "putting the section back from a backup", pages: outcome.pagesNotPutBack
                    ),
                    course: item.courseCode,
                    section: sectionNumber
                )
            }
            backupProblemTitle = OneSectionRestoreWording.doneTitle(section: sectionNumber, course: item.courseCode)
            backupProblem = OneSectionRestoreWording.done(
                section: sectionNumber, when: item.whenDescription, outcome: outcome
            )
        } catch let stopped as MaterialsNotCopied {
            say(stopped, title: RestoreWholeCourseWording.notRestoredTitle(course: item.courseCode), goingOnWith: {
                self.startRestoring(item, section: sectionNumber)
            })
            return
        } catch {
            if let unreadable = WorkspaceModel.backupCouldNotBeOpenedMessage(error, courseCode: item.courseCode) {
                backupProblemTitle = RestoreWholeCourseWording.backupCouldNotBeOpenedTitle
                backupProblem = unreadable
            } else {
                backupProblemTitle = BackupProblemTitle.restoring(item.courseCode)
                backupProblem = error.localizedDescription
            }
            reloadCourses()
            return
        }
        selection = nil
        reloadCourses()
        selection = SidebarSelection.section(item.courseCode, sectionNumber)
    }

    /// The message under `backupCouldNotBeOpenedTitle` when a restore was
    /// refused because the backup cannot be read, or nil for any other
    /// refusal, which keeps "Could not restore {CODE}". Restore and Restore
    /// Section N say it alike: the file will not unpack (#785 MP2, ruling 9
    /// of 2026-12-07), or (#785 night-1, Russell's pm round 2) it holds no
    /// copy of the course, its course settings cannot be read, or its list
    /// of pictures cannot be read. Told by the problem's case, never by its
    /// words. Import for Reference never comes here: it keeps
    /// `SharedMediaWording.listUnreadable`.
    static func backupCouldNotBeOpenedMessage(_ error: Error, courseCode: String) -> String? {
        if let problem = error as? CourseRestorer.Problem {
            switch problem {
            case .backupWillNotUnpack:
                return RestoreWholeCourseWording.backupCouldNotBeOpened
            case .backupHoldsNoCopy(let code):
                return RestoreWholeCourseWording.backupHoldsNoCopy(course: code)
            case .backupSettingsUnreadable(let code):
                return RestoreWholeCourseWording.backupSettingsUnreadable(course: code)
            default:
                return nil
            }
        }
        if let problem = error as? SharedMediaStore.Problem, case .listUnreadable = problem {
            return RestoreWholeCourseWording.backupPictureListUnreadable(course: courseCode)
        }
        return nil
    }

    /// Why this section may not be put back on its own from this backup,
    /// asked again at the click (the alert's answer was worked out when it
    /// opened), or nil when it may. Each reason is the one
    /// `OneSectionRestore.offeredSection` would have withheld the offer for.
    /// A backup whose course settings cannot be read is thrown as
    /// `CourseRestorer.Problem.backupSettingsUnreadable`, so the caller tells
    /// it by its case (#785 night-1).
    func oneSectionRestoreRefusal(_ sectionNumber: Int, from item: BackupItem) throws -> String? {
        var madeFor: Int?
        switch item.maker {
        case .teacher:
            madeFor = nil
        case .assistant(let number):
            madeFor = number
        case .menu(let number, _):
            madeFor = number
        }
        if madeFor != sectionNumber {
            return OneSectionRestoreWording.notMadeForThisSection(section: sectionNumber)
        }
        var matchingCourse: Course?
        for course in courses where course.code == item.courseCode {
            matchingCourse = course
        }
        guard let course = matchingCourse else {
            return CourseRestorer.Problem.courseMissing(item.courseCode).localizedDescription
        }
        if course.isKeptForReference {
            return ReferenceCourseIsFrozen(displayCode: course.displayCode).localizedDescription
        }
        let folderIsThere: Bool = FileManager.default.fileExists(
            atPath: course.sectionDirectoryURL(forSection: sectionNumber).path
        )
        if !course.sectionNumbers.contains(sectionNumber) || !folderIsThere {
            return OneSectionRestoreWording.sectionNotInCourse(section: sectionNumber, course: item.courseCode)
        }
        if CourseActivity.anotherChangeHoldsTheCourse(folderPath: course.workingFolderPath, courseCode: course.code) {
            return RefusedForAnotherChange.said(RefusedForAnotherChange.restoreSection(
                section: sectionNumber, course: course.displayCode, listIsBusy: false
            ))
        }
        if OneSectionRestore.renameIsUnfinished(courseDirectory: course.directoryURL) {
            return OneSectionRestoreWording.renameUnfinished(section: sectionNumber, course: item.courseCode)
        }
        if oneSectionRestoreOffer(for: item) != sectionNumber {
            let facts: OneSectionRestore.BackupFacts = backupFactsByPath[item.fileURL.path]
                ?? OneSectionRestore.readFacts(ofBackupAt: item.fileURL)
            if !facts.sectionsInside.contains(sectionNumber) {
                return CourseRestorer.Problem.sectionMissingFromBackup(item.courseCode, sectionNumber).localizedDescription
            }
            guard let backedUpNaming = facts.naming else {
                throw CourseRestorer.Problem.backupSettingsUnreadable(item.courseCode)
            }
            let savedCourse: Course = (try? course.asSavedNow()) ?? course
            switch OneSectionRestore.Naming(configuration: savedCourse.configuration).difference(fromBackup: backedUpNaming) {
            case .folders:
                return OneSectionRestoreWording.foldersChanged(section: sectionNumber, course: item.courseCode)
            case .classPages:
                return OneSectionRestoreWording.namingChanged(
                    section: sectionNumber, course: item.courseCode, noun: savedCourse.configuration.classNoun
                )
            case nil:
                // Unreachable: every other reason is asked above.
                return OneSectionRestoreWording.notMadeForThisSection(section: sectionNumber)
            }
        }
        return nil
    }

    /// Whether the Section menu or the assistant is changing this section
    /// right now, as `SectionDetailView.verbIsRunningHere` reads them.
    private func sectionIsBeingChanged(_ sectionNumber: Int, courseCode: String) -> Bool {
        guard let folder = workspaceURL else {
            return false
        }
        if SectionMenuActivity.isChanging(folderPath: folder.path, courseCode: courseCode, sectionNumber: sectionNumber) {
            return true
        }
        return AssistActivity.isWorking(folderPath: folder.path, courseCode: courseCode, sectionNumber: sectionNumber)
    }

    /// Deletes a backup: moves it to the Trash as one Undo step (#899 U5b).
    /// One backup is the one-item case of `deleteBackups`, so the two cannot
    /// differ about what they refuse or what they record.
    func deleteBackup(_ item: BackupItem) {
        deleteBackups([item])
    }

    /// Deletes one backup for good, with no Undo step (#899 U5b): only after
    /// the teacher chose Delete in the question a drive with no Trash asks.
    /// It checks nothing again: the backup passed `deleteBackups`' checks
    /// (an open assistant conversation's backups, a Claude, Codex or
    /// Copilot session's) before the question was asked. It is recorded on
    /// the trail as a delete, and followed by the sweep and the other windows
    /// the same way.
    @discardableResult
    func deleteBackupForGood(
        _ item: BackupItem,
        following otherWindows: [WorkspaceModel] = WorkspaceModel.windowModels
    ) -> BackupDeletion {
        backupDeleteForGoodRequest = nil
        var deleted: [BackupItem] = []
        var failed: [(item: BackupItem, reason: String)] = []
        var failedErrorKinds: [String: String] = [:]
        do {
            try FileManager.default.removeItem(at: item.fileURL)
            deleted.append(item)
        } catch {
            failed.append((item: item, reason: error.localizedDescription))
            failedErrorKinds[item.fileURL.path] = ActivityTrail.errorKind(error)
        }
        var deletion: BackupDeletion = BackupDeletion(deleted: deleted, keptForTheAssistant: [], failed: failed)
        deletion.deletedForGood = true
        deletion.failedErrorKinds = failedErrorKinds
        finishBackupDeletion(deletion, askedFor: 1, following: otherWindows)
        return deletion
    }

    /// Why an item was not moved to the Trash, in words that say how to
    /// recover (#899 U5b review, LOW 1): its description is the sentence.
    struct NotMovedToTheTrash: LocalizedError {

        // MARK: - Stored properties

        let reason: String

        // MARK: - Computed properties

        var errorDescription: String? {
            return reason
        }
    }

    /// What one move of backups to the Trash did.
    struct BackupsToTheTrash {

        // MARK: - Stored properties

        var moved: [BackupItem] = []

        var failed: [(item: BackupItem, error: Error)] = []
    }

    /// Moves `items` to the Trash through the door, as ONE step (#899 U5b).
    /// The sentence of any not moved names the command for how many were
    /// LEFT ("Delete Backup", "Delete 2 Backups"), never the count chosen,
    /// which can no longer be chosen once some have gone (the am6 review of
    /// U5b, LOW 1).
    func moveToTheTrash(_ items: [BackupItem]) -> BackupsToTheTrash {
        var result: BackupsToTheTrash = BackupsToTheTrash()
        guard let root = workspaceURL?.standardizedFileURL else {
            for item in items {
                result.failed.append((item: item, error: CocoaError(.fileNoSuchFile)))
            }
            return result
        }
        var paths: [String] = []
        var itemOfPath: [String: BackupItem] = [:]
        var courses: [String] = []
        var pictures: Set<String> = []
        for item in items {
            guard let path = UndoFolderPlaces.relativePath(of: item.fileURL, under: root) else {
                result.failed.append((item: item, error: CocoaError(.fileNoSuchFile)))
                continue
            }
            paths.append(path)
            itemOfPath[path] = item
            if !courses.contains(item.courseCode) {
                courses.append(item.courseCode)
            }
            if item.isSmall, let coursesDirectoryURL {
                let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: coursesDirectoryURL)
                if let list = try? store.list(ofBackupNamed: item.fileURL.lastPathComponent, zipURL: item.fileURL) {
                    for checksum in list.checksums {
                        pictures.insert(checksum)
                    }
                }
            }
        }
        if paths.isEmpty {
            return result
        }
        let course: String? = courses.count == 1 ? courses[0] : nil
        var draft: UndoOpsDraft = UndoOpsDraft(
            action: UndoAction(key: "deleteBackup", arguments: ["backupCount": String(paths.count)]),
            madeBy: "menu",
            workingFolderURL: root,
            workingFolderPath: FolderIdentity.canonicalPath(root.path),
            course: course,
            section: nil,
            actionClass: "A",
            holds: course == nil ? nil : "course",
            ops: [],
            blobs: []
        )
        draft.picturesToHold = pictures
        let each: UndoTrashEachOutcome = JournaledWrite.perform(
            trashingEach: paths, draft: draft, in: nil,
            trashing: UndoTrashLocation.forThisProcess
        )
        let went: PathsToTheTrash = WorkspaceModel.whatWentToTheTrash(
            each, asked: paths, under: root, thing: "backup", command: WorkspaceModel.deleteBackupsCommand(count:)
        )
        for path in went.moved {
            if let item = itemOfPath[path] {
                result.moved.append(item)
            }
        }
        for failure in went.failed {
            if let item = itemOfPath[failure.path] {
                result.failed.append((item: item, error: failure.error))
            }
        }
        return result
    }

    /// What one step of several files to the Trash did, by each file's path
    /// in the working folder.
    struct PathsToTheTrash {

        // MARK: - Stored properties

        var moved: [String] = []

        /// Each one still at its place, or already gone from it, with why.
        var failed: [(path: String, error: Error)] = []
    }

    /// Reads what `each` says of the files `asked` for, with why each one not
    /// moved was not: the one rule for several backups and for a group's
    /// archives. `thing` is "backup" or "archive"; `command` is the command's
    /// title for a number of them.
    static func whatWentToTheTrash(
        _ each: UndoTrashEachOutcome, asked paths: [String], under root: URL, thing: String, command: (Int) -> String
    ) -> PathsToTheTrash {
        var result: PathsToTheTrash = PathsToTheTrash()
        for path in each.moved {
            result.moved.append(path)
        }
        for failure in each.failed {
            result.failed.append((path: failure.path, error: failure.error))
        }
        // How many stay where they were, so the sentence follows the count
        // (Russell, round 11): every refused one still at its place, and
        // every one a step that could not be made put back.
        var notMovedCount: Int = 0
        for refused in each.refused {
            if case .changedSince = refused.refusal {
                continue
            }
            notMovedCount += 1
        }
        if WorkspaceModel.whyNotMoved(outcome: each.outcome, thing: thing, count: 1, action: "") != nil {
            for path in paths where !WorkspaceModel.contains(path, in: each.failed, each.refused) {
                notMovedCount += 1
            }
        }
        let action: String = command(notMovedCount)
        for refused in each.refused {
            let reason: String = WorkspaceModel.whyNotMoved(
                refusal: refused.refusal, thing: thing, count: notMovedCount, action: action
            )
            result.failed.append((path: refused.path, error: NotMovedToTheTrash(reason: reason)))
        }
        // A step that could not be recorded put back what it moved: every
        // file it would have held is reported as not deleted, with why and
        // how to recover. One left in the Trash without a step is gone from
        // the list, as a delete.
        switch each.outcome {
        case .couldNotRecordTheStep, .anotherChangeIsUnderWay, .theListIsBusy:
            let reason: String = WorkspaceModel.whyNotMoved(
                outcome: each.outcome, thing: thing, count: notMovedCount, action: action
            ) ?? ""
            for path in paths where !WorkspaceModel.contains(path, in: each.failed, each.refused) {
                result.failed.append((path: path, error: NotMovedToTheTrash(reason: reason)))
            }
        case .inTheTrashWithoutAStep:
            for path in paths where !WorkspaceModel.contains(path, in: each.failed, each.refused) {
                if !FileManager.default.fileExists(atPath: UndoPlacePath.join(root: root.path, relative: path)) {
                    result.moved.append(path)
                }
            }
        default:
            break
        }
        return result
    }

    /// The command that deletes `count` backups, as its menu names it.
    static func deleteBackupsCommand(count: Int) -> String {
        if count == 1 {
            return "Delete Backup"
        }
        return "Delete \(count) Backups"
    }

    /// Why an item asked for was refused before its trash call, in the
    /// words Russell ruled (round 11, 2026-12-13): nothing about Plantoir's
    /// internals, and how to recover. `thing` is "backup" or "archive",
    /// `count` how many were not moved, `action` the command's title.
    static func whyNotMoved(refusal: UndoRefusal, thing: String, count: Int, action: String) -> String {
        switch refusal {
        case .changedSince:
            // No longer at its place: Cocoa's no-such-file sentence is true.
            return CocoaError(.fileNoSuchFile).localizedDescription
        case .notReadable:
            return BackupDeleteWording.notMovedTrashCannotTakeIt(thing: thing, count: count)
        default:
            return BackupDeleteWording.notMovedForAMoment(thing: thing, count: count, action: action)
        }
    }

    /// Why nothing was moved when the step itself could not be made, or nil
    /// for an outcome that moved what it could.
    static func whyNotMoved(outcome: JournaledWriteOutcome, thing: String, count: Int, action: String) -> String? {
        switch outcome {
        case .couldNotRecordTheStep:
            return BackupDeleteWording.notMovedForAMoment(thing: thing, count: count, action: action)
        case .anotherChangeIsUnderWay, .theListIsBusy:
            return BackupDeleteWording.notMovedForAMoment(thing: thing, count: count, action: action)
        default:
            return nil
        }
    }

    /// Whether `path` is among the failed or refused paths.
    static func contains(
        _ path: String, in failed: [(path: String, error: Error)], _ refused: [(path: String, refusal: UndoRefusal)]
    ) -> Bool {
        for failure in failed where failure.path == path {
            return true
        }
        for each in refused where each.path == path {
            return true
        }
        return false
    }

    /// Whether a trash call failed because the drive has no Trash. The
    /// error FileManager's `trashItem` gives there is Cocoa's
    /// `NSFeatureUnsupportedError` (Apple documents it for a volume with no
    /// Trash); a test cannot make such a drive safely, so this is pinned on
    /// that error alone. Any other error (no permission, a file in use) is
    /// a plain failure.
    static func isNoTrashOnThatDrive(_ error: Error) -> Bool {
        let nsError: NSError = error as NSError
        return nsError.domain == NSCocoaErrorDomain && nsError.code == NSFeatureUnsupportedError
    }

    /// What deleting several backups did.
    struct BackupDeletion {

        // MARK: - Stored properties

        /// The backups that are gone.
        let deleted: [BackupItem]

        /// The backups left alone because an open assistant conversation can
        /// still restore from them.
        let keptForTheAssistant: [BackupItem]

        /// The backups that could not be deleted, with why.
        let failed: [(item: BackupItem, reason: String)]

        /// The backups left alone because a Claude, Codex or GitHub Copilot session still open in
        /// another program made them (#458) — kept apart from
        /// `keptForTheAssistant` so each is told as what it is.
        var keptForAClaudeSession: [BackupItem] = []

        /// Which door's session made each of `keptForAClaudeSession`, by its
        /// comparable path: the key its `assist` lease records, or "" when it
        /// names none (#783), so the sentence can name the assistant.
        var sessionAssistants: [String: String] = [:]

        /// True for the delete a drive with no Trash asked about (#899
        /// U5b): the backup is gone for good, with no Undo step.
        var deletedForGood: Bool = false

        /// The kind of error each of `failed` met, by its file's path
        /// (`ActivityTrail.errorKind`), for the trail line only (#1083):
        /// never the system's sentence, which can carry the home folder.
        var failedErrorKinds: [String: String] = [:]

        /// The backups already gone from the disk (deleted in the Finder):
        /// nothing is said to the teacher, the trail names them (#1083).
        var goneAlready: [BackupItem] = []
    }

    /// Deletes several backups (#242): every one that may go is moved to the
    /// Trash as ONE Undo step (#899 U5b), and Undo brings them all back.
    ///
    /// **Never the backup an open assistant conversation restores from.**
    /// Its "Restore Section N…" button is still on screen, and a restore from
    /// a zip that is gone fails after the teacher has agreed to it — so that
    /// backup is left alone and the teacher is told which window to close
    /// (`AssistActivity.closeTheAssistantFirst`). Every other backup asked for
    /// is deleted: one that cannot be (a locked file, say) is reported with
    /// the others still deleted, never used as a reason to stop.
    ///
    /// ONE reload at the end, not one per file — the sidebar and its
    /// selection would otherwise churn once for every backup. Then every OTHER
    /// window on this folder refreshes its own list (`followBackupDeletion`),
    /// or it goes on offering Restore for zips that are gone.
    ///
    /// `otherWindows` is every window's model — a parameter only so a test can
    /// hand in its own, exactly as `followWrite` takes one.
    @discardableResult
    func deleteBackups(
        _ items: [BackupItem],
        following otherWindows: [WorkspaceModel] = WorkspaceModel.windowModels
    ) -> BackupDeletion {
        let heldPaths: Set<String> = WorkspaceModel.heldBackupPaths()
        let sessionAssistants: [String: String] = WorkspaceModel.sessionAssistantsOfHeldBackups(
            inWorkingFolder: workspaceURL
        )
        var heldByASession: Set<String> = []
        for (path, _) in sessionAssistants {
            heldByASession.insert(path)
        }

        var deleted: [BackupItem] = []
        var kept: [BackupItem] = []
        var keptForASession: [BackupItem] = []
        var failed: [(item: BackupItem, reason: String)] = []
        var failedErrorKinds: [String: String] = [:]
        var toTrash: [BackupItem] = []
        for item in items {
            if heldPaths.contains(WorkspaceModel.comparablePath(of: item)) {
                kept.append(item)
                continue
            }
            if heldByASession.contains(WorkspaceModel.comparablePath(of: item)) {
                keptForASession.append(item)
                continue
            }
            toTrash.append(item)
        }
        // Every backup that may go goes to the Trash through the door, as
        // ONE step (#899 U5b): one `trash` op per backup, the store's
        // pictures of each small backup held under the step's id so the
        // sweep below keeps them while the step can be undone. Only the zip
        // leaves; its pictures and its list are the sweep's (785b-8).
        if !toTrash.isEmpty {
            let moving: WorkspaceModel.BackupsToTheTrash = moveToTheTrash(toTrash)
            for item in moving.moved {
                deleted.append(item)
            }
            for failure in moving.failed {
                // One backup on a drive with no Trash is asked about
                // (round 6 Q2); nothing else is.
                if items.count == 1 && WorkspaceModel.isNoTrashOnThatDrive(failure.error) {
                    backupDeleteForGoodRequest = failure.item
                    continue
                }
                failed.append((item: failure.item, reason: failure.error.localizedDescription))
                failedErrorKinds[failure.item.fileURL.path] = ActivityTrail.errorKind(failure.error)
            }
        }

        // A backup already gone from the disk (deleted in the Finder) leaves
        // the list and nothing is said (#899 u7-19c, Round 27 item 6).
        // The trail names it all the same (#1083, Round 30).
        var goneAlready: [BackupItem] = []
        var stillThere: [(item: BackupItem, reason: String)] = []
        for failure in failed {
            if FileManager.default.fileExists(atPath: failure.item.fileURL.path) {
                stillThere.append(failure)
            } else {
                goneAlready.append(failure.item)
            }
        }
        failed = stillThere
        if !goneAlready.isEmpty && deleted.isEmpty && failed.isEmpty && kept.isEmpty && keptForASession.isEmpty {
            var gone: BackupDeletion = BackupDeletion(deleted: [], keptForTheAssistant: [], failed: [])
            gone.goneAlready = goneAlready
            ActivityTrail.note(.backupsDeleted, WorkspaceModel.trailLine(for: gone))
            reloadCourses()
            if let coursesDirectoryURL {
                WorkspaceModel.followBackupDeletion(
                    inCoursesDirectory: coursesDirectoryURL, besides: self, in: otherWindows
                )
            }
            return BackupDeletion(deleted: [], keptForTheAssistant: [], failed: [])
        }

        var deletion: BackupDeletion = BackupDeletion(
            deleted: deleted, keptForTheAssistant: kept, failed: failed,
            keptForAClaudeSession: keptForASession, sessionAssistants: sessionAssistants
        )
        deletion.failedErrorKinds = failedErrorKinds
        deletion.goneAlready = goneAlready
        finishBackupDeletion(deletion, askedFor: items.count, following: otherWindows)
        return deletion
    }

    /// What every delete of backups does after the files went: ONE sweep,
    /// the trail line, the problem sentence, the selection let go, one
    /// reload, and every other window on this folder brought up to date.
    func finishBackupDeletion(_ deletion: BackupDeletion, askedFor count: Int, following otherWindows: [WorkspaceModel]) {
        // ONE sweep for the whole delete, after every zip is gone (785b-8):
        // the only way a picture a deleted small backup listed leaves the
        // disk. A picture the step holds (#899 U5b) is kept by its hold.
        if !deletion.deleted.isEmpty, let coursesDirectoryURL {
            SharedMediaSweeping.start(coursesDirectoryURL: coursesDirectoryURL)
        }
        // A delete that deleted nothing is written too (#1083, Round 30).
        if !deletion.deleted.isEmpty || !deletion.failed.isEmpty || !deletion.goneAlready.isEmpty {
            ActivityTrail.note(
                .backupsDeleted,
                WorkspaceModel.trailLine(for: deletion)
            )
        }
        backupProblemTitle = BackupProblemTitle.deletingBackups(count: count)
        backupProblem = WorkspaceModel.problem(with: deletion)

        for item in deletion.deleted {
            if selection == SidebarSelection.backup(item.id) {
                selection = nil
            }
        }
        if !deletion.deleted.isEmpty {
            reloadCourses()
            if let coursesDirectoryURL {
                WorkspaceModel.followBackupDeletion(
                    inCoursesDirectory: coursesDirectoryURL, besides: self, in: otherWindows
                )
            }
        }
    }

    /// Brings every OTHER window on the same folder up to date after backups
    /// were deleted from this one (#242, the plan review's M2).
    ///
    /// The same shape as `followWrite`, #265's reload path for a settings
    /// save: the same folder in two windows is supported, and Russell works
    /// that way. Only the Backups list is re-read — never the courses, whose
    /// settings copies may hold changes nobody has saved — and a selection or
    /// a confirmation pointing at a zip that is gone is let go. Returns how
    /// many windows were brought up to date, for the tests.
    @discardableResult
    static func followBackupDeletion(
        inCoursesDirectory coursesDirectoryURL: URL,
        besides origin: WorkspaceModel,
        in models: [WorkspaceModel] = windowModels
    ) -> Int {
        let deletedFrom: String = FolderIdentity.canonicalPath(coursesDirectoryURL.standardizedFileURL.path)
        var followed: Int = 0
        for model in models {
            if model === origin {
                continue
            }
            guard let theirs = model.coursesDirectoryURL else {
                continue
            }
            if FolderIdentity.canonicalPath(theirs.standardizedFileURL.path) != deletedFrom {
                continue
            }
            model.backupItems = WorkspaceModel.findBackupItems(in: theirs)
            model.letGoOfBackupsThatAreGone()
            followed += 1
        }
        return followed
    }

    /// Clears a selection or a confirmation that names a backup no longer in
    /// the list.
    func letGoOfBackupsThatAreGone() {
        var listed: Set<String> = []
        for item in backupItems {
            listed.insert(item.id)
        }
        if case .backup(let identifier) = selection, !listed.contains(identifier) {
            selection = nil
        }
        if let request = backupRestoreRequest, !listed.contains(request.id) {
            backupRestoreRequest = nil
        }
        if let request = backupDeleteForGoodRequest, !listed.contains(request.id) {
            backupDeleteForGoodRequest = nil
        }
    }

    /// Every window on this folder lists the backups that are there now,
    /// after Plantoir removed some by itself.
    static func readTheBackupsAgain(inCoursesDirectory coursesDirectoryURL: URL) {
        let folder: String = FolderIdentity.canonicalPath(coursesDirectoryURL.standardizedFileURL.path)
        for model in WorkspaceModel.windowModels {
            guard let theirs = model.coursesDirectoryURL,
                  FolderIdentity.canonicalPath(theirs.standardizedFileURL.path) == folder else {
                continue
            }
            model.backupItems = WorkspaceModel.findBackupItems(in: theirs)
            model.letGoOfBackupsThatAreGone()
        }
    }

    /// The backups an open assistant conversation holds, as comparable paths.
    ///
    /// Compared as RESOLVED paths: the runner names its backup from the
    /// folder it was given, the list from what the folder enumerates, and
    /// `/var` against `/private/var` is the same file spelt twice — as are
    /// two cases or two Unicode forms of one name (`FolderIdentity`, #189).
    static func heldBackupPaths() -> Set<String> {
        var heldPaths: Set<String> = []
        for heldURL in AssistActivity.backupsAnOpenConversationHolds() {
            heldPaths.insert(FolderIdentity.canonicalPath(heldURL.standardizedFileURL.path))
        }
        return heldPaths
    }

    /// The backups a Claude, Codex or GitHub Copilot session open in ANOTHER program made in this
    /// working folder, as comparable paths (#458; Windows' `HeldBackups.For`
    /// since #283): each `<COURSE>.held-backup.<pid>` record whose process
    /// still holds a live `assist` lease. A killed session's record holds
    /// nothing, because its lease is ignored.
    static func backupPathsHeldByOtherSessions(inWorkingFolder workingFolder: URL?) -> Set<String> {
        var heldPaths: Set<String> = []
        for (path, _) in WorkspaceModel.sessionAssistantsOfHeldBackups(inWorkingFolder: workingFolder) {
            heldPaths.insert(path)
        }
        return heldPaths
    }

    /// The same backups, each with the door key the session that made it
    /// records on its `assist` lease, or "" when it names none (#783).
    static func sessionAssistantsOfHeldBackups(inWorkingFolder workingFolder: URL?) -> [String: String] {
        var assistants: [String: String] = [:]
        guard let workingFolder else {
            return assistants
        }
        let coursesDirectory: URL = workingFolder.appendingPathComponent("courses", isDirectory: true)
        let holders: [Int32: String?] = WorkLeaseFiles.assistantsOfAssistHolders(coursesDirectory: coursesDirectory)
        for record in WorkLeaseFiles.backupsHeldByOtherSessions(coursesDirectory: coursesDirectory) {
            let url: URL = URL(fileURLWithPath: record.path)
            var key: String = ""
            if let recorded = holders[record.pid], let named = recorded {
                key = named
            }
            assistants[FolderIdentity.canonicalPath(url.standardizedFileURL.path)] = key
        }
        return assistants
    }

    /// The slot's words for the sessions that made these kept backups (#783).
    static func assistantNamed(for items: [BackupItem], from assistants: [String: String]) -> String {
        var keys: [String?] = []
        for item in items {
            let key: String = assistants[WorkspaceModel.comparablePath(of: item)] ?? ""
            keys.append(key.isEmpty ? nil : key)
        }
        return AssistWording.outsideAssistantNamed(keys)
    }

    /// Every backup a delete in this working folder must keep: the open
    /// assistant window's, and a Claude, Codex or GitHub Copilot session's elsewhere (#458).
    static func everyHeldBackupPath(inWorkingFolder workingFolder: URL?) -> Set<String> {
        var heldPaths: Set<String> = WorkspaceModel.heldBackupPaths()
        for path in WorkspaceModel.backupPathsHeldByOtherSessions(inWorkingFolder: workingFolder) {
            heldPaths.insert(path)
        }
        return heldPaths
    }

    /// How many of `items` a delete would actually remove — every one but the
    /// backups an open assistant conversation holds. Zero disables the
    /// delete-several button: nothing to delete, nothing to press (#899 U5b:
    /// the delete asks nothing, so the greying is the whole answer).
    static func deletableCount(of items: [BackupItem], heldPaths: Set<String>) -> Int {
        var count: Int = 0
        for item in items {
            if !heldPaths.contains(WorkspaceModel.comparablePath(of: item)) {
                count += 1
            }
        }
        return count
    }

    /// "Delete Backup" on one backup, from the sidebar or its pane: to the
    /// Trash at once, as one Undo step, nothing asked (#899 U5b).
    ///
    /// A backup the open assistant conversation holds is refused AT ONCE, with
    /// the sentence the delete-several gives, and nothing is deleted — rather
    /// than moving it and then saying it was kept. Any other backup goes.
    func requestDeleteBackup(_ item: BackupItem) {
        if WorkspaceModel.heldBackupPaths().contains(WorkspaceModel.comparablePath(of: item)) {
            backupProblemTitle = BackupProblemTitle.deletingBackups(count: 1)
            backupProblem = WorkspaceModel.problem(with: BackupDeletion(
                deleted: [], keptForTheAssistant: [item], failed: []
            ))
            return
        }
        let sessionAssistants: [String: String] = WorkspaceModel.sessionAssistantsOfHeldBackups(
            inWorkingFolder: workspaceURL
        )
        if sessionAssistants[WorkspaceModel.comparablePath(of: item)] != nil {
            backupProblemTitle = BackupProblemTitle.deletingBackups(count: 1)
            backupProblem = WorkspaceModel.problem(with: BackupDeletion(
                deleted: [], keptForTheAssistant: [], failed: [], keptForAClaudeSession: [item],
                sessionAssistants: sessionAssistants
            ))
            return
        }
        deleteBackups([item])
    }

    /// A backup's path in the form `heldBackupPaths` uses.
    static func comparablePath(of item: BackupItem) -> String {
        return FolderIdentity.canonicalPath(item.fileURL.standardizedFileURL.path)
    }

    /// What the teacher is told when a delete did not do everything asked,
    /// or nil when it did.
    static func problem(with deletion: BackupDeletion) -> String? {
        var sentences: [String] = []
        if !deletion.keptForTheAssistant.isEmpty, let active = AssistActivity.active {
            var why: String = ". That conversation can still put Section \(active.sectionNumber) back from "
            if deletion.keptForTheAssistant.count == 1 {
                why += "this backup, so it was kept."
            } else {
                why += "these backups, so they were kept."
            }
            sentences.append(AssistActivity.closeTheAssistantFirst(active) + why)
        }
        // A Claude, Codex or GitHub Copilot session's own backups (#458), one sentence per course.
        var sessionCourses: [String] = []
        var sessionCounts: [String: Int] = [:]
        var sessionItems: [String: [BackupItem]] = [:]
        for item in deletion.keptForAClaudeSession {
            if sessionCounts[item.courseCode] == nil {
                sessionCourses.append(item.courseCode)
            }
            sessionCounts[item.courseCode, default: 0] += 1
            sessionItems[item.courseCode, default: []].append(item)
        }
        for courseCode in sessionCourses {
            sentences.append(AssistWording.finishTheSessionToDeleteItsBackup(
                course: courseCode,
                count: sessionCounts[courseCode] ?? 0,
                assistant: WorkspaceModel.assistantNamed(
                    for: sessionItems[courseCode] ?? [], from: deletion.sessionAssistants
                )
            ))
        }
        if !deletion.failed.isEmpty {
            let count: Int = deletion.failed.count
            let noun: String = count == 1 ? "backup" : "backups"
            sentences.append("\(count) \(noun) could not be deleted: \(deletion.failed[0].reason)")
        }
        if sentences.isEmpty {
            return nil
        }
        return sentences.joined(separator: "\n\n")
    }

    /// The trail's line for a delete: which course or courses, how many, and
    /// each file's NAME — a course code, a moment and who made it, never
    /// anything written on a page — so "my backup is gone" is answered
    /// precisely (the plan review's L2).
    static func trailLine(for deletion: BackupDeletion) -> String {
        var clauses: [String] = []
        if !deletion.deleted.isEmpty {
            clauses.append(WorkspaceModel.deletedClause(for: deletion))
        } else if !deletion.failed.isEmpty {
            clauses.append(WorkspaceModel.notDeletedClause(for: deletion))
        }
        if !deletion.goneAlready.isEmpty {
            let gone: [BackupItem] = deletion.goneAlready
            let backups: String = (gone.count == 1 ? " backup of " : " backups of ")
            let was: String = (gone.count == 1 ? " was already gone: " : " were already gone: ")
            clauses.append("\(gone.count)" + backups + WorkspaceModel.courseCodes(of: gone) + was + WorkspaceModel.fileNames(of: gone))
        }
        return clauses.joined(separator: "; ")
    }

    /// The course codes of `items`, each once, in order, joined by commas.
    static func courseCodes(of items: [BackupItem]) -> String {
        var codes: [String] = []
        for item in items {
            if !codes.contains(item.courseCode) {
                codes.append(item.courseCode)
            }
        }
        return codes.joined(separator: ", ")
    }

    /// The file names of `items`, joined by commas.
    static func fileNames(of items: [BackupItem]) -> String {
        var names: [String] = []
        for item in items {
            names.append(item.fileURL.lastPathComponent)
        }
        return names.joined(separator: ", ")
    }

    /// The clause of a delete that deleted nothing (#1083): which backups
    /// were not moved, each with the kind of error it met.
    static func notDeletedClause(for deletion: BackupDeletion) -> String {
        var items: [BackupItem] = []
        var named: [String] = []
        for failure in deletion.failed {
            items.append(failure.item)
            var name: String = failure.item.fileURL.lastPathComponent
            if let kind = deletion.failedErrorKinds[failure.item.fileURL.path] {
                name += ": " + kind
            }
            named.append(name)
        }
        let count: Int = items.count
        let backups: String = (count == 1 ? "backup" : "backups")
        let codes: String = WorkspaceModel.courseCodes(of: items)
        let opening: String = deletion.deletedForGood
            ? "could not delete \(count) " + backups + " of " + codes
            : "could not move \(count) " + backups + " of " + codes + " to the Trash"
        return opening + ": " + named.joined(separator: ", ")
    }

    /// The clause of a delete that deleted something, as it always read.
    static func deletedClause(for deletion: BackupDeletion) -> String {
        let count: Int = deletion.deleted.count
        let backups: String = (count == 1 ? "backup" : "backups")
        let codes: String = WorkspaceModel.courseCodes(of: deletion.deleted)
        var line: String = deletion.deletedForGood
            ? "deleted \(count) " + backups + " of " + codes
            : "moved \(count) " + backups + " of " + codes + " to the Trash"
        line += ": " + WorkspaceModel.fileNames(of: deletion.deleted)
        if !deletion.keptForTheAssistant.isEmpty {
            line += "; kept " + WorkspaceModel.fileNames(of: deletion.keptForTheAssistant)
                + ", which the open assistant conversation can restore from"
        }
        if !deletion.keptForAClaudeSession.isEmpty {
            line += "; kept " + WorkspaceModel.fileNames(of: deletion.keptForAClaudeSession)
                + ", which a "
                + WorkspaceModel.assistantNamed(for: deletion.keptForAClaudeSession, from: deletion.sessionAssistants)
                + " session still open made"
        }
        if !deletion.failed.isEmpty {
            line += "; \(deletion.failed.count) could not be deleted"
        }
        return line
    }

    /// What the course with this code calls its class pages, for a sentence
    /// about one of its backups that names the Classes menu by the title
    /// that course's menu bar gives it (Meetings in a club, #990). A backup
    /// of a course no longer in the folder is read by its code: a club's
    /// code means a club, whose pages are meetings.
    func classNoun(ofCourse code: String) -> ClassNoun {
        for course in courses where course.code.lowercased() == code.lowercased() {
            return course.configuration.classNoun
        }
        if ClubCodeRule.isClub(code) {
            return .meeting
        }
        return .class
    }

    /// Deletes an archive: moves it to the Trash through the door as ONE
    /// Undo step (#899 U5c, action `deleteArchive`, one `trash` op), with
    /// nothing asked, and Undo brings it back (Russell's round 6 Q2). Only
    /// a drive with no Trash asks, saying why Undo cannot, and Delete there
    /// removes it for good with no step (`deleteArchivesForGood`). Any other
    /// failure is today's alert, nothing asked. An archive is never a small
    /// backup (its name ends in its stamp), so no pictures are held.
    func deleteArchive(_ item: ArchivedItem) {
        archiveDeleteForGoodRequest = nil
        let action: String = BackupDeleteWording.deleteArchivesCommand(count: 1)
        guard let root = workspaceURL?.standardizedFileURL,
              let path = UndoFolderPlaces.relativePath(of: item.fileURL, under: root) else {
            showArchiveProblem(CocoaError(.fileNoSuchFile).localizedDescription)
            return
        }
        let draft: UndoOpsDraft = UndoOpsDraft(
            action: UndoAction(key: "deleteArchive", arguments: [:]),
            madeBy: "menu",
            workingFolderURL: root,
            workingFolderPath: FolderIdentity.canonicalPath(root.path),
            course: item.courseCode,
            section: nil,
            actionClass: "A",
            holds: "course",
            ops: [],
            blobs: []
        )
        let each: UndoTrashEachOutcome = JournaledWrite.perform(
            trashingEach: [path], draft: draft, in: nil,
            trashing: UndoTrashLocation.forThisProcess
        )
        for failure in each.failed {
            // A drive with no Trash is asked about (round 6 Q2);
            // nothing else is.
            if WorkspaceModel.isNoTrashOnThatDrive(failure.error) {
                archiveDeleteForGoodRequest = ArchivesToDeleteForGood(items: [item], groupName: "")
                return
            }
            if reloadIfTheArchiveIsGone(item) {
                return
            }
            showArchiveProblem(failure.error.localizedDescription)
            return
        }
        for refused in each.refused {
            if reloadIfTheArchiveIsGone(item) {
                return
            }
            showArchiveProblem(WorkspaceModel.whyNotMoved(refusal: refused.refusal, thing: "archive", count: 1, action: action))
            return
        }
        if let reason = WorkspaceModel.whyNotMoved(outcome: each.outcome, thing: "archive", count: 1, action: action) {
            if reloadIfTheArchiveIsGone(item) {
                return
            }
            showArchiveProblem(reason)
            return
        }
        // Moved, with a step or left in the Trash when the step could not
        // be made: gone from its place, as a delete.
        if FileManager.default.fileExists(atPath: item.fileURL.path) {
            return
        }
        finishArchiveDeletion([item], deletedForGood: false)
    }

    /// Deletes archives for good, with no Undo step (#899 U5c): only after
    /// the teacher chose Delete in the question a drive with no Trash asks.
    /// One that cannot be deleted never stops the rest of its group.
    func deleteArchivesForGood(_ asked: ArchivesToDeleteForGood) {
        archiveDeleteForGoodRequest = nil
        var deleted: [ArchivedItem] = []
        var reasons: [String] = []
        for item in asked.items {
            do {
                try FileManager.default.removeItem(at: item.fileURL)
                deleted.append(item)
            } catch {
                reasons.append(error.localizedDescription)
            }
        }
        if asked.items.count == 1, let reason = reasons.first {
            showArchiveProblem(reason)
        } else {
            showArchivesProblem(reasons)
        }
        if !deleted.isEmpty {
            finishArchiveDeletion(deleted, deletedForGood: true)
        }
    }

    /// What every delete of archives does after the files went: a trail line
    /// for each, the selection let go, one reload.
    func finishArchiveDeletion(_ items: [ArchivedItem], deletedForGood: Bool) {
        for item in items {
            ActivityTrail.note(.archiveDeleted, WorkspaceModel.trailLine(forArchive: item, deletedForGood: deletedForGood))
            if selection == SidebarSelection.archived(item.id) {
                selection = nil
            }
        }
        reloadCourses()
        letGoOfAnArchivedGroupThatIsGone()
    }

    /// An archive already gone from the disk (deleted in the Finder)
    /// leaves the list and nothing is said (#899 u7-19c, Round 27 item 6).
    /// Returns whether it was gone.
    private func reloadIfTheArchiveIsGone(_ item: ArchivedItem) -> Bool {
        if FileManager.default.fileExists(atPath: item.fileURL.path) {
            return false
        }
        if selection == SidebarSelection.archived(item.id) {
            selection = nil
        }
        reloadCourses()
        letGoOfAnArchivedGroupThatIsGone()
        return true
    }

    /// Today's alert for an archive that could not be deleted.
    private func showArchiveProblem(_ reason: String) {
        backupProblemTitle = BackupProblemTitle.deletingArchive
        backupProblem = reason
    }

    /// The alert for the archives of a group that could not be deleted, one
    /// reason for each: how many, and the first one's reason, as Delete
    /// Backup says it of several. Nothing is said of none.
    func showArchivesProblem(_ reasons: [String]) {
        guard let first = reasons.first else {
            return
        }
        backupProblemTitle = BackupProblemTitle.deletingArchives
        backupProblem = BackupDeleteWording.archivesNotDeleted(count: reasons.count, reason: first)
    }

    /// The trail's line for a deleted archive: which course or section, and
    /// the file's NAME (a course code and a moment, never page text).
    static func trailLine(forArchive item: ArchivedItem, deletedForGood: Bool) -> String {
        var what: String = "the archive of \(item.courseCode)"
        if let sectionNumber = item.sectionNumber {
            what += " Section \(sectionNumber)"
        }
        if deletedForGood {
            return "deleted " + what + ": " + item.fileURL.lastPathComponent
        }
        return "moved " + what + " to the Trash: " + item.fileURL.lastPathComponent
    }

    /// Finds the teacher's saved backups, newest first.
    static func findBackupItems(in coursesDirectoryURL: URL) -> [BackupItem] {
        let fileManager: FileManager = FileManager.default
        let backupsRoot: URL = coursesDirectoryURL.appendingPathComponent("_backups")
        var found: [BackupItem] = []

        guard let courseFolders = try? fileManager.contentsOfDirectory(
            at: backupsRoot,
            includingPropertiesForKeys: [.isDirectoryKey],
            options: [.skipsHiddenFiles]
        ) else {
            return found
        }

        for courseFolder in courseFolders {
            let courseCode: String = courseFolder.lastPathComponent
            guard let zips = try? fileManager.contentsOfDirectory(
                at: courseFolder,
                includingPropertiesForKeys: nil,
                options: [.skipsHiddenFiles]
            ) else {
                continue
            }
            for zipURL in zips {
                if let item = BackupItem.from(fileURL: zipURL, courseCode: courseCode) {
                    found.append(item)
                }
            }
        }

        found.sort { first, second in
            return first.backedUpAt > second.backedUpAt
        }
        return found
    }

    /// Finds what the teacher has archived, newest first.
    ///
    /// Archives live beside each course's automatic backups; only the ones
    /// named after what was removed belong here — see `ArchivedItem`.
    static func findArchivedItems(in coursesDirectoryURL: URL) -> [ArchivedItem] {
        let fileManager: FileManager = FileManager.default
        let archivesRoot: URL = coursesDirectoryURL.appendingPathComponent("_backups")
        var found: [ArchivedItem] = []

        guard let courseFolders = try? fileManager.contentsOfDirectory(
            at: archivesRoot,
            includingPropertiesForKeys: [.isDirectoryKey],
            options: [.skipsHiddenFiles]
        ) else {
            return found
        }

        for courseFolder in courseFolders {
            let courseCode: String = courseFolder.lastPathComponent
            guard let archives = try? fileManager.contentsOfDirectory(
                at: courseFolder,
                includingPropertiesForKeys: nil,
                options: [.skipsHiddenFiles]
            ) else {
                continue
            }
            for archiveURL in archives {
                if let item = ArchivedItem.from(fileURL: archiveURL, courseCode: courseCode) {
                    found.append(item)
                }
            }
        }

        found.sort { first, second in
            return first.archivedAt > second.archivedAt
        }
        return found
    }

    /// Sets up an empty folder as a fresh working folder: copies the
    /// bundled launcher scripts in (the same files the Docker image's
    /// export-scripts command delivers), marks them executable, creates
    /// `courses/`, and opens the New Course wizard.
    func initializeWorkspace() {
        guard let workspaceURL else {
            return
        }
        // Kept synchronous for callers that are not driving an interface —
        // the tests, chiefly, which assert what lands on disk and would
        // otherwise have to await a background thread to find out.
        //
        // The registry's entry is cleared first because a folder being set
        // up has no toolchain yet, whatever an earlier folder of the same
        // path in this run of the app may have had — the defect row 279
        // fixed.
        ToolchainReadiness.shared.forgetEverything(about: workspaceURL)
        var problem: String? = WorkspaceModel.setUpFolderOnDisk(at: workspaceURL)
        if problem == nil {
            // The recipe, through the one registry (#476), on this thread.
            // Only a copy that FAILED is the folder's problem; a copy already
            // running for the folder (unlikely: a folder being set up had no
            // preview.sh a moment ago) is left to finish on its own.
            ToolchainReadiness.shared.ensure(workspaceURL, synchronously: true)
            if case .failed(let message) = ToolchainReadiness.shared.state(of: workspaceURL) {
                problem = message
            }
        }
        finishInitializing(at: workspaceURL, problem: problem)
    }

    /// The same setup, with the copying done OFF the main thread.
    ///
    /// This is what the button calls. The work is 12,091 files and 65 MB —
    /// see `isInitializingWorkspace` — and on the main thread that is a
    /// beachball over a window that says nothing, which a teacher reads as a
    /// hang rather than as work. Windows reached the same conclusion first
    /// and fixed it the same way (`InitializeWorkspaceAsync`, whose button
    /// says "Setting up…"); this is the mac catching up to it.
    ///
    /// The folder is read once, up front, and the background work is given
    /// nothing but that URL — so it cannot see a `workspaceURL` the teacher
    /// changed while it ran, and everything that touches the model happens
    /// back on the main actor afterwards.
    @MainActor
    func initializeWorkspaceInBackground() async {
        guard let workspaceURL, !isInitializingWorkspace else {
            return
        }
        isInitializingWorkspace = true
        let startedAt: Date = Date()
        // Both touches of the registry happen HERE, on the main actor,
        // never inside the detached work — see `setUpFolderOnDisk`.
        ToolchainReadiness.shared.forgetEverything(about: workspaceURL)
        var problem: String? = await Task.detached(priority: .userInitiated) {
            return WorkspaceModel.setUpFolderOnDisk(at: workspaceURL)
        }.value
        if problem == nil {
            // The recipe, through the one registry (#476): the same copy a
            // stale folder gets, with the banner and the greyed buttons
            // while it runs, and never two copies into one folder at once.
            if let copy = ToolchainReadiness.shared.ensure(workspaceURL, synchronously: false) {
                await copy.value
            }
            if case .failed(let message) = ToolchainReadiness.shared.state(of: workspaceURL) {
                problem = message
            }
        }
        AppLog.interface.info(
            "set up \(LogRedactor.redacting(workspaceURL.path), privacy: .public) in \(String(format: "%.2f", Date().timeIntervalSince(startedAt)), privacy: .public)s"
        )
        isInitializingWorkspace = false
        finishInitializing(at: workspaceURL, problem: problem)
    }

    /// Everything setting up a folder writes to DISK, and nothing else.
    ///
    /// `nonisolated` and touching no model state: it runs on a background
    /// thread, so anything it read from `self` — or from the shared
    /// once-per-run set — would be a race. Its caller does that bookkeeping
    /// on the main actor, on either side of this. Answers with the problem
    /// to report, or nil.
    nonisolated static func setUpFolderOnDisk(at workspaceURL: URL) -> String? {
        let fileManager: FileManager = FileManager.default

        let scriptNames: [String] = ["setup.sh", "preview.sh", "deploy.sh"]
        for scriptName in scriptNames {
            guard let bundledURL = Bundle.main.url(forResource: scriptName, withExtension: nil) else {
                return "Part of the app’s built-in setup files is missing (\(scriptName)) — please reinstall the app."
            }
            let destinationURL: URL = workspaceURL.appendingPathComponent(scriptName)
            do {
                if fileManager.fileExists(atPath: destinationURL.path) {
                    try fileManager.removeItem(at: destinationURL)
                }
                try fileManager.copyItem(at: bundledURL, to: destinationURL)
                try fileManager.setAttributes([.posixPermissions: 0o755], ofItemAtPath: destinationURL.path)
            } catch {
                return "Could not set up this folder: \(error.localizedDescription)"
            }
        }

        do {
            try fileManager.createDirectory(
                at: workspaceURL.appendingPathComponent("courses"),
                withIntermediateDirectories: true
            )
        } catch {
            return "Could not create the courses folder: \(error.localizedDescription)"
        }

        // The build recipe is NOT copied here since #476: the callers hand it
        // to `ToolchainReadiness.ensure`, the one copy a folder ever gets,
        // so a reload during set-up cannot start a second copy into the
        // same `.toolchain`.
        return nil
    }

    /// Reports the outcome and moves the teacher on. Main actor only: it
    /// writes model state the interface is watching.
    @MainActor
    private func finishInitializing(at workspaceURL: URL, problem: String?) {
        if let problem {
            workspaceProblem = problem
            return
        }
        // Setting up an empty synced folder IS the decision to use it: the
        // picker showed the note beside the button, and pressing it is the
        // teacher's answer. Recorded before the reload so the note is not
        // shown a second time.
        // …and only if the folder set up is still the one showing. The copy
        // runs off the main thread, and File › Open Working Folder stays
        // enabled meanwhile: a synced folder chosen during the copy has a
        // decision of its own pending, and finishing the FIRST folder's
        // set-up must not answer it.
        if needsCloudSyncDecision && self.workspaceURL == workspaceURL {
            acknowledgeCloudSync()
        }
        reloadCourses()

        // The natural next step in a fresh folder is creating a course.
        if workspaceProblem == nil {
            isShowingNewCourseWizard = true
        }
    }

    /// True when the folder contains nothing but ignorable clutter
    /// (e.g. the .DS_Store file Finder sprinkles around).
    private func folderIsEffectivelyEmpty(_ folderURL: URL) -> Bool {
        let fileManager: FileManager = FileManager.default
        var entryNames: [String] = []
        do {
            entryNames = try fileManager.contentsOfDirectory(atPath: folderURL.path)
        } catch {
            return false
        }
        for entryName in entryNames {
            if entryName == ".DS_Store" {
                continue
            }
            return false
        }
        return true
    }
}
