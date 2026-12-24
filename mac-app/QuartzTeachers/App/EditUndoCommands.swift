import AppKit
import Observation
import SwiftUI
import WebKit

/// Edit ▸ Undo (⌘Z) and Edit ▸ Redo (⇧⌘Z) for the front window's working
/// folder's list (#899 u7-14, U7g, #989; M2: each folder has its own list,
/// and the items read the front one's, `UndoMenuState`). Apple's "Undo and redo": "Place undo and redo commands in the
/// Edit menu and support the standard keyboard shortcuts. Mac users expect to
/// find undo and redo at the top of the Edit menu; they also expect to use
/// Command–Z and Shift–Command–Z to perform undo and redo, respectively."
///
/// The items replace the system's group, so the case the system used to
/// cover is built back here: while a text field or a web view has focus they
/// undo and redo typing in it (Russell, #989: "Typing in a text field keeps
/// its own undo."; a web view's text boxes the same, #899 u7-14d),
/// and while a sheet or an alert is open the list's items are greyed
/// (2026-11-19 ruling 1). The keys belong to these visible items; nothing
/// else catches them.
struct EditUndoCommands: Commands {

    // MARK: - Stored properties

    var model: EditUndoCommandsModel

    // MARK: - Body

    var body: some Commands {
        CommandGroup(replacing: .undoRedo) {
            EditUndoButton(model: model, direction: .backward)
            EditUndoButton(model: model, direction: .forward)
        }
    }
}

/// One of the two items, titled and greyed as the model says.
struct EditUndoButton: View {

    // MARK: - Stored properties

    var model: EditUndoCommandsModel

    let direction: UndoDirection

    // MARK: - Body

    var body: some View {
        let item: EditUndoItem = model.item(direction)
        Button {
            Task { @MainActor in
                await model.choose(direction)
            }
        } label: {
            // A second Text in a menu item's label is shown by macOS as its
            // subtitle, under the title (#1071 D5: why a deploy's Undo is
            // greyed; nil for every other item).
            Text(item.title)
            if let reason = item.reason {
                Text(reason)
            }
        }
        .keyboardShortcut(EditUndoCommandsModel.shortcut(direction))
        .disabled(!item.isEnabled)
    }
}

/// Where a chosen item goes.
nonisolated enum EditUndoRoute: Equatable, Sendable {
    /// The focused text field's own undo or redo of typing.
    case typing
    /// The one list's newest step.
    case theList
    /// Nothing: the item is greyed.
    case greyed
}

/// What Edit ▸ Undo or Edit ▸ Redo did when the built-in assistant's
/// window asked for it (#899 u7-16, ruling 15 as replaced): "undo that" and
/// "redo that" are the menu's own items, on the window's working folder.
nonisolated enum EditUndoForTheWindow: Equatable, Sendable {
    /// The step moved; the item's title as the menu drew it from the
    /// window's folder and course ("Undo Add Section").
    case moved(title: String)
    /// The item was greyed: nothing moved and the menu says nothing.
    case greyed
    /// Nothing moved, and the menu says these words (Round 21).
    case refused(EditUndoMessage)
    /// Cancel was chosen at the Obsidian question: nothing moved, the menu
    /// says nothing, and the window says so (Round 37 number 3); the item's
    /// title as the menu drew it.
    case cancelled(title: String)
    /// Nothing moved: the step was refused and is still on the list, but
    /// no words are ruled for why (a file of Plantoir's own, a step this
    /// version cannot read). The menu says nothing; so does the window,
    /// never "nothing to undo" (the review of Mac A, M1).
    case refusedWithoutWords
    /// Nothing moved, and the menu says nothing (not available, nothing to
    /// undo, another step newest).
    case movedNothing
}

/// One item as the menu shows it.
nonisolated struct EditUndoItem: Equatable, Sendable {

    // MARK: - Stored properties

    let title: String

    let isEnabled: Bool

    let route: EditUndoRoute

    /// The line shown under the greyed item saying why (#1071 D5), or nil.
    var reason: String? = nil
}

/// What the key window holds, read on the main actor when the items are
/// drawn and when one is chosen.
nonisolated struct EditUndoFocus: Equatable, Sendable {

    // MARK: - Stored properties

    /// A sheet or an alert is open (2026-11-19 ruling 1).
    let sheetOrAlertIsOpen: Bool

    /// A text field has focus, or a web view with any typing history of
    /// its own (the website preview's search box, the code runner's text
    /// area and input box; #899 u7-14d): typing keeps its own undo, and an
    /// item with nothing to move is greyed, never the list's.
    let textFieldHasFocus: Bool

    /// The field's own titles ("Undo Typing"), nil when it has nothing to
    /// undo or redo.
    let typingUndoTitle: String?

    let typingRedoTitle: String?

    // MARK: - Computed properties

    static var nothing: EditUndoFocus {
        return EditUndoFocus(sheetOrAlertIsOpen: false, textFieldHasFocus: false, typingUndoTitle: nil, typingRedoTitle: nil)
    }

    // MARK: - Functions

    /// Whether a sheet or an alert is open: an app-modal alert, or a sheet
    /// on any of `everyWindow` (#899 u7-14c, MEDIUM 3).
    @MainActor
    static func sheetOrAlertIsOpen(keyWindow: NSWindow?, modalWindow: NSWindow?, everyWindow: [NSWindow]) -> Bool {
        if modalWindow != nil {
            return true
        }
        if let keyWindow {
            if keyWindow.isSheet || keyWindow.attachedSheet != nil {
                return true
            }
        }
        // A sheet in ANY window greys the list's items, not the key
        // window's alone.
        for window in everyWindow {
            if window.attachedSheet != nil {
                return true
            }
        }
        return false
    }

    /// The key window as it is now.
    @MainActor
    static func now() -> EditUndoFocus {
        let keyWindow: NSWindow? = NSApp.keyWindow
        let sheetOpen: Bool = sheetOrAlertIsOpen(keyWindow: keyWindow, modalWindow: NSApp.modalWindow, everyWindow: NSApp.windows)
        return reading(firstResponder: keyWindow?.firstResponder, sheetOrAlertIsOpen: sheetOpen)
    }

    /// What `firstResponder` holds. An editable `NSTextView` (every text
    /// field's field editor) is typing, titled by its own undo manager.
    /// Anything inside a `WKWebView` is typing only while its undo manager
    /// can undo or redo: then both items are the page's, so a second
    /// Command-Z after undoing the typing does nothing (the sweep of int31,
    /// item 1); a page clicked to read, with no typing history, leaves both
    /// items to the list (the review of u7-14d, MEDIUM 1). Measured in a real window (#899
    /// u7-14d): with a page's `<textarea>` or `<input>` focused, the first
    /// responder is the `WKWebView` itself, its undo manager is the window's,
    /// typing makes "Undo Typing" and "Redo Typing", and `undo:` sent down
    /// the chain undoes it; with nothing typed it can undo nothing.
    @MainActor
    static func reading(firstResponder: NSResponder?, sheetOrAlertIsOpen sheetOpen: Bool) -> EditUndoFocus {
        var typingHasFocus: Bool = false
        if let textView = firstResponder as? NSTextView, textView.isEditable {
            typingHasFocus = true
        }
        let webViewHasFocus: Bool = isInsideAWebView(firstResponder)
        guard typingHasFocus || webViewHasFocus, let responder = firstResponder else {
            return EditUndoFocus(sheetOrAlertIsOpen: sheetOpen, textFieldHasFocus: false, typingUndoTitle: nil, typingRedoTitle: nil)
        }
        var undoTitle: String? = nil
        var redoTitle: String? = nil
        if let manager = responder.undoManager {
            if manager.canUndo {
                undoTitle = manager.undoMenuItemTitle
            }
            if manager.canRedo {
                redoTitle = manager.redoMenuItemTitle
            }
        }
        let webViewHasTypingHistory: Bool = webViewHasFocus && (undoTitle != nil || redoTitle != nil)
        if !typingHasFocus && !webViewHasTypingHistory {
            return EditUndoFocus(sheetOrAlertIsOpen: sheetOpen, textFieldHasFocus: false, typingUndoTitle: nil, typingRedoTitle: nil)
        }
        return EditUndoFocus(sheetOrAlertIsOpen: sheetOpen, textFieldHasFocus: true, typingUndoTitle: undoTitle, typingRedoTitle: redoTitle)
    }

    /// Whether `responder` is a `WKWebView` or a view inside one.
    @MainActor
    static func isInsideAWebView(_ responder: NSResponder?) -> Bool {
        var view: NSView? = responder as? NSView
        while let current = view {
            if current is WKWebView {
                return true
            }
            view = current.superview
        }
        return false
    }
}

/// The items' titles, whether each can be chosen, and what choosing one
/// does.
@MainActor
@Observable
final class EditUndoCommandsModel {

    // MARK: - Stored properties

    let menuState: UndoMenuState

    /// Bumped at each moment the key window's focus may have changed, so
    /// the items are drawn again (focus itself is not observed).
    private(set) var focusChanges: Int = 0

    /// The vaults open in Obsidian now; a test names its own.
    @ObservationIgnored var openVaultPaths: @MainActor () -> [String] = { () -> [String] in
        return FolderActions.openVaultPathsNow
    }

    @ObservationIgnored let focus: @MainActor () -> EditUndoFocus

