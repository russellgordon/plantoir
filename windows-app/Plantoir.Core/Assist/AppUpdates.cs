using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Plantoir.Core.Models;

namespace Plantoir.Core.Assist;

/// <summary>
/// Plantoir on Windows finding and installing its own updates (#337, the
/// mac's #204) — the parts that are RULES, so they are played from
/// <c>shared-rules.json → appUpdates</c> rather than eyeballed. The engine
/// that fetches the feed and downloads the installer is NetSparkleUpdater
/// (design A in documentation/11), in <see cref="AppUpdater"/>. What is here is
/// everything that decides WHETHER an install may happen and what the
/// teacher is told.
/// </summary>
public static class AppUpdates
{
    /// <summary><c>appUpdates.feed.windows</c>. One key and one feed per platform.</summary>
    public const string Feed = "https://plantoir.app/updates/windows.xml";

    /// <summary>
    /// THE one place the engine reads its feed from. Set to <see cref="Feed"/>
    /// (with <see cref="PublicKey"/>) by the v1.4.2 release, the first with a
    /// feed, a key and a release; while it was empty nothing was checked. Set by
    /// the release flow, never by a setting a teacher can reach (the contract
    /// rejects a user-settable feed).
    /// </summary>
    public const string ConfiguredFeed = Feed;

    /// <summary>
    /// The Ed25519 public key (base64) the feed and download must be signed with.
    /// Its private half lives outside the repository (documentation/11).
    /// </summary>
    public const string PublicKey = "qVvFX3gKFqjM//T8rpyDLOeUtU5Df4eUitT4hCrm53E=";

    /// <summary>A development build has no feed at all (decision 5): nothing is constructed, no menu item shows.</summary>
    public static string? FeedFor(bool developmentBuild) => developmentBuild ? null : Feed;

    public const int CheckEverySeconds = 86400;

    // ---- What is under way (appUpdates.cases, mayNotInstallWhile) -----------

    public sealed record OtherCopy(int Pid, string Kind, string? Course = null, int? Section = null);

    public sealed record LeaseFact(int Pid, string Kind, string Course);

    public sealed record Snapshot(
        IReadOnlyList<(string Course, int Section)> Publishes,
        IReadOnlyList<(string Course, int Section)> PreviewBuilds,
        int PreviewsOpen,
        IReadOnlyList<OtherCopy> OtherCopies,
        IReadOnlyList<LeaseFact> Leases);

    public enum Named { Nothing, TheQuitQuestionsWords, ScheduledWork, ScheduledWorkUnnamed, ElsewhereWork }

    public sealed record Hold(Named NamedAs, string? Course = null, int? Section = null)
    {
        public bool Held => NamedAs != Named.Nothing;
    }

    /// <summary>
    /// Whether an install must wait, and how the work is named: this app's own
    /// publish first (it reaches the class website), then a scheduled publish of
    /// this install (named, or unnamed for a job set before v1.2.0), then a
    /// preview this app is BUILDING, then another program's build or publish.
    /// An open preview, an assistant that is only connected, and an assist or
    /// import lease do not hold it.
    /// </summary>
    public static Hold Evaluate(Snapshot s)
    {
        if (s.Publishes.Count > 0) return new Hold(Named.TheQuitQuestionsWords);
        if (s.OtherCopies.FirstOrDefault(c => c.Kind == "scheduledPublish") is { } scheduled)
            return scheduled.Course is null
                ? new Hold(Named.ScheduledWorkUnnamed)
                : new Hold(Named.ScheduledWork, scheduled.Course, scheduled.Section);
        if (s.PreviewBuilds.Count > 0) return new Hold(Named.TheQuitQuestionsWords);
        var scheduledPids = s.OtherCopies.Where(c => c.Kind == "scheduledPublish").Select(c => c.Pid).ToHashSet();
        if (s.Leases.FirstOrDefault(l => !scheduledPids.Contains(l.Pid) && l.Kind is WorkLease.Building or WorkLease.Publishing) is { } other)
            return new Hold(Named.ElsewhereWork, other.Course);
        return new Hold(Named.Nothing);
    }

