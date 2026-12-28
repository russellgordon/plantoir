using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>
/// Where a section's BUILT WEBSITE is kept — which on Windows is not inside the
/// working folder.
///
/// <para>A built site is DERIVED: every file in it comes from the teacher's
/// notes and can be made again. Nothing outside Plantoir knows that, so a
/// cloud-synced folder uploads every build against the teacher's quota, a
/// backup copies it, and a folder handed to a colleague carries it. Windows
/// moved builds out to <c>%LOCALAPPDATA%\Plantoir\builds\{folder id}</c> in
/// GUI-IMPROVEMENTS row 290, and keeps its flat layout — the mac's symlink is
/// a mac answer to a mac problem (a container that mounts only
/// <c>courses/</c>) and is deliberately not copied. See
/// <c>shared-rules.json</c> → <c>buildOutputLocation</c>.</para>
///
/// <para><b>This type exists because nothing in the app knew that path.</b>
/// Only the launchers and the Python did, so <see cref="BuildFreshness"/> went
/// on reading <c>&lt;course&gt;\.merged_output\…</c> — the pre-row-290
/// location — long after Windows stopped writing there, and nothing could
/// clear a course's build when the course was archived.</para>
///
/// <para><b>Every method except <see cref="BuildsRootFor"/> takes the ROOT
/// rather than the working folder</b>, so a caller computes it once and a TEST
/// can hand over a temporary directory. Deriving the root inside each method
/// would have every test writing into the real
/// <c>%LOCALAPPDATA%\Plantoir\builds</c> — the same mistake that put 263
/// lines about a fixture course into a teacher's real activity trail.</para>
/// </summary>
public static class BuildOutputLocation
{
    /// <summary>
    /// The builds root for a working folder:
    /// <c>%LOCALAPPDATA%\Plantoir\builds\{folder id}</c>.
    ///
    /// <para>The id comes from <see cref="FolderContainers.FolderIdentifier"/>
    /// rather than from a second hash of its own — the launcher computes the
    /// same value as <c>$WORKDIR_ID</c>, and two derivations are how they
    /// would come apart.</para>
    ///
    /// <para><c>PLANTOIR_BUILD_ROOT</c> is honoured when set, which the
    /// contract's <c>windowsLocation</c> describes. In practice that is a TEST
    /// HOOK rather than a runtime path: the app never sets it, and the
    /// launchers overwrite it unconditionally in <c>Enter-NativeRuntime</c>.
    /// Said plainly so the next reader does not conclude the app is the one
    /// setting it.</para>
    /// </summary>
    public static string BuildsRootFor(string workingFolderPath)
    {
        string? overridden = Environment.GetEnvironmentVariable("PLANTOIR_BUILD_ROOT");
        if (!string.IsNullOrWhiteSpace(overridden)) return overridden!;

        return AppDataRoot.Combine("builds", FolderContainers.FolderIdentifier(workingFolderPath));
    }

    /// <summary>
    /// Where the LAUNCHERS wrote this working folder's builds — and so where
    /// anything a build leaves for the app to read (a section's
    /// <c>.problems.json</c>, #734) is: <c>$env:LOCALAPPDATA\Plantoir\builds\{folder id}</c>,
    /// computed exactly as <c>Enter-NativeRuntime</c> in <c>preview.ps1</c>,
    /// <c>deploy.ps1</c> and <c>setup.ps1</c> computes it.
    /// </summary>
    /// <remarks>
    /// <para><b>Why a second function beside <see cref="BuildsRootFor"/>.</b>
    /// The two agree for every teacher. They part under <c>--state-dir</c>
    /// (#664): <see cref="BuildsRootFor"/> follows <see cref="AppDataRoot"/>,
    /// which the flag redirects, while the launchers compute the root from
    /// the REAL <c>LOCALAPPDATA</c> and are not told about the redirect (only
    /// their trail lines follow it, #682). And <c>PLANTOIR_BUILD_ROOT</c>,
    /// which <see cref="BuildsRootFor"/> honours, is OVERWRITTEN by every
    /// launcher before the Python reads it — so it never moves where a build
    /// is written, and this function ignores it.</para>
    ///
    /// <para><b>Read-only by intent.</b> It names where a build's records ARE;
    /// nothing should write or delete through it. The readers that still use
    /// <see cref="BuildsRootFor"/> — <see cref="BuildFreshness"/> (Deploy's
    /// rebuild question), <c>PreviewedPageSource.ListPathFor</c> (#690's page
    /// list for Open in Obsidian) and <c>AssistWorkspace.LegacyMarkerHomes</c>
    /// — read the redirected root under <c>--state-dir</c> and find nothing
    /// there. Left as they are, deliberately, and said in
    /// documentation/12-windows-app.md → "Which builds root the Problems tab
    /// reads": nothing proves any of them wrong for a teacher, and each one's
    /// "found nothing" is a safe answer (a rebuild, an empty page list, a
    /// marker not moved).</para>
    /// </remarks>
    public static string WhereTheLaunchersBuild(string workingFolderPath)
    {
        return Path.Combine(AppDataRoot.AsTheLaunchersSeeIt, "builds", FolderContainers.FolderIdentifier(workingFolderPath));
    }