    /// The list's move, run off the main actor, of the step the item named
    /// alone (#899 u7-14c, MEDIUM 4), in the list the item was judged from:
    /// the front folder's (#899 M2).
    @ObservationIgnored let move: @Sendable (UndoDirection, UndoJudgedStep, UndoJournal) async -> UndoOutcome

    /// The focused text field's own undo or redo.
    @ObservationIgnored let typing: @MainActor (UndoDirection) -> Void

    /// Shows the step's working folder with the course as it is now called
    /// selected, or none when it is gone, and the folder's path, in the
    /// window Undo was chosen in (read at the choice, `windowChosenIn`).
    @ObservationIgnored let showCourse: @MainActor (_ course: String?, _ folderPath: String?, _ chosenIn: WorkspaceModel?) -> Void

    /// Says one of the contract's sentences once.
    @ObservationIgnored let say: @MainActor (String) -> Void

    /// Whether the step the item named needs Obsidian closed first
    /// (`UndoObsidianHold`), judged off the main actor (#899 u7-14c, HIGH 2),
    /// or is no longer the step to move (u7-19d).
    @ObservationIgnored let obsidianCheck: @MainActor (UndoDirection, UndoJudgedStep, UndoJournal) async -> UndoObsidianHold.Answer

    /// Asks the hold's question; true only for the button that closes
    /// Obsidian and takes the step, false for Cancel.
    @ObservationIgnored let askToCloseObsidian: @MainActor (UndoObsidianHold.Request, UndoDirection) async -> Bool

    /// Closes Obsidian, runs the move, and opens the vaults again
    /// (`WorkspaceModel.closingObsidian`), answering the move's outcome; nil
    /// when Obsidian was still running after the quit, so nothing moved
    /// (#899 u7-25, Round 28 number 4).
    @ObservationIgnored let closingObsidian: @MainActor (UndoObsidianHold.Request, @escaping @MainActor () async -> UndoOutcome) async -> UndoOutcome?

    /// Says an alert with its own title and message (#899 u7-25: "Obsidian
    /// didn’t close").
    @ObservationIgnored let sayTitled: @MainActor (_ title: String, _ message: String) -> Void

    /// Reads the step the item named, and its pages' texts, just before
    /// the move (#899 u7-15); nil when there is no such step.
    @ObservationIgnored let readBeforeTheMove: @MainActor (UndoJudgedStep, UndoJournal, String?) async -> UndoDeployOffer.Before?

    /// After a move: the offer to deploy, from what was read before it,
    /// the folder the list belongs to, and the window Undo was chosen in
    /// (#899 u7-15, `WorkspaceModel.offerToDeployAfterTheMove`).
    @ObservationIgnored let offerToDeploy: @MainActor (UndoOutcome, UndoDeployOffer.Before?, String?, WorkspaceModel?) -> Void

    /// The window the teacher is in, read when Undo or Redo is chosen,
    /// before any question or move: a window brought forward meanwhile is
    /// not the one the course is shown in or the offer goes to (the review
    /// of u7-15, LOW 1).
    @ObservationIgnored let windowChosenIn: @MainActor () -> WorkspaceModel?

    /// After a step whose result is on the section's page moved: its course
    /// AND section shown (`itsResultIsOnTheSectionsPage`; Apple's "Show the
    /// results of an undo or redo").
    @ObservationIgnored let showSection: @MainActor (_ course: String, _ section: Int, _ folderPath: String?, _ chosenIn: WorkspaceModel?) -> Void

    /// After Undo took back a Roll Over whose new website was deployed
    /// since (#899 u7-28, Round 22 number 1): the question, answering true
    /// for Delete Website; and the host that deletes it.
    @ObservationIgnored let askAboutTheNewWebsite: @MainActor (_ title: String, _ message: String) async -> Bool

    /// The alert when that website could not be deleted (Round 35 number
    /// 1), answering true for Try Again.
    @ObservationIgnored let tellTheNewWebsiteWasNotDeleted: @MainActor (_ title: String, _ message: String) async -> Bool

    @ObservationIgnored let newWebsiteHost: @MainActor () async -> UndoWebsiteHost

    @ObservationIgnored private var listening: Task<Void, Never>?

    /// Each window's first responder, watched from the first time it
    /// becomes key, so focus moving with nothing typed redraws the items
    /// (the review of u7-14, LOW 8).
    @ObservationIgnored private var firstResponderWatches: [ObjectIdentifier: NSKeyValueObservation] = [:]

    @ObservationIgnored private var becameKeyObserver: (any NSObjectProtocol)?

    /// Each watched window's close, which ends its watch.
    @ObservationIgnored private var windowCloseObservers: [ObjectIdentifier: any NSObjectProtocol] = [:]

    /// Set while one choice of Undo or Redo runs (#899 u7-19d): a second
    /// press meanwhile, such as a quick double Command-Z while the first
    /// waits on its Obsidian check, does nothing.
    @ObservationIgnored private(set) var choosing: Bool = false

    /// The app's own model, for the built-in assistant's window, which
    /// asks the same items for "undo that" and "redo that" (#899 u7-16).
    static private(set) weak var theApp: EditUndoCommandsModel?

    // MARK: - Initializer

    init(
        menuState: UndoMenuState,
        focus: @escaping @MainActor () -> EditUndoFocus,
        move: @escaping @Sendable (UndoDirection, UndoJudgedStep, UndoJournal) async -> UndoOutcome,
        typing: @escaping @MainActor (UndoDirection) -> Void,
        showCourse: @escaping @MainActor (_ course: String?, _ folderPath: String?, _ chosenIn: WorkspaceModel?) -> Void,
        say: @escaping @MainActor (String) -> Void,
        obsidianCheck: @escaping @MainActor (UndoDirection, UndoJudgedStep, UndoJournal) async -> UndoObsidianHold.Answer = { (_: UndoDirection, _: UndoJudgedStep, _: UndoJournal) async -> UndoObsidianHold.Answer in
            return UndoObsidianHold.Answer.noQuestion
        },
        askToCloseObsidian: @escaping @MainActor (UndoObsidianHold.Request, UndoDirection) async -> Bool = { (_: UndoObsidianHold.Request, _: UndoDirection) async -> Bool in
            return false
        },
        closingObsidian: @escaping @MainActor (UndoObsidianHold.Request, @escaping @MainActor () async -> UndoOutcome) async -> UndoOutcome? = { (_: UndoObsidianHold.Request, act: @escaping @MainActor () async -> UndoOutcome) async -> UndoOutcome? in
            return await act()
        },
        sayTitled: @escaping @MainActor (_ title: String, _ message: String) -> Void = { (_: String, _: String) in },
        readBeforeTheMove: @escaping @MainActor (UndoJudgedStep, UndoJournal, String?) async -> UndoDeployOffer.Before? = { (_: UndoJudgedStep, _: UndoJournal, _: String?) async -> UndoDeployOffer.Before? in
            return nil
        },
        offerToDeploy: @escaping @MainActor (UndoOutcome, UndoDeployOffer.Before?, String?, WorkspaceModel?) -> Void = { (_: UndoOutcome, _: UndoDeployOffer.Before?, _: String?, _: WorkspaceModel?) in },
        windowChosenIn: @escaping @MainActor () -> WorkspaceModel? = { () -> WorkspaceModel? in
            return nil
        },
        showSection: @escaping @MainActor (_ course: String, _ section: Int, _ folderPath: String?, _ chosenIn: WorkspaceModel?) -> Void = { (_: String, _: Int, _: String?, _: WorkspaceModel?) in },
        askAboutTheNewWebsite: @escaping @MainActor (_ title: String, _ message: String) async -> Bool = { (_: String, _: String) async -> Bool in
            return false
        },
        tellTheNewWebsiteWasNotDeleted: @escaping @MainActor (_ title: String, _ message: String) async -> Bool = { (_: String, _: String) async -> Bool in
            return false
        },
        newWebsiteHost: @escaping @MainActor () async -> UndoWebsiteHost = { () async -> UndoWebsiteHost in
            return UndoNoWebsiteHost()
        }
    ) {
        self.menuState = menuState
        self.focus = focus
        self.move = move
        self.typing = typing
        self.showCourse = showCourse
        self.say = say
        self.obsidianCheck = obsidianCheck
        self.askToCloseObsidian = askToCloseObsidian
        self.closingObsidian = closingObsidian
        self.sayTitled = sayTitled
        self.readBeforeTheMove = readBeforeTheMove
        self.offerToDeploy = offerToDeploy
        self.windowChosenIn = windowChosenIn
        self.showSection = showSection
        self.askAboutTheNewWebsite = askAboutTheNewWebsite
        self.tellTheNewWebsiteWasNotDeleted = tellTheNewWebsiteWasNotDeleted
        self.newWebsiteHost = newWebsiteHost
    }

    // MARK: - Functions

    /// Whether what a step changed is seen on its section's page: a deploy's
    /// " — Edited" (#1071 D4a), and the line the band's Dismiss took away
    /// (#991). Every other step shows its course.
    static func itsResultIsOnTheSectionsPage(_ actionKey: String?) -> Bool {
        return actionKey == UndoDeployOffer.deployActionKey
            || actionKey == LinksChecklistAnswered.dismissActionKey
    }