    /// <summary>
    /// The Windows gate ON TOP of <see cref="Evaluate"/> (bundle-8 ruling 2):
    /// the installer replaces plantoir-mcp.exe, so ANY running outside-assistant
    /// server holds the install — one may be publishing in a folder this app
    /// has never opened, which no lease in a known folder would show. The mac
    /// has no such case (its server IS the app). Asked again at the moment of
    /// install, never only when the update was offered.
    /// </summary>
    public static Hold EvaluateForInstall(Snapshot s, IReadOnlyList<int> assistantServersRunning)
    {
        var hold = Evaluate(s);
        if (hold.Held) return hold;
        return assistantServersRunning.Count > 0 ? new Hold(Named.ElsewhereWork) : hold;
    }

    // ---- At quit (appUpdates.atQuit) -----------------------------------------

    public enum Prepared { None, ReadyToInstall, HeldForWork, PostponedAtInstall }

    public enum AtQuit { NothingToDo, InstallsAsItQuits, SetAside }

    /// <summary>A quit is never refused (decision 7); with work under way the prepared update is set aside.</summary>
    public static AtQuit DecideAtQuit(Prepared prepared, bool workUnderWay) => prepared switch
    {
        Prepared.None => AtQuit.NothingToDo,
        Prepared.PostponedAtInstall => AtQuit.InstallsAsItQuits,
        _ => workUnderWay ? AtQuit.SetAside : AtQuit.InstallsAsItQuits,
    };

    // ---- The installer ---------------------------------------------------------

    /// <summary>
    /// What the downloaded <c>PlantoirSetup.exe</c> is started with. Silent and
    /// per-user. <c>/PLANTOIRUPDATE=1</c> makes installer.iss SKIP its taskkill
    /// of plantoir-mcp and llama-server (ruling 2: the app already refused to
    /// install while either could be working). <c>/RELAUNCH=1</c> is set ONLY
    /// by the in-app Install path (ruling 1): installer.iss's [Run] entry is
    /// <c>skipifsilent</c>, so without it a silent install never reopens, and
    /// "Plantoir will close and open again by itself" would be false. The
    /// at-quit install never passes it. <c>/NOCLOSEAPPLICATIONS</c> (ruling 8):
    /// Restart Manager must not close plantoir-mcp or a scheduled run on the
    /// update path; the app quits itself first.
    /// </summary>
    public static string InstallerArguments(bool relaunch, string? returnTo = null, string? logPath = null, string? stateFolder = null) =>
        "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /NOCLOSEAPPLICATIONS /PLANTOIRUPDATE=1" + (relaunch ? " /RELAUNCH=1" : "") +
        (string.IsNullOrEmpty(returnTo) ? "" : $" \"/RETURNTO={returnTo}\"") +
        // #700: where setup writes its own log (Inno's /LOG=), so a refused or
        // failed update can be read afterwards. Only updates FROM 1.9.3 on pass
        // it: 1.9.0's app starts the 1.9.3 installer without it.
        (string.IsNullOrEmpty(logPath) ? "" : $" \"/LOG={logPath}\"") +
        // #700: a redirected state folder (--state-dir), where the installer
        // writes its refusal and installing markers. Absent: {localappdata}\Plantoir.
        (string.IsNullOrEmpty(stateFolder) ? "" : $" \"/STATEDIR={stateFolder}\"");

    // ---- The installer's log (#700) -------------------------------------------

    /// <summary>The prefix of the installer logs kept in the app's Logs folder.</summary>
    public const string InstallerLogPrefix = "installer-";

