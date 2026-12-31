using Plantoir.Core.Assist;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using Xunit.Abstractions;

namespace Plantoir.UiTests;

/// <summary>
/// #475 through the real window (the rest of #489): a section that publishes
/// to a folder on this PC, with classes published and dated after the next
/// class. Deploy asks first, every class ticked to GO OUT (#726, the mac's
/// #694); Cancel deploys nothing and leaves the preview serving; Deploy Ticked
/// with one class unticked hides that class, keeps the ticked one and deploys;
/// Return with every class ticked keeps them all, and the next Deploy asks
/// nothing; Section ▸ Publish Pages… on a class dated later asks nothing, and
/// Deploy still does.
/// </summary>
/// <remarks>
/// <para>Runs the real build and the real <c>deploy.ps1 --to-folder</c>, as
/// <see cref="PublishToFolderUiTests"/> does. The classes are dated from this
/// PC's real clock — the window reads it — so a run that crosses midnight
/// between laying them out and pressing Deploy could see one class fewer
/// flagged; the dates are a day apart for that reason.</para>
///
/// <para>The deploy is waited on by hand rather than with
/// <see cref="EndToEnd.DeployAndWait"/>: that helper answers every dialog with
/// its Close button, which on this question is Cancel.</para>
/// </remarks>
[Collection("drives the real app")]
public class LaterClassesAtDeployUiTests
{
    private const string Code = "UILATE";
    private const string Title = AssistWording.LaterClassesTitle;
    private static readonly TimeSpan LongEnough = TimeSpan.FromMinutes(15);

    private readonly ITestOutputHelper _output;
    public LaterClassesAtDeployUiTests(ITestOutputHelper output) => _output = output;

    private static string Day(int fromToday) =>
        DateTime.Now.Date.AddDays(fromToday).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private sealed record Fixture(string Published, string Front, string Today, string LaterA, string LaterB);

