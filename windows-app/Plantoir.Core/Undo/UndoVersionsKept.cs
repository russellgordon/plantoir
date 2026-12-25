using Plantoir.Core.Scripting;

namespace Plantoir.Core.Undo;

/// <summary>Another program's version of a page, under the name the teacher can see beside it (the mac's <c>UndoKeptVersion</c>, #1068).</summary>
/// <param name="Page">The page, by its path inside the working folder.</param>
/// <param name="PageFile">The page, whole path.</param>
/// <param name="KeptFile">The version, whole path.</param>
internal sealed record UndoKeptVersion(string Page, string PageFile, string KeptFile);

/// <summary>
/// Another program's version of a page as it was seen, still to be told: the
/// page's path inside the working folder and the version's content by sha. A
/// file is found again by its content, whichever process gave it its name.
/// </summary>
internal sealed record UndoVersionSeen(string Page, string Sha);

/// <summary>
/// Another program's version of a page is never left in a hidden file once
/// the step beside it is closed (#1068, ruling 223.9; the mac's
/// <c>UndoVersionsKept</c>): whatever closes the step, a button, a recovery or
/// a later change, gives it its visible name here. Plantoir's window and the
/// server that made the change are two processes, so what is still to be told
/// is looked for beside the page (<see cref="Told"/>), never remembered here.
/// </summary>
internal static class UndoVersionsKept
{
    /// <summary>
    /// Inside the list's lock, once the step is closed and tidied: names each
    /// version beside a page of <paramref name="step"/>. Not one: a copy of its
    /// page, content the list holds or recorded, and what Plantoir itself read
    /// or wrote there. The pages of <paramref name="inTheWay"/> were changed by
    /// hand since, and what is kept beside them is named by
    /// <see cref="UndoRecovery.KeepPagesWhosePlaceIsTaken"/>.
    /// </summary>
    /// <param name="notTaken">Content of Plantoir's own that the list would not take, which stays where it is.</param>
    /// <returns>Each one named, for the button that closed the step to tell of.</returns>
    internal static List<UndoKeptVersion> NameEach(UndoStep step, IReadOnlyCollection<string> inTheWay, string root, UndoJournal journal,
                                                   Action<UndoTrailLine>? trail, IReadOnlySet<string>? notTaken = null)
    {
        var named = new List<UndoKeptVersion>();
        foreach ((string path, string page, string kept) in Hidden(step, inTheWay, root, journal, notTaken))
        {
            int slash = path.LastIndexOf('/');
            string folder = slash < 0 ? "" : path[..(slash + 1)];
            string visible = "";
            bool isNamed = UndoSwap.RenameToAVisibleName(kept, page, isAPage: true, keptAs =>
            {
                visible = keptAs;
                trail?.Invoke(new UndoTrailLine(ActivityTrail.Event.UndoKeptAPageUnderAVisibleName, step.Course, step.Section,
                                                UndoTrail.KeptAPageWords(path, folder + Path.GetFileName(keptAs))));
            });
            if (isNamed) named.Add(new UndoKeptVersion(path, page, visible));
        }
        return named;
    }

    /// <summary>Each version of a page still under a hidden name.</summary>
    internal static List<(string Path, string Page, string Kept)> Hidden(UndoStep step, IReadOnlyCollection<string> inTheWay, string root,
                                                                         UndoJournal journal, IReadOnlySet<string>? notTaken = null)
    {
        var hidden = new List<(string, string, string)>();
        IReadOnlySet<string>? own = journal.Memory.WhatIsPlantoirsOwn(KeyOf(journal, step.Seq));
        Func<string, string, bool> listHolds = UndoRecovery.ListHolds(step, root, journal);
        foreach (string path in PagesOf(step))
        {
            if (inTheWay.Contains(path) || !UndoPlaces.StaysInside(root, path)) continue;
            string page = UndoDoor.FullPath(root, path);
            List<string> beside = UndoRecovery.KeptOriginalFiles(step, page);
            if (beside.Count == 0) continue;
            List<string> recorded = UndoRecovery.KeptOriginalsOfWhatWasRecorded(beside.Select(kept => Path.GetFileName(kept)).ToList(), step, root);
            foreach (string kept in beside)
            {
                if (UndoCurrent.ReadWithoutFollowingALink(kept) is not UndoCurrent.Bytes bytes) continue;
                if (recorded.Contains(Path.GetFileName(kept)) || UndoSwap.IsACopyOfItsPlace(kept, page) || listHolds(kept, page)) continue;
                if (notTaken is not null && UndoSwap.HoldsAnyOf(notTaken, kept)) continue;
                if (own?.Contains(OwnKey(path, bytes.Content)) == true) continue;
                hidden.Add((path, page, kept));
            }
        }
        return hidden;
    }

