import SwiftUI

/// The app's single window: a collapsible sidebar of courses and sections,
/// with either course settings or a section's preview/deploy view beside it.
struct MainWindowView: View {

    // MARK: - Stored properties

    @Environment(WorkspaceModel.self) var workspace

    /// The band the contents sit in — the same height as the sidebar's
    /// footer, so "Working folder" lines up with the Filter field.
    @ScaledMetric(relativeTo: .body) var scaledContentHeight: CGFloat = WindowChrome.footerHeight

    /// The extra height below that band, which is what brings this rule
    /// level with the sidebar's.
    @ScaledMetric(relativeTo: .body) var scaledBottomInset: CGFloat = WindowChrome.sidebarBottomInset

    // MARK: - Body

    var body: some View {
        @Bindable var workspace = workspace

        Group {
            if workspace.isResolvingRestoredFolder && workspace.workspaceURL == nil {
                // A restored window whose folder claim has not resolved
                // yet — a beat of quiet, never the picker it is about to
                // replace.
                RestoringFolderPlaceholder()
                    .navigationTitle(MainWindowTitle.withNoFolderOpen)
            } else if workspace.isShowingPicker {
                WorkspacePickerView()
                    .navigationTitle(MainWindowTitle.withNoFolderOpen)
            } else {
                NavigationSplitView {
                    // At most 320 wide (#213): see `WindowChrome.sidebarMaximumWidth`.
                    SidebarView()
                        .plantoirSidebarColumnWidth()
                } detail: {
                    // The path bar sits under the content, spanning the
                    // detail column, exactly where Finder puts its own.
                    VStack(spacing: 0) {
                        // Above whatever is selected: a banner is about the
                        // working folder, not a row (#1002).
                        ForEach(workspace.turnedOffDeployBanners) { banner in
                            TurnedOffDeployNoticeView(sentence: banner.sentence) {
                                workspace.dismiss(banner)
                            }
                        }
                        detailView
                            .frame(maxWidth: .infinity, maxHeight: .infinity)
                        // The note about a synced folder the window
                        // restored, when there is one to show — above the
                        // path bar, which is where the folder it is about
                        // is named.
                        // And, while the folder's tools are being copied in
                        // after an update (#476), the notice saying so.
                        ToolchainReadinessNoticeView()
                        AgentGuidanceNoticeView()
                        CloudSyncNoticeView()
                        workingFolderPathBar
                    }
                }
            }
        }
        // Adding a course lives on the sidebar's own +/- bar, where
        // macOS list interfaces conventionally put it.
        .modifier(RestoreNotTidiedSheet(workspace: workspace))
        .sheet(isPresented: $workspace.isShowingNewCourseWizard, onDismiss: {
            workspace.newCourseWizardIsForReference = false
        }) {
            NewCourseWizardView(startsForReference: workspace.newCourseWizardIsForReference)
        }
        // A teacher's own AGENTS.md or CLAUDE.md: asked before Plantoir adds
        // its section (#454). One file at a time; answering moves to the next.
        .sheet(item: pendingGuidanceAppend) { pending in
            if let workspaceURL = workspace.workspaceURL {
                AgentGuidanceSheet(pending: pending, workspaceURL: workspaceURL)
            }
        }
        // A chosen folder the website builder cannot reach, refused while
        // this window goes on showing its own folder (#290): said over the
        // folder the teacher is still in, which stays exactly as it was.
        .modifier(RefusedFolderAlert())
        // A command chosen while the working folder is away (#1068).
        .stoppedChangeAlert(workspace.commandStoppedByTheFolder, leave: {
            workspace.leaveTheCommandTheFolderStopped()
        }, tryAgain: {
            workspace.tryTheStoppedCommandAgain()
        })
        // The calm note about a reference course's locked pages, asked for
        // by whichever route opened Obsidian. On the WINDOW, not the
        // sidebar: the section window's toolbar button is reachable with the
        // sidebar collapsed (#457, the HIG sweep).
        .modifier(LockedPagesNoteAlert())
        .modifier(BackupSpaceAlert())
        // Obsidian's add-ons for diagrams and graphs (#495): asked by the
        // same route, before Obsidian opens, and on the window for the same
        // reason.
        .modifier(ObsidianAddOnsOfferDialog())
        .modifier(ObsidianReopenAlert())
        // Asked before Plantoir closes a running Obsidian to add a course it
        // has never seen (#995): every route above ends here when it must.
        .modifier(ObsidianClosingAlert())
        // #1008: what follows its yes when Obsidian is slow to close, or its
        // list cannot be written.
        .modifier(ObsidianWaitingPresenter())
        // Whether the two deploy tokens are saved (#1129), read once the
        // folder's own launcher is in place. Asks no service.
        .task(id: workspace.folderIsGettingReady ? nil : workspace.workspaceURL) {
            if !workspace.folderIsGettingReady, let folder = workspace.workspaceURL {
                await DeployTokenStates.shared.read(in: folder)
            }
        }
        // Unit plans whose address may still be open are looked at again
        // while this window has its folder (#1087, ruling 187), after a share
        // stopped part way has been put back (#992, ruling 191). Never in the
        // suite, which must ask no website anything.
        .task(id: PlanShareWatchedFolder(folder: workspace.workspaceURL, courses: workspace.courses)) {
            guard let folder = workspace.workspaceURL, !WorkspaceModel.isRunningTests else {
                return
            }
            await PlanShareWatcher.shared.watch(
                folder: folder,
                courses: { return workspace.courses },
                asking: { return PlanAddressAskingOverHTTPS(cloudflareAccountID: AppSettings.shared.cloudflareAccountID) },
                puttingBack: { (isTheOpening: Bool) in
                    await PlanShareLaterTries.shared.round(
                        folder: folder, courses: workspace.courses,
                        cloudflareAccountID: AppSettings.shared.cloudflareAccountID, isTheOpening: isTheOpening
                    )
                }
            )
        }
        .fileImporter(
            isPresented: $workspace.isChoosingWorkspace,
            allowedContentTypes: [.folder]
        ) { result in
            switch result {
            case .success(let url):
                workspace.chooseWorkspace(at: url)
            case .failure:
                break
            }
        }
    }

