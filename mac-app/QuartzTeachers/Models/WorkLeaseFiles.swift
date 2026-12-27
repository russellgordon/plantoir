import Foundation

/// The build, preview and publish leases, as files: where they live, what
/// they are called, how one is written, and which of them stand in the way of
/// a build (#156).
///
/// A work lease is a file under `courses/.internal/activity/` saying which
/// process is doing what to a course, so that the window, the in-app
/// assistant, a publish set for later and an assistant working from another
/// app (`Plantoir --mcp-stdio`, which is a separate process with memory of its
/// own) never build one course at once. Two builds of one section clear and
/// rewrite the same folder, so the loser serves a half-written site or
/// publishes files the other has just deleted — and nothing fails loudly.
///
/// **The format is Windows' `WorkLease` and #245's.** `contracts/file-formats
/// .json` → `workLease` is the shape, and `ProcessLiveness` is the one reader
/// of whether a lease's owner is still alive; nothing here reads a process of
/// its own. What this type adds is the DECLINE rule — `contracts/shared-rules
/// .json` → `workLeases.declining` — as a pure function the contract's cases
/// run against.
///
/// Nonisolated and pure where it can be, so the scheduled publish (which
/// runs with no main-actor app at all) and the tests share it.
nonisolated enum WorkLeaseFiles {

    // MARK: - Types

    /// One lease another process holds on a course.
    struct Holding: Equatable, Sendable {

        // MARK: - Stored properties

        /// build, preview, publish or assist.
        let kind: String

        let pid: Int32

        /// The lease's third line — the moment it was taken, in .NET's "O"
        /// shape — or nil when the file has none.
        let moment: String?

        /// An `assist` lease's fifth line: the key of the outside door whose
        /// session holds the course ("claude", "codex", "copilot"), so the
        /// busy sentences can name it (#783). Nil for every other kind, and
        /// for an `assist` lease that names none (an older Plantoir, or
        /// Windows until it writes one) or names a door nobody has.
        var assistant: String? = nil

        /// A build, preview or publish lease's sixth line: the sections this
        /// owner holds the kind for, each with its own moment (#835). Nil
        /// when the lease names none (Windows, an older Plantoir, course-wide
        /// work, a line that does not read): then it holds the WHOLE course.
        var sections: [SectionEntry]? = nil

        /// A publish lease's seventh line (#836): its owner is a deploy set
        /// for later, running now. Nothing about who may build follows from
        /// it; it is what the window tells the teacher by.
        var isAScheduledDeploy: Bool = false

        // MARK: - Functions

        /// The entry for one section, or nil when the lease names sections
        /// and this is not one of them.
        func entry(forSection section: Int) -> SectionEntry? {
            guard let sections else {
                return nil
            }
            for entry in sections where entry.section == section {
                return entry
            }
            return nil
        }

        /// Whether this lease holds a section: always, when it names no
        /// sections (it holds the whole course); otherwise only the ones it
        /// names. A nil section is a course-wide question, which every lease
        /// of the course holds.
        func holds(section: Int?) -> Bool {
            guard let section, sections != nil else {
                return true
            }
            return entry(forSection: section) != nil
        }

        /// The moment the take-then-check compares for a question about one
        /// section: that section's own entry when the lease names it, and
        /// line 3 otherwise. Line 3 is the moment the FILE was first written,
        /// never later than any entry in it, so a course-wide question reads
        /// the lease as early as it can be, which holds more, never less.
        func moment(forSection section: Int?) -> String? {
            if let section, let entry = entry(forSection: section) {
                return entry.moment
            }
            return moment
        }
    }

    /// One section a lease's sixth line names (#835): the section, the
    /// moment this owner took it, and, on a preview lease, the container
    /// port the preview is served on.
    struct SectionEntry: Equatable, Hashable, Sendable {

        // MARK: - Stored properties

        let section: Int

        /// In line 3's shape, so the tiebreak compares like with like.
        let moment: String

        /// A preview lease's container port (8081 to 8084), nil otherwise.
        var port: Int? = nil
    }

    /// This process's own claim, which the tiebreak compares against.
    struct Claim: Equatable, Sendable {

        // MARK: - Stored properties

        /// The moment this process wrote its own `build` lease.
        let moment: String

        let pid: Int32
    }

    /// Which question is being asked of the leases.
    enum Asker: Sendable {

        /// A build this process is about to start, from the window, the
        /// in-app assistant or an assistant working from another app.
        case aBuild

        /// A publish set for later, which waits rather than declines.
        case aScheduledPublish

        /// A deploy asked for by an outside assistant (#433, Russell
        /// 2026-10-03): declined only while a site is being BUILT. A preview
        /// the teacher is merely reading does not hold it back — the deploy
        /// ends that section's preview, as the window's own Deploy does.
        case anOutsideDeploy
    }

    /// What a CHANGE asked for by an outside assistant (Claude, Codex or GitHub Copilot,
    /// through `Plantoir --mcp-stdio`) meets in the other programs' leases
    /// (#433). Not a question about building: the change writes pages, and
    /// what it is held back by is a site actually being built.
    enum OutsideChangeMeets: Equatable, Sendable {

        /// Nothing in the way.
        case clear

        /// Another program is building the course — a preview that is still
        /// being built (it holds `build` beside `preview`), or a deploy
        /// (`build` and `publish`). The change is held back.
        case building(Holding)

        /// Another program has a preview of the course up and has FINISHED
        /// building it — `preview` with no `build` beside it. The teacher is
        /// reading it; the change goes ahead and the preview is left alone.
        case previewServed(Holding)
    }

    /// The kinds that mean a site is being built right now (#433). A served
    /// preview holds `preview` only, so it is not here.
    static let kindsThatMeanBuilding: [String] = ["build", "publish"]

    // MARK: - Stored properties

    /// The word a lease's sixth line begins with (#835). A line that does
    /// not begin with it names no sections.
    static let sectionsLineTag: String = "sections"

    /// The kinds whose leases may name sections. `assist`, `import` and
    /// `copy` are about the whole course or a folder, never a section.
    static let kindsThatMayNameSections: [String] = ["build", "preview", "publish"]

    /// The kinds this side writes.
    static let buildKind: String = "build"
    static let previewKind: String = "preview"
    static let publishKind: String = "publish"

    /// A course being copied. This app only reads it.
    static let copyKind: String = "copy"

    /// The lease an assistant session holds on the course it is revising —
    /// on the mac, `Plantoir --mcp-stdio` holds it on the course the Claude or
    /// Codex door named in `AssistMCPServer.doorCourseVariable` (#458), as
    /// Windows' `plantoir-mcp` does. Never a lock, and never in a build's
    /// way: it greys the Revise items and the structural work on that
    /// course in the OTHER programs (`CourseActivity.structuralHoldReason`),
    /// and it is what makes the session's held-backup record count.
    static let assistKind: String = "assist"

    /// The end of a held-backup record's name: `<COURSE>.held-backup.<pid>`
    /// (#283 for another program, #458 on the mac). No `.lease` suffix, so
    /// no lease reader ever mistakes one for a lease.
    static let heldBackupRecordMarker: String = "held-backup"

    /// What stands in the way of a BUILD started here.
    ///
    /// `build` because two builds of one section clear the same folder.
    /// `publish` because a publish uploads what its build wrote — both apps
    /// hold `build` beside it for the whole deploy, so it adds nothing today,
    /// and it is here so a holder that ever released `build` early could not
    /// be undercut. `preview` since #156, stricter than Windows: a preview is
    /// the teacher's live work, and every build of a section first ends that
    /// section's serving preview (`build_site.stop_preview_serving`), so an
    /// assistant working from another app would otherwise take down the page
    /// the teacher is reading — which the in-app assistant already refused to
    /// do. `assist` and `import` never block a build.
    static let kindsThatBlockABuild: [String] = ["build", "publish", "preview"]

    /// What a publish set for later waits for.
    ///
    /// NOT `preview`, and that is a decision: a preview left open overnight
    /// would otherwise cost the morning's publish, which is the one outcome a
    /// scheduled publish exists to prevent. Its build ends that preview, as it
    /// always has.
    static let kindsAScheduledPublishWaitsFor: [String] = ["build", "publish"]

    // MARK: - Functions

    /// `courses/.internal/activity/` for a courses folder.
    static func activityDirectory(coursesDirectory: URL) -> URL {
        return coursesDirectory
            .appendingPathComponent(".internal", isDirectory: true)
            .appendingPathComponent("activity", isDirectory: true)
    }

    /// `<COURSE>.<kind>.<pid>.lease`, the course upper-cased the way Windows
    /// writes it.
    static func fileName(courseCode: String, kind: String, pid: Int32) -> String {
        return "\(courseCode.uppercased()).\(kind).\(pid).lease"
    }

    /// The course, kind and process id a lease's name carries — read from the
    /// END, the way Windows reads it — or nil for a name that is not a lease.
    static func parse(fileName: String) -> (course: String, kind: String, pid: Int32)? {
        if !fileName.hasSuffix(".lease") {
            return nil
        }
        let parts: [Substring] = fileName.split(separator: ".", omittingEmptySubsequences: false)
        if parts.count < 4 {
            return nil
        }
        guard let pid = Int32(String(parts[parts.count - 2])) else {
            return nil
        }
        let kind: String = String(parts[parts.count - 3])
        var courseParts: [String] = []
        var index: Int = 0
        while index < parts.count - 3 {
            courseParts.append(String(parts[index]))
            index += 1
        }
        let course: String = courseParts.joined(separator: ".")
        if course.isEmpty || kind.isEmpty {
            return nil
        }
        return (course: course, kind: kind, pid: pid)
    }

    /// Writes one of this process's leases, atomically, and says the moment
    /// it carries — or nil when nothing was written.
    ///
    /// **Only when `courses/` is already there.** Windows creates the folder
    /// unconditionally; the mac does not, because a working folder that has
    /// no courses folder has nothing to lease, and the suite hands
    /// `CourseActivity` pretend paths ("/folder") that must never grow
    /// directories. A failure never stops the work — Windows' rule too.
    @discardableResult
    static func write(
        kind: String,
        courseCode: String,
        coursesDirectory: URL,
        moment: Date = Date(),
        assistant: String? = nil,
        sections: [SectionEntry]? = nil,
        isAScheduledDeploy: Bool = false
    ) -> (url: URL, moment: String)? {
        var isDirectory: ObjCBool = false
        let exists: Bool = FileManager.default.fileExists(
            atPath: coursesDirectory.path, isDirectory: &isDirectory
        )
        if !exists || !isDirectory.boolValue {
            return nil
        }
        let directory: URL = WorkLeaseFiles.activityDirectory(coursesDirectory: coursesDirectory)
        let url: URL = directory.appendingPathComponent(
            WorkLeaseFiles.fileName(courseCode: courseCode, kind: kind, pid: getpid())
        )
        var body: String = ProcessLiveness.leaseBody(at: moment)
        // The fifth line, on an `assist` lease only: which door's session
        // holds the course (#783, `file-formats.json` → `workLease.lines`).
        if kind == assistKind, let assistant, AssistWording.outsideAssistantName(forKey: assistant) != nil {
            body += assistant.lowercased() + "\n"
        }
        // The sixth line, on a build, preview or publish lease only: the
        // sections it holds (#835). Line 4 is always written by `leaseBody`
        // (empty when the process table does not answer) and line 5 is
        // written empty here, so the sections are always the sixth line.
        if let sections, !sections.isEmpty, kindsThatMayNameSections.contains(kind) {
            body += "\n" + WorkLeaseFiles.sectionsLine(sections) + "\n"
        } else if isAScheduledDeploy, kind == publishKind {
            // Lines 5 and 6, empty, so the next is always the seventh.
            body += "\n\n"
        }
        if isAScheduledDeploy, kind == publishKind {
            body += scheduledLine + "\n"
        }
        do {
            try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
            try Data(body.utf8).write(to: url, options: .atomic)
        } catch {
            return nil
        }
        return (url: url, moment: ProcessLiveness.leaseMomentText(moment))
    }

    /// Removes one of this process's leases. Quiet when it is already gone.
    static func remove(at url: URL) {
        try? FileManager.default.removeItem(at: url)
    }

    /// `<COURSE>.held-backup.<pid>` — the record a session writes beside its
    /// lease naming the backup its conversation made (Windows' format,
    /// `contracts/file-formats.json` → `heldBackupRecord`).
    static func heldBackupRecordName(courseCode: String, pid: Int32) -> String {
        return "\(courseCode.uppercased()).\(heldBackupRecordMarker).\(pid)"
    }

    /// The process id a held-backup record's name carries, or nil for a name
    /// that is not one.
    static func pidOfHeldBackupRecord(named fileName: String) -> Int32? {
        let parts: [Substring] = fileName.split(separator: ".", omittingEmptySubsequences: false)
        if parts.count < 3 {
            return nil
        }
        if String(parts[parts.count - 2]) != heldBackupRecordMarker {
            return nil
        }
        return Int32(String(parts[parts.count - 1]))
    }

    /// The process ids of the OTHER live programs holding an `assist` lease
    /// on ANY course in this folder — the programs whose held-backup records
    /// count. Read with the same liveness rule every lease reader uses, so a
    /// killed session's leftover lease (and with it its record) holds nothing.
    static func assistHolders(
        coursesDirectory: URL,
        ownPID: Int32 = getpid(),
        ownerIsAlive: (Int32, String?, String?) -> Bool = ProcessLiveness.ownerIsAlive
    ) -> Set<Int32> {
        var holders: Set<Int32> = []
        let held: [(course: String, holding: Holding)] = WorkLeaseFiles.everyLeaseHeldElsewhere(
            coursesDirectory: coursesDirectory, ownPID: ownPID, ownerIsAlive: ownerIsAlive
        )
        for entry in held where entry.holding.kind.lowercased() == assistKind {
            holders.insert(entry.holding.pid)
        }
        return holders
    }

    /// The backups OTHER programs' live assistant sessions have on record in
    /// this folder, as the paths the records name, each with the course its
    /// record is filed under.
    ///
    /// A record counts only while its process holds a live `assist` lease
    /// (`assistHolders`) — Windows' rule: a session killed before it could
    /// tidy up leaves a record that holds nothing, rather than a backup the
    /// teacher can never delete. This process's own records are skipped, as
    /// its own leases are.
    static func backupsHeldByOtherSessions(
        coursesDirectory: URL,
        ownPID: Int32 = getpid(),
        ownerIsAlive: (Int32, String?, String?) -> Bool = ProcessLiveness.ownerIsAlive
    ) -> [(path: String, courseCode: String, pid: Int32)] {
        var held: [(path: String, courseCode: String, pid: Int32)] = []
        let living: Set<Int32> = WorkLeaseFiles.assistHolders(
            coursesDirectory: coursesDirectory, ownPID: ownPID, ownerIsAlive: ownerIsAlive
        )
        if living.isEmpty {
            return held
        }
        let directory: URL = WorkLeaseFiles.activityDirectory(coursesDirectory: coursesDirectory)
        let names: [String]
        do {
            names = try FileManager.default.contentsOfDirectory(atPath: directory.path)
        } catch {
            return held
        }
        for name in names {
            guard let pid = WorkLeaseFiles.pidOfHeldBackupRecord(named: name) else {
                continue
            }
            if pid == ownPID || !living.contains(pid) {
                continue
            }
            guard let data = try? Data(contentsOf: directory.appendingPathComponent(name)) else {
                continue
            }
            let path: String = String(decoding: data, as: UTF8.self)
                .trimmingCharacters(in: .whitespacesAndNewlines)
            if path.isEmpty {
                continue
            }
            let marker: String = "." + heldBackupRecordMarker + "."
            var courseCode: String = name
            if let range = name.range(of: marker, options: .backwards) {
                courseCode = String(name[name.startIndex..<range.lowerBound])
            }
            held.append((path: path, courseCode: courseCode, pid: pid))
        }
        return held
    }

    /// What other programs may still need of this folder's backups (#1063).
    struct NeededByOthers: Equatable, Sendable {

        // MARK: - Stored properties

        /// The backups their held-backup records name.
        var backupPaths: Set<String> = []

        /// The courses they hold a `build` lease on, lower case: one may be
        /// being put back from a backup.
        var courses: Set<String> = []

        /// When the first of their open assistant sessions began, to the
        /// second: a backup stamped since may be that session's, recorded
        /// yet or not.
        var earliestSession: Date?
    }

    /// What other programs may still need, or nil when it cannot be told:
    /// something of theirs is there and does not read. Stricter than
    /// `backupsHeldByOtherSessions`, which lets go of what does not read,
    /// because this one is asked before Plantoir removes a backup by itself.
    static func whatOtherProgramsMayNeed(
        coursesDirectory: URL,
        ownPID: Int32 = getpid(),
        ownerIsAlive: (Int32, String?, String?) -> Bool = ProcessLiveness.ownerIsAlive
    ) -> NeededByOthers? {
        let directory: URL = WorkLeaseFiles.activityDirectory(coursesDirectory: coursesDirectory)
        let names: [String]
        do {
            names = try FileManager.default.contentsOfDirectory(atPath: directory.path)
        } catch {
            return FileManager.default.fileExists(atPath: directory.path) ? nil : NeededByOthers()
        }
        var needed: NeededByOthers = NeededByOthers()
        for name in names {
            let recordPID: Int32? = WorkLeaseFiles.pidOfHeldBackupRecord(named: name)
            let lease: (course: String, kind: String, pid: Int32)? = WorkLeaseFiles.parse(fileName: name)
            let kind: String = lease?.kind.lowercased() ?? ""
            guard let pid = recordPID ?? lease?.pid, pid != ownPID else {
                continue
            }
            if recordPID == nil && kind != assistKind && kind != buildKind {
                continue
            }
            if !aProcessHasTheNumber(pid) {
                continue
            }
            let url: URL = directory.appendingPathComponent(name)
            guard let data = try? Data(contentsOf: url) else {
                if FileManager.default.fileExists(atPath: url.path) {
                    return nil
                }
                continue
            }
            let text: String = String(decoding: data, as: UTF8.self)
            if recordPID != nil {
                let path: String = text.trimmingCharacters(in: .whitespacesAndNewlines)
                if path.isEmpty {
                    return nil
                }
                needed.backupPaths.insert(path)
                continue
            }
            let facts: (name: String?, start: String?) = ProcessLiveness.recordedFacts(inLeaseText: text)
            guard let lease, let judgedName = ProcessLiveness.nameToCompare(recorded: facts.name, kind: lease.kind) else {
                return nil
            }
            if !ownerIsAlive(pid, judgedName, facts.start) {
                continue
            }
            if kind == buildKind {
                needed.courses.insert(lease.course.lowercased())
                continue
            }
            guard let began = WorkLeaseFiles.momentToTheSecond(WorkLeaseFiles.momentLine(in: text)) else {
                return nil
            }
            needed.earliestSession = min(needed.earliestSession ?? began, began)
        }
        return needed
    }

    /// Whether any process has this number now. A number handed on to
    /// another program only keeps a backup longer.
    private static func aProcessHasTheNumber(_ pid: Int32) -> Bool {
        return kill(pid, 0) == 0 || errno == EPERM
    }

    /// A lease's moment, in UTC, without its fraction of a second, or nil.
    static func momentToTheSecond(_ text: String?) -> Date? {
        guard let text, text.hasSuffix("Z") else {
            return nil
        }
        let formatter: DateFormatter = DateFormatter()
        formatter.locale = Locale(identifier: "en_US_POSIX")
        formatter.timeZone = TimeZone(identifier: "UTC")
        formatter.calendar = Calendar(identifier: .gregorian)
        formatter.dateFormat = "yyyy-MM-dd'T'HH:mm:ss"
        return formatter.date(from: String(text.prefix(19)))
    }

    /// Whether a lease's holder was started by this process, directly or
    /// through another process it started (`ProcessLiveness.descends`).
    static func isStarted(_ holder: Int32, by owner: Int32) -> Bool {
        return ProcessLiveness.descends(holder, from: owner)
    }

    /// The leases OTHER live processes hold on a course.
    ///
    /// This process's own are left out — a process is never in its own way;
    /// the in-process rules (`CourseActivity`, `PreviewLeases`) decide that —
    /// and so are those of the launchers it started (#962), and any lease
    /// whose owner `ProcessLiveness` says is gone. A launcher left running by
    /// a Plantoir that was ended is nobody's child, so its leases count.
    /// Unreadable files and names that are not leases are ignored.
    static func heldElsewhere(
        courseCode: String,
        coursesDirectory: URL,
        ownPID: Int32 = getpid(),
        ownerIsAlive: (Int32, String?, String?) -> Bool = ProcessLiveness.ownerIsAlive,
        isStartedBy: (Int32, Int32) -> Bool = WorkLeaseFiles.isStarted(_:by:)
    ) -> [Holding] {
        var holdings: [Holding] = []
        let held: [(course: String, holding: Holding)] = WorkLeaseFiles.everyLeaseHeldElsewhere(
            coursesDirectory: coursesDirectory, ownPID: ownPID, ownerIsAlive: ownerIsAlive,
            isStartedBy: isStartedBy
        )
        for entry in held where entry.course.lowercased() == courseCode.lowercased() {
            holdings.append(entry.holding)
        }
        return holdings
    }

    /// Every lease OTHER live processes hold in this folder, on any course,
    /// each with the course its name carries — the one reading both
    /// `heldElsewhere` and `assistHolders` are made from.
    static func everyLeaseHeldElsewhere(
        coursesDirectory: URL,
        ownPID: Int32 = getpid(),
        ownerIsAlive: (Int32, String?, String?) -> Bool = ProcessLiveness.ownerIsAlive,
        isStartedBy: (Int32, Int32) -> Bool = WorkLeaseFiles.isStarted(_:by:)
    ) -> [(course: String, holding: Holding)] {
        var held: [(course: String, holding: Holding)] = []
        let directory: URL = WorkLeaseFiles.activityDirectory(coursesDirectory: coursesDirectory)
        let names: [String]
        do {
            names = try FileManager.default.contentsOfDirectory(atPath: directory.path)
        } catch {
            return held
        }
        for name in names {
            guard let parsed = WorkLeaseFiles.parse(fileName: name) else {
                continue
            }
            if parsed.pid == ownPID {
                continue
            }
            let url: URL = directory.appendingPathComponent(name)
            guard let data = try? Data(contentsOf: url) else {
                continue
            }
            let text: String = String(decoding: data, as: UTF8.self)
            let facts: (name: String?, start: String?) = ProcessLiveness.recordedFacts(inLeaseText: text)
            // A build, preview or publish lease with no name line is not one
            // either app writes, and Windows' reader treats fewer than two
            // lines as stale; judged on its id alone it could block a course
            // for the whole life of whatever was handed that id. #245's
            // `nameToCompare` supplies a name only for the IMPORT kind, whose
            // one-line shape an older Plantoir really wrote.
            guard let judgedName = ProcessLiveness.nameToCompare(recorded: facts.name, kind: parsed.kind) else {
                continue
            }
            if !ownerIsAlive(parsed.pid, judgedName, facts.start) {
                continue
            }
            // The launcher this process started (#962): deploy.sh takes a
            // build and a publish lease of its own whoever starts it, and
            // this process already holds both for the same deploy.
            if isStartedBy(parsed.pid, ownPID) {
                continue
            }
            held.append((
                course: parsed.course,
                holding: Holding(
                    kind: parsed.kind,
                    pid: parsed.pid,
                    moment: WorkLeaseFiles.momentLine(in: text),
                    assistant: parsed.kind.lowercased() == assistKind ? WorkLeaseFiles.assistantLine(in: text) : nil,
                    sections: WorkLeaseFiles.sections(ofALeaseOfKind: parsed.kind, text: text),
                    isAScheduledDeploy: WorkLeaseFiles.isAScheduledDeploy(ofALeaseOfKind: parsed.kind, text: text)
                )
            ))
        }
        return held
    }

    /// The first holding that stands in the way, or nil when the way is clear
    /// — the decline rule itself, with nothing read from disk, so the
    /// contract's cases run against exactly this.
    ///
    /// **Take, then check, with a tiebreak.** A caller that has already
    /// written its own `build` lease passes its `claim` — the moment of that
    /// BUILD lease, never an earlier lease of another kind (a publish set for
    /// later does not wait for previews, so a claim taken from an old preview
    /// would let a window build alongside it); then a holding
    /// counts only if it was taken BEFORE that claim — an earlier moment, or
    /// the same moment and a lower process id. Two processes that write and
    /// then look at the same instant therefore cannot both back off: exactly
    /// one of them sees the other as earlier. With no claim (the early look
    /// before a preview is stopped, and a publish set for later that is still
    /// waiting) every blocking holding counts. A holding with no moment it can
    /// compare counts as earlier: when the order cannot be told, the other
    /// process is left alone.
    ///
    /// **A section, since #835.** `section` is the section the ask is about,
    /// or nil for course-wide work (plan sharing, the start of the year),
    /// which every lease of the course stands in the way of. A lease that
    /// names sections holds only those; one that names none holds the whole
    /// course. The claim is compared with the moment of the asked section's
    /// own entry (`Holding.moment(forSection:)`), because one program can
    /// hold several sections, each taken at its own moment: comparing one
    /// moment per file lets a third program's build of the first section
    /// through when the second is added, or a racing build of the second
    /// through when it is not (`workLeases.declining.sections`).
    static func blocking(
        among holdings: [Holding],
        asker: Asker,
        claim: Claim?,
        section: Int? = nil
    ) -> Holding? {
        let kinds: [String]
        switch asker {
        case .aBuild:
            kinds = WorkLeaseFiles.kindsThatBlockABuild
        case .aScheduledPublish:
            kinds = WorkLeaseFiles.kindsAScheduledPublishWaitsFor
        case .anOutsideDeploy:
            kinds = WorkLeaseFiles.kindsThatMeanBuilding
        }
        for holding in holdings {
            if !kinds.contains(holding.kind.lowercased()) {
                continue
            }
            if !holding.holds(section: section) {
                continue
            }
            guard let claim else {
                return holding
            }
            if WorkLeaseFiles.wasTakenBefore(holding, claim, section: section) {
                return holding
            }
        }
        return nil
    }

    /// Whether another live program is DEPLOYING this section: one of its
    /// `publish` leases names the section (#829, the Fable sweep of the
    /// deploy-freshness batch). Asked by the window once a preview has been
    /// declined, to choose the sentence: a deploy of the section is told the
    /// way this app's own deploy of it is told
    /// (`previewWhileItsSectionDeploys.leaseCases`), whoever runs it.
    ///
    /// A lease that names no sections (Windows, an older Plantoir) is not
    /// taken to name this one: it may be deploying another section, so the
    /// course-wide sentence stays the true one for it. Any publish lease
    /// counts, not only the one `blocking` returned, so the answer does not
    /// depend on the order the files were listed in.
    static func aDeployHolds(section: Int, among holdings: [Holding]) -> Bool {
        for holding in holdings {
            if holding.kind.lowercased() != WorkLeaseFiles.publishKind {
                continue
            }
            if holding.entry(forSection: section) != nil {
                return true
            }
        }
        return false
    }

    /// Whether one of these leases is a deploy that holds the section, or
    /// any section when `section` is nil (#1152). Unlike `aDeployHolds`,
    /// which chooses a sentence, a lease that names no sections counts for
    /// every section, because it refuses work on every one.
    static func aDeployIsRunning(among holdings: [Holding], section: Int?) -> Bool {
        for holding in holdings {
            if holding.kind.lowercased() == WorkLeaseFiles.publishKind && holding.holds(section: section) {
                return true
            }
        }
        return false
    }

    /// What an outside assistant's change meets among the other programs'
    /// leases (#433).
    ///
    /// A building lease WINS over a preview lease, whatever order the files
    /// were read in: an app preview that is still building holds both, and
    /// reading it as merely served would let a change through — and a
    /// rebuild be answered as if nothing were building — while a build runs.
    /// No claim is compared: an outside change takes no lease of its own.
    ///
    /// `section` nil (the default) is a course-wide question: an outside
    /// assistant's page WRITES ask it, because every section's build reads
    /// the pages they change (#835, the director's ruling). Its
    /// `rebuild_preview` and `deploy_section` ask about their own section.
    static func whatAnOutsideChangeMeets(among holdings: [Holding], section: Int? = nil) -> OutsideChangeMeets {
        var served: Holding? = nil
        for holding in holdings {
            if !holding.holds(section: section) {
                continue
            }
            let kind: String = holding.kind.lowercased()
            if WorkLeaseFiles.kindsThatMeanBuilding.contains(kind) {
                return .building(holding)
            }
            if kind == WorkLeaseFiles.previewKind && served == nil {
                served = holding
            }
        }
        if let served {
            return .previewServed(served)
        }
        return .clear
    }

    /// Whether another process's lease was taken before this process's claim.
    ///
    /// The moments are compared as TEXT, which is exact for two strings in the
    /// one fixed shape both apps write (`2026-09-25T13:59:23.8960000Z`,
    /// always UTC, always seven fractional digits): the characters sort in
    /// time order. The mac's `DateFormatter` fills only three of the seven
    /// (millisecond resolution, measured), so two leases taken in the same
    /// millisecond tie, and the tie goes to the lower process id — ordinary,
    /// not rare. Anything not in that shape is treated as earlier.
    static func wasTakenBefore(_ holding: Holding, _ claim: Claim, section: Int? = nil) -> Bool {
        guard let theirs = holding.moment(forSection: section) else {
            return true
        }
        if !WorkLeaseFiles.isAComparableMoment(theirs) || !WorkLeaseFiles.isAComparableMoment(claim.moment) {
            return true
        }
        if theirs < claim.moment {
            return true
        }
        if theirs > claim.moment {
            return false
        }
        return holding.pid < claim.pid
    }

    /// Whether a moment is in the one shape the two apps write.
    static func isAComparableMoment(_ text: String) -> Bool {
        // 2026-09-25T13:59:23.8960000Z — 28 characters, a T at 10, a Z last.
        if text.count != 28 {
            return false
        }
        let characters: [Character] = Array(text)
        return characters[10] == "T" && characters[19] == "." && characters[27] == "Z"
    }

    /// An `assist` lease's fifth line, as a door key a sentence can name, or
    /// nil when there is none or it names no door (#783).
    static func assistantLine(in text: String) -> String? {
        let unixText: String = text.replacingOccurrences(of: "\r\n", with: "\n")
        let lines: [Substring] = unixText.split(separator: "\n", omittingEmptySubsequences: false)
        if lines.count < 5 {
            return nil
        }
        let key: String = String(lines[4]).trimmingCharacters(in: .whitespaces).lowercased()
        if AssistWording.outsideAssistantName(forKey: key) == nil {
            return nil
        }
        return key
    }

    /// What a publish lease's seventh line says when its owner is a deploy
    /// set for later (#836, `file-formats.json` → `workLease.lines`).
    static let scheduledLine: String = "scheduled"

    /// Whether a lease says it is a scheduled deploy's own.
    static func isAScheduledDeploy(ofALeaseOfKind kind: String, text: String) -> Bool {
        if kind.lowercased() != publishKind {
            return false
        }
        let unixText: String = text.replacingOccurrences(of: "\r\n", with: "\n")
        let lines: [Substring] = unixText.split(separator: "\n", omittingEmptySubsequences: false)
        return lines.count >= 7 && lines[6].trimmingCharacters(in: .whitespaces) == scheduledLine
    }

    /// The door keys the OTHER live programs' `assist` leases record, by the
    /// process holding each: the session whose held-backup records count
    /// (`assistHolders`) and which assistant it is (#783). A value of nil is
    /// a hold that names no door.
    static func assistantsOfAssistHolders(
        coursesDirectory: URL,
        ownPID: Int32 = getpid(),
        ownerIsAlive: (Int32, String?, String?) -> Bool = ProcessLiveness.ownerIsAlive
    ) -> [Int32: String?] {
        var assistants: [Int32: String?] = [:]
        let held: [(course: String, holding: Holding)] = WorkLeaseFiles.everyLeaseHeldElsewhere(
            coursesDirectory: coursesDirectory, ownPID: ownPID, ownerIsAlive: ownerIsAlive
        )
        for entry in held where entry.holding.kind.lowercased() == assistKind {
            assistants[entry.holding.pid] = .some(entry.holding.assistant)
        }
        return assistants
    }

    /// A lease's sixth line, as the sections it names (#835), or nil when it
    /// names none: no sixth line, a line that does not begin with
    /// `sectionsLineTag`, no entries, or ANY entry that does not read. Nil
    /// means the lease holds the whole course, so every doubt about the
    /// line resolves toward the wider hold.
    static func sectionsInLine(of text: String) -> [SectionEntry]? {
        let unixText: String = text.replacingOccurrences(of: "\r\n", with: "\n")
        let lines: [Substring] = unixText.split(separator: "\n", omittingEmptySubsequences: false)
        if lines.count < 6 {
            return nil
        }
        let line: String = String(lines[5]).trimmingCharacters(in: .whitespaces)
        let words: [Substring] = line.split(separator: " ", omittingEmptySubsequences: true)
        if words.count < 2 || String(words[0]) != sectionsLineTag {
            return nil
        }
        var entries: [SectionEntry] = []
        var index: Int = 1
        while index < words.count {
            guard let entry = WorkLeaseFiles.sectionEntry(from: String(words[index])) else {
                return nil
            }
            for existing in entries where existing.section == entry.section {
                return nil
            }
            entries.append(entry)
            index += 1
        }
        return entries
    }

    /// The sections a lease of this kind names, or nil: only a build,
    /// preview or publish lease may name any (#835).
    static func sections(ofALeaseOfKind kind: String, text: String) -> [SectionEntry]? {
        if !kindsThatMayNameSections.contains(kind.lowercased()) {
            return nil
        }
        return WorkLeaseFiles.sectionsInLine(of: text)
    }

    /// One `<section>=<moment>` or `<section>=<moment>@<port>`, or nil.
    static func sectionEntry(from word: String) -> SectionEntry? {
        let halves: [Substring] = word.split(separator: "=", maxSplits: 1, omittingEmptySubsequences: false)
        if halves.count != 2 {
            return nil
        }
        guard let section = Int(String(halves[0])), section > 0 else {
            return nil
        }
        let rest: [Substring] = halves[1].split(separator: "@", omittingEmptySubsequences: false)
        if rest.count > 2 {
            return nil
        }
        let moment: String = String(rest[0])
        if !WorkLeaseFiles.isAComparableMoment(moment) {
            return nil
        }
        var port: Int? = nil
        if rest.count == 2 {
            guard let number = Int(String(rest[1])), number > 0, number < 65536 else {
                return nil
            }
            port = number
        }
        return SectionEntry(section: section, moment: moment, port: port)
    }

    /// The sixth line for these entries, sections in ascending order, with no
    /// line feed.
    static func sectionsLine(_ sections: [SectionEntry]) -> String {
        var ordered: [SectionEntry] = []
        for entry in sections {
            var place: Int = ordered.count
            var index: Int = 0
            while index < ordered.count {
                if entry.section < ordered[index].section {
                    place = index
                    break
                }
                index += 1
            }
            ordered.insert(entry, at: place)
        }
        var line: String = sectionsLineTag
        for entry in ordered {
            line += " \(entry.section)=\(entry.moment)"
            if let port = entry.port {
                line += "@\(port)"
            }
        }
        return line
    }

    /// A lease's third line, trimmed, or nil.
    static func momentLine(in text: String) -> String? {
        let unixText: String = text.replacingOccurrences(of: "\r\n", with: "\n")
        let lines: [Substring] = unixText.split(separator: "\n", omittingEmptySubsequences: false)
        if lines.count < 3 {
            return nil
        }
        let moment: String = String(lines[2]).trimmingCharacters(in: .whitespaces)
        if moment.isEmpty {
            return nil
        }
        return moment
    }

    /// What a holding is, in the words a trail line uses.
    static func describe(_ holding: Holding) -> String {
        switch holding.kind.lowercased() {
        case WorkLeaseFiles.previewKind:
            return "previewed by process \(holding.pid)"
        case WorkLeaseFiles.publishKind:
            return "deployed by process \(holding.pid)"
        default:
            return "built by process \(holding.pid)"
        }
    }
}