    /// <summary>
    /// The path for the next installer log in <paramref name="logFolder"/>,
    /// after removing all but the newest one already there, so at most two
    /// are ever kept: this update's and the one before. An installer log holds
    /// paths and the names of the programs it waited for, never a command
    /// line (installer-running-work.iss logs image paths only) and nothing a
    /// teacher typed. A problem report carries the newest, redacted and with its
    /// files counted (#781, <see cref="Scripting.InstallerLogForReport"/>).
    /// </summary>
    public static string NextInstallerLog(string logFolder, DateTime utcNow)
    {
        try
        {
            Directory.CreateDirectory(logFolder);
            var old = new DirectoryInfo(logFolder).GetFiles(InstallerLogPrefix + "*.log")
                .OrderByDescending(f => f.LastWriteTimeUtc).Skip(1).ToList();
            foreach (var file in old)
                try { file.Delete(); } catch (Exception) { }
        }
        catch (Exception) { }
        return Path.Combine(logFolder, InstallerLogPrefix + utcNow.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture) + ".log");
    }

    // ---- The installer's refusal marker (#700) --------------------------------

    /// <summary>
    /// Written by installer-running-work.iss into the state folder whenever
    /// it REFUSES an install (at quit, Install and Reopen, a hand-run Cancel,
    /// or InitializeSetup's outside-assistant refusal): line 1 the version
    /// that was waiting, line 2 why (<c>work</c>, <c>assistant</c> or
    /// <c>reopened</c>). A completed install deletes it. The next launch reads
    /// it, writes `update held while work is under way` and deletes it,
    /// because an at-quit refusal reopens nothing and the old app's last line,
    /// "update installing … as Plantoir quits", would otherwise stand
    /// uncorrected.
    /// </summary>
    public const string NotInstalledMarker = "update-not-installed.txt";

    /// <summary>Older than this, a refusal explains nothing about now: deleted without a line.</summary>
    public static readonly TimeSpan NotInstalledMarkerLongestAge = TimeSpan.FromDays(14);

    /// <summary>
    /// The trail line for a refusal marker in <paramref name="stateFolder"/>,
    /// or null; the marker is deleted either way. No line for a marker older
    /// than <see cref="NotInstalledMarkerLongestAge"/>, one naming a version
    /// this copy already is (or is newer than), or one that does not read.
    /// </summary>
    public static string? ConsumeNotInstalledMarker(string stateFolder, Version running, DateTime utcNow)
    {
        string path = Path.Combine(stateFolder, NotInstalledMarker);
        if (!File.Exists(path)) return null;
        string[] lines;
        DateTime written;
        try
        {
            lines = File.ReadAllText(path).Replace("\r", "").Split('\n');
            written = File.GetLastWriteTimeUtc(path);
        }
        catch (Exception) { lines = Array.Empty<string>(); written = DateTime.MinValue; }
        try { File.Delete(path); } catch (Exception) { }

        if (utcNow - written > NotInstalledMarkerLongestAge) return null;
        if (lines.Length < 2 || !Version.TryParse(lines[0].Trim(), out var waiting)) return null;
        if (Normalised(waiting) <= Normalised(running)) return null;
        return NotInstalledSentence(lines[1].Trim(), Spell(waiting));
    }

    private static Version Normalised(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));

    /// <summary>The line for each reason the installer can give, with the version that was waiting.</summary>
    public static string? NotInstalledSentence(string reason, string version) => reason switch
    {
        "work" => $"the new version was not installed: a course was still being built or deployed when it came to install; it will be offered again ({version} waiting)",
        "assistant" => $"the new version was not installed: {UpdateWording.AssistantElsewhereWork} had started; it will be offered again ({version} waiting)",
        "reopened" => $"the new version was not installed: Plantoir was opened again while it waited to install; it will be offered again ({version} waiting)",
        _ => null,
    };

    // ---- The installing marker (#700) ------------------------------------------

    /// <summary>
    /// <c>installing.&lt;pid&gt;</c> in the state folder: written by the
    /// installer at ssInstall, once its last look found nothing running, and
    /// deleted before it reopens Plantoir, at ssPostInstall and in
    /// DeinitializeSetup. A scheduled run that
    /// starts while it is there stops AT ONCE and leaves its deploy for later
    /// (<see cref="ScheduledRun"/>): waiting would hold Plantoir.exe while the
    /// installer replaces it.
    /// </summary>
    public const string InstallingMarkerPrefix = "installing.";

    /// <summary>
    /// The pid of a LIVE installer with a marker in the state folder, or null.
    /// Stale — deleted and counted for nothing, so a killed installer never
    /// holds a scheduled deploy back — when the marker is older than
    /// <see cref="InstallingMarkerLongestAge"/>, its process is gone, its pid
    /// now belongs to a process started AFTER the marker was written (the id
    /// reused), or that process cannot be read at all. The last is the
    /// review's case: setup runs as the teacher, so its own process can always
    /// be read, and "access denied" (a SYSTEM process that took the pid after
    /// setup was killed or the power went) means it is NOT the installer.
    /// </summary>
    public static int? LiveInstaller(string stateFolder, Func<int, DateTime?>? startOf = null, DateTime? utcNow = null)
    {
        startOf ??= StartTimeUtc;
        DateTime now = utcNow ?? DateTime.UtcNow;
        List<string> markers;
        try { markers = Directory.EnumerateFiles(stateFolder, InstallingMarkerPrefix + "*").ToList(); }
        catch (Exception) { return null; }
        foreach (string marker in markers)
        {
            if (!int.TryParse(Path.GetFileName(marker)[InstallingMarkerPrefix.Length..], out int pid) || pid <= 0) continue;
            DateTime written;
            try { written = File.GetLastWriteTimeUtc(marker); } catch (Exception) { continue; }
            DateTime? started;
            try { started = startOf(pid); } catch (Exception) { started = null; }
            bool young = now - written <= InstallingMarkerLongestAge;
            if (young && started is { } s && s > DateTime.MinValue && s <= written.AddSeconds(2)) return pid;
            try { File.Delete(marker); } catch (Exception) { }
        }
        return null;
    }

    /// <summary>
    /// An installing marker older than this is stale whatever its pid says:
    /// [Files] takes three to five minutes on the build PC (277 s for the whole
    /// 1.9.0 → 1.9.3 install, 2026-11-12), so an hour is far past any real copy.
    /// </summary>
    public static readonly TimeSpan InstallingMarkerLongestAge = TimeSpan.FromHours(1);

    /// <summary>
    /// Written by the installer as the last copy of Plantoir's files began, and
    /// as it ended, whether it finished or not (#781): the TIME of each file is
    /// the record. Each install writes them again; nothing deletes them.
    /// </summary>
    public const string LastCopyBeganMarker = "last-copy-began.txt";

    /// <inheritdoc cref="LastCopyBeganMarker"/>
    public const string LastCopyEndedMarker = "last-copy-ended.txt";

    /// <summary>
    /// Whether the last copy of Plantoir's files was under way at this moment.
    /// False when there is no record of one, or its end was never written.
    /// </summary>
    public static bool WasBeingInstalledAt(string stateFolder, DateTimeOffset moment)
    {
        try
        {
            string beganPath = Path.Combine(stateFolder, LastCopyBeganMarker);
            string endedPath = Path.Combine(stateFolder, LastCopyEndedMarker);
            if (!File.Exists(beganPath) || !File.Exists(endedPath)) return false;
            return File.GetLastWriteTimeUtc(beganPath) <= moment.UtcDateTime
                && moment.UtcDateTime <= File.GetLastWriteTimeUtc(endedPath);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>The process's start (UTC), or null when it is gone OR cannot be read.</summary>
    private static DateTime? StartTimeUtc(int pid)
    {
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(pid);
            if (process.HasExited) return null;
            return process.StartTime.ToUniversalTime();
        }
        catch (Exception) { return null; }   // gone, or another account's (access denied): not the teacher's installer
    }

    /// <summary>
    /// What installer.iss starts Plantoir with when it REFUSES an update
    /// (ruling 12): a plantoir-mcp started between the app's last check and
    /// setup, so the teacher is not left with Plantoir simply gone.
    /// </summary>
    public const string UpdateNotInstalledArgument = "--update-not-installed";

    /// <summary>
    /// What installer.iss starts Plantoir with when it refused an Install and
    /// Reopen because a build or a deploy was still running from the install
    /// folder after its wait (#700, installer-running-work.iss). A DIFFERENT
    /// argument from <see cref="UpdateNotInstalledArgument"/>, deliberately:
    /// the 1.9.0 app the 1.9.3 installer reopens knows only that one, and would
    /// write "helping an assistant in another app had started", which is false
    /// for this refusal. Given this one it writes no line at all, which is
    /// better than a wrong one (CLAUDE.md rule 5).
    /// </summary>
    public const string UpdateNotInstalledForWorkArgument = "--update-not-installed-for-work";

    /// <summary>The `update held while work is under way` line for that launch, or null when it is an ordinary one.</summary>
    public static string? NotInstalledLine(IEnumerable<string> arguments)
    {
        var given = arguments.ToList();
        if (given.Any(a => string.Equals(a, UpdateNotInstalledForWorkArgument, StringComparison.OrdinalIgnoreCase)))
            return "the new version was not installed: a course was still being built or deployed when it came to install; it will be offered again";
        return given.Any(a => string.Equals(a, UpdateNotInstalledArgument, StringComparison.OrdinalIgnoreCase))
            ? $"the new version was not installed: {UpdateWording.AssistantElsewhereWork} had started; it will be offered again"
            : null;
    }

    /// <summary>
    /// Whether this copy may update itself (ruling 3). Only a copy under
    /// <c>%LOCALAPPDATA%\Programs</c> is updated: a silent per-user update of
    /// an all-users copy in Program Files would put a SECOND copy beside it, so
    /// that one shows the contract's needsAdministrator sentences instead.
    /// Since 2026-10-01 installer.iss installs per-user ONLY (it no longer
    /// offers an all-users install), so every copy it makes updates itself; the
    /// refusal stays for an all-users copy an older installer made.
    /// </summary>
    public static bool IsPerUserInstall(string executableDirectory, string localAppData)
    {
        string root = Path.GetFullPath(Path.Combine(localAppData, "Programs")).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        string dir = Path.GetFullPath(executableDirectory).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        return dir.StartsWith(root, StringComparison.OrdinalIgnoreCase);
    }

    // ---- The notes in the offer (appUpdates.notes) ----------------------------

    /// <summary>
    /// What the offer shows (#428 item 2, <c>appUpdates.notes.cumulative</c>):
    /// the notes of EVERY release newer than the running one, newest first, so
    /// a teacher who skipped 1.4.3 still reads its warning when 1.4.4 is
    /// offered. The feed keeps one item per release, each carrying only its own
    /// notes (the generator's <c>--reparse-existing</c> keeps the earlier items
    /// and <c>--change-log-path</c> fills only the new one), so the gathering is
    /// done here. With one release to offer, its notes alone; with several,
    /// each under its version. A release with no notes adds nothing.
    /// Rejected: writing cumulative notes into each new item at the cut — it
    /// repeats every old note in every item, and depends on whoever cuts
    /// remembering to.
    /// </summary>
    public static string NotesFor(IEnumerable<(string? Version, string? Notes)> newerReleases)
    {
        var withNotes = newerReleases
            .Where(release => !string.IsNullOrWhiteSpace(release.Notes))
            .ToList();
        var all = newerReleases.ToList();
        if (all.Count <= 1) return withNotes.FirstOrDefault().Notes?.Trim() ?? "";
        return string.Join("\n\n", withNotes.Select(release => $"{release.Version}\n{release.Notes!.Trim()}"));
    }

    // ---- Whether, and how, a new version is offered (#453) ---------------------

    /// <summary>What the offer does: whether it is shown at all, and whether it is important.</summary>
    /// <param name="Show">Whether the teacher sees an offer.</param>
    /// <param name="Important">No Skip This Version and no Not Now: the only button is Install and Reopen.</param>
    public sealed record Offer(bool Show, bool Important)
    {
        public bool AllowsSkip => Show && !Important;
        public bool AllowsLater => Show && !Important;
    }

    /// <summary>
    /// <c>appUpdates.offerCases</c> (#453): an update with a REQUIRED warning is
    /// marked important (<c>notes.requiredWarningMarksTheUpdateImportant</c>),
    /// so a teacher cannot step past the warning written for it.
    /// </summary>
    /// <remarks>
    /// <para><b>ANY newer item marked important makes the offer important</b>,
    /// not only the newest: a teacher who skipped an important 1.4.4 is still
    /// bound by it when 1.4.5 is offered, as on the mac a later release keeps an
    /// earlier one important for teachers still below it (RELEASING.md,
    /// <c>--required-warning</c>).</para>
    /// <para><b>An important offer is shown even when the newest version was
    /// skipped</b>: the skip was given to an offer that had a Skip button, and a
    /// remembered skip must not hide a warning. The daily check otherwise says
    /// nothing about a version the teacher skipped; Check for Updates… always
    /// shows what it found.</para>
    /// <para>Closing the window (Esc) stays possible and is "not now", offered
    /// again at the next daily check (Russell's ruling on the plan, 2026-10-08):
    /// a window the teacher cannot leave was rejected.</para>
    /// </remarks>
    /// <param name="newerNewestFirst">The feed's items newer than the running
    /// version, newest first, each with its important mark.</param>
    /// <param name="skipped">The version the teacher last chose Skip This Version for, if any.</param>
    /// <param name="teacherAsked">Check for Updates…, rather than the daily check.</param>
    public static Offer DecideOffer(IReadOnlyList<(string Version, bool Important)> newerNewestFirst,
                                    string? skipped, bool teacherAsked)
    {
        if (newerNewestFirst.Count == 0) return new Offer(false, false);
        bool important = newerNewestFirst.Any(item => item.Important);
        bool show = teacherAsked || important || newerNewestFirst[0].Version != skipped;
        return new Offer(show, important);
    }

    // ---- One spelling of the version (#465) ------------------------------------

    /// <summary>
    /// "1.4.3": how the trail spells this app's version, the same way the feed,
    /// the releases and Skip This Version spell it. Until #465 the updater and
    /// <c>app updated</c> wrote "1.4 (3)" (the problem report's form) beside the
    /// feed's "1.4.3", so one trail read "found 1.4.3, running 1.4 (2)".
    /// </summary>
    public static string Spell(Version version) =>
        $"{version.Major}.{version.Minor}.{Math.Max(version.Build, 0)}";

    /// <summary>
    /// A version as the trail spells it, reading the older "1.4 (3)" form as
    /// "1.4.3" — what <c>Settings.LastLaunchedVersion</c> holds from every
    /// launch before #465. Anything else is returned as it is.
    /// </summary>
    public static string? Respell(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored)) return stored;
        var old = System.Text.RegularExpressions.Regex.Match(stored.Trim(), @"^(\d+)\.(\d+) \((\d+)\)$");
        return old.Success ? $"{old.Groups[1].Value}.{old.Groups[2].Value}.{old.Groups[3].Value}" : stored;
    }

    // ---- "app updated" (activityTrail) ----------------------------------------

    /// <summary>
    /// The trail line at the first launch whose version differs from the last
    /// launch's, or null. Covers a copy installed by hand too, which is why it
    /// is owed from the day it is read, updater or not. The stored version is
    /// read in either spelling (<see cref="Respell"/>), so the first launch of
    /// the version that changed the spelling is not taken for an update, and
    /// a real one is written in one spelling.
    /// </summary>
    public static string? AppUpdatedLine(string? lastLaunched, string running, bool byItsOwnUpdater)
    {
        string? last = Respell(lastLaunched);
        return string.IsNullOrWhiteSpace(last) || last == Respell(running)
            ? null
            : $"updated from {last} to {Respell(running)}, " +
              (byItsOwnUpdater ? "by its own updater" : "by hand (a new copy installed some other way)");
    }

    /// <summary>
    /// The file installer.iss leaves in the state folder (<c>{localappdata}\Plantoir</c>)
    /// when an install run with <c>/PLANTOIRUPDATE=1</c> FINISHES (#428 item 1).
    /// It holds the version that install put in place, and nothing else.
    ///
    /// <para>Why a file and not an argument: the at-quit install does not reopen
    /// Plantoir at all, so the next launch is the teacher's own, from the Start
    /// menu, and carries no argument; a file is the one thing both paths share.
    /// Rejected: the running app recording "about to install X" in Settings
    /// before it quits — that is written BEFORE the install, so a failed or
    /// refused install would leave it saying the updater did it, and it helps
    /// only from the version that writes it onward.</para>
    ///
    /// <para>Why a failed or refused install cannot make a later hand install
    /// read as the updater's: (1) the installer writes it
    /// after every file is in place (before it reopens Plantoir, or at
    /// <c>ssPostInstall</c> when it reopens nothing), so a refusal (<c>InitializeSetup</c>) or a
    /// failed copy writes nothing; (2) EVERY install, hand-run or not, deletes
    /// it at <c>ssInstall</c> before copying, so it describes only the LAST
    /// install to finish; (3) the app believes it only when its version is the
    /// version now running, and deletes it at every launch, believed or not.</para>
    /// </summary>
    public const string UpdatedByItselfMarker = "installed-by-its-own-updater.txt";

    /// <summary>
    /// Reads AND removes the marker. True only when it names <paramref name="running"/>
    /// (compared as Major.Minor.Build: the installer writes "1.4.3", the
    /// assembly says 1.4.3.0). Best-effort: a marker that cannot be read is "no".
    /// </summary>
    public static bool ConsumeUpdatedByItselfMarker(string stateFolder, Version running)
    {
        string path = Path.Combine(stateFolder, UpdatedByItselfMarker);
        if (!File.Exists(path)) return false;
        string written;
        try { written = File.ReadAllText(path).Trim(); }
        catch (Exception) { written = ""; }
        try { File.Delete(path); } catch (Exception) { }
        return Version.TryParse(written, out var installed)
            && installed.Major == running.Major
            && installed.Minor == running.Minor
            && Math.Max(installed.Build, 0) == Math.Max(running.Build, 0);
    }
}

