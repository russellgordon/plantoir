using System.Text.Json.Nodes;
using Plantoir.Core.Models;

namespace Plantoir.Core.Undo;

/// <summary>
/// #949 E1 (the mac's u7-13, u7-14 and M2): what Edit ▸ Undo or Edit ▸ Redo
/// shows, as judged off the UI thread from the front window's list and the
/// head step's own checks. The course in brackets is not decided here: it is
/// decided when the menu opens, from the front window as it is then
/// (<see cref="Shown"/>).
/// </summary>
internal sealed record UndoMenuJudged
{
    // ---- Stored properties ---------------------------------------------------------

    internal required bool Backward { get; init; }

    internal required bool IsEnabled { get; init; }

    /// <summary>The name after "Undo " or "Redo "; null: plain.</summary>
    internal string? Name { get; init; }

    /// <summary>The step the title names; null: none named, so nothing moves.</summary>
    internal long? Seq { get; init; }

    internal string? WorkingFolder { get; init; }

    internal string? Course { get; init; }

    internal long? Section { get; init; }

    /// <summary>Every lease an Undo or Redo of the step takes, all or none (#949 E2, #1127); empty: none.</summary>
    internal IReadOnlyList<UndoStepLease> Leases { get; init; } = Array.Empty<UndoStepLease>();

    /// <summary>The course folders a step with no course removes, by name, which its Undo brings back (#1127); empty for any other step.</summary>
    internal IReadOnlyList<string> CoursesRemoved { get; init; } = Array.Empty<string>();

    /// <summary>Greyed because something else holds the step's lease (the mac's <c>heldElsewhere</c>): the title still names the step.</summary>
    internal bool IsHeldElsewhere { get; init; }

    /// <summary>#1071 D5a: the one line under a greyed Undo Deploy or Redo Deploy (<c>undo.deployStep.greyed</c>); null for every other answer (ruling 10's plain grey and round 4's titled grey keep none).</summary>
    internal string? Reason { get; init; }

    /// <summary>#1240: why it is greyed, for the support log only, never shown; null: enabled, or the list has never had a line.</summary>
    internal string? WhyGreyed { get; init; }

    /// <summary>#1240: greyed because something could not be read or reached at that moment, which is not "nothing to undo": the list is looked at once more.</summary>
    internal bool MayBeAFailedLook { get; init; }

    // ---- Functions -------------------------------------------------------------------

    /// <summary>Greyed and plain (ruling 10: "Do not name the step or say why").</summary>
    internal static UndoMenuJudged GreyedPlain(bool backward, string? why = null, bool mayBeAFailedLook = false) =>
        new() { Backward = backward, IsEnabled = false, WhyGreyed = why, MayBeAFailedLook = mayBeAFailedLook };

    /// <summary>The step named, enabled or greyed, the class word the course's own.</summary>
    internal static UndoMenuJudged Titled(bool backward, UndoStep step, bool isEnabled, ClassNoun noun, string? root = null) => new()
    {
        Leases = UndoStepLease.Of(step, root),
        CoursesRemoved = UndoStepLease.CoursesRemoved(step),
        Backward = backward,
        IsEnabled = isEnabled,
        Name = UndoMenuTitles.Name(step.ActionKey, noun),
        Seq = step.Seq,
        WorkingFolder = root is { Length: > 0 } ? root : step.WorkingFolder?.PathAtTheTime,   // #949 E8: the folder as reached
        Course = step.Course,
        Section = step.Section,
    };

    /// <summary>
    /// The item as the menu shows it when it opens: "Undo " and the name, then
    /// " (CODE)" when the step is in another course or folder than the front
    /// window's, or no window is in front (ruling 11); plain for no name.
    /// </summary>
    internal UndoMenuItem Shown(UndoMenuFront front)
    {
        string word = UndoMenuTitles.Word(Backward);
        if (Name is null) return new UndoMenuItem(word, IsEnabled, IsEnabled ? Seq : null, Reason);
        string title = word + " " + Name;
        if (Course is not null && !front.Shows(WorkingFolder, Course)) title += " (" + Course + ")";
        return new UndoMenuItem(title, IsEnabled, IsEnabled ? Seq : null, Reason);
    }
}

/// <summary>Both items' answers, judged together.</summary>
internal sealed record UndoMenuJudgedAnswers(UndoMenuJudged Undo, UndoMenuJudged Redo)
{
    /// <summary>Nothing judged yet.</summary>
    internal static UndoMenuJudgedAnswers BothGreyed => new(UndoMenuJudged.GreyedPlain(true), UndoMenuJudged.GreyedPlain(false));

