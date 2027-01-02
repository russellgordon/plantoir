import AppKit
import SwiftUI

/// The "Courses & Clubs" sidebar: each course expands to show its
/// sections, with the add/remove/filter bar macOS lists conventionally
/// carry along their bottom edge.
struct SidebarView: View {

    // MARK: - Stored properties

    @Environment(WorkspaceModel.self) var workspace

    /// Opens the assistant, which is a window of its own rather than a sheet.
    @Environment(\.openWindow) var openWindow

    /// The courses list's accessibility identifier, named here because
    /// `SidebarReturnKey` looks for it to decide whether Return belongs to
    /// this list. Two spellings of it would be two features, one of which
    /// silently does nothing.
    static let listIdentifier: String = "coursesSidebar"

    /// Watches for Return, which SwiftUI cannot see here — the type says
    /// why.
    @State var returnKey: SidebarReturnKey = SidebarReturnKey()

    /// A failure while archiving, shown as an alert.
    @State var removalProblem: String?

    /// The title of the alert that says `removalProblem` (#1092: Obsidian
    /// not closing has its own).
    @State var removalProblemTitle: String = "Could not remove"

    /// The footer's height, growing with the system text size so the bar
    /// and the path bar opposite it stay the same height.
    @ScaledMetric(relativeTo: .body) var scaledFooterHeight: CGFloat = WindowChrome.footerHeight

    // The Archived group and the course disclosure triangles keep their
    // open/closed state on the WINDOW's model, not view-locally: the
    // window remembers them with its folder, so a restored window shows
    // the same courses unfolded that were being worked on.

    /// The course "Add Section…" was chosen on, while its sheet is up.
    @State var addSectionCourse: Course?

    /// Why "Add Section…" refused at the click (#458), shown as an alert.
    @State var addSectionRefusal: String?

    /// The course a "Keep a Copy for Reference…" sheet is open for.
    @State var keepACopyCourse: Course?

    /// The course a "Copy a Page from This Course…" sheet is open for.
    ///
    /// Any course — live or kept for reference. It is the SOURCE, and the
    /// sheet only ever reads it: a reference course is kept to be read, so
    /// copying a page OUT of one is the point of having it rather than an
    /// exception to its being frozen.
    @State var copyPageCourse: Course?


    /// The section "Schedule Deploy…" or "Change Deploy Time…" was chosen
    /// on, while its sheet is up.
    @State var scheduleRequest: ScheduledDeployRequest?

    /// The section "Get Ready for the Start of the Year…" (or its undo) was
    /// chosen on, while its sheet is up (#96).
    @State var startOfYearRequest: StartOfYearRequest?

    /// The links checklist opened from the section's menu (#379), so Not Now
    /// is not a one-way door.
    @State var linksChecklistFromTheMenu: LinksChecklistSheetModel?

    /// Bumped whenever a deploy is scheduled or cancelled. The rows read
    /// the waiting deploys' files rather than a stored list, and nothing about
    /// a file is observable, so this is what tells the
    /// sidebar its answer has gone stale.
    @State var scheduleGeneration: Int = 0

    /// Why a scheduled deploy could not be cancelled, shown as an alert.
    @State var scheduleProblem: String?

    /// Why a Claude session could not be started, shown as an alert.
    @State var claudeProblem: String?

    /// Why a Codex session could not be started, shown as an alert.
    ///
    /// A second property rather than one shared "outside assistant" one,
    /// because the alert TITLE names the assistant, and a teacher who has both
    /// installed should be told which of them did not open.
    @State var codexProblem: String?

    /// Why a GitHub Copilot session could not be started (#783), for the
    /// same reason Codex has its own.
    @State var copilotProblem: String?

    /// Why a Revise item refused at the click (#458) — a Claude, Codex or GitHub Copilot session open
    /// on the course elsewhere, or the in-app assistant open on it — shown
    /// as an alert.
    @State var reviseRefusal: WorkspaceModel.ReviseRefusal?

    // MARK: - Body

    var body: some View {
        @Bindable var workspace = workspace

        // Read HERE, in the sidebar's own body, and handed to each row as a
        // plain `Bool`. The rows a `List` builds are lazy, so keeping the
        // dependency on the model at this level — where the body is plainly
        // re-evaluated — leaves nothing about the redraw to work out.
        let renamingCourseCode: String? = workspace.renamingCourseCode

        VStack(spacing: 0) {
            List(selection: $workspace.selection) {
                Section("Courses & Clubs") {
                    ForEach(workspace.teachingCourses) { course in
                        DisclosureGroup(isExpanded: expansionBinding(for: course.code)) {
                            ForEach(course.sectionNumbers, id: \.self) { sectionNumber in
                                // Asked of launchd during the row's render,
                                // not kept as a note of ours: the teacher can
                                // delete the agent themselves, and a clock
                                // promising a deploy that will never happen is
                                // worse than no clock. `scheduleGeneration`
                                // makes the row read it again after a change.
                                let scheduledFor: Date? = scheduledDeployTime(
                                    courseCode: course.code,
                                    sectionNumber: sectionNumber,
                                    generation: scheduleGeneration
                                )
                                // Read from disk during the row's render, the
                                // same way the clock is asked of launchd: a
                                // teacher who fixes the problem or dismisses
                                // the notice should see the badge go without
                                // the sidebar being rebuilt.
                                //
                                // The counter is the WATCHER's, which is what
                                // makes this badge and the section's own band
                                // move together in both directions: it moves
                                // when a run finishes (the folder changed) as
                                // well as when the teacher dismisses a notice.
                                let stoppedPublish: ScheduledPublishOutcome.Stopped? =
                                    stoppedPublishBadge(
                                        courseCode: course.code,
                                        sectionNumber: sectionNumber,
                                        generation: ScheduledPublishWatcher.shared.generation
                                    )
                                // From memory: the store reads the records
                                // at the moments listed on the list (#717).
                                let hasProblems: Bool = sectionHasProblems(
                                    courseCode: course.code, sectionNumber: sectionNumber
                                )
                                sectionRowLabel(
                                    course: course,
                                    sectionNumber: sectionNumber,
                                    scheduledFor: scheduledFor,
                                    stoppedPublish: stoppedPublish,
                                    hasProblems: hasProblems
                                )
                                    .tag(SidebarSelection.section(course.code, sectionNumber))
                                    .accessibilityIdentifier("sidebar-\(course.code)-section\(sectionNumber)")
                                    .contextMenu {
                                        // While the folder's drive is not
                                        // connected (#1068, ruling 225.5), only
                                        // what needs nothing from the folder.
                                        if workspace.folderIsAway {
                                            deployedFolderItems(course: course, sectionNumber: sectionNumber, row: SidebarSelection.section(course.code, sectionNumber))
                                        } else {
                                            sectionRowMenu(course: course, sectionNumber: sectionNumber, scheduledFor: scheduledFor)
                                        }
                                    }
                            }
                        } label: {
                            // Read the busy state HERE, during the row's
                            // render: the registries are observable, so
                            // the row redraws — menu included — the
                            // moment a preview or publish starts or
                            // stops. Reading it only inside the menu
                            // closure left the menu showing the state
                            // from whenever the row last drew.
                            let busyReason: String? = busyReason(for: course)
                            // Rename and Add Section… wait for a Claude or
                            // Codex session open on the course as well (#458);
                            // Keep a Copy only reads it, so it does not.
                            let structuralReason: String? = structuralHoldReason(for: course)
                            // An Undo or Redo moving any part of the course
                            // (#899 u7-12b), read here for the same reason.
                            let undoing: Bool = workspace.isBeingUndone(course.code)
                            CourseRowLabel(
                                course: course,
                                isBeingRenamed: renamingCourseCode == course.code,
                                isBeingCopied: workspace.isBeingCopied(course.code),
                                isRenamingAFolder: workspace.isRenamingAFolder(course.code),
                                renamingTo: workspace.courseRenameTarget(course.code),
                                plansStillOpen: PlanShareWatcher.shared.courseRowMark(for: course),
                                sectionsWork: sectionsWork(of: course)
                            )
                                .tag(SidebarSelection.course(course.code))
                                .accessibilityIdentifier("sidebar-\(course.code)")
                                .contextMenu {
                                    if !workspace.folderIsAway {
                                        courseRowMenu(course: course, busyReason: busyReason, structuralReason: structuralReason, undoing: undoing)
                                    }
                                }
                        }
                    }
                }

                referenceCoursesSection

                if !workspace.backupItems.isEmpty {
                    // Saved copies of whole courses, above Archived: these
                    // are safety nets the teacher made on purpose, not
                    // things put away.
                    Section(isExpanded: $workspace.isShowingBackups) {
                        // Every backup at once, and a way to delete several
                        // (#242). First, so it is found before
                        // the list it summarises.
                        Label("All Backups", systemImage: "square.stack.3d.up")
                            .tag(SidebarSelection.allBackups)
                            .accessibilityIdentifier("allBackups")
                        ForEach(workspace.backupItems) { item in
                            Label(item.title, systemImage: item.symbolName)
                                .help(backupHelp(for: item))
                                .tag(SidebarSelection.backup(item.id))
                                .accessibilityIdentifier("backup-\(item.id)")
                                .contextMenu {
                                    // Nothing here can be used while the folder's drive is not
                                    // connected (#1068, ruling 225.5).
                                    if !workspace.folderIsAway {
                                        // Left out, not dimmed, while it must wait (#1014).
                                        if !workspace.restoreOfABackupWaits(item.courseCode) {
                                            Button("Restore…", systemImage: "arrow.uturn.backward") {
                                                select(SidebarSelection.backup(item.id))
                                                workspace.whenTheFolderIsThere {
                                                    workspace.backupRestoreRequest = item
                                                }
                                            }
                                        }
                                        // The Import sheet, with this zip already
                                        // chosen (#572): the same door, not a
                                        // fourth one.
                                        Button(ReferenceImportWording.importForReferenceMenuItem, systemImage: "books.vertical") {
                                            select(SidebarSelection.backup(item.id))
                                            workspace.whenTheFolderIsThere {
                                                workspace.referenceImportRequest = ReferenceImportRequest(folderURL: item.fileURL)
                                            }
                                        }
                                        .accessibilityIdentifier("importBackupForReference-\(item.id)")
                                        Button("Show in Finder", systemImage: "finder") {
                                            select(SidebarSelection.backup(item.id))
                                            workspace.whenTheFolderIsThere {
                                                NSWorkspace.shared.activateFileViewerSelecting([item.fileURL])
                                            }
                                        }
                                        Divider()
                                        Button("Delete Backup", systemImage: "trash", role: .destructive) {
                                            select(SidebarSelection.backup(item.id))
                                            workspace.whenTheFolderIsThere {
                                                workspace.requestDeleteBackup(item)
                                            }
                                        }
                                    }
                                }
                        }
                    } header: {
                        Text("Backups")
                            .accessibilityIdentifier("backupsGroup")
                    }
                }

                if !workspace.archivedItems.isEmpty {
                    // A collapsible section header, the way Finder's
                    // "Locations" behaves: the chevron appears on hover, and
                    // the rows beneath read like any other sidebar row.
                    Section(isExpanded: $workspace.isShowingArchived) {
                        ForEach(workspace.archivedRows) { row in
                            switch row {
                            case .item(let item):
                                archivedRow(item)
                            case .group(let group):
                                archivedGroupRow(group)
                            }
                        }
                    } header: {
                        Text("Archived")
                            .accessibilityIdentifier("archivedGroup")
                    }
                }
            }
            .listStyle(.sidebar)
            .accessibilityIdentifier(SidebarView.listIdentifier)
            // Delete asks to remove the selected row, through the menu
            // item's own rule and closure (#457, the HIG sweep).
            .onDeleteCommand(perform: deleteCommand)
            // Return renames the selected course, as it does in Finder, and
            // opens Rename Group… on a selected group (ruling 213.8).
            // `.onKeyPress(.return)` was tried here first and is never
            // called — see `SidebarReturnKey` for what actually happens to
            // the key and why the menu item has no shortcut.
            .background(WindowAccessor { window in
                returnKey.window = window
            })
            .onAppear {
                returnKey.start {
                    return beginRenamingFromTheKeyboard()
                }
            }
            .onDisappear {
                returnKey.stop()
            }
            // Each section's record of its problems (#717), for the warning
            // on its row: read when the folder and its courses are shown,
            // when a run in this app prints that a record changed, when the
            // scheduled-deploy watcher moves, and when Plantoir comes to the
            // front (the MCP server's builds, a terminal's). Never from a
            // row's render, which reads memory only.
            .task(id: workspace.workspaceURL) {
                reloadEveryProblemsRecord()
            }
            .onChange(of: workspace.courses.count) {
                reloadEveryProblemsRecord()
            }
            .onChange(of: SectionProblems.shared.markersArrived) {
                reloadEveryProblemsRecord()
            }
            .onChange(of: ScheduledPublishWatcher.shared.generation) {
                reloadEveryProblemsRecord()
            }
            .onReceive(NotificationCenter.default.publisher(for: NSApplication.didBecomeActiveNotification)) { _ in
                reloadEveryProblemsRecord()
            }
            .onChange(of: workspace.expandedCourseCodes) {
                WorkspaceModel.rememberOpenFolders()
            }
            .onChange(of: workspace.isShowingArchived) {
                WorkspaceModel.rememberOpenFolders()
            }
            .onChange(of: workspace.isShowingBackups) {
                WorkspaceModel.rememberOpenFolders()
            }
            .onChange(of: workspace.selection) {
                WorkspaceModel.rememberOpenFolders()
                // Clicking a row moves the keyboard to the sidebar, the way
                // a source list behaves everywhere else on this platform.
                //
                // Deferred one turn, and that deferral papers over a FOCUS
                // RACE rather than fixing one: the detail pane rebuilds for
                // the newly selected course and its first text field takes
                // SwiftUI's initial focus on the way up, so this waits for
                // that to land and then takes the keyboard back. It is a
                // Task on the main actor rather than a main-queue block only
                // because that is the house style — the two run at the same
                // point, and the race is unchanged (never `Task.immediate`,
                // which runs inline and would lose to the detail pane).
                //
                // The race has a second loser, measured in #293: a rename
                // field opened in the SAME turn as a selection change takes
                // focus first and then loses it to this, and with the app
                // active it commits the unchanged code and closes (2 of 2
                // runs with the test host frontmost; 4 of 4 passed with it
                // in the background). The trace was the rename test's own
                // selection-then-open in one turn. No teacher path does both
                // in one turn — a click and the Return or menu item that
                // opens the field are separate events — so the test was
                // changed rather than this.
                Task { @MainActor in
                    returnKey.focusTheCoursesList()
                }
            }
            .overlay {
                if showsNoFilterMatches {
                    ContentUnavailableView {
                        Label("No Matches", systemImage: "magnifyingglass")
                    } description: {
                        Text("No course or club matches “\(workspace.filterText)”.")
                    }
                    .accessibilityIdentifier("noFilterMatchesMessage")
                }
            }

            // The one line the background warm-up ever shows (bundle B): no
            // window, no progress bar, nothing to press. It goes when the
            // builder is ready, or when getting it ready did not work out —
            // then the first preview does it the old way, saying nothing here.
            // Not for Get Ready Now, which has its own line where it was
            // pressed (#836).
            if BuilderWarmUp.shared.readiness == .gettingReadyByItself {
                gettingReadyLine
            }

            TipsAtTheFootOfTheSidebar()

            Divider()

            bottomBar
                // What the menu bar's Course and Section menus read (#457).
                // Here rather than on the stack, whose modifier chain is
                // already as long as the type checker will take.
                .focusedSceneValue(\.sidebarMenu, menuCommands)
                .onChange(of: workspace.sidebarCommandRequest) { _, _ in
                    takeASidebarCommand()
                }
        }
        .alert(
            workspace.removalRequest?.title ?? "",
            isPresented: removalRequestIsPresented,
            presenting: workspace.removalRequest
        ) { request in
            Button(ScheduledDeployCleanup.removeCourseObsidianButton, role: .destructive) {
                Task {
                    showWhatARemovalDid(
                        await workspace.removeClosingObsidian(request, showAgain: showWhatARemovalDid)
                    )
                }
            }
            Button("Cancel", role: .cancel) {
            }
            .keyboardShortcut(.cancelAction)
        } message: { request in
            Text(request.message)
        }
        .alertLook(.closeObsidianAndRemoveCourse)
        // #899 U6a: after an Undo that left one section's website showing
        // what was undone (Russell's words, 2026-12-12, round 6 Q3). Deploy
        // is the default (Return), Cancel answers Esc (HIG Alerts).
        .alert(
            workspace.deployOfferAfterAnUndo?.title ?? "",
            isPresented: deployOfferIsPresented,
            presenting: workspace.deployOfferAfterAnUndo
        ) { offer in
            Button(UndoDeployOffer.deployButton) {
                workspace.answerTheDeployOffer(offer, deploy: true)
            }
            .keyboardShortcut(.defaultAction)
            Button(UndoDeployOffer.cancelButton, role: .cancel) {
                workspace.answerTheDeployOffer(offer, deploy: false)
            }
            .keyboardShortcut(.cancelAction)
        } message: { offer in
            Text(offer.message)
        }
        .alertLook(.deployAfterAnUndo)
        // A backup made for ONE section offers that section and the whole
        // course (#897 C); no button is the default (R43-83).
        .factsQuestionSheet(item: backupRestoreQuestionShown) { (asked: BackupRestoreQuestion) in
            FactsQuestionSheet(
                question: asked.question,
                identifier: "restoreBackup",
                // The restore starts BEFORE the request is cleared, so the
                // backup is never out of use between the two (#1063).
                otherGoAhead: {
                    workspace.startRestoring(asked.item, section: nil)
                    workspace.backupRestoreRequest = nil
                },
                helpPage: .backups,
                goAhead: {
                    workspace.startRestoring(asked.item, section: asked.section)
                    workspace.backupRestoreRequest = nil
                },
                cancel: {
                    workspace.backupRestoreRequest = nil
                }
            )
        }
        // Delete Backup asks nothing: the backup goes to the Trash as one
        // Undo step (#899 U5b). Only a drive with no Trash asks, and
        // says why Undo cannot bring it back (ruling 281.4).
        .alert(
            BackupDeleteWording.noTrashTitle(fileName: workspace.backupDeleteForGoodRequest?.fileURL.lastPathComponent ?? ""),
            isPresented: backupDeleteForGoodRequestIsPresented,
            presenting: workspace.backupDeleteForGoodRequest
        ) { item in
            // Plain, not destructive: the teacher chose Delete Backup (HIG,
            // Alerts: the destructive style is for an action people didn't
            // deliberately choose).
            Button(BackupDeleteWording.noTrashDelete) {
                workspace.deleteBackupForGood(item)
            }
            Button(BackupDeleteWording.noTrashCancel, role: .cancel) {
            }
            .keyboardShortcut(.cancelAction)
        } message: { _ in
            Text(BackupDeleteWording.noTrashForOneBackup)
        }
        .alertLook(.deleteABackupForGood)
        // Delete Archive asks nothing: the archive goes to the Trash as one
        // Undo step (#899 U5c). Only a drive with no Trash asks, and
        // says why Undo cannot bring them back (rulings 277 and 281.4),
        // with a plain Delete (HIG, Alerts).
        .alert(
            workspace.archiveDeleteForGoodRequest?.questionTitle ?? BackupDeleteWording.noTrashTitle(fileName: ""),
            isPresented: archiveDeleteForGoodRequestIsPresented,
            presenting: workspace.archiveDeleteForGoodRequest
        ) { asked in
            Button(BackupDeleteWording.noTrashDelete) {
                workspace.deleteArchivesForGood(asked)
            }
            Button(BackupDeleteWording.noTrashCancel, role: .cancel) {
            }
            .keyboardShortcut(.cancelAction)
        } message: { asked in
            Text(asked.questionMessage)
        }
        .alertLook(.deleteAnArchiveForGood)
        .alert(workspace.backupProblemTitle, isPresented: backupProblemBinding) {
            // When the alert tells of files a restore set aside, Show in
            // Finder sits beside OK (#873 R3m, Russell's rulings 3 and 8 of
            // 2026-12-07), as on the kept-file notice
            // (SectionDetailView's .notice): OK is the default, on the
            // trailing side, since the alert is informational; either closes
            // it. The folders are read here, when the alert is drawn, never
            // from the model after the closing has cleared them.
            //
            // When it tells of another computer's unfinished restore, Check
            // Again sits beside OK in the same way (#873 R10m, Russell's
            // ruling 10 of 2026-12-07). Its action only marks the alert; the
            // closing that follows (backupProblemBinding's set(false)) looks
            // again, so what the look says is not cleared by the closing.
            let setAsideFolders: [URL] = workspace.setAsideFoldersShown
            if workspace.showsSetAsideFolderButton || workspace.offersCheckAgain {
                Button("OK") {
                    workspace.backupProblem = nil
                }
                .keyboardShortcut(.defaultAction)
                if workspace.showsSetAsideFolderButton {
                    Button(RestoreWholeCourseWording.showSetAsideFolderButton) {
                        workspace.backupProblem = nil
                        FolderActions.showSetAsideFolders(setAsideFolders)
                    }
                }
                if workspace.offersCheckAgain {
                    Button(RestoreWholeCourseWording.checkAgainButton) {
                        workspace.checkAgainWhenTheAlertCloses()
                    }
                }
            } else {
                Button("OK") {
                    workspace.backupProblem = nil
                }
            }
        } message: {
            Text(workspace.backupProblem ?? "")
        }
        .alertLook(
            .backUpFailed,
            .courseWasRestored,
            .sectionWasRestored,
            .sectionCameBackFromArchived,
            .courseOrSectionNotRestored,
            .restoreDidNotFinish,
            .folderInTheWayOfARestore,
            .backupCouldNotBeOpened,
            .backupsNotDeleted,
            .archiveNotDeleted
        )
        // A restore from Backups that could not find some pictures shows
        // them in a dialog of their own, one row each (#785 pm-3), never in
        // the backup alert's sentence. OK closes it.
        .sheet(item: $workspace.picturesMissingAfterARestore) { (report: PicturesMissingReport) in
            PicturesMissingSheet(report: report, close: {
                workspace.picturesMissingAfterARestore = nil
            })
        }
        .alert("Could not restore", isPresented: restoreProblemBinding) {
            Button("OK") {
                workspace.restoreProblem = nil
            }
        } message: {
            Text(workspace.restoreProblem ?? "")
        }
        .alertLook(.couldNotRestore)
        .alert(removalProblemTitle, isPresented: removalProblemBinding) {
            Button("OK") {
                removalProblem = nil
            }
        } message: {
            Text(removalProblem ?? "")
        }
        .alertLook(.couldNotRemove)
        .modifier(OutsideAgentAlerts(
            claudeProblem: $claudeProblem, codexProblem: $codexProblem, copilotProblem: $copilotProblem,
            reviseRefusal: $reviseRefusal
        ))
        .modifier(OutsideSessionHolds(workspace: workspace, addSectionRefusal: $addSectionRefusal))
        .sheet(item: $keepACopyCourse) { course in
            KeepACopyForReferenceSheet(course: course) { folderName in
                workspace.reloadCourses()
                workspace.isShowingReferenceCourses = true
                workspace.selection = SidebarSelection.course(folderName)
            }
        }
        // Importing last year's courses starts with a folder chooser, and the
        // sheet that follows it sits here rather than in the window's own
        // view because it is the same act as "Keep a Copy for Reference…"
        // above, from a different source. It is also a second `.fileImporter`
        // in the app, and two of them on one view is a shape SwiftUI has been
        // known to present only the first of — so this one lives on its own
        // view, which the window's folder chooser does too.
        .modifier(ImportCoursesForReferencePresenter())
        // The groups on the reference shelf (#572, third piece).
        .modifier(ReferenceGroupPresenter())
        .sheet(isPresented: schoolYearSheetIsPresented) {
            if let course = schoolYearCourse {
                SetSchoolYearSheet(course: course) {
                    workspace.reloadCourses()
                }
            }
        }
        .sheet(item: $copyPageCourse) { course in
            CopyPageSheet(source: course)
        }
        .sheet(item: $addSectionCourse) { course in
            AddSectionSheet(course: course) { sectionNumber in
                workspace.reloadCourses()
                workspace.selection = SidebarSelection.section(course.code, sectionNumber)
            }
        }
        .sheet(item: $linksChecklistFromTheMenu) { model in
            LinksChecklistSheet(model: model)
        }
        .sheet(item: $startOfYearRequest) { request in
            if let workspaceURL = workspace.workspaceURL {
                StartOfYearSheet(model: StartOfYearSheetModel(
                    course: request.course,
                    sectionNumber: request.sectionNumber,
                    workspaceURL: workspaceURL,
                    windowsVerbs: { return workspace.sectionVerbs() }
                ))
            }
        }
        .sheet(item: $scheduleRequest) { request in
            if let workspaceURL = workspace.workspaceURL {
                ScheduleDeploySheet(request: request, workspaceURL: workspaceURL, onScheduled: {
                    scheduleGeneration += 1
                })
            }
        }
        .alert("Could not change the scheduled deploy", isPresented: scheduleProblemBinding) {
            Button("OK") {
                scheduleProblem = nil
            }
        } message: {
            Text(scheduleProblem ?? "")
        }
        .alertLook(.scheduledDeployNotChanged)
        .modifier(CourseRenameAlerts(workspace: workspace))
    }



