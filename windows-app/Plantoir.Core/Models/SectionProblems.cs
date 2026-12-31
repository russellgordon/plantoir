using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Models;

/// <summary>
/// Every section's record of its problems that this app has read, and what the
/// teacher has done about them here (#734, the mac's <c>SectionProblems.swift</c>).
/// </summary>
/// <remarks>
/// <para><b>The RECORDS are on disk</b>, the build's written by the shared
/// Python and the website check's by <see cref="WebsiteCheckRun"/>; this
/// store only reads them, at the moments one can have changed: a
/// <c>PLANTOIR_PROBLEMS:</c> marker in a run this app watched
/// (<see cref="NoteMarker"/>), a section view appearing, the window becoming
/// active (an MCP server's, a terminal's or a scheduled run's build), the
/// scheduled-deploy watcher moving, and the working folder's courses loading.
/// Never from a view's drawing: the sidebar's marker reads
/// <see cref="HasMarker"/>, which is memory only.</para>
///
/// <para><b>Read off the interface thread</b> (<see cref="ReloadAsync"/>): the
/// files are read on a worker and the result applied on the caller's thread.
/// A file whose size and time have not moved since the last read is not read
/// again, so the window coming to the front costs a stat per section, not a
/// parse. The pages its links are on are read each time all the same: a link on
/// a page hidden since the build is no problem (<c>hiddenSince</c>, #1222).</para>
///
/// <para><b>Keyed by <see cref="SectionKey"/></b> — #706/#728's canonical
/// folder, course case-insensitively, section — so a folder typed two ways is
/// one entry. A course is read WHOLE, because another section's record decides
/// what this one's rows say (<c>rowState</c>).</para>
///
/// <para>What a teacher has ANSWERED is on disk
/// (<see cref="ProblemsAcknowledgements"/>), so a relaunch does not bring
/// back a line that was dismissed. Ticks and the tab each section shows are kept for the
/// session only, here rather than in the view, because a view is rebuilt on
/// every change of selection and Show must survive that.</para>
///
/// <para>Process-wide state: its tests run in the
/// <c>SharedActivityState</c> collection.</para>
/// </remarks>
public static class SectionProblems
{
    /// <summary>A section's tabs, in the order of the bar (<see cref="SectionTabBar"/> says which are in it).</summary>
    public enum Tab { Website, Coverage, Problems }

    /// <summary>
    /// What one file read gave: the record (or none) without the links on pages
    /// hidden since its build, which is what the app shows; the same with every
    /// row that was written, which is what an answer covers; and what the two
    /// files held. Both records are the build's with the website check's rows
    /// after them (#1233, <c>websiteCheck.record.joinedWithTheBuild</c>).
    /// </summary>
    public sealed record FileRead(int Section, SectionProblemsRecord? Record, SectionProblemsRecord? AsWritten, Files Files);

    /// <summary>
    /// The build's <c>.problems.json</c> and the last website check's
    /// <c>.website-check.json</c> beside it (#1233), each with the size and
    /// time it was read at, and whether the build's own problems had been
    /// answered then, which the joined record depends on.
    /// </summary>
    public sealed record Files(SectionProblemsRecord? Build, FileStamp BuildStamp, WebsiteCheckRecord? Check, FileStamp CheckStamp, bool BuildWasAnswered)
    {
        /// <summary>Whether a read made of these is still what <paramref name="other"/> gives.</summary>
        public bool AreAs(Files other) =>
            BuildStamp == other.BuildStamp && CheckStamp == other.CheckStamp && BuildWasAnswered == other.BuildWasAnswered;
    }

    /// <summary>A file's size and time; no file is a size of -1.</summary>
    public readonly record struct FileStamp(long Length, DateTime WrittenUtc)
    {
        public static FileStamp Of(string path)
        {
            try
            {
                var info = new FileInfo(path);
                if (info.Exists) return new FileStamp(info.Length, info.LastWriteTimeUtc);
            }
            catch (Exception) { }
            return new FileStamp(-1, DateTime.MinValue);
        }
    }

    private sealed record Kept(SectionProblemsRecord? Record, SectionProblemsRecord? AsWritten, Files Files);

