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

    /// <summary>How long a pending list, a finished backup's pending list, and a backup's list whose zip is not here, are honoured: a day (<c>honoured.pendingListHours</c>, <c>listWithoutItsZipHours</c>).</summary>
    public static readonly TimeSpan PendingHonouredFor = TimeSpan.FromHours(24);

    /// <summary>How long a step on the Undo list keeps its pictures: 61 days (<c>honoured.undoListDays</c>).</summary>
    public static readonly TimeSpan UndoHonouredFor = TimeSpan.FromDays(61);

    /// <summary>How long a file must have been found unneeded before it is deleted, when only this computer writes to the store (<c>honoured.unneededBeforeDeletedHours</c>).</summary>
    public static readonly TimeSpan UnneededFor = TimeSpan.FromHours(24);

    /// <summary>The same once another computer has written to the store: fourteen days (<c>honoured.unneededBeforeDeletedWhenSharedDays</c>).</summary>
    public static readonly TimeSpan UnneededForWhenShared = TimeSpan.FromDays(14);

    /// <summary>How far ahead of this computer's clock a written moment may be before it is counted from first sight (<c>honoured.futureAllowedHours</c>).</summary>
    public static readonly TimeSpan FutureAllowed = TimeSpan.FromHours(24);

    /// <summary>How old a crash's leftover must be, by its own date, before it goes (<c>honoured.leftoverHours</c>).</summary>
    public static readonly TimeSpan LeftoverAge = TimeSpan.FromHours(24);

    // ---- Functions -----------------------------------------------------------------

    /// <summary>Decides the sweep. Pure: reads nothing but <paramref name="inputs"/>.</summary>
    public static Decision Decide(Inputs inputs)
    {
        foreach (var backup in inputs.Backups)
        {
            if (backup.Checksums is null)
            {
                return KeepingEverything(new KeptEverything(KeptEverythingReason.ABackupCouldNotBeRead, backup.Name), inputs);
            }
        }
        if (inputs.UnreadableListFiles.Count > 0)
        {
            return KeepingEverything(new KeptEverything(KeptEverythingReason.AListCouldNotBeRead, inputs.UnreadableListFiles[0]), inputs);
        }

        bool shared = inputs.SharedWithAnotherComputer || inputs.AnotherComputersSweepRecordIsThere;
        var firstSeen = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);
        var needed = new HashSet<string>(StringComparer.Ordinal);
        var listFilesToRemove = new List<string>();

        foreach (var backup in inputs.Backups)
        {
            if (backup.Checksums is not null)
            {
                needed.UnionWith(backup.Checksums);
            }
            if (backup.Host is not null && backup.Host != inputs.ThisComputer)
            {
                shared = true;
            }
        }
        foreach (var list in inputs.ListsWithoutTheirZips)
        {
            if (list.Host is not null && list.Host != inputs.ThisComputer)
            {
                shared = true;
            }
            DateTimeOffset written = HonouredFrom(list.WrittenAt, list.Host, list.FileName, inputs, firstSeen);
            if (IsYounger(PendingHonouredFor, written, inputs.Now))
            {
                needed.UnionWith(list.Checksums);
            }
            else
            {
                listFilesToRemove.Add(list.FileName);
            }
        }
        foreach (var seen in inputs.Holds)
        {
            if (seen.Hold.Host != inputs.ThisComputer)
            {
                shared = true;
            }
            if (HoldIsHonoured(seen, inputs, firstSeen))
            {
                needed.UnionWith(seen.Hold.Checksums);
            }
            else
            {
                listFilesToRemove.Add(seen.FileName);
            }
        }

        TimeSpan wait = shared ? UnneededForWhenShared : UnneededFor;
        var entriesToDelete = new List<string>();
        var unneededSince = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);
        foreach (var entry in inputs.StoreEntries)
        {
            if (entry.Checksum is not null && needed.Contains(entry.Checksum))
            {
                continue;
            }
            if (entry.Checksum is null && !entry.IsUnfinishedCopy)
            {
                continue;
            }
            if (!inputs.UnneededSince.TryGetValue(entry.RelativePath, out DateTimeOffset firstFound))
            {
                unneededSince[entry.RelativePath] = inputs.Now;
                continue;
            }
            // A moment in this computer's future is a clock that was wrong
            // when it was written: start again from now, which only ever
            // keeps a file longer.
            if (firstFound > inputs.Now)
            {
                unneededSince[entry.RelativePath] = inputs.Now;
                continue;
            }
            if (inputs.Now - firstFound >= wait)
            {
                entriesToDelete.Add(entry.RelativePath);
            }
            else
            {
                unneededSince[entry.RelativePath] = firstFound;
            }
        }

        var leftoversToRemove = new List<string>();
        foreach (var leftover in inputs.Leftovers)
        {
            if (inputs.Now - leftover.Modified > LeftoverAge)
            {
                leftoversToRemove.Add(leftover.Path);
            }
        }

        entriesToDelete.Sort(StringComparer.Ordinal);
        listFilesToRemove.Sort(StringComparer.Ordinal);
        leftoversToRemove.Sort(StringComparer.Ordinal);
        return new Decision
        {
            KeptEverything = null,
            EntriesToDelete = entriesToDelete,
            ListFilesToRemove = listFilesToRemove,
            UnneededSince = unneededSince,
            SharedWithAnotherComputer = shared,
            ListsFirstSeen = firstSeen,
            LeftoversToRemove = leftoversToRemove,
        };
    }

    /// <summary>
    /// The moment a list's age is counted from: its own written moment, or,
    /// when that is more than a day ahead of this computer's clock, the moment
    /// this computer first saw it (recorded in <paramref name="firstSeen"/>), a
    /// first sight in this computer's future counting as now (<see cref="FirstSight"/>).
    /// </summary>
    internal static DateTimeOffset Moment(DateTimeOffset written, string fileName, Inputs inputs, Dictionary<string, DateTimeOffset> firstSeen)
    {
        if (written - inputs.Now <= FutureAllowed)
        {
            return written;
        }
        DateTimeOffset seen = FirstSight(fileName, inputs);
        firstSeen[fileName] = seen;
        return seen;
    }

    /// <summary>
    /// When this computer first saw a list, as its sweep record says, or now
    /// for a list not seen before. A recorded first sight in this computer's
    /// future is a clock that was wrong when it was written: it is replaced
    /// by now (the mac's 785b-1, #785 F1). The one place a first sight is
    /// read for a moment.
    /// </summary>
    private static DateTimeOffset FirstSight(string fileName, Inputs inputs)
    {
        if (!inputs.ListsFirstSeen.TryGetValue(fileName, out DateTimeOffset recorded))
        {
            return inputs.Now;
        }
        if (recorded > inputs.Now)
        {
            return inputs.Now;
        }
        return recorded;
    }

    /// <summary>
    /// A pending list being written is honoured for a day from its moment
    /// (<see cref="HonouredFrom"/>), and after that while the process that
    /// wrote it still runs on this computer. A FINISHED backup's pending list
    /// is honoured for a day after it finished, whatever runs. An Undo list is
    /// honoured for 61 days, whoever wrote it.
    /// </summary>
    internal static bool HoldIsHonoured(HoldSeen seen, Inputs inputs, Dictionary<string, DateTimeOffset> firstSeen)
    {
        switch (seen.Hold.Kind)
        {
            case SharedMediaHoldKind.Undo:
            {
                DateTimeOffset written = Moment(seen.Hold.WrittenAt, seen.FileName, inputs, firstSeen);
                return IsYounger(UndoHonouredFor, written, inputs.Now);
            }
            default:
            {
                if (seen.Hold.FinishedAt is DateTimeOffset finished)
                {
                    DateTimeOffset finishedMoment = HonouredFrom(finished, seen.Hold.Host, seen.FileName, inputs, firstSeen);
                    return IsYounger(PendingHonouredFor, finishedMoment, inputs.Now);
                }
                DateTimeOffset written = HonouredFrom(seen.Hold.WrittenAt, seen.Hold.Host, seen.FileName, inputs, firstSeen);
                if (IsYounger(PendingHonouredFor, written, inputs.Now))
                {
                    return true;
                }
                return seen.Hold.Host == inputs.ThisComputer && seen.WriterIsRunningHere;
            }
        }
    }

    /// <summary>
    /// The moment a pending list, or a backup's list whose zip is not here, is
    /// honoured from. For a list ANOTHER computer wrote (or one that does not
    /// say), the LATER of its own moment and when this computer first saw it,
    /// recorded in <paramref name="firstSeen"/>; a list this computer wrote
    /// keeps its own moment (<see cref="Moment"/>). A moment more than a day
    /// ahead counts from first sight.
    /// </summary>
    internal static DateTimeOffset HonouredFrom(DateTimeOffset written, string? host, string fileName, Inputs inputs, Dictionary<string, DateTimeOffset> firstSeen)
    {
        if (host == inputs.ThisComputer)
        {
            return Moment(written, fileName, inputs, firstSeen);
        }
        DateTimeOffset seen = FirstSight(fileName, inputs);
        firstSeen[fileName] = seen;
        if (written - inputs.Now > FutureAllowed)
        {
            return seen;
        }
        if (written > seen)
        {
            return written;
        }
        return seen;
    }

    /// <summary>True when less than <paramref name="limit"/> has passed since <paramref name="writtenAt"/>, and for a moment in the future.</summary>
    internal static bool IsYounger(TimeSpan limit, DateTimeOffset writtenAt, DateTimeOffset now)
    {
        return now - writtenAt < limit;
    }

    /// <summary>Nothing deleted, nothing removed, and this computer's record left as it was, so a sweep that could not see everything changes nothing.</summary>
    internal static Decision KeepingEverything(KeptEverything why, Inputs inputs)
    {
        return new Decision
        {
            KeptEverything = why,
            EntriesToDelete = [],
            ListFilesToRemove = [],
            UnneededSince = inputs.UnneededSince,
            SharedWithAnotherComputer = inputs.SharedWithAnotherComputer,
            ListsFirstSeen = inputs.ListsFirstSeen,
            LeftoversToRemove = [],
        };
    }
}
