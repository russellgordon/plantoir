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

extension SectionVerbSheetModel {

    // MARK: - Computed properties

    /// The change the sheet is saying in its table, or nil at any other step.
    var leftPartWay: ChangeLeftPartWay? {
        if case .leftPartWay(let left) = stage {
            return left
        }
        return nil
    }

    /// Whether the sheet is fitted to what it shows, smaller as well as
    /// larger: at the answer (#654), at the table of pages, and at the plan
    /// or choice shown again after that table. Not while it works, so the
    /// sheet does not shrink to the wheel and grow again.
    var fitsItsContent: Bool {
        switch stage {
        case .finished:
            return true
        case .working:
            return false
        case .choosing, .askingAboutLaterClasses, .planned, .leftPartWay:
            return hasShownPagesLeftPartWay
        }
    }

    // MARK: - Functions

    /// Says `left` in the table. With the sheet gone already, its window
    /// closed while the change was at work, nobody can answer: Not Now.
    func showInTheTable(_ left: ChangeLeftPartWay) {
        guard !sheetHasGone else {
            ChangesLeftPartWay.shared.notNow(left)
            return
        }
        hasShownPagesLeftPartWay = true
        waitsForAnAnswer = true
        stage = .leftPartWay(left)
    }

    /// Not Now: the section's banner stands, and Plantoir keeps trying.
    /// Once only, and nothing when another button was pressed.
    func notNow() {
        guard waitsForAnAnswer, let left = leftPartWay else {
            return
        }
        waitsForAnAnswer = false
        ChangesLeftPartWay.shared.notNow(left)
    }

    /// The sheet has gone. Without a button pressed, that is Not Now.
    func theSheetWentAway() {
        sheetHasGone = true
        notNow()
    }
}
