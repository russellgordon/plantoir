import Foundation
import Synchronization
import Observation

/// Settings that belong to the TEACHER rather than to any one course.
///
/// The Cloudflare Account ID is the first of these. It identifies the
/// person, not the class — a teacher deploying four courses to Cloudflare
/// has one account for all of them — so storing it in `course_config.json`
/// would ask the same question once per course and then leave four copies
/// to drift apart. That is the same reasoning that puts the API token in
/// the Keychain rather than in the course folder.
///
/// The store is injectable so that tests never write into the teacher's
/// real preferences, following `WorkspaceModel` and `WindowFolderMemory`.
@Observable
class AppSettings {

    /// What one commit of the Cloudflare Account ID changed in the store
    /// (#899 U4d-78fix): the ID at the last commit and the ID now.
    struct AccountIDChange: Equatable {

        // MARK: - Stored properties

        let before: String
        let after: String
    }

    // MARK: - Stored properties

    /// The app's own settings, used by every window.
    @MainActor static let shared: AppSettings = AppSettings()

    /// Where these are remembered, by name. Injected so a test can never
    /// write into the real preferences.
    @ObservationIgnored private let store: PreferenceStore

    /// The store `store` names, resolved once on the main actor: for the
    /// app's own, `PlantoirDefaults.shared` itself.
    @ObservationIgnored private let defaults: UserDefaults

    /// The key holding the Cloudflare Account ID.
    static let cloudflareAccountIDKey: String = "cloudflareAccountID"

    /// The teacher's Cloudflare Account ID, entered once and used by every
    /// course that deploys to Cloudflare Pages. Empty until they give it.
    ///
    /// Written into the store only by `commitCloudflareAccountID()`, as one
    /// step (#899 U4d-7b): the field changes this as the teacher types, and
    /// Return, leaving the box, closing the pane or the Settings window,
    /// "Use This ID", or a quit going ahead (#899 eve-a) commits it.
    var cloudflareAccountID: String

    /// The Account ID as the store held it at the last commit, or as the
    /// store last reported it: what the next commit's step starts from, and
    /// how a change the store reports (an Undo) is told from typing.
    @ObservationIgnored private var committedCloudflareAccountID: String {
        didSet {
            if committedCloudflareAccountID != oldValue {
                whenTheAccountIDChanges()
            }
        }
    }

    /// Told when the STORED Account ID changes, by a commit, an Undo or a
    /// Redo: what was known of the Cloudflare token and the old account is
    /// over then (ruling 209). A test gives its own.
    @ObservationIgnored var whenTheAccountIDChanges: @MainActor () -> Void = {
        DeployTokenStates.shared.accountIDChanged()
    }

    /// The key holding the Cloudflare token's end date (#696).
    static let cloudflareTokenEndsOnKey: String = "cloudflareTokenEndsOn"

    /// When the saved Cloudflare token ends, as the last check or deploy read
    /// it from Cloudflare (an ISO 8601 date and time), or empty for none or
    /// not known. Not a secret: it is what a section's Deploy screen warns
    /// from without asking Cloudflare each time it opens (#696, review MUST 2).
    var cloudflareTokenEndsOn: String {
        didSet {
            if canRemember {
                defaults.set(cloudflareTokenEndsOn, forKey: AppSettings.cloudflareTokenEndsOnKey)
            }
        }
    }

    /// The key holding the GitHub token's end date (#1275).
    static let githubTokenEndsOnKey: String = "githubTokenEndsOn"

    /// The same for the saved GitHub token.
    var githubTokenEndsOn: String {
        didSet {
            if canRemember {
                defaults.set(githubTokenEndsOn, forKey: AppSettings.githubTokenEndsOnKey)
            }
        }
    }

    /// The key holding which assistant the teacher has asked for.
    static let assistantModelChoiceKey: String = "assistantModelChoice"

    /// Which assistant this teacher has asked Plantoir to run.
    ///
    /// App-wide rather than per-course for the same reason as the Cloudflare
    /// Account ID: it describes the MACHINE and the person at it, not the
    /// class. One Mac has one amount of memory and one disk however many
    /// courses are on it, and four copies of this answer would be four
    /// answers to drift apart.
    ///
    /// Stored as the raw value so an unreadable or retired setting falls back
    /// to `automatic` rather than refusing to launch.
    var assistantModelChoice: AssistModelChoice {
        didSet {
            if assistantModelChoice != oldValue {
                rememberTheChoice(AppSettings.assistantModelChoiceKey, as: .string(assistantModelChoice.rawValue))
            }
        }
    }