/// <summary>
/// What the teacher reads about updates (rule 1: no machinery words). The
/// contract's <c>appUpdates.wording</c>, plus the Windows-only sentences in
/// <c>appUpdates.windowsWording</c>: Windows draws its own offer dialog where
/// the mac shows Sparkle's, so it needs words the mac does not have.
/// </summary>
public static class UpdateWording
{
    public const string MenuItem = "Check for Updates…";
    public const string HeldTitle = "Plantoir will finish updating once it is done {work}.";
    public const string ScheduledWork = "deploying Section {section} of {course} on its schedule";
    public const string ScheduledWorkUnnamed = "deploying on its schedule";
    /// <summary>
    /// The contract's words, <c>{machine}</c> and all (#438): said with
    /// <see cref="Plantoir.Core.Models.MachineWord"/>'s "PC", which replaced the
    /// Windows-only copy <c>windowsWording.elsewhereWorkOnWindows</c>.
    /// </summary>
    public const string ElsewhereWorkContract = "waiting for {course} to finish building somewhere else on this {machine}";
    public static string ElsewhereWork(string course) =>
        Plantoir.Core.Models.MachineWord.Fill(ElsewhereWorkContract).Replace("{course}", course);
    public const string HeldExplanation =
        "The new version is ready. Plantoir will close and open again by itself as soon as that is finished. If you quit Plantoir before then, the update is set aside and offered again later.";
    public const string HeldExplanationOnceInstalling =
        "The new version is ready. Plantoir will close and open again by itself as soon as that is finished. If you quit Plantoir before then, it finishes updating as it quits.";
    public const string OkButton = "OK";
    public const string NeedsAdministratorTitle = "Plantoir could not install the new version.";
    public const string NeedsAdministratorExplanation =
        "Installing it on this Mac needs an administrator’s name and password, and none was given. To try again, choose Check for Updates… in the Plantoir menu. If you do not have an administrator’s password, whoever looks after this Mac can install it for you.";

