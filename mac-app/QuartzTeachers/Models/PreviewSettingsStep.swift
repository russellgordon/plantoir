import CryptoKit
import Foundation

/// A preview's changes to a course as ONE step of their own (#899 U4d-5;
/// ruled 11-26, U4 plan Q2, answer A; widened by U4d-5b2, ruling Q-P of
/// 2026-12-12: "the preview's dates and title quotes land in the preview's
/// own step"). U7g's title: Undo Preview (ruling Q-T: the Undo command names
/// the action the teacher took).
///
/// A preview the app starts (the section window's Preview, the assistant's
/// rebuild) passes `--report-preflight-changes <file>`, naming a new file in
/// the working folder's builds folder (`newReportFile(forWorkingFolder:)`):
/// outside the course and the working folder, and seen at the same path by
/// the build inside the container. `build_site.py`'s preflight then writes
/// nothing inside the course. It writes its WHOLE report to that file (U4d-P1,
/// `file-formats.json` → `buildKeepsHidden.rule`) and prints one fixed-length
/// `PLANTOIR_PREFLIGHT_CHANGES:` machine line carrying only the file's
/// SHA-256. The file holds each settings member the build would have changed,
/// before and after, with the SHA-256 of the settings' bytes it read; every
/// page it would have rewritten (a folder note, a class's date, a front
/// page's title quotes, U4d-5b1), by path inside the course, with the SHA-256
/// of the bytes it read and ONE splice of those bytes (`from`, `remove`,
/// `insert`; U4d-5f); and the console sentences for those pages (`console`).
/// The app reads the file once, compares its SHA-256 with the line's, removes
/// it, and lands the report here, through the door: each member an
/// `editJSON` (`CourseConfiguration.planRecordOnDisk`), each page a write
/// planned from its bytes with the splice applied to them, all compared
/// with the report's `readSha` on the very bytes the plan is built from. A
/// report file that is missing, unreadable, unparseable or whose SHA-256
/// differs, a page whose bytes differ, or a splice that does not fit the
/// bytes read, makes no step and nothing is written: the next preview
/// reports it all again. The note, date and quote rules stay in Python
/// alone. The activity record's lines for those pages are held by
/// `ScriptRunner` until this answers, and written whole only when the step
/// was made; the console sentences are shown only then. A deploy's build
/// the app starts passes the flag too (#1071 D3b): its report is held until
/// the legs finish and lands as ops of the deploy's own step, not a step of
/// its own; a page changed meanwhile drops the report's part, and a deploy
/// with no leg that succeeded lands nothing. An outside assistant's deploy,
/// which is no step, does not pass it.
enum PreviewSettingsStep {

    // MARK: - Stored properties

    /// The line's prefix: `build_site.py`'s `PREFLIGHT_CHANGES_MARKER`
    /// (a test pins the two together). A machine line, so the console a
    /// teacher reads never shows it (`transcriptStripping.machineLines`).
    static let markerPrefix: String = "PLANTOIR_PREFLIGHT_CHANGES:"

    /// What `preview.sh` passes through to the build, followed by the file.
    nonisolated static let reportFlag: String = "--report-preflight-changes"

    /// The start of a report file's name in the builds folder. Hidden, and
    /// never a course code, so `BuildOutputLocation`'s sweep of builds for
    /// missing courses passes it by (`isAReportFile`).
    nonisolated static let reportFilePrefix: String = ".preflight-changes-"

    /// The step's action key, which both callers take (U7g's title: Undo
    /// Preview), so no caller spells it.
    static let actionKey: String = "preview"

    /// The only members a preflight writes (U4d-4's notes); a line naming
    /// any other is not landed at all.
    static let membersAPreflightWrites: [String] = [
        "shared_folders", "shared_files", "per_section_folders", "per_section_files", "expandable",
    ]

    /// Called once every file has been read and compared, before the step
    /// is planned, so a test can change a file in between. Nil in the app.
    static var afterTheReadsAreCompared: (() -> Void)?

    // MARK: - Nested types

    /// One settings member the build would have changed. The line also
    /// carries each member's `before` (or `absentBefore`); a matching
    /// `readSha` already proves those, so they are not read here.
    struct MemberChange {

        // MARK: - Stored properties

        let key: String
        let after: Any
    }

    /// One page the build would have written (a folder note, a date, title
    /// quotes, or several of them at once), as a splice of the bytes it read:
    /// `remove` bytes at byte offset `from` replaced by `insert`.
    struct Page {

        // MARK: - Stored properties

        let path: String
        let readSha: String
        let from: Int
        let remove: Int
        let insert: String

        // MARK: - Functions

        /// `read` with the splice applied, or nil when the splice does not
        /// fit those bytes (then nothing lands).
        func spliced(into read: Data) -> Data? {
            if from < 0 || remove < 0 || from > read.count || remove > read.count - from {
                return nil
            }
            var result: Data = Data()
            result.append(read.subdata(in: 0..<from))
            result.append(Data(insert.utf8))
            result.append(read.subdata(in: (from + remove)..<read.count))
            return result
        }
    }

