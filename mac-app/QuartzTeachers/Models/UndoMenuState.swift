import AppKit
import Foundation
import Synchronization
import Observation

/// One window with a working folder open, as the menu looks for the front
/// one (#899 M2).
@MainActor
struct UndoMenuFolderWindow {

    // MARK: - Stored properties

    let window: NSWindow

    /// Its working folder and selected course; `workingFolderPath` nil when
    /// no folder is open in it.
    let front: UndoMenuFront
}

/// One open window of the built-in assistant, a window on its session's
/// working folder for Edit ▸ Undo and Redo (#899 M6, the review's MEDIUM;
/// Round 24: "Edit > Undo acts on the front window's working folder").
@MainActor
final class UndoMenuAssistantWindow {

    // MARK: - Stored properties

    weak var window: NSWindow?

    let front: UndoMenuFront

    // MARK: - Initializer

    init(window: NSWindow, front: UndoMenuFront) {
        self.window = window
        self.front = front
    }
}

/// The open assistant windows, registered by each window as it appears and
/// taken out as it goes (#899 M6, the review's MEDIUM).
@MainActor
enum UndoMenuAssistantWindows {

    // MARK: - Stored properties

    private(set) static var open: [UndoMenuAssistantWindow] = []

    // MARK: - Functions

    /// `window` shows the assistant of `courseCode` in the working folder at
    /// `workingFolderURL`; a window already registered is registered again
    /// with what it shows now.
    static func register(_ window: NSWindow, workingFolderURL: URL, courseCode: String) {
        forget(window)
        let front: UndoMenuFront = UndoMenuFront(
            workingFolderPath: UndoMenuFront.canonicalFolderPath(of: workingFolderURL), courseCode: courseCode
        )
        open.append(UndoMenuAssistantWindow(window: window, front: front))
    }

    /// `window` is closing, and windows already gone are dropped too.
    static func forget(_ window: NSWindow) {
        var kept: [UndoMenuAssistantWindow] = []
        for entry in open {
            if let shown = entry.window, shown !== window {
                kept.append(entry)
            }
        }
        open = kept
    }
}

/// The app's windows front to back, and those with a working folder model,
/// as the front folder is found from them (#899 M2, M3).
@MainActor
struct UndoMenuWindows {

    // MARK: - Stored properties

    /// `NSApp.orderedWindows`, front to back.
    let ordered: [NSWindow]

    let folderWindows: [UndoMenuFolderWindow]

    // MARK: - Computed properties

    /// No windows at all.
    static var none: UndoMenuWindows {
        return UndoMenuWindows(ordered: [], folderWindows: [])
    }

    /// The working folder of the topmost window with one open, by the
    /// menu's own rule (`UndoMenuState.frontmost`), or nil with none.
    var frontFolderURL: URL? {
        let front: UndoMenuFront = UndoMenuState.frontmost(orderedWindows: ordered, folderWindows: folderWindows)
        guard let path = front.workingFolderPath else {
            return nil
        }
        return URL(fileURLWithPath: path, isDirectory: true)
    }
}

/// What Edit ▸ Undo and Edit ▸ Redo show, as last answered (#899 u7-13): the
/// menu reads `answers` without waiting, and the last answer stays shown
/// until a newer one is ready. Each answer is computed off the main actor
/// (`UndoMenuReading.judgedAnswers`), at the refresh points only, never by
/// a timer: after the list changes in this copy (every step made, every
/// Undo and Redo: `UndoMenuReading.listChanged`, posted when the list's
/// lock is given back after a line was written), when Plantoir becomes the
/// active app (a page edited in Obsidian or the Finder since), when another
/// window comes to the front, when a window closes, when a window's working
/// folder changes, and when anything this copy is doing to courses begins
/// or ends (a preview stopped, a deploy finished: #899 M2, the sweep of
/// tree 31, item 2), seen through Observation, never by polling; and when
/// the Edit menu opens (#1240), so a greyed item left by an earlier look is
/// never what the teacher goes on seeing: the last answer is drawn first,
/// and the open menu again with the new one.
///
/// Which list is read (#899 M2, ruling Round 24): each working folder has
/// its own, and the menu reads the list of the front window's folder only,
/// the front window being the topmost window in `NSApp.orderedWindows` that
/// has a folder open (so with the Settings window in front, the folder
/// window behind it, the folder its changes join); with no folder window,
/// the no-folder list. An answer is shown only while the folder it was
/// judged for is still the front one: another folder brought forward shows
/// plain greyed items until its own answer is ready, never the first
/// folder's step. Which course the front window shows is read when the menu
/// reads `answers`, never at a refresh.
@MainActor
@Observable
final class UndoMenuState {

