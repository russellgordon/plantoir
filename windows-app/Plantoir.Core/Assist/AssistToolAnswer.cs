using System.Text.Json.Nodes;
using Plantoir.Core.Models;

namespace Plantoir.Core.Assist;

/// <summary>
/// What running one tool produced, for its two audiences.
///
/// <para><see cref="Summary"/> is the line the teacher reads in the transcript
/// — one sentence, no paths, no counts they did not ask for.
/// <see cref="Detail"/> is what goes back to the model, and can be as long as
/// the answer needs to be.</para>
///
/// <para><b>Why this exists.</b> Until it did, a Windows tool returned ONE
/// string and it was shown to the teacher and fed to the model both. So "read
/// Unit 2, Day 3" put the page's entire Markdown in the chat, "what pages are
/// in this section" put sixty file paths there, and a plan ended with "Show
/// this to the teacher and ask before going ahead" — a sentence addressed to
/// the model, read by the teacher. macOS has never done that: its
/// <c>AssistToolOutcome</c> has carried the two apart since the assistant
/// shipped, which is the whole reason its replies are short. This is that
/// type, in C#.</para>
///
/// <para><b>How the summary travels.</b> The tools run in
/// <c>plantoir-mcp</c>, a separate process, and MCP has one text channel. The
/// summary rides in the result's <c>_meta</c> — the protocol's own extension
/// slot — under <see cref="TeacherSummaryKey"/>. The text content is left
/// exactly as it was, so Claude Code, which reads the detail and writes its
/// own summary, sees no change at all. A tool that says the same thing to
/// both audiences sends no <c>_meta</c>, and the absence IS the answer:
/// <see cref="Same"/> is what a client builds when nothing is there.</para>
/// </summary>
/// <param name="Summary">One line for the transcript, in the teacher's language.</param>
/// <param name="Detail">What the model is told, at whatever length it needs.</param>
/// <param name="IsPlan">
/// Whether this really IS a plan — something that WOULD happen if the teacher
/// agreed.
///
/// A <c>plan_</c> tool can come back with a refusal instead: the page was not
/// found, the section does not exist. Those must not be shown with "Shall I go
/// ahead?" and two buttons underneath, which asks a teacher to approve an
/// explanation of why nothing can be done — and in the mac transcript that
/// prompted the rule, four times in a row.
/// </param>
public sealed record AssistToolAnswer(string Summary, string Detail, bool IsPlan = false,
                                      string? ConversationBackupPath = null, bool NoPageFound = false)
{
    /// <summary>
    /// The <c>_meta</c> key carrying the copy saved before this conversation's
    /// first change. The tools run in a separate process from the window that
    /// shows "Restore Section N…", and the answers are the one channel between
    /// them; every answer after the first change carries it, so the window
    /// can offer the way back without a tool of its own to ask.
    /// </summary>
    public const string ConversationBackupKey = "plantoir.app/conversationBackup";

    /// <summary>
    /// The <c>_meta</c> key the teacher's line travels under. Prefixed with
    /// the product's own domain, as the protocol asks, so it can never
    /// collide with a key some other server or client means something else by.
    /// </summary>
    public const string TeacherSummaryKey = "plantoir.app/teacherSummary";

    /// <summary>
    /// The <c>_meta</c> key saying this answer is a proposal rather than a
    /// report. Sent only when true, because a refusal from a <c>plan_</c> tool
    /// is an ANSWER and must not get Go and Cancel underneath it.
    /// </summary>
    public const string IsPlanKey = "plantoir.app/isPlan";

    /// <summary>
    /// A links question asked about "the quiz" found no page called that, so
    /// it is not answered in code: the window hands the sentence to the model,
    /// which has the conversation to read it against (#305).
    /// </summary>
    public const string NoPageFoundKey = "plantoir.app/noPageFound";

    /// <summary>
    /// The <c>_meta</c> key carrying where a PLAIN "add the next class" would
    /// land (#440): its unit and day, the course's unit word, whether it is
    /// numbered, and its noun — <see cref="AssistNextClassReading.ToJson"/>.
    /// Sent by <c>plan_add_next_class</c> only when it was asked with course
    /// and section alone and could plan; a refusal (no dates, course gone)
    /// carries none. Settler S3 reads it to judge a model's add_next_class
    /// against the teacher's sentence, so the window never parses a sentence
    /// written for the model, and no second planner exists in the window.
    /// </summary>
    public const string NextClassKey = "plantoir.app/nextClass";

    /// <summary>What <see cref="NextClassKey"/> carried, or null. See there.</summary>
    public AssistNextClassReading? NextClass { get; init; }

    /// <summary>
    /// The <c>_meta</c> key carrying a page plan as the Section menu's table
    /// (#548, the mac's <c>AssistToolOutcome.planTable</c>, #524) —
    /// <see cref="Assist.PlanTable.ToJson"/>. Sent by <c>plan_publish_pages</c>,
    /// <c>plan_unpublish_pages</c> and <c>plan_publish_class_on</c> ONLY from the
    /// menu's server, beside the card; the text content, which a model or
    /// Claude Code reads, is the same bytes on every surface.
    /// </summary>
    public const string PlanTableKey = "plantoir.app/planTable";

    /// <summary>What <see cref="PlanTableKey"/> carried, or null — the dialog then shows the text card.</summary>
    public PlanTable? PlanTable { get; init; }

    /// <summary>
    /// The <c>_meta</c> key carrying a re-dating as the menu's table (#957):
    /// <see cref="Assist.ReDateTable.ToJson"/>. From the menu's server only,
    /// beside the card, as <see cref="PlanTableKey"/>.
    /// </summary>
    public const string ReDateTableKey = "plantoir.app/reDateTable";

    /// <summary>What <see cref="ReDateTableKey"/> carried, or null.</summary>
    public ReDateTable? ReDateTable { get; init; }

    /// <summary>The <c>_meta</c> key carrying a rollover's other changes, a row each (<see cref="RollOverLastStep.Rows"/>). From the menu's server only.</summary>
    public const string OtherChangesKey = "plantoir.app/otherChanges";

    /// <summary>What <see cref="OtherChangesKey"/> carried, or none.</summary>
    public IReadOnlyList<RollOverLastStep.Row> OtherChanges { get; init; } = [];

    /// <summary>
    /// The <c>_meta</c> key naming what a rollover from the menu stopped at
    /// with nothing changed (#958, <c>rollOverSheet.whenItCannotFinish</c>):
    /// <see cref="RollOverLastStep.ToJson(RollOverLastStep.Stop)"/>.
    /// </summary>
    public const string RollOverStoppedAtKey = "plantoir.app/rollOverStoppedAt";

    /// <summary>What <see cref="RollOverStoppedAtKey"/> carried, or null.</summary>
    public RollOverLastStep.Stop? RollOverStoppedAt { get; init; }

    /// <summary>
    /// The <c>_meta</c> key carrying what stopped the copy saved before a
    /// change from the menu (#1043): <see cref="Assist.BackupStopped.ToJson"/>.
    /// From the menu's server only; the text says the same words.
    /// </summary>
    public const string BackupStoppedKey = "plantoir.app/backupStopped";

    /// <summary>What <see cref="BackupStoppedKey"/> carried, or null.</summary>
    public BackupStopped? BackupStopped { get; init; }

    /// <summary>
    /// The <c>_meta</c> key for a change from the menu that could not be saved,
    /// every page put back (#1068): <see cref="SaveThatStopped.ToJson"/>.
    /// </summary>
    public const string SaveStoppedKey = "plantoir.app/saveStopped";

    /// <summary>
    /// The <c>_meta</c> key for a copy of the course that the one just saved took
    /// the place of (#1068): the menus' server deletes no backup, so the app does.
    /// </summary>
    public const string ReplacedCopyKey = "plantoir.app/replacedCopy";

    /// <summary>What <see cref="SaveStoppedKey"/> carried, or null.</summary>
    public SaveThatStopped? SaveStopped { get; init; }

    /// <summary>
    /// The <c>_meta</c> key for a change only some of which was made, and which
    /// Plantoir could not put back (#1068): <see cref="ChangeLeftPartWay.ToJson"/>.
    /// From the servers of Plantoir's own windows; the text says the same words.
    /// </summary>
    public const string LeftPartWayKey = "plantoir.app/leftPartWay";

    /// <summary>What <see cref="LeftPartWayKey"/> carried, or null.</summary>
    public ChangeLeftPartWay? LeftPartWay { get; init; }

    /// <summary>
    /// The <c>_meta</c> key for a publish or a hide from the menu whose front
    /// page could not follow (#1175): <see cref="Assist.FrontPageStillShows.ToJson"/>.
    /// The answer beside it is the change's own; from an assistant the text says it instead.
    /// </summary>
    public const string FrontPageStillShowsKey = "plantoir.app/frontPageStillShows";

    /// <summary>What <see cref="FrontPageStillShowsKey"/> carried, or null.</summary>
    public FrontPageStillShows? FrontPageStillShows { get; init; }

    /// <summary>
    /// The <c>_meta</c> key for one page published or hidden while another
    /// program saved it (#1068, ruling 223.7):
    /// <see cref="Assist.AnotherProgramChangedAPage.ToJson"/>. From the menu's
    /// server only, beside the answer; everywhere else the text says it.
    /// </summary>
    public const string AnotherProgramChangedAPageKey = "plantoir.app/anotherProgramChangedAPage";

    /// <summary>What <see cref="AnotherProgramChangedAPageKey"/> carried, or null.</summary>
    public AnotherProgramChangedAPage? AnotherProgramChangedAPage { get; init; }

    /// <summary>
    /// The <c>_meta</c> key for the number of the step a publish or a hide from
    /// the menu made on the Undo list (#1068, ruling 227.2): Cancel at Deploy
    /// takes back the hide it names, and never another change.
    /// </summary>
    public const string StepMadeKey = "plantoir.app/stepMade";

    /// <summary>What <see cref="StepMadeKey"/> carried, or null.</summary>
    public long? StepMade { get; init; }

    /// <summary>The <c>_meta</c> key for how many pages that step published or hid, pages that links led to counted: "the page" or "the pages".</summary>
    public const string PagesMovedKey = "plantoir.app/pagesMoved";

    /// <summary>What <see cref="PagesMovedKey"/> carried, or null.</summary>
    public int? PagesMoved { get; init; }

    /// <summary>
    /// The <c>_meta</c> key for the pages a publish or a hide changed, when
    /// there is more than one: the table under the assistant's answer (#1001,
    /// ruling 304.11). To every assistant, never the menu, whose table came
    /// before Go. For pages asked for by name the text names them too, for an
    /// assistant that draws its own answer.
    /// </summary>
    public const string ChangedPagesKey = "plantoir.app/changedPages";

    /// <summary>What <see cref="ChangedPagesKey"/> carried, or none.</summary>
    public IReadOnlyList<AssistChangedPages.Row> ChangedPages { get; init; } = [];

    /// <summary>
    /// The working folder was away when the call ended, so what it says of the
    /// course is not to be said (#1068, ruling 225.5). Set by <see cref="SectionVerbs"/>
    /// alone, for the menus' functions; never sent by a server.
    /// </summary>
    public FolderThatIsAway? FolderAway { get; init; }

    /// <summary>Whether the answer already says what stopped the change, in its own message.</summary>
    internal bool SaysWhatStoppedIt => RollOverStoppedAt is not null || BackupStopped is not null || SaveStopped is not null
                                       || LeftPartWay is not null || AnotherProgramChangedAPage is not null || ShownInTheWindow;

    /// <summary>How many changes the server's undo list holds after the call (<see cref="AssistWorkspace.ChangesToUndoKey"/>); null when not told.</summary>
    public int? ChangesToUndo { get; init; }

    /// <summary>Whether the call changed anything (<see cref="AssistWorkspace.ChangedKey"/>); null when not told — the menu's server alone tells.</summary>
    public bool? Changed { get; init; }

    /// <summary>
    /// The app's window has already shown the teacher this answer under its
    /// own title (#928 review 2, M3: a rebuild the window refused, shown under
    /// "Cannot Preview Yet"), so the Section menu does not show it again.
    /// </summary>
    public bool ShownInTheWindow { get; init; }

    /// <summary>The same words to both, which is most tools.</summary>
    public static AssistToolAnswer Same(string both) => new(both, both);

    /// <summary>
    /// An answer from what an MCP result carries: its text (the
    /// <paramref name="detail"/>) and its <c>_meta</c>. ONE reader of every
    /// key above, shared by the window's <c>McpClient</c> and the tests'
    /// in-process servers, so a key added here cannot be read by one and
    /// missed by the other (stack-2 plan review, M1).
    /// </summary>
    public static AssistToolAnswer FromResult(string detail, JsonNode? meta)
    {
        bool isPlan = meta?[IsPlanKey]?.GetValue<bool>() == true;
        string? summary = meta?[TeacherSummaryKey]?.GetValue<string>();
        string? backup = meta?[ConversationBackupKey]?.GetValue<string>();
        bool noPage = meta?[NoPageFoundKey]?.GetValue<bool>() == true;
        var nextClass = AssistNextClassReading.FromJson(meta?[NextClassKey]);
        var planTable = Assist.PlanTable.FromJson(meta?[PlanTableKey]);
        int? changesToUndo = meta?[AssistWorkspace.ChangesToUndoKey]?.GetValue<int>();
        bool? changed = meta?[AssistWorkspace.ChangedKey]?.GetValue<bool>();
        var answer = string.IsNullOrWhiteSpace(summary)
            ? Same(detail) with { IsPlan = isPlan, ConversationBackupPath = backup, NoPageFound = noPage }
            : new AssistToolAnswer(summary, detail, isPlan, backup, noPage);
        return answer with
        {
            NextClass = nextClass, PlanTable = planTable, ChangesToUndo = changesToUndo, Changed = changed,
            ReDateTable = Assist.ReDateTable.FromJson(meta?[ReDateTableKey]),
            OtherChanges = RollOverLastStep.RowsFromJson(meta?[OtherChangesKey]),
            RollOverStoppedAt = RollOverLastStep.StopFromJson(meta?[RollOverStoppedAtKey]),
            BackupStopped = Assist.BackupStopped.FromJson(meta?[BackupStoppedKey]),
            SaveStopped = SaveThatStopped.FromJson(meta?[SaveStoppedKey]),
            LeftPartWay = ChangeLeftPartWay.FromJson(meta?[LeftPartWayKey]),
            FrontPageStillShows = Assist.FrontPageStillShows.FromJson(meta?[FrontPageStillShowsKey]),
            AnotherProgramChangedAPage = Assist.AnotherProgramChangedAPage.FromJson(meta?[AnotherProgramChangedAPageKey]),
            ChangedPages = AssistChangedPages.RowsFromJson(meta?[ChangedPagesKey]),
            StepMade = meta?[StepMadeKey] is JsonValue made && made.TryGetValue(out long seq) ? seq : null,
            PagesMoved = meta?[PagesMovedKey] is JsonValue moved && moved.TryGetValue(out int pages) ? pages : null,
        };
    }
}
