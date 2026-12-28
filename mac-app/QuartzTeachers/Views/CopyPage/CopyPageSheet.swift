import AppKit
import SwiftUI

/// "Copy a Page from This Course…" — one page of one course, with the
/// pictures and files it shows, landing in a course the teacher teaches.
///
/// Three questions, then what will happen, then what did. The copy ALWAYS
/// arrives hidden from students in every section of the course it lands in,
/// and nothing already there is ever changed or written over — those two are
/// the whole shape of this sheet and are said on screen rather than assumed.
///
/// **The backup is taken once per sheet, not once per press.** A real course
/// zips to 467 MB in about ten seconds, so five presses of "Copy another"
/// would be fifty seconds of waiting and 2.3 GB of copies — and a second
/// backup taken after the first copy is a way back that already contains the
/// first copy, which is worth less than the one before it.
struct CopyPageSheet: View {

    // MARK: - Types

    /// Where the sheet is.
    enum Stage: Equatable {
        case choosing
        case working
        case checking
        case savingACopy
        case copying
        case finished
    }

    // MARK: - Stored properties

    /// The course the menu item was chosen on — live or kept for reference.
    /// It is only ever READ.
    let source: Course

    @Environment(\.dismiss) var dismiss
    @Environment(WorkspaceModel.self) var workspace

    @State var picker: PagePickerModel = PagePickerModel()
    @State var sourceFacts: CopyCourseFacts?

    /// The destination's facts, read ONCE per choice of course rather than
    /// during every body evaluation.
    ///
    /// Reading them asks the file system whether each shared folder is really
    /// on disk, and a computed property doing that is a `stat` per folder per
    /// redraw — eleven of them on a real course, for every keystroke in the
    /// page field.
    ///
    /// The ONE record of which course is chosen: the menu shows its code and
    /// the folders are its folders, so the two cannot be of different courses
    /// (#1147).
    @State var destinationFacts: CopyCourseFacts?
    @State var destinationFolderName: String = ""
    @State var stage: Stage = .choosing

    /// The backup taken before the first write of this sheet session, by its
    /// file name — which is also what is shown at the end and what goes on
    /// the trail.
    @State var backupFileName: String?

    @State var outcome: CoursePageCopyOutcome?
    @State var problem: String?

    /// What a full disk stopped, while the sheet waits to be tried again.
    @State var stoppedByAFullDisk: CopyStoppedByAFullDisk?

    /// Whether the pages this page links to come along. Russell's one
    /// checkbox, on by default.
    @State var alsoCopiesLinkedPages: Bool = true

    /// The plan the teacher is looking at, when there is a checklist to show.
    @State var shownPlan: CoursePageCopyPlan?

    /// The linked pages still ticked, by lowercased title.
    @State var keptLinkedPages: Set<String> = []

    /// Every linked page the FIRST plan found — the checklist's ROWS, which
    /// never change while the sheet is open. Unticking used to remove a page
    /// from the plan and therefore from the list, so it could not be put back
    /// or even seen.
    @State var candidates: [CopiedPagePlacement] = []

    // MARK: - Computed properties

    /// The courses a copy may land in: the ones the teacher teaches, never a
    /// course kept for reference, never the source itself, and never one with
    /// no shared folder to land in.
    var destinations: [Course] {
        var result: [Course] = []
        for candidate in workspace.courses {
            if candidate.isKeptForReference {
                continue
            }
            if candidate.code == source.code {
                continue
            }
            // The comment above is the rule, so it is applied rather than
            // described: a course whose shared folders are all missing from
            // disk has nowhere for a page to land, and offering it leads to a
            // disabled Copy button with no sentence beside it.
            if CopyCourseFacts.read(from: candidate).sharedFolderNames.isEmpty {
                continue
            }
            result.append(candidate)
        }
        result.sort { first, second in
            return first.displayCode.localizedStandardCompare(second.displayCode) == .orderedAscending
        }
        return result
    }

