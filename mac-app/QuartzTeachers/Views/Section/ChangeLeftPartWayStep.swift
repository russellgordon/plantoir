import AppKit
import SwiftUI

/// The step of the Section menu's sheet that says only some of the pages were
/// published or hidden (#1068, ruling 224.1): the ways out, a row for each
/// page with what it is now, and the likely cause. The sheet's title is the
/// change's. `shared-rules.json` →
/// `undo.savesOfSeveralPages.whenPuttingBackFails.table`.
struct ChangeLeftPartWayStep: View {

    // MARK: - Stored properties

    let change: ChangeLeftPartWay

    // MARK: - Body

    var body: some View {
        Text(ChangeLeftPartWay.Wording.canPutBackOrFinish)
            .fixedSize(horizontal: false, vertical: true)
            .accessibilityIdentifier("changeLeftPartWayText")
        PageListTable(
            rows: change.pageRows,
            pageHeading: ChangeLeftPartWay.Wording.pageColumn,
            saysHeading: ChangeLeftPartWay.Wording.nowColumn,
            identifier: "changeLeftPartWayTable"
        )
        FactsQuestionFacts(rows: change.factsUnderTheTable, identifier: "changeLeftPartWayFacts")
    }
}

/// Its three buttons: Escape is Not Now, and Return is Finish.
struct ChangeLeftPartWayButtons: View {

    // MARK: - Stored properties

    let notNow: () -> Void
    let putEverythingBack: () -> Void
    let finish: () -> Void

    // MARK: - Body

    var body: some View {
        HStack {
            Spacer()
            Button(ChangeLeftPartWay.Wording.notNowButton, role: .cancel) {
                notNow()
            }
            .keyboardShortcut(.cancelAction)
            .accessibilityIdentifier("changeLeftPartWaySheetNotNow")
            Button(ChangeLeftPartWay.Wording.putEverythingBackButton) {
                putEverythingBack()
            }
            .accessibilityIdentifier("changeLeftPartWaySheetPutBack")
            Button(ChangeLeftPartWay.Wording.finishButton) {
                finish()
            }
            .defaultButton(isEnabled: true)
            .accessibilityIdentifier("changeLeftPartWaySheetFinish")
        }
    }
}

/// Tells the model when its sheet has gone, from AppKit's own events: the
/// sheet has ended, or the window it hangs from closes. `onDisappear` alone
/// is not enough: MEASURED (macOS 26.6, `ChangeLeftPartWayTests`), it is told
/// of neither within five seconds.
struct ToldWhenItsSheetGoes: ViewModifier {

    // MARK: - Types

    /// The sheet's window and the one it hangs from, held weakly: the sheet
    /// holds this view.
    @MainActor
    final class Windows {

        // MARK: - Stored properties

        weak var sheet: NSWindow? = nil
        weak var parent: NSWindow? = nil
    }

    // MARK: - Stored properties

    let model: SectionVerbSheetModel

    @State var windows: Windows = Windows()

    // MARK: - Body

    func body(content: Content) -> some View {
        content
            .background(WindowAccessor { (window: NSWindow) in
                windows.sheet = window
            })
            .onChange(of: model.stage) {
                // The sheet is up by the time it moves to another step.
                if let parent = windows.sheet?.sheetParent {
                    windows.parent = parent
                }
            }
            .onReceive(NotificationCenter.default.publisher(for: NSWindow.didEndSheetNotification)) { notification in
                lookAt(notification)
            }
            .onReceive(NotificationCenter.default.publisher(for: NSWindow.willCloseNotification)) { notification in
                lookAt(notification)
            }
            .onDisappear {
                model.theSheetWentAway()
            }
    }

    // MARK: - Functions

    /// One sheet at a time hangs from a window, so its end is this one's.
    private func lookAt(_ notification: Notification) {
        if let window = notification.object as? NSWindow, window === windows.parent {
            model.theSheetWentAway()
        }
    }
}

extension SectionVerbSheetModel {

    // MARK: - Computed properties

    /// The change the sheet is saying in its table, or nil at any other step.
    var leftPartWay: ChangeLeftPartWay? {
        if case .leftPartWay(let left) = stage {
            return left
        }
        return nil
    }

    /// The versions the sheet is telling of, or nil at any other step.
    var versionsKept: AnotherProgramChangedAPage? {
        if case .versionsKept(let kept) = stage {
            return kept
        }
        return nil
    }

    /// Whether the sheet is fitted to what it shows, smaller as well as
    /// larger: at the answer (#654), at either table of pages, and at the plan
    /// or choice shown again after that table. Not while it works, so the
    /// sheet does not shrink to the wheel and grow again.
    var fitsItsContent: Bool {
        switch stage {
        case .finished:
            return true
        case .working:
            return false
        case .versionsKept:
            return true
        case .choosing, .askingAboutLaterClasses, .planned, .leftPartWay:
            return hasShownPagesLeftPartWay
        }
    }

    // MARK: - Functions

    /// Says `left`, with its three buttons: in the table, or, for one page
    /// alone and a change that counts, in the alert over what the teacher last
    /// read (`whenPuttingBackFails`). Of the hide at Deploy too.
    func showThatItIsLeftPartWay(_ left: ChangeLeftPartWay) {
        if left.isSaidInATable {
            showInTheTable(left)
            return
        }
        guard canBeAnswered(left) else {
            return
        }
        stoppedChange = StoppedChange(left)
        stage = stageLastRead
    }

    /// Says `left` in the table.
    func showInTheTable(_ left: ChangeLeftPartWay) {
        guard canBeAnswered(left) else {
            return
        }
        hasShownPagesLeftPartWay = true
        stage = .leftPartWay(left)
    }

    /// Whether the three buttons of `left` can be answered, and then they wait
    /// for it. A deploy waiting for the hide of its unticked classes (#475) is
    /// cancelled: they are not all hidden. With the sheet gone already, its
    /// window closed while the change was at work, nobody can answer: Not Now.
    private func canBeAnswered(_ left: ChangeLeftPartWay) -> Bool {
        cancelTheDeploy()
        guard !sheetHasGone else {
            ChangesLeftPartWay.shared.notNow(left)
            return false
        }
        waitsForAnAnswer = true
        return true
    }

    /// Not Now: the section's banner stands, and Plantoir keeps trying.
    /// Once only, and nothing when another button was pressed.
    func notNow() {
        guard waitsForAnAnswer, let left = leftPartWay ?? stoppedChange?.leftPartWay else {
            return
        }
        waitsForAnAnswer = false
        ChangesLeftPartWay.shared.notNow(left)
    }

    /// The sheet has gone. Without a button pressed, that is Not Now, and a
    /// deploy still waiting on the sheet's question is cancelled.
    func theSheetWentAway() {
        sheetHasGone = true
        cancelTheDeploy()
        notNow()
    }
}
