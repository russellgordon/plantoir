import SwiftUI

/// Collects the same answers the command-line setup wizard asks for, then
/// creates the course by running the real `./setup.sh` (see
/// `NewCourseCreator`). Progress streams into a console at the bottom.
struct NewCourseWizardView: View {

    // MARK: - Stored properties

    @Environment(WorkspaceModel.self) var workspace
    @Environment(\.dismiss) var dismiss

    @State var creator = NewCourseCreator()

    @State var courseCode: String = ""
    @State var courseName: String = ""

    /// What this course calls a unit — "Unit 2, Day 3", or "Module 2, Day 3".
    /// Asked here because the ready-made pages are poured in this word, so
    /// nothing needs renaming afterwards. A course already in use changes it
    /// from Course Settings → Rename… (`UnitWordRenamer`), which renames the
    /// class pages and follows the links.
    @State var unitWord: String = ClassPageTerm.standard

    /// "This is a club" (#267). Follows `ClubCodeRule` — so CODING arrives
    /// ticked and ICS3U does not — until the teacher touches it, and from
    /// then on it is theirs. Wizard state only: what is written is the four
    /// words below and the numbered scheme, never an `is_club` flag, which
    /// could disagree with them.
    ///
    /// This is the teacher's OWN tick, nil until they touch the box. Whether
    /// the box is ticked is `isClubCourse`, worked out from this and the code
    /// each time it is asked, never a copy kept in step (#1146).
    @State var teachersClubChoice: Bool? = nil

    /// The club's words, each editable before Create and none switchable
    /// afterwards (Russell, 2026-09-24). `classFolderName` is the entry of
    /// `perSectionFolders` that holds the class pages, RECORDED as
    /// `class_folder` rather than guessed — "All Meetings" has no "class" in
    /// it for the guess to find.
    @State var classFolderName: String = ClubVocabulary.course.classFolder
    @State var frontPageHeading: String = ClubVocabulary.course.frontPageHeading
    @State var classNoun: ClassNoun = ClubVocabulary.course.noun

    /// The province the course-code picker is currently browsing —
    /// narrows its suggestion list, never gates typing a code straight
    /// through. Defaults to Ontario, the more common case, so nothing is
    /// disabled before a teacher has touched the form.
    @State var province: String = "ON"

    /// The course-code field's own focus state, published up by
    /// `CourseCodePickerView`. The field's on-screen position is read
    /// separately, via an anchor preference resolved at the top of
    /// `body` — see `CourseCodeFieldAnchorKey`. The popup stays open for
    /// as long as this is true — including once the typed text is
    /// already an exact code. An earlier version closed the popup the
    /// instant the text matched exactly, which Russell found
    /// disorienting in practice: finish typing "ICS3U" and the whole
    /// list vanishes, right when a teacher would expect to SEE the row
    /// they just typed confirming it's the right one (2026-08-22). It
    /// closes only when the field loses focus — a selection sets this to
    /// false itself (see `selectCourseCodeSuggestion`), and clicking
    /// elsewhere does the same the ordinary way SwiftUI focus works.
    ///
    /// TRUE at open (#457, the HIG sweep — Russell: yes): the wizard opens
    /// with the cursor in the code field, the field a teacher came to type
    /// in, rather than on Add Example Course. The list does not open with
    /// it — see `courseCodeSuggestionsManuallyDismissed` — so the form is
    /// not covered before anything has been typed.
    @State var courseCodeFieldIsFocused: Bool = true

    /// True once Escape has closed the popup without moving focus out of
    /// the field — reset the moment the code changes (typing should
    /// reopen it) or the field regains focus. Kept separate from
    /// `courseCodeFieldIsFocused` because Escape should NOT blur the
    /// field, only hide the list — a teacher can keep typing right after,
    /// same as dismissing a native combo box's popup. Also what makes
    /// Escape here NOT fall through to dismissing the whole wizard sheet
    /// — see the `.onKeyPress(.escape)` on `CourseCodePickerView`'s field
    /// (Russell, 2026-08-22).
    ///
    /// TRUE at open, so the focus the wizard opens with does not also open
    /// the list over the form: typing, ↓ or the chevron opens it, as in Copy
    /// a Page (#457, the HIG sweep).
    @State var courseCodeSuggestionsManuallyDismissed: Bool = true

    /// Which suggestion the arrow keys are sitting on, or `nil` when the
    /// teacher has not walked the list — the state behind Russell's
    /// 2026-08-23 ask that up/down/Return work here the way they do in a
    /// real `NSComboBox`. Held as a CODE rather than an index because
    /// the list re-filters on every keystroke: an index would silently
    /// come to mean a different course, while a code that is no longer
    /// in the list resolves to no highlight at all, which is the honest
    /// answer.
    @State var highlightedCourseCode: String?

    /// The last name this view filled in automatically. Auto-fill only
    /// ever replaces its own suggestion, never a name the teacher typed.
    @State var lastSuggestedName: String = ""
    @State var customShortName: String = ""
    @State var locale: String = "en-US"
    @State var sectionNumbersText: String = "1"
    @State var emoji: String = "📚"
    @State var colourSchemeID: String = "quartz-standard"
    @State var showsSectionMarker: Bool = true

    /// The teacher's own setting of "Show the grade in the site title", once
    /// they have made one; until then it follows "This is a club".
    @State var teachersGradeChoice: Bool? = nil

    /// Whether the new course starts with the ready-made example content
    /// written for its course code (when the app has some).
    @State var prepopulatesExampleContent: Bool = true

    /// Whether a course code with no example content starts from its
    /// subject skeleton — folders that suit the subject, a semester of
    /// class pages to rename, and placeholders saying what belongs where.
    @State var startsFromSkeleton: Bool = true

    /// Whether the example content brings the official curriculum pages
    /// along with it.
    @State var includesCurriculumPages: Bool = true
    @State var includesCurriculumCoverage: Bool = true
    @State var includesCoverageNotes: Bool = true

    /// Whether the factory structure uses Grove's names (Grove Time, SIC
    /// Drop-In Sessions, College Board Curriculum) instead of the
    /// school-neutral defaults (#891).
    @State var usesLCSTerminology: Bool = false
    @State var fontChoice: FontChoice = FontChoice.systemDefault

    /// Where this course's sections deploy: Cloudflare Pages (the default
    /// for a new course since #668), Netlify, or a folder on this Mac for
    /// teachers who upload to their own web host. Always WRITTEN to the new
    /// course's file, so the absent-key fallback (Netlify) only ever reaches
    /// courses made before — `PublishingDestinations.whyTheyDiffer`.
    @State var deployTarget: String = PublishingDestinations.newCourseDefault
    @State var deployFolderPath: String = ""

    /// Extra destinations this course ALSO publishes to, beyond
    /// `deployTarget` — see `CourseConfiguration.additionalDeployTargets`.
    @State var additionalDeployTargets: [CourseConfiguration.AdditionalDeployTarget] = []

    @State var expandOnFolderClick: Bool = false
    @State var showReadingTime: Bool = false
    @State var footerHTML: String = ""

    @State var sharedFolders: [String] = WizardDefaults.sharedFolders
    @State var sharedFiles: [String] = WizardDefaults.sharedFiles
    @State var perSectionFolders: [String] = WizardDefaults.perSectionFolders
    @State var perSectionFiles: [String] = WizardDefaults.perSectionFiles
    @State var gradedFolders: [String] = ["Tasks"]

    /// The curriculum folders the teacher ticked under "Curriculum folders"
    /// (#128), or nil while they have not touched the list — in which case
    /// nothing is written and setup records the payload's own folder, exactly
    /// as before, so the file every earlier path wrote is unchanged.
    @State var curriculumFolderTicks: [String]? = nil

    /// What the last adoption put into the five lists above, so that turning
    /// the skeleton toggle off can put the defaults back for exactly the
    /// lists the teacher has NOT edited since. Nil until a skeleton is
    /// adopted, and nil again the moment one is given up.
    @State var adoptedStructure: WizardStructure.Lists?

    @State var validationProblem: String?

    /// `validationProblem` says again what a marked box says, so it has no
    /// mark of its own (ruling 282.2; rulings 206 and 207).
    @State var aBoxIsMarkedForIt: Bool = false
    @State var hasStarted: Bool = false

    /// "Keep this course for reference" (#572): the course goes straight
    /// onto the Reference Courses shelf, even when a live course has its
    /// code. Offered only for a code with ready-made pages
    /// (`ReferenceChoice.offered`); what is made is `ReferenceCreation`'s.
    @State var keepsForReference: Bool = false

    /// True when the wizard was opened from New Reference Course… on the
    /// shelf, which is what decides whether a code with no ready-made pages
    /// is told so where the choice would be.
    @State var cameForReference: Bool = false

    /// The school year a course kept for reference is filed under, or nil
    /// for "Other". The current school year to start with, so a newer
    /// example lands beside last year's rather than clashing in Other.
    @State var referenceSchoolYear: Int?

    /// The group the teacher made that a course kept for reference goes in
    /// (#572, third piece), or nil for "Its school year". The picker is
    /// drawn only when the teacher has made a group.
    @State var referenceGroupID: String?

    /// The day the year list is built from, fixed for the life of the sheet
    /// so the list cannot change under the teacher.
    let today: CalendarDay

    /// The question asked when the group chosen already has a reference course
    /// of this code, while it is up (#1002).
    @State var nameIsTaken: ReferenceReplacer.NameIsTaken?

    /// What the progress header is called — the wizard creates a course,
    /// but the same sheet also adds the example course.
    @State var progressTitle: String = WizardWording.coursePanelWords.creatingTitle

    // MARK: - Initializer

    init(
        creator: NewCourseCreator = NewCourseCreator(),
        startedForTesting: Bool = false,
        courseCode: String = "",
        prepopulatesExampleContent: Bool = true,
        startsFromSkeleton: Bool = true,
        includesCurriculumPages: Bool = true,
        includesCurriculumCoverage: Bool = true,
        sharedFolders: [String] = WizardDefaults.sharedFolders,
        sharedFiles: [String] = WizardDefaults.sharedFiles,
        perSectionFolders: [String] = WizardDefaults.perSectionFolders,
        perSectionFiles: [String] = WizardDefaults.perSectionFiles,
        gradedFolders: [String] = ["Tasks"],
        isClubCourse: Bool? = nil,
        classFolderName: String = ClubVocabulary.course.classFolder,
        unitWord: String = ClassPageTerm.standard,
        frontPageHeading: String = ClubVocabulary.course.frontPageHeading,
        classNoun: ClassNoun = ClubVocabulary.course.noun,
        curriculumFolderTicks: [String]? = nil,
        startsForReference: Bool = false,
        today: CalendarDay = CalendarDay.today()
    ) {
        self.today = today
        _keepsForReference = State(initialValue: startsForReference)
        _cameForReference = State(initialValue: startsForReference)
        _referenceSchoolYear = State(initialValue: SchoolYear.startingYear(on: today))
        _creator = State(initialValue: creator)
        _curriculumFolderTicks = State(initialValue: curriculumFolderTicks)
        if startedForTesting {
            _hasStarted = State(initialValue: true)
        }
        _courseCode = State(initialValue: courseCode)
        _prepopulatesExampleContent = State(initialValue: prepopulatesExampleContent)
        _startsFromSkeleton = State(initialValue: startsFromSkeleton)
        _includesCurriculumPages = State(initialValue: includesCurriculumPages)
        _includesCurriculumCoverage = State(initialValue: includesCurriculumCoverage)
        _sharedFolders = State(initialValue: sharedFolders)
        _sharedFiles = State(initialValue: sharedFiles)
        _perSectionFolders = State(initialValue: perSectionFolders)
        _perSectionFiles = State(initialValue: perSectionFiles)
        _gradedFolders = State(initialValue: gradedFolders)
        _teachersClubChoice = State(initialValue: isClubCourse)
        _classFolderName = State(initialValue: classFolderName)
        _unitWord = State(initialValue: unitWord)
        _frontPageHeading = State(initialValue: frontPageHeading)
        _classNoun = State(initialValue: classNoun)
    }

    // MARK: - Computed properties

    /// Whether "This is a club" is ticked (`ClubCodeRule.isTicked`).
    var isClubCourse: Bool {
        return ClubCodeRule.isTicked(
            code: courseCode, teachersChoice: teachersClubChoice, cameForReference: cameForReference
        )
    }

    /// Whether the site title leads with the grade ("Grade 12 …").
    var showsGradeInTitle: Bool {
        return ClubFill.showsGradeInTitle(isClub: isClubCourse, teachersChoice: teachersGradeChoice)
    }

    /// The grade switch's binding: a setting of the teacher's own is theirs
    /// from then on, whatever the club box becomes.
    var gradeInTitleBinding: Binding<Bool> {
        return Binding(
            get: {
                return showsGradeInTitle
            },
            set: { newValue in
                teachersGradeChoice = newValue
            }
        )
    }

