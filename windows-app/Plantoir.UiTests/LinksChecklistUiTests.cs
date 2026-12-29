using System.Text;
using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;

namespace Plantoir.UiTests;

/// <summary>
/// The links checklist (#392, #399, #405), driven through the real section
/// window: a fresh checklist the build left behind is offered when the
/// section opens; a row a class BRINGS is shown ticked and disabled once that
/// class is ticked; the button counts the rows shown ticked.
/// </summary>
/// <remarks>
/// What no unit test can see: that the rows are REACHABLE, that the
/// coming-with state reaches the checkbox a teacher looks at, and that the
/// button's words follow it. The rules themselves are pinned by
/// <c>LinksChecklistContractTests</c> in Plantoir.Tests. Nothing is published:
/// the test presses Not Now.
/// </remarks>
[Collection("drives the real app")]
public class LinksChecklistUiTests
{
    internal const string Code = "SPH3U";
    /// <summary>The class students can see; <see cref="ClassPlace"/> is the one still hidden.</summary>
    internal const string ShownClassPlace = "section1/All Classes/Unit 1, Day 1";
    internal const string ClassPlace = "section1/All Classes/Unit 1, Day 2";
    internal const string WorksheetPlace = "Concepts/Worksheet";

    internal static void WriteCourseWithAnOffer(string coursesDir)
    {
        string dir = Path.Combine(coursesDir, Code);
        var config = new JsonObject
        {
            ["course_code"] = Code,
            ["course_name"] = "Physics",
            ["shared_folders"] = new JsonArray("Concepts"),
            ["per_section_folders"] = new JsonArray("All Classes"),
            ["shared_files"] = new JsonArray(),
            ["per_section_files"] = new JsonArray(),
            ["num_sections"] = 1,
            ["section_numbers"] = new JsonArray(1),
        };
        Directory.CreateDirectory(Path.Combine(dir, "Concepts"));
        Directory.CreateDirectory(Path.Combine(dir, "section1", "All Classes"));
        var utf8 = new UTF8Encoding(false);
        File.WriteAllText(Path.Combine(dir, "course_config.json"), config.ToJsonString(), utf8);
        File.WriteAllText(Path.Combine(dir, "section1", "index.md"), $"# {Code}\n", utf8);
        File.WriteAllText(Path.Combine(dir, "section1", "All Classes", "Unit 1, Day 1.md"),
            "---\npublish: true\ncreated: 2026-09-08T07:00:00.000-0400\n---\nToday.\n", utf8);
        File.WriteAllText(Path.Combine(dir, "section1", "All Classes", "Unit 1, Day 2.md"),
            "---\npublish: false\ncreated: 2026-09-09T07:00:00.000-0400\n---\nSee [[Worksheet]].\n", utf8);
        File.WriteAllText(Path.Combine(dir, "Concepts", "Worksheet.md"),
            "---\npublishForSection1: false\n---\nQuestions.\n", utf8);

        // The offer a build leaves, written AFTER the pages so it is fresh.
        Thread.Sleep(50);
        string state = Path.Combine(dir, ".publish_state");
        Directory.CreateDirectory(state);
        var offer = new JsonObject
        {
            ["version"] = 1, ["course"] = Code, ["section"] = 1, ["buildId"] = "20260930T120000Z-test",
            ["builtAt"] = "2026-09-30T12:00:00Z", ["firstClass"] = null,
            ["pages"] = new JsonArray(
                new JsonObject
                {
                    ["place"] = WorksheetPlace, ["title"] = "Worksheet", ["group"] = "fromAClass", ["ticked"] = false,
                    ["firstUsedIn"] = ClassPlace, ["linkedFrom"] = new JsonArray(), ["dependsOn"] = new JsonArray(),
                },
                new JsonObject
                {
                    ["place"] = ClassPlace, ["title"] = "Unit 1, Day 2", ["group"] = "class", ["ticked"] = false,
                    ["date"] = "2026-09-09", ["linkedFrom"] = new JsonArray(), ["dependsOn"] = new JsonArray(),
                }),
        };
        File.WriteAllText(Path.Combine(state, "section1.links-checklist.json"), offer.ToJsonString(), utf8);
    }

