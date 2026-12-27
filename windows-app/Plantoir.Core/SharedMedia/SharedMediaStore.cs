using System.IO.Compression;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.SharedMedia;

/// <summary>
/// The shared Media store on Windows (#912): the mac's <c>SharedMediaStore</c>. This
/// part (W5) writes a small backup; restoring (W6) and the sweep (W7a, W7b) add their
/// own partial files.
/// <para>There is no <c>ArchiveRules</c> here, unlike the mac: Windows' walk of Media
/// (<see cref="SharedMediaWalk"/>) and its zip (<see cref="CourseArchiver.ZipFolder(string, string)"/>)
/// already share the one predicate <see cref="CourseArchiver.IsLeftOutOfArchives"/>
/// (W4), so there is nothing to hand from one to the other.</para>
/// </summary>
public sealed partial class SharedMediaStore
{
    // ---- Types ---------------------------------------------------------------------

    /// <summary>Where a backup can be stopped by a test: the mac's <c>WritePoint</c>, same names and order.</summary>
    public enum WritePoint
    {
        /// <summary>The pending list is written; nothing is in the store yet.</summary>
        PendingWritten,

        /// <summary>Every Media file the list names is in the store.</summary>
        MediaStored,

        /// <summary>The zip is whole under its temporary name and has been read back.</summary>
        ZipWritten,

        /// <summary>The copy of the list is in <c>lists\</c>; the zip is not yet under its name.</summary>
        ListCopied,

        /// <summary>The zip is under its final name; the pending list is not yet marked finished.</summary>
        ZipPublished,
    }

    /// <summary>Where a test can step into a backup: the mac's <c>Hooks</c>. <see cref="Real"/> everywhere else.</summary>
    public sealed class Hooks
    {
        // ---- Stored properties -----------------------------------------------------

        /// <summary>Called at each <see cref="WritePoint"/>; a test throws to stop there.</summary>
        public Action<WritePoint> Reached { get; init; } = (WritePoint point) => { };

        /// <summary>Called with a copy just made into the store, BEFORE it is checked and moved into place.</summary>
        public Action<string> CopiedIntoTheStore { get; init; } = (string temporary) => { };

        /// <summary>
        /// Called with the finished temporary zip just before it is read back: Windows' own
        /// seam, since no NTFS name makes a list the decoder refuses (W4), so a test damages
        /// the list entry here instead.
        /// </summary>
        internal Action<string> ZipBeforeItIsReadBack { get; init; } = (string temporaryZip) => { };

        /// <summary>False makes a thrown hook behave like a crash: nothing written so far is removed.</summary>
        public bool TidiesUpAfterAFailure { get; init; } = true;

        // ---- Computed properties ---------------------------------------------------

        /// <summary>The hooks of every real backup: they do nothing, and a failure is tidied up.</summary>
        public static Hooks Real => new Hooks();
    }

    /// <summary>A small backup that was written: the mac's <c>Written</c>, with the counts its trail line carries (never <c>BytesAdded</c>).</summary>
    public sealed record Written(string ZipPath, SharedMediaList List, int FilesAlreadyKept, int FilesAdded, long BytesAdded);

    // ---- Stored properties ---------------------------------------------------------

    /// <summary>The <c>courses</c> folder the store sits under.</summary>
    public string CoursesFolder { get; }

    /// <summary>The time, replaceable so a test can make a day pass.</summary>
    private readonly Func<DateTimeOffset> _clock;

    /// <summary>Which computer this is, replaceable so a test can be two computers sharing one folder.</summary>
    private readonly string _computer;

    /// <summary>Whether a process that wrote a pending list still runs (the sweep's, W7a; not used by a backup): <c>UndoSwap.ProcessIsRunning</c> unless a test gives its own.</summary>
    private readonly Func<int, bool> _processIsRunning;

    private readonly Hooks _hooks;

    /// <summary>The most files and folders a backup's walk of Media takes: the contract's, lowered only by a test.</summary>
    internal int MostMediaEntries { get; set; } = SharedMediaWalk.MostMediaEntries;

    // ---- Computed properties -------------------------------------------------------