    // MARK: - Computed properties

    /// The teacher's own root file waiting for a yes in this window's folder
    /// (#454). Setting it to nil (a sheet closed some other way) answers
    /// nothing: the file is asked about again on the next pass.
    private var pendingGuidanceAppend: Binding<AgentGuidance.PendingAppend?> {
        return Binding<AgentGuidance.PendingAppend?>(
            get: {
                guard let workspaceURL = workspace.workspaceURL else {
                    return nil
                }
                return ToolchainReadiness.shared.nextPendingAppend(in: workspaceURL)
            },
            set: { _ in }
        )
    }

    /// A footer showing which folder this window is working in, in the
    /// same form Finder's Path Bar uses.
    @ViewBuilder
    var workingFolderPathBar: some View {
        if let workspaceURL = workspace.workspaceURL {
            Divider()
            HStack(spacing: 8) {
                Text("Working folder:")
                    .font(.body.bold())
                FinderPathBarView(folderURL: workspaceURL)
            }
            .padding(.horizontal, 8)
            // Centred in the same band the sidebar's footer occupies, with
            // the extra height below it. The strip has to be taller for the
            // two rules to meet, but centring the contents in the whole
            // strip would sit them lower than the Filter field opposite.
            .frame(maxWidth: .infinity, minHeight: scaledContentHeight, maxHeight: scaledContentHeight, alignment: .leading)
            .padding(.bottom, scaledBottomInset)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background(.bar)
            // No menu on the strip itself: only the folders in the path
            // carry context menus, so a right-click on a chevron or the
            // blank space offers nothing rather than something surprising.
                .help(workspaceURL.path)
                .accessibilityIdentifier("windowPathBar")
        }
    }

    /// The window's title while no course or section is on screen (#996).
    /// A course and a section give the window their own.
    var noneSelectedTitle: String {
        return MainWindowTitle.noneSelected(workingFolder: workspace.workspaceURL)
    }