    /// <summary>
    /// Where a course's built sites are kept:
    /// <c>…\builds\{id}\{COURSE}</c>.
    /// </summary>
    public static string ForCourse(string buildsRoot, string courseCode) =>
        Path.Combine(buildsRoot, courseCode);

    /// <summary>
    /// One section's built site: <c>…\builds\{id}\{COURSE}\section{N}</c>.
    /// </summary>
    public static string ForSection(string buildsRoot, string courseCode, int sectionNumber) =>
        Path.Combine(ForCourse(buildsRoot, courseCode), "section" + sectionNumber);

    /// <summary>
    /// The page a freshness check reads:
    /// <c>…\section{N}\public\index.html</c>.
    /// </summary>
    public static string BuiltIndexFor(string buildsRoot, string courseCode, int sectionNumber) =>
        Path.Combine(ForSection(buildsRoot, courseCode, sectionNumber), "public", "index.html");

    /// <summary>
    /// The BUILD WORKSPACE for a course — <c>…\builds\{id}\work\{COURSE}</c>,
    /// where the Quartz project and its <c>node_modules</c> live and what a
    /// preview actually serves from.
    ///
    /// <para>Separate from <see cref="ForCourse"/> and easy to forget: clearing
    /// a course's built site without clearing its workspace leaves the half
    /// that a preview serves and that <c>preview.ps1 --stop</c> hunts by
    /// path.</para>
    /// </summary>
    public static string WorkspaceForCourse(string buildsRoot, string courseCode) =>
        Path.Combine(buildsRoot, "work", courseCode);

    /// <summary>One section's build workspace.</summary>
    public static string WorkspaceForSection(string buildsRoot, string courseCode, int sectionNumber) =>
        Path.Combine(WorkspaceForCourse(buildsRoot, courseCode), "section" + sectionNumber);

    /// <summary>
    /// Throw away a course's built site AND its build workspace.
    ///
    /// <para><b>Why anything deletes a build at all.</b> A built site outlives
    /// the content it was made from. Archive a course and restore it later —
    /// or restore a backup over it — and the notes that come back can be OLDER
    /// than the site standing outside, so a freshness check comparing dates
    /// says "already up to date" and the next publish puts last month's pages
    /// online. The mac has the same rule and reaches it a different way: there
    /// a build with no symlink pointing at it is cleared rather than reused.
    /// Windows has no link, so the clearing has to be explicit at each of the
    /// moments a course's content is replaced.</para>
    ///
    /// <para>Nothing here is a teacher's own work: everything under the builds
    /// root is derived, and the site markers (<c>.netlify_sites</c>,
    /// <c>.cloudflare_sites</c>) and publish stamps (<c>.publish_state</c>)
    /// live under the COURSE folder, not here. The cost of being wrong is one
    /// rebuild.</para>
    ///
    /// <para>Best-effort by design: a locked file — a preview still serving, a
    /// virus scanner mid-read — must not turn "archive this course" into an
    /// error. A build that survives is stale rather than dangerous, because
    /// whatever left it locked is still running and will be rebuilt over.</para>
    /// </summary>
    public static void DiscardBuildsFor(string buildsRoot, string courseCode)
    {
        if (WouldCollideWithEveryCourse(courseCode)) return;
        Discard(ForCourse(buildsRoot, courseCode));
        Discard(WorkspaceForCourse(buildsRoot, courseCode));
    }