    /// Whether this section has a stopped scheduled publish to warn about.
    ///
    /// `generation` is unused inside and that is the point: naming it as an
    /// argument is what makes SwiftUI re-read the disk when it changes, which
    /// is how the badge disappears the moment the teacher dismisses the notice
    /// in the section view. `scheduledDeployTime` beside it takes one for the
    /// identical reason.
    func stoppedPublishBadge(
        courseCode: String,
        sectionNumber: Int,
        generation: Int
    ) -> ScheduledPublishOutcome.Stopped? {
        // THIS working folder's record only (#237): the same section in
        // another working folder keeps its own, and its failure is not this
        // folder's to show.
        guard let workingFolderURL = workspace.workspaceURL else {
            return nil
        }
        let outcome: ScheduledPublishOutcome.Stopped? = ScheduledPublishOutcome.stopped(
            inHomeFolder: ScheduledDeploy.homeForScheduledNotes,
            course: courseCode,
            section: sectionNumber,
            workingFolder: workingFolderURL
        )
        // Only a failure earns a badge. A success is news rather than a
        // problem, and a badge beside every section that published fine
        // overnight is a badge nobody reads by Wednesday. The sentence inside
        // the section still says so.
        guard let outcome, outcome.kind.needsAttention else {
            return nil
        }
        return outcome
    }

    /// Every section's record of its problems, read again (#717).
    func reloadEveryProblemsRecord() {
        guard let folder = workspace.workspaceURL else {
            return
        }
        SectionProblems.shared.reloadAll(folder: folder, courses: workspace.courses)
        // A deploy that ran with Plantoir closed is checked now (#1233).
        if !workspace.folderIsAway && !workspace.folderIsGettingReady {
            WebsiteChecks.shared.startTheOwed(folder: folder, courses: workspace.courses)
        }
    }

    /// Whether a section's last build found any problem — from memory.
    func sectionHasProblems(courseCode: String, sectionNumber: Int) -> Bool {
        guard let folder = workspace.workspaceURL else {
            return false
        }
        return SectionProblems.shared.hasProblems(folder: folder, courseCode: courseCode, sectionNumber: sectionNumber)
    }

    /// A section's row, with the ONE mark it shows at its trailing edge
    /// (#1089, `sidebarRowMarks`): which one is `SectionRowMark.mark(for:)`'s
    /// to say, from what is happening to the section now.
    ///
    /// The marks are here rather than only inside the section because a
    /// teacher who has clicked away, or who does not know which section's
    /// deploy failed, finds the right one by its row.
    ///
    /// The mark's place is always kept, at the size of the widest one, and
    /// the mark is laid over it: so neither the row's height nor the room
    /// its name has changes as marks come and go.
    func sectionRowLabel(
        course: Course,
        sectionNumber: Int,
        scheduledFor: Date?,
        stoppedPublish: ScheduledPublishOutcome.Stopped? = nil,
        hasProblems: Bool = false,
        systemImage: String = "doc.richtext"
    ) -> some View {
        var mark: SectionRowMark?
        if let folder = workspace.workspaceURL {
            mark = SectionRowMark.mark(for: SectionRowFacts.all(
                folder: folder,
                course: course,
                sectionNumber: sectionNumber,
                stoppedDeploy: stoppedPublish,
                problems: hasProblems,
                setForLater: scheduledFor,
                visits: SectionVisits.shared
            ))
        }
        return SectionRowLabel(
            sectionNumber: sectionNumber,
            systemImage: systemImage,
            mark: mark,
            help: SidebarView.markHelp(mark, hasProblems: hasProblems),
            markIdentifier: SidebarView.markIdentifier(
                mark, courseCode: course.code, sectionNumber: sectionNumber
            )
        )
    }

    /// The spinner's words on a course whose sections are folded away, or
    /// nil (#1089, `sidebarRowMarks.courseRow`).
    func sectionsWork(of course: Course) -> String? {
        guard let folder = workspace.workspaceURL else {
            return nil
        }
        var marks: [SectionRowMark?] = []
        for sectionNumber in course.sectionNumbers {
            marks.append(SectionRowMark.mark(for: SectionRowFacts.activity(
                folder: folder, courseCode: course.code, sectionNumber: sectionNumber
            )))
        }
        let isFolded: Bool = !workspace.expandedCourseCodes.contains(course.code)
        guard let mark = SectionRowMark.courseMark(isFolded: isFolded, sections: marks) else {
            return nil
        }
        return SectionRowMarkWording.work(mark)
    }

    /// How big the footer's +/- targets are. Named so a test can check the
    /// buttons really are this size on screen.
    static let footerButtonSize: CGSize = CGSize(width: 26, height: 24)

    /// The glyph and its target at the SYSTEM text size, scaled from the
    /// base sizes above. A fixed point size ignores Accessibility ▸ Display
    /// ▸ Text size entirely, which would leave someone who enlarges text
    /// with the same small target they had before.
    @ScaledMetric(relativeTo: .body) var scaledGlyphSize: CGFloat = SidebarView.footerGlyphSize
    @ScaledMetric(relativeTo: .body) var scaledButtonWidth: CGFloat = SidebarView.footerButtonSize.width
    @ScaledMetric(relativeTo: .body) var scaledButtonHeight: CGFloat = SidebarView.footerButtonSize.height

    /// How large the +/- glyphs are drawn. SwiftUI's default renders these a
    /// little smaller than the same buttons elsewhere on the system — Xcode's
    /// list footers, for one — so the size is stated rather than inherited.
    static let footerGlyphSize: CGFloat = 15

    /// The background warm-up's status line (`builderWarmUp.wording.statusLine`).
    var gettingReadyLine: some View {
        HStack(spacing: 6) {
            ProgressView()
                .controlSize(.small)
            Text(BuilderWarmUp.statusLine)
                .font(.caption)
                .foregroundStyle(.secondary)
                .lineLimit(2)
            Spacer(minLength: 0)
        }
        .padding(.horizontal, 10)
        .padding(.vertical, 6)
        .accessibilityElement(children: .combine)
        .accessibilityIdentifier("builderWarmUpStatusLine")
    }

