import SwiftUI

/// The round Help button of a sheet (#886): the first thing in the sheet's
/// row of buttons, so it is at the lower left, level with them. It opens the
/// Help page about that sheet.
///
/// HIG, Buttons ▸ Help buttons: "Dialog with dismissal buttons (like OK and
/// Cancel): Lower corner, opposite to the dismissal buttons and vertically
/// aligned with them"; "Use the system-provided help button to display your
/// help documentation"; "Include no more than one help button per window."
/// VoiceOver's name for it is the system's own.
struct DialogHelpButton: View {

    // MARK: - Stored properties

    let page: DialogHelpPage

    /// Nil in the app, where the page opens in Help.
    @Environment(\.helpPagesAskedFor) private var pagesAskedFor

    static let identifier: String = "dialogHelpButton"

    // MARK: - Computed properties

    var body: some View {
        HelpLink {
            open()
        }
        .accessibilityIdentifier(DialogHelpButton.identifier)
    }

    // MARK: - Initializer

    init(_ page: DialogHelpPage) {
        self.page = page
    }

    // MARK: - Functions

    func open() {
        if let pagesAskedFor {
            pagesAskedFor.ids.append(page.rawValue)
            return
        }
        PlantoirHelpPage.open(anchor: page.rawValue)
    }
}

/// The pages Help buttons were pressed for, for a test, which puts one in the
/// environment so that nothing opens.
final class HelpPagesAskedFor {

    // MARK: - Stored properties

    var ids: [String] = []
}

extension EnvironmentValues {

    // MARK: - Stored properties

    @Entry var helpPagesAskedFor: HelpPagesAskedFor? = nil
}
