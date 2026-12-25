import SwiftUI

/// A control a tip points at (#851): tells the model while the control is on
/// screen and whether it can be used, and draws the tip beside it when the
/// model shows it here.
struct TipPlace: ViewModifier {

    // MARK: - Stored properties

    /// How wide a tip that points is.
    static let width: CGFloat = 300

    let tip: PlantoirTip

    /// Whether what the tip points at is on screen: a tab that is in the bar.
    let isHere: Bool

    /// Whether it can be used: not greyed.
    let isReady: Bool

    /// Where on the control the arrow points.
    let anchor: PopoverAttachmentAnchor

    /// Which side of the control the tip is on.
    let edge: Edge

    /// This place's own number: a page that replaces another can appear
    /// before the other has gone.
    @State private var place: UUID = UUID()

    @Environment(WorkspaceModel.self) private var workspace: WorkspaceModel?
    @Environment(TipsModel.self) private var givenModel: TipsModel?

    // MARK: - Computed properties

    private var model: TipsModel {
        return givenModel ?? TipsModel.shared
    }

    private var isShown: Binding<Bool> {
        return Binding(
            get: { return !model.showing(at: place).isEmpty },
            set: { (shown: Bool) in
                if !shown && !model.showing(at: place).isEmpty {
                    model.closeAll()
                }
            }
        )
    }

    // MARK: - Body

    func body(content: Content) -> some View {
        content
            .popover(isPresented: isShown, attachmentAnchor: anchor, arrowEdge: edge) {
                TipsAtOnePlace(tips: model.showing(at: place), model: model)
                    .tipBackground(Color.clear)
                    .frame(width: TipPlace.width)
                    // A click elsewhere closes nothing: a tip closed is gone
                    // for good. "On macOS, disabling interactive dismissal in
                    // a popover makes the popover nontransient" (Apple).
                    .interactiveDismissDisabled()
                    .onAppear {
                        TipsAtOnePlace.announce(model.showing(at: place))
                    }
            }
            .onAppear {
                tellTheModel()
            }
            .onChange(of: isHere) {
                tellTheModel()
            }
            .onChange(of: isReady) {
                tellTheModel()
            }
            .onDisappear {
                model.placeHasGone(place)
            }
    }

    // MARK: - Functions

    /// The control tells whether the tip's place is here, and usable.
    private func tellTheModel() {
        if isHere {
            model.placeIsHere(place, for: tip, in: workspace, isReady: isReady)
        } else {
            model.placeHasGone(place)
        }
    }
}

extension View {

    // MARK: - Functions

    /// Makes this control the place of a tip (`tips.tips`, `pointsAt`).
    func tipPlace(
        _ tip: PlantoirTip, isHere: Bool = true, isReady: Bool = true,
        anchor: PopoverAttachmentAnchor = .rect(.bounds), edge: Edge = .bottom
    ) -> some View {
        return modifier(TipPlace(tip: tip, isHere: isHere, isReady: isReady, anchor: anchor, edge: edge))
    }
}

/// The foot of the sidebar, above + and − (#851, ruling 233.3): the tips
/// about two commands in the menu bar, which no arrow in a window can point
/// at. In the sidebar's own column, so the courses stay in view above it.
struct TipsAtTheFootOfTheSidebar: View {

    // MARK: - Stored properties

    @State private var helpPlace: UUID = UUID()
    @State private var revisePlace: UUID = UUID()

    @Environment(WorkspaceModel.self) private var workspace: WorkspaceModel?
    @Environment(TipsModel.self) private var givenModel: TipsModel?

    // MARK: - Computed properties

    private var model: TipsModel {
        return givenModel ?? TipsModel.shared
    }

    /// Whether a section that can be revised is selected: Revise With is
    /// dimmed otherwise, and always for a course kept for reference.
    private var sectionIsSelected: Bool {
        guard case .section = workspace?.selection, let course = workspace?.selectedCourse else {
            return false
        }
        return !course.isKeptForReference
    }

    private var tips: [PlantoirTip] {
        return model.showing(at: helpPlace) + model.showing(at: revisePlace)
    }

    // MARK: - Body

    var body: some View {
        VStack(spacing: 6) {
            ForEach(tips, id: \.self) { tip in
                OneTip(tip: tip, model: model)
                    .padding(.horizontal, 8)
            }
        }
        .onChange(of: tips) { (before: [PlantoirTip], now: [PlantoirTip]) in
            // Not when one of two is closed.
            if before.isEmpty {
                TipsAtOnePlace.announce(now)
            }
        }
        .padding(.vertical, tips.isEmpty ? 0 : 6)
        .frame(maxWidth: .infinity)
        .onAppear {
            model.placeIsHere(helpPlace, for: .findAnswersInHelp, in: workspace, isReady: true)
            tellAboutTheSection()
        }
        .onReceive(NotificationCenter.default.publisher(for: NSSplitView.didResizeSubviewsNotification)) { notification in
            if let window = (notification.object as? NSSplitView)?.window, window === workspace?.window {
                model.sidebarChanged(in: window)
            }
        }
        .onChange(of: sectionIsSelected) {
            tellAboutTheSection()
        }
        .onDisappear {
            model.placeHasGone(helpPlace)
            model.placeHasGone(revisePlace)
        }
    }

    // MARK: - Functions

    private func tellAboutTheSection() {
        if sectionIsSelected {
            model.placeIsHere(revisePlace, for: .revisePagesWithAnAssistant, in: workspace, isReady: true)
        } else {
            model.placeHasGone(revisePlace)
        }
    }
}
