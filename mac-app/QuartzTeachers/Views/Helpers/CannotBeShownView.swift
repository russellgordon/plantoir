import SwiftUI

/// What fills a tab when a whole part of Plantoir cannot be shown: the unit
/// plans, or the coverage map. The red mark, the title, and what to do, alike
/// for each (#1229, ruling 288.5; `contracts/shared-rules.json` →
/// `problemMarks.kinds`). An empty tab where nothing is wrong keeps its own
/// picture and is not drawn here.
struct CannotBeShownView: View {

    // MARK: - Stored properties

    let title: String

    /// What happened and what to do, as the teacher reads it.
    let description: String

    // MARK: - Body

    var body: some View {
        ContentUnavailableView {
            Label {
                Text(title)
            } icon: {
                // The title says it, so VoiceOver is not given the mark.
                Image(systemName: StatusColour.blocking.filledSymbolName)
                    .foregroundStyle(StatusColour.blocking.style)
                    .accessibilityHidden(true)
            }
        } description: {
            Text(description)
        }
    }
}
