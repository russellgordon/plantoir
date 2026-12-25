using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #899 W7b2-4: every write of a course's How I Teach page is ONE step
/// through the door, held by the course (<c>holds: course</c>, no section):
/// Write How I Teach (<c>write_how_i_teach</c>, key <c>writeHowITeach</c>)
/// and Start the How I Teach Page (Course Settings' row, key
/// <c>startHowITeachPage</c>, made by <c>sheet</c>), the mac's
/// <c>write_how_i_teach</c> step and <c>HowITeachPage.startOrFind</c>.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoHowITeachStepTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-undo-how-i-teach-");
    private readonly UndoHistory _today = new();

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string ListFolder => Path.Combine(_root, "state", "undo");
    private string CourseFolder => Path.Combine(Folder, "courses", "ICS3U");
    private string PagePath => Path.Combine(CourseFolder, HowITeachPage.FileName);

    // ---- Initializer ---------------------------------------------------------------

    public UndoHowITeachStepTests()
    {
        Directory.CreateDirectory(Path.Combine(CourseFolder, "section1", "All Classes"));
        File.WriteAllText(Path.Combine(Folder, Workspace.MarkerLauncher), "");
        File.WriteAllText(Path.Combine(CourseFolder, "course_config.json"),
            "{\"course_code\":\"ICS3U\",\"course_name\":\"A course\",\"num_sections\":1,\"section_numbers\":[1],\"per_section_folders\":[\"All Classes\"],\"per_section_files\":[]}");
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private UndoForThisProcess List() => new(ListFolder, null);

    private AssistWorkspace Open(UndoSeams? seams = null, AssistSurface surface = AssistSurface.LocalWindow) => new(Folder, new FakeLauncher(), undo: _today)
    {
        Surface = surface,
        UndoList = List(),
        UndoSeams = seams,
    };

    private (HowITeachSettingsRow.Outcome Outcome, string? Path, string? Problem) Press(UndoSeams? seams = null)
    {
        UndoForThisProcess list = List();
        UndoDoor door = new(list.Journal, list.Maintainers, seams: seams, trail: list.Trail);
        return HowITeachSettingsRow.Press(CourseFolder, "ICS3U", betweenTheLookAndTheWrite: null, list, door);
    }

    private List<JsonObject> Steps()
    {
        var steps = new List<JsonObject>();
        if (!Directory.Exists(ListFolder)) return steps;
        foreach (string segment in Directory.EnumerateFiles(ListFolder, "journal-*.jsonl").Order(StringComparer.Ordinal))
        {
            foreach (string line in File.ReadAllLines(segment))
            {
                if (JsonNode.Parse(line) is JsonObject read && (string?)read["event"] == "begin") steps.Add(read["step"]!.AsObject());
            }
        }
        return steps;
    }

    /// <summary>Another program saves its own page at the path just before the swap.</summary>
    private static UndoSeams TheirPageAppearsBeforeTheSwap(string theirs) => new()
    {
        BeforeEachSwap = (_, fullPath) => File.WriteAllText(fullPath, theirs),
    };

    [Fact]
    public void WriteHowITeachIsOneStepHeldByTheCourse()
    {
        Open().WriteHowITeach("ICS3U", "I start every class with a question.", "");

        JsonObject step = Assert.Single(Steps());
        Assert.Equal("writeHowITeach", (string?)step["action"]!["key"]);
        Assert.StartsWith("builtInAssistant:", (string?)step["madeBy"]);
        Assert.Equal("course", (string?)step["holds"]);
        Assert.Equal("ICS3U", (string?)step["course"]);
        Assert.Null(step["section"]);
        Assert.Equal(HowITeachPage.NewPageText("I start every class with a question."), File.ReadAllText(PagePath));
        Assert.Single(_today.Entries);
    }

    [Fact]
    public void StartTheHowITeachPageIsOneStepMadeByTheSheet()
    {
        var (outcome, page, problem) = Press();

        Assert.Equal(HowITeachSettingsRow.Outcome.Created, outcome);
        Assert.Equal(PagePath, page);
        Assert.Null(problem);
        JsonObject step = Assert.Single(Steps());
        Assert.Equal("startHowITeachPage", (string?)step["action"]!["key"]);
        Assert.Equal("sheet", (string?)step["madeBy"]);
        Assert.Equal("course", (string?)step["holds"]);
        Assert.Null(step["section"]);
        Assert.Equal(HowITeachSettingsRow.CreatedBytes, File.ReadAllText(PagePath));
    }

    [Fact]
    public void APageThatAppearedBeforeTheSwapIsNeverWrittenOverByTheTool()
    {
        var refusal = Assert.Throws<AssistRefusal>(() =>
            Open(TheirPageAppearsBeforeTheSwap("Mine, just now.\n")).WriteHowITeach("ICS3U", "Words.", ""));

        Assert.Equal(AssistWording.HowITeachChangedSincePlanned("ICS3U"), refusal.Message);
        Assert.Equal("Mine, just now.\n", File.ReadAllText(PagePath));
        Assert.Empty(_today.Entries);
    }

    [Fact]
    public void APageThatAppearedBeforeTheSwapIsOpenedByTheRow()
    {
        var (outcome, page, problem) = Press(TheirPageAppearsBeforeTheSwap("Mine, just now.\n"));

        Assert.Equal(HowITeachSettingsRow.Outcome.Opened, outcome);
        Assert.Equal(PagePath, page);
        Assert.Null(problem);
        Assert.Equal("Mine, just now.\n", File.ReadAllText(PagePath));
    }

    private static JsonNode SavesOfSeveralPages => ContractLoader.LoadJson("shared-rules.json")["undo"]!["savesOfSeveralPages"]!;

    private static string Opening => SavesOfSeveralPages["anAssistantsOtherChanges"]!["openings"]!["writeHowITeach"]!.ToString();

    /// <summary>The opening, that the disk is full, and to ask again (rulings 222.1 and 222.15).</summary>
    private static string OnAFullDisk => Opening + " " + SavesOfSeveralPages["aFullDisk"]!["asAnAssistant"]!["windows"];

    /// <summary>The disk full at the Undo list, which is written before the page. MUST FAIL with "Nothing was saved: …" back.</summary>
    [Fact]
    public void AFullUndoListSaysTheDiskIsFull()
    {
        var full = new UndoSeams { AsTheBeginIsWritten = () => throw new IOException("what Windows says", unchecked((int)0x80070070)) };
        Assert.Equal(OnAFullDisk, Assert.Throws<AssistRefusal>(() => Open(full).WriteHowITeach("ICS3U", "Words.", "")).Message);
        Assert.False(File.Exists(PagePath));
    }

    /// <summary>
    /// The teacher's own page, read-only: named, with what to do, and to ask
    /// again (ruling 222.15). MUST FAIL with the general sentence.
    /// </summary>
    [Fact]
    public void APageThatIsReadOnlySaysSoAndHowToPutItRight()
    {
        Assert.Equal(HowITeachSettingsRow.Outcome.Created, Press().Outcome);
        File.SetAttributes(PagePath, FileAttributes.ReadOnly);
        AssistRefusal refusal;
        try { refusal = Assert.Throws<AssistRefusal>(() => Open().WriteHowITeach("ICS3U", "Words.", "")); }
        finally { File.SetAttributes(PagePath, FileAttributes.Normal); }

        string whatToDo = SavesOfSeveralPages["aPageLockedOrReadOnly"]!["asAnAssistant"]!["aPage"]!["readOnly"]!["windows"]!.ToString();
        Assert.Equal(Opening + " " + whatToDo.Replace("{page}", "How I Teach"), refusal.Message);
        Assert.Equal(HowITeachSettingsRow.CreatedBytes, File.ReadAllText(PagePath));
    }

    [Fact]
    public void APageThatCannotBeWrittenChangesNothing()
    {
        var unwritable = new UndoSeams { StagingWriteFailsAt = index => index == 0 };

        var refusal = Assert.Throws<AssistRefusal>(() => Open(unwritable).WriteHowITeach("ICS3U", "Words.", ""));
        Assert.Equal(OnAFullDisk, refusal.Message);
        Assert.False(File.Exists(PagePath));
        Assert.Empty(_today.Entries);

        var (outcome, page, problem) = Press(unwritable);
        Assert.Equal(HowITeachSettingsRow.Outcome.CouldNotCreate, outcome);
        Assert.Null(page);
        Assert.StartsWith(HowITeachSettingsRow.CouldNotCreate(""), problem);
        Assert.False(File.Exists(PagePath));
        Assert.Equal(["course_config.json"], FileNamesIn(CourseFolder));
    }

    private static List<string> FileNamesIn(string folder)
    {
        var names = new List<string>();
        foreach (string file in Directory.GetFiles(folder)) names.Add(Path.GetFileName(file));
        return names;
    }

    /// <summary>Another program saves the page as it is swapped in, and what it saved cannot be put back.</summary>
    /// <param name="saves">What the other program saves.</param>
    /// <param name="savesAgain">What it saves once more, over the new content, before Plantoir looks; null for nothing.</param>
    private static UndoSeams AnotherSave(string saves, string? savesAgain = null)
    {
        string page = "";
        return new UndoSeams
        {
            BetweenKeepingAndRenaming = (_, fullPath) =>
            {
                page = fullPath;
                SaveInPlace(fullPath, saves);
            },
            PutBackFailsAt = index =>
            {
                if (index == 0 && savesAgain is not null) SaveInPlace(page, savesAgain);
                return index == 0;
            },
        };
    }

    private static void SaveInPlace(string fullPath, string text)
    {
        using var inPlace = new FileStream(fullPath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        byte[] bytes = System.Text.Encoding.UTF8.GetBytes(text);
        inPlace.Write(bytes);
        inPlace.SetLength(bytes.Length);
    }

    /// <summary>The page's own words, written once; its mark.</summary>
    private string FirstWords()
    {
        Open().WriteHowITeach("ICS3U", "First words.", "");
        return HowITeachPage.MarkOf(File.ReadAllBytes(PagePath))!;
    }

    private static string Wording(string key) => ContractLoader.LoadJson("assist-wording.json")["wording"]![key]!.ToString();

    /// <summary>
    /// <c>howITeachPage.tools.whenAnotherChangeArrives</c> (#1068), at every
    /// door: the page holds the new text, the other program's words are in a
    /// page the teacher can see, no hidden file is left, and the answer says
    /// so, never that only part was changed.
    /// </summary>
    [Theory]
    [InlineData(AssistSurface.LocalWindow)]
    [InlineData(AssistSurface.Outside)]
    public void AWriteOverAnotherSaveKeepsTheOtherVersionWhereItCanBeSeen(AssistSurface surface)
    {
        string mark = FirstWords();
        string newPage = HowITeachPage.ReplacedPageText(File.ReadAllText(PagePath), "Second words.");
        int entriesBefore = _today.Entries.Count;

        AssistResult answered = Open(AnotherSave("Theirs.\n"), surface).WriteHowITeach("ICS3U", "Second words.", mark);

        Assert.Equal(Wording("howITeachAnotherChange") + " " + Wording("howITeachOtherVersionKept").Replace("{kept}", "How I Teach (kept by Undo)"),
                     answered.Message);
        Assert.Equal(newPage, File.ReadAllText(PagePath));
        string kept = Path.Combine(CourseFolder, "How I Teach (kept by Undo).md");
        Assert.Equal("Theirs.\n", File.ReadAllText(kept));
        Assert.False(File.GetAttributes(kept).HasFlag(FileAttributes.Hidden), "File Explorer would not show the kept page");
        Assert.Empty(Directory.GetFiles(CourseFolder, "*" + UndoSwap.StagedMarker + "*"));
        Assert.Equal(entriesBefore + 1, _today.Entries.Count);
    }

    /// <summary>Both programs saved the same words: nothing is kept, and nothing is said of a second version (#1068).</summary>
    [Fact]
    public void AWriteOverTheSameSaveKeepsNothing()
    {
        string mark = FirstWords();
        string newPage = HowITeachPage.ReplacedPageText(File.ReadAllText(PagePath), "Second words.");
        List<string> namesBefore = FileNamesIn(CourseFolder);

        AssistResult answered = Open(AnotherSave(newPage)).WriteHowITeach("ICS3U", "Second words.", mark);

        Assert.Equal(Wording("howITeachAnotherChange"), answered.Message);
        Assert.Equal(newPage, File.ReadAllText(PagePath));
        Assert.Equal(namesBefore, FileNamesIn(CourseFolder));
    }

    /// <summary>The other program saved once more, over the new text: nothing of this write is in the page, and the answer says it changed since (#1068).</summary>
    [Fact]
    public void AWriteOverAPageSavedAgainSaysItChangedSince()
    {
        string mark = FirstWords();
        int entriesBefore = _today.Entries.Count;

        var refusal = Assert.Throws<AssistRefusal>(() =>
            Open(AnotherSave("Theirs.\n", savesAgain: "Theirs again.\n")).WriteHowITeach("ICS3U", "Second words.", mark));

        Assert.Equal(AssistWording.HowITeachChangedSincePlanned("ICS3U"), refusal.Message);
        Assert.Equal("Theirs again.\n", File.ReadAllText(PagePath));
        Assert.Equal(entriesBefore, _today.Entries.Count);
    }

    /// <summary>The names Plantoir gives a kept How I Teach page are ones the build keeps off the website (<c>howITeachPage.keptByUndo</c>, #1068).</summary>
    [Fact]
    public void TheKeptPagesNamesAreKeptOffTheWebsite()
    {
        var keptOff = new List<string>();
        foreach (JsonNode? row in ContractLoader.LoadJson("shared-rules.json")["howITeachPage"]!["keptByUndo"]!["cases"]!.AsArray())
        {
            if (row!["keptOffTheWebsite"]!.GetValue<bool>()) keptOff.Add(row["name"]!.ToString());
        }
        foreach (int number in new[] { 1, 2, 12 })
            Assert.Contains(UndoSwap.VisibleName(HowITeachPage.FileName, number, isAPage: true), keptOff);
    }

    /// <summary>
    /// A page that appears in the last instant, after the door's check and
    /// before its rename: the rename refuses it ("in use" to the door), the
    /// page is not written over, and the tool says today's sentence, as for
    /// one that appeared a moment earlier (review 1, LOW 2).
    /// </summary>
    [Fact]
    public void APageThatAppearedJustBeforeTheRenameIsSaidAsAppearedMeanwhile()
    {
        var lastInstant = new UndoSeams { BetweenKeepingAndRenaming = (_, fullPath) => File.WriteAllText(fullPath, "Mine, just now.\n") };

        var refusal = Assert.Throws<AssistRefusal>(() => Open(lastInstant).WriteHowITeach("ICS3U", "Words.", ""));

        Assert.Equal("Mine, just now.\n", File.ReadAllText(PagePath));
        Assert.Equal(AssistWording.HowITeachChangedSincePlanned("ICS3U"), refusal.Message);
        Assert.Empty(_today.Entries);
    }

    /// <summary>
    /// A page the teacher started (no words yet) that the door refuses for
    /// another reason, here a full disk: the plan saw that page, so it did not
    /// appear, and the refusal says its own reason, never today's
    /// changed-since sentence (review 2, MEDIUM).
    /// </summary>
    [Fact]
    public void AStartedPageRefusedForAnotherReasonSaysNothingWasSaved()
    {
        Assert.Equal(HowITeachSettingsRow.Outcome.Created, Press().Outcome);
        var unwritable = new UndoSeams { StagingWriteFailsAt = index => index == 0 };

        var refusal = Assert.Throws<AssistRefusal>(() => Open(unwritable).WriteHowITeach("ICS3U", "Words.", ""));

        // The whole sentence, its reason included (review 3, LOW): a wrong
        // reason after the right opening would pass a StartsWith.
        Assert.Equal(OnAFullDisk, refusal.Message);
        Assert.NotEqual(AssistWording.HowITeachChangedSincePlanned("ICS3U"), refusal.Message);
        Assert.Equal(HowITeachSettingsRow.CreatedBytes, File.ReadAllText(PagePath));
    }

    [Fact]
    public void TheSameWordsAgainMakeNoStepAndNoWrite()
    {
        Open().WriteHowITeach("ICS3U", "The same words.", "");
        string mark = HowITeachPage.MarkOf(File.ReadAllBytes(PagePath))!;
        var longAgo = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(PagePath, longAgo);
        int stepsBefore = Steps().Count;
        int entriesBefore = _today.Entries.Count;

        AssistResult answered = Open().WriteHowITeach("ICS3U", "The same words.", mark);

        Assert.Equal(AssistWording.HowITeachSaved("ICS3U"), answered.Message);
        Assert.Equal(stepsBefore, Steps().Count);
        Assert.Equal(entriesBefore, _today.Entries.Count);
        Assert.Equal(longAgo, File.GetLastWriteTimeUtc(PagePath));
    }
}