    /// <summary><c>courses\_backups</c>.</summary>
    public string BackupsFolder => Path.Combine(CoursesFolder, SharedMediaNames.BackupsFolder);

    /// <summary><c>courses\_backups\.shared-media</c>.</summary>
    public string StoreFolder => Path.Combine(BackupsFolder, SharedMediaNames.StoreFolder);

    /// <summary>The kept files, by checksum.</summary>
    public string FilesFolder => Path.Combine(StoreFolder, SharedMediaNames.FilesFolder);

    /// <summary>The list copies.</summary>
    public string ListsFolder => Path.Combine(StoreFolder, SharedMediaNames.ListsFolder);

    /// <summary>The pending lists of backups being written, and finished ones kept for a day.</summary>
    public string PendingFolder => Path.Combine(StoreFolder, SharedMediaNames.PendingFolder);

    /// <summary>The store's lock file.</summary>
    public string LockPath => Path.Combine(StoreFolder, SharedMediaNames.Lock);

    // ---- Initializer ---------------------------------------------------------------

    public SharedMediaStore(string coursesFolder, Func<DateTimeOffset>? clock = null, string? computer = null,
                            Func<int, bool>? processIsRunning = null, Hooks? hooks = null)
    {
        CoursesFolder = coursesFolder;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        _computer = computer ?? ThisComputer.Id;
        _processIsRunning = processIsRunning ?? Plantoir.Core.Undo.UndoSwap.ProcessIsRunning;
        _hooks = hooks ?? Hooks.Real;
    }

    // ---- Functions: writing a small backup -----------------------------------------

    /// <summary>
    /// Saves a small backup of the course at <paramref name="courseFolder"/> as
    /// <c>courses\_backups\&lt;courseCode&gt;\&lt;zipName&gt;</c>: the course as a whole zip
    /// would hold it, minus its top-level <c>Media</c> folder, plus the list of what that
    /// folder held; each Media file kept once in the store. The order is the safety, as
    /// <c>course-management.json</c> → <c>backups.sharedMedia.writeRule</c> and the mac's
    /// <c>writeSmallBackup</c> set it:
    /// <list type="number">
    /// <item>(0) the walk, whose every refusal comes before anything is written;</item>
    /// <item>(1) the shared lock, held to the end;</item>
    /// <item>(2) every Media file read and its checksum taken, every time;</item>
    /// <item>(3) the pending list, naming every checksum, before anything is copied;</item>
    /// <item>(4) each checksum kept: copied under a temporary name, checked, then moved
    /// to its name; a kept file is checked too, and a damaged one replaced;</item>
    /// <item>(5) the pages zipped under a temporary name with the list at the root, and
    /// the zip read back;</item>
    /// <item>(6) the list copied to <c>lists\</c>, then the zip moved to its name,
    /// refusing a name that is there;</item>
    /// <item>(7) the pending list marked finished and kept.</item>
    /// </list>
    /// Every refusal is a <see cref="SharedMediaProblem"/>; any other failure is
    /// <c>CouldNotSave</c> carrying the system's or a program's words. The trail is
    /// written here, where the mac's <c>writeSmallBackup</c> writes it, so no route to
    /// a small backup can leave it out (#912 W13a): <c>backup kept its Media files
    /// once</c> after step 7, with counts only; <c>backup could not be saved</c> with
    /// the real zip name and those words when <c>CouldNotSave</c> or any system error
    /// ends it; no line for any other refusal, whose sentence already says why.
    /// </summary>
    public Written WriteSmallBackup(string courseFolder, string courseCode, string zipName)
    {
        try
        {
            return WriteSmallBackupSteps(courseFolder, courseCode, zipName);
        }
        catch (SharedMediaProblem problem) when (problem.Case == SharedMediaProblemCase.CouldNotSave)
        {
            NoteCouldNotBeSaved(courseCode, zipName, problem.ProgramWords ?? "");
            throw;
        }
        catch (SharedMediaProblem)
        {
            throw;
        }
        catch (Exception error)
        {
            NoteCouldNotBeSaved(courseCode, zipName, error.Message);
            throw SharedMediaProblem.CouldNotSave(error.Message, error);
        }
    }