    /// <summary>
    /// The folder of kept copies of geogebra.org sketches beside a course's
    /// built sites (<c>shared-rules.json</c> →
    /// <c>buildOutputLocation.keptCopiesSurviveTheClear.folder</c>, pinned by
    /// a test; the mac's <c>keptCopiesFolderName</c>). <c>scripts/geogebra.py</c>
    /// reads and writes it under <c>PLANTOIR_BUILD_ROOT\&lt;CODE&gt;</c>.
    /// </summary>
    public const string KeptCopiesFolderName = ".geogebra-cache";

    /// <summary>
    /// Throw away a course's BUILT SITES and its build workspace, and keep its
    /// kept copies of geogebra.org sketches (#805, the mac's #789
    /// <c>discardBuiltSites</c>). Used by a restore from a backup, whose pages
    /// may be older than the built site (so the site goes, as
    /// <see cref="DiscardBuildsFor(string, string)"/> explains) but whose
    /// fences still name the same sketches: a kept copy is named by the key of
    /// the fence that asked for it, so it is right for any page that still
    /// carries that fence. Cleared with the rest, a copy comes back only while
    /// the computer is online, and offline the sketch is a folder problem.
    ///
    /// <para>Only a REAL folder is kept: a <c>.geogebra-cache</c> that is a
    /// file, a junction, a symbolic link or a link to itself goes with the
    /// rest, and removing a link never touches what it points at
    /// (<c>keptCopiesSurviveTheClear</c>'s cases). A course builds folder that
    /// is ITSELF a link is never enumerated: only the link goes, exactly as
    /// <see cref="DiscardBuildsFor(string, string)"/> removes it (the plan
    /// review's P5 M1: enumerating it would delete what it points at).
    /// Best-effort, like every discard here.</para>
    ///
    /// <para>Archiving a course or a section still discards everything,
    /// deliberately, on both platforms.</para>
    /// </summary>
    public static void DiscardBuiltSitesFor(string buildsRoot, string courseCode)
    {
        if (WouldCollideWithEveryCourse(courseCode)) return;
        string course = ForCourse(buildsRoot, courseCode);
        Discard(WorkspaceForCourse(buildsRoot, courseCode));
        FileAttributes attributes;
        try { attributes = File.GetAttributes(course); }
        catch { return; }                                              // nothing there
        if ((attributes & FileAttributes.Directory) == 0 || (attributes & FileAttributes.ReparsePoint) != 0)
        {
            DiscardEntry(course);                                      // a file, or a link: only it goes
            return;
        }
        List<FileSystemInfo> entries;
        try { entries = new DirectoryInfo(course).EnumerateFileSystemInfos("*", ReferenceLock.Unfiltered).ToList(); }
        catch { return; }
        foreach (var entry in entries)
        {
            if (IsARealKeptCopiesFolder(entry)) continue;
            try { CourseRestorer.DeleteTree(entry.FullName); }
            catch { /* best-effort, as Discard */ }
        }
    }

    private static bool IsARealKeptCopiesFolder(FileSystemInfo entry) =>
        string.Equals(entry.Name, KeptCopiesFolderName, StringComparison.Ordinal)
        && (entry.Attributes & FileAttributes.Directory) != 0
        && (entry.Attributes & FileAttributes.ReparsePoint) == 0;

