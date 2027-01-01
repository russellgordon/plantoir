using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>Where a folder lives, for the purposes of a rename.</summary>
public enum FolderScope
{
    /// <summary>One copy, at the course root.</summary>
    Shared,
    /// <summary>One copy per section, under each <c>section&lt;N&gt;</c>.</summary>
    PerSection,
}

/// <summary>What a rename did, or why it could not be finished.</summary>
public sealed record RenameOutcome(
    bool Succeeded,
    string Message,
    int FoldersMoved,
    int PagesRelinked,
    bool NothingWasThere);

/// <summary>
/// Renaming one of a course's folders from inside Plantoir — on disk, in every
/// section that has one, in the links that name it, and in every configuration
/// key that mentioned it.
///
/// <para><b>Why this exists at all.</b> The list editors in Course Settings
/// changed <c>course_config.json</c> and never touched disk, so Add wrote an
/// entry pointing at no folder and Remove left a folder full of the teacher's
/// work unreferenced. A rename was possible only in Obsidian, after which
/// preflight discovered the new name and APPENDED it, leaving the
/// configuration naming both. Renaming from inside Plantoir is the one moment
/// the change can be WITNESSED, which is what makes the rest of it
/// possible.</para>
///
/// <para><b>Three decisions, none obvious from the code.</b></para>
/// <list type="number">
/// <item><description><b>It commits to disk immediately, not at Save.</b>
/// Settings holds its edits in memory and reverts them on Cancel — but a
/// rename moves folders on disk, which Cancel does not take back, so it is
/// made at once as its own step on the list, and Undo takes it back. The
/// configuration's members are moved in a FRESH read of the file, so the
/// teacher's other unsaved edits stay unsaved.</description></item>
/// <item><description><b>Nothing is planned until every destination has been
/// checked, and the rename is ONE step, all or none.</b> A per-section rename
/// is several moves, and one that got half way through four sections would
/// leave a course nobody could reason about. Every move, relinked page and
/// setting goes through the door together: a folder held open by OneDrive or
/// Obsidian refuses the swap's <c>MoveFileEx</c>, whatever had moved is put
/// back, and the course is left as it was.</description></item>
/// <item><description><b>The class folder need NOT keep the word "class" in
/// its new name.</b> A refusal to that effect shipped on the mac for a few
/// hours and was reversed the same day: it was Plantoir's vocabulary imposed
/// on a teacher's, and somebody whose units are Threads and whose classes are
/// Days calls the folder "All Days". The lookup was what was at fault, and
/// <c>class_folder</c> — which this rename MATERIALISES — is the
/// fix.</description></item>
/// </list>
///
/// <para><b>Renaming a folder is far safer than renaming a page.</b> Obsidian resolves <c>[[Quiz 1]]</c> by
/// searching the vault, so a bare link survives the folder moving; only
/// QUALIFIED links break, and <see cref="FolderPathRewriter"/> handles
/// those.</para>
/// </summary>
public static class SpecialFolderRenamer
{
#if DEBUG
    /// <summary>
    /// A UI test's (#899 W8b-19a4a): when set, every <c>Rename</c> holds after
    /// its claim is taken and before its plan reads anything, until this
    /// release file exists. Set only by the app's own test argument, read in
    /// <c>App.xaml.cs</c>'s Debug block, which exists only in a Debug build:
    /// compiled out of a Release build, so no teacher reaches it.
    /// </summary>
    public static string? HoldsItsPlanForTestsUntil { get; set; }

    /// <summary>Raised as a held plan begins to wait (a test's probe); a Debug build only.</summary>
    public static event Action? PlanIsHeldForTests;

    /// <summary>The hold itself: waits on the release file's creation, never a sleep or a poll.</summary>
    private static void HoldThePlanForTests()
    {
        string? release = HoldsItsPlanForTestsUntil;
        if (release is null) return;
        using var released = new System.Threading.ManualResetEventSlim(false);
        using var watcher = new FileSystemWatcher(Path.GetDirectoryName(Path.GetFullPath(release))!, Path.GetFileName(release));
        watcher.Created += (_, _) => released.Set();
        watcher.Renamed += (_, _) => released.Set();
        // Watching first, then looking once: a file made in between is seen by one or the other.
        watcher.EnableRaisingEvents = true;
        PlanIsHeldForTests?.Invoke();
        if (!File.Exists(release)) released.Wait();
    }

    /// <summary>
    /// A UI test's (#899 W8b-20b2): when set, every <c>Rename</c> holds once
    /// its swap has begun (<c>swapBegins</c> answered true) and before the
    /// door's swap, until this release file exists. Set only by the app's own
    /// test argument, in <c>App.xaml.cs</c>'s Debug block; a Debug build only.
    /// </summary>
    public static string? HoldsItsSwapForTestsUntil { get; set; }

    /// <summary>Raised as a held swap begins to wait (a test's probe); a Debug build only.</summary>
    public static event Action? SwapIsHeldForTests;

    /// <summary>The swap's hold: waits on the release file's creation, never a sleep or a poll.</summary>
    private static void HoldTheSwapForTests()
    {
        string? release = HoldsItsSwapForTestsUntil;
        if (release is null) return;
        using var released = new System.Threading.ManualResetEventSlim(false);
        using var watcher = new FileSystemWatcher(Path.GetDirectoryName(Path.GetFullPath(release))!, Path.GetFileName(release));
        watcher.Created += (_, _) => released.Set();
        watcher.Renamed += (_, _) => released.Set();
        watcher.EnableRaisingEvents = true;
        SwapIsHeldForTests?.Invoke();
        if (!File.Exists(release)) released.Wait();
    }
#endif

    /// <summary>Names Plantoir keeps for itself.</summary>
    private const string MediaFolderName = "Media";

    /// <summary>
    /// Why this new name cannot be used, or null when it can.
    ///
    /// <para>Checked before anything is touched, and every sentence is the
    /// contract's — see <c>specialNames.renameFolder.problems</c>.</para>
    /// </summary>
    public static string? Problem(string? newName, string currentName, IEnumerable<string> namesInUse) =>
        Problem(newName, currentName, namesInUse, isFinishingAnInterruptedRename: false);

    /// <summary>
    /// The refusals, asked before anything on disk is touched. With
    /// <paramref name="isFinishingAnInterruptedRename"/> the one refusal that
    /// would otherwise stop a rename from being FINISHED — "this course
    /// already has a folder called that" — is waived, because the starting
    /// state of an interrupted rename holds both names by definition: the
    /// folder moved, the configuration still names the old one, and a build
    /// since has discovered the new one and appended it. That is not two
    /// folders competing for a name; it is one rename half done. The flag is
    /// true only for the exact target the record names — see
    /// <see cref="InterruptedRenameTarget"/> — so typing anything else gets
    /// the ordinary refusal back.
    /// </summary>
    public static string? Problem(string? newName, string currentName, IEnumerable<string> namesInUse,
                                  bool isFinishingAnInterruptedRename)
    {
        string wanted = (newName ?? string.Empty).Trim();
        if (wanted.Length == 0) return SpecialNames.RenameProblemEmpty;
        // Exact equality only, as on the mac: "tasks" to "Tasks" is a rename a
        // teacher may reasonably want, and the filesystem lets it through.
        if (wanted.Equals(currentName, StringComparison.Ordinal)) return SpecialNames.RenameProblemUnchanged;
        if (wanted.Contains('/') || wanted.Contains('\\') || wanted.Contains(':'))
            return SpecialNames.RenameProblemHasSeparator;
        if (wanted.StartsWith('.')) return SpecialNames.RenameProblemIsHidden;
        if (wanted.Equals(MediaFolderName, StringComparison.OrdinalIgnoreCase))
            return SpecialNames.RenameProblemIsMedia;
        if (LooksLikeASectionFolder(wanted))
            return SpecialNames.RenameProblemLooksLikeASection.Replace("{name}", wanted);
        if (WindowsWontAllow(wanted))
            return SpecialNames.RenameProblemWindowsWontAllowIt.Replace("{name}", wanted);
        foreach (string used in namesInUse)
            if (!used.Equals(currentName, StringComparison.OrdinalIgnoreCase)
                && used.Equals(wanted, StringComparison.OrdinalIgnoreCase)
                && !isFinishingAnInterruptedRename)
                return SpecialNames.RenameProblemAlreadyUsed.Replace("{name}", wanted);
        return null;
    }

    public sealed class RenameException(string message) : Exception(message);

    // ---- Where a folder by a name would be ---------------------------------

    /// <summary>Every place a folder of this name lives for this scope, whether or not it exists.</summary>
    public static IReadOnlyList<(string Path, int? Section)> FolderLocations(
        string name, FolderScope scope, string courseDirectory, IReadOnlyList<int> sectionNumbers)
    {
        if (scope == FolderScope.Shared) return new[] { (Path.Combine(courseDirectory, name), (int?)null) };
        return sectionNumbers.Select(n => (Path.Combine(courseDirectory, $"section{n}", name), (int?)n)).ToList();
    }

    // ---- The record of a rename that has started ----------------------------

    /// <summary>
    /// <c>&lt;courses&gt;/.internal/renames/&lt;CODE&gt;.json</c> — the
    /// <c>.internal</c> convention both apps share, and deliberately NOT a
    /// <c>course_config.json</c> key, because the failure being handled is
    /// that the configuration write did not happen.
    /// </summary>
    public static string RenameRecordPath(string courseDirectory)
    {
        string trimmed = courseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string courses = Path.GetDirectoryName(trimmed) ?? trimmed;
        return Path.Combine(courses, ".internal", "renames", Path.GetFileName(trimmed) + ".json");
    }