    private static readonly object Gate = new();
    private static readonly Dictionary<SectionKey, Kept> Records = new();
    private static readonly Dictionary<SectionKey, Tab> Tabs = new();
    private static readonly Dictionary<SectionKey, HashSet<string>> Unticked = new();
    /// <summary>How many hidden pages each section's band says are linked to, kept while the app is open (#991).</summary>
    private static readonly Dictionary<SectionKey, int> HiddenPagesLinked = new();
    /// <summary>Each section's newest read of that line, so an older one that waited for its file is not kept over it (#1037).</summary>
    private static readonly Dictionary<SectionKey, object> HiddenPagesReads = new();
    /// <summary>The band's lines Narrator has been told, by section and line (#991).</summary>
    private static readonly Dictionary<(SectionKey Section, string Line), string> Told = new();

    /// <summary>
    /// Each working folder's answers file, read ONCE (by the first read of a
    /// record, on a worker) and kept: the interface thread asks it from memory
    /// — every redraw of the band — and an answer
    /// the file could not keep (a replace refused by a scanner) still holds
    /// until the app closes. Every change is written through to the file,
    /// which is what a relaunch reads. Keyed by the folder as
    /// <see cref="WorkingFolder.Resolved"/> spells it, case-insensitively.
    /// </summary>
    private static readonly Dictionary<string, ProblemsAcknowledgements> Acks = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The folder's answers, from memory after the first read. Call under
    /// <see cref="ProblemsAcknowledgements.Gate"/>. Answers whose file could
    /// not be read are asked for again, without a wait, when the worker reads
    /// the course (<paramref name="asksAgain"/>), and what was answered
    /// meanwhile is added to them (#1037).
    /// </summary>
    private static ProblemsAcknowledgements AcknowledgementsOf(string folder, bool asksAgain = false)
    {
        string key = WorkingFolder.Resolved(folder);
        Acks.TryGetValue(key, out ProblemsAcknowledgements? kept);
        if (kept is not null && !(asksAgain && kept.CouldNotBeRead)) return kept;
        ProblemsAcknowledgements read = ProblemsAcknowledgements.Read(folder, kept is null ? null : _ => { });
        if (kept is not null)
        {
            if (read.CouldNotBeRead) return kept;
            read.TakeIn(kept);
        }
        Acks[key] = read;
        return read;
    }

    /// <summary>
    /// Where a working folder's records are: where the LAUNCHERS built
    /// (<see cref="BuildOutputLocation.WhereTheLaunchersBuild"/>), which under
    /// <c>--state-dir</c> is not <see cref="BuildOutputLocation.BuildsRootFor"/>
    /// (#664). A test points it at a folder of its own.
    /// </summary>
    public static Func<string, string> BuildsRootFor { get; set; } = BuildOutputLocation.WhereTheLaunchersBuild;

    /// <summary>A section's record may have changed: the folder and course, on the thread that applied it.</summary>
    public static event Action<string, string>? Changed;

    /// <summary>
    /// A run in this app printed a <c>PLANTOIR_PROBLEMS:</c> marker — the
    /// section view's own preview, a deploy that outlived its view, the in-app
    /// assistant's build. Raised on the runner's interface thread.
    /// </summary>
    public static event Action<SectionProblemsMarker>? MarkerArrived;

    /// <summary>
    /// A run in this app printed the links checklist's marker (#991), which
    /// comes after the problems' in the same build: the offer on disk has just
    /// been written or taken away. Raised on the runner's interface thread.
    /// </summary>
    public static event Action<Plantoir.Core.Assist.LinksChecklistMarker>? LinksMarkerArrived;

    /// <summary>Called by <see cref="ScriptRunner"/> when a run prints the links checklist's marker.</summary>
    public static void NoteLinksMarker(Plantoir.Core.Assist.LinksChecklistMarker marker) => LinksMarkerArrived?.Invoke(marker);

    /// <summary>Called by <see cref="ScriptRunner"/> when a run prints a marker.</summary>
    public static void NoteMarker(SectionProblemsMarker marker) => MarkerArrived?.Invoke(marker);

    /// <summary>
    /// Plantoir published or hid pages of a course (the working folder, and the
    /// course's code): a link on a page now hidden is no longer a problem,
    /// without a build (#1222). Raised on whatever thread made the change. An
    /// Undo or a Redo reads the courses again, and the records with them.
    /// </summary>
    public static event Action<string, string>? PagesChanged;

