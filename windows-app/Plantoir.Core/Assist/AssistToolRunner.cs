using System.Text.Json.Nodes;
using Plantoir.Core.Models;

namespace Plantoir.Core.Assist;

/// <summary>
/// Who a tool call is answering — the three clients of one set of tools
/// (#489, the mac's <c>AssistToolRunner.Surface</c>, #457 batch B).
/// </summary>
/// <remarks>
/// <para><see cref="Outside"/> is an assistant working from another program
/// (Claude Code, Codex) through <c>plantoir-mcp</c>; <see cref="LocalWindow"/>
/// is Plantoir's own assistant window; <see cref="Menu"/> is the Section
/// menu's nine functions, whose calls are built in code and never reach a
/// model. <see cref="Menu"/> is <see cref="LocalWindow"/> everywhere except
/// three places — its VOICE (the <c>…FromTheMenu</c> twins in
/// <see cref="AssistWording"/>), its BACKUPS (a fresh copy before every change,
/// <see cref="Plantoir.Core.Models.BackupMaker.Menu"/>) and its CLAIM on a
/// section (<c>SectionMenuActivity</c>).</para>
/// </remarks>
public enum AssistSurface { Outside, LocalWindow, Menu }

/// <summary>
/// The ONE entry every client's tool call goes through on this side of the
/// server: the in-app assistant's model and fixed phrasings (through
/// <see cref="AssistAgent"/>), and the Section menu's code-built calls
/// (through <c>SectionVerbs</c>). The mac's
/// <c>AssistToolRunner.run(call:)</c>.
/// </summary>
/// <remarks>
/// <para><b>Why one entry.</b> Building and deploying are done by pressing
/// Plantoir's own buttons, and a page edit stops the preview, changes the
/// files and starts it again. If the menu reached the tools any other way it
/// would need its own copy of those rules, and a copy is what drifts. The
/// server-side gates (a course kept for reference, an outside change during a
/// build) live in <c>plantoir-mcp</c>'s request filter, which every client
/// meets the same way.</para>
///
/// <para><b>Not a pure move out of <see cref="AssistAgent"/></b> (the plan
/// review's H3). The seams stay on the agent, where the windows and the tests
/// set them, and are handed to a runner per call; the runner RETURNS whether
/// the work was handed to the app instead of setting the agent's flag, and the
/// agent appends exactly one <c>tool</c> message for whatever came back.</para>
/// </remarks>
public sealed class AssistToolRunner
{
    private readonly IToolServer _tools;
    private readonly string _courseCode;
    private readonly int _section;

    public AssistToolRunner(IToolServer tools, string courseCode, int section, AssistSurface surface)
    {
        _tools = tools;
        _courseCode = courseCode;
        _section = section;
        Surface = surface;
    }

    /// <summary>Who these calls answer.</summary>
    public AssistSurface Surface { get; }

    // ---- Seams: what the window does. Each is the agent's property of the same name.

    public Action<string>? OnToolProgress { get; init; }

    /// <summary>Put the section's preview on screen in the main window (starts one when none is serving).</summary>
    public Action? ShowPreviewInApp { get; init; }

    /// <summary>
    /// Really REBUILD the section's preview: stop a serving one and start it
    /// again, or start one. Before #489 <c>rebuild_preview</c> called
    /// <see cref="ShowPreviewInApp"/>, which does nothing while a preview is
    /// serving, and still answered "rebuilding" (the plan's finding 0.7). Null
    /// falls back to <see cref="ShowPreviewInApp"/>.
    /// <para>Its answer (#928 review 2, M3): null when the start went ahead,
    /// otherwise why not (another window is previewing the section, say). The
    /// answer is that sentence then, never "rebuilding". Whether the window
    /// has shown it is not told here (<see cref="RebuildPreviewAnsweredInApp"/>).</para>
    /// </summary>
    public Func<Task<string?>>? RebuildPreviewInApp { get; init; }

