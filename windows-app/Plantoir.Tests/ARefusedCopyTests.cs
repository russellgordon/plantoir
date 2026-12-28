using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Text.Json.Nodes;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.SharedMedia;
using Plantoir.Mcp;

namespace Plantoir.Tests;

/// <summary>
/// #912 W13b, the mac's 785b-5b ("a refused one publishes nothing and is handled by each
/// action as a failed copy is today"): every action that saves a copy on the teacher's behalf
/// meets a refused small copy as it meets a failed copy, saying the store's sentence wherever
/// today's path shows the error's message and never falling back to a whole zip; every app
/// path to the door runs off the UI thread; and a small copy made by each action is read by
/// every door that reads a backup. A copy is refused through #912 W13a's store seam
/// (<see cref="CourseArchiver.StoreForTesting"/>): the real door, with a store that stops
/// after its pending list is written, as the system ending a copy does.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class ARefusedCopyTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "ICS3U";

    private readonly SectionSwapFixture _fixture = new();

    private readonly byte[] _firstPicture = RandomNumberGenerator.GetBytes(4_000);

    private readonly byte[] _secondPicture = RandomNumberGenerator.GetBytes(3_000);

    private static readonly IProgress<ProgressNotificationValue> NoProgress = new Progress<ProgressNotificationValue>((ProgressNotificationValue _) => { });

    /// <summary>The words the refusing store's system error carries: they must reach the trail only.</summary>
    private const string SystemWords = "disk said no";

    // MARK: - Computed properties

    private string BackupsOfTheCourse => CourseArchiver.BackupsDirectory(_fixture.CoursesDir, Code);

    private static string StoresSentence =>
        ContractLoader.LoadJson("course-management.json")["backups"]!["sharedMedia"]!["wording"]!["couldNotSave"]!.GetValue<string>();

    private static string WindowsApp => Path.Combine(ContractLoader.RepositoryRoot, "windows-app");

    // MARK: - Initializer

    public ARefusedCopyTests()
    {
        File.WriteAllText(Path.Combine(_fixture.Folder, "preview.ps1"), "# marker");
        File.WriteAllText(Path.Combine(_fixture.Folder, "deploy.ps1"), "# marker");
        string classes = Path.Combine(_fixture.CourseDir, "section1", "All Classes");
        int day = 8;
        foreach (string title in new[] { "Unit 1, Day 1", "Unit 1, Day 2", "Unit 1, Day 3" })
        {
            File.WriteAllText(Path.Combine(classes, title + ".md"),
                $"---\npublish: true\ncreated: 2026-09-{day:00}T07:00:00.000-0400\n---\nBody of {title}.\n");
            day += 1;
        }
        string media = Path.Combine(_fixture.CourseDir, "Media");
        Directory.CreateDirectory(media);
        File.WriteAllBytes(Path.Combine(media, "diagram.png"), _firstPicture);
        File.WriteAllBytes(Path.Combine(media, "photo.jpg"), _secondPicture);
        ActivityTrail.SetCustomLogPathForTesting(_fixture.TrailPath);
    }

    public void Dispose()
    {
        CourseArchiver.StoreForTesting.Value = null;
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        _fixture.Dispose();
    }

    // MARK: - Functions: the tests

    /// <summary>
    /// The start of the year from the app is not done: nothing changed, no zip, the trail's reason, and the
    /// one ruled message (222.2). Try Again saves a copy afresh and does it. MUST FAIL with the assistant's sentence.
    /// </summary>
    [Fact]
    public void TheStartOfTheYearIsNotDoneWhenItsCopyIsRefused()
    {
        AssistWorkspace workspace = LocalWindow();
        StartOfYearProposal proposal = workspace.PlanStartOfYear(Code, 1);
        Assert.NotNull(proposal.Plan.First);
        Assert.False(proposal.Plan.NothingToDo, "the fixture's start of the year must have something to do");
        var before = SectionSwapFixture.Snapshot(_fixture.CourseDir);
        RefuseEveryCopy();

        StartOfYearOutcome outcome = workspace.PrepareForStartOfYear(Code, 1, proposal.Code, StartOfYearAskedFrom.TheApp,
            new BackupOccasion.BeforeAnAction());

        Assert.False(outcome.Changed);
        BackupStopped stopped = Assert.IsType<BackupStopped>(outcome.BackupStopped);
        Assert.Equal("ICS3U could not be backed up, so nothing was changed.", stopped.Title);
        Assert.Equal("Make sure your working folder is available and has free space, then try again.", stopped.Sentence);
        Assert.Empty(stopped.Rows);
        Assert.Equal(stopped.AsText, outcome.Message);
        Assert.Null(outcome.SaveStopped);
        Assert.Null(outcome.CopyForTryAgain);
        Assert.Equal(before, SectionSwapFixture.Snapshot(_fixture.CourseDir));
        Assert.Empty(ZipsOfTheCourse());
        string notDone = Assert.Single(TrailLinesContaining("did not get ready for the start of the year"));
        Assert.EndsWith("(backupFailed)", notDone, StringComparison.Ordinal);

        CourseArchiver.StoreForTesting.Value = null;
        StartOfYearOutcome again = workspace.PrepareForStartOfYear(Code, 1, proposal.Code, StartOfYearAskedFrom.TheApp,
            new BackupOccasion.BeforeAnAction(), outcome.CopyForTryAgain);
        Assert.True(again.Changed, again.Message);
        Assert.Null(again.BackupStopped);
        Assert.Single(ZipsOfTheCourse());
    }

    /// <summary>
    /// The working folder is away when Go or Try Again is pressed: the ruled message, never an
    /// error that ends Plantoir; once it is back, Try Again goes on. MUST FAIL with the refusal thrown.
    /// </summary>
    [Fact]
    public void GetReadyWithTheWorkingFolderAwaySaysTheMessageAndGoesOnOnceItIsBack()
    {
        AssistWorkspace workspace = LocalWindow();
        StartOfYearProposal proposal = workspace.PlanStartOfYear(Code, 1);
        Course course = _fixture.Course();
        string away = _fixture.CoursesDir + "-away";
        Directory.Move(_fixture.CoursesDir, away);
        StartOfYearOutcome outcome;
        try
        {
            Assert.Null(workspace.StartOfYearHasChangedSince(proposal));
            AssistRefusal refusal = Assert.Throws<AssistRefusal>(() =>
                workspace.PrepareForStartOfYear(Code, 1, proposal.Code, StartOfYearAskedFrom.TheApp, new BackupOccasion.BeforeAnAction()));
            outcome = workspace.StartOfYearWithoutItsCourse(course, 1, refusal, copyAlreadySaved: null);
        }
        finally { Directory.Move(away, _fixture.CoursesDir); }

        BackupStopped stopped = Assert.IsType<BackupStopped>(outcome.BackupStopped);
        Assert.Equal("ICS3U could not be backed up, so nothing was changed.", stopped.Title);
        Assert.Equal("Make sure your working folder is available and has free space, then try again.", stopped.Sentence);
        Assert.False(workspace.StartOfYearHasChangedSince(proposal));
        Assert.True(workspace.PrepareForStartOfYear(Code, 1, proposal.Code, StartOfYearAskedFrom.TheApp,
            new BackupOccasion.BeforeAnAction(), outcome.CopyForTryAgain).Changed);

        // The sheet asks through both, so its press meets no refusal it does not catch.
        string sheet = File.ReadAllText(Path.Combine(WindowsApp, "Plantoir", "Views", "StartOfYearDialog.cs"));
        Assert.Contains("changed = await Task.Run(() => workspace.StartOfYearHasChangedSince(proposal));", sheet);
        Assert.Contains("if (changed is not null)", sheet);
        Assert.Contains("catch (AssistRefusal refusal) { outcome = workspace.StartOfYearWithoutItsCourse(course, section, refusal, copyForTryAgain, copyToReplace); }", sheet);
    }

    /// <summary>An assistant keeps its own sentence, told apart by who asked: never the app's message. MUST FAIL with an assistant given it.</summary>
    [Theory]
    [InlineData(StartOfYearAskedFrom.TheAssistant)]
    [InlineData(StartOfYearAskedFrom.AnOutsideAssistant)]
    public void AnAssistantsStartOfTheYearKeepsItsOwnSentence(StartOfYearAskedFrom from)
    {
        AssistWorkspace workspace = LocalWindow();
        StartOfYearProposal proposal = workspace.PlanStartOfYear(Code, 1);
        var before = SectionSwapFixture.Snapshot(_fixture.CourseDir);
        RefuseEveryCopy();

        StartOfYearOutcome outcome = workspace.PrepareForStartOfYear(Code, 1, proposal.Code, from);

        Assert.False(outcome.Changed);
        Assert.Equal(AssistWording.StartOfYearNeedsABackup(Code), outcome.Message);
        Assert.Null(outcome.BackupStopped);
        Assert.Equal(before, SectionSwapFixture.Snapshot(_fixture.CourseDir));
    }

    /// <summary>The unit word rename says the backup's own message (ruling 225.2), never the store's sentence: no page and no setting changed, no zip.</summary>
    [Fact]
    public void TheUnitWordIsNotRenamedWhenItsCopyIsRefused()
    {
        Course course = _fixture.Course();
        UnitWordRenamePlan plan = UnitWordRenamer.Plan("Unit", "Module", UnitWordRenamer.Facts(course));
        Assert.NotEmpty(plan.Renames);
        var before = SectionSwapFixture.Snapshot(_fixture.CourseDir);
        RefuseEveryCopy();

        UnitWordRenameProblem problem = Assert.Throws<UnitWordRenameProblem>(() => UnitWordRenamer.Rename(plan, course, _fixture.CoursesDir));

        JsonNode words = ContractLoader.LoadJson("course-management.json")["backups"]!["stoppedByTheBackup"]!["wording"]!;
        FactsQuestion message = Assert.IsType<FactsQuestion>(problem.OwnMessage);
        Assert.Equal(words["title"]!.GetValue<string>().Replace("{CODE}", Code, StringComparison.Ordinal)
            .Replace("{NOT_DONE}", words["notDone"]!["nothingRenamed"]!.GetValue<string>(), StringComparison.Ordinal), message.Title);
        Assert.Equal(words["anyOther"]!.GetValue<string>(), message.Message);
        Assert.Empty(message.Rows);
        Assert.False(problem.ChangedTheCourse);
        Assert.Equal(before, SectionSwapFixture.Snapshot(_fixture.CourseDir));
        Assert.Empty(ZipsOfTheCourse());
    }

    /// <summary>Copy a Page with the real door is refused with today's key, writes nothing, and remembers no copy. A guard.</summary>
    [Fact]
    public void CopyAPageIsRefusedWhenItsCopyIsRefused()
    {
        (CoursePageCopy.Request request, CoursePageCopy.Session session) = ACopyOfAPage();
        var before = SectionSwapFixture.Snapshot(_fixture.CourseDir);
        RefuseEveryCopy();

        CoursePageCopy.Outcome outcome = CoursePageCopy.Copy(CoursePageCopy.MakePlan(request), request, session);

        Assert.Equal("theCopyOfTheCourseCouldNotBeSaved", outcome.Refusal);
        Assert.Equal(before, SectionSwapFixture.Snapshot(_fixture.CourseDir));
        Assert.Null(session.BackupName);
        Assert.Empty(ZipsOfTheCourse());

        CourseArchiver.StoreForTesting.Value = null;
        CoursePageCopy.Outcome again = CoursePageCopy.Copy(CoursePageCopy.MakePlan(request), request, session);
        Assert.Null(again.Refusal);
        Assert.Single(ZipsOfTheCourse());
    }

    /// <summary>The assistant's refused copy says the backup stopped the change, trails the store's sentence, is never remembered, and is tried again. A guard.</summary>
    [Fact]
    public async Task TheAssistantsRefusedCopyIsNotRememberedAndIsTriedAgain()
    {
        AssistWorkspace workspace = LocalWindow();
        var tools = new PlantoirTools(workspace);
        RefuseEveryCopy();

        CallToolResult refused = await tools.UnpublishPages(Code, 1, NoProgress, default, new[] { "Unit 1, Day 2" }, preview: false);

        AssertSaysTheBackupStoppedIt(refused.Summary());
        Assert.Contains("publish: true", ReadClass("Unit 1, Day 2"));
        Assert.Empty(ZipsOfTheCourse());
        Assert.Contains($"{Code}/1 · assistant could not back up the course: {StoresSentence}", _fixture.Trail());
        Assert.Null(workspace.ConversationBackupPath);

        CourseArchiver.StoreForTesting.Value = null;
        await tools.UnpublishPages(Code, 1, NoProgress, default, new[] { "Unit 1, Day 2" }, preview: false);

        Assert.Contains("publish: false", ReadClass("Unit 1, Day 2"));
        string copy = Assert.Single(ZipsOfTheCourse());
        Assert.Matches(@"_assistant-section1_shared-media\.zip$", copy);
    }

    /// <summary>A Section menu change on a refused course changes nothing and trails the store's sentence. A guard.</summary>
    [Fact]
    public async Task TheMenusRefusedCopyStopsTheChange()
    {
        var tools = new PlantoirTools(Menu());
        RefuseEveryCopy();
        var before = SectionSwapFixture.Snapshot(_fixture.CourseDir);

        CallToolResult refused = await tools.UnpublishPages(Code, 1, NoProgress, default,
            new[] { "section1/All Classes/Unit 1, Day 2" }, preview: false);

        AssertSaysTheBackupStoppedIt(refused.Summary());
        Assert.Equal(before, SectionSwapFixture.Snapshot(_fixture.CourseDir));
        Assert.Empty(ZipsOfTheCourse());
        Assert.Contains($"{Code}/1 · " + AssistWorkspace.MenuCouldNotBackUpLine(SubjectMenuLayout.Menu.Section, ClassNoun.Class, StoresSentence),
            _fixture.Trail());
    }

    /// <summary>back_up_course on a refused course answers the store's sentence alone: no store folder, no file name, no system words.</summary>
    [Fact]
    public void TheBackUpToolSaysTheStoresSentence()
    {
        var tools = new PlantoirTools(LocalWindow());
        RefuseEveryCopy();

        CallToolResult answer = tools.BackUpCourse(Code, 1);

        Assert.Equal(StoresSentence, answer.Summary());
        Assert.Equal(StoresSentence, answer.Detail());
        Assert.DoesNotContain(SharedMediaNames.StoreFolder, answer.Detail(), StringComparison.Ordinal);
        Assert.DoesNotContain("_backup_", answer.Detail(), StringComparison.Ordinal);
        Assert.DoesNotContain(SystemWords, answer.Detail(), StringComparison.Ordinal);
        Assert.Empty(ZipsOfTheCourse());
    }

    /// <summary>
    /// Every app line that reaches the door sits inside a <c>Task.Run(</c> lambda (or, for Copy a
    /// Page's copy, inside the session that only <see cref="CoursePageCopy.Copy"/> calls, itself
    /// inside one), or inside a method of the same file whose every call does (followed up to four
    /// methods deep: the start of the year's Go is reached that way). The assistant's and the menus' writes reach the door in the plantoir-mcp
    /// process, never on the app's UI thread, so the app's own calls are the ones listed.
    /// </summary>
    [Fact]
    public void EveryAppPathToTheDoorIsOffTheUiThread()
    {
        string[] reachesTheDoor =
        [
            "CourseArchiver.BackUpCourse(",
            ".PrepareForStartOfYear(",
            "UnitWordRenamer.Rename(",
            "CoursePageCopy.Copy(",
            ".PublishAndRemember(",
            ".WriteHowITeach(",
            ".BackUp(",
        ];
        string[] mustBeFound = ["CourseArchiver.BackUpCourse(", ".PrepareForStartOfYear(", "UnitWordRenamer.Rename(", "CoursePageCopy.Copy(", ".PublishAndRemember("];
        var found = new HashSet<string>(StringComparer.Ordinal);
        var onTheUiThread = new List<string>();
        string app = Path.Combine(WindowsApp, "Plantoir");
        foreach (string file in Directory.EnumerateFiles(app, "*.cs", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(WindowsApp, file).Replace('\\', '/');
            if (relative.Contains("/obj/", StringComparison.Ordinal) || relative.Contains("/bin/", StringComparison.Ordinal)) continue;
            string code = UndoWriterScanTests.WithoutComments(File.ReadAllText(file), relative);
            foreach (string call in reachesTheDoor)
            {
                int at = code.IndexOf(call, StringComparison.Ordinal);
                while (at >= 0)
                {
                    found.Add(call);
                    if (!IsOffTheUiThread(code, at, 4))
                    {
                        int line = 1;
                        for (int index = 0; index < at; index++)
                        {
                            if (code[index] == '\n') line += 1;
                        }
                        onTheUiThread.Add($"{relative}:{line}: {call}");
                    }
                    at = code.IndexOf(call, at + call.Length, StringComparison.Ordinal);
                }
            }
        }
        foreach (string call in mustBeFound)
        {
            Assert.True(found.Contains(call), $"No app line calls {call}: the list in this test is out of date.");
        }
        Assert.True(onTheUiThread.Count == 0, "These app lines reach the backup door on the UI thread:\n" + string.Join("\n", onTheUiThread));
    }

    /// <summary>
    /// #912 W14 (the item W13b set aside): while the start of the year's Go runs off the UI
    /// thread, the sheet's Cancel is in its standard disabled state and the sheet cannot be
    /// closed (Escape included), as the mac's sheet shows Cancel <c>.disabled(true)</c> in its
    /// <c>.working</c> stage (<c>StartOfYearSheet.swift</c> 800 to 805). So Go's result, or its
    /// part-way offer, is always shown. A source read: the dialog cannot be shown from a test
    /// class. The links checklist's Publish runs in the press itself with its sheet still up, as
    /// the mac's does (#1079): it starts only once the sheet shows it is saving a copy (Not Now
    /// greyed, <c>LinksChecklistWheelTests</c>), and the sheet comes back in a finally: the guard half.
    /// </summary>
    [Fact]
    public void WhileGoRunsTheSheetsCancelIsGreyedAndTheSheetStaysOpen()
    {
        string startOfYearFile = Path.Combine(WindowsApp, "Plantoir", "Views", "StartOfYearDialog.cs");
        string startOfYear = UndoWriterScanTests.WithoutComments(File.ReadAllText(startOfYearFile), "Plantoir/Views/StartOfYearDialog.cs");
        int go = startOfYear.IndexOf("Task.Run(() => GoAndSayWhereItStopped(", StringComparison.Ordinal);
        Assert.True(go >= 0, "the start of the year's Go no longer runs in Task.Run: this test is out of date");
        int greyed = startOfYear.IndexOf("CancelIsEnabled(dialog, false)", StringComparison.Ordinal);
        Assert.True(greyed >= 0 && greyed < go, "Cancel is not greyed before Go starts to run");
        int enabledAgain = startOfYear.IndexOf("CancelIsEnabled(dialog, true)", go, StringComparison.Ordinal);
        Assert.True(enabledAgain > go, "Cancel is not enabled again once Go has finished");
        int helper = startOfYear.IndexOf("static void CancelIsEnabled(ContentDialog dialog, bool enabled)", StringComparison.Ordinal);
        Assert.True(helper >= 0, "no CancelIsEnabled helper");
        int helperEnd = startOfYear.IndexOf('}', helper);
        string helperBody = startOfYear.Substring(helper, helperEnd - helper);
        Assert.Contains("\"CloseButton\"", helperBody);
        Assert.Contains("IsEnabled = enabled", helperBody);
        int closing = startOfYear.IndexOf("dialog.Closing +=", StringComparison.Ordinal);
        Assert.True(closing >= 0, "nothing keeps the sheet open (Escape) while Go runs");
        int closingEnd = startOfYear.IndexOf("};", closing, StringComparison.Ordinal);
        string closingBody = startOfYear.Substring(closing, closingEnd - closing);
        Assert.Contains("goIsRunning", closingBody);
        Assert.Contains("args.Cancel = true", closingBody);
        // The flag the Closing guard reads is set before Go starts to run, and cleared in the
        // finally, so Escape is held exactly while Go runs (the W14 review, LOW 1).
        int running = startOfYear.IndexOf("goIsRunning = true;", StringComparison.Ordinal);
        Assert.True(running >= 0 && running < go, "the flag that keeps the sheet open is not set before Go starts to run");
        int finallyAfterGo = startOfYear.IndexOf("finally", go, StringComparison.Ordinal);
        int notRunning = startOfYear.IndexOf("goIsRunning = false;", go, StringComparison.Ordinal);
        Assert.True(finallyAfterGo > go && notRunning > finallyAfterGo, "the flag that keeps the sheet open is not cleared in Go's finally");

        string linksFile = Path.Combine(WindowsApp, "Plantoir", "Views", "LinksChecklistDialog.cs");
        string links = UndoWriterScanTests.WithoutComments(File.ReadAllText(linksFile), "Plantoir/Views/LinksChecklistDialog.cs");
        int saving = links.IndexOf("ui.ShowSavingACopy(true);", StringComparison.Ordinal);
        int press = links.IndexOf("await PressPublish(", StringComparison.Ordinal);
        int finallyAfterPress = links.IndexOf("finally { ui.ShowSavingACopy(false); }", StringComparison.Ordinal);
        Assert.True(saving >= 0 && press > saving && finallyAfterPress > press,
                    "the links checklist's Publish no longer runs between showing that it saves a copy and its finally");
        int publish = links.IndexOf(".PublishAndRemember(", StringComparison.Ordinal);
        int pressPublish = links.IndexOf("private static async Task<(LinksChecklistSaid? Said, SaveThatStopped? Stopped, BackupStopped? NotBackedUp, ChangeLeftPartWay? Left)> PressPublish(", StringComparison.Ordinal);
        Assert.True(pressPublish >= 0 && publish > pressPublish, "the links checklist reaches PublishAndRemember other than through PressPublish");
        Assert.Equal(publish, links.LastIndexOf(".PublishAndRemember(", StringComparison.Ordinal));
    }

    /// <summary>
    /// #912 W14 (the review's MEDIUM): while the start of the year's Go runs, the sheet shows a
    /// spinning wheel in place of its content, as the mac's sheet shows a <c>ProgressView()</c>
    /// in its <c>.working</c> stage (<c>StartOfYearSheet.swift</c> 503 to 505), using the real
    /// indeterminate <c>ProgressRing</c> the Rename folder sheet already shows. The mac's wheel
    /// has no visible label; this one is spoken as startOfYear.wording.wheel (#912 D) and draws no text. A source
    /// read: the dialog cannot be shown from a test class.
    /// </summary>
    [Fact]
    public void WhileGoRunsTheSheetShowsAWheelInPlaceOfItsContent()
    {
        string startOfYearFile = Path.Combine(WindowsApp, "Plantoir", "Views", "StartOfYearDialog.cs");
        string startOfYear = UndoWriterScanTests.WithoutComments(File.ReadAllText(startOfYearFile), "Plantoir/Views/StartOfYearDialog.cs");
        int go = startOfYear.IndexOf("Task.Run(() => GoAndSayWhereItStopped(", StringComparison.Ordinal);
        Assert.True(go >= 0, "the start of the year's Go no longer runs in Task.Run: this test is out of date");
        int press = startOfYear.IndexOf("dialog.PrimaryButtonClick +=", StringComparison.Ordinal);
        int shown = startOfYear.IndexOf("ShowThatGoIsWorking(dialog);", press, StringComparison.Ordinal);
        Assert.True(press >= 0 && shown > press && shown < go, "the sheet does not show that Go is working before Go starts to run");
        int helper = startOfYear.IndexOf("static void ShowThatGoIsWorking(ContentDialog dialog)", StringComparison.Ordinal);
        Assert.True(helper >= 0, "no ShowThatGoIsWorking helper");
        int helperEnd = startOfYear.IndexOf("\n    }", helper, StringComparison.Ordinal);
        string helperBody = startOfYear.Substring(helper, helperEnd - helper);
        Assert.Contains("new ProgressRing", helperBody);
        Assert.Contains("IsActive = true", helperBody);
        Assert.Contains("dialog.Content =", helperBody);
        // #912 D (Russell's round 9, the mac's pm-2): the wheel is spoken as
        // startOfYear.wording.wheel, and nothing draws the words.
        Assert.Contains("AutomationProperties.SetName(wheel, StartOfYearWording.Wheel);", helperBody);
        Assert.DoesNotContain("TextBlock", helperBody);
        Assert.DoesNotContain("Text =", helperBody);
    }

    /// <summary>
    /// The mac's post-flight as one test: a small copy from each action (the start of the year,
    /// the assistant, the Section menu, Copy a Page, the unit word) is listed, restores the whole
    /// course with every picture back, and the menu's restores Section 1 as its whole twin would.
    /// Green after #912 W13a (a guard).
    /// </summary>
    [Fact]
    public async Task ACopyMadeByEveryActionIsReadByEveryDoor()
    {
        var copies = new List<(string Action, string Zip)>();

        AssistWorkspace app = LocalWindow();
        StartOfYearProposal proposal = app.PlanStartOfYear(Code, 1);
        string startOfYear = NewCopyFrom(() =>
        {
            StartOfYearOutcome outcome = app.PrepareForStartOfYear(Code, 1, proposal.Code, StartOfYearAskedFrom.TheApp, new BackupOccasion.BeforeAnAction());
            Assert.True(outcome.Changed, outcome.Message);
        });
        copies.Add(("the start of the year", startOfYear));

        var assistant = new PlantoirTools(LocalWindow());
        string assistants = await NewCopyFromAsync(async () =>
            await assistant.PublishPages(Code, 1, NoProgress, default, new[] { "Unit 1, Day 2" }, preview: false));
        copies.Add(("the assistant", assistants));

        var menu = new PlantoirTools(Menu());
        string menus = await NewCopyFromAsync(async () =>
            await menu.PublishPages(Code, 1, NoProgress, default, new[] { "section1/All Classes/Unit 1, Day 3" }, preview: false));
        copies.Add(("the Section menu", menus));
        // Section 1 is put back from the menu's copy now, while the class pages are named as in
        // it: after the unit word changes, a one-section restore is refused by design.
        BackupItem menuItem = BackupItem.From(menus, Code)!;
        MenuSectionRestore.Result section = MenuSectionRestore.Run(1, menuItem, _fixture.Course(), OneSectionRestore.ReadFacts(menus),
            _fixture.CoursesDir, () => null);
        Assert.True(section.Finished, section.Message);

        (CoursePageCopy.Request request, CoursePageCopy.Session session) = ACopyOfAPage();
        string copyAPage = NewCopyFrom(() =>
            Assert.Null(CoursePageCopy.Copy(CoursePageCopy.MakePlan(request), request, session).Refusal));
        copies.Add(("Copy a Page", copyAPage));

        Course course = _fixture.Course();
        string unitWord = NewCopyFrom(() =>
            UnitWordRenamer.Rename(UnitWordRenamer.Plan("Unit", "Module", UnitWordRenamer.Facts(course)), course, _fixture.CoursesDir));
        copies.Add(("the unit word", unitWord));

        List<BackupItem> listed = Workspace.FindBackups(_fixture.Folder);
        foreach ((string action, string zip) in copies)
        {
            Assert.True(SharedMediaNames.IsSmallBackupName(Path.GetFileName(zip)), $"{action}: {Path.GetFileName(zip)} is not small");
            bool isListed = false;
            foreach (BackupItem item in listed)
            {
                if (string.Equals(Path.GetFileName(item.FilePath), Path.GetFileName(zip), StringComparison.Ordinal)) isListed = true;
            }
            Assert.True(isListed, $"{action}: {Path.GetFileName(zip)} is not listed");
        }

        foreach ((string action, string zip) in copies)
        {
            File.Delete(Path.Combine(_fixture.CourseDir, "Media", "diagram.png"));
            RestoreSwap.Restored restored = CourseRestorer.RestoreWholeCourseFrom(zip, Code, _fixture.CoursesDir, RestoreSwap.Hooks.Real);
            Assert.Empty(restored.PicturesNotPutBack);
            Assert.True(_firstPicture.AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(_fixture.CourseDir, "Media", "diagram.png"))), action);
            Assert.True(_secondPicture.AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(_fixture.CourseDir, "Media", "photo.jpg"))), action);
        }
    }

    // MARK: - Functions: helpers

    /// <summary>Every copy through the door is refused by the store, as the system ending a copy part way does.</summary>
    private static void RefuseEveryCopy()
    {
        var hooks = new SharedMediaStore.Hooks
        {
            Reached = (SharedMediaStore.WritePoint point) =>
            {
                if (point == SharedMediaStore.WritePoint.PendingWritten) throw new IOException(SystemWords);
            },
        };
        CourseArchiver.StoreForTesting.Value = (string coursesDirectory) => new SharedMediaStore(coursesDirectory, hooks: hooks);
    }

    private AssistWorkspace LocalWindow() =>
        new(_fixture.Folder, new FakeLauncher(), undo: new UndoHistory()) { Surface = AssistSurface.LocalWindow };

    private AssistWorkspace Menu() =>
        new(_fixture.Folder, new FakeLauncher(), undo: new UndoHistory()) { Surface = AssistSurface.Menu };

    /// <summary>A page of another course to copy into this one, and the dialog's session with the real door.</summary>
    private (CoursePageCopy.Request Request, CoursePageCopy.Session Session) ACopyOfAPage()
    {
        Course source = CopyAPageTests.Build(_fixture.Folder, JsonNode.Parse(
            """{"folder":"ICS3U-2025","sharedFolders":["Notes"],"pages":[{"path":"Notes/Recursion.md","text":"Body\n"}],"media":[]}""")!);
        Course destination = _fixture.Course();
        var request = new CoursePageCopy.Request(source, destination, "Notes/Recursion.md", "Notes", false);
        var session = new CoursePageCopy.Session((Course into) =>
            CourseArchiver.BackUpCourse(into, Workspace.CoursesDirectory(_fixture.Folder), new BackupOccasion.BeforeAnAction()));
        return (request, session);
    }

    /// <summary>The one text of an action its backup stopped (#1043; rulings 103, 104 and 154): the title, then what to do, and nothing of the store's or the system's.</summary>
    private static void AssertSaysTheBackupStoppedIt(string said)
    {
        JsonNode words = ContractLoader.LoadJson("course-management.json")["backups"]!["stoppedByTheBackup"]!["wording"]!;
        string title = words["title"]!.GetValue<string>().Replace("{CODE}", Code, StringComparison.Ordinal)
            .Replace("{NOT_DONE}", words["notDone"]!["nothingChanged"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains(title + "\n\n" + words["anyOther"]!.GetValue<string>(), said, StringComparison.Ordinal);
        Assert.DoesNotContain(SystemWords, said, StringComparison.Ordinal);
        Assert.DoesNotContain("_backup_", said, StringComparison.Ordinal);
        Assert.DoesNotContain(SharedMediaNames.StoreFolder, said, StringComparison.Ordinal);
        Assert.DoesNotContain(".zip", said, StringComparison.Ordinal);
    }

    private string ReadClass(string title) =>
        File.ReadAllText(Path.Combine(_fixture.CourseDir, "section1", "All Classes", title + ".md"));

    private List<string> ZipsOfTheCourse()
    {
        var zips = new List<string>();
        if (!Directory.Exists(BackupsOfTheCourse)) return zips;
        foreach (string zip in Directory.EnumerateFiles(BackupsOfTheCourse, "*.zip"))
        {
            zips.Add(Path.GetFileName(zip));
        }
        zips.Sort(StringComparer.Ordinal);
        return zips;
    }

    private List<string> TrailLinesContaining(string words)
    {
        var lines = new List<string>();
        foreach (string line in _fixture.Trail().Split('\n'))
        {
            if (line.Contains(words, StringComparison.Ordinal)) lines.Add(line.TrimEnd('\r'));
        }
        return lines;
    }

    /// <summary>The one zip <paramref name="action"/> added to the course's backups, as a full path.</summary>
    private string NewCopyFrom(Action action)
    {
        var before = new HashSet<string>(ZipsOfTheCourse(), StringComparer.Ordinal);
        action();
        return TheOneNewZip(before);
    }

    private async Task<string> NewCopyFromAsync(Func<Task> action)
    {
        var before = new HashSet<string>(ZipsOfTheCourse(), StringComparer.Ordinal);
        await action();
        return TheOneNewZip(before);
    }

    private string TheOneNewZip(HashSet<string> before)
    {
        var added = new List<string>();
        foreach (string zip in ZipsOfTheCourse())
        {
            if (!before.Contains(zip)) added.Add(zip);
        }
        string only = Assert.Single(added);
        return Path.Combine(BackupsOfTheCourse, only);
    }

    /// <summary>
    /// True when <paramref name="at"/> sits inside an off-thread call, or inside a method of this
    /// file that is called at least once and only from places that are themselves off the UI
    /// thread, followed <paramref name="depth"/> methods up.
    /// </summary>
    private static bool IsOffTheUiThread(string code, int at, int depth)
    {
        if (IsInsideAnOffThreadCall(code, at)) return true;
        if (depth == 0) return false;
        Match? enclosing = null;
        foreach (Match declaration in Regex.Matches(code,
                     @"(?m)^[ \t]*(?:private|public|internal|protected)\b[^;{}=]*?\b(\w+)\("))
        {
            if (declaration.Index < at) enclosing = declaration;
        }
        if (enclosing is null) return false;
        string name = enclosing.Groups[1].Value;
        int declaredAt = enclosing.Groups[1].Index;
        bool calledAnywhere = false;
        foreach (Match call in Regex.Matches(code, @"(?<![\w.])" + name + @"\("))
        {
            if (call.Index == declaredAt) continue;
            calledAnywhere = true;
            if (!IsOffTheUiThread(code, call.Index, depth - 1)) return false;
        }
        return calledAnywhere;
    }

    /// <summary>True when <paramref name="at"/> sits inside the parentheses of a <c>Task.Run(</c> or of Copy a Page's session.</summary>
    private static bool IsInsideAnOffThreadCall(string code, int at)
    {
        foreach (string opener in new[] { "Task.Run(", "new CoursePageCopy.Session(" })
        {
            int start = code.LastIndexOf(opener, at, StringComparison.Ordinal);
            while (start >= 0)
            {
                if (ClosingParenthesis(code, start + opener.Length - 1) > at) return true;
                start = start == 0 ? -1 : code.LastIndexOf(opener, start - 1, StringComparison.Ordinal);
            }
        }
        return false;
    }

    /// <summary>The index of the parenthesis that closes the one at <paramref name="open"/>, skipping strings; the end of the code if none.</summary>
    private static int ClosingParenthesis(string code, int open)
    {
        int depth = 0;
        int index = open;
        while (index < code.Length)
        {
            char c = code[index];
            if (c == '"')
            {
                index += 1;
                while (index < code.Length && code[index] != '"')
                {
                    if (code[index] == '\\') index += 1;
                    index += 1;
                }
            }
            else if (c == '\'')
            {
                index += 1;
                while (index < code.Length && code[index] != '\'')
                {
                    if (code[index] == '\\') index += 1;
                    index += 1;
                }
            }
            else if (c == '(')
            {
                depth += 1;
            }
            else if (c == ')')
            {
                depth -= 1;
                if (depth == 0) return index;
            }
            index += 1;
        }
        return code.Length;
    }
}
