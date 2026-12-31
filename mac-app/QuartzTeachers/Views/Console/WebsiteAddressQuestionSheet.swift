import SwiftUI

/// Asks for a Netlify address while a deploy waits for one (#1019): the
/// section's website was deleted at Netlify, or the address is somebody
/// else's. The script's own line says which, and what to fill in.
struct WebsiteAddressQuestionSheet: View {

    // MARK: - Stored properties

    /// What the deploy is waiting on. A sheet is made for each asking, so a
    /// second address that is taken too shows its own facts.
    let question: NamedQuestion

    /// The section being deployed, as the window that owns the deploy names
    /// it.
    let course: String
    let section: String

    let onUse: (String) -> Void
    let onStop: () -> Void

    @State var address: String

    // MARK: - Initializer

    init(
        question: NamedQuestion,
        course: String,
        section: String,
        onUse: @escaping (String) -> Void,
        onStop: @escaping () -> Void
    ) {
        self.question = question
        self.course = course
        self.section = section
        self.onUse = onUse
        self.onStop = onStop
        _address = State(initialValue: WebsiteAddress.held(typed: question.facts["suggested"] ?? ""))
    }

    // MARK: - Computed properties

    var isAboutATakenAddress: Bool {
        return question.name == NamedQuestion.siteNameConflict
    }

    var title: String {
        if isAboutATakenAddress {
            return WebsiteAddressWording.takenTitle
        }
        return WebsiteAddressWording.chooseNewTitle(section: section)
    }

    var explanation: String {
        if isAboutATakenAddress {
            return WebsiteAddressWording.takenExplanation(address: question.facts["taken"] ?? "")
        }
        return WebsiteAddressWording.chooseExplanation(course: course, section: section)
    }

    var steps: [String] {
        return isAboutATakenAddress ? WebsiteAddressWording.takenSteps : []
    }

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            if !steps.isEmpty {
                NumberedSteps(steps: steps)
            }

            WebsiteAddressField(address: $address, onSubmit: {
                useTheAddress()
            })

            HStack {
                DialogHelpButton(.siteAddress)
                Spacer()
                Button(WebsiteAddressWording.stopButton, role: .cancel) {
                    onStop()
                }
                .keyboardShortcut(.cancelAction)
                .accessibilityIdentifier("websiteAddressStopButton")
                Button(WebsiteAddressWording.useButton) {
                    useTheAddress()
                }
                .defaultButton(isEnabled: WebsiteAddressQuestionSheet.canUse(address))
                .accessibilityIdentifier("websiteAddressUseButton")
            }
        }
        .padding([.horizontal, .bottom], 20)
        .sheetTitle(title, explanation: {
            Text(explanation)
                .fixedSize(horizontal: false, vertical: true)
                .foregroundStyle(.secondary)
        })
        .frame(width: 460)
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("websiteAddressSheet")
    }

    // MARK: - Functions

    static func canUse(_ address: String) -> Bool {
        return WebsiteAddress.state(of: address) == .canBeUsed
    }

    func useTheAddress() {
        if !WebsiteAddressQuestionSheet.canUse(address) {
            return
        }
        onUse(address)
    }
}
