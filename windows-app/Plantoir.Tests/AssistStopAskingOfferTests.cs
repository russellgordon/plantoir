using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #1220, ruling 286.1: the card "There is a setting for this" after fifteen
/// accepted plans: when it is shown, and what its two buttons do. The mac's
/// half is in <c>AssistPlanModeTests</c> and <c>UndoSettingsStepTests</c>; the
/// words are <c>AssistWordingBothComputersTests</c>'s. In the shared
/// collection because it reads the trail.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class AssistStopAskingOfferTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly UndoScribe _scribe = new();
    private readonly string _storeFolder = RunOwnedTempFolders.Create("plantoir-stop-asking-");
    private readonly AppSettings _settings = new();
    private readonly AssistStopAskingOffer _offer;

    // ---- Computed properties -------------------------------------------------------

    private string StoreFile => Path.Combine(_storeFolder, "settings.json");
    private string TrailFile => Path.Combine(_storeFolder, "activity.txt");
    private string Trail => File.Exists(TrailFile) ? File.ReadAllText(TrailFile) : "";

    // ---- Initializer ---------------------------------------------------------------

    public AssistStopAskingOfferTests()
    {
        _settings.Save(StoreFile);
        _settings.StepList = new UndoForThisProcess(_scribe.JournalFolder, trail: null);
        _settings.StepDoor = () => _scribe.Door(places: new UndoAppSettingsPlaces(StoreFile, () => _settings));
        _offer = new AssistStopAskingOffer(_settings, () => _settings.Save(StoreFile));
        ActivityTrail.SetCustomLogPathForTesting(TrailFile);
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        _scribe.Dispose();
        try { Directory.Delete(_storeFolder, recursive: true); } catch { }
    }

    /// <summary>The one op of each step the list holds, oldest first.</summary>
    private List<JsonObject> Ops()
    {
        var ops = new List<JsonObject>();
        foreach (string segment in Directory.EnumerateFiles(_scribe.JournalFolder, "journal-*.jsonl"))
        foreach (string line in File.ReadAllLines(segment))
        {
            if (JsonNode.Parse(line) is JsonObject read && (string?)read["event"] == "begin")
                ops.Add(Assert.Single(read["step"]!["ops"]!.AsArray())!.AsObject());
        }
        return ops;
    }

    /// <summary>Fourteen is not fifteen; and shown is not answered, so it stays, in a later conversation too.</summary>
    [Fact]
    public void TheCardIsShownFromTheFifteenthPlanUntilItIsAnswered()
    {
        _settings.PlansAcceptedCount = AssistStopAskingOffer.PlansBeforeMentioning - 1;
        Assert.False(_offer.IsShown);
        _settings.PlansAcceptedCount++;
        Assert.True(_offer.IsShown);
        _settings.PlansAcceptedCount++;
        Assert.True(_offer.IsShown);
        Assert.True(new AssistStopAskingOffer(_settings, () => { }).IsShown);
    }

    /// <summary>With the switch already off there is nothing to say.</summary>
    [Fact]
    public void TheCardIsNotShownWhenTheSwitchIsOff()
    {
        _settings.PlansAcceptedCount = AssistStopAskingOffer.PlansBeforeMentioning;
        _settings.AssistantAsksBeforeChanging = false;
        Assert.False(_offer.IsShown);
    }

    /// <summary>"Just Do It" is the switch in Settings: the same one step, the same line, and it is stored.</summary>
    [Fact]
    public async Task JustDoItIsTheSameStepAsTheSwitch()
    {
        _settings.PlansAcceptedCount = AssistStopAskingOffer.PlansBeforeMentioning;

        Assert.True(await _offer.JustDoItAsync());

        JsonObject op = Assert.Single(Ops());
        Assert.Equal("preference:" + nameof(AppSettings.AssistantAsksBeforeChanging), (string?)op["target"]);
        Assert.Equal("true", op["before"]?.ToJsonString());
        Assert.Equal("false", op["after"]?.ToJsonString());
        Assert.Contains("turned OFF asking before the assistant changes anything — it will now act straight away", Trail);
        Assert.False(_offer.IsShown);

        AppSettings read = AppSettings.Load(StoreFile);
        Assert.False(read.AssistantAsksBeforeChanging);
        Assert.True(read.ConfirmationMentioned);
    }

    /// <summary>Turned off in Settings while the card is up: Keep Checking does not turn it back on.</summary>
    [Fact]
    public async Task KeepCheckingLeavesASwitchTurnedOffInSettingsOff()
    {
        _settings.PlansAcceptedCount = AssistStopAskingOffer.PlansBeforeMentioning;
        Assert.True(await _settings.ChangeAssistantAsksBeforeChangingAsync(false));

        Assert.False(await _offer.KeepCheckingAsync());

        Assert.False(_settings.AssistantAsksBeforeChanging);
        Assert.Single(Ops());
    }

    /// <summary>"Keep Checking" changes no setting: no step, no line, and the card is never shown again.</summary>
    [Fact]
    public async Task KeepCheckingMakesNoStepAndIsTheLastAnswer()
    {
        _settings.PlansAcceptedCount = AssistStopAskingOffer.PlansBeforeMentioning;

        Assert.False(await _offer.KeepCheckingAsync());

        Assert.Empty(Ops());
        Assert.DoesNotContain("asking before the assistant changes anything", Trail);
        AppSettings read = AppSettings.Load(StoreFile);
        Assert.True(read.AssistantAsksBeforeChanging);
        read.PlansAcceptedCount += 50;
        Assert.False(new AssistStopAskingOffer(read, () => { }).IsShown);
    }
}
