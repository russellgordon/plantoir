import Foundation

/// Dates that would confuse a student, or that betray a copy nobody finished:
/// what `roll_over_section` lists under "Worth looking at" (#1244). Windows'
/// `DateAudit`, rule for rule; the cases are `assist-cases.json` →
/// `outsideAssistantTools.rollingOver`.
///
/// A class page's date is not decoration: the All Classes listing sorts by it.
/// So a wrong date does not look wrong, it looks like a lesson filed in the
/// wrong week.
@MainActor
enum DateAudit {

    // MARK: - Types

    /// One page with the day it would have.
    private struct DatedPage {

        // MARK: - Stored properties

        let title: String
        let day: CalendarDay
    }

    // MARK: - Stored properties

    /// How far a page's date may be from the classes that use it before it is
    /// said. Generous on purpose: a teacher may date material a little ahead
    /// of the lesson, and being told so would hide what matters.
    static let toleranceInDays: Int = 21

    // MARK: - Functions

    /// Everything worth a teacher's attention once a re-date is made.
    /// `daysGiven` holds every page the re-date gives a day; every other page
    /// keeps its own. A curriculum page has no date here: the build gives the
    /// website its own, so last year's date in the file is no problem (#1118).
    static func problems(
        leftBy daysGiven: [URL: CalendarDay], graph: AssistSectionGraph,
        classes: [ClassPageSummary], in course: Course
    ) -> [String] {
        var dayOfPage: [URL: CalendarDay] = daysGiven
        for page in graph.pages where dayOfPage[page.fileURL] == nil {
            if AssistCurriculumMentions.isCurriculum(pageAt: page.fileURL, in: course) {
                continue
            }
            dayOfPage[page.fileURL] = page.date
        }
        // A class this app cannot read is not one without a date (#1187).
        var pageAtPath: [String: AssistSectionPage] = [:]
        for page in graph.pages {
            pageAtPath[page.fileURL.standardizedFileURL.path] = page
        }
        var classPages: [AssistSectionPage] = []
        for summary in classes {
            if let page = pageAtPath[summary.fileURL.standardizedFileURL.path] {
                classPages.append(page)
            }
        }

        var problems: [String] = []
        problems.append(contentsOf: classesWithNoDate(classPages, dayOfPage: dayOfPage))
        let datedClasses: [DatedPage] = dated(classPages, dayOfPage: dayOfPage)
        problems.append(contentsOf: classesSharingADay(datedClasses))
        problems.append(contentsOf: classesOutOfOrder(
            datedClasses, naming: course.configuration.classPageNaming
        ))
        problems.append(contentsOf: pagesFarFromTheirClasses(
            graph: graph, classPages: classPages, dayOfPage: dayOfPage
        ))
        if let first = daysGiven.values.min(), let last = daysGiven.values.max() {
            var daysOfTheClassesMoved: [CalendarDay] = []
            for page in classPages {
                if let day = daysGiven[page.fileURL] {
                    daysOfTheClassesMoved.append(day)
                }
            }
            problems.append(contentsOf: pagesOutsideTheCourse(
                graph: graph, classPages: classPages, dayOfPage: dayOfPage, first: first, last: last,
                daysOfTheClassesMoved: daysOfTheClassesMoved
            ))
        }
        return problems
    }

    /// "7 months", "3 weeks": the size of a gap, the way a person would say
    /// it. A half goes to the even number, as it does on Windows.
    static func gap(days: Int) -> String {
        if days >= 60 {
            return "about \(Int((Double(days) / 30.4).rounded(.toNearestOrEven))) months"
        }
        if days >= 14 {
            return "about \(Int((Double(days) / 7.0).rounded(.toNearestOrEven))) weeks"
        }
        return "\(days) days"
    }

    private static func dated(_ pages: [AssistSectionPage], dayOfPage: [URL: CalendarDay]) -> [DatedPage] {
        var found: [DatedPage] = []
        for page in pages {
            if let day = dayOfPage[page.fileURL] {
                found.append(DatedPage(title: page.title, day: day))
            }
        }
        return found
    }

    private static func classesWithNoDate(
        _ classPages: [AssistSectionPage], dayOfPage: [URL: CalendarDay]
    ) -> [String] {
        var problems: [String] = []
        for page in classPages where dayOfPage[page.fileURL] == nil {
            problems.append("“\(page.title)” has no date, so it will not sort with the other classes.")
        }
        return problems
    }

    private static func classesSharingADay(_ classes: [DatedPage]) -> [String] {
        var days: [CalendarDay] = []
        var titlesOnDay: [CalendarDay: [String]] = [:]
        for each in classes {
            if titlesOnDay[each.day] == nil {
                days.append(each.day)
            }
            titlesOnDay[each.day, default: []].append("“\(each.title)”")
        }
        var problems: [String] = []
        for day in days {
            let titles: [String] = titlesOnDay[day] ?? []
            if titles.count > 1 {
                problems.append("\(titles.count) classes share \(day.text): \(titles.joined(separator: ", ")).")
            }
        }
        return problems
    }

    /// Only when every class names its unit and day in the course's own word:
    /// otherwise the order meant is not something to guess at.
    private static func classesOutOfOrder(_ classes: [DatedPage], naming: ClassPageNaming) -> [String] {
        var ordered: [(place: UnitDay, page: DatedPage)] = []
        for each in classes {
            guard let place = UnitDay(pageTitle: each.title, naming: naming) else {
                return []
            }
            // After every class of its own unit and day or an earlier one.
            var position: Int = ordered.count
            while position > 0 && comes(place, before: ordered[position - 1].place) {
                position -= 1
            }
            ordered.insert((place: place, page: each), at: position)
        }
        var problems: [String] = []
        for index in ordered.indices.dropFirst() {
            let earlier: DatedPage = ordered[index - 1].page
            let later: DatedPage = ordered[index].page
            if later.day < earlier.day {
                problems.append(
                    "“\(later.title)” (\(later.day.text)) is dated BEFORE “\(earlier.title)” "
                    + "(\(earlier.day.text)), so the classes would appear out of order."
                )
            }
        }
        return problems
    }

