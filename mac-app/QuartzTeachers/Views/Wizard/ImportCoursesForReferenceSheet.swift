import SwiftUI

/// The folder a teacher chose to import from, on its way to the sheet.
///
/// A `URL` cannot present a `.sheet(item:)` on its own — nothing identifies
/// it — and the path is the identity here: choosing the same folder twice is
/// the same request.
struct ReferenceImportRequest: Identifiable, Equatable {

    // MARK: - Stored properties

    let folderURL: URL

    // MARK: - Computed properties

    var id: String {
        return folderURL.path
    }
}

/// The folder chooser and the sheet behind it, as one modifier.
///
/// A modifier rather than two more lines on the sidebar's own chain, for a
/// reason the compiler gave: that chain is long enough that adding a
/// `fileImporter` and a `sheet` to it took the type-checker past its limit
/// ("unable to type-check this expression in reasonable time"). Two other
/// groups of modifiers there are already wrapped up this way for the same
/// reason.
struct ImportCoursesForReferencePresenter: ViewModifier {

    // MARK: - Stored properties

    @Environment(WorkspaceModel.self) var workspace

    // MARK: - Functions

    func body(content: Content) -> some View {
        @Bindable var workspace = workspace

        return content
            // A folder, or a backup or archive zip, a colleague's included
            // (#572): the zip is opened into a folder of its own and read as
            // the one course folder it holds (`ReferenceZipSource`).
            .fileImporter(
                isPresented: $workspace.isChoosingFolderToImportFrom,
                allowedContentTypes: [.folder, .zip]
            ) { result in
                switch result {
                case .success(let folderURL):
                    workspace.referenceImportRequest = ReferenceImportRequest(folderURL: folderURL)
                case .failure:
                    break
                }
            }
            .fileDialogMessage(ReferenceImportWording.chooserMessage)
            .sheet(item: $workspace.referenceImportRequest) { request in
                ImportCoursesForReferenceSheet(chosenURL: request.folderURL) { folderNames in
                    workspace.reloadCourses()
                    for folderName in folderNames {
                        workspace.revealReferenceCourse(folderName: folderName)
                    }
                    if let first = folderNames.first {
                        workspace.selection = SidebarSelection.course(first)
                    }
                }
            }
    }
}

/// "Import Courses for Reference…" — the sheet.
///
/// A teacher points at the folder they kept last year's classes in, ticks the
/// courses they want, chooses a school year for each, and presses Import.
/// Everything that decides anything is in `ReferenceImportSource`,
/// `ReferenceImporter` and `ReferenceCourseRule`; this file draws it.
///
/// **Four states, drawn one at a time**: reading the folder, choosing,
/// copying, and done. A single sheet rather than a wizard with pages,
/// because there is one decision to make and a list to tick.
struct ImportCoursesForReferenceSheet: View {

    // MARK: - Types

    /// What the sheet is doing.
    enum Stage: Equatable {
        case reading
        case refused(String)
        case choosing
        case copying
        case done
    }

    // MARK: - Stored properties

    /// The folder, or the backup or archive zip, the teacher chose in the
    /// chooser.
    let chosenURL: URL

    /// Called once anything has landed, so the sidebar reloads and selects
    /// the first course that came across.
    let onImport: ([String]) -> Void

    @Environment(\.dismiss) var dismiss
    @Environment(WorkspaceModel.self) var workspace

    @State var stage: Stage = .reading
    @State var source: ReferenceImportSource?

    /// Which courses are ticked, by folder name.
    @State var ticked: Set<String> = []

    /// The school year chosen for each course, by folder name. A folder name
    /// that is absent has not been decided yet and uses the proposal.
    @State var schoolYears: [String: Int?] = [:]

    @State var progress: ReferenceImporter.Progress?
    @State var outcomes: [ReferenceImporter.Outcome] = []

    /// The run itself, so Stop can cancel it.
    @State var run: Task<Void, Never>?

    /// The older-layout row whose shared folder is being chosen by hand, by
    /// folder name, and whether the chooser is up. A second chooser of the
    /// sheet's OWN: the one that opened this sheet belongs to the sidebar.
    @State var choosingSharedFor: String?
    @State var isChoosingShared: Bool = false

    /// Why the folder chosen for a row could not be its shared folder, by
    /// folder name. Said beside the row; the row keeps what it had.
    @State var sharedPickProblem: [String: String] = [:]

    /// Where a chosen zip was opened, while the sheet is up (#572). Removed
    /// when the sheet goes; the zip itself is never written to.
    @State var openedZipFolderURL: URL?

    /// The question asked when a one-course import's name is taken, while it
    /// is up (#1002), and the sentence the summary says once the course that
    /// was there has been replaced.
    @State var nameIsTaken: ReferenceReplacer.NameIsTaken?
    @State var replacedNote: String?