    /// <summary>#1240: whether either answer may be a look that failed.</summary>
    internal bool MayBeAFailedLook => Undo.MayBeAFailedLook || Redo.MayBeAFailedLook;

    /// <summary>#1240: both greyed because the look itself met <paramref name="error"/> (its kind only: its message can carry a path).</summary>
    internal static UndoMenuJudgedAnswers TheLookFailed(Exception error)
    {
        string why = "the list could not be read: " + Plantoir.Core.Scripting.ActivityTrail.ErrorKind(error);
        if (error is UndoJournalException journal) why += " " + journal.Failure;
        return new UndoMenuJudgedAnswers(UndoMenuJudged.GreyedPlain(true, why, mayBeAFailedLook: true),
                                         UndoMenuJudged.GreyedPlain(false, why, mayBeAFailedLook: true));
    }
}

/// <summary>One item as shown: its title, greyed or not, the step a choice moves, and the line saying why it is greyed (#1071 D5a; null: none).</summary>
internal sealed record UndoMenuItem(string Title, bool IsEnabled, long? Seq, string? Reason = null);

/// <summary>What the front window shows: its working folder and course (both null: no window in front).</summary>
internal sealed record UndoMenuFront(string? WorkingFolder, string? Course)
{
    // ---- Functions -------------------------------------------------------------------

    /// <summary>Whether this front window shows that course of that folder (the folders compared as full paths, case ignored).</summary>
    internal bool Shows(string? folder, string course)
    {
        if (WorkingFolder is null || Course is null) return false;
        if (!string.Equals(Course, course, StringComparison.Ordinal)) return false;
        if (folder is null) return true;
        return string.Equals(Canonical(WorkingFolder), Canonical(folder), StringComparison.OrdinalIgnoreCase);
    }

    private static string Canonical(string path)
    {
        try { return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)); }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException) { return path; }
    }
}

/// <summary>
/// The one table of what Edit ▸ Undo and Redo are called, by the step's action
/// key (<c>undo.menuTitleCases</c>, letter for letter). A key with no row is
/// plain.
/// </summary>
internal static class UndoMenuTitles
{
    // ---- Stored properties ---------------------------------------------------------

    private static readonly Dictionary<string, string?> Names = new(StringComparer.Ordinal)
    {
        ["newCourse"] = "New Course",
        ["installExampleCourse"] = "Install Example Course",
        ["keepACopyForReference"] = "Keep a Copy for Reference",
        ["importForReference"] = "Import for Reference",
        ["replaceReferenceCourse"] = "Replace Reference Course",
        ["newReferenceGroup"] = "New Group",
        ["renameReferenceGroup"] = "Rename Group",
        ["moveToReferenceGroup"] = "Move to Group",
        ["removeReferenceGroup"] = "Remove Group",
        ["startReferenceGroupsAgain"] = "Start the Groups Again",
        ["addSection"] = "Add Section",
        ["copyAPage"] = "Copy a Page",
        ["renameUnitWord"] = "Rename Unit Word",
        ["renameCourse"] = "Rename Course",
        ["preview"] = "Preview",
        ["changeSetting"] = null,
        ["deleteBackup"] = "Delete Backup",
        ["deleteArchive"] = "Delete Archive",
        ["publishPages"] = "Publish Pages",
        ["hidePages"] = "Hide Pages",
        ["publishClassForADate"] = "Publish Class for a Date",
        ["addNextClass"] = "Add Class",
        ["addNextClassInANewUnit"] = "Add Class",
        ["duplicateAsTheNextClass"] = "Add Class",
        ["addClasses"] = "Add Classes",
        ["duplicateClass"] = "Add Class",
        ["reDateClasses"] = "Re-date Classes",
        ["makeRoomForClasses"] = "Make Room for Classes",
        ["rollOver"] = "Roll Over",
        ["getReadyForTheStartOfTheYear"] = "Get Ready",
        ["scheduleDeploy"] = "Schedule Deploy",
        ["changeDeployTime"] = "Change Deploy Time",
        ["cancelScheduledDeploy"] = "Remove Scheduled Deploy",
        ["deploySection"] = "Deploy",
        ["setSchoolYear"] = "Set School Year",
        ["saveCourseSettings"] = "Save Course Settings",
        ["restoreFromBackup"] = "Restore from Backup",
        ["restoreSectionInTheAssistant"] = "Restore Section",
        ["restoreFromArchive"] = "Restore from Archive",
        ["removeCourse"] = "Remove Course",
        ["removeSection"] = "Remove Section",
        ["rememberTimetable"] = "Remember These Dates",
        ["addCurriculumMentions"] = "Add Curriculum Connections",
        ["writeHowITeach"] = "How I Teach Page",
        ["startHowITeachPage"] = "How I Teach Page",
        ["showTodaysClassOnTheFrontPage"] = "Show Today's Class",
        ["notTodayOnTheFrontPage"] = "Keep Front Page",
        ["answerTheLinksChecklist"] = "Publish Pages That Links Lead To",
        ["dismissHiddenPagesLine"] = "Dismiss",
        ["keepClassesDatedLater"] = "Keep Later Classes",
        ["addFolder"] = "Add Folder",
        ["renameFolder"] = "Rename Folder",
        ["addFigureAddOns"] = "Add Figure Add-Ons",
        ["repairSiteHealth"] = "Repair",
    };

