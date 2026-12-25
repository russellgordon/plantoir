import Foundation

/// Class pages that do not exist yet, laid down on the days the class actually
/// meets.
///
/// "Add seven days to the next unit." A teacher planning ahead knows two things
/// — which unit, and how many days they want in it — and neither of those is a
/// date. The dates come from the section's own remembered timetable, and the
/// days already spoken for by a class page are SKIPPED, so a course that has
/// been re-dated or reshuffled still gets the right answer. Nobody should have
/// to work out that the seventh class after today falls on a Thursday in
/// November.
///
/// Nothing is ever written over, and that is checked TWICE — once while
/// planning and again at the moment of writing. Obsidian is open in the other
/// window, and a page can appear between the teacher hearing the plan and
/// saying yes to it.
enum PlaceholderClassPlanner {

    // MARK: - Types

    /// Why placeholders could not be planned, in words a teacher can act on.
    enum Problem: LocalizedError, SaidInACoursesNoun {
        case unitOutOfRange
        case dayOutOfRange
        case countOutOfRange
        case noTimetable(String, Int)
        case wrongCourse(String, String)

        /// Any unit but the first, in a numbered course (#267): its pages are
        /// one run with no units, held as unit 1.
        case noUnitsInANumberedCourse(String, String)

        var errorDescription: String? {
            return sentence(noun: .class)
        }

        /// The refusal in a course's own noun (#1027): "meeting" in a club.
        /// The model is given `errorDescription`, the class form (#267).
        func sentence(noun: ClassNoun) -> String {
            switch self {
            case .noUnitsInANumberedCourse(let code, let word):
                return NextClassPlanner.Problem.noUnitsInANumberedCourse(code, word).sentence(noun: noun)
            case .unitOutOfRange:
                return "A unit number starts at 1."
            case .dayOutOfRange:
                return "A day number starts at 1."
            case .countOutOfRange:
                return AssistWording.askForAtLeastOneClass(noun: noun)
            case .noTimetable(let code, let number):
                return AssistWording.cannotDateNewClassesWithoutDates(code: code, number: number, noun: noun)
            case .wrongCourse(let planned, let given):
                return "That plan is for \(planned), not \(given)."
            }
        }
    }

    // MARK: - Functions

    /// What adding these classes would do. Changes nothing.
    static func plan(
        unit: Int,
        firstDay: Int,
        count: Int,
        forSection sectionNumber: Int,
        in course: Course
    ) throws -> PlaceholderClassPlan {
        if unit < 1 {
            throw Problem.unitOutOfRange
        }
        if firstDay < 1 {
            throw Problem.dayOutOfRange
        }
        if count < 1 {
            throw Problem.countOutOfRange
        }
        let naming: ClassPageNaming = course.configuration.classPageNaming
        if naming.isNumbered && unit != 1 {
            throw Problem.noUnitsInANumberedCourse(course.code, naming.word)
        }

        guard let remembered = try SectionTimetableStore.read(forSection: sectionNumber, in: course) else {
            throw Problem.noTimetable(course.code, sectionNumber)
        }

        let folderURL: URL = ClassPages.folderURL(forSection: sectionNumber, in: course)
        let existing: [ClassPageSummary] = ClassPages.list(forSection: sectionNumber, in: course)

        // A day a class page already sits on is spoken for. Working from what
        // the pages SAY, rather than counting from the start of the year,
        // means a course that has already been reshuffled still lands right.
        var taken: [CalendarDay] = []
        for page in existing {
            if let date = page.date, !taken.contains(date) {
                taken.append(date)
            }
        }
        var freeDates: [CalendarDay] = []
        for date in remembered.dates {
            if !taken.contains(date) {
                freeDates.append(date)
            }
        }

        var classes: [PlannedClass] = []
        var alreadyThere: [String] = []
        var problems: [PlanProblem] = []

        let fileManager: FileManager = FileManager.default
        for offset in 0..<count {
            let day: Int = firstDay + offset
            let title: String = UnitDay(
                unit: unit, day: day, naming: course.configuration.classPageNaming
            ).title
            let pageURL: URL = folderURL.appendingPathComponent(title + ".md")

            // Never written over. A page with this name may be a lesson the
            // teacher wrote months ago. (Checked again at write time.)
            if fileManager.fileExists(atPath: pageURL.path) {
                alreadyThere.append(title)
                continue
            }
            if classes.count >= freeDates.count {
                let undated: Int = count - alreadyThere.count - classes.count
                let free: Int = freeDates.count
                problems.append(PlanProblem { noun in
                    AssistWording.unusedDatesRunShort(free: free, undated: undated, noun: noun)
                })
                break
            }
            classes.append(PlannedClass(
                title: title,
                fileURL: pageURL,
                day: day,
                date: freeDates[classes.count]
            ))
        }

        return PlaceholderClassPlan(
            courseCode: course.code,
            sectionNumber: sectionNumber,
            unit: unit,
            naming: course.configuration.classPageNaming,
            classes: classes,
            alreadyThere: alreadyThere,
            problems: problems,
            spareDatesLeft: max(0, freeDates.count - classes.count),
            timetableSource: remembered.source
        )
    }

