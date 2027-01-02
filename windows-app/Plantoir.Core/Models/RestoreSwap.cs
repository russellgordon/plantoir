using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using System.Security.AccessControl;
using System.Security.Principal;
using Plantoir.Core.SharedMedia;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>
/// The staged whole-course restore (#873, the mac's <c>RestoreSwap</c> and
/// the core of <c>WholeCourseRestore.restore</c>, #909): ONE engine for
/// Restore from Backup…, Restore Whole Course, Get Ready's Restore Course and
/// Restore from Archive… of a whole course. <c>course-management.json</c> →
/// <c>backups.restoreWholeCourse</c> is the rule.
///
/// The backup is unpacked into <c>courses\.internal\restoring\&lt;id&gt;\backup\</c>
/// and its settings read before anything in the course moves. Then every
/// top-level item of the course not in <see cref="KeptInPlace"/> is renamed
/// into <c>&lt;id&gt;\as-it-was\</c>, <c>course_config.json</c> FIRST, and
/// every top-level item of the backup renamed in, <c>course_config.json</c>
/// LAST, so every state between the first move and the last reads as no
/// course at all (<c>moveOrder</c>). The staging folder is on the course's own
/// volume, so every move is a rename and nothing is copied. A forward move
/// that fails puts every move already made back, last first, and the restore
/// says <c>leftAsItWas</c>. Nothing of the course is deleted until every move
/// is made. The course folder itself never moves: it is Obsidian's vault.
/// </summary>
public static class RestoreSwap
{
    public const string RestoringName = "restoring";
    public const string UnpackName = "backup";
    public const string AsideName = "as-it-was";
    public const string SettingsFileName = "course_config.json";

    /// <summary>The mac's <c>newcomersName</c>: the staging folder's folder for newcomers found where an original goes back, said nowhere a teacher reads.</summary>
    internal const string NewcomersName = "made while the restore was unfinished";

    /// <summary>The mac's <c>recordName</c>.</summary>
    private const string RecordName = RestoreRecord.FileName;

    /// <summary>
    /// The top-level names a restore never moves (<c>keptInPlace</c>): the
    /// names a backup leaves out, without <c>.merged_output</c>, as the mac
    /// derives them (<c>WholeCourseRestore.keptInPlace</c>). A top-level
    /// <c>.git</c> is among them, so a restore never deletes a course's
    /// history (Russell, 2026-11-14, #909).
    /// </summary>
    public static IReadOnlyList<string> KeptInPlace { get; } =
        CourseArchiver.ExcludedFromArchives.Where(name => name != ".merged_output").ToArray();

    /// <summary>One planned rename, both ends relative to <c>courses\</c> with <c>/</c>; <paramref name="Out"/> when the course's own item goes aside.</summary>
    public sealed record Move(
        [property: JsonPropertyName("from")] string From,
        [property: JsonPropertyName("to")] string To,
        [property: JsonPropertyName("out")] bool Out);

    /// <summary>The two kinds of rename, absolute paths, so a test can make one fail.</summary>
    public sealed record Hooks(Action<string, string> Move, Action<string, string> MoveBack)
    {
        public static readonly Hooks Real = new(CourseRestorer.MoveEntry, CourseRestorer.MoveEntry);

        /// <summary>A test's look at each step as it is reached (the mac's <c>hooks.step</c>): <c>record &lt;phase&gt;</c> before each record is written, <c>unpack</c> before the unpack, <c>keep</c> before a stopped restore keeps its set-aside copy.</summary>
        public Action<string>? Reached { get; init; }

        /// <summary>A test's look at each file flushed past the disk's cache: each record's temporary, and the archive made first.</summary>
        public Action<string>? Flushed { get; init; }

        /// <summary>A test's seam at the moment just before the first move, after the reference lock is taken off and the built sites thrown away (the mac's <c>context.justBeforeTheSwap</c>); null in the app.</summary>
        public Action? JustBeforeTheSwap { get; init; }

        /// <summary>
        /// The refusal asked immediately before the <c>swapping</c> record
        /// (sequence 13, the mac's <c>context.beforeTheSwap</c>), given this
        /// restore's own staging folder: after the archive's flush, before the
        /// arrival is decided. A throw refuses the restore: the staging goes and
        /// nothing has moved. The app passes the refusal; null asks nothing.
        /// </summary>
        public Action<string>? BeforeTheSwap { get; init; }

        /// <summary>
        /// #949 S4a (the mac's <c>context.checkPayload</c>): the unpacked
        /// course, its settings read, before its pictures are put back. An
        /// Undo's own restore lays what the archive left out and Plantoir's
        /// add-ons over it here; a throw moves nothing.
        /// </summary>
        public Action<string>? CheckPayload { get; init; }

        /// <summary>
        /// #949 S4b (the mac's <c>context.journalStepAtTheSwap</c>): Restore
        /// from Backup's one step, begun once the payload is unpacked, checked,
        /// its pictures in and the third refusal asked, given the unpacked
        /// course and whether this is an arrival, before the <c>swapping</c>
        /// record, which carries what it returns (the step, or null for none).
        /// A throw refuses the restore: the staging goes and nothing has moved.
        /// </summary>
        public Func<string, bool, string?>? BeginTheStep { get; init; }

        /// <summary>A test's look at the unpack, after each entry of the backup is written (its count); null in the app.</summary>
        public Action<int>? UnpackedAnEntry { get; init; }

        /// <summary>A test's look at the moment after <c>done</c>, before the old copy is kept or removed (the mac's <c>keep the old copy</c> step); null in the app.</summary>
        public Action? AfterDoneBeforeTheKeep { get; init; }

        /// <summary>A test's look at the moment the restore has ended and its Undo step is not yet closed (#949 S4b); null in the app.</summary>
        public Action? BeforeTheStepIsClosed { get; init; }

        /// <summary>
        /// Undo's seam (the mac's <c>context.keepingWhatWasReplaced</c>, the
        /// contract's <c>undoSeam</c>): handed the set-aside copy once, in the
        /// one finish, after what the archive may not hold has been kept and
        /// before the copy is removed; never when the copy is kept whole. Null
        /// in the app and on every door (873-8b).
        /// </summary>
        public Action<string>? KeepingWhatWasReplaced { get; init; }

        /// <summary>
        /// Runs the swap (handed in, answering whether the restore has
        /// replaced files of the course: every move made, or stopped part way
        /// with some not put back), the mac's <c>holdingTheListAcrossTheSwap</c>.
        /// Every whole-course door sets it to
        /// <see cref="Plantoir.Core.Undo.UndoRestoreSetAside.SwapHoldingTheList"/>
        /// (873-8a), which holds the Undo list's lock across it and throws
        /// <see cref="Plantoir.Core.Undo.UndoRestoreSetAside.TheListIsBusy"/>
        /// before the swap starts when the lock cannot be had. By default the
        /// swap just runs.
        /// </summary>
        public Action<Func<bool>> HoldingTheListAcrossTheSwap { get; init; } = swap => swap();
    }

    /// <summary>
    /// What one restore did when it worked (the mac's <c>Restored</c>): the
    /// moves made; whether the set-aside copy could not be removed or kept,
    /// so the staging folder stays with its <c>done</c> record for the next
    /// reading; and where what it replaced was kept, as paths inside the
    /// working folder: <see cref="KeptWhatWasReplacedAt"/> when no archive was
    /// made, <see cref="KeptWhatTheArchiveMayNotHoldAt"/> when one was (873-3b2).
    /// </summary>
    public sealed record Restored(int MovesMade, bool LeftTidyingForLater, string? KeptWhatWasReplacedAt, string? KeptWhatTheArchiveMayNotHoldAt)
    {
        /// <summary>
        /// A small backup's pictures that could be found neither in the store nor in
        /// the course's current Media, as paths inside the course (<c>Media/...</c>,
        /// in the list's order); empty for a whole zip and when every one came back
        /// (the mac's <c>picturesNotPutBack</c>, #912 W8a).
        /// </summary>
        public IReadOnlyList<string> PicturesNotPutBack { get; init; } = [];

        /// <summary>What the teacher is told of the course's materials, if anything (#1257).</summary>
        public MaterialsNews? Materials { get; init; }
    }

    /// <summary>What the steps after the commit came to (the mac's <c>Finished</c>): whether the staging folder is gone, and where what was replaced was kept.</summary>
    public sealed record Finished(bool Tidied, string? KeptWhatWasReplacedAt, string? KeptWhatTheArchiveMayNotHoldAt);

    /// <summary>
    /// A restore's hold on its course (<see cref="HoldTheCourse"/>), let go
    /// by <see cref="LetGo"/> on the thread that took it.
    /// </summary>
    public sealed class CourseHold : IDisposable
    {
        internal Mutex? Held { get; set; }

        internal CourseHold(Mutex? held) => Held = held;

        public void Dispose() => LetGo(this);
    }

    /// <summary>What the engine reports; <see cref="RestoreWholeCourseWording.Problem"/> says it.</summary>
    public abstract class Failure(string message) : Exception(message)
    {
        /// <summary>The Undo list's lock was held by another change, so nothing moved (#899 Win-36): <c>refusedForAnotherChange.restoreCourse</c>.</summary>
        public sealed class AnotherChangeIsUnderWay() : Failure(CourseRestorer.ListBusyReason);

        /// <summary>Nothing of the course changed; the reason names no staging folder.</summary>
        public sealed class LeftAsItWas(string reason, string? newcomersKeptAt = null, Refused? refused = null, bool beforeAnythingMoved = false) : Failure(reason)
        {
            public string Reason { get; } = reason;

            /// <summary>It failed before the swap (the staging folder, a record, the aside folder, the listing): no file moved (review 3a LOW 1).</summary>
            public bool BeforeAnythingMoved { get; } = beforeAnythingMoved;

            /// <summary>The course's top-level item the failed move was refused for, by a lock or a program holding it open (<see cref="WhatRefused"/>); null otherwise.</summary>
            public string? RefusedItem { get; } = refused?.Item;

            /// <summary>The course folder itself refuses changes: it is named, not the item that moved first.</summary>
            public bool CourseFolderRefuses { get; } = refused?.CourseFolder == true;