    @ViewBuilder
    var detailView: some View {
        switch workspace.selection {
        case .course(let code):
            if let course = course(withCode: code) {
                // A course kept for reference gets FACTS, never the settings
                // form: the form would ask it to choose a deploy folder, grey
                // Save for ever, and let every other setting be changed on a
                // course the app has called frozen.
                if course.isKeptForReference {
                    ReferenceCourseSummaryView(
                        course: course, groupName: workspace.madeGroupName(of: course), folderIsAway: workspace.folderIsAway
                    ) {
                        workspace.whenTheFolderIsThere {
                            workspace.schoolYearRequestCode = course.code
                        }
                    }
                    .id(code)
                } else {
                    // Settings, and Planning beside it while Claude Code or
                    // Codex is installed (#708).
                    CourseDetailView(course: course)
                        .id(code)
                }
            } else {
                missingSelectionView
            }
        case .section(let code, let sectionNumber):
            if let course = course(withCode: code) {
                SectionDetailView(course: course, sectionNumber: sectionNumber)
                    .id("\(code)-\(sectionNumber)")
            } else {
                // Nothing here can take a Section menu request, so one waiting
                // for this row is dropped rather than left to run later.
                missingSelectionView
                    .onAppear {
                        workspace.sectionVerbRequest = nil
                    }
            }
        case .archived(let identifier):
            if let item = archivedItem(withIdentifier: identifier) {
                ContentUnavailableView {
                    Label(item.title, systemImage: item.symbolName)
                } description: {
                    if workspace.isASectionWithoutItsCourse(item) {
                        Text(RestoreWholeCourseWording.sectionNeedsItsCourse(course: item.courseCode))
                    } else if let hold = workspace.materialsHold(onRestoring: item) {
                        Text(hold.restoreLine(course: item.courseCode))
                    } else {
                        ArchivedItemLine(
                            item: item,
                            courseThere: CourseRestorer.courseItMayReplace(item, courses: workspace.courses)?.directoryURL,
                            usualLine: archivedDescription(item.subtitle)
                        )
                    }
                } actions: {
                    Button("Restore") {
                        workspace.whenTheFolderIsThere {
                            workspace.restore(item)
                        }
                    }
                    // The accent only while it can be pressed (#457); grey
                    // while the course is at work, and for a section whose
                    // course is not in the sidebar (#1162).
                    .prominentButton(isEnabled: !workspace.restoreFromArchivedWaits(item))
                    .accessibilityIdentifier("restoreArchivedButton")
                    Button("Delete Archive") {
                        workspace.whenTheFolderIsThere {
                            workspace.deleteArchive(item)
                        }
                    }
                    .disabled(workspace.deleteArchiveWaits(item))
                    .accessibilityIdentifier("deleteArchivedButton")
                }
                .navigationTitle(noneSelectedTitle)
            } else {
                missingSelectionView
            }
        case .archivedSection(let identifier, let sectionNumber):
            if let item = archivedItem(withIdentifier: identifier) {
                // Read about here, and restored only with its course, so the
                // page has no button and says what to do instead (#1002,
                // ruling 269.1). Writing: "guide people on actions they can
                // take".
                ContentUnavailableView {
                    Label(
                        ArchivedItem.title(courseCode: item.courseCode, sectionNumber: sectionNumber),
                        systemImage: ArchivedItem.sectionSymbolName
                    )
                } description: {
                    Text(
                        "\(item.subtitle). "
                        + RestoreWholeCourseWording.restoreTheCourseForThisSection(course: item.courseCode)
                    )
                }
                .navigationTitle(noneSelectedTitle)
            } else {
                missingSelectionView
            }
        case .archivedGroup(let identifier):
            if let group = workspace.archivedGroup(withIdentifier: identifier) {
                // An archived course's page, with the group's name (#1002).
                ContentUnavailableView {
                    Label(group.title, systemImage: group.symbolName)
                } description: {
                    Text(archivedDescription(group.subtitle))
                } actions: {
                    Button("Restore") {
                        workspace.whenTheFolderIsThere {
                            Task { @MainActor in
                                await workspace.restoreArchivedGroup(group)
                            }
                        }
                    }
                    .prominentButton(isEnabled: !workspace.restoreArchivedGroupWaits(group))
                    .accessibilityIdentifier("restoreArchivedGroupButton")
                    Button(group.deleteCommand) {
                        workspace.whenTheFolderIsThere {
                            workspace.deleteArchivedGroup(group)
                        }
                    }
                    .disabled(workspace.deleteArchivedGroupWaits(group))
                    .accessibilityIdentifier("deleteArchivedGroupButton")
                }
                .navigationTitle(noneSelectedTitle)
            } else {
                missingSelectionView
            }
        case .backup(let identifier):
            if let item = backupItem(withIdentifier: identifier) {
                ContentUnavailableView {
                    Label(item.title, systemImage: item.symbolName)
                } description: {
                    FactsQuestionFacts(
                        rows: item.paneRows(noun: workspace.classNoun(ofCourse: item.courseCode)), identifier: "backupPane"
                    )
                    // The empty view's own grey is for a sentence; these are
                    // facts, in the label colour as the question sheets' are.
                    .foregroundStyle(Color.primary)
                    .frame(maxWidth: 420)
                    if let hold = workspace.materialsHold(ofCourse: item.courseCode) {
                        Text(hold.restoreLine(course: item.courseCode))
                    }
                } actions: {
                    Button("Restore…") {
                        workspace.whenTheFolderIsThere {
                            workspace.backupRestoreRequest = item
                        }
                    }
                    // The accent only while it can be pressed (#457).
                    .prominentButton(isEnabled: !workspace.restoreOfABackupWaits(item.courseCode))
                    .accessibilityIdentifier("restoreBackupButton")
                    Button("Delete Backup") {
                        workspace.whenTheFolderIsThere {
                            workspace.requestDeleteBackup(item)
                        }
                    }
                    .disabled(workspace.folderIsAway)
                    .accessibilityIdentifier("deleteBackupButton")
                }
                .navigationTitle(noneSelectedTitle)
            } else {
                missingSelectionView
            }
        case .allBackups:
            AllBackupsView()
                .navigationTitle(noneSelectedTitle)
        case .referenceGroup:
            // No course or section is on screen, so it is what the window
            // shows with none selected, as Mail shows for a mailbox with no
            // message chosen (#1014, ruling 210).
            noCourseSelectedView
        case nil:
            noCourseSelectedView
        }
    }

