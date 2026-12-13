using Plantoir.Core.Models;

namespace Plantoir.Core.SharedMedia;

/// <summary>One file found in Media: the mac's <c>SharedMediaStore.WalkedFile</c>.</summary>
/// <param name="Path">From the course folder: <c>Media/…</c>, <c>/</c> between parts, the listing's own name.</param>
/// <param name="SourcePath">Where it is on this disk, to be read.</param>
/// <param name="Size">Its length in bytes.</param>
/// <param name="Modified">When it was last changed.</param>
public sealed record SharedMediaWalkedFile(string Path, string SourcePath, long Size, DateTimeOffset Modified);

/// <summary>Everything in a course's Media folder: the mac's <c>SharedMediaStore.WalkedMedia</c>.</summary>
/// <param name="Files">Every file the whole zip would hold under <c>Media/</c>.</param>
/// <param name="Folders">Every folder walked, <c>Media</c> itself first, an empty one included.</param>
public sealed record SharedMediaWalked(IReadOnlyList<SharedMediaWalkedFile> Files, IReadOnlyList<SharedMediaList.MediaFolder> Folders);

/// <summary>
/// The small backup's walk of a course's top-level <c>Media</c> folder (#912 W4):
/// the mac's <c>SharedMediaStore.walkMedia</c> and <c>walk</c>, reading exactly what
/// Windows' OWN whole zip (<see cref="CourseArchiver.ZipFolder"/>) puts under
/// <c>&lt;course&gt;/Media/</c>, so a small and a whole backup made on Windows hold
/// the same course:
/// <list type="bullet">
/// <item>the names the zip leaves out, and directory reparse points, are left out at
/// every depth by the SAME predicate the zip calls
/// (<see cref="CourseArchiver.IsLeftOutOfArchives"/>); the mac's <c>zip -r</c> link
/// rules do not apply here (#912 ORDER, "For the director" item 2);</item>
/// <item>files and folders are listed as the zip lists them
/// (<see cref="Directory.EnumerateFiles(string)"/>, then
/// <see cref="Directory.EnumerateDirectories(string)"/>), hidden ones included;</item>
/// <item><see cref="CourseArchiver.PlantoirAddOnsIn"/> is not called: it concerns
/// <c>.obsidian\plugins</c> only, never <c>Media</c>.</item>
/// </list>
/// Every refusal is thrown BEFORE anything is written anywhere, since the walk
/// writes nothing: a folder that cannot be listed (<c>MediaUnreadable</c>, its path
/// inside the course), more than <see cref="MostMediaEntries"/> entries
/// (<c>MediaHasTooManyEntries</c>), and, when asked, a path the list's own rule
/// refuses (<c>MediaNameCannotBeKept</c>). No refusal names a file outside Media.
/// </summary>
public static class SharedMediaWalk
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary>The most files and folders a walk takes: the mac's <c>mostMediaEntries</c>.</summary>
    public const int MostMediaEntries = 200_000;

    // ---- Functions -----------------------------------------------------------------

    /// <summary>
    /// Everything in the course's folder listed as exactly <c>Media</c> (ordinal: a
    /// folder listed as <c>media</c> is not it, and a small backup then leaves
    /// nothing out); null when there is none, when it is a link the zip would skip,
    /// or when the course folder cannot be listed. With
    /// <paramref name="refusingNamesTheListCannotCarry"/>, a kept path
    /// <see cref="SharedMediaList.IsSafeMediaPath"/> refuses throws
    /// <c>MediaNameCannotBeKept</c>; a restore's search of the course passes false.
    /// </summary>
    public static SharedMediaWalked? Media(string courseFolder, bool refusingNamesTheListCannotCarry) =>
        Media(courseFolder, refusingNamesTheListCannotCarry, MostMediaEntries, leavingOutWhatTheZipLeavesOut: true);

    /// <summary>
    /// The walk a restore's search of the current course takes: every name, as the
    /// mac's <c>checksumsOfMedia</c> walks with <c>namesLeftOut: []</c>; only a link
    /// to a folder is skipped, as the mac's walk skips what it cannot follow.
    /// </summary>
    public static SharedMediaWalked? MediaLeavingOutNothing(string courseFolder) =>
        Media(courseFolder, refusingNamesTheListCannotCarry: false, MostMediaEntries, leavingOutWhatTheZipLeavesOut: false);

    /// <summary>The walk with its limit given: a test's seam; the product passes <see cref="MostMediaEntries"/>.</summary>
    internal static SharedMediaWalked? Media(string courseFolder, bool refusingNamesTheListCannotCarry, int mostEntries) =>
        Media(courseFolder, refusingNamesTheListCannotCarry, mostEntries, leavingOutWhatTheZipLeavesOut: true);

    private static SharedMediaWalked? Media(string courseFolder, bool refusingNamesTheListCannotCarry, int mostEntries,
                                            bool leavingOutWhatTheZipLeavesOut)
    {
        string? mediaFolder = null;
        try
        {
            foreach (string folder in Directory.EnumerateDirectories(courseFolder))
            {
                if (string.Equals(Path.GetFileName(folder), SharedMediaList.MediaFolderName, StringComparison.Ordinal))
                {
                    mediaFolder = folder;
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        if (mediaFolder is null || IsSkipped(mediaFolder, isFolder: true, leavingOutWhatTheZipLeavesOut))
        {
            return null;
        }
        List<SharedMediaWalkedFile> files = [];
        List<SharedMediaList.MediaFolder> folders = [new SharedMediaList.MediaFolder(SharedMediaList.MediaFolderName)];
        Walk(mediaFolder, SharedMediaList.MediaFolderName, refusingNamesTheListCannotCarry, mostEntries,
             leavingOutWhatTheZipLeavesOut, files, folders);
        return new SharedMediaWalked(files, folders);
    }

    private static void Walk(string folder, string relativePath, bool refusingNamesTheListCannotCarry, int mostEntries,
                             bool leavingOutWhatTheZipLeavesOut, List<SharedMediaWalkedFile> files, List<SharedMediaList.MediaFolder> folders)
    {
        List<string> fileEntries = [];
        List<string> folderEntries = [];
        try
        {
            foreach (string file in Directory.EnumerateFiles(folder))
            {
                fileEntries.Add(file);
            }
            foreach (string sub in Directory.EnumerateDirectories(folder))
            {
                folderEntries.Add(sub);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Named by its path inside Media ("unit 2"), as ruled (#912 eve-2).
            throw SharedMediaProblem.MediaFolderUnreadable(RestoreWholeCourseWording.PathInsideMedia(relativePath));
        }
        foreach (string file in fileEntries)
        {
            if (IsSkipped(file, isFolder: false, leavingOutWhatTheZipLeavesOut))
            {
                continue;
            }
            CountOneMore(files, folders, mostEntries);
            string childPath = relativePath + "/" + Path.GetFileName(file);
            RefuseANameTheListCannotCarry(childPath, refusingNamesTheListCannotCarry);
            FileInfo facts;
            try
            {
                facts = new FileInfo(file);
                files.Add(new SharedMediaWalkedFile(childPath, file, facts.Length,
                    new DateTimeOffset(facts.LastWriteTimeUtc, TimeSpan.Zero)));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Named by its path inside Media ("unit 2/graph.png"), as ruled (#912 eve-2b).
                throw SharedMediaProblem.MediaUnreadable(RestoreWholeCourseWording.PathInsideMedia(childPath));
            }
        }
        foreach (string sub in folderEntries)
        {
            if (IsSkipped(sub, isFolder: true, leavingOutWhatTheZipLeavesOut))
            {
                continue;
            }
            CountOneMore(files, folders, mostEntries);
            string childPath = relativePath + "/" + Path.GetFileName(sub);
            RefuseANameTheListCannotCarry(childPath, refusingNamesTheListCannotCarry);
            folders.Add(new SharedMediaList.MediaFolder(childPath));
            Walk(sub, childPath, refusingNamesTheListCannotCarry, mostEntries, leavingOutWhatTheZipLeavesOut, files, folders);
        }
    }

    /// <summary>
    /// Whether the walk passes over an entry: what the whole zip leaves out, or, for a
    /// restore's search, only a link to a folder.
    /// </summary>
    private static bool IsSkipped(string path, bool isFolder, bool leavingOutWhatTheZipLeavesOut)
    {
        if (leavingOutWhatTheZipLeavesOut)
        {
            return CourseArchiver.IsLeftOutOfArchives(path, isFolder);
        }
        return isFolder && (new DirectoryInfo(path).Attributes & FileAttributes.ReparsePoint) != 0;
    }

    /// <summary>Refuses the next entry when the walk already holds the most it takes, as the mac checks before each.</summary>
    private static void CountOneMore(List<SharedMediaWalkedFile> files, List<SharedMediaList.MediaFolder> folders, int mostEntries)
    {
        if (files.Count + folders.Count >= mostEntries)
        {
            throw SharedMediaProblem.MediaHasTooManyEntries(mostEntries);
        }
    }

    private static void RefuseANameTheListCannotCarry(string childPath, bool refusing)
    {
        if (refusing && !SharedMediaList.IsSafeMediaPath(childPath))
        {
            throw SharedMediaProblem.MediaNameCannotBeKept(childPath);
        }
    }
}
