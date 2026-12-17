import AppKit
import Observation
import SwiftUI

/// Edit ▸ Undo (⌘Z) and Edit ▸ Redo (⇧⌘Z) for the one list (#899 u7-14,
/// U7g, #989). Apple's "Undo and redo": "Place undo and redo commands in the
/// Edit menu and support the standard keyboard shortcuts. Mac users expect to
/// find undo and redo at the top of the Edit menu; they also expect to use
/// Command–Z and Shift–Command–Z to perform undo and redo, respectively."
///
/// The items exist only in live mode (`EditUndoMode`): with the switch off
/// the Edit menu is the system's own, exactly as before. In live mode they
/// replace the system's group, so the case the system used to cover is built
/// back here: while a text field has focus they undo and redo typing in
/// that field (Russell, #989: "Typing in a text field keeps its own undo."),
/// and while a sheet or an alert is open the list's items are greyed
/// (2026-11-19 ruling 1). The keys belong to these visible items; nothing
/// else catches them.
struct EditUndoCommands: Commands {

    // MARK: - Stored properties

    var model: EditUndoCommandsModel?

    // MARK: - Body

    var body: some Commands {
        if let model {
            CommandGroup(replacing: .undoRedo) {
                EditUndoButton(model: model, direction: .backward)
                EditUndoButton(model: model, direction: .forward)
            }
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
        Button(item.title) {
            Task { @MainActor in
                await model.choose(direction)
            }
        }
        .keyboardShortcut(EditUndoCommandsModel.shortcut(direction))
        .disabled(!item.isEnabled)
    }
}

/// The one seam for whether the items exist: live mode only. The switch
/// itself goes in u7-21; this stays as the mode.
@MainActor
enum EditUndoMode {

    // MARK: - Stored properties

    /// Set by a test; nil reads the switch.
    static var isLiveForATest: Bool?

    // MARK: - Computed properties