    /// The app's model.
    static func forTheApp() -> EditUndoCommandsModel {
        // One list per working folder (#899 M1); the menu reads the front
        // window's folder's list, or the no-folder list with no folder
        // window (M2).
        let state: UndoMenuState = UndoMenuState()
        let model: EditUndoCommandsModel = EditUndoCommandsModel(
            menuState: state,
            focus: { EditUndoFocus.now() },
            move: { (direction: UndoDirection, named: UndoJudgedStep, journal: UndoJournal) async -> UndoOutcome in
                // Judged, leased and moved by the one path (u7-12, u7-10c):
                // the list's `undoNewestAndRederive` or
                // `redoNewestAndRederive`, off the main actor, of the step
                // the item named alone (u7-14c).
                // A web host's leg goes through the real hosts (#1071 D4a),
                // off the main actor inside the move; every other place as
                // before. The Account ID is read on the main actor.
                let accountID: String = await MainActor.run {
                    return AppSettings.shared.cloudflareAccountID
                }
                let website: UndoWebsiteHostOverHTTPS = UndoWebsiteHostOverHTTPS(cloudflareAccountID: accountID)
                return await UndoLeaseTaking.move(
                    direction, in: journal, named: named, places: UndoMovePlaces(website: website)
                )
            },
            typing: { (direction: UndoDirection) in
                EditUndoCommandsModel.sendToTheFocusedField(direction)
            },
            showCourse: { (course: String?, folderPath: String?, chosenIn: WorkspaceModel?) in
                // Every window on the folder shows the result; the course is
                // selected in the window Undo was chosen in (#899 M4).
                WorkspaceModel.showTheResult(
                    ofStepInFolderAt: folderPath, course: course, chosenIn: chosenIn
                )
            },
            say: { (sentence: String) in
                EditUndoCommandsModel.sayOnce(sentence)
            },
            obsidianCheck: { (direction: UndoDirection, named: UndoJudgedStep, journal: UndoJournal) async -> UndoObsidianHold.Answer in
                // The open vaults as the rename reads them; the list judged
                // off the main actor, about the step the item named.
                let openVaultPaths: [String] = FolderActions.openVaultPathsNow
                if openVaultPaths.isEmpty {
                    return UndoObsidianHold.Answer.noQuestion
                }
                return await EditUndoCommandsModel.obsidianAnswer(
                    direction, in: journal, openVaultPaths: openVaultPaths, named: named
                )
            },
            askToCloseObsidian: { (request: UndoObsidianHold.Request, direction: UndoDirection) async -> Bool in
                return EditUndoCommandsModel.askToCloseObsidian(request, direction)
            },
            closingObsidian: { (request: UndoObsidianHold.Request, act: @escaping @MainActor () async -> UndoOutcome) async -> UndoOutcome? in
                var result: UndoOutcome = UndoOutcome.notAvailable
                // Still running after the quit: nothing moves (#899 u7-25,
                // Round 28 number 4).
                let acted: Bool = await WorkspaceModel.closingObsidian(
                    from: request.from,
                    after: request.after,
                    openVaultPaths: request.openVaultPaths,
                    stopIfStillRunning: true
                ) {
                    result = await act()
                    return EditUndoCommandsModel.moved(result)
                }
                if !acted {
                    return nil
                }
                return result
            },
            sayTitled: { (title: String, message: String) in
                EditUndoCommandsModel.sayOnce(title: title, message: message)
            },
            readBeforeTheMove: { (named: UndoJudgedStep, journal: UndoJournal, folderPath: String?) async -> UndoDeployOffer.Before? in
                return await EditUndoCommandsModel.readBefore(named, in: journal, folderPath: folderPath)
            },
            offerToDeploy: { (outcome: UndoOutcome, before: UndoDeployOffer.Before?, folderPath: String?, chosenIn: WorkspaceModel?) in
                // The window Undo was chosen in, the one the course was just
                // shown in (#899 M4); the alert and its Deploy are its own.
                WorkspaceModel.offerToDeployAfterTheMove(
                    outcome, before: before, folderPath: folderPath, chosenIn: chosenIn
                )
            },
            windowChosenIn: { () -> WorkspaceModel? in
                return UndoMenuState.frontmostWindowModel()
            },
            showSection: { (course: String, section: Int, folderPath: String?, chosenIn: WorkspaceModel?) in
                WorkspaceModel.showTheResult(
                    ofStepInFolderAt: folderPath, course: course, section: section, chosenIn: chosenIn
                )
            },
            askAboutTheNewWebsite: { (title: String, message: String) async -> Bool in
                return EditUndoCommandsModel.showTheNewWebsiteQuestion(title: title, message: message)
            },
            tellTheNewWebsiteWasNotDeleted: { (title: String, message: String) async -> Bool in
                return EditUndoCommandsModel.showTheNewWebsiteWasNotDeleted(title: title, message: message)
            },
            newWebsiteHost: { () async -> UndoWebsiteHost in
                return UndoWebsiteHostOverHTTPS(cloudflareAccountID: AppSettings.shared.cloudflareAccountID)
            }
        )
        EditUndoCommandsModel.theApp = model
        state.startListening()
        model.startListening()
        Task { @MainActor in
            await state.refresh()
        }
        return model
    }

    /// Every moment the key window's focus may have changed: a text field
    /// begins or ends editing or is typed in, a window becomes or stops being
    /// key, a sheet begins or ends, a menu begins tracking (the menu
    /// opening, the review of u7-10c, LOW 4), or what an undo manager can
    /// undo changes (typing in a web view posts no text notification, #899
    /// u7-14d). A first responder changing is watched apart
    /// (`watchFirstResponder`).
    nonisolated static var focusPoints: [Notification.Name] {
        return [
            NSText.didBeginEditingNotification,
            NSText.didEndEditingNotification,
            NSText.didChangeNotification,
            NSWindow.didBecomeKeyNotification,
            NSWindow.didResignKeyNotification,
            NSWindow.willBeginSheetNotification,
            NSWindow.didEndSheetNotification,
            NSMenu.didBeginTrackingNotification,
            NSNotification.Name.NSUndoManagerDidCloseUndoGroup,
            NSNotification.Name.NSUndoManagerDidUndoChange,
            NSNotification.Name.NSUndoManagerDidRedoChange
        ]
    }

    /// Draws the items again at every focus point until the app ends.
    func startListening() {
        if listening != nil {
            return
        }
        let points: AsyncStream<Void> = UndoMenuState.arrivals(of: EditUndoCommandsModel.focusPoints)
        listening = Task { @MainActor [weak self] in
            for await _ in points {
                guard let self else {
                    return
                }
                self.focusChanges += 1
            }
        }
        becameKeyObserver = NotificationCenter.default.addObserver(
            forName: NSWindow.didBecomeKeyNotification, object: nil, queue: OperationQueue.main
        ) { [weak self] (notification: Notification) in
            guard let window = notification.object as? NSWindow else {
                return
            }
            MainActor.assumeIsolated {
                self?.watchFirstResponder(of: window)
            }
        }
        // The app's model is made as the app's own value is, before the
        // application object exists (`NSApp` is nil then): a window that
        // becomes key later is watched by the observer above.
        if let application = NSApp, let keyWindow = application.keyWindow {
            watchFirstResponder(of: keyWindow)
        }
    }

    /// Draws the items again whenever `window`'s first responder changes;
    /// once per window.
    func watchFirstResponder(of window: NSWindow) {
        let key: ObjectIdentifier = ObjectIdentifier(window)
        if firstResponderWatches[key] != nil {
            return
        }
        let watch: NSKeyValueObservation = window.observe(\.firstResponder, options: [.new]) { [weak self] (_: NSWindow, _: NSKeyValueObservedChange<NSResponder?>) in
            MainActor.assumeIsolated {
                self?.focusChanges += 1
            }
        }
        firstResponderWatches[key] = watch
        windowCloseObservers[key] = NotificationCenter.default.addObserver(
            forName: NSWindow.willCloseNotification, object: window, queue: OperationQueue.main
        ) { [weak self] (_: Notification) in
            MainActor.assumeIsolated {
                self?.stopWatching(key)
            }
        }
    }

    /// Ends one window's watch, when it closes.
    private func stopWatching(_ key: ObjectIdentifier) {
        firstResponderWatches[key] = nil
        if let observer = windowCloseObservers[key] {
            NotificationCenter.default.removeObserver(observer)
        }
        windowCloseObservers[key] = nil
    }

    /// ⌘Z for Undo, ⇧⌘Z for Redo.
    nonisolated static func shortcut(_ direction: UndoDirection) -> KeyboardShortcut {
        if direction == .backward {
            return KeyboardShortcut("z", modifiers: [.command])
        }
        return KeyboardShortcut("z", modifiers: [.command, .shift])
    }