    /// Add, remove, and filter — the standard macOS list footer.
    var bottomBar: some View {
        @Bindable var workspace = workspace

        return HStack(spacing: 0) {
            // A bare glyph is a tiny target — the minus is barely a few
            // pixels tall. The frame gives each button a real area and
            // contentShape makes the whole of it clickable.
            //
            // Both must be INSIDE the button's label: applied to the button
            // itself, contentShape only reshapes bounds that are already
            // just the glyph, which is why it appeared to do nothing.
            Button {
                workspace.whenTheFolderIsThere {
                    workspace.isShowingNewCourseWizard = true
                }
            } label: {
                Label("Add Course or Club", systemImage: "plus")
                    .labelStyle(.iconOnly)
                    .font(.system(size: scaledGlyphSize))
                    .frame(width: scaledButtonWidth, height: scaledButtonHeight)
                    .contentShape(Rectangle())
            }
            .buttonStyle(.borderless)
            // Greyed while the folder's tools are being copied, or that copy
            // failed (#476), with the reason as its help; the creator refuses
            // too, before anything is written, for every other way in.
            .disabled(workspace.folderIsGettingReady || workspace.folderIsAway)
            .help(workspace.folderReadinessReason ?? "Add a course or club")
            .accessibilityIdentifier("addCourseButton")
            .tipPlace(.newToPlantoir, isReady: !workspace.folderIsGettingReady, edge: .top)

            Button {
                // Through the menu item's own rule and closure (#457, the
                // HIG sweep's review): the − button, the Delete key and
                // Course ▸ / Section ▸ Remove… are one command.
                if workspace.selectedRowIsInTheList,
                   let item = SubjectMenuRules.minusButtonItem(for: menuCommands.situation.row) {
                    performFromTheKeyboardOrAButton(item)
                }
            } label: {
                Label("Remove Selected", systemImage: "minus")
                    .labelStyle(.iconOnly)
                    .font(.system(size: scaledGlyphSize))
                    .frame(width: scaledButtonWidth, height: scaledButtonHeight)
                    .contentShape(Rectangle())
            }
            .buttonStyle(.borderless)
            // Never enabled when the Remove item it runs is not: not on an
            // archived item (already put away), a backup, a section of a
            // course kept for reference (`interface.whatIsWithheld`), under a
            // sheet, or while the course is being copied (#351). Nor while the
            // filter or a folded heading keeps the row out of the list (#1164).
            .disabled(!SubjectMenuRules.minusButtonIsEnabled(
                menuCommands.situation, rowIsInTheList: workspace.selectedRowIsInTheList
            ))
            // Greyed for the course's materials, it says so (#1257, ruling 384).
            .help(workspace.removeButtonHelp)
            .accessibilityIdentifier("removeSelectedButton")
            .padding(.trailing, 5)

            TextField("Filter", text: $workspace.filterText)
                .borderedTextField()
                .controlSize(.small)
                // Its placeholder is not a name (#993, D18): the same word.
                .accessibilityLabel(Text("Filter"))
                .accessibilityIdentifier("courseFilterField")
        }
        .padding(.horizontal, 8)
        .frame(height: scaledFooterHeight)
    }

    // MARK: - Computed properties

    /// What Delete does, or nil, which dims Edit ▸ Delete too, while the
    /// selected row is not in the list (ruling 213.10, #1164).
    var deleteCommand: (() -> Void)? {
        if !workspace.selectedRowIsInTheList {
            return nil
        }
        return deleteKeyPressed
    }

    /// True when the filter has hidden everything — as against there being
    /// nothing to show in the first place, which the window's own empty
    /// state already explains.
    var showsNoFilterMatches: Bool {
        return SidebarView.showsNoFilterMatches(
            courseCount: workspace.courses.count,
            matchCount: workspace.filteredCourses.count,
            filterText: workspace.filterText
        )
    }

    static func showsNoFilterMatches(courseCount: Int, matchCount: Int, filterText: String) -> Bool {
        if filterText.trimmingCharacters(in: .whitespaces).isEmpty {
            return false
        }
        if courseCount == 0 {
            return false
        }
        return matchCount == 0
    }

    var removalRequestIsPresented: Binding<Bool> {
        return Binding(
            get: { workspace.removalRequest != nil },
            set: { isPresented in
                if !isPresented {
                    workspace.removalRequest = nil
                }
            }
        )
    }

    /// The offer to deploy after an Undo (#899 U6a). The alert closes only
    /// through its two buttons, each of which answers the offer it was
    /// shown with; closing it clears the model and answers nothing, so the
    /// order of the two can never turn Deploy into Cancel.
    var deployOfferIsPresented: Binding<Bool> {
        return Binding(
            get: { workspace.deployOfferAfterAnUndo != nil },
            set: { isPresented in
                if !isPresented {
                    workspace.deployOfferAfterAnUndo = nil
                }
            }
        )
    }

    var restoreProblemBinding: Binding<Bool> {
        return Binding(
            get: { workspace.restoreProblem != nil },
            set: { isPresented in
                if !isPresented {
                    workspace.restoreProblem = nil
                }
            }
        )
    }

    /// The question about the backup waiting to be restored; closing it
    /// clears the request.
    var backupRestoreQuestionShown: Binding<BackupRestoreQuestion?> {
        return Binding(
            get: { workspace.backupRestoreQuestion },
            set: { (shown: BackupRestoreQuestion?) in
                if shown == nil {
                    workspace.backupRestoreRequest = nil
                }
            }
        )
    }

    /// A backup's tooltip: when, and who made it.
    func backupHelp(for item: BackupItem) -> String {
        return item.subtitle(noun: workspace.classNoun(ofCourse: item.courseCode))
    }

    var backupDeleteForGoodRequestIsPresented: Binding<Bool> {
        return Binding(
            get: { workspace.backupDeleteForGoodRequest != nil },
            set: { isPresented in
                if !isPresented {
                    workspace.backupDeleteForGoodRequest = nil
                }
            }
        )
    }

    var archiveDeleteForGoodRequestIsPresented: Binding<Bool> {
        return Binding(
            get: { workspace.archiveDeleteForGoodRequest != nil },
            set: { isPresented in
                if !isPresented {
                    workspace.archiveDeleteForGoodRequest = nil
                }
            }
        )
    }

    var backupProblemBinding: Binding<Bool> {
        return Binding(
            get: { workspace.backupProblem != nil },
            set: { isPresented in
                if !isPresented {
                    workspace.closeBackupProblem()
                }
            }
        )
    }

    var removalProblemBinding: Binding<Bool> {
        return Binding(
            get: { removalProblem != nil },
            set: { isPresented in
                if !isPresented {
                    removalProblem = nil
                }
            }
        )
    }

    var scheduleProblemBinding: Binding<Bool> {
        return Binding(
            get: { scheduleProblem != nil },
            set: { isPresented in
                if !isPresented {
                    scheduleProblem = nil
                }
            }
        )
    }

    // MARK: - Functions

    /// When this section next deploys on its own, or nil when nothing is
    /// scheduled.
    ///
    /// `generation` is not used: it is here so that reading it during the
    /// row's render makes SwiftUI redraw the row when a deploy is
    /// scheduled or cancelled. Without it the clock would appear only
    /// after something else happened to redraw the sidebar.
    func scheduledDeployTime(courseCode: String, sectionNumber: Int, generation: Int) -> Date? {
        _ = generation
        guard let workingFolderURL = workspace.workspaceURL else {
            return nil
        }
        return ScheduledDeploy.nextRun(
            courseCode: courseCode,
            sectionNumber: sectionNumber,
            inWorkingFolder: workingFolderURL
        )
    }

    /// What the mark of a stopped deploy beside a section means, said in full on hover
    /// — and the same sentence again for anyone listening rather than looking.
    ///
    /// Two sentences, one for each of the mark's two shapes (ruling 279): the
    /// deploy failed, or it was never started. More than that, and when, is in
    /// the section itself, which is where the sentence sends them.
    ///
    /// It names no date deliberately. The badge can stand for days if nobody
    /// dismisses it, and a hover that said "on Tuesday" would have to be right
    /// about WHICH Tuesday; the section's own notice carries the date in full.
    static func stoppedPublishTooltip(failed: Bool) -> String {
        return failed ? SectionRowMarkWording.deployFailed : SectionRowMarkWording.deployNotStarted
    }

    /// The one warning's identifier (#772, matching Windows' #734). The
    /// sidebar is one list holding every course, so two courses' Section 1
    /// rows would share an identifier that named the section alone, and a
    /// test that found "the" warning found the first course's. The stopped
    /// deploy's name wins when both apply, so a test can find the stopped
    /// deploy's warning by that name.
    static func warningIdentifier(courseCode: String, sectionNumber: Int, stoppedPublish: Bool) -> String {
        if stoppedPublish {
            return "stoppedPublishBadge-\(courseCode)-section\(sectionNumber)"
        }
        return "problemsBadge-\(courseCode)-section\(sectionNumber)"
    }

    /// The clock's identifier, in the same form and for the same reason
    /// (#772). Windows has no such identifier.
    static func clockIdentifier(courseCode: String, sectionNumber: Int) -> String {
        return "scheduledDeployBadge-\(courseCode)-section\(sectionNumber)"
    }

    /// The one warning's words: each sentence that applies, the stopped
    /// deploy's first (#717, `sectionProblems.sectionMarker`).
    /// `stoppedDeployFailed` is nil when no scheduled deploy stopped.
    static func warningTooltip(stoppedDeployFailed: Bool?, hasProblems: Bool) -> String {
        var sentences: [String] = []
        if let stoppedDeployFailed {
            sentences.append(stoppedPublishTooltip(failed: stoppedDeployFailed))
        }
        if hasProblems {
            sentences.append(SectionProblemsWording.markerHelp)
        }
        return sentences.joined(separator: " ")
    }

    /// What a row's mark means, to the pointer and to VoiceOver alike: a
    /// mark alone says "something", and a teacher should not have
    /// to click to find out what.
    static func markHelp(
        _ mark: SectionRowMark?, hasProblems: Bool, now: Date = Date()
    ) -> String {
        switch mark {
        case .deploying, .buildingThePreview:
            return SectionRowMarkWording.work(mark ?? .deploying)
        case .deployed(let moment):
            return SectionRowMarkWording.deployed(at: moment, now: now)
        case .deployStopped(let failed):
            return warningTooltip(stoppedDeployFailed: failed, hasProblems: hasProblems)
        case .problems:
            return warningTooltip(stoppedDeployFailed: nil, hasProblems: hasProblems)
        case .previewOpen:
            return SectionRowMarkWording.previewOpen
        case .setForLater(let when):
            return scheduledDeployTooltip(for: when)
        case nil:
            return ""
        }
    }

    /// Each mark's identifier, naming the course as well as the section
    /// (#772).
    static func markIdentifier(_ mark: SectionRowMark?, courseCode: String, sectionNumber: Int) -> String {
        switch mark {
        case .deployStopped:
            return SidebarView.warningIdentifier(
                courseCode: courseCode, sectionNumber: sectionNumber, stoppedPublish: true
            )
        case .problems:
            return SidebarView.warningIdentifier(
                courseCode: courseCode, sectionNumber: sectionNumber, stoppedPublish: false
            )
        case .setForLater:
            return SidebarView.clockIdentifier(courseCode: courseCode, sectionNumber: sectionNumber)
        case .deploying, .buildingThePreview, .deployed, .previewOpen, nil:
            return "\(mark?.name ?? "no")Mark-\(courseCode)-section\(sectionNumber)"
        }
    }

    /// What the clock beside a section means, said in full on hover.
    static func scheduledDeployTooltip(for when: Date) -> String {
        return "Deploying on its own at \(ScheduledDeploy.timeText(when)) on \(ScheduledDeploy.dayText(when)). Right-click to cancel. This Mac must be on and awake."
    }

    /// Removes the section's scheduled deploy at once, as one Undo step
    /// (#1091, Russell's Round 37 number 9): no question first, since Edit
    /// > Undo brings the schedule back. The window never waits for it: the
    /// commands about the section's schedule do, until it is done (#1284).
    func cancelScheduledDeploy(_ request: ScheduledDeployRequest) {
        guard let workspaceURL = workspace.workspaceURL else {
            return
        }
        let section: SidebarSelection = .section(request.course.code, request.sectionNumber)
        if !workspace.scheduledDeploysBeingRemoved.insert(section).inserted {
            return
        }
        Task { @MainActor in
            let problem: String? = await ScheduledDeploy.cancelScheduledDeployOffTheMainActor(
                courseCode: request.course.code,
                sectionNumber: request.sectionNumber,
                inWorkingFolder: workspaceURL,
                maker: UndoStepMaker(madeBy: "menu", action: ScheduledDeploy.cancelActionKey)
            )
            workspace.scheduledDeploysBeingRemoved.remove(section)
            if let problem {
                scheduleProblem = problem
            }
            scheduleGeneration += 1
        }
    }

    /// "Copy a Page from This Course…" — on EVERY course row, live and kept
    /// for reference alike.
    ///
    /// It is the one act a frozen course still offers that produces
    /// something, and it is allowed for the same reason Preview and Back Up
    /// Now are: it READS this course and writes nothing to it. What it writes
    /// goes into a course the teacher teaches, which is chosen inside the
    /// sheet and is never a reference course.
    ///
    /// Drawn even when this course has no pages to copy: the sheet says so
    /// in its own words, and a menu item that appears and disappears with the
    /// contents of a folder is harder to find again than one that is always
    /// there.
    @ViewBuilder
    func copyAPageItem(course: Course, row: SidebarSelection) -> some View {
        // Left out while a rename, a restore, or an Undo or Redo holds this
        // course (#1014, the HIG: "Hide unavailable menu items, don't dim
        // them"); the menu bar dims it for the same reasons. Read where the
        // row renders: the registry is observable, so the item comes back the
        // moment the work ends. The sheet's refusal at Copy stays as the
        // backstop.
        if !workspace.longChangeIsUnderWay(course.code) && !workspace.isBeingUndone(course.code) {
            Button(CopyPageWording.menuItem, systemImage: "doc.on.doc") {
                select(row)
                workspace.whenTheFolderIsThere {
                    copyPageCourse = course
                }
            }
            .accessibilityIdentifier("copyAPage-\(course.code)")
            Divider()
        }
    }

    /// Opens the links checklist from the menu. An offer older than the
    /// course's newest change may be wrong, so the sheet says a preview is
    /// needed first rather than showing it (plan review, finding 15).
    func openTheLinksChecklist(course: Course, sectionNumber: Int) {
        guard let workspaceURL = workspace.workspaceURL else {
            return
        }
        let again: @MainActor () -> Void = {
            openTheLinksChecklist(course: course, sectionNumber: sectionNumber)
        }
        if workspace.stopsBecauseTheFolderIsAway(goingOnWith: again) {
            return
        }
        let opened: LinksChecklistSheetModel? = LinksChecklistSheetModel.opened(
            .fromTheMenu, course: course, sectionNumber: sectionNumber, workspaceURL: workspaceURL
        )
        if (opened?.hasNothingToList ?? true) && workspace.stopsBecauseTheFolderIsAway(goingOnWith: again) {
            return
        }
        linksChecklistFromTheMenu = opened
    }

    /// The line beside a control a rename greys (Course Settings, a section's
    /// help tags; no menu says it since #1014): the course's own line
    /// while the course itself is being renamed (#899 pm-5, Russell's words
    /// of 2026-12-12), the folder's otherwise.
    static func renameMenuReason(renamingTheCourse: Bool) -> String {
        if renamingTheCourse {
            return CourseActivity.availableOnceTheCourseIsRenamed
        }
        return CourseActivity.availableOnceTheFolderIsRenamed
    }

    /// "Get Ready for the Start of the Year…" (#96); its undo is Edit ▸
    /// Undo (#899 u7-21).
    @ViewBuilder
    func startOfYearItems(course: Course, sectionNumber: Int) -> some View {
        // Left out while it must wait (#1014), by the answer that dims the
        // menu bar's item. Read where the row renders: the registries are
        // observable, so the menu redraws the moment a rename or a deploy
        // begins or ends (#1067).
        let row: SidebarSelection = SidebarSelection.section(course.code, sectionNumber)
        if !workspace.startOfYearGroupWaits(course.code) {
            Button(StartOfYearWording.menuItem, systemImage: "moon.zzz") {
                select(row)
                workspace.whenTheFolderIsThere {
                    startOfYearRequest = StartOfYearRequest(course: course, sectionNumber: sectionNumber)
                }
            }
            .accessibilityIdentifier("startOfYear-\(course.code)-section\(sectionNumber)")
            // The links checklist, on demand (#379): whenever the last build
            // left an offer. A course kept for reference never has one.
            if LinksChecklistOffer.read(courseDirectory: course.directoryURL, section: sectionNumber) != nil {
                Button(LinksChecklistWording.menuItem, systemImage: "link") {
                    select(row)
                    openTheLinksChecklist(course: course, sectionNumber: sectionNumber)
                }
                .accessibilityIdentifier("linksChecklist-\(course.code)-section\(sectionNumber)")
            }
        }
    }