    internal static string RowId(string place) => "linksChecklistRow:" + place.Normalize(NormalizationForm.FormC);

    [UiFact]
    public void ARowAClassBringsIsShownTickedAndDisabledAndTheButtonCountsIt()
    {
        using var app = new DrivenApp(WriteCourseWithAnOffer);
        app.SelectSection(Code, 1);
        Assert.Null(app.FindOrNull(RowId(ClassPlace), TimeSpan.FromSeconds(3)));   // nothing opens by itself (#991)
        app.Find("hiddenPagesReview", "Review…").AsButton().Invoke();
        var classRow = app.FindOrNull(RowId(ClassPlace), TimeSpan.FromSeconds(10));
        Assert.True(classRow is not null, "Review… did not open the links checklist");

        var worksheet = app.Find(RowId(WorksheetPlace), "the worksheet's row").AsCheckBox();
        var publish = app.Find("linksChecklistPublish", "the Publish button");
        Assert.True(worksheet.IsEnabled, "before the class is ticked, the worksheet is the teacher's own to tick");

        classRow!.AsCheckBox().Toggle();

        Assert.True(Retry.WhileFalse(() => worksheet.ToggleState == FlaUI.Core.Definitions.ToggleState.On,
                                     DrivenApp.LongEnough).Result,
                    "a row the ticked class brings is shown ticked");
        Assert.False(worksheet.IsEnabled, "and disabled until the class is unticked");
        Assert.Contains(DrivenApp.TextsUnder(app.Window), t => t.StartsWith("comes with", StringComparison.Ordinal));
        Assert.Equal("Publish 2 pages", publish.Name);

        // Nothing published: Not Now writes nothing.
        app.Find("linksChecklistNotNow", "Not Now").AsButton().Invoke();
        string page = File.ReadAllText(Path.Combine(app.WorkspacePath, "courses", Code, "Concepts", "Worksheet.md"));
        Assert.Contains("publishForSection1: false", page);
    }

    /// <summary>A page made visible while the list was up is left as it was, and said on a line of its own after what was published (ruling 273.3).</summary>
    [UiFact]
    public void APageThatChangedMeanwhileIsALineOfItsOwn()
    {
        using var app = new DrivenApp(WriteCourseWithAnOffer);
        app.SelectSection(Code, 1);
        app.Find("hiddenPagesReview", "Review…").AsButton().Invoke();
        app.Find(RowId(ClassPlace), "the class's row").AsCheckBox().Toggle();
        File.WriteAllText(Path.Combine(app.WorkspacePath, "courses", Code, "Concepts", "Worksheet.md"),
                          "---\npublishForSection1: true\n---\nQuestions.\n", new UTF8Encoding(false));
        app.Find("linksChecklistPublish", "the Publish button").AsButton().Invoke();
        // Its Name is the words alone, without the triangle; the page's name is in quotation marks, as on the Mac.
        Until(() => DrivenApp.TextsUnder(app.Window).Contains("“Worksheet” changed since it was checked, so it was left as it is."),
              "no line of its own says that the worksheet was left as it is");
        WindowPicture.IfAsked(app.Window, "links-checklist-left-alone");
    }

    // Only some of the ticked pages published (#1184, ruling 225.G2).

    private const string LeftPart = "linksChecklistLeftPartWay";

    private static void Until(Func<bool> holds, string otherwise) =>
        Assert.True(Retry.WhileFalse(holds, DrivenApp.LongEnough, TimeSpan.FromMilliseconds(150), ignoreException: true).Result, otherwise);

    private static AutomationElement Button(DrivenApp app, string id) =>
        MenuBar.Dialog(app, "the links checklist").FindFirstDescendant(cf => cf.ByAutomationId(id))
        ?? throw new Xunit.Sdk.XunitException($"the dialog has no {id}");