    /// The key holding whether the assistant asks before it changes anything.
    static let assistantAsksBeforeChangingKey: String = "assistantAsksBeforeChanging"

    /// The key this replaced, kept only to read an answer given before the
    /// setting existed. Inverted sense: it recorded being turned OFF.
    static let retiredPlanModeOffKey: String = "AssistPlanModeTurnedOff"

    /// Whether the assistant describes what it is about to do and waits for a
    /// button, before anything that changes the built website.
    ///
    /// **On by default, and that is the important half.** The local model is a
    /// router, and routers are wrong sometimes; plan mode turns a misroute
    /// from a thing that happens into a thing a teacher declines. Turning it
    /// off is an invitation, not a default — offered because a gate in front
    /// of every action teaches people to click through gates, and a teacher
    /// who has pressed Go on forty correct plans is not reading the
    /// forty-first.
    var assistantAsksBeforeChanging: Bool {
        didSet {
            if assistantAsksBeforeChanging != oldValue {
                rememberTheChoice(AppSettings.assistantAsksBeforeChangingKey, as: .bool(assistantAsksBeforeChanging))
            }
        }
    }

    /// How many plans this teacher has said yes to, across every conversation
    /// and every course.
    static let plansAcceptedKey: String = "assistantPlansAccepted"

    /// Whether the assistant has already pointed at the setting.
    static let toldAboutTheSettingKey: String = "assistantToldAboutConfirmationSetting"

    /// Plans accepted, app-wide and for good.
    ///
    /// **App-wide, not per conversation.** The old count reset with every
    /// window, so a teacher who works in short bursts — the usual way of using
    /// this — could accept a hundred plans across twenty conversations and
    /// never be told the setting existed, because they never hit five in one
    /// sitting. What the number is evidence of is how much of the assistant's
    /// work this person has read and agreed with, and that does not reset
    /// because a window closed.
    var plansAccepted: Int {
        didSet {
            if canRemember {
                defaults.set(plansAccepted, forKey: AppSettings.plansAcceptedKey)
            }
        }
    }

    /// Whether the assistant has mentioned the setting. **Once, ever.**
    ///
    /// A suggestion declined is an answer. Asking again is how a helpful
    /// mention becomes nagging, and it is the same reasoning that stops the
    /// assistant offering to deploy: say the thing once, then let them get on.
    var hasBeenToldAboutTheSetting: Bool {
        didSet {
            if canRemember {
                defaults.set(hasBeenToldAboutTheSetting, forKey: AppSettings.toldAboutTheSettingKey)
            }
        }
    }

    /// The key holding how much space one working folder's backups may use
    /// (#1063, `backups.spaceLimit.key`).
    static let backupSpaceLimitKey: String = "backupSpaceLimit"

    /// How much space one working folder's backups may use: 1 GB until the
    /// teacher chooses. It takes effect at the next backup Plantoir saves on
    /// its own (`BackupSpaceKeeper`).
    var backupSpaceLimit: BackupSpaceLimit {
        didSet {
            if backupSpaceLimit != oldValue {
                rememberTheChoice(AppSettings.backupSpaceLimitKey, as: .string(backupSpaceLimit.rawValue))
            }
        }
    }

    /// The key holding whether the one alert about that limit was answered.
    static let toldAboutBackupSpaceKey: String = "backupSpaceLimitTold"

    /// Whether the teacher has been told, once, that their backups are close
    /// to their limit. Plantoir's own note, so never a step on the Undo list.
    var hasBeenToldAboutBackupSpace: Bool {
        didSet {
            if canRemember {
                defaults.set(hasBeenToldAboutBackupSpace, forKey: AppSettings.toldAboutBackupSpaceKey)
            }
        }
    }

    /// The key holding where Preview opens (#504).
    static let previewOpensAtKey: String = "previewOpensAt"

    /// Where a teacher's press of Preview opens the site: the front page (the
    /// default, and what Preview always did) or the page last viewed. Option
    /// gives the other one (`PreviewStartPage`).
    ///
    /// App-wide, not per course: Russell's comment on #504 — it is how this
    /// teacher likes to work, not a fact about a class. Stored as the raw
    /// value, so an unreadable one reads as the front page
    /// (`previewStartPage.setting` in the contract).
    var previewOpensAt: PreviewOpensAt {
        didSet {
            if previewOpensAt != oldValue {
                rememberTheChoice(AppSettings.previewOpensAtKey, as: .string(previewOpensAt.rawValue))
            }
        }
    }

