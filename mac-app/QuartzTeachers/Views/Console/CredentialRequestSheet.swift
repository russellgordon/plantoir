import SwiftUI

/// Asks for a publishing credential the way a person would explain it:
/// what it is for, where to get it, and a field to paste it into.
///
/// It replaces a one-line alert that said "Paste Netlify token:" and
/// nothing else. The page that makes the token is offered as a LINK the
/// teacher clicks when they are ready — the launchers used to open it
/// themselves, and a browser tab appearing unasked reads as a fault.
struct CredentialRequestSheet: View {

    // MARK: - Stored properties

    let request: CredentialRequest

    /// What the field starts with. Empty for a secret — a token is never
    /// shown back — but the Account ID field is opened from a form that may
    /// already hold one, and clearing it on the way in would look like the
    /// dialog had thrown it away.
    var initialAnswer: String = ""

    /// What the button that accepts the answer says. "Continue" while a
    /// publish is waiting on it; something calmer when a teacher opened
    /// these instructions themselves and nothing is paused.
    var confirmTitle: String = "Continue"

    /// What the button that backs out says: "Stop Deploying" where that is
    /// what it does (ruling 316).
    var cancelTitle: String = "Cancel"

    /// The title, when it is not the request's own: Settings ▸ Deploying's
    /// Change Token… says "Change the Netlify Token" rather than "Connect to
    /// Netlify" (#696).
    var title: String? = nil

    /// What is wrong with the last answer, said under the field: Settings'
    /// Change Token… keeps the sheet open with the reason when a new token
    /// was not saved (#696). Nil during a deploy, which says it in the
    /// console instead.
    var problem: String? = nil

    /// Whether `problem` is about what was typed, so the box is marked, and
    /// not that the service could not be asked or the answer not saved.
    var problemIsTheAnswer: Bool = false

    /// True while the answer is being checked: the buttons wait and
    /// `busyMessage` says what is happening (#696).
    var isBusy: Bool = false
    var busyMessage: String = ""

    /// Whether what was typed stays in the box once it is sent: Settings
    /// ends a token that could not be checked with "choose Save again".
    var keepsTheAnswer: Bool = false

    /// The Help page the Help button opens, when it is not the request's own
    /// (`DialogHelpPage.forCredential`): Settings' Change Token… opens the
    /// page about changing one (#696).
    var helpPage: DialogHelpPage? = nil

    /// What to do with the finished answer, and with a change of mind.
    let onSend: (String) -> Void
    let onCancel: () -> Void

    @State var answer: String = ""

    // MARK: - Computed properties

    /// The page the Help button opens; nil, and no button, for a request
    /// Help has no page about.
    var pageOfHelp: DialogHelpPage? {
        return helpPage ?? DialogHelpPage.forCredential(named: request.name)
    }

    /// Why what was typed is refused, for the box's mark.
    var refusedAnswer: String? {
        return problemIsTheAnswer && !isBusy ? problem : nil
    }

    /// Whitespace either side of a pasted code is invisible and breaks the
    /// sign-in, so it never reaches the launcher.
    var tidiedAnswer: String {
        return CredentialRequestSheet.answerToSend(answer, for: request)
    }

    /// What is sent for an answer. A unit plan's password is sent exactly as
    /// typed, spaces at either end included, as the command line keeps it
    /// (#709); everything else is a code whose surrounding spaces are noise.
    static func answerToSend(_ typed: String, for request: CredentialRequest) -> String {
        if request.name == CredentialRequest.unitPlanPassword.name {
            return typed
        }
        return typed.trimmingCharacters(in: .whitespacesAndNewlines)
    }

    var canSend: Bool {
        return !isBusy && CredentialRequestSheet.canSend(answer, for: request)
    }

    /// Whether an answer may go. An empty one never does, and a unit plan's
    /// password goes only when it can be used.
    static func canSend(_ typed: String, for request: CredentialRequest) -> Bool {
        if request.name == CredentialRequest.unitPlanPassword.name {
            return PlanPasswordCheck.canBeUsed(typed)
        }
        return !answerToSend(typed, for: request).isEmpty
    }

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            CredentialRequestForm(
                request: request,
                answer: $answer,
                refusedAnswer: refusedAnswer,
                onSubmit: {
                    sendAnswer()
                }
            )

            if isBusy {
                HStack(spacing: 8) {
                    ProgressView()
                        .controlSize(.small)
                    Text(busyMessage)
                        .font(.callout)
                        .foregroundStyle(.secondary)
                }
                .accessibilityIdentifier("credentialBusy")
            } else if let problem {
                (problemIsTheAnswer ? RefusedEntry.sentence(problem) : StatusColour.blocking.sentence(problem))
                    .font(.callout)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("credentialProblem")
            }