    // MARK: - Stored properties

    /// Undo's and Redo's answers as last judged, the course not yet put in
    /// brackets.
    private(set) var judged: UndoMenuJudgedAnswers = UndoMenuJudgedAnswers.nothingYet

    /// The front window's folder `judged` was judged for, nil for the
    /// no-folder list.
    private(set) var judgedFolderPath: String?

    /// The list `judged` was judged from: the one an Undo or Redo chosen
    /// now moves. Nil before the first answer, and for a front folder with
    /// no list yet (no step was ever made in it).
    @ObservationIgnored private(set) var judgedJournal: UndoJournal?

    /// How many answers have been shown, observed and read by `answers`: a
    /// menu that reads `answers` is drawn again after every refresh point,
    /// a window closing among them, even when the judged value is the same
    /// and only the front window changed (the review of u7-10c, LOW 4: the
    /// front window is read from `NSApp.orderedWindows` and `windowModels`,
    /// which nothing observes).
    private(set) var answersShown: Int = 0

    /// The newest refresh asked for: an older answer that finishes later is
    /// never shown over a newer one.
    @ObservationIgnored private var newestAsked: Int = 0

    /// Which list each front folder reads: a folder's path, or nil for no
    /// folder window. Called off the main actor (it may read the folder's
    /// identifier from disk).
    @ObservationIgnored let listOfFolder: @Sendable (_ folderPath: String?) -> UndoJournal?

    /// The front window's working folder and selected course, read on the
    /// main actor.
    @ObservationIgnored let frontWindow: @MainActor () -> UndoMenuFront

    /// What this copy is doing to courses now, read on the main actor, and
    /// watched: a change in what it reads is a refresh point.
    @ObservationIgnored let holdsInThisCopy: @MainActor () -> UndoHoldsInThisCopy

    @ObservationIgnored let resolveRoot: @Sendable (UndoWorkingFolder) -> URL?

    /// The network, the tokens in Settings ▸ Deploying and the clock, read
    /// off the main actor at each refresh (#1071 D5).
    @ObservationIgnored let deployFacts: UndoDeployFacts

    @ObservationIgnored private var listening: Task<Void, Never>?

    /// The host asked which version is live when the next Redo is a
    /// Deploy (#1071 D7); nil asks nothing. Read on the main actor.
    @ObservationIgnored let redoHost: @MainActor () -> UndoWebsiteHost?

    /// Each host's answer, kept with the step and the list's state it was
    /// asked for: used only while the Redo offered is still that.
    @ObservationIgnored private var keptHostAnswers: [UndoRedoAsked: UndoRedoHostAnswer] = [:]

    /// Every Redo Deploy already asked about (once each).
    @ObservationIgnored private var askedTheHost: Set<UndoRedoAsked> = []

    /// The Redo Deploy `judged` offers, as it would be asked about.
    @ObservationIgnored private var judgedRedo: UndoRedoAsked?

    /// The askings not yet answered, by their number; each removes itself
    /// when it is answered (the D7 review's LOW 2).
    @ObservationIgnored private var askings: [Int: Task<Void, Never>] = [:]

    /// The number of the newest asking.
    @ObservationIgnored private var newestAsking: Int = 0

    /// The newest asking's number for each Redo asked about: an older
    /// asking that answers after it is dropped (the D7 review's LOW 3).
    @ObservationIgnored private var newestAskingFor: [UndoRedoAsked: Int] = [:]

