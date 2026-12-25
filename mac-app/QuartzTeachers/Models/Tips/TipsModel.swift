import Foundation
import Observation

/// What Plantoir keeps about tips, and what each thing a teacher does with
/// one changes (#851, `contracts/shared-rules.json` → `tips.actionRule`).
///
/// `TipRules` decides; TipKit will only draw what `showing` holds. Which tips
/// were seen is kept here and not in TipKit's own store, which can only be
/// cleared before TipKit starts, while Show Tips Again has to work at once.
///
/// Turning the switch in Settings on again is not here: what that does is not
/// ruled (`tips.settingsSwitch.owed`).
@Observable
final class TipsModel {

    // MARK: - Stored properties

    /// The app's own, one for every window, so one tip a day is one in all.
    static let shared: TipsModel = TipsModel()

    static let tipsAreOnKey: String = "Tips.areOn"
    static let seenKey: String = "Tips.seen"
    static let lastShownKey: String = "Tips.lastShown"
    static let firstReleaseKey: String = "Tips.firstRelease"

    /// The switch in Settings; on until a teacher turns it off.
    private(set) var tipsAreOn: Bool

    /// The ids of the tips already shown, in the order they were.
    private(set) var seen: [String]

    /// When a tip was last shown, or nil when none has been.
    private(set) var lastShown: Date?

    /// The tips on screen now.
    private(set) var showing: [PlantoirTip] = []

    @ObservationIgnored private let defaults: UserDefaults
    @ObservationIgnored private let runningRelease: String
    @ObservationIgnored private let heldForThisRun: Bool

    // MARK: - Computed properties

    /// False while the unit suite drives the real app, so a test cannot
    /// change what the teacher's own Plantoir remembers.
    private var canRemember: Bool {
        if WorkspaceModel.isRunningTests && defaults === PlantoirDefaults.shared {
            return false
        }
        return true
    }

    // MARK: - Initializer

    init(
        store: PreferenceStore = .theApps,
        runningRelease: String = AppUpdates.runningVersion,
        heldForThisRun: Bool = TipRules.isHeld(
            isInsideTestBundle: RealHome.isInsideTestBundle,
            isUnderUITest: RealHome.isUnderUITest,
            hasStateDirectory: RealHome.stateDirectory != nil,
            arguments: ProcessInfo.processInfo.arguments
        )
    ) {
        let defaults: UserDefaults = PlantoirDefaults.defaults(for: store)
        self.defaults = defaults
        self.runningRelease = runningRelease
        self.heldForThisRun = heldForThisRun
        if defaults.object(forKey: TipsModel.tipsAreOnKey) == nil {
            self.tipsAreOn = true
        } else {
            self.tipsAreOn = defaults.bool(forKey: TipsModel.tipsAreOnKey)
        }
        self.seen = defaults.stringArray(forKey: TipsModel.seenKey) ?? []
        self.lastShown = defaults.object(forKey: TipsModel.lastShownKey) as? Date
    }

    // MARK: - Functions

    /// Records the first version this teacher used, once. Called at launch,
    /// BEFORE the launch writes the version it runs as.
    static func recordTheFirstRelease(running: String, defaults: UserDefaults) {
        let recorded: String? = defaults.string(forKey: firstReleaseKey)
        if recorded != nil {
            return
        }
        let lastLaunched: String? = defaults.string(forKey: UpdateTrail.lastLaunchedVersionKey)
        let first: String = TipRules.firstRelease(recorded: nil, lastLaunched: lastLaunched, running: running)
        defaults.set(first, forKey: firstReleaseKey)
    }

    /// The facts as they are now. The first release goes through its rule
    /// here too, so it is right for a window drawn before the launch has
    /// recorded it.
    func facts(placesReady: Set<PlantoirTip>, now: Date) -> TipRules.Facts {
        var hoursSinceLastTip: Int? = nil
        if let lastShown {
            hoursSinceLastTip = Int(now.timeIntervalSince(lastShown) / 3600)
        }
        let firstRelease: String = TipRules.firstRelease(
            recorded: defaults.string(forKey: TipsModel.firstReleaseKey),
            lastLaunched: defaults.string(forKey: UpdateTrail.lastLaunchedVersionKey),
            running: runningRelease
        )
        return TipRules.Facts(
            tipsAreOn: tipsAreOn,
            heldForThisRun: heldForThisRun,
            firstRelease: firstRelease,
            runningRelease: runningRelease,
            hoursSinceLastTip: hoursSinceLastTip,
            seen: seen,
            placesReady: placesReady
        )
    }

    /// Shows the tip that is due, if one is. Showing it is what marks it
    /// seen, however it goes away.
    func showWhatIsDue(placesReady: Set<PlantoirTip>, now: Date = Date()) {
        let due: [PlantoirTip] = TipRules.tipsToShow(facts(placesReady: placesReady, now: now))
        if due.isEmpty {
            return
        }
        showing = due
        for tip in due {
            seen.append(tip.rawValue)
        }
        lastShown = now
        remember()
        ActivityTrail.note(.tipShown, TipsTrail.shownLine(due))
    }

    /// Takes a tip away: its close button, its own button or a click
    /// elsewhere. Changes nothing that is kept.
    func close(_ tip: PlantoirTip, withItsButton: Bool) {
        var stillShowing: [PlantoirTip] = []
        for shownTip in showing {
            if shownTip != tip {
                stillShowing.append(shownTip)
            }
        }
        if stillShowing.count == showing.count {
            return
        }
        showing = stillShowing
        ActivityTrail.note(.tipClosed, TipsTrail.closedLine(tip, withItsButton: withItsButton))
    }

    /// The switch in Settings, turned off. Also takes away a tip that is
    /// showing.
    func turnOff() {
        if !tipsAreOn {
            return
        }
        tipsAreOn = false
        showing = []
        remember()
        ActivityTrail.note(.tipsTurnedOffOrOn, TipsTrail.turnedOffLine)
    }

    /// Help ▸ Show Tips Again: tips are on, and none counts as seen.
    func showTipsAgain() {
        tipsAreOn = true
        seen = []
        lastShown = nil
        showing = []
        remember()
        ActivityTrail.note(.tipsShownAgain, TipsTrail.shownAgainLine)
    }

    private func remember() {
        if !canRemember {
            return
        }
        defaults.set(tipsAreOn, forKey: TipsModel.tipsAreOnKey)
        defaults.set(seen, forKey: TipsModel.seenKey)
        if let lastShown {
            defaults.set(lastShown, forKey: TipsModel.lastShownKey)
        } else {
            defaults.removeObject(forKey: TipsModel.lastShownKey)
        }
    }
}
