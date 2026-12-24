using System.Diagnostics;
using System.Text.RegularExpressions;
using Plantoir.Core.Models;

namespace Plantoir.Core.Assist;

/// <summary>
/// A file saying "this course is being worked on right now, by me", written by
/// whichever process is doing the work and read by the other.
///
/// Plantoir and the MCP server are separate processes with separate memory.
/// Preview leases and publish records live inside the app; an assist session
/// lives inside the server. Neither can see the other, and both build into
/// the section's build folder (see <c>BuildOutputLocation</c>; NOT <c>.merged_output</c>, which Windows stopped writing to in row 290) — which the build CLEARS before
/// writing it. So the loser of a race serves a half-written site, or publishes
/// files the other just deleted.
///
/// The protocol is deliberately the simplest thing that survives a crash: one
/// file per piece of work, named for the course, the kind of work and the
/// process id that owns it, carrying that process's name. A reader treats a
/// lease whose process is gone as gone too, so a killed session or a crashed
/// app cannot leave a course locked — no cleanup pass, no timeout to tune, no
/// lock file to get stuck.
///
/// **This is the shared registry from research/ai-assist/HISTORY.md part 3 (the MCP proposal), phase 2**, and it is
/// deliberately format-first rather than API-first so the mac side can adopt
/// the same files rather than the same code.
/// </summary>
public static class WorkLease
{
    /// <summary>An assistant is holding the course through the MCP server.</summary>
    public const string Assisting = "assist";

    /// <summary>The app is building or serving a preview.</summary>
    public const string Previewing = "preview";

    /// <summary>The app is building and deploying.</summary>
    public const string Publishing = "publish";

    /// <summary>
    /// Somebody is running a BUILD of this course right now — the narrow thing
    /// that genuinely cannot happen twice at once.
    ///
    /// The other three kinds say what somebody is DOING; this one says what
    /// they are doing that clashes. Both a build and a rebuild write into
    /// the section's build folder (see <c>BuildOutputLocation</c>; NOT <c>.merged_output</c>, which Windows stopped writing to in row 290), which the build clears first,
    /// so two at once lose each other's work. Nothing else conflicts: editing
    /// Markdown does not touch that folder, and a preview SERVER only reads it.
    ///
    /// It is held for the build and released the moment the build is done —
    /// not for the life of the session or the life of the preview server.
    /// Holding it that long is what made a teacher choose between watching
    /// their preview and talking to the assistant about it, which is exactly
    /// the pairing the assistant exists for.
    /// </summary>
    public const string Building = "build";

    /// <summary>
    /// A copy of the course is being zipped — the assistant's backup, made
    /// inside <c>plantoir-mcp</c> (#360, mac #351). The course is BUSY for
    /// every builder while it lasts, as on the mac: a build or a deploy started
    /// meanwhile would change the files under the zip.
    /// </summary>
    public const string Copying = "copy";

    private static string Directory(string workspacePath) =>
        Path.Combine(Workspace.CoursesDirectory(workspacePath), ".internal", "activity");

    /// <summary>
    /// When and by whom a lease was taken: line 3 of the file (UTC, .NET's
    /// round-trip "O" form) and this process's id. What the take-then-check
    /// rule compares (<c>shared-rules.json</c> → <c>workLeases.declining.takeThenCheck</c>).
    /// </summary>
    public sealed record Claim(string Moment, int Pid);

    /// <summary>
    /// How many holders in this process hold each lease file, by its path, under
    /// <see cref="HoldersLock"/> (873-9d2, the mac's <c>WorkLeaseRegistry</c>: "One
    /// file per folder, course and kind ... ending one keeps it, ending both removes
    /// it"). A restore's build lease and a Preview's share one file name, so the
    /// file is written by the first holder and removed only by the last; its first
    /// moment stays, so another program reads the earliest claim, and only the
    /// sections it names change as holders come and go (#1089).
    /// </summary>
    private static readonly Dictionary<string, HeldFile> HoldersOfEachFile = new(StringComparer.OrdinalIgnoreCase);

