import Foundation

/// One page whose date would move, and why.
struct ReDatedPage: Equatable {

    // MARK: - Types

    /// Why this page is moving. Shown to the teacher, because a list of
    /// dates with no reasons is a list nobody can check.
    enum Reason: Equatable {

        /// A class, taking the date in its own position in the timetable.
        case aClass

        /// Material a class brings with it, taking that class's day.
        case broughtBy(String)

        /// A page the section uses all year, taking the first day of class.
        case yearRound
    }

    // MARK: - Stored properties

    let title: String
    let fileURL: URL
    let isSectionLocal: Bool
    let from: CalendarDay?
    let to: CalendarDay
    let reason: Reason

    /// Whether this page is being unpublished (e.g. overflow classes with no
    /// schedule date of their own that are set to draft).
    let unpublishes: Bool
}

/// Re-dating a whole section onto a new list of class dates.
///
/// **What a teacher is doing when they ask for this.** They have copied last
/// year's course, they have this year's timetable, and every page in the
/// section is dated to days that have been and gone. Doing it by hand means
/// opening two hundred files.
///
/// **Position, and only position.** The first class takes the first recorded
/// date, the second takes the second, and so on. Not the unit and day numbers
/// — a course where a unit ran long, or that has a page called "Field Trip"
/// rather than Unit 2, Day 4, would be dated wrongly by counting numbers. And
/// not by matching old dates to new ones, which sounds cleverer and breaks the
/// moment a year has a different number of PA days. Counting is the one rule
/// that cannot be wrong about a course it has never seen.
///
/// **Three kinds of page move, and the order they are decided in matters.**
///
/// 1. **Classes** take their position's date.
/// 2. **What a class brings with it** — every page it links to, and what those
///    link to — takes that class's new day. Where several classes share a page
///    the EARLIEST claims it, which is the same first-use rule the course
///    installer follows and the same one publishing uses.
/// 3. **Pages the section uses all year** take the first day of class. That is
///    what this section's Key Links points at: the pages a teacher wants
///    reachable from the first week rather than buried under a day in March.
///
/// **Curriculum pages are deliberately NOT here.** `build_site.py` dates them
/// on every build, in the copy it publishes: the day of the first published
/// class that links to one, and otherwise the first day of class, whatever date
/// the file carries (ruling 190, #1118; `class-planning.json` →
/// `datingNonClassPages.curriculumPages`). A date written here would change
/// nothing a student sees.
///
/// Nothing here writes. `apply` does, once the teacher has seen the list.
@MainActor
enum SectionReDatePlanner {

    // MARK: - Types

    /// `apply` stopped part way AFTER writing at least one page (#531, the
    /// director's ruling M3). The pages are written one by one, so "Nothing
    /// was changed" would be false; the runner says which were written. The
    /// error's own words are kept.
    struct StoppedAfterWriting: LocalizedError {

        // MARK: - Stored properties

        let written: [URL]
        let underlying: Error

        // MARK: - Computed properties

        var errorDescription: String? {
            return underlying.localizedDescription
        }
    }

    enum Problem: LocalizedError, SaidInACoursesNoun {
        case noTimetable(String, Int)
        case noClasses(String, Int)
        case doNotLineUp(pages: Int, meetings: Int)
        case noSuchMeeting(Int, block: String, last: Int)

        var errorDescription: String? {
            return sentence(noun: .class)
        }

        /// The refusal in a course's own noun (#1027): "meeting" in a club.
        /// The model is given `errorDescription`, the class form (#267).
        func sentence(noun: ClassNoun) -> String {
            switch self {
            case .noTimetable(let code, let number):
                return AssistWording.cannotReDateWithoutDates(code: code, number: number, noun: noun)
            case .noClasses(let code, let number):
                return AssistWording.noNumberedClassPagesToReDate(code: code, number: number, noun: noun)
            case .doNotLineUp(let pages, let meetings):
                return "\(pages) pages were given but \(meetings) meeting numbers — "
                     + "they have to line up one for one."
            case .noSuchMeeting(let number, let block, let last):
                return "Block \(block) has no meeting \(number). It runs 1 to \(last)."
            }
        }
    }

