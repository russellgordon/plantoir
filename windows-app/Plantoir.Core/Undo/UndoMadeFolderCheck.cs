namespace Plantoir.Core.Undo;

/// <summary>
/// Whether Undo of a step that made a folder would remove content made since
/// (#899 Win-14, the Windows copy of the mac's U4c-8). Tests-first stub.
/// </summary>
internal static class UndoMadeFolderCheck
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary>What taking one made folder out would do now.</summary>
    internal enum Answer
    {
        NothingMadeSince,
        ContentMadeSince,
        CannotTellNow,
    }

    /// <summary>One <c>createTree</c> op of the step Undo would take next, and its answer.</summary>
    internal sealed record OpAnswer(string Path, Answer Answer);

    // ---- Functions -------------------------------------------------------------------

    internal static Answer Decide(UndoTreeListing made, IReadOnlyDictionary<string, byte[]> madeBytes, UndoTreeReading now,
                                  string folderFull, UndoListingRule rule) => Answer.CannotTellNow;

    internal static IReadOnlyList<OpAnswer> Answers(UndoJournal journal, Func<UndoStep, string?>? rootOf = null) => [];
}
