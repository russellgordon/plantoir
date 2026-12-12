import Foundation

/// Whether Undo of a step that made a folder would remove content made
/// since (#899 U4c-8). Russell's ruling of 2026-12-11 on #899: "Refusals
/// should be a last resort. In this case we know the undo would remove
/// content. So it should be greyed out: unable to even be invoked." So
/// this check states the rule ahead of its menu: the Edit menu (U7) reads
/// it to grey the item, as ruling 10's plain greyed "Undo" already does for
/// a folder that cannot be reached. Nothing here is offered or said; the
/// swap's own changed-since refusal stays underneath as the last resort for
/// the instant between the menu's look and the Undo.
///
/// The rule, per op kind (`contracts/shared-rules.json` →
/// `undo.madeFolderChangedRule`): a `createTree` is judged here, by row
/// 8a's `UndoTreeListing.isAsMade`; a `writeFile` or an `editJSON` changed
/// since is not judged here (U7's question).
///
/// Its answer is exactly the plan's for Undo: never `.nothingMadeSince`
/// where `UndoCheck.plan` would refuse that op as changed since, and never
/// `.contentMadeSince` where the plan would take the folder out. It writes
/// nothing: the list is read without its lock, as `UndoJournal.offer()`
/// reads it.
nonisolated enum UndoMadeFolderCheck {

    // MARK: - Stored properties

    /// What taking one made folder out would do now.
    enum Answer: String, Equatable, Sendable {
        /// The folder is as it was made (`isAsMade`): Undo can take it out.
        case nothingMadeSince
        /// Something in it was added, changed or removed since, a setting
        /// was chosen in Obsidian, or the folder is gone or is a file now:
        /// Undo would remove content, so it is greyed.
        case contentMadeSince
        /// Something inside cannot be read, or the working folder cannot be
        /// reached, just now.
        case cannotTellNow
    }

    /// One `createTree` op of the step Undo would take next, and its answer.
    struct OpAnswer: Equatable, Sendable {

        // MARK: - Stored properties

        /// The op's path inside the working folder.
        let path: String

        let answer: Answer
    }

    // MARK: - Functions

    /// The decision for one made folder, given its made listing, the made
    /// bytes of its files (only the settings files `isAsMade` compares are
    /// used), and what is at its place now.
    static func decide(
        made: UndoTreeListing, madeContents: [String: Data], now: UndoTreeReading,
        folderURL: URL, rule: UndoTreeListing.Rule
    ) -> Answer {
        return .cannotTellNow
    }

    /// For the step Undo would take next, each of its `createTree` ops'
    /// answers, in the step's order; none for a step with no `createTree`,
    /// or when Undo would take no step.
    static func answers(
        in journal: UndoJournal,
        resolveRoot: (UndoWorkingFolder) -> URL? = UndoReach.root
    ) -> [OpAnswer] {
        return []
    }
}