    /// The chosen course's code, as the menu shows it.
    var destinationCode: String {
        return destinationFacts?.code ?? ""
    }

    /// The menu of courses: a choice reads that course and its folders at
    /// once, in the choice itself.
    var destinationChoice: Binding<String> {
        return Binding<String>(
            get: {
                return destinationCode
            },
            set: { (chosenCode: String) in
                choose(destinationCode: chosenCode)
            }
        )
    }

    var destinationCourse: Course? {
        for candidate in destinations where candidate.code == destinationCode {
            return candidate
        }
        return nil
    }

    var destinationFolderNames: [String] {
        return destinationFacts?.sharedFolderNames ?? []
    }

    /// Why Copy is not available right now, or nil.
    var refusal: String? {
        // The source's rename is asked FIRST (#1067): a course whose folders
        // are being moved may read as having no pages, and the rename is
        // asked first everywhere (`CourseActivity.structuralHoldReason`).
        if let workspaceURL = workspace.workspaceURL {
            if let sourceRefusal = CopyPageSheet.whyTheSourceWaits(
                workspacePath: workspaceURL.path, source: source
            ) {
                return sourceRefusal
            }
        }
        if picker.pages.isEmpty {
            return CopyPageWording.thisCourseHasNoPagesToCopy(
                course: sourceFacts?.displayName ?? source.displayCode
            )
        }
        guard let destinationCourse else {
            return CopyPageWording.thereIsNoCourseToCopyInto
        }
        if destinationFolderNames.isEmpty {
            return CopyPageWording.thatCourseHasNowhereToPutIt(
                course: destinationCourse.displayCode
            )
        }
        if let workspaceURL = workspace.workspaceURL {
            return CopyPageSheet.whyTheDestinationWaits(
                workspacePath: workspaceURL.path, destination: destinationCourse
            )
        }
        return nil
    }

    /// Why the press is refused while either course is being changed whole
    /// outside Undo (#1070), or nil. The button is greyed by it with no line,
    /// as everything such a change greys is.
    var refusedForAnotherChange: String? {
        guard let workspaceURL = workspace.workspaceURL, let page = picker.chosenPage, let destinationCourse else {
            return nil
        }
        return CopyPageSheet.whyAnotherChangeRefuses(
            page: page.pageName, workspacePath: workspaceURL.path, source: source, destination: destinationCourse
        )
    }

    var canCopy: Bool {
        return stage == .choosing
            && picker.chosenPage != nil
            && destinationCourse != nil
            && !destinationFolderName.isEmpty
            && refusal == nil
    }

    var request: CoursePageCopyRequest? {
        guard let sourceFacts, let destinationFacts, let page = picker.chosenPage else {
            return nil
        }
        return CoursePageCopyRequest(
            source: sourceFacts,
            page: page,
            destination: destinationFacts,
            destinationFolderName: destinationFolderName,
            alsoCopiesLinkedPages: alsoCopiesLinkedPages,
            keptLinkedPages: stage == .checking ? keptLinkedPages : nil
        )
    }

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            if stage == .finished, let outcome {
                result(outcome)
            } else if stage == .checking, let shownPlan {
                checklist(shownPlan)
            } else {
                questions
            }

            if let problem {
                StatusColour.blocking.sentence(problem)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("copyPageProblem")
            }

            if let stoppedByAFullDisk {
                CopyPageStoppedView(stopped: stoppedByAFullDisk)
            }

