import SwiftUI

/// A control a tip points at (#851): tells the model while the control is on
/// screen and whether it can be used, and draws the tip beside it when the
/// model shows it here.
struct TipPlace: ViewModifier {

    // MARK: - Stored properties

    /// How wide a tip that points is.
    static let width: CGFloat = 300

    /// Nil where the course selected has none: a subject tip's place (#1194).
    let tip: PlantoirTip?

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
            get: { return model.showing(at: place) != nil },
            set: { (shown: Bool) in
                // The system took it away, which is not the teacher closing it.
                if !shown && model.showing(at: place) != nil {
                    model.itsPlaceWent()
                }
            }
        )
    }

    // MARK: - Body

    func body(content: Content) -> some View {
        content
            .popover(isPresented: isShown, attachmentAnchor: anchor, arrowEdge: edge) {
                VStack(spacing: 0) {
                    if let shown = model.showing(at: place) {
                        // One that follows another is a view of its own, in
                        // the same popover, which takes its size.
                        OneTip(tip: shown, model: model)
                            .id(model.showingID)
                    }
                }
                .tipBackground(Color.clear)
                .frame(width: TipPlace.width)
                // A click elsewhere closes nothing (237.2). "On macOS,
                // disabling interactive dismissal in a popover makes the
                // popover nontransient" (Apple).
                .interactiveDismissDisabled()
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
            // Another course's tip: the old place goes and a new one comes,
            // or a mathematics tip would stand at a drama section.
            .onChange(of: tip) {
                model.placeHasGone(place)
                tellTheModel()
            }
            .onDisappear {
                model.placeHasGone(place)
            }
    }

    // MARK: - Functions

    /// The control tells whether the tip's place is here, and usable.
    private func tellTheModel() {
        if isHere, let tip {
            model.placeIsHere(place, for: tip, in: workspace, isReady: isReady)
        } else {
            model.placeHasGone(place)
        }
    }
}

/// Escape closes the tip that points at something in this window, when
/// nothing in the page takes the key for itself (#851). The close button is
/// what shows that it can be closed.
struct EscapeClosesTheTip: ViewModifier {

    // MARK: - Stored properties

    let workspace: WorkspaceModel

    @Environment(TipsModel.self) private var givenModel: TipsModel?

    // MARK: - Computed properties

    private var model: TipsModel {
        return givenModel ?? TipsModel.shared
    }

    /// Nil while no tip points, so the key goes on to whatever had it.
    private var closeTheTip: (() -> Void)? {
        guard let tip = model.tipThatPoints(in: workspace) else {
            return nil
        }
        return {
            model.close(tip, .closed)
        }
    }

    // MARK: - Body

    func body(content: Content) -> some View {
        content.onExitCommand(perform: closeTheTip)
    }
}

extension View {

    // MARK: - Functions

    /// Makes this control the place of a tip (`tips.tips`, `pointsAt`).
    func tipPlace(
        _ tip: PlantoirTip?, isHere: Bool = true, isReady: Bool = true,
        anchor: PopoverAttachmentAnchor = .rect(.bounds), edge: Edge = .bottom
    ) -> some View {
        return modifier(TipPlace(tip: tip, isHere: isHere, isReady: isReady, anchor: anchor, edge: edge))
    }

    /// Makes this control the place of the tip that suits the course this
    /// window shows, if one does (`tips.subjectTips.place`, #1194).
    func subjectTipPlace(
        in window: SubjectTips.Window, anchor: PopoverAttachmentAnchor = .rect(.bounds)
    ) -> some View {
        return tipPlace(
            SubjectTips.tipWithItsControlHere(in: window),
            isReady: SubjectTips.tipWithItsPlaceReady(in: window) != nil,
            anchor: anchor
        )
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

    private var tip: PlantoirTip? {
        return model.showing(at: helpPlace) ?? model.showing(at: revisePlace)
    }

    // MARK: - Body

    var body: some View {
        VStack(spacing: 0) {
            if let tip {
                OneTip(tip: tip, model: model)
                    .id(model.showingID)
                    .padding(.horizontal, 8)
                    .padding(.vertical, 6)
            }
        }
        // TipKit's words do not give up height, and a split view asks its
        // sidebar how short it can be at hardly any width: with the tip up
        // the split view was 1,254 points tall in a window of 620, and the
        // courses were outside it (#1283). So the foot claims no height, and
        // is offered its room before the courses' list, which scrolls
        // (documentation 09, "A blank window").
        .frame(maxWidth: .infinity, minHeight: 0)
        .layoutPriority(1)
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
