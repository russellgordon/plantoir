import Foundation

/// The address the "Add your GitHub token" sheet's link opens, with the form
/// filled in (#669: `contracts/shared-rules.json` -> `githubPages.token.link`).
nonisolated enum GitHubTokenLink {

    // MARK: - Stored properties

    /// GitHub's page for a new token.
    static let base: String = "https://github.com/settings/personal-access-tokens/new"

    /// A token is made to last at least this many days.
    static let fewestDays: Int = 60

    // MARK: - Functions

    /// The days from today to the end date: the next 31 July that is at least
    /// 60 days away. A token made in June, July or August belongs to the
    /// school year about to start.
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
                return days
            }
        }
        return nil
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
