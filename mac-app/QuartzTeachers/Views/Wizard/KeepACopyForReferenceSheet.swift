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

    /// The question asked when the year already has a course of this name,
    /// while it is up (#1002).
    @State var nameIsTaken: ReferenceReplacer.NameIsTaken?

    /// Why the course already there was not replaced. Kept apart from
    /// `problem`, because Keep a Copy stays live: pressing it asks again.
    @State var replaceProblem: String?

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
    /// that failed. The box is not marked for it. A course of this name
    /// already in the year is no problem here: Keep a Copy asks about it.
    var whyNotWhateverItsName: String? {
        return problem
    }

    /// Why the name typed is refused, for the box's mark: not a copy or a
    /// replace that failed.
    var refusedName: String? {
        return whyNotWhateverItsName == nil ? entryProblem : nil
    }

    /// The sentence shown under the box: what is wrong with the choices, or
    /// why the last replace did not happen.
    var sentenceShown: String? {
        return entryProblem ?? replaceProblem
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
                replaceProblem = nil
                folderName = proposedFolderName()
            }

            // An empty title for the same reason as the wizard's unit word
            // (#354): a titled field in a labelled row draws its title twice.
            LabeledContent("Folder name") {
                TextField("", text: $folderName, prompt: Text("Folder name"))
                    .borderedTextField()
                    .refusedEntry(refusedName)
                    .accessibilityLabel(Text("Folder name"))
                    .accessibilityIdentifier("keepACopyFolderName")
            }

            if let sentenceShown {
                (refusedName == nil ? StatusColour.blocking.sentence(sentenceShown) : RefusedEntry.sentence(sentenceShown))
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("keepACopyProblem")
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
                DialogHelpButton(.keepForReference)
                Spacer()
                Button("Cancel", role: .cancel) {
                    dismiss()
                }
                .keyboardShortcut(.cancelAction)
                Button("Keep a Copy") {
                    keepACopyOrAsk()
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
        .replaceReferenceCourseAlert($nameIsTaken) { (answer: ReferenceReplacer.Answer) in
            switch answer {
            case .keepBoth:
                keepACopy(besideTheOther: true)
            case .replace(let folderName, let folderNumber):
                keepACopy(replacing: folderName, folderNumber: folderNumber)
            }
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

    /// The course on the shelf whose name the copy would take in the chosen
    /// year, and the name it would have beside it, or nil. Read from the
    /// disk, so asked only when a button is pressed.
    func takenName(in coursesDirectoryURL: URL) -> ReferenceCourseRule.TakenName? {
        return ReferenceCourseRule.takenName(
            placing: course.displayCode,
            in: ReferenceShelf.Place.forYear(schoolYear),
            among: ReferenceShelfStore.shelvedOnDisk(inCoursesDirectory: coursesDirectoryURL, on: today)
        )
    }

    func proposedFolderName() -> String {
        return ReferenceCourseRule.proposedFolderName(
            forCode: course.displayCode,
            schoolYear: schoolYear,
            existingFolderNames: existingFolderNames
        )
    }

    /// Keep a Copy: at once, or once the question is answered when the year
    /// already has a course of this name (#1002).
    func keepACopyOrAsk() {
        replaceProblem = nil
        guard let coursesDirectoryURL = workspace.coursesDirectoryURL else {
            return
        }
        if folderName == proposedFolderName() {
            // The name proposed, not one the teacher typed: proposed again
            // from the folders that are there now.
            folderName = ReferenceCourseRule.proposedFolderName(
                forCode: course.displayCode,
                schoolYear: schoolYear,
                existingFolderNames: ReferenceShelfStore.folderNamesOnDisk(inCoursesDirectory: coursesDirectoryURL)
            )
        }
        guard let taken = takenName(in: coursesDirectoryURL) else {
            keepACopy(besideTheOther: false)
            return
        }
        Task { @MainActor in
            guard let question = await ReferenceReplacer.question(
                about: taken, coursesDirectoryURL: coursesDirectoryURL
            ) else {
                keepACopy(besideTheOther: false)
                return
            }
            nameIsTaken = question
        }
    }

    /// The copy, made in place of the course on the shelf the question was
    /// about (#572). The sheet stays up while the old course is backed up,
    /// and says why if it was not replaced.
    func keepACopy(replacing folderName: String, folderNumber: UInt64?) {
        guard let coursesDirectoryURL = workspace.coursesDirectoryURL else {
            return
        }
        let world: ReferenceReplacer.World = ReferenceReplacer.World(obsidianOpening: workspace.obsidianOpening)
        if let refusal = ReferenceReplacer.refusal(
            toReplace: folderName, course: course.displayCode, folderNumber: folderNumber,
            inTheWayNow: takenName(in: coursesDirectoryURL),
            coursesDirectoryURL: coursesDirectoryURL, world: world
        ) {
            replaceProblem = refusal
            return
        }
        isCopying = true
        Task { @MainActor in
            do {
                let made: ReferenceCopier.Made = try await ReferenceCopier.keepACopy(
                    of: course,
                    replacing: folderName,
                    schoolYear: schoolYear,
                    coursesDirectoryURL: coursesDirectoryURL,
                    shelved: ReferenceShelfStore.shelvedOnDisk(inCoursesDirectory: coursesDirectoryURL, on: today),
                    world: world
                )
                dismiss()
                onCopy(made.folderName)
            } catch {
                isCopying = false
                replaceProblem = error.localizedDescription
            }
        }
    }

    /// The copy, under the folder name in the box. `besideTheOther` is Keep
    /// Both: it is given the number that makes its name free, "ICS3U 2".
    func keepACopy(besideTheOther: Bool) {
        guard let coursesDirectoryURL = workspace.coursesDirectoryURL else {
            return
        }
        var copyNumber: Int?
        if besideTheOther {
            copyNumber = ReferenceCourseRule.copyNumberForAnArrival(
                ofCode: course.displayCode,
                in: ReferenceShelf.Place.forYear(schoolYear),
                among: ReferenceShelfStore.shelvedOnDisk(inCoursesDirectory: coursesDirectoryURL, on: today)
            )
        }
        isCopying = true
        do {
            let made: ReferenceCopier.Made = try ReferenceCopier.keepACopy(
                of: course,
                named: CourseCodeRule.normalized(folderName),
                schoolYear: schoolYear,
                copyNumber: copyNumber,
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