    /// Whether a deploy of this course is running, from this app or from
    /// another program (#1152).
    func isBeingDeployed(_ course: Course) -> Bool {
        guard let folder = workspace.workspaceURL else {
            return false
        }
        return CourseActivity.courseIsBeingDeployed(folderPath: folder.path, courseCode: course.code)
    }

    /// Why the course is busy — previewing or publishing, in any window
    /// showing this working folder — or nil when it isn't.
    func busyReason(for course: Course) -> String? {
        guard let workspaceURL = workspace.workspaceURL else {
            return nil
        }
        return CourseActivity.busyDescription(folderPath: workspaceURL.path, courseCode: course.code)
    }

    /// Why structural work on the course — Rename Course, Add Section… —
    /// must wait: `busyReason`, or a Claude, Codex or GitHub Copilot session open on the course in
    /// another program (#458), read from the window's snapshot.
    func structuralHoldReason(for course: Course) -> String? {
        guard let workspaceURL = workspace.workspaceURL else {
            return nil
        }
        return CourseActivity.structuralHoldReason(
            folderPath: workspaceURL.path,
            courseCode: course.code,
            revisedElsewhere: workspace.isRevisedElsewhere(course.code),
            revisingAssistant: workspace.revisingAssistant(course.code)
        )
    }

    /// Why one Revise item cannot be used on this course right now, or nil
    /// (#458) — from the window's snapshot of other programs' sessions and
    /// the in-app assistant's claim, both observable.
    func reviseReason(_ item: CourseActivity.ReviseItem, course: Course, sectionNumber: Int?) -> String? {
        guard let folder = workspace.workspaceURL else {
            return nil
        }
        return CourseActivity.reviseUnavailableReason(
            item: item,
            folderPath: folder.path,
            courseCode: course.code,
            sectionNumber: sectionNumber,
            revisedElsewhere: workspace.isRevisedElsewhere(course.code),
            revisingAssistant: workspace.revisingAssistant(course.code),
            active: AssistActivity.active
        )
    }

    /// Revise With ▸, as the menu bar draws it (#457, the HIG sweep): the
    /// row's Claude…, Codex… and (on a section) Local AI Assistant… items in
    /// one submenu, an item that must wait left out (#1014). Until the
    /// sweep the row's menu called the same commands "Revise with Claude…"
    /// and so on at the top level — one command, two names.
    ///
    /// Drawn on a live course's rows since #855, ending with Set Up an
    /// Assistant… (the same view the menu bar uses). Left out whole when
    /// every assistant this Mac has must wait (`reviseWithIsOffered`), and on a course kept for reference, where no door
    /// opens (decision s), and with no working folder.
    ///
    /// Its own icon since #990 (D43), the items' sparkles: on a course row
    /// it shares a group with Open in Obsidian, which has one, and the HIG
    /// asks for "icons for all menu items in a group, or none of them"
    /// (Menus ▸ Icons). An assistant this Mac lacks stays HIDDEN here, not
    /// dimmed as in the menu bar: "Hide unavailable menu items, don't dim
    /// them" (Context menus).
    @ViewBuilder
    func reviseWithSubmenu(course: Course, sectionNumber: Int?, row: SidebarSelection) -> some View {
        if reviseWithIsDrawn(course: course, sectionNumber: sectionNumber) {
            Menu("Revise With", systemImage: "sparkles") {
                reviseWithClaudeItem(course: course, row: row)
                reviseWithCodexItem(course: course, row: row)
                reviseWithCopilotItem(course: course, row: row)
                if let sectionNumber {
                    reviseWithAIItem(course: course, sectionNumber: sectionNumber)
                }
                if !reviseItemsThisMacHas(sectionNumber: sectionNumber).isEmpty {
                    Divider()
                }
                SetUpAnotherAssistantButton(title: AssistantSetUpWording.menuItem, from: .reviseWith)
            }
        }
    }

    /// Whether this row's menu holds Revise With at all.
    func reviseWithIsDrawn(course: Course, sectionNumber: Int?) -> Bool {
        if course.isKeptForReference || workspace.workspaceURL == nil {
            return false
        }
        let installed: [CourseActivity.ReviseItem] = reviseItemsThisMacHas(sectionNumber: sectionNumber)
        var waiting: [CourseActivity.ReviseItem] = []
        for item in installed {
            if reviseReason(item, course: course, sectionNumber: sectionNumber) != nil {
                waiting.append(item)
            }
        }
        return SidebarView.reviseWithIsOffered(installed: installed, waiting: waiting)
    }

    /// Whether Revise With belongs in a row's menu (#1014, as drawn on
    /// prototype page four): not when every assistant this Mac has must wait,
    /// since it would then hold only Set Up an Assistant…, as though none
    /// were set up. With none set up, that item is what it is for.
    static func reviseWithIsOffered(
        installed: [CourseActivity.ReviseItem], waiting: [CourseActivity.ReviseItem]
    ) -> Bool {
        if installed.isEmpty {
            return true
        }
        for item in installed {
            if !waiting.contains(item) {
                return true
            }
        }
        return false
    }

    /// The Revise items this Mac can draw on a row, in the menu's order: the
    /// same conditions the items themselves draw on. The local assistant
    /// works per section, so a course row never has it.
    func reviseItemsThisMacHas(sectionNumber: Int?) -> [CourseActivity.ReviseItem] {
        var installed: [CourseActivity.ReviseItem] = []
        if ClaudeCodeLauncher.isAvailable {
            installed.append(.claude)
        }
        if CodexLauncher.isAvailable {
            installed.append(.codex)
        }
        if OutsideAssistantPresence.shared.copilotIsInstalled {
            installed.append(.copilot)
        }
        if sectionNumber != nil && AssistHardwareBudget.current().canRunAssistant {
            installed.append(.localAssistant)
        }
        return installed
    }

    /// The open/closed state of one course's disclosure triangle, living
    /// on the window's model so restoration can bring it back.
    /// The "Reference Courses" group: courses kept to be read, never
    /// deployed, filed by the school year they were taught in or in groups
    /// the teacher made (#572, third piece).
    ///
    /// **Two levels of folding.** The outer group appears when there is at
    /// least one reference course or one group the teacher made. A year
    /// group, and the no-year group, appear only when they hold a course: an
    /// empty "2023–24" is a row that teaches a teacher to stop reading the
    /// sidebar. A group the teacher made is drawn even when empty, because
    /// they just made it.
    ///
    /// The rows are deliberately plainer than a live course's: no scheduled
    /// deploy clock and no stopped-publish badge, because neither can exist
    /// on a course that is never deployed. A preview can (#1089). That is not a simplification — it
    /// is the absence of two things this kind of course does not have.
    @ViewBuilder
    var referenceCoursesSection: some View {
        let groups: [ReferenceShelfGroup] = workspace.referenceShelfGroups()
        if !groups.isEmpty {
            Section(isExpanded: referenceGroupBinding) {
                ForEach(groups) { group in
                    DisclosureGroup(isExpanded: referenceGroupFoldBinding(for: group.place)) {
                        ForEach(group.courses) { course in
                            referenceCourseRow(course)
                        }
                    } label: {
                        // Selected like any row (#1014, ruling 210); the
                        // triangle beside it only opens and closes it.
                        Label(group.title, systemImage: group.systemImage)
                            .tag(SidebarSelection.referenceGroup(group.id))
                            .accessibilityIdentifier("referenceGroup-\(group.id)")
                            .contextMenu {
                                referenceGroupMenu(group)
                            }
                    }
                }
            } header: {
                // The heading, with a visible button for its menu (#834,
                // Russell 2026-11-13): a teacher who never right-clicks finds
                // the groups. The right-click and the Course menu stay.
                ReferenceShelfHeading()
            }
        }
    }

    /// One archive, on its own or inside its group. A course opens to show
    /// its sections (#1002, Russell's ruling 79), which come back only with
    /// it: their rows can be selected and have no menu.
    @ViewBuilder
    func archivedRow(_ item: ArchivedItem) -> some View {
        if item.sectionNumber == nil {
            let isOpen: Bool = workspace.archivedCourseIsOpen(item)
            DisclosureGroup(isExpanded: archivedCourseFoldBinding(for: item)) {
                ForEach(workspace.archivedSectionNumbers(of: item), id: \.self) { sectionNumber in
                    Label("Section \(sectionNumber)", systemImage: ArchivedItem.sectionSymbolName)
                        .tag(SidebarSelection.archivedSection(item.id, sectionNumber))
                        .accessibilityIdentifier("archived-\(item.id)-section\(sectionNumber)")
                }
            } label: {
                archivedItemRow(item)
                    // When the course is opened, and when a window comes back
                    // with it open.
                    .task(id: isOpen) {
                        await workspace.readTheSectionsIfOpen(item)
                    }
            }
        } else {
            archivedItemRow(item)
        }
    }

    /// The row itself, with its menu.
    func archivedItemRow(_ item: ArchivedItem) -> some View {
        Label(item.title, systemImage: item.symbolName)
            .help(item.subtitle)
            .tag(SidebarSelection.archived(item.id))
            .accessibilityIdentifier("archived-\(item.id)")
            .contextMenu {
                // Nothing here can be used while the folder's drive is not
                // connected (#1068, ruling 225.5).
                if !workspace.folderIsAway {
                    // Left out, not dimmed, while it must wait (#1014).
                    if !workspace.restoreFromArchivedWaits(item) {
                        Button("Restore", systemImage: "arrow.uturn.backward") {
                            select(SidebarSelection.archived(item.id))
                            workspace.whenTheFolderIsThere {
                                workspace.restore(item)
                            }
                        }
                    }
                    // A whole course only: a section's archive
                    // holds no course to read (#572).
                    if item.sectionNumber == nil {
                        Button(ReferenceImportWording.importForReferenceMenuItem, systemImage: "books.vertical") {
                            select(SidebarSelection.archived(item.id))
                            workspace.whenTheFolderIsThere {
                                workspace.referenceImportRequest = ReferenceImportRequest(folderURL: item.fileURL)
                            }
                        }
                        .accessibilityIdentifier("importArchiveForReference-\(item.id)")
                    }
                    Button("Show in Finder", systemImage: "finder") {
                        select(SidebarSelection.archived(item.id))
                        workspace.whenTheFolderIsThere {
                            NSWorkspace.shared.activateFileViewerSelecting([item.fileURL])
                        }
                    }
                    // Left out while the archive is being restored (#1257).
                    if !workspace.deleteArchiveWaits(item) {
                        Divider()
                        Button("Delete Archive", systemImage: "trash", role: .destructive) {
                            select(SidebarSelection.archived(item.id))
                            workspace.whenTheFolderIsThere {
                                workspace.deleteArchive(item)
                            }
                        }
                    }
                }
            }
    }

    /// A group in Archived, holding its courses as it does on the shelf
    /// above (#1002, Russell's ruling 23). Restore, which is on its
    /// page and in the File menu too, is left out here, not dimmed, while it
    /// must wait (#1014). Delete does not wait, as an archived course's does
    /// not (ruling 269.2).
    func archivedGroupRow(_ group: ArchivedGroup) -> some View {
        DisclosureGroup(isExpanded: archivedGroupFoldBinding(for: group.id)) {
            ForEach(group.items) { item in
                archivedRow(item)
            }
        } label: {
            Label(group.title, systemImage: group.symbolName)
                .help(group.subtitle)
                .tag(SidebarSelection.archivedGroup(group.id))
                .accessibilityIdentifier("archivedGroup-\(group.id)")
                .contextMenu {
                    if !workspace.restoreArchivedGroupWaits(group) {
                        Button("Restore", systemImage: "arrow.uturn.backward") {
                            select(SidebarSelection.archivedGroup(group.id))
                            workspace.whenTheFolderIsThere {
                                Task { @MainActor in
                                    await workspace.restoreArchivedGroup(group)
                                }
                            }
                        }
                        .accessibilityIdentifier("restoreArchivedGroup-\(group.id)")
                        Divider()
                    }
                    // Nothing here can be used while the folder's drive is
                    // not connected (#1068, ruling 225.5), nor Delete while
                    // one of its courses is being restored (#1257).
                    if !workspace.deleteArchivedGroupWaits(group) {
                        Button(group.deleteCommand, systemImage: "trash", role: .destructive) {
                            select(SidebarSelection.archivedGroup(group.id))
                            workspace.whenTheFolderIsThere {
                                workspace.deleteArchivedGroup(group)
                            }
                        }
                        .accessibilityIdentifier("deleteArchivedGroup-\(group.id)")
                    }
                }
        }
    }

    /// A group row's own menu: Rename Group… on a made group and on the
    /// no-year group, Remove Group on a made group. A year group's name is
    /// its year, so it offers neither (Russell, 2026-11-12). Both are in the
    /// Course menu too, on the selected group, so what cannot be used now is
    /// left out here and dimmed there (#1014, ruling 209.17).
    @ViewBuilder
    func referenceGroupMenu(_ group: ReferenceShelfGroup) -> some View {
        let row: SidebarSelection = SidebarSelection.referenceGroup(group.id)
        if group.isRenamable && workspace.referenceGroupsMayChange {
            Button(ReferenceGroupWording.renameGroupMenuItem, systemImage: "pencil") {
                select(row)
                workspace.whenTheFolderIsThere {
                    workspace.renameGroupRequest = group
                }
            }
            .accessibilityIdentifier("renameReferenceGroup-\(group.id)")
        }
        if group.group.isMade && workspace.mayRemoveReferenceGroup(group) {
            Button(ReferenceGroupWording.removeGroupMenuItem, systemImage: "folder.badge.minus") {
                select(row)
                workspace.whenTheFolderIsThere {
                    Task { @MainActor in
                        await workspace.removeReferenceGroup(group)
                    }
                }
            }
            .accessibilityIdentifier("removeReferenceGroup-\(group.id)")
        }
    }

    /// Move to Group ▸ for one reference course: where its school year puts
    /// it, every group the teacher made, and New Group…, which makes one and
    /// moves the course into it. The group it is in now carries a checkmark
    /// and does nothing. The Course menu draws the same list.
    @ViewBuilder
    func moveToGroupMenu(for course: Course, row: SidebarSelection) -> some View {
        if workspace.referenceGroupsMayChange {
            Menu(ReferenceGroupWording.moveToGroupMenuItem, systemImage: "folder") {
                ForEach(workspace.referenceMoveTargets(for: course)) { target in
                    Toggle(target.title, isOn: Binding(
                        get: { return target.isCurrent },
                        set: { _ in
                            if target.isCurrent {
                                return
                            }
                            select(row)
                            workspace.whenTheFolderIsThere {
                                workspace.moveReferenceCourse(course, to: target.place)
                            }
                        }
                    ))
                    .accessibilityIdentifier("moveToGroup-\(course.code)-\(target.id)")
                }
                Divider()
                Button(ReferenceGroupWording.newGroupMenuItem) {
                    select(row)
                    workspace.whenTheFolderIsThere {
                        workspace.newGroupThenMove = course.code
                        workspace.isMakingAReferenceGroup = true
                    }
                }
                .accessibilityIdentifier("moveToNewGroup-\(course.code)")
            }
            .accessibilityIdentifier("moveToGroup-\(course.code)")
        }
    }