    /// What the window shows while no course or section is selected.
    @ViewBuilder
    var noCourseSelectedView: some View {
        // Telling someone to choose from an empty list is a dead end.
        if workspace.courses.isEmpty {
            ContentUnavailableView {
                Label("No Courses Yet", systemImage: "books.vertical")
            } description: {
                Text("Add your first course, or start from the example course to see how everything fits together.")
            } actions: {
                // File ▸ New Course…'s own name (#457, the HIG sweep):
                // one command, one name everywhere.
                Button("New Course…") {
                    workspace.isShowingNewCourseWizard = true
                }
                .prominentButton(isEnabled: !workspace.folderIsAway)
                .accessibilityIdentifier("emptyStateAddCourseButton")
            }
            .navigationTitle(noneSelectedTitle)
        } else {
            ContentUnavailableView(
                "Select a Course or Section",
                systemImage: "sidebar.left",
                description: Text("Choose a course to edit its settings, or a section to preview and deploy its website.")
            )
            .navigationTitle(noneSelectedTitle)
        }
    }

    var missingSelectionView: some View {
        ContentUnavailableView(
            "Course Not Found",
            systemImage: "questionmark.folder",
            description: Text("Reload courses from the File menu, or choose a different working folder.")
        )
        .navigationTitle(noneSelectedTitle)
    }

    // MARK: - Functions

    /// The line under the name on the page of anything in Archived.
    func archivedDescription(_ subtitle: String) -> String {
        return "\(subtitle). It is not part of your courses until you restore it."
    }

    func archivedItem(withIdentifier identifier: String) -> ArchivedItem? {
        for item in workspace.archivedItems {
            if item.id == identifier {
                return item
            }
        }
        return nil
    }

    func backupItem(withIdentifier identifier: String) -> BackupItem? {
        for item in workspace.backupItems {
            if item.id == identifier {
                return item
            }
        }
        return nil
    }

