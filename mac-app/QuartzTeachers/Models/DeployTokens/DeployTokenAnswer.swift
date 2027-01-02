import Foundation

/// Which host a deploy token is for (#696), GitHub Pages included (#669).
nonisolated enum DeployTokenDestination: String, CaseIterable, Equatable {

    case netlify
    case cloudflare
    case github

    // MARK: - Computed properties

    /// The host's name as a teacher reads it, in the sentences.
    nonisolated var serviceName: String {
        switch self {
        case .netlify:
            return "Netlify"
        case .cloudflare:
            return "Cloudflare"
        case .github:
            return "GitHub"
        }
    }

    /// The deploy target this service is, as a course's settings name it.
    nonisolated var deployTargetType: String {
        switch self {
        case .netlify:
            return "netlify"
        case .cloudflare:
            return "cloudflare_pages"
        case .github:
            return "github_pages"
        }
    }

    /// What the launcher's `--target` is given.
    nonisolated var launcherTarget: String {
        return rawValue
    }

    /// The services that say when a token ends. Netlify does not.
    nonisolated static let thatSayWhenATokenEnds: [DeployTokenDestination] = [.cloudflare, .github]

    /// The steps the Change Token sheet shows: the deploy's own, one source.
    @MainActor var credentialRequest: CredentialRequest {
        switch self {
        case .netlify:
            return CredentialRequest.netlifyToken
        case .cloudflare:
            return CredentialRequest.cloudflareToken
        case .github:
            return CredentialRequest.githubToken
        }
    }
}

/// What `deploy.sh --token …` answered: one line of JSON in the shape
/// `contracts/shared-rules.json` → `deployTokens.answerShape` names.
nonisolated struct DeployTokenAnswer: Equatable, Decodable {

    // MARK: - Stored properties

    var saved: Bool
    var answer: String
    var endsOn: String?
    var problem: String?
    var unreachable: [String]

    /// The class websites that gave no usable answer, beside the problem
    /// `sitesNotChecked` only (#925).
    var unchecked: [String] = []

    /// The answer word the app gives a launcher that could not be run, or
    /// answered in another shape (`answerShape.fields.answer`). The launcher
    /// never prints it; it has its own sentences, because nothing is known
    /// about the token then (review M2).
    nonisolated static let notAnsweredWord: String = "notAnswered"

    /// The answer of `--token saved` when there is one (#1129): nobody was
    /// asked whether it works.
    nonisolated static let notCheckedWord: String = "notChecked"

    /// What such a launcher is read as: not answered, nothing saved.
    nonisolated static let notAnswered: DeployTokenAnswer = DeployTokenAnswer(
        saved: false, answer: notAnsweredWord, endsOn: nil, problem: nil, unreachable: []
    )

    // MARK: - Functions

    /// The answer in a launcher's output, or nil when there is none: the last
    /// line that is a JSON object of the right shape. Anything else the
    /// launcher printed (a refusal of an argument, say) is ignored here and
    /// shown as "could not be checked".
    nonisolated static func parse(_ output: String) -> DeployTokenAnswer? {
        var found: DeployTokenAnswer? = nil
        for line in output.split(separator: "\n") {
            let trimmed: String = line.trimmingCharacters(in: .whitespaces)
            if !trimmed.hasPrefix("{") {
                continue
            }
            guard let data = trimmed.data(using: .utf8) else {
                continue
            }
            if let decoded = try? JSONDecoder().decode(DeployTokenAnswer.self, from: data) {
                found = decoded
            }
        }
        return found
    }
}

/// When a token ends, read the way `deployTokens.endDate.rule` says: the
/// instant the service gave, shown as that instant's date in the Mac's time
/// zone, with a warning when it is under 30 days away (#696, first ruling).
nonisolated enum DeployTokenEndDate {

    // MARK: - Stored properties

    /// Under this many days away is a warning; exactly this many is not.
    nonisolated static let warningDays: Int = 30

    enum State: String, Equatable {
        case none
        case ends
        case endsSoon
        case ended
    }

    struct Reading: Equatable {
        var state: State
        var endDate: Date?
        /// The end date's calendar date in the time zone, as yyyy-MM-dd.
        var localDate: String?
        /// Whole calendar days from today to the end date; nil when there is
        /// no end date or it has passed.
        var daysLeft: Int?
    }

    // MARK: - Functions

    /// The instant an end date names, or nil when it is not an ISO 8601
    /// date and time with seconds and a zone (`endDate.reading.rule`).
    nonisolated static func instant(from text: String?) -> Date? {
        guard let text, !text.isEmpty else {
            return nil
        }
        let plain: ISO8601DateFormatter = ISO8601DateFormatter()
        plain.formatOptions = [.withInternetDateTime]
        if let date = plain.date(from: text) {
            return date
        }
        let fractional: ISO8601DateFormatter = ISO8601DateFormatter()
        fractional.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
        return fractional.date(from: text)
    }

    /// The reading of an end date at a moment, in a time zone.
    nonisolated static func reading(endsOn: String?, now: Date, timeZone: TimeZone) -> Reading {
        guard let endDate = instant(from: endsOn) else {
            return Reading(state: .none, endDate: nil, localDate: nil, daysLeft: nil)
        }
        var calendar: Calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = timeZone
        let parts: DateComponents = calendar.dateComponents([.year, .month, .day], from: endDate)
        let localDate: String = String(
            format: "%04d-%02d-%02d", parts.year ?? 0, parts.month ?? 0, parts.day ?? 0
        )
        if endDate <= now {
            return Reading(state: .ended, endDate: endDate, localDate: localDate, daysLeft: nil)
        }
        let today: Date = calendar.startOfDay(for: now)
        let lastDay: Date = calendar.startOfDay(for: endDate)
        let days: Int = calendar.dateComponents([.day], from: today, to: lastDay).day ?? 0
        let state: State = days < warningDays ? .endsSoon : .ends
        return Reading(state: state, endDate: endDate, localDate: localDate, daysLeft: days)
    }
}

