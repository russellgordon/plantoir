using System.Diagnostics;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// Ruling 225.5 (#1068), pressed through a real window: a command chosen when
/// the working folder is away, with nothing greyed beforehand. The folder is
/// opened on a drive letter of its own (<c>subst</c>). The letter then stands
/// for an empty folder, so the drive is there and the folder is not: "It can’t
/// be found.", OK alone. For the drive that is not connected, the letter goes
/// while a dialog is open. A virtual machine only: it takes a drive letter.
/// </summary>
[Collection("drives the real app")]
public sealed class FolderMovedAwayUiTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "AWY3U";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);
    private string? _drive;
    private string _parent = "";
    private string _nothingHere = "";
    private string _published = "";

    // MARK: - Functions

    public void Dispose()
    {
        // The app has deleted its folder by now, so the letter reads as free while it is
        // still taken: always given back, or every later test's subst fails. Taken away already is fine.
        if (_drive is not null) RanSubst(_drive, "/D");
    }

    private static void Subst(params string[] arguments) =>
        Assert.True(RanSubst(arguments), $"subst {string.Join(" ", arguments)} failed");

    private static bool RanSubst(params string[] arguments)
    {
        using var run = Process.Start(new ProcessStartInfo("subst.exe", arguments) { CreateNoWindow = true, UseShellExecute = false })!;
        run.WaitForExit();
        return run.ExitCode == 0;
    }

    private static string Day(int fromToday) =>
        DateTime.Now.Date.AddDays(fromToday).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private string Page(DrivenApp app, int day) =>
        Path.Combine(app.WorkspacePath, "courses", Code, "section1", "All Classes", $"Unit 1, Day {day}.md");

    /// <summary>The section open, its folder on a drive of its own: two classes dated after the next one, one hidden, and a line of hidden pages.</summary>
    private DrivenApp Launch()
    {
        var app = new DrivenApp(courses =>
        {
            string root = Path.GetDirectoryName(Path.GetDirectoryName(courses)!)!;
            _published = Path.Combine(root, "published");
            _nothingHere = Path.Combine(root, "nothing here");
            Directory.CreateDirectory(_published);
            Directory.CreateDirectory(_nothingHere);
            string dir = EndToEnd.WriteCourse(courses, Code, "A folder that goes", new[] { "Concepts" }, EndToEnd.PublishesTo(_published));
            for (int day = 1; day <= 5; day++)
                EndToEnd.WritePage(Path.Combine(dir, "section1", "All Classes", $"Unit 1, Day {day}.md"),
                    $"title: Unit 1, Day {day}\npublish: {(day == 5 ? "false" : "true")}\ncreated: {Day(day - 1)}T07:00:00.000-0400", "Lesson.");
            string offer = LinksChecklistOffer.PathFor(dir, 1);
            Directory.CreateDirectory(Path.GetDirectoryName(offer)!);
            File.WriteAllText(offer, $$"""{"version": 1, "course": "{{Code}}", "section": 1, "buildId": "b", "pages": [{"place": "Concepts/Loops", "title": "Loops", "group": "fromAClass", "ticked": true, "dependsOn": []}]}""");
        });
        _parent = Path.GetDirectoryName(app.WorkspacePath)!;
        _drive = Enumerable.Range('G', 20).Select(letter => (char)letter + ":").Last(drive => !Directory.Exists(drive + @"\"));
        Subst(_drive, _parent);
        EndToEnd.PressMenuBarItem(app, "File", "fileOpenWorkingFolder");
        EndToEnd.ChooseInFolderPicker(app, _drive + @"\" + Path.GetFileName(app.WorkspacePath));
        app.WaitUntilReady(DrivenApp.ReadyPatience);
        app.SelectSection(Code, 1);
        app.Find("hiddenPagesDismiss", "Dismiss on the hidden pages' line");
        WaitUntilDeployIsLive(app);
        return app;
    }

    /// <summary>Greyed while the folder chosen is being got ready, and for the moment the drive letter stands for nothing.</summary>
    private static void WaitUntilDeployIsLive(DrivenApp app) =>
        Assert.True(Retry.WhileFalse(() => app.FindOrNull("deployButton")?.IsEnabled == true, Patience, TimeSpan.FromMilliseconds(250)).Result,
                    "Deploy stayed greyed");

    private void TheFolderIsMoved()
    {
        Subst(_drive!, "/D");
        Subst(_drive!, _nothingHere);
    }

    private void TheFolderIsBack()
    {
        if (Directory.Exists(_drive + @"\")) Subst(_drive!, "/D");
        Subst(_drive!, _parent);
    }

    /// <summary>The dialog that says <paramref name="sentence"/>, once it is up.</summary>
    private static AutomationElement DialogSaying(DrivenApp app, string sentence) =>
        Retry.WhileNull(() => app.OpenDialog() is { } dialog && DrivenApp.TextsUnder(dialog).Contains(sentence) ? dialog : null,
                        Patience, TimeSpan.FromMilliseconds(250)).Result
        ?? throw new Xunit.Sdk.XunitException($"no dialog says \"{sentence}\"; up now: {(app.OpenDialog() is { } up ? string.Join(" | ", DrivenApp.TextsUnder(up)) : "none")}");

    private static AutomationElement? Button(AutomationElement dialog, string id) =>
        dialog.FindFirstDescendant(cf => cf.ByAutomationId(id)) is { IsOffscreen: false } button && !string.IsNullOrEmpty(button.Name) ? button : null;

    /// <summary>"It can’t be found.": what to do, OK alone, and OK closes it.</summary>
    private static void MeetTheMovedFolderAndPressOk(DrivenApp app)
    {
        AutomationElement dialog = DialogSaying(app, FolderThatIsAway.GoneWhat);
        Assert.Contains(FolderThatIsAway.GoneWhatToDo, DrivenApp.TextsUnder(dialog));
        Assert.Null(Button(dialog, "PrimaryButton"));
        Assert.Equal(FolderThatIsAway.OkButton, Button(dialog, "CloseButton")?.Name);
        MenuBar.CloseDialog(app);
    }

    private static void PressPrimary(DrivenApp app)
    {
        AutomationElement? button = Retry.WhileNull(() => app.OpenDialog() is { } dialog && Button(dialog, "PrimaryButton") is { IsEnabled: true } live ? live : null,
                                                    Patience, TimeSpan.FromMilliseconds(250)).Result;
        Assert.True(button is not null, "the dialog's main button never became available");
        button!.AsButton().Invoke();
    }

    // MARK: - Tests

    /// <summary>
    /// The folder goes while Deploy's question is up. An empty folder shows no
    /// class, so the unticked class would read as hidden: the message, and
    /// nothing is deployed, not even once the folder is back.
    /// </summary>
    [UiFact]
    public void DeployStopsWhenTheUntickedClassCouldNotBeHidden() => DeployStops(untickingTheFirst: true);

    /// <summary>Every class left ticked: nothing is to be hidden, and the folder is asked for all the same.</summary>
    [UiFact]
    public void DeployStopsWhenEveryClassWasLeftTicked() => DeployStops(untickingTheFirst: false);

    private void DeployStops(bool untickingTheFirst)
    {
        using var app = Launch();
        app.Find("deployButton", "the Deploy button").AsButton().Invoke();
        var first = Retry.WhileNull(() => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("laterClass0")), Patience, TimeSpan.FromMilliseconds(250)).Result;
        Assert.True(first is not null, "Deploy never asked about the classes dated later");
        if (untickingTheFirst) first!.AsCheckBox().IsChecked = false;
        TheFolderIsMoved();
        PressPrimary(app);
        MeetTheMovedFolderAndPressOk(app);
        TheFolderIsBack();
        Assert.True(Retry.WhileFalse(() => MenuBar.Trail(app).Contains("next class at Deploy — 2 flagged, cancelled"), Patience).Result,
                    "the trail does not say that the deploy was cancelled");
        Assert.Contains("publish: true", File.ReadAllText(Page(app, 3)));
        Assert.Empty(Directory.GetFileSystemEntries(_published));
    }

    /// <summary>Publish Pages… and Dismiss, pressed after the folder was moved: the message each time, no "no hidden pages", and the line stays.</summary>
    [UiFact]
    public void AMovedFolderIsSaidByAMenuItemAndByAButton()
    {
        using var app = Launch();
        TheFolderIsMoved();
        WaitUntilDeployIsLive(app);
        EndToEnd.PressMenuBarItem(app, "Section", "sectionPublishPages");
        MeetTheMovedFolderAndPressOk(app);
        app.Find("hiddenPagesDismiss", "Dismiss on the hidden pages' line").AsButton().Invoke();
        MeetTheMovedFolderAndPressOk(app);
        // The press ends after its message has closed: Dismiss is greyed until then, and the
        // line is taken away, if it is, before Dismiss is lit again. A look any sooner proves nothing.
        DrivenApp.Until(() => !app.IsThere("hiddenPagesLine") || app.FindOrNull("hiddenPagesDismiss", TimeSpan.Zero)?.IsEnabled == true, "Dismiss stayed greyed after its message was closed");
        Assert.True(app.IsThere("hiddenPagesLine"), "Dismiss took the line away though the folder is not there");
        Assert.Equal(2, MenuBar.Trail(app).Split('\n').Count(line => line.Contains("working folder not reopened (gone) — a command that needs it")));
        TheFolderIsBack();
    }

    /// <summary>The drive goes while Publish Pages… is open: Try Again says it again while it is gone, and goes on with the pages ticked once it is back.</summary>
    [UiFact]
    public void TryAgainGoesOnWithThePagesThatWereTicked()
    {
        using var app = Launch();
        EndToEnd.PressMenuBarItem(app, "Section", "sectionPublishPages");
        var box = Retry.WhileNull(() => app.Desktop.FindFirstDescendant(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.CheckBox)
                                                                              .And(cf.ByName("Unit 1, Day 5"))), Patience, TimeSpan.FromMilliseconds(250)).Result;
        Assert.True(box is not null, "Publish Pages… did not list Unit 1, Day 5");
        box!.AsCheckBox().Toggle();
        Subst(_drive!, "/D");
        PressPrimary(app);
        AutomationElement said = DialogSaying(app, FolderThatIsAway.DriveWhat);
        Assert.Contains(FolderThatIsAway.DriveWhatToDo, DrivenApp.TextsUnder(said));
        Assert.Equal(FolderThatIsAway.TryAgainButton, Button(said, "PrimaryButton")?.Name);
        Assert.Equal(FolderThatIsAway.CancelButton, Button(said, "CloseButton")?.Name);

        TheFolderIsBack();
        PressPrimary(app);
        Assert.True(Retry.WhileNull(() => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("sectionVerbPlan")), Patience, TimeSpan.FromMilliseconds(250)).Result is not null,
                    "Try Again did not go on to the plan");
        PressPrimary(app);
        Assert.True(Retry.WhileFalse(() => File.ReadAllText(Page(app, 5)).Contains("publish: true"), Patience).Result, "the page that was ticked was not published");
    }
}
