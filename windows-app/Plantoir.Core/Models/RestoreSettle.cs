using Plantoir.Core.Assist;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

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
        bool SettingsAreBack)
    {
        /// <summary>The backup's file name the record names; null for no record (873-7c).</summary>
        public string? Backup { get; init; }

        /// <summary>What was found, in plain words (<see cref="ActivityTrail.FoundPhrase"/>), never the phase word (873-7c).</summary>
        public string? Found { get; init; }

        /// <summary>
        /// The course a folder with no record was found to be unpacking, the one
        /// whose backups its kept folder is filed under; null when none could be
        /// told, or when a record names the course (the mac's <c>keptUnderCourse</c>,
        /// #873 R2w). Read by the sentence only.
        /// </summary>
        public string? KeptUnderCourse { get; init; }

        /// <summary>The section a one-section restore's record names (#949 S5a); null for a whole restore.</summary>
        public int? Section { get; init; }
    }

    // MARK: - Functions

    /// <summary>
    /// The facts of one staging folder, read from the disk (the mac's
    /// <c>facts(of:)</c>). A live settler's claim is judged by the overload below: false here.
    /// </summary>
    public static RestoreSettleRule.Facts FactsOf(string staging, RestoreRecord? record, string courses, DateTime nowUtc) =>
        FactsOf(staging, record, courses, nowUtc, claimedByALiveSettler: false);

    /// <summary>The facts, with whether another settler's claim on the folder is held by a live process.</summary>
    public static RestoreSettleRule.Facts FactsOf(string staging, RestoreRecord? record, string courses, DateTime nowUtc, bool claimedByALiveSettler)
    {
        if (record is null)
        {
            return new RestoreSettleRule.Facts
            {
                ClaimedByALiveSettler = claimedByALiveSettler,
                HasRecord = false,
                WrittenHere = true,
                AgeSeconds = AgeOfFolder(staging, nowUtc),
                HoldsOnlyAnUnpack = HoldsOnlyAnUnpack(staging),
            };
        }
        bool writtenHere = record.Computer == ThisComputer.Id;
        double age = RestoreRecord.ParsedMoment(record.WrittenAt) is { } written
            ? (nowUtc - written.ToUniversalTime()).TotalSeconds
            : AgeOfFolder(staging, nowUtc);
        return new RestoreSettleRule.Facts
        {
            ClaimedByALiveSettler = claimedByALiveSettler,
            HasRecord = true,
            Phase = record.Phase,
            OwnerIsAlive = writtenHere && OwnerIsAlive(record.Owner),
            WrittenHere = writtenHere,
            AgeSeconds = age,
            AnOriginalIsAtNeitherEnd = record.Phase == RestoreRecord.Swapping && AnOriginalIsAtNeitherEnd(record.Moves, courses),
        };
    }

    /// <summary>A record claimed by a settler: <c>restore.settling.&lt;pid&gt;.json</c> (the mac's <c>settlingPrefix</c>).</summary>
    public const string SettlingPrefix = "restore.settling.";

    /// <summary>The settler's lease body, written BEFORE the claim's rename: <c>settler.&lt;pid&gt;</c> (the mac's <c>settlerPrefix</c>).</summary>
    public const string SettlerPrefix = "settler.";

    /// <summary>A folder with no record, claimed by renaming it to <c>.settling-&lt;pid&gt;-&lt;name&gt;</c>.</summary>
    public const string SettlingFolderPrefix = ".settling-";

    /// <summary>What a test may set on a pass: the process it settles as, and two points to watch the claim at.</summary>
    internal sealed class Seams
    {
        public int ProcessId { get; init; } = Environment.ProcessId;
        public Action<string>? JustBeforeTheClaimRename { get; init; }
        public Action<string>? JustAfterTheClaim { get; init; }

        /// <summary>A test's look at a claimed folder after a blocked put-back's <c>stopped</c> record is written, before what it set aside is kept.</summary>
        public Action<string>? JustBeforeTheBlockedKeep { get; init; }

        /// <summary>The Undo list a settled <c>done</c> record's set-aside holds: this process's in the app, a test's own in a test.</summary>
        public Func<Plantoir.Core.Undo.UndoListForARestore>? TheList { get; init; }

        /// <summary>Undo's seam for a settled <c>done</c> record's finish (<see cref="RestoreSwap.Hooks.KeepingWhatWasReplaced"/>): null in the app.</summary>
        public Action<string>? KeepingWhatWasReplaced { get; init; }

        /// <summary>#949 S4a (the mac's <c>context.heldList</c>): the list's writer when the settle runs inside its lock (recovery before it judges a replaceContents).</summary>
        public Plantoir.Core.Undo.UndoJournalWriter? HeldList { get; init; }

        /// <summary>Where the held list's set-aside writes its trail lines (#949 S4b, the S4a review's LOW 2): recovery's trail.</summary>
        public Action<Plantoir.Core.Undo.UndoTrailLine>? HeldListTrail { get; init; }

        /// <summary>
        /// At a Restore's press (#1163): a record THIS program wrote counts as
        /// one whose writer is gone, since nothing here is restoring the course
        /// (<see cref="TidyAnEarlierRestore"/> asks that first). False for the
        /// reading of a folder, which may run beside a restore.
        /// </summary>
        public bool TakesItsOwnAsLeft { get; init; }
    }

    // MARK: - Functions: an earlier restore's leftovers, at the press

    /// <summary>
    /// Tidies up what an earlier restore of <paramref name="courseCode"/> left
    /// on this computer (#1163, <c>restoreWholeCourse.tidyCases</c>; the mac's
    /// <c>tidyAnEarlierRestore</c>), so a Restore can go ahead with nothing
    /// said and without Plantoir being quit. Only when nothing is restoring the
    /// course: <see cref="RestoreSwap.HoldTheCourse"/> is taken for it. What
    /// is done with each record is the settle's own decision.
    /// </summary>
    internal static void TidyAnEarlierRestore(string courses, string courseCode)
    {
        courses = Path.GetFullPath(courses);
        if (RestoreSwap.HoldTheCourse(courseCode, courses) is not { } hold) return;
        try { Settle(courses, DateTime.UtcNow, new Seams { TakesItsOwnAsLeft = true }, courseCode); }
        finally { RestoreSwap.LetGo(hold); }
    }

    /// <summary>
    /// The facts with this program's own record taken as left (<see cref="Seams.TakesItsOwnAsLeft"/>).
    /// A one-section restore does not hold the course, so its record is taken
    /// only once it says it stopped: any other may be of one still at work.
    /// </summary>
    private static RestoreSettleRule.Facts AsLeft(RestoreSettleRule.Facts facts, RestoreRecord? record, Seams seams)
    {
        if (!seams.TakesItsOwnAsLeft || record is null || OwnerProcessId(record.Owner) != seams.ProcessId) return facts;
        if (record.Section is not null && record.Phase != RestoreRecord.Stopped) return facts;
        return facts with { OwnerIsAlive = false };
    }

    // MARK: - Functions: what this program is settling now

    /// <summary>One staging folder a settle of this program is working on (#1082, the mac's <c>Hold</c>).</summary>
    /// <param name="CoursesFolder">Which courses folder, by <see cref="KeyOfFolder"/>: two spellings of one folder are one.</param>
    /// <param name="Course">The course its record names, or null for a folder with no record.</param>
    /// <param name="ProcessId">The program it settles as: this one's id, but for a test that plays two programs.</param>
    private sealed record Hold(string CoursesFolder, string StagingName, string? Course, int ProcessId);

    /// <summary>
    /// The staging folders being settled by this program now (#1082). The
    /// claim on disk names a process, so it keeps two programs apart but says
    /// nothing true about one: a claim with this program's id may be another
    /// thread's, at work, or one it could not give back. This tells them
    /// apart. Read and written under <see cref="HoldsGate"/> only.
    /// </summary>
    private static readonly List<Hold> Holds = new();
    private static readonly object HoldsGate = new();

    /// <summary>
    /// Whether a settle of this program is working on a restore of
    /// <paramref name="course"/> now, so its folder may be half moved.
    /// </summary>
    internal static bool IsBeingSettledHere(string courses, string course)
    {
        lock (HoldsGate)
        {
            // Nothing held, as nearly always: the folder is not even looked at.
            if (Holds.Count == 0) return false;
        }
        string folder = KeyOfFolder(courses);
        lock (HoldsGate)
        {
            foreach (Hold hold in Holds)
            {
                if (hold.ProcessId == Environment.ProcessId && hold.CoursesFolder == folder
                    && string.Equals(hold.Course, course, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }
    }

    /// <summary>Whether a settle of this program (playing <paramref name="processId"/>) is working on this staging folder now.</summary>
    private static bool IsHeldHere(string courses, string stagingName, int processId)
    {
        string folder = KeyOfFolder(courses);
        lock (HoldsGate) return IsAmongTheHolds(folder, stagingName, processId);
    }

    private static bool IsAmongTheHolds(string folder, string stagingName, int processId)
    {
        foreach (Hold hold in Holds)
        {
            if (hold.ProcessId == processId && hold.CoursesFolder == folder
                && string.Equals(hold.StagingName, stagingName, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    /// <summary>
    /// Takes a staging folder for one settle, or null when another settle of
    /// this program has it. Never waits: the other may need the Undo list's
    /// lock, which this one may hold.
    /// </summary>
    private static Hold? TakeHold(string courses, string stagingName, string? course, int processId)
    {
        var wanted = new Hold(KeyOfFolder(courses), stagingName, course, processId);
        lock (HoldsGate)
        {
            if (IsAmongTheHolds(wanted.CoursesFolder, stagingName, processId)) return null;
            Holds.Add(wanted);
            return wanted;
        }
    }

    private static void LetGo(Hold hold)
    {
        lock (HoldsGate) Holds.Remove(hold);
    }

    /// <summary>A folder by its volume and number, or by its full path where Windows cannot say (some network drives).</summary>
    private static string KeyOfFolder(string folder)
    {
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        if (Plantoir.Core.Undo.UndoFileIdentity.OfPlace(full) is { } identity) return $"{identity.Volume:x8}:{identity.Index:x16}";
        return full.ToUpperInvariant();
    }

    public static List<Settled> Settle(string courses) => Settle(courses, DateTime.UtcNow, new Seams());

    /// <summary>
    /// The settle of ONE course (<c>undoSeam</c>: U5's recovery calls it
    /// before its own): only folders whose record names
    /// <paramref name="onlyCourse"/>, compared ignoring case; a folder with no
    /// record, or another course's, is left as found.
    /// </summary>
    public static List<Settled> Settle(string courses, string onlyCourse) => Settle(courses, DateTime.UtcNow, new Seams(), onlyCourse);

    internal static List<Settled> Settle(string courses, DateTime nowUtc) => Settle(courses, nowUtc, new Seams());

    /// <summary>What kind of unsettled record a course has, for the whole-course restore's refusals (the mac's <c>Unsettled</c>).</summary>
    public enum Unsettled
    {
        /// <summary>Its owner is at work, a live settler holds it, or another computer wrote it: <c>anotherRestoreUnderWay</c>.</summary>
        UnderWay,

        /// <summary>This computer wrote it, by a process that is gone or by this very process, and no live settler holds it: <c>anEarlierRestoreDidNotFinish</c>.</summary>
        LeftOver,
    }

    /// <summary>The unsettled record a course has, other than the one in <paramref name="ownStaging"/>, or null (the mac's <c>unsettledRecord</c>).</summary>
    /// <remarks>
    /// Read as the settle reads a folder: its record through <c>RecordFile</c>
    /// (a settler's claim included), the facts through 4a's <c>FactsOf</c>
    /// with <c>ClaimedByALiveSettler</c>. A folder with no record, or one claimed
    /// whole (its name starts with a dot), holds no restore of a course and is not counted.
    /// </remarks>
    public static Unsettled? UnsettledRecord(string courses, string courseCode, string? ownStaging)
    {
        courses = Path.GetFullPath(courses);
        string restoring = Path.Combine(courses, ".internal", RestoreSwap.RestoringName);
        string[] folders;
        try { folders = Directory.GetDirectories(restoring); }
        catch { return null; }
        Array.Sort(folders, StringComparer.Ordinal);
        string? own = ownStaging is null ? null : Path.GetFileName(Path.TrimEndingDirectorySeparator(ownStaging));
        DateTime now = DateTime.UtcNow;
        Unsettled? found = null;
        foreach (string staging in folders)
        {
            string name = Path.GetFileName(staging);
            if (name.StartsWith('.')) continue;
            // The asking restore's own record (the implementation review's W1).
            if (own is not null && string.Equals(name, own, StringComparison.OrdinalIgnoreCase)) continue;
            if (RecordFile(staging) is not { } file) continue;
            if (RestoreRecord.Read(file.Path) is not { } record
                || !string.Equals(record.Course, courseCode, StringComparison.OrdinalIgnoreCase)) continue;
            var facts = FactsOf(staging, record, courses, now,
                ClaimedByALiveSettler(staging, file.ClaimedBy, Environment.ProcessId, IsHeldHere(courses, name, Environment.ProcessId)));
            bool byThisProcess = OwnerProcessId(record.Owner) == Environment.ProcessId;
            if (facts.WrittenHere && (byThisProcess || !facts.OwnerIsAlive) && !facts.ClaimedByALiveSettler)
            {
                found ??= Unsettled.LeftOver;
                continue;
            }
            return Unsettled.UnderWay;
        }
        return found;
    }

    /// <summary>The process id on a lease body's first line, or null.</summary>
    private static int? OwnerProcessId(string? owner)
    {
        if (owner is null) return null;
        string firstLine = owner.Replace("\r", "").Split('\n')[0].Trim();
        return int.TryParse(firstLine, out int pid) ? pid : null;
    }

    /// <summary>
    /// Another computer's restores this one leaves alone while the course they
    /// name has no settings here, so it is missing from the sidebar: one
    /// <c>unfinishedOnAnotherComputer</c> for each, keyed by its staging
    /// folder's name and said once per window (<paramref name="alreadyTold"/>,
    /// the mac's <c>restoresElsewhereAlreadyTold</c>). Older than
    /// <c>recoveryWaits.anotherComputersSeconds</c> they are kept by the settle
    /// instead. Moves nothing.
    /// </summary>
    public static List<string> UnfinishedOnAnotherComputer(string courses, ISet<string> alreadyTold, DateTime nowUtc)
    {
        var said = new List<string>();
        string restoring = Path.Combine(Path.GetFullPath(courses), ".internal", RestoreSwap.RestoringName);
        string[] folders;
        try { folders = Directory.GetDirectories(restoring); }
        catch { return said; }
        Array.Sort(folders, StringComparer.Ordinal);
        foreach (string staging in folders)
        {
            string name = Path.GetFileName(staging);
            if (name.StartsWith('.')) continue;
            if (RecordFile(staging) is not { } found) continue;
            if (RestoreRecord.Read(found.Path) is not { } record || record.Computer == ThisComputer.Id) continue;
            if (FactsOf(staging, record, courses, nowUtc).AgeSeconds >= RestoreSettleRule.AnotherComputersWaitSeconds) continue;
            if (SettingsAreBack(Path.Combine(courses, record.Course))) continue;
            if (!alreadyTold.Add(name)) continue;
            ActivityTrail.Note(ActivityTrail.Event.UnfinishedRestoreSettled, ActivityTrail.UnfinishedRestoreSettledLine(
                new Settled(record.Course, record.From, RestoreSettleRule.Action.Leave, null, null, false, null, false)
                {
                    Backup = record.Backup.Length == 0 ? null : record.Backup,
                    Found = ActivityTrail.FoundPhrase(record.Phase, hasRecord: true),
                }));
            said.Add(RestoreWholeCourseWording.UnfinishedOnAnotherComputer(record.Course));
        }
        return said;
    }

    /// <summary>
    /// Every staging folder under <c>courses\.internal\restoring\</c>, judged
    /// by <see cref="RestoreSettleRule.Decide"/> and acted on (the mac's
    /// <c>settle</c> and <c>settleOne</c>), each under a claim it alone holds;
    /// a finished <c>done</c> record first sets aside Undo's steps in its
    /// course. With <paramref name="onlyCourse"/>, only folders whose record
    /// names that course.
    /// </summary>
    internal static List<Settled> Settle(string courses, DateTime nowUtc, Seams seams, string? onlyCourse = null)
    {
        courses = Path.GetFullPath(courses);
        string restoring = Path.Combine(courses, ".internal", RestoreSwap.RestoringName);
        var settled = new List<Settled>();
        if (!Directory.Exists(restoring)) return settled;
        string[] folders;
        try { folders = Directory.GetDirectories(restoring); }
        catch { return settled; }
        Array.Sort(folders, StringComparer.Ordinal);
        foreach (string listed in folders)
        {
            string staging = listed;
            if (FolderNameBackFromADeadClaim(listed, courses, seams.ProcessId) is { } original) staging = original;
            else if (Path.GetFileName(listed).StartsWith('.')) continue;
            if (!Directory.Exists(staging)) continue;
            // The settle of one course (undoSeam): a folder whose record names another course, or no record, is left.
            if (onlyCourse is not null && !RecordNamesTheCourse(staging, onlyCourse)) continue;
            try
            {
                if (SettleOne(staging, courses, nowUtc, seams) is { } outcome)
                {
                    settled.Add(outcome);
                    // The one place a settle's trail lines are written, as it is settled.
                    ActivityTrail.NoteSettled(outcome);
                }
            }
            catch { /* left as found: the next reading tries again */ }
        }
        // restoring and .internal go when they are left empty.
        try
        {
            Directory.Delete(restoring, recursive: false);
            Directory.Delete(Path.GetDirectoryName(restoring)!, recursive: false);
        }
        catch { }
        return settled;
    }

    /// <summary>Whether the folder's record, a settler's claim included, names <paramref name="course"/>, compared ignoring case (the mac's <c>onlyCourse</c>).</summary>
    private static bool RecordNamesTheCourse(string staging, string course) =>
        RecordFile(staging) is { } file && RestoreRecord.Read(file.Path) is { } record &&
        string.Equals(record.Course, course, StringComparison.OrdinalIgnoreCase);

    /// <summary>The sentence one settle says, by its key, or null for none (the mac's sentences in <c>WorkspaceModel</c>).</summary>
    public static string? Sentence(Settled settled)
    {
        string course = settled.Course ?? "";
        switch (settled.Says)
        {
            case RestoreSettleRule.Saying.DidNotFinish:
                string said = settled.From == "archived"
                    ? RestoreWholeCourseWording.DidNotFinishFromArchived(course)
                    : RestoreWholeCourseWording.DidNotFinish(course);
                if (settled.NewcomersKeptAt is { } newcomers)
                    said += " " + RestoreWholeCourseWording.NewcomersKept(course, newcomers);
                return said;
            case RestoreSettleRule.Saying.StoppedPartWay when settled.Section is { } section:
                // The section's own sentence (backups.restoreOneSection.wording.stoppedPartWay, #949 S5a).
                return CourseRestorer.StoppedPartWaySentence(section, settled.HoldsSomethingToOpen ? settled.KeptAt : null, archived: false);
            case RestoreSettleRule.Saying.StoppedPartWay:
                // As 1b's joins give it (RestoreWholeCourseWording.Problem).
                string stopped = settled.HoldsSomethingToOpen && settled.KeptAt is { } keptAt
                    ? RestoreWholeCourseWording.StoppedPartWay(course, keptAt)
                    : RestoreWholeCourseWording.StoppedPartWayNothingToOpen(course);
                if (!settled.SettingsAreBack)
                    stopped += " " + RestoreWholeCourseWording.NotInTheSidebar(course) + " " + RestoreWholeCourseWording.RestoreAgainToPutItRight(course);
                // Never stoppedPartWayArchived at the next reading (joins: "stoppedPartWay as above without stoppedPartWayArchived").
                return stopped;
            case RestoreSettleRule.Saying.SetAsideFilesKept:
                // Named by the folder the files are in, never by a path (#873 R2w,
                // ruling 2; the mac's WholeCourseRestore.sentence(for:)), and only
                // when the kept folder holds a file: a folder with no record in
                // "Files a restore set aside", filed under the course found in it,
                // or in the backups folder itself when none was; this computer's
                // own record in "ABC before a restore".
                if (settled.KeptAt is null || !settled.HoldsSomethingToOpen) return null;
                if (settled.KeptUnderCourse is { } filedUnder)
                    return RestoreWholeCourseWording.SetAsideFilesKept(filedUnder);
                if (settled.Course is { } recorded)
                    return RestoreWholeCourseWording.SetAsideFilesKeptBeforeARestore(recorded);
                return RestoreWholeCourseWording.SetAsideFilesKeptCourseUnknown;
            case RestoreSettleRule.Saying.KeptWhatWasInTheFolder:
                return settled.KeptAt is { } whole ? RestoreWholeCourseWording.KeptWhatWasInTheFolder(course, whole) : null;
            case RestoreSettleRule.Saying.KeptWhatTheArchiveMayNotHold:
                return settled.KeptAt is { } some ? RestoreWholeCourseWording.KeptWhatTheArchiveMayNotHold(course, some) : null;
            default:
                return null;
        }
    }

    /// <summary>
    /// The folder each set-aside sentence names, as a full path on disk, in
    /// the order the sentences are said (#873 R3w, the mac's R3m
    /// <c>setAsideFolder(for:coursesDirectoryURL:)</c>): only a settle whose
    /// <see cref="Sentence"/> is <c>setAsideFilesKept</c> or a companion, so a
    /// folder holding no file, which says nothing, names none.
    /// </summary>
    public static List<string> SetAsideFolders(IReadOnlyList<Settled> settled, string courses)
    {
        var folders = new List<string>();
        // KeptAt is a path inside the working folder (or, for one kind of keep, already whole).
        string workingFolder = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(courses))!;
        foreach (var one in settled)
        {
            if (one.Says != RestoreSettleRule.Saying.SetAsideFilesKept) continue;
            if (one.KeptAt is not { } kept || Sentence(one) is null) continue;
            folders.Add(Path.GetFullPath(kept, workingFolder));
        }
        return folders;
    }

    public static List<string> Sentences(IReadOnlyList<Settled> settled)
    {
        var sentences = new List<string>();
        foreach (var one in settled)
            if (Sentence(one) is { } sentence) sentences.Add(sentence);
        return sentences;
    }

    /// <summary>
    /// The next reading's alert text (#873 R1w, the mac's R1m in
    /// <c>WorkspaceModel</c>; <c>joins</c>): every sentence after a blank
    /// line, this computer's settles first, then another computer's, then
    /// <c>didNotFinishCause</c> once, only when this computer's settles said
    /// something (never for another computer's restore alone, ruling 10).
    /// Empty when nothing was said.
    /// </summary>
    public static string AlertText(IReadOnlyList<string> settledHere, IReadOnlyList<string> elsewhere)
    {
        var said = new List<string>(settledHere);
        said.AddRange(elsewhere);
        if (settledHere.Count > 0)
            said.Add(RestoreWholeCourseWording.DidNotFinishCause);
        return string.Join("\n\n", said);
    }

    // MARK: - Functions: one staging folder

    /// <summary>
    /// One staging folder, acted on only under a claim this pass alone holds
    /// (the mac's <c>settleOne</c>): judged once as found; then, for a folder
    /// with a record, the settler's file written first and the record renamed
    /// to this process's claim by one rename that cannot go over a name, and
    /// the record read and judged again under it; for a folder with no record,
    /// the folder renamed to this process's name. A claim not acted on is
    /// given back. One that another settle of this program is working on is
    /// left alone (#1082), so everything below is judged with it held.
    /// </summary>
    private static Settled? SettleOne(string staging, string courses, DateTime nowUtc, Seams seams)
    {
        string? course = RecordFile(staging) is { } named ? RestoreRecord.Read(named.Path)?.Course : null;
        if (TakeHold(courses, Path.GetFileName(staging), course, seams.ProcessId) is not { } hold) return null;
        try
        {
            // Looked at again now it is held: a settle that had it a moment ago may have finished with it.
            return Directory.Exists(staging) ? SettleOneHeld(staging, courses, nowUtc, seams) : null;
        }
        finally { LetGo(hold); }
    }

    private static Settled? SettleOneHeld(string staging, string courses, DateTime nowUtc, Seams seams)
    {
        var found = RecordFile(staging);
        RestoreRecord? record = null;
        if (found is { } file)
        {
            record = RestoreRecord.Read(file.Path);
            if (record is null) return null; // a record that does not read is left alone
        }
        // This settle holds the folder, so a claim in this program's own name is one it could not give back.
        bool claimedByALiveSettler = ClaimedByALiveSettler(staging, found?.ClaimedBy, seams.ProcessId, ownClaimIsHeld: false);
        var before = AsLeft(FactsOf(staging, record, courses, nowUtc, claimedByALiveSettler), record, seams);
        if (RestoreSettleRule.Decide(before).Action == RestoreSettleRule.Action.Leave) return null;

        if (TakeTheClaim(staging, found?.Path, seams) is not { } claim) return null;
        try
        {
            if (claim.Record is not null)
            {
                // Read again under the claim: it is the record that is acted on.
                record = RestoreRecord.Read(claim.Record);
                if (record is null)
                {
                    GiveTheClaimBack(claim, staging, seams.ProcessId);
                    return null;
                }
            }
            // A folder with no record keeps the facts read before: renaming it
            // can change its last write time, and its age is what was judged.
            var facts = record is null ? before : AsLeft(FactsOf(claim.Folder, record, courses, nowUtc), record, seams);
            // What was found is the record as read under the claim, before acting changes its phase.
            string? foundPhrase = ActivityTrail.FoundPhrase(record?.Phase, record is not null);
            string? backup = record is null || record.Backup.Length == 0 ? null : record.Backup;
            var settled = Act(claim, record, facts, courses, nowUtc, seams) is { } acted
                ? acted with { Backup = backup, Found = foundPhrase }
                : null;
            if (Directory.Exists(claim.Folder))
            {
                if (HoldsOnlyTheClaim(claim))
                {
                    // Settled: the staging folder went but for the claim itself, which goes with it:
                    // every settler's file is the claim's (a loser's, or a dead settler's), so the
                    // folder goes whole, as the mac removes it, and is never handed back as swapping.
                    if (claim.Record is not null) DeleteQuietly(claim.Record);
                    foreach (string settler in SettlerFilesIn(claim.Folder)) DeleteQuietly(settler);
                    RestoreSwap.RemoveStaging(claim.Folder);
                }
                else GiveTheClaimBack(claim, staging, seams.ProcessId);
            }
            return settled;
        }
        catch
        {
            if (Directory.Exists(claim.Folder)) GiveTheClaimBack(claim, staging, seams.ProcessId);
            throw;
        }
    }

    private static Settled? Act(Claim claim, RestoreRecord? record, RestoreSettleRule.Facts facts, string courses, DateTime nowUtc, Seams seams)
    {
        // A one-section restore's record (#949 S5a) is decided by the same rule; its outcome names its section.
        Settled? settled = ActOn(claim, record, facts, courses, nowUtc, seams);
        if (settled is null || record?.Section is not { } section || record.Kind != RestoreRecord.SectionKind) return settled;
        return settled with { Section = section };
    }

    private static bool IsASections(RestoreRecord record) => record.Kind == RestoreRecord.SectionKind && record.Section is not null;

    private static Settled? ActOn(Claim claim, RestoreRecord? record, RestoreSettleRule.Facts facts, string courses, DateTime nowUtc, Seams seams)
    {
        string staging = claim.Folder;
        var (action, says) = RestoreSettleRule.Decide(facts);
        string stamp = DateTime.Now.ToString(ArchivedItem.StampFormat, System.Globalization.CultureInfo.InvariantCulture);
        switch (action)
        {
            case RestoreSettleRule.Action.Remove:
                RestoreSwap.RemoveStaging(staging);
                return new Settled(record?.Course, record?.From, action, null, null, false, null, true);

            case RestoreSettleRule.Action.PutBack when record is not null:
                return PutBack(claim, record, courses, nowUtc, stamp, seams);

            case RestoreSettleRule.Action.Finish when record is not null && IsASections(record):
            {
                // Nothing is set aside for a section (set aside: see the notes of #949 S5a).
                var keptLeftOut = CourseRestorer.FinishASectionAfterItsCommit(staging, record, courses);
                return new Settled(record.Course, record.From, action, null, keptLeftOut.KeptAt, keptLeftOut.KeptAt is not null, null,
                    SettingsAreBack(Path.Combine(courses, record.Course)));
            }

            case RestoreSettleRule.Action.Finish when record is not null:
                return Finish(staging, record, courses, seams);

            case RestoreSettleRule.Action.Keep when record is not null && facts.WrittenHere && IsASections(record):
                return KeepASectionsSetAside(staging, record, action, says, courses);

            case RestoreSettleRule.Action.Keep when record is not null && facts.WrittenHere:
            {
                // This computer's own (stopped, or an original at neither end):
                // the set-aside copy and any newcomers go to the backups folder,
                // and what was written into the backup's items first (a stop
                // whose first try could not move all of it).
                string course = Path.Combine(courses, record.Course);
                bool everyWrittenFileIsOut = RestoreSwap.KeepWhatWasWrittenIntoTheBackupsItems(record.Moves,
                    RestoreSwap.WrittenAfterMoment(record), course, courses, Path.Combine(staging, RestoreSwap.NewcomersName));
                var kept = RestoreSwap.KeepTheSetAside(staging, record.Course, courses, stamp, mayRemoveWhatIsLeft: everyWrittenFileIsOut);
                CourseRestorer.LockAgainIfKeptForReference(course);
                return new Settled(record.Course, record.From, action, says, kept.Path, kept.HoldsSomethingToOpen, null, SettingsAreBack(course));
            }

            case RestoreSettleRule.Action.Keep when record is null:
            {
                // No record: the whole folder, as one item, nothing inside it moved.
                string courseCode = CourseNamedInUnrecorded(staging) ?? "";
                string? kept = RestoreSwap.MoveToTheBackupsFolder(staging, courseCode, "Files a restore set aside", courses, stamp);
                if (kept is null) return null;
                return new Settled(courseCode.Length > 0 ? courseCode : null, null, action, says,
                    RestoreSwap.InsideTheWorkingFolder(kept, courses), RestoreSwap.HoldsAnyFile(kept), null, true)
                {
                    KeptUnderCourse = courseCode.Length > 0 ? courseCode : null,
                };
            }

            case RestoreSettleRule.Action.Keep when record is not null:
                return KeepAnotherComputers(claim, record, says, courses, stamp);

            default:
                // Leave: the claim is given back.
                return null;
        }
    }

    /// <summary>
    /// Another computer's record past the wait: the whole folder kept as ONE
    /// item, never moved by (a sync client delivers renames out of order, so
    /// a way back computed from what has arrived is a guess): its record back
    /// under its own name and the settler's file removed first, then the
    /// folder moved as <c>&lt;CODE&gt; restore from another computer &lt;stamp&gt;</c>,
    /// nothing inside it moved (the mac's <c>settleOne</c> keep).
    /// </summary>
    private static Settled? KeepAnotherComputers(Claim claim, RestoreRecord record, RestoreSettleRule.Saying? says, string courses, string stamp)
    {
        if (claim.Record is not null)
            UndoSwap.Rename(claim.Record, Path.Combine(claim.Folder, RestoreRecord.FileName), replace: false);
        DeleteQuietly(Path.Combine(claim.Folder, SettlerPrefix + claim.ProcessId));
        string? kept = RestoreSwap.MoveToTheBackupsFolder(claim.Folder, record.Course, record.Course + " restore from another computer", courses, stamp);
        if (kept is null) return null;
        return new Settled(record.Course, record.From, RestoreSettleRule.Action.Keep, says,
            RestoreSwap.InsideTheWorkingFolder(kept, courses), RestoreSwap.HoldsAnyFile(kept), null, SettingsAreBack(Path.Combine(courses, record.Course)));
    }

    // MARK: - Functions: the claim

    /// <summary>A claim this pass holds: the folder it acts on, the claimed record (null for a folder with no record), and its process.</summary>
    private sealed record Claim(string Folder, string? Record, int ProcessId);

    /// <summary>
    /// Takes the claim (the mac's 475 to 502): for a record, <c>settler.&lt;pid&gt;</c>
    /// written FIRST, then the record (<c>restore.json</c>, or a dead settler's
    /// claim) renamed to <c>restore.settling.&lt;pid&gt;.json</c> by one rename
    /// that never replaces, so one pass wins; for a folder with no record, the
    /// folder renamed to <c>.settling-&lt;pid&gt;-&lt;name&gt;</c>. Null when
    /// another pass won.
    /// </summary>
    private static Claim? TakeTheClaim(string staging, string? recordPath, Seams seams)
    {
        int pid = seams.ProcessId;
        if (recordPath is not null)
        {
            string settlerFile = Path.Combine(staging, SettlerPrefix + pid);
            string mine = Path.Combine(staging, SettlingPrefix + pid + ".json");
            try
            {
                File.WriteAllText(settlerFile, WorkLease.LeaseBody(withStart: true));
                // A claim this program could not give back (#1082) already has its name: it is this settle's.
                if (string.Equals(recordPath, mine, StringComparison.OrdinalIgnoreCase))
                {
                    seams.JustAfterTheClaim?.Invoke(staging);
                    return new Claim(staging, mine, pid);
                }
                seams.JustBeforeTheClaimRename?.Invoke(staging);
                int renamed = UndoSwap.RenameIfNoOneElseHasIt(recordPath, mine, isFolder: false);
                if (renamed != 0)
                {
                    // Lost: the settler's file goes, unless this process holds the claim from another pass.
                    if (!File.Exists(mine)) DeleteQuietly(settlerFile);
                    return null;
                }
            }
            catch { return null; }
            // A dead settler's claim, taken: its settler's file goes with it.
            string taken = Path.GetFileName(recordPath);
            if (taken.StartsWith(SettlingPrefix, StringComparison.Ordinal))
                DeleteQuietly(Path.Combine(staging, SettlerPrefix + taken[SettlingPrefix.Length..^".json".Length]));
            seams.JustAfterTheClaim?.Invoke(staging);
            return new Claim(staging, mine, pid);
        }
        string folder = Path.Combine(Path.GetDirectoryName(staging)!, SettlingFolderPrefix + pid + "-" + Path.GetFileName(staging));
        seams.JustBeforeTheClaimRename?.Invoke(staging);
        if (UndoSwap.RenameIfNoOneElseHasIt(staging, folder, isFolder: true) != 0) return null;
        seams.JustAfterTheClaim?.Invoke(folder);
        return new Claim(folder, null, pid);
    }

    /// <summary>
    /// Gives a claim back (the mac's <c>releaseClaim</c>): the record renamed
    /// to <c>restore.json</c> (or let go when a newer record was written there
    /// under the claim), the settler's file removed, a claimed folder renamed back.
    /// </summary>
    private static void GiveTheClaimBack(Claim claim, string original, int pid)
    {
        if (claim.Record is not null && File.Exists(claim.Record))
        {
            string plain = Path.Combine(claim.Folder, RestoreRecord.FileName);
            if (File.Exists(plain)) DeleteQuietly(claim.Record);
            else UndoSwap.Rename(claim.Record, plain, replace: false);
        }
        DeleteQuietly(Path.Combine(claim.Folder, SettlerPrefix + pid));
        if (!string.Equals(claim.Folder, original, StringComparison.Ordinal))
            UndoSwap.Rename(claim.Folder, original, replace: false);
    }

    /// <summary>
    /// Whether all a claimed folder still holds is the claim: the claimed
    /// record and every <c>settler.*</c> file, this settler's and any other's
    /// (a loser that has not removed its file yet, or a settler that died
    /// before its rename): none of them is the course's (873-5f, review 2c's HIGH 2).
    /// </summary>
    private static bool HoldsOnlyTheClaim(Claim claim)
    {
        try
        {
            foreach (string entry in Directory.EnumerateFileSystemEntries(claim.Folder))
            {
                if (IsASettlersFile(entry)) continue;
                if (claim.Record is not null && entry == claim.Record) continue;
                return false;
            }
            return true;
        }
        catch { return false; }
    }

    /// <summary>Whether an entry is a settler's file, <c>settler.&lt;anything&gt;</c>, and a file.</summary>
    private static bool IsASettlersFile(string entry) =>
        Path.GetFileName(entry).StartsWith(SettlerPrefix, StringComparison.Ordinal) && File.Exists(entry);

    /// <summary>Every settler's file in a claimed folder.</summary>
    private static List<string> SettlerFilesIn(string folder)
    {
        var files = new List<string>();
        try
        {
            foreach (string entry in Directory.EnumerateFiles(folder, SettlerPrefix + "*"))
                if (IsASettlersFile(entry)) files.Add(entry);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        return files;
    }

    private static void DeleteQuietly(string path)
    {
        try { File.Delete(path); } catch { }
    }

    /// <summary>The record file in a staging folder, and the settler that claimed it (null for <c>restore.json</c>).</summary>
    private static (string Path, int? ClaimedBy)? RecordFile(string staging)
    {
        string plain = Path.Combine(staging, RestoreRecord.FileName);
        if (File.Exists(plain)) return (plain, null);
        string[] names;
        try { names = Directory.GetFiles(staging, SettlingPrefix + "*.json"); }
        catch { return null; }
        Array.Sort(names, StringComparer.Ordinal);
        foreach (string path in names)
        {
            string name = Path.GetFileName(path);
            string middle = name[SettlingPrefix.Length..^".json".Length];
            if (int.TryParse(middle, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int pid))
                return (path, pid);
        }
        return null;
    }

    /// <summary>
    /// Whether the claim on a record is held by a live settler: this program,
    /// only while another settle in it is at work on the folder
    /// (<paramref name="ownClaimIsHeld"/>, #1082), or the process
    /// <c>settler.&lt;pid&gt;</c> names, judged as a restore's lease is. A
    /// claim with no settler's file is a dead one.
    /// </summary>
    private static bool ClaimedByALiveSettler(string staging, int? claimedBy, int thisProcess, bool ownClaimIsHeld)
    {
        if (claimedBy is not { } settler) return false;
        if (settler == thisProcess) return ownClaimIsHeld;
        string body;
        try { body = File.ReadAllText(Path.Combine(staging, SettlerPrefix + settler)); }
        catch { return false; }
        return OwnerIsAlive(body);
    }

    /// <summary>
    /// A folder with no record claimed as <c>.settling-&lt;pid&gt;-&lt;name&gt;</c>
    /// whose process is gone is renamed back and its path returned, so a
    /// settler that died part way never hides a teacher's files for good (the
    /// mac's <c>folderNameBackFromADeadClaim</c>). So is one this program
    /// claimed and no settle here is working on (#1082). Null otherwise.
    /// </summary>
    private static string? FolderNameBackFromADeadClaim(string listed, string courses, int thisProcess)
    {
        string name = Path.GetFileName(listed);
        if (!name.StartsWith(SettlingFolderPrefix, StringComparison.Ordinal)) return null;
        string rest = name[SettlingFolderPrefix.Length..];
        int dash = rest.IndexOf('-');
        if (dash <= 0 || !int.TryParse(rest[..dash], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int pid)) return null;
        string original = rest[(dash + 1)..];
        if (original.Length == 0) return null;
        string back = Path.Combine(Path.GetDirectoryName(listed)!, original);
        if (pid != thisProcess)
            return !ProcessIsRunning(pid) && UndoSwap.Rename(listed, back, replace: false) == 0 ? back : null;
        if (TakeHold(courses, original, course: null, thisProcess) is not { } hold) return null;
        try { return UndoSwap.Rename(listed, back, replace: false) == 0 ? back : null; }
        finally { LetGo(hold); }
    }

    private static bool ProcessIsRunning(int pid)
    {
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch { return false; }
    }

    /// <summary>
    /// A <c>done</c> record: the restore had happened, so it is FINISHED
    /// through the engine's one finish (<see cref="RestoreSwap.FinishAfterTheCommit"/>),
    /// with the record read from disk and the archive it names, never put
    /// back (873-4c, the mac's <c>settleOne</c> <c>.finish</c>). A crash between
    /// <c>done</c> and the keep finishes the keep here (the mac's fix review
    /// I-a). A finish that is not tidied removed nothing: the copy and its
    /// <c>done</c> record wait for the next reading. What was kept is said
    /// once, here (the round-three review's INCOMPLETE 2).
    /// </summary>
    private static Settled Finish(string staging, RestoreRecord record, string courses, Seams seams)
    {
        // The restore died after its commit and before its set-aside: the steps in flight in the course are set
        // aside now, inside the list's lock, before the finish (873-8a, the mac's review 2, L2). Only here: a
        // put-back, a remove or a keep sets nothing aside.
        // The restore's own step (its record's journalStep, #949 S4a) is never set aside here: it is the
        // restore, closed by the list's recovery.
        long? ownStep = Plantoir.Core.Undo.UndoRestoreSetAside.SeqOfJournalStep(record.JournalStep);
        if (seams.HeldList is { } heldList)
            Plantoir.Core.Undo.UndoRestoreSetAside.SetAsideAfterASettledRestore(record.Course, courses, heldList, ownStep, seams.HeldListTrail);
        else
            Plantoir.Core.Undo.UndoRestoreSetAside.SetAsideAfterASettledRestore(record.Course, courses,
                seams.TheList ?? Plantoir.Core.Undo.UndoListForARestore.OfThisProcess(courses), ownStep);
        var hooks = RestoreSwap.Hooks.Real with { KeepingWhatWasReplaced = seams.KeepingWhatWasReplaced };
        var finished = RestoreSwap.FinishAfterTheCommit(staging, record, courses, hooks);
        string? keptAt = finished.KeptWhatWasReplacedAt ?? finished.KeptWhatTheArchiveMayNotHoldAt;
        RestoreSettleRule.Saying? says = null;
        if (finished.KeptWhatWasReplacedAt is not null) says = RestoreSettleRule.Saying.KeptWhatWasInTheFolder;
        else if (finished.KeptWhatTheArchiveMayNotHoldAt is not null) says = RestoreSettleRule.Saying.KeptWhatTheArchiveMayNotHold;
        string course = Path.Combine(courses, record.Course);
        return new Settled(record.Course, record.From, RestoreSettleRule.Action.Finish, says, keptAt, keptAt is not null, null, SettingsAreBack(course));
    }

    /// <summary>The way back over the record's moves (the engine's own WayBack); a way back that cannot finish keeps everything.</summary>
    private static Settled PutBack(Claim claim, RestoreRecord record, string courses, DateTime nowUtc, string stamp, Seams seams)
    {
        string staging = claim.Folder;
        string course = Path.Combine(courses, record.Course);
        var back = RestoreSwap.WayBack(record.Moves, courses, course,
            Path.Combine(staging, RestoreSwap.NewcomersName), RestoreSwap.Hooks.Real);
        CourseRestorer.LockAgainIfKeptForReference(course);
        // What the teacher wrote into the backup's folders while they were in the course went back to staging
        // with them: it is kept with the newcomers, never removed with staging (the third case).
        bool everyWrittenFileIsOut = RestoreSwap.KeepWhatWasWrittenIntoTheBackupsItems(record.Moves,
            RestoreSwap.WrittenAfterMoment(record), course, courses, Path.Combine(staging, RestoreSwap.NewcomersName));
        if (back.EveryFileIsBack)
        {
            // Left with its record for the next reading, which puts the rest out; nothing in it is removed.
            if (!everyWrittenFileIsOut)
                return new Settled(record.Course, record.From, RestoreSettleRule.Action.PutBack,
                    RestoreSettleRule.Saying.DidNotFinish, null, false, null, SettingsAreBack(course));
            string? newcomersAt = RestoreSwap.KeepNewcomers(staging, record.Course, courses, stamp);
            if (newcomersAt is null) RestoreSwap.RemoveStaging(staging);
            return new Settled(record.Course, record.From, RestoreSettleRule.Action.PutBack,
                RestoreSettleRule.Saying.DidNotFinish, null, false, newcomersAt, SettingsAreBack(course));
        }
        // Blocked: nothing is deleted while it may hold an original.
        record.Phase = RestoreRecord.Stopped;
        record.WrittenAt = RestoreRecord.MomentText(nowUtc);
        // Written INTO the claim, as the mac does: a new restore.json beside it would let a second settler take
        // the folder while this one keeps what it set aside (review 2b, LOW 2).
        if (claim.Record is not null)
        {
            try { RestoreRecord.WriteTo(record, claim.Record); } catch { }
        }
        seams.JustBeforeTheBlockedKeep?.Invoke(staging);
        if (IsASections(record))
        {
            var keptSection = KeepASectionsSetAside(staging, record, RestoreSettleRule.Action.Keep, RestoreSettleRule.Saying.StoppedPartWay, courses);
            return keptSection;
        }
        var kept = RestoreSwap.KeepTheSetAside(staging, record.Course, courses, stamp, mayRemoveWhatIsLeft: everyWrittenFileIsOut);
        return new Settled(record.Course, record.From, RestoreSettleRule.Action.Keep,
            RestoreSettleRule.Saying.StoppedPartWay, kept.Path, kept.HoldsSomethingToOpen, null, SettingsAreBack(course));
    }

    /// <summary>
    /// A section restore's set-aside copy kept as <c>courses\_backups\&lt;CODE&gt;\Section N before a restore
    /// &lt;stamp&gt;</c>, with its trail line (#949 S5a, the restore's own keep); staging and its record go once
    /// nothing is left in it, and stay when the copy could not move.
    /// </summary>
    private static Settled KeepASectionsSetAside(string staging, RestoreRecord record, RestoreSettleRule.Action action,
        RestoreSettleRule.Saying? says, string courses)
    {
        string course = Path.Combine(courses, record.Course);
        string aside = Path.Combine(staging, RestoreSwap.AsideName);
        if (!Directory.Exists(aside))
        {
            RestoreSwap.RemoveStaging(staging);
            return new Settled(record.Course, record.From, action, says, null, false, null, SettingsAreBack(course));
        }
        var kept = CourseRestorer.KeepTheSetAsideFiles(aside, record.Section!.Value, record.Course, courses, notesIt: false);
        if (!kept.IsStillInStaging) RestoreSwap.RemoveStaging(staging);
        return new Settled(record.Course, record.From, action, says, kept.Path, kept.HoldsSomethingToOpen, null, SettingsAreBack(course));
    }

    // MARK: - Functions: facts

    /// <summary>The record's owner, a lease body (pid, name, time, start), judged as a whole-course restore's lease is.</summary>
    private static bool OwnerIsAlive(string owner)
    {
        string firstLine = owner.Replace("\r", "").Split('\n')[0].Trim();
        if (!int.TryParse(firstLine, out int pid)) return false;
        var (name, start) = Assist.WorkLease.ReadBody(owner);
        return Assist.WorkLease.OwnerIsAlive(pid, name, start, "restore");
    }

    /// <summary>A swapping move whose item is at neither its from nor its to (the mac's <c>anOriginalIsAtNeitherEnd</c>).</summary>
    private static bool AnOriginalIsAtNeitherEnd(IReadOnlyList<RestoreSwap.Move> moves, string courses)
    {
        foreach (var move in moves)
        {
            if (!move.Out) continue;
            string from = Path.Combine(courses, move.From.Replace('/', Path.DirectorySeparatorChar));
            string to = Path.Combine(courses, move.To.Replace('/', Path.DirectorySeparatorChar));
            if (!RestoreSwap.ItemExists(from) && !RestoreSwap.ItemExists(to)) return true;
        }
        return false;
    }

    /// <summary><c>backup\</c> and a record's temporary, and nothing else.</summary>
    private static bool HoldsOnlyAnUnpack(string staging)
    {
        try
        {
            foreach (string entry in Directory.EnumerateFileSystemEntries(staging))
            {
                string name = Path.GetFileName(entry);
                if (name != RestoreSwap.UnpackName && name != RestoreRecord.TemporaryName && name != MaterialsComingBack.CopyNoteName) return false;
            }
            return true;
        }
        catch { return false; }
    }

    private static double AgeOfFolder(string folder, DateTime nowUtc)
    {
        try { return (nowUtc - Directory.GetLastWriteTimeUtc(folder)).TotalSeconds; }
        catch { return 0; }
    }

    /// <summary>The course a recordless folder was for: a folder holding the settings file, under <c>backup\</c> or the staging folder.</summary>
    private static string? CourseNamedInUnrecorded(string staging)
    {
        foreach (string folder in new[] { Path.Combine(staging, RestoreSwap.UnpackName), staging })
        {
            if (!Directory.Exists(folder)) continue;
            var names = Directory.GetDirectories(folder).Select(Path.GetFileName).OfType<string>()
                .Where(name => !name.StartsWith('.')).OrderBy(name => name, StringComparer.Ordinal);
            foreach (string name in names)
                if (File.Exists(Path.Combine(folder, name, RestoreSwap.SettingsFileName))) return name;
        }
        return null;
    }

    private static bool SettingsAreBack(string course) => File.Exists(Path.Combine(course, RestoreSwap.SettingsFileName));
}