    /// The code box's binding: every change goes through `changeCourseCode`.
    var courseCodeBinding: Binding<String> {
        return Binding(
            get: {
                return courseCode
            },
            set: { newCode in
                changeCourseCode(to: newCode)
            }
        )
    }

    /// "This is a club"'s binding. A tick of the teacher's own is theirs from
    /// then on, whatever the code becomes.
    var clubBinding: Binding<Bool> {
        return Binding(
            get: {
                return isClubCourse
            },
            set: { newValue in
                let wasAClub: Bool = isClubCourse
                teachersClubChoice = newValue
                if isClubCourse != wasAClub {
                    clubBoxChanged()
                }
            }
        )
    }

    /// The five lists as the structure editor is showing them now.
    var currentStructure: WizardStructure.Lists {
        return WizardStructure.Lists(
            sharedFolders: sharedFolders,
            sharedFiles: sharedFiles,
            perSectionFolders: perSectionFolders,
            perSectionFiles: perSectionFiles,
            gradedFolders: gradedFolders
        )
    }


    /// Why a club's class-pages folder cannot have this name, in the
    /// sentences a folder rename in Course Settings already uses
    /// (`SpecialFolderRenamer.problem`): empty, a "/" or ":", hidden, Media,
    /// a section folder's name, or the name of ANOTHER per-section folder.
    /// `perSectionFolders` holds the class folder itself, once, since the
    /// field renames its entry in place; that one entry is not a clash.
    static func clubClassFolderProblem(_ name: String, perSectionFolders: [String]) -> String? {
        let typed: String = name.trimmingCharacters(in: .whitespaces)
        var others: [String] = []
        var skippedItsOwnEntry: Bool = false
        for folder in perSectionFolders {
            if !skippedItsOwnEntry && folder == name {
                skippedItsOwnEntry = true
                continue
            }
            others.append(folder)
        }
        return SpecialFolderRenamer.problem(renaming: "", to: typed, existingNames: others)
    }

    /// The parsed timetable section numbers, e.g. "1,3" → [1, 3].
    /// What is wrong with the timetable sections as typed, or nil when
    /// nothing is. Written for the mistakes people actually make, and it
    /// matters beyond politeness: the parser silently DROPS pieces it
    /// cannot read, so "1,3 5" would quietly become just section 1.
    static func sectionNumbersProblem(_ text: String) -> String? {
        let trimmed: String = text.trimmingCharacters(in: .whitespaces)
        if trimmed.isEmpty {
            return "Enter at least one section number — e.g. 1, or 1,3."
        }

        var seen: [Int] = []
        for rawPart in trimmed.components(separatedBy: ",") {
            let part: String = rawPart.trimmingCharacters(in: .whitespaces)
            if part.isEmpty {
                return "There’s an empty spot between commas."
            }
            if let number = Int(part) {
                if number < 1 {
                    // Careful wording: a teacher may well teach only
                    // sections 2, 4, and 5 of a course — nothing requires
                    // the list to include 1, only that each number is one.
                    return "“\(part)” isn’t a section number — sections are 1 or higher."
                }
                if seen.contains(number) {
                    return "Section \(number) is listed more than once."
                }
                seen.append(number)
                continue
            }
            // "1 3 5": every space-separated piece is a number, so the
            // separators are what went wrong.
            var allPiecesAreNumbers: Bool = true
            for piece in part.split(separator: " ") {
                if Int(piece) == nil {
                    allPiecesAreNumbers = false
                }
            }
            if allPiecesAreNumbers && part.contains(" ") {
                return "Use commas between section numbers — e.g. \(part.split(separator: " ").joined(separator: ","))."
            }
            return "“\(part)” isn’t a section number — sections are whole numbers, like 1 or 3."
        }
        return nil
    }

    /// The problem with the sections as typed, live.
    var sectionNumbersProblem: String? {
        return NewCourseWizardView.sectionNumbersProblem(sectionNumbersText)
    }

    /// The course code as the course will have it.
    var normalizedCourseCode: String {
        return courseCode.trimmingCharacters(in: .whitespaces).uppercased()
    }

    /// Whether the form holds everything Create Course needs from the
    /// teacher (#987, D32): a course code with no problem, a name typed or known from the code,
    /// section numbers, a class-page word and, for a club, a class folder,
    /// each of which `startCreation` would accept. Only then is Create
    /// Course the default button, so a Return typed in the course-code
    /// field of a half-filled form still does nothing (the #457 review's
    /// measurement: it once made a club named by its code, its name empty).
    /// The checks that need Settings (Deploying) stay in `startCreation`,
    /// which refuses with a sentence as before.
    var formIsComplete: Bool {
        if courseCode.trimmingCharacters(in: .whitespaces).isEmpty || courseCodeProblem != nil {
            return false
        }
        if !NewCourseWizardView.nameIsSettled(typed: courseName, courseCode: courseCode) {
            return false
        }
        if NewCourseWizardView.sectionNumbersProblem(sectionNumbersText) != nil {
            return false
        }
        if ClassPageTerm.problem(with: unitWord) != nil {
            return false
        }
        if isClubCourse && NewCourseWizardView.clubClassFolderProblem(classFolderName, perSectionFolders: perSectionFolders) != nil {
            return false
        }
        return workspace.workspaceURL != nil
    }

    /// Whether Create Course takes Return (#987): once the form is complete
    /// (D32), and not while the course-code list is shown, where Return
    /// chooses the highlighted code (the #987 review). A default button's
    /// key equivalent is offered the press before the focused field's
    /// `onKeyPress`, so with both, Return created the course instead.
    static func createCourseIsTheDefault(formIsComplete: Bool, suggestionsAreShown: Bool) -> Bool {
        if suggestionsAreShown {
            return false
        }
        return formIsComplete
    }

    /// Whether the Cancel button answers Escape and Command-Period (#987):
    /// not while the course-code list is shown (the field's Escape puts it
    /// away first), and not while the course is being made (Russell,
    /// 2026-11-18: Escape does nothing then, as before #987).
    static func cancelAnswersEscape(suggestionsAreShown: Bool, isCreating: Bool) -> Bool {
        if suggestionsAreShown || isCreating {
            return false
        }
        return true
    }

    /// `cancelAnswersEscape` for the sheet as it stands.
    var escapeIsCancelNow: Bool {
        return NewCourseWizardView.cancelAnswersEscape(
            suggestionsAreShown: courseCodeSuggestionsAreShown,
            isCreating: creator.isCreating
        )
    }

    /// The problem with the code as typed, live.
    ///
    /// Shown under the field AND checked again at Create, so the explanation
    /// and the gate can never disagree. The rule itself lives in
    /// `CourseCodeRule` rather than here: renaming a course asks the same
    /// question, and a wizard that accepted a code renaming would refuse is
    /// a wizard that hands a teacher a course they cannot re-type.
    ///
    /// A course kept for reference is asked the code rule WITHOUT the clash
    /// (#572), and nothing is said of one of its code already on the shelf:
    /// Create asks about it (#1002). `ReferenceCreation.courseCodeProblem`.
    var courseCodeProblem: String? {
        return ReferenceCreation.courseCodeProblem(
            typed: courseCode,
            existingFolderNames: courseFolderNamesHere,
            keepsForReference: makesAReferenceCourse
        )
    }

    /// The code the teacher may have meant (#1019), offered under the box.
    var courseCodeSlip: CourseCodeSlip? {
        return CourseCodeSlip.found(in: courseCode, province: province)
    }

    /// The made group the Group picker chose, as the shelf has it now, or
    /// nil for "Its school year" (and for a group removed since).
    var chosenReferenceGroup: ReferenceShelf.MadeGroup? {
        guard let referenceGroupID else {
            return nil
        }
        return workspace.referenceShelf.arrangement.group(withID: referenceGroupID)
    }

    /// Where the course would sit on the shelf.
    var referencePlace: ReferenceShelf.Place {
        if let chosenReferenceGroup {
            return .made(chosenReferenceGroup.id)
        }
        return ReferenceShelf.Place.forYear(referenceSchoolYear)
    }

    /// The course on the shelf whose name a reference course of this code
    /// would take, and the name it would have beside it, or nil. Read from
    /// the disk, so asked only when a button is pressed.
    func takenName(in coursesDirectoryURL: URL) -> ReferenceCourseRule.TakenName? {
        if !makesAReferenceCourse {
            return nil
        }
        return ReferenceCourseRule.takenName(
            placing: courseCode,
            in: referencePlace,
            among: ReferenceShelfStore.shelvedOnDisk(inCoursesDirectory: coursesDirectoryURL, on: today)
        )
    }

    /// Asks Keep Both, Stop or Replace, once Create Reference Course is
    /// pressed.
    func askAboutTheTakenName(_ taken: ReferenceCourseRule.TakenName, in coursesDirectoryURL: URL) {
        Task { @MainActor in
            guard let question = await ReferenceReplacer.question(
                about: taken, coursesDirectoryURL: coursesDirectoryURL
            ) else {
                // It has gone since: pressed again, for the teacher.
                startCreation()
                return
            }
            nameIsTaken = question
        }
    }

    /// Every course folder in this working folder, live and reference.
    var courseFolderNamesHere: [String] {
        var names: [String] = []
        for course in workspace.courses {
            names.append(course.code)
        }
        return names
    }

    /// What the wizard offers about keeping this course for reference.
    var referenceChoice: ReferenceChoice {
        return ReferenceChoice.offered(
            code: courseCode,
            hasReadyMadePages: ExampleContentCatalog.hasContent(forCode: courseCode),
            isClub: isClubCourse,
            takenByACourseHere: ReferenceCreation.isTakenByACourseHere(
                courseCode, existingFolderNames: courseFolderNamesHere
            ),
            keepsForReference: keepsForReference,
            cameForReference: cameForReference
        )
    }

    /// True when Create will make a course for reference: the toggle is on
    /// AND it is offered for this code. A code changed to one without
    /// ready-made pages makes an ordinary course, and the button says so.
    var makesAReferenceCourse: Bool {
        return keepsForReference && referenceChoice == .toggle
    }

    /// The toggle's binding. Turning it on takes the ready-made pages, which
    /// are the whole of a reference course.
    var keepsForReferenceBinding: Binding<Bool> {
        return Binding(
            get: {
                return keepsForReference
            },
            set: { newValue in
                if newValue && !prepopulatesExampleContent {
                    prepopulatesExampleContent = true
                }
                keepsForReference = newValue
                validationProblem = nil
            }
        )
    }

    /// The reference choice, under the course code (#572). Which of the
    /// four shapes it takes is `ReferenceChoice.offered`'s answer.
    @ViewBuilder
    var referenceChoiceRow: some View {
        let typedCode: String = CourseCodeRule.normalized(courseCode)
        switch referenceChoice {
        case .notShown:
            EmptyView()
        case .toggle:
            VStack(alignment: .leading, spacing: 4) {
                Toggle(ReferenceCreationWording.toggleLabel, isOn: keepsForReferenceBinding)
                    .accessibilityIdentifier("referenceToggle")
                ExampleCaption(ReferenceCreationWording.toggleCaption)
                if keepsForReference {
                    Picker(ReferenceImportWording.schoolYearLabel, selection: $referenceSchoolYear) {
                        ForEach(SchoolYear.offeredStartingYears(on: today), id: \.self) { year in
                            Text(SchoolYear.label(forStartingYear: year)).tag(Int?.some(year))
                        }
                        Text(workspace.referenceShelf.arrangement.noYearTitle).tag(Int?.none)
                    }
                    .accessibilityIdentifier("referenceSchoolYearPicker")
                    // Only when there is a group to choose (plan review M8:
                    // the wizard is the one door with a Group picker; every
                    // other door files by year, and Move to Group does the
                    // rest).
                    if !workspace.referenceShelf.arrangement.groups.isEmpty {
                        Picker(ReferenceGroupWording.groupPickerLabel, selection: $referenceGroupID) {
                            Text(ReferenceGroupWording.groupPickerDefault).tag(String?.none)
                            ForEach(
                                ReferenceShelf.madeGroupsInOrder(workspace.referenceShelf.arrangement.groups),
                                id: \.id
                            ) { group in
                                Text(group.name).tag(String?.some(group.id))
                            }
                        }
                        .accessibilityIdentifier("referenceGroupPicker")
                    }
                }
            }
        case .offerUnderTheRefusal:
            HStack(alignment: .firstTextBaseline, spacing: 12) {
                Text(ReferenceCreationWording.offerUnderTheRefusal(code: typedCode))
                    .font(.caption)
                    .foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("referenceOffer")
                Spacer(minLength: 0)
                Button(ReferenceCreationWording.offerButton) {
                    keepsForReferenceBinding.wrappedValue = true
                }
                .accessibilityIdentifier("keepForReferenceButton")
            }
        case .noReadyMadePages:
            Text(ReferenceCreationWording.noReadyMadePages(code: typedCode))
                .font(.caption)
                .foregroundStyle(.secondary)
                .accessibilityIdentifier("noReadyMadePagesForReference")
        }
    }

