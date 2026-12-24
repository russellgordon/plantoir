import Foundation

/// The first scheduled deploy after an update takes longer, because the
/// website builder is built again for the new version (#836). What the
/// teacher is told about it, and when: `contracts/shared-rules.json` →
/// `firstScheduledDeployAfterAnUpdate`.
///
/// The folder's own tools are not asked about. The run brings them up to this
/// Plantoir's before it starts (`ScheduledRunFolderRefresh`), so the builder
/// it will use is the one for the recipe this app carries, and whether that
/// one is on this Mac is `BuilderWarmUp.readiness`.
nonisolated enum LongerScheduledDeploy {

    // MARK: - Types

    /// Whether the section has a deploy set (`facts.deployIsSet`).
    enum DeployIsSet: String, Sendable {
        case no
        case later
        /// A job is there and its moment has come: a run at work, or one
        /// about to clear itself away.
        case itsMomentHasCome
    }

    /// Which line stands above the section's website.
    enum Line: String, Sendable {
        case nothing
        case before
        case gettingReady
        case couldNotFinish
        case whileItRuns
    }

    // MARK: - Stored properties

    /// The words, word for word the contract's `wording`.
    static let before: String =
        "The next scheduled deploy will take up to two minutes longer, because Plantoir was updated."
    static let getReadyNowButton: String = "Get Ready Now"
    static let gettingReady: String = "Getting ready for the next scheduled deploy…"
    static let couldNotFinish: String = "Plantoir could not finish getting ready."
    static let couldNotFinishWhatToDo: String =
        "Check that this computer is online, then try again. The scheduled deploy will still run."
    static let tryAgainButton: String = "Try Again"
    static let whileItRuns: String =
        "Getting the website builder ready for this version of Plantoir. The scheduled deploy will continue when it is done."
    static let afterwards: String = "It took {time} longer because Plantoir had been updated."

    /// What each launcher prints after it built the website builder.
    static let builtMarkerPrefix: String = "PLANTOIR_BUILDER_BUILT:"

    /// Less than this is not worth telling anybody.
    static let leastSecondsWorthSaying: Double = 10

    // MARK: - Functions

    /// The rule (`cases`).
    static func line(
        deployIsSet: DeployIsSet,
        anotherProgramIsDeployingTheSection: Bool,
        builder: BuilderWarmUp.Readiness
    ) -> Line {
        if builder == .ready || builder == .notKnownYet {
            return .nothing
        }
        switch deployIsSet {
        case .no:
            return .nothing
        case .itsMomentHasCome:
            return anotherProgramIsDeployingTheSection ? .whileItRuns : .nothing
        case .later:
            switch builder {
            case .notReady:
                return .before
            case .gettingReadyForTheTeacher:
                return .gettingReady
            case .couldNotFinish:
                return .couldNotFinish
            case .gettingReadyByItself, .ready, .notKnownYet:
                return .nothing
            }
        }
    }

    /// Whether this section has a deploy set in this working folder.
    static func deployIsSet(
        courseCode: String, sectionNumber: Int, inWorkingFolder workingFolderURL: URL, now: Date = Date()
    ) -> DeployIsSet {
        var answer: DeployIsSet = .no
        for agent in ScheduledDeploy.agents(
            inWorkingFolder: workingFolderURL, courseCode: courseCode, sectionNumber: sectionNumber
        ) {
            guard let moment = agent.scheduledFor else {
                continue
            }
            if moment > now {
                return .later
            }
            answer = .itsMomentHasCome
        }
        return answer
    }

    /// How long getting ready took, from what the run measured: its copy of
    /// the tools, when it changed anything, and each building of the website
    /// builder its log tells of.
    static func secondsLonger(toolsCopy report: ScheduledRunFolderRefresh.Report?, log: String) -> Double {
        var seconds: Double = 0
        if let report, report.tools.changed > 0 || !report.launchersRefreshed.isEmpty {
            seconds += report.seconds
        }
        for line in log.components(separatedBy: .newlines) {
            guard let marker = line.range(of: builtMarkerPrefix) else {
                continue
            }
            let number: String = line[marker.upperBound...].trimmingCharacters(in: .whitespaces)
            if let built = Int(number), built > 0 {
                seconds += Double(built)
            }
        }
        return seconds
    }

    /// The time in the sentence, rounded down so it never says more than was
    /// measured, or nil when it is too short to mention (`theTime.cases`).
    static func timeWords(seconds: Double) -> String? {
        if seconds < leastSecondsWorthSaying {
            return nil
        }
        if seconds < 60 {
            return "\(Int(seconds)) seconds"
        }
        let minutes: Int = Int(seconds) / 60
        if minutes == 1 {
            return "1 minute"
        }
        return "\(minutes) minutes"
    }

    /// The sentence a finished run's notice ends with, or nil.
    static func afterwardsSentence(for outcome: ScheduledPublishOutcome.Stopped) -> String? {
        guard outcome.kind == .succeeded, let seconds = outcome.secondsLonger,
              let time = timeWords(seconds: Double(seconds)) else {
            return nil
        }
        return afterwards.replacingOccurrences(of: "{time}", with: time)
    }
}