    /// <summary>The same for a rebuild somebody asked for, which first changes a front page left refused (#1175, ruling 227.5); one Plantoir makes by itself does not. Null: <see cref="RebuildPreviewInApp"/>.</summary>
    public Func<Task<string?>>? RebuildPreviewAskedForInApp { get; init; }

    /// <summary>
    /// <see cref="RebuildPreviewAskedForInApp"/> for the Section menu, which must
    /// also know whether the window has shown the sentence: only then is the
    /// answer marked <see cref="AssistToolAnswer.ShownInTheWindow"/> (#1022, the
    /// mac's <c>PreviewAnswer</c>). Asked first when it is given.
    /// </summary>
    public Func<Task<Plantoir.Core.Models.PreviewAnswer>>? RebuildPreviewAnsweredInApp { get; init; }

    /// <summary>#949 E5: Edit ▸ Undo or Redo on the assistant window's folder; read only on <see cref="AssistSurface.LocalWindow"/>.</summary>
    public Func<bool, Task<AssistEditUndoAnswer>>? EditUndoFromThisWindow { get; init; }

    /// <summary>#949 E5's review (MEDIUM 2): this runner's undo_last_change moved a step on the window's folder.</summary>
    public bool TheLastUndoMovedAStep { get; private set; }

    public Action? StartDeployInApp { get; init; }
    public Func<Task<string?>>? StartDeployInAppAsync { get; init; }
    public Func<bool>? SectionIsBusy { get; init; }
    public Func<bool>? SectionIsBeingDeployed { get; init; }
    public Func<bool>? PreviewIsShowing { get; init; }
    public Action? StopPreviewInApp { get; init; }
    public Func<Task>? StopPreviewInAppAsync { get; init; }
    public Func<bool> CourseIsKeptForReference { get; init; } = () => false;

    /// <summary>
    /// The in-app assistant's deploy puts the question about classes dated
    /// after the next class (#475) to the section's window — after the
    /// deploy's own refusals and BEFORE the preview is stopped, so a Cancel
    /// leaves the preview the teacher was reading. Null: nobody is asked here
    /// (the server's deploy holds back what it cannot ask about).
    /// </summary>
    public Func<Task<LaterClassesAtADeploy>>? AskAboutClassesDatedLaterInApp { get; init; }

    /// <summary>
    /// Whether a page change stops a showing preview first and starts it again
    /// after (the default). False for the hide the question at Deploy makes
    /// (#475): no preview either side — the deploy builds the site straight
    /// after, and a hide that failed must not leave the teacher with no
    /// preview for a deploy that never happened (the plan review's M1; the
    /// mac's <c>previewFollowsAChange</c>).
    /// </summary>
    public bool PreviewFollowsAChange { get; set; } = true;

    /// <summary>
    /// Whether the Section menu is changing this section right now
    /// (<c>SectionMenuActivity</c>). Asked on <see cref="AssistSurface.LocalWindow"/>
    /// before any write, so the assistant's change and the menu's never
    /// interleave two undo lists on one section.
    /// </summary>
    public Func<bool>? SectionIsChangingFromTheMenu { get; init; }

    /// <summary>
    /// What the course calls its class pages: the refusal above names "the
    /// Section or Meetings menu" in a club (#990). REQUIRED, with no default
    /// (#990 review 3, low 3): a site that forgot it would give a club "the
    /// Section or Classes menu" and still compile.
    /// </summary>
    public required ClassNoun CourseNoun { get; init; }

    /// <summary>
    /// Whether a copy of the course is being saved right now (the work lease's
    /// <c>copying</c>). Asked by the menu's Rebuild Preview only, whose
    /// refusal is <c>AssistWording.CourseIsBeingCopiedFromTheMenu</c>.
    /// </summary>
    public Func<bool>? CourseIsBeingCopied { get; init; }