    /// Raised when Plantoir comes to the front: every Redo Deploy is asked
    /// about again when it is next in front.
    @ObservationIgnored private let cameToTheFront: UndoMenuFlag = UndoMenuFlag()

    @ObservationIgnored private var cameToTheFrontObserver: (any NSObjectProtocol)?

    /// Which watch of the holds is the newest: only its change asks for a
    /// refresh, so watches set at earlier refreshes never add one each.
    @ObservationIgnored private var newestHoldsWatch: Int = 0

    /// Called each time a new answer is shown (a test waits on it).
    @ObservationIgnored var answered: (@MainActor () -> Void)?

    // MARK: - Computed properties

    /// How many askings of the host have not answered yet.
    var askingsUnanswered: Int {
        return askings.count
    }

    /// Undo's and Redo's titles and whether each can be chosen, as the menu
    /// reads them now: the course is put in brackets here, on the main actor,
    /// from the front window as it is at this moment (the review of u7-13,
    /// MEDIUM 1), so choosing another course or closing the last window
    /// needs no refresh point. Another folder in front than the one judged
    /// shows plain greyed items (#899 M2). It reads no files.
    var answers: UndoMenuAnswers {
        _ = answersShown
        let front: UndoMenuFront = frontWindow()
        if front.workingFolderPath != judgedFolderPath {
            return UndoMenuAnswers.nothingYet
        }
        return judged.shown(front: front)
    }

    /// Every refresh point that arrives as a notification. A menu beginning
    /// to track is the Edit menu opening (#1240); another menu opening asks
    /// too, which does no harm.
    nonisolated static var refreshPoints: [Notification.Name] {
        return [
            UndoMenuReading.listChanged,
            UndoMenuReading.frontFolderChanged,
            UndoMenuReading.networkChanged,
            UndoMenuReading.folderDriveChanged,
            NSApplication.didBecomeActiveNotification,
            NSWindow.didBecomeMainNotification,
            NSWindow.willCloseNotification,
            NSMenu.didBeginTrackingNotification
        ]
    }

    // MARK: - Initializer

    init(
        listOfFolder: @escaping @Sendable (_ folderPath: String?) -> UndoJournal? = UndoMenuState.listOfFolder,
        frontWindow: @escaping @MainActor () -> UndoMenuFront = UndoMenuState.frontFolderAndCourse,
        holdsInThisCopy: @escaping @MainActor () -> UndoHoldsInThisCopy = { UndoHoldsInThisCopy.now() },
        resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL? = UndoReach.root,
        deployFacts: UndoDeployFacts = UndoDeployFacts.live,
        redoHost: @escaping @MainActor () -> UndoWebsiteHost? = { UndoRedoChangedSince.appsHost() }
    ) {
        self.listOfFolder = listOfFolder
        self.frontWindow = frontWindow
        self.holdsInThisCopy = holdsInThisCopy
        self.resolveRoot = resolveRoot
        self.deployFacts = deployFacts
        self.redoHost = redoHost
    }

    /// A menu over ONE list, whichever folder is in front: for a test of one
    /// working folder.
    convenience init(
        journal: UndoJournal,
        frontWindow: @escaping @MainActor () -> UndoMenuFront,
        holdsInThisCopy: @escaping @MainActor () -> UndoHoldsInThisCopy = { UndoHoldsInThisCopy.now() },
        resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL? = UndoReach.root,
        deployFacts: UndoDeployFacts = UndoDeployFacts.live,
        redoHost: @escaping @MainActor () -> UndoWebsiteHost? = { UndoRedoChangedSince.appsHost() }
    ) {
        self.init(
            listOfFolder: { (_: String?) -> UndoJournal? in
                return journal
            },
            frontWindow: frontWindow,
            holdsInThisCopy: holdsInThisCopy,
            resolveRoot: resolveRoot,
            deployFacts: deployFacts,
            redoHost: redoHost
        )
    }