    /// What an outside assistant brings with the call (#1244): a timetable in
    /// place of the class dates on file, and which class takes which of its
    /// meetings. Plantoir's own sheets and windows bring neither.
    struct BroughtWithTheCall {

        // MARK: - Stored properties

        /// Nil takes the class dates on file.
        var timetable: SchoolTimetable? = nil

        /// Page names, and the meeting each takes, in step. Empty gives the
        /// numbered classes the days by position.
        var pages: [String] = []
        var meetings: [Int] = []

        /// The day the dates are written down on.
        var today: CalendarDay = CalendarDay.today()
    }

    /// One page given a day by the plan.
    private struct Chosen {

        // MARK: - Stored properties

        /// Nil when the page is one this app cannot read: it keeps its place
        /// in the count, so the classes after it get the days that are theirs.
        let page: AssistSectionPage?
        let day: CalendarDay
    }

    /// One class of the section once the re-date is made.
    private struct TaughtClass {

        // MARK: - Stored properties

        let page: AssistSectionPage
        let day: CalendarDay

        /// False for a class the call left out: what it uses stays with it.
        let isReDated: Bool
    }

    // There is deliberately NO "not enough dates" refusal, and this is the
    // most important comment in the file.
    //
    // It used to refuse outright when a section had more classes than the new
    // year has days: 78 classes, 75 dates, nothing written. That reads as
    // careful and is the opposite — it leaves EVERY page on last year's dates,
    // which is the state the teacher asked to be rid of, over three pages at
    // the end they had not thought about yet.
    //
    // A year is rarely the same length twice. Coming up short is the ordinary
    // case, not the error case, and what a teacher does about it is ordinary
    // too: move things around, merge two lessons, drop the ones that no longer
    // fit. That is planning, and planning is theirs.
    //
    // So the overflow classes all land on the LAST class date as drafts, where
    // they are impossible to miss — they sit together on the final day of the
    // course — and the plan says how many and what to do about them. Every
    // other page is correct meanwhile, which is the whole point of asking.

    // MARK: - Functions