    private static func comes(_ first: UnitDay, before second: UnitDay) -> Bool {
        if first.unit != second.unit {
            return first.unit < second.unit
        }
        return first.day < second.day
    }

    /// A page copied for a new lesson whose date was never changed. Held
    /// against EVERY class that links to it: a page used again in June is
    /// rightly dated for the September lesson that introduced it.
    private static func pagesFarFromTheirClasses(
        graph: AssistSectionGraph, classPages: [AssistSectionPage], dayOfPage: [URL: CalendarDay]
    ) -> [String] {
        var classesUsing: [URL: [DatedPage]] = [:]
        for classPage in classPages {
            guard let day = dayOfPage[classPage.fileURL] else {
                continue
            }
            var alreadyCounted: Set<URL> = []
            for target in classPage.linkedTitles {
                guard let page = graph.pageALinkLeadsTo(target), !alreadyCounted.contains(page.fileURL) else {
                    continue
                }
                alreadyCounted.insert(page.fileURL)
                classesUsing[page.fileURL, default: []].append(DatedPage(title: classPage.title, day: day))
            }
        }

        var problems: [String] = []
        for page in graph.pages {
            guard !isIgnored(page), let pageDay = dayOfPage[page.fileURL],
                  let users = classesUsing[page.fileURL] else {
                continue
            }
            var nearest: DatedPage = users[0]
            for user in users where distance(user.day, pageDay) < distance(nearest.day, pageDay) {
                nearest = user
            }
            let days: Int = distance(nearest.day, pageDay)
            if days <= toleranceInDays {
                continue
            }
            let direction: String = pageDay < nearest.day ? "earlier" : "later"
            problems.append(
                "“\(nearest.title)” (\(nearest.day.text)) links to “\(page.title)”, which is dated "
                + "\(pageDay.text) — \(gap(days: days)) \(direction), and no class that links to it falls near "
                + "that date. A page copied for a new lesson whose date was never changed looks like this."
            )
        }
        return problems
    }

    /// Pages the re-date left outside the course's days, as ONE line: fifty
    /// would bury what needs looking at one by one. When the re-date left a
    /// class out, that class may link to the page, so the line speaks of the
    /// classes that moved instead (ruling 350.5).
    private static func pagesOutsideTheCourse(
        graph: AssistSectionGraph, classPages: [AssistSectionPage], dayOfPage: [URL: CalendarDay],
        first: CalendarDay, last: CalendarDay, daysOfTheClassesMoved: [CalendarDay]
    ) -> [String] {
        var classFiles: Set<URL> = []
        for page in classPages {
            classFiles.insert(page.fileURL)
        }
        var left: [String] = []
        for page in graph.pages where !classFiles.contains(page.fileURL) && !isIgnored(page) {
            guard let day = dayOfPage[page.fileURL] else {
                continue
            }
            let isBefore: Bool = day < first && distance(day, first) > toleranceInDays
            let isAfter: Bool = last < day && distance(day, last) > toleranceInDays
            if isBefore || isAfter {
                left.append(page.title)
            }
        }
        if left.isEmpty {
            return []
        }
        let pages: String = left.count == 1 ? "page is" : "pages are"
        let them: String = left.count == 1 ? "it" : "them"
        let more: String = left.count > 3 ? ", …" : ""
        let examples: String = "\(left.prefix(3).joined(separator: ", "))\(more)"

        var place: String = "outside the course (\(first.text) to \(last.text))"
        var reason: String = "No class links to \(them), so nothing moved \(them) with the lessons."
        let someWereLeftOut: Bool = daysOfTheClassesMoved.count < classPages.count
        if someWereLeftOut, let firstMoved = daysOfTheClassesMoved.min(), let lastMoved = daysOfTheClassesMoved.max() {
            if daysOfTheClassesMoved.count > 1 {
                place = "outside the days of the classes that moved (\(firstMoved.text) to \(lastMoved.text))"
                reason = left.count == 1 ? "It did not move with them." : "Those pages did not move with the classes."
            } else if left.count == 1 {
                // Several pages with one class moved have no words of their
                // own yet, so they keep the line above.
                place = "outside the day of the class that moved (\(firstMoved.text))"
                reason = "It did not move with it."
            }
        }
        return [
            "\(left.count) \(pages) still dated \(place) — for example \(examples). \(reason) "
            + "Run check_section to see them all.",
        ]
    }

    /// A folder's landing page and a page to copy from are no teaching
    /// content.
    private static func isIgnored(_ page: AssistSectionPage) -> Bool {
        return page.isFolderIndex || page.title.hasPrefix("_")
    }

    /// How many days apart two days are.
    private static func distance(_ first: CalendarDay, _ second: CalendarDay) -> Int {
        return abs(dayNumber(first) - dayNumber(second))
    }

    /// The day counted from a fixed one, in the calendar every date here is
    /// written in. No time zone: a day is a day.
    private static func dayNumber(_ day: CalendarDay) -> Int {
        // March is counted as month 0, so a leap day is a year's last.
        let year: Int = day.month > 2 ? day.year : day.year - 1
        let month: Int = (day.month + 9) % 12
        let leapDays: Int = year / 4 - year / 100 + year / 400
        return year * 365 + leapDays + (month * 306 + 5) / 10 + day.day
    }
}
