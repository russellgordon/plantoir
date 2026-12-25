import Foundation

/// One of Plantoir's tips (#851): `contracts/shared-rules.json` → `tips.tips`,
/// in the contract's order. When more than one could show, the first here does.
///
/// Named `PlantoirTip` because TipKit, which will only draw these, already has
/// a `Tip` and a `Tips`.
nonisolated enum PlantoirTip: String, CaseIterable, Sendable {

    case newToPlantoir
    case planYourUnits
    case seeWhatYourCourseCovers
    case findAnswersInHelp
    case revisePagesWithAnAssistant
    case printAPageAsAHandout
    case seeTheWebsiteInYourFolder
    case tipsCanBeTurnedOff

    // MARK: - Types

    /// Who a tip is for.
    nonisolated enum Audience: String, Sendable {
        /// A teacher new to Plantoir.
        case new
        /// A teacher who used an earlier version.
        case earlier
        /// Opens where the first `earlier` tip was, when that one goes.
        case afterTheFirst
    }

    /// A tip's own button, for the tips that have one.
    nonisolated struct Button: Equatable, Sendable {

        // MARK: - Stored properties

        let title: String
        let opens: Destination
    }

    /// What a tip's own button opens.
    nonisolated enum Destination: Equatable, Sendable {
        /// A page of Plantoir's Help, by its anchor in `help/outline.json`.
        case helpPage(String)
        /// Settings, at the pane that holds the switch.
        case settings(SettingsPane)
    }

    // MARK: - Computed properties

    var audience: Audience {
        switch self {
        case .newToPlantoir:
            return .new
        case .planYourUnits, .seeWhatYourCourseCovers, .findAnswersInHelp,
             .revisePagesWithAnAssistant, .printAPageAsAHandout, .seeTheWebsiteInYourFolder:
            return .earlier
        case .tipsCanBeTurnedOff:
            return .afterTheFirst
        }
    }

    /// Whether its place is in the sidebar, which a teacher can hide.
    var isInTheSidebar: Bool {
        switch self {
        case .newToPlantoir, .findAnswersInHelp, .revisePagesWithAnAssistant:
            return true
        case .planYourUnits, .seeWhatYourCourseCovers, .printAPageAsAHandout, .seeTheWebsiteInYourFolder,
             .tipsCanBeTurnedOff:
            return false
        }
    }

    /// Whether it is drawn at the foot of the sidebar, pointing at nothing.
    var isAtTheFootOfTheSidebar: Bool {
        return self == .findAnswersInHelp || self == .revisePagesWithAnAssistant
    }

    /// What VoiceOver says when the tip comes: a full stop between the two,
    /// or it runs them together.
    var spoken: String {
        if title.hasSuffix("?") {
            return title + " " + text
        }
        return title + ". " + text
    }

    var title: String {
        switch self {
        case .newToPlantoir:
            return "New to Plantoir?"
        case .planYourUnits:
            return "Plan your units here"
        case .seeWhatYourCourseCovers:
            return "See what your course covers"
        case .findAnswersInHelp:
            return "Find answers in Help"
        case .revisePagesWithAnAssistant:
            return "Revise pages with an assistant"
        case .printAPageAsAHandout:
            return "Print a page as a handout"
        case .seeTheWebsiteInYourFolder:
            return "See the website in your folder"
        case .tipsCanBeTurnedOff:
            return "Tips can be turned off"
        }
    }

    var text: String {
        switch self {
        case .newToPlantoir:
            return "Start with the quick start in Help. It takes you from an empty folder to a class website."
        case .planYourUnits:
            return "Choose Planning to write a unit plan, then share your plans with colleagues."
        case .seeWhatYourCourseCovers:
            return "Choose Coverage to see which curriculum expectations your pages address."
        case .findAnswersInHelp:
            return "Choose Plantoir Help from the Help menu, then search for what you want to do."
        case .revisePagesWithAnAssistant:
            return "Choose Revise With from the Section menu, then an assistant. Set Up an Assistant… adds one."
        case .printAPageAsAHandout:
            return "Mark a page as printable in Obsidian, and it gets a Print button on the class website."
        case .seeTheWebsiteInYourFolder:
            return "Choose Open in Browser to use the website you deployed to a folder, just as students will."
        case .tipsCanBeTurnedOff:
            return "Use the switch in Settings."
        }
    }

    var button: Button? {
        switch self {
        case .newToPlantoir:
            return Button(title: "Open Quick Start", opens: .helpPage(PlantoirHelpPage.quickStart))
        case .printAPageAsAHandout:
            return Button(title: "Show How in Help", opens: .helpPage("printing"))
        case .tipsCanBeTurnedOff:
            return Button(title: "Open Settings…", opens: .settings(.general))
        case .planYourUnits, .seeWhatYourCourseCovers, .findAnswersInHelp,
             .revisePagesWithAnAssistant, .seeTheWebsiteInYourFolder:
            return nil
        }
    }
}
