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
    /// a course that deploys to Cloudflare shows the ID it now has.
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
        var shown = app.Find("cloudflareAccountValue", "the course's read-only Account ID");
        Assert.Equal(AnId, shown.Name);
        app.AssertAbsent("cloudflareAccountField", "a field for the Account ID in the course's settings");
    }

    /// <summary>
    /// The wizard with no Account ID (#739, the mac's #668): Cloudflare Pages
    /// is ALREADY chosen, and the missing ID is a warning, not a refusal — the
    /// contract's sentence, then accountIDCanWait, then the 25 MB note, as ONE
    /// block beside Open Settings…, with Create available. Open Settings… raises
    /// Settings on Deploying WHILE the wizard stays open; an ID that cannot be
    /// one, typed there, refuses Create and loses "it can wait"; a valid one
    /// leaves only the 25 MB note, and Create available again.
    /// </summary>
    [UiFact]
    public void TheWizardLetsAMissingIdWaitAndFollowsTheIdTypedInSettings()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        NewCourseWizardUiTests.OpenWizard(app);
        NewCourseWizardUiTests.PutCodeIn(app, "MFM2P");
        DeployPicker.AssertChosen(app, PublishingDestinations.NewCourseDefault);

        var create = app.Find("PrimaryButton", "the wizard's Create button");
        string noId = CourseConfiguration.CloudflareAccountProblem("")!;
        string waiting = noId + " " + PublishingDestinations.AccountIdCanWait + " " + PublishingDestinations.CloudflareSizeNote;
        string lastSeen = "";
        Assert.True(Retry.WhileFalse(() => (lastSeen = app.FindOrNull("cloudflareAccountProblem", TimeSpan.FromSeconds(1))?.Name ?? "") == waiting,
                                     TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result,
                    $"the wizard never said \"{waiting}\" as one block; it said \"{lastSeen}\"");
        Assert.True(Retry.WhileFalse(() => create.IsEnabled, TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result,
                    "Create was refused over a MISSING Account ID, which may wait until the first deploy");
        Assert.Equal(DeployingSettings.ShownWhenEmpty, app.Find("cloudflareAccountValue", "the wizard's Account ID").Name);
        Assert.Equal(PublishingDestinations.CloudflareCaption, app.Find("cloudflareCaption", "the Cloudflare caption").Name);

        app.Find("cloudflareAccountOpenSettings", "Open Settings…").AsButton().Invoke();
        var settings = app.FindTopLevel("settingsWindow", "the Settings window");
        var deploying = settings.FindFirstDescendant(cf => cf.ByAutomationId("settingsDeploying"))!;
        Assert.True(Retry.WhileFalse(() => deploying.Patterns.SelectionItem.Pattern.IsSelected.Value,
                                     TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result,
                    "Open Settings… did not open on Deploying");
        Assert.NotNull(app.FindOrNull("newCourseDialog"));

        // Something saved, and wrong: Create is refused, and nothing says it can wait.
        Field(settings).Patterns.Value.Pattern.SetValue("abc");
        string wrong = CourseConfiguration.CloudflareAccountProblem("abc")!;
        Assert.True(Retry.WhileFalse(() => !create.IsEnabled, TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result,
                    "an ID that cannot be one left Create available");
        Assert.True(Retry.WhileFalse(() => (lastSeen = app.FindOrNull("cloudflareAccountProblem", TimeSpan.FromSeconds(1))?.Name ?? "")
                                               == wrong + " " + PublishingDestinations.CloudflareSizeNote,
                                     TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result,
                    $"the wizard did not say \"{wrong}\" before the 25 MB note, without \"it can wait\"; it said \"{lastSeen}\"");

        Field(settings).Patterns.Value.Pattern.SetValue(AnId);
        Assert.True(Retry.WhileFalse(() => create.IsEnabled, TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result,
                    "a valid ID typed in Settings never enabled Create");
        Assert.Equal(AnId, app.Find("cloudflareAccountValue", "the wizard's Account ID").Name);
        Assert.Equal(PublishingDestinations.CloudflareSizeNote, app.Find("cloudflareSizeNote", "the 25 MB note, alone").Name);
        Assert.NotNull(app.FindOrNull("newCourseDialog"));

        settings.AsWindow().Close();
        MenuBar.CloseDialog(app);   // the wizard's Cancel: nothing is created
        Thread.Sleep(1000);
    }

    /// <summary>
    /// Course Settings shows an ID typed in Settings with the course's page
    /// still open, and the ID is NOT a change to the course: nothing is
    /// written for it (3A's implementation review, L3).
    /// </summary>
    [UiFact]
    public void CourseSettingsShowsTheIdTypedInSettingsAndWritesNothingForIt()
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
        Assert.True(Retry.WhileFalse(() => app.Find("cloudflareAccountValue", "the course's Account ID").Name == AnId, TimeSpan.FromSeconds(10)).Result,
                    "the course's page never showed the ID");
        settings.AsWindow().Close();
        Assert.Equal(written, File.ReadAllText(path));
    }
}

/// <summary>
/// Help ▸ Plantoir Help (#491): the support page, in the browser — which a
/// redirected run records in <c>links-opened.txt</c> instead of opening — and
/// the trail line.
/// </summary>
[Collection("drives the real app")]
public class PlantoirHelpUiTests
{
    [UiFact]
    public void PlantoirHelpOpensTheSupportPage()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);

        EndToEnd.PressMenuBarItem(app, "Help", "helpPlantoirHelp");

        string opened = Path.Combine(app.StateDirectory, "links-opened.txt");
        Assert.True(Retry.WhileFalse(() => File.Exists(opened) && File.ReadAllText(opened).Contains(PlantoirHelp.SupportPage),
                                     TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result,
                    "Plantoir Help opened no page (links-opened.txt never named the support page)");
        Assert.True(Retry.WhileFalse(() => MenuBar.Trail(app).Contains(PlantoirHelp.TrailLine),
                                     TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result,
                    $"the trail never said \"{PlantoirHelp.TrailLine}\"");
    }

    /// <summary>Help ▸ Publishing and Deploying asks for Help's own page (#991), recorded and not opened, and puts up no dialog.</summary>
    [UiFact]
    public void PublishingAndDeployingOpensHelpsPage()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);

        EndToEnd.PressMenuBarItem(app, "Help", "helpPublishingAndDeploying");

        string opened = Path.Combine(app.StateDirectory, "links-opened.txt");
        Assert.True(Retry.WhileFalse(() => File.Exists(opened) && File.ReadAllText(opened).Contains("https://plantoir.app/help/publish-and-deploy.html"),
                                     TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result,
                    "Publishing and Deploying opened no page (links-opened.txt never named Help's page)");
        Assert.Single(File.ReadAllLines(opened), line => line.Trim().Length > 0);
        Assert.Null(app.OpenDialog());
    }
}
