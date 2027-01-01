import Foundation

/// One page a class links to, and the day it would take from that class.
struct PageDateSyncMove: Equatable {

    // MARK: - Stored properties

    let title: String
    let fileURL: URL
    let isSectionLocal: Bool
    let from: CalendarDay?
    let to: CalendarDay

    // MARK: - Computed properties

    var willChange: Bool {
        return from != to
    }

    /// The line a plan lists it on.
    var described: String {
        let now: String = from?.text ?? AssistWording.menuNoDateNow
        return "\(title)  \(now) → \(to.text) (\(to.weekdayName.prefix(3)))"
    }
}

/// What `plan_sync_page_dates` says and `sync_page_dates` carries out.
struct PageDateSyncPlan {

    // MARK: - Stored properties

    let courseCode: String
    let sectionNumber: Int

    /// The classes named, or "every class" when none was.
    let anchors: [String]

    /// Every page with a class to take its day from, those already right too.
    let pages: [PageDateSyncMove]

    let problems: [String]

    private static let mostListed: Int = 25

    // MARK: - Computed properties

    var changing: [PageDateSyncMove] {
        var result: [PageDateSyncMove] = []
        for page in pages where page.willChange {
            result.append(page)
        }
        return result
    }

    var changesNothing: Bool {
        return changing.isEmpty
    }

    // MARK: - Functions

    func describe() -> String {
        let moving: [PageDateSyncMove] = changing
        var subject: String = "the pages \(anchors.count) classes link to"
        if anchors.count == 1 {
            subject = "the pages “\(anchors[0])” links to"
        }
        var lines: [String] = []
        lines.append("Bring \(subject) into date with the class that uses them, "
                   + "in \(courseCode) Section \(sectionNumber).")
        if moving.isEmpty {
            lines.append("Nothing would change — all \(pages.count) already match.")
        } else {
            lines.append("\(moving.count) of \(pages.count) would move.")
            lines.append("")
            lines.append("Would change:")
            for (index, page) in moving.enumerated() {
                if index == PageDateSyncPlan.mostListed {
                    lines.append("  " + AssistWording.andSoManyMore(moving.count - index))
                    break
                }
                lines.append("  " + page.described)
            }
        }
        for problem in problems {
            lines.append("• " + problem)
        }
        lines.append("")
        lines.append("This changes dates only. Nothing is published, and no page's visibility changes.")
        return lines.joined(separator: "\n")
    }
}

/// Brings the pages a class links to into date with that class (#1244):
/// Windows' `PlanSyncDates` and `ApplySyncDates`, rule for rule. The cases are
/// `assist-cases.json` → `outsideAssistantTools.bringingPagesIntoDate`.
///
/// Apart from re-dating a section on purpose: this happens only when somebody
/// asks for it, and it moves pages, never classes.
@MainActor
enum PageDateSyncPlanner {

    // MARK: - Types

    enum Problem: LocalizedError, Equatable {
        case notAClassPage(String)

        // MARK: - Computed properties

        var errorDescription: String? {
            switch self {
            case .notAClassPage(let title):
                return "“\(title)” isn’t a class page, so it can’t anchor anything's date."
            }
        }
    }

    // MARK: - Stored properties

    static let everyPageAlreadyMatches: String = "Every page already matches its class."

    // MARK: - Functions

