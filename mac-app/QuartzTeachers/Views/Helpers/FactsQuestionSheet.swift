import SwiftUI

/// One fact in a question's sheet: a few words of label, a few of value
/// (#834).
nonisolated struct FactsQuestionRow: Identifiable, Equatable, Sendable {

    // MARK: - Stored properties

    let label: String
    let value: String

    // MARK: - Computed properties

    var id: String {
        // With its value: a section on two web hosts has two custom domains.
        return label + "\n" + value
    }
}

/// A question that asks before something hard to take back (#834, Russell
/// 2026-11-13: "This dialog reads as a wall of text. Separate pertinent
/// information from the message the app is trying to convey."): a title that
/// asks, ONE short sentence saying what will happen, then the facts as
/// labelled rows, then the buttons.
nonisolated struct FactsQuestion: Equatable, Sendable {

    // MARK: - Stored properties

    let title: String
    let message: String

    /// Only the facts there are: a fact that is missing is no row at all,
    /// never a blank one.
    let rows: [FactsQuestionRow]

    /// The button that goes ahead.
    let action: String

    let cancel: String

    /// A second way to go ahead, for a question with three answers: a backup
    /// made for one section (R43-83, Russell 2026-12-23), and a name that is
    /// taken (#1002). Nil, and no third button, for every other.
    var otherAction: String? = nil

    /// Where the second way to go ahead stands: false, between Cancel and
    /// `action`; true, before both, as the Finder draws Keep Both, Stop,
    /// Replace.
    var otherActionLeads: Bool = false
}

/// The sheet every such question is shown in (#834): a name that is taken, sharing
/// without a password, Restore from Backup, Stop Sharing, and removing an
/// assistant (#1002).
///
/// **The keys follow Apple's Human Interface Guidelines (#973, Russell
/// 2026-11-15).** Each visible button carries at most one key, and there is
/// no hidden control.
///
/// - On a question before something hard to take back
///   (`goAheadIsTheDefault` false) there is NO default button, so Return
///   does nothing: the sheet stays open and nothing is answered. Alerts,
///   https://developer.apple.com/design/human-interface-guidelines/alerts:
///   "Note that you don't want to make a Cancel button the default button",
///   and "If you want to encourage people to read an alert and not just
///   automatically press Return to dismiss it, avoid making any button the
///   default button." The cancelling button carries Escape
///   (`.keyboardShortcut(.cancelAction)`); the action carries no key, and
///   is not drawn red (#987, Russell's ruling Q1 on #975): the teacher chose
///   it deliberately, and Alerts says "Use the destructive style to identify
///   a button that performs a destructive action people didn't deliberately
///   choose." In a sheet a plain button takes no key of its own, so the
///   action is plain; in a SwiftUI `.alert` it would take Return (measured,
///   `AlertKeysTests`), which is why the questions moved to this sheet
///   (#1002).
/// - A question with a second way to go ahead (`otherAction`, R43-83) has
///   three plain buttons, Cancel, the second, the action, and no default:
///   "up to three buttons" (Alerts).
/// - The question about a name that is taken (`otherActionLeads`, #1002)
///   has them as the Finder does: Keep Both, Stop, Replace, equally wide, and
///   Stop carries Escape as every cancelling button here does.
/// - Where going ahead is the default (`goAheadIsTheDefault` true), the
///   action is the default button (Return) and the cancelling button
///   carries Escape. Buttons,
///   https://developer.apple.com/design/human-interface-guidelines/buttons:
///   the primary button is "the button people are most likely to choose".
///
/// The cancelling button leads and the action trails in both: "Always place
/// the default button on the trailing side of a row"; "Cancel buttons are
/// typically on the leading side" (Alerts).
///
/// Escape is a key equivalent, not `.onExitCommand` alone (#973):
/// `.onExitCommand` fires only while something inside the sheet holds the
/// keys, and with Keyboard Navigation off, the macOS default, nothing does,
/// so SwiftUI closed the sheet through its binding without running `cancel`.
/// `QuestionKeysTests` presses each key on each question and checks which
/// closure answered.
///
/// **Closing without an answer is Cancel (#973, Russell 2026-11-16).** The
/// keys are not the whole story: with Keyboard Navigation off, Command-Period
/// closed the sheet through its binding and `cancel` never ran. So a question
/// is always presented with `.factsQuestionSheet(isPresented:)` or
/// `.factsQuestionSheet(item:)`, never a bare `.sheet`: if the sheet goes
/// away by any route before one of its buttons answered, its `cancel` runs,
/// exactly once. See `FactsQuestionPresentation`.
///
/// **The layout (#1000, Russell 2026-12-22).** Three levels, so the sheet is
/// not a wall of one size: Plantoir's icon beside a 17-point bold title
/// (`.title2`, bold), the sentence under it at 13 (`.body`), and the facts at
/// 12 (`.callout`) in a tinted block (`FactsQuestionFacts`). Typography: "Adjust
/// font weight, size, and color as needed to emphasize important information
/// and help people visualize hierarchy." The icon is the one a system alert
/// shows (Alerts: "macOS automatically displays your app icon in an alert").
/// Every height is what its text needs, so nothing is cut off; the width is
/// the same for every question. VoiceOver reads the title, the message, then
/// each fact as "label, value"; it skips the icon.
struct FactsQuestionSheet: View {

