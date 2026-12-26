using System.Globalization;
using System.Text.Json;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Assist;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>
/// Renaming a course's word for a unit — "Unit" to "Module", say — AFTER the
/// course is in use (#158, the mac's half of #100). The mac's
/// <c>UnitWordRenamer</c>, step for step; the rules are
/// <c>class-planning.json → renamingTheUnitWord</c> and the sentences
/// <c>shared-rules.json → specialNames.renameUnitWord</c>
/// (<see cref="UnitWordRenameWording"/>).
/// </summary>
/// <remarks>
/// <para><b>The order is the contract's</b> (<c>renamingTheUnitWord.order</c>):
/// read every planned page (one that cannot be read refuses everything);
/// back up the whole course; write the record under
/// <c>courses/.internal/renames/&lt;CODE&gt;.unit-word.json</c>; then, since
/// #899 Win-17, ONE Undo step: each class page MOVED (never copy-then-delete)
/// with its new title and links named at the new name, links rewritten across
/// every page of the course with a map that also carries the old names of
/// pages a stopped rename already moved, and <c>unit_word</c>, whole or
/// absent; clear the record.</para>
/// <para><b>The trap the issue names:</b> never enumerate through the class
/// page list mid-rename — it parses with the CONFIGURED word, still the old
/// one, and cannot see pages already moved. The raw files in the class
/// folders are read and parsed with each word in turn.</para>
/// <para>Everything here works from <see cref="UnitWordRenameCourseFacts"/>,
/// five facts copied out of the course, so the walks can run OFF the UI
/// thread; only the backup, the settings write and the trail line need the
/// course itself.</para>
/// </remarks>
public static class UnitWordRenamer
{
    /// <summary>
    /// Why the typed word cannot be used, or null. Only the IDENTICAL word is
    /// "unchanged": a change of capitalisation alone is a real rename. While a
    /// stopped rename is recorded, only its target is accepted.
    /// </summary>
    public static string? Problem(string oldWord, string rawNewWord, string? interruptedTarget = null)
    {
        string newWord = rawNewWord.Trim();
        if (interruptedTarget is not null)
            return newWord == interruptedTarget ? null : UnitWordRenameWording.ProblemMustFinishFirst(interruptedTarget);
        if (newWord.Length == 0) return UnitWordRenameWording.ProblemEmpty;
        if (newWord == oldWord) return UnitWordRenameWording.ProblemUnchanged;
        return ClassPageTerm.Problem(newWord);
    }

    /// <summary>Which pages would move, the link map, and what refuses the whole rename.</summary>
    public static UnitWordRenamePlan Plan(string oldWord, string rawNewWord, UnitWordRenameCourseFacts facts)
    {
        string newWord = ClassPageTerm.Cleaned(rawNewWord);
        var renames = new List<UnitWordPageRename>();
        var linkMap = new Dictionary<string, string>(StringComparer.Ordinal);
        var problems = new List<string>();
        var sections = new SortedSet<int>();

        foreach (var page in ClassFolderPages(facts))
        {
            if (UnitDay.Parse(page.Title, oldWord) is { } numbers)
            {
                string newTitle = numbers.TitleIn(newWord);
                linkMap[page.Title] = newTitle;
                // Finishing an interrupted change of capitalisation: a page
                // already spelled the new way is not moved onto itself.
                if (newTitle == page.Title) continue;
                string toPath = Path.Combine(Path.GetDirectoryName(page.Path)!, newTitle + ".md");
                if (File.Exists(toPath) && !IsTheSameFile(page.Path, toPath))
                    problems.Add(UnitWordRenameWording.ProblemPageInTheWay(facts.Code, page.Section, newTitle));
                renames.Add(new UnitWordPageRename(page.Section, page.Title, newTitle, page.Path, toPath));
                sections.Add(page.Section);
            }
            else if (UnitDay.Parse(page.Title, newWord) is { } moved)
            {
                // Already moved by a rename that stopped: not planned again,
                // but a link to its OLD name still has to follow it.
                linkMap[moved.TitleIn(oldWord)] = page.Title;
            }
        }

        if (problems.Count > 0)
        {
            renames.Clear();
            sections.Clear();
        }
        return new UnitWordRenamePlan(facts.Code, oldWord, newWord, renames, linkMap,
            CountLinks(linkMap, facts), sections.ToList(), problems);
    }

