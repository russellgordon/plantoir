using System.Text;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Assist;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>
/// A page of the course is there and cannot be read, though no other program
/// holds it (#1070): the whole change stops and nothing is changed. What a
/// teacher reads of it is not ruled yet (<c>connectionForms.owed</c>,
/// <c>aPageThatCannotBeRead</c>), so it is thrown, naming the page, and never
/// said in another message's words.
/// </summary>
internal sealed class CurriculumPageNotReadException(string page, string systemWords) : IOException(systemWords)
{
    /// <summary>The page, by its full path.</summary>
    internal string Page { get; } = page;
}

/// <summary>
/// Changes the form of a whole course's Curriculum connections (#1070, rulings
/// 93, 107 and 231; <c>shared-rules.json</c> →
/// <c>curriculumRules.connectionForms.courseChange</c>): every page with a
/// connection and <c>curriculum_connections</c>, or nothing. Outside Undo, made
/// by <see cref="ChangeOutsideUndo"/>: the way back is the other button.
/// </summary>
internal static class CurriculumConnectionChange
{
    // ---- Types -----------------------------------------------------------------------

    /// <summary>What the change needs of the course, copied out of it on the caller's thread.</summary>
    private sealed record Facts(string Code, string ShownCode, string CourseFolder, string SettingsFile, string WorkingFolder, ClassNoun Noun);

    private sealed record Made(CourseConfiguration.PlannedRecord Settings, int PagesWritten);

    // ---- Stored properties -----------------------------------------------------------

    /// <summary>The change's own name on its list, which no menu reads.</summary>
    internal const string ActionKey = "changeCurriculumConnections";

    private const string SettingsKey = "curriculum_connections";

    /// <summary>Keeps a page's byte-order mark as a character of its text, so it is written back; refuses a page that is not UTF-8.</summary>
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    // ---- Functions -------------------------------------------------------------------

    /// <summary>
    /// Makes the change off the caller's thread. Null once it is made, and
    /// <paramref name="course"/>'s own copy of the settings then has the form;
    /// otherwise what to tell the teacher, and nothing was changed. Call it on
    /// the thread the course belongs to.
    /// </summary>
    /// <param name="lists">This process's lists by default; a test's own in a test.</param>
    /// <param name="programs">Who holds a file; Windows' own answer when null.</param>
    /// <exception cref="CurriculumPageNotReadException">A page cannot be read though no program holds it: nothing was changed.</exception>
    /// <exception cref="UndoStepLeftPartWayException">It stopped part way and could not be put back yet: the next opening, launch or press puts it back.</exception>
    /// <exception cref="ChangeOutsideUndoNotPutBackException">The same of an earlier change, with no file named.</exception>
    internal static async Task<SaveThatStopped?> MakeAsync(Course course, CurriculumConnectionForm chosen, SavePatience? patience = null,
                                                           UndoLists? lists = null, IProgramUsingAFile? programs = null)
    {
        string workingFolder = HowITeachSettingsRow.WorkingFolderOf(course.DirectoryPath) ?? throw new DirectoryNotFoundException(course.DirectoryPath);
        var facts = new Facts(course.Code, ReferenceCourse.ShownCode(course), course.DirectoryPath, course.ConfigFilePath,
                              workingFolder, course.Configuration.ClassNoun);
        (Made? made, SaveThatStopped? stopped) =
            await Task.Run(() => MakeOrSayWhyNot(facts, chosen, patience ?? SavePatience.AFewSeconds, lists, programs));
        if (made is not null) course.Configuration.FinishRecord(made.Settings, values => WithTheForm(values, chosen), course.ConfigFilePath);
        return stopped;
    }

    private static (Made? Made, SaveThatStopped? Stopped) MakeOrSayWhyNot(Facts facts, CurriculumConnectionForm chosen, SavePatience patience,
                                                                        UndoLists? lists, IProgramUsingAFile? programs)
    {
        try
        {
            Made? made = null;
            patience.Make(() => made = MakeOnce(facts, chosen, lists), facts.WorkingFolder);
            ActivityTrail.Note(ActivityTrail.Event.SettingsSaved, TrailLine(facts.Code, chosen, made!.PagesWritten));
            return (made, null);
        }
        catch (Exception error)
        {
            ActivityTrail.Note(ActivityTrail.Event.SettingsCouldNotBeSaved, StoppedTrailLine(facts.Code, chosen, error.Message));
            var change = new SaveThatStopped.Change.CurriculumConnections(chosen);
            if (SaveThatStopped.For(error, change, facts.Noun, facts.ShownCode, facts.WorkingFolder, programs) is not { } stopped) throw;
            return (null, stopped);
        }
    }