    /// The course whose replace stopped because the disk filled, and whether
    /// the message that says so is up (ruling 221.11, #595). Two values, so
    /// the title keeps its words while the message goes away.
    @State var courseNotReplaced: String = ""
    @State var saysTheDiskIsFull: Bool = false

    /// Why the course already there was not replaced (it is previewing, or
    /// open in Obsidian), said beside the row. Import stays live: pressing it
    /// asks again.
    @State var replaceRefusal: String?

    /// The day the year lists are built from. A stored property rather than a
    /// call to the clock inside the body, so the lists cannot change under
    /// the teacher mid-sheet — and so a test can move it.
    let today: CalendarDay

    // MARK: - Computed properties

    var courses: [ReferenceImportSource.FoundCourse] {
        return source?.courses ?? []
    }

    var offeredYears: [Int] {
        return SchoolYear.offeredStartingYears(on: today)
    }

    /// The courses that are ticked, with the year each is filed under.
    var requests: [ReferenceImporter.Request] {
        var result: [ReferenceImporter.Request] = []
        for course in courses where ticked.contains(course.id) && course.problem == nil {
            result.append(ReferenceImporter.Request(
                course: course, schoolYear: schoolYear(for: course)
            ))
        }
        return result
    }

    /// What is wrong with a course as the choices stand, by folder name.
    ///
    /// The same rule the importer applies, said before the teacher presses
    /// the button rather than afterwards — and said **per row**, because one
    /// course that clashes must not stop the other three. That is the
    /// contract's own `oneCourseFailingDoesNotStopTheRest`, and disabling the
    /// button for all of them put it out of a teacher's reach.
    var troubleByCourse: [String: String] {
        var years: [String: Int?] = [:]
        for course in courses {
            // `.some` on purpose: assigning a bare nil to a dictionary whose
            // values are optional REMOVES the key, and "no year" is a year.
            years[course.id] = .some(schoolYear(for: course))
        }
        // A sheet of one says nothing of the shelf beside its row, so the
        // shelf is not read for it (it is read from the disk, and this is
        // asked at every drawing).
        var onTheShelf: [ReferenceCourseRule.Shelved] = []
        if courses.count > 1 {
            onTheShelf = workspace.shelvedReferenceCourses(on: today)
        }
        return ImportCoursesForReferenceSheet.troubleByCourse(
            courses: courses,
            ticked: ticked,
            years: years,
            onTheShelf: onTheShelf
        )
    }

    /// The rule behind `troubleByCourse`, with everything it reads passed in,
    /// so a test can pin which sentence a row gets.
    ///
    /// A clash with a course already ON THE SHELF says so
    /// (`codeAlreadyInThatYear`). A clash only with a row ticked ABOVE this
    /// one in the same sheet must not: nothing is kept yet, so "You already
    /// have…" would be false. Two sections of an older-layout course say they
    /// are sections; any other pair — `ICD2O-Exemplars`, which sorts above S1
    /// and takes its year from its pages, is the measured one — says the row
    /// above is also ticked for that year (`alsoTickedForThatYear`).
    ///
    /// A sheet holding ONE course says nothing of a course of its name on the
    /// shelf: Import asks Keep Both, Stop or Replace instead (#1002).
    static func troubleByCourse(
        courses: [ReferenceImportSource.FoundCourse],
        ticked: Set<String>,
        years: [String: Int?],
        onTheShelf: [ReferenceCourseRule.Shelved]
    ) -> [String: String] {
        var result: [String: String] = [:]
        var shelved: [ReferenceCourseRule.Shelved] = onTheShelf
        var tickedAbove: [ReferenceImportSource.FoundCourse] = []
        for course in courses {
            if let problem = course.problem {
                result[course.id] = problem
                continue
            }
            guard ticked.contains(course.id) else {
                continue
            }
            let year: Int? = years[course.id] ?? nil
            if let trouble = ReferenceCourseRule.trouble(
                placing: course.courseCode, inYear: year, among: shelved
            ) {
                let clashesOnlyInThisSheet: Bool = ReferenceCourseRule.trouble(
                    placing: course.courseCode, inYear: year, among: onTheShelf
                ) == nil
                var rowAbove: ReferenceImportSource.FoundCourse?
                if clashesOnlyInThisSheet {
                    let code: String = CourseCodeRule.normalized(course.courseCode)
                    for other in tickedAbove {
                        let otherYear: Int? = years[other.id] ?? nil
                        if rowAbove == nil && CourseCodeRule.normalized(other.courseCode) == code && otherYear == year {
                            rowAbove = other
                        }
                    }
                }
                guard let above = rowAbove else {
                    if courses.count == 1 {
                        continue
                    }
                    result[course.id] = trouble.sentence
                    continue
                }
                let bothAreSections: Bool = (course.olderLayout?.names.looksLikeAClass ?? false)
                    && (above.olderLayout?.names.looksLikeAClass ?? false)
                if bothAreSections {
                    result[course.id] = ReferenceImportWording.olderLayoutAnotherSectionOfTheSameCourse(
                        folder: above.folderName
                    )
                } else {
                    result[course.id] = ReferenceImportWording.alsoTickedForThatYear(
                        folder: above.folderName, course: CourseCodeRule.normalized(course.courseCode)
                    )
                }
                continue
            }
            // Counted as taken for the rows below it, exactly as the importer
            // counts a course it has just brought across.
            shelved.append(ReferenceCourseRule.Shelved(
                displayCode: course.courseCode, schoolYear: year, folderName: course.folderName
            ))
            tickedAbove.append(course)
        }
        return result
    }

