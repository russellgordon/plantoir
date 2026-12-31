using System.Diagnostics;
using System.Text;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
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

    internal const string Code = "SNC2D";
    private const string Address = "https://plans.invalid/";
    private static readonly TimeSpan Patience = DrivenApp.LongEnough;
    /// <summary>How long Plantoir is watched NOT to end while a putting back is held: that has no event to wait on.</summary>
    private static readonly TimeSpan StaysUpFor = TimeSpan.FromSeconds(5);
    /// <summary>How long it may take to end once nothing holds it.</summary>
    private static readonly TimeSpan EndsWithin = TimeSpan.FromSeconds(30);

    // MARK: - Functions

    /// <param name="lastName">Saved already, so that a share does not ask for it first; null for none.</param>
    internal static DrivenApp Launch(string marker, string? lastName = "quillfeather") => new(courses =>
    {
        if (lastName is not null)
        {
            Directory.CreateDirectory(Path.Combine(courses, ".internal"));
            File.WriteAllText(Path.Combine(courses, ".internal", "profile.json"), "{\"teacher_last_name\": \"" + lastName + "\"}");
        }
        string course = EndToEnd.WriteCourse(courses, Code, "Grade 10 Science", new[] { "Concepts" });
        PlanningTabUiTests.WriteAPlan(course, "unit-1-cells", "Unit 1", "Cells", "2001-02-05", "2001-02-16");
        int year = SchoolYear.StartingYear(DateOnly.FromDateTime(DateTime.Now));
        string path = PlanSharing.MarkerPath(Path.Combine(courses, Code), year);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, marker);
    });

    private static string Marker(string state, string more = "") => $"{{\"address\": \"{Address}\", \"state\": \"{state}\"{more}}}";

    internal static AutomationElement ShowTheBar(DrivenApp app)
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
        DialogHelpUiTests.OpensItsPage(app, question, "share-plan");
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

    // MARK: - One dialog from the press to the end

    /// <summary>
    /// A stand-in for <c>deploy.ps1</c> that lists two documents and asks about
    /// them, writing each answer on a line of <c>answers.txt</c>. A no ends as
    /// the real one does. A yes meets no network.
    /// </summary>
    /// <param name="afterAYes">What it prints then; the check of the saved token meeting no network, unless another is given.</param>
    internal static void StandInThatAsks(string workingFolder,
        string afterAYes = "Plantoir could not reach Cloudflare to check the saved token, so this section was not deployed there.")
    {
        int year = SchoolYear.StartingYear(DateOnly.FromDateTime(DateTime.Now));
        string Listed(string name) => "Write-Host '" + PlanShareLists.DocumentMarker + " {\"place\": \"unit-1-cells/pdfs/" + name + "\", \"name\": \"" + name
            + "\", \"unit\": \"unit-1-cells\", \"unitOrder\": 1, \"folder\": \"pdfs\", \"kind\": \"PDF\", \"answerKey\": null, \"movable\": true, \"start\": \"shared\"}'\r\n";
        string launcher =
            // Plantoir also asks it whether a token is saved, which is no share.
            "if ($args -notcontains '--plans') { exit 1 }\r\n" +
            "Write-Host '" + PlanShareLists.BeginMarker + " " + year + " protected:no tick:no ownFiles:3'\r\n" +
            Listed("Cells.pdf") + Listed("Tissues.pdf") +
            "Write-Host '" + PlanShareLists.EndMarker + "'\r\n" +
            "Write-Host 'PLANTOIR_QUESTION: unitPlanLists {\"protected\": false}'\r\n" +
            "$answer = Read-Host '" + PlanShareLists.Question + " [y/N]'\r\n" +
            "Add-Content -LiteralPath \"$PSScriptRoot\\answers.txt\" -Value $answer\r\n" +
            "if ($answer -ne 'y') { Write-Host 'PLANTOIR_PLAN_REFUSED: " + Code + " notConfirmed'; exit 0 }\r\n" +
            "Write-Host '" + afterAYes + "'\r\nexit 1\r\n";
        File.WriteAllText(Path.Combine(workingFolder, "deploy.ps1"), launcher, new UTF8Encoding(true));
    }

    private static string SharingTitle => PlanSharing.SheetTitle(PlanShareChoice.ShareOpen, SchoolYear.StartingYear(DateOnly.FromDateTime(DateTime.Now)));

    private static string[] Answers(DrivenApp app)
    {
        string path = Path.Combine(app.WorkspacePath, "answers.txt");
        return File.Exists(path) ? File.ReadAllLines(path) : Array.Empty<string>();
    }

    /// <summary>The step that asks <paramref name="question"/>, under the dialog's one title.</summary>
    internal static AutomationElement StepAsking(DrivenApp app, string question)
    {
        AutomationElement? dialog = DialogSaying(app, question);
        Assert.True(dialog is not null, $"the dialog never asked \"{question}\"");
        Assert.Equal(SharingTitle, dialog!.Name);
        return dialog;
    }

    internal static AutomationElement ButtonOf(AutomationElement dialog, string part) =>
        dialog.FindFirstDescendant(cf => cf.ByAutomationId(part)) ?? throw new Xunit.Sdk.XunitException("the dialog has no " + part);

    internal static AutomationElement RowOf(DrivenApp app, string table, string name) =>
        Retry.WhileNull(() => app.Find(table, "the table").FindAllDescendants(cf => cf.ByControlType(ControlType.ListItem))
            .FirstOrDefault(row => row.Name.StartsWith(name, StringComparison.Ordinal)), Patience).Result
        ?? throw new Xunit.Sdk.XunitException($"{name} is not in {table}");

    /// <summary>Share Unit Plans, up to the tables with Cells.pdf moved to Not shared.</summary>
    private static void ShareAsFarAsTheTables(DrivenApp app)
    {
        StandInThatAsks(app.WorkspacePath);
        ShowTheBar(app);
        app.Find("planShareButton", "Share Unit Plans").AsButton().Invoke();
        StepAsking(app, PlanSharingWording.ListsSheetTitle);
        RowOf(app, "planShareSharedTable", "Cells.pdf").Patterns.SelectionItem.Pattern.Select();
        AutomationElement move = app.Find("planShareMoveToNotShared", "the move to Not shared");
        Assert.Equal(PlanShareTableWording.MoveToNotShared, move.Name);
        move.AsButton().Invoke();
        RowOf(app, "planShareNotSharedTable", "Cells.pdf");
    }

    /// <summary>
    /// #1019: the last name before anything starts, then the username and the
    /// password in one step, each typed by Plantoir when the launcher asks.
    /// The stand-in asks for all three, and reads the password without echo.
    /// </summary>
    [UiFact]
    public void AProtectedShareAsksForTheLastNameThenForBothTogether() => PlanningTabUiTests.WithAnAssistant(() =>
    {
        using var app = Launch("{\"documents\": {}}", lastName: null);
        string launcher =
            "if ($args -notcontains '--plans') { exit 1 }\r\n" +
            "Set-Content -LiteralPath \"$PSScriptRoot\\started.txt\" -Value 'started'\r\n" +
            "Write-Host 'PLANTOIR_QUESTION: unitPlanUsername {}'\r\n" +
            "$username = Read-Host 'Choose a username for these unit plans'\r\n" +
            "Write-Host 'PLANTOIR_QUESTION: unitPlanPassword {}'\r\n" +
            "$typed = Read-Host -AsSecureString 'Choose a password for these unit plans (8 to 64 characters)'\r\n" +
            "$password = (New-Object Net.NetworkCredential('', $typed)).Password\r\n" +
            "Write-Host 'PLANTOIR_QUESTION: teacherSurname {}'\r\n" +
            "$name = Read-Host 'First time setup... what is your last name? (letters only)'\r\n" +
            "Add-Content -LiteralPath \"$PSScriptRoot\\answers.txt\" -Value ($username + ':' + $password + '|' + $name)\r\n" +
            "Write-Host 'Plantoir could not reach Cloudflare to check the saved token, so this section was not deployed there.'\r\nexit 1\r\n";
        File.WriteAllText(Path.Combine(app.WorkspacePath, "deploy.ps1"), launcher, new UTF8Encoding(true));
        ShowTheBar(app);
        app.Find("planShareProtect", "Protect").AsCheckBox().Toggle();
        app.Find("planShareButton", "Share Unit Plans").AsButton().Invoke();

        AutomationElement lastName = StepAsking(app, PlanLastNameStep.Heading);
        Assert.False(ButtonOf(lastName, "PrimaryButton").IsEnabled, "Continue waits for a last name");
        WindowPicture.IfAsked(app.Window, "1019-g-last-name");
        app.Find("planShareLastNameField", "the last name").AsTextBox().Text = "Quillfeather";
        Assert.True(Retry.WhileFalse(() => ButtonOf(lastName, "PrimaryButton").IsEnabled, Patience).Result, "Continue stayed grey");
        Assert.False(File.Exists(Path.Combine(app.WorkspacePath, "started.txt")), "the share had started already");
        ButtonOf(lastName, "PrimaryButton").AsButton().Invoke();

        AutomationElement both = StepAsking(app, PlanUsernameAndPassword.Heading);
        Assert.Contains(PlanUsernameAndPassword.UsernameNote, DrivenApp.TextsUnder(both));
        Assert.Contains(PlanUsernameAndPassword.PasswordNote, DrivenApp.TextsUnder(both));
        app.Find("planShareUsernameField", "the username").AsTextBox().Text = "planner";
        AutomationElement password = app.Find("planSharePasswordField", "the password");
        password.Patterns.Value.Pattern.SetValue("short12");
        Assert.False(ButtonOf(both, "PrimaryButton").IsEnabled, "Continue takes a password of seven characters");
        password.Patterns.Value.Pattern.SetValue("motdepassé");
        Assert.True(Retry.WhileFalse(() => DrivenApp.TextsUnder(both).Contains(PlanPasswordCheck.Words(PlanPasswordCheck.Problem.OtherCharacter)[0]), Patience).Result,
                    "nothing says why the password cannot be used");
        Assert.DoesNotContain(PlanUsernameAndPassword.PasswordNote, DrivenApp.TextsUnder(both));
        password.Patterns.Value.Pattern.SetValue(" two spaces ");
        Assert.True(Retry.WhileFalse(() => ButtonOf(both, "PrimaryButton").IsEnabled, Patience).Result, "Continue stayed grey");
        WindowPicture.IfAsked(app.Window, "1019-g-username-and-password");
        ButtonOf(both, "PrimaryButton").AsButton().Invoke();

        StepAsking(app, PlanSharingWording.NotShared);
        Assert.Equal(new[] { "planner: two spaces |Quillfeather" }, Answers(app));
    });

    /// <summary><c>oneSheet</c>: Continue, Back to the tables as they were left, and Escape on the password question ends the whole share.</summary>
    [UiFact]
    public void EscapeOnThePasswordQuestionEndsTheShareAndBackDoesNot() => PlanningTabUiTests.WithAnAssistant(() =>
    {
        using var app = Launch("{\"documents\": {}}");
        ShareAsFarAsTheTables(app);
        RowOf(app, "planShareSharedTable", "Tissues.pdf").Patterns.SelectionItem.Pattern.Select();
        AutomationElement next = ButtonOf(StepAsking(app, PlanSharingWording.ListsSheetTitle), "PrimaryButton");
        Assert.Equal(PlanSharingWording.ListsContinueButton, next.Name);
        next.AsButton().Invoke();

        AutomationElement question = StepAsking(app, PlanSharingWording.CrawlerWarningTitle);
        WindowPicture.IfAsked(app.Window, "992-b-share-without-a-password");
        AutomationElement back = ButtonOf(question, "SecondaryButton");
        Assert.Equal(PlanSharingWording.Back, back.Name);
        back.AsButton().Invoke();

        AutomationElement tables = StepAsking(app, PlanSharingWording.ListsSheetTitle);
        RowOf(app, "planShareNotSharedTable", "Cells.pdf");
        Assert.True(RowOf(app, "planShareSharedTable", "Tissues.pdf").Patterns.SelectionItem.Pattern.IsSelected.Value, "Back lost what was chosen");
        Assert.Empty(Answers(app));
        ButtonOf(tables, "PrimaryButton").AsButton().Invoke();

        StepAsking(app, PlanSharingWording.CrawlerWarningTitle);
        CopyAPageEscapeUiTests.Front(app);
        Keyboard.Type(VirtualKeyShort.ESCAPE);
        Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null, Patience).Result, "Escape did not end the share");
        Assert.Equal(new[] { "n" }, Answers(app));
    });

    /// <summary>
    /// <c>words.addressNotChecked</c> (ruling 274.4): under what did not
    /// happen, why and what to do, in three paragraphs.
    /// </summary>
    [UiFact]
    public void AShareWhoseAddressCouldNotBeCheckedSaysWhyAndWhatToDo() => PlanningTabUiTests.WithAnAssistant(() =>
    {
        using var app = Launch("{\"documents\": {}}");
        StandInThatAsks(app.WorkspacePath);
        string launcher = Path.Combine(app.WorkspacePath, "deploy.ps1");
        string whole = File.ReadAllText(launcher);
        const string meetsNoNetwork = "Write-Host 'Plantoir could not reach Cloudflare to check the saved token, so this section was not deployed there.'";
        Assert.Contains(meetsNoNetwork, whole);
        // As share_plan.py prints it: a paragraph a line.
        string[] paragraphs = PlanSharingWording.AddressNotChecked.Split("\n\n");
        string printed = string.Join("\r\n", paragraphs.Select(paragraph => "Write-Host '   " + paragraph + "'"))
            + "\r\nWrite-Host 'PLANTOIR_PLAN_REFUSED: " + Code + " notAnsweringYet'";
        File.WriteAllText(launcher, whole.Replace(meetsNoNetwork, printed), new UTF8Encoding(true));
        ShowTheBar(app);
        app.Find("planShareButton", "Share Unit Plans").AsButton().Invoke();
        ButtonOf(StepAsking(app, PlanSharingWording.ListsSheetTitle), "PrimaryButton").AsButton().Invoke();
        ButtonOf(StepAsking(app, PlanSharingWording.CrawlerWarningTitle), "PrimaryButton").AsButton().Invoke();

        StepAsking(app, PlanSharingWording.NotShared);
        AutomationElement why = app.Find("planShareExplanation", "why the plans were not shared");
        Assert.Equal(paragraphs, why.Name.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));
        // Three lines and the two blank ones between them, not one run of words.
        int oneLine = app.Find("planShareOutcome", "what did not happen").BoundingRectangle.Height;
        Assert.True(why.BoundingRectangle.Height > 4 * oneLine, $"{why.BoundingRectangle.Height} high, a line being {oneLine}");
        WindowPicture.IfAsked(app.Window, "274-address-not-checked");
    });

    /// <summary><c>oneSheet.failed</c>: what did not happen, why, and Try Again with the moves kept.</summary>
    [UiFact]
    public void AShareWithNoNetworkSaysSoAndTryAgainKeepsTheMoves() => PlanningTabUiTests.WithAnAssistant(() =>
    {
        using var app = Launch("{\"documents\": {}}");
        ShareAsFarAsTheTables(app);
        ButtonOf(StepAsking(app, PlanSharingWording.ListsSheetTitle), "PrimaryButton").AsButton().Invoke();
        ButtonOf(StepAsking(app, PlanSharingWording.CrawlerWarningTitle), "PrimaryButton").AsButton().Invoke();

        AutomationElement failed = StepAsking(app, PlanSharingWording.NotShared);
        Assert.Contains(PlanSharingWording.CouldNotReachCloudflare, DrivenApp.TextsUnder(failed));
        Assert.Equal(new[] { "y" }, Answers(app));
        WindowPicture.IfAsked(app.Window, "992-b-share-that-failed");
        AutomationElement again = ButtonOf(failed, "PrimaryButton");
        Assert.Equal(PlanSharingWording.TryAgain, again.Name);
        again.AsButton().Invoke();

        AutomationElement tables = StepAsking(app, PlanSharingWording.ListsSheetTitle);
        RowOf(app, "planShareNotSharedTable", "Cells.pdf");
        ButtonOf(tables, "CloseButton").AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null, Patience).Result, "Cancel did not end the share");
        Assert.Equal(new[] { "y", "n" }, Answers(app));
    });

    /// <summary>
    /// <c>oneSheet.failed.noKnownCause</c> (ruling 269.5): what did not happen,
    /// then what to do, a line each, with the details closed until Show Details.
    /// </summary>
    [UiFact]
    public void AFailureWithNoKnownCauseSaysWhatToDoWithTheDetailsClosed() => PlanningTabUiTests.WithAnAssistant(() =>
    {
        using var app = Launch("{\"documents\": {}}");
        StandInThatAsks(app.WorkspacePath, "Unexpected answer (code 8000013)");
        ShowTheBar(app);
        app.Find("planShareButton", "Share Unit Plans").AsButton().Invoke();
        ButtonOf(StepAsking(app, PlanSharingWording.ListsSheetTitle), "PrimaryButton").AsButton().Invoke();
        ButtonOf(StepAsking(app, PlanSharingWording.CrawlerWarningTitle), "PrimaryButton").AsButton().Invoke();

        AutomationElement failed = StepAsking(app, PlanSharingWording.NotShared);
        AutomationElement first = app.Find("planShareWhatToDo0", "what to do"), second = app.Find("planShareWhatToDo1", "the second line");
        Assert.Equal(PlanSharingWording.TryAgainAdvice, first.Name);
        Assert.Equal(PlanSharingWording.ReportIfItHappensAgain, second.Name);
        Assert.True(first.BoundingRectangle.Bottom <= second.BoundingRectangle.Top, "the two are not on lines of their own");
        AutomationElement details = app.Find("planShareDetails", TaskDetailsWording.Show);
        Assert.Equal(TaskDetailsWording.Show, details.Name);
        Assert.DoesNotContain(DrivenApp.TextsUnder(failed), text => text.Contains("8000013", StringComparison.Ordinal));
        WindowPicture.IfAsked(app.Window, "269-no-known-cause");
        details.AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => details.Name == TaskDetailsWording.Hide, Patience).Result, "the button does not say " + TaskDetailsWording.Hide);
        Assert.True(Retry.WhileFalse(() => DrivenApp.TextsUnder(failed).Any(text => text.Contains("8000013", StringComparison.Ordinal)), Patience).Result, "the details are not shown");
        ButtonOf(failed, "CloseButton").AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null, Patience).Result, "Done did not close the dialog");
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
