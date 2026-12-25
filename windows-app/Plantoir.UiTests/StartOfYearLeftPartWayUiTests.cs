using System.Text;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// #1068, drawings 26b and 25c, through the real window: Get Ready for the
/// Start of the Year stopped with some of the pages hidden keeps its sheet as
/// the one dialog on screen, with what is done, what is not and the likely
/// cause, and three buttons: Finish (primary, the default, Enter), Put
/// Everything Back, and Not Now (the close button, Escape), which leaves the
/// banner on the section. Go is made to stop so by the Debug build's
/// <c>--start-of-year-stops-part-way-for-tests</c> (the door of
/// <c>startOfYear.leftPartWayCases</c>, held until a button is pressed); a
/// Release build has no such argument. Every wait is on a condition, never a
/// fixed delay.
/// </summary>
[Collection("drives the real app")]
public class StartOfYearLeftPartWayUiTests
{
    private const string Code = "SOY1W";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private static string DayTwo(DrivenApp app) =>
        Path.Combine(app.WorkspacePath, "courses", Code, "section1", "All Classes", "Unit 1, Day 2.md");

    private static string Watt(DrivenApp app) => Path.Combine(app.WorkspacePath, "courses", Code, "Concepts", "Watt.md");

    /// <summary>Of the two pages Go hides, how many are hidden now.</summary>
    private static int HiddenNow(DrivenApp app)
    {
        int hidden = 0;
        if (File.ReadAllText(DayTwo(app)).Contains("publish: false", StringComparison.Ordinal)) hidden++;
        if (File.ReadAllText(Watt(app)).Contains("publishForSection1: false", StringComparison.Ordinal)) hidden++;
        return hidden;
    }

    /// <summary>The plain year's two classes and their two concepts: Day 2 and Watt are hidden.</summary>
    private static void WriteTheCourse(string coursesDir)
    {
        string dir = Path.Combine(coursesDir, Code);
        var utf8 = new UTF8Encoding(false);
        Directory.CreateDirectory(Path.Combine(dir, "section1", "All Classes"));
        Directory.CreateDirectory(Path.Combine(dir, "Concepts"));
        Directory.CreateDirectory(Path.Combine(dir, "Media"));
        File.WriteAllText(Path.Combine(dir, "course_config.json"),
            "{\"course_code\":\"" + Code + "\",\"course_name\":\"Start of the Year\",\"num_sections\":1,\"section_numbers\":[1]," +
            "\"shared_folders\":[\"Concepts\"],\"per_section_folders\":[\"All Classes\"],\"shared_files\":[],\"per_section_files\":[]}", utf8);
        File.WriteAllText(Path.Combine(dir, "section1", "index.md"), $"# {Code}\n", utf8);
        void Class(string title, string link) => File.WriteAllText(Path.Combine(dir, "section1", "All Classes", title + ".md"),
            $"---\ncreated: 2026-09-08T07:00:00.000-0400\npublish: true\n---\nSee [[{link}]].\n", utf8);
        void Concept(string title) => File.WriteAllText(Path.Combine(dir, "Concepts", title + ".md"),
            "---\ncreatedForSection1: 2026-09-08T07:00:00.000-0400\npublishForSection1: true\n---\n", utf8);
        Class("Unit 1, Day 1", "Ohm's Law");
        Class("Unit 1, Day 2", "Watt");
        Concept("Ohm's Law");
        Concept("Watt");
    }

