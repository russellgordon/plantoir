import SwiftUI

/// Classes ▸ Roll Over…'s second step (#957): what happens to one custom
/// domain. The words name only the service that holds it.
struct RollOverDomainStep: View {

    // MARK: - Stored properties

    @Binding var question: RollOverCustomDomain.Question

    /// Whether what is in the box is refused (#1154). Once marked, it stays
    /// so until it can be a domain, as Course Settings' box does.
    @State private var isMarked: Bool = false

    @FocusState private var boxHasTheKeyboard: Bool

    // MARK: - Computed properties

    var problem: String? {
        return isMarked ? AssistWording.rollOverDomainNotPossible : nil
    }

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
                    .refusedEntry(problem)
                    .autocorrectionDisabled()
                    .focused($boxHasTheKeyboard)
                    .accessibilityLabel(Text(AssistWording.rollOverDomainLabel))
                    .accessibilityIdentifier("rollOverDomainField")
                if let problem {
                    RefusedEntry.sentence(problem)
                        .font(.caption)
                        .fixedSize(horizontal: false, vertical: true)
                        .accessibilityIdentifier("rollOverDomainNotPossible")
                }
            }
            .padding(.leading, 20)
            .onAppear {
                boxHasTheKeyboard = true
                // What was typed before the step was left is still in the box.
                isMarked = question.isMarked(boxWasLeft: true)
            }
            .onChange(of: boxHasTheKeyboard) { _, hasIt in
                if !hasIt {
                    isMarked = question.isMarked(boxWasLeft: true)
                }
            }
            .onChange(of: question.typed) {
                isMarked = question.isMarked(boxWasLeft: isMarked)
            }
        }
    }

    // MARK: - Functions

    /// A choice with its grey line under it, as one label of the radio group.
    static func choice(_ title: String, line: String) -> Text {
        return Text("\(Text(verbatim: title))\n\(Text(verbatim: line).font(.subheadline).foregroundStyle(.secondary))")
    }
}
