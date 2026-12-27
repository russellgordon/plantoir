import SwiftUI

/// Plantoir ▸ Settings ▸ General (#851, ruling 233.1): whether tips are shown.
/// The switch is the only thing in it (`tips.settingsSwitch.paneRule`).
struct GeneralSettingsView: View {

    // MARK: - Stored properties

    var tips: TipsModel = TipsModel.shared

    // MARK: - Computed properties

    var body: some View {
        Form {
            Section {
                Toggle(TipsWording.settingLabel, isOn: GeneralSettingsView.isOn(tips))
                    .accessibilityIdentifier("showTipsToggle")
            }
        }
        .formStyle(.grouped)
        // `.contain` BEFORE the identifier (#353): without it SwiftUI puts
        // the container's identifier on every element inside it.
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("generalSettings")
    }

    // MARK: - Functions

    /// The switch's binding: the teacher's own change, so its trail line is
    /// written by it and never by an Undo.
    static func isOn(_ tips: TipsModel) -> Binding<Bool> {
        return Binding(
            get: { return tips.tipsAreOn },
            set: { (turnedOn: Bool) in
                tips.changeTheSwitch(to: turnedOn)
            }
        )
    }
}