    /// What re-dating this section would do. Changes nothing.
    ///
    /// By position when no page is named, whether the dates are on file or
    /// came with the call. Those that came are written down whole as the dates
    /// on file, so any other arrangement would be undone by the teacher's next
    /// re-date.
    static func plan(
        forSection sectionNumber: Int, in course: Course, workspaceURL: URL?,
        bringing brought: BroughtWithTheCall = BroughtWithTheCall()
    ) throws -> SectionReDatePlan {
        let timetable: SchoolTimetable = try brought.timetable
            ?? datesOnFile(forSection: sectionNumber, in: course)

        let everyClass: [ClassPageSummary] = ClassPages.list(forSection: sectionNumber, in: course)
        let classes: [ClassPageSummary] = ClassInsertionPlanner.numberedClasses(among: everyClass)
        if classes.isEmpty && (everyClass.isEmpty || brought.pages.isEmpty) {
            throw Problem.noClasses(course.code, sectionNumber)
        }
        if brought.pages.count != brought.meetings.count {
            throw Problem.doNotLineUp(pages: brought.pages.count, meetings: brought.meetings.count)
        }
        let graph: AssistSectionGraph = AssistSectionGraph.read(
            forSection: sectionNumber, in: course, workspaceURL: workspaceURL
        )

        var chosen: [Chosen] = []
        var dayCount: Int = timetable.meetings.count
        if brought.pages.isEmpty {
            let days: [CalendarDay] = SectionReDatePlanner.classDays(of: timetable)
            dayCount = days.count
            for (index, summary) in classes.enumerated() {
                chosen.append(Chosen(
                    page: graph.page(titled: summary.title),
                    day: SectionReDatePlanner.date(at: index, from: days)
                ))
            }
        } else {
            chosen = try pagesMatchedToMeetings(
                brought, timetable: timetable, graph: graph, sectionNumber: sectionNumber, course: course
            )
        }

        var moves: [ReDatedPage] = []
        var spokenFor: Set<String> = []
        /// Every day the plan gives a page, whether or not it moves: what the
        /// dates would be afterwards is looked over below.
        var daysGiven: [URL: CalendarDay] = [:]

        // 1. The classes themselves.
        for summary in classes {
            spokenFor.insert(AssistSectionGraph.normalized(summary.title))
        }
        var taught: [TaughtClass] = []
        for (index, each) in chosen.enumerated() {
            guard let page = each.page else {
                continue
            }
            spokenFor.insert(page.lowercasedTitle)
            taught.append(TaughtClass(page: page, day: each.day, isReDated: true))
            daysGiven[page.fileURL] = each.day
            let isOverflow: Bool = index >= dayCount
            let unpublishes: Bool = isOverflow && page.isVisibleToStudents
            if page.date == each.day && !unpublishes {
                continue
            }
            moves.append(ReDatedPage(
                title: page.displayTitle, fileURL: page.fileURL,
                isSectionLocal: page.isSectionLocal,
                from: page.date, to: each.day, reason: .aClass,
                unpublishes: unpublishes
            ))
        }
        taught = inTheOrderTaught(
            taught, withTheClassesLeftOutOf: classes, graph: graph,
            firstMeeting: SectionReDatePlanner.classDays(of: timetable)[0]
        )

        // The first day of class is the earliest class's day, one left out of
        // the call included.
        var firstDayOfClass: CalendarDay = chosen[0].day
        for each in chosen where each.day < firstDayOfClass {
            firstDayOfClass = each.day
        }
        if let first = taught.first, first.day < firstDayOfClass {
            firstDayOfClass = first.day
        }

        // 3. Year-round pages are settled BEFORE materials, so a page the
        //    section leans on all year is not claimed by whichever class
        //    happens to mention it first.
        let yearRound: Set<String> = AssistPublishPlanner.pagesThisSectionCannotDoWithout(graph: graph)
        for page in graph.pages {
            guard yearRound.contains(page.lowercasedTitle),
                  !spokenFor.contains(page.lowercasedTitle),
                  !page.isFolderIndex,
                  !AssistCurriculumMentions.isCurriculum(pageAt: page.fileURL, in: course) else {
                continue
            }
            spokenFor.insert(page.lowercasedTitle)
            if page.date == firstDayOfClass {
                continue
            }
            daysGiven[page.fileURL] = firstDayOfClass
            moves.append(ReDatedPage(
                title: page.displayTitle, fileURL: page.fileURL,
                isSectionLocal: page.isSectionLocal,
                from: page.date, to: firstDayOfClass, reason: .yearRound,
                unpublishes: false
            ))
        }

        // 2. What each class brings, earliest class first.
        for each in taught {
            // The reach stops at a class page (issue #173), so material
            // reachable only THROUGH another class is claimed by the class
            // that actually brings it rather than by whichever earlier class
            // could see it through that one. Class pages themselves are
            // unaffected: step 1 above dates every numbered class by position.
            for page in graph.reachFollowingLinks(from: [each.page]).pages {
                // `isClassPage` is kept on purpose although it can no longer
                // fire — every class is in `spokenFor` from step 1, and since
                // #173 the reach does not hand one back either. This is where
                // the rule is NAMED, and a rule upheld only by the absence of
                // a page is one a later reader deletes without knowing they
                // have. Same reasoning as `dateMovesFollowingClasses`.
                if spokenFor.contains(page.lowercasedTitle) || page.isClassPage || page.isFolderIndex {
                    continue
                }
                if AssistCurriculumMentions.isCurriculum(pageAt: page.fileURL, in: course) {
                    continue
                }
                spokenFor.insert(page.lowercasedTitle)
                if !each.isReDated || page.date == each.day {
                    continue
                }
                daysGiven[page.fileURL] = each.day
                moves.append(ReDatedPage(
                    title: page.displayTitle, fileURL: page.fileURL,
                    isSectionLocal: page.isSectionLocal,
                    from: page.date, to: each.day, reason: .broughtBy(each.page.displayTitle),
                    unpublishes: false
                ))
            }
        }

        var plan: SectionReDatePlan = SectionReDatePlan(
            courseCode: course.code,
            sectionNumber: sectionNumber,
            classCount: chosen.count,
            firstDay: chosen[0].day,
            lastDay: chosen[chosen.count - 1].day,
            spareDates: max(0, dayCount - chosen.count),
            overflowing: max(0, classes.count - dayCount),
            moves: moves
        )
        plan.worthLookingAt = DateAudit.problems(
            leftBy: daysGiven, graph: graph, classes: everyClass, in: course
        )
        if brought.timetable != nil {
            plan.bringsATimetable = true
            // A file that cannot be read has no dates a plan could go by.
            let onFile: SectionTimetable? = try? SectionTimetableStore.read(
                forSection: sectionNumber, in: course, today: brought.today
            )
            plan.hasNoDatesOnFile = onFile == nil
            plan.datesToWriteDown = SectionTimetableStore.datesBroughtWithACall(
                SectionReDatePlanner.classDays(of: timetable), source: "block \(timetable.block)",
                forSection: sectionNumber, in: course, today: brought.today
            )
        }
        return plan
    }