    private static readonly object HoldersLock = new();

    /// <summary>One lease file of this process: the moment it was first taken, and who holds it now. Under <see cref="HoldersLock"/>.</summary>
    private sealed class HeldFile(string firstMoment, string? assistant)
    {
        public List<Held> Holders { get; } = new();

        /// <summary>
        /// The file's text (<c>file-formats.json</c> → <c>workLease.lines</c>).
        /// While every holder names its section, the sixth line names them; a
        /// holder that names none holds the whole course, and then the file
        /// ends after its fourth line. An assist lease's fifth line is the key
        /// of the door that started its server (#884), and it is ALWAYS after
        /// <see cref="FirstFourLines"/>: a key on line 4 is read as the start,
        /// which no live process has, so the hold would read as gone and two
        /// assistants could change one course at once.
        /// </summary>
        public string Body()
        {
            string body = FirstFourLines(firstMoment);
            if (assistant is not null) return body + assistant + "\n";
            var entries = new List<string>();
            var named = new HashSet<int>();
            foreach (Held holder in Holders)
            {
                if (holder.Section is not int section) return body;
                if (!named.Add(section)) continue;
                entries.Add($"{section}={holder.Claim.Moment}" + (holder.Port is int port ? $"@{port}" : ""));
            }
            if (entries.Count == 0) return body;
            // The fifth line is an assistant's, so here it is empty.
            return body + $"\nsections {string.Join(" ", entries)}\n";
        }
    }

    /// <summary>A lease this process holds. Disposing releases it; the file goes when the last holder of it does.</summary>
    public sealed class Held : IDisposable
    {
        private readonly string _path;
        private bool _done;

        internal Held(string path, Claim claim, int? section, int? port)
        {
            _path = path;
            Claim = claim;
            Section = section;
            Port = port;
        }

        /// <summary>The section this is for; null holds the whole course.</summary>
        internal int? Section { get; }

        /// <summary>A preview's address inside the website builder.</summary>
        internal int? Port { get; }

        /// <summary>This holder's own moment and owner — the claim this process's build compares against.</summary>
        public Claim Claim { get; }

        public void Dispose()
        {
            lock (HoldersLock)
            {
                // A second dispose of one holder changes nothing.
                if (_done) return;
                _done = true;
                if (HoldersOfEachFile.TryGetValue(_path, out HeldFile? file))
                {
                    string before = file.Body();
                    file.Holders.Remove(this);
                    if (file.Holders.Count > 0)
                    {
                        // The section that ended is no longer named.
                        if (file.Body() != before) WriteAgain(_path);
                        return;
                    }
                }
                HoldersOfEachFile.Remove(_path);
                LeaseFiles.Remove(_path);
            }
        }
    }

    /// <summary>
    /// Claim a course for this process. Disposing releases it; so does the
    /// process ending, since a lease whose owner is gone is ignored.
    /// </summary>
    /// <param name="section">The section the work is on, named in the file for whoever asks what is happening to it (#1089); null for work on the whole course.</param>
    /// <param name="port">A preview's address inside the website builder, written beside its section.</param>
    /// <param name="assistant">
    /// The key of the outside door this hold is for (<c>doorCourseHold.naming</c>).
    /// Written on an assist lease only, and only when a door has it.
    /// </param>
    public static Held Take(string workspacePath, string courseCode, string kind, int? section = null, int? port = null,
                            string? assistant = null)
    {
        // Resolved, as SidebarPane.ZipKey and the mac's WorkLeaseRegistry.Wanted (#189) are (873-9d3f): two
        // spellings of one folder share one count, so one holder never removes the file under the other.
        string path = WorkingFolder.Resolved(Path.Combine(Directory(workspacePath),
            $"{courseCode.ToUpperInvariant()}.{kind}.{Environment.ProcessId}.lease"));
        string moment = DateTime.UtcNow.ToString("O");
        var held = new Held(path, new Claim(moment, Environment.ProcessId), section, port);
        lock (HoldersLock)
        {
            if (!HoldersOfEachFile.TryGetValue(path, out HeldFile? file))
            {
                file = new HeldFile(moment, kind == Assisting ? OutsideAssistantNaming.KeyOf(assistant) : null);
                file.Holders.Add(held);
                HoldersOfEachFile[path] = file;
                try
                {
                    System.IO.Directory.CreateDirectory(Directory(workspacePath));
                    string body = file.Body();
                    LeaseFiles.Write(path, () => File.WriteAllText(path, body));
                }
                catch { /* an unwritable folder must not stop the work itself */ }
            }
            else
            {
                // A later holder keeps the file's first moment; only the sections it names can change.
                string before = file.Body();
                file.Holders.Add(held);
                if (file.Body() != before) WriteAgain(path);
            }
        }
        return held;
    }