    /// The key holding the answer about Obsidian's add-ons (#495).
    static let obsidianFigureAddOnsKey: String = "obsidianFigureAddOns"

    /// Whether Plantoir adds Obsidian's add-ons for diagrams and graphs to
    /// the courses that have them (#495): asked once, at Open in Obsidian,
    /// and changed in Plantoir ▸ Settings ▸ Obsidian.
    ///
    /// App-wide, not per course: one yes covers every course (director
    /// ruling on #495). Stored as the raw value, so an unreadable one reads
    /// as not asked (`obsidianAddOnsForFigures.answer` in the contract).
    var obsidianFigureAddOns: ObsidianFigureAddOnsAnswer {
        didSet {
            if obsidianFigureAddOns != oldValue {
                if !isFollowingTheStore {
                    dropTheHeldFigureAddOnsChoice()
                }
                rememberTheChoice(AppSettings.obsidianFigureAddOnsKey, as: .string(obsidianFigureAddOns.rawValue))
            }
        }
    }

    /// The key holding whether "Stop the deploy?" is asked (#988).
    static let asksBeforeStoppingADeployKey: String = "asksBeforeStoppingADeploy"

    /// Whether stopping a running deploy asks "Stop the deploy?" first
    /// (#988). On by default; turned off by the question's "Don't ask
    /// again" ticked with Stop Deploy, and back on in Settings ▸ Deploying.
    /// While it is off, Cancel, Escape and Command-Period stop a deploy at
    /// once. App-wide: it is how this teacher works, not a fact about a class.
    var asksBeforeStoppingADeploy: Bool {
        didSet {
            if asksBeforeStoppingADeploy != oldValue {
                rememberTheChoice(AppSettings.asksBeforeStoppingADeployKey, as: .bool(asksBeforeStoppingADeploy))
            }
        }
    }

    /// The key holding whether "Stop this share?" is asked (#988).
    static let asksBeforeStoppingAShareKey: String = "asksBeforeStoppingAShareOfUnitPlans"

    /// Whether stopping a running share of unit plans asks "Stop this
    /// share?" first (#988). Its own setting, apart from the deploy's
    /// (ruling 2), so silencing one question never silences the other.
    var asksBeforeStoppingAShare: Bool {
        didSet {
            if asksBeforeStoppingAShare != oldValue {
                rememberTheChoice(AppSettings.asksBeforeStoppingAShareKey, as: .bool(asksBeforeStoppingAShare))
            }
        }
    }

    /// The key holding whether tips are shown (#851).
    static let tipsAreOnKey: String = "tipsAreOn"

    /// The switch in Settings ▸ General: on until the teacher turns it off
    /// (`tips.settingsSwitch` in the contract). What else tips keep is
    /// `TipsModel`'s, and never on the Undo list.
    var tipsAreOn: Bool {
        didSet {
            if tipsAreOn != oldValue {
                rememberTheChoice(AppSettings.tipsAreOnKey, as: .bool(tipsAreOn))
                whenTheTipsSwitchChanges()
            }
        }
    }

    /// Told when the switch changes, by the teacher, an Undo or a Redo, so
    /// a tip that is showing goes with it (`TipsModel`).
    @ObservationIgnored var whenTheTipsSwitchChanges: @MainActor () -> Void = {}

    /// The keys whose every change is ONE step of one `external` op
    /// `preference:<key>` (#899 U4d-7b; Russell's rulings of 2026-11-26 and
    /// 2026-12-12): every choice Settings shows. The step goes on the list
    /// of the working folder frontmost when it is committed, carrying that
    /// folder and no course or section (#899 M3, ruling Round 24: "They
    /// should be added to the working folder that was front most."); with
    /// no folder window open, on the no-folder list. Plantoir's own counts, a token's end date, the deploy tokens
    /// and window memory are never on the list. `contracts/shared-rules.json`
    /// -> `undo.settingsSteps` holds the same keys.
    static let keysThatAreSteps: [String] = [
        AppSettings.tipsAreOnKey,
        AppSettings.backupSpaceLimitKey,
        AppSettings.previewOpensAtKey,
        AppSettings.obsidianFigureAddOnsKey,
        AppSettings.assistantModelChoiceKey,
        AppSettings.assistantAsksBeforeChangingKey,
        AppSettings.asksBeforeStoppingADeployKey,
        AppSettings.asksBeforeStoppingAShareKey,
        AppSettings.cloudflareAccountIDKey,
    ]

