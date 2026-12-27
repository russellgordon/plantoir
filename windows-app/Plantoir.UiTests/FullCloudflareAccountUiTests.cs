using System.Text;
using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// #723, rulings 103 and 244.1, through the real window: Cloudflare has no
/// room, so the deploy panel says so with its three buttons; an old website is
/// chosen from the list, asked about and deleted; and Done takes the message
/// away. Both launchers are stand-ins that print what the shared script
/// prints, and Cloudflare is a file (<c>--old-websites-answer-from-for-tests</c>):
/// nothing here asks it for anything. Every press is a real one, and every
/// wait is on a condition.
/// </summary>
[Collection("drives the real app")]
public sealed class FullCloudflareAccountUiTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "UIFUL";
    private const string First = "uiful-s1-2024-quillfeather", Second = "uiful-s1-2025-quillfeather";
    private const string FirstRecord = "section1.previous-2025-08-27_091000.json", SecondRecord = "section1.previous-2026-08-25_101500.json";
    private static readonly UTF8Encoding Utf8 = new(false);
    private readonly string _answers = Path.Combine(Path.GetTempPath(), $"plantoir-cloudflare-stand-in-{Guid.NewGuid():N}.txt");

    // MARK: - Computed properties

    private string AskedFile => _answers + ".asked";
    private int TimesAsked => File.Exists(AskedFile) ? File.ReadAllLines(AskedFile).Length : 0;
    private static JsonNode Full => EndToEnd.Contract()["fullCloudflareAccount"]!;
    private static JsonNode Refusal => EndToEnd.Contract("app-rules.json")["failureExplanations"]!["cases"]![0]!;

    // MARK: - Initializer

    public void Dispose()
    {
        File.Delete(_answers);
        File.Delete(AskedFile);
    }

    // MARK: - Functions: the way there

    private static string Record(string courses, string name) => Path.Combine(courses, Code, ".cloudflare_sites", name);

    private DrivenApp Launch(bool withOldWebsites)
    {
        File.WriteAllText(_answers, "not deleted");
        return new DrivenApp(courses =>
        {
            string published = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(courses)!)!, "published");
            Directory.CreateDirectory(published);
            EndToEnd.WriteCourse(courses, Code, "Full Account Course", new[] { "Concepts" }, EndToEnd.PublishesTo(published));
            if (!withOldWebsites) return;
            Directory.CreateDirectory(Path.GetDirectoryName(Record(courses, FirstRecord))!);
            File.WriteAllText(Record(courses, FirstRecord), $"{{\"name\": \"{First}\"}}", Utf8);
            File.WriteAllText(Record(courses, SecondRecord), $"{{\"name\": \"{Second}\"}}", Utf8);
        }, extraArguments: new[] { "--old-websites-answer-from-for-tests", _answers });
    }

    /// <summary>Launchers that build nothing and are refused as Cloudflare refuses a full account.</summary>
    private static void StandInForTheLaunchers(DrivenApp app)
    {
        File.WriteAllText(Path.Combine(app.WorkspacePath, "preview.ps1"), "exit 0\r\n", Utf8);
        // The cross is printed as the real deploy prints it: the message leaves out the cross and what is before it, never a letter.
        var lines = new List<string> { "[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new()" };
        foreach (string line in Refusal["output"]!.ToString().Split('\n'))
            lines.Add("Write-Host '" + line.Replace("'", "''") + "'");
        lines.Add("exit 1");
        // With its byte order mark, without which Windows PowerShell reads the cross as three other characters.
        File.WriteAllText(Path.Combine(app.WorkspacePath, "deploy.ps1"), string.Join("\r\n", lines), new UTF8Encoding(true));
    }

    private static void Until(Func<bool> holds, string otherwise) =>
        Assert.True(Retry.WhileFalse(holds, TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(150), ignoreException: true).Result, otherwise);

    private static bool Shows(DrivenApp app, string automationId) =>
        app.Window.FindFirstDescendant(cf => cf.ByAutomationId(automationId)) is { IsOffscreen: false };

    private static bool TheMessageShows(DrivenApp app) =>
        app.Window.FindFirstDescendant(cf => cf.ByAutomationId("taskTitle")) is { IsOffscreen: false } title
        && title.Name == Full["message"]!["title"]!.ToString();

    private static void DeployAndBeRefused(DrivenApp app)
    {
        var deploy = app.Find("deployButton", "the Deploy button");
        Until(() => deploy.IsEnabled, "Deploy never became available");
        app.ClickMiddleOf(deploy);
        Assert.True(app.WaitAnsweringDialogs(() => TheMessageShows(app), TimeSpan.FromMinutes(2)), "the message never showed." + app.AnsweredSoFar);
    }

    private static AutomationElement? DialogTitled(DrivenApp app, string title) =>
        app.OpenDialog() is { } dialog && dialog.Name == title ? dialog : null;

    private static AutomationElement WaitForDialog(DrivenApp app, string title) =>
        Retry.WhileNull(() => DialogTitled(app, title), TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(150), ignoreException: true).Result
        ?? throw new Xunit.Sdk.XunitException($"\"{title}\" never opened; the dialog on screen: {app.OpenDialog()?.Name ?? "none"}");

    private static AutomationElement TheList(DrivenApp app) => WaitForDialog(app, Full["list"]!["title"]!.ToString());

    private static AutomationElement TheQuestion(DrivenApp app) =>
        WaitForDialog(app, Full["confirmation"]!["title"]!.ToString().Replace("{course}", Code).Replace("{section}", "1"));

    private static AutomationElement Part(AutomationElement dialog, string automationId) =>
        dialog.FindFirstDescendant(cf => cf.ByAutomationId(automationId))
        ?? throw new Xunit.Sdk.XunitException($"the dialog has no {automationId}");

    private static void Press(DrivenApp app, VirtualKeyShort key)
    {
        CopyAPageEscapeUiTests.Front(app);
        Keyboard.Type(key);
    }

    private static bool IsChosen(AutomationElement dialog, int row) =>
        Part(dialog, $"oldWebsitesRow{row}").Patterns.SelectionItem.Pattern.IsSelected.Value;

    // MARK: - Functions: the tests

    [UiFact]
    public void AnOldWebsiteIsChosenAskedAboutAndDeleted_AndTheMessageStays()
    {
        using var app = Launch(withOldWebsites: true);
        app.SelectSection(Code, 1);
        StandInForTheLaunchers(app);
        DeployAndBeRefused(app);

        // ---- The message: its words, no outcome beside the title, the three buttons in order.
        JsonNode message = Full["message"]!;
        Assert.Equal(Refusal["expect"]!.ToString(), app.Find("failureExplanation", "the message's paragraphs").Name.Replace("\r\n", "\n").Replace('\r', '\n'));
        Assert.False(Shows(app, "taskPhaseLabel"), "an outcome stands beside the title");
        var open = app.Find("openCloudflareButton", "Open Cloudflare");
        var delete = app.Find("deleteAnOldWebsiteButton", "Delete an Old Website…");
        var done = app.Find("fullAccountDoneButton", "Done");
        Assert.Equal(new[] { message["openCloudflareButton"]!.ToString(), message["deleteAnOldWebsiteButton"]!.ToString(), message["doneButton"]!.ToString() },
                     new[] { open.Name, delete.Name, done.Name });
        Assert.True(open.BoundingRectangle.Right <= delete.BoundingRectangle.Left && delete.BoundingRectangle.Right <= done.BoundingRectangle.Left,
                    "the buttons are not in the contract's order");
        Until(() => delete.IsEnabled, "Delete an Old Website… stayed greyed though there are two");

        // ---- The list: greyed until a row is chosen, by keyboard.
        app.ClickMiddleOf(delete);
        var list = TheList(app);
        Assert.Equal(Full["list"]!["question"]!.ToString(), Part(list, "oldWebsitesQuestion").Name);
        Assert.Equal($"{Code} Section 1, {First}.pages.dev, 27 Aug 2025", Part(list, "oldWebsitesRow0").Name);
        Assert.Equal($"{Code} Section 1, {Second}.pages.dev, 25 Aug 2026", Part(list, "oldWebsitesRow1").Name);
        Assert.False(IsChosen(list, 0) || IsChosen(list, 1), "a row was chosen when the list opened");
        Assert.False(Part(list, "PrimaryButton").IsEnabled, "Delete Website could be pressed with no row chosen");
        CopyAPageEscapeUiTests.Front(app);
        Keyboard.Type(VirtualKeyShort.DOWN);
        Keyboard.Type(VirtualKeyShort.HOME);
        Until(() => IsChosen(list, 0), "the keyboard chose no row");
        Until(() => Part(list, "PrimaryButton").IsEnabled, "Delete Website stayed greyed with a row chosen");
        Press(app, VirtualKeyShort.RETURN);

        // ---- The question: Return deletes nothing. The focus starts on Cancel, as in every question of the app.
        var question = TheQuestion(app);
        Assert.Equal(Full["confirmation"]!["message"]!.ToString(), Part(question, "deleteOldWebsiteQuestionMessage").Name);
        Assert.Contains($"{First}.pages.dev", Part(question, "deleteOldWebsiteQuestionRow0").Name);
        QuestionDialogKeysUiTests.AssertTheFocusStartsOnCancel(question, "the question");
        Press(app, VirtualKeyShort.RETURN);
        list = TheList(app);
        Assert.Equal(0, TimesAsked);
        Assert.True(IsChosen(list, 0), "the row was let go of");

        // ---- A website that was not deleted: the list again, the row still there and chosen, nothing else.
        app.ClickMiddleOf(Part(list, "PrimaryButton"));
        app.ClickMiddleOf(Part(TheQuestion(app), "PrimaryButton"));
        Until(() => TimesAsked == 1, "Delete Website asked nobody");
        list = TheList(app);
        Assert.Contains(First, Part(list, "oldWebsitesRow0").Name);
        Assert.True(IsChosen(list, 0), "the row was let go of after a delete that failed");
        string courses = Path.Combine(app.WorkspacePath, "courses");
        Assert.True(File.Exists(Record(courses, FirstRecord)));

        // ---- Deleted: its record is gone, the message is still there, and Deploy is the teacher's.
        File.WriteAllText(_answers, "deleted");
        app.ClickMiddleOf(Part(list, "PrimaryButton"));
        app.ClickMiddleOf(Part(TheQuestion(app), "PrimaryButton"));
        Until(() => !File.Exists(Record(courses, FirstRecord)) && app.OpenDialog() is null, "the website was not deleted, or something more was shown");
        Assert.Equal(2, TimesAsked);
        Assert.True(TheMessageShows(app), "the message went with the website");
        Assert.True(app.Find("deployButton", "the Deploy button").IsEnabled, "Deploy cannot be pressed again");

        // ---- The last one: gone from the list, and the button greyed.
        Until(() => delete.IsEnabled, "Delete an Old Website… stayed greyed though one is left");
        app.ClickMiddleOf(delete);
        list = TheList(app);
        Assert.Contains(Second, Part(list, "oldWebsitesRow0").Name);
        Assert.Null(list.FindFirstDescendant(cf => cf.ByAutomationId("oldWebsitesRow1")));
        app.ClickMiddleOf(Part(list, "oldWebsitesRow0"));
        Until(() => Part(list, "PrimaryButton").IsEnabled, "a clicked row was not chosen");
        app.ClickMiddleOf(Part(list, "PrimaryButton"));
        app.ClickMiddleOf(Part(TheQuestion(app), "PrimaryButton"));
        Until(() => !File.Exists(Record(courses, SecondRecord)) && app.OpenDialog() is null, "the last website was not deleted");
        Assert.Equal(3, TimesAsked);
        Assert.False(delete.IsEnabled, "Delete an Old Website… could be pressed with none left");
    }

    [UiFact]
    public void WithNoOldWebsiteTheButtonIsGreyed_AndDoneTakesTheMessageAwayUntilTheNextDeploy()
    {
        using var app = Launch(withOldWebsites: false);
        app.SelectSection(Code, 1);
        StandInForTheLaunchers(app);
        DeployAndBeRefused(app);
        Assert.False(app.Find("deleteAnOldWebsiteButton", "Delete an Old Website…").IsEnabled, "there is nothing to delete");

        // Written to a file in a test's run, never opened.
        app.ClickMiddleOf(app.Find("openCloudflareButton", "Open Cloudflare"));
        string opened = Path.Combine(app.StateDirectory, "links-opened.txt");
        Until(() => File.ReadAllText(opened).Trim() == Full["message"]!["openCloudflareAddress"]!.ToString(), "Open Cloudflare opened something else, or nothing");
        Assert.True(TheMessageShows(app), "Open Cloudflare took the message away");

        app.ClickMiddleOf(app.Find("fullAccountDoneButton", "Done"));
        Until(() => !Shows(app, "taskTitle") && !Shows(app, "fullAccountDoneButton"), "Done left the message up");
        DeployAndBeRefused(app);
        Assert.Equal(0, TimesAsked);
    }
}