    /// <summary>
    /// The versions of <paramref name="seen"/> that now stand under a visible
    /// name beside their pages, whatever closed the step and named them.
    /// </summary>
    internal static List<UndoKeptVersion> Told(IReadOnlyList<UndoVersionSeen> seen, string root)
    {
        var versions = new List<UndoKeptVersion>();
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (UndoVersionSeen version in seen)
        {
            string page = UndoDoor.FullPath(root, version.Page);
            foreach (string kept in UnderAVisibleName(page))
            {
                if (found.Contains(kept) || UndoCurrent.ReadWithoutFollowingALink(kept) is not UndoCurrent.Bytes bytes) continue;
                if (UndoCheck.Sha(bytes.Content) != version.Sha) continue;
                found.Add(kept);
                versions.Add(new UndoKeptVersion(version.Page, page, kept));
                break;
            }
        }
        return versions;
    }

    /// <summary>What to look for later, for each of <paramref name="versions"/>; one that cannot be read now cannot be found again.</summary>
    internal static List<UndoVersionSeen> Seen(IReadOnlyList<UndoKeptVersion> versions)
    {
        var seen = new List<UndoVersionSeen>();
        foreach (UndoKeptVersion version in versions)
        {
            if (UndoCurrent.ReadWithoutFollowingALink(version.KeptFile) is UndoCurrent.Bytes bytes)
                seen.Add(new UndoVersionSeen(version.Page, UndoCheck.Sha(bytes.Content)));
        }
        return seen;
    }

    /// <summary>Every file beside <paramref name="page"/> under one of the names Undo keeps a page under.</summary>
    private static List<string> UnderAVisibleName(string page)
    {
        var kept = new List<string>();
        string folder = Path.GetDirectoryName(page)!;
        string first = Path.GetFileNameWithoutExtension(UndoSwap.VisibleName(Path.GetFileName(page), 1, isAPage: true));
        try
        {
            foreach (string file in Directory.EnumerateFiles(folder, "*.md"))
            {
                if (Path.GetFileName(file).StartsWith(first, StringComparison.OrdinalIgnoreCase)) kept.Add(file);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        kept.Sort(StringComparer.Ordinal);
        return kept;
    }

    /// <summary>The pages a step changes: a Markdown file, never one a rule keeps true, which is written again and not put back.</summary>
    private static List<string> PagesOf(UndoStep step)
    {
        var pages = new List<string>();
        foreach (UndoOp op in step.Ops)
        {
            if (op.Kind == UndoOp.Recompute || op.IsWhole) continue;
            foreach (string path in op.PathsNamed)
            {
                if (path.EndsWith(".md", StringComparison.OrdinalIgnoreCase) && !pages.Contains(path, StringComparer.OrdinalIgnoreCase)) pages.Add(path);
            }
        }
        return pages;
    }

    /// <summary>A step of a list, for what this process remembers of its content: the same in whichever process made it.</summary>
    internal static string KeyOf(UndoJournal journal, long seq) => UndoProcessMemory.KeyOf(journal.Folder) + "#" + seq;

    /// <summary>One content Plantoir read or wrote at one page.</summary>
    internal static string OwnKey(string path, byte[] content) => path.ToUpperInvariant() + "|" + UndoCheck.Sha(content);
}
