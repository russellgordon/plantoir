import SwiftUI
import TipKit

/// A tip as TipKit draws it (#851). TipKit decides nothing and keeps nothing:
/// `TipRules` says whether a tip comes and `TipsModel` what was seen, because
/// Apple's `Tips.resetDatastore()` "Must be called before" `Tips.configure()`
/// and Show Tips Again has to work while Plantoir is open.
struct DrawnTip: Tip {

    // MARK: - Stored properties

    /// New for each showing: TipKit never draws a closed tip again.
    let id: String
    let tip: PlantoirTip

    // MARK: - Computed properties

    var title: Text {
        return Text(tip.title)
    }

    var message: Text? {
        return Text(tip.text)
    }

    var actions: [Tips.Action] {
        guard let button = tip.button else {
            return []
        }
        return [Tips.Action(id: "itsButton", title: button.title)]
    }

}

/// TipKit made ready to draw.
@MainActor
enum TipDrawing {

    // MARK: - Stored properties

    /// TipKit's own setting up, once, the first time a tip is drawn. Its
    /// store is a throwaway: a folder of this run's in the temporary folder.
    static let isSetUp: Bool = {
        let folder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("plantoir-tips-\(UUID().uuidString)", isDirectory: true)
        do {
            try Tips.configure([.displayFrequency(.immediate), .datastoreLocation(.url(folder))])
            return true
        } catch {
            AppLog.interface.error("TipKit could not be set up: \(error.localizedDescription, privacy: .public)")
            return false
        }
    }()
}

/// The tips at one place, one above the other, each with its own close
/// button: usually one, and two the first time ("Tips can be turned off"
/// comes with an earlier teacher's first tip).
///
/// Both are in the one popover, never in two: "Show one popover at a time"
/// (HIG, Popovers), and a second one covered the first one's close button.
struct TipsAtOnePlace: View {

    // MARK: - Stored properties

    let tips: [PlantoirTip]
    let model: TipsModel

    // MARK: - Body

    var body: some View {
        VStack(spacing: 0) {
            ForEach(tips, id: \.self) { tip in
                if tip != tips.first {
                    Divider()
                }
                OneTip(tip: tip, model: model)
            }
        }
    }

    // MARK: - Functions

    /// Tells VoiceOver of tips that have come: the keyboard's focus stays
    /// where it was (measured, for a popover too). ONE announcement, because
    /// a second in the same moment cuts the first off.
    static func announce(_ tips: [PlantoirTip]) {
        if !tips.isEmpty {
            AccessibilityNotification.Announcement(spoken(tips)).post()
        }
    }

    /// What VoiceOver says of them, in the order they are drawn.
    static func spoken(_ tips: [PlantoirTip]) -> String {
        var sentences: [String] = []
        for tip in tips {
            sentences.append(tip.title)
            sentences.append(tip.text)
        }
        return sentences.joined(separator: " ")
    }
}

/// One tip, drawn by TipKit, with its close button and its own button.
struct OneTip: View {

    // MARK: - Stored properties

    let tip: PlantoirTip
    let model: TipsModel
    let drawn: DrawnTip

    @Environment(\.openSettings) private var openSettings

    // MARK: - Initializer

    init(tip: PlantoirTip, model: TipsModel) {
        _ = TipDrawing.isSetUp
        self.tip = tip
        self.model = model
        self.drawn = DrawnTip(id: "\(tip.rawValue)-\(model.showingID.uuidString)", tip: tip)
    }

    // MARK: - Body

    var body: some View {
        TipView(drawn) { (_: Tips.Action) in
            pressItsButton()
        }
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("tip-\(tip.rawValue)")
        // The close button is TipKit's, and this is how it says it was used.
        .task(id: drawn.id) {
            for await status in drawn.statusUpdates {
                if case .invalidated = status {
                    model.close(tip, withItsButton: false)
                    return
                }
            }
        }
    }

    // MARK: - Functions

    private func pressItsButton() {
        guard let button = tip.button else {
            return
        }
        model.close(tip, withItsButton: true)
        switch button.opens {
        case .helpPage(let anchor):
            PlantoirHelpPage.open(anchor: anchor)
        case .settings(let pane):
            SettingsPane.select(pane)
            openSettings()
        }
    }
}