    // MARK: - Stored properties

    let question: FactsQuestion

    /// Prefixes the controls' accessibility identifiers.
    let identifier: String

    /// True only for a question whose going ahead is the safe and expected
    /// answer, so it is the default and takes Return (#833: after Change
    /// Password, Share Again sends the new password, and Russell made it the
    /// default). False for every question before something hard to take
    /// back, where no button is the default and Return does nothing (#973).
    /// The cancelling button answers Escape either way.
    var goAheadIsTheDefault: Bool = false

    /// What the question's `otherAction` does, for a question with three
    /// answers (R43-83).
    var otherGoAhead: (() -> Void)? = nil

    /// The page its Help button opens, before the buttons that share the
    /// row; nil for a question Help has no page about (#886).
    var helpPage: DialogHelpPage? = nil

    let goAhead: () -> Void
    let cancel: () -> Void

    /// The one width of every question sheet (#1000).
    static let width: CGFloat = 480

    /// The margin on every side.
    static let margin: CGFloat = 20

    /// The clear space above the buttons, as in the system's own alerts.
    static let spaceAboveButtons: CGFloat = 26

    /// The picture's side: Plantoir's icon, as a system alert shows it.
    static let pictureSide: CGFloat = 52

    // MARK: - Computed properties

    /// With three buttons, the two that go ahead are as wide as their words
    /// need, so neither is cut off, and Cancel takes the rest of the row.
    /// Three buttons of one short word or two (`otherActionLeads`) share the
    /// row equally instead.
    private var goingAheadIsAsWideAsItsWords: Bool {
        return question.otherAction != nil && otherGoAhead != nil && !question.otherActionLeads
    }

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            HStack(alignment: .center, spacing: 14) {
                Image(nsImage: NSApp.applicationIconImage)
                    .resizable()
                    .frame(width: FactsQuestionSheet.pictureSide, height: FactsQuestionSheet.pictureSide)
                    .accessibilityHidden(true)
                VStack(alignment: .leading, spacing: 5) {
                    Text(question.title)
                        .font(.title2.bold())
                        .fixedSize(horizontal: false, vertical: true)
                        .accessibilityAddTraits(.isHeader)
                        .accessibilityIdentifier("\(identifier)Title")
                    if !question.message.isEmpty {
                        Text(question.message)
                            .font(.body)
                            .fixedSize(horizontal: false, vertical: true)
                            .accessibilityIdentifier("\(identifier)Message")
                    }
                }
                .frame(maxWidth: .infinity, alignment: .leading)
            }
            FactsQuestionFacts(rows: question.rows, identifier: identifier)
                .padding(.top, 18)
            // Two equal buttons, or three (R43-83). Cancel leads and the action trails, as the
            // Alerts page places them (#973).
            HStack(spacing: 9) {
                if let helpPage {
                    DialogHelpButton(helpPage)
                }
                if question.otherActionLeads {
                    otherGoAheadButton
                }
                // Cancel carries Escape and nothing else.
                Button(role: .cancel) {
                    cancel()
                } label: {
                    Text(question.cancel)
                        .frame(maxWidth: .infinity)
                }
                .keyboardShortcut(.cancelAction)
                .accessibilityIdentifier("\(identifier)Cancel")
                if !question.otherActionLeads {
                    otherGoAheadButton
                }
                if goAheadIsTheDefault {
                    // The default button: Return, and nothing else.
                    Button {
                        goAhead()
                    } label: {
                        Text(question.action)
                            .frame(maxWidth: goingAheadIsAsWideAsItsWords ? nil : .infinity)
                    }
                    .fixedSize(horizontal: goingAheadIsAsWideAsItsWords, vertical: false)
                    .defaultButton(isEnabled: true)
                    .accessibilityIdentifier("\(identifier)GoAhead")
                } else {
                    // No default button at all, so a Return typed out of
                    // habit answers nothing (Russell's ruling 1 on #973).
                    // Not red either (#987): the teacher chose this action
                    // on purpose. Alerts: "Use the destructive style to
                    // identify a button that performs a destructive action
                    // people didn't deliberately choose."
                    Button {
                        goAhead()
                    } label: {
                        Text(question.action)
                            .frame(maxWidth: goingAheadIsAsWideAsItsWords ? nil : .infinity)
                    }
                    .fixedSize(horizontal: goingAheadIsAsWideAsItsWords, vertical: false)
                    .accessibilityIdentifier("\(identifier)GoAhead")
                }
            }
            .controlSize(.large)
            .padding(.top, FactsQuestionSheet.spaceAboveButtons)
        }
        .padding(FactsQuestionSheet.margin)
        .frame(width: FactsQuestionSheet.width)
        .onExitCommand {
            cancel()
        }
    }

    /// The second way to go ahead: plain, with no key, as the action is
    /// (R43-83).
    @ViewBuilder
    private var otherGoAheadButton: some View {
        if let otherAction = question.otherAction, let otherGoAhead {
            Button {
                otherGoAhead()
            } label: {
                Text(otherAction)
                    .frame(maxWidth: goingAheadIsAsWideAsItsWords ? nil : .infinity)
            }
            .fixedSize(horizontal: goingAheadIsAsWideAsItsWords, vertical: false)
            .accessibilityIdentifier("\(identifier)OtherGoAhead")
        }
    }
}

