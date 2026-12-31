using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// The destination picker, by destination rather than by position: the order
/// is the contract's (<c>publishingDestinations.pickerOrder</c>, #739), so a
/// test that selected "index 1" meant Cloudflare before #739 and Netlify after.
/// </summary>
internal static class DeployPicker
{
    private static int IndexOf(string type)
    {
        int index = PublishingDestinations.PickerOrder.ToList().IndexOf(type);
        if (index < 0) throw new Xunit.Sdk.XunitException($"the picker offers no {type}");
        return index;
    }

    private static ComboBox Picker(DrivenApp app) => app.Find("deployTargetPicker", "Deploy to").AsComboBox();

    /// <summary>
    /// The picker's list, opened, once it holds every destination. FlaUI opens
    /// the list and reads it 100 ms later; WinUI may not have made its rows by
    /// then, so a first look can find none.
    /// </summary>
    private static ComboBoxItem Offered(DrivenApp app, string type)
    {
        ComboBoxItem[] items = [];
        int expected = PublishingDestinations.PickerOrder.Count;
        Assert.True(Retry.WhileFalse(() => (items = Picker(app).Items).Length == expected,
                                     DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result,
                    $"the picker's open list offered {items.Length} destinations, not {expected}");
        return items[IndexOf(type)];
    }

    public static void Choose(DrivenApp app, string type) => Offered(app, type).Select();

    public static void AssertChosen(DrivenApp app, string type)
    {
        string wanted = Offered(app, type).Name;
        Picker(app).Collapse();
        Assert.False(string.IsNullOrEmpty(wanted), $"the picker's row for {type} has no name");
        Assert.True(Retry.WhileFalse(() => Picker(app).SelectedItem?.Name == wanted,
                                     DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result,
                    $"the picker did not have {type} chosen");
    }
}

/// <summary>
/// #739 (the mac's #668) through the real window: what a teacher is told while
/// choosing where a course deploys, and the banner and greyed Deploy of a
/// course with no account (#1129).
/// Every sentence is read from <c>contracts/app-rules.json</c> →
/// <c>publishingDestinations</c>; the rules behind them are run case by case in
/// <c>PublishingDestinationsContractTests</c>, so this proves only what a unit
/// test cannot see: that the words are RENDERED where the teacher reads them,
/// and that the buttons are there and go where they say.
/// </summary>
/// <remarks>
/// Nothing here deploys or schedules anything: Deploy is greyed, and Schedule a deploy is
/// cancelled. This run's settings hold no Account ID (<c>--state-dir</c>);
/// run it where no token is saved.
/// </remarks>
[Collection("drives the real app")]
public class PublishingDestinationsUiTests
{
    private const string CloudflareCode = "UICFDEF";
    private const string NoFolderCode = "UIFOLDR";
    private const string OldCode = "UIOLDNL";

    private static JsonNode Block => EndToEnd.Contract("app-rules.json")["publishingDestinations"]!;
    private static string Sentence(string key) => Block["sentences"]![key]!.ToString();

    private static void ThreeCourses(string coursesDir)
    {
        EndToEnd.WriteCourse(coursesDir, CloudflareCode, "Deploys to Cloudflare", new[] { "Concepts" },
                             config => config["deploy_target"] = "cloudflare_pages");
        // A folder with no folder chosen, then Cloudflare: refused for the folder first.
        EndToEnd.WriteCourse(coursesDir, NoFolderCode, "A folder not chosen", new[] { "Concepts" }, config =>
        {
            config["deploy_target"] = "local_folder";
            config["additional_deploy_targets"] = new JsonArray(new JsonObject { ["type"] = "cloudflare_pages" });
        });
        // Made before #668, or by setup.ps1 long ago: no deploy_target at all.
        EndToEnd.WriteCourse(coursesDir, OldCode, "Older than the other destinations", new[] { "Concepts" });
    }

    /// <summary>
    /// With no Account ID, Deploy is greyed and a banner says what is needed;
    /// Open Settings… opens Settings on Deploying, and no dialog opens (#1129).
    /// With no token saved either, the banner asks for both.
    /// </summary>
    [UiFact]
    public void AMissingAccountGreysDeployAndTheBannerOpensSettings()
    {
        using var app = new DrivenApp(ThreeCourses);
        app.SelectSection(CloudflareCode, 1);
        // Until the token store has answered, the banner asks for the Account ID alone.
        string title = EndToEnd.Contract("shared-rules.json")["deployTokens"]!["deployGreyed"]!["banners"]!["accountAndTokenMissing"]![0]!.ToString();
        string said = "";
        Assert.True(Retry.WhileFalse(() =>
        {
            var banner = app.FindOrNull("deployAccountNeedNotice", TimeSpan.FromSeconds(1));
            said = banner is null ? "nothing" : string.Join(" | ", DrivenApp.TextsUnder(banner));
            return said.Contains(title);
        }, TimeSpan.FromSeconds(60), TimeSpan.FromMilliseconds(250)).Result, $"the banner never said \"{title}\"; it said {said}");
        Assert.False(app.Find("deployButton", "the Deploy button").IsEnabled);

        app.Find("deployAccountOpenSettings", "Open Settings…").AsButton().Invoke();
        var settings = app.FindTopLevel("settingsWindow", "the Settings window");
        var deploying = settings.FindFirstDescendant(cf => cf.ByAutomationId("settingsDeploying"))!;
        Assert.True(Retry.WhileFalse(() => deploying.Patterns.SelectionItem.Pattern.IsSelected.Value,
                                     DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result,
                    "Open Settings… did not open on Deploying");
        Assert.Null(app.OpenDialog());
        settings.AsWindow().Close();
        DrivenApp.Until(() => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("settingsWindow")) is null, "the Settings window would not close");
    }

    /// <summary>
    /// A course whose folder was never chosen: Deploy is greyed for the folder
    /// (#986), so nothing is refused and nothing is on the trail for the ID.
    /// </summary>
    [UiFact]
    public void AFolderNeverChosenGreysDeploy()
    {
        using var app = new DrivenApp(ThreeCourses);
        app.SelectSection(NoFolderCode, 1);
        var deploy = app.Find("deployButton", "the Deploy button");
        Assert.True(Retry.WhileFalse(() => !deploy.IsEnabled, DrivenApp.LongEnough).Result, "Deploy is offered with no folder chosen");
        Assert.Equal(CourseSettingsWording.DeployFolderGone, deploy.HelpText);
        Assert.DoesNotContain("deploy refused: ", MenuBar.Trail(app));
    }

    /// <summary>
    /// The sentences where a teacher reads them: the new-course dialog's
    /// caption over Deploying and the Cloudflare caption on the default; Netlify
    /// chosen shows <c>netlifyNote</c> and no Cloudflare caption; and Netlify as
    /// an additional destination beside Cloudflare shows the note under its
    /// switch (<c>netlifyNoteCases</c>, "Netlify switched on as an additional
    /// destination"). The wizard is cancelled; nothing is created.
    /// </summary>
    [UiFact]
    public void TheNewCourseDialogSaysWhatTheContractSaysWhereItSaysIt()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        NewCourseWizardUiTests.OpenWizard(app);
        NewCourseWizardUiTests.PutCodeIn(app, "MFM2P");

        Assert.Equal(Sentence("wizardCaption"), app.Find("wizardDeployingCaption", "the caption over Deploying").Name);
        DeployPicker.AssertChosen(app, Block["newCourseDefault"]!.ToString());
        Assert.Equal(Sentence("cloudflareCaption"), app.Find("cloudflareCaption", "the Cloudflare caption").Name);
        app.AssertAbsent("netlifyNote", "Netlify's note with Cloudflare chosen");

        // Netlify as an additional destination: its note, under its switch.
        var netlifySwitch = app.Find("additionalDeployTarget-netlify", "Also deploy to Netlify").AsToggleButton();
        netlifySwitch.Toggle();
        Assert.Equal(Sentence("netlifyNote"), app.Find("additionalNetlifyNote", "Netlify's note under its switch").Name);
        netlifySwitch.Toggle();
        app.AssertAbsent("additionalNetlifyNote", "Netlify's note after its switch was turned off");

        DeployPicker.Choose(app, "netlify");
        Assert.Equal(Sentence("netlifyNote"), app.Find("netlifyNote", "Netlify's note").Name);
        app.AssertAbsent("cloudflareCaption", "the Cloudflare caption with Netlify chosen");

        MenuBar.CloseDialog(app);   // Cancel: nothing is created
    }

    /// <summary>
    /// A course whose file names no destination deploys to Netlify, and its
    /// Course Settings says so with Netlify's note (<c>netlifyNoteCases</c>, "No
    /// destination saved at all") — and its Schedule a deploy carries
    /// <c>netlifyScheduleNote</c>, which a Cloudflare course's does not. Both
    /// sheets are cancelled; nothing is scheduled.
    /// </summary>
    [UiFact]
    public void ACourseWithNoDestinationSavedGetsNetlifysNoteInSettingsAndScheduling()
    {
        using var app = new DrivenApp(ThreeCourses);
        app.SelectCourse(OldCode);
        DeployPicker.AssertChosen(app, Block["whenTheKeyIsAbsent"]!.ToString());
        Assert.Equal(Sentence("netlifyNote"), app.Find("netlifyNote", "Netlify's note in Course Settings").Name);

        app.SelectSection(OldCode, 1);
        EndToEnd.PressMenuBarItem(app, "Section", "sectionScheduleDeploy");
        var schedule = MenuBar.Dialog(app, "Section > Schedule Deploy…");
        Assert.Contains(Sentence("netlifyScheduleNote"), DrivenApp.TextsUnder(schedule));
        MenuBar.CloseDialog(app);

        app.SelectSection(CloudflareCode, 1);
        EndToEnd.PressMenuBarItem(app, "Section", "sectionScheduleDeploy");
        schedule = MenuBar.Dialog(app, "Section > Schedule Deploy… on a Cloudflare course");
        Assert.DoesNotContain(Sentence("netlifyScheduleNote"), DrivenApp.TextsUnder(schedule));
        MenuBar.CloseDialog(app);
    }
}