    func course(withCode code: String) -> Course? {
        for course in workspace.courses {
            if course.code == code {
                return course
            }
        }
        return nil
    }
}

/// The alert for a chosen folder that was refused while the window kept its
/// own folder (#290). A modifier of its own to keep `body` within what the
/// type-checker takes in one go.
struct RefusedFolderAlert: ViewModifier {

    // MARK: - Stored properties

    @Environment(WorkspaceModel.self) var workspace

    // MARK: - Computed properties

    var isPresented: Binding<Bool> {
        return Binding<Bool>(
            get: {
                return workspace.folderNotOpened?.isShownAsAlert == true
            },
            set: { newValue in
                if !newValue && workspace.folderNotOpened?.isShownAsAlert == true {
                    workspace.folderNotOpened = nil
                }
            }
        )
    }

    // MARK: - Functions

    func body(content: Content) -> some View {
        content
            .alert(
                workspace.folderNotOpened?.headline ?? "",
                isPresented: isPresented
            ) {
                Button(CloudSyncWording.chooseDifferentFolderButton) {
                    workspace.folderNotOpened = nil
                    workspace.isChoosingWorkspace = true
                }
                Button(WorkingFolderReachWording.alertOKButton, role: .cancel) {
                    workspace.folderNotOpened = nil
                }
            } message: {
                Text(workspace.folderNotOpened?.detail ?? "")
            }
            .alertLook(.folderCouldNotBeOpened)
    }
}

/// The calm note about a reference course's pages, shown once per course
/// BEFORE the teacher goes into Obsidian.
///
/// **In front of it, not after it**, which is the placement decision the
/// Obsidian measurement forced: what Obsidian SHOWS a teacher who types into
/// a locked page could not be measured, so silent loss is not ruled out — and
/// a note that arrives only after they have typed would be the worst of both.
/// Once per course is enough; after that Open in Obsidian opens it directly,
/// like any other course's.
///
/// A modifier rather than lines on a body, because the sidebar's body
/// reached the point where the Swift compiler gave up type-checking it; it
/// moved here from the sidebar in the HIG sweep (#457), with the request on
/// `WorkspaceModel` so every route — the toolbar's included — asks it.
private struct LockedPagesNoteAlert: ViewModifier {

    // MARK: - Stored properties

    @Environment(WorkspaceModel.self) var workspace

    // MARK: - Functions

    func body(content: Content) -> some View {
        content.alert(
            ReferenceWording.pagesAreLockedTitle,
            isPresented: isPresented,
            presenting: workspace.lockedPagesNoteRequest
        ) { shown in
            Button("Open in Obsidian") {
                workspace.openInObsidianAfterTheNote(shown)
            }
            // Cancel, not "Not Now" (#987): the teacher chose Open in
            // Obsidian, and this note stands in front of it.
            // Alerts: "Always use 'Cancel' to title a button that cancels the
            // alert's action."
            Button("Cancel", role: .cancel) {
                workspace.lockedPagesNoteRequest = nil
            }
            .keyboardShortcut(.cancelAction)
        } message: { _ in
            // No warning icon and no "cannot": a teacher who kept this course
            // for reference asked for it, so it reads as a fact.
            Text(ReferenceWording.pagesAreLocked + "\n\n" + ReferenceWording.obsidianOpensThemForReading)
        }
        .alertLook(.coursePagesAreLocked)
    }

    private var isPresented: Binding<Bool> {
        return Binding(
            get: { return workspace.lockedPagesNoteRequest != nil },
            set: { showing in
                if !showing {
                    workspace.lockedPagesNoteRequest = nil
                }
            }
        )
    }
}

/// "Show diagrams and graphs in Obsidian too?" (#495) — asked at Open in
/// Obsidian, BEFORE Obsidian opens, when a course has figure fences and the
/// teacher has not answered yet. Three answers: Add Them; Not Now (asked
/// again next time Plantoir starts); Not Now with "Don't ask again" ticked.
/// Settings ▸ Obsidian is the way back from the last. Obsidian opens after
/// any of them.
///
/// The message says, before it happens, what Obsidian will ask and which
/// button to click — a security question Plantoir caused, arriving unannounced,
/// would read as a warning about Plantoir (exploration, "Teacher-facing
/// words").
private struct ObsidianAddOnsOfferDialog: ViewModifier {

