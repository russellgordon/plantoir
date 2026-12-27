import Foundation

/// The words around tips (#851): `contracts/shared-rules.json` →
/// `tips.settingsSwitch` and `tips.helpMenu`. A tip's own are `PlantoirTip`'s.
nonisolated enum TipsWording {

    // MARK: - Stored properties

    /// The pane that holds the switch, first in Settings.
    static let paneTitle: String = "General"

    static let settingLabel: String = "Show tips"

    static let menuItem: String = "Show Tips Again"
}