    /// What Import asks about before it starts: the course already there and
    /// the name the new one would have beside it, or nil. Only for an import
    /// of ONE course (plan review M6), ticked and readable. Read from the
    /// disk, so asked only when a button is pressed.
    func takenName(in coursesDirectoryURL: URL) -> ReferenceCourseRule.TakenName? {
        guard let request = requests.first else {
            return nil
        }
        return ReferenceCourseRule.takenName(
            placing: request.course.courseCode,
            in: ReferenceShelf.Place.forYear(request.schoolYear),
            among: ReferenceShelfStore.shelvedOnDisk(inCoursesDirectory: coursesDirectoryURL, on: today),
            rowsInTheSheet: courses.count
        )
    }

    /// True when any row is a class kept a website folder per class, so the
    /// sheet says once what stays behind of those — and that it is not a
    /// loss.
    var hasClassWebsites: Bool {
        for course in courses where course.checkoutLayout != nil {
            return true
        }
        return false
    }

    /// What to say under the list when nothing can be imported at all. It says
    /// what Import waits for, so it is grey with no mark (ruling 284.1).
    var entryProblem: String? {
        if requests.isEmpty {
            return ReferenceImportWording.tickSomething
        }
        if canImport {
            return nil
        }
        return ReferenceImportWording.tickSomething
    }

