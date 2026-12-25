using System.Diagnostics;
using System.Globalization;
using Plantoir.Core.Assist;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>
/// Who still needs a backup: the ONE question asked before Plantoir removes a
/// backup by itself (#1063 and #1145, the mac's
/// <c>BackupSpaceKeeper.heldPaths</c>; <c>course-management.json</c> →
/// <c>backups.spaceLimit.neverRemoved</c>, <c>backups.pruneHolds</c>). Asked by
/// the limit on backup space (<see cref="BackupSpaceKeeper"/>) and by the five
/// newest (<see cref="CourseArchiver.PruneBackups(string, string, DateTime?)"/>).
/// </summary>
/// <remarks>
/// <b>One lock, <see cref="Gate"/>.</b> A removal asks and removes inside it,
/// and everything that takes hold of a backup in this program takes hold
/// inside it, so nothing can take hold between the asking and the removing.
/// It is always the OUTER lock: nothing takes it while holding a lock a
/// removal needs (<see cref="CourseActivity"/>'s, <see cref="HeldBackups"/>'s,
/// the Undo list's), and no event is raised inside it.
/// </remarks>
public static class BackupHolds
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary>The one lock of every removal Plantoir makes by itself, and of every hold on a backup.</summary>
    internal static readonly object Gate = new();

    /// <summary>How many hold each backup, by <see cref="Comparable"/> path. Under <see cref="Gate"/>.</summary>
    private static readonly Dictionary<string, int> s_held = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The same for a backup just made, until its own space pass has finished. Under <see cref="Gate"/>.</summary>
    private static readonly Dictionary<string, int> s_waitingForTheirPass = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The calls to the app's own servers under way: each one's courses folder, and when it began, to the second, in UTC. Under <see cref="Gate"/>.</summary>
    private static readonly List<(string Courses, DateTime BeganUtc)> s_callsUnderWay = [];

    // ---- Functions: holding --------------------------------------------------------

    /// <summary>One spelling of a backup's path, for comparing.</summary>
    internal static string Comparable(string path) => WorkingFolder.Resolved(path);

    /// <summary>
    /// Holds a backup until the result is disposed: one a Restore question is
    /// about, one being put back or read, one whose own space pass has not
    /// finished. Taken BEFORE the reader leaves the window's thread, and let
    /// go of by the work itself on every way out, never by a window that can
    /// close first.
    /// </summary>
    public static IDisposable Hold(string backupPath) => HoldIn(s_held, backupPath);

    /// <summary><see cref="Hold"/>, for a backup just made, whose own space pass has not finished.</summary>
    internal static IDisposable HoldUntilItsPass(string backupPath) => HoldIn(s_waitingForTheirPass, backupPath);

    private static IDisposable HoldIn(Dictionary<string, int> holds, string backupPath)
    {
        string path = Comparable(backupPath);
        lock (Gate) holds[path] = holds.GetValueOrDefault(path) + 1;
        return new Holding(holds, path);
    }

    private sealed class Holding(Dictionary<string, int> holds, string path) : IDisposable
    {
        private string? _path = path;

        public void Dispose()
        {
            lock (Gate)
            {
                if (_path is not { } held) return;
                _path = null;
                int left = holds.GetValueOrDefault(held) - 1;
                if (left > 0) holds[held] = left;
                else holds.Remove(held);
            }
        }
    }

    /// <summary>
    /// Holds every copy Plantoir made in this courses folder since
    /// <paramref name="began"/> (this computer's own time) until the result is
    /// disposed: a menu's server saves one during a call, and the app takes
    /// hold of it only when the call ends.
    /// </summary>
    internal static IDisposable HoldWhatACallSaves(string coursesDirectory, DateTime began)
    {
        var call = (Comparable(coursesDirectory), StampInUtc(began));
        lock (Gate) s_callsUnderWay.Add(call);
        return new CallUnderWay(call);
    }

    private sealed class CallUnderWay((string Courses, DateTime BeganUtc) call) : IDisposable
    {
        private bool _hasEnded;

        public void Dispose()
        {
            lock (Gate)
            {
                if (_hasEnded) return;
                _hasEnded = true;
                s_callsUnderWay.Remove(call);
            }
        }
    }

    // ---- Functions: the question ---------------------------------------------------

    /// <summary>
    /// Every backup something still needs, those of <paramref name="backups"/>
    /// included, as <see cref="Comparable"/> paths; null when that cannot be
    /// told, and then NOTHING is removed (<c>spaceLimit.whenItCannotKnow</c>).
    /// Call it inside <see cref="Gate"/>, and remove before leaving it.
    /// </summary>
    /// <param name="countingThoseWaitingForTheirPass">False for a backup a newer one replaces, which waits for no pass (#1068).</param>
    internal static HashSet<string>? HeldPaths(IEnumerable<BackupItem> backups, string coursesDirectory, UndoJournal? undoJournal = null,
                                               bool countingThoseWaitingForTheirPass = true)
    {
        Debug.Assert(Monitor.IsEntered(Gate), "who holds a backup is asked inside the one lock");
        string root = WorkingFolderOf(coursesDirectory);
        if (UndoHeldByZip.ZipsTheListMayNeed(root, undoJournal) is not { } onTheUndoList) return null;
        if (WhatOtherProgramsMayNeed(root) is not { } others) return null;

        var held = new HashSet<string>(s_held.Keys, StringComparer.OrdinalIgnoreCase);
        if (countingThoseWaitingForTheirPass) held.UnionWith(s_waitingForTheirPass.Keys);
        foreach (string path in HeldBackups.InThisApp()) held.Add(Comparable(path));
        foreach (string path in onTheUndoList) held.Add(Comparable(path));
        foreach (string path in others.BackupPaths) held.Add(Comparable(path));

        // The courses being copied or put back, here or in another program.
        var busyCourses = new HashSet<string>(others.Courses, StringComparer.OrdinalIgnoreCase);
        busyCourses.UnionWith(CourseActivity.CoursesBeingCopiedOrRestored(root));
        DateTime? firstCallBegan = null;
        string courses = Comparable(coursesDirectory);
        foreach ((string callsCourses, DateTime callBegan) in s_callsUnderWay)
        {
            if (!callsCourses.Equals(courses, StringComparison.OrdinalIgnoreCase)) continue;
            if (firstCallBegan is not { } first || callBegan < first) firstCallBegan = callBegan;
        }
        foreach (BackupItem backup in backups)
        {
            bool isHeld = busyCourses.Contains(backup.CourseCode)
                || (firstCallBegan is { } callWas && StampInUtc(backup.BackedUpAt) >= callWas);
            // Only a session's own copy can be one it has made and not yet
            // recorded: no session makes a menu's.
            if (backup.Maker is BackupMaker.Assistant && others.EarliestSessionUtc is { } began
                && StampInUtc(backup.BackedUpAt) >= began)
            {
                isHeld = true;
            }
            if (isHeld) held.Add(Comparable(backup.FilePath));
        }
        return held;
    }

    /// <summary>The working folder a courses folder is in.</summary>
    internal static string WorkingFolderOf(string coursesDirectory) =>
        Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(coursesDirectory))) ?? coursesDirectory;

    /// <summary>
    /// A name's stamp, which is this computer's own time, in UTC. In the hour
    /// that comes twice in the autumn .NET answers the later one, which only
    /// keeps a backup longer.
    /// </summary>
    internal static DateTime StampInUtc(DateTime backedUpAt) =>
        DateTime.SpecifyKind(backedUpAt, DateTimeKind.Local).ToUniversalTime();

    // ---- Functions: other programs -------------------------------------------------

    /// <summary>What other programs may still need of a working folder's backups.</summary>
    internal sealed record NeededByOthers
    {
        /// <summary>The backups their held-backup records name.</summary>
        public HashSet<string> BackupPaths { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>The courses they are building, copying or may be putting back.</summary>
        public HashSet<string> Courses { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>When the first of their open assistant sessions began, to the second, in UTC.</summary>
        public DateTime? EarliestSessionUtc { get; set; }
    }

    /// <summary>
    /// What other programs may still need, or null when it cannot be told:
    /// something of theirs is there and does not read. Stricter than
    /// <see cref="HeldBackups.For"/>, which lets go of what does not read,
    /// because this one is asked before Plantoir removes a backup by itself.
    /// </summary>
    internal static NeededByOthers? WhatOtherProgramsMayNeed(string workspacePath)
    {
        var needed = new NeededByOthers();
        string directory = Path.Combine(Workspace.CoursesDirectory(workspacePath), ".internal", "activity");
        string[] files;
        try { files = Directory.GetFiles(directory); }
        catch (DirectoryNotFoundException) { return needed; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }

        foreach (string file in files)
        {
            string name = Path.GetFileName(file);
            int? recordPid = HeldBackups.PidOfRecord(name);
            (string Course, string Kind, int Pid)? lease = recordPid is null ? LeaseNamed(name) : null;
            if ((recordPid ?? lease?.Pid) is not { } pid || pid == Environment.ProcessId) continue;
            if (lease is { } other && other.Kind is not (WorkLease.Assisting or WorkLease.Building or WorkLease.Copying)) continue;
            if (!AProcessHasTheNumber(pid)) continue;

            string text;
            try { text = recordPid is null ? LeaseFiles.Read(file) : File.ReadAllText(file); }
            catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { continue; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Gone while it was asked for: its owner has let go.
                if (!File.Exists(file)) continue;
                return null;
            }
            if (lease is not { } found)
            {
                string path = text.Trim();
                if (path.Length == 0) return null;
                needed.BackupPaths.Add(path);
                continue;
            }
            (string? ownerName, string? start) = WorkLease.ReadBody(text);
            if (ownerName is null) return null;
            if (!WorkLease.OwnerIsAlive(pid, ownerName, start, found.Kind)) continue;
            if (found.Kind is WorkLease.Building or WorkLease.Copying)
            {
                needed.Courses.Add(found.Course);
                continue;
            }
            if (MomentToTheSecond(text) is not { } began) return null;
            if (needed.EarliestSessionUtc is not { } soFar || began < soFar) needed.EarliestSessionUtc = began;
        }
        return needed;
    }

    /// <summary><c>&lt;COURSE&gt;.&lt;kind&gt;.&lt;pid&gt;.lease</c>, read from the end: a course's code may hold dots.</summary>
    private static (string Course, string Kind, int Pid)? LeaseNamed(string fileName)
    {
        string[] parts = fileName.Split('.');
        if (parts.Length < 4 || !parts[^1].Equals("lease", StringComparison.OrdinalIgnoreCase)) return null;
        if (!int.TryParse(parts[^2], NumberStyles.None, CultureInfo.InvariantCulture, out int pid)) return null;
        return (string.Join(".", parts[..^3]), parts[^3].ToLowerInvariant(), pid);
    }

    /// <summary>Whether any process has this number now. A number handed on to another program only keeps a backup longer.</summary>
    private static bool AProcessHasTheNumber(int pid)
    {
        try
        {
            using Process owner = Process.GetProcessById(pid);
            return true;
        }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return true; }
    }

    /// <summary>A lease's moment (its third line, UTC) without its fraction of a second, or null.</summary>
    internal static DateTime? MomentToTheSecond(string leaseBody)
    {
        string[] lines = leaseBody.Replace("\r", "").Split('\n');
        string moment = lines.Length > 2 ? lines[2].Trim() : "";
        if (moment.Length < 20 || !moment.EndsWith('Z')) return null;
        return DateTime.TryParseExact(moment[..19], "yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture,
                                      DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTime began)
            ? began : null;
    }

    // ---- Functions: tests ----------------------------------------------------------

    /// <summary>For tests: whether anything here holds this backup.</summary>
    internal static bool IsHeldHere(string backupPath)
    {
        string path = Comparable(backupPath);
        lock (Gate) return s_held.ContainsKey(path) || s_waitingForTheirPass.ContainsKey(path);
    }
}
