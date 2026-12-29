using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Plantoir.Core.Scripting;

namespace Plantoir.UiTests;

/// <summary>
/// #669 through the real windows: Settings ▸ Deploying's "Add your GitHub
/// token", with Settings as small as it goes. The box is in reach above the
/// buttons, and Save is grey until something is pasted. Nothing is saved: the
/// window is cancelled. Run it where no GitHub token is saved.
/// </summary>
[Collection("drives the real app")]
public sealed class GitHubTokenWindowUiTests
{
    private static readonly TimeSpan Patience = DrivenApp.LongEnough;

    private static bool Comes(Func<bool> what) => Retry.WhileFalse(what, Patience, TimeSpan.FromMilliseconds(150)).Result;

    private static AutomationElement Part(AutomationElement within, string automationId) =>
        Retry.WhileNull(() => within.FindFirstDescendant(cf => cf.ByAutomationId(automationId)), Patience).Result
        ?? throw new Xunit.Sdk.XunitException($"there is no {automationId}");

    [UiFact]
    public void TheBoxIsInReachAndSaveWaitsForAPaste()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        EndToEnd.PressMenuBarItem(app, "File", "fileSettings");
        var settings = app.FindTopLevel("settingsWindow", "the Settings window");
        SettingsUiTests.ChooseSection(settings, "settingsDeploying");
        settings.Patterns.Transform.Pattern.Resize(400, 400);   // less than the smallest: it is given its smallest
        WindowMinimumUiTests.Settle(settings.AsWindow());

        // Shown once the token store has answered that there is none.
        Part(settings, "githubAddTokenButton").AsButton().Invoke();
        var box = Part(settings, "githubTokenField");
        var save = Part(settings, "PrimaryButton");
        var cancel = Part(settings, "CloseButton");
        string title = CredentialRequests.GitHubToken.Title;
        Assert.True(Comes(() => DrivenApp.TextsUnder(settings).Contains(title)), $"the window is not titled \"{title}\"");
        Assert.True(Comes(() => !box.IsOffscreen && box.BoundingRectangle.Height > 0
                                && box.BoundingRectangle.Bottom <= cancel.BoundingRectangle.Top),
                    $"the box ({box.BoundingRectangle}) is not above the buttons ({cancel.BoundingRectangle})");
        Assert.False(save.IsEnabled, "Save is live before anything is pasted");

        box.Patterns.Value.Pattern.SetValue("   ");
        Assert.False(save.IsEnabled, "Save is live with only spaces in the box");
        box.Patterns.Value.Pattern.SetValue("github_pat_11EXAMPLE");
        Assert.True(Comes(() => save.IsEnabled), "Save stayed grey after a paste");

        cancel.AsButton().Invoke();
        Assert.True(Comes(() => settings.FindFirstDescendant(cf => cf.ByAutomationId("githubTokenField")) is null), "Cancel left the window up");
        Assert.True(Part(settings, "githubAddTokenButton").IsEnabled);
        Assert.DoesNotContain("github_pat_11EXAMPLE", MenuBar.Trail(app));
    }
}
