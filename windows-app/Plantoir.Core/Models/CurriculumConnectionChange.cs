using System.Diagnostics;
using System.Text;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Assist;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>
/// A page of the course is there and cannot be read, though no other program
/// holds it (#1070): the whole change stops and nothing is changed. Its words
/// are the contract's own (<c>courseChange.message.wording.pageCouldNotBeRead</c>,
/// ruling 234.6), never another message's.
/// </summary>
internal sealed class CurriculumPageNotReadException(string page, string systemWords) : IOException(systemWords)
{
    /// <summary>The page, by its full path.</summary>
    internal string Page { get; } = page;
}

/// <summary>
/// A folder of the course whose pages the change would read cannot be opened
/// (#1070, ruling 238): the whole change stops and nothing is changed. Passed
/// over, its pages would keep the old form and nobody would be told. Its words
/// are <c>courseChange.message.wording.folderCouldNotBeOpened</c>.
/// </summary>
internal sealed class CurriculumFolderNotOpenedException(string folder, string systemWords) : IOException(systemWords)
{
    /// <summary>The folder, by its full path.</summary>
    internal string Folder { get; } = folder;
}

/// <summary>
/// Only some of the change was made and Plantoir could not put it back by
/// itself (#1070; page twenty-five's note, and ruling 240.1): what is said, with
/// Finish, Put Everything Back and Not Now
/// (<c>connectionForms.courseChange.leftPartWay</c>). Its own message is never shown.
/// </summary>
public sealed class CurriculumConnectionsLeftPartWayException(ChangeLeftPartWay left) : Exception("the change of the curriculum connections was left part way")
{
    public ChangeLeftPartWay Left { get; } = left;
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
    /// <exception cref="CurriculumConnectionsLeftPartWayException">This change stopped part way and could not be put back: what is said of it (<c>courseChange.leftPartWay</c>).</exception>
    /// <exception cref="ChangeOutsideUndoNotPutBackException">An EARLIER one stopped part way and cannot be put back yet: no page was read. The next
    /// opening, launch or press tries again.</exception>
    /// <exception cref="UndoStepLeftPartWayException">This change, when the step can no longer be found to be put back or finished.</exception>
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
            Made made = MakeTryingAgain(facts, chosen, patience, lists);
            ActivityTrail.Note(ActivityTrail.Event.SettingsSaved, TrailLine(facts.Code, chosen, made.PagesWritten));
            return (made, null);
        }
        catch (Exception error)
        {
            ActivityTrail.Note(ActivityTrail.Event.SettingsCouldNotBeSaved, StoppedTrailLine(facts.Code, chosen, error.Message));
            var change = new SaveThatStopped.Change.CurriculumConnections(chosen);
            if (ChangeLeftPartWay.For(error, change, facts.Noun) is { } left) throw new CurriculumConnectionsLeftPartWayException(left);
            if (SaveThatStopped.For(error, change, facts.Noun, facts.ShownCode, facts.WorkingFolder, programs) is not { } stopped) throw;
            return (null, stopped);
        }
    }

    /// <summary>
    /// Makes the whole change, again for a few seconds while a file is held
    /// (<c>undo.savesOfSeveralPages.retry</c>). Not
    /// <see cref="SavePatience.Make"/>, which puts back what was left part way
    /// with the course let go: here every putting back is
    /// <see cref="ChangeOutsideUndo.Make"/>'s, which holds the course and
    /// settles what an earlier try left before it plans again.
    /// </summary>
    private static Made MakeTryingAgain(Facts facts, CurriculumConnectionForm chosen, SavePatience patience, UndoLists? lists)
    {
        var since = Stopwatch.StartNew();
        bool ThereIsTime() => since.Elapsed < patience.TryFor;
        bool MayPass(UndoRefusal refusal) => SavePatience.MayPassByItself(refusal, facts.WorkingFolder);
        // Set while a try of this change is left part way, as far as is known.
        UndoStepLeftPartWayException? leftPartWay = null;
        while (true)
        {
            try { return ChangeOutsideUndo.Make(facts.Code, facts.WorkingFolder, ActionKey, step => Plan(facts, chosen, step), lists); }
            catch (UndoStepAnotherChangeException) when (leftPartWay is not null)
            {
                // Something began between two tries. The course is half changed, so it is that which is told.
                if (!ThereIsTime()) throw leftPartWay.AfterItsTries();
            }
            catch (UndoStepRefusedException refused) when (refused is not UndoStepAnotherChangeException && MayPass(refused.Refusal) && ThereIsTime())
            {
                leftPartWay = null;
            }
            catch (IOException notRead) when (notRead is CurriculumFolderNotOpenedException or CurriculumPageNotReadException && ThereIsTime())
            {
                // Met while planning, once anything left part way was put back.
                leftPartWay = null;
            }
            // Tried once more at least. Another program's version of a page is left for the teacher to be told of.
            catch (UndoStepLeftPartWayException partWay) when (partWay.Left is { MayBePutBackSilently: true } && (leftPartWay is null || ThereIsTime()))
            {
                leftPartWay = partWay;
            }
            catch (ChangeOutsideUndoNotPutBackException earlier) when (earlier.Refusal is { } refusal && MayPass(refusal) && ThereIsTime()) { }
            // A try of this very change is what cannot be put back: the course is half changed by it.
            catch (ChangeOutsideUndoNotPutBackException) when (leftPartWay is not null) { throw leftPartWay.AfterItsTries(); }
            Thread.Sleep(patience.Between);   // timed: the pace of tries at a page another program holds
        }
    }

    /// <summary>
    /// Reads every page of the course and plans each one the rewrite changes,
    /// then the setting. A class page is left as it is, and so is a page that
    /// is not UTF-8. A folder that cannot be opened stops it. The class folders are the file's own, read with the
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
        foreach (string page in PagePaths.MarkdownPages(facts.CourseFolder, descendsIntoLinks: false,
                     folderNotOpened: (folder, systemWords) => throw new CurriculumFolderNotOpenedException(folder, systemWords)))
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
    internal static byte[]? Rewritten(byte[] read, CurriculumConnectionForm chosen)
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