            /// <summary>The refused item is held open by another program, not locked (Windows only).</summary>
            public bool InUse { get; } = refused?.InUse == true;

            public string? LockedItem => InUse ? null : RefusedItem;

            public string? InUseItem => InUse ? RefusedItem : null;

            /// <summary>Where newcomers found where an original went back were kept, a path inside the working folder; null when there were none.</summary>
            public string? NewcomersKeptAt { get; } = newcomersKeptAt;
        }

        /// <summary>
        /// The way back did not finish: the course may be a mix. Nothing was
        /// deleted: the set-aside copy (and any newcomers) are kept at
        /// <paramref name="keptAt"/>, a path inside the working folder.
        /// </summary>
        public sealed class StoppedPartWay(string keptAt, bool holdsSomethingToOpen) : Failure("the restore stopped part way")
        {
            public string KeptAt { get; } = keptAt;
            public bool HoldsSomethingToOpen { get; } = holdsSomethingToOpen;
        }

        /// <summary>Another restore of the course on this computer holds it: refused before anything was written (<c>faultCases</c> 18).</summary>
        public sealed class AnotherRestoreUnderWay() : Failure("another restore of the course holds it");

        /// <summary>The backup could not be used; nothing of the course was touched.</summary>
        public sealed class Unreadable(string reason) : Failure(reason) { public string Reason { get; } = reason; }

        /// <summary>The disk ran out of room while the backup was unpacked (<c>diskFullCases</c>); nothing of the course was touched.</summary>
        public sealed class NoSpace() : Failure("the disk ran out of room while the backup was opened");
    }

    /// <summary>Thrown by <see cref="Swap"/>: how many moves were made, the one that failed, and why.</summary>
    public sealed class SwapStopped(int made, Move? failed, Exception error) : Exception(error.Message, error)
    {
        public int Made { get; } = made;

        /// <summary>The move that failed; null for a stop just before the first move (<see cref="JustBeforeTheSwap"/>).</summary>
        public Move? Failed { get; } = failed;
    }

    /// <summary>What refused a forward move (<see cref="WhatRefused"/>): the course's top-level item, whether the course folder itself refuses changes, and whether a program holds the item open.</summary>
    public sealed record Refused(string Item, bool CourseFolder, bool InUse);

    /// <summary>What the way back came to (the mac's <c>WayBack</c>): whether every file is back, and the newcomers kept, as paths inside the course.</summary>
    public sealed record WayBackResult(bool EveryFileIsBack, IReadOnlyList<string> Newcomers);

    // ---- The kept folders' names (keptFolders.names)

    /// <summary><c>keptFolders.names.stoppedPartWay</c>: a stop's kept folder.</summary>
    public static string StoppedRestoreName(string courseCode) => $"{courseCode} before a restore";

    /// <summary><c>keptFolders.names.newcomers</c>: the newcomers' kept folder.</summary>
    public static string NewcomersKeptName(string courseCode) => $"{courseCode} made while a restore was unfinished";

    /// <summary>
    /// <c>keptFolders.names.keptWhatWasReplaced</c> (the mac's
    /// <c>keptBeforeRestoringAgainName</c>): what was in a course folder no
    /// archive was made of, kept whole. A name of its own, so it is never
    /// taken for a stop's kept folder.
    /// </summary>
    public static string KeptBeforeRestoringAgainName(string courseCode) => $"{courseCode} as it was before restoring again";

    /// <summary><c>keptFolders.names.notInTheArchive</c> (the mac's <c>notInTheArchiveName</c>): the files of the set-aside copy the archive made first may not hold.</summary>
    public static string NotInTheArchiveName(string courseCode) => $"{courseCode} not in the archive";

    // ---- What the archive made first holds (keptFolders.notInTheArchive)

    /// <summary><c>keptFolders.leftOutNamesKeptAtAnyDepth</c> (the mac's 559): names a backup leaves out that a restore keeps wherever below the course's top it finds them.</summary>
    public static IReadOnlyList<string> LeftOutNamesKeptAtAnyDepth { get; } = ["node_modules", ".git", "dist", "build", "out"];

    /// <summary><c>keptFolders.leftOutNamesMadeAgain</c> (the mac's 566): the other names a backup leaves out, made again, so removed with the set-aside copy and never kept. With <see cref="LeftOutNamesKeptAtAnyDepth"/> they are <see cref="CourseArchiver.ExcludedFromArchives"/>.</summary>
    public static IReadOnlyList<string> LeftOutNamesMadeAgain { get; } = [".merged_output", ".quartz-cache", ".cache", "__pycache__", ".DS_Store"];

    /// <summary>The mac's <c>zipTimeRoundingSeconds</c>: a zip stores a time to the even second, so a file the listing holds has a recorded time within this of its own.</summary>
    public const double ZipTimeRoundingSeconds = 2;

    /// <summary>One file a zip holds, as its central directory lists it (the mac's <c>ArchiveEntry</c>): its uncompressed size and the time the zip recorded, UTC.</summary>
    public sealed record ArchiveEntry(long Size, DateTime? RecordedUtc);

    /// <summary>
    /// What a zip holds, read from its central directory alone (the mac's
    /// <c>ArchiveListing</c>; <see cref="ZipFile.OpenRead"/> and
    /// <see cref="ZipArchive.Entries"/>, nothing unpacked): every file by its
    /// path inside the course, the zip's first path part (the course folder)
    /// taken off, with its uncompressed size and recorded time, and every
    /// folder those paths pass through. Paths are compared in Unicode's
    /// composed form, since a zip keeps a name as the disk gave it.
    /// </summary>
    public sealed class ArchiveListing
    {
        private readonly Dictionary<string, ArchiveEntry> _files = new(StringComparer.Ordinal);
        private readonly HashSet<string> _folders = new(StringComparer.Ordinal);

        /// <summary>The materials beside the course (#1257): not in the course, and unpacked with it.</summary>
        private long _materialsBytes;

        /// <summary>The zip's uncompressed total, every file it lists (<c>unpackedBytes</c> in <c>spaceCases</c>).</summary>
        public long UncompressedBytes
        {
            get
            {
                long total = _materialsBytes;
                foreach (var entry in _files.Values) total += entry.Size;
                return total;
            }
        }

        /// <summary>The entry for a path inside the course (<c>/</c> between parts), or null.</summary>
        public ArchiveEntry? FileAt(string inside) =>
            _files.TryGetValue(inside.Normalize(NormalizationForm.FormC), out var entry) ? entry : null;

        /// <summary>Whether anything at all is listed at this path: a file, or a folder (since #949 S2 a Windows archive lists every folder, empty ones too).</summary>
        public bool HoldsAnything(string inside)
        {
            string key = inside.Normalize(NormalizationForm.FormC);
            return _files.ContainsKey(key) || _folders.Contains(key);
        }