    /// <summary>Called once the pages are written.</summary>
    internal static void NoteThePagesChanged(string folder, string courseCode) => PagesChanged?.Invoke(folder, courseCode);

    // ---- Reading -----------------------------------------------------------

    /// <summary>
    /// Reads every section of a course from disk — PURE I/O, safe on a worker
    /// thread. A section whose file has not moved since the last read is not
    /// parsed again; the pages its links are on are asked each time. And it puts each changed set
    /// on the trail once (<see cref="NoteOnTheTrailOnce"/>), here rather than
    /// on the interface thread, because that reads and writes a file too.
    /// </summary>
    public static IReadOnlyList<FileRead> ReadCourse(string folder, string courseCode, IEnumerable<int> sections)
    {
        var reads = new List<FileRead>();
        string root;
        try { root = BuildsRootFor(folder); }
        catch (Exception) { return reads; }
        // Here, on the worker, so the interface thread never reads it.
        lock (ProblemsAcknowledgements.Gate) _ = AcknowledgementsOf(folder, asksAgain: true);
        foreach (int section in sections.Distinct())
        {
            Kept? known;
            lock (Gate) Records.TryGetValue(SectionKey.For(folder, courseCode, section), out known);
            var files = ReadTheFiles(root, folder, courseCode, section, known?.Files);
            SectionProblemsRecord? asWritten = WebsiteCheckRules.Joined(files.Build, files.Check, files.BuildWasAnswered);
            SectionProblemsRecord? record = null;
            if (asWritten is not null)
            {
                // The build's own, never the joined one: a check has a line of its own ("website checked").
                if (files.Build is not null) NoteOnTheTrailOnce(files.Build, folder, courseCode, section);
                record = SectionProblemsRules.WithoutPagesHiddenSince(asWritten, section, place => TextOfPage(folder, courseCode, place));
                // The rows shown already: the record shown already, so nothing is raised.
                if (known?.Record is { } shown && known.Files.AreAs(files) && shown.Rows.SequenceEqual(record.Rows))
                    (record, asWritten) = (shown, known.AsWritten);
            }
            reads.Add(new FileRead(section, record, asWritten, files));
        }
        return reads;
    }

    /// <summary>The section's two files, each read again only when it has moved since <paramref name="known"/>.</summary>
    private static Files ReadTheFiles(string buildsRoot, string folder, string courseCode, int section, Files? known)
    {
        string path = SectionProblemsRecord.PathFor(buildsRoot, courseCode, section);
        var stamp = FileStamp.Of(path);
        var build = known is not null && known.BuildStamp == stamp ? known.Build : stamp.Length < 0 ? null : SectionProblemsRecord.Read(path);
        string checkPath = WebsiteCheckRecord.PathFor(BuildOutputLocation.ForSection(buildsRoot, courseCode, section));
        var checkStamp = FileStamp.Of(checkPath);
        var check = known is not null && known.CheckStamp == checkStamp ? known.Check : checkStamp.Length < 0 ? null : WebsiteCheckRecord.Read(checkPath);
        bool answered = false;
        if (build is not null)
            lock (ProblemsAcknowledgements.Gate) answered = AcknowledgementsOf(folder).Answered(courseCode, section).Contains(build.AlertKey);
        return new Files(build, stamp, check, checkStamp, answered);
    }

    /// <summary>The text of the page at <paramref name="place"/> in the course folder, as a row names it; null when it cannot be read.</summary>
    private static string? TextOfPage(string folder, string courseCode, string place)
    {
        try
        {
            string page = Path.Combine(Workspace.CoursesDirectory(folder), courseCode, place.Replace('/', Path.DirectorySeparatorChar) + ".md");
            using var stream = SectionProblemsRecord.OpenShared(page);
            using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
            return reader.ReadToEnd();
        }
        catch (Exception) { return null; }
    }

