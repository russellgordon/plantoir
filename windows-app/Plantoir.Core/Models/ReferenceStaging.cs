using System.ComponentModel;
using System.Runtime.InteropServices;
using Plantoir.Core.Assist;

namespace Plantoir.Core.Models;

/// <summary>
/// Where a reference course is MADE before it exists (#241/#244/#245): a
/// hidden <c>courses/.plantoir-importing-&lt;FOLDER&gt;</c>, renamed into place
/// last, so nothing under <c>courses/</c> is ever a course that is not already
/// a reference course (<c>referenceCourses.importing.nothingIsVisibleUntilItIsSafe</c>).
/// Used by BOTH ways one is made — Keep a Copy and the import.
///
/// <para><b>Claiming is ONE act, and only the claimer ever removes a staging
/// folder</b> (<c>oneImportPerCourseAtATime</c>): (1) already claimed in THIS
/// app — another window — is refused; (2) take our lease, THEN look for
/// another process's live lease; (3) clear a leftover nobody live owns, and
/// one that will not go means not started; (4) make the folder EXCLUSIVELY
/// (<c>CreateDirectoryW</c>, which refuses an existing folder atomically —
/// .NET's <c>Directory.CreateDirectory</c> does not), and a folder already
/// there means somebody slipped in. Every answer but "claimed" gives our
/// lease back and removes nothing it did not put there.</para>
/// </summary>
public static class ReferenceStaging
{
    public const string Prefix = ".plantoir-importing-";

    public enum Outcome { Claimed, Refused, CouldNotStart }

    /// <summary>What a claim came to. <c>Reason</c> is the sentence for a teacher, or null when claimed.</summary>
    public sealed record Claim(Outcome Outcome, string? Reason)
    {
        /// <summary>It could not start because the disk is full, which an import says in its own words (<c>importing.whenTheDiskFills</c>, #595).</summary>
        public bool DiskIsFull { get; init; }
    }

    /// <summary>What making the folder answered; <c>NoRoom</c> is a failure because the disk is full.</summary>
    public enum CreateAnswer { Made, AlreadyThere, Failed, NoRoom }

    private static readonly HashSet<string> Claimed = new(StringComparer.Ordinal);
    private static readonly object Gate = new();

    public static string StagingName(string folderName) => Prefix + folderName;

    public static bool IsStagingName(string name) =>
        name.StartsWith(Prefix, StringComparison.Ordinal) && name.Length > Prefix.Length;

    public static string FolderNameFromStaging(string stagingName) => stagingName[Prefix.Length..];

    public static string ActivityDirectory(string coursesDirectory) =>
        Path.Combine(coursesDirectory, ".internal", "activity");

    public static string LeaseName(string folderName) => $"{folderName}.import.{Environment.ProcessId}.lease";

    /// <summary>
    /// The in-app key: the courses folder's REAL path (links resolved, the
    /// disk's own spelling) plus the staging name in lower case, so two
    /// windows that reached one working folder by different spellings are one
    /// claim. NTFS is case-insensitive, so the path is folded too.
    /// </summary>
    public static string ClaimKey(string coursesDirectory, string folderName) =>
        FolderContainers.PhysicalPath(coursesDirectory).TrimEnd('\\').ToUpperInvariant()
        + "\\" + StagingName(folderName).ToLowerInvariant();