    /// <summary>Every ContentDialog on screen (each holds a dialog's own buttons).</summary>
    private static int DialogsOnScreen(DrivenApp app)
    {
        int count = 0;
        foreach (var popup in app.Window.FindAllDescendants(cf => cf.ByClassName("Popup").And(cf.ByControlType(ControlType.Window))))
        {
            try
            {
                if (popup.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton")) is not null
                    || popup.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton")) is not null) count++;
            }
            catch { }
        }
        return count;
    }

    private static string Title => ChangeLeftPartWay.OnlyPartlyReady.Replace("{course}", Code).Replace("{section}", "1");

    private static AutomationElement? DialogWithPrimary(DrivenApp app, string name)
    {
        var dialog = app.OpenDialog();
        return dialog?.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))?.Name == name ? dialog : null;
    }

    /// <summary>Opens the sheet from the section's menu, presses Go, and waits for the three buttons.</summary>
    private static AutomationElement GoStopsPartWay(DrivenApp app)
    {
        app.PressRowMenuItem($"sidebar-{Code}-section1", StartOfYearWording.MenuItem);
        var sheet = Retry.WhileNull(() => DialogWithPrimary(app, StartOfYearWording.GoButton), Patience, TimeSpan.FromMilliseconds(250)).Result;
        Assert.True(sheet is not null, "the Get Ready sheet never showed Go: " + app.AnsweredSoFar);
        sheet!.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))!.AsButton().Invoke();
        var left = Retry.WhileNull(() => DialogWithPrimary(app, ChangeLeftPartWay.FinishButton), Patience, TimeSpan.FromMilliseconds(250)).Result;
        Assert.True(left is not null, "Go's sheet never said it is only partly ready; the dialog on screen: " + (app.OpenDialog()?.Name ?? "none"));
        return left!;
    }

    private static void TheDialogCloses(DrivenApp app, string after) =>
        Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null, Patience).Result, $"{after} left a dialog up: " + (app.OpenDialog()?.Name ?? ""));

    private static DrivenApp Launch() =>
        new(WriteTheCourse, extraArguments: new[] { "--start-of-year-stops-part-way-for-tests" });

    [UiFact]
    public void TheOneDialogSaysTheRowsWithThreeButtons_EscapeLeavesTheBanner()
    {
        using var app = Launch();
        app.SelectSection(Code, 1);
        var left = GoStopsPartWay(app);

        Assert.Equal(1, DialogsOnScreen(app));
        List<string> texts = DrivenApp.TextsUnder(left);
        Assert.Contains(Title, texts);
        foreach (string word in new[] { ChangeLeftPartWay.CanPutBackOrFinish, ChangeLeftPartWay.DoneLabel, ChangeLeftPartWay.StillToDoLabel, ChangeLeftPartWay.LikelyCause })
            Assert.True(texts.Any(text => text.Contains(word, StringComparison.Ordinal)), $"the dialog does not say \"{word}\"");

        var finish = left.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))!;
        var putBack = left.FindFirstDescendant(cf => cf.ByAutomationId("SecondaryButton"))!;
        var notNow = left.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton"))!;
        Assert.Equal(ChangeLeftPartWay.PutEverythingBackButton, putBack.Name);
        Assert.Equal(ChangeLeftPartWay.NotNowButton, notNow.Name);
        // Microsoft's order: the "do it" buttons leftmost, the safe one rightmost.
        Assert.True(finish.BoundingRectangle.Left < putBack.BoundingRectangle.Left && putBack.BoundingRectangle.Left < notNow.BoundingRectangle.Left,
            "the buttons are not Finish, Put Everything Back, Not Now");

        FlaUI.Core.Input.Keyboard.Type(VirtualKeyShort.ESCAPE);
        TheDialogCloses(app, "Escape");
        Assert.Equal(1, HiddenNow(app));
        Assert.Equal(Title, app.Find("changeLeftPartWayNotice", "the banner").Name);

        // The banner's own Put Everything Back, and it goes.
        app.Find("changeLeftPartWayPutBack", "the banner's Put Everything Back").AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => HiddenNow(app) == 0, Patience).Result, "Put Everything Back did not put the page back");
        app.AssertAbsent("changeLeftPartWayNotice", "the banner", Patience);
    }

    /// <summary>
    /// Ruling 222.2, through the real window: a file another program holds
    /// stops the backup. The sheet says so in place, and with the file let go
    /// Try Again makes the section ready. MUST FAIL with the sheet closed.
    /// </summary>
    [UiFact]
    public void ABackupThatStoppedIsSaidInTheSheetAndTryAgainGoesOn()
    {
        using var app = new DrivenApp(WriteTheCourse);
        string handout = Path.Combine(app.WorkspacePath, "courses", Code, "Unit 2 Handout.docx");
        File.WriteAllText(handout, "A handout.");
        app.SelectSection(Code, 1);
        app.PressRowMenuItem($"sidebar-{Code}-section1", StartOfYearWording.MenuItem);
        var sheet = Retry.WhileNull(() => DialogWithPrimary(app, StartOfYearWording.GoButton), Patience, TimeSpan.FromMilliseconds(250)).Result;
        Assert.True(sheet is not null, "the Get Ready sheet never showed Go: " + app.AnsweredSoFar);
        AutomationElement? stopped;
        using (new FileStream(handout, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            sheet!.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))!.AsButton().Invoke();
            stopped = Retry.WhileNull(() => DialogWithPrimary(app, BackupStopped.TryAgainButton), Patience, TimeSpan.FromMilliseconds(250)).Result;
            Assert.True(stopped is not null, "the sheet never said that the backup stopped; the dialog on screen: " + (app.OpenDialog()?.Name ?? "none"));
            Assert.Equal(1, DialogsOnScreen(app));
            Assert.Contains($"{Code} could not be backed up, so nothing was changed.", DrivenApp.TextsUnder(stopped!));
            Assert.Contains(BackupStopped.CloseThatFile, DrivenApp.TextsUnder(stopped!));
            Assert.Equal(BackupStopped.CancelButton, stopped!.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton"))!.Name);
            Assert.Equal(0, HiddenNow(app));
        }
        stopped.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))!.AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => HiddenNow(app) == 2, Patience).Result, "Try Again did not make the section ready");
    }

    [UiFact]
    public void EnterIsFinishAndHidesTheRest()
    {
        using var app = Launch();
        GoStopsPartWay(app);
        FlaUI.Core.Input.Keyboard.Type(VirtualKeyShort.RETURN);
        Assert.True(Retry.WhileFalse(() => HiddenNow(app) == 2, Patience).Result,
            "Enter did not finish; the dialog on screen: " + (app.OpenDialog()?.Name ?? "none"));
        TheDialogCloses(app, "Finish");
    }

    [UiFact]
    public void PutEverythingBackLeavesThePagesAsTheyWere()
    {
        using var app = Launch();
        string dayTwo = File.ReadAllText(DayTwo(app)), watt = File.ReadAllText(Watt(app));
        var left = GoStopsPartWay(app);
        left.FindFirstDescendant(cf => cf.ByAutomationId("SecondaryButton"))!.AsButton().Invoke();
        TheDialogCloses(app, "Put Everything Back");
        Assert.Equal((dayTwo, watt), (File.ReadAllText(DayTwo(app)), File.ReadAllText(Watt(app))));
    }
}
