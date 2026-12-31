import SwiftUI

/// The step before anything starts, when no last name is saved and the share
/// will make the year's project (#1019, unitPlanning.share.lastNameStep).
struct PlanShareLastNameStep: View {

    // MARK: - Stored properties

    let planRunner: PlanShareRunner

    @FocusState private var theBoxHasTheKeys: Bool

    // MARK: - Body

    var body: some View {
        @Bindable var planRunner = planRunner
        VStack(alignment: .leading, spacing: 16) {
            PlanShareStepHeading(
                question: PlanShareAnswersWording.lastNameHeading,
                explanation: PlanShareAnswersWording.lastNameExplanation,
                identifier: "planShareLastName"
            )
            VStack(alignment: .leading, spacing: 4) {
                Text(PlanShareAnswersWording.lastNameLabel)
                    .font(.callout)
                TextField(PlanShareAnswersWording.lastNameLabel, text: $planRunner.typedLastName)
                    .borderedTextField()
                    .labelsHidden()
                    .accessibilityLabel(Text(PlanShareAnswersWording.lastNameLabel))
                    .accessibilityIdentifier("planShareLastNameField")
                    .focused($theBoxHasTheKeys)
                    .onSubmit {
                        planRunner.goOnFromTheLastName()
                    }
                PlanShareAnswerNote(note: PlanShareAnswersWording.lastNameNote)
            }
            .frame(maxWidth: 460, alignment: .leading)
            Spacer(minLength: 0)
            HStack {
                DialogHelpButton(.sharePlan)
                Button(PlanShareAnswersWording.cancelButton, role: .cancel) {
                    planRunner.cancelAtTheLastName()
                }
                .keyboardShortcut(.cancelAction)
                .accessibilityIdentifier("planShareLastNameCancel")
                Spacer()
                Button(PlanShareAnswersWording.continueButton) {
                    planRunner.goOnFromTheLastName()
                }
                .defaultButton(isEnabled: planRunner.theLastNameCanBeUsed)
                .accessibilityIdentifier("planShareLastNameContinue")
            }
        }
        .onAppear {
            theBoxHasTheKeys = true
        }
    }
}

/// The step that asks for the plans' username and password together (#1019,
/// unitPlanning.share.usernameAndPassword). Text fields,
/// https://developer.apple.com/design/human-interface-guidelines/text-fields:
/// "when creating a user name or password, validation needs to happen before
/// people switch to another field."
struct PlanShareUsernameAndPasswordStep: View {

    // MARK: - Types

    enum Box: Hashable {
        case username
        case password
    }

    // MARK: - Stored properties

    let planRunner: PlanShareRunner

    @FocusState private var boxWithTheKeys: Box?

    // MARK: - Computed properties

    /// What is wrong with the password as it is typed, a paragraph each.
    var passwordProblem: [String] {
        guard let problem = PlanPasswordCheck.problem(in: planRunner.typedPassword) else {
            return []
        }
        return PlanPasswordCheck.words(for: problem)
    }

    /// The same, for the box's mark.
    var refusedPassword: String? {
        return passwordProblem.isEmpty ? nil : passwordProblem.joined(separator: " ")
    }

    // MARK: - Body

    var body: some View {
        @Bindable var planRunner = planRunner
        VStack(alignment: .leading, spacing: 16) {
            PlanShareStepHeading(
                question: PlanShareAnswersWording.heading,
                explanation: PlanShareAnswersWording.explanation,
                identifier: "planShareCredential"
            )
            VStack(alignment: .leading, spacing: 4) {
                Text(PlanShareAnswersWording.usernameLabel)
                    .font(.callout)
                TextField(PlanShareAnswersWording.usernameLabel, text: $planRunner.typedUsername)
                    .borderedTextField()
                    .labelsHidden()
                    .accessibilityLabel(Text(PlanShareAnswersWording.usernameLabel))
                    .accessibilityIdentifier("planShareUsernameField")
                    .disabled(planRunner.asksForThePasswordAlone)
                    .focused($boxWithTheKeys, equals: .username)
                    .onSubmit {
                        planRunner.sendTheUsernameAndPassword()
                    }
                PlanShareAnswerNote(note: PlanShareAnswersWording.usernameNote)
            }
            .frame(maxWidth: 460, alignment: .leading)
            VStack(alignment: .leading, spacing: 4) {
                Text(PlanShareAnswersWording.passwordLabel)
                    .font(.callout)
                SecureField(PlanShareAnswersWording.passwordLabel, text: $planRunner.typedPassword)
                    .borderedTextField()
                    .refusedEntry(refusedPassword)
                    .labelsHidden()
                    .accessibilityLabel(Text(PlanShareAnswersWording.passwordLabel))
                    .accessibilityIdentifier("planSharePasswordField")
                    .focused($boxWithTheKeys, equals: .password)
                    .onSubmit {
                        planRunner.sendTheUsernameAndPassword()
                    }
                if passwordProblem.isEmpty {
                    PlanShareAnswerNote(note: PlanShareAnswersWording.passwordNote)
                } else {
                    ForEach(passwordProblem, id: \.self) { (paragraph: String) in
                        RefusedEntry.sentence(paragraph)
                            .font(.callout)
                            .fixedSize(horizontal: false, vertical: true)
                    }
                }
            }
            .frame(maxWidth: 460, alignment: .leading)
            Spacer(minLength: 0)
            HStack {
                DialogHelpButton(.sharePlan)
                Button(PlanShareAnswersWording.cancelButton, role: .cancel) {
                    planRunner.cancelAtAQuestion()
                }
                .keyboardShortcut(.cancelAction)
                .accessibilityIdentifier("planShareCredentialCancel")
                Spacer()
                Button(PlanShareAnswersWording.continueButton) {
                    planRunner.sendTheUsernameAndPassword()
                }
                .defaultButton(isEnabled: planRunner.theUsernameAndPasswordCanBeUsed)
                .accessibilityIdentifier("planShareCredentialContinue")
            }
        }
        .onAppear {
            boxWithTheKeys = planRunner.asksForThePasswordAlone ? .password : .username
        }
    }
}

/// The quiet line under a box of these steps.
struct PlanShareAnswerNote: View {

    // MARK: - Stored properties

    let note: String

    // MARK: - Body

    var body: some View {
        Text(note)
            .font(.callout)
            .foregroundStyle(.secondary)
            .fixedSize(horizontal: false, vertical: true)
    }
}