    /// <summary>
    /// Writes a held lease's text again, whole: a reader meets the old text or
    /// the new, never no lease. Refused, it is tried again off this thread, with
    /// the text as it is by then. Under <see cref="HoldersLock"/>.
    /// </summary>
    private static void WriteAgain(string path)
    {
        if (LeaseFiles.Replace(path, HoldersOfEachFile[path].Body())) return;
        LeaseFiles.TryLater(() =>
        {
            lock (HoldersLock)
            {
                // Given back meanwhile: there is nothing to write.
                return !HoldersOfEachFile.TryGetValue(path, out HeldFile? file) || LeaseFiles.Replace(path, file.Body());
            }
        });
    }

    /// <summary>
    /// What OTHER processes are currently doing to this course — "assist",
    /// "preview", "publish", "build" — with duplicates removed. Empty means free.
    ///
    /// Our own leases are excluded: a process is never in its own way, and
    /// including them would have the app refuse its own publish.
    /// </summary>
    public static IReadOnlyList<string> HeldBy(string workspacePath, string courseCode) =>
        Others(workspacePath)
            .Where(other => string.Equals(other.Course, courseCode, StringComparison.OrdinalIgnoreCase))
            .Where(other => other.Pid != Environment.ProcessId && other.Alive && other.HasName)
            .Select(other => other.Kind)
            .Distinct()
            .ToList();

    /// <summary>
    /// Whether ANOTHER live program holds a build or publish lease on any
    /// course in this working folder — the quit path's first question (#231).
    /// </summary>
    public static bool AnotherProgramIsWorkingIn(string workspacePath) =>
        Others(workspacePath).Any(other => other.Pid != Environment.ProcessId && other.Alive && other.HasName
                                           && other.Kind is Building or Publishing);

    /// <summary>
    /// The courses ANOTHER live program (a <c>plantoir-mcp</c> session, a
    /// second Plantoir) holds an <c>assist</c> lease on — so a backup delete
    /// keeps what that conversation may restore from (#283).
    /// </summary>
    public static IEnumerable<string> CoursesAssistedByAnotherProgram(string workspacePath) =>
        Others(workspacePath)
            .Where(other => other.Pid != Environment.ProcessId && other.Alive && other.HasName && other.Kind == Assisting)
            .Select(other => other.Course)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>
    /// Every live lease in this working folder held by ANOTHER process, of
    /// any kind — what the update gate (#337) and the UI-test runner's busy
    /// check (#155) read.
    /// </summary>
    public static IReadOnlyList<Other> LiveLeasesOfOthers(string workspacePath) =>
        Others(workspacePath)
            .Where(other => other.Pid != Environment.ProcessId && other.Alive && other.HasName)
            .ToList();

    public static bool IsHeld(string workspacePath, string courseCode, string kind) =>
        HeldBy(workspacePath, courseCode).Contains(kind);

    // ---- Who stands in whose way (#156 / #289) ----------------------------

    /// <summary>Who is asking to build.</summary>
    public enum Asker
    {
        /// <summary>
        /// Preview or Deploy in the window, or an assistant's rebuild or deploy:
        /// declined by another program's build, publish OR preview. Stricter than
        /// this app's old "only build blocks": every build first ends that
        /// section's serving preview, so an outside rebuild took down the page
        /// the teacher was reading (#156's director ruling, adopted by #289).
        /// </summary>
        ABuild,

