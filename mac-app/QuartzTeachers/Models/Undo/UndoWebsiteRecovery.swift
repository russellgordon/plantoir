import Foundation
import Synchronization

/// #1071 D4a's review, MEDIUM 1: an Undo or Redo Deploy cut off by a crash
/// or Force Quit after a website was set is finished or set back by the same
/// recovery as any step, through the web host. It runs in the background
/// after the launch's (or a folder opening's, or an action's) own recovery,
/// so nothing waits for a host: not the launch, not the first window, not a
/// reading. When the host cannot be reached, the step is left in flight and
/// tried again at the next launch, opening or change.
nonisolated enum UndoWebsiteRecovery {

    // MARK: - Stored properties

    /// What recovery keeps between calls, under one lock: the app sets the
    /// host at launch and a test sets a fake, while a background settling
    /// may be reading it.
    struct State: Sendable {

        // MARK: - Stored properties

        /// Makes the host recovery reads: set by the app at launch, never
        /// under the test host (no test reaches a real host); a test sets a
        /// fake.
        var makeHost: (@Sendable () -> UndoWebsiteHost)? = nil

        /// The lists a background settling is running on, by folder path.
        var settling: Set<String> = []
    }

    private static let state: Mutex<State> = Mutex(State())

    // MARK: - Functions

    static func useHost(_ make: (@Sendable () -> UndoWebsiteHost)?) {
        state.withLock { (recovery: inout State) -> Void in
            recovery.makeHost = make
        }
    }

    static func host() -> UndoWebsiteHost? {
        let make: (@Sendable () -> UndoWebsiteHost)? = state.withLock { (recovery: inout State) -> (@Sendable () -> UndoWebsiteHost)? in
            return recovery.makeHost
        }
        guard let make else {
            return nil
        }
        return make()
    }

    /// Whether `journal` holds a step in flight, whose process is gone,
    /// that sets a website.
    static func holdsACutOffWebsiteStep(_ journal: UndoJournal) -> Bool {
        return !cutOffWebsiteSteps(journal).isEmpty
    }

    /// Each step in flight on `journal`, whose process is gone, that sets
    /// a website.
    static func cutOffWebsiteSteps(_ journal: UndoJournal) -> [UndoStep] {
        guard let fold = try? journal.read() else {
            return []
        }
        var steps: [UndoStep] = []
        for record in fold.stepsOnTheList where record.isReadable && record.phase.isInFlight {
            guard let process = record.process, !journal.processIsAlive(process) else {
                continue
            }
            var setsAWebsite: Bool = false
            for op in record.step.ops {
                if op.knownKind == .external, let target = op.target, UndoDeployStep.isWebsiteTarget(target) {
                    setsAWebsite = true
                }
            }
            if setsAWebsite {
                steps.append(record.step)
            }
        }
        return steps
    }

    /// The one-page versions the lines of each cut-off step name (#1071
    /// D4d), by target: what stood in for a first deploy's website, named
    /// before (Netlify) or at (Cloudflare Pages) its upload.
    static func standInsOfCutOffSteps(_ journal: UndoJournal) -> [String: UndoJSON] {
        var result: [String: UndoJSON] = [:]
        guard let fold = try? journal.read() else {
            return result
        }
        for step in cutOffWebsiteSteps(journal) {
            guard let record = fold.records[step.seq] else {
                continue
            }
            for (target, version) in record.stoodIn {
                result[target] = version
            }
        }
        return result
    }

    /// #1071 D4e: the one pages live on Cloudflare Pages for cut-off Undos
    /// of a first deploy whose lines name none (Plantoir was stopped
    /// mid-upload), known by their message, by target.
    static func onePagesLiveByTheirMessage(_ journal: UndoJournal, host: UndoWebsiteHost) async -> [String: UndoJSON] {
        var result: [String: UndoJSON] = [:]
        let known: [String: UndoJSON] = standInsOfCutOffSteps(journal)
        for step in cutOffWebsiteSteps(journal) {
            for op in step.ops where op.knownKind == .external && op.valueBefore == .null {
                guard let target = op.target, UndoDeployStep.isWebsiteTarget(target), known[target] == nil,
                      let destination = UndoDeployStep.destination(ofTarget: target), destination != "netlify",
                      let named = UndoWebsitePlace.parts(of: op.valueAfter, destination: destination) else {
                    continue
                }
                if let version = await host.onePageLive(destination: destination, site: named.site) {
                    result[target] = UndoWebsitePlace.version(version, site: named.site, destination: destination)
                }
            }
        }
        return result
    }

    /// The key of `journal`'s background tries on `UndoRefusedSwaps`'
    /// schedule.
    static func scheduleKey(of journal: UndoJournal) -> String {
        return "website settling#" + journal.folderURL.standardizedFileURL.path
    }

    /// Settles each such step through the host, holding its lease as any
    /// recovery does. Returns how many steps it settled.
    ///
    /// D4a fix's review, MEDIUM A: the host is read before the list's lock
    /// is taken, under the steps' leases, as the menu's move reads it; inside
    /// the lock only a roll-back is sent. A host that did not answer is
    /// asked again only on the refused-swap schedule, so a host that is down
    /// is not asked at every change.
    @discardableResult
    @concurrent
    static func settle(
        _ journal: UndoJournal,
        resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL?
    ) async -> Int {
        guard let host = host() else {
            return 0
        }
        let steps: [UndoStep] = cutOffWebsiteSteps(journal)
        if steps.isEmpty {
            return 0
        }
        let key: String = scheduleKey(of: journal)
        if !UndoRefusedSwaps.isDue(key, now: Date()) {
            return 0
        }
        let watching: UndoWebsiteAnswerWatcher = UndoWebsiteAnswerWatcher(base: host)
        let places: UndoMovePlaces = UndoMovePlaces(website: watching)
        // A cut-off Undo of a first deploy is judged against the one page
        // its lines name (#1071 D4d).
        places.standIns.know(standInsOfCutOffSteps(journal))
        let leases: [UndoStepLease] = await UndoRecoveryLeases.leasesOfWhatItMayMove(
            journal, resolveRoot: resolveRoot, settlingStepsLeftHere: false
        )
        await MainActor.run {
            for lease in leases {
                CourseActivity.beginUndoMove(lease)
            }
        }
        for step in steps {
            await places.readAhead(step)
        }
        // Plantoir stopped mid-upload: a Cloudflare one page no line names
        // is known by its message (#1071 D4e).
        places.standIns.know(await onePagesLiveByTheirMessage(journal, host: watching))
        let settled: Int = await UndoRecoveryLeases.recoverHolding(journal, resolveRoot: resolveRoot, places: places)
        await MainActor.run {
            for lease in leases {
                CourseActivity.endUndoMove(lease)
            }
        }
        if watching.metAHostThatDidNotAnswer() {
            UndoRefusedSwaps.noteARefusal(key, now: Date())
        } else {
            UndoRefusedSwaps.forget(key)
        }
        return settled
    }

    /// `settle` in the background, awaited by nothing; one at a time per
    /// list.
    static func startSettling(
        _ journal: UndoJournal,
        resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL?
    ) {
        let key: String = journal.folderURL.path
        let (hasAHost, alreadyRunning): (Bool, Bool) = state.withLock { (recovery: inout State) -> (Bool, Bool) in
            let hasAHost: Bool = recovery.makeHost != nil
            let alreadyRunning: Bool = recovery.settling.contains(key)
            if hasAHost && !alreadyRunning {
                recovery.settling.insert(key)
            }
            return (hasAHost, alreadyRunning)
        }
        if !hasAHost || alreadyRunning {
            return
        }
        Task.detached {
            await UndoWebsiteRecovery.settle(journal, resolveRoot: resolveRoot)
            UndoWebsiteRecovery.finishedSettling(key)
        }
    }

    /// Only for tests: forgets when `journal`'s settling may try again.
    static func forgetTheSchedule(of journal: UndoJournal) {
        UndoRefusedSwaps.forget(scheduleKey(of: journal))
    }

    static func finishedSettling(_ key: String) {
        state.withLock { (recovery: inout State) -> Void in
            recovery.settling.remove(key)
        }
    }
}

