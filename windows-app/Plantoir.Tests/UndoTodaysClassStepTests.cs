using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #899 W7b2-6: Show on Front Page
/// (<see cref="TodaysClassOnTheFrontPage.ShowOnTheFrontPage"/>, reached by
/// <see cref="AssistWorkspace.ShowTodaysClass"/>, key
/// <c>showTodaysClassOnTheFrontPage</c>, made by <c>sheet</c>) writes the
/// front page through ONE step, the page as the step's CONTENT
/// (<c>writeFile</c>), never a <c>recompute</c>: the teacher's own choice of
/// class, as the mac's <c>TodaysClassOnTheFrontPage.show</c>. Laid out on
/// the mac's recorded morning (<see cref="WindowsActionsOnTheMacFixture.Lay"/>).
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoTodaysClassStepTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string Key = "showTodaysClassOnTheFrontPage";
    private const string Course = WindowsActionsOnTheMacFixture.Course;
    private static readonly DateOnly Morning = new(2026, 9, 30);

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-undo-todays-class-");
    private readonly JsonElement _recorded = WindowsActionsOnTheMacFixture.Recorded(Key);

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string ListFolder => Path.Combine(_root, "state", "undo");
    private string FrontPage => UndoDoor.FullPath(Folder, "courses/ICS3U/section1/index.md");

    // ---- Initializer ---------------------------------------------------------------

    public UndoTodaysClassStepTests() => WindowsActionsOnTheMacFixture.Lay(Folder, _recorded);

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private AssistWorkspace Open(UndoSeams? seams = null) =>
        new(Folder, new FakeLauncher())
        {
            Surface = AssistSurface.Menu,
            UndoList = new UndoForThisProcess(ListFolder, null),
            UndoSeams = seams,
        };

    private static TodaysClassOnTheFrontPage.Offering Offered(AssistWorkspace workspace) =>
        workspace.TodaysClassOffer(Course, 1, Morning) ?? throw new InvalidOperationException("the morning offers nothing");

    /// <summary>Another program saves the page as it is swapped in, and what it saved cannot be put back over the new content.</summary>
    /// <param name="saves">What the other program saves.</param>
    /// <param name="savesAgain">What it saves once more, over the new content, before Plantoir looks; null for nothing.</param>
    private static UndoSeams AnotherSave(string saves = "written by hand\n", string? savesAgain = null)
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
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        inPlace.Write(bytes);
        inPlace.SetLength(bytes.Length);
    }

    private TodaysClassOnTheFrontPage.Outcome Show(UndoSeams seams)
    {
        AssistWorkspace workspace = Open(seams);
        return workspace.ShowTodaysClass(Course, 1, Morning, Offered(workspace));
    }

    private TodaysClassOnTheFrontPage.Outcome.ShownOverAnotherChange ShowOverAnotherSave() =>
        Assert.IsType<TodaysClassOnTheFrontPage.Outcome.ShownOverAnotherChange>(Show(AnotherSave()));

    /// <summary>What the change writes: the recorded step's own.</summary>
    private string TheNewPage => _recorded.GetProperty("files")[0].GetProperty("after").GetString()!;

    /// <summary>Every name beside the front page, Plantoir's hidden files included.</summary>
    private List<string> NamesBesideTheFrontPage()
    {
        var names = new List<string>();
        foreach (string entry in Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(FrontPage)!)) names.Add(Path.GetFileName(entry));
        names.Sort(StringComparer.Ordinal);
        return names;
    }

    [Fact]
    public void ShowIsOneStepWithTheFrontPageAsItsContent()
    {
        AssistWorkspace workspace = Open();
        var offer = Offered(workspace);
        Assert.Equal(("Unit 2, Day 5", "Unit 2, Day 4"), (offer.Show, offer.Shows));

        var outcome = workspace.ShowTodaysClass(Course, 1, Morning, offer);

        Assert.IsType<TodaysClassOnTheFrontPage.Outcome.Written>(outcome);
        Assert.Equal([Key], WindowsActionsOnTheMacFixture.BeginKeys(ListFolder));
        JsonObject step = WindowsActionsOnTheMacFixture.NewestBegin(ListFolder)!["step"]!.AsObject();
        Assert.Equal("sheet", (string?)step["madeBy"]);
        var ops = new List<string>();
        foreach (JsonNode? op in step["ops"]!.AsArray()) ops.Add((string)op!["kind"]! + " " + (string?)op["path"]);
        Assert.Equal([UndoOp.WriteFile + " courses/ICS3U/section1/index.md"], ops);
        Assert.Equal(_recorded.GetProperty("files")[0].GetProperty("after").GetString(), File.ReadAllText(FrontPage));
    }

    /// <summary>A write the door refuses before anything changes: <c>CouldNotSave</c>, true, because the page is as it was.</summary>
    [Fact]
    public void ARefusedWriteIsCouldNotSaveWithThePageAsItWas()
    {
        byte[] before = File.ReadAllBytes(FrontPage);
        List<string> namesBefore = NamesBesideTheFrontPage();
        AssistWorkspace workspace = Open(new UndoSeams { StagingWriteFailsAt = index => index == 0 });

        var outcome = workspace.ShowTodaysClass(Course, 1, Morning, Offered(workspace));

        Assert.IsType<TodaysClassOnTheFrontPage.Outcome.CouldNotSave>(outcome);
        Assert.Equal(before, File.ReadAllBytes(FrontPage));
        Assert.Equal(namesBefore, NamesBesideTheFrontPage());
        Assert.Empty(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
    }

    /// <summary>The rows of <c>tryAgainCases</c>, by name.</summary>
    public static TheoryData<string> TryAgainCases()
    {
        var names = new TheoryData<string>();
        foreach (JsonNode? row in FrontPageRule["tryAgainCases"]!.AsArray()) names.Add(row!["name"]!.ToString());
        return names;
    }

    private static JsonNode FrontPageRule => ContractLoader.LoadJson("class-planning.json")["todaysClassOnTheFrontPage"]!;

    /// <summary>
    /// Try Again (<c>tryAgainCases</c>; #1068, ruling 213.6): each press
    /// writes for real, shows the alert the contract names and leaves its own
    /// trail line; Done, or a press that did not fail, ends it.
    /// </summary>
    [Theory]
    [MemberData(nameof(TryAgainCases))]
    public async Task TryAgainAsksForTheSameClassOnceMore(string name)
    {
        JsonNode? row = null;
        foreach (JsonNode? candidate in FrontPageRule["tryAgainCases"]!.AsArray())
            if (candidate!["name"]!.ToString() == name) row = candidate;
        JsonArray tries = row!["tries"]!.AsArray();
        string trail = Path.Combine(_root, "trail.txt");
        ActivityTrail.SetCustomLogPathForTesting(trail);
        try
        {
            byte[] before = File.ReadAllBytes(FrontPage);
            bool refuses = false;
            AssistWorkspace workspace = Open(new UndoSeams { StagingWriteFailsAt = index => refuses && index == 0 });
            var offer = Offered(workspace);
            int pressed = 0;
            var alertAfterTry = new List<string?>();
            TodaysClassOnTheFrontPage.Outcome TryOnce()
            {
                string kind = tries[pressed]!.ToString();
                pressed++;
                alertAfterTry.Add(null);
                refuses = kind == "refused";
                if (kind == "changedMeanwhile")
                {
                    string page = File.ReadAllText(offer.ShowPath);
                    string hidden = page.Replace("publish: true", "publish: false", StringComparison.Ordinal);
                    Assert.NotEqual(page, hidden);
                    File.WriteAllText(offer.ShowPath, hidden, new UTF8Encoding(false));
                }
                return workspace.ShowTodaysClass(Course, 1, Morning, offer);
            }
            Task<TodaysClassOnTheFrontPage.AlertButton?> Press(TodaysClassOnTheFrontPage.AlertDescription alert)
            {
                bool couldNotSave = alert == TodaysClassOnTheFrontPage.CouldNotSaveAlert(offer, Course, 1);
                if (!couldNotSave) Assert.Equal(TodaysClassOnTheFrontPage.NoLongerOfferedAlert(ClassNoun.Class), alert);
                alertAfterTry[^1] = couldNotSave ? "whenItCouldNotBeSaved" : "noLongerOffered";
                return Task.FromResult<TodaysClassOnTheFrontPage.AlertButton?>(
                    couldNotSave && pressed < tries.Count ? TodaysClassOnTheFrontPage.AlertButton.Action : TodaysClassOnTheFrontPage.AlertButton.Close);
            }

            await TodaysClassOnTheFrontPage.ShowWithTryAgainAsync(offer, ClassNoun.Class, Course, 1, TryOnce, Press);

            Assert.Equal(tries.Count, pressed);
            var expectedAlerts = new List<string?>();
            foreach (JsonNode? alert in row["expectAlerts"]!.AsArray()) expectedAlerts.Add(alert?.ToString());
            Assert.Equal(expectedAlerts, alertAfterTry);

            var said = new List<string>();
            foreach (string line in File.ReadAllLines(trail))
                if (line.Contains("left the front page as it was", StringComparison.Ordinal)
                    || line.Contains("put today's class on the front page", StringComparison.Ordinal)) said.Add(line);
            JsonArray expectedTrail = row["expectTrail"]!.AsArray();
            Assert.Equal(expectedTrail.Count, said.Count);
            for (int i = 0; i < said.Count; i++) Assert.Contains(expectedTrail[i]!.ToString(), said[i], StringComparison.Ordinal);

            Assert.Contains("![[" + row["expectShows"] + "]]", File.ReadAllText(FrontPage), StringComparison.Ordinal);
            if (row["expectShows"]!.ToString() != offer.Show)
            {
                // Nothing went in: the page is as it was and Undo has nothing to take back.
                Assert.Equal(before, File.ReadAllBytes(FrontPage));
                Assert.Empty(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
            }
        }
        finally { ActivityTrail.SetCustomLogPathForTesting(null); }
    }

    /// <summary>An alert that could not be shown tries nothing more.</summary>
    [Fact]
    public async Task AnAlertThatCouldNotBeShownTriesNothingMore()
    {
        int tried = 0;
        var outcome = await TodaysClassOnTheFrontPage.ShowWithTryAgainAsync(
            new TodaysClassOnTheFrontPage.Offering("Unit 2, Day 5", "Unit 2, Day 4", FrontPage), ClassNoun.Class, Course, 1,
            () =>
            {
                tried++;
                if (tried == 1) return new TodaysClassOnTheFrontPage.Outcome.CouldNotSave();
                return new TodaysClassOnTheFrontPage.Outcome.Written();   // a second try ends it, so the test cannot run on
            },
            _ => Task.FromResult<TodaysClassOnTheFrontPage.AlertButton?>(null));
        Assert.IsType<TodaysClassOnTheFrontPage.Outcome.CouldNotSave>(outcome);
        Assert.Equal(1, tried);
    }

    /// <summary>
    /// Another program's save that could be put back is: the front page is
    /// wholly theirs, nothing of Plantoir's is beside it, and the teacher is
    /// told it was not saved.
    /// </summary>
    [Fact]
    public void AnotherSaveThatCanBePutBackLeavesThePageWhollyTheirs()
    {
        List<string> namesBefore = NamesBesideTheFrontPage();
        var seams = new UndoSeams { BetweenKeepingAndRenaming = (_, fullPath) => SaveInPlace(fullPath, "written by hand\n") };

        Assert.IsType<TodaysClassOnTheFrontPage.Outcome.CouldNotSave>(Show(seams));

        Assert.Equal("written by hand\n", File.ReadAllText(FrontPage));
        Assert.Equal(namesBefore, NamesBesideTheFrontPage());
    }

    /// <summary>
    /// <c>undo.rule.aRaceOnOneFile</c> (#1068): the page holds the teacher's
    /// choice, the other program's version is a page the teacher can see, no
    /// hidden file is left, and the change is one made step on Edit > Undo
    /// whose undo gives back what Plantoir read.
    /// </summary>
    [Fact]
    public void AnotherSaveIsKeptWhereItCanBeSeenAndTheChangeIsOneStep()
    {
        byte[] before = File.ReadAllBytes(FrontPage);
        List<string> expectedNames = NamesBesideTheFrontPage();
        expectedNames.Add("index (kept by Undo).md");
        expectedNames.Sort(StringComparer.Ordinal);

        var landed = ShowOverAnotherSave();

        string kept = Path.Combine(Path.GetDirectoryName(FrontPage)!, "index (kept by Undo).md");
        Assert.Equal([kept], landed.VersionsKept);
        Assert.Equal(["index (kept by Undo)"], landed.NamesKept);
        Assert.Equal(TheNewPage, File.ReadAllText(FrontPage));
        Assert.Equal("written by hand\n", File.ReadAllText(kept));
        Assert.False(File.GetAttributes(kept).HasFlag(FileAttributes.Hidden), "File Explorer would not show the kept page");
        Assert.Equal(expectedNames, NamesBesideTheFrontPage());
        Assert.Single(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));

        UndoOutcome undone = new UndoForThisProcess(ListFolder, null).Door().Undo();
        Assert.Equal(UndoOutcomeKind.Undone, undone.Kind);
        Assert.Equal(before, File.ReadAllBytes(FrontPage));
        Assert.Equal("written by hand\n", File.ReadAllText(kept));
    }

    /// <summary>Both programs saved the same front page: nothing is kept (#1068).</summary>
    [Fact]
    public void TheSamePageSavedTwiceKeepsNothing()
    {
        List<string> namesBefore = NamesBesideTheFrontPage();

        var landed = Assert.IsType<TodaysClassOnTheFrontPage.Outcome.ShownOverAnotherChange>(Show(AnotherSave(TheNewPage)));

        Assert.Empty(landed.VersionsKept);
        Assert.Equal(TheNewPage, File.ReadAllText(FrontPage));
        Assert.Equal(namesBefore, NamesBesideTheFrontPage());
        Assert.Single(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
    }

    /// <summary>
    /// The other program saved once more, over the new content: nothing is
    /// settled, and the answer is what the page shows now.
    /// </summary>
    [Fact]
    public void APageSavedAgainSinceIsAnsweredByWhatItShows()
    {
        Assert.IsType<TodaysClassOnTheFrontPage.Outcome.CouldNotSave>(Show(AnotherSave(savesAgain: "theirs again\n")));
        Assert.Equal("theirs again\n", File.ReadAllText(FrontPage));
        Assert.Empty(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
    }

    [Fact]
    public void APageSavedAgainThatNamesTheClassIsShown()
    {
        string theirs = TheNewPage + "\nOne more line.\n";
        Assert.IsType<TodaysClassOnTheFrontPage.Outcome.Written>(Show(AnotherSave(savesAgain: theirs)));
        Assert.Equal(theirs, File.ReadAllText(FrontPage));
    }

    /// <summary>The acts that settle a race are the contract's (<c>undo.rule.aRaceOnOneFileActs</c>), each asking for it once.</summary>
    [Fact]
    public void TheActsThatSettleARaceAreTheContracts()
    {
        var acts = new List<string>();
        foreach (JsonNode? act in ContractLoader.LoadJson("shared-rules.json")["undo"]!["rule"]!["aRaceOnOneFileActs"]!.AsArray()) acts.Add(act!.ToString());
        Assert.Equal([Key, "writeHowITeach"], acts);

        string core = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Core");
        var asking = new List<string>();
        foreach (string file in Directory.EnumerateFiles(core, "*.cs", SearchOption.AllDirectories))
        {
            string inside = Path.GetRelativePath(core, file).Replace('\\', '/');
            if (inside.StartsWith("bin/", StringComparison.Ordinal) || inside.StartsWith("obj/", StringComparison.Ordinal)) continue;
            int times = File.ReadAllText(file).Split("SettlesARace = true;").Length - 1;
            for (int time = 0; time < times; time++) asking.Add(inside);
        }
        asking.Sort(StringComparer.Ordinal);
        Assert.Equal(["Assist/AssistWorkspace.HowITeach.cs", "Assist/TodaysClassOnTheFrontPage.cs"], asking);
    }

    /// <summary>The page already shows today's class by the time Show is pressed: <c>AlreadyShows</c>, no step, the page untouched.</summary>
    [Fact]
    public void AnAlreadyShowsAnswerMakesNoStep()
    {
        AssistWorkspace workspace = Open();
        var offer = Offered(workspace);
        File.WriteAllText(FrontPage, _recorded.GetProperty("files")[0].GetProperty("after").GetString()!, new UTF8Encoding(false));
        byte[] before = File.ReadAllBytes(FrontPage);

        var outcome = workspace.ShowTodaysClass(Course, 1, Morning, offer);

        Assert.IsType<TodaysClassOnTheFrontPage.Outcome.AlreadyShows>(outcome);
        Assert.Empty(WindowsActionsOnTheMacFixture.BeginKeys(ListFolder));
        Assert.Equal(before, File.ReadAllBytes(FrontPage));
    }

    /// <summary>Asked yesterday, answered after midnight: <c>NoLongerOffered</c>, no step, the page untouched.</summary>
    [Fact]
    public void ANoLongerOfferedAnswerMakesNoStep()
    {
        AssistWorkspace workspace = Open();
        var offer = Offered(workspace);
        byte[] before = File.ReadAllBytes(FrontPage);

        var outcome = workspace.ShowTodaysClass(Course, 1, Morning.AddDays(3), offer);

        Assert.IsType<TodaysClassOnTheFrontPage.Outcome.NoLongerOffered>(outcome);
        Assert.Empty(WindowsActionsOnTheMacFixture.BeginKeys(ListFolder));
        Assert.Equal(before, File.ReadAllBytes(FrontPage));
    }

    /// <summary>The trail line names the kept page as the teacher sees it, never a hidden file: the mac's <c>trailLine(for:offer:)</c>, word for word (#1068).</summary>
    [Fact]
    public void TheTrailLineNamesTheKeptPage()
    {
        string trail = Path.Combine(_root, "trail.txt");
        ActivityTrail.SetCustomLogPathForTesting(trail);
        try
        {
            ShowOverAnotherSave();
            string said = File.ReadAllText(trail);
            Assert.Contains("put today's class on the front page — Unit 2, Day 5 in place of Unit 2, Day 4. " +
                            "Another program saved the front page at the same moment; its version is kept beside it as “index (kept by Undo)”",
                            said, StringComparison.Ordinal);
            Assert.DoesNotContain(UndoSwap.StagedMarker, said, StringComparison.Ordinal);
        }
        finally { ActivityTrail.SetCustomLogPathForTesting(null); }
    }

    /// <summary>The kept-page line is written, naming both places from the working folder, before the page takes its visible name.</summary>
    [Fact]
    public void TheKeptPageLineComesFirst()
    {
        string kept = Path.Combine(Path.GetDirectoryName(FrontPage)!, "index (kept by Undo).md");
        var lines = new List<(string Words, bool AlreadyThere)>();
        var list = new UndoForThisProcess(ListFolder, written =>
        {
            if (written.Event == ActivityTrail.Event.UndoKeptAPageUnderAVisibleName) lines.Add((written.Words, File.Exists(kept)));
        });
        var workspace = new AssistWorkspace(Folder, new FakeLauncher()) { Surface = AssistSurface.Menu, UndoList = list, UndoSeams = AnotherSave() };

        workspace.ShowTodaysClass(Course, 1, Morning, Offered(workspace));

        var line = Assert.Single(lines);
        Assert.Equal(UndoTrail.KeptAPageWords("courses/ICS3U/section1/index.md", "courses/ICS3U/section1/index (kept by Undo).md"), line.Words);
        Assert.False(line.AlreadyThere, "the line was written after the rename");
    }

    /// <summary>
    /// The alert's Open Folder opens the front page's FOLDER, never the kept
    /// page, and says nothing more while the page is there.
    /// </summary>
    [Fact]
    public async Task OpenFolderOpensTheFolderThatHoldsTheKeptPageNeverThePage()
    {
        var kept = ShowOverAnotherSave();
        var opened = new List<string>();
        var said = new List<string>();

        await TodaysClassOnTheFrontPage.OpenTheKeptFolderAsync(kept.VersionsKept,
            sentence => { said.Add(sentence); return Task.CompletedTask; }, folder => opened.Add(folder));

        Assert.Equal([Path.GetDirectoryName(FrontPage)!], opened);
        Assert.DoesNotContain(Assert.Single(kept.VersionsKept), opened);
        Assert.Empty(said);
        Assert.True(File.Exists(Assert.Single(kept.VersionsKept)), "the kept page is left where it is");
    }

    /// <summary>
    /// The kept file is gone by the time Open Folder is pressed: <c>keptOnWindows.keptGone</c>
    /// is said, filled with its name, and no folder is opened (the mac's
    /// <c>showInFinderPlan</c> with nothing still there).
    /// </summary>
    [Fact]
    public async Task AKeptFileGoneByThePressIsSaidAndNothingIsOpened()
    {
        var kept = ShowOverAnotherSave();
        File.Delete(kept.VersionsKept[0]);
        var opened = new List<string>();
        var said = new List<string>();

        await TodaysClassOnTheFrontPage.OpenTheKeptFolderAsync(kept.VersionsKept,
            sentence => { said.Add(sentence); return Task.CompletedTask; }, folder => opened.Add(folder));

        string keptGone = ContractLoader.LoadJson("class-planning.json")["todaysClassOnTheFrontPage"]!["keptOnWindows"]!["keptGone"]!.ToString();
        Assert.Equal([keptGone.Replace("{kept}", kept.NamesKept[0])], said);
        Assert.Empty(opened);
    }

    /// <summary>
    /// The alert's presses (W7b2-9 review 1, MEDIUM 1): OK, Escape, or an
    /// alert never shown opens nothing and says nothing; Open Folder opens the
    /// folder; Open Folder with the file gone shows the keptGone alert (<c>keptOnWindows.keptGone</c>) and opens nothing.
    /// </summary>
    [Fact]
    public async Task OnlyOpenFolderOpensAndAGoneFileShowsTheGoneAlert()
    {
        var kept = ShowOverAnotherSave();
        var alert = TodaysClassOnTheFrontPage.AnotherChangeAlertFor(
            new TodaysClassOnTheFrontPage.Offering("Unit 2, Day 5", "Unit 2, Day 4", FrontPage), kept, ClassNoun.Class, Course, 1);
        var opened = new List<string>();
        var shown = new List<TodaysClassOnTheFrontPage.AlertDescription>();
        Task Show(TodaysClassOnTheFrontPage.AlertDescription description) { shown.Add(description); return Task.CompletedTask; }

        await alert.PressedAsync(TodaysClassOnTheFrontPage.AlertButton.Close, Show, opened.Add);
        await alert.PressedAsync(null, Show, opened.Add);
        Assert.Empty(opened);
        Assert.Empty(shown);

        await alert.PressedAsync(TodaysClassOnTheFrontPage.AlertButton.Action, Show, opened.Add);
        Assert.Equal([Path.GetDirectoryName(FrontPage)!], opened);
        Assert.Empty(shown);

        opened.Clear();
        File.Delete(kept.VersionsKept[0]);
        await alert.PressedAsync(TodaysClassOnTheFrontPage.AlertButton.Action, Show, opened.Add);
        string keptGone = ContractLoader.LoadJson("class-planning.json")["todaysClassOnTheFrontPage"]!["keptOnWindows"]!["keptGone"]!.ToString();
        Assert.Equal([new TodaysClassOnTheFrontPage.AlertDescription(null, keptGone.Replace("{kept}", kept.NamesKept[0]), null, "OK",
                                                                      TodaysClassOnTheFrontPage.AlertButton.Close)], shown);
        Assert.Empty(opened);
    }
}