    /// True while at least one ticked course can actually come across.
    var canImport: Bool {
        let trouble: [String: String] = troubleByCourse
        for request in requests where trouble[request.course.id] == nil {
            return true
        }
        return false
    }

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            switch stage {
            case .reading:
                readingView
            case .refused(let sentence):
                refusedView(sentence)
            case .choosing:
                choosingView
            case .copying:
                copyingView
            case .done:
                doneView
            }
        }
        .padding([.horizontal, .bottom], 20)
        .sheetTitle(ReferenceImportWording.title)
        .frame(width: 560)
        .replaceReferenceCourseAlert($nameIsTaken) { (answer: ReferenceReplacer.Answer) in
            startImporting(answer: answer)
        }
        .alert(
            ReferenceImportWording.diskIsFullTitle(course: courseNotReplaced), isPresented: $saysTheDiskIsFull
        ) {
            Button("OK") {
            }
        } message: {
            Text(ImportCoursesForReferenceSheet.diskIsFullMessage(course: courseNotReplaced))
        }
        .alertLook(.replaceStoppedByAFullDisk)
        // Why the course in one year was not replaced is not true of another.
        .onChange(of: schoolYears) {
            replaceRefusal = nil
        }
        .onChange(of: ticked) {
            replaceRefusal = nil
        }
        .task {
            await readTheFolder()
        }
        .onDisappear {
            // A sheet closed while copying, by Escape, Command-Period or any
            // other route, stops the import as Stop does (#987: D5's one case
            // where closing was not the same as the cancelling button).
            run?.cancel()
            if let openedZipFolderURL {
                ReferenceZipSource.remove(openedZipFolderURL)
            }
        }
        .fileImporter(
            isPresented: $isChoosingShared,
            allowedContentTypes: [.folder]
        ) { result in
            switch result {
            case .success(let folderURL):
                chooseShared(folderURL)
            case .failure:
                break
            }
        }
        .fileDialogDefaultDirectory(folderBesideTheChosenClass)
    }

    // MARK: - The states

    var readingView: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack(spacing: 8) {
                ProgressView()
                    .controlSize(.small)
                // A small backup chosen on a Backups row shows its whole
                // twin's name (785b-5a-2, review 1 M1).
                Text(BackupItem.nameAsShown(chosenURL.lastPathComponent))
                    .foregroundStyle(.secondary)
            }
            HStack {
                DialogHelpButton(.importForReference)
                Spacer()
                Button("Cancel", role: .cancel) {
                    dismiss()
                }
                .keyboardShortcut(.cancelAction)
            }
        }
    }

    func refusedView(_ sentence: String) -> some View {
        VStack(alignment: .leading, spacing: 16) {
            Text(sentence)
                .fixedSize(horizontal: false, vertical: true)
                .accessibilityIdentifier("importRefusal")
            HStack {
                DialogHelpButton(.importForReference)
                Spacer()
                // The one button of an informational stage: OK, the default
                // (Alerts: "In informational alerts only, you can use 'OK'
                // for acceptance"). No cancel role since #987, where every
                // cancel-role button answers Escape: a button has one key,
                // and Escape still closes the sheet, which is all OK does.
                Button("OK") {
                    dismiss()
                }
                .keyboardShortcut(.defaultAction)
            }
        }
    }

    var choosingView: some View {
        VStack(alignment: .leading, spacing: 16) {
            Text(ReferenceImportWording.explanation)
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)

            ScrollView {
                VStack(alignment: .leading, spacing: 12) {
                    ForEach(courses) { course in
                        courseRow(course)
                    }
                }
            }
            .frame(maxHeight: 260)

            Text(ReferenceImportWording.builtWebsitesAreNotCopied)
                .font(.callout)
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)

            if let addOnsNote = ImportCoursesForReferenceSheet.addOnsNote(for: courses) {
                Text(addOnsNote)
                    .font(.callout)
                    .foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("importAddOnsNote")
            }

            if hasClassWebsites {
                Text(ReferenceImportWording.checkoutLayoutOnlyPagesComeAcross)
                    .font(.callout)
                    .foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("importClassWebsiteNote")
            }

            // The calm note, said where the teacher is deciding rather than
            // after the fact. No icon, and no "cannot".
            VStack(alignment: .leading, spacing: 4) {
                Text(ReferenceWording.pagesAreLocked)
            }
            .font(.callout)
            .foregroundStyle(.secondary)
            .fixedSize(horizontal: false, vertical: true)

            if let entryProblem {
                Text(entryProblem)
                    .foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("importProblem")
            }

            HStack {
                DialogHelpButton(.importForReference)
                Spacer()
                Button("Cancel", role: .cancel) {
                    dismiss()
                }
                .keyboardShortcut(.cancelAction)
                Button(ReferenceImportWording.importButton) {
                    importOrAsk()
                }
                .defaultButton(isEnabled: canImport)
                .accessibilityIdentifier("importButton")
            }
        }
    }

    /// The name under a found course's code: its own, or for a course with no
    /// name the one its code gives. Nil for a course that cannot come across
    /// and gave no name.
    static func nameShown(for course: ReferenceImportSource.FoundCourse) -> String? {
        if !course.courseName.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
            return course.courseName
        }
        if course.problem != nil {
            return nil
        }
        return CourseConfiguration.courseNameWhenEmpty(courseCode: course.courseCode)
    }

    func courseRow(_ course: ReferenceImportSource.FoundCourse) -> some View {
        HStack(alignment: .firstTextBaseline, spacing: 12) {
            Toggle(isOn: tickBinding(for: course)) {
                VStack(alignment: .leading, spacing: 2) {
                    Text(course.courseCode)
                        .font(.body.bold())
                    if let name = ImportCoursesForReferenceSheet.nameShown(for: course) {
                        Text(name)
                            .foregroundStyle(.secondary)
                    }
                    // A class website row that cannot come across was never
                    // measured, so it has no numbers to show.
                    if course.checkoutLayout == nil || course.problem == nil {
                        Text(ReferenceImportWording.courseSectionsAndPages(
                            sections: course.sectionNumbers.count,
                            pages: course.pageCount
                        ))
                        .font(.callout)
                        .foregroundStyle(.secondary)
                    }

                    // Why this one cannot come across, beside the row it is
                    // about rather than as one sentence under the list.
                    if let trouble = troubleByCourse[course.id] {
                        StatusColour.blocking.sentence(trouble)
                            .font(.callout)
                            .fixedSize(horizontal: false, vertical: true)
                            .accessibilityIdentifier("importTrouble-\(course.folderName)")
                    } else if let replaceRefusal {
                        // The one course's, whose replace was refused.
                        StatusColour.blocking.sentence(replaceRefusal)
                            .font(.callout)
                            .fixedSize(horizontal: false, vertical: true)
                            .accessibilityIdentifier("replaceRefusal")
                    }

                    if course.olderLayout != nil {
                        olderLayoutLines(course)
                    }

                    if let facts = course.checkoutLayout,
                       let whereFrom = QuartzCheckoutLayout.whereFrom(facts) {
                        Text(whereFrom)
                            .font(.callout)
                            .foregroundStyle(.secondary)
                            .fixedSize(horizontal: false, vertical: true)
                            .accessibilityIdentifier("importReadFrom-\(course.folderName)")
                    }
                }
            }
            .toggleStyle(.checkbox)
            .disabled(course.problem != nil)
            .accessibilityIdentifier("importTick-\(course.folderName)")

            Spacer()

            Picker(ReferenceImportWording.schoolYearLabel, selection: yearBinding(for: course)) {
                ForEach(offeredYears, id: \.self) { year in
                    Text(SchoolYear.label(forStartingYear: year)).tag(Int?.some(year))
                }
                Text(SchoolYear.otherGroupName).tag(Int?.none)
            }
            .labelsHidden()
            .frame(width: 120)
            .disabled(!ticked.contains(course.id))
            .accessibilityIdentifier("importYear-\(course.folderName)")
        }
    }

    /// Under an older-layout row: where its shared pages come from (or that
    /// they will be missing), any warning or refusal about a folder chosen
    /// by hand, the note beside a second section of the same course, and the
    /// button that chooses the shared folder.
    @ViewBuilder
    func olderLayoutLines(_ course: ReferenceImportSource.FoundCourse) -> some View {
        if let facts = course.olderLayout {
            if let sentence = OlderCourseLayout.sentence(about: facts.shared) {
                let isShort: Bool = facts.shared.state == .notFound || facts.shared.state == .partlyFound
                StatusColour.sentence(sentence, wornAs: isShort ? .warning : nil)
                    .font(.callout)
                    .foregroundStyle(isShort ? AnyShapeStyle(StatusColour.warning.style) : AnyShapeStyle(Color.secondary))
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("importShared-\(course.folderName)")
            }
            if let warning = facts.chosenWarning {
                StatusColour.warning.sentence(warning)
                    .font(.callout)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("importSharedWarning-\(course.folderName)")
            }
            if let problem = sharedPickProblem[course.id] {
                StatusColour.blocking.sentence(problem)
                    .font(.callout)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("importSharedProblem-\(course.folderName)")
            }
            if !ticked.contains(course.id), course.problem == nil,
               let sibling = tickedSibling(of: course, before: false) {
                Text(ReferenceImportWording.olderLayoutAnotherSectionOfTheSameCourse(folder: sibling.folderName))
                    .font(.callout)
                    .foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("importSibling-\(course.folderName)")
            }
            if facts.shared.linkCount > 0 && course.problem == nil {
                Button(ReferenceImportWording.olderLayoutChooseSharedButton) {
                    choosingSharedFor = course.id
                    isChoosingShared = true
                }
                .controlSize(.small)
                .accessibilityIdentifier("importChooseShared-\(course.folderName)")
            }
        }
    }

    var copyingView: some View {
        VStack(alignment: .leading, spacing: 12) {
            if let progress {
                Text(ReferenceImportWording.copying(course: progress.courseCode))
                ProgressView(
                    value: Double(progress.copiedBytes),
                    total: Double(max(progress.totalBytes, 1))
                )
            } else {
                ProgressView()
                    .controlSize(.small)
            }

            HStack {
                DialogHelpButton(.importForReference)
                Spacer()
                Button("Stop", role: .cancel) {
                    run?.cancel()
                }
                .keyboardShortcut(.cancelAction)
                .accessibilityIdentifier("importStopButton")
            }
        }
    }

    var doneView: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text(ReferenceImportWording.doneTitle)
                .font(.body.bold())

            VStack(alignment: .leading, spacing: 4) {
                ForEach(Array(outcomes.enumerated()), id: \.offset) { _, outcome in
                    Text(ImportCoursesForReferenceSheet.line(for: outcome))
                        .fixedSize(horizontal: false, vertical: true)
                }
            }
            .accessibilityIdentifier("importSummary")

            if let replacedNote {
                Text(replacedNote)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("importReplacedNote")
            }

            Text(ReferenceImportWording.whereTheyAre)
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)

            Text(ReferenceImportWording.builtWebsitesAreNotCopied)
                .font(.callout)
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)

            if let addOnsNote = ImportCoursesForReferenceSheet.addOnsNote(for: courses) {
                Text(addOnsNote)
                    .font(.callout)
                    .foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }

            if hasClassWebsites {
                Text(ReferenceImportWording.checkoutLayoutOnlyPagesComeAcross)
                    .font(.callout)
                    .foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }

            VStack(alignment: .leading, spacing: 4) {
                Text(ReferenceWording.pagesAreLocked)
            }
            .font(.callout)
            .foregroundStyle(.secondary)
            .fixedSize(horizontal: false, vertical: true)

            HStack {
                DialogHelpButton(.importForReference)
                Spacer()
                Button("Done") {
                    dismiss()
                }
                .keyboardShortcut(.defaultAction)
                .accessibilityIdentifier("importDoneButton")
            }
        }
    }

    /// Which sentence about Obsidian add-ons the sheet says, if any (#255).
    ///
    /// * A MODERN course in the list that has add-ons →
    ///   `addOnsAreLeftBehind`, which is true of every route. It wins over
    ///   the older-layout sentence when both kinds are in the list: "…from
    ///   older class folders…" beside a modern course with an add-on would
    ///   read as if that course's add-ons DID come.
    /// * Otherwise an older-layout class in the list →
    ///   `olderLayoutAddOnsAreLeftBehind`, said for every such class as it
    ///   was before #255 (every real one carries a publishing add-on).
    /// * Otherwise nothing. A modern course with none — an empty `plugins/`
    ///   and a `[]` list, as Russell's own ICS3U has — says nothing, because
    ///   telling a teacher their add-ons were left behind would be false.
    ///
    /// A class kept a website folder per class says it through
    /// `checkoutLayoutOnlyPagesComeAcross` instead, as it did before.
    static func addOnsNote(for courses: [ReferenceImportSource.FoundCourse]) -> String? {
        var aModernCourseHasAddOns: Bool = false
        var hasOlderLayoutClasses: Bool = false
        for course in courses {
            if course.olderLayout != nil {
                hasOlderLayoutClasses = true
            } else if course.checkoutLayout == nil && !course.addOns.isEmpty {
                aModernCourseHasAddOns = true
            }
        }
        if aModernCourseHasAddOns {
            return ReferenceImportWording.addOnsAreLeftBehind
        }
        if hasOlderLayoutClasses {
            return ReferenceImportWording.olderLayoutAddOnsAreLeftBehind
        }
        return nil
    }

    /// One line of the summary, for one course.
    static func line(for outcome: ReferenceImporter.Outcome) -> String {
        switch outcome {
        case .imported(let made):
            var year: String = ReferenceImportWording.noSchoolYear
            if let startingYear = made.schoolYear {
                year = SchoolYear.label(forStartingYear: startingYear)
            }
            return ReferenceImportWording.imported(
                course: made.displayCode, year: year, sections: made.sectionCount
            )
        case .importedWithSomethingMissing(let made, let sharedPagesMissing, let leftOut):
            var year: String = ReferenceImportWording.noSchoolYear
            if let startingYear = made.schoolYear {
                year = SchoolYear.label(forStartingYear: startingYear)
            }
            var line: String
            if sharedPagesMissing {
                line = ReferenceImportWording.olderLayoutImportedWithSharedMissing(
                    course: made.displayCode, year: year
                )
            } else {
                line = ReferenceImportWording.imported(
                    course: made.displayCode, year: year, sections: made.sectionCount
                ) + "."
            }
            if !leftOut.isEmpty {
                line += " " + ReferenceImportWording.olderLayoutLeftOut(count: leftOut.count, names: leftOut)
            }
            return line
        case .notImported(let course, let reason):
            return ReferenceImportWording.couldNotImport(course: course, reason: reason)
        case .notReplacedTheDiskIsFull(let course):
            return ReferenceImportWording.couldNotImport(course: course, reason: ReferenceImportWording.diskIsFull)
        case .stopped:
            return ReferenceImportWording.stopped
        }
    }

    /// The course whose replace stopped because the disk filled, or nil. A
    /// replace is always the one course of its import.
    static func courseNotReplacedForAFullDisk(in outcomes: [ReferenceImporter.Outcome]) -> String? {
        for outcome in outcomes {
            if case .notReplacedTheDiskIsFull(let course) = outcome {
                return course
            }
        }
        return nil
    }

    /// What the sheet shows once an import ends: the summary, or the choices
    /// again under the full disk's own message, so Import can be pressed once
    /// there is room.
    static func stageAfterImporting(_ outcomes: [ReferenceImporter.Outcome]) -> Stage {
        if courseNotReplacedForAFullDisk(in: outcomes) != nil {
            return .choosing
        }
        return .done
    }

    /// The message's two paragraphs.
    static func diskIsFullMessage(course: String) -> String {
        return ReferenceImportWording.diskIsFull + "\n\n" + ReferenceImportWording.theOldOneIsAsItWas(course: course)
    }

    // MARK: - Initializer

    init(chosenURL: URL, today: CalendarDay = CalendarDay.today(), onImport: @escaping ([String]) -> Void) {
        self.chosenURL = chosenURL
        self.today = today
        self.onImport = onImport
    }

    // MARK: - Functions

    /// Reads the chosen folder, off the main actor, and decides what the
    /// sheet shows.
    func readTheFolder() async {
        guard stage == .reading else {
            return
        }
        // A zip is opened first, and then read as the course folder inside
        // it, exactly as a course folder chosen on its own is read.
        var folderToRead: URL = chosenURL
        if ReferenceZipSource.isAZip(chosenURL) {
            // It may be a backup of this folder: kept while it is read (#1063).
            BackupsInUse.begin(chosenURL)
            let opened: ReferenceZipSource.Outcome = await ReferenceZipSource.open(
                chosenURL, copyingInto: workspace.coursesDirectoryURL
            )
            BackupsInUse.end(chosenURL)
            switch opened {
            case .refused(let sentence):
                ActivityTrail.note(
                    .zipCouldNotBeReadForReference,
                    ImportCoursesForReferenceSheet.zipTrailLine(zip: chosenURL, reason: sentence)
                )
                stage = .refused(sentence)
                return
            case .opened(let courseFolderURL, let openedIntoURL):
                openedZipFolderURL = openedIntoURL
                folderToRead = courseFolderURL
            }
        }
        let outcome: ReferenceImportSource.Outcome = await ReferenceImportSource.read(
            chosen: folderToRead,
            workingFolderURL: workspace.workspaceURL,
            leavingBehind: ReferenceImporter.leftBehindNames,
            on: today
        )
        switch outcome {
        case .refused(let refusal):
            stage = .refused(refusal.sentence)
        case .found(let found):
            source = found
            ticked = found.tickedWhenOpened
            stage = .choosing
        }
    }

    /// The trail line for a zip that could not be read for courses: its
    /// file name and the sentence the sheet showed. Nothing from inside it.
    static func zipTrailLine(zip: URL, reason: String) -> String {
        // The sentence names a small backup by its whole twin's name
        // (`BackupItem.nameAsShown`), so the trail names the real file
        // (785b-6 review 1, L1).
        return "a zip was not read for reference — \(zip.lastPathComponent) — \(reason)"
    }

    /// The year chosen for a course, or the one proposed for it.
    func schoolYear(for course: ReferenceImportSource.FoundCourse) -> Int? {
        if let chosen = schoolYears[course.id] {
            return chosen
        }
        return course.suggestedSchoolYear
    }

    func tickBinding(for course: ReferenceImportSource.FoundCourse) -> Binding<Bool> {
        return Binding(
            get: { return ticked.contains(course.id) },
            set: { isOn in
                if isOn {
                    ticked.insert(course.id)
                } else {
                    ticked.remove(course.id)
                }
            }
        )
    }

    func yearBinding(for course: ReferenceImportSource.FoundCourse) -> Binding<Int?> {
        return Binding(
            get: { return schoolYear(for: course) },
            set: { year in schoolYears[course.id] = year }
        )
    }

    /// Another older-layout section of the same course, ticked for the same
    /// school year — the row this one would clash with. `before` limits it
    /// to rows ABOVE this one, the order the shelf rule counts them in.
    func tickedSibling(
        of course: ReferenceImportSource.FoundCourse,
        before: Bool
    ) -> ReferenceImportSource.FoundCourse? {
        // Only a class NAMED as a section of the course (`ICS3U-S2-2023-24`)
        // is "another section" of it; `ICD2O-Exemplars` is not, even when its
        // pages' dates give it the same year.
        guard let facts = course.olderLayout, facts.names.looksLikeAClass else {
            return nil
        }
        let code: String = CourseCodeRule.normalized(course.courseCode)
        let year: Int? = schoolYear(for: course)
        for other in courses {
            if other.id == course.id {
                if before {
                    return nil
                }
                continue
            }
            guard let otherFacts = other.olderLayout, otherFacts.names.looksLikeAClass,
                  ticked.contains(other.id), other.problem == nil else {
                continue
            }
            if CourseCodeRule.normalized(other.courseCode) == code && schoolYear(for: other) == year {
                return other
            }
        }
        return nil
    }

    /// Where the shared-folder chooser opens: beside the class it is for.
    var folderBesideTheChosenClass: URL? {
        guard let choosingSharedFor else {
            return nil
        }
        for course in courses where course.id == choosingSharedFor {
            return course.directoryURL.deletingLastPathComponent()
        }
        return nil
    }

    /// The teacher chose a shared folder for one row: check it off the main
    /// actor and either re-measure that row with it or say beside the row
    /// why it cannot be the one.
    func chooseShared(_ folderURL: URL) {
        guard let rowID = choosingSharedFor else {
            return
        }
        var chosenCourse: ReferenceImportSource.FoundCourse?
        for course in courses where course.id == rowID {
            chosenCourse = course
        }
        guard let course = chosenCourse else {
            return
        }
        let openFolderURL: URL? = workspace.workspaceURL
        let day: CalendarDay = today
        Task { @MainActor in
            let choice: ReferenceImportSource.SharedChoice = await ReferenceImportSource.chooseShared(
                for: course,
                sharedFolderURL: folderURL,
                workingFolderURL: openFolderURL,
                leavingBehind: ReferenceImporter.leftBehindNames,
                on: day
            )
            switch choice {
            case .refused(let sentence):
                sharedPickProblem[rowID] = sentence
            case .accepted(let remeasured):
                sharedPickProblem[rowID] = nil
                guard var updated = source else {
                    return
                }
                var index: Int = 0
                for existing in updated.courses {
                    if existing.id == rowID {
                        updated.courses[index] = remeasured
                    }
                    index += 1
                }
                source = updated
            }
        }
    }

    /// Import: at once, or once the question is answered when the one course
    /// has a name that is taken (#1002).
    func importOrAsk() {
        replaceRefusal = nil
        guard let coursesDirectoryURL = workspace.coursesDirectoryURL else {
            return
        }
        guard let taken = takenName(in: coursesDirectoryURL) else {
            startImporting()
            return
        }
        Task { @MainActor in
            guard let question = await ReferenceReplacer.question(
                about: taken, coursesDirectoryURL: coursesDirectoryURL
            ) else {
                startImporting()
                return
            }
            nameIsTaken = question
        }
    }

    /// - Parameter answer: what the teacher answered when the one course of
    ///   this import had a name that is taken; nil when nothing was asked.
    func startImporting(answer: ReferenceReplacer.Answer? = nil) {
        guard let coursesDirectoryURL = workspace.coursesDirectoryURL,
              let source else {
            return
        }
        let world: ReferenceReplacer.World = ReferenceReplacer.World(obsidianOpening: workspace.obsidianOpening)
        var replacing: String?
        // The group as the question named it: a year, or the teacher's own
        // name for the courses with none.
        var replacedGroup: String = ""
        if case .replace(let folderName, let folderNumber) = answer {
            // Before the import starts, so a teacher is not kept waiting for
            // a course that would then be refused.
            if let refusal = ReferenceReplacer.refusal(
                toReplace: folderName, course: requests.first?.course.courseCode ?? folderName, folderNumber: folderNumber,
                inTheWayNow: takenName(in: coursesDirectoryURL),
                coursesDirectoryURL: coursesDirectoryURL, world: world
            ) {
                replaceRefusal = refusal
                return
            }
            replacing = folderName
            replacedGroup = ReferenceReplacer.groupLabel(
                ofFolder: folderName, coursesDirectoryURL: coursesDirectoryURL
            ) ?? ""
        }
        var chosen: [ReferenceImporter.Request] = requests
        if let answer, chosen.count == 1 {
            chosen[0].answer = answer
        }
        let folderNames: [String] = ReferenceShelfStore.folderNamesOnDisk(inCoursesDirectory: coursesDirectoryURL)
        let shelved: [ReferenceCourseRule.Shelved] = ReferenceShelfStore.shelvedOnDisk(
            inCoursesDirectory: coursesDirectoryURL, on: today
        )
        stage = .copying

        run = Task { @MainActor in
            let results: [ReferenceImporter.Outcome] = await ReferenceImporter.importCourses(
                chosen,
                into: coursesDirectoryURL,
                existingFolderNames: folderNames,
                alreadyShelved: shelved,
                // A zip is named by its own file name on the trail, not by
                // the folder it was opened into.
                from: openedZipFolderURL == nil ? source.rootURL : chosenURL,
                replaceWorld: world,
                progress: { step in
                    progress = step
                }
            )
            outcomes = results
            if let replacing, chosen.count == 1, results.count == 1 {
                switch results[0] {
                case .imported(let made), .importedWithSomethingMissing(let made, _, _):
                    replacedNote = ReferenceReplaceWording.replacedNote(
                        course: made.displayCode, group: replacedGroup, folder: replacing
                    )
                default:
                    break
                }
            }
            stage = ImportCoursesForReferenceSheet.stageAfterImporting(results)
            if let course = ImportCoursesForReferenceSheet.courseNotReplacedForAFullDisk(in: results) {
                progress = nil
                courseNotReplaced = course
                saysTheDiskIsFull = true
            }

            var landed: [String] = []
            for outcome in results {
                if case .imported(let made) = outcome {
                    landed.append(made.folderName)
                }
                if case .importedWithSomethingMissing(let made, _, _) = outcome {
                    landed.append(made.folderName)
                }
            }
            onImport(landed)
        }
    }
}