    // ---- Functions -------------------------------------------------------------------

    /// <summary>"Undo" or "Redo".</summary>
    internal static string Word(bool backward) => backward ? "Undo" : "Redo";

    /// <summary>
    /// The name after the word; null: plain. Every name with Class or Classes
    /// in it follows the course's own word (Round 20 number 3: "Undo Add
    /// Meeting"). One section put back from a backup shares the whole
    /// restore's key, so its name (Round 20).
    /// </summary>
    internal static string? Name(string? actionKey, ClassNoun noun)
    {
        if (actionKey is null) return null;
        if (!Names.TryGetValue(actionKey, out string? name) || name is null) return null;
        if (noun == ClassNoun.Meeting)
        {
            string plural = name.Replace("Classes", "Meetings", StringComparison.Ordinal);
            return plural.Replace("Class", "Meeting", StringComparison.Ordinal);
        }
        return name;
    }

    /// <summary>The title the front window's own course shows for a step: "Undo " and its name, or plain.</summary>
    internal static string Title(bool backward, string? actionKey, ClassNoun noun)
    {
        string? name = Name(actionKey, noun);
        return name is null ? Word(backward) : Word(backward) + " " + name;
    }

    /// <summary>The course's own class word, from its <c>course_config.json</c>; class when it cannot be read.</summary>
    internal static ClassNoun NounOf(string? root, string? course)
    {
        if (root is null || course is null) return ClassNoun.Class;
        try
        {
            string settings = Path.Combine(root, "courses", course, "course_config.json");
            if (!File.Exists(settings)) return ClassNoun.Class;
            JsonNode? node = JsonNode.Parse(new StreamReader(new MemoryStream(CourseConfiguration.ReadBytes(settings).Data ?? Array.Empty<byte>())).ReadToEnd());
            return ClassPageSchemes.NounReading(node?["class_noun"]?.GetValue<string>());
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException or FormatException)
        {
            return ClassNoun.Class;
        }
    }
}

