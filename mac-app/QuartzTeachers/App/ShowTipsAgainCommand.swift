import SwiftUI

/// Help ▸ Show Tips Again (#851): last in the menu, after a line, and never
/// dimmed (`tips.helpMenu`).
struct ShowTipsAgainCommand: View {

    // MARK: - Body

    var body: some View {
        Divider()
        Button(TipsWording.menuItem) {
            TipsModel.shared.showTipsAgain()
        }
    }
}