    /// The item as the menu shows it now.
    func item(_ direction: UndoDirection) -> EditUndoItem {
        _ = focusChanges
        let plain: String = UndoMenuTitles.word(direction)
        let now: EditUndoFocus = focus()
        if now.textFieldHasFocus {
            // The field's own undo (#989): never the list's step.
            var typingTitle: String? = now.typingRedoTitle
            if direction == .backward {
                typingTitle = now.typingUndoTitle
            }
            if let typingTitle {
                return EditUndoItem(title: typingTitle, isEnabled: true, route: .typing)
            }
            return EditUndoItem(title: plain, isEnabled: false, route: .greyed)
        }
        if now.sheetOrAlertIsOpen {
            // 2026-11-19 ruling 1: greyed until the sheet closes.
            return EditUndoItem(title: plain, isEnabled: false, route: .greyed)
        }
        let answers: UndoMenuAnswers = menuState.answers
        var answer: UndoMenuAnswer = answers.redo
        if direction == .backward {
            answer = answers.undo
        }
        if direction == .forward && redoIsHeldByObsidian(menuState.judged.redo) {
            return EditUndoItem(title: answer.title, isEnabled: false, route: .greyed)
        }
        if answer.isEnabled {
            return EditUndoItem(title: answer.title, isEnabled: true, route: .theList)
        }
        return EditUndoItem(title: answer.title, isEnabled: false, route: .greyed, reason: answer.reason)
    }

    /// Whether a Redo Remove Group waits for a course open in Obsidian: read
    /// each time the menu is drawn, and only when that is the step named.
    func redoIsHeldByObsidian(_ judged: UndoMenuJudgedAnswer) -> Bool {
        if judged.groupCoursePaths.isEmpty {
            return false
        }
        return ReferenceGroupObsidianHold.greys(coursePaths: judged.groupCoursePaths, openVaultPaths: openVaultPaths())
    }

    /// Runs the item chosen, judged again now: the field's own undo, or the
    /// list's move off the main actor, then the step's course shown once and
    /// anything the contract has words for said once.
    func choose(_ direction: UndoDirection) async {
        // One choice at a time (the review of u7-14c, LOW 2).
        if choosing {
            return
        }
        choosing = true
        defer {
            choosing = false
        }
        let chosen: EditUndoItem = item(direction)
        // The window Undo was chosen in, read now, before the Obsidian
        // question or the move (the review of u7-15, LOW 1).
        let chosenIn: WorkspaceModel? = windowChosenIn()
        if chosen.route == .typing {
            typing(direction)
            return
        }
        if chosen.route != .theList {
            return
        }
        // The list the item was judged from: the front folder's (#899 M2),
        // and its folder, read before the move: a window on another folder
        // brought forward meanwhile must not become the folder refreshed
        // (#899 u7-25, the sweep of tree 32, finding 3).
        guard let journal = menuState.judgedJournal else {
            return
        }
        let judgedFolderPath: String? = menuState.judgedFolderPath
        var judged: UndoMenuJudgedAnswer = menuState.judged.redo
        if direction == .backward {
            judged = menuState.judged.undo
        }
        let result: EditUndoForTheWindow = await moveTheJudgedStep(
            direction, judged: judged, journal: journal, judgedFolderPath: judgedFolderPath, title: chosen.title, chosenIn: chosenIn
        )
        if case .refused(let words) = result {
            sayTitled(words.title, words.message)
        }
    }

    /// The step `judged` named, moved by the one path (the Obsidian
    /// question, the move, the course shown, the offer to deploy, the trail
    /// line), for the menu's item and for the built-in assistant's window
    /// alike (#899 u7-16); the words a refusal says are answered, never
    /// said here, so each caller says them once in its own place.
    func moveTheJudgedStep(
        _ direction: UndoDirection,
        judged: UndoMenuJudgedAnswer,
        journal: UndoJournal,
        judgedFolderPath: String?,
        title: String,
        chosenIn: WorkspaceModel?
    ) async -> EditUndoForTheWindow {
        // The step the item named is the one the move may act on (u7-14c).
        var named: UndoJudgedStep = UndoJudgedStep.noStep
        if let judgedSeq = judged.seq {
            named = UndoJudgedStep.numbered(judgedSeq)
        }
        // Obsidian holding the named step's course folder is asked about
        // first, in either direction; Cancel moves nothing (u7-14c, HIGH 2).
        // A step other than the named one newest now asks nothing and moves
        // nothing, as the move itself would refuse (u7-19d).
        let hold: UndoObsidianHold.Answer = await obsidianCheck(direction, named, journal)
        if hold == UndoObsidianHold.Answer.notTheNamedStep {
            EditUndoCommandsModel.noteTheRefusal(judged, reason: EditUndoWording.reasonNotTheNamedStep, clearedTheList: false)
            await menuState.refresh()
            return EditUndoForTheWindow.movedNothing
        }
        let outcome: UndoOutcome
        // The step's pages as they stand, read just before the move: the
        // offer to deploy compares them with what the move leaves (#899
        // u7-15).
        var before: UndoDeployOffer.Before? = nil
        if case .closeObsidianFirst(let request) = hold {
            let closeAndMove: Bool = await askToCloseObsidian(request, direction)
            if !closeAndMove {
                await menuState.refresh()
                return EditUndoForTheWindow.cancelled(title: title)
            }
            // Judged once more after yes, before Obsidian is quit: the
            // question may have stayed open while another change landed
            // (u7-19d). Obsidian is quit only for the named step, free.
            let holdAfterYes: UndoObsidianHold.Answer = await obsidianCheck(direction, named, journal)
            switch holdAfterYes {
            case .notTheNamedStep:
                EditUndoCommandsModel.noteTheRefusal(judged, reason: EditUndoWording.reasonNotTheNamedStep, clearedTheList: false)
                await menuState.refresh()
                return EditUndoForTheWindow.movedNothing
            case .noQuestion:
                before = await readBeforeTheMove(named, journal, judgedFolderPath)
                outcome = await move(direction, named, journal)
            case .closeObsidianFirst(let requestNow):
                let closedOutcome: UndoOutcome? = await closingObsidian(requestNow) { () async -> UndoOutcome in
                    before = await self.readBeforeTheMove(named, journal, judgedFolderPath)
                    return await self.move(direction, named, journal)
                }
                guard let closedOutcome else {
                    // Obsidian did not close: nothing moved, and the ruled
                    // title and sentence say so (#899 u7-25, Round 28
                    // number 4).
                    EditUndoCommandsModel.noteTheRefusal(judged, reason: EditUndoWording.reasonObsidianStillOpen, clearedTheList: false)
                    await menuState.refresh()
                    return EditUndoForTheWindow.refused(EditUndoMessage(
                        title: EditUndoWording.obsidianDidNotCloseTitle,
                        message: EditUndoWording.obsidianDidNotClose(direction, action: EditUndoWording.actionName(of: requestNow.question))
                    ))
                }
                outcome = closedOutcome
            }
        } else {
            before = await readBeforeTheMove(named, journal, judgedFolderPath)
            outcome = await move(direction, named, journal)
        }
        var startsAtTheNextLogin: [String] = []
        var moved: Bool = false
        var movedSeq: Int? = nil
        var leftApartCount: Int = 0
        var refusalWords: EditUndoMessage? = nil
        switch outcome {
        case .undone(let seq, let leftApart, let starts):
            moved = true
            movedSeq = seq
            leftApartCount = leftApart.count
            startsAtTheNextLogin = starts
        case .redone(let seq, let leftApart, let starts):
            moved = true
            movedSeq = seq
            leftApartCount = leftApart.count
            startsAtTheNextLogin = starts
        default:
            // A refusal, another change under way or the list unavailable
            // says Round 21's sentence and leaves one line (#899 u7-25); not
            // available and nothing to undo say nothing (ruling 10).
            moved = false
            if let reason = EditUndoWording.reason(of: outcome) {
                EditUndoCommandsModel.noteTheRefusal(judged, reason: reason, clearedTheList: EditUndoWording.clearedTheList(outcome))
            }
            var workingFolder: URL? = nil
            if let folderPath = judgedFolderPath ?? judged.workingFolderPath {
                workingFolder = URL(fileURLWithPath: folderPath, isDirectory: true)
            }
            refusalWords = EditUndoWording.whatToSay(outcome, direction, judged: judged, workingFolder: workingFolder)
        }
        if moved && movedSeq != judged.seq {
            // The course shown is the moved step's (u7-14c): a step other
            // than the one the item named shows none.
            moved = false
            EditUndoCommandsModel.noteTheRefusal(judged, reason: EditUndoWording.reasonNotTheNamedStep, clearedTheList: false)
        }
        if moved {
            EditUndoCommandsModel.noteTheMove(judged, leftApartCount: leftApartCount)
        }
        if moved {
            // Round 26 (#899 M4): every window on the folder the list
            // belongs to shows the result, for every kind of step; ruling
            // 11: "Plantoir shows that course afterwards.", as it is now
            // called (the review of u7-14, LOW 6), in the window used.
            var course: String? = nil
            if judged.course != nil {
                course = judged.courseAfterTheMove
            }
            if EditUndoCommandsModel.itsResultIsOnTheSectionsPage(judged.actionKey), let course, let section = judged.section {
                // A deploy's result is its section, whose title shows
                // " — Edited" again (#1071 D4a); a Dismiss's is the line on
                // that page (#991).
                showSection(course, section, judgedFolderPath ?? judged.workingFolderPath, chosenIn)
            } else {
                showCourse(course, judgedFolderPath ?? judged.workingFolderPath, chosenIn)
            }
        }
        if !startsAtTheNextLogin.isEmpty {
            say(AssistWording.undoScheduleStartsAtTheNextLogin)
        }
        if moved && direction == .backward {
            // The new website of a Roll Over taken back (#899 u7-28): asked
            // after the move, the list already let go, before any offer to
            // deploy, so that offer goes where the section deploys now.
            await askAboutTheNewWebsiteAfter(outcome, judged: judged, before: before, folderPath: judgedFolderPath ?? judged.workingFolderPath)
        }
        if moved {
            // The offer to deploy (#899 u7-15): `afterUndoMove` once, after
            // the course is shown, in the window Undo was chosen in.
            offerToDeploy(outcome, before, judgedFolderPath ?? judged.workingFolderPath, chosenIn)
        }
        await menuState.refresh()
        if moved {
            return EditUndoForTheWindow.moved(title: title)
        }
        if let refusalWords {
            return EditUndoForTheWindow.refused(refusalWords)
        }
        if case .refused = outcome {
            return EditUndoForTheWindow.refusedWithoutWords
        }
        return EditUndoForTheWindow.movedNothing
    }