/// <summary>
/// The menu's judging, off the UI thread (<see cref="ThreadSeam"/> records
/// which thread it ran on): the front window's list is read and the head step
/// checked as the move would check it, writing nothing.
/// </summary>
internal static class UndoMenuReading
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary>A test's seam: called with the managed thread id each time an answer is judged.</summary>
    internal static Action<int>? ThreadSeam { get; set; }

    // ---- Functions -------------------------------------------------------------------

    /// <summary>The list a front window's menu reads (Round 24): the front folder's, or the no-folder list.</summary>
    internal static UndoForThisProcess ListOfTheFront(UndoLists lists, string? frontWorkingFolder) =>
        lists.ForWorkingFolder(frontWorkingFolder);

    /// <summary>Both answers for one list, run on the thread pool, never the caller's.</summary>
    internal static Task<UndoMenuJudgedAnswers> JudgeOffTheUiThread(Func<UndoDoor> door, UndoDeployFacts? deployFacts = null) =>
        Task.Run(() => Judge(door(), deployFacts));

    /// <summary>
    /// #949 E2 (the mac's <c>heldElsewhere</c>): an enabled answer whose
    /// step's lease (any of them, #1127) something else holds is greyed, its title still naming
    /// the step; any other answer as judged. A deploy greyed with its reason
    /// (#1071 D5a) whose lease is held is greyed as held, with no line, as
    /// the mac's <c>heldElsewhere</c> comes before its deploy greying.
    /// </summary>
    internal static UndoMenuJudged WithHolds(UndoMenuJudged judged, UndoHoldsInThisCopy holds)
    {
        if (judged.Reason is not null && judged.Leases.Count > 0)
            return UndoLeaseCheck.IsAnyHeld(judged.Leases, holds) ? judged with { Reason = null, IsHeldElsewhere = true, WhyGreyed = HeldElsewhere } : judged;
        if (!judged.IsEnabled || !UndoLeaseCheck.IsAnyHeld(judged.Leases, holds)) return judged;
        return judged with { IsEnabled = false, IsHeldElsewhere = true, WhyGreyed = HeldElsewhere };
    }

    private const string HeldElsewhere = "something else is using what the step changed";

    /// <summary>Both answers, on the calling thread.</summary>
    internal static UndoMenuJudgedAnswers Judge(UndoDoor door, UndoDeployFacts? deployFacts = null)
    {
        ThreadSeam?.Invoke(Environment.CurrentManagedThreadId);
        try
        {
            // What this copy holds is read once, after the list (#949 E2).
            UndoMenuJudged undo = door.JudgeForTheMenu(backward: true, deployFacts);
            UndoMenuJudged redo = door.JudgeForTheMenu(backward: false, deployFacts);
            UndoHoldsInThisCopy holds = UndoHoldsInThisCopy.Now();
            return new UndoMenuJudgedAnswers(WithHolds(undo, holds), WithHolds(redo, holds));
        }
        catch (Exception error) when (error is UndoJournalException or UndoListUnreadableException or IOException or UnauthorizedAccessException)
        {
            return UndoMenuJudgedAnswers.TheLookFailed(error);
        }
    }
}

internal sealed partial class UndoDoor
{
    // ---- Functions -------------------------------------------------------------------

    /// <summary>
    /// One item's answer, by the move's own checks in its order, writing
    /// nothing and taking no lock (the mac's <c>UndoMenuReading.judge</c>).
    /// Greyed plain: nothing, not available, under way, not readable, a folder
    /// not reached. Greyed and named: a page changed since (round 4).
    /// Otherwise enabled and named; a refusal the move would give for a file
    /// in use is the move's to say. #1071 D5a: a deploy that would be enabled
    /// is greyed, still named, with its one line when the facts known now
    /// stop it (<see cref="UndoDeployGreying"/>); with no facts given, none do.
    /// </summary>
    internal UndoMenuJudged JudgeForTheMenu(bool backward, UndoDeployFacts? deployFacts = null)
    {
        UndoReading reading = _journal.Read();
        // A step this process left part way by a refused Undo or Redo stays
        // live, as its alert says ("choose Edit > Redo again"): choosing it
        // has recovery settle it first (#1071, D4a2 fix C). A step another
        // live process holds is never one: only this process's own id is noted.
        UndoOffered offered = _journal.Offer(reading, GivenUpOnHere);
        UndoAnswer answer = backward ? offered.Undo : offered.Redo;
        if (answer.Kind != UndoAnswerKind.Step || answer.Step is not { } record) return GreyedWithNoStep(backward, reading, answer.Kind);
        UndoStep step = record.Step;
        // #1240: each plain grey says why to the support log, and whether it may be a look that failed.
        UndoMenuJudged Plain(string why, bool mayBeAFailedLook = false) =>
            UndoMenuJudged.GreyedPlain(backward, $"step {step.Seq}: {why}", mayBeAFailedLook);
        if (!step.Readable) return Plain("this version cannot read it");
        if (RootOf(step) is not { } root) return Plain("its working folder was not reached", mayBeAFailedLook: true);
        foreach (UndoOp op in step.Ops)
        {
            if (op.Kind == UndoOp.Recompute && !CanRederive(op)) return Plain("it cannot be worked out again");
        }
        // #949 S1: a zip gone or changed greys the item in either direction,
        // judged by its identity alone where this way reads it (S3); never opened here.
        UndoHeldByAnswer zips = UndoHeldByZip.AnswerFor(step, root, backward);
        if (zips != UndoHeldByAnswer.Available) return Plain($"the zip that holds its files: {zips}", zips == UndoHeldByAnswer.CannotTellNow);
        if (!UndoReplaceContents.IsAvailable(step, root, backward, out bool couldNotTell))
            return Plain(couldNotTell ? "the course's contents or their zip could not be read" : "the course's contents or their zip are not as it left them", couldNotTell);
        UndoCheck.PlanResult plan = UndoCheck.Plan(step.Ops, backward, relative => UndoCurrent.Read(FullPath(root, relative)),
                                                   _journal.Blob, () => _journal.CanReach(step), new UndoWholeReads(root, _places),
                                                   keptOriginal: UndoRecovery.KeptOriginal(step, root, _ => { }),
                                                   keptOriginalUsed: _ => { }, ownSeq: step.Seq, leavesApart: true);
        if (plan is UndoCheck.PlanResult.NotReadable) return Plain("one of its changes cannot be read by this version");
        if (plan is UndoCheck.PlanResult.FolderCannotBeReached) return Plain("its working folder was not reached", mayBeAFailedLook: true);
        ClassNoun noun = UndoMenuTitles.NounOf(root, step.Course);
        if (plan is not UndoCheck.PlanResult.Ready && RefusalOf(plan).Kind == UndoRefusalKind.ChangedSince)
            return UndoMenuJudged.Titled(backward, step, isEnabled: false, noun, root) with { WhyGreyed = $"step {step.Seq}: something it changed was changed since" };
        // A website kept on this PC that is gone cannot be sent again (#669,
        // githubPages.undoDeploy.greyedWhenTheKeptCopyIsGone).
        if (UndoKeptWebsiteCheck.AKeptWebsiteIsGone(step, backward, root))
            return UndoMenuJudged.Titled(backward, step, isEnabled: false, noun, root) with { WhyGreyed = $"step {step.Seq}: the website kept for it is gone" };
        // Known beforehand (#1071 D5a): a web-host leg that cannot be moved greys it, titled, with its line.
        if (UndoDeployGreying.Reason(step, backward, deployFacts ?? UndoDeployFacts.KnowsNothing, root) is { } reason)
            return UndoMenuJudged.Titled(backward, step, isEnabled: false, noun, root) with { Reason = reason, WhyGreyed = $"step {step.Seq}: a deploy that cannot be moved now" };
        return UndoMenuJudged.Titled(backward, step, isEnabled: true, noun, root);
    }

