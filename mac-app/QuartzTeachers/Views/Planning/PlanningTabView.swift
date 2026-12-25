import SwiftUI

/// What the Planning tab keeps while the course's page is open (#708), so
/// switching to Settings and back finds the plan where the teacher left it:
/// the web view and its history, and the unit chosen in the popup.
@Observable
final class PlanningTabModel {

    // MARK: - Stored properties

    /// Made the first time a plan is shown, so a course page whose Planning
    /// tab is never opened makes no web view.
    var controller: PlanWebController?

    /// The planning folder as last read.
    var look: PlanningTab.Look = PlanningTab.Look(plans: [], choices: [])

    /// The unit popup's choice; nil before the folder is first read, or
    /// while there is nothing to offer.
    var choice: PlanningTab.Choice?

    /// Whether the folder has been read at all yet, so the empty tab's
    /// offer is not flashed before it has.
    var hasLooked: Bool = false
}

/// The course page's Planning tab (#708): the course's unit plans, shown
/// from `courses/<CODE>/.internal/planning/` on this Mac, with a popup of
/// units, Back, Forward, Reload and Open in Browser; or, while there are none, an offer to
/// plan one with Claude, Codex or GitHub Copilot.
///
/// Drawn OVER the course's settings by `CourseDetailView`, never instead of
/// them, so a half-typed setting is still there after a look at the plan.
///
/// **When it looks again**: when it appears, when the window becomes key
/// (the teacher was in their terminal while an assistant built the plan,
/// and came back), and on Reload. Each time it first makes the plan's
/// `assets/` the app's own (`PlanningAssets`). While the folder's drive is
/// not connected (#1068) it does not look, and the plan on screen stays; it
/// looks once the drive is back. No file watcher and no
/// timer: coming back to the window is the moment a teacher expects to see
/// what changed.
struct PlanningTabView: View {

    // MARK: - Stored properties

    let course: Course

    /// The working folder, for the doors.
    let folder: URL

    let model: PlanningTabModel

    @Environment(WorkspaceModel.self) var workspace

    @Environment(\.controlActiveState) var controlActiveState: ControlActiveState

    /// Why a door did not open, for its alert.
    @State var doorProblem: String?

    /// Which door's alert `doorProblem` is.
    @State var doorThatFailed: FixWithAssistant.Assistant = .claude

    /// A Claude, Codex or GitHub Copilot session already open on the course, or the course
    /// busy: the refusal Revise With ▸ makes at the click (#458).
    @State var reviseRefusal: WorkspaceModel.ReviseRefusal?

    /// Whether this appearance of the tab has written its trail line about
    /// the plan's look failing to refresh, so a window coming back to key
    /// again and again writes it once (708 implementation review M1).
    @State var lookFailureNoted: Bool = false

    /// Why Open in Browser opened nothing at the click (#803), for its alert.
    @State var browserProblem: String?

    // MARK: - Computed properties

    var presence: OutsideAssistantPresence {
        return OutsideAssistantPresence.shared
    }

    var planningFolder: URL {
        return course.directoryURL.appendingPathComponent(UnitPlans.folderPath, isDirectory: true)
    }

    /// The page the popup has chosen, before the web view has one of its own.
    var chosenPage: URL? {
        guard let choice = model.choice else {
            return nil
        }
        return PlanningTab.page(for: choice, planningFolder: planningFolder)
    }

    /// What Open in Browser would open now (#803): the page the plan is on,
    /// as the web view last reported it, so the button follows a link
    /// clicked inside the plan; its dimming and help are drawn from this.
    var browserAnswer: PlanInTheBrowser.Answer {
        return PlanInTheBrowser.pageToOpen(
            onScreen: model.controller?.currentPage, chosen: chosenPage, planningFolder: planningFolder
        )
    }

    /// The popup's selection, writing through to the model.
    var choiceBinding: Binding<PlanningTab.Choice> {
        return Binding(
            get: {
                return model.choice ?? .allPlans
            },
            set: { (newChoice: PlanningTab.Choice) in
                // Always shown, even when it is what the popup already says:
                // a link inside the plan may have led elsewhere (review L4).
                model.choice = newChoice
                show(newChoice)
            }
        )
    }

    // MARK: - Body

