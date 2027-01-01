import Foundation

/// What `list_recent_changes` says: the conversation's own list of changes,
/// newest first. The sentences are `assist-cases.json` →
/// `outsideAssistantTools.recentChanges`, the same on both computers.
nonisolated enum AssistRecentChanges {

    // MARK: - Types

    /// One change, as the list shows it.
    struct Entry: Equatable, Sendable {

        // MARK: - Stored properties

        /// The time it was made, as HH:MM.
        let time: String

        /// What was done, with its course and section.
        let description: String

        let fileCount: Int
    }

    // MARK: - Stored properties

    static let none: String = "This conversation hasn’t changed anything yet."

    /// Never a tool's name: a teacher reads this sentence.
    static let theNewestCanBeTakenBack: String = "The most recent one can be taken back — say “undo that”."

    // MARK: - Functions

    /// The whole answer. `entries` are oldest first, as the history keeps them.
    static func said(_ entries: [Entry]) -> String {
        if entries.isEmpty {
            return none
        }
        var lines: [String] = []
        for entry in entries.reversed() {
            let lead: String = lines.isEmpty ? "most recent: " : "             "
            let files: String = entry.fileCount == 1 ? "1 file" : "\(entry.fileCount) files"
            lines.append("\(lead)\(entry.time) — \(entry.description) (\(files))")
        }
        lines.append("")
        lines.append(theNewestCanBeTakenBack)
        return lines.joined(separator: "\n")
    }

    /// A moment as the clock on this Mac reads it, in 24-hour time.
    static func clockTime(of moment: Date, timeZone: TimeZone = TimeZone.current) -> String {
        var calendar: Calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = timeZone
        let parts: DateComponents = calendar.dateComponents([.hour, .minute], from: moment)
        return String(format: "%02d:%02d", parts.hour ?? 0, parts.minute ?? 0)
    }
}
