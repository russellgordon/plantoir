import Foundation

/// The one mark a section's row in the sidebar shows (#1089, ruling 127):
/// `contracts/app-rules.json` → `sidebarRowMarks`.
///
/// Worked out from facts and nothing else, so no mark can be left behind by
/// a deploy that failed or a window that closed: when the fact goes, the
/// mark goes.
nonisolated enum SectionRowMark: Equatable, Sendable {

    // MARK: - Cases

    /// A spinner: a deploy of the section is running.
    case deploying

    /// The same spinner: its preview is being built.
    case buildingThePreview

    /// A checkmark: a deploy finished then, and nobody has been back.
    case deployed(Date)

    /// A deploy set for later did not get through: the red mark when it
    /// failed, the warning when Plantoir did not start it (ruling 278.2).
    case deployStopped(failed: Bool)

    /// Glasses: its preview is built and open.
    case previewOpen

    /// The warning: its last build found problems.
    case problems

    /// A clock: a deploy is set for then.
    case setForLater(Date)

    // MARK: - Types

    /// What is happening to a section, however it was started.
    struct Facts: Equatable, Sendable {

        // MARK: - Stored properties

        var deploying: Bool = false

        var buildingThePreview: Bool = false

        var previewOpen: Bool = false

        /// When the section last deployed everywhere it goes, from its stamp.
        var deployedAt: Date?

        /// Whether the course is kept for reference. It is never deployed: a
        /// stamp in its folder is the original's, copied with it.
        var keptForReference: Bool = false

        /// The latest deploy a teacher has seen the section after.
        var seenDeployAt: Date?

        /// When a deploy set for later did not get through, while that still
        /// needs attention.
        var deployStoppedAt: Date?

        /// Whether that deploy failed, rather than was never started.
        var stoppedDeployFailed: Bool = false

        var problems: Bool = false

        var setForLater: Date?

        // MARK: - Computed properties

        /// The finished deploy nobody has seen yet, or nil.
        var unseenDeployAt: Date? {
            guard let deployedAt, !keptForReference else {
                return nil
            }
            if let seenDeployAt, deployedAt <= seenDeployAt {
                return nil
            }
            return deployedAt
        }
    }

    // MARK: - Computed properties

    /// The contract's name for the mark.
    var name: String {
        switch self {
        case .deploying:
            return "deploying"
        case .buildingThePreview:
            return "buildingThePreview"
        case .deployed:
            return "deployed"
        case .deployStopped:
            return "deployStopped"
        case .previewOpen:
            return "previewOpen"
        case .problems:
            return "problems"
        case .setForLater:
            return "setForLater"
        }
    }

    /// Whether the mark is the spinner.
    var isWork: Bool {
        return self == .deploying || self == .buildingThePreview
    }

    // MARK: - Functions

    /// The one mark the row shows, or nil for none: the order is the rule.
    static func mark(for facts: Facts) -> SectionRowMark? {
        if facts.deploying {
            return .deploying
        }
        if facts.buildingThePreview {
            return .buildingThePreview
        }
        // The newer of the two is the news, and a failure wins a tie.
        if let finishedAt = facts.unseenDeployAt {
            if let stoppedAt = facts.deployStoppedAt, stoppedAt >= finishedAt {
                return .deployStopped(failed: facts.stoppedDeployFailed)
            }
            return .deployed(finishedAt)
        }
        if facts.deployStoppedAt != nil {
            return .deployStopped(failed: facts.stoppedDeployFailed)
        }
        if facts.previewOpen {
            return .previewOpen
        }
        if facts.problems {
            return .problems
        }
        if let when = facts.setForLater {
            return .setForLater(when)
        }
        return nil
    }

    /// The spinner a course's own row shows for its sections, or nil: only
    /// while they are folded away.
    static func courseMark(isFolded: Bool, sections: [SectionRowMark?]) -> SectionRowMark? {
        if !isFolded {
            return nil
        }
        var found: SectionRowMark?
        for mark in sections {
            if mark == .deploying {
                return .deploying
            }
            if mark == .buildingThePreview {
                found = .buildingThePreview
            }
        }
        return found
    }
}

/// What the marks of #1089 say, to the pointer and to VoiceOver:
/// `sidebarRowMarks.words`.
nonisolated enum SectionRowMarkWording {

    // MARK: - Stored properties

    static let deploying: String = "Deploying"
    static let buildingThePreview: String = "Building the preview"
    static let previewOpen: String = "Preview is open"
    static let deployedToday: String = "Deployed at {time}"
    static let deployedOnAnotherDay: String = "Deployed on {day} at {time}"
    static let deployFailed: String = "A deploy that was set to happen on its own failed. Open this section to see what happened."
    static let deployNotStarted: String = "A deploy that was set to happen on its own was not started. Open this section to see why."

    // MARK: - Functions

    /// The checkmark's words: the day only when it was not today.
    static func deployed(
        at moment: Date, now: Date, calendar: Calendar = Calendar.current, locale: Locale = Locale.current
    ) -> String {
        let time: String = ScheduledDeploy.timeText(moment, locale: locale)
        if calendar.isDate(moment, inSameDayAs: now) {
            return deployedToday.replacingOccurrences(of: "{time}", with: time)
        }
        let formatter: DateFormatter = DateFormatter()
        formatter.locale = locale
        formatter.setLocalizedDateFormatFromTemplate("dMMMM")
        return deployedOnAnotherDay
            .replacingOccurrences(of: "{day}", with: formatter.string(from: moment))
            .replacingOccurrences(of: "{time}", with: time)
    }

    /// The spinner's words.
    static func work(_ mark: SectionRowMark) -> String {
        if mark == .deploying {
            return deploying
        }
        return buildingThePreview
    }
}
