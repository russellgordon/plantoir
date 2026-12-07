using System.IO.Compression;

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

    /// <summary>The mac's <c>newcomersName</c>: a staging folder's name, said nowhere a teacher reads (1b makes it).</summary>
    private const string NewcomersName = "made while the restore was unfinished";

    /// <summary>The mac's <c>recordName</c> (873-3 writes it).</summary>
    private const string RecordName = "restore.json";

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
    public sealed record Move(string From, string To, bool Out);

    /// <summary>The two kinds of rename, absolute paths, so a test can make one fail.</summary>
    public sealed record Hooks(Action<string, string> Move, Action<string, string> MoveBack)
    {
        public static readonly Hooks Real = new(CourseRestorer.MoveEntry, CourseRestorer.MoveEntry);
    }

    /// <summary>What the engine reports; <see cref="RestoreWholeCourseWording.Problem"/> says it.</summary>
    public abstract class Failure(string message) : Exception(message)
    {
        /// <summary>Nothing of the course changed; the reason names no staging folder.</summary>
        public sealed class LeftAsItWas(string reason, string? newcomersKeptAt = null) : Failure(reason)
        {
            public string Reason { get; } = reason;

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

        /// <summary>The backup could not be used; nothing of the course was touched.</summary>
        public sealed class Unreadable(string reason) : Failure(reason) { public string Reason { get; } = reason; }
    }

    /// <summary>Thrown by <see cref="Swap"/>: how many moves were made, the one that failed, and why.</summary>
    public sealed class SwapStopped(int made, Move failed, Exception error) : Exception(error.Message, error)
    {
        public int Made { get; } = made;
        public Move Failed { get; } = failed;
    }

    /// <summary>
    /// A way back that cannot put everything back: a move back that fails, or
    /// a course end taken by a newcomer. NOT BUILT YET: 873-1b replaces it
    /// with the contract's way (the set-aside copy kept and named). Until
    /// then the staging folder, which holds every original, is left whole.
    /// </summary>
    public sealed class WayBackDidNotFinishIsNotBuiltYet(string what)
        : Exception("the way back that does not finish is not built yet (873-1b): " + what);

    // ---- The kept folders' names (keptFolders.names)

    /// <summary><c>keptFolders.names.stoppedPartWay</c>: a stop's kept folder.</summary>
    public static string StoppedRestoreName(string courseCode) => throw new NotImplementedException("873-1b");

    /// <summary><c>keptFolders.names.newcomers</c>: the newcomers' kept folder.</summary>
    public static string NewcomersKeptName(string courseCode) => throw new NotImplementedException("873-1b");

    // ---- One restore

    /// <summary>
    /// Restores a whole course from a backup or archive zip. When
    /// <paramref name="courseCode"/>'s folder is not there, this is an
    /// ARRIVAL: one move of the whole unpacked folder into place.
    /// </summary>
    public static void Restore(string zipPath, string courseCode, string coursesDirectory, Hooks hooks)
    {
        string courses = Path.GetFullPath(coursesDirectory);
        string course = Path.Combine(courses, courseCode);
        string staging = Path.Combine(courses, ".internal", RestoringName, Guid.NewGuid().ToString("D").ToUpperInvariant());
        var moves = new List<Move>();
        try
        {
            string payload = UnpackBesideTheCourses(zipPath, courseCode, Path.Combine(staging, UnpackName), unpackedAnEntry: null);
            ReadTheSettings(payload);
            // Here #912 will put a small backup's Media back, before anything of the course moves.

            // An arrival is decided here, in the step that plans the moves it acts on.
            if (!Directory.Exists(course))
            {
                moves.Add(new Move(Relative(payload, courses), Relative(course, courses), Out: false));
            }
            else
            {
                string aside = Path.Combine(staging, AsideName);
                Directory.CreateDirectory(aside);
                moves = PlanCourseSwap(course, payload, aside, courses, KeptInPlace);
            }
        }
        catch
        {
            RemoveStaging(staging);
            throw;
        }
        SwapWithItsWayBack(moves, courses, courseCode, staging, hooks);
    }

    /// <summary>
    /// The swap and, when it stops, its way back, as ONE call (873-8 runs it
    /// inside the Undo list's lock). Just before the first move (sequence
    /// 16) a course kept for reference is unlocked and the built sites are
    /// thrown away; after every move (19) the unit-word rename record is
    /// cleared and the course locked again if kept for reference; then (21)
    /// the staging folder goes.
    /// </summary>
    internal static void SwapWithItsWayBack(IReadOnlyList<Move> moves, string courses, string courseCode, string staging, Hooks hooks)
    {
        string course = Path.Combine(courses, courseCode);
        if (Directory.Exists(course)) ReferenceLock.Unlock(course);
        CourseArchiver.DiscardBuiltSites(courses, courseCode);
        try
        {
            Swap(moves, courses, hooks);
        }
        catch (SwapStopped stopped)
        {
            try { WayBack(moves, courses, hooks); }
            finally { CourseRestorer.LockAgainIfKeptForReference(course); }
            RemoveStaging(staging);
            throw new Failure.LeftAsItWas(ReasonWithoutStagingPaths(stopped.InnerException!));
        }
        // A restored course no longer holds what a stopped rename of its word for a unit was part way through (#158).
        UnitWordRenamer.ClearRenameRecord(course);
        CourseRestorer.LockAgainIfKeptForReference(course);
        RemoveStaging(staging);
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
    /// the backup's item was not made: both skipped. The course's own
    /// settings moved out first, so they go back last, over a course whose
    /// every other item is back. A move back that fails, or a course end that
    /// is taken, is 873-1b's (<see cref="WayBackDidNotFinishIsNotBuiltYet"/>).
    /// </summary>
    internal static void WayBack(IReadOnlyList<Move> moves, string courses, Hooks hooks)
    {
        for (int index = moves.Count - 1; index >= 0; index--)
        {
            var move = moves[index];
            string from = Absolute(move.From, courses);
            string to = Absolute(move.To, courses);
            if (!ItemExists(to)) continue;
            if (ItemExists(from))
            {
                if (!move.Out) continue;
                throw new WayBackDidNotFinishIsNotBuiltYet("the course already holds " + Path.GetFileName(from));
            }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(from)!);
                hooks.MoveBack(to, from);
            }
            catch (Exception error)
            {
                throw new WayBackDidNotFinishIsNotBuiltYet("a move back failed: " + error.Message);
            }
        }
    }

    // ---- The staging folder

    /// <summary>
    /// Unpacks a backup zip into <paramref name="unpacked"/>, a folder beside
    /// the courses, one entry at a time (<paramref name="unpackedAnEntry"/>
    /// lets the section's kill harness stop part way), with
    /// <c>ZipFile.ExtractToDirectory</c>'s own guard: an entry whose path would
    /// land outside the folder refuses the whole backup. Returns the course
    /// folder inside it. The whole-course restore and the one-section
    /// restore both unpack here.
    /// </summary>
    internal static string UnpackBesideTheCourses(string zipPath, string courseCode, string unpacked, Action<int>? unpackedAnEntry)
    {
        Directory.CreateDirectory(unpacked);
        string root = Path.GetFullPath(unpacked) + Path.DirectorySeparatorChar;
        try
        {
            using var archive = ZipFile.OpenRead(zipPath);
            int count = 0;
            foreach (var entry in archive.Entries)
            {
                string target = Path.GetFullPath(Path.Combine(root, entry.FullName));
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
                }
                count++;
                unpackedAnEntry?.Invoke(count);
            }
        }
        catch (Exception error)
        {
            throw new CourseRestorer.RestoreException(CourseRestorer.ArchiveUnreadable(error.Message));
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
        catch (Exception) { throw new Failure.Unreadable("its course settings could not be read"); }
    }

    /// <summary>Removes a staging folder's <c>backup\</c> and <c>as-it-was\</c>, then the folder, <c>restoring</c> and <c>.internal</c>, each only when empty.</summary>
    internal static void RemoveStaging(string staging)
    {
        foreach (string inner in new[] { Path.Combine(staging, UnpackName), Path.Combine(staging, AsideName) })
        {
            try { if (Directory.Exists(inner)) CourseRestorer.DeleteTree(inner); }
            catch { return; /* litter, never loss */ }
        }
        RemoveTheStagingFoldersWhenEmpty(staging);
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
    internal static string? MoveToTheBackupsFolder(string item, string courseCode, string name, string courses, string stamp) =>
        throw new NotImplementedException("873-1b");

    // ---- What is said

    /// <summary>
    /// The file system's reason for a failed move with no staging folder in
    /// it (the mac's <c>reasonWithoutStagingPaths</c>): a teacher is never
    /// shown <c>.internal</c>, an id or <c>as-it-was</c>. Windows' messages
    /// name both ends' full paths, so a reason that names one becomes a plain
    /// phrase (<c>reasonCases</c>).
    /// </summary>
    public static string ReasonWithoutStagingPaths(Exception error) =>
        MentionsStaging(error.Message) ? "a file could not be moved" : error.Message;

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

    private static bool ItemExists(string path)
    {
        try { File.GetAttributes(path); return true; }
        catch { return false; }
    }
}
