using Plantoir.Core.Scripting;

namespace Plantoir.Core.Undo;

/// <summary>
/// How a step of one file went in when another program saved the same file in
/// the same instant (#1068; the mac's <c>UndoRaceLanding</c>): the file holds
/// the step's new content, and this is what became of the other program's
/// version.
/// </summary>
/// <param name="VersionsKept">The other program's version, by full path, under a name the teacher can see beside the page.
/// Empty when both programs saved the same thing: there was nothing to keep.</param>
internal sealed record UndoRaceLanding(IReadOnlyList<string> VersionsKept)
{
    /// <summary>The names a teacher reads: as Obsidian shows a page, without <c>.md</c>.</summary>
    internal IReadOnlyList<string> NamesKept => NamesOf(VersionsKept);

    /// <summary>Each page's name as Obsidian shows it.</summary>
    internal static IReadOnlyList<string> NamesOf(IReadOnlyList<string> pages)
    {
        var names = new List<string>();
        foreach (string page in pages) names.Add(Path.GetFileNameWithoutExtension(page));
        return names;
    }
}

/// <summary>
/// A step that changed one page alone, made although another program saved that
/// page as it went in (#1068, ruling 223.7; the mac's <c>UndoRaceOnOnePage</c>).
/// </summary>
/// <param name="Page">The page, by its path inside the working folder.</param>
/// <param name="PageFile">The page, whole path.</param>
/// <param name="VersionsKept">The other program's version, whole path, under a name the teacher can see; empty when both saved the same thing.</param>
internal sealed record UndoRaceOnOnePage(string Page, string PageFile, IReadOnlyList<string> VersionsKept);

/// <summary>
/// <c>shared-rules.json</c> → <c>undo.rule.aRaceOnOneFile</c> (#1068; the
/// mac's <c>UndoRaceOnOneFile</c>): Plantoir clears up after itself when
/// another program wrote into the one file of a step as the step went in, and
/// what it wrote could not be put back.
/// </summary>
internal static class UndoRaceOnOneFile
{
    /// <summary>
    /// Settles what is beside the file, or answers null, having changed
    /// nothing, when this is not such a race: the file does not hold exactly
    /// the step's new content, so recovery settles the step instead.
    /// </summary>
    /// <param name="keptOriginals">The full path of each original this swap could not put back (<see cref="UndoSwapResult.Refused.KeptOriginals"/>).</param>
    internal static UndoRaceLanding? Settle(IReadOnlyList<UndoSwapTarget> targets, IReadOnlyList<string> keptOriginals,
                                            string? course, long? section, Action<UndoTrailLine>? trail)
    {
        if (targets.Count != 1) return null;
        UndoSwapTarget target = targets[0];
        if (target.Change is not null || target.Replacement is not { } newContent) return null;
        if (!Holds(target.FullPath, newContent)) return null;

        int slash = target.RelativePath.LastIndexOf('/');
        string placeFolder = slash < 0 ? "" : target.RelativePath[..(slash + 1)];
        var versionsKept = new List<string>();
        foreach (string kept in keptOriginals)
        {
            // The same as the page, or the page as Plantoir read it, which
            // the Undo list holds: nothing is lost when it goes. One that
            // cannot be read counts as different.
            if (Holds(kept, newContent) || (target.Expected is { } expected && Holds(kept, expected)))
            {
                UndoStagedFile.RemoveByName(kept);
                continue;
            }
            string? visible = null;
            bool named = UndoSwap.RenameToAVisibleName(kept, target.FullPath, isAPage: true, candidate =>
            {
                visible = candidate;
                trail?.Invoke(new UndoTrailLine(ActivityTrail.Event.UndoKeptAPageUnderAVisibleName, course, section,
                                                UndoTrail.KeptAPageWords(target.RelativePath, placeFolder + Path.GetFileName(candidate))));
            });
            if (named && visible is not null) versionsKept.Add(visible);
        }
        return new UndoRaceLanding(versionsKept);
    }

    /// <summary>Whether the file at this path holds exactly these bytes; false when it cannot be read.</summary>
    private static bool Holds(string fullPath, byte[] content) =>
        UndoCurrent.Read(fullPath) is UndoCurrent.Bytes bytes && bytes.Content.AsSpan().SequenceEqual(content);
}
