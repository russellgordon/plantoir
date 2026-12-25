import Foundation

/// The trail's lines about tips (#851), as `contracts/shared-rules.json` →
/// `activityTrail.mustRecord` gives them. A tip is named by its title.
nonisolated enum TipsTrail {

    // MARK: - Stored properties

    /// `tips turned off or on`. Only the "off" half: whether the switch can
    /// turn tips on is not ruled (`tips.settingsSwitch.owed`).
    static let turnedOffLine: String = "Settings ▸ tips turned off"

    /// `tips shown again`.
    static let shownAgainLine: String = "Help ▸ Show Tips Again — tips are on, and none counts as seen"

    // MARK: - Functions

    /// `tip shown`: one title, or two when the tip about turning tips off
    /// comes with the first.
    static func shownLine(_ tips: [PlantoirTip]) -> String {
        var titles: [String] = []
        for tip in tips {
            titles.append("“\(tip.title)”")
        }
        return "showed the tip " + titles.joined(separator: " and ")
    }

    /// `tip closed`, naming the tip's own button when that was pressed.
    static func closedLine(_ tip: PlantoirTip, withItsButton: Bool) -> String {
        var line: String = "closed the tip “\(tip.title)”"
        if withItsButton, let button = tip.button {
            line += ", with \(button.title)"
        }
        return line
    }
}