        /// <summary>
        /// A publish set for later: waits for another program's build or
        /// publish, never for a preview — a preview left open overnight must
        /// not cost the morning's publish.
        /// </summary>
        AScheduledPublish,

        /// <summary>
        /// An OUTSIDE assistant's deploy (#436, mac #433's
        /// <c>Asker.anOutsideDeploy</c>): goes ahead while a preview is only
        /// being served — Russell: "if the teacher asks Claude or Codex to
        /// deploy, it should be allowed to go ahead, even if a preview is
        /// running" — and is declined by a build, a publish or a copy. A
        /// preview still BUILDING holds a build lease beside its preview one,
        /// so it declines this too.
        /// </summary>
        AnOutsideDeploy,
    }

    /// <summary>What an outside assistant meets on a course (<c>workLeases.declining.outsideChanges</c>).</summary>
    public enum OutsideMeeting
    {
        /// <summary>Nothing that matters: no lease, or only assist/import ones.</summary>
        Nothing,
        /// <summary>A preview that has finished building and is only being SERVED: holds nothing back.</summary>
        AServedPreview,
        /// <summary>A site of the course is being BUILT (a build or publish lease): holds everything back.</summary>
        ABuild,
    }

    /// <summary>
    /// What an outside assistant meets, from the KINDS other programs hold on
    /// the course. PURE, and order-free on purpose: a preview still building
    /// holds <c>build</c> beside <c>preview</c>, and <c>build</c> must win
    /// whatever order the lease files were read in — otherwise a change is let
    /// through mid-build (the trap #433 names).
    /// </summary>
    public static OutsideMeeting OutsideMeets(IEnumerable<string> kinds)
    {
        var held = kinds.ToHashSet(StringComparer.Ordinal);
        if (held.Contains(Building) || held.Contains(Publishing)) return OutsideMeeting.ABuild;
        return held.Contains(Previewing) ? OutsideMeeting.AServedPreview : OutsideMeeting.Nothing;
    }

    /// <summary>
    /// A window's preview work lease, given up the moment a preview that had
    /// been SERVING ends (bundle A fix round, ruling 2): otherwise the lease
    /// outlived the preview — after another program's deploy closed it, an
    /// outside assistant went on being told a preview was open ("still shows
    /// the pages as they were", "deploying closed it") about one that was not.
    /// Returns what the caller should keep: null once released. Said on the
    /// trail when the end was a closing for a deploy.
    /// </summary>
    public static Held? LetGoWhenAServingPreviewEnds(Held? previewWork, bool isRunning, bool hasBeenServing,
                                                     bool closedForADeploy, string course, int section)
    {
        if (previewWork is null || isRunning || !hasBeenServing) return previewWork;
        previewWork.Dispose();
        if (closedForADeploy)
            Plantoir.Core.Scripting.ActivityTrail.Note(Plantoir.Core.Scripting.ActivityTrail.Event.PreviewClosedForADeploy,
                "the window let go of the closed preview's hold on the course, so nothing is told a preview is still open",
                course, section);
        return null;
    }

    /// <summary>The same, read off disk for this working folder (other live programs only).</summary>
    public static OutsideMeeting WhatAnOutsideChangeMeets(string workspacePath, string courseCode) =>
        OutsideMeets(HeldBy(workspacePath, courseCode));

    /// <summary>One lease file as a reader sees it.</summary>
    /// <param name="Moment">Line 3, or null when there is none.</param>
    /// <param name="Alive">What the liveness rule answered for its owner.</param>
    /// <param name="HasName">Whether line 2 names the owner. A build, preview
    /// or publish lease without one is treated as gone.</param>
    /// <param name="Sections">
    /// The sections line 6 names, or null for none. For the sidebar's marks
    /// (#1089): what a lease DECLINES is still the whole course here
    /// (<see cref="FirstInTheWay"/>), until #868.
    /// </param>
    /// <param name="Assistant">The door an assist lease's fifth line names, or null (<see cref="ReadAssistant"/>).</param>
    public sealed record Other(string Course, string Kind, int Pid, string? Moment, bool Alive, bool HasName = true,
                               IReadOnlyList<int>? Sections = null, string? Assistant = null);

