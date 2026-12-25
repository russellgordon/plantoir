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
    public const string OnlySomeTickedPublished = "Only some of the pages you ticked were published.";
    public const string OnlySomeTickedHidden = "Only some of the pages you ticked were hidden.";
    /// <summary>At Deploy (ruling 226.1).</summary>
    public const string OnlySomeUntickedHidden = "Only some of the {nouns} you unticked were hidden.";
    public const string OnlySomeNamedPublished = "Only some of the pages you named were published.";
    public const string OnlySomeNamedHidden = "Only some of the pages you named were hidden.";
    public const string OnlyPartlyDuplicated = "The page was only partly duplicated.";
    public const string RoomOnlyPartlyMade = "Room was only partly made for {nouns}.";
    public const string OnlySomeReDated = "Only some of the {nouns} were re-dated.";
    public const string OnlyPartlyAdded = "The {noun} was only partly added.";
    public const string SeveralOnlyPartlyAdded = "The {nouns} were only partly added.";
    public const string CanPutBackOrFinish = "Plantoir can put everything back as it was, or finish the job.";
    public const string PublishedLabel = "Published";
    public const string HiddenLabel = "Hidden";
    public const string PageColumn = "Page";
    public const string NowColumn = "Now";
    public const string DoneLabel = "Done";
    public const string StillToDoLabel = "Still to do";
    public const string LikelyCause = "Likely cause";
    public const string DriveOrAnotherProgram = "The drive was disconnected, or another program changed a page";
    public const string CouldNotFinishPublishing = "Plantoir could not finish publishing “{page}”.";
    public const string CouldNotFinishHiding = "Plantoir could not finish hiding “{page}”.";
    /// <summary>The Mac's cause of one page alone; here <see cref="DriveDisconnectedOrPageInUse"/> is said in its place (ruling 225.6).</summary>
    public const string DriveDisconnected = "The drive was disconnected";
    /// <summary><c>onWindows.driveDisconnectedOrPageInUse</c>: here a page another program holds open stops a save too.</summary>
    public const string DriveDisconnectedOrPageInUse = "The drive was disconnected, or another program was using the page";
    public const string NotNowButton = "Not Now";
    public const string PutEverythingBackButton = "Put Everything Back";
    public const string FinishButton = "Finish";

    /// <summary>Every constant above, by the contract's key, for the pin.</summary>
    public static IReadOnlyDictionary<string, string> ByKey { get; } = new Dictionary<string, string>
    {
        ["onlySomePublished"] = OnlySomePublished, ["onlySomeHidden"] = OnlySomeHidden, ["onlyPartlyReady"] = OnlyPartlyReady,
        ["onlySomeTickedPublished"] = OnlySomeTickedPublished, ["onlySomeTickedHidden"] = OnlySomeTickedHidden,
        ["onlySomeUntickedHidden"] = OnlySomeUntickedHidden,
        ["onlySomeNamedPublished"] = OnlySomeNamedPublished, ["onlySomeNamedHidden"] = OnlySomeNamedHidden,
        ["onlyPartlyDuplicated"] = OnlyPartlyDuplicated, ["roomOnlyPartlyMade"] = RoomOnlyPartlyMade, ["onlySomeReDated"] = OnlySomeReDated,
        ["onlyPartlyAdded"] = OnlyPartlyAdded, ["severalOnlyPartlyAdded"] = SeveralOnlyPartlyAdded,
        ["canPutBackOrFinish"] = CanPutBackOrFinish, ["published"] = PublishedLabel, ["hidden"] = HiddenLabel,
        ["pageColumn"] = PageColumn, ["nowColumn"] = NowColumn,
        ["done"] = DoneLabel, ["stillToDo"] = StillToDoLabel, ["likelyCause"] = LikelyCause,
        ["driveOrAnotherProgram"] = DriveOrAnotherProgram, ["couldNotFinishPublishing"] = CouldNotFinishPublishing,
        ["couldNotFinishHiding"] = CouldNotFinishHiding, ["driveDisconnected"] = DriveDisconnected, ["notNowButton"] = NotNowButton,
        ["putEverythingBackButton"] = PutEverythingBackButton, ["finishButton"] = FinishButton,
    };

    // ---- Types -----------------------------------------------------------------------

    /// <summary>
    /// One row under the title. Which pages is a list of their names until it
    /// is said: <see cref="Value"/> is the only place that puts them into words,
    /// and only for an assistant (<see cref="AsSentences"/>). A teacher reads
    /// them as a table (<see cref="PageRows"/>, ruling 224.1).
    /// </summary>
    public sealed record Row
    {
        public string Label { get; }

        /// <summary>The pages the row names, by name; empty for a row that counts them, or says something else.</summary>
        public IReadOnlyList<string> Pages { get; }

        private readonly string? _words;

        public string Value => _words ?? ListOf(Pages);

        internal Row(string label, IReadOnlyList<string> pages)
        {
            Label = label;
            Pages = pages;
        }

        internal Row(string label, string words)
        {
            Label = label;
            Pages = [];
            _words = words;
        }
    }

    /// <summary>One row of the table: a page by its whole name, and what it is now, <see cref="PublishedLabel"/> or <see cref="HiddenLabel"/>.</summary>
    public sealed record PageRow(string Page, string Now);

    // ---- Stored properties -----------------------------------------------------------

    public string Title { get; private init; }

    /// <summary>What is done and what is not, then the likely cause.</summary>
    public IReadOnlyList<Row> Rows { get; }

    /// <summary>The step itself, which Put Everything Back and Finish settle.</summary>
    internal UndoLeftPartWay Left { get; }

    /// <summary>What was asked for.</summary>
    private SaveThatStopped.Change Change { get; }

    /// <summary>The course's word for its class pages.</summary>
    private ClassNoun Noun { get; }

    /// <summary>The change stopped this section's preview first, and it is owed a start once the teacher has answered.</summary>
    public bool PreviewWasStopped { get; init; }

    /// <summary>Finish found every page put back already, by another window opening the working folder say: nothing was made, and nothing is left to finish.</summary>
    public bool WasPutBackElsewhere { get; init; }

    /// <summary>
    /// A button has worked, and another program's version of a page was kept:
    /// what is said of it, once (rulings 223.9 and 224.G1). Asked for FIRST
    /// wherever a button's answer is read: then nothing of this change is left
    /// part way, and its own title is not said again. Null for every other answer.
    /// </summary>
    public AnotherProgramChangedAPage? AnotherProgramsVersion { get; init; }

    // ---- Computed properties ---------------------------------------------------------

    /// <summary>The same step of the same folder's list.</summary>
    public string Id => Left.Key;
    public string Folder => Left.Folder;
    public string CourseCode => Left.Course;
    public int Section => (int)(Left.Section ?? 0);

    /// <summary>What is true once <see cref="WasPutBackElsewhere"/>: the ordinary stop, whose Try Again makes the change from the start.</summary>
    public SaveThatStopped NotMade => new(Change.TitleFor(Noun), null);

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
            foreach (Row row in Rows) said += $" {row.Label}: {row.Value}.";
            return said;
        }
    }

    /// <summary>The same change for the model, which reads the class form (#267).</summary>
    public ChangeLeftPartWay InTheClassForm => this with { Title = TitleOf(Change, ClassNoun.Class, Left.PagesChanged) };

    /// <summary>
    /// Whether the pages are a table, a row for each (<c>table</c>, ruling
    /// 224.1): a publish or a hide that changes several pages. One page alone
    /// is said by its name in the title (ruling 224.G3), also when a whole unit
    /// was asked for; every other change is counted.
    /// </summary>
    public bool IsSaidInATable => AskedOf(Change) is not null && OnePageAlone(Change, Left.PagesChanged) is null;

    /// <summary>
    /// The table's rows, top first: File Explorer's order over the whole table,
    /// never the finished pages first. Of two pages of one name the finished
    /// one is first, and each is a row. Empty for a change that is counted.
    /// </summary>
    public IReadOnlyList<PageRow> PageRows
    {
        get
        {
            if (!IsSaidInATable) return [];
            var inOrder = new List<(PageRow Row, int Place)>();
            foreach (Row row in Rows)
                foreach (string page in row.Pages) inOrder.Add((new PageRow(page, row.Label), inOrder.Count));
            // The place breaks a tie, since the sort itself keeps no order.
            inOrder.Sort((one, other) =>
            {
                int order = StrCmpLogicalW(one.Row.Page, other.Row.Page);
                return order != 0 ? order : one.Place.CompareTo(other.Place);
            });
            var rows = new List<PageRow>();
            foreach ((PageRow row, _) in inOrder) rows.Add(row);
            return rows;
        }
    }

    /// <summary>
    /// The same as the standard dialog: Finish first and the default, Not Now
    /// last and Escape's. Pages that are a table are no fact here.
    /// </summary>
    public FactsQuestion AsQuestion
    {
        get
        {
            var facts = new List<FactsQuestionRow>();
            foreach (Row row in Rows)
                if (!IsSaidInATable || row.Pages.Count == 0) facts.Add(new FactsQuestionRow(row.Label, row.Value));
            return new FactsQuestion(Title, CanPutBackOrFinish, facts, FinishButton, NotNowButton, PutEverythingBackButton);
        }
    }

    // ---- Initializer -----------------------------------------------------------------

    private ChangeLeftPartWay(string title, SaveThatStopped.Change change, ClassNoun noun, UndoLeftPartWay left, UndoStanding standing)
    {
        Title = title;
        Change = change;
        Noun = noun;
        Left = left;
        Rows = RowsOf(change, standing, left.PagesChanged, anotherProgramWrote: left.VersionsSeen.Count > 0);
    }

    internal static ChangeLeftPartWay Of(SaveThatStopped.Change change, ClassNoun noun, UndoLeftPartWay left, UndoStanding standing) =>
        new(TitleOf(change, noun, left.PagesChanged), change, noun, left, standing);

    // ---- Functions -------------------------------------------------------------------

    /// <summary>
    /// What to say for <paramref name="error"/>, or null when it is not a step
    /// left part way. The step is then left to the teacher: only its buttons and Plantoir's own
    /// tries settle it from now on.
    /// </summary>
    internal static ChangeLeftPartWay? For(Exception error, SaveThatStopped.Change change, ClassNoun noun)
    {
        if (error is not UndoStepLeftPartWayException { Left: { } left }) return null;
        left.IsToldToTheTeacher();
        return Of(change, noun, left, left.StandingAtTheStop);
    }

    /// <summary>
    /// Whether <paramref name="error"/> says that some of the change was, or
    /// may have been, made: "Nothing was changed." is never said for it, even
    /// when the step cannot be found again to be put right.
    /// </summary>
    internal static bool IsSomeOfItMade(Exception error) => error is UndoStepLeftPartWayException or UndoStepCouldNotFinishException;

    /// <summary>The same change with its rows as the pages are now. Reads the pages, so never on the window's thread.</summary>
    internal ChangeLeftPartWay AsItStandsNow() =>
        new(Title, Change, Noun, Left, Left.StandingNow()) { PreviewWasStopped = PreviewWasStopped };

    /// <summary>The same change once a button has settled it and <paramref name="versions"/> of its pages were kept (ruling 223.9).</summary>
    internal ChangeLeftPartWay SettledWith(IReadOnlyList<UndoKeptVersion> versions) =>
        this with { AnotherProgramsVersion = AnotherProgramChangedAPage.AfterAButton(versions), PreviewWasStopped = false };

    /// <summary>The same change with <paramref name="versions"/> to be told by the next button: Plantoir's own try named them.</summary>
    internal ChangeLeftPartWay StillToTellOf(IReadOnlyList<UndoKeptVersion> versions) =>
        new(Title, Change, Noun, Left.ToTellOf(versions), Left.StandingNow()) { PreviewWasStopped = PreviewWasStopped };

    /// <summary>The pages asked for in a publish or a hide; null for any other change.</summary>
    private static SaveThatStopped.WhatWasAsked? AskedOf(SaveThatStopped.Change change) => change switch
    {
        SaveThatStopped.Change.Published(var asked) => asked,
        SaveThatStopped.Change.Hidden(var asked) => asked,
        _ => null,
    };

    /// <summary>
    /// The one page a publish or a hide changes, by name: what the step changes
    /// decides, not what was asked for (<c>saidForNote</c>). With nothing known
    /// of the step, the one page asked for. Null when there are several.
    /// </summary>
    private static string? OnePageAlone(SaveThatStopped.Change change, IReadOnlyList<string> pagesChanged)
    {
        if (AskedOf(change) is not { } asked || pagesChanged.Count > 1) return null;
        if (pagesChanged.Count == 1) return pagesChanged[0];
        return asked.IsAWholeUnit || asked.IsSeveral ? null : asked.What;
    }

    /// <summary>The title of the change (rulings 223.6, 223.8 and 224.G3), in the course's own word.</summary>
    /// <param name="pagesChanged">The pages the step changes (<see cref="UndoLeftPartWay.PagesChanged"/>); empty when it cannot be found again.</param>
    internal static string TitleOf(SaveThatStopped.Change change, ClassNoun noun, IReadOnlyList<string> pagesChanged) => change switch
    {
        SaveThatStopped.Change.Published when OnePageAlone(change, pagesChanged) is { } page => CouldNotFinishPublishing.Replace("{page}", page, StringComparison.Ordinal),
        SaveThatStopped.Change.Hidden when OnePageAlone(change, pagesChanged) is { } page => CouldNotFinishHiding.Replace("{page}", page, StringComparison.Ordinal),
        SaveThatStopped.Change.Published({ IsAWholeUnit: true } asked) => OnlySomePublished.Replace("{what}", asked.What, StringComparison.Ordinal),
        SaveThatStopped.Change.Hidden({ IsAWholeUnit: true } asked) => OnlySomeHidden.Replace("{what}", asked.What, StringComparison.Ordinal),
        SaveThatStopped.Change.MadeReady(var course, var section) => OnlyPartlyReady
            .Replace("{section}", section.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{course}", course, StringComparison.Ordinal),
        SaveThatStopped.Change.Published(var asked) => asked.IsWhatWasTicked ? OnlySomeTickedPublished : OnlySomeNamedPublished,
        // One class unticked, also when a page it links to was to be hidden with it: there is no "some" of one class (ruling 226.1).
        SaveThatStopped.Change.Hidden({ IsUntickedAtDeploy: true, IsSeveral: false } asked) => CouldNotFinishHiding.Replace("{page}", asked.What, StringComparison.Ordinal),
        SaveThatStopped.Change.Hidden({ IsUntickedAtDeploy: true }) => InTheCoursesWord(OnlySomeUntickedHidden, noun),
        SaveThatStopped.Change.Hidden(var asked) => asked.IsWhatWasTicked ? OnlySomeTickedHidden : OnlySomeNamedHidden,
        SaveThatStopped.Change.Duplicated => OnlyPartlyDuplicated,
        SaveThatStopped.Change.MadeRoom => InTheCoursesWord(RoomOnlyPartlyMade, noun),
        SaveThatStopped.Change.ReDated => InTheCoursesWord(OnlySomeReDated, noun),
        SaveThatStopped.Change.Added(> 1) => InTheCoursesWord(SeveralOnlyPartlyAdded, noun),
        SaveThatStopped.Change.Added => InTheCoursesWord(OnlyPartlyAdded, noun),
        _ => throw new System.Diagnostics.UnreachableException(),
    };

    private static string InTheCoursesWord(string title, ClassNoun noun) => title
        .Replace("{nouns}", noun == ClassNoun.Meeting ? "meetings" : "classes", StringComparison.Ordinal)
        .Replace("{noun}", noun == ClassNoun.Meeting ? "meeting" : "class", StringComparison.Ordinal);

    /// <param name="anotherProgramWrote">Something another program wrote is beside a page (<c>mayPutBackSilently</c>).</param>
    internal static IReadOnlyList<Row> RowsOf(SaveThatStopped.Change change, UndoStanding standing, IReadOnlyList<string> pagesChanged, bool anotherProgramWrote)
    {
        // One page alone has its name in the title, and the likely cause and no other row (ruling 224.G3; 225.6).
        if (OnePageAlone(change, pagesChanged) is not null)
            return [new Row(LikelyCause, anotherProgramWrote ? DriveOrAnotherProgram : DriveDisconnectedOrPageInUse)];
        List<string> done = PageNames(standing.Done);
        List<string> stillToDo = PageNames(standing.StillToDo);
        (string doneLabel, string stillToDoLabel, bool areCounted) = change switch
        {
            SaveThatStopped.Change.Published => (PublishedLabel, HiddenLabel, false),
            SaveThatStopped.Change.Hidden => (HiddenLabel, PublishedLabel, false),
            _ => (DoneLabel, StillToDoLabel, true),
        };
        Row RowFor(string label, List<string> pages) =>
            areCounted ? new Row(label, StartOfYearWording.PagesCounted(pages.Count)) : new Row(label, pages);
        var rows = new List<Row>();
        if (done.Count > 0) rows.Add(RowFor(doneLabel, done));
        if (stillToDo.Count > 0) rows.Add(RowFor(stillToDoLabel, stillToDo));
        rows.Add(new Row(LikelyCause, DriveOrAnotherProgram));
        return rows;
    }

    private static List<string> PageNames(IReadOnlyList<string> paths) => paths.Select(SaveThatStopped.PageName).OfType<string>().ToList();

    /// <summary>"Unit 3, Day 2 and Day 3": in File Explorer's order, a unit named once for the pages of it that follow one another.</summary>
    internal static string ListOf(IReadOnlyList<string> pages)
    {
        var inOrder = new List<string>(pages);
        inOrder.Sort(InFileExplorersOrder);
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

    /// <summary>File Explorer's own order of two names.</summary>
    internal static int InFileExplorersOrder(string one, string other) => StrCmpLogicalW(one, other);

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
            ["kept"] = ListAsJson(Left.KeptOriginals), ["newNames"] = NamesAsJson(Left.NewNames), ["isAMeeting"] = Noun == ClassNoun.Meeting,
            ["mayBePutBackSilently"] = Left.MayBePutBackSilently, ["plantoirsOwn"] = ListAsJson(Left.PlantoirsOwn),
            ["versionsSeen"] = new JsonArray(Left.VersionsSeen.Select(seen => (JsonNode?)new JsonObject { ["page"] = seen.Page, ["sha"] = seen.Sha }).ToArray()),
        };
        switch (Change)
        {
            case SaveThatStopped.Change.Published(var asked): sent["change"] = "published"; Send(asked); break;
            case SaveThatStopped.Change.Hidden(var asked): sent["change"] = "hidden"; Send(asked); break;
            case SaveThatStopped.Change.MadeReady(var shown, _): sent["change"] = "madeReady"; sent["what"] = shown; break;
            case SaveThatStopped.Change.Duplicated: sent["change"] = "duplicated"; break;
            case SaveThatStopped.Change.MadeRoom: sent["change"] = "madeRoom"; break;
            case SaveThatStopped.Change.ReDated: sent["change"] = "reDated"; break;
            case SaveThatStopped.Change.Added(var count): sent["change"] = "added"; sent["count"] = count; break;
        }
        return sent;

        void Send(SaveThatStopped.WhatWasAsked asked)
        {
            sent["what"] = asked.What;
            sent["isAWholeUnit"] = asked.IsAWholeUnit;
            sent["isSeveral"] = asked.IsSeveral;
            sent["isFromASheet"] = asked.IsFromASheet;
            sent["isUntickedAtDeploy"] = asked.IsUntickedAtDeploy;
        }
    }

    /// <summary>Back out of a <c>_meta</c> value; null when missing or not this shape, and the text is then shown.</summary>
    public static ChangeLeftPartWay? FromJson(JsonNode? node)
    {
        if (node is not JsonObject sent || NumberOf(sent["seq"]) is not { } seq || NumberOf(sent["process"]) is not { } process
            || TextOf(sent["folder"]) is not { } folder || TextOf(sent["course"]) is not { } course
            || NumberOf(sent["section"]) is not { } section) return null;
        string? what = TextOf(sent["what"]);
        SaveThatStopped.WhatWasAsked? asked = what is null ? null
            : new SaveThatStopped.WhatWasAsked(what, IsTrue(sent["isSeveral"]))
            {
                IsAWholeUnit = IsTrue(sent["isAWholeUnit"]), IsFromASheet = IsTrue(sent["isFromASheet"]),
                IsUntickedAtDeploy = IsTrue(sent["isUntickedAtDeploy"]),
            };
        SaveThatStopped.Change? change = TextOf(sent["change"]) switch
        {
            "published" when asked is not null => new SaveThatStopped.Change.Published(asked),
            "hidden" when asked is not null => new SaveThatStopped.Change.Hidden(asked),
            "madeReady" when what is not null => new SaveThatStopped.Change.MadeReady(what, (int)section),
            "duplicated" => new SaveThatStopped.Change.Duplicated(),
            "madeRoom" => new SaveThatStopped.Change.MadeRoom((int)section),
            "reDated" => new SaveThatStopped.Change.ReDated((int)section),
            "added" when NumberOf(sent["count"]) is { } count => new SaveThatStopped.Change.Added((int)count),
            _ => null,
        };
        if (change is null) return null;
        var left = new UndoLeftPartWay(seq, process, folder, course, section)
        {
            KeptOriginals = ListOfText(sent["kept"]),
            MayBePutBackSilently = IsTrue(sent["mayBePutBackSilently"]),
            PlantoirsOwn = ListOfText(sent["plantoirsOwn"]),
            VersionsSeen = VersionsOf(sent["versionsSeen"]),
            NewNames = NamesOf(sent["newNames"]),
            StandingAtTheStop = new UndoStanding(ListOfText(sent["done"]), ListOfText(sent["stillToDo"])),
        };
        return Of(change, IsTrue(sent["isAMeeting"]) ? ClassNoun.Meeting : ClassNoun.Class, left, left.StandingAtTheStop);
    }

    private static JsonObject NamesAsJson(IReadOnlyDictionary<string, string> newNames)
    {
        var sent = new JsonObject();
        foreach ((string oldPlace, string newPlace) in newNames) sent[oldPlace] = newPlace;
        return sent;
    }

    private static IReadOnlyDictionary<string, string> NamesOf(JsonNode? node)
    {
        var newNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (node is not JsonObject sent) return newNames;
        foreach ((string oldPlace, JsonNode? newPlace) in sent)
        {
            if (TextOf(newPlace) is { } place) newNames[oldPlace] = place;
        }
        return newNames;
    }

    private static IReadOnlyList<UndoVersionSeen> VersionsOf(JsonNode? node)
    {
        var seen = new List<UndoVersionSeen>();
        if (node is not JsonArray sent) return seen;
        foreach (JsonNode? one in sent)
        {
            if (one is JsonObject version && TextOf(version["page"]) is { } page && TextOf(version["sha"]) is { } sha) seen.Add(new UndoVersionSeen(page, sha));
        }
        return seen;
    }

    private static bool IsTrue(JsonNode? node) => node is JsonValue value && value.TryGetValue(out bool isIt) && isIt;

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