/// A question's facts, in two columns on a tinted block (#1000): labels
/// right-aligned against left-aligned values, each value wrapping inside its
/// own column. Quieter than the question by size and place, never by pale
/// grey: every word is in the primary label colour (10.46:1 or more on the
/// tint in Light and 6.80:1 in Dark; the secondary one is under the 4.5:1
/// minimum in Light).
struct FactsQuestionFacts: View {

    // MARK: - Stored properties

    let rows: [FactsQuestionRow]

    /// Prefixes the rows' accessibility identifiers.
    let identifier: String

    /// The tint behind the facts: the system's own fill, which follows Light
    /// and Dark.
    static let tint: NSColor = NSColor.secondarySystemFill

    // MARK: - Body

    var body: some View {
        Grid(alignment: .leadingFirstTextBaseline, horizontalSpacing: 12, verticalSpacing: 7) {
            ForEach(rows) { (row: FactsQuestionRow) in
                GridRow {
                    // The colon is drawn here and nowhere else (R43-92);
                    // VoiceOver hears the label with its value, as one,
                    // with no colon.
                    Text("\(row.label):")
                        .fontWeight(.semibold)
                        .multilineTextAlignment(.trailing)
                        .fixedSize(horizontal: false, vertical: true)
                        .gridColumnAlignment(.trailing)
                        .accessibilityHidden(true)
                    Text(row.value)
                        .multilineTextAlignment(.leading)
                        .textSelection(.enabled)
                        .fixedSize(horizontal: false, vertical: true)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .accessibilityLabel(Text("\(row.label), \(row.value)"))
                        .accessibilityIdentifier("\(identifier)Row")
                }
            }
        }
        .font(.callout)
        .padding(.horizontal, 14)
        .padding(.vertical, 12)
        .background(Color(nsColor: FactsQuestionFacts.tint), in: RoundedRectangle(cornerRadius: 10))
    }
}

