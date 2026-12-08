namespace Plantoir.Core.SharedMedia;

/// <summary>
/// Which files the shared Media store may delete (#912 W1): the rule that
/// loses a teacher's pictures if it is wrong, so it is written here with
/// nothing asked of the disk, the clock or the registry, and run against the
/// contract's cases (<c>contracts/course-management.json</c> →
/// <c>backups.sharedMedia.sweepCases</c>). A copy, case for case, of the mac's
/// <c>SharedMediaSweepRule.swift</c> (785a and 785b-1). Nothing calls it yet:
/// the sweep on disk (W7) gathers <see cref="Inputs"/>, asks
/// <see cref="Decide"/>, and carries the answer out.
/// </summary>
/// <remarks>
/// The rule, in the order it is applied (the mac's comment, in short):
/// 1. Anything unreadable stops the whole sweep.
/// 2. What is still needed: every checksum named by a small backup that is
///    there; a backup's list whose zip is not here, for a day; an Undo list,
///    for 61 days; a pending list, for a day or while its process runs on
///    this computer; a finished backup's pending list, for a day after it
///    finished. A list another computer wrote counts its day from the later
///    of its own moment and this computer's first sight of it; a moment more
///    than a day ahead counts from first sight; a first sight in this
///    computer's future counts as now.
/// 3. Nothing is deleted the first time it is found unneeded: a day later,
///    or fourteen days once a second computer has written to the store.
/// 4. A name that is neither a checksum nor an unfinished copy is never touched.
/// 5. A crash's leftover goes once its own date is more than a day old.
/// </remarks>
public static class SharedMediaSweepRule
{
    // ---- Types ---------------------------------------------------------------------

    /// <summary>One entry of <c>files/</c>, by its path under that folder (<c>ab/ab12…</c>).</summary>
    /// <param name="RelativePath">The entry's path under <c>files/</c>, with <c>/</c>.</param>
    /// <param name="Checksum">The checksum its name spells, or null for anything else.</param>
    /// <param name="IsUnfinishedCopy">An unfinished copy (<c>.incoming-…</c>), left by a write that stopped.</param>
    public sealed record StoreEntry(string RelativePath, string? Checksum, bool IsUnfinishedCopy);

    /// <summary>A small backup zip that is in <c>_backups/&lt;CODE&gt;/</c>, with the checksums its list names, or null when its list could not be read.</summary>
    /// <param name="Name">The zip's name.</param>
    /// <param name="Checksums">The checksums its list names; null when the list could not be read.</param>
    /// <param name="Host">The computer its list says wrote it.</param>
    public sealed record BackupSeen(string Name, IReadOnlySet<string>? Checksums, string? Host = null);

    /// <summary>A copy in <c>lists/</c> of a backup's list whose zip is not in the working folder.</summary>
    public sealed record ListWithoutItsZip(string FileName, DateTimeOffset WrittenAt, IReadOnlySet<string> Checksums, string? Host = null);

    /// <summary>A pending or Undo list, and for a pending one whether the process that wrote it is still running on this computer.</summary>
    public sealed record HoldSeen(string FileName, SharedMediaHold Hold, bool WriterIsRunningHere);

    /// <summary>Something a crash left that names nothing, by its path from the working folder's <c>courses</c> folder, with its own modification date.</summary>
    public sealed record Leftover(string Path, DateTimeOffset Modified);

    /// <summary>Everything the sweep gathered, and what this computer already knew.</summary>
    public sealed record Inputs
    {
        // ---- Stored properties -----------------------------------------------------

        public required IReadOnlyList<StoreEntry> StoreEntries { get; init; }
        public required IReadOnlyList<BackupSeen> Backups { get; init; }
        public required IReadOnlyList<ListWithoutItsZip> ListsWithoutTheirZips { get; init; }
        public required IReadOnlyList<HoldSeen> Holds { get; init; }

        /// <summary>Files in <c>lists/</c> or <c>pending/</c> that could not be read at all.</summary>
        public required IReadOnlyList<string> UnreadableListFiles { get; init; }

        /// <summary>This computer's own record of when it first found each entry unneeded, by <see cref="StoreEntry.RelativePath"/>.</summary>
        public required IReadOnlyDictionary<string, DateTimeOffset> UnneededSince { get; init; }

        public required DateTimeOffset Now { get; init; }
        public required string ThisComputer { get; init; }

        /// <summary>This computer's record that another computer has written to the store, kept once found.</summary>
        public bool SharedWithAnotherComputer { get; init; }

        /// <summary>Another computer's sweep record is in the store.</summary>
        public bool AnotherComputersSweepRecordIsThere { get; init; }

        /// <summary>When this computer first saw each list, by file name.</summary>
        public IReadOnlyDictionary<string, DateTimeOffset> ListsFirstSeen { get; init; } =
            new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);

        public IReadOnlyList<Leftover> Leftovers { get; init; } = [];
    }

    /// <summary>Why a sweep kept everything.</summary>
    public enum KeptEverythingReason
    {
        ABackupCouldNotBeRead,
        AListCouldNotBeRead,
        TheStoreIsBusy,
        TheStoreCouldNotBeRead,
    }

    /// <summary>Why a sweep kept everything, and what it names (a backup, a list, the store's words).</summary>
    public sealed record KeptEverything(KeptEverythingReason Reason, string? Detail);

    /// <summary>What the sweep is to do.</summary>
    public sealed record Decision
    {
        // ---- Stored properties -----------------------------------------------------

        /// <summary>Set when nothing at all is deleted or rewritten.</summary>
        public required KeptEverything? KeptEverything { get; init; }

        /// <summary><c>files/</c> entries to delete, by relative path, in ordinal order.</summary>
        public required IReadOnlyList<string> EntriesToDelete { get; init; }

        /// <summary>Lists in <c>lists/</c> and <c>pending/</c> that protect nothing any more, removed AFTER the files.</summary>
        public required IReadOnlyList<string> ListFilesToRemove { get; init; }

        /// <summary>The record to write back for this computer.</summary>
        public required IReadOnlyDictionary<string, DateTimeOffset> UnneededSince { get; init; }

        public bool SharedWithAnotherComputer { get; init; }
        public IReadOnlyDictionary<string, DateTimeOffset> ListsFirstSeen { get; init; } =
            new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);
        public IReadOnlyList<string> LeftoversToRemove { get; init; } = [];
    }

    // ---- Stored properties ---------------------------------------------------------

    public static readonly TimeSpan PendingHonouredFor = TimeSpan.Zero;
    public static readonly TimeSpan UndoHonouredFor = TimeSpan.Zero;
    public static readonly TimeSpan UnneededFor = TimeSpan.Zero;
    public static readonly TimeSpan UnneededForWhenShared = TimeSpan.Zero;
    public static readonly TimeSpan FutureAllowed = TimeSpan.Zero;
    public static readonly TimeSpan LeftoverAge = TimeSpan.Zero;

    // ---- Functions -----------------------------------------------------------------

    /// <summary>Not yet written: the tests-first commit's stub, so the tests compile and fail.</summary>
    public static Decision Decide(Inputs inputs) => throw new NotImplementedException();
}