    // Windows-only (appUpdates.windowsWording), proposed to the mac in the bundle-8 draft.
    public const string OfferTitle = "A new version of Plantoir is ready: {version}.";
    public const string OfferInstall = "Install and Reopen";
    public const string OfferLater = "Not Now";
    public const string OfferSkip = "Skip This Version";
    public const string UpToDate = "Plantoir is up to date.";
    public const string CouldNotCheck = "Plantoir could not find out whether a new version is ready. It will try again tomorrow.";
    public const string AssistantElsewhereWork = "helping an assistant in another app";
    public const string NeedsAdministratorExplanationOnWindows =
        "Plantoir was installed for everyone who uses this PC, so it cannot update itself. To get the new version, whoever looks after this PC can uninstall Plantoir in Windows Settings, and then you can install it again from plantoir.app. Your courses stay as they are.";

    /// <summary>The {work} phrase for a hold.</summary>
    public static string Work(AppUpdates.Hold hold, string theQuitQuestionsWords) => hold.NamedAs switch
    {
        AppUpdates.Named.TheQuitQuestionsWords => theQuitQuestionsWords,
        AppUpdates.Named.ScheduledWork => ScheduledWork.Replace("{section}", hold.Section?.ToString() ?? "").Replace("{course}", hold.Course ?? ""),
        AppUpdates.Named.ScheduledWorkUnnamed => ScheduledWorkUnnamed,
        AppUpdates.Named.ElsewhereWork when hold.Course is { } course => ElsewhereWork(course),
        AppUpdates.Named.ElsewhereWork => AssistantElsewhereWork,
        _ => "",
    };
}