    // MARK: - Stored properties

    @Environment(WorkspaceModel.self) var workspace

    /// The "Don't ask again" box, unticked each time the question comes up.
    @State var dontAskAgain: Bool = false

    // MARK: - Functions

    func body(content: Content) -> some View {
        // The offer is presented from a view of its OWN behind the window's
        // content, never from the content itself (#731): a suppression
        // toggle applies to every dialog presented within the view it is on,
        // so on the content it put "Don't ask again" on every alert in the
        // window — the Problems alert (#717) among them, where ticking it
        // silently turned this offer off.
        content.background {
            offerHost
        }
    }

    /// The one view the offer, and only the offer, is presented from.
    private var offerHost: some View {
        Color.clear.confirmationDialog(
            ObsidianFigureAddOnsWording.offerTitle,
            isPresented: isPresented,
            titleVisibility: .visible,
            presenting: workspace.obsidianAddOnsOfferRequest
        ) { shown in
            // When the yes closes Obsidian, the button says so (#995, D21).
            Button(shown.addButtonTitle) {
                Task { @MainActor in
                    await workspace.answerObsidianAddOnsOffer(shown, .addThem)
                }
            }
            Button(ObsidianFigureAddOnsWording.offerNotNow, role: .cancel) {
                let answered: ObsidianFigureAddOnsTrail.Answered = dontAskAgain ? .notNowDontAskAgain : .notNow
                Task { @MainActor in
                    await workspace.answerObsidianAddOnsOffer(shown, answered)
                }
            }
            .keyboardShortcut(.cancelAction)
        } message: { shown in
            Text(ObsidianFigureAddOnsWording.offerText(course: shown.course.code, openState: shown.openState))
        }
        .alertLook(.obsidianAddOnsOffer)
        .dialogSuppressionToggle(ObsidianFigureAddOnsWording.dontAskAgain, isSuppressed: $dontAskAgain)
        .onChange(of: workspace.obsidianAddOnsOfferRequest?.id) { _, _ in
            dontAskAgain = false
        }
    }

    private var isPresented: Binding<Bool> {
        return Binding(
            get: { return workspace.obsidianAddOnsOfferRequest != nil },
            set: { showing in
                if !showing {
                    workspace.obsidianAddOnsOfferRequest = nil
                }
            }
        )
    }
}

/// "Reopen Obsidian to show diagrams and graphs?" (#495) — asked when the
/// answer is yes, the course needs add-ons it lacks, and the course is open
/// in Obsidian. Nothing is written into an open course (plan review S3):
/// Obsidian keeps its list of add-ons in memory and writes it back whole, so
/// an add-on written under it would be dropped. Reopen closes Obsidian first.
private struct ObsidianReopenAlert: ViewModifier {

    // MARK: - Stored properties

    @Environment(WorkspaceModel.self) var workspace

    // MARK: - Functions

    func body(content: Content) -> some View {
        content.alert(
            ObsidianFigureAddOnsWording.reopenTitle,
            isPresented: isPresented,
            presenting: workspace.obsidianReopenRequest
        ) { shown in
            Button(ObsidianFigureAddOnsWording.reopen) {
                Task { @MainActor in
                    await workspace.answerObsidianReopen(shown, reopen: true)
                }
            }
            Button(ObsidianFigureAddOnsWording.later, role: .cancel) {
                Task { @MainActor in
                    await workspace.answerObsidianReopen(shown, reopen: false)
                }
            }
            .keyboardShortcut(.cancelAction)
        } message: { shown in
            Text(ObsidianFigureAddOnsWording.filling(ObsidianFigureAddOnsWording.reopenMessage, course: shown.course.code))
        }
        .alertLook(.reopenObsidian)
    }

    private var isPresented: Binding<Bool> {
        return Binding(
            get: { return workspace.obsidianReopenRequest != nil },
            set: { showing in
                if !showing {
                    workspace.obsidianReopenRequest = nil
                }
            }
        )
    }
}