    /// True when the example content, not the teacher, decides the
    /// course's folders and files — the pages were written for one exact
    /// layout, and a hand-edited structure would strand their links.
    var structureComesFromExampleContent: Bool {
        return takesExampleContent
            && ExampleContentCatalog.hasContent(forCode: courseCode)
    }

    var parsedSectionNumbers: [Int] {
        var result: [Int] = []
        let parts: [String] = sectionNumbersText.components(separatedBy: ",")
        for part in parts {
            let trimmed: String = part.trimmingCharacters(in: .whitespaces)
            if let number = Int(trimmed) {
                if number > 0 && !result.contains(number) {
                    result.append(number)
                }
            }
        }
        result.sort()
        return result
    }

    /// Whether a specific course — or club — has been identified. Nothing
    /// else in the form means anything before this: the name, the
    /// timetable, the appearance, even the folder structure all take
    /// their defaults from the code, so every other field and section
    /// stays disabled until it is true. True the moment the code field
    /// holds anything at all, typed by hand or chosen from its
    /// suggestions — a club code with no catalog entry counts too.
    var hasChosenCourse: Bool {
        return !courseCode.trimmingCharacters(in: .whitespaces).isEmpty
    }

    /// How many rows the popup offers at once when searching — an empty
    /// query instead browses the WHOLE province catalog (`Int.max`,
    /// effectively uncapped), since the popup scrolls a long list fine.
    static let courseCodeSearchResultLimit: Int = 40

    var courseCodeSuggestions: [CourseCatalogEntry] {
        let trimmed: String = courseCode.trimmingCharacters(in: .whitespaces)
        let limit: Int = trimmed.isEmpty ? Int.max : NewCourseWizardView.courseCodeSearchResultLimit
        return CourseCatalog.matching(courseCode, inProvince: province, limit: limit)
    }

    var courseCodeSuggestionIDs: [String] {
        var result: [String] = []
        for suggestion in courseCodeSuggestions {
            result.append(suggestion.id)
        }
        return result
    }

    /// Whether the suggestion popup is on screen right now. One place
    /// rather than three: the overlay draws on it, its animation keys
    /// off it, and the chevron button TOGGLES on it — and a toggle that
    /// disagreed with what is drawn would need pressing twice.
    var courseCodeSuggestionsAreShown: Bool {
        !hasStarted && courseCodeFieldIsFocused && !courseCodeSuggestionsManuallyDismissed
    }

    /// The highlighted entry, resolved against the CURRENT list — `nil`
    /// if the highlight's code has been filtered away by further typing.
    var highlightedCourseCodeEntry: CourseCatalogEntry? {
        guard let highlightedCourseCode else {
            return nil
        }
        for entry in courseCodeSuggestions where entry.code == highlightedCourseCode {
            return entry
        }
        return nil
    }

    /// Whether the "Short label" field is on screen, and `custom_short_name`
    /// written into `course_config.json`: while "This is a club" is on,
    /// whatever the code (ruling 233.6), and for a club's code with no grade
    /// in it however the switch is set. The rule is Course Settings' own (`ClubShortLabel`).
    var hasAShortLabelBox: Bool {
        return ClubShortLabel.hasABox(code: courseCode, isRecordedAsAClub: isClubCourse, savedLabel: "")
    }

    /// Whether the course will take the ready-made pages written for its
    /// code. Never for a club (#267): those pages are Unit/Day pages, which
    /// a numbered course does not read as class pages.
    var takesExampleContent: Bool {
        return prepopulatesExampleContent && !isClubCourse
    }

    var gradedFolderChoices: [String] {
        var choices: [String] = []
        for folder in sharedFolders {
            if !choices.contains(folder) {
                choices.append(folder)
            }
        }
        for folder in perSectionFolders {
            if !choices.contains(folder) {
                choices.append(folder)
            }
        }
        return choices
    }

    var gradedFoldersBinding: Binding<[String]> {
        return Binding(
            get: {
                return gradedFolders
            },
            set: { newValue in
                gradedFolders = newValue
            }
        )
    }

    /// Whether the curriculum pages written for this code can be offered
    /// at all — taken with the payload, or brought along into the
    /// subject's skeleton when the payload is declined (GitHub issue
    /// #251). The rule itself lives in `CourseConfiguration` so that it
    /// can be tested: a SwiftUI `@State` property has no backing store
    /// until the view is on screen.
    var curriculumPagesOffered: Bool {
        return CourseConfiguration.curriculumPagesOffered(
            codeHasExampleContent: ExampleContentCatalog.hasContent(forCode: courseCode) && !isClubCourse,
            payloadIncludesCurriculum: ExampleContentCatalog.includesCurriculum(forCode: courseCode),
            prepopulatesExampleContent: takesExampleContent,
            skeletonIsOffered: SkeletonCatalog.hasSkeleton(
                forCode: courseCode, takingExampleContent: takesExampleContent, numbered: isClubCourse
            ),
            startsFromSkeleton: startsFromSkeleton
        )
    }

    var effectiveCurriculumPagesEnabled: Bool {
        return curriculumPagesOffered && includesCurriculumPages
    }

    var effectiveCurriculumCoverageEnabled: Bool {
        return CourseConfiguration.curriculumCoverageEnabled(
            curriculumPagesOffered: curriculumPagesOffered,
            includesCurriculumPages: includesCurriculumPages,
            includesCurriculumCoverage: includesCurriculumCoverage
        )
    }

    /// The one curriculum folder the payload or skeleton declares, if any.
    var wizardDeclaredPayloadFolder: String? {
        return ExampleContentCatalog.curriculumFolder(forCode: courseCode)
            ?? SkeletonCatalog.family(forCode: courseCode)?.curriculumFolder
    }

    /// What this course will declare: the teacher's ticks, or the payload's
    /// folder while they have not touched the list.
    var wizardDeclaredCurriculumFolders: [String] {
        if let curriculumFolderTicks {
            return curriculumFolderTicks
        }
        if let declared = wizardDeclaredPayloadFolder {
            return [declared]
        }
        return []
    }

    /// Nothing is on disk yet: the payload's folder is the one that WILL hold
    /// expectation pages, when they are being installed (#128).
    var wizardCurriculumFoldersWithPages: [String] {
        guard effectiveCurriculumPagesEnabled, let declared = wizardDeclaredPayloadFolder else {
            return []
        }
        for folder in sharedFolders where folder.lowercased() == declared.lowercased() {
            return [folder]
        }
        return []
    }

    var wizardResolvedCurriculumFolders: [String] {
        return CurriculumFolderRule.resolvedFolders(
            declared: wizardDeclaredCurriculumFolders,
            in: sharedFolders,
            withPages: wizardCurriculumFoldersWithPages
        )
    }

    /// The "Curriculum folders" checkboxes (#128): offered only when there
    /// are two or more to choose between.
    var offeredCurriculumFolders: [String] {
        return CurriculumFoldersOffer.offered(folders: sharedFolders, declared: wizardDeclaredCurriculumFolders)
    }

    var tickedCurriculumFolders: [String] {
        let declared: [String] = wizardDeclaredCurriculumFolders
        let mapped: [String] = CurriculumFolderRule.mappedFolders(
            declared: declared, in: sharedFolders, withPages: wizardCurriculumFoldersWithPages
        )
        return CurriculumFoldersOffer.ticked(folders: sharedFolders, declared: declared, mapped: mapped)
    }

    var curriculumFolderTicksBinding: Binding<[String]> {
        return Binding(
            get: {
                return tickedCurriculumFolders
            },
            set: { newValue in
                let current: [String] = tickedCurriculumFolders
                for folder in newValue where !current.contains(folder) {
                    curriculumFolderTicks = CurriculumFoldersOffer.ticking(
                        folder, ticked: current, folders: sharedFolders
                    )
                    return
                }
                for folder in current where !newValue.contains(folder) {
                    if let written = CurriculumFoldersOffer.unticking(folder, ticked: current) {
                        curriculumFolderTicks = written
                    }
                    return
                }
            }
        )
    }

    func curriculumFolderTickProtection(for folder: String) -> ItemProtection {
        if CurriculumFoldersOffer.canUntick(folder, ticked: tickedCurriculumFolders) {
            return .ordinary
        }
        return .blocked(reason: CurriculumFoldersOffer.lastStaysTicked)
    }

    /// What a teacher is told when this course will start with nothing in
    /// it and no ready-made pages exist for the code — either because no
    /// skeleton exists either, or because they have turned the skeleton
    /// down. Both are the same situation, so both say the same sentence
    /// (`WizardWording.noExampleContentNote`, pinned by the contract).
    var noExampleContentNote: some View {
        Text(WizardWording.noExampleContentNote)
            .font(.caption)
            .foregroundStyle(.secondary)
            .accessibilityIdentifier("noExampleContentNote")
    }

    /// The same situation for a code that DOES have ready-made pages: the
    /// teacher declined them and then declined the skeleton too. A second
    /// sentence, because the first one opens by saying no example content
    /// is available for the code — which they have just been offered.
    ///
    /// Its own accessibility identifier rather than the other's: three
    /// sentences across two keys now, so sharing one would leave a test
    /// unable to say WHICH of them a teacher is reading. Windows matches
    /// (`contracts/shared-rules.json` → `wizard.whenTheNoteIsShown`).
    var noStartingContentNote: some View {
        Text(WizardWording.noStartingContentNote)
            .font(.caption)
            .foregroundStyle(.secondary)
            .accessibilityIdentifier("noStartingContentNote")
    }

    /// Which of the two a teacher reads, once the course is set to start
    /// with nothing: the code's own situation decides, not the toggle they
    /// happened to use to get there.
    @ViewBuilder
    var noteForACourseStartingEmpty: some View {
        if ExampleContentCatalog.hasContent(forCode: courseCode) {
            noStartingContentNote
        } else {
            noExampleContentNote
        }
    }

