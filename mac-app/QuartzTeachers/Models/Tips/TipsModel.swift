import Foundation
import Observation

/// What Plantoir keeps about tips, and what each thing a teacher does with
/// one changes (#851, `contracts/shared-rules.json` → `tips.actionRule`).
///
/// `TipRules` decides; TipKit will only draw what `showing` holds. Which tips
/// were seen is kept here and not in TipKit's own store, which can only be
/// cleared before TipKit starts, while Show Tips Again has to work at once.
///
/// The switch itself is `AppSettings.tipsAreOn`, because a change of it is a
/// step on the Undo list and that step is the only writer of its key. This
/// only reads it. What is kept here is never on that list.
@Observable
final class TipsModel {

    // MARK: - Stored properties

    /// The app's own, one for every window, so one tip a day is one in all.
    static let shared: TipsModel = TipsModel()

    static let seenKey: String = "Tips.seen"
    static let usedKey: String = "Tips.used"
    static let lastShownKey: String = "Tips.lastShown"
    static let firstReleaseKey: String = "Tips.firstRelease"

    /// The ids of the tips already shown, in the order they were.
    private(set) var seen: [String]

    /// The ids of the tips whose feature the teacher has used, noticed
    /// whether tips are on or off.
    private(set) var used: [String]

    /// When a tip was last shown, or nil when none has been.
    private(set) var lastShown: Date?

    /// The tips on screen now.
    private(set) var showing: [PlantoirTip] = []

    private let settings: AppSettings
    @ObservationIgnored private let defaults: UserDefaults
    @ObservationIgnored private let runningRelease: String
    @ObservationIgnored private let heldForThisRun: Bool

    // MARK: - Computed properties

    /// The switch in Settings; on until a teacher turns it off.
    var tipsAreOn: Bool {
        return settings.tipsAreOn
    }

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
        settings: AppSettings = AppSettings.shared,
        runningRelease: String = AppUpdates.runningVersion,
        heldForThisRun: Bool = TipRules.isHeld(
            isInsideTestBundle: RealHome.isInsideTestBundle,
            isUnderUITest: RealHome.isUnderUITest,
            hasStateDirectory: RealHome.stateDirectory != nil,
            arguments: ProcessInfo.processInfo.arguments
        )
    ) {
        let defaults: UserDefaults = PlantoirDefaults.defaults(for: store)
        self.settings = settings
        self.defaults = defaults
        self.runningRelease = runningRelease
        self.heldForThisRun = heldForThisRun
        self.seen = defaults.stringArray(forKey: TipsModel.seenKey) ?? []
        self.used = defaults.stringArray(forKey: TipsModel.usedKey) ?? []
        self.lastShown = defaults.object(forKey: TipsModel.lastShownKey) as? Date
        settings.whenTheTipsSwitchChanges = { [weak self] in
            self?.theSwitchChanged()
        }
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
            placesReady: placesReady,
            used: used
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

    /// The teacher turned the switch in Settings off or on. Turned on again,
    /// what was seen stays seen, so only the tips not yet seen come (233.2).
    func changeTheSwitch(to turnedOn: Bool) {
        if turnedOn == tipsAreOn {
            return
        }
        settings.tipsAreOn = turnedOn
        if tipsAreOn == turnedOn {
            ActivityTrail.note(.tipsTurnedOffOrOn, TipsTrail.turnedLine(on: turnedOn))
        }
    }

    /// The switch changed, in Settings or by an Undo or a Redo: a tip that is
    /// showing goes when tips are off.
    private func theSwitchChanged() {
        if !tipsAreOn {
            showing = []
        }
    }

    /// The teacher used the feature this tip is about (`usedWhen`), so its
    /// tip does not come (233.5). Kept once.
    ///
    /// Nothing calls this for `printAPageAsAHandout`: whether a page an
    /// assistant marked counts is not ruled (`usedOwed`).
    func noteUse(ofTheFeatureOf tip: PlantoirTip) {
        if used.contains(tip.rawValue) {
            return
        }
        used.append(tip.rawValue)
        remember()
    }

    /// Help ▸ Show Tips Again: tips are on, and every tip comes back, seen or
    /// used. Turning them on is the switch's own step; the rest is not undone.
    func showTipsAgain() {
        seen = []
        used = []
        lastShown = nil
        showing = []
        remember()
        settings.tipsAreOn = true
        ActivityTrail.note(.tipsShownAgain, TipsTrail.shownAgainLine)
    }

    private func remember() {
        if !canRemember {
            return
        }
        defaults.set(seen, forKey: TipsModel.seenKey)
        defaults.set(used, forKey: TipsModel.usedKey)
        if let lastShown {
            defaults.set(lastShown, forKey: TipsModel.lastShownKey)
        } else {
            defaults.removeObject(forKey: TipsModel.lastShownKey)
        }
    }
}
