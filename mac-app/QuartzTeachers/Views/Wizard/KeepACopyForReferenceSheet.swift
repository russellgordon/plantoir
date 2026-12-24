import SwiftUI

/// "Keep a Copy for Reference…" — one of the two ways a reference course is
/// made. The other is "Import Courses for Reference…"
/// (`ImportCoursesForReferenceSheet`), which is the same act with a different
/// source and ends in the same function.
///
/// A school year, a folder name, and two sentences saying what the copy IS.
/// The course the teacher is teaching is not touched and not mentioned again:
/// they keep teaching it, and they remove it themselves when the time comes.
struct KeepACopyForReferenceSheet: View {

    // MARK: - Stored properties

    let course: Course

    /// Called with the new folder's name once the copy is made, so the
    /// sidebar can reload and select it.
    let onCopy: (String) -> Void

    @Environment(\.dismiss) var dismiss
    @Environment(WorkspaceModel.self) var workspace

    /// The school year the copy is filed under, or nil for "Other".
    ///
    /// **Pre-selected to the CURRENT school year** (Russell's decision): the
    /// teacher is copying the course they are teaching NOW, so "now" is the
    /// year the copy records. "No year" is one click away in the same list,
    /// for a course full of example content.
    @State var schoolYear: Int?

    @State var folderName: String = ""
    @State var problem: String?
    @State var isCopying: Bool = false

    /// What of the course's `.obsidian` the copy leaves behind (#255). Read
    /// once when the sheet appears — one `lstat` or two and one listing —
    /// rather than on every redraw of `body`.
    @State var addOns: ObsidianAddOns.Found = ObsidianAddOns.Found()

    /// The warning before a reference course is replaced, while it is up
    /// (#572, second piece).
    @State var replaceWarning: ReferenceReplacer.Warning?

    /// The day the year list is built from. A stored property rather than a
    /// call to the clock inside the body, so the list cannot change under
    /// the teacher mid-sheet — and so a test can move it.
    let today: CalendarDay

    // MARK: - Computed properties

    var offeredYears: [Int] {
        return SchoolYear.offeredStartingYears(on: today)
    }

    /// What is wrong with the choices as they stand, or nil.
    var entryProblem: String? {
        if let whyNotWhateverItsName {
            return whyNotWhateverItsName
        }
        return CourseCodeRule.problem(folderName, existingCodes: existingFolderNames)
    }

    /// Why the copy cannot be made that is not about the folder's name: one
    /// that failed, or another copy already in the year. The box is not
    /// marked for it.
    var whyNotWhateverItsName: String? {
        if let problem {
            return problem
        }
        if let trouble = ReferenceCourseRule.trouble(
            placing: course.displayCode,
            inYear: schoolYear,
            among: workspace.shelvedReferenceCourses(on: today)
        ) {
            return trouble.sentence
        }
        return nil
    }

    /// The course on the shelf the copy would clash with in the chosen
    /// year: the one Replace It… would replace, or nil. Still offered when
    /// a refusal of it is showing, so the teacher can try again once the
    /// preview or Obsidian is closed.
    var courseInTheWay: ReferenceCourseRule.Shelved? {
        return ReferenceCourseRule.courseInTheWay(
            placing: course.displayCode,
            inYear: schoolYear,
            among: workspace.shelvedReferenceCourses(on: today)
        )
    }

    var existingFolderNames: [String] {
        var names: [String] = []
        for candidate in workspace.courses {
            names.append(candidate.code)
        }
        return names
    }

    var canCopy: Bool {
        return entryProblem == nil && !folderName.isEmpty && !isCopying
    }

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            Picker("School year", selection: $schoolYear) {
                ForEach(offeredYears, id: \.self) { year in
                    Text(SchoolYear.label(forStartingYear: year)).tag(Int?.some(year))
                }
                Text(SchoolYear.otherGroupName).tag(Int?.none)
            }
            .onChange(of: schoolYear) {
                problem = nil
                folderName = proposedFolderName()
            }

            // An empty title for the same reason as the wizard's unit word
            // (#354): a titled field in a labelled row draws its title twice.
            LabeledContent("Folder name") {
                TextField("", text: $folderName, prompt: Text("Folder name"))
                    .borderedTextField()
                    .refusedEntry(whyNotWhateverItsName == nil ? entryProblem : nil)
                    .accessibilityLabel(Text("Folder name"))
                    .accessibilityIdentifier("keepACopyFolderName")
            }

            if let entryProblem {
                HStack(alignment: .firstTextBaseline, spacing: 12) {
                    (whyNotWhateverItsName == nil
                        ? RefusedEntry.sentence(entryProblem) : StatusColour.blocking.sentence(entryProblem))
                        .fixedSize(horizontal: false, vertical: true)
                        .accessibilityIdentifier("keepACopyProblem")
                    // Beside the shelf rule's refusal, and only there
                    // (#572): the one answer to it.
                    if let inTheWay = courseInTheWay {
                        Spacer(minLength: 0)
                        Button(ReferenceReplaceWording.replaceButton) {
                            offerToReplace(inTheWay.folderName)
                        }
                        .disabled(isCopying)
                        .accessibilityIdentifier("replaceReferenceCourseButton")
                    }
                }
            }