    // MARK: - Functions

    /// Asks for a new answer, for the folder in front now, and shows it
    /// once it is ready, unless a newer refresh was asked for meanwhile.
    func refresh() async {
        newestAsked += 1
        let asked: Int = newestAsked
        let folderPath: String? = frontWindow().workingFolderPath
        let holds: UndoHoldsInThisCopy = holdsWatched()
        let fresh: UndoMenuFolderAnswer = await UndoMenuReading.judgedAnswers(
            ofFolder: folderPath, listOfFolder: listOfFolder, inThisCopy: holds, resolveRoot: resolveRoot,
            deployFacts: deployFacts
        )
        // A Redo Deploy offered (#1071 D7): which one, read off the main
        // actor, so the host's answer is used only for it.
        var redoNow: UndoRedoAsked? = nil
        if let journal = fresh.journal, UndoMenuState.mayAskTheHost(about: fresh.answers.redo) {
            redoNow = await UndoRedoChangedSince.asked(in: journal)
        }
        if asked == newestAsked {
            judged = withTheHostsAnswer(fresh.answers, redoNow: redoNow)
            judgedRedo = redoNow
            judgedFolderPath = folderPath
            judgedJournal = fresh.journal
            answersShown += 1
            // Coming to the front forgets every asking, of every folder,
            // so a folder not in front now is asked again when it is (the
            // D7 review's LOW 1).
            if cameToTheFront.lower() {
                askedTheHost.removeAll()
            }
            if let redoNow, let journal = fresh.journal {
                if !askedTheHost.contains(redoNow) {
                    askTheHost(about: redoNow, in: journal)
                }
            }
            answered?()
        }
    }

    /// `answers` with Redo greyed when the host's kept answer for the Redo
    /// offered now says its website was changed after the Undo (#1071 D7).
    func withTheHostsAnswer(_ answers: UndoMenuJudgedAnswers, redoNow: UndoRedoAsked?) -> UndoMenuJudgedAnswers {
        guard let redoNow else {
            return answers
        }
        return UndoRedoChangedSince.applied(keptHostAnswers[redoNow], now: redoNow, to: answers)
    }

    /// Whether `redo` is one the host may be asked about: a Redo Deploy
    /// offered (one greyed already, or a deploy made since, asks nothing).
    nonisolated static func mayAskTheHost(about redo: UndoMenuJudgedAnswer) -> Bool {
        return redo.isEnabled && redo.seq != nil && redo.actionKey == UndoDeployOffer.deployActionKey
    }

    /// Asks the host, off the main actor, which version is live for the
    /// Redo Deploy `redo` names; until it answers the Redo stays offered.
    /// An answer for the Redo still offered refreshes the menu.
    private func askTheHost(about redo: UndoRedoAsked, in journal: UndoJournal) {
        guard let host = redoHost() else {
            return
        }
        askedTheHost.insert(redo)
        newestAsking += 1
        let number: Int = newestAsking
        newestAskingFor[redo] = number
        let asking: Task<Void, Never> = Task { @MainActor [weak self] in
            let answer: UndoRedoHostAnswer? = await UndoRedoChangedSince.ask(redo, in: journal, host: host)
            guard let self else {
                return
            }
            self.askings[number] = nil
            guard let answer else {
                return
            }
            if self.newestAskingFor[redo] != number {
                return
            }
            // The same answer again changes nothing: no refresh, so asking
            // can never feed itself.
            if self.keptHostAnswers[answer.asked] == answer {
                return
            }
            self.keptHostAnswers[answer.asked] = answer
            if answer.asked == self.judgedRedo {
                await self.refresh()
            }
        }
        askings[number] = asking
    }

    /// Returns once every asking of the host has answered, and the menu
    /// with it (for a test, which never waits on a clock).
    func hostAnswered() async {
        while let entry = askings.first {
            let asking: Task<Void, Never> = entry.value
            await asking.value
            askings[entry.key] = nil
        }
    }

    /// Plantoir came to the front: the next answer asks the host again.
    func noteCameToTheFront() {
        cameToTheFront.raise()
    }