    var body: some View {
        Group {
            if !model.hasLooked {
                Color.clear
            } else if model.look.choices.isEmpty {
                emptyOffer
            } else if model.controller?.couldNotShow ?? false {
                ContentUnavailableView(
                    PlanningWording.cannotShowTitle,
                    systemImage: "exclamationmark.triangle",
                    description: Text(MachineWord.filling(PlanningWording.cannotShowDescription))
                )
                .accessibilityIdentifier("planningCannotShow")
            } else {
                VStack(spacing: 0) {
                    planBar
                    if let controller = model.controller {
                        PlanWebView(controller: controller)
                            .frame(maxWidth: .infinity, maxHeight: .infinity)
                            .accessibilityIdentifier("planningWebView")
                    }
                    // Sharing the plans (#709), below the plan it shares.
                    PlanShareBar(
                        course: course, folder: folder, folderIsAway: workspace.folderIsAway,
                        whenTheFolderIsThere: workspace.whenTheFolderIsThere
                    )
                }
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .background(.background)
        // A container with its own identifier, keeping its controls' (#832).
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("planningTab")
        .task {
            // Reloaded when the tab is drawn again after Settings: the plan
            // may have changed meanwhile, and its history is kept.
            lookAgain(reloadingThePage: true)
            if model.hasLooked {
                noteTheAppearance()
            }
        }
        .onChange(of: model.controller?.currentPage) { (_: URL?, page: URL?) in
            followThePage(page)
        }
        .onChange(of: controlActiveState) { (_: ControlActiveState, newState: ControlActiveState) in
            if newState == .key {
                lookAgain(reloadingThePage: true)
            }
        }
        // An Edit ▸ Undo or Redo chosen in any window on this folder shows
        // its result here too, with nothing to click (#899 M4, Round 26).
        .onChange(of: workspace.undoResultsShown) { (_: Int, _: Int) in
            lookAgain(reloadingThePage: true)
        }
        // Back again: what was not read while the drive was away (#1068).
        .onChange(of: workspace.folderIsAway) { (_: Bool, isAway: Bool) in
            if !isAway {
                let isTheFirstLook: Bool = !model.hasLooked
                lookAgain(reloadingThePage: true)
                if isTheFirstLook {
                    noteTheAppearance()
                }
            }
        }
        .alert(
            doorThatFailed.didNotOpenTitle,
            isPresented: Binding(
                get: { doorProblem != nil },
                set: { (showing: Bool) in
                    if !showing {
                        doorProblem = nil
                    }
                }
            )
        ) {
            Button("OK") {
                doorProblem = nil
            }
        } message: {
            Text(doorProblem ?? "")
        }
        .alertLook(.planAssistantDidNotOpen)
        .alert(
            reviseRefusal?.title ?? "",
            isPresented: Binding(
                get: { reviseRefusal != nil },
                set: { (showing: Bool) in
                    if !showing {
                        reviseRefusal = nil
                    }
                }
            )
        ) {
            Button("OK") {
                reviseRefusal = nil
            }
        } message: {
            Text(reviseRefusal?.message ?? "")
        }
        .alertLook(.planAssistantCannotStart)
        .alert(
            PlanInTheBrowser.couldNotOpenTitle,
            isPresented: Binding(
                get: { browserProblem != nil },
                set: { (showing: Bool) in
                    if !showing {
                        browserProblem = nil
                    }
                }
            )
        ) {
            Button("OK") {
                browserProblem = nil
            }
        } message: {
            Text(browserProblem ?? "")
        }
        .alertLook(.planPageNotOpenedInBrowser)
    }

    /// The thin bar above the plan: the unit popup, Back, Forward, Reload
    /// and Open in Browser (#803). All five are grey while the folder's drive
    /// is not connected, and come back with it (ruling 228.1): a plan is read
    /// from that drive.
    var planBar: some View {
        HStack(spacing: 8) {
            Picker(PlanningWording.unitPopup, selection: choiceBinding) {
                ForEach(model.look.choices, id: \.self) { (choice: PlanningTab.Choice) in
                    Text(PlanningTab.title(for: choice, plans: model.look.plans)).tag(choice)
                }
            }
            .pickerStyle(.menu)
            .fixedSize()
            .disabled(workspace.folderIsAway)
            .accessibilityIdentifier("planningUnitPopup")
            Spacer()
            Button(PlanningWording.back, systemImage: "chevron.left") {
                model.controller?.goBack()
            }
            .labelStyle(.iconOnly)
            .help(PlanningWording.back)
            .disabled(!(model.controller?.canGoBack ?? false) || workspace.folderIsAway)
            .accessibilityIdentifier("planningBack")
            Button(PlanningWording.forward, systemImage: "chevron.right") {
                model.controller?.goForward()
            }
            .labelStyle(.iconOnly)
            .help(PlanningWording.forward)
            .disabled(!(model.controller?.canGoForward ?? false) || workspace.folderIsAway)
            .accessibilityIdentifier("planningForward")
            Button(PlanningWording.reload, systemImage: "arrow.clockwise") {
                workspace.whenTheFolderIsThere {
                    lookAgain(reloadingThePage: true)
                }
            }
            .labelStyle(.iconOnly)
            .help(PlanningWording.reload)
            .disabled(workspace.folderIsAway)
            .accessibilityIdentifier("planningReload")
            Button(PlanInTheBrowser.buttonTitle, systemImage: "safari") {
                workspace.whenTheFolderIsThere {
                    openInBrowser()
                }
            }
            .labelStyle(.iconOnly)
            // While the drive is not connected the page is not gone from the
            // plans, so its ordinary help stays (#1068).
            .help(workspace.folderIsAway ? PlanInTheBrowser.help : PlanInTheBrowser.helpText(for: browserAnswer))
            .disabled(browserAnswer.page == nil || workspace.folderIsAway)
            .accessibilityIdentifier("planningOpenInBrowser")
        }
        .padding(.horizontal, 12)
        .padding(.vertical, 6)
        .background(.bar)
        .overlay(alignment: .bottom) {
            Divider()
        }
    }

    /// The empty tab: what a unit plan is, and a door to each assistant
    /// that is installed, Claude's first.
    var emptyOffer: some View {
        ContentUnavailableView {
            Label(PlanningWording.emptyTitle, systemImage: "calendar")
        } description: {
            Text(PlanningWording.emptyDescription)
        } actions: {
            HStack(spacing: 8) {
                if presence.claudeIsInstalled {
                    Button(PlanAUnit.claudeButtonTitle) {
                        planAUnit(with: .claude)
                    }
                    .disabled(workspace.folderIsAway)
                    .accessibilityIdentifier("planAUnitWithClaude")
                }
                if presence.codexIsInstalled {
                    Button(PlanAUnit.codexButtonTitle) {
                        planAUnit(with: .codex)
                    }
                    .disabled(workspace.folderIsAway)
                    .accessibilityIdentifier("planAUnitWithCodex")
                }
                if presence.copilotIsInstalled {
                    Button(PlanAUnit.copilotButtonTitle) {
                        planAUnit(with: .copilot)
                    }
                    .disabled(workspace.folderIsAway)
                    .accessibilityIdentifier("planAUnitWithCopilot")
                }
            }
        }
        // A container with its own identifier, keeping its controls' (#832).
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("planningEmpty")
    }

    // MARK: - Functions

    /// Once per appearance: what the tab had to offer (review M1). While no
    /// plan can be shown, the line says so rather than counting plans the
    /// teacher cannot see (708 fix review L3).
    func noteTheAppearance() {
        if model.controller?.couldNotShow ?? false {
            ActivityTrail.note(.lookedAtUnitPlans, PlanningTrail.couldNotShowText(courseCode: course.code))
        } else {
            ActivityTrail.note(
                .lookedAtUnitPlans,
                PlanningTab.openedTrailText(courseCode: course.code, choices: model.look.choices)
            )
        }
    }

    /// Reads the planning folder again, after making its `assets/` the
    /// app's own, and shows what is chosen: the same unit when it is still
    /// there (reloaded when asked), otherwise the unit the popup starts on.
    /// A folder whose drive is not connected is not read (#1068): it would
    /// say that the course has no plans.
    func lookAgain(reloadingThePage: Bool) {
        if workspace.folderIsAway {
            return
        }
        let refreshed: WorkspaceModel.MirrorOutcome? = PlanningAssets.refresh(planningFolder: planningFolder)
        if let refreshed, refreshed.failed > 0, !lookFailureNoted {
            lookFailureNoted = true
            ActivityTrail.note(
                .lookedAtUnitPlans,
                PlanningTrail.couldNotRefreshTheLookText(courseCode: course.code, failed: refreshed.failed)
            )
        }
        let look: PlanningTab.Look = PlanningTab.look(in: planningFolder, courseDirectory: course.directoryURL)
        if look != model.look {
            model.look = look
        }
        model.hasLooked = true
        if look.choices.isEmpty {
            model.choice = nil
            return
        }
        if let current = model.choice, look.choices.contains(current), model.controller != nil {
            if reloadingThePage {
                model.controller?.reload()
            }
            return
        }
        let starting: PlanningTab.Choice? = PlanningTab.startingChoice(
            plans: look.plans, choices: look.choices, today: CalendarDay.today()
        )
        model.choice = starting
        if let starting {
            show(starting)
        }
    }

    /// Open in Browser (#803): the page the web view is on at this moment
    /// (its own address, not the last one reported), or the chosen page
    /// before one has loaded, handed to the default browser when
    /// `PlanInTheBrowser` allows it. A refusal at the click, or a Mac that
    /// could not open it, says so in an alert rather than doing nothing.
    func openInBrowser() {
        let answer: PlanInTheBrowser.Answer = PlanInTheBrowser.open(
            onScreen: model.controller?.webView.url,
            chosen: chosenPage,
            planningFolder: planningFolder,
            courseCode: course.code,
            opener: { (page: URL, done: @escaping @MainActor (PlanInTheBrowser.Opening) -> Void) in
                PlanBrowserOpener.openInTheDefaultBrowser(page, done: done)
            },
            finished: { (opening: PlanInTheBrowser.Opening) in
                switch opening {
                case .opened:
                    break
                case .couldNotOpen:
                    browserProblem = MachineWord.filling(PlanInTheBrowser.couldNotOpen)
                case .noBrowser:
                    browserProblem = MachineWord.filling(PlanInTheBrowser.noBrowser)
                }
            }
        )
        if let refusal = answer.refusal {
            browserProblem = PlanInTheBrowser.sentence(for: refusal)
        }
    }

    /// The popup follows the page the web view is on, when that page is
    /// one of its entries' (a link from one unit's plan to another's).
    func followThePage(_ page: URL?) {
        guard let page,
              let followed = PlanningTab.choice(forPage: page, planningFolder: planningFolder, choices: model.look.choices) else {
            return
        }
        if followed != model.choice {
            model.choice = followed
        }
    }

    /// Loads a choice's page, making the web view the first time.
    func show(_ choice: PlanningTab.Choice) {
        if model.controller == nil {
            let controller: PlanWebController = PlanWebController()
            let courseCode: String = course.code
            controller.whenItCannotShow = {
                ActivityTrail.note(.lookedAtUnitPlans, PlanningTrail.couldNotShowText(courseCode: courseCode))
            }
            model.controller = controller
        }
        model.controller?.show(
            page: PlanningTab.page(for: choice, planningFolder: planningFolder),
            planningFolder: planningFolder
        )
    }

    /// Opens `assistant`'s door with the planning message, after the
    /// refusal Revise With ▸ makes at the click; and, once it has opened,
    /// says so on the trail.
    func planAUnit(with assistant: FixWithAssistant.Assistant) {
        if workspace.stopsBecauseTheFolderIsAway(goingOnWith: { planAUnit(with: assistant) }) {
            return
        }
        let item: CourseActivity.ReviseItem = CourseActivity.reviseItem(for: assistant)
        if let refusal = workspace.reviseRefusal(item: item, courseCode: course.code, sectionNumber: nil) {
            reviseRefusal = refusal
            return
        }
        let message: String = PlanAUnit.openingMessage(
            courseCode: course.code, courseName: course.configuration.shownCourseName
        )
        let opened: Bool
        switch assistant {
        case .claude:
            opened = ClaudeCodeLauncher.open(
                workspacePath: folder.path,
                courseCode: course.code,
                courseName: course.configuration.shownCourseName,
                greeting: message
            )
        case .codex:
            opened = CodexLauncher.open(
                workspacePath: folder.path,
                courseCode: course.code,
                courseName: course.configuration.shownCourseName,
                greeting: message
            )
        case .copilot:
            opened = CopilotLauncher.open(
                workspacePath: folder.path,
                courseCode: course.code,
                courseName: course.configuration.shownCourseName,
                greeting: message
            )
        }
        if opened {
            PlanAUnit.noteOnTheTrail(courseCode: course.code, assistant: assistant)
            return
        }
        doorThatFailed = assistant
        doorProblem = CourseActivity.couldNotStartSentence(for: assistant, courseCode: course.code)
    }
}
