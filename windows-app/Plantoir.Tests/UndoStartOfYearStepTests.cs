using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #899 W7b2-5: Get Ready for the Start of the Year
/// (<see cref="AssistWorkspace.PrepareForStartOfYear"/>, key
/// <c>getReadyForTheStartOfTheYear</c>) plans every page it changes into ONE
/// step through the door and names the section's front page as a
/// <c>recompute</c> (<c>sectionFrontPage</c>), never as a file of the step:
/// all or none, the mac's <c>StartOfYearPlanner.apply</c>. Laid out on the
/// mac's recorded fixture (<see cref="WindowsActionsOnTheMacFixture.Lay"/>).
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoStartOfYearStepTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string Key = "getReadyForTheStartOfTheYear";
    private const string Course = WindowsActionsOnTheMacFixture.Course;

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-undo-start-of-year-");
    private readonly UndoHistory _today = new();
    private readonly JsonElement _recorded = WindowsActionsOnTheMacFixture.Recorded(Key);

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string ListFolder => Path.Combine(_root, "state", "undo");
    private string FrontPage => UndoDoor.FullPath(Folder, "courses/ICS3U/section1/index.md");

    // ---- Initializer ---------------------------------------------------------------

    public UndoStartOfYearStepTests() => WindowsActionsOnTheMacFixture.Lay(Folder, _recorded);

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private AssistWorkspace Open(UndoSeams? seams = null, AssistSurface surface = AssistSurface.LocalWindow,
                                 UndoForThisProcess? list = null) =>
        new(Folder, new FakeLauncher(), undo: _today)
        {
            Surface = surface,
            UndoList = list ?? new UndoForThisProcess(ListFolder, null),
            UndoSeams = seams,
        };

    private static StartOfYearOutcome Go(AssistWorkspace workspace,
                                         StartOfYearAskedFrom from = StartOfYearAskedFrom.TheAssistant) =>
        workspace.PrepareForStartOfYear(Course, 1, workspace.PlanStartOfYear(Course, 1).Code, from,
            from == StartOfYearAskedFrom.TheApp ? new BackupOccasion.BeforeAnAction() : null);

    private List<string> RecordedPaths()
    {
        var paths = new List<string>();
        foreach (JsonElement file in _recorded.GetProperty("files").EnumerateArray()) paths.Add(file.GetProperty("path").GetString()!);
        return paths;
    }

    /// <summary>Every recorded page and the front page, by path, as their bytes now.</summary>
    private Dictionary<string, byte[]> PagesNow()
    {
        var pages = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (string path in RecordedPaths()) pages[path] = File.ReadAllBytes(UndoDoor.FullPath(Folder, path));
        pages["index"] = File.ReadAllBytes(FrontPage);
        return pages;
    }

    private static void AssertSamePages(Dictionary<string, byte[]> before, Dictionary<string, byte[]> now)
    {
        foreach (var (path, bytes) in before)
            Assert.True(bytes.AsSpan().SequenceEqual(now[path]), $"{path} changed");
    }

    private static List<string> KeptOriginalsUnder(string folder)
    {
        var kept = new List<string>();
        foreach (string file in Directory.GetFiles(folder, "*.plantoir-undo-*-orig", SearchOption.AllDirectories)) kept.Add(file);
        return kept;
    }

    /// <summary>#1222: the Problems tab is worked out again without a build.</summary>
    [Fact]
    public void GoSaysThePagesChanged()
    {
        var said = new List<(string Folder, string Course)>();
        void Hear(string folder, string course) => said.Add((folder, course));
        SectionProblems.PagesChanged += Hear;
        try { Assert.True(Go(Open(), StartOfYearAskedFrom.TheApp).Changed); }
        finally { SectionProblems.PagesChanged -= Hear; }
        Assert.Equal((Folder, Course), Assert.Single(said));
    }

    [Fact]
    public void GoIsOneStepInTheMacsOrderWithTheFrontPageAsARecompute()
    {
        StartOfYearOutcome outcome = Go(Open());

        Assert.True(outcome.Changed, outcome.Message);
        Assert.Equal([Key], WindowsActionsOnTheMacFixture.BeginKeys(ListFolder));
        JsonObject step = WindowsActionsOnTheMacFixture.NewestBegin(ListFolder)!["step"]!.AsObject();
        Assert.StartsWith("builtInAssistant:", (string?)step["madeBy"]);
        var files = new List<string>();
        var recomputes = new List<string>();
        foreach (JsonNode? op in step["ops"]!.AsArray())
        {
            if ((string?)op!["kind"] == UndoOp.Recompute)
            {
                recomputes.Add((string)op["maintainer"]! + " " + (string)op["path"]! + " " + (long)op["section"]!);
                continue;
            }
            files.Add((string)op["path"]!);
        }
        Assert.Equal(RecordedPaths(), files);
        Assert.Equal(["sectionFrontPage courses/ICS3U/section1/index.md 1"], recomputes);
        // Today's undo holds the change, the front page included where the rule moved it.
        UndoHistory.Entry entry = Assert.Single(_today.Entries);
        foreach (string path in RecordedPaths()) Assert.True(entry.Files.ContainsKey(UndoDoor.FullPath(Folder, path)), path);
    }

    [Fact]
    public void TheAppsGoIsMadeByTheSheet()
    {
        StartOfYearOutcome outcome = Go(Open(surface: AssistSurface.Menu), StartOfYearAskedFrom.TheApp);

        Assert.True(outcome.Changed, outcome.Message);
        JsonObject step = WindowsActionsOnTheMacFixture.NewestBegin(ListFolder)!["step"]!.AsObject();
        Assert.Equal(Key, (string?)step["action"]!["key"]);
        Assert.Equal("sheet", (string?)step["madeBy"]);
    }

    /// <summary>
    /// A page that cannot be written: the door refuses before anything is
    /// written, so every page and the front page are as they were, and the
    /// answer names what was not done and why (#1068), never the sentence
    /// of a write that could not finish.
    /// </summary>
    [Fact]
    public void APageThatCannotBeWrittenChangesNothing()
    {
        var before = PagesNow();
        var unwritable = new UndoSeams { StagingWriteFailsAt = index => index == 0 };

        StartOfYearOutcome outcome = Go(Open(unwritable));

        Assert.False(outcome.Changed);
        Assert.Empty(outcome.Written);
        // Refused as a full disk refuses it (ruling 221.7).
        Assert.EndsWith(" Section 1 was not made ready for the start of the year. Nothing was changed. " + SaveThatStoppedTests.AskAgainWhenTheDiskIsFull,
            outcome.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("could not finish", outcome.Message, StringComparison.Ordinal);
        AssertSamePages(before, PagesNow());
        Assert.Empty(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
        Assert.Empty(_today.Entries);
    }

    /// <summary>
    /// The door leaves a page holding its new content with its earlier
    /// content kept beside it (another program writes into it as it is saved,
    /// and putting it back fails): the part-way sentence (#1068, drawing 26b), naming
    /// no hidden file, never "Nothing was changed", never the done sentence.
    /// </summary>
    [Fact]
    public void APartWayStopSaysThePartWaySentence()
    {
        var partWay = new UndoSeams
        {
            BetweenKeepingAndRenaming = (_, fullPath) =>
            {
                using var inPlace = new FileStream(fullPath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                byte[] edit = Encoding.UTF8.GetBytes("written by hand\n");
                inPlace.Write(edit);
                inPlace.SetLength(edit.Length);
            },
            PutBackFailsAt = index => index == 0,
        };

        StartOfYearOutcome outcome = Go(Open(partWay));

        Assert.False(outcome.Changed);
        Assert.EndsWith(" Section 1 is only partly ready for the start of the year.", Assert.IsType<ChangeLeftPartWay>(outcome.LeftPartWay).Title);
        Assert.Equal(outcome.LeftPartWay!.AsSentences, outcome.Message);
        string kept = Assert.Single(KeptOriginalsUnder(Path.Combine(Folder, "courses")));
        Assert.DoesNotContain(Path.GetFileName(kept), outcome.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Nothing was changed", outcome.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("couldn’t be read", outcome.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(StartOfYearWording.Done[..StartOfYearWording.Done.IndexOf('{')], outcome.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Edit ▸ Undo after the sheet's Go puts back every page the act wrote,
    /// byte for byte (#949 E10b: Get Ready's own
    /// undo sheet is gone, Round 33 number 3; the Mac's Mac C re-pointed its twin the same way).
    /// </summary>
    [Fact]
    public void EditUndoAfterTheSheetsGoPutsEveryPageBack()
    {
        var before = PagesNow();
        var list = new UndoForThisProcess(ListFolder, null);
        StartOfYearOutcome outcome = Go(Open(list: list), StartOfYearAskedFrom.TheApp);
        Assert.True(outcome.Changed, outcome.Message);
        foreach (string path in RecordedPaths()) Assert.True(outcome.Written.ContainsKey(UndoDoor.FullPath(Folder, path)), path);

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);

        // Every page the act wrote, byte for byte. The front page is the
        // step's recompute (re-derived by sectionFrontPage from the pages as
        // they are now), not a file the step puts back, so it is not compared
        // with the fixture's hand-laid copy here (which embeds Day 1): the
        // rule's own answer is checked instead, the newest visible class,
        // Unit 1, Day 2, shown again by the Undo (the Mac's
        // UndoOpKindsTests.testTheFrontPageIsRederivedByTheAppsOwnRule).
        var now = PagesNow();
        before.Remove("index");
        now.Remove("index");
        AssertSamePages(before, now);
        Assert.Contains("![[Unit 1, Day 2]]", File.ReadAllText(FrontPage), StringComparison.Ordinal);
    }

    /// <summary>
    /// A plan that reaches the step and changes nothing: every page it would
    /// put into draft is one the writer declines (visible, no key, and no
    /// column-0 place for one, #421), so the step plans no change and the
    /// door is never asked: no step on the list, every page as it was.
    /// </summary>
    [Fact]
    public void APlanThatChangesNothingMakesNoStep()
    {
        foreach (JsonElement file in _recorded.GetProperty("files").EnumerateArray())
        {
            string full = UndoDoor.FullPath(Folder, file.GetProperty("path").GetString()!);
            string title = Path.GetFileNameWithoutExtension(full);
            File.WriteAllText(full, $"---\n  a: 1\ntitle: {title}\n---\n\nBody.\n");
        }
        var before = PagesNow();
        AssistWorkspace workspace = Open();
        var drafts = workspace.PlanStartOfYear(Course, 1).Plan.Drafts;
        Assert.NotEmpty(drafts);
        // In the plan's order, as the sheet names them (measured: classes first).
        var declined = new List<string>();
        foreach (var draft in drafts) declined.Add(draft.Page.Name);

        StartOfYearOutcome outcome = Go(workspace);

        Assert.False(outcome.Changed, outcome.Message);
        // The answer names the declined pages (review 1, L3): never the done
        // sentence, never "Nothing was changed".
        Assert.Equal(AssistWording.PagesWhoseSettingsCannotBeAddedTo(declined), outcome.Message);
        Assert.Empty(WindowsActionsOnTheMacFixture.BeginKeys(ListFolder));
        AssertSamePages(before, PagesNow());
    }
}