    private static Made MakeOnce(Facts facts, CurriculumConnectionForm chosen, UndoLists? lists)
    {
        try { return ChangeOutsideUndo.Make(facts.Code, facts.WorkingFolder, ActionKey, step => Plan(facts, chosen, step), lists); }
        catch (ChangeOutsideUndoNotPutBackException earlier) when (earlier.Refusal is { Path: not null } refusal)
        {
            // The file that keeps an earlier change from being put back stops
            // this one: asked again for a moment, then named, as any other.
            throw new UndoStepRefusedException(refusal, earlier.Message);
        }
    }

    /// <summary>
    /// Reads every page of the course and plans each one the rewrite changes,
    /// then the setting. A class page is left as it is, and so is a page that
    /// is not UTF-8. The class folders are the file's own, read with the
    /// setting, so nothing here touches the window's copy.
    /// </summary>
    private static Made Plan(Facts facts, CurriculumConnectionForm chosen, UndoActionStep step)
    {
        HeldFiles.FileBytes settings = CourseConfiguration.ReadBytes(facts.SettingsFile);
        if (settings.Outcome == HeldFiles.ReadOutcome.NotThere) throw new FileNotFoundException("the course's settings file is not there any more");
        if (settings.Data is not { } settingsRead) throw step.CouldNotReadNow(facts.SettingsFile);
        CourseConfiguration asItIs = CourseConfiguration.FromBytes(settingsRead);
        IReadOnlyList<string> classFolders = ClassFolderRule.Names(asItIs.ClassFolder, asItIs.PerSectionFolders);

        int pagesWritten = 0;
        foreach (string page in PagePaths.MarkdownPages(facts.CourseFolder, descendsIntoLinks: false))
        {
            if (ClassFolderRule.IsClassPage(Path.GetRelativePath(facts.CourseFolder, page), classFolders)) continue;
            HeldFiles.FileBytes read = HeldFiles.ReadBytes(page);
            if (read.Outcome == HeldFiles.ReadOutcome.NotThere) continue;
            if (read.SystemWords is { } systemWords) throw new CurriculumPageNotReadException(page, systemWords);
            // No bytes and no words of the system's: another program holds it.
            if (read.Data is not { } before) throw step.CouldNotReadNow(page);
            if (Rewritten(before, chosen) is not { } after) continue;
            step.WriteBytes(page, after, plannedFrom: before);
            pagesWritten++;
        }
        return new Made(asItIs.PlanRecordOnDisk(values => WithTheForm(values, chosen), facts.SettingsFile, settingsRead, step), pagesWritten);
    }

    /// <summary>The page's bytes in the chosen form; null when it is in it already, has no connection, or is not UTF-8.</summary>
    private static byte[]? Rewritten(byte[] read, CurriculumConnectionForm chosen)
    {
        string text;
        try { text = StrictUtf8.GetString(read); }
        catch (DecoderFallbackException) { return null; }
        string rewritten = chosen.AppliedToATeachersPage(text);
        return rewritten == text ? null : StrictUtf8.GetBytes(rewritten);
    }

    /// <summary>A copy of the settings with the form in it. <c>listed</c> is recorded too, never left out.</summary>
    private static JObject WithTheForm(JObject values, CurriculumConnectionForm chosen)
    {
        var changed = (JObject)values.DeepClone();
        changed[SettingsKey] = chosen.Stored();
        return changed;
    }

    /// <summary>The support log's line for a change made: the course, the form and how many pages, never which.</summary>
    internal static string TrailLine(string courseCode, CurriculumConnectionForm chosen, int pagesWritten) =>
        $"saved the settings for {courseCode}; changed: {SettingsKey} to {chosen.Stored()}, with {pagesWritten} {(pagesWritten == 1 ? "page" : "pages")} rewritten";

    /// <summary>The support log's line for a change that stopped.</summary>
    internal static string StoppedTrailLine(string courseCode, CurriculumConnectionForm chosen, string reason) =>
        $"could not save the settings for {courseCode} ({SettingsKey} to {chosen.Stored()}) — {reason}";
}
