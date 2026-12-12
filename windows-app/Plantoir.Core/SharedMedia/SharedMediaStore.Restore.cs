using System.IO.Compression;

namespace Plantoir.Core.SharedMedia;

/// <summary>
/// Reading a small backup's list and putting its Media back (#912 W6): the mac's
/// <c>SharedMediaStore</c> 747 to 952 (<c>list(insideZipAt:)</c>,
/// <c>list(inUnpackedBackupAt:backupFileName:)</c>, <c>refuseUnlessItsMediaWasPutBack</c>,
/// <c>list(ofBackupNamed:zipURL:)</c>, <c>forBackup</c>, <c>putPicturesBack</c>,
/// <c>beginRestore</c>, <c>checksumsOfMedia</c>, <c>pathsNotHeld</c>), by
/// <c>course-management.json</c> → <c>backups.sharedMedia.restoreRule</c>. Nothing
/// calls these yet: the doors are W8's and W10's.
/// <para>No path here relies on the zip reader checking CRC-32 (W5 found .NET 9's
/// does not): the list is decoded and its every path and checksum checked by
/// <see cref="SharedMediaList.Decode"/>, and every file put back is checked against
/// its listed checksum after it is copied, whatever it was read from.</para>
/// </summary>
public sealed partial class SharedMediaStore
{
    // ---- Functions: reading a small backup's list ----------------------------------

    /// <summary>
    /// The list inside a small backup's zip, its <c>.plantoir-backup.json</c> entry;
    /// a zip that cannot be read, or an entry missing, empty or not decoding, is
    /// <c>ListUnreadable</c> naming the zip's file name.
    /// </summary>
    public static SharedMediaList ListInsideZip(string zipPath)
    {
        string zipName = Path.GetFileName(zipPath);
        byte[] data;
        try
        {
            using ZipArchive archive = ZipFile.OpenRead(zipPath);
            ZipArchiveEntry? entry = archive.GetEntry(SharedMediaNames.Marker);
            if (entry is null)
            {
                throw SharedMediaProblem.ListUnreadable(zipName);
            }
            using Stream stream = entry.Open();
            using MemoryStream bytes = new MemoryStream();
            stream.CopyTo(bytes);
            data = bytes.ToArray();
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            throw SharedMediaProblem.ListUnreadable(zipName);
        }
        if (data.Length == 0)
        {
            throw SharedMediaProblem.ListUnreadable(zipName);
        }
        return Decoded(data, zipName);
    }

    /// <summary>
    /// The list a backup unpacked into <paramref name="unpacked"/> carried at its root,
    /// or null when it carried none: a whole zip. <paramref name="backupFileName"/> is
    /// the backup's, for the words if the list cannot be read.
    /// </summary>
    public static SharedMediaList? ListInUnpackedBackup(string unpacked, string backupFileName)
    {
        string marker = Path.Combine(unpacked, SharedMediaNames.Marker);
        if (!File.Exists(marker) && !Directory.Exists(marker))
        {
            return null;
        }
        byte[] data;
        try
        {
            data = File.ReadAllBytes(marker);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw SharedMediaProblem.ListUnreadable(backupFileName);
        }
        return Decoded(data, backupFileName);
    }

    /// <summary>
    /// <b>The guard every restore door must call</b> after unpacking a backup and
    /// before swapping anything into the course: a small backup unpacks into its pages
    /// plus <c>.plantoir-backup.json</c> at the root, and swapped in as it is would take
    /// the course's whole Media folder away and report success. The marker stays until
    /// <see cref="SharedMediaRestore.Fill"/> has put the Media back, so anything at its
    /// name refuses with <c>MediaNotPutBack</c>, nothing changed. A whole zip carries
    /// no marker and passes.
    /// </summary>
    public static void RefuseUnlessItsMediaWasPutBack(string unpacked, string backupFileName)
    {
        string marker = Path.Combine(unpacked, SharedMediaNames.Marker);
        if (File.Exists(marker) || Directory.Exists(marker))
        {
            throw SharedMediaProblem.MediaNotPutBack(backupFileName);
        }
    }

