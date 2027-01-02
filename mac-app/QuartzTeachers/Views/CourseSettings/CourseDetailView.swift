import SwiftUI

/// A course's page (#708): its settings, as always, and while Claude Code or
/// Codex is installed a Planning tab beside them, Settings | Planning in a
/// thin bar (`DetailTabs`, the switch #717 built for a section's
/// Website | Problems, Website | Coverage | Problems since #793).
///
/// **Only the chosen tab is in the window.** With Planning chosen the
/// settings form is not drawn at all (`CourseDetailContent`), so nothing in
/// it can hold the keyboard, be reached by Tab, be read by VoiceOver or sit
/// in the responder chain. The first fix drew Planning OVER a disabled form,
/// and a disabled `TextEditor` (the footer box) still took keys (708 fix
/// review, H1); a form that is not there cannot take any. What the teacher
/// typed and has not saved is the course's `configuration`, which the course
/// owns, and the form's notices are its `CourseSettingsSession`, which this
/// page owns, so coming back to Settings shows the form exactly as it was
/// left, with nothing focused.
///
/// **Undo is cleared on every switch** (`CourseDetailTabs.choose`), as a
/// guard. Measured (708 fix review 2, L1): with the form removed, the footer
/// box's own Undo leaves with it, so the clear is not what makes Undo safe
/// today; it is kept so a control added to the form later cannot leave an
/// action behind that ⌘Z on Planning would run on something not on screen
/// (fix review, M1, measured on the layered shape). The window's undo
/// manager has no other user (a grep for `registerUndo` and `undoManager`
/// finds none), so the clear costs the teacher nothing outside this page.
/// ⌘Z on Settings undoes what was typed since the teacher last came to it;
/// on Planning there is nothing to undo.
///
/// **A change of the whole course left part way** has its line above the tabs
/// (#1070, ruling 240.1), as a section has its own above its tabs.
///
/// **No assistant, no tab.** With neither installed the page is exactly what
/// it was before #708: no tabs and no word about planning (Russell,
/// 2026-11-01: absent, never disabled). A course kept for reference never
/// reaches this view (`MainWindowView` gives it its facts).
struct CourseDetailView: View {

    // MARK: - Stored properties

    let course: Course

    /// Which tab is chosen. Starts on Settings for every course
    /// (`.id(code)` in `MainWindowView` makes the view afresh per course).
    @State var selectedTab: CourseDetailTab = .settings

    /// The plan's web view and the unit chosen, kept while this course's
    /// page is open so a switch to Settings and back finds them.
    @State var planning: PlanningTabModel = PlanningTabModel()

    /// The settings form's notices, kept while the form is not drawn.
    @State var settingsSession: CourseSettingsSession = CourseSettingsSession()

    @Environment(WorkspaceModel.self) var workspace

    @Environment(\.undoManager) var undoManager: UndoManager?

    // MARK: - Computed properties

    var presence: OutsideAssistantPresence {
        return OutsideAssistantPresence.shared
    }

    /// `unitPlanning.tab.tabCases`.
    var showsTheTabs: Bool {
        return PlanningTab.isShown(for: course, presence: presence)
    }

    /// Whether the Planning tab is on screen: chosen, and still offered. A
    /// tab chosen and then taken away (the assistant removed) shows Settings.
    var showsPlanning: Bool {
        return showsTheTabs && selectedTab == .planning
    }

    /// The tab switch, clearing Undo before the tab changes.
    var tabBinding: Binding<CourseDetailTab> {
        return Binding(
            get: {
                return selectedTab
            },
            set: { (chosen: CourseDetailTab) in
                if chosen == .planning {
                    TipsModel.shared.noteUse(ofTheFeatureOf: .planYourUnits)
                }
                CourseDetailTabs.choose(chosen, current: &selectedTab, undoManager: undoManager)
            }
        )
    }

    // MARK: - Body