    /// <summary>The error kept as the cause when the disk was full, which a replace that stopped for it has its own message for (#595); null for any other, whose words alone are carried, as before.</summary>
    private static Exception? OnlyAFullDisk(Exception error) => Models.ReferenceImport.TheDiskIsFull(error) ? error : null;

    /// <summary><c>backup could not be saved</c>: the course in front, the real zip name, the system's or a program's words.</summary>
    private static void NoteCouldNotBeSaved(string courseCode, string zipName, string words)
    {
        ActivityTrail.Note(ActivityTrail.Event.BackupCouldNotBeSaved,
            ActivityTrail.BackupCouldNotBeSavedLine(zipName, RestoreSwap.WordsForTheTrail(words)), courseCode, 0);
    }

    /// <summary><see cref="WriteSmallBackup"/>'s steps, which may throw the system's own errors.</summary>
    private Written WriteSmallBackupSteps(string courseFolder, string courseCode, string zipName)
    {
        if (!SharedMediaNames.IsSmallBackupName(zipName))
        {
            throw SharedMediaProblem.NotASmallBackupName(zipName);
        }
        string courseBackupsFolder = CourseArchiver.BackupsDirectory(CoursesFolder, courseCode);
        string finalZipPath = Path.Combine(courseBackupsFolder, zipName);
        if (File.Exists(finalZipPath))
        {
            throw SharedMediaProblem.NameAlreadyTaken(zipName);
        }

        // 0.
        CourseArchiver.SeeThatItIsThere(courseFolder);
        SharedMediaWalked? walked = SharedMediaWalk.Media(courseFolder, refusingNamesTheListCannotCarry: true,
                                                          MostMediaEntries);
        CreateStoreFolders();
        Directory.CreateDirectory(courseBackupsFolder);

        // 1.
        using SharedMediaLock storeLock = SharedMediaLock.Shared(LockPath);

        // 2.
        List<SharedMediaList.MediaFile> listedFiles = [];
        Dictionary<string, string> sourceForChecksum = new(StringComparer.Ordinal);
        List<SharedMediaList.MediaFolder> folders = [];
        if (walked is not null)
        {
            folders.AddRange(walked.Folders);
            foreach (SharedMediaWalkedFile file in walked.Files)
            {
                string? checksum = SharedMediaFiles.ChecksumWaitingForAHold(file.SourcePath);
                if (checksum is null)
                {
                    // Named by its path inside Media ("unit 2/graph.png"), as ruled (#912 eve-2b).
                    throw SharedMediaProblem.MediaUnreadable(RestoreWholeCourseWording.PathInsideMedia(file.Path));
                }
                listedFiles.Add(new SharedMediaList.MediaFile(file.Path, checksum, file.Size, file.Modified));
                if (!sourceForChecksum.ContainsKey(checksum))
                {
                    sourceForChecksum[checksum] = file.SourcePath;
                }
            }
        }
        SharedMediaList list = new SharedMediaList
        {
            Course = courseCode,
            BackupName = zipName,
            WrittenAt = _clock(),
            Host = _computer,
            Media = listedFiles,
            Folders = folders,
        };

        // 3.
        string pendingId = Guid.NewGuid().ToString("D").ToUpperInvariant();
        string pendingPath = Path.Combine(StoreFolder, SharedMediaNames.PendingListOf(pendingId).Replace('/', Path.DirectorySeparatorChar));
        SharedMediaHold pending = new SharedMediaHold
        {
            Kind = SharedMediaHoldKind.Pending,
            Id = pendingId,
            WrittenAt = list.WrittenAt,
            Host = _computer,
            Pid = Environment.ProcessId,
            Checksums = list.Checksums,
        };
        WriteWhole(pending.Encode(), pendingPath);
        ForgetWhenFoundUnneeded(list.Checksums);
        string listCopyPath = Path.Combine(StoreFolder, SharedMediaNames.BackupListOf(zipName).Replace('/', Path.DirectorySeparatorChar));
        bool zipIsPublished = false;
        bool listIsCopied = false;
        string? temporaryZipPath = null;
        try
        {
            _hooks.Reached(WritePoint.PendingWritten);

            // 4.
            int alreadyKept = 0;
            int added = 0;
            long bytesAdded = 0;
            List<string> checksumsInOrder = [];
            foreach (string checksum in sourceForChecksum.Keys)
            {
                checksumsInOrder.Add(checksum);
            }
            checksumsInOrder.Sort(StringComparer.Ordinal);
            foreach (string checksum in checksumsInOrder)
            {
                long? bytes = Keep(sourceForChecksum[checksum], checksum, PathOf(checksum, listedFiles));
                if (bytes is long addedBytes)
                {
                    added += 1;
                    bytesAdded += addedBytes;
                }
                else
                {
                    alreadyKept += 1;
                }
            }
            _hooks.Reached(WritePoint.MediaStored);

            // 5.
            string temporary = Path.Combine(courseBackupsFolder, ".writing-" + Guid.NewGuid().ToString("D") + ".zip");
            temporaryZipPath = temporary;
            byte[] listBytes = list.Encode();
            ZipPages(courseFolder, temporary, leavingOutMedia: walked is not null, listBytes);

            // 6.
            WriteWhole(listBytes, listCopyPath);
            listIsCopied = true;
            _hooks.Reached(WritePoint.ListCopied);
            SharedMediaFiles.MoveRefusingAnExistingName(temporary, finalZipPath);
            zipIsPublished = true;
            temporaryZipPath = null;
            _hooks.Reached(WritePoint.ZipPublished);

            // 7.
            SharedMediaHold finished = pending with { FinishedAt = _clock() };
            try
            {
                WriteWhole(finished.Encode(), pendingPath);
            }
            catch (SharedMediaProblem) { }   // the backup is made; the mac's try? here

            ActivityTrail.Note(ActivityTrail.Event.BackupKeptItsMediaOnce,
                ActivityTrail.BackupKeptItsMediaOnceLine(zipName, alreadyKept, added), courseCode, 0);
            return new Written(finalZipPath, list, alreadyKept, added, bytesAdded);
        }
        catch
        {
            if (_hooks.TidiesUpAfterAFailure)
            {
                if (temporaryZipPath is not null)
                {
                    SharedMediaFiles.Remove(temporaryZipPath);
                }
                if (!zipIsPublished)
                {
                    // The copy would stand for another zip of the same name that got there first.
                    if (listIsCopied)
                    {
                        SharedMediaFiles.Remove(listCopyPath);
                    }
                    SharedMediaFiles.Remove(pendingPath);
                }
            }
            throw;
        }
    }