    /// <summary>The class and the worksheet it brings are ticked and published, and the press stops part way until <paramref name="letGo"/> exists.</summary>
    private static DrivenApp PublishAndStopPartWay(string letGo)
    {
        var app = new DrivenApp(WriteCourseWithAnOffer, extraArguments: new[] { "--menu-change-stops-part-way-for-tests", letGo });
        app.SelectSection(Code, 1);
        app.Find("hiddenPagesReview", "Review…").AsButton().Invoke();
        app.Find(RowId(ClassPlace), "the class's row").AsCheckBox().Toggle();
        app.Find("linksChecklistPublish", "the Publish button").AsButton().Invoke();
        Assert.True(app.FindOrNull(LeftPart + "PageTable", TimeSpan.FromSeconds(60)) is not null, "the table never came");
        return app;
    }

    private static int Published(DrivenApp app)
    {
        string course = Path.Combine(app.WorkspacePath, "courses", Code);
        int published = 0;
        if (File.ReadAllText(Path.Combine(course, "section1", "All Classes", "Unit 1, Day 2.md")).Contains("publish: true", StringComparison.Ordinal)) published++;
        if (File.ReadAllText(Path.Combine(course, "Concepts", "Worksheet.md")).Contains("publishForSection1: true", StringComparison.Ordinal)) published++;
        return published;
    }

    /// <summary>The same dialog is the table with its three buttons; Finish publishes the rest and closes it, with no banner and no line of hidden pages.</summary>
    [UiFact]
    public void OnlySomePublishedIsTheTableInTheSameDialogAndFinishClosesIt()
    {
        string letGo = Path.Combine(Path.GetTempPath(), $"plantoir-let-go-{Guid.NewGuid():N}.txt");
        try
        {
            using DrivenApp app = PublishAndStopPartWay(letGo);
            Assert.Equal("Only some of the pages you ticked were published.", app.OpenDialog()?.Name);
            Assert.Equal(("Finish", "Put Everything Back", "Not Now"),
                         (Button(app, "linksChecklistPublish").Name, Button(app, "SecondaryButton").Name, Button(app, "linksChecklistNotNow").Name));
            Assert.Equal(1, Published(app));
            // Finish may be pressed before the held pages are let go: the table then stays, and Finish again works.
            Until(() =>
            {
                if (app.OpenDialog() is null) return true;
                if (Button(app, "linksChecklistPublish").IsEnabled) Button(app, "linksChecklistPublish").AsButton().Invoke();
                return app.OpenDialog() is null;
            }, "Finish left the dialog up");
            Assert.Equal(2, Published(app));
            app.AssertAbsent("changeLeftPartWayNotice", "the banner", TimeSpan.FromSeconds(20));
            app.AssertAbsent("hiddenPagesReview", "the hidden pages' line", TimeSpan.FromSeconds(20));
        }
        finally { File.Delete(letGo); }
    }

    /// <summary>
    /// While Finish works nothing closes the dialog: its three buttons are
    /// greyed and Escape does nothing. The test holds the Undo list's own lock
    /// (byte 0 of its <c>.lock</c>), which Finish waits for, 10 seconds at most.
    /// </summary>
    [UiFact]
    public void NothingClosesTheTableWhileFinishWorks()
    {
        string letGo = Path.Combine(Path.GetTempPath(), $"plantoir-let-go-{Guid.NewGuid():N}.txt");
        try
        {
            using DrivenApp app = PublishAndStopPartWay(letGo);
            CopyAPageEscapeUiTests.Front(app);
            string list = Assert.Single(Directory.GetFiles(Path.Combine(app.StateDirectory, "undo", "folders"), ".lock", SearchOption.AllDirectories));
            string[] buttons = ["linksChecklistPublish", "SecondaryButton", "linksChecklistNotNow"];
            using (var held = new FileStream(list, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete))
            {
                Until(() => { held.Lock(0, 1); return true; }, "the Undo list's lock could not be taken");
                Button(app, "linksChecklistPublish").AsButton().Invoke();
                Until(() => buttons.All(id => !Button(app, id).IsEnabled), "a button can still be pressed while Finish works");
                Keyboard.Type(VirtualKeyShort.ESCAPE);
                Assert.False(Retry.WhileFalse(() => app.OpenDialog() is null, TimeSpan.FromSeconds(2), TimeSpan.FromMilliseconds(100)).Result, "Escape closed the dialog while Finish works");
                Assert.NotNull(app.FindOrNull(LeftPart + "PageTable", TimeSpan.Zero));
                Assert.All(buttons, id => Assert.False(Button(app, id).IsEnabled, id));
                Assert.Null(app.FindOrNull("changeLeftPartWayNotice", TimeSpan.Zero));
                Assert.Equal(1, Published(app));
                held.Unlock(0, 1);
            }
            Until(() => app.OpenDialog() is null, "Finish left the dialog up");
            Assert.Equal(2, Published(app));
        }
        finally { File.Delete(letGo); }
    }