/// Presents a `FactsQuestionSheet` so that closing it without an answer is
/// answering Cancel (#973, Russell 2026-11-16: "make it structural").
///
/// Escape, Command-Period, and whatever else macOS does to end a sheet all
/// close it by setting the presentation's binding to false; with Keyboard
/// Navigation off, Command-Period did only that, and the question was left
/// unanswered. So the binding handed to `.sheet` is this one: when the
/// system sets it to false while the question is still unanswered, the
/// sheet's `cancel` runs first, then the presenter's own state is cleared.
/// `onDismiss` checks the same fact, for a sheet that went away by any
/// other route, and then gets ready for the next time the question is
/// asked.
///
/// `answered` is what makes a second run impossible: both buttons (and
/// `.onExitCommand`) set it before their closure runs, and nothing runs
/// `cancel` once it is set. So Cancel or Escape followed by the sheet
/// closing runs `cancel` once, and going ahead followed by the sheet
/// closing runs nothing more. Nothing is timed. Nothing a teacher sees
/// changes: the sheet, its buttons and their keys are exactly as before.
struct FactsQuestionPresentation: ViewModifier {

    // MARK: - Stored properties

    /// The presenter's own state: true while the question is asked.
    @Binding var isPresented: Bool

    /// The question as the presenter writes it.
    let makeSheet: () -> FactsQuestionSheet

    /// True once this showing of the question has been answered, by one of
    /// its buttons or by Cancel run for it here.
    @State private var answered: Bool = false

    // MARK: - Computed properties

    /// The binding SwiftUI closes the sheet through. A close that arrives
    /// while the question is unanswered is Cancel.
    private var closingIsCancel: Binding<Bool> {
        return Binding(
            get: {
                return isPresented
            },
            set: { (showing: Bool) in
                if !showing && isPresented {
                    cancelIfUnanswered()
                }
                isPresented = showing
            }
        )
    }

    // MARK: - Functions

    func body(content: Content) -> some View {
        content
            .sheet(isPresented: closingIsCancel, onDismiss: {
                cancelIfUnanswered()
                // Ready for the next time the question is asked.
                answered = false
            }) {
                FactsQuestionSheet(answering: makeSheet(), answered: $answered)
            }
    }

    /// Runs the question's `cancel`, unless it has already been answered.
    private func cancelIfUnanswered() {
        if answered {
            return
        }
        answered = true
        makeSheet().cancel()
    }
}

extension FactsQuestionSheet {

    // MARK: - Initializer

    /// `sheet` with each of its answers first marking the question
    /// `answered` (#973), so the presentation never cancels it again.
    init(answering sheet: FactsQuestionSheet, answered: Binding<Bool>) {
        var otherGoAhead: (() -> Void)? = nil
        if let sheetsOther = sheet.otherGoAhead {
            otherGoAhead = {
                answered.wrappedValue = true
                sheetsOther()
            }
        }
        self.init(
            question: sheet.question,
            identifier: sheet.identifier,
            goAheadIsTheDefault: sheet.goAheadIsTheDefault,
            otherGoAhead: otherGoAhead,
            helpPage: sheet.helpPage,
            goAhead: {
                answered.wrappedValue = true
                sheet.goAhead()
            },
            cancel: {
                if answered.wrappedValue {
                    return
                }
                answered.wrappedValue = true
                sheet.cancel()
            }
        )
    }
}