        /// <summary>
        /// The listing of the zip at <paramref name="zipPath"/>, or null when it
        /// cannot be read (missing, cut short, not a zip): then nothing is
        /// known to be in it. A zip records local time to the even second;
        /// <see cref="ZipArchiveEntry.LastWriteTime"/> reads it with this
        /// computer's offset, kept here in UTC.
        /// </summary>
        public static ArchiveListing? Read(string zipPath)
        {
            try
            {
                var listing = new ArchiveListing();
                using var archive = ZipFile.OpenRead(zipPath);
                foreach (var entry in archive.Entries)
                {
                    string name = entry.FullName.Replace('\\', '/');
                    int first = name.IndexOf('/');
                    if (first < 0) continue; // nothing inside the course folder
                    if (MaterialsInAZip.IsAmongThem(name))
                    {
                        listing._materialsBytes += entry.Length;
                        continue;
                    }
                    string inside = name[(first + 1)..].Normalize(NormalizationForm.FormC);
                    bool isAFolder = inside.EndsWith('/');
                    inside = inside.TrimEnd('/');
                    if (inside.Length == 0) continue;
                    if (isAFolder) listing._folders.Add(inside);
                    else listing._files[inside] = new ArchiveEntry(entry.Length, entry.LastWriteTime.UtcDateTime);
                    for (int slash = inside.LastIndexOf('/'); slash > 0; slash = inside.LastIndexOf('/', slash - 1))
                        listing._folders.Add(inside[..slash]);
                }
                return listing;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Whether the archive made first holds this file of the set-aside copy
    /// as it is now (the mac's <c>heldByTheArchive</c>): its listing carries
    /// the path with the same size, the time the zip recorded is within
    /// <see cref="ZipTimeRoundingSeconds"/> of the file's last write time, and
    /// neither the file's creation nor its last write time is at or after
    /// <paramref name="archiveBegan"/>. Decided by what the archive HOLDS,
    /// never by a clock alone: a file moved, copied or dragged in after the
    /// zip read the folder keeps its old times but is not in the listing.
    /// Times compared in UTC.
    /// </summary>
    internal static bool HeldByTheArchive(string inside, FileInfo file, ArchiveListing? listing, DateTime? archiveBegan)
    {
        if (listing?.FileAt(inside) is not { } entry) return false;
        if (file.Length != entry.Size) return false;
        DateTime changed = file.LastWriteTimeUtc;
        if (entry.RecordedUtc is not { } recorded || Math.Abs((recorded - changed).TotalSeconds) > ZipTimeRoundingSeconds) return false;
        if (archiveBegan is { } began)
        {
            DateTime made = file.CreationTimeUtc;
            if (made >= began || changed >= began) return false;
        }
        return true;
    }

    /// <summary>Whether a name is one a backup leaves out that a restore keeps wherever below the course's top it finds it (the mac's <c>isLeftOutAndKeptAtAnyDepth</c>; Russell's ruling of 2026-11-25 on #909 and #911).</summary>
    internal static bool IsLeftOutAndKeptAtAnyDepth(string name) => LeftOutNamesKeptAtAnyDepth.Contains(name);

    /// <summary>What a walk of the set-aside copy sees of each entry (<see cref="FileSystemInfo"/> attributes); a test may skip more.</summary>
    private static readonly EnumerationOptions EveryEntry = new()
    {
        AttributesToSkip = 0, IgnoreInaccessible = false, RecurseSubdirectories = false, ReturnSpecialDirectories = false,
    };

    /// <summary>
    /// What of the set-aside copy <paramref name="aside"/> the archive may not
    /// hold, as paths inside the course with <c>/</c> (the mac's
    /// <c>keepWhatTheArchiveMayNotHold</c>'s walk). A link or junction is
    /// never followed (<see cref="UndoLinks.Look(string)"/>, the one
    /// "is this a link?"): one the listing does not hold is picked as the
    /// link, its target never touched. A name in
    /// <see cref="LeftOutNamesKeptAtAnyDepth"/> is picked whole and not looked
    /// inside; a name in <see cref="LeftOutNamesMadeAgain"/>, or a path at or
    /// inside a <paramref name="leftOutOnPurpose"/> folder
    /// (<see cref="UndoOp.PartInside"/>), is passed over: it goes with
    /// the copy. Every other file, hidden ones included, is picked unless
    /// <see cref="HeldByTheArchive"/>. With no listing every file is picked.
    /// </summary>
    internal static List<string> WhatTheArchiveMayNotHold(string aside, ArchiveListing? listing, DateTime? archiveBegan, IReadOnlyList<string> leftOutOnPurpose) =>
        Walk(aside, "", listing, archiveBegan, leftOutOnPurpose, leftOutNamesOnly: false);

    /// <summary>
    /// The items of <paramref name="folder"/>, at any depth, its own top
    /// included, named in <see cref="LeftOutNamesKeptAtAnyDepth"/>, as paths
    /// inside the set-aside copy (<paramref name="insideTheCopy"/> is the
    /// folder's own path there, such as <c>section2</c>), by the same walk
    /// (the mac's <c>leftOutItemsKeptAtAnyDepth</c>; for the one-section
    /// restores, 873-3c): each picked whole and not looked inside; a link
    /// never followed, so a <c>.git</c> in its target is never touched.
    /// </summary>
    internal static List<string> LeftOutItemsKeptAtAnyDepth(string folder, string insideTheCopy) =>
        Walk(folder, insideTheCopy, listing: null, archiveBegan: null, leftOutOnPurpose: [], leftOutNamesOnly: true);

    /// <summary>The one walk of a set-aside copy: with <paramref name="leftOutNamesOnly"/> it picks the left-out names alone, otherwise also what the archive may not hold.</summary>
    private static List<string> Walk(string start, string startInside, ArchiveListing? listing, DateTime? archiveBegan,
                                     IReadOnlyList<string> leftOutOnPurpose, bool leftOutNamesOnly)
    {
        var picked = new List<string>();
        var pending = new Stack<(string Folder, string Inside)>();
        pending.Push((start, startInside));
        while (pending.Count > 0)
        {
            var (folder, folderInside) = pending.Pop();
            FileSystemInfo[] entries;
            // A folder that cannot be listed is passed over, as the mac's walk passes it over (parked: 873-3b2's notes).
            try { entries = new DirectoryInfo(folder).GetFileSystemInfos("*", EveryEntry); }
            catch (Exception) { continue; }
            Array.Sort(entries, (one, other) => string.CompareOrdinal(one.Name, other.Name));
            foreach (var entry in entries)
            {
                string inside = folderInside.Length == 0 ? entry.Name : folderInside + "/" + entry.Name;
                if (IsLeftOutAndKeptAtAnyDepth(entry.Name))
                {
                    picked.Add(inside);
                    continue;
                }
                if (LeftOutNamesMadeAgain.Contains(entry.Name) || IsInsideAny(inside, leftOutOnPurpose)) continue;
                if (UndoLinks.Look(entry.FullName) == UndoLinks.What.Link)
                {
                    // An archive never holds a link (CourseArchiver skips a linked folder): kept as the link unless listed.
                    if (!leftOutNamesOnly && listing?.HoldsAnything(inside) != true) picked.Add(inside);
                    continue;
                }
                if (entry is DirectoryInfo)
                {
                    pending.Push((entry.FullName, inside));
                    continue;
                }
                if (leftOutNamesOnly) continue;
                if (!HeldByTheArchive(inside, (FileInfo)entry, listing, archiveBegan)) picked.Add(inside);
            }
        }
        return picked;
    }

    /// <summary>Whether a path inside the course is one of <paramref name="folders"/> or inside one, by the one comparison (<see cref="UndoOp.PartInside"/>).</summary>
    private static bool IsInsideAny(string inside, IReadOnlyList<string> folders)
    {
        foreach (string folder in folders)
            if (UndoOp.PartInside(folder, inside) is not null) return true;
        return false;
    }

    /// <summary>
    /// Moves each of <paramref name="picked"/> (paths inside the set-aside
    /// copy <paramref name="aside"/>, which are paths inside the course) by a
    /// rename on the courses' volume to the same path inside a new folder
    /// <c>courses\_backups\&lt;CODE&gt;\&lt;CODE&gt; not in the archive &lt;stamp&gt;</c>
    /// (then <c> (2)</c> and on), never over anything (the mac's
    /// <c>keepInANotInTheArchiveFolderSayingWhich</c>; 3c names what moved).
    /// Returns where, inside the working folder, or null when nothing was
    /// picked or nothing reached it; whether everything moved, so the copy
    /// may be removed; and which moved, in their order. Nothing picked: no
    /// folder made.
    /// </summary>
    internal static (string? KeptAt, bool EverythingMoved, List<string> Moved) KeepInANotInTheArchiveFolderSayingWhich(
        IReadOnlyList<string> picked, string aside, string courseCode, string courses, string stamp)
    {
        var moved = new List<string>();
        if (picked.Count == 0) return (null, true, moved);
        string? folder = UnusedPlaceInTheBackupsFolder(courseCode, NotInTheArchiveName(courseCode), courses, stamp);
        if (folder is null) return (null, false, moved);
        try { Directory.CreateDirectory(folder); }
        catch (Exception) { return (null, false, moved); }
        bool everythingMoved = true;
        foreach (string inside in picked)
        {
            string destination = Absolute(inside, folder);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                CourseRestorer.MoveEntry(Absolute(inside, aside), destination);
                moved.Add(inside);
            }
            catch (Exception)
            {
                everythingMoved = false;
            }
        }
        // A folder nothing reached is never named: the files are still in the copy, which is kept.
        if (moved.Count == 0) return (null, false, moved);
        return (InsideTheWorkingFolder(folder, courses), everythingMoved, moved);
    }

    /// <summary><see cref="KeepInANotInTheArchiveFolderSayingWhich"/> without which moved (the mac's <c>keepInANotInTheArchiveFolder</c>).</summary>
    internal static (string? KeptAt, bool EverythingMoved) KeepInANotInTheArchiveFolder(
        IReadOnlyList<string> picked, string aside, string courseCode, string courses, string stamp)
    {
        var kept = KeepInANotInTheArchiveFolderSayingWhich(picked, aside, courseCode, courses, stamp);
        return (kept.KeptAt, kept.EverythingMoved);
    }

    /// <summary>The archive a record names, in the course's backups folder where <see cref="CourseArchiver"/> writes it (the mac's <c>archiveNamed</c>), or null.</summary>
    internal static string? ArchiveNamed(RestoreRecord record, string courses) =>
        record.Archive is { Length: > 0 } name
            ? Path.Combine(CourseArchiver.BackupsDirectory(courses, record.Course), Path.GetFileName(name))
            : null;

    // ---- One restore

    /// <summary>
    /// Restores a whole course from a backup or archive zip. When
    /// <paramref name="courseCode"/>'s folder is not there, this is an
    /// ARRIVAL: one move of the whole unpacked folder into place.
    /// </summary>
    public static Restored Restore(string zipPath, string courseCode, string coursesDirectory, Hooks hooks,
        string? archivedFirst = null, bool fromArchived = false, DateTime? archiveBegan = null, string? journalStep = null)
    {
        string courses = Path.GetFullPath(coursesDirectory);
        // Held before anything is written, so a restore that loses writes nothing (sequence step 6, the mac's
        // holdTheCourse); let go however this ends, on this thread (the engine is synchronous).
        using var hold = HoldTheCourse(courseCode, courses) ?? throw new Failure.AnotherRestoreUnderWay();
        string course = Path.Combine(courses, courseCode);
        string staging = Path.Combine(courses, ".internal", RestoringName, Guid.NewGuid().ToString("D").ToUpperInvariant());
        var moves = new List<Move>();
        var record = new RestoreRecord
        {
            Course = courseCode,
            Backup = Path.GetFileName(zipPath),
            From = fromArchived ? "archived" : "backups",
            Archive = archivedFirst is null ? null : Path.GetFileName(archivedFirst),
            Phase = RestoreRecord.Unpacking,
            Computer = ThisComputer.Id,
            Owner = Assist.WorkLease.LeaseBody(withStart: true),
            // The Undo step this restore is (#949 S4a, replaceContents: <computer id>-<seq>); null for a teacher's own.
            JournalStep = journalStep,
        };
        if (archivedFirst is not null)
        {
            // Sequence 7: when the archive began, rounded DOWN, and what it left out on purpose, by the
            // archive's own rule (CourseArchiver.PlantoirAddOnsIn), so this restore and a settle judge alike.
            if (archiveBegan is { } began) record.ArchiveBegan = RestoreRecord.MomentTextRoundedDown(began);
            var leftOut = CourseArchiver.PlantoirAddOnsIn(Path.Combine(courses, courseCode));
            if (leftOut.Count > 0) record.LeftOutOnPurpose = leftOut;
        }
        // A small backup's pictures (#912 W8a, the mac's 785b-6a): the store's shared lock is taken when
        // they are searched for and let go in the ONE finally below, whether the restore returns or throws,
        // so no sweep runs through the swap, its commit and its finish (the mac's one defer).
        SharedMediaRestore? mediaRestore = null;
        IReadOnlyList<string> picturesNotPutBack = [];
        try
        {
            try
            {
                Directory.CreateDirectory(staging); // the staging folder, made under the hold
                WriteRecord(record, staging, hooks); // unpacking, before the unpack
                hooks.Reached?.Invoke("unpack");
                string unpacked = Path.Combine(staging, UnpackName);
                string payload = UnpackBesideTheCourses(zipPath, courseCode, unpacked, hooks.UnpackedAnEntry);
                // A backup of a different course is refused before anything of the course moves (#912 n1aw).
                CourseRestorer.RefuseADifferentCourse(payload, courseCode);
                ReadTheSettings(payload);
                hooks.CheckPayload?.Invoke(payload);
                // A small backup's Media back into the unpacked copy, before anything of the course moves (the
                // mac's RestoreSwap 1114 to 1115). A whole zip carries no marker: the store is never asked. None
                // found: nothing is filled, the marker stays and the guard refuses with nothing moved. Some
                // missing: the restore goes ahead with every picture found. The pictures' sources are paths in
                // the course as it is now, so this must run before the course is swapped out.
                hooks.Reached?.Invoke("media");
                picturesNotPutBack = new SharedMediaStore(courses).PutPicturesBack(unpacked, payload,
                    Directory.Exists(course) ? course : null, record.Backup,
                    (SharedMediaRestore holding) => mediaRestore = holding);
                SharedMediaStore.RefuseUnlessItsMediaWasPutBack(unpacked, record.Backup);
                // The archive made first is on the disk before the first move (sequence step 12). A flush that
                // fails is no refusal: the archive was written and closed whole, and only its place in the
                // disk's own cache is in question.
                if (archivedFirst is not null) FlushTheArchive(archivedFirst, hooks);
                // The refusal's third ask (sequence 13, the mac's context.beforeTheSwap): after the flush, before the
                // arrival is decided and the swapping record written. A throw goes to the catch below: the staging goes.
                hooks.BeforeTheSwap?.Invoke(staging);

                // Whether this is an arrival, and so whether the set-aside copy is the only copy of what was in the
                // folder, is decided HERE, under the hold, in the step that plans the moves it acts on (the mac's
                // round-three review: decided by the door a moment earlier, a folder made in that gap had its one page
                // removed). No archive and a course folder that is there: the copy is kept whole (keptFolders).
                bool isAnArrival = !Directory.Exists(course);
                if (hooks.BeginTheStep is { } beginTheStep) record.JournalStep = beginTheStep(payload, isAnArrival) ?? record.JournalStep;
                if (archivedFirst is null && !isAnArrival) record.KeepsWhatWasReplaced = true;
                if (isAnArrival)
                {
                    moves.Add(new Move(Relative(payload, courses), Relative(course, courses), Out: false));
                }
                else
                {
                    string aside = Path.Combine(staging, AsideName);
                    Directory.CreateDirectory(aside);
                    moves = PlanCourseSwap(course, payload, aside, courses, KeptInPlace);
                }
                record.Phase = RestoreRecord.Swapping;
                record.Moves = moves;
                record.WrittenAfter = WrittenAfterMoment(DateTime.UtcNow, zipPath);
                // A failure to write it: nothing has moved, the staging goes, and the error is the restore's.
                WriteRecord(record, staging, hooks); // swapping, every move listed, before the first move
            }
            catch (DiskFilledWhileUnpacking)
            {
                // The unpack's own full-disk error, the fallback the space check leaves (spaceWhy): nothing has moved.
                RemoveStaging(staging);
                throw new Failure.NoSpace();
            }
            catch (Exception error) when (error is not Failure && error is not CourseRestorer.RestoreException && error is not SharedMediaProblem)
            {
                // Before the swap (making the staging folder, either record, the aside folder, listing the course):
                // nothing has moved, so the course is as it was, said by the contract's sentence, never raw (sequence).
                RemoveStaging(staging);
                throw new Failure.LeftAsItWas(ReasonWithoutStagingPaths(error), beforeAnythingMoved: true);
            }
            catch
            {
                // A Failure (the settings unreadable), the unpack's unreadable archive, a refusal, or the pictures'
                // own problem (its contract sentence, never "left as it was"): each keeps its kind.
                RemoveStaging(staging);
                throw;
            }
            Restored restored = SwapWithItsWayBack(moves, courses, courseCode, staging, hooks, record, archivedFirst);
            return restored with { PicturesNotPutBack = picturesNotPutBack };
        }
        finally
        {
            mediaRestore?.End();
        }
    }

    /// <summary>
    /// The record of this restore, at its phase, written durably into the
    /// staging folder (<see cref="RestoreRecord.Write"/>) before the step it
    /// names, stamped with the moment it is written.
    /// </summary>
    private static void WriteRecord(RestoreRecord record, string staging, Hooks hooks)
    {
        hooks.Reached?.Invoke("record " + record.Phase);
        record.WrittenAt = RestoreRecord.MomentText(DateTime.UtcNow);
        RestoreRecord.Write(record, staging, hooks.Flushed);
    }

    private static void FlushTheArchive(string archive, Hooks hooks)
    {
        try { RestoreRecord.Flush(archive, hooks.Flushed); }
        catch (Exception) { /* no refusal: see the caller */ }
    }

    /// <summary>
    /// The swap and, when it stops, its way back, as ONE call (873-8 runs it
    /// inside the Undo list's lock). Just before the first move (sequence
    /// 16), inside the stop's reach, a course kept for reference is unlocked
    /// and the built sites are thrown away: a throw there is a stop with no
    /// move made (review 1, LOW 6). After every move,
    /// <see cref="FinishAfterTheCommit"/>. A way back that puts every file
    /// back says <c>leftAsItWas</c>, with where newcomers were kept; one that
    /// does not keeps the set-aside copy and says <c>stoppedPartWay</c>.
    /// </summary>
    internal static Restored SwapWithItsWayBack(IReadOnlyList<Move> moves, string courses, string courseCode, string staging, Hooks hooks, RestoreRecord record,
        string? archivedFirst = null)
    {
        string course = Path.Combine(courses, courseCode);
        // The swap and, when it stops, its way back run together inside the hook, so the steps in flight are
        // set aside only once it is known the course's files were replaced (873-8a, the mac's M1); JustBeforeTheSwap
        // is inside too, so a restore refused for a busy list has done nothing at all (the mac's review 2, L3).
        SwapStopped? stoppedBy = null;
        WayBackResult? back = null;
        Refused? refused = null;
        Exception? otherError = null;
        try
        {
            hooks.HoldingTheListAcrossTheSwap(() =>
            {
                try
                {
                    JustBeforeTheSwap(course, courses, courseCode, hooks);
                    Swap(moves, courses, hooks);
                    // Every move was made: the restore has happened. A record that cannot say so stays swapping.
                    record.Phase = RestoreRecord.Done;
                    try { WriteRecord(record, staging, hooks); } catch (Exception) { }
                    return true;
                }
                catch (SwapStopped stopped)
                {
                    stoppedBy = stopped;
                    try
                    {
                        back = WayBack(moves, courses, course, Path.Combine(staging, NewcomersName), hooks);
                        // Read before the reference lock is put back, so Plantoir's own lock is never taken for the teacher's (review 1, LOW 3).
                        if (back.EveryFileIsBack) refused = WhatRefused(stopped, course, courses);
                    }
                    catch (Exception error)
                    {
                        // The course as it stands is unknown, so nothing is set aside for it.
                        otherError = error;
                        return false;
                    }
                    finally { CourseRestorer.LockAgainIfKeptForReference(course); }
                    return !back!.EveryFileIsBack;
                }
                catch (Exception error)
                {
                    otherError = error;
                    return false;
                }
            });
        }
        catch (Plantoir.Core.Undo.UndoRestoreSetAside.TheListIsBusy)
        {
            // The list is held by another change: nothing moved, said as another
            // change still being made (#899 Win-36, Round 15 rulings 2 and 3).
            RemoveStaging(staging);
            throw new Failure.AnotherChangeIsUnderWay();
        }
        if (otherError is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(otherError).Throw();
        if (stoppedBy is not null && back is not null)
        {
            string stamp = DateTime.Now.ToString(ArchivedItem.StampFormat, System.Globalization.CultureInfo.InvariantCulture);
            // What was written into the backup's items while they were in the course goes with the newcomers,
            // never with the staging folder (keptFolders.writtenIntoTheBackupsItems).
            bool everyWrittenFileIsOut = KeepWhatWasWrittenIntoTheBackupsItems(moves, WrittenAfterMoment(record), course, courses,
                Path.Combine(staging, NewcomersName));
            if (back.EveryFileIsBack)
            {
                string? kept = null;
                // Otherwise the staging folder stays with its swapping record, and the next reading puts the rest out.
                if (everyWrittenFileIsOut)
                {
                    kept = KeepNewcomers(staging, courseCode, courses, stamp);
                    if (kept is null) RemoveStaging(staging);
                }
                // Decided once, after a way back that put every file back (the mac's lockedItemName and folderRefusesChanges).
                throw new Failure.LeftAsItWas(ReasonWithoutStagingPaths(stoppedBy.InnerException!), kept, refused);
            }
            // Said before the set-aside copy is kept; a failure to write it changes nothing that is kept.
            record.Phase = RestoreRecord.Stopped;
            try { WriteRecord(record, staging, hooks); } catch (Exception) { }
            hooks.Reached?.Invoke("keep");
            var keptAside = KeepTheSetAside(staging, courseCode, courses, stamp, mayRemoveWhatIsLeft: everyWrittenFileIsOut);
            throw new Failure.StoppedPartWay(keptAside.Path, keptAside.HoldsSomethingToOpen);
        }
        var finished = FinishAfterTheCommit(staging, record, courses, hooks, archivedFirst);
        return new Restored(moves.Count, LeftTidyingForLater: !finished.Tidied, finished.KeptWhatWasReplacedAt, finished.KeptWhatTheArchiveMayNotHoldAt);
    }

    /// <summary>
    /// Sequence 16: a course kept for reference unlocked, the built sites
    /// thrown away, then a test's seam. Inside the swap's <c>try</c>: a throw
    /// here is a stop with no move made, so the way back (nothing to move),
    /// the relock and the staging folder's removal all follow (the mac's
    /// <c>justBeforeTheSwap</c> runs inside too).
    /// </summary>
    private static void JustBeforeTheSwap(string course, string courses, string courseCode, Hooks hooks)
    {
        try
        {
            if (Directory.Exists(course)) ReferenceLock.Unlock(course);
            CourseArchiver.DiscardBuiltSites(courses, courseCode);
            hooks.JustBeforeTheSwap?.Invoke();
        }
        catch (Exception error)
        {
            throw new SwapStopped(0, null, error);
        }
    }

    /// <summary>
    /// What is left once the restore has happened (sequence 19 to 21, the
    /// mac's <c>finishAfterTheCommit</c>), by the restore itself and by the
    /// settle of a <c>done</c> record (873-4c), so it reads only the record
    /// and the disk: the unit-word rename record cleared and the course locked
    /// again if kept for reference; then, when the record keeps what was
    /// replaced, the set-aside copy moved whole to
    /// <c>courses\_backups\&lt;CODE&gt;\&lt;CODE&gt; as it was before restoring again &lt;stamp&gt;</c>;
    /// otherwise every file of it the archive made first does not hold, and
    /// every name backups leave out below the top, moved to
    /// <c>&lt;CODE&gt; not in the archive &lt;stamp&gt;</c> at its path inside the
    /// course (<see cref="WhatTheArchiveMayNotHold"/>, the listing of
    /// <paramref name="liveArchive"/> or of the archive the record names);
    /// then the copy removed and the staging folder.
    ///
    /// <para><b>Nothing is removed that is not known to be somewhere else.</b>
    /// A keep that fails removes nothing: the result is not tidied, and the
    /// copy and its <c>done</c> record stay in the staging folder for the next
    /// reading (the mac's fix review I-a).</para>
    /// </summary>
    internal static Finished FinishAfterTheCommit(string staging, RestoreRecord record, string courses, Hooks hooks, string? liveArchive = null)
    {
        string course = Path.Combine(courses, record.Course);
        // A restored course no longer holds what a stopped rename of its word for a unit was part way through (#158).
        UnitWordRenamer.ClearRenameRecord(course);
        CourseRestorer.LockAgainIfKeptForReference(course);
        string aside = Path.Combine(staging, AsideName);
        string? keptAt = null;
        string? notInTheArchiveAt = null;
        if (ItemExists(aside))
        {
            hooks.AfterDoneBeforeTheKeep?.Invoke();
            string stamp = DateTime.Now.ToString(ArchivedItem.StampFormat, System.Globalization.CultureInfo.InvariantCulture);
            if (record.KeepsWhatWasReplaced == true)
            {
                string? kept = MoveToTheBackupsFolder(aside, record.Course, KeptBeforeRestoringAgainName(record.Course), courses, stamp);
                // A keep that fails removes nothing: the copy and the done record stay for the next reading.
                if (kept is null) return new Finished(Tidied: false, KeptWhatWasReplacedAt: null, KeptWhatTheArchiveMayNotHoldAt: null);
                keptAt = InsideTheWorkingFolder(kept, courses);
            }
            else
            {
                // What the archive HOLDS, read from its own listing: the live restore's archive, or the one the
                // record names for a settle (873-4c). No archive, or one that does not read: every file is kept.
                string? archive = liveArchive ?? ArchiveNamed(record, courses);
                ArchiveListing? listing = archive is null ? null : ArchiveListing.Read(archive);
                DateTime? began = record.ArchiveBegan is { } text ? RestoreRecord.ParsedMoment(text) : null;
                var picked = WhatTheArchiveMayNotHold(aside, listing, began, record.LeftOutOnPurpose ?? []);
                var gathered = KeepInANotInTheArchiveFolder(picked, aside, record.Course, courses, stamp);
                notInTheArchiveAt = gathered.KeptAt;
                // Nothing of the copy is removed while anything picked is still in it.
                if (!gathered.EverythingMoved)
                    return new Finished(Tidied: false, KeptWhatWasReplacedAt: null, KeptWhatTheArchiveMayNotHoldAt: notInTheArchiveAt);
                // Undo's seam has the copy before it goes (873-8b, the contract's undoSeam): never on the branch that
                // keeps it whole, and every door passes none.
                hooks.KeepingWhatWasReplaced?.Invoke(aside);
            }
        }
        if (ItemExists(aside) && !RemoveUnlocking(aside))
            return new Finished(Tidied: false, KeptWhatWasReplacedAt: keptAt, KeptWhatTheArchiveMayNotHoldAt: notInTheArchiveAt);
        RemoveStaging(staging);
        return new Finished(Tidied: !ItemExists(staging), KeptWhatWasReplacedAt: keptAt, KeptWhatTheArchiveMayNotHoldAt: notInTheArchiveAt);
    }

    // ---- Holding the course

    /// <summary>
    /// Holds the course for one restore against another restore of it on this
    /// computer (sequence step 6). Returns null when another restore holds it.
    /// </summary>
    ///
    /// <para>A named mutex, <c>Local\Plantoir-restore-</c> and the hex
    /// SHA-256 of the full path of <c>courses\_backups\&lt;CODE&gt;</c>
    /// lower-cased (one spelling for every copy of the app on this computer),
    /// taken with no wait. One held by another thread or process is
    /// <c>heldByAnotherRestore</c>; an abandoned one (its holder died) is
    /// taken, as the mac's <c>flock</c> is let go when its process ends.
    /// Windows has no <c>flock</c> on a folder. Rejected: a lock FILE (litter
    /// in a folder a teacher sees and OneDrive syncs; the mac rejected one in
    /// <c>restoring\</c> for a removal race), a new lease kind (a contract
    /// row nobody has ruled), and <see cref="CourseActivity.BeginRestore"/>
    /// alone (it does not see another process). A mutex that cannot be made
    /// at all goes ahead unheld, as the mac's <c>notHeld</c> does. Another
    /// computer is not held by this: a synced folder carries no lock.</para>
    /// </summary>
    internal static CourseHold? HoldTheCourse(string courseCode, string courses)
    {
        string shelf = Path.TrimEndingDirectorySeparator(Path.GetFullPath(CourseArchiver.BackupsDirectory(courses, courseCode)));
        string name = @"Local\Plantoir-restore-"
            + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(shelf.ToLowerInvariant()))).ToLowerInvariant();
        Mutex mutex;
        try { mutex = new Mutex(initiallyOwned: false, name); }
        catch (Exception) { return new CourseHold(null); }
        bool taken;
        try { taken = mutex.WaitOne(0); }
        catch (AbandonedMutexException) { taken = true; }
        if (!taken)
        {
            mutex.Dispose();
            return null;
        }
        return new CourseHold(mutex);
    }