    /// <summary>Not Now is the banner, with the line of hidden pages still there; the banner's Finish takes both away.</summary>
    [UiFact]
    public void NotNowIsTheBannerAndItsFinishTakesTheLineToo()
    {
        string letGo = Path.Combine(Path.GetTempPath(), $"plantoir-let-go-{Guid.NewGuid():N}.txt");
        try
        {
            using DrivenApp app = PublishAndStopPartWay(letGo);
            Button(app, "linksChecklistNotNow").AsButton().Invoke();
            Until(() => app.OpenDialog() is null, "Not Now left the dialog up");
            app.Find("changeLeftPartWayNotice", "the banner");
            app.Find("hiddenPagesReview", "the hidden pages' line");
            Until(() =>
            {
                if (app.FindOrNull("changeLeftPartWayFinish", TimeSpan.Zero) is { IsEnabled: true } finish) finish.AsButton().Invoke();
                return Published(app) == 2;
            }, "the banner's Finish did not publish the rest");
            app.AssertAbsent("changeLeftPartWayNotice", "the banner", TimeSpan.FromSeconds(20));
            app.AssertAbsent("hiddenPagesReview", "the hidden pages' line", TimeSpan.FromSeconds(20));
        }
        finally { File.Delete(letGo); }
    }

    /// <summary>
    /// Ruling 222.2, through the real window: a file another program holds
    /// stops the backup. The list says so in place, and with the file let go
    /// Try Again publishes the page that was ticked. MUST FAIL with the ticks lost.
    /// </summary>
    [UiFact]
    public void ABackupThatStoppedIsSaidInTheListAndTryAgainPublishesTheTickedPages()
    {
        // Before the offer: with a file newer than it, Review… asks for a preview instead of opening the list.
        using var app = new DrivenApp(coursesDir =>
        {
            Directory.CreateDirectory(Path.Combine(coursesDir, Code));
            File.WriteAllText(Path.Combine(coursesDir, Code, "Unit 2 Handout.docx"), "A handout.");
            WriteCourseWithAnOffer(coursesDir);
        });
        string course = Path.Combine(app.WorkspacePath, "courses", Code);
        string handout = Path.Combine(course, "Unit 2 Handout.docx");
        string classPage = Path.Combine(course, "section1", "All Classes", "Unit 1, Day 2.md");
        app.SelectSection(Code, 1);
        app.Find("hiddenPagesReview", "Review…").AsButton().Invoke();
        app.Find(RowId(ClassPlace), "the class's row").AsCheckBox().Toggle();
        using (new FileStream(handout, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            app.Find("linksChecklistPublish", "the Publish button").AsButton().Invoke();
            var message = app.FindOrNull("linksChecklistBackupStoppedMessage", TimeSpan.FromSeconds(20));
            Assert.True(message is not null, "the list never said that the backup stopped");
            Assert.Equal(Plantoir.Core.Assist.BackupStopped.CloseThatFile, message!.Name);
            Assert.Contains($"{Code} could not be backed up, so nothing was changed.", DrivenApp.TextsUnder(app.Window));
            Assert.Equal("Try Again", app.Find("linksChecklistPublish", "Try Again").Name);
            Assert.Equal("Cancel", app.Find("linksChecklistNotNow", "Cancel").Name);
            Assert.Contains("publish: false", File.ReadAllText(classPage));
        }
        app.Find("linksChecklistPublish", "Try Again").AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => File.ReadAllText(classPage).Contains("publish: true", StringComparison.Ordinal), DrivenApp.LongEnough).Result,
                    "Try Again did not publish the ticked class");
    }
}
