using System.IO.Compression;
using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.SharedMedia;
using Plantoir.Core.Undo;
using Plantoir.Mcp;

namespace Plantoir.Tests;

/// <summary>
/// #1043 (rulings 103, 104 and 154 of 2026-12-23): when the copy of the course
/// an action saves first cannot be saved, the teacher is told what was not
/// done, the file when it is one they can see, and the program when Windows
/// names it; never a path and never Windows' own message. The words and cases
/// are <c>course-management.json</c> → <c>backups.stoppedByTheBackup</c>.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class BackupStoppedTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string Code = "ICS3U";

    /// <summary>What .NET says of a held file: the full path, and its own words.</summary>
    private const string SystemMessage =
        @"The process cannot access the file 'C:\Users\t\Teaching\courses\ICS3U\.internal\x.json' because it is being used by another process.";

    private readonly string _folder = Directory.CreateTempSubdirectory("plantoir-1043").FullName;

    // ---- Computed properties -------------------------------------------------------

    private static JsonNode Rule => ContractLoader.LoadJson("course-management.json")["backups"]!["stoppedByTheBackup"]!;
    private static JsonNode Wording => Rule["wording"]!;
    private string CourseFolder => Path.Combine(_folder, "courses", Code);
    private string CoursesFolder => Path.Combine(_folder, "courses");
    private string Handout => Path.Combine(CourseFolder, "section1", "Unit 2 Handout.docx");
    private string Picture => Path.Combine(CourseFolder, "Media", "graph.png");

    // ---- Initializer ---------------------------------------------------------------

    public BackupStoppedTests()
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
        foreach (string title in new[] { "Unit 1, Day 1", "Unit 1, Day 2" })
            Write(Path.Combine(CourseFolder, "section1", "All Classes", title + ".md"),
                  "---\ndraft: false\ncreated: 2026-09-08T07:00:00.000-0400\n---\nBody.\n");
        Write(Handout, "A handout.");
        Write(Picture, "A picture.");
        var dates = new List<DateOnly>();
        for (int day = 0; day < 8; day++) dates.Add(new DateOnly(2026, 9, 8).AddDays(day * 2));
        TimetableMemory.Write(_folder, Code, 1, dates.ToArray(), "typed in by hand", new DateOnly(2026, 9, 8));
    }

    public void Dispose()
    {
        CourseArchiver.StoreForTesting.Value = null;
        CourseActivity.Reset();
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    // ---- Functions: the words --------------------------------------------------------

    [Fact]
    public void EveryWordIsTheContracts()
    {
        Assert.Equal(Wording["title"]!.ToString(), BackupStopped.TitleTemplate);
        Assert.Equal(Wording["inUse"]!.ToString(), BackupStopped.InUse);
        Assert.Equal(Wording["inUseBy"]!.ToString(), BackupStopped.InUseBy);
        Assert.Equal(Wording["fileByProgram"]!.ToString(), BackupStopped.FileByProgram);
        Assert.Equal(Wording["closeThatFile"]!.ToString(), BackupStopped.CloseThatFile);
        Assert.Equal(Wording["waitAMoment"]!.ToString(), BackupStopped.WaitAMoment);
        Assert.Equal(Wording["anyOther"]!.ToString(), BackupStopped.AnyOther);
        Assert.Equal(Wording["tryAgainButton"]!.ToString(), BackupStopped.TryAgainButton);
        Assert.Equal(Wording["cancelButton"]!.ToString(), BackupStopped.CancelButton);
        JsonObject endings = Wording["notDone"]!.AsObject();
        Assert.Equal(endings.Count, Enum.GetValues<BackupStopped.NotDone>().Length);
        foreach (BackupStopped.NotDone notDone in Enum.GetValues<BackupStopped.NotDone>())
            Assert.Equal(endings[Spelled(notDone)]!.ToString(), BackupStopped.Ending(notDone));
    }

    /// <summary>Every case of the contract, with the hold met as the store says it: the cause inside its own problem.</summary>
    [Fact]
    public void EveryCaseShowsTheContractsRowAndSentence()
    {
        JsonArray cases = Rule["cases"]!.AsArray();
        Assert.True(cases.Count >= 5, $"Only {cases.Count} cases");
        foreach (JsonNode? each in cases)
        {
            string why = each!["why"]!.ToString();
            string path = Path.Combine(CourseFolder, each["file"]!.ToString().Replace('/', Path.DirectorySeparatorChar));
            Write(path, "held");
            Exception error = SharedMediaProblem.CouldNotSave(SystemMessage, new FileHeldOpenException(path, new IOException(SystemMessage)));

            BackupStopped said = BackupStopped.For(TheCourse(), BackupStopped.NotDone.NoDatesChanged, error, new Says(each["program"]?.ToString()));

            Assert.Equal("ICS3U could not be backed up, so no dates were changed.", said.Title);
            Assert.True(Wording[each["sentence"]!.ToString()]!.ToString() == said.Sentence, $"{why}: {said.Sentence}");
            if (each["row"] is JsonObject row)
            {
                FactsQuestionRow shown = Assert.Single(said.Rows);
                Assert.True(row["label"]!.ToString() == shown.Label && row["value"]!.ToString() == shown.Value, $"{why}: {shown.Label}: {shown.Value}");
            }
            else Assert.True(said.Rows.Count == 0, why);
            NothingOfWindows(said.AsText);
        }
    }

    /// <summary>A file marked hidden, though its name has no dot, is never named.</summary>
    [Fact]
    public void AFileMarkedHiddenIsNotNamed()
    {
        File.SetAttributes(Handout, File.GetAttributes(Handout) | FileAttributes.Hidden);
        BackupStopped said = BackupStopped.For(TheCourse(), BackupStopped.NotDone.NothingChanged,
                                               new FileHeldOpenException(Handout, new IOException(SystemMessage)), new Says("Microsoft Word"));
        Assert.Equal("Microsoft Word", Assert.Single(said.Rows).Value);
        Assert.DoesNotContain("Handout", said.AsText, StringComparison.Ordinal);
        Assert.Equal(BackupStopped.WaitAMoment, said.Sentence);
    }

    /// <summary>Plantoir itself is never the program named: the row holds the file alone.</summary>
    [Fact]
    public void PlantoirIsNeverTheProgramNamed()
    {
        FileHolders onlyPlantoir = ProgramUsingAFileByRestartManager.Judge([new FileHolder(41, "Plantoir", 1)], ownProcess: 7);
        BackupStopped said = BackupStopped.For(TheCourse(), BackupStopped.NotDone.NothingChanged,
                                               new FileHeldOpenException(Handout, new IOException(SystemMessage)), new Answers(onlyPlantoir));
        Assert.Equal("Unit 2 Handout.docx", Assert.Single(said.Rows).Value);
        Assert.DoesNotContain("Plantoir", said.AsText, StringComparison.Ordinal);
    }

    /// <summary>A failure that is no hold: the working folder's sentence, no row, and nothing of Windows' own.</summary>
    [Fact]
    public void AnyOtherFailureSaysToCheckTheWorkingFolder()
    {
        foreach (Exception error in new Exception[]
                 {
                     new IOException(SystemMessage), new UnauthorizedAccessException(SystemMessage),
                     SharedMediaProblem.CouldNotSave(SystemMessage, new IOException(SystemMessage)),
                 })
        {
            BackupStopped said = BackupStopped.For(TheCourse(), BackupStopped.NotDone.NothingMoved, error, new Says("Microsoft Word"));
            Assert.Equal(BackupStopped.AnyOther, said.Sentence);
            Assert.Empty(said.Rows);
            NothingOfWindows(said.AsText);
        }
    }

    /// <summary>A picture nobody holds that cannot be read keeps its own approved sentence, which says what to do about it.</summary>
    [Fact]
    public void APictureThatCannotBeReadKeepsItsOwnSentence()
    {
        SharedMediaProblem unreadable = SharedMediaProblem.MediaUnreadable("graph.png");
        BackupStopped said = BackupStopped.For(TheCourse(), BackupStopped.NotDone.NothingChanged, unreadable, new Says(null));
        Assert.Equal(unreadable.Message, said.Sentence);
        Assert.Empty(said.Rows);
    }

    // ---- Functions: the nine places ----------------------------------------------------

    public static TheoryData<string, string> TheNinePlaces => new()
    {
        { "publish", "nothingChanged" }, { "wholeUnit", "nothingChanged" }, { "reDate", "noDatesChanged" },
        { "syncDates", "noDatesChanged" }, { "curriculum", "pageNotChanged" }, { "makeRoom", "nothingMoved" },
        { "duplicate", "nothingCopied" }, { "addClass", "noPagesCreated" }, { "menuCopy", "nothingCopied" },
    };

    /// <summary>Each of the nine says its own ending, the file and the program, changes nothing, and shows no path. MUST FAIL with the system's message.</summary>
    [Theory]
    [MemberData(nameof(TheNinePlaces))]
    public async Task EachActionSaysWhatItDidNotDo(string action, string ending)
    {
        AssistWorkspace workspace = new(_folder, new FakeLauncher())
        {
            BackUpACourse = (_, _, _) => throw SharedMediaProblem.CouldNotSave(
                SystemMessage, new FileHeldOpenException(Handout, new IOException(SystemMessage))),
            ProgramsOfATest = new Says("Microsoft Word"),
        };
        Func<Task> change = Change(workspace, action);
        var before = SectionSwapFixture.Snapshot(CourseFolder);

        AssistRefusal refusal = await Assert.ThrowsAsync<AssistRefusal>(change);

        BackupStopped said = Assert.IsType<BackupStopped>(refusal.BackupStopped);
        Assert.Equal($"ICS3U could not be backed up, so {Wording["notDone"]![ending]}.", said.Title);
        Assert.Equal($"{said.Title}\n\nIn use: Unit 2 Handout.docx, by Microsoft Word.\n\n{BackupStopped.CloseThatFile}", refusal.Message);
        Assert.Equal(refusal.Message, refusal.ForTheTeacher);
        Assert.Equal(before, SectionSwapFixture.Snapshot(CourseFolder));
    }

    /// <summary>The change, planned already, so only the copy is left to fail.</summary>
    private static Func<Task> Change(AssistWorkspace workspace, string action)
    {
        var moved = new PlannedDate("Unit 1, Day 2", "courses/ICS3U/section1/All Classes/Unit 1, Day 2.md", "created",
                                    new DateOnly(2026, 9, 8), new DateOnly(2026, 9, 10), 2);
        switch (action)
        {
            case "publish":
                PublishPlan hiding = workspace.PlanPublish(Code, 1, ["Unit 1, Day 2"], draft: true);
                return () => workspace.Apply(hiding, preview: false);
            case "publishAHiddenPage":
                PublishPlan showing = workspace.PlanPublish(Code, 1, [HiddenPage], draft: false);
                return () => workspace.Apply(showing, preview: false);
            case "wholeUnit":
                return () => workspace.ApplyWholeUnit(Code, 1, unit: 1, publishing: false, preview: false);
            case "reDate":
            case "rollOver":
                var dates = new ReDatePlan
                {
                    CourseCode = Code, SectionNumber = 1, Block = "", Dates = [moved], Materials = [], Problems = [],
                    NonTeachingDays = [], UnusedMeetings = 0,
                };
                return () => Task.Run(() => workspace.ApplyReDate(dates, isARollover: action == "rollOver"));
            case "syncDates":
                var sync = new SyncPlan { CourseCode = Code, SectionNumber = 1, Anchors = ["Unit 1, Day 1"], Dates = [moved], Problems = [] };
                return () => Task.Run(() => workspace.ApplySyncDates(sync));
            case "curriculum":
                var mentions = new CurriculumMentionsPlan
                {
                    CourseCode = Code, SectionNumber = 1, PageTitle = moved.Title, RelativePath = moved.RelativePath,
                    Adding = [new AssistWorkspace.Expectation("A1.1", "An expectation.", "courses/ICS3U/Curriculum/A1.1.md")],
                    AlreadyThere = [], Unknown = [], HasBlockAlready = false,
                };
                return () => Task.Run(() => workspace.ApplyCurriculumMentions(mentions));
            case "makeRoom":
                InsertPlan room = workspace.PlanInsertClasses(Code, 1, unit: 1, atDay: 2, count: 1);
                return () => Task.Run(() => workspace.ApplyInsertClasses(room));
            case "duplicate":
                DuplicateClassPlan copy = workspace.PlanDuplicateClass(Code, 1, "Unit 1, Day 1");
                return () => Task.Run(() => workspace.ApplyDuplicateClass(copy));
            case "addClass":
                NewClassesPlan next = workspace.PlanAddNextClass(Code, 1);
                return () => Task.Run(() => workspace.ApplyAddClasses(next));
            case "howITeach":
                return () => Task.Run(() => workspace.WriteHowITeach(Code, "I teach by asking first.", ""));
            default:
                AssistWorkspace.MenuDuplicateRequest request = workspace.PlanMenuDuplicate(Code, 1, "section1/All Classes/Unit 1, Day 1.md");
                return () => Task.Run(() => workspace.ApplyMenuDuplicate(request));
        }
    }

    // ---- Functions: the contract's places (rulings 222.2, 223.1, 223.2, 224.G4 and 224.2) ---------

    /// <summary>
    /// The rows of <c>places</c> that are the Mac's alone: an assistant's
    /// class dates, before which Windows makes no backup (ruling 224.2).
    /// </summary>
    private static readonly string[] TheMacsPlaces = ["classDatesFromAnAssistant"];

    /// <summary>A page students cannot see yet, for the change that publishes it.</summary>
    private const string HiddenPage = "Unit 1, Day 3";

    /// <summary>
    /// The changes that stand for one of the contract's places, each with who
    /// asks for it. A whole unit is Publish Pages or Hide Pages too.
    /// </summary>
    private static (string Action, AssistSurface Surface)[] WaysOfAsking(string place) => place switch
    {
        "rollOverFromTheMenu" => [("rollOverWithTheDatesRight", AssistSurface.Menu), ("rollOver", AssistSurface.Menu)],
        "getReadyForTheStartOfTheYear" => [("getReady", AssistSurface.LocalWindow)],
        "linksToHiddenPages" => [("links", AssistSurface.LocalWindow)],
        "publishPages" => FromTheMenuAndFromAnAssistant("publishAHiddenPage"),
        "hidePages" => [.. FromTheMenuAndFromAnAssistant("publish"), .. FromTheMenuAndFromAnAssistant("wholeUnit")],
        "reDateClasses" => FromTheMenuAndFromAnAssistant("reDate"),
        "makeRoom" => FromTheMenuAndFromAnAssistant("makeRoom"),
        "addClass" => FromTheMenuAndFromAnAssistant("addClass"),
        "duplicateAClassFromTheMenu" => [("menuCopy", AssistSurface.Menu)],
        "duplicateAClassFromAnAssistant" => [("duplicate", AssistSurface.LocalWindow), ("duplicate", AssistSurface.Outside)],
        "addCurriculumMentions" => [("curriculum", AssistSurface.LocalWindow), ("curriculum", AssistSurface.Outside)],
        "rollOverFromAnAssistant" => [("rollOver", AssistSurface.LocalWindow), ("rollOver", AssistSurface.Outside)],
        "renameUnitWord" => [("renameUnitWord", AssistSurface.LocalWindow)],   // Course Settings asks: no assistant and no menu does
        "writeHowITeach" => [("howITeach", AssistSurface.LocalWindow), ("howITeach", AssistSurface.Outside)],
        _ => throw new Xunit.Sdk.XunitException($"no such place here: {place}"),
    };

    private static (string Action, AssistSurface Surface)[] FromTheMenuAndFromAnAssistant(string action) =>
        [(action, AssistSurface.Menu), (action, AssistSurface.LocalWindow)];

    /// <summary>
    /// Every one of the contract's <c>places</c> that applies to Windows, its
    /// copy refused by the store: the ruled title and sentence, and not one
    /// file changed. The rows left out are named, so no mark can
    /// outlive its reason. MUST FAIL with any place's old sentence back.
    /// </summary>
    [Fact]
    public async Task EachPlaceSaysTheRuledMessage()
    {
        Write(Path.Combine(CourseFolder, "section1", "All Classes", HiddenPage + ".md"),
              "---\ndraft: true\ncreated: 2026-09-10T07:00:00.000-0400\n---\nBody.\n");
        JsonArray places = Rule["places"]!.AsArray();
        Assert.True(places.Count >= 15, $"Only {places.Count} places");
        var notOnWindows = new List<string>();
        foreach (JsonNode? each in places)
        {
            string place = each!["place"]!.ToString();
            if (each["appliesOn"] is JsonArray only && !only.Any(platform => platform!.ToString() == "windows"))
            {
                notOnWindows.Add(place);
                continue;
            }
            string ending = Wording["notDone"]![each["notDone"]!.ToString()]!.ToString();
            foreach ((string action, AssistSurface surface) in WaysOfAsking(place))
            {
                string asked = $"{place}, {action}, {surface}";
                var workspace = new AssistWorkspace(_folder, new FakeLauncher(), undo: new UndoHistory()) { Surface = surface };
                Func<Task<BackupStopped?>> stopped = Stopped(workspace, action);
                var before = SectionSwapFixture.Snapshot(CourseFolder);
                BackupStopped? said;
                CourseArchiver.StoreForTesting.Value = _ => throw new IOException(SystemMessage);
                try { said = await stopped(); }
                finally { CourseArchiver.StoreForTesting.Value = null; }

                Assert.True(said is not null, $"{asked}: not the ruled message");
                string title = Wording["title"]!.ToString().Replace("{CODE}", Code).Replace("{NOT_DONE}", ending);
                Assert.True(title == said.Title, $"{asked}: {said.Title}");
                Assert.Equal(Wording["anyOther"]!.ToString(), said.Sentence);
                Assert.Empty(said.Rows);
                NothingOfWindows(said.AsText);
                Assert.Equal(before, SectionSwapFixture.Snapshot(CourseFolder));
            }
        }
        Assert.Equal(TheMacsPlaces, notOnWindows);
    }

    /// <summary>The change, ready to be asked for once the store refuses, and what it then says; null when that is not the ruled message.</summary>
    private Func<Task<BackupStopped?>> Stopped(AssistWorkspace workspace, string action)
    {
        switch (action)
        {
            case "rollOverWithTheDatesRight":
                return () => Task.FromResult(
                    Assert.Throws<AssistRefusal>(() => workspace.BackUpBeforeARolloverFromTheMenu(Code, 1)).BackupStopped);
            case "getReady":
                StartOfYearProposal ready = workspace.PlanStartOfYear(Code, 1);
                return () => Task.FromResult(
                    workspace.PrepareForStartOfYear(Code, 1, ready.Code, StartOfYearAskedFrom.TheApp,
                                                    new BackupOccasion.BeforeAnAction()).BackupStopped);
            case "links":
                var row = new LinksChecklistRow("section1/All Classes/Unit 1, Day 2", "class", true, [], "Unit 1, Day 2", "2026-09-08", null, null);
                LinksChecklistSheet links = workspace.OpenLinksChecklist(new LinksChecklistOffer(Code, 1, "build-1", [row]));
                return () => Task.FromResult(Assert.Throws<AssistRefusal>(() => workspace.PublishAndRemember(links)).BackupStopped);
            case "renameUnitWord":
                Course course = TheCourse();
                UnitWordRenamePlan word = UnitWordRenamer.Plan("Unit", "Module", UnitWordRenamer.Facts(course));
                return () =>
                {
                    // Carried as the sheet the Rename dialog gives way to, buttons and all.
                    FactsQuestion? shown = Assert.Throws<UnitWordRenameProblem>(() => UnitWordRenamer.Rename(word, course, CoursesFolder)).OwnMessage;
                    if (shown is null) return Task.FromResult<BackupStopped?>(null);
                    Assert.Equal(Wording["tryAgainButton"]!.ToString(), shown.Action);
                    Assert.Equal(Wording["cancelButton"]!.ToString(), shown.Cancel);
                    return Task.FromResult<BackupStopped?>(new BackupStopped(shown.Title, shown.Message, shown.Rows));
                };
            default:
                Func<Task> change = Change(workspace, action);
                return async () => (await Assert.ThrowsAsync<AssistRefusal>(change)).BackupStopped;
        }
    }

    /// <summary>
    /// Get Ready and the links checklist say it in the sheet that is up, with
    /// Try Again and Cancel, so no second dialog is asked for; the ticks are
    /// kept behind it; and a list shown again because the section changed
    /// waits its turn. Read from source: the app cannot be loaded here.
    /// </summary>
    [Fact]
    public void TheTwoSheetsSayItThemselvesWithTryAgain()
    {
        string links = View("LinksChecklistDialog.cs"), ready = View("StartOfYearDialog.cs");
        Assert.Contains("ui.ShowThatTheBackupStopped(notBackedUp);", links);
        Assert.Contains("else if (backupStopped is not null) ShowThatTheBackupStopped(dialog, backupStopped);", ready);
        foreach (string dialog in new[] { links, ready })
        {
            int start = dialog.IndexOf("void ShowThatTheBackupStopped(", StringComparison.Ordinal);
            Assert.True(start >= 0, "the sheet does not say that the backup stopped");
            string drawn = dialog[start..dialog.IndexOf("\n    }", start, StringComparison.Ordinal)];
            Assert.Contains("FactsQuestionDialog.Body(stopped.AsQuestion, ", drawn);
            Assert.Contains("PrimaryButtonText = BackupStopped.TryAgainButton;", drawn);
            Assert.Contains("CloseButtonText = BackupStopped.CancelButton;", drawn);
            Assert.DoesNotContain("ShowAsync", drawn);
            if (dialog == links) Assert.Contains("_beforeItStopped ??= (_dialog.Title, _dialog.Content);", drawn);
        }
        // A section changed before Try Again shows its list as it stands now, at its turn.
        Assert.Contains("if (copyForTryAgain is not null || notSaved is not null || backupStopped is not null)", ready);
        Assert.Contains("OfferAsync(folder, course, section, showInTurn ?? show, folderMovedMeanwhile,", ready);
        Assert.Contains("showInTurn: ShowWhenTheSlotIsFree);", View("SidebarPane.xaml.cs"));
        // Roll Over's Try Again looks at the website and its domains again, as its own stop does.
        Assert.Contains("if (_rollOver is not null && _planCall is not null) await TryAgain(_planCall);", View("SectionVerbDialog.cs"));
    }

    private static string View(string file) =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", file)).Replace("\r\n", "\n");

    // ---- Functions: from the menu's server to the window ---------------------------------

    /// <summary>A file really held, from the menu: the facts travel to the window beside the same words. An assistant gets the words alone.</summary>
    [Theory]
    [InlineData(AssistSurface.Menu)]
    [InlineData(AssistSurface.LocalWindow)]
    [InlineData(AssistSurface.Outside)]
    public async Task AHeldFileReachesTheWindowAsFacts(AssistSurface surface)
    {
        var tools = new PlantoirTools(new AssistWorkspace(_folder, new FakeLauncher())
        {
            Surface = surface, ProgramsOfATest = new Says("Microsoft Word"),
        });
        var before = SectionSwapFixture.Snapshot(CourseFolder);
        CallToolResult result;
        using (HeldFiles.PausingWith(_ => { }))
        using (Hold(Handout)) result = await tools.ReDateClasses(Code, 1);

        string text = string.Join("\n", result.Content.OfType<TextContentBlock>().Select(block => block.Text));
        AssistToolAnswer answer = AssistToolAnswer.FromResult(text, result.Meta);
        Assert.Equal("ICS3U could not be backed up, so no dates were changed.\n\nIn use: Unit 2 Handout.docx, by Microsoft Word.\n\n"
                     + BackupStopped.CloseThatFile, answer.Summary);
        Assert.Equal(before, SectionSwapFixture.Snapshot(CourseFolder));
        if (surface != AssistSurface.Menu)
        {
            Assert.Null(answer.BackupStopped);
            return;
        }
        BackupStopped shown = Assert.IsType<BackupStopped>(answer.BackupStopped);
        Assert.Equal(answer.Summary, shown.AsText);
        Assert.Equal("In use, Unit 2 Handout.docx, by Microsoft Word", Assert.Single(shown.AsQuestion.Rows).Spoken);
    }

    /// <summary>A value of another shape is no sheet; the text is then shown.</summary>
    [Fact]
    public void AnotherShapeIsNoSheet()
    {
        Assert.Null(BackupStopped.FromJson(null));
        Assert.Null(BackupStopped.FromJson(JsonValue.Create("ICS3U")));
        Assert.Null(BackupStopped.FromJson(new JsonObject { ["title"] = "T", ["sentence"] = "S" }));
        Assert.Null(BackupStopped.FromJson(new JsonObject { ["title"] = "T", ["sentence"] = "S", ["rows"] = new JsonArray { JsonValue.Create(1) } }));
    }

    /// <summary>The menu's dialog draws those facts with the one facts drawing, under the refusal's own title, and Try Again makes the read plan again. Read from source: the app cannot be loaded here.</summary>
    [Fact]
    public void TheMenusDialogShowsTheStandardSheetWithTryAgain()
    {
        string dialog = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SectionVerbDialog.cs"));
        Assert.Contains("else if (answer.BackupStopped is { } stopped) ShowThatTheBackupStopped(stopped, call);", dialog);
        Assert.Contains("FactsQuestionDialog.Body(stopped.AsQuestion, ", dialog);
        Assert.Contains("_dialog.Title = stopped.Title;", dialog);
        Assert.Contains("_dialog.PrimaryButtonText = BackupStopped.TryAgainButton;", dialog);
        Assert.Contains("_changeThatStopped is { } change) await TryTheChangeAgain(change);", dialog);
        Assert.Contains("is { } read) await RunPlan(asked, alreadyRead: read);", dialog);
    }

    // ---- Functions: a hold that ends by itself ---------------------------------------------

    /// <summary>A page or a picture let go within the pauses is backed up, once, and nothing is said. MUST FAIL with no second try.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFileLetGoInTimeIsBackedUp(bool aPicture)
    {
        FileStream held = Hold(aPicture ? Picture : Handout);
        int pauses = 0;
        string zip;
        using (HeldFiles.PausingWith(_ => { pauses += 1; held.Dispose(); }))
            zip = CourseArchiver.BackUpCourse(TheCourse(), CoursesFolder, FromTheMenu);
        Assert.Equal(1, pauses);
        using ZipArchive archive = ZipFile.OpenRead(zip);
        Assert.Single(archive.Entries, entry => entry.FullName == "ICS3U/section1/Unit 2 Handout.docx");
    }

    /// <summary>A page or a picture held throughout: every pause is spent, then it is said, with the file's own name.</summary>
    [Theory]
    [InlineData(false, "Unit 2 Handout.docx")]
    [InlineData(true, "graph.png")]
    public void AFileHeldThroughoutIsNamed(bool aPicture, string name)
    {
        var pauses = new List<int>();
        using FileStream held = Hold(aPicture ? Picture : Handout);
        Exception error;
        using (HeldFiles.PausingWith(pauses.Add))
            error = Assert.ThrowsAny<Exception>(() => { CourseArchiver.BackUpCourse(TheCourse(), CoursesFolder, FromTheMenu); });
        Assert.Equal(HeldFiles.Pauses, pauses);
        BackupStopped said = BackupStopped.For(TheCourse(), BackupStopped.NotDone.NothingChanged, error, new Says(null));
        Assert.Equal(name, Assert.Single(said.Rows).Value);
        Assert.Equal(BackupStopped.CloseThatFile, said.Sentence);
        NothingOfWindows(said.AsText);
    }

    // ---- Helpers ---------------------------------------------------------------------------

    private static BackupOccasion FromTheMenu => new BackupOccasion.Menu(1, SubjectMenuLayout.Menu.Classes);

    private Course TheCourse() => Workspace.DiscoverCourses(_folder).Single(course => course.Code == Code);

    private static FileStream Hold(string path) => new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private static string Spelled(BackupStopped.NotDone notDone)
    {
        string name = notDone.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    private static void NothingOfWindows(string said)
    {
        Assert.DoesNotContain("\\", said, StringComparison.Ordinal);
        Assert.DoesNotContain("process", said, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("being used", said, StringComparison.Ordinal);
    }

    /// <summary>Windows names this program, or cannot name one.</summary>
    private sealed class Says(string? program) : IProgramUsingAFile
    {
        public FileHolders WhoHolds(string fullPath) =>
            program is null ? FileHolders.NoneOrCannotTell : new FileHolders(FileHoldersKind.OneName, program);
    }

    private sealed class Answers(FileHolders holders) : IProgramUsingAFile
    {
        public FileHolders WhoHolds(string fullPath) => holders;
    }
}
