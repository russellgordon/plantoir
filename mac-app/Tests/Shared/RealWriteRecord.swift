import Foundation

/// What the copy under test wrote down about its own writes
/// (`RealWriteRecorder`, in the product), and what follows from it (#985).
///
/// Here rather than in the UI target so the unit suite can test it.
struct RealWriteRecord {

    // MARK: - Stored properties

    /// The launch argument that asks for it: `RealWriteRecorder.flag`.
    static let flag: String = "--ui-test-record-real-writes"

    /// Plantoir's own real records, each as the start of a path in the home
    /// folder. The recorder listens to every one (`foldersWatched`).
    static let realPlaces: [String] = [
        "/Library/Logs/Plantoir",
        "/Library/Application Support/Plantoir",
        "/Library/LaunchAgents/ca.russellgordon.Plantoir",
        "/Library/Preferences/ca.russellgordon.Plantoir",
        "/Library/Preferences/preferences.plist",
    ]

    /// It was listening from the start.
    var isWatching: Bool = false

    /// No file event came at the start, however often it asked.
    var isUnheard: Bool = false

    /// The app reached the end of its quit, whatever was heard.
    var hasEnded: Bool = false

    /// It heard everything up to the end of the process.
    var isFinished: Bool = false

    /// macOS dropped some file events.
    var missedEvents: Bool = false

    /// The copy under test started another process, whose writes are not here.
    var startedAChild: Bool = false

    /// Files in the real home folder this copy changed, or held open to change.
    var files: [String] = []

    /// Real settings of Plantoir's own that changed while this copy ran.
    /// Nearly always its own doing, but another copy's change is named too
    /// when it lands between two of the recorder's looks.
    /// Not AppKit's (`appkit` lines): those are written on every run and put
    /// back at once (#361), so only the comparison judges them.
    var settings: Set<String> = []

    // MARK: - Computed properties

    /// Why this record shows nothing, or nil when it can be read: a failure of
    /// the test and never a skip, since a fault in the recorder looks the same.
    ///
    /// The one record with no `finished` that is not here is one that ran to
    /// the app's end after macOS SAID it had dropped events: the last event may
    /// be among those, and the test skips for them (`skipMessage`).
    var whyItShowsNothing: String? {
        if isUnheard {
            return "The app under test asked macOS for its file events, again and again, and never heard one, so its own "
                + "writes were not recorded. Either the recorder is broken, or this Mac is too busy to send any."
        }
        if hasEnded == false {
            return "The record of the app's own writes stops before the app ended."
        }
        if isFinished == false && missedEvents == false {
            return "The app under test waited for the last of its file events and never heard it, so the record of its own "
                + "writes may not be complete. Either the recorder is broken, or this Mac is too busy to send it."
        }
        return nil
    }

    /// Who may have changed a file that is not in `files`, with another
    /// Plantoir open. Never that copy for certain: nothing records what a
    /// program macOS starts for the app writes.
    var whoElseMayHaveWrittenAFile: String {
        if isWatching == false || isFinished == false || missedEvents {
            return "either copy, because the record of the app under test is not complete"
        }
        if startedAChild {
            return "the other Plantoir, or a program the app under test started"
        }
        return "the other Plantoir, or a program macOS started for the app under test"
    }

    // MARK: - Initializer

    init(text: String) {
        for line in text.components(separatedBy: "\n") {
            if line == "watching" {
                isWatching = true
            } else if line == "unheard" {
                isUnheard = true
            } else if line == "ended" {
                hasEnded = true
            } else if line == "finished" {
                isFinished = true
            } else if line == "missed" {
                missedEvents = true
            } else if line == "child" {
                startedAChild = true
            } else if line.hasPrefix("file ") {
                files.append(String(line.dropFirst("file ".count)))
            } else if line.hasPrefix("held ") {
                files.append(String(line.dropFirst("held ".count)))
            } else if line.hasPrefix("setting ") {
                settings.insert(String(line.dropFirst("setting ".count)))
            }
        }
    }

    // MARK: - Functions

    /// The files this copy changed that are Plantoir's own real records.
    /// Each one is a leak, whoever else is running.
    func leakedFiles(home: URL) -> [String] {
        var leaked: [String] = []
        for file in files {
            for place in RealWriteRecord.realPlaces where file.hasPrefix(home.path + place) {
                leaked.append(file)
            }
        }
        return leaked
    }