    @ViewBuilder
    func referenceCourseRow(_ course: Course) -> some View {
        DisclosureGroup(isExpanded: expansionBinding(for: course.code)) {
            ForEach(course.sectionNumbers, id: \.self) { sectionNumber in
                sectionRowLabel(
                    course: course, sectionNumber: sectionNumber, scheduledFor: nil, systemImage: "book"
                )
                    .tag(SidebarSelection.section(course.code, sectionNumber))
                    .accessibilityIdentifier("sidebar-\(course.code)-section\(sectionNumber)")
                    .contextMenu {
                        // Nothing here can be used while the folder's drive is not
                        // connected (#1068, ruling 225.5).
                        if !workspace.folderIsAway {
                            let row: SidebarSelection = SidebarSelection.section(course.code, sectionNumber)
                            openInObsidianItem(forReferenceCourse: course, sectionNumber: sectionNumber, row: row)
                            folderMenuItems(for: course.sectionDirectoryURL(forSection: sectionNumber), row: row)
                        }
                    }
            }
        } label: {
            CourseRowLabel(
                course: course, isBeingRenamed: false, isBeingCopied: workspace.isBeingCopied(course.code),
                isRenamingAFolder: workspace.isRenamingAFolder(course.code),
                sectionsWork: sectionsWork(of: course)
            )
                .tag(SidebarSelection.course(course.code))
                .accessibilityIdentifier("sidebar-\(course.code)")
                .contextMenu {
                    // Nothing here can be used while the folder's drive is not
                    // connected (#1068, ruling 225.5).
                    if !workspace.folderIsAway {
                        let row: SidebarSelection = SidebarSelection.course(course.code)
                        openInObsidianItem(forReferenceCourse: course, sectionNumber: nil, row: row)
                        Button(ReferenceWording.setSchoolYearMenuItem, systemImage: "calendar") {
                            select(row)
                            workspace.whenTheFolderIsThere {
                                workspace.schoolYearRequestCode = course.code
                            }
                        }
                        .accessibilityIdentifier("setSchoolYear-\(course.code)")
                        moveToGroupMenu(for: course, row: row)
                        Divider()
                        copyAPageItem(course: course, row: row)
                        // Backing up only READS the course, and a reference
                        // course restores as a reference course — the marker
                        // travels in its settings, and the restore locks it
                        // again.
                        if workspace.mayBeCopiedNow(course.code) {
                            Button("Back Up Now", systemImage: "clock.arrow.circlepath") {
                                select(row)
                                Task { await workspace.backUp(course) }
                            }
                            Divider()
                        }
                        folderMenuItems(for: course.directoryURL, row: row)
                        if mayBeRemovedNow(course) {
                            Divider()
                            removeItem("Remove Course", course: course, row: row)
                        }
                    }
                }
        }
    }

    /// The reference course the "Set School Year…" sheet is for, looked up
    /// from the model's request.
    var schoolYearCourse: Course? {
        guard let code = workspace.schoolYearRequestCode else {
            return nil
        }
        for candidate in workspace.courses where candidate.code == code {
            return candidate
        }
        return nil
    }

    var schoolYearSheetIsPresented: Binding<Bool> {
        return Binding(
            get: { return schoolYearCourse != nil },
            set: { showing in
                if !showing {
                    workspace.schoolYearRequestCode = nil
                }
            }
        )
    }

    var referenceGroupBinding: Binding<Bool> {
        return Binding(
            get: { return workspace.isShowingReferenceCourses },
            set: { isOpen in
                workspace.isShowingReferenceCourses = isOpen
                WorkspaceModel.rememberOpenFolders()
            }
        )
    }

    /// The fold state of a course in Archived.
    func archivedCourseFoldBinding(for item: ArchivedItem) -> Binding<Bool> {
        return Binding(
            get: { return workspace.archivedCourseIsOpen(item) },
            set: { isOpen in
                workspace.setArchivedCourse(item, isOpen: isOpen)
            }
        )
    }

    /// The fold state of a group in Archived.
    func archivedGroupFoldBinding(for identifier: String) -> Binding<Bool> {
        return Binding(
            get: { return workspace.expandedArchivedGroups.contains(identifier) },
            set: { isOpen in
                if isOpen {
                    workspace.expandedArchivedGroups.insert(identifier)
                } else {
                    workspace.expandedArchivedGroups.remove(identifier)
                }
                WorkspaceModel.rememberOpenFolders()
            }
        )
    }

    /// One group's fold state: years and the no-year group by year (the
    /// no-year group as `0`, as before groups), made groups by id.
    func referenceGroupFoldBinding(for place: ReferenceShelf.Place) -> Binding<Bool> {
        return Binding(
            get: { return workspace.referenceGroupIsOpen(place) },
            set: { isOpen in
                switch place {
                case .year(let year):
                    if isOpen {
                        workspace.expandedReferenceYears.insert(year)
                    } else {
                        workspace.expandedReferenceYears.remove(year)
                    }
                case .noYear:
                    if isOpen {
                        workspace.expandedReferenceYears.insert(ReferenceShelfGroup.otherIdentifier)
                    } else {
                        workspace.expandedReferenceYears.remove(ReferenceShelfGroup.otherIdentifier)
                    }
                case .made(let id):
                    if isOpen {
                        workspace.expandedReferenceGroups.insert(id)
                    } else {
                        workspace.expandedReferenceGroups.remove(id)
                    }
                }
                WorkspaceModel.rememberOpenFolders()
            }
        )
    }

    func expansionBinding(for courseCode: String) -> Binding<Bool> {
        return Binding(
            get: { workspace.expandedCourseCodes.contains(courseCode) },
            set: { isOpen in
                if isOpen {
                    workspace.expandedCourseCodes.insert(courseCode)
                } else {
                    workspace.expandedCourseCodes.remove(courseCode)
                }
            }
        )
    }

    /// The editing action, set apart in its own menu section. The Obsidian
    /// vault is the COURSE folder even for a section row — the section is a
    /// subfolder within it, and Obsidian lands there. Through the one route
    /// every Open in Obsidian takes (`WorkspaceModel.openInObsidian`).
    @ViewBuilder
    func openInObsidianItem(course: Course, sectionNumber: Int?, row: SidebarSelection) -> some View {
        // Left out on a Mac without Obsidian (#1014); the menu bar dims it.
        if FolderActions.obsidianIsInstalled {
            Button("Open in Obsidian", systemImage: "square.and.pencil") {
                select(row)
                // #518: a SECTION row opens the page its preview shows, while
                // it shows one; a course row (no section) opens the course.
                workspace.whenTheFolderIsThere {
                    workspace.openInObsidian(course: course, sectionNumber: sectionNumber, atThePreviewedPage: sectionNumber != nil)
                }
            }
            Divider()
        }
    }

    /// The same item on a course kept for reference, with the calm note in
    /// front of it the first time.
    ///
    /// **In front of it, not after it**, which is the placement decision the
    /// Obsidian measurement forced: what Obsidian SHOWS a teacher who types
    /// into a locked page could not be measured, so silent loss is not ruled
    /// out — and a note that arrives only after they have typed would be the
    /// worst of both. Once per course is enough; after that the item opens
    /// Obsidian directly, like any other course's.
    @ViewBuilder
    func openInObsidianItem(forReferenceCourse course: Course, sectionNumber: Int?, row: SidebarSelection) -> some View {
        if FolderActions.obsidianIsInstalled {
            Button("Open in Obsidian", systemImage: "square.and.pencil") {
                select(row)
                // The one route (`WorkspaceModel.openInObsidian`), which locks
                // the pages again and asks for the note the first time — and,
                // for a section row, opens the page its preview shows (#518).
                workspace.whenTheFolderIsThere {
                    workspace.openInObsidian(course: course, sectionNumber: sectionNumber, atThePreviewedPage: sectionNumber != nil)
                }
            }
            .accessibilityIdentifier("openInObsidian-\(course.code)")
            Divider()
        }
    }


    /// Opens a Claude Code session in a terminal, connected to this course
    /// through Plantoir's MCP server.
    ///
    /// Hidden when Claude Code is not installed — a teacher who does not have
    /// Claude should not be shown a menu item that opens onto an error.
    @ViewBuilder
    func reviseWithClaudeItem(course: Course, row: SidebarSelection) -> some View {
        // NOT offered on a reference course (decision s). The door's whole
        // purpose is changing a course, and a session opened on one that
        // cannot change would be an invitation to find that out by trying.
        // A LIVE course's session is told the reference courses exist
        // instead — see the greeting.
        if ClaudeCodeLauncher.isAvailable,
           !course.isKeptForReference,
           reviseReason(.claude, course: course, sectionNumber: nil) == nil,
           let folder = workspace.workspaceURL {
            Button(ClaudeCodeLauncher.menuItemTitle, systemImage: "sparkles") {
                select(row)
                workspace.whenTheFolderIsThere {
                    reviseWithClaude(course: course, folder: folder)
                }
            }
            .accessibilityIdentifier("reviseWithClaude-\(course.code)")
        }
    }

    func reviseWithClaude(course: Course, folder: URL) {
        if let refusal = workspace.reviseRefusal(item: .claude, courseCode: course.code, sectionNumber: nil) {
            reviseRefusal = refusal
            return
        }
        if ClaudeCodeLauncher.open(
            workspacePath: folder.path,
            courseCode: course.code,
            courseName: course.configuration.shownCourseName,
            referenceCourses: ClaudeCodeLauncher.referenceCoursesToMention(
                for: course, among: workspace.courses
            ),
            unitPlans: UnitPlans.toMention(for: course)
        ) {
            TipsModel.shared.noteUse(ofTheFeatureOf: .revisePagesWithAnAssistant)
            return
        }
        claudeProblem = ClaudeCodeLauncher.couldNotStartSentence(courseCode: course.code)
    }

    /// Opens a Codex session in a terminal, connected to this course through
    /// Plantoir's MCP server — the same door as the one above, for the other
    /// assistant a teacher may already have.
    ///
    /// Hidden when Codex is not installed, and hidden INDEPENDENTLY of the
    /// Claude item: a teacher with one of the two sees one item, a teacher
    /// with both sees both, and a teacher with neither sees neither item,
    /// only Set Up an Assistant…. Plantoir sets one up only when the teacher asks, from
    /// Set Up an Assistant… (#855); the door itself opens onto whatever
    /// copy the search finds.
    @ViewBuilder
    func reviseWithCodexItem(course: Course, row: SidebarSelection) -> some View {
        if CodexLauncher.isAvailable,
           !course.isKeptForReference,
           reviseReason(.codex, course: course, sectionNumber: nil) == nil,
           let folder = workspace.workspaceURL {
            Button(CodexLauncher.menuItemTitle, systemImage: "sparkles") {
                select(row)
                workspace.whenTheFolderIsThere {
                    reviseWithCodex(course: course, folder: folder)
                }
            }
            .accessibilityIdentifier("reviseWithCodex-\(course.code)")
        }
    }

    func reviseWithCodex(course: Course, folder: URL) {
        if let refusal = workspace.reviseRefusal(item: .codex, courseCode: course.code, sectionNumber: nil) {
            reviseRefusal = refusal
            return
        }
        if CodexLauncher.open(
            workspacePath: folder.path,
            courseCode: course.code,
            courseName: course.configuration.shownCourseName,
            referenceCourses: ClaudeCodeLauncher.referenceCoursesToMention(
                for: course, among: workspace.courses
            ),
            unitPlans: UnitPlans.toMention(for: course)
        ) {
            TipsModel.shared.noteUse(ofTheFeatureOf: .revisePagesWithAnAssistant)
            return
        }
        codexProblem = CodexLauncher.couldNotStartSentence(courseCode: course.code)
    }

    /// Opens a GitHub Copilot session in a terminal, connected to this course
    /// through Plantoir's server: the third door (#783), hidden independently
    /// of the other two, after Codex.
    ///
    /// Drawn from `OutsideAssistantPresence` rather than asking
    /// `CopilotLauncher.isAvailable` while the menu draws, because finding
    /// Copilot also checks it is GitHub's program.
    @ViewBuilder
    func reviseWithCopilotItem(course: Course, row: SidebarSelection) -> some View {
        if OutsideAssistantPresence.shared.copilotIsInstalled,
           !course.isKeptForReference,
           reviseReason(.copilot, course: course, sectionNumber: nil) == nil,
           let folder = workspace.workspaceURL {
            Button(CopilotLauncher.menuItemTitle, systemImage: "sparkles") {
                select(row)
                workspace.whenTheFolderIsThere {
                    reviseWithCopilot(course: course, folder: folder)
                }
            }
            .accessibilityIdentifier("reviseWithCopilot-\(course.code)")
        }
    }

    func reviseWithCopilot(course: Course, folder: URL) {
        if let refusal = workspace.reviseRefusal(item: .copilot, courseCode: course.code, sectionNumber: nil) {
            reviseRefusal = refusal
            return
        }
        if CopilotLauncher.open(
            workspacePath: folder.path,
            courseCode: course.code,
            courseName: course.configuration.shownCourseName,
            referenceCourses: ClaudeCodeLauncher.referenceCoursesToMention(
                for: course, among: workspace.courses
            ),
            unitPlans: UnitPlans.toMention(for: course)
        ) {
            TipsModel.shared.noteUse(ofTheFeatureOf: .revisePagesWithAnAssistant)
            return
        }
        copilotProblem = CopilotLauncher.couldNotStartSentence(courseCode: course.code)
    }

    /// Opens the assistant for one section, in a window of its own.
    ///
    /// Offered per SECTION rather than per course because that is the scope
    /// the assistant actually works in: its tools take a course and a section,
    /// and its window names them. A course-level entry point would have to ask
    /// which section first, which is a question the menu has already answered.
    ///
    /// Hidden rather than disabled on a Mac that cannot run it — an Intel Mac
    /// is not going to grow a Metal GPU, so a permanently greyed item would be
    /// a standing invitation to wonder what is wrong.
    @ViewBuilder
    func reviseWithAIItem(course: Course, sectionNumber: Int) -> some View {
        // HIDDEN on a reference course, not disabled — the same rule already
        // written here for a Mac that cannot run the assistant, and decision
        // (d): the local assistant is not offered on one at all, and is told
        // nothing about one. A greyed line would be a menu teaching a teacher
        // to stop reading it.
        if AssistHardwareBudget.current().canRunAssistant,
           !course.isKeptForReference,
           // Read during the row's render: the registry is observable, so the
           // menu is right the moment an assistant opens or closes. Since
           // #458 a session open on the course elsewhere holds it too.
           reviseReason(.localAssistant, course: course, sectionNumber: sectionNumber) == nil,
           let folder = workspace.workspaceURL {
            Button(ReviseWithMenu.localAssistantTitle, systemImage: "sparkles") {
                select(SidebarSelection.section(course.code, sectionNumber))
                workspace.whenTheFolderIsThere {
                    reviseWithLocalAssistant(course: course, sectionNumber: sectionNumber, folder: folder)
                }
            }
            .accessibilityIdentifier("reviseWithAI-\(course.code)-section\(sectionNumber)")
        }
    }

    /// The shared context-menu items for a course or section folder.
    @ViewBuilder
    func folderMenuItems(for folderURL: URL, row: SidebarSelection) -> some View {
        Button("Show in Finder", systemImage: "finder") {
            select(row)
            workspace.whenTheFolderIsThere {
                FolderActions.showInFinder(folderURL)
            }
        }
        Button("New Terminal at Folder", systemImage: "terminal") {
            select(row)
            workspace.whenTheFolderIsThere {
                FolderActions.openTerminal(at: folderURL)
            }
        }
    }

