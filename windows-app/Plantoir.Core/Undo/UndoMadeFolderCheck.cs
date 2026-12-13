namespace Plantoir.Core.Undo;

/// <summary>
/// Whether Undo of a step that made a folder would remove content made since
/// (#899 Win-14, the Windows copy of the mac's U4c-8,
/// <c>UndoMadeFolderCheck.swift</c>). Russell's ruling of 2026-12-11 on #899:
/// "Refusals should be a last resort. In this case we know the undo would
/// remove content. So it should be greyed out: unable to even be invoked."
/// So this check states the rule ahead of its menu: the Edit menu (W11b, held
/// on u7-13 and u7-14) will read it to grey the item. Nothing here is offered
/// or said; the swap's own changed-since refusal stays underneath as the last
/// resort for the instant between the menu's look and the Undo.
///
/// <para>The rule, per op kind (<c>contracts/shared-rules.json</c> →
/// <c>undo.madeFolderChangedRule</c>): a <c>createTree</c> is judged here, by
/// Win-13's <see cref="UndoAsMade.IsAsMade"/>; a <c>writeFile</c> or an
/// <c>editJSON</c> changed since is not judged here.</para>
///
/// <para>Its answer is the plan's for Undo: never <see cref="Answer.NothingMadeSince"/>
/// where <see cref="UndoCheck.Plan"/> would refuse that op as changed since,
/// and never <see cref="Answer.ContentMadeSince"/> where the plan would take
/// the folder out. It writes nothing: the list is read without its lock
/// (<see cref="UndoJournal.Read"/> cuts no torn line), and the folder only
/// read.</para>
/// </summary>
internal static class UndoMadeFolderCheck
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary>What taking one made folder out would do now.</summary>
    internal enum Answer
    {
        /// <summary>The folder is as it was made: Undo can take it out.</summary>
        NothingMadeSince,

        /// <summary>Something in it was added, changed or removed since, a setting chosen in Obsidian, or the folder is gone or a file now.</summary>
        ContentMadeSince,

        /// <summary>Something inside cannot be read, or the working folder cannot be reached, just now.</summary>
        CannotTellNow,
    }

    /// <summary>One <c>createTree</c> op of the step Undo would take next, and its answer.</summary>
    internal sealed record OpAnswer(string Path, Answer Answer);

    // ---- Functions -------------------------------------------------------------------

    /// <summary>
    /// The decision for one made folder, given its made listing, the made
    /// bytes of its files (only the settings files <see cref="UndoAsMade.IsAsMade"/>
    /// compares are used), and what is at its place now.
    /// </summary>
    internal static Answer Decide(UndoTreeListing made, IReadOnlyDictionary<string, byte[]> madeBytes, UndoTreeReading now,
                                  string folderFull, UndoListingRule rule)
    {
        switch (now)
        {
            case UndoTreeReading.CannotRead:
                return Answer.CannotTellNow;
            case UndoTreeReading.Tree:
                return UndoAsMade.IsAsMade(made, madeBytes, now, folderFull, rule) ? Answer.NothingMadeSince : Answer.ContentMadeSince;
            default:
                // Nothing at the place, or a file there.
                return Answer.ContentMadeSince;
        }
    }

    /// <summary>
    /// For the step Undo would take next, each of its <c>createTree</c> ops'
    /// answers, in the step's order; none for a step with no <c>createTree</c>,
    /// when Undo would take no step, or when the list cannot be read.
    /// </summary>
    /// <param name="rootOf">The working folder a step's paths are under, or null when it cannot be reached; by default the door's own (<see cref="UndoRecovery.RootOf"/>).</param>
    internal static IReadOnlyList<OpAnswer> Answers(UndoJournal journal, Func<UndoStep, string?>? rootOf = null)
    {
        var result = new List<OpAnswer>();
        try
        {
            UndoAnswer offered = journal.Offer(journal.Read()).Undo;
            if (offered.Kind != UndoAnswerKind.Step) return result;
            UndoStep step = offered.Step!.Step;
            var madeFolders = new List<UndoOp>();
            foreach (UndoOp op in step.Ops)
            {
                if (op.Kind == UndoOp.CreateTree && op.Path is not null && op.ListingSha is not null) madeFolders.Add(op);
            }
            if (madeFolders.Count == 0) return result;
            string? root = rootOf is null ? UndoRecovery.RootOf(step, journal) : rootOf(step);
            foreach (UndoOp op in madeFolders)
            {
                Answer answer = root is null ? Answer.CannotTellNow : AnswerFor(op, root, journal);
                result.Add(new OpAnswer(op.Path!, answer));
            }
        }
        catch (Exception error) when (error is UndoJournalException or IOException or UnauthorizedAccessException)
        {
            // A list that cannot be read: no answers (the door already greys plain Undo).
            return [];
        }
        return result;
    }

    /// <summary>One <c>createTree</c> op's answer, read as the plan reads it.</summary>
    private static Answer AnswerFor(UndoOp op, string root, UndoJournal journal)
    {
        // The plan's own first check: a place on the op's path that now leads
        // out of the working folder is refused as changed since.
        if (root.Length > 0 && UndoPlaces.FirstPlaceLeadingOut(root, op) is not null) return Answer.ContentMadeSince;
        string folderFull = UndoTreeReading.Under(root, op.Path!);
        UndoListingRule rule = UndoListingRules.ForPlace(op.Path!);
        UndoTreeReading now = UndoTreeReading.Read(folderFull, rule);
        string listingSha = op.ListingSha!;
        if (journal.Blob(listingSha) is not { } listingBytes || UndoTreeListing.Parse(listingBytes) is not { } made
            || !string.Equals(made.Sha, listingSha, StringComparison.Ordinal))
        {
            // The list no longer holds the made side: judged by the listing
            // alone, as the plan judges it then.
            if (now is UndoTreeReading.CannotRead) return Answer.CannotTellNow;
            if (now is UndoTreeReading.Tree tree)
                return string.Equals(tree.Listing.Sha, listingSha, StringComparison.Ordinal) ? Answer.NothingMadeSince : Answer.ContentMadeSince;
            return Answer.ContentMadeSince;
        }
        return Decide(made, UndoAsMade.MadeSettingsBytes(made, journal.Blob), now, folderFull, rule);
    }
}