    /// <summary>
    /// Presses the section window's own Open in Obsidian (#690; the mac's
    /// #610) and says what the press came to: the page the preview showed, a
    /// fallback, a question up first, or already opening. Null where there is
    /// no window to press (an outside assistant: the server refuses).
    /// </summary>
    public Func<Task<OpenInObsidianPress>>? OpenInObsidianInApp { get; init; }

    /// <summary>Whether anything answers <c>obsidian://</c> on this PC.</summary>
    public Func<bool> ObsidianIsInstalled { get; init; } = () => true;

    /// <summary>
    /// The code a teacher reads for this window's course - for a course kept
    /// for reference, its <c>course_code</c> rather than its folder's name
    /// (<see cref="Plantoir.Core.Models.ReferenceCourse.ShownCode"/>), as the
    /// mac's reply says <c>displayCode</c>. Null says the folder code.
    /// </summary>
    public Func<string>? ShownCourseCode { get; init; }

    /// <summary>
    /// The working folder this runner's course is in (#899 W8b-19a3): while a
    /// Rename folder of the course holds it there, in any window, the
    /// assistant's site work is refused before anything is asked, stopped or
    /// written, with <see cref="Plantoir.Core.Models.CourseActivity.FolderRenameRefusal"/>.
    /// </summary>
    public string? WorkingFolder { get; init; }

    // ---- Which tools do what to the preview

    /// <summary>
    /// Tools that change pages. They run on the server as pure file edits —
    /// <c>preview: false</c>, so the server builds nothing — and then the
    /// app's own preview is put on screen to show what changed.
    /// </summary>
    internal static readonly HashSet<string> EditsPages = new(StringComparer.OrdinalIgnoreCase)
    {
        "publish_pages", "unpublish_pages", "publish_class_on", "undo_last_change",
        "re_date_classes", "roll_over_section", "sync_page_dates",
        "add_next_class", "add_classes", "make_room_for_classes", "add_curriculum_mentions",
    };

    /// <summary>
    /// Tools that must always start a preview in Plantoir after finishing their work,
    /// even if a preview was not previously active.
    /// </summary>
    internal static readonly HashSet<string> AlwaysStartsPreview = new(StringComparer.OrdinalIgnoreCase)
    {
        "re_date_classes", "roll_over_section",
    };

    /// <summary>The page-editing tools that accept a preview flag to decline the server's build.</summary>
    internal static readonly HashSet<string> TakesPreviewFlag = new(StringComparer.OrdinalIgnoreCase)
    {
        "publish_pages", "unpublish_pages", "publish_class_on",
    };

    internal static readonly HashSet<string> WriteTools = new(StringComparer.OrdinalIgnoreCase)
    {
        "publish_pages", "unpublish_pages", "publish_class_on", "undo_last_change",
        "add_next_class", "add_classes", "make_room_for_classes",
        "schedule_deploy", "cancel_scheduled_deploy",
        "rebuild_preview", "deploy_section", "re_date_classes", "roll_over_section",
        "remember_timetable", "sync_page_dates", "add_curriculum_mentions",
        "back_up_course",
    };

    internal static bool IsWriteTool(string name) => WriteTools.Contains(name);

    /// <summary>
    /// The tools whose work is the course's site: what the mac's
    /// <c>AssistSiteWork</c> refuses while a Rename folder holds the course (#899 W8b-19a3).
    /// <c>schedule_deploy</c> is not here: the mac schedules during a rename.
    /// </summary>
    internal static readonly HashSet<string> SiteWork = new(StringComparer.OrdinalIgnoreCase)
    {
        "rebuild_preview", "deploy_section",
    };

    /// <summary>The tools that add a class: the next one, days on a unit, a new unit, a copy (#949 E7).</summary>
    internal static readonly HashSet<string> AddClassTools = new(StringComparer.OrdinalIgnoreCase)
    {
        "add_next_class", "plan_add_next_class",
    };