    /// <summary>
    /// Carries a course's builds folder to its new code when the course is
    /// renamed (#805; the mac's <c>moveBuild</c>, minus the link Windows does
    /// not have): <c>builds\&lt;id&gt;\&lt;OLD&gt;</c> becomes
    /// <c>builds\&lt;id&gt;\&lt;NEW&gt;</c>, built sites and kept copies of
    /// geogebra.org sketches together, because a rename should not cost a
    /// teacher their website (<c>buildOutputLocation.aBuildWithNoLinkIsNotAdopted.renameIsTheException</c>)
    /// and the copies are right for the same fences under either name. A
    /// folder already under the new code (a course of that name removed
    /// earlier) is stale and is replaced. The OLD code's build workspace is
    /// discarded: it is made again, and its Quartz project may name the old
    /// code. Best-effort: a builds folder something still holds open stays
    /// where it is, as it did before this existed.
    ///
    /// <para>What is discarded is renamed aside WHOLE and only then deleted
    /// (#1156's review, M1): a preview's server runs inside the workspace, so
    /// a delete in place stops half way, and the builder reuses a workspace it
    /// finds and never mends one. Refused the rename, it is left whole under
    /// its own code, which it still fits. Only the renames are done here; the
    /// delete, thousands of files, goes on in the background
    /// (<see cref="DiscardWhatWasSetAside"/>), so no step and no hold of the
    /// Undo list waits for it.</para>
    ///
    /// <para>Only a REAL folder is moved; one that is a link is removed as a
    /// link (never what it points at), since a link left under the old code
    /// names nothing.</para>
    /// </summary>
    /// <returns>The background delete, for a test to await; it never fails.</returns>
    public static Task MoveBuild(string buildsRoot, string oldCode, string newCode)
    {
        if (WouldCollideWithEveryCourse(oldCode) || WouldCollideWithEveryCourse(newCode)) return Task.CompletedTask;
        if (string.Equals(oldCode, newCode, StringComparison.OrdinalIgnoreCase)) return Task.CompletedTask;   // one folder on NTFS
        SetAside(buildsRoot, WorkspaceForCourse(buildsRoot, oldCode));
        CarryTheBuiltSites(buildsRoot, ForCourse(buildsRoot, oldCode), ForCourse(buildsRoot, newCode));
        return DiscardWhatWasSetAside(buildsRoot);
    }

    /// <summary>The built sites' folder itself, for <see cref="MoveBuild"/>.</summary>
    private static void CarryTheBuiltSites(string buildsRoot, string source, string target)
    {
        FileAttributes attributes;
        try { attributes = File.GetAttributes(source); }
        catch { return; }
        if ((attributes & FileAttributes.Directory) == 0 || (attributes & FileAttributes.ReparsePoint) != 0)
        {
            DiscardEntry(source);
            return;
        }
        if (!SetAside(buildsRoot, target)) return;
        try { Directory.Move(source, target); }
        catch { /* best-effort: see MoveBuild */ }
    }

    /// <summary>How a folder set aside to be deleted is named, at the top of a builds root (a course code never starts with a full stop).</summary>
    private const string SetAsidePrefix = ".discarded-";

    /// <summary>One delete of what was set aside at a time in this process: two at once would stop each other half way.</summary>
    private static readonly object SetAsideGate = new();

    /// <summary>
    /// Renames a folder aside in one move, to be deleted by
    /// <see cref="DiscardWhatWasSetAside"/>. True when nothing is left at
    /// <paramref name="path"/>; false, with every file still there, when
    /// something in it is in use.
    /// </summary>
    private static bool SetAside(string buildsRoot, string path)
    {
        try
        {
            if (!Directory.Exists(path) && !File.Exists(path)) return true;
            Directory.Move(path, Path.Combine(buildsRoot, SetAsidePrefix + Guid.NewGuid().ToString("N")));
            return true;
        }
        catch { return false; }
    }

    /// <summary>
    /// Deletes everything set aside in a builds root, in the background: what
    /// <see cref="MoveBuild"/> just set aside, and what a Plantoir that closed
    /// before it was done left behind. Asked again each time a preview or a
    /// deploy names its report, beside <see cref="DiscardLeftoverReportFiles"/>.
    /// Never fails.
    /// </summary>
    public static Task DiscardWhatWasSetAside(string buildsRoot) => Task.Run(() =>
    {
        lock (SetAsideGate)
        {
            string[] leftovers;
            try { leftovers = Directory.GetFileSystemEntries(buildsRoot, SetAsidePrefix + "*"); }
            catch (Exception) { return; }
            foreach (string leftover in leftovers) DiscardEntry(leftover);
        }
    });

