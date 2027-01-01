import Foundation

/// The one job Plantoir has with macOS for every deploy set for later, in
/// every course and working folder (#1062, ruling 357.1).
///
/// macOS shows its "App Background Activity" banner the first time it meets a
/// job, and forgets a job whose file has gone when the Mac restarts. So there
/// is one file, made at the first scheduled deploy, never at launch, and never
/// deleted: scheduling, moving, cancelling, running and undoing only change
/// the dates in it. With nothing waiting it holds none, and macOS starts
/// nothing. It names Plantoir as its owner, which is the name the banner and
/// the row in System Settings show.
///
/// **What to run is not in the job.** Each waiting deploy keeps a note of its
/// own (`ScheduledDeploy.waitingDeploysDirectoryURL()`), the property list
/// that was a job by itself until #1062. When a date comes, macOS starts
/// Plantoir with `lookAfterFlag`, which reads the notes and starts a run for
/// each deploy that is due. macOS starts the same at every login, for a deploy
/// whose time came while the Mac was off or nobody was logged in (ruling
/// 367.2).
///
/// Measured in guests: `#1062` in documentation/07-deployment.md.
nonisolated struct ScheduledDeployJob: Sendable {

    // MARK: - Types

    /// One waiting deploy, read from its note.
    struct Waiting: Equatable, Sendable {

        // MARK: - Stored properties

        let label: String

        /// The note's own `StartCalendarInterval`: month, day, hour, minute.
        let date: [String: Int]

        /// The full moment, as the note spells it.
        let stamp: String

        /// What the note says to run, the program itself left out.
        let arguments: [String]

        let environment: [String: String]
        let workingFolderPath: String
        let logPath: String

        // MARK: - Functions

        /// When this comes due by the clock on the wall, which is how macOS
        /// reads the job's dates: a Mac taken to another time zone runs a
        /// 6:30 deploy at 6:30 there. The date carries no year, so it is the
        /// one nearest the moment the deploy was set for.
        func comesDue(calendar: Calendar) -> Date? {
            guard let moment = ISO8601DateFormatter().date(from: stamp) else {
                return nil
            }
            let year: Int = calendar.component(.year, from: moment)
            var nearest: Date?
            for candidateYear in [year - 1, year, year + 1] {
                var components: DateComponents = DateComponents()
                components.year = candidateYear
                components.month = date["Month"]
                components.day = date["Day"]
                components.hour = date["Hour"]
                components.minute = date["Minute"]
                guard let candidate = calendar.date(from: components) else {
                    continue
                }
                if let best = nearest,
                   abs(best.timeIntervalSince(moment)) <= abs(candidate.timeIntervalSince(moment)) {
                    continue
                }
                nearest = candidate
            }
            return nearest
        }
    }

    /// How one working of the job ended.
    struct Ended {

        // MARK: - Stored properties

        /// Says the job is working for as long as it is held.
        let working: UndoLock

        /// When it last looked for what was due.
        let lookedUntil: Date

        /// The job's file as it was when the work began, or nil when a deploy
        /// was started since.
        let fileMacOSHas: Data?
    }

    // MARK: - Stored properties

    /// The job's name. It does not begin with `ScheduledDeploy.labelPrefix`,
    /// so it is never taken for a section's own deploy.
    static let label: String = "ca.russellgordon.Plantoir.scheduled-deploys"

    /// The app the job belongs to, by its bundle identifier.
    static let owner: String = "ca.russellgordon.Plantoir"

    /// What macOS starts Plantoir with when a date comes.
    static let lookAfterFlag: String = "--look-after-scheduled-deploys"

    /// What the job leaves behind as it ends, to give macOS the dates as they
    /// then stand: it cannot do that itself, since taking the job out of
    /// launchd ends it.
    static let settleFlag: String = "--settle-scheduled-deploys"

    /// Since when macOS has had the job. A deploy whose time came before that
    /// was missed, and is not run late.
    static let loadedSinceKey: String = "PLANTOIR_JOB_LOADED_SINCE"

    /// How close a coming deploy must be for the job to wait for it rather
    /// than end: ending and being given to macOS again takes a moment.
    static let soon: TimeInterval = 5

    /// How often a working job looks for a change to what is waiting.
    static let lookAgainEvery: TimeInterval = 2

    /// Runs `launchctl`, or stands in for it in a test.
    let launchctl: @Sendable ([String]) -> (exitCode: Int32, output: String)

    let now: @Sendable () -> Date

    // MARK: - Computed properties

    /// The logged-in user's own launchd domain, e.g. "gui/501".
    var domainTarget: String {
        return "gui/\(getuid())"
    }

    /// The one file macOS reads.
    static var fileURL: URL {
        return ScheduledDeploy.launchAgentsDirectoryURL().appendingPathComponent("\(label).plist")
    }

    /// Held for the moment it takes to change the job, by any copy of Plantoir.
    static var changeLockURL: URL {
        return ScheduledDeploy.scheduledScriptsDirectoryURL().appendingPathComponent("one-job.lock")
    }

    /// Held for as long as the job is working.
    static var workingLockURL: URL {
        return ScheduledDeploy.scheduledScriptsDirectoryURL().appendingPathComponent("one-job.working")
    }

    // MARK: - Initializer

    init(
        launchctl: @escaping @Sendable ([String]) -> (exitCode: Int32, output: String) = { arguments in
            return LaunchControl.run(arguments: arguments)
        },
        now: @escaping @Sendable () -> Date = { return Date() }
    ) {
        self.launchctl = launchctl
        self.now = now
    }

    // MARK: - What is waiting

    /// Every waiting deploy on this Mac, whichever folder it is for.
    static func waiting() -> [Waiting] {
        let folder: URL = ScheduledDeploy.waitingDeploysDirectoryURL()
        guard let names = try? FileManager.default.contentsOfDirectory(atPath: folder.path) else {
            return []
        }
        var found: [Waiting] = []
        for name in names.sorted() {
            if !name.hasPrefix(ScheduledDeploy.labelPrefix) || !name.hasSuffix(".plist") {
                continue
            }
            if let waiting = waiting(readingNoteAt: folder.appendingPathComponent(name)) {
                found.append(waiting)
            }
        }
        return found
    }

    /// One waiting deploy, or nil when the note says too little to run it.
    static func waiting(readingNoteAt url: URL) -> Waiting? {
        guard let data = try? Data(contentsOf: url),
              let decoded = try? PropertyListSerialization.propertyList(from: data, format: nil),
              let note = decoded as? [String: Any],
              let label = note["Label"] as? String,
              let date = note["StartCalendarInterval"] as? [String: Int],
              let arguments = note["ProgramArguments"] as? [String], arguments.count > 1,
              let environment = note["EnvironmentVariables"] as? [String: String],
              let stamp = environment[ScheduledDeploy.scheduledForKey],
              let workingFolderPath = note["WorkingDirectory"] as? String else {
            return nil
        }
        return Waiting(
            label: label,
            date: date,
            stamp: stamp,
            arguments: Array(arguments.dropFirst()),
            environment: environment,
            workingFolderPath: workingFolderPath,
            logPath: note["StandardOutPath"] as? String ?? ScheduledDeploy.logURL(label: label).path
        )
    }

    // MARK: - Which have been started

    /// The mark that a deploy has been started, kept because its note stays
    /// until the run's script begins, which can be half an hour later (it
    /// waits for the course). It holds the moment, so setting the section
    /// again for another time is a deploy not yet started.
    static func startedMarkURL(label: String) -> URL {
        return ScheduledDeploy.scheduledScriptsDirectoryURL().appendingPathComponent("\(label).started")
    }

    static func hasBeenStarted(_ waiting: Waiting) -> Bool {
        let mark: String? = try? String(contentsOf: startedMarkURL(label: waiting.label), encoding: .utf8)
        return mark == waiting.stamp
    }

    static func markStarted(_ waiting: Waiting) {
        try? Data(waiting.stamp.utf8).write(to: startedMarkURL(label: waiting.label), options: .atomic)
    }

    /// Takes away the marks of deploys that no longer have a note.
    private static func clearOldMarks() {
        let folder: URL = ScheduledDeploy.scheduledScriptsDirectoryURL()
        let names: [String] = (try? FileManager.default.contentsOfDirectory(atPath: folder.path)) ?? []
        let ending: String = ".started"
        for name in names where name.hasPrefix(ScheduledDeploy.labelPrefix) && name.hasSuffix(ending) {
            let label: String = String(name.dropLast(ending.count))
            if !FileManager.default.fileExists(atPath: ScheduledDeploy.plistURL(label: label).path) {
                try? FileManager.default.removeItem(at: folder.appendingPathComponent(name))
            }
        }
    }

    // MARK: - When macOS would not take the job

    /// Left when macOS has been asked twice and has not taken the job back, so
    /// that it is asked again the next time Plantoir opens a folder. Not
    /// worked out from the job being out of launchd: the teacher's own switch
    /// in System Settings does that too, and is not to be overruled.
    static var refusedMarkURL: URL {
        return ScheduledDeploy.scheduledScriptsDirectoryURL().appendingPathComponent("one-job.refused")
    }

    static var wasRefused: Bool {
        return FileManager.default.fileExists(atPath: refusedMarkURL.path)
    }

    /// Leaves the mark, and a line on the trail for each deploy the job holds.
    static func noteTheRefusal(_ refusal: String, holding dates: [[String: Int]], among waiting: [Waiting]) {
        try? Data(refusal.utf8).write(to: refusedMarkURL, options: .atomic)
        for deploy in waiting where dates.contains(deploy.date) {
            guard let moment = ISO8601DateFormatter().date(from: deploy.stamp),
                  let place = ScheduledDeploy.codeAndSection(fromLabel: deploy.label) else {
                continue
            }
            ActivityTrail.note(
                .scheduledDeployCouldNotBeSet,
                "macOS would not take back the scheduled deploy for \(ScheduledDeploy.dayAndTimeText(moment)) "
                    + "after a change; it is asked again when Plantoir next opens a folder (\(refusal))",
                course: place.courseCode, section: place.sectionNumber
            )
        }
    }

    /// Asks macOS again, if it would not take the job the last time.
    func askAgainIfRefused() {
        if ScheduledDeployJob.wasRefused {
            bringUpToDate()
        }
    }

    // MARK: - Which are due

    /// The deploys to start now: their time has come, they have not been
    /// started, and Plantoir had given macOS the job by then. So one whose
    /// time came while the Mac was asleep is run at the wake, and one whose
    /// time came while it was off, or nobody was logged in, at the next login.
    /// One that is too late is due as well: its run is what cancels it and
    /// tells the teacher.
    func due(among waiting: [Waiting], calendar: Calendar = Calendar.current) -> [Waiting] {
        let moment: Date = now()
        var since: Date?
        if let text = ScheduledDeployJob.standing()?.loadedSince {
            since = ISO8601DateFormatter().date(from: text)
        }
        var result: [Waiting] = []
        for deploy in waiting {
            guard let comesDue = deploy.comesDue(calendar: calendar), comesDue <= moment else {
                continue
            }
            if let since, comesDue < since {
                continue
            }
            if ScheduledDeployJob.hasBeenStarted(deploy) {
                continue
            }
            result.append(deploy)
        }
        return result
    }

    /// The dates the job should hold: each time still to come, once, the
    /// soonest first.
    func datesToHold(among waiting: [Waiting], calendar: Calendar = Calendar.current) -> [[String: Int]] {
        let moment: Date = now()
        var coming: [(comesDue: Date, date: [String: Int])] = []
        for deploy in waiting {
            guard let comesDue = deploy.comesDue(calendar: calendar), comesDue > moment else {
                continue
            }
            if ScheduledDeployJob.hasBeenStarted(deploy) {
                continue
            }
            coming.append((comesDue: comesDue, date: deploy.date))
        }
        coming.sort { first, second in
            return first.comesDue < second.comesDue
        }
        var dates: [[String: Int]] = []
        for one in coming where !dates.contains(one.date) {
            dates.append(one.date)
        }
        return dates
    }

    // MARK: - The file

    /// What the file on disk holds, or nil when there is none.
    static func standing() -> (data: Data, dates: [[String: Int]], loadedSince: String?)? {
        guard let data = try? Data(contentsOf: fileURL) else {
            return nil
        }
        let decoded: Any? = try? PropertyListSerialization.propertyList(from: data, format: nil)
        let plist: [String: Any] = decoded as? [String: Any] ?? [:]
        let environment: [String: String] = plist["EnvironmentVariables"] as? [String: String] ?? [:]
        return (
            data: data,
            dates: plist["StartCalendarInterval"] as? [[String: Int]] ?? [],
            loadedSince: environment[loadedSinceKey]
        )
    }

    /// The job, as a property list.
    ///
    /// `startsWhenLoaded` is true in the file that stays, which macOS loads at
    /// each login: that is the start a missed deploy goes out by. It is false
    /// while Plantoir gives the job to macOS itself, so that setting or
    /// changing a deploy starts nothing.
    static func propertyList(
        dates: [[String: Int]], loadedSince: String, startsWhenLoaded: Bool
    ) -> [String: Any] {
        var plist: [String: Any] = [:]
        plist["Label"] = label
        plist["AssociatedBundleIdentifiers"] = owner
        plist["ProgramArguments"] = [program, lookAfterFlag]
        plist["StartCalendarInterval"] = dates
        plist["EnvironmentVariables"] = [loadedSinceKey: loadedSince]
        plist["StandardOutPath"] = ScheduledDeploy.logURL(label: label).path
        plist["StandardErrorPath"] = ScheduledDeploy.logURL(label: label).path
        plist["RunAtLoad"] = startsWhenLoaded
        // The helper left at the end (`settleFlag`) must outlive the job.
        plist["AbandonProcessGroup"] = true
        return plist
    }

    /// This copy of Plantoir's own program. Run by its own signed binary, a
    /// deploy may read a working folder macOS protects, the Desktop's for one.
    static var program: String {
        return Bundle.main.executableURL?.path ?? "/bin/bash"
    }

    // MARK: - Bringing the job up to date

    /// Makes the job hold the dates of what is waiting now, and gives it to
    /// macOS when that changed it. Returns nil, or what macOS said when it
    /// would not take the job, which then stands as it did before.
    ///
    /// `label` is a deploy that no longer waits though its note may still be
    /// there: a cancel takes the job's date away before the note.
    /// `lookedUntil` is given as the job ends: what came due by then, it has
    /// seen to, and only a deploy whose time came after is started again.
    @discardableResult
    func bringUpToDate(leavingOut label: String? = nil, lookedUntil: Date? = nil) -> String? {
        do {
            let lock: UndoLock = try ScheduledDeployJob.takeChangeLock()
            defer {
                lock.release()
            }
            return bringUpToDateHoldingTheLock(leavingOut: label, lookedUntil: lookedUntil)
        } catch {
            return error.localizedDescription
        }
    }

    private func bringUpToDateHoldingTheLock(leavingOut label: String?, lookedUntil: Date?) -> String? {
        var waiting: [Waiting] = []
        for deploy in ScheduledDeployJob.waiting() where deploy.label != label {
            waiting.append(deploy)
        }
        let dates: [[String: Int]] = datesToHold(among: waiting)
        let standing = ScheduledDeployJob.standing()
        if standing == nil && dates.isEmpty {
            // Never made before the first scheduled deploy.
            return nil
        }
        ScheduledDeployJob.clearOldMarks()
        // While the job is working, macOS cannot be given it again without
        // ending it. The file is put right, and the job sees to the rest.
        if ScheduledDeployJob.isWorking() {
            return writeFile(dates: dates, loadedSince: standing?.loadedSince ?? stampNow())
        }
        // One macOS refused is still the teacher's: a deploy whose time came
        // since is run late, as after a sleep, and not taken for missed.
        let wasLoaded: Bool = standing != nil && (isLoaded() || ScheduledDeployJob.wasRefused)
        var loadedSince: String = stampNow()
        if wasLoaded, let before = standing?.loadedSince {
            loadedSince = before
        }
        // Always given again, even when the file already holds these dates:
        // it may have been put right while the job was working, and then
        // macOS has not read it since.
        if let problem = writeFile(dates: dates, loadedSince: loadedSince) {
            return problem
        }
        if let refusal = giveToMacOS(dates: dates, loadedSince: loadedSince) {
            guard let standing else {
                // It never was the job that stays, and macOS would load it at
                // the next login for a deploy that was never set.
                try? FileManager.default.removeItem(at: ScheduledDeployJob.fileURL)
                return refusal
            }
            if let again = giveToMacOS(
                dates: standing.dates, loadedSince: standing.loadedSince ?? loadedSince
            ) {
                ScheduledDeployJob.noteTheRefusal(again, holding: standing.dates, among: waiting)
                return refusal
            }
            if standing.dates != dates {
                try? FileManager.default.removeItem(at: ScheduledDeployJob.refusedMarkURL)
                return refusal
            }
            // The same dates, taken the second time: nothing was refused.
        }
        try? FileManager.default.removeItem(at: ScheduledDeployJob.refusedMarkURL)
        // A deploy whose time came while the job was being changed, or just
        // before (a Mac waking up), has lost the start macOS had for it.
        var lostItsStart: Bool = false
        for deploy in due(among: waiting) {
            if let lookedUntil, let comesDue = deploy.comesDue(calendar: Calendar.current), comesDue <= lookedUntil {
                continue
            }
            lostItsStart = true
        }
        if wasLoaded && lostItsStart {
            _ = launchctl(["kickstart", "\(domainTarget)/\(ScheduledDeployJob.label)"])
        }
        return nil
    }

    private func stampNow() -> String {
        return ISO8601DateFormatter().string(from: now())
    }

    private func isLoaded() -> Bool {
        return launchctl(["print", "\(domainTarget)/\(ScheduledDeployJob.label)"]).exitCode == 0
    }

    private func writeFile(
        dates: [[String: Int]], loadedSince: String, startsWhenLoaded: Bool = true
    ) -> String? {
        do {
            let data: Data = try PropertyListSerialization.data(
                fromPropertyList: ScheduledDeployJob.propertyList(
                    dates: dates, loadedSince: loadedSince, startsWhenLoaded: startsWhenLoaded
                ),
                format: .xml, options: 0
            )
            try FileManager.default.createDirectory(
                at: ScheduledDeployJob.fileURL.deletingLastPathComponent(), withIntermediateDirectories: true
            )
            try data.write(to: ScheduledDeployJob.fileURL, options: .atomic)
        } catch {
            return error.localizedDescription
        }
        return nil
    }

    /// Writes the job and gives it to macOS, which starts nothing now and
    /// starts it at the next login: launchd keeps what it read, and reads the
    /// file again only then.
    private func giveToMacOS(dates: [[String: Int]], loadedSince: String) -> String? {
        _ = writeFile(dates: dates, loadedSince: loadedSince, startsWhenLoaded: false)
        defer {
            _ = writeFile(dates: dates, loadedSince: loadedSince)
        }
        _ = launchctl(["bootout", "\(domainTarget)/\(ScheduledDeployJob.label)"])
        let result = launchctl(["bootstrap", domainTarget, ScheduledDeployJob.fileURL.path])
        if result.exitCode == 0 {
            return nil
        }
        let message: String = result.output.trimmingCharacters(in: .whitespacesAndNewlines)
        return message.isEmpty ? "launchctl exited with code \(result.exitCode)." : message
    }

    // MARK: - The locks

    static func takeChangeLock() throws -> UndoLock {
        try FileManager.default.createDirectory(
            at: changeLockURL.deletingLastPathComponent(), withIntermediateDirectories: true
        )
        return try UndoLock.take(at: changeLockURL, waitingAtMost: 10)
    }

    /// Whether the job is working now. Asked, and the lock taken by the job,
    /// only while the change lock is held, so a look is never mistaken for it.
    static func isWorking() -> Bool {
        do {
            let lock: UndoLock = try UndoLock.take(at: workingLockURL, waitingAtMost: 0)
            lock.release()
            return false
        } catch UndoJournalError.lockBusy {
            return true
        } catch {
            return false
        }
    }

    // MARK: - When a date comes

    /// Starts every deploy that is due, side by side, and stays until they
    /// have ended.
    ///
    /// It stays for two reasons. A run reads a teacher's files by the
    /// permission Plantoir has, which macOS gives it through the program it
    /// started, this one. And launchd starts nothing for a job that is
    /// already working, so a deploy whose time comes meanwhile is started
    /// from here.
    ///
    /// `start` returns whether the run it started is still working, or nil
    /// when it could not be started.
    ///
    /// Returns the lock that says the job is working, for the caller to hold
    /// until its process ends, when it last looked for what was due, and the
    /// file as macOS had it, or nil when a deploy was started and macOS must
    /// be given the dates again. Nil when another is working already.
    @discardableResult
    func lookAfterDeploys(
        start: (Waiting) -> (() -> Bool)?,
        pause: (TimeInterval) -> Void = { seconds in Thread.sleep(forTimeInterval: seconds) }
    ) -> Ended? {
        guard let taken = takeWorkingLock() else {
            return nil
        }
        var runs: [() -> Bool] = []
        // Beside the marks on disk, so that one which cannot be written (a
        // full disk) does not start the same deploy at every look.
        var startedHere: [Waiting] = []
        var lookedUntil: Date = now()
        while true {
            var stillWorking: [() -> Bool] = []
            for run in runs where run() {
                stillWorking.append(run)
            }
            runs = stillWorking

            var untilTheNext: TimeInterval?
            if let lock = try? ScheduledDeployJob.takeChangeLock() {
                let waiting: [Waiting] = ScheduledDeployJob.waiting()
                lookedUntil = now()
                var dueNow: [Waiting] = []
                for deploy in due(among: waiting) where !startedHere.contains(deploy) {
                    dueNow.append(deploy)
                }
                for deploy in dueNow {
                    ScheduledDeployJob.markStarted(deploy)
                    startedHere.append(deploy)
                    if let run = start(deploy) {
                        runs.append(run)
                    }
                }
                if !dueNow.isEmpty {
                    // So a Mac that restarts in the middle comes back with
                    // none of these in the job.
                    _ = writeFile(
                        dates: datesToHold(among: waiting),
                        loadedSince: ScheduledDeployJob.standing()?.loadedSince ?? stampNow()
                    )
                }
                untilTheNext = timeUntilTheNext(among: waiting)
                lock.release()
            }

            let oneIsSoon: Bool = (untilTheNext ?? .infinity) <= ScheduledDeployJob.soon
            if runs.isEmpty && !oneIsSoon {
                return Ended(
                    working: taken.working, lookedUntil: lookedUntil,
                    fileMacOSHas: startedHere.isEmpty ? taken.file : nil
                )
            }
            pause(min(ScheduledDeployJob.lookAgainEvery, max(0.05, untilTheNext ?? .infinity)))
        }
    }

    private func takeWorkingLock() -> (working: UndoLock, file: Data?)? {
        guard let change = try? ScheduledDeployJob.takeChangeLock() else {
            return nil
        }
        defer {
            change.release()
        }
        guard let working = try? UndoLock.take(at: ScheduledDeployJob.workingLockURL, waitingAtMost: 0) else {
            return nil
        }
        return (working: working, file: ScheduledDeployJob.standing()?.data)
    }

    /// Whether macOS already has the dates as they stand, as at a login with
    /// nothing to send. The job then lets go of its lock here and leaves no
    /// helper, so that it is not given to macOS again at every login.
    func leavesNothingToSettle(_ ended: Ended) -> Bool {
        guard let file = ended.fileMacOSHas, let change = try? ScheduledDeployJob.takeChangeLock() else {
            return false
        }
        defer {
            change.release()
        }
        guard let standing = ScheduledDeployJob.standing(), standing.data == file,
              standing.dates == datesToHold(among: ScheduledDeployJob.waiting()) else {
            return false
        }
        // While no change can be under way, so that the next one finds the
        // job no longer working and gives it to macOS itself.
        ended.working.release()
        return true
    }

    private func timeUntilTheNext(among waiting: [Waiting]) -> TimeInterval? {
        let moment: Date = now()
        var nearest: TimeInterval?
        for deploy in waiting {
            guard let comesDue = deploy.comesDue(calendar: Calendar.current), comesDue > moment else {
                continue
            }
            let away: TimeInterval = comesDue.timeIntervalSince(moment)
            nearest = min(nearest ?? away, away)
        }
        return nearest
    }

    // MARK: - Run by macOS

    /// What macOS starts when a date comes, and at each login. Never returns,
    /// and never becomes an app.
    static func lookAfterThenLeave() -> Never {
        let job: ScheduledDeployJob = ScheduledDeployJob()
        guard let ended = job.lookAfterDeploys(start: startRun) else {
            exit(0)
        }
        if job.leavesNothingToSettle(ended) {
            exit(0)
        }
        // The lock is never let go of here: the kernel does that as this
        // process ends, which is what the helper waits for. (The helper does
        // not have it: its file is closed in every process started from here.)
        withExtendedLifetime(ended.working) {
            let helper: Process = Process()
            helper.executableURL = URL(fileURLWithPath: program)
            helper.arguments = [settleFlag, ISO8601DateFormatter().string(from: ended.lookedUntil)]
            do {
                try helper.run()
            } catch {
                noteTheRefusal(
                    error.localizedDescription, holding: standing()?.dates ?? [], among: waiting()
                )
            }
            exit(0)
        }
        // Never reached: the process ends above, while the lock is held.
        exit(0)
    }

    /// Waits for the job to have ended, gives macOS the dates as they stand,
    /// and leaves.
    static func settleThenLeave() -> Never {
        waitUntilTheJobHasEnded()
        ScheduledDeployJob().bringUpToDate(lookedUntil: lookedUntil(from: CommandLine.arguments))
        exit(0)
    }

    /// Returns when nothing holds the lock a working job holds until its
    /// process ends. The kernel wakes this as the lock comes free.
    static func waitUntilTheJobHasEnded() {
        while true {
            do {
                let lock: UndoLock = try UndoLock.take(at: workingLockURL, waitingAtMost: 3600)
                lock.release()
                return
            } catch UndoJournalError.lockBusy {
                // A long deploy. Wait on.
                continue
            } catch {
                return
            }
        }
    }

    /// The moment the helper was given, or nil.
    static func lookedUntil(from arguments: [String]) -> Date? {
        guard let index = arguments.firstIndex(of: settleFlag), index + 1 < arguments.count else {
            return nil
        }
        return ISO8601DateFormatter().date(from: arguments[index + 1])
    }

    /// Starts one deploy's run as launchd started it when each had a job of
    /// its own: the same arguments, folder and environment, its output at the
    /// end of its own log.
    static func startRun(_ deploy: Waiting) -> (() -> Bool)? {
        return startRun(deploy, program: program)
    }

    static func startRun(_ deploy: Waiting, program: String) -> (() -> Bool)? {
        let process: Process = Process()
        process.executableURL = URL(fileURLWithPath: program)
        process.arguments = deploy.arguments
        process.currentDirectoryURL = URL(fileURLWithPath: deploy.workingFolderPath)
        var environment: [String: String] = ProcessInfo.processInfo.environment
        environment[loadedSinceKey] = nil
        for (name, value) in deploy.environment {
            environment[name] = value
        }
        process.environment = environment
        process.standardInput = FileHandle.nullDevice
        if let log = logToAppendTo(path: deploy.logPath) {
            process.standardOutput = log
            process.standardError = log
        }
        do {
            try process.run()
        } catch {
            FileHandle.standardError.write(Data(
                "Plantoir could not start the scheduled deploy \(deploy.label): \(error.localizedDescription)\n".utf8
            ))
            return nil
        }
        return {
            return process.isRunning
        }
    }

    /// The log, made when it is not there, written to at its end whoever else
    /// writes to it.
    private static func logToAppendTo(path: String) -> FileHandle? {
        try? FileManager.default.createDirectory(
            at: URL(fileURLWithPath: path).deletingLastPathComponent(), withIntermediateDirectories: true
        )
        let descriptor: Int32 = open(path, O_WRONLY | O_CREAT | O_APPEND | O_CLOEXEC, 0o644)
        if descriptor < 0 {
            return nil
        }
        return FileHandle(fileDescriptor: descriptor, closeOnDealloc: true)
    }

    // MARK: - Ending a run

    /// Ends the run of one deploy, if it is working, as taking its own job
    /// out of launchd did (#409): the script it started carries on by itself.
    static func endTheRun(label: String) {
        for sighting in SameExecutableProcesses.sightings(ofExecutableAt: program) {
            guard isTheRun(ofLabel: label, arguments: sighting.arguments) else {
                continue
            }
            kill(sighting.pid, SIGTERM)
            // Gone before this returns, so it can no longer touch a deploy
            // set after it. SIGKILL if it will not go, as launchd does.
            let giveUp: Date = Date().addingTimeInterval(5)
            while SameExecutableProcesses.executablePath(of: sighting.pid) != nil {
                if Date() > giveUp {
                    kill(sighting.pid, SIGKILL)
                    break
                }
                Thread.sleep(forTimeInterval: 0.02)
            }
        }
    }

    static func isTheRun(ofLabel label: String, arguments: [String]) -> Bool {
        guard let script = ScheduledDeploy.requestedScript(from: arguments) else {
            return false
        }
        return ScheduledDeploy.label(fromScriptPath: script) == label
    }
}