    static var isLive: Bool {
        if let isLiveForATest {
            return isLiveForATest
        }
        return UndoSwitch.undoJournalIsLive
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

/// One item as the menu shows it.
nonisolated struct EditUndoItem: Equatable, Sendable {

    // MARK: - Stored properties

    let title: String

    let isEnabled: Bool

    let route: EditUndoRoute
}

/// What the key window holds, read on the main actor when the items are
/// drawn and when one is chosen.
nonisolated struct EditUndoFocus: Equatable, Sendable {

    // MARK: - Stored properties

    /// A sheet or an alert is open (2026-11-19 ruling 1).
    let sheetOrAlertIsOpen: Bool

    /// A text field has focus.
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
        guard let textView = keyWindow?.firstResponder as? NSTextView, textView.isEditable else {
            return EditUndoFocus(sheetOrAlertIsOpen: sheetOpen, textFieldHasFocus: false, typingUndoTitle: nil, typingRedoTitle: nil)
        }
        var undoTitle: String? = nil
        var redoTitle: String? = nil
        if let manager = textView.undoManager {
            if manager.canUndo {
                undoTitle = manager.undoMenuItemTitle
            }
            if manager.canRedo {
                redoTitle = manager.redoMenuItemTitle
            }
        }
        return EditUndoFocus(sheetOrAlertIsOpen: sheetOpen, textFieldHasFocus: true, typingUndoTitle: undoTitle, typingRedoTitle: redoTitle)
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

    @ObservationIgnored let focus: @MainActor () -> EditUndoFocus

    /// The list's move, run off the main actor, of the step the item named
    /// alone (#899 u7-14c, MEDIUM 4).
    @ObservationIgnored let move: @Sendable (UndoDirection, UndoJudgedStep) async -> UndoOutcome

    /// The focused text field's own undo or redo.
    @ObservationIgnored let typing: @MainActor (UndoDirection) -> Void

    /// Shows the step's course: its code and its working folder's path.
    @ObservationIgnored let showCourse: @MainActor (_ course: String, _ folderPath: String?) -> Void

    /// Says one of the contract's sentences once.
    @ObservationIgnored let say: @MainActor (String) -> Void

    /// Whether the step the item named needs Obsidian closed first
    /// (`UndoObsidianHold`), judged off the main actor (#899 u7-14c, HIGH 2),
    /// or is no longer the step to move (u7-19d).
    @ObservationIgnored let obsidianCheck: @MainActor (UndoDirection, UndoJudgedStep) async -> UndoObsidianHold.Answer

    /// Asks the hold's question; true only for the button that closes
    /// Obsidian and takes the step, false for Cancel.
    @ObservationIgnored let askToCloseObsidian: @MainActor (UndoObsidianHold.Request, UndoDirection) async -> Bool

    /// Closes Obsidian, runs the move, and opens the vaults again
    /// (`WorkspaceModel.closingObsidian`), answering the move's outcome.
    @ObservationIgnored let closingObsidian: @MainActor (UndoObsidianHold.Request, @escaping @MainActor () async -> UndoOutcome) async -> UndoOutcome

    @ObservationIgnored private var listening: Task<Void, Never>?

    /// Set while one choice of Undo or Redo runs (#899 u7-19d): a second
    /// press meanwhile, such as a quick double Command-Z while the first
    /// waits on its Obsidian check, does nothing.
    @ObservationIgnored private(set) var choosing: Bool = false

    // MARK: - Initializer

    init(
        menuState: UndoMenuState,
        focus: @escaping @MainActor () -> EditUndoFocus,
        move: @escaping @Sendable (UndoDirection, UndoJudgedStep) async -> UndoOutcome,
        typing: @escaping @MainActor (UndoDirection) -> Void,
        showCourse: @escaping @MainActor (_ course: String, _ folderPath: String?) -> Void,
        say: @escaping @MainActor (String) -> Void,
        obsidianCheck: @escaping @MainActor (UndoDirection, UndoJudgedStep) async -> UndoObsidianHold.Answer = { (_: UndoDirection, _: UndoJudgedStep) async -> UndoObsidianHold.Answer in
            return UndoObsidianHold.Answer.noQuestion
        },
        askToCloseObsidian: @escaping @MainActor (UndoObsidianHold.Request, UndoDirection) async -> Bool = { (_: UndoObsidianHold.Request, _: UndoDirection) async -> Bool in
            return false
        },
        closingObsidian: @escaping @MainActor (UndoObsidianHold.Request, @escaping @MainActor () async -> UndoOutcome) async -> UndoOutcome = { (_: UndoObsidianHold.Request, act: @escaping @MainActor () async -> UndoOutcome) async -> UndoOutcome in
            return await act()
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
    }

    // MARK: - Functions

    /// The app's model, live mode only: nil with the switch off, so the
    /// Edit menu is the system's own, exactly as before.
    static func forTheApp() -> EditUndoCommandsModel? {
        if !EditUndoMode.isLive {
            return nil
        }
        let journal: UndoJournal = UndoJournalLocation.standardJournal()
        let state: UndoMenuState = UndoMenuState(journal: journal)
        let model: EditUndoCommandsModel = EditUndoCommandsModel(
            menuState: state,
            focus: { EditUndoFocus.now() },
            move: { (direction: UndoDirection, named: UndoJudgedStep) async -> UndoOutcome in
                // Judged, leased and moved by the one path (u7-12, u7-10c):
                // the list's `undoNewestAndRederive` or
                // `redoNewestAndRederive`, off the main actor, of the step
                // the item named alone (u7-14c).
                return await UndoLeaseTaking.move(direction, in: journal, named: named)
            },
            typing: { (direction: UndoDirection) in
                EditUndoCommandsModel.sendToTheFocusedField(direction)
            },
            showCourse: { (course: String, folderPath: String?) in
                EditUndoCommandsModel.showTheCourse(course, inFolderAt: folderPath)
            },
            say: { (sentence: String) in
                EditUndoCommandsModel.sayOnce(sentence)
            },
            obsidianCheck: { (direction: UndoDirection, named: UndoJudgedStep) async -> UndoObsidianHold.Answer in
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
            closingObsidian: { (request: UndoObsidianHold.Request, act: @escaping @MainActor () async -> UndoOutcome) async -> UndoOutcome in
                var result: UndoOutcome = UndoOutcome.notAvailable
                await WorkspaceModel.closingObsidian(
                    from: request.from,
                    after: request.after,
                    openVaultPaths: request.openVaultPaths
                ) {
                    result = await act()
                    return EditUndoCommandsModel.moved(result)
                }
                return result
            }
        )
        state.startListening()
        model.startListening()
        Task { @MainActor in
            await state.refresh()
        }
        return model
    }

    /// Every moment the key window's focus may have changed: a text field
    /// begins or ends editing or is typed in, a window becomes or stops being
    /// key, a sheet begins or ends, or a menu begins tracking (the menu
    /// opening, the review of u7-10c, LOW 4).
    nonisolated static var focusPoints: [Notification.Name] {
        return [
            NSText.didBeginEditingNotification,
            NSText.didEndEditingNotification,
            NSText.didChangeNotification,
            NSWindow.didBecomeKeyNotification,
            NSWindow.didResignKeyNotification,
            NSWindow.willBeginSheetNotification,
            NSWindow.didEndSheetNotification,
            NSMenu.didBeginTrackingNotification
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
        if answer.isEnabled {
            return EditUndoItem(title: answer.title, isEnabled: true, route: .theList)
        }
        return EditUndoItem(title: answer.title, isEnabled: false, route: .greyed)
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
        if chosen.route == .typing {
            typing(direction)
            return
        }
        if chosen.route != .theList {
            return
        }
        var judged: UndoMenuJudgedAnswer = menuState.judged.redo
        if direction == .backward {
            judged = menuState.judged.undo
        }
        // The step the item named is the one the move may act on (u7-14c).
        var named: UndoJudgedStep = UndoJudgedStep.noStep
        if let judgedSeq = judged.seq {
            named = UndoJudgedStep.numbered(judgedSeq)
        }
        // Obsidian holding the named step's course folder is asked about
        // first, in either direction; Cancel moves nothing (u7-14c, HIGH 2).
        // A step other than the named one newest now asks nothing and moves
        // nothing, as the move itself would refuse (u7-19d).
        let hold: UndoObsidianHold.Answer = await obsidianCheck(direction, named)
        if hold == UndoObsidianHold.Answer.notTheNamedStep {
            await menuState.refresh()
            return
        }
        let outcome: UndoOutcome
        if case .closeObsidianFirst(let request) = hold {
            let closeAndMove: Bool = await askToCloseObsidian(request, direction)
            if !closeAndMove {
                await menuState.refresh()
                return
            }
            // Judged once more after yes, before Obsidian is quit: the
            // question may have stayed open while another change landed
            // (u7-19d). Obsidian is quit only for the named step, free.
            let holdAfterYes: UndoObsidianHold.Answer = await obsidianCheck(direction, named)
            switch holdAfterYes {
            case .notTheNamedStep:
                await menuState.refresh()
                return
            case .noQuestion:
                outcome = await move(direction, named)
            case .closeObsidianFirst(let requestNow):
                outcome = await closingObsidian(requestNow) { () async -> UndoOutcome in
                    return await self.move(direction, named)
                }
            }
        } else {
            outcome = await move(direction, named)
        }
        var startsAtTheNextLogin: [String] = []
        var moved: Bool = false
        var movedSeq: Int? = nil
        switch outcome {
        case .undone(let seq, _, let starts):
            moved = true
            movedSeq = seq
            startsAtTheNextLogin = starts
        case .redone(let seq, _, let starts):
            moved = true
            movedSeq = seq
            startsAtTheNextLogin = starts
        default:
            // A refusal, another change under way, the list unavailable, a
            // what is left apart: the contract has no words for Plantoir to
            // say yet (parked in the notes); not available and nothing to
            // undo say nothing (ruling 10).
            moved = false
        }
        if movedSeq != judged.seq {
            // The course shown is the moved step's (u7-14c): a step other
            // than the one the item named shows none.
            moved = false
        }
        if moved, let course = judged.course {
            // Ruling 11: "Plantoir shows that course afterwards."
            showCourse(course, judged.workingFolderPath)
        }
        if !startsAtTheNextLogin.isEmpty {
            say(AssistWording.undoScheduleStartsAtTheNextLogin)
        }
        // For u7-15: the offer to deploy after a move
        // (`WorkspaceModel.afterUndoMove`) is called from here once M1 to M3
        // land; nothing calls it yet.
        await menuState.refresh()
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
        alert.messageText = CourseRenamer.obsidianHoldTitle(course: request.courseFolderName)
        alert.informativeText = CourseRenamer.obsidianQuestion(for: request.question, openVaultCount: request.openVaultPaths.count)
        alert.addButton(withTitle: CourseRenamer.obsidianHoldButton(for: holdDirection))
        alert.addButton(withTitle: "Cancel")
        return alert.runModal() == NSApplication.ModalResponse.alertFirstButtonReturn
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

    /// The window on the step's working folder, brought to the front with
    /// the step's course selected; when no window has that folder open,
    /// nothing is shown (the review of u7-14, LOW 5, waits for PARKED 18).
    static func showTheCourse(_ course: String, inFolderAt folderPath: String?) {
        var chosen: WorkspaceModel? = nil
        for model in WorkspaceModel.windowModels {
            if folderPath != nil && model.undoMenuFolderPath == folderPath {
                chosen = model
                break
            }
        }
        guard let chosen else {
            return
        }
        var code: String = course
        for candidate in chosen.courses where candidate.code.uppercased() == course.uppercased() {
            code = candidate.code
        }
        chosen.selection = SidebarSelection.course(code)
        chosen.window?.makeKeyAndOrderFront(nil)
    }

    /// One of the contract's sentences, said once in an alert: its first
    /// sentence the title, the rest the message (Apple's "Alerts": "avoid
    /// overly long titles that wrap to more than two lines").
    static func sayOnce(_ sentence: String) {
        let alert: NSAlert = NSAlert()
        var title: String = sentence
        var message: String = ""
        if let end = sentence.range(of: ". ") {
            title = String(sentence[sentence.startIndex..<end.upperBound]).trimmingCharacters(in: .whitespaces)
            message = String(sentence[end.upperBound...])
        }
        alert.messageText = title
        alert.informativeText = message
        if let window = NSApp.mainWindow {
            alert.beginSheetModal(for: window)
        } else {
            alert.runModal()
        }
    }
}
