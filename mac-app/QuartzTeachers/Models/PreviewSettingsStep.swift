import CryptoKit
import Foundation

/// A preview's changes to a course as ONE step of their own (#899 U4d-5;
/// ruled 11-26, U4 plan Q2, answer A; widened by U4d-5b2, ruling Q-P of
/// 2026-12-12: "the preview's dates and title quotes land in the preview's
/// own step"). U7g's title: Undo Preview (ruling Q-T: the Undo command names
/// the action the teacher took).
///
/// A preview the app starts (the section window's Preview, the assistant's
/// rebuild) passes `--report-preflight-changes`, so `build_site.py`'s
/// preflight writes nothing inside the course and prints one
/// `PLANTOIR_PREFLIGHT_CHANGES:` machine line instead (U4d-4,
/// `file-formats.json` → `buildKeepsHidden.rule`): each settings member it
/// would have changed, before and after, with the SHA-256 of the settings'
/// bytes it read, and each page it would have rewritten (a folder note, a
/// class's date, a front page's title quotes, U4d-5b1), by path inside the
/// course, with the SHA-256 of the bytes it read and ONE splice of those
/// bytes (`from`, `remove`, `insert`; U4d-5f), so a long page costs the line
/// only its change. The app lands that here, through the door: each member an
/// `editJSON` (`CourseConfiguration.planRecordOnDisk`), each page a write
/// planned from its bytes with the splice applied to them, all compared
/// with the line's `readSha` on the very bytes the plan is built from. A
/// file whose bytes differ, or that cannot be read, or a splice that does
/// not fit the bytes read, makes no step and nothing is written: the next
/// preview reports it again. The note, date and quote rules stay in Python
/// alone. The activity record's lines for those pages are held by
/// `ScriptRunner` until this answers, and written only when the step was
/// made. A deploy's build never passes the flag (For #1071).
enum PreviewSettingsStep {

    // MARK: - Stored properties

    /// The line's prefix: `build_site.py`'s `PREFLIGHT_CHANGES_MARKER`
    /// (a test pins the two together). A machine line, so the console a
    /// teacher reads never shows it (`transcriptStripping.machineLines`).
    static let markerPrefix: String = "PLANTOIR_PREFLIGHT_CHANGES:"

    /// What `preview.sh` passes through to the build.
    static let reportFlag: String = "--report-preflight-changes"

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

    /// What one line carries. A shortened line (`count`, `more`) carries
    /// the first pages that fit; the rest are reported by the next preview.
    struct Report {

        // MARK: - Stored properties

        var configReadSha: String?
        var members: [MemberChange]
        var pages: [Page]

        /// The line's `more`: how many pages the build would change that a
        /// shortened line leaves out. 0 for a whole line.
        var pagesLeftOut: Int = 0

        // MARK: - Functions

        /// The names of the pages this report carries, as the activity
        /// record's lines name them: each path without its `.md`.
        func namesOfItsPages() -> Set<String> {
            var names: Set<String> = []
            for page in pages {
                names.insert(String(page.path.dropLast(3)))
            }
            return names
        }
    }

    // MARK: - Functions

    /// The arguments a preview the app starts passes to `preview.sh`: the
    /// caller's own, then the flag. The one place both callers take it from.
    static func appPreviewArguments(_ arguments: [String]) -> [String] {
        var withTheFlag: [String] = arguments
        withTheFlag.append(reportFlag)
        return withTheFlag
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

    /// The report a line carries, or nil when the line is not one or does
    /// not read as the build writes it (then nothing is landed).
    static func report(in line: String) -> Report? {
        guard line.hasPrefix(markerPrefix + " ") else {
            return nil
        }
        let json: String = String(line.dropFirst(markerPrefix.count + 1))
        guard let object = (try? JSONSerialization.jsonObject(with: Data(json.utf8))) as? [String: Any] else {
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
        if let more = object["more"] {
            guard let leftOut = wholeNumber(more), leftOut >= 0 else {
                return nil
            }
            report.pagesLeftOut = leftOut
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

    /// Lands the report a line carries; false, writing nothing, when the
    /// line does not read or no step was made.
    static func land(line: String, in course: Course, by maker: UndoStepMaker) -> Bool {
        guard let report = report(in: line) else {
            return false
        }
        return land(report, in: course, by: maker)
    }

    /// Lands `report` as ONE step (`holds: "course"`, no section), or
    /// nothing at all. True when the step was made.
    static func land(_ report: Report, in course: Course, by maker: UndoStepMaker) -> Bool {
        if report.members.isEmpty && report.pages.isEmpty {
            return false
        }
        // Every file read once, and compared on those very bytes.
        var pageReads: [(url: URL, read: Data, planned: Data)] = []
        for page in report.pages {
            // Named through `UndoPlacePath` only, so the name keeps its bytes.
            let url: URL = UndoPlacePath.url(root: course.directoryURL, relative: page.path)
            guard let read = try? Data(contentsOf: url), sha256Hex(read) == page.readSha,
                  let planned = page.spliced(into: read) else {
                return false
            }
            pageReads.append((url: url, read: read, planned: planned))
        }
        var settingsRead: Data?
        if !report.members.isEmpty {
            guard let readSha = report.configReadSha,
                  let read = try? Data(contentsOf: course.configFileURL),
                  sha256Hex(read) == readSha else {
                return false
            }
            settingsRead = read
        }
        afterTheReadsAreCompared?()

        let members: [MemberChange] = report.members
        let change: ([String: Any]) -> [String: Any] = { values in
            var changed: [String: Any] = values
            for member in members {
                changed[member.key] = member.after
            }
            return changed
        }
        let step: JournaledStep = JournaledStep(course: course, section: nil, maker: maker, holds: "course")
        var planned: CourseConfiguration.PlannedWrite?
        do {
            if let read = settingsRead {
                planned = try course.configuration.planRecordOnDisk(
                    change, at: course.configFileURL, read: read, into: step
                )
            }
            for pageRead in pageReads {
                step.write(pageRead.planned, to: pageRead.url, plannedFrom: pageRead.read)
            }
            try step.make()
        } catch {
            // Nothing landed: a file changed since it was read, the list or
            // the course refused. The next preview reports it again.
            return false
        }
        if let planned {
            course.configuration.finishRecord(planned, change)
        }
        return true
    }
}
