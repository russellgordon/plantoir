using System;
using System.IO;
using System.Linq;
using System.Text;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Assist;

/// <summary>
/// The How I Teach page from the outside door (#340, mac #209): the three
/// MCP-only tools' half that touches the disk. A port of the mac's
/// <c>AssistToolRunner.readHowITeach</c> / <c>planWriteHowITeach</c> /
/// <c>writeHowITeach</c>; <c>contracts/shared-rules.json</c> â†’
/// <c>howITeachPage</c> is the rule both are held to.
/// </summary>
public sealed partial class AssistWorkspace
{
    /// <summary>Set by Plantoir's own window when it starts this server (<see cref="ServesTheLocalWindow"/>).</summary>
    public const string LocalWindowVariable = "PLANTOIR_LOCAL_WINDOW";

    /// <summary>
    /// The course an outside door was opened FROM, set by BOTH doors (bundle A
    /// fix round, ruling 3; the Codex door since #468): the Claude door in its
    /// configuration's <c>env</c>, the Codex door as a fifth
    /// <c>-c mcp_servers.plantoir.env.</c> override. The
    /// server takes an <c>assist</c> lease on it WITHOUT locking to it: the
    /// door still reaches every course in the folder (#430, argv stays
    /// folder-only), and the course it was opened from keeps the protections
    /// 1.4.2 had — its conversation backup (#283), the second-session guard,
    /// and the hold on structural work. Never a lock, never read as one.
    /// </summary>
    public const string DoorCourseVariable = "PLANTOIR_DOOR_COURSE";

    /// <summary>
    /// Which door started the server (<c>app-rules.json</c> →
    /// <c>outsideAgents.doorAssistantVariable</c>, mac #783): each door writes
    /// its own agent key (<c>claude</c>, <c>codex</c>, <c>copilot</c>) beside
    /// <see cref="DoorCourseVariable"/> in its server's environment, as each
    /// agent's <c>serverEnvironment</c> says. <c>plantoir-mcp</c> reads it once,
    /// at its start, and <see cref="HoldForTheConversation"/> writes it on the
    /// hold, so other programs' busy sentences can name the assistant.
    /// </summary>
    public const string DoorAssistantVariable = "PLANTOIR_DOOR_ASSISTANT";

    /// <summary>
    /// The trail's line when a DOOR's server takes its assist lease (#468,
    /// <c>activityTrail.mustRecord</c> → "outside session held a course"): the
    /// course and the assistant, named as the busy sentences name it
    /// (<see cref="OutsideAssistantNaming.Named"/>), and nothing else.
    /// </summary>
    public static string HoldingTrailLine(string courseCode, string assistant) =>
        $"a {assistant} session started from Plantoir is holding {courseCode} while it is open";

    /// <summary>
    /// Whether a server writes <see cref="HoldingTrailLine"/>: only when it
    /// holds a course AND serves a door. This app's own window's server holds
    /// the course it is locked to as well, and must never be written up as an
    /// outside session (#468). <see cref="HoldForTheConversation"/> asks this.
    /// </summary>
    public static bool NotesAnOutsideHold(string? heldCourse, bool servesTheLocalWindow) =>
        heldCourse is not null && !servesTheLocalWindow;

    /// <summary>
    /// The course this server should hold an <c>assist</c> lease on: the one
    /// it is locked to, else the door's course when that course exists here
    /// (<c>doorCourseHold.courseToHold</c>: trimmed, matched without regard to
    /// case, answered as the folder spells it, never a refusal).
    /// </summary>
    public string? CourseToHoldForTheConversation(string? doorCourse)
    {
        if (LockedCourse is { } locked) return locked;
        if (string.IsNullOrWhiteSpace(doorCourse)) return null;
        try { return Course(doorCourse.Trim()).Code; }
        catch (AssistRefusal) { return null; }
    }