    /// <summary>Lets go of a hold, on the thread that took it; a second call does nothing.</summary>
    internal static void LetGo(CourseHold hold)
    {
        if (hold.Held is not { } mutex) return;
        hold.Held = null;
        mutex.ReleaseMutex();
        mutex.Dispose();
    }

    // ---- The plan

    /// <summary>
    /// The moves of a course that is there: every top-level item of the
    /// course not in <paramref name="keptInPlace"/> aside, settings first;
    /// every top-level item of the backup not in it in, settings last; the
    /// rest in ordinal name order (the mac's <c>planCourseSwap</c>).
    /// </summary>
    internal static List<Move> PlanCourseSwap(string course, string payload, string aside, string courses, IReadOnlyList<string> keptInPlace)
    {
        var moves = new List<Move>();
        foreach (string name in SettingsAtTheEdge(TopLevelNames(course, keptInPlace), first: true))
            moves.Add(new Move(Relative(Path.Combine(course, name), courses), Relative(Path.Combine(aside, name), courses), Out: true));
        foreach (string name in SettingsAtTheEdge(TopLevelNames(payload, keptInPlace), first: false))
            moves.Add(new Move(Relative(Path.Combine(payload, name), courses), Relative(Path.Combine(course, name), courses), Out: false));
        return moves;
    }