    /// <summary>Claims the staging folder for <paramref name="folderName"/>. See the class summary for the order.</summary>
    /// <param name="refusalSentence">What a teacher is told when somebody else is making it.</param>
    /// <param name="removeLeftover">Clears a leftover; the default unlocks, then removes. Injected by the contract cases.</param>
    /// <param name="create">Makes the folder exclusively. Injected by the contract cases.</param>
    public static Claim TryClaim(string coursesDirectory, string folderName, string refusalSentence,
        Func<string, bool>? removeLeftover = null, Func<string, (CreateAnswer Answer, string? Reason)>? create = null)
    {
        removeLeftover ??= Remove;
        create ??= CreateExclusively;
        string key = ClaimKey(coursesDirectory, folderName);
        string staging = Path.Combine(coursesDirectory, StagingName(folderName));
        lock (Gate)
        {
            if (Claimed.Contains(key)) return new Claim(Outcome.Refused, refusalSentence);

            TakeLease(coursesDirectory, folderName);
            if (SomeoneIsWorkingOn(coursesDirectory, folderName, ignoringMyself: true))
            {
                ReleaseLease(coursesDirectory, folderName);
                return new Claim(Outcome.Refused, refusalSentence);
            }
            if (Directory.Exists(staging) || File.Exists(staging))
            {
                if (!removeLeftover(staging))
                {
                    ReleaseLease(coursesDirectory, folderName);
                    return new Claim(Outcome.CouldNotStart, ReferenceImport.LeftoverInTheWay);
                }
            }
            var (answer, reason) = create(staging);
            switch (answer)
            {
                case CreateAnswer.Made:
                    Claimed.Add(key);
                    return new Claim(Outcome.Claimed, null);
                case CreateAnswer.AlreadyThere:
                    ReleaseLease(coursesDirectory, folderName);
                    return new Claim(Outcome.Refused, refusalSentence);
                default:
                    ReleaseLease(coursesDirectory, folderName);
                    return new Claim(Outcome.CouldNotStart, reason ?? "") { DiskIsFull = answer == CreateAnswer.NoRoom };
            }
        }
    }

    /// <summary>
    /// Claims <paramref name="folderName"/>, or when another window or another
    /// copy of Plantoir is already making it, the next free name the Finder's
    /// way (#912 night-5w, the mac's <c>claimTheNextFreeName</c>; Russell:
    /// "Treat it like the Finder. The second instance becomes “ICS3U 2”"):
    /// "ICS3U-2025 2", then "ICS3U-2025 3", passing over a name that is claimed
    /// or, from 2 on, already a folder in any case. Nothing is refused for a
    /// clash, so nothing is said. The plain name is never passed over for a
    /// folder: the caller refuses that before it claims. The loop ends: every
    /// name it passes is a claim or a folder, and there are only so many of
    /// either.
    /// </summary>
    /// <param name="passingOverAFolderThere">True for a course brought back from Archived (#1162, ruling 213 number 2), which refuses nothing: a plain name that is already a folder is passed over too.</param>
    /// <returns>The claim (Claimed or CouldNotStart, never Refused) and the name it is for.</returns>
    public static (Claim Claim, string FolderName) ClaimTheNextFreeName(string coursesDirectory, string folderName, bool passingOverAFolderThere = false)
    {
        var folderNamesInLowerCase = new HashSet<string>(StringComparer.Ordinal);
        if (Directory.Exists(coursesDirectory))
        {
            foreach (string entry in Directory.EnumerateFileSystemEntries(coursesDirectory))
                folderNamesInLowerCase.Add(Path.GetFileName(entry).ToLowerInvariant());
        }
        int number = passingOverAFolderThere && folderNamesInLowerCase.Contains(folderName.ToLowerInvariant()) ? 2 : 1;
        while (true)
        {
            string candidate = folderName;
            if (number > 1)
            {
                candidate = $"{folderName} {number}";
                if (folderNamesInLowerCase.Contains(candidate.ToLowerInvariant()))
                {
                    number++;
                    continue;
                }
            }
            var claim = TryClaim(coursesDirectory, candidate, refusalSentence: "");
            if (claim.Outcome != Outcome.Refused) return (claim, candidate);
            number++;
        }
    }

    /// <summary>Gives a claim back: forgets it in this app and removes our lease. Never touches the folder.</summary>
    public static void GiveBack(string coursesDirectory, string folderName)
    {
        lock (Gate) Claimed.Remove(ClaimKey(coursesDirectory, folderName));
        ReleaseLease(coursesDirectory, folderName);
    }

    /// <summary>Whether this app holds the claim on that folder name now (#826: the settle of an unfinished replace).</summary>
    internal static bool IsClaimedInThisApp(string coursesDirectory, string folderName)
    {
        lock (Gate) return Claimed.Contains(ClaimKey(coursesDirectory, folderName));
    }