    /// <summary>
    /// Takes this server's <c>assist</c> lease for the whole conversation, on
    /// <see cref="CourseToHoldForTheConversation"/>, with the door's key as its
    /// fifth line, and says so on the trail when a door's server takes it
    /// (<see cref="NotesAnOutsideHold"/>). Null when there is no course to
    /// hold. The mac's <c>AssistMCPServer.holdTheDoorsCourse</c>.
    /// </summary>
    /// <param name="doorCourse">The value of <see cref="DoorCourseVariable"/>.</param>
    /// <param name="doorAssistant">The value of <see cref="DoorAssistantVariable"/>.</param>
    public WorkLease.Held? HoldForTheConversation(string? doorCourse, string? doorAssistant)
    {
        if (CourseToHoldForTheConversation(doorCourse) is not { } held) return null;
        WorkLease.Held lease = WorkLease.Take(FolderPath, held, WorkLease.Assisting, assistant: doorAssistant);
        if (NotesAnOutsideHold(held, ServesTheLocalWindow))
            ActivityTrail.Note(ActivityTrail.Event.OutsideSessionHeldACourse,
                HoldingTrailLine(held, OutsideAssistantNaming.Named(new[] { doorAssistant })));
        return lease;
    }

    /// <summary>
    /// Set by Plantoir's own window when it starts a server for the Section
    /// menu's functions (#489): <c>menu</c>. Read by <c>plantoir-mcp</c> into
    /// <see cref="Surface"/>; with no value the server is the assistant's
    /// (<see cref="LocalWindowVariable"/>) or an outside door's.
    /// </summary>
    public const string SurfaceVariable = "PLANTOIR_SURFACE";

    /// <summary>
    /// Who this server answers (#489): an outside door, Plantoir's own
    /// assistant window, or the Section menu. Replaces the bool
    /// <c>ServesTheLocalWindow</c> was, which could not tell the last two
    /// apart; that name stays as the question most callers ask.
    /// </summary>
    public AssistSurface Surface { get; init; } = AssistSurface.Outside;

    /// <summary>
    /// Whether this server answers Plantoir's own app — its assistant window
    /// or its Section menu — rather than an outside door. The menu is the
    /// window everywhere except its voice, its backups and its claim
    /// (<see cref="SpeaksFromTheMenu"/>). list_courses' How I Teach line, the
    /// reference courses it lists and the Restore pointer ask this.
    /// </summary>
    public bool ServesTheLocalWindow => Surface != AssistSurface.Outside;

    /// <summary>
    /// Whether this server's sentences are read at the Section menu, where
    /// nobody said "undo that" and there is no "me" to ask again: the
    /// <c>…FromTheMenu</c> twins in <see cref="AssistWording"/> are chosen when
    /// this is true, and a copy of the course is saved before every change.
    /// </summary>
    public bool SpeaksFromTheMenu => Surface == AssistSurface.Menu;

    /// <summary>The surface named by <see cref="SurfaceVariable"/> and <see cref="LocalWindowVariable"/>, as <c>plantoir-mcp</c> reads them.</summary>
    public static AssistSurface SurfaceFrom(string? surface, string? localWindow) =>
        string.Equals(surface?.Trim(), "menu", StringComparison.OrdinalIgnoreCase) ? AssistSurface.Menu
        : localWindow == "1" ? AssistSurface.LocalWindow
        : AssistSurface.Outside;

    /// <summary>list_courses' How I Teach line for one course, or null for the local window.</summary>
    public string? HowITeachListingLine(Course course) =>
        ServesTheLocalWindow ? null
        : HowITeachPage.WrittenPath(course.DirectoryPath) is not null
            ? AssistWording.HowITeachListedAsWritten
            : AssistWording.HowITeachListedAsNotWritten;

    /// <summary>What <c>plan_write_how_i_teach</c> and <c>write_how_i_teach</c> both work from.</summary>
    private sealed record PlannedHowITeach(
        Course Course, string Text, string? ExistingPath, string? ExistingText, string? ExistingMark,
        string Replacing, bool ExistingIsWritten);