    /// <summary>
    /// The builds folder goes with the course when a Rename Course step is
    /// made, undone or redone (#1156, the mac's <c>followRenamedCourse</c>,
    /// #1074): to the new code's place, or back to the old's. Called once
    /// every file of the step is in and BEFORE the step is closed, by the door
    /// and by recovery when it closes a cut-off step as finished, so a stop
    /// between the course's move and this one leaves a step recovery still
    /// finishes. Called twice, the second moves nothing. A step recovery
    /// closes any other way goes to <see cref="BringTheSiteToItsCourse"/>.
    ///
    /// <para>The codes are the folder names of the step's own move,
    /// <c>courses/&lt;OLD&gt;</c> to <c>courses/&lt;NEW&gt;</c>; no other step
    /// moves a course's own folder. (Not read from its <c>course_code</c>
    /// edit, as the mac does: here a settings file the member rule cannot move
    /// is written whole, and its rename carries the site too.) Never throws: a
    /// builds folder held open stays where it is, as <see cref="MoveBuild"/>
    /// says, and costs one build from scratch.</para>
    /// </summary>
    internal static void FollowRenamedCourse(IReadOnlyList<UndoOp> ops, bool backward, string workingFolderPath)
    {
        if (workingFolderPath.Length == 0) return;
        if (CodesOfARename(ops) is not { } codes) return;
        (string oldCode, string newCode) = codes;
        string leaving = backward ? newCode : oldCode;
        string current = backward ? oldCode : newCode;
        try
        {
            // Only to where the course really is.
            if (!Directory.Exists(Path.Combine(workingFolderPath, "courses", current))) return;
            _ = MoveBuild(BuildsRootFor(workingFolderPath), leaving, current);   // its delete goes on in the background
        }
        catch (Exception) { /* the step is made: a site left behind costs one build */ }
    }

    /// <summary>
    /// After recovery closes a cut-off Rename Course any other way than as
    /// finished (#1158, the mac's <c>bringTheSiteToItsCourse</c>): the builds
    /// folder goes to the code the course's folder is under now, whichever way
    /// it was being carried. An Undo that left alone a deploy set for later
    /// whose moment had gone by, cut off once the site had moved, is put back
    /// this way.
    ///
    /// <para>Moved only when the one builds folder of the two codes is under
    /// the other: with one already under the course's own code the site never
    /// left it, and what is under the other is not this course's. Never
    /// throws, as <see cref="FollowRenamedCourse"/>.</para>
    /// </summary>
    internal static void BringTheSiteToItsCourse(IReadOnlyList<UndoOp> ops, string workingFolderPath)
    {
        if (workingFolderPath.Length == 0) return;
        if (CodesOfARename(ops) is not { } codes) return;
        try
        {
            bool isUnderTheOldCode = Directory.Exists(Path.Combine(workingFolderPath, "courses", codes.Old));
            bool isUnderTheNewCode = Directory.Exists(Path.Combine(workingFolderPath, "courses", codes.New));
            if (isUnderTheOldCode == isUnderTheNewCode) return;
            string codeNow = isUnderTheNewCode ? codes.New : codes.Old;
            string otherCode = isUnderTheNewCode ? codes.Old : codes.New;
            string buildsRoot = BuildsRootFor(workingFolderPath);
            if (Directory.Exists(ForCourse(buildsRoot, codeNow))) return;
            if (!Directory.Exists(ForCourse(buildsRoot, otherCode))) return;
            _ = MoveBuild(buildsRoot, otherCode, codeNow);   // its delete goes on in the background
        }
        catch (Exception) { /* the step is settled: a site left behind costs one build */ }
    }

    /// <summary>The folder names a Rename Course step moves its course between, from the step's own move; null for a step that moves no course's folder.</summary>
    internal static (string Old, string New)? CodesOfARename(IReadOnlyList<UndoOp> ops)
    {
        (string Old, string New)? codes = null;
        foreach (UndoOp op in ops)
        {
            if (op.Kind == UndoOp.Move && op.ListingSha is not null
                && CourseFolderName(op.From) is { } from && CourseFolderName(op.To) is { } to)
            {
                codes = (from, to);
            }
        }
        return codes;
    }

    /// <summary><c>&lt;name&gt;</c> for a step's path <c>courses/&lt;name&gt;</c>, null for any other.</summary>
    private static string? CourseFolderName(string? path)
    {
        string[] parts = (path ?? "").Split('/');
        return parts.Length == 2 && parts[0] == "courses" && parts[1].Length > 0 ? parts[1] : null;
    }