    /// <summary>
    /// Written BEFORE anything moves. A rename interrupted between the move
    /// and the configuration write leaves folders under the new name and a
    /// configuration naming the old one; the next build discovers the moved
    /// folder and appends it, so the list holds BOTH names and retrying is
    /// refused as a clash. The disk alone cannot be the evidence — that same
    /// state is also a phantom entry whose folder was never made being renamed
    /// onto a genuine second folder, and bypassing there would hand the real
    /// folder the phantom's attributes, <c>hidden</c> among them. So the
    /// record carries the TARGET, and the clash check is relaxed only when the
    /// record and the disk agree.
    /// </summary>
    /// <remarks>
    /// Only <see cref="RenameRecordClaim"/> calls it in the app (#899 W8b-17).
    /// Its shape is <c>file-formats.json</c> → <c>folderRenameRecord</c>
    /// (W8b-18a; the mac's <c>recordRenameStarting</c>): <paramref name="moved"/>
    /// is every place, inside the course, with forward slashes and spelled
    /// with the new name, that this rename moves or an earlier run of it
    /// moved; <paramref name="mayHaveMoved"/> is the places an earlier run
    /// whose record did not say may have moved. Each is an array of strings,
    /// left out when empty, as the mac leaves it out.
    /// </remarks>
    internal static void RecordRenameStarting(string oldName, string newName, FolderScope scope, string courseDirectory,
                                              IReadOnlyList<string>? moved = null, IReadOnlyList<string>? mayHaveMoved = null)
    {
        try
        {
            var note = new JObject { ["from"] = oldName, ["to"] = newName, ["scope"] = ScopeKey(scope) };
            if (moved is { Count: > 0 }) note["moved"] = ArrayOf(moved);
            if (mayHaveMoved is { Count: > 0 }) note["mayHaveMoved"] = ArrayOf(mayHaveMoved);
            WriteRenameRecord(courseDirectory, Encoding.UTF8.GetBytes(note.ToString(Newtonsoft.Json.Formatting.Indented) + "\n"));
        }
        catch (Exception) { /* best-effort: a missing record costs a refusal later, never a folder */ }
    }

    private static JArray ArrayOf(IReadOnlyList<string> places)
    {
        var array = new JArray();
        foreach (string place in places) array.Add(place);
        return array;
    }

