import SwiftUI

/// One stop of a change that could not be saved, with nothing changed, as the
/// system's alert says it over the sheet the change was asked from (rulings
/// 219.1 and 221.1): the title, short paragraphs, the way out and Try Again.
/// The words are the model's (`SaveThatStopped`, `RollOverLastStep.Stop`).
///
/// Made at the moment of the stop: two stops with the same words are two
/// alerts, told apart by `id`.
struct StoppedChange: Identifiable, Equatable {

    // MARK: - Stored properties

    let id: UUID = UUID()
    let title: String
    let paragraphs: [String]

    /// Cancel, or Done after Roll Over. It closes the sheet as well.
    let leaveButton: String
    let tryAgainButton: String

    // MARK: - Initializer

    /// A change of several pages, or another change still being made.
    init(_ stopped: SaveThatStopped) {
        title = stopped.title
        paragraphs = stopped.paragraphsUnderTheTitle
        leaveButton = SaveThatStopped.Wording.cancelButton
        tryAgainButton = SaveThatStopped.Wording.tryAgainButton
    }

    /// Roll Over, at the record or the page that stopped it.
    init(rollOver stop: RollOverLastStep.Stop, course: String, section: Int, noun: ClassNoun) {
        title = AssistWording.rollOverStoppedTitle(course: course, section: String(section))
        paragraphs = stop.paragraphs(noun: noun)
        leaveButton = AssistWording.rollOverDoneButton
        tryAgainButton = AssistWording.rollOverTryAgainButton
    }

    /// Words given as they are, with Cancel and Try Again.
    private init(title: String, paragraphs: [String]) {
        self.title = title
        self.paragraphs = paragraphs
        leaveButton = SaveThatStopped.Wording.cancelButton
        tryAgainButton = SaveThatStopped.Wording.tryAgainButton
    }

    // MARK: - Functions

    /// A course's word for a unit, not renamed because a place could not be
    /// written to (ruling 211.25E).
    static func unitWordNotRenamed() -> StoppedChange {
        return StoppedChange(
            title: UnitWordRenameWording.notRenamedTitle, paragraphs: [UnitWordRenameWording.notRenamedWhatToDo]
        )
    }
}

/// The alert itself: one for the Section menu's sheets, Roll Over, the links
/// checklist, Get Ready for the Start of the Year and Rename of the unit word.
struct StoppedChangeAlert: ViewModifier {

    // MARK: - Types

    enum Answer {
        case leave
        case tryAgain
    }

    // MARK: - Stored properties

    /// The last stop, or nil when nothing stopped.
    let stopped: StoppedChange?
    let leave: () -> Void
    let tryAgain: () -> Void

    /// The stop the alert says. Kept while the alert closes, when `stopped`
    /// may be gone already, so its words do not vanish under the teacher.
    @State private var said: StoppedChange?
    @State private var isUp: Bool = false

    /// The button pressed, until it is acted on.
    @State private var answer: Answer?

    // MARK: - Body

    func body(content: Content) -> some View {
        content
            .alert(said?.title ?? "", isPresented: $isUp) {
                Button(said?.leaveButton ?? "", role: .cancel) {
                    answer = .leave
                }
                .keyboardShortcut(.cancelAction)
                Button(said?.tryAgainButton ?? "") {
                    answer = .tryAgain
                }
                .keyboardShortcut(.defaultAction)
            } message: {
                Text((said?.paragraphs ?? []).joined(separator: "\n\n"))
            }
            .alertLook(.changeNotSaved, .anotherChangeIsStillBeingMade, .sectionNotRolledOver, .unitWordNotRenamed)
            .onChange(of: stopped, initial: true) {
                if let stopped {
                    said = stopped
                    answer = nil
                    isUp = true
                }
            }
            .onChange(of: isUp) {
                actOnTheAnswer()
            }
            .onChange(of: answer) {
                actOnTheAnswer()
            }
    }

    // MARK: - Functions

    /// Does what the button pressed says, once the alert has gone. SwiftUI
    /// lets the alert go on ANY button, so its going is never read as an
    /// answer: Try Again pressed is not Cancel. Acting only then also leaves
    /// the way free for the next stop's alert, however soon it comes.
    private func actOnTheAnswer() {
        guard !isUp, let given = answer else {
            return
        }
        answer = nil
        switch given {
        case .leave:
            leave()
        case .tryAgain:
            tryAgain()
        }
    }
}

extension View {

    // MARK: - Functions

    /// Says `stopped`, when there is one, in the system's alert over this
    /// sheet, which stays as it was behind it. `leave` closes the sheet.
    func stoppedChangeAlert(
        _ stopped: StoppedChange?, leave: @escaping () -> Void, tryAgain: @escaping () -> Void
    ) -> some View {
        return modifier(StoppedChangeAlert(stopped: stopped, leave: leave, tryAgain: tryAgain))
    }
}