    /// The class dates on file, as a timetable: the first is meeting 1.
    private static func datesOnFile(forSection sectionNumber: Int, in course: Course) throws -> SchoolTimetable {
        guard let remembered = try SectionTimetableStore.read(forSection: sectionNumber, in: course) else {
            throw Problem.noTimetable(course.code, sectionNumber)
        }
        var meetings: [SchoolTimetable.Meeting] = []
        for (index, date) in remembered.dates.enumerated() {
            meetings.append(SchoolTimetable.Meeting(number: index + 1, date: date))
        }
        let source: String = remembered.source.trimmingCharacters(in: .whitespacesAndNewlines)
        return SchoolTimetable(
            block: source.isEmpty ? "Class Dates" : source, meetings: meetings, nonTeachingDays: []
        )
    }

    /// One class a day, in date order: a day the sheet gives twice is one day.
    private static func classDays(of timetable: SchoolTimetable) -> [CalendarDay] {
        var days: [CalendarDay] = []
        for meeting in timetable.meetings where !days.contains(meeting.date) {
            days.append(meeting.date)
        }
        days.sort()
        return days
    }

    /// Each page named in the call with the meeting given for it. Which lesson
    /// lands on which day is a judgement about content, so the caller may
    /// overrule the order.
    private static func pagesMatchedToMeetings(
        _ brought: BroughtWithTheCall, timetable: SchoolTimetable, graph: AssistSectionGraph,
        sectionNumber: Int, course: Course
    ) throws -> [Chosen] {
        var chosen: [Chosen] = []
        for (index, name) in brought.pages.enumerated() {
            let page: AssistSectionPage = try PageDateSyncPlanner.page(
                named: name, in: graph, forSection: sectionNumber, course: course
            )
            let number: Int = brought.meetings[index]
            var day: CalendarDay? = nil
            for meeting in timetable.meetings where meeting.number == number && day == nil {
                day = meeting.date
            }
            guard let day else {
                throw Problem.noSuchMeeting(number, block: timetable.block, last: timetable.meetings.count)
            }
            chosen.append(Chosen(page: page, day: day))
        }
        return chosen
    }