    /// What one report file carries: every member and every page the build
    /// would change, and the console sentences for them.
    struct Report {

        // MARK: - Stored properties

        var configReadSha: String?
        var members: [MemberChange]
        var pages: [Page]

        /// The sentences the build would have printed for these pages
        /// ("📆 Gave N …", the front page's title quoted), in its order;
        /// shown in the console once the step is made.
        var console: [String] = []
    }

    /// One page as read, and as it would be with the report's splice.
    struct PageRead {

        // MARK: - Stored properties

        let url: URL
        let read: Data
        let planned: Data
    }

    /// Every file a report names, read once and compared with its
    /// `readSha`: the bytes the plan is built from.
    struct ComparedReads {

        // MARK: - Stored properties

        let pages: [PageRead]
        let settingsRead: Data?
    }

    // MARK: - Functions

    /// The arguments a preview the app starts passes to `preview.sh`: the
    /// caller's own, then the flag and the run's report file, as two
    /// arguments. The one place both callers take it from.
    static func appPreviewArguments(_ arguments: [String], reportFile: URL) -> [String] {
        var withTheFlag: [String] = arguments
        withTheFlag.append(reportFlag)
        withTheFlag.append(reportFile.path)
        return withTheFlag
    }

    /// A new report file's name for one run, in the working folder's builds
    /// folder: outside the course and the working folder, and mounted at
    /// the same path in the container, so the build writes where the app
    /// reads. `preview.sh` makes the folder before the build runs.
    nonisolated static func newReportFile(forWorkingFolder workingFolderURL: URL) -> URL {
        let builds: URL = BuildOutputLocation.buildsFolder(forWorkingFolder: workingFolderURL)
        return builds.appendingPathComponent(reportFilePrefix + UUID().uuidString + ".json")
    }

    /// Whether an entry of a builds folder is a run's report file.
    nonisolated static func isAReportFile(named name: String) -> Bool {
        return name.hasPrefix(reportFilePrefix)
    }

    /// The SHA-256 of `data` in lower-case hex, as Python's `hexdigest`.
    static func sha256Hex(_ data: Data) -> String {
        let digest: SHA256.Digest = SHA256.hash(data: data)
        var hex: String = ""
        for byte in digest {
            hex += String(format: "%02x", byte)
        }
        return hex
    }

    /// The SHA-256 a report line names (`{"sha256": "<hex>"}`), or nil
    /// when the line is not one or does not read as the build writes it.
    static func sha256(inLine line: String) -> String? {
        guard line.hasPrefix(markerPrefix + " ") else {
            return nil
        }
        let json: String = String(line.dropFirst(markerPrefix.count + 1))
        guard let object = (try? JSONSerialization.jsonObject(with: Data(json.utf8))) as? [String: Any],
              let sha = object["sha256"] as? String else {
            return nil
        }
        return sha
    }

    /// The report a report file's bytes carry, or nil when they do not read
    /// as the build writes them (then nothing is landed).
    static func report(in json: Data) -> Report? {
        guard let object = (try? JSONSerialization.jsonObject(with: json)) as? [String: Any] else {
            return nil
        }
        var report: Report = Report(configReadSha: nil, members: [], pages: [])
        if let config = object["config"] {
            guard let configObject = config as? [String: Any],
                  let readSha = configObject["readSha"] as? String,
                  let members = configObject["members"] as? [String: Any] else {
                return nil
            }
            report.configReadSha = readSha
            var keys: [String] = Array(members.keys)
            keys.sort()
            for key in keys {
                guard membersAPreflightWrites.contains(key),
                      let change = members[key] as? [String: Any],
                      let after = change["after"] else {
                    return nil
                }
                report.members.append(MemberChange(key: key, after: after))
            }
        }
        if let pages = object["pages"] {
            guard let entries = pages as? [Any] else {
                return nil
            }
            for entry in entries {
                guard let page = entry as? [String: Any],
                      let path = page["path"] as? String,
                      let readSha = page["readSha"] as? String,
                      let from = wholeNumber(page["from"]),
                      let remove = wholeNumber(page["remove"]),
                      let insert = page["insert"] as? String,
                      isAPageInsideTheCourse(path) else {
                    return nil
                }
                report.pages.append(Page(path: path, readSha: readSha, from: from, remove: remove, insert: insert))
            }
        }
        if let console = object["console"] {
            guard let sentences = console as? [String] else {
                return nil
            }
            report.console = sentences
        }
        return report
    }

    /// A JSON number that is a whole number (`from`, `remove`), else nil.
    static func wholeNumber(_ value: Any?) -> Int? {
        guard let number = value as? NSNumber else {
            return nil
        }
        if CFGetTypeID(number) == CFBooleanGetTypeID() {
            return nil
        }
        let whole: Int = number.intValue
        if Double(whole) != number.doubleValue {
            return nil
        }
        return whole
    }