            // The calm note, said where the teacher is deciding rather than
            // after the fact. No icon, and no "cannot".
            //
            // Said here BEFORE the copy exists, so there is nothing to census
            // yet — what the copy's own pane says afterwards is gated on
            // whether the locking actually took, which is where a volume that
            // cannot carry the flag shows up.
            VStack(alignment: .leading, spacing: 4) {
                if let addOnsNote = KeepACopyForReferenceSheet.addOnsNote(
                    course: course.displayCode, found: addOns
                ) {
                    Text(addOnsNote)
                        .accessibilityIdentifier("keepACopyAddOnsNote")
                }
                Text(ReferenceWording.pagesAreLocked)
            }
            .font(.callout)
            .foregroundStyle(.secondary)
            .fixedSize(horizontal: false, vertical: true)

            HStack {
                Spacer()
                Button("Cancel", role: .cancel) {
                    dismiss()
                }
                .keyboardShortcut(.cancelAction)
                Button("Keep a Copy") {
                    keepACopy()
                }
                .defaultButton(isEnabled: canCopy)
                .accessibilityIdentifier("keepACopyButton")
            }
        }
        .padding([.horizontal, .bottom], 20)
        .sheetTitle(ReferenceWording.keepACopyTitle(course: course.displayCode), explanation: {
            Text(ReferenceWording.copyIsASnapshot(course: course.displayCode))
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)
        })
        .frame(width: 460)
        .replaceReferenceCourseAlert($replaceWarning) { folderName in
            keepACopy(replacing: folderName)
        }
        .onAppear {
            if folderName.isEmpty {
                folderName = proposedFolderName()
            }
            addOns = ObsidianAddOns.found(inCourseAt: course.directoryURL)
        }
    }

    // MARK: - Initializer

    init(course: Course, today: CalendarDay = CalendarDay.today(), onCopy: @escaping (String) -> Void) {
        self.course = course
        self.today = today
        self.onCopy = onCopy
        _schoolYear = State(initialValue: SchoolYear.startingYear(on: today))
    }

    // MARK: - Functions

    /// The sentence about add-ons, or nil when the course has none — an
    /// empty add-ons folder says nothing, because telling a teacher their
    /// add-ons stay behind when they have none would be false (#255).
    static func addOnsNote(course: String, found: ObsidianAddOns.Found) -> String? {
        if found.isEmpty {
            return nil
        }
        return ReferenceWording.keepACopyLeavesAddOnsBehind(course: course)
    }

    func proposedFolderName() -> String {
        return ReferenceCourseRule.proposedFolderName(
            forCode: course.displayCode,
            schoolYear: schoolYear,
            existingFolderNames: existingFolderNames
        )
    }

    /// Replace It…: the refusal, said where the sheet's own problems are, or
    /// the warning (`ReferenceReplacer.offer`).
    func offerToReplace(_ folderName: String) {
        guard let coursesDirectoryURL = workspace.coursesDirectoryURL else {
            return
        }
        let world: ReferenceReplacer.World = ReferenceReplacer.World(obsidianOpening: workspace.obsidianOpening)
        Task { @MainActor in
            let offer: ReferenceReplacer.Offer = await ReferenceReplacer.offer(
                toReplace: folderName, coursesDirectoryURL: coursesDirectoryURL, world: world
            )
            switch offer {
            case .refused(let sentence):
                problem = sentence
            case .warn(let warning):
                replaceWarning = warning
            }
        }
    }

    /// The copy, made in place of the course on the shelf the teacher was
    /// warned about (#572). The sheet stays up while the old course is
    /// backed up, and says why if it was not replaced.
    func keepACopy(replacing folderName: String) {
        guard let coursesDirectoryURL = workspace.coursesDirectoryURL else {
            return
        }
        isCopying = true
        let world: ReferenceReplacer.World = ReferenceReplacer.World(obsidianOpening: workspace.obsidianOpening)
        Task { @MainActor in
            do {
                let made: ReferenceCopier.Made = try await ReferenceCopier.keepACopy(
                    of: course,
                    replacing: folderName,
                    schoolYear: schoolYear,
                    coursesDirectoryURL: coursesDirectoryURL,
                    shelved: workspace.shelvedReferenceCourses(on: today),
                    world: world
                )
                dismiss()
                onCopy(made.folderName)
            } catch {
                isCopying = false
                problem = error.localizedDescription
            }
        }
    }

    func keepACopy() {
        guard let coursesDirectoryURL = workspace.coursesDirectoryURL else {
            return
        }
        isCopying = true
        do {
            let made: ReferenceCopier.Made = try ReferenceCopier.keepACopy(
                of: course,
                named: CourseCodeRule.normalized(folderName),
                schoolYear: schoolYear,
                coursesDirectoryURL: coursesDirectoryURL
            )
            dismiss()
            onCopy(made.folderName)
        } catch {
            isCopying = false
            problem = error.localizedDescription
        }
    }
}