/// The end date a deploy to Cloudflare or GitHub said its token has, read from
/// `deploy.sh`'s `PLANTOIR_TOKEN_ENDS:` line (`deployTokens.endDate.marker`)
/// and kept so the section's Deploy screen can warn without asking
/// the service each time it opens (review MUST 2). One date for each service.
nonisolated enum DeployTokenEndReport {

    // MARK: - Stored properties

    nonisolated static let markerPrefix: String = "PLANTOIR_TOKEN_ENDS:"

    /// What read the end date, for the trail line (`deployTokens.trail.lines`).
    enum Source: String {
        case settings = "sourceSettings"
        case deploy = "sourceDeploy"
        case scheduledDeploy = "sourceScheduledDeploy"
    }

    // MARK: - Functions

    /// What a deploy's output said about the token's end date.
    enum Said: Equatable {
        /// The token ends then, or has no end date (nil).
        case endsOn(String?)
        /// The saved token was refused and cleared (#926).
        case cleared
    }

    /// The last report about a service's token in a stretch of output, or nil
    /// when it says nothing in the marker's exact shape.
    nonisolated static func said(in text: String, about destination: DeployTokenDestination) -> Said? {
        if !DeployTokenDestination.thatSayWhenATokenEnds.contains(destination) {
            return nil
        }
        var found: Said? = nil
        for line in text.split(separator: "\n") {
            guard let prefixRange = line.range(of: markerPrefix) else {
                continue
            }
            var words: [String] = []
            for word in line[prefixRange.upperBound...].split(separator: " ", omittingEmptySubsequences: true) {
                words.append(String(word).trimmingCharacters(in: .whitespacesAndNewlines))
            }
            guard words.count == 2, words[0] == destination.launcherTarget else {
                continue
            }
            if words[1] == "none" {
                found = .endsOn(nil)
            } else if words[1] == "cleared" {
                found = .cleared
            } else if DeployTokenEndDate.instant(from: words[1]) != nil {
                found = .endsOn(words[1])
            }
        }
        return found
    }

    /// Keeps what a stretch of a deploy's output said, if it said anything.
    /// `source` says which kind of deploy, for the trail.
    nonisolated static func remember(from text: String, source: Source) {
        for destination in DeployTokenDestination.thatSayWhenATokenEnds {
            guard let said = said(in: text, about: destination) else {
                continue
            }
            Task { @MainActor in
                keep(said, for: destination, source: source, in: AppSettings.shared)
            }
        }
    }

    /// Keeps a report. A cleared token takes its date with it, with no trail
    /// line: there is no token left to have an end date (#926).
    @MainActor
    static func keep(
        _ said: Said, for destination: DeployTokenDestination, source: Source, in settings: AppSettings
    ) {
        switch said {
        case .endsOn(let endsOn):
            keep(endsOn: endsOn, for: destination, source: source, in: settings)
        case .cleared:
            write("", for: destination, in: settings)
        }
    }

    /// The end date kept for a service's token, or empty for none.
    @MainActor
    static func kept(for destination: DeployTokenDestination, in settings: AppSettings) -> String {
        switch destination {
        case .cloudflare:
            return settings.cloudflareTokenEndsOn
        case .github:
            return settings.githubTokenEndsOn
        case .netlify:
            return ""
        }
    }

    /// Keeps an end date, or empty for none, and writes nothing on the trail.
    @MainActor
    static func write(_ endsOn: String, for destination: DeployTokenDestination, in settings: AppSettings) {
        switch destination {
        case .cloudflare:
            settings.cloudflareTokenEndsOn = endsOn
        case .github:
            settings.githubTokenEndsOn = endsOn
        case .netlify:
            return
        }
    }

    /// Keeps an end date the app read (nil for a token with none), and
    /// writes one trail line when the kept date CHANGES (review I4), so a
    /// report about a warning or a stopped deploy can say what date Plantoir
    /// held, when it learned it and from where. Never the token.
    @MainActor
    static func keep(
        endsOn: String?, for destination: DeployTokenDestination, source: Source, in settings: AppSettings
    ) {
        let read: String = endsOn ?? ""
        if kept(for: destination, in: settings) == read {
            return
        }
        write(read, for: destination, in: settings)
        ActivityTrail.note(
            .deployTokenEndDateLearned, trailLine(endsOn: endsOn, for: destination, source: source)
        )
    }

    /// The trail line for a newly kept end date.
    nonisolated static func trailLine(
        endsOn: String?, for destination: DeployTokenDestination, source: Source
    ) -> String {
        let service: String = destination.serviceName
        let sourceWords: String = DeployTokenPanel.trailLines[source.rawValue] ?? ""
        if let endsOn, !endsOn.isEmpty {
            let sentence: String = DeployTokenPanel.trailLines["endDateLearned"] ?? ""
            return DeployTokenWording.filled(sentence, ["service": service, "date": endsOn, "source": sourceWords])
        }
        let sentence: String = DeployTokenPanel.trailLines["endDateNone"] ?? ""
        return DeployTokenWording.filled(sentence, ["service": service, "source": sourceWords])
    }
}