    /// The section's classes in the order they will be taught: the re-dated
    /// ones on their new days, and the numbered classes the call left out on
    /// the days they have, so an earlier class still claims what it uses first
    /// (#1118). A class left out that is dated before the first meeting is
    /// still on an earlier year's dates, and is no class of this one.
    private static func inTheOrderTaught(
        _ reDated: [TaughtClass], withTheClassesLeftOutOf numbered: [ClassPageSummary],
        graph: AssistSectionGraph, firstMeeting: CalendarDay
    ) -> [TaughtClass] {
        var classes: [TaughtClass] = reDated
        var named: Set<URL> = []
        for each in reDated {
            named.insert(each.page.fileURL)
        }
        for summary in numbered {
            guard let page = graph.page(titled: summary.title), !named.contains(page.fileURL),
                  let day = page.date, day >= firstMeeting else {
                continue
            }
            classes.append(TaughtClass(page: page, day: day, isReDated: false))
        }

        // Each goes after every class of its own day or earlier, so classes
        // that share a day keep the order they came in.
        var ordered: [TaughtClass] = []
        for each in classes {
            var position: Int = ordered.count
            while position > 0 && each.day < ordered[position - 1].day {
                position -= 1
            }
            ordered.insert(each, at: position)
        }
        return ordered
    }

    /// The date for the class in this position — and the LAST date for every
    /// class past the end of the list.
    ///
    /// See the note above `Problem`: running out of days is the ordinary case,
    /// not an error, and stacking the leftovers on the final day puts them
    /// where a teacher cannot miss them.
    private static func date(at index: Int, from dates: [CalendarDay]) -> CalendarDay {
        if index < dates.count {
            return dates[index]
        }
        return dates[dates.count - 1]
    }

    /// Writes the dates that came with the call down as the class dates on
    /// file, in the step that moves the pages (#1244): one action is one step,
    /// so a step refused leaves them as they were. Nothing when none came.
    static func writeDownTheDates(of plan: SectionReDatePlan, into step: JournaledStep) throws {
        guard let dates = plan.datesToWriteDown else {
            return
        }
        step.write(try SectionTimetableStore.stored(dates), to: dates.fileURL)
    }