    /// <summary>
    /// The first other program's lease that stands in the way of this
    /// asker's build, or null when nothing does. PURE: the contract's
    /// <c>workLeases.declining.cases</c> run straight through it.
    /// </summary>
    /// <param name="claim">
    /// Null for a look made BEFORE this program has taken its own build lease
    /// (every blocking lease counts). Otherwise this program's BUILD lease —
    /// never the earliest of its leases (the contract's last case shows the two
    /// builds that would allow) — and only leases taken before it count.
    /// </param>
    public static Other? FirstInTheWay(Asker asker, string courseCode, int myPid, Claim? claim, IEnumerable<Other> others)
    {
        string[] blocking = asker is Asker.AScheduledPublish or Asker.AnOutsideDeploy
            ? [Building, Publishing, Copying]
            : [Building, Publishing, Previewing, Copying];

        return others
            .Where(other => string.Equals(other.Course, courseCode, StringComparison.OrdinalIgnoreCase))
            .Where(other => other.Pid != myPid && other.Alive && other.HasName)
            .Where(other => blocking.Contains(other.Kind))
            .FirstOrDefault(other => claim is null || TakenBefore(other, claim));
    }

    /// <summary>
    /// Whether another lease was taken before this claim: an earlier moment,
    /// or the same moment and a lower process id. The moments are compared as
    /// TEXT, which is exact only for the one 28-character shape both apps
    /// write; anything else counts as earlier, because when the order cannot
    /// be told the other program is left alone.
    /// </summary>
    internal static bool TakenBefore(Other other, Claim claim)
    {
        if (other.Moment is not { } moment || !IsMomentShape(moment) || !IsMomentShape(claim.Moment))
            return true;
        int order = string.CompareOrdinal(moment, claim.Moment);
        return order < 0 || (order == 0 && other.Pid < claim.Pid);
    }

    internal static bool IsMomentShape(string moment) =>
        System.Text.RegularExpressions.Regex.IsMatch(moment, @"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{7}Z$");

    /// <summary>
    /// The first lease in this working folder that stands in the way of this
    /// asker building the course, read off disk, or null when nothing does.
    /// Pass the claim of the build lease this program has JUST taken — take,
    /// then look, with nothing awaited in between.
    /// </summary>
    public static Other? InTheWay(Asker asker, string workspacePath, string courseCode, Claim? claim) =>
        FirstInTheWay(asker, courseCode, Environment.ProcessId, claim, Others(workspacePath));

    /// <summary>
    /// The trail's sentence for a decline (<c>build declined, course busy
    /// elsewhere</c>): what was asked for, what the other holds, its process.
    /// </summary>
    public static string DeclineTrailLine(string asked, Other other) =>
        $"{asked} declined — another program on this computer holds the course's {other.Kind} lease (process {other.Pid})";

    /// <summary>Every lease file in the folder, read, but for those a launcher of this program's own holds (<see cref="HolderIsOwn"/>).</summary>
    private static List<Other> Others(string workspacePath)
    {
        var found = new List<Other>();
        IEnumerable<string> files;
        try { files = System.IO.Directory.EnumerateFiles(Directory(workspacePath), "*.lease"); }
        catch { return found; }

        var table = new ProcessTable();
        foreach (string file in files)
        {
            // <COURSE>.<kind>.<pid>.lease, read from the END: a name may hold dots.
            string[] parts = Path.GetFileName(file).Split('.');
            if (parts.Length < 4 || !int.TryParse(parts[^2], out int pid)) continue;
            string course = string.Join(".", parts[..^3]);
            string kind = parts[^3];

            string body;
            try { body = LeaseFiles.Read(file); }
            catch { continue; }
            var (name, start) = ReadBody(body);
            string[] lines = body.Replace("\r", "").Split('\n');
            string? moment = lines.Length > 2 && lines[2].Trim().Length > 0 ? lines[2].Trim() : null;

            bool alive = name is not null && IsAliveOnThisMachine(pid, name, start);
            // This program's own launcher, which holds what this program is doing.
            if (alive && pid != Environment.ProcessId && HolderIsOwn(Environment.ProcessId, pid, table.Facts)) continue;
            found.Add(new Other(course, kind, pid, moment, alive, name is not null,
                                kind is Building or Previewing or Publishing ? ReadSections(body) : null,
                                kind == Assisting ? ReadAssistant(body) : null));
        }
        return found;
    }