    /// <summary>
    /// The record's bytes written as given: this run's own record, or an
    /// earlier run's put back byte for byte. Throws when it cannot be written,
    /// so the owner can say so on the trail.
    /// </summary>
    internal static void WriteRenameRecord(string courseDirectory, byte[] bytes)
    {
        string path = RenameRecordPath(courseDirectory);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    /// <summary>
    /// Removes the record. Throws when it is there and cannot be removed
    /// (<see cref="RenameRecordClaim"/> says so on the trail); no record is
    /// not a failure.
    /// </summary>
    internal static void RemoveRenameRecord(string courseDirectory) => File.Delete(RenameRecordPath(courseDirectory));

    /// <summary>Removes the record, quietly. Tests' own tidy; the app's endings are <see cref="RenameRecordClaim"/>'s.</summary>
    internal static void ClearRenameRecord(string courseDirectory)
    {
        try { RemoveRenameRecord(courseDirectory); } catch (Exception) { }
    }

    /// <summary>
    /// The record's bytes as they are on disk, or null when there is none or
    /// it cannot be read; <paramref name="couldNotBeRead"/> says which, so a
    /// record that is there is never written over as if there were none (#1037).
    /// </summary>
    internal static byte[]? ReadRenameRecordBytes(string courseDirectory, out bool couldNotBeRead)
    {
        HeldFiles.FileBytes read = HeldFiles.ReadBytes(RenameRecordPath(courseDirectory));
        couldNotBeRead = read.Outcome == HeldFiles.ReadOutcome.CouldNotReadNow;
        return read.Data;
    }

    /// <summary>
    /// A rename record as read (<c>file-formats.json</c> → <c>folderRenameRecord</c>;
    /// the mac's <c>RenameRecordNote</c>). <see cref="Moved"/> is null when the
    /// record does not say what it moved (what a released Windows build
    /// writes, or an older mac).
    /// </summary>
    internal sealed record RenameRecordNote(string From, string To, string Scope, IReadOnlyList<string>? Moved, IReadOnlyList<string> MayHaveMoved);

    /// <summary>
    /// The record's bytes as a note, or null when they are not a record (#899
    /// W8b-18a; the mac's <c>readRenameRecord</c>): not UTF-8, not JSON, not
    /// an object, or <c>from</c>, <c>to</c> or <c>scope</c> not a string (a
    /// number there is not read as its text, night25-4 sweep LOW 3). Every
    /// other key is read only as an array of strings and is otherwise taken
    /// as not said, so a key this build does not know, or one in another
    /// shape, never makes the whole record unreadable.
    /// </summary>
    internal static RenameRecordNote? ReadRenameRecord(byte[]? bytes)
    {
        if (bytes is null) return null;
        JObject? note;
        try
        {
            string text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
            if (text.Length > 0 && text[0] == '\uFEFF') text = text.Substring(1);
            // Strings stay strings: Newtonsoft would otherwise read a value
            // that looks like a date as a date.
            using var reader = new Newtonsoft.Json.JsonTextReader(new StringReader(text)) { DateParseHandling = Newtonsoft.Json.DateParseHandling.None };
            note = JToken.ReadFrom(reader) as JObject;
            if (reader.Read()) return null;
        }
        catch (Exception) { return null; }
        if (note is null) return null;
        if (TextIn(note["from"]) is not { } from) return null;
        if (TextIn(note["to"]) is not { } to) return null;
        if (TextIn(note["scope"]) is not { } scope) return null;
        return new RenameRecordNote(from, to, scope, StringsIn(note["moved"]), StringsIn(note["mayHaveMoved"]) ?? new List<string>());
    }

    /// <summary>A JSON value as its string, or null when it is not a string.</summary>
    private static string? TextIn(JToken? value) =>
        value is JValue { Type: JTokenType.String } text ? text.Value as string : null;

    /// <summary>A JSON value as an array of strings, or null when it is not one (the mac's <c>stringsIn</c>).</summary>
    private static IReadOnlyList<string>? StringsIn(JToken? value)
    {
        if (value is not JArray items) return null;
        var strings = new List<string>();
        foreach (JToken item in items)
        {
            if (TextIn(item) is not { } text) return null;
            strings.Add(text);
        }
        return strings;
    }

    /// <summary>Whether a record names a rename OF this folder, to any name: the same folder (capitals aside), the same scope (the mac's <c>recordNamesTheFolder</c>).</summary>
    internal static bool RecordNamesTheFolder(RenameRecordNote? note, string oldName, FolderScope scope) =>
        note is not null
        && string.Equals(note.From, oldName, StringComparison.OrdinalIgnoreCase)
        && note.Scope == ScopeKey(scope);

    /// <summary>Whether a record names this rename: the same folder, the same target (capitals aside), the same scope (the mac's <c>recordNames</c>).</summary>
    internal static bool RecordNames(RenameRecordNote? note, string oldName, string newName, FolderScope scope) =>
        RecordNamesTheFolder(note, oldName, scope)
        && string.Equals(note!.To, newName, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The <c>folder renamed</c> trail line when the record could not be
    /// left as the rename must leave it (the mac's
    /// <c>renameNoteNotTidiedLine</c>): "renamed" only once the rename is
    /// whole, "did not rename" after a refusal that changed nothing. A record
    /// left behind by mistake greys the one-section restore and may be read
    /// as an unfinished rename, so it is told rather than kept quiet.
    /// </summary>
    internal static string RenameNoteNotTidiedLine(string oldName, string newName, string course, bool wasRenamed, string said)
    {
        string whatHappened = wasRenamed
            ? "renamed the folder " + oldName + " to " + newName + " in " + course + ", but"
            : "did not rename the folder " + oldName + " to " + newName + " in " + course + ", and";
        return whatHappened + " could not tidy the note kept while a folder rename is unfinished (" + said + ")";
    }

    /// <summary>The record for a question the sheet asks, which writes nothing: one that cannot be read answers as none.</summary>
    private static RenameRecordNote? RenameRecordOnDisk(string courseDirectory) =>
        ReadRenameRecord(HeldFiles.ReadBytes(RenameRecordPath(courseDirectory)).Data);

    /// <summary>
    /// The name a rename of this folder was heading for when it stopped, or
    /// null when nothing was interrupted. Answered when the sheet opens, not
    /// per keystroke: it reads the record and asks the disk.
    /// </summary>
    public static string? InterruptedRenameTarget(
        string oldName, FolderScope scope, string courseDirectory, IReadOnlyList<int> sectionNumbers)
    {
        var note = RenameRecordOnDisk(courseDirectory);
        if (note?.To is not { } target) return null;
        return LooksLikeAnInterruptedRename(oldName, target, scope, courseDirectory, sectionNumbers) ? target : null;
    }

    /// <summary>
    /// True only when BOTH the record and the disk say so: the record names
    /// this exact rename, no place still holds the old folder (a mixture means
    /// something other than an interrupted rename, and the ordinary refusal
    /// must stand), and at least one place holds the new one.
    /// </summary>
    public static bool LooksLikeAnInterruptedRename(
        string oldName, string newName, FolderScope scope, string courseDirectory, IReadOnlyList<int> sectionNumbers)
    {
        if (!RecordNames(RenameRecordOnDisk(courseDirectory), oldName, newName, scope)) return false;
        foreach (var (place, _) in FolderLocations(oldName, scope, courseDirectory, sectionNumbers))
            if (Directory.Exists(place) || File.Exists(place)) return false;
        foreach (var (place, _) in FolderLocations(newName, scope, courseDirectory, sectionNumbers))
            if (Directory.Exists(place)) return true;
        return false;
    }

    public static string ScopeKey(FolderScope scope) =>
        scope == FolderScope.Shared ? CourseConfiguration.SharedScope : CourseConfiguration.PerSectionScope;

    public static string ConfigurationKey(FolderScope scope) =>
        scope == FolderScope.Shared ? "shared_folders" : "per_section_folders";

    // ---- Doing it ------------------------------------------------------------

    /// <summary>
    /// Course Settings' change to <c>course_config.json</c>, planned into the
    /// rename's own step (#899 W8b-15b): the configuration this copy holds,
    /// the file, and the change made to a fresh read of it.
    /// </summary>
    public sealed record SettingsChange(CourseConfiguration Configuration, string Path, Func<JObject, JObject> Change);

    /// <summary>
    /// The settings change a rename of this folder makes (<see cref="Renaming"/>),
    /// with the curriculum folders that hold an expectation page read NOW,
    /// before the move (#345): afterwards the old name is not there to read.
    /// </summary>
    public static SettingsChange RenamingTheSettings(CourseConfiguration configuration, string configPath,
                                                     string oldName, string newName, FolderScope scope, string courseDirectory)
    {
        var sharedBefore = configuration.SharedFolders.Append(newName).ToList();
        var (pagesBefore, letterFirstBefore) = CurriculumFolderRule.FoldersWithPages(courseDirectory, sharedBefore);
        var curriculumPages = pagesBefore.Select(f => string.Equals(f, newName, StringComparison.OrdinalIgnoreCase) ? oldName : f).ToList();
        var curriculumLetterFirst = letterFirstBefore.Select(f => string.Equals(f, newName, StringComparison.OrdinalIgnoreCase) ? oldName : f).ToList();
        return new SettingsChange(configuration, configPath,
            values => Renaming(values, oldName, newName, scope, curriculumPages, curriculumLetterFirst));
    }

    /// <summary><c>undo-action-steps.json</c> → <c>renameFolder</c>'s action key.</summary>
    internal const string RenameFolderActionKey = "renameFolder";

    /// <summary>
    /// Renames the folder on disk — in every section that has one — rewrites
    /// the links that name it, and makes <paramref name="settings"/>' change,
    /// as ONE step through the door (#899 W8b-15b; the mac's U4b), made by
    /// <c>sheet</c>, held by the course: one <c>move</c> per place of the
    /// folder (<see cref="UndoActionStep.MoveFolder"/>, judged by its
    /// listing), then each relinked page named at its place after the move,
    /// then one <c>editJSON</c> per changed member of the settings. All of it
    /// or none: a step refused leaves the course exactly as it was, and is
    /// said as a <see cref="RenameException"/>. A step refused because a page
    /// or a setting changed between the plan and the make is planned again
    /// from the disk, up to three times, as the mac's sheet does.
    ///
    /// <para>Nothing is planned until every destination has been checked.
    /// <paramref name="finishing"/> is a rename found interrupted: its
    /// folders already moved, so the step is its relinked pages and its
    /// members, and no move.</para>
    ///
    /// <para>The interrupted-rename record is <see cref="RenameRecordClaim"/>'s
    /// on every exit (#899 W8b-17): written before a step that moves folders,
    /// put back as it was after a refusal, kept after a part-way stop, and
    /// cleared or put back once the rename is whole. No caller touches it.</para>
    /// </summary>
    public static RenameOutcome Rename(
        string oldName, string newName, FolderScope scope, string courseDirectory, IReadOnlyList<int> sectionNumbers,
        SettingsChange? settings = null, bool finishing = false, Func<bool>? swapBegins = null,
        CancellationToken cancellation = default)
        => Rename(oldName, newName, scope, courseDirectory, sectionNumbers, settings, finishing, null, null, swapBegins, cancellation);

    /// <summary>
    /// The click on Rename (#899 W8b-19a1, the mac's <c>renameFolder</c>):
    /// takes the course's ONE claim (<see cref="CourseActivity.BeginFolderRename"/>)
    /// before anything else, runs <paramref name="rename"/> holding it, and
    /// gives it back on every ending, an exception included. A course already
    /// claimed, from any window, is refused here with
    /// <c>undo.wording.renameFolderUnderWay</c>, taking no claim and running
    /// nothing. <paramref name="rename"/> passes the claim's swap question
    /// (<see cref="CourseActivity.RenameSwapBegins"/>) to <c>Rename</c>.
    /// </summary>
    public static async Task<RenameOutcome> RenameHoldingTheCourse(
        string workingFolder, string courseCode, Func<CourseActivity.FolderRenameClaim, Task<RenameOutcome>> rename)
    {
        // Refused at the click in the words of the change that holds the course: a Rename Course's own (#899 Win-37).
        using var claim = CourseActivity.BeginFolderRename(workingFolder, courseCode)
            ?? throw new RenameException(CourseActivity.FolderRenameRefusal(workingFolder, courseCode)
                                         ?? CourseActivity.FolderRenameIsUnderWay(courseCode));
        return await rename(claim);
    }

    /// <summary>
    /// Starts a rename's work (its plan, and the make that follows it) on a
    /// THREAD OF ITS OWN, never a thread of the shared pool (#899 W8b-20a1;
    /// documentation 12, "What W8 owes from U4b2-8"; the mac's
    /// <c>planHaltingAtCancel</c>). A read that blocks inside the system (a
    /// OneDrive page not on this PC, a network folder gone away) cannot be
    /// interrupted; on the pool, a walk stuck there holds one of the threads
    /// every other piece of the app's background work waits on. On its own
    /// thread it costs that thread and nothing else. The caller awaits the
    /// returned task as before.
    /// </summary>
    public static Task<T> OnItsOwnThread<T>(Func<T> work) =>
        // LongRunning gives the delegate a thread of its own, made for it and
        // ended with it; TaskScheduler.Default, so a caller's own scheduler is
        // never borrowed.
        Task.Factory.StartNew(work, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    /// <summary>
    /// THE test of "was this plan halted?" (#899 W8b-20a1; the mac's
    /// <c>stopIfThePlanIsHalted</c>), asked between folders and before and
    /// after each page the plan reads: once <paramref name="cancellation"/>
    /// is cancelled, the plan stops here by throwing
    /// <see cref="OperationCanceledException"/>. Every check is before the
    /// swap, so a halted plan has written nothing and made no rename record.
    /// </summary>
    internal static void StopIfThePlanIsHalted(CancellationToken cancellation) => cancellation.ThrowIfCancellationRequested();

    /// <param name="undo">The list, mode and trail: this process's by default, a test's own in a test.</param>
    /// <param name="door">A test's door over <paramref name="undo"/>; the list's own by default.</param>
    /// <param name="cancellation">
    /// Halts the plan (#899 W8b-20a1): checked between folders and before and
    /// after each page is read (<see cref="StopIfThePlanIsHalted"/>); once
    /// cancelled, <c>Rename</c> throws <see cref="OperationCanceledException"/>
    /// at the next check, having written nothing and made no record. Never
    /// checked once the swap is asked. None by default.
    /// </param>
    /// <param name="swapBegins">
    /// The claim's swap question, asked ONCE, after the plan and before the
    /// record and the door's check and swap (#899 W8b-19a1): refused (an ended
    /// claim, or a whole-course restore holding the course), nothing is
    /// written and the rename says <c>renameFolderNothingWasChanged</c>. Null
    /// asks nothing.
    /// </param>
    internal static RenameOutcome Rename(
        string oldName, string newName, FolderScope scope, string courseDirectory, IReadOnlyList<int> sectionNumbers,
        SettingsChange? settings, bool finishing, UndoForThisProcess? undo, UndoDoor? door, Func<bool>? swapBegins = null,
        CancellationToken cancellation = default)
    {
#if DEBUG
        HoldThePlanForTests();
#endif
        bool swapAsked = false;
        IReadOnlyList<(string From, string To, int? Section)> moves = finishing
            ? new List<(string, string, int?)>()
            : Moves(courseDirectory, oldName, newName, scope, sectionNumbers);
        // A rename that only changes capitalisation moves a folder onto
        // itself: the destination "exists" because it IS the source.
        bool onlyCapitalisation = oldName.Equals(newName, StringComparison.OrdinalIgnoreCase);
        if (!onlyCapitalisation && WhyTheMovesCannotBeMade(moves) is { } refusal)
            throw new RenameException(refusal);

        string? workingFolder = HowITeachSettingsRow.WorkingFolderOf(courseDirectory);
        string course = Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(courseDirectory)));
        int attempts = 0;
        // A change outside Undo of the course (#1070): refused before a page is read; one that begins later meets this rename's claim.
        if (workingFolder is not null && CourseActivity.CourseIsChangingOutsideUndo(workingFolder, course))
            throw new RenameException(RefusedForAnotherChange.Said(RefusedForAnotherChange.RenameFolder(oldName, course, listIsBusy: false)));
        // The record before this run writes anything, read once (#899 W8b-17).
        var record = new RenameRecordClaim(oldName, newName, scope, courseDirectory, changesTheSettings: settings is not null);
        while (true)
        {
            var step = new UndoActionStep(new UndoStepMaker("sheet", RenameFolderActionKey), workingFolder, course,
                                          section: null, holds: "course", undo: undo, door: door);
            int relinked;
            CourseConfiguration.PlannedRecord? plannedSettings = null;
            // Each move's destination: what a part-way ending counts as this
            // run's (W8b-18b).
            var planned = new List<string>();
            try
            {
                foreach (var move in moves)
                {
                    StopIfThePlanIsHalted(cancellation); // between folders
                    step.MoveFolder(move.From, move.To);
                    planned.Add(move.To);
                    PlanPlannedAFolder?.Invoke(move.From);
                }
                relinked = PlanRelinkedPages(step, courseDirectory, oldName, newName, moves, cancellation);
                if (settings is not null) plannedSettings = settings.Configuration.PlanRecordOnDisk(settings.Change, settings.Path, step);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or Newtonsoft.Json.JsonException)
            {
                // Only planning: nothing was written.
                throw new RenameException(NothingWasChanged(oldName, error.Message));
            }

            // From planning to the swap, once: refused, nothing is written
            // (the mac's FolderRenameRun.swapBegins, said as its cancellation).
            if (!swapAsked && swapBegins is not null)
            {
                swapAsked = true;
                if (!swapBegins()) throw new RenameException(NothingWasChanged(oldName, new OperationCanceledException().Message));
#if DEBUG
                HoldTheSwapForTests();
#endif
            }

            if (moves.Count > 0) record.RenameIsStarting(moves, sectionNumbers);
            try { step.Make(); }
            catch (UndoStepRefusedException refused) when (refused.Refusal.Kind == UndoRefusalKind.ChangedSince && attempts < 3)
            {
                // Planned again from the disk: the record as it was first.
                record.NothingWasChanged();
                attempts++;
                continue;
            }
            catch (UndoStepLeftPartWayException partWay)
            {
                // Part way: this run's record kept, so the rename can be
                // recognised and finished (InterruptedRenameTarget). Said as
                // the disk is, on the sheet and on the trail (the mac's
                // partWayEnding, W8b-18b): a place is "still called" the new
                // name only when it is this rename's AND the disk shows it.
                var left = FoldersAtTheirNewName(oldName, newName, scope, courseDirectory, sectionNumbers, planned, record.EarlierNote);
                var ending = PartWayEnding(oldName, newName, course, scope, left, partWay.KeptOriginals.Count, partWay.Message);
                Scripting.ActivityTrail.Note(Scripting.ActivityTrail.Event.FolderRenamed, ending.Line);
                throw new RenameException(ending.Sentence);
            }
            catch (UndoStepStoppedByATestException)
            {
                // A test's kill point, as a process that died there: this
                // run's record stays (the mac's stepWasNotMade, stoppedByATest).
                throw;
            }
            catch (UndoStepCouldNotFinishException couldNotFinish)
            {
                // The settings file alone (a folder no section has, no page
                // relinked), stopped part way and not finished at once by
                // content: the same alert as every other setting, by its own
                // name and old value (#899 W8c-1b; the mac's settings sweep,
                // MEDIUM). The step stays in flight for Put It Back or the
                // next launch; no record was written for a rename that moves
                // nothing, and none is touched.
                Scripting.ActivityTrail.Note(Scripting.ActivityTrail.Event.FolderRenamed,
                    SettingPutBack.OfferedLine("folder name " + oldName, course));
                throw new SettingCouldNotFinishException(new SettingPutBackOffer(couldNotFinish.Seq, "folder name", oldName));
            }
            catch (UndoStepAnotherChangeException another)
            {
                // Another change still being made: nothing was changed, said
                // in Round 27 item 2's two paragraphs (#899 Win-36).
                record.NothingWasChanged();
                throw new RenameException(RefusedForAnotherChange.Said(RefusedForAnotherChange.RenameFolder(oldName, course, another.ListIsBusy)));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // A refusal (the door's UndoStepRefusedException is one) or
                // the system's error: nothing was changed.
                record.NothingWasChanged();
                throw new RenameException(NothingWasChanged(oldName, error.Message));
            }
            catch
            {
                // Anything else is a bug before the door, which changed
                // nothing: the record as it was (the mac's catch-all,
                // nothingWasChanged), then the error as it came.
                record.NothingWasChanged();
                throw;
            }
            if (plannedSettings is not null) settings!.Configuration.FinishRecord(plannedSettings, settings.Change, settings.Path);
            record.RenameIsWhole();

            if (!finishing && moves.Count == 0)
            {
                // No folder to move — but a page may still carry a qualified
                // link into the name, and the configuration changes under it,
                // so the links are rewritten regardless; and the rename DID
                // happen, so the done sentence leads and "nothing was there"
                // is the explanation after it, as on the mac.
                string done = SpecialNames.RenameDone.Replace("{old}", oldName).Replace("{new}", newName);
                return new RenameOutcome(true, done + " " + SpecialNames.RenameNothingWasThere, 0, relinked, NothingWasThere: true);
            }
            return new RenameOutcome(true, DoneMessage(oldName, newName, relinked), moves.Count, relinked, NothingWasThere: false);
        }
    }

    /// <summary>
    /// Plans every page in the course whose links name the folder, rewritten,
    /// into <paramref name="step"/>: each read now, from where the walk finds
    /// it, and named at its place AFTER the moves (inside a moved folder, at
    /// the folder's new place, which the move carries). The walk never goes
    /// through a link (<see cref="PagePaths.MarkdownPages"/> with
    /// <c>descendsIntoLinks: false</c>), so a page is relinked only at its own
    /// place inside the course. The pages are planned in the one page order
    /// (<see cref="UndoActionStep.ComparePageOrder"/>, by the place each is
    /// named at), which a step that moves no folder keeps as planned. A page
    /// that cannot be read, or is not UTF-8, is left out, as on the mac.
    /// Returns how many pages are planned.
    /// </summary>
    /// <summary>
    /// Tests only: called once the plan has read each page and before the
    /// step is planned from that read, so a test can edit or remove the page
    /// in between (the mac's <c>planReadsAPage</c>; window A fixes, review 1
    /// M1). Null in the app.
    /// </summary>
    internal static Action<string>? PlanReadAPage;

    /// <summary>
    /// Tests only: called once the plan has planned each folder's move and
    /// before it goes on to the next (#899 W8b-20a1), so a test can halt the
    /// plan between folders. Null in the app.
    /// </summary>
    internal static Action<string>? PlanPlannedAFolder;

    internal static int PlanRelinkedPages(UndoActionStep step, string courseDirectory, string oldName, string newName,
                                          IReadOnlyList<(string From, string To, int? Section)> moves,
                                          CancellationToken cancellation = default)
    {
        var strict = new UTF8Encoding(false, throwOnInvalidBytes: true);
        var planned = new List<(string Place, byte[] Read, byte[] Rewritten)>();
        foreach (string page in PagePaths.MarkdownPages(courseDirectory, descendsIntoLinks: false))
        {
            string text;
            byte[] read;
            StopIfThePlanIsHalted(cancellation); // before the page is read
            try { read = File.ReadAllBytes(page); text = strict.GetString(PageToRewrite.WithoutAByteOrderMark(read)); }
            catch (Exception) { continue; }
            PlanReadAPage?.Invoke(page);
            StopIfThePlanIsHalted(cancellation); // after the page is read
            if (FolderPathRewriter.Count(text, oldName) == 0) continue;
            string rewritten = FolderPathRewriter.Rewritten(text, oldName, newName);
            if (rewritten == text) continue;
            planned.Add((PlaceAfter(moves, page), read, strict.GetBytes(rewritten)));
        }
        planned.Sort((first, second) => UndoActionStep.ComparePageOrder(Slashed(first.Place), Slashed(second.Place)));
        // Each page judged by the bytes its rewrite came from, never read
        // again: a page edited or removed after this read is a change the
        // door refuses, and the rename is planned again (review 1 M1).
        var asTheyCame = new PagesAsTheyCameInAStep(courseDirectory);
        foreach (var (place, read, rewritten) in planned)
        {
            step.WriteBytes(place, rewritten, plannedFrom: read);
            asTheyCame.Changed(read, rewritten);
        }
        asTheyCame.PlanInto(step);
        return planned.Count;
    }

    /// <summary>A page's place once the folders have moved: under a move's <c>To</c> when it is inside its <c>From</c>, by the one comparison (<see cref="UndoOp.PartInside"/>).</summary>
    private static string PlaceAfter(IReadOnlyList<(string From, string To, int? Section)> moves, string page)
    {
        string place = Path.GetFullPath(page);
        foreach (var move in moves)
        {
            if (UndoOp.PartInside(Slashed(Path.GetFullPath(move.From)), Slashed(place)) is not { } inside) continue;
            string to = Path.GetFullPath(move.To);
            return inside.Length == 0 ? to : Path.Combine(to, inside.Replace('/', Path.DirectorySeparatorChar));
        }
        return place;
    }

    private static string Slashed(string fullPath) => fullPath.Replace('\\', '/');

    // ---- The places a rename record names (#899 W8b-18a) -------------------------

    /// <summary>
    /// A place inside the course, with forward slashes, as the record and the
    /// trail name it (the mac's <c>placeInside</c>): the path after the
    /// course's, by the one comparison (<see cref="UndoOp.PartInside"/>), kept
    /// as the path spells it; the last part when it is not inside.
    /// </summary>
    internal static string PlaceInside(string place, string courseDirectory)
    {
        string course = Slashed(Path.TrimEndingDirectorySeparator(Path.GetFullPath(courseDirectory)));
        string full = Slashed(Path.GetFullPath(place));
        if (UndoOp.PartInside(course, full) is { Length: > 0 } inside) return inside;
        return Path.GetFileName(Path.TrimEndingDirectorySeparator(place));
    }

    /// <summary>Whether <paramref name="places"/> holds <paramref name="place"/>: the same place by the one comparison (<see cref="UndoOp.PartInside"/>, at and not below).</summary>
    internal static bool HoldsThePlace(IReadOnlyList<string> places, string place)
    {
        foreach (string held in places)
            if (UndoOp.PartInside(held, place) is { Length: 0 }) return true;
        return false;
    }

    /// <summary>
    /// The places a record of this same rename says it moved (its
    /// <c>moved</c>), or null when the record is not this rename's or does not
    /// say (the mac's <c>placesMoved(byTheRecord:)</c>).
    /// </summary>
    internal static IReadOnlyList<string>? PlacesMoved(RenameRecordNote? record, string oldName, string newName, FolderScope scope) =>
        RecordNames(record, oldName, newName, scope) ? record!.Moved : null;

    /// <summary>
    /// The places an earlier run of this same rename may have moved without
    /// its record saying so (the mac's <c>placesAnEarlierRunMayHaveMoved</c>):
    /// those its record carries as <c>mayHaveMoved</c> and, when the record
    /// says nothing of what it moved, each folder or link now at the new name
    /// whose old name beside it is absent or cannot be read. Nothing here is
    /// known to be this rename's: a folder made by hand at the new name reads
    /// the same. Read from the disk as it is when asked.
    /// </summary>
    internal static List<string> PlacesAnEarlierRunMayHaveMoved(RenameRecordNote? record, string oldName, string newName, FolderScope scope,
                                                                string courseDirectory, IReadOnlyList<int> sectionNumbers)
    {
        var places = new List<string>();
        if (!RecordNames(record, oldName, newName, scope)) return places;
        foreach (string place in record!.MayHaveMoved) places.Add(place);
        if (record.Moved is not null) return places;
        bool onlyCapitalisation = oldName.Equals(newName, StringComparison.OrdinalIgnoreCase);
        foreach (var (place, _) in FolderLocations(newName, scope, courseDirectory, sectionNumbers))
        {
            string inside = PlaceInside(place, courseDirectory);
            if (HoldsThePlace(places, inside)) continue;
            string oldPlace = Path.Combine(Path.GetDirectoryName(place)!, oldName);
            var besideIt = WhatIsAt(oldPlace, onlyCapitalisation);
            if (besideIt != UndoLinks.What.Nothing && besideIt != UndoLinks.What.CannotLook) continue;
            // A link counts too (the mac's U4b2-15), and is then told as
            // cannot-tell, never counted as this rename's (#1055: no link is
            // moved as itself).
            var atTheNewName = WhatIsAt(place, onlyCapitalisation);
            if (atTheNewName == UndoLinks.What.Folder || atTheNewName == UndoLinks.What.Link || atTheNewName == UndoLinks.What.CannotLook)
                places.Add(inside);
        }
        return places;
    }

    /// <summary>
    /// What is at a path, never followed (<see cref="UndoLinks.Look"/>; the
    /// mac's <c>presence</c>). <paramref name="spelledExactly"/> (a
    /// capitalisation-only rename) also asks the folder's listing for this
    /// spelling, since another spelling "exists" too on a volume that
    /// ignores capitals: not listed is nothing there, a listing that fails is
    /// <see cref="UndoLinks.What.CannotLook"/>.
    /// </summary>
    internal static UndoLinks.What WhatIsAt(string path, bool spelledExactly) => WhatIsAt(path, spelledExactly, out _);

    /// <summary>
    /// Tests only: a place whose look the system refuses, with the sentence
    /// it refuses with (null: looked at as usual). Asked by
    /// <see cref="WhatIsAt(string, bool, out string?)"/> alone, so a test can
    /// show a check that fails for a reason other than "no such file" on a
    /// machine whose account reads past a deny rule. Null in the app.
    /// </summary>
    internal static Func<string, string?>? LookingAtAPlaceFails;

    /// <summary>
    /// <see cref="WhatIsAt(string, bool)"/>, keeping what the system said
    /// when it is <see cref="UndoLinks.What.CannotLook"/> (the mac's
    /// <c>presence</c>'s <c>.unreadable(said)</c>; #899 W8b-18b): the look
    /// refused (<see cref="UndoLinks.Look(string, out string?)"/>) or the
    /// folder's listing failed. Only "no such file" is nothing there.
    /// </summary>
    internal static UndoLinks.What WhatIsAt(string path, bool spelledExactly, out string? said)
    {
        if (LookingAtAPlaceFails?.Invoke(path) is { } refused)
        {
            said = refused;
            return UndoLinks.What.CannotLook;
        }
        var what = UndoLinks.Look(path, out said);
        if (!spelledExactly || what == UndoLinks.What.Nothing || what == UndoLinks.What.CannotLook) return what;
        string name = Path.GetFileName(path);
        try
        {
            foreach (string entry in Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(path)!))
                if (string.Equals(Path.GetFileName(entry), name, StringComparison.Ordinal)) return what;
            return UndoLinks.What.Nothing;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            said = UndoLinks.ShortReason(error, Path.GetDirectoryName(path)!);
            return UndoLinks.What.CannotLook;
        }
    }