    /// Sorts what changed in the real state into what this copy must answer
    /// for and what nobody can say. Every difference is in one of the two.
    ///
    /// With no other Plantoir open, every change counts against this copy, as
    /// it always has. With one open, a changed file counts against this copy
    /// when the record names it. A changed setting is never certain: the
    /// preferences daemon writes them all.
    ///
    /// **A setting the record names counts by itself**, in the comparison or
    /// not: the daemon may not have written it yet, or it may have been put
    /// back.
    func verdict(
        on differences: [RealStateDifference], anotherPlantoirWasOpen: Bool
    ) -> (leaks: [String], cannotTell: [String]) {
        var leaks: [String] = []
        var cannotTell: [String] = []
        var settingsCompared: Set<String> = []
        for difference in differences {
            if case .setting(let key) = difference.subject {
                settingsCompared.insert(key)
            }
            if anotherPlantoirWasOpen == false {
                leaks.append(difference.sentence)
                continue
            }
            switch difference.subject {
            case .file(let path):
                if files.contains(path) {
                    leaks.append(difference.sentence)
                } else {
                    cannotTell.append(difference.sentence + " (" + whoElseMayHaveWrittenAFile + ")")
                }
            case .setting(let key):
                if settings.contains(key) {
                    cannotTell.append(difference.sentence + ", as the record of the app under test says too")
                } else {
                    cannotTell.append(difference.sentence)
                }
            }
        }
        for key in settings.sorted() where settingsCompared.contains(key) == false {
            let sentence: String = "real preference \(key) changed while the app under test ran, as its record says, "
                + "though the saved file never showed it"
            if anotherPlantoirWasOpen {
                cannotTell.append(sentence)
            } else {
                leaks.append(sentence)
            }
        }
        return (leaks: leaks, cannotTell: cannotTell)
    }

    /// What the test says when it cannot tell, or nil when it can. It claims
    /// nothing beyond what is listed: a setting can still be on its way to
    /// the disk.
    ///
    /// **A record that lost file events is never a pass**, with nothing
    /// changed and no other Plantoir open: for the folders the comparison
    /// leaves out, the record is the only witness.
    func skipMessage(cannotTell: [String]) -> String? {
        var sentences: [String] = []
        if cannotTell.isEmpty == false {
            sentences.append(
                "Another Plantoir was open, so this run cannot say whether the app under test changed these: "
                + cannotTell.joined(separator: "; ")
                + ". Nothing else was found against it. To check these too, run this test with no other Plantoir open."
            )
        }
        if missedEvents {
            sentences.append(
                "macOS dropped some file events while the app under test ran, so its record of its own writes is not "
                + "complete. This run cannot say whether it wrote in the real folders that only the record covers: undo, "
                + "tools, toolchain-index, set-up and models in Application Support/Plantoir, and anything deeper than one "
                + "level in the folders that are compared. Run this test again while less is being written in Library in the home folder."
            )
        }
        if sentences.isEmpty {
            return nil
        }
        return sentences.joined(separator: " ")
    }
}

/// One thing that differs in the teacher's real state.
struct RealStateDifference {

    // MARK: - Types

    enum Subject: Hashable {
        case file(path: String)
        case setting(key: String)
    }

    // MARK: - Stored properties

    let subject: Subject

    /// Names the path or the key, never a value's contents.
    let sentence: String

    // MARK: - Functions

    /// Everything that differed in any of the looks, each thing once and as it
    /// was last seen. Every look is taken, whatever the first ones show: a
    /// changed setting reaches the disk seconds after the change.
    static func everySeen(
        inLooks looks: Int, secondsBetween: TimeInterval, look: () throws -> [RealStateDifference]
    ) rethrows -> [RealStateDifference] {
        var seen: [RealStateDifference] = []
        var places: [Subject: Int] = [:]
        for number in 0..<looks {
            if number > 0 {
                Thread.sleep(forTimeInterval: secondsBetween)
            }
            for difference in try look() {
                if let place = places[difference.subject] {
                    seen[place] = difference
                } else {
                    places[difference.subject] = seen.count
                    seen.append(difference)
                }
            }
        }
        return seen
    }
}