    // ---- Whose lease it is: shared-rules.json → workLeases.ownDescendants ---

    /// <summary>
    /// The names of the programs that are Plantoir
    /// (<c>ownDescendants.plantoirPrograms</c>): this app and the assistant's
    /// server. Compared without regard to case.
    /// </summary>
    internal static readonly IReadOnlyList<string> PlantoirPrograms = new[] { "Plantoir", "plantoir-mcp" };

    /// <summary>One process, as the process table gives it.</summary>
    /// <param name="Plantoir">Whether its name is one of <see cref="PlantoirPrograms"/>; null when it has no readable name.</param>
    internal sealed record ProcessFacts(int Id, int Parent, long Started, bool? Plantoir);

    /// <summary>More parents than any launcher has, so a table that goes round in a circle ends the walk.</summary>
    private const int MostParents = 32;

    /// <summary>
    /// Whether a live lease's holder is this program, or a launcher for which
    /// this program is the FIRST Plantoir met going up its parents (#962).
    /// <c>deploy.ps1</c> holds leases of its own whoever starts it, and the
    /// window must not be stopped by those of the deploy it started. Another
    /// Plantoir program is always another holder, even one this program
    /// started: the window's assistant works in <c>plantoir-mcp</c>, a child of
    /// the app, and its build lease is what stops the window building the same
    /// course at the same time. Whatever the table does not answer makes the
    /// holder another program. PURE: <c>ownDescendants.cases</c>.
    /// </summary>
    internal static bool HolderIsOwn(int me, int holder, Func<int, ProcessFacts?> table)
    {
        if (holder == me) return true;
        if (table(holder) is not { } process) return false;
        for (int step = 0; step < MostParents; step++)
        {
            if (process.Plantoir is not false) return false;
            if (process.Parent <= 0 || table(process.Parent) is not { } parent) return false;
            // Windows keeps the id of a parent that has ended, and hands it on.
            if (parent.Started > process.Started) return false;
            if (parent.Id == me) return true;
            process = parent;
        }
        return false;
    }

    // ---- Reading a lease: file-formats.json → workLease -------------------

    /// <summary>
    /// The owner's name (line 2) and start (line 4, the mac's) from a lease's
    /// body, each null when absent or empty. Carriage returns and spaces round
    /// a line are not part of it. PURE: <c>workLease.bodyCases</c>.
    /// </summary>
    public static (string? Name, string? Start) ReadBody(string body)
    {
        string[] lines = body.Replace("\r", "").Split('\n');
        string? Line(int index) =>
            lines.Length > index && lines[index].Trim() is { Length: > 0 } text ? text : null;
        return (Line(1), Line(3));
    }

    /// <summary>
    /// The key an assist lease's fifth line names, or null when it has no
    /// such line or no door has that key. By its index, so a key on another
    /// line names nothing. PURE: <c>workLease.bodyCases</c> → <c>assistant</c>.
    /// </summary>
    public static string? ReadAssistant(string body)
    {
        string[] lines = body.Replace("\r", "").Split('\n');
        return lines.Length > 4 ? OutsideAssistantNaming.KeyOf(lines[4]) : null;
    }