/// "Close Obsidian to open {course}?" (#995, D21, Russell's ruling Q13 on
/// #975): Obsidian is running and has never seen the course, and it can add
/// a course to its list only while it is closed. Plantoir never closes it
/// unasked, and the button that goes ahead says that it closes Obsidian —
/// the same shape as the rename's "Close Obsidian and Rename".
private struct ObsidianClosingAlert: ViewModifier {

    // MARK: - Stored properties

    @Environment(WorkspaceModel.self) var workspace

    // MARK: - Functions

    func body(content: Content) -> some View {
        content.alert(
            ObsidianClosingWording.titleText(course: workspace.obsidianClosingRequest?.course.code ?? ""),
            isPresented: isPresented,
            presenting: workspace.obsidianClosingRequest
        ) { shown in
            Button(ObsidianClosingWording.closeAndOpen) {
                Task { @MainActor in
                    await workspace.answerObsidianClosing(shown, closeObsidian: true)
                }
            }
            Button(ObsidianClosingWording.cancel, role: .cancel) {
                Task { @MainActor in
                    await workspace.answerObsidianClosing(shown, closeObsidian: false)
                }
            }
            // Escape always cancels (#987's rule for every question).
            .keyboardShortcut(.cancelAction)
        } message: { shown in
            Text(ObsidianClosingWording.messageText(course: shown.course.code))
        }
        .alertLook(.closeObsidianToOpen)
    }

    private var isPresented: Binding<Bool> {
        return Binding(
            get: { return workspace.obsidianClosingRequest != nil },
            set: { showing in
                if !showing {
                    workspace.obsidianClosingRequest = nil
                }
            }
        )
    }
}

/// "Waiting for Obsidian to close" and "Could not open {course} in
/// Obsidian" (#1008, prototype page four, drawings 33b and 33a). The sheet
/// goes by itself once Obsidian has closed.
private struct ObsidianWaitingPresenter: ViewModifier {

    // MARK: - Stored properties

    @Environment(WorkspaceModel.self) var workspace

    // MARK: - Computed properties

    private var waitingRequest: Binding<ObsidianClosingRequest?> {
        return Binding(
            get: { return workspace.obsidianWaitingRequest },
            set: { request in
                if request == nil {
                    workspace.cancelWaitingForObsidian()
                }
            }
        )
    }

    private var isNotAddedPresented: Binding<Bool> {
        return Binding(
            get: { return workspace.obsidianNotAddedRequest != nil },
            set: { showing in
                if !showing {
                    workspace.obsidianNotAddedRequest = nil
                }
            }
        )
    }

    // MARK: - Functions

    func body(content: Content) -> some View {
        content
            .sheet(item: waitingRequest) { request in
                ObsidianWaitingSheet(courseCode: request.course.code) {
                    workspace.cancelWaitingForObsidian()
                }
            }
            .alert(
                ObsidianClosingWording.filling(
                    ObsidianWaitingWording.couldNotOpenTitle,
                    course: workspace.obsidianNotAddedRequest?.opening.course.code ?? ""
                ),
                isPresented: isNotAddedPresented,
                presenting: workspace.obsidianNotAddedRequest
            ) { shown in
                Button(ObsidianWaitingWording.tryAgain) {
                    Task { @MainActor in
                        await workspace.answerObsidianNotAdded(shown, tryAgain: true)
                    }
                }
                .keyboardShortcut(.defaultAction)
                Button(ObsidianWaitingWording.cancel, role: .cancel) {
                    Task { @MainActor in
                        await workspace.answerObsidianNotAdded(shown, tryAgain: false)
                    }
                }
                .keyboardShortcut(.cancelAction)
            } message: { shown in
                Text(ObsidianWaitingWording.couldNotOpenText(course: shown.opening.course.code))
            }
            .alertLook(.couldNotOpenInObsidian)
    }
}

/// The spinner a restored window shows while its folder claim resolves.
/// Named (#993, D18): a bare spinner gave VoiceOver nothing to say.
struct RestoringFolderPlaceholder: View {

    // MARK: - Body

    var body: some View {
        ProgressView()
            .controlSize(.small)
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .accessibilityLabel(Text(AccessibilityNames.openingFolder))
            .accessibilityIdentifier("restoringFolderPlaceholder")
    }
}