    /// What this copy holds now, read so that the next change in anything
    /// it reads asks for one refresh (the sweep of tree 31, item 2: Stop
    /// after Publish Pages during a preview brings Undo back at once).
    private func holdsWatched() -> UndoHoldsInThisCopy {
        newestHoldsWatch += 1
        let watch: Int = newestHoldsWatch
        var holds: UndoHoldsInThisCopy = UndoHoldsInThisCopy.nothing
        withObservationTracking {
            holds = holdsInThisCopy()
        } onChange: { [weak self] in
            Task { @MainActor in
                guard let self else {
                    return
                }
                if watch == self.newestHoldsWatch {
                    await self.refresh()
                }
            }
        }
        return holds
    }

    /// Refreshes at every refresh point until `stopListening`.
    func startListening() {
        if listening != nil {
            return
        }
        // Raised as the notification is posted, before the refresh it
        // brings (#1071 D7).
        let flag: UndoMenuFlag = cameToTheFront
        cameToTheFrontObserver = NotificationCenter.default.addObserver(
            forName: NSApplication.didBecomeActiveNotification, object: nil, queue: nil
        ) { _ in
            flag.raise()
        }
        let points: AsyncStream<Void> = UndoMenuState.arrivals(of: UndoMenuState.refreshPoints)
        listening = Task { @MainActor [weak self] in
            for await _ in points {
                guard let self else {
                    return
                }
                await self.refresh()
            }
        }
    }

    func stopListening() {
        listening?.cancel()
        listening = nil
        if let observer = cameToTheFrontObserver {
            NotificationCenter.default.removeObserver(observer)
            cameToTheFrontObserver = nil
        }
    }

    /// One arrival for each posting of any of `names`.
    nonisolated static func arrivals(of names: [Notification.Name]) -> AsyncStream<Void> {
        return AsyncStream<Void>(bufferingPolicy: .bufferingNewest(1)) { continuation in
            var tokens: [any NSObjectProtocol] = []
            for name in names {
                let token: any NSObjectProtocol = NotificationCenter.default.addObserver(
                    forName: name, object: nil, queue: nil
                ) { _ in
                    continuation.yield(())
                }
                tokens.append(token)
            }
            // The tokens go behind a lock, so the end of the stream may
            // remove them from any thread (#1094).
            let observers: NotificationTokens = NotificationTokens(tokens)
            continuation.onTermination = { _ in
                observers.removeAll()
            }
        }
    }


    /// The list the menu reads with `folderPath` in front: that working
    /// folder's own (nil when the folder has no identifier yet, so no step
    /// was ever made in it), or the no-folder list with no folder window.
    nonisolated static func listOfFolder(_ folderPath: String?) -> UndoJournal? {
        guard let folderPath else {
            return UndoJournalLocation.noFolderJournal()
        }
        let root: URL = URL(fileURLWithPath: folderPath, isDirectory: true)
        return UndoJournalLocation.existingJournal(forWorkingFolderAt: root)
    }

    /// The front window's working folder and the course selected in it: the
    /// topmost window with a folder open (#899 M2), so the Settings window
    /// or any other window in front of it is passed over.
    static func frontFolderAndCourse() -> UndoMenuFront {
        let windows: UndoMenuWindows = windowsNow()
        return frontmost(orderedWindows: windows.ordered, folderWindows: windows.folderWindows)
    }

    /// The app's windows now, each folder window with its working folder
    /// and selected course; none before the application object exists (the
    /// app's model is made before it).
    static func windowsNow() -> UndoMenuWindows {
        guard let application = NSApp else {
            return UndoMenuWindows.none
        }
        let folderWindows: [UndoMenuFolderWindow] = folderWindows(
            models: WorkspaceModel.windowModels, assistantWindows: UndoMenuAssistantWindows.open, withCourses: true
        )
        return UndoMenuWindows(ordered: application.orderedWindows, folderWindows: folderWindows)
    }