    /// <summary>
    /// The sections a build, preview or publish lease's sixth line names, or
    /// null when it names none: anything in the line that does not read makes
    /// the whole line not read. PURE: <c>workLease.bodyCases</c>.
    /// </summary>
    public static IReadOnlyList<int>? ReadSections(string body)
    {
        string[] lines = body.Replace("\r", "").Split('\n');
        if (lines.Length < 6) return null;
        string[] words = lines[5].Trim().Split(' ');
        if (words.Length < 2 || words[0] != "sections") return null;
        var sections = new List<int>();
        for (int at = 1; at < words.Length; at++)
        {
            Match entry = Regex.Match(words[at], @"^([0-9]+)=([^@]+)(?:@([0-9]+))?$");
            if (!entry.Success || !IsMomentShape(entry.Groups[2].Value)) return null;
            if (!int.TryParse(entry.Groups[1].Value, out int section) || section < 1 || sections.Contains(section)) return null;
            if (entry.Groups[3].Success
                && (!int.TryParse(entry.Groups[3].Value, out int port) || port is < 1 or > 65535)) return null;
            sections.Add(section);
        }
        return sections;
    }

    // ---- Who counts as alive: shared-rules.json → workLeases.liveness -----

    /// <summary>What asking whether a process exists answered.</summary>
    public enum Signal { Exists, NoSuchProcess, NotPermitted, OtherError }

    /// <summary>What the process table answered.</summary>
    public enum TableAnswer { Entry, NoSuchProcess, CouldNotAsk, NotAsked }

    /// <summary>What the process table said about a process.</summary>
    /// <param name="Name">The process's name, or null.</param>
    /// <param name="Finished">It has exited but is still held (the mac's zombie).</param>
    /// <param name="Start">When it started, as the mac writes line 4, or null.</param>
    public sealed record TableEntry(string? Name, bool Finished, string? Start);

    /// <summary>
    /// The liveness rule, run on what was asked rather than on a live process,
    /// in the contract's order. PURE: <c>workLeases.liveness.cases</c>. Only a
    /// positive answer that nobody is there counts as gone; can't tell is ALIVE.
    /// </summary>
    public static bool IsAlive(int pid, Signal signal, TableAnswer answer, TableEntry? entry,
                               string? leaseName, string? leaseStart)
    {
        if (pid <= 0) return false;
        if (signal == Signal.NoSuchProcess) return false;
        if (answer == TableAnswer.NoSuchProcess) return false;
        if (answer == TableAnswer.Entry && entry is not null)
        {
            if (entry.Finished) return false;
            if (leaseName is not null && entry.Name is not null && !SameName(leaseName, entry.Name)) return false;
            if (leaseStart is not null && entry.Start is not null && !SameStart(leaseStart, entry.Start)) return false;
        }
        return true;
    }

    /// <summary>A start written with no point is in whole seconds (<c>deploy.sh</c>'s), and is compared on them (#956).</summary>
    private static bool SameStart(string leaseStart, string tableStart) =>
        leaseStart == (leaseStart.Contains('.') ? tableStart : tableStart.Split('.')[0]);