    /// <summary>
    /// Why a tool that adds a class waits now, or null (#949 E7; the mac's
    /// <c>addClassWaitsForARename</c>): the course's Unit word is being
    /// renamed in any window of this copy. Asked by the runner and, before a
    /// plan is shown, by the assistant window (E7 review, MEDIUM 1). The
    /// menu's dialog says it with Try Again (ruling 223.10); the model reads the class form.
    /// </summary>
    /// <param name="arguments">The call's own, which say how many classes were asked for.</param>
    internal static AssistToolAnswer? AddClassWaits(string toolName, JsonObject arguments, string? workingFolder, string courseCode, ClassNoun noun)
    {
        if (!AddClassTools.Contains(toolName) || workingFolder is null) return null;
        if (!Plantoir.Core.Models.CourseActivity.AnotherChangeHoldsTheCourse(workingFolder, courseCode)) return null;
        var change = new SaveThatStopped.Change.Added(HowManyClassesAreAskedFor(arguments));
        SaveThatStopped stopped = SaveThatStopped.SaidForAnotherChange(change, noun, courseCode, listIsBusy: false);
        string forTheModel = SaveThatStopped.SaidForAnotherChange(change, ClassNoun.Class, courseCode, listIsBusy: false).AsSentences;
        return new AssistToolAnswer(stopped.AsSentences, forTheModel) { SaveStopped = stopped };
    }

    /// <summary>
    /// How many classes a call to add them asks for: its <c>days</c>, on the end
    /// of a numbered unit, or the one next class (<see cref="AssistWorkspace.PlanAddNextClass"/>).
    /// A number may arrive as text.
    /// </summary>
    private static int HowManyClassesAreAskedFor(JsonObject arguments) =>
        int.TryParse(arguments["unit"]?.ToString(), out _) && int.TryParse(arguments["days"]?.ToString(), out int howMany) && howMany > 0
            ? howMany : 1;

    private bool ThisSectionIsBeingDeployed() => SectionIsBeingDeployed?.Invoke() == true;