    /// <summary><c>read_how_i_teach</c>: the page, or where it would go and how to offer a draft.</summary>
    public string ReadHowITeach(string courseCode)
    {
        var course = Course(courseCode);
        string? path = HowITeachPage.ExistingPath(course.DirectoryPath);
        if (path is null)
        {
            NoteHowITeachRead(course, HowITeachPage.TrailLineForARead(null, false));
            return AssistWording.HowITeachMissing(course.Code) + "\n\n" + AssistWording.HowITeachDraftingBrief;
        }
        if (HowITeachPage.TextOf(File.ReadAllBytes(path)) is not { } text)
            throw new AssistRefusal(UnreadablePage(HowITeachPage.Title));
        if (!HowITeachPage.HasWords(text))
        {
            NoteHowITeachRead(course, HowITeachPage.TrailLineForARead(null, false, empty: true));
            return AssistWording.HowITeachEmpty(course.Code) + "\n\n" + AssistWording.HowITeachDraftingBrief;
        }

        string body = HowITeachPage.Trimmed(HowITeachPage.Body(text));
        bool cutShort = body.Length > HowITeachPage.MostCharacters;
        string shown = cutShort
            ? body[..HowITeachPage.MostCharacters] + "\n\n" + AssistWording.HowITeachCutShort(course.Code, Relative(path))
            : body;
        NoteHowITeachRead(course, HowITeachPage.TrailLineForARead(HowITeachPage.WordCount(text), cutShort));
        return AssistWording.HowITeachRead(course.Code, shown);
    }

    /// <summary>
    /// A page that could not be read as text. Mirrors the mac's
    /// <c>AssistToolRefusal.unreadablePage</c> word for word, adopted on purpose
    /// with #540: until then this said "… couldn’t be read as text.", with
    /// its quotation marks and apostrophe saved as the wrong characters, so a
    /// teacher saw garbage around the title. In the contract since #1001
    /// (<c>pageUnreadableNothingChanged</c>).
    /// </summary>
    private static string UnreadablePage(string title) => AssistWording.PageUnreadableNothingChanged(title);

    /// <summary>
    /// The refusals the plan and the write SHARE (<c>planAndWriteAgree</c>).
    /// A course kept for reference is refused HERE, first (#540, the mac's
    /// <c>howITeachPlan</c>): <c>plan_write_how_i_teach</c> is ReadOnly, so
    /// <c>ReferenceWriteGate</c> never sees it, and without this the plan
    /// promised what the gate then refused the write. It says exactly what the
    /// gate gives the write — <c>referenceCourses.wording.staysAsItIs</c> — so
    /// the two cannot differ; the write meets the gate first anyway, and a
    /// second identical refusal is harmless.
    /// </summary>
    private PlannedHowITeach PlanHowITeach(string courseCode, string text, string replacing)
    {
        var course = Course(courseCode);
        if (ReferenceCourse.IsKeptForReference(course))
            throw new AssistRefusal(ReferenceCourse.StaysAsItIs(ReferenceCourse.ShownCode(course)));
        text ??= "";
        if (text.Trim().Length == 0) throw new AssistRefusal(AssistWording.HowITeachNeedsWords);
        if (text.Length > HowITeachPage.MostCharacters) throw new AssistRefusal(AssistWording.HowITeachTooLong);
        if (HowITeachPage.OpensWithAFence(text)) throw new AssistRefusal(AssistWording.HowITeachCarriesNoSettings);

        string mark = (replacing ?? "").Trim().ToLowerInvariant();
        string? path = HowITeachPage.ExistingPath(course.DirectoryPath);
        string? existing = null, existingMark = null;
        if (path is not null)
        {
            byte[] bytes = File.ReadAllBytes(path);
            existing = HowITeachPage.TextOf(bytes)
                       ?? throw new AssistRefusal(UnreadablePage(HowITeachPage.Title));
            existingMark = HowITeachPage.MarkOf(bytes);
            if (mark.Length > 0 && mark != existingMark)
                throw new AssistRefusal(AssistWording.HowITeachChangedSincePlanned(course.Code));
        }
        return new PlannedHowITeach(course, text, path, existing, existingMark, mark,
                                    existing is not null && HowITeachPage.HasWords(existing));
    }

