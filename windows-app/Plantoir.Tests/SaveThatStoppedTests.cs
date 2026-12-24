using System.Text.Json.Nodes;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;
using Plantoir.Mcp;

namespace Plantoir.Tests;

/// <summary>
/// A change of several pages that could not be saved (#1068, places 4, 5, 6
/// and 8; page four, drawings 25 and 26): every page is as it was, and the
/// teacher is told what was not done and which page stood in the way, with
/// Try Again. The words and cases are <c>shared-rules.json</c> →
/// <c>undo.savesOfSeveralPages</c>.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class SaveThatStoppedTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string Code = "ICS3U";

    /// <summary>Tries that do not make a test wait three seconds.</summary>
    private static readonly SavePatience Brief = new(TimeSpan.FromMilliseconds(60), TimeSpan.FromMilliseconds(10));

    private readonly string _folder = Directory.CreateTempSubdirectory("plantoir-1068b").FullName;

    // ---- Computed properties -------------------------------------------------------

    private static JsonNode Rule => ContractLoader.LoadJson("shared-rules.json")["undo"]!["savesOfSeveralPages"]!;
    private string CourseFolder => Path.Combine(_folder, "courses", Code);

    /// <summary>The teacher's pages: Plantoir's own records of a press lie elsewhere in the course.</summary>
    private string SectionFolder => Path.Combine(CourseFolder, "section1");

    // ---- Initializer ---------------------------------------------------------------

    public SaveThatStoppedTests()
    {
        CourseActivity.Reset();
        Directory.CreateDirectory(CourseFolder);
        File.WriteAllText(Path.Combine(_folder, Workspace.MarkerLauncher), "# marker");
        File.WriteAllText(Path.Combine(_folder, "deploy.ps1"), "# marker");
        File.WriteAllText(Path.Combine(CourseFolder, "course_config.json"), """
            {"course_code": "ICS3U", "course_name": "A course", "num_sections": 1, "section_numbers": [1],
             "per_section_folders": ["All Classes"], "per_section_files": [], "unit_word": "Unit",
             "deploy_target": "netlify", "deploy_folder_path": ""}
            """);
        Directory.CreateDirectory(Path.GetDirectoryName(Class("Unit 1, Day 1"))!);
        for (int day = 1; day <= 3; day++)
        {
            File.WriteAllText(Class($"Unit 1, Day {day}"),
                $"---\npublish: false\ncreated: 2026-09-{6 + day * 2:00}T07:00:00.000-0400\n---\nBody.\n");
        }
        var dates = new List<DateOnly>();
        for (int day = 0; day < 8; day++) dates.Add(new DateOnly(2026, 9, 8).AddDays(day * 2));
        TimetableMemory.Write(_folder, Code, 1, dates.ToArray(), "typed in by hand", new DateOnly(2026, 9, 8));
    }

    public void Dispose()
    {
        CourseActivity.Reset();
        try { Directory.Delete(_folder, recursive: true); } catch (IOException) { }
    }

    // ---- Functions: the contract -----------------------------------------------------

    [Fact]
    public void TheWordingIsTheContracts()
    {
        var said = new Dictionary<string, string>
        {
            ["onePublished"] = SaveThatStopped.OnePublished, ["severalPublished"] = SaveThatStopped.SeveralPublished,
            ["oneHidden"] = SaveThatStopped.OneHidden, ["severalHidden"] = SaveThatStopped.SeveralHidden,
            ["pagesYouTicked"] = SaveThatStopped.PagesYouTicked, ["pagesYouNamed"] = SaveThatStopped.PagesYouNamed,
            ["duplicated"] = SaveThatStopped.NotDuplicated, ["madeRoom"] = SaveThatStopped.RoomNotMade,
            ["reDated"] = SaveThatStopped.NotReDated, ["added"] = SaveThatStopped.NotAdded,
            ["madeReady"] = SaveThatStopped.NotMadeReady, ["nothingChanged"] = SaveThatStopped.NothingChanged,
            ["inUse"] = SaveThatStopped.InUse, ["inUseBy"] = SaveThatStopped.InUseBy,
            ["couldNotBeSaved"] = SaveThatStopped.CouldNotBeSaved, ["frontPage"] = SaveThatStopped.FrontPage,
            ["cancelButton"] = SaveThatStopped.CancelButton, ["tryAgainButton"] = SaveThatStopped.TryAgainButton,
            // Its shape is pinned by sentenceCases.
            ["asSentences"] = "{title} {nothingChanged} {label}: {value}.",
        };
        JsonObject wording = Rule["wording"]!.AsObject();
        Assert.Equal(wording.Count, said.Count);
        foreach ((string key, JsonNode? words) in wording) Assert.Equal(words!.ToString(), said[key]);
    }

    [Fact]
    public void EveryTitleNamesWhatWasAskedFor()
    {
        var classes = new Dictionary<string, int?>(StringComparer.OrdinalIgnoreCase)
        {
            [Class("Unit 3, Day 1")] = 3, [Class("Unit 3, Day 2")] = 3, [Class("Unit 3, Day 3")] = 3, [Class("Unit 4, Day 1")] = 4,
        };
        foreach (JsonNode? each in Rule["whatCases"]!.AsArray())
        {
            var pages = new List<string>();
            foreach (JsonNode? title in each!["pages"]!.AsArray()) pages.Add(Class(title!.ToString()));
            SaveThatStopped.WhatWasAsked asked =
                SaveThatStopped.WhatWasAskedFor(pages, classes, "Unit", fromASheet: each["from"]!.ToString() == "sheet");
            Assert.Equal((each["expect"]!.ToString(), each["several"]!.GetValue<bool>()), (asked.What, asked.IsSeveral));
        }
    }

    [Fact]
    public void TheRowNamesAPageAndNeverAHiddenFile()
    {
        foreach (JsonNode? each in Rule["rowCases"]!.AsArray())
        {
            FactsQuestionRow? row = SaveThatStopped.RowFor(each!["path"]!.ToString(), each["program"]?.ToString());
            Assert.Equal((each["expect"]?["label"]?.ToString(), each["expect"]?["value"]?.ToString()), (row?.Label, row?.Value));
        }
    }

    [Fact]
    public void AnAssistantSaysTheSameFacts()
    {
        foreach (JsonNode? each in Rule["sentenceCases"]!.AsArray())
        {
            FactsQuestionRow? row = each!["label"] is { } label ? new FactsQuestionRow(label.ToString(), each["value"]!.ToString()) : null;
            var stopped = new SaveThatStopped(each["title"]!.ToString(), row);
            Assert.Equal(each["expect"]!.ToString(), stopped.AsSentences);
            // And whole across to the window.
            Assert.Equal(stopped, SaveThatStopped.FromJson(JsonNode.Parse(stopped.ToJson().ToJsonString())));
        }
    }

    [Fact]
    public void WhatIsTriedAgainIsTheContracts()
    {
        JsonNode retry = Rule["retry"]!;
        Assert.Equal(TimeSpan.FromSeconds(retry["forSeconds"]!.GetValue<int>()), SavePatience.AFewSeconds.TryFor);
        Assert.Equal(TimeSpan.FromMilliseconds(retry["everyMilliseconds"]!.GetValue<int>()), SavePatience.AFewSeconds.Between);
        Assert.Equal(SavePatience.AFewSeconds, new AssistWorkspace(_folder, new FakeLauncher()).Patience);
        foreach (JsonNode? each in retry["cases"]!.AsArray())
        {
            var kind = Enum.Parse<UndoRefusalKind>(each!["refusal"]!.ToString(), ignoreCase: true);
            var refusal = new UndoRefusal(kind, "a.md") { DiskIsFull = each["diskIsFull"]?.GetValue<bool>() ?? false };
            Assert.Equal(each["triedAgain"]!.GetValue<bool>(), SavePatience.MayPassByItself(refusal));
        }
        Assert.False(SavePatience.MayPassByItself(new UndoRefusal(UndoRefusalKind.CouldNotWrite)), "the list itself could not be written");
    }

    // ---- Functions: tried again by itself -----------------------------------------------

    /// <summary>A page held for two tries and then let go: the step goes in, and nothing is said. MUST FAIL with one try.</summary>
    [Fact]
    public void AStepIsMadeAgainUntilThePageIsLetGo()
    {
        int tries = 0;
        new SavePatience(TimeSpan.FromSeconds(20), TimeSpan.FromMilliseconds(1)).Make(() =>
        {
            tries++;
            if (tries <= 2) throw new UndoStepRefusedException(new UndoRefusal(UndoRefusalKind.FileIsInUse, "a.md"), "held");
        });
        Assert.Equal(3, tries);
    }

    [Fact]
    public void AStepThatCannotPassByItselfIsTriedOnce()
    {
        int tries = 0;
        Assert.Throws<UndoStepRefusedException>(() => SavePatience.AFewSeconds.Make(() =>
        {
            tries++;
            throw new UndoStepRefusedException(new UndoRefusal(UndoRefusalKind.ChangedSince, "a.md"), "changed");
        }));
        Assert.Equal(1, tries);
    }

    // ---- Functions: each place, with a page that is never let go ---------------------------

    /// <summary>
    /// The page in the way is really held by an open handle, and said to be
    /// OneDrive's: every page is as it was, the title is the change's own, and
    /// the same change goes in once the page is let go.
    /// </summary>
    [Theory]
    [InlineData("publishUnit", "Unit 1 was not published.")]
    [InlineData("publishTwo", "The pages you ticked were not published.")]
    [InlineData("hideTwo", "The pages you ticked were not hidden.")]
    [InlineData("wholeUnit", "Unit 1 was not published.")]
    [InlineData("makeRoom", "Room was not made for classes.")]
    [InlineData("reDate", "The classes were not re-dated.")]
    [InlineData("duplicate", "The page was not duplicated.")]
    public async Task EachPlaceSaysWhatWasNotDone(string change, string title)
    {
        if (change == "hideTwo")
        {
            foreach (int day in new[] { 1, 2, 3 })
                File.WriteAllText(Class($"Unit 1, Day {day}"), File.ReadAllText(Class($"Unit 1, Day {day}")).Replace("publish: false", "publish: true"));
        }
        var workspace = new AssistWorkspace(_folder, new FakeLauncher())
        {
            Surface = AssistSurface.Menu, Patience = Brief, ProgramsOfATest = new Says("Microsoft OneDrive"),
        };
        Func<Task> make = Change(workspace, change);
        var before = SectionSwapFixture.Snapshot(SectionFolder);

        AssistRefusal refusal;
        // Held for reading, shared for reading: planned and backed up, never written.
        using (new FileStream(Class("Unit 1, Day 2"), FileMode.Open, FileAccess.Read, FileShare.Read))
            refusal = await Assert.ThrowsAsync<AssistRefusal>(make);

        SaveThatStopped said = Assert.IsType<SaveThatStopped>(refusal.SaveStopped);
        Assert.Equal(title, said.Title);
        // Making room renames pages too, so the page it names may be the new name of the held one.
        if (change is "makeRoom" or "duplicate") Assert.NotNull(said.Row);
        else Assert.Equal(new FactsQuestionRow("In use", "Unit 1, Day 2, by Microsoft OneDrive"), said.Row);
        Assert.Equal(said.AsSentences, refusal.Message);
        Assert.Equal(before, SectionSwapFixture.Snapshot(SectionFolder));

        // Try Again, the page let go.
        await Change(workspace, change)();
        Assert.NotEqual(before, SectionSwapFixture.Snapshot(SectionFolder));
    }

    private static Func<Task> Change(AssistWorkspace workspace, string change)
    {
        switch (change)
        {
            case "publishUnit":
                PublishPlan three = workspace.PlanPublish(Code, 1, ["Unit 1, Day 1", "Unit 1, Day 2", "Unit 1, Day 3"], draft: false);
                return () => workspace.Apply(three, preview: false);
            case "publishTwo":
                PublishPlan two = workspace.PlanPublish(Code, 1, ["Unit 1, Day 1", "Unit 1, Day 2"], draft: false);
                return () => workspace.Apply(two, preview: false);
            case "hideTwo":
                PublishPlan hiding = workspace.PlanPublish(Code, 1, ["Unit 1, Day 2", "Unit 1, Day 3"], draft: true);
                return () => workspace.Apply(hiding, preview: false);
            case "wholeUnit":
                return () => workspace.ApplyWholeUnit(Code, 1, unit: 1, publishing: true, preview: false);
            case "makeRoom":
                InsertPlan room = workspace.PlanInsertClasses(Code, 1, unit: 1, atDay: 2, count: 1);
                return () => Task.Run(() => workspace.ApplyInsertClasses(room));
            case "reDate":
                var moved = new PlannedDate("Unit 1, Day 2", "courses/ICS3U/section1/All Classes/Unit 1, Day 2.md", "created",
                                            new DateOnly(2026, 9, 10), new DateOnly(2026, 9, 12), 2);
                var dates = new ReDatePlan
                {
                    CourseCode = Code, SectionNumber = 1, Block = "", Dates = [moved], Materials = [], Problems = [],
                    NonTeachingDays = [], UnusedMeetings = 0,
                };
                return () => Task.Run(() => workspace.ApplyReDate(dates));
            default:
                DuplicateClassPlan copy = workspace.PlanDuplicateClass(Code, 1, "Unit 1, Day 1");
                return () => Task.Run(() => workspace.ApplyDuplicateClass(copy));
        }
    }

    /// <summary>The model reads the class form, the teacher the course's own word.</summary>
    [Fact]
    public void AClubSaysItsOwnWord()
    {
        Assert.Equal("Room was not made for meetings.", new SaveThatStopped.Change.MadeRoom().TitleFor(ClassNoun.Meeting));
        Assert.Equal("The meetings were not re-dated.", new SaveThatStopped.Change.ReDated().TitleFor(ClassNoun.Meeting));
        Assert.Equal("The meeting was not added.", new SaveThatStopped.Change.Added().TitleFor(ClassNoun.Meeting));
        Assert.Equal("The class was not added.", new SaveThatStopped.Change.Added().TitleFor(ClassNoun.Class));
    }

    /// <summary>Left part way, a page does hold the new content: never said here.</summary>
    [Fact]
    public void AStepLeftPartWayIsNeverSaidAsNothingChanged()
    {
        var partWay = new UndoStepLeftPartWayException(new UndoRefusal(UndoRefusalKind.FileIsInUse, "a.md"), [], "part way");
        Assert.Null(SaveThatStopped.For(partWay, new SaveThatStopped.Change.Added(), ClassNoun.Class, _folder));
        Assert.Null(SaveThatStopped.For(new IOException("another"), new SaveThatStopped.Change.Added(), ClassNoun.Class, _folder));
    }

    // ---- Functions: from the menu's server to the window ---------------------------------

    /// <summary>From the menu the facts travel to the window beside the same words; an assistant gets the words alone.</summary>
    [Theory]
    [InlineData(AssistSurface.Menu)]
    [InlineData(AssistSurface.LocalWindow)]
    public async Task AHeldPageReachesTheWindowAsFacts(AssistSurface surface)
    {
        var tools = new PlantoirTools(new AssistWorkspace(_folder, new FakeLauncher())
        {
            Surface = surface, Patience = Brief, ProgramsOfATest = new Says(null),
        });
        CallToolResult result;
        using (new FileStream(Class("Unit 1, Day 2"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            result = await tools.PublishPages(Code, 1, new Progress<ProgressNotificationValue>(_ => { }), default,
                                              new[] { "Unit 1, Day 1", "Unit 1, Day 2" }, preview: false);
        }
        string text = string.Join("\n", result.Content.OfType<TextContentBlock>().Select(block => block.Text));
        AssistToolAnswer answer = AssistToolAnswer.FromResult(text, result.Meta);
        string title = surface == AssistSurface.Menu ? "The pages you ticked were not published." : "The pages you named were not published.";
        Assert.Equal(title + " Nothing was changed. Could not be saved: Unit 1, Day 2.", answer.Summary);
        if (surface == AssistSurface.Menu) Assert.Equal(title, Assert.IsType<SaveThatStopped>(answer.SaveStopped).Title);
        else Assert.Null(answer.SaveStopped);
    }

    /// <summary>The three sheets show the standard facts with Try Again. Read from source: the app cannot be loaded here.</summary>
    [Theory]
    [InlineData("SectionVerbDialog.cs", "else if (answer.SaveStopped is { } save) ShowThatTheSaveStopped(save, call);")]
    [InlineData("LinksChecklistDialog.cs", "ui.ShowThatTheSaveStopped(stopped);")]
    [InlineData("StartOfYearDialog.cs", "if (notSaved is not null) ShowThatTheSaveStopped(dialog, notSaved);")]
    public void EachSheetOffersTryAgain(string file, string shows)
    {
        string dialog = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", file));
        Assert.Contains(shows, dialog, StringComparison.Ordinal);
        Assert.Contains("FactsQuestionDialog.Body(stopped.AsQuestion, ", dialog, StringComparison.Ordinal);
        Assert.Contains("PrimaryButtonText = SaveThatStopped.TryAgainButton;", dialog, StringComparison.Ordinal);
        Assert.Contains("CloseButtonText = SaveThatStopped.CancelButton;", dialog, StringComparison.Ordinal);
    }

    // ---- Helpers ---------------------------------------------------------------------------

    private string Class(string title) => Path.Combine(CourseFolder, "section1", "All Classes", title + ".md");

    /// <summary>Windows names this program, or cannot name one.</summary>
    private sealed class Says(string? program) : IProgramUsingAFile
    {
        public FileHolders WhoHolds(string fullPath) =>
            program is null ? FileHolders.NoneOrCannotTell : new FileHolders(FileHoldersKind.OneName, program);
    }
}