    /// <summary>
    /// The list of a small backup: its copy in <c>lists\</c> when that reads and names
    /// this zip, otherwise the one inside the zip (<c>ListUnreadable</c> when there is
    /// no zip to read).
    /// </summary>
    public SharedMediaList ListOfBackupNamed(string zipName, string? zipPath)
    {
        string copyPath = Path.Combine(StoreFolder, SharedMediaNames.BackupListOf(zipName).Replace('/', Path.DirectorySeparatorChar));
        try
        {
            SharedMediaList copy = SharedMediaList.Decode(File.ReadAllBytes(copyPath));
            if (string.Equals(copy.BackupName, zipName, StringComparison.Ordinal))
            {
                return copy;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SharedMediaListException) { }
        if (zipPath is null)
        {
            throw SharedMediaProblem.ListUnreadable(zipName);
        }
        return ListInsideZip(zipPath);
    }

    // ---- Functions: putting a small backup's Media back ----------------------------

    /// <summary>
    /// The store a backup's pictures are kept in: the one of the working folder the
    /// backup sits in, <c>&lt;courses&gt;\_backups\&lt;CODE&gt;\&lt;zip&gt;</c>, so the
    /// <c>courses</c> folder three folders above the zip. A zip from anywhere else gets
    /// a store that holds nothing it lists.
    /// </summary>
    public static SharedMediaStore ForBackup(string zipPath)
    {
        string codeFolder = Above(Path.GetFullPath(zipPath));
        string backupsFolder = Above(codeFolder);
        string coursesFolder = Above(backupsFolder);
        return new SharedMediaStore(coursesFolder);
    }

    /// <summary>
    /// The filling every door that unpacks a whole backup shares (W8's whole-course
    /// restore, W10's Import for Reference): reads the list the backup unpacked into
    /// <paramref name="unpacked"/> carried (none: a whole zip, and nothing is asked of
    /// the store), starts the restore (<paramref name="holding"/> receives it at once,
    /// so the caller lets go of the lock whatever happens next), and fills the course
    /// at <paramref name="payload"/> when any listed picture can be found. Returns the
    /// paths inside the course not put back. When none can be found nothing is filled
    /// and the marker stays, so <see cref="RefuseUnlessItsMediaWasPutBack"/> refuses.
    /// </summary>
    public IReadOnlyList<string> PutPicturesBack(string unpacked, string payload, string? currentCourseFolder,
                                                 string backupFileName, Action<SharedMediaRestore> holding)
    {
        SharedMediaList? list = ListInUnpackedBackup(unpacked, backupFileName);
        if (list is null)
        {
            return [];
        }
        SharedMediaRestore restore = BeginRestore(list, currentCourseFolder);
        holding(restore);
        if (!restore.CanBeRestored)
        {
            return [];
        }
        SharedMediaRestore.Filled filled = restore.Fill(payload, backupFileName);
        return filled.Missing;
    }

    /// <summary>
    /// Starts putting a small backup's Media back: takes the store's shared lock (so no
    /// sweep runs until <see cref="SharedMediaRestore.End"/>; the store's folder is never
    /// made for it), and finds each listed file, in the store first, then in the course's
    /// CURRENT Media folder, checking every one against its checksum. A file found in
    /// neither is missing, named in list order. The course's current Media is searched
    /// because the restore is about to replace it; <paramref name="currentCourseFolder"/>
    /// is the course as it is now, read BEFORE the restore swaps it out, null when the
    /// course is not there.
    /// </summary>
    public SharedMediaRestore BeginRestore(SharedMediaList list, string? currentCourseFolder)
    {
        SharedMediaLock? storeLock = SharedMediaLock.Shared(LockPath, creatingFolder: false);
        try
        {
            Dictionary<string, string> sources = new(StringComparer.Ordinal);
            HashSet<string> takenFromTheCourse = new(StringComparer.Ordinal);
            Dictionary<string, string>? current = null;
            bool currentWasRead = false;
            foreach (SharedMediaList.MediaFile file in list.Media)
            {
                if (sources.ContainsKey(file.Sha256))
                {
                    continue;
                }
                string kept = StorePathOf(file.Sha256);
                if (string.Equals(SharedMediaFiles.Checksum(kept), file.Sha256, StringComparison.Ordinal))
                {
                    sources[file.Sha256] = kept;
                    continue;
                }
                if (!currentWasRead)
                {
                    currentWasRead = true;
                    current = ChecksumsOfMedia(currentCourseFolder);
                }
                if (current is not null && current.TryGetValue(file.Sha256, out string? fromTheCourse))
                {
                    sources[file.Sha256] = fromTheCourse;
                    takenFromTheCourse.Add(file.Sha256);
                }
            }
            List<string> missing = [];
            foreach (SharedMediaList.MediaFile file in list.Media)
            {
                if (!sources.ContainsKey(file.Sha256))
                {
                    missing.Add(file.Path);
                }
            }
            return new SharedMediaRestore(list, sources, takenFromTheCourse, missing, storeLock);
        }
        catch
        {
            storeLock?.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Every file of a course's Media folder by checksum, as its path on this disk, for
    /// a restore that cannot find one in the store; null when there is no course, no
    /// Media, or the walk refuses. The first file read with a checksum is the one used.
    /// </summary>
    public static Dictionary<string, string>? ChecksumsOfMedia(string? courseFolder)
    {
        if (courseFolder is null)
        {
            return null;
        }
        SharedMediaWalked? walked;
        try
        {
            walked = SharedMediaWalk.Media(courseFolder, refusingNamesTheListCannotCarry: false);
        }
        catch (SharedMediaProblem)
        {
            return null;
        }
        if (walked is null)
        {
            return null;
        }
        Dictionary<string, string> found = new(StringComparer.Ordinal);
        foreach (SharedMediaWalkedFile file in walked.Files)
        {
            string? checksum = SharedMediaFiles.Checksum(file.SourcePath);
            if (checksum is not null && !found.ContainsKey(checksum))
            {
                found[checksum] = file.SourcePath;
            }
        }
        return found;
    }

    /// <summary>
    /// The paths of a list whose files the store does not hold, each kept file checked
    /// against its checksum: for a check that must not trust a zip's listing alone, such
    /// as replacing a reference course only once its backup holds every file.
    /// </summary>
    public IReadOnlyList<string> PathsNotHeld(SharedMediaList list)
    {
        List<string> notHeld = [];
        Dictionary<string, bool> checkedChecksums = new(StringComparer.Ordinal);
        foreach (SharedMediaList.MediaFile file in list.Media)
        {
            if (!checkedChecksums.TryGetValue(file.Sha256, out bool held))
            {
                held = string.Equals(SharedMediaFiles.Checksum(StorePathOf(file.Sha256)), file.Sha256, StringComparison.Ordinal);
                checkedChecksums[file.Sha256] = held;
            }
            if (!held)
            {
                notHeld.Add(file.Path);
            }
        }
        return notHeld;
    }

    // ---- Functions: helpers --------------------------------------------------------

    /// <summary>Where the store keeps a checksum's bytes, on this disk.</summary>
    private string StorePathOf(string checksum) =>
        Path.Combine(StoreFolder, SharedMediaNames.StoreFileOf(checksum).Replace('/', Path.DirectorySeparatorChar));

    private static SharedMediaList Decoded(byte[] data, string backupFileName)
    {
        try
        {
            return SharedMediaList.Decode(data);
        }
        catch (SharedMediaListException)
        {
            throw SharedMediaProblem.ListUnreadable(backupFileName);
        }
    }

    /// <summary>The folder holding <paramref name="path"/>; the path itself at a drive's root.</summary>
    private static string Above(string path) =>
        Path.GetDirectoryName(path.TrimEnd(Path.DirectorySeparatorChar)) ?? path;
}