    /// <summary>The names in ordinal order, with the settings file first or last (the mac's <c>settingsAtTheEdge</c>).</summary>
    internal static List<string> SettingsAtTheEdge(IReadOnlyList<string> names, bool first)
    {
        var others = names.Where(name => name != SettingsFileName).OrderBy(name => name, StringComparer.Ordinal).ToList();
        if (!names.Contains(SettingsFileName)) return others;
        if (first) return [SettingsFileName, .. others];
        return [.. others, SettingsFileName];
    }

    private static List<string> TopLevelNames(string folder, IReadOnlyList<string> keptInPlace)
    {
        var names = new List<string>();
        foreach (string entry in Directory.EnumerateFileSystemEntries(folder))
        {
            string name = Path.GetFileName(entry);
            if (!keptInPlace.Contains(name)) names.Add(name);
        }
        return names;
    }

    // ---- The swap and the way back

    /// <summary>Makes the moves in order; throws <see cref="SwapStopped"/> at the first that fails.</summary>
    internal static void Swap(IReadOnlyList<Move> moves, string courses, Hooks hooks)
    {
        int made = 0;
        foreach (var move in moves)
        {
            string from = Absolute(move.From, courses);
            string to = Absolute(move.To, courses);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                hooks.Move(from, to);
            }
            catch (Exception error)
            {
                throw new SwapStopped(made, move, error);
            }
            made++;
        }
    }