            buttons
        }
        .padding([.horizontal, .bottom], 20)
        .sheetTitle(CopyPageWording.sheetTitle(course: sourceFacts?.displayName ?? source.displayCode))
        .frame(width: 480)
        // The work is started as a Task that outlives this view, so a sheet
        // dismissed mid-backup would go on writing files, reloading the
        // sidebar and putting a line on the trail after the teacher believed
        // they had stopped. Cancel is already disabled then; this closes the
        // other ways out.
        .interactiveDismissDisabled(stage == .savingACopy || stage == .copying || stage == .working)
        // The list is rendered HERE, at the top level of the sheet — never
        // inside the form above. See `SearchablePicker`'s header for what
        // happens otherwise: the card renders at a stuck zero frame and is
        // simply invisible.
        .overlayPreferenceValue(SearchablePickerAnchorKey.self) { anchor in
            GeometryReader { proxy in
                if picker.isShowingSuggestions, let anchor, stage == .choosing {
                    SearchablePickerOverlay(
                        fieldFrame: proxy[anchor],
                        sections: picker.sections,
                        highlightedRowId: picker.highlightedRowId,
                        emptyMessage: CopyPageWording.noPagesMatch,
                        onSelect: { page in
                            picker.choose(page)
                            proposeAFolder()
                        },
                        rowIdentifier: { page in
                            return "copyPageRow-\(page.id)"
                        },
                        row: { page, isHighlighted in
                            PagePickerRow(page: page, isHighlighted: isHighlighted)
                        }
                    )
                    .transition(.opacity.combined(with: .offset(y: -6)))
                }
            }
            .animation(
                .easeOut(duration: 0.12),
                value: PagePickerListChange(
                    isShown: picker.isShowingSuggestions, rowIds: picker.visibleRowIds
                )
            )
        }
        .onAppear {
            loadTheSource()
        }
    }

    // MARK: - The three questions

    @ViewBuilder
    var questions: some View {
        LabeledContent(CopyPageWording.whichPage) {
            SearchablePickerField(
                text: $picker.searchText,
                isFocused: $picker.isFieldFocused,
                prompt: CopyPageWording.pagePickerPrompt,
                fieldIdentifier: "copyPagePicker",
                onEscape: {
                    // Exactly what is drawn (the overlay's own condition),
                    // so Escape is consumed only while a list is on screen.
                    let listWasOpen: Bool = picker.isShowingSuggestions && stage == .choosing
                    picker.dismissSuggestions()
                    return listWasOpen
                },
                onRevealRequested: {
                    // A toggle, not an open: a real combo box's arrow closes
                    // its popup as readily as it opens it.
                    if picker.isShowingSuggestions {
                        picker.dismissSuggestions()
                    } else {
                        picker.reveal()
                    }
                },
                onMoveHighlight: { delta in
                    return picker.moveHighlight(by: delta)
                },
                onCommitHighlight: {
                    let took: Bool = picker.commitHighlight()
                    if took {
                        proposeAFolder()
                    }
                    return took
                }
            )
            .onChange(of: picker.searchText) {
                picker.noteTyping()
            }
        }

        Picker(CopyPageWording.whichCourse, selection: destinationChoice) {
            ForEach(destinations) { candidate in
                Text(candidate.displayCode).tag(candidate.code)
            }
        }
        .accessibilityIdentifier("copyPageDestinationCourse")

        Picker(CopyPageWording.whichFolder, selection: $destinationFolderName) {
            ForEach(destinationFolderNames, id: \.self) { name in
                Text(name).tag(name)
            }
        }
        .accessibilityIdentifier("copyPageDestinationFolder")

        Toggle(CopyPageWording.alsoCopyLinkedPages, isOn: $alsoCopiesLinkedPages)
            .accessibilityIdentifier("copyPageAlsoLinked")

        VStack(alignment: .leading, spacing: 4) {
            Text(CopyPageWording.copiesStartHidden)
            Text(CopyPageWording.nothingIsWrittenOver)
            Text(CopyPageWording.datesAreKept)
        }
        .font(.callout)
        .foregroundStyle(.secondary)
        .fixedSize(horizontal: false, vertical: true)

        if let refusal {
            Text(refusal)
                .foregroundStyle(.secondary)
                .accessibilityIdentifier("copyPageRefusal")
        }

        if stage == .savingACopy {
            HStack(spacing: 8) {
                ProgressView().controlSize(.small)
                Text(CopyPageWording.savingACopyFirst(
                    course: destinationCourse?.displayCode ?? ""
                ))
            }
            .font(.callout)
            .foregroundStyle(.secondary)
        }
    }

    // MARK: - The pages this one links to

    /// The checklist, as its own view so it can be rendered — and LOOKED at
    /// — without a window, a workspace or a sheet around it.
    @ViewBuilder
    func checklist(_ plan: CoursePageCopyPlan) -> some View {
        CopyPageChecklist(
            candidates: candidates,
            chosenPage: picker.chosenPage?.pageName ?? "",
            plan: plan,
            courseName: destinationFacts?.displayName ?? "",
            folderName: destinationFolderName,
            sourceNoun: source.configuration.classNoun,
            cap: stoppedByAFullDisk == nil
                ? CopyPageChecklist.tallestList
                : CopyPageChecklist.tallestListAboveAStoppedCopy,
            kept: Binding(
                get: { return keptLinkedPages },
                set: { updated in
                    keptLinkedPages = updated
                    replan()
                }
            )
        )
    }

    // MARK: - What happened

    /// The result, as its own view so its height can be measured without a
    /// sheet, a workspace or a copy having been made (#365).
    @ViewBuilder
    func result(_ outcome: CoursePageCopyOutcome) -> some View {
        CopyPageResultView(
            outcome: outcome,
            sourceNoun: source.configuration.classNoun,
            courseCode: destinationCourse?.displayCode ?? "",
            folderName: destinationFolderName,
            backupFileName: backupFileName,
            folderURL: destinationFacts?.directoryURL.appendingPathComponent(destinationFolderName)
        )
    }

    // MARK: - The buttons

    @ViewBuilder
    var buttons: some View {
        HStack {
            DialogHelpButton(.copyAPage)
            Spacer()
            if stage == .finished {
                Button(CopyPageWording.copyAnother) {
                    copyAnother()
                }
                .accessibilityIdentifier("copyPageCopyAnother")
                Button("Done") {
                    dismiss()
                }
                .keyboardShortcut(.defaultAction)
            } else {
                // Escape and Command-Period (#987), except while the page
                // list is open, when the first Escape is the field's, to put
                // the list away (`PickerEscape`): a key equivalent on the
                // button would be offered the press first.
                Button("Cancel", role: .cancel) {
                    dismiss()
                }
                .keyboardShortcut(picker.isShowingSuggestions && stage == .choosing ? nil : .cancelAction)
                .disabled(stage != .choosing && stage != .checking)
                Button("Copy") {
                    if stage == .checking {
                        copy()
                    } else {
                        lookAtWhatItWouldDo()
                    }
                }
                .defaultButton(isEnabled: (canCopy || stage == .checking) && refusedForAnotherChange == nil)
                .accessibilityIdentifier("copyPageButton")
            }
        }
    }

    // MARK: - Functions

    /// Why the course a page would be copied INTO cannot take it right now,
    /// or nil: while a Rename folder holds it (#1065, asked first, as
    /// `CourseActivity.structuralHoldReason` asks it), then while it is being
    /// restored (#899 u7-23), then while it deploys.
    static func whyTheDestinationWaits(workspacePath: String, destination: Course) -> String? {
        if CourseActivity.courseIsRenamingAFolder(folderPath: workspacePath, courseCode: destination.code) {
            return CourseActivity.folderRenameIsUnderWay(course: destination.displayCode)
        }
        if CourseActivity.courseIsBeingRestored(folderPath: workspacePath, courseCode: destination.code) {
            return CourseActivity.availableOnceTheCourseIsRestored
        }
        // A Rename Unit Word of it (#899 u7-19c).
        if CourseActivity.courseIsRenamingItsUnitWord(folderPath: workspacePath, courseCode: destination.code) {
            return CourseActivity.availableOnceTheUnitWordIsRenamed
        }
        if CourseActivity.courseIsBeingDeployed(folderPath: workspacePath, courseCode: destination.code) {
            return CopyPageWording.thatCourseIsDeployingRightNow(course: destination.displayCode)
        }
        return nil
    }

    /// Why the course a page would be copied OUT OF cannot give it right now,
    /// or nil: while a Rename folder holds it (#1067), because its folders
    /// are being moved, then while it is being restored (#899 u7-23). No deploy question: a deploy only reads the course,
    /// and so does Copy a Page.
    static func whyTheSourceWaits(workspacePath: String, source: Course) -> String? {
        if CourseActivity.courseIsRenamingAFolder(folderPath: workspacePath, courseCode: source.code) {
            return CourseActivity.folderRenameIsUnderWay(course: source.displayCode)
        }
        if CourseActivity.courseIsBeingRestored(folderPath: workspacePath, courseCode: source.code) {
            return CourseActivity.availableOnceTheCourseIsRestored
        }
        // A Rename Unit Word of it (#899 u7-19c).
        if CourseActivity.courseIsRenamingItsUnitWord(folderPath: workspacePath, courseCode: source.code) {
            return CourseActivity.availableOnceTheUnitWordIsRenamed
        }
        return nil
    }

    /// The page's own sentence while the course it comes from, or the one it
    /// goes into, is being changed whole outside Undo in any window (#1070),
    /// or nil: a page read or written then could be in either form.
    static func whyAnotherChangeRefuses(
        page: String, workspacePath: String, source: Course, destination: Course
    ) -> String? {
        for course in [source, destination] {
            if CourseActivity.courseIsChangingOutsideUndo(folderPath: workspacePath, courseCode: course.code) {
                return RefusedForAnotherChange.said(
                    RefusedForAnotherChange.copyPage(page: page, course: course.displayCode, listIsBusy: false)
                )
            }
        }
        return nil
    }

    /// What a skip reads as. The sentence is chosen here rather than carried
    /// on the skip, so the rule and the wording stay in separate places.
    static func sentence(for skip: CopySkip, couldNotBeRemoved: [String] = [], noun: ClassNoun) -> String {
        if skip.reason == .theCopyIsStillThereAndMustBeRemoved {
            var path: String = ""
            for candidate in couldNotBeRemoved
            where candidate.contains("/" + skip.name + ".md") {
                path = candidate
            }
            if path.isEmpty, let first = couldNotBeRemoved.first {
                path = first
            }
            return CopyPageWording.theCopyIsStillThereAndMustBeRemoved(
                page: skip.name, at: path
            )
        }
        return CopyPageSheet.plainSentence(for: skip, noun: noun)
    }

    static func plainSentence(for skip: CopySkip, noun: ClassNoun) -> String {
        switch skip.reason {
        case .aPageOfThatNameIsAlreadyHere:
            return CopyPageWording.aPageOfThatNameIsAlreadyHere(page: skip.name)
        case .theCopyCouldNotBeMadeHidden:
            return CopyPageWording.theCopyCouldNotBeMadeHidden(page: skip.name)
        case .thePageIsWrittenInAWayPlantoirCannotBeSureOf:
            return CopyPageWording.thePageIsWrittenInAWayPlantoirCannotBeSureOf(page: skip.name)
        case .theCopyIsStillThereAndMustBeRemoved:
            // The path is filled in by the caller, which has the outcome's
            // list; this is the fallback when it cannot be matched up.
            return CopyPageWording.theCopyIsStillThereAndMustBeRemoved(
                page: skip.name, at: ""
            )
        case .thePicturesCouldNotBePointedAtTheirNewNames:
            return CopyPageWording.thePicturesCouldNotBePointedAtTheirNewNames(page: skip.name)
        case .thePageCouldNotBeRead, .thePageCouldNotBeWritten:
            return CopyPageWording.thePageCouldNotBeWritten(page: skip.name)
        case .thePageCouldNotBeWrittenTheDiskIsFull:
            return CopyPageWording.thePageCouldNotBeWrittenTheDiskIsFull(page: skip.name)
        case .anotherChangeIsStillBeingMade:
            return RefusedForAnotherChange.said(RefusedForAnotherChange.copyPage(
                page: skip.name, course: skip.courseCode, listIsBusy: skip.listIsBusy
            ))
        case .aPictureCouldNotBeCopied:
            return CopyPageWording.aPictureCouldNotBeCopied(name: skip.name)
        case .aClassPageWasLeftAlone:
            return CopyPageWording.aClassPageWasLeftAlone(page: skip.name, noun: noun)
        case .anIndexPageIsNotCopied:
            return CopyPageWording.anIndexPageIsNotCopied(page: skip.name)
        case .aPageAtTheCourseRootIsNotCopied:
            return CopyPageWording.aPageAtTheCourseRootIsNotCopied(page: skip.name)
        case .aPageInsideOneSectionsFolderIsNotCopied:
            return CopyPageWording.aPageInsideOneSectionsFolderIsNotCopied(page: skip.name, noun: noun)
        }
    }

    func loadTheSource() {
        let facts: CopyCourseFacts = CopyCourseFacts.read(from: source)
        sourceFacts = facts
        picker.show(CoursePageCopyPlanner.copyablePages(in: facts))
        if !destinationCode.isEmpty {
            choose(destinationCode: destinationCode)
        } else if let first = destinations.first {
            choose(destinationCode: first.code)
        }
    }

    /// Reads the chosen destination's facts, and then proposes a folder.
    func choose(destinationCode chosenCode: String) {
        for candidate in destinations where candidate.code == chosenCode {
            destinationFacts = CopyCourseFacts.read(from: candidate)
            proposeAFolder()
            return
        }
        destinationFacts = nil
        destinationFolderName = ""
    }

    /// The folder question starts on the source page's own folder when the
    /// destination has one of that name, and on the first otherwise.
    func proposeAFolder() {
        let names: [String] = destinationFolderNames
        if names.isEmpty {
            destinationFolderName = ""
            return
        }
        if let page = picker.chosenPage {
            for name in names where name == page.folderName {
                destinationFolderName = name
                return
            }
        }
        if names.contains(destinationFolderName) {
            return
        }
        destinationFolderName = names[0]
    }

    /// Works out what the copy WOULD do, and shows the checklist when there
    /// is something to tick. Nothing is written by this.
    func lookAtWhatItWouldDo() {
        guard let request else {
            return
        }
        problem = nil
        stoppedByAFullDisk = nil
        stage = .working
        Task { @MainActor in
            let plan: CoursePageCopyPlan = await CoursePageCopyPlanner.planning(request)
            if plan.linkedPages.isEmpty {
                stage = .choosing
                copy()
                return
            }
            var ticked: Set<String> = []
            for linked in plan.linkedPages {
                ticked.insert(linked.pageName.lowercased())
            }
            keptLinkedPages = ticked
            candidates = plan.linkedPages
            shownPlan = plan
            stage = .checking
        }
    }

    /// Works the plan out again from the ticks as they stand now.
    func replan() {
        guard let request else {
            return
        }
        Task { @MainActor in
            shownPlan = await CoursePageCopyPlanner.planning(request)
        }
    }

    func copy() {
        guard let request, let destinationCourse else {
            return
        }
        guard let coursesDirectoryURL = workspace.coursesDirectoryURL else {
            return
        }
        problem = nil
        stoppedByAFullDisk = nil

        // Asked AGAIN here, on the main actor, immediately before anything is
        // written — the sheet may have been open while a deploy started.
        if let refusal {
            problem = refusal
            return
        }
        if let refusedForAnotherChange {
            problem = refusedForAnotherChange
            return
        }

        let destinationDirectoryPath: String = destinationCourse.directoryURL.path
        let destinationFolderCode: String = destinationCourse.code
        let sourceFolderName: String = source.code
        let sourceDirectoryURL: URL = source.directoryURL
        let takeABackup: Bool = backupFileName == nil
        let copyWasPressedAt: Stage = stage
        // Read now: the checklist is not on the screen while the copy runs.
        var leftOutOnTheChecklist: [CopySkip] = []
        if stage == .checking, let shownPlan {
            leftOutOnTheChecklist = shownPlan.skipped
        }

        Task { @MainActor in
            if takeABackup {
                stage = .savingACopy
                do {
                    let backupURL: URL = try await CoursePageCopier.backingUp(
                        courseDirectoryPath: destinationDirectoryPath,
                        code: destinationFolderCode,
                        coursesDirectoryPath: coursesDirectoryURL.path
                    )
                    backupFileName = backupURL.lastPathComponent
                    // The limit on what backups use (#1063), as after every
                    // copy Plantoir saves on its own. Not awaited.
                    BackupSpaceKeeper.start(
                        after: backupURL, for: .beforeAnAction, coursesDirectoryURL: coursesDirectoryURL
                    )
                } catch {
                    // NEVER the error's own words: they are the backup
                    // writer's machinery, which a teacher has never met, and
                    // the writer has already put them on the trail
                    // ("backup could not be saved").
                    stage = .choosing
                    problem = CopyPageWording.theCopyOfTheCourseCouldNotBeSaved(
                        course: destinationCourse.displayCode
                    )
                    return
                }
            }
            // And once the backup is made: a change can begin meanwhile.
            if let refusedForAnotherChange {
                stage = .choosing
                problem = refusedForAnotherChange
                return
            }
            stage = .copying
            // Counted as reading from the source for the length of the pass,
            // so a replace of that reference course waits (#572).
            PageCopySourceReads.begin(sourceDirectoryURL)
            let done: CoursePageCopyOutcome = await CoursePageCopier.copying(request)
            PageCopySourceReads.end(sourceDirectoryURL)
            if let whatStopped = CopyPageSheet.whatAFullDiskStopped(
                done, leftOutOnTheChecklist: leftOutOnTheChecklist, noun: source.configuration.classNoun
            ) {
                stoppedByAFullDisk = whatStopped
                stage = copyWasPressedAt
            } else {
                outcome = done
                stage = .finished
            }
            workspace.reloadCourses()
            ActivityTrail.note(
                .pagesCopiedFromAnotherCourse,
                CopyPageSheet.trailLine(
                    for: done,
                    fromCourseFolder: sourceFolderName,
                    intoCourse: destinationFolderCode,
                    folder: destinationFolderName,
                    backupNamed: backupFileName
                )
            )
        }
    }

    func copyAnother() {
        outcome = nil
        problem = nil
        stoppedByAFullDisk = nil
        shownPlan = nil
        keptLinkedPages = []
        candidates = []
        stage = .choosing
        picker.startOver()
        loadTheSource()
        // The caret is deliberately NOT forced back into the field here.
        // Measured by driving the real app: asking for it while the whole
        // step is being rebuilt put the keyboard ring on the CHEVRON instead,
        // which is worse than no focus at all — typing went nowhere and the
        // ring said it should have worked. Clicking the field works (see the
        // tap target in `SearchablePickerField`), and that is the honest
        // behaviour until the focus can be placed without guessing at when
        // the field joins the responder chain.
    }

    /// What the sheet says above Cancel and Copy when a full disk stopped the
    /// copy, a line for each page not copied; nil for any other outcome. The
    /// sheet stays to be tried again (ruling 222.1), so a page its checklist
    /// already says is left out is not said a second time.
    static func whatAFullDiskStopped(
        _ outcome: CoursePageCopyOutcome, leftOutOnTheChecklist: [CopySkip], noun: ClassNoun
    ) -> CopyStoppedByAFullDisk? {
        guard outcome.wasStoppedByAFullDisk else {
            return nil
        }
        var notYetSaid: [CopySkip] = []
        for skip in outcome.skipped {
            if !leftOutOnTheChecklist.contains(skip) {
                notYetSaid.append(skip)
            }
        }
        let lines: [String] = CopyPageResultView.skipLines(
            for: notYetSaid, couldNotBeRemoved: outcome.couldNotBeRemoved, noun: noun
        )
        return CopyStoppedByAFullDisk(lines: lines)
    }

    /// The one line the trail keeps: which course the pages came from, where
    /// they went and how many there were.
    ///
    /// Course FOLDER names, because that is what tells last year's ICS4U from
    /// this year's, and the destination folder's name, which is structural
    /// the way `sectionRestored`'s backup file name is. Never a page's title
    /// and never anything from inside a page.
    static func trailLine(
        for outcome: CoursePageCopyOutcome,
        fromCourseFolder sourceFolderName: String,
        intoCourse destinationCode: String,
        folder destinationFolderName: String,
        backupNamed: String?
    ) -> String {
        var line: String = "copied \(outcome.pagesCreated.count) pages"
        line += " and \(outcome.mediaCreated) pictures and files"
        line += " from \(sourceFolderName) into \(destinationCode) → \(destinationFolderName)"
        if outcome.mediaReused > 0 {
            line += "; \(outcome.mediaReused) already there"
        }
        if !outcome.renamed.isEmpty {
            line += "; \(outcome.renamed.count) under a new name"
        }
        if !outcome.skipped.isEmpty {
            line += "; \(outcome.skipped.count) not copied"
        }
        if !outcome.sourceSettingsUnreadable.isEmpty {
            line += "; \(outcome.sourceSettingsUnreadable.count) copied hidden because the settings they came with could not be read"
        }
        if !outcome.couldNotBeRemoved.isEmpty {
            // The one thing in this line that asks the teacher to DO
            // something: a page that could not be proved hidden and could not
            // be taken away again is still in their course.
            line += "; \(outcome.couldNotBeRemoved.count) could not be removed and must not be deployed"
        }
        if let backupNamed {
            line += "; saved \(backupNamed) first"
        }
        return line
    }
}