    /// Carry it out. Returns the change record so it can be undone, the
    /// titles of the pages the writer DECLINED — their settings have no place
    /// a new date line can go (#186) — so the reply can name them rather than
    /// count them, and how many classes and pages they use actually had a
    /// new date WRITTEN (#343).
    ///
    /// **The two counts come from what was written, each from its own kind.**
    /// The reply used to say `moves.count - classCount` pages, but
    /// `classCount` counts every numbered class while `moves` holds only the
    /// pages whose date changes — so a section with some classes already on
    /// their days was told "Re-dated 14 classes and -4 pages they use". A
    /// page left on its day, or declined, is counted nowhere.
    ///
    /// ONE step through the door (#899, U3): every page re-dated together,
    /// all or none; the front page is the rule's (`recompute`). Given a step
    /// (Roll Over), the caller adds to it and makes it, the dates that came
    /// with the call included (`writeDownTheDates`), and repoints the
    /// front page itself once the step is made; `frontPage` is then nothing
    /// to change, and otherwise how the front page followed (#1175).
    static func apply(
        _ plan: SectionReDatePlan, forSection sectionNumber: Int, in course: Course,
        by maker: UndoStepMaker = UndoStepMaker.sheet("reDateClasses"),
        into outerStep: JournaledStep? = nil
    ) async throws -> (
        change: AssistChange, leftAlone: [String], classesReDated: Int, pagesTheyUseReDated: Int,
        frontPage: SectionIndexPointer.Following
    ) {
        let step: JournaledStep = outerStep
            ?? JournaledStep(course: course, section: sectionNumber, maker: maker)
        let tail: String = ClassPages.siblingTimeAndOffset(
            from: ClassPages.list(forSection: sectionNumber, in: course),
            forSection: sectionNumber
        )

        var saved: [AssistSavedFile] = []
        var leftAlone: [String] = []
        var classesReDated: Int = 0
        var pagesTheyUseReDated: Int = 0
        do {
            for move in plan.moves {
                let before: String = try step.readTextOrThrow(move.fileURL)
                let dated: (text: String, outcome: FrontmatterWriteOutcome) = PageFrontmatter.settingCreated(
                    in: before,
                    key: PageFrontmatter.createdKey(
                        forSection: sectionNumber, isSectionLocal: move.isSectionLocal
                    ),
                    to: move.to,
                    fallbackTail: tail
                )
                var after: String = dated.text
                // Only the DATE is reported (#186's review, B3): the sentence is
                // about a new date. A hide declined on a page whose date WAS
                // written needs a block whose first line is indented with a
                // column-0 `created:` below it — a block the build cannot read at
                // all, which the build already hides and names (#246).
                let declined: Bool = dated.outcome == .noRoomForAKey
                if move.unpublishes {
                    let hidden: (text: String, outcome: FrontmatterWriteOutcome) = AssistPageVisibility.setting(
                        published: false,
                        in: after,
                        forSection: sectionNumber,
                        isSectionLocal: move.isSectionLocal
                    )
                    after = hidden.text
                }
                if declined {
                    leftAlone.append(move.fileURL.deletingPathExtension().lastPathComponent)
                }
                if dated.outcome == .written {
                    switch move.reason {
                    case .aClass:
                        classesReDated += 1
                    case .broughtBy, .yearRound:
                        pagesTheyUseReDated += 1
                    }
                }
                if after == before {
                    continue
                }
                step.write(after, to: move.fileURL)
                saved.append(AssistSavedFile(fileURL: move.fileURL, before: before, after: after))
            }
        }
        step.keepsTheFrontPageTrue(
            of: sectionNumber, at: SectionIndexPointer.indexURL(forSection: sectionNumber, in: course)
        )
        if outerStep == nil {
            try writeDownTheDates(of: plan, into: step)
        }
        // Nothing is written before every page is planned, so a page that
        // cannot be read stops it with nothing changed: `StoppedAfterWriting`
        // is no longer thrown from here.
        var frontPage: SectionIndexPointer.Following = .nothingToChange
        if outerStep == nil {
            try await step.makeTryingAgain()
            frontPage = SectionIndexPointer.repointIndex(forSection: sectionNumber, in: course)
            if let repointed = frontPage.savedFile {
                saved.append(repointed)
            }
        }

        // The undo line names what MOVED (#343), not every class in the section.
        let change: AssistChange = AssistChange(
            whatHappened: AssistWording.undoneReDated(classes: classesReDated, noun: .class),
            whatHappenedForTheTeacher: AssistWording.undoneReDated(
                classes: classesReDated, noun: course.configuration.classNoun
            ),
            courseCode: course.code,
            sectionNumber: sectionNumber,
            rebuildsThePreview: true,
            files: saved
        )
        return (
            change: change, leftAlone: leftAlone,
            classesReDated: classesReDated, pagesTheyUseReDated: pagesTheyUseReDated,
            frontPage: frontPage
        )
    }
}

/// What re-dating a section would do, in a form a teacher can check.
struct SectionReDatePlan {

    // MARK: - Stored properties

    let courseCode: String
    let sectionNumber: Int
    let classCount: Int
    let firstDay: CalendarDay
    let lastDay: CalendarDay
    let spareDates: Int

    /// Classes with no day of their own, all sitting on the last one.
    let overflowing: Int

    let moves: [ReDatedPage]

    /// What the dates would still leave wrong, in plain words (`DateAudit`):
    /// said by `roll_over_section`, never in the sheets.
    var worthLookingAt: [String] = []

    /// Whether the plan goes by a timetable that came with the call, in place
    /// of the dates on file.
    var bringsATimetable: Bool = false

    /// Whether the section had no class dates on file when a timetable came
    /// with the call, so there are none to replace (ruling 352.1).
    var hasNoDatesOnFile: Bool = false

    /// The dates that came with the call, to be written down with the pages;
    /// nil when the plan goes by the dates on file.
    var datesToWriteDown: RememberTimetablePlan? = nil