    /// <summary>
    /// #1240: greyed with no step to name, saying which of the list's answers
    /// it was. A list that could not be read, or a step whose folder was not
    /// reached, may be a look that failed; nothing to undo and a change under
    /// way are answers.
    /// </summary>
    private static UndoMenuJudged GreyedWithNoStep(bool backward, UndoReading reading, UndoAnswerKind kind)
    {
        if (!reading.IsFresh) return UndoMenuJudged.GreyedPlain(backward, "the list could not be read whole", mayBeAFailedLook: true);
        if (reading.SegmentsOnDisk.Count == 0) return UndoMenuJudged.GreyedPlain(backward);
        return kind switch
        {
            UndoAnswerKind.Nothing => UndoMenuJudged.GreyedPlain(backward, "the list was read and has no step to move"),
            UndoAnswerKind.AnotherChangeIsUnderWay => UndoMenuJudged.GreyedPlain(backward, "a change is under way"),
            _ => UndoMenuJudged.GreyedPlain(backward, "the newest step's working folder was not reached, or this version cannot read it", mayBeAFailedLook: true),
        };
    }

    /// <summary>Whether a step in flight is one this process gave up on (<see cref="UndoRecovery.AbandonedKeyOf"/>).</summary>
    private bool GivenUpOnHere(UndoFoldedStep record) => GivenUpOnBy(_journal, record, OwnPid);

    /// <summary>Whether a step in flight in <paramref name="journal"/> is one process <paramref name="pid"/> gave up on: the menu's rule, shared with D5b's asking (<see cref="UndoRedoChangedSince.Candidate"/>).</summary>
    internal static bool GivenUpOnBy(UndoJournal journal, UndoFoldedStep record, long pid) =>
        record.State is UndoStepState.Undoing or UndoStepState.Redoing
        && record.Process?.Pid == pid
        && journal.Memory.IsAbandoned(UndoRecovery.AbandonedKeyOf(journal, record.Seq, record.State, pid));

    /// <summary>Undoes the step the Edit menu named; another step newest now: <see cref="UndoOutcomeKind.AnotherChangeIsUnderWay"/>, nothing moved.</summary>
    internal UndoOutcome Undo(long namedSeq) => Move(backward: true, namedSeq);

    /// <summary>Redoes the step the Edit menu named, by the same rule.</summary>
    internal UndoOutcome Redo(long namedSeq) => Move(backward: false, namedSeq);
}