    /// <summary><c>plan_write_how_i_teach</c>: where it would go, and what it would replace. Changes nothing.</summary>
    public string PlanWriteHowITeach(string courseCode, string text, string replacing)
    {
        var planned = PlanHowITeach(courseCode, text, replacing);
        if (!planned.ExistingIsWritten || planned.ExistingPath is null)
        {
            string where = Relative(planned.ExistingPath ?? Path.Combine(planned.Course.DirectoryPath, HowITeachPage.FileName));
            return AssistWording.HowITeachPlanCreates(planned.Course.Code, where);
        }
        string changed;
        try { changed = DateText.Iso(DateOnly.FromDateTime(File.GetLastWriteTime(planned.ExistingPath))); }
        catch { changed = "at a time that could not be read"; }
        return AssistWording.HowITeachPlanReplaces(planned.Course.Code, Relative(planned.ExistingPath),
            HowITeachPage.WordCount(planned.ExistingText!).ToString(), changed, planned.ExistingMark!);
    }

    /// <summary>
    /// <c>write_how_i_teach</c>: save what the teacher agreed to. Never over a
    /// written page without its mark; backs the course up first (once per
    /// conversation); keeps a replaced page's settings byte for byte, BOM and
    /// CRLF included; ONE step through the door and ONE undo entry, none when
    /// the words are the page's already. Nothing here touches a preview: the
    /// page is never on the site.
    /// </summary>
    public AssistResult WriteHowITeach(string courseCode, string text, string replacing)
    {
        var planned = PlanHowITeach(courseCode, text, replacing);
        if (planned.ExistingIsWritten && planned.Replacing.Length == 0)
            throw new AssistRefusal(AssistWording.HowITeachAlreadyWritten(planned.Course.Code));

        RefuseIfPlantoirIsBuilding(planned.Course);
        string path = planned.ExistingPath ?? Path.Combine(planned.Course.DirectoryPath, HowITeachPage.FileName);
        string newText = planned.ExistingText is { } existing &&
                         (HowITeachPage.SettingsBlock(existing) is not null || planned.ExistingIsWritten)
            ? HowITeachPage.ReplacedPageText(existing, planned.Text)
            : HowITeachPage.NewPageText(planned.Text);

        // A backup wants a section; the page is the course's, so the lowest
        // stands in (the mac's choice; the zip holds the whole course). When it
        // cannot be made nothing is saved, and the answer says so (ruling
        // 224.2, as every other change).
        int standIn = planned.Course.SectionNumbers.DefaultIfEmpty(1).Min();
        string backup;
        try { backup = BackUpOnceForThisConversation(planned.Course, standIn); }
        catch (Exception error)
        {
            throw RefusalForACopyThatStopped(planned.Course, BackupStopped.NotDone.PageNotChanged, error);
        }

        // ONE step through the door (#899 W7b2-4; the mac's write_how_i_teach),
        // held by the course: the page belongs to no section. Its before is
        // read as it is planned, and only then is the page checked against
        // the plan (the backup can take a while), so the before the step
        // holds is the page the plan read, or the swap refuses it.
        bool created = !planned.ExistingIsWritten;
        UndoRaceLanding? landing;
        using (var recording = UndoHistory.Record(_undo,
                   created ? "wrote a new How I Teach page" : "replaced the How I Teach page"))
        {
            var step = NewCourseUndoStep("writeHowITeach", planned.Course.Code);
            step.SettlesARace = true;
            try
            {
                step.Write(path, newText);
                string? nowPath = HowITeachPage.ExistingPath(planned.Course.DirectoryPath);
                bool movedOn = planned.ExistingPath is null
                    ? nowPath is not null
                    : nowPath is null || Path.GetFileName(nowPath) != Path.GetFileName(planned.ExistingPath) ||
                      HowITeachPage.MarkOf(File.ReadAllBytes(nowPath)) != planned.ExistingMark;
                if (movedOn) throw new AssistRefusal(AssistWording.HowITeachChangedSincePlanned(planned.Course.Code));
                MakeTheUndoStep(step);
            }
            catch (UndoStepRefusedException refused) when (refused.Refusal.Kind == UndoRefusalKind.ChangedSince ||
                                                           (planned.ExistingPath is null && HowITeachPage.ExistingPath(planned.Course.DirectoryPath) is not null))
            {
                // A page that appeared, or changed, after the plan read it:
                // never written over, and said as it always was. A NEW page
                // that appears in the last instant before the rename is
                // refused by the rename itself ("in use" to the door), and is
                // the same case: a page is there that the plan did not see
                // (W7b2-4 review 1, LOW 2; the row opens it the same way).
                // Only when the plan saw NO page: a started page with no
                // words did not appear, and its refusals say their own
                // reason (review 2, MEDIUM).
                throw new AssistRefusal(AssistWording.HowITeachChangedSincePlanned(planned.Course.Code));
            }
            catch (UndoStepLeftPartWayException)
            {
                // The page holds what another program has saved since, not the
                // new text (UndoRaceOnOneFile settles every other race), so
                // nothing of this write is in it (#1068).
                throw new AssistRefusal(AssistWording.HowITeachChangedSincePlanned(planned.Course.Code));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // All or none: the mac's nothing: "Nothing was saved", the
                // How I Teach family's opening (review 1, LOW 1). A full disk,
                // or the page and what to do (rulings 222.1 and 222.15).
                if (SaveThatStopped.WhatToDoAndAskAgain(error, _folder) is { } whatToDo)
                    throw new AssistRefusal($"{SaveThatStopped.NothingSaved} {whatToDo}");
                throw new AssistRefusal(NothingWasSaved(error));
            }
            recording.Done();
            landing = step.RaceLanding;
        }

        int? wordsBefore = planned.ExistingIsWritten ? HowITeachPage.WordCount(planned.ExistingText!) : null;
        ActivityTrail.Note(ActivityTrail.Event.HowITeachPageWritten,
            ActivityTrail.Place(planned.Course.Code, 0) + HowITeachPage.TrailLineForAWrite(
                wordsBefore, HowITeachPage.WordCount(newText), Path.GetFileName(backup)));

        string saved = AssistWording.HowITeachSaved(planned.Course.Code);
        if (landing is not null)
        {
            // Another program saved the page in the same instant (#1068).
            saved = AssistWording.HowITeachAnotherChange;
            foreach (string name in landing.NamesKept) saved += " " + AssistWording.HowITeachOtherVersionKept(name);
        }
        return new AssistResult(true, saved, backup);
    }

    /// <summary>
    /// A How I Teach write whose step wrote nothing: the mac's
    /// <c>saidWhenTheStepStopped(nothing: "Nothing was saved")</c> for
    /// <c>write_how_i_teach</c>, the opening of every How I Teach refusal.
    /// </summary>
    internal static string NothingWasSaved(Exception error) => "Nothing was saved: " + ReasonItStopped(error);

    /// <summary>
    /// Whether a section's page listing has this file: not the How I Teach page
    /// (<c>howITeachPage.notListedAsAPage</c>), and nothing kept by Undo (#1068,
    /// <c>keptByUndoOffTheWebsite.notListedAsAPage</c>).
    /// </summary>
    internal static bool ListsAsAPage(Course course, string fullPath) =>
        !HowITeachPage.IsTheHowITeachPage(fullPath, course.DirectoryPath)
        && !PagePaths.IsKeptByUndo(course.DirectoryPath, fullPath);

    private static void NoteHowITeachRead(Course course, string line) =>
        ActivityTrail.Note(ActivityTrail.Event.HowITeachPageRead, ActivityTrail.Place(course.Code, 0) + line);
}