    /// A page path as the build names a page inside the course: relative,
    /// `/` separated, no empty, `.` or `..` part, ending in `.md`.
    static func isAPageInsideTheCourse(_ path: String) -> Bool {
        if path.isEmpty || path.hasPrefix("/") {
            return false
        }
        let parts: [Substring] = path.split(separator: "/", omittingEmptySubsequences: false)
        for part in parts {
            if part.isEmpty || part == "." || part == ".." {
                return false
            }
        }
        return path.hasSuffix(".md")
    }

    /// The report a run's file carries, on the build's line: reads the
    /// file once, compares its SHA-256 with the line's, removes it, and
    /// reads the report; nil when any of that fails (then nothing lands).
    /// Shared by a preview, which lands it at once, and a deploy, which
    /// holds it until its legs finish (#1071 D3b).
    static func report(line: String, file: URL) -> Report? {
        guard let lineSha = sha256(inLine: line) else {
            return nil
        }
        let read: Data? = try? Data(contentsOf: file)
        // Outside every working folder, in the builds folder: not a course
        // write. Removed whether or not it matches; the next build reports
        // again.
        try? FileManager.default.removeItem(at: file)
        guard let bytes = read, sha256Hex(bytes) == lineSha else {
            return nil
        }
        return report(in: bytes)
    }

    /// Lands the report a run's file carries, on the build's line, as the
    /// preview's own step. The console sentences to show when the step was
    /// made; nil, writing nothing, when it was not.
    static func land(line: String, file: URL, in course: Course, by maker: UndoStepMaker) -> [String]? {
        guard let report = report(line: line, file: file) else {
            return nil
        }
        guard land(report, in: course, by: maker) else {
            return nil
        }
        return report.console
    }

    /// Reads every file `report` names once and compares it; nil when a
    /// page or the settings no longer match what the build read, or a
    /// splice does not fit (then nothing of the report lands).
    static func comparedReads(of report: Report, in course: Course) -> ComparedReads? {
        var pageReads: [PageRead] = []
        for page in report.pages {
            // Named through `UndoPlacePath` only, so the name keeps its bytes.
            let url: URL = UndoPlacePath.url(root: course.directoryURL, relative: page.path)
            guard let read = try? Data(contentsOf: url), sha256Hex(read) == page.readSha,
                  let planned = page.spliced(into: read) else {
                return nil
            }
            pageReads.append(PageRead(url: url, read: read, planned: planned))
        }
        var settingsRead: Data?
        if !report.members.isEmpty {
            guard let readSha = report.configReadSha,
                  let read = try? Data(contentsOf: course.configFileURL),
                  sha256Hex(read) == readSha else {
                return nil
            }
            settingsRead = read
        }
        return ComparedReads(pages: pageReads, settingsRead: settingsRead)
    }

    /// The change a report makes to the settings: each member set to its
    /// `after`.
    static func settingsChange(of report: Report) -> ([String: Any]) -> [String: Any] {
        let members: [MemberChange] = report.members
        return { (values: [String: Any]) -> [String: Any] in
            var changed: [String: Any] = values
            for member in members {
                changed[member.key] = member.after
            }
            return changed
        }
    }

    /// Plans `report` into `step` from the bytes `reads` holds: the
    /// settings as an `editJSON`, each page a write planned from its bytes.
    /// The planned settings write, to finish once the step is made.
    static func plan(
        _ report: Report, reads: ComparedReads, in course: Course, into step: JournaledStep
    ) throws -> CourseConfiguration.PlannedWrite? {
        var planned: CourseConfiguration.PlannedWrite?
        if let read = reads.settingsRead {
            planned = try course.configuration.planRecordOnDisk(
                settingsChange(of: report), at: course.configFileURL, read: read, into: step
            )
        }
        for pageRead in reads.pages {
            step.write(pageRead.planned, to: pageRead.url, plannedFrom: pageRead.read)
        }
        return planned
    }

    /// Lands `report` as ONE step (`holds: "course"`, no section), or
    /// nothing at all. True when the step was made.
    static func land(_ report: Report, in course: Course, by maker: UndoStepMaker) -> Bool {
        if report.members.isEmpty && report.pages.isEmpty {
            return false
        }
        // Every file read once, and compared on those very bytes.
        guard let reads = comparedReads(of: report, in: course) else {
            return false
        }
        afterTheReadsAreCompared?()

        let step: JournaledStep = JournaledStep(course: course, section: nil, maker: maker, holds: "course")
        var planned: CourseConfiguration.PlannedWrite?
        do {
            planned = try plan(report, reads: reads, in: course, into: step)
            try step.make()
        } catch {
            // Nothing landed: a file changed since it was read, the list or
            // the course refused. The next preview reports it again.
            return false
        }
        if let planned {
            course.configuration.finishRecord(planned, settingsChange(of: report))
        }
        return true
    }
}
