using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Plantoir.Core.Models;
using Xunit;

namespace Plantoir.UiTests;

/// <summary>
/// Help on a PC whose web view cannot be made (#886, ruling 274.1), for real:
/// Microsoft's own variable sends WebView2 to a folder with no browser in it.
/// The Help window stays, says so, and its button hands the page to the browser.
/// </summary>
[Collection("drives the real app")]
public sealed class HelpCannotBeShownUiTests : IDisposable
{
    // MARK: - Stored properties

    private const string BrowserFolder = "WEBVIEW2_BROWSER_EXECUTABLE_FOLDER";

    private readonly string _empty = Directory.CreateTempSubdirectory("plantoir-no-browser-").FullName;
    private readonly string? _before = Environment.GetEnvironmentVariable(BrowserFolder);

    // MARK: - Initializer

    public HelpCannotBeShownUiTests() => Environment.SetEnvironmentVariable(BrowserFolder, _empty);

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(BrowserFolder, _before);
        try { Directory.Delete(_empty, recursive: true); } catch (IOException) { }
    }

    // MARK: - Functions

    private static AutomationElement Part(AutomationElement help, string id) =>
        Retry.WhileNull(() => help.FindFirstDescendant(cf => cf.ByAutomationId(id)), DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result
        ?? throw new Xunit.Sdk.XunitException($"the Help window has no {id}");

    [UiFact]
    public void TheWindowStaysSaysSoAndOpensThePageInTheBrowser()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        EndToEnd.PressMenuBarItem(app, "Help", "helpPublishingAndDeploying");
        AutomationElement help = app.FindTopLevel("helpSearch", "the Help window");

        Assert.Equal(PlantoirHelp.CannotShowTitle, Part(help, "helpCannotShowTitle").Name);
        Assert.Equal(PlantoirHelp.CannotShowDescription, Part(help, "helpCannotShowDescription").Name);
        Assert.False(Part(help, "helpBack").IsEnabled);
        Assert.False(Part(help, "helpForward").IsEnabled);
        AutomationElement button = Part(help, "helpOpenInBrowser");
        Assert.Equal(PlantoirHelp.OpenInBrowser, button.Name);
        Assert.True(CannotBeShownUiTests.HasTheCircleAbove(help, Part(help, "helpCannotShowTitle")), "no red circle above the title (ruling 288.5)");
        WindowPicture.IfAsked(help, "help-cannot-be-shown");

        string page = PlantoirHelp.PublishingAndDeployingPageId;
        Assert.Contains(PlantoirHelp.CouldNotShowTrailLineFor(page), MenuBar.Trail(app));
        Assert.DoesNotContain(PlantoirHelp.TrailLineFor(page), MenuBar.Trail(app));

        button.AsButton().Invoke();
        string opened = Path.Combine(app.StateDirectory, WindowsDefaultBrowser.OpenedFileName);
        Assert.True(Retry.WhileFalse(() => File.Exists(opened), DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result, "no browser was asked");
        Assert.EndsWith($"/Help/{page}.html", File.ReadAllText(opened).TrimEnd());
        Assert.True(Retry.WhileFalse(() => MenuBar.Trail(app).Contains(PlantoirHelp.InTheBrowserTrailLineFor(page, opened: true)),
                                     DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result, "the trail does not say the browser opened it");
        Assert.NotNull(help.FindFirstDescendant(cf => cf.ByAutomationId("helpCannotShowTitle")));
    }
}

/// <summary>
/// The page asked for is not in the installed Help (#886, ruling 274.1): the
/// same words, and the trail does not say it opened. Asked for a page that is
/// there, the same window shows it.
/// </summary>
[Collection("drives the real app")]
public sealed class HelpPageMissingUiTests : IDisposable
{
    // MARK: - Stored properties

    private const string Id = PlantoirHelp.PublishingAndDeployingPageId;

    private static readonly string Page = Path.Combine(Path.GetDirectoryName(DrivenApp.ExecutablePath)!, "Help", Id + ".html");

    private readonly string _aside = Path.GetTempFileName();

    // MARK: - Initializer

    public HelpPageMissingUiTests() => File.Move(Page, _aside, overwrite: true);

    public void Dispose() => File.Move(_aside, Page, overwrite: true);

    // MARK: - Functions

    [UiFact]
    public void AMissingPageIsSaidAndTheContentsStillOpen()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        EndToEnd.PressMenuBarItem(app, "Help", "helpPublishingAndDeploying");
        AutomationElement help = app.FindTopLevel("helpSearch", "the Help window");
        AutomationElement? title = Retry.WhileNull(() => help.FindFirstDescendant(cf => cf.ByAutomationId("helpCannotShowTitle")),
                                                   DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result;
        Assert.True(title is not null, "a missing page is not said");
        Assert.Contains(PlantoirHelp.CouldNotShowTrailLineFor(Id), MenuBar.Trail(app));
        Assert.DoesNotContain(PlantoirHelp.TrailLineFor(Id), MenuBar.Trail(app));

        app.BringToFront();
        EndToEnd.PressMenuBarItem(app, "Help", "helpPlantoirHelp");
        PlantoirHelpUiTests.IsAt(help, "/Help/index.html");
        Assert.True(Retry.WhileFalse(() => MenuBar.Trail(app).Contains(PlantoirHelp.TrailLineFor(PlantoirHelp.ContentsId)),
                                     DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result, "the trail does not say the contents opened");
        Assert.Null(help.FindFirstDescendant(cf => cf.ByAutomationId("helpCannotShowTitle")));
    }
}
