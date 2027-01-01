import Foundation

/// One block of a school's timetable sheet, read into dated class meetings:
/// what `read_timetable` answers from.
///
/// Every school writes these sheets its own way, so only the shape is
/// assumed: a row of labels, and under each label a column of dates, with an
/// optional second column holding the meeting number or the name of a day
/// nobody teaches on. The cases are `assist-cases.json` →
/// `outsideAssistantTools.timetableSheets`, which Windows reads too.
///
/// `SectionScheduleSource` is the other reader: it takes ONE column of dates,
/// which is what a teacher gives the class dates sheet.
nonisolated struct SchoolTimetable: Equatable, Sendable {

    // MARK: - Types

    /// One numbered class meeting.
    struct Meeting: Equatable, Sendable {

        // MARK: - Stored properties

        let number: Int
        let date: CalendarDay
    }

    /// A day the sheet names but nobody teaches on.
    struct NonTeachingDay: Equatable, Sendable {

        // MARK: - Stored properties

        let date: CalendarDay
        let label: String
    }

    enum Problem: LocalizedError, Equatable {
        case noTimetableGiven
        case noSuchFile(String)
        case couldNotRead(String)
        case aWebPage
        case notATimetable
        case noSuchBlock(String, available: [String])
        case datesWrittenDifferently(String, first: String)
        case onlyDaysOff(String)
        case nothingFrom(block: String, firstDay: CalendarDay, first: CalendarDay, last: CalendarDay)

        // MARK: - Computed properties

        var errorDescription: String? {
            switch self {
            case .noTimetableGiven:
                return "No timetable was given."
            case .noSuchFile(let place):
                return "There’s no file at “\(place)”, and it isn’t a web address either."
            case .couldNotRead(let reason):
                return "That timetable couldn’t be fetched: \(reason)"
            case .aWebPage:
                return "That link returned a web page rather than a spreadsheet. If it is a Google Sheet, "
                     + "share it so that anyone with the link can view it."
            case .notATimetable:
                return "That sheet doesn’t look like a timetable — no row of labels with dates underneath was found."
            case .noSuchBlock(let block, let available):
                return "That timetable has no “\(block)”. It has \(available.joined(separator: ", "))."
            case .datesWrittenDifferently(let block, let first):
                return "The dates under “\(block)” aren’t all written the same way, so they can’t be read "
                     + "reliably. The first is “\(first)”."
            case .onlyDaysOff(let block):
                return "“\(block)” has no class meetings in that sheet — only days off."
            case .nothingFrom(let block, let firstDay, let first, let last):
                return "Block \(block) has no class meetings on or after \(firstDay.text). "
                     + "It runs \(first.text) to \(last.text)."
            }
        }
    }

    /// One piece of a way of writing a date.
    private enum Piece {
        case fourDigitYear
        case twoDigitYear
        case monthNumber
        case twoDigitMonth
        case shortMonthName
        case longMonthName
        case day
        case twoDigitDay
        case text(String)
    }

    /// One way a school might write a date. A way is used only if EVERY date
    /// in the column reads under it, which is what settles "05/06".
    private struct Style {

        // MARK: - Stored properties

        let hasYear: Bool
        let patterns: [[Piece]]
    }

    /// A date as written, whose year may be missing.
    private struct WrittenDate {

        // MARK: - Stored properties

        var year: Int?
        var month: Int = 0
        var day: Int = 0
    }

    // MARK: - Stored properties

    let block: String
    let meetings: [Meeting]
    let nonTeachingDays: [NonTeachingDay]

    /// The ways of writing a date, in the order Windows tries them.
    private static let styles: [Style] = [
        Style(hasYear: true, patterns: [
            [.fourDigitYear, .text("-"), .twoDigitMonth, .text("-"), .twoDigitDay],
            [.fourDigitYear, .text("/"), .twoDigitMonth, .text("/"), .twoDigitDay],
            [.fourDigitYear, .text("."), .twoDigitMonth, .text("."), .twoDigitDay],
        ]),
        Style(hasYear: false, patterns: [
            [.shortMonthName, .text("-"), .day], [.shortMonthName, .text(" "), .day],
            [.longMonthName, .text(" "), .day], [.longMonthName, .text("-"), .day],
            [.shortMonthName, .text("."), .day], [.shortMonthName, .text(". "), .day],
        ]),
        Style(hasYear: false, patterns: [
            [.day, .text("-"), .shortMonthName], [.day, .text(" "), .shortMonthName],
            [.day, .text(" "), .longMonthName], [.day, .text("-"), .longMonthName],
        ]),
        Style(hasYear: true, patterns: [
            [.shortMonthName, .text(" "), .day, .text(", "), .fourDigitYear],
            [.longMonthName, .text(" "), .day, .text(", "), .fourDigitYear],
            [.shortMonthName, .text(" "), .day, .text(" "), .fourDigitYear],
            [.longMonthName, .text(" "), .day, .text(" "), .fourDigitYear],
            [.shortMonthName, .text("-"), .day, .text("-"), .fourDigitYear],
        ]),
        Style(hasYear: true, patterns: [
            [.day, .text(" "), .shortMonthName, .text(" "), .fourDigitYear],
            [.day, .text("-"), .shortMonthName, .text("-"), .fourDigitYear],
            [.day, .text(" "), .longMonthName, .text(" "), .fourDigitYear],
        ]),
        Style(hasYear: true, patterns: [
            [.monthNumber, .text("/"), .day, .text("/"), .fourDigitYear],
            [.monthNumber, .text("/"), .day, .text("/"), .twoDigitYear],
            [.monthNumber, .text("-"), .day, .text("-"), .fourDigitYear],
            [.monthNumber, .text("-"), .day, .text("-"), .twoDigitYear],
        ]),
        Style(hasYear: true, patterns: [
            [.day, .text("/"), .monthNumber, .text("/"), .fourDigitYear],
            [.day, .text("/"), .monthNumber, .text("/"), .twoDigitYear],
            [.day, .text("-"), .monthNumber, .text("-"), .fourDigitYear],
            [.day, .text("-"), .monthNumber, .text("-"), .twoDigitYear],
        ]),
        Style(hasYear: false, patterns: [
            [.monthNumber, .text("/"), .day], [.monthNumber, .text("-"), .day],
        ]),
        Style(hasYear: false, patterns: [
            [.day, .text("/"), .monthNumber], [.day, .text("-"), .monthNumber],
        ]),
    ]

    /// Words schools put around a label: "Block F" and "F" are one block.
    private static let wordsAroundALabel: Set<String> = ["BLOCK", "PERIOD", "SECTION", "CLASS", "DAY"]

    // MARK: - Computed properties

    /// The whole answer of `read_timetable`.
    var said: String {
        var lines: [String] = []
        let first: CalendarDay = meetings[0].date
        let last: CalendarDay = meetings[meetings.count - 1].date
        lines.append("Block \(block): \(meetings.count) class meetings, \(first.text) to \(last.text).")
        lines.append("")
        for meeting in meetings {
            var number: String = String(meeting.number)
            while number.count < 3 {
                number = " " + number
            }
            lines.append("  \(number)  \(meeting.date.text)  \(meeting.date.weekdayName.prefix(3))")
        }
        if !nonTeachingDays.isEmpty {
            lines.append("")
            lines.append("Not teaching days — no unit content belongs on these:")
            for day in nonTeachingDays {
                lines.append("       \(day.date.text)  \(day.label)")
            }
        }
        return lines.joined(separator: "\n")
    }

    // MARK: - Functions — getting the sheet

    /// The sheet's text, from a file on this Mac or a link. A Google Sheet is
    /// fetched as the class dates sheet fetches one (`SectionScheduleSource`).
    static func sheetText(
        from source: String, fetch: SectionScheduleSource.Fetch = SectionScheduleSource.networkFetch
    ) async throws -> String {
        let place: String = source.trimmingCharacters(in: .whitespacesAndNewlines)
        if place.isEmpty {
            throw Problem.noTimetableGiven
        }
        let lowercased: String = place.lowercased()
        let isALink: Bool = lowercased.hasPrefix("http://") || lowercased.hasPrefix("https://")

        var body: Data = Data()
        if isALink {
            let isAGoogleSheet: Bool = lowercased.contains("docs.google.com/spreadsheets/")
            var address: URL? = URL(string: place)
            if isAGoogleSheet {
                address = try SectionScheduleSource.csvURL(forGoogleSheetLink: place)
            }
            guard let address else {
                throw Problem.noSuchFile(place)
            }
            do {
                body = try await fetch(address)
            } catch {
                throw Problem.couldNotRead(error.localizedDescription)
            }
            if SectionScheduleSource.looksLikeHTML(body) {
                if isAGoogleSheet {
                    throw SectionScheduleSource.Problem.sheetIsNotShared
                }
                throw Problem.aWebPage
            }
        } else {
            if !FileManager.default.fileExists(atPath: place) {
                throw Problem.noSuchFile(place)
            }
            do {
                body = try Data(contentsOf: URL(fileURLWithPath: place))
            } catch {
                throw Problem.couldNotRead(error.localizedDescription)
            }
        }
        guard let text = SectionScheduleSource.decodedText(from: body) else {
            throw Problem.notATimetable
        }
        return text
    }

    // MARK: - Functions — reading the sheet

    /// Reads one block. `startYear` is the year the school year starts in,
    /// for dates written with none.
    static func read(csv: String, block asked: String, startYear: Int) throws -> SchoolTimetable {
        let rows: [[String]] = self.rows(inCSV: csv)
        let wanted: String = asked.trimmingCharacters(in: .whitespacesAndNewlines)

        // The labels are the row with the most cells standing over a date. A
        // tie goes to the later row: titles and instructions stand above.
        var labelsAt: Int? = nil
        var bestScore: Int = 0
        for index in rows.indices {
            let score: Int = columnsOfDates(under: index, in: rows).count
            if score > 0 && score >= bestScore {
                bestScore = score
                labelsAt = index
            }
        }
        guard let labelsAt else {
            throw Problem.notATimetable
        }

        var available: [String] = []
        var found: Int? = nil
        for column in columnsOfDates(under: labelsAt, in: rows) {
            let label: String = cell(column, of: rows[labelsAt])
            available.append(label)
            if comparable(label) == comparable(wanted) {
                found = column
            }
        }
        guard let column = found else {
            throw Problem.noSuchBlock(wanted, available: available)
        }

        // The block's rows: a date, and whatever stands beside it. There is
        // at least one, since the label was found by the dates under it.
        var written: [String] = []
        var markers: [String] = []
        var isNumbered: Bool = false
        for row in rows[(labelsAt + 1)...] {
            let when: String = cell(column, of: row)
            if !looksLikeADate(when) {
                continue
            }
            let marker: String = cell(column + 1, of: row)
            written.append(when)
            markers.append(marker)
            if meetingNumber(marker) != nil {
                isNumbered = true
            }
        }
        guard let dates = days(writtenAs: written, startYear: startYear) else {
            throw Problem.datesWrittenDifferently(wanted, first: written[0])
        }

        var meetings: [Meeting] = []
        var daysOff: [NonTeachingDay] = []
        for (index, date) in dates.enumerated() {
            if !isNumbered {
                meetings.append(Meeting(number: meetings.count + 1, date: date))
            } else if let number = meetingNumber(markers[index]) {
                meetings.append(Meeting(number: number, date: date))
            } else if !markers[index].isEmpty {
                daysOff.append(NonTeachingDay(date: date, label: markers[index]))
            }
        }
        if meetings.isEmpty {
            throw Problem.onlyDaysOff(wanted)
        }
        return SchoolTimetable(
            block: cell(column, of: rows[labelsAt]), meetings: meetings, nonTeachingDays: daysOff
        )
    }

    /// The same block from a first day of class on: a block runs all year, a
    /// section does not. Meetings keep the sheet's own numbers.
    func from(_ firstDay: CalendarDay) throws -> SchoolTimetable {
        var kept: [Meeting] = []
        for meeting in meetings where meeting.date >= firstDay {
            kept.append(meeting)
        }
        if kept.isEmpty {
            throw Problem.nothingFrom(
                block: block, firstDay: firstDay,
                first: meetings[0].date, last: meetings[meetings.count - 1].date
            )
        }
        var daysOff: [NonTeachingDay] = []
        for day in nonTeachingDays where day.date >= firstDay {
            daysOff.append(day)
        }
        return SchoolTimetable(block: block, meetings: kept, nonTeachingDays: daysOff)
    }

    // MARK: - Functions — cells

    /// The columns of a row whose label has a date within three rows under it.
    private static func columnsOfDates(under index: Int, in rows: [[String]]) -> [Int] {
        var columns: [Int] = []
        let labels: [String] = rows[index]
        for column in labels.indices {
            let label: String = cell(column, of: labels)
            if label.isEmpty || looksLikeADate(label) {
                continue
            }
            var below: Int = index + 1
            while below < rows.count && below <= index + 3 {
                if looksLikeADate(cell(column, of: rows[below])) {
                    columns.append(column)
                    break
                }
                below += 1
            }
        }
        return columns
    }

    private static func cell(_ column: Int, of row: [String]) -> String {
        if column >= row.count {
            return ""
        }
        return row[column].trimmingCharacters(in: .whitespacesAndNewlines)
    }

    private static func meetingNumber(_ marker: String) -> Int? {
        for character in marker where !character.isASCII || !character.isNumber {
            return nil
        }
        return Int(marker)
    }

    /// A label without the words schools put around it, letters and digits only.
    private static func comparable(_ label: String) -> String {
        var words: [String] = []
        var current: String = ""
        for character in label.uppercased() {
            if character.isASCII && (character.isLetter || character.isNumber) {
                current.append(character)
            } else {
                words.append(current)
                current = ""
            }
        }
        words.append(current)
        var result: String = ""
        for word in words where !wordsAroundALabel.contains(word) {
            result += word
        }
        return result
    }

    /// Rows and cells, with quoted cells that may hold commas and new lines.
    private static func rows(inCSV text: String) -> [[String]] {
        var rows: [[String]] = []
        var row: [String] = []
        var field: String = ""
        var isInsideQuotes: Bool = false
        let plain: String = text.replacingOccurrences(of: "\r\n", with: "\n")
        for character in plain {
            // A doubled quote inside a quoted cell closes and opens it again;
            // no label or date holds one.
            if character == "\"" {
                isInsideQuotes.toggle()
            } else if character == "," && !isInsideQuotes {
                row.append(field)
                field = ""
            } else if character == "\n" && !isInsideQuotes {
                row.append(field)
                field = ""
                rows.append(row)
                row = []
            } else {
                field.append(character)
            }
        }
        row.append(field)
        rows.append(row)
        return rows
    }

    // MARK: - Functions — dates

    private static func looksLikeADate(_ text: String) -> Bool {
        if text.isEmpty || text.count > 30 {
            return false
        }
        for style in styles where date(text, in: style) != nil {
            return true
        }
        return false
    }

    /// The whole column under one way of writing dates. Of the ways that read
    /// every date, the one crossing the fewest new years wins.
    private static func days(writtenAs column: [String], startYear: Int) -> [CalendarDay]? {
        var best: [CalendarDay]? = nil
        var fewestNewYears: Int = Int.max
        for style in styles {
            var read: [CalendarDay] = []
            var year: Int = startYear
            var previousMonth: Int = 0
            var newYears: Int = 0
            for text in column {
                guard let written = date(text, in: style) else {
                    break
                }
                if !style.hasYear {
                    if written.month < previousMonth {
                        year += 1
                        newYears += 1
                    }
                    previousMonth = written.month
                }
                guard let day = CalendarDay(year: written.year ?? year, month: written.month, day: written.day) else {
                    break
                }
                read.append(day)
            }
            if read.count == column.count && newYears < fewestNewYears {
                fewestNewYears = newYears
                best = read
            }
        }
        return best
    }

    private static func date(_ text: String, in style: Style) -> WrittenDate? {
        for pattern in style.patterns {
            guard let written = date(text, matching: pattern) else {
                continue
            }
            // A leap year stands in for a missing one, so 29 February reads.
            if CalendarDay(year: written.year ?? 2028, month: written.month, day: written.day) != nil {
                return written
            }
        }
        return nil
    }

    private static func date(_ text: String, matching pattern: [Piece]) -> WrittenDate? {
        var rest: Substring = text.lowercased()[...]
        var written: WrittenDate = WrittenDate()
        for piece in pattern {
            switch piece {
            case .fourDigitYear:
                guard let year = takeNumber(from: &rest, atLeast: 4, atMost: 4) else {
                    return nil
                }
                written.year = year
            case .twoDigitYear:
                guard let year = takeNumber(from: &rest, atLeast: 2, atMost: 2) else {
                    return nil
                }
                written.year = 2000 + year
            case .monthNumber:
                guard let month = takeNumber(from: &rest, atLeast: 1, atMost: 2) else {
                    return nil
                }
                written.month = month
            case .twoDigitMonth:
                guard let month = takeNumber(from: &rest, atLeast: 2, atMost: 2) else {
                    return nil
                }
                written.month = month
            case .day:
                guard let day = takeNumber(from: &rest, atLeast: 1, atMost: 2) else {
                    return nil
                }
                written.day = day
            case .twoDigitDay:
                guard let day = takeNumber(from: &rest, atLeast: 2, atMost: 2) else {
                    return nil
                }
                written.day = day
            case .shortMonthName:
                guard let month = takeMonth(from: &rest, isShortened: true) else {
                    return nil
                }
                written.month = month
            case .longMonthName:
                guard let month = takeMonth(from: &rest, isShortened: false) else {
                    return nil
                }
                written.month = month
            case .text(let expected):
                if !rest.hasPrefix(expected) {
                    return nil
                }
                rest = rest.dropFirst(expected.count)
            }
        }
        return rest.isEmpty ? written : nil
    }

    private static func takeNumber(from rest: inout Substring, atLeast: Int, atMost: Int) -> Int? {
        var digits: String = ""
        for character in rest {
            if digits.count == atMost || !character.isASCII || !character.isNumber {
                break
            }
            digits.append(character)
        }
        if digits.count < atLeast {
            return nil
        }
        rest = rest.dropFirst(digits.count)
        return Int(digits)
    }

    private static func takeMonth(from rest: inout Substring, isShortened: Bool) -> Int? {
        for (index, name) in SectionScheduleSource.monthNames.enumerated() {
            let expected: String = isShortened ? String(name.prefix(3)) : name
            if rest.hasPrefix(expected) {
                rest = rest.dropFirst(expected.count)
                return index + 1
            }
        }
        return nil
    }
}
