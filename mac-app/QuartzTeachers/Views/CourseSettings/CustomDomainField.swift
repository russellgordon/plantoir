import SwiftUI

/// What the box for a section's custom domain holds while that is not the
/// setting, and whether it is marked (#1154, ruling 209.4;
/// `contracts/shared-rules.json` →
/// `savingSettings.customDomainAtTheEndOfAnEdit`).
struct CustomDomainEntry {

    // MARK: - Stored properties

    /// What the box holds since it was changed, nil while it shows the
    /// setting.
    private var typed: String?

    /// The setting before the box was changed.
    private var settingBefore: String = ""

    /// Whether what was typed is refused.
    private var isRefused: Bool = false

    // MARK: - Functions

    func shown(setting: String) -> String {
        return typed ?? setting
    }

    /// For what was typed or, while nothing is, for the setting itself: one
    /// that was already wrong is marked before anything is typed.
    func isMarked(setting: String) -> Bool {
        if typed == nil {
            return CourseConfiguration.customDomainIsMarked(typed: setting, editHasEnded: true)
        }
        return isRefused
    }

    /// The teacher typed. Told before the setting takes it.
    mutating func take(_ text: String, setting: String) {
        let wasMarked: Bool = isMarked(setting: setting)
        if typed == nil {
            settingBefore = setting
        }
        typed = text
        isRefused = CourseConfiguration.customDomainIsMarked(typed: text, editHasEnded: wasMarked)
    }

    /// The setting was emptied under what was typed, as when the teacher goes
    /// to another app: what it held before is no longer what is left as found.
    mutating func settingChanged(to setting: String) {
        if typed != nil && setting.isEmpty {
            settingBefore = ""
        }
    }

    /// Return, or the box left. A value left as it was found has not been
    /// changed: the box shows the setting again.
    mutating func editEnded() {
        guard let typed else {
            return
        }
        isRefused = CourseConfiguration.customDomainIsMarked(typed: typed, editHasEnded: true)
        if !isRefused || CourseConfiguration.normalizedCustomDomain(typed) == settingBefore {
            self = CustomDomainEntry()
        } else if !CourseConfiguration.canBeAnAddress(settingBefore) {
            // Not what the setting goes back to: it is emptied.
            settingBefore = ""
        }
    }
}

/// The box for a section's custom domain, with the sentence under it while
/// what was typed cannot be an address (#1154; Round 43 ruling 154, 3).
///
/// What cannot be an address stays in the box, marked, when the box is left.
/// The settings then have the last good one again
/// (`CourseConfiguration.putRightAtTheEndOfAnEdit`), so what was typed is
/// kept here, and goes with the box when the page or Advanced closes.
/// `contracts/shared-rules.json` → `savingSettings.customDomainAtTheEndOfAnEdit`.
struct CustomDomainField: View {

    // MARK: - Stored properties

    let label: String

    @Binding var domain: String

    /// The course's settings file: what was typed for one course is never
    /// shown for another.
    let settingsFile: URL?

    let identifier: String

    @State var entry: CustomDomainEntry = CustomDomainEntry()

    @FocusState var hasTheKeyboard: Bool

    // MARK: - Computed properties

    var problem: String? {
        return entry.isMarked(setting: domain) ? CourseSettingsWording.customDomainNotPossible : nil
    }

    // MARK: - Body

    var body: some View {
        TextField(
            label,
            text: Binding(
                get: { return entry.shown(setting: domain) },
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
            entry.editEnded()
        }
        .onChange(of: hasTheKeyboard) { (hadIt: Bool, hasItNow: Bool) in
            if hadIt && !hasItNow {
                entry.editEnded()
            }
        }
        .onChange(of: domain) { (_: String, setting: String) in
            entry.settingChanged(to: setting)
        }
        .onChange(of: settingsFile) {
            entry = CustomDomainEntry()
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
        if text == entry.shown(setting: domain) {
            return
        }
        entry.take(text, setting: domain)
        domain = text
    }
}