    /// <summary>
    /// Run one call. Returns what it produced and whether the work was handed
    /// to the app — which ends the assistant's turn (a small model asked "what
    /// next?" after one of these restates it, and the teacher reads the same
    /// sentence twice).
    /// </summary>
    public async Task<(AssistToolAnswer Answer, bool HandedToApp)> Run(JsonObject call, CancellationToken cancellation)
    {
        string name = call["function"]?["name"]?.GetValue<string>() ?? "";
        var arguments = new JsonObject();
        if (call["function"]?["arguments"]?.GetValue<string>() is { } raw)
        {
            try { arguments = JsonNode.Parse(raw) as JsonObject ?? new JsonObject(); }
            catch { /* a malformed call is answered, not crashed on */ }
        }

        // #949 E5: on Plantoir's own window, undo_last_change is Edit > Undo
        // on the window's folder, with the menu's own greying and holds; the
        // outside assistants keep their conversation's undo (Round 27 number 5).
        if (Surface == AssistSurface.LocalWindow && EditUndoFromThisWindow is { } editUndo
            && name.Equals("undo_last_change", StringComparison.OrdinalIgnoreCase))
        {
            AssistEditUndoAnswer undone = await editUndo(true);
            TheLastUndoMovedAStep = undone.MovedTheStep;
            return Handed(undone.Reply);
        }

        // Building and deploying are done by pressing Plantoir's own buttons,
        // once, where the teacher can watch — never by the server in a hidden
        // container run whose transcript lands in this chat.
        // These answers appear in the transcript word for word, so they are
        // written for the teacher — and they END the turn. Asked "what next?"
        // after reading one of these, a small model restates it, and the
        // teacher saw the same sentence twice. There is nothing next: the
        // main window has the work.
        // The Section menu's claim (#489): the in-app assistant's change to a
        // section the menu is changing right now is refused before anything
        // is backed up or written, so two undo lists never interleave on one
        // section. The menu itself, and every read, go ahead.
        if (Surface == AssistSurface.LocalWindow && IsWriteTool(name) && SectionIsChangingFromTheMenu?.Invoke() == true)
            return Handed(AssistWording.SectionIsChangingFromTheMenu(_courseCode, _section.ToString(), CourseNoun));

        // #899 W8b-19a3 (the mac's AssistSiteWork 161 and 278, for the tools;
        // its bringThePreviewUpToDate is reached by rebuild_preview only):
        // while a Rename folder of this course is under way in any window, its
        // site work is refused here, before a question is asked, a preview
        // stopped or the server called. Reading tools still answer.
        if (SiteWork.Contains(name) && WorkingFolder is { } folder
            && Plantoir.Core.Models.CourseActivity.FolderRenameRefusal(folder, _courseCode) is { } renaming)
            return Handed(renaming);

        // #949 E7 (the mac's addClassWaitsForARename, u7-19c and u7-19d;
        // Round 21 number 4): every class added, on the menu and in the
        // window, waits while the course's Unit word is being renamed in any
        // window of this copy, since the new page would keep the old word.
        // An outside assistant's server is held back by the rename's build
        // lease instead (OutsideChangeGate).
        if (AddClassWaits(name, arguments, WorkingFolder, _courseCode, CourseNoun) is { } addClassWaits)
            return (addClassWaits, true);

        // #690: Open in Obsidian is answered by the APP, by pressing the
        // section window's own button (#681's route), never by the server,
        // which has no window and no preview to read. Read-only: no approval
        // card, no menu claim, not refused on a course kept for reference.
        // The order is #690's: course/section (the window's own) -> Obsidian
        // not installed -> bring the window up -> press.
        if (name.Equals("open_in_obsidian", StringComparison.OrdinalIgnoreCase) && OpenInObsidianInApp is not null)
            return Handed(await OpenInObsidianAsync());

        if (name.Equals("rebuild_preview", StringComparison.OrdinalIgnoreCase) && ThisSectionIsBeingDeployed())
        {
            // Before a window is opened, a preview stopped or a no-window
            // rebuild run (#386): the same publish record the window asks.
            return Handed(AssistWording.SectionIsBeingDeployed(_courseCode, _section.ToString()));
        }
        // Rebuild Preview from the menu while a copy is being saved: the one
        // sentence on this path that asks to be asked again (#457, #489).
        if (name.Equals("rebuild_preview", StringComparison.OrdinalIgnoreCase) && Surface == AssistSurface.Menu
            && CourseIsBeingCopied?.Invoke() == true)
            return Handed(AssistWording.CourseIsBeingCopiedFromTheMenu(_courseCode));
        if (name.Equals("rebuild_preview", StringComparison.OrdinalIgnoreCase)
            && (RebuildPreviewAnsweredInApp is not null || RebuildPreviewAskedForInApp is not null || RebuildPreviewInApp is not null || ShowPreviewInApp is not null))
        {
            // REBUILD, not show (#489, Q1): a serving preview is stopped and
            // started again, so "rebuilding" is true.
            if (RebuildPreviewAnsweredInApp is { } rebuildAnswered)
            {
                var rebuilt = await rebuildAnswered.Invoke();
                if (rebuilt.Sentence is { } sentence)
                {
                    // A copy that began while the old preview was stopping: the menu's own sentence, as above.
                    if (Surface == AssistSurface.Menu && sentence == AssistWording.CourseIsBeingCopied(_courseCode))
                        sentence = AssistWording.CourseIsBeingCopiedFromTheMenu(_courseCode);
                    return (AssistToolAnswer.Same(sentence) with { ShownInTheWindow = rebuilt.IsShownInTheWindow }, true);
                }
            }
            else if ((RebuildPreviewAskedForInApp ?? RebuildPreviewInApp) is { } rebuild)
            {
                if (await rebuild.Invoke() is { } refused) return Handed(refused);
            }
            else ShowPreviewInApp!.Invoke();
            return Handed(AssistWording.PreviewIsRebuilding(_courseCode, _section.ToString()));
        }
        if ((name.Equals("deploy_section", StringComparison.OrdinalIgnoreCase)
             || name.Equals("schedule_deploy", StringComparison.OrdinalIgnoreCase))
            && CourseIsKeptForReference())
        {
            return Handed(AssistWording.DeployRefusedForAReferenceCourse(_courseCode));
        }
        if (name.Equals("deploy_section", StringComparison.OrdinalIgnoreCase) &&
            (StartDeployInApp is not null || StartDeployInAppAsync is not null))
        {
            if (SectionIsBusy?.Invoke() == true)
            {
                if (StartDeployInApp is not null) StartDeployInApp.Invoke();
                else if (StartDeployInAppAsync is not null) _ = StartDeployInAppAsync.Invoke();
                return Handed(AssistWording.SectionIsBusy(_courseCode, _section.ToString()));
            }

            // #475: the question, in the section's window, before anything is
            // stopped. The window runs the deploy's own refusals first and
            // asks nothing when one of them will refuse.
            bool deployWillBeRefused = false;
            if (AskAboutClassesDatedLaterInApp is not null)
            {
                var asked = await AskAboutClassesDatedLaterInApp.Invoke();
                deployWillBeRefused = asked.WillBeRefused;
                switch (asked.Answer)
                {
                    case LaterClassesAnswer.Cancelled:
                        return Handed(AssistWording.DeployWasCancelled);
                    case LaterClassesAnswer.CannotAsk:
                        return Handed(AssistWording.DeployWaitsForAnOpenQuestion(_courseCode, _section.ToString()));
                    case LaterClassesAnswer.NoWindow:
                        return Handed(AssistWording.DeployHasClassesDatedLaterAndNoWindow(
                            _courseCode, _section.ToString(), asked.Unasked ?? Array.Empty<string>()));
                }
            }

            // A deploy the window will refuse keeps the preview: the window's
            // own refusal speaks (its dialog, and the sentence relayed), and
            // the page the teacher was reading is not lost for a deploy that
            // never starts (2C's implementation review, L-1).
            if (!deployWillBeRefused && PreviewIsShowing?.Invoke() == true)
            {
                if (StopPreviewInAppAsync is not null)
                {
                    await StopPreviewInAppAsync.Invoke();
                }
                else
                {
                    StopPreviewInApp?.Invoke();
                }
            }

            if (StartDeployInAppAsync is not null)
            {
                string? outcome = await StartDeployInAppAsync.Invoke();
                return Handed(outcome ?? AssistWording.DeployDidNotFinish(_courseCode, _section.ToString()));
            }
            StartDeployInApp?.Invoke();
            // No async wiring available means no way to await the real
            // outcome — the caller pressed the button and this is all
            // that can honestly be said about it.
            return Handed(AssistWording.Deployed(_courseCode, _section.ToString()));
        }

        // A page edit does what a person would do: stop the preview, change
        // the files, start the preview again. The server never builds
        // (preview declined), so the work happens once, in the main window.
        bool edits = EditsPages.Contains(name);
        if (TakesPreviewFlag.Contains(name)) arguments["preview"] = false;
        bool hadPreview = PreviewFollowsAChange && PreviewIsShowing?.Invoke() == true;
        if (edits && hadPreview)
        {
            if (StopPreviewInAppAsync is not null)
            {
                await StopPreviewInAppAsync.Invoke();
            }
            else
            {
                StopPreviewInApp?.Invoke();
            }
        }

        var answer = await _tools.CallTool(name, arguments, OnToolProgress, cancellation);
        // #1222: the server is another process, so the app says here that pages
        // may have been hidden: a link on one is no problem from now on.
        if (edits && WorkingFolder is { } changedFolder)
            Plantoir.Core.Models.SectionProblems.NoteThePagesChanged(changedFolder, _courseCode);
        bool handed = IsWriteTool(name)
                      || name.Equals("check_section", StringComparison.OrdinalIgnoreCase)
                      || name.Equals("read_remembered_timetable", StringComparison.OrdinalIgnoreCase);
        if (answer.LeftPartWay is { } left)
        {
            // From the menu the dialog asks first, and the preview this stopped
            // is owed a start once it is answered; the assistant has no dialog,
            // so the section's banner says it at once (#1068, drawing 25c).
            if (Surface == AssistSurface.Menu)
                return (answer with { LeftPartWay = left with { PreviewWasStopped = edits && hadPreview } }, handed);
            ChangesLeftPartWay.Current.NotNow(left);
        }
        if (edits && PreviewFollowsAChange && (hadPreview || AlwaysStartsPreview.Contains(name)) && ShowPreviewInApp is not null &&
            !ThisSectionIsBeingDeployed())
        {
            ShowPreviewInApp.Invoke();
        }
        return (answer, handed);
    }