/// A host that notes whether any reading or roll-back met a host that did
/// not answer (D4a fix's review, MEDIUM A): the background settling then
/// waits its turn on the refused-swap schedule before asking again.
nonisolated final class UndoWebsiteAnswerWatcher: UndoWebsiteHost, Sendable {

    // MARK: - Stored properties

    let base: UndoWebsiteHost

    private let didNotAnswer: Mutex<Bool> = Mutex(false)

    // MARK: - Initializer

    init(base: UndoWebsiteHost) {
        self.base = base
    }

    // MARK: - Functions

    func metAHostThatDidNotAnswer() -> Bool {
        return didNotAnswer.withLock { (didNot: inout Bool) -> Bool in
            return didNot
        }
    }

    func live(destination: String, site: String) -> UndoWebsiteLive {
        return noted(base.live(destination: destination, site: site))
    }

    func liveAhead(destination: String, site: String) async -> UndoWebsiteLive {
        let live: UndoWebsiteLive = await base.liveAhead(destination: destination, site: site)
        return noted(live)
    }

    func makeLive(destination: String, site: String, version: String) -> Bool {
        let madeLive: Bool = base.makeLive(destination: destination, site: site, version: version)
        if !madeLive {
            noteItDidNotAnswer()
        }
        return madeLive
    }

    func putBack(_ request: UndoPutBackRequest) -> UndoPutBackAnswer {
        let answer: UndoPutBackAnswer = base.putBack(request)
        if answer == .notPutBack {
            noteItDidNotAnswer()
        }
        return answer
    }

    func standIn(destination: String, site: String, page: UndoOnePage) -> String? {
        let made: String? = base.standIn(destination: destination, site: site, page: page)
        if made == nil {
            noteItDidNotAnswer()
        }
        return made
    }

    func standInAhead(destination: String, site: String, page: UndoOnePage) async -> String? {
        let made: String? = await base.standInAhead(destination: destination, site: site, page: page)
        if made == nil {
            noteItDidNotAnswer()
        }
        return made
    }

    func onePageLive(destination: String, site: String) async -> String? {
        return await base.onePageLive(destination: destination, site: site)
    }

    private func noted(_ live: UndoWebsiteLive) -> UndoWebsiteLive {
        if live == UndoWebsiteLive.notAnswered {
            noteItDidNotAnswer()
        }
        return live
    }

    private func noteItDidNotAnswer() {
        didNotAnswer.withLock { (didNot: inout Bool) -> Void in
            didNot = true
        }
    }
}