    static let curriculumPagesAreLeftAlone: String = AssistWording.curriculumPagesAreLeftAlone

    // MARK: - Computed properties

    var changesNothing: Bool {
        return moves.isEmpty
    }

    // MARK: - Functions

    /// The plan in words. Same shape as every other plan here: one sentence
    /// per page, no arrows, no markdown.
    ///
    /// `noun` is what the course calls one of its pages (#267). The model is
    /// always given the `.class` form; a club's CARD says "meeting" — see
    /// `AssistToolOutcome.planned(_:plan:card:)`.
    ///
    /// `startsANewWebsite` is a rollover onto a new website, which "undo that"
    /// takes back first: said only when a timetable came with the call.
    func describe(mostListed: Int = 15, noun: ClassNoun = .class, startsANewWebsite: Bool = false) -> String {
        var lines: [String] = []
        if bringsATimetable {
            lines.append(AssistWording.reDatingOntoTheNewTimetable(
                course: courseCode, section: "\(sectionNumber)"
            ))
            // A plan that moves nothing writes no dates down.
            if !changesNothing {
                if hasNoDatesOnFile {
                    lines.append(AssistWording.reDatingBecomesTheDatesOnFile(noun: noun))
                } else {
                    lines.append(AssistWording.reDatingReplacesTheDatesOnFile(noun: noun))
                }
                lines.append("")
                if startsANewWebsite {
                    lines.append(AssistWording.reDatingUndoTwiceLeavesTheDatesOnFile(noun: noun))
                } else {
                    lines.append(AssistWording.reDatingUndoLeavesTheDatesOnFile(noun: noun))
                }
            }
        } else {
            lines.append(AssistWording.reDatingOntoTheDatesOnFile(
                course: courseCode, section: "\(sectionNumber)", noun: noun
            ))
        }
        lines.append("")

        if changesNothing {
            lines.append(AssistWording.reDatePlanChangesNothing)
            return lines.joined(separator: "\n")
        }

        for sentence in sentencesAboutTheDates(noun: noun) {
            lines.append(sentence)
        }
        lines.append("")

        lines.append(AssistWording.reDatePagesWouldMove(moves.count))
        var listed: Int = 0
        for move in moves {
            if listed == mostListed {
                lines.append(AssistWording.andSoManyMore(moves.count - listed))
                break
            }
            switch move.reason {
            case .aClass:
                if move.unpublishes {
                    lines.append(AssistWording.movesAndBecomesADraft(
                        page: move.title, to: move.to.text, noun: noun
                    ))
                } else {
                    lines.append(AssistWording.movesToADay(page: move.title, to: move.to.text))
                }
            case .broughtBy(let classTitle):
                lines.append(AssistWording.movesToADay(
                    page: move.title, to: move.to.text, with: classTitle
                ))
            case .yearRound:
                lines.append(AssistWording.movesToTheFirstDay(
                    page: move.title, to: move.to.text, noun: noun
                ))
            }
            listed += 1
        }

        lines.append("")
        lines.append(SectionReDatePlan.curriculumPagesAreLeftAlone)
        return lines.joined(separator: "\n")
    }

    /// How far the classes run, and the dates or classes left over: said
    /// above the pages, on the card and in the sheet.
    func sentencesAboutTheDates(noun: ClassNoun) -> [String] {
        var sentences: [String] = []
        sentences.append(AssistWording.pagesRunFrom(
            count: classCount,
            first: "\(firstDay.text) (\(firstDay.weekdayName))",
            last: "\(lastDay.text) (\(lastDay.weekdayName))",
            noun: noun
        ))
        if spareDates > 0 {
            sentences.append(AssistWording.recordedDatesLeftOver(spareDates))
        }
        if overflowing > 0 {
            sentences.append(AssistWording.pagesWithNoDayOfTheirOwn(
                count: overflowing, lastDay: lastDay.text, noun: noun
            ))
        }
        return sentences
    }
}