    /// Every window on a working folder, as the one rule reads them: each
    /// main window's model, and each open assistant window as a window on
    /// its session's folder and course (#899 M6, the review's MEDIUM), so
    /// with the assistant in front Edit ▸ Undo acts on its folder.
    static func folderWindows(
        models: [WorkspaceModel], assistantWindows: [UndoMenuAssistantWindow], withCourses: Bool
    ) -> [UndoMenuFolderWindow] {
        var found: [UndoMenuFolderWindow] = []
        for model in models {
            if let window = model.window {
                var courseCode: String? = nil
                if withCourses {
                    courseCode = model.selectedCourse?.code
                }
                let front: UndoMenuFront = UndoMenuFront(workingFolderPath: model.undoMenuFolderPath, courseCode: courseCode)
                found.append(UndoMenuFolderWindow(window: window, front: front))
            }
        }
        for assistant in assistantWindows {
            if let window = assistant.window {
                found.append(UndoMenuFolderWindow(window: window, front: assistant.front))
            }
        }
        return found
    }

    /// The model an Undo or Redo chosen in `found` belongs to (#899 M4):
    /// the main window itself, or, for an assistant window in front, the
    /// topmost main window on the same working folder (#899 M6).
    static func windowModel(
        of found: UndoMenuFolderWindow, models: [WorkspaceModel], orderedWindows: [NSWindow]
    ) -> WorkspaceModel? {
        for model in models where model.window === found.window {
            return model
        }
        for window in orderedWindows {
            for model in models where model.window === window {
                if model.undoMenuFolderPath != nil && model.undoMenuFolderPath == found.front.workingFolderPath {
                    return model
                }
            }
        }
        return nil
    }

    /// The first of `orderedWindows`, front to back, that is one of
    /// `folderWindows` with a folder open; with none, `noWindow`.
    static func frontmost(orderedWindows: [NSWindow], folderWindows: [UndoMenuFolderWindow]) -> UndoMenuFront {
        guard let found = frontmostFolderWindow(orderedWindows: orderedWindows, folderWindows: folderWindows) else {
            return UndoMenuFront.noWindow
        }
        return found.front
    }

    /// The window `frontmost` reads, itself: the one rule, also for the
    /// window an Undo or Redo was chosen in (#899 M4).
    static func frontmostFolderWindow(orderedWindows: [NSWindow], folderWindows: [UndoMenuFolderWindow]) -> UndoMenuFolderWindow? {
        for window in orderedWindows {
            for folderWindow in folderWindows where folderWindow.window === window {
                if folderWindow.front.workingFolderPath != nil {
                    return folderWindow
                }
            }
        }
        return nil
    }

    /// The model of the window the teacher is in: the front folder window,
    /// by the same rule as the menu's (#899 M4), or nil with none.
    static func frontmostWindowModel() -> WorkspaceModel? {
        guard let application = NSApp else {
            return nil
        }
        let folderWindows: [UndoMenuFolderWindow] = folderWindows(
            models: WorkspaceModel.windowModels, assistantWindows: UndoMenuAssistantWindows.open, withCourses: false
        )
        guard let found = frontmostFolderWindow(orderedWindows: application.orderedWindows, folderWindows: folderWindows) else {
            return nil
        }
        return windowModel(of: found, models: WorkspaceModel.windowModels, orderedWindows: application.orderedWindows)
    }
}

/// A flag raised from any thread and lowered by the menu (#1071 D7).
nonisolated final class UndoMenuFlag: Sendable {

    // MARK: - Stored properties

    /// Whether it is raised, under a `Mutex` the compiler checks (#1094).
    private let raised: Mutex<Bool> = Mutex(false)

    // MARK: - Functions

    func raise() {
        raised.withLock { (isRaised: inout Bool) -> Void in
            isRaised = true
        }
    }

    /// Lowers it; true when it was raised.
    func lower() -> Bool {
        return raised.withLock { (isRaised: inout Bool) -> Bool in
            let was: Bool = isRaised
            isRaised = false
            return was
        }
    }
}
