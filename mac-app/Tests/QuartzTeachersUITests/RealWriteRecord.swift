import Foundation

/// What the copy under test wrote down about its own writes
/// (`RealWriteRecorder`, in the product), and what follows from it (#985).
struct RealWriteRecord {

    // MARK: - Stored properties

    /// The launch argument that asks for it: `RealWriteRecorder.flag`.
    static let flag: String = "--ui-test-record-real-writes"

    /// It was listening from the start.
    var isWatching: Bool = false

    /// It heard everything up to the end of the process.
    var isFinished: Bool = false

    /// macOS dropped some file events.
    var missedEvents: Bool = false

    /// The copy under test started another process, whose writes are not here.
    var startedAChild: Bool = false

    /// Files in the real home folder this copy changed, or held open to change.
    var files: [String] = []

    /// Real settings that changed as this copy changed one.
    var settings: Set<String> = []

    // MARK: - Computed properties

    /// Whether a changed file that is not in `files` was certainly changed by
    /// somebody else.
    var seesEveryFile: Bool {
        return isWatching && isFinished && missedEvents == false && startedAChild == false
    }

    // MARK: - Initializer

    init(text: String) {
        for line in text.components(separatedBy: "\n") {
            if line == "watching" {
                isWatching = true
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
        let places: [String] = [
            "/Library/Logs/Plantoir",
            "/Library/Application Support/Plantoir",
            "/Library/LaunchAgents/ca.russellgordon.Plantoir",
            "/Library/Preferences/ca.russellgordon.Plantoir",
            "/Library/Preferences/preferences.plist",
        ]
        var leaked: [String] = []
        for file in files {
            for place in places where file.hasPrefix(home.path + place) {
                leaked.append(file)
            }
        }
        return leaked
    }

    /// Sorts what changed in the real state into what this copy must answer
    /// for and what nobody can say. What is in neither was another Plantoir's.
    ///
    /// With no other Plantoir open, every change counts against this copy, as
    /// it always has. With one open, a changed file is that copy's when the
    /// record saw every file and does not name it. A changed setting is never
    /// certain: the preferences daemon writes them all.
    func verdict(
        on differences: [RealStateDifference], anotherPlantoirWasOpen: Bool
    ) -> (leaks: [String], cannotTell: [String]) {
        var leaks: [String] = []
        var cannotTell: [String] = []
        for difference in differences {
            if anotherPlantoirWasOpen == false {
                leaks.append(difference.sentence)
                continue
            }
            switch difference.subject {
            case .file(let path):
                if files.contains(path) {
                    leaks.append(difference.sentence)
                } else if seesEveryFile == false {
                    cannotTell.append(difference.sentence)
                }
            case .setting(let key):
                if settings.contains(key) {
                    cannotTell.append(difference.sentence + " as this copy changed a setting")
                } else {
                    cannotTell.append(difference.sentence)
                }
            }
        }
        return (leaks: leaks, cannotTell: cannotTell)
    }
}

/// One thing that differs in the teacher's real state.
struct RealStateDifference {

    // MARK: - Types

    enum Subject {
        case file(path: String)
        case setting(key: String)
    }

    // MARK: - Stored properties

    let subject: Subject

    /// Names the path or the key, never a value's contents.
    let sentence: String
}
