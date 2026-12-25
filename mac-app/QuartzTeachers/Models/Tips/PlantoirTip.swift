import Foundation

/// One of Plantoir's tips: `contracts/shared-rules.json` → `tips.tips` (#851),
/// then `tips.subjectTips.tips` (#1194), each in the contract's order. When
/// more than one could show, the first here does.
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
    case showAStatisticalPlot
    case addAGeoGebraSketch
    case writeChemicalFormulas
    case addAScienceSimulation
    case letStudentsRunAProgram
    case letStudentsChangeACircuit
    case showA3DModel
    case writeMusicStudentsCanHear
    case putAVideoOnAPage
    case drawATimeline
    case showDatesInFrench

    // MARK: - Types

    /// Who a tip is for.
    nonisolated enum Audience: String, Sendable {
        /// A teacher new to Plantoir.
        case new
        /// A teacher who used an earlier version.
        case earlier
        /// Opens where the first `earlier` tip was, when that one goes.
        case afterTheFirst
        /// Every teacher, new or not, of a course it suits.
        case subject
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
        case .showAStatisticalPlot, .addAGeoGebraSketch, .writeChemicalFormulas,
             .addAScienceSimulation, .letStudentsRunAProgram, .letStudentsChangeACircuit,
             .showA3DModel, .writeMusicStudentsCanHear, .putAVideoOnAPage, .drawATimeline,
             .showDatesInFrench:
            return .subject
        }
    }

    /// Whether its place is in the sidebar, which a teacher can hide.
    var isInTheSidebar: Bool {
        switch self {
        case .newToPlantoir, .findAnswersInHelp, .revisePagesWithAnAssistant:
            return true
        case .planYourUnits, .seeWhatYourCourseCovers, .printAPageAsAHandout, .seeTheWebsiteInYourFolder,
             .tipsCanBeTurnedOff,
             .showAStatisticalPlot, .addAGeoGebraSketch, .writeChemicalFormulas,
             .addAScienceSimulation, .letStudentsRunAProgram, .letStudentsChangeACircuit,
             .showA3DModel, .writeMusicStudentsCanHear, .putAVideoOnAPage, .drawATimeline,
             .showDatesInFrench:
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
        case .showAStatisticalPlot:
            return "Show a statistical plot"
        case .addAGeoGebraSketch:
            return "Add a GeoGebra sketch"
        case .writeChemicalFormulas:
            return "Write chemical formulas"
        case .addAScienceSimulation:
            return "Add a science simulation"
        case .letStudentsRunAProgram:
            return "Let students run a program"
        case .letStudentsChangeACircuit:
            return "Let students change a circuit"
        case .showA3DModel:
            return "Show a 3D model"
        case .writeMusicStudentsCanHear:
            return "Write music students can hear"
        case .putAVideoOnAPage:
            return "Put a video on a page"
        case .drawATimeline:
            return "Draw a timeline"
        case .showDatesInFrench:
            return "Show dates in French"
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
        case .showAStatisticalPlot:
            return "Type your data in a block in Obsidian, and the class website draws a histogram, a box plot or a dot plot."
        case .addAGeoGebraSketch:
            return "Name a sketch in a block in Obsidian, and students can move it on the class website."
        case .writeChemicalFormulas:
            return "Type $\\ce{H2O}$ in Obsidian, and students see H₂O."
        case .addAScienceSimulation:
            return "Name a PhET simulation in a block in Obsidian, and students can use it on the class website."
        case .letStudentsRunAProgram:
            return "In Obsidian, add one setting to the page and the word run to a Python or Swift program. Students can then run it on the class website."
        case .letStudentsChangeACircuit:
            return "Put a circuit in a block in Obsidian, and students can change it on the class website."
        case .showA3DModel:
            return "Add the model’s file to the course and name it on a page. On the class website, students can turn it around."
        case .writeMusicStudentsCanHear:
            return "Type a tune in a block in Obsidian. On the class website, students see the notes and can press Play."
        case .putAVideoOnAPage:
            return "In Obsidian, write a YouTube or Vimeo address the way you write a picture. Students see the video’s player."
        case .drawATimeline:
            return "Type dates and events in a block in Obsidian, and the class website draws the timeline."
        case .showDatesInFrench:
            return "Choose French for Language and region. It is used for dates and the words on your website’s own pages."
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
        case .showAStatisticalPlot:
            return Button(title: "Show How in Help", opens: .helpPage("statistical-plots"))
        case .addAGeoGebraSketch:
            return Button(title: "Show How in Help", opens: .helpPage("geogebra"))
        case .writeChemicalFormulas:
            return Button(title: "Show How in Help", opens: .helpPage("notation"))
        case .addAScienceSimulation:
            return Button(title: "Show How in Help", opens: .helpPage("phet"))
        case .letStudentsRunAProgram:
            return Button(title: "Show How in Help", opens: .helpPage("code"))
        case .letStudentsChangeACircuit:
            return Button(title: "Show How in Help", opens: .helpPage("circuits"))
        case .showA3DModel:
            return Button(title: "Show How in Help", opens: .helpPage("models-3d"))
        case .writeMusicStudentsCanHear:
            return Button(title: "Show How in Help", opens: .helpPage("music-notation"))
        case .putAVideoOnAPage:
            return Button(title: "Show How in Help", opens: .helpPage("videos"))
        case .drawATimeline:
            return Button(title: "Show How in Help", opens: .helpPage("diagrams-from-text"))
        case .showDatesInFrench:
            return Button(title: "Show How in Help", opens: .helpPage("course-settings"))
        case .planYourUnits, .seeWhatYourCourseCovers, .findAnswersInHelp,
             .revisePagesWithAnAssistant, .seeTheWebsiteInYourFolder:
            return nil
        }
    }

    /// The issue whose feature this tip is about and which is not finished,
    /// or nil. Until its feature and its Help page are both there, its place
    /// is never ready, so it never comes.
    var waitsFor: String? {
        switch self {
        case .showAStatisticalPlot:
            return "#1093"
        case .letStudentsChangeACircuit:
            return "#487"
        case .showA3DModel:
            return "#691"
        case .writeMusicStudentsCanHear:
            return "#679"
        default:
            return nil
        }
    }

    /// Every tip that waits for its feature.
    static var waitingForTheirFeature: Set<PlantoirTip> {
        var waiting: Set<PlantoirTip> = []
        for tip in allCases {
            if tip.waitsFor != nil {
                waiting.insert(tip)
            }
        }
        return waiting
    }
}