    /// <summary>
    /// Throw away ONE section's built site and workspace, leaving the course's
    /// other sections alone.
    /// </summary>
    public static void DiscardBuildsFor(string buildsRoot, string courseCode, int sectionNumber)
    {
        if (WouldCollideWithEveryCourse(courseCode)) return;
        Discard(ForSection(buildsRoot, courseCode, sectionNumber));
        Discard(WorkspaceForSection(buildsRoot, courseCode, sectionNumber));
    }

    /// <summary>
    /// The one course code that must never be discarded by name.
    ///
    /// <para><c>builds\{id}\work</c> holds EVERY course's build workspace, so
    /// a course code of "work" makes <see cref="ForCourse"/> resolve to that
    /// shared directory — and deleting it would pull the ground from under
    /// every other course's preview. Windows filesystems are
    /// case-insensitive, so "Work" and "WORK" are the same collision.</para>
    ///
    /// <para>The layout collision itself is older than this file and lives in
    /// the Python too (<c>toolchain_paths.merged_output_root</c> uses the
    /// course directory's name), but nothing DELETED by that path until now.
    /// Refusing here is the cheap half; the naming is recorded for the mac in
    /// issue #101.</para>
    /// </summary>
    private const string WorkspaceDirectoryName = "work";

    // ---- Naming a builds folder, and sweeping the abandoned ones ----------

    /// <summary>
    /// The file inside a builds folder that names the working folder it
    /// belongs to. The folder's own name is a hash and cannot be reversed,
    /// so without this a sweep could not tell an abandoned builds folder from
    /// a live one. The same name the mac uses.
    /// </summary>
    public const string WorkingFolderMarkerName = "working-folder.txt";

    /// <summary>Where every working folder's builds folder lives, unless a test redirects it.</summary>
    public static string BuildsParent => AppDataRoot.Combine("builds");

    /// <summary>
    /// Writes the marker for one working folder, creating its builds folder
    /// if need be. Written from the APP, not the launchers: the launchers'
    /// <c>Enter-NativeRuntime</c> is defined three times over and has no
    /// automated gate on Windows (<c>verify.sh</c> is bash). What that costs
    /// — a builds folder made by a launcher run without the app — is
    /// recovered by <see cref="AdoptWorkingFolderMarkers"/> on the next
    /// launch. Best-effort: a marker that could not be written costs a
    /// sweep, never a build.
    /// </summary>
    public static void WriteWorkingFolderMarker(string workingFolderPath, string? buildsParent = null)
    {
        try
        {
            // Under BuildsParent, never BuildsRootFor: the latter honours
            // PLANTOIR_BUILD_ROOT, which the sweep does not read, so a marker
            // written there would be one the sweep never finds.
            string builds = Path.Combine(buildsParent ?? BuildsParent, FolderContainers.FolderIdentifier(workingFolderPath));
            Directory.CreateDirectory(builds);
            File.WriteAllText(Path.Combine(builds, WorkingFolderMarkerName),
                              FolderContainers.PhysicalPath(workingFolderPath) + Environment.NewLine);
        }
        catch (Exception) { /* see the summary */ }
    }

    /// <summary>
    /// Names, retroactively, every builds folder that belongs to a working
    /// folder the app can name — the open one, and every remembered window's
    /// — and that has no marker yet, whichever tool created it. After a launch
    /// or two the only unmarked folders left belong to a working folder
    /// nobody has ever opened the app on, and those are left alone rather
    /// than guessed at.
    /// </summary>
    public static void AdoptWorkingFolderMarkers(IEnumerable<string> workingFolders, string? buildsParent = null)
    {
        foreach (string folder in workingFolders)
        {
            if (string.IsNullOrWhiteSpace(folder)) continue;
            try
            {
                if (!Directory.Exists(folder)) continue;
                string builds = Path.Combine(buildsParent ?? BuildsParent, FolderContainers.FolderIdentifier(folder));
                if (!Directory.Exists(builds)) continue;
                if (File.Exists(Path.Combine(builds, WorkingFolderMarkerName))) continue;
                WriteWorkingFolderMarker(folder, buildsParent);
            }
            catch (Exception) { /* best-effort, per folder */ }
        }
    }