    /// The action a Settings change is recorded as, made by the sheet.
    static let changeSettingAction: String = "changeSetting"

    /// True while a property is set to what the store now holds, so the
    /// setting shows an Undo or a Redo without making a step of its own.
    @ObservationIgnored private var isFollowingTheStore: Bool = false

    /// The figure add-ons answer "Add Them" gave, shown here but not yet
    /// stored: it rides in the Add Figure Add-Ons step it starts, so one
    /// press is one Undo (Russell, 2026-12-12), and is a step of its own
    /// only if no add-ons were added after all (`releaseTheFigureAddOnsChoice`).
    @ObservationIgnored private(set) var heldFigureAddOnsChoice: HeldChoice?

    /// True once the held choice was given to one pass, so a second pass
    /// meanwhile (a preview's) never carries it too.
    @ObservationIgnored private var heldChoiceIsHandedOver: Bool = false

    /// The observer of the store's changes, removed when this goes away.
    @ObservationIgnored private var storeObserver: NSObjectProtocol?

    /// The app's windows, read at each commit to find the frontmost working
    /// folder (#899 M3) by the Edit menu's own rule.
    @ObservationIgnored private let windows: @MainActor () -> UndoMenuWindows

    // MARK: - Computed properties

    /// False while the hosted tests drive the real app, so a test run
    /// cannot leave a fixture value behind in the teacher's preferences.
    private var canRemember: Bool {
        if WorkspaceModel.isRunningTests && defaults === PlantoirDefaults.shared {
            return false
        }
        return true
    }

    // MARK: - Initializer

    init(
        store: PreferenceStore = .theApps,
        windows: @escaping @MainActor () -> UndoMenuWindows = { UndoMenuState.windowsNow() }
    ) {
        self.store = store
        let defaults: UserDefaults = PlantoirDefaults.defaults(for: store)
        self.defaults = defaults
        self.windows = windows
        let accountID: String = AppSettings.storedAccountID(in: defaults)
        self.cloudflareAccountID = accountID
        self.committedCloudflareAccountID = accountID
        self.cloudflareTokenEndsOn = defaults.string(forKey: AppSettings.cloudflareTokenEndsOnKey) ?? ""
        self.githubTokenEndsOn = defaults.string(forKey: AppSettings.githubTokenEndsOnKey) ?? ""
        self.assistantModelChoice = AppSettings.storedModelChoice(in: defaults)
        self.previewOpensAt = AppSettings.storedPreviewOpensAt(in: defaults)
        self.backupSpaceLimit = AppSettings.storedBackupSpaceLimit(in: defaults)
        self.hasBeenToldAboutBackupSpace = defaults.bool(forKey: AppSettings.toldAboutBackupSpaceKey)
        self.obsidianFigureAddOns = AppSettings.storedFigureAddOns(in: defaults)
        self.plansAccepted = defaults.integer(forKey: AppSettings.plansAcceptedKey)
        self.hasBeenToldAboutTheSetting = defaults.bool(forKey: AppSettings.toldAboutTheSettingKey)
        self.asksBeforeStoppingADeploy = AppSettings.storedAsks(AppSettings.asksBeforeStoppingADeployKey, in: defaults)
        self.asksBeforeStoppingAShare = AppSettings.storedAsks(AppSettings.asksBeforeStoppingAShareKey, in: defaults)
        self.assistantAsksBeforeChanging = AppSettings.storedAssistantAsksBeforeChanging(in: defaults)
        self.tipsAreOn = AppSettings.storedTipsAreOn(in: defaults)
        followTheStoreFromNowOn()
    }

    isolated deinit {
        if let storeObserver {
            NotificationCenter.default.removeObserver(storeObserver)
        }
    }

    // MARK: - Functions