            HStack {
                if let pageOfHelp {
                    DialogHelpButton(pageOfHelp)
                }
                Spacer()
                // Waits while the answer is being checked (#696, review W2):
                // Settings' check may already have saved the token by the
                // time Cancel is pressed, and closing the sheet then would
                // hide a save that landed.
                Button(cancelTitle, role: .cancel) {
                    onCancel()
                }
                .keyboardShortcut(.cancelAction)
                .disabled(isBusy)
                Button(confirmTitle) {
                    sendAnswer()
                }
                .defaultButton(isEnabled: canSend)
                .accessibilityIdentifier("credentialSendButton")
            }
        }
        .padding([.horizontal, .bottom], 20)
        .sheetTitle(title ?? request.title, explanation: {
            Text(request.explanation)
                .fixedSize(horizontal: false, vertical: true)
                .foregroundStyle(.secondary)
        })
        .frame(width: 460)
        // A CONTAINER element with its own identifier (#353). Without
        // `.contain` SwiftUI applies an identifier on a stack to every element
        // inside it, so `credentialField` and `credentialSendButton` were
        // read off the real tree as "credentialSheet" and could not be found.
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("credentialSheet")
        .interactiveDismissDisabled(isBusy)
        .onAppear {
            answer = initialAnswer
        }
    }

    // MARK: - Functions

    func sendAnswer() {
        if !canSend {
            return
        }
        onSend(tidiedAnswer)
        if !keepsTheAnswer {
            answer = ""
        }
    }
}

/// What a credential's question holds, wherever it is asked: the steps to get
/// one, the page that makes it, and the box. `CredentialRequestSheet` puts its
/// title and buttons round it, and so does a step of the share's sheet
/// (`PlanShareCredentialStep`, #992).
struct CredentialRequestForm: View {

    // MARK: - Stored properties

    let request: CredentialRequest

    @Binding var answer: String

    /// Why the last answer was refused, for the box's mark; nil for none.
    let refusedAnswer: String?

    /// Whether the box takes the keys as the form appears. A sheet gives them
    /// to its first box by itself; a step inside one has to ask.
    var takesTheKeys: Bool = false

    /// Return in the box.
    let onSubmit: () -> Void

    @FocusState var theBoxHasTheKeys: Bool

    // MARK: - Computed properties

    /// What is wrong with a unit plan's password as it is typed (#922).
    /// Every other answer is judged by the launcher or the host.
    var typedProblem: PlanPasswordCheck.Problem? {
        if request.name != CredentialRequest.unitPlanPassword.name {
            return nil
        }
        return PlanPasswordCheck.problem(in: answer)
    }

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            if !request.steps.isEmpty {
                NumberedSteps(steps: request.steps)
            }

            if let linkAddress = request.linkAddress, !request.linkTitle.isEmpty {
                Link(destination: linkAddress) {
                    Label(request.linkTitle, systemImage: "safari")
                }
                .accessibilityIdentifier("credentialLink")
            }

            VStack(alignment: .leading, spacing: 4) {
                Text(request.fieldLabel)
                    .font(.callout)
                // The label above the field says what it is; the field's
                // own placeholder says what to do, rather than repeating
                // the label back.
                if request.isSecret {
                    SecureField(request.fieldPlaceholder, text: $answer)
                        .borderedTextField()
                        .refusedEntry(refusedAnswer)
                        .labelsHidden()
                        // Named by the label printed above it (#1012).
                        .accessibilityLabel(Text(request.fieldLabel))
                        .accessibilityIdentifier("credentialField")
                        .overlay {
                            // Marked at once when it cannot be used (#922);
                            // the words below say why, so the colour is
                            // never the only sign.
                            if typedProblem != nil {
                                RoundedRectangle(cornerRadius: 5)
                                    .strokeBorder(StatusColour.blocking.color, lineWidth: 2)
                                    .allowsHitTesting(false)
                                    .accessibilityHidden(true)
                            }
                        }
                        .focused($theBoxHasTheKeys)
                        .onSubmit {
                            onSubmit()
                        }
                    if let typedProblem {
                        VStack(alignment: .leading, spacing: 4) {
                            ForEach(PlanPasswordCheck.words(for: typedProblem), id: \.self) { (paragraph: String) in
                                Text(paragraph)
                                    .fixedSize(horizontal: false, vertical: true)
                            }
                        }
                        .font(.callout)
                        .foregroundStyle(StatusColour.blocking.style)
                        .accessibilityElement(children: .contain)
                        .accessibilityIdentifier("credentialTypedProblem")
                    }
                } else {
                    TextField(request.fieldPlaceholder, text: $answer)
                        .borderedTextField()
                        .refusedEntry(refusedAnswer)
                        .labelsHidden()
                        // Named by the label printed above it (#1012).
                        .accessibilityLabel(Text(request.fieldLabel))
                        .accessibilityIdentifier("credentialField")
                        .focused($theBoxHasTheKeys)
                        .onSubmit {
                            onSubmit()
                        }
                }
            }
        }
        .onAppear {
            if takesTheKeys {
                theBoxHasTheKeys = true
            }
        }
    }
}

/// Numbered lines between a sheet's explanation and its box: what to do, or
/// what to try, in order.
struct NumberedSteps: View {

    // MARK: - Stored properties

    let steps: [String]

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            ForEach(Array(steps.enumerated()), id: \.offset) { pair in
                HStack(alignment: .firstTextBaseline, spacing: 8) {
                    Text("\(pair.offset + 1).")
                        .monospacedDigit()
                        .foregroundStyle(.secondary)
                    Text(pair.element)
                        .fixedSize(horizontal: false, vertical: true)
                }
            }
        }
    }
}