    /// <summary>Today's class, tomorrow's (the next class), and two published after it, or three.</summary>
    private static (DrivenApp App, Fixture Fixture) Launch(bool aThirdLater = false, params string[] arguments)
    {
        var fixture = new Fixture("", EndToEnd.Marker("Front"), EndToEnd.Marker("Today"),
                                  EndToEnd.Marker("LaterA"), EndToEnd.Marker("LaterB"));
        string? published = null;
        var app = new DrivenApp(courses =>
        {
            published = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(courses)!)!, "published");
            Directory.CreateDirectory(published);
            string dir = EndToEnd.WriteCourse(courses, Code, "Classes Dated Later", new[] { "Concepts" },
                EndToEnd.PublishesTo(published), frontPage: $"---\ntitle: {Code}\n---\n# Welcome\n\n{fixture.Front}\n");
            string classes = Path.Combine(dir, "section1", "All Classes");
            void Class(string title, int day, string marker) => EndToEnd.WritePage(Path.Combine(classes, title + ".md"),
                $"title: {title}\npublish: true\ncreated: {Day(day)}T07:00:00.000-0400", $"Lesson: {marker}");
            Class("Unit 1, Day 1", 0, fixture.Today);
            Class("Unit 1, Day 2", 1, EndToEnd.Marker("Next"));
            Class("Unit 1, Day 3", 3, fixture.LaterA);
            Class("Unit 1, Day 4", 4, fixture.LaterB);
            if (aThirdLater) Class("Unit 1, Day 6", 6, EndToEnd.Marker("LaterC"));
            // Hidden, for Publish Pages… (#726): not flagged until published.
            EndToEnd.WritePage(Path.Combine(classes, "Unit 1, Day 5.md"),
                $"title: Unit 1, Day 5\npublish: false\ncreated: {Day(5)}T07:00:00.000-0400", "Lesson: hidden for now");
        }, extraArguments: arguments);
        return (app, fixture with { Published = published! });
    }

    private static string Page(DrivenApp app, string title) =>
        Path.Combine(app.WorkspacePath, "courses", Code, "section1", "All Classes", title + ".md");

    private static string SiteIndex(Fixture fixture) => Path.Combine(fixture.Published, "section1", "index.html");

    /// <summary>Press Deploy and wait for the question's rows.</summary>
    private static List<AutomationElement> DeployAndMeetTheQuestion(DrivenApp app)
    {
        // A change just made from a menu can still have it grey, or its answer still be closing.
        DrivenApp.Until(() => app.OpenDialog() is null && app.Find("deployButton", "the Deploy button").IsEnabled, "Deploy was never live");
        app.Find("deployButton", "the Deploy button").AsButton().Invoke();
        var first = Retry.WhileNull(() => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("laterClass0")),
                                    TimeSpan.FromSeconds(60), TimeSpan.FromMilliseconds(250)).Result
                    ?? throw new Xunit.Sdk.XunitException("Deploy never asked about the classes dated later." + app.AnsweredSoFar);
        Assert.NotNull(first);
        var dialog = MenuBar.Dialog(app, "the question about classes dated later");
        Assert.Equal(Title, dialog.Name);
        // One button beside Cancel (#726): Deploy Ticked, and no Keep All.
        var secondary = dialog.FindFirstDescendant(cf => cf.ByAutomationId("SecondaryButton"));
        Assert.True(secondary is null || secondary.IsOffscreen || string.IsNullOrEmpty(secondary.Name),
                    $"the question has a second button: {secondary?.Name}");
        Assert.Equal(AssistWording.DeployTickedButton, dialog.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))?.Name);
        return dialog.FindAllDescendants(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.CheckBox)).ToList();
    }

    private static void Press(DrivenApp app, string buttonId)
    {
        var dialog = MenuBar.Dialog(app, "the question about classes dated later");
        dialog.FindFirstDescendant(cf => cf.ByAutomationId(buttonId))!.AsButton().Invoke();
    }

    /// <summary>
    /// Presses Cancel and waits until the deploy has taken it: its line on the
    /// trail, and Deploy offered again. A deploy that went on would start a
    /// build, then deploy.ps1; the trail names each.
    /// </summary>
    private static void CancelAndSeeNothingDeployed(DrivenApp app, Fixture fixture, int flagged)
    {
        int BuildsStarted() => MenuBar.Trail(app).Split($"started preview.ps1 {Code} 1 --build-only").Length - 1;
        int buildsBefore = BuildsStarted();
        Press(app, "CloseButton");
        DrivenApp.Until(() => MenuBar.Trail(app).Contains($"{Code}/1 · asked about classes dated after the next class at Deploy — {flagged} flagged, cancelled"),
                        "the trail never said that Deploy was cancelled");
        // Gone from the screen, not only answered: until then its rows are still there to be
        // found, and a second Deploy would be looked at through the first one's question.
        DrivenApp.Until(() => app.OpenDialog() is null, "the question stayed up after Cancel");
        DrivenApp.Until(() => app.Find("deployButton", "the Deploy button").IsEnabled, "Deploy was not offered again after Cancel");
        Assert.Equal(buildsBefore, BuildsStarted());
        Assert.DoesNotContain($"started deploy.ps1 {Code} 1", MenuBar.Trail(app));
        Assert.False(File.Exists(SiteIndex(fixture)), "Cancel deployed the section");
    }

    /// <summary>Wait for a deploy to finish well, answering any other dialog (the links checklist) with Close.</summary>
    private static void WaitForTheDeploy(DrivenApp app, Fixture fixture)
    {
        Assert.True(app.WaitAnsweringDialogs(() => File.Exists(SiteIndex(fixture))
                                                   && app.FindOrNull("taskPhaseLabel", TimeSpan.FromMilliseconds(300))?.Name == "Done",
                                             LongEnough),
                    "the deploy never finished well" + app.AnsweredSoFar);
    }

    [UiFact]
    public void CancelDeploysNothingAndKeepsThePreview_ThenDeployTickedHidesTheUnticked()
    {
        var (app, fixture) = Launch();
        using var running = app;
        app.SelectSection(Code, 1);

        // A serving preview, so Cancel can be seen to leave it alone.
        app.WillServe(Code, 1);
        app.Find("previewButton", "the Preview button").AsButton().Invoke();
        Assert.True(app.WaitAnsweringDialogs(() => EndToEnd.ServedFrontPage(fixture.Front) is not null, LongEnough),
                    "the preview never served its front page" + app.AnsweredSoFar);

        // ---- Cancel: nothing deployed, the preview still serving.
        var rows = DeployAndMeetTheQuestion(app);
        Assert.Equal(2, rows.Count);
        Assert.All(rows, row => Assert.True(row.AsCheckBox().IsChecked, $"{row.Name} was not ticked to go out"));
        Assert.Contains("Unit 1, Day 3", rows[0].Name);
        Assert.Contains("Unit 1, Day 4", rows[1].Name);
        CancelAndSeeNothingDeployed(app, fixture, flagged: 2);
        // Asked until it answers: on a busy computer one request may go unanswered, and that is not "stopped".
        // A preview that Cancel did stop never answers again.
        DrivenApp.Until(() => EndToEnd.ServedFrontPage(fixture.Front) is not null, "Cancel took the preview away");
        Assert.Contains($"{Code}/1 · asked about classes dated after the next class at Deploy — 2 flagged, cancelled",
                        MenuBar.Trail(app));
        Assert.Contains("publish: true", File.ReadAllText(Page(app, "Unit 1, Day 3")));

        // ---- Deploy Ticked, with Day 3 unticked: Day 3 hidden, Day 4 kept, deployed.
        rows = DeployAndMeetTheQuestion(app);
        rows[0].AsCheckBox().IsChecked = false;
        Press(app, "PrimaryButton");
        var pressed = DateTime.Now;
        WaitForTheDeploy(app, fixture);
        _output.WriteLine($"hid one class and deployed in {(DateTime.Now - pressed).TotalSeconds:0} s");

        Assert.Contains("publish: false", File.ReadAllText(Page(app, "Unit 1, Day 3")));
        Assert.Contains("publish: true", File.ReadAllText(Page(app, "Unit 1, Day 4")));
        string site = Path.Combine(fixture.Published, "section1");
        Assert.Empty(EndToEnd.FilesContaining(site, fixture.LaterA));
        Assert.NotEmpty(EndToEnd.FilesContaining(site, fixture.LaterB));
        Assert.NotEmpty(EndToEnd.FilesContaining(site, fixture.Today));
        string backups = Path.Combine(app.WorkspacePath, "courses", "_backups", Code);
        Assert.Single(Directory.GetFiles(backups, $"{Code}_backup_*_menu-section1_shared-media.zip"));
        Assert.Contains($"{Code}/1 · asked about classes dated after the next class at Deploy — 2 flagged, 1 hidden, 1 kept published",
                        MenuBar.Trail(app));
        string kept = File.ReadAllText(Path.Combine(app.WorkspacePath, "courses", Code, ".publish_state", "section1.later-classes-kept.json"));
        Assert.Contains("section1/All Classes/Unit 1, Day 4", kept);
        Assert.DoesNotContain("Unit 1, Day 3", kept);
        // The hide's own line names Hide Pages…, counting the class as unticked.
        Assert.Contains("1 class dated later, unticked at Deploy", MenuBar.Trail(app));
    }

    /// <summary>
    /// #634 (the mac's #608): the question is a table — Page with its box, and
    /// Date — and Space ticks the selected row exactly once, which the row
    /// tells Narrator. Cancelled, so nothing is deployed.
    /// </summary>
    [UiFact]
    public void TheQuestionIsATable_AndSpaceTicksTheSelectedRow()
    {
        var (app, fixture) = Launch();
        using var running = app;
        app.SelectSection(Code, 1);

        var rows = DeployAndMeetTheQuestion(app);
        Assert.Equal("Unit 1, Day 3", rows[0].Name);
        var row = app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("laterClassRow0"))
                  ?? throw new Xunit.Sdk.XunitException("the question's first row has no laterClassRow0");
        Assert.StartsWith("Unit 1, Day 3, ", row.Name);
        Assert.Equal("ticked", row.Properties.ItemStatus.ValueOrDefault);
        row.Patterns.SelectionItem.Pattern.Select();
        DrivenApp.FocusOn(row, "the question's first row");
        CopyAPageEscapeUiTests.Front(app);
        Keyboard.Type(FlaUI.Core.WindowsAPI.VirtualKeyShort.SPACE);
        DrivenApp.Until(() => rows[0].AsCheckBox().IsChecked == false, "Space on the selected row did not untick it");
        DrivenApp.StaysSo(() => rows[0].AsCheckBox().IsChecked == false, "Space on the selected row flipped it twice");
        Assert.True(rows[1].AsCheckBox().IsChecked, "Space unticked a row that was not selected");
        Assert.Equal("not ticked", row.Properties.ItemStatus.ValueOrDefault);
        CancelAndSeeNothingDeployed(app, fixture, flagged: 2);
    }

    /// <summary>Return, with every class left ticked: all of them go out and are kept, and the next Deploy asks nothing.</summary>
    [UiFact]
    public void ReturnWithEverythingTicked_KeepsThemAll_AndTheNextDeployAsksNothing()
    {
        var (app, fixture) = Launch();
        using var running = app;
        app.SelectSection(Code, 1);

        DeployAndMeetTheQuestion(app);
        var row = app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("laterClassRow0"))
                  ?? throw new Xunit.Sdk.XunitException("the question's first row has no laterClassRow0");
        row.Patterns.SelectionItem.Pattern.Select();
        DrivenApp.FocusOn(row, "the question's first row");
        CopyAPageEscapeUiTests.Front(app);
        Keyboard.Type(FlaUI.Core.WindowsAPI.VirtualKeyShort.RETURN);
        WaitForTheDeploy(app, fixture);
        string site = Path.Combine(fixture.Published, "section1");
        Assert.NotEmpty(EndToEnd.FilesContaining(site, fixture.LaterA));
        Assert.NotEmpty(EndToEnd.FilesContaining(site, fixture.LaterB));
        Assert.Contains("publish: true", File.ReadAllText(Page(app, "Unit 1, Day 3")));

        // As a deploy ends Plantoir reads every file it put in the folder, to judge whether Edit > Undo
        // can take it back, and a file being read cannot be deleted (#1201). Undo Deploy lit says it has.
        EndToEnd.EditItemOnceLit(app, "editUndo", "Undo Deploy");
        MenuBar.Close(app);

        // The second Deploy asks nothing: every listed class is kept at its date.
        Directory.Delete(site, recursive: true);
        int answeredBefore = app.Answered.Count;
        app.Find("deployButton", "the Deploy button").AsButton().Invoke();
        WaitForTheDeploy(app, fixture);
        Assert.DoesNotContain(app.Answered.Skip(answeredBefore), said => said.StartsWith(Title, StringComparison.Ordinal));
        Assert.Single(MenuBar.Trail(app).Split('\n'), line => line.Contains("asked about classes dated after the next class"));
        Assert.Contains($"{Code}/1 · asked about classes dated after the next class at Deploy — 2 flagged, 0 hidden, 2 kept published",
                        MenuBar.Trail(app));
    }

    /// <summary>
    /// Section ▸ Publish Pages… on a class dated later goes straight from the
    /// choice to its plan and publishes it, asking nothing and writing no kept
    /// record (#726, <c>classesDatedLater.neverAskedFrom</c>); the next Deploy
    /// still asks about it (the mac's testAClassPublishedFromTheMenuIsStillAskedAboutAtDeploy).
    /// </summary>
    [UiFact]
    public void PublishPagesNeverAsks_AndDeployStillDoes()
    {
        var (app, fixture) = Launch();
        using var running = app;
        app.SelectSection(Code, 1);

        EndToEnd.PressMenuBarItem(app, "Section", "sectionPublishPages");
        var box = Retry.WhileNull(() => app.Desktop.FindFirstDescendant(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.CheckBox)
                                                                              .And(cf.ByName("Unit 1, Day 5"))),
                                  TimeSpan.FromSeconds(60), TimeSpan.FromMilliseconds(250)).Result
                  ?? throw new Xunit.Sdk.XunitException("Publish Pages… did not list Unit 1, Day 5." + app.AnsweredSoFar);
        box.AsCheckBox().Toggle();
        PressWhenAvailable(app, "Publish Pages… (Continue)");
        // Straight to the plan: no question in between.
        var plan = Retry.WhileNull(() => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("sectionVerbPlan")),
                                   TimeSpan.FromSeconds(60), TimeSpan.FromMilliseconds(250)).Result
                   ?? throw new Xunit.Sdk.XunitException("Publish Pages… never showed its plan." + app.AnsweredSoFar);
        Assert.Null(app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("laterClass0")));
        _output.WriteLine("plan: " + plan.Name);
        PressWhenAvailable(app, "Publish Pages… (Publish)");
        Assert.NotNull(Retry.WhileNull(() => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("sectionVerbResult")),
                                       TimeSpan.FromSeconds(60), TimeSpan.FromMilliseconds(250)).Result);
        MenuBar.CloseDialog(app);

        Assert.Contains("publish: true", File.ReadAllText(Page(app, "Unit 1, Day 5")));
        Assert.False(File.Exists(Path.Combine(app.WorkspacePath, "courses", Code, ".publish_state", "section1.later-classes-kept.json")),
                     "Publish Pages… recorded a class dated later as kept");
        Assert.DoesNotContain("asked about classes dated after the next class", MenuBar.Trail(app));

        // Deploy asks about all three now, Day 5 among them; Cancel sends nothing.
        var rows = DeployAndMeetTheQuestion(app);
        Assert.Equal(3, rows.Count);
        Assert.Contains("Unit 1, Day 5", rows[2].Name);
        CancelAndSeeNothingDeployed(app, fixture, flagged: 3);
    }

    // ---- The unticked classes could not be hidden (#1068, rulings 225.10 and 226.1) ----

    /// <summary>Every wait here ends on what is on screen or on the disk, and only a fault reaches this.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(120);

    private static AutomationElement WaitFor(DrivenApp app, string automationId) =>
        Retry.WhileNull(() => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId(automationId)), Patience, TimeSpan.FromMilliseconds(250), ignoreException: true).Result
        ?? throw new Xunit.Sdk.XunitException($"{automationId} never appeared; the dialog on screen: {app.OpenDialog()?.Name ?? "none"}");

    private static void Until(Func<bool> holds, string otherwise) =>
        Assert.True(Retry.WhileFalse(holds, Patience, TimeSpan.FromMilliseconds(250), ignoreException: true).Result, otherwise);

    private static int LinesAsked(DrivenApp app) =>
        MenuBar.Trail(app).Split('\n').Count(line => line.Contains("asked about classes dated after the next class", StringComparison.Ordinal));

    /// <summary>Deploy, the first two classes unticked, and Deploy Ticked.</summary>
    private static void DeployWithTwoUnticked(DrivenApp app)
    {
        var rows = DeployAndMeetTheQuestion(app);
        rows[0].AsCheckBox().IsChecked = false;
        rows[1].AsCheckBox().IsChecked = false;
        Press(app, "PrimaryButton");
    }

    /// <summary>
    /// A page of the two is in use, so neither is hidden and the deploy waits
    /// on Try Again and Cancel. Cancel ends both: nothing hidden, kept or
    /// deployed. Asked again, Try Again with the page let go hides the same
    /// two, keeps the ticked one and deploys, with no second question. MUST
    /// FAIL with the stop said and the deploy dropped.
    /// </summary>
    [UiFact]
    public void AHideThatStoppedOffersTryAgain_AndCancelEndsBoth()
    {
        var (app, fixture) = Launch(aThirdLater: true);
        using var running = app;
        app.SelectSection(Code, 1);
        string kept = Path.Combine(app.WorkspacePath, "courses", Code, ".publish_state", "section1.later-classes-kept.json");

        using (new FileStream(Page(app, "Unit 1, Day 4"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            DeployWithTwoUnticked(app);
            WaitFor(app, "laterClassesHideStoppedMessage");
            var stopped = MenuBar.Dialog(app, "the hide that stopped");
            Assert.Equal("The classes you unticked were not hidden.", stopped.Name);
            Assert.Contains("Unit 1, Day 4", WaitFor(app, "laterClassesHideStoppedRow0").Name);
            Assert.Equal("Try Again", stopped.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))?.Name);
            Assert.Equal("Cancel", stopped.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton"))?.Name);
            Press(app, "CloseButton");
            Until(() => LinesAsked(app) == 1 && app.OpenDialog() is null, "Cancel left a dialog up, or no line");
        }
        Assert.Contains($"{Code}/1 · asked about classes dated after the next class at Deploy — 3 flagged, cancelled", MenuBar.Trail(app));
        Until(() => app.Find("deployButton", "the Deploy button").IsEnabled, "Deploy never came back after Cancel");
        Assert.False(File.Exists(SiteIndex(fixture)), "Cancel deployed the section");
        Assert.False(File.Exists(kept), "Cancel kept a class at its date");
        foreach (int day in new[] { 3, 4, 6 }) Assert.Contains("publish: true", File.ReadAllText(Page(app, $"Unit 1, Day {day}")));

        using (new FileStream(Page(app, "Unit 1, Day 4"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            DeployWithTwoUnticked(app);
            WaitFor(app, "laterClassesHideStoppedMessage");
            Assert.False(File.Exists(kept), "the ticked class was kept before the hide worked");
            Assert.Equal(1, LinesAsked(app));
        }
        Press(app, "PrimaryButton");
        // The next look answers dialogs with Close, which on this one is Cancel.
        Until(() => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("laterClassesHideStoppedMessage")) is null, "Try Again left its dialog up");
        WaitForTheDeploy(app, fixture);

        Assert.Contains("publish: false", File.ReadAllText(Page(app, "Unit 1, Day 3")));
        Assert.Contains("publish: false", File.ReadAllText(Page(app, "Unit 1, Day 4")));
        Assert.Empty(EndToEnd.FilesContaining(Path.Combine(fixture.Published, "section1"), fixture.LaterB));
        Assert.Contains("section1/All Classes/Unit 1, Day 6", File.ReadAllText(kept));
        Assert.Equal(2, LinesAsked(app));
        Assert.Contains($"{Code}/1 · asked about classes dated after the next class at Deploy — 3 flagged, 2 hidden, 1 kept published", MenuBar.Trail(app));
    }

    /// <summary>
    /// Only some of them hidden: the table says unticked, and Not Now deploys
    /// nothing. The server stops part way by the Debug build's
    /// <c>--menu-change-stops-part-way-for-tests</c>.
    /// </summary>
    [UiFact]
    public void OnlySomeHiddenSaysTheClassesUnticked()
    {
        string letGo = Path.Combine(Path.GetTempPath(), $"plantoir-let-go-{Guid.NewGuid():N}.txt");
        try
        {
            var (app, fixture) = Launch(true, "--menu-change-stops-part-way-for-tests", letGo);
            using var running = app;
            app.SelectSection(Code, 1);
            DeployWithTwoUnticked(app);
            WaitFor(app, "sectionVerbLeftPartWayPageTable");
            Assert.Equal("Only some of the classes you unticked were hidden.", MenuBar.Dialog(app, "the hide left part way").Name);
            Press(app, "CloseButton");
            Until(() => app.OpenDialog() is null && LinesAsked(app) == 1, "Not Now left a dialog up, or no line");
            Assert.False(File.Exists(SiteIndex(fixture)), "a hide left part way was deployed");
        }
        finally { File.Delete(letGo); }
    }

    /// <summary>
    /// Finish on that table makes the hide whole and the deploy goes on, with
    /// one line in the activity record. MUST FAIL with the table's every button
    /// ending the deploy.
    /// </summary>
    [UiFact]
    public void FinishOnTheTableGoesOnWithTheDeploy()
    {
        string letGo = Path.Combine(Path.GetTempPath(), $"plantoir-let-go-{Guid.NewGuid():N}.txt");
        try
        {
            var (app, fixture) = Launch(true, "--menu-change-stops-part-way-for-tests", letGo);
            using var running = app;
            app.SelectSection(Code, 1);
            DeployWithTwoUnticked(app);
            WaitFor(app, "sectionVerbLeftPartWayPageTable");
            Assert.False(File.Exists(SiteIndex(fixture)), "deployed before the table was answered");
            Assert.Equal(0, LinesAsked(app));
            PressWhenAvailable(app, "the hide left part way (Finish)");
            Until(() => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("sectionVerbLeftPartWayPageTable")) is null, "Finish left the table up");
            WaitForTheDeploy(app, fixture);
            foreach (int day in new[] { 3, 4 }) Assert.Contains("publish: false", File.ReadAllText(Page(app, $"Unit 1, Day {day}")));
            Assert.Empty(EndToEnd.FilesContaining(Path.Combine(fixture.Published, "section1"), fixture.LaterB));
            Assert.Equal(1, LinesAsked(app));
            Assert.Contains($"{Code}/1 · asked about classes dated after the next class at Deploy — 3 flagged, 2 hidden, 1 kept published", MenuBar.Trail(app));
        }
        finally { File.Delete(letGo); }
    }

    // ---- The front page could not follow (rulings 227.2 and 228.2) ------------------------

    private static string FrontPage(DrivenApp app) => Path.Combine(app.WorkspacePath, "courses", Code, "section1", "index.md");

    /// <summary>The front page shows Day 4, the last of the two unticked, and is read-only; the deploy is asked for, up to its message.</summary>
    private static void DeployUpToTheFrontPagesMessage(DrivenApp app)
    {
        DeployWithTwoUnticked(app);
        WaitFor(app, "frontPageStillShowsMessage");
        AutomationElement said = MenuBar.Dialog(app, "the front page's message");
        Assert.Equal("The section’s front page still shows “Unit 1, Day 4”.", said.Name);
        Assert.Equal("Try Again", said.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))?.Name);
        Assert.Equal("Cancel", said.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton"))?.Name);
        foreach (int day in new[] { 3, 4 }) Assert.Contains("publish: false", File.ReadAllText(Page(app, $"Unit 1, Day {day}")));
    }

    private static void MakeTheFrontPageShowDay4(DrivenApp app)
    {
        File.WriteAllText(FrontPage(app), $"---\ntitle: Section 1\npublish: true\ncreated: {Day(4)}T07:00:00.000-0400\n---\n# Most Recent Class\n![[Unit 1, Day 4]]\n");
        File.SetAttributes(FrontPage(app), FileAttributes.ReadOnly);
    }

    /// <summary>
    /// The message comes before anything is deployed. Cancel publishes the two
    /// again and deploys nothing; asked again, Try Again with the front page let
    /// go changes it and deploys, and nothing more is said. MUST FAIL with the
    /// message said after the deploy, or with the two left hidden by Cancel.
    /// </summary>
    [UiFact]
    public void AReadOnlyFrontPageIsSaidBeforeTheDeploy_CancelPublishesAgain_AndTryAgainDeploys()
    {
        var (app, fixture) = Launch();
        using var running = app;
        MakeTheFrontPageShowDay4(app);
        try
        {
            app.SelectSection(Code, 1);
            DeployUpToTheFrontPagesMessage(app);
            Assert.False(File.Exists(SiteIndex(fixture)), "deployed before the front page's message was answered");
            Press(app, "CloseButton");
            Until(() => LinesAsked(app) == 1 && app.OpenDialog() is null, "Cancel left a dialog up, or no line");
            foreach (int day in new[] { 3, 4 }) Assert.Contains("publish: true", File.ReadAllText(Page(app, $"Unit 1, Day {day}")));
            Until(() => app.Find("deployButton", "the Deploy button").IsEnabled, "Deploy never came back after Cancel");
            Assert.False(File.Exists(SiteIndex(fixture)), "Cancel deployed the section");

            DeployUpToTheFrontPagesMessage(app);
            File.SetAttributes(FrontPage(app), FileAttributes.Normal);
            Press(app, "PrimaryButton");
            Until(() => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("frontPageStillShowsMessage")) is null, "Try Again left its message up");
            WaitForTheDeploy(app, fixture);
            Assert.Contains("![[Unit 1, Day 2]]", File.ReadAllText(FrontPage(app)));
            Assert.Empty(EndToEnd.FilesContaining(Path.Combine(fixture.Published, "section1"), fixture.LaterB));
            Assert.Equal(2, LinesAsked(app));
        }
        finally { File.SetAttributes(FrontPage(app), FileAttributes.Normal); }
    }

    /// <summary>
    /// The window, the last one, closed under that message: Cancel, once, before
    /// Plantoir quits. MUST FAIL with the two left hidden.
    /// </summary>
    [UiFact]
    public void ClosingTheWindowUnderTheFrontPagesMessageIsCancel()
    {
        var (app, fixture) = Launch();
        using var running = app;
        MakeTheFrontPageShowDay4(app);
        try
        {
            app.SelectSection(Code, 1);
            DeployUpToTheFrontPagesMessage(app);
            app.Window.Close();
            Until(() => app.HasExited, "Plantoir did not quit with its last window");
            foreach (int day in new[] { 3, 4 }) Assert.Contains("publish: true", File.ReadAllText(Page(app, $"Unit 1, Day {day}")));
            Assert.Equal(1, LinesAsked(app));
            Assert.Contains($"{Code}/1 · asked about classes dated after the next class at Deploy — 2 flagged, cancelled", MenuBar.Trail(app));
            Assert.False(File.Exists(SiteIndex(fixture)), "a closed window deployed the section");
        }
        finally { File.SetAttributes(FrontPage(app), FileAttributes.Normal); }
    }

    private static void PressWhenAvailable(DrivenApp app, string what)
    {
        var dialog = MenuBar.Dialog(app, what);
        var button = Retry.WhileNull(() => dialog.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton")),
                                     DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result
                     ?? throw new Xunit.Sdk.XunitException($"{what} has no PrimaryButton");
        Assert.True(Retry.WhileFalse(() => button.IsEnabled, DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result,
                    $"{what}: PrimaryButton never became available");
        button.AsButton().Invoke();
    }
}
