import SwiftUI

/// The box for a section's custom domain, with the sentence under it while
/// what was typed cannot be an address (#1154; Round 43 ruling 154, 3).
///
/// What cannot be an address stays in the box, marked, when the box is left.
/// The settings then have the last good one again
/// (`CourseConfiguration.putRightAtTheEndOfAnEdit`), so what was typed is
/// kept here, and goes with the box when the page closes.
/// `contracts/shared-rules.json` → `savingSettings.customDomainAtTheEndOfAnEdit`.
struct CustomDomainField: View {

    // MARK: - Stored properties

    let label: String

    @Binding var domain: String

    /// The course's settings file: what was typed for one course is never
    /// shown for another.
    let settingsFile: URL?

    let identifier: String

    /// What the box holds since it was changed, nil while it shows the
    /// setting.
    @State var typed: String? = nil

    /// The setting before the box was changed.
    @State var domainBefore: String = ""

    @State var isMarked: Bool = false

    @FocusState var hasTheKeyboard: Bool

    // MARK: - Computed properties

    var problem: String? {
        return isMarked ? CourseSettingsWording.customDomainNotPossible : nil
    }

    // MARK: - Body

    var body: some View {
        TextField(
            label,
            text: Binding(
                get: { return typed ?? domain },
                set: { (text: String) in take(text) }
            )
        )
        .borderedTextField()
        .refusedEntry(problem)
        .autocorrectionDisabled()
        .accessibilityIdentifier(identifier)
        .writtenWhenTheEditEnds("custom_domains")
        .focused($hasTheKeyboard)
        .onSubmit {
            theEditEnded()
        }
        .onChange(of: hasTheKeyboard) { (hadIt: Bool, hasItNow: Bool) in
            if hadIt && !hasItNow {
                theEditEnded()
            }
        }
        .onChange(of: settingsFile) {
            typed = nil
            isMarked = false
        }
        if let problem {
            RefusedEntry.sentence(problem)
                .font(.caption)
                .fixedSize(horizontal: false, vertical: true)
                .accessibilityIdentifier(identifier + "-problem")
        }
    }

    // MARK: - Functions

    func take(_ text: String) {
        // A box says its text again as it takes and loses the keyboard.
        if text == typed ?? domain {
            return
        }
        if typed == nil {
            domainBefore = domain
        }
        typed = text
        isMarked = CourseConfiguration.customDomainIsMarked(typed: text, editHasEnded: isMarked)
        domain = text
    }

    func theEditEnded() {
        guard let typed else {
            return
        }
        let isUnchanged: Bool = CourseConfiguration.normalizedCustomDomain(typed) == domainBefore
        if !isUnchanged && CourseConfiguration.customDomainIsMarked(typed: typed, editHasEnded: true) {
            isMarked = true
        } else {
            self.typed = nil
            isMarked = false
        }
    }
}