    /// <summary>The first Media path a checksum was read from, for the words of a problem.</summary>
    private static string PathOf(string checksum, List<SharedMediaList.MediaFile> files)
    {
        foreach (SharedMediaList.MediaFile file in files)
        {
            if (string.Equals(file.Sha256, checksum, StringComparison.Ordinal))
            {
                return file.Path;
            }
        }
        return checksum;
    }

    /// <summary>
    /// Makes sure the store holds <paramref name="checksum"/>: the mac's <c>keep</c>. A kept
    /// file that matches is trusted (null); one that is missing or does not match is
    /// copied in through <see cref="SharedMediaFiles.KeepCopy"/>, replacing a damaged one.
    /// Returns the bytes added.
    /// </summary>
    private long? Keep(string sourcePath, string checksum, string pathForWords)
    {
        string destination = Path.Combine(StoreFolder, SharedMediaNames.StoreFileOf(checksum).Replace('/', Path.DirectorySeparatorChar));
        if (File.Exists(destination)
            && string.Equals(SharedMediaFiles.Checksum(destination), checksum, StringComparison.Ordinal))
        {
            return null;
        }
        string group = Path.GetDirectoryName(destination)!;
        MakeTheStoreFolder(StoreFolder);
        Directory.CreateDirectory(group);
        bool matched;
        try
        {
            matched = SharedMediaFiles.KeepCopy(sourcePath, group, checksum, checksum, _hooks.CopiedIntoTheStore,
                                                _hooks.TidiesUpAfterAFailure);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A picture that still reads was not the fault: the write into the store was.
            if (SharedMediaFiles.Checksum(sourcePath) is null)
            {
                throw SharedMediaProblem.MediaUnreadable(RestoreWholeCourseWording.PathInsideMedia(pathForWords));
            }
            throw SharedMediaProblem.CouldNotSave(error.Message, OnlyAFullDisk(error));
        }
        if (!matched)
        {
            // Either the copy is damaged or the picture changed after it was read: read it again to say which.
            if (!string.Equals(SharedMediaFiles.Checksum(sourcePath), checksum, StringComparison.Ordinal))
            {
                throw SharedMediaProblem.MediaChangedWhileBeingSaved(RestoreWholeCourseWording.PathInsideMedia(pathForWords));
            }
            throw SharedMediaProblem.StoreCopyDidNotMatch(RestoreWholeCourseWording.PathInsideMedia(pathForWords));
        }
        return new FileInfo(destination).Length;
    }

