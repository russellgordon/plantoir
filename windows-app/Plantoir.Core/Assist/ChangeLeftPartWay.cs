using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Assist;

/// <summary>
/// What a teacher reads when only some of a change was made and Plantoir could
/// not put it back by itself (#1068; page four, drawings 25b, 25c and 26b; the
/// mac's <c>ChangeLeftPartWay</c>): what is done, what is not, the likely
/// cause, and the ways out. <c>shared-rules.json</c> →
/// <c>undo.savesOfSeveralPages.whenPuttingBackFails</c>.
/// </summary>
public sealed record ChangeLeftPartWay
{
    // ---- The contract's words --------------------------------------------------------

    public const string OnlySomePublished = "Only some of {what} was published.";
    public const string OnlySomeHidden = "Only some of {what} was hidden.";
    public const string OnlyPartlyReady = "{course} Section {section} is only partly ready for the start of the year.";
    public const string CanPutBackOrFinish = "Plantoir can put everything back as it was, or finish the job.";
    public const string PublishedLabel = "Published";
    public const string HiddenLabel = "Hidden";
    public const string DoneLabel = "Done";
    public const string StillToDoLabel = "Still to do";
    public const string LikelyCause = "Likely cause";
    public const string DriveOrAnotherProgram = "The drive was disconnected, or another program changed a page";
    public const string NotNowButton = "Not Now";
    public const string PutEverythingBackButton = "Put Everything Back";
    public const string FinishButton = "Finish";

    /// <summary>Every constant above, by the contract's key, for the pin.</summary>
    public static IReadOnlyDictionary<string, string> ByKey { get; } = new Dictionary<string, string>
    {
        ["onlySomePublished"] = OnlySomePublished, ["onlySomeHidden"] = OnlySomeHidden, ["onlyPartlyReady"] = OnlyPartlyReady,
        ["canPutBackOrFinish"] = CanPutBackOrFinish, ["published"] = PublishedLabel, ["hidden"] = HiddenLabel,
        ["done"] = DoneLabel, ["stillToDo"] = StillToDoLabel, ["likelyCause"] = LikelyCause,
        ["driveOrAnotherProgram"] = DriveOrAnotherProgram, ["notNowButton"] = NotNowButton,
        ["putEverythingBackButton"] = PutEverythingBackButton, ["finishButton"] = FinishButton,
    };

    // ---- Stored properties -----------------------------------------------------------

    public string Title { get; }

    /// <summary>What is done and what is not, then the likely cause.</summary>
    public IReadOnlyList<FactsQuestionRow> Rows { get; }

    /// <summary>The step itself, which Put Everything Back and Finish settle.</summary>
    internal UndoLeftPartWay Left { get; }

    /// <summary>What was asked for.</summary>
    private SaveThatStopped.Change Change { get; }

    /// <summary>The change stopped this section's preview first, and it is owed a start once the teacher has answered.</summary>
    public bool PreviewWasStopped { get; init; }

    /// <summary>Finish found every page put back already, by another window opening the working folder say: nothing was made, and nothing is left to finish.</summary>
    public bool WasPutBackElsewhere { get; init; }

    // ---- Computed properties ---------------------------------------------------------

    /// <summary>The same step of the same folder's list.</summary>
    public string Id => Left.Key;
    public string Folder => Left.Folder;
    public string CourseCode => Left.Course;
    public int Section => (int)(Left.Section ?? 0);

    /// <summary>What is true once <see cref="WasPutBackElsewhere"/>: the ordinary stop, whose Try Again makes the change from the start.</summary>
    public SaveThatStopped NotMade => new(Change.TitleFor(ClassNoun.Class), null);

    /// <summary>
    /// The same facts for an assistant. An outside one is not told that
    /// Plantoir can still put them right: its change has no list to do it from.
    /// </summary>
    public string AsSentences
    {
        get
        {
            string said = Title;
            if (!Left.IsOnAListOfItsOwn) said += " " + CanPutBackOrFinish;
            foreach (FactsQuestionRow row in Rows) said += $" {row.Label}: {row.Value}.";
            return said;
        }
    }