    /// Edit ▸ Undo or Edit ▸ Redo chosen from the built-in assistant's
    /// window (#899 u7-16): judged now from the list of the window's
    /// working folder, never the front window's, and never the typing in
    /// the window's own text field.
    func chooseFromTheAssistantWindow(_ direction: UndoDirection, folderPath: String, courseCode: String) async -> EditUndoForTheWindow {
        // One choice at a time, as the menu's own (u7-14c, LOW 2).
        if choosing {
            return EditUndoForTheWindow.movedNothing
        }
        // Greyed while a sheet or alert is open, as the menu's item is (the
        // ruling of 2026-11-19, number 1; sweep 33, LOW 2).
        if focus().sheetOrAlertIsOpen {
            return EditUndoForTheWindow.greyed
        }
        choosing = true
        defer {
            choosing = false
        }
        // The folder window behind the assistant's, read at the choice (the
        // review of u7-16, LOW 2).
        let chosenIn: WorkspaceModel? = windowChosenIn()
        let fresh: UndoMenuFolderAnswer = await UndoMenuReading.judgedAnswers(
            ofFolder: folderPath,
            listOfFolder: menuState.listOfFolder,
            inThisCopy: menuState.holdsInThisCopy(),
            resolveRoot: menuState.resolveRoot
        )
        guard let journal = fresh.journal else {
            return EditUndoForTheWindow.greyed
        }
        // A Redo Deploy whose website the host said was changed after the
        // Undo is greyed here too (#1071 D7), by the menu's kept answer.
        var answers: UndoMenuJudgedAnswers = fresh.answers
        if direction == .forward && UndoMenuState.mayAskTheHost(about: answers.redo) {
            let redoNow: UndoRedoAsked? = await UndoRedoChangedSince.asked(in: journal)
            answers = menuState.withTheHostsAnswer(answers, redoNow: redoNow)
        }
        var judged: UndoMenuJudgedAnswer = answers.redo
        if direction == .backward {
            judged = answers.undo
        }
        if !judged.isEnabled || (direction == .forward && redoIsHeldByObsidian(judged)) {
            return EditUndoForTheWindow.greyed
        }
        // The title as the menu would draw it with the window's folder and
        // course in front.
        let front: UndoMenuFront = UndoMenuFront(workingFolderPath: folderPath, courseCode: courseCode)
        let title: String = judged.shown(front: front).title
        return await moveTheJudgedStep(direction, judged: judged, journal: journal, judgedFolderPath: folderPath, title: title, chosenIn: chosenIn)
    }

    /// One line on the activity trail for an Undo or Redo of the menu that
    /// did not move the step it named (#899 u7-25, #1083 Piece 1's line):
    /// the step's course and section, the item's own title and the reason,
    /// never page text.
    static func noteTheRefusal(_ judged: UndoMenuJudgedAnswer, reason: String, clearedTheList: Bool) {
        let line: String = EditUndoWording.refusedLine(
            title: judged.title, settingKey: judged.settingKey, reason: reason, clearedTheList: clearedTheList
        )
        guard let course = judged.course else {
            ActivityTrail.note(ActivityTrail.Event.undoOrRedoRefused, line)
            return
        }
        ActivityTrail.note(ActivityTrail.Event.undoOrRedoRefused, line, course: course, section: judged.section ?? 0)
    }

    /// One line on the activity trail for an Undo or Redo of the menu that
    /// moved the step it named (CLAUDE.md rule 5; #899 M2): the step's
    /// course and section, and the item's own title, never page text; for
    /// a Settings change, the setting's key (#899 M3); and how many files
    /// it left where they were, when it left any (#1083).
    static func noteTheMove(_ judged: UndoMenuJudgedAnswer, leftApartCount: Int = 0) {
        var line: String = judged.title + " from the Edit menu"
        // A Settings change's item is plain "Undo": the line names the
        // setting (#899 M3).
        if let key = judged.settingKey {
            line = judged.title + " of the setting " + key + " from the Edit menu"
        }
        if leftApartCount == 1 {
            line += "; 1 file left as it was"
        } else if leftApartCount > 1 {
            line += "; \(leftApartCount) files left as they were"
        }
        guard let course = judged.course else {
            ActivityTrail.note(ActivityTrail.Event.undoMovedAStep, line)
            return
        }
        ActivityTrail.note(ActivityTrail.Event.undoMovedAStep, line, course: course, section: judged.section ?? 0)
    }

    /// Round 22 number 1 (#899 u7-28): after an Undo of a Roll Over that
    /// left the section's website records apart, the teacher is asked about
    /// the new website the record in the section's place names; nothing is
    /// asked for any other step, or when no new website is named.
    func askAboutTheNewWebsiteAfter(_ outcome: UndoOutcome, judged: UndoMenuJudgedAnswer, before: UndoDeployOffer.Before?, folderPath: String?) async {
        if judged.actionKey != UndoNewWebsiteAfterRollOver.rollOverActionKey {
            return
        }
        guard case .undone(_, let leftApart, _) = outcome, !leftApart.isEmpty else {
            return
        }
        guard let step = before?.step, let course = judged.course, let section = judged.section, let folderPath else {
            return
        }
        let root: URL = URL(fileURLWithPath: folderPath, isDirectory: true)
        let host: UndoWebsiteHost = await newWebsiteHost()
        _ = await UndoNewWebsiteAfterRollOver.afterTheUndo(
            step: step, leftApart: leftApart, root: root, course: course, section: section,
            ask: askAboutTheNewWebsite, tellNotDeleted: tellTheNewWebsiteWasNotDeleted, host: host
        )
    }

    /// The question of Round 22 number 1: no default button (Apple's
    /// "Alerts": "If you want to encourage people to read an alert and not
    /// just automatically press Return to dismiss it, avoid making any
    /// button the default button."), Delete Website in the destructive
    /// style, Keep Website on the leading side and answering Escape.
    static func showTheNewWebsiteQuestion(title: String, message: String) -> Bool {
        let alert: NSAlert = newWebsiteQuestion(title: title, message: message)
        return alert.runModal() == NSApplication.ModalResponse.alertFirstButtonReturn
    }

    /// The question itself, built but not shown, so `AlertLookTests` can read
    /// it. The one alert with the caution triangle (ruling 219): it comes up
    /// after an Undo, and the website and its links cannot be got back.
    static func newWebsiteQuestion(title: String, message: String) -> NSAlert {
        let alert: NSAlert = NSAlert()
        alert.wearLook(of: .deleteTheNewWebsiteToo)
        alert.messageText = title
        alert.informativeText = message
        let deleteButton: NSButton = alert.addButton(withTitle: UndoNewWebsiteAfterRollOver.deleteButton)
        let keepButton: NSButton = alert.addButton(withTitle: UndoNewWebsiteAfterRollOver.keepButton)
        deleteButton.hasDestructiveAction = true
        deleteButton.keyEquivalent = ""
        keepButton.keyEquivalent = "\u{1b}"
        return alert
    }

    /// The alert when the new website could not be deleted (Round 35 number
    /// 1, Round 37 number 8). Apple's "Alerts": "place the button people are
    /// most likely to choose on the trailing side", the default there; the
    /// way out on the leading side, answering Escape. Neither is
    /// destructive: Keep Website changes nothing. True only for Try Again.
    static func showTheNewWebsiteWasNotDeleted(title: String, message: String) -> Bool {
        let alert: NSAlert = NSAlert()
        alert.wearLook(of: .newWebsiteWasNotDeleted)
        alert.messageText = title
        alert.informativeText = message
        alert.addButton(withTitle: UndoNewWebsiteAfterRollOver.tryAgainButton)
        let keepButton: NSButton = alert.addButton(withTitle: UndoNewWebsiteAfterRollOver.keepButton)
        keepButton.keyEquivalent = "\u{1b}"
        return alert.runModal() == NSApplication.ModalResponse.alertFirstButtonReturn
    }

    /// The step the item named and its pages' texts as they stand, off the
    /// main actor (#899 u7-15); nil for no numbered step, or a list or
    /// folder that cannot be read (then nothing is offered).
    @concurrent
    nonisolated static func readBefore(_ named: UndoJudgedStep, in journal: UndoJournal, folderPath: String?) async -> UndoDeployOffer.Before? {
        guard case .numbered(let seq) = named, let folderPath else {
            return nil
        }
        guard let fold = try? journal.read(), let record = fold.records[seq] else {
            return nil
        }
        let workingFolder: URL = URL(fileURLWithPath: folderPath, isDirectory: true)
        return UndoDeployOffer.Before(
            step: record.step,
            pageTexts: UndoDeployOffer.pageTexts(of: record.step, workingFolder: workingFolder)
        )
    }