    /// Create the pages the plan describes.
    ///
    /// Every page is checked for a second time, immediately before it is
    /// written: the plan may be minutes old, Obsidian is open in the other
    /// window, and a teacher who started the page themselves in between must
    /// not lose it.
    ///
    /// **Makes no backup of its own** (#351): the parameter that could ask
    /// for one was passed by no caller, and it zipped on the main actor.
    /// The assistant — the only caller that changes a course this way —
    /// saves its copy first, once per conversation, off the main actor.
    @discardableResult
    static func apply(
        _ plan: PlaceholderClassPlan,
        in course: Course,
        by maker: UndoStepMaker = UndoStepMaker.sheet("addNextClass")
    ) async throws -> ClassChangeOutcome {
        if plan.courseCode != course.code {
            throw Problem.wrongCourse(plan.courseCode, course.code)
        }
        if plan.changesNothing {
            return ClassChangeOutcome(
                message: "Nothing to add — every class asked for already exists."
            )
        }


        // ONE step through the door (#899, U3): every new page together, all
        // or none; the class folder is made by the door with them.
        let step: JournaledStep = JournaledStep(course: course, section: plan.sectionNumber, maker: maker)
        let folderURL: URL = ClassPages.folderURL(forSection: plan.sectionNumber, in: course)

        let tail: String = ClassPages.siblingTimeAndOffset(
            from: ClassPages.list(forSection: plan.sectionNumber, in: course),
            forSection: plan.sectionNumber
        )

        var written: [PlannedClass] = []
        var appearedInBetween: [String] = []
        for planned in plan.classes {
            if step.fileExists(planned.fileURL) {
                appearedInBetween.append(planned.title)
                continue
            }
            let body: String = ClassPages.skeleton(
                title: planned.title,
                unit: plan.unit,
                naming: plan.naming,
                folderName: folderURL.lastPathComponent,
                date: planned.date,
                howMany: plan.classes.count,
                tail: tail
            )
            step.write(body, to: planned.fileURL)
            written.append(planned)
        }
        try await step.makeTryingAgain()

        var message: String = ""
        if written.isEmpty {
            message = "Nothing was created — every one of those pages already exists."
        } else {
            var dated: String = "dated \(written[0].date.text)"
            if written.count > 1 {
                dated += " to \(written[written.count - 1].date.text)"
            }
            message = "Created \(written.count) class page\(written.count == 1 ? "" : "s") in \(plan.whereTheyGo), \(dated). "
                + AssistWording.addedClassesNewPagesAreHidden(count: written.count)
        }
        if !appearedInBetween.isEmpty {
            message += " \(SectionTimetableStore.list(appearedInBetween)) appeared while you were deciding and \(appearedInBetween.count == 1 ? "was" : "were") left exactly as \(appearedInBetween.count == 1 ? "it is" : "they are")."
        }
        var createdURLs: [URL] = []
        for planned in written {
            createdURLs.append(planned.fileURL)
        }
        // Pages were written with no undo entry of their own when `written` is
        // not empty (#531, the fix review): the Section menu's line reads it.
        return ClassChangeOutcome(message: message, created: createdURLs, wroteSomething: !createdURLs.isEmpty)
    }
}

/// One page that would be created, and the day it would land on.
struct PlannedClass {

    // MARK: - Stored properties

    let title: String
    let fileURL: URL

    /// Its day number within the unit.
    let day: Int

    /// The meeting date it takes.
    let date: CalendarDay

    // MARK: - Initializer

    init(title: String, fileURL: URL, day: Int, date: CalendarDay) {
        self.title = title
        self.fileURL = fileURL
        self.day = day
        self.date = date
    }
}

/// What adding placeholder class pages would do. Nothing here has happened yet.
struct PlaceholderClassPlan {

    // MARK: - Stored properties

    let courseCode: String
    let sectionNumber: Int
    let unit: Int

    /// How the course names its pages, so a sentence about a unit can say
    /// the course's own word — or, in a numbered course, nothing about a
    /// unit at all (#267, #268).
    let naming: ClassPageNaming

    /// The pages that would be created, in order.
    let classes: [PlannedClass]

    /// Pages that already exist and would be left exactly as they are.
    let alreadyThere: [String]

    /// Anything the teacher should know before saying yes, in both nouns
    /// (#1027): the card reads the course's, the model the class form.
    let plannedProblems: [PlanProblem]

    /// The problems as the model reads them: always "class".
    var problems: [String] {
        return PlanProblem.sentences(plannedProblems, noun: .class)
    }

    /// Meeting dates still spare once these classes take theirs.
    let spareDatesLeft: Int

