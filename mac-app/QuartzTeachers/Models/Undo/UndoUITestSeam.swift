import Foundation

#if DEBUG
/// The one way a test through the real window can make a change go in part
/// way (#899, U3c; Russell's ruling of 2026-11-20, night, is tested with a
/// real window). Debug builds only, and only with `--state-dir`, so an
/// isolated launch is the only launch that can ask for it: a teacher's app
/// never reads the flag.
///
/// `--ui-test-edit-races-the-swap <file name>` makes the FIRST swap of a
/// file with that name behave as another program editing it in place as
/// the swap goes in, with the put-back then failing: the change goes in and
/// what the file held a moment before is kept beside it under its hidden
/// name (`JournaledStepError.leftPartWay`). Every later swap is untouched.
nonisolated enum UndoUITestSeam {

    // MARK: - Stored properties

    static let flag: String = "--ui-test-edit-races-the-swap"

    /// `--ui-test-record-show-in-finder <file>`: the kept-file alerts' Show
    /// in Finder writes the paths it was asked to show into that file, one
    /// per line, instead of bringing Finder to the front.
    static let showInFinderFlag: String = "--ui-test-record-show-in-finder"

    /// Whether the race has been run once: it is never run again. Read and
    /// written from kill-point hooks, so kept under a lock (#1094).
    final class Once: Sendable {

        // MARK: - Stored properties

        private let storedRacedIndex: UndoSeam<Int?> = UndoSeam(nil)

        private let storedDone: UndoSeam<Bool> = UndoSeam(false)

        // MARK: - Computed properties

        var racedIndex: Int? {
            get {
                return storedRacedIndex.value
            }
            set {
                storedRacedIndex.value = newValue
            }
        }

        var done: Bool {
            get {
                return storedDone.value
            }
            set {
                storedDone.value = newValue
            }
        }
    }

    // MARK: - Functions

    /// The file Show in Finder records into, when the arguments ask for it
    /// (with `--state-dir` beside it); otherwise nil.
    static func showInFinderRecord(arguments: [String]) -> URL? {
        guard arguments.contains(RealHome.stateDirectoryFlag),
              let flagIndex = arguments.firstIndex(of: UndoUITestSeam.showInFinderFlag),
              flagIndex + 1 < arguments.count else {
            return nil
        }
        return URL(fileURLWithPath: arguments[flagIndex + 1])
    }

    /// Sets the kill points when the arguments ask for it (with
    /// `--state-dir` beside it); otherwise does nothing.
    static func installIfAsked(arguments: [String]) {
        guard arguments.contains(RealHome.stateDirectoryFlag),
              let flagIndex = arguments.firstIndex(of: UndoUITestSeam.flag),
              flagIndex + 1 < arguments.count else {
            return
        }
        let fileName: String = arguments[flagIndex + 1]
        let once: Once = Once()
        UndoKillPoints.beforeTheRename = { index, url in
            if once.done || url.lastPathComponent != fileName {
                return
            }
            guard let handle = try? FileHandle(forWritingTo: url) else {
                return
            }
            _ = try? handle.seekToEnd()
            try? handle.write(contentsOf: Data("\nEdited in Obsidian as the change went in.\n".utf8))
            try? handle.close()
            once.racedIndex = index
        }
        UndoKillPoints.putBackFailsAt = { index in
            if once.done || once.racedIndex != index {
                return false
            }
            once.done = true
            return true
        }
    }
}
#endif