    /// The hold's answer for the step the item would move, off the main
    /// actor (the list is read from disk).
    @concurrent
    nonisolated static func obsidianAnswer(
        _ direction: UndoDirection,
        in journal: UndoJournal,
        openVaultPaths: [String],
        named: UndoJudgedStep
    ) async -> UndoObsidianHold.Answer {
        var holdDirection: UndoObsidianHold.Direction = UndoObsidianHold.Direction.redo
        if direction == .backward {
            holdDirection = UndoObsidianHold.Direction.undo
        }
        // The item named a step, or named none (nothing to move): the
        // question is about that alone.
        var namedSeq: Int? = nil
        switch named {
        case .numbered(let seq):
            namedSeq = seq
        case .noStep:
            return UndoObsidianHold.Answer.notTheNamedStep
        case .notJudged:
            namedSeq = nil
        }
        return UndoObsidianHold.answer(
            in: journal, direction: holdDirection, openVaultPaths: openVaultPaths, named: namedSeq
        )
    }

    /// The hold's question in the contract's words (`CourseRenamer`): its
    /// title, the question, the button that closes Obsidian and takes the
    /// step, and Cancel, on Escape. True only for that button.
    static func askToCloseObsidian(_ request: UndoObsidianHold.Request, _ direction: UndoDirection) -> Bool {
        var holdDirection: UndoObsidianHold.Direction = UndoObsidianHold.Direction.redo
        if direction == .backward {
            holdDirection = UndoObsidianHold.Direction.undo
        }
        let alert: NSAlert = NSAlert()
        alert.wearLook(of: .closeObsidianBeforeUndoOrRedo)
        alert.messageText = CourseRenamer.obsidianHoldTitle(course: request.courseFolderName)
        alert.informativeText = obsidianQuestionNow(for: request)
        alert.addButton(withTitle: CourseRenamer.obsidianHoldButton(for: holdDirection))
        alert.addButton(withTitle: "Cancel")
        return alert.runModal() == NSApplication.ModalResponse.alertFirstButtonReturn
    }

    /// The hold's question as it is asked now. Redo Remove Course says the
    /// course's deploys set for later in this working folder, read at the
    /// Redo, never from the step (Undo sets a deploy again only while its
    /// moment is ahead), by Remove Course's own rule and sentence
    /// (`ScheduledDeployCleanup.warningForConfirmation`, Round 39 number 3).
    static func obsidianQuestionNow(for request: UndoObsidianHold.Request) -> String {
        if request.question == UndoObsidianHold.Question.redoRemoveCourse {
            let courseFolder: URL = URL(fileURLWithPath: request.from, isDirectory: true)
            let workingFolder: URL = courseFolder.deletingLastPathComponent().deletingLastPathComponent()
            let scheduledDeployWarning: String? = ScheduledDeployCleanup.warningForConfirmation(
                courseCode: request.courseFolderName, inWorkingFolder: workingFolder
            )
            if let scheduledDeployWarning {
                return CourseRenamer.redoRemoveCourseObsidianQuestion(scheduledDeployWarning: scheduledDeployWarning)
            }
        }
        return CourseRenamer.obsidianQuestion(for: request.question, openVaultCount: request.openVaultPaths.count)
    }

    /// Whether the list's move moved a step.
    nonisolated static func moved(_ outcome: UndoOutcome) -> Bool {
        switch outcome {
        case .undone:
            return true
        case .redone:
            return true
        default:
            return false
        }
    }

    /// The focused field's own `undo:` or `redo:`, down the responder chain
    /// from the field that has focus.
    static func sendToTheFocusedField(_ direction: UndoDirection) {
        var action: Selector = Selector(("redo:"))
        if direction == .backward {
            action = Selector(("undo:"))
        }
        NSApp.sendAction(action, to: nil, from: nil)
    }

    /// One of the contract's sentences, said once in an alert: its first
    /// sentence the title, the rest the message (Apple's "Alerts": "avoid
    /// overly long titles that wrap to more than two lines").
    static func sayOnce(_ sentence: String) {
        var title: String = sentence
        var message: String = ""
        if let end = sentence.range(of: ". ") {
            title = String(sentence[sentence.startIndex..<end.upperBound]).trimmingCharacters(in: .whitespaces)
            message = String(sentence[end.upperBound...])
        }
        sayOnce(title: title, message: message)
    }

    /// An alert with its own title and message, said once.
    static func sayOnce(title: String, message: String) {
        let alert: NSAlert = NSAlert()
        alert.wearLook(of: .undoOrRedoCouldNotGoAhead)
        alert.messageText = title
        alert.informativeText = message
        if let window = NSApp.mainWindow {
            alert.beginSheetModal(for: window)
        } else {
            alert.runModal()
        }
    }
}

/// What a refusal of a web host's leg says (#1071 D4a).
nonisolated enum EditUndoWebsiteWords: Equatable, Sendable {

    // MARK: - Stored properties

    /// The refusal is not a website's: the ordinary words.
    case notAWebsite
    /// A website's, with nothing ruled to say: the trail line alone.
    case nothingSaid
    case said(EditUndoMessage)
}

/// An alert's title and message, kept apart from the start (the review of
/// u7-25, MEDIUM 1).
nonisolated struct EditUndoMessage: Equatable, Sendable {

    // MARK: - Stored properties

    let title: String

    let message: String

    // MARK: - Computed properties

    /// Both as one sentence, the contract's form.
    var sentence: String {
        return title + " " + message
    }
}