    // ---- A rename stopped part way (#899 W8b-18b) ---------------------------------

    /// <summary>What a rename stopped part way left at the new name (the mac's <c>LeftAtTheNewName</c>).</summary>
    internal sealed class LeftAtTheNewName
    {
        // ---- Stored properties -------------------------------------------------------

        /// <summary>This rename's folders at the new name now, by place inside the course.</summary>
        internal List<string> Places { get; } = new();

        /// <summary>This rename's places the disk could not be read at, each as "place (what the system said)": told, never guessed at.</summary>
        internal List<string> Unreadable { get; } = new();

        /// <summary>Places at the new name this rename cannot tell are its own (an earlier run may have moved them, or a link this run did not move): told, never named as still called the new name.</summary>
        internal List<string> CannotTellWhose { get; } = new();

        /// <summary>Every place in <see cref="Unreadable"/> and <see cref="CannotTellWhose"/>, bare, as the sheet names them when nothing is known to be at the new name.</summary>
        internal List<string> CannotTell { get; } = new();
    }

    /// <summary>
    /// This rename's folders that are at the new name now, by place inside the
    /// course (the mac's <c>foldersAtTheirNewName</c>, U4b2-5 and U4b2-6).
    ///
    /// <para><b>A place counts only if it BELONGS to this rename AND the disk
    /// SHOWS it at the new name.</b> Belongs: the destination of one of this
    /// run's <paramref name="planned"/> moves, or a place the earlier record of
    /// this same rename says it moved (<see cref="PlacesMoved"/>). Shows: a
    /// folder, by a look that never follows a link
    /// (<see cref="WhatIsAt(string, bool, out string?)"/>), never a link (a
    /// link there is cannot-tell; #1055: no link is moved as itself); for a
    /// capitalisation-only rename, only when the folder's listing shows the
    /// new spelling. A place that does not belong is told only when the
    /// earlier run may have moved it (<see cref="PlacesAnEarlierRunMayHaveMoved"/>),
    /// as cannot-tell, never named. A look that fails for any reason but "no
    /// such file" is neither counted nor taken as absent: it is
    /// <see cref="LeftAtTheNewName.Unreadable"/>, with what the system said.
    /// Places are compared by the one comparison (<see cref="HoldsThePlace"/>).</para>
    /// </summary>
    internal static LeftAtTheNewName FoldersAtTheirNewName(string oldName, string newName, FolderScope scope, string courseDirectory,
                                                          IReadOnlyList<int> sectionNumbers, IReadOnlyList<string> planned,
                                                          RenameRecordNote? earlierRecord)
    {
        var result = new LeftAtTheNewName();
        bool onlyCapitalisation = oldName.Equals(newName, StringComparison.OrdinalIgnoreCase);
        IReadOnlyList<string>? recorded = PlacesMoved(earlierRecord, oldName, newName, scope);
        List<string> mayHaveMoved = PlacesAnEarlierRunMayHaveMoved(earlierRecord, oldName, newName, scope, courseDirectory, sectionNumbers);
        foreach (var (place, _) in FolderLocations(newName, scope, courseDirectory, sectionNumbers))
        {
            string inside = PlaceInside(place, courseDirectory);
            bool movedHereThisRun = false;
            foreach (string to in planned)
            {
                if (HoldsThePlace(new[] { PlaceInside(to, courseDirectory) }, inside)) movedHereThisRun = true;
            }
            bool belongs = movedHereThisRun || (recorded is not null && HoldsThePlace(recorded, inside));
            // Neither this rename's nor one an earlier run may have moved: a
            // folder at the new name all along, never looked at.
            if (!belongs && !HoldsThePlace(mayHaveMoved, inside)) continue;
            var what = WhatIsAt(place, onlyCapitalisation, out string? said);
            if (what == UndoLinks.What.CannotLook)
            {
                result.Unreadable.Add(inside + " (" + said + ")");
                result.CannotTell.Add(inside);
                continue;
            }
            if (what != UndoLinks.What.Folder && what != UndoLinks.What.Link) continue;
            if (belongs && what == UndoLinks.What.Folder)
            {
                result.Places.Add(inside);
                continue;
            }
            // A link, or a place an earlier run may have moved: told, never
            // counted (the mac's M7, U4b2-6).
            result.CannotTellWhose.Add(inside);
            result.CannotTell.Add(inside);
        }
        return result;
    }