    /// <summary>
    /// Keeps what <see cref="ReadCourse"/> read, and raises <see cref="Changed"/>
    /// once when anything moved. On the interface thread.
    /// </summary>
    /// <returns>Whether anything moved.</returns>
    public static bool Apply(string folder, string courseCode, IReadOnlyList<FileRead> reads)
    {
        bool moved = false;
        var justRead = new List<(int Section, SectionProblemsRecord AsWritten)>();
        lock (Gate)
        {
            foreach (var read in reads)
            {
                var key = SectionKey.For(folder, courseCode, read.Section);
                bool knew = Records.TryGetValue(key, out var known);
                if (knew && known!.Files.AreAs(read.Files) && ReferenceEquals(known.Record, read.Record)) continue;
                // The same record as before, or none before and none now, is no change, though it is kept.
                bool same = ReferenceEquals(knew ? known!.Record : null, read.Record);
                Records[key] = new Kept(read.Record, read.AsWritten, read.Files);
                if (!same) moved = true;
                if (read.AsWritten is not null) justRead.Add((read.Section, read.AsWritten));
            }
        }
        foreach (var (section, asWritten) in justRead) KeepSeenInStep(asWritten, folder, courseCode, section);
        if (moved) Changed?.Invoke(folder, courseCode);
        return moved;
    }

    /// <summary>Reads and keeps a course's records, on this thread. For tests and for callers already off the interface thread's hot path.</summary>
    public static bool Reload(string folder, Course course) =>
        Apply(folder, course.Code, ReadCourse(folder, course.Code, course.SectionNumbers));

    /// <summary>Reads on a worker; keeps on the caller's thread (its synchronisation context).</summary>
    public static async Task<bool> ReloadAsync(string folder, string courseCode, IReadOnlyList<int> sections)
    {
        var reads = await Task.Run(() => ReadCourse(folder, courseCode, sections));
        return Apply(folder, courseCode, reads);
    }

    /// <summary>Every course's records, read on a worker.</summary>
    public static async Task ReloadAllAsync(string folder, IReadOnlyList<Course> courses)
    {
        var snapshot = courses.Select(course => (course.Code, Sections: course.SectionNumbers.ToList())).ToList();
        var reads = await Task.Run(() => snapshot
            .Select(course => (course.Code, Reads: ReadCourse(folder, course.Code, course.Sections)))
            .ToList());
        foreach (var (code, courseReads) in reads) Apply(folder, code, courseReads);
    }

    // ---- What the window asks ---------------------------------------------

    /// <summary>A section's record, as last read; null when it has none.</summary>
    public static SectionProblemsRecord? Record(string? folder, string courseCode, int section)
    {
        lock (Gate)
            return Records.TryGetValue(SectionKey.For(folder, courseCode, section), out var kept) ? kept.Record : null;
    }

    /// <summary>The same with every row the build wrote: what an answer covers, so a page shown again brings back a row already answered.</summary>
    private static SectionProblemsRecord? RecordAsWritten(string folder, string courseCode, int section)
    {
        lock (Gate)
            return Records.TryGetValue(SectionKey.For(folder, courseCode, section), out var kept) ? kept.AsWritten : null;
    }

    /// <summary>The records of the course's OTHER sections.</summary>
    public static IReadOnlyList<SectionProblemsRecord> OtherRecords(string? folder, Course course, int section) =>
        course.SectionNumbers.Where(other => other != section)
            .Select(other => Record(folder, course.Code, other))
            .OfType<SectionProblemsRecord>()
            .ToList();

    /// <summary>Whether the section's sidebar row wears the warning (<c>sectionMarker</c>). Memory only.</summary>
    public static bool HasMarker(string? folder, string courseCode, int section) =>
        SectionProblemsRules.HasMarker(Record(folder, courseCode, section));

    /// <summary>
    /// How many new problems nobody has answered (<c>sectionProblems.band</c>,
    /// #991): what the band at the top of the section's page counts. Memory only.
    /// </summary>
    public static int UnansweredCount(string? folder, string courseCode, int section)
    {
        if (folder is null || Record(folder, courseCode, section) is not { } found) return 0;
        lock (ProblemsAcknowledgements.Gate)
        {
            var kept = AcknowledgementsOf(folder);
            return SectionProblemsRules.UnansweredIds(found, kept.Answered(courseCode, section), kept.Seen(courseCode, section)).Count;
        }
    }

    /// <summary>What the answers cover, kept in step with a record just read; written only when it changed.</summary>
    private static void KeepSeenInStep(SectionProblemsRecord record, string folder, string courseCode, int section)
    {
        lock (ProblemsAcknowledgements.Gate)
        {
            var kept = AcknowledgementsOf(folder);
            var seen = kept.Seen(courseCode, section);
            var now = SectionProblemsRules.SeenIdsAfterReading(record, kept.Answered(courseCode, section), seen);
            if (now.SetEquals(seen)) return;
            kept.RememberSeen(now, courseCode, section);
            kept.Write(folder);
        }
    }