    /// A live section row's context menu.
    @ViewBuilder
    func sectionRowMenu(course: Course, sectionNumber: Int, scheduledFor: Date?) -> some View {
        // The assistant sits at the TOP, in a
        // group of its own. It is the item a
        // teacher comes to this menu for most
        // often, and burying it under the
        // editing and folder actions made it
        // read as an afterthought.
        let row: SidebarSelection = SidebarSelection.section(course.code, sectionNumber)
        if reviseWithIsDrawn(course: course, sectionNumber: sectionNumber) {
            reviseWithSubmenu(course: course, sectionNumber: sectionNumber, row: row)
            Divider()
        }
        // An item that cannot be used now is left out with its divider, never
        // dimmed (#1014, the HIG's context menus): each group ends with its
        // own divider, up to the folder items, which are always here.
        openInObsidianItem(course: course, sectionNumber: sectionNumber, row: row)
        deployedFolderItems(course: course, sectionNumber: sectionNumber, row: row)
        // The assistant's four everyday functions (#457 batch B; Russell's
        // decision 10 on the plan), run by the section window through the
        // tools' own code — the same items as the Section menu's. Not on a
        // course kept for reference, which nothing writes to: hidden here,
        // greyed in the menu bar, as every other row item. Nor while the
        // section or its course is held, a deploy of it included (#1152,
        // ruling 202): a press would only beep.
        if !course.isKeptForReference && !workspace.sectionFunctionsWait(course.code, section: sectionNumber) {
            sectionVerbItem("Publish Pages…", .publishPages, course: course, sectionNumber: sectionNumber, row: row)
            sectionVerbItem("Hide Pages…", .hidePages, course: course, sectionNumber: sectionNumber, row: row)
            // Titled as the menu bar titles them, from `SectionMenu.title`:
            // Publish Meeting for a Date… and Add Meeting… in a club (#1027).
            let noun: ClassNoun = course.configuration.classNoun
            sectionVerbItem(SectionMenu.title(for: .publishClassForADate, noun: noun) ?? "", .publishClassForADate, course: course, sectionNumber: sectionNumber, row: row)
            // #897: Add Class… is here as well as in the Section menu, in the
            // place Add Next Class had (Russell, 2026-11-13 night). The
            // request reaches `performVerb`, which opens the same sheet.
            sectionVerbItem(SectionMenu.title(for: .addClass, noun: noun) ?? "", .addClass, course: course, sectionNumber: sectionNumber, row: row)
            Divider()
        }
        // One item or the other, never a
        // greyed-out line — a menu that
        // teaches teachers to stop reading it
        // is worse than a shorter menu.
        // Gate by DIRECTION: "Schedule
        // Deploy…" is not offered on a
        // reference course, and "Cancel
        // Deploy at…" always is — an alarm
        // set before the course was kept
        // must still be turnable off.
        // None of them while that deploy is being removed (#1284).
        if workspace.scheduledDeploysBeingRemoved.contains(row) {
            EmptyView()
        } else if let scheduledFor {
            // #525: the same sheet, already holding the time that was set.
            // Not on a reference course, which can only have its deploy
            // removed.
            if !course.isKeptForReference {
                Button(SectionMenu.title(for: .changeDeployTime, noun: course.configuration.classNoun) ?? "", systemImage: "clock") {
                    select(row)
                    workspace.whenTheFolderIsThere {
                        scheduleRequest = ScheduledDeployRequest(
                            course: course,
                            sectionNumber: sectionNumber,
                            when: scheduledFor
                        )
                    }
                }
                .accessibilityIdentifier("changeDeployTime-\(course.code)-section\(sectionNumber)")
            }
            Button(ScheduledDeployRemovalWording.menuItem, systemImage: ScheduledDeployRemovalWording.menuSymbol) {
                select(row)
                workspace.whenTheFolderIsThere {
                    cancelScheduledDeploy(ScheduledDeployRequest(
                        course: course,
                        sectionNumber: sectionNumber,
                        when: scheduledFor
                    ))
                }
            }
            .accessibilityIdentifier("cancelScheduledDeploy-\(course.code)-section\(sectionNumber)")
        } else if !course.isKeptForReference {
            Button("Schedule Deploy…", systemImage: "clock") {
                select(row)
                workspace.whenTheFolderIsThere {
                    scheduleRequest = ScheduledDeployRequest(
                        course: course,
                        sectionNumber: sectionNumber,
                        when: nil
                    )
                }
            }
            .accessibilityIdentifier("scheduleDeploy-\(course.code)-section\(sectionNumber)")
        }
        // Getting ready for the start of the
        // year only HIDES pages, and nothing
        // reaches students until a deploy
        // (#96). Never on a reference course;
        // not while this course is being
        // deployed. Its undo sits BESIDE it,
        // never in its place, while one is
        // held for this section.
        if !course.isKeptForReference {
            startOfYearItems(course: course, sectionNumber: sectionNumber)
        }
        Divider()
        folderMenuItems(for: course.sectionDirectoryURL(forSection: sectionNumber), row: row)
        // No ellipsis since #990: it only asks for a confirmation.
        if mayBeRemovedNow(course, isOneOfItsSections: true) {
            Divider()
            removeItem("Remove Section", course: course, row: row)
        }
    }

    /// Open in Browser and Stop Showing Deployed Folder on a section row
    /// (#850), drawn only when they apply, as this menu's rule is: Open in
    /// Browser while the deployed folder can be opened, Stop while it is
    /// shown. Read when the menu is drawn, which is when it opens. The row
    /// is selected first and its window acts, so the one Open in Browser
    /// opens the preview there if one is showing.
    ///
    /// A group of their own, before a divider, since #990 (D43): they have no
    /// icon, and they sat in Open in Obsidian's group, which has one — "provide
    /// icons for all menu items in a group, or none of them" (Menus ▸ Icons).
    @ViewBuilder
    func deployedFolderItems(course: Course, sectionNumber: Int, row: SidebarSelection) -> some View {
        if let folder = workspace.workspaceURL?.path {
            let lookup: DeployedFolderShows.Lookup = DeployedFolderShows.lookUp(
                course: course, sectionNumber: sectionNumber, workingFolderPath: folder
            )
            let shown: Bool = DeployedFolderShows.shared.show(
                courseCode: course.code, sectionNumber: sectionNumber, workingFolderPath: folder
            ) != nil
            if lookup.decision == .offered {
                sectionVerbItem(DeployedFolderWording.menuItem, .openInBrowser, course: course, sectionNumber: sectionNumber, row: row)
            }
            if shown {
                sectionVerbItem(DeployedFolderWording.stopMenuItem, .stopShowingDeployedFolder, course: course, sectionNumber: sectionNumber, row: row)
            }
            if lookup.decision == .offered || shown {
                Divider()
            }
        }
    }

    /// One of the assistant's functions on a section row's context menu: the
    /// row is selected FIRST (Finder's rule, #457 item 4), then the section
    /// window — the one for this row — takes the request and runs it.
    func sectionVerbItem(
        _ title: String, _ item: SubjectMenuRules.Item, course: Course, sectionNumber: Int, row: SidebarSelection
    ) -> some View {
        return Button(title) {
            select(row)
            workspace.sectionVerbRequest = SectionVerbRequest(
                item: item, courseCode: course.code, sectionNumber: sectionNumber
            )
        }
        .accessibilityIdentifier("\(item.rawValue)-\(course.code)-section\(sectionNumber)")
    }

    /// A live course row's context menu.
    @ViewBuilder
    /// `undoing`: an Undo or Redo is moving part of the course (#899
    /// u7-12b). What cannot be used now is left out with its divider, never
    /// dimmed (#1014, the HIG's context menus); the menu bar's Course menu
    /// dims it in its usual place.
    func courseRowMenu(course: Course, busyReason: String?, structuralReason: String?, undoing: Bool = false) -> some View {
        let row: SidebarSelection = SidebarSelection.course(course.code)
        // Revise With shares Open in Obsidian's group, so the divider is here
        // only when that item, which brings its own, is not.
        if reviseWithIsDrawn(course: course, sectionNumber: nil) {
            reviseWithSubmenu(course: course, sectionNumber: nil, row: row)
            if !FolderActions.obsidianIsInstalled {
                Divider()
            }
        }
        if course.isKeptForReference {
            openInObsidianItem(forReferenceCourse: course, sectionNumber: nil, row: row)
        } else {
            openInObsidianItem(course: course, sectionNumber: nil, row: row)
        }
        // A course kept for reference is FROZEN,
        // so every item that would change it is
        // not drawn at all — hidden rather than
        // greyed, which is the rule this menu
        // already follows for Schedule/Cancel:
        // a menu that teaches a teacher to stop
        // reading it is worse than a short one.
        // What it gains instead is the one thing
        // it CAN change, which is a label on the
        // shelf rather than a page.
        if course.isKeptForReference {
            Button(ReferenceWording.setSchoolYearMenuItem, systemImage: "calendar") {
                select(row)
                workspace.whenTheFolderIsThere {
                    workspace.schoolYearRequestCode = course.code
                }
            }
            .accessibilityIdentifier("setSchoolYear-\(course.code)")
            moveToGroupMenu(for: course, row: row)
            Divider()
        } else {
            if busyReason == nil && !undoing {
                Button(ReferenceWording.keepACopyMenuItem, systemImage: "books.vertical") {
                    select(row)
                    workspace.whenTheFolderIsThere {
                        keepACopyCourse = course
                    }
                }
                .accessibilityIdentifier("keepACopy-\(course.code)")
                Divider()
            }
            // Renaming moves the folder a preview is serving out of, and
            // adding a section re-runs the course setup, which rewrites the
            // course's folders: neither while a preview or a deploy could be
            // reading them.
            if structuralReason == nil && !undoing {
                // The one item here that does NOT select its row
                // first: a rename field opened in the same turn as a
                // selection change loses focus to the sidebar and
                // closes (#293, measured — see the selection's
                // onChange). The field works on an unselected row.
                // "Rename", as Course ▸ Rename names it (#457, the HIG sweep).
                Button("Rename", systemImage: "pencil") {
                    workspace.whenTheFolderIsThere {
                        workspace.renamingCourseCode = course.code
                    }
                }
                .accessibilityIdentifier("renameCourse-\(course.code)")
                Divider()
                Button("Add Section…", systemImage: "doc.badge.plus") {
                    select(row)
                    workspace.whenTheFolderIsThere {
                        addSection(to: course)
                    }
                }
                Divider()
            }
        }
        copyAPageItem(course: course, row: row)
        // Backing up only READS the course, so it stays here even
        // mid-preview — the moment before risky editing is exactly when it's
        // wanted. One copy at a time (#351): the zip runs off the main actor,
        // so a second press is possible while the first is saving.
        if workspace.mayBeCopiedNow(course.code) {
            Button("Back Up Now", systemImage: "clock.arrow.circlepath") {
                select(row)
                Task { await workspace.backUp(course) }
            }
            Divider()
        }
        folderMenuItems(for: course.directoryURL, row: row)
        if mayBeRemovedNow(course) {
            Divider()
            removeItem("Remove Course", course: course, row: row)
        }
    }

    /// The row's Remove item: LAST, behind a divider, destructive (#457, the
    /// HIG sweep; Backups and Archived already ended this way). It selects
    /// its row and does what the − button and the menu bar do — archiving,
    /// never deleting. Drawn only while `mayBeRemovedNow`. A section of a
    /// course kept for reference has no Remove Section
    /// (`interface.whatIsWithheld`); its course keeps Remove Course.
    func removeItem(_ title: String, course: Course, row: SidebarSelection) -> some View {
        return Button(title, systemImage: "archivebox", role: .destructive) {
            select(row)
            workspace.whenTheFolderIsThere {
                removeTheSelection()
            }
        }
    }

    /// Not while a copy of the course is being zipped, nor while an Undo or
    /// Redo moves part of it (#899 u7-12b): the row's menu then leaves
    /// Remove out with its divider (#1014), and the menu bar dims it.
    /// Nor while its materials cannot be copied (#1257), when `isOneOfItsSections`
    /// is false or the course has no other section: that removes the course.
    func mayBeRemovedNow(_ course: Course, isOneOfItsSections: Bool = false) -> Bool {
        if isOneOfItsSections && course.sectionNumbers.count > 1 {
            return !workspace.copyOrRemovalWaits(course.code)
        }
        return workspace.mayBeCopiedNow(course.code)
    }

    // MARK: - The menu bar's Course and Section menus (#457)

    /// A context-menu item acts on the row under the pointer and SELECTS it
    /// first, the way Finder does (#457 item 4) — so what the teacher sees
    /// selected afterwards is what the item acted on, and the menu bar's
    /// Course and Section menus then name the same thing. Rename is the one
    /// exception; see its item.
    func select(_ row: SidebarSelection) {
        if workspace.selection != row {
            workspace.selection = row
        }
    }

    /// Add Section's refusal while the course's Unit word is being renamed
    /// (#899 u7-19d, Round 23 number 2's sentence), naming the section the
    /// sheet would have offered.
    static func addSectionWaitsForTheUnitWord(_ course: Course) -> String {
        return RefusedForAnotherChange.said(RefusedForAnotherChange.addSection(
            section: SectionAdder.suggestedNumber(existing: course.sectionNumbers),
            course: course.displayCode,
            listIsBusy: false
        ))
    }

    /// Add Section…, from the context menu or Course ▸ Add Section….
    func addSection(to course: Course) {
        // Asked again at the click (#458): a session can start between the
        // menu opening and this.
        if let refusal = workspace.structuralRefusal(
            courseCode: course.code,
            act: "add the section",
            whenBusy: "\(course.code) is previewing or deploying right now. "
                + "Stop that first, then add the section.",
            whenTheUnitWordIsRenamed: SidebarView.addSectionWaitsForTheUnitWord(course),
            waitsForAnyDeploy: true
        ) {
            addSectionRefusal = refusal
            return
        }
        addSectionCourse = course
    }

    /// Opens the local assistant for one section — the ONLY way it opens
    /// since #457 removed File's "New Assistant Window".
    func reviseWithLocalAssistant(course: Course, sectionNumber: Int, folder: URL) {
        if let refusal = workspace.reviseRefusal(
            item: .localAssistant, courseCode: course.code, sectionNumber: sectionNumber
        ) {
            reviseRefusal = refusal
            return
        }
        TipsModel.shared.noteUse(ofTheFeatureOf: .revisePagesWithAnAssistant)
        openWindow(value: AssistWindowRequest(
            courseCode: course.code,
            sectionNumber: sectionNumber,
            workingFolder: folder
        ))
    }

    /// What the sidebar tells the menu bar about the selected row.
    ///
    /// Read during the sidebar's own render, as the context menus' states
    /// are, so it follows the observable registries. The only disk reads are
    /// for the ONE selected section — its schedule and its links checklist —
    /// the same reads its context menu makes.
    var menuCommands: SidebarMenuCommands {
        var situation: SubjectMenuRules.Situation = SubjectMenuRules.Situation()
        situation.obsidianInstalled = FolderActions.obsidianIsInstalled
        situation.folderIsAway = workspace.folderIsAway
        var scheduledFor: Date? = nil
        var sectionNumber: Int? = nil
        switch workspace.selection {
        case .course:
            situation.row = .course
        case .section(let code, let number):
            situation.row = .section
            sectionNumber = number
            scheduledFor = scheduledDeployTime(courseCode: code, sectionNumber: number, generation: scheduleGeneration)
            situation.hasSchedule = scheduledFor != nil
            situation.scheduleIsBeingRemoved = workspace.scheduledDeploysBeingRemoved.contains(.section(code, number))
        case .backup:
            situation.row = .backup
            if let item = workspace.selectedBackupItem {
                situation.copying = workspace.isBeingCopied(item.courseCode)
                // Restore from Backup… waits for a Rename folder of the
                // course (#909); no course is selected on this row, so this
                // is the only hold it reads.
                situation.structuralHold = workspace.restoreOfABackupWaits(item.courseCode)
            }
        case .archived:
            situation.row = .archived
            if let item = workspace.selectedArchivedItem {
                situation.structuralHold = workspace.restoreFromArchivedWaits(item)
                situation.restoring = workspace.deleteArchiveWaits(item)
            }
        case .allBackups:
            situation.row = .allBackups
        case .referenceGroup:
            workspace.putTheSelectedGroup(into: &situation)
        case .archivedGroup:
            workspace.putTheSelectedArchivedGroup(into: &situation)
        case .archivedSection:
            situation.row = .archivedSection
        case nil:
            situation.row = .none
        }
        if let course = workspace.selectedCourse {
            situation.keptForReference = course.isKeptForReference
            // An Undo or Redo moving part of the course (#899 u7-12b) holds
            // what a rename or a busy course holds, for that moment.
            let undoing: Bool = workspace.isBeingUndone(course.code)
            situation.structuralHold = structuralHoldReason(for: course) != nil || undoing
            situation.busy = busyReason(for: course) != nil || undoing
            workspace.putTheHolds(of: course.code, into: &situation)
            situation.isTheOnlySection = sectionNumber != nil && course.sectionNumbers.count <= 1
            situation.deploying = isBeingDeployed(course)
            if let sectionNumber, let folder = workspace.workspaceURL {
                situation.sectionDeploying = CourseActivity.sectionIsBeingDeployed(
                    folderPath: folder.path, courseCode: course.code, sectionNumber: sectionNumber
                )
            }
            var blocked: Set<SubjectMenuRules.ReviseTarget> = []
            if reviseReason(.claude, course: course, sectionNumber: nil) != nil {
                blocked.insert(.claude)
            }
            if reviseReason(.codex, course: course, sectionNumber: nil) != nil {
                blocked.insert(.codex)
            }
            if reviseReason(.copilot, course: course, sectionNumber: nil) != nil {
                blocked.insert(.copilot)
            }
            if let sectionNumber,
               reviseReason(.localAssistant, course: course, sectionNumber: sectionNumber) != nil {
                blocked.insert(.localAssistant)
            }
            situation.reviseBlocked = blocked
            if let sectionNumber {
                if !course.isKeptForReference {
                    situation.hasLinksOffer = LinksChecklistOffer.read(
                        courseDirectory: course.directoryURL, section: sectionNumber
                    ) != nil
                }
            }
        }
        return SidebarMenuCommands(
            situation: situation,
            scheduledFor: scheduledFor,
            classNoun: workspace.selectedCourse?.configuration.classNoun ?? .class
        )
    }