    /// <summary>The same as the standard dialog: Finish first and the default, Not Now last and Escape's.</summary>
    public FactsQuestion AsQuestion => new(Title, CanPutBackOrFinish, Rows, FinishButton, NotNowButton, PutEverythingBackButton);

    // ---- Initializer -----------------------------------------------------------------

    private ChangeLeftPartWay(string title, SaveThatStopped.Change change, UndoLeftPartWay left, UndoStanding standing)
    {
        Title = title;
        Change = change;
        Left = left;
        Rows = RowsOf(change, standing);
    }

    /// <summary>Null for a change that has no such title in the contract (<c>saidFor</c>).</summary>
    internal static ChangeLeftPartWay? Of(SaveThatStopped.Change change, UndoLeftPartWay left, UndoStanding standing) =>
        TitleOf(change) is { } title ? new ChangeLeftPartWay(title, change, left, standing) : null;

    // ---- Functions -------------------------------------------------------------------

    /// <summary>
    /// What to say for <paramref name="error"/>, or null when it is not a step
    /// left part way, or is one of a change with no words of its own here. The
    /// step is then left to the teacher: only its buttons and Plantoir's own
    /// tries settle it from now on.
    /// </summary>
    internal static ChangeLeftPartWay? For(Exception error, SaveThatStopped.Change change)
    {
        if (error is not UndoStepLeftPartWayException { Left: { } left } || Of(change, left, left.StandingAtTheStop) is not { } said) return null;
        left.IsToldToTheTeacher();
        return said;
    }

    /// <summary>
    /// Whether <paramref name="error"/> says that some of the change was, or
    /// may have been, made: "Nothing was changed." is never said for it, even
    /// when the step cannot be found again to be put right.
    /// </summary>
    internal static bool IsSomeOfItMade(Exception error) => error is UndoStepLeftPartWayException or UndoStepCouldNotFinishException;

    /// <summary>The same change with its rows as the pages are now. Reads the pages, so never on the window's thread.</summary>
    internal ChangeLeftPartWay AsItStandsNow() =>
        new(Title, Change, Left, Left.StandingNow()) { PreviewWasStopped = PreviewWasStopped };

    internal static string? TitleOf(SaveThatStopped.Change change) => change switch
    {
        SaveThatStopped.Change.Published({ IsAWholeUnit: true } asked) => OnlySomePublished.Replace("{what}", asked.What, StringComparison.Ordinal),
        SaveThatStopped.Change.Hidden({ IsAWholeUnit: true } asked) => OnlySomeHidden.Replace("{what}", asked.What, StringComparison.Ordinal),
        SaveThatStopped.Change.MadeReady(var course, var section) => OnlyPartlyReady
            .Replace("{section}", section.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{course}", course, StringComparison.Ordinal),
        _ => null,
    };

    internal static IReadOnlyList<FactsQuestionRow> RowsOf(SaveThatStopped.Change change, UndoStanding standing)
    {
        List<string> done = PageNames(standing.Done);
        List<string> stillToDo = PageNames(standing.StillToDo);
        (string doneLabel, string stillToDoLabel, bool areCounted) = change switch
        {
            SaveThatStopped.Change.Published => (PublishedLabel, HiddenLabel, false),
            SaveThatStopped.Change.Hidden => (HiddenLabel, PublishedLabel, false),
            _ => (DoneLabel, StillToDoLabel, true),
        };
        string Value(List<string> pages) => areCounted ? StartOfYearWording.PagesCounted(pages.Count) : ListOf(pages);
        var rows = new List<FactsQuestionRow>();
        if (done.Count > 0) rows.Add(new FactsQuestionRow(doneLabel, Value(done)));
        if (stillToDo.Count > 0) rows.Add(new FactsQuestionRow(stillToDoLabel, Value(stillToDo)));
        rows.Add(new FactsQuestionRow(LikelyCause, DriveOrAnotherProgram));
        return rows;
    }

    private static List<string> PageNames(IReadOnlyList<string> paths) => paths.Select(SaveThatStopped.PageName).OfType<string>().ToList();

    /// <summary>"Unit 3, Day 2 and Day 3": in File Explorer's order, a unit named once for the pages of it that follow one another.</summary>
    internal static string ListOf(IReadOnlyList<string> pages)
    {
        var inOrder = new List<string>(pages);
        inOrder.Sort(StrCmpLogicalW);
        var names = new List<string>();
        string? unitBefore = null;
        foreach (string page in inOrder)
        {
            string? unit = null;
            string name = page;
            int comma = page.IndexOf(", ", StringComparison.Ordinal);
            if (comma >= 0)
            {
                unit = page[..comma];
                if (unit == unitBefore) name = page[(comma + 2)..];
            }
            unitBefore = unit;
            names.Add(name);
        }
        return names.Count < 2 ? names.FirstOrDefault() ?? "" : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1];
    }

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int StrCmpLogicalW(string one, string other);

