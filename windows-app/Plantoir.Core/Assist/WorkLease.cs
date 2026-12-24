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
    /// When and by whom a section, or the whole course, was taken (UTC, .NET's
    /// round-trip "O" form, and this process's id). What the take-then-check
    /// rule compares (<c>shared-rules.json</c> → <c>workLeases.declining.takeThenCheck</c>).
    /// </summary>
    /// <param name="Moment">Empty when the file does not say what was taken: then every blocking lease counts as taken before it.</param>
    public sealed record Claim(string Moment, int Pid);

    /// <summary>
    /// Who in this process holds each lease file, by its path, under
    /// <see cref="HoldersLock"/> (873-9d2, the mac's <c>WorkLeaseRegistry</c>: "One
    /// file per folder, course and kind ... ending one keeps it, ending both removes
    /// it"). A restore's build lease and a Preview's share one file name, so the
    /// file is written by the first holder and removed only by the last; its first
    /// moment stays, so another program reads the earliest claim, and only the
    /// sections it names change as holders come and go (#1089).
    /// </summary>
    private static readonly Dictionary<string, HeldFile> HoldersOfEachFile = new(StringComparer.OrdinalIgnoreCase);

    private static readonly object HoldersLock = new();

    /// <summary>
    /// One lease file of this process: who holds it now, and since when for
    /// each section. A section keeps its moment while anybody here holds it,
    /// whoever else comes or goes (<c>workLeases.declining.sections
    /// .oneMomentPerSection</c>). Under <see cref="HoldersLock"/>.
    /// </summary>
    private sealed class HeldFile(string? assistant)
    {
        private readonly List<Held> _holders = new();

        /// <summary>When each section held now was taken, lowest section first.</summary>
        private readonly SortedDictionary<int, string> _sectionsTaken = new();

        /// <summary>When work on the whole course began, or null while there is none.</summary>
        private string? _courseTaken;

        /// <summary>Line 3: when the file was first taken. Never later than any section's moment.</summary>
        private string _firstMoment = "";

        /// <summary>The text last written to the file, or null for none: what other programs can read.</summary>
        public string? OnDisk { get; set; }

        public bool IsHeld => _holders.Count > 0;

        /// <summary>Adds a holder, and answers when what it holds was taken: now, or earlier when somebody here holds it already.</summary>
        public string Add(Held holder, string now)
        {
            if (_holders.Count == 0) _firstMoment = now;
            _holders.Add(holder);
            if (holder.Section is not int section) return _courseTaken ??= now;
            if (!_sectionsTaken.TryGetValue(section, out string? taken))
            {
                taken = now;
                _sectionsTaken[section] = taken;
            }
            return taken;
        }

        public void Remove(Held holder)
        {
            _holders.Remove(holder);
            foreach (Held other in _holders)
            {
                if (other.Section == holder.Section) return;
            }
            if (holder.Section is int section) _sectionsTaken.Remove(section);
            else _courseTaken = null;
        }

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
            string body = FirstFourLines(_firstMoment);
            if (assistant is not null) return body + assistant + "\n";
            if (_courseTaken is not null || _sectionsTaken.Count == 0) return body;
            var entries = new List<string>();
            foreach ((int section, string taken) in _sectionsTaken)
            {
                int? port = null;
                foreach (Held holder in _holders)
                {
                    if (holder.Section == section && holder.Port is not null) port = holder.Port;
                }
                entries.Add($"{section}={taken}" + (port is null ? "" : $"@{port}"));
            }
            // The fifth line is an assistant's, so here it is empty.
            return body + $"\nsections {string.Join(" ", entries)}\n";
        }
    }

    /// <summary>A lease this process holds. Disposing releases it; the file goes when the last holder of it does.</summary>
    public sealed class Held : IDisposable
    {
        private readonly string _path;
        private bool _done;

        internal Held(string path, int? section, int? port)
        {
            _path = path;
            Section = section;
            Port = port;
        }

        /// <summary>The section this is for; null holds the whole course.</summary>
        internal int? Section { get; }

        /// <summary>A preview's address inside the website builder.</summary>
        internal int? Port { get; }

        /// <summary>
        /// The claim this process's build compares against: when what it holds
        /// was taken, as the file says it. Never line 3 of a file written
        /// earlier for another section.
        /// </summary>
        public Claim Claim { get; internal set; } = new("", Environment.ProcessId);

        public void Dispose()
        {
            lock (HoldersLock)
            {
                // A second dispose of one holder changes nothing.
                if (_done) return;
                _done = true;
                if (HoldersOfEachFile.TryGetValue(_path, out HeldFile? file))
                {
                    file.Remove(this);
                    if (file.IsHeld)
                    {
                        // The section that ended is no longer named.
                        WriteAgain(_path, file);
                        return;
                    }
                }
                HoldersOfEachFile.Remove(_path);
                LeaseFiles.Remove(_path);
            }
        }
    }

    /// <summary>
    /// Claim a course, or one section of it, for this process. Disposing
    /// releases it; so does the process ending, since a lease whose owner is
    /// gone is ignored.
    /// </summary>
    /// <param name="section">The section the work is on, named in the file, so that only that section is held (#868); null for work on the whole course.</param>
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
        var held = new Held(path, SectionAsked(section), port);
        lock (HoldersLock)
        {
            string? taken = null;
            if (!HoldersOfEachFile.TryGetValue(path, out HeldFile? file))
            {
                file = new HeldFile(kind == Assisting ? OutsideAssistantNaming.KeyOf(assistant) : null);
                HoldersOfEachFile[path] = file;
                HeldFile first = file;
                try
                {
                    System.IO.Directory.CreateDirectory(Directory(workspacePath));
                    LeaseFiles.Write(path, () =>
                    {
                        // Whole and naming its section from the first instant it can be seen, so work
                        // on another section is never turned away by it.
                        taken = first.Add(held, Now());
                        if (!LeaseFiles.PutInPlace(path, first.Body())) return;
                        LeaseFiles.OfATest.Value?.LeaseIsInPlace?.Invoke(path);
                        // Then taken again from a moment read with the file already there. A moment
                        // read before it could be earlier than that of a program which looked while the
                        // file was not there yet, and both would go. Until the second text is in place
                        // others read the earlier moment, and give way.
                        first.Remove(held);
                        taken = first.Add(held, Now());
                        string body = first.Body();
                        if (LeaseFiles.PutInPlace(path, body)) first.OnDisk = body;
                    });
                }
                catch { /* an unwritable folder must not stop the work itself */ }
            }
            // A later holder keeps the file's first moment and every section's own.
            taken ??= file.Add(held, Now());
            // Not in the file yet, so no other program gives way to it: this one gives way to every other.
            if (WriteAgain(path, file)) held.Claim = new Claim(taken, Environment.ProcessId);
        }
        return held;
    }

    /// <summary>This moment, as line 3 and each section's entry write it. Read under <see cref="HoldersLock"/>, so no entry is earlier than line 3.</summary>
    private static string Now() => DateTime.UtcNow.ToString("O");

    /// <summary>
    /// A section as the lease rules ask it: null, the whole course, for none
    /// and for 0 or less (the mac's <c>WorkLeaseRegistry.sectionAsked</c>).
    /// </summary>
    private static int? SectionAsked(int? section) => section is > 0 ? section : null;

    /// <summary>
    /// Writes a held lease's text again, whole, when it has changed: a reader
    /// meets the old text or the new, never no lease. Refused, it is tried again
    /// off this thread, with the text as it is by then. True when the file says
    /// what is held. Under <see cref="HoldersLock"/>.
    /// </summary>
    private static bool WriteAgain(string path, HeldFile file)
    {
        if (SaysWhatIsHeld(path, file)) return true;
        LeaseFiles.TryLater(() =>
        {
            lock (HoldersLock)
            {
                // Given back meanwhile: there is nothing to write.
                return !HoldersOfEachFile.TryGetValue(path, out HeldFile? now) || SaysWhatIsHeld(path, now);
            }
        });
        return false;
    }

    /// <summary>One try at making the file say what is held. Under <see cref="HoldersLock"/>.</summary>
    private static bool SaysWhatIsHeld(string path, HeldFile file)
    {
        string body = file.Body();
        if (body == file.OnDisk) return true;
        if (!LeaseFiles.Replace(path, body)) return false;
        file.OnDisk = body;
        return true;
    }

    /// <summary>
    /// What OTHER processes are currently doing to this course — "assist",
    /// "preview", "publish", "build" — with duplicates removed. Empty means free.
    ///
    /// Our own leases are excluded: a process is never in its own way, and
    /// including them would have the app refuse its own publish.
    /// </summary>
    /// <param name="section">Only what holds this section, or the whole course; null asks about the whole course, which every lease holds.</param>
    public static IReadOnlyList<string> HeldBy(string workspacePath, string courseCode, int? section = null) =>
        Others(workspacePath)
            .Where(other => string.Equals(other.Course, courseCode, StringComparison.OrdinalIgnoreCase))
            .Where(other => other.Pid != Environment.ProcessId && other.Alive && other.HasName && other.Holds(SectionAsked(section)))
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

    public static bool IsHeld(string workspacePath, string courseCode, string kind, int? section = null) =>
        HeldBy(workspacePath, courseCode, section).Contains(kind);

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
    /// <param name="section">
    /// The section a rebuild or a deploy is of; null for a page write, which
    /// every section's build reads (<c>sections.whatStaysCourseWide</c>).
    /// </param>
    public static OutsideMeeting WhatAnOutsideChangeMeets(string workspacePath, string courseCode, int? section = null) =>
        OutsideMeets(HeldBy(workspacePath, courseCode, section));

    /// <summary>One lease file as a reader sees it.</summary>
    /// <param name="Moment">Line 3, or null when there is none.</param>
    /// <param name="Alive">What the liveness rule answered for its owner.</param>
    /// <param name="HasName">Whether line 2 names the owner. A build, preview
    /// or publish lease without one is treated as gone.</param>
    /// <param name="Sections">The sections line 6 names, or null for none: then it holds the whole course.</param>
    /// <param name="Assistant">The door an assist lease's fifth line names, or null (<see cref="ReadAssistant"/>).</param>
    public sealed record Other(string Course, string Kind, int Pid, string? Moment, bool Alive, bool HasName = true,
                               IReadOnlyList<SectionEntry>? Sections = null, string? Assistant = null)
    {
        /// <summary>Whether line 6 names this section. A lease that names none names no section, though it holds every one.</summary>
        public bool Names(int section) => EntryFor(section) is not null;

        /// <summary>Whether it holds this section; null asks about the whole course, which every lease holds.</summary>
        public bool Holds(int? section) => section is not int asked || Sections is null || Names(asked);

        /// <summary>
        /// When this section was taken: its own entry's moment, and line 3 for
        /// a lease that names none and for the whole course. Line 3 is never
        /// later than an entry, so that reading holds more, never less.
        /// </summary>
        public string? MomentFor(int? section) =>
            section is int asked && EntryFor(asked) is { } entry ? entry.Moment : Moment;

        private SectionEntry? EntryFor(int section)
        {
            foreach (SectionEntry entry in Sections ?? Array.Empty<SectionEntry>())
            {
                if (entry.Section == section) return entry;
            }
            return null;
        }
    }

    /// <summary>One section a lease's sixth line names: when it was taken, and a preview's address inside the website builder.</summary>
    public sealed record SectionEntry(int Section, string Moment, int? Port = null);

    /// <summary>
    /// The first other program's lease that stands in the way of this
    /// asker's build, or null when nothing does. PURE: the contract's
    /// <c>workLeases.declining.cases</c> and <c>.sections.cases</c> run straight
    /// through it.
    /// </summary>
    /// <param name="claim">
    /// Null for a look made BEFORE this program has taken its own build lease
    /// (every blocking lease counts). Otherwise this program's BUILD lease —
    /// never the earliest of its leases (the contract's last case shows the two
    /// builds that would allow) — and only leases taken before it count.
    /// </param>
    /// <param name="section">
    /// The section the build is of. Null, the default, asks for the whole
    /// course, which every lease of it stands in the way of: a caller that
    /// names no section is held back more, never less.
    /// </param>
    public static Other? FirstInTheWay(Asker asker, string courseCode, int myPid, Claim? claim, IEnumerable<Other> others,
                                       int? section = null)
    {
        int? asked = SectionAsked(section);
        string[] blocking = asker is Asker.AScheduledPublish or Asker.AnOutsideDeploy
            ? [Building, Publishing, Copying]
            : [Building, Publishing, Previewing, Copying];

        return others
            .Where(other => string.Equals(other.Course, courseCode, StringComparison.OrdinalIgnoreCase))
            .Where(other => other.Pid != myPid && other.Alive && other.HasName)
            .Where(other => blocking.Contains(other.Kind) && other.Holds(asked))
            .FirstOrDefault(other => claim is null || TakenBefore(other, claim, asked));
    }

    /// <summary>
    /// Whether another lease was taken before this claim: an earlier moment,
    /// or the same moment and a lower process id. The moments are compared as
    /// TEXT, which is exact only for the one 28-character shape both apps
    /// write; anything else counts as earlier, because when the order cannot
    /// be told the other program is left alone. The other's moment is the one it
    /// took <paramref name="section"/> at.
    /// </summary>
    internal static bool TakenBefore(Other other, Claim claim, int? section)
    {
        if (other.MomentFor(section) is not { } moment || !IsMomentShape(moment) || !IsMomentShape(claim.Moment))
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
    /// <param name="section">The section the build is of; null for the whole course.</param>
    public static Other? InTheWay(Asker asker, string workspacePath, string courseCode, Claim? claim, int? section = null) =>
        FirstInTheWay(asker, courseCode, Environment.ProcessId, claim, Others(workspacePath), section);

    /// <summary>
    /// The trail's sentence for a decline (<c>build declined, course busy
    /// elsewhere</c>): what was asked for, what the other holds, its process.
    /// "Section N of the course" when the other's lease names the section
    /// asked about (<c>activityTrail.mustRecord</c>, the mac's <c>declinedLine</c>).
    /// </summary>
    /// <param name="section">The section asked about.</param>
    public static string DeclineTrailLine(string asked, Other other, int section) =>
        $"{asked} declined — another program on this computer holds {(other.Names(section) ? $"Section {section} of the course" : "the course")}'s {other.Kind} lease (process {other.Pid})";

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
            catch (Exception gone) when (gone is FileNotFoundException or DirectoryNotFoundException) { continue; }
            catch
            {
                // There, and shut however often it was read again (LeaseFiles.Read): a hold that cannot
                // be read holds the whole course, taken nobody knows when, for as long as its owner lives.
                if (pid != Environment.ProcessId && IsAliveOnThisMachine(pid, null, null)
                    && !HolderIsOwn(Environment.ProcessId, pid, table.Facts))
                    found.Add(new Other(course, kind, pid, Moment: null, Alive: true));
                continue;
            }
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
    public static IReadOnlyList<SectionEntry>? ReadSections(string body)
    {
        string[] lines = body.Replace("\r", "").Split('\n');
        if (lines.Length < 6) return null;
        string[] words = lines[5].Trim().Split(' ');
        if (words.Length < 2 || words[0] != "sections") return null;
        var sections = new List<SectionEntry>();
        for (int at = 1; at < words.Length; at++)
        {
            Match entry = Regex.Match(words[at], @"^([0-9]+)=([^@]+)(?:@([0-9]+))?$");
            if (!entry.Success || !IsMomentShape(entry.Groups[2].Value)) return null;
            if (!int.TryParse(entry.Groups[1].Value, out int section) || section < 1
                || sections.Exists(one => one.Section == section)) return null;
            int? port = null;
            if (entry.Groups[3].Success)
            {
                if (!int.TryParse(entry.Groups[3].Value, out int number) || number is < 1 or > 65535) return null;
                port = number;
            }
            sections.Add(new SectionEntry(section, entry.Groups[2].Value, port));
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
        (string name, string start) = ThisProcess.Value;
        return $"{Environment.ProcessId}\n{name}\n{moment}\n{start}\n";
    }

    /// <summary>
    /// This process's name and start, asked of Windows once: neither changes,
    /// and asking takes longer than writing the lease, between its moment being
    /// read and other programs being able to see it. A failure is not kept.
    /// </summary>
    private static readonly Lazy<(string Name, string Start)> ThisProcess = new(() =>
    {
        using var me = Process.GetCurrentProcess();
        string start = "";
        try { start = StartMoment(me.StartTime); }
        catch { /* none to record: the name check still applies */ }
        return (me.ProcessName, start);
    }, LazyThreadSafetyMode.PublicationOnly);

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
    private static bool IsAliveOnThisMachine(int pid, string? leaseName, string? leaseStart)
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
    /// <see cref="CourseIsBusy"/>. A deploy's sentences, and the assistants',
    /// name the course even when the lease names the section, as the mac's do;
    /// a preview's is <see cref="PreviewDeclinedInTheWindow"/>.
    /// </summary>
    public static string DeclinedInTheWindow(string course, string kind) =>
        kind == Copying ? AssistWording.CourseIsBeingCopied(course) : AssistWording.CourseIsBeingBuiltElsewhere(course);

    /// <summary>
    /// What Cannot Preview Yet says when another program's lease has declined
    /// a preview of <paramref name="section"/> (the mac's
    /// <c>previewDeclinedSentence</c>): the copy sentence for a copy; a deploy
    /// that names the section is told as this app's own is; then the section
    /// when the lease in the way names it, and the course when it does not. Any
    /// publish lease counts, so the order the files were read in changes nothing.
    /// PURE: <c>previewWhileItsSectionDeploys.leaseCases</c>.
    /// </summary>
    /// <param name="others">The live leases other programs hold in the working folder.</param>
    public static string PreviewDeclinedInTheWindow(string course, int section, Other inTheWay, IEnumerable<Other> others)
    {
        if (inTheWay.Kind == Copying) return AssistWording.CourseIsBeingCopied(course);
        string number = section.ToString(System.Globalization.CultureInfo.InvariantCulture);
        foreach (Other other in others.Append(inTheWay))
        {
            if (other.Kind == Publishing && other.Names(section)
                && string.Equals(other.Course, inTheWay.Course, StringComparison.OrdinalIgnoreCase))
                return AssistWording.SectionIsBeingDeployed(course, number);
        }
        return inTheWay.Names(section)
            ? AssistWording.SectionIsBeingBuiltElsewhere(course, number)
            : AssistWording.CourseIsBeingBuiltElsewhere(course);
    }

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
