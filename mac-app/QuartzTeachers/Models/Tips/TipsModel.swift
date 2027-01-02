import AppKit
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

    // MARK: - Types

    /// One tip's place in one window: a control it points at, or the foot of
    /// the sidebar. Kept while the place is on screen.
    private struct Place {

        // MARK: - Stored properties

        let tip: PlantoirTip
        weak var workspace: WorkspaceModel?
        /// Whether what the tip names can be used now.
        var isReady: Bool
    }

    // MARK: - Stored properties

    /// The app's own, one for every window, so one tip a day is one in all.
    static let shared: TipsModel = TipsModel()

    static let seenKey: String = "Tips.seen"
    static let usedKey: String = "Tips.used"
    static let lastShownKey: String = "Tips.lastShown"
    static let firstReleaseKey: String = "Tips.firstRelease"
    static let countingBeganKey: String = "Tips.countingBegan"

    /// The ids of the tips already shown, in the order they were.
    private(set) var seen: [String]

    /// The ids of the tips whose feature the teacher has used, noticed
    /// whether tips are on or off.
    private(set) var used: [String]

    /// When a tip was last shown, or nil when none has been.
    private(set) var lastShown: Date?

    /// The tips on screen now.
    private(set) var showing: PlantoirTip?

    /// The place `showing` is drawn at, and in no other.
    private(set) var placeShowing: UUID?

    /// Which showing this is. TipKit never draws a tip again once it is
    /// closed, so each showing is a new tip to it.
    private(set) var showingID: UUID = UUID()

    /// The places on screen now, each by a number of its own.
    @ObservationIgnored private var places: [UUID: Place] = [:]

    /// Whether the teacher is at a window; a test gives its own answer.
    @ObservationIgnored private let windowIsInFront: @MainActor (NSWindow) -> Bool

    /// Reads the pages for a tip about something written on one; a test gives
    /// its own answer.
    @ObservationIgnored private let isUsedInPages: @Sendable (PageUses.Reading) async -> Bool

    /// Whether the pages are being read. One reading at a time; what is due
    /// is asked again when it ends.
    @ObservationIgnored private var isReadingThePages: Bool = false

    /// True from the moment something changes to the ask that follows it.
    @ObservationIgnored private var isAboutToAsk: Bool = false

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
        ),
        isInFront: @escaping @MainActor (NSWindow) -> Bool = TipsModel.isInFront,
        isUsedInPages: @escaping @Sendable (PageUses.Reading) async -> Bool = PageUses.isUsedReadOffTheMainThread
    ) {
        let defaults: UserDefaults = PlantoirDefaults.defaults(for: store)
        self.settings = settings
        self.defaults = defaults
        self.runningRelease = runningRelease
        self.heldForThisRun = heldForThisRun
        self.windowIsInFront = isInFront
        self.isUsedInPages = isUsedInPages
        self.seen = defaults.stringArray(forKey: TipsModel.seenKey) ?? []
        self.used = defaults.stringArray(forKey: TipsModel.usedKey) ?? []
        self.lastShown = defaults.object(forKey: TipsModel.lastShownKey) as? Date
        settings.whenTheTipsSwitchChanges = { [weak self] in
            self?.theSwitchChanged()
        }
    }

    // MARK: - Functions

    /// Records the first version this teacher used, once, and that counting
    /// use from the pages begins now (`usedInPages.countingBegan`), once.
    /// Called at launch, BEFORE the launch writes the version it runs as.
    static func recordTheFirstRelease(running: String, defaults: UserDefaults) {
        if !PlantoirDefaults.mayChange(defaults) {
            return
        }
        if defaults.object(forKey: countingBeganKey) == nil {
            defaults.set(Date(), forKey: countingBeganKey)
        }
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
    /// seen, however it goes away. One that is showing stays: nothing comes
    /// until it has gone.
    func showWhatIsDue(placesReady: Set<PlantoirTip>, now: Date = Date()) {
        if showing != nil {
            return
        }
        if let due = TipRules.tipToShow(facts(placesReady: placesReady, now: now)) {
            show(due, now: now)
        }
    }

    /// Shows one tip. Every showing is a new one, with a line of its own.
    private func show(_ tip: PlantoirTip, now: Date) {
        showing = tip
        showingID = UUID()
        seen.append(tip.rawValue)
        lastShown = now
        remember()
        ActivityTrail.note(.tipShown, TipsTrail.shownLine(tip))
    }

    /// Takes a tip away, and opens the one that follows it, if one does, in
    /// the same place at once. A tip that is not showing is left alone.
    func close(_ tip: PlantoirTip, _ going: TipRules.Going, now: Date = Date()) {
        if showing != tip {
            return
        }
        showing = nil
        ActivityTrail.note(.tipClosed, TipsTrail.closedLine(tip, withItsButton: going == .itsButton))
        if let next = TipRules.tipToFollow(tipThatWent: tip, going, facts(placesReady: [], now: now)) {
            show(next, now: now)
        } else {
            placeShowing = nil
        }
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
        if tipsAreOn {
            askSoon()
        } else {
            takeAway()
        }
    }

    /// The teacher used the feature this tip is about (`usedWhen`), so its
    /// tip does not come (233.5), and goes if it is showing. Kept once.
    /// What is written on a page is not noticed here but read from the pages.
    func noteUse(ofTheFeatureOf tip: PlantoirTip) {
        if !used.contains(tip.rawValue) {
            used.append(tip.rawValue)
            remember()
        }
        close(tip, .used)
    }

    /// A course was made with this for its Language and region: French is the
    /// use of what Show dates in French is about.
    func noteTheLanguage(ofANewCourse locale: String) {
        if SubjectTips.isFrench(locale) {
            noteUse(ofTheFeatureOf: .showDatesInFrench)
        }
    }

    /// Help ▸ Show Tips Again: tips are on, and every tip comes back, seen or
    /// used. Turning them on is the switch's own step; the rest is not undone.
    func showTipsAgain() {
        seen = []
        used = []
        lastShown = nil
        takeAway()
        remember()
        if canRemember {
            defaults.set(Date(), forKey: TipsModel.countingBeganKey)
        }
        settings.tipsAreOn = true
        ActivityTrail.note(.tipsShownAgain, TipsTrail.shownAgainLine)
        askSoon()
    }

    /// Takes away what is showing, with no line of its own: what did it has
    /// one. Nothing follows.
    private func takeAway() {
        showing = nil
        placeShowing = nil
    }

    // MARK: - Functions: the places

    /// The tip to draw at a place, nil when it is drawn at another.
    func showing(at place: UUID) -> PlantoirTip? {
        if placeShowing == place {
            return showing
        }
        return nil
    }

    /// A tip's place is on screen in this window, or whether it can be used
    /// has changed.
    func placeIsHere(_ place: UUID, for tip: PlantoirTip, in workspace: WorkspaceModel?, isReady: Bool) {
        places[place] = Place(tip: tip, workspace: workspace, isReady: isReady)
        askSoon()
    }

    /// A tip's place has gone: another tab, another page, a closed window. A
    /// tip that was there goes with it.
    func placeHasGone(_ place: UUID) {
        places.removeValue(forKey: place)
        if placeShowing == place {
            itsPlaceWent()
        }
    }

    /// The sidebar of this window was hidden, shown or resized. Hidden, it is
    /// still in the window's views, so no place says that it has gone.
    func sidebarChanged(in window: NSWindow) {
        if !SidebarVisibility.isHidden(in: window) {
            askSoon()
            return
        }
        guard let placeShowing, let place = places[placeShowing], place.tip.isInTheSidebar else {
            return
        }
        if let itsWindow = place.workspace?.window, itsWindow === window {
            itsPlaceWent()
        }
    }

    /// What the tip is beside is no longer on screen, so it goes, and
    /// nothing follows it.
    func itsPlaceWent() {
        if let showing {
            close(showing, .placeGone)
        }
    }

    /// The tip in this window's popover, for Escape to close; nil for none.
    /// Tab does not reach a popover that is not transient (measured), so
    /// Escape is the keyboard's way to close it. Tab does reach the tips at
    /// the foot of the sidebar, which are in the window itself.
    func tipThatPoints(in workspace: WorkspaceModel?) -> PlantoirTip? {
        guard let placeShowing, let place = places[placeShowing], place.workspace === workspace else {
            return nil
        }
        if place.tip.isAtTheFootOfTheSidebar {
            return nil
        }
        return showing
    }

    /// Asks what is due once everything now changing has changed: a page
    /// that appears brings several places at once, and the first tip in the
    /// list is the one to come, not the first place to appear.
    func askSoon() {
        if isAboutToAsk {
            return
        }
        isAboutToAsk = true
        Task { @MainActor in
            isAboutToAsk = false
            askNow()
        }
    }

    /// Whether the teacher is at this window: it is the key window and
    /// Plantoir is the active app. A tip that came behind another window
    /// would be seen for good and never read.
    static func isInFront(_ window: NSWindow) -> Bool {
        return NSApp.isActive && window.isKeyWindow
    }

    /// This window came to the front again. If the tip showing in it is about
    /// something written on a page, the pages are read again: the teacher may
    /// have been in Obsidian doing what it says, and then it goes (237.3).
    func readThePagesAgain(for workspace: WorkspaceModel) {
        guard let showing, let placeShowing, places[placeShowing]?.workspace === workspace else {
            return
        }
        if let reading = pagesToRead(for: showing, in: workspace) {
            read(reading)
        }
    }

    /// What is read for this tip, or nil for one not read from the pages, and
    /// where there is nothing to read.
    private func pagesToRead(for tip: PlantoirTip, in workspace: WorkspaceModel?) -> PageUses.Reading? {
        guard PageUses.isReadFromPages(tip), let workspace,
              let countingBegan = defaults.object(forKey: TipsModel.countingBeganKey) as? Date else {
            return nil
        }
        var folders: [URL] = []
        for course in workspace.courses {
            if !course.isKeptForReference {
                folders.append(course.directoryURL)
            }
        }
        if folders.isEmpty {
            return nil
        }
        return PageUses.Reading(tip: tip, courseFolders: folders, countingBegan: countingBegan)
    }

    /// Reads the pages off the main thread, then asks what is due again from
    /// the start, with everything as it is by then.
    private func read(_ reading: PageUses.Reading) {
        if isReadingThePages {
            return
        }
        isReadingThePages = true
        Task { @MainActor in
            let isUsed: Bool = await isUsedInPages(reading)
            isReadingThePages = false
            // Read before a Show Tips Again, it says nothing after it.
            let countsStill: Bool = defaults.object(forKey: TipsModel.countingBeganKey) as? Date == reading.countingBegan
            if isUsed && countsStill {
                noteUse(ofTheFeatureOf: reading.tip)
            }
            askNow(notUsed: isUsed ? nil : reading)
        }
    }

    /// Asks for the window the teacher is at, and for no other: one that
    /// comes to the front asks then (`WindowRootView`). `notUsed` is what was
    /// just read, and found nowhere.
    func askNow(now: Date = Date(), notUsed: PageUses.Reading? = nil) {
        // One that is showing keeps its place, whichever window asks.
        if showing != nil || NSApp.modalWindow != nil {
            return
        }
        for window in NSApp.orderedWindows {
            if windowIsInFront(window) {
                askNow(in: window, now: now, notUsed: notUsed)
                return
            }
        }
    }

    /// Shows what is due in one window, at its place there. Behind a sheet or
    /// an alert nothing is ready.
    private func askNow(in window: NSWindow, now: Date, notUsed: PageUses.Reading?) {
        if !window.isVisible || window.attachedSheet != nil {
            return
        }
        // SwiftUI makes the window's split view in the first layout. Asked
        // before it, a sidebar that opens hidden does not look hidden, and a
        // tip would come there, go at once, and be seen for good.
        window.layoutIfNeeded()
        // SwiftUI hides a sidebar that opens hidden only after the layout
        // that makes it, and before the ask that layout brings (both
        // measured). So with an ask coming, whatever brought it, this one is
        // too soon to say, and that one decides.
        if isAboutToAsk {
            return
        }
        var placeOfTip: [PlantoirTip: UUID] = [:]
        for (number, place) in places {
            guard place.isReady, let itsWindow = place.workspace?.window, itsWindow === window else {
                continue
            }
            if place.tip.isInTheSidebar && SidebarVisibility.isHidden(in: window) {
                continue
            }
            placeOfTip[place.tip] = number
        }
        guard let due = TipRules.tipToShow(facts(placesReady: Set(placeOfTip.keys), now: now)),
              let placeOfDue = placeOfTip[due] else {
            return
        }
        // A tip about something written on a page is looked for there first.
        if let reading = pagesToRead(for: due, in: places[placeOfDue]?.workspace), reading != notUsed {
            read(reading)
            return
        }
        showWhatIsDue(placesReady: Set(placeOfTip.keys), now: now)
        if let showing {
            placeShowing = placeOfTip[showing]
        }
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