    /// <summary>
    /// The teacher answered the band's line, with Show or Dismiss: remembered,
    /// so these problems are not new again, written on the trail as the
    /// event's second line, and said to every window showing the section.
    /// </summary>
    public static void Answer(string answer, string folder, string courseCode, int section)
    {
        if (RecordAsWritten(folder, courseCode, section) is not { } record) return;
        lock (ProblemsAcknowledgements.Gate)
        {
            var kept = AcknowledgementsOf(folder);
            kept.RememberAnswered(record.AlertKey, courseCode, section);
            // The build's own key too, so its problems are not new again when the
            // website check's have gone (websiteCheck.record, #1233).
            if (WebsiteCheckRules.BuildKeyOfJoined(record.AlertKey) is { } buildKey) kept.RememberAnswered(buildKey, courseCode, section);
            kept.RememberSeen(SectionProblemsRules.SeenIdsAfterReading(record, kept.Answered(courseCode, section), kept.Seen(courseCode, section)),
                              courseCode, section);
            kept.Write(folder);
        }
        ActivityTrail.Note(ActivityTrail.Event.ProblemsChanged, SectionProblemsRules.AnswerLine(answer), courseCode, section);
        Changed?.Invoke(folder, courseCode);
    }

    // ---- The band's other line: links to hidden pages (#991) ---------------

    /// <summary>How many hidden pages the band says are linked to, as last read. Memory only.</summary>
    public static int HiddenPagesCount(string? folder, string courseCode, int section)
    {
        lock (Gate) return HiddenPagesLinked.TryGetValue(SectionKey.For(folder, courseCode, section), out int count) ? count : 0;
    }

    /// <summary>
    /// Reads what the band says about links to hidden pages: two small files,
    /// read when one can have changed and never while a view is drawn
    /// (<c>linksChecklist.offeredWhen.whenItIsRead</c>). On the interface
    /// thread, which never waits here: an answer another program holds is read
    /// on a worker (<see cref="ReadTheHiddenPages"/>). Raises
    /// <see cref="Changed"/> when the count moved.
    /// </summary>
    public static void ReloadTheHiddenPages(string folder, Course course, int section) =>
        _ = ReadTheHiddenPages(folder, course, section);

    /// <summary>
    /// <see cref="ReloadTheHiddenPages"/>, done when the count is kept: at once,
    /// or, when the teacher's answer cannot be read at this moment, once a
    /// worker has read it (#1037). Until then the line stays as it was, so one
    /// already answered does not come back for a moment.
    /// </summary>
    internal static Task ReadTheHiddenPages(string folder, Course course, int section)
    {
        // A folder that is not there says nothing about its links: the line
        // stays as it was (#1068, ruling 225.5).
        if (!Directory.Exists(course.DirectoryPath)) return Task.CompletedTask;
        var offer = Plantoir.Core.Assist.LinksChecklistShowing.Offer(course, section);
        bool isKeptForReference = ReferenceCourse.IsKeptForReference(course);
        var (offered, _) = Plantoir.Core.Assist.LinksChecklist.ReadAnswered(course.DirectoryPath, section, waits: false, out bool couldNotBeRead);
        var key = SectionKey.For(folder, course.Code, section);
        var thisRead = new object();
        lock (Gate) HiddenPagesReads[key] = thisRead;
        if (offer is not null && couldNotBeRead) return KeepWhenTheAnswerIsRead();
        Keep(offered);
        return Task.CompletedTask;

        async Task KeepWhenTheAnswerIsRead()
        {
            string courseDirectory = course.DirectoryPath;
            Keep(await Task.Run(() => Plantoir.Core.Assist.LinksChecklist.ReadAnswered(courseDirectory, section, waits: true, out _).Offered));
        }

        void Keep(IReadOnlySet<string> answered) =>
            KeepTheHiddenPages(folder, course.Code, key, thisRead,
                               Plantoir.Core.Assist.LinksChecklistShowing.BandCount(offer, answered, isKeptForReference));
    }

