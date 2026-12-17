import Foundation

/// The constants of Undo and Redo (#899). There is one mode: every step an
/// action records is offered back, and an action whose step cannot be
/// written down is refused before anything changes (Round 25 number 2).
nonisolated enum UndoSwitch {

    // MARK: - Stored properties

    /// Each working folder's list keeps its last fifty steps, counted per
    /// working folder (Russell's ruling 3 on #899; Round 24: one list per
    /// working folder, so a busy folder never pushes another's steps off).
    static let stepsKept: Int = 50

    /// And keeps none older than thirty days, by the step's `madeAt`, per
    /// working folder.
    static let daysKept: Int = 30

    /// A new journal segment starts once the current one passes this size.
    static let segmentBytes: Int = 4 * 1024 * 1024

    /// How long a reader or writer waits for the list's lock before it gives
    /// up: two seconds, the bound the contract's `undo.rule` names.
    static let lockWaitSeconds: Double = 2.0

    /// How long a live step's closing event waits for the lock.
    static let finishWaitSeconds: Double = 10.0

    /// Whether an Undo refused because content it needs is missing from the
    /// list clears the list after saying so once, as ruling 13 does for a
    /// page changed by hand. Content that is missing never comes back, so
    /// otherwise the newest step is offered and refused on every try until
    /// it ages out, and nothing earlier can be undone. Russell has not ruled
    /// on it (held question M9 on U1's second reviews); this is the
    /// recommended answer, built behind this one constant so it is cheap to
    /// turn. A Redo refused this way drops only its redo either way
    /// (ruling 20).
    static let undoRefusedForMissingContentClearsTheList: Bool = true

    /// How long recovery waits before it tries again to put back a step
    /// whose swap was refused (a file another program holds), on the
    /// ordinary path: one minute after the first refusal, doubling, never
    /// more than an hour. An Undo or a Redo always tries at once. Measured
    /// before it (the core review of U1's second round): every action paid
    /// 187 to 255 ms restaging a refused 300-page put-back.
    static let refusedSwapFirstRetrySeconds: Double = 60

    static let refusedSwapLongestWaitSeconds: Double = 3_600
}