    /// <summary>
    /// After a write made without a call (Try Again on the front page alone,
    /// #1175): a preview that is showing is stopped and started again, as a
    /// page edit's is; none is opened.
    /// </summary>
    internal async Task BringThePreviewUpToDate()
    {
        if (PreviewIsShowing?.Invoke() != true || ShowPreviewInApp is null || ThisSectionIsBeingDeployed()) return;
        if (CourseIsBeingCopied?.Invoke() == true) return;   // stopped, it could not start again
        if (StopPreviewInAppAsync is not null) await StopPreviewInAppAsync.Invoke();
        else StopPreviewInApp?.Invoke();
        ShowPreviewInApp.Invoke();
    }

    /// <summary>
    /// The reply to the assistant's Open in Obsidian, made from the press's own
    /// answer - read once, at the press - so it names the page that opened.
    /// <c>{course}</c> is the code the teacher reads (<see cref="ShownCourseCode"/>),
    /// as the mac's says <c>displayCode</c>.
    /// </summary>
    private async Task<string> OpenInObsidianAsync()
    {
        string section = _section.ToString();
        string course = ShownCourseCode?.Invoke() ?? _courseCode;
        if (!ObsidianIsInstalled()) return AssistWording.ObsidianIsNotOnThisMachine();
        OpenInObsidianPress press;
        // A fault is a press that opened nothing - never "no window", which
        // would send the teacher looking for a window that is right there.
        try { press = await OpenInObsidianInApp!.Invoke(); }
        catch { press = new OpenInObsidianPress.DidNotOpen(); }
        return press switch
        {
            OpenInObsidianPress.Opened { Answer: PreviewedPageSource.Page page } =>
                AssistWording.OpenedThePageInObsidian(page.Place[(page.Place.LastIndexOf('/') + 1)..]),
            OpenInObsidianPress.Opened { Answer: PreviewedPageSource.FellBack { Why: PreviewedPageSource.Fallback.NoPageShowing } } =>
                AssistWording.OpenedTheSectionNoPageShowing(course, section),
            OpenInObsidianPress.Opened => AssistWording.OpenedTheSectionPageNotFound(course, section),
            OpenInObsidianPress.WaitingForAnAnswer => AssistWording.ObsidianOpensAfterTheQuestion(course, section),
            OpenInObsidianPress.AlreadyOpening => AssistWording.ObsidianIsAlreadyOpening(course),
            // The press failed before Obsidian was handed anything: the
            // contract's own sentence since mac #698 (#720). Until then this
            // answered openInObsidianIsInTheSectionWindow, which is written
            // for an assistant in another app.
            OpenInObsidianPress.DidNotOpen => AssistWording.OpenInObsidianDidNotOpen(course, section),
            _ => AssistWording.OpenInObsidianFoundNoWindow(course, section),
        };
    }

    /// <summary>An answer made here, without the server: the same words to the teacher and the model.</summary>
    private static (AssistToolAnswer, bool) Handed(string text) => (AssistToolAnswer.Same(text), true);
}
