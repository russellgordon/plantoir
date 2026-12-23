import SwiftUI

/// Classes ▸ Roll Over…'s second step (#957): what happens to one custom
/// domain. The words name only the service that holds it.
struct RollOverDomainStep: View {

    // MARK: - Stored properties

    @Binding var question: RollOverCustomDomain.Question

    /// Whether the box has been left with what is in it now.
    @State private var boxWasLeft: Bool = false

    @FocusState private var boxHasTheKeyboard: Bool

    // MARK: - Body

    var body: some View {
        Text(AssistWording.rollOverDomainExplanation(service: question.service))
            .fixedSize(horizontal: false, vertical: true)
            .accessibilityIdentifier("rollOverDomainExplanation")
        Picker("", selection: $question.choice) {
            ForEach(RollOverCustomDomain.Choice.allCases, id: \.self) { (choice: RollOverCustomDomain.Choice) in
                RollOverDomainStep.choice(
                    RollOverCustomDomain.Question.title(of: choice), line: question.line(under: choice)
                )
                .tag(choice)
            }
        }
        .pickerStyle(.radioGroup)
        .labelsHidden()
        .accessibilityLabel(Text(AssistWording.rollOverDomainTitle(domain: question.domain)))
        .accessibilityIdentifier("rollOverDomainChoice")
        if question.choice == .change {
            VStack(alignment: .leading, spacing: 4) {
                Text(AssistWording.rollOverDomainLabel)
                TextField(AssistWording.rollOverDomainLabel, text: $question.typed, prompt: Text(verbatim: ""))
                    .labelsHidden()
                    .borderedTextField()
                    .autocorrectionDisabled()
                    .focused($boxHasTheKeyboard)
                    .accessibilityLabel(Text(AssistWording.rollOverDomainLabel))
                    .accessibilityIdentifier("rollOverDomainField")
                if question.isMarked(boxWasLeft: boxWasLeft) {
                    StatusColour.blocking.sentence(AssistWording.rollOverDomainNotPossible)
                        .fixedSize(horizontal: false, vertical: true)
                        .accessibilityIdentifier("rollOverDomainNotPossible")
                }
            }
            .padding(.leading, 20)
            .onAppear {
                boxHasTheKeyboard = true
            }
            .onChange(of: boxHasTheKeyboard) { _, hasIt in
                if !hasIt {
                    boxWasLeft = true
                }
            }
            .onChange(of: question.typed) {
                boxWasLeft = false
            }
        }
    }

    // MARK: - Functions

    /// A choice with its grey line under it, as one label of the radio group.
    static func choice(_ title: String, line: String) -> Text {
        return Text("\(Text(verbatim: title))\n\(Text(verbatim: line).font(.subheadline).foregroundStyle(.secondary))")
    }
}