    /// <summary>
    /// Deletes the builds folders whose working folder is GONE, and only
    /// those. Once per process, at launch, silently — a teacher cannot see
    /// this, so it leaves no trail line.
    ///
    /// <para>Two guards, and it matters which does what. Only paths under the
    /// home folder are swept: that is the guard for REMOVABLE media — a USB
    /// stick's working folder is <c>E:\…</c>, never under home, and an absent
    /// drive letter answers <c>ERROR_PATH_NOT_FOUND</c> (3), measured, so the
    /// error-code rule alone would NOT save it. (The mac's reasoning exactly:
    /// the home volume is always mounted; a path on another volume might be
    /// back tomorrow.) And "gone" means exactly <c>ERROR_FILE_NOT_FOUND</c>
    /// (2) or <c>ERROR_PATH_NOT_FOUND</c> (3) from the system: that is the
    /// guard for a folder that is present but UNREACHABLE — a network share
    /// that is asleep (53, 1231), a card reader with no card (21), a folder
    /// this account may not read (5, rare on Windows, since bypass-traverse
    /// lets attributes be read past most ACLs) — for which
    /// <c>Directory.Exists</c> also answers false. A OneDrive folder that is
    /// not on this computer just now reads its attributes locally and is
    /// simply present. Anything but those two codes is "may still exist" and
    /// is kept. Erring toward litter is the safe direction.</para>
    ///
    /// <para><b>The folder's toolchain index goes with its builds</b> (#735,
    /// the Windows half of mac #683): <c>&lt;indexFolder&gt;\&lt;entry's
    /// name&gt;.hashes</c>, named by the builds folder's OWN name, which is the
    /// same <see cref="FolderContainers.FolderIdentifier"/>. Never by hashing
    /// the recorded path again: that resolves through a folder that no longer
    /// exists. The index folder defaults to <c>toolchain-index</c> BESIDE the
    /// builds parent, which in the app is <see cref="ToolchainMirror.IndexFolder"/>,
    /// so a test that passes its own builds parent never reaches the real
    /// one.</para>
    /// </summary>
    public static IReadOnlyList<string> DiscardBuildsForMissingWorkingFolders(
        string? buildsParent = null, string? homeDirectory = null,
        Func<string, bool>? workingFolderMayStillExist = null, string? indexFolder = null)
    {
        var swept = new List<string>();
        string parent = buildsParent ?? BuildsParent;
        string indexes = indexFolder ?? Path.Combine(
            Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(parent)) ?? parent, ToolchainMirror.IndexFolderName);
        string home = (homeDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var mayExist = workingFolderMayStillExist ?? WorkingFolderMayStillExist;

        string[] entries;
        try { entries = Directory.GetDirectories(parent); }
        catch (Exception) { return swept; }

        foreach (string entry in entries)
        {
            string recorded;
            try { recorded = File.ReadAllText(Path.Combine(entry, WorkingFolderMarkerName)).Trim(); }
            catch (Exception) { continue; }                 // unmarked: not ours to judge
            if (recorded.Length == 0) continue;
            if (!recorded.StartsWith(home, StringComparison.OrdinalIgnoreCase)) continue;
            if (mayExist(recorded)) continue;
            // DeleteTree is child by child, not atomic: a file some process
            // still holds leaves the tree half gone, uncounted, to be finished
            // by the next launch. Litter, not an error.
            try { CourseRestorer.DeleteTree(entry); swept.Add(entry); }
            catch (Exception) { }
            try
            {
                string index = Path.Combine(indexes, Path.GetFileName(entry) + ToolchainMirror.ManifestName);
                if (File.Exists(index)) File.Delete(index);
            }
            catch (Exception) { /* by age, at the next launch's prune */ }
        }
        return swept;
    }

    private const int ErrorFileNotFound = 2;
    private const int ErrorPathNotFound = 3;
    private const uint InvalidFileAttributes = 0xFFFFFFFF;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFileAttributesW(string path);