    /// <summary>
    /// The trail line (<c>folder renamed</c>) and the sentence of a rename's
    /// step stopped part way, from what it left at the new name (the mac's
    /// <c>partWayEnding</c>): with any place named, "renamed … only in part"
    /// and <c>undo.wording.renameFolderRenamedOnlyInPart</c>; with none named
    /// but any unreadable or cannot-tell place, "may have renamed … only in
    /// part" and <c>renameFolderMayBeRenamedInPart</c> (its places those,
    /// bare); otherwise "did not rename" and <c>renameFolderStoppedPartWay</c>.
    /// <paramref name="said"/> is the door's part-way sentence, naming each
    /// file kept beside its page.
    /// </summary>
    internal static (string Line, string Sentence) PartWayEnding(string oldName, string newName, string course, FolderScope scope,
                                                                 LeftAtTheNewName left, int keptBeside, string said)
    {
        string key = ConfigurationKey(scope);
        if (left.Places.Count > 0)
        {
            string line = "renamed the folder " + oldName + " to " + newName + " in " + course
                + " only in part, and could not put everything back (" + key
                + ", still called " + newName + ": " + string.Join(", ", left.Places) + "; " + KeptBesideWords(keptBeside)
                + CouldNotTellWords(left.Unreadable) + CouldNotTellWhoseWords(left.CannotTellWhose) + ")";
            string sentence = SpecialNames.RenameFolderRenamedOnlyInPart
                .Replace("{old}", oldName).Replace("{new}", newName).Replace("{places}", Quoted(left.Places)).Replace("{said}", said);
            return (line, sentence);
        }
        if (left.CannotTell.Count > 0)
        {
            string line = "may have renamed the folder " + oldName + " to " + newName + " in " + course
                + " only in part, and could not put everything back (" + key + ", " + KeptBesideWords(keptBeside)
                + CouldNotTellWords(left.Unreadable) + CouldNotTellWhoseWords(left.CannotTellWhose) + ")";
            string sentence = SpecialNames.RenameFolderMayBeRenamedInPart
                .Replace("{old}", oldName).Replace("{new}", newName).Replace("{places}", Quoted(left.CannotTell)).Replace("{said}", said);
            return (line, sentence);
        }
        string stopped = "did not rename the folder " + oldName + " to " + newName + " in " + course
            + ", and could not put everything back (" + key + ", " + KeptBesideWords(keptBeside) + ")";
        return (stopped, SpecialNames.RenameFolderStoppedPartWay.Replace("{old}", oldName).Replace("{said}", said));
    }