    /// Runs a command the menu bar asked of this window's sidebar (#523),
    /// unless the row it was chosen for is no longer the selected one.
    func takeASidebarCommand() {
        guard let request = workspace.sidebarCommandRequest else {
            return
        }
        workspace.sidebarCommandRequest = nil
        if request.selection != workspace.selection {
            return
        }
        performMenuItem(request.item)
    }

    /// Runs a Course or Section menu item on whatever is selected NOW — the
    /// same functions the context menus call, so the two routes cannot
    /// disagree. Asks the rule again first: the menu may have been drawn
    /// before something started.
    func performMenuItem(_ item: SubjectMenuRules.Item) {
        if !SubjectMenuRules.enabledItems(menuCommands.situation).contains(item) {
            NSSound.beep()
            return
        }
        let course: Course? = workspace.selectedCourse
        var sectionNumber: Int? = nil
        if case .section(_, let number) = workspace.selection {
            sectionNumber = number
        }
        switch item {
        case .addSection:
            if let course {
                addSection(to: course)
            }
        case .copyAPage:
            copyPageCourse = course
        case .rename:
            workspace.beginRenamingSelectedCourse()
        case .setSchoolYear:
            if let course {
                workspace.schoolYearRequestCode = course.code
            }
        case .moveToGroup:
            // A submenu: the Course menu calls the move itself, with the
            // group chosen, through `WorkspaceModel.moveReferenceCourse`.
            break
        case .keepACopyForReference:
            keepACopyCourse = course
        case .renameGroup:
            workspace.renameGroupRequest = workspace.selectedReferenceGroup
        case .removeGroup:
            if let group = workspace.selectedReferenceGroup {
                Task { @MainActor in
                    await workspace.removeReferenceGroup(group)
                }
            }
        case .backUpNow:
            if let course {
                Task { await workspace.backUp(course) }
            }
        case .restoreFromBackup:
            workspace.backupRestoreRequest = workspace.selectedBackupItem
        case .courseReviseWithClaude, .sectionReviseWithClaude:
            if let course, let folder = workspace.workspaceURL {
                reviseWithClaude(course: course, folder: folder)
            }
        case .courseReviseWithCodex, .sectionReviseWithCodex:
            if let course, let folder = workspace.workspaceURL {
                reviseWithCodex(course: course, folder: folder)
            }
        case .courseReviseWithCopilot, .sectionReviseWithCopilot:
            if let course, let folder = workspace.workspaceURL {
                reviseWithCopilot(course: course, folder: folder)
            }
        case .sectionReviseWithLocalAssistant:
            if let course, let sectionNumber, let folder = workspace.workspaceURL {
                reviseWithLocalAssistant(course: course, sectionNumber: sectionNumber, folder: folder)
            }
        case .courseOpenInObsidian:
            if let course {
                workspace.openInObsidian(course: course, sectionNumber: sectionNumber)
            }
        case .sectionOpenInObsidian:
            // #518: the page the section's preview shows, while it shows one.
            if let course {
                workspace.openInObsidian(course: course, sectionNumber: sectionNumber, atThePreviewedPage: true)
            }
        case .courseShowInFinder:
            if let backup = workspace.selectedBackupItem {
                NSWorkspace.shared.activateFileViewerSelecting([backup.fileURL])
            } else if let archived = workspace.selectedArchivedItem {
                NSWorkspace.shared.activateFileViewerSelecting([archived.fileURL])
            } else if let course {
                FolderActions.showInFinder(course.directoryURL)
            }
        case .courseNewTerminalAtFolder:
            if let course {
                FolderActions.openTerminal(at: course.directoryURL)
            }
        case .sectionShowInFinder:
            if let course, let sectionNumber {
                FolderActions.showInFinder(course.sectionDirectoryURL(forSection: sectionNumber))
            }
        case .sectionNewTerminalAtFolder:
            if let course, let sectionNumber {
                FolderActions.openTerminal(at: course.sectionDirectoryURL(forSection: sectionNumber))
            }
        case .deleteBackup:
            if let backup = workspace.selectedBackupItem {
                workspace.requestDeleteBackup(backup)
            }
        case .deleteArchive:
            if let archived = workspace.selectedArchivedItem {
                workspace.deleteArchive(archived)
            } else if let group = workspace.selectedArchivedGroup {
                workspace.deleteArchivedGroup(group)
            }
        case .removeCourse, .removeSection:
            removeTheSelection()
        case .scheduleDeploy:
            if let course, let sectionNumber {
                scheduleRequest = ScheduledDeployRequest(course: course, sectionNumber: sectionNumber, when: nil)
            }
        case .changeDeployTime:
            if let course, let sectionNumber,
               let when = scheduledDeployTime(courseCode: course.code, sectionNumber: sectionNumber, generation: scheduleGeneration) {
                scheduleRequest = ScheduledDeployRequest(course: course, sectionNumber: sectionNumber, when: when)
            }
        case .cancelScheduledDeploy:
            if let course, let sectionNumber,
               let when = scheduledDeployTime(courseCode: course.code, sectionNumber: sectionNumber, generation: scheduleGeneration) {
                cancelScheduledDeploy(ScheduledDeployRequest(course: course, sectionNumber: sectionNumber, when: when))
            }
        case .getReadyForTheStartOfTheYear:
            if let course, let sectionNumber {
                startOfYearRequest = StartOfYearRequest(course: course, sectionNumber: sectionNumber)
            }
        case .publishPagesLinksLeadTo:
            if let course, let sectionNumber {
                openTheLinksChecklist(course: course, sectionNumber: sectionNumber)
            }
        case .openWorkingFolder, .openRecent, .newCourse, .importCoursesForReference, .restoreFromArchive, .reloadCourses,
             .courseReviseWithLocalAssistant,
             .preview, .deploy, .openInBrowser, .stopShowingDeployedFolder, .checkWebsite, .drawACircuit, .back, .forward, .reloadPage,
             .publishPages, .hidePages, .publishClassForADate, .rebuildPreview,
             .addClass,
             .reDateClasses, .makeRoomForClasses, .classDates, .rollOverToANewYear:
            // Not the sidebar's: File, Course Settings and the section
            // window own these — the assistant's functions run in the
            // section window, which shows their sheets (#457 batch B). Local
            // AI Assistant is never live on a course.
            break
        }
    }

    /// Return, pressed on a course or a group in the sidebar. True when it has
    /// been dealt with and the key should go no further.
    ///
    /// A group opens Rename Group…, through that item's own rule (ruling
    /// 213.8). Only a row in the list answers: a course is renamed in its row.
    /// A section's row is a different thing to
    /// have selected, and renaming the course it belongs to because Return
    /// was pressed on Section 2 is not what anybody meant — Course ▸ Rename
    /// is there for that, in the menu named for what it acts on (#457).
    func beginRenamingFromTheKeyboard() -> Bool {
        if workspace.renamingCourseCode != nil {
            return false
        }
        if !workspace.selectedRowIsInTheList {
            return false
        }
        guard let item = SubjectMenuRules.returnKeyItem(for: menuCommands.situation) else {
            return false
        }
        if item == .renameGroup {
            performFromTheKeyboardOrAButton(item)
            return true
        }
        if workspace.courseThatCanBeRenamed == nil {
            return false
        }
        if workspace.renameIsUnavailableReason != nil {
            // Refused audibly rather than silently — the course's own menu
            // says why, and a key that does nothing at all reads as broken.
            NSSound.beep()
            return true
        }
        workspace.whenTheFolderIsThere {
            workspace.beginRenamingSelectedCourse()
        }
        return true
    }

    /// A menu item run by a key or the − button. The menu bar's own way
    /// (`MenuRoute`) has asked already whether the working folder is there;
    /// these ask here (#1068, ruling 225.5). An item that is greyed only
    /// beeps, as before.
    func performFromTheKeyboardOrAButton(_ item: SubjectMenuRules.Item) {
        if !SubjectMenuRules.enabledItems(menuCommands.situation).contains(item) {
            NSSound.beep()
            return
        }
        workspace.whenTheFolderIsThere {
            performMenuItem(item)
        }
    }

    /// Delete, pressed with a sidebar row selected: runs the item the menu
    /// bar would — Remove Course, Remove Section, Remove Group, Delete Backup
    /// or Delete Archive — through `performMenuItem`, which asks the same rule the
    /// menu greys by (so nothing on a reference section, nothing under a
    /// sheet: a beep, as for any greyed item). Only on a row that is in the
    /// list (`deleteCommand`), asked again here.
    func deleteKeyPressed() {
        if !workspace.selectedRowIsInTheList {
            return
        }
        guard let item = SubjectMenuRules.deleteKeyItem(for: menuCommands.situation.row) else {
            return
        }
        performFromTheKeyboardOrAButton(item)
    }

    /// The −, the menus and the Delete key: removes the selected course or
    /// section at once (#1002, Round 42 number 3), since Edit ▸ Undo takes it
    /// back. The work is `WorkspaceModel.remove`'s, where a test drives it.
    func removeTheSelection() {
        guard let removal = workspace.removalOfTheSelection() else {
            return
        }
        Task { showWhatARemovalDid(await workspace.remove(removal, showAgain: showWhatARemovalDid)) }
    }

    /// The alert for a removal that could not go ahead, and the clocks
    /// redrawn. Nil: nothing was tried.
    func showWhatARemovalDid(_ result: ScheduledDeployCleanup.RemovalResult?) {
        guard let result else {
            return
        }
        if let problem = result.problem {
            if problem == ScheduledDeployCleanup.removeCourseObsidianDidNotClose {
                removalProblemTitle = EditUndoWording.obsidianDidNotCloseTitle
            } else {
                removalProblemTitle = "Could not remove"
            }
            removalProblem = problem
        }
        // A deploy turned off on the way out must not leave its badge
        // behind on a section that is still here.
        scheduleGeneration += 1
    }
}

/// One section's scheduled deploy, as the sidebar's sheet and alert pass it
/// around. `when` is nil while asking for a time, and carries the agent's own
/// moment when it is removed (#1091: removing it asks nothing first).
struct ScheduledDeployRequest: Identifiable {

    // MARK: - Stored properties

    let course: Course
    let sectionNumber: Int

    /// When the section's deploy is already set for, or nil when none is.
    let when: Date?

    // MARK: - Computed properties

    /// The time the Schedule Deploy sheet opens holding: the one already
    /// set (Change Deploy Time…, #525), or tomorrow morning.
    var startingMoment: Date {
        return when ?? ScheduleDeploySheet.defaultMoment()
    }

    /// The action Edit > Undo names (#525, ruling 143).
    var actionKey: String {
        if when == nil {
            return ScheduledDeploy.setActionKey
        }
        return ScheduledDeploy.changeActionKey
    }

    var id: String {
        return "\(course.code)-section\(sectionNumber)"
    }
}

/// One course's row: its code, or a field to type a new one into.
///
/// Which of the two it is arrives as a plain `Bool` rather than being read
/// from the window's model here, because a row inside a `List` cannot be
/// relied on to observe that model — see the note at the sidebar's own body,
/// where the read happens instead.
struct CourseRowLabel: View {

    // MARK: - Stored properties

    let course: Course

    /// Decided by the sidebar rather than read here — see the note where it
    /// is read.
    let isBeingRenamed: Bool

    /// Whether a copy of the course is being zipped right now (#351).
    var isBeingCopied: Bool = false

    /// Whether a Rename folder of the course is under way, in any window
    /// (#899 U4b): its Preview, Deploy and section actions are greyed
    /// meanwhile, and this row says why, as it does for a copy.
    var isRenamingAFolder: Bool = false

    /// The code typed for the course while it is being renamed (#899 pm-5),
    /// or nil.
    var renamingTo: String? = nil

    /// The words of the warning beside a course whose unit plans may still
    /// be open (#1087, ruling 187), or nil for no warning.
    var plansStillOpen: String? = nil

    /// What a section folded away under this row is busy with, or nil
    /// (#1089).
    var sectionsWork: String? = nil

    // MARK: - Computed properties

    /// What the row's small spinner says the course is busy with, or nil
    /// when it shows none: a copy being zipped first, then a rename.
    var workUnderWay: String? {
        return CourseRowLabel.workUnderWay(
            isBeingCopied: isBeingCopied, isRenamingAFolder: isRenamingAFolder, isRenamingTheCourse: renamingTo != nil
        )
    }

    var body: some View {
        if let renamingTo {
            // After Return, until the course appears under its new code
            // (#899 pm-5, Russell's ruling): the code typed stays, greyed
            // because nothing more can be typed, with the small wheel after
            // it. The HIG's Progress indicators page: spinners are "good for
            // communicating progress within a small area, such as within a
            // text field or next to a specific control", and "Keep progress
            // indicators moving". The line returns to normal on the
            // rename's own answer, never after a time.
            HStack(spacing: 6) {
                CourseCodeLabel(code: renamingTo)
                    .foregroundStyle(.secondary)
                if let workUnderWay {
                    ProgressView()
                        .controlSize(.small)
                        .accessibilityLabel(workUnderWay)
                        .help(workUnderWay)
                        .accessibilityIdentifier("courseBeingRenamed-\(course.code)")
                }
            }
        } else if isBeingRenamed {
            CourseCodeField(course: course)
        } else {
            // `displayCode`, not `code`: decision (h) — a teacher reads
            // ICS3U, never the folder name. The year group above this row
            // already says 2025–26, so the suffix would be redundant as
            // well as wrong.
            HStack(spacing: 6) {
                CourseCodeLabel(code: course.displayCode)
                // A copy of the course is being zipped (#351) — a backup, or
                // the archive before a restore or removal. The row says so
                // rather than the window going quiet for the minute it takes.
                //
                // A Rename folder under way is marked the same way (U4b part
                // seven's review, L2), so a window whose section's Preview
                // and Deploy are greyed by a rename in another window shows
                // why.
                if let workUnderWay {
                    ProgressView()
                        .controlSize(.small)
                        .accessibilityLabel(workUnderWay)
                        .help(workUnderWay)
                        .accessibilityIdentifier(
                            isBeingCopied ? "courseBeingCopied-\(course.code)" : "courseRenamingAFolder-\(course.code)"
                        )
                } else if let sectionsWork {
                    ProgressView()
                        .controlSize(.small)
                        .accessibilityLabel(sectionsWork)
                        .help(sectionsWork)
                        .accessibilityIdentifier("courseSectionsWorking-\(course.code)")
                }
                if let plansStillOpen {
                    // At the row's trailing edge, as a section's is.
                    Spacer()
                    SectionRowProblemBadge(mark: .warning)
                        .help(plansStillOpen)
                        .accessibilityLabel(Text(plansStillOpen))
                        .accessibilityIdentifier("plansStillOpenBadge-\(course.code)")
                }
            }
        }
    }

    // MARK: - Functions

    /// The spinner's words for what the course is busy with, or nil.
    static func workUnderWay(isBeingCopied: Bool, isRenamingAFolder: Bool, isRenamingTheCourse: Bool = false) -> String? {
        if isBeingCopied {
            return "Saving a copy"
        }
        if isRenamingTheCourse {
            return "Renaming the course"
        }
        if isRenamingAFolder {
            return "Renaming a folder"
        }
        return nil
    }
}

/// A course's code in its sidebar row, with the whole code on hover only
/// when the row cuts it short (#997, D44).
///
/// A 12-character code, the most a code may have, is cut short at the
/// sidebar's default width. The HIG's Text fields page: "Consider using an
/// expansion tooltip to show the full version of clipped or truncated
/// text." That tooltip is for text that is cut short, so a code that fits
/// carries no tag repeating it. `ViewThatFits` decides which version shows,
/// at layout time and again whenever the sidebar is resized: the plain
/// label when the whole code fits, and the same label with `.help(code)`,
/// cut short, when it does not.
struct CourseCodeLabel: View {

    // MARK: - Stored properties

    /// The code as a teacher reads it (`displayCode`).
    let code: String

