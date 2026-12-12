using System.IO.Compression;
using Plantoir.Core.Models;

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

    /// <summary>A small backup that was written: the mac's <c>Written</c>, with the counts W13's trail line needs.</summary>
    public sealed record Written(string ZipPath, SharedMediaList List, int FilesAlreadyKept, int FilesAdded, long BytesAdded);

    // ---- Stored properties ---------------------------------------------------------

    /// <summary>The <c>courses</c> folder the store sits under.</summary>
    public string CoursesFolder { get; }

    /// <summary>The time, replaceable so a test can make a day pass.</summary>
    private readonly Func<DateTimeOffset> _clock;

    /// <summary>Which computer this is, replaceable so a test can be two computers sharing one folder.</summary>
    private readonly string _computer;

    /// <summary>Whether a process that wrote a pending list still runs (the sweep's, W7a; not used by a backup).</summary>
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
        throw new NotImplementedException();
    }

    // ---- Functions -----------------------------------------------------------------

    public Written WriteSmallBackup(string courseFolder, string courseCode, string zipName) =>
        throw new NotImplementedException();
}