    /// Offered above the form: someone who has never built a course learns
    /// far more from opening a finished one than from an empty form.
    var exampleCourseInvitation: some View {
        HStack(alignment: .top, spacing: 12) {
            VStack(alignment: .leading, spacing: 3) {
                Text("New to this?")
                    .font(.headline)
                Text("Add a complete example course — a real Grade 9 science course you can explore, change, and remove whenever you like.")
                    .font(.callout)
                    .foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
            Spacer(minLength: 12)
            Button("Add Example Course") {
                startExampleInstall()
            }
            .disabled(workspace.folderIsGettingReady)
            .help(workspace.folderReadinessReason ?? "")
            .accessibilityIdentifier("addExampleCourseButton")
        }
        .padding(12)
        .background(
            RoundedRectangle(cornerRadius: 8)
                .fill(Color(nsColor: .controlBackgroundColor))
        )
        .padding(.horizontal)
        .padding(.bottom, 10)
    }

    // MARK: - Body

    var body: some View {
        wizardContent
            .frame(width: 680, height: 620)
            .replaceReferenceCourseAlert($nameIsTaken) { (answer: ReferenceReplacer.Answer) in
                startCreation(answer: answer)
            }
            // Why the course in one group was not replaced is not true of
            // another group, or of another code.
            .onChange(of: referencePlace) {
                validationProblem = nil
            }
            // Resolves the anchor `CourseCodePickerView` published for the
            // code field into an actual rect via THIS outer
            // `GeometryReader`'s proxy, then draws the popup as a sibling
            // layer over the whole sheet — floating over the form rather
            // than living inside it. See the note on
            // `CourseCodeFieldAnchorKey` for why an anchor, not a
            // `GeometryReader`-computed `CGRect` preference straight from
            // the field: the field sits inside a `Form`'s `Section`,
            // which the anchor approach reads through reliably and the
            // plain preference approach (tried first, same day) did not.
            .onChange(of: courseCodeFieldIsFocused) { _, isFocused in
                if isFocused {
                    // Regaining focus always reopens the popup, even if
                    // Escape most recently closed it.
                    courseCodeSuggestionsManuallyDismissed = false
                }
            }
            // The structure editor must show what will actually be
            // created, in both directions — so the toggle adopts and
            // gives up, rather than only adopting.
            //
            // Attached HERE, to the whole sheet, rather than to the
            // Toggle itself: the Toggle lives inside an `else if let
            // skeleton` branch of the Starting Content section, and that
            // branch LEAVES the hierarchy the moment the typed code stops
            // having a skeleton — a handler that is not there cannot fire.
            // (Re-evaluating a body does not cost a handler: the terminology
            // switch's own `.onChange` sits inside a branch and works.
            // Disappearing is the case this avoids.)
            .onChange(of: startsFromSkeleton) { _, startsFromASkeletonNow in
                if startsFromASkeletonNow {
                    adoptSkeletonStructure()
                } else {
                    restoreGenericStructure()
                }
            }
            // Its sibling, and here for the same reason: turning the
            // example content OFF for a code that has some is what now
            // OFFERS the skeleton, so it has to move the structure editor
            // exactly as the skeleton toggle itself does. Without this the
            // toggle would read on, the lists would stay factory, and the
            // file would say `use_skeleton: true` beside folders the
            // skeleton's pages were not written for — the same "the wizard
            // lies about what it is about to make" bug the toggle's own
            // handler exists to prevent, in mirror image.
            //
            // The way back matters just as much: a teacher who declines the
            // example content, sees the subject's folders, and then changes
            // their mind must get today's file back, not a course taking
            // ready-made pages with a skeleton's folders written beside
            // them.
            .onChange(of: prepopulatesExampleContent) { _, takesExampleContentNow in
                if takesExampleContentNow {
                    restoreGenericStructure()
                } else {
                    adoptSkeletonStructure()
                }
            }
            .overlayPreferenceValue(CourseCodeFieldAnchorKey.self) { anchors in
                GeometryReader { proxy in
                    if courseCodeSuggestionsAreShown, let field = anchors.field {
                        CourseCodeSuggestionsOverlay(
                            fieldFrame: proxy[field],
                            // Below the sentence under the field (#832).
                            rowBottom: rowBottom(of: anchors, in: proxy),
                            province: province,
                            entries: courseCodeSuggestions,
                            onSelect: selectCourseCodeSuggestion,
                            highlightedID: highlightedCourseCodeEntry?.id
                        )
                        // A quick fade + a short drop from the field,
                        // rather than snapping into place — the same
                        // motion a native popup's own appear animation
                        // uses, just gentler than its default speed.
                        .transition(
                            .opacity.combined(with: .offset(y: -6))
                        )
                    }
                }
                // Two things drive this animation: the popup appearing or
                // disappearing, and its ROWS changing as typing narrows
                // the list — both should move gently rather than snap,
                // so both are folded into one comparable value rather
                // than the boolean alone.
                .animation(
                    .easeOut(duration: 0.12),
                    value: CourseCodeSuggestionsAnimationKey(
                        isShown: courseCodeSuggestionsAreShown,
                        rowIDs: courseCodeSuggestionIDs
                    )
                )
            }
            .interactiveDismissDisabled(creator.isCreating)
            // Escape puts a finished sheet away without the Close button.
            .onDisappear {
                showWhatWasMade()
            }
    }

    var wizardContent: some View {
        VStack(spacing: 0) {
            // The one sheet title shape (#457, the HIG sweep): `.headline`
            // in the 52-point band, where this was `.title2` bold.
            SheetTitle("New Course or Club")

            if hasStarted {
                TaskProgressView(
                    runner: creator.runner,
                    title: progressTitle,
                    canCancel: false,
                    taskForBuilderTrouble: creator.taskForBuilderTrouble
                )
                Spacer(minLength: 0)
            } else {
                exampleCourseInvitation
                wizardForm
            }

            Divider()

            HStack {
                DialogHelpButton(cameForReference ? .importForReference : .newCourse)

                // Cancel lives bottom-left, after Help, while there is something to
                // cancel; the affirmative action (Create Course / Done)
                // is always bottom-right, per macOS convention.
                if !hasStarted || creator.isCreating {
                    // Escape and Command-Period, the same way as every
                    // Cancel since #987, until Create Course is pressed —
                    // except while the course-code list is open, when the
                    // first Escape is the field's, to put the list away
                    // (`PickerEscape`): a key equivalent on the button would
                    // be offered the press first. While the course is being
                    // made Escape does nothing, as before #987 (Russell,
                    // 2026-11-18): the button still stops it when clicked,
                    // but a stray Escape must not end a course part way.
                    // Once it has finished, Escape closes the sheet again
                    // (`interactiveDismissDisabled` lifts).
                    Button("Cancel", role: .cancel) {
                        if creator.isCreating {
                            creator.cancel()
                        }
                        workspace.reloadCourses()
                        dismiss()
                    }
                    .keyboardShortcut(escapeIsCancelNow ? .cancelAction : nil)
                    .accessibilityIdentifier("wizardCloseButton")
                }

                Spacer()

                if let validationProblem {
                    (aBoxIsMarkedForIt ? RefusedEntry.sentence(validationProblem) : StatusColour.blocking.sentence(validationProblem))
                        .font(.callout)
                        .accessibilityIdentifier("createCourseProblem")
                }
                if let problem = creator.preparationProblem {
                    StatusColour.blocking.sentence(problem)
                        .font(.callout)
                }
                if let problem = creator.finishingProblem {
                    StatusColour.blocking.sentence(problem)
                        .font(.callout)
                        .accessibilityIdentifier("referenceCourseNotMade")
                }

                if !hasStarted {
                    Button(makesAReferenceCourse
                           ? ReferenceCreationWording.createButton
                           : WizardWording.panelWords(isClub: isClubCourse).createButton) {
                        startCreation()
                    }
                    // Greyed while the folder is getting ready (#476), with
                    // the reason; `NewCourseCreator` refuses as well, before
                    // it writes, for a wizard opened before the copy began.
                    // The default button once the form is complete (#987,
                    // D32, Russell's ruling Q7 on #975). Buttons ▸ Role:
                    // "Assign the primary role to the button people are most
                    // likely to choose"; "Primary. The button is the default
                    // button". Until #987 it wore the accent without Return,
                    // so it looked like the default and was not one. Not
                    // before the form is complete (`formIsComplete`): as the
                    // default from the start, a Return typed in the Course
                    // code field with no row highlighted created a club named
                    // by the code with its name empty (#457, the HIG sweep's
                    // review, measured 2026-10-08). The accent comes off
                    // while it is not the default or cannot be pressed.
                    // And not while the course-code list is shown (#987
                    // review): a default button's Return is offered to the
                    // window before the field's `onKeyPress`, so it would
                    // create the course where the teacher meant to choose
                    // the highlighted code (measured,
                    // `QuestionKeysTests.testReturnInTheCodeFieldChoosesTheSuggestion`).
                    .defaultButton(
                        isEnabled: !workspace.folderIsGettingReady,
                        isTheDefault: NewCourseWizardView.createCourseIsTheDefault(
                            formIsComplete: formIsComplete,
                            suggestionsAreShown: courseCodeSuggestionsAreShown
                        )
                    )
                    .help(workspace.folderReadinessReason ?? "")
                    .accessibilityIdentifier("createCourseButton")
                } else {
                    // Present throughout so the footer never reflows;
                    // enabled (and the default action) once work ends.
                    Button("Close") {
                        if !creator.madeSomething {
                            workspace.reloadCourses()
                        }
                        showWhatWasMade()
                        dismiss()
                    }
                    .defaultButton(isEnabled: !creator.isCreating)
                    .accessibilityIdentifier("wizardCloseActionButton")
                }
            }
            .padding(12)
        }
    }

    var wizardForm: some View {
        Form {
            Section {
                // Its own `Form` row, a sibling of the course-code row
                // below rather than bundled into the same one — a bare
                // `Picker` used as a row's whole content already gets
                // `Form`'s native side-by-side "label left, control
                // right" treatment (this looks unchanged from before),
                // and splitting it out is what lets `Form` give the
                // course-code row BELOW its own native styling too,
                // including the `Divider` between the two rows that
                // every other pair of rows in this dialog already has
                // (Russell, 2026-08-23: "There should also be a divider
                // between Province and Course Code, following the
                // example set by the rest of this dialog").
                Picker("Province", selection: $province) {
                    Text("Ontario").tag("ON")
                    Text("British Columbia").tag("BC")
                }
                .pickerStyle(.segmented)
                .accessibilityLabel(Text("Province"))
                .accessibilityIdentifier("wizardProvincePicker")

                VStack(alignment: .leading, spacing: 4) {
                    // An EXPLICIT `LabeledContent`, not `Form`'s own
                    // automatic labelling. `Form` only extracts a row
                    // label from a bare `TextField(title:, text:)` used
                    // as the row's content; `CourseCodePickerView` is a
                    // view of ours, so `Form` had nothing to extract and
                    // the code label stayed INSIDE the field as
                    // placeholder text, unlike every other row here
                    // (Russell, 2026-08-23, comparing it to Course
                    // name). Writing the label ourselves puts it in the
                    // same leading column as Course name's, and hands
                    // the field the trailing column at the same width.
                    LabeledContent(WizardWording.panelWords(isClub: isClubCourse).codeLabel) {
                        CourseCodePickerView(
                            courseCode: courseCodeBinding,
                            isFocused: $courseCodeFieldIsFocused,
                            onEscape: {
                                let listWasShown: Bool = courseCodeSuggestionsAreShown
                                courseCodeSuggestionsManuallyDismissed = true
                                highlightedCourseCode = nil
                                return listWasShown
                            },
                            // A TOGGLE, not an open: pressing a real
                            // combo box's arrow a second time puts the
                            // popup away again (Russell, 2026-08-23).
                            onRevealRequested: {
                                courseCodeSuggestionsManuallyDismissed = courseCodeSuggestionsAreShown
                                if courseCodeSuggestionsManuallyDismissed {
                                    highlightedCourseCode = nil
                                }
                            },
                            problem: courseCodeProblem,
                            onMoveHighlight: moveCourseCodeHighlight,
                            onCommitHighlight: commitCourseCodeHighlight
                        )
                    }
                    if let slip = courseCodeSlip {
                        HStack(alignment: .firstTextBaseline, spacing: 12) {
                            Text(slip.sentenceWithTheCodeInBold)
                                .font(.caption)
                                .fixedSize(horizontal: false, vertical: true)
                                .accessibilityIdentifier("courseCodeDidYouMean")
                            Spacer(minLength: 0)
                            Button(slip.buttonTitle) {
                                useTheCodeMeant(slip)
                            }
                            .accessibilityIdentifier("useTheCodeMeantButton")
                        }
                    }
                    if let problem = courseCodeProblem {
                        // Under the marked box (#1154) — a duplicate code is the usual reason a
                        // filled-in form still won't submit, so it must
                        // never be a mystery.
                        RefusedEntry.sentence(problem)
                            .font(.caption)
                            .fixedSize(horizontal: false, vertical: true)
                            .accessibilityIdentifier("courseCodeWarning")
                    } else {
                        ExampleCaption("Type a code, or type what the course is called — e.g. “chem” finds SCH3U. Or type a club name like CODING.")
                    }
                }
                // The field's row with its sentence, which the popup opens
                // below (#832): a transform, so the field's own anchor
                // inside it is kept.
                .transformAnchorPreference(key: CourseCodeFieldAnchorKey.self, value: .bounds) { anchors, row in
                    anchors.row = row
                }
                .padding(.bottom, 8)
                referenceChoiceRow
                // Nothing below here means anything until a course (or
                // club) has actually been identified — see
                // `hasChosenCourse`.
                Group {
                    VStack(alignment: .leading, spacing: 4) {
                        // The label is written out here rather than
                        // passed as the `TextField`'s own title, and
                        // that is what makes the typed text read
                        // LEADING. A title `Form` extracts for itself
                        // turns the row into a label/VALUE pair, and a
                        // value is trailing-aligned — Russell saw
                        // Timetable section numbers' "1" sitting
                        // against the field's right edge (2026-08-23),
                        // and `.multilineTextAlignment(.leading)` alone
                        // did NOT override it. Given an explicit
                        // `LabeledContent` the field is ordinary
                        // content again, and its text starts at the
                        // leading edge like any other text field's.
                        LabeledContent(WizardWording.panelWords(isClub: isClubCourse).nameLabel) {
                            // The real `.roundedBorder` bezel, like every
                            // field in Plantoir (#374) — since #456, when
                            // the course-code field beside it stopped
                            // drawing a 24pt imitation of AppKit's bezel
                            // and all four fields became the same height
                            // by construction.
                            TextField(
                                "",
                                text: $courseName,
                                prompt: Text(CourseConfiguration.courseNameWhenEmpty(courseCode: normalizedCourseCode))
                            )
                                .accessibilityLabel(Text(WizardWording.panelWords(isClub: isClubCourse).nameLabel))
                                .accessibilityIdentifier("wizardCourseNameField")
                                .borderedTextField()
                        }
                        ExampleCaption("e.g. Chemistry")
                    }

                    // For known Ontario course codes, offer the same short and
                    // formal names the command-line wizard suggests — the short
                    // one first, because it is the one the empty field shows.
                    if let knownNames = CourseNameCatalog.names(forCode: courseCode) {
                        VStack(alignment: .leading, spacing: 4) {
                            Text("Suggested names for \(courseCode.trimmingCharacters(in: .whitespaces).uppercased()):")
                                .font(.callout)
                                .foregroundStyle(.secondary)
                            HStack {
                                Button(knownNames.short) {
                                    courseName = knownNames.short
                                    lastSuggestedName = knownNames.short
                                }
                                .accessibilityIdentifier("suggestedShortNameButton")
                                Button(knownNames.formal) {
                                    courseName = knownNames.formal
                                    lastSuggestedName = knownNames.formal
                                }
                                .accessibilityIdentifier("suggestedFormalNameButton")
                            }
                            .font(.callout)
                        }
                    }
                    if hasAShortLabelBox {
                    // The same shape as Course Name and Timetable Section
                    // Numbers: an explicit `LabeledContent` so the label
                    // sits in the leading column and the typed text reads
                    // leading, plus the shared bezel so the box is the same
                    // height. It had neither — its label was still
                    // placeholder text inside the field and its value was
                    // pushed to the trailing edge, which is exactly the
                    // pre-`LabeledContent` look every other row was moved
                    // off (Russell, 2026-08-23, spotting the odd one out).
                    VStack(alignment: .leading, spacing: 4) {
                        LabeledContent("Short label") {
                            ClubShortLabelField(title: "", label: $customShortName)
                                .accessibilityLabel(Text("Short label"))
                                .accessibilityIdentifier("wizardCustomShortNameField")
                        }
                        ExampleCaption("Shown beside the emoji — 12 characters at most")
                    }
                    }
                    // Shown for EVERY code, not only a club-looking one:
                    // the rule only decides where it starts (#267).
                    VStack(alignment: .leading, spacing: 4) {
                        Toggle(WizardWording.clubToggleLabel, isOn: clubBinding)
                        .accessibilityIdentifier("clubToggle")
                        ExampleCaption(WizardWording.clubToggleCaption)
                    }
                    VStack(alignment: .leading, spacing: 4) {
                        // See the note beside Course Name's own
                        // `LabeledContent` for why the label is written
                        // out rather than passed as the field's title.
                        LabeledContent("Timetable section numbers") {
                            // See Course Name's own note.
                            TextField("", text: $sectionNumbersText)
                                .accessibilityLabel(Text("Timetable section numbers"))
                                .accessibilityIdentifier("wizardSectionNumbersField")
                                .borderedTextField()
                                .refusedEntry(sectionNumbersProblem)
                        }
                        if let problem = sectionNumbersProblem {
                            RefusedEntry.sentence(problem)
                                .font(.caption)
                                .accessibilityIdentifier("sectionNumbersWarning")
                        } else {
                            ExampleCaption("e.g. 1,3 — comma-separated")
                        }
                    }
                }
                .disabled(!hasChosenCourse)
            } header: {
                FormSectionHeader("Basics")
            }

            Section {
                if isClubCourse {
                    Text(WizardWording.clubStartingContentNote)
                        .font(.caption)
                        .foregroundStyle(.secondary)
                        .accessibilityIdentifier("clubStartingContentNote")
                } else {
                // Withheld for a course kept for reference (#572): the
                // ready-made pages are the whole of one.
                if ExampleContentCatalog.hasContent(forCode: courseCode) && !makesAReferenceCourse {
                    VStack(alignment: .leading, spacing: 4) {
                        Toggle("Pre-populate course with example content", isOn: $prepopulatesExampleContent)
                            // The visible title, said explicitly (#993, D18).
                            .accessibilityLabel(Text("Pre-populate course with example content"))
                            .accessibilityIdentifier("prepopulateToggle")
                        ExampleCaption("Working pages written for this course — keep, edit, or delete them as you build your own site. The example content also chooses the course's folders and files, so they fit the pages.")
                    }
                }
                // A SIBLING of the example-content block rather than its
                // `else`, which is the whole of issue #248: a code with
                // ready-made pages has a skeleton too, and the moment the
                // teacher turns the pages down the skeleton is what the
                // course should start from. `hasSkeleton` carries that
                // rule for all three surfaces — this toggle, the
                // structure editor's adoption, and `use_skeleton` in the
                // file — so the three cannot drift apart again.
                //
                // Four states reach this section, and each says one thing:
                // taking ready-made pages, the block above alone; not
                // taking them (or having none) with a family for the
                // prefix, the toggle here; the toggle off, one of the two
                // notes; and no code typed at all, where no family
                // resolves and `noExampleContentNote` is what a teacher
                // reads before they have chosen anything.
                if SkeletonCatalog.hasSkeleton(
                    forCode: courseCode, takingExampleContent: prepopulatesExampleContent, numbered: isClubCourse
                ), let skeleton = SkeletonCatalog.family(forCode: courseCode) {
                    VStack(alignment: .leading, spacing: 4) {
                        Toggle(
                            WizardWording.skeletonToggleLabel(
                                forFamilyNamed: skeleton.name, label: skeleton.label
                            ),
                            isOn: $startsFromSkeleton
                        )
                        .accessibilityIdentifier("skeletonToggle")
                        if ExampleContentCatalog.hasContent(forCode: courseCode) {
                            ExampleCaption(WizardWording.skeletonToggleCaptionWhenExampleContentIsDeclined)
                        } else {
                            ExampleCaption(WizardWording.skeletonToggleCaption)
                        }
                        // With the toggle off the teacher is in exactly
                        // the situation the no-content note describes, so
                        // it says so — in the words that are TRUE for
                        // this code, which is what
                        // `noteForACourseStartingEmpty` chooses between.
                        if !startsFromSkeleton {
                            noteForACourseStartingEmpty
                        }
                    }
                } else if !ExampleContentCatalog.hasContent(forCode: courseCode) {
                    noExampleContentNote
                }
                // BELOW the two toggles that govern them, so the
                // dependency reads top to bottom (GitHub issue #251).
                // They used to sit directly under the example-content
                // toggle, which was the only thing that could switch them
                // on; now a teacher who turns that off and keeps the
                // subject's skeleton gets the curriculum too, and three
                // live toggles above an off one — with a caption above
                // them still explaining the example content — read as
                // though the wrong thing had happened. Nothing moves for
                // a teacher taking the ready-made pages: the skeleton
                // block draws nothing for them, so these still follow the
                // example-content toggle directly.
                if ExampleContentCatalog.includesCurriculum(forCode: courseCode) {
                    VStack(alignment: .leading, spacing: 4) {
                        // Live whenever the pages can be offered at
                        // all — which, since GitHub issue #251, is
                        // also the teacher who declined the ready-made
                        // pages and kept the subject's skeleton. The
                        // expectations written for their code exist;
                        // greying the toggle out told them otherwise.
                        Toggle("Include \(ExampleContentCatalog.jurisdictionName(forCode: courseCode)) curriculum pages", isOn: $includesCurriculumPages)
                            .disabled(!curriculumPagesOffered)
                            .accessibilityIdentifier("curriculumToggle")
                        ExampleCaption("Every expectation as its own page, so lessons and tasks can link to exactly what they address")
                    }
                    VStack(alignment: .leading, spacing: 4) {
                        // The map reads the site's links to the
                        // curriculum pages, so it cannot exist without
                        // them — but keeping the pages and declining
                        // the map is a perfectly reasonable choice.
                        Toggle("Include the curriculum coverage map", isOn: $includesCurriculumCoverage)
                            .disabled(!curriculumPagesOffered || !includesCurriculumPages)
                            .accessibilityLabel(Text("Include the curriculum coverage map"))
                            .accessibilityIdentifier("curriculumCoverageToggle")
                        ExampleCaption("A page showing every expectation coloured by how many pages address it — red in September, greener as the year goes on. Linked from Key Links, and kept out of the sidebar.")
                    }
                    VStack(alignment: .leading, spacing: 4) {
                        // The sections sit on the coverage page, so they
                        // cannot exist without it.
                        Toggle("Explain the map on the page", isOn: $includesCoverageNotes)
                            .disabled(!curriculumPagesOffered
                                      || !includesCurriculumPages
                                      || !includesCurriculumCoverage)
                            .accessibilityIdentifier("coverageNotesToggle")
                        ExampleCaption("Two short sections at the foot of the map: what counts as addressing an expectation, and how to read it honestly — red in September is normal, red in May is not. Turn this off to show the map on its own.")
                    }
                }
                }
            } header: {
                FormSectionHeader("Starting Content")
            }
            .disabled(!hasChosenCourse)

            Section {
                EmojiChoiceField(label: "Header emoji", emoji: $emoji)
                ColourSchemePickerView(selectedSchemeID: $colourSchemeID)
                // The sample follows the fields live and shows the
                // landing title as the build will compute it — type
                // "Drama" above with the grade and marker switches on
                // and the header previews "Grade 9 Drama, Section 1".
                FontChoiceEditorView(
                    choice: $fontChoice,
                    sampleHeadline: normalizedCourseCode.isEmpty
                        ? ""
                        : CourseConfiguration.landingTitle(
                            courseName: NewCourseWizardView.nameToWrite(typed: courseName).isEmpty
                                ? CourseConfiguration.courseNameWhenEmpty(courseCode: normalizedCourseCode)
                                : courseName,
                            courseCode: normalizedCourseCode,
                            showsGrade: showsGradeInTitle,
                            showsSectionMarker: showsSectionMarker,
                            sectionNumber: parsedSectionNumbers.first ?? 1
                        )
                )
                VStack(alignment: .leading, spacing: 4) {
                    Toggle("Show section marker in the site title", isOn: $showsSectionMarker)
                        .accessibilityLabel(Text("Show section marker in the site title"))
                    ExampleCaption(WizardWording.panelWords(isClub: isClubCourse).sectionMarkerCaption)
                }
                VStack(alignment: .leading, spacing: 4) {
                    Toggle("Show the grade in the site title", isOn: gradeInTitleBinding)
                        .accessibilityLabel(Text("Show the grade in the site title"))
                    if let warning = CourseConfiguration.gradeInTitleWarning(
                        courseName: courseName,
                        courseCode: courseCode.trimmingCharacters(in: .whitespaces).uppercased(),
                        showsGrade: showsGradeInTitle
                    ) {
                        StatusColour.warning.sentence(warning)
                            .font(.caption)
                            .accessibilityIdentifier("wizardGradeInTitleWarning")
                    } else {
                        ExampleCaption(WizardWording.panelWords(isClub: isClubCourse).gradeCaption)
                    }
                }
            } header: {
                FormSectionHeader("Appearance", caption: "Applied to every section — fine-tune later in Settings")
            }
            .disabled(!hasChosenCourse)

            Section {
                Picker("Sidebar folders expand when clicking", selection: $expandOnFolderClick) {
                    Text("Chevron or folder name").tag(true)
                    Text("Chevron only (name opens the folder)").tag(false)
                }
                .accessibilityLabel(Text("Sidebar folders expand when clicking"))
                Toggle("Show page read-time estimates to students", isOn: $showReadingTime)
                    .accessibilityLabel(Text("Show page read-time estimates to students"))
            } header: {
                FormSectionHeader("Behaviour")
            }
            .disabled(!hasChosenCourse)

            // Asked of EVERY course, including a pre-populated one: the
            // ready-made pages are poured in this word rather than renamed
            // afterwards, which is why it cannot be moved into Settings later.
            Section {
                if isClubCourse {
                    // A club's words (#267): the page word is the same
                    // `unit_word` field, naming the whole of "Week 3".
                    LabeledContent(WizardWording.clubClassFolderLabel) {
                        TextField("", text: Binding(
                            get: {
                                return classFolderName
                            },
                            set: { newValue in
                                renameClassFolder(to: newValue)
                            }
                        ))
                        .borderedTextField()
                        .refusedEntry(NewCourseWizardView.clubClassFolderProblem(
                            classFolderName, perSectionFolders: perSectionFolders
                        ))
                        .accessibilityLabel(Text(WizardWording.clubClassFolderLabel))
                        .accessibilityIdentifier("clubClassFolderField")
                    }
                    if let problem = NewCourseWizardView.clubClassFolderProblem(
                        classFolderName, perSectionFolders: perSectionFolders
                    ) {
                        RefusedEntry.sentence(problem)
                            .font(.caption)
                            .accessibilityIdentifier("clubClassFolderProblem")
                    }
                    LabeledContent(WizardWording.clubFrontPageHeadingLabel) {
                        TextField("", text: $frontPageHeading)
                            .borderedTextField()
                            .accessibilityLabel(Text(WizardWording.clubFrontPageHeadingLabel))
                            .accessibilityIdentifier("clubFrontPageHeadingField")
                    }
                    LabeledContent(WizardWording.clubPageWordLabel) {
                        TextField("", text: $unitWord)
                            .borderedTextField()
                            .refusedEntry(ClassPageTerm.problem(with: unitWord))
                            .accessibilityLabel(Text(WizardWording.clubPageWordLabel))
                            .accessibilityIdentifier("unitWordField")
                    }
                    if let problem = ClassPageTerm.problem(with: unitWord) {
                        RefusedEntry.sentence(problem)
                            .font(.caption)
                            .accessibilityIdentifier("unitWordProblem")
                    } else {
                        ExampleCaption(WizardWording.clubPageWordCaption(word: ClassPageTerm.cleaned(unitWord)))
                    }
                    Picker(WizardWording.clubNounLabel, selection: $classNoun) {
                        Text("class").tag(ClassNoun.class)
                        Text("meeting").tag(ClassNoun.meeting)
                    }
                    .accessibilityIdentifier("clubNounPicker")
                } else {
                // An EMPTY title (#354): in a grouped form a titled field
                // draws its title beside it, so this row read "What do you
                // call a unit?  Unit [Unit]". The placeholder stays, through
                // `prompt:`; the club branch above has always been this shape.
                LabeledContent(UnitWordRenameWording.fieldLabel) {
                    TextField("", text: $unitWord, prompt: Text(ClassPageTerm.standard))
                        .borderedTextField()
                        .refusedEntry(ClassPageTerm.problem(with: unitWord))
                        .accessibilityLabel(Text(UnitWordRenameWording.fieldLabel))
                        .accessibilityIdentifier("unitWordField")
                }
                if let problem = ClassPageTerm.problem(with: unitWord) {
                    RefusedEntry.sentence(problem)
                        .font(.caption)
                        .accessibilityIdentifier("unitWordProblem")
                } else {
                    ExampleCaption("Class pages will be named “\(ClassPageTerm.cleaned(unitWord)) 1, Day 1”. Some teachers say Module or Thread.")
                }
                }
            } header: {
                // A club's rows are the meeting words, so the header says so
                // (#368) — and it follows the tick box, not the noun picker
                // below it, which would change it under the teacher's hand.
                FormSectionHeader(
                    WizardWording.panelWords(isClub: isClubCourse).namingHeading,
                    caption: WizardWording.panelWords(isClub: isClubCourse).namingCaption
                )
            }
            .disabled(!hasChosenCourse)

            // Withheld, not greyed, for a course kept for reference (#572):
            // it is never deployed, and its destination is emptied as it is
            // made (`referenceCourses.interface.withheldNotRefused`).
            if !makesAReferenceCourse {
            Section {
                PublishingChoiceView(
                    deployTarget: $deployTarget,
                    deployFolderPath: $deployFolderPath,
                    additionalDeployTargets: $additionalDeployTargets,
                    showsTheAccountRow: false
                )
            } header: {
                FormSectionHeader("Deploying", caption: PublishingDestinations.wizardCaption)
            }
            .disabled(!hasChosenCourse)
            }

            Section {
                if structureComesFromExampleContent {
                    Text(WizardWording.structureFromExampleNote)
                        .font(.caption)
                        .foregroundStyle(.secondary)
                        .accessibilityIdentifier("structureFromExampleNote")
                } else {
                    // The label is Russell's (ruling 105); it stands alone.
                    Toggle(WizardWording.terminologySwitchLabel, isOn: $usesLCSTerminology)
                        .accessibilityIdentifier("lcsTerminologyToggle")
                    .onChange(of: usesLCSTerminology) { wasLCS, isLCS in
                        sharedFolders = WizardDefaults.switchingFactoryItems(
                            in: sharedFolders,
                            toFactory: isLCS ? WizardDefaults.lcsSharedFolders : WizardDefaults.sharedFolders,
                            fromFactory: wasLCS ? WizardDefaults.lcsSharedFolders : WizardDefaults.sharedFolders
                        )
                        sharedFiles = WizardDefaults.switchingFactoryItems(
                            in: sharedFiles,
                            toFactory: isLCS ? WizardDefaults.lcsSharedFiles : WizardDefaults.sharedFiles,
                            fromFactory: wasLCS ? WizardDefaults.lcsSharedFiles : WizardDefaults.sharedFiles
                        )
                        // A club has no curriculum folder, whichever
                        // terminology's factory list just came back (#267).
                        if isClubCourse {
                            var kept: [String] = []
                            for folder in sharedFolders where !ClubFill.curriculumFolders.contains(folder) {
                                kept.append(folder)
                            }
                            sharedFolders = kept
                        }
                    }

                    // The lists are long, so they stay collapsed until needed.
                    DisclosureGroup("Folders and files") {
                        StringListEditorView(
                            title: "Shared folders",
                            removalTrail: removalTrail(for: .sharedFolders),
                            items: $sharedFolders,
                            onRemove: { _ in reconcileGradedFolders() },
                            protection: wizardSharedFolderProtection
                        )
                        if !offeredCurriculumFolders.isEmpty {
                            VStack(alignment: .leading, spacing: 4) {
                                MembershipToggleListView(
                                    title: CurriculumFoldersOffer.label,
                                    removalTrail: removalTrail(for: .curriculumFolders),
                                    allItems: offeredCurriculumFolders,
                                    members: curriculumFolderTicksBinding,
                                    protection: curriculumFolderTickProtection
                                )
                                ExampleCaption(CurriculumFoldersOffer.caption)
                            }
                        }
                        StringListEditorView(
                            title: "Shared files",
                            removalTrail: removalTrail(for: .sharedFiles),
                            hidesMarkdownExtension: true,
                            items: $sharedFiles
                        )
                        StringListEditorView(
                            title: "Per-section folders",
                            removalTrail: removalTrail(for: .perSectionFolders),
                            items: $perSectionFolders,
                            onRemove: { _ in reconcileGradedFolders() },
                            protection: wizardPerSectionFolderProtection
                        )
                        StringListEditorView(
                            title: "Per-section files",
                            removalTrail: removalTrail(for: .perSectionFiles),
                            hidesMarkdownExtension: true,
                            items: $perSectionFiles,
                            protection: wizardPerSectionFileProtection
                        )
                    }
                    .accessibilityIdentifier("structureDisclosure")

                    VStack(alignment: .leading, spacing: 6) {
                        MembershipToggleListView(
                            title: GradedFolderWording.listTitle,
                            removalTrail: removalTrail(for: .marks),
                            allItems: gradedFolderChoices,
                            members: gradedFoldersBinding,
                            protection: wizardGradedFolderProtection
                        )
                        Text(GradedFolderWording.captionFor(isClub: isClubCourse))
                            .font(.callout)
                            .foregroundStyle(.secondary)
                    }
                    .padding(.top, 4)
                }
            } header: {
                if structureComesFromExampleContent {
                    FormSectionHeader("Structure", caption: "Chosen by the example content")
                } else {
                    FormSectionHeader("Structure", caption: WizardWording.panelWords(isClub: isClubCourse).structureCaption)
                }
            }
            .disabled(!hasChosenCourse)

            Section {
                FooterEditorView(footerHTML: $footerHTML)
            } header: {
                FormSectionHeader("Footer")
            }
            .disabled(!hasChosenCourse)

            // Settings a teacher rarely needs to touch, tucked behind a
            // disclosure triangle at the very end rather than competing
            // with the ones almost everyone sets.
            Section {
                DisclosureGroup("Advanced") {
                    Picker(CourseSettingsWording.localeLabel, selection: $locale) {
                        ForEach(LocaleCatalog.codes, id: \.self) { code in
                            Text(LocaleCatalog.displayName(forCode: code)).tag(code)
                        }
                    }
                    .padding(.top, 4)
                }
                .accessibilityIdentifier("advancedDisclosure")
            }
            .disabled(!hasChosenCourse)
        }
        .formStyle(.grouped)
    }

    // MARK: - Functions

    /// The bottom of the code's row as `proxy` sees it, or nil before the
    /// row has published its anchor.
    func rowBottom(of anchors: CourseCodeAnchors, in proxy: GeometryProxy) -> CGFloat? {
        guard let row = anchors.row else {
            return nil
        }
        return proxy[row].maxY
    }

    /// The one place the code changes, typed or picked from the popup, and
    /// everything that follows from it. Never an `.onChange(of: courseCode)`:
    /// SwiftUI drops that action when the text changes twice in one drawing
    /// ("tried to update multiple times per frame"), and "chem" then left the
    /// club box and the folder lists where "ch" had them (#1146).
    func changeCourseCode(to newCode: String) {
        if newCode == courseCode {
            return
        }
        let wasAClub: Bool = isClubCourse
        if makesAReferenceCourse {
            // Why the course of the last code was not replaced.
            validationProblem = nil
        }
        courseCode = newCode
        // Typing invalidates an Escape-driven dismissal — a teacher who
        // closed the popup and kept typing should see it reopen against what
        // they're typing now.
        courseCodeSuggestionsManuallyDismissed = false
        // …and starts the walk over. Keeping a highlight across a re-filter
        // would leave it pointing at a row that has moved or gone, so Return
        // would take something the teacher never looked at.
        highlightedCourseCode = nil
        takeOutASuggestedName()
        if isClubCourse != wasAClub {
            clubBoxChanged()
        } else {
            adoptSkeletonStructure()
        }
    }

    /// The club box went on or off, by the code or by the teacher: the words
    /// and folders follow it (`applyClubChoice`), and a club, which takes no
    /// ready-made pages, is never kept for reference (#572).
    func clubBoxChanged() {
        applyClubChoice(isClubCourse)
        if isClubCourse {
            keepsForReference = false
        }
    }

    /// A row picked from `CourseCodeSuggestionsOverlay` — sets the code
    /// exactly like finishing typing one by hand, then drops focus so
    /// the popup closes.
    func selectCourseCodeSuggestion(_ entry: CourseCatalogEntry) {
        changeCourseCode(to: entry.code)
        courseCodeFieldIsFocused = false
        highlightedCourseCode = nil
    }

    /// "Use ICS2O" pressed: the code goes in the box as one picked from the
    /// popup does.
    func useTheCodeMeant(_ slip: CourseCodeSlip) {
        changeCourseCode(to: slip.code)
        courseCodeFieldIsFocused = false
        highlightedCourseCode = nil
    }

    /// Up or down pressed in the field: walks the popup's rows the way a
    /// real `NSComboBox` does. Returns whether the key was used, so the
    /// arrows keep moving the insertion point whenever there is no list
    /// to walk.
    ///
    /// Pressing down with the popup CLOSED opens it and takes the first
    /// row, which is what a combo box does and what makes the keyboard a
    /// complete path — otherwise a teacher who dismissed the list with
    /// Escape would have to reach for the mouse to get it back.
    func moveCourseCodeHighlight(by step: Int) -> Bool {
        let entries: [CourseCatalogEntry] = courseCodeSuggestions
        if entries.isEmpty {
            return false
        }
        if !courseCodeSuggestionsAreShown {
            if step < 0 {
                return false
            }
            courseCodeSuggestionsManuallyDismissed = false
            highlightedCourseCode = entries[0].code
            return true
        }

        var currentIndex: Int = -1
        for index in entries.indices where entries[index].code == highlightedCourseCode {
            currentIndex = index
        }
        // Deliberately CLAMPED rather than wrapping. A wrap turns one
        // key too many into a jump from the bottom of a 40-row list back
        // to the top, which reads as the list having jumped somewhere
        // else entirely; a native popup stops at the ends.
        var nextIndex: Int = currentIndex + step
        if nextIndex < 0 {
            nextIndex = 0
        }
        if nextIndex > entries.count - 1 {
            nextIndex = entries.count - 1
        }
        highlightedCourseCode = entries[nextIndex].code
        return true
    }

    /// Return pressed in the field: takes the highlighted row if the
    /// teacher has walked to one. Returns false otherwise, so Return
    /// goes on to the sheet, whose Create Course takes it only once the
    /// form is complete and the list is away (#987,
    /// `createCourseIsTheDefault`; #457, the HIG sweep's review: as the
    /// default from the start, Create Course was pressed with the form
    /// unread).
    func commitCourseCodeHighlight() -> Bool {
        guard courseCodeSuggestionsAreShown, let entry = highlightedCourseCodeEntry else {
            return false
        }
        selectCourseCodeSuggestion(entry)
        return true
    }

    /// When a course code with no example content is entered, offer the
    /// folders its SUBJECT wants rather than the school-neutral factory
    /// list — a music course opens with Repertoire and Warm-Ups, a
    /// chemistry course with Investigations and Safety in the Lab. The
    /// lists stay editable; a list the teacher has already changed is left
    /// alone (see `SkeletonCatalog.structureToAdopt`).
    ///
    /// Does nothing while the toggle is OFF, which is not a detail: this
    /// runs on every change to the course code, so without the guard a
    /// teacher who declined the skeleton and then corrected a typo in the
    /// code would silently be given the skeleton's folders back.
    func adoptSkeletonStructure() {
        guard startsFromSkeleton && !isClubCourse else {
            return
        }
        guard let skeleton = SkeletonCatalog.structureToAdopt(
            forCode: courseCode,
            takingExampleContent: prepopulatesExampleContent,
            numbered: isClubCourse,
            currentSharedFolders: sharedFolders
        ) else {
            return
        }
        let adopted: WizardStructure.Lists = WizardStructure.adopting(skeleton)
        putIntoEditor(adopted)
        // Recorded so that turning the toggle off can tell a list the teacher
        // has edited since from one they never touched.
        adoptedStructure = adopted
    }

    /// The toggle went off: the skeleton's folders leave the editor and the
    /// generic defaults come back, list by list against what the adoption put
    /// there. The rule — and what it deliberately costs — is in
    /// `WizardStructure.restoringDefaults(in:adopted:usesLCSTerminology:)`.
    func restoreGenericStructure() {
        let restored: WizardStructure.Lists = WizardStructure.restoringDefaults(
            in: currentStructure,
            adopted: adoptedStructure,
            usesLCSTerminology: usesLCSTerminology
        )
        putIntoEditor(restored)
        adoptedStructure = nil
    }

    /// "This is a club" went on or off (#267). A skeleton's folders are
    /// given up first — a club takes none, and a code like CODING has
    /// already adopted the general one by the time the box ticks itself —
    /// then `ClubFill` moves the words and folders the teacher has not
    /// edited. Turning it off offers the subject's skeleton again.
    func applyClubChoice(_ isAClub: Bool) {
        if isAClub && adoptedStructure != nil {
            restoreGenericStructure()
        }
        let filled: ClubFillFields = ClubFill.applying(
            isClub: isAClub,
            to: ClubFillFields(
                sharedFolders: sharedFolders, perSectionFolders: perSectionFolders,
                classFolder: classFolderName, unitWord: unitWord,
                frontPageHeading: frontPageHeading, noun: classNoun
            ),
            usesLCSTerminology: usesLCSTerminology
        )
        sharedFolders = filled.sharedFolders
        perSectionFolders = filled.perSectionFolders
        classFolderName = filled.classFolder
        unitWord = filled.unitWord
        frontPageHeading = filled.frontPageHeading
        classNoun = filled.noun
        reconcileGradedFolders()
        if !isAClub {
            adoptSkeletonStructure()
        }
    }

    /// The class-pages folder renamed in the club's own row: the entry in
    /// the per-section list follows it, in its place.
    func renameClassFolder(to newName: String) {
        var folders: [String] = []
        var renamed: Bool = false
        for folder in perSectionFolders {
            if folder == classFolderName && !renamed {
                folders.append(newName)
                renamed = true
            } else {
                folders.append(folder)
            }
        }
        perSectionFolders = folders
        classFolderName = newName
    }

    /// Puts a set of lists into the structure editor.
    func putIntoEditor(_ lists: WizardStructure.Lists) {
        sharedFolders = lists.sharedFolders
        sharedFiles = lists.sharedFiles
        perSectionFolders = lists.perSectionFolders
        perSectionFiles = lists.perSectionFiles
        gradedFolders = lists.gradedFolders
    }

    /// The marks pool narrowed to the folders this course will actually have.
    /// The rule itself is `GradedFolderRule.reconciled(_:toFolders:)` — the
    /// command line's rule, pinned by `gradedFolders.reconcilingAChosenPool`
    /// (#152); this stays as the name the call sites and their tests already
    /// use.
    /// The course's name as the window writes it: cleaned before it is
    /// trimmed (#780), so a pasted name that ends in a line break loses it.
    /// A name left blank is no name: the course is then called what its code
    /// gives (`contracts/course-management.json` →
    /// `defaultCourseName.whenEmptied`).
    static func nameToWrite(typed: String) -> String {
        return CourseName.cleaned(typed).trimmingCharacters(in: .whitespaces)
    }

    /// Whether the course has something to be called without the teacher
    /// typing more: a name, or a code whose title is known. A club's code is
    /// in no list, so Return never makes a club with no name (#457's review).
    static func nameIsSettled(typed: String, courseCode: String) -> Bool {
        if !nameToWrite(typed: typed).isEmpty {
            return true
        }
        return CourseNameCatalog.defaultName(forCode: courseCode) != nil
    }

    /// A club's short label as the window writes it: cleaned before it is
    /// trimmed (#822), and empty for a course that is not a club.
    static func shortLabelToWrite(typed: String, isClub: Bool) -> String {
        if !isClub {
            return ""
        }
        return OneLineText.cleaned(typed).trimmingCharacters(in: .whitespaces)
    }

    /// A section's label as the window writes it, cleaned (#822).
    static func sectionLabelToWrite(chosen: String) -> String {
        return OneLineText.cleaned(chosen)
    }

    static func reconciledGradedFolders(from gradedFolders: [String], validChoices: [String]) -> [String] {
        return GradedFolderRule.reconciled(gradedFolders, toFolders: validChoices)
    }

    func reconcileGradedFolders() {
        gradedFolders = NewCourseWizardView.reconciledGradedFolders(
            from: gradedFolders, validChoices: gradedFolderChoices
        )
    }

    func wizardSharedFolderProtection(for folder: String) -> ItemProtection {
        // One rule with Course Settings (#128): `CurriculumFolderProtection`,
        // then the marks floor for a folder it does not block.
        let curriculum: ItemProtection? = CurriculumFolderProtection.decide(
            folder: folder,
            resolved: wizardResolvedCurriculumFolders,
            coverageOn: effectiveCurriculumCoverageEnabled,
            pagesOn: effectiveCurriculumPagesEnabled,
            declaredPayloadFolder: wizardDeclaredPayloadFolder,
            surface: .wizard,
            jurisdiction: ExampleContentCatalog.jurisdictionName(forCode: courseCode)
        )
        if let curriculum, curriculum != .ordinary {
            return curriculum
        }
        if gradedFolders.contains(folder) {
            if effectiveCurriculumCoverageEnabled && gradedFolders.count <= 1 {
                return .blocked(reason: SpecialNames.lastGradedFolderBlockedWizard)
            }
        }
        return .ordinary
    }

    func wizardPerSectionFolderProtection(for folder: String) -> ItemProtection {
        let noun: ClassNoun = isClubCourse ? classNoun : .class
        if perSectionFolders.count <= 1 {
            return .blocked(reason: SpecialNames.lastPerSectionFolderBlocked(noun: noun))
        }
        if gradedFolders.contains(folder) && effectiveCurriculumCoverageEnabled && gradedFolders.count <= 1 {
            return .blocked(reason: SpecialNames.lastGradedFolderBlockedWizard)
        }
        // "All Classes" is never removable (Russell, 2026-08-24); see
        // CourseSettingsView.perSectionFolderProtection.
        // The wizard has no recorded class folder to consult: the course does
        // not exist yet, and the name it will record is the one this rule is
        // about to pick. The literal is the right test here.
        if ClassFolder.isTheAllClassesFolder(folder) {
            return .blocked(reason: SpecialNames.classFolderBlocked(folder: folder, noun: noun))
        }
        // A club's class folder is protected by the name it was given
        // (#267): the literal alone left "All Meetings" deletable.
        if isClubCourse && folder == classFolderName {
            return .blocked(reason: SpecialNames.classFolderBlocked(folder: folder, noun: noun))
        }
        return .ordinary
    }

    func wizardPerSectionFileProtection(for file: String) -> ItemProtection {
        let normalized: String = file.lowercased()
        if normalized == "index.md" || normalized == "index" {
            return .blocked(reason: SpecialNames.sectionIndexFileBlocked)
        }
        return .ordinary
    }

    func wizardGradedFolderProtection(for folder: String) -> ItemProtection {
        guard effectiveCurriculumCoverageEnabled else {
            return .ordinary
        }
        if gradedFolders.contains(folder) && gradedFolders.count <= 1 {
            return .blocked(reason: SpecialNames.lastGradedFolderBlockedWizard)
        }
        return .ordinary
    }

    /// A name one of the two suggested-name buttons filled in belongs to the
    /// code it was suggested for: a new code takes it out again. A teacher's
    /// own typing is never touched.
    func takeOutASuggestedName() {
        if !lastSuggestedName.isEmpty && courseName == lastSuggestedName {
            courseName = ""
        }
        lastSuggestedName = ""
    }

    /// Takes the teacher to what was just made, rather than back to an empty
    /// window (#1165, ruling 211.13): once, however the finished sheet is put
    /// away.
    func showWhatWasMade() {
        guard let madeCode = creator.takeWhatWasMade() else {
            return
        }
        // French chosen here is the use of that tip's feature (#1194).
        if SubjectTips.isFrench(locale) {
            TipsModel.shared.noteUse(ofTheFeatureOf: .showDatesInFrench)
        }
        workspace.showNewCourse(code: madeCode)
    }

    /// Adds the example course. Nothing else on this form is needed for it.
    func startExampleInstall() {
        validationProblem = nil
        aBoxIsMarkedForIt = false
        guard let workspaceURL = workspace.workspaceURL else {
            validationProblem = "Choose a working folder first."
            return
        }
        progressTitle = "Adding the example course"
        hasStarted = true
        creator.installExampleCourse(workspaceURL: workspaceURL)
    }

    /// What a blocked removal in one of this wizard's lists leaves on the
    /// trail: the course being made, by the code typed so far (#171).
    func removalTrail(for list: RemovalTrail.List) -> RemovalTrail {
        return RemovalTrail.inNewCourse(typedCode: courseCode, list: list)
    }

    /// - Parameter answer: what the teacher answered when a reference course
    ///   of this code had a name that is taken (#1002), for THIS press only;
    ///   Create itself passes nothing, and asks when it has to.
    func startCreation(answer: ReferenceReplacer.Answer? = nil) {
        validationProblem = nil
        aBoxIsMarkedForIt = false

        let code: String = courseCode.trimmingCharacters(in: .whitespaces).uppercased()
        if code.isEmpty {
            validationProblem = "Enter a course code."
            return
        }
        // The same check the live warning under the field uses.
        if let problem = courseCodeProblem {
            validationProblem = problem
            aBoxIsMarkedForIt = true
            return
        }
        if let problem = NewCourseWizardView.sectionNumbersProblem(sectionNumbersText) {
            validationProblem = problem
            aBoxIsMarkedForIt = true
            return
        }
        // The same check the caption under the field shows. Refused here as
        // well because the pages would otherwise be written with names nothing
        // can read back — built, and then recognised by nothing.
        if let problem = ClassPageTerm.problem(with: unitWord) {
            validationProblem = problem
            aBoxIsMarkedForIt = true
            return
        }
        // The club's class-pages folder is typed into a field of its own
        // rather than added through the list, so it gets the list's checks
        // here (#267 review): empty, a "/", or another folder's name would
        // otherwise go straight into `per_section_folders` and `class_folder`.
        if isClubCourse, let problem = NewCourseWizardView.clubClassFolderProblem(
            classFolderName, perSectionFolders: perSectionFolders
        ) {
            validationProblem = problem
            aBoxIsMarkedForIt = true
            return
        }
        guard let workspaceURL = workspace.workspaceURL else {
            validationProblem = "No working folder is selected."
            return
        }
        // A course kept for reference is never deployed and is not asked
        // where to (#572), so none of the Deploying checks apply to it.
        if makesAReferenceCourse {
            let world: ReferenceReplacer.World = ReferenceReplacer.World(
                obsidianOpening: workspace.obsidianOpening
            )
            let coursesDirectoryURL: URL = workspaceURL.appendingPathComponent("courses")
            let taken: ReferenceCourseRule.TakenName? = takenName(in: coursesDirectoryURL)
            if let taken, answer == nil {
                askAboutTheTakenName(taken, in: coursesDirectoryURL)
                return
            }
            if case .replace(let folderName, let folderNumber) = answer,
               let refusal = ReferenceReplacer.refusal(
                   toReplace: folderName,
                   course: code,
                   folderNumber: folderNumber,
                   inTheWayNow: taken,
                   coursesDirectoryURL: coursesDirectoryURL,
                   world: world
               ) {
                // Before the course is made, so a teacher is not kept waiting
                // for one that would then be refused.
                validationProblem = refusal
                return
            }
            let referenceName: String = NewCourseWizardView.nameToWrite(typed: courseName)
            progressTitle = ReferenceCreationWording.creatingTitle
            hasStarted = true
            creator.createReferenceCourse(
                configuration: buildConfigurationDictionary(code: code, name: referenceName),
                schoolYear: referenceSchoolYear,
                workspaceURL: workspaceURL,
                existingFolderNames: ReferenceShelfStore.folderNamesOnDisk(inCoursesDirectory: coursesDirectoryURL),
                shelved: ReferenceShelfStore.shelvedOnDisk(inCoursesDirectory: coursesDirectoryURL, on: today),
                answer: answer,
                replaceWorld: world,
                madeGroupID: chosenReferenceGroup?.id
            )
            return
        }
        if deployTarget == "local_folder" {
            if let problem = CourseConfiguration.deployFolderProblem(forPath: deployFolderPath) {
                validationProblem = problem
                return
            }
        }
        // Nothing about an account or a token refuses Create (#1129): Deploy
        // is greyed until they are in Settings, and says so itself.
        // Every ADDITIONAL destination gets the same check its primary
        // counterpart would — a redundancy target with no valid folder or
        // credential would just fail silently the first time a deploy
        // actually reaches it, which is exactly the surprise redundancy
        // is supposed to prevent.
        for target in additionalDeployTargets {
            if target.type == "local_folder" {
                if let problem = CourseConfiguration.deployFolderProblem(forPath: target.path) {
                    validationProblem = problem
                    return
                }
            }
        }

        let name: String = NewCourseWizardView.nameToWrite(typed: courseName)

        // What is being made, said while it is made (#368).
        progressTitle = WizardWording.panelWords(isClub: isClubCourse).creatingTitle
        hasStarted = true
        creator.createCourse(
            configuration: buildConfigurationDictionary(code: code, name: name),
            workspaceURL: workspaceURL
        )
    }

    /// Assembles the same JSON shape the setup wizard saves, which the
    /// wizard then re-reads as its defaults when the app runs it.
    func buildConfigurationDictionary(code: String, name: String) -> [String: Any] {
        let sectionNumbers: [Int] = parsedSectionNumbers

        var emojiMap: [String: String] = [:]
        var markerMap: [String: Bool] = [:]
        var gradeMap: [String: Bool] = [:]
        var schemeMap: [String: String] = [:]
        var fontsSectionsMap: [String: Any] = [:]
        for sectionNumber in sectionNumbers {
            let key: String = "section\(sectionNumber)"
            emojiMap[key] = NewCourseWizardView.sectionLabelToWrite(chosen: emoji)
            markerMap[key] = showsSectionMarker
            gradeMap[key] = showsGradeInTitle
            schemeMap[key] = colourSchemeID
            fontsSectionsMap[key] = fontChoice.dictionaryRepresentation
        }

        // The structure written to disk is the one the skeleton chose for
        // the code being written, even for a panel opened with a code in it,
        // where nothing has changed the code yet (tests do that) — a config that
        // disagreed with the pages about to be installed would leave empty
        // folders beside them.
        var chosenSharedFolders: [String] = sharedFolders
        var chosenSharedFiles: [String] = sharedFiles
        var chosenPerSectionFolders: [String] = perSectionFolders
        var chosenPerSectionFiles: [String] = perSectionFiles
        var chosenGradedFolders: [String] = gradedFolders
        var skeleton: SkeletonCatalog.Family? = nil
        if startsFromSkeleton && SkeletonCatalog.hasSkeleton(
            forCode: code, takingExampleContent: prepopulatesExampleContent, numbered: isClubCourse
        ) {
            skeleton = SkeletonCatalog.family(forCode: code)
            if let adopted = SkeletonCatalog.structureToAdopt(
                forCode: code,
                takingExampleContent: prepopulatesExampleContent,
                numbered: isClubCourse,
                currentSharedFolders: sharedFolders
            ) {
                let lateAdoption: WizardStructure.Lists = WizardStructure.adopting(adopted)
                chosenSharedFolders = lateAdoption.sharedFolders
                chosenSharedFiles = lateAdoption.sharedFiles
                chosenPerSectionFolders = lateAdoption.perSectionFolders
                chosenPerSectionFiles = lateAdoption.perSectionFiles
                // The marks pool comes with them. Leaving it behind wrote the
                // wizard's default ["Tasks"] beside the mathematics
                // skeleton's folders, whose assessed work is in Thinking
                // Tasks — the same silent loss row 359 exists about. Windows
                // sets all five here too (NewCourseDialog.BuildConfiguration).
                chosenGradedFolders = lateAdoption.gradedFolders
            }
        }

        var hiddenItems: [String] = []
        var expandableItems: [String] = []
        if let skeleton {
            // The skeleton decides its own sidebar, whatever the teacher
            // has since done to the folder list.
            let plan = SkeletonCatalog.sidebar(
                for: skeleton,
                sharedFolders: chosenSharedFolders,
                sharedFiles: chosenSharedFiles,
                perSectionFolders: chosenPerSectionFolders,
                perSectionFiles: chosenPerSectionFiles
            )
            hiddenItems = plan.hidden
            expandableItems = plan.expandable
        } else {
            for item in WizardDefaults.hiddenItems {
                let isKnown: Bool = chosenSharedFolders.contains(item)
                    || chosenSharedFiles.contains(item)
                    || chosenPerSectionFolders.contains(item)
                    || chosenPerSectionFiles.contains(item)
                    || item.lowercased() == "media"
                if isKnown {
                    hiddenItems.append(item)
                }
            }
            for item in WizardDefaults.expandableItems {
                if chosenSharedFolders.contains(item) || chosenPerSectionFolders.contains(item) {
                    expandableItems.append(item)
                }
            }
        }

        // The rule the three curriculum keys are written from, asked once.
        // It reads the code this configuration is FOR rather than the
        // field's current contents, the same way every other key here does.
        let pagesOffered: Bool = CourseConfiguration.curriculumPagesOffered(
            codeHasExampleContent: ExampleContentCatalog.hasContent(forCode: code) && !isClubCourse,
            payloadIncludesCurriculum: ExampleContentCatalog.includesCurriculum(forCode: code),
            prepopulatesExampleContent: takesExampleContent,
            skeletonIsOffered: SkeletonCatalog.hasSkeleton(
                forCode: code, takingExampleContent: takesExampleContent, numbered: isClubCourse
            ),
            startsFromSkeleton: startsFromSkeleton
        )
        let coverageEnabled: Bool = CourseConfiguration.curriculumCoverageEnabled(
            curriculumPagesOffered: pagesOffered,
            includesCurriculumPages: includesCurriculumPages,
            includesCurriculumCoverage: includesCurriculumCoverage
        )

        var config: [String: Any] = [
            "course_code": code,
            "course_name": CourseName.cleaned(name),
            "custom_short_name": NewCourseWizardView.shortLabelToWrite(typed: customShortName, isClub: hasAShortLabelBox),
            "locale": locale,
            "emojis": ["sections": emojiMap],
            "num_sections": sectionNumbers.count,
            "section_numbers": sectionNumbers,
            "shared_folders": chosenSharedFolders,
            "shared_files": chosenSharedFiles,
            "per_section_folders": chosenPerSectionFolders,
            "per_section_files": chosenPerSectionFiles,
            "hidden": hiddenItems,
            "expandable": expandableItems,
            "expandOnFolderClick": expandOnFolderClick,
            "footer_html": footerHTML,
            "show_reading_time": showReadingTime,
            "show_grade_in_title": ["sections": gradeMap],
            // What this course calls a unit. Written even when it is the
            // default, so the file says out loud what the pages will be
            // called; an ABSENT key still means "Unit" for every course made
            // before the choice existed.
            "unit_word": ClassPageTerm.cleaned(unitWord),
            // Which per-section folder holds class pages, RECORDED rather than
            // left to be guessed from the word "class". Written at creation so
            // a teacher whose vocabulary is "Thread 2, Day 3" can call it
            // "All Days" without the next-class button and the curriculum map
            // quietly looking somewhere else.
            //
            // A club's (#267) is the name the teacher chose in the club's
            // own row: "All Meetings" has no "class" for the guess to find,
            // so the guess would fall back to whichever folder is FIRST.
            "class_folder": isClubCourse && chosenPerSectionFolders.contains(classFolderName)
                ? classFolderName
                : ClassFolder.name(inPerSectionFolders: chosenPerSectionFolders),
            // The real wizard reads these as its defaults, exactly like
            // every other answer here. False when no skeleton is offered
            // for the code — including a code whose ready-made pages the
            // teacher IS taking — so a stale true can never mean anything.
            "use_skeleton": SkeletonCatalog.hasSkeleton(
                forCode: code, takingExampleContent: prepopulatesExampleContent, numbered: isClubCourse
            ) && startsFromSkeleton,
            "prepopulate_example_content": ExampleContentCatalog.hasContent(forCode: code)
                && takesExampleContent,
            // Written exactly as they are for a payload course, because
            // the pages are the payload's either way: the teacher who
            // declined the ready-made lessons and kept the subject's
            // skeleton still gets the expectations written for their code
            // (GitHub issue #251). `setup_course.py` reads these three as
            // its answers, so false here means the launcher never runs its
            // new branch, whatever the interface showed.
            "include_curriculum_pages": pagesOffered && includesCurriculumPages,
            // Depends on the curriculum pages: without them the map has
            // nothing to colour, so it is forced off here as well as
            // disabled in the interface.
            "include_curriculum_coverage": coverageEnabled,
            "include_coverage_notes": CourseConfiguration.coverageNotesEnabled(
                curriculumCoverageEnabled: coverageEnabled,
                includesCoverageNotes: includesCoverageNotes
            ),
            "use_lcs_terminology": usesLCSTerminology,
            "deploy_target": deployTarget,
            "deploy_folder_path": deployTarget == "local_folder"
                ? deployFolderPath.trimmingCharacters(in: .whitespaces)
                : "",
            "fonts": [
                "default": fontChoice.dictionaryRepresentation,
                "sections": fontsSectionsMap,
            ],
            "show_section_marker": ["sections": markerMap],
            "color_schemes": schemeMap,
        ]

        // The curriculum folders the teacher ticked (#128), in the order the
        // ticks left them, the payload's own folder first. Written ONLY when
        // they touched the list: otherwise setup records the payload's folder
        // itself, and the file is the one every earlier path wrote.
        if let curriculumFolderTicks {
            var declared: [String] = []
            for name in curriculumFolderTicks where chosenSharedFolders.contains(name) {
                declared.append(name)
            }
            if let primary = declared.first {
                config["curriculum_folders"] = declared
                // The primary in the legacy key as well, for an older Plantoir
                // that reads only that one (the #128 review's ruling).
                config["curriculum_folder"] = primary
            }
        }

        // Omitted entirely rather than written as `[]` when nobody has
        // opted in — a course that never touches this feature writes the
        // exact same file the wizard has always written. See
        // `CourseConfiguration.additionalDeployTargets`, whose setter
        // does the identical thing on every later save.
        // Pruned against the primary one more time here, defensively —
        // the picker's own onChange keeps this consistent live on screen,
        // but the file written to disk must be correct even if some future
        // change to this view ever let the two disagree.
        let prunedAdditionalTargets: [CourseConfiguration.AdditionalDeployTarget] =
            CourseConfiguration.pruningAdditionalTargets(additionalDeployTargets, ofType: deployTarget)
        if !prunedAdditionalTargets.isEmpty {
            var encoded: [[String: Any]] = []
            for target in prunedAdditionalTargets {
                var entry: [String: Any] = ["type": target.type]
                if !target.path.isEmpty {
                    entry["path"] = target.path
                }
                encoded.append(entry)
            }
            config["additional_deploy_targets"] = encoded
        }
        // How class pages are named, the front page's heading, and what the
        // assistant calls a page (#267) — written for a CLUB only. An ABSENT
        // key means today's "Unit 2, Day 3", "Most Recent Class" and
        // "class" (contracts/file-formats.json), so every other course's
        // file stays byte-for-byte what it was: the golden
        // `WizardStructureTests.testTheFileForEveryPathThatExistedBeforeIsUnchanged`
        // holds it to that, and a course has nothing to say in these keys
        // that their absence does not already say.
        if isClubCourse {
            let heading: String = frontPageHeading.trimmingCharacters(in: .whitespaces)
            config["class_page_scheme"] = ClassPageScheme.numbered.rawValue
            config["front_page_heading"] = heading.isEmpty ? ClubVocabulary.club.frontPageHeading : heading
            config["class_noun"] = classNoun.rawValue
        }

        let structureFromExample: Bool = takesExampleContent
            && ExampleContentCatalog.hasContent(forCode: code)
        if structureFromExample {
            // The payload's own pool, as the command line writes it (GitHub
            // issue #292). The app owns this answer, not `setup_course.py`:
            // setup runs over the file written here, keeps a saved pool, and
            // reads a saved file WITHOUT one as a course that was never
            // asked — it works the pool out from the manifest only when
            // there is no saved file at all, which only a command-line run
            // has. Leaving the key out, as this did from 2026-08-24, gave
            // every pre-populated course the historical "any folder with
            // 'task' in its name" rule instead of the payload's Tasks.
            //
            // Never `chosenGradedFolders`: the structure editors are
            // collapsed for a payload course, so that list is one the
            // teacher never saw. `takesExampleContent` is already false
            // for a club, which takes no ready-made pages (#267). An
            // unreadable manifest leaves the key absent, as before.
            // contracts/shared-rules.json → gradedFolders.newCourse.
            if let payloadPool = ExampleContentCatalog.marksPool(forCode: code) {
                config["graded_folders"] = payloadPool
            }
        } else {
            // Narrowed once more as the file is written, the way Windows does
            // it (NewCourseDialog.BuildConfiguration). The editor narrows the
            // pool wherever it changes the folder lists — a removal, a
            // skeleton given up — but the terminology switch does not, so a
            // teacher who ticked College Board Curriculum and then turned Grove's
            // off would otherwise have that folder written into a course that
            // has no such folder. This is the ONLY net: since GitHub issue
            // #192 `setup_course.py` writes a saved pool back as it was
            // (gradedFolders.rerunningSetup), and it also makes both apps
            // write the same file.
            config["graded_folders"] = GradedFolderRule.reconciled(
                chosenGradedFolders,
                toFolders: chosenSharedFolders + chosenPerSectionFolders
            )
        }

        return config
    }
}
