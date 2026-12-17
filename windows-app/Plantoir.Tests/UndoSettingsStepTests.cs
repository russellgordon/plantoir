using System.Text.Json.Nodes;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #899 Win-32 (the mac's U4d-7b, <c>UndoSettingsStepTests</c>, the Account ID
/// cases excepted, which are Win-33's): each change of one of the six choices
/// File ▸ Settings shows is ONE step, action <c>changeSetting</c>, made by the
/// sheet, of one <c>external</c> op <c>preference:&lt;member&gt;</c>, its before
/// and after as stored. The step joins the working folder of the frontmost
/// main window (Round 24); with no folder window open it is a step with no
/// working folder (Win-31). A choice set to what the store holds makes no
/// step. After an Undo or a Redo writes one of these members, the settings
/// object shows it and makes no new step.
///
/// <para>Every test uses a settings file of its own (never the app's) and the
/// scribe's list.</para>
/// </summary>
public sealed class UndoSettingsStepTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly UndoScribe _scribe = new();
    private readonly string _storeFolder = RunOwnedTempFolders.Create("plantoir-undo-settings-");
    private readonly AppSettings _settings = new();

    // ---- Computed properties -------------------------------------------------------

    private string StoreFile => Path.Combine(_storeFolder, "settings.json");

    private UndoAppSettingsPlaces Places => new(StoreFile, () => _settings);

    // ---- Initializer ---------------------------------------------------------------

    public UndoSettingsStepTests()
    {
        _settings.Save(StoreFile);
        _settings.StepList = new UndoForThisProcess(_scribe.JournalFolder, UndoMode.Live, trail: null);
        _settings.StepDoor = () => _scribe.Door(places: Places);
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        _scribe.Dispose();
        try { Directory.Delete(_storeFolder, recursive: true); } catch { }
    }

    /// <summary>Every begin line the list holds, oldest first.</summary>
    private List<JsonObject> Steps()
    {
        var steps = new List<JsonObject>();
        var segments = new List<string>(Directory.EnumerateFiles(_scribe.JournalFolder, "journal-*.jsonl"));
        segments.Sort(StringComparer.Ordinal);
        foreach (string segment in segments)
        {
            foreach (string line in File.ReadAllLines(segment))
            {
                if (JsonNode.Parse(line) is JsonObject read && (string?)read["event"] == "begin") steps.Add(read["step"]!.AsObject());
            }
        }
        return steps;
    }

    /// <summary>The member as the store's file holds it, spelled as JSON.</summary>
    private string? StoredSpelling(string member)
    {
        JToken? token = JObject.Parse(File.ReadAllText(StoreFile))[member];
        return token?.ToString(Newtonsoft.Json.Formatting.None);
    }

    /// <summary>The newest step is one Settings change of <paramref name="member"/>, from <paramref name="before"/> to <paramref name="after"/> as spelled in JSON.</summary>
    private JsonObject AssertTheNewestStep(string member, string before, string after)
    {
        List<JsonObject> steps = Steps();
        Assert.NotEmpty(steps);
        JsonObject step = steps[^1];
        Assert.Equal(AppSettings.ChangeSettingActionKey, (string?)step["action"]?["key"]);
        Assert.Equal("sheet", (string?)step["madeBy"]);
        Assert.False(step.ContainsKey("course"), member + ": a Settings step carries no course");
        Assert.False(step.ContainsKey("section"), member + ": a Settings step carries no section");
        JsonObject op = Assert.Single(step["ops"]!.AsArray())!.AsObject();
        Assert.Equal("external", (string?)op["kind"]);
        Assert.Equal("preference:" + member, (string?)op["target"]);
        Assert.Equal(before, op["before"]?.ToJsonString());
        Assert.Equal(after, op["after"]?.ToJsonString());
        return step;
    }

    /// <summary>
    /// Each of the six toggles and pickers, with no folder window open: one
    /// step each with no working folder, its one op the member's before and
    /// after as stored, and the store holds the new value. MUST FAIL with any
    /// one of them written by <c>Save()</c> again instead of the step.
    /// </summary>
    [Fact]
    public void EachChoiceIsOneStepOfItsPreference()
    {
        Assert.True(_settings.ChangePreviewOpensAt(PreviewStartPage.Setting.LastViewed));
        Assert.False(AssertTheNewestStep(nameof(AppSettings.PreviewOpensAt), "\"frontPage\"", "\"lastViewed\"").ContainsKey("workingFolder"));

        Assert.True(_settings.ChangeObsidianFigureAddOns(true));
        AssertTheNewestStep(nameof(AppSettings.ObsidianFigureAddOns), "\"notAsked\"", "\"yes\"");

        Assert.True(_settings.ChangeAssistantModelChoice(AssistModelChoice.Smaller));
        AssertTheNewestStep(nameof(AppSettings.AssistantModelChoice), "\"automatic\"", "\"smaller\"");

        Assert.True(_settings.ChangeAssistantAsksBeforeChanging(false));
        AssertTheNewestStep(nameof(AppSettings.AssistantAsksBeforeChanging), "true", "false");

        Assert.True(_settings.ChangeAsksBeforeStopping(StopQuestion.Deploy, false));
        AssertTheNewestStep(nameof(AppSettings.AsksBeforeStoppingADeploy), "true", "false");

        Assert.True(_settings.ChangeAsksBeforeStopping(StopQuestion.Share, false));
        AssertTheNewestStep(nameof(AppSettings.AsksBeforeStoppingAShare), "true", "false");

        // And back: the before is what the step before stored.
        Assert.True(_settings.ChangeAsksBeforeStopping(StopQuestion.Share, true));
        AssertTheNewestStep(nameof(AppSettings.AsksBeforeStoppingAShare), "false", "true");

        Assert.Equal(7, Steps().Count);
        AppSettings read = AppSettings.Load(StoreFile);
        Assert.Equal("lastViewed", read.PreviewOpensAt);
        Assert.Equal("yes", read.ObsidianFigureAddOns);
        Assert.Equal(AssistModelChoice.Smaller, read.AssistantModelChoice);
        Assert.False(read.AssistantAsksBeforeChanging);
        Assert.False(read.AsksBeforeStoppingADeploy);
        Assert.True(read.AsksBeforeStoppingAShare);
    }

    /// <summary>
    /// With a window on a working folder in front, the step joins that folder:
    /// its begin names the folder, and still no course or section. MUST FAIL
    /// with the frontmost folder not asked.
    /// </summary>
    [Fact]
    public void AChoiceJoinsTheFolderOfTheFrontmostWindow()
    {
        string folder = _scribe.FullPath("A", "");
        _settings.FrontmostWorkingFolder = () => folder;

        Assert.True(_settings.ChangeAssistantAsksBeforeChanging(false));

        JsonObject step = AssertTheNewestStep(nameof(AppSettings.AssistantAsksBeforeChanging), "true", "false");
        Assert.Equal(_scribe.WorkingFolder("A")["id"]!.ToJsonString(), step["workingFolder"]?["id"]?.ToJsonString());
    }

    /// <summary>The folder in front: the newest window with a folder; a window with none is passed over; none at all is null.</summary>
    [Fact]
    public void TheFolderInFrontIsTheNewestWindowWithAFolder()
    {
        Assert.Equal(@"C:\B", AppSettings.FolderInFront([(@"C:\A", 1), (@"C:\B", 3), (null, 4), (@"C:\C", 2)]));
        Assert.Null(AppSettings.FolderInFront([(null, 1)]));
        Assert.Null(AppSettings.FolderInFront([]));
    }

    /// <summary>A choice set to what the store already holds makes no step and returns false. MUST FAIL with the unchanged check dropped.</summary>
    [Fact]
    public void AChoiceSetToWhatItIsMakesNoStep()
    {
        Assert.True(_settings.ChangeObsidianFigureAddOns(false));
        int afterTheAnswer = Steps().Count;

        Assert.False(_settings.ChangeObsidianFigureAddOns(false));
        Assert.False(_settings.ChangePreviewOpensAt(PreviewStartPage.Setting.FrontPage));
        Assert.False(_settings.ChangeAssistantModelChoice(AssistModelChoice.Automatic));
        Assert.False(_settings.ChangeAssistantAsksBeforeChanging(true));
        Assert.False(_settings.ChangeAsksBeforeStopping(StopQuestion.Deploy, true));
        Assert.False(_settings.ChangeAsksBeforeStopping(StopQuestion.Share, true));

        Assert.Equal(afterTheAnswer, Steps().Count);
    }

    /// <summary>
    /// Undo, then Redo: the store and the settings object show the old value,
    /// then the new, the change notice is given so open displays follow, and
    /// neither makes a new step. MUST FAIL with the notice not given after an
    /// Undo writes the store.
    /// </summary>
    [Fact]
    public void UndoAndRedoAreShownAndMakeNoNewStep()
    {
        var noticed = new List<StopQuestion>();
        _settings.StopQuestionSettingChanged += question => noticed.Add(question);
        Assert.True(_settings.ChangeAsksBeforeStopping(StopQuestion.Deploy, false));
        Assert.Single(Steps());
        noticed.Clear();

        Assert.Equal(UndoOutcomeKind.Undone, _scribe.Door(places: Places).Undo().Kind);
        Assert.Equal("true", StoredSpelling(nameof(AppSettings.AsksBeforeStoppingADeploy)));
        Assert.True(_settings.AsksBeforeStoppingADeploy, "the settings show the Undo");
        Assert.Equal(new[] { StopQuestion.Deploy }, noticed);
        Assert.Single(Steps());

        Assert.Equal(UndoOutcomeKind.Redone, _scribe.Door(places: Places).Redo().Kind);
        Assert.Equal("false", StoredSpelling(nameof(AppSettings.AsksBeforeStoppingADeploy)));
        Assert.False(_settings.AsksBeforeStoppingADeploy, "the settings show the Redo");
        Assert.Equal(new[] { StopQuestion.Deploy, StopQuestion.Deploy }, noticed);
        Assert.Single(Steps());

        // Choosing what the Redo already shows changes nothing.
        Assert.False(_settings.ChangeAsksBeforeStopping(StopQuestion.Deploy, false));
        Assert.Single(Steps());
    }

    /// <summary>
    /// The contract's table of Settings steps names exactly the seven keys
    /// Windows puts through a step, and none of the keys left off the list.
    /// MUST FAIL with an off-the-list key put through the step.
    /// </summary>
    [Fact]
    public void TheContractTableHoldsTheSevenKeys()
    {
        JsonNode table = ContractLoader.LoadJson("shared-rules.json")["undo"]!["settingsSteps"]!;
        var contractKeys = new SortedSet<string>(StringComparer.Ordinal);
        foreach (JsonNode? row in table["steps"]!.AsArray()) contractKeys.Add((string)row!["key"]!);
        var windowsKeys = new SortedSet<string>(AppSettings.SettingsStepMembers.Keys, StringComparer.Ordinal);
        Assert.Equal(contractKeys, windowsKeys);
        foreach (JsonNode? offTheList in table["offTheList"]!.AsArray())
            Assert.DoesNotContain((string)offTheList!, windowsKeys);
        var members = new HashSet<string>(StringComparer.Ordinal);
        foreach (string member in AppSettings.SettingsStepMembers.Values)
        {
            Assert.NotNull(typeof(AppSettings).GetProperty(member));
            Assert.True(members.Add(member), member + " is named twice");
        }
        Assert.DoesNotContain(nameof(AppSettings.PlansAcceptedCount), members);
        Assert.DoesNotContain(nameof(AppSettings.ConfirmationMentioned), members);
        Assert.DoesNotContain(nameof(AppSettings.LastSettingsSection), members);
    }

    /// <summary>The off-the-list members are kept as before and make no step.</summary>
    [Fact]
    public void TheOffListMembersMakeNoStep()
    {
        _settings.PlansAcceptedCount = 3;
        _settings.ConfirmationMentioned = true;
        _settings.LastSettingsSection = "preview";
        _settings.Save(StoreFile);

        Assert.Empty(Steps());
        AppSettings read = AppSettings.Load(StoreFile);
        Assert.Equal(3, read.PlansAcceptedCount);
        Assert.True(read.ConfirmationMentioned);
    }

    /// <summary>
    /// Bytes: the stored values are spelled as today's <c>Save()</c> spells
    /// them, a text member as a JSON string and a switch as a JSON boolean.
    /// </summary>
    [Fact]
    public void TheStoredValuesAreSpelledAsTodaysSave()
    {
        _settings.ChangePreviewOpensAt(PreviewStartPage.Setting.LastViewed);
        _settings.ChangeAssistantAsksBeforeChanging(false);

        JObject asSaved = JObject.Parse(Newtonsoft.Json.JsonConvert.SerializeObject(_settings, Newtonsoft.Json.Formatting.Indented));
        Assert.Equal(asSaved[nameof(AppSettings.PreviewOpensAt)]!.ToString(Newtonsoft.Json.Formatting.None), StoredSpelling(nameof(AppSettings.PreviewOpensAt)));
        Assert.Equal("\"lastViewed\"", StoredSpelling(nameof(AppSettings.PreviewOpensAt)));
        Assert.Equal(asSaved[nameof(AppSettings.AssistantAsksBeforeChanging)]!.ToString(Newtonsoft.Json.Formatting.None), StoredSpelling(nameof(AppSettings.AssistantAsksBeforeChanging)));
        Assert.Equal("false", StoredSpelling(nameof(AppSettings.AssistantAsksBeforeChanging)));
    }

    /// <summary>
    /// A step refused (the list held by another change) changes nothing: the
    /// store and the settings object keep the stored value, so the control
    /// shown from it goes back, and the call says nothing changed. MUST FAIL
    /// with the in-memory value set before the step is made.
    /// </summary>
    [Fact]
    public void ARefusedStepLeavesTheStoredValueShown()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_scribe.Journal.LockPath)!);
        bool changed;
        using (UndoLock.Take(_scribe.Journal.LockPath, UndoJournal.LiveWait, false, new UndoProcessMemory()))
        {
            changed = _settings.ChangeAssistantAsksBeforeChanging(false);
        }

        Assert.False(changed);
        Assert.True(_settings.AssistantAsksBeforeChanging, "the settings still show the stored value");
        Assert.Equal("true", StoredSpelling(nameof(AppSettings.AssistantAsksBeforeChanging)));
        Assert.Empty(Steps());
    }
}