    /// <summary>
    /// True unless the system says, specifically, that the path is not there.
    /// Asked of the system directly because <c>Directory.Exists</c> swallows
    /// the reason it answers false.
    /// </summary>
    public static bool WorkingFolderMayStillExist(string path)
    {
        if (!OperatingSystem.IsWindows()) return Directory.Exists(path) || File.Exists(path);
        uint attributes = GetFileAttributesW(path);
        if (attributes != InvalidFileAttributes) return true;
        int error = Marshal.GetLastWin32Error();
        return error != ErrorFileNotFound && error != ErrorPathNotFound;
    }

    /// <summary>
    /// Removes the preview report files in a builds folder that no run names
    /// any more (#899 Win-19, the mac's U4d-Q): a name starting
    /// <c>.preflight-changes-</c> is kept while <paramref name="namesInUse"/>
    /// holds it, with the <c>.tmp-&lt;pid&gt;</c> copy the build writes it
    /// through; any other report file is a leftover no run will read (a
    /// preview stopped while its build went on, a power loss) and goes
    /// (<c>shared-rules.json</c> → <c>buildOutputLocation.keptDownloadsSurviveTheSweep</c>).
    /// Nothing else in the folder is touched: <c>.downloaded</c>, the files the
    /// courses' pages had downloaded (#936), stays, as nothing here names it.
    /// Best-effort, like every discard here.
    /// </summary>
    public static void DiscardLeftoverReportFiles(string buildsRoot, IReadOnlyCollection<string> namesInUse)
    {
        string[] entries;
        try { entries = Directory.GetFiles(buildsRoot); }
        catch (Exception) { return; }
        foreach (string entry in entries)
        {
            string name = Path.GetFileName(entry);
            if (!name.StartsWith(PreflightReportFilePrefix, StringComparison.Ordinal)) continue;
            int temporary = name.LastIndexOf(".tmp-", StringComparison.Ordinal);
            string reportName = temporary > 0 ? name[..temporary] : name;
            if (namesInUse.Contains(reportName)) continue;
            try { File.Delete(entry); }
            catch (Exception) { /* best-effort: the next sweep */ }
        }
    }

    /// <summary>
    /// Where a restore from Archived says it happened, for the course's next
    /// build to read (<c>shared-rules.json</c> →
    /// <c>keptDownloads.newYearLook.signs.restored</c>). Outside the working
    /// folder, so Undo finds the course as the restore left it.
    /// </summary>
    public static string RestoredFromArchivedMark(string buildsRoot, string courseFolder) =>
        Path.Combine(buildsRoot, ".downloaded", ".looks", "restored", courseFolder + ".json");

    /// <summary>
    /// Says that a whole course came back from Archived, one way a teacher
    /// starts a new year: its next build looks once for newer versions of the
    /// simulations it keeps (#1232, the mac's
    /// <c>markRestoredFromArchived</c>). Best-effort: the restore has
    /// succeeded, and without the mark the kept copies still serve.
    /// </summary>
    public static void MarkRestoredFromArchived(string buildsRoot, string courseFolder, DateTime moment)
    {
        string mark = RestoredFromArchivedMark(buildsRoot, courseFolder);
        string at = moment.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(mark)!);
            File.WriteAllText(mark, new System.Text.Json.Nodes.JsonObject { ["restoredAt"] = at }.ToJsonString());
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { /* see the summary */ }
    }

    /// <summary>How a preview's report file is named (<c>Scripting.PreflightReport.FilePrefix</c>).</summary>
    private const string PreflightReportFilePrefix = ".preflight-changes-";

    private static bool WouldCollideWithEveryCourse(string courseCode) =>
        courseCode.Equals(WorkspaceDirectoryName, StringComparison.OrdinalIgnoreCase);

    /// <summary>Removes one entry whatever it is (a file, a link, a dangling link: only the link), best-effort.</summary>
    private static void DiscardEntry(string path)
    {
        try { CourseRestorer.DeleteTree(path); }
        catch { /* best-effort, as Discard */ }
    }

    private static void Discard(string directory)
    {
        try
        {
            if (Directory.Exists(directory)) CourseRestorer.DeleteTree(directory);
        }
        catch
        {
            // Best-effort, deliberately. See the note above.
        }
    }
}
