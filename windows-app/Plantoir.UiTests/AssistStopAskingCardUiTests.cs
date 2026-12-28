using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Plantoir.Core.Assist;

namespace Plantoir.UiTests;

/// <summary>
/// #1220, ruling 286.1: the card "There is a setting for this" in the real
/// assistant window, its words read back and its buttons pressed. The window
/// is the staged one the website's pictures use (<c>--stage-scene
/// assistant</c>): Plantoir's real tools, and no assistant to download. The
/// run's settings hold fifteen plans already said yes to. Every wait is on a
/// condition.
/// </summary>
[Collection("drives the real app")]
public class AssistStopAskingCardUiTests
{
    // The scene opens the assistant on this course.
    private const string Code = "ENG2D";
    private static readonly TimeSpan Patience = DrivenApp.LongEnough;

    private static DrivenApp OpenTheAssistant(int plansAccepted)
    {
        string folder = "";
        // Read by the harness only once the folder below is known.
        IEnumerable<string> Arguments()
        {
            foreach (string argument in new[] { "--stage-scene", "assistant", "--theme", "light", "--folder", folder })
                yield return argument;
        }
        return new DrivenApp(
            courses => EndToEnd.WriteCourse(courses, Code, "Card Course", new[] { "Concepts" }),
            beforeLaunch: workspace =>
            {
                folder = workspace;
                string settings = Path.Combine(Path.GetDirectoryName(workspace)!, "state", "settings.json");
                File.WriteAllText(settings, new JsonObject { ["PlansAcceptedCount"] = plansAccepted }.ToJsonString());
            },
            extraArguments: Arguments(),
            opensAt: "assistInput");
    }

    private static JsonNode? Stored(DrivenApp app, string member) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(app.StateDirectory, "settings.json")))![member];

    private static void WaitUntilTyping(DrivenApp app) =>
        DrivenApp.Until(() => app.FindOrNull("assistSendButton")?.IsEnabled == true || app.FindOrNull("assistApproveButton") is not null,
                        "the assistant never got to where a teacher can type");

    private static void PressAndSeeItGo(DrivenApp app, string button)
    {
        app.Find(button, "the card's button").AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => app.FindOrNull("assistStopAskingButton", TimeSpan.FromSeconds(1)) is null, Patience).Result,
                    "the card stayed after its button was pressed");
    }

    [UiFact]
    public void JustDoItTurnsTheCheckingOff()
    {
        using var app = OpenTheAssistant(AssistStopAskingOffer.PlansBeforeMentioning);
        Assert.Equal(AssistWording.StopAskingOffer(), app.Find("assistStopAskingMessage", "the card").Name);
        Assert.Equal("There is a setting for this", app.Find("assistStopAskingTitle", "the card's title").Name);
        Assert.Equal("Just Do It", app.Find("assistStopAskingButton", "Just Do It").Name);
        Assert.Equal("Keep Checking", app.Find("assistKeepAskingButton", "Keep Checking").Name);
        WindowPicture.IfAsked(app.Window, "stop-asking-card");

        PressAndSeeItGo(app, "assistStopAskingButton");
        DrivenApp.Until(() => Stored(app, "AssistantAsksBeforeChanging")?.GetValue<bool>() == false,
                        "Just Do It did not turn the setting off");
        Assert.True(Stored(app, "ConfirmationMentioned")!.GetValue<bool>());
    }

    [UiFact]
    public void KeepCheckingLeavesTheSettingOn()
    {
        using var app = OpenTheAssistant(AssistStopAskingOffer.PlansBeforeMentioning);
        PressAndSeeItGo(app, "assistKeepAskingButton");
        DrivenApp.Until(() => Stored(app, "ConfirmationMentioned")?.GetValue<bool>() == true, "the answer was not kept");
        Assert.True(Stored(app, "AssistantAsksBeforeChanging")!.GetValue<bool>());
    }

    [UiFact]
    public void FourteenPlansIsNotFifteen()
    {
        using var app = OpenTheAssistant(AssistStopAskingOffer.PlansBeforeMentioning - 1);
        WaitUntilTyping(app);
        app.AssertAbsent("assistStopAskingButton", "the card, after fourteen plans");
    }
}