    /// How many of these pages have no class date of their own and are
    /// sharing the last one.
    ///
    /// Adding a class used to REFUSE once every recorded date was spoken for.
    /// A teacher who has just finished teaching and wants tomorrow's page does
    /// not want to be sent away to record dates first — see the note in
    /// `NextClassPlanner`. So the page is made on the last day and this says
    /// how many are stacked there.
    var sharingTheLastDay: Int = 0

    /// Where the dates came from, so a stale timetable can be recognised.
    let timetableSource: String

    // MARK: - Computed properties

    var changesNothing: Bool {
        return classes.isEmpty
    }

    /// "Unit 4 of ICS3U Section 1" — the course's own word for a unit — or,
    /// in a numbered course, just "CODING Section 1".
    var whereTheyGo: String {
        if let unitName = naming.unitName(unit) {
            return "\(unitName) of \(courseCode) Section \(sectionNumber)"
        }
        return "\(courseCode) Section \(sectionNumber)"
    }

    /// The proposal, as a teacher would hear it — and as the model reads it,
    /// which is why this form always says "class".
    var description: String {
        return describe(noun: .class)
    }

    /// The proposal in the course's own noun (#267): "meeting" on a club's
    /// card. Only the card takes this; see `AssistToolOutcome.planned`.
    ///
    /// **`afterwards`:** the classes have been added, and the answer says for
    /// itself that they are hidden, so the plan's sentence about that is left
    /// out (ruling 222.5 gives it to "before it adds classes").
    func describe(noun: ClassNoun, afterwards: Bool = false) -> String {
        var lines: [String] = []

        if changesNothing {
            lines.append(AssistWording.nothingToAddEveryClassExists(where: whereTheyGo, noun: noun))
            for problem in PlanProblem.sentences(plannedProblems, noun: noun) {
                lines.append("• " + problem)
            }
            return lines.joined(separator: "\n")
        }

        lines.append(AssistWording.wouldAddPages(count: classes.count, to: whereTheyGo, noun: noun))
        lines.append("")
        for planned in classes {
            lines.append("  \(planned.title)  (\(planned.date.text) \(planned.date.weekdayName))")
        }

        if !alreadyThere.isEmpty {
            lines.append("")
            lines.append("\(alreadyThere.count) already exist\(alreadyThere.count == 1 ? "s" : "") and \(alreadyThere.count == 1 ? "is" : "are") left alone: \(SectionTimetableStore.list(alreadyThere)).")
        }

        for problem in PlanProblem.sentences(plannedProblems, noun: noun) {
            lines.append("• " + problem)
        }

        lines.append("")
        // Said plainly, because it is the difference between a teacher seeing
        // their new pages in the preview and wondering where they went.
        if !afterwards {
            lines.append(AssistWording.addClassesPlanNewPagesAreHidden(count: classes.count))
        }
        if sharingTheLastDay > 0 {
            // Said out loud, because a date shared with another class is the
            // one thing on this list a teacher has to go and fix.
            lines.append(AssistWording.sharingTheLastDay(count: sharingTheLastDay, noun: noun))
        } else {
            lines.append(AssistWording.spareDatesAfterThese(
                count: spareDatesLeft, source: timetableSource, noun: noun
            ))
        }
        return lines.joined(separator: "\n")
    }

    // MARK: - Initializer

    init(
        courseCode: String,
        sectionNumber: Int,
        unit: Int,
        naming: ClassPageNaming,
        classes: [PlannedClass],
        alreadyThere: [String],
        problems: [PlanProblem],
        spareDatesLeft: Int,
        sharingTheLastDay: Int = 0,
        timetableSource: String
    ) {
        self.courseCode = courseCode
        self.sectionNumber = sectionNumber
        self.unit = unit
        self.naming = naming
        self.classes = classes
        self.alreadyThere = alreadyThere
        self.plannedProblems = problems
        self.spareDatesLeft = spareDatesLeft
        self.sharingTheLastDay = sharingTheLastDay
        self.timetableSource = timetableSource
    }
}

/// What adding class pages says of a new page (ruling 222.5): it is hidden
/// from students until the teacher publishes it. In the contract as
/// `assist-wording.json`.
nonisolated extension AssistWording {

    // MARK: - Stored properties

    /// The line inside the note every new class page carries.
    static let newClassPageNote: String =
        "This page is hidden from students. Write it, then publish it when it is ready."

    // MARK: - Functions

    /// The plan's line, before the pages are added.
    static func addClassesPlanNewPagesAreHidden(count: Int) -> String {
        if count == 1 {
            return "It starts hidden, so students do not see it until you publish it."
        }
        return "They start hidden, so students do not see them until you publish them."
    }

    /// The same, once they are added.
    static func addedClassesNewPagesAreHidden(count: Int) -> String {
        if count == 1 {
            return "It is hidden, so nothing changed on the site. Write it, then publish it when it is ready."
        }
        return "They are hidden, so nothing changed on the site. Write them, then publish them when they are ready."
    }
}