/// What Edit ▸ Undo and Edit ▸ Redo say when they do not go ahead, and the
/// trail line that records it (#899 u7-25): the contract's `undo.wording`,
/// letter for letter (Round 21 numbers 1 to 3; Round 28 number 4), with
/// the action named as the item named it, without "Undo " or "Redo ".
nonisolated enum EditUndoWording {

    // MARK: - Stored properties

    /// The trail's reason when the step the item named is no longer the
    /// newest.
    static let reasonNotTheNamedStep: String = "the step it named was no longer the newest"

    /// The trail's reason when Obsidian did not close.
    static let reasonObsidianStillOpen: String = "Obsidian was still open"

    /// `undo.wording.editUndoEarlierChangesGone`: the second paragraph after
    /// an Undo refused for a change since, when the list was cleared.
    static let earlierChangesGone: String = "Earlier changes can no longer be undone. To get an earlier version back, restore the course from a backup."

    /// `undo.wording.renameCourseObsidianDidNotCloseTitle`.
    static let obsidianDidNotCloseTitle: String = "Obsidian didn’t close"

    // MARK: - Functions

    /// "undo" or "redo", as the sentences say it.
    static func verb(_ direction: UndoDirection) -> String {
        if direction == .backward {
            return "undo"
        }
        return "redo"
    }

    /// `editUndoRefusedChangedSince` or `editRedoRefusedChangedSince`, as
    /// the alert's title and message, built apart so a page named
    /// "Unit 1. Introduction" is never cut (the review of u7-25, MEDIUM 1).
    static func refusedChangedSinceParts(_ direction: UndoDirection, action: String, page: String) -> EditUndoMessage {
        return EditUndoMessage(
            title: "Plantoir did not \(verb(direction)) \(action), because “\(page)” has been changed since then.",
            message: "Nothing was changed."
        )
    }

    /// The same as one sentence, as the contract holds it.
    static func refusedChangedSince(_ direction: UndoDirection, action: String, page: String) -> String {
        return refusedChangedSinceParts(direction, action: action, page: page).sentence
    }

    /// `editUndoStillWorking` or `editRedoStillWorking`, as title and
    /// message.
    static func stillWorkingParts(_ direction: UndoDirection, action: String, course: String) -> EditUndoMessage {
        let item: String = UndoMenuTitles.word(direction)
        return EditUndoMessage(
            title: "Plantoir did not \(verb(direction)) \(action), because it is still working on \(course).",
            message: "Wait until it has finished, then choose Edit > \(item) again."
        )
    }

    /// The same as one sentence.
    static func stillWorking(_ direction: UndoDirection, action: String, course: String) -> String {
        return stillWorkingParts(direction, action: action, course: course).sentence
    }

    /// `editUndoListUnreadable` or `editRedoListUnreadable`, "your Mac", as
    /// title and message.
    static func listUnreadableParts(_ direction: UndoDirection, action: String) -> EditUndoMessage {
        return EditUndoMessage(
            title: "Plantoir could not \(verb(direction)) \(action), because it could not read its record of your recent changes.",
            message: "Nothing was changed. Check that your Mac has free disk space, then try again. If it happens again, quit and reopen Plantoir."
        )
    }

    /// The same as one sentence.
    static func listUnreadable(_ direction: UndoDirection, action: String) -> String {
        return listUnreadableParts(direction, action: action).sentence
    }

    /// `editUndoCouldNotBeChanged` or `editRedoCouldNotBeChanged`, as title
    /// and message (Round 33 number 1): a teacher's page or folder that could
    /// not be changed.
    static func couldNotBeChangedParts(_ direction: UndoDirection, action: String, page: String) -> EditUndoMessage {
        let item: String = UndoMenuTitles.word(direction)
        return EditUndoMessage(
            title: "Plantoir could not \(verb(direction)) \(action), because “\(page)” could not be changed.",
            message: "Wait a moment, then choose Edit > \(item) again."
        )
    }

    /// The same as one sentence.
    static func couldNotBeChanged(_ direction: UndoDirection, action: String, page: String) -> String {
        return couldNotBeChangedParts(direction, action: action, page: page).sentence
    }

    /// `editUndoSettingsCouldNotBeChanged` or its Redo: the course's
    /// settings file, never named by its file name.
    static func settingsCouldNotBeChangedParts(_ direction: UndoDirection, action: String) -> EditUndoMessage {
        let item: String = UndoMenuTitles.word(direction)
        return EditUndoMessage(
            title: "Plantoir could not \(verb(direction)) \(action), because this course's settings could not be changed.",
            message: "Wait a moment, then choose Edit > \(item) again."
        )
    }

    /// The same as one sentence.
    static func settingsCouldNotBeChanged(_ direction: UndoDirection, action: String) -> String {
        return settingsCouldNotBeChangedParts(direction, action: action).sentence
    }

    /// `editUndoKeptFilesDeleted` or `editRedoKeptFilesDeleted` (Round 39
    /// number 7): a step refused `contentMissing`, whatever file it names,
    /// as title and message. "this change" for a Settings change's plain
    /// item.
    static func keptFilesDeletedParts(_ direction: UndoDirection, action: String) -> EditUndoMessage {
        return EditUndoMessage(
            title: "Plantoir could not \(verb(direction)) \(action), because the files it keeps for Undo have been deleted from this working folder.",
            message: "To get an earlier version back, restore the course from a backup."
        )
    }

    /// The same as one sentence.
    static func keptFilesDeleted(_ direction: UndoDirection, action: String) -> String {
        return keptFilesDeletedParts(direction, action: action).sentence
    }

    /// `undo.wording.inUseSettingsChangeAction.words`: a plain "Undo" or
    /// "Redo" (a Settings change) says this for the action's name in the
    /// plain fallback.
    static let settingsChangeAction: String = "this change"

    /// `editUndoCouldNotTellWhy` or its Redo, as title and message: a
    /// change the Mac could not make for a reason it cannot tell (Round 38
    /// number 8; in practice something changed the course at the same
    /// instant). On a Mac one program cannot stop another changing a file,
    /// so the Mac has no "in use by another program" case and never names a
    /// program: the `…InUseBy…` sentences are Windows' alone.
    static func couldNotTellWhyParts(_ direction: UndoDirection, action: String) -> EditUndoMessage {
        let item: String = UndoMenuTitles.word(direction)
        return EditUndoMessage(
            title: "Plantoir could not \(verb(direction)) \(action).",
            message: "Choose Edit > \(item) again."
        )
    }

    /// The same as one sentence.
    static func couldNotTellWhy(_ direction: UndoDirection, action: String) -> String {
        return couldNotTellWhyParts(direction, action: action).sentence
    }

    /// `editUndoFileLocked` or its Redo: a file locked in the Finder (EPERM;
    /// Round 38 number 9).
    static func fileLockedParts(_ direction: UndoDirection, action: String) -> EditUndoMessage {
        let item: String = UndoMenuTitles.word(direction)
        return EditUndoMessage(
            title: "Plantoir could not \(verb(direction)) \(action), because one of this course's files is locked.",
            message: "Unlock it in the Finder, then choose Edit > \(item) again."
        )
    }

    /// `editUndoFileLockedWithSteps` or its Redo: the file itself is locked,
    /// so its own Get Info unlocks it (ruling 216).
    static func fileLockedWithStepsParts(_ direction: UndoDirection, action: String) -> EditUndoMessage {
        let item: String = UndoMenuTitles.word(direction)
        return EditUndoMessage(
            title: fileLockedParts(direction, action: action).title,
            message: "To unlock it, select it in the Finder, choose File ▸ Get Info, and clear the Locked checkbox. "
                + "Then choose Edit > \(item) again."
        )
    }

    /// The same as one sentence.
    static func fileLocked(_ direction: UndoDirection, action: String) -> String {
        return fileLockedParts(direction, action: action).sentence
    }

    /// `editUndoFileReadOnly` or its Redo: a read-only file or folder, or no
    /// permission (EACCES, EROFS; Round 38 number 9).
    static func fileReadOnlyParts(_ direction: UndoDirection, action: String) -> EditUndoMessage {
        let item: String = UndoMenuTitles.word(direction)
        return EditUndoMessage(
            title: "Plantoir could not \(verb(direction)) \(action), because one of this course's files is read-only.",
            message: "Change its permissions in the Finder, then choose Edit > \(item) again."
        )
    }

    /// `editUndoFileReadOnlyWithSteps` or its Redo: the file itself is
    /// read-only, in a folder that is not (ruling 216).
    static func fileReadOnlyWithStepsParts(_ direction: UndoDirection, action: String) -> EditUndoMessage {
        let item: String = UndoMenuTitles.word(direction)
        return EditUndoMessage(
            title: fileReadOnlyParts(direction, action: action).title,
            message: "To change that, select it in the Finder, choose File ▸ Get Info, "
                + "and under Sharing & Permissions set your own name to Read & Write. "
                + "Then choose Edit > \(item) again."
        )
    }

    /// The same as one sentence.
    static func fileReadOnly(_ direction: UndoDirection, action: String) -> String {
        return fileReadOnlyParts(direction, action: action).sentence
    }

    /// What the Mac says for a file that is not one of the teacher's own
    /// (or a Settings change's plain item): locked or read-only when the
    /// system said so, the plain fallback when the cause cannot be told
    /// (Round 38 number 8: a write not told why, a file that could not be
    /// read just now, the re-review of Mac E), Round 39 number 7's words
    /// for a step whose kept files are gone (that `.contentMissing` case
    /// is reached only by a Settings change's plain item: every other
    /// step is answered earlier, by `couldNotGoAhead`), and nothing for the other
    /// refusals (their words are Russell's to give). A Settings change's
    /// plain item (`isAPlainItem`) writes only this Mac's preferences: a
    /// write not told why or a read not possible now still says nothing
    /// there, as `testASettingsChangeSaysNothing` holds.
    /// The steps are given only when the file itself, in `workingFolder`,
    /// is what is locked or read-only (ruling 216); a folder or a disk that
    /// is keeps the words without them.
    static func wordsForAFileNotTheTeachers(
        _ refusal: UndoRefusal, _ direction: UndoDirection, action: String, isAPlainItem: Bool = false, workingFolder: URL?
    ) -> EditUndoMessage? {
        switch refusal {
        case .fileIsInUse:
            return couldNotTellWhyParts(direction, action: action)
        case .contentMissing:
            return keptFilesDeletedParts(direction, action: action)
        case .cannotTellNow:
            if isAPlainItem {
                return nil
            }
            return couldNotTellWhyParts(direction, action: action)
        case .couldNotWrite(let path, let diskIsFull, let problem):
            if diskIsFull {
                return nil
            }
            if let workingFolder {
                switch refusal.problemOfTheFileItself(at: workingFolder.appendingPathComponent(path)) {
                case .locked:
                    return fileLockedWithStepsParts(direction, action: action)
                case .readOnly:
                    return fileReadOnlyWithStepsParts(direction, action: action)
                case .notTold:
                    break
                }
            }
            switch problem {
            case .locked:
                return fileLockedParts(direction, action: action)
            case .readOnly:
                return fileReadOnlyParts(direction, action: action)
            case .notTold:
                if isAPlainItem {
                    return nil
                }
                return couldNotTellWhyParts(direction, action: action)
            }
        default:
            return nil
        }
    }

    /// The Mac's words for `{disk}` in `editUndoDiskFull` (undo.wording's
    /// `diskFullDisk.mac`, Round 33 number 1: "this Mac's disk").
    static let diskFullDisk: String = "this Mac's disk"

    /// `editUndoDiskFull` or `editRedoDiskFull`, "this Mac's disk", as
    /// title and message.
    static func diskFullParts(_ direction: UndoDirection, action: String) -> EditUndoMessage {
        let item: String = UndoMenuTitles.word(direction)
        return EditUndoMessage(
            title: "Plantoir could not \(verb(direction)) \(action), because \(diskFullDisk) is full.",
            message: "Make some room, then choose Edit > \(item) again."
        )
    }

    /// The same as one sentence.
    static func diskFull(_ direction: UndoDirection, action: String) -> String {
        return diskFullParts(direction, action: action).sentence
    }

    /// Whether a path is the course's settings file.
    static func isTheCourseSettings(_ path: String) -> Bool {
        return URL(fileURLWithPath: path).lastPathComponent == "course_config.json"
    }

    /// The extensions of the files Plantoir keeps for itself in a course
    /// (its stylesheets, scripts and records), never named to a teacher.
    static let plantoirsOwnExtensions: [String] = ["css", "scss", "js", "mjs", "ts", "json"]

    /// Whether a path is one the teacher can see and knows by its name (the
    /// review of Mac A, M1): a page, a folder, a picture, a video or any
    /// other file of theirs, with no part hidden by a leading dot. A place
    /// that is not a file (a setting, a website) and a file Plantoir keeps
    /// for itself are never named.
    static func isTheTeachersOwn(_ path: String) -> Bool {
        if path.contains(":") && !path.hasPrefix("/") {
            return false
        }
        let parts: [Substring] = path.split(separator: "/", omittingEmptySubsequences: true)
        guard let last = parts.last else {
            return false
        }
        for part in parts {
            if part.hasPrefix(".") {
                return false
            }
        }
        let fileExtension: String = URL(fileURLWithPath: String(last)).pathExtension.lowercased()
        for plantoirsOwn in plantoirsOwnExtensions {
            if fileExtension == plantoirsOwn {
                return false
            }
        }
        return true
    }

    /// Round 33 number 1: what a refusal other than a change since says. A
    /// full disk says so; the course's settings are "this course's
    /// settings"; any file or folder of the teacher's is named (a page
    /// without ".md", any other file as the Finder shows it); a file of
    /// Plantoir's own, and a step this version cannot read, say nothing
    /// (the trail line names it; their words are Russell's to give).
    /// Round 39 number 7: a step whose kept files are gone says so before
    /// any file is looked at (`keptFilesDeletedParts`).
    /// Round 38 numbers 8 and 9: a file that is not the teacher's own says
    /// what the Mac can tell (`wordsForAFileNotTheTeachers`: locked,
    /// read-only, or the plain fallback when the cause cannot be told).
    static func couldNotGoAhead(
        _ refusal: UndoRefusal,
        _ direction: UndoDirection,
        action: String,
        workingFolder: URL?
    ) -> EditUndoMessage? {
        var path: String = ""
        switch refusal {
        case .couldNotWrite(let place, let diskIsFull, _):
            if diskIsFull {
                return diskFullParts(direction, action: action)
            }
            path = place
        case .fileIsInUse(let place):
            path = place
        case .cannotTellNow(let place):
            path = place
        case .contentMissing:
            return keptFilesDeletedParts(direction, action: action)
        case .changedSince, .notReadable, .websiteBeforeUnknown:
            return nil
        }
        if path.isEmpty {
            return nil
        }
        if isTheCourseSettings(path) {
            return settingsCouldNotBeChangedParts(direction, action: action)
        }
        if !isTheTeachersOwn(path) {
            return wordsForAFileNotTheTeachers(refusal, direction, action: action, workingFolder: workingFolder)
        }
        return couldNotBeChangedParts(direction, action: action, page: pageName(path))
    }

    /// `undoRenameCourseObsidianDidNotClose` or its Redo; for the steps
    /// that take a folder away, the same sentence with the action's own name,
    /// each a row of `undo.wording` (`undo…ObsidianDidNotClose`,
    /// `redoRemoveCourseObsidianDidNotClose`).
    static func obsidianDidNotClose(_ direction: UndoDirection, action: String) -> String {
        let item: String = UndoMenuTitles.word(direction)
        return "Plantoir did not \(verb(direction)) \(action), because Obsidian is still open. Close Obsidian, then choose Edit > \(item) again."
    }

    /// The action an Obsidian question is about, as its item names it.
    static func actionName(of question: UndoObsidianHold.Question) -> String {
        switch question {
        case .undoRenameCourse:
            return "Rename Course"
        case .redoRenameCourse:
            return "Rename Course"
        case .undoNewCourse:
            return "New Course"
        case .undoInstallExampleCourse:
            return "Install Example Course"
        case .undoImportForReference:
            return "Import for Reference"
        case .undoKeepACopyForReference:
            return "Keep a Copy for Reference"
        case .undoRestoreFromArchive:
            return "Restore from Archive"
        case .undoRestoreFromBackup:
            return "Restore from Backup"
        case .redoRemoveCourse:
            return "Remove Course"
        }
    }

    /// The action's name from the item's title ("Undo Publish Pages" gives
    /// "Publish Pages"); nil for a plain "Undo" or "Redo".
    static func actionName(fromTitle title: String) -> String? {
        for word in ["Undo ", "Redo "] {
            if title.hasPrefix(word) {
                let name: String = String(title.dropFirst(word.count))
                if name.isEmpty {
                    return nil
                }
                return name
            }
        }
        return nil
    }

    /// A page as the sentence names it: its file name, without ".md"; any
    /// other file or folder by its whole name, extension kept.
    static func pageName(_ path: String) -> String {
        let fileName: String = URL(fileURLWithPath: path).lastPathComponent
        if fileName.lowercased().hasSuffix(".md") {
            return String(fileName.dropLast(3))
        }
        return fileName
    }

    /// The sentence said for an outcome that did not move, or nil where
    /// none is ruled: not available and nothing to undo (ruling 10), the
    /// other refusals, a plain item, a busy course not known (parked).
    /// `workingFolder` is where a file refused is looked at; nil looks at none.
    static func whatToSay(
        _ outcome: UndoOutcome, _ direction: UndoDirection, judged: UndoMenuJudgedAnswer, workingFolder: URL? = nil
    ) -> EditUndoMessage? {
        switch websiteWords(outcome, direction) {
        case .notAWebsite:
            break
        case .nothingSaid:
            return nil
        case .said(let words):
            return words
        }
        guard let action = actionName(fromTitle: judged.title) else {
            // A plain "Undo" or "Redo" (a Settings change) says only the
            // plain fallback for a cause the Mac cannot tell, "this change"
            // for its name (Round 38 number 8); its other refusals have no
            // ruled words.
            guard case .refused(let refusal, _) = outcome else {
                return nil
            }
            return wordsForAFileNotTheTeachers(refusal, direction, action: settingsChangeAction, isAPlainItem: true, workingFolder: workingFolder)
        }
        switch outcome {
        case .refused(let refusal, let clearedTheList):
            guard case .changedSince(let firstPath, _) = refusal else {
                return couldNotGoAhead(refusal, direction, action: action, workingFolder: workingFolder)
            }
            let parts: EditUndoMessage = refusedChangedSinceParts(direction, action: action, page: pageName(firstPath))
            if clearedTheList {
                return EditUndoMessage(title: parts.title, message: parts.message + "\n\n" + earlierChangesGone)
            }
            return parts
        case .anotherChangeIsUnderWay:
            guard let course = judged.course else {
                return nil
            }
            return stillWorkingParts(direction, action: action, course: course)
        case .listUnavailable:
            return listUnreadableParts(direction, action: action)
        default:
            return nil
        }
    }

    /// What a refusal of a web host's leg says (#1071 D4a; Round 9 Q3,
    /// Round 12 R1). Nothing is said for a Redo found changed since
    /// (greyed beforehand, Round 12 R1).
    static func websiteWords(_ outcome: UndoOutcome, _ direction: UndoDirection) -> EditUndoWebsiteWords {
        guard case .refused(let refusal, _) = outcome else {
            return .notAWebsite
        }
        var path: String = ""
        var alert: UndoDeployStep.Alert = UndoDeployStep.Alert.hostDidNotAnswer
        switch refusal {
        case .changedSince(let firstPath, _):
            path = firstPath
            alert = UndoDeployStep.Alert.changedSince
        case .websiteBeforeUnknown(let target):
            path = target
            alert = UndoDeployStep.Alert.beforeUnknown
        case .cannotTellNow(let place):
            path = place
        case .couldNotWrite(let place, _, _):
            path = place
        default:
            return .notAWebsite
        }
        if !UndoDeployStep.isWebsiteTarget(path) {
            return .notAWebsite
        }
        guard let words = UndoDeployStep.alertWords(alert, redo: direction == .forward, target: path) else {
            return .nothingSaid
        }
        return .said(EditUndoMessage(title: words.title, message: words.message))
    }

    /// The trail's reason for an outcome that did not move, or nil when
    /// nothing is written (not available, nothing to undo).
    static func reason(of outcome: UndoOutcome) -> String? {
        switch outcome {
        case .refused(let refusal, _):
            switch refusal {
            case .changedSince(let firstPath, let others):
                if others > 0 {
                    return "\(firstPath) changed since and \(others) more"
                }
                return "\(firstPath) changed since"
            case .fileIsInUse(let path):
                return "\(path) is in use by another program"
            case .cannotTellNow(let path):
                return "\(path) could not be read just now"
            case .couldNotWrite(let path, let diskIsFull, _):
                if diskIsFull {
                    return "nothing could be written to \(path), because the disk is full"
                }
                return "nothing could be written to \(path)"
            case .contentMissing(let path):
                return "what \(path) held before is no longer kept"
            case .notReadable:
                return "the step could not be read by this version"
            case .websiteBeforeUnknown(let target):
                return "\(target) could not be put back, because what it showed before the deploy was never read"
            }
        case .anotherChangeIsUnderWay:
            return "another change was under way"
        case .listUnavailable:
            return "the undo list could not be read"
        default:
            return nil
        }
    }

    /// Whether the outcome cleared the list.
    static func clearedTheList(_ outcome: UndoOutcome) -> Bool {
        if case .refused(_, let cleared) = outcome {
            return cleared
        }
        return false
    }

    /// The `undo or redo refused` line, after the place: "Undo Publish
    /// Pages from the Edit menu was refused: A.md changed since. The list is
    /// kept."
    static func refusedLine(title: String, settingKey: String? = nil, reason: String, clearedTheList: Bool) -> String {
        var start: String = title + " from the Edit menu was refused: " + reason
        // A Settings change's item is plain "Undo": the line names the
        // setting, as the line of a move does (the review of M3, LOW).
        if let settingKey {
            start = title + " of the setting " + settingKey + " from the Edit menu was refused: " + reason
        }
        if clearedTheList {
            return start + "; the list was cleared."
        }
        return start + ". The list is kept."
    }
}