    var body: some View {
        VStack(spacing: 0) {
            // Above the tabs, so it is seen on either (ruling 240.1).
            CourseChangeLeftPartWayNotice(
                choice: settingsSession.connectionChoice(for: course), folderIsAway: workspace.folderIsAway
            )
            if showsTheTabs {
                DetailTabs(
                    tabs: [
                        (tab: CourseDetailTab.settings, title: PlanningWording.tabSettings),
                        (tab: CourseDetailTab.planning, title: PlanningWording.tabPlanning),
                    ],
                    selection: tabBinding,
                    // Named by the window's own title (#993, D16).
                    name: course.displayCode,
                    identifier: "courseTabs",
                    tabWithATip: (tab: .planning, tip: .planYourUnits)
                )
            }
            CourseDetailContent(course: course, session: settingsSession, showsPlanning: showsPlanning) {
                if let folder = workspace.workspaceURL {
                    PlanningTabView(course: course, folder: folder, model: planning)
                        .navigationTitle(course.displayCode)
                        .navigationSubtitle(course.configuration.shownCourseName)
                }
            }
        }
        .toolbar {
            // Here rather than in the form, so it stays on both tabs: a
            // toolbar item that comes and goes makes macOS rebuild the
            // toolbar (`DetailTabs`' comment).
            ToolbarItem {
                Button("Open in Obsidian", systemImage: "square.and.pencil") {
                    // The one route every Open in Obsidian takes (#457).
                    workspace.whenTheFolderIsThere {
                        workspace.openInObsidian(course: course, sectionNumber: nil)
                    }
                }
                .disabled(!FolderActions.obsidianIsInstalled || workspace.folderIsAway)
                .help("Edit this course's pages in Obsidian")
                .accessibilityIdentifier("openCourseInObsidianButton")
            }
        }
        .onAppear {
            if let section = workspace.takeTheSectionToOpenOn(courseCode: course.code) {
                settingsSession.openOnTheMark(ofSection: section, of: course.configuration)
            }
        }
        .onChange(of: showsTheTabs) { (_: Bool, nowShown: Bool) in
            if !nowShown {
                CourseDetailTabs.choose(.settings, current: &selectedTab, undoManager: undoManager)
            }
        }
    }
}

/// The page under the tabs: the settings form, or the Planning tab, never
/// both. Its own view, with the Planning half handed in, so a test can draw
/// it with no window model and look at what is in the tree
/// (`CourseDetailStructureTests`). The alerts about a change that was not
/// written are here, not on the form: a field's write can fail after Planning
/// is chosen, when the form is gone (#986), and so can a change of the
/// Curriculum connections (#1070).
struct CourseDetailContent<Planning: View>: View {

    // MARK: - Stored properties

    let course: Course
    let session: CourseSettingsSession
    let showsPlanning: Bool
    @ViewBuilder let planning: () -> Planning

    // MARK: - Computed properties

    var form: CourseSettingsView {
        return CourseSettingsView(course: course, session: session)
    }

    var connectionChoice: CurriculumConnectionChoice {
        return session.connectionChoice(for: course)
    }

    // MARK: - Body

    var body: some View {
        // In the tab area, so no tab can make the page taller than the
        // window (#832).
        TabArea {
            if showsPlanning {
                planning()
            } else {
                ScrollViewReader { reader in
                    form
                        .environment(\.settingsFormReader, reader)
                        .coordinateSpace(.named(MarkedDomainPlace.formName))
                }
            }
        }
        .modifier(SettingsNotWrittenAlerts(course: course, session: session))
        .stoppedChangeAlert(
            connectionChoice.stopped,
            leave: {
                connectionChoice.leave()
            },
            tryAgain: {
                let choice: CurriculumConnectionChoice = connectionChoice
                Task {
                    // One left part way that can no longer be found is on the
                    // trail alone.
                    try? await choice.tryAgain()
                }
            },
            settle: { (left: ChangeLeftPartWay, wish: UndoSettleWish) in
                let choice: CurriculumConnectionChoice = connectionChoice
                Task {
                    await choice.settle(left, wish)
                }
            }
        )
        .versionsKeptSheet(Bindable(connectionChoice).versionsKept, whenGone: {
        })
    }
}

/// The alerts about a setting that was not written: on a course's page, and on
/// a reference course's, which has the materials folder alone (#1257).
struct SettingsNotWrittenAlerts: ViewModifier {

    // MARK: - Stored properties

    let course: Course
    let session: CourseSettingsSession

    // MARK: - Functions

    func body(content: Content) -> some View {
        content
            .alert(
                CourseSettingsWording.couldNotBeSavedTitle(course: course.displayCode),
                isPresented: Bindable(session).couldNotBeSaved
            ) {
                Button("OK") {}
            } message: {
                Text(CourseSettingsWording.couldNotBeSavedMessage)
            }
            .alertLook(.courseSettingsNotSaved)
            .settingPutBackAlert(offer: Bindable(session).putBackOffer) { answer, shown in
                CourseSettingsView(course: course, session: session).answerTheOffer(answer, to: shown)
            }
    }
}

/// The rule of the course page's tabs that is not drawing: what a switch
/// does to Undo.
enum CourseDetailTabs {

    // MARK: - Functions

    /// Moves to `chosen`, clearing the window's undo actions first when it
    /// is a change. A guard: the form's own controls take their Undo with
    /// them when they leave (measured, 708 fix review 2, L1), and this keeps
    /// a control added later from leaving an action behind.
    static func choose(_ chosen: CourseDetailTab, current: inout CourseDetailTab, undoManager: UndoManager?) {
        if chosen == current {
            return
        }
        undoManager?.removeAllActions()
        current = chosen
    }
}