    /// <summary>Keeps what a read of the hidden pages' line found, unless a newer read has begun since.</summary>
    private static void KeepTheHiddenPages(string folder, string courseCode, SectionKey key, object thisRead, int count)
    {
        bool moved;
        lock (Gate)
        {
            if (!HiddenPagesReads.TryGetValue(key, out object? newest) || !ReferenceEquals(newest, thisRead)) return;
            moved = (HiddenPagesLinked.TryGetValue(key, out int before) ? before : 0) != count;
            HiddenPagesLinked[key] = count;
        }
        if (moved) Changed?.Invoke(folder, courseCode);
    }

    /// <summary>
    /// Whether Narrator should be told <paramref name="sentence"/>: once for a
    /// line, until it goes or its words change (null says the line is not
    /// showing). Kept here and not in the view, which is made again at every
    /// selection, so a section opened again is not said again.
    /// </summary>
    public static bool IsNewToNarrator(string? sentence, string line, string? folder, string courseCode, int section)
    {
        lock (Gate)
        {
            var key = (SectionKey.For(folder, courseCode, section), line);
            Told.TryGetValue(key, out string? told);
            if (told == sentence) return false;
            if (sentence is null) Told.Remove(key); else Told[key] = sentence;
            return sentence is not null;
        }
    }

    /// <summary>
    /// One "problems changed" line per alert key whose set changed, the first
    /// time this app reads it — from a run it watched or later — and never
    /// again after a relaunch: the key is remembered in <c>noted</c>, beside
    /// the answers.
    /// </summary>
    public static void NoteOnTheTrailOnce(SectionProblemsRecord record, string folder, string courseCode, int section)
    {
        if (!record.SetChanged) return;
        lock (ProblemsAcknowledgements.Gate)
        {
            var kept = AcknowledgementsOf(folder);
            if (kept.Noted(courseCode, section).Contains(record.AlertKey)) return;
            kept.RememberNoted(record.AlertKey, courseCode, section);
            kept.Write(folder);
        }
        ActivityTrail.Note(ActivityTrail.Event.ProblemsChanged, SectionProblemsRules.TrailLine(record), courseCode, section);
    }

    // ---- The tab, and the ticks (session only) ----------------------------

    /// <summary>The tabs in a section's bar, in order; empty when there is no bar (<see cref="SectionTabBar.Shown"/>). Memory only.</summary>
    public static IReadOnlyList<Tab> TabsShown(string? folder, string courseCode, int section)
    {
        var coverage = SectionCoverage.Shared.EntryOf(folder, courseCode, section);
        return SectionTabBar.Shown(coverage.HasCurriculum, coverage.RecordHasMaps, HasMarker(folder, courseCode, section));
    }

    /// <summary>The tab a section shows: the one chosen while it is in the bar, otherwise Website.</summary>
    public static Tab TabFor(string? folder, string courseCode, int section)
    {
        Tab chosen;
        lock (Gate) chosen = Tabs.TryGetValue(SectionKey.For(folder, courseCode, section), out var tab) ? tab : Tab.Website;
        return SectionTabBar.Showing(chosen, TabsShown(folder, courseCode, section));
    }

    public static void Show(Tab tab, string? folder, string courseCode, int section)
    {
        lock (Gate) Tabs[SectionKey.For(folder, courseCode, section)] = tab;
    }

    /// <summary>Whether a row is ticked. Ticked means included, and every row starts ticked.</summary>
    public static bool IsTicked(string rowId, string? folder, string courseCode, int section)
    {
        lock (Gate)
            return !(Unticked.TryGetValue(SectionKey.For(folder, courseCode, section), out var set) && set.Contains(rowId));
    }

    public static void SetTicked(bool ticked, string rowId, string? folder, string courseCode, int section)
    {
        lock (Gate)
        {
            var key = SectionKey.For(folder, courseCode, section);
            if (!Unticked.TryGetValue(key, out var set)) Unticked[key] = set = new HashSet<string>(StringComparer.Ordinal);
            if (ticked) set.Remove(rowId); else set.Add(rowId);
        }
    }

    /// <summary>Starts from nothing — for tests.</summary>
    public static void Reset()
    {
        lock (Gate)
        {
            Records.Clear();
            Tabs.Clear();
            Unticked.Clear();
            HiddenPagesLinked.Clear();
            HiddenPagesReads.Clear();
            Told.Clear();
            lock (ProblemsAcknowledgements.Gate) Acks.Clear();
        }
    }
}
