namespace Plantoir.Core.Undo;

/// <summary>
/// One folder replaced by another at one place (#899 u7-7a, built on Windows
/// for #826; the mac's <c>UndoOp.isReplacementPair</c>,
/// <c>UndoCheck.replacementPairState</c> and
/// <c>UndoRecovery.finishTheTakeOutOfAReplacementPair</c>): a
/// <c>removeTree</c> immediately followed by a <c>createTree</c> at the very
/// same path, the second exception of
/// <c>file-formats.json → undoJournal.opKinds.wholeOps</c>
/// (<c>shared-rules.json → undo.replacementPairCases</c>). Read, judged and
/// recovered as ONE place; the swap moves its two ops in their order, the
/// folder there taken out first and the other renamed in.
/// </summary>
internal static class UndoReplacementPair
{
    // ---- Functions: which two ops are a pair ---------------------------------------

    /// <summary>Whether these two, ADJACENT and in this order, are a pair: spelled alike byte for byte. Adjacency is the caller's.</summary>
    internal static bool Is(UndoOp removal, UndoOp creation) =>
        removal.Kind == UndoOp.RemoveTree && creation.Kind == UndoOp.CreateTree
        && removal.Path is { } removedAt && string.Equals(removedAt, creation.Path, StringComparison.Ordinal);

    /// <summary>Every pair among a step's ops, in order.</summary>
    internal static List<(UndoOp Removal, UndoOp Creation)> In(IReadOnlyList<UndoOp> ops)
    {
        var pairs = new List<(UndoOp Removal, UndoOp Creation)>();
        int index = 0;
        while (index + 1 < ops.Count)
        {
            if (Is(ops[index], ops[index + 1]))
            {
                pairs.Add((ops[index], ops[index + 1]));
                index += 2;
                continue;
            }
            index++;
        }
        return pairs;
    }

    /// <summary>The pair this very op belongs to, or null.</summary>
    internal static (UndoOp Removal, UndoOp Creation)? Holding(UndoOp op, IReadOnlyList<UndoOp> ops)
    {
        if (op.Kind is not (UndoOp.RemoveTree or UndoOp.CreateTree)) return null;
        foreach ((UndoOp removal, UndoOp creation) in In(ops))
        {
            if (ReferenceEquals(removal, op) || ReferenceEquals(creation, op)) return (removal, creation);
        }
        return null;
    }

    // ---- Functions: where a pair stands --------------------------------------------

    /// <summary>
    /// After when the place holds the createTree's folder (its listing, or as
    /// made), before when it holds the removeTree's, cannot tell when either
    /// reading cannot be made now, and changed since for anything else,
    /// nothing at the place included.
    /// </summary>
    internal static UndoOpState StateOf(UndoOp removal, UndoOp creation, string root, IUndoExternalPlaces places,
                                        Func<string, bool>? cannotRead = null, Func<string, byte[]?>? blob = null)
    {
        UndoOpState made = UndoCheck.WholeStateOf(creation, root, places, cannotRead, blob: blob);
        if (made == UndoOpState.After) return UndoOpState.After;
        UndoOpState removed = UndoCheck.WholeStateOf(removal, root, places, cannotRead, blob: blob);
        if (removed == UndoOpState.Before) return UndoOpState.Before;
        if (made == UndoOpState.CannotTell || removed == UndoOpState.CannotTell) return UndoOpState.CannotTell;
        return UndoOpState.Neither;
    }

    /// <summary>Whether a folder found set aside at a pair's place is, by its listing, one of the pair's two: put back, it is as recorded and needs no line.</summary>
    internal static bool ListsAsEitherSide(string folder, string place, IReadOnlyList<UndoOp> ops)
    {
        foreach ((UndoOp removal, UndoOp creation) in In(ops))
        {
            if (!string.Equals(removal.Path, place, StringComparison.OrdinalIgnoreCase)) continue;
            string? listed = UndoTreeReading.Read(folder, UndoListingRules.ForPlace(removal.Path!)).ListingSha;
            return listed is not null && (listed == removal.ListingSha || listed == creation.ListingSha);
        }
        return false;
    }

    // ---- Functions: recovery -------------------------------------------------------

    /// <summary>
    /// Before recovery's tidy: a pair stopped after its folder came in and
    /// before the folder taken out was deleted. When the place holds the
    /// folder the work was moving TO, and the folder aside under this work's
    /// <c>-orig</c> name is the one it was moving FROM (as the swap judges a
    /// take-out, a course Obsidian opened since it was made included), the
    /// folder aside goes as a finished take-out's does. Anything else is the
    /// tidy's, which puts a folder aside back into a free place.
    /// </summary>
    internal static void FinishTheTakeOut(UndoStep step, string label, bool goingForward, string root, UndoJournal journal)
    {
        foreach ((UndoOp removal, UndoOp creation) in In(step.Ops))
        {
            string path = creation.Path!;
            if ((goingForward ? removal.ListingSha : creation.ListingSha) is not { } outgoingSha) continue;
            if (UndoPlaces.FirstPlaceLeadingOut(root, creation) is not null) continue;
            UndoOpState wanted = goingForward ? UndoOpState.After : UndoOpState.Before;
            if (StateOf(removal, creation, root, new UndoAppExternalPlaces(), blob: journal.Blob) != wanted) continue;
            string place = UndoTreeReading.Under(root, path);
            string placeName = Path.GetFileName(place);
            string folder = Path.GetDirectoryName(place)!;
            List<string> entries;
            try { entries = Directory.EnumerateDirectories(folder, "." + placeName + UndoSwap.StagedMarker + "*").ToList(); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { continue; }
            foreach (string aside in entries)
            {
                string name = Path.GetFileName(aside);
                if (!UndoSwap.IsStaged(name, label) || !UndoSwap.IsAFolderSetAside(aside)) continue;
                if (!string.Equals(UndoSwap.PlaceOfStagedName(name), placeName, StringComparison.OrdinalIgnoreCase)) continue;
                UndoListingRule rule = UndoListingRules.ForPlace(path);
                UndoTreeReading now = UndoTreeReading.Read(aside, rule);
                if (now.ListingSha != outgoingSha && !UndoAsMade.IsAsMadeFromTheList(outgoingSha, journal.Blob, now, aside, rule)) continue;
                UndoSwap.RemoveAFolderTakenOut(aside, null);
            }
        }
    }
}