// MARK: - What a change to the list looks like

/// Compared frame to frame to decide whether the list deserves an animated
/// transition: whether it is shown at all, and which rows are in it.
struct PagePickerListChange: Equatable {

    // MARK: - Stored properties

    let isShown: Bool
    let rowIds: [String]
}

// MARK: - One row

/// The page's name, with the folder it sits in underneath — Russell's
/// "show enough of the path to tell same-named pages apart".
struct PagePickerRow: View {

    // MARK: - Stored properties

    let page: CopyablePage
    let isHighlighted: Bool

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 2) {
            // No trailing `Spacer`, deliberately. A `Spacer` leaves this
            // `Text` an unbounded width proposal, so a long page name renders
            // at its full intrinsic width — wider than the card — and the
            // untruncated width can flash visible during the list's appear
            // transition.
            Text(page.pageName)
                .font(.callout)
                .fontWeight(.medium)
                .lineLimit(1)
                .truncationMode(.tail)

            Text(page.folderName)
                .font(.caption)
                .foregroundStyle(
                    isHighlighted ? AnyShapeStyle(.white.opacity(0.85)) : AnyShapeStyle(.secondary)
                )
                .lineLimit(1)
                .truncationMode(.tail)
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .padding(.vertical, 5)
        .padding(.horizontal, 8)
        .frame(
            height: SearchablePickerOverlay<CopyablePage, EmptyView>.rowHeight,
            alignment: .leading
        )
        .contentShape(Rectangle())
        .background(isHighlighted ? Color.accentColor : Color.clear)
        .foregroundStyle(isHighlighted ? AnyShapeStyle(.white) : AnyShapeStyle(.primary))
    }
}