    // ---- From a server to the window -------------------------------------------------

    /// <summary>As it travels in <c>_meta</c> (<see cref="AssistToolAnswer.LeftPartWayKey"/>).</summary>
    public JsonObject ToJson()
    {
        var sent = new JsonObject
        {
            ["seq"] = Left.Seq, ["process"] = Left.Process, ["folder"] = Left.Folder, ["course"] = Left.Course, ["section"] = Left.Section,
            ["done"] = ListAsJson(Left.StandingAtTheStop.Done), ["stillToDo"] = ListAsJson(Left.StandingAtTheStop.StillToDo),
            ["kept"] = ListAsJson(Left.KeptOriginals),
        };
        switch (Change)
        {
            case SaveThatStopped.Change.Published(var asked): sent["change"] = "published"; sent["what"] = asked.What; break;
            case SaveThatStopped.Change.Hidden(var asked): sent["change"] = "hidden"; sent["what"] = asked.What; break;
            case SaveThatStopped.Change.MadeReady(var shown, _): sent["change"] = "madeReady"; sent["what"] = shown; break;
        }
        return sent;
    }

    /// <summary>Back out of a <c>_meta</c> value; null when missing or not this shape, and the text is then shown.</summary>
    public static ChangeLeftPartWay? FromJson(JsonNode? node)
    {
        if (node is not JsonObject sent || NumberOf(sent["seq"]) is not { } seq || NumberOf(sent["process"]) is not { } process
            || TextOf(sent["folder"]) is not { } folder || TextOf(sent["course"]) is not { } course
            || NumberOf(sent["section"]) is not { } section || TextOf(sent["what"]) is not { } what) return null;
        var asked = new SaveThatStopped.WhatWasAsked(what, false) { IsAWholeUnit = true };
        SaveThatStopped.Change? change = TextOf(sent["change"]) switch
        {
            "published" => new SaveThatStopped.Change.Published(asked),
            "hidden" => new SaveThatStopped.Change.Hidden(asked),
            "madeReady" => new SaveThatStopped.Change.MadeReady(what, (int)section),
            _ => null,
        };
        if (change is null) return null;
        var left = new UndoLeftPartWay(seq, process, folder, course, section)
        {
            KeptOriginals = ListOfText(sent["kept"]),
            StandingAtTheStop = new UndoStanding(ListOfText(sent["done"]), ListOfText(sent["stillToDo"])),
        };
        return Of(change, left, left.StandingAtTheStop);
    }

    private static JsonArray ListAsJson(IReadOnlyList<string> texts) => new(texts.Select(text => (JsonNode?)text).ToArray());

    private static IReadOnlyList<string> ListOfText(JsonNode? node) =>
        node is JsonArray listed ? listed.Select(TextOf).OfType<string>().ToList() : [];

    private static string? TextOf(JsonNode? node) => node is JsonValue value && value.TryGetValue(out string? text) ? text : null;

    private static long? NumberOf(JsonNode? node)
    {
        if (node is not JsonValue value) return null;
        return value.TryGetValue(out long number) ? number : value.TryGetValue(out int small) ? small : null;
    }
}