    /// Commits the Cloudflare Account ID typed since the last commit: ONE
    /// step from the value at the last commit to the value now, or nothing
    /// when it has not changed (#899 U4d-7b, Russell's ruling of 2026-12-12:
    /// "one step on leaving the box or pressing Return"). Called by the
    /// Deploying pane at Return, at leaving the box, at the pane or the
    /// Settings window closing and at "Use This ID", and by a quit going
    /// ahead (#899 eve-a), which counts as leaving the box.
    ///
    /// Returns what this commit changed in the store, from the value at the
    /// last commit to the value now, or nil when it changed nothing (#899
    /// U4d-78fix): the pane writes its trail line only from this, so a
    /// change an Undo or a Redo made is never credited to Settings.
    @discardableResult
    func commitCloudflareAccountID() -> AccountIDChange? {
        if cloudflareAccountID == committedCloudflareAccountID {
            return nil
        }
        let before: String = committedCloudflareAccountID
        rememberTheChoice(AppSettings.cloudflareAccountIDKey, as: .string(cloudflareAccountID))
        committedCloudflareAccountID = AppSettings.storedAccountID(in: defaults)
        if committedCloudflareAccountID == before {
            return nil
        }
        return AccountIDChange(before: before, after: committedCloudflareAccountID)
    }

    /// Makes one change of a choice ONE step, of one `external` op from the
    /// value as stored to `after`, on the list of the working folder
    /// frontmost now (#899 M3), or the no-folder list with none: the step is the
    /// only writer of the store for these keys. Nothing when the store
    /// already holds `after`, while the property only shows what the store
    /// now holds, or while the hosted tests drive the real app. A step
    /// refused (a list that cannot be written included) leaves the setting
    /// showing what the store holds.
    private func rememberTheChoice(_ key: String, as after: UndoJSON) {
        if isFollowingTheStore || !canRemember {
            return
        }
        let target: String = "preference:" + key
        let preferences: UndoAppPreferences = UndoAppPreferences(store: store)
        var before: UndoJSON? = nil
        switch preferences.read(target) {
        case .value(let stored):
            if stored == after {
                return
            }
            before = stored
        case .notSet, .cannotTell:
            before = nil
        }
        let maker: UndoStepMaker = UndoStepMaker.sheet(AppSettings.changeSettingAction)
        var step: JournaledStep = JournaledStep(maker: maker)
        if let frontFolder = windows().frontFolderURL {
            step = JournaledStep(workingFolder: frontFolder, maker: maker)
        }
        step.places = UndoAppPlaces(preferences: preferences)
        step.setExternal(target, from: before, to: after)
        do {
            try step.make()
        } catch {
            followTheStore()
        }
    }

    /// "Add Them" on the figure add-ons offer: shows `yes` at once, makes
    /// no step yet, and holds the change so the Add Figure Add-Ons step the
    /// press starts carries it (`ObsidianFigureAddOns.install`'s `riding`).
    /// Nothing is held when the store already holds `yes`.
    func holdTheFigureAddOnsChoice(_ answer: ObsidianFigureAddOnsAnswer) {
        let target: String = "preference:" + AppSettings.obsidianFigureAddOnsKey
        let preferences: UndoAppPreferences = UndoAppPreferences(store: store)
        let after: UndoJSON = .string(answer.rawValue)
        var before: UndoJSON? = nil
        if case .value(let stored) = preferences.read(target) {
            before = stored
        }
        isFollowingTheStore = true
        obsidianFigureAddOns = answer
        isFollowingTheStore = false
        if before == after || !canRemember {
            heldFigureAddOnsChoice = nil
            return
        }
        heldFigureAddOnsChoice = HeldChoice(target: target, before: before, after: after, places: preferences)
        heldChoiceIsHandedOver = false
    }

    /// The held choice for the one Add Figure Add-Ons pass that carries it,
    /// once; nil after that, or when none is held.
    func handOverTheFigureAddOnsChoice() -> HeldChoice? {
        if heldChoiceIsHandedOver {
            return nil
        }
        heldChoiceIsHandedOver = heldFigureAddOnsChoice != nil
        return heldFigureAddOnsChoice
    }

    /// The press "Add Them" started is over: if its Add Figure Add-Ons step
    /// did not carry the choice (nothing was added, the step could not be
    /// made, Obsidian did not close), the choice is a step of its own now.
    /// Nothing when no choice is held.
    func releaseTheFigureAddOnsChoice() {
        guard let held = heldFigureAddOnsChoice else {
            return
        }
        heldFigureAddOnsChoice = nil
        heldChoiceIsHandedOver = false
        rememberTheChoice(AppSettings.obsidianFigureAddOnsKey, as: held.after ?? .string(obsidianFigureAddOns.rawValue))
        followTheStore()
    }