    /// <summary>What the sheet shows before a word is typed: pages, sections, links in the CURRENT word.</summary>
    public static UnitWordSurvey Survey(UnitWordRenameCourseFacts facts)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        var sections = new SortedSet<int>();
        int pages = 0;
        foreach (var page in ClassFolderPages(facts))
        {
            if (UnitDay.Parse(page.Title, facts.CurrentWord) is null) continue;
            pages++;
            names[page.Title] = page.Title;
            sections.Add(page.Section);
        }
        return new UnitWordSurvey(pages, sections.ToList(), CountLinks(names, facts));
    }

    /// <summary>Every planned page, read into memory BEFORE anything moves; one that cannot be read refuses everything.</summary>
    public static List<string> ReadEveryPage(UnitWordRenamePlan plan)
    {
        var texts = new List<string>();
        foreach (var rename in plan.Renames)
        {
            string? text;
            try { text = PageToRewrite.TextAt(rename.FromPath); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { text = null; }
            if (text is null)
                throw new UnitWordRenameProblem(
                    UnitWordRenameWording.ProblemPageUnreadable(plan.CourseCode, rename.Section, rename.From), 0, 0, false);
            texts.Add(text);
        }
        return texts;
    }

    /// <summary><c>undo-action-steps.json</c> → <c>renameUnitWord</c>'s action key.</summary>
    internal const string RenameUnitWordActionKey = "renameUnitWord";

    /// <summary>A test's seam: once every page is read and the step planned, before it is made.</summary>
    internal static Action? AfterThePlanIsRead;

    /// <summary>The whole rename on a course, on this process's Undo list.</summary>
    public static UnitWordRenameOutcome Rename(UnitWordRenamePlan plan, Course course, string coursesDirectory) =>
        Rename(plan, course, coursesDirectory, null, null);

    /// <summary>
    /// The rename refused because its record could not be read or written, or
    /// nothing could be written beside a page (ruling 211.25E): the teacher
    /// reads what to do, and the report goes in the activity record.
    /// </summary>
    private static UnitWordRenameProblem RecordNotWritten(string courseCode, string report)
    {
        ActivityTrail.Note(ActivityTrail.Event.ActionMetAnError, courseCode + " · the word for a unit was not renamed: " + report);
        return new UnitWordRenameProblem(UnitWordRenameWording.ProblemRecordNotWritten, 0, 0, false);
    }

    /// <summary>The rename refused because the disk is full (ruling 224.3), wherever it filled: a message of its own, carried as data.</summary>
    private static UnitWordRenameProblem DiskIsFull() => WithItsOwnMessage(UnitWordRenameWording.DiskIsFull);

    /// <summary>The same, with the report in the activity record. A backup has written its own line there already.</summary>
    private static UnitWordRenameProblem DiskIsFull(string courseCode, string report)
    {
        ActivityTrail.Note(ActivityTrail.Event.ActionMetAnError, courseCode + " · the word for a unit was not renamed: " + report);
        return DiskIsFull();
    }

    /// <summary>What a write that failed is said as: the full disk's own message, else <see cref="RecordNotWritten"/>.</summary>
    internal static UnitWordRenameProblem CouldNotWrite(string courseCode, Exception error) =>
        ReferenceImport.TheDiskIsFull(error) ? DiskIsFull(courseCode, error.Message) : RecordNotWritten(courseCode, error.Message);

    private static UnitWordRenameProblem WithItsOwnMessage(FactsQuestion message) =>
        new(message.Title + " " + message.Message, 0, 0, false) { OwnMessage = message };

    /// <summary>
    /// The rename refused because another program holds a page (ruling
    /// 224.G5): the page and the one program using it, or null when what is
    /// held is no page a teacher sees. Every page goes by the name File
    /// Explorer shows, so a section's front page is "index" here (ruling
    /// 225.12) and "Front page" in every other message (ruling 221.6).
    /// </summary>
    /// <param name="fullPath">The held file; a page this rename moves is named as it is still called, never by the new name.</param>
    internal static UnitWordRenameProblem? PageInUse(UnitWordRenamePlan plan, string workingFolder, string fullPath, IProgramUsingAFile programs)
    {
        string held = Path.GetFullPath(fullPath);
        foreach (UnitWordPageRename rename in plan.Renames)
        {
            if (string.Equals(Path.GetFullPath(rename.ToPath), held, StringComparison.OrdinalIgnoreCase)) held = Path.GetFullPath(rename.FromPath);
        }
        if (SaveThatStopped.PageName(Path.GetRelativePath(workingFolder, held)) is null) return null;
        return WithItsOwnMessage(UnitWordRenameWording.PageInUse(Path.GetFileNameWithoutExtension(held), programs.WhoHolds(held).Name));
    }

    /// <summary>
    /// The file of a refused step that another program holds, whole; null when
    /// the step was refused for something else. Without Windows' own "in use"
    /// it is a hold only when a holder is found, never for a drive that is gone.
    /// </summary>
    private static string? HeldFile(UndoRefusal refusal, string workingFolder, IProgramUsingAFile programs)
    {
        if (refusal.Path is not { } path || UndoActionStep.NamesAnExternal(refusal)
            || refusal.Kind is not (UndoRefusalKind.FileIsInUse or UndoRefusalKind.CannotTellNow)) return null;
        string full = SavePatience.FullPath(workingFolder, path);
        if (refusal.SharingViolation) return full;
        return HeldFiles.IsHeld(full) || programs.WhoHolds(full).AnotherHolderFound ? full : null;
    }

    /// <summary>
    /// Makes the whole step, again for a moment while another program holds
    /// one of its files, for as long as the backup asks
    /// (<see cref="HeldFiles.Pauses"/>). A refused step has put everything
    /// back, so each try begins from the teacher's own pages.
    /// </summary>
    private static void MakeAskingAgain(UndoActionStep step)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                step.Make();
                return;
            }
            catch (UndoStepRefusedException refused) when (refused is not UndoStepAnotherChangeException
                                                           && refused.Refusal.Kind is UndoRefusalKind.FileIsInUse or UndoRefusalKind.CannotTellNow)
            {
                if (!HeldFiles.WaitBeforeTryingAgain(attempt)) throw;
            }
        }
    }

    /// <summary>The whole rename on a course: read, back up, write the record, ONE step, clear the record.</summary>
    /// <remarks>
    /// <para>#899 Win-17 (the mac's U4d-3): nothing is written until ONE step
    /// is made (<c>renameUnitWord</c>, made by the sheet, holds the course):
    /// each class page a file <c>move</c>, first in the step's ops, its new
    /// text (title set, its own links rewritten) named at the NEW name; each
    /// other page whose links change a change planned from the bytes read;
    /// <c>unit_word</c> an <c>editJSON</c> member. Whole or absent.</para>
    /// <para>The record is written before the step (a failure is
    /// <c>problemRecordNotWritten</c>, nothing tried), removed after it is
    /// made, put back byte for byte after a refusal (removed when there was
    /// none), and kept after a step left part way. Records <c>word for a unit
    /// renamed</c> (rule 5) after a whole rename and after a step left part
    /// way; a refusal records nothing, as a refusal before anything was
    /// touched never did.</para>
    /// </remarks>
    /// <param name="undo">The list, mode and trail: this process's by default, a test's own in a test.</param>
    /// <param name="door">A test's door over <paramref name="undo"/>; the list's own by default.</param>
    /// <param name="programs">Who holds a file; Windows' own answer when null.</param>
    internal static UnitWordRenameOutcome Rename(UnitWordRenamePlan plan, Course course, string coursesDirectory,
                                                 UndoForThisProcess? undo, UndoDoor? door, IProgramUsingAFile? programs = null)
    {
        programs ??= ProgramUsingAFileByRestartManager.ForTheApp;
        // The rename holds its course for every Undo of it while it runs (#949 E2, the mac's M2).
        string? workingFolder = HowITeachSettingsRow.WorkingFolderOf(course.DirectoryPath);
        using IDisposable? renaming = workingFolder is null ? null : CourseActivity.BeginUnitWordRename(workingFolder, course.Code);
        // A change outside Undo of the course (#1070), asked with the rename's own hold up: before a page is read or a backup made.
        if (workingFolder is not null && CourseActivity.CourseIsChangingOutsideUndo(workingFolder, course.Code))
            throw new UnitWordRenameProblem(RefusedForAnotherChange.Said(RefusedForAnotherChange.UnitWord(course.Code, listIsBusy: false)), 0, 0, false);
        string pathsAreFrom = workingFolder ?? coursesDirectory;
        List<byte[]> read = ReadEveryPageAsBytes(plan, pathsAreFrom, programs);
        if (plan.Problems.Count > 0) throw new UnitWordRenameProblem(plan.Problems[0], 0, 0, false);
        string backup;
        try { backup = CourseArchiver.BackUpCourse(course, coursesDirectory, new BackupOccasion.BeforeAnAction()); }
        catch (Exception error) when (ReferenceImport.TheDiskIsFull(error)) { throw DiskIsFull(); }
        catch (Exception error)
        {
            if (BackupStopped.FileThatWasHeld(error) is { } held && PageInUse(plan, pathsAreFrom, held, programs) is { } inUse) throw inUse;
            // Anything else is the backup's own message (ruling 225.2), a held
            // file that is no page too. The backup has written its line in the
            // activity record already.
            throw WithItsOwnMessage(BackupStopped.For(course, BackupStopped.NotDone.NothingRenamed, error, programs).AsQuestion);
        }
        UnitWordRenameCourseFacts facts = Facts(course);

        byte[]? earlierRecord;
        try { earlierRecord = ReadRecordBytes(facts.DirectoryPath); }
        catch (FileRefusedException error)
        {
            throw RecordNotWritten(course.Code, HeldFiles.SystemWords(error));
        }
        try { RecordRenameStarting(plan.From, plan.To, facts.DirectoryPath); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The failed write may have cut an earlier record short.
            PutTheRecordBack(facts.DirectoryPath, earlierRecord);
            throw CouldNotWrite(course.Code, error);
        }

        var step = new UndoActionStep(new UndoStepMaker("sheet", RenameUnitWordActionKey),
            HowITeachSettingsRow.WorkingFolderOf(course.DirectoryPath), course.Code,
            section: null, holds: "course", undo: undo, door: door);
        // A copy changed, never the values read: the planner compares the two.
        Func<JObject, JObject> change = values =>
        {
            var changed = (JObject)values.DeepClone();
            changed["unit_word"] = plan.To;
            return changed;
        };
        int linksRewritten;
        CourseConfiguration.PlannedRecord plannedSettings;
        try
        {
            linksRewritten = PlanPages(plan, read, facts, step);
            // Only unit_word is planned, the way a folder rename plans only
            // the keys it carries: a teacher's other unsaved edits in Course
            // Settings stay unsaved rather than being saved behind their back.
            plannedSettings = course.Configuration.PlanRecordOnDisk(change, course.ConfigFilePath, step);
            AfterThePlanIsRead?.Invoke();
            MakeAskingAgain(step);
        }
        catch (UndoStepLeftPartWayException partWay)
        {
            // The record is kept: it is how a rename left part way is finished.
            var problem = new UnitWordRenameProblem(partWay.Message, 0, 0, true);
            ActivityTrail.Note(ActivityTrail.Event.WordForAUnitRenamed,
                ActivityTrail.Place(course.Code, 0) + StoppedTrailLine(course.Code, plan.From, plan.To, Path.GetFileName(backup), problem.Message));
            throw problem;
        }
        catch (UndoStepStoppedByATestException)
        {
            // A test's stop is a process that died there, possibly after the
            // swap: its record stays, as the mac's stepWasNotMade keeps it for
            // stoppedByATest (Rename folder's record does the same).
            throw;
        }
        catch (Exception error)
        {
            PutTheRecordBack(facts.DirectoryPath, earlierRecord);
            // A refused step is said in the door's own sentence, in the
            // sheet's place for a problem, and nothing was written.
            if (error is UndoStepAnotherChangeException another)
                throw new UnitWordRenameProblem(RefusedForAnotherChange.Said(
                    RefusedForAnotherChange.UnitWord(course.Code, another.ListIsBusy)), 0, 0, false);
            if (ReferenceImport.TheDiskIsFull(error)) throw DiskIsFull(course.Code, error.Message);
            if (error is UndoStepRefusedException refused)
            {
                string? held = HeldFile(refused.Refusal, pathsAreFrom, programs);
                if (held is not null && PageInUse(plan, pathsAreFrom, held, programs) is { } inUse) throw inUse;
                // Undo calls any refused move a file in use. With no program
                // holding it, the place could not be written to: a folder that
                // takes no new file, or a drive that is gone.
                if (held is null && refused.Refusal.Kind == UndoRefusalKind.FileIsInUse)
                    throw RecordNotWritten(course.Code, error.Message);
            }
            // A page that is read-only keeps its own sentence, which names the cause.
            if (error is UndoStepRefusedException { Refusal.Kind: UndoRefusalKind.CouldNotWrite }
                && error.Message != UndoActionStep.NoPermissionToChangeAFile)
                throw RecordNotWritten(course.Code, error.Message);
            if (error is UndoStepRefusedException or UndoStepNotMadeException)
                throw new UnitWordRenameProblem(error.Message, 0, 0, false);
            throw;
        }
        course.Configuration.FinishRecord(plannedSettings, change, course.ConfigFilePath);
        ClearRenameRecord(course.DirectoryPath);

        var outcome = new UnitWordRenameOutcome(plan.Renames.Count, linksRewritten, 0, plan.SectionsTouched, backup);
        ActivityTrail.Note(ActivityTrail.Event.WordForAUnitRenamed, TrailLine(plan, outcome));
        return outcome;
    }

    /// <summary>Every planned page's bytes, read BEFORE anything is planned; one that cannot be read refuses everything, and one another program holds is asked again for a moment first.</summary>
    private static List<byte[]> ReadEveryPageAsBytes(UnitWordRenamePlan plan, string workingFolder, IProgramUsingAFile programs)
    {
        var read = new List<byte[]>();
        foreach (var rename in plan.Renames)
        {
            HeldFiles.FileBytes page = HeldFiles.ReadBytes(rename.FromPath);
            // One that is not UTF-8 is one that cannot be read, as on the mac (#1187).
            if (page.Outcome == HeldFiles.ReadOutcome.Read && PageToRewrite.TextOf(page.Data!) is not null)
            {
                read.Add(page.Data!);
                continue;
            }
            // No words of the system's: another program holds it.
            bool isHeld = page.Outcome == HeldFiles.ReadOutcome.CouldNotReadNow && page.SystemWords is null;
            if (isHeld && PageInUse(plan, workingFolder, rename.FromPath, programs) is { } inUse) throw inUse;
            throw new UnitWordRenameProblem(
                UnitWordRenameWording.ProblemPageUnreadable(plan.CourseCode, rename.Section, rename.From), 0, 0, false);
        }
        return read;
    }

    /// <summary>
    /// Plans every page into the step and returns the links it rewrites:
    /// each class page moved, then its new text at the new name (planned from
    /// the bytes read); then every other Markdown page of the course whose
    /// links change, planned from the bytes read now (one that cannot be read
    /// is left out, as today's walk left it out).
    /// </summary>
    private static int PlanPages(UnitWordRenamePlan plan, IReadOnlyList<byte[]> read, UnitWordRenameCourseFacts facts, UndoActionStep step)
    {
        int links = 0;
        var asTheyCame = new PagesAsTheyCameInAStep(facts.DirectoryPath);
        void Write(string path, string updated, byte[] was)
        {
            byte[] bytes = SectionAdder.BytesOf(updated);
            step.WriteBytes(path, bytes, plannedFrom: was);
            asTheyCame.Changed(was, bytes);
        }
        var moving = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int index = 0; index < plan.Renames.Count; index++)
        {
            var rename = plan.Renames[index];
            moving.Add(Path.GetFullPath(rename.FromPath));
            string text = PageToRewrite.TextOf(read[index])!; // ReadEveryPageAsBytes refused any other
            string updated = PageFrontmatter.SetTitle(text, rename.To);
            if (plan.LinkMap.Count > 0)
            {
                int here = WikiLinks.CountLinksTo(plan.LinkMap.Keys, updated);
                string relinked = WikiLinks.Rewriting(updated, plan.LinkMap);
                if (relinked != updated) links += here;
                updated = relinked;
            }
            step.MoveAFile(rename.FromPath, rename.ToPath);
            if (updated != text) Write(rename.ToPath, updated, read[index]);
        }
        if (plan.LinkMap.Count == 0) return links;
        foreach (string pagePath in PagePaths.MarkdownPages(facts.DirectoryPath))
        {
            if (moving.Contains(Path.GetFullPath(pagePath))) continue;
            byte[] bytes;
            try { bytes = File.ReadAllBytes(pagePath); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { continue; }
            if (PageToRewrite.TextOf(bytes) is not { } text) continue;
            int here = WikiLinks.CountLinksTo(plan.LinkMap.Keys, text);
            if (here == 0) continue;
            string updated = WikiLinks.Rewriting(text, plan.LinkMap);
            if (updated == text) continue;
            Write(pagePath, updated, bytes);
            links += here;
        }
        asTheyCame.PlanInto(step);
        return links;
    }

    /// <summary>The record's bytes as they are now, or null when there is none. One that is there and cannot be read refuses the rename, which would write over it (#1037).</summary>
    private static byte[]? ReadRecordBytes(string courseDirectory)
    {
        string path = RenameMarkerPath(courseDirectory);
        HeldFiles.FileBytes read = HeldFiles.ReadBytes(path);
        if (read.Outcome == HeldFiles.ReadOutcome.CouldNotReadNow) throw HeldFiles.Refusal(path, read);
        return read.Data;
    }

    /// <summary>After a refused step: the earlier record back byte for byte, or none when there was none. Quiet, as <see cref="ClearRenameRecord"/> always was.</summary>
    private static void PutTheRecordBack(string courseDirectory, byte[]? earlier)
    {
        if (earlier is null)
        {
            ClearRenameRecord(courseDirectory);
            return;
        }
        try { File.WriteAllBytes(RenameMarkerPath(courseDirectory), earlier); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    public static UnitWordRenameCourseFacts Facts(Course course) => new(
        course.Code, course.DirectoryPath, course.Configuration.SectionNumbers.ToList(),
        ClassFolderRule.Names(course.Configuration.ClassFolder, course.Configuration.PerSectionFolders).ToList(),
        course.Configuration.UnitWord);

    // ---- The record of a rename under way --------------------------------

    public static string RenameMarkerPath(string courseDirectory)
    {
        string trimmed = courseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string courses = Path.GetDirectoryName(trimmed) ?? trimmed;
        return Path.Combine(courses, ".internal", "renames", Path.GetFileName(trimmed) + ".unit-word.json");
    }

    public static void RecordRenameStarting(string oldWord, string newWord, string courseDirectory)
    {
        string marker = RenameMarkerPath(courseDirectory);
        Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
        File.WriteAllText(marker, JsonSerializer.Serialize(new Dictionary<string, string> { ["from"] = oldWord, ["to"] = newWord },
            new JsonSerializerOptions { WriteIndented = true }));
    }

    public static void ClearRenameRecord(string courseDirectory)
    {
        try { File.Delete(RenameMarkerPath(courseDirectory)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>
    /// The word a stopped rename was heading for, or null. Believed only when
    /// BOTH the configuration and the disk agree: its <c>from</c> is still the
    /// course's word, and some class page is SPELLED the <c>to</c> way
    /// (parsing under it AND beginning with it, case-sensitively — the parser
    /// ignores case, and "Units 1, Day 1" begins with "Unit"). Otherwise it is
    /// stale and cleared rather than believed.
    /// </summary>
    /// <param name="clearingAStaleRecord">
    /// False for Add Class…'s dialog and the menu's server (#927, the mac's
    /// <c>interruptedRenameTarget(clearingAStaleRecord: false)</c>): a stale
    /// record is still read as stale, but LEFT where it is, because a rename
    /// running in another window has, for one write, a record and no moved
    /// page, and only the rename that owns a record may clear it.
    /// </param>
    public static string? InterruptedRenameTarget(UnitWordRenameCourseFacts facts, bool clearingAStaleRecord = true)
    {
        string marker = RenameMarkerPath(facts.DirectoryPath);
        Dictionary<string, string>? note;
        try { note = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(marker)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { return null; }
        if (note is null || !note.TryGetValue("from", out var from) || !note.TryGetValue("to", out var to)) return null;
        if (from != facts.CurrentWord || to.Length == 0 || to == from)
        {
            if (clearingAStaleRecord) ClearRenameRecord(facts.DirectoryPath);
            return null;
        }
        bool somethingMoved = ClassFolderPages(facts)
            .Any(page => UnitDay.Parse(page.Title, to) is not null && page.Title.StartsWith(to, StringComparison.Ordinal));
        if (!somethingMoved)
        {
            if (clearingAStaleRecord) ClearRenameRecord(facts.DirectoryPath);
            return null;
        }
        return to;
    }

    /// <summary>The trail line for <c>word for a unit renamed</c>: counts and the backup's name, never a page's content.</summary>
    public static string TrailLine(UnitWordRenamePlan plan, UnitWordRenameOutcome outcome) =>
        ActivityTrail.Place(plan.CourseCode, 0) + $"renamed the word for a unit from “{plan.From}” to “{plan.To}”: {outcome.PagesRenamed} class " +
        $"{(outcome.PagesRenamed == 1 ? "page" : "pages")} renamed, {outcome.LinksRewritten} " +
        $"{(outcome.LinksRewritten == 1 ? "link" : "links")} updated" +
        (outcome.PagesNotWritten > 0 ? $", {outcome.PagesNotWritten} {(outcome.PagesNotWritten == 1 ? "page" : "pages")} not written" : "") +
        $"; backup {Path.GetFileName(outcome.BackupPath)}";

    /// <summary>
    /// The trail line for a rename whose step the door left part way
    /// (<see cref="UnitWordRenameProblem.ChangedTheCourse"/>), the mac's
    /// <c>stoppedLine</c>: no count of class pages, since the door cannot say
    /// how far it got (ruled 2026-12-12, round 8, U4d-Q).
    /// </summary>
    public static string StoppedTrailLine(string courseCode, string oldWord, string newWord, string backupName, string sentence) =>
        "started renaming the word for a unit in " + courseCode + " from " + oldWord
        + " to " + newWord + " and may have stopped part way (backup " + backupName + ") — " + sentence;

    // ---- Walking the class folders --------------------------------------

    private sealed record ClassFolderPage(int Section, string Title, string Path);

    /// <summary>The RAW files in every section's class folders — never the class-page list, which parses with the configured word.</summary>
    private static IEnumerable<ClassFolderPage> ClassFolderPages(UnitWordRenameCourseFacts facts)
    {
        foreach (int section in facts.SectionNumbers)
            foreach (string folderName in facts.ClassFolderNames)
            {
                string folder = System.IO.Path.Combine(facts.DirectoryPath, "section" + section.ToString(CultureInfo.InvariantCulture), folderName);
                if (!Directory.Exists(folder)) continue;
                IEnumerable<string> files;
                try { files = Directory.EnumerateFiles(folder, "*.md", SearchOption.AllDirectories).ToList(); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { continue; }
                foreach (string file in files.OrderBy(f => f, StringComparer.Ordinal))
                {
                    if (System.IO.Path.GetFileName(file).Equals("index.md", StringComparison.OrdinalIgnoreCase)) continue;
                    yield return new ClassFolderPage(section, System.IO.Path.GetFileNameWithoutExtension(file), file);
                }
            }
    }

    private static int CountLinks(IReadOnlyDictionary<string, string> linkMap, UnitWordRenameCourseFacts facts)
    {
        if (linkMap.Count == 0 || !Directory.Exists(facts.DirectoryPath)) return 0;
        int total = 0;
        foreach (string page in PagePaths.MarkdownPages(facts.DirectoryPath))
        {
            try { if (PageToRewrite.TextAt(page) is { } text) total += WikiLinks.CountLinksTo(linkMap.Keys, text); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        return total;
    }

    /// <summary>
    /// Whether two paths are the same FILE — a change of capitalisation on a
    /// case-insensitive volume — asked of the file system, never of the
    /// spelling, so a case-sensitive folder still sees a genuine clash.
    /// </summary>
    private static bool IsTheSameFile(string first, string second)
    {
        try
        {
            var a = new FileInfo(first);
            var b = new FileInfo(second);
            if (!a.Exists || !b.Exists) return false;
            // The directory listing of the destination's folder names the file
            // by its real spelling; if that spelling is the SOURCE's, the two
            // paths are one file.
            string? real = Directory.EnumerateFiles(b.DirectoryName!, b.Name).FirstOrDefault();
            return real is not null && string.Equals(System.IO.Path.GetFileName(real), a.Name, StringComparison.Ordinal);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }
}

/// <summary>Five facts copied out of a course, so the walks can run off the UI thread.</summary>
public sealed record UnitWordRenameCourseFacts(
    string Code, string DirectoryPath, IReadOnlyList<int> SectionNumbers, IReadOnlyList<string> ClassFolderNames, string CurrentWord);

public sealed record UnitWordSurvey(int Pages, IReadOnlyList<int> Sections, int Links);

public sealed record UnitWordPageRename(int Section, string From, string To, string FromPath, string ToPath);

public sealed record UnitWordRenamePlan(
    string CourseCode, string From, string To, IReadOnlyList<UnitWordPageRename> Renames,
    IReadOnlyDictionary<string, string> LinkMap, int LinksToRewrite, IReadOnlyList<int> SectionsTouched,
    IReadOnlyList<string> Problems)
{
    public bool CanProceed => Problems.Count == 0;
}

public sealed record UnitWordRenameOutcome(
    int PagesRenamed, int LinksRewritten, int PagesNotWritten, IReadOnlyList<int> SectionsTouched, string BackupPath);

/// <summary>A rename that did not finish, with how far it got — the sentence is the teacher's.</summary>
public sealed class UnitWordRenameProblem(string sentence, int pagesRenamed, int linksRewritten, bool changedTheCourse)
    : Exception(sentence)
{
    public int PagesRenamed { get; } = pagesRenamed;
    public int LinksRewritten { get; } = linksRewritten;
    public bool ChangedTheCourse { get; } = changedTheCourse;

    /// <summary>The message this problem has of its own (rulings 224.3, 224.G5 and 225.2: a full disk, a page in use, a backup that could not be made); null for one the Rename dialog says in a line.</summary>
    public FactsQuestion? OwnMessage { get; init; }
}
