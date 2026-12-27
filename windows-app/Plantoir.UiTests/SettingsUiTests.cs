using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// #491 through the real windows: File ▸ Settings… is ONE window of its own,
/// its Deploying section is the only place the Cloudflare Account ID is
/// typed, and a course and the new-course wizard show it read-only — live, and
/// with Open Settings… raising the window while the wizard stays open (the
/// reason Settings is a window and not a dialog).
/// </summary>
[Collection("drives the real app")]
public class SettingsUiTests
{
    private const string Code = "UICFLARE";
    private const string AnId = "0123456789abcdef0123456789abcdef";

    private static void ACloudflareCourse(string coursesDir) =>
        EndToEnd.WriteCourse(coursesDir, Code, "Deploys to Cloudflare", new[] { "Concepts" },
                             config => config["deploy_target"] = "cloudflare_pages");

    /// <summary>Choose a section of the Settings window, by its navigation item, and wait until it says so.</summary>
    internal static void ChooseSection(AutomationElement settings, string itemId)
    {
        var item = Retry.WhileNull(() => settings.FindFirstDescendant(cf => cf.ByAutomationId(itemId)),
                                   TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result
                   ?? throw new Xunit.Sdk.XunitException($"the Settings window has no {itemId}");
        if (item.Patterns.SelectionItem.IsSupported) item.Patterns.SelectionItem.Pattern.Select();
        else item.Patterns.Invoke.Pattern.Invoke();
        Assert.True(Retry.WhileFalse(() => item.Patterns.SelectionItem.Pattern.IsSelected.Value,
                                     TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result,
                    $"{itemId} never became the chosen section");
    }

    private static AutomationElement Field(AutomationElement settings) =>
        Retry.WhileNull(() => settings.FindFirstDescendant(cf => cf.ByAutomationId("cloudflareAccountField")),
                        TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result
        ?? throw new Xunit.Sdk.XunitException("the Deploying section has no Account ID field");

    private static string SettingsFile(DrivenApp app)
    {
        string path = Path.Combine(app.StateDirectory, "settings.json");
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return new StreamReader(stream).ReadToEnd();
        }
        catch (IOException) { return ""; }
    }

    /// <summary>
    /// Typed in Settings ▸ Deploying: saved to this run's settings when the
    /// teacher moves on (#899 Win-33), with one trail line — the mac's line, never the ID — and
    /// a course that deploys to Cloudflare shows whether its account is set up,
    /// never the ID. Run where no Cloudflare token is saved.
    /// </summary>
    [UiFact]
    public void TheAccountIdIsEditedInSettingsAndShownInTheCourse()
    {
        using var app = new DrivenApp(ACloudflareCourse);

        EndToEnd.PressMenuBarItem(app, "File", "fileSettings");
        var settings = app.FindTopLevel("settingsWindow", "the Settings window");
        Assert.Equal("Settings", settings.Name);
        ChooseSection(settings, "settingsDeploying");

        Field(settings).Patterns.Value.Pattern.SetValue(AnId);
        Assert.True(Retry.WhileFalse(() => Field(settings).Patterns.Value.Pattern.Value.ValueOrDefault == AnId,
                                     TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result,
                    "the box never took the Account ID");

        // Moving to another section is leaving the field: the ID is stored, and the line written, then.
        ChooseSection(settings, "settingsAssistant");
        Assert.True(Retry.WhileFalse(() => SettingsFile(app).Contains(AnId),
                                     TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result,
                    "the Account ID typed in Settings never reached this run's settings.json");
        const string line = "Settings ▸ Deploying — the Cloudflare Account ID was changed";
        Assert.True(Retry.WhileFalse(() => MenuBar.Trail(app).Split('\n').Any(entry => entry.TrimEnd('\r').EndsWith(line)),
                                     TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result,
                    $"the trail never said \"{line}\"");
        Assert.DoesNotContain(AnId, MenuBar.Trail(app));

        settings.AsWindow().Close();
        Assert.True(Retry.WhileFalse(() =>
        {
            try { return app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("settingsWindow")) is null; }
            catch { return false; }
        }, TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(250)).Result, "the Settings window would not close");

        app.SelectCourse(Code);
        Assert.Equal(DeployAccountWording.RowNotSetUp, app.Find("cloudflareAccountValue", "the course's Account row").Name);
        app.AssertAbsent("cloudflareAccountField", "a field for the Account ID in the course's settings");
    }

    /// <summary>
    /// The new-course window says nothing about an account and holds Create
    /// back for none (#1129): Cloudflare Pages is chosen, no ID is saved.
    /// </summary>
    [UiFact]
    public void TheWizardShowsNoAccountAndLetsCreateGoOn()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        NewCourseWizardUiTests.OpenWizard(app);
        NewCourseWizardUiTests.PutCodeIn(app, "MFM2P");
        DeployPicker.AssertChosen(app, PublishingDestinations.NewCourseDefault);

        var create = app.Find("PrimaryButton", "the wizard's Create button");
        Assert.True(Retry.WhileFalse(() => create.IsEnabled, TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result,
                    "Create was held back for an Account ID");
        Assert.Equal(PublishingDestinations.CloudflareSizeNote, app.Find("cloudflareSizeNote", "the 25 MB note").Name);
        app.AssertAbsent("cloudflareAccountValue", "an account in the new-course window");
        MenuBar.CloseDialog(app);   // Cancel: nothing is created
        Thread.Sleep(1000);
    }

    /// <summary>
    /// Course Settings' Account row opens Settings with the course's page
    /// still open, and an ID typed there is NOT a change to the course: nothing is
    /// written for it (3A's implementation review, L3).
    /// </summary>
    [UiFact]
    public void AnIdTypedInSettingsWritesNothingToTheCourse()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBothAndAClub);
        string path = Path.Combine(app.WorkspacePath, "courses", CourseFixtures.NeverAsked, "course_config.json");
        app.SelectCourse(CourseFixtures.NeverAsked);
        DeployPicker.Choose(app, "cloudflare_pages");   // no ID on this PC: written all the same
        Assert.True(Retry.WhileFalse(() => MenuBar.Trail(app).Contains("changed: deploy_target"), TimeSpan.FromSeconds(10)).Result,
                    "moving to Cloudflare Pages was not written");
        string written = File.ReadAllText(path);

        app.Find("cloudflareAccountOpenSettings", "Open Settings…").AsButton().Invoke();
        var settings = app.FindTopLevel("settingsWindow", "the Settings window");
        Field(settings).Patterns.Value.Pattern.SetValue(AnId);
        Assert.True(Retry.WhileFalse(() => Field(settings).Patterns.Value.Pattern.Value.ValueOrDefault == AnId, TimeSpan.FromSeconds(10)).Result, "the box never took the Account ID");
        ChooseSection(settings, "settingsAssistant");   // leaving the field is what stores it (#899 Win-33)
        Assert.True(Retry.WhileFalse(() => SettingsFile(app).Contains(AnId), TimeSpan.FromSeconds(10)).Result, "the ID was never saved");
        Assert.Equal(DeployAccountWording.RowNotSetUp, app.Find("cloudflareAccountValue", "the course's Account row").Name);
        settings.AsWindow().Close();
        Assert.Equal(written, File.ReadAllText(path));
    }
}

/// <summary>
/// Help ▸ Plantoir Help (#886): Plantoir's own Help, in one window of the app,
/// from the files installed with it. <c>helpBack</c>'s status says which page
/// the window is on, in a test run only.
/// </summary>
[Collection("drives the real app")]
public class PlantoirHelpUiTests
{
    // MARK: - Functions

    private static AutomationElement Part(AutomationElement help, string id) =>
        Retry.WhileNull(() => help.FindFirstDescendant(cf => cf.ByAutomationId(id)), TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result
        ?? throw new Xunit.Sdk.XunitException($"the Help window has no {id}");

    internal static void IsAt(AutomationElement help, string ending)
    {
        string at = "";
        Assert.True(Retry.WhileFalse(() => (at = Part(help, "helpBack").Properties.ItemStatus.ValueOrDefault ?? "").EndsWith(ending, StringComparison.Ordinal),
                                     TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(200)).Result,
                    $"Help is at \"{at}\", not at {ending}");
    }

    private static void SaysOnTheTrail(DrivenApp app, string line) =>
        Assert.True(Retry.WhileFalse(() => MenuBar.Trail(app).Contains(line), TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result,
                    $"the trail never said \"{line}\"");

    /// <summary>The contents page, a search, Back and Forward; no browser is asked for anything.</summary>
    [UiFact]
    public void PlantoirHelpOpensItsOwnWindowAndSearches()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);

        EndToEnd.PressMenuBarItem(app, "Help", "helpPlantoirHelp");
        AutomationElement help = app.FindTopLevel("helpSearch", "the Help window");
        Assert.Equal(PlantoirHelp.Title, help.Name);
        IsAt(help, "/Help/index.html");
        Assert.False(Part(help, "helpBack").IsEnabled);
        Assert.False(Part(help, "helpForward").IsEnabled);
        WindowPicture.IfAsked(help, "help-contents");
        SaysOnTheTrail(app, PlantoirHelp.TrailLineFor(PlantoirHelp.ContentsId));

        AutomationElement field = Part(help, "helpSearch").FindFirstDescendant(cf => cf.ByControlType(ControlType.Edit))
                                  ?? throw new Xunit.Sdk.XunitException("the search box has no field");
        app.BringToFront(help);
        field.Focus();
        field.Patterns.Value.Pattern.SetValue("snow day");
        FlaUI.Core.Input.Keyboard.Type(FlaUI.Core.WindowsAPI.VirtualKeyShort.RETURN);
        IsAt(help, "/Help/index.html?q=snow%20day");
        WindowPicture.IfAsked(help, "help-search");

        Part(help, "helpBack").AsButton().Invoke();
        IsAt(help, "/Help/index.html");
        Part(help, "helpForward").AsButton().Invoke();
        IsAt(help, "?q=snow%20day");
        Assert.False(File.Exists(Path.Combine(app.StateDirectory, "links-opened.txt")), "Help asked for the browser");
    }

    /// <summary>Help ▸ Publishing and Deploying shows Help's own page (#991) in the window already open, and puts up no dialog.</summary>
    [UiFact]
    public void PublishingAndDeployingOpensHelpsPageInTheSameWindow()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);

        EndToEnd.PressMenuBarItem(app, "Help", "helpPlantoirHelp");
        IsAt(app.FindTopLevel("helpSearch", "the Help window"), "/Help/index.html");
        app.BringToFront();
        EndToEnd.PressMenuBarItem(app, "Help", "helpPublishingAndDeploying");

        IsAt(app.FindTopLevel("helpSearch", "the Help window"), "/Help/publish-and-deploy.html");
        Assert.Single(app.Desktop.FindAllChildren(cf => cf.ByProcessId(app.ProcessId)), top => top.Name == PlantoirHelp.Title);
        SaysOnTheTrail(app, PlantoirHelp.TrailLineFor(PlantoirHelp.PublishingAndDeployingPageId));
        Assert.Null(app.OpenDialog());
    }
}