    // MARK: - Computed properties

    var body: some View {
        ViewThatFits(in: .horizontal) {
            label
            label
                .help(code)
        }
    }

    var label: some View {
        return Label(code, systemImage: "books.vertical")
            .lineLimit(1)
    }
}

/// The in-place editor for a course's code, behaving the way Finder's own
/// rename does: the whole code arrives selected, Return commits it, Escape
/// puts it back, and clicking away commits — but only if what was typed can
/// actually be used.
///
/// The reason for a code being refused is shown UNDER the field rather than
/// in an alert. An alert would take focus off the field the moment the
/// teacher pressed Return, which is exactly when they most want to keep
/// typing; and the New Course wizard already explains a bad code this way,
/// so the two fields answer the same question in the same voice.
struct CourseCodeField: View {

    // MARK: - Stored properties

    @Environment(WorkspaceModel.self) var workspace

    let course: Course

    /// What is in the field. Starts as the code the course already has, so
    /// pressing Return straight away is a no-op rather than a surprise.
    @State var text: String

    @FocusState var isFocused: Bool

    // MARK: - Computed properties

    /// Why what has been typed cannot be used, live — asked of the model,
    /// which asks the same question when Return is pressed, so what the
    /// field shows and what it refuses cannot come apart.
    var problem: String? {
        return workspace.renameFieldProblem(course, typed: text)
    }

    // MARK: - Initializer

    init(course: Course) {
        self.course = course
        _text = State(initialValue: course.code)
    }

    // MARK: - Body

    var body: some View {
        HStack(spacing: 6) {
            Image(systemName: "books.vertical")

            // The field and its message share ONE solid card, and that is
            // what makes the MESSAGE readable.
            //
            // A course renamed from Return or Course ▸ Rename is SELECTED
            // while it is being renamed, so this row is drawing on the
            // selection colour — and everything inside a selected sidebar
            // row is tinted to sit on it. (The context menu selects the row
            // first, Finder-style, since #457.) Red-on-blue for the message
            // was the result. Painting a card in the system's own
            // text-background colour takes it off the selection entirely, and
            // because that colour is semantic it is white in Light Mode and
            // near-black in Dark without a second code path.
            //
            // The FIELD wears the bordered style every field wears (#457:
            // no exemptions). It was `.plain` inside this card's own stroke
            // until then; the bezel draws its own text background, so the
            // field reads on the selection without the card, and the card
            // lost its stroke so the two borders do not nest.
            VStack(alignment: .leading, spacing: 2) {
                TextField("Course code", text: $text)
                    .borderedTextField()
                    .refusedEntry(problem)
                    .foregroundStyle(Color(nsColor: .textColor))
                    .focused($isFocused)
                    // Its placeholder's words (#1012), as the Filter field
                    // above the list is named by its own.
                    .accessibilityLabel(Text("Course code"))
                    .accessibilityIdentifier("renameField")
                    .onSubmit {
                        commit()
                    }
                    .onExitCommand {
                        workspace.renamingCourseCode = nil
                    }
                    .onChange(of: isFocused) {
                        if !isFocused {
                            commitOnLeaving()
                        }
                    }

                if let problem {
                    RefusedEntry.sentence(problem)
                        .font(.caption)
                        // Short enough to fit, and allowed to wrap rather
                        // than truncate if a longer one ever arrives: half a
                        // sentence with an ellipsis explains nothing.
                        .fixedSize(horizontal: false, vertical: true)
                        .accessibilityIdentifier("renameProblem")
                }
            }
            .padding(.horizontal, 3)
            .padding(.vertical, 3)
            .background(
                RoundedRectangle(cornerRadius: 6)
                    .fill(Color(nsColor: .textBackgroundColor))
            )
        }
        .onAppear {
            isFocused = true
            selectEverything()
        }
    }

    // MARK: - Functions

    /// Return: rename if the code can be used, and refuse audibly if it
    /// cannot. The reason is already on screen under the field, so saying it
    /// again in an alert would only take the field away.
    func commit() {
        let renamed: Bool = workspace.renameFromTheField(course, typed: text)
        if !renamed {
            NSSound.beep()
        }
    }

    /// Clicking away is a commit, as it is in Finder — but a code that
    /// cannot be used reverts instead, rather than putting an alert in front
    /// of a teacher who has already moved on to something else.
    func commitOnLeaving() {
        // SWITCHING APPS IS NOT CLICKING AWAY, and the difference is not
        // cosmetic: a focused field cannot hold focus while its app is
        // inactive, so without this check the field closes itself the moment
        // the teacher looks at Obsidian — or, on a Mac where Plantoir was
        // never brought to the front, the instant it opens. Found exactly
        // that way: the field appeared and vanished again before anything
        // could be typed into it.
        if !NSApplication.shared.isActive {
            return
        }
        // Only while this row is still the one being edited. The rename
        // itself clears that, and focus leaves immediately afterwards, so
        // without this check a successful rename would ask for a second one.
        if workspace.renamingCourseCode != course.code {
            return
        }
        // The rename this field handed on has begun (#899 pm-5): the field
        // goes because the line now shows the rename under way, not because
        // the teacher clicked away.
        if workspace.courseRenameTarget(course.code) != nil {
            return
        }
        if problem != nil {
            workspace.renamingCourseCode = nil
            return
        }
        workspace.rename(course, to: text)
    }

    /// Hands the field over with the whole code selected, the way Finder
    /// hands over a name — replacing it outright is the commonest edit, and
    /// a teacher who wants to keep part of it can still click into it.
    ///
    /// SwiftUI has no way to ask for this, so it is asked of the field
    /// editor — the shared NSTextView a text field borrows while it has
    /// focus — one pass of the run loop later, once focus has landed.
    ///
    /// That deferral papers over the same kind of focus race as the
    /// sidebar's `.onChange(of: workspace.selection)`: it waits for focus
    /// rather than being told focus arrived. A Task on the main actor, not
    /// a main-queue block, only for the house style — the two run at the
    /// same point (never `Task.immediate`, which would run before focus has
    /// landed and find no field editor). See #293 for where that race has
    /// already cost a test.
    func selectEverything() {
        Task { @MainActor in
            guard let editor = NSApp.keyWindow?.firstResponder as? NSTextView else {
                return
            }
            editor.selectAll(nil)
        }
    }
}

/// The outside doors' failure alerts — "Claude didn't open", "Codex
/// didn't open" and "GitHub Copilot didn't open" — lifted out of `SidebarView.body`.
///
/// Not a tidy-up. Adding the second alert pushed the sidebar's modifier chain
/// past what the Swift type-checker will finish, and the build failed with
/// "the compiler is unable to type-check this expression in reasonable time"
/// pointing at an unrelated alert two hundred lines away. One modifier in the
/// chain, whose own body is type-checked on its own, is the smallest cut that
/// puts it back — and it keeps the two doors' failure paths side by side,
/// which is where they belong.
private struct OutsideAgentAlerts: ViewModifier {

    // MARK: - Stored properties

    @Binding var claudeProblem: String?

    @Binding var codexProblem: String?

    @Binding var copilotProblem: String?

    @Binding var reviseRefusal: WorkspaceModel.ReviseRefusal?

    // MARK: - Functions

    func body(content: Content) -> some View {
        content
            .alert(ClaudeCodeLauncher.didNotOpenTitle, isPresented: presentation(of: $claudeProblem)) {
                Button("OK") {
                    claudeProblem = nil
                }
            } message: {
                Text(claudeProblem ?? "")
            }
            .alertLook(.claudeDidNotOpen)
            .alert(CodexLauncher.didNotOpenTitle, isPresented: presentation(of: $codexProblem)) {
                Button("OK") {
                    codexProblem = nil
                }
            } message: {
                Text(codexProblem ?? "")
            }
            .alertLook(.codexDidNotOpen)
            .alert(CopilotLauncher.didNotOpenTitle, isPresented: presentation(of: $copilotProblem)) {
                Button("OK") {
                    copilotProblem = nil
                }
            } message: {
                Text(copilotProblem ?? "")
            }
            .alertLook(.copilotDidNotOpen)
            .alert(
                reviseRefusal?.title ?? "",
                isPresented: Binding(
                    get: { reviseRefusal != nil },
                    set: { isPresented in
                        if !isPresented {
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
            .alertLook(.reviseWithCannotStart)
    }

    /// An alert wants a `Bool`; what the sidebar holds is the sentence itself,
    /// or nothing.
    private func presentation(of problem: Binding<String?>) -> Binding<Bool> {
        return Binding(
            get: { problem.wrappedValue != nil },
            set: { isPresented in
                if !isPresented {
                    problem.wrappedValue = nil
                }
            }
        )
    }
}

/// What the sidebar does about a Claude, Codex or GitHub Copilot session holding a course from another
/// program (#458): keeps the window's snapshot of held courses fresh, and
/// says why "Add Section…" refused at the click. A modifier of its own so
/// the sidebar's body stays small enough to type-check.
private struct OutsideSessionHolds: ViewModifier {

    // MARK: - Stored properties

    let workspace: WorkspaceModel

    @Binding var addSectionRefusal: String?

    // MARK: - Functions

    func body(content: Content) -> some View {
        content
            .alert("Could not add a section", isPresented: Binding(
                get: { addSectionRefusal != nil },
                set: { isPresented in
                    if !isPresented {
                        addSectionRefusal = nil
                    }
                }
            )) {
                Button("OK") {
                    addSectionRefusal = nil
                }
            } message: {
                Text(addSectionRefusal ?? "")
            }
            .alertLook(.sectionNotAdded)
            // Which courses a Claude, Codex or GitHub Copilot session elsewhere is holding: read when
            // the folder is shown, and again whenever Plantoir becomes the
            // active app — a session is opened and closed in Terminal, so
            // coming back is when the answer changes. Every click that acts
            // on it reads the disk itself.
            .task(id: workspace.workspaceURL) {
                workspace.refreshCoursesRevisedElsewhere()
            }
            .onReceive(NotificationCenter.default.publisher(for: NSApplication.didBecomeActiveNotification)) { _ in
                workspace.refreshCoursesRevisedElsewhere()
            }
    }
}

/// The three alerts a course rename can raise — Obsidian has the course open,
/// the rename failed, the rename had a consequence worth saying — lifted out
/// of `SidebarView.body` for the same reason as `OutsideAgentAlerts` (#613).
///
/// Not a tidy-up, and the third time this chain has hit the limit. With these
/// three alerts inside it, Xcode 27 (Swift 6.4) gave up on `SidebarView.body`
/// with "unable to type-check this expression in reasonable time", and Xcode
/// 26.6 (Swift 6.3.3) took 12,430 ms over it — finishing, but at the edge.
/// With them here, the body type-checks in 249 ms under 26.6 and 219 ms under
/// 27 (measured 2026-10-22 with `-warn-long-function-bodies`). One modifier
/// whose body is checked on its own is the smallest cut that puts it back,
/// and it keeps the rename's three answers side by side.
///
/// Adding a modifier to `SidebarView.body`? Put it in a group like this one
/// rather than in the chain, and build before calling it done.
private struct CourseRenameAlerts: ViewModifier {

    // MARK: - Stored properties

    let workspace: WorkspaceModel

    // MARK: - Computed properties

    private var obsidianRenameRequestIsPresented: Binding<Bool> {
        return Binding(
            get: { workspace.obsidianRenameRequest != nil },
            set: { isPresented in
                if !isPresented {
                    workspace.obsidianRenameRequest = nil
                }
            }
        )
    }

    private var renameNoticeIsPresented: Binding<Bool> {
        return Binding(
            get: { workspace.renameNotice != nil },
            set: { isPresented in
                if !isPresented {
                    workspace.renameNotice = nil
                }
            }
        )
    }

    // MARK: - Functions

    func body(content: Content) -> some View {
        content
            // Asked BEFORE the rename, because the answer decides whether
            // Obsidian is closed first. Two buttons on purpose: there is no
            // third answer that leaves Obsidian showing the truth.
            .alert(
                CourseRenamer.obsidianHoldTitle(course: workspace.obsidianRenameRequest?.course.code ?? ""),
                isPresented: obsidianRenameRequestIsPresented,
                presenting: workspace.obsidianRenameRequest
            ) { request in
                Button("Close Obsidian and Rename") {
                    workspace.obsidianRenameRequest = nil
                    Task {
                        await workspace.renameClosingObsidian(request)
                    }
                }
                Button("Cancel", role: .cancel) {
                    workspace.obsidianRenameRequest = nil
                }
                .keyboardShortcut(.cancelAction)
            } message: { request in
                Text(CourseRenamer.obsidianQuestion(openVaultCount: request.openVaultPaths.count))
            }
            .alertLook(.closeObsidianAndRename)
            // Cancel and Try Again, or OK alone (ruling 227.6). Try Again acts
            // once this alert has gone, so the question about Obsidian, or the
            // next refusal, can be shown.
            .stoppedChangeAlert(workspace.renameProblem?.said, leave: {
                workspace.renameProblem = nil
            }, tryAgain: {
                workspace.tryTheRenameAgain()
            })
            // Shown only when the rename had a consequence beyond itself. An
            // ordinary rename says nothing at all: a teacher who has just watched
            // the row change does not need an alert to confirm it.
            .alert(
                workspace.renameNotice?.title ?? "",
                isPresented: renameNoticeIsPresented,
                presenting: workspace.renameNotice
            ) { _ in
                Button("OK") {
                    workspace.renameNotice = nil
                }
            } message: { notice in
                Text(notice.message)
            }
            .alertLook(.renameChangedAScheduledDeploy)
    }
}

/// A section's name in the sidebar, with the one mark its row shows (#1089).
///
/// The marks are the system's own: the small spinner (HIG, Progress
/// indicators: "Spinners are small and unobtrusive, so they’re useful for
/// asynchronous background tasks"), and SF Symbols in the row's secondary
/// style, which follows a selected row's colour. Nothing here animates but
/// the spinner, which is the system's to still for Reduce Motion.
struct SectionRowLabel: View {

    // MARK: - Stored properties

    let sectionNumber: Int

    let systemImage: String

    /// The mark, or nil for none.
    let mark: SectionRowMark?

    /// What the mark means, for the pointer and for VoiceOver.
    let help: String

    let markIdentifier: String

    // MARK: - Computed properties

    var body: some View {
        HStack {
            Label("Section \(sectionNumber)", systemImage: systemImage)
            Spacer()
            // The widest mark, never seen: it keeps the place.
            Image(systemName: "eyeglasses")
                .hidden()
                .overlay(alignment: .trailing) {
                    if let mark {
                        glyph(for: mark)
                            .help(help)
                            .accessibilityLabel(Text(help))
                            .accessibilityIdentifier(markIdentifier)
                    }
                }
        }
    }

    // MARK: - Functions

    @ViewBuilder
    func glyph(for mark: SectionRowMark) -> some View {
        switch mark {
        case .deploying, .buildingThePreview:
            ProgressView()
                .controlSize(.small)
        case .deployStopped(let failed):
            SectionRowProblemBadge(mark: failed ? .blocking : .warning)
        case .problems:
            SectionRowProblemBadge(mark: .warning)
        case .deployed:
            Image(systemName: "checkmark")
                .foregroundStyle(.secondary)
        case .previewOpen:
            Image(systemName: "eyeglasses")
                .foregroundStyle(.secondary)
        case .setForLater:
            Image(systemName: "clock")
                .foregroundStyle(.secondary)
        }
    }
}

/// The one mark of a problem on a section row: the triangle for problems in
/// the section or a scheduled deploy that Plantoir did not start, the red
/// circle for a scheduled deploy that failed (#994, D38; ruling 278.2); and
/// on a course row, the triangle for unit plans that may still be open
/// (#1087). It wears `StatusColour`'s style,
/// which on a selected row gives way to the row's own text colour: the
/// orange triangle measured 1.45:1 on the blue selection in Light, white
/// there is 5.37:1 (HIG, Color: "Make sure all your app's colors work well
/// in light, dark, and increased contrast contexts").
struct SectionRowProblemBadge: View {

    // MARK: - Stored properties

    let mark: StatusColour

    // MARK: - Computed properties

    var body: some View {
        Image(systemName: mark.filledSymbolName)
            .foregroundStyle(mark.style)
    }
}
