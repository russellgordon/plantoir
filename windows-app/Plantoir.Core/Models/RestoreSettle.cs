namespace Plantoir.Core.Models;

/// <summary>
/// What the next reading of the folder does with one staging folder under
/// <c>courses\.internal\restoring\</c>, and what the teacher is told, from
/// the facts alone (#873, the mac's #909: <c>RestoreSettleRule</c> in
/// <c>RestoreSettle.swift</c>; <c>contracts/course-management.json</c> →
/// <c>backups.restoreWholeCourse.recoveryCases</c> and <c>recoveryWaits</c>).
/// Pure: it reads no disk, no clock and no process. The pass that reads a
/// staging folder into <see cref="Facts"/> and acts on the decision (873-4b,
/// 873-5) calls it; nothing else decides.
/// </summary>
public static class RestoreSettleRule
{
    // MARK: - Types

    /// <summary>What a settle does with one staging folder (the contract's <c>action</c>).</summary>
    public enum Action
    {
        /// <summary>Nothing: its owner is still at work, another settler holds it, or it is too young to judge.</summary>
        Leave,
        /// <summary>Removed: it never held anything but an unpacked backup.</summary>
        Remove,
        /// <summary>The way back over the recorded moves, then removed.</summary>
        PutBack,
        /// <summary>The restore had happened: the steps after the commit, then removed.</summary>
        Finish,
        /// <summary>Moved where a teacher can open it, never deleted.</summary>
        Keep,
    }

    /// <summary>
    /// What the teacher is told, as a wording key (the contract's <c>says</c>).
    /// The last two are said by a settle that FINISHES a restore and keeps
    /// files doing it; they come from what the settle did, never from
    /// <see cref="Decide"/>.
    /// </summary>
    public enum Saying
    {
        DidNotFinish,
        StoppedPartWay,
        SetAsideFilesKept,
        KeptWhatWasInTheFolder,
        KeptWhatTheArchiveMayNotHold,
    }

    /// <summary>Everything the rule asks, named as the contract's <c>facts</c> keys.</summary>
    public sealed record Facts
    {
        // MARK: - Stored properties

        /// <summary>Whether the folder holds a record (<c>restore.json</c>, or one a settler claimed).</summary>
        public bool HasRecord { get; init; }

        /// <summary>The record's phase (<see cref="RestoreRecord.Unpacking"/> and the rest), or null when there is none.</summary>
        public string? Phase { get; init; }

        /// <summary>Whether the record's owner is still running (judged only for this computer's records).</summary>
        public bool OwnerIsAlive { get; init; }

        /// <summary>Whether another settler's claim is held by a live process.</summary>
        public bool ClaimedByALiveSettler { get; init; }

        /// <summary>Whether the record was written on this computer.</summary>
        public bool WrittenHere { get; init; }

        /// <summary>Seconds since the record was written, or since the folder was last changed when there is no record.</summary>
        public double AgeSeconds { get; init; }

        /// <summary>For a folder with no record: whether it holds nothing but an unpacked backup and a record's temporary file.</summary>
        public bool HoldsOnlyAnUnpack { get; init; }

        /// <summary>For <c>swapping</c>: whether an original is at neither end of its move.</summary>
        public bool AnOriginalIsAtNeitherEnd { get; init; }
    }

    // MARK: - Stored properties

    /// <summary>
    /// A folder with no record is judged only once it is a day old, so a
    /// staging folder a section restore (which writes no record) is
    /// unpacking into right now is never taken.
    /// </summary>
    public const double UnrecordedWaitSeconds = 86_400;

    /// <summary>
    /// Another computer's record is left for fourteen days and is then KEPT,
    /// never moved by: a sync client delivers renames out of order, so a way
    /// back computed from what has arrived is a guess.
    /// </summary>
    public const double AnotherComputersWaitSeconds = 14 * 86_400;

    // MARK: - Functions

    /// <summary>
    /// The decision, in order: a live settler's claim; no record (a folder
    /// that holds more than an unpack may hold the only copy of a section);
    /// another computer's record; a live owner; then the phase.
    /// </summary>
    public static (Action Action, Saying? Says) Decide(Facts facts)
    {
        if (facts.ClaimedByALiveSettler)
            return (Action.Leave, null);

        if (!facts.HasRecord)
        {
            if (facts.AgeSeconds < UnrecordedWaitSeconds)
                return (Action.Leave, null);
            if (facts.HoldsOnlyAnUnpack)
                return (Action.Remove, null);
            return (Action.Keep, Saying.SetAsideFilesKept);
        }

        if (!facts.WrittenHere)
        {
            if (facts.AgeSeconds < AnotherComputersWaitSeconds)
                return (Action.Leave, null);
            if (facts.Phase == RestoreRecord.Swapping)
                return (Action.Keep, Saying.StoppedPartWay);
            return (Action.Keep, null);
        }

        if (facts.OwnerIsAlive)
            return (Action.Leave, null);

        switch (facts.Phase)
        {
            case RestoreRecord.Unpacking:
                return (Action.Remove, null);
            case RestoreRecord.Swapping:
                if (facts.AnOriginalIsAtNeitherEnd)
                    return (Action.Keep, Saying.StoppedPartWay);
                return (Action.PutBack, Saying.DidNotFinish);
            case RestoreRecord.Done:
                return (Action.Finish, null);
            case RestoreRecord.Stopped:
                // Already said when it stopped; only its files are moved.
                return (Action.Keep, null);
            default:
                // No phase (or one this build does not know): kept, never removed.
                return (Action.Keep, Saying.SetAsideFilesKept);
        }
    }
}

/// <summary>
/// The pass at the next reading of a working folder (#873-4b, the mac's
/// <c>RestoreSettle.settle</c>): each staging folder under
/// <c>courses\.internal\restoring\</c> is read into its facts, judged by
/// <see cref="RestoreSettleRule.Decide"/> and acted on, before the courses are
/// listed. Never run by the outside assistant's server.
/// </summary>
public static class RestoreSettle
{
    // MARK: - Types

    /// <summary>What one staging folder's settle did (the mac's <c>Settled</c>).</summary>
    public sealed record Settled(
        string? Course,
        string? From,
        RestoreSettleRule.Action Action,
        RestoreSettleRule.Saying? Says,
        string? KeptAt,
        bool HoldsSomethingToOpen,
        string? NewcomersKeptAt,
        bool SettingsAreBack);

    // MARK: - Functions

    public static RestoreSettleRule.Facts FactsOf(string staging, RestoreRecord? record, string courses, DateTime nowUtc) =>
        throw new NotImplementedException();

    public static List<Settled> Settle(string courses) => Settle(courses, DateTime.UtcNow);

    internal static List<Settled> Settle(string courses, DateTime nowUtc) => throw new NotImplementedException();

    public static string? Sentence(Settled settled) => throw new NotImplementedException();

    public static List<string> Sentences(IReadOnlyList<Settled> settled) => throw new NotImplementedException();
}
