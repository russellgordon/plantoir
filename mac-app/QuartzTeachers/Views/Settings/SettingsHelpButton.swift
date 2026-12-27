import SwiftUI

/// The round Help button of one pane of Plantoir ▸ Settings, at the pane's
/// lower right (#886, rulings 274.2 and 271). It opens the Help page about
/// that pane (`SettingsPane.helpPage`), through the same `HelpLink` and
/// `PlantoirHelpPage` as a sheet's Help button (`CredentialRequestSheet`).
///
/// HIG, Buttons ▸ Help buttons: "Settings window or pane: Lower-left or
/// lower-right corner"; "Include no more than one help button per window."
/// Only one pane shows at a time, so there is only ever one.
struct SettingsHelpButton: View {

    // MARK: - Stored properties

    /// The page's id in `help/outline.json`.
    let page: String

    /// Opens a page: Help's in the app; a test hands in its own.
    let openPage: @MainActor (String) -> Void

    static let identifier: String = "settingsHelpButton"

    // MARK: - Computed properties

    var body: some View {
        HStack {
            Spacer()
            HelpLink {
                openPage(page)
            }
            .accessibilityIdentifier(SettingsHelpButton.identifier)
        }
        // The grouped form's own margin at the sides and the foot.
        .padding([.horizontal, .bottom], 20)
    }
}

extension View {

    // MARK: - Functions

    /// This view as the pane `pane` of Settings: its Help button under it,
    /// then the pane's own width and height. The button is outside the form,
    /// so it stays in sight while a tall pane scrolls, and Tab reaches it
    /// after the pane's own controls. A pane with no Help page has no button.
    func settingsPane(
        _ pane: SettingsPane,
        tallest: CGFloat,
        openPage: @escaping @MainActor (String) -> Void = PlantoirHelpPage.open(anchor:)
    ) -> some View {
        return VStack(spacing: 0) {
            self
            if let page = pane.helpPage {
                SettingsHelpButton(page: page, openPage: openPage)
            }
        }
        .settingsPaneFitsItsContent(width: pane.width, tallest: tallest)
    }
}
