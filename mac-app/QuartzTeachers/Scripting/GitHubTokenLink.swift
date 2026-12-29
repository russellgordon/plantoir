import Foundation

/// The address the "Add your GitHub token" sheet's link opens, with the form
/// filled in (#669: `contracts/shared-rules.json` -> `githubPages.token.link`).
nonisolated enum GitHubTokenLink {

    // MARK: - Stored properties

    /// GitHub's page for a new token.
    static let base: String = "https://github.com/settings/personal-access-tokens/new"

    /// A token is made to last at least this many days.
    static let fewestDays: Int = 60

    /// GitHub makes no token that lasts longer.
    static let mostDays: Int = 366

    // MARK: - Functions

    /// The days from today to the end date: the next 31 July that is at least
    /// 60 days away, or 366 days from now when that comes first (ruling
    /// 304.6). A token made in June, July or August belongs to the school
    /// year about to start.
    static func daysUntilTheEndDate(from today: Date, calendar: Calendar) -> Int? {
        let startOfToday: Date = calendar.startOfDay(for: today)
        let thisYear: Int = calendar.component(.year, from: startOfToday)
        for year in [thisYear, thisYear + 1] {
            let lastDayOfJuly: DateComponents = DateComponents(year: year, month: 7, day: 31)
            guard let endDate = calendar.date(from: lastDayOfJuly) else {
                continue
            }
            guard let days = calendar.dateComponents([.day], from: startOfToday, to: endDate).day else {
                continue
            }
            if days >= fewestDays {
                return min(days, mostDays)
            }
        }
        return nil
    }

    /// Whether the end date falls in June, which is before the last classes:
    /// so for a token made in June, from the 2nd on (ruling 304.6).
    static func endsInJune(from today: Date, calendar: Calendar) -> Bool {
        guard let days = daysUntilTheEndDate(from: today, calendar: calendar),
              let endDate = calendar.date(byAdding: .day, value: days, to: calendar.startOfDay(for: today)) else {
            return false
        }
        return calendar.component(.month, from: endDate) == 6
    }

    /// The whole address, or GitHub's page with nothing about the date when
    /// the days cannot be worked out.
    static func address(today: Date, calendar: Calendar) -> URL? {
        var parameters: [String] = ["name=Class%20websites"]
        if let days = daysUntilTheEndDate(from: today, calendar: calendar) {
            parameters.append("expires_in=\(days)")
        }
        parameters.append("administration=write")
        parameters.append("contents=write")
        parameters.append("pages=write")
        return URL(string: base + "?" + parameters.joined(separator: "&"))
    }
}
