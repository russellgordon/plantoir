import Foundation

/// Which tip, if any, shows now (#851): plain functions over the facts of
/// `contracts/shared-rules.json` → `tips`. The only place that decides
/// whether a tip comes. It is never asked whether one may stay: showing a tip
/// marks it seen, so the answer is none from the next moment.
nonisolated enum TipRules {

    // MARK: - Types

    /// `tips.facts`.
    nonisolated struct Facts: Equatable, Sendable {

        // MARK: - Stored properties

        /// The switch in Settings.
        var tipsAreOn: Bool
        /// A run made by a test or for pictures, which shows no tip.
        var heldForThisRun: Bool
        /// The first version of Plantoir this teacher used.
        var firstRelease: String
        /// The version running now.
        var runningRelease: String
        /// Whole hours since a tip was last shown, or nil when none has been.
        var hoursSinceLastTip: Int?
        /// The ids of the tips already shown.
        var seen: [String]
        /// The tips whose place is on screen now and can be used.
        var placesReady: Set<PlantoirTip>
        /// The ids of the tips whose feature the teacher has used.
        var used: [String]
    }

    /// A version's feature release, its first two numbers: 2.0.0 and 2.0.4
    /// are both 2.0, and "1.9.3 (3120)" is 1.9.
    nonisolated struct FeatureRelease: Equatable, Sendable {

        // MARK: - Stored properties

        let major: Int
        let minor: Int

        // MARK: - Initializer

        init(major: Int, minor: Int) {
            self.major = major
            self.minor = minor
        }

        /// Nil when the words do not start with two numbers.
        init?(version: String) {
            let beforeTheBuild: String = version.components(separatedBy: " ")[0]
            let parts: [String] = beforeTheBuild.components(separatedBy: ".")
            guard parts.count >= 2, let major = Int(parts[0]), let minor = Int(parts[1]) else {
                return nil
            }
            self.major = major
            self.minor = minor
        }

        // MARK: - Functions

        func isEarlier(than other: FeatureRelease) -> Bool {
            if major != other.major {
                return major < other.major
            }
            return minor < other.minor
        }
    }

    /// How a tip that was showing went. Turning tips off and Show Tips Again
    /// take one away too, and nothing follows them.
    nonisolated enum Going: Sendable {
        /// Its close button, or Escape.
        case closed
        /// Its own button.
        case itsButton
        /// The teacher used the feature it is about (237.3).
        case used
        /// What it was beside is no longer on screen.
        case placeGone
    }

    // MARK: - Stored properties

    /// The release whose new features the `earlier` tips are about.
    static let release: FeatureRelease = FeatureRelease(major: 2, minor: 0)

    /// "No more than one a day": a day is 24 hours.
    static let hoursBetweenTips: Int = 24

    /// Asks for tips in a run that would otherwise show none. For tests only.
    static let showTipsFlag: String = "--ui-test-show-tips"

    // MARK: - Functions

    /// The tip to show now, or nil for none. Asked while none is showing.
    static func tipToShow(_ facts: Facts) -> PlantoirTip? {
        if !facts.tipsAreOn || facts.heldForThisRun {
            return nil
        }
        if let hours = facts.hoursSinceLastTip, hours < hoursBetweenTips {
            return nil
        }
        if let general = generalTipToShow(facts) {
            return general
        }
        return subjectTipToShow(facts)
    }

    /// The first of the eight that could show now, or nil.
    private static func generalTipToShow(_ facts: Facts) -> PlantoirTip? {
        guard let audience = audience(firstRelease: facts.firstRelease, runningRelease: facts.runningRelease) else {
            return nil
        }
        return firstTip(for: audience, facts)
    }

    /// The tip that suits the course selected (`tips.subjectTips`, #1194), or
    /// nil. It never retires, so a teacher who is of neither audience at a
    /// later release gets it too. A new teacher's waits until the quick start
    /// tip has come, or cannot, so that it comes on a later day.
    private static func subjectTipToShow(_ facts: Facts) -> PlantoirTip? {
        let quickStart: String = PlantoirTip.newToPlantoir.rawValue
        let isNew: Bool = audience(firstRelease: facts.firstRelease, runningRelease: facts.runningRelease) == .new
        if isNew && !facts.seen.contains(quickStart) && !facts.used.contains(quickStart) {
            return nil
        }
        return firstTip(for: .subject, facts)
    }

    /// The first tip of one audience whose place is ready, neither seen nor
    /// its feature used.
    private static func firstTip(for audience: PlantoirTip.Audience, _ facts: Facts) -> PlantoirTip? {
        for tip in PlantoirTip.allCases {
            if tip.audience != audience || facts.seen.contains(tip.rawValue) || !facts.placesReady.contains(tip) {
                continue
            }
            if facts.used.contains(tip.rawValue) {
                continue
            }
            return tip
        }
        return nil
    }

    /// The tip that opens where one has just gone, or nil for none
    /// (`tips.whenATipIsShowing`, 237.1): how to turn tips off, once, the
    /// first time an earlier teacher is done with a tip. Not when its place
    /// went: the teacher may not have read it. The day rule is not asked.
    static func tipToFollow(tipThatWent: PlantoirTip, _ going: Going, _ facts: Facts) -> PlantoirTip? {
        let switchTip: PlantoirTip = .tipsCanBeTurnedOff
        if going == .placeGone || tipThatWent == switchTip || !facts.tipsAreOn {
            return nil
        }
        if facts.seen.contains(switchTip.rawValue) {
            return nil
        }
        if audience(firstRelease: facts.firstRelease, runningRelease: facts.runningRelease) != .earlier {
            return nil
        }
        return switchTip
    }

    /// Which of the eight this teacher gets, or nil for neither: what is new
    /// retires at the next feature release, and the new teacher's tip never
    /// does.
    static func audience(firstRelease: String, runningRelease: String) -> PlantoirTip.Audience? {
        guard let first = FeatureRelease(version: firstRelease),
              let running = FeatureRelease(version: runningRelease) else {
            return nil
        }
        if first == running {
            return .new
        }
        if first.isEarlier(than: running) && running == release {
            return .earlier
        }
        return nil
    }

    /// `tips.firstReleaseRule`: the first version of Plantoir this teacher
    /// used, from what is kept.
    static func firstRelease(recorded: String?, lastLaunched: String?, running: String) -> String {
        if let recorded {
            return recorded
        }
        if let lastLaunched {
            return lastLaunched
        }
        return running
    }

    /// `tips.facts.heldForThisRun`: a run made by a test or for pictures shows
    /// no tip, unless it asks for them.
    static func isHeld(isInsideTestBundle: Bool, isUnderUITest: Bool, hasStateDirectory: Bool,
                       arguments: [String]) -> Bool {
        if arguments.contains(showTipsFlag) {
            return false
        }
        return isInsideTestBundle || isUnderUITest || hasStateDirectory
    }
}