    /// <summary>
    /// Zips the course by the whole zip's own code, without its top-level <c>Media</c>
    /// when the walk found it, with the list at the zip's root; then reads the zip back:
    /// every entry to its end, and the list compared byte for byte with what was written
    /// and decoded as a restore will decode it. The mac's <c>zipPages</c>.
    /// </summary>
    private void ZipPages(string courseFolder, string temporaryZipPath, bool leavingOutMedia, byte[] list)
    {
        CourseArchiver.ZipFolder(courseFolder, temporaryZipPath, leavingOutMedia, list);
        _hooks.ZipBeforeItIsReadBack(temporaryZipPath);
        byte[]? readBack = null;
        using (ZipArchive archive = ZipFile.OpenRead(temporaryZipPath))
        {
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                using Stream stream = entry.Open();
                using MemoryStream bytes = new MemoryStream();
                stream.CopyTo(bytes);
                if (string.Equals(entry.FullName, SharedMediaNames.Marker, StringComparison.Ordinal))
                {
                    readBack = bytes.ToArray();
                }
            }
        }
        if (readBack is null || !readBack.AsSpan().SequenceEqual(list))
        {
            throw SharedMediaProblem.BackupDidNotReadBack();
        }
        try
        {
            SharedMediaList.Decode(readBack);
        }
        catch (SharedMediaListException)
        {
            throw SharedMediaProblem.BackupDidNotReadBack();
        }
        _hooks.Reached(WritePoint.ZipWritten);
    }

    // ---- Functions: the disk -------------------------------------------------------

    /// <summary>
    /// Makes <c>courses\_backups\.shared-media</c> when it is not there, marked Hidden at once;
    /// one that already exists (one OneDrive brought in from a Mac, say) keeps the attributes it
    /// has. Best effort: a mark that will not take leaves the folder visible and the write goes on.
    /// Only the store folder is marked; a hidden parent already hides what is inside it.
    /// </summary>
    internal static void MakeTheStoreFolder(string storeFolder)
    {
        // The Mac hides this folder by its leading dot; Russell ruled on 2026-12-12 that Windows marks it Hidden when it makes it.
        if (Directory.Exists(storeFolder)) return;
        Directory.CreateDirectory(storeFolder);
        try
        {
            File.SetAttributes(storeFolder, File.GetAttributes(storeFolder) | FileAttributes.Hidden);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private void CreateStoreFolders()
    {
        MakeTheStoreFolder(StoreFolder);
        Directory.CreateDirectory(FilesFolder);
        Directory.CreateDirectory(ListsFolder);
        Directory.CreateDirectory(PendingFolder);
    }

    /// <summary>
    /// Writes bytes whole or not at all: to <c>.writing-&lt;uuid&gt;</c> beside the
    /// destination, flushed, then moved over the destination (the one place a rename
    /// overwrites: a list copy or a pending list rewritten). A failure is
    /// <c>CouldNotSave</c>, with the temporary file removed.
    /// </summary>
    internal static void WriteWhole(byte[] bytes, string destination)
    {
        string temporary = Path.Combine(Path.GetDirectoryName(destination)!, ".writing-" + Guid.NewGuid().ToString("D"));
        try
        {
            using (FileStream stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(flushToDisk: true);
            }
            SharedMediaFiles.MoveReplacingAnExistingName(temporary, destination);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            SharedMediaFiles.Remove(temporary);
            throw SharedMediaProblem.CouldNotSave(error.Message, OnlyAFullDisk(error));
        }
    }
}
