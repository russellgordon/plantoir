import AppKit
import Foundation
import Observation

/// What Edit ▸ Undo and Edit ▸ Redo show, as last answered (#899 u7-13): the
/// menu reads `answers` without waiting, and the last answer stays shown
/// until a newer one is ready. Each answer is computed off the main actor
/// (`UndoMenuReading.answers`), at the refresh points only, never by a
/// timer: after the list changes in this copy (every step made, every Undo
/// and Redo: `UndoMenuReading.listChanged`, posted when the list's lock is
/// given back after a line was written), when Plantoir becomes the active
/// app (a page edited in Obsidian or the Finder since), and when another
/// window comes to the front, and when a window closes. Which course the front window shows is read
/// when the menu reads `answers`, never at a refresh. The menu itself is
/// wired by u7-14.
@MainActor
@Observable
final class UndoMenuState {

    // MARK: - Stored properties

    /// Undo's and Redo's answers as last judged, the course not yet put in
    /// brackets.
    private(set) var judged: UndoMenuJudgedAnswers = UndoMenuJudgedAnswers.nothingYet

    /// How many answers have been shown, observed and read by `answers`: a
    /// menu that reads `answers` is drawn again after every refresh point,
    /// a window closing among them, even when the judged value is the same
    /// and only the front window changed (the review of u7-10c, LOW 4: the
    /// front window is read from `isMainWindow` and `windowModels`, which
    /// nothing observes).
    private(set) var answersShown: Int = 0

    /// The newest refresh asked for: an older answer that finishes later is
    /// never shown over a newer one.
    @ObservationIgnored private var newestAsked: Int = 0

    @ObservationIgnored let journal: UndoJournal

    /// The front window's working folder and selected course, read on the
    /// main actor.
    @ObservationIgnored let frontWindow: @MainActor () -> UndoMenuFront

    /// What this copy is doing to courses now, read on the main actor.
    @ObservationIgnored let holdsInThisCopy: @MainActor () -> UndoHoldsInThisCopy

    @ObservationIgnored let resolveRoot: @Sendable (UndoWorkingFolder) -> URL?

    @ObservationIgnored private var listening: Task<Void, Never>?

    /// Called each time a new answer is shown (a test waits on it).
    @ObservationIgnored var answered: (@MainActor () -> Void)?

    // MARK: - Computed properties

    /// Undo's and Redo's titles and whether each can be chosen, as the menu
    /// reads them now: the course is put in brackets here, on the main actor,
    /// from the front window as it is at this moment (the review of u7-13,
    /// MEDIUM 1), so choosing another course, opening another working folder
    /// in the window or closing the last window needs no refresh point. It
    /// reads no files.
    var answers: UndoMenuAnswers {
        _ = answersShown
        let front: UndoMenuFront = frontWindow()
        return judged.shown(front: front)
    }

    /// Every refresh point that arrives as a notification.
    nonisolated static var refreshPoints: [Notification.Name] {
        return [
            UndoMenuReading.listChanged,
            NSApplication.didBecomeActiveNotification,
            NSWindow.didBecomeMainNotification,
            NSWindow.willCloseNotification
        ]
    }

    // MARK: - Initializer

    init(
        journal: UndoJournal,
        frontWindow: @escaping @MainActor () -> UndoMenuFront = UndoMenuState.mainWindowsFolderAndCourse,
        holdsInThisCopy: @escaping @MainActor () -> UndoHoldsInThisCopy = { UndoHoldsInThisCopy.now() },
        resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL? = UndoReach.root
    ) {
        self.journal = journal
        self.frontWindow = frontWindow
        self.holdsInThisCopy = holdsInThisCopy
        self.resolveRoot = resolveRoot
    }

    // MARK: - Functions

    /// Asks for a new answer and shows it once it is ready, unless a newer
    /// refresh was asked for meanwhile.
    func refresh() async {
        newestAsked += 1
        let asked: Int = newestAsked
        let holds: UndoHoldsInThisCopy = holdsInThisCopy()
        let fresh: UndoMenuJudgedAnswers = await UndoMenuReading.judgedAnswers(
            journal: journal, inThisCopy: holds, resolveRoot: resolveRoot
        )
        if asked == newestAsked {
            judged = fresh
            answersShown += 1
            answered?()
        }
    }

    /// Refreshes at every refresh point until `stopListening`.
    func startListening() {
        if listening != nil {
            return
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
            // `nonisolated(unsafe)` for the tokens alone: they are handed
            // straight back to the notification centre, which is
            // thread-safe, and touched nowhere else.
            nonisolated(unsafe) let observers: [any NSObjectProtocol] = tokens
            continuation.onTermination = { _ in
                for observer in observers {
                    NotificationCenter.default.removeObserver(observer)
                }
            }
        }
    }

    /// The main window's working folder and the course selected in it.
    static func mainWindowsFolderAndCourse() -> UndoMenuFront {
        for model in WorkspaceModel.windowModels where model.window?.isMainWindow == true {
            return UndoMenuFront(workingFolderPath: model.undoMenuFolderPath, courseCode: model.selectedCourse?.code)
        }
        return UndoMenuFront.noWindow
    }
}