    /// <summary>A rename refused with nothing changed (<c>undo.wording.renameFolderNothingWasChanged</c>), around what the door or the system said.</summary>
    internal static string NothingWasChanged(string oldName, string said) =>
        SpecialNames.RenameFolderNothingWasChanged.Replace("{old}", oldName).Replace("{said}", said);

    /// <summary>How many files were kept beside their pages, as the trail says it (the mac's <c>keptBesideWords</c>).</summary>
    private static string KeptBesideWords(int count) =>
        count == 1 ? "1 file kept beside its page" : count + " files kept beside their pages";

    /// <summary>The trail's clause for places that could not be read, or nothing (the mac's <c>couldNotTellWords</c>).</summary>
    private static string CouldNotTellWords(IReadOnlyList<string> unreadable) =>
        unreadable.Count == 0 ? "" : "; could not tell whether these are at the new name: " + string.Join(", ", unreadable);

    /// <summary>The trail's clause for places this rename cannot tell it moved, or nothing (the mac's <c>couldNotTellWhoseWords</c>).</summary>
    private static string CouldNotTellWhoseWords(IReadOnlyList<string> cannotTellWhose) =>
        cannotTellWhose.Count == 0 ? "" : "; could not tell whether this rename moved these: " + string.Join(", ", cannotTellWhose);

    /// <summary>Each place in curly quotes, joined by ", ", as the sheet's sentences name them.</summary>
    private static string Quoted(IReadOnlyList<string> places)
    {
        var quoted = new List<string>();
        foreach (string place in places) quoted.Add("“" + place + "”");
        return string.Join(", ", quoted);
    }

    /// <summary>What the teacher is told afterwards: what moved, and what else changed.</summary>
    public static string DoneMessage(string oldName, string newName, int relinked)
    {
        string done = SpecialNames.RenameDone.Replace("{old}", oldName).Replace("{new}", newName);
        string links = relinked switch
        {
            0 => SpecialNames.RenameRelinkedNone,
            1 => SpecialNames.RenameRelinkedOne,
            _ => SpecialNames.RenameRelinkedMany.Replace("{count}", relinked.ToString()),
        };
        return done + " " + links;
    }

    /// <summary>
    /// Adding a name to a list CREATES the folder — in every section, for a
    /// per-section one. It used to write a configuration entry pointing at
    /// nothing. Since #580 (the mac's #506) the folder is not left empty: it
    /// gets the two pages a folder made with the course gets, its
    /// <c>index.md</c> and a <c>_DUPLICATE ME.md</c> (<see cref="FolderScaffold"/>),
    /// written only into a folder this call makes, never into one already on
    /// disk. The folders and their pages are ONE step, all or none
    /// (<see cref="FolderScaffold.PlanPages"/>). <see cref="FolderScaffold.Outcome.FoldersCreated"/>
    /// is 0 when nothing was made.
    /// </summary>
    /// <param name="template">The bundled template's text (<see cref="FolderScaffold.ReadTemplate"/>); null leaves it out.</param>
    /// <param name="curriculumPageNames">
    /// Asked once the folders to make are known and before the step is planned, as
    /// the mac's <c>createFoldersOnDisk</c> reads it since U4a (#899 W8-13): the file
    /// names at the top of the course's primary curriculum folder, or null.
    /// </param>
    /// <param name="created">The <c>created</c> stamp, in the wizard's form; null is now.</param>
    /// <param name="connections">The form the course's Curriculum connections take (#1070, <see cref="CourseConfiguration.CurriculumConnections"/>).</param>
    public static FolderScaffold.Outcome CreateFoldersOnDisk(string name, FolderScope scope, string courseDirectory,
        IReadOnlyList<int> sectionNumbers, string? template = null, Func<IReadOnlyList<string>?>? curriculumPageNames = null,
        string? created = null, CurriculumConnectionForm connections = CurriculumConnectionForm.Listed)
        => CreateFoldersOnDisk(name, scope, courseDirectory, sectionNumbers, template, curriculumPageNames, created, null, null, connections);