    /// <summary>Unlocks, then removes, a staging folder. True when it is gone.</summary>
    public static bool Remove(string staging)
    {
        ReferenceLock.Clear(staging);
        try
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
            else if (File.Exists(staging)) File.Delete(staging);
        }
        catch { }
        return !Directory.Exists(staging) && !File.Exists(staging);
    }

    /// <summary>What a staged folder was going to be (#899 Win-34, the mac's <c>LeftoverKind</c>).</summary>
    public enum LeftoverKind { NewCourse, ExampleCourse, ImportForReference }

    /// <summary>A folder the sweep removed: the name it was going to have, and what it was going to be.</summary>
    public sealed record SweptLeftover(string FolderName, LeftoverKind Kind);

    /// <summary>
    /// Removes the staging folders nobody live owns — what a crash, a quit or
    /// a power cut left — and returns the folder names they were going to
    /// be. Matched on the exact prefix and nothing else: a teacher's own
    /// dot-folder is never ours to take. Unlocks first, because the lock is
    /// applied before the rename and a locked tree refuses to be removed.
    /// </summary>
    public static List<string> SweepLeftovers(string coursesDirectory) =>
        SweepLeftoversNamingEach(coursesDirectory).Select(leftover => leftover.FolderName).ToList();

    /// <summary>
    /// The sweep, saying what each folder it removed was going to be (#899
    /// Win-34): the kind is read from what the folder holds BEFORE it is
    /// removed (<see cref="KindOfLeftover"/>). Removes exactly what
    /// <see cref="SweepLeftovers"/> removes; that is this with the kinds left out.
    /// </summary>
    public static List<SweptLeftover> SweepLeftoversNamingEach(string coursesDirectory)
    {
        var swept = new List<SweptLeftover>();
        List<DirectoryInfo> children;
        try { children = new DirectoryInfo(coursesDirectory).EnumerateDirectories("*", ReferenceLock.Unfiltered).ToList(); }
        catch { return swept; }
        foreach (var child in children.Where(c => IsStagingName(c.Name)))
        {
            string folderName = FolderNameFromStaging(child.Name);
            bool mine;
            lock (Gate) mine = Claimed.Contains(ClaimKey(coursesDirectory, folderName));
            if (mine) continue;
            if (SomeoneIsWorkingOn(coursesDirectory, folderName, ignoringMyself: false)) continue;
            LeftoverKind kind = KindOfLeftover(child.FullName, folderName);
            if (Remove(child.FullName)) swept.Add(new SweptLeftover(folderName, kind));
        }
        return swept;
    }

    /// <summary>
    /// What a staged folder was going to be, from what can be read in it (the
    /// mac's <c>kindOfLeftover</c>). The lease is not asked: it names a
    /// process, never the action. An <c>example_</c> claim is the example
    /// course (no course code holds an underscore); a staged
    /// <c>course_config.json</c> not kept for reference (read strictly, as
    /// <see cref="ReferenceCourse.IsKeptForReference"/> reads it) in a folder
    /// named exactly its course code upper-cased is a new course; anything
    /// else is an import. A copy or import kept for reference that stopped
    /// part way still holds the live course's settings unmarked (the mark is
    /// written last), but its folder is the name
    /// <see cref="ReferenceCourse.ProposedFolderName"/> gives (a year or
    /// -REF) or the name of the reference course it replaces, never the bare
    /// code (#899 U4d-78fix). Settings that cannot be read make an import.
    /// </summary>
    public static LeftoverKind KindOfLeftover(string staging, string folderName)
    {
        if (folderName.StartsWith(Plantoir.Core.Scripting.NewCourseCreator.ExampleClaimPrefix, StringComparison.Ordinal))
            return LeftoverKind.ExampleCourse;
        CourseConfiguration settings;
        try { settings = CourseConfiguration.Load(Path.Combine(staging, "course_config.json")); }
        catch { return LeftoverKind.ImportForReference; }
        if (settings.KeptForReference) return LeftoverKind.ImportForReference;
        if (folderName != settings.CourseCode.ToUpperInvariant()) return LeftoverKind.ImportForReference;
        return LeftoverKind.NewCourse;
    }

    /// <summary>The one line the sweep writes for imports (<c>unfinished import for reference tidied away</c>).</summary>
    public static string SweptTrailLine(IReadOnlyList<string> folderNames) =>
        $"tidied away {(folderNames.Count == 1 ? "an unfinished import" : "unfinished imports")} left behind by an earlier run — {string.Join(", ", folderNames)}";

    /// <summary>
    /// The trail lines for what one sweep removed (#899 Win-34, the mac's
    /// <c>trailLines(for:)</c>, Russell's words, Q-L1, 2026-12-12): one line
    /// for each new course and for each example leftover, and today's one line
    /// for all the imports together.
    /// </summary>
    public static List<string> TrailLines(IReadOnlyList<SweptLeftover> swept)
    {
        var lines = new List<string>();
        var importNames = new List<string>();
        foreach (var leftover in swept)
        {
            switch (leftover.Kind)
            {
                case LeftoverKind.NewCourse:
                    lines.Add($"tidied away a new course that was not finished — {leftover.FolderName}");
                    break;
                case LeftoverKind.ExampleCourse:
                    lines.Add("tidied away the example course, which was not finished");
                    break;
                default:
                    importNames.Add(leftover.FolderName);
                    break;
            }
        }
        if (importNames.Count > 0) lines.Add(SweptTrailLine(importNames));
        return lines;
    }

    // ---- The lease ------------------------------------------------------------

    private static void TakeLease(string coursesDirectory, string folderName)
    {
        try
        {
            string folder = ActivityDirectory(coursesDirectory);
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, LeaseName(folderName));
            string temporary = path + ".tmp";
            File.WriteAllText(temporary, WorkLease.LeaseBody(withStart: true));
            LeaseFiles.Write(path, () => File.Move(temporary, path, overwrite: true));   // a reader never meets half a lease
        }
        catch { /* an unwritable folder: the in-app set and the exclusive create still hold */ }
    }

    private static void ReleaseLease(string coursesDirectory, string folderName)
    {
        LeaseFiles.Remove(Path.Combine(ActivityDirectory(coursesDirectory), LeaseName(folderName)));
    }

    /// <summary>
    /// Whether another LIVE process holds an import lease on this folder name.
    /// A lease whose owner is gone is removed on the way past.
    /// </summary>
    public static bool SomeoneIsWorkingOn(string coursesDirectory, string folderName, bool ignoringMyself)
    {
        IEnumerable<string> leases;
        try { leases = Directory.EnumerateFiles(ActivityDirectory(coursesDirectory), "*.lease").ToList(); }
        catch { return false; }
        string prefix = folderName + ".import.";
        bool someoneIsAlive = false;
        foreach (string lease in leases)
        {
            string name = Path.GetFileName(lease);
            if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            if (!int.TryParse(name[prefix.Length..^".lease".Length], out int pid)) continue;
            if (ignoringMyself && pid == Environment.ProcessId) continue;
            string text;
            try { text = LeaseFiles.Read(lease); } catch { someoneIsAlive = true; continue; }   // cannot tell: alive
            var (recordedName, recordedStart) = WorkLease.ReadBody(text);
            if (WorkLease.OwnerIsAlive(pid, recordedName, recordedStart, WorkLease.Importing)) { someoneIsAlive = true; continue; }
            try { File.Delete(lease); } catch { }
        }
        return someoneIsAlive;
    }

    // ---- Making the folder exclusively ------------------------------------------

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "CreateDirectoryW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateDirectoryNative(string path, IntPtr securityAttributes);

    private const int ErrorAlreadyExists = 183;

    /// <summary>Makes the folder, refusing one that is already there — atomically, in one system call.</summary>
    public static (CreateAnswer Answer, string? Reason) CreateExclusively(string staging)
    {
        if (CreateDirectoryNative(staging, IntPtr.Zero)) return (CreateAnswer.Made, null);
        int error = Marshal.GetLastWin32Error();
        if (error == ErrorAlreadyExists) return (CreateAnswer.AlreadyThere, null);
        return (ReferenceImport.IsAFullDisk(error) ? CreateAnswer.NoRoom : CreateAnswer.Failed, new Win32Exception(error).Message);
    }

    /// <summary>For tests: forget every in-app claim.</summary>
    internal static void ForgetEveryClaimForTesting()
    {
        lock (Gate) Claimed.Clear();
    }

    /// <summary>For tests: claim a key in this app without making anything, as another window would.</summary>
    internal static void ClaimInThisAppForTesting(string coursesDirectory, string folderName)
    {
        lock (Gate) Claimed.Add(ClaimKey(coursesDirectory, folderName));
    }
}
