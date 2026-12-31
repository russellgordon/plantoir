import SwiftUI

/// Asks for a section's Netlify address, the teacher's last name, or both,
/// before a deploy starts (#1019). Nothing has been stopped or built yet, so
/// its way out is Cancel.
struct WebsiteAddressAtDeploySheet: View {

    // MARK: - Stored properties

    @Bindable var question: WebsiteAddressQuestionAtDeploy

    /// Takes the sheet away.
    let close: () -> Void

    @FocusState private var lastNameHasTheKeyboard: Bool

    // MARK: - Computed properties

    var title: String {
        if question.entry.asksTheAddress {
            return WebsiteAddressWording.chooseTitle(section: question.entry.section)
        }
        return WebsiteAddressWording.lastNameOnlyTitle
    }

    var explanation: String {
        if question.entry.asksTheAddress {
            return WebsiteAddressWording.chooseExplanation(course: question.courseName, section: question.entry.section)
        }
        return WebsiteAddressWording.lastNameOnlyExplanation
    }

    private var lastName: Binding<String> {
        return Binding(
            get: {
                return question.entry.lastName
            },
            set: { (typed: String) in
                question.entry.typeTheLastName(typed)
            }
        )
    }

    private var address: Binding<String> {
        return Binding(
            get: {
                return question.entry.address
            },
            set: { (typed: String) in
                question.entry.typeTheAddress(typed)
            }
        )
    }

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            if question.entry.asksTheLastName {
                VStack(alignment: .leading, spacing: 4) {
                    Text(WebsiteAddressWording.lastNameLabel)
                        .font(.callout)
                    TextField(WebsiteAddressWording.lastNameLabel, text: lastName)
                        .borderedTextField()
                        .labelsHidden()
                        .accessibilityLabel(Text(WebsiteAddressWording.lastNameLabel))
                        .accessibilityIdentifier("websiteAddressLastNameField")
                        .focused($lastNameHasTheKeyboard)
                        .onSubmit {
                            deploy()
                        }
                    Text(WebsiteAddressWording.lastNameNote)
                        .font(.callout)
                        .foregroundStyle(.secondary)
                        .fixedSize(horizontal: false, vertical: true)
                }
            }

            if question.entry.asksTheAddress {
                WebsiteAddressField(address: address, onSubmit: {
                    deploy()
                })
            }

            HStack {
                DialogHelpButton(.siteAddress)
                Spacer()
                Button(WebsiteAddressWording.cancelButton, role: .cancel) {
                    close()
                }
                .keyboardShortcut(.cancelAction)
                .accessibilityIdentifier("websiteAddressCancelButton")
                Button(WebsiteAddressWording.deployButton) {
                    deploy()
                }
                .defaultButton(isEnabled: question.entry.canDeploy)
                .accessibilityIdentifier("websiteAddressDeployButton")
            }
        }
        .padding([.horizontal, .bottom], 20)
        .sheetTitle(title, explanation: {
            Text(explanation)
                .fixedSize(horizontal: false, vertical: true)
                .foregroundStyle(.secondary)
        })
        .frame(width: 460)
        .defaultFocus($lastNameHasTheKeyboard, true)
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("websiteAddressAtDeploySheet")
    }

    // MARK: - Functions

    func deploy() {
        if question.deploy() {
            close()
        }
    }
}