    /// <param name="undo">The list, mode and trail: this process's by default, a test's own in a test.</param>
    /// <param name="door">A test's door over <paramref name="undo"/>; the list's own by default.</param>
    internal static FolderScaffold.Outcome CreateFoldersOnDisk(string name, FolderScope scope, string courseDirectory,
        IReadOnlyList<int> sectionNumbers, string? template, Func<IReadOnlyList<string>?>? curriculumPageNames,
        string? created, UndoForThisProcess? undo, UndoDoor? door,
        CurriculumConnectionForm connections = CurriculumConnectionForm.Listed)
    {
        if (FoldersNotThereYet(name, scope, courseDirectory, sectionNumbers).Count == 0) return new FolderScaffold.Outcome();
        // ONE step (#899 W8-13; the mac's U4a): each folder made whole with
        // its two pages, as one createTree, all of them or none. A failure
        // makes nothing, and the outcome says no folder was made. Course
        // Settings' Add makes them with the list's own change, in one step
        // (#986, CourseConfiguration.WriteOneChangeAsync).
        var step = new UndoActionStep(new UndoStepMaker("sheet", AddFolderActionKey),
            HowITeachSettingsRow.WorkingFolderOf(courseDirectory),
            Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(courseDirectory))),
            section: null, holds: "course", undo: undo, door: door);
        var outcome = PlanFolders(name, scope, courseDirectory, sectionNumbers, template, curriculumPageNames, connections, created, step);
        try { step.Make(); }
        catch (Exception) { return new FolderScaffold.Outcome(); }
        return outcome;
    }

    /// <summary>
    /// The places of an added folder that are not on disk. Re-adding a name
    /// whose folder is already there is the common case and is not worth a word.
    /// </summary>
    internal static List<string> FoldersNotThereYet(string name, FolderScope scope, string courseDirectory, IReadOnlyList<int> sectionNumbers)
    {
        var newFolders = new List<string>();
        foreach (var (place, _) in FolderLocations(name, scope, courseDirectory, sectionNumbers))
        {
            if (Directory.Exists(place) || File.Exists(place)) continue;
            newFolders.Add(place);
        }
        return newFolders;
    }

    /// <summary>Plans an added folder and its two pages into <paramref name="step"/>, in every place it is not on disk (the mac's <c>planFoldersOnDisk</c>).</summary>
    internal static FolderScaffold.Outcome PlanFolders(string name, FolderScope scope, string courseDirectory,
        IReadOnlyList<int> sectionNumbers, string? template, Func<IReadOnlyList<string>?>? curriculumPageNames,
        CurriculumConnectionForm connections, string? created, UndoActionStep step)
    {
        var newFolders = FoldersNotThereYet(name, scope, courseDirectory, sectionNumbers);
        if (newFolders.Count == 0) return new FolderScaffold.Outcome();
        var pages = FolderScaffold.Pages(name, scope, sectionNumbers, curriculumPageNames?.Invoke(), connections,
            created ?? SectionAdder.Timestamp(DateTimeOffset.Now), template);
        return FolderScaffold.PlanPages(pages, newFolders, courseDirectory, step);
    }

    /// <summary><c>undo-action-steps.json</c> → <c>addFolder</c>'s action key.</summary>
    internal const string AddFolderActionKey = "addFolder";

    // ---- The configuration keys a rename carries across -----------------------

    /// <summary>
    /// The configuration with every key that named the folder now naming the
    /// new one — a port of the mac's <c>renaming(_:to:scope:in:)</c>, and the
    /// one consumer of <see cref="KeysThatCarryAcross"/>. Run against a FRESH
    /// read of the file by <see cref="CourseConfiguration.RecordOnDisk"/>.
    ///
    /// <para>Materialised, not merely carried: a course made from scratch has
    /// <c>curriculum_folder: null</c> and no <c>class_folder</c>, both found
    /// by guessing at the name. Rename <c>Curriculum</c> to
    /// <c>Expectations</c> without writing the key and the guess stops
    /// finding it, the map is built from nothing, and nobody is told. The
    /// rename is the one moment Plantoir witnesses the change.</para>
    ///
    /// <para><c>hidden</c> is the dangerous one: leave it naming the old folder
    /// and a rename silently UN-HIDES it, so the next publish puts the folder
    /// back in the site's sidebar (#888). Scoped keys are carried
    /// only by a rename in their own scope, because a shared folder and a
    /// per-section folder may legitimately share a name.</para>
    /// </summary>
    /// <param name="withPages">
    /// The shared folders that held an expectation page BEFORE the move (#345):
    /// which curriculum folders the course resolves to is decided from the
    /// disk, and after the move the old name is not there to read. Null reads
    /// the curriculum folders by name alone, as before.
    /// </param>
    /// <param name="withLetterFirstPages">Those of them holding a letter-first (<c>A1.1</c>) page; null means all of them.</param>
    public static JObject Renaming(JObject values, string oldName, string newName, FolderScope scope,
                                   IEnumerable<string>? withPages = null, IEnumerable<string>? withLetterFirstPages = null)
    {
        var updated = (JObject)values.DeepClone();
        var perSection = Strings(values["per_section_folders"]);
        var shared = Strings(values["shared_folders"]);

        // Which special folder, if either, this WAS — decided before the list
        // is rewritten, because both answers are derived from it.
        bool wasTheClassFolder = scope == FolderScope.PerSection
            && WasSurelyTheClassFolder(oldName, perSection,
                values["class_folder"]?.Type == JTokenType.String ? values["class_folder"]!.ToString() : null);
        // #345: ONE OF the curriculum folders the course resolves to — declared
        // first, then (when none holds a page) the scan's — read from the
        // pages as they were before the move.
        var declaredCurriculum = CurriculumFolderRule.Declared(values["curriculum_folders"], values["curriculum_folder"]);
        var curriculum = CurriculumFolderRule.Resolve(declaredCurriculum, shared, withPages, withLetterFirstPages);
        bool wasACurriculumFolder = scope == FolderScope.Shared
            && curriculum.Resolved.Contains(oldName, StringComparer.OrdinalIgnoreCase);

        string listKey = ConfigurationKey(scope);
        updated[listKey] = new JArray(RenamingInList(Strings(values[listKey]), oldName, newName));

        if (wasTheClassFolder) updated["class_folder"] = newName;
        if (wasACurriculumFolder)
        {
            // The declared list (or, when nothing was declared, the folders it
            // resolves to) with the old name replaced in the same place — and
            // the legacy key naming the list's FIRST (primary) folder, so an
            // older Plantoir reading only that key keeps its map.
            var list = (declaredCurriculum.Count > 0 ? declaredCurriculum : curriculum.Resolved.ToList())
                .Select(name => string.Equals(name, oldName, StringComparison.OrdinalIgnoreCase) ? newName : name)
                .ToList();
            updated["curriculum_folders"] = new JArray(list);
            updated["curriculum_folder"] = list[0];
        }

        // Three flat lists that name folders from EITHER scope.
        foreach (string key in new[] { "graded_folders", "hidden", "expandable" })
            if (values[key] is JArray names)
                updated[key] = new JArray(RenamingInList(Strings(names), oldName, newName));

        // Scoped, both of them: carried only by a rename in their own scope.
        if (!wasACurriculumFolder && scope == FolderScope.Shared && values["curriculum_folder"]?.Type == JTokenType.String
            && values["curriculum_folder"]!.ToString().Equals(oldName, StringComparison.OrdinalIgnoreCase))
            updated["curriculum_folder"] = newName;
        if (scope == FolderScope.PerSection && values["class_folder"]?.Type == JTokenType.String
            && values["class_folder"]!.ToString().Equals(oldName, StringComparison.OrdinalIgnoreCase))
            updated["class_folder"] = newName;

        // This scope's exclusions only: excluded_items is keyed by scope
        // precisely because the same bare name can exist in both.
        if (values["excluded_items"] is JObject excluded && excluded[ScopeKey(scope)] is JArray excludedNames)
        {
            var rewritten = (JObject)excluded.DeepClone();
            rewritten[ScopeKey(scope)] = new JArray(RenamingInList(Strings(excludedNames), oldName, newName));
            updated["excluded_items"] = rewritten;
        }
        return updated;
    }

    /// <summary>
    /// Whether this folder is the class folder with enough confidence to write
    /// the key. A recorded key that names a real folder is the answer. With
    /// nothing recorded the resolver GUESSES — "class" in the name, else the
    /// first folder — and freezing a first-folder guess into <c>class_folder</c>
    /// would stop a real "All Classes" added later from ever taking over, and
    /// leave the same course with different JSON on the two machines. So,
    /// unrecorded, the name must contain "class" and be what the resolver
    /// picks. The mac's <c>wasSurelyTheClassFolder</c>, found by its review
    /// 2026-09-01 and by this side's 2026-09-07.
    /// </summary>
    public static bool WasSurelyTheClassFolder(string name, IReadOnlyList<string> perSectionFolders, string? recorded)
    {
        if (recorded is { Length: > 0 }
            && perSectionFolders.Any(f => f.Equals(recorded, StringComparison.OrdinalIgnoreCase)))
            return recorded.Equals(name, StringComparison.OrdinalIgnoreCase);
        if (!name.Contains("class", StringComparison.OrdinalIgnoreCase)) return false;
        return ClassFolderRule.Name(perSectionFolders).Equals(name, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The list with the old name replaced — and DE-DUPLICATED, because the
    /// starting state of an interrupted rename holds both names by definition,
    /// and a naive rename would leave the new one in twice.
    /// </summary>
    public static List<string> RenamingInList(IEnumerable<string> names, string oldName, string newName)
    {
        var result = new List<string>();
        foreach (string name in names)
        {
            string renamed = name.Equals(oldName, StringComparison.OrdinalIgnoreCase) ? newName : name;
            if (!result.Any(kept => kept.Equals(renamed, StringComparison.OrdinalIgnoreCase))) result.Add(renamed);
        }
        return result;
    }

    private static List<string> Strings(JToken? token)
    {
        var result = new List<string>();
        if (token is JArray array)
            foreach (var element in array)
                if (element is JValue { Type: JTokenType.String } v) result.Add((string)v!);
        return result;
    }

    /// <summary>
    /// Names Windows itself will not accept, checked BEFORE anything is
    /// touched so a teacher is told plainly rather than meeting the operating
    /// system's own error half way through a rename.
    ///
    /// <para>The trailing dot is the one worth knowing about: Windows strips
    /// it, so <c>Tasks.</c> resolves to <c>Tasks</c> and the destination check
    /// would report "there is already something called Tasks. beside it" about
    /// the very folder being renamed.</para>
    /// </summary>
    private static bool WindowsWontAllow(string name)
    {
        foreach (char invalid in Path.GetInvalidFileNameChars())
            if (name.Contains(invalid)) return true;
        if (name.EndsWith('.') || name.EndsWith(' ')) return true;

        // The device names DOS reserved, with or without an extension.
        string stem = name;
        int dot = stem.IndexOf('.');
        if (dot >= 0) stem = stem[..dot];
        foreach (string reserved in ReservedDeviceNames)
            if (stem.Equals(reserved, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static readonly string[] ReservedDeviceNames =
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    /// <summary>
    /// <c>section3</c> and friends: what Plantoir calls a section's own folder,
    /// so a teacher's folder cannot be called that.
    /// </summary>
    private static bool LooksLikeASectionFolder(string name)
    {
        if (!name.StartsWith("section", StringComparison.OrdinalIgnoreCase)) return false;
        string rest = name["section".Length..];
        return rest.Length > 0 && rest.All(char.IsDigit);
    }

    /// <summary>
    /// Every folder that would move, in the order they would move.
    ///
    /// <para>A shared folder is one move at the course root; a per-section
    /// folder is one move under each section that actually has it. A section
    /// that does not have the folder is not an error — a course can have four
    /// sections and the folder in three.</para>
    /// </summary>
    public static IReadOnlyList<(string From, string To, int? Section)> Moves(
        string courseDirectory, string currentName, string newName,
        FolderScope scope, IReadOnlyList<int> sectionNumbers)
    {
        var moves = new List<(string, string, int?)>();
        // Path.Combine with a ROOTED second argument discards the first and
        // returns the root - so a new name of "C:\Windows" would move the
        // folder out of the course entirely. Problem() refuses such a name and
        // every caller is meant to ask it first, but a move list is not the
        // place to depend on that.
        if (Path.IsPathRooted(newName) || newName.Contains('/') || newName.Contains('\\'))
            return moves;

        if (scope == FolderScope.Shared)
        {
            string from = Path.Combine(courseDirectory, currentName);
            if (IsAPlaceToMove(from))
                moves.Add((from, Path.Combine(courseDirectory, newName), null));
            return moves;
        }

        foreach (int section in sectionNumbers)
        {
            string sectionDirectory = Path.Combine(courseDirectory, $"section{section}");
            string from = Path.Combine(sectionDirectory, currentName);
            if (IsAPlaceToMove(from))
                moves.Add((from, Path.Combine(sectionDirectory, newName), section));
        }
        return moves;
    }

    /// <summary>
    /// Whether a place holds something the rename moves, looked at WITHOUT
    /// following a link (<see cref="UndoLinks.Look"/>, never
    /// <c>Directory.Exists</c>, which follows one): a folder; or a link, or a
    /// place that cannot be looked at now, either of which the step refuses
    /// <c>cannotTellNow</c> with nothing changed (<see cref="UndoActionStep.MoveFolder"/>'s
    /// own guard; #1055: no link is moved as itself). A file at the place, or
    /// nothing, is not moved.
    /// </summary>
    private static bool IsAPlaceToMove(string place) =>
        UndoLinks.Look(place) is UndoLinks.What.Folder or UndoLinks.What.Link or UndoLinks.What.CannotLook;

    /// <summary>
    /// Why the moves cannot all be made, or null when they can.
    ///
    /// <para>Every destination checked BEFORE anything is planned, by
    /// <see cref="UndoLinks.Look"/>, so a link already there counts as taken
    /// wherever it leads. The moves themselves are one step through the door,
    /// all or none: a folder held open (Obsidian, OneDrive) refuses the
    /// swap's <c>MoveFileEx</c>, and whatever had moved is put back.</para>
    /// </summary>
    public static string? WhyTheMovesCannotBeMade(
        IReadOnlyList<(string From, string To, int? Section)> moves)
    {
        foreach (var move in moves)
        {
            // Anything at all there, a link leading nowhere included, read
            // without following it (review 1 L2).
            if (UndoLinks.Look(move.To) != UndoLinks.What.Nothing)
                return SpecialNames.RenameProblemDestinationExists
                    .Replace("{name}", Path.GetFileName(move.To));
        }
        return null;
    }

    /// <summary>
    /// The keys a rename must carry across, from the contract rather than from
    /// memory.
    ///
    /// <para><c>hidden</c> is the dangerous one: it holds the folders kept out
    /// of the built site's sidebar (their pages are still on the site, #888),
    /// so a rename that does not carry it silently UN-HIDES the folder and the
    /// next publish puts it back in the sidebar. Missed on the mac until the real app was driven,
    /// on a course whose hidden list named its Curriculum folder.</para>
    /// </summary>
    public static IReadOnlyList<string> KeysThatCarryAcross => new[]
    {
        "shared_folders", "per_section_folders", "graded_folders", "curriculum_folder", "curriculum_folders",
        "class_folder", "hidden", "expandable", "excluded_items",
    };
}

/// <summary>
/// Who owns the interrupted-rename record during one Rename folder (#899
/// W8b-17; the mac's <c>RenameRecordClaim</c>, U4b2-3).
///
/// <para><b>The record exists only while the rename that wrote it is
/// unfinished, and nothing clears a record another run wrote.</b> The record
/// is one file per course, so a run that writes its own has replaced whatever
/// was there: another folder's interrupted rename. This reads that earlier
/// record's bytes before anything is written and, on every exit, leaves the
/// file as the rule says:</para>
/// <list type="bullet">
/// <item><description>refused with nothing changed (<see cref="NothingWasChanged"/>,
/// which a changed-since retry calls too before it plans again): the earlier
/// record put back byte for byte, or no record when there was none, so the
/// one-section restore is not greyed by a rename that never happened;</description></item>
/// <item><description>stopped part way, or killed: this run's record kept, so the
/// rename can be recognised and finished (<see cref="SpecialFolderRenamer.InterruptedRenameTarget"/>);</description></item>
/// <item><description>whole (<see cref="RenameIsWhole"/>: folders moved and
/// settings written, one step since W8b-15b): a record of THIS rename is
/// cleared; a record of this folder renamed to ANOTHER name is cleared too
/// once the old name is gone for good (this run moved the folders, or the
/// settings change away from it), since the settings no longer name the old
/// folder; any other earlier record is put back if this run replaced it,
/// and left untouched if this run wrote nothing.</description></item>
/// </list>
/// <para>An earlier record that cannot be read counts as none and the folder
/// is renamed, as on the mac (<c>try? Data(contentsOf:)</c>, which writes no
/// record since u7-19), and that record is left alone on every exit: not
/// written over, put back or removed (#1037). That one run has no record of
/// its own.</para>
/// <para>A put-back or a clear that fails writes a <c>folder renamed</c>
/// trail line (<see cref="SpecialFolderRenamer.RenameNoteNotTidiedLine"/>),
/// "did not rename" after a refusal, "renamed" only once whole.</para>
///
/// <para>Kept while the switch is off (the director, 2026-11-21); U7 drops
/// the record. One window is accepted, as on the mac: a kill between this
/// run's write and the put-back leaves only this run's record.</para>
/// </summary>
internal sealed class RenameRecordClaim
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _oldName;
    private readonly string _newName;
    private readonly FolderScope _scope;
    private readonly string _courseDirectory;

    /// <summary>Whether the caller's step writes the settings away from the old name (the sheet's does).</summary>
    private readonly bool _changesTheSettings;

    /// <summary>The record on disk before this run wrote anything, as its bytes, or null when there was none.</summary>
    private readonly byte[]? _earlierRecord;

    /// <summary>Whether a record was there and could not be read: this run then writes none, so every exit leaves it as it is.</summary>
    private readonly bool _earlierRecordCouldNotBeRead;

    /// <summary>Whether the record on disk is this run's own.</summary>
    private bool _thisRunWroteTheRecord;

    // ---- Initializer ---------------------------------------------------------------

    /// <summary>Read once, before the record is written for the first time.</summary>
    internal RenameRecordClaim(string oldName, string newName, FolderScope scope, string courseDirectory, bool changesTheSettings)
    {
        _oldName = oldName;
        _newName = newName;
        _scope = scope;
        _courseDirectory = courseDirectory;
        _changesTheSettings = changesTheSettings;
        _earlierRecord = SpecialFolderRenamer.ReadRenameRecordBytes(courseDirectory, out _earlierRecordCouldNotBeRead);
    }

    // ---- Computed properties ---------------------------------------------------------

    /// <summary>The record on disk before this run wrote anything, as read (the mac's <c>earlierRecord</c>), or null when there was none, it could not be read or it is not a record.</summary>
    internal SpecialFolderRenamer.RenameRecordNote? EarlierNote => SpecialFolderRenamer.ReadRenameRecord(_earlierRecord);

    // ---- Functions -------------------------------------------------------------------

    /// <summary>
    /// Written BEFORE the rename's step is made, when folders will move (the
    /// mac's <c>renameIsStarting</c>, #899 W8b-18a). It names every place this
    /// rename has moved: when the earlier record is of this same rename, the
    /// places it says an earlier run moved, then this run's moves. The places
    /// an earlier run may have moved without its record saying so, read
    /// before anything moves, are carried forward as <c>mayHaveMoved</c>,
    /// less anything in <c>moved</c>. Not written over a record that could not
    /// be read (#1037).
    /// </summary>
    internal void RenameIsStarting(IReadOnlyList<(string From, string To, int? Section)> moves, IReadOnlyList<int> sectionNumbers)
    {
        if (_earlierRecordCouldNotBeRead) return;
        var earlier = SpecialFolderRenamer.ReadRenameRecord(_earlierRecord);
        var moved = new List<string>();
        if (SpecialFolderRenamer.PlacesMoved(earlier, _oldName, _newName, _scope) is { } recorded)
        {
            foreach (string place in recorded)
                if (!SpecialFolderRenamer.HoldsThePlace(moved, place)) moved.Add(place);
        }
        foreach (var move in moves)
        {
            string place = SpecialFolderRenamer.PlaceInside(move.To, _courseDirectory);
            if (!SpecialFolderRenamer.HoldsThePlace(moved, place)) moved.Add(place);
        }
        var mayHaveMoved = new List<string>();
        foreach (string place in SpecialFolderRenamer.PlacesAnEarlierRunMayHaveMoved(
                     earlier, _oldName, _newName, _scope, _courseDirectory, sectionNumbers))
        {
            if (!SpecialFolderRenamer.HoldsThePlace(moved, place) && !SpecialFolderRenamer.HoldsThePlace(mayHaveMoved, place)) mayHaveMoved.Add(place);
        }
        SpecialFolderRenamer.RecordRenameStarting(_oldName, _newName, _scope, _courseDirectory, moved, mayHaveMoved);
        _thisRunWroteTheRecord = true;
    }

    /// <summary>Refused with nothing changed: the record as it was before this run.</summary>
    internal void NothingWasChanged()
    {
        if (!_thisRunWroteTheRecord) return;
        PutBackTheEarlierRecord(renameIsWhole: false);
        _thisRunWroteTheRecord = false;
    }

    /// <summary>The step is made, so this rename is whole.</summary>
    internal void RenameIsWhole()
    {
        var earlier = SpecialFolderRenamer.ReadRenameRecord(_earlierRecord);
        bool finishesTheRecordedRename = SpecialFolderRenamer.RecordNames(earlier, _oldName, _newName, _scope);
        bool recordsThisFolder = SpecialFolderRenamer.RecordNamesTheFolder(earlier, _oldName, _scope);
        bool oldNameIsGone = _thisRunWroteTheRecord || _changesTheSettings;
        if (finishesTheRecordedRename || (recordsThisFolder && oldNameIsGone)) RemoveTheRecord(renameIsWhole: true);
        else if (_thisRunWroteTheRecord) PutBackTheEarlierRecord(renameIsWhole: true);
        _thisRunWroteTheRecord = false;
    }

    /// <summary>The earlier run's bytes written back, or no record when there was none.</summary>
    private void PutBackTheEarlierRecord(bool renameIsWhole)
    {
        if (_earlierRecord is null)
        {
            RemoveTheRecord(renameIsWhole);
            return;
        }
        try { SpecialFolderRenamer.WriteRenameRecord(_courseDirectory, _earlierRecord); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { NoteNotTidied(error, renameIsWhole); }
    }

    private void RemoveTheRecord(bool renameIsWhole)
    {
        if (!File.Exists(SpecialFolderRenamer.RenameRecordPath(_courseDirectory))) return;
        try { SpecialFolderRenamer.RemoveRenameRecord(_courseDirectory); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { NoteNotTidied(error, renameIsWhole); }
    }

    private void NoteNotTidied(Exception error, bool renameIsWhole)
    {
        string course = Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(_courseDirectory)));
        Scripting.ActivityTrail.Note(Scripting.ActivityTrail.Event.FolderRenamed,
            SpecialFolderRenamer.RenameNoteNotTidiedLine(_oldName, _newName, course, renameIsWhole, error.Message));
    }
}