    /// The teacher changed the add-ons switch in Settings while an "Add
    /// Them" choice was held (#1075, Russell, pm round 4: "the switch
    /// wins"): the held choice is forgotten, so neither the press's end nor
    /// a pass it was already handed to writes it back. Store echoes never
    /// come here (`isFollowingTheStore`).
    private func dropTheHeldFigureAddOnsChoice() {
        guard let held = heldFigureAddOnsChoice else {
            return
        }
        held.claim.drop()
        heldFigureAddOnsChoice = nil
        heldChoiceIsHandedOver = false
    }

    /// Starts following the store: every change it reports (an Undo or a
    /// Redo of a Settings step, or another `AppSettings` on the same store)
    /// is shown here, without a step. An event from the store, never polling.
    ///
    /// Every store's notice is followed (`object: nil`, #1094 P2), not only
    /// this instance's: an Undo or a Redo writes through an instance of the
    /// store resolved on its own thread, which is a different object from
    /// `defaults` in a state-folder run or a test, and whose notice names
    /// that object. `followTheStore` reads only this store and changes only
    /// what differs, so a notice from any other store changes nothing.
    private func followTheStoreFromNowOn() {
        storeObserver = NotificationCenter.default.addObserver(
            forName: UserDefaults.didChangeNotification, object: nil, queue: nil
        ) { [weak self] _ in
            if Thread.isMainThread {
                MainActor.assumeIsolated {
                    self?.followTheStore()
                }
            } else {
                Task { @MainActor in
                    self?.followTheStore()
                }
            }
        }
    }

    /// Sets each choice the store holds differently, making no step. The
    /// Account ID follows only when the STORE changed since the last commit,
    /// so a change of another key never takes away what is being typed.
    private func followTheStore() {
        isFollowingTheStore = true
        defer {
            isFollowingTheStore = false
        }
        let accountID: String = AppSettings.storedAccountID(in: defaults)
        if accountID != committedCloudflareAccountID {
            committedCloudflareAccountID = accountID
            cloudflareAccountID = accountID
        }
        let modelChoice: AssistModelChoice = AppSettings.storedModelChoice(in: defaults)
        if modelChoice != assistantModelChoice {
            assistantModelChoice = modelChoice
        }
        let spaceLimit: BackupSpaceLimit = AppSettings.storedBackupSpaceLimit(in: defaults)
        if spaceLimit != backupSpaceLimit {
            backupSpaceLimit = spaceLimit
        }
        let opensAt: PreviewOpensAt = AppSettings.storedPreviewOpensAt(in: defaults)
        if opensAt != previewOpensAt {
            previewOpensAt = opensAt
        }
        let figureAddOns: ObsidianFigureAddOnsAnswer = AppSettings.storedFigureAddOns(in: defaults)
        if figureAddOns != obsidianFigureAddOns && heldFigureAddOnsChoice == nil {
            obsidianFigureAddOns = figureAddOns
        }
        let asksADeploy: Bool = AppSettings.storedAsks(AppSettings.asksBeforeStoppingADeployKey, in: defaults)
        if asksADeploy != asksBeforeStoppingADeploy {
            asksBeforeStoppingADeploy = asksADeploy
        }
        let asksAShare: Bool = AppSettings.storedAsks(AppSettings.asksBeforeStoppingAShareKey, in: defaults)
        if asksAShare != asksBeforeStoppingAShare {
            asksBeforeStoppingAShare = asksAShare
        }
        let assistantAsks: Bool = AppSettings.storedAssistantAsksBeforeChanging(in: defaults)
        if assistantAsks != assistantAsksBeforeChanging {
            assistantAsksBeforeChanging = assistantAsks
        }
        let showsTips: Bool = AppSettings.storedTipsAreOn(in: defaults)
        if showsTips != tipsAreOn {
            tipsAreOn = showsTips
        }
    }

    /// Whether tips are shown, as stored: on until the teacher says otherwise.
    static func storedTipsAreOn(in defaults: UserDefaults) -> Bool {
        if defaults.object(forKey: AppSettings.tipsAreOnKey) != nil {
            return defaults.bool(forKey: AppSettings.tipsAreOnKey)
        }
        return true
    }

    /// The Account ID as stored; empty when none.
    static func storedAccountID(in defaults: UserDefaults) -> String {
        return defaults.string(forKey: AppSettings.cloudflareAccountIDKey) ?? ""
    }

