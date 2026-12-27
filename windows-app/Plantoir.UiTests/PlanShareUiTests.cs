using System.Diagnostics;
using System.Text;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// #824 and #1087 in the real window. Nothing here may reach a website: no
/// marker has the plans' <c>name</c>, so a look skips it
/// (<c>PlanAddressLook.PlansWithANotice</c>), and the one share started runs a
/// stand-in for <c>deploy.ps1</c>.
/// The bar is on the Planning tab, under a plan, so its tests have an assistant
/// (a stub) and one unit. How it fits is <c>PlanningTabUiTests</c>'.
/// </summary>
[Collection("drives the real app")]
public class PlanShareUiTests
{
    // MARK: - Stored properties

    private const string Code = "SNC2D";
    private const string Address = "https://plans.invalid/";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);
    /// <summary>How long Plantoir is watched NOT to end while a putting back is held: that has no event to wait on.</summary>
    private static readonly TimeSpan StaysUpFor = TimeSpan.FromSeconds(5);
    /// <summary>How long it may take to end once nothing holds it.</summary>
    private static readonly TimeSpan EndsWithin = TimeSpan.FromSeconds(30);

    // MARK: - Functions

    private static DrivenApp Launch(string marker) => new(courses =>
    {
        string course = EndToEnd.WriteCourse(courses, Code, "Grade 10 Science", new[] { "Concepts" });
        PlanningTabUiTests.WriteAPlan(course, "unit-1-cells", "Unit 1", "Cells", "2001-02-05", "2001-02-16");
        int year = SchoolYear.StartingYear(DateOnly.FromDateTime(DateTime.Now));
        string path = PlanSharing.MarkerPath(Path.Combine(courses, Code), year);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, marker);
    });

    private static string Marker(string state, string more = "") => $"{{\"address\": \"{Address}\", \"state\": \"{state}\"{more}}}";

    private static AutomationElement ShowTheBar(DrivenApp app)
    {
        app.SelectCourse(Code);
        app.Find("courseTabPlanning", "the Planning tab").Patterns.SelectionItem.Pattern.Select();
        return app.Find("planShareBar", "the share bar");
    }

    [UiFact]
    public void ACoursesRowSaysThatItsPlansMayStillBeOpen()
    {
        using var app = Launch(Marker("stopping"));
        AutomationElement badge = app.Find("plansStillOpenBadge-" + Code, "the course's warning");
        string label = PlanSharing.YearLabel(SchoolYear.StartingYear(DateOnly.FromDateTime(DateTime.Now)));
        string words = PlanSharingWording.CourseRowMark.Replace("{year}", label);
        Assert.Equal(words, badge.Name);
        Assert.Contains(words, app.Find("sidebar-" + Code, "the course's row").HelpText);
    }

    [UiFact]
    public void TheBarShowsAnOpenShareAndStopSharingAsksWithNoDefault() => PlanningTabUiTests.WithAnAssistant(() =>
    {
        using var app = Launch(Marker("shared"));
        ShowTheBar(app);
        Assert.Equal(Address, app.Find("planShareAddress", "the address").Name);
        Assert.Equal(PlanSharingWording.ShareAgain, app.Find("planShareAgain", "Share Again").Name);
        app.Find("planShareStop", "Stop Sharing").AsButton().Invoke();

        AutomationElement? question = Retry.WhileNull(() => app.OpenDialog(), Patience).Result;
        Assert.True(question is not null, "Stop Sharing did not ask");
        Assert.Contains(DrivenApp.TextsUnder(question!), text => text.Contains(Address, StringComparison.Ordinal));
        Assert.Contains(PlanSharingWording.StopMessage, DrivenApp.TextsUnder(question!));
        AutomationElement cancel = question!.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton"));
        Assert.True(Retry.WhileFalse(() => cancel.Properties.HasKeyboardFocus.ValueOrDefault, Patience).Result, "the focus is not on Cancel");
        cancel.AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null, Patience).Result, "Cancel did not close the question");
    });

    [UiFact]
    public void TheBarSaysThatAStopWasNotConfirmedAndOffersTryAgain() => PlanningTabUiTests.WithAnAssistant(() =>
    {
        using var app = Launch(Marker("stopping"));
        AutomationElement bar = ShowTheBar(app);
        app.Find("planShareNotice", "the notice");
        List<string> texts = DrivenApp.TextsUnder(bar);
        Assert.Contains(PlanSharingWording.StopUnconfirmedTitle, texts);
        Assert.Contains(texts, text => text.Contains(PlanSharingWording.StopNotCheckedMessage, StringComparison.Ordinal));
        Assert.Equal(PlanSharingWording.TryAgain, app.Find("planShareTryAgain", "Try Again").Name);
    });

    [UiFact]
    public void ProtectingThePlansTakesTheAnswerKeysTickAway() => PlanningTabUiTests.WithAnAssistant(() =>
    {
        using var app = Launch("{\"documents\": {}}");
        ShowTheBar(app);
        Assert.Equal(PlanSharingWording.Share, app.Find("planShareButton", "Share Unit Plans").Name);
        app.Find("planShareAnswerKeys", "Include Answer Keys");
        app.Find("planShareProtect", "Protect").AsCheckBox().Toggle();
        app.AssertAbsent("planShareAnswerKeys", "Include Answer Keys, with a password");
    });

    /// <summary>What the bar shows is read from the disk, so a share made elsewhere is there when the window comes back.</summary>
    [UiFact]
    public void AShareMadeElsewhereIsShownWhenTheWindowComesBack() => PlanningTabUiTests.WithAnAssistant(() =>
    {
        using var app = Launch("{\"documents\": {}}");
        ShowTheBar(app);
        app.Find("planShareButton", "Share Unit Plans");
        app.Window.Patterns.Window.Pattern.SetWindowVisualState(WindowVisualState.Minimized);
        int year = SchoolYear.StartingYear(DateOnly.FromDateTime(DateTime.Now));
        File.WriteAllText(PlanSharing.MarkerPath(Path.Combine(app.WorkspacePath, "courses", Code), year), Marker("shared"));
        app.Window.Patterns.Window.Pattern.SetWindowVisualState(WindowVisualState.Normal);
        app.BringToFront();
        Assert.Equal(Address, app.Find("planShareAddress", "the address").Name);
        app.AssertAbsent("planShareButton", "Share Unit Plans, once shared");
    });

    // MARK: - Quitting

    /// <summary>
    /// A stand-in for <c>deploy.ps1</c>, which asks Cloudflare nothing. A share
    /// writes the year's record and stays at "Sending the unit plans…". A
    /// putting back writes what it was called with to <c>put-back-began</c>,
    /// waits for the file <c>go</c>, takes the record away and writes
    /// <c>put-back-finished</c>. Either ends once its folder has gone.
    /// </summary>
    private static void StandInForTheLauncher(string workingFolder, string record)
    {
        string launcher =
            "$record = '" + record.Replace("'", "''") + "'\r\n" +
            // Whole or not there at all, to whoever is looking for it.
            "function Note-Down($name, $text) { Set-Content -LiteralPath \"$PSScriptRoot\\$name.part\" -Value $text; Move-Item -LiteralPath \"$PSScriptRoot\\$name.part\" -Destination \"$PSScriptRoot\\$name\" }\r\n" +
            "function Wait-For($name) { while ((Test-Path -LiteralPath $PSCommandPath) -and -not (Test-Path -LiteralPath \"$PSScriptRoot\\$name\")) { Start-Sleep -Milliseconds 100 } }\r\n" +
            // Plantoir also asks it whether a token is saved, which is no share.
            "if ($args -notcontains '--plans') { exit 1 }\r\n" +
            "if ($args -contains '--put-back') {\r\n" +
            "  Write-Host 'PLANTOIR_PLAN_STEP: " + Code + " puttingBack'\r\n" +
            "  Note-Down 'put-back-began' ($args -join ' ')\r\n" +
            "  Wait-For 'go'\r\n" +
            "  Remove-Item -LiteralPath $record\r\n" +
            "  Note-Down 'put-back-finished' 'yes'\r\n" +
            "  exit 0\r\n}\r\n" +
            "Set-Content -LiteralPath $record -Value '{\"phase\": \"sending\", \"asked\": \"protected\"}'\r\n" +
            "Write-Host 'PLANTOIR_PLAN_STEP: " + Code + " sending'\r\n" +
            "Wait-For 'never'\r\nexit 1\r\n";
        File.WriteAllText(Path.Combine(workingFolder, "deploy.ps1"), launcher, new UTF8Encoding(true));
    }

    /// <summary>The dialog that is up, once it says <paramref name="words"/>.</summary>
    private static AutomationElement? DialogSaying(DrivenApp app, string words) => Retry.WhileNull(() =>
    {
        try { return app.OpenDialog() is { } dialog && DrivenApp.TextsUnder(dialog).Contains(words) ? dialog : null; }
        catch (System.Runtime.InteropServices.COMException) { return null; }   // it was closing as it was read
    }, Patience).Result;

    /// <summary>
    /// #992, <c>quittingWhileWorkIsUnderWay.whileUnitPlansAreShared.whatEachLeaves</c>:
    /// "Quit Anyway ends it and puts everything back before the app goes". The
    /// share's dialog says so meanwhile, and Plantoir ends only once
    /// <c>--put-back</c> has finished.
    /// </summary>
    [UiFact]
    public void QuitAnywayPutsAShareBackBeforePlantoirGoes() => PlanningTabUiTests.WithAnAssistant(() =>
    {
        using var app = Launch(Marker("shared", ", \"asked\": \"protected\", \"protected\": true"));
        int year = SchoolYear.StartingYear(DateOnly.FromDateTime(DateTime.Now));
        string record = PlanShareBefore.PathFor(Path.Combine(app.WorkspacePath, "courses", Code), year);
        string began = Path.Combine(app.WorkspacePath, "put-back-began"), finished = Path.Combine(app.WorkspacePath, "put-back-finished");
        StandInForTheLauncher(app.WorkspacePath, record);
        ShowTheBar(app);
        app.Find("planShareAgain", "Share Again").AsButton().Invoke();
        Assert.True(DialogSaying(app, PlanSharingWording.SendingThePlans) is not null, "the share never began to send");
        Assert.True(File.Exists(record), "the stand-in wrote no record");

        using Process plantoir = Process.GetProcessById(app.ProcessId);
        app.Window.Close();
        AutomationElement? question = DialogSaying(app, QuitConfirmation.ShareMessage);
        Assert.True(question is not null, "closing the window did not ask about the share");
        AutomationElement quitAnyway = question!.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"));
        Assert.Equal(QuitConfirmation.QuitAnyway, quitAnyway.Name);
        quitAnyway.AsButton().Invoke();

        // The putting back is held, so Plantoir stays, and the share's dialog says what it does.
        Assert.False(plantoir.WaitForExit(StaysUpFor), "Plantoir went before the share was put back; --put-back "
            + (File.Exists(began) ? "had begun" : "was never started"));
        Assert.True(DialogSaying(app, PlanSharingWording.PuttingBack) is not null, "nothing says that the plans are being put back");
        WindowPicture.IfAsked(app.Window, "801-share-after-quit-anyway");
        Assert.True(Retry.WhileFalse(() => File.Exists(began), Patience).Result, "--put-back was never started");
        Assert.StartsWith($"{Code} --plans --put-back --cancelled --do-not-wait --year {year}", File.ReadAllText(began));
        Assert.True(File.Exists(record));

        File.WriteAllText(Path.Combine(app.WorkspacePath, "go"), "");
        Assert.True(plantoir.WaitForExit(EndsWithin), "Plantoir did not go once the share had been put back");
        Assert.True(File.Exists(finished), "Plantoir went before the putting back had finished");
        Assert.False(File.Exists(record), "Plantoir went with the share's record still there");
    });
}
