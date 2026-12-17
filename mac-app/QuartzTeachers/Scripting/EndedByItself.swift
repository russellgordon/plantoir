import AppKit
import Foundation

/// A run of Plantoir that ended by itself: a crash or a Force Quit (#1084).
///
/// Read from the trail at launch. A run opened ("Plantoir opened — … · pid
/// N") and never closed ("Plantoir closed — … · pid N") ended without a quit.
/// It is judged once: the line this writes ("Plantoir (pid N, opened …)
/// ended by itself …") is what marks it judged, so the next launch never
/// judges it again, and the teacher is offered a report once for each time.
///
/// - Still running (a second copy) is not an ending: nothing is written.
/// - The Mac started since the run opened: a restart, a shut down or a power
///   cut. Written, never offered.
/// - A run from Xcode: written, never offered.
/// - macOS wrote a crash report for that process id: "quit unexpectedly".
/// - Anything else: "was forced to quit".
nonisolated enum EndedByItself {

    // MARK: - Types

    /// How a run that opened and never closed ended.
    enum Ending: Equatable, Sendable {
        /// macOS's crash report for it, by file name.
        case crashed(reportFileName: String)
        case forcedToQuit
        /// The Mac started again after it opened: restart, shut down, power cut.
        case macStartedSince
        /// Started by Xcode, whose Stop ends a run the way Force Quit does.
        case fromXcode
    }

    /// One run that ended by itself.
    struct EndedRun: Equatable, Sendable {
        let processIdentifier: Int32
        let openedAt: Date
        /// When it ended, as near as can be known: the crash report's own
        /// time, or the last trail line written while it ran.
        let endedAt: Date
        let ending: Ending

        /// Whether the teacher is offered a report for it.
        var isOffered: Bool {
            switch ending {
            case .crashed, .forcedToQuit:
                return true
            case .macStartedSince, .fromXcode:
                return false
            }
        }
    }

    /// What the judge needs to know about this Mac, replaceable by a test.
    struct Facts {
        /// When the Mac last started.
        var macStartedAt: Date?
        /// Whether that process id is a copy of Plantoir still running.
        var isPlantoirRunning: (Int32) -> Bool
        /// macOS's crash report for that process id, made after that moment:
        /// its file name and its time.
        var crashReport: (Int32, Date) -> (fileName: String, madeAt: Date)?
    }

    /// One "Plantoir opened" line, as read.
    struct OpenedRun {
        let processIdentifier: Int32
        let openedAt: Date
        let openedText: String
        let fromXcode: Bool
        let writesItsClosing: Bool
        var lastLineAt: Date
        var closed: Bool = false
        var judged: Bool = false
    }

    // MARK: - Stored properties

    static let openedPrefix: String = "Plantoir opened — "
    static let closedPrefix: String = "Plantoir closed — "
    static let fromXcodeMark: String = " · run from Xcode"
    /// A run a UI test started (#1084 review, MEDIUM 2): XCUITest ends it
    /// without a quit, so it is marked and never judged as an ending.
    static let byATestMark: String = " · run by a test"
    static let endedMarker: String = ") ended by itself"

    // MARK: - Functions

    /// The runs in these trail lines that ended by itself and have not been
    /// judged, oldest first. The current run's own lines must not be in them.
    static func runsThatEnded(trailLines: [String], facts: Facts) -> [EndedRun] {
        var opened: [OpenedRun] = []
        let formatter: DateFormatter = ActivityTrail.formatter()
        for line in trailLines {
            guard let (moment, words) = split(line, formatter: formatter) else {
                continue
            }
            if !opened.isEmpty {
                opened[opened.count - 1].lastLineAt = moment
            }
            if words.hasPrefix(openedPrefix) {
                guard let pid = processIdentifier(in: words) else {
                    continue
                }
                opened.append(OpenedRun(
                    processIdentifier: pid,
                    openedAt: moment,
                    openedText: formatter.string(from: moment),
                    fromXcode: words.contains(fromXcodeMark) || words.contains(byATestMark),
                    writesItsClosing: writesItsClosing(words),
                    lastLineAt: moment
                ))
            } else if words.hasPrefix(closedPrefix) {
                if let pid = processIdentifier(in: words) {
                    markNewest(in: &opened, pid: pid, openedText: nil, asJudged: false)
                }
            } else if let (pid, openedText) = judgedRun(in: words) {
                markNewest(in: &opened, pid: pid, openedText: openedText, asJudged: true)
            }
        }
        var ended: [EndedRun] = []
        for run in opened {
            if run.closed || run.judged || !run.writesItsClosing {
                continue
            }
            if facts.isPlantoirRunning(run.processIdentifier) {
                continue
            }
            ended.append(judge(run, facts: facts))
        }
        return ended
    }

    /// How one unclosed run ended. A crash report is decisive: a restart,
    /// a shut down or a power cut never makes one for the pid, so a crash
    /// followed by a restart is still a crash (#1084 review, MEDIUM 1). The
    /// Mac's start time stands only for "no report from macOS".
    static func judge(_ run: OpenedRun, facts: Facts) -> EndedRun {
        if run.fromXcode {
            return EndedRun(processIdentifier: run.processIdentifier, openedAt: run.openedAt,
                            endedAt: run.lastLineAt, ending: .fromXcode)
        }
        if let report = facts.crashReport(run.processIdentifier, run.openedAt) {
            return EndedRun(processIdentifier: run.processIdentifier, openedAt: run.openedAt,
                            endedAt: report.madeAt, ending: .crashed(reportFileName: report.fileName))
        }
        if let started = facts.macStartedAt, started > run.openedAt {
            return EndedRun(processIdentifier: run.processIdentifier, openedAt: run.openedAt,
                            endedAt: run.lastLineAt, ending: .macStartedSince)
        }
        return EndedRun(processIdentifier: run.processIdentifier, openedAt: run.openedAt,
                        endedAt: run.lastLineAt, ending: .forcedToQuit)
    }

    /// Marks the newest open run with this pid closed (or judged).
    static func markNewest(in opened: inout [OpenedRun], pid: Int32, openedText: String?, asJudged: Bool) {
        var index: Int = opened.count - 1
        while index >= 0 {
            let run: OpenedRun = opened[index]
            let sameRun: Bool = openedText == nil || run.openedText == openedText
            if run.processIdentifier == pid && sameRun && !run.closed && !run.judged {
                if asJudged {
                    opened[index].judged = true
                } else {
                    opened[index].closed = true
                }
                return
            }
            index -= 1
        }
    }

    /// "2026-12-16 21:40:00 · words" as its moment and its words.
    static func split(_ line: String, formatter: DateFormatter) -> (Date, String)? {
        let separator: String = " · "
        guard let range = line.range(of: separator) else {
            return nil
        }
        guard let moment = formatter.date(from: String(line[line.startIndex..<range.lowerBound])) else {
            return nil
        }
        return (moment, String(line[range.upperBound...]))
    }

    /// The number after "pid " in a line.
    static func processIdentifier(in words: String) -> Int32? {
        guard let range = words.range(of: "pid ") else {
            return nil
        }
        var digits: String = ""
        for character in words[range.upperBound...] {
            if character.isNumber {
                digits.append(character)
            } else {
                break
            }
        }
        return Int32(digits)
    }

    /// A version from before #560 (1.8.0) never wrote its closing line, so
    /// its runs all read as unclosed and are never judged.
    static func writesItsClosing(_ openedWords: String) -> Bool {
        let afterName: String = String(openedWords.dropFirst(openedPrefix.count))
        guard afterName.hasPrefix("Plantoir ") else {
            return false
        }
        let version: String = String(afterName.dropFirst("Plantoir ".count))
        var numbers: [Int] = []
        var current: String = ""
        for character in version {
            if character.isNumber {
                current.append(character)
            } else if character == "." {
                numbers.append(Int(current) ?? 0)
                current = ""
            } else {
                break
            }
        }
        numbers.append(Int(current) ?? 0)
        let major: Int = numbers[0]
        let minor: Int = numbers.count > 1 ? numbers[1] : 0
        return major > 1 || (major == 1 && minor >= 8)
    }

    /// A line this already wrote: the pid and the moment its run opened.
    static func judgedRun(in words: String) -> (Int32, String)? {
        let start: String = "Plantoir (pid "
        guard words.hasPrefix(start), words.contains(endedMarker) else {
            return nil
        }
        guard let pid = processIdentifier(in: words) else {
            return nil
        }
        guard let openedRange = words.range(of: ", opened "),
              let closeRange = words.range(of: endedMarker) else {
            return nil
        }
        return (pid, String(words[openedRange.upperBound..<closeRange.lowerBound]))
    }

    /// The trail line for a run that ended by itself.
    static func endedLine(_ run: EndedRun) -> String {
        let opened: String = ActivityTrail.formatter().string(from: run.openedAt)
        var line: String = "Plantoir (pid \(run.processIdentifier), opened \(opened)" + endedMarker
        switch run.ending {
        case .crashed(let fileName):
            line += ": it quit unexpectedly; macOS's crash report " + fileName
        case .forcedToQuit:
            line += ": it was forced to quit (no crash report from macOS)"
        case .macStartedSince:
            line += ": the Mac started again since (a restart, a shut down or a power cut); no report offered"
        case .fromXcode:
            line += ": a run from Xcode or a test; no report offered"
        }
        return line
    }

    /// The crash report file names the trail's lines name.
    static func crashReportNames(inTrail text: String) -> [String] {
        var names: [String] = []
        let marker: String = "macOS's crash report "
        for line in text.components(separatedBy: "\n") {
            guard line.contains(endedMarker), let range = line.range(of: marker) else {
                continue
            }
            let name: String = String(line[range.upperBound...]).trimmingCharacters(in: .whitespaces)
            if !name.isEmpty && !names.contains(name) {
                names.append(name)
            }
        }
        return names
    }

    // MARK: - This Mac

    /// Where macOS keeps the crash reports of this account's apps.
    static var crashReportsFolder: URL {
        return RealHome.forFiles.appendingPathComponent("Library/Logs/DiagnosticReports", isDirectory: true)
    }

    /// The facts of this Mac.
    static func factsOfThisMac() -> Facts {
        let folder: URL = crashReportsFolder
        return Facts(
            macStartedAt: macStartedAt(),
            isPlantoirRunning: { pid in
                return isPlantoirRunning(pid)
            },
            crashReport: { pid, after in
                return crashReport(for: pid, madeAfter: after, in: folder)
            }
        )
    }

    /// `kern.boottime`.
    static func macStartedAt() -> Date? {
        var bootTime: timeval = timeval()
        var size: Int = MemoryLayout<timeval>.size
        if sysctlbyname("kern.boottime", &bootTime, &size, nil, 0) != 0 {
            return nil
        }
        let seconds: Double = Double(bootTime.tv_sec) + Double(bootTime.tv_usec) / 1_000_000
        return Date(timeIntervalSince1970: seconds)
    }

    /// A process with that id that is a copy of this app.
    static func isPlantoirRunning(_ pid: Int32) -> Bool {
        if pid == ProcessInfo.processInfo.processIdentifier {
            return false
        }
        guard let running = NSRunningApplication(processIdentifier: pid) else {
            return false
        }
        return running.bundleIdentifier == Bundle.main.bundleIdentifier
    }

    /// Whether this process is being debugged (run from Xcode).
    static func isRunFromXcode() -> Bool {
        var information: kinfo_proc = kinfo_proc()
        var size: Int = MemoryLayout<kinfo_proc>.stride
        var name: [Int32] = [CTL_KERN, KERN_PROC, KERN_PROC_PID, getpid()]
        if sysctl(&name, 4, &information, &size, nil, 0) != 0 {
            return false
        }
        return (information.kp_proc.p_flag & P_TRACED) != 0
    }

    /// macOS's crash report for that process: a `Plantoir-….ips` file made
    /// after the run opened whose body names its pid.
    static func crashReport(for pid: Int32, madeAfter moment: Date, in folder: URL) -> (fileName: String, madeAt: Date)? {
        let keys: [URLResourceKey] = [.contentModificationDateKey]
        guard let contents = try? FileManager.default.contentsOfDirectory(
            at: folder, includingPropertiesForKeys: keys, options: [.skipsHiddenFiles]
        ) else {
            return nil
        }
        let appName: String = (Bundle.main.object(forInfoDictionaryKey: "CFBundleName") as? String) ?? "Plantoir"
        for url in contents {
            let name: String = url.lastPathComponent
            if !name.hasPrefix(appName + "-") || url.pathExtension != "ips" {
                continue
            }
            let values: URLResourceValues? = try? url.resourceValues(forKeys: Set(keys))
            guard let madeAt = values?.contentModificationDate, madeAt >= moment else {
                continue
            }
            guard let text = try? String(contentsOf: url, encoding: .utf8) else {
                continue
            }
            if namesProcess(pid, text) {
                return (name, madeAt)
            }
        }
        return nil
    }

    /// Whether a crash report's text is about that process id.
    static func namesProcess(_ pid: Int32, _ text: String) -> Bool {
        return text.contains("\"pid\" : \(pid),") || text.contains("\"pid\":\(pid),")
            || text.contains("\"pid\" : \(pid)\n") || text.contains("\"pid\":\(pid)}")
    }

    /// A crash report as the problem report carries it: the account name and
    /// home folder taken out by the cleaning every other file in it gets.
    /// The report is JSON, whose paths are written `\/Users\/name`, so those
    /// are read as plain paths first, or the cleaning would not see them.
    static func cleanedCrashReport(_ text: String) -> String {
        let plainPaths: String = text.replacingOccurrences(of: "\\/", with: "/")
        return withoutDeviceIdentifiers(LogRedactor.redacting(plainPaths))
    }

    /// The fields of a crash report that identify this Mac and nothing about
    /// the crash (#1084 review, L3).
    static let deviceIdentifierFields: [String] = [
        "crashReporterKey", "deviceIdentifierForVendor", "bootSessionUUID", "sleepWakeUUID",
    ]

    /// Each `"field" : "value"` of `deviceIdentifierFields` with its value
    /// taken out; the field name stays, so the record still reads as itself.
    static func withoutDeviceIdentifiers(_ text: String) -> String {
        var result: String = text
        for field in deviceIdentifierFields {
            var searchStart: String.Index = result.startIndex
            while let fieldRange = result.range(of: "\"" + field + "\"", range: searchStart..<result.endIndex) {
                var index: String.Index = fieldRange.upperBound
                while index < result.endIndex && (result[index] == " " || result[index] == ":") {
                    index = result.index(after: index)
                }
                guard index < result.endIndex, result[index] == "\"" else {
                    searchStart = fieldRange.upperBound
                    continue
                }
                let valueStart: String.Index = result.index(after: index)
                guard let valueEnd = result[valueStart...].firstIndex(of: "\"") else {
                    break
                }
                result.replaceSubrange(valueStart..<valueEnd, with: removedIdentifier)
                searchStart = result.index(valueStart, offsetBy: removedIdentifier.count)
            }
        }
        return result
    }

    static let removedIdentifier: String = "[removed: device identifier]"
}