    /// The assistant asked for, as stored: `automatic` for none, or for an
    /// unreadable or retired one, rather than refusing to launch.
    static func storedModelChoice(in defaults: UserDefaults) -> AssistModelChoice {
        let storedChoice: String = defaults.string(forKey: AppSettings.assistantModelChoiceKey) ?? ""
        return AssistModelChoice(rawValue: storedChoice) ?? .automatic
    }

    /// The limit as the store has it now, for a removal of backups: never a
    /// copy another process's change has not reached.
    var storedBackupSpaceLimitNow: BackupSpaceLimit {
        return AppSettings.storedBackupSpaceLimit(in: defaults)
    }

    /// Whether the one alert about that limit was answered, as the store has
    /// it now.
    var storedToldAboutBackupSpace: Bool {
        return defaults.bool(forKey: AppSettings.toldAboutBackupSpaceKey)
    }

    /// The limit on what backups use, as stored.
    static func storedBackupSpaceLimit(in defaults: UserDefaults) -> BackupSpaceLimit {
        return BackupSpaceLimit.reading(stored: defaults.string(forKey: AppSettings.backupSpaceLimitKey))
    }

    /// Where Preview opens, as stored.
    static func storedPreviewOpensAt(in defaults: UserDefaults) -> PreviewOpensAt {
        return PreviewStartPage.setting(fromStored: defaults.string(forKey: AppSettings.previewOpensAtKey))
    }

    /// The answer about Obsidian's add-ons, as stored.
    static func storedFigureAddOns(in defaults: UserDefaults) -> ObsidianFigureAddOnsAnswer {
        return ObsidianFigureAddOnsAnswer.reading(stored: defaults.string(forKey: AppSettings.obsidianFigureAddOnsKey))
    }

    /// Whether a stop question is asked, as stored: asked until the teacher
    /// says otherwise.
    static func storedAsks(_ key: String, in defaults: UserDefaults) -> Bool {
        if defaults.object(forKey: key) != nil {
            return defaults.bool(forKey: key)
        }
        return true
    }

    /// Whether the assistant asks before changing anything, as stored: on
    /// unless the teacher has said otherwise, including through the retired
    /// key, which recorded the same answer the other way round.
    static func storedAssistantAsksBeforeChanging(in defaults: UserDefaults) -> Bool {
        if defaults.object(forKey: AppSettings.assistantAsksBeforeChangingKey) != nil {
            return defaults.bool(forKey: AppSettings.assistantAsksBeforeChangingKey)
        }
        return !defaults.bool(forKey: AppSettings.retiredPlanModeOffKey)
    }
}

/// A choice shown in the app and not yet stored, to be carried by the step
/// of the action it starts as one `external` op (#899 U4d-7b): the target,
/// its before and after as stored, and the store it is written in.
nonisolated struct HeldChoice: Sendable {

    // MARK: - Stored properties

    let target: String

    let before: UndoJSON?

    let after: UndoJSON?

    let places: UndoAppPreferences

    /// Shared by every copy of this choice, so a pass it was handed to
    /// learns at its step's making that Settings dropped it (#1075).
    let claim: HeldChoiceClaim = HeldChoiceClaim()
}

/// Who has a held choice: the step that carries it, or Settings, which
/// dropped it (#1075). Whichever comes first wins, under one lock, so the
/// pass and the Settings change never both write the preference.
nonisolated final class HeldChoiceClaim: Sendable {

    // MARK: - Stored properties

    /// Who has the choice so far. Both flags change together under one
    /// `Mutex`, so the compiler checks every read and write (#1094).
    private struct Claim {

        // MARK: - Stored properties

        var isDropped: Bool = false

        var isTaken: Bool = false
    }

    private let claim: Mutex<Claim> = Mutex(Claim())

    // MARK: - Functions

    /// Settings changed the switch: the choice is no longer to be carried.
    func drop() {
        claim.withLock { (state: inout Claim) -> Void in
            if !state.isTaken {
                state.isDropped = true
            }
        }
    }

    /// The pass is making its step: true if it may carry the choice, false
    /// when Settings dropped it first.
    func takeForTheStep() -> Bool {
        return claim.withLock { (state: inout Claim) -> Bool in
            if state.isDropped {
                return false
            }
            state.isTaken = true
            return true
        }
    }
}