    /// Works it out, changing nothing. Naming classes keeps it to the pages
    /// they link to; naming none takes every class, and a page more than one
    /// of them links to takes the EARLIEST one's day, since a shared page
    /// belongs to the lesson that introduced it.
    static func plan(
        classesNamed names: [String], forSection sectionNumber: Int, in course: Course, workspaceURL: URL?
    ) throws -> PageDateSyncPlan {
        let graph: AssistSectionGraph = AssistSectionGraph.read(
            forSection: sectionNumber, in: course, workspaceURL: workspaceURL
        )
        var anchors: [String] = []
        var classes: [AssistSectionPage] = []
        for name in names {
            let page: AssistSectionPage = try page(
                named: name, in: graph, forSection: sectionNumber, course: course
            )
            if !page.isClassPage {
                throw Problem.notAClassPage(name)
            }
            classes.append(page)
            anchors.append(page.title)
        }
        if names.isEmpty {
            anchors.append("every class")
            for page in graph.pages where page.isClassPage {
                classes.append(page)
            }
        }

        // The earliest day of a class that links to each page.
        var dayForPage: [URL: CalendarDay] = [:]
        for classPage in classes {
            guard let day = classPage.date else {
                continue
            }
            for target in classPage.linkedTitles {
                guard let page = graph.pageALinkLeadsTo(target), !page.isClassPage else {
                    continue
                }
                if let earlier = dayForPage[page.fileURL], earlier <= day {
                    continue
                }
                dayForPage[page.fileURL] = day
            }
        }

        var moves: [PageDateSyncMove] = []
        for page in graph.pages {
            guard let day = dayForPage[page.fileURL] else {
                continue
            }
            moves.append(PageDateSyncMove(
                title: page.title, fileURL: page.fileURL, isSectionLocal: page.isSectionLocal,
                from: page.date, to: day
            ))
        }
        var problems: [String] = []
        if moves.isEmpty {
            problems.append(names.isEmpty
                ? "No page in this section is linked from a class that carries a date."
                : "Those classes don’t link to anything, or they have no date themselves.")
        }
        return PageDateSyncPlan(
            courseCode: course.code, sectionNumber: sectionNumber,
            anchors: anchors, pages: moves, problems: problems
        )
    }

    /// The one page a name in the call means, or the refusal that says there
    /// is none, or asks which.
    static func page(
        named name: String, in graph: AssistSectionGraph, forSection sectionNumber: Int, course: Course
    ) throws -> AssistSectionPage {
        let meant: [AssistSectionPage] = graph.pagesATeacherMayMean(name)
        if meant.isEmpty {
            throw AssistToolRefusal.noSuchPage(name, course.code, sectionNumber)
        }
        if meant.count > 1 {
            throw AssistToolRefusal.whichPageWasMeant(AssistPublishPlanner.askingWhichPageWasMeant(
                AssistAmbiguousName(asked: name, pages: meant), course: course, sectionNumber: sectionNumber
            ))
        }
        return meant[0]
    }

    /// Carries it out as one step, and returns the change with how many pages
    /// took a new date. A page whose date cannot be written is left as it is.
    static func apply(
        _ plan: PageDateSyncPlan, in course: Course, by maker: UndoStepMaker
    ) async throws -> (change: AssistChange, moved: Int) {
        let step: JournaledStep = JournaledStep(course: course, section: plan.sectionNumber, maker: maker)
        let tail: String = ClassPages.siblingTimeAndOffset(
            from: ClassPages.list(forSection: plan.sectionNumber, in: course), forSection: plan.sectionNumber
        )
        var saved: [AssistSavedFile] = []
        for page in plan.changing {
            let before: String = try step.readTextOrThrow(page.fileURL)
            let dated: (text: String, outcome: FrontmatterWriteOutcome) = PageFrontmatter.settingCreated(
                in: before,
                key: PageFrontmatter.createdKey(
                    forSection: plan.sectionNumber, isSectionLocal: page.isSectionLocal
                ),
                to: page.to,
                fallbackTail: tail
            )
            if dated.text == before {
                continue
            }
            step.write(dated.text, to: page.fileURL)
            saved.append(AssistSavedFile(fileURL: page.fileURL, before: before, after: dated.text))
        }
        do {
            try await step.makeOffTheMainActor()
        } catch {
            throw step.sayingWhenTheListHadNoRoom(error)
        }
        let change: AssistChange = AssistChange(
            whatHappened: "brought \(SectionTimetableStore.list(plan.anchors))’ pages into date",
            courseCode: plan.courseCode, sectionNumber: plan.sectionNumber,
            // Bringing them into date does not rebuild the preview, so taking
            // it back does not either.
            rebuildsThePreview: false,
            files: saved
        )
        return (change: change, moved: saved.count)
    }

    static func said(moved: Int, courseCode: String, sectionNumber: Int) -> String {
        let pages: String = moved == 1 ? "1 page" : "\(moved) pages"
        let them: String = moved == 1 ? "it" : "them"
        return "Brought \(pages) into date with the class that uses \(them) in "
             + "\(courseCode) Section \(sectionNumber). Nothing was deployed."
    }
}