    /// <summary>
    /// Makes the moves backwards, last first, judging each by its two ends
    /// (the mac's <c>wayBack</c>): an <c>out</c> move whose set-aside end is
    /// empty was not made, and an <c>in</c> move whose staging end still holds
    /// the backup's item was not made: both skipped. An <c>out</c> move whose
    /// course end is TAKEN (made meanwhile) first moves the newcomer into
    /// <paramref name="newcomers"/> at its path inside the course, then puts
    /// the original back: a newcomer is kept, never deleted or skipped (the
    /// #909 plan review's H4). A move back that fails makes "every file is
    /// back" false and the rest go on, but for two stops (sequence step 17,
    /// the implementation review's I1): the course's own settings, which
    /// moved out first, are not put back over a mix; and when the backup's
    /// settings, which moved in last, will not move back out, the way back
    /// stops there, so the course is the backup's whole rather than a mix
    /// under its settings.
    /// </summary>
    internal static WayBackResult WayBack(IReadOnlyList<Move> moves, string courses, string course, string newcomers, Hooks hooks)
    {
        string settingsInTheCourse = Relative(Path.Combine(course, SettingsFileName), courses);
        bool everyFileIsBack = true;
        var kept = new List<string>();
        for (int index = moves.Count - 1; index >= 0; index--)
        {
            var move = moves[index];
            string from = Absolute(move.From, courses);
            string to = Absolute(move.To, courses);
            if (!ItemExists(to)) continue;
            bool isTheSettings = (move.Out ? move.From : move.To) == settingsInTheCourse;
            if (move.Out)
            {
                if (ItemExists(from))
                {
                    string insideTheCourse = Path.GetRelativePath(course, from);
                    string keptNewcomer = Path.Combine(newcomers, insideTheCourse);
                    try
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(keptNewcomer)!);
                        hooks.MoveBack(from, keptNewcomer);
                        kept.Add(insideTheCourse.Replace('\\', '/'));
                    }
                    catch
                    {
                        everyFileIsBack = false;
                        continue;
                    }
                }
                // I1: over a mix, the settings stay aside.
                if (isTheSettings && !everyFileIsBack) continue;
                try { hooks.MoveBack(to, from); }
                catch { everyFileIsBack = false; }
            }
            else
            {
                // Never made: the backup's copy is still in staging, and what is in the course is not the backup's.
                if (ItemExists(from)) continue;
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(from)!);
                    hooks.MoveBack(to, from);
                }
                catch
                {
                    everyFileIsBack = false;
                    // The backup's settings would not leave, and every other move was made: stop here.
                    if (isTheSettings) return new WayBackResult(false, kept);
                }
            }
        }
        return new WayBackResult(everyFileIsBack, kept);
    }

    // ---- What a way back keeps (keptFolders)

    /// <summary>
    /// <see cref="RestoreRecord.WrittenAfter"/> for a swap whose record is
    /// written at <c>swapping</c> now (the mac's <c>writtenAfterMoment(swapping:zipURL:)</c>):
    /// the swapping moment, or the zip's own last write time plus
    /// <see cref="ZipTimeRoundingSeconds"/> when that is later, rounded DOWN.
    /// Measured on NTFS (873-4d's notes): an unpacked file's creation and
    /// change times are the unpack's, its last write time the zip entry's,
    /// so a file untouched since has no time later than this.
    /// </summary>
    internal static string WrittenAfterMoment(DateTime swappingUtc, string zipPath)
    {
        DateTime moment = swappingUtc.ToUniversalTime();
        if (File.Exists(zipPath))
        {
            DateTime latest = File.GetLastWriteTimeUtc(zipPath).AddSeconds(ZipTimeRoundingSeconds);
            if (latest > moment) moment = latest;
        }
        return RestoreRecord.MomentTextRoundedDown(moment);
    }

    /// <summary>A record's <c>writtenAfter</c>, or null for a record without one: nothing is judged written.</summary>
    internal static DateTime? WrittenAfterMoment(RestoreRecord record) =>
        record.WrittenAfter is { } after ? RestoreRecord.ParsedMoment(after) : null;

    /// <summary>
    /// Whether one file was written after <paramref name="moment"/> (the
    /// mac's <c>wasWrittenAfter</c>): a creation or last write time later
    /// than it, or, deeper than the item's top, a change time later than it.
    /// At the top the change time is the swap's own move (measured).
    /// </summary>
    internal static bool WasWrittenAfter(DateTime moment, string file, bool atTheTop)
    {
        if (File.GetCreationTimeUtc(file) > moment) return true;
        if (File.GetLastWriteTimeUtc(file) > moment) return true;
        if (!atTheTop && ChangeTimeUtc(file) is { } changed && changed > moment) return true;
        return false;
    }

    /// <summary>What a walk of a backup's item sees: every file, hidden ones included; a link is never followed.</summary>
    private static readonly EnumerationOptions EveryFileBelow = new()
    {
        AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true, RecurseSubdirectories = true, ReturnSpecialDirectories = false,
    };

    /// <summary>
    /// After any way back (the mac's <c>keepWhatWasWrittenIntoTheBackupsItems</c>):
    /// every file inside the backup's items that went back to staging and
    /// was written after <paramref name="writtenAfter"/>
    /// (<see cref="WasWrittenAfter"/>) is moved to
    /// <paramref name="newcomers"/> at its path inside the course. A link is
    /// never followed or taken. Returns false when any could not be moved:
    /// the staging folder must then stay.
    /// </summary>
    internal static bool KeepWhatWasWrittenIntoTheBackupsItems(IReadOnlyList<Move> moves, DateTime? writtenAfter, string course,
        string courses, string newcomers)
    {
        if (writtenAfter is not { } moment) return true;
        bool everythingMoved = true;
        foreach (var move in moves)
        {
            if (move.Out) continue;
            string staged = Absolute(move.From, courses);
            var what = UndoLinks.Look(staged);
            if (what is UndoLinks.What.Nothing or UndoLinks.What.Link) continue;
            string destination = Absolute(move.To, courses);
            string insideTheCourse = Path.TrimEndingDirectorySeparator(Path.GetFullPath(destination))
                .Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(course)), StringComparison.OrdinalIgnoreCase)
                ? "" : Path.GetRelativePath(course, destination);
            var picked = new List<(string From, string Inside)>();
            if (what == UndoLinks.What.File)
            {
                if (WasWrittenAfter(moment, staged, atTheTop: true)) picked.Add((staged, insideTheCourse));
            }
            else if (what == UndoLinks.What.Folder)
            {
                IEnumerable<string> files;
                try { files = Directory.EnumerateFiles(staged, "*", EveryFileBelow).ToList(); }
                catch (Exception) { everythingMoved = false; continue; }
                foreach (string file in files)
                {
                    if (!WasWrittenAfter(moment, file, atTheTop: false)) continue;
                    string below = Path.GetRelativePath(staged, file);
                    picked.Add((file, insideTheCourse.Length == 0 ? below : Path.Combine(insideTheCourse, below)));
                }
            }
            foreach (var file in picked)
            {
                try
                {
                    string kept = UnusedPath(Path.Combine(newcomers, file.Inside));
                    Directory.CreateDirectory(Path.GetDirectoryName(kept)!);
                    HeldFiles.WhileHeld(() => File.Move(file.From, kept), file.From);
                }
                catch (Exception) { everythingMoved = false; }
            }
        }
        return everythingMoved;
    }

    /// <summary>A path with " (2)", " (3)" and so on before its extension until nothing is there (the mac's <c>unusedURL</c>).</summary>
    private static string UnusedPath(string path)
    {
        if (!ItemExists(path)) return path;
        string folder = Path.GetDirectoryName(path)!;
        string name = Path.GetFileNameWithoutExtension(path);
        string extension = Path.GetExtension(path);
        for (int number = 2; ; number++)
        {
            string candidate = Path.Combine(folder, $"{name} ({number}){extension}");
            if (!ItemExists(candidate)) return candidate;
        }
    }

    /// <summary>NTFS's change time (<c>FILE_BASIC_INFO.ChangeTime</c>), which .NET does not expose; null when it cannot be read.</summary>
    internal static DateTime? ChangeTimeUtc(string path)
    {
        using var handle = CreateFileW(path, FileReadAttributes, 7, IntPtr.Zero, 3, BackupSemantics | OpenReparsePoint, IntPtr.Zero);
        if (handle.IsInvalid) return null;
        if (!GetFileInformationByHandleEx(handle, 0, out var basic, (uint)System.Runtime.InteropServices.Marshal.SizeOf<FileBasicInfo>())) return null;
        return DateTime.FromFileTimeUtc(basic.ChangeTime);
    }

    private const uint FileReadAttributes = 0x80;
    private const uint BackupSemantics = 0x02000000;
    private const uint OpenReparsePoint = 0x00200000;

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct FileBasicInfo
    {
        public long CreationTime;
        public long LastAccessTime;
        public long LastWriteTime;
        public long ChangeTime;
        public uint FileAttributes;
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security,
        uint disposition, uint flags, IntPtr template);

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandleEx(Microsoft.Win32.SafeHandles.SafeFileHandle handle, int infoClass,
        out FileBasicInfo info, uint size);

    /// <summary>
    /// After a way back that did not finish (the mac's <c>keepTheSetAside</c>):
    /// moves the set-aside copy to <c>courses\_backups\&lt;CODE&gt;\&lt;CODE&gt; before a restore &lt;stamp&gt;</c>
    /// and any newcomers to their own kept folder, then removes the staging
    /// folder, which holds only the backup's copies by then. Returns the
    /// kept copy's path inside the working folder and whether it holds any
    /// file at all, hidden ones included (the implementation review's M-c).
    /// When a move fails the staging folder stays, and ITS path is said.
    /// </summary>
    internal static (string Path, bool HoldsSomethingToOpen) KeepTheSetAside(string staging, string courseCode, string courses, string stamp,
        bool mayRemoveWhatIsLeft = true)
    {
        string aside = Path.Combine(staging, AsideName);
        string newcomers = Path.Combine(staging, NewcomersName);
        string? keptAside = null;
        bool everythingMoved = mayRemoveWhatIsLeft;
        if (ItemExists(aside))
        {
            keptAside = MoveToTheBackupsFolder(aside, courseCode, StoppedRestoreName(courseCode), courses, stamp);
            if (keptAside is null) everythingMoved = false;
        }
        if (ItemExists(newcomers)
            && MoveToTheBackupsFolder(newcomers, courseCode, NewcomersKeptName(courseCode), courses, stamp) is null)
            everythingMoved = false;
        // A written file still in staging (KeepWhatWasWrittenIntoTheBackupsItems could not move it): nothing is removed.
        if (!mayRemoveWhatIsLeft && keptAside is not null)
            return (InsideTheWorkingFolder(keptAside, courses), HoldsAnyFile(keptAside));
        if (everythingMoved)
        {
            string said = keptAside ?? aside;
            bool holds = keptAside is not null && HoldsAnyFile(said);
            RemoveStaging(staging);
            return (InsideTheWorkingFolder(said, courses), holds);
        }
        return (InsideTheWorkingFolder(staging, courses), HoldsAnyFile(staging));
    }

    /// <summary>
    /// Moves newcomers kept by a way back that otherwise worked to
    /// <c>courses\_backups\&lt;CODE&gt;\&lt;CODE&gt; made while a restore was unfinished &lt;stamp&gt;</c>
    /// and removes the staging folder (the mac's <c>keepNewcomers</c>).
    /// Returns where, as a path inside the working folder, or null when there
    /// were none. When the move fails the staging folder is left, with them
    /// in it, and their path there is returned.
    /// </summary>
    internal static string? KeepNewcomers(string staging, string courseCode, string courses, string stamp)
    {
        string newcomers = Path.Combine(staging, NewcomersName);
        if (!ItemExists(newcomers)) return null;
        if (MoveToTheBackupsFolder(newcomers, courseCode, NewcomersKeptName(courseCode), courses, stamp) is { } kept)
        {
            RemoveStaging(staging);
            return InsideTheWorkingFolder(kept, courses);
        }
        return InsideTheWorkingFolder(newcomers, courses);
    }

    /// <summary>A path inside the working folder (the folder that holds <c>courses\</c>), as a teacher reads it.</summary>
    internal static string InsideTheWorkingFolder(string path, string courses) =>
        Path.GetRelativePath(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(courses))!, path);

    /// <summary>Whether a folder holds any file at all, at any depth, hidden and dot-named ones included (the mac's <c>holdsAnyFile</c>).</summary>
    internal static bool HoldsAnyFile(string folder)
    {
        if (!Directory.Exists(folder)) return false;
        var everything = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = true };
        foreach (string file in Directory.EnumerateFiles(folder, "*", everything))
            return true;
        return false;
    }

    // ---- The staging folder

    /// <summary>
    /// Unpacks a backup zip into <paramref name="unpacked"/>, a folder beside
    /// the courses, one entry at a time (<paramref name="unpackedAnEntry"/>
    /// lets the section's kill harness stop part way), with
    /// <c>ZipFile.ExtractToDirectory</c>'s own guard: an entry whose path would
    /// land outside the folder refuses the whole backup. Returns the course
    /// folder inside it. The whole-course restore and the one-section
    /// restore both unpack here. <paramref name="picturesReachTheCourse"/> is false
    /// for Restore Section N, which swaps in only the section: a picture renamed in
    /// the unpack then writes no activity record line.
    /// </summary>
    internal static string UnpackBesideTheCourses(string zipPath, string courseCode, string unpacked, Action<int>? unpackedAnEntry,
        bool picturesReachTheCourse = true)
    {
        Directory.CreateDirectory(unpacked);
        string root = Path.GetFullPath(unpacked) + Path.DirectorySeparatorChar;
        try
        {
            using var archive = ZipFile.OpenRead(zipPath);
            int count = 0;
            PictureNamesWindowsAllows pictureNames = new();
            string? courseFolderInTheZip = null;
            // Every name the backup writes as it spells it is taken before the first entry lands, so a renamed
            // picture never takes the name of a real one still to come (#912 n4w, the review's LOW 1).
            foreach (var entry in archive.Entries)
            {
                string entryName = entry.FullName.Replace('\\', '/');
                int firstSlash = entryName.IndexOf('/');
                if (firstSlash > 0 && !MaterialsInAZip.IsAmongThem(entryName))
                {
                    pictureNames.CountAsTaken(entryName.Substring(firstSlash + 1),
                        Path.Combine(root, entryName.Substring(0, firstSlash)));
                }
            }
            foreach (var entry in archive.Entries)
            {
                // A picture or folder inside the course's Media whose name Windows does not allow lands
                // under a name it does, before the path is read (#912 night-4w); every other entry is as written.
                string entryName = entry.FullName.Replace('\\', '/');
                int firstSlash = entryName.IndexOf('/');
                if (firstSlash > 0 && !MaterialsInAZip.IsAmongThem(entryName))
                {
                    string courseFolderName = entryName.Substring(0, firstSlash);
                    string pathInCourse = entryName.Substring(firstSlash + 1);
                    string landed = pictureNames.Landed(pathInCourse, Path.Combine(root, courseFolderName),
                        isFolder: entryName.EndsWith('/'));
                    if (!landed.Equals(pathInCourse, StringComparison.Ordinal))
                    {
                        entryName = courseFolderName + "/" + landed + (entryName.EndsWith('/') ? "/" : "");
                        courseFolderInTheZip = courseFolderName;
                    }
                }
                string target = Path.GetFullPath(Path.Combine(root, entryName));
                if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("an entry would land outside the folder it is unpacked into");
                if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
                {
                    Directory.CreateDirectory(target);
                }
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    entry.ExtractToFile(target, overwrite: false);
                    if (MaterialsInAZip.IsAmongThem(entryName)) MaterialsInAZip.CheckItIsWhole(entry, target);
                }
                count++;
                unpackedAnEntry?.Invoke(count);
            }
            if (courseFolderInTheZip is not null)
            {
                pictureNames.ChangeThePagesAndNote(Path.Combine(root, courseFolderInTheZip), courseCode, picturesReachTheCourse);
            }
        }
        catch (Exception error)
        {
            // A teacher never sees the unpacker's words, which may name the backup's file (#912 W8b, the mac's
            // 785b-6b and 6c). A full disk is asked first and says ranOutOfSpace at every door (#912 W9); anything
            // else is a backup that will not unpack, told apart by its type.
            throw WhatAFailedUnpackSays(error, courseCode);
        }
        return CourseRestorer.PayloadIn(unpacked, courseCode);
    }

    /// <summary>
    /// The unpacked course's settings, read as the workspace reads a course to
    /// list it (<see cref="CourseConfiguration.Load"/>: the one reader, then
    /// the JSON); a backup whose settings do not read is refused before
    /// anything of the course moves.
    /// </summary>
    private static void ReadTheSettings(string payload)
    {
        try { CourseConfiguration.Load(Path.Combine(payload, SettingsFileName)); }
        catch (Exception) { throw new Failure.Unreadable(CourseRestorer.SettingsCouldNotBeRead); }
    }

    /// <summary>Removes a staging folder's <c>backup\</c> and <c>as-it-was\</c>, then its record, then the folder, <c>restoring</c> and <c>.internal</c>, each only when empty.</summary>
    internal static void RemoveStaging(string staging)
    {
        MaterialsComingBack.ClearACopyLeft(staging);
        foreach (string inner in new[] { Path.Combine(staging, UnpackName), Path.Combine(staging, AsideName) })
        {
            // Litter, never loss.
            if (Directory.Exists(inner) && !RemoveUnlocking(inner)) return;
        }
        // The record goes with the staging folder.
        foreach (string name in new[] { RestoreRecord.TemporaryName, RecordName })
        {
            try { File.Delete(Path.Combine(staging, name)); }
            catch { return; }
        }
        RemoveTheStagingFoldersWhenEmpty(staging);
    }

    // ---- What refused, and what would stop the old copy going

    private const FileSystemRights AddAnEntry = FileSystemRights.WriteData | FileSystemRights.AppendData;

    /// <summary>
    /// What refused a forward move, decided once after a way back that put
    /// every file back (the mac's <c>lockedItemName</c> with
    /// <c>folderRefusesChanges</c>); null when the move failed for anything
    /// else. Measured on NTFS (873-2's notes): a lock is a deny entry, and a
    /// rename it refuses fails with access denied (5); a file another program
    /// holds open fails with a sharing violation (32; a lock violation is 33),
    /// and a FOLDER holding an open file with access denied too. So access
    /// denied is a lock only when this account's rights say so: the course
    /// folder denies adding an entry (the folder is named), or the item
    /// denies its own Delete, which a rename needs (the item is named);
    /// otherwise a program holds it open. Only a move out of the course
    /// names an item: a move in has no item of the course at its course end.
    /// </summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    internal static Refused? WhatRefused(SwapStopped stopped, string course, string courses)
    {
        int code = Win32Code(stopped.InnerException);
        if (code is not (5 or 32 or 33) || stopped.Failed is not { Out: true } failed) return null;
        string rest = Path.GetRelativePath(course, Absolute(failed.From, courses));
        string item = rest.Split(Path.DirectorySeparatorChar)[0];
        if (item.Length == 0 || item == ".." || Path.IsPathRooted(rest)) return null;
        if (code != 5) return new Refused(item, CourseFolder: false, InUse: true);
        if (DeniedToThisAccount(course, isDirectory: true, AddAnEntry)) return new Refused(item, CourseFolder: true, InUse: false);
        string path = Path.Combine(course, item);
        if (DeniedToThisAccount(path, Directory.Exists(path), FileSystemRights.Delete)) return new Refused(item, CourseFolder: false, InUse: false);
        return new Refused(item, CourseFolder: false, InUse: true);
    }

    /// <summary>The Win32 error a move threw: access denied comes as an UnauthorizedAccessException from File.Move and as an IOException from Directory.Move, both with HRESULT 0x80070005.</summary>
    private static int Win32Code(Exception? error) =>
        error is not null && (error.HResult & 0xFFFF0000) == 0x80070000 ? error.HResult & 0xFFFF : -1;

    /// <summary>Whether a deny entry that applies to <paramref name="path"/> itself, explicit or inherited, refuses any of <paramref name="rights"/> to this account or a group it is in.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static bool DeniedToThisAccount(string path, bool isDirectory, FileSystemRights rights)
    {
        try
        {
            FileSystemSecurity security = isDirectory
                ? new DirectoryInfo(path).GetAccessControl(AccessControlSections.Access)
                : new FileInfo(path).GetAccessControl(AccessControlSections.Access);
            var identity = WindowsIdentity.GetCurrent();
            var mine = new HashSet<IdentityReference> { ReferenceLock.Account() };
            if (identity.Groups is { } groups)
                foreach (var group in groups) mine.Add(group);
            foreach (FileSystemAccessRule rule in security.GetAccessRules(true, true, typeof(SecurityIdentifier)))
            {
                if (rule.AccessControlType != AccessControlType.Deny) continue;
                if (rule.PropagationFlags.HasFlag(PropagationFlags.InheritOnly)) continue;
                if ((rule.FileSystemRights & rights) == 0) continue;
                if (mine.Contains(rule.IdentityReference)) return true;
            }
            return false;
        }
        catch { return false; }
    }

    /// <summary>
    /// Clears what would stop the old copy going (sequence step 21, the mac's
    /// <c>removeUnlocking</c> and <c>clearLockAndMakeWritable</c>): on
    /// <paramref name="root"/> and everything under it, the read-only
    /// attribute and this account's explicit deny entries that refuse a
    /// delete (Delete; on a folder, deleting what is in it). A link or
    /// junction is neither followed nor changed; its target stays as it is.
    /// </summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    internal static void ClearWhatStopsTheRemoval(string root)
    {
        var me = ReferenceLock.Account();
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var folder = new DirectoryInfo(pending.Pop());
            if (folder.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
            ClearOne(folder, me);
            FileSystemInfo[] entries;
            try { entries = folder.GetFileSystemInfos("*", ReferenceLock.Unfiltered); }
            catch { continue; }
            foreach (var entry in entries)
            {
                if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                if (entry is DirectoryInfo) pending.Push(entry.FullName);
                else ClearOne(entry, me);
            }
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void ClearOne(FileSystemInfo entry, SecurityIdentifier me)
    {
        try
        {
            if (entry.Attributes.HasFlag(FileAttributes.ReadOnly)) entry.Attributes &= ~FileAttributes.ReadOnly;
            FileSystemSecurity security = entry is DirectoryInfo folder
                ? folder.GetAccessControl(AccessControlSections.Access)
                : ((FileInfo)entry).GetAccessControl(AccessControlSections.Access);
            const FileSystemRights refuseADelete = FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles;
            bool changed = false;
            foreach (FileSystemAccessRule rule in security.GetAccessRules(true, false, typeof(SecurityIdentifier)))
            {
                if (rule.AccessControlType != AccessControlType.Deny || !rule.IdentityReference.Equals(me)) continue;
                if ((rule.FileSystemRights & refuseADelete) == 0) continue;
                // Only the bits that refuse a delete go; whatever else the entry denies stays.
                security.RemoveAccessRule(new FileSystemAccessRule(me, rule.FileSystemRights & refuseADelete,
                    rule.InheritanceFlags, rule.PropagationFlags, AccessControlType.Deny));
                changed = true;
            }
            if (!changed) return;
            if (entry is DirectoryInfo directory) directory.SetAccessControl((DirectorySecurity)security);
            else ((FileInfo)entry).SetAccessControl((FileSecurity)security);
        }
        catch { /* the removal after says what is wrong, as litter, never loss */ }
    }

    /// <summary>A folder removed with what would stop it going cleared first (sequence 21, the mac's <c>removeUnlocking</c>); false when it could not be.</summary>
    private static bool RemoveUnlocking(string folder)
    {
        try
        {
            ClearWhatStopsTheRemoval(folder);
            CourseRestorer.DeleteTree(folder);
            return true;
        }
        catch { return false; }
    }

    /// <summary>
    /// A staging folder, then <c>restoring</c>, then <c>.internal</c>, each
    /// only when empty: <c>Directory.Delete</c> non-recursive refuses a folder
    /// that is not, so a lease written into <c>.internal\activity</c>
    /// meanwhile is safe (the mac's <c>rmdir</c>). The one-section restore's
    /// staging ends here too.
    /// </summary>
    internal static void RemoveTheStagingFoldersWhenEmpty(string staging)
    {
        string? folder = staging;
        for (int level = 0; level < 3 && folder is not null; level++)
        {
            try { Directory.Delete(folder, recursive: false); }
            catch { return; }
            folder = Path.GetDirectoryName(folder);
        }
    }

    // ---- The backups folder

    /// <summary>
    /// Moves an item into <c>courses\_backups\&lt;CODE&gt;\</c> as
    /// <c>&lt;name&gt; &lt;stamp&gt;</c>, then <c> (2)</c> and on when taken,
    /// never over anything there. Null when it could not.
    /// </summary>
    internal static string? MoveToTheBackupsFolder(string item, string courseCode, string name, string courses, string stamp)
    {
        string? destination = UnusedPlaceInTheBackupsFolder(courseCode, name, courses, stamp);
        if (destination is null) return null;
        try
        {
            CourseRestorer.MoveEntry(item, destination);
            return destination;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>A path in <c>courses\_backups\&lt;CODE&gt;\</c> (the folder made if missing) that nothing is at: <c>&lt;name&gt; &lt;stamp&gt;</c>, then <c> (2)</c> and on.</summary>
    private static string? UnusedPlaceInTheBackupsFolder(string courseCode, string name, string courses, string stamp)
    {
        string shelf = CourseArchiver.BackupsDirectory(courses, courseCode);
        try { Directory.CreateDirectory(shelf); }
        catch { return null; }
        string first = name + " " + stamp;
        string destination = Path.Combine(shelf, first);
        int attempt = 2;
        while (ItemExists(destination) && attempt < 100)
        {
            destination = Path.Combine(shelf, first + $" ({attempt})");
            attempt++;
        }
        return destination;
    }

    // ---- What is said

    /// <summary>
    /// The file system's reason for a failed move with no staging folder in
    /// it (the mac's <c>reasonWithoutStagingPaths</c>): a teacher is never
    /// shown <c>.internal</c>, an id or <c>as-it-was</c>. Windows' messages
    /// name both ends' full paths, so a reason that names one becomes a plain
    /// phrase (<c>reasonCases</c>).
    /// </summary>
    public static string ReasonWithoutStagingPaths(Exception error)
    {
        // A Win32 code is said in the system's own words for it, which name no path (the Windows form of the
        // mac's strerror); a Windows error message names full paths.
        int code = Win32Code(error);
        if (code != -1) return new System.ComponentModel.Win32Exception(code).Message;
        return MentionsStaging(error.Message) ? "a file could not be moved" : error.Message;
    }

    /// <summary>
    /// Whether an error, or any inner one, says the disk is full: Win32 112
    /// <c>ERROR_DISK_FULL</c> or 39 <c>ERROR_HANDLE_DISK_FULL</c> (the mac's
    /// <c>saysTheDiskIsFull</c>, <c>diskFullCases</c>).
    /// </summary>
    public static bool SaysTheDiskIsFull(Exception? error)
    {
        for (Exception? each = error; each is not null; each = each.InnerException)
        {
            int code = Win32Code(each);
            if (code == 112 || code == 39) return true;
        }
        return false;
    }

    /// <summary>
    /// The unpack ran out of room. Its message is <c>ranOutOfSpace</c>
    /// (<see cref="RestoreWholeCourseWording.RanOutOfSpace"/>), so a section
    /// route that catches a <see cref="CourseRestorer.RestoreException"/> says
    /// the disk ran out of room (#912 W9, the mac's <c>problemWhenTheUnpackerFails</c>:
    /// a full disk first); the whole-course engine recognises it by type and
    /// says the same sentence through <see cref="Failure.NoSpace"/>.
    /// </summary>
    public sealed class DiskFilledWhileUnpacking(string message) : CourseRestorer.RestoreException(message);

    /// <summary>
    /// Why a backup the unpacker could not open was left unopened, said in
    /// place of the unpacker's own words (the mac's <c>reasonWhenTheUnpackerFails</c>,
    /// 785b-6b; <c>reasonCases</c>, "the unpacker's own words, which name the
    /// backup's file, are not shown"). Those words go to the trail only.
    /// </summary>
    public const string ReasonWhenTheUnpackerFails = "it is damaged or incomplete";

    /// <summary>
    /// The key, in an unpack error's <c>Data</c>, of the unpacker's own words
    /// (the mac's <c>Failure.unpackerFailed(unpackerSaid:)</c>): read only by
    /// the whole-course trail line <c>course restore left as it was</c>.
    /// </summary>
    public const string UnpackerSaid = "Plantoir.RestoreSwap.UnpackerSaid";

    /// <summary>
    /// What a failed unpack comes to, at every door that unpacks here (the
    /// mac's <c>unpack</c>, 1840 to 1866, and <c>problemWhenTheUnpackerFails</c>):
    /// a full disk first, <see cref="DiskFilledWhileUnpacking"/> saying
    /// <c>ranOutOfSpace</c> for <paramref name="courseCode"/>; any other
    /// failure is <see cref="CourseRestorer.BackupWillNotUnpack"/> (#912 W9),
    /// made here and nowhere else, whose message is the archive's sentence
    /// with <see cref="ReasonWhenTheUnpackerFails"/>, marked as the backup
    /// that could not be read for the trail, with the unpacker's own words
    /// kept under <see cref="UnpackerSaid"/> for the trail alone.
    /// </summary>
    internal static CourseRestorer.RestoreException WhatAFailedUnpackSays(Exception error, string courseCode)
    {
        if (SaysTheDiskIsFull(error))
            return new DiskFilledWhileUnpacking(RestoreWholeCourseWording.RanOutOfSpace(courseCode));
        var unreadable = new CourseRestorer.BackupWillNotUnpack();
        unreadable.Data[WholeCourseRestoreTrail.Kind] = WholeCourseRestoreTrail.Unreadable;
        unreadable.Data[UnpackerSaid] = WordsForTheTrail(error.Message);
        return unreadable;
    }

    /// <summary>The unpacker's words on one line, for the trail (the mac's <c>wordsForTheTrail</c>).</summary>
    internal static string WordsForTheTrail(string message) =>
        message.Trim().Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ');

    /// <summary>Whether a sentence names a staging folder (the mac's <c>mentionsStaging</c>).</summary>
    public static bool MentionsStaging(string text)
    {
        foreach (string marker in new[] { ".internal", RestoringName, AsideName, NewcomersName, RecordName })
            if (text.Contains(marker, StringComparison.Ordinal)) return true;
        return false;
    }

    // ---- Paths

    private static string Relative(string path, string courses) => Path.GetRelativePath(courses, path).Replace('\\', '/');

    private static string Absolute(string relative, string courses) => Path.Combine(courses, relative.Replace('/', Path.DirectorySeparatorChar));

    internal static bool ItemExists(string path)
    {
        try { File.GetAttributes(path); return true; }
        catch { return false; }
    }
}