    /// <summary>
    /// Names compared without regard to case, on the first sixteen characters
    /// — all the mac's process table keeps. Harmless here, where the table
    /// keeps the whole name.
    /// </summary>
    private static bool SameName(string a, string b)
    {
        static string Cut(string name) => name.Length > 16 ? name[..16] : name;
        return string.Equals(Cut(a), Cut(b), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The first four lines of every lease this process writes
    /// (<c>file-formats.json</c> → <c>workLease.lines</c>): id, name,
    /// <paramref name="moment"/>, and this process's START, so a lease left by a
    /// program that crashed is not taken for that of a later one of the same
    /// name and id (#828). A start that cannot be read leaves the fourth line
    /// empty, never out: what a lease says after these is found by its line.
    /// </summary>
    internal static string FirstFourLines(string moment)
    {
        using var me = Process.GetCurrentProcess();
        string start = "";
        try { start = StartMoment(me.StartTime); }
        catch { /* none to record: the name check still applies */ }
        return $"{Environment.ProcessId}\n{me.ProcessName}\n{moment}\n{start}\n";
    }

    /// <summary>
    /// The body of a lease this process writes: id, name, the moment (UTC,
    /// "O"), and — when <paramref name="withStart"/> — this process's START on
    /// line 4, the mac's spelling (seconds since 1970, a dot, six digits).
    /// The import lease carries line 4 since #244 (#245's ask): every copy of
    /// Plantoir is called Plantoir, so without the start a recycled id read as
    /// alive would refuse every retry of that import until the unrelated
    /// process exited.
    /// </summary>
    public static string LeaseBody(bool withStart)
    {
        string moment = DateTime.UtcNow.ToString("O");
        if (withStart) return FirstFourLines(moment);
        using var me = Process.GetCurrentProcess();
        return $"{Environment.ProcessId}\n{me.ProcessName}\n{moment}\n";
    }

    /// <summary>
    /// Whether the process a lease names is alive here, by the liveness rule.
    /// An IMPORT lease with no name line is judged as written by Plantoir, the
    /// only program that ever wrote one (<c>workLeases.liveness</c>, the two
    /// import cases) — never on the id alone.
    /// </summary>
    public static bool OwnerIsAlive(int pid, string? recordedName, string? recordedStart, string kind) =>
        recordedName is null && kind != Importing
            ? false
            : IsAliveOnThisMachine(pid, recordedName ?? "Plantoir", recordedStart);

    /// <summary>The import lease's kind: a reference course's staging folder is being made.</summary>
    public const string Importing = "import";

    /// <summary>The liveness rule, asked of this machine's real process table.</summary>
    private static bool IsAliveOnThisMachine(int pid, string leaseName, string? leaseStart)
    {
        if (pid <= 0) return false;
        Process owner;
        try { owner = Process.GetProcessById(pid); }
        catch (ArgumentException) { return false; }                // no such process: stale
        catch { return true; }                                     // can't tell: assume busy

        try
        {
            bool finished;
            try { finished = owner.HasExited; }
            catch (System.ComponentModel.Win32Exception) { finished = false; }   // another account's: it exists
            string? start;
            try { start = StartMoment(owner.StartTime); }
            catch { start = null; }
            return IsAlive(pid, Signal.Exists, TableAnswer.Entry,
                new TableEntry(owner.ProcessName, finished, start), leaseName, leaseStart);
        }
        catch (InvalidOperationException) { return false; }        // exited while we looked: stale
        catch { return true; }                                     // can't tell: assume busy
    }

    /// <summary>A start time as the mac writes line 4: whole seconds since 1970, a dot, six digits of microseconds.</summary>
    internal static string StartMoment(DateTime started)
    {
        long ticks = started.ToUniversalTime().Ticks - DateTime.UnixEpoch.Ticks;
        return $"{ticks / TimeSpan.TicksPerSecond}.{ticks % TimeSpan.TicksPerSecond / 10:D6}";
    }
    /// <summary>
    /// What a build or deploy turned away by another program's lease is told:
    /// <see cref="CourseIsBeingCopied"/> when that lease is a copy being saved
    /// (bundle 6a ruling 4, the mac's sentence), otherwise the window's
    /// <see cref="CourseIsBeingBuiltElsewhere"/> or the assistant's
    /// <see cref="CourseIsBusy"/>.
    /// </summary>
    public static string DeclinedInTheWindow(string course, string kind) =>
        kind == Copying ? AssistWording.CourseIsBeingCopied(course) : AssistWording.CourseIsBeingBuiltElsewhere(course);

    public static string DeclinedForTheAssistant(string course, string kind) =>
        kind == Copying ? AssistWording.CourseIsBeingCopied(course) : AssistWording.CourseIsBusy(course);

    /// <summary>
    /// What an OUTSIDE assistant is told when its rebuild or deploy is held
    /// back (#436): <see cref="AssistWording.CourseIsBeingBuilt"/>, or the
    /// copy sentence when the course is being zipped. Never
    /// <see cref="AssistWording.CourseIsBusy"/>, which keeps its other uses.
    /// </summary>
    public static string HeldBackForAnOutsideAssistant(string course, string kind) =>
        kind == Copying ? AssistWording.CourseIsBeingCopied(course) : AssistWording.CourseIsBeingBuilt(course);

}