/// `FactsQuestionPresentation` for a question shown for an item, as
/// the question about a taken name is: the same rule, that closing
/// without an answer is Cancel, exactly once (#973).
///
/// Two routes, each tested on its own (the #973 review):
///
/// - The system closes the sheet through the binding handed to `.sheet`:
///   the showing question's `cancel` runs first, as in
///   `FactsQuestionPresentation`.
/// - The presenter's own item changes, to nil or to another item: the
///   question that WAS showing went away, so `onChange` cancels that one,
///   if it is unanswered. SwiftUI swaps a sheet's content when the item
///   changes and does not dismiss it (measured), so no `onDismiss` comes
///   for the old one; and a dismissal by any route ends with the item nil,
///   so `onChange` sees every one. That makes an `onDismiss` here
///   redundant, and it was taken out rather than left untested.
///
/// The record of what is showing is replaced only in `onChange`, AFTER the
/// old one is settled, so a question can only ever be cancelled as itself:
/// when the item changes from A to B, A is cancelled, never B.
struct FactsQuestionItemPresentation<Item: Identifiable>: ViewModifier {

    // MARK: - Types

    /// The item a question is showing for, and whether that showing has
    /// been answered.
    struct Asking {

        // MARK: - Stored properties

        let item: Item
        var answered: Bool
    }

    // MARK: - Stored properties

    /// The presenter's own state: the item the question is asked about, or
    /// nil.
    @Binding var item: Item?

    /// The question as the presenter writes it for an item.
    let makeSheet: (Item) -> FactsQuestionSheet

    /// Runs once the question has gone from the window, whatever its answer:
    /// for a presenter that shows another sheet after it (#723).
    var whenGone: () -> Void = {}

    /// The showing now on screen, or nil.
    @State private var asking: Asking?

    // MARK: - Computed properties

    /// The binding SwiftUI closes the sheet through. A close that arrives
    /// while the question is unanswered is Cancel.
    private var closingIsCancel: Binding<Item?> {
        return Binding(
            get: {
                return item
            },
            set: { (shown: Item?) in
                if shown == nil {
                    cancelIfUnanswered()
                }
                item = shown
            }
        )
    }

    // MARK: - Functions

    func body(content: Content) -> some View {
        content
            .sheet(item: closingIsCancel, onDismiss: whenGone) { (shown: Item) in
                FactsQuestionSheet(answering: makeSheet(shown), answered: answered(for: shown))
            }
            .onChange(of: item?.id, initial: true) { (previous: Item.ID?, current: Item.ID?) in
                if previous != current {
                    // The question that was showing went away.
                    cancelIfUnanswered()
                }
                if let item {
                    asking = Asking(item: item, answered: false)
                } else {
                    asking = nil
                }
            }
    }

    /// Whether the showing for `shown` has been answered. Setting it marks
    /// that showing, and no other.
    private func answered(for shown: Item) -> Binding<Bool> {
        return Binding(
            get: {
                guard let asking, asking.item.id == shown.id else {
                    return false
                }
                return asking.answered
            },
            set: { (isAnswered: Bool) in
                if let current = asking, current.item.id == shown.id {
                    asking = Asking(item: current.item, answered: isAnswered)
                }
            }
        )
    }

    /// Runs `cancel` for the showing on record, unless it has been
    /// answered; it is then answered, so `cancel` never runs for it twice.
    private func cancelIfUnanswered() {
        guard let current = asking, !current.answered else {
            return
        }
        asking = Asking(item: current.item, answered: true)
        makeSheet(current.item).cancel()
    }
}

extension View {

    /// Shows a question with its facts while `isPresented` is true; closed
    /// without an answer, by any route, it is answered Cancel (#973).
    func factsQuestionSheet(
        isPresented: Binding<Bool>,
        content: @escaping () -> FactsQuestionSheet
    ) -> some View {
        return modifier(FactsQuestionPresentation(isPresented: isPresented, makeSheet: content))
    }

    /// Shows a question with its facts about `item` while it is set; closed
    /// without an answer, by any route, it is answered Cancel (#973).
    func factsQuestionSheet<Item: Identifiable>(
        item: Binding<Item?>,
        whenGone: @escaping () -> Void = {},
        content: @escaping (Item) -> FactsQuestionSheet
    ) -> some View {
        return modifier(FactsQuestionItemPresentation(item: item, makeSheet: content, whenGone: whenGone))
    }
}
